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
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static Kinovea.ScreenManager.SwimSensorPaint;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The data of the motion sensor of an attempt right after it (its log came down once the swimmer was out of the water),
    /// while the videos of the recording come down behind: the speed of the hips with its band, the path of the hips from the side
    /// (else the distance), the roll of the pelvis,
    /// the hips across the swim (their path in a cycle, as seen from behind), the values of the attempt. The sensor alone for now:
    /// what needs the video is an estimate, marked «≈» (set by the video when the videos are there). At the bottom the videos of the
    /// recording coming down by themselves (SwimTakeAutoVideos). It opens by itself after the stop (the menu of the sensor); one window,
    /// the latest log. Drawn on a page of 1920 × 1020, scaled to the window.
    /// </summary>
    public sealed class FormSwimSensorResults : Form
    {
        private const float PageWidth = 1920f;
        private const float PageHeight = 1020f;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static FormSwimSensorResults open;
        private static Control ui;
        private static bool installed;

        private readonly Timer timer = new Timer { Interval = 400 };
        private Model model;
        private string loading = "";
        private volatile bool dirty;
        private readonly List<KeyValuePair<RectangleF, Action>> links = new List<KeyValuePair<RectangleF, Action>>();

        // (2.55.0) What «⏭ Επόμενος αθλητής» of the header said, for a few seconds.
        private string nextNote = "";
        private DateTime nextNoteUntil = DateTime.MinValue;
        private float scale = 1f;
        private PointF shift = PointF.Empty;

        #region Entry points
        /// <summary>The window opens by itself when the log of a recording came down (once; `control` gives the thread of the screens).</summary>
        public static void Install(Control control)
        {
            ui = control;
            if (installed)
                return;

            installed = true;

            // (2.55.0) «All together» made by itself after the videos, opened in the window of the videos of Kinovea when made: not over
            // a recording, nor an older one over a newer (its link stays in the window of the data of the sensor).
            SwimTogetherAuto.Install();
            SwimTogetherAuto.Made += (takeId, path) =>
            {
                Control c = ui;
                if (c == null || !SwimSensorAttempts.Settings.AutoResults)
                    return;

                try
                {
                    if (c.IsHandleCreated && !c.IsDisposed)
                    {
                        c.BeginInvoke(new Action(() =>
                        {
                            if (SwimGoProTakes.AnyRecording() || !Latest(takeId))
                            {
                                log.InfoFormat("«All together» of {0} made, not opened by itself (a camera records, or a newer recording).", takeId);
                                return;
                            }

                            OpenVideo(path);
                        }));
                    }
                }
                catch (InvalidOperationException)
                {
                    // The screens are closing.
                }
            };

            SwimSensorAttempts.Saved += (takeId, path) =>
            {
                Control c = ui;
                if (c == null || !SwimSensorAttempts.Settings.AutoResults)
                    return;

                try
                {
                    if (c.IsHandleCreated && !c.IsDisposed)
                        c.BeginInvoke(new Action(() => ShowLog(c.FindForm(), path, takeId)));
                }
                catch (InvalidOperationException)
                {
                    // The screens are closing.
                }
            };
        }

        /// <summary>(2.55.0) The recording is the latest (none started after it).</summary>
        private static bool Latest(string takeId)
        {
            SwimTake latest = SwimGoProTakes.Takes.Where(t => !t.IsPart).OrderBy(t => t.Start).LastOrDefault();
            return latest == null || latest.Id == takeId;
        }

        /// <summary>
        /// (2.55.0) A video in Kinovea, in the window of the videos of the recordings «Προβολή Swim» (the screens of the cameras stay as
        /// they are in theirs); in the player of videos of Windows only when Kinovea cannot be started.
        /// </summary>
        public static void OpenVideo(string path)
        {
            SwimKinoveaViewer.Open(path);
        }

        /// <summary>The data of a log (its recording found by its path).</summary>
        public static void ShowLog(IWin32Window owner, string path)
        {
            ShowLog(owner, path, null);
        }

        public static void ShowLog(IWin32Window owner, string path, string takeId)
        {
            if (string.IsNullOrEmpty(path))
                return;

            if (open == null || open.IsDisposed)
            {
                open = new FormSwimSensorResults();
                Form o = owner as Form;
                Rectangle area = Screen.FromPoint(o != null ? new Point(o.Left + o.Width / 2, o.Top + o.Height / 2) : Cursor.Position).WorkingArea;
                int w = (int)(area.Width * 0.92), h = (int)(area.Height * 0.92);
                open.StartPosition = FormStartPosition.Manual;
                open.Bounds = new Rectangle(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);
                if (owner != null)
                    open.Show(owner);
                else
                    open.Show();
            }
            else if (!open.Visible)
            {
                open.Show();
            }

            if (open.WindowState == FormWindowState.Minimized)
                open.WindowState = FormWindowState.Normal;

            open.OpenLog(path, takeId);
            open.Activate();
        }
        #endregion

        private FormSwimSensorResults()
        {
            Text = SwimLang.T("Δεδομένα αισθητήρα");
            BackColor = SwimTheme.Back;
            ForeColor = SwimTheme.Text;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            ResizeRedraw = true;
            KeyPreview = true;
            MinimumSize = new Size(960, 560);
            ShowInTaskbar = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            timer.Tick += (s, e) =>
            {
                if (!dirty)
                    return;

                dirty = false;
                Invalidate();
            };
            timer.Start();
            SwimTakeAutoVideos.Changed += Downloads_Changed;
            SwimTogetherAuto.Changed += Downloads_Changed;
            SwimGoProTakes.Changed += Takes_Changed;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { SwimTheme.DarkTitleBar(Handle); }
            catch (Exception) { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SwimTakeAutoVideos.Changed -= Downloads_Changed;
                SwimTogetherAuto.Changed -= Downloads_Changed;
                SwimGoProTakes.Changed -= Takes_Changed;
                timer.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
                return;
            }

            base.OnKeyDown(e);
        }

        private void Downloads_Changed()
        {
            dirty = true;
        }

        private void Takes_Changed(object sender, EventArgs e)
        {
            dirty = true;
        }

        /// <summary>The data of a log, read and analysed away from the screens.</summary>
        private void OpenLog(string path, string takeId)
        {
            loading = path;
            model = null;
            Invalidate();
            Task.Run(() => Model.Make(path, takeId)).ContinueWith(t =>
            {
                Model m = t.IsFaulted ? Model.Failed(path, takeId, t.Exception) : t.Result;
                try
                {
                    if (IsDisposed || !IsHandleCreated)
                        return;

                    BeginInvoke(new Action(() =>
                    {
                        if (loading != path)
                            return;

                        model = m;
                        Invalidate();
                    }));
                }
                catch (InvalidOperationException)
                {
                    // Closed meanwhile.
                }
            });
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            PointF p = new PointF((e.X - shift.X) / scale, (e.Y - shift.Y) / scale);
            foreach (KeyValuePair<RectangleF, Action> link in links.ToList())
            {
                if (!link.Key.Contains(p))
                    continue;

                try { link.Value(); }
                catch (Exception ex) { log.Error("A link of the window of the sensor.", ex); }
                break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF((e.X - shift.X) / scale, (e.Y - shift.Y) / scale);
            Cursor = links.Any(l => l.Key.Contains(p)) ? Cursors.Hand : Cursors.Default;
        }

        /// <summary>A text that can be clicked (the page's place of it kept for the mouse).</summary>
        private void Link(Graphics g, string text, Font font, Color color, float x, float y, Action action)
        {
            SizeF s = g.MeasureString(text, font);
            Say(g, text, font, color, x, y);
            links.Add(new KeyValuePair<RectangleF, Action>(new RectangleF(x, y, s.Width, s.Height), action));
        }

        #region Drawing
        protected override void OnPaint(PaintEventArgs e)
        {
            Draw(e.Graphics, ClientSize, model);
        }

        /// <summary>
        /// (2.55.0) The page of a recording drawn into a picture of 1920 × 1020 (the checks of the build, on fictional attempts): the
        /// sensor alone, as right after the stop. `bytes`: the size of its log; `who`: the name shown; `cameras`: the downloads shown.
        /// </summary>
        public static void Picture(SwimImuRecording recording, string style, double horn, long bytes, string who, IList<SwimAutoVideoCamera> cameras, string file)
        {
            Model m = Model.Of(recording, style, horn, "", bytes);
            m.Who = who ?? "";
            m.Cameras = cameras != null ? cameras.Select(c => c.Copy()).ToList() : null;
            using (FormSwimSensorResults form = new FormSwimSensorResults())
            using (Bitmap b = new Bitmap((int)PageWidth, (int)PageHeight))
            {
                using (Graphics g = Graphics.FromImage(b))
                    form.Draw(g, b.Size, m);
                b.Save(file, ImageFormat.Png);
            }
        }

        private void Draw(Graphics g, Size size, Model m)
        {
            g.Clear(SwimTheme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            scale = Math.Min(size.Width / PageWidth, size.Height / PageHeight);
            if (scale <= 0)
                return;

            shift = new PointF((size.Width - PageWidth * scale) / 2f, (size.Height - PageHeight * scale) / 2f);
            g.TranslateTransform(shift.X, shift.Y);
            g.ScaleTransform(scale, scale);
            links.Clear();

            if (m == null)
            {
                Centered(g, SwimLang.T("φορτώνει τα δεδομένα του αισθητήρα…"), Px(22), SwimTheme.Dim);
                return;
            }

            if (!string.IsNullOrEmpty(m.Problem))
            {
                Header(g, m);
                Centered(g, m.Problem, Px(20), SwimTheme.Warn);
                Downloads(g, m);
                return;
            }

            try
            {
                Header(g, m);
                Values(g, m);
                if (m.A.SpeedKnown)
                {
                    SpeedChart(g, m);
                    if (!PathChart(g, m))
                        DistanceChart(g, m);
                }
                else
                {
                    // (2.55.7) No distance of the video yet: how the speed changes and the path of the hips in time; the m/s and the metres
                    // with the clicks of the analysis.
                    ChangeChart(g, m);
                    HeightChart(g, m);
                }

                RollChart(g, m);
                Hips(g, m);
                Downloads(g, m);
            }
            catch (Exception ex)
            {
                log.Error("The window of the data of the sensor could not be drawn.", ex);
            }
        }

        private void Header(Graphics g, Model m)
        {
            SwimTake take = m.Take;

            // (2.55.0) The attempt: its number among those of the athlete that day, and its kind.
            string attempt = SwimLang.Upper(SwimLang.T("Προσπάθεια"));
            if (take != null)
            {
                if (take.Details != null && !take.Details.IsRace)
                {
                    string swimmer = take.Details.SwimmerName;
                    if (swimmer.Length > 0)
                        attempt += " " + (SwimGoProTakes.AttemptsBefore(swimmer, take.Start, take.Start) + 1).ToString(CultureInfo.InvariantCulture);

                    attempt += " · " + SwimLang.Upper(take.Details.KindName);
                }

                attempt += " · " + take.Start.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            }

            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, attempt, Px(13, FontStyle.Bold), amber, 24, 18, 0.16f);

            string who = !string.IsNullOrEmpty(m.Who) ? m.Who :
                take != null && take.Details != null && !string.IsNullOrWhiteSpace(take.Details.Athlete) ? take.Details.Athlete.Trim() : Path.GetFileNameWithoutExtension(m.Path);
            Say(g, who, Display(32), SwimTheme.Text, 24, 36);
            NextAthlete(g, 24 + Width(g, who, Display(32)));
            string what = m.Describe();
            Say(g, what, Px(15), SwimTheme.Dim, 24, 80);

            // The chip: the sensor alone for now, or the videos are there.
            bool videos = take != null && take.AllDone;
            string chip = videos ? SwimLang.Upper(SwimLang.T("Τα βίντεο είναι στον υπολογιστή")) : "≈  " + SwimLang.Upper(SwimLang.T("Μόνο αισθητήρας για τώρα"));
            Color c = videos ? SwimTheme.Green : SwimTheme.Warn;
            Font cf = Px(12.5f, FontStyle.Bold);
            float cw = SwimTheme.TrackedWidth(g, chip, cf, 0.12f);
            RectangleF chipBox = new RectangleF(760, 30, cw + 32, 32);
            using (GraphicsPath path = SwimTheme.Rounded(chipBox, 16))
            using (SolidBrush fill = new SolidBrush(videos ? Color.FromArgb(8, 40, 34) : Color.FromArgb(40, 30, 8)))
            using (Pen pen = new Pen(c))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            using (SolidBrush b = new SolidBrush(c))
                SwimTheme.Tracked(g, chip, cf, b, chipBox.X + 16, chipBox.Y + 8, 0.12f);
            Say(g, videos ? SwimLang.T("Τα «≈» γίνονται ακριβή με το βίντεο: «όλα μαζί».") : SwimLang.T("Ό,τι έχει «≈» διορθώνεται με το βίντεο, μόλις έρθει."), Px(14), SwimTheme.Dim, 760, 74);

            if (double.IsNaN(m.Time))
                return;

            string big = m.Time.ToString("0.0", CultureInfo.InvariantCulture) + " s";
            Font bf = Light(60);
            float bx = PageWidth - 24 - Width(g, big, bf);
            Say(g, big, bf, SwimTheme.Text, bx, 4);
            Font af = Light(40);
            Say(g, "≈", af, SwimTheme.Warn, bx - Width(g, "≈", af) - 8, 18);
            string label = SwimLang.Upper(m.FromHorn ? SwimLang.T("Από το σήμα ως το άγγιγμα") : SwimLang.T("Από την πρώτη κίνηση ως το άγγιγμα"));
            Font lf = Px(11, FontStyle.Bold);
            using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                SwimTheme.Tracked(g, label, lf, dim, PageWidth - 24 - SwimTheme.TrackedWidth(g, label, lf, 0.14f), 84, 0.14f);
        }

        /// <summary>
        /// (2.55.0) «⏭ Επόμενος αθλητής» in the header, with an order of athletes one at a time: who comes next (or what the press did,
        /// for a few seconds). `nameEnd`: where the name of the athlete ends.
        /// </summary>
        private void NextAthlete(Graphics g, float nameEnd)
        {
            SwimTakeDetails order = SwimGoProTakes.Next;
            if (!order.HasOrder)
                return;

            int place = Math.Max(0, Math.Min(order.Queue.Count - 1, order.Current));
            string sub = DateTime.UtcNow < nextNoteUntil && nextNote.Length > 0 ? nextNote :
                place + 1 < order.Queue.Count ?
                string.Format(CultureInfo.InvariantCulture, SwimLang.T("μετά: {0} · {1} από {2}"), order.Queue[place + 1].Athlete, place + 2, order.Queue.Count) :
                SwimLang.T("τέλος της σειράς");

            float w = 390, h = 54;
            float x = Math.Max(300, nameEnd + 36);
            if (x + w > 740)
                w = Math.Max(300, 740 - x);

            RectangleF box = new RectangleF(x, 16, w, h);
            float cut = 8;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(new[] { new PointF(box.Left + cut, box.Top), new PointF(box.Right, box.Top), new PointF(box.Right, box.Bottom - cut),
                    new PointF(box.Right - cut, box.Bottom), new PointF(box.Left, box.Bottom), new PointF(box.Left, box.Top + cut) });
                using (SolidBrush fill = new SolidBrush(SwimTheme.AccentDark))
                using (Pen pen = new Pen(SwimTheme.Accent, 2f))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }
            }

            // ⏭: two triangles and a bar.
            RectangleF icon = new RectangleF(box.Left + 16, box.Top + 15, 26, 24);
            using (SolidBrush b = new SolidBrush(SwimTheme.AccentLight))
            {
                float tw = icon.Width * 0.4f;
                g.FillPolygon(b, new[] { new PointF(icon.Left, icon.Top), new PointF(icon.Left + tw, icon.Top + icon.Height / 2f), new PointF(icon.Left, icon.Bottom) });
                g.FillPolygon(b, new[] { new PointF(icon.Left + tw, icon.Top), new PointF(icon.Left + 2 * tw, icon.Top + icon.Height / 2f), new PointF(icon.Left + tw, icon.Bottom) });
                g.FillRectangle(b, icon.Left + 2 * tw + 1, icon.Top, 3.5f, icon.Height);
            }

            using (SolidBrush ink = new SolidBrush(SwimTheme.Text))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Επόμενος αθλητής")), Px(18, FontStyle.Bold), ink, icon.Right + 12, box.Top + 6, 0.10f);
            Say(g, sub, Px(13.5f), SwimTheme.AccentLight, icon.Right + 13, box.Top + 31);
            links.Add(new KeyValuePair<RectangleF, Action>(box, () =>
            {
                string message;
                SwimGoProTakes.NextInOrder(out message);
                nextNote = message ?? "";
                nextNoteUntil = DateTime.UtcNow.AddSeconds(4);
                Invalidate();
            }));
        }

        private void Values(Graphics g, Model m)
        {
            SwimImuAnalysis a = m.A;
            RectangleF box = new RectangleF(24, 112, PageWidth - 48, 82);
            Card(g, box, SwimTheme.Surface, SwimTheme.Border);
            string error = !double.IsNaN(a.SpeedError) ? "± " + a.SpeedError.ToString("0.00", CultureInfo.InvariantCulture) : "";
            string lengthError = !double.IsNaN(a.SpeedError) && a.StrokeRate > 0 ? "± " + (a.SpeedError / (a.StrokeRate / 60)).ToString("0.00", CultureInfo.InvariantCulture) : "";
            List<Tile> tiles = new List<Tile>
            {
                new Tile(SwimLang.T("Μέγιστη ταχύτητα"), Num(a.MaxSpeed, "0.00"), "m/s", false, SwimLang.T("στην εκκίνηση")),
                new Tile(SwimLang.T("Ταχύτητα κολύμβησης"), Num(m.SwimSpeed, "0.00"), "m/s", true, error),
                new Tile(SwimLang.T("Συχνότητα"), Num(a.StrokeRate, "0.0"), SwimLang.T("κ/λ"), false, ""),
                new Tile(SwimLang.T("Χεριές"), m.Strokes > 0 ? m.Strokes.ToString(CultureInfo.InvariantCulture) : "–", "", false, ""),
                new Tile(SwimLang.T("Μήκος κύκλου"), Num(a.CycleLength, "0.00"), "m", true, lengthError),
                new Tile(SwimLang.T("Διακύμανση ταχ."), Num(a.SpeedVariation, "0"), "%", false, SwimLang.T("μέσα στον κύκλο")),
                new Tile(SwimLang.T("Υποβρύχια"), Num(m.Under, "0.00"), "s", false, a.Kicks.Count > 0 ? a.Kicks.Count.ToString(CultureInfo.InvariantCulture) + " " + SwimLang.T("κτυπήματα") : ""),
                new Tile(SwimLang.T("Ρολάρισμα Α / Δ"), !double.IsNaN(a.RollLeft) && !double.IsNaN(a.RollRight) ? Math.Round(a.RollLeft).ToString(CultureInfo.InvariantCulture) + " / " + Math.Round(a.RollRight).ToString(CultureInfo.InvariantCulture) : "–", "°", false,
                    !double.IsNaN(a.RollLeft) && !double.IsNaN(a.RollRight) ? SwimLang.T("διαφορά") + " " + Math.Abs(Math.Round(a.RollLeft - a.RollRight)).ToString(CultureInfo.InvariantCulture) + "°" : "")
            };

            float cw = (box.Width - 40) / tiles.Count;
            Font labelFont = Px(10.5f, FontStyle.Bold), valueFont = Light(32), approxFont = Light(26), unitFont = Px(12.5f), subFont = Px(11.5f);
            for (int k = 0; k < tiles.Count; k++)
            {
                Tile t = tiles[k];
                float x = box.X + 20 + k * cw;
                using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                    SwimTheme.Tracked(g, SwimLang.Upper(t.Label), labelFont, dim, x, box.Y + 12, 0.1f);
                float xx = x;
                if (t.Estimate && t.Value != "–")
                {
                    Say(g, "≈", approxFont, SwimTheme.Warn, xx, box.Y + 32);
                    xx += Width(g, "≈", approxFont) + 4;
                }

                Say(g, t.Value, valueFont, SwimTheme.Text, xx, box.Y + 26);
                float end = xx + Width(g, t.Value, valueFont) + 4;
                if (!string.IsNullOrEmpty(t.Unit))
                {
                    Say(g, t.Unit, unitFont, SwimTheme.Dim, end, box.Y + 50);
                    end += Width(g, t.Unit, unitFont) + 10;
                }
                else
                {
                    end += 6;
                }

                if (!string.IsNullOrEmpty(t.Sub) && t.Value != "–")
                    Say(g, t.Sub, subFont, t.Estimate ? SwimTheme.Warn : SwimTheme.Faint, end, box.Y + 51);
                if (k > 0)
                {
                    using (Pen p = new Pen(SwimTheme.GridLine))
                        g.DrawLine(p, x - 12, box.Y + 14, x - 12, box.Bottom - 14);
                }
            }
        }

        private void SpeedChart(Graphics g, Model m)
        {
            SwimImuAnalysis a = m.A;
            string unit = "m/s  ·  " + SwimLang.T("η σκιά: η ακρίβεια") + (!double.IsNaN(a.SpeedError) ? " (" + SwimLang.T("μόνο αισθητήρας") + " ± " + a.SpeedError.ToString("0.00", CultureInfo.InvariantCulture) + ")" : "");
            double top = Math.Max(3, Math.Ceiling(Max(a.Speed, m.Origin, m.End) + 0.5));
            SwimPlot p = Chart(g, new RectangleF(24, 206, 1198, 342), SwimLang.T("Ταχύτητα"), unit, null, m, 0, top, 1, v => v.ToString("0", CultureInfo.InvariantCulture), false);

            // ≈ The distances (the head), then the events.
            foreach (KeyValuePair<int, double> d in m.Splits)
            {
                if (d.Key >= 25 || double.IsNaN(d.Value))
                    continue;

                float x = p.X(d.Value);
                Dashed(g, x, p.Area.Top, p.Area.Bottom, Color.FromArgb(52, 76, 90));
                string s = "≈ " + d.Key.ToString(CultureInfo.InvariantCulture) + " m";
                Font f = Px(11, FontStyle.Bold);
                Say(g, s, f, SwimTheme.Warn, x - Width(g, s, f) / 2, p.Area.Bottom - 18);
            }

            Event(g, p, m, a.Release, SwimLang.T("Αποδέσμευση"), 0);
            Event(g, p, m, a.Entry, SwimLang.T("Είσοδος"), 1);
            Event(g, p, m, a.Breakout, SwimLang.T("Έξοδος"), 0);
            Event(g, p, m, a.Touch, SwimLang.T("Άγγιγμα"), 0);

            List<PointF> hi = new List<PointF>(), lo = new List<PointF>();
            bool band = a.SpeedSigma.Length == a.T.Length;
            List<PointF> curve = new List<PointF>();
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = a.T[i] - m.Origin;
                if (t < p.T0 || a.T[i] > m.End)
                    continue;

                curve.Add(new PointF(p.X(t), p.Y(a.Speed[i])));
                if (band && a.SpeedSigma[i] > 0)
                {
                    hi.Add(new PointF(p.X(t), p.Y(a.Speed[i] + a.SpeedSigma[i])));
                    lo.Add(new PointF(p.X(t), p.Y(a.Speed[i] - a.SpeedSigma[i])));
                }
            }

            if (hi.Count > 2)
                Band(g, hi, lo, Color.FromArgb(58, SwimTheme.Accent));
            Curve(g, curve, SwimTheme.AccentPale, 2, true, p.Area.Bottom);

            // The arm strokes on the axis; the highest speed.
            using (Pen stroke = new Pen(SwimTheme.Amber, 2))
            {
                foreach (double s in a.Strokes)
                {
                    if (s > m.End)
                        continue;

                    float x = p.X(s - m.Origin);
                    g.DrawLine(stroke, x, p.Area.Bottom - 6, x, p.Area.Bottom);
                }
            }

            Say(g, "| " + SwimLang.T("χεριές"), Px(11), SwimTheme.Amber, p.Area.Right - 120, p.Area.Top + 2);
            int top1 = -1;
            for (int i = 0; i < a.T.Length; i++)
            {
                if (a.T[i] <= m.End && (top1 < 0 || a.Speed[i] > a.Speed[top1]))
                    top1 = i;
            }

            if (top1 >= 0)
            {
                float x = p.X(a.T[top1] - m.Origin), y = p.Y(a.Speed[top1]);
                using (Pen ring = new Pen(SwimTheme.Amber, 2))
                    g.DrawEllipse(ring, x - 5, y - 5, 10, 10);
                Say(g, SwimLang.T("μέγιστη") + " " + a.Speed[top1].ToString("0.00", CultureInfo.InvariantCulture), Px(13, FontStyle.Bold), SwimTheme.Amber, x + 12, y + 8);
            }

            // ≈ The speed of the swim (its mean).
            if (!double.IsNaN(m.SwimSpeed) && !double.IsNaN(a.Breakout))
            {
                float x0 = p.X(a.Breakout + 0.7 - m.Origin), x1 = p.X(m.End - 0.1 - m.Origin), y = p.Y(m.SwimSpeed) - 34;
                using (Pen dash = new Pen(Color.FromArgb(150, 112, 40)) { DashStyle = DashStyle.Dash })
                    g.DrawLine(dash, x0, y, x1, y);
                string s = SwimLang.T("κολύμβηση") + " ≈ " + m.SwimSpeed.ToString("0.00", CultureInfo.InvariantCulture) + " m/s";
                Font f = Px(13, FontStyle.Bold);
                Say(g, s, f, SwimTheme.Amber, (x0 + x1) / 2 - Width(g, s, f) / 2, y - 22);
            }
        }

        /// <summary>
        /// (2.55.7) Without a distance of the video: how the speed changes at each moment (m/s²: over 0 it gains, under 0 it loses), its
        /// gains green and its losses amber from the 0 to the line, the events, the strokes.
        /// </summary>
        private void ChangeChart(Graphics g, Model m)
        {
            SwimImuAnalysis a = m.A;
            double top = 10;
            List<KeyValuePair<double, double>> values = new List<KeyValuePair<double, double>>();
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = a.T[i] - m.Origin;
                if (t < 0 || a.T[i] > m.End)
                    continue;

                double c = a.ChangeAt(a.T[i]);
                if (double.IsNaN(c))
                    continue;

                values.Add(new KeyValuePair<double, double>(t, c));
                top = Math.Max(top, Math.Abs(c));
            }

            top = Math.Ceiling(top / 10) * 10;
            SwimPlot p = Chart(g, new RectangleF(24, 206, 1198, 342), SwimLang.T("Μεταβολή ταχύτητας"),
                "m/s²  ·  " + SwimLang.T("πάνω από το 0 κερδίζει, κάτω χάνει") + "  ·  " + SwimLang.T("τα m/s και τα μέτρα με τα κλικ της ανάλυσης"), null, m, -top, top, top > 30 ? 20 : 10,
                v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true);
            Event(g, p, m, a.Release, SwimLang.T("Αποδέσμευση"), 0);
            Event(g, p, m, a.Entry, SwimLang.T("Είσοδος"), 1);
            Event(g, p, m, a.Breakout, SwimLang.T("Έξοδος"), 0);
            float y0 = p.Y(0);
            using (Pen gain = new Pen(Color.FromArgb(150, SwimTheme.Green), 2.5f))
            using (Pen loss = new Pen(Color.FromArgb(150, SwimTheme.Amber), 2.5f))
            {
                foreach (KeyValuePair<double, double> v in values)
                {
                    float x = p.X(v.Key), y = p.Y(v.Value);
                    if (Math.Abs(y - y0) >= 1)
                        g.DrawLine(v.Value >= 0 ? gain : loss, x, y0, x, y);
                }
            }

            Curve(g, values.Select(v => new PointF(p.X(v.Key), p.Y(v.Value))).ToList(), SwimTheme.AccentPale, 2, false, 0);
            using (Pen stroke = new Pen(SwimTheme.Amber, 2))
            {
                foreach (double s in a.Strokes)
                {
                    if (s > m.End)
                        continue;

                    float x = p.X(s - m.Origin);
                    g.DrawLine(stroke, x, p.Area.Bottom - 6, x, p.Area.Bottom);
                }
            }
        }

        /// <summary>
        /// (2.55.7) Without a distance of the video: the path of the hips in time, their height from the signal (cm: the dive, the deepest
        /// point, the breakout, the level of the swim).
        /// </summary>
        private void HeightChart(Graphics g, Model m)
        {
            SwimImuAnalysis a = m.A;
            int n = a.T.Length;
            double low = -50, high = 50;
            for (int i = 0; i < n && i < a.Height.Length; i++)
            {
                if (double.IsNaN(a.Height[i]) || a.T[i] > m.End)
                    continue;

                low = Math.Min(low, a.Height[i] * 100);
                high = Math.Max(high, a.Height[i] * 100);
            }

            low = Math.Floor(low / 50) * 50;
            high = Math.Ceiling(high / 50) * 50;
            string deepest = !double.IsNaN(a.Deepest) ? SwimLang.T("βαθύτερα") + " " + (a.Deepest * 100).ToString("0", CultureInfo.InvariantCulture) + " cm" : null;
            SwimPlot p = Chart(g, new RectangleF(24, 560, 1198, 234), SwimLang.T("Τροχιά ισχίου"), "cm  ·  " + SwimLang.T("πάνω - κάτω από το σήμα · στην απόσταση με τα κλικ"), deepest, m, low, high, 50,
                v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true);
            Event(g, p, m, a.Entry, SwimLang.T("Είσοδος"), 0);
            Event(g, p, m, a.Breakout, SwimLang.T("Έξοδος"), 0);
            List<PointF> part = new List<PointF>();
            using (Pen pen = new Pen(SwimTheme.AccentPale, 2.5f) { LineJoin = LineJoin.Round })
            {
                for (int i = 0; i < n && i < a.Height.Length; i += 2)
                {
                    double t = a.T[i] - m.Origin;
                    bool inside = t >= 0 && a.T[i] <= m.End && !double.IsNaN(a.Height[i]);
                    if (inside)
                        part.Add(new PointF(p.X(t), p.Y(a.Height[i] * 100)));
                    if ((!inside || i + 2 >= n) && part.Count > 1)
                        g.DrawLines(pen, part.ToArray());
                    if (!inside)
                        part.Clear();
                }
            }
        }

        private void DistanceChart(Graphics g, Model m)
        {
            SwimImuAnalysis a = m.A;
            SwimPlot p = Chart(g, new RectangleF(24, 560, 1198, 234), SwimLang.T("Απόσταση"), "m  ·  " + SwimLang.T("από τον τοίχο της εκκίνησης (το κεφάλι)"), null, m, 0, 25, 5,
                v => v.ToString("0", CultureInfo.InvariantCulture), false);
            List<PointF> curve = new List<PointF>();
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = a.T[i] - m.Origin;
                if (t < p.T0 || a.T[i] > m.End || a.T[i] < a.Motion)
                    continue;

                curve.Add(new PointF(p.X(t), p.Y(a.Distance[i] + m.HeadOffset)));
            }

            Curve(g, curve, SwimTheme.AccentPale, 2, false, p.Area.Bottom);
            Font f = Px(12.5f, FontStyle.Bold);
            using (SolidBrush dot = new SolidBrush(SwimTheme.Amber))
            {
                foreach (KeyValuePair<int, double> d in m.Splits)
                {
                    if (double.IsNaN(d.Value))
                        continue;

                    float x = p.X(d.Value), y = p.Y(d.Key);
                    g.FillEllipse(dot, x - 4, y - 4, 8, 8);
                    Say(g, "≈ " + d.Value.ToString("0.0", CultureInfo.InvariantCulture) + " s", f, SwimTheme.Amber, x + 9, y + 2);
                }
            }

            Say(g, SwimLang.T("με το βίντεο: ακριβώς στα 5 · 10 · 15 · 20 · 25 μ."), Px(12.5f), SwimTheme.Dim, p.Area.Left + 12, p.Area.Top + 2);
        }

        /// <summary>
        /// (2.55.0) The path of the hips from the side, in the place of the distance (mockup P6): their height from where they were at
        /// the signal (else at the first movement; m) over how far they went forward from there (≈ m: the sensor alone), the surface
        /// (≈: a little over their level in the swim), the block of a dive, the signal, the hips into the water, the deepest point and
        /// the breakout; from the breakout on, the level of the swim with the up and down of each cycle. False, nothing drawn, without
        /// a path (the distance is drawn instead).
        /// </summary>
        private bool PathChart(Graphics g, Model m)
        {
            SwimImuAnalysis a = m.A;
            int n = a.T.Length;
            if (a.Height.Length != n || a.Distance.Length != n || double.IsNaN(a.SwimLevel) || double.IsNaN(a.Deepest) || double.IsNaN(a.DeepestTime))
                return false;

            List<int> path = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (!double.IsNaN(a.Height[i]) && a.T[i] <= m.End)
                    path.Add(i);
            }

            if (path.Count < 20)
                return false;

            double surface = a.SwimLevel + SwimImuAnalysis.SwimUnderSurface;
            bool dive = !double.IsNaN(a.Entry) && surface <= -0.25;
            double blockTop = Math.Min(surface + 0.75, -0.25);
            double high = Math.Max(0, path.Max(i => a.Height[i])), low = Math.Min(surface, path.Min(i => a.Height[i]));
            if (dive)
                high = Math.Max(high, blockTop);
            double maxX = path.Max(i => a.Distance[i]);

            RectangleF box = new RectangleF(24, 560, 1198, 234);
            Card(g, box, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
            string caps = SwimLang.Upper(SwimLang.T("Τροχιά ισχίου"));
            Font tf = Px(13, FontStyle.Bold);
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, caps, tf, amber, box.X + 18, box.Y + 12, 0.14f);
            string unit = SwimLang.T("από το πλάι") + "  ·  " + (m.FromHorn ? SwimLang.T("0: το ισχίο στο σήμα") : SwimLang.T("0: το ισχίο στην πρώτη κίνηση")) +
                "  ·  " + SwimLang.T("ύψος m, απόσταση ≈ m");
            Say(g, unit, Px(13), SwimTheme.Dim, box.X + 18 + SwimTheme.TrackedWidth(g, caps, tf, 0.14f) + 12, box.Y + 10);

            // How far down: from the signal, and ≈ under the surface.
            string right = string.Format(m.FromHorn ? SwimLang.T("{0} m κάτω από το σήμα") : SwimLang.T("{0} m κάτω από την αρχή"), (-a.Deepest).ToString("0.00", CultureInfo.InvariantCulture));
            if (surface - a.Deepest > 0.02)
                right += "  ·  " + string.Format(SwimLang.T("≈ {0} m κάτω από την επιφάνεια"), (surface - a.Deepest).ToString("0.00", CultureInfo.InvariantCulture));
            Font rf = Px(13, FontStyle.Bold);
            Say(g, right, rf, SwimTheme.Text, box.Right - 18 - Width(g, right, rf), box.Y + 10);

            // The scales: room over the highest and under the lowest for the names of the marks.
            RectangleF area = new RectangleF(box.X + 64, box.Y + 40, box.Width - 84, box.Height - 70);
            const float topRoom = 30f, bottomRoom = 26f;
            double perMetre = (area.Height - topRoom - bottomRoom) / Math.Max(0.5, high - low);
            double y0 = high + topRoom / perMetre, y1 = low - bottomRoom / perMetre;
            double x0 = dive ? -1.3 : -0.4, x1 = Math.Max(5, Math.Ceiling(maxX / 5 - 1e-9) * 5);
            Func<double, float> X = x => area.Left + (float)((x - x0) / (x1 - x0) * area.Width);
            Func<double, float> Y = y => area.Top + (float)((y0 - y) / (y0 - y1) * area.Height);

            // The water under the surface, the grid, the axes.
            float ys = Y(surface);
            if (ys < area.Bottom)
            {
                using (SolidBrush water = new SolidBrush(Color.FromArgb(11, 33, 50)))
                    g.FillRectangle(water, area.Left, Math.Max(area.Top, ys), area.Width, area.Bottom - Math.Max(area.Top, ys));
            }

            Font sf = Px(11);
            double step = y0 - y1 > 4 ? 1.0 : 0.5;
            using (Pen grid = new Pen(SwimTheme.GridLine))
            using (Pen zeroLine = new Pen(Color.FromArgb(40, 90, 110)))
            {
                for (double v = Math.Ceiling(y1 / step) * step; v <= y0 + 1e-9; v += step)
                {
                    float gy = Y(v);
                    bool zero = Math.Abs(v) < 1e-9;
                    g.DrawLine(zero ? zeroLine : grid, area.Left, gy, area.Right, gy);
                    string s = zero ? "0" : (v > 0 ? "+" : "") + v.ToString("0.0", CultureInfo.InvariantCulture);
                    Say(g, s, sf, SwimTheme.Dim, area.Left - 8 - Width(g, s, sf), gy - 8);
                }
            }

            using (Pen tick = new Pen(SwimTheme.Faint))
            {
                for (double metres = 0; metres <= x1 + 1e-9; metres += 5)
                {
                    float px = X(metres);
                    g.DrawLine(tick, px, area.Bottom, px, area.Bottom + 4);
                    string s = metres.ToString("0", CultureInfo.InvariantCulture);
                    Say(g, s + (Math.Abs(metres - x1) < 1e-9 ? " m" : ""), sf, SwimTheme.Faint, px - Width(g, s, sf) / 2, area.Bottom + 6);
                }
            }

            List<RectangleF> taken = new List<RectangleF>();
            if (ys > area.Top && ys < area.Bottom)
            {
                using (Pen line = new Pen(Color.FromArgb(70, 140, 170)))
                    g.DrawLine(line, area.Left, ys, area.Right, ys);
                string s = SwimLang.T("επιφάνεια ≈");
                Font lf = Px(11.5f);
                RectangleF r = new RectangleF(area.Right - 6 - Width(g, s, lf), ys - 18, Width(g, s, lf), 15);
                Say(g, s, lf, SwimTheme.Dim, r.X, r.Y);
                taken.Add(r);
            }

            if (dive)
            {
                float bx0 = X(-1.2), bx1 = X(-0.1), bt = Y(blockTop);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 58, 74)))
                    g.FillRectangle(b, bx0, bt, bx1 - bx0, ys - bt);
                using (Pen p = new Pen(Color.FromArgb(60, 100, 120)))
                    g.DrawRectangle(p, bx0, bt, bx1 - bx0, ys - bt);
                Font bf = Px(10.5f);
                Say(g, SwimLang.T("βατήρας"), bf, SwimTheme.Dim, bx0 + 3, bt + 2);
                taken.Add(new RectangleF(bx0, bt, bx1 - bx0, ys - bt));
            }

            // The path.
            List<PointF> curve = new List<PointF>();
            for (int k = 0; k < path.Count; k += 2)
                curve.Add(new PointF(X(a.Distance[path[k]]), Y(a.Height[path[k]])));
            Curve(g, curve, SwimTheme.AccentPale, 2, false, 0);

            // The marks: the start, the hips into the water (a dive), the deepest, the breakout; then the swim.
            int first = path[0];
            PointF start = new PointF(X(a.Distance[first]), Y(a.Height[first]));
            PointF entry = PointF.Empty, deepest, breakout = PointF.Empty;
            double entryX = double.NaN, entryT = double.NaN;
            if (dive)
            {
                for (int k = 1; k < path.Count; k++)
                {
                    int i = path[k], j = path[k - 1];
                    if (a.T[i] > a.DeepestTime)
                        break;

                    if (a.Height[j] > surface && a.Height[i] <= surface)
                    {
                        double f = (a.Height[j] - surface) / Math.Max(1e-9, a.Height[j] - a.Height[i]);
                        entryX = a.Distance[j] + f * (a.Distance[i] - a.Distance[j]);
                        entryT = a.T[j] + f * (a.T[i] - a.T[j]);
                        entry = new PointF(X(entryX), ys);
                        break;
                    }
                }
            }

            double deepX = SwimImuAnalysis.Interp(a.T, a.Distance, a.DeepestTime);
            deepest = new PointF(X(deepX), Y(a.Deepest));
            double breakX = double.NaN, breakH = double.NaN;
            if (!double.IsNaN(a.Breakout))
            {
                breakX = SwimImuAnalysis.Interp(a.T, a.Distance, a.Breakout);
                breakH = a.HeightAt(a.Breakout);
                if (!double.IsNaN(breakH))
                    breakout = new PointF(X(breakX), Y(breakH));
            }

            Dot(g, start);
            if (!double.IsNaN(entryX))
                Dot(g, entry);
            Dot(g, deepest);
            if (!double.IsNaN(breakH))
                Dot(g, breakout);

            Mark(g, taken, curve, area, m.FromHorn ? SwimLang.T("Σήμα") : SwimLang.T("Αρχή"), "",
                new Spot(start.X + 8, Y(high) - 26), new Spot(start.X + 10, start.Y - 22), new Spot(start.X + 10, start.Y + 8));
            if (!double.IsNaN(entryX))
            {
                string v = "≈ " + entryX.ToString("0.0", CultureInfo.InvariantCulture) + " m  ·  " + (entryT - m.Origin).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                Mark(g, taken, curve, area, SwimLang.T("Το ισχίο στο νερό"), v,
                    new Spot(entry.X + 12, ys - 20), new Spot(entry.X + 12, ys + 6), new Spot(entry.X - 12, ys - 20, true));
            }

            string dv = "≈ " + deepX.ToString("0.0", CultureInfo.InvariantCulture) + " m  ·  " + (a.DeepestTime - m.Origin).ToString("0.00", CultureInfo.InvariantCulture) + " s";
            Mark(g, taken, curve, area, SwimLang.T("Το βαθύτερο"), dv,
                new Spot(deepest.X - 24, deepest.Y + 7), new Spot(deepest.X + 12, deepest.Y - 7), new Spot(deepest.X - 12, deepest.Y + 7, true));
            if (!double.IsNaN(breakH))
            {
                // Its time only: the distance of the breakout is the one of the head (the PDF), the path the one of the hips.
                string bv = (a.Breakout - m.Origin).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                Mark(g, taken, curve, area, SwimLang.T("Έξοδος"), bv,
                    new Spot(breakout.X + 10, breakout.Y + 6), new Spot(breakout.X + 10, ys - 20), new Spot(breakout.X - 10, breakout.Y + 6, true));
            }

            if (!double.IsNaN(a.HeaveSwim) && !double.IsNaN(breakH))
            {
                string s = SwimLang.T("κολύμβηση: το πάνω - κάτω κάθε κύκλου") + " (" + (a.HeaveSwim * 100).ToString("0.0", CultureInfo.InvariantCulture) + " cm)";
                Font nf = Px(11.5f);
                float w = Width(g, s, nf), yl = Y(a.SwimLevel);
                RectangleF r = Free(taken, curve, area, new SizeF(w, 15), new PointF(area.Right - 10 - w, yl + 8), new PointF(area.Right - 10 - w, ys - 38));
                if (!r.IsEmpty)
                {
                    Say(g, s, nf, SwimTheme.Faint, r.X, r.Y);
                    taken.Add(r);
                }
            }

            return true;
        }

        /// <summary>(2.55.0) A mark on the path of the hips.</summary>
        private static void Dot(Graphics g, PointF p)
        {
            using (SolidBrush fill = new SolidBrush(SwimTheme.Amber))
            using (Pen ring = new Pen(Color.FromArgb(9, 17, 29), 2f))
            {
                g.FillEllipse(fill, p.X - 5, p.Y - 5, 10, 10);
                g.DrawEllipse(ring, p.X - 5, p.Y - 5, 10, 10);
            }
        }

        /// <summary>(2.55.0) A place for the name of a mark: its top left, or its top right (EndsAt).</summary>
        private struct Spot
        {
            public readonly float X, Y;
            public readonly bool EndsAt;

            public Spot(float x, float y, bool endsAt = false)
            {
                X = x;
                Y = y;
                EndsAt = endsAt;
            }
        }

        /// <summary>
        /// (2.55.0) The name of a mark (amber capitals) and its values after it, at the first of the places given where it hides neither
        /// the path nor another name (else at the first).
        /// </summary>
        private void Mark(Graphics g, List<RectangleF> taken, List<PointF> curve, RectangleF area, string name, string values, params Spot[] places)
        {
            Font nf = Px(11, FontStyle.Bold), vf = Px(12);
            string caps = SwimLang.Upper(name);
            float nw = SwimTheme.TrackedWidth(g, caps, nf, 0.08f), w = nw + (string.IsNullOrEmpty(values) ? 0 : 8 + Width(g, values, vf));
            PointF[] tops = places.Select(p => new PointF(p.EndsAt ? p.X - w : p.X, p.Y)).ToArray();
            RectangleF r = Free(taken, curve, area, new SizeF(w, 16), tops);
            if (r.IsEmpty)
                r = new RectangleF(tops[0], new SizeF(w, 16));
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, caps, nf, amber, r.X, r.Y + 1, 0.08f);
            if (!string.IsNullOrEmpty(values))
                Say(g, values, vf, SwimTheme.Dim, r.X + nw + 8, r.Y);
            taken.Add(r);
        }

        /// <summary>The first place where a box of this size stays in the area and hides neither the path nor what is taken; empty: none.</summary>
        private static RectangleF Free(List<RectangleF> taken, List<PointF> curve, RectangleF area, SizeF size, params PointF[] places)
        {
            foreach (PointF p in places)
            {
                RectangleF r = new RectangleF(p, size);
                if (r.Left < area.Left - 2 || r.Right > area.Right + 2 || r.Top < area.Top - 4 || r.Bottom > area.Bottom + 2)
                    continue;

                RectangleF grown = RectangleF.Inflate(r, 4, 2);
                if (taken.Any(t => t.IntersectsWith(grown)) || curve.Any(c => grown.Contains(c)))
                    continue;

                return r;
            }

            return RectangleF.Empty;
        }

        private void RollChart(Graphics g, Model m)
        {
            SwimImuAnalysis a = m.A;
            string right = !double.IsNaN(a.RollLeft) && !double.IsNaN(a.RollRight) ?
                SwimLang.T("αριστερά") + " " + Math.Round(a.RollLeft).ToString(CultureInfo.InvariantCulture) + "°  ·  " + SwimLang.T("δεξιά") + " " + Math.Round(a.RollRight).ToString(CultureInfo.InvariantCulture) + "°" : null;
            SwimPlot p = Chart(g, new RectangleF(1238, 206, 658, 212), SwimLang.T("Ρολάρισμα λεκάνης"), "°", right, m, -50, 50, 25,
                v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true);
            List<PointF> curve = new List<PointF>();
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = a.T[i] - m.Origin;
                if (t < p.T0 || a.T[i] > m.End)
                    continue;

                curve.Add(new PointF(p.X(t), p.Y(a.Roll[i])));
            }

            Curve(g, curve, SwimTheme.AccentPale, 2, false, p.Area.Bottom);
            Say(g, SwimLang.Upper(SwimLang.T("αριστερά")), Px(10.5f, FontStyle.Bold), SwimTheme.Dim, p.Area.Left + 6, p.Y(48));
            Say(g, SwimLang.Upper(SwimLang.T("δεξιά")), Px(10.5f, FontStyle.Bold), SwimTheme.Dim, p.Area.Left + 6, p.Y(-36));
        }

        private void Hips(Graphics g, Model m)
        {
            SwimImuAnalysis a = m.A;
            RectangleF box = new RectangleF(1238, 430, 658, 364);
            Card(g, box, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
            string title = SwimLang.Upper(SwimLang.T("Μετατόπιση ισχίου"));
            Font tf = Px(13, FontStyle.Bold);
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, title, tf, amber, box.X + 18, box.Y + 12, 0.14f);
            Say(g, "cm  ·  " + SwimLang.T("κάθε κύκλος, όπως από πίσω"), Px(13), SwimTheme.Dim, box.X + 18 + SwimTheme.TrackedWidth(g, title, tf, 0.14f) + 12, box.Y + 10);

            // The path of the hips in each cycle, seen from behind (±4.5 cm), the mean cycle over them.
            RectangleF f = new RectangleF(box.X + 30, box.Y + 52, 300, 290);
            float cx = f.X + f.Width / 2, cy = f.Y + f.Height / 2, sc = f.Width / 2 / 4.5f;
            using (Pen frame = new Pen(SwimTheme.GridLine))
                g.DrawRectangle(frame, f.X, f.Y, f.Width, f.Height);
            using (Pen grid = new Pen(Color.FromArgb(10, 34, 46)))
            {
                foreach (int c in new[] { -4, -2, 2, 4 })
                {
                    g.DrawLine(grid, cx + c * sc, f.Top, cx + c * sc, f.Bottom);
                    g.DrawLine(grid, f.Left, cy - c * sc, f.Right, cy - c * sc);
                }
            }

            using (Pen axis = new Pen(Color.FromArgb(40, 90, 110)))
            {
                g.DrawLine(axis, cx, f.Top, cx, f.Bottom);
                g.DrawLine(axis, f.Left, cy, f.Right, cy);
            }

            Font small = Px(10.5f, FontStyle.Bold);
            Say(g, SwimLang.Upper(SwimLang.T("αριστερά")), small, SwimTheme.Dim, f.Left + 6, cy + 4);
            string rightText = SwimLang.Upper(SwimLang.T("δεξιά"));
            Say(g, rightText, small, SwimTheme.Dim, f.Right - 6 - Width(g, rightText, small), cy + 4);
            Say(g, SwimLang.Upper(SwimLang.T("πάνω")), small, SwimTheme.Dim, cx + 6, f.Top + 4);
            Say(g, SwimLang.Upper(SwimLang.T("κάτω")), small, SwimTheme.Dim, cx + 6, f.Bottom - 18);
            if (m.Cycles.Count == 0)
            {
                string none = SwimLang.T("χωρίς κύκλους χεριών (ελεύθερο, ύπτιο)");
                Font nf = Px(12.5f);
                Say(g, none, nf, SwimTheme.Faint, cx - Width(g, none, nf) / 2, cy + 30);
            }

            // Seen from behind: the left (+) of the swimmer on the left of the picture.
            using (Pen faint = new Pen(Color.FromArgb(30, 92, 118), 1f))
            {
                foreach (PointF[] cycle in m.Cycles)
                {
                    PointF[] pts = cycle.Select(q => new PointF(cx - q.X * sc, cy - q.Y * sc)).ToArray();
                    if (pts.Length > 2)
                        g.DrawLines(faint, pts);
                }
            }

            if (m.MeanCycle.Length > 2)
            {
                List<PointF> pts = m.MeanCycle.Select(q => new PointF(cx - q.X * sc, cy - q.Y * sc)).ToList();
                pts.Add(pts[0]);
                Curve(g, pts, SwimTheme.AccentPale, 3, false, 0);
            }

            float vx = f.Right + 34, vy = box.Y + 56;
            Row(g, SwimLang.T("Πάνω - κάτω"), a.HeaveSwim, SwimLang.T("δύο φορές τον κύκλο (κάθε χέρι)"), vx, vy);
            Row(g, SwimLang.T("Πλάγια"), a.SwaySwim, SwimLang.T("μία φορά τον κύκλο"), vx, vy + 94);
            Row(g, SwimLang.T("Στα υποβρύχια"), a.HeaveKicks, SwimLang.T("πάνω - κάτω, με τα κτυπήματα"), vx, vy + 188);
        }

        private void Row(Graphics g, string label, double metres, string sub, float x, float y)
        {
            using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                SwimTheme.Tracked(g, SwimLang.Upper(label), Px(10.5f, FontStyle.Bold), dim, x, y, 0.1f);
            string v = double.IsNaN(metres) ? "–" : (metres * 100).ToString("0.0", CultureInfo.InvariantCulture);
            Font vf = Light(34);
            Say(g, v, vf, SwimTheme.Text, x, y + 12);
            if (!double.IsNaN(metres))
                Say(g, "cm", Px(12.5f), SwimTheme.Dim, x + Width(g, v, vf) + 4, y + 36);
            Say(g, sub, Px(12), SwimTheme.Faint, x, y + 60);
        }

        private void Downloads(Graphics g, Model m)
        {
            RectangleF box = new RectangleF(24, 806, PageWidth - 48, 204);
            Card(g, box, SwimTheme.Surface, SwimTheme.Border);
            string title = SwimLang.Upper(SwimLang.T("Βίντεο")) + "  ·  " + SwimLang.Upper(SwimLang.T("Κατεβαίνουν στο παρασκήνιο"));
            Font tf = Px(13, FontStyle.Bold);
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, title, tf, amber, box.X + 20, box.Y + 14, 0.16f);
            Say(g, SwimLang.T("δεν χρειάζεται να πατήσεις κάτι"), Px(13), SwimTheme.Dim, box.X + 20 + SwimTheme.TrackedWidth(g, title, tf, 0.16f) + 14, box.Y + 12);

            float x = box.X + 20, y = box.Y + 44, h = box.Bottom - 16 - y;
            // The sensor: down.
            RectangleF sensor = new RectangleF(x, y, 262, h);
            Card(g, sensor, SwimTheme.Raised, Color.FromArgb(30, 110, 90));
            Check(g, sensor.X + 16, sensor.Y + 18, 20, SwimTheme.Green);
            Say(g, SwimLang.T("Αισθητήρας"), Px(17, FontStyle.Bold), SwimTheme.Text, sensor.X + 48, sensor.Y + 12);
            Say(g, SwimLang.T("κατέβηκε"), Px(14.5f), SwimTheme.Green, sensor.X + 48, sensor.Y + 40);
            Bar(g, new RectangleF(sensor.X + 48, sensor.Y + 74, sensor.Width - 66, 10), 1, SwimTheme.Green);
            Say(g, (m.Bytes / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB", Px(12.5f), SwimTheme.Dim, sensor.X + 48, sensor.Y + 92);
            x = sensor.Right + 14;

            List<SwimAutoVideoCamera> cams = m.Cameras ?? SwimTakeAutoVideos.CamerasOf(m.TakeId);
            bool auto = m.Cameras != null || SwimTakeAutoVideos.On;
            SwimTake take = m.TakeId.Length > 0 ? SwimGoProTakes.Find(m.TakeId) : null;
            if (cams.Count == 0 && take != null)
            {
                // Not in the downloads (they are off, or the recording came before): where its videos are.
                cams = take.Cameras.Select(c => new SwimAutoVideoCamera
                {
                    Alias = c.Alias,
                    State = c.Done ? SwimAutoVideoState.Done : SwimAutoVideoState.Waiting,
                    Text = c.Done ? SwimLang.T("στον υπολογιστή") : (auto ? SwimLang.T("σε σειρά · μία κάμερα τη φορά από Wi-Fi") : SwimLang.T("από «Βίντεο GoPro» (κάρτα ή Wi-Fi)"))
                }).ToList();
            }

            float cardWidth = cams.Count > 0 ? Math.Min(340, (box.Right - 20 - x - 14 * cams.Count - 520) / cams.Count) : 0;
            foreach (SwimAutoVideoCamera c in cams)
            {
                RectangleF r = new RectangleF(x, y, cardWidth, h);
                Camera(g, r, c);
                x = r.Right + 14;
            }

            // After: all together.
            RectangleF after = new RectangleF(x, y, box.Right - 20 - x, h);
            bool all = take != null && take.AllDone;
            string together = take != null && !string.IsNullOrEmpty(take.Together) && File.Exists(take.Together) ? take.Together : null;
            double makingShare = take != null ? SwimTogetherAuto.ProgressOf(take.Id) : -1;
            string problem = take != null ? SwimTogetherAuto.ProblemOf(take.Id) : "";
            Card(g, after, Color.FromArgb(6, 30, 44), all ? SwimTheme.Green : SwimTheme.Accent, 2);
            using (SolidBrush b = new SolidBrush(all ? SwimTheme.Green : SwimTheme.Accent))
                SwimTheme.Tracked(g, SwimLang.Upper(together != null ? SwimLang.T("Όλα μαζί") + " ✓" : all ? SwimLang.T("Ήρθαν όλα") : SwimLang.T("Μετά: όλα μαζί")), Px(12.5f, FontStyle.Bold), b, after.X + 18, after.Y + 14, 0.16f);
            List<KeyValuePair<string, Color>> lines = new List<KeyValuePair<string, Color>>();
            if (together != null)
            {
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("Το βίντεο «όλα μαζί» έγινε: οι κάμερες συγχρονισμένες"), SwimTheme.Text));
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("με τον αισθητήρα. Παίζει σε κάθε πρόγραμμα βίντεο."), SwimTheme.Text));
                Link(g, "▶ " + SwimLang.T("Άνοιξε «όλα μαζί»"), Px(13.5f, FontStyle.Bold), SwimTheme.Accent, after.X + 18, after.Bottom - 34, () => OpenVideo(together));
            }
            else if (makingShare >= 0)
            {
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("Φτιάχνεται το «όλα μαζί»: οι κάμερες συγχρονισμένες,"), SwimTheme.Text));
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("ο αισθητήρας πάνω τους. Ανοίγει μόνο του μόλις γίνει."), SwimTheme.Text));
                Bar(g, new RectangleF(after.X + 18, after.Bottom - 30, after.Width - 90, 10), makingShare, SwimTheme.Accent);
                string pct = ((int)Math.Round(makingShare * 100)).ToString(CultureInfo.InvariantCulture) + " %";
                Say(g, pct, Px(12.5f, FontStyle.Bold), SwimTheme.Accent, after.Right - 62, after.Bottom - 36);
            }
            else if (all && problem.Length > 0)
            {
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("Το «όλα μαζί» δεν έγινε:"), SwimTheme.Warn));
                lines.Add(new KeyValuePair<string, Color>(problem, SwimTheme.Warn));
            }
            else if (all)
            {
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("Όλα τα βίντεο της εγγραφής είναι στον υπολογιστή."), SwimTheme.Text));
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("Οι κάμερες συγχρονισμένες με τον αισθητήρα: «όλα μαζί»."), SwimTheme.Text));
            }
            else if (!auto)
            {
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("Τα βίντεο δεν κατεβαίνουν μόνα τους: άνοιξέ το στο μενού"), SwimTheme.Text));
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("του αισθητήρα («Τα βίντεο κατεβαίνουν μόνα τους…»)."), SwimTheme.Text));
            }
            else
            {
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("Μόλις έρθει και το τελευταίο βίντεο, ανοίγουν μόνα τους"), SwimTheme.Text));
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("οι κάμερες συγχρονισμένες, με τον αισθητήρα πάνω τους."), SwimTheme.Text));
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("Πατάς «Έναρξη» για την επόμενη; Το κατέβασμα σταματά"), SwimTheme.Dim));
                lines.Add(new KeyValuePair<string, Color>(SwimLang.T("και συνεχίζει μόνο του μετά το «Στοπ» της."), SwimTheme.Dim));
            }

            float ly = after.Y + 38;
            foreach (KeyValuePair<string, Color> line in lines)
            {
                Say(g, line.Key, Px(13.5f), line.Value, after.X + 18, ly);
                ly += 21;
            }

            string folder = all ? m.VideoFolder() : "";
            if (!string.IsNullOrEmpty(folder) && makingShare < 0)
            {
                string text = "📂 " + SwimLang.T("Ο φάκελος των βίντεο");
                Font lf = Px(13.5f, FontStyle.Bold);
                float lx = together != null ? after.Right - 18 - Width(g, text, lf) : after.X + 18;
                Link(g, text, lf, SwimTheme.Accent, lx, after.Bottom - 34, () => Process.Start("explorer.exe", "\"" + folder + "\""));
            }
        }

        private void Camera(Graphics g, RectangleF r, SwimAutoVideoCamera c)
        {
            Color color;
            switch (c.State)
            {
                case SwimAutoVideoState.Done: color = SwimTheme.Green; break;
                case SwimAutoVideoState.Downloading: color = SwimTheme.Accent; break;
                case SwimAutoVideoState.Waiting: color = SwimTheme.Warn; break;
                case SwimAutoVideoState.Failed: color = SwimTheme.Red; break;
                default: color = SwimTheme.Dim; break;
            }

            Card(g, r, SwimTheme.Raised, c.State == SwimAutoVideoState.Done ? Color.FromArgb(30, 110, 90) : SwimTheme.Border);
            if (c.State == SwimAutoVideoState.Done)
                Check(g, r.X + 16, r.Y + 18, 20, color);
            else if (c.State == SwimAutoVideoState.Downloading)
                Arrow(g, r.X + 16, r.Y + 16, 20, color);
            else
                Hourglass(g, r.X + 18, r.Y + 18, 16, color);

            Say(g, c.Alias, Px(17, FontStyle.Bold), SwimTheme.Text, r.X + 48, r.Y + 12);
            RectangleF textBox = new RectangleF(r.X + 48, r.Y + 40, r.Width - 60, 40);
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                g.DrawString(c.Text, Px(14), b, textBox, sf);

            if (c.State == SwimAutoVideoState.Downloading && c.Total > 0)
            {
                double share = Math.Min(1.0, (double)c.Done / c.Total);
                Bar(g, new RectangleF(r.X + 48, r.Y + 84, r.Width - 66, 10), share, color);
                string bytes = (c.Done / 1048576.0).ToString("0", CultureInfo.InvariantCulture) + " / " + (c.Total / 1048576.0).ToString("0", CultureInfo.InvariantCulture) + " MB";
                Say(g, bytes, Px(12.5f), SwimTheme.Dim, r.X + 48, r.Y + 102);
                string pct = ((int)Math.Round(share * 100)).ToString(CultureInfo.InvariantCulture) + " %";
                Font pf = Px(12.5f, FontStyle.Bold);
                Say(g, pct, pf, color, r.Right - 18 - Width(g, pct, pf), r.Y + 102);
            }
            else if (c.State == SwimAutoVideoState.Done)
            {
                Bar(g, new RectangleF(r.X + 48, r.Y + 84, r.Width - 66, 10), 1, color);
            }
        }

        /// <summary>A chart on the time of the attempt (0: the horn, else the first movement): its box, its title, its scale.</summary>
        private SwimPlot Chart(Graphics g, RectangleF box, string title, string unit, string right, Model m, double v0, double v1, double step, Func<double, string> format, bool zero)
        {
            Card(g, box, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
            string caps = SwimLang.Upper(title);
            Font tf = Px(13, FontStyle.Bold);
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, caps, tf, amber, box.X + 18, box.Y + 12, 0.14f);
            if (!string.IsNullOrEmpty(unit))
                Say(g, unit, Px(13), SwimTheme.Dim, box.X + 18 + SwimTheme.TrackedWidth(g, caps, tf, 0.14f) + 12, box.Y + 10);
            if (!string.IsNullOrEmpty(right))
            {
                Font rf = Px(13, FontStyle.Bold);
                Say(g, right, rf, SwimTheme.Text, box.Right - 18 - Width(g, right, rf), box.Y + 10);
            }

            SwimPlot p = new SwimPlot
            {
                Area = new RectangleF(box.X + 52, box.Y + 40, box.Width - 70, box.Height - 70),
                T0 = 0,
                T1 = Math.Max(2, m.End - m.Origin + 0.3),
                V0 = v0,
                V1 = v1
            };

            Font sf = Px(11);
            using (Pen grid = new Pen(SwimTheme.GridLine))
            using (Pen zeroLine = new Pen(Color.FromArgb(40, 90, 110)))
            {
                for (double v = v0; v <= v1 + 1e-9; v += step)
                {
                    float y = p.Y(v);
                    g.DrawLine(zero && Math.Abs(v) < 1e-9 ? zeroLine : grid, p.Area.Left, y, p.Area.Right, y);
                    string s = format(v);
                    Say(g, s, sf, SwimTheme.Dim, p.Area.Left - 8 - Width(g, s, sf), y - 8);
                }
            }

            using (Pen tick = new Pen(SwimTheme.Faint))
            {
                double last = Math.Floor(p.T1 / 2) * 2;
                for (double t = 0; t <= p.T1 + 1e-9; t += 2)
                {
                    float x = p.X(t);
                    g.DrawLine(tick, x, p.Area.Bottom, x, p.Area.Bottom + 4);
                    string s = t.ToString("0", CultureInfo.InvariantCulture) + (Math.Abs(t - last) < 1e-9 ? " s" : "");
                    Say(g, s, sf, SwimTheme.Faint, x - Width(g, t.ToString("0", CultureInfo.InvariantCulture), sf) / 2, p.Area.Bottom + 6);
                }
            }

            return p;
        }

        private void Event(Graphics g, SwimPlot p, Model m, double sensorTime, string label, int row)
        {
            if (double.IsNaN(sensorTime))
                return;

            float x = p.X(sensorTime - m.Origin);
            Dashed(g, x, p.Area.Top, p.Area.Bottom, Color.FromArgb(70, 100, 120));
            using (SolidBrush b = new SolidBrush(SwimTheme.Dim))
                SwimTheme.Tracked(g, SwimLang.Upper(label), Px(10.5f, FontStyle.Bold), b, x + 4, p.Area.Top + 2 + 16 * row, 0.08f);
        }
        #endregion

        #region Small drawing
        private static void Centered(Graphics g, string text, Font font, Color color)
        {
            SizeF s = g.MeasureString(text, font);
            Say(g, text, font, color, (PageWidth - s.Width) / 2, (PageHeight - s.Height) / 2);
        }

        #endregion

        private sealed class Tile
        {
            public readonly string Label, Value, Unit, Sub;
            public readonly bool Estimate;

            public Tile(string label, string value, string unit, bool estimate, string sub)
            {
                Label = label;
                Value = value;
                Unit = unit;
                Estimate = estimate;
                Sub = sub;
            }
        }

        /// <summary>What is shown of a log: its analysis by the sensor alone and the values drawn from it.</summary>
        private sealed class Model
        {
            public string Path = "";
            public string TakeId = "";
            public SwimTake Take;
            public SwimImuAnalysis A;
            public string Problem = "";
            public long Bytes;

            /// <summary>The name shown instead of the athlete of the recording (the pictures of the build), and the downloads shown.</summary>
            public string Who = "";
            public List<SwimAutoVideoCamera> Cameras;

            /// <summary>Time 0 of the charts on the clock of the sensor: the horn (FromHorn), else the first movement; the end of what is drawn.</summary>
            public double Origin = double.NaN;
            public bool FromHorn;
            public double End = double.NaN;

            public double Time = double.NaN;
            public double Under = double.NaN;
            public double SwimSpeed = double.NaN;
            public double HeadOffset = 1.0;
            public int Strokes;

            /// <summary>≈ When the head reached 5, 10, 15, 20, 25 m (s from time 0; NaN: not reached).</summary>
            public List<KeyValuePair<int, double>> Splits = new List<KeyValuePair<int, double>>();

            /// <summary>The hips in each cycle (cm: to the left, up) and their mean cycle.</summary>
            public List<PointF[]> Cycles = new List<PointF[]>();
            public PointF[] MeanCycle = new PointF[0];

            public static Model Failed(string path, string takeId, Exception e)
            {
                log.Error("The data of the sensor could not be read.", e);
                return new Model { Path = path ?? "", TakeId = takeId ?? "", Problem = SwimLang.T("Η καταγραφή του αισθητήρα δεν διαβάστηκε.") };
            }

            public static Model Make(string path, string takeId)
            {
                Model m = new Model { Path = path ?? "" };
                try { m.Bytes = new FileInfo(path).Length; }
                catch (Exception) { }

                string id = takeId;
                if (string.IsNullOrEmpty(id))
                {
                    SwimTake of = SwimGoProTakes.Takes.LastOrDefault(t => t.Sensor != null && string.Equals(t.Sensor.Path, path, StringComparison.OrdinalIgnoreCase));
                    id = of != null ? of.Id : "";
                }

                m.TakeId = id ?? "";
                m.Take = m.TakeId.Length > 0 ? SwimGoProTakes.Find(m.TakeId) : null;
                SwimSensorTrack track = SwimSensorTrack.Load(path);
                if (track == null)
                {
                    m.Problem = SwimLang.T("Η καταγραφή του αισθητήρα δεν διαβάστηκε.");
                    return m;
                }

                string style = !string.IsNullOrEmpty(track.Style) ? track.Style : (m.Take != null && m.Take.Details != null && !string.IsNullOrEmpty(m.Take.Details.Style) ? m.Take.Details.Style : "fs");
                double horn = track.Horns.Count > 0 ? track.Horns[track.Horns.Count - 1] : double.NaN;
                m.Analyse(track.Recording, style, horn);
                return m;
            }

            /// <summary>The page of a recording given (the pictures of the build).</summary>
            public static Model Of(SwimImuRecording recording, string style, double horn, string takeId, long bytes)
            {
                Model m = new Model { TakeId = takeId ?? "", Bytes = bytes };
                m.Analyse(recording, string.IsNullOrEmpty(style) ? "fs" : style, horn);
                return m;
            }

            /// <summary>The analysis of the sensor alone and the values drawn from it.</summary>
            private void Analyse(SwimImuRecording recording, string style, double horn)
            {
                Model m = this;
                // (2.55.7) With the distances of the analysis when they are kept with the recording (the speed known), else none.
                SwimTake owner = !string.IsNullOrEmpty(TakeId) ? SwimGoProTakes.Find(TakeId) : null;
                SwimImuAnalysis a = SwimImuAnalysis.Analyze(recording, style, horn, SwimTakeTogether.MarksOf(owner), double.NaN);
                m.A = a;
                if (a.T.Length == 0 || double.IsNaN(a.Motion) || a.Speed.Length != a.T.Length || a.Distance.Length != a.T.Length || a.Roll.Length != a.T.Length)
                {
                    m.Problem = SwimLang.T("Δεν βρέθηκε η προσπάθεια στην καταγραφή του αισθητήρα.");
                    return;
                }

                m.FromHorn = !double.IsNaN(horn) && horn <= a.Motion + 0.5;
                m.Origin = m.FromHorn ? horn : a.Motion;
                m.End = !double.IsNaN(a.Touch) ? a.Touch + 0.4 : a.T[a.T.Length - 1];
                m.Time = !double.IsNaN(a.Touch) ? a.Touch - m.Origin : double.NaN;
                m.Under = !double.IsNaN(a.Breakout) ? a.Breakout - m.Origin : double.NaN;
                m.HeadOffset = !double.IsNaN(a.HeadOffset) ? a.HeadOffset : 1.0;
                double swimTo = !double.IsNaN(a.Touch) ? a.Touch : a.T[a.T.Length - 1];
                if (!double.IsNaN(a.Breakout))
                    m.Strokes = a.Strokes.Count(s => s >= a.Breakout - 0.05 && s <= swimTo);

                // ≈ The speed of the swim: from a second after the breakout to the touch (known only through the clicks).
                if (a.SpeedKnown && !double.IsNaN(a.Breakout) && swimTo - a.Breakout > 3)
                {
                    double sum = 0;
                    int count = 0;
                    for (int i = 0; i < a.T.Length; i++)
                    {
                        if (a.T[i] >= a.Breakout + 1 && a.T[i] <= swimTo - 0.3)
                        {
                            sum += a.Speed[i];
                            count++;
                        }
                    }

                    if (count > 10)
                        m.SwimSpeed = sum / count;
                }

                // ≈ The head at each 5 m (known only through the clicks).
                foreach (int d in new[] { 5, 10, 15, 20, 25 })
                {
                    double at = double.NaN;
                    for (int i = 1; i < a.T.Length && a.SpeedKnown; i++)
                    {
                        if (a.T[i] < a.Motion)
                            continue;

                        double h0 = a.Distance[i - 1] + m.HeadOffset, h1 = a.Distance[i] + m.HeadOffset;
                        if (h0 < d && h1 >= d)
                        {
                            at = a.T[i - 1] + (d - h0) / Math.Max(1e-9, h1 - h0) * (a.T[i] - a.T[i - 1]) - m.Origin;
                            break;
                        }
                    }

                    if (d == 25 && !double.IsNaN(m.Time) && a.SpeedKnown)
                        at = m.Time;
                    m.Splits.Add(new KeyValuePair<int, double>(d, at));
                }

                m.MakeCycles();
            }

            /// <summary>The cycles of the hips: two strokes, from the third stroke after the breakout (as their values).</summary>
            private void MakeCycles()
            {
                SwimImuAnalysis a = A;
                if (a.Heave.Length != a.T.Length || a.Sway.Length != a.T.Length || double.IsNaN(a.Breakout))
                    return;

                double to = !double.IsNaN(a.Touch) ? a.Touch : a.T[a.T.Length - 1];
                List<double> strokes = a.Strokes.Where(s => s >= a.Breakout && s <= to - 0.2).ToList();
                const int samples = 100;
                double[] meanX = new double[samples], meanY = new double[samples];
                int used = 0;
                for (int k = 2; k + 2 < strokes.Count; k += 2)
                {
                    double from = strokes[k], until = strokes[k + 2];
                    List<PointF> cycle = new List<PointF>();
                    List<double> times = new List<double>();
                    for (int i = 0; i < a.T.Length; i++)
                    {
                        if (a.T[i] < from || a.T[i] > until || double.IsNaN(a.Heave[i]) || double.IsNaN(a.Sway[i]))
                            continue;

                        cycle.Add(new PointF((float)(a.Sway[i] * 100), (float)(a.Heave[i] * 100)));
                        times.Add(a.T[i]);
                    }

                    if (cycle.Count < 20)
                        continue;

                    Cycles.Add(cycle.Where((q, n) => n % 2 == 0).ToArray());
                    for (int j = 0; j < samples; j++)
                    {
                        double at = from + (until - from) * j / samples;
                        int i = times.BinarySearch(at);
                        if (i < 0)
                            i = Math.Min(times.Count - 1, ~i);
                        meanX[j] += cycle[i].X;
                        meanY[j] += cycle[i].Y;
                    }

                    used++;
                }

                if (used == 0)
                    return;

                MeanCycle = new PointF[samples];
                for (int j = 0; j < samples; j++)
                    MeanCycle[j] = new PointF((float)(meanX[j] / used), (float)(meanY[j] / used));
            }

            /// <summary>The kind of the attempt, its style and its distance, in words.</summary>
            public string Describe()
            {
                List<string> parts = new List<string>();
                SwimTakeDetails d = Take != null ? Take.Details : null;
                if (d != null)
                {
                    string kind = d.Kind == SwimTakeDetails.KindStart ? SwimLang.T("με εκκίνηση") : d.Kind == SwimTakeDetails.KindTurn ? SwimLang.T("με στροφή") : "";
                    parts.Add((StyleName(d.Style) + " " + kind).Trim());
                }

                parts.Add(SwimLang.T("αισθητήρας στη λεκάνη") + (A != null && A.Recording != null && A.Recording.Rate > 0 ? ", " + Math.Round(A.Recording.Rate).ToString(CultureInfo.InvariantCulture) + " Hz" : ""));
                if (A != null && A.Recording != null)
                    parts.Add(A.Recording.Calibrated ? SwimLang.T("βαθμονομημένος") + " ✓" : SwimLang.T("χωρίς βαθμονόμηση"));
                return string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p)));
            }

            private static string StyleName(string style)
            {
                switch (style)
                {
                    case "bk": return SwimLang.T("ύπτιο");
                    case "br": return SwimLang.T("πρόσθιο");
                    case "fly": return SwimLang.T("πεταλούδα");
                    default: return SwimLang.T("ελεύθερο");
                }
            }

            /// <summary>The folder of the videos of the recording (of its first video), else of the log.</summary>
            public string VideoFolder()
            {
                SwimTake t = TakeId.Length > 0 ? SwimGoProTakes.Find(TakeId) : null;
                string video = t != null ? t.Cameras.Where(c => c.Targets != null).SelectMany(c => c.Targets).FirstOrDefault(File.Exists) : null;
                string any = video ?? Path;
                try { return string.IsNullOrEmpty(any) ? "" : System.IO.Path.GetDirectoryName(any); }
                catch (Exception) { return ""; }
            }
        }
    }
}
