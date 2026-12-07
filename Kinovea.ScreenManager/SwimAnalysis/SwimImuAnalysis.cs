#region License
/*
Copyright © Joan Charmant 2008.
jcharmant@gmail.com

This file is part of Kinovea.

Kinovea is free software; you can redistribute it and/or modify
it under the terms of the GNU General Public License version 2
as published by the Free Software Foundation.

Kinovea is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with Kinovea. If not, see http://www.gnu.org/licenses/.
*/
#endregion

using System;
using System.Collections.Generic;
using System.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) What a motion sensor on the hips (sacrum) gives of an attempt of 25 m, from its accelerometer and gyroscope alone and,
    /// when the video has them, its distances:
    /// - the orientation of the sensor (the gyroscope, its bias taken while the swimmer stands still, corrected slowly towards
    ///   gravity by the accelerometer when it reads about 1 g: Madgwick's filter for 6 axes), the acceleration without gravity in
    ///   the frame of the pool;
    /// - the direction of the swim (the horizontal velocity the start gives the hips), the axis of the body in the sensor (where it
    ///   points during the glide), followed through the swim (the yaw of a gyroscope drifts slowly);
    /// - the events: the first movement, the flight (the accelerometer near 0 g: release and entry), the touch (the last braking);
    /// - the speed of the hips along the lane: the forward acceleration integrated from rest; with distances from the video (the
    ///   head at 5/10/15/20/25 m) the distance of the hips passes through them, the head one constant length ahead after the first
    ///   (the first segment as integrated: it is short); the correction a smooth curve (its speed continuous);
    /// - the roll of the hips (about the axis of the body, from the glide), the strokes (its turns, freestyle and backstroke), the
    ///   kicks under the water (the pitch of the hips), the rate, the length of a cycle, the variation of the speed in a cycle.
    /// The literature puts a sensor on the sacrum within about 0.1 m/s of a tethered speedometer in instantaneous speed (Dadashi
    /// 2012); here the distances of the video bound the drift every 5 m. Estimates until checked against the video in the pool.
    /// </summary>
    public sealed class SwimImuAnalysis
    {
        public const double G = 9.80665;

        // Inputs.
        public SwimImuRecording Recording;
        public string Style = "fs";

        // Per sample (the times of the recording, seconds on the clock of the sensor).
        public double[] T = new double[0];
        public double[] Forward = new double[0];
        public double[] Speed = new double[0];
        public double[] Distance = new double[0];
        public double[] Roll = new double[0];
        public double[] PitchRate = new double[0];

        // Events, seconds on the clock of the sensor (NaN: not found).
        public double Rest = double.NaN;
        public double Motion = double.NaN;
        public double Release = double.NaN;
        public double Entry = double.NaN;
        public double Breakout = double.NaN;
        public double Touch = double.NaN;
        public List<double> Strokes = new List<double>();
        public List<double> Kicks = new List<double>();

        // Values.
        public double StrokeRate = double.NaN;
        public double CycleLength = double.NaN;
        public double SpeedVariation = double.NaN;
        public double RollLeft = double.NaN;
        public double RollRight = double.NaN;
        public double MaxSpeed = double.NaN;

        /// <summary>The distances it was tied to (sensor time, head distance), empty when only the sensor gave them.</summary>
        public List<KeyValuePair<double, double>> Anchors = new List<KeyValuePair<double, double>>();

        /// <summary>The axis of the body in the sensor (towards the head) and the up of the glide, for the log.</summary>
        public double[] BodyAxis = new double[3];
        public double[] GlideUp = new double[3];
        public double[] GyroBias = new double[3];
        public List<string> Notes = new List<string>();

        /// <summary>
        /// The analysis of an attempt. <paramref name="signal"/>: the time of the horn on the clock of the sensor (from the time of
        /// day), NaN without it; <paramref name="splits"/>: the head at a distance (sensor time, metres) from the video; touch: from
        /// the video when it has it.
        /// </summary>
        public static SwimImuAnalysis Analyze(SwimImuRecording rec, string style, double signal, IList<KeyValuePair<double, double>> splits, double touch)
        {
            SwimImuAnalysis a = new SwimImuAnalysis { Recording = rec, Style = string.IsNullOrEmpty(style) ? "fs" : style };
            int n = rec.Count;
            if (n < 50 || rec.Gyro.Length < 3 * n)
            {
                a.Notes.Add("no gyroscope or too short");
                return a;
            }
            a.T = rec.Time;
            double rate = rec.Rate;
            double dt = rate > 0 ? 1.0 / rate : 0.01;

            // ---- Still before the start: the bias of the gyroscope, the first orientation.
            int still = a.FindStill(signal, rate);
            a.Rest = rec.Time[still];
            double[] bias = new double[3];
            double[] acc0 = new double[3];
            int restFrom = Math.Max(0, still - (int)(0.8 * rate)), count = 0;
            for (int i = restFrom; i <= still; i++)
            {
                for (int k = 0; k < 3; k++)
                {
                    bias[k] += rec.Gyro[3 * i + k];
                    acc0[k] += rec.Acc[3 * i + k];
                }
                count++;
            }
            for (int k = 0; k < 3; k++)
            {
                bias[k] /= count;
                acc0[k] /= count;
            }
            a.GyroBias = bias;

            // ---- Orientation (Madgwick, 6 axes): q turns the sensor into the pool (z up).
            double[][] q = new double[n][];
            double[] cur = FromGravity(acc0);
            // A slow correction towards gravity: the accelerations of a swim are not gravity (the error stays smooth, the distances of
            // the video take it out).
            const double beta = 0.01;
            for (int i = 0; i < n; i++)
            {
                double gx = (rec.Gyro[3 * i] - bias[0]) * Math.PI / 180, gy = (rec.Gyro[3 * i + 1] - bias[1]) * Math.PI / 180,
                    gz = (rec.Gyro[3 * i + 2] - bias[2]) * Math.PI / 180;
                double ax = rec.Acc[3 * i], ay = rec.Acc[3 * i + 1], az = rec.Acc[3 * i + 2];
                double step = i > 0 ? Math.Max(1e-4, Math.Min(0.05, rec.Time[i] - rec.Time[i - 1])) : dt;
                if (i > 0)
                    cur = Madgwick(cur, gx, gy, gz, ax, ay, az, beta, step);
                q[i] = cur;
            }

            // ---- Acceleration in the pool, gravity out.
            double[][] aw = new double[n][];
            double[] accNorm = new double[n];
            for (int i = 0; i < n; i++)
            {
                double[] s = { rec.Acc[3 * i], rec.Acc[3 * i + 1], rec.Acc[3 * i + 2] };
                accNorm[i] = Math.Sqrt(s[0] * s[0] + s[1] * s[1] + s[2] * s[2]);
                double[] w = Rotate(q[i], s);
                w[2] -= G;
                aw[i] = w;
            }

            // ---- The first movement after the signal (or after the stillness), the flight (near 0 g), the entry.
            double[] gyroNorm = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = rec.Gyro[3 * i] - bias[0], y = rec.Gyro[3 * i + 1] - bias[1], z = rec.Gyro[3 * i + 2] - bias[2];
                gyroNorm[i] = Math.Sqrt(x * x + y * y + z * z);
            }
            double[] deviation = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = rec.Acc[3 * i] - acc0[0], y = rec.Acc[3 * i + 1] - acc0[1], z = rec.Acc[3 * i + 2] - acc0[2];
                deviation[i] = Math.Sqrt(x * x + y * y + z * z);
            }
            int motion = -1;
            for (int i = still; i < n - (int)(0.05 * rate); i++)
            {
                bool moving = true;
                for (int k = i; k < i + Math.Max(2, (int)(0.05 * rate)); k++)
                    moving &= gyroNorm[k] > 25 || deviation[k] > 0.08 * G;
                if (moving)
                {
                    motion = i;
                    break;
                }
            }
            if (motion < 0)
            {
                a.Notes.Add("no movement");
                return a;
            }
            a.Motion = rec.Time[motion];

            int flightStart = -1, flightEnd = -1;
            for (int i = motion; i < Math.Min(n, motion + (int)(2.5 * rate)); i++)
            {
                if (accNorm[i] < 0.35 * G)
                {
                    int j = i;
                    while (j < n && accNorm[j] < 0.35 * G)
                        j++;
                    if (rec.Time[Math.Min(n - 1, j)] - rec.Time[i] >= 0.08)
                    {
                        flightStart = i;
                        flightEnd = Math.Min(n - 1, j);
                        break;
                    }
                    i = j;
                }
            }
            if (flightStart >= 0)
            {
                a.Release = rec.Time[flightStart];
                a.Entry = rec.Time[flightEnd];
            }

            // The direction of the swim: the horizontal velocity of the start (to half a second after the entry, or 1.5 s).
            int startEnd = flightEnd >= 0 ? Math.Min(n - 1, flightEnd + (int)(0.5 * rate)) : Math.Min(n - 1, motion + (int)(1.5 * rate));
            double vx = 0, vy = 0;
            for (int i = motion; i < startEnd; i++)
            {
                double h = rec.Time[i + 1] - rec.Time[i];
                vx += aw[i][0] * h;
                vy += aw[i][1] * h;
            }
            double vh = Math.Sqrt(vx * vx + vy * vy);
            if (vh < 0.5)
                a.Notes.Add("a weak start: the direction from " + vh.ToString("0.00") + " m/s");
            double[] d0 = vh > 1e-6 ? new[] { vx / vh, vy / vh, 0 } : new[] { 1.0, 0, 0 };

            // The glide: the axis of the body (the direction of the swim in the sensor), up (prone or supine).
            int glideFrom = flightEnd >= 0 ? flightEnd + (int)(0.3 * rate) : motion + (int)(0.6 * rate);
            int glideTo = Math.Min(n - 1, glideFrom + (int)(0.7 * rate));
            double[] axis = new double[3], up = new double[3];
            for (int i = glideFrom; i < glideTo; i++)
            {
                double[] inv = Conjugate(q[i]);
                double[] ax = Rotate(inv, d0), u = Rotate(inv, new[] { 0, 0, 1.0 });
                for (int k = 0; k < 3; k++)
                {
                    axis[k] += ax[k];
                    up[k] += u[k];
                }
            }
            axis = Normalize(axis);
            // Up without its part along the axis: the plane of the roll.
            double dot = Dot(up, axis);
            for (int k = 0; k < 3; k++)
                up[k] -= dot * axis[k];
            up = Normalize(up);
            double[] lateral = Cross(up, axis);
            a.BodyAxis = axis;
            a.GlideUp = up;

            // ---- The direction followed through the swim: the axis of the body in the pool, horizontal, smoothed over 1 s.
            double[][] dir = new double[n][];
            for (int i = 0; i < n; i++)
            {
                double[] w = Rotate(q[i], axis);
                w[2] = 0;
                dir[i] = w;
            }
            int half = Math.Max(1, (int)(0.5 * rate));
            double[] sx = new double[n + 1], sy = new double[n + 1];
            for (int i = 0; i < n; i++)
            {
                sx[i + 1] = sx[i] + dir[i][0];
                sy[i + 1] = sy[i] + dir[i][1];
            }
            a.Forward = new double[n];
            for (int i = 0; i < n; i++)
            {
                double[] d;
                if (i < glideFrom)
                {
                    d = d0;
                }
                else
                {
                    int lo = Math.Max(glideFrom, i - half), hi = Math.Min(n, i + half + 1);
                    double mx = sx[hi] - sx[lo], my = sy[hi] - sy[lo], m = Math.Sqrt(mx * mx + my * my);
                    d = m > 1e-6 ? new[] { mx / m, my / m, 0 } : d0;
                }
                a.Forward[i] = aw[i][0] * d[0] + aw[i][1] * d[1];
            }

            // ---- Roll (about the axis of the body, 0 at the glide) and the pitch rate (about its lateral axis).
            a.Roll = new double[n];
            a.PitchRate = new double[n];
            for (int i = 0; i < n; i++)
            {
                double[] u = Rotate(Conjugate(q[i]), new[] { 0, 0, 1.0 });
                a.Roll[i] = Math.Atan2(Dot(u, lateral), Dot(u, up)) * 180 / Math.PI;
                double[] g = { rec.Gyro[3 * i] - bias[0], rec.Gyro[3 * i + 1] - bias[1], rec.Gyro[3 * i + 2] - bias[2] };
                a.PitchRate[i] = Dot(g, lateral);
            }

            // ---- Speed from rest at the first movement.
            a.Speed = new double[n];
            for (int i = motion + 1; i < n; i++)
                a.Speed[i] = a.Speed[i - 1] + 0.5 * (a.Forward[i] + a.Forward[i - 1]) * (rec.Time[i] - rec.Time[i - 1]);

            // ---- The strokes (the turns of the roll) and the breakout (the first), the touch (the last braking).
            double swimFrom = !double.IsNaN(a.Entry) ? a.Entry + 0.5 : a.Motion + 1.5;
            a.FindStrokes(swimFrom);
            if (a.Strokes.Count >= 3)
            {
                List<double> steps = new List<double>();
                for (int k = 1; k < a.Strokes.Count; k++)
                    steps.Add(a.Strokes[k] - a.Strokes[k - 1]);
                steps.Sort();
                a.Breakout = a.Strokes[0] - 0.5 * steps[steps.Count / 2];
            }
            else if (a.Strokes.Count > 0)
            {
                a.Breakout = a.Strokes[0];
            }
            a.Touch = !double.IsNaN(touch) ? touch : a.FindTouch();
            a.FindKicks();

            // ---- Tied to the distances of the video (or to the 25 m alone).
            a.Anchor(splits, motion);

            // ---- Values of the clean swim (from the 15 m of the head to the end; without the video, the last 40 % of the swim).
            a.Values();
            return a;
        }

        /// <summary>The last sample of the stillness before the signal (or before the first big movement): gyroscope under 8 °/s.</summary>
        private int FindStill(double signal, double rate)
        {
            SwimImuRecording rec = Recording;
            int n = rec.Count;
            int end = n - 1;
            if (!double.IsNaN(signal))
            {
                end = Array.BinarySearch(rec.Time, signal);
                if (end < 0)
                    end = ~end;
                end = Math.Max(1, Math.Min(n - 1, end));
            }
            int win = Math.Max(5, (int)(0.4 * rate));
            int best = Math.Min(end, win);
            for (int i = win; i <= end; i++)
            {
                bool calm = true;
                double mx = 0, my = 0, mz = 0;
                for (int k = i - win; k <= i && calm; k++)
                {
                    double x = rec.Gyro[3 * k], y = rec.Gyro[3 * k + 1], z = rec.Gyro[3 * k + 2];
                    calm = Math.Sqrt(x * x + y * y + z * z) < 8;
                    mx += rec.Acc[3 * k];
                    my += rec.Acc[3 * k + 1];
                    mz += rec.Acc[3 * k + 2];
                }
                if (calm)
                {
                    mx /= win + 1;
                    my /= win + 1;
                    mz /= win + 1;
                    for (int k = i - win; k <= i && calm; k++)
                    {
                        double x = rec.Acc[3 * k] - mx, y = rec.Acc[3 * k + 1] - my, z = rec.Acc[3 * k + 2] - mz;
                        calm = Math.Sqrt(x * x + y * y + z * z) < 0.06 * G;
                    }
                }
                if (calm)
                    best = i;
                else if (double.IsNaN(signal) && best > win)
                    break;
            }
            return best;
        }

        private void FindStrokes(double swimFrom)
        {
            int n = T.Length;
            double rate = Recording.Rate;
            // The roll smoothed (0.15 s), its turns of at least 10° from the turn before.
            int w = Math.Max(1, (int)(0.075 * rate));
            double[] r = new double[n];
            for (int i = 0; i < n; i++)
            {
                double s = 0;
                int c = 0;
                for (int k = Math.Max(0, i - w); k <= Math.Min(n - 1, i + w); k++)
                {
                    s += Roll[k];
                    c++;
                }
                r[i] = s / c;
            }

            if (Style == "br" || Style == "fly")
            {
                Notes.Add("strokes of " + Style + ": from the sensor later; the video gives them");
                return;
            }

            int start = Array.BinarySearch(T, swimFrom);
            if (start < 0)
                start = ~start;
            if (start >= n)
                return;
            const double swing = 10;
            int dirn = 0, maxAt = start, minAt = start;
            double max = r[start], min = r[start];
            for (int i = start + 1; i < n; i++)
            {
                double v = r[i];
                if (dirn == 0)
                {
                    if (v > max) { max = v; maxAt = i; }
                    if (v < min) { min = v; minAt = i; }
                    if (v - min > swing)
                        dirn = 1;
                    else if (max - v > swing)
                        dirn = -1;
                }
                else if (dirn == 1)
                {
                    if (v > max) { max = v; maxAt = i; }
                    else if (max - v > swing)
                    {
                        Strokes.Add(T[maxAt]);
                        dirn = -1;
                        min = v;
                        minAt = i;
                    }
                }
                else
                {
                    if (v < min) { min = v; minAt = i; }
                    else if (v - min > swing)
                    {
                        Strokes.Add(T[minAt]);
                        dirn = 1;
                        max = v;
                        maxAt = i;
                    }
                }
            }

            Strokes = Strokes.Distinct().OrderBy(t => t).ToList();
        }

        /// <summary>The touch: the strongest braking within 2.5 s after the last stroke.</summary>
        private double FindTouch()
        {
            if (Strokes.Count == 0)
                return double.NaN;
            double lastStroke = Strokes[Strokes.Count - 1];
            int i0 = Array.BinarySearch(T, lastStroke);
            if (i0 < 0)
                i0 = ~i0;
            int best = -1;
            double min = -4.0;
            for (int i = i0; i < T.Length && T[i] <= lastStroke + 2.5; i++)
            {
                if (Forward[i] < min)
                {
                    min = Forward[i];
                    best = i;
                }
            }
            return best >= 0 ? T[best] : double.NaN;
        }

        /// <summary>The kicks under the water: the turns of the pitch rate (above 40 °/s) between the entry (or the push) and the breakout.</summary>
        private void FindKicks()
        {
            double startAt = !double.IsNaN(Entry) ? Entry + 0.25 : Motion + 0.4;
            if (double.IsNaN(startAt) || double.IsNaN(Breakout))
                return;
            int i0 = Array.BinarySearch(T, startAt);
            if (i0 < 0)
                i0 = ~i0;
            for (int i = Math.Max(1, i0); i < T.Length - 1 && T[i] < Breakout - 0.1; i++)
            {
                if (PitchRate[i] > 40 && PitchRate[i] >= PitchRate[i - 1] && PitchRate[i] > PitchRate[i + 1])
                {
                    if (Kicks.Count == 0 || T[i] - Kicks[Kicks.Count - 1] > 0.2)
                        Kicks.Add(T[i]);
                }
            }
        }

        private void Anchor(IList<KeyValuePair<double, double>> splits, int motion)
        {
            int n = T.Length;
            double[] raw = new double[n];
            for (int i = motion + 1; i < n; i++)
                raw[i] = raw[i - 1] + 0.5 * (Speed[i] + Speed[i - 1]) * (T[i] - T[i - 1]);

            List<double> kt = new List<double>(), kd = new List<double>();
            kt.Add(T[motion]);
            kd.Add(0);
            List<KeyValuePair<double, double>> ordered = splits == null ? new List<KeyValuePair<double, double>>()
                : splits.Where(s => s.Key > T[motion] && s.Key <= T[n - 1]).OrderBy(s => s.Key).ToList();

            if (ordered.Count >= 2)
            {
                // The hips at the first split as integrated (the head one length ahead), then 5 m (or what the video says) a split.
                double first = Interp(T, raw, ordered[0].Key);
                kt.Add(ordered[0].Key);
                kd.Add(0);
                for (int s = 1; s < ordered.Count; s++)
                {
                    double want = first + (ordered[s].Value - ordered[0].Value);
                    kt.Add(ordered[s].Key);
                    kd.Add(want - Interp(T, raw, ordered[s].Key));
                }
                Anchors = ordered;
            }
            else if (!double.IsNaN(Touch))
            {
                // Without the video: still at the wall 0.6 s after the touch, and the hips at the touch 25 m less the body ahead of
                // them (≈ 1.3 m with the arm) plus where they stood (≈ 0.3 m behind the wall on the block): a correction of the speed
                // a·τ + b·τ² from the first movement. An estimate (the lengths of the body are not the swimmer's).
                double want = 25.0 - 1.3 + (double.IsNaN(Release) ? 0 : 0.3);
                double t0 = T[motion], tz = Math.Min(T[n - 1], Touch + 0.6);
                double vz = Interp(T, Speed, tz), dTouch = Interp(T, raw, Touch);
                double tauZ = tz - t0, tauT = Touch - t0;
                double a11 = tauZ, a12 = tauZ * tauZ, a21 = tauT * tauT / 2, a22 = tauT * tauT * tauT / 3;
                double b1 = -vz, b2 = want - dTouch, det = a11 * a22 - a12 * a21;
                if (Math.Abs(det) > 1e-9)
                {
                    double ca = (b1 * a22 - a12 * b2) / det, cb = (a11 * b2 - a21 * b1) / det;
                    for (int i = motion; i < n; i++)
                    {
                        double tau = T[i] - t0;
                        Speed[i] += ca * tau + cb * tau * tau;
                    }
                    for (int i = motion + 1; i < n; i++)
                        raw[i] = raw[i - 1] + 0.5 * (Speed[i] + Speed[i - 1]) * (T[i] - T[i - 1]);
                }
                Notes.Add("tied to the 25 m and to the stillness at the wall only (no distances of the video): an estimate");
            }

            // The correction of the distance: a smooth curve through the knots (monotone cubic), flat before and after.
            double[] corr = new double[n];
            if (kt.Count >= 2)
            {
                double[] slopes = HermiteSlopes(kt, kd);
                for (int i = 0; i < n; i++)
                {
                    double t = T[i];
                    if (t <= kt[0])
                        corr[i] = kd[0];
                    else if (t >= kt[kt.Count - 1])
                        corr[i] = kd[kd.Count - 1] + slopes[slopes.Length - 1] * (t - kt[kt.Count - 1]);
                    else
                        corr[i] = Hermite(kt, kd, slopes, t);
                }
            }

            Distance = new double[n];
            for (int i = 0; i < n; i++)
                Distance[i] = raw[i] + corr[i];
            double[] speed = new double[n];
            for (int i = 1; i < n - 1; i++)
                speed[i] = (Distance[i + 1] - Distance[i - 1]) / Math.Max(1e-6, T[i + 1] - T[i - 1]);
            if (n > 1)
            {
                speed[0] = speed[1];
                speed[n - 1] = speed[n - 2];
            }
            for (int i = 0; i <= motion && i < n; i++)
                speed[i] = 0;
            Speed = speed;
        }

        private void Values()
        {
            int n = T.Length;
            double end = !double.IsNaN(Touch) ? Touch : T[n - 1];
            double cleanFrom;
            if (Anchors.Count >= 3)
            {
                KeyValuePair<double, double> k15 = Anchors.FirstOrDefault(s => Math.Abs(s.Value - 15) < 0.01);
                cleanFrom = k15.Key > 0 ? k15.Key : Anchors[Anchors.Count / 2].Key;
            }
            else
            {
                double start = !double.IsNaN(Breakout) ? Breakout : Motion;
                cleanFrom = start + 0.6 * (end - start);
            }

            List<double> v = new List<double>();
            for (int i = 0; i < n; i++)
            {
                if (T[i] >= cleanFrom && T[i] <= end)
                    v.Add(Speed[i]);
            }
            if (v.Count > 10)
            {
                double mean = v.Average();
                double sd = Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / v.Count);
                SpeedVariation = mean > 0 ? sd / mean * 100 : double.NaN;
            }

            List<double> inClean = Strokes.Where(t => t >= cleanFrom && t <= end).ToList();
            if (inClean.Count >= 3)
            {
                // Two strokes a cycle (freestyle, backstroke).
                double span = inClean[inClean.Count - 1] - inClean[0];
                StrokeRate = span > 0 ? (inClean.Count - 1) / 2.0 / span * 60 : double.NaN;
                if (v.Count > 10 && StrokeRate > 0)
                    CycleLength = v.Average() / (StrokeRate / 60);
            }

            List<double> left = new List<double>(), right = new List<double>();
            foreach (double t in Strokes.Where(s => s >= cleanFrom - 2 && s <= end))
            {
                double r = Interp(T, Roll, t);
                if (r > 0)
                    left.Add(r);
                else
                    right.Add(-r);
            }
            if (left.Count > 0)
                RollLeft = left.Average();
            if (right.Count > 0)
                RollRight = right.Average();

            double max = 0;
            for (int i = 0; i < n; i++)
            {
                if (T[i] <= end && Speed[i] > max)
                    max = Speed[i];
            }
            MaxSpeed = max;
        }

        /// <summary>The time the hips reach a distance (from their start), NaN when they do not.</summary>
        public double TimeAtDistance(double metres)
        {
            for (int i = 1; i < T.Length; i++)
            {
                if (Distance[i] >= metres && Distance[i - 1] < metres)
                {
                    double f = (metres - Distance[i - 1]) / Math.Max(1e-9, Distance[i] - Distance[i - 1]);
                    return T[i - 1] + f * (T[i] - T[i - 1]);
                }
            }
            return double.NaN;
        }

        public double SpeedAt(double t)
        {
            return Interp(T, Speed, t);
        }

        public double RollAt(double t)
        {
            return Interp(T, Roll, t);
        }

        // ---- Small mathematics.

        public static double Interp(double[] xs, double[] ys, double x)
        {
            if (xs.Length == 0)
                return double.NaN;
            if (x <= xs[0])
                return ys[0];
            if (x >= xs[xs.Length - 1])
                return ys[ys.Length - 1];
            int i = Array.BinarySearch(xs, x);
            if (i >= 0)
                return ys[i];
            i = ~i;
            double f = (x - xs[i - 1]) / Math.Max(1e-12, xs[i] - xs[i - 1]);
            return ys[i - 1] + f * (ys[i] - ys[i - 1]);
        }

        /// <summary>Slopes of a monotone cubic through the knots (Fritsch–Carlson): no overshoot between them.</summary>
        private static double[] HermiteSlopes(List<double> x, List<double> y)
        {
            int m = x.Count;
            double[] d = new double[m - 1], s = new double[m];
            for (int k = 0; k < m - 1; k++)
                d[k] = (y[k + 1] - y[k]) / Math.Max(1e-9, x[k + 1] - x[k]);
            s[0] = d[0];
            s[m - 1] = d[m - 2];
            for (int k = 1; k < m - 1; k++)
                s[k] = d[k - 1] * d[k] <= 0 ? 0 : (d[k - 1] + d[k]) / 2;
            for (int k = 0; k < m - 1; k++)
            {
                if (Math.Abs(d[k]) < 1e-12)
                {
                    s[k] = 0;
                    s[k + 1] = 0;
                    continue;
                }
                double al = s[k] / d[k], be = s[k + 1] / d[k], h = al * al + be * be;
                if (h > 9)
                {
                    double tau = 3 / Math.Sqrt(h);
                    s[k] = tau * al * d[k];
                    s[k + 1] = tau * be * d[k];
                }
            }
            return s;
        }

        private static double Hermite(List<double> x, List<double> y, double[] s, double t)
        {
            int k = 0;
            while (k < x.Count - 2 && t > x[k + 1])
                k++;
            double h = x[k + 1] - x[k], u = (t - x[k]) / h, u2 = u * u, u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * y[k] + (u3 - 2 * u2 + u) * h * s[k] + (-2 * u3 + 3 * u2) * y[k + 1] + (u3 - u2) * h * s[k + 1];
        }

        /// <summary>An orientation whose z is the measured up (gravity in the sensor at rest); its yaw 0.</summary>
        public static double[] FromGravity(double[] acc)
        {
            double[] u = Normalize(acc);
            // The rotation of u (in the sensor) to z (in the pool): about u × z by the angle between them.
            double[] z = { 0, 0, 1 };
            double[] c = Cross(u, z);
            double s = Math.Sqrt(Dot(c, c)), co = Dot(u, z);
            if (s < 1e-9)
                return co > 0 ? new[] { 1.0, 0, 0, 0 } : new[] { 0, 1.0, 0, 0 };
            double angle = Math.Atan2(s, co);
            double h = Math.Sin(angle / 2);
            return new[] { Math.Cos(angle / 2), c[0] / s * h, c[1] / s * h, c[2] / s * h };
        }

        /// <summary>Madgwick's filter for a gyroscope and an accelerometer (rad/s, any unit): one step.</summary>
        public static double[] Madgwick(double[] q, double gx, double gy, double gz, double ax, double ay, double az, double beta, double dt)
        {
            double q0 = q[0], q1 = q[1], q2 = q[2], q3 = q[3];
            double qd0 = 0.5 * (-q1 * gx - q2 * gy - q3 * gz);
            double qd1 = 0.5 * (q0 * gx + q2 * gz - q3 * gy);
            double qd2 = 0.5 * (q0 * gy - q1 * gz + q3 * gx);
            double qd3 = 0.5 * (q0 * gz + q1 * gy - q2 * gx);

            double norm = Math.Sqrt(ax * ax + ay * ay + az * az);
            // Gravity only when the accelerometer reads 1 g within 10 % (not in the flight, not at the entry, not braking hard).
            if (beta > 0 && norm > 0.9 * G && norm < 1.1 * G)
            {
                ax /= norm;
                ay /= norm;
                az /= norm;
                double _2q0 = 2 * q0, _2q1 = 2 * q1, _2q2 = 2 * q2, _2q3 = 2 * q3, _4q0 = 4 * q0, _4q1 = 4 * q1, _4q2 = 4 * q2,
                    _8q1 = 8 * q1, _8q2 = 8 * q2, q0q0 = q0 * q0, q1q1 = q1 * q1, q2q2 = q2 * q2, q3q3 = q3 * q3;
                double s0 = _4q0 * q2q2 + _2q2 * ax + _4q0 * q1q1 - _2q1 * ay;
                double s1 = _4q1 * q3q3 - _2q3 * ax + 4 * q0q0 * q1 - _2q0 * ay - _4q1 + _8q1 * q1q1 + _8q1 * q2q2 + _4q1 * az;
                double s2 = 4 * q0q0 * q2 + _2q0 * ax + _4q2 * q3q3 - _2q3 * ay - _4q2 + _8q2 * q1q1 + _8q2 * q2q2 + _4q2 * az;
                double s3 = 4 * q1q1 * q3 - _2q1 * ax + 4 * q2q2 * q3 - _2q2 * ay;
                double sn = Math.Sqrt(s0 * s0 + s1 * s1 + s2 * s2 + s3 * s3);
                if (sn > 1e-12)
                {
                    qd0 -= beta * s0 / sn;
                    qd1 -= beta * s1 / sn;
                    qd2 -= beta * s2 / sn;
                    qd3 -= beta * s3 / sn;
                }
            }

            q0 += qd0 * dt;
            q1 += qd1 * dt;
            q2 += qd2 * dt;
            q3 += qd3 * dt;
            double qn = Math.Sqrt(q0 * q0 + q1 * q1 + q2 * q2 + q3 * q3);
            return new[] { q0 / qn, q1 / qn, q2 / qn, q3 / qn };
        }

        public static double[] Conjugate(double[] q)
        {
            return new[] { q[0], -q[1], -q[2], -q[3] };
        }

        /// <summary>A vector turned by a unit quaternion (w, x, y, z).</summary>
        public static double[] Rotate(double[] q, double[] v)
        {
            double w = q[0], x = q[1], y = q[2], z = q[3];
            double r00 = 1 - 2 * (y * y + z * z), r01 = 2 * (x * y - w * z), r02 = 2 * (x * z + w * y);
            double r10 = 2 * (x * y + w * z), r11 = 1 - 2 * (x * x + z * z), r12 = 2 * (y * z - w * x);
            double r20 = 2 * (x * z - w * y), r21 = 2 * (y * z + w * x), r22 = 1 - 2 * (x * x + y * y);
            return new[] { r00 * v[0] + r01 * v[1] + r02 * v[2], r10 * v[0] + r11 * v[1] + r12 * v[2], r20 * v[0] + r21 * v[1] + r22 * v[2] };
        }

        public static double Dot(double[] a, double[] b)
        {
            return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }

        public static double[] Cross(double[] a, double[] b)
        {
            return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }

        public static double[] Normalize(double[] a)
        {
            double m = Math.Sqrt(Dot(a, a));
            return m > 1e-12 ? new[] { a[0] / m, a[1] / m, a[2] / m } : new[] { 0, 0, 1.0 };
        }
    }
}
