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
    /// (2.47.0) The band at the bottom of the image for a relay of four (the analyst: «από κάτω … την μπάρα με την αλλαγή σκυτάλης, μόνο
    /// όταν θα επιλέγω αγώνισμα σκυτάλης»; the mockup «Σκυτάλη · ΔΑΚ, μπάρα, διαφάνειες»): in place of the board of the final and the Δ
    /// with the reference, the same band of glass with the exchanges. On the left the scale of the time of an exchange (−0.03 not valid,
    /// the target 0.10–0.20) with the needle of the last one (running from the touch, then its time; the earlier ones as dots over it); in
    /// the pod the exchange, its time and what it says; on the right the four swimmers, each a tile with the time of his leg (from the
    /// touch before him) and the ΔΑΚ of his leg with its zone (the zones of the individual event of his leg: the dial above and the PDF);
    /// along the lower edge the race in the colours of the swimmers, the exchanges in the colours of their zones. When the feet leave the
    /// block a pulse of light runs along its edge.
    /// </summary>
    public static partial class SwimReelPainter
    {
        #region The band of a relay
        /// <summary>The colours of the zones of an exchange (as its graphic): not valid, risk, the target, slow, very slow.</summary>
        private static readonly Color[] exchangeColors =
        {
            Color.FromArgb(255, 84, 92), Color.FromArgb(77, 148, 255), Color.FromArgb(61, 235, 160), Color.FromArgb(255, 190, 92), Color.FromArgb(255, 128, 64)
        };

        /// <summary>The colours of the four swimmers of a relay (their dots, as the graphic of the exchange and the PDF).</summary>
        private static readonly Color[] relayLegColors =
        {
            Color.FromArgb(232, 84, 84), Color.FromArgb(242, 194, 48), Color.FromArgb(77, 148, 255), Color.FromArgb(61, 220, 150)
        };

        /// <summary>What the band of a relay shows at a moment.</summary>
        private sealed class RelayBand
        {
            public List<SwimExchange> Exchanges = new List<SwimExchange>();

            /// <summary>The exchange of the pod: the last one whose touch has passed; null before the first (then Next is its number).</summary>
            public SwimExchange Shown;
            public int Next = 1;

            /// <summary>Its time now (from the touch while it runs), whether there is one, whether it still runs.</summary>
            public double Time;
            public bool HasTime;
            public bool Running;

            /// <summary>Race time since the feet left the block at the last exchange (the pulse); infinity: none.</summary>
            public double Since = double.PositiveInfinity;

            /// <summary>The time and the mean ΔΑΚ of each leg once it is swum (null: not yet, or none).</summary>
            public double?[] LegTime = new double?[4];
            public double?[] LegDak = new double?[4];

            /// <summary>The leg in the water (0–3; -1 before the signal or after the finish) and its time now.</summary>
            public int Leg = -1;
            public double LegClock;

            /// <summary>The metres swum.</summary>
            public double At;
        }

        /// <summary>The zones of leg i (0–3) of a relay (null: none).</summary>
        private static SwimDakZones LegZones(SwimRace race, int i)
        {
            List<SwimDakZones> legs = race.LegDakZones;
            if (legs == null || legs.Count != 4 || i < 0 || i > 3 || legs[i] == null || !legs[i].HasZones)
                return null;
            return legs[i];
        }

        /// <summary>The band of a relay at the time of the scene.</summary>
        private static RelayBand RelayBandAt(SwimReelScene s)
        {
            RelayBand b = new RelayBand { Exchanges = SwimRelay.Exchanges(s.Race, s.Computed) };
            double t = s.Time;
            int leg = s.Race.LegDistance;
            Func<int, SwimRow> rowAt = d => s.Computed.Rows.FirstOrDefault(r => r.D == d && r.T.HasValue);
            for (int i = 0; i < 4; i++)
            {
                SwimRow startRow = i == 0 ? null : rowAt(i * leg), endRow = rowAt((i + 1) * leg);
                double? t0 = i == 0 ? 0.0 : (startRow != null ? startRow.T : null);
                if (!t0.HasValue || endRow == null || !endRow.PassedAt(t))
                    continue;

                b.LegTime[i] = endRow.T.Value - t0.Value;
                List<double> daks = s.Computed.Blocks.Where(k => k.Dak.HasValue && k.From >= i * leg && k.To <= (i + 1) * leg).Select(k => k.Dak.Value).ToList();
                if (daks.Count > 0)
                    b.LegDak[i] = daks.Average();
            }

            double finish = s.Reel != null && s.Reel.Finish.HasValue ? s.Reel.Finish.Value : double.PositiveInfinity;
            b.At = t <= 0 || s.Reel == null ? 0 : (t >= finish ? s.Race.Distance : Math.Max(0, Math.Min(s.Race.Distance, s.Reel.DistanceAt(t))));
            if (t >= 0 && t < finish - 1e-6)
            {
                // The leg in the water: from the touch of its exchange (the signal of the leg), else from the distance swum.
                int now = leg > 0 ? Math.Max(0, Math.Min(3, (int)Math.Floor((b.At - 1e-6) / leg))) : 0;
                foreach (SwimExchange x in b.Exchanges)
                {
                    if (x.Touch.HasValue && t >= x.Touch.Value - 1e-6)
                        now = Math.Max(now, Math.Min(3, x.Number));
                }

                b.Leg = now;
                SwimExchange start = now > 0 ? b.Exchanges.FirstOrDefault(x => x.Number == now) : null;
                SwimRow wall = now > 0 ? rowAt(now * leg) : null;
                double? t0 = now == 0 ? 0.0 : (start != null && start.Touch.HasValue ? start.Touch : (wall != null ? wall.T : null));
                b.LegClock = t0.HasValue ? Math.Max(0, t - t0.Value) : 0;
            }

            SwimExchange last = b.Exchanges.LastOrDefault(x => x.Touch.HasValue && t >= x.Touch.Value - 1e-6);
            if (last == null)
            {
                b.Next = 1;
                return b;
            }

            b.Shown = last;
            double since = t - last.Touch.Value;
            if (last.Time.HasValue && last.FeetOff.HasValue)
            {
                b.Running = t < last.FeetOff.Value - 1e-6;
                b.Time = b.Running ? Math.Max(0, since) : last.Time.Value;
                b.HasTime = true;
                if (!b.Running)
                    b.Since = Math.Max(0, t - Math.Max(last.Touch.Value, last.FeetOff.Value));
            }
            else if (since <= SwimRelay.RunningSeconds)
            {
                // Without the feet off the block: it runs from the touch for a while, then it has no time (as the graphic of the exchange).
                b.Running = true;
                b.Time = Math.Max(0, since);
                b.HasTime = true;
            }

            return b;
        }

        /// <summary>What the pod says of the time of an exchange, short (it stays between the scale and the swimmers).</summary>
        private static string RelayPodVerdict(double t)
        {
            switch (SwimRelay.Zone(t))
            {
                case 0:
                    return SwimLang.T("ΑΚΥΡΗ · ΠΡΙΝ ΤΟ −0.03");
                case 1:
                    return SwimRelay.Signed(t - SwimRelay.TargetFrom) + SwimLang.T(" ΚΑΤΩ · ΡΙΣΚΟ");
                case 2:
                    return SwimLang.T("ΣΤΗ ΖΩΝΗ 0.10–0.20");
                case 3:
                    return SwimRelay.Signed(t - SwimRelay.TargetTo) + SwimLang.T(" ΠΑΝΩ ΑΠΟ ΤΗ ΖΩΝΗ");
                default:
                    return SwimRelay.Signed(t - SwimRelay.TargetTo) + SwimLang.T(" ΠΑΝΩ · ΑΡΓΗ");
            }
        }

        /// <summary>
        /// What the band of a relay shows at a moment, in words (the checks of the program): the exchange of the pod and its time (≈ while it
        /// runs, «– –» without one), then each swimmer: the time of his leg and its ΔΑΚ with its zone, ≈ the time of the leg in the water,
        /// «–» a leg not swum yet.
        /// </summary>
        private static string RelayDockText(SwimReelScene s)
        {
            RelayBand b = RelayBandAt(s);
            CultureInfo ci = CultureInfo.InvariantCulture;
            int n = b.Shown != null ? b.Shown.Number : b.Next;
            List<string> parts = new List<string>();
            parts.Add(string.Format(ci, "{0}→{1} ", n, n + 1) + (b.HasTime ? (b.Running ? "≈" : "") + SwimRelay.Figure(b.Time) : "– –"));
            for (int i = 0; i < 4; i++)
            {
                if (b.LegTime[i].HasValue)
                {
                    SwimDakZones z = LegZones(s.Race, i);
                    string dak = b.LegDak[i].HasValue ? SwimDakZones.Text(b.LegDak[i].Value) + (z != null ? " " + SwimDakZones.Names[z.ZoneOf(b.LegDak[i].Value)] : "") : "–";
                    parts.Add(string.Format(ci, "{0}:{1} {2}", i + 1, SwimReference.FormatTime(b.LegTime[i].Value), dak));
                }
                else if (i == b.Leg)
                {
                    parts.Add(string.Format(ci, "{0}:≈{1}", i + 1, SwimReference.FormatTime(b.LegClock)));
                }
                else
                {
                    parts.Add(string.Format(ci, "{0}:–", i + 1));
                }
            }

            return string.Join(" | ", parts.ToArray());
        }

        /// <summary>The band of a relay at the bottom, tilted back as the band of the final, rising at the ignition.</summary>
        private static void DrawRelayDock(Graphics g, SwimReelScene s, Layout L, Ignition ig)
        {
            float rise = ig.Fade(1.0, 0.6);
            if (rise <= 0.01f)
                return;

            RelayBand b = RelayBandAt(s);
            float k = L.K, bottom = L.H - L.M;
            double tilt = 82 - (82 - DockTilt) * rise;
            float drop = 36 * k * (1 - rise);
            RectangleF place = RectangleF.FromLTRB(0, bottom - 128 * k, L.W, Math.Min(L.H, bottom + 10 * k));
            SwimHud.LayerTilted(g, place, rise, L.DialX, bottom, tilt, DockEye * k, drop, layer => DrawRelayDockFlat(layer, s, L, ig, b));
        }

        /// <summary>The band of a relay as it lies flat (the layer tilts it).</summary>
        private static void DrawRelayDockFlat(Graphics g, SwimReelScene s, Layout L, Ignition ig, RelayBand b)
        {
            float k = L.K, left = L.M, right = L.W - L.M, bottom = L.H - L.M;
            float side = bottom - 82 * k;
            int zone = b.HasTime && !b.Running ? SwimRelay.Zone(b.Time) : -1;
            Color tone = zone >= 0 ? exchangeColors[zone] : SwimTheme.Accent;

            // The glass of the band of the final, its line of light in the colour of the zone of the last exchange, its pulse at the feet.
            DrawDockGlass(g, L, ig, new Dock { Since = b.Since }, tone);

            float texts = ig.Fade(1.6, 0.3);
            if (texts > 0.01f)
            {
                Font caption = F(7.1f, k, false, FontStyle.Bold);
                Caps(g, SwimLang.T("ΑΛΛΑΓΗ ΣΚΥΤΑΛΗΣ · ΣΤΟΧΟΣ 0.10–0.20 S"), caption, Alpha(SwimTheme.AccentLight, texts), left + 18 * k, side + 5 * k);
                Caps(g, SwimLang.T("ΚΟΛΥΜΒΗΤΕΣ · ΧΡΟΝΟΣ ΣΚΕΛΟΥΣ · ΔΑΚ"), caption, Alpha(SwimTheme.Dim, texts), right - 18 * k, side + 5 * k, true);
            }

            DrawRelayScale(g, L, ig, b, texts);
            DrawRelayPod(g, s, L, ig, b, tone);
            DrawRelayTiles(g, s, L, ig, b);
            DrawRelayStrip(g, s, L, ig, b, texts);
        }

        /// <summary>
        /// The scale of the time of an exchange on the left wing (its zones, the target outlined, the limits under it), the earlier exchanges
        /// as dots over it in the colours of their zones, the needle of the last one (pale while it runs) with its tip under the scale.
        /// </summary>
        private static void DrawRelayScale(Graphics g, Layout L, Ignition ig, RelayBand b, float texts)
        {
            float a = ig.Fade(1.5, 0.3);
            float k = L.K, cx = L.DialX, left = L.M, bottom = L.H - L.M, side = bottom - 82 * k;
            float x0 = left + 24 * k, x1 = cx - 124 * k, y = side + 24 * k, h = 9 * k;
            if (a <= 0.01f || x1 - x0 < 80 * k)
                return;

            CultureInfo ci = CultureInfo.InvariantCulture;
            Func<double, float> X = v => x0 + (float)((Math.Max(SwimRelay.ScaleFrom, Math.Min(SwimRelay.ScaleTo, v)) - SwimRelay.ScaleFrom) /
                (SwimRelay.ScaleTo - SwimRelay.ScaleFrom)) * (x1 - x0);
            double[] ends = { SwimRelay.ScaleFrom, SwimRelay.Invalid, SwimRelay.TargetFrom, SwimRelay.TargetTo, SwimRelay.Slow, SwimRelay.ScaleTo };
            for (int i = 0; i < 5; i++)
            {
                using (SolidBrush brush = new SolidBrush(Alpha(exchangeColors[i], 0.88 * a)))
                    g.FillRectangle(brush, RectangleF.FromLTRB(X(ends[i]), y, X(ends[i + 1]), y + h));
            }

            RectangleF target = RectangleF.FromLTRB(X(SwimRelay.TargetFrom) - k, y - 4 * k, X(SwimRelay.TargetTo) + k, y + h + 4 * k);
            using (Pen box = new Pen(Alpha(Color.White, 0.95 * a), Math.Max(1f, 2.2f * k)))
                g.DrawRectangle(box, target.X, target.Y, target.Width, target.Height);

            if (texts > 0.01f)
            {
                Font tf = F(8.25f, k);
                foreach (double v in new[] { SwimRelay.Invalid, SwimRelay.TargetFrom, SwimRelay.TargetTo, SwimRelay.Slow, SwimRelay.ScaleTo })
                {
                    bool end = v >= SwimRelay.ScaleTo - 1e-9;
                    string label = (v < 0 ? "−" + Math.Abs(v).ToString("0.00", ci) : v.ToString("0.00", ci)) + (end ? " s" : "");
                    Text(g, label, tf, Alpha(SwimTheme.Dim, texts), X(v), y + h + 14 * k, end ? StringAlignment.Far : StringAlignment.Center);
                }
            }

            // The earlier exchanges: a dot over the scale in the colour of the zone of each.
            int shown = b.Shown != null ? b.Shown.Number : 0;
            foreach (SwimExchange x in b.Exchanges.Where(e => e.Number < shown && e.Time.HasValue))
            {
                float dx = X(x.Time.Value), r = 2.8f * k;
                using (SolidBrush dot = new SolidBrush(Alpha(exchangeColors[SwimRelay.Zone(x.Time.Value)], a)))
                using (Pen ring = new Pen(Alpha(Color.FromArgb(2, 14, 24), 0.9 * a), Math.Max(1f, k)))
                {
                    g.FillEllipse(dot, dx - r, y - 6 * k - r, 2 * r, 2 * r);
                    g.DrawEllipse(ring, dx - r, y - 6 * k - r, 2 * r, 2 * r);
                }
            }

            if (!b.HasTime)
                return;

            float mx = X(b.Time);
            Color c = b.Running ? SwimTheme.AccentPale : Color.White;
            using (Pen glow = new Pen(Alpha(Color.White, 0.35 * a), 9 * k))
                g.DrawLine(glow, mx, y - 6 * k, mx, y + h + 4 * k);
            using (Pen pen = new Pen(Alpha(c, a), Math.Max(1.5f, 3.5f * k)))
                g.DrawLine(pen, mx, y - 6 * k, mx, y + h + 4 * k);
            using (SolidBrush tip = new SolidBrush(Alpha(c, a)))
                g.FillPolygon(tip, new[] { new PointF(mx - 6 * k, y + h + 10 * k), new PointF(mx + 6 * k, y + h + 10 * k), new PointF(mx, y + h + 3 * k) });
        }

        /// <summary>
        /// The pod: «ΑΛΛΑΓΗ n → n+1 · wall», the time raised as the value of the dial (the figures of the graphic of the exchange: running
        /// from the touch, then its time in the colour of its zone) and what it says; before the first touch «– –» and where it comes.
        /// </summary>
        private static void DrawRelayPod(Graphics g, SwimReelScene s, Layout L, Ignition ig, RelayBand b, Color tone)
        {
            float alpha = ig.Fade(1.45, 0.3);
            if (alpha <= 0.01f)
                return;

            CultureInfo ci = CultureInfo.InvariantCulture;
            float k = L.K, cx = L.DialX, bottom = L.H - L.M, top = bottom - 106 * k;
            int n = b.Shown != null ? b.Shown.Number : b.Next;
            int wall = n * s.Race.LegDistance;
            string head = string.Format(ci, SwimLang.T("ΑΛΛΑΓΗ {0} → {1}"), n, n + 1) + (b.Shown != null ? string.Format(ci, " · {0} {1}", wall, UnitCaps(s.Race)) : "");
            string big = b.HasTime ? SwimRelay.Figure(b.Time) : "– –";
            string under;
            Color uc;
            if (b.HasTime && b.Running)
            {
                under = SwimLang.T("● ΜΕΤΡΑΕΙ ΑΠΟ ΤΗΝ ΕΠΑΦΗ…");
                uc = SwimTheme.Accent;
            }
            else if (b.HasTime)
            {
                under = RelayPodVerdict(b.Time);
                uc = tone;
            }
            else if (b.Shown != null)
            {
                under = SwimLang.T("ΧΩΡΙΣ ΤΑ ΠΟΔΙΑ ΣΤΟ ΒΙΝΤΕΟ");
                uc = SwimTheme.Dim;
            }
            else
            {
                under = string.Format(ci, SwimLang.T("ΣΤΑ {0} {1}"), wall, UnitCaps(s.Race));
                uc = SwimTheme.Dim;
            }

            Font label = F(6.75f, k, false, FontStyle.Bold);
            float lw = SwimTheme.TrackedWidth(g, head, label, 0.2f);
            Caps(g, head, label, Alpha(SwimTheme.Dim, alpha), cx - lw / 2, top + 4 * k, false, 0.2f);

            Font font = SwimTheme.Display(Math.Max(4f, (float)Math.Round(23.25f * k * 4) / 4));
            RaisedText(g, big, font, cx, top + 13 * k, k, alpha, tone);

            Font small = F(7.1f, k, false, FontStyle.Bold);
            float uw = SwimTheme.TrackedWidth(g, under, small, 0.1f);
            if (uw > 200 * k)
            {
                small = F(6.25f, k, false, FontStyle.Bold);
                uw = SwimTheme.TrackedWidth(g, under, small, 0.1f);
            }

            Caps(g, under, small, Alpha(uc, alpha), cx - uw / 2, top + 50 * k, false, 0.1f);
        }

        /// <summary>
        /// The four swimmers on the right wing: his dot, his number and his family name; the time of his leg once swum (the time of the leg
        /// running while he swims it), the ΔΑΚ of his leg with its zone under it; a leg not swum yet dimmer. They turn up one by one at the
        /// ignition.
        /// </summary>
        private static void DrawRelayTiles(Graphics g, SwimReelScene s, Layout L, Ignition ig, RelayBand b)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            float k = L.K, cx = L.DialX, right = L.W - L.M, bottom = L.H - L.M, side = bottom - 82 * k;
            float x0 = cx + 118 * k, x1 = right - 18 * k, gap = 8 * k;
            float w = (x1 - x0 - 3 * gap) / 4, h = 48 * k, top = side + 16 * k;
            if (w < 44 * k)
                return;

            Font small = F(6.4f, k, false, FontStyle.Bold), value = F(12.75f, k, true), low = F(6f, k, false, FontStyle.Bold);
            for (int i = 0; i < 4; i++)
            {
                float q = ig.Fade(1.5 + 0.06 * i, 0.3);
                if (q <= 0.01f)
                    continue;

                bool done = b.LegTime[i].HasValue, now = !done && i == b.Leg;
                float alpha = q * (done || now ? 1f : 0.7f);
                RectangleF r = new RectangleF(x0 + i * (w + gap), top, w, h);
                GraphicsState state = g.Save();
                try
                {
                    if (q < 0.999f)
                    {
                        // At the ignition the tile turns up about its lower edge.
                        g.TranslateTransform(0, r.Bottom);
                        g.ScaleTransform(1, Math.Max(0.02f, q));
                        g.TranslateTransform(0, -r.Bottom);
                    }

                    DrawDockTile(g, r, k, alpha, SwimTheme.Accent);
                    if (now)
                    {
                        using (GraphicsPath path = SwimTheme.Rounded(r, 6 * k))
                        using (Pen pen = new Pen(Alpha(SwimTheme.Accent, 0.8 * alpha), Math.Max(1f, 1.4f * k)))
                            g.DrawPath(pen, path);
                    }

                    // The dot, the number, the family name.
                    float tx = r.Left + 6 * k, ty = r.Top + 3 * k;
                    using (SolidBrush dot = new SolidBrush(Alpha(relayLegColors[i], alpha)))
                        g.FillEllipse(dot, tx, ty + 2.5f * k, 7 * k, 7 * k);
                    tx += 11 * k;
                    string number = (i + 1).ToString(ci);
                    Text(g, number, small, Alpha(SwimTheme.Text, alpha), tx, ty);
                    tx += Width(g, number, small) + 4 * k;
                    SwimRelayLeg swimmer = s.Race.RelayLeg(i + 1);
                    string name = swimmer != null ? SwimLang.Upper(swimmer.FamilyName) : "";
                    TextIn(g, name, small, Alpha(SwimTheme.Dim, alpha), RectangleF.FromLTRB(tx, ty - k, r.Right - 5 * k, ty + 11 * k));

                    // The time of the leg (running while he swims it).
                    string v = done ? SwimReference.FormatTime(b.LegTime[i].Value) : (now ? SwimReference.FormatTime(b.LegClock) : "– –");
                    Color vc = done ? Color.White : (now ? SwimTheme.Accent : SwimTheme.Faint);
                    float vw = Width(g, v, value);
                    Glow(g, v, value, Alpha(vc, alpha), r.Left + (r.Width - vw) / 2, r.Top + 13 * k, false, 0.6f * alpha, done ? SwimTheme.Accent : vc);

                    // Under it: the ΔΑΚ of the leg with its zone, or that he swims, or that he has not started.
                    List<KeyValuePair<string, Color>> words = new List<KeyValuePair<string, Color>>();
                    if (done)
                    {
                        words.Add(new KeyValuePair<string, Color>(SwimLang.T("ΔΑΚ "), SwimTheme.Dim));
                        words.Add(new KeyValuePair<string, Color>(b.LegDak[i].HasValue ? SwimDakZones.Text(b.LegDak[i].Value) : "–", SwimTheme.Text));
                        SwimDakZones z = LegZones(s.Race, i);
                        if (z != null && b.LegDak[i].HasValue)
                        {
                            int zi = z.ZoneOf(b.LegDak[i].Value);
                            words.Add(new KeyValuePair<string, Color>(" " + SwimLang.T(SwimDakZones.Names[zi]), zoneColors[zi]));
                        }
                    }
                    else if (now)
                    {
                        words.Add(new KeyValuePair<string, Color>(SwimLang.T("● ΣΤΟ ΝΕΡΟ"), SwimTheme.Accent));
                    }
                    else
                    {
                        words.Add(new KeyValuePair<string, Color>(SwimLang.T("ΔΕΝ ΞΕΚΙΝΗΣΕ"), SwimTheme.Faint));
                    }

                    float total = words.Sum(p => Width(g, p.Key, low));
                    float wx = r.Left + (r.Width - total) / 2;
                    foreach (KeyValuePair<string, Color> p in words)
                    {
                        Text(g, p.Key, low, Alpha(p.Value, alpha), wx, r.Top + 33 * k);
                        wx += Width(g, p.Key, low);
                    }
                }
                finally
                {
                    g.Restore(state);
                }
            }
        }

        /// <summary>
        /// Along the lower edge: the race from the start to the finish in the colours of the swimmers as far as it is swum, the exchanges
        /// at their walls in the colours of their zones with their times, the swimmer where he is, the last exchange in a pill on the right.
        /// </summary>
        private static void DrawRelayStrip(Graphics g, SwimReelScene s, Layout L, Ignition ig, RelayBand b, float texts)
        {
            float k = L.K, left = L.M, right = L.W - L.M, bottom = L.H - L.M, y = bottom - 12 * k;
            float a0 = left + 68 * k, a1 = right - 68 * k;
            int distance = Math.Max(1, s.Race.Distance), leg = Math.Max(1, s.Race.LegDistance);
            Func<double, float> X = d => a0 + (float)(Math.Max(0, Math.Min(distance, d)) / distance) * (a1 - a0);
            double t = s.Time;

            if (texts > 0.01f)
                Caps(g, SwimLang.T("ΑΓΩΝΑΣ"), F(6.75f, k, false, FontStyle.Bold), Alpha(SwimTheme.Dim, texts), left + 18 * k, y - 5 * k, false, 0.1f);

            using (Pen track = new Pen(Color.FromArgb(56, 56, 225, 255), 1f))
                g.DrawLine(track, a0, y, a1, y);
            for (int i = 0; i < 4; i++)
            {
                double from = i * leg, to = Math.Min((i + 1) * leg, b.At);
                if (to <= from)
                    continue;
                using (Pen pen = new Pen(Alpha(relayLegColors[i], 0.9), Math.Max(1f, 2.4f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, X(from), y, X(to), y);
            }

            Font vf = F(7.5f, k, true);
            SwimExchange lastDone = null;
            for (int n = 1; n <= 3; n++)
            {
                SwimExchange x = b.Exchanges.FirstOrDefault(e => e.Number == n);
                bool done = x != null && x.Time.HasValue && x.Touch.HasValue && x.FeetOff.HasValue && t >= Math.Max(x.Touch.Value, x.FeetOff.Value) - 1e-6;
                Color c = done ? exchangeColors[SwimRelay.Zone(x.Time.Value)] : SwimTheme.Faint;
                float dx = X(n * leg), r = 6 * k;
                using (SolidBrush brush = new SolidBrush(Alpha(c, done ? 1 : 0.9)))
                    g.FillPolygon(brush, new[] { new PointF(dx, y - r), new PointF(dx + r, y), new PointF(dx, y + r), new PointF(dx - r, y) });
                if (!done)
                    continue;
                lastDone = x;
                if (texts > 0.01f)
                    Text(g, SwimRelay.Figure(x.Time.Value), vf, Alpha(c, texts), dx + 10 * k, y - vf.GetHeight(g) / 2);
            }

            double finish = s.Reel != null && s.Reel.Finish.HasValue ? s.Reel.Finish.Value : double.PositiveInfinity;
            if (t > 0 && t < finish)
            {
                using (SolidBrush dot = new SolidBrush(SwimTheme.AccentPale))
                    g.FillEllipse(dot, X(b.At) - 3.2f * k, y - 3.2f * k, 6.4f * k, 6.4f * k);
            }

            // The last exchange in its pill on the right, in the colour of its zone.
            if (lastDone == null || texts <= 0.01f)
                return;

            string text = SwimRelay.Figure(lastDone.Time.Value) + " s";
            Font font = F(8.25f, k, true);
            float w = Width(g, text, font) + 12 * k, hh = 16 * k;
            RectangleF pill = new RectangleF(right - 6 * k - w, y - hh / 2, w, hh);
            Color zc = exchangeColors[SwimRelay.Zone(lastDone.Time.Value)];
            using (GraphicsPath path = SwimTheme.Rounded(pill, 5 * k))
            using (SolidBrush fill = new SolidBrush(Alpha(zc, 0.95 * texts)))
            using (Pen glow = new Pen(Alpha(zc, 0.3 * texts), Math.Max(2f, 3f * k)))
            {
                g.DrawPath(glow, path);
                g.FillPath(fill, path);
            }

            Text(g, text, font, Alpha(Color.FromArgb(6, 18, 28), texts), pill.Left + pill.Width / 2, pill.Top + pill.Height / 2, StringAlignment.Center, StringAlignment.Center);
        }
        #endregion
    }
}
