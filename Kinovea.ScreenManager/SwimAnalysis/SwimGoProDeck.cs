#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The panel under the screens of the GoPro cameras (technique, one athlete at a time): the athlete now, his attempts of the
    /// day and «⏭ Επόμενος αθλητής»; the order of the athletes (a double click: that one now); the motion sensor; what comes by itself
    /// after «Στοπ» (the data of the sensor, the videos by Wi-Fi, «όλα μαζί» and its PDF) with the last recording. Folded: one line.
    /// Shown while a screen of a GoPro is open; it reads the recordings when they change and once a second while shown. It never takes
    /// the keyboard focus.
    /// </summary>
    public sealed class SwimGoProDeck : Control
    {
        public const int PartNext = 0, PartDetails = 1, PartFold = 2, PartSensor = 3, PartAutoResults = 4, PartAutoVideos = 5,
            PartTogether = 6, PartPdf = 7, PartTakes = 8, PartStyle = 9, PartCount = 13;

        /// <summary>(2.56.15) The styles of the buttons PartStyle … PartStyle + 3, in their order.</summary>
        private static readonly string[] DeckStyles = { "fs", "bk", "br", "fly" };

        /// <summary>The rows of the order are the parts from here on (RowPart + their index in the order).</summary>
        public const int RowPart = 100;

        /// <summary>A recording as the panel shows it: when, how long, where its files are.</summary>
        private sealed class Attempt
        {
            public int Number;
            public string Id = "";
            public string Name = "";
            public DateTime Start;
            public double Seconds = -1;
            public bool Open;
            public int Videos;
            public int VideosDone;
            public bool HasSensor;
            public bool Sensor;
            public bool SensorProblem;
            public string Together = "";
            public string Pdf = "";
            public double Making = -1;
            public string Problem = "";

            /// <summary>(2.56.15) Its style (shown in its row).</summary>
            public string Style = "";
        }

        /// <summary>What the panel shows, read on the thread of the window.</summary>
        private sealed class State
        {
            public SwimTakeDetails Next = new SwimTakeDetails();
            public bool Recording;
            public List<Attempt> Day = new List<Attempt>();
            public List<int> Counts = new List<int>();
            public Attempt Last;
            public List<SwimAutoVideoCamera> LastVideos = new List<SwimAutoVideoCamera>();
        }

        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private readonly ToolTip toolTip = new ToolTip { InitialDelay = 500, ReshowDelay = 100, AutoPopDelay = 9000 };
        private RectangleF[] places = new RectangleF[PartCount];
        private List<KeyValuePair<int, RectangleF>> rows = new List<KeyValuePair<int, RectangleF>>();
        private State state = new State();
        private int hover = -1;
        private string tip;
        private string note = "";
        private DateTime noteUntil = DateTime.MinValue;
        private int pending;

        /// <summary>It wants more or less room under the screens (folded or whole).</summary>
        public event EventHandler HeightWanted;

        public SwimGoProDeck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = SwimTheme.Back;
            timer.Interval = 1000;
            timer.Tick += (s, e) =>
            {
                if (Visible)
                    Rebuild();
            };

            SwimGoProTakes.Changed += Takes_Changed;
            SwimSensorAttempts.Changed += Something_Changed;
            SwimTakeAutoVideos.Changed += Something_Changed;
            SwimTogetherAuto.Changed += Something_Changed;
            SwimLang.Changed += Takes_Changed;
        }

        #region Size
        /// <summary>A screen of a GoPro is open: the panel is wanted under the screens.</summary>
        public static bool Wanted
        {
            get { return SwimGoProTakes.ScreenCount > 0; }
        }

        /// <summary>In one line (the choice is kept).</summary>
        public static bool Folded
        {
            get { return SwimSensorAttempts.Settings.DeckFolded; }
        }

        /// <summary>Its height in the room of the screens and their row (0: not wanted).</summary>
        public int WantedHeight(int room)
        {
            if (!Wanted)
                return 0;

            float s = Dpi;
            if (Folded)
                return (int)Math.Round(46 * s);

            return (int)Math.Round(Math.Max(300 * s, Math.Min(420 * s, room * 0.4f)));
        }

        private float Dpi
        {
            get { return Math.Max(1f, DeviceDpi / 96f); }
        }
        #endregion

        #region Reading
        /// <summary>Reads the recordings, the sensor and the downloads again (on the thread of the window), then draws.</summary>
        public void Rebuild()
        {
            Interlocked.Exchange(ref pending, 0);
            try
            {
                State st = new State();
                st.Next = SwimGoProTakes.Next ?? new SwimTakeDetails();
                st.Recording = SwimGoProTakes.AnyRecording();
                DateTime today = DateTime.Today;
                string who = st.Next.SwimmerName ?? "";
                if (who.Length > 0 && !st.Next.IsRace && !st.Next.IsContinuous)
                {
                    List<SwimTake> day = SwimGoProTakes.DayOf(who, today);
                    for (int i = 0; i < day.Count; i++)
                        st.Day.Add(AttemptOf(day[i], i + 1));
                }

                if (st.Next.Queue != null)
                {
                    foreach (SwimTakeAthlete a in st.Next.Queue)
                        st.Counts.Add(SwimGoProTakes.AttemptsBefore(a != null ? a.Athlete : "", today, DateTime.MaxValue));
                }

                SwimTake last = SwimGoProTakes.Latest();
                if (last != null)
                {
                    st.Last = AttemptOf(last, 0);
                    st.LastVideos = SwimTakeAutoVideos.CamerasOf(last.Id);
                }

                state = st;
            }
            catch (Exception e)
            {
                log.Error("Error while reading the recordings for the panel of the athlete.", e);
            }

            Invalidate();
        }

        private static Attempt AttemptOf(SwimTake t, int number)
        {
            Attempt a = new Attempt { Number = number, Id = t.Id ?? "", Start = t.Start };
            a.Name = t.Details != null ? (t.Details.SwimmerName ?? "") : "";
            a.Style = t.Details != null && !t.Details.IsRace ? (t.Details.Style ?? "") : "";
            a.Open = t.Stop == DateTime.MinValue || t.Stop < t.Start;
            if (!a.Open)
                a.Seconds = (t.Stop - t.Start).TotalSeconds;

            if (t.Cameras != null)
            {
                a.Videos = t.Cameras.Count;
                a.VideosDone = t.Cameras.Count(c => c != null && c.Done);
            }

            if (t.Sensor != null)
            {
                a.HasSensor = true;
                a.Sensor = !string.IsNullOrEmpty(t.Sensor.Path) && File.Exists(t.Sensor.Path);
                a.SensorProblem = !a.Sensor && !string.IsNullOrEmpty(t.Sensor.Problem);
            }

            if (!string.IsNullOrEmpty(t.Together) && File.Exists(t.Together))
            {
                a.Together = t.Together;
                string pdf = SwimSensorReport.OutputPath(t.Together);
                if (File.Exists(pdf))
                    a.Pdf = pdf;
            }

            a.Making = SwimTogetherAuto.ProgressOf(a.Id);
            a.Problem = SwimTogetherAuto.ProblemOf(a.Id) ?? "";
            return a;
        }

        private void Takes_Changed(object sender, EventArgs e)
        {
            Post();
        }

        private void Something_Changed()
        {
            Post();
        }

        /// <summary>A change from any thread: read again on the thread of the window (once for a burst of changes).</summary>
        private void Post()
        {
            if (Interlocked.Exchange(ref pending, 1) == 1)
                return;

            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(Rebuild));
                else
                    Interlocked.Exchange(ref pending, 0);
            }
            catch (InvalidOperationException)
            {
                Interlocked.Exchange(ref pending, 0);
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            timer.Enabled = Visible;
            if (Visible)
                Rebuild();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Rebuild();
        }
        #endregion

        #region Drawing
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Draw(e.Graphics, ClientRectangle);
        }

        /// <summary>The panel in 'r' (its parts are kept for the mouse).</summary>
        public void Draw(Graphics g, Rectangle r)
        {
            if (g == null || r.Width < 200 || r.Height < 24)
                return;

            SmoothingMode smoothing = g.SmoothingMode;
            TextRenderingHint hint = g.TextRenderingHint;
            RectangleF[] next = new RectangleF[PartCount];
            List<KeyValuePair<int, RectangleF>> nextRows = new List<KeyValuePair<int, RectangleF>>();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                float s = Dpi;
                using (SolidBrush back = new SolidBrush(SwimTheme.Back))
                    g.FillRectangle(back, r);

                State st = state;
                if (Folded)
                    DrawFolded(g, r, st, next, s);
                else
                    DrawWhole(g, r, st, next, nextRows, s);
            }
            catch (Exception e)
            {
                log.Error("Error while drawing the panel of the athlete.", e);
            }
            finally
            {
                places = next;
                rows = nextRows;
                g.SmoothingMode = smoothing;
                g.TextRenderingHint = hint;
            }
        }

        /// <summary>The four cards: the athlete, the order, the sensor, after «Στοπ» (the last ones left out when the row is narrow).</summary>
        private void DrawWhole(Graphics g, Rectangle r, State st, RectangleF[] next, List<KeyValuePair<int, RectangleF>> nextRows, float s)
        {
            float gap = 10 * s;
            float top = r.Top + gap;
            float height = r.Height - 2 * gap;
            float total = r.Width - 2 * gap;
            float[] ratios = total >= 1240 * s ? new[] { 0.37f, 0.2f, 0.2f, 0.23f } : (total >= 960 * s ? new[] { 0.46f, 0.27f, 0.27f } : new[] { 0.6f, 0.4f });
            int count = ratios.Length;
            float usable = total - gap * (count - 1);
            float x = r.Left + gap;
            RectangleF[] cards = new RectangleF[count];
            for (int i = 0; i < count; i++)
            {
                float w = i == count - 1 ? r.Right - gap - x : (float)Math.Floor(usable * ratios[i]);
                cards[i] = new RectangleF(x, top, w, height);
                x += w + gap;
            }

            DrawAthlete(g, cards[0], st, next, s);
            DrawOrder(g, cards[1], st, nextRows, s);
            if (count > 2)
                DrawSensor(g, cards[2], next, s);

            if (count > 3)
                DrawAfterStop(g, cards[3], st, next, s);
        }

        private void DrawAthlete(Graphics g, RectangleF c, State st, RectangleF[] next, float s)
        {
            SwimTakeDetails d = st.Next;
            bool one = !d.IsRace && !d.IsContinuous;
            bool order = d.HasOrder;
            Card(g, c, SwimTheme.Accent, s);
            float pad = 18 * s;
            float left = c.Left + pad;
            float width = c.Width - 2 * pad;

            string header = order ? SwimLang.F($"Αθλητής τώρα · {d.Current + 1} από {d.Queue.Count} της σειράς") : (one ? SwimLang.T("Αθλητής τώρα") : SwimLang.T("Οι επόμενες εγγραφές"));
            Header(g, header, SwimTheme.Accent, c, s, 44 * s);

            // Folding, at its top right.
            next[PartFold] = new RectangleF(c.Right - 38 * s, c.Top + 8 * s, 28 * s, 22 * s);
            DrawChevron(g, next[PartFold], true, hover == PartFold, s);

            float buttonHeight = (c.Height < 300 * s ? 50 : 58) * s;
            float buttonTop = c.Bottom - pad - buttonHeight;
            float y = c.Top + 36 * s;
            string name = d.SwimmerName ?? "";
            Font text = SwimTheme.Ui(10f, FontStyle.Regular);
            if (!one)
            {
                // A race or a continuous recording: the panel of one athlete is for «ένας τη φορά».
                Line(g, d.Summary ?? "", SwimTheme.Ui(15f, FontStyle.Bold), SwimTheme.Text, new RectangleF(left, y, width, 34 * s));
                y += 42 * s;
                Wrapped(g, d.IsRace ? SwimLang.T("Αγώνας: η σειρά και οι διαδρομές στο «Στοιχεία · σειρά».") :
                    SwimLang.T("Συνεχόμενη εγγραφή όλων των αθλητών της σειράς: «Επόμενος» στις οθόνες σε κάθε αλλαγή."),
                    text, SwimTheme.Dim, new RectangleF(left, y, width, buttonTop - y - 8 * s));
            }
            else if (name.Length == 0)
            {
                Line(g, SwimLang.T("Κανένας αθλητής"), SwimTheme.Ui(20f, FontStyle.Bold), SwimTheme.Faint, new RectangleF(left - 2 * s, y, width, 40 * s));
                y += 48 * s;
                Wrapped(g, SwimLang.T("Στο «Στοιχεία · σειρά» γράψε τον αθλητή ή τη σειρά των αθλητών: τα βίντεο, τα δεδομένα του αισθητήρα και τα PDF παίρνουν το όνομά του."),
                    text, SwimTheme.Dim, new RectangleF(left, y, width, buttonTop - y - 8 * s));
            }
            else
            {
                Line(g, name, SwimTheme.Ui(21f, FontStyle.Bold), SwimTheme.Text, new RectangleF(left - 2 * s, y, width, 42 * s));
                y += 44 * s;
                List<string> who = new List<string>();
                if (!string.IsNullOrWhiteSpace(d.Club))
                    who.Add(d.Club.Trim());

                if (!string.IsNullOrWhiteSpace(d.AthleteId))
                    who.Add(SwimLang.T("ΑΜ") + " " + d.AthleteId.Trim());

                if (who.Count > 0)
                    Line(g, string.Join(" · ", who), SwimTheme.Ui(10.5f, FontStyle.Regular), SwimTheme.Dim, new RectangleF(left, y, width, 22 * s));

                y += 30 * s;

                // The attempt: the next one of the day, or the one recording now.
                bool open = st.Recording && st.Day.Count > 0 && st.Day[st.Day.Count - 1].Open;
                int number = open ? st.Day.Count : st.Day.Count + 1;
                string ordinal = SwimLang.Ordinal(number);
                // (2.56.15) With its style: «ΕΚΚΙΝΗΣΗ ΠΡΟΣΘΙΟ · 3Η ΠΡΟΣΠΑΘΕΙΑ».
                string chip = SwimLang.Upper(d.KindName + " " + StyleWord(d.Style) + " · " + SwimLang.F($"{ordinal} προσπάθεια"));
                Font chipFont = SwimCaptureWall.Display(9.5f);
                float chipWidth = Math.Min(width * 0.7f, SwimTheme.TrackedWidth(g, chip, chipFont, 0.1f) + 26 * s);
                RectangleF chipBox = new RectangleF(left, y, chipWidth, 28 * s);
                Color chipInk = open ? SwimTheme.Red : SwimTheme.Amber;
                SwimTheme.FillRounded(g, open ? Color.FromArgb(70, 120, 20, 28) : SwimTheme.AmberDark, chipBox, 4 * s);
                SwimTheme.DrawRounded(g, chipInk, chipBox, 4 * s);
                SwimTheme.CapsIn(g, chip, chipFont, chipInk, RectangleF.Inflate(chipBox, -10 * s, 0), StringAlignment.Center, 0.1f);

                // (2.56.15) The style of the attempts from now on: one click before the recording (attempts of breaststroke kept as
                // freestyle, 14.12.2026); while the cameras record, the recording open takes it too. In a row of its own when two
                // attempts of the day still fit under it, else beside the chip (in the place of «η επόμενη εγγραφή…», which the chip says).
                RectangleF beside = new RectangleF(chipBox.Right + 12 * s, y, Math.Max(0, left + width - chipBox.Right - 12 * s), 28 * s);
                bool ownRow = buttonTop - 8 * s - (y + 38 * s + 32 * s + 20 * s) >= 2 * 22 * s || StylesWidth(g, true, s) > beside.Width;
                if (ownRow)
                {
                    string say = open ? SwimLang.F($"γράφει τώρα η {ordinal} του σήμερα") : SwimLang.F($"η επόμενη εγγραφή είναι η {ordinal} του σήμερα");
                    Line(g, say, text, open ? SwimTheme.Red : SwimTheme.Dim, beside);
                    y += 38 * s;
                    DrawStyles(g, new RectangleF(left, y, width, 28 * s), d.Style, next, s);
                    y += 32 * s;
                }
                else
                {
                    DrawStyles(g, beside, d.Style, next, s);
                    y += 38 * s;
                }

                // The attempts of the day, the last ones when they do not all fit.
                SwimTheme.CapsIn(g, SwimLang.Upper(SwimLang.T("Σήμερα")), SwimCaptureWall.Display(8.5f), SwimTheme.Faint, new RectangleF(left, y, width, 18 * s));
                y += 20 * s;
                float rowHeight = 22 * s;
                int fit = Math.Max(0, (int)((buttonTop - 8 * s - y) / rowHeight));
                if (st.Day.Count == 0)
                {
                    if (fit > 0)
                        Line(g, SwimLang.T("καμία προσπάθεια ακόμα"), text, SwimTheme.Faint, new RectangleF(left, y, width, rowHeight));
                }
                else if (fit > 0)
                {
                    int first = 0;
                    if (st.Day.Count > fit)
                    {
                        if (fit >= 2)
                        {
                            first = st.Day.Count - (fit - 1);
                            Line(g, SwimLang.F($"… και {first} πιο πριν"), text, SwimTheme.Faint, new RectangleF(left, y, width, rowHeight));
                            y += rowHeight;
                        }
                        else
                        {
                            first = st.Day.Count - 1;
                        }
                    }

                    for (int i = first; i < st.Day.Count; i++)
                    {
                        Attempt a = st.Day[i];
                        bool now = a.Open && st.Recording && i == st.Day.Count - 1;
                        Color ink = now ? SwimTheme.Red : (Complete(a) ? SwimTheme.Text : SwimTheme.Dim);
                        DrawRow(g, a, now, text, ink, new RectangleF(left, y, width, rowHeight), s);
                        y += rowHeight;
                    }
                }
            }

            // «⏭ Επόμενος αθλητής» (an order one at a time), and the details.
            float detailsLeft = left;
            if (order)
            {
                float nextWidth = Math.Min(width * 0.6f, 440 * s);
                RectangleF nb = new RectangleF(left, buttonTop, nextWidth, buttonHeight);
                next[PartNext] = nb;
                bool last = d.Current >= d.Queue.Count - 1;
                bool can = !st.Recording && !last;
                string sub;
                if (Noting)
                    sub = note;
                else if (st.Recording)
                    sub = SwimLang.T("μετά το «Στοπ»");
                else if (last)
                    sub = SwimLang.T("τέλος της σειράς");
                else
                    sub = SwimLang.F($"μετά: {QueueName(d, d.Current + 1)} · {d.Current + 2} από {d.Queue.Count}");

                DrawNext(g, nb, can, hover == PartNext, sub, Noting, s);
                detailsLeft = nb.Right + 12 * s;
            }

            RectangleF db = new RectangleF(detailsLeft, buttonTop, left + width - detailsLeft, buttonHeight);
            next[PartDetails] = db;
            DrawBig(g, db, SwimLang.T("Στοιχεία · σειρά"), SwimLang.T("αθλητές, στροφή / εκκίνηση, στυλ"), hover == PartDetails, s);
        }

        private void DrawOrder(Graphics g, RectangleF c, State st, List<KeyValuePair<int, RectangleF>> nextRows, float s)
        {
            SwimTakeDetails d = st.Next;
            Card(g, c, SwimTheme.Border, s);
            float pad = 18 * s;
            bool list = d.Queue != null && d.Queue.Count > 0 && !d.IsRace;
            Font sub = SwimTheme.Ui(9f, FontStyle.Regular);
            if (!list)
            {
                Header(g, SwimLang.T("Σειρά αθλητών"), SwimTheme.Dim, c, s, 0);
                float y0 = c.Top + 44 * s;
                Line(g, SwimLang.T("Χωρίς σειρά αθλητών"), SwimTheme.Ui(12f, FontStyle.Bold), SwimTheme.Dim, new RectangleF(c.Left + pad, y0, c.Width - 2 * pad, 26 * s));
                Wrapped(g, SwimLang.T("Στο «Στοιχεία · σειρά» βάλε τους αθλητές με τη σειρά τους, «ένας τη φορά»: ο καθένας κάνει όσες προσπάθειες θέλεις και το «Επόμενος αθλητής» πάει στον επόμενο."),
                    SwimTheme.Ui(10f, FontStyle.Regular), SwimTheme.Faint, new RectangleF(c.Left + pad, y0 + 32 * s, c.Width - 2 * pad, Math.Max(0, c.Bottom - y0 - 44 * s)));
                return;
            }

            int n = d.Queue.Count;
            float rowHeight = 46 * s;
            float top = c.Top + 40 * s;
            float bottom = c.Bottom - (d.HasOrder ? 34 : 12) * s;
            int fit = Math.Max(1, (int)((bottom - top) / rowHeight));
            int current = d.HasOrder ? Math.Max(0, Math.Min(n - 1, d.Current)) : -1;
            int first = n <= fit ? 0 : Math.Max(0, Math.Min(n - fit, Math.Max(0, current) - fit / 2));
            int end = Math.Min(n, first + fit);

            string range = n > fit ? SwimLang.F($"{first + 1}–{end} από {n}") : "";
            float rangeWidth = range.Length > 0 ? g.MeasureString(range, sub).Width + 6 * s : 0;
            Header(g, d.HasOrder ? SwimLang.T("Σειρά · ένας τη φορά") : SwimLang.T("Σειρά · συνεχόμενη εγγραφή"), SwimTheme.Dim, c, s, rangeWidth);
            if (range.Length > 0)
                Line(g, range, sub, SwimTheme.Faint, new RectangleF(c.Right - pad - rangeWidth, c.Top + 10 * s, rangeWidth, 22 * s), StringAlignment.Far);

            Font nameFont = SwimTheme.Ui(11.5f, FontStyle.Regular);
            Font nameBold = SwimTheme.Ui(11.5f, FontStyle.Bold);
            for (int i = first; i < end; i++)
            {
                RectangleF row = new RectangleF(c.Left + 8 * s, top + (i - first) * rowHeight, c.Width - 16 * s, rowHeight - 4 * s);
                bool isCurrent = i == current;
                if (isCurrent)
                {
                    SwimTheme.FillRounded(g, SwimTheme.AccentDark, row, 4 * s);
                    using (SolidBrush mark = new SolidBrush(SwimTheme.Accent))
                    {
                        float cy = row.Top + row.Height / 2f;
                        g.FillPolygon(mark, new[] { new PointF(row.Left + 8 * s, cy - 7 * s), new PointF(row.Left + 18 * s, cy), new PointF(row.Left + 8 * s, cy + 7 * s) });
                    }
                }
                else if (hover == RowPart + i && d.HasOrder)
                {
                    SwimTheme.FillRounded(g, SwimTheme.RaisedHover, row, 4 * s);
                }

                SwimTakeAthlete a = d.Queue[i];
                string name = a != null ? (a.Athlete ?? "") : "";
                float tx = row.Left + 28 * s;
                Line(g, (i + 1).ToString(CultureInfo.InvariantCulture) + ".  " + name, isCurrent ? nameBold : nameFont, isCurrent ? SwimTheme.Text : SwimTheme.Dim,
                    new RectangleF(tx, row.Top + 1 * s, row.Right - tx - 6 * s, row.Height * 0.56f));
                int count = i < st.Counts.Count ? st.Counts[i] : 0;
                string attempts = count == 0 ? SwimLang.T("καμία προσπάθεια ακόμα") : (count == 1 ? SwimLang.T("1 προσπάθεια σήμερα") : SwimLang.F($"{count} προσπάθειες σήμερα"));
                Line(g, attempts, sub, isCurrent ? SwimTheme.AccentLight : SwimTheme.Faint, new RectangleF(tx + 20 * s, row.Top + row.Height * 0.54f, row.Right - tx - 26 * s, row.Height * 0.44f));
                nextRows.Add(new KeyValuePair<int, RectangleF>(RowPart + i, row));
            }

            if (d.HasOrder)
                Line(g, SwimLang.T("Διπλό κλικ σε όνομα: αυτός τώρα"), sub, SwimTheme.Faint, new RectangleF(c.Left + pad, c.Bottom - 30 * s, c.Width - 2 * pad, 18 * s));
        }

        private void DrawSensor(Graphics g, RectangleF c, RectangleF[] next, float s)
        {
            Card(g, c, SwimTheme.Border, s);
            float pad = 18 * s;

            // Its settings (the menu of the sensor), at the top right.
            Font buttonFont = SwimCaptureWall.Display(8.5f);
            string settingsText = SwimLang.Upper(SwimLang.T("Ρυθμίσεις")) + " ▾";
            float bw = SwimTheme.TrackedWidth(g, settingsText, buttonFont, 0.1f) + 22 * s;
            RectangleF sb = new RectangleF(c.Right - 10 * s - bw, c.Top + 8 * s, bw, 24 * s);
            next[PartSensor] = sb;
            bool hot = hover == PartSensor;
            SwimTheme.FillRounded(g, hot ? SwimTheme.RaisedHover : SwimTheme.Raised, sb, 4 * s);
            SwimTheme.DrawRounded(g, hot ? SwimTheme.Accent : SwimTheme.Border, sb, 4 * s);
            SwimTheme.CapsIn(g, settingsText, buttonFont, SwimTheme.Text, sb, StringAlignment.Center, 0.1f);
            Header(g, SwimLang.T("Αισθητήρας"), SwimTheme.Dim, c, s, bw + 4 * s);

            bool available = SwimSensorAttempts.Available;
            bool on = SwimSensorAttempts.On;
            SwimSensorStage stage = SwimSensorAttempts.Stage;
            string big;
            Color color;
            string explain;
            if (!available)
            {
                big = SwimLang.T("Χωρίς Bluetooth");
                color = SwimTheme.Faint;
                explain = SwimLang.T("Τα Windows δεν βλέπουν Bluetooth: ο αισθητήρας δεν μπορεί να γράψει σε αυτόν τον υπολογιστή.");
            }
            else if (SwimSensorAttempts.Calibrating)
            {
                big = SwimLang.T("Βαθμονόμηση");
                color = SwimTheme.Amber;
                explain = SwimSensorAttempts.CalibrationText;
            }
            else
            {
                switch (stage)
                {
                    case SwimSensorStage.Connecting: big = SwimLang.T("Σύνδεση"); color = SwimTheme.Amber; break;
                    case SwimSensorStage.Ready: big = SwimLang.T("Έτοιμος"); color = SwimTheme.Green; break;
                    case SwimSensorStage.Recording: big = SwimLang.T("Γράφει"); color = SwimTheme.Red; break;
                    case SwimSensorStage.OutOfReach: big = SwimLang.T("Στο νερό"); color = SwimTheme.Amber; break;
                    case SwimSensorStage.Closing: big = SwimLang.T("Κλείνει"); color = SwimTheme.Amber; break;
                    case SwimSensorStage.Downloading: big = SwimLang.T("Κατεβαίνει"); color = SwimTheme.Accent; break;
                    case SwimSensorStage.Done: big = SwimLang.T("Κατέβηκε ✓"); color = SwimTheme.Green; break;
                    case SwimSensorStage.Failed: big = SwimLang.T("Πρόβλημα"); color = SwimTheme.Red; break;
                    default: big = on ? SwimLang.T("Αναμονή") : SwimLang.T("Κλειστός"); color = on ? SwimTheme.Dim : SwimTheme.Faint; break;
                }

                if (stage == SwimSensorStage.OutOfReach)
                    explain = SwimLang.T("Ο αθλητής είναι ακόμα στο νερό: τα δεδομένα κατεβαίνουν μόλις βγει.");
                else if (stage == SwimSensorStage.Failed)
                    explain = SwimSensorAttempts.Status;
                else if (on)
                    explain = SwimLang.T("Γράφει μαζί με τις κάμερες στην «Εγγραφή», σταματά στο «Στοπ».");
                else
                    explain = SwimLang.T("Κλειστός: άνοιξέ τον στις «Ρυθμίσεις ▾» για να γράφει με κάθε εγγραφή των καμερών.");
            }

            float y = c.Top + 40 * s;
            using (SolidBrush dot = new SolidBrush(color))
                g.FillEllipse(dot, c.Left + pad, y + 9 * s, 14 * s, 14 * s);

            string bigText = SwimLang.Upper(big);
            double progress = SwimSensorAttempts.Progress;
            if (available && stage == SwimSensorStage.Downloading && progress >= 0)
                bigText += "  " + ((int)Math.Round(progress * 100)).ToString(CultureInfo.InvariantCulture) + " %";

            SwimTheme.CapsIn(g, bigText, SwimCaptureWall.Display(17f), color, new RectangleF(c.Left + pad + 24 * s, y, c.Width - 2 * pad - 24 * s, 32 * s), StringAlignment.Near, 0.08f);
            y += 44 * s;
            Font lineFont = SwimTheme.Ui(10f, FontStyle.Regular);
            if (available)
            {
                int battery = SwimSensorAttempts.Battery;
                string line1 = "Movesense" + (battery >= 0 ? " · " + SwimLang.F($"μπαταρία {battery} %") : "");
                Line(g, line1, lineFont, SwimTheme.Dim, new RectangleF(c.Left + pad, y, c.Width - 2 * pad, 22 * s));
                y += 24 * s;
                SwimImuCalibration calibration = SwimSensorAttempts.CalibrationNow;
                string line2 = SwimSensorAttempts.Settings.Rate.ToString(CultureInfo.InvariantCulture) + " Hz" +
                    (calibration != null ? " · " + SwimLang.T("βαθμονομημένος ✓") + " " + calibration.When.ToString("d/M", CultureInfo.InvariantCulture) : "");
                Line(g, line2, lineFont, SwimTheme.Dim, new RectangleF(c.Left + pad, y, c.Width - 2 * pad, 22 * s));
                y += 30 * s;
            }

            bool downloading = available && stage == SwimSensorStage.Downloading;
            float bottom = c.Bottom - (downloading ? 32 : 12) * s;
            Wrapped(g, explain, SwimTheme.Ui(9.5f, FontStyle.Regular), SwimTheme.Faint, new RectangleF(c.Left + pad, y, c.Width - 2 * pad, Math.Max(0, bottom - y)));
            if (downloading)
            {
                RectangleF track = new RectangleF(c.Left + pad, c.Bottom - 24 * s, c.Width - 2 * pad, 8 * s);
                SwimTheme.FillRounded(g, SwimTheme.Raised, track, 3 * s);
                if (progress > 0)
                    SwimTheme.FillRounded(g, SwimTheme.Accent, new RectangleF(track.Left, track.Top, (float)(track.Width * Math.Min(1.0, progress)), track.Height), 3 * s);
            }
        }

        private void DrawAfterStop(Graphics g, RectangleF c, State st, RectangleF[] next, float s)
        {
            Card(g, c, SwimTheme.Border, s);
            float pad = 18 * s;
            Header(g, SwimLang.T("Μετά το «Στοπ» · μόνα τους"), SwimTheme.Dim, c, s, 0);
            SwimSensorSettings settings = SwimSensorAttempts.Settings;
            bool sensorOn = SwimSensorAttempts.On;
            float footer = 96 * s;
            float top = c.Top + 40 * s;
            float stepHeight = Math.Max(34 * s, Math.Min(52 * s, (c.Height - 40 * s - footer - 6 * s) / 3f));
            RectangleF step = new RectangleF(c.Left + 10 * s, top, c.Width - 20 * s, stepHeight - 4 * s);

            next[PartAutoResults] = step;
            DrawStep(g, step, 1, SwimLang.T("Τα δεδομένα του αισθητήρα"),
                !sensorOn ? SwimLang.T("ο αισθητήρας είναι κλειστός") : (settings.AutoResults ? SwimLang.T("ανοίγουν αμέσως") : SwimLang.T("δεν ανοίγουν μόνα τους")),
                settings.AutoResults && sensorOn, settings.AutoResults, true, hover == PartAutoResults, s);
            step.Offset(0, stepHeight);

            next[PartAutoVideos] = step;
            DrawStep(g, step, 2, SwimLang.T("Τα βίντεο των καμερών"), settings.AutoVideos ? SwimLang.T("κατεβαίνουν με Wi-Fi") : SwimLang.T("με το «Βίντεο GoPro», με το χέρι"),
                settings.AutoVideos, settings.AutoVideos, true, hover == PartAutoVideos, s);
            step.Offset(0, stepHeight);

            DrawStep(g, step, 3, SwimLang.T("«Όλα μαζί» και PDF"), settings.AutoVideos ? SwimLang.T("συγχρονισμένα, μόλις κατέβουν") : SwimLang.T("μετά τα βίντεο, στο «Βίντεο GoPro»"),
                settings.AutoVideos, false, false, false, s);

            // The last recording: when, how long, whose; where its files are; its files.
            float fy = c.Bottom - footer;
            using (Pen line = new Pen(SwimTheme.GridLine, 1f))
                g.DrawLine(line, c.Left + pad, fy, c.Right - pad, fy);

            Font f1 = SwimTheme.Ui(10f, FontStyle.Regular);
            Font f2 = SwimTheme.Ui(9.5f, FontStyle.Regular);
            Attempt last = st.Last;
            if (last == null)
            {
                Line(g, SwimLang.T("Καμία εγγραφή ακόμα."), f1, SwimTheme.Faint, new RectangleF(c.Left + pad, fy + 6 * s, c.Width - 2 * pad, 22 * s));
            }
            else
            {
                bool now = last.Open && st.Recording;
                string head = SwimLang.T("Τελευταία:") + " " + last.Start.ToString("HH:mm", CultureInfo.InvariantCulture) +
                    (last.Seconds >= 0 ? " · " + Seconds(last.Seconds) : "") + (last.Name.Length > 0 ? " · " + last.Name : "");
                Line(g, head, f1, SwimTheme.Text, new RectangleF(c.Left + pad, fy + 6 * s, c.Width - 2 * pad, 22 * s));
                string status = now ? SwimLang.T("γράφει τώρα…") : string.Join(" · ", LastStatuses(last, st.LastVideos));
                Color ink = now ? SwimTheme.Red : (Complete(last) && last.Together.Length > 0 ? SwimTheme.Green : SwimTheme.Dim);
                Line(g, status, f2, ink, new RectangleF(c.Left + pad, fy + 28 * s, c.Width - 2 * pad, 20 * s));
            }

            float bx = c.Left + pad;
            float by = c.Bottom - 36 * s;
            float bh = 24 * s;
            bx = SmallButton(g, PartTogether, last != null && last.Together.Length > 0, "▶ " + SwimLang.T("Όλα μαζί"), bx, by, bh, next, s);
            bx = SmallButton(g, PartPdf, last != null && last.Pdf.Length > 0, "PDF", bx, by, bh, next, s);
            SmallButton(g, PartTakes, true, SwimLang.T("Βίντεο GoPro"), bx, by, bh, next, s);
        }

        /// <summary>One line: the athlete now, his attempt, his place in the order; the last recording; unfold.</summary>
        private void DrawFolded(Graphics g, Rectangle r, State st, RectangleF[] next, float s)
        {
            RectangleF box = new RectangleF(r.Left + 10 * s, r.Top + 6 * s, r.Width - 20 * s, r.Height - 12 * s);
            Card(g, box, SwimTheme.Border, s);
            SwimTakeDetails d = st.Next;
            next[PartFold] = new RectangleF(box.Right - 38 * s, box.Top + (box.Height - 22 * s) / 2f, 28 * s, 22 * s);
            DrawChevron(g, next[PartFold], false, hover == PartFold, s);

            float x = box.Left + 14 * s;
            float cy = box.Top + box.Height / 2f;
            using (SolidBrush mark = new SolidBrush(SwimTheme.Accent))
                g.FillPolygon(mark, new[] { new PointF(x, cy - 6 * s), new PointF(x + 9 * s, cy), new PointF(x, cy + 6 * s) });

            x += 20 * s;
            Font labelFont = SwimCaptureWall.Display(8.5f);
            string label = SwimLang.Upper(SwimLang.T("Αθλητής τώρα"));
            float labelWidth = SwimTheme.TrackedWidth(g, label, labelFont, 0.12f);
            SwimTheme.CapsIn(g, label, labelFont, SwimTheme.Faint, new RectangleF(x, box.Top, labelWidth + 4 * s, box.Height), StringAlignment.Near, 0.12f);
            x += labelWidth + 14 * s;

            // The last recording on the right, before the arrow.
            float right = next[PartFold].Left - 14 * s;
            Font small = SwimTheme.Ui(9.5f, FontStyle.Regular);
            Attempt last = st.Last;
            if (last != null && right - x > 300 * s)
            {
                bool now = last.Open && st.Recording;
                string lastText = SwimLang.T("Τελευταία:") + " " + last.Start.ToString("HH:mm", CultureInfo.InvariantCulture) + " · " +
                    (now ? SwimLang.T("γράφει τώρα…") : string.Join(" · ", LastStatuses(last, st.LastVideos)));
                float lastWidth = Math.Min(g.MeasureString(lastText, small).Width + 4 * s, (right - x) * 0.45f);
                Color ink = now ? SwimTheme.Red : (Complete(last) && last.Together.Length > 0 ? SwimTheme.Green : SwimTheme.Dim);
                Line(g, lastText, small, ink, new RectangleF(right - lastWidth, box.Top, lastWidth, box.Height), StringAlignment.Far);
                right -= lastWidth + 18 * s;
            }

            // The athlete: his name, then the kind, his attempt and his place in the order.
            string name = d.SwimmerName ?? "";
            Font nameFont = SwimTheme.Ui(12f, FontStyle.Bold);
            if (d.IsRace || d.IsContinuous)
            {
                Line(g, d.Summary ?? "", nameFont, SwimTheme.Text, new RectangleF(x, box.Top, Math.Max(0, right - x), box.Height));
                return;
            }

            if (name.Length == 0)
            {
                Line(g, SwimLang.T("Κανένας αθλητής"), nameFont, SwimTheme.Faint, new RectangleF(x, box.Top, Math.Max(0, right - x), box.Height));
                return;
            }

            float nameWidth = Math.Min(g.MeasureString(name, nameFont).Width + 2 * s, Math.Max(0, (right - x) * 0.6f));
            Line(g, name, nameFont, SwimTheme.Text, new RectangleF(x, box.Top, nameWidth, box.Height));
            x += nameWidth + 8 * s;
            bool open = st.Recording && st.Day.Count > 0 && st.Day[st.Day.Count - 1].Open;
            int number = open ? st.Day.Count : st.Day.Count + 1;
            string rest = d.KindName + " · " + SwimLang.F($"{SwimLang.Ordinal(number)} προσπάθεια") + (d.HasOrder ? " · " + SwimLang.F($"{d.Current + 1} από {d.Queue.Count} της σειράς") : "");
            Line(g, rest, SwimTheme.Ui(10.5f, FontStyle.Regular), open ? SwimTheme.Red : SwimTheme.Dim, new RectangleF(x, box.Top, Math.Max(0, right - x), box.Height));
        }

        private static void Card(Graphics g, RectangleF r, Color border, float s)
        {
            SwimTheme.FillRounded(g, SwimTheme.Surface, r, 6 * s);
            SwimTheme.DrawRounded(g, border, r, 6 * s);
        }

        private static void Header(Graphics g, string text, Color color, RectangleF card, float s, float rightInset)
        {
            SwimTheme.CapsIn(g, SwimLang.Upper(text), SwimCaptureWall.Display(9.5f), color, new RectangleF(card.Left + 18 * s, card.Top + 10 * s, Math.Max(0, card.Width - 36 * s - rightInset), 22 * s));
        }

        private static void Line(Graphics g, string text, Font font, Color color, RectangleF box, StringAlignment align = StringAlignment.Near)
        {
            if (string.IsNullOrEmpty(text) || box.Width < 4 || box.Height < 4)
                return;

            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap) { Alignment = align, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(text, font, brush, box, format);
        }

        private static void Wrapped(Graphics g, string text, Font font, Color color, RectangleF box)
        {
            if (string.IsNullOrEmpty(text) || box.Width < 4 || box.Height < 4)
                return;

            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                g.DrawString(text, font, brush, box, format);
        }

        private static void DrawNext(Graphics g, RectangleF r, bool enabled, bool hot, string sub, bool noting, float s)
        {
            Color fill = enabled ? (hot ? SwimTheme.Mix(SwimTheme.AccentDark, SwimTheme.Accent, 0.18) : SwimTheme.AccentDark) : SwimTheme.Raised;
            SwimTheme.FillRounded(g, fill, r, 8 * s);
            using (GraphicsPath path = SwimTheme.Rounded(r, 8 * s))
            using (Pen pen = new Pen(enabled ? SwimTheme.Accent : SwimTheme.Border, 2 * s))
                g.DrawPath(pen, path);

            float size = Math.Min(26 * s, r.Height * 0.42f);
            RectangleF icon = new RectangleF(r.Left + 18 * s, r.Top + (r.Height - size) / 2f, size, size);
            IconNext(g, icon, enabled ? SwimTheme.AccentLight : SwimTheme.Faint, s);
            float tx = icon.Right + 14 * s;
            SwimTheme.CapsIn(g, SwimLang.Upper(SwimLang.T("Επόμενος αθλητής")), SwimCaptureWall.Display(13f), enabled ? SwimTheme.Text : SwimTheme.Dim,
                new RectangleF(tx, r.Top + 6 * s, r.Right - tx - 10 * s, r.Height * 0.5f), StringAlignment.Near, 0.1f);
            Line(g, sub, SwimTheme.Ui(9.5f, FontStyle.Regular), enabled || noting ? SwimTheme.AccentLight : SwimTheme.Faint,
                new RectangleF(tx, r.Top + r.Height * 0.52f, r.Right - tx - 10 * s, r.Height * 0.42f));
        }

        private static void DrawBig(Graphics g, RectangleF r, string title, string sub, bool hot, float s)
        {
            SwimTheme.FillRounded(g, hot ? SwimTheme.RaisedHover : SwimTheme.Raised, r, 8 * s);
            SwimTheme.DrawRounded(g, hot ? SwimTheme.Accent : SwimTheme.Border, r, 8 * s);
            float tx = r.Left + 18 * s;
            SwimTheme.CapsIn(g, SwimLang.Upper(title), SwimCaptureWall.Display(11f), SwimTheme.Text, new RectangleF(tx, r.Top + 6 * s, r.Right - tx - 10 * s, r.Height * 0.5f), StringAlignment.Near, 0.1f);
            Line(g, sub, SwimTheme.Ui(9f, FontStyle.Regular), SwimTheme.Dim, new RectangleF(tx, r.Top + r.Height * 0.52f, r.Right - tx - 10 * s, r.Height * 0.42f));
        }

        /// <summary>A step after «Στοπ»: its number, what, how; a box to tick when it can be chosen.</summary>
        private static void DrawStep(Graphics g, RectangleF r, int number, string title, string sub, bool on, bool ticked, bool toggle, bool hot, float s)
        {
            if (hot)
                SwimTheme.FillRounded(g, SwimTheme.RaisedHover, r, 4 * s);

            float size = Math.Min(28 * s, r.Height - 6 * s);
            RectangleF chip = new RectangleF(r.Left + 8 * s, r.Top + (r.Height - size) / 2f, size, size);
            SwimTheme.FillRounded(g, on ? SwimTheme.AccentDark : SwimTheme.Raised, chip, 4 * s);
            SwimTheme.DrawRounded(g, on ? SwimTheme.Accent : SwimTheme.Border, chip, 4 * s);
            Line(g, number.ToString(CultureInfo.InvariantCulture), SwimCaptureWall.Display(11f), on ? SwimTheme.Text : SwimTheme.Faint, chip, StringAlignment.Center);
            float tx = chip.Right + 12 * s;
            float right = r.Right - (toggle ? 32 * s : 6 * s);
            Line(g, title, SwimTheme.Ui(10.5f, FontStyle.Bold), on ? SwimTheme.Text : SwimTheme.Dim, new RectangleF(tx, r.Top, right - tx, r.Height * 0.55f));
            Line(g, sub, SwimTheme.Ui(9f, FontStyle.Regular), on ? SwimTheme.Dim : SwimTheme.Faint, new RectangleF(tx, r.Top + r.Height * 0.5f, right - tx, r.Height * 0.48f));
            if (!toggle)
                return;

            float box = 15 * s;
            RectangleF check = new RectangleF(r.Right - 10 * s - box, r.Top + (r.Height - box) / 2f, box, box);
            using (Pen pen = new Pen(ticked ? SwimTheme.Accent : SwimTheme.Dim, 1.4f * s))
                g.DrawRectangle(pen, check.X, check.Y, check.Width, check.Height);

            if (ticked)
            {
                using (Pen pen = new Pen(SwimTheme.Accent, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(check.Left + box * 0.22f, check.Top + box * 0.52f), new PointF(check.Left + box * 0.42f, check.Top + box * 0.74f), new PointF(check.Left + box * 0.8f, check.Top + box * 0.28f) });
            }
        }

        private float SmallButton(Graphics g, int part, bool shown, string text, float x, float y, float h, RectangleF[] next, float s)
        {
            if (!shown)
                return x;

            Font font = SwimCaptureWall.Display(8.5f);
            string caps = SwimLang.Upper(text);
            float w = SwimTheme.TrackedWidth(g, caps, font, 0.1f) + 22 * s;
            RectangleF r = new RectangleF(x, y, w, h);
            next[part] = r;
            bool hot = hover == part;
            SwimTheme.FillRounded(g, hot ? SwimTheme.RaisedHover : SwimTheme.Raised, r, 4 * s);
            SwimTheme.DrawRounded(g, hot ? SwimTheme.Accent : SwimTheme.Border, r, 4 * s);
            SwimTheme.CapsIn(g, caps, font, SwimTheme.Text, r, StringAlignment.Center, 0.1f);
            return r.Right + 8 * s;
        }

        /// <summary>The arrow of the folding: down to fold the panel into one line, up to open it whole.</summary>
        private static void DrawChevron(Graphics g, RectangleF r, bool down, bool hot, float s)
        {
            if (hot)
                SwimTheme.FillRounded(g, SwimTheme.RaisedHover, r, 4 * s);

            float cx = r.Left + r.Width / 2f;
            float cy = r.Top + r.Height / 2f;
            float w = 6 * s;
            float h = 3.5f * s;
            using (Pen pen = new Pen(hot ? SwimTheme.Accent : SwimTheme.Dim, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (down)
                    g.DrawLines(pen, new[] { new PointF(cx - w, cy - h), new PointF(cx, cy + h), new PointF(cx + w, cy - h) });
                else
                    g.DrawLines(pen, new[] { new PointF(cx - w, cy + h), new PointF(cx, cy - h), new PointF(cx + w, cy + h) });
            }
        }

        /// <summary>⏭: two triangles and a bar.</summary>
        private static void IconNext(Graphics g, RectangleF icon, Color ink, float s)
        {
            using (SolidBrush b = new SolidBrush(ink))
            {
                float w = icon.Width * 0.4f;
                g.FillPolygon(b, new[] { new PointF(icon.Left, icon.Top), new PointF(icon.Left + w, icon.Top + icon.Height / 2f), new PointF(icon.Left, icon.Bottom) });
                g.FillPolygon(b, new[] { new PointF(icon.Left + w, icon.Top), new PointF(icon.Left + 2 * w, icon.Top + icon.Height / 2f), new PointF(icon.Left + w, icon.Bottom) });
                g.FillRectangle(b, icon.Left + 2 * w + 0.5f * s, icon.Top, Math.Max(1.5f, icon.Width * 0.14f), icon.Height);
            }
        }
        #endregion

        #region Words
        private static string QueueName(SwimTakeDetails d, int index)
        {
            if (d.Queue == null || index < 0 || index >= d.Queue.Count || d.Queue[index] == null)
                return "";

            return d.Queue[index].Athlete ?? "";
        }

        private static string Seconds(double seconds)
        {
            return SwimLang.Decimals(seconds.ToString("0.0", CultureInfo.InvariantCulture)) + " s";
        }

        /// <summary>An attempt of the day: its place, its time, how long, where its files are.</summary>
        /// <summary>
        /// (2.56.15) The four styles in a row (the one of the next recordings lit), their parts PartStyle … PartStyle + 3; their short
        /// names when the row is narrow.
        /// </summary>
        private void DrawStyles(Graphics g, RectangleF row, string style, RectangleF[] next, float s)
        {
            string now = string.IsNullOrEmpty(style) ? "fs" : style;
            float labelWidth = 50 * s;
            SwimTheme.CapsIn(g, SwimLang.Upper(SwimLang.T("Στυλ")), SwimCaptureWall.Display(8.5f), SwimTheme.Faint, new RectangleF(row.Left, row.Top, labelWidth, row.Height),
                StringAlignment.Near, 0.12f);
            Font font = SwimTheme.Ui(10f, FontStyle.Regular), bold = SwimTheme.Ui(10f, FontStyle.Bold);
            string[] names = StyleNames(StylesWidth(g, false, s) > row.Width);

            float x = row.Left + labelWidth;
            for (int k = 0; k < DeckStyles.Length; k++)
            {
                bool on = DeckStyles[k] == now;
                int part = PartStyle + k;
                bool hot = hover == part;
                RectangleF b = new RectangleF(x, row.Top, SwimTheme.TrackedWidth(g, names[k], bold, 0) + 24 * s, row.Height);
                next[part] = b;
                SwimTheme.FillRounded(g, on ? SwimTheme.AmberDark : (hot ? SwimTheme.RaisedHover : SwimTheme.Raised), b, 4 * s);
                SwimTheme.DrawRounded(g, on ? SwimTheme.Amber : (hot ? SwimTheme.Accent : SwimTheme.Border), b, 4 * s);
                Line(g, names[k], on ? bold : font, on ? SwimTheme.Amber : (hot ? SwimTheme.Text : SwimTheme.Dim), b, StringAlignment.Center);
                x = b.Right + 6 * s;
            }
        }

        /// <summary>(2.56.15) How wide the row of the styles is, with their whole or their short names.</summary>
        private static float StylesWidth(Graphics g, bool shortly, float s)
        {
            Font bold = SwimTheme.Ui(10f, FontStyle.Bold);
            float need = 50 * s;
            foreach (string name in StyleNames(shortly))
                need += SwimTheme.TrackedWidth(g, name, bold, 0) + 24 * s + 6 * s;
            return need;
        }

        private static string[] StyleNames(bool shortly)
        {
            return shortly ? new[] { SwimLang.T("Ελ."), SwimLang.T("Υπ."), SwimLang.T("Πρ."), SwimLang.T("Πετ.") }
                : new[] { SwimLang.T("Ελεύθερο"), SwimLang.T("Ύπτιο"), SwimLang.T("Πρόσθιο"), SwimLang.T("Πεταλούδα") };
        }

        /// <summary>(2.56.15) A style in a word, small letters («πρόσθιο»); freestyle when none.</summary>
        private static string StyleWord(string style)
        {
            switch (style)
            {
                case "bk": return SwimLang.T("ύπτιο");
                case "br": return SwimLang.T("πρόσθιο");
                case "fly": return SwimLang.T("πεταλούδα");
                default: return SwimLang.T("ελεύθερο");
            }
        }

        /// <summary>(2.56.15) A row of an attempt of the day, its style in amber after its time (the parts of RowText, each in its place).</summary>
        private static void DrawRow(Graphics g, Attempt a, bool now, Font font, Color ink, RectangleF box, float s)
        {
            if (a.Style.Length == 0)
            {
                Line(g, RowText(a, now), font, ink, box);
                return;
            }

            List<string> parts = new List<string>();
            if (now)
            {
                parts.Add(SwimLang.T("γράφει τώρα…"));
            }
            else
            {
                if (a.Seconds >= 0)
                    parts.Add(Seconds(a.Seconds));
                parts.AddRange(Statuses(a));
            }

            string head = SwimLang.Ordinal(a.Number) + "  " + a.Start.ToString("HH:mm", CultureInfo.InvariantCulture) + "  ·  ";
            string word = StyleWord(a.Style);
            string rest = parts.Count > 0 ? "  ·  " + string.Join("  ·  ", parts) : "";
            float x = box.Left;
            Line(g, head, font, ink, new RectangleF(x, box.Top, box.Right - x, box.Height));
            x += SwimTheme.TrackedWidth(g, head, font, 0);
            if (x + 8 * s >= box.Right)
                return;

            Line(g, word, font, now ? ink : SwimTheme.Amber, new RectangleF(x, box.Top, box.Right - x, box.Height));
            x += SwimTheme.TrackedWidth(g, word, font, 0);
            if (rest.Length > 0 && x + 8 * s < box.Right)
                Line(g, rest, font, ink, new RectangleF(x, box.Top, box.Right - x, box.Height));
        }

        private static string RowText(Attempt a, bool now)
        {
            List<string> parts = new List<string>();
            parts.Add(SwimLang.Ordinal(a.Number) + "  " + a.Start.ToString("HH:mm", CultureInfo.InvariantCulture));
            if (now)
            {
                parts.Add(SwimLang.T("γράφει τώρα…"));
                return string.Join("  ·  ", parts);
            }

            if (a.Seconds >= 0)
                parts.Add(Seconds(a.Seconds));

            parts.AddRange(Statuses(a));
            return string.Join("  ·  ", parts);
        }

        /// <summary>Where the files of a recording are: its videos, its sensor, «όλα μαζί» and its PDF.</summary>
        private static List<string> Statuses(Attempt a)
        {
            List<string> parts = new List<string>();
            if (a.Videos > 0)
                parts.Add(a.VideosDone >= a.Videos ? SwimLang.T("βίντεο ✓") : SwimLang.F($"βίντεο {a.VideosDone}/{a.Videos}"));

            if (a.HasSensor)
                parts.Add(a.Sensor ? SwimLang.T("αισθητήρας ✓") : (a.SensorProblem ? SwimLang.T("αισθητήρας ⚠") : SwimLang.T("αισθητήρας …")));

            if (a.Together.Length > 0)
                parts.Add(SwimLang.T("«όλα μαζί» ✓"));
            else if (a.Making >= 0)
                parts.Add(SwimLang.F($"«όλα μαζί» {(int)Math.Round(a.Making * 100)} %"));
            else if (a.Problem.Length > 0)
                parts.Add(SwimLang.T("«όλα μαζί» ⚠"));

            if (a.Pdf.Length > 0)
                parts.Add(SwimLang.T("PDF ✓"));

            return parts;
        }

        /// <summary>The last recording: the cameras one by one while its videos come down by themselves, else as the rows.</summary>
        private static List<string> LastStatuses(Attempt a, List<SwimAutoVideoCamera> videos)
        {
            if (videos == null || videos.Count == 0 || videos.All(v => v.State == SwimAutoVideoState.Done))
                return Statuses(a);

            List<string> parts = videos.Select(v => v.Alias + " " + VideoState(v)).ToList();
            string video = SwimLang.T("βίντεο");
            parts.AddRange(Statuses(a).Where(p => !p.StartsWith(video, StringComparison.Ordinal)));
            return parts;
        }

        private static string VideoState(SwimAutoVideoCamera v)
        {
            switch (v.State)
            {
                case SwimAutoVideoState.Downloading:
                    return v.Total > 0 ? ((int)Math.Round(100.0 * v.Done / v.Total)).ToString(CultureInfo.InvariantCulture) + " %" : "…";
                case SwimAutoVideoState.Done:
                    return "✓";
                case SwimAutoVideoState.Waiting:
                    return SwimLang.T("αναμονή");
                case SwimAutoVideoState.Failed:
                    return "⚠";
                default:
                    return SwimLang.T("στη σειρά");
            }
        }

        private static bool Complete(Attempt a)
        {
            return a.Videos > 0 && a.VideosDone >= a.Videos && (!a.HasSensor || a.Sensor);
        }

        private bool Noting
        {
            get { return note.Length > 0 && DateTime.Now < noteUntil; }
        }

        private void Note(string message)
        {
            note = message ?? "";
            noteUntil = DateTime.Now.AddSeconds(4);
            Invalidate();
        }
        #endregion

        #region Mouse
        /// <summary>The part under a point (a Part, RowPart + the index of a row of the order), -1 for none.</summary>
        public int Hit(Point point)
        {
            for (int i = 0; i < places.Length; i++)
            {
                if (!places[i].IsEmpty && places[i].Contains(point))
                    return i;
            }

            foreach (KeyValuePair<int, RectangleF> row in rows)
            {
                if (row.Value.Contains(point))
                    return row.Key;
            }

            return -1;
        }

        /// <summary>The place of a part (empty when it is not shown), for the tests and the menus.</summary>
        public RectangleF PartPlace(int part)
        {
            if (part >= RowPart)
            {
                foreach (KeyValuePair<int, RectangleF> row in rows)
                {
                    if (row.Key == part)
                        return row.Value;
                }

                return RectangleF.Empty;
            }

            return part >= 0 && part < places.Length ? places[part] : RectangleF.Empty;
        }

        private string Tip(int part)
        {
            if (part >= RowPart)
                return state.Next.HasOrder ? SwimLang.T("Διπλό κλικ: αυτός ο αθλητής τώρα (οι επόμενες εγγραφές είναι δικές του).") : null;

            switch (part)
            {
                case PartNext: return SwimLang.T("Ο επόμενος αθλητής της σειράς: οι επόμενες εγγραφές είναι δικές του.");
                case PartDetails: return SwimLang.T("Τα στοιχεία των επόμενων εγγραφών: ο αθλητής ή η σειρά των αθλητών, στροφή ή εκκίνηση.");
                case PartFold: return Folded ? SwimLang.T("Όλος ο πίνακας του αθλητή.") : SwimLang.T("Ο πίνακας του αθλητή σε μία γραμμή (περισσότερος χώρος για τις κάμερες).");
                case PartSensor: return SwimLang.T("Ο αισθητήρας: ανοιχτός ή κλειστός, ποιος, η βαθμονόμηση.");
                case PartAutoResults: return SwimLang.T("Πάτησε για να ανοίγουν (ή όχι) μόνα τους τα δεδομένα του αισθητήρα μετά το «Στοπ».");
                case PartAutoVideos: return SwimLang.T("Πάτησε για να κατεβαίνουν (ή όχι) μόνα τους τα βίντεο με Wi-Fi μετά το «Στοπ».");
                case PartTogether: return SwimLang.T("Ανοίγει το «όλα μαζί» της τελευταίας εγγραφής στο παράθυρο «Προβολή Swim» του Kinovea.");
                case PartPdf: return SwimLang.T("Ανοίγει το PDF της τελευταίας εγγραφής.");
                case PartTakes: return SwimLang.T("Οι εγγραφές και τα βίντεό τους (από τις κάρτες ή με Wi-Fi).");
                case PartStyle:
                case PartStyle + 1:
                case PartStyle + 2:
                case PartStyle + 3:
                    return SwimLang.T("Το στυλ των επόμενων προσπαθειών (και αυτής που γράφεται τώρα).");
                default: return null;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int part = Hit(e.Location);
            if (part != hover)
            {
                hover = part;
                Cursor = part >= 0 && (part < RowPart || state.Next.HasOrder) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }

            string text = part >= 0 ? Tip(part) : null;
            if (text != tip)
            {
                tip = text;
                toolTip.SetToolTip(this, text ?? "");
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1)
            {
                hover = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left)
                return;

            try
            {
                Act(Hit(e.Location));
            }
            catch (Exception ex)
            {
                log.Error("Error after a click on the panel of the athlete.", ex);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left)
                return;

            int part = Hit(e.Location);
            if (part < RowPart || !state.Next.HasOrder)
                return;

            string message;
            SwimGoProTakes.SetCurrent(part - RowPart, out message);
            Note(message);
        }

        /// <summary>What a part does (a click).</summary>
        public void Act(int part)
        {
            string message;
            switch (part)
            {
                case PartNext:
                    SwimGoProTakes.NextInOrder(out message);
                    Note(message);
                    break;
                case PartDetails:
                    FormGoProTransfer.EditDetails(FindForm(), SwimGoProTakes.FirstAlias);
                    break;
                case PartFold:
                    SwimSensorAttempts.SetDeckFolded(!Folded);
                    Rebuild();
                    if (HeightWanted != null)
                        HeightWanted(this, EventArgs.Empty);
                    break;
                case PartSensor:
                    ShowSensorMenu();
                    break;
                case PartAutoResults:
                    SwimSensorAttempts.SetAutoResults(!SwimSensorAttempts.Settings.AutoResults);
                    break;
                case PartAutoVideos:
                    SwimSensorAttempts.SetAutoVideos(!SwimSensorAttempts.Settings.AutoVideos);
                    break;
                case PartTogether:
                    SwimKinoveaViewer.Open(state.Last != null ? state.Last.Together : "");
                    break;
                case PartPdf:
                    Open(state.Last != null ? state.Last.Pdf : "");
                    break;
                case PartTakes:
                    FormGoProTransfer.ShowWindow(FindForm());
                    break;
                case PartStyle:
                case PartStyle + 1:
                case PartStyle + 2:
                case PartStyle + 3:
                    SwimGoProTakes.SetStyle(DeckStyles[part - PartStyle]);
                    break;
            }

            Invalidate();
        }

        private void ShowSensorMenu()
        {
            ContextMenuStrip menu = SwimSensorAttempts.Menu(FindForm());
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            RectangleF place = places[PartSensor];
            menu.Show(this, new Point((int)place.Left, (int)place.Bottom), ToolStripDropDownDirection.BelowRight);
        }

        private static void Open(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;

            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception e)
            {
                log.Error("Could not open a file of the last recording.", e);
            }
        }
        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SwimGoProTakes.Changed -= Takes_Changed;
                SwimSensorAttempts.Changed -= Something_Changed;
                SwimTakeAutoVideos.Changed -= Something_Changed;
                SwimTogetherAuto.Changed -= Something_Changed;
                SwimLang.Changed -= Takes_Changed;
                timer.Stop();
                timer.Dispose();
                toolTip.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
