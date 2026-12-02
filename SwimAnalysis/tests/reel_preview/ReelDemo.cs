// (2.47.0) The demo for the coaches: three fictional races (a short and a long individual event, a relay of four), the graphics of the
// video drawn by the program just built at 25 images a second on a transparent image, packed for H.264 (the colour premultiplied in the
// top half, the opacity in grey in the bottom half) and made into MP4 by the ffmpeg of the build; what the program sends to the Google
// Sheet for the report of the same races (the PDF, the slides and the posts of the demo made from the same numbers); the times of the
// events of each race for the drawing of the swimmer under the graphics (meta.json). Fictional names and times only.
// C# 5: compiled by Windows PowerShell with ReelPreview.cs (reel_preview.ps1, when SWIM_DEMO is 1).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Kinovea.ScreenManager;

public static class ReelDemo
{
    private const double Fps = 50;
    private const long PerFrame = 1800;
    private const long Origin = 90000;
    private const int W = 1920;
    private const int H = 1080;
    private const double OutFps = 25;
    private static readonly CultureInfo ci = CultureInfo.InvariantCulture;

    private static long Ts(double seconds)
    {
        return Origin + (long)Math.Round(seconds * Fps) * PerFrame;
    }

    private static double Sec(long timestamp)
    {
        return (timestamp - Origin) / (double)PerFrame / Fps;
    }

    private static void Add(SwimRace race, SwimMarkType type, double t, int distance)
    {
        SwimMark mark = new SwimMark();
        mark.Type = type;
        mark.Timestamp = Ts(t);
        mark.Distance = distance;
        race.Marks.Add(mark);
    }

    private static void Name(SwimRace race, string athlete, string id, int lane)
    {
        race.Athlete = athlete;
        race.AthleteId = id;
        race.Lane = lane;
        race.Competition = "Αγώνας δείγμα";
        race.Location = "Πισίνα δείγμα";
        race.Round = "Τελικός";
        race.Date = "18.12.2026";
    }

    /// <summary>100 m backstroke, long course (the short event): the fictional backstroke of the preview, with its dolphin kicks.</summary>
    public static SwimRace Back100()
    {
        SwimRace race = ReelPreview.Backstroke100();
        Name(race, "ΑΛΕΞΗΣ ΔΕΙΓΜΑ", "990101", 4);
        foreach (double k in new double[] { 1.15, 1.62, 2.09, 2.56, 3.03, 3.50, 3.97, 4.44, 4.91 })
            Add(race, SwimMarkType.Kick, k, 0);
        foreach (double k in new double[] { 26.45, 26.92, 27.39, 27.86, 28.33, 28.80, 29.27, 29.74, 30.21, 30.68 })
            Add(race, SwimMarkType.Kick, k, 0);
        race.DakZones = new SwimDakZones { N = 26, Elite = 13.30, High = 13.95, Avg = 14.70 };
        return race;
    }

    /// <summary>400 m freestyle, long course (the long event): the fictional 400 of the preview.</summary>
    public static SwimRace Free400()
    {
        SwimRace race = ReelPreview.Freestyle400();
        Name(race, "ΝΙΚΟΣ ΔΕΙΓΜΑ", "990102", 4);
        race.DakZones = new SwimDakZones { N = 22, Elite = 13.30, High = 14.10, Avg = 14.80 };
        return race;
    }

    /// <summary>
    /// 4 × 100 m medley relay, long course: the fictional relay of the preview, with the entry and the kicks of each swimmer after his
    /// exchange and the two frames of each exchange (the touch, the feet off the block) as the analyst takes them.
    /// </summary>
    public static SwimRace Relay()
    {
        SwimRace race = ReelPreview.MedleyRelay400();
        Name(race, "ΟΜΙΛΟΣ ΔΕΙΓΜΑ", "", 4);
        string[] names = { "ΑΝΔΡΕΑΣ ΔΕΙΓΜΑ", "ΒΑΣΙΛΗΣ ΔΕΙΓΜΑ", "ΓΙΑΝΝΗΣ ΔΕΙΓΜΑ", "ΔΗΜΗΤΡΗΣ ΔΕΙΓΜΑ" };
        for (int i = 1; i <= 4; i++)
            race.RelayLegFor(i).Athlete = names[i - 1];

        double[] legs = { 54.90, 61.20, 53.50, 48.40 };
        double[] exchange = { 0, 0.22, 0.31, 0.18 };
        double[][] kicks = { null, new double[] { 1.55 }, new double[] { 1.40, 1.85, 2.30, 2.75 }, new double[] { 1.40, 1.85, 2.30, 2.75 } };
        if (race.Snapshots == null)
            race.Snapshots = new List<SwimSnapshot>();
        double touch = 0;
        for (int n = 1; n <= 3; n++)
        {
            touch += legs[n - 1];
            double off = touch + exchange[n];
            Add(race, SwimMarkType.Entry, off + 0.86, 0);
            foreach (double k in kicks[n])
                Add(race, SwimMarkType.Kick, off + k, 0);
            SwimSnapshot a = new SwimSnapshot();
            a.Timestamp = Ts(touch);
            a.Event = SwimRelay.TouchLabel(n);
            race.Snapshots.Add(a);
            SwimSnapshot b = new SwimSnapshot();
            b.Timestamp = Ts(off);
            b.Event = SwimRelay.OffLabel(n);
            race.Snapshots.Add(b);
        }

        return race;
    }

