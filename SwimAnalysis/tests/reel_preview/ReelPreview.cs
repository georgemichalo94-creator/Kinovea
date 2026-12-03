// Preview images of the technical view of a race (SwimReelPainter) for the CI, drawn by the program just built,
// with two fictional races on a drawn pool. C# 5: compiled by Windows PowerShell (reel_preview.ps1).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Kinovea.ScreenManager;

public static class ReelPreview
{
    private const double Fps = 50;
    private const long PerFrame = 1800;
    private const long Origin = 90000;
    private const int ReferenceWidth = 1920;
    private const int ReferenceHeight = 1080;
    private static readonly CultureInfo ci = CultureInfo.InvariantCulture;

    private sealed class Frame
    {
        public string Name;
        public SwimRace Race;
        public double Time;
        public int Width;
        public int Height;

        // Drawn as in a video export: on a bigger image, graphics of a screen of this width, then made smaller.
        public int ExportWidth;

        // The final of the event: its board at the checkpoints and the finish, the result in the summary.
        public SwimFinal Final;

        // (2.44.0) Seconds of the video from its start (the ignition of the graphics), null: all of them.
        public double? Intro;
    }

    private static long Ts(double seconds)
    {
        return Origin + (long)Math.Round(seconds * Fps) * PerFrame;
    }

    public static SwimTiming Timing()
    {
        SwimTiming timing = new SwimTiming();
        timing.AverageTimestampsPerFrame = PerFrame;
        timing.FrameIntervalMilliseconds = 1000.0 / Fps;
        return timing;
    }

    private static void Add(SwimRace race, SwimMarkType type, double t, int distance)
    {
        SwimMark mark = new SwimMark();
        mark.Type = type;
        mark.Timestamp = Ts(t);
        mark.Distance = distance;
        race.Marks.Add(mark);
    }

    private static void Splits(SwimRace race, int[] distances, double[] times)
    {
        for (int i = 0; i < distances.Length; i++)
            Add(race, SwimMarkType.Split, times[i], distances[i]);
    }

    /// <summary>Place of the swimmer on the drawn pool (reference pixels): the camera follows, not exactly.</summary>
    private static SwimTrack Track(double from, double to, double x0, double x1, double y, double lane)
    {
        SwimTrack track = new SwimTrack();
        track.Start = Ts(from);
        track.Step = PerFrame;
        int n = (int)Math.Round((to - from) * Fps) + 1;
        for (int i = 0; i < n; i++)
        {
            double f = i / (double)Math.Max(1, n - 1);
            double x = x0 + (x1 - x0) * f + 60 * Math.Sin(f * 9);
            double yy = y + 5 * Math.Sin(f * 23);
            track.X.Add((int)Math.Round(x));
            track.Y.Add((int)Math.Round(yy));
            track.Top.Add((int)Math.Round(yy - lane / 2));
            track.Bottom.Add((int)Math.Round(yy + lane / 2));
        }

        return track;
    }

    /// <summary>50 m butterfly, long course, with one double stroke mark.</summary>
    public static SwimRace Butterfly50()
    {
        SwimRace race = new SwimRace();
        race.Athlete = "ΔΟΚΙΜΑΣΤΙΚΗ ΑΘΛΗΤΡΙΑ";
        race.AthleteGender = "Γυναικών";
        race.Lane = 4;
        race.Style = "fly";
        race.Distance = 50;
        race.Pool = 50;
        race.Competition = "Δοκιμή γραφικών";
        race.Checkpoints = SwimPresets.DefaultCheckpoints(50, 50, false);
        race.StartTimestamp = Ts(0);

        Add(race, SwimMarkType.Reaction, 0.58, 0);
        Add(race, SwimMarkType.FeetOff, 0.70, 0);
        Add(race, SwimMarkType.Entry, 1.02, 0);
        foreach (double k in new double[] { 1.46, 1.88, 2.30, 2.72, 3.14, 3.56, 3.98 })
            Add(race, SwimMarkType.Kick, k, 0);
        Add(race, SwimMarkType.Breakout, 4.62, 0);

        List<double> strokes = new List<double>();
        for (double t = 4.86; t < 26.0; t += 0.92 + 0.10 * (t - 4.86) / 21.0)
            strokes.Add(t);
        foreach (double t in strokes)
            Add(race, SwimMarkType.Stroke, t, 0);
        Add(race, SwimMarkType.Stroke, strokes[9] + 0.27, 0);

        Splits(race, new int[] { 15, 25, 35, 45, 50 }, new double[] { 6.21, 11.92, 17.80, 23.81, 26.91 });
        race.Tracks.Add(Track(4.82, 27.5, 560, 1420, 610, 84));
        return race;
    }

    /// <summary>100 m freestyle, short course: three turns, the swimmer followed in the second length.</summary>
    public static SwimRace Freestyle100()
    {
        SwimRace race = new SwimRace();
        race.Athlete = "ΔΟΚΙΜΑΣΤΙΚΟΣ ΑΘΛΗΤΗΣ";
        race.AthleteGender = "Ανδρών";
        race.Lane = 5;
        race.Style = "fs";
        race.Distance = 100;
        race.Pool = 25;
        race.Competition = "Δοκιμή γραφικών";
        race.Checkpoints = SwimPresets.DefaultCheckpoints(100, 25, false);
        race.StartTimestamp = Ts(0);

        Add(race, SwimMarkType.Reaction, 0.55, 0);
        Add(race, SwimMarkType.FeetOff, 0.66, 0);
        Add(race, SwimMarkType.Entry, 0.98, 0);
        foreach (double k in new double[] { 1.40, 1.80, 2.20, 2.60, 3.00 })
            Add(race, SwimMarkType.Kick, k, 0);
        Add(race, SwimMarkType.Breakout, 3.82, 0);

        int[] distances = { 15, 20, 25, 40, 45, 50, 65, 70, 75, 90, 95, 100 };
        double[] times = { 5.95, 8.45, 11.05, 18.10, 20.70, 23.40, 30.65, 33.35, 36.15, 43.55, 46.35, 49.30 };
        Splits(race, distances, times);

        double[] walls = { 11.05, 23.40, 36.15 };
        List<double> breakouts = new List<double> { 3.82 };
        foreach (double w in walls)
        {
            Add(race, SwimMarkType.FeetOff, w + 0.28, 0);
            foreach (double k in new double[] { 0.80, 1.25, 1.70, 2.15, 2.60 })
                Add(race, SwimMarkType.Kick, w + k, 0);
            Add(race, SwimMarkType.Breakout, w + 3.15, 0);
            breakouts.Add(w + 3.15);
        }

        double[] ends = { 11.05, 23.40, 36.15, 49.30 };
        for (int lap = 0; lap < 4; lap++)
        {
            double step = 0.60 + 0.012 * lap;
            for (double t = breakouts[lap] + 0.18; t < ends[lap] - 0.75; t += step)
                Add(race, SwimMarkType.Stroke, t, 0);
        }

        race.Tracks.Add(Track(14.30, 23.80, 520, 1460, 610, 84));
        return race;
    }

    /// <summary>
    /// (2.40.0) 400 m freestyle, long course: the chart of the long events (200 of the race at a time, moving with the swimmer, the
    /// whole race after the finish) and the ΔΑΚ of each 50. Fictional times.
    /// </summary>
    public static SwimRace Freestyle400()
    {
        SwimRace race = new SwimRace();
        race.Athlete = "ΔΟΚΙΜΑΣΤΙΚΟΣ ΑΘΛΗΤΗΣ";
        race.AthleteGender = "Ανδρών";
        race.Lane = 4;
        race.Style = "fs";
        race.Distance = 400;
        race.Pool = 50;
        race.Competition = "Δοκιμή γραφικών";
        race.Checkpoints = SwimPresets.DefaultCheckpoints(400, 50, false);
        race.StartTimestamp = Ts(0);
        // (2.41.0) The entry of the head.
        race.EntryHead = true;
        race.EntryDistHead = 3.6;
        race.BreakoutDist = 11.2;

        Add(race, SwimMarkType.Reaction, 0.60, 0);
        Add(race, SwimMarkType.FeetOff, 0.72, 0);
        Add(race, SwimMarkType.Entry, 1.05, 0);
        foreach (double k in new double[] { 1.50, 1.95, 2.40, 2.85, 3.30 })
            Add(race, SwimMarkType.Kick, k, 0);
        Add(race, SwimMarkType.Breakout, 4.25, 0);

        double[] walls = { 26.90, 56.30, 85.80, 115.10, 144.20, 172.70, 201.10, 229.20 };
        double[] firstLap = { 0, 6.15, 11.85, 17.75, 23.65 };
        double[] lap = { 0, 7.95, 13.95, 20.05, 26.10 };
        int[] at = { 0, 15, 25, 35, 45 };
        foreach (int d in race.Checkpoints)
        {
            int l = (d - 1) / 50, x = d - 50 * l;
            double from = l == 0 ? 0 : walls[l - 1];
            double t;
            if (x == 50)
                t = walls[l];
            else
            {
                int i = Array.IndexOf(at, x);
                t = from + (i >= 0 ? (l == 0 ? firstLap[i] : lap[i]) : (l == 0 ? firstLap[4] : lap[4]) * x / 45.0);
            }

            Add(race, SwimMarkType.Split, t, d);
        }

        List<double> breakouts = new List<double> { 4.25 };
        for (int w = 0; w < walls.Length - 1; w++)
        {
            double wt = walls[w];
            Add(race, SwimMarkType.FeetOff, wt + 0.26, 0);
            foreach (double k in new double[] { 0.75, 1.20, 1.65, 2.10 })
                Add(race, SwimMarkType.Kick, wt + k, 0);
            Add(race, SwimMarkType.Breakout, wt + 2.55 + 0.04 * (w % 3), 0);
            breakouts.Add(wt + 2.55 + 0.04 * (w % 3));
            SwimTurnManual turn = race.GetTurn(50 * (w + 1), true);
            turn.UnderwaterDist = 6.2 + 0.15 * (w % 3);
        }

        // Strokes (each arm): a little shorter cycles in the second half, the ΔΑΚ rising.
        for (int l = 0; l < walls.Length; l++)
        {
            double end = walls[l];
            double step = 0.74 - 0.012 * l;
            for (double t = breakouts[l] + 0.2; t < end - 0.55; t += step)
                Add(race, SwimMarkType.Stroke, t, 0);
        }

        race.Tracks.Add(Track(140.0, 150.0, 520, 1460, 610, 84));
        return race;
    }

    private static List<Frame> Frames(SwimRace fly, SwimRace free)
    {
        List<Frame> frames = new List<Frame>();
        Action<string, SwimRace, double, int, int, int> add = (name, race, t, w, h, export) =>
            frames.Add(new Frame { Name = name, Race = race, Time = t, Width = w, Height = h, ExportWidth = export });
        add("fly-06.4", fly, 6.4, 960, 540, 0);
        add("fly-14.2", fly, 14.2, 960, 540, 0);
        add("fly-end", fly, 28.6, 960, 540, 0);
        add("free-15.0", free, 15.0, 960, 540, 0);
        add("free-end", free, 51.0, 960, 540, 0);
        add("fly-14.2-export", fly, 14.2, 960, 540, 1280);
        add("fly-14.2-small", fly, 14.2, 640, 360, 0);
        add("fly-14.2-portrait", fly, 14.2, 405, 720, 0);
        // (2.31.0) Under the water after the start and after a turn: the speed with ≈ and the chart of the whole race.
        add("fly-03.0-underwater", fly, 3.0, 960, 540, 0);
        add("free-12.5-underwater", free, 12.5, 960, 540, 0);
        return frames;
    }

    /// <summary>The values of the technical view of both races, as text.</summary>
    public static string Describe()
    {
        StringBuilder b = new StringBuilder();
        foreach (SwimRace race in new SwimRace[] { Butterfly50(), Freestyle100() })
        {
            SwimTiming timing = Timing();
            SwimComputed computed = SwimCalculator.Compute(race, timing, 0.5);
            SwimReel reel = SwimReel.Build(race, computed);
            b.AppendLine(race.Distance + " " + race.Style + " pool " + race.Pool + ": finish " + F(reel.Finish) + ", walls " +
                string.Join(" ", reel.Walls.Select(w => w.ToString("0.00", ci))) + ", breakout " + F(reel.FirstBreakout) +
                ", double marks " + string.Join(" ", reel.DoubleMarks.Select(d => d.ToString("0.00", ci))));
            foreach (KeyValuePair<int, double> kv in reel.BreakoutDistances)
                b.AppendLine(string.Format(ci, "  breakout lap {0}: {1:0.0} m {2}", kv.Key + 1, kv.Value, reel.BreakoutMeasured.Contains(kv.Key) ? "measured" : "estimated"));
            b.AppendLine("  cycles " + reel.Cycles.Count + ": " + string.Join(" ", reel.Cycles.Take(6).Select(c =>
                string.Format(ci, "{0:0.00}/{1:0.00}/{2:0.00}/{3:0.00}", c.Time, c.Tempo, c.Dps, c.Speed))) + " …");
            foreach (SwimReelPart p in reel.Parts)
                b.AppendLine(string.Format(ci, "  part {0}-{1}: {2} s, {3} strokes, tempo {4}, dps {5}, v {6}", p.From, p.To, F(p.Time), p.Strokes, F(p.Tempo), F(p.Dps), F(p.Speed)));
            foreach (SwimReelBadge badge in reel.Badges)
                b.AppendLine(string.Format(ci, "  badge {0:0.00} {1} | {2} | {3}", badge.Time, badge.Title, badge.Value, badge.Detail));
        }

        return b.ToString();
    }

    private static string F(double? v)
    {
        return v.HasValue ? v.Value.ToString("0.00", ci) : "-";
    }

