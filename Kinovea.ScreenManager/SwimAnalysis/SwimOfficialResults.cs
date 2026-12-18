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
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>One swimmer of a heat of the official results of a competition (since 2026-10-19).</summary>
    public class SwimOfficialEntry
    {
        /// <summary>The heat (1, 2…; a final: 1) and the lane.</summary>
        public int Heat;
        public int Lane;

        /// <summary>The source's code of the athlete (the KOE live results and Microplus: the federation's number of a Greek athlete).</summary>
        public string Code = "";

        /// <summary>The athlete's code of the international federation when published (World Aquatics).</summary>
        public string IfId = "";

        /// <summary>The names as published (Greek in the KOE results) and in Latin letters (empty when the source has one form only).</summary>
        public string FamilyName = "";
        public string GivenName = "";
        public string FamilyNameLatin = "";
        public string GivenNameLatin = "";

        /// <summary>The country (IOC code: GRE, CYP…), the club as published, the year of birth (0: unknown), "M" or "F".</summary>
        public string Nation = "";
        public string Club = "";
        public int BirthYear;
        public string Gender = "";

        /// <summary>The final time (s), the cumulative times at every 50 m before it (s), the reaction time (s) when published.</summary>
        public double? Time;
        public List<double> Splits = new List<double>();
        public double? Reaction;

        /// <summary>Not a time (DSQ, DNS, DNF…): what the results say.</summary>
        public string Status = "";

        /// <summary>
        /// (2.42.0) A relay: its swimmers in the order they swam (each with his names, year, code, the time of his leg in LegTime and
        /// his exchange in Reaction when published); empty when the results do not give them. A swimmer: his leg (1–4) in Order.
        /// </summary>
        public List<SwimOfficialEntry> Members = new List<SwimOfficialEntry>();
        public int Order;
        public double? LegTime;

        public string Name
        {
            get { return (FamilyName + " " + GivenName).Trim(); }
        }

        public string NameLatin
        {
            get { return (FamilyNameLatin + " " + GivenNameLatin).Trim(); }
        }

        /// <summary>The official times as SwimRace.Official keeps them: the splits and the final time (null without a final time).</summary>
        public List<double> OfficialTimes()
        {
            if (!Time.HasValue)
                return null;
            List<double> times = new List<double>(Splits);
            times.Add(Time.Value);
            return times;
        }
    }

    /// <summary>A heat (or a final) of an event of the official results.</summary>
    public class SwimOfficialUnit
    {
        /// <summary>"koe" (live.koe.org.gr), "microplus" (results.microplustimingservices.com), "worldaquatics".</summary>
        public string Source = "";
        public string CompetitionCode = "";
        public string UnitCode = "";

        /// <summary>The event as published ("100m FREESTYLE") and read: distance (m), style ("fs", "bk", "br", "fly", "im"), relay.</summary>
        public string Event = "";
        public int Distance;
        public string Style = "";
        public bool Relay;

        /// <summary>"M", "F" or "X" (mixed, as SwimReference.NormalizeGender); the category of age as published ("MEN - GENERAL").</summary>
        public string Gender = "";
        public string Category = "";

        /// <summary>The round as published ("QUALIFIERS", "FINALS") and read: "heats", "semi", "final", "timed" (timed finals).</summary>
        public string Phase = "";
        public string Round = "";

        /// <summary>The heat of the round (1, 2…) and the day.</summary>
        public int Heat;
        public DateTime? Date;

        /// <summary>
        /// (2.57.2) The state of the unit in the program of the KOE live results as published ("To be seeded": the round is not seeded
        /// there, all its heats one unit 99; its results can be in the files of the timing, SwimOfficialResults.KoeFilesResults).
        /// </summary>
        public string Status = "";

        public List<SwimOfficialEntry> Entries = new List<SwimOfficialEntry>();

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} · {1} · {2} {3}", Category, Event, Phase, Heat);
        }
    }

    /// <summary>A competition of the KOE live results.</summary>
    public class SwimKoeCompetition
    {
        public int Code;
        public string OrganizationId = "";
        public string Name = "";
        public string NameLatin = "";

        /// <summary>The short place as published (cut at ten letters: "ΘΕΣΣΑΛΟΝΙΚ").</summary>
        public string Place = "";

        /// <summary>(2.28.0) The pool and its city as published ("ΠΟΣΕΙΔΩΝΙΟ-1- (ΘΕΣΣΑΛΟΝΙΚΗ)") and the city read from them ("Θεσσαλονίκη").</summary>
        public string Venue = "";
        public string City = "";
        public DateTime? From;
        public DateTime? To;
        public int Season;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} · {1:d/M/yyyy} · {2}", Name, From, City.Length > 0 ? City : Place);
        }
    }

    /// <summary>A competition of a Microplus results site: its address and the folder of its files.</summary>
    public class SwimMicroplusCompetition
    {
        public string Site = "";
        public string Files = "";
        public string Name = "";

        public override string ToString()
        {
            return Name;
        }
    }

    /// <summary>An athlete of the World Aquatics database (its public search of athletes, since 2.8.1).</summary>
    public class SwimWaAthlete
    {
        /// <summary>The id of his page (worldaquatics.com/athletes/&lt;Id&gt;) and the person's id in the results ("PersonId").</summary>
        public string Id = "";
        public string PersonId = "";
        public string FirstName = "";
        public string LastName = "";

        /// <summary>The country (IOC code), "M" or "F", the year of birth (0: unknown).</summary>
        public string Nation = "";
        public string Gender = "";
        public int BirthYear;

        public string FullName
        {
            get { return (FirstName + " " + LastName).Trim(); }
        }

        public override string ToString()
        {
            List<string> parts = new List<string> { FullName };
            if (Nation.Length > 0)
                parts.Add(Nation);
            if (BirthYear > 0)
                parts.Add(BirthYear.ToString(CultureInfo.InvariantCulture));
            if (Gender.Length > 0)
                parts.Add(Gender == "F" ? SwimLang.T("Γυναικών") : SwimLang.T("Ανδρών"));
            return string.Join(" · ", parts.ToArray());
        }
    }

    /// <summary>
    /// The official results of the competitions on the web (since 2026-10-19): the KOE live results (live.koe.org.gr, the
    /// competitions of the federation and the international ones of the Greek athletes), the Microplus results sites and World
    /// Aquatics (the reaction times and the athletes' codes), read-only and public. Calls block: run
    /// them off the UI thread.
    /// </summary>
    public static class SwimOfficialResults
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public const string KoeLive = "https://live.koe.org.gr";

        /// <summary>The swimming competitions of a season of the KOE live results (the season of a competition: the year it ends in).</summary>
        public static List<SwimKoeCompetition> KoeCompetitions(int season)
        {
            JObject o = GetJson(KoeLive + "/api-gen/Organizations?RacingSeason=" + season.ToString(CultureInfo.InvariantCulture) + "&SportCode=1");
            List<SwimKoeCompetition> list = new List<SwimKoeCompetition>();
            JArray array = o == null ? null : o["Organizations"] as JArray;
            if (array == null)
                return list;

            foreach (JToken t in array)
            {
                if (Int(t["SportCode"]) != 1)
                    continue;
                list.Add(new SwimKoeCompetition
                {
                    Code = Int(t["CompetitionCode"]),
                    OrganizationId = Str(t["OrganizationID"]),
                    Name = Str(t["Description"]),
                    NameLatin = Str(t["Description_ENG"]),
                    Place = Str(t["Place_Short"]),
                    Venue = Str(t["Place"]),
                    City = KoeCity(Str(t["Place"]), Str(t["Place_Short"])),
                    From = Date(t["DateOfStart"]),
                    To = Date(t["DateOfEnd"]),
                    Season = Int(t["RacingSeason"])
                });
            }

            return list;
        }

        /// <summary>
        /// (2.28.0) The city of a competition of the KOE live results: the one in brackets after its pool ("ΠΟΣΕΙΔΩΝΙΟ-1- (ΘΕΣΣΑΛΟΝΙΚΗ)"),
        /// else its place as published ("MELBOURNE, AUSTRALIA"), else, for a pool not named ("ΑΓΝΩΣΤΗ ΠΙΣΙΝΑ"), its short place
        /// ("DUBLIN"; cut at ten letters, so last). The Greek cities with their accents ("Θεσσαλονίκη"), a Latin name in small letters
        /// with capitals ("Dublin"), another Greek name as published. "" when none.
        /// </summary>
        public static string KoeCity(string venue, string place)
        {
            string v = Regex.Replace(venue ?? "", @"\s+", " ").Trim();
            string p = Regex.Replace(place ?? "", @"\s+", " ").Trim();
            Match m = Regex.Match(v, @"\(([^()]+)\)\s*$");
            string inBrackets = m.Success ? m.Groups[1].Value.Trim() : "";

            // "(GRE)", "(FR)": a country after the place, not a city.
            bool country = Regex.IsMatch(inBrackets, @"^[A-Za-z]{2,3}$");
            string city;
            if (inBrackets.Length > 0 && !country)
                city = inBrackets;
            else if (v.Length > 0 && !UnnamedPool(v))
                city = (m.Success ? v.Substring(0, m.Index) : v).Trim().TrimEnd(',').Trim();
            else
                city = Regex.Replace(p, @"\s*\([A-Za-z]{2,3}\)\s*$", "").Trim();
            return CityName(city);
        }

        /// <summary>A place of the KOE live results that names no pool: the city is in the short place then.</summary>
        private static bool UnnamedPool(string venue)
        {
            string key = CityKey(venue);
            return key.Contains("ΑΓΝΩΣΤΗ") || key.Contains("AGNOSTI") || key == "ALSTERS";
        }

        /// <summary>
        /// (2.28.0) A city as the results write it (capitals, no accents) as it is written: the Greek cities of the competitions with
        /// their accents, a Latin name in small letters with capitals, another Greek name as published.
        /// </summary>
        public static string CityName(string city)
        {
            string c = Regex.Replace(city ?? "", @"\s+", " ").Trim();
            if (c.Length == 0)
                return "";

            string known;
            if (GreekCities.TryGetValue(CityKey(c), out known))
                return known;
            if (c.Any(ch => ch >= '\u0370' && ch <= '\u03FF'))
                return c;
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(c.ToLowerInvariant());
        }

        /// <summary>A name in capitals without accents, its signs as spaces ("Ν. Σμύρνη" → "Ν ΣΜΥΡΝΗ", "Άγιος" → "ΑΓΙΟΣ").</summary>
        private static string CityKey(string s)
        {
            string d = (s ?? "").Normalize(NormalizationForm.FormD);
            StringBuilder b = new StringBuilder(d.Length);
            foreach (char ch in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                    continue;

                // The final sigma is not made a capital by every table of .NET: Σ.
                char up = ch == '\u03C2' ? '\u03A3' : char.ToUpperInvariant(ch);
                b.Append(char.IsLetter(up) ? up : ' ');
            }

            return Regex.Replace(b.ToString(), @"\s+", " ").Trim();
        }

        /// <summary>The cities of the Greek competitions as they are written, by their name in capitals without accents.</summary>
        private static readonly Dictionary<string, string> GreekCities = GreekCityNames();

        private static Dictionary<string, string> GreekCityNames()
        {
            string[] names =
            {
                "Αθήνα", "Θεσσαλονίκη", "Πειραιάς", "Πάτρα", "Ηράκλειο", "Χανιά", "Ρέθυμνο", "Άγιος Νικόλαος", "Λάρισα", "Βόλος", "Λαμία",
                "Ιωάννινα", "Καβάλα", "Χαλκίδα", "Χίος", "Καλαμάτα", "Τρίκαλα", "Καρδίτσα", "Αγρίνιο", "Μαρούσι", "Χαλάνδρι", "Χαϊδάρι",
                "Αιγάλεω", "Βουλιαγμένη", "Ηλιούπολη", "Περιστέρι", "Νέα Σμύρνη", "Γλυφάδα", "Άλιμος", "Καλλιθέα", "Νίκαια", "Άνω Λιόσια",
                "Μεταμόρφωση", "Αλεξανδρούπολη", "Ορεστιάδα", "Κομοτηνή", "Ξάνθη", "Δράμα", "Σέρρες", "Κατερίνη", "Βέροια", "Νάουσα",
                "Κοζάνη", "Πτολεμαΐδα", "Καστοριά", "Φλώρινα", "Έδεσσα", "Γιαννιτσά", "Κιλκίς", "Πολύγυρος", "Κέρκυρα", "Άρτα", "Πρέβεζα",
                "Ηγουμενίτσα", "Μεσολόγγι", "Ναύπακτος", "Πύργος", "Τρίπολη", "Σπάρτη", "Ναύπλιο", "Άργος", "Κόρινθος", "Λουτράκι", "Αίγιο",
                "Λιβαδειά", "Θήβα", "Καρπενήσι", "Αργοστόλι", "Ζάκυνθος", "Λευκάδα", "Ρόδος", "Κως", "Κάλυμνος", "Σύρος", "Ερμούπολη",
                "Μυτιλήνη", "Σάμος", "Λήμνος", "Νάξος", "Πάρος", "Σαλαμίνα", "Ελευσίνα", "Μέγαρα", "Κηφισιά", "Αγία Παρασκευή", "Παλλήνη",
                "Βύρωνας", "Ζωγράφου", "Γαλάτσι", "Παλαιό Φάληρο", "Κερατσίνι", "Πέραμα", "Κορυδαλλός", "Αχαρνές", "Καλαμαριά", "Εύοσμος",
                "Πυλαία", "Θέρμη", "Νεάπολη", "Σταυρούπολη", "Νέα Ιωνία", "Νέα Φιλαδέλφεια", "Χολαργός", "Γέρακας", "Ασπρόπυργος",
                "Ίλιον", "Πετρούπολη", "Αγία Βαρβάρα", "Άγιος Δημήτριος", "Δάφνη", "Μοσχάτο", "Κορωπί", "Σητεία", "Ιεράπετρα", "Τύρναβος",
                "Ελασσόνα", "Άμφισσα", "Αμαλιάδα", "Μεγαλόπολη", "Γρεβενά", "Λαγκαδάς", "Ωραιόκαστρο", "Κέρκυρα", "Λευκίμμη", "Σκιάθος"
            };
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (string name in names)
                d[CityKey(name)] = name;

            // As the results shorten them.
            d["Ν ΣΜΥΡΝΗ"] = "Νέα Σμύρνη";
            d["Ν ΙΩΝΙΑ"] = "Νέα Ιωνία";
            d["Ν ΦΙΛΑΔΕΛΦΕΙΑ"] = "Νέα Φιλαδέλφεια";
            d["ΑΓ ΝΙΚΟΛΑΟΣ"] = "Άγιος Νικόλαος";
            d["ΘΕΣ ΝΙΚΗ"] = "Θεσσαλονίκη";
            d["ΑΛΕΞ ΛΗ"] = "Αλεξανδρούπολη";
            d["ΑΘΗΝΑΙ"] = "Αθήνα";
            return d;
        }

        /// <summary>The heats and finals of a competition of the KOE live results, without their results.</summary>
        public static List<SwimOfficialUnit> KoeSchedule(int competition)
        {
            JObject o = GetJson(KoeLive + "/api/Schedules?OrganizationID=&CompetitionCode=" + competition.ToString(CultureInfo.InvariantCulture));
            List<SwimOfficialUnit> units = new List<SwimOfficialUnit>();
            JArray schedules = o == null ? null : o["Schedules"] as JArray;
            if (schedules == null)
                return units;

            foreach (JToken s in schedules)
            {
                JArray list = s.SelectToken("Schedules.Schedule") as JArray;
                if (list == null)
                    continue;

                foreach (JToken t in list)
                {
                    SwimOfficialUnit u = new SwimOfficialUnit
                    {
                        Source = "koe",
                        CompetitionCode = competition.ToString(CultureInfo.InvariantCulture),
                        UnitCode = Str(t["UnitCode"]),
                        Event = Str(t["Event_Description_ENG"]),
                        Gender = Gender(Str(t["GenderCode_ENG"])),
                        Category = Str(t["Category_Description_ENG"]),
                        Phase = Str(t["PhaseDescription_ENG"]),
                        Round = Round(Str(t["PhaseType_ENG"]), Str(t["PhaseDescription_ENG"])),
                        Heat = Int(t["UnitNum"]),
                        Date = Date(t["StartDate"]),
                        Status = Str(t["ScheduleStatus"])
                    };
                    ParseEvent(u.Event, out u.Distance, out u.Style, out u.Relay);
                    if (!string.IsNullOrEmpty(u.UnitCode) && u.Distance > 0)
                        units.Add(u);
                }
            }

            return units;
        }

        /// <summary>
        /// The results of a heat of the KOE live results (its entries; false when they could not be read). (2.57.2) A round not seeded
        /// in their program (KoePlaceholder) without results there: its results from the files of the timing of its competition when
        /// published (all its heats, each swimmer with his heat).
        /// </summary>
        public static bool KoeResults(SwimOfficialUnit unit)
        {
            JObject o = GetJson(KoeLive + "/api/Results?OrganizationID=&CompetitionCode=" + Uri.EscapeDataString(unit.CompetitionCode) +
                "&UnitCode=" + Uri.EscapeDataString(unit.UnitCode));
            bool read = ReadKoeEntries(o, unit);
            if (!unit.Entries.Any(e => e.Time.HasValue) && KoePlaceholder(unit))
            {
                try
                {
                    if (KoeFilesResults(unit))
                        return true;
                }
                catch (Exception e)
                {
                    log.Error("Could not read the files of the timing of " + unit + ".", e);
                }
            }

            return read;
        }

        /// <summary>
        /// (2.57.2) A unit of the program of the KOE live results whose round is not seeded there: all its heats one unit 99, "To be
        /// seeded" (the competitions whose timing publishes its results as files: …/#/swimming-result-json/1/&lt;organization&gt;/…).
        /// </summary>
        public static bool KoePlaceholder(SwimOfficialUnit u)
        {
            return u != null && u.Source == "koe" && (u.Heat == 99 || (u.Status ?? "").IndexOf("seeded", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// (2.57.2) The folder of the files of the timing of a competition of the KOE live results (Microplus): they are the files of a
        /// Microplus results site (its rounds MicroplusSchedule, their results MicroplusResults). Null without an organization.
        /// </summary>
        public static SwimMicroplusCompetition KoeFiles(string organization, string name)
        {
            string id = (organization ?? "").Trim();
            if (!Regex.IsMatch(id, @"^[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}$"))
                return null;
            return new SwimMicroplusCompetition { Site = KoeLive + "/", Files = KoeLive + "/assets/export/" + id + "/", Name = name ?? "" };
        }

        private static readonly Dictionary<string, string> organizations = new Dictionary<string, string>();

        /// <summary>
        /// (2.57.2) The organization of a competition of the KOE live results (the folder of the files of its timing), from the
        /// competitions of the seasons of its day; "" when not found.
        /// </summary>
        public static string KoeOrganization(string competition, DateTime? day)
        {
            string code = (competition ?? "").Trim();
            lock (organizations)
            {
                string known;
                if (organizations.TryGetValue(code, out known))
                    return known;
            }

            int number;
            if (!int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out number))
                return "";
            DateTime d = (day ?? DateTime.Today).Date;
            foreach (int season in d.Month >= 9 ? new[] { d.Year + 1, d.Year } : new[] { d.Year, d.Year + 1 })
            {
                SwimKoeCompetition c = KoeCompetitions(season).FirstOrDefault(x => x.Code == number);
                if (c == null || string.IsNullOrWhiteSpace(c.OrganizationId))
                    continue;

                lock (organizations)
                    organizations[code] = c.OrganizationId.Trim();
                return c.OrganizationId.Trim();
            }

            return "";
        }

        /// <summary>
        /// (2.57.2) The results of a round not seeded in the program of the KOE live results (KoePlaceholder) from the files of the
        /// timing of its competition: the round of the same event, gender and day there, all its heats, each swimmer with his heat.
        /// False when there are none (not published yet, no files).
        /// </summary>
        public static bool KoeFilesResults(SwimOfficialUnit unit)
        {
            SwimMicroplusCompetition files = KoeFiles(KoeOrganization(unit.CompetitionCode, unit.Date), "");
            if (files == null)
                return false;

            SwimOfficialUnit round = SameRound(MicroplusSchedule(files), unit);
            if (round == null || !MicroplusResults(round))
                return false;

            unit.Entries.Clear();
            unit.Entries.AddRange(round.Entries);
            return unit.Entries.Any(e => e.Time.HasValue);
        }

        /// <summary>
        /// (2.57.2) The round of a list of the same event, gender and day as a unit: of the same round, else heats for a final in heats
        /// (the program and the files of the timing call them differently); of the same category when more than one. Null when none
        /// or not one.
        /// </summary>
        public static SwimOfficialUnit SameRound(IEnumerable<SwimOfficialUnit> units, SwimOfficialUnit unit)
        {
            if (units == null || unit == null)
                return null;

            List<SwimOfficialUnit> same = units.Where(u => u.Distance == unit.Distance && u.Style == unit.Style && u.Relay == unit.Relay &&
                (u.Gender == unit.Gender || u.Gender.Length == 0 || unit.Gender.Length == 0) &&
                (!u.Date.HasValue || !unit.Date.HasValue || u.Date.Value.Date == unit.Date.Value.Date)).ToList();
            List<SwimOfficialUnit> round = same.Where(u => u.Round == unit.Round).ToList();
            if (round.Count == 0)
                round = same.Where(u => Series(u.Round) && Series(unit.Round)).ToList();
            if (round.Count > 1)
                round = round.Where(u => string.Equals((u.Category ?? "").Trim(), (unit.Category ?? "").Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            return round.Count == 1 ? round[0] : null;
        }

        /// <summary>Heats or a final in heats (swum the same way, in heats).</summary>
        private static bool Series(string round)
        {
            return round == "heats" || round == "timed";
        }

        /// <summary>
        /// The entries of a heat of the KOE live results from its answer (false when it has none). (2.42.0) A relay: the team, and its
        /// swimmers (Composition.Athlete, in their order) with the time of their leg (SPLIT_TIME, else from the team's times at the
        /// ends of the legs).
        /// </summary>
        public static bool ReadKoeEntries(JObject o, SwimOfficialUnit unit)
        {
            JArray outer = o == null ? null : o["Results"] as JArray;
            if (outer == null)
                return false;

            unit.Entries.Clear();
            foreach (JToken r in outer)
            {
                JArray list = r.SelectToken("Results.Results") as JArray;
                if (list == null)
                    continue;

                foreach (JToken t in list)
                {
                    JToken a = t.SelectToken("Composition.Athlete[0].Description[0]");
                    SwimOfficialEntry e = new SwimOfficialEntry
                    {
                        Heat = unit.Heat,
                        Lane = Int(t["StartOrder"]),
                        Code = Str(t["CompetitorCode"]),
                        Club = Str(t["OrganisationCode"]),
                        Status = Str(t["IRM_ENG"]),
                        Time = Time(Str(t["Result"]))
                    };

                    // (2.15.0) A relay is a team: not the first swimmer of it (his name, gender and year made the relay's analysis his).
                    if (unit.Relay)
                    {
                        e.FamilyName = Str(t["OrganisationCode"]);
                        a = null;
                    }

                    if (a != null)
                    {
                        e.FamilyName = Str(a["FamilyName"]);
                        e.GivenName = Str(a["GivenName"]);
                        e.FamilyNameLatin = Str(a["FamilyName_ENG"]);
                        e.GivenNameLatin = Str(a["GivenName_ENG"]);
                        e.Gender = Gender(Str(a["GenderCode_ENG"]));
                        DateTime? born = Date(a["BirthDate"]);
                        e.BirthYear = born.HasValue ? born.Value.Year : 0;
                        e.Nation = Str(a["NationCode"]);
                        e.IfId = Str(a["IFId"]);
                    }

                    if (string.IsNullOrEmpty(e.Nation))
                        e.Nation = Str(t["NationCode"]);

                    // The cumulative times at the walls ("PROGRESS"/"INTERMEDIATE" at "50.00", "100.00"…) and the reaction time.
                    JArray ex = t.SelectToken("ExtendedResults.ExtendedResult") as JArray;
                    SortedDictionary<double, double> at = new SortedDictionary<double, double>();
                    if (ex != null)
                    {
                        foreach (JToken x in ex)
                        {
                            string code = Str(x["Code"]).ToUpperInvariant();
                            double? value = Time(Str(x["Value"]));
                            if (!value.HasValue)
                                continue;
                            if (code == "INTERMEDIATE")
                            {
                                double pos;
                                if (double.TryParse(Str(x["Pos"]), NumberStyles.Float, CultureInfo.InvariantCulture, out pos) && pos > 0)
                                    at[pos] = value.Value;
                            }
                            else if (code == "RT" || code == "REACTION" || code == "REACTION_TIME")
                            {
                                e.Reaction = value;
                            }
                        }
                    }

                    e.Splits = SplitsEvery50(at, unit.Distance);
                    if (unit.Relay)
                        e.Members = KoeMembers(t, at, e.Time, unit.Distance);
                    unit.Entries.Add(e);
                }
            }

            return true;
        }

        /// <summary>
        /// (2.42.0) The swimmers of a relay of the KOE live results in their order: names, year, gender, club, the federation's number,
        /// the time of the leg (SPLIT_TIME; else the team's times at the ends of the legs, the last one its final time).
        /// </summary>
        private static List<SwimOfficialEntry> KoeMembers(JToken t, IDictionary<double, double> at, double? final, int distance)
        {
            List<SwimOfficialEntry> members = new List<SwimOfficialEntry>();
            JArray athletes = t.SelectToken("Composition.Athlete") as JArray;
            if (athletes == null)
                return members;

            foreach (JToken m in athletes)
            {
                JToken a = m.SelectToken("Description[0]");
                SwimOfficialEntry e = new SwimOfficialEntry
                {
                    Order = Int(m["Order"]),
                    Code = Str(m["CompetitorCode"])
                };

                if (a != null)
                {
                    e.FamilyName = Str(a["FamilyName"]);
                    e.GivenName = Str(a["GivenName"]);
                    e.FamilyNameLatin = Str(a["FamilyName_ENG"]);
                    e.GivenNameLatin = Str(a["GivenName_ENG"]);
                    e.Gender = Gender(Str(a["GenderCode_ENG"]));
                    DateTime? born = Date(a["BirthDate"]);
                    e.BirthYear = born.HasValue ? born.Value.Year : 0;
                    e.Nation = Str(a["NationCode"]);
                    e.IfId = Str(a["IFId"]);
                    e.Club = Str(a["OrganisationCode"]);
                }

                JArray entries = m["EventUnitEntry"] as JArray;
                if (entries != null)
                {
                    foreach (JToken x in entries)
                    {
                        if (Str(x["Code"]).ToUpperInvariant() == "SPLIT_TIME")
                            e.LegTime = Time(Str(x["Value"]));
                    }
                }

                members.Add(e);
            }

            // In the order they swam (1–4); an order not given keeps the order of the list.
            if (members.All(x => x.Order > 0))
                members = members.OrderBy(x => x.Order).ToList();
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].Order <= 0)
                    members[i].Order = i + 1;
            }

            FillLegTimes(members, at, final, distance);
            return members;
        }

        /// <summary>
        /// (2.42.0) The times of the legs of a relay its results do not give, from the team's times at the ends of the legs (the last
        /// one its final time) when both ends of a leg are known; the ones given stay.
        /// </summary>
        public static void FillLegTimes(List<SwimOfficialEntry> members, IDictionary<double, double> at, double? final, int distance)
        {
            if (members == null || members.Count != 4 || distance <= 0 || distance % 4 != 0)
                return;

            int leg = distance / 4;
            Func<int, double?> end = k =>
            {
                if (k == 0)
                    return 0;
                if (k == 4)
                    return final;
                double v;
                return at != null && at.TryGetValue(k * leg, out v) ? v : (double?)null;
            };

            for (int k = 1; k <= 4; k++)
            {
                SwimOfficialEntry m = members[k - 1];
                if (m.LegTime.HasValue)
                    continue;
                double? from = end(k - 1), to = end(k);
                if (from.HasValue && to.HasValue && to.Value > from.Value)
                    m.LegTime = Math.Round(to.Value - from.Value, 2);
            }
        }

        /// <summary>
        /// The cumulative times at every 50 m before the finish (the official splits SwimRace.Official keeps) from the times by distance;
        /// empty when one is missing (25 m splits are left out).
        /// </summary>
        public static List<double> SplitsEvery50(IDictionary<double, double> at, int distance)
        {
            List<double> splits = new List<double>();
            for (int d = 50; d < distance; d += 50)
            {
                double t;
                if (!at.TryGetValue(d, out t))
                    return new List<double>();
                splits.Add(t);
            }

            return splits;
        }

        /// <summary>"100m FREESTYLE", "200m INDIVIDUAL MEDLEY", "4x100m FREESTYLE" (and the Greek forms) read.</summary>
        public static void ParseEvent(string text, out int distance, out string style, out bool relay)
        {
            distance = 0;
            style = "";
            relay = false;
            if (string.IsNullOrWhiteSpace(text))
                return;

            string s = text.ToUpperInvariant();
            Match m = Regex.Match(s, @"(\d+)\s*[XΧ]\s*(\d+)\s*M");
            if (m.Success)
            {
                relay = true;
                distance = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            }
            else
            {
                m = Regex.Match(s, @"(\d+)\s*M");
                if (m.Success)
                    distance = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }

            // (2.15.0) Without the accents (ΜΙΚΤΉ); «ΜΙΚΤΗ» with another style is a mixed relay (men and women), not a medley.
            s = RemoveAccents(s);
            bool mixedWord = s.Contains("ΜΙΚΤ") || s.Contains("ΜΕΙΚΤ");
            if (s.Contains("MEDLEY") || (mixedWord && (s.Contains("ΑΤΟΜΙΚ") || s.Contains("ΟΜΑΔΙΚ"))))
                style = "im";
            else if (s.Contains("BACK") || s.Contains("ΥΠΤΙΟ"))
                style = "bk";
            else if (s.Contains("BREAST") || s.Contains("ΠΡΟΣΘΙΟ"))
                style = "br";
            else if (s.Contains("BUTTERFLY") || s.Contains("FLY") || s.Contains("ΠΕΤΑΛΟΥΔΑ"))
                style = "fly";
            else if (s.Contains("FREE") || s.Contains("ΕΛΕΥΘΕΡΟ"))
                style = "fs";
            else if (mixedWord)
                style = "im";
        }

        private static string RemoveAccents(string text)
        {
            string d = (text ?? "").Normalize(System.Text.NormalizationForm.FormD);
            System.Text.StringBuilder b = new System.Text.StringBuilder(d.Length);
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    b.Append(c);
            }

            return b.ToString().Normalize(System.Text.NormalizationForm.FormC);
        }

        /// <summary>The round of a phase: "heats", "semi", "final", "timed" (a final in heats, the long events).</summary>
        public static string Round(string type, string description)
        {
            string s = ((type ?? "") + " " + (description ?? "")).ToUpperInvariant();
            if (s.Contains("TIM") || s.Contains("SERIES"))
                return "timed";
            if (s.Contains("SEMI"))
                return "semi";
            if (s.Contains("PRE") || s.Contains("QUALIF") || s.Contains("HEAT"))
                return "heats";
            if (s.Contains("FIN"))
                return "final";
            return "";
        }

        private static string Gender(string code)
        {
            string s = (code ?? "").Trim().ToUpperInvariant();
            return s == "M" ? "M" : (s == "W" || s == "F") ? "F" : s == "X" ? "X" : "";
        }

        private static double? Time(string text)
        {
            // (2.57.2) The minutes as the files of a Microplus timing write them: 1'57.14.
            string s = (text ?? "").Replace('\'', ':').Replace('\u2019', ':').Replace('\u2032', ':');
            double t = SwimRace.ParseRaceTime(s);
            return double.IsNaN(t) || t <= 0 ? (double?)null : t;
        }

        private static string Str(JToken t)
        {
            // An object or a list where a value was expected (another shape of the answer): no value, not an error.
            if (t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Object || t.Type == JTokenType.Array)
                return "";
            return ((string)t ?? "").Trim();
        }

        private static int Int(JToken t)
        {
            int i;
            return int.TryParse(Str(t), NumberStyles.Integer, CultureInfo.InvariantCulture, out i) ? i : 0;
        }

        private static DateTime? Date(JToken t)
        {
            DateTime d;
            return DateTime.TryParse(Str(t), CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : (DateTime?)null;
        }

        public const string MicroplusHost = "results.microplustimingservices.com";

        /// <summary>
        /// The competition of a link of a Microplus results site (results.microplustimingservices.com/ACROPOLIS2024/, any page of it):
        /// the folder of its files, from its home page (its "pathManifestazione"). Null when it is not one or it cannot be read.
        /// </summary>
        public static SwimMicroplusCompetition MicroplusCompetition(string link)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(link.Trim(), UriKind.Absolute, out uri) ||
                !uri.Host.EndsWith(MicroplusHost, StringComparison.OrdinalIgnoreCase))
                return null;

            string[] segments = uri.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0)
                return null;

            // The home page of the site, after its redirections (location = "….php").
            string root = "https://" + uri.Host + "/" + segments[0] + "/";
            string page = root;
            for (int i = 0; i < 3; i++)
            {
                string html = GetText(page);
                if (html == null)
                    return null;

                Match path = Regex.Match(html, @"pathManifestazione\s*=\s*[""']([^""']*)[""']");
                if (path.Success)
                {
                    Match title = Regex.Match(html, @"<title>\s*([^<]*?)\s*</title>", RegexOptions.IgnoreCase);
                    return new SwimMicroplusCompetition
                    {
                        Site = root,
                        Files = root + "export/" + path.Groups[1].Value.Trim('/') + (path.Groups[1].Value.Trim('/').Length > 0 ? "/" : "") + "NU/",
                        Name = title.Success ? WebUtility.HtmlDecode(title.Groups[1].Value) : segments[0]
                    };
                }

                Match next = Regex.Match(html, @"location(?:\.href)?\s*=\s*[""']([^""']+)[""']");
                if (!next.Success)
                    return null;
                page = new Uri(new Uri(page), next.Groups[1].Value).AbsoluteUri;
            }

            return null;
        }

        /// <summary>
        /// The rounds of the events of a Microplus competition with their results published (one unit per round: its results file
        /// has all the heats, each swimmer with his heat), without their results.
        /// </summary>
        public static List<SwimOfficialUnit> MicroplusSchedule(SwimMicroplusCompetition c)
        {
            List<SwimOfficialUnit> units = new List<SwimOfficialUnit>();
            JObject counters = c == null ? null : GetJson(c.Files + "Contatori.json");
            JArray files = counters == null ? null : counters["contatori"] as JArray;
            if (files == null)
                return units;

            HashSet<string> results = new HashSet<string>(files.Select(f => Str(f["nomefile"])).Where(n => n.Contains("CLAS")), StringComparer.OrdinalIgnoreCase);
            foreach (string category in files.Select(f => Str(f["c0"])).Where(x => x.Length > 0).Distinct())
            {
                JObject schedule = GetJson(c.Files + "ScheduleByEvent_" + category + ".JSON");
                JArray events = schedule == null ? null : schedule["e"] as JArray;
                if (events == null)
                    continue;

                foreach (JToken e in events)
                {
                    string ev = Str(e["c1"]), round = Str(e["c2"]), part = Str(e["c3"]);
                    string file = MicroplusFile(category, ev, round, part);
                    if (!results.Contains(file))
                        continue;

                    SwimOfficialUnit u = new SwimOfficialUnit
                    {
                        Source = "microplus",
                        CompetitionCode = c.Files,
                        UnitCode = file,
                        Event = Str(e["d_en"]),
                        Category = Str(e["d3_en"]),
                        Phase = Str(e["d1_en"]),
                        Round = Round("", Str(e["d1_en"])),
                        Gender = CategoryGender(Str(e["d3_en"]), category),
                        Date = DayMonthYear(Str(e["gi"]))
                    };
                    ParseEvent(u.Event, out u.Distance, out u.Style, out u.Relay);
                    if (u.Distance > 0)
                        units.Add(u);
                }
            }

            return units;
        }

        /// <summary>
        /// The file of the results of a round of the files of a Microplus timing, by the codes of its category, event, round and part
        /// ("ASM", "003", "001", "001": "NUASM003CLAS01 001.JSON").
        /// </summary>
        public static string MicroplusFile(string category, string ev, string round, string part)
        {
            string r = round ?? "";
            return "NU" + (category ?? "") + (ev ?? "") + "CLAS" + (r.Length == 3 ? r.Substring(1) : r) + " " + (part ?? "") + ".JSON";
        }

        /// <summary>The results of a round of a Microplus competition (its entries, each with its heat; false when not read).</summary>
        public static bool MicroplusResults(SwimOfficialUnit unit)
        {
            JObject o = GetJson(unit.CompetitionCode + Uri.EscapeDataString(unit.UnitCode));
            JArray data = o == null ? null : o["data"] as JArray;
            if (data == null)
                return false;

            // The columns of the times: "R.T.", "50m", "100m"…, "FINISH".
            List<string> columns = new List<string>();
            JArray details = o.SelectToken("ExtraDetails.Eng") as JArray;
            if (details != null)
                columns.AddRange(details.Select(d => Str(d["Field"]).ToUpperInvariant()));

            unit.Entries.Clear();
            foreach (JToken d in data)
            {
                SwimOfficialEntry e = new SwimOfficialEntry
                {
                    Heat = Int(d["b"]),
                    Lane = Int(d["PlaLane"]),
                    Code = Str(d["PlaCod"]),
                    Nation = Str(d["PlaNat"]),
                    BirthYear = Int(d["PlaBirth"]),
                    Club = Str(d["TeamDescrIta"]).Length > 0 ? Str(d["TeamDescrIta"]) : Str(d["PlaTeamCod"]),
                    Gender = unit.Gender == "X" ? "" : unit.Gender,
                    Time = Time(Str(d["MemPrest"]))
                };
                if (!e.Time.HasValue)
                    e.Status = Str(d["MemPrest"]);

                // The names as published: in Greek letters, or in Latin ones.
                string family = Str(d["PlaSurname"]), given = Str(d["PlaName"]);
                if (SwimNameMatch.HasGreek(family + given))
                {
                    e.FamilyName = family;
                    e.GivenName = given;
                }
                else
                {
                    e.FamilyNameLatin = family;
                    e.GivenNameLatin = given;
                }

                SortedDictionary<double, double> at = new SortedDictionary<double, double>();
                JArray fields = d["MemFields"] as JArray;
                for (int i = 0; fields != null && i < fields.Count && i < columns.Count; i++)
                {
                    double? value = Time(Str(fields[i]["V"]));
                    if (!value.HasValue)
                        continue;

                    Match m = Regex.Match(columns[i], @"^(\d+)\s*M$");
                    if (columns[i].Replace(".", "").Replace(" ", "") == "RT")
                        e.Reaction = value;
                    else if (m.Success)
                        at[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)] = value.Value;
                }

                e.Splits = SplitsEvery50(at, unit.Distance);
                unit.Entries.Add(e);
            }

            return true;
        }

        public const string WorldAquaticsApi = "https://api.worldaquatics.com/fina/";

        /// <summary>The competition of a World Aquatics link (worldaquatics.com/competitions/4725/…): its id, 0 when it is not one.</summary>
        public static int WorldAquaticsCompetition(string link)
        {
            Match m = Regex.Match(link ?? "", @"worldaquatics\.com/competitions/(\d+)", RegexOptions.IgnoreCase);
            int id;
            return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out id) ? id : 0;
        }

        /// <summary>
        /// The swimming events of a World Aquatics competition (one unit per event, its heats and results not read yet: see
        /// WorldAquaticsHeats).
        /// </summary>
        public static List<SwimOfficialUnit> WorldAquaticsEvents(int competition)
        {
            List<SwimOfficialUnit> units = new List<SwimOfficialUnit>();
            JObject o = GetJson(WorldAquaticsApi + "competitions/" + competition.ToString(CultureInfo.InvariantCulture) + "/events");
            JArray sports = o == null ? null : o["Sports"] as JArray;
            JToken swimming = sports == null ? null : sports.FirstOrDefault(s => Str(s["Code"]) == "SW");
            JArray list = swimming == null ? null : swimming["DisciplineList"] as JArray;
            if (list == null)
                return units;

            foreach (JToken d in list)
            {
                SwimOfficialUnit u = new SwimOfficialUnit
                {
                    Source = "worldaquatics",
                    CompetitionCode = competition.ToString(CultureInfo.InvariantCulture),
                    UnitCode = Str(d["Id"]),
                    Event = Str(d["DisciplineName"]),
                    Category = Str(d["Gender"]),
                    Gender = CategoryGender(Str(d["Gender"]), "")
                };
                ParseEvent(u.Event, out u.Distance, out u.Style, out u.Relay);
                if (u.Distance > 0 && u.UnitCode.Length > 0)
                    units.Add(u);
            }

            return units;
        }

        /// <summary>
        /// The heats (semifinals, finals) of an event of World Aquatics with their results: the lane, the final time, the cumulative
        /// splits, the reaction time and the athlete's World Aquatics code (IfId). Empty when it could not be read.
        /// </summary>
        public static List<SwimOfficialUnit> WorldAquaticsHeats(SwimOfficialUnit ev)
        {
            List<SwimOfficialUnit> heats = new List<SwimOfficialUnit>();
            JObject o = GetJson(WorldAquaticsApi + "events/" + Uri.EscapeDataString(ev.UnitCode));
            JArray list = o == null ? null : o["Heats"] as JArray;
            if (list == null)
                return heats;

            foreach (JToken h in list)
            {
                string phase = Str(h["PhaseName"]), name = Str(h["Name"]);
                if (phase.Equals("Summary", StringComparison.OrdinalIgnoreCase) || Str(h["IsSummary"]).Equals("true", StringComparison.OrdinalIgnoreCase))
                    continue;

                Match number = Regex.Match(name, @"(\d+)\s*$");
                SwimOfficialUnit u = new SwimOfficialUnit
                {
                    Source = ev.Source,
                    CompetitionCode = ev.CompetitionCode,
                    UnitCode = Str(h["UnitCode"]).Length > 0 ? Str(h["UnitCode"]) : ev.UnitCode + "/" + name,
                    Event = ev.Event,
                    Distance = ev.Distance,
                    Style = ev.Style,
                    Relay = ev.Relay,
                    Gender = ev.Gender,
                    Category = ev.Category,
                    Phase = phase,
                    Round = Round("", phase + " " + name),
                    Heat = number.Success ? int.Parse(number.Groups[1].Value, CultureInfo.InvariantCulture) : 1,
                    Date = Date(h["Date"])
                };

                JArray results = h["Results"] as JArray;
                foreach (JToken r in results ?? new JArray())
                {
                    SwimOfficialEntry e = new SwimOfficialEntry
                    {
                        Heat = u.Heat,
                        Lane = Int(r["Lane"]),
                        IfId = Str(r["GmsId"]),
                        FamilyNameLatin = Str(r["LastName"]),
                        GivenNameLatin = Str(r["FirstName"]),
                        Nation = Str(r["NAT"]),
                        Gender = u.Gender == "X" ? "" : u.Gender,
                        Time = Time(Str(r["Time"])),
                        Reaction = Time(Str(r["RT"]))
                    };
                    if (!e.Time.HasValue)
                        e.Status = Str(r["Time"]);

                    // The age at the race only: the year of birth one of two (left unknown).
                    SortedDictionary<double, double> at = new SortedDictionary<double, double>();
                    JArray splits = r["Splits"] as JArray;
                    foreach (JToken s in splits ?? new JArray())
                    {
                        Match m = Regex.Match(Str(s["Distance"]), @"^(\d+)\s*m$", RegexOptions.IgnoreCase);
                        double? t = Time(Str(s["Time"]));
                        if (m.Success && t.HasValue)
                            at[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)] = t.Value;
                    }

                    e.Splits = SplitsEvery50(at, u.Distance);
                    u.Entries.Add(e);
                }

                heats.Add(u);
            }

            return heats;
        }

        /// <summary>
        /// The swimmers of World Aquatics with this name (its public search of athletes: a part of the name, either order; since 2.8.1).
        /// Empty when none or it could not be read.
        /// </summary>
        public static List<SwimWaAthlete> WorldAquaticsAthletes(string name)
        {
            List<SwimWaAthlete> athletes = new List<SwimWaAthlete>();
            if (string.IsNullOrWhiteSpace(name))
                return athletes;

            JObject o = GetJson(WorldAquaticsApi + "athletes?name=" + Uri.EscapeDataString(name.Trim()) + "&discipline=SW&pageSize=40");
            JArray list = o == null ? null : o["content"] as JArray;
            foreach (JToken a in list ?? new JArray())
            {
                JArray disciplines = a["disciplines"] as JArray;
                if (disciplines != null && disciplines.Count > 0 && !disciplines.Any(d => Str(d) == "SW"))
                    continue;
                DateTime? born = Date(a["dateOfBirth"]);
                SwimWaAthlete w = new SwimWaAthlete
                {
                    Id = Str(a["id"]),
                    PersonId = Str(a["providerId"]),
                    FirstName = Str(a["firstName"]),
                    LastName = Str(a["lastName"]),
                    Nation = Str(a["nationality"]),
                    Gender = Gender(Str(a["gender"])),
                    BirthYear = born.HasValue ? born.Value.Year : 0
                };
                if (w.Id.Length > 0 && (w.FirstName.Length > 0 || w.LastName.Length > 0))
                    athletes.Add(w);
            }

            return athletes;
        }

        /// <summary>
        /// The athlete's code of the World Aquatics results ("GmsId", the code of the registry's international athletes "WA…"): from one
        /// of his individual results (its competition by the day and the name, its event, his row by his person's id); the
        /// competitions of World Aquatics first (World Championships, World Cup, Olympic Games: only their events have names and the
        /// code in the results), the last first; at most four competitions tried. "" when not found (the athlete is then registered
        /// without it).
        /// </summary>
        public static string WorldAquaticsGmsId(SwimWaAthlete a)
        {
            if (a == null || a.Id.Length == 0 || a.PersonId.Length == 0)
                return "";

            JObject o = GetJson(WorldAquaticsApi + "athletes/" + Uri.EscapeDataString(a.Id) + "/results");
            JArray list = o == null ? null : o["Results"] as JArray;
            if (list == null)
                return "";

            List<JToken> individual = list.Where(r => Str(r["SportCode"]) == "SW" && Date(r["Date"]).HasValue &&
                Str(r["DisciplineName"]).IndexOf("RELAY", StringComparison.OrdinalIgnoreCase) < 0)
                .OrderByDescending(r => WorldAquaticsHosted(Str(r["CompetitionType"])))
                .ThenByDescending(r => Date(r["Date"]).Value).ToList();
            HashSet<string> tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JToken r in individual)
            {
                string competition = Str(r["CompetitionName"]);
                if (competition.Length == 0 || !tried.Add(competition))
                    continue;
                if (tried.Count > 4)
                    break;

                DateTime day = Date(r["Date"]).Value.Date;
                string window = "&venueDateFrom=" + Uri.EscapeDataString(day.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T00:00:00+00:00") +
                    "&venueDateTo=" + Uri.EscapeDataString(day.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T23:59:00+00:00");
                JObject found = GetJson(WorldAquaticsApi + "competitions?pageSize=100&disciplines=SW" + window);
                JArray competitions = found == null ? null : found["content"] as JArray;
                JToken c = competitions == null ? null : competitions.FirstOrDefault(x =>
                    string.Equals(Str(x["name"]), competition, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Str(x["officialName"]), competition, StringComparison.OrdinalIgnoreCase));
                if (c == null)
                    continue;

                JObject events = GetJson(WorldAquaticsApi + "competitions/" + Str(c["id"]) + "/events");
                JArray sports = events == null ? null : events["Sports"] as JArray;
                JToken swimming = sports == null ? null : sports.FirstOrDefault(s => Str(s["Code"]) == "SW");
                JArray disciplines = swimming == null ? null : swimming["DisciplineList"] as JArray;
                JToken d = disciplines == null ? null : disciplines.FirstOrDefault(x =>
                    string.Equals(Str(x["DisciplineName"]), Str(r["DisciplineName"]), StringComparison.OrdinalIgnoreCase));
                if (d == null)
                    continue;

                JObject ev = GetJson(WorldAquaticsApi + "events/" + Uri.EscapeDataString(Str(d["Id"])));
                JArray heats = ev == null ? null : ev["Heats"] as JArray;
                foreach (JToken h in heats ?? new JArray())
                {
                    foreach (JToken x in (h["Results"] as JArray) ?? new JArray())
                    {
                        if (string.Equals(Str(x["PersonId"]), a.PersonId, StringComparison.OrdinalIgnoreCase) && Str(x["GmsId"]).Length > 0)
                            return Str(x["GmsId"]);
                    }
                }
            }

            return "";
        }

        /// <summary>
        /// The title of a web page (its &lt;title&gt;, the part before the "#" of the link), "" when it cannot be read (since 2.8.2: the
        /// competition of a results page whose results are not read).
        /// </summary>
        public static string PageTitle(string link)
        {
            if (string.IsNullOrWhiteSpace(link))
                return "";

            string url = link.Trim();
            int hash = url.IndexOf('#');
            if (hash >= 0)
                url = url.Substring(0, hash);
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps))
                return "";

            string html = FetchText(u.AbsoluteUri);
            if (string.IsNullOrEmpty(html))
                return "";
            Match m = Regex.Match(html, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return m.Success ? WebUtility.HtmlDecode(Regex.Replace(m.Groups[1].Value, @"\s+", " ")).Trim() : "";
        }

        /// <summary>A competition of World Aquatics by its type ("World Championships", "Swimming World Cup", "Olympic Games").</summary>
        private static bool WorldAquaticsHosted(string type)
        {
            return type.IndexOf("World", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("Olympic", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>"M", "F", "X" of a category of Microplus ("WOMEN - GENERAL", "MEN - JUNIORS", its code "ASF").</summary>
        private static string CategoryGender(string name, string code)
        {
            string s = (name ?? "").Trim().ToUpperInvariant();
            if (s == "M" || s == "W" || s == "F" || s == "X")
                return s == "W" ? "F" : s;
            if (s.Contains("MIX"))
                return "X";
            if (s.Contains("WOMEN") || s.Contains("GIRL") || s.Contains("FEMALE") || s.Contains("ΓΥΝΑΙΚ") || s.Contains("ΚΟΡΑΣ"))
                return "F";
            if (s.Contains("MEN") || s.Contains("BOY") || s.Contains("MALE") || s.Contains("ΑΝΔΡ") || s.Contains("ΑΓΟΡ"))
                return "M";
            string c = (code ?? "").ToUpperInvariant();
            return c.EndsWith("F", StringComparison.Ordinal) ? "F" : c.EndsWith("M", StringComparison.Ordinal) ? "M" : "";
        }

        /// <summary>"26/04/2024".</summary>
        private static DateTime? DayMonthYear(string text)
        {
            DateTime d;
            return DateTime.TryParseExact((text ?? "").Trim(), new[] { "d/M/yyyy", "dd/MM/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)
                ? d : (DateTime?)null;
        }

        /// <summary>The GETs of the sources (the tests give their samples instead).</summary>
        internal static Func<string, JObject> Fetch = FetchJson;
        internal static Func<string, string> FetchPage = FetchText;

        private static JObject GetJson(string url)
        {
            return Fetch(url);
        }

        private static string GetText(string url)
        {
            return FetchPage(url);
        }

        /// <summary>A GET of a page (null when it fails; the reason in the log). TLS 1.2, 20 s.</summary>
        private static string FetchText(string url)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Timeout = 20000;
                request.ReadWriteTimeout = 20000;
                request.UserAgent = "Kinovea-SwimAnalysis";
                string referer = RefererFor(url);
                if (referer != null)
                    request.Referer = referer;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (Exception e)
            {
                log.Error("Could not read " + url + ".", e);
                return null;
            }
        }

        /// <summary>A GET of JSON (null when it fails; the reason in the log). TLS 1.2, 20 s.</summary>
        /// <summary>
        /// The page a request comes from, as a browser sends it with the results' own pages (the KOE live results answer "401"
        /// without it): the site, the World Aquatics site for its API, the competition's folder of a Microplus site.
        /// </summary>
        private static string RefererFor(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u))
                return null;
            string host = u.Host.ToLowerInvariant();
            if (host.EndsWith("worldaquatics.com", StringComparison.Ordinal))
                return "https://www.worldaquatics.com/";
            if (host == MicroplusHost && u.Segments.Length > 1)
                return u.Scheme + "://" + u.Host + "/" + u.Segments[1];
            return u.Scheme + "://" + u.Host + "/";
        }

        private static JObject FetchJson(string url)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Accept = "application/json";
                request.Timeout = 20000;
                request.ReadWriteTimeout = 20000;
                request.UserAgent = "Kinovea-SwimAnalysis";
                string referer = RefererFor(url);
                if (referer != null)
                    request.Referer = referer;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    return JObject.Parse(reader.ReadToEnd());
                }
            }
            catch (Exception e)
            {
                log.Error("Could not read the official results at " + url + ".", e);
                return null;
            }
        }
    }
}