    /// <summary>The same race a little slower and earlier in the season (the personal best of the report): every time × k.</summary>
    private static SwimRace Earlier(SwimRace race, double k, string date, string competition)
    {
        SwimRace pb = new SwimRace();
        pb.Id = race.Id + "pb";
        pb.Athlete = race.Athlete;
        pb.AthleteId = race.AthleteId;
        pb.AthleteGender = race.AthleteGender;
        pb.Lane = 5;
        pb.Style = race.Style;
        pb.Distance = race.Distance;
        pb.Pool = race.Pool;
        pb.Competition = competition;
        pb.Location = "Πισίνα δείγμα";
        pb.Round = "Τελικός";
        pb.Date = date;
        pb.Checkpoints = new List<int>(race.Checkpoints);
        pb.StartTimestamp = Ts(0);
        pb.EntryHead = race.EntryHead;
        pb.EntryDistHead = race.EntryDistHead;
        pb.BreakoutDist = race.BreakoutDist;
        pb.UnderwaterDist = race.UnderwaterDist;
        foreach (SwimMark m in race.Marks)
            Add(pb, m.Type, Sec(m.Timestamp) * k, m.Distance);
        return pb;
    }

    /// <summary>A fictional final of the event of the race: eight swimmers whose times are those of the race scaled to their final times.</summary>
    private static string FinalsJson(SwimRace race, SwimComputed c, double[] finals)
    {
        string[] names = { "Κολυμβητής ΑΛΦΑ", "Κολυμβητής ΒΗΤΑ", "Κολυμβητής ΓΑΜΑ", "Κολυμβητής ΔΕΛΤΑ", "Κολυμβητής ΕΨΙΛΟΝ", "Κολυμβητής ΖΗΤΑ",
            "Κολυμβητής ΗΤΑ", "Κολυμβητής ΘΗΤΑ" };
        SwimRow finish = c.Rows.First(r => r.D == race.Distance);
        double own = finish.T.Value;
        StringBuilder b = new StringBuilder();
        b.Append("{\"format\":\"kinovea-swim-finals\",\"version\":1,\"source\":\"Τελικός δείγμα\",\"short\":\"ΔΕΙΓΜΑ\",\"pool\":" + race.Pool + ",\"finals\":[");
        b.Append("{\"gender\":\"M\",\"style\":\"" + race.Style + "\",\"distance\":" + race.Distance + ",\"swimmers\":[");
        for (int i = 0; i < finals.Length; i++)
        {
            double k = finals[i] / own;
            if (i > 0)
                b.Append(",");
            List<string> cps = new List<string>();
            foreach (SwimRow r in c.Rows.Where(r => r.T.HasValue))
                cps.Add(string.Format(ci, "\"{0}\":{1:0.00}", r.D, r.D == race.Distance ? finals[i] : r.T.Value * k));
            List<string> turns = new List<string>();
            foreach (SwimTurnComputed t in c.Turns.Where(t => !t.Exchange))
            {
                turns.Add(string.Format(ci, "{{\"wall\":{0},\"in5\":{1:0.00},\"out15\":{2:0.00},\"breakoutTime\":{3:0.00},\"breakoutDist\":{4:0.00}}}", t.Wall,
                    (t.In5 ?? 2.6) * k, (t.Out15 ?? 7.0) * k, (t.UnderwaterTime ?? 4.0) * (0.95 + 0.012 * i), 11.0 - 0.25 * i));
            }

            List<string> strokes = new List<string>(), rate = new List<string>(), cycle = new List<string>();
            foreach (SwimBlock blk in c.Blocks)
            {
                if (blk.Strokes.HasValue)
                    strokes.Add(string.Format(ci, "\"{0}\":{1:0}", blk.To, Math.Round(blk.Strokes.Value * (1 + 0.01 * (i - 3)))));
                if (blk.Sr.HasValue)
                    rate.Add(string.Format(ci, "\"{0}\":{1:0.0}", blk.To, blk.Sr.Value * (1.02 - 0.006 * i)));
                if (blk.Dps.HasValue)
                    cycle.Add(string.Format(ci, "\"{0}\":{1:0.00}", blk.To, blk.Dps.Value * (1.03 - 0.008 * i)));
            }

            SwimRow r15 = c.Rows.FirstOrDefault(r => r.D == 15 && r.T.HasValue);
            SwimRow r95 = c.Rows.FirstOrDefault(r => r.D == race.Distance - 5 && r.T.HasValue);
            b.Append(string.Format(ci,
                "{{\"rank\":{0},\"name\":\"{1}\",\"final\":{2:0.00},\"checkpoints\":{{{3}}},\"blockTime\":{4:0.00},\"start15\":{5:0.00},\"startBreakoutTime\":{6:0.00}," +
                "\"startBreakoutDist\":{7:0.00},\"finishIn5\":{8:0.00},\"turns\":[{9}],\"strokes\":{{{10}}},\"rate\":{{{11}}},\"cycle\":{{{12}}}}}",
                i + 1, names[i], finals[i], string.Join(",", cps.ToArray()), 0.62 + 0.02 * (i % 3), r15 != null ? r15.T.Value * k : 6.0,
                4.6 + 0.08 * i, 13.5 - 0.2 * i, r95 != null ? (own - r95.T.Value) * k : 2.6, string.Join(",", turns.ToArray()),
                string.Join(",", strokes.ToArray()), string.Join(",", rate.ToArray()), string.Join(",", cycle.ToArray())));
        }

        b.Append("]}]}");
        return b.ToString();
    }

