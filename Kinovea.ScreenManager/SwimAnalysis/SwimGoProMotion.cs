#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Kinovea.ScreenManager
{
    /// <summary>(2.55.0) The motion a GoPro recorded of itself: how fast it turned (rad/s, the size of its gyroscope's reading) on the
    /// clock of its video.</summary>
    public sealed class SwimMotionTrack
    {
        /// <summary>Seconds on the clock of the video.</summary>
        public double[] Times = new double[0];

        /// <summary>How fast the camera turned then (rad/s, whatever its axes).</summary>
        public double[] Turning = new double[0];

        /// <summary>The samples a second (about 200).</summary>
        public double SampleRate;
    }

    /// <summary>(2.55.0) Two motions matched: the second of the second video at second 0 of the first, and how sure.</summary>
    public sealed class SwimMotionMatch
    {
        public double LagSeconds;

        /// <summary>The correlation at the lag (1: the same motion).</summary>
        public double Peak;

        /// <summary>The best correlation away from the lag (more than MinSeparation from it; 0 when the search was too narrow).</summary>
        public double Next;

        /// <summary>Seconds the two motions had together.</summary>
        public double Overlap;

        /// <summary>The spread of the motion of each (rad/s).</summary>
        public double SpreadFirst, SpreadSecond;

        public bool Reliable;
    }

    /// <summary>
    /// (2.55.0) Cameras on the same pole move together: each GoPro records its own motion (its gyroscope, about 200 times a second, in the
    /// «gpmd» track of its MP4: a payload a second, its samples spread over its time on the clock of the video), so two of them are lined
    /// up by their motions to a few thousandths of a second, with no sound (a camera under the water hardly hears) and nothing to press.
    /// The size of the turning is the same for both whatever way each is mounted. Cameras that do not move together (fixed ones, two
    /// poles) do not match: too little motion, or no clear correlation, and they are lined up as before.
    /// </summary>
    public static class SwimGoProMotion
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>The seconds of a video whose motion is read (the start of the recording is enough to line it up).</summary>
        public const double ReadSeconds = 120;

        /// <summary>The grid of the matching (samples a second).</summary>
        public const double GridRate = 200.0;

        /// <summary>The spread of the turning (rad/s) under which a camera is taken as still (fixed cameras: their noise).</summary>
        public const double MinSpread = 0.04;

        /// <summary>The least correlation of a match.</summary>
        public const double MinPeak = 0.80;

        /// <summary>How much better than any other lag (more than MinSeparation away) a match must be.</summary>
        public const double MinMargin = 0.12;

        /// <summary>Seconds from the lag beyond which another peak is «another lag» (the steps of a walk repeat every half second).</summary>
        public const double MinSeparation = 0.12;

        /// <summary>The least seconds of motion the two must have together.</summary>
        public const double MinOverlap = 5.0;

        #region Reading
        /// <summary>The motion of a GoPro MP4 over its first `maxSeconds` (null: no gyroscope in it, or it could not be read).</summary>
        public static SwimMotionTrack Read(string path, double maxSeconds)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    return null;

                using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
                using (BinaryReader r = new BinaryReader(s))
                {
                    List<Payload> payloads = Payloads(r, s.Length);
                    if (payloads == null || payloads.Count == 0)
                        return null;

                    List<double> times = new List<double>();
                    List<double> turning = new List<double>();
                    foreach (Payload p in payloads)
                    {
                        if (p.Start > maxSeconds)
                            break;

                        if (p.Size <= 0 || p.Size > (1 << 22))
                            continue;

                        s.Position = p.Offset;
                        byte[] data = r.ReadBytes(p.Size);
                        List<double[]> samples = new List<double[]>();
                        ReadGyro(data, 0, data.Length, samples, 0);
                        int n = samples.Count;
                        for (int i = 0; i < n; i++)
                        {
                            double[] w = samples[i];
                            times.Add(p.Start + (i + 0.5) * p.Duration / n);
                            turning.Add(Math.Sqrt(w[0] * w[0] + w[1] * w[1] + w[2] * w[2]));
                        }
                    }

                    if (times.Count < 50)
                        return null;

                    double span = times[times.Count - 1] - times[0];
                    return new SwimMotionTrack
                    {
                        Times = times.ToArray(),
                        Turning = turning.ToArray(),
                        SampleRate = span > 0 ? (times.Count - 1) / span : 0
                    };
                }
            }
            catch (Exception e)
            {
                log.Debug("Could not read the motion of a GoPro file.", e);
                return null;
            }
        }

        private sealed class Payload
        {
            public long Offset;
            public int Size;
            public double Start;
            public double Duration;
        }

        /// <summary>The samples of the «gpmd» track (where, how big, when): moov → trak → mdia (mdhd, minf → stbl).</summary>
        private static List<Payload> Payloads(BinaryReader r, long length)
        {
            long moovStart, moovEnd;
            if (!Find(r, 0, length, "moov", out moovStart, out moovEnd))
                return null;

            foreach (Box trak in Boxes(r, moovStart, moovEnd))
            {
                if (trak.Type != "trak")
                    continue;

                long mdiaStart, mdiaEnd, minfStart, minfEnd, stblStart, stblEnd, a, b;
                if (!Find(r, trak.Start, trak.End, "mdia", out mdiaStart, out mdiaEnd) ||
                    !Find(r, mdiaStart, mdiaEnd, "minf", out minfStart, out minfEnd) ||
                    !Find(r, minfStart, minfEnd, "stbl", out stblStart, out stblEnd) ||
                    !Find(r, stblStart, stblEnd, "stsd", out a, out b))
                    continue;

                // The first sample entry: its type.
                r.BaseStream.Position = a + 12;
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "gpmd")
                    continue;

                long mdhdStart, mdhdEnd;
                if (!Find(r, mdiaStart, mdiaEnd, "mdhd", out mdhdStart, out mdhdEnd))
                    return null;

                r.BaseStream.Position = mdhdStart;
                int version = r.ReadByte();
                r.BaseStream.Position = mdhdStart + (version == 1 ? 20 : 12);
                double timescale = ReadUInt32(r);
                if (timescale <= 0)
                    return null;

                // Durations (stts), sizes (stsz), samples per chunk (stsc), chunks (stco or co64).
                List<long> durations = new List<long>();
                if (!Find(r, stblStart, stblEnd, "stts", out a, out b))
                    return null;
                r.BaseStream.Position = a + 4;
                long entries = ReadUInt32(r);
                for (long i = 0; i < entries && durations.Count < 1000000; i++)
                {
                    long count = ReadUInt32(r);
                    long delta = ReadUInt32(r);
                    for (long k = 0; k < count && durations.Count < 1000000; k++)
                        durations.Add(delta);
                }

                if (!Find(r, stblStart, stblEnd, "stsz", out a, out b))
                    return null;
                r.BaseStream.Position = a + 4;
                long fixedSize = ReadUInt32(r);
                long sampleCount = Math.Min(ReadUInt32(r), 1000000);
                long[] sizes = new long[sampleCount];
                for (long i = 0; i < sampleCount; i++)
                    sizes[i] = fixedSize != 0 ? fixedSize : ReadUInt32(r);

                if (!Find(r, stblStart, stblEnd, "stsc", out a, out b))
                    return null;
                r.BaseStream.Position = a + 4;
                long stscCount = Math.Min(ReadUInt32(r), 100000);
                long[] firstChunk = new long[stscCount];
                long[] perChunk = new long[stscCount];
                for (long i = 0; i < stscCount; i++)
                {
                    firstChunk[i] = ReadUInt32(r);
                    perChunk[i] = ReadUInt32(r);
                    ReadUInt32(r);
                }

                List<long> chunks = new List<long>();
                bool wide = false;
                if (!Find(r, stblStart, stblEnd, "stco", out a, out b))
                {
                    if (!Find(r, stblStart, stblEnd, "co64", out a, out b))
                        return null;
                    wide = true;
                }

                r.BaseStream.Position = a + 4;
                long chunkCount = Math.Min(ReadUInt32(r), 1000000);
                for (long i = 0; i < chunkCount; i++)
                    chunks.Add(wide ? (long)ReadUInt64(r) : ReadUInt32(r));

                List<Payload> result = new List<Payload>();
                long sample = 0, time = 0;
                for (int c = 0; c < chunks.Count && sample < sampleCount; c++)
                {
                    long per = 0;
                    for (int i = 0; i < stscCount; i++)
                    {
                        if (c + 1 >= firstChunk[i])
                            per = perChunk[i];
                    }

                    long offset = chunks[c];
                    for (long k = 0; k < per && sample < sampleCount; k++)
                    {
                        long duration = sample < durations.Count ? durations[(int)sample] : (durations.Count > 0 ? durations[durations.Count - 1] : 0);
                        result.Add(new Payload { Offset = offset, Size = (int)Math.Min(sizes[sample], int.MaxValue), Start = time / timescale, Duration = duration / timescale });
                        offset += sizes[sample];
                        time += duration;
                        sample++;
                    }
                }

                return result;
            }

            return null;
        }

        private struct Box
        {
            public string Type;
            public long Start;
            public long End;
        }

        private static IEnumerable<Box> Boxes(BinaryReader r, long start, long end)
        {
            long position = start;
            while (position + 8 <= end)
            {
                r.BaseStream.Position = position;
                long size = ReadUInt32(r);
                string type = Encoding.ASCII.GetString(r.ReadBytes(4));
                long header = 8;
                if (size == 1)
                {
                    size = (long)ReadUInt64(r);
                    header = 16;
                }
                else if (size == 0)
                {
                    size = end - position;
                }

                if (size < header || position + size > end)
                    yield break;

                yield return new Box { Type = type, Start = position + header, End = position + size };
                position += size;
            }
        }

        private static bool Find(BinaryReader r, long start, long end, string type, out long contentStart, out long contentEnd)
        {
            foreach (Box b in Boxes(r, start, end))
            {
                if (b.Type == type)
                {
                    contentStart = b.Start;
                    contentEnd = b.End;
                    return true;
                }
            }

            contentStart = contentEnd = 0;
            return false;
        }

        /// <summary>The gyroscope of a GPMF payload (DEVC → STRM → GYRO, scaled by the SCAL of its stream), in rad/s.</summary>
        private static void ReadGyro(byte[] data, int start, int end, List<double[]> samples, int depth)
        {
            int p = start;
            double[] scale = null;
            while (p + 8 <= end && depth < 4)
            {
                string key = Encoding.ASCII.GetString(data, p, 4);
                char type = (char)data[p + 4];
                int structSize = data[p + 5];
                int repeat = (data[p + 6] << 8) | data[p + 7];
                int length = structSize * repeat;
                int body = p + 8;
                if (body + length > end)
                    return;

                if (type == '\0' && (key == "DEVC" || key == "STRM"))
                {
                    ReadGyro(data, body, body + length, samples, depth + 1);
                }
                else if (key == "SCAL")
                {
                    scale = Numbers(data, body, type, structSize, repeat);
                }
                else if (key == "GYRO")
                {
                    int width = Width(type);
                    if (width > 0 && structSize == 3 * width)
                    {
                        double[] v = Numbers(data, body, type, structSize, repeat);
                        if (v != null)
                        {
                            for (int i = 0; i + 2 < v.Length; i += 3)
                            {
                                double[] w = new double[3];
                                for (int k = 0; k < 3; k++)
                                {
                                    double sc = scale == null || scale.Length == 0 ? 1 : (scale.Length >= 3 ? scale[k] : scale[0]);
                                    w[k] = sc != 0 ? v[i + k] / sc : v[i + k];
                                }

                                samples.Add(w);
                            }
                        }
                    }
                }

                p = body + ((length + 3) & ~3);
            }
        }

        private static int Width(char type)
        {
            switch (type)
            {
                case 'b': case 'B': return 1;
                case 's': case 'S': return 2;
                case 'l': case 'L': case 'f': return 4;
                case 'd': case 'j': case 'J': return 8;
                default: return 0;
            }
        }

        /// <summary>The numbers of a GPMF value (big-endian), all of its structures one after another.</summary>
        private static double[] Numbers(byte[] data, int at, char type, int structSize, int repeat)
        {
            int width = Width(type);
            if (width == 0 || structSize % width != 0)
                return null;

            int count = structSize / width * repeat;
            double[] v = new double[count];
            for (int i = 0; i < count; i++)
            {
                int o = at + i * width;
                switch (type)
                {
                    case 'b': v[i] = (sbyte)data[o]; break;
                    case 'B': v[i] = data[o]; break;
                    case 's': v[i] = (short)((data[o] << 8) | data[o + 1]); break;
                    case 'S': v[i] = (ushort)((data[o] << 8) | data[o + 1]); break;
                    case 'l': v[i] = (int)Big(data, o, 4); break;
                    case 'L': v[i] = (uint)Big(data, o, 4); break;
                    case 'f': v[i] = BitConverter.ToSingle(BitConverter.GetBytes((uint)Big(data, o, 4)), 0); break;
                    case 'd': v[i] = BitConverter.Int64BitsToDouble((long)Big(data, o, 8)); break;
                    case 'j': v[i] = (long)Big(data, o, 8); break;
                    case 'J': v[i] = Big(data, o, 8); break;
                }
            }

            return v;
        }

        private static ulong Big(byte[] data, int at, int width)
        {
            ulong v = 0;
            for (int i = 0; i < width; i++)
                v = (v << 8) | data[at + i];
            return v;
        }

        private static uint ReadUInt32(BinaryReader r)
        {
            byte[] b = r.ReadBytes(4);
            if (b.Length < 4)
                throw new EndOfStreamException();
            return (uint)((b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3]);
        }

        private static ulong ReadUInt64(BinaryReader r)
        {
            return ((ulong)ReadUInt32(r) << 32) | ReadUInt32(r);
        }
        #endregion

        #region Matching
        /// <summary>
        /// The lag of the second motion from the first (the second of the second video at second 0 of the first) where their turning
        /// matches best, within ±maxLag of `around` (its guess, 0 without one), on a grid of GridRate samples a second refined between
        /// samples. Reliable when both moved (their spread over MinSpread), they had MinOverlap seconds together, the correlation is
        /// MinPeak or more, and no other lag (more than MinSeparation away) comes within MinMargin of it.
        /// </summary>
        public static SwimMotionMatch Match(SwimMotionTrack first, SwimMotionTrack second, double around, double maxLag)
        {
            SwimMotionMatch m = new SwimMotionMatch();
            if (first == null || second == null || first.Times.Length < 50 || second.Times.Length < 50)
                return m;

            double dt = 1.0 / GridRate;
            double[] a = Grid(first, dt);
            double[] b = Grid(second, dt);
            m.SpreadFirst = Spread(a);
            m.SpreadSecond = Spread(b);
            double[] x = Prepared(a, dt);
            double[] y = Prepared(b, dt);
            int from = (int)Math.Floor((around - maxLag) / dt);
            int to = (int)Math.Ceiling((around + maxLag) / dt);
            int need = (int)(MinOverlap / dt);
            double[] c = new double[to - from + 1];
            int best = 0;
            bool found = false;
            for (int k = from; k <= to; k++)
            {
                c[k - from] = Correlation(x, y, k, need);
                if (!double.IsNaN(c[k - from]) && (!found || c[k - from] > c[best - from]))
                {
                    best = k;
                    found = true;
                }
            }

            // (A lag is a number of samples either way: none found is its own flag.)
            if (!found)
                return m;

            // Between the samples: the top of a parabola through the best and its neighbours.
            double lag = best * dt;
            if (best > from && best < to && !double.IsNaN(c[best - from - 1]) && !double.IsNaN(c[best - from + 1]))
            {
                double l = c[best - from - 1], p = c[best - from], r = c[best - from + 1];
                double den = l - 2 * p + r;
                if (den < 0)
                    lag += 0.5 * (l - r) / den * dt;
            }

            m.LagSeconds = lag;
            m.Peak = c[best - from];
            int separation = (int)Math.Ceiling(MinSeparation / dt);
            for (int k = from; k <= to; k++)
            {
                if (Math.Abs(k - best) > separation && !double.IsNaN(c[k - from]))
                    m.Next = Math.Max(m.Next, c[k - from]);
            }

            int i0 = Math.Max(0, -best), i1 = Math.Min(x.Length, y.Length - best);
            m.Overlap = Math.Max(0, i1 - i0) * dt;
            m.Reliable = m.SpreadFirst >= MinSpread && m.SpreadSecond >= MinSpread && m.Overlap >= MinOverlap && m.Peak >= MinPeak &&
                m.Peak - m.Next >= MinMargin;
            return m;
        }

        /// <summary>The turning on a grid from second 0 of the video (linear between the samples; 0 before the first).</summary>
        private static double[] Grid(SwimMotionTrack t, double dt)
        {
            int n = (int)Math.Floor(t.Times[t.Times.Length - 1] / dt) + 1;
            double[] g = new double[Math.Max(0, n)];
            int j = 0;
            for (int i = 0; i < g.Length; i++)
            {
                double time = i * dt;
                while (j + 1 < t.Times.Length && t.Times[j + 1] < time)
                    j++;

                if (time <= t.Times[0])
                    g[i] = double.NaN;
                else if (j + 1 >= t.Times.Length)
                    g[i] = t.Turning[t.Turning.Length - 1];
                else
                {
                    double f = (time - t.Times[j]) / (t.Times[j + 1] - t.Times[j]);
                    g[i] = t.Turning[j] + f * (t.Turning[j + 1] - t.Turning[j]);
                }
            }

            return g;
        }

        private static double Spread(double[] g)
        {
            double s = 0, s2 = 0;
            int n = 0;
            foreach (double v in g)
            {
                if (double.IsNaN(v))
                    continue;
                s += v;
                s2 += v * v;
                n++;
            }

            if (n < 2)
                return 0;

            double mean = s / n;
            return Math.Sqrt(Math.Max(0, s2 / n - mean * mean));
        }

        /// <summary>The turning less its slow part (a moving mean of half a second): the quick changes, which say when.</summary>
        private static double[] Prepared(double[] g, double dt)
        {
            int half = (int)Math.Round(0.25 / dt);
            double[] p = new double[g.Length];
            double sum = 0;
            int count = 0;
            int lo = 0, hi = -1;
            for (int i = 0; i < g.Length; i++)
            {
                while (hi < Math.Min(g.Length - 1, i + half))
                {
                    hi++;
                    if (!double.IsNaN(g[hi])) { sum += g[hi]; count++; }
                }

                while (lo < i - half)
                {
                    if (!double.IsNaN(g[lo])) { sum -= g[lo]; count--; }
                    lo++;
                }

                p[i] = double.IsNaN(g[i]) || count == 0 ? double.NaN : g[i] - sum / count;
            }

            return p;
        }

        /// <summary>The correlation of x with y moved by k samples (x[i] with y[i + k]) over what they have together (NaN: too little).</summary>
        private static double Correlation(double[] x, double[] y, int k, int need)
        {
            int i0 = Math.Max(0, -k), i1 = Math.Min(x.Length, y.Length - k);
            double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
            int n = 0;
            for (int i = i0; i < i1; i++)
            {
                double a = x[i], b = y[i + k];
                if (double.IsNaN(a) || double.IsNaN(b))
                    continue;
                sx += a;
                sy += b;
                sxx += a * a;
                syy += b * b;
                sxy += a * b;
                n++;
            }

            if (n < need)
                return double.NaN;

            double cov = sxy - sx * sy / n, vx = sxx - sx * sx / n, vy = syy - sy * sy / n;
            if (vx <= 0 || vy <= 0)
                return double.NaN;

            return cov / Math.Sqrt(vx * vy);
        }
        #endregion
    }
}
