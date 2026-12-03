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
    /// (2.44.0) The technical view as one band of glass across the top of the image (the analyst's request, the mockup «Κεφαλίδα βίντεο»):
    /// the header on the left, the chart of the race on the right and between them, hanging from the band, the dial of the ΔΑΚ as the rev
    /// counter of a modern car: a ring of 48 segments tilted back, lit up to the needle in the colours of the zones of the event (ELITE,
    /// ΥΨΗΛΟ, ΜΕΤΡΙΟ, ΧΑΜΗΛΟ: SwimDakZones, from our analyses), the PB («ΑΡ») and the reference («ΑΝΑΦ.») on it, the value in the middle.
    /// It shows the ΔΑΚ of the 50 the swimmer is in up to now (≈, from 10 m of its window, as the pill of the chart), the ΔΑΚ of each 50 at
    /// its wall and the mean after the finish: the numbers of the PDF. A line of light under the band takes the colour of the zone.
    /// At the start of the video the graphics come on as the dials of a car (Ignition): a line of light from the middle, the glass coming
    /// down, the segments lit one by one with the needle over all its way and back, the values one by one, the zone lit as an LED.
    /// </summary>
    public static partial class SwimReelPainter
    {
        #region Ignition
        /// <summary>
        /// The graphics at a moment of the ignition (seconds of the video from its start, Seconds long); after it, or without a moment, all
        /// of them are there.
        /// </summary>
        private sealed class Ignition
        {
            public const double Seconds = 2.2;

            public readonly double T;
            public readonly float K;

            private Ignition(double t, float k)
            {
                T = t;
                K = k;
            }

            public static Ignition At(double? intro, float k)
            {
                bool on = intro.HasValue && !double.IsNaN(intro.Value) && intro.Value >= 0 && intro.Value < Seconds;
                return new Ignition(on ? intro.Value : double.PositiveInfinity, k);
            }

            public bool On
            {
                get { return T < Seconds; }
            }

            /// <summary>A part coming in from t0 over d seconds (eased): 0 before, 1 after.</summary>
            public float Fade(double t0, double d = 0.25)
            {
                return EaseOut((T - t0) / d);
            }

            /// <summary>How much lower a part is while it comes in.</summary>
            public float Rise(float alpha)
            {
                return (1 - alpha) * 6 * K;
            }

            /// <summary>The line of light along the top: from the middle to the ends in 0.4 s, gone by 1 s.</summary>
            public float Streak
            {
                get { return EaseOut(T / 0.4); }
            }

            public float StreakAlpha
            {
                get { return 1 - Clamp01((T - 0.6) / 0.4); }
            }

            /// <summary>The glass coming down (0.25 → 0.8 s).</summary>
            public float Reveal
            {
                get { return EaseOut((T - 0.25) / 0.55); }
            }

            /// <summary>The ring of the dial (0.55 → 0.85 s).</summary>
            public float Ring
            {
                get { return Fade(0.55, 0.3); }
            }

            public bool NeedleOn
            {
                get { return T >= 0.55; }
            }

            /// <summary>The test of the dial: the needle over all its way (0.55 → 1.15 s) and back to its value (→ 1.6 s).</summary>
            public bool Testing
            {
                get { return T >= 0.55 && T < 1.6; }
            }

            public bool Sweeping
            {
                get { return T >= 0.55 && T < 1.15; }
            }

            public float SweepProgress
            {
                get { return EaseInOut((T - 0.55) / 0.6); }
            }

            public float BackProgress
            {
                get { return EaseInOut((T - 1.15) / 0.45); }
            }

            /// <summary>The value of the dial: none before the test, a little dim during it.</summary>
            public float Readout
            {
                get { return T < 0.55 ? 0f : (T < 1.6 ? 0.85f : 1f); }
            }

            /// <summary>The zone lit as an LED: two flickers, then on.</summary>
            public bool Led
            {
                get { return T >= 1.74 || (T >= 1.6 && T < 1.64) || (T >= 1.68 && T < 1.71); }
            }

            /// <summary>The corners glowing once more (1.5 → 1.85 s).</summary>
            public float Pulse
            {
                get { return T >= 1.5 && T <= 1.85 ? (float)Math.Sin(Math.PI * (T - 1.5) / 0.35) : 0f; }
            }

            /// <summary>Where a gleam crosses the glass (0 → 1, 1.55 → 2.15 s); negative: none.</summary>
            public float Gleam
            {
                get { return T >= 1.55 && T <= 2.15 ? EaseInOut((T - 1.55) / 0.6) : -1f; }
            }
        }

        private static float Clamp01(double x)
        {
            return (float)(x < 0 ? 0 : (x > 1 ? 1 : x));
        }

        private static float EaseOut(double x)
        {
            double c = Clamp01(x);
            return (float)(1 - Math.Pow(1 - c, 3));
        }

        private static float EaseInOut(double x)
        {
            double c = Clamp01(x);
            return (float)(c < 0.5 ? 4 * c * c * c : 1 - Math.Pow(-2 * c + 2, 3) / 2);
        }

        /// <summary>
        /// A part of the graphics as it comes in at the ignition: faded and a little lower until it is there (drawn on a layer); as it is
        /// after it.
        /// </summary>
        private static void Part(Graphics g, RectangleF place, float alpha, float rise, Action<Graphics> draw)
        {
            if (alpha <= 0.01f)
                return;

            if (alpha >= 0.999f && Math.Abs(rise) < 0.01f)
            {
                draw(g);
                return;
            }

            RectangleF box = RectangleF.FromLTRB(place.Left - 6, place.Top - 6, place.Right + 6, place.Bottom + Math.Abs(rise) + 6);
            SwimHud.Layer(g, box, alpha, layer =>
            {
                GraphicsState state = layer.Save();
                layer.TranslateTransform(0, rise);
                draw(layer);
                layer.Restore(state);
            });
        }
        #endregion

        #region The band
        /// <summary>The colours of the zones, best first (ELITE, ΥΨΗΛΟ, ΜΕΤΡΙΟ, ΧΑΜΗΛΟ), as the PDF.</summary>
        private static readonly Color[] zoneColors =
        {
            Color.FromArgb(168, 107, 255), Color.FromArgb(34, 199, 122), Color.FromArgb(255, 194, 75), Color.FromArgb(255, 77, 66)
        };

        /// <summary>The colour towards white (f &gt; 0) or black (f &lt; 0).</summary>
        private static Color Mix(Color c, double f)
        {
            double to = f > 0 ? 255 : 0, k = Math.Abs(f);
            Func<int, int> m = x => Math.Max(0, Math.Min(255, (int)Math.Round(x + (to - x) * k, MidpointRounding.AwayFromZero)));
            return Color.FromArgb(c.A, m(c.R), m(c.G), m(c.B));
        }

        private static Color Alpha(Color c, double a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(255 * a))), c.R, c.G, c.B);
        }

        /// <summary>
        /// The outline of the band: the top of the image from end to end, the header and the chart, and under the middle the pod of the
        /// dial (closed); or only its lower edge, from the left to the right (the line of light).
        /// </summary>
        private static GraphicsPath BandPath(Layout L, bool closed)
        {
            float k = L.K, top = L.M, left = L.M, right = L.W - L.M;
            float lb = L.Header.Bottom, rb = L.Chart.Bottom, pb = L.PodBottom, cx = L.DialX;
            GraphicsPath p = new GraphicsPath();
            if (closed)
            {
                p.AddLine(left, top, right, top);
                p.AddLine(right, top, right, rb);
                p.AddLine(right, rb, cx + 196 * k, rb);
                p.AddBezier(cx + 196 * k, rb, cx + 150 * k, rb, cx + 132 * k, pb, cx, pb);
                p.AddBezier(cx, pb, cx - 132 * k, pb, cx - 148 * k, lb, cx - 194 * k, lb);
                p.AddLine(cx - 194 * k, lb, left, lb);
                p.CloseFigure();
            }
            else
            {
                p.AddLine(left, lb, cx - 194 * k, lb);
                p.AddBezier(cx - 194 * k, lb, cx - 148 * k, lb, cx - 132 * k, pb, cx, pb);
                p.AddBezier(cx, pb, cx + 132 * k, pb, cx + 150 * k, rb, cx + 196 * k, rb);
                p.AddLine(cx + 196 * k, rb, right, rb);
            }

            return p;
        }

        /// <summary>The band of glass with its line of light and corners, and the dial in its pod (as far as the glass has come down).</summary>
        private static void DrawBand(Graphics g, SwimReelScene s, Layout L, Ignition ig)
        {
            float k = L.K;
            float reveal = ig.Reveal;
            if (reveal > 0.001f)
            {
                GraphicsState state = g.Save();
                try
                {
                    g.SetClip(new RectangleF(0, 0, L.W, L.M + reveal * (L.PodBottom - L.M + 14 * k)), CombineMode.Intersect);
                    DialValue current = DialAt(s, s.Time);
                    SwimDakZones zones = ZonesOf(s, current);
                    Color zone = current != null && zones != null ? zoneColors[zones.ZoneOf(current.Value)] : SwimTheme.Accent;
                    DrawGlass(g, L, ig, zone, current != null);
                    DrawDial(g, s, L, ig, zones, current);
                }
                finally
                {
                    g.Restore(state);
                }
            }

            if (ig.On && ig.StreakAlpha > 0.01f)
            {
                // The line of light that opens the band.
                float half = ig.Streak * (L.W / 2 - L.M);
                PointF a = new PointF(L.DialX - half, L.M), b = new PointF(L.DialX + half, L.M);
                using (Pen glow = new Pen(Alpha(SwimTheme.AccentPale, 0.3 * ig.StreakAlpha), 7 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (Pen core = new Pen(Alpha(Color.White, ig.StreakAlpha), Math.Max(1f, 2 * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(glow, a, b);
                    g.DrawLine(core, a, b);
                }
            }
        }

        private static void DrawGlass(Graphics g, Layout L, Ignition ig, Color zone, bool hasValue)
        {
            float k = L.K;
            using (GraphicsPath band = BandPath(L, true))
            {
                RectangleF bounds = band.GetBounds();
                using (LinearGradientBrush fill = new LinearGradientBrush(new PointF(0, L.M - 1), new PointF(0, L.PodBottom + 1),
                    Color.FromArgb(168, 4, 30, 48), Color.FromArgb(199, 2, 16, 28)))
                    g.FillPath(fill, band);

                GraphicsState inside = g.Save();
                g.SetClip(band, CombineMode.Intersect);

                // Scan lines, as the panels of the HUD.
                using (Pen scan = new Pen(Color.FromArgb(11, 143, 243, 255), 1f))
                {
                    for (float y = bounds.Top + 2; y < bounds.Bottom - 1; y += 4)
                        g.DrawLine(scan, bounds.Left + 1, y, bounds.Right - 1, y);
                }

                // The light of the dial on the glass, in the colour of its zone.
                using (GraphicsPath halo = new GraphicsPath())
                {
                    halo.AddEllipse(L.DialX - 150 * k, L.DialY - 108 * k, 300 * k, 216 * k);
                    using (PathGradientBrush brush = new PathGradientBrush(halo))
                    {
                        brush.CenterColor = Alpha(zone, hasValue ? 0.2 : 0.1);
                        brush.SurroundColors = new[] { Alpha(zone, 0) };
                        g.FillPath(brush, halo);
                    }
                }

                // A gleam across the glass at the end of the ignition.
                float gleam = ig.Gleam;
                if (gleam >= 0)
                {
                    float x = L.M + gleam * (L.W - 2 * L.M) - 48 * k;
                    RectangleF r = new RectangleF(x, bounds.Top, 96 * k, bounds.Height);
                    using (LinearGradientBrush brush = new LinearGradientBrush(new PointF(r.Left, 0), new PointF(r.Right, 0), Color.Transparent, Color.Transparent))
                    {
                        brush.InterpolationColors = new ColorBlend
                        {
                            Colors = new[] { Alpha(SwimTheme.AccentPale, 0), Alpha(SwimTheme.AccentPale, 0.13), Alpha(SwimTheme.AccentPale, 0) },
                            Positions = new[] { 0f, 0.5f, 1f }
                        };
                        g.FillRectangle(brush, r);
                    }
                }

                g.Restore(inside);

                using (Pen border = new Pen(Color.FromArgb(72, 56, 225, 255), 1f))
                    g.DrawPath(border, band);
            }

            // The line of light along the lower edge: cyan at the ends, the colour of the zone under the dial.
            float left = L.M, right = L.W - L.M;
            float fc = Math.Max(0.25f, Math.Min(0.75f, (L.DialX - left) / Math.Max(1f, right - left)));
            Color light = Mix(zone, 0.4);
            using (GraphicsPath edge = BandPath(L, false))
            {
                foreach (bool wide in new[] { true, false })
                {
                    double a = wide ? 0.22 : 1.0;
                    using (LinearGradientBrush brush = new LinearGradientBrush(new PointF(left - 1, 0), new PointF(right + 1, 0), Color.Transparent, Color.Transparent))
                    {
                        brush.InterpolationColors = new ColorBlend
                        {
                            Colors = new[]
                            {
                                Alpha(SwimTheme.Accent, 0.12 * a), Alpha(SwimTheme.Accent, 0.5 * a), Alpha(zone, 0.85 * a), Alpha(light, a),
                                Alpha(zone, 0.85 * a), Alpha(SwimTheme.Accent, 0.5 * a), Alpha(SwimTheme.Accent, 0.12 * a)
                            },
                            Positions = new[] { 0f, fc - 0.2f, fc - 0.08f, fc, fc + 0.08f, fc + 0.2f, 1f }
                        };
                        using (Pen pen = new Pen(brush, wide ? 6 * k : Math.Max(1f, 1.7f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawPath(pen, edge);
                    }
                }
            }

            // The corners of the band, glowing once more at the end of the ignition.
            float l = 22 * k, top = L.M, lb = L.Header.Bottom, rb = L.Chart.Bottom;
            using (Pen glow = new Pen(Alpha(SwimTheme.Accent, Math.Min(1, 0.27 * (1 + 1.4 * ig.Pulse))), 4.5f * Math.Max(0.6f, k)))
            using (Pen pen = new Pen(Alpha(SwimTheme.Accent, 0.94), 1.7f * Math.Max(0.6f, k)))
            {
                foreach (Pen p in new[] { glow, pen })
                {
                    g.DrawLines(p, new[] { new PointF(left, top + l), new PointF(left, top), new PointF(left + l, top) });
                    g.DrawLines(p, new[] { new PointF(right - l, top), new PointF(right, top), new PointF(right, top + l) });
                    g.DrawLines(p, new[] { new PointF(right, rb - l), new PointF(right, rb), new PointF(right - l, rb) });
                    g.DrawLines(p, new[] { new PointF(left + l, lb), new PointF(left, lb), new PointF(left, lb - l) });
                }
            }
        }
        #endregion

        #region The dial
        /// <summary>The ring of the dial in perspective: tilted back 28°, seen from 2.6 times its size.</summary>
        private sealed class Dial
        {
            public readonly float X, Y, S, R, H;
            private readonly double cos, sin, distance;

            public Dial(float x, float y, float s)
            {
                X = x;
                Y = y;
                S = s;
                R = 0.37f * s;
                H = 0.075f * s;
                cos = Math.Cos(28 * Math.PI / 180);
                sin = Math.Sin(28 * Math.PI / 180);
                distance = 2.6 * s;
            }

            /// <summary>A point of the ring at radius r, angle deg (clockwise from the top), z towards the eye.</summary>
            public PointF P(double r, double deg, double z)
            {
                double a = deg * Math.PI / 180, x = r * Math.Sin(a), y = -r * Math.Cos(a);
                double y2 = y * cos - z * sin, z2 = y * sin + z * cos, k = distance / (distance - z2);
                return new PointF((float)(X + x * k), (float)(Y + y2 * k));
            }

            public PointF[] Quad(double r1, double r2, double a1, double a2, double z)
            {
                return new[] { P(r1, a1, z), P(r2, a1, z), P(r2, a2, z), P(r1, a2, z) };
            }
        }

        /// <summary>What the dial shows at a moment: the value, ≈ (the 50 up to now) and what it is.</summary>
        private sealed class DialValue
        {
            public double Value;
            public bool Live;
            public string Caption;

            /// <summary>(2.47.0) A relay: the leg of its 50 (0–3); -1 for the mean of the race, or another race.</summary>
            public int Leg = -1;
        }

        /// <summary>
        /// The zones of the event of the race (null: none). (2.47.0) A relay of four: the zones of the leg of the 50 shown (the individual
        /// event of the leg, as the dials of the swimmers in the PDF); none for the mean of the team (its legs are not one event).
        /// </summary>
        private static SwimDakZones ZonesOf(SwimReelScene s, DialValue v)
        {
            if (s.Race.IsRelayOfFour)
            {
                List<SwimDakZones> legs = s.Race.LegDakZones;
                if (v == null || v.Leg < 0 || legs == null || legs.Count != 4 || v.Leg > 3)
                    return null;
                SwimDakZones z = legs[v.Leg];
                return z != null && z.HasZones ? z : null;
            }

            return s.Race.DakZones != null && s.Race.DakZones.HasZones ? s.Race.DakZones : null;
        }

        /// <summary>(2.47.0) The leg (0–3) of a relay of four that a distance is in (its end: the wall of a leg is in the leg before it).</summary>
        private static int LegOfDistance(SwimRace race, double d)
        {
            int leg = race.LegDistance;
            if (!race.IsRelayOfFour || leg <= 0)
                return -1;
            return Math.Max(0, Math.Min(3, (int)Math.Floor((d - 1e-6) / leg)));
        }

        /// <summary>
        /// The ΔΑΚ of the dial at the time t of the race: the 50 the swimmer is in up to now (≈, as the pill of the chart), else the ΔΑΚ of
        /// the last 50 passed (as the PDF); after the finish the mean (as the PDF). Null before the first.
        /// </summary>
        private static DialValue DialAt(SwimReelScene s, double t)
        {
            SwimReel reel = s.Reel;
            if (reel == null || s.Computed == null)
                return null;

            CultureInfo ci = CultureInfo.InvariantCulture;
            List<SwimBlock> blocks = s.Computed.Blocks.Where(b => b.Dak.HasValue && b.To <= s.Race.Distance).OrderBy(b => b.From).ToList();
            bool finished = reel.Finish.HasValue && t >= reel.Finish.Value - reel.FrameSlack - 1e-6;
            if (finished)
            {
                if (!s.Computed.AvgDak.HasValue)
                    return null;
                string caption = blocks.Count > 1 ? string.Format(ci, SwimLang.T("ΜΕΣΟΣ ΟΡΟΣ · {0} × 50"), blocks.Count) : SwimLang.T("ΟΛΟ ΤΟ 50");
                return new DialValue { Value = s.Computed.AvgDak.Value, Caption = caption };
            }

            if (t < 0)
                return null;

            double now = reel.DistanceAt(t), live;
            if (LiveDak(s, now, t, out live))
                return new DialValue { Value = live, Live = true, Caption = string.Format(ci, SwimLang.T("{0}ο 50 · ΖΩΝΤΑΝΑ"), (int)Math.Floor(now / 50) + 1),
                    Leg = LegOfDistance(s.Race, Math.Floor(now / 50) * 50 + 25) };

            SwimBlock last = blocks.LastOrDefault(b => Passed(s, b.To, t));
            if (last == null)
                return null;
            return new DialValue { Value = last.Dak.Value, Caption = string.Format(ci, SwimLang.T("{0}ο 50"), last.To / 50), Leg = LegOfDistance(s.Race, last.To) };
        }

        /// <summary>
        /// (2.44.0) What the dial of the ΔΑΚ shows at the time of a scene (value, ≈, caption), «–» before the first value: for the checks of
        /// the CI.
        /// </summary>
        public static string DialText(SwimReelScene s)
        {
            if (s == null || s.Race == null || s.Computed == null || s.Reel == null)
                return "–";
            DialValue v = DialAt(s, s.Time);
            if (v == null)
                return "–";
            SwimDakZones zones = ZonesOf(s, v);
            string zone = zones != null ? SwimDakZones.Names[zones.ZoneOf(v.Value)] : "";
            return (v.Live ? "≈" : "") + SwimDakZones.Text(v.Value) + (zone.Length > 0 ? " " + zone : "") + " · " + v.Caption;
        }

        /// <summary>The value of the needle: the dial of the last 0.6 s (smooth), the end of the scale where there is none.</summary>
        private static double NeedleValue(SwimReelScene s, double t, double rest)
        {
            double sum = 0;
            for (int i = 0; i < 6; i++)
            {
                DialValue v = DialAt(s, t - 0.1 * i);
                sum += v != null ? v.Value : rest;
            }

            return sum / 6;
        }

        /// <summary>
        /// The ΔΑΚ of the reference of the comparison (its splits with their strokes, as the Apps Script analyses a reference): the mean of
        /// its 50s, each from +15 to the wall of each length (all the segments with strokes); null without strokes.
        /// </summary>
        private static double? ReferenceDak(SwimReference reference, int pool, double k)
        {
            if (reference == null || reference.Times == null || pool <= 0)
                return null;

            Dictionary<int, SwimReferenceSplit> at = new Dictionary<int, SwimReferenceSplit>();
            foreach (SwimReferenceSplit split in reference.Times.Where(x => x != null && x.D > 0 && x.T > 0))
                at[split.D] = split;
            List<int> points = at.Keys.OrderBy(d => d).ToList();
            List<double> daks = new List<double>();
            for (int b = 0; b + 50 <= reference.Distance; b += 50)
            {
                int e = b + 50;
                if (!at.ContainsKey(e))
                    continue;

                double strokes = 0, seconds = 0, width = 0;
                bool ok = true, any = false;
                for (int w = b; w < e; w += pool)
                {
                    int a = w + 15, wall = Math.Min(w + pool, e);
                    if (!at.ContainsKey(a) || !at.ContainsKey(wall) || wall <= a)
                    {
                        ok = false;
                        break;
                    }

                    List<SwimReferenceSplit> window = points.Where(d => d > a && d <= wall).Select(d => at[d]).ToList();
                    if (window.Count == 0 || window.Any(x => !x.N.HasValue))
                    {
                        ok = false;
                        break;
                    }

                    any = true;
                    strokes += window.Sum(x => x.N.Value);
                    seconds += at[wall].T - at[a].T;
                    // (2.49.0) In yards from the 15 m mark (16.4 yd), as the Apps Script 2.36.0.
                    width += SwimRace.PosIn(pool, reference.PoolUnit == SwimRace.UnitYards, wall) - SwimRace.PosIn(pool, reference.PoolUnit == SwimRace.UnitYards, a);
                }

                if (ok && any && width > 0)
                    daks.Add((strokes + seconds) / (width * k / 10.0));
            }

            return daks.Count > 0 ? daks.Average() : (double?)null;
        }

        private static void DrawDial(Graphics g, SwimReelScene s, Layout L, Ignition ig, SwimDakZones zones, DialValue current)
        {
            float k = L.K;
            Dial d = new Dial(L.DialX, L.DialY, L.DialS);
            List<double> values = s.Computed.Blocks.Where(b => b.Dak.HasValue).Select(b => b.Dak.Value).ToList();
            double min, max;
            SwimDakZones.Scale(zones, values, out min, out max);
            Func<double, double> angle = v => -120 + 240 * (1 - (Math.Min(max, Math.Max(min, v)) - min) / (max - min));
            Func<double, double> valueAt = a => max - (a + 120) / 240 * (max - min);
            Func<double, Color> colorOf = v => zones == null ? SwimTheme.Accent : zoneColors[zones.ZoneOf(v)];

            // The needle: the test of the ignition, then the value (smooth).
            double target = angle(NeedleValue(s, s.Time, max));
            double needle = !ig.NeedleOn ? -120 : (ig.Sweeping ? -120 + 240 * ig.SweepProgress : (ig.Testing ? 120 + (target - 120) * ig.BackProgress : target));
            Color needleColor = ig.Testing ? colorOf(valueAt(needle)) : (current != null ? colorOf(current.Value) : SwimTheme.Accent);
            float ring = ig.Ring;
            if (ring <= 0.01f)
                return;

            // The ring: under it two layers set back (its thickness), the segments lit up to the needle in the colour of their zone.
            double ri = d.R - d.H / 2, ro = d.R + d.H / 2;
            const int count = 48;
            const double step = 240.0 / count, half = step * 0.3;
            Color[] colors = new Color[count];
            bool[] lit = new bool[count];
            int tip = -1;
            for (int i = 0; i < count; i++)
            {
                double a = -120 + step * (i + 0.5);
                colors[i] = colorOf(valueAt(a));
                lit[i] = ig.NeedleOn && a <= needle;
                if (lit[i] && a + step > needle)
                    tip = i;
            }

            Action<double, Func<int, Color>> layer = (z, colorFor) =>
            {
                // One path per colour: the segments of a colour filled at once.
                foreach (IGrouping<Color, int> group in Enumerable.Range(0, count).GroupBy(colorFor))
                {
                    if (group.Key.A == 0)
                        continue;
                    using (GraphicsPath path = new GraphicsPath(FillMode.Winding))
                    {
                        foreach (int i in group)
                        {
                            double a = -120 + step * (i + 0.5);
                            path.AddPolygon(d.Quad(ri, ro, a - half, a + half, z));
                        }

                        using (SolidBrush brush = new SolidBrush(group.Key))
                            g.FillPath(brush, path);
                    }
                }
            };
            layer(-0.028 * d.S, i => Alpha(lit[i] ? Mix(colors[i], -0.74) : colors[i], (lit[i] ? 1 : 0.04) * ring));
            layer(-0.014 * d.S, i => Alpha(lit[i] ? Mix(colors[i], -0.5) : colors[i], (lit[i] ? 1 : 0.07) * ring));

            // The glow of the lit segments (one shape per colour), then the segments.
            double glow = ig.Sweeping ? 0.34 : 0.22;
            foreach (IGrouping<Color, int> group in Enumerable.Range(0, count).Where(i => lit[i] && i != tip).GroupBy(i => colors[i]))
            {
                using (GraphicsPath path = new GraphicsPath(FillMode.Winding))
                {
                    foreach (int i in group)
                    {
                        double a = -120 + step * (i + 0.5);
                        path.AddPolygon(d.Quad(d.R - d.H * 0.9, d.R + d.H * 0.9, a - half * 2, a + half * 2, 0));
                    }

                    using (SolidBrush brush = new SolidBrush(Alpha(group.Key, glow * ring)))
                        g.FillPath(brush, path);
                }
            }

            layer(0, i => lit[i] ? Color.Transparent : Alpha(colors[i], 0.13 * ring));
            for (int i = 0; i < count; i++)
            {
                if (!lit[i])
                    continue;

                double a = -120 + step * (i + 0.5);
                PointF inner = d.P(ri, a, 0), outer = d.P(ro, a, 0);
                if (Math.Abs(inner.X - outer.X) + Math.Abs(inner.Y - outer.Y) < 0.01f)
                    continue;
                if (i == tip)
                {
                    using (SolidBrush halo = new SolidBrush(Alpha(colors[i], 0.45 * ring)))
                        g.FillPolygon(halo, d.Quad(d.R - d.H * 1.25, d.R + d.H * 1.25, a - half * 3, a + half * 3, 0));
                }

                Color c0 = i == tip ? colors[i] : Mix(colors[i], -0.22), c1 = i == tip ? Color.White : Mix(colors[i], 0.32);
                using (LinearGradientBrush brush = new LinearGradientBrush(inner, outer, Alpha(c0, ring), Alpha(c1, ring)))
                    g.FillPolygon(brush, d.Quad(ri, ro, a - half, a + half, 0));
            }

            // The arcs inside and outside the ring.
            Func<double, PointF[]> arc = r => Enumerable.Range(0, 49).Select(j => d.P(r, -120 + 240.0 * j / 48, 0)).ToArray();
            using (Pen dotted = new Pen(Alpha(SwimTheme.Accent, 0.34 * ring), Math.Max(1f, 1.3f * k)) { DashCap = DashCap.Round, DashPattern = new[] { 1.2f, 3.8f } })
                g.DrawLines(dotted, arc(0.235 * d.S));
            using (Pen faint = new Pen(Alpha(SwimTheme.Accent, 0.1 * ring), 1f))
                g.DrawLines(faint, arc(0.465 * d.S));

            // The numbers of the scale inside the ring.
            double every = max - min > 6 ? 2 : 1;
            // The fonts of the theme are kept (not disposed here).
            Font font = SwimTheme.Display(Math.Max(4f, (float)Math.Round(7.5f * k * 4) / 4));
            using (SolidBrush brush = new SolidBrush(Alpha(SwimTheme.AccentLight, 0.8 * ring)))
            using (StringFormat format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                for (double v = Math.Ceiling(min / every) * every; v <= max + 1e-9; v += every)
                    g.DrawString(v.ToString("0", CultureInfo.InvariantCulture), font, brush, d.P(0.282 * d.S, angle(v), 0), format);
            }

            // The PB and the reference on the ring.
            Font mark = F(6.75f, k, false, FontStyle.Bold);
            Action<double?, Color, string> addMark = (v, color, text) =>
            {
                if (!v.HasValue || v.Value < min || v.Value > max)
                    return;
                double a = angle(v.Value);
                using (SolidBrush brush = new SolidBrush(Alpha(color, ring)))
                    g.FillPolygon(brush, d.Quad(d.R - d.H * 0.85, d.R + d.H * 0.85, a - 0.6, a + 0.6, 0.5));
                PointF at = d.P(d.R + d.H * 0.85 + 10 * k, a, 0);
                float w = SwimTheme.TrackedWidth(g, text, mark, 0.1f);
                Caps(g, text, mark, Alpha(color, ring), at.X - w / 2, at.Y - 2 * k - mark.GetHeight(g) / 2, false, 0.1f);
            };
            // (2.47.0) Not on the dial of a relay: its best and its reference are of the whole race, the dial shows a leg (as the PDF).
            if (!s.Race.IsRelayOfFour)
            {
                addMark(s.Race.PbDak, Color.White, SwimLang.T("ΑΡ"));
                addMark(ReferenceDak(s.Computed.Reference, s.Race.Pool, s.Race.IsYards ? SwimRace.Yard : 1.0), SwimTheme.Accent, SwimLang.T("ΑΝΑΦ."));
            }

            // The needle: a blade of light from the inside to the ring, an orb on the ring.
            if (ig.NeedleOn)
            {
                double rIn = 0.25 * d.S, rOut = d.R + d.H * 0.62;
                using (SolidBrush halo = new SolidBrush(Alpha(needleColor, 0.35 * ring)))
                    g.FillPolygon(halo, d.Quad(rIn + 6 * k, rOut, needle - 2.4, needle + 2.4, 0.8));
                PointF inner = d.P(rIn, needle, 0.8), outer = d.P(rOut, needle, 0.8);
                using (LinearGradientBrush blade = new LinearGradientBrush(inner, outer, Color.Transparent, Color.Transparent))
                {
                    blade.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { Alpha(Color.White, 0), Alpha(Color.White, 0.88 * ring), Alpha(needleColor, ring) },
                        Positions = new[] { 0f, 0.6f, 1f }
                    };
                    g.FillPolygon(blade, d.Quad(rIn, rOut, needle - 0.8, needle + 0.8, 0.8));
                }

                PointF orb = d.P(d.R, needle, 1);
                float radius = 0.035f * d.S;
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddEllipse(orb.X - radius, orb.Y - radius, 2 * radius, 2 * radius);
                    using (PathGradientBrush brush = new PathGradientBrush(path))
                    {
                        brush.CenterPoint = orb;
                        brush.InterpolationColors = new ColorBlend
                        {
                            Colors = new[] { Alpha(needleColor, 0), Alpha(needleColor, 0), Alpha(needleColor, 0.95 * ring), Alpha(Color.White, ring) },
                            Positions = new[] { 0f, 0.3f, 0.68f, 1f }
                        };
                        g.FillPath(brush, path);
                    }
                }
            }

            DrawReadout(g, s, L, ig, zones, current, needle, valueAt, colorOf);
        }

        /// <summary>The value in the middle of the dial: «ΔΑΚ», the value, the zone (an LED) and, under the ring, what it is.</summary>
        private static void DrawReadout(Graphics g, SwimReelScene s, Layout L, Ignition ig, SwimDakZones zones, DialValue current, double needle,
            Func<double, double> valueAt, Func<double, Color> colorOf)
        {
            float k = L.K, cx = L.DialX, top = L.M;
            float ring = ig.Ring, read = ig.Readout;
            Font label = F(7.5f, k, false, FontStyle.Bold);
            float lw = SwimTheme.TrackedWidth(g, SwimLang.T("ΔΑΚ"), label, 0.34f);
            Caps(g, SwimLang.T("ΔΑΚ"), label, Alpha(SwimTheme.Dim, ring), cx - lw / 2, top + 57 * k, false, 0.34f);
            if (read <= 0.01f)
                return;

            // The value: during the test it follows the needle; then the ΔΑΚ (≈ up to now), «– –» before the first.
            string text = ig.Testing ? SwimDakZones.Text(valueAt(needle)) : (current == null ? "– –" : (current.Live ? "≈" : "") + SwimDakZones.Text(current.Value));
            Font big = SwimTheme.Display(Math.Max(4f, (float)Math.Round(23.25f * k * 4) / 4));
            using (GraphicsPath path = new GraphicsPath())
            using (StringFormat format = new StringFormat(StringFormat.GenericDefault) { Alignment = StringAlignment.Center })
            {
                float em = big.SizeInPoints * g.DpiY / 72f;
                path.AddString(text, big.FontFamily, (int)big.Style, em, new PointF(cx, top + 68 * k), format);
                // Raised: four layers under it towards the depth, a shadow and a glow, then white.
                using (Matrix down = new Matrix())
                {
                    down.Translate(0, 6 * k);
                    using (GraphicsPath shadow = (GraphicsPath)path.Clone())
                    {
                        shadow.Transform(down);
                        using (SolidBrush b = new SolidBrush(Alpha(Color.Black, 0.35 * read)))
                            g.FillPath(b, shadow);
                    }
                }

                Color[] depth = { Color.FromArgb(56, 147, 170), Color.FromArgb(95, 187, 210), Color.FromArgb(147, 221, 239), Color.FromArgb(200, 243, 255) };
                for (int i = 0; i < depth.Length; i++)
                {
                    using (Matrix shift = new Matrix())
                    using (GraphicsPath layer = (GraphicsPath)path.Clone())
                    {
                        shift.Translate(0, (depth.Length - i) * k);
                        layer.Transform(shift);
                        using (SolidBrush b = new SolidBrush(Alpha(depth[i], read)))
                            g.FillPath(b, layer);
                    }
                }

                using (Pen glow = new Pen(Alpha(SwimTheme.Accent, 0.3 * read), Math.Max(2f, em * 0.16f)) { LineJoin = LineJoin.Round })
                    g.DrawPath(glow, path);
                using (SolidBrush white = new SolidBrush(Alpha(Color.White, read)))
                    g.FillPath(white, path);
            }

            // The zone, lit as an LED; during the test the zone of the needle; «ΕΤΟΙΜΟ» before the start signal.
            string zone = ig.Testing ? (zones != null ? SwimLang.T(SwimDakZones.Names[zones.ZoneOf(valueAt(needle))]) : "")
                : (current != null ? (zones != null ? SwimLang.T(SwimDakZones.Names[zones.ZoneOf(current.Value)]) : "") : (s.Time < 0 ? SwimLang.T("ΕΤΟΙΜΟ") : ""));
            Color zoneColor = ig.Testing ? colorOf(valueAt(needle)) : (current != null ? colorOf(current.Value) : SwimTheme.Accent);
            if (zone.Length > 0 && (ig.Testing || ig.Led))
            {
                Font font = F(8.25f, k, false, FontStyle.Bold);
                float w = SwimTheme.TrackedWidth(g, zone, font, 0.3f), h = font.GetHeight(g);
                RectangleF glowBox = new RectangleF(cx - w / 2 - 8 * k, top + 107 * k - 2 * k, w + 16 * k, h + 4 * k);
                using (GraphicsPath pill = SwimTheme.Rounded(glowBox, h / 2 + 2 * k))
                using (SolidBrush halo = new SolidBrush(Alpha(zoneColor, 0.16)))
                    g.FillPath(halo, pill);
                Caps(g, zone, font, zoneColor, cx - w / 2, top + 107 * k, false, 0.3f);
            }

            // What the value is, under the ring.
            string caption = current != null ? current.Caption : CaptionBefore(s);
            if (caption.Length > 0)
            {
                Font font = F(7.1f, k, false, FontStyle.Bold);
                float w = SwimTheme.TrackedWidth(g, caption, font, 0.14f);
                Caps(g, caption, font, Alpha(Color.FromArgb(169, 186, 203), read), cx - w / 2, top + 152 * k, false, 0.14f);
            }
        }

        /// <summary>Under the dial before its first value: before the start signal, from where the ΔΑΚ comes, or that there are no strokes.</summary>
        private static string CaptionBefore(SwimReelScene s)
        {
            if (s.Time < 0)
                return SwimLang.T("ΠΡΙΝ ΑΠΟ ΤΟ ΣΗΜΑ");
            if (s.Reel.Cycles.Count == 0 && !s.Computed.Blocks.Any(b => b.Dak.HasValue))
                return SwimLang.T("ΧΩΡΙΣ ΧΕΡΙΕΣ");
            // The first value: 10 into the window of the first length in a 50 m pool (25), at the wall of the first 50 in a short one.
            int first = s.Reel.Pool - 15 >= 20 ? 25 : 50;
            return string.Format(CultureInfo.InvariantCulture, SwimLang.T("ΑΠΟ ΤΑ {0} {1}"), first, UnitCaps(s.Race));
        }
        #endregion
    }
}