    private sealed class Clip
    {
        public string Name;
        public double From;
        public double To;
        public bool Ignition;
    }

    private sealed class Demo
    {
        public string Key;
        public SwimRace Race;
        public SwimRace Pb;
        public double[] Finals;
        public List<Clip> Clips = new List<Clip>();
    }

    private static Clip C(string name, double from, double to, bool ignition)
    {
        Clip c = new Clip();
        c.Name = name;
        c.From = from;
        c.To = to;
        c.Ignition = ignition;
        return c;
    }

    /// <summary>
    /// Draws the clips and writes the payloads, the finals and the times of each demo race in folder/&lt;race&gt;; the ffmpeg of the build
    /// makes the MP4s. Returns what was made (and the errors).
    /// </summary>
    public static string Render(string folder, string ffmpeg)
    {
        Directory.CreateDirectory(folder);
        StringBuilder log = new StringBuilder();
        SwimCalculator.LengthFromRate = true;
        SwimTiming timing = ReelPreview.Timing();

        List<Demo> demos = new List<Demo>();
        Demo back = new Demo();
        back.Key = "back100";
        back.Race = Back100();
        back.Finals = new double[] { 52.31, 52.58, 52.80, 53.02, 53.21, 53.44, 53.70, 54.05 };
        back.Clips.Add(C("start", -1.0, 8.0, true));
        back.Clips.Add(C("turn", 21.5, 33.0, false));
        back.Clips.Add(C("finish", 47.5, 63.0, false));
        demos.Add(back);

        Demo free = new Demo();
        free.Key = "free400";
        free.Race = Free400();
        free.Finals = new double[] { 225.80, 226.95, 227.70, 228.55, 229.65, 230.40, 231.30, 232.85 };
        free.Clips.Add(C("start", -1.0, 7.0, true));
        free.Clips.Add(C("middle", 139.5, 150.5, false));
        free.Clips.Add(C("finish", 224.0, 239.0, false));
        demos.Add(free);

        Demo relay = new Demo();
        relay.Key = "relay";
        relay.Race = Relay();
        relay.Clips.Add(C("start", -1.0, 7.0, true));
        relay.Clips.Add(C("exchange1", 52.5, 61.5, false));
        relay.Clips.Add(C("exchange3", 167.2, 176.0, false));
        relay.Clips.Add(C("finish", 213.5, 229.0, false));
        demos.Add(relay);

        foreach (Demo d in demos)
        {
            string dir = Path.Combine(folder, d.Key);
            Directory.CreateDirectory(dir);
            try
            {
                SwimRace race = d.Race;
                race.StartTimestamp = Ts(0);
                SwimComputed computed = SwimCalculator.Compute(race, timing, 0.5);
                SwimFinal final = null;
                if (d.Finals != null)
                {
                    string error;
                    string json = FinalsJson(race, computed, d.Finals);
                    File.WriteAllText(Path.Combine(dir, "finals.json"), json, new UTF8Encoding(false));
                    SwimFinals finals = SwimFinals.Parse(json, out error);
                    final = finals != null ? finals.For(race) : null;
                    if (final == null)
                        throw new InvalidOperationException("no final for " + d.Key + ": " + error);
                    race.Reference = SwimFinals.Reference(final, final.Swimmers[0]);
                }

                // The personal best: the same athlete a little slower earlier in the season (its ΔΑΚ on the dial as ΑΡ).
                if (!race.Relay)
                {
                    d.Pb = Earlier(race, 1.012, "12.7.2026", "Αγώνας δείγμα · καλοκαίρι");
                    SwimComputed pbComputed = SwimCalculator.Compute(d.Pb, timing, 0.5);
                    if (pbComputed.AvgDak.HasValue)
                        race.PbDak = SwimDakZones.Round2(pbComputed.AvgDak.Value);
                    string pbBody = SwimPayload.Build(d.Pb, pbComputed, new List<SwimTechPhase>(), timing, 0, new SwimSettings(), "demo_pb.mp4", "update",
                        null, false, null);
                    File.WriteAllText(Path.Combine(dir, "payload_pb.json"), pbBody, new UTF8Encoding(false));
                }

                computed = SwimCalculator.Compute(race, timing, 0.5);
                SwimReel reel = SwimReel.Build(race, computed);
                string body = SwimPayload.Build(race, computed, new List<SwimTechPhase>(), timing, 0, new SwimSettings(), "demo.mp4", "pdf", final, false, null);
                File.WriteAllText(Path.Combine(dir, "payload.json"), body, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(dir, "meta.json"), Meta(d, race, computed, reel), new UTF8Encoding(false));

                foreach (Clip clip in d.Clips)
                {
                    string mp4 = Path.Combine(dir, clip.Name + ".mp4");
                    Stopwatch watch = Stopwatch.StartNew();
                    int frames;
                    try
                    {
                        frames = Encode(ffmpeg, mp4, race, computed, reel, timing, final, clip, "yuv444p");
                    }
                    catch (InvalidOperationException e)
                    {
                        // An ffmpeg without the 4:4:4 of H.264: the 4:2:0 of every player.
                        log.AppendLine(d.Key + "/" + clip.Name + ": 4:4:4 refused, 4:2:0 (" + e.Message + ")");
                        frames = Encode(ffmpeg, mp4, race, computed, reel, timing, final, clip, "yuv420p");
                    }
                    log.AppendLine(string.Format(ci, "{0}/{1}: {2} frames in {3:0.0} s, {4} bytes", d.Key, clip.Name, frames, watch.Elapsed.TotalSeconds,
                        File.Exists(mp4) ? new FileInfo(mp4).Length : 0));
                }
            }
            catch (Exception e)
            {
                log.AppendLine(d.Key + ": ERROR " + e);
                File.AppendAllText(Path.Combine(folder, "errors.txt"), d.Key + ": " + e + "\n", Encoding.UTF8);
            }
        }

        File.WriteAllText(Path.Combine(folder, "demo.txt"), log.ToString(), Encoding.UTF8);
        return log.ToString();
    }