    /// <summary>
    /// (2.49.0) The fictional 100 freestyle of 25 in yards against the same race in a pool of 25 m: the places, labels, speeds and rates
    /// of the checkpoints (the rate of the length in yards), the ΔΑΚ, the cards, the phases of the start and the turns, the warnings,
    /// the payload of the Google Sheet (mark15; all of it in yards-payload.json for the Apps Script), the texts with «15», the places of
    /// the pilot, and the 📍 distances of a file of before with the line «15» of its calibration at the 15 m mark (MoveWithMarks against
    /// the homography of the program). What is wrong goes to errors.txt.
    /// </summary>
    private static string YardsCheck(string folder, SwimRace yards, SwimComputed c, SwimReel reel, SwimTiming timing, StringBuilder errors)
    {
        StringBuilder b = new StringBuilder();
        double mark = SwimRace.MarkOf15, k = SwimRace.Yard;
        int pool = yards.Pool;
        SwimRace metres = Freestyle100();
        SwimComputed cm = SwimCalculator.Compute(metres, timing, 0.5);
        b.AppendLine(string.Format(ci, "100 fs, 25 yd: the 15 of a length at {0:0.0000} yd (15 m) | the same race in a pool of 25 m", mark));
        b.AppendLine("D | label | place | T | segment | m/s | yd/s | strokes | SR | dps | SL || 25 m: m/s | SR | dps");
        for (int i = 0; i < c.Rows.Count; i++)
        {
            SwimRow r = c.Rows[i];
            SwimRow m = i < cm.Rows.Count ? cm.Rows[i] : null;
            b.AppendLine(string.Format(ci, "{0} | {1} | {2:0.0000} | {3} | {4} | {5} | {6} | {7} | {8}{9} | {10} | {11} || {12} | {13}{14} | {15}",
                r.D, yards.DLabel(r.D), yards.Pos(r.D), F(r.T), F(r.SegTime), F(r.Vel), F(r.VelYd), F(r.Strokes), F(r.Sr),
                r.SrLength ? " (length)" : r.SrFromTimes ? " (times)" : "", F(r.Dps), F(r.Sl),
                m != null ? F(m.Vel) : "-", m != null ? F(m.Sr) : "-", m != null && m.SrLength ? " (length!)" : "", m != null ? F(m.Dps) : "-"));
        }

        // The places and the labels.
        if (yards.DLabel(15) != "16.4" || yards.DLabel(40) != "41.4" || yards.DLabel(65) != "66.4" || yards.DLabel(90) != "91.4" ||
            yards.DLabel(20) != "20" || yards.DLabel(25) != "25" || yards.DLabel(100) != "100")
            errors.AppendLine("yards: labels " + yards.DLabel(15) + " " + yards.DLabel(40) + " " + yards.DLabel(90) + " " + yards.DLabel(20));
        if (Math.Abs(yards.Pos(40) - (25 + mark)) > 1e-9 || yards.Pos(45) != 45 || yards.Mark15 != mark)
            errors.AppendLine("yards: the place of 40 or 45");
        if (metres.DLabel(15) != "15" || metres.Pos(15) != 15 || metres.Pos(40) != 40 || metres.Mark15 != 15)
            errors.AppendLine("metres: the 15 moved: " + metres.DLabel(15));

        // The speeds from the places: 0–16.4 and 16.4–20 (25–41.4, 41.4–45 …); 0–16.4 is 15 m over the time of the 15.
        foreach (SwimRow r in c.Rows)
        {
            if (!r.Vel.HasValue || !r.SegTime.HasValue || r.SegTime.Value <= 0)
                continue;
            double want = (yards.Pos(r.D) - yards.Pos(r.PrevD)) * k / r.SegTime.Value;
            if (Math.Abs(r.Vel.Value - want) > 1e-9)
                errors.AppendLine(string.Format(ci, "yards: the speed of {0}-{1} is {2:0.0000}, want {3:0.0000}", yards.DLabel(r.PrevD), yards.DLabel(r.D), r.Vel.Value, want));
        }

        SwimRow first = c.Rows.FirstOrDefault(x => x.D == 15);
        if (first == null || !first.T.HasValue || !first.Vel.HasValue || Math.Abs(first.Vel.Value - 15.0 / first.T.Value) > 1e-9)
            errors.AppendLine("yards: the speed 0-16.4 is not 15 m over the time of the 15");

        // The rate of the clean swimming: all the cycles of the length (the start or its wall → the next wall), in every segment of it.
        List<double> strokes = yards.Marks.Where(x => x.Type == SwimMarkType.Stroke)
            .Select(x => timing.Seconds(x.Timestamp, yards.StartTimestamp.Value)).OrderBy(x => x).ToList();
        foreach (SwimRow r in c.Rows)
        {
            if (!r.IsFree || !r.Sr.HasValue)
                continue;
            int wall = (int)Math.Floor((r.PrevD + 1e-9) / pool) * pool;
            double from = wall == 0 ? double.NegativeInfinity : RowTime(c, wall), to = RowTime(c, wall + pool);
            double? want = LengthRate(strokes, from, to, 2);
            b.AppendLine(string.Format(ci, "rate {0}-{1}: {2:0.000} ({3}), all the cycles of the length {4}", yards.DLabel(r.PrevD), yards.DLabel(r.D),
                r.Sr.Value, r.SrLength ? "length" : r.SrFromTimes ? "times" : "strokes / time", want.HasValue ? want.Value.ToString("0.000", ci) : "-"));
            if (!r.SrLength || !want.HasValue || Math.Abs(r.Sr.Value - want.Value) > 0.05)
                errors.AppendLine(string.Format(ci, "yards: the rate of {0}-{1} is {2:0.000}, want the length {3}", yards.DLabel(r.PrevD), yards.DLabel(r.D),
                    r.Sr.Value, want.HasValue ? want.Value.ToString("0.000", ci) : "-"));
        }

        if (cm.Rows.Any(x => x.SrLength))
            errors.AppendLine("metres: a rate of the length in a pool of 25 m");

        // The ΔΑΚ of each 50: the strokes and the seconds from the 16.4 of each length to its wall over its yards (8.6 a length).
        foreach (SwimBlock blk in c.Blocks)
        {
            double sumStrokes = 0, sumTime = 0, sumWidth = 0;
            bool ok = true;
            for (int w = blk.From; w < blk.To && ok; w += pool)
            {
                int d0 = w + 15, d1 = Math.Min(w + pool, blk.To);
                SwimRow a15 = c.Rows.FirstOrDefault(x => x.D == d0), aw = c.Rows.FirstOrDefault(x => x.D == d1);
                if (a15 == null || aw == null || !a15.T.HasValue || !aw.T.HasValue)
                {
                    ok = false;
                    break;
                }

                foreach (SwimRow seg in c.Rows.Where(x => x.PrevD >= d0 && x.D <= d1))
                {
                    if (!seg.Strokes.HasValue)
                        ok = false;
                    else
                        sumStrokes += seg.Strokes.Value;
                }

                sumTime += aw.T.Value - a15.T.Value;
                sumWidth += yards.Pos(d1) - yards.Pos(d0);
            }

            double? want = ok && sumWidth > 0 ? (sumStrokes + sumTime) / (sumWidth * k / 10.0) : (double?)null;
            b.AppendLine(string.Format(ci, "ΔΑΚ {0}-{1}: {2} (want {3}, {4:0.0000} yd)", blk.From, blk.To, F(blk.Dak), F(want), sumWidth));
            if (blk.Dak.HasValue != want.HasValue || (want.HasValue && Math.Abs(blk.Dak.Value - want.Value) > 0.01))
                errors.AppendLine(string.Format(ci, "yards: the ΔΑΚ of {0}-{1} is {2}, want {3}", blk.From, blk.To, F(blk.Dak), F(want)));
        }

        // The cards and the curve of the video: «16.4 YD», «41.4 YD · 16.4 yd μετά τον τοίχο», the place of the swimmer at the 16.4.
        foreach (SwimReelBadge badge in reel.Badges)
        {
            b.AppendLine(string.Format(ci, "card {0:0.00} {1} | {2} | {3}", badge.Time, badge.Title, badge.Value, badge.Detail));
            string title = badge.Title ?? "";
            if (title == "15 YD" || title == "40 YD" || title == "65 YD" || title == "90 YD" || (badge.Detail ?? "").StartsWith("15 yd"))
                errors.AppendLine("yards: a card at 15 yd: " + title + " | " + badge.Detail);
        }

        if (!reel.Badges.Any(x => x.Title == "16.4 YD") || !reel.Badges.Any(x => x.Title == "41.4 YD"))
            errors.AppendLine("yards: no card 16.4 YD or 41.4 YD");
        if (first != null && !double.IsNaN(first.OnVideo))
        {
            double at = reel.DistanceAt(first.OnVideo);
            b.AppendLine(string.Format(ci, "the swimmer at the 16.4 (video {0:0.00} s): {1:0.0000} yd", first.OnVideo, at));
            if (Math.Abs(at - mark) > 0.01)
                errors.AppendLine(string.Format(ci, "yards: the curve puts the swimmer at {0:0.000} yd at the time of the 16.4", at));
        }

        foreach (SwimReelPart p in reel.Parts)
            b.AppendLine(string.Format(ci, "part {0}-{1}: {2} s, {3} strokes, tempo {4}, dps {5}, v {6}", p.From, p.To, F(p.Time), p.Strokes, F(p.Tempo), F(p.Dps), F(p.Speed)));
        foreach (KeyValuePair<int, double> kv in reel.BreakoutDistances)
            b.AppendLine(string.Format(ci, "breakout lap {0}: {1:0.00} yd {2}", kv.Key + 1, kv.Value, reel.BreakoutMeasured.Contains(kv.Key) ? "measured" : "estimated"));

        // The phases of the start and the turns: their «15» at the mark.
        List<SwimTechPhase> phases = SwimTechCalculator.Compute(yards, c, timing);
        foreach (SwimTechPhase p in phases)
        {
            b.AppendLine(string.Format(ci, "phase {0} wall {1}: mark {2:0.0000} · t15 {3} · out15 {4} · v10_15 {5} · bo15Vel {6} · inOut15 {7}", p.Kind, p.Wall, p.Mark,
                F(p.Value("t15")), F(p.Value("out15")), F(p.Value("v10_15")), F(p.Value("bo15Vel")), F(p.Value("inOut15"))));
            if (Math.Abs(p.Mark - mark) > 1e-9)
                errors.AppendLine("yards: the mark of a phase is " + p.Mark.ToString("0.0000", ci));
        }

        foreach (SwimTechPhase p in SwimTechCalculator.Compute(metres, cm, timing))
        {
            if (p.Mark != 15)
                errors.AppendLine("metres: the mark of a phase is " + p.Mark.ToString("0.0000", ci));
        }

        foreach (string w in c.Warnings)
            b.AppendLine("warning: " + w);

        // The texts with the «15».
        string[,] texts = new string[,]
        {
            { "Εκκίνηση 0-15", "Εκκίνηση 0-16.4" }, { "Στροφές −5/+15", "Στροφές −5/+16.4" }, { "ΠΕΡΑΣΜΑ 15yd", "ΠΕΡΑΣΜΑ 16.4yd" },
            { "έξοδος → +15: {0:0.00}", "έξοδος → +16.4: {0:0.00}" }, { "{15} 150 1.15 15.5 2015", "{15} 150 1.15 15.5 2015" },
            { "15", "16.4" }, { "μετά τα 15", "μετά τα 16.4" }
        };
        for (int i = 0; i < texts.GetLength(0); i++)
        {
            string got = yards.Mark15Text(texts[i, 0]);
            b.AppendLine("text: " + texts[i, 0] + " → " + got);
            if (got != texts[i, 1] || metres.Mark15Text(texts[i, 0]) != texts[i, 0])
                errors.AppendLine("yards: the text " + texts[i, 0] + " → " + got + " (want " + texts[i, 1] + ")");
        }

        // The places of the pilot: the marks of the ropes at 8.6 and 16.4 yd in a pool of 25 yd.
        double p15 = SwimSplitDetector.Place(15, 25, true), p10 = SwimSplitDetector.Place(10, 25, true);
        b.AppendLine(string.Format(ci, "pilot: 15 → {0:0.0000}, 10 → {1:0.0000}, 20 → {2}", p15, p10, SwimSplitDetector.Place(20, 25, true)));
        if (Math.Abs(p15 - mark) > 1e-9 || Math.Abs(p10 - (25 - mark)) > 1e-9 || SwimSplitDetector.Place(20, 25, true) != 20 ||
            SwimSplitDetector.Place(15, 25, false) != 15 || SwimSplitDetector.Place(15, 50, true) != 15)
            errors.AppendLine("yards: the places of the pilot");

        // The Google Sheet: mark15 in yards only (the payload of the yards race for the Apps Script).
        string body = SwimPayload.Build(yards, c, phases, timing, 0, new SwimSettings(), "fict_yards.mp4", "update", null, false, null);
        string bodyMetres = SwimPayload.Build(metres, cm, new List<SwimTechPhase>(), timing, 0, new SwimSettings(), "fict_metres.mp4", "update", null, false, null);
        File.WriteAllText(Path.Combine(folder, "yards-payload.json"), body, Encoding.UTF8);
        bool hasMark = body.Contains("\"mark15\""), metresMark = bodyMetres.Contains("\"mark15\"");
        b.AppendLine("payload: mark15 " + (hasMark ? "sent" : "missing") + " (25 m: " + (metresMark ? "sent!" : "none") + ")");
        if (!hasMark || metresMark)
            errors.AppendLine("yards: mark15 in the payload " + hasMark + ", in metres " + metresMark);

        // A file of before: the line «15» of its calibrations clicked at the 15 m mark. The homography of the program with the lines at
        // their places, against MoveWithMarks: the start (5–15 → 5–16.4) and a turn at the far wall (20–10 → 20–8.6).
        b.Append(CalibrationMove(5, 15, 0, new double[] { 3.2, 7.5, 12.0, 14.6 }, errors));
        b.Append(CalibrationMove(20, 10, 25, new double[] { 4.0, 8.0, 11.5 }, errors));
        b.Append(CalibrationMove(5, 20, 0, new double[] { 12.0 }, errors));
        return b.ToString();
    }

    /// <summary>(2.49.0) The time of the race at a checkpoint of the computed race (NaN without it).</summary>
    private static double RowTime(SwimComputed c, int d)
    {
        SwimRow row = c.Rows.FirstOrDefault(x => x.D == d);
        return row != null && row.T.HasValue ? row.T.Value : double.NaN;
    }

    /// <summary>(2.49.0) The rate of all the whole cycles between two times (as SwimCalculator.CycleRate, no wall between them).</summary>
    private static double? LengthRate(List<double> strokes, double from, double to, int ppc)
    {
        double sum = 0;
        int count = 0;
        for (int j = 0; j + ppc < strokes.Count; j++)
        {
            if (strokes[j] < from - 1e-9)
                continue;
            if (strokes[j + ppc] > to + 1e-9)
                break;
            sum += strokes[j + ppc] - strokes[j];
            count++;
        }

        return count > 0 && sum > 0 ? 60.0 * count / sum : (double?)null;
    }

    /// <summary>
    /// (2.49.0) A calibration of the lines l1 and l2 made on a drawn perspective of the lane, distances from the wall wx measured with it,
    /// then its lines at their places (15 → 16.4, 10 → 8.6) and the same clicks measured again: as MoveWithMarks says.
    /// </summary>
    private static string CalibrationMove(double l1, double l2, double wx, double[] distances, StringBuilder errors)
    {
        StringBuilder b = new StringBuilder();
        // The lane seen from the side of the pool: pool (x, y) → image (pixels), a perspective.
        double[] h = SwimHomography.Solve(new double[] { 0, 25, 0, 25 }, new double[] { 0, 0, 2.5, 2.5 },
            new double[] { 120, 1790, 330, 1510 }, new double[] { 640, 690, 420, 445 });
        Func<double, double, PointF> image = (px, py) =>
        {
            double ox, oy;
            SwimHomography.Apply(h, px, py, out ox, out oy);
            return new PointF((float)ox, (float)oy);
        };

        SwimCalibration cal = new SwimCalibration { Line1 = l1, Line2 = l2, LaneWidth = 2.5 };
        cal.Points = new List<SwimPoint> { new SwimPoint(image(l1, 0)), new SwimPoint(image(l1, 2.5)), new SwimPoint(image(l2, 0)), new SwimPoint(image(l2, 2.5)) };
        string error = cal.Validate();
        if (error != null)
        {
            errors.AppendLine("yards calibration: " + error);
            return "";
        }

        List<double> before = new List<double>();
        foreach (double d in distances)
        {
            double x, y;
            cal.TryPool(image(wx == 0 ? d : wx - d, 1.1), out x, out y);
            before.Add(Math.Round(Math.Abs(x - wx), 2));
        }

        double n1 = Math.Abs(l1 - 15) < 1e-9 ? SwimRace.MarkOf15 : Math.Abs(l1 - 10) < 1e-9 ? 25 - SwimRace.MarkOf15 : l1;
        double n2 = Math.Abs(l2 - 15) < 1e-9 ? SwimRace.MarkOf15 : Math.Abs(l2 - 10) < 1e-9 ? 25 - SwimRace.MarkOf15 : l2;
        cal.Line1 = n1;
        cal.Line2 = n2;
        error = cal.Validate();
        if (error != null)
        {
            errors.AppendLine("yards calibration (moved): " + error);
            return "";
        }

        for (int i = 0; i < distances.Length; i++)
        {
            double x, y;
            cal.TryPool(image(wx == 0 ? distances[i] : wx - distances[i], 1.1), out x, out y);
            double again = Math.Abs(x - wx), moved = SwimAnalysisManager.MoveWithMarks(before[i], wx, l1, l2);
            b.AppendLine(string.Format(ci, "calibration {0:0.##}-{1:0.##} → {2:0.####}-{3:0.####}, wall {4}: {5:0.00} → {6:0.000} measured again, {7:0.00} moved",
                l1, l2, n1, n2, wx, before[i], again, moved));
            if (Math.Abs(again - moved) > 0.012)
                errors.AppendLine(string.Format(ci, "yards calibration {0}-{1}: {2:0.00} measured again {3:0.000}, moved {4:0.00}", l1, l2, before[i], again, moved));
        }

        return b.ToString();
    }

