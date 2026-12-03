#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Kinovea.Services;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.42.0) The swimmers of a relay in the page of the race: the four legs in their order, each with its style, its swimmer (found
    /// in the KOE App from the official results, or chosen: ▾ for the alike ones or the search of the KOE App; or a name only), how
    /// he was found and the official time of his leg. Only for a relay of four.
    /// </summary>
    public partial class FormSwimAnalysis
    {
        private Label relayRowLabel;
        private TableLayoutPanel relayTable;
        private readonly Label[] legStyle = new Label[4];
        private readonly TextBox[] legName = new TextBox[4];
        private readonly Label[] legNote = new Label[4];
        private readonly Button[] legPick = new Button[4];
        private readonly Label[] legTime = new Label[4];
        private Label relayHint;

        /// <summary>The leg whose swimmer the analyst looks for in the list of the KOE App above (0: none, the list is the race's athlete).</summary>
        private int relayTarget;

        /// <summary>The row of the swimmers of the relay in the table of the page (hidden for a race that is not a relay).</summary>
        private void AddRelayRow(TableLayoutPanel table)
        {
            relayTable = new TableLayoutPanel { ColumnCount = 5, RowCount = 5, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0) };
            relayTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            relayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            relayTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            relayTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            relayTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int k = 0; k < 4; k++)
            {
                int leg = k + 1;
                relayTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                legStyle[k] = new Label { AutoSize = true, ForeColor = SwimTheme.Dim, Margin = new Padding(0, 6, 6, 0) };
                legName[k] = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 4, 2), Font = SwimTheme.Ui(8.5f, FontStyle.Bold) };
                legNote[k] = new Label { AutoSize = true, Margin = new Padding(2, 6, 4, 0), Cursor = Cursors.Hand };
                legPick[k] = new SwimNoFocusButton { Text = "▾", Width = 40, Height = 24, Margin = new Padding(0, 1, 4, 1) };
                legTime[k] = new Label { AutoSize = true, ForeColor = SwimTheme.Text, Margin = new Padding(4, 6, 0, 0), Font = SwimTheme.Ui(8.5f, FontStyle.Bold) };

                TextBox box = legName[k];
                Button pick = legPick[k];
                box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        CommitLegName(leg);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                };
                box.Leave += (s, e) => CommitLegName(leg);
                pick.Click += (s, e) => ShowLegMenu(leg, pick);
                legNote[k].Click += (s, e) => ShowLegMenu(leg, pick);
                toolTip.SetToolTip(box, SwimLang.T("Ο κολυμβητής του σκέλους. Από το KOE App (▾) η ανάλυση του σκέλους του πηγαίνει στην καρτέλα του· ένα όνομα που γράφεις εδώ μένει μόνο στην αναφορά."));
                toolTip.SetToolTip(pick, SwimLang.T("Οι αθλητές του KOE App που μπορεί να είναι αυτός, ή αναζήτηση στη λίστα του KOE App."));

                relayTable.Controls.Add(legStyle[k], 0, k);
                relayTable.Controls.Add(legName[k], 1, k);
                relayTable.Controls.Add(legNote[k], 2, k);
                relayTable.Controls.Add(legPick[k], 3, k);
                relayTable.Controls.Add(legTime[k], 4, k);
            }

            relayTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            relayHint = new Label { AutoSize = false, Dock = DockStyle.Fill, Height = 34, ForeColor = SwimTheme.Dim, Margin = new Padding(0, 2, 0, 0) };
            relayTable.Controls.Add(relayHint, 0, 4);
            relayTable.SetColumnSpan(relayHint, 5);

            int row = table.RowCount;
            table.RowCount = row + 1;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            relayRowLabel = new Label { Text = SwimLang.T("Κολυμβητές σκυταλοδρομίας"), AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(3, 7, 3, 3) };
            relayTable.Margin = new Padding(3);
            table.Controls.Add(relayRowLabel, 0, row);
            table.Controls.Add(relayTable, 1, row);
        }

        /// <summary>The swimmers of the relay as the race has them (the row hidden for another race).</summary>
        private void RefreshRelayLegs()
        {
            if (relayTable == null)
                return;

            SwimRace r = manager.Race;
            bool relay = r != null && r.IsRelayOfFour;
            relayTable.Visible = relayRowLabel.Visible = relay;
            if (!relay)
            {
                relayTarget = 0;
                return;
            }

            int legDistance = r.LegDistance;
            for (int k = 0; k < 4; k++)
            {
                int leg = k + 1;
                SwimRelayLeg l = r.RelayLeg(leg);
                legStyle[k].Text = string.Format(CultureInfo.InvariantCulture, "{0} · {1} · {2}–{3}", leg, SwimPresets.StyleName(r.LegStyle(leg)),
                    (leg - 1) * legDistance, leg * legDistance);
                if (!legName[k].Focused)
                    legName[k].Text = l != null ? l.Athlete : "";

                string note = SwimAnalysisManager.LegNote(l);
                legNote[k].Text = note;
                legNote[k].ForeColor = l != null && l.HasAthlete ? SwimTheme.Green : note.StartsWith("⚠", StringComparison.Ordinal) ? colorWarn : SwimTheme.Faint;
                string time = l != null && l.OfficialTime.HasValue ? SwimReference.FormatTime(l.OfficialTime.Value) : "";
                if (l != null && l.OfficialExchange.HasValue)
                    time += (time.Length > 0 ? "  " : "") + (leg == 1 ? SwimLang.T("αντ. ") : SwimLang.T("αλλ. ")) +
                        l.OfficialExchange.Value.ToString("0.00", CultureInfo.InvariantCulture);
                legTime[k].Text = time;
                legTime[k].Visible = time.Length > 0;
            }

            RefreshRelayHint();
        }

        private void RefreshRelayHint()
        {
            if (relayHint == null)
                return;

            SwimRace r = manager.Race;
            if (relayTarget > 0)
            {
                relayHint.ForeColor = SwimTheme.Amber;
                relayHint.Text = string.Format(CultureInfo.InvariantCulture,
                    SwimLang.T("Σκέλος {0}: γράψε στην αναζήτηση του KOE App (πάνω) και διάλεξε τον κολυμβητή στη λίστα. Esc: ακύρωση."), relayTarget);
                return;
            }

            relayHint.ForeColor = SwimTheme.Dim;
            bool any = r != null && r.RelayLegs != null && r.RelayLegs.Any(l => !string.IsNullOrWhiteSpace(l.Athlete));
            relayHint.Text = any
                ? SwimLang.T("Κάθε κολυμβητής από το KOE App παίρνει την ανάλυση του σκέλους του στην καρτέλα του. ▾: άλλος αθλητής του KOE App.")
                : SwimLang.T("Οι κολυμβητές μπαίνουν μόνοι τους με τα επίσημα αποτελέσματα (🔗 ή 📋 πιο πάνω), ή διάλεξέ τους με ▾.");
        }

        /// <summary>The name typed for a leg: his name only (not the KOE App) when it is not the swimmer's name it had.</summary>
        private void CommitLegName(int leg)
        {
            if (updating || manager.Race == null || !manager.Race.IsRelayOfFour)
                return;

            SwimRelayLeg l = manager.Race.RelayLeg(leg);
            string text = legName[leg - 1].Text.Trim();
            if (text == (l != null ? (l.Athlete ?? "").Trim() : ""))
                return;
            manager.SetRelayLegName(leg, text);
        }

        /// <summary>
        /// The menu of a leg: the athletes of the KOE App who may be its swimmer (from the official results), the search of the KOE App
        /// for it, no swimmer.
        /// </summary>
        private void ShowLegMenu(int leg, Control anchor)
        {
            SwimRace r = manager.Race;
            if (r == null || !r.IsRelayOfFour)
                return;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Closed += (s, e) => BeginInvoke((Action)(() => menu.Dispose()));
            List<SwimAthlete> candidates = manager.RelayLegCandidates(leg);
            foreach (SwimAthlete a in candidates)
            {
                SwimAthlete chosen = a;
                string about = string.Join(" · ", new[] { a.BirthYear, a.Club, SwimLang.T("ΑΜ ") + a.Id }.Where(x => !string.IsNullOrEmpty(x) && x.Trim().Length > 0).ToArray());
                ToolStripMenuItem item = new ToolStripMenuItem(a.Name + "    " + about);
                SwimRelayLeg l = r.RelayLeg(leg);
                item.Checked = l != null && l.AthleteId == a.Id;
                item.Click += (s, e) =>
                {
                    relayTarget = 0;
                    manager.SetRelayLegAthlete(leg, chosen);
                };
                menu.Items.Add(item);
            }

            if (candidates.Count > 0)
                menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem search = new ToolStripMenuItem(SwimLang.T("🔍 Αναζήτηση στο KOE App (όνομα ή ΑΜ)…"));
            search.Click += (s, e) => StartLegSearch(leg);
            menu.Items.Add(search);

            SwimRelayLeg current = r.RelayLeg(leg);
            if (current != null && !string.IsNullOrWhiteSpace(current.Athlete))
            {
                ToolStripMenuItem none = new ToolStripMenuItem(SwimLang.T("✕ Χωρίς κολυμβητή"));
                none.Click += (s, e) =>
                {
                    relayTarget = 0;
                    manager.SetRelayLegName(leg, "");
                };
                menu.Items.Add(none);
            }

            menu.Show(anchor, new Point(0, anchor.Height));
        }

        /// <summary>The search of the KOE App above looks for the leg's swimmer: his family name in it, the list ready.</summary>
        private void StartLegSearch(int leg)
        {
            relayTarget = leg;
            SwimRelayLeg l = manager.Race != null ? manager.Race.RelayLeg(leg) : null;
            string name = l != null ? (l.OfficialName.Length > 0 ? l.OfficialName : l.Athlete) : "";
            string family = (name ?? "").Trim().Split(' ').FirstOrDefault() ?? "";
            tbAthleteSearch.Text = family.Length >= 2 ? family : "";
            tbAthleteSearch.Focus();
            tbAthleteSearch.SelectAll();
            RefreshRelayHint();
        }

        /// <summary>An athlete chosen in the list of the KOE App while it looks for a leg's swimmer: he is that leg's (true).</summary>
        private bool ChooseLegAthlete(SwimAthlete athlete)
        {
            if (relayTarget <= 0 || athlete == null || manager.Race == null || !manager.Race.IsRelayOfFour)
                return false;

            int leg = relayTarget;
            relayTarget = 0;
            manager.SetRelayLegAthlete(leg, athlete);
            tbAthleteSearch.Text = "";
            RefreshRelayHint();
            return true;
        }

        /// <summary>Esc in the search: it is the race's athlete's again.</summary>
        private bool CancelLegSearch()
        {
            if (relayTarget <= 0)
                return false;
            relayTarget = 0;
            tbAthleteSearch.Text = "";
            RefreshRelayHint();
            return true;
        }

        #region (2.46.0) The start of each leg
        // A relay: the tab of the start shows the start of the leg of the video (or the one chosen above it): the first leg as the race
        // (the start table), the others from the touch before them (the analyst: «όταν αλλάζει ο αθλητής να ξεκινάει από την αρχή η
        // ανάλυση ... σαν σήμα εκκίνησης ο τερματισμός του προηγούμενου από το επίσημο πέρασμα. Για να υπολογίζεται και ο χρόνος αλλαγής.»).
        private TableLayoutPanel startTable;
        private FlowLayoutPanel legStartStrip;
        private readonly Button[] legStartButtons = new Button[4];
        private Label legStartFollow;
        private TableLayoutPanel legStartTable;
        private Label lblLegSignal;
        private Label lblLegExchange;
        private Label lblLegEntry;
        private Label lblLegKicks;
        private Label lblLegBreakout;
        private Label lblLegSplitTitle;
        private Label lblLegSplit;
        private Label lblLegSpeeds;
        private SwimDecimalBox tbLegEntryDist;
        private SwimDecimalBox tbLegBreakoutDist;
        private Color legBreakoutColor = Color.Empty;

        /// <summary>The leg chosen with its button (0: the leg of the video) and the leg of the video then (the choice holds until it changes).</summary>
        private int chosenStartLeg;
        private int chosenFromLeg;

        /// <summary>The leg shown in the tab of the start (1: the race's start, also for a race that is not a relay) and the video's leg then.</summary>
        private int shownStartLeg = 1;
        private int shownVideoLeg = 1;

        /// <summary>
        /// What the tab of the start shows (the buttons of the legs; the table of a leg in place of the race's), as set: not read back from
        /// the controls, whose Visible is false while the tab is not the one shown (set from there, the race's table stayed under the leg's).
        /// </summary>
        private bool? legStripShown;
        private bool? legTableShown;

        /// <summary>The buttons of the legs above the table of the start and the table of the start of a leg (hidden until a relay needs them).</summary>
        private void BuildLegStart()
        {
            legStartStrip = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0), Padding = new Padding(0, 0, 0, 6), Visible = false };
            legStartStrip.Controls.Add(new Label { Text = SwimLang.T("Εκκίνηση του σκέλους:"), AutoSize = true, Font = valueFont, ForeColor = colorValue, Margin = new Padding(0, 8, 6, 3) });
            for (int k = 0; k < 4; k++)
            {
                int leg = k + 1;
                Button b = new SwimNoFocusButton { Text = leg.ToString(CultureInfo.InvariantCulture), AutoSize = true, Height = 26, Margin = new Padding(0, 3, 4, 3) };
                b.Click += (s, e) => ChooseStartLeg(leg);
                toolTip.SetToolTip(b, leg == 1
                    ? SwimLang.T("Η εκκίνηση του αγώνα (1ο σκέλος): σήμα, αντίδραση, αποδέσμευση, είσοδος, έξοδος, 15μ.")
                    : string.Format(CultureInfo.InvariantCulture, SwimLang.T("Η εκκίνηση του σκέλους {0}: από την επαφή του προηγούμενου (το επίσημο πέρασμα) η αλλαγή, η είσοδος, η έξοδος και τα 15μ. του σκέλους."), leg));
                legStartButtons[k] = b;
                legStartStrip.Controls.Add(b);
            }

            legStartFollow = new Label { AutoSize = true, ForeColor = SwimTheme.Dim, Margin = new Padding(6, 8, 0, 3) };
            legStartStrip.Controls.Add(legStartFollow);

            legStartTable = NewEventTable();
            legStartTable.Visible = false;
            lblLegSignal = ValueLabel();
            AddEventRow(legStartTable, SwimLang.T("Σήμα εκκίνησης"), null, null,
                SwimLang.T("Η επαφή του προηγούμενου κολυμβητή: ο επίσημος χρόνος του περάσματος όπου υπάρχει, αλλιώς το S σου. Από εκεί μετράνε οι χρόνοι του σκέλους."), lblLegSignal);
            lblLegExchange = ValueLabel();
            AddEventRow(legStartTable, SwimLang.T("Αλλαγή (επαφή → πόδια φεύγουν)"), PlayerScreenCommands.SwimFeetOff, SwimLang.T("Αποδέσμευση"),
                SwimLang.T("Τα πόδια του κολυμβητή φεύγουν από τον βατήρα: ο χρόνος της αλλαγής από την επαφή (επιτρέπεται ως −0.03 s, ζώνη 0.10–0.20 s)."), lblLegExchange);
            lblLegEntry = ValueLabel();
            tbLegEntryDist = new SwimDecimalBox { Width = 74, Seed = (decimal)SwimBarEvents.SeedEntry, Margin = new Padding(3, 3, 2, 3) };
            tbLegEntryDist.TextChanged += (s, e) => CommitLegDistance(true);
            SetBoxTip(tbLegEntryDist, DistanceHelp);
            AddEventRow(legStartTable, SwimLang.T("Είσοδος κεφαλιού στο νερό"), PlayerScreenCommands.SwimEntry, SwimLang.T("Είσοδος κεφαλιού"),
                SwimLang.T("Το κεφάλι μπαίνει στο νερό: χρόνος από την επαφή και πτήση (πόδια → είσοδος). Η απόσταση μετριέται από τον τοίχο της αλλαγής."),
                lblLegEntry, Caption(SwimLang.T("απόσταση:")), tbLegEntryDist, DistanceUnit(),
                LegPickButton(SwimPickTarget.TurnEntry, SwimLang.T("Κλικ στο βίντεο εκεί που το κεφάλι μπαίνει στο νερό: η απόσταση από τον τοίχο της αλλαγής.")));
            lblLegKicks = ValueLabel();
            AddEventRow(legStartTable, SwimLang.T("Υποβρύχιοι δελφινισμοί"), PlayerScreenCommands.SwimKick, SwimLang.T("Δελφινισμός"),
                SwimLang.T("Ένα πάτημα για κάθε υποβρύχιο δελφινισμό."), lblLegKicks);
            lblLegBreakout = ValueLabel();
            tbLegBreakoutDist = new SwimDecimalBox { Width = 74, Seed = (decimal)SwimBarEvents.SeedBreakout, Margin = new Padding(3, 3, 2, 3) };
            tbLegBreakoutDist.TextChanged += (s, e) => CommitLegDistance(false);
            SetBoxTip(tbLegBreakoutDist, DistanceHelp);
            AddEventRow(legStartTable, SwimLang.T("Έξοδος από το νερό (κεφάλι)"), PlayerScreenCommands.SwimBreakout, SwimLang.T("Έξοδος"),
                SwimLang.T("Το κεφάλι βγαίνει από το νερό (χρόνος από την επαφή). Η απόσταση μετριέται από τον τοίχο της αλλαγής."),
                lblLegBreakout, Caption(SwimLang.T("απόσταση:")), tbLegBreakoutDist, DistanceUnit(),
                LegPickButton(SwimPickTarget.TurnUnderwater, SwimLang.T("Κλικ στο κεφάλι εκεί που βγαίνει από το νερό: η απόσταση από τον τοίχο της αλλαγής.")));
            lblLegSplit = ValueLabel();
            lblLegSplitTitle = AddEventRow(legStartTable, SwimLang.T("Πέρασμα 15μ. του σκέλους"), PlayerScreenCommands.SwimSplit, SwimLang.T("Πέρασμα"),
                SwimLang.T("Το κεφάλι περνά τα 15μ. του σκέλους (από τον τοίχο της αλλαγής)."), lblLegSplit);
            lblLegSpeeds = ValueLabel();
            AddEventRow(legStartTable, SwimLang.T("Ταχύτητες φάσεων"), null, null, BreakoutSpeedsHelp(false), lblLegSpeeds);
        }

        /// <summary>«📍 Μέτρηση» of a distance of the start of the leg shown (from the wall of its exchange).</summary>
        private Button LegPickButton(SwimPickTarget target, string tooltip)
        {
            Button b = new SwimNoFocusButton { Text = SwimLang.T("📍 Μέτρηση"), AutoSize = true, Height = 26, Margin = new Padding(6, 2, 2, 2) };
            b.Click += (s, e) =>
            {
                int wall = manager.RelayLegWall(shownStartLeg);
                if (wall > 0)
                    manager.BeginMeasure(target, wall);
            };
            toolTip.SetToolTip(b, tooltip + SwimLang.T(" (χρειάζεται βαθμονόμηση: δες κάτω)"));
            return b;
        }

        /// <summary>A leg chosen with its button: shown until the video is in another leg (the leg of the video: follows it again).</summary>
        private void ChooseStartLeg(int leg)
        {
            SwimRace race = manager.Race;
            if (race == null || !race.IsRelayOfFour)
                return;

            int videoLeg = Math.Max(1, manager.RelayLegAt(manager.CurrentRaceTime));
            chosenStartLeg = leg == videoLeg ? 0 : leg;
            chosenFromLeg = videoLeg;
            RefreshLegStart(race, manager.Computed, true);
        }

        /// <summary>The video in another leg than when the tab of the start was filled: the start of its leg (unless one was chosen).</summary>
        private void FollowStartLeg()
        {
            SwimRace race = manager.Race;
            if (race == null || !race.IsRelayOfFour || legStartStrip == null)
                return;

            int videoLeg = Math.Max(1, manager.RelayLegAt(manager.CurrentRaceTime));
            if (videoLeg != shownVideoLeg)
                RefreshLegStart(race, manager.Computed, true);
        }

        /// <summary>
        /// The tab of the start: a relay, the buttons of the legs and the start of the leg shown (the race's table for the first leg, the
        /// leg's table for the others, its times from the touch before it); else the race's table as always.
        /// </summary>
        private void RefreshLegStart(SwimRace race, SwimComputed computed, bool always)
        {
            if (legStartStrip == null || startTable == null)
                return;

            bool relay = race != null && race.IsRelayOfFour && !race.IsTraining && computed != null;
            int videoLeg = relay ? Math.Max(1, manager.RelayLegAt(manager.CurrentRaceTime)) : 1;
            if (!relay || (chosenStartLeg > 0 && chosenFromLeg != videoLeg))
                chosenStartLeg = 0;
            int leg = relay ? (chosenStartLeg > 0 ? chosenStartLeg : videoLeg) : 1;
            bool changed = leg != shownStartLeg || videoLeg != shownVideoLeg;
            shownStartLeg = leg;
            shownVideoLeg = videoLeg;
            if (legStripShown != relay)
            {
                legStartStrip.Visible = relay;
                legStripShown = relay;
            }

            for (int k = 0; k < 4; k++)
            {
                SwimNoFocusButton b = legStartButtons[k] as SwimNoFocusButton;
                if (b != null && b.Primary != (k + 1 == leg))
                    b.Primary = k + 1 == leg;
            }

            if (relay)
            {
                SwimRelayLeg who = race.RelayLeg(leg);
                string name = who != null && !string.IsNullOrEmpty(who.Athlete) ? who.Athlete : "";
                legStartFollow.Text = (chosenStartLeg > 0 ? SwimLang.T("(επιλεγμένο)") : SwimLang.T("(η θέση του βίντεο)")) + (name.Length > 0 ? " · " + name : "");
            }

            bool legShown = relay && leg >= 2;
            if (legTableShown != legShown)
            {
                startTable.Visible = !legShown;
                legStartTable.Visible = legShown;
                legTableShown = legShown;
            }

            if (!legShown || (!changed && !always))
                return;

            int wall = manager.RelayLegWall(leg);
            string unit = race.Unit;
            SwimTurnComputed x = computed.Turns.FirstOrDefault(t => t.Wall == wall);
            SwimRow row = computed.Rows.FirstOrDefault(r => r.D == wall);
            SwimTurnManual manual = race.GetTurn(wall, false);
            SwimRelayLeg current = race.RelayLeg(leg);
            bool touched = x != null && x.Touch.HasValue;
            lblLegSignal.Text = touched
                ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("= επαφή {0}{1} · {2}"), wall, unit, FormatRaceTime(x.Touch.Value)) +
                  (row != null && row.Official ? SwimLang.T(" (επίσημο πέρασμα)") : SwimLang.T(" (το S σου)"))
                : string.Format(CultureInfo.InvariantCulture, SwimLang.T("η επαφή των {0}{1} δεν έχει χρόνο ακόμα: S εκεί ή ο επίσημος χρόνος στον «Τερματισμό & ΔΑΚ»"), wall, unit);
            lblLegSignal.ForeColor = touched ? colorOk : colorWarn;
            if (x != null && x.TurnTime.HasValue)
            {
                double t0 = x.TurnTime.Value;
                lblLegExchange.Text = SwimRelay.Signed(t0) + " s · " + SwimRelay.Verdict(t0) +
                    (current != null && current.OfficialExchange.HasValue ? SwimLang.T(" · επίσημη ") + current.OfficialExchange.Value.ToString("0.00", CultureInfo.InvariantCulture) : "");
                lblLegExchange.ForeColor = SwimRelay.Zone(t0) == 2 ? colorOk : SwimRelay.Zone(t0) == 0 ? colorError : colorWarn;
            }
            else
            {
                lblLegExchange.Text = "–";
                lblLegExchange.ForeColor = colorValue;
            }

            lblLegEntry.Text = x != null && x.Entry.HasValue
                ? Seconds(x.LegTime(x.Entry)) + (x.FlightTime.HasValue ? SwimLang.T(" · πτήση ") + Seconds(x.FlightTime) : "") : "–";
            lblLegKicks.Text = x != null && x.Kicks.HasValue && x.Kicks.Value > 0 ? x.Kicks.Value.ToString(CultureInfo.InvariantCulture) : "–";
            lblLegBreakout.Text = x != null && x.Breakout.HasValue
                ? Seconds(x.LegTime(x.Breakout)) + (x.Entry.HasValue ? SwimLang.T(" · κάτω από το νερό ") + Seconds(x.Breakout.Value - x.Entry.Value) : "") : "–";
            int d15 = wall + 15;
            SwimRow r15 = computed.Rows.FirstOrDefault(r => r.D == d15);
            lblLegSplitTitle.Text = race.Mark15Text(string.Format(CultureInfo.InvariantCulture, SwimLang.T("Πέρασμα {0}{1} (15 του σκέλους)"), race.DLabel(d15), unit));
            lblLegSplit.Text = r15 != null && r15.T.HasValue && touched
                ? Seconds(r15.T.Value - x.Touch.Value) + SwimLang.T(" από την επαφή · αγώνας ") + FormatRaceTime(r15.T.Value) : "–";
            lblLegSpeeds.Text = BreakoutSpeedsText(PhaseOf(wall), race, PhaseOf(0));

            bool wasUpdating = updating;
            updating = true;
            try
            {
                tbLegEntryDist.ShowNumber(manual != null ? manual.EntryDist : null);
                tbLegBreakoutDist.ShowNumber(manual != null ? manual.UnderwaterDist : null);
                bool estimated = manual != null && manual.UnderwaterEstimated && manual.UnderwaterDist.HasValue;
                if (legBreakoutColor == Color.Empty)
                    legBreakoutColor = tbLegBreakoutDist.ForeColor;
                tbLegBreakoutDist.ForeColor = estimated ? SwimTheme.Dim : legBreakoutColor;
            }
            finally
            {
                updating = wasUpdating;
            }
        }

        /// <summary>A distance of the start of the leg shown typed: of its exchange (as the bar and the table of the turns write it).</summary>
        private void CommitLegDistance(bool entry)
        {
            if (updating || manager.Race == null)
                return;

            int wall = manager.RelayLegWall(shownStartLeg);
            if (wall <= 0)
                return;

            if (entry)
                manager.SetBarDistance(SwimBarDistance.TurnEntry, wall, tbLegEntryDist.Number);
            else
                manager.SetBarDistance(SwimBarDistance.TurnBreakout, wall, tbLegBreakoutDist.Number);
        }
        #endregion
    }
}