    /// <summary>The times of the race for the drawing under the graphics: the marks, the walls, the distance and the phase of each image.</summary>
    private static string Meta(Demo d, SwimRace race, SwimComputed c, SwimReel reel)
    {
        StringBuilder b = new StringBuilder();
        b.Append("{\"key\":\"" + d.Key + "\",\"distance\":" + race.Distance + ",\"pool\":" + race.Pool + ",\"relay\":" + (race.Relay ? "true" : "false"));
        b.Append(string.Format(ci, ",\"finish\":{0}", reel.Finish.HasValue ? reel.Finish.Value.ToString("0.000", ci) : "null"));
        b.Append(",\"marks\":[");
        bool first = true;
        foreach (SwimMark m in race.Marks.OrderBy(x => x.Timestamp))
        {
            b.Append((first ? "" : ",") + string.Format(ci, "{{\"type\":\"{0}\",\"t\":{1:0.000},\"d\":{2}}}", m.Type, Sec(m.Timestamp), m.Distance));
            first = false;
        }

        b.Append("],\"snapshots\":[");
        first = true;
        foreach (SwimSnapshot s in race.Snapshots ?? new List<SwimSnapshot>())
        {
            b.Append((first ? "" : ",") + string.Format(ci, "{{\"id\":\"{0}\",\"t\":{1:0.000},\"event\":\"{2}\"}}", s.Id, Sec(s.Timestamp), s.Event));
            first = false;
        }

        b.Append("],\"clips\":[");
        first = true;
        foreach (Clip clip in d.Clips)
        {
            b.Append((first ? "" : ",") + "{\"name\":\"" + clip.Name + "\",\"frames\":[");
            int n = (int)Math.Round((clip.To - clip.From) * OutFps);
            for (int i = 0; i < n; i++)
            {
                double t = clip.From + i / OutFps;
                double dist = t <= 0 ? 0 : reel.DistanceAt(t);
                b.Append((i > 0 ? "," : "") + string.Format(ci, "[{0:0.000},{1:0.000},{2},\"{3}\"]", t, dist, reel.LapAt(Math.Max(0, t)),
                    t < 0 ? "" : reel.PhaseAt(t)));
            }

            b.Append("]}");
            first = false;
        }

        b.Append("]}");
        return b.ToString();
    }

