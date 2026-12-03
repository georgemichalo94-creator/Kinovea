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
    /// <summary>What the technical view draws at one frame.</summary>
    public sealed class SwimReelScene
    {
        public SwimRace Race;
        public SwimComputed Computed;
        public SwimReel Reel;
        public SwimTiming Timing;

        /// <summary>Video timestamp of the frame and race time (s after the start).</summary>
        public long Timestamp;
        public double Time;

        /// <summary>Point of the video image (reference pixels) → point of the drawing, null without the athlete label.</summary>
        public Func<PointF, PointF> FromImage;

        /// <summary>(2.39.1) The label of the athlete and its arcs around him (the analyst's «Ταμπέλα αθλητή»).</summary>
        public bool Label = true;

        /// <summary>The final of the event (its board at the checkpoints and at the finish), null without one.</summary>
        public SwimFinal Final;

        /// <summary>Name of the athlete on the board of the final.</summary>
        public string BoardName = "";

        /// <summary>The Δ with the reference of the race, in the header and as a card.</summary>
        public bool Delta = true;

        /// <summary>
        /// (2.44.0) Seconds of the video from its start (its working zone, as exported) while it plays or is exported: in the first
        /// seconds the graphics come on as the dials of a car (SwimReelPainter.Ignition). Null: all of them at once (paused, the images).
        /// </summary>
        public double? Intro;
    }

    /// <summary>
    /// Drawing of the technical view of a race (as the swimming reels) on the video or on an exported image: athlete label,
    /// header with the race time, strokes, tempo, distance per cycle and speed, phase, badges, chart of the speed of the race
    /// (2.31.0: from the start to the finish). (2.48.1) No summary card after the finish any more (the analyst's choice): the boards of
    /// the finish stay to the end. Sizes follow the image (designed for 1280 × 720).
    /// </summary>
    public static partial class SwimReelPainter
    {
        private static readonly Color athlete = SwimTheme.Amber;

        /// <summary>(2.31.0) The averages of the segments on the chart of the race (white: the amber is the distance per cycle).</summary>
        private static readonly Color segmentAverage = Color.FromArgb(235, 244, 250, 252);

        /// <summary>Places of the parts, from the size of the image.</summary>
        private sealed class Layout
        {
            public readonly float W, H, K, M;
            public readonly RectangleF Header, Chart;
            public readonly float BadgeX, BadgeY, BadgeW;

            /// <summary>
            /// Where the swimmer is on the drawing (2.9.0: the cards faded over him); empty: nothing fades (2.9.4: the boards stay whole).
            /// </summary>
            public RectangleF Swimmer;

            /// <summary>
            /// (2.44.0) The header, the dial of the ΔΑΚ and the chart as one band of glass across the top (landscape images with room for
            /// the dial between them): the dial in the middle of the band, its pod hanging to PodBottom.
            /// </summary>
            public readonly bool Band;
            public readonly float DialX, DialY, DialS, PodBottom;

            /// <summary>(2.40.0) longEvent: the chart a little taller for the whole race under it (SwimReelPainter.LongEvent).</summary>
            public Layout(Size size, bool longEvent = false)
            {
                W = size.Width;
                H = size.Height;
                bool landscape = W >= 1.2f * H;
                float k = landscape ? Math.Min(W / 1280f, H / 720f) : W / 700f;
                K = Math.Max(0.45f, Math.Min(2.5f, k));
                M = 16 * K;

                float headerW = landscape ? Math.Min(540 * K, W - 2 * M) : W - 2 * M;
                float chartW = Math.Min(560 * K, W - 3 * M - headerW);
                // (2.44.0) The band: the header and the chart narrower (474 of 1280), the dial in the 300 between them.
                float wings = W - 2 * M - 300 * K;
                if (landscape && wings >= 2 * 380 * K)
                {
                    Band = true;
                    headerW = Math.Min(540 * K, wings / 2);
                    chartW = Math.Min(560 * K, wings - headerW);
                }

                Header = new RectangleF(M, M, headerW, 132 * K);
                BadgeW = Math.Min(250 * K, W - 2 * M);
                BadgeX = W - M - BadgeW;
                // (2.40.0) Taller for the ΔΑΚ under the speed (132 and 118 until 2.39), and for the whole race under it in the long events.
                if (landscape && chartW >= 300 * K)
                {
                    Chart = new RectangleF(W - M - chartW, M, chartW, (longEvent ? 176 : 158) * K);
                }
                else
                {
                    // Narrow or portrait images: the chart under the header and its phase.
                    Band = false;
                    Chart = new RectangleF(M, Header.Bottom + 42 * K, Math.Min(headerW, W - 2 * M), (longEvent ? 162 : 144) * K);
                }

                if (Band)
                {
                    DialX = (Header.Right + Chart.Left) / 2;
                    DialS = 232 * K;
                    DialY = M + 92 * K;
                    PodBottom = M + 186 * K;
                }

                BadgeY = Chart.Bottom + 10 * K;
            }
        }

        /// <summary>
        /// The technical view can be drawn on an image of this size (else the race board and the velocity chart are shown):
        /// a race with the start signal, an image of at least 320 × 180.
        /// </summary>
        public static bool CanPaint(Size size, SwimReel reel)
        {
            return reel != null && size.Width >= 320 && size.Height >= 180;
        }

        /// <summary>
        /// (2.48.0) The smallest scale of the band (a landscape image of 640 × 360): a smaller image (the video in half a screen, a screen at
        /// 125 %, the video of a package made from it, which keeps the proportions of the screen) is drawn at this size and scaled down, so
        /// that the graphics are the same at every size. Until 2.47.0 it had the layout of the narrow images (the header and the chart,
        /// without the dial of the ΔΑΚ and the band at the bottom).
        /// </summary>
        private const float BandMinK = 0.5f;

        /// <summary>
        /// (2.48.0) The scale of a landscape image smaller than the smallest of the band (BandMinK), 1 when it is drawn at its own size
        /// (bigger images, portrait images).
        /// </summary>
        public static float Shrink(Size size)
        {
            if (size.Width <= 0 || size.Height <= 0 || size.Width < 1.2f * size.Height)
                return 1f;

            float k = Math.Min(size.Width / 1280f, size.Height / 720f);
            return k < BandMinK ? k / BandMinK : 1f;
        }

        /// <summary>
        /// (2.48.0) paint at the size of the image, or (a small landscape image) at the smallest size of the band and scaled down to it:
        /// the athlete label follows, its points in the units of the bigger drawing.
        /// </summary>
        private static void Scaled(Graphics g, Size size, SwimReelScene s, Action<Graphics, Size, SwimReelScene> paint)
        {
            float shrink = Shrink(size);
            if (shrink >= 1f)
            {
                paint(g, size, s);
                return;
            }

            Size big = new Size((int)Math.Round(size.Width / shrink), (int)Math.Round(size.Height / shrink));
            Func<PointF, PointF> from = s.FromImage;
            GraphicsState state = g.Save();
            try
            {
                g.ScaleTransform(shrink, shrink);
                if (from != null)
                {
                    s.FromImage = p =>
                    {
                        PointF q = from(p);
                        return new PointF(q.X / shrink, q.Y / shrink);
                    };
                }

                paint(g, big, s);
            }
            finally
            {
                s.FromImage = from;
                g.Restore(state);
            }
        }

        public static void Paint(Graphics g, Size size, SwimReelScene s)
        {
            if (s == null || s.Race == null || s.Computed == null || !CanPaint(size, s.Reel))
                return;

            Scaled(g, size, s, PaintAt);
        }

        private static void PaintAt(Graphics g, Size size, SwimReelScene s)
        {
            // (2.9.4) The boards stay whole over the swimmer (the analyst's choice: they go with the boxes «Στο βίντεο» or V; the HUD
            // keeps the swimmer in front): Layout.Swimmer stays empty, so nothing fades.
            Layout layout = new Layout(size, LongEvent(s.Race));

            // (2.44.0) At the start of the video the graphics come on as the dials of a car (after it, all of them).
            Ignition ig = Ignition.At(s.Intro, layout.K);
            if (s.FromImage != null && s.Label)
                DrawLabel(g, s, layout, ig.Fade(1.3));
            if (layout.Band)
                DrawBand(g, s, layout, ig);
            DrawHeader(g, s, layout, ig);
            DrawChart(g, s, layout, ig);
            DrawBadges(g, s, layout, ig);

            // (2.45.0) With the band at the top, the board of the final and the Δ as one band at the bottom; else the two boards.
            // (2.48.1) After the finish they stay to the end of the video (no summary card any more).
            if (layout.Band)
            {
                DrawDock(g, s, layout, ig);
            }
            else
            {
                Part(g, new RectangleF(0, 0, layout.W, layout.H), ig.Fade(1.3), 0, layer =>
                {
                    RectangleF board = DrawFinalsBoard(layer, s, layout);
                    DrawDeltaCard(layer, s, layout, board);
                });
            }
        }

        /// <summary>The board of the final at the finish (the athlete among its swimmers), null without a final or a finish time.</summary>
        private static List<SwimFinalsBoardRow> FinishBoard(SwimReelScene s)
        {
            if (s.Final == null || !s.Reel.Finish.HasValue)
                return null;

            SwimRow finish = s.Computed.Rows.FirstOrDefault(r => r.D >= s.Race.Distance && r.T.HasValue);
            if (finish == null || !s.Final.Swimmers.Any(sw => sw.TimeAt(finish.D).HasValue))
                return null;

            return SwimFinalsCompare.Board(s.Final, finish.D, finish.T.Value, s.BoardName);
        }

        #region Helpers
        private static Font F(float pt, float k, bool display = false, FontStyle style = FontStyle.Regular)
        {
            float size = (float)(Math.Round(pt * k * 4) / 4);
            size = Math.Max(4f, size);
            return display ? SwimTheme.Display(size) : SwimTheme.Ui(size, style);
        }

        private static void Text(Graphics g, string text, Font font, Color color, float x, float y,
            StringAlignment horizontal = StringAlignment.Near, StringAlignment vertical = StringAlignment.Near)
        {
            if (string.IsNullOrEmpty(text))
                return;

            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip) { Alignment = horizontal, LineAlignment = vertical })
                g.DrawString(text, font, brush, new PointF(x, y), format);
        }

        /// <summary>Text in a width, shortened with … if needed, centred vertically in the rectangle.</summary>
        private static void TextIn(Graphics g, string text, Font font, Color color, RectangleF r, StringAlignment horizontal = StringAlignment.Near)
        {
            if (string.IsNullOrEmpty(text) || r.Width < 4)
                return;

            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap) { Alignment = horizontal, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(text, font, brush, r, format);
        }

        [ThreadStatic]
        private static StringFormat measureFormat;

        private static float Width(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text))
                return 0;

            if (measureFormat == null)
            {
                using (StringFormat typographic = StringFormat.GenericTypographic)
                    measureFormat = new StringFormat(typographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
            }

            return g.MeasureString(text, font, PointF.Empty, measureFormat).Width;
        }

        private static Color Fade(Color c, float a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(c.A * a))), c.R, c.G, c.B);
        }

        /// <summary>A glass panel of the HUD (2.9.0): see-through navy, a thin cyan border, scan lines, corner brackets in the accent.</summary>
        private static void Card(Graphics g, RectangleF r, Color accent, float k, float alpha = 1f)
        {
            if (r.Width < 2 || r.Height < 2)
                return;

            SwimTheme.HudPanel(g, r, accent, alpha);
        }

        /// <summary>The Δ of a checkpoint: green (faster) or red (slower), its edge glowing.</summary>
        private static void DeltaPill(Graphics g, RectangleF r, bool faster, float k)
        {
            Color tone = faster ? SwimTheme.Green : SwimTheme.Red;
            using (GraphicsPath path = SwimTheme.Rounded(r, 5 * k))
            using (SolidBrush fill = new SolidBrush(faster ? SwimFinalsPainter.FasterColor : SwimFinalsPainter.SlowerColor))
            using (Pen glow = new Pen(Color.FromArgb(70, tone), Math.Max(2f, 3f * k)))
            using (Pen edge = new Pen(tone, Math.Max(1f, k)))
            {
                g.FillPath(fill, path);
                g.DrawPath(glow, path);
                g.DrawPath(edge, path);
            }
        }

        /// <summary>The thin figures of the big values of the HUD (2.9.0).</summary>
        private static Font FL(float pt, float k)
        {
            float size = (float)(Math.Round(pt * k * 4) / 4);
            return SwimTheme.DisplayLight(Math.Max(4f, size));
        }

        /// <summary>A value of the HUD: glowing figures from a point (their right end at x when far).</summary>
        private static void Glow(Graphics g, string text, Font font, Color color, float x, float y, bool far = false, float strength = 1f, Color? glow = null)
        {
            if (string.IsNullOrEmpty(text))
                return;

            if (far)
                x -= g.MeasureString(text, font).Width;
            SwimTheme.GlowText(g, text, font, color, glow ?? SwimTheme.Accent, new PointF(x, y), strength);
        }

        /// <summary>Spaced capitals of the HUD from a point (their right end at x when far); returns their width.</summary>
        private static float Caps(Graphics g, string text, Font font, Color color, float x, float y, bool far = false, float tracking = 0.12f)
        {
            if (string.IsNullOrEmpty(text))
                return 0;

            float w = SwimTheme.TrackedWidth(g, text, font, tracking);
            using (SolidBrush brush = new SolidBrush(color))
                SwimTheme.Tracked(g, text, font, brush, far ? x - w : x, y, tracking);
            return w;
        }

        /// <summary>Top of the scale of the distance per cycle: 2.4 m, more for the long cycles of freestyle and backstroke.</summary>
        private static double DpsScale(IEnumerable<double> values)
        {
            double max = values.DefaultIfEmpty(0).Max();
            return Math.Max(2.4, Math.Ceiling(max * 1.05 * 10) / 10);
        }

        private static Color Tone(SwimReelTone tone)
        {
            switch (tone)
            {
                case SwimReelTone.Amber: return SwimTheme.Amber;
                case SwimReelTone.Green: return SwimTheme.Green;
                default: return SwimTheme.Accent;
            }
        }

        private static string UnitCaps(SwimRace race)
        {
            return race.IsYards ? "YD" : "M";
        }

        private static string Unit(SwimRace race)
        {
            return race.IsYards ? "yd" : "m";
        }

        /// <summary>Name, event and lane in upper case: "ΒΛΑΧΟΥ ΑΝΝΑ  ·  50 M ΠΕΤΑΛΟΥΔΑ  ·  ΔΙΑΔΡΟΜΟΣ 8".</summary>
        private static string Title(SwimRace race, bool athleteFirst)
        {
            string name = string.IsNullOrWhiteSpace(race.Athlete) ? "" : SwimAthleteList.Normalize(race.Athlete);
            string ev = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}", race.DistanceLabel, UnitCaps(race), SwimAthleteList.Normalize(SwimPresets.StyleName(race.Style)));
            string lane = race.Lane > 0 ? SwimLang.T("ΔΙΑΔΡΟΜΟΣ ") + race.Lane.ToString(CultureInfo.InvariantCulture) : "";
            List<string> parts = athleteFirst ? new List<string> { name, ev, lane } : new List<string> { ev, name, lane };
            return string.Join("  ·  ", parts.Where(p => p.Length > 0));
        }
        #endregion

        #region Header
        private static void DrawHeader(Graphics g, SwimReelScene s, Layout L, Ignition ig)
        {
            // The header and the phase under it (2.9.0: they faded over the swimmer; 2.9.4: whole, Layout.Swimmer empty).
            RectangleF r = L.Header;
            RectangleF place = RectangleF.FromLTRB(r.Left, r.Top, r.Right, r.Bottom + 34 * L.K);
            SwimHud.Layer(g, place, SwimHud.Fade(place, L.Swimmer), layer => DrawHeaderOn(layer, s, L, ig));
        }

        private static void DrawHeaderOn(Graphics g, SwimReelScene s, Layout L, Ignition ig)
        {
            float k = L.K;
            double t = s.Time;
            SwimReel reel = s.Reel;
            RectangleF r = L.Header;
            // (2.44.0) In the band its glass is the band's.
            if (!L.Band)
                Card(g, r, SwimTheme.Accent, k);

            // Last checkpoint passed on the right, name and event on the left (HUD: spaced capitals, thin glowing figures).
            Font caption = F(9f, k, false, FontStyle.Bold);
            SwimRow last = s.Computed.Rows.Where(row => row.PassedAt(t)).OrderBy(row => row.OnVideo).LastOrDefault();
            float titleRight = r.Right - 14 * k;
            if (last != null)
            {
                bool finished = last.D >= s.Race.Distance;
                // (2.49.0) In a pool in yards the «15» of a length at the 15 m mark: «16.4 YD», «41.4 YD».
                string label = finished ? SwimLang.T("ΤΕΛΙΚΟΣ") : s.Race.DLabel(last.D) + " " + UnitCaps(s.Race);
                float labelWidth = SwimTheme.TrackedWidth(g, SwimLang.Upper(label), caption, 0.12f);
                titleRight -= labelWidth + 14 * k;
                float cp = ig.Fade(0.95);
                Part(g, RectangleF.FromLTRB(r.Left + r.Width * 0.4f, r.Top, r.Right, r.Top + 78 * k), cp, ig.Rise(cp), layer =>
                {
                    Caps(layer, SwimLang.Upper(label), caption, SwimTheme.AccentLight, r.Right - 14 * k, r.Top + 9 * k, true);
                    Glow(layer, SwimReference.FormatTime(last.T.Value), FL(19f, k), SwimTheme.Text, r.Right - 12 * k, r.Top + 25 * k, true, 0.8f);

                    // The Δ with the reference at that checkpoint, under its time.
                    if (s.Delta && last.Delta.HasValue && s.Computed.Reference != null)
                    {
                        string delta = SwimReference.FormatDelta(last.Delta.Value);
                        Font deltaFont = F(10f, k, true);
                        float dw = Width(layer, delta, deltaFont) + 14 * k;
                        RectangleF deltaPill = new RectangleF(r.Right - 12 * k - dw, r.Top + 54 * k, dw, 20 * k);
                        DeltaPill(layer, deltaPill, last.Delta.Value <= 0, k);
                        Text(layer, delta, deltaFont, Color.White, deltaPill.Left + dw / 2, deltaPill.Top + deltaPill.Height / 2, StringAlignment.Center, StringAlignment.Center);
                        Font vsFont = F(7.5f, k, false, FontStyle.Bold);
                        float vsLeft = r.Left + Math.Min(r.Width * 0.52f, 280 * k);
                        TextIn(layer, SwimLang.T("Δ vs ") + ReferenceShort(s.Computed.Reference), vsFont, SwimTheme.Dim,
                            new RectangleF(vsLeft, deltaPill.Top, Math.Max(10, deltaPill.Left - 6 * k - vsLeft), deltaPill.Height), StringAlignment.Far);
                    }
                });
            }

            float titleIn = ig.Fade(0.8);
            Part(g, new RectangleF(r.Left, r.Top, Math.Max(10, titleRight - r.Left), 26 * k), titleIn, ig.Rise(titleIn), layer =>
                SwimTheme.CapsIn(layer, Title(s.Race, true), caption, SwimTheme.AccentLight,
                    new RectangleF(r.Left + 16 * k, r.Top + 6 * k, Math.Max(10, titleRight - r.Left - 16 * k), 18 * k)));

            // At the frame of the finish and after it the final time (the official one when typed), before it the time of the frame.
            double final = reel.FinalTime ?? reel.Finish ?? double.PositiveInfinity;
            double clock = reel.Finish.HasValue && t >= reel.Finish.Value - reel.FrameSlack - 1e-6 ? final : Math.Min(Math.Max(0, t), final);
            float clockIn = ig.Fade(0.9);
            Part(g, new RectangleF(r.Left, r.Top + 14 * k, r.Width * 0.62f, 64 * k), clockIn, ig.Rise(clockIn), layer =>
                Glow(layer, SwimReference.FormatTime(clock), FL(36f, k), SwimTheme.Text, r.Left + 12 * k, r.Top + 18 * k));

            // Strokes of the length, tempo and distance of the last cycle, speed (2.31.0: in the water, also under it after the start and the
            // turns, with ≈; before, only after the breakout).
            // (2.34.0) In the clean swimming the rate, the cycle length and the speed of the segment as the analysis and the PDF have them
            // (no ≈: the video never shows another number than the report; speed = rate × length ÷ 60 on the card). Elsewhere (the first
            // 15 m, after a turn, the last 5 m: the report has no rate or stroke length there) those of the last cycle and the speed of
            // the curve, with ≈.
            SwimReelCycle cycle = t >= 0 ? reel.LastCycle(t) : null;
            SwimReelClean clean = t >= 0 ? reel.CleanAt(t) : null;
            bool inWater = reel.InWater(t);
            bool underwater = inWater && reel.Underwater(t);
            bool measured = false;
            double speed = inWater ? reel.ShownSpeed(t, out measured) : 0;
            string[] captions = { SwimLang.T("ΧΕΡΙΕΣ"), SwimLang.T("ΣΥΧΝΟΤΗΤΑ"), SwimLang.T("ΑΠΟΣΤ./ΚΥΚΛΟ"), SwimLang.T("ΤΑΧΥΤΗΤΑ") };
            string[] values =
            {
                (t >= 0 ? reel.StrokesInLength(t) : 0).ToString(CultureInfo.InvariantCulture),
                clean != null ? clean.Rate.ToString("0.0", CultureInfo.InvariantCulture)
                    : cycle != null && cycle.ShownTempo > 0 ? "≈" + (60.0 / cycle.ShownTempo).ToString("0.0", CultureInfo.InvariantCulture) : "–",
                clean != null ? clean.Length.ToString("0.00", CultureInfo.InvariantCulture)
                    : cycle != null && reel.HasModel ? "≈" + cycle.ShownDps.ToString("0.00", CultureInfo.InvariantCulture) : "–",
                inWater ? (measured ? "" : "≈") + speed.ToString("0.00", CultureInfo.InvariantCulture) : "–"
            };
            string[] units = { "", SwimLang.T("κ/λ"), "m", "m/s" };
            Color[] colors = { SwimTheme.Text, SwimTheme.Accent, SwimTheme.Amber, SwimTheme.Green };

            float gap = 8 * k;
            float cw = (r.Width - 32 * k - 3 * gap) / 4;
            float cy = r.Top + 80 * k, ch = 42 * k;
            Font chipCaption = F(7.25f, k, false, FontStyle.Bold);
            Font chipValue = FL(15f, k);
            Font chipUnit = F(7.25f, k);
            for (int index = 0; index < 4; index++)
            {
                int i = index;
                RectangleF chip = new RectangleF(r.Left + 16 * k + i * (cw + gap), cy, cw, ch);
                float chipIn = ig.Fade(1.0 + 0.07 * i);
                Part(g, chip, chipIn, ig.Rise(chipIn), layer => DrawChip(layer, L, chip, i, captions, values, units, colors, underwater, chipCaption, chipValue, chipUnit));
            }

            // Phase of the race under the card.
            string phase = reel.PhaseAt(t);
            string phaseText = SwimLang.Upper(SwimLang.T(phase));
            Font phaseFont = F(9f, k, false, FontStyle.Bold);
            Color dot = phase == "ΥΠΟΒΡΥΧΙΑ" ? SwimTheme.Green : (phase == "ΤΕΡΜΑΤΙΣΜΟΣ" || phase == "ΣΤΡΟΦΗ" || phase == "ΑΛΛΑΓΗ" ? SwimTheme.Amber : SwimTheme.Accent);
            RectangleF pill = new RectangleF(r.Left, r.Bottom + 8 * k, SwimTheme.TrackedWidth(g, phaseText, phaseFont, 0.12f) + 36 * k, 24 * k);
            float phaseIn = ig.Fade(1.25);
            Part(g, pill, phaseIn, ig.Rise(phaseIn), layer =>
            {
                SwimTheme.HudChip(layer, pill, dot, 1f, 7 * k, 215);
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(70, dot)))
                    layer.FillEllipse(halo, pill.Left + 8 * k, pill.Top + 6 * k, 12 * k, 12 * k);
                using (SolidBrush brush = new SolidBrush(dot))
                    layer.FillEllipse(brush, pill.Left + 10 * k, pill.Top + 8 * k, 8 * k, 8 * k);
                Caps(layer, phaseText, phaseFont, SwimTheme.Text, pill.Left + 25 * k, pill.Top + (pill.Height - phaseFont.GetHeight(layer)) / 2);
            });
        }

        /// <summary>One of the four values of the header (strokes, rate, distance per cycle, speed).</summary>
        private static void DrawChip(Graphics g, Layout L, RectangleF chip, int i, string[] captions, string[] values, string[] units,
            Color[] colors, bool underwater, Font chipCaption, Font chipValue, Font chipUnit)
        {
            float k = L.K;
            {
                SwimTheme.HudChip(g, chip, i == 0 ? SwimTheme.Accent : colors[i], 1f, 5 * k, 150);
                TextIn(g, captions[i], chipCaption, SwimTheme.Dim, new RectangleF(chip.Left + 8 * k, chip.Top + 3 * k, chip.Width - 10 * k, 14 * k));
                if (i == 3 && underwater)
                {
                    // (2.31.0) Under the water: «υποβρ.» with a green dot on the right of the caption, where it fits.
                    string mark = SwimLang.T("υποβρ.");
                    Font markFont = F(6.75f, k, false, FontStyle.Bold);
                    float mw = Width(g, mark, markFont);
                    float right = chip.Right - 6 * k;
                    float dotX = right - mw - 10 * k;
                    if (dotX > chip.Left + 8 * k + Width(g, captions[i], chipCaption) + 6 * k)
                    {
                        TextIn(g, mark, markFont, SwimTheme.Green, new RectangleF(right - mw - 4 * k, chip.Top + 3 * k, mw + 4 * k, 14 * k), StringAlignment.Far);
                        using (SolidBrush b = new SolidBrush(SwimTheme.Green))
                            g.FillEllipse(b, dotX, chip.Top + 7 * k, 6 * k, 6 * k);
                    }
                }

                Glow(g, values[i], chipValue, colors[i], chip.Left + 6 * k, chip.Top + 14 * k, false, 0.6f, i == 0 ? SwimTheme.Accent : colors[i]);
                if (units[i].Length > 0 && values[i] != "–")
                {
                    float vw = Width(g, values[i], chipValue);
                    if (chip.Left + 9 * k + vw + Width(g, units[i], chipUnit) < chip.Right - 4 * k)
                        Text(g, units[i], chipUnit, SwimTheme.Dim, chip.Left + 10 * k + vw, chip.Top + 23 * k);
                }
            }
        }
        #endregion

        #region Chart of the speed of the race
        private static void DrawChart(Graphics g, SwimReelScene s, Layout L, Ignition ig)
        {
            if (!s.Reel.HasModel)
                return;

            // (2.9.0: it faded over the swimmer; 2.9.4: whole, Layout.Swimmer empty.) (2.44.0) At the ignition it comes in.
            float a = ig.Fade(0.85);
            Part(g, L.Chart, a, ig.Rise(a), part =>
                SwimHud.Layer(part, L.Chart, SwimHud.Fade(L.Chart, L.Swimmer), layer => DrawChartOn(layer, s, L)));
        }

        /// <summary>
        /// (2.31.0) The whole race, from the start to the finish (before: the cycles of the current length). Above, the speed of the curve
        /// through the checkpoints up to now, the one of the card, also under the water after the start and each turn (the green bands),
        /// broken at each wall, and the average speed of each segment passed in white, as the PDF; where the swimmer is, with its speed.
        /// After the finish the whole race. (2.40.0, the analyst's request) Below, instead of the distance of each cycle, the ΔΑΚ of each
        /// 50 at the middle of its window (+15 to the wall), as the PDF: blue better than the mean of the 50s up to there, orange worse,
        /// the mean dashed; in the 50 the swimmer is in, its ΔΑΚ up to now (≈, from 10 of its window on). The long events (over
        /// WindowSpan: the 400, the 800, the 1500) show WindowSpan of the race at a time, moving with the swimmer (he stays at WindowLead
        /// of the width), with the whole race under it and the part shown; the whole race after the finish.
        /// </summary>
        private static void DrawChartOn(Graphics g, SwimReelScene s, Layout L)
        {
            float k = L.K;
            double t = s.Time;
            SwimReel reel = s.Reel;
            RectangleF r = L.Chart;
            // (2.44.0) In the band its glass is the band's.
            if (!L.Band)
                Card(g, r, athlete, k);
            bool finished = reel.Finish.HasValue && t >= reel.Finish.Value - reel.FrameSlack - 1e-6;
            double total = s.Race.Distance;
            if (total <= 0)
                return;

            bool showSwimmer = t >= 0 && !finished;
            double now = showSwimmer ? reel.DistanceAt(t) : 0;
            bool longEvent = LongEvent(s.Race);
            double x0 = 0, x1 = total;
            if (longEvent && !finished)
            {
                x0 = Math.Max(0, Math.Min(total - WindowSpan, now - WindowLead * WindowSpan));
                x1 = x0 + WindowSpan;
            }

            bool window = x1 - x0 < total - 1e-6;
            List<SwimBlock> blocks = s.Computed.Blocks.Where(b => b.Dak.HasValue && b.To <= total).OrderBy(b => b.From).ToList();
            bool dak = blocks.Count > 0;

            // Title (the part of the race shown, in the long events) and legend (where it does not reach the title).
            Font titleFont = F(8.25f, k, false, FontStyle.Bold);
            string title = window
                ? string.Format(CultureInfo.InvariantCulture, "{0:0} → {1:0} {2}", Math.Floor(x0), Math.Floor(x0) + WindowSpan, UnitCaps(s.Race))
                : SwimLang.Upper(SwimLang.T("ΕΚΚΙΝΗΣΗ → ΤΕΡΜΑΤΙΣΜΟΣ"));
            float titleRight = r.Left + 16 * k + Caps(g, title, titleFont, SwimTheme.AccentLight, r.Left + 16 * k, r.Top + 8 * k);
            Font legend = F(7.25f, k);
            string speedLegend = SwimLang.T("ταχύτητα m/s"), averageLegend = SwimLang.T("μέση τμήματος"), dakLegend = SwimLang.T("ΔΑΚ (↓ καλύτερα)");
            float dakX = r.Right - 14 * k - (dak ? Width(g, dakLegend, legend) : 0);
            float averageX = (dak ? dakX - 26 * k : r.Right - 14 * k) - Width(g, averageLegend, legend);
            float speedX = averageX - 28 * k - Width(g, speedLegend, legend);
            if (speedX - 14 * k <= titleRight + 10 * k && dak)
            {
                // (2.44.0) The narrower chart of the band: the ΔΑΚ shorter.
                dakLegend = SwimLang.T("ΔΑΚ ↓");
                dakX = r.Right - 14 * k - Width(g, dakLegend, legend);
                averageX = dakX - 26 * k - Width(g, averageLegend, legend);
                speedX = averageX - 28 * k - Width(g, speedLegend, legend);
            }

            if (speedX - 14 * k > titleRight + 10 * k)
            {
                if (dak)
                {
                    Text(g, dakLegend, legend, SwimTheme.Amber, dakX, r.Top + 9 * k);
                    using (SolidBrush b = new SolidBrush(SwimTheme.Amber))
                        g.FillEllipse(b, dakX - 12 * k, r.Top + 12 * k, 8 * k, 8 * k);
                }

                Text(g, averageLegend, legend, segmentAverage, averageX, r.Top + 9 * k);
                using (SolidBrush b = new SolidBrush(segmentAverage))
                    g.FillRectangle(b, averageX - 15 * k, r.Top + 14.5f * k, 11 * k, 2.5f * k);
                Text(g, speedLegend, legend, SwimTheme.Accent, speedX, r.Top + 9 * k);
                using (SolidBrush b = new SolidBrush(SwimTheme.Accent))
                    g.FillEllipse(b, speedX - 12 * k, r.Top + 12 * k, 8 * k, 8 * k);
            }

            // The speed above, the ΔΑΚ below; under them the distances and, in the long events, the whole race.
            RectangleF plot = new RectangleF(r.Left + 40 * k, r.Top + 30 * k, r.Width - 40 * k - 16 * k, r.Height - 30 * k - (longEvent ? 40 : 22) * k);
            if (plot.Width < 40 || plot.Height < 30)
                return;

            float gap = dak ? 7 * k : 0;
            float speedH = dak ? (plot.Height - gap) * 0.6f : plot.Height;
            RectangleF speedBand = new RectangleF(plot.Left, plot.Top, plot.Width, speedH);
            RectangleF dakBand = dak ? new RectangleF(plot.Left, speedBand.Bottom + gap, plot.Width, plot.Bottom - speedBand.Bottom - gap) : RectangleF.Empty;
            double span = x1 - x0;
            Func<double, float> X = d => plot.Left + (float)((d - x0) / span * plot.Width);
            Func<double, bool> inView = d => d >= x0 - 1e-6 && d <= x1 + 1e-6;

            // One scale for the whole race, so that it does not move during the video: the line and the averages of the segments (an even
            // number of tenths, the middle line on a tenth); the ΔΑΚ from its 50s (halves).
            List<double> values = reel.Samples.Select(p => p.Speed)
                .Concat(s.Computed.Rows.Where(row => row.Vel.HasValue).Select(row => row.Vel.Value))
                .Where(v => v > 0.3 && v < 3.6).ToList();
            double vmin = values.Count > 0 ? Math.Floor((values.Min() - 0.05) * 10) / 10 : 1.4;
            double vmax = values.Count > 0 ? Math.Ceiling((values.Max() + 0.05) * 10) / 10 : 2.2;
            if (vmax - vmin < 0.4)
            {
                double mid = 0.5 * (vmax + vmin);
                vmin = Math.Floor((mid - 0.2) * 10 + 1e-6) / 10;
                vmax = vmin + 0.4;
            }

            if ((int)Math.Round((vmax - vmin) * 10) % 2 == 1)
                vmax += 0.1;

            Func<double, float> Y = v => speedBand.Top + (float)((vmax - Math.Max(vmin, Math.Min(vmax, v))) / (vmax - vmin) * speedBand.Height);
            double dmin = 0, dmax = 1;
            if (dak)
            {
                double lo = blocks.Min(b => b.Dak.Value), hi = blocks.Max(b => b.Dak.Value);
                dmin = Math.Floor((lo - 0.15) * 2) / 2;
                dmax = Math.Ceiling((hi + 0.15) * 2) / 2;
                if (dmax - dmin < 1)
                {
                    double mid = 0.5 * (dmin + dmax);
                    dmin = Math.Floor((mid - 0.5) * 2) / 2;
                    dmax = dmin + 1;
                }
            }

            float dakTop = dakBand.Top + 11 * k, dakSpan = Math.Max(4 * k, dakBand.Height - 15 * k);
            Func<double, float> YD = v => dakTop + (float)((dmax - Math.Max(dmin, Math.Min(dmax, v))) / (dmax - dmin) * dakSpan);
            Font axis = F(6.75f, k);
            using (Pen grid = new Pen(Color.FromArgb(38, SwimTheme.Accent), Math.Max(1f, 0.8f * k)))
            {
                foreach (double v in new[] { vmin, 0.5 * (vmin + vmax), vmax })
                {
                    g.DrawLine(grid, plot.Left, Y(v), plot.Right, Y(v));
                    Text(g, v.ToString("0.0", CultureInfo.InvariantCulture), axis, SwimTheme.Faint, plot.Left - 6 * k, Y(v), StringAlignment.Far, StringAlignment.Center);
                }
            }

            // Where the swimmer is: its tag under the chart, over the distances (they give way to it).
            float xs = X(now);
            string tagText = now.ToString("0.0", CultureInfo.InvariantCulture) + " " + Unit(s.Race);
            Font tagFont = F(7.5f, k, false, FontStyle.Bold);
            float tagW = Width(g, tagText, tagFont) + 12 * k;
            float tagX = Math.Max(plot.Left + tagW / 2, Math.Min(plot.Right - tagW / 2, xs));
            RectangleF tag = showSwimmer ? new RectangleF(tagX - tagW / 2, plot.Bottom + 2 * k, tagW, 16 * k) : RectangleF.Empty;
            List<RectangleF> taken = new List<RectangleF>();

            List<SwimRow> rows = s.Computed.Rows.Where(row => row.D > 0 && row.D <= total).OrderBy(row => row.D).ToList();
            List<SwimRow> steps = rows.Where(row => row.Vel.HasValue && row.D > row.PrevD && row.PassedAt(t) && reel.Pos(row.D) > x0 && reel.Pos(row.PrevD) < x1).ToList();
            Font small = F(6.75f, k, false, FontStyle.Bold);
            float smallH = small.GetHeight(g);
            GraphicsState clipState = g.Save();
            g.SetClip(new RectangleF(plot.Left, plot.Top - 2 * k, plot.Width, plot.Height + 4 * k), CombineMode.Intersect);
            try
            {
                // The underwater parts (after the start from the entry, after a turn from the wall, to the breakout): green, growing with the
                // swimmer while he is under the water.
                string underwaterText = SwimLang.T("ΥΠΟΒΡΥΧΙΑ");
                using (SolidBrush band = new SolidBrush(Color.FromArgb(36, SwimTheme.Green)))
                {
                    foreach (SwimReelSpan sp in reel.UnderwaterSpans)
                    {
                        if (!finished && t < sp.From)
                            continue;

                        double right = finished || t >= sp.To ? sp.ToDistance : Math.Max(sp.FromDistance, Math.Min(sp.ToDistance, now));
                        float xa = Math.Max(plot.Left, X(sp.FromDistance)), xb = Math.Min(plot.Right, X(right));
                        if (xb - xa < 0.5f)
                            continue;

                        g.FillRectangle(band, xa, speedBand.Top, xb - xa, speedBand.Height);
                        float lw = Width(g, underwaterText, small);
                        RectangleF box = new RectangleF(xa + 4 * k, speedBand.Bottom - 3 * k - smallH, lw + 2 * k, smallH);
                        if (xb - xa > lw + 8 * k && !taken.Any(o => o.IntersectsWith(box)))
                            Text(g, underwaterText, small, SwimTheme.Green, box.Left + box.Width / 2, box.Top, StringAlignment.Center);
                    }
                }

                // (2.40.0) The windows of the ΔΑΚ (+15 to the wall of each length), as far as the swimmer has come: a faint amber floor.
                if (dak)
                {
                    using (SolidBrush floor = new SolidBrush(Color.FromArgb(14, SwimTheme.Amber)))
                    using (Pen edge = new Pen(Color.FromArgb(110, SwimTheme.Amber), Math.Max(1f, 1.2f * k)))
                    {
                        foreach (SwimBlock b in blocks)
                        {
                            for (int w = b.From; w < b.To; w += reel.Pool)
                            {
                                double a = w + reel.Mark15, e = Math.Min(w + reel.Pool, b.To);
                                double right = finished ? e : Math.Min(e, now);
                                if (e <= a || right <= a || e < x0 || a > x1)
                                    continue;

                                float xa = Math.Max(plot.Left, X(a)), xb = Math.Min(plot.Right, X(right));
                                if (xb - xa < 0.5f)
                                    continue;

                                g.FillRectangle(floor, xa, dakBand.Top, xb - xa, dakBand.Height);
                                g.DrawLine(edge, xa, dakBand.Bottom - 0.5f * k, xb, dakBand.Bottom - 0.5f * k);
                            }
                        }
                    }
                }

                // The checkpoints: a dashed line over the speed (amber once passed; none where they are too close), each wall a white line
                // over the speed and the ΔΑΚ with «ΣΤΡΟΦΗ» on its left where it fits.
                // (2.49.0) Each checkpoint at its place in the pool (in yards the «15» at the 15 m mark, 16.4 yd).
                List<SwimRow> shownRows = rows.Where(row => row.D < total && inView(reel.Pos(row.D))).ToList();
                bool dense = shownRows.Count > 0 && plot.Width / shownRows.Count < 7 * k;
                // (2.47.0) The walls of the exchanges of a relay: «ΑΛΛΑΓΗ», not «ΣΤΡΟΦΗ».
                string turnText = SwimLang.Upper(SwimLang.T("ΣΤΡΟΦΗ")), exchangeText = SwimLang.Upper(SwimLang.T("ΑΛΛΑΓΗ"));
                float turnW = SwimTheme.TrackedWidth(g, turnText, small, 0.1f), exchangeW = SwimTheme.TrackedWidth(g, exchangeText, small, 0.1f);
                float lastTurn = plot.Left;
                using (Pen passed = new Pen(Color.FromArgb(220, SwimTheme.Amber), Math.Max(1f, 0.9f * k)) { DashStyle = DashStyle.Dash })
                using (Pen coming = new Pen(Color.FromArgb(150, SwimTheme.Faint), Math.Max(1f, 0.9f * k)) { DashStyle = DashStyle.Dash })
                using (Pen wallPassed = new Pen(Color.FromArgb(225, SwimTheme.Text), Math.Max(1f, 1.4f * k)))
                using (Pen wallComing = new Pen(Color.FromArgb(150, SwimTheme.Faint), Math.Max(1f, 1.4f * k)))
                {
                    foreach (SwimRow row in shownRows)
                    {
                        bool wall = row.D % reel.Pool == 0;
                        bool done = row.PassedAt(t);
                        float x = X(reel.Pos(row.D));
                        if (!wall)
                        {
                            if (!dense)
                                g.DrawLine(done ? passed : coming, x, speedBand.Top, x, speedBand.Bottom);
                            continue;
                        }

                        g.DrawLine(done ? wallPassed : wallComing, x, plot.Top, x, plot.Bottom);
                        bool exchange = reel.IsExchangeWall(row.D);
                        float wallW = exchange ? exchangeW : turnW;
                        RectangleF box = new RectangleF(x - 4 * k - wallW, plot.Top + 2 * k, wallW, smallH);
                        if (box.Left > lastTurn + 4 * k)
                        {
                            Caps(g, exchange ? exchangeText : turnText, small, done ? SwimTheme.Text : SwimTheme.Faint, x - 4 * k, plot.Top + 2 * k, true, 0.1f);
                            taken.Add(box);
                        }

                        lastTurn = x;
                    }
                }

                // The average speed of each segment passed (as the PDF): a white step.
                using (Pen step = new Pen(segmentAverage, Math.Max(1.5f, 2f * k)))
                {
                    foreach (SwimRow row in steps)
                    {
                        float xa = X(reel.Pos(row.PrevD)) + 1.5f * k, xb = X(reel.Pos(row.D)) - 1.5f * k;
                        if (xb > xa)
                            g.DrawLine(step, xa, Y(row.Vel.Value), xb, Y(row.Vel.Value));
                    }
                }

                // The speed of the curve up to now (the whole race after the finish), one line per length.
                List<SwimReelSample> shown = finished ? reel.Samples : reel.Samples.Where(p => p.Time <= t + 1e-6).ToList();
                float width = Math.Max(1.5f, 2.2f * k);
                using (Pen glow = new Pen(Color.FromArgb(60, SwimTheme.Accent), width * 3.2f) { LineJoin = LineJoin.Round })
                using (Pen line = new Pen(SwimTheme.Accent, width) { LineJoin = LineJoin.Round })
                {
                    foreach (IGrouping<int, SwimReelSample> length in shown.GroupBy(p => p.Lap))
                    {
                        PointF[] points = length.Where(p => p.Distance >= x0 - 2 && p.Distance <= x1 + 2).Select(p => new PointF(X(p.Distance), Y(p.Speed))).ToArray();
                        if (points.Length < 2)
                            continue;

                        g.DrawLines(glow, points);
                        g.DrawLines(line, points);
                    }
                }

                // (2.40.0) The ΔΑΚ of each 50 done: a line through them, the mean of them dashed, each with its figure above it.
                if (dak)
                {
                    List<SwimBlock> done = blocks.Where(b => finished || Passed(s, b.To, t)).ToList();
                    double? mean = done.Count >= 2 ? done.Average(b => b.Dak.Value) : (double?)null;
                    if (mean.HasValue)
                    {
                        using (Pen dash = new Pen(Color.FromArgb(115, SwimTheme.Amber), Math.Max(1f, k)) { DashStyle = DashStyle.Dash })
                            g.DrawLine(dash, plot.Left, YD(mean.Value), plot.Right, YD(mean.Value));
                    }

                    PointF[] through = done.Select(b => new PointF(X(DakMiddle(b, reel.Mark15)), YD(b.Dak.Value))).ToArray();
                    if (through.Length >= 2)
                    {
                        using (Pen pen = new Pen(Color.FromArgb(225, SwimTheme.Amber), Math.Max(1.2f, 2f * k)) { LineJoin = LineJoin.Round })
                            g.DrawLines(pen, through);
                    }

                    Font dakFont = F(window ? 7f : (done.Count > 12 ? 6.25f : 6.75f), k, false, FontStyle.Bold);
                    float dakH = dakFont.GetHeight(g);
                    foreach (SwimBlock b in done)
                    {
                        Color c = !mean.HasValue ? SwimTheme.Amber : b.Dak.Value <= mean.Value + 1e-9 ? dakBetter : dakWorse;
                        float x = X(DakMiddle(b, reel.Mark15)), y = YD(b.Dak.Value);
                        using (SolidBrush dot = new SolidBrush(c))
                            g.FillEllipse(dot, x - 4.2f * k, y - 4.2f * k, 8.4f * k, 8.4f * k);
                        using (Pen rim = new Pen(SwimTheme.Back, Math.Max(1f, 1.4f * k)))
                            g.DrawEllipse(rim, x - 4.2f * k, y - 4.2f * k, 8.4f * k, 8.4f * k);
                        string figure = b.Dak.Value.ToString("0.00", CultureInfo.InvariantCulture);
                        float fw = Width(g, figure, dakFont);
                        if (x - fw / 2 >= plot.Left && x + fw / 2 <= plot.Right)
                            Text(g, figure, dakFont, c, x, y - 4 * k - dakH, StringAlignment.Center);
                    }

                    // The ΔΑΚ up to now of the 50 the swimmer is in (≈): a dashed ring on the swimmer's line, its figure in a pill.
                    double live;
                    if (showSwimmer && LiveDak(s, now, t, out live))
                    {
                        float y = YD(live);
                        using (Pen ring = new Pen(SwimTheme.Amber, Math.Max(1f, 1.5f * k)) { DashStyle = DashStyle.Dot })
                            g.DrawEllipse(ring, xs - 4.2f * k, y - 4.2f * k, 8.4f * k, 8.4f * k);
                        string pillText = string.Format(CultureInfo.InvariantCulture, SwimLang.T("ΔΑΚ ≈{0:0.00}"), live);
                        Font liveFont = F(7f, k, false, FontStyle.Bold);
                        float pw = Width(g, pillText, liveFont) + 12 * k, ph = 14 * k;
                        float px = xs + 8 * k + pw <= plot.Right ? xs + 8 * k : xs - 8 * k - pw;
                        RectangleF pill = new RectangleF(px, Math.Max(dakBand.Top, Math.Min(dakBand.Bottom - ph, y - ph / 2)), pw, ph);
                        using (GraphicsPath path = SwimTheme.Rounded(pill, 4 * k))
                        using (SolidBrush fill = new SolidBrush(Color.FromArgb(48, SwimTheme.Amber)))
                        using (Pen rim = new Pen(SwimTheme.Amber, Math.Max(1f, k)))
                        {
                            g.FillPath(fill, path);
                            g.DrawPath(rim, path);
                        }

                        Text(g, pillText, liveFont, SwimTheme.Amber, pill.Left + pill.Width / 2, pill.Top + pill.Height / 2, StringAlignment.Center, StringAlignment.Center);
                    }
                }

                // The part before the window fades out on the left (it goes on there).
                if (window && x0 > 0)
                {
                    RectangleF fade = new RectangleF(plot.Left - 1, plot.Top - 2 * k, 26 * k, plot.Height + 4 * k);
                    using (LinearGradientBrush brush = new LinearGradientBrush(fade, Color.FromArgb(235, SwimTheme.Back), Color.FromArgb(0, SwimTheme.Back), LinearGradientMode.Horizontal))
                        g.FillRectangle(brush, fade);
                }
            }
            finally
            {
                g.Restore(clipState);
            }

            // The figures of the steps, over their line where there is room (under it near the top of the chart).
            Font stepFont = F(6.75f, k, false, FontStyle.Bold);
            float stepH = stepFont.GetHeight(g);
            foreach (SwimRow row in steps)
            {
                float xa = Math.Max(plot.Left, X(reel.Pos(row.PrevD))), xb = Math.Min(plot.Right, X(reel.Pos(row.D)));
                string figure = row.Vel.Value.ToString("0.00", CultureInfo.InvariantCulture);
                float fw = Width(g, figure, stepFont);
                if (xb - xa < fw + 4 * k)
                    continue;

                float y = Y(row.Vel.Value);
                bool above = y - stepH - k >= speedBand.Top;
                RectangleF box = new RectangleF((xa + xb - fw) / 2, above ? y - k - stepH : y + 2 * k, fw, stepH);
                if (taken.Any(o => o.IntersectsWith(box)))
                    continue;

                Text(g, figure, stepFont, segmentAverage, (xa + xb) / 2, box.Top, StringAlignment.Center);
            }

            // The ΔΑΚ beside its band, with the mean of its 50s done under it.
            if (dak)
            {
                Text(g, SwimLang.T("ΔΑΚ"), small, SwimTheme.Amber, plot.Left - 6 * k, dakBand.Top + dakBand.Height / 2, StringAlignment.Far, StringAlignment.Far);
                List<SwimBlock> done = blocks.Where(b => finished || Passed(s, b.To, t)).ToList();
                if (done.Count >= 2)
                    Text(g, string.Format(CultureInfo.InvariantCulture, SwimLang.T("μ.ο. {0:0.00}"), done.Average(b => b.Dak.Value)), F(5.75f, k),
                        Color.FromArgb(215, SwimTheme.Amber), plot.Left - 6 * k, dakBand.Top + dakBand.Height / 2 + k, StringAlignment.Far);
            }

            // The distances under the chart: the start, the finish and the walls first, then the other checkpoints where they fit.
            Font tick = F(6.75f, k, false, FontStyle.Bold);
            List<RectangleF> placed = new List<RectangleF>();
            if (showSwimmer)
                placed.Add(tag);
            Action<string, Font, Color, float> under = (text, font, color, x) =>
            {
                float w = Width(g, text, font);
                RectangleF box = new RectangleF(Math.Max(r.Left + 4 * k, Math.Min(r.Right - 4 * k - w, x - w / 2)), plot.Bottom + 4 * k, w, font.GetHeight(g));
                if (placed.Any(p => box.Left < p.Right + 3 * k && p.Left < box.Right + 3 * k))
                    return;

                placed.Add(box);
                Text(g, text, font, color, box.Left + w / 2, box.Top, StringAlignment.Center);
            };
            if (x0 <= 1e-6)
                under("0", axis, SwimTheme.Faint, plot.Left);
            List<SwimRow> ticks = rows.Where(row => inView(reel.Pos(row.D))).ToList();
            foreach (SwimRow row in ticks.Where(row => row.D >= total || row.D % reel.Pool == 0).Concat(ticks.Where(row => row.D < total && row.D % reel.Pool != 0)))
                under(reel.Label(row.D), tick, row.PassedAt(t) ? SwimTheme.Amber : SwimTheme.Faint, X(reel.Pos(row.D)));

            // (2.40.0) The long events: the whole race under the chart, the part shown and where the swimmer is.
            if (longEvent)
            {
                float oy = r.Bottom - 11 * k, oL = plot.Left + 12 * k, oR = plot.Right - 24 * k;
                Func<double, float> OX = d => oL + (float)(Math.Max(0, Math.Min(total, d)) / total * (oR - oL));
                using (Pen rail = new Pen(Color.FromArgb(115, SwimTheme.Dim), Math.Max(1f, 2f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(rail, oL, oy, oR, oy);
                int every = total / 50 <= 30 ? 50 : 100;
                using (Pen notch = new Pen(Color.FromArgb(140, SwimTheme.Dim), Math.Max(1f, 0.8f * k)))
                {
                    for (int at = every; at < total; at += every)
                        g.DrawLine(notch, OX(at), oy - 3 * k, OX(at), oy + 3 * k);
                }

                RectangleF part = new RectangleF(OX(x0), oy - 5 * k, Math.Max(2 * k, OX(x1) - OX(x0)), 10 * k);
                using (GraphicsPath path = SwimTheme.Rounded(part, 3 * k))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(55, SwimTheme.Accent)))
                using (Pen rim = new Pen(Color.FromArgb(230, SwimTheme.Accent), Math.Max(1f, k)))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(rim, path);
                }

                if (showSwimmer)
                {
                    using (SolidBrush dot = new SolidBrush(SwimTheme.AccentPale))
                        g.FillEllipse(dot, OX(now) - 3.4f * k, oy - 3.4f * k, 6.8f * k, 6.8f * k);
                }

                Text(g, "0", axis, SwimTheme.Faint, oL - 5 * k, oy, StringAlignment.Far, StringAlignment.Center);
                Text(g, total.ToString("0", CultureInfo.InvariantCulture), axis, SwimTheme.Faint, oR + 5 * k, oy, StringAlignment.Near, StringAlignment.Center);
            }

            if (!showSwimmer)
                return;

            // The swimmer: a line down to its distance and, in the water, a dot on the line of the speed with its value (green under the
            // water).
            // (2.34.0) The figure beside the dot is the speed the card shows (in the clean swimming that of the segment, as the PDF).
            bool inWater = reel.InWater(t);
            double speed = inWater ? reel.SpeedAt(t) : 0;
            bool measuredSpeed;
            double shownSpeed = reel.ShownSpeed(t, out measuredSpeed);
            if (!inWater)
                shownSpeed = 0;
            float ys = Y(speed);
            SwimTheme.GlowLine(g, SwimTheme.AccentPale, Math.Max(1f, 1.3f * k), new PointF(xs, plot.Top), new PointF(xs, tag.Top));
            SwimTheme.HudChip(g, tag, SwimTheme.AccentPale, 1f, 4 * k, 235);
            Text(g, tagText, tagFont, Color.White, tag.Left + tag.Width / 2, tag.Top + tag.Height / 2, StringAlignment.Center, StringAlignment.Center);
            if (!inWater)
                return;

            Color tone = reel.Underwater(t) ? SwimTheme.Green : SwimTheme.Accent;
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(80, tone)))
                g.FillEllipse(halo, xs - 7 * k, ys - 7 * k, 14 * k, 14 * k);
            using (SolidBrush dot = new SolidBrush(SwimTheme.AccentPale))
                g.FillEllipse(dot, xs - 3.6f * k, ys - 3.6f * k, 7.2f * k, 7.2f * k);

            string value = shownSpeed.ToString("0.00", CultureInfo.InvariantCulture);
            Font pillFont = F(7.75f, k, false, FontStyle.Bold);
            float pw2 = Width(g, value, pillFont) + 12 * k, ph2 = 16 * k;
            float px2 = xs + 9 * k + pw2 <= plot.Right ? xs + 9 * k : xs - 9 * k - pw2;
            float py2 = ys - 9 * k - ph2 >= plot.Top - 6 * k ? ys - 9 * k - ph2 : ys + 9 * k;
            RectangleF speedPill = new RectangleF(px2, Math.Min(py2, speedBand.Bottom - ph2), pw2, ph2);
            using (GraphicsPath path = SwimTheme.Rounded(speedPill, 4 * k))
            using (SolidBrush fill = new SolidBrush(tone))
                g.FillPath(fill, path);
            Text(g, value, pillFont, Color.FromArgb(2, 18, 27), speedPill.Left + speedPill.Width / 2, speedPill.Top + speedPill.Height / 2, StringAlignment.Center, StringAlignment.Center);
        }

        /// <summary>(2.40.0) The long events show this much of the race at a time on the chart (pool units), the swimmer at WindowLead of it.</summary>
        internal const double WindowSpan = 200, WindowLead = 0.75;

        /// <summary>(2.40.0) The ΔΑΚ of the 50s: better than their mean (blue), worse (orange), as the PDF.</summary>
        private static readonly Color dakBetter = Color.FromArgb(77, 163, 255), dakWorse = Color.FromArgb(255, 154, 60);

        /// <summary>(2.40.0) Over WindowSpan (the 400, the 800, the 1500, a relay of 4 × 100 or longer): the chart shows a part at a time.</summary>
        internal static bool LongEvent(SwimRace race)
        {
            return race != null && race.Distance > WindowSpan;
        }

        /// <summary>(2.40.0) The middle of the window of the ΔΑΚ of a 50 (from +15 after its first wall to its end).</summary>
        private static double DakMiddle(SwimBlock b, double mark15)
        {
            // (2.49.0) mark15: the place of the «15» (16.4 in a pool in yards).
            return 0.5 * (b.From + mark15 + b.To);
        }

        /// <summary>(2.40.0) The checkpoint at d passed at the time t of the video.</summary>
        private static bool Passed(SwimReelScene s, int d, double t)
        {
            SwimRow row = s.Computed.Rows.FirstOrDefault(x => x.D == d);
            return row != null && row.PassedAt(t);
        }

        /// <summary>
        /// (2.40.0) The ΔΑΚ of the length the swimmer is in, up to now: the strokes and the seconds of the race from its +15, over its
        /// metres / 10 (SwimCalculator's ΔΑΚ of a whole window). Only in a window of 20 or more (a 50 m pool), from 10 of it on, and not
        /// past its wall.
        /// </summary>
        private static bool LiveDak(SwimReelScene s, double now, double t, out double live)
        {
            live = 0;
            SwimReel reel = s.Reel;
            int pool = reel.Pool;
            if (pool <= 0)
                return false;

            int wall = (int)Math.Floor(now / pool) * pool;
            int a = wall + 15, e = Math.Min(wall + pool, s.Race.Distance);
            if (e - a < 20 || now - a < 10 || now >= e || Passed(s, e, t))
                return false;

            // (2.44.0) The strokes and the seconds as the ΔΑΚ of the 50 counts them (SwimCalculator.Blocks50: the segments of the
            // analysis from the +15 to the wall, with their strokes and their times): the segments passed whole, the one in progress in
            // proportion to its strokes on the video (with the part of the stroke in progress, so that the value grows smoothly). At the
            // wall it is the ΔΑΚ of the 50, the number of the PDF. (The first build of 2.44.0 counted the strokes of the video from the +15
            // of the curve: up to a stroke more, in the first length of a backstroke race ≈14.36 before the wall and 13.83 at it.)
            SwimRow first = s.Computed.Rows.FirstOrDefault(x => x.D == a);
            if (first == null || !first.T.HasValue || double.IsNaN(first.OnVideo) || first.OnVideo >= t)
                return false;

            double strokes = 0, from = first.OnVideo;
            foreach (SwimRow row in s.Computed.Rows.Where(x => x.PrevD >= a && x.D <= e).OrderBy(x => x.D))
            {
                if (!row.Strokes.HasValue || !row.T.HasValue || double.IsNaN(row.OnVideo) || row.OnVideo <= from)
                    return false;

                if (row.OnVideo <= t)
                {
                    strokes += row.Strokes.Value;
                    from = row.OnVideo;
                    continue;
                }

                double all = reel.StrokesSmooth(from, row.OnVideo);
                double part = all > 0.01 ? reel.StrokesSmooth(from, t) / all : (t - from) / (row.OnVideo - from);
                strokes += row.Strokes.Value * Math.Max(0, Math.Min(1, part));
                break;
            }

            double seconds = reel.RaceTime(t) - first.T.Value;
            double metres = (now - a) * s.Computed.K;
            if (!(seconds > 0) || !(metres > 0))
                return false;

            live = (strokes + seconds) / (metres / 10.0);
            return live > 0 && live < 60;
        }
        #endregion

        #region Badges
        private static void DrawBadges(Graphics g, SwimReelScene s, Layout L, Ignition ig)
        {
            // (2.9.4) The last two events stay whole until the next ones (before: 2.6 s each, fading in and out).
            double t = s.Time;
            List<SwimReelBadge> shown = s.Reel.Badges.Where(b => b.Time <= t + 1e-6).ToList();
            if (shown.Count > 2)
                shown = shown.Skip(shown.Count - 2).ToList();

            float k = L.K;
            float y = L.BadgeY;
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                SwimReelBadge b = shown[i];
                float a = 1f;
                RectangleF r = new RectangleF(L.BadgeX, y, L.BadgeW, 76 * k);
                if (r.Bottom > L.H - L.M)
                    break;

                // HUD (2.9.0): a glass card with brackets in its tone, the title in spaced capitals, the value glowing.
                // (2.44.0) At the ignition it comes in.
                Color tone = Tone(b.Tone);
                float badgeIn = ig.Fade(1.3);
                Part(g, r, badgeIn, ig.Rise(badgeIn), layer =>
                {
                    Card(layer, r, tone, k, a);
                    Caps(layer, SwimLang.Upper(b.Title), F(8.5f, k, false, FontStyle.Bold), Fade(tone, a), r.Left + 15 * k, r.Top + 7 * k);
                    Glow(layer, b.Value, FL(22f, k), Fade(SwimTheme.Text, a), r.Left + 12 * k, r.Top + 19 * k, false, a, tone);
                    TextIn(layer, b.Detail, F(8f, k), Fade(SwimTheme.Dim, a), new RectangleF(r.Left + 15 * k, r.Bottom - 22 * k, r.Width - 26 * k, 16 * k));
                });
                y += r.Height + 8 * k;
            }
        }
        #endregion

        #region Athlete label
        private static void DrawLabel(Graphics g, SwimReelScene s, Layout L, float shown = 1f)
        {
            SwimTrack track = s.Race.TrackAt(s.Timestamp);
            float x, y, top, bottom;
            if (track == null || !track.TryGet(s.Timestamp, 5, out x, out y, out top, out bottom))
                return;

            // In and out over about 0.4 s at the ends of the part, out after the finish.
            double f = (s.Timestamp - track.Start) / Math.Max(1e-6, track.Step);
            double edge = Math.Min(f, track.X.Count - 1 - f);
            double samples = 20;
            if (s.Timing != null && s.Timing.IsValid)
            {
                double hsf = s.Timing.HighSpeedFactor <= 0 ? 1.0 : s.Timing.HighSpeedFactor;
                samples = 0.4 * 1000.0 * hsf / s.Timing.FrameIntervalMilliseconds * s.Timing.AverageTimestampsPerFrame / Math.Max(1e-6, track.Step);
            }

            samples = Math.Max(4, samples);
            float a = (float)Math.Max(0, Math.Min(1, (edge + 1) / samples));
            // Each part followed is one length: out after its wall (or the finish).
            SwimReel reel = s.Reel;
            double end = reel.Finish ?? double.PositiveInfinity;
            if (s.Timing != null && s.Timing.IsValid && s.Race.StartTimestamp.HasValue)
                end = reel.LapEnd(reel.LapAt(s.Timing.Seconds(track.Start, s.Race.StartTimestamp.Value) + 0.05));
            if (s.Time > end + 0.4)
                a *= (float)Math.Max(0, 1 - (s.Time - end - 0.4) / 0.4);
            // (2.44.0) At the ignition it comes in.
            a *= shown;
            if (a <= 0.01f)
                return;

            float k = L.K;
            PointF c = s.FromImage(new PointF(x, y));
            PointF pt = s.FromImage(new PointF(x, top));
            PointF pb = s.FromImage(new PointF(x, bottom));
            float lane = Math.Abs(pb.Y - pt.Y);
            float rx = Math.Max(20 * k, 0.95f * lane), ry = Math.Max(8 * k, 0.32f * lane);

            // HUD (2.9.0): a lock-on of four arcs around the swimmer (he stays clear inside it).
            RectangleF ring = new RectangleF(c.X - rx, c.Y - ry, 2 * rx, 2 * ry);
            using (Pen glow = new Pen(Color.FromArgb((int)(60 * a), SwimTheme.Accent), 6 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (Pen arc = new Pen(Color.FromArgb((int)(230 * a), SwimTheme.Accent), Math.Max(1.2f, 2f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                foreach (float start in new[] { 15f, 105f, 195f, 285f })
                {
                    g.DrawArc(glow, ring, start, 60);
                    g.DrawArc(arc, ring, start, 60);
                }
            }

            string surname = string.IsNullOrWhiteSpace(s.Race.Athlete) ? SwimLang.T("ΑΘΛΗΤΗΣ") : SwimAthleteList.Normalize(s.Race.Athlete).Split(' ')[0];
            string text = s.Race.Lane > 0 ? surname + " · " + s.Race.Lane.ToString(CultureInfo.InvariantCulture) : surname;
            Font font = F(10.5f, k, false, FontStyle.Bold);
            float w = Width(g, text, font) + 22 * k, h = 25 * k;
            float ly = Math.Max(L.M, Math.Min(pt.Y, c.Y - ry) - h - 12 * k);
            float lx = Math.Max(L.M, Math.Min(L.W - L.M - w, c.X - w / 2));
            RectangleF pill = new RectangleF(lx, ly, w, h);

            using (Pen stem = new Pen(Color.FromArgb((int)(180 * a), SwimTheme.Accent), Math.Max(1f, 1.4f * k)))
                g.DrawLine(stem, c.X, pill.Bottom, c.X, c.Y - ry);
            SwimTheme.HudChip(g, pill, SwimTheme.Accent, a, 6 * k, 225);
            Text(g, text, font, Fade(Color.White, a), pill.Left + w / 2, pill.Top + h / 2, StringAlignment.Center, StringAlignment.Center);
        }
        #endregion

        #region Boards of the race
        /// <summary>
        /// The swimmers of the final at the last checkpoint passed and the athlete among them, as on the television, for a few seconds
        /// (longer at the finish), at the bottom on the left. Its place, empty when it is not drawn.
        /// </summary>
        private static RectangleF DrawFinalsBoard(Graphics g, SwimReelScene s, Layout L)
        {
            if (s.Final == null)
                return RectangleF.Empty;

            double t = s.Time;
            SwimRow row = s.Computed.Rows.Where(r => r.PassedAt(t) && s.Final.Swimmers.Any(sw => sw.TimeAt(r.D).HasValue))
                .OrderBy(r => r.OnVideo).LastOrDefault();
            if (row == null)
                return RectangleF.Empty;

            // (2.9.4) Whole until the next checkpoint (the summary card takes its place after the finish when it is shown).
            bool finish = row.D >= s.Race.Distance;

            List<SwimFinalsBoardRow> rows = SwimFinalsCompare.Board(s.Final, row.D, row.T.Value, s.BoardName);
            if (rows == null)
                return RectangleF.Empty;

            // Under the header and its phase, or under the chart when it is under the header (narrow images).
            float k = L.K;
            float top = L.Header.Bottom + 42 * k;
            if (L.Chart.Left < L.Header.Right)
                top = Math.Max(top, L.Chart.Bottom + 10 * k);
            float scale = 1.25f * k;
            float room = L.H - L.M - top;
            float needed = SwimFinalsPainter.BoardHeight(rows.Count, scale);
            if (needed > room)
                scale *= room / needed;
            if (scale < 0.55f)
                return RectangleF.Empty;

            int width = (int)Math.Round(Math.Min(260 * scale, L.W - 2 * L.M));
            int height = SwimFinalsPainter.BoardHeight(rows.Count, scale);
            Rectangle r0 = new Rectangle((int)Math.Round(L.M), (int)Math.Round(L.H - L.M - height), width, height);
            SwimHud.Layer(g, r0, SwimHud.Fade(r0, L.Swimmer), layer => SwimFinalsPainter.PaintBoard(layer, r0, SwimFinalsPainter.BoardTitle(s.Final, row.D, finish),
                SwimFinalsPainter.BoardSubtitle(s.Final), rows, scale));
            return r0;
        }

        /// <summary>The Δ with the reference at each checkpoint passed, at the bottom on the right (not over the board of the final).</summary>
        private static void DrawDeltaCard(Graphics g, SwimReelScene s, Layout L, RectangleF board)
        {
            if (!s.Delta || s.Computed.Reference == null)
                return;

            double t = s.Time;
            List<SwimDeltaPoint> points = s.Computed.Rows.Where(r => r.Delta.HasValue && r.PassedAt(t))
                .Select(r => new SwimDeltaPoint { D = r.D, Delta = r.Delta.Value }).ToList();
            if (points.Count == 0)
                return;

            float k = L.K;
            float w = Math.Min(400 * k, L.W - 2 * L.M), h = Math.Max(90 * k, w * 0.3f);
            RectangleF card = new RectangleF(L.W - L.M - w, L.H - L.M - h, w, h);
            if (!board.IsEmpty && card.Left < board.Right + L.M)
                return;
            if (card.Top < L.Header.Bottom + 42 * k)
                return;

            Rectangle place = Rectangle.Round(card);
            SwimHud.Layer(g, place, SwimHud.Fade(place, L.Swimmer), layer =>
                SwimFinalsPainter.PaintDelta(layer, place, points, s.Race.Distance, s.Reel.Pool, ReferenceShort(s.Computed.Reference), true, 1.15f * k));
        }

        /// <summary>A short name of the reference: "CECCON · ΠΑΡΙΣΙ 2024 (1ος)" for a swimmer of a final, else its name.</summary>
        private static string ReferenceShort(SwimReference reference)
        {
            if (reference == null)
                return "";
            return string.IsNullOrWhiteSpace(reference.Name) ? reference.Id ?? "" : reference.Name.Trim();
        }
        #endregion
    }
}
