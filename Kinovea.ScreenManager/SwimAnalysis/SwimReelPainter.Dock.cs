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
    /// (2.45.0) The board of the final and the Δ with the reference as one band of glass across the bottom of the image, as the band of the
    /// header across the top (the analyst's choice: the mockup «Κάτω πλαίσια», option Α). In the middle, rising into a pod as the dial above,
    /// the place of the athlete in the final at the last checkpoint passed; on its left the swimmers of the final in front of him, on its
    /// right those behind, each a tile with its place, name and time from the athlete; along the lower edge the Δ with the reference at
    /// each checkpoint. The band lies tilted back (as a panel in front of the eye) and rises from the bottom at the ignition; at each
    /// checkpoint a pulse of light runs along its edge, the tiles slide to their new places and their numbers turn over as the board of an
    /// airport. Only the bottom of the image: the water between the two bands stays free. Images without the band at the top (narrow,
    /// portrait): the two boards as before.
    /// </summary>
    public static partial class SwimReelPainter
    {
        #region The band at the bottom
        /// <summary>Seconds of a change at a checkpoint: the tiles sliding, the numbers turning over, the pulse along the edge.</summary>
        private const double DockMove = 0.7, DockFlip = 0.4, DockPulse = 0.6;

        /// <summary>The band tilted back (degrees) and seen from this far (units of 1280 × 720).</summary>
        private const double DockTilt = 20, DockEye = 1400;

        /// <summary>What the band shows at a moment.</summary>
        private sealed class Dock
        {
            /// <summary>The boards of the final at the checkpoint before the last one passed and at the last one (null: none).</summary>
            public List<SwimFinalsBoardRow> Previous, Current;

            /// <summary>The distances of the two boards and of the first checkpoint with times of the final (0: none).</summary>
            public int PreviousD, CurrentD, FirstD;

            /// <summary>Race time since the last board, and since the last Δ (infinity: none yet).</summary>
            public double Since = double.PositiveInfinity, DeltaSince = double.PositiveInfinity;

            /// <summary>The swimmers of the final by their place in its result (the tiles before the first checkpoint).</summary>
            public List<SwimFinalist> Swimmers = new List<SwimFinalist>();

            /// <summary>The Δ with the reference at the checkpoints passed, and the distances of all the checkpoints with a Δ.</summary>
            public List<SwimDeltaPoint> Deltas = new List<SwimDeltaPoint>();
            public List<int> DeltaAt = new List<int>();

            public bool HasFinal
            {
                get { return FirstD > 0 && Swimmers.Count > 0; }
            }

            public bool HasDelta
            {
                get { return DeltaAt.Count > 0; }
            }
        }

        /// <summary>The band at the time of the scene: the boards of the final at the checkpoints passed and the Δ with the reference.</summary>
        private static Dock DockAt(SwimReelScene s)
        {
            Dock d = new Dock();
            double t = s.Time;
            if (s.Final != null)
            {
                List<SwimRow> rows = s.Computed.Rows.Where(r => r.T.HasValue && s.Final.Swimmers.Any(sw => sw.TimeAt(r.D).HasValue))
                    .OrderBy(r => r.T.Value).ToList();
                List<SwimRow> at = new List<SwimRow>();
                List<List<SwimFinalsBoardRow>> boards = new List<List<SwimFinalsBoardRow>>();
                foreach (SwimRow r in rows)
                {
                    List<SwimFinalsBoardRow> b = SwimFinalsCompare.Board(s.Final, r.D, r.T.Value, s.BoardName);
                    if (b == null || !b.Any(x => x.IsAthlete))
                        continue;
                    at.Add(r);
                    boards.Add(b);
                }

                if (at.Count > 0)
                {
                    d.FirstD = at[0].D;
                    d.Swimmers = s.Final.Swimmers.OrderBy(sw => sw.Rank > 0 ? sw.Rank : int.MaxValue).ToList();
                    int last = at.FindLastIndex(r => r.PassedAt(t));
                    if (last >= 0)
                    {
                        d.Current = boards[last];
                        d.CurrentD = at[last].D;
                        d.Since = Math.Max(0, t - at[last].T.Value);
                        if (last > 0)
                        {
                            d.Previous = boards[last - 1];
                            d.PreviousD = at[last - 1].D;
                        }
                    }
                }
            }

            if (s.Delta && s.Computed.Reference != null)
            {
                foreach (SwimRow r in s.Computed.Rows.Where(r => r.Delta.HasValue).OrderBy(r => r.D))
                {
                    d.DeltaAt.Add(r.D);
                    if (!r.PassedAt(t))
                        continue;
                    d.Deltas.Add(new SwimDeltaPoint { D = r.D, Delta = r.Delta.Value });
                    d.DeltaSince = Math.Max(0, t - r.T.Value);
                }
            }

            return d;
        }

        /// <summary>A swimmer of the final on the boards and in the list of the final.</summary>
        private static string DockKey(int rank, string name)
        {
            return rank.ToString(CultureInfo.InvariantCulture) + "|" + (name ?? "");
        }

        /// <summary>
        /// Where each swimmer of the final is from the athlete on a board (− in front of him, + behind); without a board (before the first
        /// checkpoint) the swimmers by their place in the final, half on each side.
        /// </summary>
        private static Dictionary<string, int> DockOffsets(Dock d, List<SwimFinalsBoardRow> board)
        {
            Dictionary<string, int> o = new Dictionary<string, int>();
            if (board == null)
            {
                int n = d.Swimmers.Count, half = (n + 1) / 2;
                for (int i = 0; i < n; i++)
                    o[DockKey(d.Swimmers[i].Rank, d.Swimmers[i].ShortName)] = i < half ? i - half : i - half + 1;
                return o;
            }

            SwimFinalsBoardRow me = board.First(r => r.IsAthlete);
            foreach (SwimFinalsBoardRow r in board.Where(x => !x.IsAthlete))
                o[DockKey(r.Rank, r.Name)] = r.Place - me.Place;
            return o;
        }

        /// <summary>The family name of a swimmer of a board ("C. DRESSEL" → "DRESSEL").</summary>
        private static string DockName(string name)
        {
            string n = (name ?? "").Trim();
            int dot = n.IndexOf(". ", StringComparison.Ordinal);
            return dot >= 0 && dot < 3 ? n.Substring(dot + 2) : n;
        }

        /// <summary>The place of the athlete and how far he is from the first (the first: in front of the second, negative).</summary>
        private static string DockGap(SwimFinalsBoardRow me)
        {
            if (me.Place == 1)
                return SwimReference.FormatDelta(me.Behind) + SwimLang.T(" ΑΠΟ ΤΟΝ 2Ο");
            return "+" + me.Behind.ToString("0.00", CultureInfo.InvariantCulture) + SwimLang.T(" ΑΠΟ ΤΟΝ 1Ο");
        }

        /// <summary>The colour of a place: green on the podium, cyan after it.</summary>
        private static Color DockPlaceColor(int place)
        {
            return place <= 3 ? SwimTheme.Green : SwimTheme.Accent;
        }

        /// <summary>
        /// What the band shows at a moment, in words (the checks of the program): the board of the last checkpoint passed (its place and
        /// each swimmer from the athlete), and the Δ of the last checkpoint passed. «–» without the band.
        /// </summary>
        public static string DockText(SwimReelScene s)
        {
            if (s == null || s.Race == null || s.Computed == null || s.Reel == null)
                return "–";

            // (2.47.0) A relay of four: the band of its exchanges.
            if (s.Race.IsRelayOfFour)
                return RelayDockText(s);

            Dock d = DockAt(s);
            if (!d.HasFinal && !d.HasDelta)
                return "–";

            CultureInfo ci = CultureInfo.InvariantCulture;
            List<string> parts = new List<string>();
            if (d.HasFinal)
            {
                if (d.Current == null)
                {
                    parts.Add(string.Format(ci, "– – · {0} {1}", d.FirstD, UnitCaps(s.Race)));
                }
                else
                {
                    SwimFinalsBoardRow me = d.Current.First(r => r.IsAthlete);
                    parts.Add(string.Format(ci, "{0} {1} · {2} · {3}", d.CurrentD, UnitCaps(s.Race), SwimLang.Ordinal(me.Place), DockGap(me)));
                    parts.Add(string.Join(" ", d.Current.Where(r => !r.IsAthlete).OrderBy(r => r.Place)
                        .Select(r => r.Place.ToString(ci) + ":" + DockName(r.Name) + ":" + SwimReference.FormatDelta(r.Time - me.Time)).ToArray()));
                }
            }

            if (d.HasDelta)
                parts.Add(d.Deltas.Count > 0 ? "Δ " + SwimReference.FormatDelta(d.Deltas[d.Deltas.Count - 1].Delta) + " s" : "Δ –");
            return string.Join(" | ", parts.ToArray());
        }

        /// <summary>The band at the bottom, tilted back, rising at the ignition.</summary>
        private static void DrawDock(Graphics g, SwimReelScene s, Layout L, Ignition ig)
        {
            // (2.47.0) A relay of four: the band of its exchanges in place of the final and the Δ (only for a relay).
            if (s.Race.IsRelayOfFour)
            {
                DrawRelayDock(g, s, L, ig);
                return;
            }

            Dock d = DockAt(s);
            if (!d.HasFinal && !d.HasDelta)
                return;

            float rise = ig.Fade(1.0, 0.6);
            if (rise <= 0.01f)
                return;

            float k = L.K, bottom = L.H - L.M;
            double tilt = 82 - (82 - DockTilt) * rise;
            float drop = 36 * k * (1 - rise);
            RectangleF place = RectangleF.FromLTRB(0, bottom - 128 * k, L.W, Math.Min(L.H, bottom + 10 * k));
            SwimHud.LayerTilted(g, place, rise, L.DialX, bottom, tilt, DockEye * k, drop, layer => DrawDockFlat(layer, s, L, ig, d));
        }

        /// <summary>The outline of the band (closed), or its upper edge from the left to the right (the line of light).</summary>
        private static GraphicsPath DockPath(Layout L, bool closed)
        {
            float k = L.K, cx = L.DialX, left = L.M, right = L.W - L.M, bottom = L.H - L.M;
            float side = bottom - 82 * k, top = bottom - 106 * k;
            GraphicsPath p = new GraphicsPath();
            p.AddLine(left, side, cx - 100 * k, side);
            p.AddBezier(cx - 100 * k, side, cx - 74 * k, side, cx - 66 * k, top, cx - 40 * k, top);
            p.AddLine(cx - 40 * k, top, cx + 40 * k, top);
            p.AddBezier(cx + 40 * k, top, cx + 66 * k, top, cx + 74 * k, side, cx + 100 * k, side);
            p.AddLine(cx + 100 * k, side, right, side);
            if (closed)
            {
                p.AddLine(right, side, right, bottom);
                p.AddLine(right, bottom, left, bottom);
                p.CloseFigure();
            }

            return p;
        }

        /// <summary>Where the upper edge of the band is at x (for the pulse of light).</summary>
        private static float DockEdgeY(Layout L, float x)
        {
            float k = L.K, bottom = L.H - L.M, dx = Math.Abs(x - L.DialX) / k;
            if (dx <= 40)
                return bottom - 106 * k;
            if (dx >= 100)
                return bottom - 82 * k;
            float u = (dx - 40) / 60f;
            return bottom - 106 * k + 24 * k * u * u * (3 - 2 * u);
        }

        /// <summary>The band as it lies flat (the layer tilts it).</summary>
        private static void DrawDockFlat(Graphics g, SwimReelScene s, Layout L, Ignition ig, Dock d)
        {
            float k = L.K, left = L.M, right = L.W - L.M, bottom = L.H - L.M;
            float side = bottom - 82 * k;

            // The change at the last checkpoint: the tiles slide (move), their numbers turn over (flip: the previous until its half).
            float move = double.IsInfinity(d.Since) ? 1f : EaseInOut(d.Since / DockMove);
            float flip = double.IsInfinity(d.Since) ? 1f : Clamp01((d.Since - 0.05) / DockFlip);
            bool firstHalf = flip < 0.5f;
            float turn = (float)Math.Abs(Math.Cos(Math.PI * flip));
            List<SwimFinalsBoardRow> shown = firstHalf ? d.Previous : d.Current;
            SwimFinalsBoardRow me = shown != null ? shown.First(r => r.IsAthlete) : null;
            Color tone = d.HasFinal ? (me != null ? DockPlaceColor(me.Place) : SwimTheme.Accent)
                : (d.Deltas.Count > 0 ? (d.Deltas[d.Deltas.Count - 1].Delta <= 0 ? SwimTheme.Green : SwimTheme.Red) : SwimTheme.Accent);

            DrawDockGlass(g, L, ig, d, tone);

            float texts = ig.Fade(1.6, 0.3);
            Font caption = F(7.1f, k, false, FontStyle.Bold);
            if (d.HasFinal && texts > 0.01f)
            {
                string source = SwimAthleteList.Normalize(s.Final.Short);
                int shownD = firstHalf && d.Previous != null ? d.PreviousD : d.CurrentD;
                string title = shown == null ? SwimLang.T("ΤΕΛΙΚΟΣ · ") + source : SwimFinalsPainter.BoardTitle(s.Final, shownD, shownD >= s.Race.Distance);
                Caps(g, title, caption, Alpha(SwimTheme.AccentLight, texts), left + 18 * k, side + 5 * k);
                Caps(g, SwimLang.T("ΔΙΑΦΟΡΑ ΑΠΟ ΤΟΝ ΑΘΛΗΤΗ · − ΜΠΡΟΣΤΑ · + ΠΙΣΩ"), caption, Alpha(SwimTheme.Dim, texts), right - 18 * k, side + 5 * k, true);
            }

            if (d.HasFinal)
                DrawDockTiles(g, s, L, ig, d, move, turn, firstHalf);
            DrawDockPod(g, s, L, ig, d, shown, me, tone, turn);
            if (d.HasDelta)
                DrawDockStrip(g, s, L, ig, d, texts);
        }

        /// <summary>The glass, its line of light (lit from the middle at the ignition, a pulse at each checkpoint) and its corners.</summary>
        private static void DrawDockGlass(Graphics g, Layout L, Ignition ig, Dock d, Color tone)
        {
            float k = L.K, cx = L.DialX, left = L.M, right = L.W - L.M, bottom = L.H - L.M;
            float side = bottom - 82 * k, top = bottom - 106 * k;
            using (GraphicsPath band = DockPath(L, true))
            {
                using (LinearGradientBrush fill = new LinearGradientBrush(new PointF(0, top - 1), new PointF(0, bottom + 1),
                    Color.FromArgb(153, 4, 30, 48), Color.FromArgb(209, 2, 14, 24)))
                    g.FillPath(fill, band);

                GraphicsState inside = g.Save();
                g.SetClip(band, CombineMode.Intersect);
                using (Pen scan = new Pen(Color.FromArgb(11, 143, 243, 255), 1f))
                {
                    for (float y = top + 2; y < bottom - 1; y += 4)
                        g.DrawLine(scan, left + 1, y, right - 1, y);
                }

                // The light of the place on the glass, and the light of the upper edge going down into it.
                using (GraphicsPath halo = new GraphicsPath())
                {
                    halo.AddEllipse(cx - 160 * k, bottom - 68 * k - 88 * k, 320 * k, 176 * k);
                    using (PathGradientBrush brush = new PathGradientBrush(halo))
                    {
                        brush.CenterColor = Alpha(tone, 0.2);
                        brush.SurroundColors = new[] { Alpha(tone, 0) };
                        g.FillPath(brush, halo);
                    }
                }

                using (LinearGradientBrush light = new LinearGradientBrush(new PointF(0, top - 1), new PointF(0, top + 46 * k),
                    Alpha(SwimTheme.AccentPale, 0.11), Alpha(SwimTheme.AccentPale, 0)))
                    g.FillRectangle(light, left, top - 1, right - left, 47 * k);
                g.Restore(inside);

                using (Pen border = new Pen(Color.FromArgb(72, 56, 225, 255), 1f))
                    g.DrawPath(border, band);
            }

            // The line of light along the upper edge, lit from the middle at the ignition: cyan at the ends, the colour of the place in the middle.
            float lit = ig.Fade(1.3, 0.5);
            if (lit > 0.01f)
            {
                GraphicsState state = g.Save();
                float half = lit * (L.W / 2 + 4 * k);
                g.SetClip(RectangleF.FromLTRB(cx - half, top - 12 * k, cx + half, side + 12 * k), CombineMode.Intersect);
                float fc = Math.Max(0.25f, Math.Min(0.75f, (cx - left) / Math.Max(1f, right - left)));
                Color pale = Mix(tone, 0.4);
                using (GraphicsPath edge = DockPath(L, false))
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
                                    Alpha(SwimTheme.Accent, 0.12 * a), Alpha(SwimTheme.Accent, 0.5 * a), Alpha(tone, 0.85 * a), Alpha(pale, a),
                                    Alpha(tone, 0.85 * a), Alpha(SwimTheme.Accent, 0.5 * a), Alpha(SwimTheme.Accent, 0.12 * a)
                                },
                                Positions = new[] { 0f, fc - 0.2f, fc - 0.07f, fc, fc + 0.07f, fc + 0.2f, 1f }
                            };
                            using (Pen pen = new Pen(brush, wide ? 6 * k : Math.Max(1f, 1.7f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                                g.DrawPath(pen, edge);
                        }
                    }
                }

                g.Restore(state);
            }

            // The pulse of a checkpoint: two lights running from the middle to the ends of the edge.
            double since = Math.Min(d.Since, d.DeltaSince);
            float p = double.IsInfinity(since) ? 1f : Clamp01(since / DockPulse);
            if (p < 1f && !ig.On)
            {
                float reach = EaseOut(p) * (L.W / 2 - L.M - 20 * k);
                float a = (1 - p) * 0.95f;
                foreach (float x in new[] { cx - reach, cx + reach })
                {
                    float y = DockEdgeY(L, x), r = 18 * k;
                    using (GraphicsPath glow = new GraphicsPath())
                    {
                        glow.AddEllipse(x - r, y - r, 2 * r, 2 * r);
                        using (PathGradientBrush brush = new PathGradientBrush(glow))
                        {
                            brush.InterpolationColors = new ColorBlend
                            {
                                Colors = new[] { Alpha(tone, 0), Alpha(Mix(tone, 0.32), 0.6 * a), Alpha(Color.White, 0.95 * a) },
                                Positions = new[] { 0f, 0.65f, 1f }
                            };
                            g.FillPath(brush, glow);
                        }
                    }
                }
            }

            // The corners, as those of the band at the top.
            float l = 22 * k;
            using (Pen glow = new Pen(Alpha(SwimTheme.Accent, 0.27), 4.5f * Math.Max(0.6f, k)))
            using (Pen pen = new Pen(Alpha(SwimTheme.Accent, 0.94), 1.7f * Math.Max(0.6f, k)))
            {
                foreach (Pen pn in new[] { glow, pen })
                {
                    g.DrawLines(pn, new[] { new PointF(left, side + l), new PointF(left, side), new PointF(left + l, side) });
                    g.DrawLines(pn, new[] { new PointF(right - l, side), new PointF(right, side), new PointF(right, side + l) });
                    g.DrawLines(pn, new[] { new PointF(right, bottom - l), new PointF(right, bottom), new PointF(right - l, bottom) });
                    g.DrawLines(pn, new[] { new PointF(left + l, bottom), new PointF(left, bottom), new PointF(left, bottom - l) });
                }
            }
        }

        /// <summary>
        /// The swimmers of the final as tiles: in front of the athlete on the left of the pod (the nearest next to it), behind him on the
        /// right; they slide to their new places at each checkpoint (a little dimmer on the way, almost gone under the pod), their numbers
        /// turn over; at the ignition they turn up one by one from the middle.
        /// </summary>
        private static void DrawDockTiles(Graphics g, SwimReelScene s, Layout L, Ignition ig, Dock d, float move, float turn, bool firstHalf)
        {
            float k = L.K, cx = L.DialX, left = L.M, right = L.W - L.M, bottom = L.H - L.M;
            float side = bottom - 82 * k, tileTop = side + 20 * k;
            Dictionary<string, int> from = DockOffsets(d, d.Previous), to = DockOffsets(d, d.Current);
            List<SwimFinalsBoardRow> shownBoard = firstHalf ? d.Previous : d.Current;
            Dictionary<string, SwimFinalsBoardRow> shown = shownBoard == null ? new Dictionary<string, SwimFinalsBoardRow>()
                : shownBoard.Where(r => !r.IsAthlete).GroupBy(r => DockKey(r.Rank, r.Name)).ToDictionary(x => x.Key, x => x.First());
            SwimFinalsBoardRow me = shownBoard != null ? shownBoard.First(r => r.IsAthlete) : null;

            // Room on each side of the pod for the most tiles there (now or before): smaller tiles when they do not fit.
            int ahead = Math.Max(from.Values.Count(o => o < 0), to.Values.Count(o => o < 0));
            int behind = Math.Max(from.Values.Count(o => o > 0), to.Values.Count(o => o > 0));
            int most = Math.Max(1, Math.Max(ahead, behind));
            float room = Math.Min(cx - 88 * k - (left + 14 * k), right - 14 * k - (cx + 88 * k));
            float fit = Math.Min(1f, room / Math.Max(1f, most * 64 * k - 6 * k));
            float width = 58 * k * fit, pitch = 64 * k * fit, height = 38 * k;
            Func<int, float> xOf = o => o < 0 ? cx - 88 * k - (-o - 1) * pitch - width : cx + 88 * k + (o - 1) * pitch;

            Font small = F(6.75f, k * Math.Max(0.8f, fit), false, FontStyle.Bold);
            Font value = F(11.25f, k * Math.Max(0.8f, fit), true);
            foreach (string key in to.Keys.Union(from.Keys).ToList())
            {
                int a, b;
                bool wasThere = from.TryGetValue(key, out a), isThere = to.TryGetValue(key, out b);
                float x = wasThere && isThere ? xOf(a) + (xOf(b) - xOf(a)) * move : xOf(isThere ? b : a);
                float alpha = wasThere && isThere ? 1f : (isThere ? move : 1 - move);
                int nearness = Math.Abs(isThere ? b : a);
                float q = ig.Fade(1.5 + 0.05 * nearness, 0.3);
                float center = x + width / 2;
                if (center > cx - 92 * k && center < cx + 92 * k)
                    alpha *= 0.16f;
                else if (wasThere && isThere && a != b)
                    alpha *= 1 - 0.55f * (float)Math.Sin(Math.PI * move);
                alpha *= q;
                if (alpha <= 0.01f)
                    continue;

                SwimFinalsBoardRow row;
                shown.TryGetValue(key, out row);
                double? gap = row != null && me != null ? row.Time - me.Time : (double?)null;
                Color edge = gap.HasValue && gap.Value < 0 ? SwimTheme.Amber : SwimTheme.Accent;
                Color figure = !gap.HasValue ? SwimTheme.Dim : (gap.Value < 0 ? SwimTheme.Amber : SwimTheme.AccentLight);
                string name = DockName(row != null ? row.Name : NameOf(d, key));
                string rank = row != null ? row.Place.ToString(CultureInfo.InvariantCulture) : "";
                string text = gap.HasValue ? SwimReference.FormatDelta(gap.Value) : "–";
                RectangleF r = new RectangleF(x, tileTop, width, height);

                GraphicsState state = g.Save();
                try
                {
                    // At the ignition the tile turns up about its lower edge.
                    if (q < 0.999f)
                    {
                        g.TranslateTransform(0, r.Bottom);
                        g.ScaleTransform(1, Math.Max(0.02f, q));
                        g.TranslateTransform(0, -r.Bottom);
                    }

                    DrawDockTile(g, r, k, alpha, edge);
                    float inner = 5 * k * Math.Max(0.8f, fit);
                    using (SolidBrush white = new SolidBrush(Alpha(SwimTheme.Text, alpha)))
                    using (SolidBrush dim = new SolidBrush(Alpha(SwimTheme.Dim, alpha)))
                    using (StringFormat noWrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Near })
                    {
                        float rw = rank.Length > 0 ? g.MeasureString(rank, small).Width : 0;
                        if (rank.Length > 0)
                            g.DrawString(rank, small, white, r.Left + inner - 2 * k, r.Top + 2 * k);
                        noWrap.Alignment = StringAlignment.Far;
                        g.DrawString(SwimLang.Upper(name), small, dim, RectangleF.FromLTRB(r.Left + inner + rw, r.Top + 2 * k, r.Right - inner + 2 * k, r.Top + 16 * k), noWrap);
                    }

                    // The number turns over (as the board of an airport) at a change.
                    float vy = r.Top + 17 * k, vh = value.GetHeight(g);
                    GraphicsState flipState = g.Save();
                    if (turn < 0.999f)
                    {
                        g.TranslateTransform(0, vy + vh / 2);
                        g.ScaleTransform(1, Math.Max(0.02f, turn));
                        g.TranslateTransform(0, -(vy + vh / 2));
                    }

                    float tw = Width(g, text, value);
                    Glow(g, text, value, Alpha(figure, alpha), r.Left + (r.Width - tw) / 2, vy, false, 0.6f * alpha, figure);
                    g.Restore(flipState);
                }
                finally
                {
                    g.Restore(state);
                }
            }
        }

        /// <summary>The name of a swimmer of the final from his key (before the first checkpoint).</summary>
        private static string NameOf(Dock d, string key)
        {
            SwimFinalist f = d.Swimmers.FirstOrDefault(sw => DockKey(sw.Rank, sw.ShortName) == key);
            return f != null ? f.ShortName : "";
        }

        /// <summary>A tile: raised glass with a light top edge, its border amber (in front) or cyan (behind), a shadow under it.</summary>
        private static void DrawDockTile(Graphics g, RectangleF r, float k, float alpha, Color edge)
        {
            RectangleF shadow = r;
            shadow.Offset(0, 3 * k);
            using (GraphicsPath sp = SwimTheme.Rounded(shadow, 6 * k))
            using (SolidBrush b = new SolidBrush(Alpha(Color.Black, 0.35 * alpha)))
                g.FillPath(b, sp);

            using (GraphicsPath path = SwimTheme.Rounded(r, 6 * k))
            {
                using (LinearGradientBrush fill = new LinearGradientBrush(new PointF(0, r.Top - 1), new PointF(0, r.Bottom + 1),
                    Alpha(Color.FromArgb(16, 58, 82), 0.94 * alpha), Alpha(Color.FromArgb(4, 22, 36), 0.94 * alpha)))
                    g.FillPath(fill, path);
                using (Pen border = new Pen(Alpha(edge, 0.45 * alpha), Math.Max(1f, k)))
                    g.DrawPath(border, path);
            }

            using (Pen light = new Pen(Alpha(SwimTheme.AccentPale, 0.3 * alpha), Math.Max(1f, k)))
                g.DrawLine(light, r.Left + 5 * k, r.Top + 1.5f * k, r.Right - 5 * k, r.Top + 1.5f * k);
        }

        /// <summary>
        /// The pod in the middle: «ΘΕΣΗ ΣΤΟΝ ΤΕΛΙΚΟ», the place raised as the value of the dial above (it turns over at a change) and how far
        /// from the first; without a final the Δ with the reference at the last checkpoint and the name of the reference.
        /// </summary>
        private static void DrawDockPod(Graphics g, SwimReelScene s, Layout L, Ignition ig, Dock d, List<SwimFinalsBoardRow> shown,
            SwimFinalsBoardRow me, Color tone, float turn)
        {
            float alpha = ig.Fade(1.45, 0.3);
            if (alpha <= 0.01f)
                return;

            float k = L.K, cx = L.DialX, bottom = L.H - L.M, top = bottom - 106 * k;
            string head, big, under;
            if (d.HasFinal)
            {
                head = SwimLang.T("ΘΕΣΗ ΣΤΟΝ ΤΕΛΙΚΟ");
                big = me != null ? SwimLang.Ordinal(me.Place) : "– –";
                under = me != null ? DockGap(me) : string.Format(CultureInfo.InvariantCulture, SwimLang.T("Η ΘΕΣΗ ΣΤΑ {0} {1}"), d.FirstD, UnitCaps(s.Race));
            }
            else
            {
                head = SwimLang.T("Δ ΑΠΟ ΤΗΝ ΑΝΑΦΟΡΑ");
                big = d.Deltas.Count > 0 ? SwimReference.FormatDelta(d.Deltas[d.Deltas.Count - 1].Delta) : "– –";
                under = SwimLang.Upper(ReferenceShort(s.Computed.Reference));
                turn = 1f;
            }

            Font label = F(6.75f, k, false, FontStyle.Bold);
            float lw = SwimTheme.TrackedWidth(g, head, label, 0.24f);
            Caps(g, head, label, Alpha(SwimTheme.Dim, alpha), cx - lw / 2, top + 4 * k, false, 0.24f);

            Font font = SwimTheme.Display(Math.Max(4f, (float)Math.Round(23.25f * k * 4) / 4));
            GraphicsState state = g.Save();
            try
            {
                float mid = top + 30 * k;
                if (turn < 0.999f)
                {
                    g.TranslateTransform(0, mid);
                    g.ScaleTransform(1, Math.Max(0.02f, turn));
                    g.TranslateTransform(0, -mid);
                }

                RaisedText(g, big, font, cx, top + 13 * k, k, alpha, tone);
            }
            finally
            {
                g.Restore(state);
            }

            Font small = F(7.1f, k, false, FontStyle.Bold);
            float uw = SwimTheme.TrackedWidth(g, under, small, 0.1f);
            if (uw > 220 * k)
            {
                small = F(6.25f, k, false, FontStyle.Bold);
                uw = SwimTheme.TrackedWidth(g, under, small, 0.1f);
            }

            Caps(g, under, small, Alpha(tone, alpha), cx - uw / 2, top + 50 * k, false, 0.1f);
        }

        /// <summary>A value raised as the one of the dial: layers under it towards the depth, a shadow and a glow, white on top.</summary>
        private static void RaisedText(Graphics g, string text, Font font, float cx, float y, float k, float alpha, Color glowColor)
        {
            using (GraphicsPath path = new GraphicsPath())
            using (StringFormat format = new StringFormat(StringFormat.GenericDefault) { Alignment = StringAlignment.Center })
            {
                float em = font.SizeInPoints * g.DpiY / 72f;
                path.AddString(text, font.FontFamily, (int)font.Style, em, new PointF(cx, y), format);
                using (Matrix down = new Matrix())
                using (GraphicsPath shadow = (GraphicsPath)path.Clone())
                {
                    down.Translate(0, 6 * k);
                    shadow.Transform(down);
                    using (SolidBrush b = new SolidBrush(Alpha(Color.Black, 0.35 * alpha)))
                        g.FillPath(b, shadow);
                }

                Color[] depth = { Color.FromArgb(56, 147, 170), Color.FromArgb(95, 187, 210), Color.FromArgb(147, 221, 239), Color.FromArgb(200, 243, 255) };
                for (int i = 0; i < depth.Length; i++)
                {
                    using (Matrix shift = new Matrix())
                    using (GraphicsPath layer = (GraphicsPath)path.Clone())
                    {
                        shift.Translate(0, (depth.Length - i) * k);
                        layer.Transform(shift);
                        using (SolidBrush b = new SolidBrush(Alpha(depth[i], alpha)))
                            g.FillPath(b, layer);
                    }
                }

                using (Pen glow = new Pen(Alpha(glowColor, 0.32 * alpha), Math.Max(2f, em * 0.16f)) { LineJoin = LineJoin.Round })
                    g.DrawPath(glow, path);
                using (SolidBrush white = new SolidBrush(Alpha(Color.White, alpha)))
                    g.FillPath(white, path);
            }
        }

        /// <summary>
        /// Along the lower edge: the race from the start to the finish, the swimmer where he is, at each checkpoint passed the Δ with the
        /// reference as a little bar (up: faster, down: slower; growing as he passes) with its value (the last three), the last one in a
        /// pill on the right.
        /// </summary>
        private static void DrawDockStrip(Graphics g, SwimReelScene s, Layout L, Ignition ig, Dock d, float texts)
        {
            float k = L.K, left = L.M, right = L.W - L.M, bottom = L.H - L.M, y = bottom - 12 * k;
            float a0 = left + 68 * k, a1 = right - 68 * k;
            int distance = Math.Max(1, s.Race.Distance);
            Func<double, float> X = dd => a0 + (float)(Math.Max(0, Math.Min(distance, dd)) / distance) * (a1 - a0);
            double t = s.Time;

            if (texts > 0.01f)
                Caps(g, SwimLang.T("Δ ΑΝΑΦ."), F(6.75f, k, false, FontStyle.Bold), Alpha(SwimTheme.Dim, texts), left + 18 * k, y - 5 * k, false, 0.1f);

            using (Pen track = new Pen(Color.FromArgb(56, 56, 225, 255), 1f))
                g.DrawLine(track, a0, y, a1, y);
            using (Pen passed = new Pen(Alpha(SwimTheme.Text, 0.75), 1f))
            using (Pen coming = new Pen(Alpha(SwimTheme.Faint, 0.8), 1f))
            {
                foreach (int at in d.DeltaAt)
                {
                    bool done = d.Deltas.Any(p => p.D == at);
                    // (2.49.0) Each checkpoint at its place, as the swimmer (in yards the «15» at the 15 m mark, 16.4 yd).
                    float xa = X(s.Race.Pos(at));
                    g.DrawLine(done ? passed : coming, xa, y - 4 * k, xa, y + 4 * k);
                }
            }

            // The swimmer from the start to where he is.
            double finish = s.Reel.Finish ?? double.PositiveInfinity;
            if (t > 0)
            {
                float here = X(t >= finish ? distance : s.Reel.DistanceAt(t));
                using (Pen line = new Pen(Alpha(SwimTheme.Accent, 0.75), Math.Max(1f, 2 * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(line, a0, y, here, y);
                if (t < finish)
                    using (SolidBrush dot = new SolidBrush(SwimTheme.AccentPale))
                        g.FillEllipse(dot, here - 3.2f * k, y - 3.2f * k, 6.4f * k, 6.4f * k);
            }

            Font value = F(7.5f, k, true);
            float lastLabel = float.PositiveInfinity;
            for (int i = d.Deltas.Count - 1; i >= 0; i--)
            {
                SwimDeltaPoint p = d.Deltas[i];
                bool latest = i == d.Deltas.Count - 1;
                SwimRow row = s.Computed.Rows.FirstOrDefault(r => r.D == p.D && r.T.HasValue);
                float grow = latest && row != null ? EaseOut((t - row.T.Value) / 0.4) : 1f;
                float h = Math.Max(2 * k, Math.Min(8 * k, (float)Math.Abs(p.Delta) * 60 * k)) * grow;
                bool faster = p.Delta <= 0;
                using (SolidBrush bar = new SolidBrush(faster ? zoneColors[1] : zoneColors[3]))
                    g.FillRectangle(bar, X(s.Race.Pos(p.D)) - 4 * k, faster ? y - h : y, 8 * k, h);

                // The values of the last three (the one of the finish in the pill), each where it does not touch the next.
                int fromLast = d.Deltas.Count - 1 - i;
                if (fromLast > 2 || p.D >= distance || texts <= 0.01f)
                    continue;
                string text = SwimReference.FormatDelta(p.Delta);
                float lx = X(s.Race.Pos(p.D)) + 8 * k, lw = Width(g, text, value);
                if (lx + lw > lastLabel - 6 * k)
                    continue;
                Color c = faster ? SwimTheme.Green : Color.FromArgb(255, 122, 112);
                Text(g, text, value, Alpha(c, texts * (latest ? 1 : 0.62) * grow), lx, y - value.GetHeight(g) / 2);
                lastLabel = lx;
            }

            // The last Δ in its pill on the right.
            if (texts > 0.01f)
            {
                string text = d.Deltas.Count > 0 ? SwimReference.FormatDelta(d.Deltas[d.Deltas.Count - 1].Delta) + " s" : "–";
                Font font = F(8.25f, k, true);
                float w = Width(g, text, font) + 12 * k, hh = 16 * k;
                RectangleF pill = new RectangleF(right - 6 * k - w, y - hh / 2, w, hh);
                GraphicsState state = g.Save();
                try
                {
                    if (d.Deltas.Count > 0)
                        DeltaPill(g, pill, d.Deltas[d.Deltas.Count - 1].Delta <= 0, k);
                    else
                        using (GraphicsPath path = SwimTheme.Rounded(pill, 5 * k))
                        using (SolidBrush fill = new SolidBrush(Color.FromArgb(230, 3, 18, 30)))
                        using (Pen edge = new Pen(Alpha(SwimTheme.Accent, 0.4), Math.Max(1f, k)))
                        {
                            g.FillPath(fill, path);
                            g.DrawPath(edge, path);
                        }

                    Text(g, text, font, Alpha(Color.White, texts), pill.Left + pill.Width / 2, pill.Top + pill.Height / 2, StringAlignment.Center, StringAlignment.Center);
                }
                finally
                {
                    g.Restore(state);
                }
            }
        }
        #endregion
    }
}
