#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Kinovea.Services;
using Newtonsoft.Json;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The calibration of the accelerometer of a sensor: its zero (bias, m/s²) and its scale on each axis, from the sensor laid
    /// still on its six sides (each axis up and down: the norm of each pose is gravity). An accelerometer of this kind leaves the factory
    /// with a zero of a few hundredths of g; uncorrected, it tilts the first orientation and, as the hips roll, leaks into the forward
    /// acceleration at the rate of the cycle: the shape of the speed within a cycle is bent. Done once for a sensor, kept by its serial
    /// number, applied to each of its recordings before the analysis.
    /// </summary>
    public sealed class SwimImuCalibration
    {
        public const double G = 9.80665;

        public string Serial = "";
        public double[] Bias = new double[3];
        public double[] Scale = { 1, 1, 1 };
        public DateTime When = DateTime.MinValue;

        /// <summary>The poses it was fitted on, and how far their norms stay from gravity after it (RMS, m/s²).</summary>
        public int Poses;
        public double Residual;

        /// <summary>The same before the fit (RMS of the norms against gravity, m/s²): how much it corrects.</summary>
        public double ResidualBefore;

        /// <summary>Applies it to the accelerations of a recording (in place), once.</summary>
        public void Apply(SwimImuRecording rec)
        {
            if (rec == null || rec.Calibrated)
                return;

            int n = rec.Acc.Length / 3;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 3; k++)
                    rec.Acc[3 * i + k] = (float)(Scale[k] * (rec.Acc[3 * i + k] - Bias[k]));
            }

            rec.Calibrated = true;
        }

        /// <summary>
        /// The still poses of a recording: the sensor still for 1.5 s or more (the gyroscope steady within 1.5 °/s, the acceleration
        /// within 0.06 m/s²), the mean acceleration of each; two poses closer than 20° are one (the longer).
        /// </summary>
        public static List<double[]> StillPoses(SwimImuRecording rec)
        {
            List<double[]> poses = new List<double[]>();
            List<double> lengths = new List<double>();
            if (rec == null || rec.Count < 20 || rec.Gyro.Length < 3 * rec.Count)
                return poses;

            int n = rec.Count;
            double rate = rec.Rate > 0 ? rec.Rate : 100;
            int win = Math.Max(5, (int)(0.5 * rate));
            bool[] still = new bool[n];
            for (int i = 0; i + win <= n; i += Math.Max(1, win / 4))
            {
                if (Steady(rec, i, i + win))
                {
                    for (int k = i; k < i + win; k++)
                        still[k] = true;
                }
            }

            int at = 0;
            while (at < n)
            {
                if (!still[at])
                {
                    at++;
                    continue;
                }

                int end = at;
                while (end < n && still[end])
                    end++;

                double seconds = rec.Time[end - 1] - rec.Time[at];
                if (seconds >= 1.5)
                {
                    // The middle of the still part (its edges may still move a little).
                    int cut = (end - at) / 6;
                    double[] mean = new double[3];
                    for (int i = at + cut; i < end - cut; i++)
                    {
                        for (int k = 0; k < 3; k++)
                            mean[k] += rec.Acc[3 * i + k];
                    }

                    int c = Math.Max(1, end - 2 * cut - at);
                    for (int k = 0; k < 3; k++)
                        mean[k] /= c;

                    int same = -1;
                    for (int p = 0; p < poses.Count; p++)
                    {
                        if (Angle(poses[p], mean) < 20)
                            same = p;
                    }

                    if (same < 0)
                    {
                        poses.Add(mean);
                        lengths.Add(seconds);
                    }
                    else if (seconds > lengths[same])
                    {
                        poses[same] = mean;
                        lengths[same] = seconds;
                    }
                }

                at = end;
            }

            return poses;
        }

        /// <summary>
        /// The calibration from still poses: the zero and the scale of each axis such that the norm of each pose is gravity (Gauss–Newton).
        /// Null and why when the poses do not hold it: each axis must be seen up and down (at least 0.6 g each way).
        /// </summary>
        public static SwimImuCalibration Fit(IList<double[]> poses, out string problem)
        {
            problem = null;
            if (poses == null || poses.Count < 6)
            {
                problem = string.Format(CultureInfo.InvariantCulture, "{0} still poses (6 are needed)", poses == null ? 0 : poses.Count);
                return null;
            }

            string[] names = { "x", "y", "z" };
            for (int k = 0; k < 3; k++)
            {
                bool up = poses.Any(p => p[k] > 0.6 * G), down = poses.Any(p => p[k] < -0.6 * G);
                if (!up || !down)
                {
                    problem = "the axis " + names[k] + " not seen " + (!up ? "up" : "down");
                    return null;
                }
            }

            double[] b = new double[3], s = { 1, 1, 1 };
            for (int iter = 0; iter < 30; iter++)
            {
                double[,] jtj = new double[6, 6];
                double[] jtr = new double[6];
                foreach (double[] a in poses)
                {
                    double[] y = new double[3];
                    for (int k = 0; k < 3; k++)
                        y[k] = s[k] * (a[k] - b[k]);
                    double norm = Math.Sqrt(y[0] * y[0] + y[1] * y[1] + y[2] * y[2]);
                    if (norm < 1e-9)
                        continue;

                    double r = norm - G;
                    double[] j = new double[6];
                    for (int k = 0; k < 3; k++)
                    {
                        j[k] = -s[k] * y[k] / norm;
                        j[3 + k] = (a[k] - b[k]) * y[k] / norm;
                    }

                    for (int u = 0; u < 6; u++)
                    {
                        jtr[u] += j[u] * r;
                        for (int v = 0; v < 6; v++)
                            jtj[u, v] += j[u] * j[v];
                    }
                }

                // A little damping keeps the steps sane (Levenberg).
                for (int u = 0; u < 6; u++)
                    jtj[u, u] *= 1.0 + 1e-6;

                double[] step = Solve(jtj, jtr);
                if (step == null)
                {
                    problem = "the poses do not hold the six values";
                    return null;
                }

                double size = 0;
                for (int k = 0; k < 3; k++)
                {
                    b[k] -= step[k];
                    s[k] -= step[3 + k];
                    size += Math.Abs(step[k]) + Math.Abs(step[3 + k]);
                }

                if (size < 1e-9)
                    break;
            }

            SwimImuCalibration c = new SwimImuCalibration { Bias = b, Scale = s, Poses = poses.Count, When = DateTime.Now };
            c.ResidualBefore = Math.Sqrt(poses.Average(p => Sq(Math.Sqrt(p[0] * p[0] + p[1] * p[1] + p[2] * p[2]) - G)));
            c.Residual = Math.Sqrt(poses.Average(p =>
            {
                double x = s[0] * (p[0] - b[0]), y = s[1] * (p[1] - b[1]), z = s[2] * (p[2] - b[2]);
                return Sq(Math.Sqrt(x * x + y * y + z * z) - G);
            }));

            for (int k = 0; k < 3; k++)
            {
                if (Math.Abs(b[k]) > 2.0 || Math.Abs(s[k] - 1) > 0.1)
                {
                    problem = "the values are out of the range of a sensor: the poses were not still";
                    return null;
                }
            }

            if (c.Residual > 0.05)
            {
                problem = string.Format(CultureInfo.InvariantCulture, "the poses do not agree ({0:0.000} m/s² left): not still enough", c.Residual);
                return null;
            }

            return c;
        }

        private static bool Steady(SwimImuRecording rec, int from, int to)
        {
            double[] g = new double[3], a = new double[3];
            int c = to - from;
            for (int i = from; i < to; i++)
            {
                for (int k = 0; k < 3; k++)
                {
                    g[k] += rec.Gyro[3 * i + k];
                    a[k] += rec.Acc[3 * i + k];
                }
            }

            for (int k = 0; k < 3; k++)
            {
                g[k] /= c;
                a[k] /= c;
            }

            for (int i = from; i < to; i++)
            {
                double dg = 0, da = 0;
                for (int k = 0; k < 3; k++)
                {
                    dg += Sq(rec.Gyro[3 * i + k] - g[k]);
                    da += Sq(rec.Acc[3 * i + k] - a[k]);
                }

                // Single samples carry the noise of the sensor: a sample far off says it moved.
                if (Math.Sqrt(dg) > 4.0 || Math.Sqrt(da) > 0.35)
                    return false;
            }

            // The means: still within 1.5 °/s of the first half against the second, and 0.06 m/s².
            int half = from + c / 2;
            double[] g1 = new double[3], g2 = new double[3], a1 = new double[3], a2 = new double[3];
            for (int i = from; i < to; i++)
            {
                for (int k = 0; k < 3; k++)
                {
                    if (i < half)
                    {
                        g1[k] += rec.Gyro[3 * i + k];
                        a1[k] += rec.Acc[3 * i + k];
                    }
                    else
                    {
                        g2[k] += rec.Gyro[3 * i + k];
                        a2[k] += rec.Acc[3 * i + k];
                    }
                }
            }

            double gd = 0, ad = 0;
            for (int k = 0; k < 3; k++)
            {
                gd += Sq(g1[k] / (half - from) - g2[k] / (to - half));
                ad += Sq(a1[k] / (half - from) - a2[k] / (to - half));
            }

            return Math.Sqrt(gd) < 1.5 && Math.Sqrt(ad) < 0.06;
        }

        private static double Angle(double[] u, double[] v)
        {
            double nu = Math.Sqrt(u[0] * u[0] + u[1] * u[1] + u[2] * u[2]), nv = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            if (nu < 1e-9 || nv < 1e-9)
                return 180;
            double c = (u[0] * v[0] + u[1] * v[1] + u[2] * v[2]) / (nu * nv);
            return Math.Acos(Math.Max(-1, Math.Min(1, c))) * 180 / Math.PI;
        }

        private static double Sq(double x)
        {
            return x * x;
        }

        /// <summary>Solves A x = y (Gauss with partial pivoting); null when A is singular.</summary>
        public static double[] Solve(double[,] a, double[] y)
        {
            int n = y.Length;
            double[,] m = (double[,])a.Clone();
            double[] r = (double[])y.Clone();
            for (int c = 0; c < n; c++)
            {
                int pivot = c;
                for (int i = c + 1; i < n; i++)
                {
                    if (Math.Abs(m[i, c]) > Math.Abs(m[pivot, c]))
                        pivot = i;
                }

                if (Math.Abs(m[pivot, c]) < 1e-12)
                    return null;

                if (pivot != c)
                {
                    for (int j = 0; j < n; j++)
                    {
                        double t = m[c, j];
                        m[c, j] = m[pivot, j];
                        m[pivot, j] = t;
                    }

                    double tr = r[c];
                    r[c] = r[pivot];
                    r[pivot] = tr;
                }

                for (int i = c + 1; i < n; i++)
                {
                    double f = m[i, c] / m[c, c];
                    for (int j = c; j < n; j++)
                        m[i, j] -= f * m[c, j];
                    r[i] -= f * r[c];
                }
            }

            double[] x = new double[n];
            for (int i = n - 1; i >= 0; i--)
            {
                double sum = r[i];
                for (int j = i + 1; j < n; j++)
                    sum -= m[i, j] * x[j];
                x[i] = sum / m[i, i];
            }

            return x;
        }
    }

    /// <summary>(2.55.0) The calibrations of the sensors of this computer, by serial number (SwimSensorCalibrations.json).</summary>
    public static class SwimImuCalibrations
    {
        private static readonly object locker = new object();

        private static string FilePath
        {
            get { return Path.Combine(Software.SettingsDirectory, "SwimSensorCalibrations.json"); }
        }

        public static SwimImuCalibration Of(string serial)
        {
            if (string.IsNullOrEmpty(serial))
                return null;

            lock (locker)
            {
                Dictionary<string, SwimImuCalibration> all = Load();
                SwimImuCalibration c;
                return all.TryGetValue(serial, out c) ? c : null;
            }
        }

        public static void Keep(SwimImuCalibration calibration)
        {
            if (calibration == null || string.IsNullOrEmpty(calibration.Serial))
                return;

            lock (locker)
            {
                Dictionary<string, SwimImuCalibration> all = Load();
                all[calibration.Serial] = calibration;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    SwimFiles.WriteText(FilePath, JsonConvert.SerializeObject(all, Formatting.Indented), Encoding.UTF8);
                }
                catch (Exception)
                {
                }
            }
        }

        private static Dictionary<string, SwimImuCalibration> Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    Dictionary<string, SwimImuCalibration> all = SwimFiles.ReadJson<Dictionary<string, SwimImuCalibration>>(FilePath);
                    if (all != null)
                        return all;
                }
            }
            catch (Exception)
            {
            }

            return new Dictionary<string, SwimImuCalibration>();
        }
    }
}
