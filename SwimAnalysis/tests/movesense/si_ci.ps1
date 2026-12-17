# si_ci.ps1: the CI check of what Kinovea Swim 2.55.0 makes of the recording of a motion sensor on the hips (SwimImuAnalysis) on
# FICTIONAL attempts of 25 m whose truth is known: the sensor turned on the body, a bias of its gyroscope (and a drift of it), noise;
# a dive (on the block, the push, the flight at 0 g, the entry, the glide, five kicks, freestyle at 48 cycles a minute, the hips
# rolling 38° and 33°, the touch) and a push from the wall. With the distances of the video (the head at 5/10/15/20, the touch) the
# speed of the hips within a few cm/s of the truth; with the sensor alone an estimate; the events, the strokes, the kicks, the roll;
# (2.55.0) the band of the speed (the truth inside it), an uncalibrated accelerometer and its calibration from its six sides, a
# signal clipped at the end of the range of the sensor; the hips across the swim (up-down, sideways, in a kick), the arc of the
# sensor on the back as the body rolls taken out.
# Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
# The window of the data of the sensor right after the stop is drawn for a fictional attempt to -out (an artifact of the run).
#   powershell -File si_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls> [-out <folder>]
param([string]$sm, [string]$bin, [string]$out)
$ErrorActionPreference = 'Stop'
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path
if ($out) { New-Item -ItemType Directory -Force -Path $out | Out-Null; $out = (Resolve-Path $out).Path }
$script:resolving = $false
[System.AppDomain]::CurrentDomain.add_AssemblyResolve({ param($s, $e)
  $n = $e.Name.Split(',')[0]
  if ($script:resolving -or $n.EndsWith('.resources')) { return $null }
  $p = [System.IO.Path]::Combine($bin, $n + '.dll')
  if (-not [System.IO.File]::Exists($p)) { return $null }
  $script:resolving = $true
  try { return [System.Reflection.Assembly]::LoadFrom($p) } finally { $script:resolving = $false } })