    /// <summary>Draws the images in the folder (JPEG), with frames.txt (their names), model.txt and errors.txt.</summary>
    public static string Render(string folder)
    {
        Directory.CreateDirectory(folder);
        StringBuilder errors = new StringBuilder();
        List<string> names = new List<string>();
        try
        {
            File.WriteAllText(Path.Combine(folder, "model.txt"), Describe(), Encoding.UTF8);
        }
        catch (Exception e)
        {
            errors.AppendLine("model: " + e);
        }

        SwimRace fly = Butterfly50();
        SwimRace free = Freestyle100();
        Dictionary<SwimRace, SwimComputed> computed = new Dictionary<SwimRace, SwimComputed>();
        Dictionary<SwimRace, SwimReel> reels = new Dictionary<SwimRace, SwimReel>();
        SwimTiming timing = Timing();
        foreach (SwimRace race in new SwimRace[] { fly, free })
        {
            computed[race] = SwimCalculator.Compute(race, timing, 0.5);
            reels[race] = SwimReel.Build(race, computed[race]);
        }

        List<Frame> frames = Frames(fly, free);
        try
        {
            // (2.40.0) The long events: 200 of the race at a time (from the start, moving, at the end), the whole race after the finish.
            SwimRace long400 = Freestyle400();
            computed[long400] = SwimCalculator.Compute(long400, timing, 0.5);
            reels[long400] = SwimReel.Build(long400, computed[long400]);
            foreach (double t in new double[] { 60.0, 160.0, 185.0, 222.0, 229.8 })
                frames.Add(new Frame { Name = string.Format(ci, "fs400-{0:000.0}", t), Race = long400, Time = t, Width = 960, Height = 540 });
            frames.Add(new Frame { Name = "fs400-160.0-small", Race = long400, Time = 160.0, Width = 640, Height = 360 });
            StringBuilder dak = new StringBuilder();
            foreach (SwimBlock b in computed[long400].Blocks)
                dak.AppendLine(string.Format(ci, "{0}-{1}: ΔΑΚ {2}", b.From, b.To, b.Dak.HasValue ? b.Dak.Value.ToString("0.00", ci) : "-"));
            File.WriteAllText(Path.Combine(folder, "dak400.txt"), dak.ToString(), Encoding.UTF8);
        }
        catch (Exception e)
        {
            errors.AppendLine("400 m freestyle: " + e);
        }

        try
        {
            // The 100 m backstroke against the fictional final: the board and the Δ of the technical view.
            string error;
            SwimFinals finals = SwimFinals.Parse(FinalsJson(), out error);
            SwimRace back = Backstroke100();
            SwimFinal final = finals != null ? finals.For(back) : null;
            if (final == null)
                throw new InvalidOperationException("no final for the backstroke: " + error);
            back.Reference = SwimFinals.Reference(final, final.Swimmers[0]);
            computed[back] = SwimCalculator.Compute(back, timing, 0.5);
            reels[back] = SwimReel.Build(back, computed[back]);
            frames.Add(new Frame { Name = "bk-26.5-final", Race = back, Time = 26.5, Width = 960, Height = 540, Final = final });
            // (2.9.4) The last metres before the wall (the speed falls into the turn, no rise), the boards still whole 6 s after the 50 m.
            frames.Add(new Frame { Name = "bk-23.7-wall", Race = back, Time = 23.7, Width = 960, Height = 540, Final = final });
            frames.Add(new Frame { Name = "bk-25.5-wall", Race = back, Time = 25.5, Width = 960, Height = 540, Final = final });
            frames.Add(new Frame { Name = "bk-31.6-boards", Race = back, Time = 31.6, Width = 960, Height = 540, Final = final });
            frames.Add(new Frame { Name = "bk-26.5-final-export", Race = back, Time = 26.5, Width = 960, Height = 540, ExportWidth = 1280, Final = final });
            frames.Add(new Frame { Name = "bk-54.0-finish", Race = back, Time = 54.0, Width = 960, Height = 540, Final = final });
            frames.Add(new Frame { Name = "bk-58.6-end", Race = back, Time = 58.6, Width = 960, Height = 540, Final = final });
            frames.Add(new Frame { Name = "bk-26.5-portrait", Race = back, Time = 26.5, Width = 405, Height = 720, Final = final });
            frames.Add(new Frame { Name = "bk-26.5-small", Race = back, Time = 26.5, Width = 640, Height = 360, Final = final });
            frames.Add(new Frame { Name = "bk-03.0-underwater", Race = back, Time = 3.0, Width = 960, Height = 540, Final = final });
            frames.Add(new Frame { Name = "bk-28.0-underwater", Race = back, Time = 28.0, Width = 960, Height = 540, Final = final });

            // (2.48.0) The band at every size: the video in half a screen at 125 % (480 × 270), the video of a package made from it (an
            // export of 1280 with the proportions of a screen of 480) and an export of 1280 made from a big screen: the same graphics.
            frames.Add(new Frame { Name = "bk-31.6-half-480", Race = back, Time = 31.6, Width = 480, Height = 270, Final = final });
            frames.Add(new Frame { Name = "bk-31.6-pack-480", Race = back, Time = 31.6, Width = 1280, Height = 720, ExportWidth = 480, Final = final });
            frames.Add(new Frame { Name = "bk-31.6-pack-1280", Race = back, Time = 31.6, Width = 1280, Height = 720, ExportWidth = 1280, Final = final });
            CheckSizes(folder, back, final, computed[back], reels[back], timing, errors);
            RenderReport(folder, names, back, computed[back], final, timing);

            // (2.44.0) The dial of the ΔΑΚ in the band: fictional zones around the race and a PB, the ignition at the start of the video
            // (the start signal 2 s into it; a video that starts in the middle of the race), the 50 live, the 50 at its wall, the mean
            // after the finish, a race without zones, as an export of 1280.
            SwimRace dial = Backstroke100();
            dial.Reference = back.Reference;
            computed[dial] = SwimCalculator.Compute(dial, timing, 0.5);
            reels[dial] = SwimReel.Build(dial, computed[dial]);
            double mean = computed[dial].AvgDak ?? 10;
            dial.DakZones = new SwimDakZones { N = 24, Elite = SwimDakZones.Round2(mean - 0.55), High = SwimDakZones.Round2(mean - 0.12),
                Avg = SwimDakZones.Round2(mean + 0.55) };
            dial.PbDak = SwimDakZones.Round2(mean + 0.18);
            foreach (double intro in new double[] { 0.20, 0.50, 0.86, 1.30, 1.76 })
                frames.Add(new Frame { Name = string.Format(ci, "dial-ign-{0:0.00}", intro), Race = dial, Time = intro - 2.0, Intro = intro, Width = 960, Height = 540 });
            frames.Add(new Frame { Name = "dial-ign-1.10-midrace", Race = dial, Time = 18.0, Intro = 1.10, Width = 960, Height = 540 });
            foreach (double t in new double[] { 3.0, 13.0, 21.0, 27.0, 44.0, 54.0 })
                frames.Add(new Frame { Name = string.Format(ci, "dial-{0:00.0}", t), Race = dial, Time = t, Width = 960, Height = 540 });
            frames.Add(new Frame { Name = "dial-21.0-export", Race = dial, Time = 21.0, Width = 1280, Height = 720, ExportWidth = 1280 });
            SwimRace plain = Backstroke100();
            computed[plain] = SwimCalculator.Compute(plain, timing, 0.5);
            reels[plain] = SwimReel.Build(plain, computed[plain]);
            frames.Add(new Frame { Name = "dial-21.0-nozones", Race = plain, Time = 21.0, Width = 960, Height = 540 });
            StringBuilder dialText = new StringBuilder();
            dialText.AppendLine(string.Format(ci, "zones: ELITE ≤ {0:0.00} · ΥΨΗΛΟ ≤ {1:0.00} · ΜΕΤΡΙΟ ≤ {2:0.00} · PB {3:0.00} · mean {4:0.00}",
                dial.DakZones.Elite, dial.DakZones.High, dial.DakZones.Avg, dial.PbDak, computed[dial].AvgDak));
            foreach (SwimBlock b in computed[dial].Blocks)
                dialText.AppendLine(string.Format(ci, "  {0}-{1}: ΔΑΚ {2}", b.From, b.To, b.Dak.HasValue ? b.Dak.Value.ToString("0.00", ci) : "-"));
            for (double t = -1.0; t <= 56.0 + 1e-9; t += 1.0)
            {
                SwimReelScene probe = new SwimReelScene { Race = dial, Computed = computed[dial], Reel = reels[dial], Timing = timing, Time = t, Timestamp = Ts(t) };
                dialText.AppendLine(string.Format(ci, "{0,5:0.0} s {1,6:0.0} m  {2}", t, reels[dial].DistanceAt(Math.Max(0, t)), SwimReelPainter.DialText(probe)));
            }

            // The value up to now just before each wall is the ΔΑΚ of the 50 of the PDF (the same strokes and seconds).
            foreach (SwimBlock b in computed[dial].Blocks.Where(x => x.Dak.HasValue))
            {
                SwimRow wallRow = computed[dial].Rows.FirstOrDefault(r => r.D == b.To);
                if (wallRow == null || !wallRow.T.HasValue)
                    continue;
                double before = wallRow.T.Value - 0.03;
                SwimReelScene probe = new SwimReelScene { Race = dial, Computed = computed[dial], Reel = reels[dial], Timing = timing, Time = before, Timestamp = Ts(before) };
                string text = SwimReelPainter.DialText(probe);
                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(text, @"≈(\d+\.\d+)");
                double live = m.Success ? double.Parse(m.Groups[1].Value, ci) : double.NaN;
                bool same = !double.IsNaN(live) && Math.Abs(live - b.Dak.Value) <= 0.03;
                dialText.AppendLine(string.Format(ci, "wall {0}: {1:0.00} s before it {2} · the 50 {3:0.00} · {4}", b.To, 0.03, text, b.Dak.Value, same ? "ok" : "DIFFERENT"));
                if (!same)
                    errors.AppendLine(string.Format(ci, "dial: the value up to now before the wall of {0} ({1}) is not the ΔΑΚ of the 50 ({2:0.00})", b.To, text, b.Dak.Value));
            }

            File.WriteAllText(Path.Combine(folder, "dial.txt"), dialText.ToString(), Encoding.UTF8);

            // (2.45.0) The band at the bottom (the board of the final and the Δ as one band, the mockup «Κάτω πλαίσια» Α): the ignition (the
            // band rising, the tiles turning up), before the first checkpoint, the change at the 95 m (the athlete from 7th to 4th: the tiles
            // slide across the pod, their numbers turn over), the finish as an export of 1280. Its numbers are those of the board of each
            // checkpoint and the Δ of the race.
            foreach (double intro in new double[] { 1.10, 1.35, 1.60, 1.90 })
                frames.Add(new Frame { Name = string.Format(ci, "dock-ign-{0:0.00}", intro), Race = back, Time = intro - 2.0, Intro = intro, Width = 960, Height = 540, Final = final });
            frames.Add(new Frame { Name = "dock-03.0-before", Race = back, Time = 3.0, Width = 960, Height = 540, Final = final });
            SwimRow r95 = computed[back].Rows.First(r => r.D == 95);
            foreach (double dt in new double[] { 0.12, 0.30, 0.55, 1.20 })
                frames.Add(new Frame { Name = string.Format(ci, "dock-95+{0:0.00}", dt), Race = back, Time = r95.T.Value + dt, Width = 960, Height = 540, Final = final });
            frames.Add(new Frame { Name = "dock-54.0-finish-1280", Race = back, Time = 54.0, Width = 1280, Height = 720, ExportWidth = 1280, Final = final });
            SwimRace noFinal = Backstroke100();
            noFinal.Reference = back.Reference;
            computed[noFinal] = SwimCalculator.Compute(noFinal, timing, 0.5);
            reels[noFinal] = SwimReel.Build(noFinal, computed[noFinal]);
            frames.Add(new Frame { Name = "dock-31.0-delta-only", Race = noFinal, Time = 31.0, Width = 960, Height = 540 });

            StringBuilder dockText = new StringBuilder();
            for (double t = -1.0; t <= 56.0 + 1e-9; t += 1.0)
            {
                SwimReelScene probe = new SwimReelScene { Race = back, Computed = computed[back], Reel = reels[back], Timing = timing, Time = t, Timestamp = Ts(t),
                    Final = final, BoardName = "ΔΟΚΙΜΑΣΤΙΚΟΣ", Delta = true };
                dockText.AppendLine(string.Format(ci, "{0,5:0.0} s  {1}", t, SwimReelPainter.DockText(probe)));
            }

            // One second after each checkpoint of the final: the place, each swimmer from the athlete and the Δ, as the board and the race.
            foreach (SwimRow row in computed[back].Rows.Where(r => r.T.HasValue && final.Swimmers.Any(sw => sw.TimeAt(r.D).HasValue)))
            {
                double at = row.T.Value + 1.0;
                SwimReelScene probe = new SwimReelScene { Race = back, Computed = computed[back], Reel = reels[back], Timing = timing, Time = at, Timestamp = Ts(at),
                    Final = final, BoardName = "ΔΟΚΙΜΑΣΤΙΚΟΣ", Delta = true };
                string text = SwimReelPainter.DockText(probe);
                List<SwimFinalsBoardRow> board = SwimFinalsCompare.Board(final, row.D, row.T.Value, "ΔΟΚΙΜΑΣΤΙΚΟΣ");
                SwimFinalsBoardRow me = board.First(b => b.IsAthlete);
                List<string> missing = new List<string>();
                if (!text.StartsWith(string.Format(ci, "{0} M · {1} · ", row.D, SwimLang.Ordinal(me.Place)), StringComparison.Ordinal))
                    missing.Add("the place " + SwimLang.Ordinal(me.Place));
                foreach (SwimFinalsBoardRow b in board.Where(x => !x.IsAthlete))
                {
                    string family = b.Name.Contains(". ") ? b.Name.Substring(b.Name.IndexOf(". ", StringComparison.Ordinal) + 2) : b.Name;
                    string want = b.Place.ToString(ci) + ":" + family + ":" + SwimReference.FormatDelta(b.Time - me.Time);
                    if (!text.Contains(want))
                        missing.Add(want);
                }

                if (row.Delta.HasValue && !text.EndsWith("Δ " + SwimReference.FormatDelta(row.Delta.Value) + " s", StringComparison.Ordinal))
                    missing.Add("Δ " + SwimReference.FormatDelta(row.Delta.Value));
                dockText.AppendLine(string.Format(ci, "{0} M +1 s: {1} · {2}", row.D, text, missing.Count == 0 ? "ok" : "MISSING " + string.Join(", ", missing.ToArray())));
                if (missing.Count > 0)
                    errors.AppendLine(string.Format(ci, "dock: at {0} m the band does not show {1} ({2})", row.D, string.Join(", ", missing.ToArray()), text));
            }

            File.WriteAllText(Path.Combine(folder, "dock.txt"), dockText.ToString(), Encoding.UTF8);

            // (2.9.4) The speed of the curve through the checkpoints around the first wall of the backstroke: one curve per length.
            StringBuilder speed = new StringBuilder();
            for (double t = 21.0; t <= 34.0 + 1e-9; t += 0.25)
                speed.AppendLine(string.Format(ci, "{0:0.00} s  {1:0.00} m  {2:0.00} m/s", t, reels[back].DistanceAt(t), reels[back].SpeedAt(t)));
            File.WriteAllText(Path.Combine(folder, "speed.txt"), speed.ToString(), Encoding.UTF8);
            RenderOverlay(folder, names, back);
            RenderBars(folder, names);
        }
        catch (Exception e)
        {
            errors.AppendLine("backstroke against the final: " + e);
        }

        try
        {
            // (2.47.0) A fictional 4 × 100 m medley relay: the band of its exchanges at the bottom (only for a relay: the scale with the
            // needle, the exchange in the pod, the four swimmers with the time and the ΔΑΚ of each leg), the dial with the zones of each
            // leg. Its numbers: the exchanges of the race, the times of the legs from the touches, the ΔΑΚ of the 50s of each leg.
            SwimRace relay = MedleyRelay400();
            computed[relay] = SwimCalculator.Compute(relay, timing, 0.5);
            reels[relay] = SwimReel.Build(relay, computed[relay]);
            List<SwimExchange> exchanges = SwimRelay.Exchanges(relay, computed[relay]);
            double finishAt = reels[relay].Finish ?? 218.0;
            frames.Add(new Frame { Name = "relay-020.0-leg1-1280", Race = relay, Time = 20.0, Width = 1280, Height = 720, ExportWidth = 1280 });
            frames.Add(new Frame { Name = "relay-ign-1.45", Race = relay, Time = 1.45 - 2.0, Intro = 1.45, Width = 960, Height = 540 });
            foreach (SwimExchange x in exchanges.Where(e => e.Touch.HasValue))
            {
                frames.Add(new Frame { Name = string.Format(ci, "relay-ex{0}-running", x.Number), Race = relay, Time = x.Touch.Value + 0.10, Width = 960, Height = 540 });
                if (x.FeetOff.HasValue)
                    frames.Add(new Frame { Name = string.Format(ci, "relay-ex{0}-done", x.Number), Race = relay, Time = x.FeetOff.Value + 0.25, Width = 960, Height = 540 });
            }

            SwimExchange third = exchanges.FirstOrDefault(e => e.Number == 3);
            if (third != null && third.FeetOff.HasValue)
                frames.Add(new Frame { Name = "relay-ex3-done-1280", Race = relay, Time = third.FeetOff.Value + 1.0, Width = 1280, Height = 720, ExportWidth = 1280 });
            frames.Add(new Frame { Name = "relay-finish-1280", Race = relay, Time = finishAt + 0.5, Width = 1280, Height = 720, ExportWidth = 1280 });
            SwimRace relayPlain = MedleyRelay400();
            relayPlain.LegDakZones = null;
            computed[relayPlain] = SwimCalculator.Compute(relayPlain, timing, 0.5);
            reels[relayPlain] = SwimReel.Build(relayPlain, computed[relayPlain]);
            frames.Add(new Frame { Name = "relay-150.0-nozones", Race = relayPlain, Time = 150.0, Width = 960, Height = 540 });
            CheckRelay(folder, relay, computed[relay], reels[relay], timing, errors);

            // (2.48.1) The heads of the swimmers in the water after the exchanges (entries) are not the entry of the start: the first
            // leg in backstroke has none. No ENTRY card at an exchange, and the time under water of the start never below zero (it
            // was "−50.58 s under water", the breakout of the start minus the entry of the second swimmer).
            SwimRace relayIn = MedleyRelay400();
            foreach (SwimExchange x in exchanges.Where(e => e.FeetOff.HasValue))
                Add(relayIn, SwimMarkType.Entry, x.FeetOff.Value + 0.86, 0);
            SwimComputed cIn = SwimCalculator.Compute(relayIn, timing, 0.5);
            SwimReel rIn = SwimReel.Build(relayIn, cIn);
            if (rIn.Entry.HasValue)
                errors.AppendLine(string.Format(ci, "relay entries: the entry of the start at {0:0.00} s (the head after an exchange)", rIn.Entry.Value));
            foreach (SwimReelBadge badge in rIn.Badges)
            {
                if (badge.Title == SwimLang.T("ΕΙΣΟΔΟΣ"))
                    errors.AppendLine(string.Format(ci, "relay entries: an ENTRY card at {0:0.00} s ({1})", badge.Time, badge.Value));
                string detail = (badge.Detail ?? "").Trim();
                if (detail.StartsWith("-") || detail.StartsWith("\u2212"))
                    errors.AppendLine(string.Format(ci, "relay entries: {0} at {1:0.00} s: {2}", badge.Title, badge.Time, detail));
            }

            if (!rIn.FirstBreakout.HasValue || Math.Abs(rIn.FirstBreakout.Value - 5.40) > 0.02)
                errors.AppendLine("relay entries: the breakout of the start " + F(rIn.FirstBreakout) + " (want 5.40)");
        }
        catch (Exception e)
        {
            errors.AppendLine("relay: " + e);
        }

        try
        {
            // (2.49.0) A pool in yards: the «15» of every length at the 15 m mark (16.4 yd), the rate of the clean swimming from all the
            // cycles of the length, the lines «15»/«10» of a calibration of a file of before at the marks (yards.txt, yards-payload.json;
            // the fictional 100 freestyle of 25 in yards).
            SwimRace yards = Freestyle100();
            yards.PoolUnit = SwimRace.UnitYards;
            computed[yards] = SwimCalculator.Compute(yards, timing, 0.5);
            reels[yards] = SwimReel.Build(yards, computed[yards]);
            foreach (double t in new double[] { 3.0, 6.6, 9.4, 18.6, 51.0 })
                frames.Add(new Frame { Name = string.Format(ci, "yd-{0:00.0}", t), Race = yards, Time = t, Width = 960, Height = 540 });
            File.WriteAllText(Path.Combine(folder, "yards.txt"), YardsCheck(folder, yards, computed[yards], reels[yards], timing, errors), Encoding.UTF8);
        }
        catch (Exception e)
        {
            errors.AppendLine("yards: " + e);
        }

        foreach (Frame frame in frames)
        {
            try
            {
                using (Bitmap image = Draw(frame, computed[frame.Race], reels[frame.Race], timing))
                    SaveJpeg(image, Path.Combine(folder, frame.Name + ".jpg"), 65);
                names.Add(frame.Name);
            }
            catch (Exception e)
            {
                errors.AppendLine(frame.Name + ": " + e);
            }
        }

        // The skeleton (fictional, drawn) and a check of the pose models of the program.
        try
        {
            RenderSkeleton(folder, names);
        }
        catch (Exception e)
        {
            errors.AppendLine("skeleton: " + e);
        }

        try
        {
            RenderHud(folder);
        }
        catch (Exception e)
        {
            errors.AppendLine("hud: " + e);
        }

        try
        {
            RenderPanel(folder, names);
        }
        catch (Exception e)
        {
            errors.AppendLine("panel: " + e);
        }

        try
        {
            RenderProposal(folder, names);
        }
        catch (Exception e)
        {
            errors.AppendLine("proposal: " + e);
        }

        try
        {
            RenderFinals(folder, names);
        }
        catch (Exception e)
        {
            errors.AppendLine("finals: " + e);
        }

        try
        {
            RenderDial(folder, names);
        }
        catch (Exception e)
        {
            errors.AppendLine("dial: " + e);
        }

        try
        {
            File.WriteAllText(Path.Combine(folder, "pose.txt"), PoseCheck() + ProposalsCheck() + StartLightCheck() + FinalsCheck(), Encoding.UTF8);
        }
        catch (Exception e)
        {
            errors.AppendLine("pose: " + e);
        }

        try
        {
            File.WriteAllText(Path.Combine(folder, "checks.txt"), PilotBreakoutsCheck() + OfficialLapCheck() + LearningMergeCheck() + MoveSameEventCheck(errors),
                Encoding.UTF8);
        }
        catch (Exception e)
        {
            errors.AppendLine("checks: " + e);
        }

        File.WriteAllLines(Path.Combine(folder, "frames.txt"), names.ToArray());
        if (errors.Length > 0)
            File.WriteAllText(Path.Combine(folder, "errors.txt"), errors.ToString(), Encoding.UTF8);
        return names.Count + " images, " + (errors.Length > 0 ? "errors:\n" + errors : "no errors");
    }

    /// <summary>
    /// The round button of the analysis in full screen (2.9.5, SwimHudDial, internal: by reflection), with fictional buttons over a
    /// drawn pool: closed and hidden, open in the middle, open at its first place (bottom middle), open in a corner.
    /// </summary>
    private static void RenderDial(string folder, List<string> names)
    {
        Type dialType = typeof(SwimAnalysisManager).Assembly.GetType("Kinovea.ScreenManager.SwimHudDial");
        System.Reflection.MethodInfo preview = dialType != null ?
            dialType.GetMethod("Preview", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
        if (preview == null)
            throw new InvalidOperationException("SwimHudDial.Preview not found");

        string[] variants = new string[] { "dial-closed", "dial-open", "dial-bottom", "dial-corner", "dial-turn", "dial-check" };
        for (int i = 0; i < variants.Length; i++)
        {
            using (Bitmap image = (Bitmap)preview.Invoke(null, new object[] { i }))
                SaveJpeg(image, Path.Combine(folder, variants[i] + ".jpg"), 85);
            names.Add(variants[i]);
        }
    }

    /// <summary>
    /// (2.48.0) The graphics of the technical view the same at every size: a package made from half a screen (an export of 1280 with
    /// the proportions of a screen of 480) and one made from a big screen differ only in the rounding of their drawing, and the video in
    /// half a screen is the export of 1280 made smaller (until 2.47.0 a small screen had the layout of the narrow images, without the dial
    /// and the band at the bottom). The mean difference of their pixels (0–255) in band-sizes.txt.
    /// </summary>
    private static void CheckSizes(string folder, SwimRace back, SwimFinal final, SwimComputed computed, SwimReel reel, SwimTiming timing, StringBuilder errors)
    {
        StringBuilder text = new StringBuilder();
        foreach (Size size in new Size[] { new Size(384, 216), new Size(480, 270), new Size(560, 315), new Size(640, 360), new Size(960, 540), new Size(405, 720) })
            text.AppendLine(string.Format(ci, "{0} × {1}: drawn at {2:0.000} of its size", size.Width, size.Height, SwimReelPainter.Shrink(size)));

        foreach (double t in new double[] { 2.0, 31.6, 54.0 })
        {
            Frame small = new Frame { Race = back, Time = t, Width = 1280, Height = 720, ExportWidth = 480, Final = final };
            Frame big = new Frame { Race = back, Time = t, Width = 1280, Height = 720, ExportWidth = 1280, Final = final };
            Frame half = new Frame { Race = back, Time = t, Width = 480, Height = 270, Final = final };
            using (Bitmap a = Draw(small, computed, reel, timing))
            using (Bitmap b = Draw(big, computed, reel, timing))
            using (Bitmap h = Draw(half, computed, reel, timing))
            using (Bitmap bh = new Bitmap(480, 270, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bh))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(b, new Rectangle(0, 0, 480, 270));
                }

                double pack = MeanDifference(a, b), screen = MeanDifference(h, bh);
                bool same = pack <= 6.0 && screen <= 9.0;
                text.AppendLine(string.Format(ci, "{0:0.0} s: package of a screen of 480 vs of 1280 {1:0.00} · half a screen vs the export of 1280 made smaller {2:0.00} · {3}",
                    t, pack, screen, same ? "the same" : "DIFFERENT"));
                if (!same)
                    errors.AppendLine(string.Format(ci, "sizes: at {0:0.0} s the graphics of a small screen are not those of a big one ({1:0.00}, {2:0.00})", t, pack, screen));
            }
        }

