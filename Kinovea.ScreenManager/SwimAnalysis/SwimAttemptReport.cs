#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (Swim 2.28.0) The report after an attempt, over the wall of cameras (as the timing systems of starts with a line on the swimmer
    /// show it): the speed of the head along the pool for the last five attempts in their colours, the lines 5, 10, 15 m with their
    /// times, the highest speed; beside it the times from the horn of the five attempts, the parts of the last one with their mean
    /// speed and its difference from the best. Back to the cameras, or a new swimmer (the attempts go). The cameras see the swimmer
    /// only in their images: between two cameras the curve is a dotted line, the times of the lines stay exact. (2.52.0) The
    /// instantaneous speed everywhere (SwimAttemptSpeed): every image of the files, one curve where the images of the cameras overlap,
    /// the block and the flight from the camera out of the water to the entry; the highest speed in the air and in the water.
    /// </summary>
    public sealed class SwimAttemptReport : Control
    {
        public const int PartBack = 0, PartClear = 1, PartCount = 2;

        /// <summary>«Back to the cameras» or «new swimmer» was clicked.</summary>
        public event Action BackAsked, ClearAsked;

        private RectangleF[] parts = new RectangleF[PartCount];
        private int hover = -1;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public SwimAttemptReport()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = SwimTheme.Back;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            parts = Draw(e.Graphics, ClientRectangle, SwimLiveAttempts.List, Math.Max(1f, DeviceDpi / 96f), hover);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int part = Hit(e.Location);
            if (part != hover)
            {
                hover = part;
                Cursor = part >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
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

            switch (Hit(e.Location))
            {
                case PartBack:
                    if (BackAsked != null)
                        BackAsked();
                    break;
                case PartClear:
                    if (ClearAsked != null)
                        ClearAsked();
                    break;
            }
        }

        private int Hit(Point point)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (!parts[i].IsEmpty && parts[i].Contains(point))
                    return i;
            }

            return -1;
        }

        /// <summary>The report in 'r' for these attempts (the last one is the attempt of the report); the places of its buttons.</summary>
        public static RectangleF[] Draw(Graphics g, Rectangle r, IList<SwimLiveAttempt> attempts, float scale, int hover = -1)
        {
            RectangleF[] buttons = new RectangleF[PartCount];
            if (g == null || r.Width < 200 || r.Height < 160)
                return buttons;

            List<SwimLiveAttempt> list = attempts == null ? new List<SwimLiveAttempt>() : attempts.Where(a => a != null).ToList();
            SmoothingMode smoothing = g.SmoothingMode;
            TextRenderingHint hint = g.TextRenderingHint;
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (SolidBrush back = new SolidBrush(SwimTheme.Back))
                    g.FillRectangle(back, r);

                float s = Math.Max(1f, scale) * Math.Max(0.75f, Math.Min(1.35f, Math.Min(r.Width / 1400f, r.Height / 780f)));
                float fs = s / Math.Max(1f, scale);
                float pad = 20 * s;
                SwimLiveAttempt attempt = list.Count > 0 ? list[list.Count - 1] : null;

                // The title and the main numbers.
                RectangleF head = new RectangleF(r.Left + pad, r.Top + pad * 0.8f, r.Width - 2 * pad, 62 * s);
                DrawHead(g, head, attempt, list, s, fs);

                // The buttons, along the bottom.
                float buttonsHeight = 40 * s;
                RectangleF bottom = new RectangleF(r.Left + pad, r.Bottom - pad * 0.7f - buttonsHeight, r.Width - 2 * pad, buttonsHeight);
                buttons = DrawButtons(g, bottom, hover, s, fs);

                // The graph of the speed and the table of the times.
                float top = head.Bottom + 12 * s;
                RectangleF content = new RectangleF(r.Left + pad, top, r.Width - 2 * pad, bottom.Top - 12 * s - top);
                float tableWidth = Math.Max(330 * s, Math.Min(480 * s, content.Width * 0.34f));
                RectangleF graph = new RectangleF(content.Left, content.Top, content.Width - tableWidth - 16 * s, content.Height);
                RectangleF table = new RectangleF(graph.Right + 16 * s, content.Top, tableWidth, content.Height);
                DrawGraph(g, graph, list, attempt, s, fs);
                DrawTable(g, table, list, attempt, s, fs);
            }
            catch (Exception e)
            {
                log.Error("Error while drawing the report of an attempt.", e);
            }
            finally
            {
                g.SmoothingMode = smoothing;
                g.TextRenderingHint = hint;
            }

            return buttons;
        }

        private static string Seconds(double t)
        {
            return double.IsNaN(t) ? "–" : t.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private static string Fixed(double v, string format)
        {
            return double.IsNaN(v) ? "–" : v.ToString(format, CultureInfo.InvariantCulture);
        }

        /// <summary>(2.52.0) The scale of the camera out of the water is not measured: the places of the flight are an estimate.</summary>
        private static bool FlightEstimated(SwimLiveAttempt attempt)
        {
            return attempt != null && attempt.Tracks.Any(t => t.Flight && t.Samples.Count > 0 && t.Unmeasured);
        }

        private static void DrawHead(Graphics g, RectangleF r, SwimLiveAttempt attempt, List<SwimLiveAttempt> list, float s, float fs)
        {
            Font caption = SwimCaptureWall.Display(9.5f * fs);
            Font title = SwimCaptureWall.Display(19f * fs);
            using (SolidBrush accent = new SolidBrush(SwimTheme.Accent))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Αναφορά μετά την προσπάθεια")), caption, accent, r.Left, r.Top);

            double far = double.NaN;
            double final = attempt == null ? double.NaN : attempt.Final(out far);
            List<double> lines = attempt == null ? new List<double>() : attempt.Lines.Where(d => d >= 4.99).ToList();
            string what = attempt == null ? SwimLang.T("Καμία προσπάθεια ακόμα") :
                SwimLang.F($"Προσπάθεια {attempt.Number}") + (lines.Count > 0 ? "  ·  " + SwimLang.F($"εκκίνηση έως τα {SwimWallPlaces.Label(lines.Max())}") : "");
            using (SolidBrush text = new SolidBrush(SwimTheme.Text))
                g.DrawString(what, title, text, r.Left - 2 * s, r.Top + caption.GetHeight(g) + 4 * s);

            if (attempt == null)
                return;

            // From the right: the time of the farthest line (green when the best), the highest speed in the water, (2.52.0) the entry.
            SwimAttemptCurve curve = attempt.Curve;
            float x = r.Right;
            SwimLiveAttempt best;
            double bestTime = double.IsNaN(far) ? double.NaN : SwimLiveAttempts.Best(far, out best);
            bool isBest = !double.IsNaN(final) && !double.IsNaN(bestTime) && Math.Abs(final - bestTime) < 1e-9 && list.Count > 1;
            x = Number(g, x, r.Top, double.IsNaN(far) ? SwimLang.T("Χρόνος") : SwimWallPlaces.Label(far) + (isBest ? " · " + SwimLang.T("καλύτερη") : ""),
                Seconds(final), "s", isBest ? SwimTheme.Green : SwimTheme.Dim, 30f, s, fs, true);

            SwimSpeedPoint water = curve.TopWater;
            string at = double.IsNaN(water.Metres) ? "" : " · " + water.Metres.ToString("0.0", CultureInfo.InvariantCulture) + " m";
            x = Number(g, x, r.Top, SwimLang.T("Μέγιστη στο νερό") + at, double.IsNaN(water.Speed) ? "–" : (attempt.Estimated ? "≈" : "") + Fixed(water.Speed, "0.00"),
                "m/s", SwimTheme.Dim, 24f, s, fs, curve.HasFlight);

            if (curve.HasFlight)
                Number(g, x, r.Top, SwimLang.T("Είσοδος"), (FlightEstimated(attempt) ? "≈" : "") + Fixed(curve.EntryMetres, "0.00"), "m", SwimTheme.Dim, 24f, s, fs, false);
        }

        /// <summary>A number of the head, its right edge at 'right'; returns the left edge (with the line before it).</summary>
        private static float Number(Graphics g, float right, float top, string label, string value, string unit, Color labelColor, float size, float s, float fs, bool line)
        {
            Font labelFont = SwimCaptureWall.Display(8.5f * fs);
            Font valueFont = SwimCaptureWall.FontOf(SwimTheme.LightFamily, size * fs);
            Font unitFont = SwimCaptureWall.Display(10f * fs);
            string caps = SwimLang.Upper(label);
            float labelWidth = SwimTheme.TrackedWidth(g, caps, labelFont);
            SizeF valueSize = g.MeasureString(value, valueFont);
            SizeF unitSize = g.MeasureString(unit, unitFont);
            float width = Math.Max(labelWidth, valueSize.Width + unitSize.Width);
            float left = right - width;
            using (SolidBrush brush = new SolidBrush(labelColor))
                SwimTheme.Tracked(g, caps, labelFont, brush, right - labelWidth, top);

            float valueTop = top + labelFont.GetHeight(g) + 2 * s;
            using (SolidBrush brush = new SolidBrush(SwimTheme.Text))
                g.DrawString(value, valueFont, brush, right - unitSize.Width - valueSize.Width, valueTop);
            using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
                g.DrawString(unit, unitFont, brush, right - unitSize.Width, valueTop + valueSize.Height - unitSize.Height - 4 * s);

            left -= 18 * s;
            if (line)
            {
                using (Pen pen = new Pen(SwimTheme.Border, 1f))
                    g.DrawLine(pen, left + 9 * s, top + 2 * s, left + 9 * s, top + 54 * s);
            }

            return left;
        }

        private static RectangleF[] DrawButtons(Graphics g, RectangleF r, int hover, float s, float fs)
        {
            RectangleF[] places = new RectangleF[PartCount];
            Font font = SwimCaptureWall.Display(10.5f * fs);
            Font note = SwimCaptureWall.Display(9.5f * fs);
            string back = SwimLang.Upper(SwimLang.T("Πίσω στις κάμερες"));
            string clear = SwimLang.T("Νέος κολυμβητής");
            float backWidth = SwimTheme.TrackedWidth(g, back, font, 0.08f) + 40 * s;
            float clearWidth = g.MeasureString(clear, font).Width + 36 * s;
            places[PartBack] = new RectangleF(r.Right - backWidth, r.Top, backWidth, r.Height);
            places[PartClear] = new RectangleF(places[PartBack].Left - 10 * s - clearWidth, r.Top, clearWidth, r.Height);

            SwimTheme.FillRounded(g, hover == PartBack ? SwimTheme.AccentLight : SwimTheme.Accent, places[PartBack], 4 * s);
            using (SolidBrush brush = new SolidBrush(SwimTheme.Back))
            {
                float w = SwimTheme.TrackedWidth(g, back, font, 0.08f);
                SwimTheme.Tracked(g, back, font, brush, places[PartBack].Left + (places[PartBack].Width - w) / 2f, places[PartBack].Top + (places[PartBack].Height - font.GetHeight(g)) / 2f, 0.08f);
            }

            SwimTheme.FillRounded(g, hover == PartClear ? SwimTheme.RaisedHover : SwimTheme.Raised, places[PartClear], 4 * s);
            SwimTheme.DrawRounded(g, hover == PartClear ? SwimTheme.Accent : SwimTheme.Border, places[PartClear], 4 * s);
            using (SolidBrush brush = new SolidBrush(SwimTheme.Text))
            using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(clear, font, brush, places[PartClear], center);

            using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
            using (StringFormat left = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(SwimLang.T("Το επόμενο «Σήμα εκκίνησης» γυρίζει μόνο του στις κάμερες."), note, brush,
                    new RectangleF(r.Left, r.Top, Math.Max(10, places[PartClear].Left - r.Left - 16 * s), r.Height), left);

            return places;
        }

        #region The graph
        /// <summary>
        /// (2.52.0) The instantaneous speed along the pool: the last attempt every image (thick) and its trend (dashed), the older ones their
        /// trend (thin); the block and the flight up to the entry (from the camera out of the water), the lines with their times, the highest
        /// speeds in the air and in the water, and along the bottom where each camera saw the swimmer and where the curve comes from.
        /// </summary>
        private static void DrawGraph(Graphics g, RectangleF r, List<SwimLiveAttempt> list, SwimLiveAttempt attempt, float s, float fs)
        {
            SwimTheme.FillRounded(g, SwimTheme.Surface, r, 4 * s);
            SwimTheme.DrawRounded(g, SwimTheme.GridLine, r, 4 * s);
            Font caption = SwimCaptureWall.Display(9.5f * fs);
            Font small = SwimCaptureWall.Display(8.5f * fs);
            Font tiny = SwimCaptureWall.Display(7.5f * fs);
            Font label = SwimCaptureWall.Display(9.5f * fs);
            using (SolidBrush text = new SolidBrush(SwimTheme.Text))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Στιγμιαία ταχύτητα κατά μήκος της πισίνας")), caption, text, r.Left + 14 * s, r.Top + 12 * s);

            // The legend: one chip per attempt (the last one thicker), right aligned.
            float lx = r.Right - 14 * s;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                SwimLiveAttempt a = list[i];
                bool last = a == attempt;
                string name = a.Number.ToString(CultureInfo.InvariantCulture) + (last ? " · " + SwimLang.T("τώρα") : "");
                float w = g.MeasureString(name, small).Width;
                using (SolidBrush brush = new SolidBrush(last ? SwimTheme.Text : SwimTheme.Dim))
                    g.DrawString(name, small, brush, lx - w, r.Top + 11 * s);
                using (Pen pen = new Pen(SwimLiveAttempts.ColorOf(a), last ? 3.5f * s : 2.2f * s))
                    g.DrawLine(pen, lx - w - 22 * s, r.Top + 11 * s + small.GetHeight(g) / 2f, lx - w - 6 * s, r.Top + 11 * s + small.GetHeight(g) / 2f);
                lx -= w + 36 * s;
            }

            SwimAttemptCurve curve = attempt == null ? null : attempt.Curve;
            float subtitle = r.Top + 12 * s + caption.GetHeight(g) + 6 * s;
            string how = curve != null && !double.IsNaN(curve.ImagesPerSecond)
                ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("παχιά: κάθε καρέ ({0:0} το δευτ.) · λεπτή διακεκομμένη: η μέση τάση · οι προηγούμενες προσπάθειες λεπτές"), curve.ImagesPerSecond)
                : SwimLang.T("παχιά: κάθε καρέ · λεπτή διακεκομμένη: η μέση τάση · οι προηγούμενες προσπάθειες λεπτές");
            using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
            using (StringFormat line = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(how, small, brush, new RectangleF(r.Left + 14 * s, subtitle, r.Width - 28 * s, small.GetHeight(g) + 2), line);

            // The plot: metres from the wall of the start, metres per second; below it the cameras.
            int bands = curve == null ? 0 : curve.Cameras.Count;
            float bandRow = 13 * s;
            float bottomRoom = 48 * s + (bands > 0 ? bands * bandRow + 20 * s : 0);
            float plotTop = subtitle + small.GetHeight(g) + 34 * s;
            RectangleF plot = new RectangleF(r.Left + 50 * s, plotTop, r.Width - 66 * s, r.Bottom - bottomRoom - plotTop);
            if (plot.Width < 60 || plot.Height < 40)
                return;

            List<double> lines = attempt == null ? new List<double>() : attempt.Lines.Where(d => d >= 4.99).ToList();
            double farthest = list.SelectMany(a => a.Tracks).Where(t => SwimWallPlaces.Under(t.Distance)).Select(t => t.Distance).DefaultIfEmpty(15).Max();
            double reach = list.SelectMany(a => a.Curve.Instant).SelectMany(p => p).Select(p => p.Metres).DefaultIfEmpty(0).Max();
            double xMax = Math.Max(15.5, Math.Min(farthest + 4, Math.Max(farthest + 0.5, reach + 0.3)));
            xMax = Math.Ceiling(xMax * 2) / 2;
            double topSpeed = 0;
            foreach (SwimLiveAttempt a in list)
            {
                SwimAttemptCurve c = a.Curve;
                List<List<SwimSpeedPoint>> shown = a == attempt || c.Trend.Count == 0 ? c.Instant : c.Trend;
                topSpeed = Math.Max(topSpeed, shown.SelectMany(p => p).Select(p => p.Speed).DefaultIfEmpty(0).Max());
            }

            double yMax = Math.Max(4, Math.Min(9, Math.Ceiling(topSpeed + 0.4)));
            Func<double, float> X = m => plot.Left + (float)(Math.Max(0, Math.Min(xMax, m)) / xMax * plot.Width);
            Func<double, float> Y = v => plot.Bottom - (float)(Math.Max(0, Math.Min(yMax, v)) / yMax * plot.Height);

            // The block and the flight: above the water, not seen by the cameras under it.
            if (curve != null && curve.HasFlight)
            {
                float x0 = X(0), x1 = X(curve.EntryMetres);
                using (SolidBrush air = new SolidBrush(Color.FromArgb(12, SwimTheme.Accent)))
                    g.FillRectangle(air, x0, plot.Top, Math.Max(0, x1 - x0), plot.Height);

                double airStart = curve.Instant.Count > 0 && curve.Instant[0].Count > 0 ? Math.Max(0, curve.Instant[0][0].Metres) : 0;
                double takeOff = curve.TakeOffMetres;
                using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
                using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    float y = plot.Bottom - small.GetHeight(g) - 6 * s;
                    if (!double.IsNaN(takeOff) && takeOff > airStart + 0.3 && curve.EntryMetres > takeOff + 0.3)
                    {
                        g.DrawString(SwimLang.T("βατήρας"), small, brush, new RectangleF(X(airStart), y, X(takeOff) - X(airStart), 20 * s), center);
                        g.DrawString(SwimLang.T("πτήση"), small, brush, new RectangleF(X(takeOff), y, X(curve.EntryMetres) - X(takeOff), 20 * s), center);
                    }
                    else
                    {
                        g.DrawString(SwimLang.T("βατήρας · πτήση"), small, brush, new RectangleF(X(airStart), y, Math.Max(40 * s, X(curve.EntryMetres) - X(airStart)), 20 * s), center);
                    }
                }
            }

            // Where no camera saw the swimmer (between the parts of the curve of the last attempt): hatched.
            List<List<SwimSpeedPoint>> parts = curve == null ? new List<List<SwimSpeedPoint>>() : curve.Instant;
            using (HatchBrush hatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(28, SwimTheme.Dim), Color.Transparent))
            {
                for (int i = 0; i + 1 < parts.Count; i++)
                {
                    double from = parts[i][parts[i].Count - 1].Metres, to = parts[i + 1][0].Metres;
                    if (to - from < 0.3)
                        continue;

                    RectangleF gap = RectangleF.FromLTRB(X(from), plot.Top, X(to), plot.Bottom);
                    g.FillRectangle(hatch, gap);
                    using (SolidBrush brush = new SolidBrush(SwimTheme.Faint))
                    using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        if (gap.Width > 60 * s)
                            g.DrawString(SwimLang.T("χωρίς κάμερα"), small, brush, new RectangleF(gap.Left, plot.Bottom - 20 * s, gap.Width, 18 * s), center);
                    }
                }
            }

            using (Pen grid = new Pen(SwimTheme.GridLine, 1f))
            using (Pen half = new Pen(Color.FromArgb(120, SwimTheme.GridLine), 1f))
            using (SolidBrush ink = new SolidBrush(SwimTheme.Dim))
            using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center })
            using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                for (int k = 0; k * 2.5 <= xMax + 1e-9; k++)
                {
                    double m = k * 2.5;
                    g.DrawLine(grid, X(m), plot.Top, X(m), plot.Bottom);
                    g.DrawString(m.ToString("0.#", CultureInfo.InvariantCulture), label, ink, new RectangleF(X(m) - 24 * s, plot.Bottom + 6 * s, 48 * s, 20 * s), center);
                }

                for (int k = 0; k * 0.5 <= yMax + 1e-9; k++)
                {
                    float y = Y(k * 0.5);
                    g.DrawLine(k % 2 == 0 ? grid : half, plot.Left, y, plot.Right, y);
                    if (k % 2 == 0)
                        g.DrawString((k / 2).ToString(CultureInfo.InvariantCulture), label, ink, new RectangleF(plot.Left - 40 * s, y - 10 * s, 32 * s, 20 * s), right);
                }

                g.DrawString("m/s", small, ink, plot.Left - 44 * s, plot.Top - 22 * s);
                using (StringFormat far = new StringFormat { Alignment = StringAlignment.Far })
                    g.DrawString(SwimLang.T("Απόσταση από τον τοίχο (m)"), small, ink, new RectangleF(plot.Left, plot.Bottom + 26 * s, plot.Width, 18 * s), far);
            }

            using (Pen axis = new Pen(SwimTheme.Faint, 1.4f * s))
            {
                g.DrawLine(axis, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
                g.DrawLine(axis, plot.Left, plot.Top, plot.Left, plot.Bottom);
            }

            // The entry into the water: from there the cameras under the water.
            if (curve != null && curve.HasFlight)
            {
                float ex = X(curve.EntryMetres), top = Y(yMax - 0.1);
                using (Pen pen = new Pen(Color.FromArgb(215, SwimTheme.Amber), 1.5f * s))
                    g.DrawLine(pen, ex, top, ex, plot.Bottom);

                string tag = string.Format(CultureInfo.InvariantCulture, SwimLang.T("είσοδος {0:0.0} m · από εδώ οι κάμερες κάτω από το νερό"), curve.EntryMetres);
                float w = g.MeasureString(tag, small).Width;
                float tx = ex + 6 * s + w > plot.Right ? ex - 6 * s - w : ex + 6 * s;
                using (SolidBrush brush = new SolidBrush(SwimTheme.Amber))
                    g.DrawString(tag, small, brush, Math.Max(plot.Left, tx), top - small.GetHeight(g) / 2f);
            }

            // The lines 5, 10, 15 m with the times of the attempt.
            using (Pen dashed = new Pen(Color.FromArgb(200, SwimTheme.Dim), 1.2f * s) { DashStyle = DashStyle.Dash })
            using (SolidBrush text = new SolidBrush(SwimTheme.Text))
            {
                foreach (double d in lines)
                {
                    float x = X(d);
                    g.DrawLine(dashed, x, plot.Top, x, plot.Bottom);
                    string tag = SwimWallPlaces.Label(d) + " · " + Seconds(attempt.TimeAt(d)) + " s";
                    float w = g.MeasureString(tag, label).Width;
                    float tx = Math.Min(plot.Right - w, Math.Max(plot.Left, x - w / 2f));
                    g.DrawString(tag, label, text, tx, plot.Top - 22 * s);
                }
            }

            // The curves: the older attempts their trend (thin), the last one every image (thick) and its trend (dashed).
            Region clip = g.Clip;
            g.SetClip(RectangleF.Inflate(plot, 0, 2 * s));
            foreach (SwimLiveAttempt a in list)
            {
                if (a == attempt)
                    continue;

                SwimAttemptCurve c = a.Curve;
                Color color = SwimLiveAttempts.ColorOf(a);
                using (Pen pen = new Pen(Color.FromArgb(180, color), 1.6f * s) { LineJoin = LineJoin.Round })
                    DrawParts(g, pen, c.Trend.Count > 0 ? c.Trend : c.Instant, X, Y);
            }

            if (curve != null)
            {
                Color color = SwimLiveAttempts.ColorOf(attempt);
                using (Pen pen = new Pen(color, 3f * s) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (Pen dotted = new Pen(Color.FromArgb(170, color), 1.4f * s) { DashStyle = DashStyle.Dot })
                {
                    DrawParts(g, pen, curve.Instant, X, Y);
                    for (int i = 0; i + 1 < curve.Instant.Count; i++)
                    {
                        SwimSpeedPoint end = curve.Instant[i][curve.Instant[i].Count - 1], begin = curve.Instant[i + 1][0];
                        g.DrawLine(dotted, X(end.Metres), Y(end.Speed), X(begin.Metres), Y(begin.Speed));
                    }
                }

                using (Pen trend = new Pen(Color.FromArgb(215, SwimTheme.Text), 1.4f * s) { DashPattern = new[] { 5f, 4.5f } })
                    DrawParts(g, trend, curve.Trend, X, Y);
            }

            g.Clip = clip;

            if (curve != null)
            {
                // The highest speeds of the attempt: in the air (to the left of it) and in the water.
                Color color = SwimLiveAttempts.ColorOf(attempt);
                string approx = attempt.Estimated ? "≈" : "";
                if (!double.IsNaN(curve.TopAir.Speed))
                {
                    string tag = string.Format(CultureInfo.InvariantCulture, SwimLang.T("στον αέρα {0} m/s"), (FlightEstimated(attempt) ? "≈" : "") + Fixed(curve.TopAir.Speed, "0.00"));
                    Marker(g, plot, X(curve.TopAir.Metres), Y(curve.TopAir.Speed), color, tag, label, false, s);
                }

                if (!double.IsNaN(curve.TopWater.Speed))
                {
                    string tag = string.Format(CultureInfo.InvariantCulture, SwimLang.T("στο νερό {0} m/s · {1:0.0} m"), approx + Fixed(curve.TopWater.Speed, "0.00"), curve.TopWater.Metres);
                    Marker(g, plot, X(curve.TopWater.Metres), Y(curve.TopWater.Speed), color, tag, label, true, s);
                }

                // The cameras along the bottom: where each one saw the swimmer (dark) and where the curve comes from (bright).
                float by = plot.Bottom + 48 * s;
                using (SolidBrush ink = new SolidBrush(SwimTheme.Dim))
                using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    for (int i = 0; i < curve.Cameras.Count; i++)
                    {
                        SwimCameraSpan span = curve.Cameras[i];
                        float y = by + i * bandRow, height = bandRow - 4 * s;
                        g.DrawString(span.Air ? SwimLang.T("έξω") : SwimWallPlaces.Label(span.Distance), tiny, ink, new RectangleF(r.Left + 4 * s, y - 2 * s, plot.Left - r.Left - 12 * s, height + 4 * s), right);
                        if (!double.IsNaN(span.SeenFrom) && !double.IsNaN(span.SeenTo))
                            SwimTheme.FillRounded(g, Color.FromArgb(150, SwimTheme.Border), RectangleF.FromLTRB(X(span.SeenFrom), y, Math.Max(X(span.SeenFrom) + 3 * s, X(span.SeenTo)), y + height), height / 2f);
                        if (!double.IsNaN(span.UsedFrom) && !double.IsNaN(span.UsedTo))
                            SwimTheme.FillRounded(g, Color.FromArgb(230, span.Air ? SwimTheme.Amber : SwimTheme.Accent), RectangleF.FromLTRB(X(span.UsedFrom), y, Math.Max(X(span.UsedFrom) + 3 * s, X(span.UsedTo)), y + height), height / 2f);
                    }
                }

                if (curve.Cameras.Count > 0)
                {
                    using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
                    using (StringFormat far = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                        g.DrawString(SwimLang.T("σκούρο: πού είδε τον κολυμβητή κάθε κάμερα · φωτεινό: από πού πάρθηκε η καμπύλη (πορτοκαλί: πάνω από το νερό)"), tiny, brush,
                            new RectangleF(plot.Left, by + curve.Cameras.Count * bandRow + 2 * s, plot.Width, 16 * s), far);
                }
            }

            if (curve == null || curve.Instant.Count == 0)
            {
                using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
                using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(SwimLang.T("Δεν υπάρχουν θέσεις του κολυμβητή από τις κάμερες."), label, brush, plot, center);
            }
        }

        private static void DrawParts(Graphics g, Pen pen, List<List<SwimSpeedPoint>> parts, Func<double, float> X, Func<double, float> Y)
        {
            foreach (List<SwimSpeedPoint> part in parts)
            {
                PointF[] points = part.Select(p => new PointF(X(p.Metres), Y(p.Speed))).ToArray();
                if (points.Length >= 2)
                    g.DrawLines(pen, points);
            }
        }

        /// <summary>A highest speed: a dot in the colour of the attempt, its text beside it (to the right or to the left), inside the plot.</summary>
        private static void Marker(Graphics g, RectangleF plot, float cx, float cy, Color color, string tag, Font font, bool toRight, float s)
        {
            float radius = 5.5f * s;
            using (SolidBrush fill = new SolidBrush(color))
                g.FillEllipse(fill, cx - radius, cy - radius, 2 * radius, 2 * radius);
            using (Pen ring = new Pen(SwimTheme.Back, 2.2f * s))
                g.DrawEllipse(ring, cx - radius, cy - radius, 2 * radius, 2 * radius);

            SizeF size = g.MeasureString(tag, font);
            float x = toRight ? cx + 10 * s : cx - 10 * s - size.Width;
            x = Math.Max(plot.Left + 2 * s, Math.Min(plot.Right - size.Width, x));
            float y = Math.Max(plot.Top + 2 * s, Math.Min(plot.Bottom - size.Height, cy - size.Height - 6 * s));
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(170, SwimTheme.Surface)))
                g.FillRectangle(shade, x - 2 * s, y, size.Width + 4 * s, size.Height);
            using (SolidBrush brush = new SolidBrush(SwimTheme.Text))
                g.DrawString(tag, font, brush, x, y);
        }
        #endregion

        #region The table
        private static void DrawTable(Graphics g, RectangleF r, List<SwimLiveAttempt> list, SwimLiveAttempt attempt, float s, float fs)
        {
            SwimTheme.FillRounded(g, SwimTheme.Surface, r, 4 * s);
            SwimTheme.DrawRounded(g, SwimTheme.GridLine, r, 4 * s);
            Font caption = SwimCaptureWall.Display(9.5f * fs);
            Font head = SwimCaptureWall.Display(8.5f * fs);
            Font cell = SwimCaptureWall.Display(12f * fs);
            Font name = SwimCaptureWall.Display(10.5f * fs);
            Font part = SwimCaptureWall.Display(11f * fs);
            Font small = SwimCaptureWall.Display(8.5f * fs);
            float x0 = r.Left + 14 * s, x1 = r.Right - 14 * s;
            float y = r.Top + 12 * s;
            using (SolidBrush text = new SolidBrush(SwimTheme.Text))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Χρόνοι από το σήμα")), caption, text, x0, y);

            y += caption.GetHeight(g) + 16 * s;
            List<double> lines = attempt == null ? new List<double>() : attempt.Lines.Where(d => d >= 4.99).Take(4).ToList();
            List<string> columns = lines.Select(d => SwimWallPlaces.Label(d)).ToList();
            columns.Add(SwimLang.T("Μέγ. νερό"));
            float first = Math.Max(76 * s, (x1 - x0) * 0.25f);
            float width = (x1 - x0 - first) / Math.Max(1, columns.Count);
            Func<int, RectangleF> Column = i => new RectangleF(x0 + first + i * width, 0, width, 0);

            using (SolidBrush brush = new SolidBrush(SwimTheme.Dim))
            {
                for (int i = 0; i < columns.Count; i++)
                {
                    string caps = SwimLang.Upper(columns[i]);
                    float w = SwimTheme.TrackedWidth(g, caps, head, 0.1f);
                    SwimTheme.Tracked(g, caps, head, brush, Column(i).Right - w, y, 0.1f);
                }
            }

            y += head.GetHeight(g) + 8 * s;
            float rowHeight = 34 * s;
            Dictionary<double, double> best = new Dictionary<double, double>();
            foreach (double d in lines)
            {
                SwimLiveAttempt b;
                best[d] = SwimLiveAttempts.Best(d, out b);
            }

            double fastest = list.Select(a => a.Curve.TopWater.Speed).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Max();
            foreach (SwimLiveAttempt a in list)
            {
                using (Pen sep = new Pen(SwimTheme.GridLine, 1f))
                    g.DrawLine(sep, x0 - 4 * s, y, x1 + 4 * s, y);

                bool current = a == attempt;
                using (SolidBrush brush = new SolidBrush(SwimLiveAttempts.ColorOf(a)))
                using (StringFormat left = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(a.Number.ToString(CultureInfo.InvariantCulture) + (current ? " · " + SwimLang.T("τώρα") : ""), name, brush, new RectangleF(x0, y, first, rowHeight), left);

                List<string> values = new List<string>();
                List<Color> colors = new List<Color>();
                foreach (double d in lines)
                {
                    double t = a.TimeAt(d);
                    bool isBest = !double.IsNaN(t) && list.Count > 1 && Math.Abs(t - best[d]) < 1e-9;
                    values.Add(Seconds(t));
                    colors.Add(isBest ? SwimTheme.Green : SwimTheme.Text);
                }

                double top = a.Curve.TopWater.Speed;
                values.Add(double.IsNaN(top) ? "–" : (a.Estimated ? "≈" : "") + Fixed(top, "0.00"));
                colors.Add(!double.IsNaN(top) && list.Count > 1 && Math.Abs(top - fastest) < 1e-9 ? SwimTheme.Green : SwimTheme.Text);

                using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    for (int i = 0; i < values.Count; i++)
                    {
                        RectangleF c = Column(i);
                        using (SolidBrush brush = new SolidBrush(colors[i]))
                            g.DrawString(values[i], cell, brush, new RectangleF(c.Left, y, c.Width, rowHeight), right);
                    }
                }

                y += rowHeight;
            }

            if (attempt == null)
                return;

            // The parts of the attempt: (2.52.0) from the horn to the entry, then to the first line and from line to line, with their mean speed.
            y += 22 * s;
            using (SolidBrush text = new SolidBrush(SwimTheme.Text))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.F($"Τα τμήματα της {attempt.Number}ης")), caption, text, x0, y);

            y += caption.GetHeight(g) + 12 * s;
            SwimAttemptCurve curve = attempt.Curve;
            List<string[]> rows = new List<string[]>();
            if (curve.HasFlight && curve.EntrySeconds > 0)
                rows.Add(new[] { SwimLang.T("σήμα → είσοδος"), Seconds(curve.EntrySeconds) + " s", (FlightEstimated(attempt) ? "≈" : "") + Fixed(curve.EntryMetres / curve.EntrySeconds, "0.00") });

            double fromDistance = 0, fromTime = 0;
            foreach (double d in lines)
            {
                double t = attempt.TimeAt(d);
                string span = SwimWallPlaces.Label(fromDistance).Replace(" m", "") + " → " + SwimWallPlaces.Label(d);
                string time = double.IsNaN(t) || double.IsNaN(fromTime) ? "–" : (t - fromTime).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                string speed = double.IsNaN(t) || double.IsNaN(fromTime) || t - fromTime <= 0 ? "" : ((d - fromDistance) / (t - fromTime)).ToString("0.00", CultureInfo.InvariantCulture);
                rows.Add(new[] { span, time, speed });
                fromDistance = d;
                fromTime = t;
            }

            using (SolidBrush ink = new SolidBrush(SwimTheme.Text))
            using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
            using (StringFormat middle = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                float unit = g.MeasureString(" m/s", small).Width;
                foreach (string[] row in rows)
                {
                    RectangleF line = new RectangleF(x0, y, x1 - x0, 28 * s);
                    g.DrawString(row[0], part, ink, line, middle);
                    g.DrawString(row[1], small, dim, new RectangleF(x0 + (x1 - x0) * 0.44f, y, (x1 - x0) * 0.3f, line.Height), middle);
                    if (!string.IsNullOrEmpty(row[2]))
                    {
                        g.DrawString(row[2], part, ink, new RectangleF(x0, y, x1 - x0 - unit, line.Height), right);
                        g.DrawString(" m/s", small, dim, new RectangleF(x0, y + 1 * s, x1 - x0, line.Height), right);
                    }

                    y += 30 * s;
                }
            }

            // The difference from the best other attempt at the farthest line.
            double far;
            double final = attempt.Final(out far);
            if (!double.IsNaN(final))
            {
                double other = double.NaN;
                SwimLiveAttempt otherAttempt = null;
                foreach (SwimLiveAttempt a in list)
                {
                    if (a == attempt)
                        continue;

                    double t = a.TimeAt(far);
                    if (!double.IsNaN(t) && (double.IsNaN(other) || t < other))
                    {
                        other = t;
                        otherAttempt = a;
                    }
                }

                if (otherAttempt != null)
                {
                    y += 8 * s;
                    double delta = final - other;
                    Color color = delta <= 0 ? SwimTheme.Green : SwimTheme.Amber;
                    RectangleF box = new RectangleF(x0, y, x1 - x0, 44 * s);
                    SwimTheme.FillRounded(g, Color.FromArgb(28, color), box, 3 * s);
                    SwimTheme.DrawRounded(g, Color.FromArgb(120, color), box, 3 * s);
                    string number = (delta <= 0 ? "−" : "+") + Math.Abs(delta).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                    Font big = SwimCaptureWall.Display(14f * fs);
                    float w = g.MeasureString(number, big).Width;
                    using (SolidBrush brush = new SolidBrush(color))
                    using (StringFormat middle = new StringFormat { LineAlignment = StringAlignment.Center })
                        g.DrawString(number, big, brush, new RectangleF(box.Left + 8 * s, box.Top, w + 4 * s, box.Height), middle);
                    using (SolidBrush brush = new SolidBrush(SwimTheme.Text))
                    using (StringFormat middle = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                        g.DrawString(SwimLang.F($"στα {SwimWallPlaces.Label(far)} από την προσπάθεια {otherAttempt.Number}"), small, brush,
                            new RectangleF(box.Left + 16 * s + w, box.Top, box.Width - w - 22 * s, box.Height), middle);
                    y = box.Bottom;
                }
            }

            // How it was measured.
            Font note = SwimCaptureWall.Display(8.5f * fs);
            // (2.30.0) Once every line was read again in its recorded file, the times are to the frame; (2.52.0) the curve too.
            string noteText = attempt.Exact ? SwimLang.T("Η καμπύλη και οι χρόνοι από τα αρχεία των καμερών, καρέ προς καρέ.")
                : SwimLang.T("≈ από τη ζωντανή εικόνα, ώσπου να διαβαστούν τα αρχεία των καμερών (λίγα δευτερόλεπτα μετά το στοπ).");
            if (curve.HasFlight)
                noteText += " " + SwimLang.T("Βατήρας και πτήση: η μύτη του σκελετού στην εξωτερική κάμερα.");
            if (attempt.Estimated)
                noteText += " " + SwimLang.T("Η ταχύτητα με εκτίμηση της κλίμακας των καμερών.") + " " + SwimLang.T("Δεξί κλικ στην κάμερα → Θέση στην πισίνα → Κλίμακα με κοντάρι.");

            float noteHeight = 58 * s;
            using (SolidBrush brush = new SolidBrush(attempt.Estimated ? SwimTheme.Amber : SwimTheme.Dim))
                g.DrawString(noteText, note, brush, new RectangleF(x0, Math.Max(y + 10 * s, r.Bottom - 12 * s - noteHeight), x1 - x0, noteHeight));
        }
        #endregion
    }
}