    /// <summary>The images of a clip to the ffmpeg of the build: the graphics premultiplied on top, their opacity under (1920 × 2160).</summary>
    private static int Encode(string ffmpeg, string mp4, SwimRace race, SwimComputed computed, SwimReel reel, SwimTiming timing, SwimFinal final, Clip clip,
        string pixFmt)
    {
        string args = string.Format(ci, "-hide_banner -nostats -loglevel error -y -f rawvideo -pix_fmt bgr24 -s {0}x{1} -r {2:0} -i - " +
            "-c:v libx264 -preset fast -crf 10 -pix_fmt {4} -g 50 -movflags +faststart \"{3}\"", W, 2 * H, OutFps, mp4, pixFmt);
        ProcessStartInfo info = new ProcessStartInfo(ffmpeg, args);
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardInput = true;
        info.RedirectStandardError = true;
        int frames = 0;
        StringBuilder errors = new StringBuilder();
        using (Process p = Process.Start(info))
        {
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (errors) errors.AppendLine(e.Data); };
            p.BeginErrorReadLine();
            Stream input = p.StandardInput.BaseStream;
            byte[] packed = new byte[W * 2 * H * 3];
            int n = (int)Math.Round((clip.To - clip.From) * OutFps);
            using (Bitmap image = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                for (int i = 0; i < n; i++)
                {
                    double t = clip.From + i / OutFps;
                    using (Graphics g = Graphics.FromImage(image))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        SwimReelScene scene = new SwimReelScene();
                        scene.Race = race;
                        scene.Computed = computed;
                        scene.Reel = reel;
                        scene.Timing = timing;
                        scene.Timestamp = Ts(t);
                        scene.Time = timing.Seconds(scene.Timestamp, race.StartTimestamp.Value);
                        scene.Summary = true;
                        scene.Final = final;
                        scene.BoardName = race.Athlete;
                        scene.Delta = true;
                        scene.Label = false;
                        scene.Intro = clip.Ignition ? (double?)(t - clip.From) : null;
                        scene.FromImage = pt => pt;
                        SwimReelPainter.Paint(g, new Size(W, H), scene);
                    }

                    Pack(image, packed);
                    input.Write(packed, 0, packed.Length);
                    frames++;
                }
            }

            input.Flush();
            input.Close();
            if (!p.WaitForExit(600000))
            {
                try { p.Kill(); } catch (Exception) { }
                throw new InvalidOperationException("ffmpeg did not finish: " + mp4);
            }

            if (p.ExitCode != 0)
                throw new InvalidOperationException("ffmpeg " + p.ExitCode + ": " + errors);
        }

        return frames;
    }

    /// <summary>The colour premultiplied by the opacity in the top half, the opacity in grey in the bottom half (BGR, 24 bits).</summary>
    private static void Pack(Bitmap image, byte[] packed)
    {
        BitmapData data = image.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] row = new byte[W * 4];
            int half = W * H * 3;
            for (int y = 0; y < H; y++)
            {
                Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, row.Length);
                int o = y * W * 3;
                for (int x = 0; x < W; x++)
                {
                    int a = row[4 * x + 3];
                    int k = o + 3 * x;
                    packed[k] = (byte)((row[4 * x] * a + 127) / 255);
                    packed[k + 1] = (byte)((row[4 * x + 1] * a + 127) / 255);
                    packed[k + 2] = (byte)((row[4 * x + 2] * a + 127) / 255);
                    packed[half + k] = (byte)a;
                    packed[half + k + 1] = (byte)a;
                    packed[half + k + 2] = (byte)a;
                }
            }
        }
        finally
        {
            image.UnlockBits(data);
        }
    }
}
