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
using System.Globalization;
using System.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The small drawing of the pages of the motion sensor (the window of its data, the video «all together»): texts, cards,
    /// bars, lines with a soft glow, bands, marks; fonts in pixels of the page.
    /// </summary>
    internal static class SwimSensorPaint
    {
        private static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        /// <summary>A text from a point, without the padding GDI+ puts around it (its width is Width).</summary>
        internal static void Say(Graphics g, string text, Font font, Color color, float x, float y)
        {
            if (string.IsNullOrEmpty(text))
                return;

            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat f = Typographic())
                g.DrawString(text, font, b, x, y, f);
        }

        /// <summary>The width of a text as Say draws it.</summary>
        internal static float Width(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text))
                return 0;

            using (StringFormat f = Typographic())
                return g.MeasureString(text, font, PointF.Empty, f).Width;
        }

        private static StringFormat Typographic()
        {
            StringFormat f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip;
            return f;
        }

        internal static void Card(Graphics g, RectangleF r, Color fill, Color border, float width = 1f)
        {
            using (GraphicsPath path = RoundRect(r, 10))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen p = new Pen(border, width))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }
        }

        internal static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void Bar(Graphics g, RectangleF r, double share, Color color)
        {
            Card(g, r, SwimTheme.Input, SwimTheme.GridLine);
            if (share <= 0)
                return;

            RectangleF f = new RectangleF(r.X, r.Y, (float)(r.Width * Math.Min(1, share)), r.Height);
            using (GraphicsPath path = RoundRect(f, r.Height / 2))
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, path);
        }

        internal static void Dashed(Graphics g, float x, float y0, float y1, Color color)
        {
            using (Pen p = new Pen(color) { DashStyle = DashStyle.Dash })
                g.DrawLine(p, x, y0, x, y1);
        }

        /// <summary>
        /// (2.56.22) The highest, the mean and the lowest speed on the axis of a chart of the speed, as the charts of the laboratory: each
        /// value bold in the margin at its height (the numbers of the axis under it covered with `back`), its name small inside the chart
        /// over it, the mean a dashed line across. Values closer than a line apart pushed apart in the margin (their places on the axis kept by
        /// a short tick). NaN: not shown.
        /// </summary>
        internal static void AxisValues(Graphics g, SwimPlot p, double max, double mean, double min, bool big, Color back)
        {
            if (p == null)
                return;

            float size = big ? 17f : 15f, line = big ? 24f : 21f;
            Font vf = Px(size, FontStyle.Bold), nf = Px(big ? 13.5f : 12.5f);
            List<KeyValuePair<string, double>> all = new List<KeyValuePair<string, double>>
            {
                new KeyValuePair<string, double>(SwimLang.T("μέγιστη"), max),
                new KeyValuePair<string, double>(SwimLang.T("μέση"), mean),
                new KeyValuePair<string, double>(SwimLang.T("ελάχιστη"), min)
            };
            List<KeyValuePair<string, double>> shown = all.Where(v => !double.IsNaN(v.Value)).ToList();
            if (shown.Count == 0)
                return;

            if (!double.IsNaN(mean))
            {
                using (Pen dash = new Pen(Color.FromArgb(170, 201, 214, 223), big ? 1.6f : 1.3f) { DashPattern = new[] { 3f, 4f } })
                    g.DrawLine(dash, p.Area.Left, p.Y(mean), p.Area.Right, p.Y(mean));
            }

            // Their places in the margin, top to bottom, at least a line apart, inside the chart.
            float[] at = shown.Select(v => p.Y(v.Value)).ToArray();
            float[] y = (float[])at.Clone();
            for (int k = 1; k < y.Length; k++)
                y[k] = Math.Max(y[k], y[k - 1] + line);
            float over = y[y.Length - 1] - (p.Area.Bottom + line * 0.4f);
            if (over > 0)
            {
                for (int k = 0; k < y.Length; k++)
                    y[k] -= over;
                for (int k = y.Length - 2; k >= 0; k--)
                    y[k] = Math.Min(y[k], y[k + 1] - line);
            }

            float right = p.Area.Left - 8;
            using (SolidBrush cover = new SolidBrush(back))
            using (Pen tick = new Pen(SwimTheme.Text, 1.5f))
            {
                for (int k = 0; k < shown.Count; k++)
                {
                    string s = shown[k].Value.ToString("0.00", CultureInfo.InvariantCulture);
                    float w = Width(g, s, vf);
                    g.FillRectangle(cover, right - w - 6, y[k] - line / 2, w + 10, line);
                    Say(g, s, vf, SwimTheme.Text, right - w, y[k] - size * 0.68f);
                    g.DrawLine(tick, p.Area.Left - 5, at[k], p.Area.Left, at[k]);
                    // The name inside the chart over its place (the lowest under it where it sits on the bottom).
                    bool under = at[k] - nf.Size * 1.5f < p.Area.Top;
                    Say(g, shown[k].Key, nf, SwimTheme.Faint, p.Area.Left + 6, under ? at[k] + 3 : at[k] - nf.Size * 1.45f);
                }
            }
        }

        internal static void Band(Graphics g, List<PointF> hi, List<PointF> lo, Color color)
        {
            List<PointF> poly = new List<PointF>(hi);
            for (int i = lo.Count - 1; i >= 0; i--)
                poly.Add(lo[i]);
            using (SolidBrush b = new SolidBrush(color))
                g.FillPolygon(b, poly.ToArray());
        }

        /// <summary>A line with a soft glow (and the area under it, when asked).</summary>
        internal static void Curve(Graphics g, List<PointF> pts, Color color, float width, bool under, float bottom)
        {
            if (pts.Count < 2)
                return;

            if (under)
            {
                List<PointF> poly = new List<PointF>(pts) { new PointF(pts[pts.Count - 1].X, bottom), new PointF(pts[0].X, bottom) };
                using (SolidBrush b = new SolidBrush(Color.FromArgb(34, SwimTheme.Accent)))
                    g.FillPolygon(b, poly.ToArray());
            }

            PointF[] a = pts.ToArray();
            using (Pen glow = new Pen(Color.FromArgb(60, color), width + 6) { LineJoin = LineJoin.Round })
                g.DrawLines(glow, a);
            using (Pen p = new Pen(color, width) { LineJoin = LineJoin.Round })
                g.DrawLines(p, a);
        }

        internal static void Check(Graphics g, float x, float y, float s, Color color)
        {
            using (Pen p = new Pen(color, 3) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(p, new[] { new PointF(x, y + s * 0.55f), new PointF(x + s * 0.38f, y + s * 0.9f), new PointF(x + s, y + s * 0.15f) });
        }

        internal static void Arrow(Graphics g, float x, float y, float s, Color color)
        {
            using (Pen p = new Pen(color, 3) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(p, x + s / 2, y, x + s / 2, y + s * 0.8f);
                g.DrawLines(p, new[] { new PointF(x + s * 0.15f, y + s * 0.45f), new PointF(x + s / 2, y + s * 0.82f), new PointF(x + s * 0.85f, y + s * 0.45f) });
                g.DrawLine(p, x, y + s, x + s, y + s);
            }
        }

        internal static void Hourglass(Graphics g, float x, float y, float s, Color color)
        {
            using (Pen p = new Pen(color, 2))
            {
                g.DrawLine(p, x, y, x + s, y);
                g.DrawLine(p, x, y + s, x + s, y + s);
                g.DrawLine(p, x + s * 0.15f, y, x + s * 0.85f, y + s);
                g.DrawLine(p, x + s * 0.85f, y, x + s * 0.15f, y + s);
            }
        }

        internal static string Num(double v, string format)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "–" : v.ToString(format, CultureInfo.InvariantCulture);
        }

        internal static double Max(double[] y, double from, double to)
        {
            return y.Length == 0 ? 0 : y.Max();
        }

        /// <summary>Segoe UI in pixels of the page.</summary>
        internal static Font Px(float size, FontStyle style = FontStyle.Regular)
        {
            return Cached("Segoe UI", size, style);
        }

        internal static Font Light(float size)
        {
            return Cached(SwimTheme.LightFamily, size, FontStyle.Regular);
        }

        internal static Font Display(float size)
        {
            return Cached(SwimTheme.DisplayFamily, size, FontStyle.Regular);
        }

        internal static Font Cached(string family, float size, FontStyle style)
        {
            string key = family + "|" + size.ToString(CultureInfo.InvariantCulture) + "|" + (int)style;
            lock (fonts)
            {
                Font f;
                if (!fonts.TryGetValue(key, out f))
                {
                    try { f = new Font(family, size, style, GraphicsUnit.Pixel); }
                    catch (ArgumentException) { f = new Font(FontFamily.GenericSansSerif, size, style, GraphicsUnit.Pixel); }
                    fonts[key] = f;
                }

                return f;
            }
        }
    }

    /// <summary>(2.55.0) A chart of the pages of the sensor: its area, time on x (T0..T1), values on y (V0..V1).</summary>
    internal sealed class SwimPlot
    {
        public RectangleF Area;
        public double T0, T1, V0, V1;

        public float X(double t)
        {
            return Area.Left + (float)((t - T0) / (T1 - T0)) * Area.Width;
        }

        public float Y(double v)
        {
            v = Math.Max(V0, Math.Min(V1, v));
            return Area.Bottom - (float)((v - V0) / (V1 - V0)) * Area.Height;
        }
    }
}
