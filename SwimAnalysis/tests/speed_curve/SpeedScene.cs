// SpeedScene.cs: the helper of sc_ci.ps1 (Kinovea Swim 2.52.0), compiled by Add-Type (C# 5) against the DLLs of the build.
// FICTIONAL swims only: a speed of the head given as a function of time (the block, the flight, the entry, the glide, the kicks), the
// places of the head as cameras of a wall would see them for a swimmer in lane 3 (images of about 6.8 m that overlap, a lens that holds
// more metres at its sides than in its middle, three marks of a pole), and underwater side views of a swimmer drawn through the Bayer
// filter of a colour camera and written as Kinovea writes the recordings of the gray cameras (MJPEGWriter, libjpeg-turbo). No real image.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Kinovea.ScreenManager;
using Kinovea.Video;
using Kinovea.Video.FFMpeg;
using KFormat = Kinovea.Services.ImageFormat;
using KRotation = Kinovea.Services.ImageRotation;

public static class SpeedScene
{
    // ------------------------------------------------------------------ the lens: metres along the lane across an image
    // The metres from the middle of the image at the place x of the width (0..1): a (u + k u³ / 3), u = x − 0.5; the scale a (1 + k u²).
    public static double LensMetres(double x, double nominal, double k)
    {
        double a = nominal / (1 + k / 12.0), u = x - 0.5;
        return a * (u + k * u * u * u / 3.0);
    }

    // The place of the width where the metres from the middle are 'm' (Newton).
    public static double LensPlace(double m, double nominal, double k)
    {
        double a = nominal / (1 + k / 12.0), u = m / a;
        for (int i = 0; i < 30; i++)
        {
            double f = u + k * u * u * u / 3.0 - m / a, d = 1 + k * u * u;
            u -= f / d;
        }
        return u + 0.5;
    }

    // Three marks of a pole along the lane (left, middle, right of the image) and their metres through this lens.
    public static SwimPoleMark[] Marks(double nominal, double k)
    {
        double[][] spans = { new[] { 0.06, 0.34 }, new[] { 0.36, 0.64 }, new[] { 0.66, 0.94 } };
        SwimPoleMark[] marks = new SwimPoleMark[spans.Length];
        for (int i = 0; i < spans.Length; i++)
        {
            SwimPoleMark m = new SwimPoleMark();
            m.A = (float)spans[i][0];
            m.B = (float)spans[i][1];
            m.Metres = LensMetres(spans[i][1], nominal, k) - LensMetres(spans[i][0], nominal, k);
            marks[i] = m;
        }
        return marks;
    }

    // ------------------------------------------------------------------ a fictional start from the signal
    public const double React = 0.15, TakeOff = 0.75, Entry = 1.0, Start = 0.35;

    // The speed of the head (m/s) at t seconds from the horn: still on the block, pushed off it, in the air, into the water (a fast drop,
    // then the glide slows down), the kicks from 1.4 s on.
    public static double StartSpeed(double t)
    {
        if (t < React) return 0;
        if (t < TakeOff) return 4.6 * Math.Pow((t - React) / (TakeOff - React), 1.5);
        if (t < Entry) return 4.6 + 0.2 * (t - TakeOff) / (Entry - TakeOff);
        double v = 2.2 + 2.6 * Math.Exp(-(t - Entry) / 0.35);
        if (t > 1.4) v += 0.25 * Math.Min(1, (t - 1.4) / 0.5) * Math.Sin(2 * Math.PI * 2.2 * (t - 1.4));
        return v;
    }

    private static double[] startPlaces;
    private const double StartStep = 0.0005, StartLongest = 8.0;

    // The metres of the head from the wall at t (the speed summed every half millisecond).
    public static double StartPlace(double t)
    {
        if (startPlaces == null)
        {
            int n = (int)(StartLongest / StartStep) + 2;
            startPlaces = new double[n];
            startPlaces[0] = Start;
            for (int i = 1; i < n; i++)
                startPlaces[i] = startPlaces[i - 1] + 0.5 * (StartSpeed((i - 1) * StartStep) + StartSpeed(i * StartStep)) * StartStep;
        }
        if (t <= 0) return Start;
        double f = t / StartStep;
        int j = Math.Min(startPlaces.Length - 2, (int)f);
        return startPlaces[j] + (startPlaces[j + 1] - startPlaces[j]) * (f - j);
    }

