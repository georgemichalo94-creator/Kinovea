// RecordBench.cs: the helper of rj_ci.ps1 (Kinovea Swim 2.51.0), compiled by Add-Type (C# 5) against the DLLs of the build.
// A fictional pool seen raw through the Bayer filter of a colour camera (RGGB), as the Baumer cameras give it (Y800, 1920x1088), written
// as Kinovea writes a recording (MJPEGWriter): compressed by the program (SwimRecordJpeg, libjpeg-turbo) or by the encoder of FFmpeg as
// before; read back by the reader of Kinovea (VideoReaderFFMpeg) and compared with the frames given; the time of each, one camera and
// five at once; and libjpeg-turbo at other qualities (for the record of the choice). No real image: everything is drawn here.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Kinovea.ScreenManager;
using Kinovea.Video;
using Kinovea.Video.FFMpeg;
using KFormat = Kinovea.Services.ImageFormat;
using KRotation = Kinovea.Services.ImageRotation;

public static class RecordBench
{
    public const int W = 1920, H = 1088, Fps = 50;

    // ------------------------------------------------------------------ the fictional pool
    private static uint seed = 2463534242;

    private static double Noise()
    {
        // About a unit gaussian from four uniforms of a xorshift.
        double s = 0;
        for (int k = 0; k < 4; k++)
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            s += (seed & 0xFFFF) / 65535.0;
        }
        return (s - 2.0) * 1.732;
    }

    /// <summary>The frame at this index (50 fps): water with waves and glints, four ropes of red and white floats, the black line, a
    /// swimmer with a yellow cap and its splash, vignetting and the noise of the sensor, through the Bayer filter (RGGB).</summary>
    public static byte[] Frame(int index)
    {
        seed = (uint)(2463534242u ^ (uint)(index * 2654435761u));
        if (seed == 0) seed = 1;
        double t = index / (double)Fps;
        byte[] img = new byte[W * H];
        int[] ropes = { 150, 420, 690, 960 };
        double headX = 300 + 700 * t, headY = 555;
        double cx0 = W / 2.0, cy0 = H / 2.0, rr = cx0 * cx0 + cy0 * cy0;
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                double w = 18 * Math.Sin(0.021 * x + 0.013 * y + 2.1 * t) + 12 * Math.Sin(0.047 * x - 0.029 * y - 3.3 * t)
                    + 8 * Math.Sin(0.13 * x + 0.11 * y + 7.0 * t);
                double g = Math.Sin(0.06 * x + 0.9 * t) * Math.Sin(0.05 * y - 0.7 * t);
                double glint = g > 0 ? 60 * g * g * g : 0;
                double R = 30 + 0.4 * w + glint, G = 110 + w + glint, B = 140 + 0.8 * w + glint;

                // The black line at the bottom of the lane of the swimmer, bent by the waves.
                double lineY = y + 3 * Math.Sin(0.05 * x + t);
                if (lineY > 540 && lineY < 570 && x > 80 && x < 1840)
                {
                    R = 25 + 0.2 * w; G = 45 + 0.3 * w; B = 70 + 0.3 * w;
                }

                // The ropes: discs of floats, red and white in turn, shaded.
                foreach (int ry in ropes)
                {
                    double dy = y - ry;
                    if (dy < -14 || dy > 14)
                        continue;
                    int k = (x + 3600) / 36;
                    double dx = x - (18 + 36 * (k - 100));
                    double e = dx * dx / 256.0 + dy * dy / 196.0;
                    if (e <= 1)
                    {
                        double shade = 0.65 + 0.35 * Math.Sqrt(1 - e);
                        bool red = (k % 2) == 0;
                        R = (red ? 210 : 235) * shade; G = (red ? 40 : 235) * shade; B = (red ? 35 : 235) * shade;
                    }
                }

                // The swimmer: the body behind the head, the cap, the splash in front of the head.
                double bx = (x - (headX - 110)) / 120.0, by = (y - headY) / 22.0;
                if (bx * bx + by * by <= 1)
                {
                    double shade = 0.7 + 0.3 * Math.Sqrt(Math.Max(0, 1 - by * by));
                    R = 205 * shade; G = 150 * shade; B = 125 * shade;
                }

                double hx = x - headX, hy = y - headY;
                if (hx * hx + hy * hy <= 256)
                {
                    R = 240; G = 200; B = 20;
                }
                else if (hx > 0 && hx < 60 && hy > -40 && hy < 40)
                {
                    double foam = Math.Sin(0.9 * x + 1.7 * y + 13 * t) * Math.Sin(0.7 * y - 1.1 * x - 9 * t);
                    if (foam > 0.2)
                    {
                        double f = Math.Min(1, (foam - 0.2) * 2) * (1 - hx / 60.0);
                        R += (245 - R) * f; G += (245 - G) * f; B += (245 - B) * f;
                    }
                }

                double ddx = x - cx0, ddy = y - cy0;
                double vignette = 1 - 0.25 * (ddx * ddx + ddy * ddy) / rr;
                double v = ((y & 1) == 0) ? ((x & 1) == 0 ? R : G) : ((x & 1) == 0 ? G : B);
                v = v * vignette;
                // The noise of the sensor: a little in the dark, about 2 levels in the middle grays (shot noise).
                v += Noise() * (0.6 + 0.15 * Math.Sqrt(Math.Max(0, v)));
                img[y * W + x] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : (int)(v + 0.5)));
            }
        }

        return img;
    }

    /// <summary>The frames of the checks (kept here: PowerShell does not pass a list of arrays as it is).</summary>
    private static List<byte[]> frames = new List<byte[]>();

    public static int MakeFrames(int count)
    {
        frames = new List<byte[]>();
        for (int i = 0; i < count; i++)
            frames.Add(Frame(i));
        return frames.Count;
    }

    public static byte[] Original(int index)
    {
        return frames[index % frames.Count];
    }

    // ------------------------------------------------------------------ the compressor of the program
    public static SwimRecordJpeg Compressor(KFormat format, bool topDown, bool uncompressed)
    {
        return SwimRecordJpeg.For(format, W, H, topDown, uncompressed);
    }

    // ------------------------------------------------------------------ a file written as Kinovea writes a recording
    public class Written
    {
        public string Path;
        public string Open;
        public int Saved;
        public int Compressed;
        public double MsCompress;
        public double MsWrite;
        public double KbFrame;
    }

    public static Written Write(string path, string container, int count, bool turbo)
    {
        Written w = new Written();
        w.Path = path;
        MJPEGWriter writer = new MJPEGWriter();
        VideoInfo info = new VideoInfo();
        info.OriginalSize = new Size(W, H);
        double interval = 1000.0 / Fps;
        SaveResult open = writer.OpenSavingContext(path, info, container, KFormat.Y800, false, interval, interval, KRotation.Rotate0);
        w.Open = open.ToString();
        if (open != SaveResult.Success)
            return w;

        SwimRecordJpeg jpeg = turbo ? SwimRecordJpeg.For(KFormat.Y800, W, H, true, false) : null;
        Stopwatch sc = new Stopwatch(), sw = new Stopwatch();
        for (int i = 0; i < count; i++)
        {
            byte[] f = frames[i % frames.Count];
            int n = 0;
            if (jpeg != null)
            {
                sc.Start();
                n = jpeg.Compress(f, f.Length);
                sc.Stop();
            }

            sw.Start();
            SaveResult r = n > 0 ? writer.SaveFrame(KFormat.JPEG, jpeg.Buffer, n, true) : writer.SaveFrame(KFormat.Y800, f, f.Length, true);
            sw.Stop();
            if (r == SaveResult.Success)
                w.Saved++;
            if (n > 0)
                w.Compressed++;
        }

        writer.CloseSavingContext(true);
        writer.Dispose();
        if (jpeg != null)
            jpeg.Dispose();

        w.MsCompress = sc.Elapsed.TotalMilliseconds / count;
        w.MsWrite = sw.Elapsed.TotalMilliseconds / count;
        w.KbFrame = File.Exists(path) ? new FileInfo(path).Length / 1024.0 / count : 0;
        return w;
    }

    // ------------------------------------------------------------------ read back by the reader of Kinovea
    public class ReadBack
    {
        public string Open;
        public int Frames;
        public int Width;
        public int Height;
        public double Fps;
        public double PerFrame;
        public long Duration;
        public int Compared;
        public double Psnr;
        public double MeanDiff;
        public int MaxDiff;
        public int MaxChroma;
        public bool InOrder = true;
    }

    public static void LoadReaders()
    {
        List<Type> readers = new List<Type>();
        readers.Add(typeof(VideoReaderFFMpeg));
        VideoTypeManager.LoadVideoReaders(readers);
    }

    public static ReadBack Read(string path, int count)
    {
        ReadBack res = new ReadBack();
        VideoReader reader = VideoTypeManager.GetVideoReader(Path.GetExtension(path));
        if (reader == null)
        {
            res.Open = "no reader";
            return res;
        }

        reader.Options = VideoOptions.Default;
        OpenVideoResult o = reader.Open(path);
        res.Open = o.ToString();
        if (o != OpenVideoResult.Success)
            return res;

        double se = 0, sum = 0;
        long n = 0;
        try
        {
            VideoInfo info = reader.Info;
            res.Fps = info.FramesPerSeconds;
            res.PerFrame = info.AverageTimeStampsPerFrame;
            res.Duration = info.DurationTimeStamps;
            reader.BeforeFrameEnumeration();
            try
            {
                bool more = reader.MoveTo(info.FirstTimeStamp, info.FirstTimeStamp);
                int last = -1;
                while (true)
                {
                    VideoFrame frame = reader.Current;
                    if (frame == null || frame.Image == null)
                        break;

                    int index = res.PerFrame > 0 ? (int)Math.Round((frame.Timestamp - info.FirstTimeStamp) / res.PerFrame) : res.Frames;
                    if (index != last + 1)
                        res.InOrder = false;
                    last = index;
                    if (res.Frames == 0)
                    {
                        res.Width = frame.Image.Width;
                        res.Height = frame.Image.Height;
                    }

                    res.Frames++;
                    if (index >= 0 && index < count && index % 7 == 0)
                    {
                        Compare(frame.Image, frames[index % frames.Count], ref se, ref sum, ref n, ref res.MaxDiff, ref res.MaxChroma);
                        res.Compared++;
                    }

                    if (!more)
                        break;
                    more = reader.MoveNext(0, true);
                }
            }
            finally
            {
                reader.AfterFrameEnumeration();
            }
        }
        finally
        {
            if (reader.Loaded)
                reader.Close();
        }

        if (n > 0)
        {
            double mse = se / n;
            res.Psnr = mse > 0 ? 10 * Math.Log10(255.0 * 255.0 / mse) : 99;
            res.MeanDiff = sum / n;
        }

        return res;
    }

    /// <summary>The image read (any pixel format) against the gray frame given: the green, and red and blue against green.</summary>
    private static void Compare(Bitmap image, byte[] gray, ref double se, ref double sum, ref long n, ref int maxDiff, ref int maxChroma)
    {
        if (image.Width != W || image.Height != H)
            return;

        System.Drawing.Imaging.BitmapData data = image.LockBits(new Rectangle(0, 0, W, H), System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try
        {
            byte[] row = new byte[W * 3];
            for (int y = 0; y < H; y++)
            {
                Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, row.Length);
                for (int x = 0; x < W; x++)
                {
                    int b = row[x * 3], g = row[x * 3 + 1], r = row[x * 3 + 2];
                    int d = g - gray[y * W + x];
                    se += d * d;
                    sum += d;
                    n++;
                    if (Math.Abs(d) > maxDiff)
                        maxDiff = Math.Abs(d);
                    int c = Math.Max(Math.Abs(r - g), Math.Abs(b - g));
                    if (c > maxChroma)
                        maxChroma = c;
                }
            }
        }
        finally
        {
            image.UnlockBits(data);
        }
    }

    // ------------------------------------------------------------------ five cameras at once
    public class Run
    {
        public double Seconds;
        public int Saved;
    }

    /// <summary>The seconds to write count frames on each of the cameras at once (each its thread, as in Kinovea), opened before.</summary>
    public static Run Together(string dir, string container, int cameras, int count, bool turbo)
    {
        MJPEGWriter[] writers = new MJPEGWriter[cameras];
        SwimRecordJpeg[] jpegs = new SwimRecordJpeg[cameras];
        string[] paths = new string[cameras];
        int[] done = new int[cameras];
        double interval = 1000.0 / Fps;
        for (int c = 0; c < cameras; c++)
        {
            paths[c] = Path.Combine(dir, "together_" + (turbo ? "turbo" : "ffmpeg") + "_" + c + ".mp4");
            writers[c] = new MJPEGWriter();
            VideoInfo info = new VideoInfo();
            info.OriginalSize = new Size(W, H);
            writers[c].OpenSavingContext(paths[c], info, container, KFormat.Y800, false, interval, interval, KRotation.Rotate0);
            jpegs[c] = turbo ? SwimRecordJpeg.For(KFormat.Y800, W, H, true, false) : null;
        }

        ManualResetEvent go = new ManualResetEvent(false);
        Thread[] threads = new Thread[cameras];
        for (int c = 0; c < cameras; c++)
        {
            int cam = c;
            threads[c] = new Thread(delegate ()
            {
                go.WaitOne();
                for (int i = 0; i < count; i++)
                {
                    byte[] f = frames[(i + cam * 3) % frames.Count];
                    SwimRecordJpeg j = jpegs[cam];
                    int n = j != null ? j.Compress(f, f.Length) : 0;
                    SaveResult r = n > 0 ? writers[cam].SaveFrame(KFormat.JPEG, j.Buffer, n, true) : writers[cam].SaveFrame(KFormat.Y800, f, f.Length, true);
                    if (r == SaveResult.Success)
                        done[cam]++;
                }
            });
            threads[c].IsBackground = true;
            threads[c].Start();
        }

        Stopwatch s = Stopwatch.StartNew();
        go.Set();
        foreach (Thread t in threads)
            t.Join();
        s.Stop();

        Run run = new Run();
        run.Seconds = s.Elapsed.TotalSeconds;
        for (int c = 0; c < cameras; c++)
        {
            writers[c].CloseSavingContext(true);
            writers[c].Dispose();
            if (jpegs[c] != null)
                jpegs[c].Dispose();
            run.Saved += done[c];
            try { File.Delete(paths[c]); } catch { }
        }

        return run;
    }

    // ------------------------------------------------------------------ libjpeg-turbo at other qualities
    [DllImport("turbojpeg.dll")]
    private static extern IntPtr tjInitCompress();
    [DllImport("turbojpeg.dll")]
    private static extern int tjDestroy(IntPtr handle);
    [DllImport("turbojpeg.dll")]
    private static extern uint tjBufSize(int width, int height, int jpegSubsamp);
    [DllImport("turbojpeg.dll")]
    private static extern int tjCompressFromYUVPlanes(IntPtr handle, IntPtr[] srcPlanes, int width, int[] strides, int height, int subsamp,
        ref IntPtr jpegBuf, ref uint jpegSize, int jpegQual, int flags);

    public class Quality
    {
        public int Q;
        public double Ms;
        public double Kb;
        public double Psnr;
    }

    public static Quality Bench(int q, int passes, bool grayJpeg)
    {
        int cw = (W + 1) / 2, ch = (H + 1) / 2;
        byte[] neutral = new byte[cw * ch];
        for (int i = 0; i < neutral.Length; i++)
            neutral[i] = 128;
        IntPtr chroma = Marshal.AllocHGlobal(neutral.Length);
        Marshal.Copy(neutral, 0, chroma, neutral.Length);
        uint cap = tjBufSize(W, H, 2);
        byte[] output = new byte[cap];
        GCHandle po = GCHandle.Alloc(output, GCHandleType.Pinned);
        IntPtr handle = tjInitCompress();
        IntPtr[] planes = new IntPtr[] { IntPtr.Zero, chroma, chroma };
        int[] strides = new int[] { W, cw, cw };
        Stopwatch s = new Stopwatch();
        long bytes = 0;
        int counted = 0;
        double se = 0, sum = 0;
        long n = 0;
        int maxDiff = 0, maxChroma = 0;
        try
        {
            for (int p = 0; p < passes; p++)
            {
                for (int i = 0; i < frames.Count; i++)
                {
                    GCHandle pi = GCHandle.Alloc(frames[i], GCHandleType.Pinned);
                    planes[0] = pi.AddrOfPinnedObject();
                    IntPtr buffer = po.AddrOfPinnedObject();
                    uint size = cap;
                    s.Start();
                    // (TJSAMP_GRAY 3: one component, only the Y plane is read; TJSAMP_420 2: the gray with neutral colour planes.)
                    int r = tjCompressFromYUVPlanes(handle, planes, W, strides, H, grayJpeg ? 3 : 2, ref buffer, ref size, q, 1024 | 2048);
                    s.Stop();
                    pi.Free();
                    if (r != 0)
                        throw new InvalidOperationException("tjCompressFromYUVPlanes failed at quality " + q);
                    if (p == passes - 1)
                    {
                        bytes += size;
                        counted++;
                        if (i % 6 == 0)
                        {
                            using (MemoryStream ms = new MemoryStream(output, 0, (int)size))
                            using (Bitmap decoded = new Bitmap(ms))
                                Compare(decoded, frames[i], ref se, ref sum, ref n, ref maxDiff, ref maxChroma);
                        }
                    }
                }
            }
        }
        finally
        {
            tjDestroy(handle);
            po.Free();
            Marshal.FreeHGlobal(chroma);
        }

        Quality res = new Quality();
        res.Q = q;
        res.Ms = s.Elapsed.TotalMilliseconds / (passes * frames.Count);
        res.Kb = bytes / 1024.0 / Math.Max(1, counted);
        double mse = n > 0 ? se / n : 0;
        res.Psnr = mse > 0 ? 10 * Math.Log10(255.0 * 255.0 / mse) : 99;
        return res;
    }
}
