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
    /// (2.54.0) The technique analysis of swimming (a training video of swims of 25 m, SwimRace.SwimTest): the comparison of each swim with
    /// another one (of this video, or kept on this computer: SwimTestLibrary) and the keeping of the swims of the analysis for the comparisons
    /// of the next ones (the same swimmer another day, or another swimmer).
    /// </summary>
    public partial class SwimAnalysisManager
    {
        /// <summary>The comparison of a swim (null: none): its numbers go with the analysis (the report is the same from any computer).</summary>
        public void SetSwimCompare(SwimTechPhase phase, SwimTestSnapshot snapshot)
        {
            if (Race == null || phase == null || !phase.SwimTest)
                return;

            if (snapshot == null)
            {
                if (Race.SwimTestCompare == null || !Race.SwimTestCompare.Remove(phase.Id))
                    return;
                if (Race.SwimTestCompare.Count == 0)
                    Race.SwimTestCompare = null;
                Status(phase.Title + SwimLang.T(": χωρίς σύγκριση."), false);
            }
            else
            {
                if (Race.SwimTestCompare == null)
                    Race.SwimTestCompare = new Dictionary<string, SwimTestSnapshot>();
                Race.SwimTestCompare[phase.Id] = snapshot.Copy();
                Status(phase.Title + SwimLang.T(": σύγκριση με ") + snapshot.Label(Race) + ".", false);
            }

            Changed(false);
            RefreshOverlay();
        }

        /// <summary>
        /// The swims a swim can be compared with: the other swims of this analysis, then the ones kept on this computer of the same style (the
        /// same swimmer first, the latest first), never itself. keepFirst: the swims of this analysis are kept first (the list opens).
        /// </summary>
        public List<SwimTestSnapshot> SwimCompareCandidates(SwimTechPhase phase, bool keepFirst)
        {
            List<SwimTestSnapshot> list = new List<SwimTestSnapshot>();
            if (Race == null || phase == null || !phase.SwimTest)
                return list;

            if (keepFirst)
                KeepSwimTests();

            string own = Race.Id + "|" + phase.Id;
            foreach (SwimTechPhase p in TechPhases.Where(x => x.SwimTest && x.Id != phase.Id && x.Swim != null && x.Swim.Final.HasValue))
            {
                SwimTestSnapshot s = SwimTestSnapshot.Of(Race, p);
                if (s != null)
                    list.Add(s);
            }

            string prefix = Race.Id + "|";
            List<SwimTestSnapshot> kept = SwimTestLibrary.All()
                .Where(s => s != null && s.Key != own && !s.Key.StartsWith(prefix, StringComparison.Ordinal) && s.Style == (Race.Style ?? "fs") && s.Times.ContainsKey(SwimTest25.Length))
                .ToList();
            list.AddRange(kept.Where(s => s.SameAthlete(Race)));
            list.AddRange(kept.Where(s => !s.SameAthlete(Race)));
            return list;
        }

        /// <summary>
        /// (2.55.7) The distances of the analysis on the clock of the motion sensor of the recording of this video (the head at 5/10/15 of
        /// its start, the distances of its swim of 25 m: Anchors of the analysis of the sensor tied to them), kept with the recording:
        /// when they changed, «όλα μαζί» and its PDF are made again with them, in the background. (2.56.0) Kept in the companion of its log
        /// as the clicks of the recording (as the bar above the videos keeps them), not in the file of the recordings: the window of the
        /// videos is another Kinovea, and the file of the recordings is written by the window of the cameras only, which makes «όλα μαζί»
        /// again once the clicks rest (SwimTogetherAuto.CheckClicks).
        /// </summary>
        private void KeepSensorMarks()
        {
            try
            {
                if (Race == null || TechPhases == null || string.IsNullOrEmpty(videoPath))
                    return;

                SwimTake take = SwimGoProTakes.TakeOfVideo(videoPath);
                if (take == null || take.Sensor == null || string.IsNullOrEmpty(take.Sensor.Path))
                    return;

                List<KeyValuePair<double, double>> marks = null;
                bool swim = false;
                foreach (SwimTechPhase p in TechPhases)
                {
                    SwimSensorSwim s = SwimSensorTrack.SwimOf(videoPath, p, Race.Style);
                    if (s != null && s.Analysis != null && s.Analysis.SpeedKnown && s.Analysis.Anchors.Count > 0)
                    {
                        marks = s.Analysis.Anchors;
                        swim = p.SwimTest;
                        break;
                    }
                }

                SwimSensorClicks before = SwimSensorCompanion.ClicksOf(take.Sensor.Path);
                if (marks == null)
                {
                    // The distances of the analysis taken away: the clicks it kept go too (not the ones of the bar above the videos).
                    if (before != null && before.Source == "analysis" && before.At.Count > 0)
                    {
                        before.At.Clear();
                        before.Changed = SwimSensorClicks.Now();
                        if (SwimSensorCompanion.KeepClicks(take.Sensor.Path, before))
                            log.Info("Motion sensor: the distances of the analysis taken away from its recording; «all together» made again once they rest.");
                    }

                    return;
                }

                SwimSensorClicks clicks = new SwimSensorClicks
                {
                    Kind = swim ? SwimSensorClicks.KindSwim : SwimSensorClicks.KindStart,
                    Source = "analysis",
                    Full = before != null ? before.Full : "",
                    MadeFor = before != null ? before.MadeFor : ""
                };

                // The touch (the head 0.7 m short of the wall) as the 25; a head not at a whole metre (a pool in yards) kept as it is.
                foreach (KeyValuePair<double, double> m in marks)
                {
                    int bucket = m.Value > 22 ? 25 : (int)Math.Round(m.Value);
                    double headAt = bucket == 25 && Math.Abs(m.Value - SwimSensorClicks.TouchHead) < 1e-6 ? 25 : m.Value;
                    clicks.Set(bucket, m.Key, headAt);
                }

                if (SwimSensorClicks.Same(before, clicks))
                    return;

                clicks.Changed = SwimSensorClicks.Now();
                if (SwimSensorCompanion.KeepClicks(take.Sensor.Path, clicks))
                    log.InfoFormat("Motion sensor: {0} distances of the analysis kept with its recording; «all together» made again once they rest.", marks.Count);
            }
            catch (Exception e)
            {
                log.Error("The distances of the analysis could not be kept with the motion sensor.", e);
            }
        }

        /// <summary>The swims of this analysis with their time of 25 m, kept on this computer for the comparisons (after a save).</summary>
        private void KeepSwimTests()
        {
            try
            {
                if (Race == null || !Race.IsSwimTest || TechPhases == null)
                    return;

                List<SwimTestSnapshot> made = TechPhases
                    .Where(p => p.SwimTest && p.Swim != null && p.Swim.Final.HasValue)
                    .Select(p => SwimTestSnapshot.Of(Race, p))
                    .Where(s => s != null)
                    .ToList();
                SwimTestLibrary.Keep(Race.Id, made);
            }
            catch (Exception e)
            {
                log.Warn("Could not keep the swims of the analysis for the comparisons. " + e.Message);
            }
        }
    }
}