$a = [System.Reflection.Assembly]::LoadFrom($sm)
# (2.55.0) A folder of its own: the settings (the recordings, the sensor) and the videos of «όλα μαζί».
$work = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'kv-si-ci-' + [Guid]::NewGuid().ToString('N'))
$settingsDir = [System.IO.Path]::Combine($work, 'settings') + [System.IO.Path]::DirectorySeparatorChar
New-Item -ItemType Directory -Force -Path $settingsDir | Out-Null
$software = [System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Kinovea.Services.dll')).GetType('Kinovea.Services.Software', $true)
$software.GetProperty('SettingsDirectory').SetValue($null, $settingsDir)
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
function Cause($e) { $x = $e; while ($null -ne $x.InnerException) { $x = $x.InnerException }; return ($x.GetType().Name + ': ' + $x.Message + ' @ ' + (($x.StackTrace -split "`n" | Select-Object -First 3 | ForEach-Object { $_.Trim() }) -join ' < ')) }
function R2($x) { return [Math]::Round([double]$x, 3).ToString([System.Globalization.CultureInfo]::InvariantCulture) }

try {
  Add-Type -ReferencedAssemblies @($sm, 'System.Core', 'System.Drawing', 'System.Windows.Forms') -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kinovea.ScreenManager;
public class SynthAttempt
{
    public double[] T, V, X, Roll;
    public float[] Acc, Gyro;
    public double Signal = double.NaN, Reaction, Release = double.NaN, Entry = double.NaN, Breakout, Touch, PushOff = double.NaN;
    public List<KeyValuePair<double, double>> Splits = new List<KeyValuePair<double, double>>();
    public int TrueStrokes;
    public double TrueHeave, TrueSway, TrueKicks;
    /// <summary>(2.55.0) The height of the middle of the pelvis from where it was at the signal (m, up +).</summary>
    public double[] TrueHeight;

    /// <summary>(2.55.0) The forward speed of the point of the sensor (on the back: the speed of the hips plus its arc as the body pitches).</summary>
    public double[] VAtSensor;
}
public static class SynthSwim
{
    const double G = 9.80665;

    /// <summary>
    /// (2.55.0) The gyroscope as a real one gives it: the rate of each moment (from the turn between the samples on either side);
    /// else the turn to the next sample (as the checks before the path of the hips were made with).
    /// </summary>
    public static bool RateOfTheMoment;

    /// <summary>(2.56.8) The forward speed of the attempts made next, times this (another attempt of the same athlete, a little slower).</summary>
    public static double Pace = 1.0;
    static double S(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
    static double[,] Rx(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new double[,] { { 1, 0, 0 }, { 0, c, -s }, { 0, s, c } }; }
    static double[,] Ry(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new double[,] { { c, 0, s }, { 0, 1, 0 }, { -s, 0, c } }; }
    static double[,] Rz(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new double[,] { { c, -s, 0 }, { s, c, 0 }, { 0, 0, 1 } }; }
    static double[,] Mul(double[,] a, double[,] b)
    {
        double[,] r = new double[3, 3];
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) for (int k = 0; k < 3; k++) r[i, j] += a[i, k] * b[k, j];
        return r;
    }
    static double[] MulT(double[,] a, double[] v)
    {
        double[] r = new double[3];
        for (int i = 0; i < 3; i++) for (int k = 0; k < 3; k++) r[i] += a[k, i] * v[k];
        return r;
    }
    static double[] Mul(double[,] a, double[] v)
    {
        double[] r = new double[3];
        for (int i = 0; i < 3; i++) for (int k = 0; k < 3; k++) r[i] += a[i, k] * v[k];
        return r;
    }
    static double Gauss(Random rng) { double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble(); return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2); }
    static double D(double deg) { return deg * Math.PI / 180; }

    public static SynthAttempt Make(bool push, int seed, double yaw, double[] drift)
    {
        return Make(push, seed, yaw, drift, new[] { 0.03, -0.02, 0.04 });
    }

    /// <summary>With a zero of the accelerometer of its own (m/s²): an uncalibrated sensor has a few tenths.</summary>
    public static SynthAttempt Make(bool push, int seed, double yaw, double[] drift, double[] accBias)
    {
        return Make(push, seed, yaw, drift, accBias, 0, 0, 0);
    }

    /// <summary>
    /// (2.55.0) With the hips moving across the swim: up-down (heave, m: half its span; twice a cycle) and sideways (sway: once a
    /// cycle), and the sensor lever m above the axis of the roll on the back (its arc as the body rolls).
    /// </summary>
    public static SynthAttempt Make(bool push, int seed, double yaw, double[] drift, double[] accBias, double heave, double sway, double lever)
    {
        return Make(push, seed, yaw, drift, accBias, heave, sway, lever, false);
    }

    /// <summary>(2.55.0) A dive that goes on down under the water after the entry and comes back up by the breakout (deep: some 0.6 m more).</summary>
    public static SynthAttempt Make(bool push, int seed, double yaw, double[] drift, double[] accBias, double heave, double sway, double lever, bool deep)
    {
        double fs = 208.0;
        int n = (int)(18.0 * fs);
        double[] t = new double[n], e = new double[n], roll = new double[n], v = new double[n], w = new double[n];
        for (int i = 0; i < n; i++) t[i] = i / fs;
        double fc = 0.80;
        SynthAttempt r = new SynthAttempt();
        double brk;
        if (!push)
        {
            double SIG = 2.0, REACT = 2.18, REL = 2.70, ENT = 3.00; brk = 5.50;
            r.Signal = SIG; r.Reaction = REACT; r.Release = REL; r.Entry = ENT;
            for (int i = 0; i < n; i++)
            {
                double x = t[i];
                if (x < REACT) e[i] = -60;
                else if (x < REL) e[i] = -60 + 40 * S((x - REACT) / (REL - REACT));
                else if (x < ENT) e[i] = -20 + 5 * (x - REL) / (ENT - REL);
                else if (x < ENT + 0.6) e[i] = -15 + 15 * S((x - ENT) / 0.6);
                else if (x < brk) e[i] = 6 * Math.Sin(2 * Math.PI * 2.4 * (x - ENT - 0.6));
                else e[i] = 2 * Math.Sin(2 * Math.PI * 2 * fc * (x - brk));
                if (x >= REACT && x < REL) v[i] = 4.5 * S((x - REACT) / (REL - REACT));
                else if (x >= REL && x < ENT) v[i] = 4.5;
                else if (x >= ENT && x < brk)
                    v[i] = 2.15 + 2.35 * Math.Exp(-(x - ENT) / 0.55) + (x > ENT + 0.6 ? 0.18 * Math.Sin(2 * Math.PI * 2.4 * (x - ENT - 0.6)) : 0);
                if (x >= REACT && x < REL) w[i] = 0.5 * S((x - REACT) / (REL - REACT));
                else if (x >= REL && x < ENT) w[i] = 0.5 - G * (x - REL);
                else if (x >= ENT && x < ENT + 0.25) w[i] = (0.5 - G * (ENT - REL)) * (1 - S((x - ENT) / 0.25));
                else if (x >= ENT + 0.6 && x < brk) w[i] = 0.1 * Math.Cos(2 * Math.PI * 2.4 * (x - ENT - 0.6));
            }
            if (deep)
            {
                for (int i = 0; i < n; i++)
                {
                    double u = (t[i] - ENT - 0.25) / (brk - ENT - 0.25);
                    if (u >= 0 && u < 1)
                        w[i] += -0.8 * Math.Sin(2 * Math.PI * u);
                }
            }
        }
        else
        {
            double PUSH = 2.0, OFF = 2.35; brk = 4.6;
            r.Reaction = PUSH;
            r.PushOff = OFF;
            for (int i = 0; i < n; i++)
            {
                double x = t[i];
                if (x >= OFF + 0.3 && x < brk) e[i] = 6 * Math.Sin(2 * Math.PI * 2.4 * (x - OFF - 0.3));
                else if (x >= brk) e[i] = 2 * Math.Sin(2 * Math.PI * 2 * fc * (x - brk));
                if (x >= PUSH && x < OFF) v[i] = 2.9 * S((x - PUSH) / (OFF - PUSH));
                else if (x >= OFF && x < brk)
                    v[i] = 1.9 + 1.0 * Math.Exp(-(x - OFF) / 0.7) + (x > OFF + 0.3 ? 0.15 * Math.Sin(2 * Math.PI * 2.4 * (x - OFF - 0.3)) : 0);
            }
        }
        r.Breakout = brk;
        int b0 = (int)Math.Ceiling(brk * fs);
        double vb = b0 < n ? (b0 > 0 ? v[b0 - 1] : 0) : 0;
        double steady = push ? 1.65 : 1.71;
        for (int i = b0; i < n; i++)
        {
            double ts = t[i] - brk, s = Math.Sin(2 * Math.PI * fc * ts);
            roll[i] = Math.Min(1, ts / 0.5) * (s > 0 ? 38 * s : 33 * s);
            v[i] = steady + (vb - steady) * Math.Exp(-ts / 0.45) + Math.Min(1, ts / 0.7) * (0.17 * Math.Sin(2 * Math.PI * 2 * fc * ts - 0.6) + 0.05 * Math.Sin(2 * Math.PI * fc * ts + 1.0));
        }
        // (2.56.8) Another attempt of the athlete: all its forward speed a little lower or higher.
        if (Pace != 1.0)
        {
            for (int i = 0; i < n; i++)
                v[i] *= Pace;
        }

        // The touch: the hands at 25 m, the head 1.0 m and the hands 0.7 m more ahead of the hips.
        double[] X = new double[n];
        double acc = 0;
        int iTouch = n - 1;
        for (int i = 0; i < n; i++) { acc += v[i] / fs; X[i] = acc; if (X[i] >= 23.3 && iTouch == n - 1) iTouch = i; }
        r.Touch = t[iTouch];
        for (int i = iTouch + 1; i < n; i++)
        {
            v[i] = v[iTouch] * Math.Exp(-(t[i] - r.Touch) / 0.08);
            roll[i] = roll[iTouch] * Math.Exp(-(t[i] - r.Touch) / 0.2);
            e[i] = e[iTouch];
        }
        acc = 0;
        for (int i = 0; i < n; i++) { acc += v[i] / fs; X[i] = acc; }
        int strokes = 0;
        for (int k = 0; ; k++) { double ts = brk + (k + 0.5) / (2 * fc); if (ts > r.Touch) break; strokes++; }
        r.TrueStrokes = strokes;

        double[,] M = Mul(Rx(D(5)), Mul(Rz(D(-4)), new double[,] { { 0, -1, 0 }, { 1, 0, 0 }, { 0, 0, 1 } }));
        double[][,] R = new double[n][,];
        for (int i = 0; i < n; i++) R[i] = Mul(Rz(yaw), Mul(Ry(-D(e[i])), Rx(D(roll[i]))));
        // (2.55.0) The hips across the swim, and the arc of the sensor on the back (lever m above the axis of the roll).
        double[] zH = new double[n], yS = new double[n];
        double[][] o = new double[n][];
        for (int i = 0; i < n; i++)
        {
            double ts = t[i] - brk;
            double ramp = Math.Max(0, Math.Min(1, ts / 0.6)) * Math.Max(0, Math.Min(1, (r.Touch - t[i]) / 0.3));
            zH[i] = heave * ramp * Math.Sin(2 * Math.PI * 2 * fc * ts + 0.7);
            yS[i] = sway * ramp * Math.Sin(2 * Math.PI * fc * ts + 0.3);
            o[i] = new[] { lever * R[i][0, 2], lever * R[i][1, 2], lever * R[i][2, 2] };
        }
        r.TrueHeave = 2 * heave;
        r.TrueSway = 2 * sway;
        r.TrueHeight = new double[n];
        double zw = 0;
        for (int i = 0; i < n; i++)
        {
            if (i > 0)
                zw += 0.5 * (w[i] + w[i - 1]) / fs;
            r.TrueHeight[i] = zw + zH[i];
        }
        r.TrueKicks = push ? 0 : 2 * 0.1 / (2 * Math.PI * 2.4);
        r.VAtSensor = new double[n];
        for (int i = 0; i < n; i++)
        {
            int ip = Math.Min(n - 1, i + 1), im = Math.Max(0, i - 1);
            double fwd = ((o[ip][0] - o[im][0]) * Math.Cos(yaw) + (o[ip][1] - o[im][1]) * Math.Sin(yaw)) / ((ip - im) / fs);
            r.VAtSensor[i] = v[i] + fwd;
        }
        Random rng = new Random(seed);
        r.Acc = new float[3 * n];
        r.Gyro = new float[3 * n];
        double[] gb = { 0.6, -0.4, 0.3 }, ab = accBias;
        for (int i = 0; i < n; i++)
        {
            int ip = Math.Min(n - 1, i + 1), im = Math.Max(0, i - 1);
            double ax = (v[ip] - v[im]) / ((ip - im) / fs), az = (w[ip] - w[im]) / ((ip - im) / fs);
            if (!push && t[i] >= r.Release && t[i] < r.Entry) { ax = 0; az = -G; }
            double[] aw = { ax * Math.Cos(yaw), ax * Math.Sin(yaw), az + G };
            if (i > 0 && i < n - 1)
            {
                double f2 = fs * fs;
                double side = (yS[i + 1] - 2 * yS[i] + yS[i - 1]) * f2, upw = (zH[i + 1] - 2 * zH[i] + zH[i - 1]) * f2;
                aw[0] += -Math.Sin(yaw) * side + (o[i + 1][0] - 2 * o[i][0] + o[i - 1][0]) * f2;
                aw[1] += Math.Cos(yaw) * side + (o[i + 1][1] - 2 * o[i][1] + o[i - 1][1]) * f2;
                aw[2] += upw + (o[i + 1][2] - 2 * o[i][2] + o[i - 1][2]) * f2;
            }
            double[] fb = MulT(R[i], aw);
            double[] om = new double[3];
            if (RateOfTheMoment && i > 0 && i < n - 1)
            {
                double[,] dR = Mul(Transpose(R[i - 1]), R[i + 1]);
                om[0] = (dR[2, 1] - dR[1, 2]) / 4 * fs; om[1] = (dR[0, 2] - dR[2, 0]) / 4 * fs; om[2] = (dR[1, 0] - dR[0, 1]) / 4 * fs;
            }
            else if (i < n - 1)
            {
                double[,] dR = Mul(Transpose(R[i]), R[i + 1]);
                om[0] = (dR[2, 1] - dR[1, 2]) / 2 * fs; om[1] = (dR[0, 2] - dR[2, 0]) / 2 * fs; om[2] = (dR[1, 0] - dR[0, 1]) / 2 * fs;
            }
            else if (i > 0)
            {
                om[0] = r.Gyro[3 * (i - 1)]; om[1] = r.Gyro[3 * (i - 1) + 1]; om[2] = r.Gyro[3 * (i - 1) + 2];
            }
            double[] fs3 = Mul(M, fb);
            double[] gs3 = Mul(M, new[] { om[0] * 180 / Math.PI, om[1] * 180 / Math.PI, om[2] * 180 / Math.PI });
            double dr = Math.Max(0, (t[i] - 3.0) / 15.0);
            for (int k = 0; k < 3; k++)
            {
                r.Acc[3 * i + k] = (float)(fs3[k] + 0.05 * Gauss(rng) + ab[k]);
                r.Gyro[3 * i + k] = (float)(gs3[k] + 0.3 * Gauss(rng) + gb[k] + drift[k] * dr);
            }
        }
        r.T = t; r.V = v; r.X = X; r.Roll = roll;
        foreach (double d in new double[] { 5, 10, 15, 20 })
        {
            int i = Array.FindIndex(X, x => x + 1.0 >= d);
            double f = i > 0 ? (d - 1.0 - X[i - 1]) / Math.Max(1e-9, X[i] - X[i - 1]) : 0;
            r.Splits.Add(new KeyValuePair<double, double>(i > 0 ? t[i - 1] + f * (t[i] - t[i - 1]) : t[0], d));
        }
        return r;
    }
    static double[,] Transpose(double[,] a)
    {
        double[,] r = new double[3, 3];
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) r[i, j] = a[j, i];
        return r;
    }

    /// <summary>The analysis of an attempt with the video (its splits and touch as the head at 24.3 m) or the sensor alone.</summary>
    public static SwimImuAnalysis Run(SynthAttempt s, bool withVideo)
    {
        SwimImuRecording rec = new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6" };
        List<KeyValuePair<double, double>> splits = null;
        if (withVideo)
        {
            splits = new List<KeyValuePair<double, double>>(s.Splits);
            splits.Add(new KeyValuePair<double, double>(s.Touch, 24.3));
        }
        return SwimImuAnalysis.Analyze(rec, "fs", s.Signal, splits, double.NaN);
    }

    /// <summary>
    /// (2.56.11) The same attempt with 4 s more before it, the log started while the swimmer still moved (14.12.2026: on the way to the
    /// block): the sensor tilted 60° about its x, turned back over a second, then still. The orientation is taken at the stillness
    /// before the start (before 2.56.11 at the first sample: 60° off, gravity in the forward acceleration).
    /// </summary>
    public static SwimImuAnalysis RunWalkedBefore(SynthAttempt s)
    {
        double fs = 208.0;
        int pre = (int)(4.0 * fs);
        int n = s.T.Length;
        double[] t = new double[pre + n];
        float[] acc = new float[3 * (pre + n)], gyro = new float[3 * (pre + n)];
        double[] a0 = new double[3];
        for (int i = 0; i < 50; i++)
            for (int k = 0; k < 3; k++)
                a0[k] += s.Acc[3 * i + k] / 50.0;
        for (int i = 0; i < pre; i++)
        {
            double x = -4.0 + i / fs;
            double th = x < -3.0 ? 60 : (x < -2.0 ? 60 * (-2.0 - x) : 0);
            double c = Math.Cos(th * Math.PI / 180), sn = Math.Sin(th * Math.PI / 180);
            t[i] = x;
            acc[3 * i] = (float)a0[0];
            acc[3 * i + 1] = (float)(c * a0[1] + sn * a0[2]);
            acc[3 * i + 2] = (float)(-sn * a0[1] + c * a0[2]);
            gyro[3 * i] = (float)(x >= -3.0 && x < -2.0 ? -60 : 0);
        }

        Array.Copy(s.T, 0, t, pre, n);
        Array.Copy(s.Acc, 0, acc, 3 * pre, 3 * n);
        Array.Copy(s.Gyro, 0, gyro, 3 * pre, 3 * n);
        SwimImuRecording rec = new SwimImuRecording { Time = t, Acc = acc, Gyro = gyro, Stream = "MeasIMU6" };
        List<KeyValuePair<double, double>> splits = new List<KeyValuePair<double, double>>(s.Splits);
        splits.Add(new KeyValuePair<double, double>(s.Touch, 24.3));
        return SwimImuAnalysis.Analyze(rec, "fs", s.Signal, splits, double.NaN);
    }

    /// <summary>(2.56.11) SpeedRms by the times of the truth (an analysis of a recording with samples before those of the attempt).</summary>
    public static double SpeedRmsAtTimes(SynthAttempt s, SwimImuAnalysis a)
    {
        double from = !double.IsNaN(s.Entry) ? s.Entry : s.Reaction + 0.4, sum = 0;
        int c = 0;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < from || s.T[i] > s.Touch) continue;
            double d = a.SpeedAt(s.T[i]) - s.V[i];
            sum += d * d;
            c++;
        }
        return c > 0 ? Math.Sqrt(sum / c) : double.NaN;
    }

    /// <summary>
    /// (2.56.11) The start after a horn (SwimTakeTogether.StartFollows): yes at the horn of the dive; no 6 s later (swimming before
    /// it), none at 0.3 s (still before and after). "" when so, else what was not.
    /// </summary>
    public static string StartChecks(SynthAttempt s)
    {
        SwimImuRecording rec = new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6" };
        List<string> bad = new List<string>();
        if (!SwimTakeTogether.StartFollows(rec, s.Signal))
            bad.Add("no start after the horn");
        if (SwimTakeTogether.StartFollows(rec, s.Signal + 6.0))
            bad.Add("a start taken in the swim");
        if (SwimTakeTogether.StartFollows(rec, 0.3))
            bad.Add("a start taken with the swimmer still");
        return string.Join("; ", bad);
    }

    /// <summary>
    /// The sensor on the swim of a video (SwimSensorTrack): the video starts its time at the horn (a dive) or at the end of the push (from
    /// the water), its entry and its distances marked there; the clock of the sensor is set on the swim by itself.
    /// </summary>
    public static SwimSensorSwim OnVideo(SynthAttempt s, bool push, double entryLate, out double origin)
    {
        origin = push ? s.PushOff : s.Signal;
        SwimImuRecording rec = new SwimImuRecording { Time = s.T, Acc = (float[])s.Acc.Clone(), Gyro = s.Gyro, Stream = "MeasIMU6" };
        SwimSensorTrack track = new SwimSensorTrack { Recording = rec, Style = "fs" };
        SwimTechPhase p = new SwimTechPhase { Id = "swim-1", SwimTest = true };
        if (!push)
            p.Entry = s.Entry - origin + entryLate;
        SwimTest25 swim = new SwimTest25 { Push = push, Pool = 25, Computed = new SwimComputed() };
        foreach (KeyValuePair<double, double> k in s.Splits)
            swim.Computed.Rows.Add(new SwimRow { D = (int)k.Value, T = k.Key - origin });
        swim.Computed.Rows.Add(new SwimRow { D = 25, T = s.Touch - origin });
        p.Swim = swim;
        return track.Swim(p, "fs");
    }

    /// <summary>The speed of the sensor on the time of the video against the truth (rms, from the entry or the push to the touch).</summary>
    public static double RmsOnVideo(SynthAttempt s, SwimSensorSwim v, double origin)
    {
        double from = !double.IsNaN(s.Entry) ? s.Entry : s.Reaction + 0.4, sum = 0;
        int c = 0;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < from || s.T[i] > s.Touch) continue;
            double d = v.SpeedAt(s.T[i] - origin) - s.V[i];
            sum += d * d;
            c++;
        }
        return c > 0 ? Math.Sqrt(sum / c) : double.NaN;
    }

    /// <summary>(2.55.0) The path of the hips against the truth, from the signal to half a second after the breakout: its rms (m), the
    /// deepest point found less the true one (m), the true deepest (m from the signal).</summary>
    public static void PathError(SynthAttempt s, SwimImuAnalysis a, out double rms, out double deepError, out double trueDeep)
    {
        double z0 = double.NaN, sum = 0, deep = double.MaxValue;
        int c = 0, missing = 0;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < s.Signal) continue;
            if (double.IsNaN(z0)) z0 = s.TrueHeight[i];
            if (s.T[i] <= s.Breakout) deep = Math.Min(deep, s.TrueHeight[i] - z0);
            if (s.T[i] > s.Breakout + 0.5) continue;
            // (2.56.11) The path is from the surface (the hips at the signal SignalHeight over it): from the signal again here.
            double h = a.HeightAt(s.T[i]) - a.SignalHeight;
            if (double.IsNaN(h)) { missing++; continue; }
            double d = h - (s.TrueHeight[i] - z0);
            sum += d * d;
            c++;
        }
        rms = c > 0 && missing == 0 ? Math.Sqrt(sum / c) : double.NaN;
        trueDeep = deep;
        deepError = a.Deepest - a.SignalHeight - deep;
    }

    /// <summary>(2.55.0) The path of the hips against the truth at a few moments after the signal (cm, from the signal: found / true).</summary>
    public static string PathTrace(SynthAttempt s, SwimImuAnalysis a)
    {
        int i0 = Array.FindIndex(s.T, x => x >= s.Signal);
        if (i0 < 0) return "";
        double z0 = s.TrueHeight[i0];
        List<string> parts = new List<string>();
        foreach (double d in new[] { 0.6, 1.0, 1.25, 1.6, 2.5, 3.5, 4.5, 6.0 })
        {
            int i = Array.FindIndex(s.T, x => x >= s.Signal + d);
            if (i < 0) continue;
            parts.Add(d.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s " + ((a.HeightAt(s.T[i]) - a.SignalHeight) * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "/" +
                ((s.TrueHeight[i] - z0) * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture));
        }
        return string.Join(", ", parts.ToArray());
    }

    /// <summary>The analysis with the distances of the video of a recording whose accelerometer was calibrated (its zero taken out).</summary>
    public static SwimImuAnalysis RunCalibrated(SynthAttempt s, double[] bias)
    {
        SwimImuRecording rec = new SwimImuRecording { Time = s.T, Acc = (float[])s.Acc.Clone(), Gyro = s.Gyro, Stream = "MeasIMU6" };
        new SwimImuCalibration { Bias = bias, Scale = new[] { 1.0, 1.0, 1.0 } }.Apply(rec);
        List<KeyValuePair<double, double>> splits = new List<KeyValuePair<double, double>>(s.Splits);
        splits.Add(new KeyValuePair<double, double>(s.Touch, 24.3));
        return SwimImuAnalysis.Analyze(rec, "fs", s.Signal, splits, double.NaN);
    }

    /// <summary>The share of the samples from the entry (the push) to the touch whose error is within the band (2 σ) of the analysis.</summary>
    public static double Coverage(SynthAttempt s, SwimImuAnalysis a)
    {
        double from = !double.IsNaN(s.Entry) ? s.Entry : s.Reaction + 0.4;
        int c = 0, inside = 0;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < from || s.T[i] > s.Touch) continue;
            c++;
            if (Math.Abs(a.Speed[i] - s.V[i]) <= 2 * a.SpeedSigma[i]) inside++;
        }
        return c > 0 ? (double)inside / c : 0;
    }

    /// <summary>The accelerometer clipped at a limit (m/s²), as a sensor at the end of its range.</summary>
    public static void Clip(SynthAttempt s, double limit)
    {
        for (int i = 0; i < s.Acc.Length; i++)
            s.Acc[i] = (float)Math.Max(-limit, Math.Min(limit, s.Acc[i]));
    }

    /// <summary>
    /// A sensor laid still on its six sides (3 s each, a little crooked, moved 1 s between them) with a zero and a scale of its own:
    /// what its calibration records.
    /// </summary>
    public static SwimImuRecording Sides(int seed, double[] bias, double[] scale)
    {
        Random rng = new Random(seed);
        double fs = 104.0;
        List<double> t = new List<double>();
        List<float> acc = new List<float>(), gyro = new List<float>();
        double[][] ups = { new[] { 0, 0, 1.0 }, new[] { 0, 0, -1.0 }, new[] { 1.0, 0, 0 }, new[] { -1.0, 0, 0 }, new[] { 0, 1.0, 0 }, new[] { 0, -1.0, 0 } };
        int k = 0;
        foreach (double[] u in ups)
        {
            // A little crooked: the up turned a few degrees.
            double ex = D(3 * Gauss(rng)), ey = D(3 * Gauss(rng));
            double[] up = Mul(Mul(Rx(ex), Ry(ey)), u);
            for (int i = 0; i < (int)(3 * fs); i++, k++)
            {
                t.Add(k / fs);
                for (int a = 0; a < 3; a++)
                {
                    double real = G * up[a];
                    acc.Add((float)(real / scale[a] + bias[a] + 0.02 * Gauss(rng)));
                    gyro.Add((float)(0.4 + 0.15 * Gauss(rng)));
                }
            }
            for (int i = 0; i < (int)(1 * fs); i++, k++)
            {
                t.Add(k / fs);
                for (int a = 0; a < 3; a++)
                {
                    acc.Add((float)(G * (rng.NextDouble() - 0.5) + 2 * Gauss(rng)));
                    gyro.Add((float)(120 * Gauss(rng)));
                }
            }
        }
        return new SwimImuRecording { Time = t.ToArray(), Acc = acc.ToArray(), Gyro = gyro.ToArray(), Stream = "MeasIMU6" };
    }

    /// <summary>(2.56.23) Where the head of an analysis was at a time (m): the hips and the length to the head.</summary>
    public static double HeadAt(SwimImuAnalysis a, double t)
    {
        return SwimImuAnalysis.Interp(a.T, a.Distance, t) + a.HeadOffset;
    }

    /// <summary>The root of the mean square of the speed against the truth, from the entry (the push) to the touch.</summary>
    public static double SpeedRms(SynthAttempt s, SwimImuAnalysis a)
    {
        double from = !double.IsNaN(s.Entry) ? s.Entry : s.Reaction + 0.4, sum = 0;
        int c = 0;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < from || s.T[i] > s.Touch) continue;
            double d = a.Speed[i] - s.V[i];
            sum += d * d;
            c++;
        }
        return c > 0 ? Math.Sqrt(sum / c) : double.NaN;
    }

    /// <summary>(2.55.7) The analysis with some of the distances of the video only (the head at the metres given; touch: the touch as the
    /// head at 24.3 m too), as the clicks of a start.</summary>
    public static SwimImuAnalysis RunAt(SynthAttempt s, int[] metres, bool touch)
    {
        SwimImuRecording rec = new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6" };
        List<KeyValuePair<double, double>> splits = new List<KeyValuePair<double, double>>();
        foreach (KeyValuePair<double, double> k in s.Splits)
            if (Array.IndexOf(metres, (int)Math.Round(k.Value)) >= 0)
                splits.Add(k);
        if (touch)
            splits.Add(new KeyValuePair<double, double>(s.Touch, 24.3));
        return SwimImuAnalysis.Analyze(rec, "fs", s.Signal, splits, double.NaN);
    }

    /// <summary>(2.55.7) The speed of the hips against the truth to a time (the last distance clicked), rms from the entry (or the push).</summary>
    public static double SpeedRmsTo(SynthAttempt s, SwimImuAnalysis a, double to)
    {
        double from = !double.IsNaN(s.Entry) ? s.Entry : s.Reaction + 0.4, sum = 0;
        int c = 0;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < from || s.T[i] > to) continue;
            double d = a.Speed[i] - s.V[i];
            sum += d * d;
            c++;
        }
        return c > 0 ? Math.Sqrt(sum / c) : double.NaN;
    }

    /// <summary>(2.55.7) The change of the speed of the analysis (ChangeAt) against the truth at the point of the sensor (the change of
    /// VAtSensor over the same span), rms from the entry (or the push) to the touch, m/s²; truth: the rms of the true change there.</summary>
    public static double ChangeRms(SynthAttempt s, SwimImuAnalysis a, out double truth)
    {
        double from = !double.IsNaN(s.Entry) ? s.Entry : s.Reaction + 0.4, sum = 0, sumT = 0, h = SwimImuAnalysis.ChangeSmooth / 2;
        int c = 0;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < from || s.T[i] > s.Touch - 0.1) continue;
            double t = s.T[i];
            double v = (SwimImuAnalysis.Interp(s.T, s.VAtSensor, t + h) - SwimImuAnalysis.Interp(s.T, s.VAtSensor, t - h)) / (2 * h);
            double d = a.ChangeAt(t) - v;
            sum += d * d;
            sumT += v * v;
            c++;
        }
        truth = c > 0 ? Math.Sqrt(sumT / c) : double.NaN;
        return c > 0 ? Math.Sqrt(sum / c) : double.NaN;
    }

    /// <summary>The head at a distance by the sensor (the hips + 1.0 m) against the truth: the largest gap over 5–20 m, s.</summary>
    public static double SplitGap(SynthAttempt s, SwimImuAnalysis a)
    {
        double worst = 0;
        foreach (KeyValuePair<double, double> k in s.Splits)
        {
            double est = a.TimeAtDistance(k.Value - 1.0);
            worst = Math.Max(worst, double.IsNaN(est) ? 99 : Math.Abs(est - k.Key));
        }
        return worst;
    }

    /// <summary>(2.55.0) The speed against the speed of the point of the sensor (rms, from the entry or the push to the touch).</summary>
    public static double SpeedRmsAtSensor(SynthAttempt s, SwimImuAnalysis a)
    {
        double from = !double.IsNaN(s.Entry) ? s.Entry : s.Reaction + 0.4, sum = 0;
        int c = 0;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < from || s.T[i] > s.Touch) continue;
            double d = a.Speed[i] - s.VAtSensor[i];
            sum += d * d;
            c++;
        }
        return c > 0 ? Math.Sqrt(sum / c) : double.NaN;
    }

    /// <summary>(2.55.0) The mean span of a series of the analysis over its cycles (two strokes, from the third after the breakout).</summary>
    public static double CycleSpan(SwimImuAnalysis a, double[] y)
    {
        List<double> st = a.Strokes.Where(x => x >= a.Breakout && x <= a.Touch - 0.2).ToList();
        List<double> spans = new List<double>();
        for (int k = 2; k + 2 < st.Count; k += 2)
        {
            double lo = double.MaxValue, hi = double.MinValue;
            for (int i = 0; i < a.T.Length; i++)
            {
                if (a.T[i] < st[k] || a.T[i] > st[k + 2] || double.IsNaN(y[i])) continue;
                lo = Math.Min(lo, y[i]);
                hi = Math.Max(hi, y[i]);
            }
            if (hi > lo) spans.Add(hi - lo);
        }
        return spans.Count > 0 ? spans.Average() : double.NaN;
    }

    /// <summary>(2.55.0) The recording of the sensor of a fictional attempt (calibrated).</summary>
    public static SwimImuRecording Recording(SynthAttempt s)
    {
        return new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6", Calibrated = true };
    }

    /// <summary>(2.55.0) A sound of the pool (a low noise) with the horn of the computer at `hornAt` s: a WAV of 44100 Hz.</summary>
    public static void HornWav(string path, double seconds, double hornAt, int seed)
    {
        int rate = SwimStartSignal.Rate;
        short[] horn = SwimStartSignal.Horn();
        int n = (int)(seconds * rate);
        short[] s = new short[n];
        Random rng = new Random(seed);
        for (int i = 0; i < n; i++) s[i] = (short)(300 * Gauss(rng));
        int at = (int)(hornAt * rate);
        for (int i = 0; i < horn.Length && at + i < n; i++) s[at + i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, s[at + i] + 0.6 * horn[i]));
        using (BinaryWriter w = new BinaryWriter(File.Create(path)))
        {
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 2); w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(n * 2);
            foreach (short v in s) w.Write(v);
        }
    }

    /// <summary>(2.55.0) The window of the data of the sensor right after the stop, drawn for a fictional attempt (its videos coming down).</summary>
    public static void Page(SynthAttempt s, string file)
    {
        SwimImuRecording rec = new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6", Calibrated = true };
        List<SwimAutoVideoCamera> cameras = new List<SwimAutoVideoCamera>
        {
            new SwimAutoVideoCamera { Alias = "Πάνω", State = SwimAutoVideoState.Downloading, Done = 312475648, Total = 503316480, Text = "κατεβαίνει από Wi-Fi" },
            new SwimAutoVideoCamera { Alias = "Κοντάρι", State = SwimAutoVideoState.Waiting, Text = "γράφει ακόμα · σταματά μόλις τη φτάσει το Bluetooth" },
            new SwimAutoVideoCamera { Alias = "Μπροστά", State = SwimAutoVideoState.Queued, Text = "σε σειρά · μία κάμερα τη φορά από Wi-Fi" }
        };
        FormSwimSensorResults.Picture(rec, "fs", s.Signal, 1677722, "Αθλητής Δείγμα", cameras, file);
    }

    /// <summary>(2.55.0) The PDF of an attempt (its HTML) for fictional attempts of a day, the current one at `current`, with pictures.</summary>
    /// <summary>(2.56.15) The attempt as a start of 15 m: the clicks of the video at 5, 10 and 15 m only (no touch).</summary>
    public static SwimImuAnalysis Run15(SynthAttempt s)
    {
        SwimImuRecording rec = new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6" };
        List<KeyValuePair<double, double>> splits = s.Splits.Where(x => x.Value <= 15.01).ToList();
        return SwimImuAnalysis.Analyze(rec, "fs", s.Signal, splits, double.NaN);
    }

    /// <summary>
    /// (2.56.16) A start of 15 m: its strokes from the breakout to the 15 m (not the ones after it, before the swimmer stops), the speed of
    /// the swim as before (to a little after the 15 m).
    /// </summary>
    public static bool Strokes15(SynthAttempt s, out string said)
    {
        System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
        SwimImuAnalysis a = Run15(s);
        SwimSensorReport.Attempt at = SwimSensorReport.Attempt.Of(a, s.Signal, 1, new DateTime(2026, 12, 15, 11, 0, 0));
        int before = a.Strokes.Count(t => t >= a.SwimStart - 0.05 && t <= a.KnownTo);
        int all = a.Strokes.Count(t => t >= a.SwimStart - 0.05 && t <= a.SwimOn);
        bool speedAsBefore = Math.Abs(a.SpeedTo - Math.Min(a.SwimOn, a.KnownTo + 0.3)) < 1e-6;
        said = "strokes " + at.Strokes + " (to the 15 m " + before + ", to the end of the swim " + all + "), the swim to " + a.SwimTo.ToString("0.00", ci) +
            " s (15 m at " + a.KnownTo.ToString("0.00", ci) + " s, the end of the swim " + a.SwimOn.ToString("0.00", ci) + " s), the speed to " + a.SpeedTo.ToString("0.00", ci) +
            " s, rate " + a.StrokeRate.ToString("0.0", ci) + ", cycles " + at.Cycles.Count;
        return at.Strokes == before && before < all && a.SwimTo <= a.KnownTo + 1e-6 && speedAsBefore && at.Cycles.All(c => c[1] <= a.KnownTo + 1e-6);
    }

    /// <summary>(2.56.15) The PDF of a day of starts of 15 m (no touch: no PDF before, 14.12.2026), the current one of them; what each was measured by.</summary>
    public static string ReportHtml15(SynthAttempt[] day, int current, out string said)
    {
        SwimSensorReport.Report r = new SwimSensorReport.Report
        {
            Who = "Αθλητής Δείγμα",
            Club = "Όμιλος Δείγμα",
            What = "ελεύθερο με εκκίνηση",
            Equipment = "Αισθητήρας στη λεκάνη, 208 Hz",
            Video = "Κοντάρι πάνω · Κοντάρι κάτω",
            Footer = "Kinovea Swim  ·  φανταστικά δεδομένα: ο αθλητής, ο όμιλος και οι τιμές είναι παραδείγματα"
        };
        DateTime t0 = new DateTime(2026, 12, 14, 14, 39, 0);
        for (int k = 0; k < day.Length; k++)
            r.Day.Add(SwimSensorReport.Attempt.Of(Run15(day[k]), day[k].Signal, k + 1, t0.AddMinutes(4 * k)));
        r.Current = r.Day[current];
        said = string.Join("; ", r.Day.Select(x => "#" + x.Number + " to " + x.EndMetres + " m, " + x.Main.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
            " s (end " + x.End.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s, touch " + (x.Touched ? "yes" : "no") + ", clicked " +
            string.Join("", x.Clicked.Select(c => c ? "1" : "0")) + ")"));
        r.Moments = SwimSensorReport.Moments(r.Current);
        foreach (SwimSensorReport.Moment m in r.Moments)
        {
            m.Pictures.Add(new KeyValuePair<string, byte[]>("Κοντάρι πάνω", Picture(false, m.Time)));
            m.Pictures.Add(new KeyValuePair<string, byte[]>("Κοντάρι κάτω", Picture(true, m.Time)));
        }
        return SwimSensorReport.Html(r);
    }

    public static string ReportHtml(SynthAttempt[] day, int current)
    {
        SwimSensorReport.Report r = new SwimSensorReport.Report
        {
            Who = "Αθλητής Δείγμα",
            Club = "Όμιλος Δείγμα",
            What = "ελεύθερο με εκκίνηση",
            Equipment = "Αισθητήρας στη λεκάνη, 208 Hz",
            Video = "Κοντάρι πάνω · Κοντάρι κάτω",
            Footer = "Kinovea Swim  ·  φανταστικά δεδομένα: ο αθλητής, ο όμιλος και οι τιμές είναι παραδείγματα"
        };
        DateTime t0 = new DateTime(2026, 12, 7, 17, 28, 0);
        for (int k = 0; k < day.Length; k++)
            r.Day.Add(SwimSensorReport.Attempt.Of(Run(day[k], true), day[k].Signal, k + 1, t0.AddMinutes(6 * k)));
        r.Current = r.Day[current];
        r.Moments = SwimSensorReport.Moments(r.Current);
        foreach (SwimSensorReport.Moment m in r.Moments)
        {
            m.Pictures.Add(new KeyValuePair<string, byte[]>("Κοντάρι πάνω", Picture(false, m.Time)));
            m.Pictures.Add(new KeyValuePair<string, byte[]>("Κοντάρι κάτω", Picture(true, m.Time)));
        }
        return SwimSensorReport.Html(r);
    }

    /// <summary>A fictional picture of a camera over or under the water (a swimmer as a dark capsule), as JPEG.</summary>
    static byte[] Picture(bool under, double t)
    {
        using (System.Drawing.Bitmap b = new System.Drawing.Bitmap(640, 360))
        {
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                System.Drawing.Color top = under ? System.Drawing.Color.FromArgb(40, 120, 150) : System.Drawing.Color.FromArgb(30, 44, 60);
                System.Drawing.Color bottom = under ? System.Drawing.Color.FromArgb(12, 50, 80) : System.Drawing.Color.FromArgb(30, 100, 130);
                using (System.Drawing.Drawing2D.LinearGradientBrush back = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.Rectangle(0, 0, 640, 360), top, bottom, 90f))
                    g.FillRectangle(back, 0, 0, 640, 360);
                using (System.Drawing.Pen lane = new System.Drawing.Pen(System.Drawing.Color.FromArgb(200, 60, 60), 6))
                    g.DrawLine(lane, 0, under ? 330 : 250, 640, under ? 330 : 250);
                float x = (float)(120 + 60 * Math.Sin(t)), y = under ? 170 : 200;
                using (System.Drawing.SolidBrush body = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(20, 28, 38)))
                {
                    g.FillEllipse(body, x, y, 300, 46);
                    g.FillEllipse(body, x + 290, y - 6, 52, 52);
                }
            }

            using (MemoryStream m = new MemoryStream())
            {
                b.Save(m, System.Drawing.Imaging.ImageFormat.Jpeg);
                return m.ToArray();
            }
        }
    }

    public static double RollPeak(SynthAttempt s, SwimImuAnalysis a, bool max)
    {
        double best = max ? double.MinValue : double.MaxValue;
        for (int i = 0; i < s.T.Length; i++)
        {
            if (s.T[i] < s.Breakout + 1 || s.T[i] > s.Touch - 0.3) continue;
            best = max ? Math.Max(best, a.Roll[i]) : Math.Min(best, a.Roll[i]);
        }
        return best;
    }

    /// <summary>(2.55.0) «Όλα μαζί»: the drawing of moment t as the program draws it over the cameras (its page, from its own
    /// classes), with the start of the common part of the views and the places of the cameras.</summary>
    public static System.Drawing.Bitmap TogetherDrawing(SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, double horn, string style,
        double start, string way, double t, out double from, out System.Drawing.Rectangle[] cameras)
    {
        return TogetherDrawing(take, views, recording, horn, style, start, way, t, null, out from, out cameras);
    }

    /// <summary>
    /// (2.56.12) The part of the views «όλα μαζί» is made of: from a little before the signal (TrimBefore) to a little after the last
    /// click (TrimAfter; none: to the end), as SwimTakeTogether.MakeFrom cuts it.
    /// </summary>
    public static void Trim(double horn, double start, IList<KeyValuePair<double, double>> marks, ref double from, ref double to)
    {
        if (double.IsNaN(horn) || double.IsNaN(start))
            return;

        double s0 = horn - start - SwimTakeTogether.TrimBefore;
        if (s0 > from && s0 < to - 2)
            from = s0;
        if (marks != null && marks.Count > 0)
        {
            double e = marks.Max(m => m.Key) - start + SwimTakeTogether.TrimAfter;
            if (e > from + 2 && e < to)
                to = e;
        }
    }

    /// <summary>(2.55.7) The same with the distances clicked on the clock of the sensor (null: none, the change of the speed).</summary>
    public static System.Drawing.Bitmap TogetherDrawing(SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, double horn, string style,
        double start, string way, double t, IList<KeyValuePair<double, double>> marks, out double from, out System.Drawing.Rectangle[] cameras)
    {
        double to;
        if (!SwimTakeComposite.Common(views, out from, out to))
            throw new InvalidOperationException("the views have no common part");
        Trim(horn, start, marks, ref from, ref to);
        Type pt = typeof(SwimTakeTogether).Assembly.GetType("Kinovea.ScreenManager.TogetherPage", true);
        object page = Activator.CreateInstance(pt, new object[] { take, views, from, to - from });
        try
        {
            pt.GetMethod("SetSensor", new Type[] { typeof(SwimImuRecording), typeof(string), typeof(double), typeof(double), typeof(string), typeof(IList<KeyValuePair<double, double>>) })
                .Invoke(page, new object[] { recording, style, horn, start, way, marks });
            TogetherLayout layout = (TogetherLayout)pt.GetProperty("Layout").GetValue(page, null);
            cameras = layout.Cameras.ToArray();
            System.Drawing.Bitmap b = new System.Drawing.Bitmap(SwimTakeTogether.Width, SwimTakeTogether.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            pt.GetMethod("Draw").Invoke(page, new object[] { b, t });
            return b;
        }
        finally
        {
            ((IDisposable)page).Dispose();
        }
    }

    /// <summary>(2.56.8) The distances of a fictional attempt on the clock of its sensor: the head at 5/10/15/20 m, the touch as the head at 24.3 m.</summary>
    public static IList<KeyValuePair<double, double>> MarksOf(SynthAttempt s)
    {
        List<KeyValuePair<double, double>> m = new List<KeyValuePair<double, double>>(s.Splits);
        m.Add(new KeyValuePair<double, double>(s.Touch, 24.3));
        return m;
    }

    /// <summary>
    /// (2.56.8) The window of the data with fictional attempts of an athlete on a day (the last one open), all shown, then with the first
    /// hidden by its button: the pixels of the colour of each other attempt on its speed (ok: the first there, then gone; the second
    /// there both times).
    /// </summary>
    public static string DayPictures(SynthAttempt[] day, string fileAll, string fileOff, out bool ok)
    {
        List<SwimImuRecording> recs = new List<SwimImuRecording>();
        List<double> horns = new List<double>();
        List<IList<KeyValuePair<double, double>>> marks = new List<IList<KeyValuePair<double, double>>>();
        foreach (SynthAttempt s in day)
        {
            recs.Add(new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6", Calibrated = true });
            horns.Add(s.Signal);
            marks.Add(MarksOf(s));
        }

        FormSwimSensorResults.PictureDay(recs, horns, marks, "fs", "Αθλητής Δείγμα", new int[0], fileAll);
        FormSwimSensorResults.PictureDay(recs, horns, marks, "fs", "Αθλητής Δείγμα", new[] { 1 }, fileOff);
        System.Drawing.Rectangle speed = new System.Drawing.Rectangle(24, 374, 1198, 326);
        int violetAll = ColourCount(fileAll, 183, 156, 255, 40, speed), violetOff = ColourCount(fileOff, 183, 156, 255, 40, speed);
        int coralAll = ColourCount(fileAll, 255, 159, 107, 40, speed), coralOff = ColourCount(fileOff, 255, 159, 107, 40, speed);
        ok = violetAll > 300 && violetOff < 40 && coralAll > 300 && coralOff > 300;
        return string.Format("the 1st (violet) on the speed {0} px, hidden by its button {1} px; the 2nd (coral) {2} / {3} px", violetAll, violetOff, coralAll, coralOff);
    }

    /// <summary>(2.56.9) The window of the data with fictional attempts of an athlete on a day (the last one open), those numbered in
    /// `hidden` (from 1) hidden by their buttons.</summary>
    public static void DayPicture(SynthAttempt[] day, string file, int[] hidden)
    {
        List<SwimImuRecording> recs = new List<SwimImuRecording>();
        List<double> horns = new List<double>();
        List<IList<KeyValuePair<double, double>>> marks = new List<IList<KeyValuePair<double, double>>>();
        foreach (SynthAttempt s in day)
        {
            recs.Add(new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6", Calibrated = true });
            horns.Add(s.Signal);
            marks.Add(MarksOf(s));
        }

        FormSwimSensorResults.PictureDay(recs, horns, marks, "fs", "Αθλητής Δείγμα", hidden ?? new int[0], file);
    }

    /// <summary>(2.56.8) The pixels of a picture in a rectangle within `tolerance` of a colour (each of red, green, blue).</summary>
    public static int ColourCount(string file, int r, int g, int b, int tolerance, System.Drawing.Rectangle area)
    {
        using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(file))
            return ColourCount(bmp, r, g, b, tolerance, area);
    }

    public static int ColourCount(System.Drawing.Bitmap bmp, int r, int g, int b, int tolerance, System.Drawing.Rectangle area)
    {
        int count = 0;
        for (int y = Math.Max(0, area.Top); y < Math.Min(bmp.Height, area.Bottom); y++)
        {
            for (int x = Math.Max(0, area.Left); x < Math.Min(bmp.Width, area.Right); x++)
            {
                System.Drawing.Color c = bmp.GetPixel(x, y);
                if (c.A > 128 && Math.Abs(c.R - r) <= tolerance && Math.Abs(c.G - g) <= tolerance && Math.Abs(c.B - b) <= tolerance)
                    count++;
            }
        }

        return count;
    }

    /// <summary>(2.56.8) «Όλα μαζί»: the drawing of moment t with other attempts of the athlete before this one under it.</summary>
    public static System.Drawing.Bitmap TogetherDrawingDay(SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, double horn, string style,
        double start, string way, double t, IList<KeyValuePair<double, double>> marks, SynthAttempt[] before, out double from, out System.Drawing.Rectangle[] cameras)
    {
        double to;
        if (!SwimTakeComposite.Common(views, out from, out to))
            throw new InvalidOperationException("the views have no common part");
        Trim(horn, start, marks, ref from, ref to);
        Type pt = typeof(SwimTakeTogether).Assembly.GetType("Kinovea.ScreenManager.TogetherPage", true);
        object page = Activator.CreateInstance(pt, new object[] { take, views, from, to - from });
        try
        {
            pt.GetMethod("SetSensor", new Type[] { typeof(SwimImuRecording), typeof(string), typeof(double), typeof(double), typeof(string), typeof(IList<KeyValuePair<double, double>>) })
                .Invoke(page, new object[] { recording, style, horn, start, way, marks });
            List<SwimImuRecording> recs = new List<SwimImuRecording>();
            List<double> horns = new List<double>();
            List<IList<KeyValuePair<double, double>>> mk = new List<IList<KeyValuePair<double, double>>>();
            foreach (SynthAttempt s in before)
            {
                recs.Add(new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6", Calibrated = true });
                horns.Add(s.Signal);
                mk.Add(MarksOf(s));
            }

            pt.GetMethod("SetOthersFrom").Invoke(page, new object[] { recs, horns, mk, style });
            TogetherLayout layout = (TogetherLayout)pt.GetProperty("Layout").GetValue(page, null);
            cameras = layout.Cameras.ToArray();
            System.Drawing.Bitmap b = new System.Drawing.Bitmap(SwimTakeTogether.Width, SwimTakeTogether.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            pt.GetMethod("Draw").Invoke(page, new object[] { b, t });
            return b;
        }
        finally
        {
            ((IDisposable)page).Dispose();
        }
    }

    /// <summary>(2.55.0) Four frames of a known pattern (4 × 2 RGBA) through the ffmpeg of the program and back as they are: from the
    /// standard input of a process of .NET (how «όλα μαζί» sent its drawing at first; with or without -nostdin) or from a named pipe of
    /// its own (as now). Where the pattern starts in what comes back, and its first bytes.</summary>
    public static string PipeProbe(string ffmpeg, string folder, string way, out bool ok)
    {
        ok = false;
        bool named = way == "named";
        string raw = Path.Combine(folder, "probe-" + way + ".raw");
        string pipe = "kinovea_swim_probe_" + Guid.NewGuid().ToString("N");
        string input = named ? "\"\\\\.\\pipe\\" + pipe + "\"" : "pipe:0";
        System.Diagnostics.ProcessStartInfo info = new System.Diagnostics.ProcessStartInfo(ffmpeg,
            "-hide_banner " + (way == "stdin" ? "" : "-nostdin ") + "-loglevel error -y -f rawvideo -pix_fmt rgba -s 4x2 -framerate 25 -i " + input + " -f rawvideo -pix_fmt rgba \"" + raw + "\"");
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardInput = !named;
        info.RedirectStandardError = true;
        byte[] frame = new byte[32];
        for (int i = 0; i < frame.Length; i++)
            frame[i] = (byte)(i * 7 + 1);

        System.IO.Pipes.NamedPipeServerStream server = named ? new System.IO.Pipes.NamedPipeServerStream(pipe, System.IO.Pipes.PipeDirection.Out, 1,
            System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous) : null;
        try
        {
            using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(info))
            {
                System.Threading.Tasks.Task<string> errors = p.StandardError.ReadToEndAsync();
                string encoding = "";
                Stream s;
                if (named)
                {
                    IAsyncResult c = server.BeginWaitForConnection(null, null);
                    if (!c.AsyncWaitHandle.WaitOne(20000))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        return way + ": the pipe not opened by ffmpeg · " + (errors.Wait(5000) ? errors.Result.Trim() : "");
                    }

                    server.EndWaitForConnection(c);
                    s = server;
                }
                else
                {
                    encoding = p.StandardInput.Encoding.WebName + " (its preamble " + p.StandardInput.Encoding.GetPreamble().Length + " bytes), ";
                    s = p.StandardInput.BaseStream;
                }

                for (int k = 0; k < 4; k++)
                    s.Write(frame, 0, frame.Length);

                if (named)
                {
                    try { server.WaitForPipeDrain(); }
                    catch (IOException) { }
                }

                s.Close();
                p.WaitForExit(20000);
                byte[] got = File.Exists(raw) ? File.ReadAllBytes(raw) : new byte[0];
                int at = -1;
                for (int o = 0; o + 8 <= got.Length && at < 0; o++)
                {
                    bool same = true;
                    for (int j = 0; j < 8 && same; j++)
                        same = got[o + j] == frame[j];
                    if (same)
                        at = o;
                }

                ok = at == 0 && got.Length == 4 * frame.Length;
                string head = string.Join(" ", got.Take(6).Select(b => b.ToString("X2")).ToArray());
                string err = errors.Wait(5000) ? errors.Result.Trim() : "";
                return string.Format("{0}: {1}{2} bytes back of {3}, the pattern at byte {4}, the first bytes {5}{6}", way, encoding, got.Length, 4 * frame.Length, at, head, err.Length > 0 ? " · " + err : "");
            }
        }
        finally
        {
            if (server != null)
                server.Dispose();
        }
    }

    static byte[] Pixels(System.Drawing.Bitmap b)
    {
        System.Drawing.Rectangle r = new System.Drawing.Rectangle(0, 0, b.Width, b.Height);
        System.Drawing.Imaging.BitmapData d = b.LockBits(r, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            byte[] p = new byte[b.Width * b.Height * 4];
            for (int y = 0; y < b.Height; y++)
                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(d.Scan0, y * d.Stride), p, y * b.Width * 4, b.Width * 4);
            return p;
        }
        finally
        {
            b.UnlockBits(d);
        }
    }

    static double Luma(byte[] p, int i) { return 0.299 * p[i + 2] + 0.587 * p[i + 1] + 0.114 * p[i]; }

    /// <summary>(2.55.0) «Όλα μαζί»: the colours of the drawing in the picture of the video at the same moment, through the ffmpeg of
    /// the program: its opaque bright parts keep their brightness, its amber stays amber (red over blue), and its half transparent
    /// boxes over the main camera mix with it as their transparency says (camera: the picture of the main camera then, at its size).</summary>
    public static string TogetherColours(System.Drawing.Bitmap drawing, System.Drawing.Bitmap video, System.Drawing.Bitmap camera, System.Drawing.Rectangle main, out bool ok)
    {
        return TogetherColours(drawing, video, camera, main, 20000, out ok);
    }

    /// <summary>As above, with the least half transparent pixels over the camera to judge (a pole: only the chips are over it).</summary>
    public static string TogetherColours(System.Drawing.Bitmap drawing, System.Drawing.Bitmap video, System.Drawing.Bitmap camera, System.Drawing.Rectangle main, int minMix, out bool ok)
    {
        ok = false;
        if (video.Width != drawing.Width || video.Height != drawing.Height || camera.Width != main.Width || camera.Height != main.Height)
            return string.Format("sizes: drawing {0}x{1}, video {2}x{3}, camera {4}x{5} (main {6}x{7})", drawing.Width, drawing.Height, video.Width, video.Height, camera.Width, camera.Height, main.Width, main.Height);

        byte[] d = Pixels(drawing), v = Pixels(video), c = Pixels(camera);
        int w = drawing.Width, h = drawing.Height;
        double brightD = 0, brightV = 0, warmD = 0, warmV = 0, mixE = 0, mixV = 0, mixC = 0;
        int bright = 0, warm = 0, mix = 0;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int alpha = d[i + 3];
                if (alpha == 255)
                {
                    double l = Luma(d, i);
                    if (l > 110) { brightD += l; brightV += Luma(v, i); bright++; }
                    if (d[i + 2] - d[i] > 90) { warmD += d[i + 2] - d[i]; warmV += v[i + 2] - v[i]; warm++; }
                }
                else if (alpha >= 180 && alpha <= 230 && main.Contains(x, y))
                {
                    int j = ((y - main.Y) * camera.Width + (x - main.X)) * 4;
                    double k = alpha / 255.0, lc = Luma(c, j);
                    mixE += k * Luma(d, i) + (1 - k) * lc;
                    mixV += Luma(v, i);
                    mixC += lc;
                    mix++;
                }
            }
        }

        if (bright < 2000 || warm < 500 || mix < minMix)
            return string.Format("too few pixels to judge: bright {0}, amber {1}, half transparent {2}", bright, warm, mix);

        brightD /= bright; brightV /= bright; warmD /= warm; warmV /= warm; mixE /= mix; mixV /= mix; mixC /= mix;
        ok = Math.Abs(brightV - brightD) < 20 && warmV > 0.25 * warmD && Math.Abs(mixV - mixE) < 12;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "the colours of the drawing in the video: bright parts {0:0} → {1:0} ({2} px), amber red−blue {3:0} → {4:0} ({5} px), the half transparent boxes over the camera {6:0} expected → {7:0} ({8} px; the camera beneath {9:0})",
            brightD, brightV, bright, warmD, warmV, warm, mixE, mixV, mix, mixC);
    }

    /// <summary>(2.55.6) A recording of the sensor with its clock anchored to the time of day: its second 0 at `utc`.</summary>
    public static SwimImuRecording WithAnchor(SynthAttempt s, DateTime utc)
    {
        SwimImuRecording r = Recording(s);
        long micros = (utc.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10;
        r.Anchors.Add(new KeyValuePair<long, long>(0, micros));
        return r;
    }

    /// <summary>
    /// (2.55.6) The sensor on the cameras by their measured starts (as on 10.12.2026, fictional): a HERO9 and a HERO12 lined up by their
    /// motion, the HERO12 a second late; a single camera a second late (its end after the stop tells); a camera lined up by the clocks
    /// not taken; the horn heard where the clock puts it, a beep of a camera at its start not taken; the horns heard kept with the log
    /// (the fractions of a second of the companion kept).
    /// </summary>
    public static string ClockChecks(string folder, out bool ok)
    {
        System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
        List<string> bad = new List<string>();
        DateTime t0 = new DateTime(2026, 12, 10, 15, 25, 45, 561, DateTimeKind.Local);
        SwimImuRecording rec = new SwimImuRecording();
        long anchor = (t0.AddSeconds(0.2).ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10;
        rec.Anchors.Add(new KeyValuePair<long, long>(10000, anchor));
        SwimTake take = new SwimTake { Start = t0, Stop = t0.AddSeconds(16.259) };
        take.Cameras.Add(new SwimTakeCamera { Alias = "Πάνω", Model = "HERO9 Black", StartOffset = 0.77 });
        take.Cameras.Add(new SwimTakeCamera { Alias = "Κάτω", Model = "HERO12 Black", StartOffset = 1.60 });
        string camera;
        List<SwimCompositeView> two = new List<SwimCompositeView>
        {
            new SwimCompositeView { Camera = "Πάνω", StartOffset = 0.77, Offset = 0, Way = "first", Duration = 15.60, Sound = true },
            new SwimCompositeView { Camera = "Κάτω", StartOffset = 1.60, Offset = 0.20, Way = "motion", Duration = 15.90 }
        };
        double both = SwimTakeTogether.SensorAtFirstByClock(take, two, rec, out camera);
        string text = "two cameras " + both.ToString("0.000", ci) + " s (" + camera + ")";
        if (Math.Abs(both - 10.315) > 1e-6 || camera != "Πάνω")
            bad.Add(text + " instead of 10.315 (Πάνω: 0.77 − 0.255)");

        List<SwimCompositeView> single = new List<SwimCompositeView> { new SwimCompositeView { Camera = "Κάτω", StartOffset = 1.60, Offset = 0, Way = "first", Duration = 15.90 } };
        double one = SwimTakeTogether.SensorAtFirstByClock(take, single, rec, out camera);
        text += ", one camera a second late " + one.ToString("0.000", ci) + " s";
        if (Math.Abs(one - 10.159) > 1e-6)
            bad.Add("one camera a second late: " + one.ToString("0.000", ci) + " instead of 10.159 (its end: 16.259 + 0.3 − 15.90 − 0.30)");

        List<SwimCompositeView> byClocks = new List<SwimCompositeView>
        {
            new SwimCompositeView { Camera = "Πάνω", StartOffset = 0.77, Offset = 0, Way = "first", Duration = 15.60 },
            new SwimCompositeView { Camera = "Κάτω", StartOffset = 0.30, Offset = 0.0, Way = "start", Duration = 15.90 }
        };
        double clocks = SwimTakeTogether.SensorAtFirstByClock(take, byClocks, rec, out camera);
        if (Math.Abs(clocks - 10.315) > 1e-6)
            bad.Add("a camera lined up by the clocks taken: " + clocks.ToString("0.000", ci));

        double late = SwimTakeTogether.Late(new double[] { 0.92, 6.10 }, new double[] { 30, 20 }, new double[] { 302.143 }, 296.732);
        double none = SwimTakeTogether.Late(new double[] { 0.92 }, new double[] { 30 }, new double[] { 302.143 }, 296.732);
        double first = SwimTakeTogether.Late(new double[] { 1.95 }, new double[] { 12 }, new double[] { 298.0, 302.143 }, 296.732);
        text += ", the horn heard " + late.ToString("0.000", ci) + " s late (the beep of a camera at 0.92 s not taken)";
        if (Math.Abs(late - 0.689) > 1e-9 || !double.IsNaN(none) || Math.Abs(first - 0.682) > 1e-9)
            bad.Add("the horn heard: " + late.ToString("0.000", ci) + " / " + none.ToString("0.000", ci) + " / " + first.ToString("0.000", ci) + " instead of 0.689 / NaN / 0.682");

        string log = Path.Combine(folder, "clock_Αισθητήρας.sbem");
        string companion = Path.ChangeExtension(log, ".json");
        File.WriteAllText(companion, "{\n  \"format\": \"Kinovea Swim motion sensor 1\",\n  \"hornsUtc\": [\n    \"2026-12-10T13:31:05.2929680Z\"\n  ]\n}", new System.Text.UTF8Encoding(false));
        SwimSensorTrack.KeepLate(log, 0.689);
        string a1 = File.ReadAllText(companion);
        SwimSensorTrack.KeepLate(log, 0.689);
        string a2 = File.ReadAllText(companion);
        SwimSensorTrack.KeepLate(log, 0.7);
        string a3 = File.ReadAllText(companion);
        bool kept = a1.Contains("2026-12-10T13:31:05.9819680Z") && a1.Contains("\"hornLate\": 0.689") && a1.Contains("2026-12-10T13:31:05.2929680Z") &&
            a2.Contains("2026-12-10T13:31:05.9819680Z") && a3.Contains("2026-12-10T13:31:05.9929680Z") && a3.Contains("\"hornLate\": 0.7");
        text += ", the horns heard kept with the log" + (kept ? "" : " NOT");
        if (!kept)
            bad.Add("the horns heard with the log: " + a3.Replace("\r", "").Replace("\n", " "));

        ok = bad.Count == 0;
        return ok ? text : string.Join("; ", bad);
    }

    /// <summary>(2.56.0) The pixels of a picture within `tol` of a colour (each of its red, green and blue).</summary>
    public static int CountNear(System.Drawing.Bitmap bmp, int r, int g, int b, int tol)
    {
        System.Drawing.Rectangle all = new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height);
        System.Drawing.Imaging.BitmapData data = bmp.LockBits(all, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            byte[] px = new byte[data.Stride * bmp.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
            int n = 0;
            for (int y = 0; y < bmp.Height; y++)
            {
                for (int x = 0; x < bmp.Width; x++)
                {
                    int i = y * data.Stride + 4 * x;
                    if (Math.Abs(px[i + 2] - r) <= tol && Math.Abs(px[i + 1] - g) <= tol && Math.Abs(px[i] - b) <= tol)
                        n++;
                }
            }

            return n;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    /// <summary>(2.55.6) SensorAtFirst of a recording with its measured starts: the time, the way, the horns heard, the camera.</summary>
    public static string ByStarts(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording rec, double logged, out double start, out string way, out double heard)
    {
        List<double> h;
        string camera;
        start = SwimTakeTogether.SensorAtFirst(ffmpeg, take, views, rec, new List<double> { logged }, System.Threading.CancellationToken.None, out way, out h, out camera);
        heard = h != null && h.Count == 1 ? h[0] : double.NaN;
        return camera;
    }
}

/// <summary>(2.57.1) The checks of the peaks of the speed chosen on its chart (SwimSpeedPicks, SwimSensorPicks).</summary>
public static class PickChecks
{
    static string R(double v)
    {
        return Math.Round(v, 3).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A curve of 2.3 peaks a second (1.80 ± 0.25 m/s) with a ripple of 0.04 m/s at 20 Hz, from 0 to 5.90 s (100 a second).</summary>
    public static void Curve(out double[] t, out double[] v)
    {
        int n = 591;
        t = new double[n];
        v = new double[n];
        for (int i = 0; i < n; i++)
        {
            t[i] = i / 100.0;
            v[i] = 1.8 + 0.25 * Math.Sin(2 * Math.PI * 2.3 * t[i]) + 0.02 * Math.Sin(2 * Math.PI * 20 * t[i]);
        }
    }

    /// <summary>The peaks of the curve (14 at (0.25 + k) / 2.3 s, its 13 troughs between them; the ripple no peak); of two peaks 0.08 s apart the higher.</summary>
    public static string Peaks(out bool ok)
    {
        double[] t, v;
        Curve(out t, out v);
        List<int> peaks, troughs;
        SwimSpeedPicks.Extrema(t, v, 0, t.Length - 1, out peaks, out troughs);
        double worst = 0;
        for (int k = 0; k < peaks.Count; k++)
            worst = Math.Max(worst, Math.Abs(t[peaks[k]] - (0.25 + k) / 2.3));

        double[] t2 = new double[301], v2 = new double[301];
        for (int i = 0; i < t2.Length; i++)
        {
            t2[i] = i / 100.0;
            v2[i] = 1.5 + 0.5 * Math.Exp(-Math.Pow((t2[i] - 1.0) / 0.02, 2)) + 0.4 * Math.Exp(-Math.Pow((t2[i] - 1.08) / 0.02, 2));
        }

        List<int> near, nearT;
        SwimSpeedPicks.Extrema(t2, v2, 0, t2.Length - 1, out near, out nearT);
        ok = peaks.Count == 14 && troughs.Count == 13 && worst < 0.03 && near.Count == 1 && Math.Abs(t2[near[0]] - 1.0) < 0.011;
        return peaks.Count + " peaks (14), " + troughs.Count + " troughs (13), at most " + R(worst) + " s from the true ones; two peaks 0.08 s apart: " +
            near.Count + " (1, the higher)";
    }

    /// <summary>A part of 1.0–3.0 s: its 4 peaks, 5 troughs, their means, the mean speed, the rhythm; a peak further; a peak left out and back.</summary>
    public static string Part(out bool ok)
    {
        double[] t, v;
        Curve(out t, out v);
        List<int> peaks, troughs;
        SwimSpeedPicks.Extrema(t, v, 0, t.Length - 1, out peaks, out troughs);
        SwimSpeedPick pick = new SwimSpeedPick { From = 1.0, To = 3.0 };
        SwimSpeedPickResult r = SwimSpeedPicks.Measure(t, v, peaks, troughs, pick);
        bool okR = r.Peaks.Count == 4 && r.Kept.Count == 4 && r.Troughs.Count == 5 && Math.Abs(r.MeanPeaks - 2.05) < 0.03 && Math.Abs(r.MeanTroughs - 1.55) < 0.03 &&
            Math.Abs(r.MeanSpeed - 1.79) < 0.02 && Math.Abs(r.Rate - 2.3) < 0.06;

        SwimSpeedPick next = SwimSpeedPicks.Shift(t, peaks, pick, 1);
        SwimSpeedPickResult rn = SwimSpeedPicks.Measure(t, v, peaks, troughs, next);
        bool okN = !ReferenceEquals(next, pick) && rn.Peaks.Count == 4 && Math.Abs(t[rn.Peaks[0]] - 4.25 / 2.3) < 0.02 && Math.Abs(next.To - next.From - 2.0) < 0.03;
        bool okEdge = ReferenceEquals(SwimSpeedPicks.Shift(t, peaks, pick, -4), pick) && !ReferenceEquals(SwimSpeedPicks.Shift(t, peaks, pick, -3), pick);

        double second = t[r.Peaks[1]];
        pick.Toggle(second);
        SwimSpeedPickResult ro = SwimSpeedPicks.Measure(t, v, peaks, troughs, pick);
        bool okOut = pick.IsOut(second) && ro.Peaks.Count == 4 && ro.Kept.Count == 3 && Math.Abs(ro.Rate - r.Rate) < 1e-9 &&
            Math.Abs(ro.MeanPeaks - (v[r.Peaks[0]] + v[r.Peaks[2]] + v[r.Peaks[3]]) / 3) < 1e-9;
        pick.Toggle(second + 0.03);
        bool okBack = !pick.IsOut(second) && SwimSpeedPicks.Measure(t, v, peaks, troughs, pick).Kept.Count == 4;
        ok = okR && okN && okEdge && okOut && okBack;
        return "1.0–3.0 s: " + r.Peaks.Count + " peaks (4), " + r.Troughs.Count + " troughs (5), their means " + R(r.MeanPeaks) + " / " + R(r.MeanTroughs) +
            " m/s (2.05 / 1.55), the speed " + R(r.MeanSpeed) + " (1.79), " + R(r.Rate) + " a second (2.3); a peak further from " + R(next.From) + " s, its first peak at " +
            R(rn.Peaks.Count > 0 ? t[rn.Peaks[0]] : double.NaN) + " s (1.848) [" + okN + "]; the ends of the peaks kept [" + okEdge + "]; the 2nd left out: " + ro.Kept.Count +
            " kept, the rhythm the same [" + okOut + "]; a click again takes it back [" + okBack + "]";
    }

    /// <summary>The parts kept of an attempt with the settings: read again as kept, then forgotten.</summary>
    public static string Store(out bool ok)
    {
        string key = "ci-picks-" + Guid.NewGuid().ToString("N");
        SwimSpeedPick a = new SwimSpeedPick { From = 1.0, To = 3.0 };
        a.Out.Add(1.85);
        SwimSpeedPick b = new SwimSpeedPick { From = 3.2, To = 5.0 };
        SwimSensorPicks.Set(key, new List<SwimSpeedPick> { a, b });
        SwimSensorPicks.Reload();
        List<SwimSpeedPick> back = SwimSensorPicks.Of(key);
        bool same = back.Count == 2 && back[0].Same(a) && back[0].Out.Count == 1 && back[0].IsOut(1.85) && back[1].Same(b) && back[1].Out.Count == 0;
        back[0].From = 0.5;
        bool copies = SwimSensorPicks.Of(key)[0].Same(a);
        SwimSensorPicks.Set(key, new List<SwimSpeedPick>());
        SwimSensorPicks.Reload();
        bool gone = SwimSensorPicks.Of(key).Count == 0;
        ok = same && copies && gone;
        return "read again " + back.Count + " (2) as kept [" + same + "], copies given [" + copies + "], forgotten [" + gone + "]";
    }

    /// <summary>The window with two parts kept and one chosen on the speed of a fictional attempt, then without the one chosen.</summary>
    public static string Pictures(SynthAttempt s, string file, string fileKept)
    {
        SwimImuRecording rec = new SwimImuRecording { Time = s.T, Acc = s.Acc, Gyro = s.Gyro, Stream = "MeasIMU6", Calibrated = true };
        return FormSwimSensorResults.PicturePicks(rec, s.Signal, SynthSwim.MarksOf(s), "fs", "Αθλητής Δείγμα", file, fileKept);
    }
}
'@

  # (2.56.11) The log started while the swimmer still moved (14.12.2026): the orientation from the stillness before the start; the
  # start of the swimmer after a horn (the horn heard is taken by it, and the lateness of the speaker learned only from it).
  try {
    $sw0 = [SynthSwim]::Make($false, 4, 0.7, [double[]]@(0.0, 0.0, 0.0))
    $anW = [SynthSwim]::RunWalkedBefore($sw0)
    $rmsW = [SynthSwim]::SpeedRmsAtTimes($sw0, $anW)
    Check ($rmsW -lt 0.09) ('a log started 4 s before the stillness (the sensor tilted 60° and turned back): the speed within ' + (R2 $rmsW) + ' m/s of the truth (rms)')
    $startBad = [SynthSwim]::StartChecks($sw0)
    Check ($startBad -eq '') ('the start after a horn: ' + $(if ($startBad -eq '') { 'at the horn of the dive, not in the swim, not with the swimmer still' } else { $startBad }))
  } catch { Check $false ('the orientation from the stillness, the start after a horn: ' + (Cause $_.Exception)) }

  foreach ($case in @(@{ name = 'a dive, a steady gyroscope'; push = $false; seed = 4; yaw = 0.7; drift = @(0.0, 0.0, 0.0) },
                      @{ name = 'a dive, its gyroscope drifting 0.3 °/s'; push = $false; seed = 9; yaw = -2.0; drift = @(0.3, -0.3, 0.3) },
                      @{ name = 'a push from the wall'; push = $true; seed = 6; yaw = -0.4; drift = @(0.3, -0.3, 0.3) })) {
    $s = [SynthSwim]::Make($case.push, $case.seed, $case.yaw, [double[]]$case.drift)
    $an = [SynthSwim]::Run($s, $true)
    $rms = [SynthSwim]::SpeedRms($s, $an)
    $nS = $an.Strokes.Count
    $mx = [SynthSwim]::RollPeak($s, $an, $true); $mn = [SynthSwim]::RollPeak($s, $an, $false)
    Check ($rms -lt 0.09) ($case.name + ' with the distances of the video: the speed of the hips within ' + (R2 $rms) + ' m/s of the truth (rms, entry→touch)')
    Check ([Math]::Abs($an.Motion - $s.Reaction) -lt 0.06) ('  the first movement ' + (R2 $an.Motion) + ' s (truth ' + (R2 $s.Reaction) + ')')
    if (-not $case.push) {
      Check ([Math]::Abs($an.Release - $s.Release) -lt 0.02 -and [Math]::Abs($an.Entry - $s.Entry) -lt 0.02) ('  the flight at 0 g: release ' + (R2 $an.Release) + ', entry ' + (R2 $an.Entry) + ' s (truth ' + (R2 $s.Release) + ', ' + (R2 $s.Entry) + ')')
    }
    Check ([Math]::Abs($an.Breakout - $s.Breakout) -lt 0.2) ('  the breakout ' + (R2 $an.Breakout) + ' s (truth ' + (R2 $s.Breakout) + ')')
    Check ([Math]::Abs($nS - $s.TrueStrokes) -le 1) ('  the strokes from the roll: ' + $nS + ' (truth ' + $s.TrueStrokes + '), rate ' + (R2 $an.StrokeRate) + ' a minute (truth 48)')
    Check ([Math]::Abs($an.StrokeRate - 48) -lt 2) ('  the rate of the clean swim: ' + (R2 $an.StrokeRate) + ' cycles a minute')
    Check ([Math]::Abs($mx - 38) -lt 2.5 -and [Math]::Abs($mn + 33) -lt 2.5) ('  the roll of the hips: ' + (R2 $mx) + '° / ' + (R2 $mn) + '° (truth 38 / −33)')
    Check ([Math]::Abs($an.Touch - $s.Touch) -lt 0.05) ('  the touch ' + (R2 $an.Touch) + ' s (truth ' + (R2 $s.Touch) + ')')
    if (-not $case.push) {
      Check ($an.Kicks.Count -ge 4 -and $an.Kicks.Count -le 6) ('  the kicks under the water: ' + $an.Kicks.Count + ' (truth 5)')
    }
    $cov = [SynthSwim]::Coverage($s, $an)
    Check ($cov -ge 0.9 -and $an.SpeedError -gt 0 -and $an.SpeedError -lt 0.2) ('  the band of the speed: ±' + (R2 $an.SpeedError) + ' m/s (1 σ), the truth within 2 σ in ' + [Math]::Round($cov * 100) + ' % of the samples; the head ' + (R2 $an.HeadOffset) + ' m ahead (truth 1)')
    # (2.55.7) The sensor alone takes no distance for granted (no 25 m at the touch): no speed, no distance; its change of the speed as
    # the truth at the point of the sensor.
    $alone = [SynthSwim]::Run($s, $false)
    $trueChange = 0.0
    $rmsC = [SynthSwim]::ChangeRms($s, $alone, [ref]$trueChange)
    Check (-not $alone.SpeedKnown -and [double]::IsNaN($alone.MaxSpeed) -and [double]::IsNaN($alone.CycleLength) -and [double]::IsNaN($alone.SpeedError) -and @($alone.Notes | Where-Object { "$_" -like '*no distance of the video*' }).Count -eq 1) ('  with the sensor alone: no speed, no distance (none taken for granted)')
    Check ($rmsC -lt 0.6) ('  with the sensor alone: how the speed changes within ' + (R2 $rmsC) + ' m/s² of the truth at the sensor (rms; the truth itself ' + (R2 $trueChange) + ' m/s²)')
    if (-not $case.push) {
      # The clicks of a start: the head at 5 · 10 · 15, or at 15 only; the speed to the 15 m (after it not known).
      $c3 = [SynthSwim]::RunAt($s, [int[]]@(5, 10, 15), $false)
      $c1 = [SynthSwim]::RunAt($s, [int[]]@(15), $false)
      $t15 = @($s.Splits | Where-Object { [Math]::Round($_.Value) -eq 15 })[0].Key
      $r3 = [SynthSwim]::SpeedRmsTo($s, $c3, $t15); $r1 = [SynthSwim]::SpeedRmsTo($s, $c1, $t15)
      Check ($c3.SpeedKnown -and [Math]::Abs($c3.KnownTo - $t15) -lt 1e-6 -and $r3 -lt 0.12 -and $c1.SpeedKnown -and $r1 -lt 0.25) ('  the clicks of a start: with 5 · 10 · 15 the speed within ' + (R2 $r3) + ' m/s to the 15 m, with the 15 alone within ' + (R2 $r1) + ' m/s (rms, entry→15 m)')
    }
  }

  # ---- (2.55.0) An accelerometer with the zero of an uncalibrated sensor (0.3 m/s² an axis): the smoother follows it; calibrated
  # (its zero out) better still. Its calibration from its six sides. A strong entry beyond the range of the accelerometer: marked.
  $ab = [double[]]@(0.3, -0.25, 0.35)
  $u = [SynthSwim]::Make($false, 4, 0.7, [double[]]@(0.0, 0.0, 0.0), $ab)
  $anU = [SynthSwim]::Run($u, $true)
  $rmsU = [SynthSwim]::SpeedRms($u, $anU)
  $anK = [SynthSwim]::RunCalibrated($u, $ab)
  $rmsK = [SynthSwim]::SpeedRms($u, $anK)
  $noted = @($anU.Notes | Where-Object { "$_" -like '*not calibrated*' }).Count -eq 1 -and @($anK.Notes | Where-Object { "$_" -like '*not calibrated*' }).Count -eq 0
  Check ($rmsU -lt 0.06 -and $rmsK -lt 0.05 -and $rmsK -le $rmsU + 0.002 -and $noted) ('an uncalibrated accelerometer (a zero of 0.3 m/s²) with the distances of the video: the speed within ' + (R2 $rmsU) + ' m/s; calibrated ' + (R2 $rmsK) + ' m/s')
  $tCal = $a.GetType('Kinovea.ScreenManager.SwimImuCalibration', $true)
  $scale = [double[]]@(1.004, 0.997, 1.002)
  $sides = [SynthSwim]::Sides(11, $ab, $scale)
  $poses = $tCal.GetMethod('StillPoses').Invoke($null, [object[]]@($sides.psobject.BaseObject))
  $fitArgs = [object[]]@($poses.psobject.BaseObject, $null)
  $cal = $tCal.GetMethod('Fit').Invoke($null, $fitArgs)
  $good = $null -ne $cal
  if ($good) { for ($k = 0; $k -lt 3; $k++) { $good = $good -and [Math]::Abs($cal.Bias[$k] - $ab[$k]) -lt 0.02 -and [Math]::Abs($cal.Scale[$k] - $scale[$k]) -lt 0.003 } }
  Check ($good -and $poses.Count -eq 6 -and $cal.Residual -lt 0.01) ('the calibration from the six sides: ' + $poses.Count + ' still poses, ' + $(if ($cal) { 'zero ' + (($cal.Bias | ForEach-Object { R2 $_ }) -join ' / ') + ' m/s² (truth 0.3 / -0.25 / 0.35), scale ' + (($cal.Scale | ForEach-Object { [Math]::Round($_, 4) }) -join ' / ') + ', left ' + (R2 $cal.Residual) + ' m/s² (before ' + (R2 $cal.ResidualBefore) + ')' } else { 'none: ' + $fitArgs[1] }))
  $few = [object[]]@([System.Collections.Generic.List[double[]]]::new(), $null)
  $none = $tCal.GetMethod('Fit').Invoke($null, $few)
  Check ($null -eq $none -and "$($few[1])" -like '*6 are needed*') ('without six sides no calibration: «' + $few[1] + '»')
  # ---- (2.55.0) The sensor on the time of the video: a dive set by its entry, a push from the water set by the end of its push; the
  # speed on the time of the video against the truth. The entry marked one frame late (50 fps): how much a frame costs at the entry.
  foreach ($case in @(@{ push = $false; late = 0.0; max = 0.06 }, @{ push = $false; late = 0.02; max = 0.12 }, @{ push = $true; late = 0.0; max = 0.06 })) {
    $push = $case.push
    $sv = [SynthSwim]::Make($push, $(if ($push) { 6 } else { 4 }), $(if ($push) { -0.4 } else { 0.7 }), [double[]]@(0.0, 0.0, 0.0))
    $origin = 0.0
    $on = [SynthSwim]::OnVideo($sv, $push, [double]$case.late, [ref]$origin)
    $what = if ($push) { 'a push from the water' } elseif ($case.late -gt 0) { 'a dive, its entry marked one frame late' } else { 'a dive' }
    if ($null -eq $on) { Check $false ('the sensor on the time of the video, ' + $what + ': none'); continue }
    $rmsV = [SynthSwim]::RmsOnVideo($sv, $on, $origin)
    $want = if ($push) { 'push-off' } else { 'entry' }
    Check ($on.AlignedBy -eq $want -and [Math]::Abs($on.Offset - $origin) -lt (0.02 + $case.late) -and $rmsV -lt $case.max -and $on.Distances -eq 5 -and $on.SigmaAt(5.0) -gt 0) ('the sensor on the time of the video, ' + $what + ': set by its ' + $on.AlignedBy + ' (' + (R2 ($on.Offset - $origin)) + ' s off), the speed within ' + (R2 $rmsV) + ' m/s, ' + $on.Distances + ' distances')
  }

  # ---- (2.55.0) The hips across the swim: up-down 5 cm and sideways 4 cm a cycle, the sensor 10 cm above the axis of the roll
  # (its arc as the body rolls 38°/33° taken out), the hips in a kick under the water; the speed still within the truth.
  foreach ($case in @(@{ push = $false; seed = 4; yaw = 0.7 }, @{ push = $true; seed = 6; yaw = -0.4 })) {
    $h = [SynthSwim]::Make($case.push, $case.seed, $case.yaw, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10)
    $anH = [SynthSwim]::Run($h, $true)
    $what = if ($case.push) { 'a push from the wall' } else { 'a dive' }
    $okH = [Math]::Abs($anH.HeaveSwim - $h.TrueHeave) -lt 0.006 -and [Math]::Abs($anH.SwaySwim - $h.TrueSway) -lt 0.008
    $kicksText = ''
    if (-not $case.push) {
      $okH = $okH -and [Math]::Abs($anH.HeaveKicks - $h.TrueKicks) -lt 0.004
      $kicksText = ', in a kick ' + (R2 ($anH.HeaveKicks * 100)) + ' cm (truth ' + (R2 ($h.TrueKicks * 100)) + ')'
    }
    $rmsH = [SynthSwim]::SpeedRms($h, $anH)
    $rmsP = [SynthSwim]::SpeedRmsAtSensor($h, $anH)
    $atSensor = [SynthSwim]::CycleSpan($anH, $anH.SwayAtSensor)
    Check ($okH -and $rmsP -lt 0.03 -and $rmsH -lt 0.09) ($what + ', the hips: up-down ' + (R2 ($anH.HeaveSwim * 100)) + ' cm a cycle (truth ' + (R2 ($h.TrueHeave * 100)) + '), sideways ' + (R2 ($anH.SwaySwim * 100)) + ' cm (truth ' + (R2 ($h.TrueSway * 100)) + '; at the sensor, with its arc, ' + (R2 ($atSensor * 100)) + ')' + $kicksText + '; the speed of the point of the sensor within ' + (R2 $rmsP) + ' m/s (of the middle of the pelvis ' + (R2 $rmsH) + ': its arc as the body pitches)')
  }

  # ---- (2.55.0) The path of the hips from the side, from the signal: a dive as before and one that goes some 0.6 m on down under the
  # water and back up by the breakout; the deepest point and the whole path to the breakout.
  # The zero of the accelerometer: a few cm/s² as after its calibration from its six sides (and its bias in the sensor turned with the
  # body: what changes of it from the block to the swim taken out); a zero of 0.3 – 0.4 m/s² calibrated to 1 – 1.5 cm/s²; the same
  # not calibrated (said, not checked: the calibration is what the sensor needs).
  $pathCases = @(
    @('a dive', $false, [double[]]@(0.03, -0.02, 0.04), $null, $true),
    @('a deep dive', $true, [double[]]@(0.03, -0.02, 0.04), $null, $true),
    @('a deep dive, a zero of 0.3 – 0.4 m/s² calibrated', $true, [double[]]@(0.3, -0.2, 0.4), [double[]]@(0.29, -0.21, 0.385), $true),
    @('a deep dive, a zero of 0.3 – 0.4 m/s² not calibrated', $true, [double[]]@(0.3, -0.2, 0.4), $null, $false))
  # (The gyroscope as a real one: the rate of each moment.)
  [SynthSwim]::RateOfTheMoment = $true
  foreach ($pc in $pathCases) {
    $sP = [SynthSwim]::Make($false, 6, 0.7, [double[]]@(0.0, 0.0, 0.0), $pc[2], 0.025, 0.02, 0.10, $pc[1])
    $anP = if ($null -ne $pc[3]) { [SynthSwim]::RunCalibrated($sP, $pc[3]) } else { [SynthSwim]::Run($sP, $true) }
    $rmsZ = 0.0; $deepErr = 0.0; $trueDeep = 0.0
    [SynthSwim]::PathError($sP, $anP, [ref]$rmsZ, [ref]$deepErr, [ref]$trueDeep)
    $truthB = if ($null -ne $pc[3]) { @(0, 1, 2 | ForEach-Object { $pc[2][$_] - $pc[3][$_] }) } else { $pc[2] }
    $biasText = if ($null -ne $anP.PathBias) { ' (zero taken out ' + (($anP.PathBias | ForEach-Object { R2 $_ }) -join ', ') + ' m/s², truth ' + (($truthB | ForEach-Object { R2 $_ }) -join ', ') + ')' } else { ' (no zero taken out)' }
    $text = $pc[0] + ', the path of the hips from the signal: the deepest ' + (R2 ($anP.SignalHeight - $anP.Deepest)) + ' m under the signal (truth ' + (R2 (-$trueDeep)) +
      ', ' + (R2 ($deepErr * 100)) + ' cm off), the path to the breakout within ' + (R2 ($rmsZ * 100)) + ' cm, the swim at ' + (R2 ($anP.SignalHeight - $anP.SwimLevel)) + ' m under the signal' +
      ' (from the surface: the deepest ' + (R2 (-$anP.Deepest)) + ' m, the signal ' + (R2 $anP.SignalHeight) + ' m over it)' + $biasText
    if ($pc[4]) { Check ([Math]::Abs($deepErr) -lt 0.05 -and $rmsZ -lt 0.05) $text } else { Write-Output ('info ' + $text) }
    Write-Output ('info   the hips at moments after the signal, cm found/true: ' + [SynthSwim]::PathTrace($sP, $anP))
  }

  # ---- (2.55.0) The window of the data of the sensor right after the stop (a dive with its hips, its path from the side), drawn; and
  # of a dive that does not go on down, and of a start from the water (no block, no signal).
  if ($out) {
    foreach ($pc in @(@('sensor-results.png', $false, $true), @('sensor-results-shallow.png', $false, $false), @('sensor-results-push.png', $true, $false))) {
      try {
        $pg = [SynthSwim]::Make($pc[1], 4, 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $pc[2])
        $file = [System.IO.Path]::Combine($out, $pc[0])
        [SynthSwim]::Page($pg, $file)
        Check ([System.IO.File]::Exists($file) -and (Get-Item $file).Length -gt 50000) ('the window of the data of the sensor right after the stop, drawn: ' + [System.IO.Path]::GetFileName($file) + ' (' + [Math]::Round((Get-Item $file).Length / 1024) + ' kB)')
      } catch { Check $false ('the window of the data of the sensor (' + $pc[0] + '): ' + (Cause $_.Exception)) }
    }
  }

  # ---- (2.56.8) The attempts of the athlete that day together on the window of the data: three fictional dives (the third a little
  # faster than the second, the second than the first; the last one open), all shown, then the first hidden by its button.
  if ($out) {
    try {
      $daySw = @()
      foreach ($pc in @(@(2, 0.95), @(3, 0.975), @(4, 1.0))) {
        [SynthSwim]::Pace = $pc[1]
        $daySw += ,([SynthSwim]::Make($false, $pc[0], 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true))
      }
      [SynthSwim]::Pace = 1.0
      $okD = $false
      $dayText = [SynthSwim]::DayPictures([SynthAttempt[]]$daySw, [System.IO.Path]::Combine($out, 'sensor-day-3.png'), [System.IO.Path]::Combine($out, 'sensor-day-1off.png'), [ref]$okD)
      Check $okD ('the attempts of the athlete on the charts of the window: ' + $dayText)

      # (2.56.9) Five dives: the table of four lines (the latest three and the open one) without the first, still on the charts.
      $day5 = @()
      foreach ($pc in @(@(2, 0.93), @(3, 0.95), @(4, 0.965), @(5, 0.975), @(6, 1.0))) {
        [SynthSwim]::Pace = $pc[1]
        $day5 += ,([SynthSwim]::Make($false, $pc[0], 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true))
      }
      [SynthSwim]::Pace = 1.0
      $f5 = [System.IO.Path]::Combine($out, 'sensor-day-5.png')
      [SynthSwim]::DayPicture([SynthAttempt[]]$day5, $f5, [int[]]@())
      $tableR = New-Object System.Drawing.Rectangle 24, 190, 1872, 172
      $speedR = New-Object System.Drawing.Rectangle 24, 374, 1198, 326
      $v5T = [SynthSwim]::ColourCount($f5, 183, 156, 255, 40, $tableR)
      $c5T = [SynthSwim]::ColourCount($f5, 255, 159, 107, 40, $tableR)
      $v5S = [SynthSwim]::ColourCount($f5, 183, 156, 255, 40, $speedR)
      Check ($v5T -lt 20 -and $c5T -gt 60 -and $v5S -gt 100) ('five attempts: the table of four lines without the 1st (violet ' + $v5T + ' px) with the 2nd (coral ' + $c5T + ' px); the 1st still on the speed (' + $v5S + ' px)')
    } catch { [SynthSwim]::Pace = 1.0; Check $false ('the attempts of the athlete on the window: ' + (Cause $_.Exception)) }
  }

  # ---- (2.57.1) The peaks of the speed chosen on its chart: found on a curve of known peaks (a ripple of 0.04 m/s no peak), the means
  # of a part, the part a peak further, a peak left out and back, the parts kept with the settings; the window of a fictional dive with
  # two parts kept and one chosen (the mean of its peaks in the place of the roll), then without the one chosen (the roll back).
  try {
    $okP = $false; $txtP = [PickChecks]::Peaks([ref]$okP)
    Check $okP ('the peaks of the speed: ' + $txtP)
    $okQ = $false; $txtQ = [PickChecks]::Part([ref]$okQ)
    Check $okQ ('a part of the speed: ' + $txtQ)
    $okS = $false; $txtS = [PickChecks]::Store([ref]$okS)
    Check $okS ('the parts kept with the settings: ' + $txtS)
  } catch { Check $false ('the peaks of the speed chosen: ' + (Cause $_.Exception)) }
  if ($out) {
    try {
      $sp = [SynthSwim]::Make($false, 4, 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true)
      $fP = [System.IO.Path]::Combine($out, 'sensor-picks.png')
      $fK = [System.IO.Path]::Combine($out, 'sensor-picks-kept.png')
      $txtW = [PickChecks]::Pictures($sp, $fP, $fK)
      $mainR = New-Object System.Drawing.Rectangle 24, 374, 1198, 390
      $rollR = New-Object System.Drawing.Rectangle 1238, 374, 658, 390
      $lowR = New-Object System.Drawing.Rectangle 1196, 776, 700, 198
      $amberMP = [SynthSwim]::ColourCount($fP, 255, 190, 92, 24, $mainR)
      $amberMK = [SynthSwim]::ColourCount($fK, 255, 190, 92, 24, $mainR)
      $amberRP = [SynthSwim]::ColourCount($fP, 255, 190, 92, 24, $rollR)
      $paleRP = [SynthSwim]::ColourCount($fP, 201, 251, 255, 12, $rollR)
      $paleRK = [SynthSwim]::ColourCount($fK, 201, 251, 255, 12, $rollR)
      $amberLK = [SynthSwim]::ColourCount($fK, 255, 190, 92, 24, $lowR)
      $drawn = [System.IO.File]::Exists($fP) -and [System.IO.File]::Exists($fK)
      Check ($drawn -and $txtW -match 'kept as' -and $amberMP -gt $amberMK + 1500 -and $amberRP -gt 2500 -and $paleRP -lt 150 -and $paleRK -gt 600 -and $amberLK -gt 600) ('the window with peaks chosen on the speed: ' + $txtW + '; amber on the speed ' + $amberMP + ' px (' + $amberMK + ' without the part chosen), in the place of the roll ' + $amberRP + ' px with its roll ' + $paleRP + ' px (' + $paleRK + ' without), the parts kept ' + $amberLK + ' px')
    } catch { Check $false ('the window with peaks chosen on the speed: ' + (Cause $_.Exception)) }
  }

  # ---- (2.55.0) The PDF of an attempt: three fictional attempts of a day, the third the current one (a deep dive), its pages printed
  # by the printer of the reports (Edge): the attempt, the technique in pictures, the attempts compared.
  if ($out) {
    try {
      $dayP = [SynthAttempt[]]@(
        [SynthSwim]::Make($false, 2, 0.4, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.03, 0.025, 0.10, $false),
        [SynthSwim]::Make($false, 3, 0.9, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.02, 0.02, 0.10, $true),
        [SynthSwim]::Make($false, 4, 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true))
      $html = [SynthSwim]::ReportHtml($dayP, 2)
      [System.IO.File]::WriteAllText([System.IO.Path]::Combine($out, 'attempt-report.html'), $html, (New-Object System.Text.UTF8Encoding($false)))
      $printerT = $a.GetType('Kinovea.ScreenManager.SwimPdfPrinter', $true)
      $pr = $printerT::Print($html, $null, 120)
      if ($pr.Ok) { [System.IO.File]::WriteAllBytes([System.IO.Path]::Combine($out, 'attempt-report.pdf'), $pr.Pdf) }
      # (2.56.17) Larger (15.12.2026): the pages as the HTML has them (the attempt on two, the pictures three moments a page, the day),
      # the charts shown 1.32 times their size, the pictures half the width each.
      $sections = ([regex]::Matches($html, '<section class="page">')).Count
      $larger = $html.Contains('font-size:13px') -and $html.Contains('max-width:343px') -and $html.Contains('width="702.2"')
      Check ($pr.Ok -and $pr.Pages -eq $sections -and $sections -ge 4 -and $larger) ('the PDF of an attempt (three of a day), larger: ' + $(if ($pr.Ok) { [string]$pr.Pages + ' pages (' + $sections + ' in the HTML), ' + [Math]::Round($pr.Pdf.Length / 1024) + ' kB in ' + (R2 $pr.Seconds) + ' s (' + $pr.Method + '), larger ' + $larger } else { $pr.Error }))
    } catch { Check $false ('the PDF of an attempt: ' + (Cause $_.Exception)) }

    # ---- (2.56.15) The PDF of a start of 15 m: the swimmer stops after the 15 m, no touch (no PDF at all before, 14.12.2026). Its 15 m
    # large, the charts, the 5 m and the phases to it, nothing of a touch; the attempts of the day compared by their 15 m.
    try {
      $said15 = ''
      $html15 = [SynthSwim]::ReportHtml15($dayP, 2, [ref]$said15)
      [System.IO.File]::WriteAllText([System.IO.Path]::Combine($out, 'attempt-report-15.html'), $html15, (New-Object System.Text.UTF8Encoding($false)))
      $printer15 = $a.GetType('Kinovea.ScreenManager.SwimPdfPrinter', $true)
      $pr15 = $printer15::Print($html15, $null, 120)
      if ($pr15.Ok) { [System.IO.File]::WriteAllBytes([System.IO.Path]::Combine($out, 'attempt-report-15.pdf'), $pr15.Pdf) }
      $big15 = $html15.Contains('<div class="big one">') -and $html15.Contains([string]::Concat('σήμα → 15 μ. (κεφάλι)'))
      $touch15 = $html15.Contains('ΑΓΓΙΓΜΑ') -or $html15.Contains('άγγιγμα')
      $rows15 = ([regex]::Matches($html15, '<td>\d+–\d+ μ\.</td>')).Count
      $col15 = $html15.Contains('<th>15 Μ.</th>')
      $exact15 = $html15.Contains('>5 m</text>') -and -not $html15.Contains('>≈ 5 m</text>')
      $sections15 = ([regex]::Matches($html15, '<section class="page">')).Count
      Check ($pr15.Ok -and $pr15.Pages -eq $sections15 -and $sections15 -ge 4 -and $big15 -and -not $touch15 -and $rows15 -eq 3 -and $col15 -and $exact15) ('the PDF of a start of 15 m (no touch): ' +
        $(if ($pr15.Ok) { [string]$pr15.Pages + ' pages' } else { $pr15.Error }) + ', its 15 m large ' + $big15 + ', a touch said ' + $touch15 + ', rows of 5 m ' + $rows15 +
        ', the day by its 15 m ' + $col15 + ', the clicked 5 m without ≈ ' + $exact15 + ' · ' + $said15)
    } catch { Check $false ('the PDF of a start of 15 m: ' + (Cause $_.Exception)) }

    # ---- (2.56.16) A start of 15 m: its strokes, cycles, rate and roll to the 15 m (the swimmer goes on and stops after it, 15.12.2026);
    # the speed of the swim as before.
    try {
      $said16 = ''
      $ok16 = [SynthSwim]::Strokes15($dayP[2], [ref]$said16)
      Check $ok16 ('a start of 15 m: its strokes and cycles to the 15 m, the speed as before: ' + $said16)
    } catch { Check $false ('a start of 15 m, its strokes: ' + (Cause $_.Exception)) }
  }

  # (The gyroscope as the checks before the path of the hips were made with, from here on.)
  [SynthSwim]::RateOfTheMoment = $false

  # ---- (2.56.18) The rate of a start of 15 m with fewer than three strokes to the 15 m (attempt 5 of 15.12.2026, a breaststroke: a
  # single cycle from a second after its first regular one to the 15 m, no rate): the ones right after the 15 m until three, a value
  # always. The rise of the body at the end of the underwater part (attempt 6: its top 22° against 37–48°) is no stroke (attempt 5: 35°
  # against 35–42°, a stroke). The strokes of a breaststroke or a butterfly shown with ≈ (±1), of a freestyle as before.
  try {
    $ana = $a.GetType('Kinovea.ScreenManager.SwimImuAnalysis', $true)
    $p5 = [double[]]@(3.40, 5.84, 8.24, 9.63, 11.04, 12.47)
    $rs = $ana::RateStrokes($p5, 8.24, 9.24, 10.30, 13.09)
    $rate5 = if ($rs.Count -ge 2) { ($rs.Count - 1) / ($rs[$rs.Count - 1] - $rs[0]) * 60 } else { [double]::NaN }
    $rsFew = $ana::RateStrokes([double[]]@(8.24, 9.63), 8.24, 9.24, 10.30, 10.40)
    $rsMany = $ana::RateStrokes([double[]]@(9.3, 9.9, 10.2, 11.0), 8.0, 9.0, 10.3, 12.0)
    $rise6 = $ana::RiseTopIndex([double[]]@(3.08, 4.96, 6.36, 7.76, 9.18, 10.31), [double[]]@(18.5, 21.7, 46.7, 36.6, 48.2, 30.8), 4.96)
    $rise5 = $ana::RiseTopIndex($p5, [double[]]@(16.8, 7.3, 35.2, 34.6, 42.4, 39.0), 8.24)
    $txtBr = $ana::StrokesText(3, 1); $txtFs = $ana::StrokesText(7, 2); $txt0 = $ana::StrokesText(0, 1)
    $ok18 = ($rs.Count -eq 3 -and [math]::Abs($rs[0] - 9.63) -lt 1e-9 -and [math]::Abs($rate5 - 42.25) -lt 0.1 -and $rsFew.Count -eq 2 -and
             [math]::Abs($rsFew[0] - 8.24) -lt 1e-9 -and $rsMany.Count -eq 3 -and $rise6 -eq 1 -and $rise5 -eq -1 -and $txtBr -eq '≈ 3' -and
             $txtFs -eq '7' -and $txt0 -eq '–')
    Check $ok18 ('2.56.18 the rate from at least two strokes (to the 15 m ' + $rs.Count + ' strokes, rate ' + ([math]::Round($rate5, 2)) + '; two cycles, the one before ' +
      $rsFew.Count + '; enough to the 15 m ' + $rsMany.Count + '), the rise at the end of the underwater part (attempt 6 index ' + $rise6 + ', attempt 5 ' + $rise5 +
      '), the strokes shown «' + $txtBr + '» «' + $txtFs + '» «' + $txt0 + '»')
  } catch { Check $false ('2.56.18 the rate and the strokes of a breaststroke: ' + (Cause $_.Exception)) }

  # ---- (2.56.19) The attempts of 15.12.2026 (afternoon): a butterfly dive whose body went in bit by bit (the hips hit the water 0.17 s
  # after the flight: no entry, so no underwater part, no strokes, a rate from a top under the water), a backstroke whose kicks on the
  # back turned the hips under 150 °/s (its swim taken for ended at 2.1 s: no strokes, no breakout), the leading turn of the roll a
  # drift (the breakout 0.8 – 0.9 s early), the change of the speed with the gravity of a tilt in it (+5 to +15 m/s² all the way), the
  # first movement of a start from the water read at the signal (0.00 s).
  try {
    $ana = $a.GetType('Kinovea.ScreenManager.SwimImuAnalysis', $true)
    $recT = $a.GetType('Kinovea.ScreenManager.SwimImuRecording', $true)
    $nan = [double]::NaN
    # The first cycle of a butterfly of 15 m (a top under the water, two strokes), of two strokes, of one alone and one.
    $fc3 = $ana::FirstCycle([double[]]@(4.26, 7.11, 8.12)); $fc2 = $ana::FirstCycle([double[]]@(7.11, 8.12))
    $fcAlone = $ana::FirstCycle([double[]]@(4.26, 7.11)); $fcBr = $ana::FirstCycle([double[]]@(3.40, 5.84, 8.24, 9.63)); $fc1 = $ana::FirstCycle([double[]]@(1.0))
    $okFc = ([math]::Abs($fc3 - 7.11) -lt 1e-9 -and [math]::Abs($fc2 - 7.11) -lt 1e-9 -and [math]::Abs($fcAlone - 7.11) -lt 1e-9 -and [math]::Abs($fcBr - 3.40) -lt 1e-9 -and [double]::IsNaN($fc1))

    # The roll drifting 7.1 s up to 35°, then strokes every 0.65 s: the first turn dropped (before: kept).
    $fs = 208.0; $nR = [int](10.0 * $fs)
    $tR = New-Object 'double[]' $nR; $rR = New-Object 'double[]' $nR
    for ($i = 0; $i -lt $nR; $i++) {
      $x = $i / $fs; $tR[$i] = $x
      $rR[$i] = if ($x -lt 7.1) { 35.0 * $x / 7.1 } else { 35.0 * [math]::Cos([math]::PI * ($x - 7.1) / 0.65) }
    }
    $turns = $ana::RollTurns($tR, $rR, 0, 10.0, $ana::FirstTurnWithin)
    $turnsOld = $ana::RollTurns($tR, $rR, 0, 10.0, 1e9)
    # A glide with the roll even (0°), then strokes: the first kept (well off its level), 7.1 s after the turn before it.
    $rG = New-Object 'double[]' $nR
    for ($i = 0; $i -lt $nR; $i++) { $x = $tR[$i]; $rG[$i] = if ($x -lt 7.1) { 0.0 } else { -35.0 * [math]::Sin([math]::PI * ($x - 7.1) / 0.65) } }
    $turnsG = $ana::RollTurns($tR, $rG, 0, 10.0, $ana::FirstTurnWithin)
    $okTurns = ($turns.Count -eq 4 -and [math]::Abs($turns[0] - 7.75) -lt 0.01 -and $turnsOld.Count -eq 5 -and [math]::Abs($turnsOld[0] - 7.1) -lt 0.01 -and
                $turnsG.Count -eq 4 -and [math]::Abs($turnsG[0] - 7.425) -lt 0.01)

    # A dive: 1 g to 0.8 s, the flight 0.2 g to 1.0 s, the body braking 1.7 g to 1.15 s, the hips 3 g to 1.3 s; and one hitting at once.
    $nE = [int](3.0 * $fs)
    $tE = New-Object 'double[]' $nE; $late = New-Object 'double[]' $nE; $flat = New-Object 'double[]' $nE
    for ($i = 0; $i -lt $nE; $i++) {
      $x = $i / $fs; $tE[$i] = $x
      $g1 = if ($x -lt 0.8) { 1.0 } elseif ($x -lt 1.0) { 0.2 } elseif ($x -lt 1.15) { 1.7 } elseif ($x -lt 1.3) { 3.0 } else { 1.0 }
      $g2 = if ($x -lt 0.8) { 1.0 } elseif ($x -lt 1.0) { 0.2 } elseif ($x -lt 1.15) { 3.0 } else { 1.0 }
      $late[$i] = 9.80665 * $g1; $flat[$i] = 9.80665 * $g2
    }
    $eLate = $ana::EntryIndex($tE, $late, $fs, 0); $eFlat = $ana::EntryIndex($tE, $flat, $fs, 0)
    $tLate = if ($eLate -ge 0) { $tE[$eLate] } else { $nan }; $tFlat = if ($eFlat -ge 0) { $tE[$eFlat] } else { $nan }
    $okEntry = ([math]::Abs($tLate - 1.0) -lt 0.03 -and [math]::Abs($tFlat - 1.0) -lt 0.03)

    # A backstroke of 15 m: the dive 300 °/s to 2 s, its kicks on the back 130 °/s to 7.5 s, its strokes 250 °/s to 10.3 s, standing 50 °/s.
    $nS = [int](20.0 * $fs)
    $tS = New-Object 'double[]' $nS; $gS = New-Object 'double[]' $nS
    for ($i = 0; $i -lt $nS; $i++) {
      $x = $i / $fs; $tS[$i] = $x
      $gS[$i] = if ($x -lt 2.0) { 300.0 } elseif ($x -lt 7.5) { 130.0 } elseif ($x -lt 10.3) { 250.0 } else { 50.0 }
    }
    $endS = $ana::SwimEndOf($tS, $gS, $fs, 1.5)
    $okEnd = ([math]::Abs($endS - 10.8) -lt 0.05)

    # The change of the speed less the bias the speed took out (8 m/s² of a tilt around a cycle of ±3 m/s²).
    $an = [Activator]::CreateInstance($ana)
    $nC = 400
    $tC = New-Object 'double[]' $nC; $fC = New-Object 'double[]' $nC; $bC = New-Object 'double[]' $nC
    for ($i = 0; $i -lt $nC; $i++) { $tC[$i] = $i / 100.0; $fC[$i] = 8.0 + 3.0 * [math]::Sin(2 * [math]::PI * $tC[$i]); $bC[$i] = 8.0 }
    $an.T = $tC; $an.Forward = $fC; $an.ForwardBias = $bC
    $sumC = 0.0; $cntC = 0
    for ($x = 0.5; $x -le 3.5; $x += 0.01) { $sumC += $an.ChangeAt($x); $cntC++ }
    $meanC = $sumC / $cntC
    $an.ForwardBias = New-Object 'double[]' 0
    $rawC = $an.ChangeAt(1.0)
    $okChange = ([math]::Abs($meanC) -lt 0.2 -and $rawC -gt 7.0)

    # The position at the signal: the mean of the 0.3 s before it, the moves from it.
    $rec = [Activator]::CreateInstance($recT)
    $nP = 300
    $tP = New-Object 'double[]' $nP; $aP = New-Object 'float[]' (3 * $nP)
    for ($i = 0; $i -lt $nP; $i++) {
      $tP[$i] = $i / 100.0
      $aP[3 * $i] = [float]0.3; $aP[3 * $i + 1] = [float]0.5; $aP[3 * $i + 2] = [float]$(if ($tP[$i] -lt 2.2) { 9.7 } else { 11.2 })
    }
    $rec.Time = $tP; $rec.Acc = $aP
    $dev = $ana::DeviationFrom($rec, 1.65, 1.95, 100.0)
    $okSet = ($null -ne $dev -and $dev[180] -lt 1e-4 -and [math]::Abs($dev[250] - 1.5) -lt 1e-3 -and $null -eq $ana::DeviationFrom($rec, 5.0, 6.0, 100.0))

    Check ($okFc -and $okTurns -and $okEntry -and $okEnd -and $okChange -and $okSet) ('2.56.19 the first cycle of a butterfly of 15 m ' + (R2 $fc3) + ' (two ' + (R2 $fc2) + ', a top alone ' +
      (R2 $fcAlone) + ', regular ' + (R2 $fcBr) + ', one ' + (R2 $fc1) + '); the roll drifting before the first stroke: ' + $turns.Count + ' strokes from ' +
      $(if ($turns.Count) { R2 $turns[0] } else { '–' }) + ' (before ' + $turnsOld.Count + ' from ' + $(if ($turnsOld.Count) { R2 $turnsOld[0] } else { '–' }) + '), after a glide ' +
      $turnsG.Count + ' from ' + $(if ($turnsG.Count) { R2 $turnsG[0] } else { '–' }) + '; the entry of a dive going in bit by bit ' +
      (R2 $tLate) + ' s, at once ' + (R2 $tFlat) + ' s; the end of a backstroke kicking on its back ' + (R2 $endS) + ' s; the change of the speed less its bias ' +
      (R2 $meanC) + ' (as given ' + (R2 $rawC) + '); the position at the signal ' + $okSet)
  } catch { Check $false ('2.56.19 the analysis of 15.12.2026: ' + (Cause $_.Exception)) }

  # ---- (2.56.20) The bias of the gyroscope from the calm moments of the 30 s before the signal (the median of their means), not the
  # stillness alone: a stillness turning slowly (4 °/s: a start from the water, 15.12.2026) put its bias 4 °/s off.
  try {
    $ana = $a.GetType('Kinovea.ScreenManager.SwimImuAnalysis', $true)
    $recT = $a.GetType('Kinovea.ScreenManager.SwimImuRecording', $true)
    $fsB = 100.0; $nB = [int](35.0 * $fsB)
    $tB = New-Object 'double[]' $nB; $gB = New-Object 'float[]' (3 * $nB); $aB = New-Object 'float[]' (3 * $nB)
    $true0 = @(-0.1, -1.0, 0.5)
    for ($i = 0; $i -lt $nB; $i++) {
      $x = $i / $fsB; $tB[$i] = $x
      $wob = [math]::Sin(2 * [math]::PI * 5.0 * $x)
      $g = @(($true0[0] + $wob), ($true0[1] - $wob), ($true0[2] + 0.5 * $wob))
      if ($x -ge 10.0 -and $x -lt 12.0) { $g = @(($g[0] - 4.0), ($g[1] + 4.0), $g[2]) }
      elseif ($x -ge 12.0 -and $x -lt 25.0) { $g = @(($g[0] + 40.0 * [math]::Sin(2 * [math]::PI * 0.8 * $x)), ($g[1] + 30.0), $g[2]) }
      for ($k = 0; $k -lt 3; $k++) { $gB[3 * $i + $k] = [float]$g[$k] }
      $aB[3 * $i + 2] = [float]9.80665
    }
    $recB = [Activator]::CreateInstance($recT)
    $recB.Time = $tB; $recB.Gyro = $gB; $recB.Acc = $aB
    $bias = $ana::CalmGyroBias($recB, 30.0, 30.0, $fsB)
    $few = $ana::CalmGyroBias($recB, 0.5, 30.0, $fsB)
    $offB = if ($null -ne $bias) { [math]::Sqrt([math]::Pow($bias[0] - $true0[0], 2) + [math]::Pow($bias[1] - $true0[1], 2) + [math]::Pow($bias[2] - $true0[2], 2)) } else { [double]::NaN }
    Check ($null -ne $bias -and $offB -lt 0.2 -and $null -eq $few) ('2.56.20 the bias of the gyroscope from the calm moments before the signal: ' +
      $(if ($null -ne $bias) { (R2 $bias[0]) + ' ' + (R2 $bias[1]) + ' ' + (R2 $bias[2]) + ' °/s, ' + (R2 $offB) + ' off the true one (a slow turn of 4 °/s among them)' } else { 'none' }) +
      '; with under three calm moments none: ' + ($null -eq $few))
  } catch { Check $false ('2.56.20 the bias of the gyroscope: ' + (Cause $_.Exception)) }

  # ---- (2.56.22) The speed shown through 6 Hz both ways: the wave of a stroke kept (1 Hz within 1 %), a jolt of the sensor out (20 Hz
  # under 3 %), no lag (a step crosses its half where it was); never under 0; each part between two clicks its distance; the highest,
  # the mean and the lowest.
  try {
    $ana = $a.GetType('Kinovea.ScreenManager.SwimImuAnalysis', $true)
    $fsL = 200.0; $nL = [int](10.0 * $fsL)
    $tL = New-Object 'double[]' $nL; $yS = New-Object 'double[]' $nL; $yJ = New-Object 'double[]' $nL; $yStep = New-Object 'double[]' $nL
    for ($i = 0; $i -lt $nL; $i++) {
      $x = $i / $fsL; $tL[$i] = $x
      $yS[$i] = [math]::Sin(2 * [math]::PI * 1.0 * $x)
      $yJ[$i] = 0.5 * [math]::Sin(2 * [math]::PI * 20.0 * $x)
      $yStep[$i] = $(if ($x -ge 5.0) { 1.0 } else { 0.0 })
    }
    $fS = $ana::LowPass($tL, $yS, 0, 6.0); $fJ = $ana::LowPass($tL, $yJ, 0, 6.0); $fStep = $ana::LowPass($tL, $yStep, 0, 6.0)
    $ampS = 0.0; $ampJ = 0.0
    for ($i = 400; $i -lt 1600; $i++) { $ampS = [math]::Max($ampS, [math]::Abs($fS[$i])); $ampJ = [math]::Max($ampJ, [math]::Abs($fJ[$i])) }
    $half = -1
    for ($i = 1; $i -lt $nL; $i++) { if ($fStep[$i - 1] -lt 0.5 -and $fStep[$i] -ge 0.5) { $half = $tL[$i]; break } }
    $okF = [math]::Abs($ampS - 1.0) -lt 0.01 -and $ampJ -lt 0.5 * 0.03 -and [math]::Abs($half - 5.0) -le 0.006

    $sD = [SynthSwim]::Make($false, 4, 0.7, [double[]]@(0.0, 0.0, 0.0))
    $anD = [SynthSwim]::Run($sD, $true)
    $low = [double]::MaxValue; $sameRaw = $anD.RawSpeed.Length -eq $anD.Speed.Length
    for ($i = 0; $i -lt $anD.T.Length; $i++) { if ($anD.T[$i] -ge $anD.Motion) { $low = [math]::Min($low, $anD.Speed[$i]) } }
    $worstPart = 0.0
    $anchors = @($anD.Anchors)
    for ($k = 1; $k -lt $anchors.Count; $k++) {
      $d0 = $ana::Interp($anD.T, $anD.Distance, $anchors[$k - 1].Key); $d1 = $ana::Interp($anD.T, $anD.Distance, $anchors[$k].Key)
      $worstPart = [math]::Max($worstPart, [math]::Abs(($d1 - $d0) - ($anchors[$k].Value - $anchors[$k - 1].Value)))
    }
    $okV = -not [double]::IsNaN($anD.MeanSpeed) -and -not [double]::IsNaN($anD.MinSpeed) -and $anD.MaxSpeed -ge $anD.MeanSpeed -and $anD.MeanSpeed -ge $anD.MinSpeed -and
      $anD.MinSpeed -ge 0 -and $anD.MaxSpeedTime -lt $anD.MinSpeedTime
    Check ($okF -and $sameRaw -and $low -ge 0 -and $worstPart -lt 0.15 -and $okV) ('2.56.22 the speed through 6 Hz: a wave of 1 Hz ' + (R2 $ampS) + ' of 1, a jolt of 20 Hz ' +
      (R2 ($ampJ / 0.5 * 100)) + ' % left, a step at its half at ' + (R2 $half) + ' s (5.00); a dive: never under 0 (' + (R2 $low) + '), each part between the clicks within ' +
      (R2 $worstPart) + ' m of its metres; highest ' + (R2 $anD.MaxSpeed) + ', mean ' + (R2 $anD.MeanSpeed) + ', lowest ' + (R2 $anD.MinSpeed) + ' m/s')
  } catch { Check $false ('2.56.22 the speed through 6 Hz: ' + (Cause $_.Exception)) }

  # ---- (2.56.23) The phases of a dive one after the other (the block, the flight, the glide, each kick, the swim), the kicks from the
  # wave of the speed (as many as the truth, a rate of kicks a second), its four parts; against another attempt what each part gained
  # or lost, their sum the difference at the touch; against itself nothing.
  try {
    $sA = [SynthSwim]::Make($false, 4, 0.7, [double[]]@(0.0, 0.0, 0.0))
    $sB = [SynthSwim]::Make($false, 9, -2.0, [double[]]@(0.3, -0.3, 0.3))
    $anA = [SynthSwim]::Run($sA, $true); $anB = [SynthSwim]::Run($sB, $true)
    $kinds = @($anA.Phases | ForEach-Object { $_.Kind })
    $order = ($kinds -join ' ')
    $inOrder = $true
    for ($k = 1; $k -lt $anA.Phases.Count; $k++) { if ([math]::Abs($anA.Phases[$k].From - $anA.Phases[$k - 1].To) -gt 0.02) { $inOrder = $false } }
    $nK = @($kinds | Where-Object { $_ -eq 'kick' }).Count
    $parts = @($anA.Parts() | ForEach-Object { $_.Kind })
    $means = @($anA.Phases | Where-Object { -not [double]::IsNaN($_.Mean) -and $_.Mean -ge 0 }).Count -eq $anA.Phases.Count
    $gains = @($anA.GainsOver($sA.Signal, $anA.HeadOffset, $anB, $sB.Signal, $anB.HeadOffset))
    $sum = 0.0; foreach ($g in $gains) { $sum += $g.Value }
    $endA = $anA.ShownTo - $sA.Signal; $endB = $anB.TimeAtHead([SynthSwim]::HeadAt($anA, $anA.ShownTo), $anB.HeadOffset) - $sB.Signal
    $self = @($anA.GainsOver($sA.Signal, $anA.HeadOffset, $anA, $sA.Signal, $anA.HeadOffset))
    $selfMax = 0.0; foreach ($g in $self) { $selfMax = [math]::Max($selfMax, [math]::Abs($g.Value)) }
    $okP = $kinds.Count -gt 0 -and $kinds[0] -eq 'block' -and $kinds[1] -eq 'flight' -and $kinds[2] -eq 'glide' -and $kinds[$kinds.Count - 1] -eq 'swim' -and $inOrder -and
      $nK -ge 4 -and $nK -le 6 -and $anA.Kicks.Count -eq $nK -and $anA.KickRate -gt 1.0 -and $anA.KickRate -lt 4.0 -and ($parts -join ' ') -eq 'start glide under swim' -and $means
    $okG = $gains.Count -eq 4 -and [math]::Abs($sum - ($endA - $endB)) -lt 0.02 -and $selfMax -lt 0.005
    Check ($okP -and $okG) ('2.56.23 the phases of a dive: ' + $order + '; ' + $nK + ' kicks (truth 5) at ' + (R2 $anA.KickRate) + ' Hz, upkick/downkick ' + (R2 $anA.KickRatio) +
      '; parts ' + ($parts -join ' ') + '; against another: ' + (($gains | ForEach-Object { (R2 $_.Value) }) -join ' ') + ' s, their sum ' + (R2 $sum) + ' (at the touch ' + (R2 ($endA - $endB)) +
      '); against itself at most ' + (R2 $selfMax) + ' s')
  } catch { Check $false ('2.56.23 the phases of a dive: ' + (Cause $_.Exception)) }

  # ---- (2.55.0) Two horns in a recording (a false start, the horn again): each beep a camera heard paired with its own horn on the
  # sensor (the spacing of the horns is the one of their beeps; one beep: the clocks of the cameras, else the last with the last).
  try {
    $togP = $a.GetType('Kinovea.ScreenManager.SwimTakeTogether', $true)
    $nan = [double]::NaN
    $cases = @(
      @([double[]]@(1.2, 5.2), [double[]]@(10.0, 14.0), $nan, 8.8, 'both horns heard'),
      @([double[]]@(5.2), [double[]]@(10.0, 14.0), $nan, 8.8, 'only the second heard'),
      @([double[]]@(1.2), [double[]]@(10.0, 14.0), 8.85, 8.8, 'only the first heard, by the clocks of the cameras'),
      @([double[]]@(0.5, 1.2, 5.2), [double[]]@(10.0, 14.0), $nan, 8.8, 'a stray sound like the horn'),
      @([double[]]@(1.2, 5.2), [double[]]@(14.0), $nan, 8.8, 'the first horn before the sensor recorded'))
    $badP = @()
    foreach ($c in $cases) {
      $got = $togP::Pair($c[0], $c[1], $c[2])
      if (-not ([Math]::Abs($got - $c[3]) -lt 1e-9)) { $badP += ($c[4] + ': ' + (R2 $got) + ' s instead of ' + (R2 $c[3])) }
    }
    Check ($badP.Count -eq 0) ('two horns (a false start, the horn again): each beep heard paired with its own horn on the sensor (' + $cases.Count + ' cases)' + $(if ($badP.Count) { ' · ' + ($badP -join '; ') } else { '' }))
  } catch { Check $false ('two horns: ' + (Cause $_.Exception)) }

  # ---- (2.55.6) The sensor on the cameras by their measured starts (10.12.2026: the graphs 0.25 s ahead of the picture, and the beep
  # of a camera at its start taken for the horn: 4.6 s off): the earliest camera less how much its image is behind its word, a single
  # camera a second late caught by its end, the horn heard where that clock puts it, the horns heard kept with the log.
  try {
    $okK = $false
    $textK = [SynthSwim]::ClockChecks($work, [ref]$okK)
    Check $okK ('the sensor on the cameras by their measured starts: ' + $textK)
  } catch { Check $false ('the sensor by the measured starts of the cameras: ' + (Cause $_.Exception)) }

  # ---- (2.55.0) «Όλα μαζί»: three fictional cameras that heard the horn of the computer (2 s into the scene, the sensor's horn too),
  # started 0, 0.8 and 0.4 s into it; the sensor on their time by the horn, the video made (1920 × 1080, the part all of them have).
  if ($out) {
    try {
      $ff = [System.IO.Path]::Combine($bin, 'ffmpeg.exe')
      $none = [System.Threading.CancellationToken]::None
      $ci = [System.Globalization.CultureInfo]::InvariantCulture
      function Native($argList) {
        $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
        try { return (& $ff @argList 2>&1 | ForEach-Object { "$_" }) } finally { $ErrorActionPreference = $old }
      }
      # How the drawing reaches the ffmpeg of the program: the standard input of a process of .NET (as «όλα μαζί» sent it at first)
      # against a named pipe of its own (as now); four frames of a known pattern, given back as they are.
      foreach ($pw in @('stdin', 'stdin-nostdin', 'named')) {
        $okP = $false
        $text = [SynthSwim]::PipeProbe($ff, $work, $pw, [ref]$okP)
        if ($pw -eq 'named') { Check $okP ('the drawing to ffmpeg, ' + $text) } else { Write-Output ('info the drawing to ffmpeg, ' + $text) }
      }

      $videos = [System.IO.Path]::Combine($work, 'videos')
      New-Item -ItemType Directory -Force -Path $videos | Out-Null
      $wav = [System.IO.Path]::Combine($work, 'pool.wav')
      [SynthSwim]::HornWav($wav, 16.0, 2.0, 5)
      $scene = [System.IO.Path]::Combine($work, 'scene.mp4')
      Native @('-nostdin', '-v', 'error', '-f', 'lavfi', '-i', 'mandelbrot=size=640x360:rate=30', '-i', $wav, '-t', '16', '-c:v', 'libx264', '-preset', 'ultrafast', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-strict', '-2', '-b:a', '128k', '-y', $scene) | ForEach-Object { Write-Output ('  ffmpeg: ' + $_) }
      $clips = @()
      foreach ($cut in @(@('Πάνω', 0.0), @('Κοντάρι', 0.8), @('Μπροστά', 0.4))) {
        $path = [System.IO.Path]::Combine($videos, 'K' + $clips.Count + '.mp4')
        Native @('-nostdin', '-v', 'error', '-i', $scene, '-ss', ([double]$cut[1]).ToString('0.000', $ci), '-t', '14', '-c:v', 'libx264', '-preset', 'ultrafast', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-strict', '-2', '-b:a', '128k', '-y', $path) | ForEach-Object { Write-Output ('  ffmpeg: ' + $_) }
        $clips += ,@($cut[0], $path)
      }
      $takesT = $a.GetType('Kinovea.ScreenManager.SwimGoProTakes', $true)
      $d = [Activator]::CreateInstance($a.GetType('Kinovea.ScreenManager.SwimTakeDetails', $true))
      $d.Kind = 'start'; $d.Athlete = 'Αθλητής Δείγμα'; $d.Club = 'Όμιλος Δείγμα'; $d.Style = 'fs'; $d.Distance = 25
      $takesT::SetNext($d)
      $t0 = [DateTime]::Today.AddHours(11)
      foreach ($c in $clips) { $takesT::Started($c[0], 'C0000000000009', 'HERO12 Black', $t0) }
      $takesT::AddSignal($t0.AddSeconds(2))
      foreach ($c in $clips) { $takesT::Stopped($c[0], $t0.AddSeconds(14)) }
      $tk = @($takesT::Takes | Where-Object { $_.Start -eq $t0 })[0]
      foreach ($c in $clips) { $l = New-Object 'System.Collections.Generic.List[string]'; $l.Add($c[1]); $takesT::MarkDone($tk.Id, $c[0], 'GX01000' + $clips.IndexOf($c) + '.MP4', $l) }
      $tk = @($takesT::Takes | Where-Object { $_.Start -eq $t0 })[0]
      $compT = $a.GetType('Kinovea.ScreenManager.SwimTakeComposite', $true)
      $views = $compT::Views($tk.psobject.BaseObject)
      foreach ($v in $views) { $e = $null; $null = $compT::Probe($ff, $v, [ref]$e) }
      $compT::LineUp($ff, $views, $none, $tk.psobject.BaseObject)
      $sw = [SynthSwim]::Make($false, 4, 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10)
      $rec = [SynthSwim]::Recording($sw)
      $togT = $a.GetType('Kinovea.ScreenManager.SwimTakeTogether', $true)
      $way = ''
      $start = $togT::SensorAtFirst($ff, $tk.psobject.BaseObject, $views, $rec, $sw.Signal, $none, [ref]$way)
      Check ($way -eq 'horn' -and [Math]::Abs($start) -lt 0.03) ('«όλα μαζί»: the cameras lined up by their sound (' + (($views | ForEach-Object { $_.Camera + ' ' + (R2 $_.Offset) + ' s' }) -join ', ') + '), the sensor on them by the horn (' + $way + ', ' + (R2 $start) + ' s off)')

      # (2.55.6) The same cameras with their measured starts (fictional): the sensor on them by the earliest less 0.30 s (a HERO12), one
      # of them a second late; the horn said by the clock of the computer 0.7 s before the videos heard it (its speaker): heard where
      # that clock puts it, the attempt from it.
      try {
        $t2 = [DateTime]::Today.AddHours(13)
        foreach ($c in $clips) { $takesT::Started($c[0], 'C0000000000009', 'HERO12 Black', $t2) }
        $takesT::AddSignal($t2.AddSeconds(1.3))
        $starts = @{ 'Πάνω' = 0.30; 'Κοντάρι' = 2.10; 'Μπροστά' = 0.70 }
        foreach ($c in $clips) { $takesT::SetStartOffset($c[0], $t2, [double]$starts[$c[0]]) }
        foreach ($c in $clips) { $takesT::Stopped($c[0], $t2.AddSeconds(14)) }
        $tk2 = @($takesT::Takes | Where-Object { $_.Start -eq $t2 })[0]
        foreach ($c in $clips) { $l = New-Object 'System.Collections.Generic.List[string]'; $l.Add($c[1]); $takesT::MarkDone($tk2.Id, $c[0], 'GX03000' + $clips.IndexOf($c) + '.MP4', $l) }
        $tk2 = @($takesT::Takes | Where-Object { $_.Start -eq $t2 })[0]
        $views2 = $compT::Views($tk2.psobject.BaseObject)
        foreach ($v in $views2) { $e = $null; $null = $compT::Probe($ff, $v, [ref]$e) }
        $compT::LineUp($ff, $views2, $none, $tk2.psobject.BaseObject)
        $rec2 = [SynthSwim]::WithAnchor($sw, $t2)
        $start2 = 0.0; $way2 = ''; $heard2 = 0.0
        $cam2 = [SynthSwim]::ByStarts($ff, $tk2.psobject.BaseObject, $views2, $rec2, 1.3, [ref]$start2, [ref]$way2, [ref]$heard2)
        Check ($way2 -eq 'start-horn' -and [Math]::Abs($start2) -lt 0.03 -and [Math]::Abs($heard2 - 2.0) -lt 0.03) ('«όλα μαζί» with the measured starts of the cameras: the sensor by «' + $cam2 + '» (' + $way2 + ', ' + (R2 $start2) + ' s off, one camera a second late: ' + (($views2 | ForEach-Object { $_.Camera + ' ' + (R2 $_.StartOffset) + ' s (' + $_.Way + ')' }) -join ', ') + '), the horn said at 1.3 s heard at ' + (R2 $heard2) + ' s (truth 2.0)')
      } catch { Check $false ('«όλα μαζί» with the measured starts of the cameras: ' + (Cause $_.Exception)) }
      $output = [System.IO.Path]::Combine($videos, 'together.mp4')
      $watch = [System.Diagnostics.Stopwatch]::StartNew()
      $err = $togT::MakeFrom($ff, $tk.psobject.BaseObject, $views, $rec, $sw.Signal, 'fs', $output, $null, $none)
      $watch.Stop()
      $info = (Native @('-hide_banner', '-nostdin', '-i', $output)) -join "`n"
      $dur = if ($info -match 'Duration: (\d+):(\d+):(\d+(?:\.\d+)?)') { [double]$Matches[3] + 60 * [double]$Matches[2] } else { 0 }
      Check ($null -eq $err -and [System.IO.File]::Exists($output) -and $info -like '*1920x1080*' -and [Math]::Abs($dur - 13.2) -lt 0.3) ('«όλα μαζί» made in ' + [Math]::Round($watch.Elapsed.TotalSeconds) + ' s: 1920 × 1080, ' + (R2 $dur) + ' s (the part all the cameras have: 13.2)' + $(if ($err) { ' · ' + $err } else { '' }))
      # (2.55.7) Without the clicks of the analysis: the change of the speed, no PDF (its speed and distances come with the clicks).
      $report0 = $a.GetType('Kinovea.ScreenManager.SwimSensorReport', $true)
      $pdf0 = $report0::OutputPath($output)
      Check (-not [System.IO.File]::Exists($pdf0)) '«όλα μαζί» without the clicks of the analysis: no PDF (the speed and the distances come with them)'

      # (2.55.0) The current ffmpeg beside the program (ffmpeg-swim, put there by the CI) makes «όλα μαζί» faster with the same
      # arguments: the same video with the ffmpeg of the program and again with the current one (its first start above is slowed by
      # the first reading of its file), the same number of images, the same size and rate, the images alike (PSNR between the two:
      # only the versions of x264 differ), each made by its own ffmpeg (the muxer in the file: Lavf 56 against a current one), and the
      # times. The switch of the program set through reflection (an assignment to a static field of a type in a variable of PowerShell
      # did not reach it: both videos came from the same ffmpeg, PSNR 83 dB).
      $cur = [System.IO.Path]::Combine($bin, 'ffmpeg-swim', 'ffmpeg.exe')
      if (Test-Path $cur) {
        function Cur($argList) {
          $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
          try { return (& $cur @argList 2>&1 | ForEach-Object { "$_" }) } finally { $ErrorActionPreference = $old }
        }
        $byProgram = [System.IO.Path]::Combine($videos, 'together-program.mp4')
        $byCurrent = [System.IO.Path]::Combine($videos, 'together-current.mp4')
        $useField = $compT.GetField('UseCurrentFfmpeg')
        $useField.SetValue($null, $false)
        $watch2 = [System.Diagnostics.Stopwatch]::StartNew()
        try { $err2 = $togT::MakeFrom($ff, $tk.psobject.BaseObject, $views, $rec, $sw.Signal, 'fs', $byProgram, $null, $none) } finally { $useField.SetValue($null, $true) }
        $watch2.Stop()
        $watch3 = [System.Diagnostics.Stopwatch]::StartNew()
        $err3 = $togT::MakeFrom($ff, $tk.psobject.BaseObject, $views, $rec, $sw.Signal, 'fs', $byCurrent, $null, $none)
        $watch3.Stop()
        $fellBack = [string]$compT.GetField('LastCurrentError').GetValue($null)
        if ($fellBack) { Write-Output ('  the current ffmpeg failed, «όλα μαζί» made by the one of the program: ' + $fellBack) }
        $okCurPipe = $false
        Write-Output ('  the drawing through a named pipe to the current ffmpeg: ' + [SynthSwim]::PipeProbe($cur, $work, 'named', [ref]$okCurPipe))
        $nNew = @(Cur @('-hide_banner', '-nostdin', '-v', 'error', '-i', $byCurrent, '-map', '0:v:0', '-f', 'framecrc', '-') | Where-Object { $_ -match '^\s*0,' }).Count
        $nOld = @(Cur @('-hide_banner', '-nostdin', '-v', 'error', '-i', $byProgram, '-map', '0:v:0', '-f', 'framecrc', '-') | Where-Object { $_ -match '^\s*0,' }).Count
        $heads = @(Cur @('-hide_banner', '-nostdin', '-i', $byCurrent, '-i', $byProgram))
        $streams = @($heads | Where-Object { $_ -match 'Stream #\d+:0.*Video' } | ForEach-Object { if ($_ -match '(\d{3,4}x\d{3,4}).*?(\d+(?:\.\d+)?) fps') { $Matches[1] + ' ' + $Matches[2] } })
        $muxers = @($heads | Where-Object { $_ -match '^\s*encoder\s*:\s*(Lavf[\d.]+)' } | ForEach-Object { if ($_ -match '(Lavf[\d.]+)') { $Matches[1] } })
        $psnr = @(Cur @('-hide_banner', '-nostdin', '-i', $byCurrent, '-i', $byProgram, '-lavfi', '[0:v][1:v]psnr', '-f', 'null', '-') | Where-Object { $_ -match 'PSNR' }) -join ' '
        $avg = if ($psnr -match 'average:(inf|[0-9.]+)') { $Matches[1] } else { '?' }
        $alike = $avg -eq 'inf' -or ($avg -ne '?' -and [double]::Parse($avg, $ci) -ge 35)
        $two = $muxers.Count -ge 2 -and $muxers[0] -ne $muxers[1] -and $muxers[1] -like 'Lavf56*' -and -not $fellBack
        Check ($null -eq $err2 -and $null -eq $err3 -and $nNew -gt 300 -and $nNew -eq $nOld -and $streams.Count -eq 2 -and $streams[0] -eq $streams[1] -and $alike -and $two) ('«όλα μαζί» with the current ffmpeg as with the one of the program: ' + $nNew + ' and ' + $nOld + ' images, ' + ($streams -join ' and ') + ', PSNR ' + $avg + ' dB, muxers ' + ($muxers -join ' and ') + '; made in ' + [Math]::Round($watch3.Elapsed.TotalSeconds, 1) + ' s (its first start ' + [Math]::Round($watch.Elapsed.TotalSeconds, 1) + ' s) against ' + [Math]::Round($watch2.Elapsed.TotalSeconds, 1) + ' s · ' + (@(Cur @('-hide_banner', '-version'))[0]) + $(if ($err2) { ' · ' + $err2 } else { '' }) + $(if ($err3) { ' · ' + $err3 } else { '' }))
      } else {
        Write-Output 'WARN no current ffmpeg beside the program (ffmpeg-swim): «όλα μαζί» with the one of the program only'
      }
      foreach ($at in @(1.0, 4.0, 9.0)) {
        Native @('-nostdin', '-v', 'error', '-ss', $at.ToString('0.000', $ci), '-i', $output, '-frames:v', '1', '-y', [System.IO.Path]::Combine($out, 'together-' + $at.ToString('0', $ci) + 's.png')) | ForEach-Object { Write-Output ('  ffmpeg: ' + $_) }
      }
      Check ([System.IO.File]::Exists([System.IO.Path]::Combine($out, 'together-4s.png'))) '«όλα μαζί»: its pictures at 1, 4 and 9 s'

      # The colours and the half transparent through the ffmpeg of the program (an old one): the drawing of 4 s, as the program draws
      # it, against the picture of the video at 4 s and the picture of the main camera then.
      $from = 0.0; $cams = $null
      $drawing = [SynthSwim]::TogetherDrawing($tk.psobject.BaseObject, $views, $rec, $sw.Signal, 'fs', $start, $way, 4.0, [ref]$from, [ref]$cams)
      $drawing.Save([System.IO.Path]::Combine($out, 'together-drawing-4s.png'), [System.Drawing.Imaging.ImageFormat]::Png)
      $main = $cams[0]
      $camPng = [System.IO.Path]::Combine($work, 'camera-4s.png')
      $camAt = $from + $views[0].Offset + 4.0 - 0.5 / 30
      Native @('-nostdin', '-v', 'error', '-seek_timestamp', '1', '-ss', $camAt.ToString('0.0000', $ci), '-i', $views[0].Path, '-frames:v', '1', '-vf', ('scale=' + $main.Width + ':' + $main.Height), '-y', $camPng) | ForEach-Object { Write-Output ('  ffmpeg: ' + $_) }
      $video = New-Object System.Drawing.Bitmap ([System.IO.Path]::Combine($out, 'together-4s.png'))
      $camera = New-Object System.Drawing.Bitmap $camPng
      $okC = $false
      try { $text = [SynthSwim]::TogetherColours($drawing, $video, $camera, $main, [ref]$okC) } finally { $video.Dispose(); $camera.Dispose(); $drawing.Dispose() }
      Check $okC ('«όλα μαζί»: ' + $text)

      # (2.56.9) Three cameras side by side with the two attempts of the athlete before it (a little slower) under it: the line of
      # the attempts under the name of the panel, their colours on its charts.
      [SynthSwim]::Pace = 0.95
      $b31 = [SynthSwim]::Make($false, 2, 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true)
      [SynthSwim]::Pace = 0.975
      $b32 = [SynthSwim]::Make($false, 3, 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true)
      [SynthSwim]::Pace = 1.0
      $from3 = 0.0; $cams3 = $null
      $d3 = [SynthSwim]::TogetherDrawingDay($tk.psobject.BaseObject, $views, $rec, $sw.Signal, 'fs', $start, $way, 4.0, [SynthSwim]::MarksOf($sw), [SynthAttempt[]]@($b31, $b32), [ref]$from3, [ref]$cams3)
      try {
        $d3.Save([System.IO.Path]::Combine($out, 'together-day-3cams-4s.png'), [System.Drawing.Imaging.ImageFormat]::Png)
        $coral3 = [SynthSwim]::ColourCount($d3, 255, 159, 107, 40, (New-Object System.Drawing.Rectangle 0, 0, $d3.Width, $d3.Height))
        Check ($coral3 -gt 150) ('«όλα μαζί» of three cameras with the two attempts before under it: the 2nd (coral) ' + $coral3 + ' px')
      } finally { $d3.Dispose() }

      # (2.55.0) Two cameras of a pole: the one named under the water first in the recording, drawn below the other; the moment and
      # the line of the time in the panel; the colours as before.
      $poleClips = @()
      foreach ($cut in @(@('Κοντάρι κάτω', 0.3), @('Κοντάρι πάνω', 0.0))) {
        $path = [System.IO.Path]::Combine($videos, 'P' + $poleClips.Count + '.mp4')
        Native @('-nostdin', '-v', 'error', '-i', $scene, '-ss', ([double]$cut[1]).ToString('0.000', $ci), '-t', '14', '-c:v', 'libx264', '-preset', 'ultrafast', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-strict', '-2', '-b:a', '128k', '-y', $path) | ForEach-Object { Write-Output ('  ffmpeg: ' + $_) }
        $poleClips += ,@($cut[0], $path)
      }
      $t1 = [DateTime]::Today.AddHours(12)
      foreach ($c in $poleClips) { $takesT::Started($c[0], 'C0000000000009', 'HERO12 Black', $t1) }
      $takesT::AddSignal($t1.AddSeconds(2))
      foreach ($c in $poleClips) { $takesT::Stopped($c[0], $t1.AddSeconds(14)) }
      $tp = @($takesT::Takes | Where-Object { $_.Start -eq $t1 })[0]
      foreach ($c in $poleClips) { $l = New-Object 'System.Collections.Generic.List[string]'; $l.Add($c[1]); $takesT::MarkDone($tp.Id, $c[0], 'GX02000' + $poleClips.IndexOf($c) + '.MP4', $l) }
      $tp = @($takesT::Takes | Where-Object { $_.Start -eq $t1 })[0]
      # (2.55.7) The clicks of the analysis kept with the recording (the head at 5 · 10 · 15 · 20, the touch): «όλα μαζί» and its PDF
      # with the speed and the distances known.
      $pm = New-Object 'System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[double,double]]'
      foreach ($k in $sw.Splits) { $pm.Add($k) }
      $pm.Add((New-Object 'System.Collections.Generic.KeyValuePair[double,double]' -ArgumentList $sw.Touch, 24.3))
      $kept = $takesT::SetSensorMarks($tp.Id, $pm)
      $again = $takesT::SetSensorMarks($tp.Id, $pm)
      $tp = @($takesT::Takes | Where-Object { $_.Start -eq $t1 })[0]
      Check ($kept -and -not $again -and $tp.SensorMarks.Count -eq 5) ('the clicks of the analysis kept with the recording: ' + $tp.SensorMarks.Count + ' (the same again not written)')
      $pviews = $compT::Views($tp.psobject.BaseObject)
      foreach ($v in $pviews) { $e = $null; $null = $compT::Probe($ff, $v, [ref]$e) }
      $compT::LineUp($ff, $pviews, $none, $tp.psobject.BaseObject)
      $pway = ''
      $pstart = $togT::SensorAtFirst($ff, $tp.psobject.BaseObject, $pviews, $rec, $sw.Signal, $none, [ref]$pway)
      $poutput = [System.IO.Path]::Combine($videos, 'together-pole.mp4')
      $err = $togT::MakeFrom($ff, $tp.psobject.BaseObject, $pviews, $rec, $sw.Signal, 'fs', $poutput, $null, $none)
      Check ($null -eq $err -and [System.IO.File]::Exists($poutput)) ('«όλα μαζί» of a pole made: ' + (($pviews | ForEach-Object { $_.Camera + ' ' + (R2 $_.Offset) + ' s (' + $_.Way + ')' }) -join ', ') + $(if ($err) { ' · ' + $err } else { '' }))
      # (2.55.0) Its PDF beside it, with the pictures of the two cameras at the moments the sensor found.
      $reportT = $a.GetType('Kinovea.ScreenManager.SwimSensorReport', $true)
      $ppdf = $reportT::OutputPath($poutput)
      $pok = [System.IO.File]::Exists($ppdf)
      if ($pok) { Copy-Item $ppdf ([System.IO.Path]::Combine($out, 'attempt-report-pole.pdf')) }
      Check ($pok -and (Get-Item $ppdf).Length -gt 60000) ('the PDF of the attempt beside «όλα μαζί» of a pole: ' + $(if ($pok) { [System.IO.Path]::GetFileName($ppdf) + ' (' + [Math]::Round((Get-Item $ppdf).Length / 1024) + ' kB)' } else { 'not made' }))
      Native @('-nostdin', '-v', 'error', '-ss', '4.000', '-i', $poutput, '-frames:v', '1', '-y', [System.IO.Path]::Combine($out, 'together-pole-4s.png')) | ForEach-Object { Write-Output ('  ffmpeg: ' + $_) }
      $pfrom = 0.0; $pcams = $null
      $pdrawing = [SynthSwim]::TogetherDrawing($tp.psobject.BaseObject, $pviews, $rec, $sw.Signal, 'fs', $pstart, $pway, 4.0, $pm, [ref]$pfrom, [ref]$pcams)
      $pdrawing.Save([System.IO.Path]::Combine($out, 'together-pole-drawing-4s.png'), [System.Drawing.Imaging.ImageFormat]::Png)
      $under = [Array]::IndexOf(@($pviews | ForEach-Object { $_.Camera }), 'Κοντάρι κάτω')
      Check ($pcams.Length -eq 2 -and $pcams[$under].Y -eq 540 -and $pcams[1 - $under].Y -eq 0 -and $pcams[0].Width -eq 960 -and $pcams[1].Height -eq 540) ('«όλα μαζί» of a pole: one over the other, the camera under the water below (' +
        (($pcams | ForEach-Object { $_.X.ToString() + ',' + $_.Y + ' ' + $_.Width + '×' + $_.Height }) -join '; ') + ')')
      $pmain = $pcams[0]
      $pcamPng = [System.IO.Path]::Combine($work, 'pole-camera-4s.png')
      $pcamAt = $pfrom + $pviews[0].Offset + 4.0 - 0.5 / 30
      Native @('-nostdin', '-v', 'error', '-seek_timestamp', '1', '-ss', $pcamAt.ToString('0.0000', $ci), '-i', $pviews[0].Path, '-frames:v', '1', '-vf', ('scale=' + $pmain.Width + ':' + $pmain.Height), '-y', $pcamPng) | ForEach-Object { Write-Output ('  ffmpeg: ' + $_) }
      $pvideo = New-Object System.Drawing.Bitmap ([System.IO.Path]::Combine($out, 'together-pole-4s.png'))
      $pcamera = New-Object System.Drawing.Bitmap $pcamPng
      $okP2 = $false
      try { $ptext = [SynthSwim]::TogetherColours($pdrawing, $pvideo, $pcamera, $pmain, 4000, [ref]$okP2) } finally { $pvideo.Dispose(); $pcamera.Dispose(); $pdrawing.Dispose() }
      Check $okP2 ('«όλα μαζί» of a pole: ' + $ptext)

      # (2.56.8) The same with the two attempts of the athlete before it under it (a little slower), in their colours.
      [SynthSwim]::Pace = 0.95
      $bef1 = [SynthSwim]::Make($false, 2, 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true)
      [SynthSwim]::Pace = 0.975
      $bef2 = [SynthSwim]::Make($false, 3, 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true)
      [SynthSwim]::Pace = 1.0
      $dfrom = 0.0; $dcams = $null
      $ddrawing = [SynthSwim]::TogetherDrawingDay($tp.psobject.BaseObject, $pviews, $rec, $sw.Signal, 'fs', $pstart, $pway, 4.0, $pm, [SynthAttempt[]]@($bef1, $bef2), [ref]$dfrom, [ref]$dcams)
      try {
        $ddrawing.Save([System.IO.Path]::Combine($out, 'together-day-4s.png'), [System.Drawing.Imaging.ImageFormat]::Png)
        $violetT = [SynthSwim]::ColourCount($ddrawing, 183, 156, 255, 40, (New-Object System.Drawing.Rectangle 996, 368, 888, 330))
        $coralT = [SynthSwim]::ColourCount($ddrawing, 255, 159, 107, 40, (New-Object System.Drawing.Rectangle 996, 368, 888, 330))
        Check ($violetT -gt 150 -and $coralT -gt 150) ('«όλα μαζί» of a pole with the two attempts before under it: on its speed the 1st (violet) ' + $violetT + ' px, the 2nd (coral) ' + $coralT + ' px')
      } finally { $ddrawing.Dispose() }

      # (2.56.9) With five attempts before it: the line of the attempts shorter («Π5»), the 5th (yellow) on its speed.
      $bef5 = @()
      foreach ($pc in @(@(7, 0.93), @(8, 0.945), @(9, 0.96), @(10, 0.975), @(11, 0.99))) {
        [SynthSwim]::Pace = $pc[1]
        $bef5 += ,([SynthSwim]::Make($false, $pc[0], 0.7, [double[]]@(0.0, 0.0, 0.0), [double[]]@(0.03, -0.02, 0.04), 0.025, 0.02, 0.10, $true))
      }
      [SynthSwim]::Pace = 1.0
      $d6 = [SynthSwim]::TogetherDrawingDay($tp.psobject.BaseObject, $pviews, $rec, $sw.Signal, 'fs', $pstart, $pway, 4.0, $pm, [SynthAttempt[]]$bef5, [ref]$dfrom, [ref]$dcams)
      try {
        $d6.Save([System.IO.Path]::Combine($out, 'together-day-6s.png'), [System.Drawing.Imaging.ImageFormat]::Png)
        $yellowT = [SynthSwim]::ColourCount($d6, 255, 216, 77, 40, (New-Object System.Drawing.Rectangle 996, 368, 888, 330))
        Check ($yellowT -gt 100) ('«όλα μαζί» of a pole with five attempts before it: on its speed the 5th (yellow) ' + $yellowT + ' px')
      } finally { $d6.Dispose() }
    } catch { [SynthSwim]::Pace = 1.0; Check $false ('«όλα μαζί»: ' + (Cause $_.Exception)) }
  }

  $c = [SynthSwim]::Make($false, 4, 0.7, [double[]]@(0.0, 0.0, 0.0))
  $an0 = [SynthSwim]::Run($c, $true)
  [SynthSwim]::Clip($c, 2.2 * 9.80665)
  $anC = [SynthSwim]::Run($c, $true)
  Check ($an0.ClippedAcc -eq 0 -and $an0.ClippedGyro -eq 0 -and $anC.ClippedAcc -gt 0 -and @($anC.Notes | Where-Object { "$_" -like '*end of its range*' }).Count -ge 1) ('a strong entry beyond the range of the accelerometer (2.2 g): ' + $anC.ClippedAcc + ' samples marked (none without it)')
} catch { Check $false ('the analysis of the sensor: ' + (Cause $_.Exception)) }

# ---- (2.55.7) The English of the new texts.
try {
  $mapE = $a.GetType('Kinovea.ScreenManager.SwimLangEnglish', $true).GetField('Map', [System.Reflection.BindingFlags]'Static,NonPublic,Public').GetValue($null)
  $keysE = @('Από το σήμα ως τα {0} μ. (κεφάλι)', 'Σήμα → 15 μ.: με το κλικ των 15 μ.', 'Δεμένο στα κλικ {0} μ. και στο σήμα (0 μ.)', 'μετά τα {0} μ. δεν μετράει',
    'Χωρίς κλικ: πώς αλλάζει η ταχύτητα κάθε στιγμή, η τροχιά και το ρολάρισμα (ακριβή)', 'Μεταβολή ταχύτητας', 'πάνω από το 0 κερδίζει, κάτω χάνει', 'ΜΕΤΑΒΟΛΗ',
    'ΤΡΟΧΙΑ ΙΣΧΙΟΥ', 'χωρίς κλικ αποστάσεων: βγαίνει με τα κλικ της ανάλυσης', 'η ταχύτητα σε m/s και η απόσταση έρχονται με τα κλικ {0} μ. της ανάλυσης στο Kinovea')
  # (2.56.8) The attempts of the athlete that day together.
  $keysE += @('Προσπάθειες στα γραφήματα', 'Μόνο η τρέχουσα', 'Όλες', 'κλικ: την κρύβεις ή τη δείχνεις', 'ΤΩΡΑ', 'ίδιος αθλητής · σήμερα', 'η μόνη του αθλητή σήμερα',
    'Όλες οι προσπάθειες είναι κρυμμένες: πάτα το κουμπί μιας από πάνω.', '15 μ.', 'Ταχ. κολύμβησης ≈', 'Ταχ. κολύμβησης', 'οι ενδιάμεσες αποστάσεις', 'Μήκος κύκλου ≈', 'κτυπ.', 'πράσινο: ο καλύτερος χρόνος',
    '+{0} ακόμη στα γραφήματα', 'χρόνος από το σήμα (s)', 'χρόνος από την πρώτη κίνηση (s)', 'απόσταση ≈ (m)', 'Βίντεο της εγγραφής', 'σε σειρά', 'από «Βίντεο GoPro»',
    'κατεβαίνει', '«όλα μαζί» με τις προσπάθειες που φαίνονται', 'φτιάχνεται το «όλα μαζί»', 'όλα τα βίντεο εδώ · «όλα μαζί» σε λίγο',
    'τα βίντεο δεν κατεβαίνουν μόνα τους: μενού του αισθητήρα', '«όλα μαζί» μόλις έρθουν τα βίντεο', 'Αυτή η καταγραφή', 'Στα γραφήματα', 'αυτή', 'Προσπάθεια {0}', 'Π')
  $missingE = @($keysE | Where-Object { -not $mapE.ContainsKey($_) })
  Check ($missingE.Count -eq 0) ('the English of the new texts of the sensor (' + $missingE.Count + ' missing: ' + ($missingE -join ' | ') + ')')
} catch { Check $false ('the English of the new texts of the sensor: ' + (Cause $_.Exception)) }

# ---- (2.56.0) The clicks of the distances above the videos of a recording (in any Kinovea): kept with the log of the sensor (its
# companion, one writer at a time across the programs), where each video of the recording is on the clock of the sensor (kept by
# «όλα μαζί»), «όλα μαζί» made again for them (at once when asked, else once they rest); the bar drawn in its states (to -out).
try {
  $storeT = $a.GetType('Kinovea.ScreenManager.SwimSensorCompanion', $true)
  $clicksT = $a.GetType('Kinovea.ScreenManager.SwimSensorClicks', $true)
  $dirK = [System.IO.Path]::Combine($work, 'clicks')
  New-Item -ItemType Directory -Force -Path $dirK | Out-Null
  $utf8 = New-Object System.Text.UTF8Encoding($false)
  $logK = [System.IO.Path]::Combine($dirK, 'clicks_Αισθητήρας.sbem')
  [System.IO.File]::WriteAllBytes($logK, [byte[]]@(1, 2, 3))
  $jsonK = [System.IO.Path]::ChangeExtension($logK, '.json')
  [System.IO.File]::WriteAllText($jsonK, "{`n  ""format"": ""Kinovea Swim motion sensor 1"",`n  ""hornsUtc"": [`n    ""2026-12-11T09:00:02.0000000Z""`n  ]`n}", $utf8)
  $oldVideo = [System.IO.Path]::Combine($dirK, 'old_Όλα μαζί.mp4')
  [System.IO.File]::WriteAllBytes($oldVideo, [byte[]]@(0))
  $vids = New-Object 'System.Collections.Generic.Dictionary[string,double]'
  $vids[$oldVideo] = 101.25; $vids[[System.IO.Path]::Combine($dirK, 'gone.mp4')] = 99.0; $vids[[System.IO.Path]::Combine($dirK, 'cam1.mp4')] = 100.0
  $k1 = $storeT::KeepVideos($logK, $vids, 103.4, $true, $null)
  $vids2 = New-Object 'System.Collections.Generic.Dictionary[string,double]'
  $newVideo = [System.IO.Path]::Combine($dirK, 'new_Όλα μαζί.mp4')
  $vids2[$newVideo] = 101.3
  $k2 = $storeT::KeepVideos($logK, $vids2, 103.4, $true, $null)
  $oK = $storeT::Read($logK)
  $heardK = $false
  $hornK = $storeT::Horn($oK, [ref]$heardK)
  $atOld = $storeT::VideoAt0($oK, $oldVideo.ToUpperInvariant())
  $atNew = $storeT::VideoAt0($oK, $newVideo)
  $atGone = $storeT::VideoAt0($oK, [System.IO.Path]::Combine($dirK, 'gone.mp4'))
  $textK = [System.IO.File]::ReadAllText($jsonK)
  Check ($k1 -and $k2 -and [Math]::Abs($atOld - 101.25) -lt 1e-9 -and [Math]::Abs($atNew - 101.3) -lt 1e-9 -and [double]::IsNaN($atGone) -and [Math]::Abs($hornK - 103.4) -lt 1e-9 -and $heardK -and
    $textK.Contains('2026-12-11T09:00:02.0000000Z') -and $textK.Contains('Kinovea Swim motion sensor 1')) ('where the videos of a recording are on the clock of the sensor, kept with its log: «όλα μαζί» at ' + (R2 $atNew) + ' s (the one it replaced still there: ' + (R2 $atOld) + ' s, any case of its name; one gone from the disk dropped), the horn at ' + (R2 $hornK) + ' s heard, the rest of the companion as it was')

  $c1 = [Activator]::CreateInstance($clicksT)
  $c1.Kind = 'start'; $c1.Source = 'bar'
  $c1.Set(10, 106.1); $c1.Set(5, 104.62); $c1.Set(15, 107.95); $c1.Set(10, 106.08)
  $c1.Changed = '2026-12-11T09:05:00.0000000Z'
  $kc = $storeT::KeepClicks($logK, $c1)
  $b1 = $storeT::ClicksOf($logK)
  $h1 = $b1.Head()
  Check ($kc -and $b1.At.Count -eq 3 -and $h1.Count -eq 3 -and [Math]::Abs($h1[0].Key - 104.62) -lt 1e-9 -and $h1[0].Value -eq 5 -and [Math]::Abs($h1[1].Key - 106.08) -lt 1e-9 -and $h1[2].Value -eq 15 -and [double]::IsNaN($b1.Touch)) ('the clicks of a start kept with the log: ' + (($h1 | ForEach-Object { [string]$_.Value + ' m at ' + (R2 $_.Key) + ' s' }) -join ', ') + ' (one clicked again: at its new time)')

  $null = $storeT::KeepVideos($logK, $vids2, 103.4, $true, '2026-12-11T09:05:00.0000000Z')
  $c2 = [Activator]::CreateInstance($clicksT)
  $c2.Kind = 'swim'
  foreach ($m in @(@(5, 104.6), @(10, 106.1), @(15, 107.9), @(20, 109.7), @(25, 111.6))) { $c2.Set($m[0], $m[1]) }
  $c2.Changed = '2026-12-11T09:06:00.0000000Z'
  $null = $storeT::KeepClicks($logK, $c2)
  $b2 = $storeT::ClicksOf($logK)
  $h2 = $b2.Head()
  Check ($b2.MadeFor -eq '2026-12-11T09:05:00.0000000Z' -and $h2.Count -eq 5 -and [Math]::Abs($h2[4].Value - 24.3) -lt 1e-9 -and [Math]::Abs($b2.Touch - 111.6) -lt 1e-9) ('the clicks of a swim of 25 m: the touch as the head 0.7 m short of it (' + (R2 $h2[4].Value) + ' m) and the touch; what «όλα μαζί» was made with kept by it only (' + $b2.MadeFor + ')')

  $q = [TimeSpan]::FromSeconds(8)
  $askedK = $false
  $at = { param($s) [DateTime]::new(2026, 12, 11, 9, 6, $s, [DateTimeKind]::Utc) }
  $r1 = $storeT::RemakeWanted($b2, (& $at 3), $q, [ref]$askedK); $a1 = $askedK
  $r2 = $storeT::RemakeWanted($b2, (& $at 9), $q, [ref]$askedK); $a2 = $askedK
  $b2.Full = $b2.Changed
  $r3 = $storeT::RemakeWanted($b2, (& $at 1), $q, [ref]$askedK); $a3 = $askedK
  $b2.MadeFor = $b2.Changed
  $r4 = $storeT::RemakeWanted($b2, (& $at 30), $q, [ref]$askedK)
  $c3 = [Activator]::CreateInstance($clicksT); $c3.Kind = 'turn'; $c3.Set(-5, 100.0); $c3.Changed = '2026-12-11T09:06:00.0000000Z'
  $r5 = $storeT::RemakeWanted($c3, (& $at 30), $q, [ref]$askedK)
  $c4 = [Activator]::CreateInstance($clicksT); $c4.Changed = '2026-12-11T09:06:00.0000000Z'
  $r6 = $storeT::RemakeWanted($c4, (& $at 30), $q, [ref]$askedK)
  $c4.MadeFor = '2026-12-11T09:05:00.0000000Z'
  $r7 = $storeT::RemakeWanted($c4, (& $at 30), $q, [ref]$askedK)
  Check ((-not $r1) -and $r2 -and -not $a2 -and $r3 -and $a3 -and -not $r4 -and -not $r5 -and -not $r6 -and $r7) ('«όλα μαζί» made again for the clicks: not while they change (3 s), once they rest (8 s), at once when asked (shown when made), not again once made with them; not for a turn; not for no click unless it was made with some')

  $logN = [System.IO.Path]::Combine($dirK, 'nocompanion_Αισθητήρας.sbem')
  [System.IO.File]::WriteAllBytes($logN, [byte[]]@(1))
  $kn = $storeT::KeepClicks($logN, $c1)
  $kNone = $storeT::KeepClicks([System.IO.Path]::Combine($dirK, 'none.sbem'), $c1)
  $bn = $storeT::ClicksOf($logN)
  Check ($kn -and $null -ne $bn -and $bn.At.Count -eq 3 -and -not $kNone -and -not [System.IO.File]::Exists([System.IO.Path]::Combine($dirK, 'none.json'))) ('a log that came without its companion gets one for its clicks; no log, no companion')

  # The distances of «όλα μαζί» and its PDF: the clicks kept with the log first (the bar, the analysis), the ones of 2.55.7 else.
  $takeT2 = $a.GetType('Kinovea.ScreenManager.SwimTake', $true)
  $sensT2 = $a.GetType('Kinovea.ScreenManager.SwimTakeSensor', $true)
  $togT2 = $a.GetType('Kinovea.ScreenManager.SwimTakeTogether', $true)
  $tkK = [Activator]::CreateInstance($takeT2)
  $tkK.Sensor = [Activator]::CreateInstance($sensT2)
  $tkK.Sensor.Path = $logN
  $mk = $togT2::MarksOf($tkK)
  $tkK.Sensor.Path = [System.IO.Path]::Combine($dirK, 'none.sbem')
  $mk0 = $togT2::MarksOf($tkK)
  Check ($null -ne $mk -and $mk.Count -eq 3 -and $mk[0].Value -eq 5 -and [Math]::Abs($mk[2].Key - 107.95) -lt 1e-9 -and $null -eq $mk0) ('«όλα μαζί» and its PDF with the clicks kept with the log: ' + $(if ($mk) { (($mk | ForEach-Object { [string]$_.Value + ' m' }) -join ' · ') } else { 'none' }))

  # Each video of a recording on the clock of the sensor: «όλα μαζί» and the video of all the cameras from `from` of the first view,
  # each camera by its offset from the first.
  $viewT2 = $a.GetType('Kinovea.ScreenManager.SwimCompositeView', $true)
  $views2 = [Activator]::CreateInstance([System.Collections.Generic.List``1].MakeGenericType($viewT2))
  foreach ($vv in @(@('C:\v\a.mp4', 0.0), @('C:\v\b.mp4', 0.8))) { $cv = [Activator]::CreateInstance($viewT2); $cv.Path = $vv[0]; $cv.Offset = $vv[1]; $views2.Add($cv) }
  $tkK.Composite = 'C:\v\all.mp4'
  $map = $togT2::VideosAt0($tkK, $views2, 'C:\v\together.mp4', 50.0, 1.25)
  Check ($map.Count -eq 4 -and [Math]::Abs($map['c:\v\TOGETHER.mp4'] - 51.25) -lt 1e-9 -and [Math]::Abs($map['C:\v\all.mp4'] - 51.25) -lt 1e-9 -and [Math]::Abs($map['C:\v\a.mp4'] - 50.0) -lt 1e-9 -and [Math]::Abs($map['C:\v\b.mp4'] - 49.2) -lt 1e-9) ('each video of a recording on the clock of the sensor: «όλα μαζί» and the video of all the cameras ' + (R2 $map['C:\v\together.mp4']) + ' s, the cameras ' + (R2 $map['C:\v\a.mp4']) + ' / ' + (R2 $map['C:\v\b.mp4']) + ' s at their second 0')

  # (2.56.1) The drawing of «όλα μαζί» at the images a second of the video (at 25 the graphics stood still for 3 images of 4 at 100).
  foreach ($cv in $views2) { $cv.Fps = 100 }
  $layoutT = $a.GetType('Kinovea.ScreenManager.TogetherLayout', $true)
  # (A list given to Invoke in @() is unrolled into its items: the static call instead.)
  $layout2 = $layoutT::For($views2)
  $argsAt100 = $togT2::Arguments($views2, $layout2, 0.5, 10.0, 100.0, 'pipe-x', 'out-x.mp4')
  $rate100 = $togT2::DrawRate(100.0); $rate0 = $togT2::DrawRate(0.0)
  Check ($argsAt100 -match '-framerate 100 -i "pipe-x"' -and $rate100 -eq 100 -and $rate0 -eq 25) ('the drawing of «όλα μαζί» at the images a second of the video: ' + $rate100 + ' at 100 (25 when none known), its input «' + ([regex]::Match($argsAt100, '-framerate [0-9.]+ -i "pipe-x"').Value) + '»')

  # The bar above the videos in its states (fictional clicks), as the mockup «Μακέτα κλικ 5-10-15 πάνω από το βίντεο».
  $barT = $a.GetType('Kinovea.ScreenManager.SwimClicksBar', $true)
  $draw = $barT.GetMethod('Drawing', [System.Reflection.BindingFlags]'Static,NonPublic')
  function BarOf($clicks, [string]$kind, [double]$at0, [double]$horn, [bool]$heard, [string]$result, [string]$note, [bool]$waiting, [string]$name) {
    $bmp = $draw.Invoke($null, [object[]]@($clicks.psobject.BaseObject, $kind, $at0, $horn, $heard, $result, $note, $waiting, 1600, 64))
    if ($out) { $bmp.Save([System.IO.Path]::Combine($out, 'clicks-bar-' + $name + '.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    return $bmp
  }
  $none0 = [Activator]::CreateInstance($clicksT); $none0.Kind = 'start'
  $two = [Activator]::CreateInstance($clicksT); $two.Kind = 'start'; $two.Set(5, 104.62); $two.Set(10, 106.08)
  $all3 = [Activator]::CreateInstance($clicksT); $all3.Kind = 'start'; $all3.Set(5, 104.62); $all3.Set(10, 106.08); $all3.Set(15, 107.95)
  $swim3 = [Activator]::CreateInstance($clicksT); $swim3.Kind = 'swim'; $swim3.Set(5, 104.6); $swim3.Set(10, 106.1); $swim3.Set(15, 107.9)
  $turn1 = [Activator]::CreateInstance($clicksT); $turn1.Kind = 'turn'; $turn1.Set(-5, 98.2)
  $nan = [double]::NaN
  $pBefore = BarOf $none0 'start' 101.3 103.4 $true '' '' $false 'start-before'
  $pTwo = BarOf $two 'start' 101.3 103.4 $true '' '' $false 'start-two'
  $pDone = BarOf $all3 'start' 101.3 103.4 $true '15 μ. σε 4.55 s · μέγιστη 6.12 m/s' 'ταχύτητα δεμένη στα κλικ' $false 'start-done'
  $pWait = BarOf $all3 'start' 101.3 103.4 $true '' '' $true 'waiting'
  $pSwim = BarOf $swim3 'swim' 101.3 103.4 $false '' '' $false 'swim'
  $pTurn = BarOf $turn1 'turn' 101.3 $nan $false '' '' $false 'turn'
  $pNo = BarOf $none0 'start' $nan $nan $false '' '' $false 'no-video'
  # Narrow (two screens, the bars of the analysis on the sides): the hint, then the signal, then the right button made smaller.
  $narrow = $draw.Invoke($null, [object[]]@($swim3.psobject.BaseObject, 'swim', 101.3, 103.4, $true, '', '', $false, 700, 64))
  if ($out) { $narrow.Save([System.IO.Path]::Combine($out, 'clicks-bar-swim-narrow.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
  $narrow.Dispose()
  $green = [SynthSwim]::CountNear($pDone, 92, 220, 140, 12)
  $amberTwo = [SynthSwim]::CountNear($pTwo, 255, 190, 92, 12)
  $greenTwo = [SynthSwim]::CountNear($pTwo, 92, 220, 140, 12)
  $greenNo = [SynthSwim]::CountNear($pNo, 92, 220, 140, 12)
  $amberWait = [SynthSwim]::CountNear($pWait, 255, 190, 92, 12)
  Check ($green -gt 400 -and $greenTwo -gt 200 -and $greenTwo -lt $green -and $amberTwo -gt 150 -and $greenNo -eq 0 -and $amberWait -gt 100) ('the bar of the clicks: the clicked green (' + $green + ' px with all three, ' + $greenTwo + ' with two), the next amber (' + $amberTwo + ' px), none green before «όλα μαζί» puts the video on the clock, «ετοιμάζεται…» while asked (' + $amberWait + ' px amber)')
  foreach ($p in @($pBefore, $pTwo, $pDone, $pWait, $pSwim, $pTurn, $pNo)) { $p.Dispose() }

  # Its English.
  $mapK = $a.GetType('Kinovea.ScreenManager.SwimLangEnglish', $true).GetField('Map', [System.Reflection.BindingFlags]'Static,NonPublic,Public').GetValue($null)
  $keysK = @('ΚΛΙΚ ΑΠΟΣΤΑΣΕΩΝ', 'ΚΟΛΥΜΒΗΣΗ 25 Μ.', 'Πλήρης ανάλυση ▶', 'ετοιμάζεται…', '0 μ. · σήμα', '0 μ. · τοίχος', '0 μ. · κίνηση', 'από την κόρνα', 'από το ρολόι',
    'χωρίς κόρνα', '25 μ. · άγγιγμα', '25 μ. (άγγιγμα)', '{0} σε {1} s · μέγιστη {2} m/s', 'ταχύτητα δεμένη στα κλικ ± {0} m/s', 'ταχύτητα δεμένη στα κλικ',
    'περιμένει το «Όλα μαζί»', 'το νέο «Όλα μαζί» και το PDF γίνονται', 'ανοίγει εδώ μόνο του σε ~30 s', 'το «Όλα μαζί» δεν ήρθε ακόμα',
    'είναι ανοιχτό το Kinovea των καμερών;', 'η ταχύτητα της στροφής: σε επόμενη έκδοση', 'στο καρέ που το κεφάλι περνά το σημάδι',
    '← → ένα καρέ · ξανά σε άλλο καρέ: διορθώνεται · δεξί κλικ: σβήνει', 'χωρίς κόρνα: οι χρόνοι από την πρώτη κίνηση', '0 μ. ο τοίχος · τα κλικ κρατιούνται', '0 μ.',
    'εκεί μπαίνει το βίντεο στο ρολόι του αισθητήρα', 'η επαφή', 'βρίσκει πού πέφτει το βίντεο στο ρολόι του αισθητήρα…', 'λίγα δευτερόλεπτα')
  $missingK = @($keysK | Where-Object { -not $mapK.ContainsKey($_) })
  Check ($missingK.Count -eq 0) ('the English of the bar of the clicks (' + $missingK.Count + ' missing: ' + ($missingK -join ' | ') + ')')
} catch { Check $false ('the clicks of the distances: ' + (Cause $_.Exception)) }

# ---- (2.56.2) A «όλα μαζί» replaced for the clicks stays when it has an analysis of its own (its .swim.json, its copy in the
# settings folder, its folder of exports): what was analysed on it is not left without its video; the others go once nothing has
# them open. The file of the recordings held a moment (put in its place by its writer) is read again, not taken as empty.
try {
  $flagsS = [System.Reflection.BindingFlags]'Static,NonPublic'
  $dirS = [System.IO.Path]::Combine($work, 'superseded')
  New-Item -ItemType Directory -Force -Path $dirS | Out-Null
  $keptS = [System.IO.Path]::Combine($dirS, 'kept_Όλα μαζί.mp4')
  $goneS = [System.IO.Path]::Combine($dirS, 'gone_Όλα μαζί.mp4')
  $folderS = [System.IO.Path]::Combine($dirS, 'folder_Όλα μαζί.mp4')
  foreach ($p in @($keptS, $goneS, $folderS)) { [System.IO.File]::WriteAllBytes($p, [byte[]]@(0)) }
  $managerT = $a.GetType('Kinovea.ScreenManager.SwimAnalysisManager', $true)
  $has0 = $managerT::HasAnalysis($keptS)
  [System.IO.File]::WriteAllText($keptS + '.swim.json', '{}')
  New-Item -ItemType Directory -Force -Path ($folderS + '.swim') | Out-Null
  $has1 = $managerT::HasAnalysis($keptS); $has2 = $managerT::HasAnalysis($folderS); $has3 = $managerT::HasAnalysis($goneS)
  $autoT = $a.GetType('Kinovea.ScreenManager.SwimTogetherAuto', $true)
  $listS = $autoT.GetField('superseded', $flagsS).GetValue($null)
  foreach ($p in @($keptS, $goneS, $folderS)) { $listS.Add((New-Object 'System.Collections.Generic.KeyValuePair[string,datetime]' -ArgumentList $p, ([DateTime]::UtcNow))) }
  $null = $autoT.GetMethod('CleanSuperseded', $flagsS).Invoke($null, [object[]]@())
  Check ((-not $has0) -and $has1 -and $has2 -and (-not $has3) -and [System.IO.File]::Exists($keptS) -and [System.IO.File]::Exists($folderS) -and (-not [System.IO.File]::Exists($goneS)) -and $listS.Count -eq 0) ('«όλα μαζί» replaced for the clicks: kept with an analysis of its own (its .swim.json: ' + [System.IO.File]::Exists($keptS) + ', its folder .swim: ' + [System.IO.File]::Exists($folderS) + '), the one without it deleted (' + (-not [System.IO.File]::Exists($goneS)) + '), none left to look at (' + $listS.Count + ')')

  $takesS = $a.GetType('Kinovea.ScreenManager.SwimGoProTakes', $true)
  $countS = @($takesS::Takes).Count
  $takesS::Save()
  $fileS = [string]$takesS.GetProperty('FilePath', $flagsS).GetValue($null)
  $tryS = $takesS.GetMethod('TryLoad', $flagsS)
  $heldS = $null; $freeS = $null; $argsH = [object[]]@($null); $argsF = [object[]]@($null); $msS = -1
  $fsS = New-Object System.IO.FileStream($fileS, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
  try {
    $watchS = [System.Diagnostics.Stopwatch]::StartNew()
    $heldS = $tryS.Invoke($null, $argsH)
    $msS = $watchS.ElapsedMilliseconds
  } finally { $fsS.Dispose() }
  $freeS = $tryS.Invoke($null, $argsF)
  $nS = if ($null -ne $argsF[0]) { $argsF[0].Takes.Count } else { -1 }
  Check ((-not $heldS) -and $null -eq $argsH[0] -and $msS -ge 400 -and $freeS -and $nS -eq $countS) ('the file of the recordings held by its writer: not read as empty (tried again for ' + $msS + ' ms, then «not read»: the recordings read before stay), read whole once free (' + $nS + ' of ' + $countS + ')')
} catch { Check $false ('the analysed «όλα μαζί» and the file of the recordings: ' + (Cause $_.Exception)) }

# ---- (2.56.3) A log of the sensor that came after «όλα μαζί» was made without it (its first download did not come whole: tried again
# by itself): «όλα μαζί» made again with it; not for a log that came at once, nor before «όλα μαζί» is made; the text of the row.
try {
  $dirL = [System.IO.Path]::Combine($work, 'latelog')
  New-Item -ItemType Directory -Force -Path $dirL | Out-Null
  $logL = [System.IO.Path]::Combine($dirL, 'late_Αισθητήρας.sbem'); [System.IO.File]::WriteAllBytes($logL, [byte[]]@(1, 2, 3))
  $togL = [System.IO.Path]::Combine($dirL, 'late_Όλα μαζί.mp4'); [System.IO.File]::WriteAllBytes($togL, [byte[]]@(0))
  $takeTL = $a.GetType('Kinovea.ScreenManager.SwimTake', $true)
  $sensTL = $a.GetType('Kinovea.ScreenManager.SwimTakeSensor', $true)
  $autoTL = $a.GetType('Kinovea.ScreenManager.SwimTogetherAuto', $true)
  $tkL = [Activator]::CreateInstance($takeTL)
  $tkL.Sensor = [Activator]::CreateInstance($sensTL)
  # (2.56.4) Known by their times: «όλα μαζί» written before the log (made without it), or after it (made with it).
  $tkL.Sensor.Path = $logL; $tkL.Together = $togL
  [System.IO.File]::SetLastWriteTimeUtc($togL, [DateTime]::UtcNow.AddMinutes(-2)); [System.IO.File]::SetLastWriteTimeUtc($logL, [DateTime]::UtcNow.AddMinutes(-1))
  $late1 = $autoTL::RemakeForLateLog($tkL)
  [System.IO.File]::SetLastWriteTimeUtc($togL, [DateTime]::UtcNow)
  $late0 = $autoTL::RemakeForLateLog($tkL)
  $tkL.Together = [System.IO.Path]::Combine($dirL, 'not made.mp4')
  $lateN = $autoTL::RemakeForLateLog($tkL)
  $mapL = $a.GetType('Kinovea.ScreenManager.SwimLangEnglish', $true).GetField('Map', [System.Reflection.BindingFlags]'Static,NonPublic,Public').GetValue($null)
  $keyL = 'η καταγραφή δεν κατέβηκε ακόμα · ξαναδοκιμάζει μόνη της: φέρε τον αισθητήρα έξω από το νερό, κοντά στον υπολογιστή'
  Check ($late1 -and (-not $late0) -and (-not $lateN) -and $mapL.ContainsKey($keyL)) ('«όλα μαζί» made again for a log of the sensor that came after it: ' + $late1 + ' (made after the log: ' + $late0 + ', «όλα μαζί» not made yet: ' + $lateN + '); the text of the row in English: ' + $mapL.ContainsKey($keyL))
} catch { Check $false ('«όλα μαζί» for a log of the sensor that came later: ' + (Cause $_.Exception)) }

# ---- (2.56.7) A remake of «όλα μαζί» goes beside the one there (a new name), never over it: the window of the videos may have opened
# that one meanwhile (at the pool the remake for the log of the sensor could not take its place and was not shown).
try {
  $dirR = [System.IO.Path]::Combine($work, 'remake')
  New-Item -ItemType Directory -Force -Path $dirR | Out-Null
  $camR = [System.IO.Path]::Combine($dirR, 'GX010001.MP4'); [System.IO.File]::WriteAllBytes($camR, [byte[]]@(0))
  $takeTR = $a.GetType('Kinovea.ScreenManager.SwimTake', $true)
  $camTR = $a.GetType('Kinovea.ScreenManager.SwimTakeCamera', $true)
  $autoTR = $a.GetType('Kinovea.ScreenManager.SwimTogetherAuto', $true)
  $tkR = [Activator]::CreateInstance($takeTR)
  $tkR.Start = [DateTime]::Now
  $cR = [Activator]::CreateInstance($camTR); $cR.Alias = 'Πάνω'; $cR.Targets.Add($camR)
  $tkR.Cameras.Add($cR)
  $b0 = $null; $first = $autoTR::RemakeOutput($tkR, $false, [ref]$b0)
  [System.IO.File]::WriteAllBytes($first, [byte[]]@(0))
  $tkR.Together = $first
  $b1 = $null; $again = $autoTR::RemakeOutput($tkR, $true, [ref]$b1)
  $b2 = $null; $same = $autoTR::RemakeOutput($tkR, $false, [ref]$b2)
  $okR = ($null -eq $b0) -and ($null -ne $first) -and ($b1 -eq $first) -and ($again -ne $first) -and ([System.IO.Path]::GetDirectoryName($again) -eq $dirR) -and (-not [System.IO.File]::Exists($again)) -and ($null -eq $b2)
  Check $okR ('a remake of «όλα μαζί» beside the one there: ' + [System.IO.Path]::GetFileName($again) + ' (the one it replaces: ' + [System.IO.Path]::GetFileName([string]$b1) + ')')
} catch { Check $false ('a remake of «όλα μαζί» beside the one there: ' + (Cause $_.Exception)) }

if ($fails -gt 0) { Write-Output ('si_ci: ' + $fails + ' checks failed'); exit 1 }
Write-Output 'si_ci ok: a sensor on the hips gives the speed, the events, the strokes, the kicks and the roll of fictional attempts'
exit 0