    // The true speed where the head is at 'metres' (after it moved): the time of that place found by halves.
    public static double StartSpeedAt(double metres)
    {
        double lo = React, hi = StartLongest;
        if (metres <= StartPlace(lo)) return 0;
        for (int i = 0; i < 60; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (StartPlace(mid) < metres) lo = mid; else hi = mid;
        }
        return StartSpeed(0.5 * (lo + hi));
    }

    // The places of the head as one camera sees them: every 1/fps s from 'from' to 'to', where its image ('distance' metres at its line,
    // 'nominal' metres across, lens k) sees the head, with a little noise (parts of the width); the swimmer goes to the right.
    public static List<SwimLineSample> Seen(double distance, double line, double nominal, double k, double fps, double from, double to, double noise, int seed)
    {
        Random r = new Random(seed);
        List<SwimLineSample> samples = new List<SwimLineSample>();
        double atLine = LensMetres(line, nominal, k);
        for (double t = from; t <= to + 1e-9; t += 1.0 / fps)
        {
            double m = StartPlace(t);
            double x = LensPlace(m - distance + atLine, nominal, k);
            if (x < 0 || x > 1) continue;
            double n = (r.NextDouble() + r.NextDouble() + r.NextDouble() - 1.5) * 2.0 * noise;
            samples.Add(new SwimLineSample(t, (float)Math.Max(0, Math.Min(1, x + n))));
        }
        return samples;
    }

    // A track of a camera of the wall (the swimmer to the right): its scale from the three marks of the pole, else its nominal width alone.
    public static SwimLiveTrack Track(string camera, double distance, double line, double nominal, double k, List<SwimLineSample> samples, bool flight, bool poles)
    {
        SwimLiveTrack t = new SwimLiveTrack();
        t.Camera = camera;
        t.Distance = distance;
        t.Line = (float)line;
        t.Way = 1;
        t.Flight = flight;
        t.Exact = true;
        t.Samples = samples;
        if (poles)
        {
            t.Poles = new List<SwimPoleMark>(Marks(nominal, k));
            t.Width = SwimWallScale.Of(0, t.Poles).Across(0, 1);
        }
        else
        {
            t.Width = nominal;
        }
        return t;
    }

    // The cameras of a wall for the fictional start, a swimmer in lane 3: out of the water at the blocks (the wall at 0.12 of its width,
    // 6 m across), under the water at 2.5, 5, 10 and 15 m (6.8 m across, a lens that holds 8 % more metres at its sides), 100 images a
    // second. Without the camera of 10 m when asked (a gap in the curve).
    public static List<SwimLiveTrack> StartTracks(bool poles, bool withTen)
    {
        List<SwimLiveTrack> tracks = new List<SwimLiveTrack>();
        tracks.Add(Track("Κάμερα 1", 0, 0.12, 6.0, 0.2, Seen(0, 0.12, 6.0, 0.2, 100, -0.2, Entry, 0.002, 11), true, poles));
        double[] distances = { 2.5, 5, 10, 15 };
        for (int i = 0; i < distances.Length; i++)
        {
            if (!withTen && distances[i] == 10) continue;
            tracks.Add(Track("Κάμερα " + (i + 2), distances[i], 0.5, 6.8, 0.35, Seen(distances[i], 0.5, 6.8, 0.35, 100, Entry + 0.02, 7.5, 0.0015, 20 + i), false, poles));
        }
        return tracks;
    }

    // The truth of the fictional start: the highest speed in the air, and in the water from 'from' metres on.
    public static double StartTopAir()
    {
        double top = 0;
        for (double t = 0; t <= Entry + 1e-9; t += 0.001) top = Math.Max(top, StartSpeed(t));
        return top;
    }

    public static double StartTopWater(double from)
    {
        double top = 0;
        for (double t = Entry; t <= 7.5; t += 0.001)
            if (StartPlace(t) >= from) top = Math.Max(top, StartSpeed(t));
        return top;
    }

    public static Error CompareStart(List<List<SwimSpeedPoint>> parts, double from, double to)
    {
        return Compare(parts, StartSpeedAt, from, to);
    }

    public static Error CompareKick(List<List<SwimSpeedPoint>> parts, double from, double to)
    {
        return Compare(parts, KickSpeedAt, from, to);
    }

