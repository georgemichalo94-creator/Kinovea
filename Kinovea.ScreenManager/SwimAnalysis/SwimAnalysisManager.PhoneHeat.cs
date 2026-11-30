#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.43.0) The analyses of a video of the phone with its heat (the label of the shortcut «Σειρά» before it, imported with
    /// Αρχείο › Βίντεο κινητού με σειρές; SwimVideoFile.Heat): a new analysis gets the event of the heat (distance, style, round,
    /// gender, day, competition and city) and its link; once the analyst gives the lane, a little after the last change, the
    /// official times of its swimmer (with the reaction time, the athlete of the registry) go in from the KOE live results without a
    /// question (see OfferOfficial: asked as before when the time on the video is another), «Αναίρεση» takes them out. Another lane
    /// afterwards: the swimmer of that lane instead (the athlete the program gave goes; one the analyst gave is asked about).
    /// </summary>
    public partial class SwimAnalysisManager
    {
        /// <summary>How long after the last change of the lane its swimmer is looked for (the arrows go through the lanes).</summary>
        private const int HeatLaneDelay = 900;

        /// <summary>The lane whose swimmer was last looked for, by race (the same lane again: not looked for again).</summary>
        private readonly Dictionary<string, int> heatLaneAsked = new Dictionary<string, int>();

        /// <summary>The athlete the official times of the heat gave to a race (by race): his, not the analyst's, until changed.</summary>
        private readonly Dictionary<string, string> heatAthlete = new Dictionary<string, string>();

        private System.Windows.Forms.Timer heatLaneTimer;

        /// <summary>The heat of the phone of the video (null: none).</summary>
        private SwimPhoneHeat PhoneHeat
        {
            get { return VideoFile != null ? VideoFile.Heat : null; }
        }

        /// <summary>
        /// A race of a video of the phone with its heat: its link (the official times of the heat when the lane is given) and, while it
        /// has no marks and no official times, the event of the heat. The text for the status ("" when the video has no heat).
        /// </summary>
        private string ApplyPhoneHeat(SwimRace race)
        {
            SwimPhoneHeat heat = PhoneHeat;
            if (race == null || heat == null)
                return "";

            if (HeatIntoRace(race, heat))
                MarkDirty();

            // Said while its official times are not in (a video opened again later: nothing to say).
            if (race.Official != null)
                return "";
            return SwimLang.T("📱 Σειρά από το κινητό: ") + heat.Label + ". " + (heat.Official
                ? SwimLang.T("Γράψε τον διάδρομο του αθλητή στα «Στοιχεία και αποτελέσματα» (και Enter) ή πάτα «🔗 Επίσημα αποτελέσματα» για τη λίστα της σειράς: τα επίσημα περάσματα μπαίνουν μόνα τους.")
                : SwimLang.T("Γράψε τον διάδρομο και τον αθλητή στα «Στοιχεία και αποτελέσματα»."));
        }

        /// <summary>
        /// The heat into a race: its link (its official times wanted, the race without a link) and, while the race has no marks and no
        /// official times, its event: the distance, the style and their checkpoints, the round, the gender (not typed), the day, the
        /// competition and the city (not typed). True when something changed.
        /// </summary>
        internal static bool HeatIntoRace(SwimRace race, SwimPhoneHeat heat)
        {
            if (race == null || heat == null)
                return false;

            string before = HeatDetails(race);
            if (heat.Official && string.IsNullOrWhiteSpace(race.ResultsLink) && heat.Link.Length > 0)
                race.ResultsLink = heat.Link;

            if (race.Marks.Count == 0 && race.Official == null)
            {
                SwimEventInfo ev = heat.Event();
                if (ev.HasEvent && (ev.Distance != race.Distance || ev.Relay != race.Relay || ev.Style != race.Style))
                {
                    race.Style = ev.Style;
                    race.Distance = ev.Distance;
                    race.Relay = ev.Relay;
                    race.Checkpoints = SwimPresets.DefaultCheckpoints(race.Distance, race.Pool, race.Relay);
                }

                ApplyEventDetails(race, ev);
            }

            return HeatDetails(race) != before;
        }

        /// <summary>The details of a race a heat can change, to see whether they changed.</summary>
        private static string HeatDetails(SwimRace race)
        {
            return string.Join("|", new[]
            {
                race.ResultsLink ?? "", race.Distance.ToString(CultureInfo.InvariantCulture), race.Relay ? "R" : "", race.Style ?? "", race.Round ?? "",
                race.Date ?? "", race.Competition ?? "", race.Location ?? "", race.AthleteGender ?? "",
                race.Checkpoints != null ? string.Join(",", race.Checkpoints) : ""
            });
        }

        /// <summary>
        /// After a change of the race's details: the lane of a race of a video of the phone given (or changed) and its swimmer not looked
        /// for yet → looked for a little after the last change.
        /// </summary>
        private void ScheduleHeatLane()
        {
            if (!HeatLaneWanted())
                return;

            if (heatLaneTimer == null)
            {
                heatLaneTimer = new System.Windows.Forms.Timer { Interval = HeatLaneDelay };
                heatLaneTimer.Tick += (s, e) =>
                {
                    heatLaneTimer.Stop();
                    LookUpHeatLane();
                };
            }

            heatLaneTimer.Stop();
            heatLaneTimer.Start();
        }

        /// <summary>The swimmer of the lane of the race is to be looked for in the heat of the video.</summary>
        private bool HeatLaneWanted()
        {
            SwimPhoneHeat heat = PhoneHeat;
            if (Race == null || heat == null || !heat.Official || Race.Lane <= 0 || Race.IsTraining || retired)
                return false;
            if (!SameLink(Race.ResultsLink, heat.Link))
                return false;

            int asked;
            if (heatLaneAsked.TryGetValue(Race.Id ?? "", out asked) && asked == Race.Lane)
                return false;

            // Official times the analyst put in himself (typed, pasted, another link): his; the button «🔗» looks for the lane's.
            return Race.Official == null || heatAthlete.ContainsKey(Race.Id ?? "");
        }

        /// <summary>The swimmer of the lane of the race in the heat of the video, from the KOE live results (in the background).</summary>
        private void LookUpHeatLane()
        {
            if (!HeatLaneWanted())
                return;

            // A search already running (the button, another lane): once it is over.
            if (officialWorker != null && officialWorker.IsBusy)
            {
                heatLaneTimer.Start();
                return;
            }

            SwimPhoneHeat heat = PhoneHeat;
            heatLaneAsked[Race.Id ?? ""] = Race.Lane;

            // The athlete the program gave for another lane goes; one of the analyst stays and is checked against the results.
            string given;
            bool ours = string.IsNullOrWhiteSpace(Race.Athlete) ||
                (heatAthlete.TryGetValue(Race.Id ?? "", out given) && given == AthleteKey(Race));
            LinkOfficialResults(heat.Link, ours);
        }

        /// <summary>
        /// The official times of the lane of the heat went in without a question: said, with «Αναίρεση», and the athlete they gave kept
        /// as the program's (another lane replaces him).
        /// </summary>
        private void HeatOfficialIn(SwimOfficialEntry e, List<double> times)
        {
            if (Race == null || e == null)
                return;

            heatAthlete[Race.Id ?? ""] = AthleteKey(Race);
            heatLaneAsked[Race.Id ?? ""] = Race.Lane;

            // The official times are the splits every 50 m and the final time (the splits only when the results have all of them).
            int splits = times != null && times.Count > 0 ? times.Count - 1 : 0;
            string what = OfficialWhat(splits, e.Reaction.HasValue);
            string who = !string.IsNullOrWhiteSpace(Race.Athlete) ? Race.Athlete.Trim() : (e.Name.Length > 0 ? e.Name : e.NameLatin);
            string text = string.Format(CultureInfo.InvariantCulture, SwimLang.T("✓ {0} (διάδρομος {1}): {2} στην ανάλυση. «Αναίρεση» (Ctrl+Z): πίσω."),
                who, e.Lane > 0 ? e.Lane : Race.Lane, what);

            // A warning of the times themselves stays with it (official times that do not fit the race).
            if (LastStatusIsWarning && !string.IsNullOrEmpty(LastStatus))
                Status(text + " " + LastStatus, true);
            else
                Status(text, false);
        }

        /// <summary>
        /// What of the official times went in, with its verb: «ο επίσημος τελικός χρόνος μπήκε», «2 επίσημα περάσματα και ο τελικός χρόνος
        /// μπήκαν», with the reaction before them.
        /// </summary>
        internal static string OfficialWhat(int splits, bool reaction)
        {
            if (splits <= 0)
                return reaction ? SwimLang.T("η αντίδραση και ο επίσημος τελικός χρόνος μπήκαν") : SwimLang.T("ο επίσημος τελικός χρόνος μπήκε");
            if (splits == 1)
                return reaction ? SwimLang.T("η αντίδραση, 1 επίσημο πέρασμα και ο τελικός χρόνος μπήκαν") : SwimLang.T("1 επίσημο πέρασμα και ο τελικός χρόνος μπήκαν");
            return string.Format(CultureInfo.InvariantCulture, reaction
                ? SwimLang.T("η αντίδραση, {0} επίσημα περάσματα και ο τελικός χρόνος μπήκαν")
                : SwimLang.T("{0} επίσημα περάσματα και ο τελικός χρόνος μπήκαν"), splits);
        }

        /// <summary>Who the race's athlete is, to see whether he changed.</summary>
        private static string AthleteKey(SwimRace race)
        {
            return (race.AthleteId ?? "").Trim() + "|" + (race.Athlete ?? "").Trim();
        }

        /// <summary>The results of a heat not out yet (or not read).</summary>
        private static string HeatNotOut()
        {
            return SwimLang.T("τα αποτελέσματα της σειράς δεν βγήκαν ακόμα στα live της ΚΟΕ (ή δεν διαβάστηκαν): όταν βγουν, πάτα «🔗 Επίσημα αποτελέσματα» ή γράψε ξανά τον διάδρομο");
        }

        /// <summary>Two links are the same (spaces, the last '/' and capitals aside).</summary>
        private static bool SameLink(string a, string b)
        {
            string x = (a ?? "").Trim().TrimEnd('/');
            string y = (b ?? "").Trim().TrimEnd('/');
            return x.Length > 0 && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Nothing waits for the lane of the video left.</summary>
        private void StopHeatLane()
        {
            if (heatLaneTimer != null)
                heatLaneTimer.Stop();
        }

        /// <summary>
        /// A heat imported for a video (FormSwimPhoneImport): the video open now gets it at once (its analyses in memory would write their
        /// file without it). False when it is another video.
        /// </summary>
        internal bool PhoneHeatImported(string video, SwimPhoneHeat heat)
        {
            if (VideoFile == null || heat == null || string.IsNullOrEmpty(videoPath) || !string.Equals(videoPath, video, StringComparison.OrdinalIgnoreCase))
                return false;

            VideoFile.Heat = heat;
            string note = ApplyPhoneHeat(Race);
            EnsureReference();
            Changed(false);
            if (form != null)
                form.RefreshAll();
            if (note.Length > 0)
                Status(note, false);
            return true;
        }
    }
}
