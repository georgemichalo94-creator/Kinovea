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
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using static Kinovea.ScreenManager.SwimSensorPaint;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.57.1) The peaks of the speed chosen by the coach on its chart: a part of the curve dragged with the mouse (its ends and its
    /// middle moved, ← → a peak further, a click on a peak leaves it out or takes it back), the mean of its peaks and what goes with it
    /// in the place of the roll, the parts kept (Enter) in the place of the phases to compare them. The peaks are those of the curve
    /// drawn (SwimSpeedPicks), the parts kept with the settings (SwimSensorPicks) by the attempt.
    /// </summary>
    public sealed partial class FormSwimSensorResults
    {
        private const int MaxKept = 20;
        private const double MinWidth = 0.05;

        // The part being chosen (null: none, the roll beside the speed), the parts kept of the attempt open and their first line shown,
        // the peaks and the troughs of its curve, the chart of the speed as last drawn (for the mouse) and the box of the parts kept.
        private SwimSpeedPick pick;
        private List<SwimSpeedPick> kept = new List<SwimSpeedPick>();
        private string keptKey;
        private int keptTop;
        private Model peaksOf;
        private List<int> pickPeaks = new List<int>();
        private List<int> pickTroughs = new List<int>();
        private SwimPlot speedPlot;
        private Model speedModel;
        private RectangleF keptArea = RectangleF.Empty;

        // The mouse on the speed: 0 nothing, 1 a new part, 2 the part moved, 3 its start, 4 its end; where it went down (page), its time,
        // the part then.
        private int drag;
        private PointF dragDown;
        private double dragAt;
        private double dragFrom;
        private double dragTo;
        private bool dragMoved;
        private SwimSpeedPick dragBefore;

        private static readonly Color PickFill = Color.FromArgb(26, 20, 6);
        private static readonly Color PickDark = Color.FromArgb(9, 17, 29);

        /// <summary>Another attempt open: nothing chosen, its parts kept read when it is drawn.</summary>
        private void ResetPicks()
        {
            pick = null;
            kept = new List<SwimSpeedPick>();
            keptKey = null;
            keptTop = 0;
            peaksOf = null;
            pickPeaks = new List<int>();
            pickTroughs = new List<int>();
            speedPlot = null;
            speedModel = null;
            drag = 0;
            dragBefore = null;
        }

        /// <summary>A part chosen on the speed of the attempt open, drawn.</summary>
        private bool Picking(Model m)
        {
            return pick != null && m != null && speedModel == m;
        }

        private void KeptOf(Model m)
        {
            if (m == null || keptKey == m.Key)
                return;

            keptKey = m.Key;
            keptTop = 0;
            kept = string.IsNullOrEmpty(m.Key) ? new List<SwimSpeedPick>() : SwimSensorPicks.Of(m.Key);
        }

        /// <summary>The peaks and the troughs of the speed drawn of an attempt (from its time 0 to where its speed is known).</summary>
        private void PeaksOf(Model m)
        {
            if (peaksOf == m)
                return;

            peaksOf = m;
            SwimImuAnalysis a = m.A;
            int n = Math.Min(a.T.Length, a.Speed.Length), i0 = 0, i1 = n - 1;
            double org = Org(m);
            while (i0 < n && a.T[i0] < org)
                i0++;
            while (i1 >= 0 && !double.IsNaN(m.SpeedEnd) && a.T[i1] > m.SpeedEnd)
                i1--;

            List<int> peaks, troughs;
            SwimSpeedPicks.Extrema(a.T, a.Speed, i0, i1, out peaks, out troughs);
            pickPeaks = peaks;
            pickTroughs = troughs;
        }

        private static double Org(Model m)
        {
            return double.IsNaN(m.Origin) ? 0 : m.Origin;
        }

        private SwimSpeedPickResult Measure(Model m, SwimSpeedPick p)
        {
            PeaksOf(m);
            return SwimSpeedPicks.Measure(m.A.T, m.A.Speed, pickPeaks, pickTroughs, p);
        }

        /// <summary>The part kept that is the part chosen (its ends and its peaks left out), else -1.</summary>
        private int ActiveKept(Model m)
        {
            if (pick == null || m == null)
                return -1;

            PeaksOf(m);
            for (int k = 0; k < kept.Count; k++)
            {
                SwimSpeedPick x = kept[k];
                if (!x.Same(pick))
                    continue;

                bool same = true;
                foreach (int i in pickPeaks)
                {
                    double t = m.A.T[i];
                    if (t >= pick.From && t <= pick.To && x.IsOut(t) != pick.IsOut(t))
                    {
                        same = false;
                        break;
                    }
                }

                if (same)
                    return k;
            }

            return -1;
        }

        private static double Round2(double v)
        {
            return double.IsNaN(v) ? double.NaN : Math.Round(v, 2, MidpointRounding.AwayFromZero);
        }

        private static string F2(double v)
        {
            return double.IsNaN(v) ? "—" : v.ToString("0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>Where the time of the chart can go: its time 0 to where the speed is known.</summary>
        private void SpanOf(Model m, out double lo, out double hi)
        {
            SwimImuAnalysis a = m.A;
            double org = Org(m);
            lo = org;
            hi = a.T.Length > 0 ? a.T[a.T.Length - 1] : org;
            if (!double.IsNaN(m.SpeedEnd))
                hi = Math.Min(hi, m.SpeedEnd);
            if (speedPlot != null)
            {
                lo = Math.Max(lo, org + speedPlot.T0);
                hi = Math.Min(hi, org + speedPlot.T1);
            }

            if (hi < lo)
                hi = lo;
        }

        /// <summary>The time of the sensor at a place of the page on the chart of the speed.</summary>
        private double TimeAt(float x)
        {
            SwimPlot p = speedPlot;
            return Org(speedModel) + p.T0 + (x - p.Area.Left) / Math.Max(1f, p.Area.Width) * (p.T1 - p.T0);
        }

        private static RectangleF BandOf(SwimPlot p, double org, SwimSpeedPick k)
        {
            float x0 = Math.Max(p.Area.Left, p.X(k.From - org)), x1 = Math.Min(p.Area.Right, p.X(k.To - org));
            return x1 > x0 ? new RectangleF(x0, p.Area.Top, x1 - x0, p.Area.Height) : RectangleF.Empty;
        }

        /// <summary>The head at a time of the sensor (m), NaN where the speed is not known.</summary>
        private static double HeadAt(Model m, double t)
        {
            SwimImuAnalysis a = m.A;
            if (a.Distance.Length != a.T.Length || a.T.Length == 0 || double.IsNaN(t) || t < a.Motion || (!double.IsNaN(m.SpeedEnd) && t > m.SpeedEnd))
                return double.NaN;

            int i = Array.BinarySearch(a.T, t);
            if (i < 0)
                i = ~i;
            i = Math.Max(0, Math.Min(a.T.Length - 1, i));
            return a.Distance[i] + m.HeadOffset;
        }

        /// <summary>
        /// The name of a part by the phases of its peaks kept: «Δελφινισμοί 1–4», «Κολύμβηση», «Δελφινισμοί 5–6 + κολύμβηση», the cycles
        /// of a breaststroke; «Κορυφές» without phases.
        /// </summary>
        private static string PickName(SwimImuAnalysis a, SwimSpeedPickResult r)
        {
            if (r.Kept.Count == 0)
                return SwimLang.T("Χωρίς κορυφές");

            List<string> parts = new List<string>();
            string kind = null, word = "";
            int lo = 0, hi = 0;
            foreach (int i in r.Kept)
            {
                double t = a.T[i];
                SwimImuAnalysis.Phase ph = a.Phases.FirstOrDefault(x => t >= x.From && t < x.To) ?? a.Phases.LastOrDefault(x => t >= x.From && t <= x.To);
                string k = ph == null ? "" : ph.Kind == "legs" || ph.Kind == "arms" ? "cycle" : ph.Kind;
                int number = ph != null ? ph.Number : 0;
                if (k == kind && (k == "kick" || k == "cycle"))
                {
                    lo = Math.Min(lo, number);
                    hi = Math.Max(hi, number);
                    continue;
                }

                if (k == kind)
                    continue;

                if (kind != null)
                    parts.Add(PartWord(kind, word, lo, hi));
                kind = k;
                word = ph != null ? ph.Name : "";
                lo = hi = number;
            }

            parts.Add(PartWord(kind, word, lo, hi));
            string name = string.Join(" + ", parts.Distinct());
            return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : name;
        }

        private static string PartWord(string kind, string name, int lo, int hi)
        {
            string range = lo == hi ? lo.ToString(CultureInfo.InvariantCulture) : lo.ToString(CultureInfo.InvariantCulture) + "–" + hi.ToString(CultureInfo.InvariantCulture);
            switch (kind)
            {
                case "kick":
                    return (lo == hi ? SwimLang.T("δελφινισμός") : SwimLang.T("δελφινισμοί")) + " " + range;
                case "cycle":
                    return (lo == hi ? SwimLang.T("κύκλος") : SwimLang.T("κύκλοι")) + " " + range;
                case "":
                    return SwimLang.T("κορυφές");
                default:
                    return (name ?? "").ToLowerInvariant();
            }
        }

        #region Drawing
        /// <summary>Under the curve: the parts kept (faint, each with its number, the one chosen apart) and the part chosen.</summary>
        private void PickBand(Graphics g, SwimPlot p, Model m)
        {
            double org = Org(m);
            int active = ActiveKept(m);
            for (int k = 0; k < kept.Count; k++)
            {
                if (k == active)
                    continue;

                RectangleF r = BandOf(p, org, kept[k]);
                if (r.Width <= 0)
                    continue;

                using (SolidBrush b = new SolidBrush(Color.FromArgb(16, SwimTheme.Amber)))
                    g.FillRectangle(b, r);
                using (Pen e = new Pen(Color.FromArgb(110, SwimTheme.Amber), 1.2f) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(e, r.Left, r.Top, r.Left, r.Bottom);
                    g.DrawLine(e, r.Right, r.Top, r.Right, r.Bottom);
                }

                string n = (k + 1).ToString(CultureInfo.InvariantCulture);
                Font f = Px(13, FontStyle.Bold);
                RectangleF badge = new RectangleF(r.Left + 5, r.Top + 44, Width(g, n, f) + 12, 19);
                using (GraphicsPath path = SwimTheme.Rounded(badge, 5))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(190, SwimTheme.Amber)))
                    g.FillPath(b, path);
                Say(g, n, f, PickFill, badge.X + 6, badge.Y + 1);
            }

            if (pick == null)
                return;

            RectangleF band = BandOf(p, org, pick);
            if (band.Width > 0)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(36, SwimTheme.Amber)))
                    g.FillRectangle(b, band);
            }
        }

        /// <summary>Over the curve: the ends of the part, its peaks (numbered; those left out hollow), its troughs, the mean of its peaks,
        /// the mean of the speed over it and its label; the other peaks of the curve small.</summary>
        private void PickMarks(Graphics g, SwimPlot p, Model m)
        {
            if (pick == null)
                return;

            SwimImuAnalysis a = m.A;
            double org = Org(m);
            RectangleF band = BandOf(p, org, pick);
            if (band.Width <= 0)
                return;

            SwimSpeedPickResult r = Measure(m, pick);
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(170, SwimTheme.Accent)))
            {
                foreach (int i in pickPeaks)
                {
                    if (r.Peaks.Contains(i))
                        continue;

                    float x = p.X(a.T[i] - org);
                    if (x < p.Area.Left || x > p.Area.Right)
                        continue;

                    float y = p.Y(a.Speed[i]);
                    g.FillEllipse(dot, x - 2.5f, y - 2.5f, 5, 5);
                }
            }

            using (Pen edge = new Pen(SwimTheme.Amber, 2f))
            {
                g.DrawLine(edge, band.Left, band.Top, band.Left, band.Bottom);
                g.DrawLine(edge, band.Right, band.Top, band.Right, band.Bottom);
            }

            float mid = p.Area.Top + p.Area.Height * 0.5f;
            EdgeHandle(g, band.Left, mid);
            EdgeHandle(g, band.Right, mid);
            MoveGrip(g, (band.Left + band.Right) / 2, p.Area.Bottom - 30);

            float x0 = band.Left + 3, x1 = band.Right - 3;
            if (!double.IsNaN(r.MeanSpeed))
            {
                using (Pen dots = new Pen(SwimTheme.Accent, 2f) { DashStyle = DashStyle.Dot })
                    g.DrawLine(dots, x0, p.Y(r.MeanSpeed), x1, p.Y(r.MeanSpeed));
            }

            if (!double.IsNaN(r.MeanPeaks))
            {
                using (Pen dash = new Pen(SwimTheme.Amber, 2f) { DashPattern = new[] { 4f, 2.5f } })
                    g.DrawLine(dash, x0, p.Y(r.MeanPeaks), x1, p.Y(r.MeanPeaks));
            }

            using (Pen ring = new Pen(Color.FromArgb(225, SwimTheme.Text), 1.6f))
            using (SolidBrush fill = new SolidBrush(PickDark))
            {
                foreach (int i in r.Troughs)
                {
                    float x = p.X(a.T[i] - org), y = p.Y(a.Speed[i]);
                    g.FillEllipse(fill, x - 4, y - 4, 8, 8);
                    g.DrawEllipse(ring, x - 4, y - 4, 8, 8);
                }
            }

            List<RectangleF> labels = new List<RectangleF>();
            Font nf = Px(15, FontStyle.Bold), of = Px(13, FontStyle.Bold);
            int n = 0;
            foreach (int i in r.Peaks)
            {
                float x = p.X(a.T[i] - org), y = p.Y(a.Speed[i]);
                if (r.Kept.Contains(i))
                {
                    n++;
                    using (SolidBrush b = new SolidBrush(SwimTheme.Amber))
                        g.FillEllipse(b, x - 7, y - 7, 14, 14);
                    using (Pen ring = new Pen(PickDark, 2f))
                        g.DrawEllipse(ring, x - 7, y - 7, 14, 14);
                    string s = n.ToString(CultureInfo.InvariantCulture);
                    float w = Width(g, s, nf);
                    Say(g, s, nf, SwimTheme.Amber, x - w / 2, y - 31);
                    labels.Add(new RectangleF(x - w / 2 - 3, y - 33, w + 6, 26));
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(PickDark))
                        g.FillEllipse(b, x - 7, y - 7, 14, 14);
                    using (Pen ring = new Pen(SwimTheme.Amber, 2f) { DashStyle = DashStyle.Dot })
                        g.DrawEllipse(ring, x - 7, y - 7, 14, 14);
                    string s = SwimLang.T("έξω");
                    float w = Width(g, s, of);
                    Say(g, s, of, Color.FromArgb(215, SwimTheme.Amber), x - w / 2, y - 29);
                    labels.Add(new RectangleF(x - w / 2 - 3, y - 31, w + 6, 24));
                }
            }

            // The label of the part: below the names of the events, else where it hides no number of a peak.
            string chip = r.Kept.Count == 0 ? SwimLang.T("καμία κορυφή") : r.Kept.Count == 1
                ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("1 κορυφή · μέση {0}"), F2(Round2(r.MeanPeaks)))
                : string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} κορυφές · μέση {1}"), r.Kept.Count, F2(Round2(r.MeanPeaks)));
            Font cf = Px(15, FontStyle.Bold);
            float cw = Width(g, chip, cf) + 28, ch = 28;
            float cx = Math.Max(p.Area.Left + 2, Math.Min(p.Area.Right - cw - 2, (band.Left + band.Right) / 2 - cw / 2));
            RectangleF cr = RectangleF.Empty;
            foreach (float cy in new[] { p.Area.Top + 42, p.Area.Top + 4, p.Area.Bottom - 70 })
            {
                RectangleF c = new RectangleF(cx, cy, cw, ch);
                if (!labels.Any(l => l.IntersectsWith(c)))
                {
                    cr = c;
                    break;
                }
            }

            if (cr.Width <= 0)
                cr = new RectangleF(cx, p.Area.Top + 42, cw, ch);
            Card(g, cr, PickFill, SwimTheme.Amber, 1.6f);
            Say(g, chip, cf, SwimTheme.Amber, cr.X + 14, cr.Y + 4);
        }

        /// <summary>A handle of an end of the part (it is dragged).</summary>
        private static void EdgeHandle(Graphics g, float x, float y)
        {
            RectangleF r = new RectangleF(x - 6, y - 16, 12, 32);
            using (GraphicsPath path = SwimTheme.Rounded(r, 4))
            using (SolidBrush b = new SolidBrush(SwimTheme.Amber))
            using (Pen ring = new Pen(PickDark, 1.5f))
            {
                g.FillPath(b, path);
                g.DrawPath(ring, path);
            }

            using (Pen grip = new Pen(PickFill, 1.4f))
            {
                g.DrawLine(grip, x - 2, y - 8, x - 2, y + 8);
                g.DrawLine(grip, x + 2, y - 8, x + 2, y + 8);
            }
        }

        /// <summary>The grip of the part (it moves the whole part): a pill with an arrow each side.</summary>
        private static void MoveGrip(Graphics g, float x, float y)
        {
            RectangleF r = new RectangleF(x - 22, y - 10, 44, 20);
            using (GraphicsPath path = SwimTheme.Rounded(r, 10))
            using (SolidBrush b = new SolidBrush(SwimTheme.Amber))
                g.FillPath(b, path);
            using (SolidBrush dark = new SolidBrush(PickFill))
            {
                g.FillPolygon(dark, new[] { new PointF(x - 14, y), new PointF(x - 7, y - 5), new PointF(x - 7, y + 5) });
                g.FillPolygon(dark, new[] { new PointF(x + 14, y), new PointF(x + 7, y - 5), new PointF(x + 7, y + 5) });
            }

            using (Pen line = new Pen(PickFill, 1.6f))
                g.DrawLine(line, x - 7, y, x + 7, y);
        }

        /// <summary>In the place of the roll: the mean of the peaks kept of the part, each peak, the speed over it, its troughs, its rhythm,
        /// from when to when.</summary>
        private void PickCard(Graphics g, Model m, RectangleF box)
        {
            SwimImuAnalysis a = m.A;
            double org = Org(m);
            SwimSpeedPickResult r = Measure(m, pick);
            int active = ActiveKept(m);
            Card(g, box, PickFill, SwimTheme.Amber, 2f);
            string title = SwimLang.Upper(SwimLang.T("Επιλογή κορυφών"));
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, title, TitleFont, amber, box.X + 20, box.Y + 12, 0.12f);
            string esc = SwimLang.T("Esc: ξανά το ρολάρισμα");
            Font ef = Px(14);
            Link(g, esc, ef, SwimTheme.Dim, box.Right - 20 - Width(g, esc, ef), box.Y + 18, ClearPick);

            // The mean of the peaks kept, big, and what it is of.
            double mp = Round2(r.MeanPeaks);
            Font bf = Light(66), uf = Px(21);
            string big = F2(mp);
            float bw = Width(g, big, bf);
            Say(g, big, bf, double.IsNaN(mp) ? SwimTheme.Faint : SwimTheme.Text, box.X + 18, box.Y + 40);
            if (!double.IsNaN(mp))
                Say(g, "m/s", uf, SwimTheme.Dim, box.X + 18 + bw + 8, box.Y + 86);
            float cx = box.X + 18 + bw + 8 + Width(g, "m/s", uf) + 30;
            string what = r.Kept.Count == 0 ? SwimLang.T("καμία κορυφή κρατημένη") : r.Kept.Count == 1 ? SwimLang.T("μία κορυφή")
                : string.Format(CultureInfo.InvariantCulture, SwimLang.T("μέση των {0} κορυφών"), r.Kept.Count);
            using (Pen dash = new Pen(SwimTheme.Amber, 2f) { DashPattern = new[] { 4f, 2.5f } })
                g.DrawLine(dash, cx, box.Y + 69, cx + 18, box.Y + 69);
            Say(g, what, Px(18, FontStyle.Bold), SwimTheme.Text, cx + 26, box.Y + 57);
            Say(g, OutWords(r), Px(14.5f), SwimTheme.Dim, cx + 26, box.Y + 84);

            // Each peak kept, by its number on the chart.
            List<string> each = new List<string>();
            for (int k = 0; k < r.Kept.Count; k++)
                each.Add((k + 1).ToString(CultureInfo.InvariantCulture) + ": " + F2(Round2(a.Speed[r.Kept[k]])));
            Font vf = Px(16, FontStyle.Bold);
            string line = Fit(g, each, vf, box.Width - 40);
            Say(g, line, vf, SwimTheme.Amber, box.X + 20, box.Y + 124);

            float y = box.Y + 158, rowH = 32;
            using (Pen rule = new Pen(Color.FromArgb(66, 52, 22)))
                g.DrawLine(rule, box.X + 20, y - 4, box.Right - 20, y - 4);
            double mt = Round2(r.MeanTroughs), ms = Round2(r.MeanSpeed);
            double h0 = HeadAt(m, pick.From), h1 = HeadAt(m, pick.To);
            string times = (pick.From - org).ToString("0.00", CultureInfo.InvariantCulture) + " → " + (pick.To - org).ToString("0.00", CultureInfo.InvariantCulture) + " s";
            if (!double.IsNaN(h0) && !double.IsNaN(h1))
                times += " · " + h0.ToString("0.0", CultureInfo.InvariantCulture) + " → " + h1.ToString("0.0", CultureInfo.InvariantCulture) + " " + SwimLang.T("μ.");
            string rate = double.IsNaN(r.Rate) ? "—" : string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} κορυφές/s · {1} το λεπτό"),
                r.Rate.ToString("0.00", CultureInfo.InvariantCulture), Math.Round(r.Rate * 60).ToString(CultureInfo.InvariantCulture));
            string[][] rows =
            {
                new[] { SwimLang.T("μέση ταχύτητα της περιοχής"), double.IsNaN(ms) ? "—" : F2(ms) + " m/s", "speed" },
                new[] { SwimLang.T("μέση των κοιλάδων"), double.IsNaN(mt) ? "—" : F2(mt) + " m/s", "" },
                new[] { SwimLang.T("κορυφή − κοιλάδα"), double.IsNaN(mp) || double.IsNaN(mt) ? "—" : F2(mp - mt) + " m/s", "" },
                new[] { SwimLang.T("ρυθμός"), rate, "" },
                new[] { SwimLang.T("από → ως"), times, "" }
            };

            Font lf = Px(16.5f), rf = Px(16.5f, FontStyle.Bold);
            for (int k = 0; k < rows.Length; k++)
            {
                float ry = y + k * rowH;
                float lx = box.X + 20;
                if (rows[k][2] == "speed")
                {
                    using (Pen dots = new Pen(SwimTheme.Accent, 2f) { DashStyle = DashStyle.Dot })
                        g.DrawLine(dots, lx, ry + 12, lx + 18, ry + 12);
                    lx += 26;
                }

                Say(g, rows[k][0], lf, SwimTheme.Dim, lx, ry + 2);
                Color c = rows[k][2] == "speed" ? SwimTheme.Accent : SwimTheme.Text;
                Say(g, rows[k][1], rf, c, box.Right - 20 - Width(g, rows[k][1], rf), ry + 2);
                if (k < rows.Length - 1)
                {
                    using (Pen rule = new Pen(Color.FromArgb(46, 38, 18)))
                        g.DrawLine(rule, box.X + 20, ry + rowH - 2, box.Right - 20, ry + rowH - 2);
                }
            }

            string keys = active >= 0
                ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("κρατημένη ως {0} · Delete: σβήσ' την · ← →: μία κορυφή πέρα"), active + 1)
                : SwimLang.T("Enter: κράτα την · ← →: μία κορυφή πέρα · κλικ σε κορυφή: μέσα / έξω");
            Say(g, keys, Px(14), SwimTheme.Dim, box.X + 20, box.Bottom - 32);
        }

        /// <summary>Which peaks of the part are left out (by their place among its peaks), or how many it has.</summary>
        private static string OutWords(SwimSpeedPickResult r)
        {
            int total = r.Peaks.Count;
            List<int> outs = new List<int>();
            for (int k = 0; k < r.Peaks.Count; k++)
            {
                if (!r.Kept.Contains(r.Peaks[k]))
                    outs.Add(k + 1);
            }

            if (total == 0)
                return SwimLang.T("καμία κορυφή στην περιοχή");
            if (outs.Count == 0)
                return total == 1 ? SwimLang.T("1 κορυφή στην περιοχή") : string.Format(CultureInfo.InvariantCulture, SwimLang.T("όλες οι {0} κορυφές της περιοχής"), total);
            if (outs.Count == 1)
                return string.Format(CultureInfo.InvariantCulture, SwimLang.T("η {0}η από τις {1} έξω με κλικ"), outs[0], total);
            if (outs.Count == 2)
                return string.Format(CultureInfo.InvariantCulture, SwimLang.T("η {0}η και η {1}η από τις {2} έξω με κλικ"), outs[0], outs[1], total);
            return string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} από τις {1} έξω με κλικ"), outs.Count, total);
        }

        /// <summary>Texts joined by « · » as many as fit a width, «…» for the rest.</summary>
        private static string Fit(Graphics g, List<string> parts, Font f, float width)
        {
            string all = string.Join(" · ", parts);
            if (Width(g, all, f) <= width)
                return all;

            for (int n = parts.Count - 1; n > 0; n--)
            {
                string s = string.Join(" · ", parts.Take(n)) + " · …";
                if (Width(g, s, f) <= width)
                    return s;
            }

            return "…";
        }

        /// <summary>A text cut to a width, «…» at its end when cut.</summary>
        private static string Clip(Graphics g, string text, Font f, float width)
        {
            if (Width(g, text, f) <= width)
                return text;

            for (int n = text.Length - 1; n > 0; n--)
            {
                string s = text.Substring(0, n).TrimEnd() + "…";
                if (Width(g, s, f) <= width)
                    return s;
            }

            return "…";
        }

        /// <summary>In the place of the phases: the parts kept of the attempt (the mean of their peaks, the speed over them, against the
        /// first), the one chosen marked; a click on one chooses it, ✕ forgets it; the part chosen not kept yet with its Enter.</summary>
        private void KeptCard(Graphics g, Model m, RectangleF box)
        {
            keptArea = box;
            double org = Org(m);
            Card(g, box, PickDark, Color.FromArgb(30, 60, 80));
            string title = SwimLang.Upper(SwimLang.T("Οι επιλογές που κράτησες"));
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, title, TitleFont, amber, box.X + 20, box.Y + 12, 0.12f);

            float right = box.Right - 12, colVs = right - 40, colMean = colVs - 92, colPeaks = colMean - 96;
            Font hf = Px(14, FontStyle.Bold);
            foreach (KeyValuePair<float, string> h in new[]
            {
                new KeyValuePair<float, string>(colPeaks, SwimLang.T("κορυφές")),
                new KeyValuePair<float, string>(colMean, SwimLang.T("μέση")),
                new KeyValuePair<float, string>(colVs, SwimLang.T("vs 1"))
            })
            {
                Say(g, h.Value, hf, SwimTheme.Amber, h.Key - Width(g, h.Value, hf), box.Y + 19);
            }

            int active = ActiveKept(m);
            bool candidate = Picking(m) && active < 0;
            int fit = candidate ? 2 : 3;
            keptTop = Math.Max(0, Math.Min(keptTop, kept.Count - fit));
            float y = box.Y + 48;
            double first = kept.Count > 0 ? Round2(Measure(m, kept[0]).MeanPeaks) : double.NaN;
            for (int k = keptTop; k < Math.Min(kept.Count, keptTop + fit); k++)
            {
                int index = k;
                SwimSpeedPick x = kept[k];
                SwimSpeedPickResult r = Measure(m, x);
                RectangleF row = new RectangleF(box.X + 12, y, box.Width - 24, 40);
                bool on = k == active;
                Card(g, row, on ? Color.FromArgb(44, 33, 12) : Color.FromArgb(12, 27, 40), on ? SwimTheme.Amber : Color.FromArgb(26, 54, 70), on ? 1.6f : 1f);
                RectangleF badge = new RectangleF(row.X + 10, row.Y + 9, 22, 22);
                using (GraphicsPath path = SwimTheme.Rounded(badge, 5))
                using (SolidBrush b = new SolidBrush(SwimTheme.Amber))
                    g.FillPath(b, path);
                string n = (k + 1).ToString(CultureInfo.InvariantCulture);
                Font bf = Px(14, FontStyle.Bold);
                Say(g, n, bf, PickFill, badge.X + (badge.Width - Width(g, n, bf)) / 2, badge.Y + 2);

                float nameRight = colPeaks - 60;
                Font nf = Px(16, FontStyle.Bold), sf = Px(13);
                string name = Clip(g, PickName(m.A, r), nf, nameRight - row.X - 44);
                Say(g, name, nf, SwimTheme.Text, row.X + 44, row.Y + 2);
                string count = r.Kept.Count == 1 ? SwimLang.T("1 κορυφή") : string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} κορυφές"), r.Kept.Count);
                string sub = count + " · " + (x.From - org).ToString("0.00", CultureInfo.InvariantCulture) + " → " + (x.To - org).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                Say(g, sub, sf, SwimTheme.Dim, row.X + 44, row.Y + 21);

                double mp = Round2(r.MeanPeaks), ms = Round2(r.MeanSpeed);
                Font vf = Px(19, FontStyle.Bold), df = Px(15, FontStyle.Bold);
                Say(g, F2(mp), vf, SwimTheme.Amber, colPeaks - Width(g, F2(mp), vf), row.Y + 7);
                Say(g, F2(ms), vf, SwimTheme.Accent, colMean - Width(g, F2(ms), vf), row.Y + 7);
                if (k > 0 && !double.IsNaN(mp) && !double.IsNaN(first))
                {
                    double d = Round2(mp - first);
                    string ds = (d > 0 ? "+" : d < 0 ? "−" : "±") + Math.Abs(d).ToString("0.00", CultureInfo.InvariantCulture);
                    Color dc = d > 0 ? SwimTheme.Green : d < 0 ? SwimTheme.Red : SwimTheme.Dim;
                    Say(g, ds, df, dc, colVs - Width(g, ds, df), row.Y + 11);
                }

                // ✕ forgets it (before the line: the first place found wins), the line chooses it.
                float qx = right - 18, qy = row.Y + 20;
                using (Pen cross = new Pen(SwimTheme.Dim, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(cross, qx - 5, qy - 5, qx + 5, qy + 5);
                    g.DrawLine(cross, qx - 5, qy + 5, qx + 5, qy - 5);
                }

                links.Add(new KeyValuePair<RectangleF, Action>(new RectangleF(qx - 14, qy - 14, 28, 28), () => ForgetKept(m, index)));
                links.Add(new KeyValuePair<RectangleF, Action>(row, () => ChooseKept(index)));
                y += 44;
            }

            if (candidate)
            {
                RectangleF dr = new RectangleF(box.X + 12, y, box.Width - 24, 34);
                using (GraphicsPath path = SwimTheme.Rounded(dr, 9))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 15, 9)))
                using (Pen dash = new Pen(Color.FromArgb(170, SwimTheme.Amber), 1.4f) { DashPattern = new[] { 4f, 3f } })
                {
                    g.FillPath(b, path);
                    g.DrawPath(dash, path);
                }

                float px = dr.X + 22, py = dr.Y + dr.Height / 2;
                using (SolidBrush b = new SolidBrush(SwimTheme.Amber))
                    g.FillEllipse(b, px - 9, py - 9, 18, 18);
                using (Pen plus = new Pen(PickFill, 2.2f))
                {
                    g.DrawLine(plus, px - 4.5f, py, px + 4.5f, py);
                    g.DrawLine(plus, px, py - 4.5f, px, py + 4.5f);
                }

                string keep = kept.Count >= MaxKept ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("ως {0} επιλογές: σβήσε μία για να κρατήσεις αυτή"), MaxKept)
                    : string.Format(CultureInfo.InvariantCulture, SwimLang.T("Enter: κράτα την επιλογή του γραφήματος ({0})"), kept.Count + 1);
                Say(g, keep, Px(15, FontStyle.Bold), SwimTheme.Text, dr.X + 40, dr.Y + 7);
                links.Add(new KeyValuePair<RectangleF, Action>(dr, () => Keep(m)));
                y += 38;
                if (kept.Count == 0)
                {
                    Say(g, SwimLang.T("Κράτα επιλογές για να τις συγκρίνεις μεταξύ τους:"), Px(14.5f), SwimTheme.Dim, box.X + 20, y + 6);
                    Say(g, SwimLang.T("π.χ. τους 4 πρώτους δελφινισμούς με τους 4 τελευταίους."), Px(14.5f), SwimTheme.Dim, box.X + 20, y + 28);
                }
            }

            if (kept.Count > fit)
            {
                string more = string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0}–{1} από {2} · ροδέλα"), keptTop + 1, Math.Min(kept.Count, keptTop + fit), kept.Count);
                Font mf = Px(12.5f);
                Say(g, more, mf, SwimTheme.Faint, box.Right - 20 - Width(g, more, mf), box.Bottom - 19);
            }
        }
        #endregion

        #region The mouse and the keys
        private PointF PageOf(MouseEventArgs e)
        {
            return new PointF((e.X - shift.X) / scale, (e.Y - shift.Y) / scale);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;

            try { PickDown(PageOf(e)); }
            catch (Exception ex) { drag = 0; log.Error("The mouse on the speed of the window of the sensor.", ex); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || drag == 0)
                return;

            try { PickUp(PageOf(e)); }
            catch (Exception ex) { drag = 0; log.Error("The mouse on the speed of the window of the sensor.", ex); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            PointF p = PageOf(e);
            if (keptArea.Width > 0 && keptArea.Contains(p) && kept.Count > 0)
            {
                keptTop = Math.Max(0, keptTop + (e.Delta > 0 ? -1 : 1));
                Invalidate();
            }
        }

        private void PickDown(PointF p)
        {
            drag = 0;
            Model m = speedModel;
            if (speedPlot == null || m == null || m != model)
                return;

            RectangleF area = speedPlot.Area;
            if (p.Y < area.Top || p.Y > area.Bottom || p.X < area.Left - 10 || p.X > area.Right + 10)
                return;

            int mode;
            if (pick != null)
            {
                RectangleF band = BandOf(speedPlot, Org(m), pick);
                float d0 = Math.Abs(p.X - band.Left), d1 = Math.Abs(p.X - band.Right);
                if (band.Width > 0 && Math.Min(d0, d1) <= 8)
                    mode = d0 < d1 || (d0 <= d1 && p.X < band.Left) ? 3 : 4;
                else if (band.Width > 0 && p.X > band.Left && p.X < band.Right)
                    mode = 2;
                else if (p.X >= area.Left && p.X <= area.Right)
                    mode = 1;
                else
                    return;
            }
            else if (p.X >= area.Left && p.X <= area.Right)
            {
                mode = 1;
            }
            else
            {
                return;
            }

            double lo, hi;
            SpanOf(m, out lo, out hi);
            drag = mode;
            dragDown = p;
            dragMoved = false;
            dragAt = Math.Max(lo, Math.Min(hi, TimeAt(p.X)));
            dragBefore = pick != null ? pick.Copy() : null;
            dragFrom = pick != null ? pick.From : dragAt;
            dragTo = pick != null ? pick.To : dragAt;
            Capture = true;
        }

        /// <summary>The mouse moved with its button down on the speed: the part made, moved or one of its ends. False: no such drag.</summary>
        private bool PickDrag(PointF p)
        {
            if (drag == 0)
                return false;

            Model m = speedModel;
            if (m == null || speedPlot == null)
            {
                drag = 0;
                return false;
            }

            if (!dragMoved && Math.Abs(p.X - dragDown.X) < 4)
                return true;

            dragMoved = true;
            double lo, hi;
            SpanOf(m, out lo, out hi);
            double raw = TimeAt(p.X), t = Math.Max(lo, Math.Min(hi, raw));
            switch (drag)
            {
                case 1:
                    pick = new SwimSpeedPick { From = Math.Min(dragAt, t), To = Math.Max(dragAt, t) };
                    break;
                case 2:
                    {
                        double w = dragTo - dragFrom, from = Math.Max(lo, Math.Min(hi - w, dragFrom + (raw - dragAt)));
                        pick = new SwimSpeedPick { From = from, To = from + w, Out = dragBefore != null ? new List<double>(dragBefore.Out ?? new List<double>()) : new List<double>() };
                        break;
                    }

                case 3:
                    pick.From = Math.Min(t, pick.To - MinWidth);
                    break;
                case 4:
                    pick.To = Math.Max(t, pick.From + MinWidth);
                    break;
            }

            Cursor = drag == 2 ? Cursors.SizeAll : drag == 1 ? Cursors.Cross : Cursors.SizeWE;
            Invalidate();
            return true;
        }

        private void PickUp(PointF p)
        {
            int was = drag;
            drag = 0;
            Capture = false;
            Model m = speedModel;
            if (m == null || speedPlot == null)
                return;

            if (!dragMoved)
            {
                if (was == 2 && pick != null)
                {
                    int i = PeakAt(m, p);
                    if (i >= 0)
                    {
                        pick.Toggle(m.A.T[i]);
                        Invalidate();
                    }
                }
                else if (was == 1)
                {
                    int k = KeptAt(m, p);
                    if (k >= 0)
                        ChooseKept(k);
                }

                return;
            }

            // A part too short (a slip of the mouse): the one before.
            if (was == 1 && pick != null && pick.To - pick.From < 0.1)
                pick = dragBefore;
            Invalidate();
        }

        /// <summary>The peak of the part chosen under the mouse (its circle or its number), else -1.</summary>
        private int PeakAt(Model m, PointF p)
        {
            if (pick == null || speedPlot == null)
                return -1;

            PeaksOf(m);
            double org = Org(m);
            int best = -1;
            float bestDx = 13;
            foreach (int i in pickPeaks)
            {
                double t = m.A.T[i];
                if (t < pick.From || t > pick.To)
                    continue;

                float x = speedPlot.X(t - org), y = speedPlot.Y(m.A.Speed[i]), dx = Math.Abs(p.X - x);
                if (dx < bestDx && p.Y >= y - 36 && p.Y <= y + 14)
                {
                    best = i;
                    bestDx = dx;
                }
            }

            return best;
        }

        /// <summary>The part kept (not the one chosen) under the mouse, the latest first, else -1.</summary>
        private int KeptAt(Model m, PointF p)
        {
            if (speedPlot == null)
                return -1;

            int active = ActiveKept(m);
            double org = Org(m);
            for (int k = kept.Count - 1; k >= 0; k--)
            {
                if (k == active)
                    continue;

                RectangleF r = BandOf(speedPlot, org, kept[k]);
                if (r.Width > 0 && p.X >= r.Left && p.X <= r.Right)
                    return k;
            }

            return -1;
        }

        /// <summary>The cursor over the speed: the ends ⇔, the part ✥ (a hand on a peak), a new part +, a part kept a hand.</summary>
        private Cursor PickCursor(PointF p)
        {
            Model m = speedModel;
            if (speedPlot == null || m == null || m != model)
                return Cursors.Default;

            RectangleF area = speedPlot.Area;
            if (p.Y < area.Top || p.Y > area.Bottom || p.X < area.Left - 10 || p.X > area.Right + 10)
                return Cursors.Default;

            if (pick != null)
            {
                RectangleF band = BandOf(speedPlot, Org(m), pick);
                if (band.Width > 0 && Math.Min(Math.Abs(p.X - band.Left), Math.Abs(p.X - band.Right)) <= 8)
                    return Cursors.SizeWE;
                if (band.Width > 0 && p.X > band.Left && p.X < band.Right)
                    return PeakAt(m, p) >= 0 ? Cursors.Hand : Cursors.SizeAll;
            }

            if (p.X < area.Left || p.X > area.Right)
                return Cursors.Default;
            return KeptAt(m, p) >= 0 ? Cursors.Hand : Cursors.Cross;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            try
            {
                if (PickKey(keyData))
                    return true;
            }
            catch (Exception e)
            {
                log.Error("A key of the peaks chosen on the speed.", e);
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Esc: the part away (the roll back); ← →: the part a peak further; Enter: kept; Delete: the part kept forgotten.</summary>
        private bool PickKey(Keys key)
        {
            if (drag != 0)
            {
                if (key != Keys.Escape)
                    return false;

                drag = 0;
                Capture = false;
                pick = dragBefore;
                Invalidate();
                return true;
            }

            Model m = model;
            if (!Picking(m))
                return false;

            switch (key)
            {
                case Keys.Escape:
                    ClearPick();
                    return true;
                case Keys.Left:
                case Keys.Right:
                    {
                        PeaksOf(m);
                        SwimSpeedPick moved = SwimSpeedPicks.Shift(m.A.T, pickPeaks, pick, key == Keys.Left ? -1 : 1);
                        if (!ReferenceEquals(moved, pick))
                        {
                            double lo, hi;
                            SpanOf(m, out lo, out hi);
                            moved.From = Math.Max(lo, moved.From);
                            moved.To = Math.Min(hi, moved.To);
                            if (moved.To - moved.From >= MinWidth)
                            {
                                pick = moved;
                                Invalidate();
                            }
                        }

                        return true;
                    }

                case Keys.Enter:
                    Keep(m);
                    return true;
                case Keys.Delete:
                    {
                        int k = ActiveKept(m);
                        if (k >= 0)
                            ForgetKept(m, k);
                        else
                            ClearPick();
                        return true;
                    }
            }

            return false;
        }

        private void ClearPick()
        {
            pick = null;
            Invalidate();
        }

        /// <summary>The part chosen kept (once; its peaks left out those inside it).</summary>
        private void Keep(Model m)
        {
            if (pick == null || m == null || ActiveKept(m) >= 0 || kept.Count >= MaxKept)
                return;

            PeaksOf(m);
            SwimSpeedPick k = pick.Copy();
            k.Out = pickPeaks.Select(i => m.A.T[i]).Where(t => t >= k.From && t <= k.To && pick.IsOut(t)).ToList();
            kept.Add(k);
            pick = k.Copy();
            keptTop = kept.Count;
            SaveKept(m);
            Invalidate();
        }

        private void ChooseKept(int index)
        {
            if (index < 0 || index >= kept.Count)
                return;

            pick = kept[index].Copy();
            Invalidate();
        }

        private void ForgetKept(Model m, int index)
        {
            if (index < 0 || index >= kept.Count)
                return;

            kept.RemoveAt(index);
            SaveKept(m);
            Invalidate();
        }

        private void SaveKept(Model m)
        {
            if (m != null && !string.IsNullOrEmpty(m.Key))
                SwimSensorPicks.Set(m.Key, kept);
        }
        #endregion

        #region The pictures of the build
        /// <summary>
        /// (2.57.1) The window of a fictional attempt with its distances (the pictures of the build): two parts kept (the first four peaks
        /// after the entry; four peaks further) and a part chosen between them, its third peak left out (`file`); then without the part
        /// chosen, the parts kept faint on the speed and in the place of the phases (`fileKept`). What was measured given back.
        /// </summary>
        public static string PicturePicks(SwimImuRecording recording, double horn, IList<KeyValuePair<double, double>> marks, string style, string who, string file, string fileKept)
        {
            Model m = Model.OfMarks(recording, style, horn, marks, 1677722);
            m.Who = who ?? "";
            m.Cameras = new List<SwimAutoVideoCamera>();
            m.Key = "";
            if (m.A == null || !m.A.SpeedKnown)
                return "no speed known";

            using (FormSwimSensorResults form = new FormSwimSensorResults())
            {
                form.PeaksOf(m);
                List<int> peaks = form.pickPeaks;
                SwimImuAnalysis a = m.A;
                double after = !double.IsNaN(a.Entry) ? a.Entry + 0.3 : Org(m) + 1.5;
                int k0 = peaks.FindIndex(i => a.T[i] > after);
                if (k0 < 0 || k0 + 12 > peaks.Count)
                    return "peaks on the curve: " + peaks.Count.ToString(CultureInfo.InvariantCulture);

                form.keptKey = m.Key;
                form.kept = new List<SwimSpeedPick> { Around(a.T, peaks, k0, k0 + 3), Around(a.T, peaks, k0 + 8, k0 + 11) };
                form.pick = Around(a.T, peaks, k0 + 4, k0 + 8);
                form.pick.Out.Add(a.T[peaks[k0 + 6]]);
                SwimSpeedPickResult r = form.Measure(m, form.pick);
                string text = string.Format(CultureInfo.InvariantCulture,
                    "{0} peaks and {1} troughs on the curve; the part {2:0.00}–{3:0.00} s: {4} peaks, {5} kept, their mean {6:0.000} m/s, the speed {7:0.000}, the troughs {8:0.000}, {9:0.00} a second; kept as {10}",
                    peaks.Count, form.pickTroughs.Count, form.pick.From - Org(m), form.pick.To - Org(m), r.Peaks.Count, r.Kept.Count, r.MeanPeaks, r.MeanSpeed, r.MeanTroughs, r.Rate,
                    PickName(a, form.Measure(m, form.kept[0])));
                form.SavePicture(m, file);
                form.pick = null;
                form.SavePicture(m, fileKept);
                return text;
            }
        }

        /// <summary>A part around the peaks a to b of a curve: a third of the way to the peaks beside them.</summary>
        private static SwimSpeedPick Around(double[] t, List<int> peaks, int a, int b)
        {
            double from = a > 0 ? t[peaks[a]] - (t[peaks[a]] - t[peaks[a - 1]]) / 3 : t[peaks[a]] - 0.1;
            double to = b + 1 < peaks.Count ? t[peaks[b]] + (t[peaks[b + 1]] - t[peaks[b]]) / 3 : t[peaks[b]] + 0.1;
            return new SwimSpeedPick { From = from, To = to };
        }

        private void SavePicture(Model m, string file)
        {
            using (Bitmap b = new Bitmap((int)PageWidth, (int)PageHeight))
            {
                using (Graphics g = Graphics.FromImage(b))
                    Draw(g, b.Size, m);
                b.Save(file, ImageFormat.Png);
            }
        }
        #endregion
    }
}