        File.WriteAllText(Path.Combine(folder, "band-sizes.txt"), text.ToString(), Encoding.UTF8);
    }

    /// <summary>The mean difference of the pixels of two images of the same size (0–255, the three colours).</summary>
    private static double MeanDifference(Bitmap a, Bitmap b)
    {
        Rectangle r = new Rectangle(0, 0, a.Width, a.Height);
        BitmapData da = a.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        BitmapData db = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            byte[] pa = new byte[da.Stride * a.Height], pb = new byte[db.Stride * b.Height];
            System.Runtime.InteropServices.Marshal.Copy(da.Scan0, pa, 0, pa.Length);
            System.Runtime.InteropServices.Marshal.Copy(db.Scan0, pb, 0, pb.Length);
            double total = 0;
            for (int y = 0; y < a.Height; y++)
            {
                int ia = y * da.Stride, ib = y * db.Stride;
                for (int x = 0; x < 3 * a.Width; x++)
                    total += Math.Abs(pa[ia + x] - pb[ib + x]);
            }

            return total / (3.0 * a.Width * a.Height);
        }
        finally
        {
            a.UnlockBits(da);
            b.UnlockBits(db);
        }
    }

    private static Bitmap Draw(Frame frame, SwimComputed computed, SwimReel reel, SwimTiming timing)
    {
        // As a video export: the image of the video size, the graphics of a screen of ExportWidth.
        int w = frame.ExportWidth > 0 ? ReferenceWidth : frame.Width;
        int h = frame.ExportWidth > 0 ? ReferenceHeight : frame.Height;
        Bitmap image = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (Graphics g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            long timestamp = Ts(frame.Time);
            float sx = w / (float)ReferenceWidth, sy = h / (float)ReferenceHeight;
            DrawPool(g, w, h, frame.Race, timestamp, sx, sy);

            SwimReelScene scene = new SwimReelScene();
            scene.Race = frame.Race;
            scene.Computed = computed;
            scene.Reel = reel;
            scene.Timing = timing;
            scene.Timestamp = timestamp;
            scene.Time = timing.Seconds(timestamp, frame.Race.StartTimestamp.Value);
            scene.Final = frame.Final;
            scene.BoardName = "ΔΟΚΙΜΑΣΤΙΚΟΣ";
            scene.Delta = true;
            scene.Intro = frame.Intro;
            if (frame.ExportWidth > 0)
            {
                float scale = Math.Max(0.25f, w / (float)frame.ExportWidth);
                Size logical = new Size((int)Math.Round(w / scale), (int)Math.Round(h / scale));
                float lx = sx / scale, ly = sy / scale;
                scene.FromImage = p => new PointF(p.X * lx, p.Y * ly);
                GraphicsState state = g.Save();
                g.ScaleTransform(scale, scale);
                SwimReelPainter.Paint(g, logical, scene);
                g.Restore(state);
            }
            else
            {
                scene.FromImage = p => new PointF(p.X * sx, p.Y * sy);
                SwimReelPainter.Paint(g, new Size(w, h), scene);
            }
        }

        if (frame.ExportWidth <= 0)
            return image;

        Bitmap small = new Bitmap(frame.Width, frame.Height, PixelFormat.Format24bppRgb);
        using (Graphics g = Graphics.FromImage(small))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(image, new Rectangle(0, 0, small.Width, small.Height));
        }

        image.Dispose();
        return small;
    }

    /// <summary>Water, lane ropes and the swimmer (a dark shape with white water) where the track says.</summary>
    private static void DrawPool(Graphics g, int w, int h, SwimRace race, long timestamp, float sx, float sy)
    {
        using (LinearGradientBrush water = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(28, 112, 158), Color.FromArgb(8, 52, 88), LinearGradientMode.Vertical))
            g.FillRectangle(water, 0, 0, w, h);

        for (int k = -7; k <= 7; k++)
        {
            float y = (568 + 84 * k) * sy;
            if (y < -10 || y > h + 10)
                continue;

            float dash = 26 * sx;
            int i = 0;
            for (float x = -dash; x < w; x += dash, i++)
            {
                using (SolidBrush b = new SolidBrush(i % 2 == 0 ? Color.FromArgb(220, 205, 40, 40) : Color.FromArgb(220, 235, 235, 235)))
                    g.FillEllipse(b, x, y - 4 * sy, dash - 2 * sx, 8 * sy);
            }
        }

        SwimTrack track = race.TrackAt(timestamp);
        float px, py, top, bottom;
        if (track == null || !track.TryGet(timestamp, 0, out px, out py, out top, out bottom))
            return;

        float cx = px * sx, cy = py * sy, len = 150 * sx, thick = 26 * sy;
        using (SolidBrush splash = new SolidBrush(Color.FromArgb(150, 240, 248, 255)))
            g.FillEllipse(splash, cx - len * 0.75f, cy - thick, len * 1.2f, thick * 2);
        using (SolidBrush body = new SolidBrush(Color.FromArgb(230, 20, 26, 34)))
            g.FillEllipse(body, cx - len / 2, cy - thick / 3, len, thick * 0.66f);
        using (SolidBrush cap = new SolidBrush(Color.FromArgb(255, 240, 200, 20)))
            g.FillEllipse(cap, cx + len / 2 - 22 * sx, cy - 10 * sy, 22 * sx, 20 * sy);
    }

    /// <summary>A fictional skeleton of a track start seen from the side: set position, drive, flight, entry (reference pixels).</summary>
    private static SwimSkeleton StartSkeleton()
    {
        // Joints (SwimJoints order) at four moments; the left side is the near side.
        float[][] keys =
        {
            new float[] { 885,560, 935,515, 945,522, 915,565, 925,568, 905,605, 912,606, 1000,470, 1008,474, 960,520, 1045,512, 952,598, 1085,592, 975,600, 1105,595, 935,602, 1070,600 },
            new float[] { 820,545, 880,500, 888,505, 830,520, 838,525, 780,515, 788,518, 960,470, 968,474, 920,525, 1010,505, 948,598, 1060,560, 970,600, 1080,560, 930,604, 1046,566 },
            new float[] { 640,500, 700,480, 706,484, 640,470, 646,474, 580,462, 586,466, 820,470, 826,474, 900,470, 906,476, 980,462, 986,468, 1000,470, 1006,476, 990,450, 996,456 },
            new float[] { 520,600, 570,565, 576,568, 520,590, 526,594, 470,625, 476,628, 680,520, 686,524, 760,490, 766,494, 840,465, 846,470, 860,470, 866,476, 850,450, 856,455 }
        };
        double[] times = { 0, 0.45, 0.95, 1.35 };
        SwimSkeleton s = new SwimSkeleton();
        s.Start = Ts(0);
        s.Step = PerFrame;
        int n = (int)Math.Round(times[times.Length - 1] * Fps) + 1;
        for (int i = 0; i < n; i++)
        {
            double t = i / Fps;
            int k = 0;
            while (k < times.Length - 2 && t > times[k + 1])
                k++;
            double f = Math.Max(0, Math.Min(1, (t - times[k]) / (times[k + 1] - times[k])));
            SwimPose pose = new SwimPose();
            for (int j = 0; j < SwimJoints.Count; j++)
            {
                pose.X[j] = (float)(keys[k][2 * j] * (1 - f) + keys[k + 1][2 * j] * f + 1.5 * Math.Sin(i * 0.7 + j));
                pose.Y[j] = (float)(keys[k][2 * j + 1] * (1 - f) + keys[k + 1][2 * j + 1] * f + 1.5 * Math.Cos(i * 0.9 + j));
                pose.Visibility[j] = SwimJoints.IsLeft(j) || j == SwimJoints.Nose ? 0.95f : 0.7f;
            }

            s.Add(pose);
        }

        return s;
    }

    private static void RenderSkeleton(string folder, List<string> names)
    {
        SwimSkeleton skeleton = StartSkeleton();
        foreach (double t in new double[] { 0.1, 0.9 })
        {
            string name = "skeleton-" + t.ToString("0.0", ci);
            using (Bitmap image = new Bitmap(960, 540, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(image))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                float sx = 960f / ReferenceWidth, sy = 540f / ReferenceHeight;
                using (LinearGradientBrush water = new LinearGradientBrush(new Rectangle(0, 0, 960, 540), Color.FromArgb(150, 190, 215), Color.FromArgb(18, 92, 140), LinearGradientMode.Vertical))
                    g.FillRectangle(water, 0, 0, 960, 540);
                using (SolidBrush block = new SolidBrush(Color.FromArgb(235, 235, 240)))
                    g.FillRectangle(block, 900 * sx, 600 * sy, 260 * sx, 40 * sy);
                SwimSkeletonPainter.Paint(g, skeleton, Ts(t), p => new PointF(p.X * sx, p.Y * sy), 1f, true);
                SaveJpeg(image, Path.Combine(folder, name + ".jpg"), 65);
            }

            names.Add(name);
        }
    }

    /// <summary>The box of a proposal being checked, on the fictional start.</summary>
    /// <summary>100 m backstroke, long course: the race compared with a fictional final.</summary>
    public static SwimRace Backstroke100()
    {
        SwimRace race = new SwimRace();
        race.Athlete = "ΔΟΚΙΜΑΣΤΙΚΟΣ ΑΘΛΗΤΗΣ";
        race.AthleteGender = "Ανδρών";
        race.Lane = 3;
        race.Style = "bk";
        race.Distance = 100;
        race.Pool = 50;
        race.Competition = "Δοκιμή γραφικών";
        race.Checkpoints = SwimPresets.DefaultCheckpoints(100, 50, false);
        race.StartTimestamp = Ts(0);
        Add(race, SwimMarkType.Reaction, 0.20, 0);
        Add(race, SwimMarkType.FeetOff, 0.58, 0);
        Add(race, SwimMarkType.Entry, 0.67, 0);
        Add(race, SwimMarkType.Breakout, 5.40, 0);
        int[] distances = { 15, 25, 35, 45, 50, 65, 75, 85, 95, 100 };
        double[] times = { 6.20, 11.62, 17.10, 22.66, 25.62, 32.80, 38.25, 43.90, 49.62, 52.95 };
        Splits(race, distances, times);
        Add(race, SwimMarkType.FeetOff, 25.92, 0);
        Add(race, SwimMarkType.Breakout, 31.12, 0);
        for (double t = 5.62; t < 25.0; t += 0.64)
            Add(race, SwimMarkType.Stroke, t, 0);
        for (double t = 31.30; t < 52.4; t += 0.66)
            Add(race, SwimMarkType.Stroke, t, 0);
        race.UnderwaterDist = 14.1;
        race.GetTurn(50, true).UnderwaterDist = 12.4;
        return race;
    }

    /// <summary>
    /// (2.47.0) A fictional 4 × 100 m medley relay (50 m pool): each leg of 100 with the shape of the fictional backstroke (its times scaled
    /// to the leg), the touch at the end of each leg marked, the feet of the next swimmer off the block 0.22, 0.31 and 0.18 s after it,
    /// the push-off and the breakout of each turn, strokes in every length at the rate of the stroke of the leg; fictional names; the
    /// fictional zones of the individual event of each leg (backstroke, breaststroke, butterfly, freestyle 100).
    /// </summary>
    public static SwimRace MedleyRelay400()
    {
        SwimRace race = new SwimRace();
        race.Athlete = "ΔΟΚΙΜΑΣΤΙΚΗ ΟΜΑΔΑ";
        race.AthleteGender = "Ανδρών";
        race.Lane = 4;
        race.Style = "im";
        race.Relay = true;
        race.Distance = 400;
        race.Pool = 50;
        race.Competition = "Δοκιμή γραφικών";
        race.Checkpoints = SwimPresets.DefaultCheckpoints(400, 50, true);
        race.StartTimestamp = Ts(0);
        double[] legs = { 54.90, 61.20, 53.50, 48.40 };
        double[] exchange = { 0, 0.22, 0.31, 0.18 };
        double[] period = { 0.64, 1.25, 1.10, 0.58 };
        string[] names = { "ΠΡΩΤΟΣ ΔΟΚΙΜΗΣ", "ΔΕΥΤΕΡΟΣ ΔΟΚΙΜΗΣ", "ΤΡΙΤΟΣ ΔΟΚΙΜΗΣ", "ΤΕΤΑΡΤΟΣ ΔΟΚΙΜΗΣ" };
        int[] shapeD = { 0, 15, 25, 35, 45, 50, 65, 75, 85, 95, 100 };
        double[] shapeT = { 0, 6.20, 11.62, 17.10, 22.66, 25.62, 32.80, 38.25, 43.90, 49.62, 52.95 };
        Func<double, double> shape = d =>
        {
            for (int i = 1; i < shapeD.Length; i++)
            {
                if (d <= shapeD[i] + 1e-9)
                    return (shapeT[i - 1] + (shapeT[i] - shapeT[i - 1]) * (d - shapeD[i - 1]) / (shapeD[i] - shapeD[i - 1])) / 52.95;
            }
            return 1;
        };
        double[] touch = new double[5];
        for (int i = 0; i < 4; i++)
            touch[i + 1] = touch[i] + legs[i];
        foreach (int d in race.Checkpoints)
        {
            int i = Math.Min(3, (d - 1) / 100);
            Add(race, SwimMarkType.Split, touch[i] + shape(d - i * 100) * legs[i], d);
        }

        Add(race, SwimMarkType.Reaction, 0.20, 0);
        Add(race, SwimMarkType.FeetOff, 0.62, 0);
        Add(race, SwimMarkType.Breakout, 5.40, 0);
        for (int i = 0; i < 4; i++)
        {
            double t0 = touch[i], k = legs[i] / 52.95, off = i == 0 ? 0.62 : t0 + exchange[i];
            if (i > 0)
            {
                Add(race, SwimMarkType.FeetOff, off, 0);
                Add(race, SwimMarkType.Breakout, off + 4.20, 0);
            }

            double wall = t0 + 25.62 * k;
            Add(race, SwimMarkType.FeetOff, wall + 0.30, 0);
            Add(race, SwimMarkType.Breakout, wall + 5.20, 0);
            double first = i == 0 ? 5.62 : off + 4.40;
            for (double t = first; t < wall - 0.45; t += period[i])
                Add(race, SwimMarkType.Stroke, t, 0);
            for (double t = wall + 5.40; t < touch[i + 1] - 0.45; t += period[i])
                Add(race, SwimMarkType.Stroke, t, 0);

            SwimRelayLeg l = race.RelayLegFor(i + 1);
            l.Athlete = names[i];
        }

        race.LegDakZones = new List<SwimDakZones>
        {
            new SwimDakZones { N = 18, Elite = 13.90, High = 14.60, Avg = 15.40 },
            new SwimDakZones { N = 15, Elite = 11.20, High = 11.80, Avg = 12.60 },
            new SwimDakZones { N = 12, Elite = 10.40, High = 10.90, Avg = 11.60 },
            new SwimDakZones { N = 31, Elite = 12.90, High = 13.40, Avg = 14.00 }
        };
        return race;
    }

    /// <summary>
    /// (2.47.0) The checks of the band of the relay and of its dial: the time of each exchange in the pod after its feet left the block
    /// (as the exchanges of the race), the time and the ΔΑΚ of each leg after the finish (the touches, the 50s of the leg) with the zone of
    /// its leg, «– –» before the first touch; the dial before each wall shows the zone of the leg of its 50 (the zones of that leg). The
    /// band second by second in relaydock.txt.
    /// </summary>
    private static void CheckRelay(string folder, SwimRace relay, SwimComputed c, SwimReel reel, SwimTiming timing, StringBuilder errors)
    {
        StringBuilder text = new StringBuilder();
        Func<double, SwimReelScene> probe = t => new SwimReelScene { Race = relay, Computed = c, Reel = reel, Timing = timing, Time = t, Timestamp = Ts(t) };
        for (double t = -1.0; t <= (reel.Finish ?? 218.0) + 2.0 + 1e-9; t += 1.0)
            text.AppendLine(string.Format(ci, "{0,6:0.0} s  {1}", t, SwimReelPainter.DockText(probe(t))));

        List<SwimExchange> exchanges = SwimRelay.Exchanges(relay, c);
        string before = SwimReelPainter.DockText(probe(10.0));
        bool okBefore = before.StartsWith("1→2 – –", StringComparison.Ordinal);
        text.AppendLine("before the first touch: " + before + " · " + (okBefore ? "ok" : "WRONG"));
        if (!okBefore)
            errors.AppendLine("relay band: before the first touch " + before);

        foreach (SwimExchange x in exchanges)
        {
            if (!x.Time.HasValue || !x.FeetOff.HasValue)
            {
                errors.AppendLine(string.Format(ci, "relay band: exchange {0} without its time", x.Number));
                continue;
            }

            string at = SwimReelPainter.DockText(probe(x.FeetOff.Value + 0.5));
            string want = string.Format(ci, "{0}→{1} {2}", x.Number, x.Number + 1, SwimRelay.Figure(x.Time.Value));
            bool same = at.StartsWith(want, StringComparison.Ordinal);
            text.AppendLine(string.Format(ci, "exchange {0} (+0.5 s after the feet): {1} · {2}", x.Number, at, same ? "ok" : "WRONG, want " + want));
            if (!same)
                errors.AppendLine("relay band: " + at + " (want " + want + ")");
            string running = SwimReelPainter.DockText(probe(x.Touch.Value + 0.05));
            if (!running.StartsWith(string.Format(ci, "{0}→{1} ≈", x.Number, x.Number + 1), StringComparison.Ordinal))
                errors.AppendLine("relay band: not running from the touch: " + running);
        }

        string end = SwimReelPainter.DockText(probe((reel.Finish ?? 218.0) + 0.5));
        for (int i = 0; i < 4; i++)
        {
            int lo = i * 100, hi = lo + 100;
            SwimRow startRow = lo == 0 ? null : c.Rows.First(r => r.D == lo), endRow = c.Rows.First(r => r.D == hi);
            double legTime = endRow.T.Value - (startRow != null ? startRow.T.Value : 0);
            List<double> daks = c.Blocks.Where(k => k.Dak.HasValue && k.From >= lo && k.To <= hi).Select(k => k.Dak.Value).ToList();
            string dak = daks.Count > 0 ? SwimDakZones.Text(daks.Average()) + " " + SwimDakZones.Names[relay.LegDakZones[i].ZoneOf(daks.Average())] : "–";
            string want = string.Format(ci, "{0}:{1} {2}", i + 1, SwimReference.FormatTime(legTime), dak);
            bool has = end.Contains(want);
            text.AppendLine(string.Format(ci, "leg {0}: {1} · {2}", i + 1, want, has ? "ok" : "MISSING"));
            if (!has)
                errors.AppendLine("relay band at the finish: " + end + " (want " + want + ")");
        }

        // The dial just before each wall: the 50 up to now with the zone of the leg of its 50.
        foreach (SwimBlock blk in c.Blocks.Where(x => x.Dak.HasValue))
        {
            SwimRow wallRow = c.Rows.FirstOrDefault(r => r.D == blk.To);
            if (wallRow == null || !wallRow.T.HasValue)
                continue;
            int leg = Math.Min(3, (blk.To - 1) / 100);
            string dial = SwimReelPainter.DialText(probe(wallRow.T.Value - 0.03));
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(dial, @"≈(\d+\.\d+) (\S+)");
            string zone = m.Success ? m.Groups[2].Value : "";
            double live = m.Success ? double.Parse(m.Groups[1].Value, ci) : double.NaN;
            string want = double.IsNaN(live) ? "?" : SwimDakZones.Names[relay.LegDakZones[leg].ZoneOf(live)];
            bool same = zone == want;
            text.AppendLine(string.Format(ci, "dial before {0}: {1} · leg {2} · {3}", blk.To, dial, leg + 1, same ? "ok" : "WRONG, want " + want));
            if (!same)
                errors.AppendLine(string.Format(ci, "relay dial: before the wall of {0} «{1}», the zone of leg {2} is {3}", blk.To, dial, leg + 1, want));
        }

        // The walls of the exchanges are exchanges, not turns: the board of the wall («αλλαγή»), the phase just after the touch («ΑΛΛΑΓΗ»,
        // never «ΣΤΡΟΦΗ»); the turns inside a leg stay turns.
        foreach (SwimRow wallRow in c.Rows.Where(r => r.T.HasValue && r.D < relay.Distance && r.D % relay.Pool == 0))
        {
            bool exchange = SwimRelay.ExchangeAt(relay, wallRow.D) > 0;
            if (reel.IsExchangeWall(wallRow.D) != exchange)
                errors.AppendLine(string.Format(ci, "relay walls: the wall of {0} told {1}", wallRow.D, exchange ? "a turn" : "an exchange"));
            SwimReelBadge badge = reel.Badges.FirstOrDefault(x => Math.Abs(x.Time - wallRow.OnVideo) < 0.02 || x.Title == wallRow.D.ToString(ci) + " M");
            string phase = reel.PhaseAt(wallRow.T.Value + 0.05);
            // (2.48.0) In the language of the pass (the English pass: «exchange», «turn»).
            string wantDetail = SwimLang.T(exchange ? "αλλαγή" : "στροφή");
            bool okDetail = badge != null && badge.Detail == wantDetail;
            bool okPhase = exchange ? phase != "ΣΤΡΟΦΗ" : phase != "ΑΛΛΑΓΗ";
            text.AppendLine(string.Format(ci, "wall {0}: {1} · board «{2}» · phase «{3}» · {4}", wallRow.D, exchange ? "exchange" : "turn",
                badge != null ? badge.Detail : "-", phase, okDetail && okPhase ? "ok" : "WRONG"));
            if (!okDetail)
                errors.AppendLine(string.Format(ci, "relay walls: the board of {0} says «{1}», want «{2}»", wallRow.D, badge != null ? badge.Detail : "(none)", wantDetail));
            if (!okPhase)
                errors.AppendLine(string.Format(ci, "relay walls: the phase after the wall of {0} is «{1}»", wallRow.D, phase));
        }

        File.WriteAllText(Path.Combine(folder, "relaydock.txt"), text.ToString(), Encoding.UTF8);
    }

    /// <summary>A fictional final of the 100 m backstroke (eight swimmers, the format of the files of the finals).</summary>
    public static string FinalsJson()
    {
        StringBuilder b = new StringBuilder();
        b.Append("{\"format\":\"kinovea-swim-finals\",\"version\":1,\"source\":\"Δοκιμαστικός τελικός\",\"short\":\"ΔΟΚΙΜΗ\",\"pool\":50,\"finals\":[");
        b.Append("{\"gender\":\"M\",\"style\":\"bk\",\"distance\":100,\"swimmers\":[");
        string[] names = { "Alpha ONE", "Beta TWO", "Gamma THREE", "Delta FOUR", "Epsilon FIVE", "Zeta SIX", "Eta SEVEN", "Theta EIGHT" };
        for (int i = 0; i < names.Length; i++)
        {
            double k = 1 + 0.004 * i;
            double t15 = 5.9 + 0.04 * i, t25 = 11.2 * k, t45 = 22.0 * k, t50 = 24.9 * k, t65 = 32.0 * k, t75 = 37.4 * k, t95 = 49.1 * k, t100 = 52.0 * k;
            if (i > 0)
                b.Append(",");
            b.Append(string.Format(ci,
                "{{\"rank\":{0},\"name\":\"{1}\",\"final\":{2:0.00},\"checkpoints\":{{\"15\":{3:0.00},\"25\":{4:0.00},\"45\":{5:0.00},\"50\":{6:0.00},\"65\":{7:0.00},\"75\":{8:0.00},\"95\":{9:0.00},\"100\":{2:0.00}}}," +
                "\"blockTime\":{10:0.00},\"start15\":{3:0.00},\"startBreakoutTime\":{11:0.00},\"startBreakoutDist\":{12:0.00},\"finishIn5\":{13:0.00}," +
                "\"turns\":[{{\"wall\":50,\"in5\":{14:0.00},\"out15\":{15:0.00},\"breakoutTime\":{16:0.00},\"breakoutDist\":{17:0.00}}}]," +
                "\"strokes\":{{\"50\":{18},\"100\":{19}}},\"rate\":{{\"25\":{20:0.0},\"50\":{20:0.0},\"75\":{21:0.0},\"100\":{21:0.0}}},\"cycle\":{{\"25\":{22:0.00},\"50\":{22:0.00},\"75\":{23:0.00},\"100\":{23:0.00}}}}}",
                i + 1, names[i], t100, t15, t25, t45, t50, t65, t75, t95,
                0.52 + 0.02 * (i % 3), 5.0 + 0.05 * i, 14.5 - 0.1 * i, t100 - t95, t50 - t45, t65 - t50, 5.6 + 0.1 * (i % 4), 12.8 - 0.15 * i,
                28 + i % 3, 33 + i % 3, 46.0 + 0.5 * i, 47.0 + 0.4 * i, 2.40 - 0.02 * i, 2.30 - 0.02 * i));
        }

        b.Append("]}]}");
        return b.ToString();
    }

    /// <summary>The finals: the fictional final read, the comparison of the fictional race with it, the board of a checkpoint.</summary>
    public static string FinalsCheck()
    {
        StringBuilder b = new StringBuilder();
        string error;
        SwimFinals finals = SwimFinals.Parse(FinalsJson(), out error);
        if (finals == null)
            return "finals: not read: " + error + "\n";

        SwimRace race = Backstroke100();
        SwimFinal final = finals.For(race);
        b.AppendLine(string.Format(ci, "finals: {0} finals, {1} swimmers; for the race: {2}", finals.Finals.Count, finals.SwimmerCount, final != null ? final.Label : "none"));
        if (final == null)
            return b.ToString();

        race.Reference = SwimFinals.Reference(final, final.Swimmers[0]);
        SwimComputed computed = SwimCalculator.Compute(race, Timing(), 0.5);
        foreach (SwimFinalsMetric m in SwimFinalsCompare.Metrics(race, computed, final))
            b.AppendLine(string.Format(ci, "  {0} · {1}: athlete {2} rank {3}/{4} best {5} mean {6}", m.Group, m.Label, m.Format(m.Athlete), m.Rank, m.Count + 1, m.Format(m.Best), m.Format(m.Mean)));
        foreach (SwimFinalsBoardRow row in SwimFinalsCompare.Board(final, 50, 25.62, "ΔΟΚΙΜΑΣΤΙΚΟΣ"))
            b.AppendLine(string.Format(ci, "  board 50: {0}. {1} {2:0.00} +{3:0.00}{4}", row.Place, row.Name, row.Time, row.Behind, row.IsAthlete ? " (athlete)" : ""));
        b.AppendLine("  deltas: " + string.Join(" ", computed.Rows.Where(r => r.Delta.HasValue).Select(r => r.D + ":" + r.Delta.Value.ToString("+0.00;-0.00", ci)).ToArray()));
        return b.ToString();
    }

    /// <summary>The graphics of the comparisons with the fictional final: board, Δ on the video and on the panel, the page of the final.</summary>
    private static void RenderFinals(string folder, List<string> names)
    {
        string error;
        SwimFinals finals = SwimFinals.Parse(FinalsJson(), out error);
        if (finals == null)
            throw new InvalidOperationException(error);
        SwimRace race = Backstroke100();
        SwimFinal final = finals.For(race);
        if (final == null)
            throw new InvalidOperationException("no final for the race");
        race.Reference = SwimFinals.Reference(final, final.Swimmers[0]);
        SwimComputed computed = SwimCalculator.Compute(race, Timing(), 0.5);
        List<SwimDeltaPoint> deltas = computed.Rows.Where(r => r.Delta.HasValue).Select(r => new SwimDeltaPoint { D = r.D, Delta = r.Delta.Value }).ToList();

        // The board of the 50 m and the Δ on the video.
        using (Bitmap image = new Bitmap(960, 540, PixelFormat.Format24bppRgb))
        using (Graphics g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (LinearGradientBrush water = new LinearGradientBrush(new Rectangle(0, 0, 960, 540), Color.FromArgb(60, 140, 180), Color.FromArgb(18, 70, 110), LinearGradientMode.Vertical))
                g.FillRectangle(water, 0, 0, 960, 540);
            List<SwimFinalsBoardRow> rows = SwimFinalsCompare.Board(final, 50, 25.62, "ΔΟΚΙΜΑΣΤΙΚΟΣ");
            int width = 260;
            float scale = width / 260f;
            SwimFinalsPainter.PaintBoard(g, new Rectangle(10, 10, width, SwimFinalsPainter.BoardHeight(rows.Count, scale)), "50 M · ΔΟΚΙΜΗ", "Τελικός 100μ. ύπτιο Ανδρών", rows, scale);
            SwimFinalsPainter.PaintDelta(g, new Rectangle(600, 10, 350, 105), deltas, 100, 50, race.Reference.Name, true, 1f);
            SwimFinalsPainter.PaintDelta(g, new Rectangle(600, 130, 350, 105), deltas.Where(d => d.D <= 50).ToList(), 100, 50, race.Reference.Name, true, 1f);
            SaveJpeg(image, Path.Combine(folder, "finals-board.jpg"), 70);
        }

        names.Add("finals-board");

        // The Δ of the panel.
        using (Bitmap image = new Bitmap(640, 118, PixelFormat.Format24bppRgb))
        using (Graphics g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            SwimFinalsPainter.PaintDelta(g, new Rectangle(0, 0, 640, 118), deltas, 100, 50, race.Reference.Name, false, 1.25f);
            SaveJpeg(image, Path.Combine(folder, "finals-delta-panel.jpg"), 75);
        }

        names.Add("finals-delta-panel");

        // The page of the final.
        List<SwimFinalsMetric> metrics = SwimFinalsCompare.Metrics(race, computed, final);
        int height = Math.Min(1400, SwimFinalsPainter.MetricsHeight(metrics));
        using (Bitmap image = new Bitmap(720, height, PixelFormat.Format24bppRgb))
        using (Graphics g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            SwimFinalsPainter.PaintMetrics(g, new Rectangle(0, 0, 720, height), metrics, final.Label, race.Athlete);
            SaveJpeg(image, Path.Combine(folder, "finals-metrics.jpg"), 70);
        }

        names.Add("finals-metrics");
    }

    private static void RenderProposal(string folder, List<string> names)
    {
        SwimSkeleton skeleton = StartSkeleton();
        string name = "proposal-0.9";
        using (Bitmap image = new Bitmap(960, 540, PixelFormat.Format24bppRgb))
        using (Graphics g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float sx = 960f / ReferenceWidth, sy = 540f / ReferenceHeight;
            using (LinearGradientBrush water = new LinearGradientBrush(new Rectangle(0, 0, 960, 540), Color.FromArgb(150, 190, 215), Color.FromArgb(18, 92, 140), LinearGradientMode.Vertical))
                g.FillRectangle(water, 0, 0, 960, 540);
            using (SolidBrush block = new SolidBrush(Color.FromArgb(235, 235, 240)))
                g.FillRectangle(block, 900 * sx, 600 * sy, 260 * sx, 40 * sy);
            SwimSkeletonPainter.Paint(g, skeleton, Ts(0.9), p => new PointF(p.X * sx, p.Y * sy), 1f, true);
            SwimProposal proposal = new SwimProposal { Type = SwimMarkType.FeetOff, Kind = SwimEventDetector.StartFeet, Confidence = 0.82 };
            SwimAnalysisManager.PaintProposalPrompt(g, "✨ 4/5  " + SwimAnalysisManager.ProposalLabel(proposal), "+2 καρέ από την πρόταση",
                "Enter σωστό · ← → καρέ · Delete λάθος · Esc τέλος", false, new Size(960, 540));
            SaveJpeg(image, Path.Combine(folder, name + ".jpg"), 65);
        }

        names.Add(name);
    }

    /// <summary>Fictional skeleton under the water to the right: dolphin kicks at 2.2 Hz from 0.2 s, first stroke and up to the surface at 2.2 s.</summary>
    private static List<int> Glide(double fps, double seconds, double strokeAt)
    {
        double L = 200, speed = 260, f = 2.2;
        List<int> d = new List<int>();
        for (int i = 0; i < (int)(seconds * fps); i++)
        {
            double t = i / fps;
            double x = 300 + speed * t;
            double depth = t < strokeAt ? 420 : Math.Max(300, 420 - (t - strokeAt) * 450);
            double kick = t < strokeAt + 0.1 ? 1 : 0.2;
            double pull = t < strokeAt ? 0 : Math.Min(1, (t - strokeAt) / 0.35);
            double ankle = depth + 6 + 0.2 * L * Math.Sin(2 * Math.PI * f * (t - 0.2) - 0.6) * kick;
            double[] p =
            {
                x + 0.15 * L, depth - 5, x, depth, x - 3, depth + 2,
                x + 0.3 * L - pull * 0.35 * L, depth - 4 + pull * 0.2 * L, x + 0.3 * L, depth - 3,
                x + 0.55 * L - pull * 0.75 * L, depth - 6 + pull * 0.3 * L, x + 0.55 * L, depth - 5,
                x - 0.45 * L, depth + 6, x - 0.45 * L - 3, depth + 8,
                x - 0.75 * L, depth + 6, x - 0.75 * L - 2, depth + 8,
                x - L, ankle, x - L - 2, ankle + 2,
                x - L - 8, ankle - 6, x - L - 10, ankle - 4,
                x - L - 25, ankle + 10, x - L - 27, ankle + 12
            };
            for (int j = 0; j < SwimJoints.Count; j++)
            {
                d.Add((int)Math.Round(p[2 * j] + 1.5 * Math.Sin(i * 1.3 + j)));
                d.Add((int)Math.Round(p[2 * j + 1] + 1.5 * Math.Cos(i * 1.7 + j)));
                d.Add(90);
            }
        }

        return d;
    }

    /// <summary>
    /// The proposals of fictional readings (dolphin kicks and breakout under the water) and the learning from fictional answers
    /// (in a temporary file, not the settings of the program).
    /// </summary>
    public static string ProposalsCheck()
    {
        StringBuilder b = new StringBuilder();
        double fps = 60;
        List<int> glide = Glide(fps, 3.0, 2.2);
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        List<SwimDetection> found = SwimEventDetector.Detect(SwimPoseSeries.FromData(glide, fps), null, new SwimDetectorContext { Style = "fly" });
        b.AppendLine("proposals of a fictional glide (kicks expected near 0.36 0.81 1.27 1.72 2.18 s, breakout near 2.45 s), " + watch.ElapsedMilliseconds + " ms:");
        string path = Path.Combine(Path.GetTempPath(), "swim-learning-preview.json");
        if (File.Exists(path))
            File.Delete(path);
        SwimLearning learning = SwimLearning.Load(path);
        foreach (SwimDetection d in found)
        {
            double confidence;
            double sample = SwimProposalMath.Combine(d, learning, "preview", fps, out confidence);
            b.AppendLine(string.Format(ci, "  {0}{1} {2:0.000} s ({3:0}%)", d.Kind, d.Index > 0 ? " " + d.Index : "", sample / fps, 100 * confidence));
        }

        // Three answers 2 frames after the kicks: the next proposals move.
        for (int i = 0; i < 3; i++)
        {
            SwimLearningRecord r = new SwimLearningRecord { Date = DateTime.Now, Kind = SwimEventDetector.UnderKick, Video = "preview", Right = true, Error = 2 / fps };
            r.Cues["feet"] = 2 / fps;
            learning.Add(r);
        }

        learning.Save();
        SwimLearning back = SwimLearning.Load(path);
        SwimDetection first = found.FirstOrDefault(d => d.Kind == SwimEventDetector.UnderKick);
        if (first != null)
        {
            double c0, c1;
            double before = SwimProposalMath.Combine(first, null, "preview", fps, out c0);
            double after = SwimProposalMath.Combine(first, back, "preview", fps, out c1);
            b.AppendLine(string.Format(ci, "learning: {0} answers saved and read back, first kick {1:0.000} s → {2:0.000} s after 3 answers of +2 frames",
                back.Records.Count, before / fps, after / fps));
        }

        File.Delete(path);
        return b.ToString();
    }

    /// <summary>
    /// (2.9.6) The text when breakouts of the auto pilot are taken away because the times put them past the most a breakout can be
    /// (SwimAnalysisManager.CheckPilotBreakouts, private: by reflection, on a manager made without its constructor and given a
    /// fictional 100 m race): it says only what did happen (the distance that went, the strokes that came back) and what waits
    /// (the proposal, or, where there is none, the breakout to put or measure). Fictional times: 15/25/35/45 m at
    /// 6.40/12.20/19.20/26.30 s, the 50 m at 31.00 s, 65/75/85/95 m at 39.00/44.60/51.60/58.60 s.
    /// </summary>
    /// <summary>
    /// (2.45.1) An event pressed again at another frame of its length moves there (SwimAnalysisManager.MoveSameEvent, private: by
    /// reflection on a manager made without its constructor, as PilotBreakoutsCheck). A fictional 100 m breaststroke (50 m pool, the 50 m
    /// wall at 31.00 s): the push-off of the turn at 32.20 s pressed again at 32.60 s, its breakout at 34.50 s again at 35.10 s, the
    /// release from the block at 0.70 s again at 0.66 s (each moves: one left, the turn time and the release from the new one), a push-off
    /// pressed far away in the same length (60.00 s) leaves the turn's; and a fictional 4x100 freestyle relay (walls every 25.50 s): the
    /// feet off the block of the exchange at the 100 m wall (51.00 s) at 51.20 s pressed again at 50.80 s, before the touch (−0.20 s,
    /// the exchange's), while the push-off of the 50 m turn stays.
    /// </summary>
    public static string MoveSameEventCheck(StringBuilder errors)
    {
        CultureInfo ci = CultureInfo.InvariantCulture;
        StringBuilder b = new StringBuilder();
        b.AppendLine("an event pressed again at another frame of its length moves there (fictional races):");

        SwimRace race = new SwimRace();
        race.Athlete = "ΔΟΚΙΜΑΣΤΙΚΟΣ ΑΘΛΗΤΗΣ";
        race.Style = "br";
        race.Distance = 100;
        race.Pool = 50;
        race.Checkpoints = new List<int> { 15, 25, 35, 45, 50, 65, 75, 85, 95, 100 };
        race.StartTimestamp = Ts(0);
        Splits(race, new int[] { 15, 25, 35, 45, 50, 65, 75, 85, 95, 100 }, new double[] { 6.40, 12.20, 19.20, 26.30, 31.00, 39.00, 44.60, 51.60, 58.60, 65.00 });
        Add(race, SwimMarkType.FeetOff, 0.70, 0);
        Add(race, SwimMarkType.FeetOff, 32.20, 0);
        Add(race, SwimMarkType.Breakout, 34.50, 0);

        Func<SwimMarkType, double, string> press = MoveOn(race);
        Func<int, SwimTurnComputed> turn = wall => SwimCalculator.Compute(race, Timing(), 0.5).Turns.FirstOrDefault(t => t.Wall == wall);
        Func<SwimMarkType, string> times = type => string.Join(" ", race.Marks.Where(m => m.Type == type).OrderBy(m => m.Timestamp)
            .Select(m => ((m.Timestamp - Origin) / (double)PerFrame / Fps).ToString("0.00", ci)).ToArray());

        string text = press(SwimMarkType.FeetOff, 32.60);
        SwimTurnComputed t50 = turn(50);
        string got = string.Format(ci, "push-off of the 50 m turn again at 32.60: feet off {0} · turn time {1}{2}", times(SwimMarkType.FeetOff),
            t50 != null && t50.TurnTime.HasValue ? t50.TurnTime.Value.ToString("0.00", ci) : "-", text);
        b.AppendLine("  " + got);
        if (times(SwimMarkType.FeetOff) != "0.70 32.60" || t50 == null || !t50.TurnTime.HasValue || Math.Abs(t50.TurnTime.Value - 1.60) > 0.005)
            errors.AppendLine("move: " + got);

        text = press(SwimMarkType.Breakout, 35.10);
        t50 = turn(50);
        got = string.Format(ci, "breakout of the 50 m turn again at 35.10: breakouts {0} · underwater {1}{2}", times(SwimMarkType.Breakout),
            t50 != null && t50.UnderwaterTime.HasValue ? t50.UnderwaterTime.Value.ToString("0.00", ci) : "-", text);
        b.AppendLine("  " + got);
        if (times(SwimMarkType.Breakout) != "35.10" || t50 == null || !t50.UnderwaterTime.HasValue || Math.Abs(t50.UnderwaterTime.Value - 2.50) > 0.005)
            errors.AppendLine("move: " + got);

        text = press(SwimMarkType.FeetOff, 0.66);
        SwimComputed c = SwimCalculator.Compute(race, Timing(), 0.5);
        got = string.Format(ci, "release from the block again at 0.66: feet off {0} · release {1}{2}", times(SwimMarkType.FeetOff),
            c.BlockTime.HasValue ? c.BlockTime.Value.ToString("0.00", ci) : "-", text);
        b.AppendLine("  " + got);
        if (times(SwimMarkType.FeetOff) != "0.66 32.60" || !c.BlockTime.HasValue || Math.Abs(c.BlockTime.Value - 0.66) > 0.005)
            errors.AppendLine("move: " + got);

        text = press(SwimMarkType.FeetOff, 60.00);
        got = string.Format(ci, "a feet off far away in the same length (60.00): feet off {0}{1}", times(SwimMarkType.FeetOff), text.Length > 0 ? text : " (nothing moved)");
        b.AppendLine("  " + got);
        if (times(SwimMarkType.FeetOff) != "0.66 32.60 60.00")
            errors.AppendLine("move: " + got);

        SwimRace relay = new SwimRace();
        relay.Athlete = "ΔΟΚΙΜΑΣΤΙΚΗ ΟΜΑΔΑ";
        relay.Style = "fs";
        relay.Relay = true;
        relay.Distance = 400;
        relay.Pool = 50;
        relay.Checkpoints = new List<int> { 50, 100, 150, 200, 250, 300, 350, 400 };
        relay.StartTimestamp = Ts(0);
        Splits(relay, new int[] { 50, 100, 150, 200, 250, 300, 350, 400 }, new double[] { 25.50, 51.00, 76.50, 102.00, 127.50, 153.00, 178.50, 204.00 });
        Add(relay, SwimMarkType.FeetOff, 26.40, 0);
        Add(relay, SwimMarkType.FeetOff, 51.20, 0);
        press = MoveOn(relay);
        times = type => string.Join(" ", relay.Marks.Where(m => m.Type == type).OrderBy(m => m.Timestamp)
            .Select(m => ((m.Timestamp - Origin) / (double)PerFrame / Fps).ToString("0.00", ci)).ToArray());
        text = press(SwimMarkType.FeetOff, 50.80);
        SwimTurnComputed x100 = SwimCalculator.Compute(relay, Timing(), 0.5).Turns.FirstOrDefault(t => t.Wall == 100);
        got = string.Format(ci, "relay: feet off the block of the exchange at 100 m again at 50.80: feet off {0} · exchange {1}{2}", times(SwimMarkType.FeetOff),
            x100 != null && x100.TurnTime.HasValue ? x100.TurnTime.Value.ToString("0.00", ci) : "-", text);
        b.AppendLine("  " + got);
        if (times(SwimMarkType.FeetOff) != "26.40 50.80" || x100 == null || !x100.TurnTime.HasValue || Math.Abs(x100.TurnTime.Value + 0.20) > 0.005)
            errors.AppendLine("move: " + got);
        return b.ToString();
    }

    /// <summary>
    /// The analyst's press of an event at a time of a race (MoveSameEventCheck): the mark added as AddMark adds it, then
    /// MoveSameEvent of a manager made without its constructor; its text for the status.
    /// </summary>
    private static Func<SwimMarkType, double, string> MoveOn(SwimRace race)
    {
        Type type = typeof(SwimAnalysisManager);
        System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        object manager = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
        type.GetField("currentRace", flags).SetValue(manager, race);
        type.GetField("currentTiming", flags).SetValue(manager, Timing());
        type.GetField("undoStack", flags).SetValue(manager, new List<string>());
        type.GetField("replacedBy", flags).SetValue(manager, new Dictionary<string, List<SwimMark>>());
        System.Reflection.FieldInfo computed = type.GetField("<Computed>k__BackingField", flags);
        System.Reflection.MethodInfo move = type.GetMethod("MoveSameEvent", flags);
        return (markType, seconds) =>
        {
            computed.SetValue(manager, SwimCalculator.Compute(race, Timing(), 0.5));
            SwimMark mark = new SwimMark();
            mark.Type = markType;
            mark.Timestamp = Ts(seconds);
            race.Marks.Add(mark);
            return (string)move.Invoke(manager, new object[] { mark });
        };
    }

    public static string PilotBreakoutsCheck()
    {
        StringBuilder b = new StringBuilder();
        b.AppendLine("pilot breakouts against the times (fictional 100 m races):");
        b.Append(GoneCase("br, start 11.6 s, 23.9 written, 3 strokes removed, proposal", "br", 11.6, 23.9, 3, true, 0, false, false));
        b.Append(GoneCase("br, start 11.6 s, 23.9 written, no strokes, no proposal", "br", 11.6, 23.9, 0, false, 0, false, false));
        b.Append(GoneCase("br, start 11.6 s, nothing written, 1 stroke removed, proposal", "br", 11.6, 0, 1, true, 0, false, false));
        b.Append(GoneCase("fs, start 6.0 s (plausible: stays)", "fs", 6.0, 14.5, 2, true, 0, false, false));
        b.Append(GoneCase("fs, start 11.9 s, 2 strokes removed, no proposal", "fs", 11.9, 0, 2, false, 0, false, false));
        b.Append(GoneCase("br, start 11.6 s with proposal + 50 m wall 44.4 s without", "br", 11.6, 23.9, 2, true, 44.4, false, false));
        b.Append(GoneCase("br, start 11.6 s with proposal + 50 m wall 44.4 s with", "br", 11.6, 0, 0, true, 44.4, true, false));
        b.Append(GoneCase("English: br, start 11.6 s, 23.9 written, 3 strokes removed, no proposal", "br", 11.6, 23.9, 3, false, 0, false, true));
        return b.ToString();
    }

    /// <summary>
    /// (2.9.7) The checkpoints of a length named and checked by the official time of its wall (SwimSplitDetector: OfficialShare,
    /// FitsOfficial, AddOfficialPace, and the private AssignOfficial by reflection). Fictional breaststroke length after the dive with
    /// its wall at 32.00 s (50 frames a second): a reading that starts late and sees one mark, a reading that sees three, the marks of
    /// another swimmer 2.5 s ahead (none fits), a mark of the 25 m alone and the ones missing put where the official times put them.
    /// </summary>
    public static string OfficialLapCheck()
    {
        StringBuilder b = new StringBuilder();
        const double fps = 50;
        SwimOfficialLap lap = new SwimOfficialLap { Start = 0, End = 32.00 * fps, Style = "br", Kind = "dive" };
        b.AppendLine("official times of the walls (fictional 50 m of breaststroke from the dive, wall 32.00 s):");
        b.AppendLine("  usable: " + SwimSplitDetector.OfficialUsable(lap, 50, fps) + " (25 m pool: " + SwimSplitDetector.OfficialUsable(lap, 25, fps) +
            ", length 12 s: " + SwimSplitDetector.OfficialUsable(new SwimOfficialLap { Start = 0, End = 12 * fps, Style = "br", Kind = "dive" }, 50, fps) +
            ", no style: " + SwimSplitDetector.OfficialUsable(new SwimOfficialLap { Start = 0, End = 32 * fps, Kind = "dive" }, 50, fps) + ")");
        foreach (int d in new[] { 15, 25, 35, 45 })
        {
            double tolerance;
            double frame = SwimSplitDetector.OfficialFrame(lap, fps, d, out tolerance);
            b.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0} m where the official times put it: {1:0.00} s (within {2:0.00} s)", d, frame / fps, tolerance / fps));
        }

        System.Reflection.MethodInfo assign = typeof(SwimSplitDetector).GetMethod("AssignOfficial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        foreach (double[] marks in new[] { new[] { 14.60 }, new[] { 7.80, 14.60, 21.50 }, new[] { 5.30, 12.10, 19.00 }, new[] { 7.80, 9.90, 14.60 } })
        {
            List<double> times = marks.Select(t => t * fps).ToList();
            int[] named = (int[])assign.Invoke(null, new object[] { times, lap, fps, new[] { 15, 25, 35 } });
            b.AppendLine("  marks at " + string.Join(" / ", marks.Select(t => t.ToString("0.00", CultureInfo.InvariantCulture))) + " s -> " +
                string.Join(" / ", named.Select(n => n > 0 ? n + " m" : "none")));
        }

        b.AppendLine("  fits: 25 m at 14.60 s " + SwimSplitDetector.FitsOfficial(lap, fps, 25, 14.60 * fps) + ", 15 m at 14.60 s " +
            SwimSplitDetector.FitsOfficial(lap, fps, 15, 14.60 * fps) + ", 45 m at 27.90 s " + SwimSplitDetector.FitsOfficial(lap, fps, 45, 27.90 * fps));

        List<SwimSplitFound> found = new List<SwimSplitFound> { new SwimSplitFound { LapDistance = 25, Confidence = 0.85 } };
        found[0].Cues[SwimSplitDetector.CueFar] = 14.60 * fps;
        int added = SwimSplitDetector.AddOfficialPace(found, lap, fps, 50, (int)(33 * fps));
        b.AppendLine("  the 25 m alone found, " + added + " added: " + string.Join(", ", found.Select(f => string.Format(CultureInfo.InvariantCulture, "{0} m {1:0.00} s ({2})",
            f.LapDistance, f.Cues.Values.First() / fps, string.Join("+", f.Cues.Keys)))));
        List<SwimSplitFound> early = new List<SwimSplitFound>();
        int addedEarly = SwimSplitDetector.AddOfficialPace(early, lap, fps, 50, (int)(20 * fps));
        b.AppendLine("  nothing found, frames read to 20 s: " + addedEarly + " added (" + string.Join(", ", early.Select(f => f.LapDistance + " m")) + ")");
        return b.ToString();
    }

    /// <summary>
    /// (2.9.7) The shared learning in memory (SwimLearning.Merge, Forget, Reset, StableId; no file): each answer once, of one event the
    /// latest, an answer taken away in one Kinovea taken away in the other, nothing from before a reset. Fictional answers.
    /// </summary>
    public static string LearningMergeCheck()
    {
        StringBuilder b = new StringBuilder();
        b.AppendLine("shared learning (fictional answers):");
        DateTime t0 = new DateTime(2026, 10, 26, 20, 0, 0, DateTimeKind.Local);
        Func<string, string, int, double, SwimLearningRecord> answer = (id, key, minute, error) => new SwimLearningRecord
        {
            Id = id, Origin = "other", Date = t0.AddMinutes(minute), Kind = "race.split", Video = "a1b2c3d4e5", Right = true, Error = error, Key = key, Confidence = 0.85
        };

        SwimLearning.Here = "here";
        SwimLearning a = new SwimLearning();
        SwimLearningRecord own1 = answer(null, "v|r|race.split|15", 1, 0.10);
        own1.Origin = null;
        a.Add(own1);
        SwimLearningRecord own2 = answer(null, "v|r|race.split|25", 2, 0.20);
        own2.Origin = null;
        a.Add(own2);
        b.AppendLine("  own answers: " + a.Records.Count + ", ids " + (a.Records.All(r => !string.IsNullOrEmpty(r.Id)) ? "set" : "missing") +
            ", origin " + string.Join("/", a.Records.Select(r => r.Origin)));

        int merged = a.Merge(new[]
        {
            new SwimLearningRecord { Id = own1.Id, Origin = "here", Date = own1.Date, Kind = own1.Kind, Key = own1.Key, Error = own1.Error, Right = true },
            answer("x3", "v|r|race.split|35", 0, 0.30),
            answer("x4", "v|r|race.split|25", 5, 0.25),
            answer("x5", "v|r|race.split|15", 0, 0.99),
        });
        b.AppendLine("  merge of 4 (one already here, one new, one later of the same event, one older of an event): " + merged + " in -> " +
            string.Join(", ", a.Records.Select(r => r.Key.Substring(r.Key.LastIndexOf('|') + 1) + " " + r.Error.ToString("0.00", CultureInfo.InvariantCulture))));

        a.Forget("v|r|race.split|35");
        SwimLearningForget forgot = a.Forgotten.LastOrDefault();
        b.AppendLine("  forget 35 here: " + a.Records.Count + " answers, " + a.Forgotten.Count + " to send (shared " + (forgot != null && forgot.Shared) + ")");

        SwimLearning other = new SwimLearning();
        other.Merge(new[] { answer("x3", "v|r|race.split|35", 0, 0.30) });
        int gone = other.Merge(new[] { new SwimLearningRecord { Id = forgot.Id, Origin = "here", Date = forgot.Date, Kind = SwimLearning.ForgetKind, Key = forgot.Key } });
        int back = other.Merge(new[] { answer("x3b", "v|r|race.split|35", -1, 0.31) });
        b.AppendLine("  the other Kinovea: the forget took away " + gone + ", an older answer of that event afterwards: " + back + " in (" + other.Records.Count + " answers)");

        SwimLearning reset = new SwimLearning();
        reset.Reset();
        int beforeReset = reset.Merge(new[] { answer("old", "v|r|race.split|45", -60, 0.4) });
        int afterReset = reset.Merge(new[] { new SwimLearningRecord { Id = "new", Origin = "other", Date = DateTime.Now.AddMinutes(1), Kind = "race.split", Right = true, Error = 0.1 } });
        b.AppendLine("  after a reset: an answer from before " + beforeReset + " in, from after " + afterReset + " in");

        SwimLearningRecord s1 = answer(null, "k", 3, 0.123), s2 = answer(null, "k", 3, 0.123), s3 = answer(null, "k", 3, 0.124);
        b.AppendLine("  ids of answers older than 2.9.7: same answer " + (SwimLearning.StableId(s1) == SwimLearning.StableId(s2)) +
            ", another error " + (SwimLearning.StableId(s1) == SwimLearning.StableId(s3)) + ", length " + SwimLearning.StableId(s1).Length);
        return b.ToString();
    }

    private static string GoneCase(string label, string style, double start, double underwater, int removed, bool proposal,
        double wall50, bool proposal50, bool english)
    {
        SwimRace race = new SwimRace();
        race.Athlete = "ΔΟΚΙΜΑΣΤΙΚΟΣ ΑΘΛΗΤΗΣ";
        race.Style = style;
        race.Distance = 100;
        race.Pool = 50;
        race.Checkpoints = new List<int> { 15, 25, 35, 45, 50, 65, 75, 85, 95, 100 };
        race.StartTimestamp = Ts(0);
        Splits(race, new int[] { 15, 25, 35, 45, 50, 65, 75, 85, 95 }, new double[] { 6.40, 12.20, 19.20, 26.30, 31.00, 39.00, 44.60, 51.60, 58.60 });
        PilotBreakout(race, 0, start, underwater, removed, proposal, "b0");
        if (wall50 > 0)
            PilotBreakout(race, 50, wall50, 0, 0, proposal50, "b50");

        Type type = typeof(SwimAnalysisManager);
        System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        object manager = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
        type.GetField("currentRace", flags).SetValue(manager, race);
        type.GetField("currentTiming", flags).SetValue(manager, Timing());
        type.GetField("undoStack", flags).SetValue(manager, new List<string>());
        type.GetField("replacedBy", flags).SetValue(manager, new Dictionary<string, List<SwimMark>>());

        int strokes = race.Marks.Count(m => m.Type == SwimMarkType.Stroke);
        bool was = SwimLang.English;
        string text;
        try
        {
            SwimLang.English = english;
            text = (string)type.GetMethod("CheckPilotBreakouts", flags).Invoke(manager, null);
        }
        finally
        {
            SwimLang.English = was;
        }

        StringBuilder b = new StringBuilder();
        b.AppendLine("- " + label + ":");
        b.AppendLine("  " + (string.IsNullOrEmpty(text) ? "(nothing)" : text));
        b.AppendLine(string.Format(ci, "  strokes {0} -> {1}, pilot breakouts left {2}, underwater after the start {3}, proposals waiting {4} of {5}",
            strokes, race.Marks.Count(m => m.Type == SwimMarkType.Stroke), race.Marks.Count(m => m.Type == SwimMarkType.Breakout && m.Pilot != null),
            race.UnderwaterDist.HasValue ? race.UnderwaterDist.Value.ToString("0.0", ci) : "-", race.Proposals.Count(p => !p.Pilot), race.Proposals.Count));
        return b.ToString();
    }

    /// <summary>A breakout of the auto pilot after 'wall' at 'seconds', as the pilot leaves it: its record of what it changed.</summary>
    private static void PilotBreakout(SwimRace race, int wall, double seconds, double underwater, int removed, bool proposal, string batch)
    {
        SwimMark mark = new SwimMark();
        mark.Type = SwimMarkType.Breakout;
        mark.Timestamp = Ts(seconds);
        mark.Pilot = new SwimPilotMark();
        mark.Pilot.Wall = wall;
        if (underwater > 0)
        {
            mark.Pilot.Underwater = underwater;
            if (wall == 0)
                race.UnderwaterDist = underwater;
        }

        if (removed > 0)
        {
            // The automatic strokes of the reading before the breakout that the pilot removed, and one of the same reading after it.
            mark.Pilot.Strokes = new List<SwimMark>();
            for (int i = 0; i < removed; i++)
            {
                SwimMark stroke = new SwimMark();
                stroke.Type = SwimMarkType.Stroke;
                stroke.Timestamp = Ts(seconds - 4.0 + 1.1 * i);
                stroke.Batch = batch;
                mark.Pilot.Strokes.Add(stroke);
            }

            SwimMark after = new SwimMark();
            after.Type = SwimMarkType.Stroke;
            after.Timestamp = Ts(seconds + 1.0);
            after.Batch = batch;
            race.Marks.Add(after);
        }

        race.Marks.Add(mark);
        if (proposal)
        {
            SwimProposal p = new SwimProposal();
            p.Kind = SwimAnalysisManager.KindRaceBreakout;
            p.Index = wall;
            p.Timestamp = mark.Timestamp;
            p.Pilot = true;
            p.PilotMark = mark.Id;
            race.Proposals.Add(p);
        }
    }

    /// <summary>
    /// The start light detector on a fictional video (480×270, 50 frames/s): a still image with glints on the water, three lights
    /// at the blocks that flash at 6.00 s (frame 300), then the camera follows the race (pan); and the same video without the lights.
    /// </summary>
    public static string StartLightCheck()
    {
        StringBuilder b = new StringBuilder();
        int w = 480, h = 270, n = 640, wide = w + 2400;
        double fps = 50;
        byte[] scene = new byte[wide * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < wide; x++)
            {
                double value = y < h / 2 ? 90 + 35 * Math.Sin(x / 11.0) + 25 * Math.Cos(y / 7.0) : 120 + 20 * Math.Sin(x / 5.0 + y / 9.0);
                scene[y * wide + x] = (byte)Math.Max(0, Math.Min(255, value));
            }
        }

        int[] lightX = { 100, 240, 380 };
        double[] pulse = { 230, 215, 190, 150, 110, 80 };
        for (int withLights = 1; withLights >= 0; withLights--)
        {
            Random random = new Random(7);
            SwimStartLight detector = new SwimStartLight(w, h, fps);
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            for (int f = 0; f < n; f++)
            {
                int shift = f < 330 ? 0 : (f - 330) * 6;
                byte[] v = new byte[w * h];
                for (int y = 0; y < h; y++)
                    Buffer.BlockCopy(scene, y * wide + shift, v, y * w, w);

                // Glints on the water (lower half): small bright dots at random places in every frame.
                for (int k = 0; k < 120; k++)
                {
                    int gx = random.Next(w - 2), gy = h / 2 + random.Next(h / 2 - 2);
                    for (int dy = 0; dy < 2; dy++)
                        for (int dx = 0; dx < 2; dx++)
                            v[(gy + dy) * w + gx + dx] = 225;
                }

                // The start lights at the blocks: off (dark), a flash at frame 300 that fades.
                if (withLights == 1)
                {
                    foreach (int lx in lightX)
                    {
                        int x0 = lx - shift;
                        int k = f - 300;
                        byte level = (byte)(k >= 0 && k < pulse.Length ? pulse[k] : 55);
                        for (int dy = 0; dy < 4; dy++)
                        {
                            for (int dx = 0; dx < 4; dx++)
                            {
                                int x = x0 + dx;
                                if (x >= 0 && x < w)
                                    v[(60 + dy) * w + x] = level;
                            }
                        }
                    }
                }

                detector.Add(v);
            }

            List<SwimStartCandidate> found = detector.Find();
            string what = withLights == 1 ? "with three start lights flashing at 6.00 s (frame 300)" : "without lights";
            if (found.Count == 0)
            {
                b.AppendLine(string.Format(ci, "start light, fictional video {0}: no start found, {1} frames in {2} ms", what, n, watch.ElapsedMilliseconds));
                continue;
            }

            SwimStartCandidate c = found[0];
            b.AppendLine(string.Format(ci, "start light, fictional video {0}: start at frame {1} ({2:0.00} s), {3} lights, flash {4:0}, follow {5:0.00} s, confidence {6:0.00}; {7} frames in {8} ms",
                what, c.Frame, c.Frame / fps, c.Lights, c.Flash, c.Follow / fps, SwimStartLight.Confidence(found), n, watch.ElapsedMilliseconds));
        }

        return b.ToString();
    }

    /// <summary>The pose models of the program: files, reading, one detection and one skeleton on a drawn image, times.</summary>
    public static string PoseCheck()
    {
        StringBuilder b = new StringBuilder();
        b.AppendLine("models folder " + SwimPoseNet.ModelFolder + " available " + SwimPoseNet.Available);
        if (!SwimPoseNet.Available)
            return b.ToString();

        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        using (SwimPoseNet net = new SwimPoseNet())
        {
            b.AppendLine("read in " + watch.ElapsedMilliseconds + " ms");
            using (OpenCvSharp.Mat image = new OpenCvSharp.Mat(1080, 1920, OpenCvSharp.MatType.CV_8UC3, new OpenCvSharp.Scalar(140, 110, 40)))
            {
                // A rough figure: head, body, arms and legs.
                OpenCvSharp.Scalar skin = new OpenCvSharp.Scalar(150, 180, 225);
                OpenCvSharp.Cv2.Circle(image, new OpenCvSharp.Point(960, 300), 45, skin, -1);
                OpenCvSharp.Cv2.Line(image, new OpenCvSharp.Point(960, 350), new OpenCvSharp.Point(960, 620), skin, 70);
                OpenCvSharp.Cv2.Line(image, new OpenCvSharp.Point(960, 400), new OpenCvSharp.Point(820, 560), skin, 28);
                OpenCvSharp.Cv2.Line(image, new OpenCvSharp.Point(960, 400), new OpenCvSharp.Point(1100, 560), skin, 28);
                OpenCvSharp.Cv2.Line(image, new OpenCvSharp.Point(940, 620), new OpenCvSharp.Point(900, 880), skin, 34);
                OpenCvSharp.Cv2.Line(image, new OpenCvSharp.Point(980, 620), new OpenCvSharp.Point(1020, 880), skin, 34);

                watch.Restart();
                List<SwimPersonCandidate> found = net.Detect(image, new Rectangle(560, 100, 800, 900), 0.1f);
                b.AppendLine("detector: " + found.Count + " candidates in " + watch.ElapsedMilliseconds + " ms" +
                    (found.Count > 0 ? string.Format(ci, ", best {0:0.00} at {1:0},{2:0}", found[0].Score, found[0].Hip.X, found[0].Hip.Y) : ""));

                watch.Restart();
                SwimPose pose = null;
                for (int i = 0; i < 5; i++)
                    pose = net.Landmarks(image, new PointF(960, 600), new PointF(960, 250), 0f);
                b.AppendLine("landmarks: 5 runs in " + watch.ElapsedMilliseconds + " ms" +
                    (pose != null ? string.Format(ci, ", confidence {0:0.000}, hip {1:0},{2:0}, nose {3:0},{4:0}", pose.Confidence, pose.Hip.X, pose.Hip.Y, pose.X[0], pose.Y[0]) : ", none"));

                // The person mask, kept on request and placed in a crop of the image (as for the image of a start).
                net.KeepMask = true;
                watch.Restart();
                pose = net.Landmarks(image, new PointF(960, 600), new PointF(960, 250), 0f);
                byte[] mask = SwimPoseNet.MaskInCrop(net.LastMask, net.LastTransform, new Rectangle(660, 150, 600, 800), 150, 200);
                int on = mask == null ? -1 : mask.Count(v => v != 0);
                b.AppendLine("mask: " + (net.LastMask == null ? "none" : net.LastMask.Length + " values") + ", in a 150 × 200 crop " + on + " pixels on the person, " +
                    watch.ElapsedMilliseconds + " ms");
                net.KeepMask = false;
            }
        }

        SwimSkeleton s = StartSkeleton();
        b.AppendLine("fictional skeleton: " + s.Count + " frames, found " + s.Found);
        return b.ToString();
    }

    /// <summary>
    /// The graphics of the race on the video (2.9.0, the HUD): the race board, the velocity chart, the Δ and the board of the final,
    /// drawn by the swim analysis of the program as on a screen of 1280 × 720 (the race of the panel set as for the report), the swimmer
    /// where his track is; once with a swimmer under the race board (the panels fade over him, he stays in front).
    /// </summary>
    private static void RenderOverlay(string folder, List<string> names, SwimRace race)
    {
        StringBuilder info = new StringBuilder();
        System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        System.Reflection.BindingFlags statics = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        Type type = typeof(SwimAnalysisManager);
        SwimAnalysisManager manager = SwimAnalysisManager.Instance;
        System.Reflection.MethodInfo draw = type.GetMethod("DrawRaceOverlay", flags);
        Type hud = type.Assembly.GetType("Kinovea.ScreenManager.SwimHud");
        System.Reflection.MethodInfo box = hud != null ? hud.GetMethod("SwimmerBox", statics) : null;
        if (draw == null || box == null)
        {
            File.AppendAllText(Path.Combine(folder, "overlay.txt"), "overlay: DrawRaceOverlay or SwimHud.SwimmerBox not found\n", Encoding.UTF8);
            return;
        }

        // (2.9.5) The last: after the touch (52.95 s) and the board of the final at it (5 s), the summary card of the race over the boards.
        string[] items = { "overlay-31.0", "overlay-31.0-under", "overlay-56.5-finish", "overlay-60.0-summary" };
        double[] times = { 31.0, 31.0, 56.5, 60.0 };
        foreach (int i in new[] { 0, 1, 2, 3 })
        {
            try
            {
                using (Bitmap image = new Bitmap(1280, 720, PixelFormat.Format24bppRgb))
                using (Graphics g = Graphics.FromImage(image))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    long ts = Ts(times[i]);
                    float sx = 1280f / ReferenceWidth, sy = 720f / ReferenceHeight;
                    DrawPool(g, 1280, 720, race, ts, sx, sy);
                    Func<PointF, PointF> toView = p => new PointF(p.X * sx, p.Y * sy);
                    RectangleF swimmer = (RectangleF)box.Invoke(null, new object[] { race, ts, toView });
                    if (i == 1)
                    {
                        // A swimmer under the race board (at the top on the right).
                        swimmer = new RectangleF(900, 70, 250, 80);
                        using (SolidBrush splash = new SolidBrush(Color.FromArgb(150, 240, 248, 255)))
                            g.FillEllipse(splash, 920, 85, 210, 50);
                        using (SolidBrush body = new SolidBrush(Color.FromArgb(230, 20, 26, 34)))
                            g.FillEllipse(body, 950, 100, 150, 18);
                        using (SolidBrush cap = new SolidBrush(Color.FromArgb(255, 240, 200, 20)))
                            g.FillEllipse(cap, 1080, 99, 20, 20);
                    }

                    draw.Invoke(manager, new object[] { g, ts, new Size(1280, 720), false, false, swimmer });
                    info.AppendLine(string.Format(ci, "{0}: swimmer {1:0},{2:0} {3:0}x{4:0}", items[i], swimmer.X, swimmer.Y, swimmer.Width, swimmer.Height));
                    SaveJpeg(image, Path.Combine(folder, items[i] + ".jpg"), 80);
                }

                names.Add(items[i]);
            }
            catch (Exception e)
            {
                info.AppendLine(items[i] + ": " + (e.InnerException ?? e));
            }
        }

        // The box of a proposal (cyan at the proposal, amber away from it or doubtful).
        try
        {
            using (Bitmap image = new Bitmap(960, 200, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(image))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (LinearGradientBrush water = new LinearGradientBrush(new Rectangle(0, 0, 960, 200), Color.FromArgb(28, 112, 158), Color.FromArgb(8, 52, 88), LinearGradientMode.Vertical))
                    g.FillRectangle(water, 0, 0, 960, 200);
                SwimAnalysisManager.PaintProposalPrompt(g, "✨ 2/9  Είσοδος στο νερό", "στο καρέ της πρότασης", "Enter σωστό · ← → καρέ · Delete λάθος · Esc τέλος", true, new Size(960, 90));
                GraphicsState state = g.Save();
                g.TranslateTransform(0, 100);
                SwimAnalysisManager.PaintProposalPrompt(g, "⚠ ✨ 3/9  Έξοδος · έλεγξε προσεκτικά", "+4 καρέ από την πρόταση", "Enter σωστό · ← → καρέ · Delete λάθος · Esc τέλος", false, new Size(960, 90), true);
                g.Restore(state);
                SaveJpeg(image, Path.Combine(folder, "overlay-proposal.jpg"), 80);
            }

            names.Add("overlay-proposal");
        }
        catch (Exception e)
        {
            info.AppendLine("proposal: " + (e.InnerException ?? e));
        }

        File.AppendAllText(Path.Combine(folder, "overlay.txt"), info.ToString(), Encoding.UTF8);
    }

    /// <summary>
    /// The bars beside the video (2.9.0), left and right, for the race of the report, with the graphics of the video on and off (the
    /// button «Γραφικά στο βίντεο»), and the keys of the analysis (V for the graphics).
    /// </summary>
    private static void RenderBars(string folder, List<string> names)
    {
        StringBuilder info = new StringBuilder();
        try
        {
            SwimAnalysisManager manager = SwimAnalysisManager.Instance;
            Type type = typeof(SwimAnalysisManager);
            Type barType = type.Assembly.GetType("Kinovea.ScreenManager.SwimVideoBar");
            System.Reflection.MethodInfo setGraphics = type.GetMethod("SetGraphics");
            foreach (Kinovea.Services.HotkeyCommand c in Kinovea.Services.HotkeySettingsManager.LoadHotkeys("PlayerScreen"))
            {
                if (c != null && c.Name.StartsWith("Swim", StringComparison.Ordinal))
                    info.AppendLine("hotkey " + c.Name + " = " + c.KeyData);
            }

            if (barType == null || setGraphics == null || manager.Settings == null)
            {
                info.AppendLine("bars: SwimVideoBar or SetGraphics not found");
            }
            else
            {
                bool before = manager.Settings.VideoGraphics;
                foreach (bool on in new[] { true, false })
                {
                    setGraphics.Invoke(manager, new object[] { on });
                    info.AppendLine("graphics " + on + ": settings " + manager.Settings.VideoGraphics);
                    using (System.Windows.Forms.Form host = new System.Windows.Forms.Form())
                    {
                        host.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                        host.ShowInTaskbar = false;
                        host.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
                        host.Location = new Point(-4000, -4000);
                        host.Size = new Size(520, 760);
                        host.BackColor = Color.Black;
                        System.Windows.Forms.Control left = (System.Windows.Forms.Control)Activator.CreateInstance(barType, new object[] { manager, true });
                        System.Windows.Forms.Control right = (System.Windows.Forms.Control)Activator.CreateInstance(barType, new object[] { manager, false });
                        left.Bounds = new Rectangle(0, 0, 250, 760);
                        right.Bounds = new Rectangle(260, 0, 250, 760);
                        host.Controls.Add(left);
                        host.Controls.Add(right);
                        host.Show();
                        System.Windows.Forms.Application.DoEvents();
                        string name = on ? "bars-graphics-on" : "bars-graphics-off";
                        using (Bitmap image = new Bitmap(520, 760))
                        {
                            host.DrawToBitmap(image, new Rectangle(0, 0, 520, 760));
                            SaveJpeg(image, Path.Combine(folder, name + ".jpg"), 85);
                        }

                        names.Add(name);
                        host.Close();
                    }
                }

                setGraphics.Invoke(manager, new object[] { before });
            }
        }
        catch (Exception e)
        {
            info.AppendLine("bars: " + (e.InnerException ?? e));
        }

        File.AppendAllText(Path.Combine(folder, "bars.txt"), info.ToString(), Encoding.UTF8);
    }

    /// <summary>
    /// The panel of the analysis (2.9.0, the HUD) as the program builds it, off the screen, each of its pages (without a video: the
    /// pages as they open).
    /// </summary>
    private static void RenderPanel(string folder, List<string> names)
    {
        StringBuilder info = new StringBuilder();
        try
        {
            using (FormSwimAnalysis form = new FormSwimAnalysis(SwimAnalysisManager.Instance))
            {
                form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                form.ShowInTaskbar = false;
                form.Location = new Point(-4000, -4000);
                form.Size = new Size(1180, 960);
                form.Show();
                System.Windows.Forms.Application.DoEvents();
                int shown = -1;
                for (int i = 0; i < 10; i++)
                {
                    form.PageIndex = i;
                    if (form.PageIndex == shown)
                        continue;
                    shown = form.PageIndex;
                    form.PerformLayout();
                    System.Windows.Forms.Application.DoEvents();
                    string name = "panel-" + shown.ToString(ci);
                    using (Bitmap image = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(image, new Rectangle(0, 0, form.Width, form.Height));
                        SaveJpeg(image, Path.Combine(folder, name + ".jpg"), 80);
                    }

                    names.Add(name);
                    info.AppendLine(name + ": " + form.Width + "x" + form.Height);
                }

                form.Close();
            }
        }
        catch (Exception e)
        {
            info.AppendLine("panel: " + (e.InnerException ?? e));
        }

        File.AppendAllText(Path.Combine(folder, "panel.txt"), info.ToString(), Encoding.UTF8);
    }

    /// <summary>
    /// The graphics of the PDF report drawn by the program (the summary card, the race against the final) for the fictional backstroke,
    /// through the swim analysis of the program as in a session (the race of the panel set for the drawing).
    /// </summary>
    private static void RenderReport(string folder, List<string> names, SwimRace race, SwimComputed computed, SwimFinal final, SwimTiming timing)
    {
        StringBuilder info = new StringBuilder();
        try
        {
            Kinovea.Services.Software.Initialize(new Version(2025, 2, 0));
            SwimAnalysisManager manager = SwimAnalysisManager.Instance;
            System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            Type type = typeof(SwimAnalysisManager);
            type.GetField("currentRace", flags).SetValue(manager, race);
            type.GetField("currentTiming", flags).SetValue(manager, timing);
            type.GetProperty("Computed", flags).GetSetMethod(true).Invoke(manager, new object[] { computed });
            string error;
            SwimFinals finals = SwimFinals.Parse(FinalsJson(), out error);
            type.GetProperty("Finals", flags).GetSetMethod(true).Invoke(manager, new object[] { finals });
            Dictionary<string, byte[]> images = (Dictionary<string, byte[]>)type.GetMethod("RenderReportGraphics", flags).Invoke(manager, new object[0]);
            foreach (KeyValuePair<string, byte[]> kv in images)
            {
                using (MemoryStream stream = new MemoryStream(kv.Value))
                using (Bitmap image = new Bitmap(stream))
                {
                    info.AppendLine(string.Format(ci, "report graphic {0}: {1}x{2} PNG {3} bytes", kv.Key, image.Width, image.Height, kv.Value.Length));
                    SaveJpeg(image, Path.Combine(folder, "report-" + kv.Key + ".jpg"), 80);
                }

                names.Add("report-" + kv.Key);
            }

            if (images.Count == 0)
                info.AppendLine("report graphics: none drawn");
        }
        catch (Exception e)
        {
            Exception inner = e.InnerException ?? e;
            info.AppendLine("report graphics: " + inner);
        }

        File.AppendAllText(Path.Combine(folder, "report.txt"), info.ToString(), Encoding.UTF8);
    }

    /// <summary>
    /// The charts of the PDF report drawn by the program (SwimChartPainter) from fictional values in the format of the Apps Script
    /// (charts_sample.json): one PNG per chart (the image that goes to the Drive) and all of them two by two as on the page of the PDF.
    /// </summary>
    public static string RenderCharts(string json, string folder)
    {
        StringBuilder info = new StringBuilder();
        List<SwimChartData> charts = new List<SwimChartData>();
        foreach (Newtonsoft.Json.Linq.JObject o in Newtonsoft.Json.Linq.JArray.Parse(File.ReadAllText(json, Encoding.UTF8)).OfType<Newtonsoft.Json.Linq.JObject>())
            charts.Add(SwimChartData.FromJson(o));

        List<Bitmap> images = new List<Bitmap>();
        try
        {
            for (int i = 0; i < charts.Count; i++)
            {
                SwimChartData chart = charts[i];
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                byte[] png = SwimChartPainter.RenderPng(chart);
                watch.Stop();
                string name = string.Format(ci, "chart-{0:00}-{1}.png", i + 1, chart.Type);
                File.WriteAllBytes(Path.Combine(folder, name), png);
                Bitmap image;
                using (MemoryStream stream = new MemoryStream(png))
                using (Bitmap loaded = new Bitmap(stream))
                    image = new Bitmap(loaded);
                images.Add(image);
                info.AppendLine(string.Format(ci, "{0}: {1}x{2} PNG {3} bytes, {4} ms · {5}", name, image.Width, image.Height, png.Length, watch.ElapsedMilliseconds, chart.Title));
            }

            // As on the page: two charts in a row, 546 x 300 each and 32 between them (here at twice the size).
            const int scale = 2, gap = 32, margin = 16;
            int rows = (images.Count + 1) / 2;
            using (Bitmap page = new Bitmap((margin * 2 + 546 * 2 + gap) * scale, (margin + rows * (300 + 24)) * scale, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(page))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    for (int i = 0; i < images.Count; i++)
                    {
                        int x = (margin + (i % 2) * (546 + gap)) * scale, y = (margin + (i / 2) * (300 + 24)) * scale;
                        g.DrawImage(images[i], new Rectangle(x, y, 546 * scale, 300 * scale));
                    }
                }

                SaveJpeg(page, Path.Combine(folder, "charts-page.jpg"), 88);
            }
        }
        catch (Exception e)
        {
            info.AppendLine("charts: " + (e.InnerException ?? e));
        }
        finally
        {
            foreach (Bitmap b in images)
                b.Dispose();
        }

        File.AppendAllText(Path.Combine(folder, "charts.txt"), info.ToString(), Encoding.UTF8);
        return info.ToString();
    }

    /// <summary>The same images in English (the switch ΕΛ / EN of the panel, since 2.7.7), in the folder.</summary>
    public static string RenderEnglish(string chartsJson, string folder)
    {
        bool was = SwimLang.English;
        SwimLang.English = true;
        try
        {
            Directory.CreateDirectory(folder);
            string charts = RenderCharts(chartsJson, folder);
            return charts + "\n" + Render(folder);
        }
        finally
        {
            SwimLang.English = was;
        }
    }

    // ---- The HUD of the race (2.9.1, as the demo) ----

    /// <summary>
    /// A fictional 100 m freestyle, long course, as the demo: 3 s of video before the signal, the swimmer followed all the race in
    /// the middle of the image (or under the panel on the left).
    /// </summary>
    public static SwimRace Freestyle100Long(bool underPanel)
    {
        const double lead = 3.0;
        SwimRace race = new SwimRace();
        race.Athlete = "ΔΟΚΙΜΑΣΤΙΚΟΣ ΑΘΛΗΤΗΣ";
        race.AthleteGender = "Ανδρών";
        race.Lane = 4;
        race.Style = "fs";
        race.Distance = 100;
        race.Pool = 50;
        race.Round = "Τελικός";
        race.Competition = "Δοκιμή γραφικών";
        race.Checkpoints = SwimPresets.DefaultCheckpoints(100, 50, false);
        race.StartTimestamp = Ts(lead);

        Add(race, SwimMarkType.Reaction, lead + 0.62, 0);
        Add(race, SwimMarkType.FeetOff, lead + 0.70, 0);
        Add(race, SwimMarkType.Entry, lead + 1.02, 0);
        for (double k = 1.50; k < 5.0; k += 0.42)
            Add(race, SwimMarkType.Kick, lead + k, 0);
        Add(race, SwimMarkType.Breakout, lead + 5.64, 0);

        int[] distances = { 15, 25, 35, 45, 50, 65, 75, 85, 95, 100 };
        double[] times = { 5.94, 10.86, 16.40, 22.50, 25.44, 32.10, 37.50, 43.20, 49.10, 52.42 };
        for (int i = 0; i < distances.Length; i++)
            Add(race, SwimMarkType.Split, lead + times[i], distances[i]);

        Add(race, SwimMarkType.FeetOff, lead + 25.80, 0);
        for (double k = 26.30; k < 30.5; k += 0.45)
            Add(race, SwimMarkType.Kick, lead + k, 0);
        Add(race, SwimMarkType.Breakout, lead + 31.00, 0);
        for (double t = 5.90; t < 24.9; t += 0.62)
            Add(race, SwimMarkType.Stroke, lead + t, 0);
        for (double t = 31.24; t < 52.0; t += 0.64)
            Add(race, SwimMarkType.Stroke, lead + t, 0);
        race.UnderwaterDist = 14.4;
        race.GetTurn(50, true).UnderwaterDist = 12.4;

        SwimTrack track = new SwimTrack();
        track.Start = Ts(0);
        track.Step = PerFrame;
        int n = (int)Math.Round((lead + 66) * Fps) + 1;
        for (int i = 0; i < n; i++)
        {
            double f = i / (double)(n - 1);
            double x = underPanel ? 330 + 30 * Math.Sin(f * 11) : 1010 + 110 * Math.Sin(f * 7);
            double y = 600 + 6 * Math.Sin(f * 23);
            track.X.Add((int)Math.Round(x));
            track.Y.Add((int)Math.Round(y));
            track.Top.Add((int)Math.Round(y - 42));
            track.Bottom.Add((int)Math.Round(y + 42));
        }

        race.Tracks.Add(track);
        return race;
    }

    /// <summary>A fictional final of the 100 m freestyle (eight swimmers), for the boards added to the HUD.</summary>
    public static string FinalsJsonFree()
    {
        StringBuilder b = new StringBuilder();
        b.Append("{\"format\":\"kinovea-swim-finals\",\"version\":1,\"source\":\"Δοκιμαστικός τελικός\",\"short\":\"ΔΟΚΙΜΗ\",\"pool\":50,\"finals\":[");
        b.Append("{\"gender\":\"M\",\"style\":\"fs\",\"distance\":100,\"swimmers\":[");
        string[] names = { "Alpha ONE", "Beta TWO", "Gamma THREE", "Delta FOUR", "Epsilon FIVE", "Zeta SIX", "Eta SEVEN", "Theta EIGHT" };
        for (int i = 0; i < names.Length; i++)
        {
            double k = 1 + 0.004 * i;
            double t15 = 5.6 + 0.03 * i, t25 = 10.1 * k, t35 = 15.3 * k, t45 = 20.6 * k, t50 = 22.9 * k, t65 = 29.9 * k, t75 = 35.0 * k, t85 = 40.2 * k, t95 = 45.4 * k, t100 = 47.9 * k;
            if (i > 0)
                b.Append(",");
            b.Append(string.Format(ci,
                "{{\"rank\":{0},\"name\":\"{1}\",\"final\":{2:0.00},\"checkpoints\":{{\"15\":{3:0.00},\"25\":{4:0.00},\"35\":{5:0.00},\"45\":{6:0.00},\"50\":{7:0.00},\"65\":{8:0.00},\"75\":{9:0.00},\"85\":{10:0.00},\"95\":{11:0.00},\"100\":{2:0.00}}}}}",
                i + 1, names[i], t100, t15, t25, t35, t45, t50, t65, t75, t85, t95));
        }

        b.Append("]}]}");
        return b.ToString();
    }

    private sealed class HudShot
    {
        public string Name;
        public int Kind;
        public double Time;
        public int Width = 1920;
        public int Height = 1080;
    }

    /// <summary>
    /// The HUD of the race (2.9.1): the demo layout at the moments of a race (before the signal, the start, a breakout, a checkpoint,
    /// the swimming, the turn, the finish, «Η ανάλυση με μια ματιά»), with the boards added (Δ and ΔΑΚ, the Δ chart, the board of
    /// the final), the values of the technical analysis, the label of the swimmer, the swimmer under the panel, other sizes; and the
    /// time to draw a frame (hud.txt). Not in frames.txt (the annotations): in the zip.
    /// </summary>
    private static void RenderHud(string folder)
    {
        StringBuilder info = new StringBuilder();
        SwimTiming timing = Timing();
        SwimRace race = Freestyle100Long(false);
        SwimRace under = Freestyle100Long(true);
        SwimRace added = Freestyle100Long(false);
        string error;
        SwimFinals finals = SwimFinals.Parse(FinalsJsonFree(), out error);
        SwimFinal final = finals != null ? finals.For(added) : null;
        if (final != null)
            added.Reference = SwimFinals.Reference(final, final.Swimmers[0]);
        else
            info.AppendLine("no final for the 100 m freestyle: " + error);

        Dictionary<SwimRace, SwimComputed> computed = new Dictionary<SwimRace, SwimComputed>();
        Dictionary<SwimRace, SwimReel> reels = new Dictionary<SwimRace, SwimReel>();
        foreach (SwimRace r in new[] { race, under, added })
        {
            computed[r] = SwimCalculator.Compute(r, timing, 0.5);
            reels[r] = SwimReel.Build(r, computed[r]);
        }

        List<KeyValuePair<string, string>> tech = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("ΑΝΤΙΔΡΑΣΗ", "0.62"), new KeyValuePair<string, string>("ΑΠΟΔΕΣΜΕΥΣΗ", "0.70"),
            new KeyValuePair<string, string>("ΕΙΣΟΔΟΣ", "1.02"), new KeyValuePair<string, string>("5 m", "2.08"),
            new KeyValuePair<string, string>("10 m", "3.96"), new KeyValuePair<string, string>("ΕΞΟΔΟΣ", "5.64"),
            new KeyValuePair<string, string>("ΔΕΛΦΙΝΙΣΜΟΙ", "9")
        };

        // Kind: 0 the HUD alone, 1 with all the boards added, 2 the values of the technical analysis, 3 the label of the swimmer,
        // 4 the swimmer under the panel on the left.
        List<HudShot> shots = new List<HudShot>
        {
            new HudShot { Name = "hud-01-pre", Time = -1.0 },
            new HudShot { Name = "hud-02-start", Time = 0.30 },
            new HudShot { Name = "hud-03-breakout", Time = 5.70 },
            new HudShot { Name = "hud-04-15m", Time = 7.00 },
            new HudShot { Name = "hud-05-swim", Time = 18.00 },
            new HudShot { Name = "hud-06-turn-in", Time = 23.00 },
            new HudShot { Name = "hud-07-turn", Time = 26.60 },
            new HudShot { Name = "hud-08-turn-out", Time = 31.50 },
            new HudShot { Name = "hud-09-swim2", Time = 40.00 },
            new HudShot { Name = "hud-10-finish", Time = 52.42 },
            new HudShot { Name = "hud-11-finish2", Time = 54.00 },
            new HudShot { Name = "hud-12-after", Time = 57.62 },
            new HudShot { Name = "hud-13-end", Time = 60.50 },
            new HudShot { Name = "hud-20-add-35m", Kind = 1, Time = 17.00 },
            new HudShot { Name = "hud-21-add-turn", Kind = 1, Time = 27.00 },
            new HudShot { Name = "hud-22-add-finish", Kind = 1, Time = 55.00 },
            new HudShot { Name = "hud-23-add-after", Kind = 1, Time = 64.00 },
            new HudShot { Name = "hud-24-add-end", Kind = 1, Time = 66.50 },
            new HudShot { Name = "hud-30-tech", Kind = 2, Time = 6.20 },
            new HudShot { Name = "hud-31-label", Kind = 3, Time = 18.00 },
            new HudShot { Name = "hud-32-under", Kind = 4, Time = 18.00 },
            new HudShot { Name = "hud-40-1280", Time = 18.00, Width = 1280, Height = 720 },
            new HudShot { Name = "hud-41-1440x1080", Time = 18.00, Width = 1440, Height = 1080 },
            new HudShot { Name = "hud-42-1280-add", Kind = 1, Time = 38.00, Width = 1280, Height = 720 }
        };

        foreach (HudShot shot in shots)
        {
            try
            {
                SwimRace r = shot.Kind == 1 ? added : (shot.Kind == 4 ? under : race);
                using (Bitmap image = DrawHud(r, computed[r], reels[r], timing, shot, final, tech, true))
                    SaveJpeg(image, Path.Combine(folder, shot.Name + ".jpg"), 82);
                info.AppendLine(shot.Name + ": ok");
            }
            catch (Exception e)
            {
                info.AppendLine(shot.Name + ": " + e);
            }
        }

        // The time to draw the HUD on a frame (without the pool): the first frame, then the mean of 40 frames.
        try
        {
            foreach (HudShot shot in new[]
            {
                new HudShot { Name = "1920 alone", Time = 18.00 }, new HudShot { Name = "1920 added", Kind = 1, Time = 17.00 },
                new HudShot { Name = "1920 under", Kind = 4, Time = 18.00 }, new HudShot { Name = "1920 dashboard", Time = 60.50 },
                new HudShot { Name = "1280 alone", Time = 18.00, Width = 1280, Height = 720 }
            })
            {
                SwimRace r = shot.Kind == 1 ? added : (shot.Kind == 4 ? under : race);
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                using (Bitmap first = DrawHud(r, computed[r], reels[r], timing, shot, final, tech, false))
                {
                }

                double firstMs = watch.Elapsed.TotalMilliseconds;
                SwimHudPainter.Timings = new Dictionary<string, double>();
                watch.Restart();
                double t0 = shot.Time;
                for (int i = 0; i < 40; i++)
                {
                    shot.Time = t0 + i * 0.02;
                    using (Bitmap frame = DrawHud(r, computed[r], reels[r], timing, shot, final, tech, false))
                    {
                    }
                }

                info.AppendLine(string.Format(ci, "time {0}: first {1:0.0} ms, then {2:0.0} ms per frame ({3})", shot.Name, firstMs, watch.Elapsed.TotalMilliseconds / 40,
                    string.Join(", ", SwimHudPainter.Timings.Select(p => p.Key + " " + (p.Value / 40).ToString("0.0", ci)).ToArray())));
                SwimHudPainter.Timings = null;
            }
        }
        catch (Exception e)
        {
            info.AppendLine("time: " + e);
        }

        // Through the manager as on the screen (DrawHud: its settings, the boards added from them, the final of the race).
        try
        {
            SwimAnalysisManager manager = SwimAnalysisManager.Instance;
            System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            Type type = typeof(SwimAnalysisManager);
            type.GetField("currentRace", flags).SetValue(manager, added);
            type.GetField("currentTiming", flags).SetValue(manager, timing);
            type.GetProperty("Computed", flags).GetSetMethod(true).Invoke(manager, new object[] { computed[added] });
            type.GetProperty("Finals", flags).GetSetMethod(true).Invoke(manager, new object[] { finals });
            System.Reflection.MethodInfo drawHud = type.GetMethod("DrawHud", flags);
            using (Bitmap image = new Bitmap(1920, 1080, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(image))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    long ts = added.StartTimestamp.Value + (long)Math.Round(38.0 * Fps) * PerFrame;
                    DrawPool(g, 1920, 1080, added, ts, 1f, 1f);
                    Func<PointF, PointF> toView = p => p;
                    drawHud.Invoke(manager, new object[] { g, ts, new Size(1920, 1080), toView });
                }

                SaveJpeg(image, Path.Combine(folder, "hud-50-manager.jpg"), 82);
            }

            SwimSettings settings = manager.Settings;
            info.AppendLine(string.Format(ci, "hud-50-manager: ok (HUD {0}, board {1}, speed {2}, Δ chart {3}, final {4})", settings.HudLayout,
                settings.ShowSplitBoard, settings.ShowSpeedChart, settings.ShowDeltaChart, settings.ShowFinalsBoard));
        }
        catch (Exception e)
        {
            info.AppendLine("hud-50-manager: " + (e.InnerException ?? e));
        }

        info.AppendLine("can paint 1280x720 " + SwimHudPainter.CanPaint(new Size(1280, 720)) + ", 900x500 " + SwimHudPainter.CanPaint(new Size(900, 500)) +
            ", 880x495 " + SwimHudPainter.CanPaint(new Size(880, 495)) + ", 1080x1920 " + SwimHudPainter.CanPaint(new Size(1080, 1920)));
        File.WriteAllText(Path.Combine(folder, "hud.txt"), info.ToString(), Encoding.UTF8);
    }

    private static Bitmap DrawHud(SwimRace race, SwimComputed computed, SwimReel reel, SwimTiming timing, HudShot shot, SwimFinal final,
        List<KeyValuePair<string, string>> tech, bool pool)
    {
        Bitmap image = new Bitmap(shot.Width, shot.Height, PixelFormat.Format24bppRgb);
        using (Graphics g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            long ts = race.StartTimestamp.Value + (long)Math.Round(shot.Time * Fps) * PerFrame;
            float sx = shot.Width / (float)ReferenceWidth, sy = shot.Height / (float)ReferenceHeight;
            if (pool)
                DrawPool(g, shot.Width, shot.Height, race, ts, sx, sy);
            else
                g.Clear(Color.FromArgb(18, 80, 120));

            SwimHudScene scene = new SwimHudScene();
            scene.Race = race;
            scene.Computed = computed;
            scene.Reel = reel;
            scene.Timing = timing;
            scene.Timestamp = ts;
            scene.Time = timing.Seconds(ts, race.StartTimestamp.Value);
            scene.FrameNumber = (ts - Origin) / PerFrame;
            scene.VideoSeconds = scene.FrameNumber / Fps;
            scene.Fps = Fps;
            scene.VideoSize = new Size(ReferenceWidth, ReferenceHeight);
            scene.FromImage = p => new PointF(p.X * sx, p.Y * sy);
            scene.Calibrated = true;
            scene.Sync = SwimSyncState.Synced;
            scene.PdfReady = true;
            scene.SpeedTrace = true;
            scene.DeltaInfo = false;
            scene.DeltaChart = false;
            if (shot.Kind == 1)
            {
                scene.DeltaInfo = true;
                scene.DeltaChart = true;
                scene.Final = final;
                scene.BoardName = "ΔΟΚΙΜΑΣΤΙΚΟΣ";
            }
            else if (shot.Kind == 2)
            {
                scene.Technical = true;
                scene.TechTitle = "Εκκίνηση";
                scene.TechClock = "6.20 s";
                scene.TechItems = tech;
            }
            else if (shot.Kind == 3)
            {
                scene.Technical = true;
                scene.SwimmerLabel = true;
            }

            SwimHudPainter.Paint(g, new Size(shot.Width, shot.Height), scene);
        }

        return image;
    }

    private static void SaveJpeg(Bitmap image, string path, long quality)
    {
        ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using (EncoderParameters parameters = new EncoderParameters(1))
        {
            parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
            image.Save(path, codec, parameters);
        }
    }
}
