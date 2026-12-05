#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (Swim 2.52.0) One measure of the pole on the image of a camera: its two marks (parts of the width of the image, A at the left) and
    /// the metres between them along the lane.
    /// </summary>
    public sealed class SwimPoleMark
    {
        public float A;
        public float B;
        public double Metres;

        public SwimPoleMark Copy()
        {
            return new SwimPoleMark { A = A, B = B, Metres = Metres };
        }
    }

    /// <summary>
    /// (Swim 2.52.0) The metres of the lane along the image of a camera. A lens bends the image: at its sides one pixel holds more metres
    /// than in its middle, so the speed of a swimmer would seem to change as he crosses the image. The scale (metres per width of the
    /// image at a place x of the width) is w(x) = c0 + c1 u + c2 u², u = x − 0.5, fitted to the marks of the pole measured at several
    /// places (each mark gives the integral of w between its two ends): one measure, the same everywhere (as before 2.52.0); two (or
    /// three close together), the bend of the lens alone, the same on both sides of the middle (c1 = 0); three spread along the image or
    /// more, the whole curve (a camera turned a little). A fit that bends the scale more than MaxBend from side to side is not kept (the
    /// same everywhere instead). Without any measure, the width of the image (measured before 2.52.0), else the estimate of 3 m.
    /// </summary>
    public sealed class SwimWallScale
    {
        /// <summary>The scale of a place is kept between these parts of the scale in the middle (more: the marks are wrong).</summary>
        public const double MaxBend = 2.2;

        private readonly double c0, c1, c2;

        /// <summary>The measures of the pole used (0: the width alone).</summary>
        public int Marks { get; private set; }

        private SwimWallScale(double c0, double c1, double c2, int marks)
        {
            this.c0 = c0;
            this.c1 = c1;
            this.c2 = c2;
            Marks = marks;
        }

        /// <summary>The scale from the measures of the pole (null or empty: the width, else the estimate).</summary>
        public static SwimWallScale Of(double width, IList<SwimPoleMark> poles)
        {
            double flat = width > 0 ? width : SwimWallPlaces.EstimatedWidth;
            List<SwimPoleMark> marks = poles == null ? new List<SwimPoleMark>() :
                poles.Where(p => p != null && p.Metres > 0 && Math.Abs(p.B - p.A) >= 0.03f && !float.IsNaN(p.A) && !float.IsNaN(p.B)).ToList();
            if (marks.Count == 0)
                return new SwimWallScale(flat, 0, 0, 0);

            // The same everywhere: the metres of all the marks over the parts of the image they span.
            double metres = marks.Sum(p => p.Metres), span = marks.Sum(p => Math.Abs(p.B - p.A));
            SwimWallScale constant = new SwimWallScale(metres / span, 0, 0, marks.Count);
            if (marks.Count == 1)
                return constant;

            // Three measures spread along the image or more: the whole curve (a camera turned a little: one side farther). Fewer: the bend
            // of the lens alone, the same on both sides of the middle (the measures at the same distance from the middle: none).
            double[] centres = marks.Select(p => (p.A + p.B) / 2.0).ToArray();
            bool whole = marks.Count >= 3 && centres.Max() - centres.Min() >= 0.3;
            int[] terms = whole ? new[] { 0, 1, 2 } : new[] { 0, 2 };
            if (!whole)
            {
                double[] bends = marks.Select(p =>
                {
                    double a = Math.Min(p.A, p.B) - 0.5, b = Math.Max(p.A, p.B) - 0.5;
                    return (b * b * b - a * a * a) / (3 * (b - a));
                }).ToArray();
                if (bends.Max() - bends.Min() < 0.01)
                    return constant;
            }

            int unknowns = terms.Length;
            double[,] ata = new double[unknowns, unknowns];
            double[] atb = new double[unknowns];
            foreach (SwimPoleMark p in marks)
            {
                double a = Math.Min(p.A, p.B) - 0.5, b = Math.Max(p.A, p.B) - 0.5;
                double[] all = { b - a, (b * b - a * a) / 2, (b * b * b - a * a * a) / 3 };
                for (int i = 0; i < unknowns; i++)
                {
                    atb[i] += all[terms[i]] * p.Metres;
                    for (int j = 0; j < unknowns; j++)
                        ata[i, j] += all[terms[i]] * all[terms[j]];
                }
            }

            double[] c = Solve(ata, atb, unknowns);
            if (c == null)
                return constant;

            SwimWallScale fitted = whole ? new SwimWallScale(c[0], c[1], c[2], marks.Count) : new SwimWallScale(c[0], 0, c[1], marks.Count);
            double middle = fitted.At(0.5), lowest = double.MaxValue, highest = double.MinValue;
            for (int k = 0; k <= 20; k++)
            {
                double w = fitted.At(k / 20.0);
                lowest = Math.Min(lowest, w);
                highest = Math.Max(highest, w);
            }

            if (!(middle > 0) || !(lowest > 0) || highest / lowest > MaxBend)
                return constant;

            return fitted;
        }

        /// <summary>The metres per width of the image at a place x of the width.</summary>
        public double At(double x)
        {
            double u = x - 0.5;
            return c0 + c1 * u + c2 * u * u;
        }

        /// <summary>The metres along the lane from the place 'from' to the place 'to' of the width (negative when 'to' is to the left).</summary>
        public double Across(double from, double to)
        {
            return Integral(to) - Integral(from);
        }

        private double Integral(double x)
        {
            double u = x - 0.5;
            return c0 * u + c1 * u * u / 2 + c2 * u * u * u / 3;
        }

        /// <summary>The linear system (n ≤ 3) by elimination with the largest pivot; null when it has no single answer.</summary>
        private static double[] Solve(double[,] m, double[] v, int n)
        {
            double[,] a = (double[,])m.Clone();
            double[] b = (double[])v.Clone();
            for (int col = 0; col < n; col++)
            {
                int pivot = col;
                for (int r = col + 1; r < n; r++)
                {
                    if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col]))
                        pivot = r;
                }

                if (Math.Abs(a[pivot, col]) < 1e-12)
                    return null;

                if (pivot != col)
                {
                    for (int k = 0; k < n; k++)
                    {
                        double t = a[col, k];
                        a[col, k] = a[pivot, k];
                        a[pivot, k] = t;
                    }

                    double tb = b[col];
                    b[col] = b[pivot];
                    b[pivot] = tb;
                }

                for (int r = col + 1; r < n; r++)
                {
                    double f = a[r, col] / a[col, col];
                    for (int k = col; k < n; k++)
                        a[r, k] -= f * a[col, k];
                    b[r] -= f * b[col];
                }
            }

            double[] x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double s = b[r];
                for (int k = r + 1; k < n; k++)
                    s -= a[r, k] * x[k];
                x[r] = s / a[r, r];
            }

            return x.All(d => !double.IsNaN(d) && !double.IsInfinity(d)) ? x : null;
        }
    }

    /// <summary>(Swim 2.52.0) A place of the head along the pool: seconds from the horn, metres from the wall of the start, how near the middle of its image (1 in the middle, 0 at a side).</summary>
    public struct SwimHeadPlace
    {
        public double Seconds;
        public double Metres;
        public double Middle;

        public SwimHeadPlace(double seconds, double metres, double middle)
        {
            Seconds = seconds;
            Metres = metres;
            Middle = middle;
        }
    }

    /// <summary>(Swim 2.52.0) Where a camera saw the swimmer along the pool, and where the curve was taken from it.</summary>
    public sealed class SwimCameraSpan
    {
        public string Camera = "";
        public double Distance = double.NaN;

        /// <summary>The camera out of the water (the block and the flight).</summary>
        public bool Air;

        public double SeenFrom = double.NaN, SeenTo = double.NaN;
        public double UsedFrom = double.NaN, UsedTo = double.NaN;
    }

    /// <summary>
    /// (Swim 2.52.0) The speed of the head of an attempt along the pool: every image (Instant, with the peaks of each kick and stroke) and
    /// its trend; the entry into the water where the head passes from the camera out of the water to those under it; the highest speed in
    /// the air and in the water; what each camera gave.
    /// </summary>
    public sealed class SwimAttemptCurve
    {
        public List<List<SwimSpeedPoint>> Instant = new List<List<SwimSpeedPoint>>();
        public List<List<SwimSpeedPoint>> Trend = new List<List<SwimSpeedPoint>>();

        /// <summary>The entry of the head into the water: metres from the wall and seconds from the horn (NaN: no camera out of the water).</summary>
        public double EntryMetres = double.NaN;
        public double EntrySeconds = double.NaN;

        public SwimSpeedPoint TopAir = new SwimSpeedPoint(double.NaN, double.NaN);
        public SwimSpeedPoint TopWater = new SwimSpeedPoint(double.NaN, double.NaN);
        public List<SwimCameraSpan> Cameras = new List<SwimCameraSpan>();

        /// <summary>About where the feet leave the block: the head first at nine tenths of its highest speed in the air (NaN: no flight).</summary>
        public double TakeOffMetres = double.NaN;

        /// <summary>The places of the head a second under the water (the images of the files once read again; NaN: none).</summary>
        public double ImagesPerSecond = double.NaN;

        /// <summary>The block and the flight are in the curve (the camera out of the water saw the head).</summary>
        public bool HasFlight
        {
            get { return !double.IsNaN(EntryMetres); }
        }
    }

    /// <summary>
    /// (Swim 2.52.0) The instantaneous speed of the head of an attempt along the whole pool, from what each camera saw.
    /// Under the water each camera gives its places of the head (every image of its file once read again); its speed at each place is the
    /// slope of the places a few hundredths of a second around it (Instant: each kick and each stroke a peak) and over a longer time
    /// (Trend). Where the images of two cameras overlap (a swimmer far enough from the wall, lane 3), the speed is the mean of both,
    /// weighted by how near the middle of each image the head is (the sides of a lens are the least sure): one curve, without a gap. Out
    /// of the water, the camera at the blocks gives the places of the nose of the skeleton: the block and the flight until the entry,
    /// where the cameras under the water go on.
    /// </summary>
    public static class SwimAttemptSpeed
    {
        /// <summary>Seconds on each side of a place for its instantaneous speed: under the water, in the air (the skeleton moves more).</summary>
        public const double InstantHalf = 0.06, AirHalf = 0.08;

        /// <summary>Seconds on each side of a place for the trend of the speed: under the water, in the air.</summary>
        public const double TrendHalf = 0.3, AirTrendHalf = 0.16;

        /// <summary>
        /// The fewest places in the time of a speed (with fewer, the time is doubled once, FewestPlaces then: the live images are fewer a
        /// second, and at the sides of an image the time is on one side only).
        /// </summary>
        public const int MinPlaces = 5, FewestPlaces = 4;

        /// <summary>Plausible speeds of the head (m/s): under the water, in the air (the head goes faster than the body as it turns).</summary>
        public const double WaterMax = 5.5, AirMax = 9.0, Slowest = 0.2;

        /// <summary>The step of the curve along the pool (m).</summary>
        public const double Step = 0.02;

        /// <summary>The longest stretch between two speeds of one camera bridged (m): more, the camera lost the head there.</summary>
        public const double Bridge = 0.35;

        /// <summary>The longest stretch without a speed drawn as one line (m): more, a part of the curve ends (no camera there).</summary>
        public const double Gap = 0.4;

        /// <summary>A place under the water before the entry by more than this (s) is not the swimmer (his reflection, the splash).</summary>
        public const double BeforeEntry = 0.05;

        /// <summary>The water goes on from the flight in one line when it starts this near the entry (m).</summary>
        public const double EntryJoin = 0.6;

        /// <summary>
        /// The highest speed in the water is looked for this far after the entry at least (m): before, the head still carries the speed
        /// of the flight into the water.
        /// </summary>
        public const double WaterAfterEntry = 0.3;

        /// <summary>A speed of one camera: where, how fast, how near the middle of its image.</summary>
        private struct Seen
        {
            public double Metres;
            public double Speed;
            public double Middle;
        }

        /// <summary>What one camera under the water gave: its speeds along the pool (in the order of the metres).</summary>
        private sealed class Under
        {
            public SwimLiveTrack Track;
            public List<Seen> Instant;
            public List<Seen> Trend;
            public double UsedFrom = double.NaN, UsedTo = double.NaN;
        }

        /// <summary>The curve of an attempt from what its cameras saw.</summary>
        public static SwimAttemptCurve Compute(IList<SwimLiveTrack> tracks)
        {
            SwimAttemptCurve curve = new SwimAttemptCurve();
            if (tracks == null)
                return curve;

            // Out of the water: the block and the flight, to the entry (the last place of the nose seen above the water).
            List<SwimSpeedPoint> airInstant = new List<SwimSpeedPoint>(), airTrend = new List<SwimSpeedPoint>();
            SwimLiveTrack air = tracks.FirstOrDefault(t => t != null && t.Flight && t.Way != 0 && t.Samples != null && t.Samples.Count >= MinPlaces);
            if (air != null)
            {
                List<SwimHeadPlace> places = air.Places();
                List<Seen> instant = Fitted(places, AirHalf, AirMax);
                if (places.Count >= MinPlaces && instant.Count >= 2)
                {
                    SwimHeadPlace last = places[places.Count - 1];
                    curve.EntryMetres = last.Metres;
                    curve.EntrySeconds = last.Seconds;
                    airInstant = Points(instant.Where(p => p.Metres <= last.Metres + 0.05));
                    airTrend = Points(Fitted(places, AirTrendHalf, AirMax).Where(p => p.Metres <= last.Metres + 0.05));
                    curve.TopAir = Top(airInstant);
                    if (!double.IsNaN(curve.TopAir.Speed))
                        curve.TakeOffMetres = airInstant.Where(p => p.Speed >= 0.9 * curve.TopAir.Speed).Select(p => p.Metres).DefaultIfEmpty(double.NaN).First();

                    curve.Cameras.Add(new SwimCameraSpan
                    {
                        Camera = air.Camera, Distance = air.Distance, Air = true, SeenFrom = places.Min(p => p.Metres), SeenTo = places.Max(p => p.Metres),
                        UsedFrom = airInstant.Count > 0 ? airInstant[0].Metres : double.NaN, UsedTo = curve.EntryMetres
                    });
                }
            }

            // Under the water: each camera its speeds (after the entry when the flight is known).
            List<Under> under = new List<Under>();
            List<double> steps = new List<double>();
            foreach (SwimLiveTrack t in tracks.Where(t => t != null && !t.Flight && SwimWallPlaces.Under(t.Distance) && t.Way != 0 && t.Samples != null))
            {
                List<SwimHeadPlace> places = t.Places();
                if (curve.HasFlight)
                    places = places.Where(p => p.Seconds >= curve.EntrySeconds - BeforeEntry && p.Metres >= curve.EntryMetres - 0.3).ToList();
                if (places.Count < MinPlaces)
                    continue;

                List<Seen> instant = Fitted(places, InstantHalf, WaterMax);
                if (instant.Count < 2)
                    continue;

                under.Add(new Under { Track = t, Instant = instant, Trend = Fitted(places, TrendHalf, WaterMax) });
                curve.Cameras.Add(new SwimCameraSpan { Camera = t.Camera, Distance = t.Distance, SeenFrom = places.Min(p => p.Metres), SeenTo = places.Max(p => p.Metres) });
                for (int i = 1; i < places.Count; i++)
                    steps.Add(places[i].Seconds - places[i - 1].Seconds);
            }

            if (steps.Count > 0)
            {
                steps.Sort();
                double median = steps[steps.Count / 2];
                if (median > 1e-4)
                    curve.ImagesPerSecond = 1.0 / median;
            }

            // One curve: at each step along the pool the speeds of the cameras that saw the head there, weighted by how near the middle.
            List<SwimSpeedPoint> water = new List<SwimSpeedPoint>(), waterTrend = new List<SwimSpeedPoint>();
            if (under.Count > 0)
            {
                double start = under.Min(c => c.Instant[0].Metres), end = under.Max(c => c.Instant[c.Instant.Count - 1].Metres);
                if (curve.HasFlight)
                    start = Math.Max(start, curve.EntryMetres + Step);

                long first = (long)Math.Ceiling(start / Step - 1e-9), lastStep = (long)Math.Floor(end / Step + 1e-9);
                for (long k = first; k <= lastStep && k - first < 100000; k++)
                {
                    double m = k * Step;
                    double sum = 0, weights = 0, trendSum = 0, trendWeights = 0, best = -1;
                    Under main = null;
                    foreach (Under c in under)
                    {
                        double v, middle;
                        if (At(c.Instant, m, out v, out middle))
                        {
                            double w = Weight(middle);
                            sum += w * v;
                            weights += w;
                            if (w > best)
                            {
                                best = w;
                                main = c;
                            }
                        }

                        if (At(c.Trend, m, out v, out middle))
                        {
                            double w = Weight(middle);
                            trendSum += w * v;
                            trendWeights += w;
                        }
                    }

                    if (weights > 0)
                    {
                        water.Add(new SwimSpeedPoint(m, sum / weights));
                        if (double.IsNaN(main.UsedFrom))
                            main.UsedFrom = m;
                        main.UsedTo = m;
                    }

                    if (trendWeights > 0)
                        waterTrend.Add(new SwimSpeedPoint(m, trendSum / trendWeights));
                }

                foreach (Under c in under)
                {
                    SwimCameraSpan span = curve.Cameras.FirstOrDefault(s => !s.Air && s.Camera == c.Track.Camera && s.Distance.Equals(c.Track.Distance));
                    if (span != null)
                    {
                        span.UsedFrom = c.UsedFrom;
                        span.UsedTo = c.UsedTo;
                    }
                }

                curve.TopWater = Top(curve.HasFlight ? water.Where(p => p.Metres >= curve.EntryMetres + WaterAfterEntry).ToList() : water);
                if (double.IsNaN(curve.TopWater.Speed))
                    curve.TopWater = Top(water);
            }

            curve.Instant = Parts(airInstant, water);
            curve.Trend = Parts(airTrend, waterTrend);
            curve.Cameras = curve.Cameras.OrderBy(c => c.Air ? -1 : c.Distance).ToList();
            return curve;
        }

        /// <summary>
        /// The speed at each place: the slope of the places within 'half' seconds on each side (a line fitted to them, at least MinPlaces,
        /// else the time doubled once), at the metres of the fitted line; only the plausible ones, in the order of the metres.
        /// </summary>
        public static List<SwimSpeedPoint> Speeds(List<SwimHeadPlace> places, double half, double max)
        {
            return Points(Fitted(places, half, max));
        }

        private static List<Seen> Fitted(List<SwimHeadPlace> places, double half, double max)
        {
            List<Seen> points = new List<Seen>();
            if (places == null || places.Count < MinPlaces)
                return points;

            int n = places.Count, from = 0, to = 0;
            for (int i = 0; i < n; i++)
            {
                double t = places[i].Seconds;
                while (from < i && t - places[from].Seconds > half + 1e-9)
                    from++;
                if (to < i)
                    to = i;
                while (to + 1 < n && places[to + 1].Seconds - t <= half + 1e-9)
                    to++;

                double slope, at;
                bool ok = Line(places, from, to, t, MinPlaces, out slope, out at);
                if (!ok)
                {
                    int a = i, b = i;
                    while (a > 0 && t - places[a - 1].Seconds <= 2 * half + 1e-9)
                        a--;
                    while (b + 1 < n && places[b + 1].Seconds - t <= 2 * half + 1e-9)
                        b++;
                    ok = Line(places, a, b, t, FewestPlaces, out slope, out at);
                }

                if (ok && slope > Slowest && slope < max)
                    points.Add(new Seen { Metres = at, Speed = slope, Middle = places[i].Middle });
            }

            points.Sort((p, q) => p.Metres.CompareTo(q.Metres));
            return points;
        }

        private static List<SwimSpeedPoint> Points(IEnumerable<Seen> seen)
        {
            return seen.Select(p => new SwimSpeedPoint(p.Metres, p.Speed)).ToList();
        }

        /// <summary>The line fitted to the places from..to: its slope (m/s) and its metres at the time t.</summary>
        private static bool Line(List<SwimHeadPlace> places, int from, int to, double t, int fewest, out double slope, out double at)
        {
            slope = double.NaN;
            at = double.NaN;
            int n = to - from + 1;
            if (n < fewest)
                return false;

            double st = 0, sm = 0, stt = 0, stm = 0;
            for (int k = from; k <= to; k++)
            {
                double x = places[k].Seconds - t, y = places[k].Metres;
                st += x;
                sm += y;
                stt += x * x;
                stm += x * y;
            }

            double d = n * stt - st * st;
            if (Math.Abs(d) < 1e-12)
                return false;

            slope = (n * stm - st * sm) / d;
            at = (sm - slope * st) / n;
            return !double.IsNaN(slope) && !double.IsNaN(at) && !double.IsInfinity(slope);
        }

        /// <summary>The weight of a camera at a place: the square of how near the middle of its image (a little at its very side).</summary>
        private static double Weight(double middle)
        {
            double w = Math.Max(0.02, middle);
            return w * w;
        }

        /// <summary>The speed of one camera at the metres m (and how near the middle), between its two nearest speeds (false: none there).</summary>
        private static bool At(List<Seen> points, double m, out double v, out double middle)
        {
            v = double.NaN;
            middle = 0;
            if (points == null || points.Count < 2)
                return false;

            int lo = 0, hi = points.Count - 1;
            if (m < points[0].Metres || m > points[hi].Metres)
                return false;

            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (points[mid].Metres <= m)
                    lo = mid;
                else
                    hi = mid;
            }

            Seen a = points[lo], b = points[hi];
            double span = b.Metres - a.Metres;
            if (span > Bridge)
                return false;

            double k = span > 1e-9 ? Math.Max(0, Math.Min(1, (m - a.Metres) / span)) : 0;
            v = a.Speed + (b.Speed - a.Speed) * k;
            middle = a.Middle + (b.Middle - a.Middle) * k;
            return true;
        }

        /// <summary>The highest speed of a list (NaN: none).</summary>
        private static SwimSpeedPoint Top(List<SwimSpeedPoint> points)
        {
            SwimSpeedPoint top = new SwimSpeedPoint(double.NaN, double.NaN);
            foreach (SwimSpeedPoint p in points)
            {
                if (double.IsNaN(top.Speed) || p.Speed > top.Speed)
                    top = p;
            }

            return top;
        }

        /// <summary>The flight then the water, in parts where no camera saw the head for more than Gap metres (the entry joined when near).</summary>
        private static List<List<SwimSpeedPoint>> Parts(List<SwimSpeedPoint> air, List<SwimSpeedPoint> water)
        {
            List<List<SwimSpeedPoint>> parts = new List<List<SwimSpeedPoint>>();
            Split(air, parts);
            int airParts = parts.Count;
            Split(water, parts);

            if (airParts > 0 && parts.Count > airParts)
            {
                List<SwimSpeedPoint> end = parts[airParts - 1], next = parts[airParts];
                if (end.Count > 0 && next.Count > 0 && next[0].Metres - end[end.Count - 1].Metres <= EntryJoin)
                {
                    end.AddRange(next);
                    parts.RemoveAt(airParts);
                }
            }

            return parts.Where(p => p.Count >= 2).ToList();
        }

        private static void Split(List<SwimSpeedPoint> points, List<List<SwimSpeedPoint>> parts)
        {
            List<SwimSpeedPoint> part = null;
            double last = double.NaN;
            foreach (SwimSpeedPoint p in points.OrderBy(q => q.Metres))
            {
                if (part == null || p.Metres - last > Gap)
                {
                    part = new List<SwimSpeedPoint>();
                    parts.Add(part);
                }

                part.Add(p);
                last = p.Metres;
            }
        }
    }
}
