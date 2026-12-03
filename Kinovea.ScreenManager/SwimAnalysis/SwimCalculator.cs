#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// Converts video timestamps to race time (seconds after the start signal),
    /// using the same arithmetic as the player time code (frame based, high speed factor aware).
    /// </summary>
    public class SwimTiming
    {
        public double AverageTimestampsPerFrame;
        public double FrameIntervalMilliseconds;
        public double HighSpeedFactor = 1.0;

        public bool IsValid
        {
            get { return AverageTimestampsPerFrame > 0 && FrameIntervalMilliseconds > 0; }
        }

        public double Seconds(long timestamp, long origin)
        {
            if (!IsValid)
                return 0;

            double frames = Math.Round((timestamp - origin) / AverageTimestampsPerFrame);
            double hsf = HighSpeedFactor <= 0 ? 1.0 : HighSpeedFactor;
            return frames * FrameIntervalMilliseconds / hsf / 1000.0;
        }

        /// <summary>(2.13.0) The video timestamp of a time in seconds from the origin (the frame nearest to it).</summary>
        public long Timestamp(double seconds, long origin)
        {
            if (!IsValid)
                return origin;

            double hsf = HighSpeedFactor <= 0 ? 1.0 : HighSpeedFactor;
            double frames = Math.Round(seconds * 1000.0 * hsf / FrameIntervalMilliseconds);
            return origin + (long)Math.Round(frames * AverageTimestampsPerFrame);
        }
    }

    public class SwimRow
    {
        public int Index;
        public int D;
        public int PrevD;
        public double? T;
        public double? SegTime;

        /// <summary>
        /// T is the official time of the results (SwimRace.Official, since 2026-10-19). Since 2.9.5b always at its distance (the
        /// official splits are certain and do not change), wherever the mark is; until 2.9.5 a mark more than a frame and a half
        /// from it kept its own time. OfficialTime: the official time of this distance.
        /// </summary>
        public bool Official;
        public double? OfficialTime;

        /// <summary>
        /// The time of the mark on the video when T is the official time: only for the notice of the analysis window (MarkApart). Since
        /// 2.32.0 the official time is the time of the checkpoint on the video too (until 2.31.0 the graphics and what is counted or
        /// timed between the checkpoints followed the frame of the mark).
        /// </summary>
        public double? MarkT;

        /// <summary>
        /// (2.9.5b) The mark of a distance with an official time is farther from it than a frame and a half (MarkT - OfficialTime): the
        /// analysis keeps the official time, the panel shows the mark apart (a mark on another frame, or the start off).
        /// </summary>
        public bool MarkApart;

        /// <summary>
        /// The analyst or the pilot marked it (T can be an official time without a mark: the checkpoint is still to mark, the
        /// strokes are not counted from it).
        /// </summary>
        public bool Marked;

        /// <summary>Half a frame of the video (s of the race): a time between two frames is passed on the frame nearest to it.</summary>
        public double FrameSlack;

        /// <summary>
        /// The checkpoint is passed at this race time of the video: at T, the official time where typed (2.32.0, the analyst's request:
        /// the official splits also when the mark is a little before or after them; until 2.31.0 on the frame of the mark). A time between
        /// two frames is passed on the frame nearest to it, the one shown for it.
        /// </summary>
        public bool PassedAt(double t)
        {
            return T.HasValue && T.Value <= t + FrameSlack + 1e-6;
        }

        /// <summary>
        /// Its time on the video (NaN: none): T, the official time where typed (2.32.0; until 2.31.0 the frame of its mark, MarkT), for
        /// the order of the checkpoints passed and what is counted or timed between them.
        /// </summary>
        public double OnVideo
        {
            get { return T ?? double.NaN; }
        }

        /// <summary>
        /// Average velocity of the segment. Outside the clean swimming (start, turns, last 5 m before a wall) it is
        /// conventional: the checkpoint at a wall is the touch (hands or feet), not the head, and the segment
        /// contains the dive, the glide, the turn or the underwater phase.
        /// </summary>
        public double? Vel;

        /// <summary>25 yard pools: velocity in yd/s (Vel is always in m/s).</summary>
        public double? VelYd;
        public double? Strokes;

        /// <summary>The strokes of the segment were typed by the analyst (SwimRace.StrokeCounts), or accepted by him and stand (StrokesChanged).</summary>
        public bool StrokesTyped;

        /// <summary>(2.34.0) The analyst accepted this count as shown and the stroke marks still give it (SwimRace.StrokeConfirmed).</summary>
        public bool StrokesConfirmed;

        /// <summary>
        /// (2.34.0) The analyst accepted this count as shown and the stroke marks now give a whole stroke more or less (StrokesAuto):
        /// his count stands as a typed one, and the data check asks him to look at the segment.
        /// </summary>
        public bool StrokesChanged;

        /// <summary>Stroke rate (cycles/min), distance per stroke press (m) and cycle length (m): clean swimming only.</summary>
        public double? Sr;
        public double? Dps;
        public double? Sl;

        /// <summary>
        /// Stroke rate from the stroke times inside the segment (cycles/min): (2.11.0) the mean time of a whole cycle, from a press to
        /// the ppc-th next one (in freestyle and backstroke the same hand). Sr takes it where it agrees with the strokes (SrFromTimes).
        /// </summary>
        public double? SrExact;

        /// <summary>(2.11.0) The strokes of the segment from the stroke times, before a count confirmed or typed by the analyst.</summary>
        public double? StrokesAuto;

        /// <summary>(2.11.0) Sr is the rate from the stroke times (SrExact); otherwise it is strokes ÷ time.</summary>
        public bool SrFromTimes;

        /// <summary>
        /// (2.49.0) A pool in yards: SrExact is the rate of all the cycles of the length (from the wall or the signal to the next wall),
        /// not of the segment (16.4–20 yd: 1–2 strokes).
        /// </summary>
        public bool SrLength;
        public string Style;

        /// <summary>Starts at least 15 m after the last wall (no start or turn underwater phase).</summary>
        public bool IsSwim;

        /// <summary>
        /// Clean swimming: starts at least 15 m after the last wall and ends at least 5 m before the next one,
        /// like the "Ειδικοί τομείς" of the race sheets. Only these segments give stroke rate and length.
        /// </summary>
        public bool IsFree;

        /// <summary>Time of the reference at this checkpoint and difference (athlete − reference, negative = faster).</summary>
        public double? RefT;
        public double? Delta;
    }

    /// <summary>
    /// Average velocity between two distances (for the velocity chart).
    /// </summary>
    public class SwimSegment
    {
        public int D0;
        public int D1;
        public double V;

        /// <summary>Clean swimming (see SwimRow.IsFree). The other segments have a conventional velocity.</summary>
        public bool Free = true;
    }

    /// <summary>
    /// One 50 of the race (in pool units) with the ΔΑΚ (Δείκτης Απόδοσης Κολύμβησης) and the clean swimming averages.
    /// ΔΑΚ = (strokes + time from +15 to the wall) / (meters / 10), for every length of the 50: 50 m pool /3.5 as in the Excel,
    /// 25 m pool /1.0 per length, 25 yd pool /0.9144 per length (DakYd: per 10 yd).
    /// </summary>
    public class SwimBlock
    {
        public int From;
        public int To;
        public double? Time;
        public double? Strokes;
        public double? Swolf;
        public double? Dak;
        public double? DakYd;
        public double? Sr;
        public double? Dps;
        public double? Sl;
        public double? Vel;
        public double? VelYd;
        public string Style;
    }

    public class SwimTurnComputed
    {
        public int Wall;

        /// <summary>Style before and after the wall (they differ at a change of style in the medley).</summary>
        public string StyleIn;
        public string StyleOut;

        /// <summary>−5 → +15 (20 units around the wall), wall → +15 (head) and −5 → wall.</summary>
        public double? InOut;
        public double? Out15;
        public double? In5;

        /// <summary>Relay: end of a leg, the "turn" is the exchange (the next swimmer leaves the block).</summary>
        public bool Exchange;

        /// <summary>Flip turn: freestyle or backstroke, same style before and after the wall.</summary>
        public bool Flip;

        /// <summary>
        /// Flip turn: last hand entry → feet off. Open turn (butterfly, breaststroke, medley change of style): touch → feet off.
        /// Relay exchange: touch → feet of the next swimmer leave the block.
        /// </summary>
        public double? TurnTime;
        public double? UnderwaterTime;
        public int? Kicks;
        public double? LastStrokeGap;

        /// <summary>Times after the start signal: feet leave the wall (or the block, at an exchange), head breaks the surface.</summary>
        public double? Pushoff;
        public double? Breakout;

        /// <summary>
        /// (2.46.0) The time of the wall the events are timed from (its frame on the video; the official time where given): at an exchange
        /// the start signal of the next leg. Null: the wall has no time.
        /// </summary>
        public double? Touch;

        /// <summary>
        /// (2.46.0) A relay: the head of the next swimmer enters the water (E after the feet off the block, before the breakout), as the
        /// entry of the start; FlightTime from the feet off the block. Null: not marked, or not an exchange.
        /// </summary>
        public double? Entry;
        public double? FlightTime;

        /// <summary>(2.46.0) An event of the leg started at this exchange, from its signal (the touch): the leg's time of it.</summary>
        public double? LegTime(double? raceTime)
        {
            return raceTime.HasValue && Touch.HasValue ? raceTime.Value - Touch.Value : (double?)null;
        }
    }

    public class SwimComputed
    {
        public List<SwimRow> Rows = new List<SwimRow>();
        public List<SwimTurnComputed> Turns = new List<SwimTurnComputed>();

        /// <summary>The 50s of the race with the ΔΑΚ.</summary>
        public List<SwimBlock> Blocks = new List<SwimBlock>();

        /// <summary>Meters per pool unit (1 or 0.9144) and the label of the unit ("μ." or "yd").</summary>
        public double K = 1.0;
        public string Unit = SwimLang.T("μ.");

        /// <summary>(2.49.0) The place of a checkpoint in the pool (in yards the «15» of a length at the 15 m mark, 16.4 yd): SwimRace.Pos.</summary>
        public Func<double, double> Pos = d => d;

        /// <summary>(2.49.0) The label of a checkpoint («16.4» for the 15 m mark in yards): SwimRace.DLabel.</summary>
        public Func<double, string> Label = d => d.ToString(CultureInfo.InvariantCulture);
        /// <summary>First movement after the signal (marked on the video). The official reaction time of the
        /// touch pads corresponds to the block release (BlockTime).</summary>
        public double? ReactionTime;
        public double? BlockTime;
        public double? EntryTime;

        /// <summary>
        /// BlockTime is the official reaction time of the results (SwimRace.OfficialReaction, since 2026-10-19; since 2.9.5b always when
        /// there is one): the release from the block marked (BlockMarkTime, null: not marked); BlockMarkApart: the mark is farther from
        /// it than a frame and a half.
        /// </summary>
        public bool BlockOfficial;
        public double? BlockMarkTime;
        public bool BlockMarkApart;

        /// <summary>Flight: feet leave the block → the entry into the water (2.41.0: of the head; of the hands in an analysis of before).</summary>
        public double? FlightTime;
        public double? StartUnderwaterTime;
        public int? StartKicks;
        public double? FinishLastStrokeGap;

        /// <summary>Last 5 and last 15 units of the race.</summary>
        public double? FinishLast5;
        public double? FinishLast15;
        public int TotalPresses;
        public double? FinalTime;
        public double? AvgVel;

        /// <summary>Signal → head at 15 units.</summary>
        public double? Start15;

        /// <summary>Mean of the ΔΑΚ of the 50s.</summary>
        public double? AvgDak;

        /// <summary>Clean swimming averages, weighted by time and distance: Σcycles·60/Σtime, Σd/Σstrokes, Σd/Σcycles.</summary>
        public double? AvgSr;
        public double? AvgDps;
        public double? AvgSl;

        /// <summary>Marking problems and implausible values, to check on the video.</summary>
        public List<string> Warnings = new List<string>();

        /// <summary>Lists of event times (seconds after the start), sorted.</summary>
        public List<double> Strokes = new List<double>();
        public List<double> Kicks = new List<double>();
        public List<double> Breakouts = new List<double>();
        public List<double> FeetOff = new List<double>();
        public List<double> Entries = new List<double>();
        public List<double> Reactions = new List<double>();

        /// <summary>Reference used for the deltas (null if none or not the same event).</summary>
        public SwimReference Reference;
        public List<SwimSegment> ReferenceSegments = new List<SwimSegment>();
    }

    /// <summary>
    /// Local computation of the analysis, mirroring the Google Sheets backend (swimAnalyze_),
    /// so the panel shows the same numbers even when offline.
    /// </summary>
    public static class SwimCalculator
    {
        /// <summary>
        /// An official time stands for a mark this near to it at least (s), however fast the video (see Compute): the results have
        /// hundredths, the touch on the pad is between two frames.
        /// </summary>
        public const double OfficialNear = 0.015;

        /// <summary>
        /// (2.34.0) A count the analyst accepted as shown stands against the stroke marks when they come to give this much more or less
        /// (strokes): a whole stroke (with half strokes 1.0, the 0.75 for the counts with decimals); half a stroke is the same strokes
        /// seen at another moment of the cycle.
        /// </summary>
        public const double ConfirmedApart = 0.75;

        /// <summary>
        /// (2.34.0) The stroke length of the clean swimming from the speed and the rate: the length of the cycle = speed × 60 ÷ rate,
        /// the distance per stroke its half in freestyle and backstroke (speed = rate × length, the way race analyses define it). The
        /// metres over the strokes of the segment, with half strokes, take only 2.22 / 2.00 / 1.82 in 10 m (half a stroke in five is
        /// 10%); where the rate is the strokes over the time the two are the same number. The report of the Apps Script does it from
        /// 2.19.0 on: on only when the program has seen that script (SwimAnalysisManager.BackendSeen), so that the panel, the video
        /// and the PDF always show the same numbers.
        /// </summary>
        public static bool LengthFromRate;

        /// <summary>The first Apps Script whose report takes the stroke length from the speed and the rate (LengthFromRate).</summary>
        public static readonly Version LengthFromRateBackend = new Version(2, 19, 0);

        /// <summary>
        /// (2.22.0) A time of the video in whole milliseconds, never after it: the time the Google Sheet gets (SwimPayload). The numbers
        /// of the analysis (segments, speeds, the strokes of a segment, rates, turns, start, finish, the 50s) are computed from these
        /// times, so the panel, the graphics of the video and the report show the same numbers. Computed from the exact times of the
        /// frames, a segment or a turn could differ by a hundredth from the report, and a segment by half a stroke, at 29.97, 59.94 or
        /// 119.88 fps (their frames are not whole milliseconds). The times of the marks themselves stay those of their frames (what
        /// the video shows from a mark on starts at its frame): to the hundredth they are the same.
        /// </summary>
        public static double Ms(double seconds)
        {
            return Math.Floor(seconds * 1000.0 + 1e-6) / 1000.0;
        }

        private static double? Ms(double? seconds)
        {
            return seconds.HasValue ? (double?)Ms(seconds.Value) : null;
        }

        public static SwimComputed Compute(SwimRace race, SwimTiming timing, double strokeRounding)
        {
            SwimComputed result = new SwimComputed();
            if (race == null)
                return result;

            double k = race.K;
            result.K = k;
            result.Unit = race.Unit;
            result.Pos = race.Pos;
            result.Label = race.DLabel;

            if (race.Reference != null && race.Reference.Matches(race))
            {
                result.Reference = race.Reference;
                result.ReferenceSegments = Segments(race.Reference);
            }

            if (race.StartTimestamp == null || timing == null || !timing.IsValid)
            {
                foreach (int d in race.Checkpoints)
                {
                    SwimRow empty = new SwimRow { D = d, Style = SwimPresets.StyleAt(race, d) };
                    if (result.Reference != null)
                        empty.RefT = result.Reference.TimeAt(d);
                    result.Rows.Add(empty);
                }

                return result;
            }

            long origin = race.StartTimestamp.Value;
            Func<SwimMarkType, List<double>> times = type => race.Marks
                .Where(m => m.Type == type)
                .Select(m => timing.Seconds(m.Timestamp, origin))
                .OrderBy(t => t)
                .ToList();

            result.Strokes = times(SwimMarkType.Stroke);
            result.Kicks = times(SwimMarkType.Kick);
            result.Breakouts = times(SwimMarkType.Breakout);
            result.FeetOff = times(SwimMarkType.FeetOff);
            result.Entries = times(SwimMarkType.Entry);
            result.Reactions = times(SwimMarkType.Reaction);
            result.TotalPresses = result.Strokes.Count;

            // (2.22.0) The numbers below from the times in whole milliseconds (Ms), as the Google Sheet gets them; the lists of the
            // result and the times of the checkpoints keep the times of their frames.
            List<double> msStrokes = result.Strokes.Select(x => Ms(x)).ToList();
            List<double> msKicks = result.Kicks.Select(x => Ms(x)).ToList();
            List<double> msBreakouts = result.Breakouts.Select(x => Ms(x)).ToList();
            List<double> msFeetOff = result.FeetOff.Select(x => Ms(x)).ToList();
            List<double> msEntries = result.Entries.Select(x => Ms(x)).ToList();
            List<double> msReactions = result.Reactions.Select(x => Ms(x)).ToList();

            int pool = race.Pool <= 0 ? 50 : race.Pool;
            int distance = race.Distance;

            // Checkpoint times. The official time of the results (typed or from the link, since 2026-10-19) stands as it is at its
            // distance: since 2.9.5b always (the official splits are certain; until 2.9.5 a mark more than a frame and a half from it
            // kept its own time and the analysis showed a finish a tenth slower than the official one). The mark keeps its frame for the
            // video (MarkT); farther than a frame and a half it is shown apart (MarkApart: a mark on another frame, or the start off).
            // (At least 0.015 s: at 120 fps and more a frame and a half is less than the hundredth of the results and the touch.)
            Dictionary<int, double> official = race.OfficialTimes();
            double hsf = timing.HighSpeedFactor <= 0 ? 1.0 : timing.HighSpeedFactor;
            double frame = timing.FrameIntervalMilliseconds / hsf / 1000.0;
            double nearFrames = Math.Max(1.5 * frame, OfficialNear) + 1e-6;
            Dictionary<int, double> timeAt = new Dictionary<int, double>();
            for (int i = 0; i < race.Checkpoints.Count; i++)
            {
                SwimMark split = race.GetSplit(race.Checkpoints[i]);
                SwimRow row = new SwimRow();
                row.Index = i;
                row.D = race.Checkpoints[i];
                row.PrevD = i == 0 ? 0 : race.Checkpoints[i - 1];
                row.Style = SwimPresets.StyleAt(race, row.D);
                row.FrameSlack = frame > 0 ? frame / 2 : 0;
                if (split != null)
                {
                    row.T = timing.Seconds(split.Timestamp, origin);
                    row.Marked = true;
                    timeAt[row.D] = Ms(row.T.Value);
                }

                double typed;
                if (official.TryGetValue(row.D, out typed))
                {
                    row.OfficialTime = typed;
                    row.MarkApart = row.T.HasValue && Math.Abs(row.T.Value - typed) > nearFrames;
                    row.MarkT = row.T;
                    row.T = typed;
                    row.Official = true;
                    timeAt[row.D] = Ms(typed);
                }

                if (result.Reference != null)
                {
                    row.RefT = result.Reference.TimeAt(row.D);
                    if (row.T.HasValue && row.RefT.HasValue)
                        row.Delta = Ms(row.T.Value) - row.RefT.Value;
                }

                result.Rows.Add(row);
            }

            List<int> turnWalls = new List<int>();
            for (int w = pool; w < distance; w += pool)
                turnWalls.Add(w);

            // (2.9.5b) What is counted or timed on the video (the strokes of a segment, the turn from the touch to the feet off, the last
            // stroke before a wall) is between the times of the checkpoints on the video (OnVideo): since 2.32.0 the official ones where
            // typed, also when the mark is a little before or after (until 2.31.0 the frames of the marks).
            Dictionary<int, double> videoAt = new Dictionary<int, double>();
            foreach (SwimRow r in result.Rows)
            {
                if (!double.IsNaN(r.OnVideo))
                    videoAt[r.D] = Ms(r.OnVideo);
            }

            List<double> barriers = turnWalls.Where(w => videoAt.ContainsKey(w)).Select(w => videoAt[w]).OrderBy(t => t).ToList();
            bool hasStrokes = result.Strokes.Count > 0;

            double? lastT = null;
            foreach (SwimRow row in result.Rows)
            {
                double? tRow = Ms(row.T);
                double? tPrev = row.Index == 0 ? 0.0 : Ms(result.Rows[row.Index - 1].T);
                double? vPrev = row.Index == 0 ? 0.0 : double.IsNaN(result.Rows[row.Index - 1].OnVideo) ? (double?)null : Ms(result.Rows[row.Index - 1].OnVideo);
                double? vRow = double.IsNaN(row.OnVideo) ? (double?)null : Ms(row.OnVideo);
                int ppc = SwimPresets.PressesPerCycle(row.Style);
                int lastWall = (int)Math.Floor((row.PrevD + 1e-9) / pool) * pool;
                row.IsSwim = row.PrevD >= lastWall + 15;
                row.IsFree = row.IsSwim && row.D <= lastWall + pool - 5;
                // (2.49.0) The length of the segment in the pool: in yards from the 15 m mark (16.4 yd), else D − PrevD.
                double span = race.Pos(row.D) - race.Pos(row.PrevD);

                if (tRow.HasValue && tPrev.HasValue)
                {
                    row.SegTime = tRow.Value - tPrev.Value;
                    if (row.SegTime.Value > 0)
                    {
                        // Velocities in m/s (in 25 yd pools also in yd/s).
                        row.Vel = span * k / row.SegTime.Value;
                        if (race.IsYards)
                            row.VelYd = span / row.SegTime.Value;
                    }
                }

                if (row.T.HasValue)
                {
                    if (lastT.HasValue && row.T.Value <= lastT.Value)
                        result.Warnings.Add(string.Format(SwimLang.T("Ο χρόνος στα {0}{1} δεν είναι μεγαλύτερος από τον προηγούμενο."), race.DLabel(row.D), race.Unit));
                    lastT = row.T;
                }

                if (hasStrokes && vRow.HasValue && vPrev.HasValue)
                {
                    double nA = Round(Cumulative(msStrokes, barriers, vPrev.Value), strokeRounding);
                    double nB = Round(Cumulative(msStrokes, barriers, vRow.Value), strokeRounding);
                    row.Strokes = Math.Max(0, Round(nB - nA, strokeRounding > 0 ? strokeRounding : 0));

                    // Backstroke after the dive: the first pull is the one that brings the swimmer up (the breakout); the analysts'
                    // sheets count from the next one (their own stroke marks give one more than their sheets in the first segment).
                    if (row.Index == 0 && row.Style == "bk" && BackstrokeBreakoutPull && msStrokes[0] <= vRow.Value)
                        row.Strokes = Math.Max(0, row.Strokes.Value - 1);

                    // (2.11.0) The rate from the stroke times with whole cycles (in freestyle and backstroke from a hand to the same
                    // hand), so that a difference between the two arms does not change it.
                    row.SrExact = CycleRate(msStrokes, barriers, vPrev.Value, vRow.Value, ppc);

                    // (2.49.0) A pool in yards: the rate of the clean swimming from all the cycles of the length, from the wall (or the
                    // signal) to the next wall (16.4–20 yd: 1–2 strokes). Without the times of the two walls the one of the segment.
                    double wA = 0, wB;
                    if (race.IsYards && row.IsFree && (lastWall == 0 || videoAt.TryGetValue(lastWall, out wA)) && videoAt.TryGetValue(lastWall + pool, out wB))
                    {
                        double? lengthRate = CycleRate(msStrokes, barriers, wA, wB, ppc);
                        if (lengthRate.HasValue)
                        {
                            row.SrExact = lengthRate;
                            row.SrLength = true;
                        }
                    }
                }

                row.StrokesAuto = row.Strokes;

                // Strokes typed by the analyst for this segment.
                double typed;
                if (row.T.HasValue && race.StrokeCounts != null && race.StrokeCounts.TryGetValue(row.D, out typed))
                {
                    row.Strokes = typed;
                    row.StrokesTyped = true;
                }
                else if (row.T.HasValue && race.StrokeConfirmed != null && race.StrokeConfirmed.TryGetValue(row.D, out typed))
                {
                    // (2.34.0) A count he accepted as shown (Enter): the count of the marks stays, also half a stroke more or less after
                    // a later reading of the length (the rate from their times). A whole stroke more or less than what he saw and
                    // accepted: his count stands, as a typed one, and the data check says it.
                    if (!row.StrokesAuto.HasValue || Math.Abs(row.StrokesAuto.Value - typed) >= ConfirmedApart)
                    {
                        row.Strokes = typed;
                        row.StrokesTyped = true;
                        row.StrokesChanged = true;
                    }
                    else
                    {
                        row.StrokesConfirmed = Math.Abs(row.StrokesAuto.Value - typed) < 0.01;
                    }
                }

                // Stroke rate and length only in the clean swimming (15 m after the wall to 5 m before the next one),
                // like the race sheets of the Excel: in the last 5 m there is the glide and the start of the turn or of
                // the finish, and in the first 15 m the underwater phase, so the values there are not those of the swimming.
                if (row.IsFree && row.Strokes.HasValue && row.Strokes.Value > 0 && row.SegTime.HasValue && row.SegTime.Value > 0)
                {
                    double cycles = row.Strokes.Value / ppc;
                    row.Sr = cycles * 60.0 / row.SegTime.Value;
                    row.Dps = span * k / row.Strokes.Value;
                    row.Sl = span * k / cycles;

                    // (2.11.0) One rate: from the stroke times where the strokes of the segment are those of the times (not corrected by
                    // the analyst) and agree with them (the strokes the rate gives over the segment time within 0.75 of a stroke);
                    // otherwise strokes ÷ time (the correction of the analyst, presses missing or double). As the Apps Script.
                    // (2.49.0) The rate of the length (yards) while the strokes of the segment are those of the times (Apps Script 2.36.0).
                    if (row.SrLength ? LengthRateMatches(row.SrExact, row.Strokes.Value, row.StrokesAuto)
                        : RateMatches(row.SrExact, row.SegTime.Value, ppc, row.Strokes.Value, row.StrokesAuto))
                    {
                        row.Sr = row.SrExact;
                        row.SrFromTimes = true;
                    }

                    // (2.34.0) The length from the speed and the rate (with the rate from the strokes over the time: the same number).
                    if (LengthFromRate && row.Vel.HasValue && row.Sr.Value > 0)
                    {
                        row.Sl = row.Vel.Value * 60.0 / row.Sr.Value;
                        row.Dps = row.Sl.Value / ppc;
                    }
                }
            }

            // Clean swimming averages, weighted (a mean of the segment values would give the same weight to a 5 m and a 30 m segment).
            // (2.11.0) The rate from the rate of each segment (the one rate), the cycle length from the strokes.
            // (2.34.0, LengthFromRate) The cycles and the strokes of each segment from its rate: the length of the whole is then the
            // speed of the clean swimming over its rate, as in each segment.
            double sumRate = 0, sumCycles = 0, sumTime = 0, sumStrokes = 0, sumDistance = 0;
            foreach (SwimRow row in result.Rows.Where(r => r.Sr.HasValue))
            {
                int presses = SwimPresets.PressesPerCycle(row.Style);
                double cyclesOfRate = row.Sr.Value * row.SegTime.Value / 60.0;
                sumRate += cyclesOfRate;
                sumCycles += LengthFromRate ? cyclesOfRate : row.Strokes.Value / presses;
                sumTime += row.SegTime.Value;
                sumStrokes += LengthFromRate ? cyclesOfRate * presses : row.Strokes.Value;
                sumDistance += (race.Pos(row.D) - race.Pos(row.PrevD)) * k;
            }

            if (sumTime > 0)
                result.AvgSr = sumRate * 60.0 / sumTime;
            if (sumStrokes > 0)
                result.AvgDps = sumDistance / sumStrokes;
            if (sumCycles > 0)
                result.AvgSl = sumDistance / sumCycles;

            // Start.
            double firstWallT = barriers.Count > 0 ? barriers[0] : double.MaxValue;
            result.ReactionTime = First(msReactions, t => t > 0 && t < firstWallT);
            result.BlockTime = First(msFeetOff, t => t > 0 && t < firstWallT);

            // The official reaction time of the results (from the touch pads of the blocks, since 2026-10-19) is the release from the
            // block: since 2.9.5b it always stands, as the official splits (until 2.9.5 only where the mark was at it or there was none).
            if (race.OfficialReaction.HasValue && race.OfficialReaction.Value > 0)
            {
                result.BlockMarkApart = result.BlockTime.HasValue && Math.Abs(result.BlockTime.Value - race.OfficialReaction.Value) > nearFrames;
                result.BlockMarkTime = result.BlockTime;
                result.BlockTime = race.OfficialReaction.Value;
                result.BlockOfficial = true;
            }

            result.EntryTime = First(msEntries, t => t > 0 && t < firstWallT);

            // The flight on the video: from the release marked (else the official one) to the entry.
            double? release = result.BlockMarkTime ?? result.BlockTime;
            if (release.HasValue && result.EntryTime.HasValue && result.EntryTime.Value > release.Value)
                result.FlightTime = result.EntryTime.Value - release.Value;
            result.StartUnderwaterTime = First(msBreakouts, t => t > 0 && t < firstWallT);
            if (msKicks.Count > 0)
            {
                double fromT = result.EntryTime ?? 0;
                double to = result.StartUnderwaterTime ?? firstWallT;
                int kicks = msKicks.Count(t => t > fromT && t <= to);
                // (2.15.0) None there: not marked (e.g. kicks marked only in a turn), not 0.
                result.StartKicks = kicks > 0 ? (int?)kicks : null;
            }

            // Turns. The events of the video (feet off, breakout, last stroke, kicks) are found and timed from the walls' frames
            // (2.9.5b: OnVideo; the official time of a wall is for the times of the checkpoints).
            List<double> wallTimes = result.Rows
                .Where(r => !double.IsNaN(r.OnVideo) && IsWall(r.D, pool))
                .Select(r => Ms(r.OnVideo))
                .OrderBy(t => t)
                .ToList();

            foreach (int wall in turnWalls)
            {
                SwimTurnComputed turn = new SwimTurnComputed();
                turn.Wall = wall;
                result.Turns.Add(turn);

                // Relays: at the end of each leg the "turn" is the exchange, and the next swimmer may leave the block
                // a little before the touch (negative exchange time, allowed down to −0.03 s).
                turn.Exchange = race.Relay && distance % 4 == 0 && wall % (distance / 4) == 0;

                // Flip turn: freestyle or backstroke, same style before and after the wall. The others (butterfly,
                // breaststroke, medley change of style) are open turns, with a touch of the hands.
                string styleIn = SwimPresets.StyleAt(race, wall);
                string styleOut = SwimPresets.StyleAt(race, wall + pool);
                turn.StyleIn = styleIn;
                turn.StyleOut = styleOut;
                turn.Flip = !turn.Exchange && (styleIn == "fs" || styleIn == "bk") && styleOut == styleIn;

                double tIn, tOut;
                bool hasIn = timeAt.TryGetValue(wall - 5, out tIn);
                bool hasOut = timeAt.TryGetValue(wall + 15, out tOut);
                if (hasIn && hasOut)
                    turn.InOut = tOut - tIn;

                double tw;
                if (!timeAt.TryGetValue(wall, out tw))
                    continue;

                if (hasOut)
                    turn.Out15 = tOut - tw;
                if (hasIn)
                    turn.In5 = tw - tIn;

                double vw;
                if (!videoAt.TryGetValue(wall, out vw))
                    vw = tw;
                double nextT = First(wallTimes, t => t > vw + 1e-9) ?? double.MaxValue;
                double prevT = Last(wallTimes, t => t < vw - 1e-9) ?? 0;
                double fromT = turn.Exchange ? vw - 0.5 : vw;
                double? pushoff = First(msFeetOff, t => t > fromT && t < nextT);
                double? breakout = First(msBreakouts, t => t > vw && t < nextT);
                double? lastStroke = Last(msStrokes, t => t < vw && t > prevT);
                turn.Touch = vw;
                turn.Pushoff = pushoff;
                turn.Breakout = breakout;

                // (2.46.0) A relay: the leg of the next swimmer starts at the exchange as the race at the signal; the entry of his head
                // (E) after his feet leave the block, before his breakout (the first one there, as the start).
                if (turn.Exchange)
                {
                    double entryFrom = pushoff ?? fromT;
                    double entryTo = breakout ?? nextT;
                    turn.Entry = First(msEntries, t => t > entryFrom && t < entryTo);
                    if (turn.Entry.HasValue && pushoff.HasValue && turn.Entry.Value > pushoff.Value)
                        turn.FlightTime = turn.Entry.Value - pushoff.Value;
                }
                if (lastStroke.HasValue)
                    turn.LastStrokeGap = vw - lastStroke.Value;

                // Turn time: flip turn from the last hand entry, open turn and exchange from the touch, to the feet off.
                if (pushoff.HasValue)
                {
                    if (!turn.Flip)
                        turn.TurnTime = pushoff.Value - vw;
                    else if (lastStroke.HasValue)
                        turn.TurnTime = pushoff.Value - lastStroke.Value;
                }

                // (2.15.0) B − F, as the README and the technical analysis: without the push-off none (it took B − S before, another
                // measure, in the same column).
                if (breakout.HasValue && pushoff.HasValue)
                    turn.UnderwaterTime = breakout.Value - pushoff.Value;
                if (msKicks.Count > 0)
                {
                    double to = breakout ?? nextT;
                    turn.Kicks = msKicks.Count(t => t > vw && t <= to);
                }
            }

            // (2.15.0) 0 kicks in a turn only when kicks are marked in another turn (the analyst counted them: a breaststroke turn
            // without a dolphin kick); none marked in any turn (kicks marked only at the start): not counted, blank.
            if (!result.Turns.Any(x => x.Kicks.HasValue && x.Kicks.Value > 0))
            {
                foreach (SwimTurnComputed noKicks in result.Turns)
                    noKicks.Kicks = null;
            }

            // Finish.
            double tFinish;
            if (timeAt.TryGetValue(distance, out tFinish))
            {
                result.FinalTime = tFinish;
                double vFinish;
                if (!videoAt.TryGetValue(distance, out vFinish))
                    vFinish = tFinish;
                double? prevWall = Last(wallTimes, t => t < vFinish - 1e-9);
                double? lastStroke = Last(msStrokes, t => t < vFinish && (!prevWall.HasValue || t > prevWall.Value));
                if (lastStroke.HasValue)
                    result.FinishLastStrokeGap = vFinish - lastStroke.Value;

                double t5, t15;
                if (timeAt.TryGetValue(distance - 5, out t5))
                    result.FinishLast5 = tFinish - t5;
                if (timeAt.TryGetValue(distance - 15, out t15))
                    result.FinishLast15 = tFinish - t15;
                if (tFinish > 0)
                    result.AvgVel = distance * k / tFinish;
            }

            double tStart15;
            if (timeAt.TryGetValue(15, out tStart15))
                result.Start15 = tStart15;

            result.Blocks = Blocks50(race, result, pool, k);
            List<double> daks = result.Blocks.Where(b => b.Dak.HasValue).Select(b => b.Dak.Value).ToList();
            if (daks.Count > 0)
                result.AvgDak = daks.Average();

            CheckPlausibility(race, result, pool);
            return result;
        }

        /// <summary>
        /// The 50s of the race with the ΔΑΚ, like swimBlocks50_ of the Google Sheet backend.
        /// </summary>
        private static List<SwimBlock> Blocks50(SwimRace race, SwimComputed result, int pool, double k)
        {
            List<SwimBlock> blocks = new List<SwimBlock>();
            Dictionary<int, SwimRow> byD = new Dictionary<int, SwimRow>();
            foreach (SwimRow r in result.Rows)
                byD[r.D] = r;

            for (int b = 0; b + 50 <= race.Distance; b += 50)
            {
                int e = b + 50;
                SwimRow re;
                if (!byD.TryGetValue(e, out re))
                    continue;

                SwimRow rs = null;
                if (b > 0)
                    byD.TryGetValue(b, out rs);

                SwimBlock block = new SwimBlock { From = b, To = e, Style = SwimPresets.StyleAt(race, e) };
                if (re.T.HasValue && (b == 0 || (rs != null && rs.T.HasValue)))
                    block.Time = Ms(re.T.Value) - (b == 0 ? 0 : Ms(rs.T.Value));

                int from = b, to = e;
                List<SwimRow> inBlock = result.Rows.Where(r => r.PrevD >= from && r.D <= to).ToList();
                // (2.15.0) The strokes of the 50 (and its Swolf) only when every segment of it has them: a checkpoint without a time
                // gave half of the 50 as the whole (Swolf 62 → 43.5).
                if (inBlock.Count > 0 && inBlock.All(r => r.Strokes.HasValue))
                    block.Strokes = inBlock.Sum(r => r.Strokes.Value);
                if (block.Time.HasValue && block.Strokes.HasValue)
                    block.Swolf = block.Time.Value + block.Strokes.Value;
                if (block.Time.HasValue && block.Time.Value > 0)
                {
                    block.Vel = 50 * k / block.Time.Value;
                    if (race.IsYards)
                        block.VelYd = 50 / block.Time.Value;
                }

                // ΔΑΚ: for every length of the 50, from +15 to the wall ((2.49.0) in yards from the 15 m mark, 16.4 yd).
                double sumStrokes = 0, sumTime = 0;
                double sumWidth = 0;
                bool ok = true, any = false;
                for (int w = b; w < e; w += pool)
                {
                    SwimRow a15, aw;
                    if (!byD.TryGetValue(w + 15, out a15) || !byD.TryGetValue(Math.Min(w + pool, e), out aw) ||
                        !a15.T.HasValue || !aw.T.HasValue || aw.D <= a15.D)
                    {
                        ok = false;
                        break;
                    }

                    int d0 = a15.D, d1 = aw.D;
                    // (2.15.0) Every segment of the window with its strokes (else the ΔΑΚ of part of it).
                    List<SwimRow> window = result.Rows.Where(x => x.PrevD >= d0 && x.D <= d1).ToList();
                    if (window.Count == 0 || window.Any(x => !x.Strokes.HasValue))
                    {
                        ok = false;
                        break;
                    }

                    foreach (SwimRow r in window)
                    {
                        if (r.Strokes.HasValue)
                        {
                            any = true;
                            sumStrokes += r.Strokes.Value;
                        }
                    }

                    sumTime += Ms(aw.T.Value) - Ms(a15.T.Value);
                    sumWidth += race.Pos(d1) - race.Pos(d0);
                }

                if (ok && any && sumWidth > 0)
                {
                    block.Dak = (sumStrokes + sumTime) / (sumWidth * k / 10.0);
                    if (race.IsYards)
                        block.DakYd = (sumStrokes + sumTime) / (sumWidth / 10.0);
                }

                // Clean swimming of the 50, weighted ((2.11.0) the rate from the rate of each segment).
                double rate = 0, cycles = 0, time = 0, strokes = 0, meters = 0;
                foreach (SwimRow r in inBlock.Where(x => x.Sr.HasValue))
                {
                    int presses = SwimPresets.PressesPerCycle(r.Style);
                    double cyclesOfRate = r.Sr.Value * r.SegTime.Value / 60.0;
                    rate += cyclesOfRate;
                    cycles += LengthFromRate ? cyclesOfRate : r.Strokes.Value / presses;
                    time += r.SegTime.Value;
                    strokes += LengthFromRate ? cyclesOfRate * presses : r.Strokes.Value;
                    meters += (race.Pos(r.D) - race.Pos(r.PrevD)) * k;
                }

                if (time > 0)
                    block.Sr = rate * 60.0 / time;
                if (strokes > 0)
                    block.Dps = meters / strokes;
                if (cycles > 0)
                    block.Sl = meters / cycles;

                blocks.Add(block);
            }

            return blocks;
        }

        /// <summary>
        /// Average velocity of the reference between its consecutive known times (from the start signal at 0 m).
        /// </summary>
        public static List<SwimSegment> Segments(SwimReference reference)
        {
            List<SwimSegment> segments = new List<SwimSegment>();
            int d0 = 0;
            double t0 = 0;
            int pool = reference.Pool <= 0 ? 50 : reference.Pool;
            bool yards = reference.PoolUnit == SwimRace.UnitYards;
            double k = yards ? SwimRace.Yard : 1.0;
            foreach (SwimReferenceSplit s in reference.Times.OrderBy(x => x.D))
            {
                if (s.D > d0 && s.T > t0)
                {
                    // (2.49.0) In yards from the 15 m mark (16.4 yd).
                    double span = SwimRace.PosIn(pool, yards, s.D) - SwimRace.PosIn(pool, yards, d0);
                    segments.Add(new SwimSegment { D0 = d0, D1 = s.D, V = span * k / (s.T - t0), Free = IsFreeSegment(d0, s.D, pool) });
                    d0 = s.D;
                    t0 = s.T;
                }
            }

            return segments;
        }

        /// <summary>
        /// Clean swimming segment: from at least 15 m after a wall to at least 5 m before the next one.
        /// </summary>
        public static bool IsFreeSegment(int d0, int d1, int pool)
        {
            if (pool <= 0 || d1 <= d0)
                return false;

            int lastWall = (int)Math.Floor((d0 + 1e-9) / pool) * pool;
            return d0 >= lastWall + 15 && d1 <= lastWall + pool - 5;
        }

        /// <summary>
        /// Number of stroke presses since the last marked checkpoint (live counter for the current segment).
        /// </summary>
        public static int PressesSinceLastSplit(SwimComputed computed)
        {
            // From the last checkpoint marked (not one with an official time only: it is still to mark), at the frame of its mark.
            double lastSplit = 0;
            foreach (SwimRow row in computed.Rows)
            {
                if (row.Marked && row.T.HasValue && row.OnVideo > lastSplit)
                    lastSplit = row.OnVideo;
            }

            return computed.Strokes.Count(t => t > lastSplit);
        }

        public static bool IsWall(int d, int pool)
        {
            return pool > 0 && d % pool == 0;
        }

        #region Plausibility checks
        // Wide limits on purpose: they catch marking errors (a missed or a double press, a split on the wrong
        // checkpoint, a wrong slow motion factor), not a slow or a fast swimmer.
        private const double MinVelocity = 0.4;
        private const double MaxCleanVelocity = 2.7;
        private const double MaxVelocity = 3.4;
        private const double MinSr = 15;
        private const double MaxSr = 80;

        private class StrokeInterval
        {
            public string Style;
            public double A;
            public double B;
        }

        private static void CheckPlausibility(SwimRace race, SwimComputed result, int pool)
        {
            // A wrong slow motion factor scales all the times: one warning instead of one per value.
            if (CheckTimeScale(result))
                return;

            CheckStart(result);
            CheckVelocities(result);
            CheckStrokeRates(result);
            CheckConfirmedStrokes(result);
            CheckStrokeIntervals(result);
            CheckTurns(result);
            CheckBreakouts(result, pool);
            CheckCleanSegments(race, result, pool);
        }

        /// <summary>
        /// Start events in their natural order: first movement → block release → entry (2.41.0: of the head) → breakout.
        /// The block release is what the touch pads give as the official reaction time (about 0.55–0.95 s).
        /// </summary>
        private static void CheckStart(SwimComputed result)
        {
            string[] names = { SwimLang.T("η αντίδραση"), SwimLang.T("η αποδέσμευση από τον βατήρα"), SwimLang.T("η είσοδος στο νερό"), SwimLang.T("η έξοδος από το νερό") };
            string[] after = { SwimLang.T("την αντίδραση"), SwimLang.T("την αποδέσμευση από τον βατήρα"), SwimLang.T("την είσοδο στο νερό"), SwimLang.T("την έξοδο από το νερό") };
            double?[] times = { result.ReactionTime, result.BlockTime, result.EntryTime, result.StartUnderwaterTime };
            int previous = -1;
            for (int i = 0; i < times.Length; i++)
            {
                if (!times[i].HasValue)
                    continue;

                if (previous >= 0 && times[i].Value <= times[previous].Value)
                {
                    result.Warnings.Add(Format(SwimLang.T("Εκκίνηση: {0} ({1:0.00} s) πρέπει να είναι μετά {2} ({3:0.00} s). Έλεγξε τα σημάδια."),
                        names[i], times[i].Value, after[previous], times[previous].Value));
                }

                previous = i;
            }

            if (result.BlockTime.HasValue && (result.BlockTime.Value < 0.35 || result.BlockTime.Value > 1.3))
            {
                result.Warnings.Add(Format(SwimLang.T("Εκκίνηση: αποδέσμευση από τον βατήρα στα {0:0.00} s από το σήμα (συνήθως 0.55–0.95 s). Έλεγξε το καρέ του σήματος εκκίνησης."),
                    result.BlockTime.Value));
            }
        }

        private static bool CheckTimeScale(SwimComputed result)
        {
            List<double> clean = result.Rows.Where(r => r.IsFree && r.Vel.HasValue).Select(r => r.Vel.Value).ToList();
            if (clean.Count < 2)
                return false;

            double median = Median(clean);
            if (median >= 0.6 && median <= 2.6)
                return false;

            result.Warnings.Add(Format(SwimLang.T("Η ταχύτητα κολύμβησης βγαίνει {0:0.00} m/s (διάμεσος): δεν είναι ρεαλιστική. Έλεγξε τον συντελεστή αργής κίνησης (high speed) του βίντεο και ότι τα περάσματα είναι στα σωστά σημεία."), median));
            return true;
        }

        private static void CheckVelocities(SwimComputed result)
        {
            List<string> found = new List<string>();
            foreach (SwimRow row in result.Rows)
            {
                double max = row.IsFree ? MaxCleanVelocity : MaxVelocity;
                if (row.Vel.HasValue && (row.Vel.Value < MinVelocity || row.Vel.Value > max))
                    found.Add(Format("{0}–{1}{2} ({3:0.00} m/s)", result.Label(row.PrevD), result.Label(row.D), result.Unit, row.Vel.Value));
            }

            if (found.Count > 0)
                result.Warnings.Add(SwimLang.T("Μη ρεαλιστική ταχύτητα στο τμήμα ") + Join(found) + SwimLang.T(": έλεγξε τα δύο περάσματα του τμήματος."));
        }

        private static void CheckStrokeRates(SwimComputed result)
        {
            List<string> found = result.Rows
                .Where(r => r.Sr.HasValue && (r.Sr.Value < MinSr || r.Sr.Value > MaxSr))
                .Select(r => Format("{0}–{1}{2} ({3:0.0})", result.Label(r.PrevD), result.Label(r.D), result.Unit, r.Sr.Value))
                .ToList();
            if (found.Count > 0)
                result.Warnings.Add(SwimLang.T("Συχνότητα εκτός ορίων (15–80 κύκλοι/λεπτό) στο τμήμα ") + Join(found) + SwimLang.T(": έλεγξε τα πατήματα χεριάς και τα περάσματα."));

            // Cycle length of each style. In freestyle and backstroke every hand entry is one press (two per cycle):
            // one press per cycle doubles the length.
            foreach (IGrouping<string, SwimRow> group in result.Rows.Where(r => r.Sl.HasValue).GroupBy(r => r.Style))
            {
                int ppc = SwimPresets.PressesPerCycle(group.Key);
                double cycles = group.Sum(r => r.Strokes.Value / ppc);
                double distance = group.Sum(r => (result.Pos(r.D) - result.Pos(r.PrevD)) * result.K);
                if (cycles <= 0)
                    continue;

                double sl = distance / cycles;
                if (sl > 3.4)
                {
                    result.Warnings.Add(Format(SwimLang.T("Μήκος κύκλου {0:0.00} m ({1}): πολύ μεγάλο. {2}"), sl, StyleName(group.Key),
                        ppc == 2 ? SwimLang.T("Στο ελεύθερο και στο ύπτιο πατάς σε κάθε είσοδο χεριού (δύο πατήματα ανά κύκλο).") : SwimLang.T("Μήπως λείπουν πατήματα χεριάς;")));
                }
                else if (sl < 0.9)
                {
                    result.Warnings.Add(Format(SwimLang.T("Μήκος κύκλου {0:0.00} m ({1}): πολύ μικρό. Μήπως υπάρχουν διπλά πατήματα χεριάς;"), sl, StyleName(group.Key)));
                }
            }
        }

        /// <summary>
        /// (2.34.0) The strokes of a segment the analyst accepted, where the stroke marks now give a whole stroke more or less (the length
        /// was read again, a stroke added or deleted): his count stands and he is asked to look at the segment.
        /// </summary>
        private static void CheckConfirmedStrokes(SwimComputed result)
        {
            List<string> found = result.Rows
                .Where(r => r.StrokesChanged && r.Strokes.HasValue)
                .Select(r => r.StrokesAuto.HasValue
                    ? Format(SwimLang.T("{0}–{1}{2} (δέχτηκες {3:0.##}, τα σημάδια δίνουν {4:0.##})"), result.Label(r.PrevD), result.Label(r.D), result.Unit, r.Strokes.Value, r.StrokesAuto.Value)
                    : Format(SwimLang.T("{0}–{1}{2} (δέχτηκες {3:0.##}, δεν υπάρχουν πια σημάδια χεριών)"), result.Label(r.PrevD), result.Label(r.D), result.Unit, r.Strokes.Value))
                .ToList();
            if (found.Count > 0)
                result.Warnings.Add(SwimLang.T("Χεριές: τα σημάδια άλλαξαν μετά τον αριθμό που δέχτηκες στο τμήμα ") + Join(found) +
                    SwimLang.T(". Ισχύει ο αριθμός που δέχτηκες: δες το τμήμα και κάνε διπλό κλικ στις χεριές του."));
        }

        /// <summary>
        /// A missed stroke press gives an interval about twice the usual one and a double press a very short one.
        /// Checked in the clean swimming only (no underwater phase, no glide into the wall), against the median
        /// interval of the same style.
        /// </summary>
        private static void CheckStrokeIntervals(SwimComputed result)
        {
            // Windows of clean swimming (contiguous clean segments of the same style are merged).
            List<double> windowStart = new List<double>();
            List<double> windowEnd = new List<double>();
            List<string> windowStyle = new List<string>();
            foreach (SwimRow row in result.Rows)
            {
                if (!row.IsFree || !row.T.HasValue || row.Index == 0)
                    continue;

                double? t0 = result.Rows[row.Index - 1].T;
                if (!t0.HasValue || row.T.Value <= t0.Value)
                    continue;

                int n = windowEnd.Count;
                if (n > 0 && Math.Abs(windowEnd[n - 1] - t0.Value) < 1e-9 && windowStyle[n - 1] == row.Style)
                {
                    windowEnd[n - 1] = row.T.Value;
                }
                else
                {
                    windowStart.Add(t0.Value);
                    windowEnd.Add(row.T.Value);
                    windowStyle.Add(row.Style);
                }
            }

            List<StrokeInterval> intervals = new List<StrokeInterval>();
            List<double> s = result.Strokes;
            for (int j = 0; j + 1 < s.Count; j++)
            {
                for (int k = 0; k < windowStart.Count; k++)
                {
                    if (s[j] >= windowStart[k] - 1e-9 && s[j + 1] <= windowEnd[k] + 1e-9)
                    {
                        intervals.Add(new StrokeInterval { Style = windowStyle[k], A = s[j], B = s[j + 1] });
                        break;
                    }
                }
            }

            List<string> missed = new List<string>();
            List<string> doubled = new List<string>();
            Dictionary<string, double> medians = new Dictionary<string, double>();
            foreach (IGrouping<string, StrokeInterval> group in intervals.GroupBy(x => x.Style))
            {
                List<double> durations = group.Select(x => x.B - x.A).ToList();
                if (durations.Count < 6)
                    continue;

                double median = Median(durations);
                if (median <= 0)
                    continue;
                medians[group.Key] = median;

                foreach (StrokeInterval x in group)
                {
                    double d = x.B - x.A;
                    if (d > 1.75 * median)
                        missed.Add(Format("{0:0.00}–{1:0.00} s", x.A, x.B));
                    else if (d < 0.4 * median)
                        doubled.Add(Format("{0:0.00} s", x.B));
                }
            }

            // (2.15.0) The edges of the clean swimming too: from its start (+15) to the first stroke and from the last stroke to its end
            // (−5) no more than a stroke and a bit (strokes read from a click after the 15 m, or none placed where the image was lost,
            // made a segment short of strokes with no warning).
            List<string> edges = new List<string>();
            for (int k = 0; k < windowStart.Count; k++)
            {
                double median;
                if (!medians.TryGetValue(windowStyle[k], out median))
                    continue;

                List<double> inside = s.Where(t => t >= windowStart[k] - 1e-9 && t <= windowEnd[k] + 1e-9).ToList();
                double head = inside.Count > 0 ? inside[0] - windowStart[k] : windowEnd[k] - windowStart[k];
                double tail = inside.Count > 0 ? windowEnd[k] - inside[inside.Count - 1] : 0;
                if (head > 1.75 * median)
                    edges.Add(Format("{0:0.00}–{1:0.00} s", windowStart[k], inside.Count > 0 ? inside[0] : windowEnd[k]));
                if (tail > 1.75 * median)
                    edges.Add(Format("{0:0.00}–{1:0.00} s", inside[inside.Count - 1], windowEnd[k]));
            }

            if (edges.Count > 0)
                result.Warnings.Add(SwimLang.T("Χεριές: χωρίς πατήματα στην αρχή ή στο τέλος της καθαρής κολύμβησης στα ") + Join(edges) +
                    SwimLang.T(" (περισσότερο από μια χεριά): μήπως λείπουν χεριές σε αυτό το τμήμα;"));
            if (missed.Count > 0)
                result.Warnings.Add(SwimLang.T("Χεριές: μεγάλο κενό ανάμεσα σε δύο πατήματα στα ") + Join(missed) + SwimLang.T(" (σχεδόν διπλάσιο από το συνηθισμένο): μήπως λείπει ένα πάτημα;"));
            if (doubled.Count > 0)
                result.Warnings.Add(SwimLang.T("Χεριές: πολύ κοντινά πατήματα στα ") + Join(doubled) + SwimLang.T(": μήπως διπλό πάτημα;"));
        }

        /// <summary>
        /// Turn time is about 1.0–2.1 s in a flip turn (from the last hand entry) and 0.9–1.5 s in an open turn (from the
        /// touch); an exchange is usually 0.1–0.5 s. A much longer time means a split on the wrong checkpoint (the wall
        /// time is not the wall), a missing last stroke press before a flip turn or a missing feet off mark at this wall.
        /// </summary>
        private static void CheckTurns(SwimComputed result)
        {
            List<string> found = new List<string>();
            foreach (SwimTurnComputed turn in result.Turns)
            {
                string name = (turn.Exchange ? SwimLang.T("αλλαγή ") : SwimLang.T("στροφή ")) + turn.Wall.ToString(CultureInfo.InvariantCulture) + result.Unit;
                if (turn.TurnTime.HasValue && turn.TurnTime.Value > (turn.Exchange ? 1.5 : (turn.Flip ? 3.0 : 2.5)))
                    found.Add(Format(SwimLang.T("{0}: χρόνος {1:0.00} s"), name, turn.TurnTime.Value));
                else if (turn.UnderwaterTime.HasValue && turn.UnderwaterTime.Value > 12)
                    found.Add(Format(SwimLang.T("{0}: υποβρύχια {1:0.00} s"), name, turn.UnderwaterTime.Value));
            }

            if (found.Count > 0)
                result.Warnings.Add(SwimLang.T("Στροφές: ") + Join(found) + SwimLang.T(". Έλεγξε την επαφή στον τοίχο (μήπως το πέρασμα γράφτηκε σε άλλο σημείο), την τελευταία χεριά πριν την ανάποδη στροφή, την αποκόλληση και την έξοδο."));

            // Flip turns are timed from the last hand entry: without the last press the gap to the wall is one stroke longer.
            List<SwimTurnComputed> flips = result.Turns.Where(x => x.Flip && x.LastStrokeGap.HasValue).ToList();
            if (flips.Count < 3)
                return;

            double usual = Median(flips.Select(x => x.LastStrokeGap.Value).ToList());
            List<string> gaps = flips
                .Where(x => x.LastStrokeGap.Value > 1.6 * usual && x.LastStrokeGap.Value - usual > 0.35)
                .Select(x => Format("{0}{1} ({2:0.00} s)", x.Wall, result.Unit, x.LastStrokeGap.Value))
                .ToList();
            if (gaps.Count > 0)
            {
                result.Warnings.Add(Format(SwimLang.T("Ανάποδες στροφές: η τελευταία χεριά είναι πολύ πριν τον τοίχο στα {0}, ενώ συνήθως {1:0.00} s. Μήπως λείπει το πάτημα της τελευταίας χεριάς; Από αυτή μετράει ο χρόνος στροφής."),
                    Join(gaps), usual));
            }
        }

        /// <summary>
        /// The head must break the surface within 15 m of the start and of each turn. A breakout after the checkpoint
        /// of +15 m is a marking error (or a disqualification), and the next segment would not be clean swimming.
        /// </summary>
        private static void CheckBreakouts(SwimComputed result, int pool)
        {
            List<int> walls = new List<int> { 0 };
            List<double?> breakouts = new List<double?> { result.StartUnderwaterTime };
            List<string> names = new List<string> { SwimLang.T("εκκίνηση") };
            foreach (SwimTurnComputed turn in result.Turns)
            {
                walls.Add(turn.Wall);
                breakouts.Add(turn.Breakout);
                names.Add((turn.Exchange ? SwimLang.T("αλλαγή ") : SwimLang.T("στροφή ")) + turn.Wall.ToString(CultureInfo.InvariantCulture) + result.Unit);
            }

            List<string> found = new List<string>();
            for (int i = 0; i < walls.Count; i++)
            {
                if (!breakouts[i].HasValue)
                    continue;

                int wall = walls[i];
                SwimRow row = result.Rows.FirstOrDefault(r => r.D >= wall + 15 && r.D < wall + pool && r.T.HasValue);
                if (row != null && breakouts[i].Value > row.T.Value + 0.1)
                    found.Add(Format(SwimLang.T("{0}: {1:0.00} s, μετά το πέρασμα των {2}{3} ({4:0.00} s)"), names[i], breakouts[i].Value, result.Label(row.D), result.Unit, row.T.Value));
            }

            if (found.Count > 0)
            {
                // (2.49.0) In a pool in yards the «15» is the 15 m mark (16.4 yd).
                string after = SwimLang.T("Έξοδος από το νερό μετά τα 15");
                if (result.Label(15) != "15")
                    after = SwimRace.Mark15In(after);
                result.Warnings.Add(after + result.Unit + " (" + Join(found) + SwimLang.T("). Έλεγξε το σημάδι εξόδου: το επόμενο τμήμα μετράει ως καθαρή κολύμβηση."));
            }
        }

        /// <summary>
        /// Stroke rate and length need at least one segment between +15 m and −5 m of the walls in every length.
        /// </summary>
        private static void CheckCleanSegments(SwimRace race, SwimComputed result, int pool)
        {
            if (result.Strokes.Count == 0 || pool < 25 || race.Distance <= 0)
                return;

            List<string> lengths = new List<string>();
            for (int wall = 0; wall < race.Distance; wall += pool)
            {
                int end = Math.Min(wall + pool, race.Distance);
                if (!result.Rows.Any(r => r.IsFree && r.PrevD >= wall && r.D <= end))
                    lengths.Add(Format("{0}–{1}{2}", wall, end, result.Unit));
            }

            if (lengths.Count > 0)
            {
                // (2.49.0) In a pool in yards the «+15» at the 15 m mark (16.4 yd).
                result.Warnings.Add(Format(race.Mark15Text(SwimLang.T("Δεν υπάρχει τμήμα καθαρής κολύμβησης {0} {1}, οπότε εκεί δεν βγαίνουν συχνότητα και μήκος χεριάς. Χρειάζονται δύο σημεία ελέγχου ανάμεσα στα +15 και −5 από τους τοίχους (π.χ. {2} και {3}{4}).")),
                    lengths.Count == 1 ? SwimLang.T("στο μήκος") : SwimLang.T("στα μήκη"), Join(lengths), race.DLabel(15), pool - 5, result.Unit));
            }
        }

        private static string Format(string format, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }

        /// <summary>
        /// The first items of a list, so a warning stays short.
        /// </summary>
        private static string Join(List<string> items)
        {
            const int max = 3;
            string text = string.Join(", ", items.Take(max).ToArray());
            if (items.Count > max)
                text += Format(SwimLang.T(" και {0} ακόμη"), items.Count - max);

            return text;
        }

        private static double Median(List<double> values)
        {
            if (values.Count == 0)
                return 0;

            List<double> sorted = values.OrderBy(v => v).ToList();
            int mid = sorted.Count / 2;
            return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
        }

        private static string StyleName(string style)
        {
            int i = Array.IndexOf(SwimPresets.Styles, style);
            if (i < 0 || i >= SwimPresets.StyleNames.Length)
                return style;

            string name = SwimPresets.StyleNames[i];
            int p = name.IndexOf(" (", StringComparison.Ordinal);
            return (p > 0 ? name.Substring(0, p) : name).ToLowerInvariant();
        }
        #endregion

        private static double Round(double x, double step)
        {
            // Same rounding as the sheet (JavaScript Math.round: halves away from zero for these positive values).
            if (step <= 0)
                return Math.Round(x * 100, MidpointRounding.AwayFromZero) / 100;

            return Math.Round(x / step + 1e-9, MidpointRounding.AwayFromZero) * step;
        }

        private static int UpperBound(List<double> sorted, double t)
        {
            int lo = 0;
            int hi = sorted.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (sorted[mid] <= t)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }

        /// <summary>
        /// (2.11.0) Stroke rate (cycles/min) from the stroke times in [from, to]: the mean time of a whole cycle, from a press to the
        /// ppc-th next one (in freestyle and backstroke the same hand), with no wall in between. Null without a whole cycle.
        /// </summary>
        public static double? CycleRate(List<double> strokes, List<double> barriers, double from, double to, int ppc)
        {
            double sum = 0;
            int count = 0;
            for (int j = 0; j + ppc < strokes.Count; j++)
            {
                double a = strokes[j];
                double b = strokes[j + ppc];
                if (a < from - 1e-9)
                    continue;
                if (b > to + 1e-9)
                    break;
                if (HasBarrier(barriers, a, b))
                    continue;
                sum += b - a;
                count++;
            }

            return count > 0 && sum > 0 ? 60.0 * count / sum : (double?)null;
        }

        /// <summary>
        /// (2.49.0) A pool in yards: the rate of all the cycles of the length stands while the strokes of the segment are those of the times
        /// (within 0.25: not corrected by the analyst). As swimSrLengthMatches_ of the Apps Script 2.36.0.
        /// </summary>
        public static bool LengthRateMatches(double? rate, double strokes, double? auto)
        {
            return rate.HasValue && !double.IsNaN(rate.Value) && !double.IsInfinity(rate.Value) && rate.Value > 0 && strokes > 0 && auto.HasValue &&
                Math.Abs(strokes - auto.Value) <= 0.25;
        }

        /// <summary>
        /// (2.11.0) The rate from the stroke times stands for the segment: its strokes are those of the times (auto, within 0.25: not
        /// corrected) and the rate gives them over the segment time within 0.75 of a stroke.
        /// </summary>
        public static bool RateMatches(double? rate, double segTime, int ppc, double strokes, double? auto)
        {
            return rate.HasValue && !double.IsNaN(rate.Value) && segTime > 0 && strokes > 0 && auto.HasValue &&
                Math.Abs(strokes - auto.Value) <= 0.25 && Math.Abs(rate.Value * segTime / 60.0 * ppc - strokes) <= 0.75;
        }

        private static bool HasBarrier(List<double> barriers, double a, double b)
        {
            foreach (double x in barriers)
            {
                if (x > a && x < b)
                    return true;
            }

            return false;
        }

        /// <summary>The first pull of backstroke after the dive is not counted, as in the analysts' sheets (tests).</summary>
        internal static bool BackstrokeBreakoutPull = true;

        /// <summary>
        /// Cumulative stroke count at time t, interpolated between two presses (gives the half strokes at
        /// checkpoints). No interpolation across a wall: the swimmer is turning / underwater there.
        /// </summary>
        private static double Cumulative(List<double> strokes, List<double> barriers, double t)
        {
            int k = UpperBound(strokes, t);
            if (k == 0 || k == strokes.Count)
                return k;

            double a = strokes[k - 1];
            double b = strokes[k];
            if (b <= a || HasBarrier(barriers, a, b))
                return k;

            return k + (t - a) / (b - a);
        }

        private static double? First(List<double> list, Func<double, bool> predicate)
        {
            foreach (double x in list)
            {
                if (predicate(x))
                    return x;
            }

            return null;
        }

        private static double? Last(List<double> list, Func<double, bool> predicate)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (predicate(list[i]))
                    return list[i];
            }

            return null;
        }
    }
}
