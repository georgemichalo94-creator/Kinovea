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
using System.Linq;
using System.Windows.Forms;
using Kinovea.Services;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.27.0) The live panel of the wall of cameras, in the free place of the wall (five cameras: the sixth place): the state of all
    /// the cameras (the recording and its time, ready, paused) and a line per camera (its number, its name, images per second, lost
    /// images). It reads the cameras four times a second while it is shown.
    /// </summary>
    public sealed class SwimLivePanel : Control
    {
        public const int TickMilliseconds = 250;

        private readonly Timer timer = new Timer();
        private Func<IList<SwimWallCamera>> provider;
        private IList<SwimWallCamera> cameras = new List<SwimWallCamera>();
        private bool failedLogged;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public SwimLivePanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = SwimTheme.Surface;
            timer.Interval = TickMilliseconds;
            timer.Tick += (s, e) => Pull();
        }

        /// <summary>Where the panel reads the cameras of the wall, in their order.</summary>
        public void SetProvider(Func<IList<SwimWallCamera>> provider)
        {
            this.provider = provider;
            Pull();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            timer.Enabled = Visible;
            if (Visible)
                Pull();
        }

        private void Pull()
        {
            if (provider == null || IsDisposed)
                return;

            try
            {
                cameras = provider() ?? new List<SwimWallCamera>();
            }
            catch (Exception e)
            {
                cameras = new List<SwimWallCamera>();
                if (!failedLogged)
                {
                    failedLogged = true;
                    log.Error("Error while reading the cameras for the live panel of the wall.", e);
                }
            }

            int interval = cameras.Any(c => c != null && c.Recording) ? 100 : TickMilliseconds;
            if (timer.Interval != interval)
                timer.Interval = interval;

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Draw(e.Graphics, ClientRectangle, cameras, Math.Max(1f, DeviceDpi / 96f));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Stop();
                timer.Dispose();
            }

            base.Dispose(disposing);
        }

        /// <summary>
        /// The panel in 'r': its title, the state of all the cameras and the line of each camera; wide (below the images) the state on
        /// the left and the cameras on the right, else one under the other.
        /// </summary>
        public static void Draw(Graphics g, Rectangle r, IList<SwimWallCamera> cameras, float scale)
        {
            if (g == null || r.Width < 40 || r.Height < 40)
                return;

            List<SwimWallCamera> list = cameras == null ? new List<SwimWallCamera>() : cameras.Where(c => c != null).ToList();
            SmoothingMode smoothing = g.SmoothingMode;
            TextRenderingHint hint = g.TextRenderingHint;
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                using (LinearGradientBrush back = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), SwimTheme.Raised, SwimTheme.Surface, LinearGradientMode.Vertical))
                    g.FillRectangle(back, r);

                using (Pen scan = new Pen(Color.FromArgb(9, 143, 243, 255), 1f))
                {
                    for (int y = r.Top + 2; y < r.Bottom - 1; y += 4)
                        g.DrawLine(scan, r.Left + 1, y, r.Right - 1, y);
                }

                // Its size from its shape: wide (below the images), tall and narrow (beside them), or about the shape of an image.
                bool wide = r.Width > r.Height * 2.3f;
                bool tall = r.Height > r.Width * 1.6f;
                float size = wide ? r.Height / 230f : (tall ? r.Width / 290f : Math.Min(r.Width / 380f, r.Height / 300f));
                float s = Math.Max(1f, scale) * Math.Max(0.8f, Math.Min(1.45f, size));
                float pad = 18 * s;

                // The fonts (in points, which already follow the DPI) only with the size of the panel.
                float fs = s / Math.Max(1f, scale);
                SwimTheme.Brackets(g, RectangleF.Inflate(r, -6 * s, -6 * s), SwimTheme.Accent, 0.55f);

                RectangleF state, rows;
                if (wide)
                {
                    float split = Math.Max(250 * s, r.Width * 0.36f);
                    state = new RectangleF(r.Left + pad, r.Top + pad, split - pad * 1.5f, r.Height - 2 * pad);
                    rows = new RectangleF(r.Left + split + pad * 0.5f, r.Top + pad, r.Width - split - pad * 1.5f, r.Height - 2 * pad);
                    using (Pen line = new Pen(SwimTheme.GridLine, 1f))
                        g.DrawLine(line, r.Left + split, r.Top + pad, r.Left + split, r.Bottom - pad);
                }
                else
                {
                    state = new RectangleF(r.Left + pad, r.Top + pad, r.Width - 2 * pad, 0);
                    rows = RectangleF.Empty;
                }

                float bottom = DrawState(g, state, list, wide, s, fs);
                if (!wide)
                {
                    float hintHeight = 22 * s;
                    bool withHint = r.Height - (bottom - r.Top) > list.Count * 24 * s + hintHeight + pad * 2;
                    rows = new RectangleF(r.Left + pad, bottom + 12 * s, r.Width - 2 * pad, r.Bottom - pad - (bottom + 12 * s) - (withHint ? hintHeight : 0));
                    using (Pen line = new Pen(SwimTheme.GridLine, 1f))
                        g.DrawLine(line, r.Left + pad, bottom + 5 * s, r.Right - pad, bottom + 5 * s);

                    if (withHint)
                        DrawHint(g, new RectangleF(r.Left + pad, r.Bottom - pad - hintHeight + 4 * s, r.Width - 2 * pad, hintHeight), fs);
                }

                // (2.28.0) During an attempt (after its horn) the times of the lines instead of the cameras.
                if (SwimLiveAttempts.Current != null && list.Any(c => c.Recording) && TimeLines(list).Count > 0)
                    DrawTimes(g, rows, list, s, fs);
                else
                    DrawRows(g, rows, list, s, fs);
            }
            catch (Exception e)
            {
                log.Error("Error while drawing the live panel of the wall of cameras.", e);
            }
            finally
            {
                g.SmoothingMode = smoothing;
                g.TextRenderingHint = hint;
            }
        }

        /// <summary>The title and the state of all the cameras; returns the bottom of what was drawn.</summary>
        private static float DrawState(Graphics g, RectangleF r, List<SwimWallCamera> list, bool wide, float s, float fs)
        {
            int loaded = list.Count(c => c.Loaded);
            int streaming = list.Count(c => c.Loaded && c.Connected && c.Grabbing && c.Fps > 0);
            bool recording = list.Any(c => c.Recording);
            double seconds = recording ? list.Where(c => c.Recording).Max(c => c.RecordingSeconds) : 0;
            bool paused = loaded > 0 && list.Where(c => c.Loaded).All(c => !c.Grabbing);

            float y = r.Top;
            Font title = SwimCaptureWall.Display(9.5f * fs);
            using (SolidBrush accent = new SolidBrush(SwimTheme.Accent))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Ζωντανή εικόνα")), title, accent, r.Left, y);

            string count = SwimLang.Upper(list.Count == 1 ? SwimLang.T("1 κάμερα") : SwimLang.F($"{list.Count} κάμερες"));
            float countWidth = SwimTheme.TrackedWidth(g, count, title);
            if (countWidth < r.Width * 0.45f)
            {
                using (SolidBrush faint = new SolidBrush(SwimTheme.Faint))
                    SwimTheme.Tracked(g, count, title, faint, r.Right - countWidth, y);
            }

            y += title.GetHeight(g) + 14 * s;

            string label, value, sub;
            Color labelColor, valueColor, glow;
            float valueSize = wide ? 30f : 32f;
            DateTime now = DateTime.Now;
            DateTime horn = SwimCaptureWall.SignalHorn;
            bool marks = recording && horn != DateTime.MinValue && now < horn && (horn - now).TotalSeconds < 10;
            bool fromHorn = recording && horn != DateTime.MinValue && now >= horn && (now - horn).TotalSeconds <= seconds + 0.5;
            if (marks)
            {
                label = SwimLang.T("Σήμα εκκίνησης");
                labelColor = SwimTheme.Amber;
                value = "TAKE YOUR MARKS";
                valueColor = SwimTheme.Amber;
                glow = SwimTheme.Amber;
                valueSize = wide ? 22f : 24f;
                sub = SwimLang.F($"η κόρνα σε {(horn - now).TotalSeconds:0.0} s");
            }
            else if (fromHorn)
            {
                label = SwimLang.T("Από την κόρνα");
                labelColor = SwimTheme.Accent;
                value = SwimCaptureWall.Clock((now - horn).TotalSeconds, true);
                valueColor = SwimTheme.Text;
                glow = SwimTheme.Accent;
                sub = SwimLang.F($"εγγραφή {SwimCaptureWall.Clock(seconds, true)}");
            }
            else if (recording)
            {
                label = SwimLang.T("Γίνεται εγγραφή");
                labelColor = SwimTheme.Red;
                value = SwimCaptureWall.Clock(seconds, true);
                valueColor = SwimTheme.Text;
                glow = SwimTheme.Red;
                sub = streaming == loaded ? SwimLang.T("όλες οι κάμερες γράφουν") : SwimLang.F($"{streaming} από {loaded} κάμερες με εικόνα");
            }
            else if (loaded == 0)
            {
                label = SwimLang.T("Χωρίς κάμερες");
                labelColor = SwimTheme.Dim;
                value = "—";
                valueColor = SwimTheme.Faint;
                glow = SwimTheme.Faint;
                sub = SwimLang.T("καμία κάμερα στις οθόνες");
            }
            else if (paused)
            {
                label = SwimLang.T("Σε παύση");
                labelColor = SwimTheme.Amber;
                value = SwimCaptureWall.Clock(0, true);
                valueColor = SwimTheme.Faint;
                glow = SwimTheme.Amber;
                sub = SwimLang.T("οι κάμερες είναι σε παύση");
            }
            else
            {
                label = SwimLang.T("Έτοιμο για εγγραφή");
                labelColor = streaming == loaded ? SwimTheme.Green : SwimTheme.Amber;
                value = SwimCaptureWall.Clock(0, true);
                valueColor = SwimTheme.Faint;
                glow = SwimTheme.Accent;
                sub = SwimLang.F($"{streaming} από {loaded} κάμερες με εικόνα");
            }

            Font labelFont = SwimCaptureWall.Display(10f * fs);
            float dot = 9 * s;
            float labelHeight = labelFont.GetHeight(g);
            using (SolidBrush brush = new SolidBrush(labelColor))
            {
                if (recording && !fromHorn)
                {
                    double phase = (Environment.TickCount & int.MaxValue) % 1000 / 1000.0;
                    int alpha = (int)Math.Round(150 + 105 * Math.Cos(phase * 2 * Math.PI));
                    using (SolidBrush beat = new SolidBrush(Color.FromArgb(Math.Max(60, Math.Min(255, alpha)), labelColor)))
                        g.FillEllipse(beat, r.Left, y + (labelHeight - dot) / 2f, dot, dot);
                }
                else
                {
                    g.FillEllipse(brush, r.Left, y + (labelHeight - dot) / 2f, dot, dot);
                }

                SwimTheme.Tracked(g, SwimLang.Upper(label), labelFont, brush, r.Left + dot + 8 * s, y);
            }

            y += labelHeight + 2 * s;
            Font big = SwimCaptureWall.FontOf(SwimTheme.LightFamily, valueSize * fs);
            SwimTheme.GlowText(g, value, big, valueColor, glow, new PointF(r.Left - 3 * s, y), recording ? 1f : 0.35f);
            y += big.GetHeight(g) + 2 * s;

            Font subFont = SwimCaptureWall.Display(9.5f * fs);
            using (SolidBrush brush = new SolidBrush(!recording && loaded > 0 && streaming < loaded ? SwimTheme.Amber : SwimTheme.Dim))
            using (StringFormat format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(sub, subFont, brush, new RectangleF(r.Left, y, Math.Max(10, r.Width), subFont.GetHeight(g) + 2), format);

            y += subFont.GetHeight(g);
            if (wide && r.Bottom - y > 30 * s)
                DrawHint(g, new RectangleF(r.Left, r.Bottom - 20 * s, r.Width, 20 * s), fs);

            return y;
        }

        /// <summary>(2.28.0) The distances of the lines whose times the panel shows (5 m and farther, four at most).</summary>
        private static List<double> TimeLines(List<SwimWallCamera> list)
        {
            return list.Where(c => c.Loaded && SwimWallPlaces.Under(c.Distance) && c.Distance >= 4.99).Select(c => c.Distance).Distinct().OrderBy(d => d).Take(4).ToList();
        }

        /// <summary>
        /// (2.28.0) The times of the lines in the attempt going on (≈: from the live images), one per line with the time of the last
        /// attempt beside it, and under them the state of the cameras in one line.
        /// </summary>
        private static void DrawTimes(Graphics g, RectangleF r, List<SwimWallCamera> list, float s, float fs)
        {
            List<double> lines = TimeLines(list);
            if (lines.Count == 0 || r.Width < 80 || r.Height < 30)
                return;

            SwimLiveAttempt last = SwimLiveAttempts.Last;
            float rowHeight = Math.Min(36 * s, r.Height / (lines.Count + 1));
            Font label = SwimCaptureWall.Display(12f * fs * rowHeight / (36 * s));
            Font value = SwimCaptureWall.Display(17f * fs * rowHeight / (36 * s));
            Font small = SwimCaptureWall.Display(9f * fs * rowHeight / (36 * s));
            float y = r.Top;
            for (int i = 0; i < lines.Count; i++)
            {
                double d = lines[i];
                SwimWallCamera camera = list.FirstOrDefault(c => c.Loaded && Math.Abs(c.Distance - d) < 0.01 && !double.IsNaN(c.Crossed)) ??
                    list.FirstOrDefault(c => c.Loaded && Math.Abs(c.Distance - d) < 0.01);
                bool seen = camera != null && !double.IsNaN(camera.Crossed);
                RectangleF row = new RectangleF(r.Left, y, r.Width, rowHeight);
                if (i > 0)
                {
                    using (Pen sep = new Pen(SwimTheme.GridLine, 1f))
                        g.DrawLine(sep, row.Left, row.Top, row.Right, row.Top);
                }

                using (SolidBrush brush = new SolidBrush(seen ? SwimTheme.Accent : SwimTheme.Text))
                using (StringFormat left = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(SwimWallPlaces.Label(d), label, brush, row, left);

                string text = seen ? "≈" + camera.Crossed.ToString("0.00", CultureInfo.InvariantCulture) : "–.––";
                float valueWidth = g.MeasureString(text, value).Width;
                using (SolidBrush brush = new SolidBrush(seen ? SwimTheme.Accent : SwimTheme.Faint))
                using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(text, value, brush, row, right);

                double before = last == null ? double.NaN : last.TimeAt(d);
                if (!double.IsNaN(before))
                {
                    string previous = SwimLang.F($"πριν {before.ToString("0.00", CultureInfo.InvariantCulture)}");
                    using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
                    using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                        g.DrawString(previous, small, brush, new RectangleF(row.Left, row.Top, Math.Max(10, row.Width - valueWidth - 14 * s), row.Height), right);
                }

                y += rowHeight;
            }

            // The cameras in one line under the times.
            int recording = list.Count(c => c.Loaded && c.Recording);
            int loaded = list.Count(c => c.Loaded);
            long drops = list.Where(c => c.Loaded && !c.OnCamera).Sum(c => c.Drops);
            double fps = list.Where(c => c.Loaded && c.Fps > 0).Select(c => c.Fps).DefaultIfEmpty(0).Min();
            string state = SwimLang.F($"{recording}/{loaded} κάμερες γράφουν") + (fps > 0 ? string.Format(CultureInfo.InvariantCulture, " · {0:0} fps", fps) : "") +
                (drops > 0 ? " · " + SwimLang.F($"{drops} χαμένα καρέ") : "");
            float dot = 7 * s;
            float cy = Math.Min(r.Bottom - small.GetHeight(g) / 2f, y + 6 * s + small.GetHeight(g) / 2f);
            using (SolidBrush brush = new SolidBrush(drops > 0 ? SwimTheme.Amber : (recording == loaded ? SwimTheme.Green : SwimTheme.Red)))
                g.FillEllipse(brush, r.Left, cy - dot / 2f, dot, dot);
            using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
            using (StringFormat left = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(state, small, brush, new RectangleF(r.Left + dot + 6 * s, cy - small.GetHeight(g), Math.Max(10, r.Width - dot - 6 * s), small.GetHeight(g) * 2), left);
        }

        /// <summary>One line per camera: its number, its name and its state, in one or two columns.</summary>
        private static void DrawRows(Graphics g, RectangleF r, List<SwimWallCamera> list, float s, float fs)
        {
            if (list.Count == 0 || r.Width < 60 || r.Height < 14)
                return;

            float rowHeight = Math.Min(30 * s, Math.Max(18 * s, r.Height / list.Count));
            int perColumn = Math.Max(1, (int)Math.Floor(r.Height / rowHeight));
            int columns = Math.Min(2, (list.Count + perColumn - 1) / perColumn);
            if (columns > 1 && r.Width / columns < 170 * s)
                columns = 1;

            float columnWidth = r.Width / columns;
            float rs = Math.Min(s, rowHeight / (24f));
            for (int i = 0; i < list.Count; i++)
            {
                int column = i / perColumn;
                if (column >= columns)
                    break;

                int line = i % perColumn;
                RectangleF row = new RectangleF(r.Left + column * columnWidth + (column > 0 ? 10 * s : 0), r.Top + line * rowHeight, columnWidth - (column > 0 ? 10 * s : 0), rowHeight);
                DrawRow(g, row, list[i], rs, fs * rs / s);
            }
        }

        private static void DrawRow(Graphics g, RectangleF row, SwimWallCamera camera, float s, float fs)
        {
            float box = Math.Min(row.Height - 4 * s, 20 * s);
            float cy = row.Top + row.Height / 2f;
            RectangleF square = new RectangleF(row.Left, cy - box / 2f, box, box);
            Font numberFont = SwimCaptureWall.Display(9.5f * fs);
            Font font = SwimCaptureWall.Display(10f * fs);
            Font small = SwimCaptureWall.Display(9f * fs);

            SwimTheme.FillRounded(g, camera.Loaded ? SwimTheme.AccentDark : SwimTheme.Raised, square, 3 * s);
            using (SolidBrush brush = new SolidBrush(camera.Loaded ? SwimTheme.AccentPale : SwimTheme.Faint))
            using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(camera.Number.ToString(CultureInfo.InvariantCulture), numberFont, brush, new RectangleF(square.Left, square.Top + 0.5f * s, square.Width, square.Height), center);

            string state;
            Color stateColor, dot;
            if (!camera.Loaded)
            {
                state = SwimLang.T("χωρίς κάμερα");
                stateColor = SwimTheme.Faint;
                dot = SwimTheme.Faint;
            }
            else if (camera.Recording)
            {
                state = camera.Fps > 0 ? string.Format(CultureInfo.CurrentCulture, "REC · {0:0} fps", camera.Fps) : "REC";
                stateColor = SwimTheme.Red;
                dot = SwimTheme.Red;
            }
            else if (camera.OnCamera)
            {
                state = SwimLang.T("γράφει στην κάρτα της");
                stateColor = SwimTheme.Dim;
                dot = SwimTheme.Accent;
            }
            else if (!camera.Grabbing)
            {
                state = SwimLang.T("παύση");
                stateColor = SwimTheme.Amber;
                dot = SwimTheme.Amber;
            }
            else if (!camera.Connected || camera.Fps <= 0)
            {
                state = SwimLang.T("χωρίς εικόνα");
                stateColor = SwimTheme.Red;
                dot = SwimTheme.Red;
            }
            else
            {
                state = string.Format(CultureInfo.CurrentCulture, "{0:0} fps", camera.Fps);
                stateColor = SwimTheme.Dim;
                dot = camera.Drops > 0 || camera.Load >= 85 ? SwimTheme.Amber : SwimTheme.Green;
            }

            float dotSize = 7 * s;
            float x = row.Right - dotSize;
            using (SolidBrush brush = new SolidBrush(dot))
                g.FillEllipse(brush, x, cy - dotSize / 2f, dotSize, dotSize);

            x -= 8 * s;
            using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                float stateWidth = g.MeasureString(state, small).Width;
                using (SolidBrush brush = new SolidBrush(stateColor))
                    g.DrawString(state, small, brush, new RectangleF(x - stateWidth - 4 * s, row.Top, stateWidth + 4 * s, row.Height), right);
                x -= stateWidth + 4 * s;

                if (camera.Loaded && camera.Drops > 0 && !camera.OnCamera)
                {
                    string lost = string.Format(CultureInfo.CurrentCulture, "-{0}", camera.Drops);
                    float lostWidth = g.MeasureString(lost, small).Width;
                    using (SolidBrush brush = new SolidBrush(SwimTheme.Amber))
                        g.DrawString(lost, small, brush, new RectangleF(x - lostWidth - 8 * s, row.Top, lostWidth + 4 * s, row.Height), right);
                    x -= lostWidth + 8 * s;
                }
            }

            string name = string.IsNullOrEmpty(camera.Name) ? SwimLang.T("Κενή οθόνη") : camera.Name;
            float nameLeft = square.Right + 8 * s;
            using (SolidBrush brush = new SolidBrush(camera.Loaded ? SwimTheme.Text : SwimTheme.Faint))
            using (StringFormat format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(name, font, brush, new RectangleF(nameLeft, row.Top, Math.Max(10, x - nameLeft - 6 * s), row.Height), format);
        }

        private static void DrawHint(Graphics g, RectangleF r, float fs)
        {
            Font font = SwimCaptureWall.Display(8.5f * fs);
            using (SolidBrush brush = new SolidBrush(SwimTheme.Faint))
            using (StringFormat format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(SwimLang.T("Διπλό κλικ σε μια κάμερα: μόνη της σε όλη την οθόνη"), font, brush, r, format);
        }
    }

    /// <summary>
    /// (2.27.0) The capture folder of all the cameras, chosen in the common row (on the wall the row of each screen is hidden): the
    /// text of its button, its menu, one message when cameras have none, and different file names for the cameras that share it.
    /// </summary>
    public static class SwimCaptureFolders
    {
        public const string CameraVariable = "%camalias%";

        /// <summary>The text of the folder button for the folders of the screens (Guid.Empty: none).</summary>
        public static string Text(IList<Guid> ids)
        {
            if (ids == null || ids.Count == 0 || ids.All(id => id == Guid.Empty))
                return SwimLang.T("Φάκελος εγγραφής: κανένας");

            if (ids.Distinct().Count() > 1)
                return SwimLang.T("Φάκελος εγγραφής: διαφορετικός ανά κάμερα");

            CaptureFolder folder = Find(ids[0]);
            return folder == null ? SwimLang.T("Φάκελος εγγραφής: κανένας") : SwimLang.F($"Φάκελος: {folder.FriendlyName}");
        }

        /// <summary>The capture folder of the preferences with this id (null: none).</summary>
        public static CaptureFolder Find(Guid id)
        {
            if (id == Guid.Empty)
                return null;

            List<CaptureFolder> folders = PreferencesManager.CapturePreferences.CapturePathConfiguration.CaptureFolders;
            return folders == null ? null : folders.FirstOrDefault(f => f != null && f.Id == id);
        }

        /// <summary>The menu of the folder button: the capture folders of the preferences (the one of all the cameras checked) and their settings.</summary>
        public static void Fill(ContextMenuStrip menu, Guid current, Action<CaptureFolder> choose, Action manage)
        {
            List<ToolStripItem> old = menu.Items.Cast<ToolStripItem>().ToList();
            menu.Items.Clear();
            foreach (ToolStripItem item in old)
                item.Dispose();

            menu.Items.Add(new ToolStripMenuItem(SwimLang.T("Φάκελος εγγραφής για όλες τις κάμερες")) { Enabled = false });
            List<CaptureFolder> folders = PreferencesManager.CapturePreferences.CapturePathConfiguration.CaptureFolders ?? new List<CaptureFolder>();
            foreach (CaptureFolder folder in folders.Where(f => f != null))
            {
                CaptureFolder chosen = folder;
                ToolStripMenuItem item = new ToolStripMenuItem(folder.FriendlyName);
                item.Checked = folder.Id == current;
                item.ToolTipText = folder.Path;
                item.Click += (s, e) => choose(chosen);
                menu.Items.Add(item);
            }

            if (folders.Count == 0)
                menu.Items.Add(new ToolStripMenuItem(SwimLang.T("Κανένας φάκελος στις ρυθμίσεις")) { Enabled = false });

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem settings = new ToolStripMenuItem(SwimLang.T("Φάκελοι εγγραφής…"));
            settings.Click += (s, e) => manage();
            menu.Items.Add(settings);
        }

        /// <summary>One message for the cameras without a capture folder (instead of one per screen about a list hidden on the wall).</summary>
        public static void AlertNoFolder(IList<string> cameras)
        {
            string names = cameras == null ? "" : string.Join(", ", cameras.Where(n => !string.IsNullOrEmpty(n)));
            string text = SwimLang.T("Δεν έχει οριστεί φάκελος εγγραφής") + (names.Length > 0 ? ": " + names : "") + ".\n\n" +
                SwimLang.T("Διάλεξε φάκελο για όλες τις κάμερες από το κουμπί «Φάκελος» της κάτω μπάρας.");
            MessageBox.Show(text, "Kinovea Swim", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>
        /// The file names of cameras that write in the same folder with the same pattern: those without the name of their camera get it
        /// at the end (-%camalias%), so that the files of one start never have the same name. The others stay as they are.
        /// </summary>
        public static string[] DistinctPatterns(IList<string> patterns, IList<Guid> folders)
        {
            int count = patterns == null ? 0 : patterns.Count;
            string[] result = new string[count];
            for (int i = 0; i < count; i++)
                result[i] = patterns[i] ?? "";

            for (int i = 0; i < count; i++)
            {
                if (result[i].IndexOf(CameraVariable, StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                bool shared = false;
                for (int j = 0; j < count && !shared; j++)
                {
                    shared = j != i && folders != null && j < folders.Count && i < folders.Count && folders[j] == folders[i] &&
                        string.Equals(patterns[j] ?? "", patterns[i] ?? "", StringComparison.OrdinalIgnoreCase);
                }

                if (shared)
                    result[i] = result[i] + "-" + CameraVariable;
            }

            return result;
        }
    }

    /// <summary>
    /// (2.27.0) The row of the common controls of the capture screens in the colors of Kinovea Swim: the recording of all the cameras
    /// (with its time), pause / start of all the cameras, a snapshot of all, the swap of two screens, the capture folder of all the
    /// cameras, and on the right the wall of cameras on or off. It never takes the keyboard focus.
    /// </summary>
    public sealed class SwimCaptureBar : Control
    {
        public const int PartRecord = 0, PartGrab = 1, PartSnapshot = 2, PartSwap = 3, PartWall = 4, PartFolder = 5, PartSignal = 6, PartReport = 7,
            PartAutoStop = 8, PartSensor = 9, PartNext = 10, PartCount = 11;

        /// <summary>(2.55.0) The motion sensor can be reached (the Bluetooth of Windows): its button, with its state.</summary>
        public bool SensorAvailable;

        /// <summary>(2.28.0) The report of the attempts can be shown (there is one) and is shown; the recording stops by itself after the last line.</summary>
        public bool ReportAvailable, ReportOn, AutoStopOn = true;

        /// <summary>The text of the folder button (the folder of all the cameras), and whether a camera has none (amber).</summary>
        public Func<string> FolderText;
        public Func<bool> FolderMissing;

        /// <summary>A part of the bar was clicked (one of the Part constants).</summary>
        public event Action<int> PartClicked;

        /// <summary>The cameras give their images (else they are paused: no recording).</summary>
        public bool Grabbing = true;

        /// <summary>Two screens: they can change places.</summary>
        public bool SwapAvailable;

        /// <summary>The wall of cameras is asked for, and the screens can make one.</summary>
        public bool WallOn, WallAvailable;

        private bool recording;
        private readonly Stopwatch watch = new Stopwatch();
        private readonly Timer timer = new Timer();
        private readonly ToolTip toolTip = new ToolTip { InitialDelay = 500, ReshowDelay = 100, AutoPopDelay = 9000 };
        private RectangleF[] places = new RectangleF[PartCount];
        private int hover = -1;
        private string tip;

        public SwimCaptureBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = SwimTheme.Surface;
            timer.Interval = 100;
            timer.Tick += (s, e) => Invalidate();
            SwimSensorAttempts.Changed += Sensor_Changed;
            SwimGoProTakes.Changed += Takes_Changed;
        }

        /// <summary>(2.55.0) The details of the next recordings changed (the athlete of the order): the row shows it.</summary>
        private void Takes_Changed(object sender, EventArgs e)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(Invalidate));
            }
            catch (InvalidOperationException)
            {
            }
        }

        /// <summary>(2.55.0) The sensor moved on (from its own thread): the row shows it.</summary>
        private void Sensor_Changed()
        {
            try
            {
                if (SensorAvailable && IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(Invalidate));
            }
            catch (InvalidOperationException)
            {
            }
        }

        public bool Recording
        {
            get { return recording; }
        }

        /// <summary>The time of the recording going on.</summary>
        public double RecordingSeconds
        {
            get { return watch.Elapsed.TotalSeconds; }
        }

        /// <summary>The recording of the cameras started or stopped (its time starts at the first start).</summary>
        public void SetRecording(bool on)
        {
            if (on && !recording)
                watch.Restart();
            else if (!on)
                watch.Reset();

            recording = on;
            timer.Enabled = on;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Draw(e.Graphics, ClientRectangle);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int part = Hit(e.Location);
            if (part != hover)
            {
                hover = part;
                Cursor = part >= 0 && PartEnabled(part) ? Cursors.Hand : Cursors.Default;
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

            int part = Hit(e.Location);

            // (2.55.0) «⏭ Επόμενος αθλητής»: here (what happened in its tip).
            if (part == PartNext)
            {
                string message;
                SwimGoProTakes.NextInOrder(out message);
                tip = message;
                toolTip.Show(message, this, e.Location.X, Math.Max(0, e.Location.Y - 40), 3000);
                Invalidate();
                return;
            }

            if (part >= 0 && PartEnabled(part) && PartClicked != null)
                PartClicked(part);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SwimSensorAttempts.Changed -= Sensor_Changed;
                SwimGoProTakes.Changed -= Takes_Changed;
                timer.Stop();
                timer.Dispose();
                toolTip.Dispose();
            }

            base.Dispose(disposing);
        }

        /// <summary>The place of a part in the bar (empty when it is not shown), for the menu of the folder.</summary>
        public RectangleF PartPlace(int part)
        {
            return part >= 0 && part < places.Length ? places[part] : RectangleF.Empty;
        }

        private int Hit(Point point)
        {
            for (int i = 0; i < places.Length; i++)
            {
                if (!places[i].IsEmpty && places[i].Contains(point))
                    return i;
            }

            return -1;
        }

        private bool PartEnabled(int part)
        {
            switch (part)
            {
                case PartSignal: return (Grabbing || recording) && !SwimStartSignal.Playing;
                case PartRecord: return Grabbing || recording;
                case PartSwap: return SwapAvailable;
                case PartWall: return WallAvailable;
                case PartReport: return ReportAvailable;
                case PartSensor: return SensorAvailable;
                default: return true;
            }
        }

        private string Tip(int part)
        {
            switch (part)
            {
                case PartRecord: return recording ? SwimLang.T("Σταματά την εγγραφή σε όλες τις κάμερες μαζί.") : SwimLang.T("Ξεκινά την εγγραφή σε όλες τις κάμερες μαζί.");
                case PartGrab: return Grabbing ? SwimLang.T("Παύση της εικόνας όλων των καμερών.") : SwimLang.T("Η εικόνα όλων των καμερών συνεχίζει.");
                case PartSnapshot: return SwimLang.T("Στιγμιότυπο από όλες τις κάμερες.");
                case PartFolder: return SwimLang.T("Ο φάκελος όπου γράφουν όλες οι κάμερες. Πάτησε για να τον αλλάξεις.");
                case PartSignal: return SwimLang.T("«Take your marks», 1 s, κόρνα: ξεκινά την εγγραφή όλων των καμερών (αν δεν γράφουν) και η κόρνα γίνεται το 0 του χρόνου των βίντεο.");
                case PartSensor: return SwimSensorAttempts.On ? SwimSensorAttempts.Status :
                    SwimLang.T("Αισθητήρας κίνησης (Movesense) στον κολυμβητή: γράφει με τις κάμερες και κατεβαίνει μόλις βγει από το νερό. Πάτησε για να τον ενεργοποιήσεις και να διαλέξεις ποιον.");
                case PartSwap: return SwimLang.T("Οι δύο οθόνες αλλάζουν θέση.");
                case PartNext:
                    {
                        SwimTakeDetails d = SwimGoProTakes.Next;
                        if (!d.HasOrder)
                            return null;

                        int place = Math.Max(0, Math.Min(d.Queue.Count - 1, d.Current));
                        string now = string.Format(CultureInfo.InvariantCulture, SwimLang.T("Τώρα: {0} ({1}/{2})."), d.SwimmerName, place + 1, d.Queue.Count);
                        return place + 1 < d.Queue.Count ?
                            now + "\n" + string.Format(CultureInfo.InvariantCulture, SwimLang.T("Πάτησε: οι επόμενες εγγραφές του {0} ({1}/{2})."), d.Queue[place + 1].Athlete, place + 2, d.Queue.Count) :
                            now + "\n" + SwimLang.T("Τέλος της σειράς: αυτός είναι ο τελευταίος αθλητής.");
                    }
                case PartReport: return ReportOn ? SwimLang.T("Η αναφορά των προσπαθειών. Πάτησε για τις κάμερες.") :
                    SwimLang.T("Η αναφορά των προσπαθειών: η ταχύτητα κατά μήκος της πισίνας και οι χρόνοι των τελευταίων 5.");
                case PartAutoStop: return AutoStopOn ? SwimLang.T("Η εγγραφή σταματά μόνη της 2 s μετά την τελευταία γραμμή (το πολύ 25 s μετά την κόρνα). Πάτησε για να το σβήσεις.") :
                    SwimLang.T("Το αυτόματο στοπ είναι σβηστό: η εγγραφή σταματά με το ΣΤΟΠ. Πάτησε για να το ανάψεις.");
                case PartWall: return WallOn ? SwimLang.T("Τοίχος καμερών: μόνο οι εικόνες, ενωμένες. Πάτησε για τις κλασικές οθόνες με τα κουμπιά τους.") :
                    SwimLang.T("Κλασικές οθόνες. Πάτησε για τον τοίχο καμερών: μόνο οι εικόνες, ενωμένες, με τα στοιχεία τους πάνω τους.");
                default: return null;
            }
        }

        /// <summary>The bar in 'r' (its parts are kept for the mouse).</summary>
        public void Draw(Graphics g, Rectangle r)
        {
            if (g == null || r.Width < 40 || r.Height < 16)
                return;

            SmoothingMode smoothing = g.SmoothingMode;
            TextRenderingHint hint = g.TextRenderingHint;
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                float s = Math.Max(1f, DeviceDpi / 96f);
                using (SolidBrush back = new SolidBrush(SwimTheme.Surface))
                    g.FillRectangle(back, r);
                using (Pen line = new Pen(SwimTheme.GridLine, 1f))
                    g.DrawLine(line, r.Left, r.Top, r.Right, r.Top);

                RectangleF[] next = new RectangleF[PartCount];
                float height = Math.Min(32 * s, r.Height - 10 * s);
                float top = r.Top + (r.Height - height) / 2f;
                float x = r.Left + 14 * s;
                Font font = SwimCaptureWall.Display(10f);
                Font caption = SwimCaptureWall.Display(8.5f);

                string all = SwimLang.Upper(SwimLang.T("Όλες οι κάμερες"));
                float captionWidth = SwimTheme.TrackedWidth(g, all, caption);

                // (2.28.0) On the wall: the automatic stop after the last line and the report of the attempts.
                bool wallParts = WallOn && WallAvailable;
                string autoText = SwimLang.T("Αυτόματο στοπ");
                string reportText = SwimLang.Upper(SwimLang.T("Αναφορά"));
                float autoWidth = wallParts ? g.MeasureString(autoText, font).Width + 46 * s : 0;
                float reportWidth = wallParts ? SwimTheme.TrackedWidth(g, reportText, font, 0.08f) + 48 * s : 0;

                // (2.55.0) The motion sensor: wide enough for its longest state.
                string sensorName = SwimLang.Upper(SwimLang.T("Αισθητήρας"));
                float sensorWidth = 0;
                if (SensorAvailable)
                {
                    foreach (string state in new[] { SwimLang.T("ΣΥΝΔΕΣΗ"), SwimLang.T("ΓΡΑΦΕΙ"), SwimLang.T("ΣΤΟ ΝΕΡΟ"), SwimLang.T("ΚΛΕΙΝΕΙ"), SwimLang.T("ΑΝΑΜΟΝΗ"), "100 %" })
                        sensorWidth = Math.Max(sensorWidth, SwimTheme.TrackedWidth(g, sensorName + "  " + state, font, 0.08f));
                    sensorWidth += 48 * s;
                }

                float fixedWidth = (SensorAvailable ? sensorWidth + 12 * s : 0) + 14 * s + (SwimTheme.TrackedWidth(g, "TAKE YOUR MARKS", font, 0.08f) + 50 * s) + (SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Στοπ")) + "  00:00.0", font, 0.08f) + 52 * s) +
                    (SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Έναρξη")), font, 0.08f) + 48 * s) + (SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Στιγμιότυπο")), font, 0.08f) + 48 * s) +
                    (wallParts ? autoWidth + reportWidth + 20 * s : 0) + (WallAvailable ? SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Τοίχος καμερών")), font, 0.08f) + 48 * s : 0) + 60 * s;
                if (r.Width > 700 * s && r.Width - fixedWidth - 200 * s > captionWidth + 16 * s)
                {
                    using (SolidBrush faint = new SolidBrush(SwimTheme.Faint))
                        SwimTheme.Tracked(g, all, caption, faint, x, r.Top + (r.Height - caption.GetHeight(g)) / 2f);
                    x += captionWidth + 16 * s;
                }

                // The start signal, first: the cameras record, «Take your marks», 1 s, the horn.
                bool signalPlaying = SwimStartSignal.Playing;
                string signalText = signalPlaying ? "TAKE YOUR MARKS" : SwimLang.Upper(SwimLang.T("Σήμα εκκίνησης"));
                float signalWidth = Math.Max(SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Σήμα εκκίνησης")), font, 0.08f), SwimTheme.TrackedWidth(g, "TAKE YOUR MARKS", font, 0.08f)) + 50 * s;
                next[PartSignal] = new RectangleF(x, top, signalWidth, height);
                x += signalWidth + 8 * s;

                string recordText = recording ? SwimLang.Upper(SwimLang.T("Στοπ")) + "  " + SwimCaptureWall.Clock(watch.Elapsed.TotalSeconds, true) : SwimLang.Upper(SwimLang.T("Εγγραφή"));
                float recordWidth = Math.Max(SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Εγγραφή")), font, 0.08f),
                    SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Στοπ")) + "  00:00.0", font, 0.08f)) + 52 * s;
                next[PartRecord] = new RectangleF(x, top, recordWidth, height);
                x += recordWidth + 8 * s;

                string grabText = SwimLang.Upper(Grabbing ? SwimLang.T("Παύση") : SwimLang.T("Έναρξη"));
                float grabWidth = Math.Max(SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Παύση")), font, 0.08f), SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Έναρξη")), font, 0.08f)) + 48 * s;
                next[PartGrab] = new RectangleF(x, top, grabWidth, height);
                x += grabWidth + 8 * s;

                string snapshotText = SwimLang.Upper(SwimLang.T("Στιγμιότυπο"));
                float snapshotWidth = SwimTheme.TrackedWidth(g, snapshotText, font, 0.08f) + 48 * s;
                next[PartSnapshot] = new RectangleF(x, top, snapshotWidth, height);
                x += snapshotWidth + 8 * s;

                string swapText = SwimLang.Upper(SwimLang.T("Εναλλαγή"));
                if (SwapAvailable)
                {
                    float swapWidth = SwimTheme.TrackedWidth(g, swapText, font, 0.08f) + 48 * s;
                    next[PartSwap] = new RectangleF(x, top, swapWidth, height);
                    x += swapWidth + 8 * s;
                }

                string wallText = SwimLang.Upper(SwimLang.T("Τοίχος καμερών"));
                float wallLeft = r.Right - 14 * s;
                if (WallAvailable)
                {
                    float wallWidth = SwimTheme.TrackedWidth(g, wallText, font, 0.08f) + 48 * s;
                    wallLeft = Math.Max(x + 8 * s, r.Right - 14 * s - wallWidth);
                    next[PartWall] = new RectangleF(wallLeft, top, wallWidth, height);
                }

                if (wallParts)
                {
                    float reportLeft = Math.Max(x + 8 * s, wallLeft - 8 * s - reportWidth);
                    next[PartReport] = new RectangleF(reportLeft, top, reportWidth, height);
                    wallLeft = reportLeft;
                    float autoLeft = Math.Max(x + 8 * s, wallLeft - 12 * s - autoWidth);
                    next[PartAutoStop] = new RectangleF(autoLeft, top, autoWidth, height);
                    wallLeft = autoLeft;
                }

                // (2.55.0) «⏭ Επόμενος αθλητής» of an order one at a time, between the recordings, left of the parts of the right.
                SwimTakeDetails nextDetails = SwimGoProTakes.Next;
                bool nextShown = !recording && nextDetails.HasOrder;
                string nextText = SwimLang.Upper(SwimLang.T("Επόμενος αθλητής"));
                if (nextShown)
                {
                    float nextWidth = SwimTheme.TrackedWidth(g, nextText, font, 0.08f) + 52 * s;
                    float nextLeft = Math.Max(x + 8 * s, wallLeft - 12 * s - nextWidth);
                    next[PartNext] = new RectangleF(nextLeft, top, nextWidth, height);
                    wallLeft = nextLeft;
                }

                // (2.55.0) The motion sensor, left of the parts of the right.
                string sensorShort = SensorAvailable ? SwimSensorAttempts.Short : "";
                string sensorText = sensorName + (sensorShort.Length > 0 ? "  " + sensorShort : "");
                if (SensorAvailable)
                {
                    float sensorLeft = Math.Max(x + 8 * s, wallLeft - 12 * s - sensorWidth);
                    next[PartSensor] = new RectangleF(sensorLeft, top, sensorWidth, height);
                    wallLeft = sensorLeft;
                }

                // The capture folder of all the cameras, after the buttons (its name cut if the row is short).
                string folderText = null;
                bool folderMissing = false;
                try
                {
                    folderText = FolderText != null ? FolderText() : null;
                    folderMissing = FolderMissing != null && FolderMissing();
                }
                catch (Exception e)
                {
                    log.Error("Error while reading the capture folder of the cameras.", e);
                }

                Font folderFont = SwimCaptureWall.Display(10f);
                if (!string.IsNullOrEmpty(folderText))
                {
                    float folderLeft = x + 10 * s;
                    float folderWidth = Math.Min(g.MeasureString(folderText, folderFont).Width + 58 * s, Math.Min(380 * s, wallLeft - 12 * s - folderLeft));
                    if (folderWidth > 90 * s)
                        next[PartFolder] = new RectangleF(folderLeft, top, folderWidth, height);
                }

                places = next;

                bool signalOn = PartEnabled(PartSignal);
                DrawButton(g, next[PartSignal], signalPlaying ? Color.FromArgb(200, 150, 92, 20) : (signalOn ? Color.FromArgb(60, SwimTheme.AmberDark) : SwimTheme.Raised),
                    signalPlaying || signalOn ? SwimTheme.Amber : SwimTheme.Border, signalPlaying ? Color.White : (signalOn ? SwimTheme.Amber : SwimTheme.Faint), signalText, font, s,
                    (gg, icon, ink) => SwimCaptureWall.IconHorn(gg, icon, ink, s), hover == PartSignal && signalOn);

                // The recording: red with its time while it goes on.
                RectangleF rec = next[PartRecord];
                bool recordOn = PartEnabled(PartRecord);
                if (recording)
                    DrawButton(g, rec, Color.FromArgb(196, 38, 46), Color.FromArgb(255, 120, 120), Color.White, recordText, font, s, (gg, icon, ink) => { using (SolidBrush b = new SolidBrush(ink)) gg.FillRectangle(b, RectangleF.Inflate(icon, -icon.Width * 0.12f, -icon.Height * 0.12f)); }, hover == PartRecord);
                else
                    DrawButton(g, rec, recordOn ? Color.FromArgb(70, 120, 20, 28) : SwimTheme.Raised, recordOn ? SwimTheme.Red : SwimTheme.Border, recordOn ? SwimTheme.Text : SwimTheme.Faint, recordText, font, s,
                        (gg, icon, ink) => { using (SolidBrush b = new SolidBrush(recordOn ? SwimTheme.Red : SwimTheme.Faint)) gg.FillEllipse(b, icon); }, hover == PartRecord && recordOn);

                DrawButton(g, next[PartGrab], SwimTheme.Raised, SwimTheme.Border, Grabbing ? SwimTheme.Text : SwimTheme.Amber, grabText, font, s, (gg, icon, ink) =>
                {
                    using (SolidBrush b = new SolidBrush(ink))
                    {
                        if (Grabbing)
                        {
                            gg.FillRectangle(b, icon.Left + icon.Width * 0.12f, icon.Top, icon.Width * 0.28f, icon.Height);
                            gg.FillRectangle(b, icon.Left + icon.Width * 0.60f, icon.Top, icon.Width * 0.28f, icon.Height);
                        }
                        else
                        {
                            gg.FillPolygon(b, new[] { new PointF(icon.Left + icon.Width * 0.15f, icon.Top), new PointF(icon.Right, icon.Top + icon.Height / 2f), new PointF(icon.Left + icon.Width * 0.15f, icon.Bottom) });
                        }
                    }
                }, hover == PartGrab);

                DrawButton(g, next[PartSnapshot], SwimTheme.Raised, SwimTheme.Border, SwimTheme.Text, snapshotText, font, s, (gg, icon, ink) => SwimCaptureWall.IconCamera(gg, icon, ink, s), hover == PartSnapshot);

                if (SwapAvailable)
                {
                    DrawButton(g, next[PartSwap], SwimTheme.Raised, SwimTheme.Border, SwimTheme.Text, swapText, font, s, (gg, icon, ink) =>
                    {
                        using (Pen p = new Pen(ink, Math.Max(1.4f, 1.6f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        {
                            float y1 = icon.Top + icon.Height * 0.3f, y2 = icon.Top + icon.Height * 0.72f, a = icon.Width * 0.22f;
                            gg.DrawLine(p, icon.Left, y1, icon.Right, y1);
                            gg.DrawLines(p, new[] { new PointF(icon.Right - a, y1 - a), new PointF(icon.Right, y1), new PointF(icon.Right - a, y1 + a) });
                            gg.DrawLine(p, icon.Right, y2, icon.Left, y2);
                            gg.DrawLines(p, new[] { new PointF(icon.Left + a, y2 - a), new PointF(icon.Left, y2), new PointF(icon.Left + a, y2 + a) });
                        }
                    }, hover == PartSwap);
                }

                if (!next[PartFolder].IsEmpty)
                    DrawFolder(g, next[PartFolder], folderText, folderMissing, folderFont, hover == PartFolder, s);

                if (!next[PartSensor].IsEmpty)
                    DrawSensor(g, next[PartSensor], sensorText, font, hover == PartSensor, s);

                if (!next[PartNext].IsEmpty)
                {
                    DrawButton(g, next[PartNext], SwimTheme.AccentDark, SwimTheme.Accent, SwimTheme.Text, nextText, font, s, (gg, icon, ink) =>
                    {
                        // ⏭: two triangles and a bar.
                        using (SolidBrush b = new SolidBrush(SwimTheme.AccentLight))
                        {
                            float w = icon.Width * 0.4f;
                            gg.FillPolygon(b, new[] { new PointF(icon.Left, icon.Top), new PointF(icon.Left + w, icon.Top + icon.Height / 2f), new PointF(icon.Left, icon.Bottom) });
                            gg.FillPolygon(b, new[] { new PointF(icon.Left + w, icon.Top), new PointF(icon.Left + 2 * w, icon.Top + icon.Height / 2f), new PointF(icon.Left + w, icon.Bottom) });
                            gg.FillRectangle(b, icon.Left + 2 * w + 0.5f * s, icon.Top, Math.Max(1.5f, icon.Width * 0.14f), icon.Height);
                        }
                    }, hover == PartNext);
                }

                if (wallParts)
                {
                    DrawAutoStop(g, next[PartAutoStop], autoText, font, hover == PartAutoStop, s);
                    bool reportOn = PartEnabled(PartReport);
                    Color purple = Color.FromArgb(199, 146, 255);
                    DrawButton(g, next[PartReport], ReportOn ? Color.FromArgb(70, purple) : SwimTheme.Raised, reportOn ? purple : SwimTheme.Border,
                        ReportOn ? Color.FromArgb(226, 204, 255) : (reportOn ? SwimTheme.Text : SwimTheme.Faint), reportText, font, s, (gg, icon, ink) =>
                        {
                            using (Pen p = new Pen(ink, Math.Max(1.4f, 1.6f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            {
                                gg.DrawLines(p, new[] { new PointF(icon.Left, icon.Top), new PointF(icon.Left, icon.Bottom), new PointF(icon.Right, icon.Bottom) });
                                gg.DrawLines(p, new[] { new PointF(icon.Left + icon.Width * 0.15f, icon.Bottom - icon.Height * 0.3f), new PointF(icon.Left + icon.Width * 0.45f, icon.Top + icon.Height * 0.25f),
                                    new PointF(icon.Left + icon.Width * 0.7f, icon.Top + icon.Height * 0.55f), new PointF(icon.Right, icon.Top) });
                            }
                        }, hover == PartReport && reportOn);
                }

                if (WallAvailable)
                {
                    DrawButton(g, next[PartWall], WallOn ? SwimTheme.AccentDark : SwimTheme.Raised, WallOn ? SwimTheme.Accent : SwimTheme.Border, WallOn ? SwimTheme.AccentPale : SwimTheme.Text, wallText, font, s, (gg, icon, ink) =>
                    {
                        using (SolidBrush b = new SolidBrush(ink))
                        {
                            float w = icon.Width / 3f - 1 * s, h = icon.Height / 2f - 1 * s;
                            for (int i = 0; i < 6; i++)
                            {
                                if (i == 5)
                                {
                                    using (Pen p = new Pen(ink, 1f))
                                        gg.DrawRectangle(p, icon.Left + 2 * (w + 1.5f * s), icon.Top + (h + 1.5f * s), w, h);
                                    continue;
                                }

                                gg.FillRectangle(b, icon.Left + (i % 3) * (w + 1.5f * s), icon.Top + (i / 3) * (h + 1.5f * s), w, h);
                            }
                        }
                    }, hover == PartWall);
                }
            }
            catch (Exception e)
            {
                log.Error("Error while drawing the common controls of the capture screens.", e);
            }
            finally
            {
                g.SmoothingMode = smoothing;
                g.TextRenderingHint = hint;
            }
        }

        /// <summary>The folder button: a folder icon, the name of the folder (amber when a camera has none) and a small arrow of its menu.</summary>
        /// <summary>(2.28.0) The automatic stop: a box ticked when on.</summary>
        private void DrawAutoStop(Graphics g, RectangleF r, string text, Font font, bool hot, float s)
        {
            if (r.IsEmpty)
                return;

            SwimTheme.FillRounded(g, AutoStopOn ? Color.FromArgb(hot ? 50 : 30, SwimTheme.Accent) : (hot ? SwimTheme.RaisedHover : SwimTheme.Raised), r, 4 * s);
            SwimTheme.DrawRounded(g, AutoStopOn ? SwimTheme.Accent : SwimTheme.Border, r, 4 * s);
            float box = 13 * s;
            RectangleF check = new RectangleF(r.Left + 12 * s, r.Top + (r.Height - box) / 2f, box, box);
            using (Pen pen = new Pen(AutoStopOn ? SwimTheme.Accent : SwimTheme.Dim, 1.4f * s))
                g.DrawRectangle(pen, check.X, check.Y, check.Width, check.Height);
            if (AutoStopOn)
            {
                using (Pen pen = new Pen(SwimTheme.Accent, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(check.Left + box * 0.22f, check.Top + box * 0.52f), new PointF(check.Left + box * 0.42f, check.Top + box * 0.74f), new PointF(check.Left + box * 0.8f, check.Top + box * 0.28f) });
            }

            using (SolidBrush brush = new SolidBrush(AutoStopOn ? SwimTheme.Text : SwimTheme.Dim))
            using (StringFormat format = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(text, font, brush, new RectangleF(check.Right + 8 * s, r.Top, r.Right - check.Right - 12 * s, r.Height), format);
        }

        private static void DrawFolder(Graphics g, RectangleF r, string text, bool missing, Font font, bool hot, float s)
        {
            Color ink = missing ? SwimTheme.Amber : SwimTheme.Text;
            SwimTheme.FillRounded(g, hot ? SwimTheme.RaisedHover : (missing ? Color.FromArgb(120, SwimTheme.AmberDark) : SwimTheme.Raised), r, 6 * s);
            SwimTheme.DrawRounded(g, hot ? SwimTheme.Accent : (missing ? SwimTheme.Amber : SwimTheme.Border), r, 6 * s);

            // The folder icon: its tab and its body.
            float size = 14 * s;
            RectangleF icon = new RectangleF(r.Left + 12 * s, r.Top + (r.Height - size * 0.8f) / 2f, size, size * 0.8f);
            using (Pen pen = new Pen(ink, Math.Max(1.3f, 1.5f * s)) { LineJoin = LineJoin.Round })
            {
                g.DrawLines(pen, new[] { new PointF(icon.Left, icon.Bottom), new PointF(icon.Left, icon.Top), new PointF(icon.Left + icon.Width * 0.38f, icon.Top),
                    new PointF(icon.Left + icon.Width * 0.5f, icon.Top + icon.Height * 0.2f), new PointF(icon.Right, icon.Top + icon.Height * 0.2f),
                    new PointF(icon.Right, icon.Bottom), new PointF(icon.Left, icon.Bottom) });
            }

            // The arrow of the menu, on the right.
            float ax = r.Right - 14 * s, ay = r.Top + r.Height / 2f;
            using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
                g.FillPolygon(brush, new[] { new PointF(ax - 4 * s, ay - 2 * s), new PointF(ax + 4 * s, ay - 2 * s), new PointF(ax, ay + 3 * s) });

            using (SolidBrush brush = new SolidBrush(ink))
            using (StringFormat format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(text, font, brush, new RectangleF(icon.Right + 8 * s, r.Top, Math.Max(10, ax - 10 * s - (icon.Right + 8 * s)), r.Height), format);
        }

        /// <summary>A button of the bar: its shape with the corners cut, an icon on the left and its text in spaced capitals.</summary>
        /// <summary>
        /// (2.55.0) The motion sensor: its color says where it is — off, ready (its battery), recording, in the water (the stop waits
        /// for it), closing, coming down (a thin bar under it), down, a problem.
        /// </summary>
        private static void DrawSensor(Graphics g, RectangleF r, string text, Font font, bool hot, float s)
        {
            SwimSensorStage stage = SwimSensorAttempts.Stage;
            bool on = SwimSensorAttempts.On || stage != SwimSensorStage.Idle;
            Color fill = SwimTheme.Raised, border = SwimTheme.Border, ink = on ? SwimTheme.Text : SwimTheme.Faint;
            switch (stage)
            {
                case SwimSensorStage.Ready:
                case SwimSensorStage.Done:
                    fill = Color.FromArgb(46, SwimTheme.Green);
                    border = SwimTheme.Green;
                    ink = Color.FromArgb(200, 255, 228);
                    break;
                case SwimSensorStage.Recording:
                    fill = Color.FromArgb(70, 120, 20, 28);
                    border = SwimTheme.Red;
                    ink = SwimTheme.Text;
                    break;
                case SwimSensorStage.Connecting:
                case SwimSensorStage.OutOfReach:
                case SwimSensorStage.Closing:
                    fill = Color.FromArgb(60, SwimTheme.AmberDark);
                    border = SwimTheme.Amber;
                    ink = SwimTheme.Amber;
                    break;
                case SwimSensorStage.Downloading:
                    fill = SwimTheme.AccentDark;
                    border = SwimTheme.Accent;
                    ink = SwimTheme.AccentPale;
                    break;
                case SwimSensorStage.Failed:
                    fill = Color.FromArgb(60, SwimTheme.AmberDark);
                    border = SwimTheme.Warn;
                    ink = SwimTheme.Warn;
                    break;
            }

            DrawButton(g, r, fill, border, ink, text, font, s, (gg, icon, color) =>
            {
                // A pod with its signal: a dot and two arcs.
                using (SolidBrush b = new SolidBrush(color))
                    gg.FillEllipse(b, icon.Left, icon.Top + icon.Height * 0.5f, icon.Width * 0.42f, icon.Height * 0.42f);
                using (Pen p = new Pen(color, Math.Max(1.2f, 1.4f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    // Around the centre of the dot (0.21, 0.71 of the icon), towards the top right.
                    gg.DrawArc(p, icon.Left - icon.Width * 0.24f, icon.Top + icon.Height * 0.26f, icon.Width * 0.9f, icon.Height * 0.9f, -75, 60);
                    gg.DrawArc(p, icon.Left - icon.Width * 0.54f, icon.Top - icon.Height * 0.04f, icon.Width * 1.5f, icon.Height * 1.5f, -72, 54);
                }
            }, hot);

            double progress = SwimSensorAttempts.Progress;
            if (progress >= 0)
            {
                using (SolidBrush b = new SolidBrush(SwimTheme.Accent))
                    g.FillRectangle(b, r.Left + 8 * s, r.Bottom - 4 * s, (r.Width - 16 * s) * (float)progress, 2 * s);
            }
        }

        private static void DrawButton(Graphics g, RectangleF r, Color fill, Color border, Color ink, string text, Font font, float s, Action<Graphics, RectangleF, Color> icon, bool hot)
        {
            if (r.IsEmpty)
                return;

            SwimTheme.FillRounded(g, hot ? SwimTheme.Mix(fill, SwimTheme.Accent, 0.18) : fill, r, 6 * s);
            SwimTheme.DrawRounded(g, hot ? SwimTheme.Accent : border, r, 6 * s);
            float size = 13 * s;
            RectangleF place = new RectangleF(r.Left + 14 * s, r.Top + (r.Height - size) / 2f, size, size);
            if (icon != null)
                icon(g, place, ink);

            using (SolidBrush brush = new SolidBrush(ink))
                SwimTheme.Tracked(g, text, font, brush, place.Right + 9 * s, r.Top + (r.Height - font.GetHeight(g)) / 2f + 0.5f * s, 0.08f);
        }

        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
    }
}
