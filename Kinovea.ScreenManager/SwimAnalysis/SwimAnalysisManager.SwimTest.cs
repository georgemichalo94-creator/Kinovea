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
