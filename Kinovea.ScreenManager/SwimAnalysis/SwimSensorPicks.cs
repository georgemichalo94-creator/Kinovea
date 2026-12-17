#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kinovea.Services;
using Newtonsoft.Json;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.57.1) A part of the speed of an attempt chosen on its chart (the window of the sensor): from when to when (seconds of the clock
    /// of the sensor) and the peaks left out by a click (their seconds).
    /// </summary>
    public sealed class SwimSpeedPick
    {
        public double From;
        public double To;
        public List<double> Out = new List<double>();

        public SwimSpeedPick Copy()
        {
            return new SwimSpeedPick { From = From, To = To, Out = new List<double>(Out ?? new List<double>()) };
        }

        /// <summary>The same part (its ends), whatever its peaks left out.</summary>
        public bool Same(SwimSpeedPick other)
        {
            return other != null && Math.Abs(other.From - From) < 1e-6 && Math.Abs(other.To - To) < 1e-6;
        }

        /// <summary>A peak at this second is left out.</summary>
        public bool IsOut(double t)
        {
            return Out != null && Out.Any(x => Math.Abs(x - t) < 0.06);
        }

        /// <summary>The peak at this second in or out.</summary>
        public void Toggle(double t)
        {
            if (Out == null)
                Out = new List<double>();
            if (IsOut(t))
                Out.RemoveAll(x => Math.Abs(x - t) < 0.06);
            else
                Out.Add(t);
        }
    }

    /// <summary>(2.57.1) What a chosen part of the speed says.</summary>
    public sealed class SwimSpeedPickResult
    {
        /// <summary>The peaks inside (indices of the curve), those kept, the troughs inside.</summary>
        public List<int> Peaks = new List<int>();
        public List<int> Kept = new List<int>();
        public List<int> Troughs = new List<int>();

        /// <summary>The mean of the peaks kept, of the speed from its start to its end, of the troughs (m/s); the peaks of the part a second.</summary>
        public double MeanPeaks = double.NaN;
        public double MeanSpeed = double.NaN;
        public double MeanTroughs = double.NaN;
        public double Rate = double.NaN;
    }

    /// <summary>
    /// (2.57.1) The peaks of the speed shown and the mean of those chosen by the coach: the peaks are those of the curve drawn (each at
    /// least MinRise above the troughs beside it, so that a ripple is no peak), not something computed apart.
    /// </summary>
    public static class SwimSpeedPicks
    {
        /// <summary>A peak rises at least this much (m/s) above the troughs on each side.</summary>
        public const double MinRise = 0.05;

        /// <summary>Two peaks are at least this far apart (s); of two nearer the higher stays.</summary>
        public const double MinGap = 0.12;

        /// <summary>
        /// The peaks and the troughs (indices, in their order, one after the other) of a curve from i0 to i1: a zigzag that keeps a high (a
        /// low) once the curve has gone MinRise below (above) it. The ends of the part are no peaks nor troughs. NaN values are passed by.
        /// </summary>
        public static void Extrema(double[] t, double[] v, int i0, int i1, out List<int> peaks, out List<int> troughs)
        {
            peaks = new List<int>();
            troughs = new List<int>();
            if (t == null || v == null)
                return;

            i0 = Math.Max(0, i0);
            i1 = Math.Min(Math.Min(t.Length, v.Length) - 1, i1);
            int state = 0, high = -1, low = -1, first = -1;
            for (int i = i0; i <= i1; i++)
            {
                double x = v[i];
                if (double.IsNaN(x))
                    continue;

                if (high < 0)
                {
                    high = low = first = i;
                    continue;
                }

                if (state == 0)
                {
                    if (x > v[high])
                        high = i;
                    if (x < v[low])
                        low = i;
                    if (v[high] - x >= MinRise && high > low)
                    {
                        if (high != first)
                            peaks.Add(high);
                        state = -1;
                        low = i;
                    }
                    else if (x - v[low] >= MinRise && low > high)
                    {
                        if (low != first)
                            troughs.Add(low);
                        state = 1;
                        high = i;
                    }
                    else if (x - v[low] >= MinRise)
                    {
                        // Rising from the start of the part: not a trough, the curve goes up.
                        state = 1;
                        high = i;
                    }
                    else if (v[high] - x >= MinRise)
                    {
                        state = -1;
                        low = i;
                    }
                }
                else if (state == 1)
                {
                    if (x > v[high])
                        high = i;
                    if (v[high] - x >= MinRise)
                    {
                        peaks.Add(high);
                        state = -1;
                        low = i;
                    }
                }
                else
                {
                    if (x < v[low])
                        low = i;
                    if (x - v[low] >= MinRise)
                    {
                        troughs.Add(low);
                        state = 1;
                        high = i;
                    }
                }
            }

            // Two peaks too near: the higher stays.
            for (int k = peaks.Count - 1; k > 0; k--)
            {
                if (t[peaks[k]] - t[peaks[k - 1]] >= MinGap)
                    continue;

                if (v[peaks[k]] >= v[peaks[k - 1]])
                    peaks.RemoveAt(k - 1);
                else
                    peaks.RemoveAt(k);
            }
        }

        /// <summary>What a chosen part says (the peaks and troughs of the whole curve given, Extrema).</summary>
        public static SwimSpeedPickResult Measure(double[] t, double[] v, IList<int> peaks, IList<int> troughs, SwimSpeedPick pick)
        {
            SwimSpeedPickResult r = new SwimSpeedPickResult();
            if (pick == null || t == null || v == null || pick.To <= pick.From)
                return r;

            r.Peaks = peaks.Where(i => t[i] >= pick.From && t[i] <= pick.To).ToList();
            r.Kept = r.Peaks.Where(i => !pick.IsOut(t[i])).ToList();
            r.Troughs = troughs.Where(i => t[i] >= pick.From && t[i] <= pick.To).ToList();
            if (r.Kept.Count > 0)
                r.MeanPeaks = r.Kept.Average(i => v[i]);
            if (r.Troughs.Count > 0)
                r.MeanTroughs = r.Troughs.Average(i => v[i]);
            // The rhythm by all the peaks of the part: a peak left out (its value) is still a kick of the same rhythm.
            if (r.Peaks.Count > 1 && t[r.Peaks[r.Peaks.Count - 1]] > t[r.Peaks[0]])
                r.Rate = (r.Peaks.Count - 1) / (t[r.Peaks[r.Peaks.Count - 1]] - t[r.Peaks[0]]);

            // The mean of the speed over the time of the part (the samples are not always even: by the time each one stands for).
            double sum = 0, span = 0;
            for (int i = 0; i + 1 < t.Length && i + 1 < v.Length; i++)
            {
                double a = Math.Max(t[i], pick.From), b = Math.Min(t[i + 1], pick.To);
                if (b <= a || double.IsNaN(v[i]) || double.IsNaN(v[i + 1]))
                    continue;

                double va = v[i] + (v[i + 1] - v[i]) * (a - t[i]) / (t[i + 1] - t[i]);
                double vb = v[i] + (v[i + 1] - v[i]) * (b - t[i]) / (t[i + 1] - t[i]);
                sum += (va + vb) / 2 * (b - a);
                span += b - a;
            }

            if (span > 0)
                r.MeanSpeed = sum / span;
            return r;
        }

        /// <summary>
        /// The part moved by `step` peaks (← →), with as many peaks and the same room before its first and after its last. The same part
        /// when it would leave the peaks of the curve, or when it holds none.
        /// </summary>
        public static SwimSpeedPick Shift(double[] t, IList<int> peaks, SwimSpeedPick pick, int step)
        {
            if (pick == null || peaks == null || peaks.Count == 0)
                return pick;

            int a = -1, b = -1;
            for (int k = 0; k < peaks.Count; k++)
            {
                double x = t[peaks[k]];
                if (x < pick.From || x > pick.To)
                    continue;
                if (a < 0)
                    a = k;
                b = k;
            }

            if (a < 0 || a + step < 0 || b + step >= peaks.Count)
                return pick;

            double before = t[peaks[a]] - pick.From, after = pick.To - t[peaks[b]];
            return new SwimSpeedPick { From = t[peaks[a + step]] - before, To = t[peaks[b + step]] + after, Out = new List<double>(pick.Out ?? new List<double>()) };
        }
    }

    /// <summary>(2.57.1) The parts of the speed kept by the coach for each attempt (SwimSensorPicks.json of the settings).</summary>
    public static class SwimSensorPicks
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly object gate = new object();
        private static Dictionary<string, List<SwimSpeedPick>> data;

        private static string FilePath
        {
            get { return Path.Combine(Software.SettingsDirectory, "SwimSensorPicks.json"); }
        }

        /// <summary>The parts kept of an attempt (copies), in the order they were kept.</summary>
        public static List<SwimSpeedPick> Of(string key)
        {
            lock (gate)
            {
                Load();
                List<SwimSpeedPick> list;
                return data.TryGetValue(key ?? "", out list) ? list.Select(p => p.Copy()).ToList() : new List<SwimSpeedPick>();
            }
        }

        public static void Set(string key, IList<SwimSpeedPick> picks)
        {
            if (string.IsNullOrEmpty(key))
                return;

            lock (gate)
            {
                Load();
                if (picks == null || picks.Count == 0)
                    data.Remove(key);
                else
                    data[key] = picks.Select(p => p.Copy()).ToList();

                try
                {
                    SwimFiles.WriteText(FilePath, JsonConvert.SerializeObject(data, Formatting.Indented), new UTF8Encoding(false), true);
                }
                catch (Exception e)
                {
                    log.Error("The parts of the speed kept could not be saved.", e);
                }
            }
        }

        /// <summary>(The checks of the build) the file read again.</summary>
        public static void Reload()
        {
            lock (gate)
                data = null;
        }

        private static void Load()
        {
            if (data != null)
                return;

            data = null;
            try
            {
                data = SwimFiles.ReadJson<Dictionary<string, List<SwimSpeedPick>>>(FilePath);
            }
            catch (Exception e)
            {
                log.Error("The parts of the speed kept could not be read.", e);
            }

            if (data == null)
                data = new Dictionary<string, List<SwimSpeedPick>>();
        }
    }
}
