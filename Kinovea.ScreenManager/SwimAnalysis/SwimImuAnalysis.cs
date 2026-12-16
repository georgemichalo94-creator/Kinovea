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
    /// (2.55.0) What a motion sensor on the hips (sacrum) gives of an attempt of 25 m, from its accelerometer and gyroscope alone and,
    /// when the video has them, its distances:
    /// - the orientation of the sensor (the gyroscope, its bias taken while the swimmer stands still, corrected slowly towards
    ///   gravity by the accelerometer when it reads about 1 g: Madgwick's filter for 6 axes), the acceleration without gravity in
    ///   the frame of the pool;
    /// - the direction of the swim (the horizontal velocity the start gives the hips), the axis of the body in the sensor (where it
    ///   points during the glide), followed through the swim (the yaw of a gyroscope drifts slowly);
    /// - the events: the first movement, the flight (the accelerometer near 0 g: release and entry), the touch (the last braking);
    /// - the speed of the hips along the lane: the forward acceleration through a Kalman smoother whose measurements are the head
    ///   at the distances of the video (5/10/15/20/25 m), one length ahead of the hips (estimated with them), and which follows a
    ///   slowly changing bias of the forward acceleration; its uncertainty is the band of the speed (2.55.0);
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

        /// <summary>
        /// (2.56.19) The bias of the forward acceleration the speed took out of it (Smooth: what a tilt error or the zero of the
        /// accelerometer leaves in it), m/s² at each sample; 0 before the first movement and without a distance of the video.
        /// </summary>
        public double[] ForwardBias = new double[0];
        public double[] Speed = new double[0];
        public double[] Distance = new double[0];
        public double[] Roll = new double[0];
        public double[] PitchRate = new double[0];

        /// <summary>
        /// (2.55.0) The hips across the swim (m, about their middle in each cycle): up (+) and down, and to the left (+) and right of the
        /// lane; of the middle of the pelvis (the axis of its roll), the arc of the sensor on the back as the body rolls taken out. NaN
        /// out of the cycles and the kicks measured.
        /// </summary>
        public double[] Heave = new double[0];
        public double[] Sway = new double[0];

        /// <summary>(2.55.0) The same at the sensor (on the back: as a mark on it would move in a video), for checking with the video.</summary>
        public double[] HeaveAtSensor = new double[0];
        public double[] SwayAtSensor = new double[0];

        /// <summary>(2.55.0) The uncertainty of the speed (1 σ, m/s) per sample, and its median over the swim (the «±» of the chart).</summary>
        public double[] SpeedSigma = new double[0];
        public double SpeedError = double.NaN;

        /// <summary>
        /// (2.55.7) The speed and the distances are known: tied to distances of the video (the clicks of the analysis: the head at 5/10/15,
        /// the touch at 25…). Without them the sensor alone does not know them (an error of a degree of tilt is metres in seconds) and no
        /// distance is taken for granted (no 25 m at the touch): what it gives then is the change of the speed (Forward, ChangeAt), the
        /// path of the hips and the roll. Speed and Distance are then its integration from rest, for nothing shown.
        /// </summary>
        public bool SpeedKnown;

        /// <summary>(2.55.7) The last distance of the video it was tied to (sensor time; NaN: none): after it the speed is not known.</summary>
        public double KnownTo = double.NaN;

        /// <summary>(2.55.0) How far the head is ahead of the hips (with where the hips stood at the start), as the distances say (m).</summary>
        public double HeadOffset = double.NaN;

        /// <summary>(2.55.0) Samples at the end of the range of the accelerometer and of the gyroscope (a clipped signal: less sure there).</summary>
        public int ClippedAcc, ClippedGyro;

        // Events, seconds on the clock of the sensor (NaN: not found).
        public double Rest = double.NaN;
        public double Motion = double.NaN;
        public double Release = double.NaN;
        public double Entry = double.NaN;
        public double Breakout = double.NaN;
        public double Touch = double.NaN;
        public List<double> Strokes = new List<double>();
        public List<double> Kicks = new List<double>();

        /// <summary>
        /// (2.56.11) Where the swim ends (the last stroke, kick or push with 4 s of none after it, and half a second); the end of the
        /// attempt (the touch, else that, not before the last distance of the video); the swim to its end (no later than the end of the
        /// swim); where the swim starts (the breakout; of a breaststroke or a butterfly the first of its regular cycles). NaN: none.
        /// </summary>
        public double SwimEnd = double.NaN;
        public double End = double.NaN;
        public double SwimTo = double.NaN;
        public double SwimStart = double.NaN;

        /// <summary>
        /// (2.56.16) The swim to its end as before 2.56.16 (no later than the end of the swim): the speed of the swim goes to it (a little
        /// after the last distance clicked). SwimTo: of an attempt without a touch, no later than its last distance clicked (a start of
        /// 15 m: its strokes, cycles, rate and roll to the 15 m, not the ones the swimmer makes after it before stopping).
        /// </summary>
        public double SwimOn = double.NaN;

        /// <summary>
        /// (2.56.11) The marks of Strokes in a cycle: 2, the turns of the roll (freestyle, backstroke); 1, the rise of the body in each
        /// cycle (breaststroke, butterfly).
        /// </summary>
        public int PerCycle = 2;

        /// <summary>(2.56.11) How far the axis of the body points over the horizontal (degrees; breaststroke and butterfly only).</summary>
        public double[] Elevation = new double[0];

        // Values.
        public double StrokeRate = double.NaN;
        public double CycleLength = double.NaN;
        public double SpeedVariation = double.NaN;
        public double RollLeft = double.NaN;
        public double RollRight = double.NaN;
        public double MaxSpeed = double.NaN;

        /// <summary>
        /// (2.56.22) The speed shown: the smoother's speed through a light filter (6 Hz, both ways: no lag), as the charts of the laboratory
        /// (the wave of each stroke and kick kept, the jolts of the sensor on its strap out: 5.2 tops a second unfiltered on the 15.12.2026
        /// attempts, some 4 in the laboratory), never under 0 (the body does not go backwards; in a breaststroke the hips stop for an instant,
        /// that stays), each part between two clicks keeping its distance (the times at the clicks the same). RawSpeed: the smoother's own.
        /// MeanSpeed: the mean from the first movement to the end of the speed shown; MinSpeed: the lowest after the highest (after the
        /// push of the start or of the turn); MaxSpeedTime, MinSpeedTime: when (sensor time).
        /// </summary>
        public double[] RawSpeed = new double[0];
        public double ShownTo = double.NaN;
        public double MeanSpeed = double.NaN;
        public double MinSpeed = double.NaN;
        public double MaxSpeedTime = double.NaN;
        public double MinSpeedTime = double.NaN;
        public const double DisplayCut = 6.0;

        /// <summary>
        /// (2.55.0) The hips in a cycle of the swim (two strokes), up-down and sideways, and up-down in a kick under the water (m: the
        /// mean span of the cycles, of the kicks).
        /// </summary>
        public double HeaveSwim = double.NaN;
        public double SwaySwim = double.NaN;
        public double HeaveKicks = double.NaN;

        /// <summary>(2.55.0) How far above the axis of the roll of the pelvis the sensor sits on the back (m): the radius of its arc as the body rolls.</summary>
        public const double SensorLever = 0.10;

        /// <summary>
        /// (2.55.0) The path of the hips from the side: their height from where they were at the signal (m, up +; else from the first
        /// movement) at each sample, to the touch; NaN elsewhere. The deepest point before the breakout (m from the signal, below:
        /// negative) and when; the level of the hips in the swim (m from the signal).
        /// </summary>
        public double[] Height = new double[0];
        public double Deepest = double.NaN;
        public double DeepestTime = double.NaN;
        public double SwimLevel = double.NaN;

        /// <summary>
        /// (2.56.11) The hips at the signal over the surface of the water (m; NaN: no path). Height, Deepest and SwimLevel are from the
        /// surface (≈: SwimUnderSurface over the level of the hips in the swim), as a coach reads them; before 2.56.11 from the hips at
        /// the signal.
        /// </summary>
        public double SignalHeight = double.NaN;

        /// <summary>(2.55.0) How far under the surface the hips swim (taken: the surface is this much over their level in the swim).</summary>
        public const double SwimUnderSurface = 0.08;

        /// <summary>(2.55.0) The bias of the accelerometer the path of the hips took out (m/s², in the sensor), null when none.</summary>
        public double[] PathBias;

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
            return Analyze(rec, style, signal, splits, touch, true);
        }

        /// <summary>
        /// (2.55.6) As above; afterSignal: the first movement looked for after the signal (a horn: the attempt starts there); false when
        /// the signal is only where the time of a video starts (the end of a push from the water: its movement began before it).
        /// </summary>
        public static SwimImuAnalysis Analyze(SwimImuRecording rec, string style, double signal, IList<KeyValuePair<double, double>> splits, double touch, bool afterSignal)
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

            // (2.55.0) A signal at the end of the range of the sensor (the push or the entry of a strong start beyond its g): noted.
            a.ClippedAcc = Clipped(rec.Acc, n, 2 * G);
            a.ClippedGyro = Clipped(rec.Gyro, n, 300);
            if (a.ClippedAcc > 0)
                a.Notes.Add("the accelerometer reached the end of its range in " + a.ClippedAcc + " samples");
            if (a.ClippedGyro > 0)
                a.Notes.Add("the gyroscope reached the end of its range in " + a.ClippedGyro + " samples");
            if (!rec.Calibrated)
                a.Notes.Add("the accelerometer of the sensor is not calibrated");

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

            // (2.56.20) The bias of the gyroscope: the median of its calm moments (under CalmGyro for 0.4 s) of the 30 s before the signal
            // (before the stillness without one), not the mean of the stillness alone. A stillness can be a slow turn: 15.12.2026, a start
            // from the water, the stillness 11.5 s before the horn turning 4 °/s, the bias that far off; the hips tilted 60 – 80° by the
            // end, the gravity +7 to +10 m/s² in the forward acceleration (the speed bent between the distances clicked, up to 3.3 m/s
            // after a push of 2.7), the roll 16° / 14° (53° / 29° with the median; the dives of that day as before, within 1 m/s²).
            double[] calm = CalmGyroBias(rec, !double.IsNaN(signal) ? signal : rec.Time[still], 30.0, rate);
            if (calm != null)
                bias = calm;
            a.GyroBias = bias;

            // ---- Orientation (Madgwick, 6 axes): q turns the sensor into the pool (z up).
            double[][] q = new double[n][];
            double[] cur = FromGravity(acc0);
            // A slow correction towards gravity: the accelerations of a swim are not gravity (the error stays smooth, the distances of
            // the video take it out).
            const double beta = 0.01;
            // (2.56.11) Known at the stillness before the start (gravity there): from it forward, and back to the start of the log by
            // the gyroscope alone. Taken at the first sample of the log before, it was wherever the swimmer was then (on 14.12.2026
            // walking to the block, 30 s before the horn): up to 7 m/s² of gravity in the forward acceleration of a swimmer standing
            // still, the speed bent out of its shape between the distances of the video.
            q[still] = cur;
            for (int i = still + 1; i < n; i++)
            {
                double gx = (rec.Gyro[3 * i] - bias[0]) * Math.PI / 180, gy = (rec.Gyro[3 * i + 1] - bias[1]) * Math.PI / 180,
                    gz = (rec.Gyro[3 * i + 2] - bias[2]) * Math.PI / 180;
                double ax = rec.Acc[3 * i], ay = rec.Acc[3 * i + 1], az = rec.Acc[3 * i + 2];
                double step = Math.Max(1e-4, Math.Min(0.05, rec.Time[i] - rec.Time[i - 1]));
                cur = Madgwick(cur, gx, gy, gz, ax, ay, az, beta, step);
                q[i] = cur;
            }

            cur = q[still];
            for (int i = still - 1; i >= 0; i--)
            {
                double gx = (rec.Gyro[3 * i + 3] - bias[0]) * Math.PI / 180, gy = (rec.Gyro[3 * i + 4] - bias[1]) * Math.PI / 180,
                    gz = (rec.Gyro[3 * i + 5] - bias[2]) * Math.PI / 180;
                double step = Math.Max(1e-4, Math.Min(0.05, rec.Time[i + 1] - rec.Time[i]));
                cur = Madgwick(cur, -gx, -gy, -gz, 0, 0, 0, 0, step);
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
            // (2.55.6) With the signal: the first movement after it (the attempt starts at the signal, for a start, a turn or a swim
            // from the water alike: the swimmer moves before it to take his place, into the water too); none after it: from the
            // stillness, as before (a signal given late).
            int motion = -1;
            int fromSignal = still;
            if (afterSignal && !double.IsNaN(signal))
            {
                int atSignal = Array.BinarySearch(rec.Time, signal);
                if (atSignal < 0)
                    atSignal = ~atSignal;
                fromSignal = Math.Max(still, Math.Min(n - 1, atSignal));
            }

            // (2.56.19) After the signal, the movement from the position of the swimmer at it (the mean of its last 0.3 s before it), not
            // from the stillness: a start from the water (a backstroke holding the block, a push from the wall) is still long before the
            // signal only out of the water, and from that every small change read as moving at the signal (15.12.2026: reactions of
            // 0.00 s; the first movement 0.20 s and 0.16 s after the horn).
            double[] setDeviation = afterSignal && !double.IsNaN(signal) && fromSignal > still ? DeviationFrom(rec, signal - 0.35, signal - 0.05, rate) : null;
            foreach (int searchFrom in fromSignal > still ? new[] { fromSignal, still } : new[] { still })
            {
                double[] dev = searchFrom == fromSignal && fromSignal > still && setDeviation != null ? setDeviation : deviation;
                for (int i = searchFrom; i < n - (int)(0.05 * rate); i++)
                {
                    bool moving = true;
                    for (int k = i; k < i + Math.Max(2, (int)(0.05 * rate)); k++)
                        moving &= gyroNorm[k] > 25 || dev[k] > 0.08 * G;
                    if (moving)
                    {
                        motion = i;
                        break;
                    }
                }

                if (motion >= 0)
                    break;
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
            // (2.56.11) A flight the accelerometer does not read near 0 g (the hips turning fast in the air): by the impact after it.
            if (flightStart < 0)
                a.FindEntry(motion, accNorm, rate, out flightStart, out flightEnd);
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
            // (2.55.0) Up and to the left of the swim (the hips across it), and where the back of the sensor points (its arc as the body rolls).
            double[] upAcc = new double[n], leftAcc = new double[n], backUp = new double[n], backLeft = new double[n];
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
                upAcc[i] = aw[i][2];
                leftAcc[i] = -aw[i][0] * d[1] + aw[i][1] * d[0];
                double[] back = Rotate(q[i], up);
                backUp[i] = back[2];
                backLeft[i] = -back[0] * d[1] + back[1] * d[0];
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
            // (2.56.11) The swim ends where the swimmer stops (a start of 15 m: some seconds before the stop of the cameras; standing
            // in the water, getting out: no strokes).
            a.SwimEnd = a.FindSwimEnd(gyroNorm, rate, swimFrom);
            if (a.Style == "br" || a.Style == "fly")
            {
                // (2.56.11) Breaststroke, butterfly: a cycle a rise and fall of the body (the hips hardly roll).
                a.PerCycle = 1;
                a.Elevation = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double[] u = Rotate(Conjugate(q[i]), new[] { 0, 0, 1.0 });
                    a.Elevation[i] = Math.Asin(Math.Max(-1, Math.Min(1, Dot(u, axis)))) * 180 / Math.PI;
                }

                a.FindCycles(swimFrom + 0.5);
            }
            else
            {
                a.FindStrokes(swimFrom);
            }

            // (2.56.19) The swim goes on at least to the last distance clicked on the video (15.12.2026, a backstroke: its kicks on the back
            // turned the hips under 150 °/s for 5 s, its swim taken for ended at 2.1 s and its strokes to the 15 m dropped).
            if (splits != null)
            {
                foreach (KeyValuePair<double, double> mk in splits)
                {
                    if (mk.Key > rec.Time[motion] && mk.Key <= rec.Time[n - 1] && !(mk.Key <= a.SwimEnd))
                        a.SwimEnd = mk.Key;
                }
            }

            a.Strokes = a.Strokes.Where(s => s <= a.SwimEnd).ToList();
            if (a.PerCycle == 2)
            {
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

                a.SwimStart = a.Breakout;
            }
            else
            {
                // The breakout of a breaststroke or a butterfly not taken from the sensor (its pull-out is a cycle too): the swim from the
                // first of its regular cycles.
                a.SwimStart = a.RegularStart();
                // (2.56.19) A start of 15 m has too few cycles to be regular (15.12.2026, a butterfly: a top under the water at 4.3 s and its
                // two strokes at 7.1 and 8.1 s; no swim, its strokes «–», its rate 35 from the top under the water): the first top not alone.
                if (double.IsNaN(a.SwimStart))
                    a.SwimStart = FirstCycle(a.Strokes);
                // (2.56.18) The rise of the body at the end of the underwater part makes a top of its own before the first stroke, as
                // regular in time as the cycles (15.12.2026, attempt 6: counted as a fourth stroke to the 15 m of three); no stroke.
                List<double> tops = a.Strokes.Select(t => Interp(a.T, a.Elevation, t)).ToList();
                int rise = RiseTopIndex(a.Strokes, tops, a.SwimStart);
                if (rise >= 0)
                {
                    a.RiseTop = a.Strokes[rise];
                    a.Strokes.RemoveAt(rise);
                }
            }

            // (2.56.11) The touch: of the video; none when the clicks of the video stop short of the wall (a start of 15 m: before, the
            // swimmer standing up or getting out was taken for it, at 98 s).
            double farthest = 0, lastMark = double.NaN;
            if (splits != null)
            {
                foreach (KeyValuePair<double, double> s in splits)
                {
                    if (s.Key <= rec.Time[motion] || s.Key > rec.Time[n - 1])
                        continue;

                    farthest = Math.Max(farthest, s.Value);
                    lastMark = double.IsNaN(lastMark) ? s.Key : Math.Max(lastMark, s.Key);
                }
            }

            if (!double.IsNaN(touch))
                a.Touch = touch;
            else if (!double.IsNaN(lastMark) && farthest < 22)
                a.Touch = double.NaN;
            else
                a.Touch = a.FindTouch();

            // The end of the attempt: the touch, else the end of the swim, not before the last distance of the video (a glide after the
            // last stroke to it).
            a.End = !double.IsNaN(a.Touch) ? a.Touch : (double.IsNaN(lastMark) ? a.SwimEnd : Math.Max(a.SwimEnd, lastMark));
            a.SwimTo = Math.Min(a.SwimEnd, a.End);
            a.SwimOn = a.SwimTo;
            // (2.56.16) An attempt without a touch, measured by the distances clicked on the video (a start of 15 m): its swim to the last
            // of them for its strokes, its cycles, the rate and the roll (the swimmer goes on some metres and stops, 15.12.2026).
            if (double.IsNaN(a.Touch) && !double.IsNaN(lastMark))
                a.SwimTo = Math.Min(a.SwimOn, lastMark);
            a.FindKicks();
            a.Hips(upAcc, leftAcc, backUp, backLeft);
            // (2.55.0) The path of the hips on the gyroscope alone from the still before the start, each step turned by the mean of
            // the rates at its two ends (a rate is the one of its moment): turned by the rate at its end, the orientation runs half a
            // sample ahead, and in the turn of the push (some 80°/s, 13 m/s² forward) that leaks into the up (the CI: the swim some
            // 10 cm too high). Without the slow pull towards gravity either: it takes the braking of the glide for a tilt; the
            // gyroscope drifts a tenth of a degree in the seconds of a dive.
            double[][] qg = new double[n][];
            double[] upGyro = new double[n];
            for (int i = 0; i < n; i++)
            {
                if (i <= still || i == 0)
                {
                    qg[i] = q[i];
                }
                else
                {
                    double gx = (0.5 * (rec.Gyro[3 * i] + rec.Gyro[3 * i - 3]) - bias[0]) * Math.PI / 180,
                        gy = (0.5 * (rec.Gyro[3 * i + 1] + rec.Gyro[3 * i - 2]) - bias[1]) * Math.PI / 180,
                        gz = (0.5 * (rec.Gyro[3 * i + 2] + rec.Gyro[3 * i - 1]) - bias[2]) * Math.PI / 180;
                    double step = Math.Max(1e-4, Math.Min(0.05, rec.Time[i] - rec.Time[i - 1]));
                    qg[i] = Madgwick(qg[i - 1], gx, gy, gz, 0, 0, 0, 0, step);
                }

                upGyro[i] = Rotate(qg[i], new double[] { rec.Acc[3 * i], rec.Acc[3 * i + 1], rec.Acc[3 * i + 2] })[2] - G;
            }

            a.Path(upGyro, backUp, signal, qg);

            // ---- Tied to the distances of the video (or to the 25 m alone): the Kalman smoother.
            a.Smooth(splits, motion, rec.Calibrated);
            a.ForDisplay(motion);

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

        /// <summary>
        /// (2.56.11) The flight of a dive whose accelerometer does not read near 0 g: on the hips the body turns fast in the air (600 –
        /// 1400 °/s), and the flights of 14.12.2026 read 0.3 – 0.8 g. The entry: the acceleration (over 25 ms) rising past 2.2 g within
        /// 0.12 s after a stretch under 0.8 g of 40 ms or more, the last such from 0.3 s to 2 s after the first movement (the push of the
        /// back foot from the block is one before it); the release: back from that stretch to the end of the push (the acceleration
        /// last over 1.5 g). On 14.12.2026 the entries 1.07 – 1.23 s after the horn, one of them 1.06 s in its video; the stretch went
        /// under 0.65 g in each (in the water the body floats at 1 g: a push from the wall has none). -1 when none.
        /// (2.56.19) The impact up to LateImpact after the stretch: a dive whose body goes in bit by bit (15.12.2026, a butterfly: the hands
        /// in at 1.03 s, the hips at 1.20 s, the 2.2 g 0.17 s after the flight: no entry, no underwater part, no strokes); the entry then
        /// where the body begins to brake (past 1.5 g), as its video shows it, not the hips.
        /// </summary>
        private void FindEntry(int motion, double[] accNorm, double rate, out int release, out int entry)
        {
            release = entry = -1;
            int n = T.Length;
            int w = Math.Max(1, (int)Math.Round(0.0125 * rate));
            double[] sum = new double[n + 1];
            for (int i = 0; i < n; i++)
                sum[i + 1] = sum[i] + accNorm[i];
            double[] s = new double[n];
            for (int i = 0; i < n; i++)
            {
                int lo = Math.Max(0, i - w), hi = Math.Min(n - 1, i + w);
                s[i] = (sum[hi + 1] - sum[lo]) / (hi - lo + 1);
            }

            int from = Math.Max(1, IndexAt(T[motion] + 0.3)), to = IndexAt(T[motion] + 2.0);
            int lowStart = -1, lowEnd = -1;
            for (int i = from; i <= to; i++)
            {
                if (s[i] < 0.8 * G)
                {
                    int j = i;
                    double least = s[i];
                    while (j <= to && s[j] < 0.8 * G)
                    {
                        least = Math.Min(least, s[j]);
                        j++;
                    }

                    if (T[j - 1] - T[i] >= 0.04 && least < 0.65 * G)
                    {
                        lowStart = i;
                        lowEnd = j - 1;
                    }

                    i = j - 1;
                    continue;
                }

                if (lowEnd >= 0 && s[i] >= 2.2 * G && s[i - 1] < 2.2 * G && T[i] - T[lowEnd] <= LateImpact)
                {
                    int r = lowStart;
                    while (r > motion && s[r] < 1.5 * G)
                        r--;
                    release = r;
                    entry = i;
                    if (T[i] - T[lowEnd] > 0.12)
                    {
                        int k = lowEnd + 1;
                        while (k < i && s[k] < 1.5 * G)
                            k++;
                        entry = k;
                    }

                    lowEnd = -1;
                }
            }
        }

        /// <summary>
        /// (2.56.19) How far the acceleration of each sample is from its mean from `from` to `to` (s, sensor time; m/s²): the position of
        /// the swimmer then. Null when that span has under a tenth of a second of samples.
        /// </summary>
        public static double[] DeviationFrom(SwimImuRecording rec, double from, double to, double rate)
        {
            int n = rec.Count;
            double[] mean = new double[3];
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                if (rec.Time[i] < from || rec.Time[i] > to)
                    continue;
                for (int k = 0; k < 3; k++)
                    mean[k] += rec.Acc[3 * i + k];
                count++;
            }

            if (count < Math.Max(5, (int)(0.1 * rate)))
                return null;

            for (int k = 0; k < 3; k++)
                mean[k] /= count;
            double[] d = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = rec.Acc[3 * i] - mean[0], y = rec.Acc[3 * i + 1] - mean[1], z = rec.Acc[3 * i + 2] - mean[2];
                d[i] = Math.Sqrt(x * x + y * y + z * z);
            }

            return d;
        }

        /// <summary>(2.56.20) The gyroscope of a calm moment (°/s, every sample of 0.4 s under it): see CalmGyroBias.</summary>
        public const double CalmGyro = 8;

        /// <summary>
        /// (2.56.20) The bias of the gyroscope (°/s): the median, axis by axis, of the means of its calm moments (0.4 s each, none
        /// overlapping, every sample under CalmGyro) in the `span` s before `until`; null with fewer than three.
        /// </summary>
        public static double[] CalmGyroBias(SwimImuRecording rec, double until, double span, double rate)
        {
            int n = rec.Count;
            if (n == 0 || rec.Gyro.Length < 3 * n || double.IsNaN(until))
                return null;

            int w = Math.Max(5, (int)(0.4 * rate));
            int end = Array.BinarySearch(rec.Time, until);
            if (end < 0)
                end = ~end;
            end = Math.Min(n, end);
            int from = Array.BinarySearch(rec.Time, until - span);
            if (from < 0)
                from = ~from;

            List<double>[] means = { new List<double>(), new List<double>(), new List<double>() };
            int i = Math.Max(w, from + w);
            while (i <= end)
            {
                bool calm = true;
                for (int k = i - w; k < i && calm; k++)
                {
                    double x = rec.Gyro[3 * k], y = rec.Gyro[3 * k + 1], z = rec.Gyro[3 * k + 2];
                    calm = x * x + y * y + z * z < CalmGyro * CalmGyro;
                }

                if (!calm)
                {
                    i += 5;
                    continue;
                }

                for (int a = 0; a < 3; a++)
                {
                    double s = 0;
                    for (int k = i - w; k < i; k++)
                        s += rec.Gyro[3 * k + a];
                    means[a].Add(s / w);
                }

                i += w;
            }

            if (means[0].Count < 3)
                return null;

            double[] bias = new double[3];
            for (int a = 0; a < 3; a++)
            {
                List<double> m = means[a].OrderBy(x => x).ToList();
                int c = m.Count;
                bias[a] = c % 2 == 1 ? m[c / 2] : 0.5 * (m[c / 2 - 1] + m[c / 2]);
            }

            return bias;
        }

        /// <summary>(2.56.19) The turn of the hips (°/s, over 0.1 s) of a swimmer still swimming or kicking: see FindSwimEnd.</summary>
        public const double SwimBusy = 120;

        /// <summary>(2.56.19) The end of the swim in the turn of the hips (°/s, its norm) from `swimFrom`: as Analyze finds it (FindSwimEnd).</summary>
        public static double SwimEndOf(double[] t, double[] gyroNorm, double rate, double swimFrom)
        {
            SwimImuAnalysis a = new SwimImuAnalysis { T = t };
            return a.FindSwimEnd(gyroNorm, rate, swimFrom);
        }

        /// <summary>(2.56.19) How late after the flight of a dive the hips may hit the water (s): see FindEntry.</summary>
        public const double LateImpact = 0.30;

        /// <summary>
        /// (2.56.19) The entry of a dive in an acceleration (m/s², its norm) from the first movement `motion`: as Analyze finds it when the
        /// accelerometer does not read near 0 g in the flight (FindEntry); -1 when none.
        /// </summary>
        public static int EntryIndex(double[] t, double[] accNorm, double rate, int motion)
        {
            SwimImuAnalysis a = new SwimImuAnalysis { T = t };
            int release, entry;
            a.FindEntry(motion, accNorm, rate, out release, out entry);
            return entry;
        }

        /// <summary>
        /// (2.56.11) The end of the swim: the last moment of a stroke, a kick or a push (the gyroscope over 150 °/s over 0.1 s) with 4 s
        /// or more of none after it, and half a second (the end of that stroke); the end of the recording when none. A breaststroke
        /// glides up to some 2.5 s between its strokes; standing in the water after a start of 15 m (14.12.2026) the hips hardly turn.
        /// (2.56.19) Over SwimBusy (120 °/s; 150 before): the kicks on the back under the water of a backstroke turn the hips 115 – 145 °/s,
        /// standing in the water after it under 90 (15.12.2026; its swim taken for ended at 2.1 s, its kicks for nothing).
        /// </summary>
        private double FindSwimEnd(double[] gyroNorm, double rate, double swimFrom)
        {
            int n = T.Length;
            if (n == 0)
                return double.NaN;

            int w = Math.Max(1, (int)(0.05 * rate));
            double[] sum = new double[n + 1];
            for (int i = 0; i < n; i++)
                sum[i + 1] = sum[i] + gyroNorm[i];
            int last = -1;
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(swimFrom) || T[i] < swimFrom - 0.5)
                    continue;

                int lo = Math.Max(0, i - w), hi = Math.Min(n - 1, i + w);
                if ((sum[hi + 1] - sum[lo]) / (hi - lo + 1) <= SwimBusy)
                    continue;

                if (last >= 0 && T[i] - T[last] >= 4.0)
                    break;
                last = i;
            }

            return last >= 0 ? Math.Min(T[n - 1], T[last] + 0.5) : T[n - 1];
        }

        /// <summary>
        /// (2.56.11) The cycles of a breaststroke or a butterfly: the rise of the body in each (the axis of the body over the horizontal,
        /// over 0.1 s, rising and then falling by 12° or more), its top, 0.8 s apart or more; from `from` (half a second after the
        /// entry) to the end of the swim.
        /// </summary>
        private void FindCycles(double from)
        {
            int n = T.Length;
            Strokes = new List<double>();
            if (Elevation.Length != n || n == 0)
                return;

            double rate = Recording.Rate;
            int w = Math.Max(1, (int)(0.05 * rate));
            double[] sum = new double[n + 1];
            for (int i = 0; i < n; i++)
                sum[i + 1] = sum[i] + Elevation[i];
            double[] e = new double[n];
            for (int i = 0; i < n; i++)
            {
                int lo = Math.Max(0, i - w), hi = Math.Min(n - 1, i + w);
                e[i] = (sum[hi + 1] - sum[lo]) / (hi - lo + 1);
            }

            int start = IndexAt(from);
            double low = e[start];
            int top = -1;
            for (int i = start + 1; i < n; i++)
            {
                double v = e[i];
                if (top < 0)
                {
                    if (v < low)
                        low = v;
                    else if (v - low >= 12)
                        top = i;
                }
                else if (v > e[top])
                {
                    top = i;
                }
                else if (e[top] - v >= 12)
                {
                    if (Strokes.Count == 0 || T[top] - Strokes[Strokes.Count - 1] >= 0.8)
                        Strokes.Add(T[top]);
                    low = v;
                    top = -1;
                }
            }
        }

        /// <summary>
        /// (2.56.11) The first of the regular cycles of a breaststroke or a butterfly: the first of three cycles in a row (two spans) each
        /// within a quarter of the median span. NaN: none (fewer than four cycles).
        /// </summary>
        private double RegularStart()
        {
            if (Strokes.Count < 4)
                return double.NaN;

            List<double> spans = new List<double>();
            for (int k = 1; k < Strokes.Count; k++)
                spans.Add(Strokes[k] - Strokes[k - 1]);
            List<double> sorted = spans.OrderBy(x => x).ToList();
            double median = sorted[sorted.Count / 2];
            for (int k = 0; k + 1 < spans.Count; k++)
            {
                if (Math.Abs(spans[k] - median) <= 0.25 * median && Math.Abs(spans[k + 1] - median) <= 0.25 * median)
                    return Strokes[k];
            }

            return double.NaN;
        }

        /// <summary>
        /// (2.56.19) The first cycle of a breaststroke or a butterfly whose cycles are too few to be regular (a start of 15 m): the first
        /// top not alone, a top being alone when the next comes over 2.5 s after it (longer than the glide of a breaststroke) or over 1.6
        /// times the span after that next one (a top under the water before the strokes); the last top when all are alone; NaN with fewer
        /// than two.
        /// </summary>
        public static double FirstCycle(IList<double> tops)
        {
            if (tops == null || tops.Count < 2)
                return double.NaN;

            for (int k = 0; k + 1 < tops.Count; k++)
            {
                double span = tops[k + 1] - tops[k];
                bool alone = span > 2.5 || (k + 2 < tops.Count && span > 1.6 * (tops[k + 2] - tops[k + 1]));
                if (!alone)
                    return tops[k];
            }

            return tops[tops.Count - 1];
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
            Strokes.AddRange(RollTurns(T, r, start, 10, FirstTurnWithin));
            Strokes = Strokes.Distinct().OrderBy(t => t).ToList();
        }

        /// <summary>
        /// (2.56.19) The first stroke of a freestyle or a backstroke: a turn of the roll this long at most after the turn before it (half a
        /// cycle: 0.5 – 0.9 s), else one well off the level of the roll before it (DriftDegrees: the first stroke after a glide, the roll
        /// even before it). One later and on its level is the roll drifting under the water (15.12.2026: the backstroke at 7.05 s, 4.4 s
        /// after the turn before it and 3° off its level, its breakout 0.9 s early; the freestyle at 3.25 s, 1.9 s and 1°: 0.8 s early;
        /// their first strokes 29° – 48° off).
        /// </summary>
        public const double FirstTurnWithin = 1.5;

        /// <summary>(2.56.19) How far off the level of the roll before it (the median of 1 – 0.3 s before) a first stroke turns at least (°).</summary>
        public const double DriftDegrees = 12;

        /// <summary>(2.56.19) A turn of the roll on the level before it: under DriftDegrees from the median of 1 – 0.3 s before it.</summary>
        private static bool OnLevel(double[] t, double[] r, int at)
        {
            List<double> before = new List<double>();
            for (int k = at; k >= 0 && t[k] >= t[at] - 1.0; k--)
            {
                if (t[k] <= t[at] - 0.3)
                    before.Add(r[k]);
            }

            if (before.Count == 0)
                return false;

            before.Sort();
            return Math.Abs(r[at] - before[before.Count / 2]) < DriftDegrees;
        }

        /// <summary>
        /// The turns of the (smoothed) roll from `start`: each a top or a bottom the roll then leaves by `swing` degrees or more; (2.56.19)
        /// the first kept only when it comes `within` s or less after the turn before it or turns off the level before it (the leading ones
        /// on their level a drift).
        /// </summary>
        public static List<double> RollTurns(double[] t, double[] r, int start, double swing, double within)
        {
            List<double> turns = new List<double>();
            int n = Math.Min(t.Length, r.Length);
            if (start < 0 || start >= n)
                return turns;

            int dirn = 0, maxAt = start, minAt = start, prev = start;
            double max = r[start], min = r[start];
            for (int i = start + 1; i < n; i++)
            {
                double v = r[i];
                if (dirn == 0)
                {
                    if (v > max) { max = v; maxAt = i; }
                    if (v < min) { min = v; minAt = i; }
                    if (v - min > swing)
                    {
                        dirn = 1;
                        prev = minAt;
                    }
                    else if (max - v > swing)
                    {
                        dirn = -1;
                        prev = maxAt;
                    }
                }
                else if (dirn == 1)
                {
                    if (v > max) { max = v; maxAt = i; }
                    else if (max - v > swing)
                    {
                        if (turns.Count > 0 || t[maxAt] - t[prev] <= within || !OnLevel(t, r, maxAt))
                            turns.Add(t[maxAt]);
                        prev = maxAt;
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
                        if (turns.Count > 0 || t[minAt] - t[prev] <= within || !OnLevel(t, r, minAt))
                            turns.Add(t[minAt]);
                        prev = minAt;
                        dirn = 1;
                        max = v;
                        maxAt = i;
                    }
                }
            }

            return turns;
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
            // (2.56.14) None in a breaststroke: its underwater part has one dolphin kick, and the turns of its pull counted as kicks
            // (7 and 8 in the attempts of 14.12.2026).
            if (Style == "br")
                return;

            double startAt = !double.IsNaN(Entry) ? Entry + 0.25 : Motion + 0.4;
            // (2.56.11) Until the breakout, else (a breaststroke, a butterfly) the first of the regular cycles.
            double until = !double.IsNaN(Breakout) ? Breakout : SwimStart;
            if (double.IsNaN(startAt) || double.IsNaN(until))
                return;
            int i0 = Array.BinarySearch(T, startAt);
            if (i0 < 0)
                i0 = ~i0;
            for (int i = Math.Max(1, i0); i < T.Length - 1 && T[i] < until - 0.1; i++)
            {
                if (PitchRate[i] > 40 && PitchRate[i] >= PitchRate[i - 1] && PitchRate[i] > PitchRate[i + 1])
                {
                    if (Kicks.Count == 0 || T[i] - Kicks[Kicks.Count - 1] > 0.2)
                        Kicks.Add(T[i]);
                }
            }
        }

        /// <summary>
        /// (2.55.0) The hips across the swim, cycle by cycle: up-down and sideways (to the left +). In each cycle of the swim (two
        /// strokes, freestyle and backstroke) and each kick under the water, the acceleration in the pool integrated twice, the drift
        /// taken out by what a cycle is: it ends as it starts (its velocity the same at both ends: a bias of the acceleration out) and
        /// does not carry the hips off across the lane (its velocity of mean 0). No filter: no delay, no ringing at the ends. The sensor
        /// sits on the back, SensorLever above the axis of the roll of the pelvis: its arc as the body rolls is taken out (else a roll of
        /// 38° would read as some 12 cm sideways); the movement at the sensor is kept too (what a camera sees of a mark on it). The
        /// values: the mean span of the cycles from the third stroke after the breakout, of the kicks.
        /// </summary>
        private void Hips(double[] upAcc, double[] leftAcc, double[] backUp, double[] backLeft)
        {
            int n = T.Length;
            Heave = Filled(n, double.NaN);
            Sway = Filled(n, double.NaN);
            HeaveAtSensor = Filled(n, double.NaN);
            SwayAtSensor = Filled(n, double.NaN);
            double from = !double.IsNaN(Entry) ? Entry + 0.3 : Motion + 0.5;
            // (2.56.11) To the end of the swim (before: to the end of the log, its strokes standing in the water and getting out of it).
            // (2.56.16) As before 2.56.16 (SwimOn).
            double to = SwimOn;
            if (double.IsNaN(from) || double.IsNaN(to) || to <= from)
                return;

            List<double> kicks = new List<double>();
            for (int k = 0; k + 1 < Kicks.Count; k++)
            {
                double a = Kicks[k], b = Kicks[k + 1], up, left;
                if (a < from || b > to || b - a > 0.8)
                    continue;
                if (Cycle(a, b, upAcc, leftAcc, backUp, backLeft, out up, out left))
                    kicks.Add(up);
            }
            if (kicks.Count >= 2)
                HeaveKicks = kicks.Average();

            double swimFrom = Math.Max(from, !double.IsNaN(SwimStart) ? SwimStart : from);
            List<double> strokes = Strokes.Where(s => s >= swimFrom && s <= to - 0.2).ToList();
            List<double> spansUp = new List<double>(), spansLeft = new List<double>();
            // A cycle: two turns of the roll, or one rise of a breaststroke (PerCycle); the first one out (as the third stroke before).
            int step = PerCycle;
            for (int k = 0; k + step < strokes.Count; k += step)
            {
                double a = strokes[k], b = strokes[k + step], up, left;
                if (b - a > 4)
                    continue;
                if (Cycle(a, b, upAcc, leftAcc, backUp, backLeft, out up, out left) && k >= step)
                {
                    spansUp.Add(up);
                    spansLeft.Add(left);
                }
            }
            if (spansUp.Count >= 2)
            {
                HeaveSwim = spansUp.Average();
                SwaySwim = spansLeft.Average();
            }
            if (!double.IsNaN(HeaveSwim) || !double.IsNaN(HeaveKicks))
                Notes.Add("the hips: the sensor taken " + (SensorLever * 100).ToString("0") + " cm above the axis of the roll of the pelvis");
        }

        /// <summary>
        /// (2.55.0) The path of the hips from the side, from the signal (else the first movement) to the touch: the up of the acceleration
        /// in the pool integrated twice from rest (the swimmer still at the signal), less the arc of the sensor as the pelvis turns (it
        /// sits SensorLever over its axis), its speed made to average 0 over the first seconds of the swim (the hips go neither up nor
        /// down over its cycles) by a straight correction from the signal: the up and down is held by gravity, a tilt of a degree hardly
        /// changes it, and a dive lasts a few seconds, so the path is good to a few centimetres. From the breakout on (over half a
        /// second), the level of the swim with the up and down of each cycle (Heave).
        /// </summary>
        private void Path(double[] upAcc, double[] backUp, double signal, double[][] q)
        {
            int n = T.Length;
            Height = Filled(n, double.NaN);

            // A dive only (its flight and its entry found): from the water the body hardly turns and the push is short, too little
            // for the up and down to stand out of what the sensor drifts (the CI drew a start from the water 0.4 m off).
            if (double.IsNaN(Entry))
                return;

            upAcc = BiasFree(upAcc, q);
            double start = !double.IsNaN(signal) && (double.IsNaN(Motion) || signal <= Motion) ? signal : Motion;
            // (2.56.11) To the end of the attempt (a start of 15 m has no touch), from the breakout or the first regular cycle.
            double swimStart = SwimStart;
            if (double.IsNaN(start) || double.IsNaN(swimStart) || double.IsNaN(End) || swimStart <= start)
                return;

            double w0 = swimStart + 0.5, w1 = Math.Min(swimStart + 3.5, Math.Min(End, SwimOn) - 0.4);
            if (w1 - w0 < 1.0)
                return;

            int i0 = IndexAt(start);
            double[] vz = new double[n];
            for (int i = i0 + 1; i < n; i++)
                vz[i] = vz[i - 1] + 0.5 * (upAcc[i] + upAcc[i - 1]) * (T[i] - T[i - 1]);

            // The mean of the speed over the window of the swim made 0 by a straight line from the start.
            double sum = 0, sumT = 0;
            int count = 0;
            for (int i = i0; i < n && T[i] <= w1; i++)
            {
                if (T[i] < w0)
                    continue;
                sum += vz[i];
                sumT += T[i] - start;
                count++;
            }

            if (count < 10 || sumT <= 0)
                return;

            double slope = sum / sumT;
            double[] h = new double[n];
            for (int i = i0 + 1; i < n; i++)
            {
                double v = vz[i] - slope * (T[i] - start), vp = vz[i - 1] - slope * (T[i - 1] - start);
                h[i] = h[i - 1] + 0.5 * (v + vp) * (T[i] - T[i - 1]);
            }

            // The pelvis, not the sensor: less the arc of the sensor (from where it was at the start).
            if (backUp != null && backUp.Length == n)
            {
                for (int i = i0; i < n; i++)
                    h[i] -= SensorLever * (backUp[i] - backUp[i0]);
            }

            double level = 0;
            count = 0;
            for (int i = i0; i < n && T[i] <= w1; i++)
            {
                if (T[i] < w0)
                    continue;
                level += h[i];
                count++;
            }

            SwimLevel = level / count;
            int iTouch = IndexAt(End);
            for (int i = i0; i <= iTouch && i < n; i++)
            {
                double swim = SwimLevel + (Heave.Length == n && !double.IsNaN(Heave[i]) ? Heave[i] : 0);
                double f = Math.Max(0, Math.Min(1, (T[i] - swimStart) / 0.5));
                Height[i] = (1 - f) * h[i] + f * swim;
            }

            int iBreakout = IndexAt(swimStart);
            int deepest = -1;
            for (int i = i0; i <= iBreakout && i < n; i++)
            {
                if (deepest < 0 || Height[i] < Height[deepest])
                    deepest = i;
            }

            if (deepest >= 0)
            {
                Deepest = Height[deepest];
                DeepestTime = T[deepest];
            }

            // (2.56.11) From the surface of the water (0), the hips at the signal SignalHeight over it.
            SignalHeight = -(SwimLevel + SwimUnderSurface);
            for (int i = 0; i < n; i++)
            {
                if (!double.IsNaN(Height[i]))
                    Height[i] += SignalHeight;
            }

            SwimLevel += SignalHeight;
            if (!double.IsNaN(Deepest))
                Deepest += SignalHeight;
        }

        /// <summary>
        /// (2.55.0) The up of the acceleration less what a bias of the accelerometer puts in it as the body turns. Still on the block
        /// and over whole cycles of the swim (the hips go neither up nor down over them) the up of the acceleration is the bias along
        /// the up of each; the least bias in the sensor that gives both is taken out of each sample along the up of that moment. A dive
        /// turns the body by tens of degrees: as a constant, the part of the bias that changes with it would stay, and grow twice
        /// integrated (a centimetre a second², some 10 cm in the seconds of a dive). As it is when the two are too alike (under 18°) or
        /// not known (no still before, too few strokes).
        /// </summary>
        private double[] BiasFree(double[] upAcc, double[][] q)
        {
            int n = T.Length;
            if (q == null || q.Length != n || double.IsNaN(Rest) || double.IsNaN(SwimStart) || double.IsNaN(SwimOn))
                return upAcc;

            List<double> strokes = Strokes.Where(s => s >= SwimStart + 1.0 && s <= SwimOn - 0.4).ToList();
            if (strokes.Count < 3)
                return upAcc;

            double[] z = { 0, 0, 1.0 };
            double[][] ups = new double[n][];
            for (int i = 0; i < n; i++)
                ups[i] = Rotate(Conjugate(q[i]), z);

            int cycles = (strokes.Count - 1) / PerCycle;
            double[] onBlock, inSwim;
            double still = MeanUp(upAcc, ups, Rest - 0.8, Rest, out onBlock), swim = MeanUp(upAcc, ups, strokes[0], strokes[PerCycle * cycles], out inSwim);
            if (double.IsNaN(still) || double.IsNaN(swim))
                return upAcc;

            // b = α·onBlock + β·inSwim with b·onBlock = still and b·inSwim = swim.
            double rr = Dot(onBlock, onBlock), ss = Dot(inSwim, inSwim), rs = Dot(onBlock, inSwim);
            double det = rr * ss - rs * rs;
            if (det < 0.1 * rr * ss)
                return upAcc;

            double alpha = (still * ss - swim * rs) / det, beta = (swim * rr - still * rs) / det;
            double[] bias = new double[3];
            for (int k = 0; k < 3; k++)
                bias[k] = alpha * onBlock[k] + beta * inSwim[k];

            PathBias = bias;
            double[] r = new double[n];
            for (int i = 0; i < n; i++)
                r[i] = upAcc[i] - Dot(ups[i], bias);
            return r;
        }

        /// <summary>The mean of the up of the acceleration between two times, and the mean of the up in the sensor (NaN: too few samples).</summary>
        private double MeanUp(double[] upAcc, double[][] ups, double from, double to, out double[] up)
        {
            up = new double[3];
            double sum = 0;
            int count = 0;
            for (int i = 0; i < T.Length; i++)
            {
                if (T[i] < from || T[i] > to)
                    continue;

                sum += upAcc[i];
                for (int k = 0; k < 3; k++)
                    up[k] += ups[i][k];
                count++;
            }

            if (count < 20)
                return double.NaN;

            for (int k = 0; k < 3; k++)
                up[k] /= count;
            return sum / count;
        }

        /// <summary>(2.55.0) The height of the hips from the signal at a time (m; NaN out of the path).</summary>
        public double HeightAt(double t)
        {
            return Height.Length == T.Length ? Interp(T, Height, t) : double.NaN;
        }

        /// <summary>
        /// (2.55.0) One cycle (or kick) of the hips: their positions in it written into Heave and Sway (and at the sensor), their spans
        /// (m); false when too short.
        /// </summary>
        private bool Cycle(double a, double b, double[] upAcc, double[] leftAcc, double[] backUp, double[] backLeft, out double spanUp, out double spanLeft)
        {
            spanUp = spanLeft = double.NaN;
            int ia = IndexAt(a), ib = IndexAt(b);
            int m = ib - ia + 1;
            if (m < 10)
                return false;
            double[] t = Slice(T, ia, m);
            double[] up = CyclePosition(t, Slice(upAcc, ia, m)), left = CyclePosition(t, Slice(leftAcc, ia, m));
            double[] bu = Slice(backUp, ia, m), bl = Slice(backLeft, ia, m);
            double mu = Mean(bu, t), ml = Mean(bl, t);
            double loU = double.MaxValue, hiU = double.MinValue, loL = double.MaxValue, hiL = double.MinValue;
            for (int k = 0; k < m; k++)
            {
                double hu = up[k] - SensorLever * (bu[k] - mu), hl = left[k] - SensorLever * (bl[k] - ml);
                HeaveAtSensor[ia + k] = up[k];
                SwayAtSensor[ia + k] = left[k];
                Heave[ia + k] = hu;
                Sway[ia + k] = hl;
                loU = Math.Min(loU, hu);
                hiU = Math.Max(hiU, hu);
                loL = Math.Min(loL, hl);
                hiL = Math.Max(hiL, hl);
            }
            spanUp = hiU - loU;
            spanLeft = hiL - loL;
            return true;
        }

        /// <summary>
        /// (2.55.0) The position over one cycle from its acceleration: integrated, its velocity made the same at both ends (a bias of
        /// the acceleration out) and of mean 0 (no drift across in a cycle), integrated again, its mean out.
        /// </summary>
        public static double[] CyclePosition(double[] t, double[] acc)
        {
            int m = t.Length;
            if (m < 3 || t[m - 1] <= t[0])
                return new double[m];
            double span = t[m - 1] - t[0];
            double[] v = Integrate(acc, t);
            double v0 = v[0], v1 = v[m - 1];
            for (int i = 0; i < m; i++)
                v[i] -= v0 + (v1 - v0) * (t[i] - t[0]) / span;
            double mean = Mean(v, t);
            for (int i = 0; i < m; i++)
                v[i] -= mean;
            double[] p = Integrate(v, t);
            mean = Mean(p, t);
            for (int i = 0; i < m; i++)
                p[i] -= mean;
            return p;
        }

        /// <summary>The mean of a signal over its time (the trapezoids).</summary>
        private static double Mean(double[] y, double[] t)
        {
            double s = 0;
            for (int i = 1; i < y.Length; i++)
                s += 0.5 * (y[i] + y[i - 1]) * (t[i] - t[i - 1]);
            double span = t[t.Length - 1] - t[0];
            return span > 0 ? s / span : 0;
        }

        /// <summary>The sample at a time (the first at or after it, within the recording).</summary>
        private int IndexAt(double time)
        {
            int i = Array.BinarySearch(T, time);
            if (i < 0)
                i = ~i;
            return Math.Max(0, Math.Min(T.Length - 1, i));
        }

        private static double[] Integrate(double[] y, double[] t)
        {
            double[] r = new double[y.Length];
            for (int i = 1; i < y.Length; i++)
                r[i] = r[i - 1] + 0.5 * (y[i] + y[i - 1]) * (t[i] - t[i - 1]);
            return r;
        }

        private static double[] Filled(int n, double value)
        {
            double[] r = new double[n];
            for (int i = 0; i < n; i++)
                r[i] = value;
            return r;
        }

        private static double[] Slice(double[] x, int from, int count)
        {
            double[] r = new double[count];
            Array.Copy(x, from, r, 0, count);
            return r;
        }

        /// <summary>
        /// (2.55.0) The motion of the hips along the lane by a Kalman smoother (forward, then backward: Rauch–Tung–Striebel) with the
        /// state position, speed, a bias of the forward acceleration (what a tilt error or the zero of the accelerometer leaves in it,
        /// changing slowly) and the length from the hips to the head (with where the hips stood at the start). Its input the forward
        /// acceleration; its measurements the head at the distances of the video (±5 cm, the touch ±10 cm). (2.55.7) Without a distance
        /// of the video no speed: no distance is taken for granted (SpeedKnown). Its speed passes through the distances as the sensor
        /// shapes it between them, and its uncertainty is the band of the speed (SpeedSigma).
        /// </summary>
        private void Smooth(IList<KeyValuePair<double, double>> splits, int motion, bool calibrated)
        {
            int n = T.Length;
            int m = n - motion;
            Speed = new double[n];
            Distance = new double[n];
            SpeedSigma = new double[n];
            ForwardBias = new double[n];
            if (m < 2)
                return;

            // The noises (tuned on fictional attempts; the pool will tell the real ones): the forward acceleration, the drift of its
            // bias, the drift of the length to the head.
            const double qa = 0.02, qb = 0.01, qc = 0.002, markSd = 0.05, touchSd = 0.10;
            double biasSd = calibrated ? 0.1 : 0.3;
            const double c0 = 0.8, c0Sd = 0.6;

            // The measurements at their nearest sample: index → (h of p, h of v, h of c, value, variance).
            Dictionary<int, List<double[]>> measured = new Dictionary<int, List<double[]>>();
            Action<double, double, double, double, double, double> add = (t, hp, hv, hc, z, r) =>
            {
                int i = Array.BinarySearch(T, t);
                if (i < 0)
                {
                    i = ~i;
                    if (i > 0 && (i >= n || Math.Abs(T[i - 1] - t) < Math.Abs(T[i] - t)))
                        i--;
                }

                i = Math.Max(motion + 1, Math.Min(n - 1, i));
                List<double[]> list;
                if (!measured.TryGetValue(i, out list))
                {
                    list = new List<double[]>();
                    measured[i] = list;
                }

                list.Add(new[] { hp, hv, hc, z, r });
            };

            List<KeyValuePair<double, double>> ordered = splits == null ? new List<KeyValuePair<double, double>>()
                : splits.Where(s => s.Key > T[motion] && s.Key <= T[n - 1]).OrderBy(s => s.Key).ToList();
            // (2.55.7) One distance of the video is enough (the rest at the first movement is the other end of the line).
            bool video = ordered.Count >= 1;
            SpeedKnown = video;
            KnownTo = video ? ordered[ordered.Count - 1].Key : double.NaN;
            if (!video)
            {
                // (2.55.7) No distance taken for granted: the integration from rest, kept but not shown (SpeedKnown false).
                for (int i = 0; i < n; i++)
                {
                    Speed[i] = i > motion ? Speed[i - 1] + 0.5 * (Forward[i] + Forward[i - 1]) * (T[i] - T[i - 1]) : 0;
                    Distance[i] = i > motion ? Distance[i - 1] + 0.5 * (Speed[i] + Speed[i - 1]) * (T[i] - T[i - 1]) : 0;
                    SpeedSigma[i] = 0;
                }

                SpeedError = double.NaN;
                HeadOffset = double.NaN;
                Notes.Add("no distance of the video: the change of the speed, the path and the roll only (no speed, no distance)");
                return;
            }

            if (video)
            {
                double last = ordered[ordered.Count - 1].Key;
                foreach (KeyValuePair<double, double> s in ordered)
                {
                    bool touch = !double.IsNaN(Touch) && Math.Abs(s.Key - last) < 1e-9 && s.Value > 22;
                    add(s.Key, 1, 0, 1, s.Value, touch ? touchSd * touchSd : markSd * markSd);
                }

                Anchors = ordered;
            }

            // Forward: the state x = (p, v, b, c), its covariance P (4 × 4, by rows).
            double[][] xp = new double[m][], xf = new double[m][], pp = new double[m][], pf = new double[m][];
            double[] steps = new double[m];
            double[] x = { 0, 0, 0, c0 };
            double[] P = new double[16];
            P[0] = 1e-6;
            P[5] = 1e-4;
            P[10] = biasSd * biasSd;
            P[15] = c0Sd * c0Sd;
            for (int k = 0; k < m; k++)
            {
                int i = motion + k;
                if (k > 0)
                {
                    double dt = Math.Max(1e-5, T[i] - T[i - 1]);
                    steps[k] = dt;
                    double a = 0.5 * (Forward[i] + Forward[i - 1]);
                    double[] F = Transition(dt);
                    x = new[] { x[0] + x[1] * dt + (a - x[2]) * dt * dt / 2, x[1] + (a - x[2]) * dt, x[2], x[3] };
                    P = Mul(Mul(F, P), Transpose(F));
                    P[0] += qa * dt * dt * dt / 3;
                    P[1] += qa * dt * dt / 2;
                    P[4] += qa * dt * dt / 2;
                    P[5] += qa * dt;
                    P[10] += qb * dt;
                    P[15] += qc * dt;
                }

                xp[k] = (double[])x.Clone();
                pp[k] = (double[])P.Clone();
                List<double[]> here;
                if (measured.TryGetValue(i, out here))
                {
                    foreach (double[] z in here)
                    {
                        double[] h = { z[0], z[1], 0, z[2] };
                        double[] ph = new double[4];
                        for (int r = 0; r < 4; r++)
                            ph[r] = P[4 * r] * h[0] + P[4 * r + 1] * h[1] + P[4 * r + 3] * h[3];
                        double s = h[0] * ph[0] + h[1] * ph[1] + h[3] * ph[3] + z[4];
                        double innovation = z[3] - (h[0] * x[0] + h[1] * x[1] + h[3] * x[3]);
                        double[] gain = new double[4];
                        for (int r = 0; r < 4; r++)
                        {
                            gain[r] = ph[r] / s;
                            x[r] += gain[r] * innovation;
                        }

                        double[] next = new double[16];
                        for (int r = 0; r < 4; r++)
                        {
                            for (int c = 0; c < 4; c++)
                                next[4 * r + c] = P[4 * r + c] - gain[r] * ph[c];
                        }

                        P = Symmetric(next);
                    }
                }

                xf[k] = (double[])x.Clone();
                pf[k] = (double[])P.Clone();
            }

            // Backward.
            double[] xs = xf[m - 1], ps = pf[m - 1];
            Store(motion + m - 1, xs, ps);
            HeadOffset = xs[3];
            for (int k = m - 2; k >= 0; k--)
            {
                double[] F = Transition(steps[k + 1]);
                double[] inv = Inverse(pp[k + 1]);
                if (inv == null)
                {
                    xs = xf[k];
                    ps = pf[k];
                }
                else
                {
                    double[] C = Mul(Mul(pf[k], Transpose(F)), inv);
                    double[] dx = new double[4];
                    for (int r = 0; r < 4; r++)
                        dx[r] = xs[r] - xp[k + 1][r];
                    double[] nx = new double[4];
                    for (int r = 0; r < 4; r++)
                    {
                        nx[r] = xf[k][r];
                        for (int c = 0; c < 4; c++)
                            nx[r] += C[4 * r + c] * dx[c];
                    }

                    double[] dp = new double[16];
                    for (int r = 0; r < 16; r++)
                        dp[r] = ps[r] - pp[k + 1][r];
                    double[] np = Mul(Mul(C, dp), Transpose(C));
                    for (int r = 0; r < 16; r++)
                        np[r] += pf[k][r];
                    xs = nx;
                    ps = Symmetric(np);
                }

                Store(motion + k, xs, ps);
                if (k == 0)
                    HeadOffset = xs[3];
            }

            // Still before the first movement; after the end the last state.
            for (int i = 0; i < motion; i++)
            {
                Speed[i] = 0;
                Distance[i] = 0;
                SpeedSigma[i] = 0;
            }

            // The typical band: the median of the uncertainty from the entry (or the push) to the touch.
            // (2.56.11) To the end of the attempt, no later than the last distance of the video (beyond it the speed is not known).
            double from = !double.IsNaN(Entry) ? Entry : Motion + 0.4, to = !double.IsNaN(Touch) ? Touch : Math.Min(!double.IsNaN(End) ? End : T[n - 1], KnownTo);
            List<double> band = new List<double>();
            for (int i = motion; i < n; i++)
            {
                if (T[i] >= from && T[i] <= to)
                    band.Add(SpeedSigma[i]);
            }

            band.Sort();
            SpeedError = band.Count > 0 ? band[band.Count / 2] : double.NaN;
        }

        /// <summary>
        /// (2.56.22) The speed shown (see RawSpeed): from the first movement on, the smoother's speed through DisplayCut both ways and kept
        /// at 0 or over; then each part from the first movement to a click and from a click to the next keeps the distance the smoother
        /// gave it: its speeds times 1 + c·w, w a bump 0 at its two ends (no step at a click), c from the distance (a few tenths of a percent;
        /// more where the floor at 0 added some). The distance again from the speed to the last click (equal at each click); after the last
        /// click as it was (no distance to keep there). Without a distance of the video nothing changes (its speed is not shown).
        /// </summary>
        private void ForDisplay(int motion)
        {
            int n = T.Length;
            RawSpeed = (double[])Speed.Clone();
            if (!SpeedKnown || n - motion < 8 || Distance.Length != n)
                return;

            double[] shown = LowPass(T, Speed, motion, DisplayCut);
            for (int i = motion; i < n; i++)
                shown[i] = Math.Max(0, shown[i]);

            // The clicks at their nearest sample (as the smoother took them).
            List<int> cuts = new List<int> { motion };
            foreach (KeyValuePair<double, double> s in Anchors)
            {
                int i = Array.BinarySearch(T, s.Key);
                if (i < 0)
                {
                    i = ~i;
                    if (i > 0 && (i >= n || Math.Abs(T[i - 1] - s.Key) < Math.Abs(T[i] - s.Key)))
                        i--;
                }

                i = Math.Max(motion + 1, Math.Min(n - 1, i));
                if (i > cuts[cuts.Count - 1])
                    cuts.Add(i);
            }

            for (int k = 0; k + 1 < cuts.Count; k++)
            {
                int p = cuts[k], q = cuts[k + 1];
                if (q - p < 3)
                    continue;

                double want = Distance[q] - Distance[p], have = 0, weighted = 0, span = T[q] - T[p];
                for (int i = p + 1; i <= q; i++)
                {
                    double dt = T[i] - T[i - 1];
                    double w0 = Bump(T[i - 1] - T[p], span), w1 = Bump(T[i] - T[p], span);
                    have += 0.5 * (shown[i] + shown[i - 1]) * dt;
                    weighted += 0.5 * (shown[i] * w1 + shown[i - 1] * w0) * dt;
                }

                double c = weighted > 1e-9 ? (want - have) / weighted : 0;
                // Never so far that a speed would turn under 0 (a part of almost no movement).
                c = Math.Max(-0.9, c);
                for (int i = p + 1; i < q; i++)
                    shown[i] *= 1 + c * Bump(T[i] - T[p], span);
            }

            for (int i = motion; i < n; i++)
                Speed[i] = shown[i];
            int last = cuts[cuts.Count - 1];
            for (int i = motion + 1; i <= last; i++)
                Distance[i] = Distance[i - 1] + 0.5 * (Speed[i] + Speed[i - 1]) * (T[i] - T[i - 1]);
        }

        /// <summary>(2.56.22) sin² of the place in a span: 0 at its two ends, 1 in its middle.</summary>
        private static double Bump(double at, double span)
        {
            if (span <= 0)
                return 0;
            double s = Math.Sin(Math.PI * Math.Max(0, Math.Min(1, at / span)));
            return s * s;
        }

        /// <summary>
        /// (2.56.22) A copy of y with the samples from `from` on through a 4th order Butterworth low-pass of `cut` Hz, both ways (no lag):
        /// two sections of the bilinear transform with the frequency prewarped (as scipy.signal.butter and filtfilt, its 15 samples mirrored
        /// at each end, each section started where a constant would leave it). The rate from the median step. Fewer than 8 samples: as they are.
        /// </summary>
        public static double[] LowPass(double[] t, double[] y, int from, double cut)
        {
            double[] r = (double[])y.Clone();
            int n = y.Length - Math.Max(0, from);
            if (from < 0 || n < 8 || t.Length != y.Length)
                return r;

            double[] steps = new double[n - 1];
            for (int i = 0; i < n - 1; i++)
                steps[i] = t[from + i + 1] - t[from + i];
            Array.Sort(steps);
            double dtm = steps[steps.Length / 2];
            if (dtm <= 0)
                return r;
            double fs = 1 / dtm;
            if (cut >= 0.45 * fs)
                return r;

            int pad = Math.Min(15, n - 1);
            double[] x = new double[n + 2 * pad];
            for (int i = 0; i < pad; i++)
                x[i] = 2 * y[from] - y[from + pad - i];
            for (int i = 0; i < n; i++)
                x[pad + i] = y[from + i];
            for (int i = 0; i < pad; i++)
                x[pad + n + i] = 2 * y[from + n - 1] - y[from + n - 2 - i];

            double[][] sections = new double[2][];
            double[] qs = { 0.54119610014619701, 1.3065629648763764 };
            double w = 2 * Math.PI * cut / fs, cw = Math.Cos(w), sw = Math.Sin(w);
            for (int k = 0; k < 2; k++)
            {
                double al = sw / (2 * qs[k]), a0 = 1 + al;
                sections[k] = new[] { (1 - cw) / 2 / a0, (1 - cw) / a0, (1 - cw) / 2 / a0, -2 * cw / a0, (1 - al) / a0 };
            }

            Filter(x, sections);
            Array.Reverse(x);
            Filter(x, sections);
            Array.Reverse(x);
            for (int i = 0; i < n; i++)
                r[from + i] = x[pad + i];
            return r;
        }

        /// <summary>(2.56.22) The sections one after the other in place (transposed direct form II), each started at the steady state of its first value.</summary>
        private static void Filter(double[] x, double[][] sections)
        {
            foreach (double[] s in sections)
            {
                double b0 = s[0], b1 = s[1], b2 = s[2], a1 = s[3], a2 = s[4];
                double z2 = (b2 - a2) * x[0], z1 = (b1 - a1) * x[0] + z2;
                for (int i = 0; i < x.Length; i++)
                {
                    double xi = x[i], yi = b0 * xi + z1;
                    z1 = b1 * xi - a1 * yi + z2;
                    z2 = b2 * xi - a2 * yi;
                    x[i] = yi;
                }
            }
        }

        private void Store(int i, double[] x, double[] p)
        {
            Distance[i] = x[0];
            Speed[i] = x[1];
            SpeedSigma[i] = Math.Sqrt(Math.Max(0, p[5]));
            ForwardBias[i] = x[2];
        }

        /// <summary>The transition of the state over dt: p += v dt − b dt²/2, v −= b dt (the acceleration itself is the input).</summary>
        private static double[] Transition(double dt)
        {
            return new double[] { 1, dt, -dt * dt / 2, 0, 0, 1, -dt, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
        }

        private static double[] Mul(double[] a, double[] b)
        {
            double[] r = new double[16];
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++)
                {
                    double s = 0;
                    for (int k = 0; k < 4; k++)
                        s += a[4 * i + k] * b[4 * k + j];
                    r[4 * i + j] = s;
                }
            }

            return r;
        }

        private static double[] Transpose(double[] a)
        {
            double[] r = new double[16];
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++)
                    r[4 * i + j] = a[4 * j + i];
            }

            return r;
        }

        private static double[] Symmetric(double[] a)
        {
            double[] r = new double[16];
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++)
                    r[4 * i + j] = 0.5 * (a[4 * i + j] + a[4 * j + i]);
            }

            return r;
        }

        /// <summary>The inverse of a 4 × 4 matrix (Gauss–Jordan with partial pivoting), null when singular.</summary>
        private static double[] Inverse(double[] a)
        {
            double[] m = (double[])a.Clone();
            double[] r = new double[16];
            for (int i = 0; i < 4; i++)
                r[5 * i] = 1;

            for (int c = 0; c < 4; c++)
            {
                int pivot = c;
                for (int i = c + 1; i < 4; i++)
                {
                    if (Math.Abs(m[4 * i + c]) > Math.Abs(m[4 * pivot + c]))
                        pivot = i;
                }

                if (Math.Abs(m[4 * pivot + c]) < 1e-300)
                    return null;

                if (pivot != c)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        double t = m[4 * c + j];
                        m[4 * c + j] = m[4 * pivot + j];
                        m[4 * pivot + j] = t;
                        t = r[4 * c + j];
                        r[4 * c + j] = r[4 * pivot + j];
                        r[4 * pivot + j] = t;
                    }
                }

                double d = m[4 * c + c];
                for (int j = 0; j < 4; j++)
                {
                    m[4 * c + j] /= d;
                    r[4 * c + j] /= d;
                }

                for (int i = 0; i < 4; i++)
                {
                    if (i == c)
                        continue;
                    double f = m[4 * i + c];
                    if (f == 0)
                        continue;
                    for (int j = 0; j < 4; j++)
                    {
                        m[4 * i + j] -= f * m[4 * c + j];
                        r[4 * i + j] -= f * r[4 * c + j];
                    }
                }
            }

            return r;
        }

        /// <summary>
        /// (2.55.0) Samples at the end of the range of the sensor, counted on each axis: a clipped signal stays on the same largest
        /// value (the last code of the converter), so three samples or more exactly at the largest absolute value of an axis, when it
        /// is large (beyond 2 g, 300 °/s). A smooth peak does not repeat its value.
        /// </summary>
        public static int Clipped(float[] data, int count, double atLeast)
        {
            int total = 0;
            for (int k = 0; k < 3; k++)
            {
                double max = 0;
                for (int i = 0; i < count; i++)
                    max = Math.Max(max, Math.Abs(data[3 * i + k]));
                if (max < atLeast)
                    continue;

                int pinned = 0;
                for (int i = 0; i < count; i++)
                {
                    if (Math.Abs(data[3 * i + k]) >= max * (1 - 1e-6))
                        pinned++;
                }

                if (pinned >= 3)
                    total += pinned;
            }

            return total;
        }

        private void Values()
        {
            int n = T.Length;
            // (2.56.11) To the end of the swim (before: the end of the log, standing in the water and getting out of it included); the
            // speed no later than the last distance of the video when the attempt has no touch (beyond it it is not known).
            double end = !double.IsNaN(SwimTo) ? SwimTo : (!double.IsNaN(Touch) ? Touch : T[n - 1]);
            // (2.56.16) The speed of the swim as before: to the end of the swim, no later than a little after the last distance clicked
            // (the strokes, the rate and the roll to the last distance: end).
            double swimOn = !double.IsNaN(SwimOn) ? SwimOn : end;
            double speedTo = swimOn;
            double farthest = Anchors.Count > 0 ? Anchors.Max(s => s.Value) : 0;
            double cleanFrom;
            if (Anchors.Count >= 3 && (!double.IsNaN(Touch) || farthest >= 20))
            {
                KeyValuePair<double, double> k15 = Anchors.FirstOrDefault(s => Math.Abs(s.Value - 15) < 0.01);
                cleanFrom = k15.Key > 0 ? k15.Key : Anchors[Anchors.Count / 2].Key;
            }
            else
            {
                // A start of 15 m (its clicks to 15 m, no touch): the swim from a second after the breakout to its end.
                double start = !double.IsNaN(SwimStart) ? SwimStart : Motion;
                cleanFrom = Anchors.Count > 0 ? start + 1.0 : start + 0.6 * (end - start);
                if (SpeedKnown && double.IsNaN(Touch) && !double.IsNaN(KnownTo))
                    speedTo = Math.Min(swimOn, KnownTo + 0.3);
            }

            CleanFrom = cleanFrom;
            SpeedTo = speedTo;
            List<double> v = new List<double>();
            for (int i = 0; i < n; i++)
            {
                if (SpeedKnown && T[i] >= cleanFrom && T[i] <= speedTo)
                    v.Add(Speed[i]);
            }
            if (v.Count > 10)
            {
                double mean = v.Average();
                double sd = Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / v.Count);
                SpeedVariation = mean > 0 ? sd / mean * 100 : double.NaN;
            }

            // (2.56.18) With fewer than three strokes in the clean swim, the ones right after it (RateStrokes): a value always.
            // (2.56.19) From the swim only: without its start none (15.12.2026, a butterfly with no first cycle: its strokes «–», its rate 35
            // and its cycle 2.88 m from a top of the body under the water).
            List<double> inClean = !double.IsNaN(SwimStart) ? RateStrokes(Strokes, SwimStart, cleanFrom, end, swimOn) : new List<double>();
            if (inClean.Count >= 2)
            {
                // Two strokes a cycle (freestyle, backstroke), one (breaststroke, butterfly: PerCycle).
                double span = inClean[inClean.Count - 1] - inClean[0];
                StrokeRate = span > 0 ? (inClean.Count - 1) / (double)PerCycle / span * 60 : double.NaN;
                if (v.Count > 10 && StrokeRate > 0)
                    CycleLength = v.Average() / (StrokeRate / 60);
            }

            // The roll at the turns of the roll (freestyle, backstroke; a breaststroke hardly rolls: none).
            List<double> left = new List<double>(), right = new List<double>();
            foreach (double t in Strokes.Where(s => PerCycle == 2 && s >= cleanFrom - 2 && s <= end))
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
            int top = -1;
            for (int i = 0; i < n; i++)
            {
                if (T[i] <= speedTo && Speed[i] > max)
                {
                    max = Speed[i];
                    top = i;
                }
            }
            MaxSpeed = SpeedKnown ? max : double.NaN;

            // (2.56.22) The mean from the first movement and the lowest after the highest, both to the end of the speed shown (no later than
            // the last click).
            if (SpeedKnown && top >= 0)
            {
                double shownTo = !double.IsNaN(KnownTo) ? Math.Min(speedTo, KnownTo) : speedTo;
                ShownTo = shownTo;
                MaxSpeedTime = T[top];
                double sum = 0, span = 0, low = double.MaxValue;
                int lowAt = -1;
                for (int i = 1; i < n; i++)
                {
                    if (T[i - 1] >= Motion && T[i] <= shownTo)
                    {
                        double dt = T[i] - T[i - 1];
                        sum += 0.5 * (Speed[i] + Speed[i - 1]) * dt;
                        span += dt;
                    }

                    if (i > top && T[i] <= shownTo && Speed[i] < low)
                    {
                        low = Speed[i];
                        lowAt = i;
                    }
                }

                MeanSpeed = span > 0 ? sum / span : double.NaN;
                if (lowAt >= 0)
                {
                    MinSpeed = low;
                    MinSpeedTime = T[lowAt];
                }
            }

            FindPhases();
        }

        #region The phases (2.56.23)
        /// <summary>
        /// (2.56.23) A phase of the attempt and its speed: what it is (Kind: block, flight, push, glide, kick, pulldown, recovery, legs,
        /// arms, swim), its number (a kick, a cycle of a breaststroke; 0 the others), from when to when (sensor time), its mean, its speed
        /// at its end and its highest (m/s, the speed shown). A kick: the speed it gained in its downkick and in its upkick (m/s).
        /// </summary>
        public sealed class Phase
        {
            public string Kind = "";
            public int Number;
            public double From = double.NaN, To = double.NaN, Mean = double.NaN, End = double.NaN, Max = double.NaN;
            public double DownGain = double.NaN, UpGain = double.NaN;

            /// <summary>Its name in the language of the analysis.</summary>
            public string Name
            {
                get
                {
                    switch (Kind)
                    {
                        case "block": return SwimLang.T("Βατήρας");
                        case "flight": return SwimLang.T("Πτήση");
                        case "push": return SwimLang.T("Ώθηση");
                        case "glide": return SwimLang.T("Γλίστρημα");
                        case "kick": return SwimLang.T("Δελφινισμός") + " " + Number;
                        case "pulldown": return SwimLang.T("Χεριά κάτω από το νερό");
                        case "recovery": return SwimLang.T("Επαναφορά");
                        case "legs": return SwimLang.T("Ποδιά") + " " + Number;
                        case "arms": return SwimLang.T("Χεριά") + " " + Number;
                        case "swim": return SwimLang.T("Κολύμβηση");
                        default: return Kind;
                    }
                }
            }
        }

        /// <summary>
        /// (2.56.23) The phases, one after the other from the first movement to the end of the speed shown (empty without the speed: no
        /// distance of the video). A dive: the block (to the feet off it), the flight (to the entry); else the push (to the feet off the
        /// wall, else to the highest speed of the push). Then a freestyle, a butterfly, a backstroke: the glide, each kick, the swim from
        /// the breakout; a breaststroke: the glide, its arms under the water (its pull-down), the glide with the arms at the thighs, the
        /// recovery (the fast slowing to the low before the kick), then each cycle its legs and its arms.
        /// KickRate: the kicks a second (Hz, the median of their cycles); KickRatio: the speed the upkicks gained over the speed the
        /// downkicks gained (the downkick: the half of the kick, by the turn of the pitch, that gains more over the attempt).
        /// </summary>
        public List<Phase> Phases = new List<Phase>();
        public double KickRate = double.NaN;
        public double KickRatio = double.NaN;

        private void FindPhases()
        {
            Phases = new List<Phase>();
            KickRate = double.NaN;
            KickRatio = double.NaN;
            int n = T.Length;
            double end = ShownTo;
            if (!SpeedKnown || n < 10 || Speed.Length != n || double.IsNaN(Motion) || double.IsNaN(end) || end <= Motion + 0.3)
                return;

            double u0;
            bool dive = !double.IsNaN(Release) && !double.IsNaN(Entry) && Entry > Release && Release > Motion;
            if (dive)
            {
                AddPhase("block", 0, Motion, Release);
                AddPhase("flight", 0, Release, Entry);
                u0 = Entry;
            }
            else
            {
                u0 = !double.IsNaN(Release) && Release > Motion + 0.05 ? Release : TopOf(Motion, Math.Min(end, Motion + 1.2));
                AddPhase("push", 0, Motion, u0);
            }

            if (u0 >= end - 0.1)
                return;

            if (Style == "br")
            {
                BreaststrokePhases(u0, end);
                return;
            }

            double u1 = !double.IsNaN(Breakout) && Breakout > u0 ? Breakout : (!double.IsNaN(SwimStart) && SwimStart > u0 ? SwimStart : end);
            u1 = Math.Min(u1, end);
            KickPhases(u0, u1);
            if (end - u1 > 0.3)
                AddPhase("swim", 0, u1, end);
        }

        /// <summary>
        /// (2.56.23) The kicks under the water from the wave of the speed: a kick from a low of the speed to the next (lows deep enough
        /// for the wave: 0.06 m/s and a third of the typical one), one a period of the wave (its autocorrelation, 0.25–0.9 s) back from
        /// the breakout; the glide before the first. Fewer than two that way: the kicks of the pitch. A kick of the speed is at the top of
        /// its wave (Kicks: one each; the count everywhere).
        /// </summary>
        private void KickPhases(double u0, double u1)
        {
            double period = KickPeriod(u0 + 0.3, u1);
            List<int> lows = double.IsNaN(period) ? new List<int>() : Lows(u0 + 0.15, u1 - 0.05);
            List<int> chain = new List<int>();
            if (lows.Count > 0)
            {
                chain.Add(lows[lows.Count - 1]);
                for (int k = lows.Count - 2; k >= 0; k--)
                {
                    double gap = T[chain[0]] - T[lows[k]];
                    if (gap < 0.55 * period)
                        continue;
                    if (gap > 1.6 * period)
                        break;
                    chain.Insert(0, lows[k]);
                }
            }

            List<double[]> cycles = new List<double[]>();
            for (int k = 0; k + 1 < chain.Count; k++)
                cycles.Add(new[] { T[chain[k]], T[chain[k + 1]] });
            if (chain.Count > 0 && u1 - T[chain[chain.Count - 1]] >= 0.5 * period)
                cycles.Add(new[] { T[chain[chain.Count - 1]], u1 });

            bool fromSpeed = cycles.Count >= 2;
            if (!fromSpeed)
            {
                cycles.Clear();
                List<double> pitch = Kicks.Where(k => k >= u0 && k <= u1).ToList();
                for (int k = 0; k + 1 < pitch.Count; k++)
                {
                    if (pitch[k + 1] - pitch[k] <= 0.8)
                        cycles.Add(new[] { pitch[k], pitch[k + 1] });
                }
            }

            AddPhase("glide", 0, u0, cycles.Count > 0 ? cycles[0][0] : u1);
            if (cycles.Count == 0)
                return;

            // The two halves of each kick by the turn of the pitch: the speed each gained.
            double gainPos = 0, gainNeg = 0;
            List<double[]> gains = new List<double[]>();
            foreach (double[] c in cycles)
            {
                double pos = 0, neg = 0;
                for (int i = IndexAt(c[0]) + 1; i < T.Length && T[i] <= c[1]; i++)
                {
                    double dv = Speed[i] - Speed[i - 1];
                    if (dv <= 0)
                        continue;
                    if (PitchRate.Length == T.Length && PitchRate[i] > 0)
                        pos += dv;
                    else
                        neg += dv;
                }

                gains.Add(new[] { pos, neg });
                gainPos += pos;
                gainNeg += neg;
            }

            bool downPositive = gainPos >= gainNeg;
            List<double> spans = new List<double>();
            List<double> tops = new List<double>();
            for (int k = 0; k < cycles.Count; k++)
            {
                Phase p = AddPhase("kick", k + 1, cycles[k][0], cycles[k][1]);
                if (p != null)
                {
                    p.DownGain = downPositive ? gains[k][0] : gains[k][1];
                    p.UpGain = downPositive ? gains[k][1] : gains[k][0];
                }

                spans.Add(cycles[k][1] - cycles[k][0]);
                tops.Add(TopOf(cycles[k][0], cycles[k][1]));
            }

            spans.Sort();
            KickRate = spans.Count > 0 && spans[spans.Count / 2] > 0 ? 1 / spans[spans.Count / 2] : double.NaN;
            double down = Math.Max(gainPos, gainNeg), up = Math.Min(gainPos, gainNeg);
            KickRatio = down > 0 ? up / down : double.NaN;
            if (fromSpeed)
                Kicks = tops;
        }

        /// <summary>(2.56.23) The period of the wave of the speed from `a` to `b` (s): the first top of its autocorrelation over 0.15 from 0.25 to 0.9 s; NaN: none.</summary>
        private double KickPeriod(double a, double b)
        {
            int i0 = IndexAt(a), i1 = IndexAt(b);
            int m = i1 - i0;
            if (m < 40)
                return double.NaN;

            double mean = 0;
            for (int i = i0; i < i1; i++)
                mean += Speed[i];
            mean /= m;
            double dt = (T[i1 - 1] - T[i0]) / Math.Max(1, m - 1);
            if (dt <= 0)
                return double.NaN;

            int lo = Math.Max(1, (int)(0.25 / dt)), hi = Math.Min(m - 2, (int)(0.9 / dt) + 1);
            if (hi <= lo + 1)
                return double.NaN;

            double zero = 0;
            for (int i = i0; i < i1; i++)
                zero += (Speed[i] - mean) * (Speed[i] - mean);
            if (zero <= 0)
                return double.NaN;

            double[] ac = new double[hi + 2];
            for (int lag = lo - 1; lag <= hi + 1 && lag < m; lag++)
            {
                double s = 0;
                for (int i = i0; i + lag < i1; i++)
                    s += (Speed[i] - mean) * (Speed[i + lag] - mean);
                ac[lag] = s / zero;
            }

            for (int lag = lo; lag <= hi && lag + 1 < ac.Length; lag++)
            {
                if (ac[lag] > 0.15 && ac[lag] >= ac[lag - 1] && ac[lag] > ac[lag + 1])
                    return lag * dt;
            }

            return double.NaN;
        }

        /// <summary>(2.56.23) The lows of the speed from `a` to `b` deep enough for a kick: under the highest within 0.35 s on both sides by 0.06 m/s and a third of the typical depth.</summary>
        private List<int> Lows(double a, double b)
        {
            List<int> found = new List<int>();
            List<double> depths = new List<double>();
            for (int i = Math.Max(1, IndexAt(a)); i < T.Length - 1 && T[i] < b; i++)
            {
                if (!(Speed[i] <= Speed[i - 1] && Speed[i] < Speed[i + 1]))
                    continue;

                double left = Speed[i], right = Speed[i];
                for (int k = i - 1; k >= 0 && T[k] >= T[i] - 0.35; k--)
                    left = Math.Max(left, Speed[k]);
                for (int k = i + 1; k < T.Length && T[k] <= T[i] + 0.35; k++)
                    right = Math.Max(right, Speed[k]);
                double depth = Math.Min(left, right) - Speed[i];
                if (depth >= 0.06)
                {
                    found.Add(i);
                    depths.Add(depth);
                }
            }

            if (depths.Count == 0)
                return found;

            List<double> sorted = depths.OrderBy(d => d).ToList();
            double typical = sorted[sorted.Count / 2];
            return found.Where((i, k) => depths[k] >= 0.35 * typical).ToList();
        }

        /// <summary>
        /// (2.56.23) The phases of a breaststroke after the push or the entry: its strokes are its kicks (the jolt of the legs), the first of
        /// them its arms under the water (the pull-down). Each kick from the low before it; its legs to the low before the rise of its arms,
        /// its arms from there to the next kick (or to the end).
        /// </summary>
        private void BreaststrokePhases(double u0, double end)
        {
            List<double> marks = Strokes.Where(s => s > u0 + 0.5 && s <= end).ToList();
            if (marks.Count == 0)
            {
                AddPhase("glide", 0, u0, end);
                return;
            }

            double pull = marks[0];
            double pullFrom = LowOf(Math.Max(u0, pull - 0.6), Math.Min(end, pull + 0.05));
            double pullTo = TopOf(Math.Max(pullFrom, pull - 0.1), Math.Min(end, pull + 0.6));
            AddPhase("glide", 0, u0, pullFrom);
            AddPhase("pulldown", 0, pullFrom, pullTo);
            if (marks.Count < 2)
            {
                AddPhase("glide", 0, pullTo, end);
                return;
            }

            List<double> starts = new List<double>();
            double last = pullTo;
            for (int j = 1; j < marks.Count; j++)
            {
                double s = LowOf(Math.Max(last, marks[j] - 0.6), Math.Min(end, marks[j] + 0.05));
                if (s <= last + 0.05)
                    continue;
                starts.Add(s);
                last = s;
            }

            if (starts.Count == 0)
            {
                AddPhase("glide", 0, pullTo, end);
                return;
            }

            double recovery = RecoveryFrom(pullTo, starts[0]);
            AddPhase("glide", 0, pullTo, recovery);
            AddPhase("recovery", 0, recovery, starts[0]);
            for (int j = 0; j < starts.Count; j++)
            {
                double from = starts[j], to = j + 1 < starts.Count ? starts[j + 1] : end;
                if (to - from < 0.1)
                    continue;

                double kickTop = TopOf(from, Math.Min(to, from + 0.7));
                double armsFrom = double.NaN;
                if (to - 0.1 - (kickTop + 0.3) >= 0.15)
                {
                    double bump = TopOf(kickTop + 0.3, to - 0.1);
                    armsFrom = LastLowBefore(kickTop, bump);
                }

                if (double.IsNaN(armsFrom) || armsFrom <= from + 0.1 || armsFrom >= to - 0.05)
                {
                    AddPhase("legs", j + 1, from, to);
                    continue;
                }

                AddPhase("legs", j + 1, from, armsFrom);
                AddPhase("arms", j + 1, armsFrom, to);
            }
        }

        /// <summary>
        /// (2.56.23) The recovery before a kick of a breaststroke: back from the low past its round bottom (within 2 cm/s, 0.15 s at most),
        /// then back while the speed falls faster than 0.8 m/s²; none under 0.1 s.
        /// </summary>
        private double RecoveryFrom(double a, double low)
        {
            int i0 = IndexAt(a), il = IndexAt(low), i = il;
            while (i - 1 > i0 && T[i - 1] >= T[il] - 0.15 && Speed[i - 1] - Speed[il] < 0.02)
                i--;
            while (i - 1 > i0 && (Speed[i] - Speed[i - 1]) / Math.Max(1e-6, T[i] - T[i - 1]) < -0.8)
                i--;
            return low - T[i] < 0.1 ? low : T[i];
        }

        /// <summary>(2.56.23) The last low of the speed before `b` back to `a` (else the lowest between them).</summary>
        private double LastLowBefore(double a, double b)
        {
            int i0 = IndexAt(a);
            for (int i = IndexAt(b) - 1; i > i0 && i + 1 < T.Length; i--)
            {
                if (Speed[i] <= Speed[i - 1] && Speed[i] <= Speed[i + 1])
                    return T[i];
            }

            return LowOf(a, b);
        }

        private double TopOf(double a, double b)
        {
            int i0 = IndexAt(a), i1 = IndexAt(b), best = i0;
            for (int i = i0; i <= i1 && i < T.Length; i++)
            {
                if (Speed[i] > Speed[best])
                    best = i;
            }

            return T[best];
        }

        private double LowOf(double a, double b)
        {
            int i0 = IndexAt(a), i1 = IndexAt(b), best = i0;
            for (int i = i0; i <= i1 && i < T.Length; i++)
            {
                if (Speed[i] < Speed[best])
                    best = i;
            }

            return T[best];
        }

        /// <summary>
        /// (2.56.23) The four parts of the attempt as a coach reads them: the start (the block and the flight, or the push), the glide (the
        /// first after it), under the water (the kicks; a breaststroke its arms under the water, its glide, its recovery and its first kick),
        /// the swim (a breaststroke from its first arms). Each from its first phase to its last, its mean over their time.
        /// </summary>
        public sealed class Part
        {
            public string Kind = "";
            public double From = double.NaN, To = double.NaN, Mean = double.NaN;

            public string Name
            {
                get
                {
                    switch (Kind)
                    {
                        case "start": return SwimLang.T("Εκκίνηση");
                        case "glide": return SwimLang.T("Γλίστρημα");
                        case "under": return SwimLang.T("Υποβρύχια");
                        case "swim": return SwimLang.T("Κολύμβηση");
                        default: return Kind;
                    }
                }
            }
        }

        public List<Part> Parts()
        {
            List<Part> parts = new List<Part>();
            bool glided = false, swimming = false;
            Dictionary<Part, double> weight = new Dictionary<Part, double>();
            foreach (Phase p in Phases)
            {
                string kind;
                if (p.Kind == "block" || p.Kind == "flight" || p.Kind == "push")
                    kind = "start";
                else if (p.Kind == "glide" && !glided && !swimming && parts.All(x => x.Kind == "start"))
                    kind = "glide";
                else if (p.Kind == "swim" || (p.Kind == "arms" && p.Number >= 1) || (p.Kind == "legs" && p.Number >= 2) || swimming)
                    kind = "swim";
                else
                    kind = "under";

                if (kind == "glide")
                    glided = true;
                if (kind == "swim")
                    swimming = true;

                Part last = parts.Count > 0 ? parts[parts.Count - 1] : null;
                if (last == null || last.Kind != kind)
                {
                    last = new Part { Kind = kind, From = p.From, To = p.To, Mean = 0 };
                    parts.Add(last);
                    weight[last] = 0;
                }

                double span = Math.Max(0, p.To - p.From);
                last.To = p.To;
                if (!double.IsNaN(p.Mean))
                {
                    last.Mean += p.Mean * span;
                    weight[last] += span;
                }
            }

            foreach (Part p in parts)
                p.Mean = weight[p] > 0 ? p.Mean / weight[p] : double.NaN;
            return parts;
        }

        /// <summary>(2.56.23) When the head was at `metres` (sensor time): the hips' distance and the length to the head; the first movement before its start; NaN when it never got there.</summary>
        public double TimeAtHead(double metres, double head)
        {
            if (T.Length == 0 || Distance.Length != T.Length || double.IsNaN(Motion))
                return double.NaN;

            int i0 = IndexAt(Motion);
            if (Distance[i0] + head >= metres)
                return Motion;
            for (int i = i0 + 1; i < T.Length; i++)
            {
                double h0 = Distance[i - 1] + head, h1 = Distance[i] + head;
                if (h1 >= metres && h0 < metres)
                    return T[i - 1] + (metres - h0) / Math.Max(1e-9, h1 - h0) * (T[i] - T[i - 1]);
            }

            return double.NaN;
        }

        /// <summary>
        /// (2.56.23) What this attempt gained (−) or lost (+) against another in each of its parts (s): how far the gap between them, at
        /// the same distance of the head, opened or closed across the part (their times from their own zero: the signal, else the first
        /// movement; the gap 0 there). Their sum is the difference at the end of the last part (its last click). NaN where the other never
        /// got that far.
        /// </summary>
        public List<KeyValuePair<Part, double>> GainsOver(double zero, double head, SwimImuAnalysis other, double otherZero, double otherHead)
        {
            List<KeyValuePair<Part, double>> gains = new List<KeyValuePair<Part, double>>();
            if (other == null || !other.SpeedKnown || !SpeedKnown)
                return gains;

            double before = 0;
            foreach (Part p in Parts())
            {
                double metres = Interp(T, Distance, p.To) + head;
                double mine = p.To - zero, theirs = other.TimeAtHead(metres, otherHead) - otherZero;
                double gap = mine - theirs;
                gains.Add(new KeyValuePair<Part, double>(p, double.IsNaN(gap) ? double.NaN : gap - before));
                if (!double.IsNaN(gap))
                    before = gap;
            }

            return gains;
        }

        /// <summary>(2.56.23) A phase from `from` to `to` with its mean (the speed shown over its time), its speed at its end and its highest; none under 0.02 s.</summary>
        private Phase AddPhase(string kind, int number, double from, double to)
        {
            if (double.IsNaN(from) || double.IsNaN(to) || to - from < 0.02)
                return null;

            double sum = 0, span = 0, top = double.MinValue;
            for (int i = IndexAt(from) + 1; i < T.Length && T[i] <= to; i++)
            {
                if (T[i - 1] < from)
                    continue;
                double dt = T[i] - T[i - 1];
                sum += 0.5 * (Speed[i] + Speed[i - 1]) * dt;
                span += dt;
                top = Math.Max(top, Speed[i]);
            }

            Phase p = new Phase
            {
                Kind = kind,
                Number = number,
                From = from,
                To = to,
                Mean = span > 0 ? sum / span : Interp(T, Speed, 0.5 * (from + to)),
                End = Interp(T, Speed, to),
                Max = top > double.MinValue ? top : Interp(T, Speed, to)
            };
            Phases.Add(p);
            return p;
        }
        #endregion

        /// <summary>(2.56.11) Where the values of the clean swim were taken from, and the speed in them to (sensor time).</summary>
        public double CleanFrom = double.NaN, SpeedTo = double.NaN;

        /// <summary>(2.56.18) The top dropped as the rise of the body at the end of the underwater part (sensor time; NaN: none).</summary>
        public double RiseTop = double.NaN;

        /// <summary>
        /// (2.56.18) The strokes the rate and the length of a cycle are taken from: those from `from` to `to` (the clean swim; a start of
        /// 15 m: to the 15 m). With fewer than three (under two spans; 15.12.2026, a breaststroke with a single cycle from a second after
        /// its first regular one to the 15 m: no rate), the ones right after `to` up to the end of the swim `until`, until three; if still
        /// fewer than two, the ones before `from` back to `start`. Two make a rate.
        /// </summary>
        public static List<double> RateStrokes(IList<double> strokes, double start, double from, double to, double until)
        {
            List<double> s = strokes.Where(t => t >= from && t <= to).ToList();
            if (s.Count < 3)
            {
                foreach (double t in strokes.Where(x => x > to && x <= until))
                {
                    if (s.Count >= 3)
                        break;
                    s.Add(t);
                }
            }

            if (s.Count < 2 && !double.IsNaN(start))
            {
                foreach (double t in strokes.Where(x => x >= start - 0.05 && x < from).Reverse())
                {
                    if (s.Count >= 2)
                        break;
                    s.Insert(0, t);
                }
            }

            return s;
        }

        /// <summary>
        /// (2.56.18) Of a breaststroke or a butterfly: the index of the first top from the start of the swim when it is the rise of the
        /// body at the end of the underwater part, else -1. The rise tops lower than the cycles: under 0.6 of the median of the (up to)
        /// three tops after it (15.12.2026: attempt 6, 22° against 37–48°, dropped; attempt 5, 35° against 35–42°, kept).
        /// </summary>
        public static int RiseTopIndex(IList<double> strokes, IList<double> tops, double swimStart)
        {
            if (double.IsNaN(swimStart) || strokes == null || tops == null || strokes.Count != tops.Count)
                return -1;

            int k0 = -1;
            for (int k = 0; k < strokes.Count; k++)
            {
                if (strokes[k] >= swimStart - 0.05)
                {
                    k0 = k;
                    break;
                }
            }

            if (k0 < 0 || k0 + 2 >= strokes.Count)
                return -1;

            List<double> next = new List<double>();
            for (int k = k0 + 1; k < strokes.Count && next.Count < 3; k++)
                next.Add(tops[k]);
            next.Sort();
            double median = next[next.Count / 2];
            return tops[k0] < 0.6 * median ? k0 : -1;
        }

        /// <summary>
        /// (2.56.18) The strokes as shown: of a breaststroke or a butterfly with «≈» (a top of the body a cycle: ±1, a stroke begun before
        /// a distance can top after it); «–» for none.
        /// </summary>
        public static string StrokesText(int count, int perCycle)
        {
            return count > 0 ? (perCycle == 1 ? "≈ " : "") + count.ToString(System.Globalization.CultureInfo.InvariantCulture) : "–";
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

        /// <summary>
        /// (2.55.7) How the speed changes at a time (m/s², along the swim: + it gains, − it loses): the forward acceleration, the mean of
        /// ChangeSmooth around it (the shake of the sensor on its strap out). NaN out of the recording.
        /// (2.56.19) Less the bias the speed took out of it (ForwardBias): the slope of the speed shown. Before, the acceleration as the
        /// sensor gave it, with the gravity a tilt of the sensor leaves in it (15.12.2026, a freestyle: +5 to +15 m/s² all the way, its
        /// speed even).
        /// </summary>
        public double ChangeAt(double t)
        {
            if (T.Length == 0 || Forward.Length != T.Length || t < T[0] || t > T[T.Length - 1])
                return double.NaN;

            bool biased = ForwardBias.Length == T.Length;
            int i = Array.BinarySearch(T, t - ChangeSmooth / 2);
            if (i < 0)
                i = ~i;
            double sum = 0;
            int count = 0;
            for (; i < T.Length && T[i] <= t + ChangeSmooth / 2; i++)
            {
                sum += Forward[i] - (biased ? ForwardBias[i] : 0);
                count++;
            }

            return count > 0 ? sum / count : Interp(T, Forward, t) - (biased ? Interp(T, ForwardBias, t) : 0);
        }

        /// <summary>(2.55.7) The span the change of the speed is averaged over (s): a twentieth of a second, the frame of a video at 50.</summary>
        public const double ChangeSmooth = 0.05;

        public double RollAt(double t)
        {
            return Interp(T, Roll, t);
        }

        /// <summary>(2.55.0) The hips up (+) or down, to the left (+) or right, at a time (m; NaN out of the part measured).</summary>
        public double HeaveAt(double t)
        {
            return Heave.Length == T.Length ? Interp(T, Heave, t) : double.NaN;
        }

        public double SwayAt(double t)
        {
            return Sway.Length == T.Length ? Interp(T, Sway, t) : double.NaN;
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
