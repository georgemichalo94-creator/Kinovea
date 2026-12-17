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
    public sealed partial class FormSwimSensorResults : Form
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
            // (2.57.1) Nothing chosen on the speed of another attempt.
            ResetPicks();
            Invalidate();
            Task.Run(() => WithDay(Model.Make(path, takeId))).ContinueWith(t =>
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

        /// <summary>
        /// (2.56.8) The attempt open with the others of its athlete that day, of its kind and style (their logs on this computer): on its
        /// charts together, each with a button that hides it.
        /// </summary>
        private static Model WithDay(Model m)
        {
            if (m == null || m.Take == null || !string.IsNullOrEmpty(m.Problem))
                return m;

            try
            {
                List<Model> day = new List<Model> { m };
                foreach (SwimTake t in SwimSensorDay.SameAs(m.Take))
                {
                    if (t.Id == m.Take.Id)
                        continue;

                    try
                    {
                        Model other = Model.Other(t);
                        if (other != null)
                            day.Add(other);
                    }
                    catch (Exception e)
                    {
                        log.Error("Another attempt of the athlete could not be read for the window of the sensor.", e);
                    }
                }

                if (day.Count > 1)
                    m.Day = day.OrderBy(x => x.Start).ToList();
            }
            catch (Exception e)
            {
                log.Error("The attempts of the day of the athlete could not be found.", e);
            }

            return m;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            // (2.57.1) A click of the speed (raised before the button up that ends it) is the speed's.
            if (drag != 0)
                return;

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
            // (2.57.1) A part of the speed dragged; the cursor of the speed (its ends, its part, a new part).
            try
            {
                if (PickDrag(p))
                    return;

                Cursor = links.Any(l => l.Key.Contains(p)) ? Cursors.Hand : PickCursor(p);
            }
            catch (Exception ex)
            {
                drag = 0;
                log.Error("The mouse on the speed of the window of the sensor.", ex);
            }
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

        /// <summary>
        /// (2.56.8) The page of fictional attempts of an athlete on a day (the pictures of the build), each with its distances on the clock
        /// of its sensor (null: none): the last one open, the others on its charts; those numbered in `hidden` (1, 2…) hidden by their
        /// buttons.
        /// </summary>
        public static void PictureDay(IList<SwimImuRecording> recordings, IList<double> horns, IList<IList<KeyValuePair<double, double>>> marks, string style, string who,
            IList<int> hidden, string file)
        {
            List<Model> day = new List<Model>();
            DateTime t0 = new DateTime(2026, 12, 7, 17, 28, 0);
            for (int k = 0; k < recordings.Count; k++)
            {
                IList<KeyValuePair<double, double>> mk = marks != null && k < marks.Count ? marks[k] : null;
                Model x = Model.OfMarks(recordings[k], style, horns != null && k < horns.Count ? horns[k] : double.NaN, mk, 1677722);
                x.Key = "fictional-" + (k + 1).ToString(CultureInfo.InvariantCulture);
                x.Number = k + 1;
                x.Start = t0.AddMinutes(6 * k);
                day.Add(x);
            }

            Model m = day[day.Count - 1];
            m.Who = who ?? "";
            m.Cameras = new List<SwimAutoVideoCamera>();
            m.Day = day.Count > 1 ? day : null;
            List<string> keys = day.Select(x => x.Key).ToList();
            SwimSensorDay.ShowAll(keys);
            if (hidden != null)
            {
                foreach (int h in hidden)
                {
                    if (h >= 1 && h <= day.Count)
                        SwimSensorDay.Toggle(day[h - 1].Key);
                }
            }

            try
            {
                using (FormSwimSensorResults form = new FormSwimSensorResults())
                using (Bitmap b = new Bitmap((int)PageWidth, (int)PageHeight))
                {
                    using (Graphics g = Graphics.FromImage(b))
                        form.Draw(g, b.Size, m);
                    b.Save(file, ImageFormat.Png);
                }
            }
            finally
            {
                SwimSensorDay.ShowAll(keys);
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
            // (2.57.1) The speed and the parts kept as this drawing leaves them (none without the speed).
            keptArea = RectangleF.Empty;
            speedPlot = null;
            speedModel = null;

            if (m == null)
            {
                Centered(g, SwimLang.T("φορτώνει τα δεδομένα του αισθητήρα…"), Px(26), SwimTheme.Dim);
                return;
            }

            if (!string.IsNullOrEmpty(m.Problem))
            {
                Header(g, m);
                Centered(g, m.Problem, Px(24), SwimTheme.Warn);
                Downloads(g, m);
                return;
            }

            try
            {
                // (2.56.8) The attempts of the athlete that day on the charts, those not hidden by their button.
                List<Model> shown = ShownOf(m);
                Header(g, m);
                Attempts(g, m);
                Table(g, m, shown);
                // (2.56.14) No path or movement of the hips: the speed taller beside the roll and how the speed changes the whole width under
                // them; no distance of the video yet (the m/s and the metres with the clicks of the analysis): how the speed changes and the
                // roll the whole height.
                if (m.A.SpeedKnown)
                {
                    KeptOf(m);
                    SpeedChart(g, m, shown);
                    // (2.57.1) A part of the speed chosen: the mean of its peaks in the place of the roll (Esc: the roll back).
                    if (Picking(m))
                        PickCard(g, m, RollBox);
                    else
                        RollChart(g, m, shown, RollBox);
                    // (2.56.23) The phases beside how the speed changes: their four parts, against the best other attempt shown. (2.57.1) The
                    // parts kept of the speed in their place while one is chosen or kept.
                    bool picks = speedModel == m && (pick != null || kept.Count > 0);
                    if (m.A.Phases.Count > 0 || picks)
                    {
                        ChangeChart(g, m, shown, new RectangleF(LowBox.X, LowBox.Y, LowBox.Width - PhasesWidth - 12, LowBox.Height), false);
                        if (picks)
                            KeptCard(g, m, new RectangleF(LowBox.Right - PhasesWidth, LowBox.Y, PhasesWidth, LowBox.Height));
                        else
                            PhasesCard(g, m, shown, new RectangleF(LowBox.Right - PhasesWidth, LowBox.Y, PhasesWidth, LowBox.Height));
                    }
                    else
                    {
                        ChangeChart(g, m, shown, LowBox, false);
                    }
                }
                else
                {
                    ChangeChart(g, m, shown, TallMainBox, true);
                    RollChart(g, m, shown, TallRollBox);
                }

                Downloads(g, m);
            }
            catch (Exception ex)
            {
                log.Error("The window of the data of the sensor could not be drawn.", ex);
            }
        }

        #region The attempts of the day (2.56.8)
        // The page: the header, the buttons of the attempts, their values, the charts (two lines of two), the videos in one line.
        private static readonly RectangleF AttemptsBox = new RectangleF(24, 120, 1872, 58);
        private static readonly RectangleF TableBox = new RectangleF(24, 190, 1872, 172);
        // (2.56.14) The speed taller (390 from 326) beside the roll, the change of the speed under them the whole width; no speed yet: the
        // change of the speed and the roll the whole height.
        private static readonly RectangleF MainBox = new RectangleF(24, 374, 1198, 390);
        private static readonly RectangleF RollBox = new RectangleF(1238, 374, 658, 390);
        private static readonly RectangleF LowBox = new RectangleF(24, 776, 1872, 198);
        private static readonly RectangleF TallMainBox = new RectangleF(24, 374, 1198, 600);
        private static readonly RectangleF TallRollBox = new RectangleF(1238, 374, 658, 600);
        private static readonly RectangleF HipsBox = new RectangleF(1238, 712, 658, 262);
        private static readonly RectangleF VideosBox = new RectangleF(24, 982, 1872, 34);

        // Larger letters: the names of the charts, their units and the numbers of their axes.
        private static Font TitleFont
        {
            get { return Px(21, FontStyle.Bold); }
        }

        private static Font UnitFont
        {
            get { return Px(17); }
        }

        private static Font RightFont
        {
            get { return Px(17, FontStyle.Bold); }
        }

        private static Font AxisFont
        {
            get { return Px(16); }
        }

        private static Font EventFont
        {
            get { return Px(14, FontStyle.Bold); }
        }

        /// <summary>The attempts of the day of the attempt open (it alone without others).</summary>
        private static List<Model> DayOf(Model m)
        {
            return m.Day ?? new List<Model> { m };
        }

        /// <summary>The attempts shown on the charts (not hidden by their button), by time.</summary>
        private static List<Model> ShownOf(Model m)
        {
            return DayOf(m).Where(x => !SwimSensorDay.IsHidden(x.Key)).ToList();
        }

        /// <summary>The colour of an attempt: the one open cyan, each other in the colour of its number.</summary>
        private static Color ColorOf(Model m, Model x)
        {
            return x == m ? SwimTheme.Accent : SwimSensorDay.ColorOf(x.Number);
        }

        /// <summary>The colour of the line of the attempt open: pale alone (as before), cyan among others.</summary>
        private static Color OwnLine(Model m)
        {
            return DayOf(m).Count > 1 ? SwimTheme.Accent : SwimTheme.AccentPale;
        }

        private static double Split(Model x, int metres)
        {
            foreach (KeyValuePair<int, double> s in x.Splits)
            {
                if (s.Key == metres)
                    return s.Value;
            }

            return double.NaN;
        }

        /// <summary>The time of an attempt on its button: to the touch, else to the 15 m of the head (s from its zero; NaN: none).</summary>
        private static double KeyTime(Model x)
        {
            return !double.IsNaN(x.Time) ? x.Time : Split(x, 15);
        }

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

        /// <summary>What the attempts of the buttons are: the same athlete that day, the kind and the style.</summary>
        private static string SameText(Model m, int count)
        {
            SwimTakeDetails d = m.Take != null ? m.Take.Details : null;
            string what = d != null ? ((d.Kind == SwimTakeDetails.KindStart ? SwimLang.T("εκκίνηση") : SwimLang.T("στροφή")) + " " + StyleWord(d.Style)) : "";
            string first = count > 1 ? SwimLang.T("ίδιος αθλητής · σήμερα") : SwimLang.T("η μόνη του αθλητή σήμερα");
            return what.Length > 0 ? first + " · " + what : first;
        }

        /// <summary>
        /// The buttons of the attempts of the athlete that day, by time: shown (its colour and a tick) or hidden (an empty ring), a press
        /// hides or shows it; «Όλες» and «Μόνο η τρέχουσα».
        /// </summary>
        private void Attempts(Graphics g, Model m)
        {
            RectangleF box = AttemptsBox;
            Card(g, box, SwimTheme.Surface, SwimTheme.Border);
            List<Model> all = DayOf(m);
            using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Προσπάθειες στα γραφήματα")), Px(15, FontStyle.Bold), dim, box.X + 20, box.Y + 8, 0.1f);
            Say(g, SameText(m, all.Count), Px(14.5f), SwimTheme.Faint, box.X + 20, box.Y + 31);

            float right = box.Right - 14;
            if (all.Count > 1)
            {
                List<string> keys = all.Select(x => x.Key).ToList();
                string keep = m.Key;
                right = Button(g, SwimLang.T("Μόνο η τρέχουσα"), right, box, () => { SwimSensorDay.OnlyOne(keep, keys); Invalidate(); }) - 12;
                right = Button(g, SwimLang.T("Όλες"), right, box, () => { SwimSensorDay.ShowAll(keys); Invalidate(); }) - 12;
            }

            // As many as fit: «Προσπάθεια 3  10:24 · 11.66 s», else «Π3  11.66 s», else «Π3».
            float x0 = box.X + 340;
            Font lf = Px(18, FontStyle.Bold), sf = Px(16), bf = Px(13, FontStyle.Bold);
            int form = 0;
            while (form < 2 && x0 + all.Sum(x => ChipWidth(g, m, x, form, lf, sf, bf) + 12) > right - 8)
                form++;

            float cx = x0;
            foreach (Model x in all)
            {
                float w = ChipWidth(g, m, x, form, lf, sf, bf);
                if (cx + w > right - 8)
                    break;

                RectangleF r = new RectangleF(cx, box.Y + 9, w, 40);
                Chip(g, m, x, r, form, lf, sf, bf);
                string key = x.Key;
                links.Add(new KeyValuePair<RectangleF, Action>(r, () => { SwimSensorDay.Toggle(key); Invalidate(); }));
                cx += w + 12;
            }

            if (all.Count > 1)
            {
                string hint = SwimLang.T("κλικ: την κρύβεις ή τη δείχνεις");
                Font hf = Px(15);
                float hw = Width(g, hint, hf);
                if (right - 10 - hw > cx + 6)
                    Say(g, hint, hf, SwimTheme.Faint, right - 10 - hw, box.Y + 19);
            }
        }

        private static string ChipLabel(Model x, int form)
        {
            if (form == 0)
                return SwimSensorDay.Name(x.Number);

            return x.Number > 0 ? SwimLang.T("Π") + x.Number.ToString(CultureInfo.InvariantCulture) : "•";
        }

        private static string ChipSub(Model x, int form)
        {
            double key = KeyTime(x);
            string time = double.IsNaN(key) ? "" : key.ToString("0.00", CultureInfo.InvariantCulture) + " s";
            if (form == 0)
                return x.Start != DateTime.MinValue ? x.Start.ToString("HH:mm", CultureInfo.InvariantCulture) + (time.Length > 0 ? " · " + time : "") : time;

            return form == 1 ? time : "";
        }

        private static float ChipWidth(Graphics g, Model m, Model x, int form, Font lf, Font sf, Font bf)
        {
            string label = ChipLabel(x, form), sub = ChipSub(x, form);
            float w = 48 + Width(g, label, lf) + 18;
            if (sub.Length > 0)
                w += 12 + Width(g, sub, sf);
            if (x == m && form == 0)
                w += 14 + SwimTheme.TrackedWidth(g, SwimLang.T("ΤΩΡΑ"), bf, 0.1f) + 16;
            return w;
        }

        private void Chip(Graphics g, Model m, Model x, RectangleF r, int form, Font lf, Font sf, Font bf)
        {
            bool on = !SwimSensorDay.IsHidden(x.Key), current = x == m;
            Color col = ColorOf(m, x);
            Color fill = on ? (current ? Color.FromArgb(6, 48, 63) : Color.FromArgb(10, 34, 49)) : Color.FromArgb(5, 14, 22);
            using (GraphicsPath path = SwimTheme.Rounded(r, 20))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen p = new Pen(on ? col : Color.FromArgb(26, 52, 66), on ? 1.6f : 1.2f))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }

            float cx = r.X + 30, cy = r.Y + r.Height / 2;
            if (on)
            {
                using (SolidBrush dot = new SolidBrush(col))
                    g.FillEllipse(dot, cx - 10, cy - 10, 20, 20);
                using (Pen tick = new Pen(Color.FromArgb(4, 18, 28), 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(tick, new[] { new PointF(cx - 5, cy), new PointF(cx - 1.5f, cy + 3.8f), new PointF(cx + 5, cy - 3.7f) });
            }
            else
            {
                using (Pen ring = new Pen(Color.FromArgb(140, col), 2f))
                    g.DrawEllipse(ring, cx - 9, cy - 9, 18, 18);
            }

            string label = ChipLabel(x, form), sub = ChipSub(x, form);
            float tx = r.X + 48;
            Say(g, label, lf, on ? SwimTheme.Text : SwimTheme.Faint, tx, r.Y + 9);
            tx += Width(g, label, lf) + 12;
            if (sub.Length > 0)
            {
                Say(g, sub, sf, on ? SwimTheme.Dim : Color.FromArgb(47, 88, 102), tx, r.Y + 11);
                tx += Width(g, sub, sf) + 14;
            }

            if (current && form == 0)
            {
                string badge = SwimLang.T("ΤΩΡΑ");
                float bw = SwimTheme.TrackedWidth(g, badge, bf, 0.1f) + 16;
                RectangleF br = new RectangleF(tx, r.Y + 9, bw, 22);
                Card(g, br, SwimTheme.AccentDark, SwimTheme.Accent);
                using (SolidBrush pale = new SolidBrush(SwimTheme.AccentPale))
                    SwimTheme.Tracked(g, badge, bf, pale, br.X + 8, br.Y + 3, 0.1f);
            }
        }

        /// <summary>A button of the bar of the attempts ending at `right`; its left side given back.</summary>
        private float Button(Graphics g, string text, float right, RectangleF bar, Action action)
        {
            Font f = Px(16, FontStyle.Bold);
            float w = Width(g, text, f) + 32;
            RectangleF r = new RectangleF(right - w, bar.Y + 11, w, 36);
            Card(g, r, SwimTheme.Raised, SwimTheme.Border, 1.2f);
            Say(g, text, f, SwimTheme.Text, r.X + 16, r.Y + 8);
            links.Add(new KeyValuePair<RectangleF, Action>(r, action));
            return r.X;
        }

        /// <summary>
        /// The values of each attempt shown, a line each (the open one marked, the best times green), in the place of the values of the
        /// attempt alone: at most four lines, the open one and the latest others. (2.56.9) Each column as wide as its title or its widest
        /// value needs, the titles on one line; the lines as tall as the box allows (larger values with fewer lines), the block in its middle.
        /// </summary>
        private void Table(Graphics g, Model m, List<Model> shown)
        {
            RectangleF box = TableBox;
            Card(g, box, SwimTheme.Surface, SwimTheme.Border);
            if (shown.Count == 0)
            {
                string none = SwimLang.T("Όλες οι προσπάθειες είναι κρυμμένες: πάτα το κουμπί μιας από πάνω.");
                Font nf = Px(18);
                Say(g, none, nf, SwimTheme.Dim, box.X + (box.Width - Width(g, none, nf)) / 2, box.Y + box.Height / 2 - 12);
                return;
            }

            List<Model> rows = shown;
            int more = 0;
            if (rows.Count > 4)
            {
                bool me = shown.Contains(m);
                List<Model> others = shown.Where(x => x != m).OrderBy(x => x.Start).ToList();
                List<Model> keep = others.Skip(Math.Max(0, others.Count - (me ? 3 : 4))).ToList();
                if (me)
                    keep.Add(m);
                more = rows.Count - keep.Count;
                rows = keep.OrderBy(x => x.Start).ToList();
            }

            // The height of a line and the size of its values: 56 px for one line, 48 for two, 40 for three, 30 for four.
            float rh = Math.Min(rows.Count == 1 ? 56f : 48f, (float)Math.Floor((box.Height - 50) / rows.Count));
            float big = (float)Math.Round(Math.Min(36f, rh * 0.78f) * 2) / 2, small = (float)Math.Round(Math.Min(32f, rh * 0.7f) * 2) / 2;
            float top = box.Y + Math.Max(8f, (box.Height - (30 + rows.Count * rh)) / 2);
            Font uf = Px(14.5f);
            List<string[][]> cellsOf = rows.Select(Cells).ToList();

            string[] labels = { "15 μ.", "Άγγιγμα", "Μέγιστη ταχύτητα", "Ταχ. κολύμβησης", "Συχνότητα", "Χεριές", "Μήκος κύκλου ≈", "Διακύμανση ταχ.", "Υποβρύχια", "Ρολάρισμα Α / Δ" };
            string[] heads = new string[labels.Length];
            for (int k = 0; k < labels.Length; k++)
                heads[k] = k == 0 ? SwimLang.T(labels[k]) : SwimLang.Upper(SwimLang.T(labels[k]));

            // The width each column needs (its title in capitals, smaller only when all of them would not fit otherwise).
            float c0 = box.X + 252, room = box.Right - 20 - c0;
            float[] need = new float[labels.Length];
            Font lf = Px(15, FontStyle.Bold);
            for (float size = 15; ; size -= 0.5f)
            {
                lf = Px(size, FontStyle.Bold);
                for (int k = 0; k < labels.Length; k++)
                {
                    float w = SwimTheme.TrackedWidth(g, heads[k], lf, 0.04f);
                    foreach (string[][] cells in cellsOf)
                    {
                        float v = Width(g, cells[k][0], Light(big));
                        if (cells[k][0] != "–" && cells[k][1].Length > 0)
                            v += 5 + Width(g, cells[k][1], uf);
                        w = Math.Max(w, v);
                    }

                    need[k] = w + 22;
                }

                if (need.Sum() <= room || size <= 12)
                    break;
            }

            float total = need.Sum(), scale = total > room ? room / total : 1, extra = Math.Max(0, room - total) / labels.Length;
            float[] colX = new float[labels.Length];
            float at = c0;
            for (int k = 0; k < labels.Length; k++)
            {
                colX[k] = at;
                at += need[k] * scale + extra;
            }

            using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
            {
                for (int k = 0; k < labels.Length; k++)
                    SwimTheme.Tracked(g, heads[k], lf, dim, colX[k], top + 4, 0.04f);
            }

            // The notes in the corner above the names (the green of the best times, the attempts on the charts beyond the four lines).
            Model best15 = Best(rows, x => Split(x, 15)), bestTouch = Best(rows, x => x.Time);
            List<string> notes = new List<string>();
            if (more > 0)
                notes.Add(string.Format(CultureInfo.InvariantCulture, SwimLang.T("+{0} ακόμη στα γραφήματα"), more));
            if (best15 != null || bestTouch != null)
                notes.Add(SwimLang.T("πράσινο: ο καλύτερος χρόνος"));
            Font ff = Px(notes.Count > 1 ? 12.5f : 13.5f);
            for (int i = 0; i < notes.Count; i++)
                Say(g, notes[i], ff, SwimTheme.Faint, box.X + 22, notes.Count > 1 ? top - 4 + i * 16 : top + 5);

            for (int r = 0; r < rows.Count; r++)
            {
                Model x = rows[r];
                string[][] cells = cellsOf[r];
                float y = top + 30 + r * rh;
                bool current = x == m;
                if (current)
                {
                    using (GraphicsPath path = SwimTheme.Rounded(new RectangleF(box.X + 8, y, box.Width - 16, rh - 1), 8))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(6, 42, 56)))
                        g.FillPath(b, path);
                }

                using (SolidBrush dot = new SolidBrush(ColorOf(m, x)))
                    g.FillEllipse(dot, box.X + 22, y + rh / 2 - 8, 16, 16);
                string name = SwimSensorDay.Name(x.Number) + (current && DayOf(m).Count > 1 ? "  · " + SwimLang.T("τώρα") : "");
                Say(g, name, Px(17, current ? FontStyle.Bold : FontStyle.Regular), current ? SwimTheme.Text : SwimTheme.Dim, box.X + 46, y + rh / 2 - 12);

                float fs = current ? big : small;
                Font vf = Light(fs);
                float vy = y + (rh - fs) / 2 - 0.04f * fs, uy = vy + fs * 0.89f - 13;
                for (int k = 0; k < cells.Length; k++)
                {
                    bool green = (k == 0 && x == best15) || (k == 1 && x == bestTouch);
                    Color color = green ? SwimTheme.Green : current ? SwimTheme.Text : Color.FromArgb(185, 220, 228);
                    Say(g, cells[k][0], vf, color, colX[k], vy);
                    if (cells[k][0] != "–" && cells[k][1].Length > 0)
                        Say(g, cells[k][1], uf, green ? SwimTheme.Green : SwimTheme.Dim, colX[k] + Width(g, cells[k][0], vf) + 5, uy);
                }
            }
        }

        /// <summary>
        /// The cells of a line of the table: a value and its unit each (the roll with its degrees on its numbers, the underwater part in s
        /// with its kicks).
        /// </summary>
        private static string[][] Cells(Model x)
        {
            SwimImuAnalysis a = x.A;
            string touch = double.IsNaN(x.Time) ? "–" : (a.SpeedKnown ? "" : "≈ ") + x.Time.ToString(a.SpeedKnown ? "0.00" : "0.0", CultureInfo.InvariantCulture);
            string roll = !double.IsNaN(a.RollLeft) && !double.IsNaN(a.RollRight) ?
                Math.Round(a.RollLeft).ToString(CultureInfo.InvariantCulture) + "° / " + Math.Round(a.RollRight).ToString(CultureInfo.InvariantCulture) + "°" : "–";
            string under = a.Kicks.Count > 0 ? "s · " + a.Kicks.Count.ToString(CultureInfo.InvariantCulture) + " " + SwimLang.T("κτυπ.") : "s";
            return new[]
            {
                new[] { Num(Split(x, 15), "0.00"), "s" },
                new[] { touch, "s" },
                new[] { Num(a.MaxSpeed, "0.00"), "m/s" },
                new[] { Num(x.SwimSpeed, "0.00"), "m/s" },
                new[] { Num(a.StrokeRate, "0.0"), SwimLang.T("κ/λ") },
                new[] { SwimImuAnalysis.StrokesText(x.Strokes, a.PerCycle), "" },
                new[] { Num(a.CycleLength, "0.00"), "m" },
                new[] { Num(a.SpeedVariation, "0"), "%" },
                new[] { Num(x.Under, "0.00"), under },
                new[] { roll, "" }
            };
        }

        /// <summary>The line with the least of a time, when two lines or more have it (null: none).</summary>
        private static Model Best(List<Model> rows, Func<Model, double> time)
        {
            List<Model> with = rows.Where(x => !double.IsNaN(time(x))).ToList();
            return with.Count >= 2 ? with.OrderBy(time).First() : null;
        }

        /// <summary>The points of a series of an attempt on a chart of time (every other sample, from its zero to its end), in parts at its gaps.</summary>
        private static List<List<PointF>> TimeParts(SwimPlot p, Model x, Func<int, double> value)
        {
            List<List<PointF>> parts = new List<List<PointF>>();
            List<PointF> part = new List<PointF>();
            SwimImuAnalysis a = x.A;
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = a.T[i] - x.Origin;
                double v = t >= p.T0 && a.T[i] <= x.End ? value(i) : double.NaN;
                if (double.IsNaN(v))
                {
                    if (part.Count > 1)
                        parts.Add(part);
                    part = new List<PointF>();
                    continue;
                }

                part.Add(new PointF(p.X(t), p.Y(v)));
            }

            if (part.Count > 1)
                parts.Add(part);
            return parts;
        }

        /// <summary>A series of another attempt: thin, in its colour.</summary>
        private static void OtherLine(Graphics g, SwimPlot p, Model m, Model x, Func<int, double> value, float width = 2.2f)
        {
            foreach (List<PointF> part in TimeParts(p, x, value))
                SwimSensorDay.Thin(g, part, ColorOf(m, x), width);
        }

        /// <summary>The end of the time of the charts: the latest end of the attempts drawn (the open one among them), plus a little.</summary>
        private static double EndOf(Model m, IEnumerable<Model> drawn)
        {
            double end = m.End - m.Origin;
            foreach (Model x in drawn)
                end = Math.Max(end, x.End - x.Origin);
            return end + 0.3;
        }
        #endregion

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
                SwimTheme.Tracked(g, attempt, Px(17, FontStyle.Bold), amber, 24, 14, 0.14f);

            string who = !string.IsNullOrEmpty(m.Who) ? m.Who :
                take != null && take.Details != null && !string.IsNullOrWhiteSpace(take.Details.Athlete) ? take.Details.Athlete.Trim() : Path.GetFileNameWithoutExtension(m.Path);
            Say(g, who, Display(42), SwimTheme.Text, 24, 34);
            float nextEnd = NextAthlete(g, 24 + Width(g, who, Display(42)));

            // The chip: the sensor alone for now, or the videos are there.
            bool videos = take != null && take.AllDone;
            string chip = videos ? SwimLang.Upper(SwimLang.T("Τα βίντεο είναι στον υπολογιστή")) : "≈  " + SwimLang.Upper(SwimLang.T("Μόνο αισθητήρας για τώρα"));
            Color c = videos ? SwimTheme.Green : SwimTheme.Warn;
            Font cf = Px(15.5f, FontStyle.Bold);
            float cw = SwimTheme.TrackedWidth(g, chip, cf, 0.12f);
            // (2.56.11) After «Επόμενος αθλητής» (a long name pushed it under the chip: 14.12.2026).
            float chipX = Math.Max(760, nextEnd + 24);

            // (2.56.11) The style changed afterwards (attempts of breaststroke kept as freestyle, 14.12.2026): «⇄ στυλ» before the kind of
            // the attempt, the next style a click.
            string what = m.Describe();
            float wx = 24;
            if (take != null && take.Details != null && !string.IsNullOrEmpty(m.Path) && string.IsNullOrEmpty(m.Problem))
            {
                string change = "⇄ " + SwimLang.T("στυλ");
                Font sf = Px(17, FontStyle.Bold);
                Link(g, change, sf, SwimTheme.Accent, wx, 87, () => ChangeStyle(m));
                wx += Width(g, change, sf) + 14;
            }

            Font wf = Px(18);
            if (wx + Width(g, what, wf) > chipX - 16)
                wf = Px(15.5f);
            Say(g, what, wf, SwimTheme.Dim, wx, 86);
            RectangleF chipBox = new RectangleF(chipX, 22, cw + 40, 40);
            using (GraphicsPath path = SwimTheme.Rounded(chipBox, 20))
            using (SolidBrush fill = new SolidBrush(videos ? Color.FromArgb(8, 40, 34) : Color.FromArgb(40, 30, 8)))
            using (Pen pen = new Pen(c, 1.3f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            using (SolidBrush b = new SolidBrush(c))
                SwimTheme.Tracked(g, chip, cf, b, chipBox.X + 20, chipBox.Y + 10, 0.12f);
            Say(g, videos ? SwimLang.T("Τα «≈» γίνονται ακριβή με το βίντεο: «όλα μαζί».") : SwimLang.T("Ό,τι έχει «≈» διορθώνεται με το βίντεο, μόλις έρθει."), Px(17), SwimTheme.Dim, chipX, 76);

            // (2.56.14) The times at the top right, large and bold in amber frames, as on «όλα μαζί»: a start its 15 m, a swim of 25 m its
            // 15 and 25 m, a turn −5 → +15 m and the wall → +15 m (its clicks). A time from the sensor alone keeps its «≈».
            DrawTimes(g, TimeTiles(m), PageWidth - 24, 6);
        }

        /// <summary>(2.56.14) The times of the attempt shown large: {label, value, "1" when the sensor alone gives it}.</summary>
        private static List<string[]> TimeTiles(Model m)
        {
            List<string[]> tiles = new List<string[]>();
            if (m == null || m.A == null)
                return tiles;

            SwimSensorClicks clicks = null;
            try
            {
                clicks = !string.IsNullOrEmpty(m.Path) ? SwimSensorCompanion.ClicksOf(m.Path) : null;
            }
            catch (Exception)
            {
                clicks = null;
            }

            if (clicks != null && clicks.Kind == SwimSensorClicks.KindTurn)
            {
                double m5 = clicks.TimeAt(-5), w0 = clicks.TimeAt(0), p15 = clicks.TimeAt(15);
                tiles.Add(new[] { SwimLang.T("−5 → +15 μ."), !double.IsNaN(m5) && !double.IsNaN(p15) && p15 > m5 ? (p15 - m5).ToString("0.00", CultureInfo.InvariantCulture) : "—", "" });
                tiles.Add(new[] { SwimLang.T("Τοίχος → +15 μ."), !double.IsNaN(w0) && !double.IsNaN(p15) && p15 > w0 ? (p15 - w0).ToString("0.00", CultureInfo.InvariantCulture) : "—", "" });
                return tiles;
            }

            bool start = m.Take != null && m.Take.Details != null && m.Take.Details.Kind == SwimTakeDetails.KindStart;
            double at15 = m.Splits.Where(s => s.Key == 15).Select(s => s.Value).DefaultIfEmpty(double.NaN).First();
            bool exact15 = m.Exact.Contains(15);
            bool to25 = !start || !double.IsNaN(m.Time);
            string label15 = to25 ? (m.FromHorn ? SwimLang.T("Σήμα → 15 μ.") : SwimLang.T("Κίνηση → 15 μ.")) : (m.FromHorn ? SwimLang.T("Σήμα → 15 μ. (κεφάλι)") : SwimLang.T("Κίνηση → 15 μ. (κεφάλι)"));
            tiles.Add(new[] { label15, double.IsNaN(at15) ? "—" : at15.ToString(exact15 ? "0.00" : "0.0", CultureInfo.InvariantCulture), exact15 || double.IsNaN(at15) ? "" : "1" });
            if (to25)
            {
                bool exact25 = m.A.Anchors.Any(s => s.Value > 22);
                string label25 = m.FromHorn ? SwimLang.T("Σήμα → 25 μ.") : SwimLang.T("Κίνηση → 25 μ.");
                tiles.Add(new[] { label25, double.IsNaN(m.Time) ? "—" : m.Time.ToString(exact25 ? "0.00" : "0.0", CultureInfo.InvariantCulture), exact25 || double.IsNaN(m.Time) ? "" : "1" });
            }

            return tiles;
        }

        /// <summary>(2.56.14) The times in amber frames from `right` leftwards: the label above, the number large and bold.</summary>
        private static void DrawTimes(Graphics g, List<string[]> tiles, float right, float top)
        {
            Font nf = Px(54, FontStyle.Bold), uf = Px(26), lf = Px(14f, FontStyle.Bold);
            const float h = 100;
            float x = right;
            for (int k = tiles.Count - 1; k >= 0; k--)
            {
                string[] t = tiles[k];
                bool none = t[1] == "—";
                string shown = (t[2] == "1" ? "≈ " : "") + t[1], label = SwimLang.Upper(t[0]);
                float w = Math.Max(SwimTheme.TrackedWidth(g, label, lf, 0.1f), Width(g, shown, nf) + 6 + Width(g, "s", uf)) + 32;
                RectangleF r = new RectangleF(x - w, top, w, h);
                Card(g, r, Color.FromArgb(26, 20, 6), none ? Color.FromArgb(107, 83, 32) : SwimTheme.Amber, 2f);
                using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                    SwimTheme.Tracked(g, label, lf, amber, r.X + 16, r.Y + 10, 0.1f);
                float sx = r.Right - 16 - Width(g, "s", uf), vw = Width(g, shown, nf);
                Say(g, shown, nf, none ? SwimTheme.Faint : SwimTheme.Text, none ? r.Right - 16 - vw : sx - 6 - vw, r.Y + 32);
                if (!none)
                    Say(g, "s", uf, SwimTheme.Dim, sx, r.Y + 60);
                x = r.X - 12;
            }
        }

        /// <summary>
        /// (2.56.11) The style of the attempt open changed afterwards (attempts of breaststroke kept as freestyle, 14.12.2026): the next of
        /// freestyle, breaststroke, butterfly, backstroke, kept with its recording (the attempts of the day go by it) and with its log (its
        /// analysis goes by it: the cycles of a breaststroke), and the attempt read again.
        /// </summary>
        private void ChangeStyle(Model m)
        {
            if (m == null || m.Take == null || m.Take.Details == null)
                return;

            string[] order = { "fs", "br", "fly", "bk" };
            string now = m.A != null && !string.IsNullOrEmpty(m.A.Style) ? m.A.Style : (m.Take.Details.Style ?? "fs");
            string next = order[(Array.IndexOf(order, now) + 1) % order.Length];
            SwimTakeDetails d = m.Take.Details.Clone();
            d.Style = next;
            SwimGoProTakes.SetDetails(m.Take.Id, d);
            if (!string.IsNullOrEmpty(m.Path))
                SwimSensorCompanion.Change(m.Path, o =>
                {
                    o["style"] = next;

                    // (2.56.15) «Όλα μαζί» and its PDF made again for it by themselves (they go by the style: the cycles of a breaststroke),
                    // as for a change of the clicks.
                    Newtonsoft.Json.Linq.JObject clicks = o["clicks"] as Newtonsoft.Json.Linq.JObject;
                    Newtonsoft.Json.Linq.JArray at = clicks != null ? clicks["at"] as Newtonsoft.Json.Linq.JArray : null;
                    if (at != null && at.Count > 0)
                        clicks["changed"] = SwimSensorClicks.Now();
                    return true;
                });
            log.WarnFormat("The style of a recording changed from {0} to {1} in the window of the sensor.", now, next);
            OpenLog(m.Path, m.TakeId);
        }

        /// <summary>
        /// (2.55.0) «⏭ Επόμενος αθλητής» in the header, with an order of athletes one at a time: who comes next (or what the press did,
        /// for a few seconds). `nameEnd`: where the name of the athlete ends. (2.56.11) Where its box ends (0: none).
        /// </summary>
        private float NextAthlete(Graphics g, float nameEnd)
        {
            SwimTakeDetails order = SwimGoProTakes.Next;
            if (!order.HasOrder)
                return 0;

            int place = Math.Max(0, Math.Min(order.Queue.Count - 1, order.Current));
            string sub = DateTime.UtcNow < nextNoteUntil && nextNote.Length > 0 ? nextNote :
                place + 1 < order.Queue.Count ?
                string.Format(CultureInfo.InvariantCulture, SwimLang.T("μετά: {0} · {1} από {2}"), order.Queue[place + 1].Athlete, place + 2, order.Queue.Count) :
                SwimLang.T("τέλος της σειράς");

            float w = 400, h = 60;
            float x = Math.Max(300, nameEnd + 36);
            if (x + w > 740)
                w = Math.Max(300, 740 - x);

            RectangleF box = new RectangleF(x, 14, w, h);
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
            RectangleF icon = new RectangleF(box.Left + 16, box.Top + 17, 26, 24);
            using (SolidBrush b = new SolidBrush(SwimTheme.AccentLight))
            {
                float tw = icon.Width * 0.4f;
                g.FillPolygon(b, new[] { new PointF(icon.Left, icon.Top), new PointF(icon.Left + tw, icon.Top + icon.Height / 2f), new PointF(icon.Left, icon.Bottom) });
                g.FillPolygon(b, new[] { new PointF(icon.Left + tw, icon.Top), new PointF(icon.Left + 2 * tw, icon.Top + icon.Height / 2f), new PointF(icon.Left + tw, icon.Bottom) });
                g.FillRectangle(b, icon.Left + 2 * tw + 1, icon.Top, 3.5f, icon.Height);
            }

            using (SolidBrush ink = new SolidBrush(SwimTheme.Text))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Επόμενος αθλητής")), Px(20, FontStyle.Bold), ink, icon.Right + 12, box.Top + 5, 0.10f);
            Say(g, sub, Px(15.5f), SwimTheme.AccentLight, icon.Right + 13, box.Top + 33);
            links.Add(new KeyValuePair<RectangleF, Action>(box, () =>
            {
                string message;
                SwimGoProTakes.NextInOrder(out message);
                nextNote = message ?? "";
                nextNoteUntil = DateTime.UtcNow.AddSeconds(4);
                Invalidate();
            }));
            return box.Right;
        }

        private void SpeedChart(Graphics g, Model m, List<Model> shown)
        {
            SwimImuAnalysis a = m.A;
            bool me = shown.Contains(m);
            speedPlot = null;
            speedModel = null;
            // The others with their speed known (their clicks); the scale takes the open one always.
            List<Model> others = shown.Where(x => x != m && x.A.SpeedKnown).ToList();
            double top = Max(a.Speed, m.Origin, m.SpeedEnd);
            foreach (Model x in others)
                top = Math.Max(top, Max(x.A.Speed, x.Origin, x.SpeedEnd));
            // (2.56.9) Room above the highest speed for the names of the events (two rows, 44 px): the top of the curves and their
            // «μέγιστη» no longer run into them when the highest speed is just under a whole m/s.
            double room = Math.Min(0.4, 44.0 / Math.Max(1f, PlotArea(MainBox).Height));
            top = Math.Max(3, Math.Ceiling(Math.Max(top + 0.5, top / (1 - room))));
            // (2.56.13) The speed as it is: no «η σκιά: η ακρίβεια ±» and no band around it.
            string unit = "m/s";
            if (DayOf(m).Count > 1)
                unit += "  ·  " + SwimSensorDay.Name(m.Number).ToLowerInvariant();
            // (2.57.1) How the peaks are chosen.
            if (me)
                unit += "  ·  " + SwimLang.T("σύρε πάνω στο γράφημα για να διαλέξεις κορυφές");
            SwimPlot p = Chart(g, MainBox, SwimLang.T("Ταχύτητα"), unit, null, m, EndOf(m, others), 0, top, 1, v => v.ToString("0", CultureInfo.InvariantCulture), false);

            if (me)
            {
                speedPlot = p;
                speedModel = m;
                // ≈ The distances (the head), then the events.
                foreach (KeyValuePair<int, double> d in m.Splits)
                {
                    if (d.Key >= 25 || double.IsNaN(d.Value))
                        continue;

                    // (2.56.11) A click of the video as it is (no «≈»).
                    bool exact = m.Exact.Contains(d.Key);
                    float x = p.X(d.Value);
                    Dashed(g, x, p.Area.Top, p.Area.Bottom, Color.FromArgb(52, 76, 90));
                    string s = (exact ? "" : "≈ ") + d.Key.ToString(CultureInfo.InvariantCulture) + " m";
                    Font f = Px(14, FontStyle.Bold);
                    Say(g, s, f, exact ? SwimTheme.Dim : SwimTheme.Warn, x - Width(g, s, f) / 2, p.Area.Bottom - 22);
                }

                Event(g, p, m, a.Release, SwimLang.T("Αποδέσμευση"), 0);
                Event(g, p, m, a.Entry, SwimLang.T("Είσοδος"), 1);
                Event(g, p, m, a.Breakout, SwimLang.T("Έξοδος"), 0);
                Event(g, p, m, a.Touch, SwimLang.T("Άγγιγμα"), 0);
            }

            // The others under the open one, each in its colour.
            foreach (Model x in others)
            {
                Model other = x;
                OtherLine(g, p, m, other, i => other.A.T[i] <= other.SpeedEnd ? other.A.Speed[i] : double.NaN);
            }

            if (!me)
                return;

            // (2.57.1) The parts kept and the part chosen under the curve.
            PickBand(g, p, m);
            List<PointF> curve = new List<PointF>();
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = a.T[i] - m.Origin;
                if (t < p.T0 || a.T[i] > m.SpeedEnd)
                    continue;

                curve.Add(new PointF(p.X(t), p.Y(a.Speed[i])));
            }

            Curve(g, curve, OwnLine(m), 2.8f, true, p.Area.Bottom);

            // The arm strokes on the axis; the highest speed.
            using (Pen stroke = new Pen(SwimTheme.Amber, 2))
            {
                foreach (double s in a.Strokes)
                {
                    if (s > m.End)
                        continue;

                    float x = p.X(s - m.Origin);
                    g.DrawLine(stroke, x, p.Area.Bottom - 7, x, p.Area.Bottom);
                }
            }

            string strokes = "| " + SwimLang.T("χεριές");
            Say(g, strokes, Px(14), SwimTheme.Amber, p.Area.Right - 8 - Width(g, strokes, Px(14)), p.Area.Top + 21);

            // (2.56.22) The highest, the mean and the lowest on the axis (as the charts of the laboratory), a ring where the highest and the
            // lowest are (the values of the analysis: the same in the table, on «όλα μαζί» and in the PDF).
            AxisValues(g, p, a.MaxSpeed, a.MeanSpeed, a.MinSpeed, true, Color.FromArgb(9, 17, 29));
            foreach (double[] ring in new[] { new[] { a.MaxSpeedTime, a.MaxSpeed }, new[] { a.MinSpeedTime, a.MinSpeed } })
            {
                if (double.IsNaN(ring[0]) || double.IsNaN(ring[1]) || ring[0] - m.Origin < p.T0)
                    continue;

                float x = p.X(ring[0] - m.Origin), y = p.Y(ring[1]);
                using (Pen pen = new Pen(SwimTheme.Amber, 2))
                    g.DrawEllipse(pen, x - 6, y - 6, 12, 12);
            }

            // The speed of the swim (its mean; 2.56.13: no «≈»).
            if (!double.IsNaN(m.SwimSpeed) && !double.IsNaN(a.SwimStart))
            {
                float x0 = p.X(a.SwimStart + 0.7 - m.Origin), x1 = p.X(Math.Min(m.End, m.SpeedEnd) - 0.1 - m.Origin), y = p.Y(m.SwimSpeed) - 38;
                using (Pen dash = new Pen(Color.FromArgb(150, 112, 40)) { DashStyle = DashStyle.Dash })
                    g.DrawLine(dash, x0, y, x1, y);
                string s = SwimLang.T("κολύμβηση") + " " + m.SwimSpeed.ToString("0.00", CultureInfo.InvariantCulture) + " m/s";
                Font f = Px(16, FontStyle.Bold);
                Say(g, s, f, SwimTheme.Amber, (x0 + x1) / 2 - Width(g, s, f) / 2, y - 25);
            }

            // (2.57.1) The peaks of the part chosen, their mean and the mean of the speed over it.
            PickMarks(g, p, m);
        }

        /// <summary>
        /// (2.55.7) Without a distance of the video: how the speed changes at each moment (m/s²: over 0 it gains, under 0 it loses), its
        /// gains green and its losses amber from the 0 to the line, the events, the strokes. (2.56.8) The others as lines in their colours.
        /// </summary>
        private void ChangeChart(Graphics g, Model m, List<Model> shown, RectangleF box, bool main)
        {
            SwimImuAnalysis a = m.A;
            bool me = shown.Contains(m);
            List<Model> others = shown.Where(x => x != m).ToList();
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
            SwimPlot p = Chart(g, box, SwimLang.T("Μεταβολή ταχύτητας"),
                "m/s²  ·  " + SwimLang.T("πάνω από το 0 κερδίζει, κάτω χάνει") + (main ? "  ·  " + SwimLang.T("τα m/s και τα μέτρα με τα κλικ της ανάλυσης") : ""), null, m, EndOf(m, others), -top, top,
                box.Height < 260 ? top : (top > 30 ? 20 : 10),
                v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true);
            foreach (Model x in others)
            {
                Model other = x;
                OtherLine(g, p, m, other, i => other.A.ChangeAt(other.A.T[i]), 2f);
            }

            if (!me)
                return;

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

            Curve(g, values.Select(v => new PointF(p.X(v.Key), p.Y(v.Value))).ToList(), OwnLine(m), 2.4f, false, 0);
            using (Pen stroke = new Pen(SwimTheme.Amber, 2))
            {
                foreach (double s in a.Strokes)
                {
                    if (s > m.End)
                        continue;

                    float x = p.X(s - m.Origin);
                    g.DrawLine(stroke, x, p.Area.Bottom - 7, x, p.Area.Bottom);
                }
            }
        }

        /// <summary>
        /// (2.55.7) Without a distance of the video: the path of the hips in time, their height from the signal (cm: the dive, the deepest
        /// point, the breakout, the level of the swim). (2.56.8) The others as lines in their colours.
        /// </summary>
        private const float PhasesWidth = 700;

        /// <summary>
        /// (2.56.23) The four parts of the attempt (the start, the glide, under the water, the swim). Against the best other attempt shown
        /// of the same style (the lowest time): how much faster or slower at the end, and each part «κερδίζει» or «χάνει» how much with a bar
        /// from the middle (right: gains, left: loses; at the same distance of the head, their sum the difference). Alone: each part its
        /// mean as a bar. Under them the kicks (how many, a second, upkick / downkick) or the legs and the arms of a breaststroke.
        /// </summary>
        private void PhasesCard(Graphics g, Model m, List<Model> shown, RectangleF box)
        {
            SwimImuAnalysis a = m.A;
            Card(g, box, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
            List<SwimImuAnalysis.Part> parts = a.Parts();
            Model rival = shown.Where(x => x != m && x.A != null && x.A.SpeedKnown && x.A.Phases.Count > 0 && x.A.Style == a.Style && !double.IsNaN(x.Origin))
                .OrderBy(x => x.Splits.Where(s => s.Key == 15).Select(s => s.Value).DefaultIfEmpty(double.MaxValue).First()).FirstOrDefault();
            List<KeyValuePair<SwimImuAnalysis.Part, double>> gains = rival != null
                ? a.GainsOver(m.Origin, !double.IsNaN(a.HeadOffset) ? a.HeadOffset : 1.0, rival.A, rival.Origin, !double.IsNaN(rival.A.HeadOffset) ? rival.A.HeadOffset : 1.0)
                : new List<KeyValuePair<SwimImuAnalysis.Part, double>>();
            bool compare = gains.Count == parts.Count && gains.Count > 0 && gains.All(x => !double.IsNaN(x.Value));

            string title = SwimLang.Upper(SwimLang.T("Φάσεις"));
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, title, TitleFont, amber, box.X + 20, box.Y + 12, 0.12f);
            float tx = box.X + 20 + SwimTheme.TrackedWidth(g, title, TitleFont, 0.12f) + 14;
            if (compare)
            {
                double sum = gains.Sum(x => x.Value);
                bool faster = sum < 0;
                Color c = faster ? SwimTheme.Green : SwimTheme.Red;
                string big = Math.Abs(sum).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                string words = (faster ? SwimLang.T("πιο γρήγορη από την") : SwimLang.T("πιο αργή από την")) + " " + SwimSensorDay.Name(rival.Number).ToLowerInvariant();
                Say(g, big, Px(19, FontStyle.Bold), c, tx, box.Y + 12);
                Say(g, words, Px(15), SwimTheme.Dim, tx + Width(g, big, Px(19, FontStyle.Bold)) + 8, box.Y + 15);
            }
            else
            {
                Say(g, SwimLang.T("μέση ταχύτητα (m/s)"), Px(15), SwimTheme.Dim, tx, box.Y + 15);
            }

            float top = box.Y + 48, rowH = Math.Min(30, (box.Height - 48 - 30) / Math.Max(1, parts.Count));
            float nameW = 150, valueW = 150, barL = box.X + 20 + nameW, barR = box.Right - 20 - valueW;
            double most = compare ? Math.Max(0.05, gains.Max(x => Math.Abs(x.Value))) : Math.Max(0.5, parts.Where(p => !double.IsNaN(p.Mean)).Select(p => p.Mean).DefaultIfEmpty(1).Max());
            for (int k = 0; k < parts.Count; k++)
            {
                SwimImuAnalysis.Part p = parts[k];
                float y = top + k * rowH;
                Say(g, p.Name, Px(15.5f, FontStyle.Bold), SwimTheme.Text, box.X + 20, y + 2);
                RectangleF track = new RectangleF(barL, y + rowH / 2 - 5, barR - barL, 10);
                using (GraphicsPath path = SwimTheme.Rounded(track, 5))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(13, 42, 56)))
                    g.FillPath(b, path);
                if (compare)
                {
                    double v = gains[k].Value;
                    bool gain = v < 0;
                    float mid = (barL + barR) / 2, len = (float)(Math.Abs(v) / most * (barR - barL) / 2 * 0.95);
                    Color c = gain ? SwimTheme.Green : SwimTheme.Red;
                    RectangleF bar = new RectangleF(gain ? mid : mid - len, track.Y, Math.Max(2, len), track.Height);
                    using (GraphicsPath path = SwimTheme.Rounded(bar, 5))
                    using (SolidBrush b = new SolidBrush(c))
                        g.FillPath(b, path);
                    using (Pen line = new Pen(SwimTheme.Dim, 1.5f))
                        g.DrawLine(line, mid, track.Y - 5, mid, track.Bottom + 5);
                    string verdict = (gain ? SwimLang.T("κερδίζει") : SwimLang.T("χάνει")) + " " + Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                    Font vf = Px(15, FontStyle.Bold);
                    Say(g, verdict, vf, c, box.Right - 20 - Width(g, verdict, vf), y + 2);
                }
                else if (!double.IsNaN(p.Mean))
                {
                    RectangleF bar = new RectangleF(track.X, track.Y, (float)(p.Mean / most * track.Width), track.Height);
                    using (GraphicsPath path = SwimTheme.Rounded(bar, 5))
                    using (SolidBrush b = new SolidBrush(SwimTheme.Accent))
                        g.FillPath(b, path);
                    string s = p.Mean.ToString("0.00", CultureInfo.InvariantCulture) + " m/s";
                    Font vf = Px(15, FontStyle.Bold);
                    Say(g, s, vf, SwimTheme.Text, box.Right - 20 - Width(g, s, vf), y + 2);
                }
            }

            // The kicks, or the legs and the arms of a breaststroke.
            List<string> notes = new List<string>();
            int kicks = a.Phases.Count(p => p.Kind == "kick");
            if (kicks > 0)
            {
                notes.Add(string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} δελφινισμοί"), kicks) + " · " + (double.IsNaN(a.KickRate) ? "–" : a.KickRate.ToString("0.0", CultureInfo.InvariantCulture)) + " Hz");
                if (!double.IsNaN(a.KickRatio))
                    notes.Add(SwimLang.T("upkick / downkick") + " " + a.KickRatio.ToString("0.00", CultureInfo.InvariantCulture));
            }

            List<SwimImuAnalysis.Phase> legs = a.Phases.Where(p => p.Kind == "legs" && !double.IsNaN(p.Mean)).ToList(), arms = a.Phases.Where(p => p.Kind == "arms" && !double.IsNaN(p.Mean)).ToList();
            if (legs.Count > 0 && arms.Count > 0)
                notes.Add(SwimLang.T("ποδιά") + " " + legs.Average(p => p.Mean).ToString("0.00", CultureInfo.InvariantCulture) + " · " + SwimLang.T("χεριά") + " " +
                    arms.Average(p => p.Mean).ToString("0.00", CultureInfo.InvariantCulture) + " m/s");
            if (notes.Count > 0)
                Say(g, string.Join("   ·   ", notes), Px(14.5f), SwimTheme.Dim, box.X + 20, box.Bottom - 28);
        }

        private void HeightChart(Graphics g, Model m, List<Model> shown)
        {
            SwimImuAnalysis a = m.A;
            bool me = shown.Contains(m);
            List<Model> others = shown.Where(x => x != m && x.A.Height.Length == x.A.T.Length).ToList();
            double low = -50, high = 50;
            foreach (Model x in me ? others.Concat(new[] { m }) : others)
            {
                SwimImuAnalysis xa = x.A;
                for (int i = 0; i < xa.T.Length && i < xa.Height.Length; i++)
                {
                    if (double.IsNaN(xa.Height[i]) || xa.T[i] > x.End)
                        continue;

                    low = Math.Min(low, xa.Height[i] * 100);
                    high = Math.Max(high, xa.Height[i] * 100);
                }
            }

            low = Math.Floor(low / 50) * 50;
            high = Math.Ceiling(high / 50) * 50;
            string deepest = me && !double.IsNaN(a.Deepest) ? SwimLang.T("βαθύτερα") + " " + (a.Deepest * 100).ToString("0", CultureInfo.InvariantCulture) + " cm" : null;
            // (2.56.11) From the surface of the water when the path has it (the hips in the swim), else from the signal.
            string fromWhat = !double.IsNaN(a.SignalHeight) ? SwimLang.T("πάνω - κάτω από την επιφάνεια · στην απόσταση με τα κλικ") : SwimLang.T("πάνω - κάτω από το σήμα · στην απόσταση με τα κλικ");
            SwimPlot p = Chart(g, LowBox, SwimLang.T("Τροχιά ισχίου"), "cm  ·  " + fromWhat, deepest, m, EndOf(m, others), low, high, 50,
                v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true);
            foreach (Model x in others)
            {
                Model other = x;
                OtherLine(g, p, m, other, i => i < other.A.Height.Length ? other.A.Height[i] * 100 : double.NaN);
            }

            if (!me || a.Height.Length != a.T.Length)
                return;

            Event(g, p, m, a.Entry, SwimLang.T("Είσοδος"), 0);
            Event(g, p, m, a.Breakout, SwimLang.T("Έξοδος"), 0);
            using (Pen pen = new Pen(OwnLine(m), 2.8f) { LineJoin = LineJoin.Round })
            {
                foreach (List<PointF> part in TimeParts(p, m, i => a.Height[i] * 100))
                    g.DrawLines(pen, part.ToArray());
            }
        }

        private void DistanceChart(Graphics g, Model m, List<Model> shown)
        {
            SwimImuAnalysis a = m.A;
            bool me = shown.Contains(m);
            List<Model> others = shown.Where(x => x != m && x.A.SpeedKnown).ToList();
            SwimPlot p = Chart(g, LowBox, SwimLang.T("Απόσταση"), "m  ·  " + SwimLang.T("από τον τοίχο της εκκίνησης (το κεφάλι)"), null, m, EndOf(m, others), 0, 25, 5,
                v => v.ToString("0", CultureInfo.InvariantCulture), false);
            foreach (Model x in others)
            {
                Model other = x;
                OtherLine(g, p, m, other, i => other.A.T[i] < other.A.Motion || other.A.T[i] > other.SpeedEnd ? double.NaN : other.A.Distance[i] + other.HeadOffset);
            }

            if (!me)
                return;

            Curve(g, TimeParts(p, m, i => a.T[i] < a.Motion || a.T[i] > m.SpeedEnd ? double.NaN : a.Distance[i] + m.HeadOffset).SelectMany(q => q).ToList(), OwnLine(m), 2.6f, false, p.Area.Bottom);
            Font f = Px(15, FontStyle.Bold);
            using (SolidBrush dot = new SolidBrush(SwimTheme.Amber))
            {
                foreach (KeyValuePair<int, double> d in m.Splits)
                {
                    if (double.IsNaN(d.Value))
                        continue;

                    float x = p.X(d.Value), y = p.Y(d.Key);
                    g.FillEllipse(dot, x - 5, y - 5, 10, 10);
                    Say(g, "≈ " + d.Value.ToString("0.0", CultureInfo.InvariantCulture) + " s", f, SwimTheme.Amber, x + 10, y + 2);
                }
            }

            Say(g, SwimLang.T("με το βίντεο: ακριβώς στα 5 · 10 · 15 · 20 · 25 μ."), Px(15), SwimTheme.Dim, p.Area.Left + 12, p.Area.Top + 2);
        }

        /// <summary>
        /// (2.55.0) The path of the hips from the side, in the place of the distance (mockup P6): their height from where they were at
        /// the signal (else at the first movement; m) over how far they went forward from there (≈ m: the sensor alone), the surface
        /// (≈: a little over their level in the swim), the block of a dive, the signal, the hips into the water, the deepest point and
        /// the breakout; from the breakout on, the level of the swim with the up and down of each cycle. False, nothing drawn, without
        /// a path (the distance is drawn instead). (2.56.8) The paths of the other attempts with their speed known, in their colours.
        /// </summary>
        private bool PathChart(Graphics g, Model m, List<Model> shown)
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

            bool me = shown.Contains(m);
            List<Model> others = shown.Where(x => x != m && x.A.SpeedKnown && x.A.Height.Length == x.A.T.Length && x.A.Distance.Length == x.A.T.Length).ToList();
            double surface = a.SwimLevel + SwimImuAnalysis.SwimUnderSurface;
            // (2.56.11) From the surface (0): a dive when the hips were over it at the signal; the block 0.75 m over the water and at
            // least 0.25 m under the hips at the signal.
            bool dive = !double.IsNaN(a.Entry) && a.SignalHeight >= 0.25;
            double blockTop = Math.Min(surface + 0.75, a.SignalHeight - 0.25);
            double high = Math.Max(0, path.Max(i => a.Height[i])), low = Math.Min(surface, path.Min(i => a.Height[i]));
            double maxX = path.Max(i => a.Distance[i]);
            foreach (Model x in others)
            {
                SwimImuAnalysis xa = x.A;
                for (int i = 0; i < xa.T.Length; i++)
                {
                    if (double.IsNaN(xa.Height[i]) || xa.T[i] > x.End)
                        continue;

                    high = Math.Max(high, xa.Height[i]);
                    low = Math.Min(low, xa.Height[i]);
                    maxX = Math.Max(maxX, xa.Distance[i]);
                }
            }

            if (dive)
                high = Math.Max(high, blockTop);

            RectangleF box = LowBox;
            string unit = SwimLang.T("από το πλάι") + "  ·  " + SwimLang.T("0: η επιφάνεια του νερού ≈") + "  ·  " + SwimLang.T("ύψος m, απόσταση ≈ m");
            // How far down: ≈ under the surface.
            string right = string.Format(SwimLang.T("≈ {0} m κάτω από την επιφάνεια"), (surface - a.Deepest).ToString("0.00", CultureInfo.InvariantCulture));
            ChartFrame(g, box, SwimLang.T("Τροχιά ισχίου"), unit, me ? right : null);

            // The scales: room over the highest and under the lowest for the names of the marks.
            RectangleF area = PlotArea(box);
            const float topRoom = 34f, bottomRoom = 30f;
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

            Font sf = AxisFont;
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
                    Say(g, s, sf, SwimTheme.Dim, area.Left - 10 - Width(g, s, sf), gy - 10);
                }
            }

            using (Pen tick = new Pen(SwimTheme.Faint))
            {
                for (double metres = 0; metres <= x1 + 1e-9; metres += 5)
                {
                    float px = X(metres);
                    g.DrawLine(tick, px, area.Bottom, px, area.Bottom + 5);
                    string s = metres.ToString("0", CultureInfo.InvariantCulture);
                    Say(g, s, sf, SwimTheme.Dim, px - Width(g, s, sf) / 2, area.Bottom + 6);
                }
            }

            AxisName(g, area, SwimLang.T("απόσταση ≈ (m)"));
            List<RectangleF> taken = new List<RectangleF>();
            if (ys > area.Top && ys < area.Bottom)
            {
                using (Pen line = new Pen(Color.FromArgb(70, 140, 170)))
                    g.DrawLine(line, area.Left, ys, area.Right, ys);
                string s = SwimLang.T("επιφάνεια ≈");
                Font lf = Px(14.5f);
                RectangleF r = new RectangleF(area.Right - 6 - Width(g, s, lf), ys - 22, Width(g, s, lf), 19);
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
                Font bf = Px(13.5f);
                Say(g, SwimLang.T("βατήρας"), bf, SwimTheme.Dim, bx0 + 3, bt + 2);
                taken.Add(new RectangleF(bx0, bt, bx1 - bx0, ys - bt));
            }

            // (2.56.8) The paths of the others, under the one open.
            foreach (Model x in others)
            {
                SwimImuAnalysis xa = x.A;
                List<PointF> part = new List<PointF>();
                for (int i = 0; i < xa.T.Length; i += 2)
                {
                    bool inside = !double.IsNaN(xa.Height[i]) && xa.T[i] <= x.End;
                    if (inside)
                        part.Add(new PointF(X(xa.Distance[i]), Y(xa.Height[i])));
                    if ((!inside || i + 2 >= xa.T.Length) && part.Count > 1)
                    {
                        SwimSensorDay.Thin(g, part, ColorOf(m, x), 2.2f);
                        part = new List<PointF>();
                    }
                    else if (!inside)
                    {
                        part.Clear();
                    }
                }
            }

            if (!me)
                return true;

            // The path.
            List<PointF> curve = new List<PointF>();
            for (int k = 0; k < path.Count; k += 2)
                curve.Add(new PointF(X(a.Distance[path[k]]), Y(a.Height[path[k]])));
            Curve(g, curve, OwnLine(m), 2.6f, false, 0);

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
                new Spot(start.X + 8, Y(high) - 30), new Spot(start.X + 10, start.Y - 26), new Spot(start.X + 10, start.Y + 8));
            if (!double.IsNaN(entryX))
            {
                string v = "≈ " + entryX.ToString("0.0", CultureInfo.InvariantCulture) + " m  ·  " + (entryT - m.Origin).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                Mark(g, taken, curve, area, SwimLang.T("Το ισχίο στο νερό"), v,
                    new Spot(entry.X + 12, ys - 24), new Spot(entry.X + 12, ys + 6), new Spot(entry.X - 12, ys - 24, true));
            }

            string dv = "≈ " + deepX.ToString("0.0", CultureInfo.InvariantCulture) + " m  ·  " + (a.DeepestTime - m.Origin).ToString("0.00", CultureInfo.InvariantCulture) + " s";
            Mark(g, taken, curve, area, SwimLang.T("Το βαθύτερο"), dv,
                new Spot(deepest.X - 24, deepest.Y + 8), new Spot(deepest.X + 12, deepest.Y - 8), new Spot(deepest.X - 12, deepest.Y + 8, true));
            if (!double.IsNaN(breakH))
            {
                // Its time only: the distance of the breakout is the one of the head (the PDF), the path the one of the hips.
                string bv = (a.Breakout - m.Origin).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                Mark(g, taken, curve, area, SwimLang.T("Έξοδος"), bv,
                    new Spot(breakout.X + 10, breakout.Y + 6), new Spot(breakout.X + 10, ys - 24), new Spot(breakout.X - 10, breakout.Y + 6, true));
            }

            if (!double.IsNaN(a.HeaveSwim) && !double.IsNaN(breakH))
            {
                string s = SwimLang.T("κολύμβηση: το πάνω - κάτω κάθε κύκλου") + " (" + (a.HeaveSwim * 100).ToString("0.0", CultureInfo.InvariantCulture) + " cm)";
                Font nf = Px(14);
                float w = Width(g, s, nf), yl = Y(a.SwimLevel);
                RectangleF r = Free(taken, curve, area, new SizeF(w, 18), new PointF(area.Right - 10 - w, yl + 8), new PointF(area.Right - 10 - w, ys - 42));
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
                g.FillEllipse(fill, p.X - 6, p.Y - 6, 12, 12);
                g.DrawEllipse(ring, p.X - 6, p.Y - 6, 12, 12);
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
            Font nf = Px(14, FontStyle.Bold), vf = Px(15);
            string caps = SwimLang.Upper(name);
            float nw = SwimTheme.TrackedWidth(g, caps, nf, 0.08f), w = nw + (string.IsNullOrEmpty(values) ? 0 : 8 + Width(g, values, vf));
            PointF[] tops = places.Select(p => new PointF(p.EndsAt ? p.X - w : p.X, p.Y)).ToArray();
            RectangleF r = Free(taken, curve, area, new SizeF(w, 20), tops);
            if (r.IsEmpty)
                r = new RectangleF(tops[0], new SizeF(w, 20));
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

        private void RollChart(Graphics g, Model m, List<Model> shown, RectangleF box)
        {
            SwimImuAnalysis a = m.A;
            bool me = shown.Contains(m);
            List<Model> others = shown.Where(x => x != m && x.A.Roll.Length == x.A.T.Length).ToList();
            string right = me && !double.IsNaN(a.RollLeft) && !double.IsNaN(a.RollRight) ?
                SwimLang.T("αριστερά") + " " + Math.Round(a.RollLeft).ToString(CultureInfo.InvariantCulture) + "°  ·  " + SwimLang.T("δεξιά") + " " + Math.Round(a.RollRight).ToString(CultureInfo.InvariantCulture) + "°" : null;
            SwimPlot p = Chart(g, box, SwimLang.T("Ρολάρισμα λεκάνης"), "°", right, m, EndOf(m, others), -50, 50, 25,
                v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true);
            foreach (Model x in others)
            {
                Model other = x;
                OtherLine(g, p, m, other, i => other.A.Roll[i]);
            }

            if (me)
                Curve(g, TimeParts(p, m, i => a.Roll[i]).SelectMany(q => q).ToList(), OwnLine(m), 2.4f, false, p.Area.Bottom);
            Say(g, "▲ " + SwimLang.T("αριστερά"), Px(14), SwimTheme.Faint, p.Area.Left + 8, p.Area.Top + 2);
            Say(g, "▼ " + SwimLang.T("δεξιά"), Px(14), SwimTheme.Faint, p.Area.Left + 8, p.Area.Bottom - 22);
        }

        private void Hips(Graphics g, Model m, List<Model> shown)
        {
            SwimImuAnalysis a = m.A;
            bool me = shown.Contains(m);
            RectangleF box = HipsBox;
            ChartFrame(g, box, SwimLang.T("Μετατόπιση ισχίου"), "cm  ·  " + SwimLang.T("κάθε κύκλος, όπως από πίσω"), null);

            // The path of the hips in each cycle, seen from behind, the mean cycle over them; the others' mean cycles in their colours.
            // (2.56.11) The scale takes the widest of them (a breaststroke goes up and down some 20 cm; before, ±4.5 × ±3 cm only and the
            // rest drawn over the window), and nothing is drawn out of the frame.
            RectangleF f = new RectangleF(box.X + 24, box.Y + 54, 330, box.Height - 70);
            float spanX = 4.5f, spanY = 3f;
            foreach (Model x in shown)
            {
                IEnumerable<PointF> all = x.MeanCycle;
                if (x == m && me)
                    all = all.Concat(m.Cycles.SelectMany(c => c));
                foreach (PointF q in all)
                {
                    if (float.IsNaN(q.X) || float.IsNaN(q.Y))
                        continue;

                    spanX = Math.Max(spanX, Math.Abs(q.X) * 1.1f);
                    spanY = Math.Max(spanY, Math.Abs(q.Y) * 1.1f);
                }
            }

            spanX = Math.Min(spanX, 60);
            spanY = Math.Min(spanY, 60);
            float cx = f.X + f.Width / 2, cy = f.Y + f.Height / 2, sc = Math.Min(f.Width / (2 * spanX), f.Height / (2 * spanY));
            int gridStep = spanX > 20 || spanY > 20 ? 10 : (spanX > 9 || spanY > 9 ? 5 : 2);
            using (Pen frame = new Pen(SwimTheme.GridLine))
                g.DrawRectangle(frame, f.X, f.Y, f.Width, f.Height);
            using (Pen grid = new Pen(Color.FromArgb(10, 34, 46)))
            {
                for (int c = -12 * gridStep; c <= 12 * gridStep; c += gridStep)
                {
                    if (c == 0)
                        continue;
                    if (Math.Abs(c * sc) < f.Width / 2)
                        g.DrawLine(grid, cx + c * sc, f.Top, cx + c * sc, f.Bottom);
                    if (Math.Abs(c * sc) < f.Height / 2)
                        g.DrawLine(grid, f.Left, cy - c * sc, f.Right, cy - c * sc);
                }
            }

            using (Pen axis = new Pen(Color.FromArgb(40, 90, 110)))
            {
                g.DrawLine(axis, cx, f.Top, cx, f.Bottom);
                g.DrawLine(axis, f.Left, cy, f.Right, cy);
            }

            Font small = Px(13.5f, FontStyle.Bold);
            Say(g, SwimLang.Upper(SwimLang.T("αριστερά")), small, SwimTheme.Dim, f.Left + 6, cy + 4);
            string rightText = SwimLang.Upper(SwimLang.T("δεξιά"));
            Say(g, rightText, small, SwimTheme.Dim, f.Right - 6 - Width(g, rightText, small), cy + 4);
            Say(g, SwimLang.Upper(SwimLang.T("πάνω")), small, SwimTheme.Dim, cx + 6, f.Top + 4);
            Say(g, SwimLang.Upper(SwimLang.T("κάτω")), small, SwimTheme.Dim, cx + 6, f.Bottom - 22);
            if (me && m.Cycles.Count == 0)
            {
                string none = SwimLang.T("χωρίς κύκλους κολύμβησης");
                Font nf = Px(14);
                Say(g, none, nf, SwimTheme.Faint, cx - Width(g, none, nf) / 2, cy + 30);
            }

            // The grid in cm, its step at the corner.
            string stepText = gridStep.ToString(CultureInfo.InvariantCulture) + " cm";
            Say(g, stepText, Px(12.5f), SwimTheme.Faint, f.Right - 6 - Width(g, stepText, Px(12.5f)), f.Bottom - 20);

            GraphicsState clip = g.Save();
            g.SetClip(f);
            // Seen from behind: the left (+) of the swimmer on the left of the picture.
            foreach (Model x in shown.Where(q => q != m && q.MeanCycle.Length > 2))
            {
                List<PointF> pts = x.MeanCycle.Select(q => new PointF(cx - q.X * sc, cy - q.Y * sc)).ToList();
                pts.Add(pts[0]);
                SwimSensorDay.Thin(g, pts, ColorOf(m, x), 2.2f);
            }

            if (me)
            {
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
                    Curve(g, pts, OwnLine(m), 3, false, 0);
                }
            }

            g.Restore(clip);
            if (me)
            {
                float vx = f.Right + 30, vy = box.Y + 52;
                Row(g, SwimLang.T("Πάνω - κάτω"), a.HeaveSwim, a.PerCycle == 1 ? SwimLang.T("σε κάθε κύκλο") : SwimLang.T("δύο φορές τον κύκλο (κάθε χέρι)"), vx, vy);
                Row(g, SwimLang.T("Πλάγια"), a.SwaySwim, SwimLang.T("μία φορά τον κύκλο"), vx, vy + 66);
                Row(g, SwimLang.T("Στα υποβρύχια"), a.HeaveKicks, SwimLang.T("πάνω - κάτω, με τα κτυπήματα"), vx, vy + 132);
            }
        }

        private void Row(Graphics g, string label, double metres, string sub, float x, float y)
        {
            using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                SwimTheme.Tracked(g, SwimLang.Upper(label), Px(13.5f, FontStyle.Bold), dim, x, y, 0.08f);
            string v = double.IsNaN(metres) ? "–" : (metres * 100).ToString("0.0", CultureInfo.InvariantCulture);
            // (2.56.9) The value a little lower, clear of its name; its unit as in the table.
            Font vf = Light(28);
            Say(g, v, vf, SwimTheme.Text, x, y + 18);
            if (!double.IsNaN(metres))
                Say(g, "cm", Px(14.5f), SwimTheme.Dim, x + Width(g, v, vf) + 4, y + 30);
            Say(g, sub, Px(13.5f), SwimTheme.Faint, x, y + 49);
        }

        /// <summary>
        /// (2.56.8) The videos of the recording in one line: the sensor, each camera (in the computer, its share coming down, waiting), and
        /// «όλα μαζί» (open it, its making, why it was not made; made again with the attempts shown), the folder of the videos.
        /// </summary>
        private void Downloads(Graphics g, Model m)
        {
            RectangleF box = VideosBox;
            float x = box.X + 4, y = box.Y + 6, end = box.Right - 4;
            Font hf = Px(14, FontStyle.Bold), f = Px(16), lf = Px(16, FontStyle.Bold);
            string head = SwimLang.Upper(SwimLang.T("Βίντεο της εγγραφής"));
            using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                SwimTheme.Tracked(g, head, hf, dim, x, y + 2, 0.1f);
            x += SwimTheme.TrackedWidth(g, head, hf, 0.1f) + 26;

            SwimTake take = m.TakeId.Length > 0 ? SwimGoProTakes.Find(m.TakeId) : null;
            bool all = take != null && take.AllDone;
            string together = take != null && !string.IsNullOrEmpty(take.Together) && File.Exists(take.Together) ? take.Together : null;
            double makingShare = take != null ? SwimTogetherAuto.ProgressOf(take.Id) : -1;
            string problem = take != null ? SwimTogetherAuto.ProblemOf(take.Id) : "";
            string folder = all ? m.VideoFolder() : "";

            // On the right: the folder of the videos.
            if (!string.IsNullOrEmpty(folder) && makingShare < 0)
            {
                string text = "📂 " + SwimLang.T("Ο φάκελος των βίντεο");
                float w = Width(g, text, lf);
                Link(g, text, lf, SwimTheme.Accent, end - w, y, () => Process.Start("explorer.exe", "\"" + folder + "\""));
                end -= w + 26;
            }

            x = Item(g, "✓ " + SwimLang.T("Αισθητήρας") + " " + (m.Bytes / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB", f, SwimTheme.Green, x, y, end);
            List<SwimAutoVideoCamera> cams = m.Cameras ?? SwimTakeAutoVideos.CamerasOf(m.TakeId);
            bool auto = m.Cameras != null || SwimTakeAutoVideos.On;
            if (cams.Count == 0 && take != null)
            {
                // Not in the downloads (they are off, or the recording came before): where its videos are.
                cams = take.Cameras.Select(c => new SwimAutoVideoCamera
                {
                    Alias = c.Alias,
                    State = c.Done ? SwimAutoVideoState.Done : SwimAutoVideoState.Waiting,
                    Text = c.Done ? SwimLang.T("στον υπολογιστή") : (auto ? SwimLang.T("σε σειρά") : SwimLang.T("από «Βίντεο GoPro»"))
                }).ToList();
            }

            foreach (SwimAutoVideoCamera c in cams)
            {
                string state, mark;
                Color color;
                switch (c.State)
                {
                    case SwimAutoVideoState.Done:
                        mark = "✓"; color = SwimTheme.Green; state = SwimLang.T("στον υπολογιστή");
                        break;
                    case SwimAutoVideoState.Downloading:
                        mark = "↓"; color = SwimTheme.Accent;
                        state = c.Total > 0 ? ((int)Math.Round(Math.Min(1.0, (double)c.Done / c.Total) * 100)).ToString(CultureInfo.InvariantCulture) + " %" : SwimLang.T("κατεβαίνει");
                        break;
                    case SwimAutoVideoState.Failed:
                        mark = "✕"; color = SwimTheme.Red; state = Short(c.Text);
                        break;
                    case SwimAutoVideoState.Waiting:
                        mark = "…"; color = SwimTheme.Warn; state = Short(c.Text);
                        break;
                    default:
                        mark = "…"; color = SwimTheme.Dim; state = SwimLang.T("σε σειρά");
                        break;
                }

                x = Item(g, mark + " " + c.Alias + (state.Length > 0 ? " · " + state : ""), f, color, x, y, end);
            }

            // «Όλα μαζί».
            if (together != null)
            {
                string open = "▶ " + SwimLang.T("Άνοιξε «όλα μαζί»");
                if (x + Width(g, open, lf) < end)
                {
                    Link(g, open, lf, SwimTheme.Accent, x, y, () => OpenVideo(together));
                    x += Width(g, open, lf) + 26;
                }

                // (2.56.11) Made before the horn was looked for where the clock of the computer said it: made again (its signal could be
                // 2 s late, 14.12.2026).
                int sync = SyncOf(m);
                if (makingShare < 0 && take != null && sync >= 0 && sync < SwimSensorCompanion.SyncVersion)
                {
                    // (2.56.12) Made by 2.56.11: its signal right, the whole of the videos; before: its signal could be late.
                    string again = "↻ " + (sync >= 2 ? SwimLang.T("«όλα μαζί» μόνο η προσπάθεια") : SwimLang.T("«όλα μαζί» με το σωστό σήμα"));
                    string id = take.Id;
                    if (x + Width(g, again, lf) < end)
                    {
                        Link(g, again, lf, SwimTheme.Amber, x, y, () => { SwimTogetherAuto.Again(id, false, true); Invalidate(); });
                        x += Width(g, again, lf) + 26;
                    }
                }

                // (2.56.8) Made with other attempts than those shown now: made again with these.
                if (makingShare < 0 && take != null && DayOf(m).Count > 1 && SwimSensorDay.TogetherDiffers(take))
                {
                    string again = "↻ " + SwimLang.T("«όλα μαζί» με τις προσπάθειες που φαίνονται");
                    string id = take.Id;
                    if (x + Width(g, again, lf) < end)
                        Link(g, again, lf, SwimTheme.Amber, x, y, () => { SwimTogetherAuto.Again(id, false, true); Invalidate(); });
                }
            }
            else if (makingShare >= 0)
            {
                Item(g, SwimLang.T("φτιάχνεται το «όλα μαζί»") + " · " + ((int)Math.Round(makingShare * 100)).ToString(CultureInfo.InvariantCulture) + " %", f, SwimTheme.Accent, x, y, end);
            }
            else if (all && problem.Length > 0)
            {
                Item(g, SwimLang.T("Το «όλα μαζί» δεν έγινε:") + " " + problem, f, SwimTheme.Warn, x, y, end);
            }
            else if (all)
            {
                Item(g, SwimLang.T("όλα τα βίντεο εδώ · «όλα μαζί» σε λίγο"), f, SwimTheme.Text, x, y, end);
            }
            else if (!auto)
            {
                Item(g, SwimLang.T("τα βίντεο δεν κατεβαίνουν μόνα τους: μενού του αισθητήρα"), f, SwimTheme.Dim, x, y, end);
            }
            else
            {
                Item(g, SwimLang.T("«όλα μαζί» μόλις έρθουν τα βίντεο"), f, SwimTheme.Dim, x, y, end);
            }
        }

        private string syncPath = "";
        private DateTime syncStamp = DateTime.MinValue;
        private int syncOf = -1;

        /// <summary>
        /// (2.56.12) The way «όλα μαζί» of the attempt open was made (SwimSensorCompanion.SyncOf; -1: none), read when its companion
        /// changes.
        /// </summary>
        private int SyncOf(Model m)
        {
            if (m == null || string.IsNullOrEmpty(m.Path))
                return -1;

            try
            {
                string companion = SwimSensorCompanion.PathOf(m.Path);
                DateTime stamp = File.Exists(companion) ? File.GetLastWriteTimeUtc(companion) : DateTime.MinValue;
                if (!string.Equals(companion, syncPath, StringComparison.OrdinalIgnoreCase) || stamp != syncStamp)
                {
                    syncPath = companion;
                    syncStamp = stamp;
                    syncOf = SwimSensorCompanion.SyncOf(SwimSensorCompanion.Read(m.Path));
                }

                return syncOf;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        /// <summary>The first part of a long text of a camera («γράφει ακόμα · σταματά…» → «γράφει ακόμα»).</summary>
        private static string Short(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";

            int cut = text.IndexOf(" · ", StringComparison.Ordinal);
            return cut > 0 ? text.Substring(0, cut) : text;
        }

        /// <summary>A text of the line of the videos from x, cut to fit before `end` (…); where the next one goes given back.</summary>
        private float Item(Graphics g, string text, Font font, Color color, float x, float y, float end)
        {
            if (x >= end - 20)
                return x;

            string s = text;
            while (s.Length > 4 && x + Width(g, s, font) > end)
                s = s.Substring(0, s.Length - 2).TrimEnd() + "…";
            Say(g, s, font, color, x, y);
            return x + Width(g, s, font) + 26;
        }

        /// <summary>
        /// (2.56.8) The frame of a chart: its card, its name (amber capitals), its unit, its value on the right (where it does not run into
        /// the unit).
        /// </summary>
        private void ChartFrame(Graphics g, RectangleF box, string title, string unit, string right)
        {
            Card(g, box, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
            string caps = SwimLang.Upper(title);
            Font tf = TitleFont;
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, caps, tf, amber, box.X + 20, box.Y + 12, 0.12f);
            float ux = box.X + 20 + SwimTheme.TrackedWidth(g, caps, tf, 0.12f) + 14;
            if (!string.IsNullOrEmpty(unit))
                Say(g, unit, UnitFont, SwimTheme.Dim, ux, box.Y + 15);
            if (!string.IsNullOrEmpty(right))
            {
                float rx = box.Right - 20 - Width(g, right, RightFont);
                if (string.IsNullOrEmpty(unit) || rx >= ux + Width(g, unit, UnitFont) + 12)
                    Say(g, right, RightFont, SwimTheme.Text, rx, box.Y + 15);
            }
        }

        /// <summary>(2.56.8) The area of the values of a chart in its box: room for the numbers of the axes and the name of the time.</summary>
        private static RectangleF PlotArea(RectangleF box)
        {
            return new RectangleF(box.X + 70, box.Y + 54, box.Width - 92, box.Height - 54 - 50);
        }

        /// <summary>(2.56.8) The name of the axis of time (or distance) under the numbers of a chart, at its right.</summary>
        private static void AxisName(Graphics g, RectangleF area, string name)
        {
            Font f = Px(14.5f);
            Say(g, name, f, SwimTheme.Faint, area.Right - Width(g, name, f), area.Bottom + 27);
        }

        /// <summary>
        /// A chart on the time of the attempts (0: the horn, else the first movement) to `t1`: its frame, its scale, the numbers of its
        /// axes and the name of its time.
        /// </summary>
        private SwimPlot Chart(Graphics g, RectangleF box, string title, string unit, string right, Model m, double t1, double v0, double v1, double step, Func<double, string> format, bool zero)
        {
            ChartFrame(g, box, title, unit, right);
            SwimPlot p = new SwimPlot
            {
                Area = PlotArea(box),
                T0 = 0,
                T1 = Math.Max(2, t1),
                V0 = v0,
                V1 = v1
            };

            Font sf = AxisFont;
            using (Pen grid = new Pen(SwimTheme.GridLine))
            using (Pen zeroLine = new Pen(Color.FromArgb(40, 90, 110)))
            {
                for (double v = v0; v <= v1 + 1e-9; v += step)
                {
                    float y = p.Y(v);
                    g.DrawLine(zero && Math.Abs(v) < 1e-9 ? zeroLine : grid, p.Area.Left, y, p.Area.Right, y);
                    string s = format(v);
                    Say(g, s, sf, SwimTheme.Dim, p.Area.Left - 10 - Width(g, s, sf), y - 10);
                }
            }

            double every = p.T1 > 16 ? 4 : p.T1 > 7 ? 2 : 1;
            using (Pen tick = new Pen(SwimTheme.Faint))
            {
                for (double t = 0; t <= p.T1 + 1e-9; t += every)
                {
                    float x = p.X(t);
                    g.DrawLine(tick, x, p.Area.Bottom, x, p.Area.Bottom + 5);
                    string s = t.ToString("0", CultureInfo.InvariantCulture);
                    Say(g, s, sf, SwimTheme.Dim, x - Width(g, s, sf) / 2, p.Area.Bottom + 6);
                }
            }

            AxisName(g, p.Area, m.FromHorn ? SwimLang.T("χρόνος από το σήμα (s)") : SwimLang.T("χρόνος από την πρώτη κίνηση (s)"));
            return p;
        }

        private void Event(Graphics g, SwimPlot p, Model m, double sensorTime, string label, int row)
        {
            if (double.IsNaN(sensorTime))
                return;

            float x = p.X(sensorTime - m.Origin);
            Dashed(g, x, p.Area.Top, p.Area.Bottom, Color.FromArgb(70, 100, 120));
            using (SolidBrush b = new SolidBrush(SwimTheme.Dim))
                SwimTheme.Tracked(g, SwimLang.Upper(label), EventFont, b, x + 5, p.Area.Top + 2 + 19 * row, 0.08f);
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

            /// <summary>
            /// (2.56.11) Where its speed and distance are known to (sensor seconds): a little after its last distance of the video when it
            /// has no touch (a start of 15 m), else its end. Beyond it they are not drawn (the sensor alone drifts).
            /// </summary>
            public double SpeedEnd = double.NaN;

            /// <summary>(2.56.11) The distances of Splits that are clicks of the video (the rest ≈ from the curve).</summary>
            public HashSet<int> Exact = new HashSet<int>();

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

            /// <summary>(2.56.8) Its key (the id of its recording, else the path of its log), its number that day (0: none) and its start.</summary>
            public string Key = "";
            public int Number;
            public DateTime Start = DateTime.MinValue;

            /// <summary>
            /// (2.56.8) The attempt open: all the attempts of the athlete that day of its kind and style, by time, it among them (null for
            /// the others, and for one alone).
            /// </summary>
            public List<Model> Day;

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
                m.Key = m.TakeId.Length > 0 ? m.TakeId : m.Path;
                m.Number = SwimSensorDay.NumberOf(m.Take);
                m.Start = m.Take != null ? m.Take.Start : DateTime.MinValue;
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
                m.Key = m.TakeId;
                m.Analyse(recording, string.IsNullOrEmpty(style) ? "fs" : style, horn);
                return m;
            }

            /// <summary>(2.56.8) The page of a recording given with its distances on the clock of its sensor (the pictures of the build).</summary>
            public static Model OfMarks(SwimImuRecording recording, string style, double horn, IList<KeyValuePair<double, double>> marks, long bytes)
            {
                Model m = new Model { Bytes = bytes };
                m.Derive(SwimImuAnalysis.Analyze(recording, string.IsNullOrEmpty(style) ? "fs" : style, horn, marks != null && marks.Count > 0 ? marks : null, double.NaN), horn);
                return m;
            }

            /// <summary>
            /// (2.56.8) Another attempt of the athlete: its log analysed as the window analyses its own (its clicks), kept while it stays
            /// the same (SwimSensorDay). Null when it is not read or the sensor did not find the attempt.
            /// </summary>
            public static Model Other(SwimTake t)
            {
                if (t == null || t.Sensor == null || string.IsNullOrEmpty(t.Sensor.Path))
                    return null;

                double horn;
                string style;
                SwimImuAnalysis a = SwimSensorDay.Analysis(t.Sensor.Path, t.Details != null ? t.Details.Style : "fs", SwimTakeTogether.MarksOf(t), double.NaN, out horn, out style);
                if (a == null)
                    return null;

                Model m = new Model { Path = t.Sensor.Path, TakeId = t.Id, Take = t, Key = t.Id, Number = SwimSensorDay.NumberOf(t), Start = t.Start };
                m.Derive(a, horn);
                return string.IsNullOrEmpty(m.Problem) ? m : null;
            }

            /// <summary>The analysis of the sensor alone and the values drawn from it.</summary>
            private void Analyse(SwimImuRecording recording, string style, double horn)
            {
                Model m = this;
                // (2.55.7) With the distances of the analysis when they are kept with the recording (the speed known), else none.
                SwimTake owner = !string.IsNullOrEmpty(TakeId) ? SwimGoProTakes.Find(TakeId) : null;
                SwimImuAnalysis a = SwimImuAnalysis.Analyze(recording, style, horn, SwimTakeTogether.MarksOf(owner), double.NaN);
                m.Derive(a, horn);
            }

            /// <summary>(2.56.8) The values drawn from an analysis (the same for the attempt open and the others of the day).</summary>
            private void Derive(SwimImuAnalysis a, double horn)
            {
                Model m = this;
                m.A = a;
                if (a.T.Length == 0 || double.IsNaN(a.Motion) || a.Speed.Length != a.T.Length || a.Distance.Length != a.T.Length || a.Roll.Length != a.T.Length)
                {
                    m.Problem = SwimLang.T("Δεν βρέθηκε η προσπάθεια στην καταγραφή του αισθητήρα.");
                    return;
                }

                m.FromHorn = !double.IsNaN(horn) && horn <= a.Motion + 0.5;
                m.Origin = m.FromHorn ? horn : a.Motion;
                // (2.56.11) To the end of the attempt (before: the end of the log, 80 s after a start of 15 m), its speed to its last click.
                double last = a.T[a.T.Length - 1];
                m.End = !double.IsNaN(a.End) ? a.End + 0.4 : (!double.IsNaN(a.Touch) ? a.Touch + 0.4 : last);
                m.SpeedEnd = a.SpeedKnown && double.IsNaN(a.Touch) && !double.IsNaN(a.KnownTo) ? Math.Min(m.End, a.KnownTo + 0.3) : m.End;
                m.Time = !double.IsNaN(a.Touch) ? a.Touch - m.Origin : double.NaN;
                m.Under = !double.IsNaN(a.Breakout) ? a.Breakout - m.Origin : double.NaN;
                m.HeadOffset = !double.IsNaN(a.HeadOffset) ? a.HeadOffset : 1.0;
                double swimTo = !double.IsNaN(a.SwimTo) ? a.SwimTo : (!double.IsNaN(a.Touch) ? a.Touch : last);
                double swimFrom = a.SwimStart;
                if (!double.IsNaN(swimFrom))
                    m.Strokes = a.Strokes.Count(s => s >= swimFrom - 0.05 && s <= swimTo);

                // ≈ The speed of the swim: from a second after the breakout (the first regular cycle) to its end, the speed known.
                // (2.56.16) The speed as before (SwimOn); the strokes to the last distance clicked (swimTo).
                double speedTo = Math.Min(!double.IsNaN(a.SwimOn) ? a.SwimOn : swimTo, m.SpeedEnd);
                if (a.SpeedKnown && !double.IsNaN(swimFrom) && speedTo - swimFrom > 2)
                {
                    double sum = 0;
                    int count = 0;
                    for (int i = 0; i < a.T.Length; i++)
                    {
                        if (a.T[i] >= swimFrom + 1 && a.T[i] <= speedTo - 0.3)
                        {
                            sum += a.Speed[i];
                            count++;
                        }
                    }

                    if (count > 10)
                        m.SwimSpeed = sum / count;
                }

                // The head at each 5 m: (2.56.11) a click of the video where there is one (before: where the curve put it, up to 0.2 s
                // off the click), else ≈ from the curve, short of the last click (no touch) or to the touch.
                double farthest = a.Anchors.Count > 0 ? a.Anchors.Max(s => s.Value) : 0;
                foreach (int d in new[] { 5, 10, 15, 20, 25 })
                {
                    double at = double.NaN;
                    KeyValuePair<double, double> clicked = a.Anchors.FirstOrDefault(s => Math.Abs(s.Value - d) < 0.01);
                    if (d < 25 && clicked.Key > 0)
                    {
                        m.Exact.Add(d);
                        m.Splits.Add(new KeyValuePair<int, double>(d, clicked.Key - m.Origin));
                        continue;
                    }

                    bool reach = a.SpeedKnown && (!double.IsNaN(a.Touch) || d < farthest);
                    for (int i = 1; i < a.T.Length && reach; i++)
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
                if (a.Heave.Length != a.T.Length || a.Sway.Length != a.T.Length || double.IsNaN(a.SwimStart))
                    return;

                // (2.56.11) To the end of the swim; a cycle two turns of the roll, or one rise of a breaststroke (PerCycle).
                double to = !double.IsNaN(a.SwimTo) ? a.SwimTo : (!double.IsNaN(a.Touch) ? a.Touch : a.T[a.T.Length - 1]);
                List<double> strokes = a.Strokes.Where(s => s >= a.SwimStart && s <= to - 0.2).ToList();
                const int samples = 100;
                double[] meanX = new double[samples], meanY = new double[samples];
                int used = 0;
                int step = Math.Max(1, a.PerCycle);
                for (int k = step; k + step < strokes.Count; k += step)
                {
                    double from = strokes[k], until = strokes[k + step];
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
