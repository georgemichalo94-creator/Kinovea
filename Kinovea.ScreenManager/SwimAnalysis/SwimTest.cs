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
using Newtonsoft.Json.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.54.0) The 25 m of an attempt of a swim test (SwimRace.SwimTest), measured as the race analysis measures the first 25 m of a race in
    /// the pool of the video: SwimCalculator.Compute on a race made of the marks of the attempt (its origin as the start, T at 5/10/15/20 and
    /// its end at 25 as its checkpoints: the touch W, in a pool of 50 m the head there, W or T; its strokes, kicks and breakout), so the
    /// times, the speeds of the segments, the strokes at the marks (with the rounding of the analysis), the rate and the length of the cycle
    /// (only in the clean swimming: 15–20 in a pool of 25 m, 15–25 in a pool of 50 m) are the ones of a race. The race
    /// gives a ΔΑΚ only to the lengths of a 50 (SwimCalculator.Blocks50): the one of this length with the same formula (the strokes and the
    /// seconds from the 15 to the wall, per 10 m), and the 25 m as one block the same way (strokes, speed, weighted rate and length).
    /// Nothing of the race analysis itself changes.
    /// </summary>
    public sealed class SwimTest25
    {
        public const int Length = 25;
        public static readonly int[] Marks = new int[] { 5, 10, 15, 20, 25 };

        /// <summary>From the water (t = 0 at the push-off), not from a start.</summary>
        public bool Push;

        /// <summary>
        /// The pool of the swim, 25 or 50 m (PoolOf): its race has it, so that the clean swimming is the one of a race in that pool (in a pool
        /// of 25 m 15–20, the 20–25 the finish; in a pool of 50 m 15–25, the 25 m the head there and not a touch).
        /// </summary>
        public int Pool = Length;

        /// <summary>In a pool of 50 m: the end of the swim is the head at 25 m (W or T), not a touch.</summary>
        public bool HeadAt25
        {
            get { return Pool != Length; }
        }

        /// <summary>The pool of the swims of a video: 50 m in a pool of 50 m, else 25 m.</summary>
        public static int PoolOf(SwimRace race)
        {
            return race != null && !race.IsYards && race.Pool == 50 ? 50 : Length;
        }

        /// <summary>The race of the 25 m (never saved) and its computation.</summary>
        public SwimRace Race;
        public SwimComputed Computed;

        /// <summary>The whole 25 m as a block of the race: time, strokes, speed, ΔΑΚ, rate and length of the clean swimming.</summary>
        public SwimBlock Block;

        /// <summary>The parts of the ΔΑΚ: the strokes and the seconds from the 15 to the touch.</summary>
        public double? DakStrokes;
        public double? DakTime;

        /// <summary>The strokes marked in the attempt up to the touch (C), the kicks marked before the breakout.</summary>
        public int StrokeMarks;

        /// <summary>
        /// A pool of 50 m: the stroke after the 25 m that the strokes of the 20–25 count to, as at the 25 of a race of 50 m (SwimCalculator
        /// counts the strokes at a mark between the strokes on each side of it; at a touch the count stops at the last stroke). The first one
        /// marked after the end (C after W or T, within StrokeAfterSeconds), else one at the pace of the last cycle when it comes after the end
        /// (estimated), else none (the count stops at the last stroke). The rate, the length and the ΔΑΚ of the 15–25 have it.
        /// </summary>
        public bool StrokeAfterMarked;
        public bool StrokeAfterEstimated;

        /// <summary>The longest time after the end for a stroke to be the one after the 25 m (a later one is not the next stroke).</summary>
        public const double StrokeAfterSeconds = 3.0;

        public SwimRow Row(int d)
        {
            return Computed == null ? null : Computed.Rows.FirstOrDefault(r => r.D == d);
        }

        public double? TimeAt(int d)
        {
            SwimRow r = Row(d);
            return r != null ? r.T : null;
        }

        /// <summary>The time of the 25 m (the touch), null when not marked.</summary>
        public double? Final
        {
            get { return TimeAt(Length); }
        }

        /// <summary>The segments of the clean swimming with their times (15–20 in a pool of 25 m, 15–20 and 20–25 in a pool of 50 m).</summary>
        public List<SwimRow> CleanRows
        {
            get
            {
                return Computed == null ? new List<SwimRow>()
                    : Computed.Rows.Where(r => r.IsFree && r.T.HasValue && r.SegTime.HasValue && r.SegTime.Value > 0).ToList();
            }
        }

        /// <summary>The speed of the clean swimming: its metres over its seconds (in a pool of 25 m the speed of the 15–20), null without it.</summary>
        public double? CleanSpeed
        {
            get
            {
                List<SwimRow> rows = CleanRows;
                if (rows.Count == 0 || Race == null)
                    return null;
                if (rows.Count == 1)
                    return rows[0].Vel;
                double meters = rows.Sum(r => Race.Pos(r.D) - Race.Pos(r.PrevD)) * Race.K;
                double seconds = rows.Sum(r => r.SegTime.Value);
                return seconds > 0 ? meters / seconds : (double?)null;
            }
        }

        /// <summary>The time at the end of the clean swimming (the 20, in a pool of 50 m the 25), null without it.</summary>
        public double? CleanEnd
        {
            get
            {
                List<SwimRow> rows = CleanRows;
                return rows.Count > 0 ? rows[rows.Count - 1].T : null;
            }
        }

        /// <summary>Marks of the attempt that go into its race (the splits are made from T and W).</summary>
        private static readonly SwimMarkType[] Copied = new SwimMarkType[]
        {
            SwimMarkType.Stroke, SwimMarkType.Kick, SwimMarkType.Breakout, SwimMarkType.FeetOff, SwimMarkType.Entry, SwimMarkType.Reaction,
            SwimMarkType.HandsOff, SwimMarkType.BackFoot
        };

        /// <summary>
        /// The 25 m of an attempt (null: not a swim test, or nothing marked after its origin). rounding: the rounding of the strokes of the
        /// analysis (SwimSettings.StrokeRounding).
        /// </summary>
        public static SwimTest25 Measure(SwimRace race, SwimTiming timing, SwimTechPhase p, double rounding)
        {
            if (race == null || timing == null || !timing.IsValid || p == null || !p.SwimTest)
                return null;

            SwimTest25 m = new SwimTest25();
            m.Push = p.Kind == SwimPhaseKind.Turn;
            m.Pool = PoolOf(race);
            SwimRace r = new SwimRace();
            r.Id = race.Id + "|" + p.Id;
            r.Kind = SwimRace.KindRace;
            r.Athlete = race.Athlete ?? "";
            r.AthleteId = race.AthleteId ?? "";
            r.AthleteGender = race.AthleteGender ?? "";
            r.Style = string.IsNullOrEmpty(race.Style) ? "fs" : race.Style;
            r.Distance = Length;
            // The 25 m of a race in the pool of the video: in a pool of 50 m the 20–25 is clean swimming (no finish there).
            r.Pool = m.Pool;
            r.PoolUnit = SwimRace.UnitMeters;
            r.EntryHead = race.HeadEntry();
            r.Checkpoints = new List<int>(Marks);
            r.StartTimestamp = p.Origin;

            // The marks of the attempt: after its origin (a push: its feet off is the origin) up to the touch.
            List<SwimMark> window = race.Marks.Where(x => x != null && x.Timestamp >= p.Origin && x.Timestamp < p.EventEnd).OrderBy(x => x.Timestamp).ToList();
            SwimMark touch = window.FirstOrDefault(x => x.Type == SwimMarkType.WallContact && x.Timestamp > p.Origin);
            long end = touch != null ? touch.Timestamp : p.EventEnd;
            foreach (SwimMark x in window)
            {
                if (x.Type == SwimMarkType.TechSplit && x.Distance > 0 && x.Distance < Length && x.Timestamp > p.Origin && x.Timestamp < end)
                {
                    // One per distance (the T of the same distance replaces the old one): the last one if two came in.
                    r.Marks.RemoveAll(o => o.Type == SwimMarkType.Split && o.Distance == x.Distance);
                    r.Marks.Add(new SwimMark { Type = SwimMarkType.Split, Timestamp = x.Timestamp, Distance = x.Distance });
                }
                else if (Copied.Contains(x.Type) && x.Timestamp <= end)
                {
                    r.Marks.Add(new SwimMark { Type = x.Type, Timestamp = x.Timestamp, Distance = x.Distance });
                }
            }

            m.StrokeMarks = r.Marks.Count(x => x.Type == SwimMarkType.Stroke);
            if (touch != null)
            {
                r.Marks.Add(new SwimMark { Type = SwimMarkType.Split, Timestamp = touch.Timestamp, Distance = Length });
                if (m.HeadAt25)
                    AddStrokeAfter(m, r, window, end, timing);
            }

            m.Race = r;
            m.Computed = SwimCalculator.Compute(r, timing, rounding);
            BackstrokePull(m);
            m.Block = BlockOf(m);
            return m;
        }

        /// <summary>
        /// A pool of 50 m: the stroke after the 25 m in the race of the swim (StrokeAfterMarked, StrokeAfterEstimated). The marked one when it
        /// is there, else one at the pace of the last cycle (in freestyle and backstroke from a hand to the same hand) when it comes after the
        /// end; never one that the swimmer would have taken before the 25 m without a mark (the count then stops at the last stroke).
        /// </summary>
        private static void AddStrokeAfter(SwimTest25 m, SwimRace r, List<SwimMark> window, long end, SwimTiming timing)
        {
            SwimMark after = window.FirstOrDefault(x => x.Type == SwimMarkType.Stroke && x.Timestamp > end);
            if (after != null && timing.Seconds(after.Timestamp, end) <= StrokeAfterSeconds)
            {
                r.Marks.Add(new SwimMark { Type = SwimMarkType.Stroke, Timestamp = after.Timestamp });
                m.StrokeAfterMarked = true;
                return;
            }

            int ppc = SwimPresets.PressesPerCycle(r.Style);
            List<long> strokes = r.Marks.Where(x => x.Type == SwimMarkType.Stroke && x.Timestamp <= end).Select(x => x.Timestamp).OrderBy(t => t).ToList();
            if (strokes.Count < ppc + 1)
                return;

            long last = strokes[strokes.Count - 1];
            double step = timing.Seconds(last, strokes[strokes.Count - 1 - ppc]) / ppc;
            if (step <= 0)
                return;

            long next = timing.Timestamp(step, last);
            if (next <= end)
                return;

            r.Marks.Add(new SwimMark { Type = SwimMarkType.Stroke, Timestamp = next });
            m.StrokeAfterEstimated = true;
        }

        /// <summary>
        /// Backstroke: the race counts from the stroke after the pull that brings the swimmer up (the first checkpoint of a race is the 15,
        /// SwimCalculator: «Backstroke after the dive»); here the first checkpoints are 5 and 10, so the pull comes out of the segment where
        /// the first stroke is, when it is before the 15 (the strokes of the 0–15 are the race's; the 15–25 of the ΔΑΚ do not change).
        /// </summary>
        private static void BackstrokePull(SwimTest25 m)
        {
            if (m.Race.Style != "bk" || !SwimCalculator.BackstrokeBreakoutPull || m.Computed.Strokes.Count == 0)
                return;

            double first = m.Computed.Strokes[0];
            foreach (SwimRow row in m.Computed.Rows)
            {
                if (row.D > 15)
                    break;
                if (row.T.HasValue && first <= row.T.Value + 1e-6)
                {
                    if (row.Strokes.HasValue && row.Strokes.Value > 0 && !row.StrokesTyped && row.Index > 0)
                    {
                        row.Strokes = Math.Max(0, row.Strokes.Value - 1);
                        row.StrokesAuto = row.Strokes;
                    }

                    break;
                }
            }
        }

        /// <summary>
        /// The 25 m as one block, with the formulas of a 50 of the race (SwimCalculator.Blocks50): the strokes when every segment has them, the
        /// speed, the ΔΑΚ of the length (the strokes and the seconds in whole milliseconds from the 15 to the touch, per 10 m), the rate and
        /// the length of the clean swimming weighted by the time of its segments.
        /// </summary>
        private static SwimBlock BlockOf(SwimTest25 m)
        {
            SwimComputed c = m.Computed;
            SwimRace race = m.Race;
            SwimBlock block = new SwimBlock { From = 0, To = Length, Style = race.Style };
            SwimRow last = m.Row(Length);
            if (last == null)
                return block;

            if (last.T.HasValue)
                block.Time = SwimCalculator.Ms(last.T.Value);
            if (c.Rows.Count > 0 && c.Rows.All(x => x.Strokes.HasValue))
                block.Strokes = c.Rows.Sum(x => x.Strokes.Value);
            if (block.Time.HasValue && block.Strokes.HasValue)
                block.Swolf = block.Time.Value + block.Strokes.Value;
            if (block.Time.HasValue && block.Time.Value > 0)
                block.Vel = Length / block.Time.Value;

            SwimRow a15 = m.Row(15);
            if (a15 != null && a15.T.HasValue && last.T.HasValue && last.T.Value > a15.T.Value)
            {
                List<SwimRow> window = c.Rows.Where(x => x.PrevD >= 15 && x.D <= Length).ToList();
                if (window.Count > 0 && window.All(x => x.Strokes.HasValue))
                {
                    m.DakStrokes = window.Sum(x => x.Strokes.Value);
                    m.DakTime = SwimCalculator.Ms(last.T.Value) - SwimCalculator.Ms(a15.T.Value);
                    double width = race.Pos(Length) - race.Pos(15);
                    if (width > 0)
                        block.Dak = (m.DakStrokes.Value + m.DakTime.Value) / (width / 10.0);
                }
            }

            double rate = 0, cycles = 0, time = 0, strokes = 0, meters = 0;
            foreach (SwimRow x in c.Rows.Where(x => x.Sr.HasValue && x.SegTime.HasValue && x.Strokes.HasValue))
            {
                int presses = SwimPresets.PressesPerCycle(x.Style);
                double cyclesOfRate = x.Sr.Value * x.SegTime.Value / 60.0;
                rate += cyclesOfRate;
                cycles += SwimCalculator.LengthFromRate ? cyclesOfRate : x.Strokes.Value / presses;
                time += x.SegTime.Value;
                strokes += SwimCalculator.LengthFromRate ? cyclesOfRate * presses : x.Strokes.Value;
                meters += race.Pos(x.D) - race.Pos(x.PrevD);
            }

            if (time > 0)
                block.Sr = rate * 60.0 / time;
            if (strokes > 0)
                block.Dps = meters / strokes;
            if (cycles > 0)
                block.Sl = meters / cycles;
            return block;
        }

        /// <summary>What the report gets for the 25 m of the attempt (the same numbers as the video).</summary>
        public JObject ToJson()
        {
            JObject o = new JObject();
            o["push"] = Push;
            JArray rows = new JArray();
            if (Computed != null)
            {
                foreach (SwimRow row in Computed.Rows)
                {
                    JObject x = new JObject();
                    x["d"] = row.D;
                    x["from"] = row.PrevD;
                    if (row.T.HasValue) x["t"] = Math.Round(row.T.Value, 3);
                    if (row.SegTime.HasValue) x["seg"] = Math.Round(row.SegTime.Value, 3);
                    if (row.Vel.HasValue) x["v"] = Math.Round(row.Vel.Value, 4);
                    if (row.Strokes.HasValue) x["n"] = row.Strokes.Value;
                    if (row.Sr.HasValue) x["sr"] = Math.Round(row.Sr.Value, 3);
                    if (row.Sl.HasValue) x["sl"] = Math.Round(row.Sl.Value, 4);
                    if (row.Dps.HasValue) x["dps"] = Math.Round(row.Dps.Value, 4);
                    x["clean"] = row.IsFree;
                    rows.Add(x);
                }
            }

            o["rows"] = rows;
            if (Block != null)
            {
                if (Block.Time.HasValue) o["time"] = Math.Round(Block.Time.Value, 3);
                if (Block.Strokes.HasValue) o["strokes"] = Block.Strokes.Value;
                if (Block.Vel.HasValue) o["vel"] = Math.Round(Block.Vel.Value, 4);
                if (Block.Dak.HasValue) o["dak"] = Math.Round(Block.Dak.Value, 4);
                if (Block.Sr.HasValue) o["sr"] = Math.Round(Block.Sr.Value, 3);
                if (Block.Sl.HasValue) o["sl"] = Math.Round(Block.Sl.Value, 4);
            }

            if (DakStrokes.HasValue) o["dakStrokes"] = DakStrokes.Value;
            if (DakTime.HasValue) o["dakTime"] = Math.Round(DakTime.Value, 3);
            double? vClean = CleanSpeed;
            if (vClean.HasValue) o["vClean"] = Math.Round(vClean.Value, 4);
            o["strokeMarks"] = StrokeMarks;
            o["pool"] = Pool;
            if (StrokeAfterMarked || StrokeAfterEstimated)
                o["strokeAfter"] = StrokeAfterMarked ? "marked" : "estimated";
            return o;
        }
    }

    /// <summary>
    /// (2.54.0) A swim of 25 m as the comparison of another one keeps it (SwimRace.SwimTestCompare): who, when, how it started, its numbers
    /// (the times of the marks, the strokes of the segments, the rate, the length and the ΔΑΚ, the values of its start or push-off), so that
    /// the report and the video draw it without its video. Made from an attempt of this computer (the same video or another).
    /// </summary>
    public sealed class SwimTestSnapshot
    {
        /// <summary>Where it comes from: "race id|attempt id".</summary>
        public string Key = "";
        public string Athlete = "";
        public string AthleteId = "";
        public string Gender = "";
        public string Style = "fs";
        public string Date = "";

        /// <summary>SwimRace.SwimTestDive or SwimTestPush.</summary>
        public string Variant = SwimRace.SwimTestDive;

        /// <summary>The number of the swim in its video («Κολύμβηση 1»).</summary>
        public int Attempt;

        /// <summary>The time at each mark (5 … 25), seconds from the origin.</summary>
        public Dictionary<int, double> Times = new Dictionary<int, double>();

        /// <summary>The strokes of each segment (key: the mark at its end).</summary>
        public Dictionary<int, double> Strokes = new Dictionary<int, double>();

        /// <summary>The speed of each segment (m/s, key: the mark at its end), as its race computed it.</summary>
        public Dictionary<int, double> Speeds = new Dictionary<int, double>();

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? Dak;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? DakStrokes;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? DakTime;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? Sr;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? Sl;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? VClean;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? StrokesAll;

        /// <summary>The values of its start (or push-off) with the keys of the report (blockTime, entryDist, breakoutDist, kicks, …).</summary>
        public Dictionary<string, double> Values = new Dictionary<string, double>();

        [JsonIgnore]
        public bool IsPush
        {
            get { return Variant == SwimRace.SwimTestPush; }
        }

        /// <summary>The snapshot of an attempt (null without the 25 m measured).</summary>
        public static SwimTestSnapshot Of(SwimRace race, SwimTechPhase p)
        {
            if (race == null || p == null || p.Swim == null || p.Swim.Computed == null)
                return null;

            SwimTestSnapshot s = new SwimTestSnapshot();
            s.Key = race.Id + "|" + p.Id;
            s.Athlete = race.Athlete ?? "";
            s.AthleteId = race.AthleteId ?? "";
            s.Gender = race.AthleteGender ?? "";
            s.Style = race.Style ?? "fs";
            s.Date = race.Date ?? "";
            s.Variant = p.Swim.Push ? SwimRace.SwimTestPush : SwimRace.SwimTestDive;
            s.Attempt = p.Attempt;
            foreach (SwimRow row in p.Swim.Computed.Rows)
            {
                if (row.T.HasValue)
                    s.Times[row.D] = Math.Round(row.T.Value, 3);
                if (row.Strokes.HasValue)
                    s.Strokes[row.D] = row.Strokes.Value;
                if (row.Vel.HasValue)
                    s.Speeds[row.D] = Math.Round(row.Vel.Value, 4);
            }

            SwimBlock b = p.Swim.Block;
            if (b != null)
            {
                s.Dak = b.Dak.HasValue ? Math.Round(b.Dak.Value, 4) : (double?)null;
                s.Sr = b.Sr.HasValue ? Math.Round(b.Sr.Value, 3) : (double?)null;
                s.Sl = b.Sl.HasValue ? Math.Round(b.Sl.Value, 4) : (double?)null;
                s.StrokesAll = b.Strokes;
            }

            s.DakStrokes = p.Swim.DakStrokes;
            s.DakTime = p.Swim.DakTime.HasValue ? Math.Round(p.Swim.DakTime.Value, 3) : (double?)null;
            double? vClean = p.Swim.CleanSpeed;
            s.VClean = vClean.HasValue ? Math.Round(vClean.Value, 4) : (double?)null;
            foreach (KeyValuePair<string, double> pair in p.Values)
                s.Values[pair.Key] = pair.Value;
            return s;
        }

        /// <summary>The same swimmer as an analysis (by the registry id, else by the name).</summary>
        public bool SameAthlete(SwimRace race)
        {
            if (race == null)
                return false;
            // Another swim of the same analysis: the same swimmer, with a name or before it has one («Κολύμβηση 1», not «Άλλος αθλητής»).
            if (!string.IsNullOrEmpty(race.Id) && !string.IsNullOrEmpty(Key) && Key.StartsWith(race.Id + "|", StringComparison.Ordinal))
                return true;
            if (!string.IsNullOrEmpty(AthleteId) && !string.IsNullOrEmpty(race.AthleteId))
                return AthleteId == race.AthleteId;
            return !string.IsNullOrEmpty(Athlete) && string.Equals(Athlete.Trim(), (race.Athlete ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The name of the comparison as the report and the panel show it: «Κολύμβηση 1 (15.11)» for the same swimmer, «Name · Κολ. 3» for
        /// another one.
        /// </summary>
        public string Label(SwimRace race)
        {
            string date = ShortDate(Date);
            string attempt = SwimLang.T("Κολύμβηση ") + Attempt.ToString(CultureInfo.InvariantCulture);
            if (SameAthlete(race))
                return date.Length > 0 && date != ShortDate(race != null ? race.Date : "") ? attempt + " (" + date + ")" : attempt;
            string who = string.IsNullOrEmpty(Athlete) ? SwimLang.T("Άλλος αθλητής") : Athlete.Trim();
            return who + " · " + SwimLang.T("Κολ. ") + Attempt.ToString(CultureInfo.InvariantCulture) + (date.Length > 0 ? " (" + date + ")" : "");
        }

        /// <summary>«15.11» from «15.11.2026».</summary>
        private static string ShortDate(string date)
        {
            if (string.IsNullOrEmpty(date))
                return "";
            string[] parts = date.Split('.', '/', '-');
            return parts.Length >= 2 ? parts[0].PadLeft(2, '0') + "." + parts[1].PadLeft(2, '0') : date;
        }

        public SwimTestSnapshot Copy()
        {
            return JsonConvert.DeserializeObject<SwimTestSnapshot>(JsonConvert.SerializeObject(this));
        }

        /// <summary>What the report gets (race.tech.phases[i].swimCompare).</summary>
        public JObject ToJson(SwimRace race)
        {
            JObject o = JObject.FromObject(this);
            o["label"] = Label(race);
            o["same"] = SameAthlete(race);
            return o;
        }
    }

    /// <summary>
    /// (2.54.0) The swims of 25 m analysed on this computer (their numbers, SwimTestSnapshot), for the comparison of a swim with one of another
    /// day or another swimmer: in the settings folder («SwimTests.json»), the latest MaxKept, written whole (SwimFiles.WriteText).
    /// </summary>
    public static class SwimTestLibrary
    {
        public const int MaxKept = 400;

        private static List<SwimTestSnapshot> cached;
        private static DateTime cachedWrite;
        private static readonly object sync = new object();

        public static string FilePath
        {
            get { return Path.Combine(Software.SettingsDirectory, "SwimTests.json"); }
        }

        /// <summary>The swims kept, the latest first (read again when the file changes); empty when none or unreadable.</summary>
        public static List<SwimTestSnapshot> All()
        {
            lock (sync)
                return new List<SwimTestSnapshot>(Load());
        }

        /// <summary>The swims of an analysis as they are now: the ones it no longer has go, the others come first.</summary>
        public static void Keep(string raceId, List<SwimTestSnapshot> swims)
        {
            if (string.IsNullOrEmpty(raceId) || swims == null)
                return;

            lock (sync)
            {
                List<SwimTestSnapshot> list = Load();
                string prefix = raceId + "|";
                string before = JsonConvert.SerializeObject(list.Where(s => s.Key.StartsWith(prefix, StringComparison.Ordinal)).OrderBy(s => s.Key).ToList());
                string now = JsonConvert.SerializeObject(swims.OrderBy(s => s.Key).ToList());
                if (before == now)
                    return;

                list.RemoveAll(s => s.Key.StartsWith(prefix, StringComparison.Ordinal));
                list.InsertRange(0, swims.Select(s => s.Copy()));
                if (list.Count > MaxKept)
                    list.RemoveRange(MaxKept, list.Count - MaxKept);
                SwimFiles.WriteText(FilePath, JsonConvert.SerializeObject(list, Formatting.Indented), Encoding.UTF8);
                cached = list;
                cachedWrite = File.GetLastWriteTimeUtc(FilePath);
            }
        }

        private static List<SwimTestSnapshot> Load()
        {
            string path = FilePath;
            try
            {
                if (!File.Exists(path))
                    return cached = new List<SwimTestSnapshot>();
                DateTime write = File.GetLastWriteTimeUtc(path);
                if (cached != null && write == cachedWrite)
                    return cached;
                List<SwimTestSnapshot> list = JsonConvert.DeserializeObject<List<SwimTestSnapshot>>(File.ReadAllText(path, Encoding.UTF8));
                cached = list != null ? list.Where(s => s != null && !string.IsNullOrEmpty(s.Key)).ToList() : new List<SwimTestSnapshot>();
                cachedWrite = write;
                return cached;
            }
            catch (Exception)
            {
                return cached ?? new List<SwimTestSnapshot>();
            }
        }
    }
}