    public static Error CompareConstant(List<List<SwimSpeedPoint>> parts, double value, double from, double to)
    {
        return Compare(parts, delegate(double m) { return value; }, from, to);
    }

    // ------------------------------------------------------------------ underwater side views of a kicking swimmer, as recorded files
    public const int W = 960, H = 544, Fps = 100;
    public const double HornSeconds = 0.5, FileSeconds = 5.0;

    // The head under the water from the horn: 2.1 m/s with a kick every 1/2.2 s (± 0.3 m/s), from 1.6 m.
    public static double KickSpeed(double t)
    {
        return 2.1 + 0.3 * Math.Sin(2 * Math.PI * 2.2 * t);
    }

    public static double KickPlace(double t)
    {
        double w = 2 * Math.PI * 2.2;
        return 1.6 + 2.1 * t - 0.3 / w * (Math.Cos(w * t) - 1);
    }

    public static double KickSpeedAt(double metres)
    {
        double lo = -1, hi = 10;
        for (int i = 0; i < 60; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (KickPlace(mid) < metres) lo = mid; else hi = mid;
        }
        return KickSpeed(0.5 * (lo + hi));
    }

    // The time the head reaches 'metres'.
    public static double KickTimeAt(double metres)
    {
        double lo = -1, hi = 10;
        for (int i = 0; i < 60; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (KickPlace(mid) < metres) lo = mid; else hi = mid;
        }
        return 0.5 * (lo + hi);
    }

    // The thickness (m) of the body this far behind the tips of the hands (0: not the body): thin arms in front of the head, the shoulders.
    static readonly double[,] Profile = { { 0.00, 0.15, 0.06 }, { 0.15, 0.45, 0.085 }, { 0.45, 0.70, 0.22 }, { 0.70, 1.10, 0.29 },
        { 1.10, 1.40, 0.24 }, { 1.40, 1.80, 0.17 }, { 1.80, 2.20, 0.11 }, { 2.20, 2.45, 0.08 } };
    const double HeadBack = 0.45;

    static double Thickness(double s)
    {
        for (int p = 0; p < Profile.GetLength(0); p++)
            if (s >= Profile[p, 0] && s < Profile[p, 1]) return Profile[p, 2];
        return 0;
    }

    static uint state = 2463534242;

    static double Noise()
    {
        double s = 0;
        for (int k = 0; k < 4; k++)
        {
            state ^= state << 13; state ^= state >> 17; state ^= state << 5;
            s += (state & 0xFFFF) / 65535.0;
        }
        return (s - 2.0) * 1.732;
    }

    // One raw frame (Y800 through an RGGB filter) of a camera centred at 'centre' metres (its line at the middle), at t s from the horn.
    public static byte[] Frame(double t, double centre, double nominal, double k)
    {
        state = (uint)(2463534242u ^ (uint)((t + 10) * 100003)) | 1u;
        byte[] img = new byte[W * H];
        double ppm = W / nominal;
        double head = KickPlace(t), tips = head + HeadBack;
        double axis = H * 0.45;

        // Each column: the metres of the lane it shows, the body there (its top and bottom rows; none: top > bottom), the light on the water.
        double[] top = new double[W], bottom = new double[W], ripple = new double[W];
        for (int x = 0; x < W; x++)
        {
            double m = centre + LensMetres((x + 0.5) / W, nominal, k);
            double s = tips - m, th = Thickness(s);
            top[x] = 1;
            bottom[x] = 0;
            if (th > 0)
            {
                double off = s > 1.2 ? 0.16 * ((s - 1.2) / 1.25) * Math.Sin(2 * Math.PI * 2.2 * t - s * 2) : 0;
                double yc = axis + off * ppm, half = th * ppm / 2;
                top[x] = yc - half;
                bottom[x] = yc + half;
            }
            ripple[x] = 6 * Math.Sin(x / 37.0 + t * 5);
        }

        for (int y = 0; y < H; y++)
        {
            double water = 150 + (95 - 150) * y / (H - 1.0), wave = Math.Sin(y / 23.0 - t * 3);
            bool rope = y >= 30 && y < 40, line = y >= (int)(H * 0.86) && y < (int)(H * 0.89), evenRow = (y & 1) == 0;
            for (int x = 0; x < W; x++)
            {
                double g = water + ripple[x] * wave;
                if (rope) g += ((x / 40) % 2 == 0) ? 50 : -25;
                if (line) g -= 35;

                // The swimmer: darker than the water, his legs moving up and down with the kicks.
                if (y >= top[x] && y < bottom[x]) g = 40;

                // Through the Bayer filter: red, green, green, blue.
                bool evenCol = (x & 1) == 0;
                double f = evenRow ? (evenCol ? 0.8 : 1.0) : (evenCol ? 1.0 : 0.9);
                g = g * f + 3 * Noise();
                img[y * W + x] = (byte)Math.Max(0, Math.Min(255, Math.Round(g)));
            }
        }
        return img;
    }

    // A recorded file of one camera, as Kinovea writes those of the gray cameras: HornSeconds before the horn to FileSeconds after it.
    public static string Write(string path, double centre, double nominal, double k)
    {
        MJPEGWriter writer = new MJPEGWriter();
        VideoInfo info = new VideoInfo();
        info.OriginalSize = new Size(W, H);
        double interval = 1000.0 / Fps;
        SaveResult open = writer.OpenSavingContext(path, info, "mp4", KFormat.Y800, false, interval, interval, KRotation.Rotate0);
        if (open != SaveResult.Success)
            return "open " + open;

        SwimRecordJpeg jpeg = SwimRecordJpeg.For(KFormat.Y800, W, H, true, false);
        int frames = (int)Math.Round((HornSeconds + FileSeconds) * Fps), saved = 0;
        for (int i = 0; i < frames; i++)
        {
            byte[] f = Frame(i / (double)Fps - HornSeconds, centre, nominal, k);
            int n = jpeg != null ? jpeg.Compress(f, f.Length) : 0;
            SaveResult r = n > 0 ? writer.SaveFrame(KFormat.JPEG, jpeg.Buffer, n, true) : writer.SaveFrame(KFormat.Y800, f, f.Length, true);
            if (r == SaveResult.Success) saved++;
        }

        writer.CloseSavingContext(true);
        writer.Dispose();
        if (jpeg != null)
            jpeg.Dispose();
        return saved == frames ? "" : "saved " + saved + " of " + frames;
    }

    public static void LoadReaders()
    {
        List<Type> readers = new List<Type>();
        readers.Add(typeof(VideoReaderFFMpeg));
        VideoTypeManager.LoadVideoReaders(readers);
    }

    // ------------------------------------------------------------------ the checks of a curve against the truth
    public class Error
    {
        public int Count;
        public double Rms;
        public double Worst;
        public double At = double.NaN;
        public double Correlation = double.NaN;
        public double From = double.NaN, To = double.NaN;
    }

    // The instantaneous speed of a curve against a true speed (by metres), from 'from' to 'to' metres; the correlation of the changes
    // around the trend (the kicks seen).
    public static Error Compare(List<List<SwimSpeedPoint>> parts, Func<double, double> truth, double from, double to)
    {
        Error e = new Error();
        double se = 0;
        List<double> a = new List<double>(), b = new List<double>();
        foreach (List<SwimSpeedPoint> part in parts)
        {
            foreach (SwimSpeedPoint p in part)
            {
                if (p.Metres < from || p.Metres > to) continue;
                double v = truth(p.Metres), d = p.Speed - v;
                se += d * d;
                e.Count++;
                if (Math.Abs(d) > e.Worst) { e.Worst = Math.Abs(d); e.At = p.Metres; }
                if (double.IsNaN(e.From) || p.Metres < e.From) e.From = p.Metres;
                if (double.IsNaN(e.To) || p.Metres > e.To) e.To = p.Metres;
                a.Add(p.Speed);
                b.Add(v);
            }
        }

        if (e.Count > 0)
            e.Rms = Math.Sqrt(se / e.Count);
        if (a.Count > 10)
        {
            double ma = 0, mb = 0;
            for (int i = 0; i < a.Count; i++) { ma += a[i]; mb += b[i]; }
            ma /= a.Count; mb /= b.Count;
            double sab = 0, saa = 0, sbb = 0;
            for (int i = 0; i < a.Count; i++) { sab += (a[i] - ma) * (b[i] - mb); saa += (a[i] - ma) * (a[i] - ma); sbb += (b[i] - mb) * (b[i] - mb); }
            if (saa > 0 && sbb > 0) e.Correlation = sab / Math.Sqrt(saa * sbb);
        }
        return e;
    }
}
