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
    /// (2.54.0) The page of the technique analysis of swimming (a training video of swims of 25 m, SwimRace.SwimTest): the swims of the video,
    /// their marks with the keys of the program (G R F E K B C T W), the 25 m every 5 m measured as a race, the values of the start or the
    /// push-off and the comparison with another swim (of this video, or kept on this computer: the same swimmer or another).
    /// </summary>
    public partial class FormSwimAnalysis
    {
        private SwimPage tabTechSwim;
        private ComboBox cmbSwimPhase;
        private Label lblSwimPhaseInfo;
        private Label lblSwSignalTitle, lblSwFeetTitle, lblSwEntryTitle, lblSwSplitsTitle, lblSwTouchTitle, lblSwimHint;
        private Label lblSwSignal, lblSwReaction, lblSwFeet, lblSwEntry, lblSwKicks, lblSwBreakout, lblSwSplits, lblSwStrokes, lblSwTouch;
        private Label lblSwStrokesNote;
        private Button btnSwim25;
        private ComboBox cmbSwimCompare;
        private Label lblSwimCompare;
        private DataGridView gridSwim25;
        private DataGridView gridSwimStart;
        private string selectedSwimId;
        private string videoSwimId;

        /// <summary>An item of the list of the comparisons (null snapshot: none).</summary>
        private sealed class SwimCompareItem
        {
            public readonly SwimTestSnapshot Snapshot;
            public readonly string Text;

            public SwimCompareItem(SwimTestSnapshot snapshot, string text)
            {
                Snapshot = snapshot;
                Text = text;
            }

            public override string ToString()
            {
                return Text;
            }
        }

        private SwimPage BuildTechSwimTab()
        {
            SwimPage page = new SwimPage(SwimLang.T("Κολύμβηση 25 μ."));
            page.Padding = new Padding(6);
            TableLayoutPanel bar = PhaseBar(SwimLang.T("Κολύμβηση:"), out cmbSwimPhase, out lblSwimPhaseInfo, p => manager.SeekTo(p.Origin), p => DeletePhase(p));
            cmbSwimPhase.SelectedIndexChanged += (s, e) =>
            {
                if (updating)
                    return;
                PhaseItem item = cmbSwimPhase.SelectedItem as PhaseItem;
                selectedSwimId = item != null ? item.Id : null;
                RefreshTech();
            };

            TableLayoutPanel t = NewEventTable();
            lblSwSignal = ValueLabel();
            lblSwSignalTitle = AddEventRow(t, SwimLang.T("Σήμα εκκίνησης (t = 0)"), PlayerScreenCommands.SwimStart, SwimLang.T("Σήμα"),
                SwimLang.T("Με εκκίνηση: κάθε σήμα (G) ξεκινά μια κολύμβηση (t = 0). Από μέσα: το σήμα, αν δόθηκε, δίνει μόνο την αντίδραση."), lblSwSignal);
            lblSwReaction = ValueLabel();
            AddEventRow(t, SwimLang.T("Αντίδραση (πρώτη κίνηση)"), PlayerScreenCommands.SwimReaction, SwimLang.T("Αντίδραση"),
                SwimLang.T("Η πρώτη κίνηση του αθλητή μετά το σήμα."), lblSwReaction);
            lblSwFeet = ValueLabel();
            lblSwFeetTitle = AddEventRow(t, SwimLang.T("Αποδέσμευση (μπροστινό πόδι)"), PlayerScreenCommands.SwimFeetOff, SwimLang.T("Πόδια"),
                SwimLang.T("Με εκκίνηση: το μπροστινό πόδι αφήνει τον βατήρα. Από μέσα: τα πόδια φεύγουν από τον τοίχο (t = 0, νέα κολύμβηση)."), lblSwFeet);
            lblSwEntry = ValueLabel();
            lblSwEntryTitle = AddEventRow(t, SwimLang.T("Είσοδος κεφαλιού στο νερό"), PlayerScreenCommands.SwimEntry, SwimLang.T("Είσοδος"),
                SwimLang.T("Με εκκίνηση: το κεφάλι μπαίνει στο νερό (τέλος της πτήσης)."), lblSwEntry,
                TechPickButton(SwimLang.T("📍 Απόσταση"), SwimLang.T("Κλικ εκεί που το κεφάλι μπαίνει στο νερό: απόσταση εισόδου."), () => SelectedPhase(cmbSwimPhase), true,
                    SwimPickTarget.EntryHands, SwimPickTarget.PhaseEntry));
            lblSwKicks = ValueLabel();
            AddEventRow(t, SwimLang.T("Υποβρύχιοι δελφινισμοί"), PlayerScreenCommands.SwimKick, SwimLang.T("Δελφινισμός"),
                SwimLang.T("Ένα πάτημα για κάθε δελφινισμό: πλήθος και συχνότητα."), lblSwKicks);
            lblSwBreakout = ValueLabel();
            AddEventRow(t, SwimLang.T("Έξοδος από το νερό (κεφάλι)"), PlayerScreenCommands.SwimBreakout, SwimLang.T("Έξοδος"),
                SwimLang.T("Το κεφάλι βγαίνει από το νερό: τέλος της υποβρύχιας φάσης."), lblSwBreakout,
                TechPickButton(SwimLang.T("📍 Απόσταση"), SwimLang.T("Κλικ στο κεφάλι εκεί που βγαίνει από το νερό: απόσταση εξόδου."), () => SelectedPhase(cmbSwimPhase), false,
                    SwimPickTarget.StartBreakout, SwimPickTarget.PhaseBreakout));
            lblSwSplits = ValueLabel();
            // In a pool of 50 m the 25 m is the head there too (T after the 20, or its button): the end of the swim, as W.
            btnSwim25 = SwimOffsetButton("25", SwimTest25.Length);
            toolTip.SetToolTip(btnSwim25, SwimLang.T("Πισίνα 50 μ.: το κεφάλι στα 25 μ. σε αυτό το καρέ, το τέλος της κολύμβησης (όπως το W)."));
            lblSwSplitsTitle = AddEventRow(t, SwimLang.T("Κεφάλι στα 5 / 10 / 15 / 20"), PlayerScreenCommands.SwimTechSplit, "5 / 10 / 15 / 20",
                SwimLang.T("Το κεφάλι περνά τα 5, 10, 15 και 20 μ. (με τη σειρά, ή με τα κουμπιά για συγκεκριμένη απόσταση). Σε πισίνα 50 μ. και τα 25 μ."), lblSwSplits,
                SwimOffsetButton("5", 5), SwimOffsetButton("10", 10), SwimOffsetButton("15", 15), SwimOffsetButton("20", 20), btnSwim25);
            lblSwStrokes = ValueLabel();
            // (2.54.0) A pool of 50 m: the stroke after the 25 m (marked, at the pace of the last cycle, or none), on its own line when narrow.
            lblSwStrokesNote = new Label { AutoSize = true, ForeColor = SwimTheme.Dim, Margin = new Padding(3, 8, 8, 3), Text = "" };
            AddEventRow(t, SwimLang.T("Χεριές"), PlayerScreenCommands.SwimStroke, SwimLang.T("Χεριά"),
                SwimLang.T("Ελεύθερο/ύπτιο: κάθε είσοδος χεριού. Πεταλούδα/πρόσθιο: κάθε κύκλος. Όπως στην ανάλυση αγώνα."), lblSwStrokes, lblSwStrokesNote);
            lblSwTouch = ValueLabel();
            lblSwTouchTitle = AddEventRow(t, SwimLang.T("Άγγιγμα στα 25 μ."), PlayerScreenCommands.SwimWallContact, SwimLang.T("Άγγιγμα"),
                SwimLang.T("Το χέρι αγγίζει τον τοίχο στα 25 μ.: ο χρόνος της κολύμβησης. Σε πισίνα 50 μ.: το κεφάλι στα 25 μ. (W ή T). Ένα σε κάθε κολύμβηση: ξανά το W το μετακινεί."), lblSwTouch);

            // The comparison of the swim: another swim of this video or one kept on this computer (the same swimmer or another).
            TableLayoutPanel cmp = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Margin = new Padding(0), Padding = new Padding(0, 4, 0, 4) };
            cmp.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            cmp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            cmp.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Label cmpTitle = new Label { Text = SwimLang.T("Σύγκριση με:"), AutoSize = true, Font = valueFont, ForeColor = SwimTheme.Accent, Margin = new Padding(0, 7, 6, 3) };
            cmbSwimCompare = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 4, 3) };
            cmbSwimCompare.DropDown += (s, e) => RefreshSwimCompareItems(SelectedPhase(cmbSwimPhase), true);
            cmbSwimCompare.SelectedIndexChanged += (s, e) =>
            {
                if (updating)
                    return;
                SwimTechPhase phase = SelectedPhase(cmbSwimPhase);
                SwimCompareItem item = cmbSwimCompare.SelectedItem as SwimCompareItem;
                if (phase != null)
                    manager.SetSwimCompare(phase, item != null ? item.Snapshot : null);
            };
            toolTip.SetToolTip(cmbSwimCompare, SwimLang.T("Η προσπάθεια που μπαίνει διακεκομμένη στα γραφήματα της ταχύτητας και στους πίνακες του PDF: άλλη κολύμβηση του βίντεο, ή κολύμβηση που αναλύθηκε σε αυτόν τον υπολογιστή (ίδιος ή άλλος αθλητής)."));
            lblSwimCompare = new Label { AutoSize = true, ForeColor = SwimTheme.Dim, Margin = new Padding(0, 7, 0, 3) };
            cmp.Controls.Add(cmpTitle, 0, 0);
            cmp.Controls.Add(cmbSwimCompare, 1, 0);
            cmp.Controls.Add(lblSwimCompare, 2, 0);

            gridSwim25 = CreateGrid();
            gridSwim25.Dock = DockStyle.Top;
            gridSwim25.Height = 168;
            gridSwim25.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            lblSwimHint = new Label { Dock = DockStyle.Top, Height = 34, ForeColor = SwimTheme.Dim };
            lblSwimHint.SizeChanged += (s, e) => FitHint(lblSwimHint);
            gridSwimStart = CreateTechGrid();
            // On a short window (a laptop) the page scrolls: the whole 25 m every 5 m and the values of the swims below the marks, each in its
            // height (not squeezed out of the page under the marks).
            page.AutoScroll = true;
            gridSwimStart.Dock = DockStyle.Top;
            gridSwimStart.Height = 300;

            page.Controls.Add(gridSwimStart);
            page.Controls.Add(lblSwimHint);
            page.Controls.Add(gridSwim25);
            page.Controls.Add(cmp);
            page.Controls.Add(t);
            page.Controls.Add(bar);
            return page;
        }

        /// <summary>A button for a distance of the swim (5/10/15/20) at this frame, whatever comes next in the order of T.</summary>
        private Button SwimOffsetButton(string text, int offset)
        {
            Button b = new SwimNoFocusButton { Text = text, Width = 44, Height = 26, Margin = new Padding(3, 2, 0, 2) };
            b.Click += (s, e) => manager.MarkTechSplit(offset, manager.Race != null && manager.Race.SwimTestFromWater ? SwimPhaseKind.Turn : SwimPhaseKind.Start);
            toolTip.SetToolTip(b, SwimLang.T("Το κεφάλι στα ") + text + SwimLang.T(" μ. σε αυτό το καρέ (αντί για το επόμενο της σειράς του T)."));
            return b;
        }

        /// <summary>The page of the swims: the list, the marks of the swim chosen, its 25 m, the values of all the swims, its comparison.</summary>
        private void RefreshTechSwimPage()
        {
            SwimRace race = manager.Race;
            List<SwimTechPhase> swims = manager.TechPhases.Where(p => p.SwimTest).ToList();
            bool push = race.SwimTestFromWater;

            // The swim chosen follows the video when the video enters another swim.
            SwimTechPhase current = manager.CurrentTechPhase;
            string videoId = current != null && current.SwimTest && manager.HasVideo ? current.Id : null;
            if (videoId != null && videoId != videoSwimId)
                selectedSwimId = videoId;
            videoSwimId = videoId;

            updating = true;
            try
            {
                string itemsSig = string.Join("|", swims.Select(p => p.Id + ":" + p.Title).ToArray());
                string comboSig = string.Join("|", cmbSwimPhase.Items.Cast<object>().OfType<PhaseItem>().Select(p => p.Id + ":" + p.Title).ToArray());
                if (itemsSig != comboSig)
                {
                    cmbSwimPhase.BeginUpdate();
                    cmbSwimPhase.Items.Clear();
                    foreach (SwimTechPhase p in swims)
                        cmbSwimPhase.Items.Add(new PhaseItem(p));
                    cmbSwimPhase.EndUpdate();
                }

                int index = swims.FindIndex(p => p.Id == selectedSwimId);
                if (index < 0 && swims.Count > 0)
                    index = swims.Count - 1;
                if (cmbSwimPhase.SelectedIndex != index)
                    cmbSwimPhase.SelectedIndex = index;
            }
            finally
            {
                updating = false;
            }

            SwimTechPhase phase = SelectedPhase(cmbSwimPhase);
            selectedSwimId = phase != null ? phase.Id : null;
            SwimTest25 swim = phase != null ? phase.Swim : null;

            lblSwSignalTitle.Text = push ? SwimLang.T("Σήμα (αν δόθηκε)") : SwimLang.T("Σήμα εκκίνησης (t = 0)");
            lblSwFeetTitle.Text = push ? SwimLang.T("Αποκόλληση από τον τοίχο (t = 0)") : SwimLang.T("Αποδέσμευση (μπροστινό πόδι)");
            lblSwEntryTitle.Text = push ? SwimLang.T("Είσοδος (μόνο με εκκίνηση)") : SwimLang.T("Είσοδος κεφαλιού στο νερό");

            // (2.54.0) A pool of 50 m: the 25 m is the head there (W or T), the clean swimming 15–25 (as a race in a pool of 50 m).
            bool head = SwimTest25.PoolOf(race) == 50;
            lblSwSplitsTitle.Text = head ? SwimLang.T("Κεφάλι στα 5 / 10 / 15 / 20 / 25") : SwimLang.T("Κεφάλι στα 5 / 10 / 15 / 20");
            lblSwTouchTitle.Text = head ? SwimLang.T("Τα 25 μ. (κεφάλι, W ή T)") : SwimLang.T("Άγγιγμα στα 25 μ.");
            btnSwim25.Visible = head;
            lblSwimHint.Text = (head
                    ? SwimLang.T("Όπως στην ανάλυση αγώνα σε πισίνα 50 μ.: χεριές στα σημάδια, συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–25 μ.), ΔΑΚ = (χεριές + χρόνος 15→25) ÷ 1.0. ") +
                      SwimLang.T("Μετά τα 25 μ. πάτα C και στην επόμενη χεριά (οι χεριές 20–25 ως εκεί, όπως στα 25 ενός αγώνα 50 μ.). ")
                    : SwimLang.T("Όπως στην ανάλυση αγώνα: χεριές στα σημάδια, συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–20 μ.), ΔΑΚ = (χεριές + χρόνος 15→25) ÷ 1.0. ")) +
                SwimLang.T("Χρόνοι από το σήμα (από μέσα: από την αποκόλληση). Κάτω: οι τιμές της εκκίνησης ή της αποκόλλησης κάθε κολύμβησης.");
            FitHint(lblSwimHint);

            if (!race.IsTraining || string.IsNullOrEmpty(race.SwimTest))
                lblSwimPhaseInfo.Text = SwimLang.T("Το βίντεο δεν είναι κολύμβηση 25 μ.: διάλεξε «Κολύμβηση 25 μ.» στο «Είδος βίντεο» (καρτέλα Αγώνας).");
            else if (race.IsYards)
                lblSwimPhaseInfo.Text = SwimLang.T("Η κολύμβηση 25 μ. μετριέται μόνο σε πισίνα μέτρων.");
            else if (swims.Count == 0)
                lblSwimPhaseInfo.Text = push ? SwimLang.T("Καμία κολύμβηση: πάτησε F στο καρέ που φεύγουν τα πόδια από τον τοίχο (t = 0).")
                    : SwimLang.T("Καμία κολύμβηση: πάτησε G στο καρέ του σήματος (t = 0).");
            else if (phase != null)
                lblSwimPhaseInfo.Text = phase.Title + " · " + (push ? SwimLang.T("από μέσα") : SwimLang.T("με εκκίνηση")) +
                    (swim != null && swim.Final.HasValue ? " · " + swim.Final.Value.ToString("0.00", CultureInfo.InvariantCulture) + " s"
                        : head ? SwimLang.T(" · χωρίς τα 25 μ. (W ή T) ακόμη") : SwimLang.T(" · χωρίς άγγιγμα (W) ακόμη"));

            Func<double?, string> sec = v => v.HasValue ? v.Value.ToString("0.00", CultureInfo.InvariantCulture) + " s" : "–";
            Func<string, string> val = key => { double? v = phase != null ? phase.Value(key) : null; return v.HasValue ? v.Value.ToString("0.00", CultureInfo.InvariantCulture) : null; };
            Func<double?, string, string> dist = (d, label) => d.HasValue ? " · " + label + " " + d.Value.ToString("0.0", CultureInfo.InvariantCulture) + SwimLang.T(" μ.") : "";

            if (push)
            {
                lblSwSignal.Text = phase != null && phase.PushSignal.HasValue ? sec(-phase.PushSignal.Value) + SwimLang.T(" πριν την αποκόλληση") : "–";
                lblSwReaction.Text = "–";
                lblSwFeet.Text = phase != null ? "✔ t = 0" : "–";
                lblSwEntry.Text = "–";
            }
            else
            {
                lblSwSignal.Text = phase != null ? "✔ t = 0" : "–";
                lblSwReaction.Text = sec(phase != null ? phase.Reaction : null);
                lblSwFeet.Text = sec(phase != null ? phase.Block : null);
                string flight = val("flight");
                lblSwEntry.Text = sec(phase != null ? phase.Entry : null) + (flight != null ? SwimLang.T(" · πτήση ") + flight + " s" : "") +
                    dist(phase != null ? phase.EntryDist : null, SwimLang.T("απόσταση"));
            }

            string rate = val("kickRate");
            lblSwKicks.Text = phase == null || phase.Kicks.Count == 0 ? "–" : phase.Kicks.Count.ToString(CultureInfo.InvariantCulture) + (rate != null ? " · " + rate + " /s" : "");
            string uw = val("underwater");
            lblSwBreakout.Text = sec(phase != null ? phase.Breakout : null) + (uw != null ? SwimLang.T(" · υποβρύχια ") + uw + " s" : "") +
                dist(phase != null ? phase.BreakoutDist : null, SwimLang.T("στα"));
            List<string> parts = new List<string>();
            if (phase != null)
            {
                foreach (int o in SwimTechCalculator.SwimOffsets)
                {
                    double ts;
                    if (phase.Splits.TryGetValue(o, out ts))
                        parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1:0.00}", o, ts));
                }
            }

            lblSwSplits.Text = parts.Count > 0 ? string.Join(" · ", parts.ToArray()) + " s" : "–";
            // The rate and the length of the clean swimming as the panel and the report have them (weighted by the time of its segments).
            SwimBlock block = swim != null ? swim.Block : null;
            // The strokes of the 25 m as the rows add up (the race: in a pool of 50 m to the stroke after the 25, in backstroke without the
            // pull of the breakout), as the 0–25 below and the report; the marks while the rows have none.
            lblSwStrokes.Text = swim == null || swim.StrokeMarks == 0 ? "–"
                : (block != null && block.Strokes.HasValue ? NumberOf(block.Strokes.Value) : swim.StrokeMarks.ToString(CultureInfo.InvariantCulture)) +
                (block != null && block.Sr.HasValue ? SwimLang.T(" · συχνότητα ") + block.Sr.Value.ToString("0.0", CultureInfo.InvariantCulture) : "") +
                (block != null && block.Sl.HasValue ? SwimLang.T(" · μήκος κύκλου ") + block.Sl.Value.ToString("0.00", CultureInfo.InvariantCulture) + SwimLang.T(" μ.") : "");
            lblSwStrokesNote.Text = !head || swim == null || !swim.Final.HasValue || swim.StrokeAfterMarked ? ""
                : swim.StrokeAfterEstimated ? SwimLang.T("η χεριά μετά τα 25 μ. με τον ρυθμό (C για την πραγματική)")
                : SwimLang.T("χωρίς χεριά μετά τα 25 μ.: C στην επόμενη χεριά");
            lblSwTouch.Text = swim != null && swim.Final.HasValue
                ? sec(swim.Final) + (swim.Block != null && swim.Block.Dak.HasValue ? " · " + SwimLang.T("ΔΑΚ") + " " + swim.Block.Dak.Value.ToString("0.00", CultureInfo.InvariantCulture) : "")
                : "–";

            SwimTestSnapshot cmp = null;
            if (phase != null && race.SwimTestCompare != null)
                race.SwimTestCompare.TryGetValue(phase.Id, out cmp);
            RefreshSwimCompareItems(phase, false);
            lblSwimCompare.Text = cmp != null && cmp.Times.ContainsKey(SwimTest25.Length) && swim != null && swim.Final.HasValue
                ? SwimLang.T("25 μ.: ") + Signed(Math.Round(swim.Final.Value, 2) - Math.Round(cmp.Times[SwimTest25.Length], 2)) + " s"
                : "";
            RefreshSwimGrid25(swim, cmp);
            RefreshTechGrid(gridSwimStart, push ? SwimPhaseKind.Turn : SwimPhaseKind.Start, swims, phase);
        }

        /// <summary>The hint of the page in all its lines: its height follows its text and the width of the page.</summary>
        private static void FitHint(Label label)
        {
            if (label == null || label.IsDisposed)
                return;
            int width = Math.Max(100, label.ClientSize.Width);
            Size size = TextRenderer.MeasureText(label.Text ?? "", label.Font, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            int height = Math.Max(20, size.Height + 4);
            if (label.Height != height)
                label.Height = height;
        }

        private static string Signed(double x)
        {
            double a = Math.Round(Math.Abs(x), 2, MidpointRounding.AwayFromZero);
            return (a == 0 ? "±" : x < 0 ? "−" : "+") + a.ToString("0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>The 25 m every 5 m: the time of the segment, the split, the speed, the strokes, the rate and the length (clean swimming).</summary>
        private void RefreshSwimGrid25(SwimTest25 swim, SwimTestSnapshot cmp)
        {
            if (gridSwim25.Columns.Count == 0)
            {
                gridSwim25.Columns.Add(Column("seg", SwimLang.T("Τμήμα"), 60));
                gridSwim25.Columns.Add(Column("time", SwimLang.T("Χρόνος"), 54));
                gridSwim25.Columns.Add(Column("split", SwimLang.T("Ενδιάμεσος"), 64));
                gridSwim25.Columns.Add(Column("vel", SwimLang.T("Ταχύτητα m/s"), 70));
                gridSwim25.Columns.Add(Column("n", SwimLang.T("Χεριές"), 50));
                gridSwim25.Columns.Add(Column("sr", SwimLang.T("Συχνότητα"), 64));
                gridSwim25.Columns.Add(Column("sl", SwimLang.T("Μήκος κύκλου"), 70));
                gridSwim25.Columns.Add(Column("cmp", SwimLang.T("vs σύγκριση"), 70));
            }

            Func<double?, string, string> f = (v, format) => v.HasValue ? v.Value.ToString(format, CultureInfo.InvariantCulture) : "";
            gridSwim25.Rows.Clear();
            int from = 0;
            foreach (int d in SwimTest25.Marks)
            {
                SwimRow row = swim != null ? swim.Row(d) : null;
                double ct;
                string delta = row != null && row.T.HasValue && cmp != null && cmp.Times.TryGetValue(d, out ct)
                    ? Signed(Math.Round(row.T.Value, 2) - Math.Round(ct, 2))
                    : "";
                gridSwim25.Rows.Add(from + "–" + d, f(row != null ? row.SegTime : null, "0.00"), f(row != null ? row.T : null, "0.00"),
                    f(row != null ? row.Vel : null, "0.00"), row != null && row.Strokes.HasValue ? NumberOf(row.Strokes.Value) : "",
                    f(row != null ? row.Sr : null, "0.0"), f(row != null ? row.Sl : null, "0.00"), delta);
                from = d;
            }

            SwimBlock b = swim != null ? swim.Block : null;
            gridSwim25.Rows.Add("0–25", f(b != null ? b.Time : null, "0.00"), f(b != null ? b.Time : null, "0.00"), f(b != null ? b.Vel : null, "0.00"),
                b != null && b.Strokes.HasValue ? NumberOf(b.Strokes.Value) : "", b != null && b.Dak.HasValue ? SwimLang.T("ΔΑΚ") + " " + b.Dak.Value.ToString("0.00", CultureInfo.InvariantCulture) : "", "", "");
            DataGridViewRow last = gridSwim25.Rows[gridSwim25.Rows.Count - 1];
            last.DefaultCellStyle.Font = valueFont;
        }

        /// <summary>«5» or «5.5».</summary>
        private static string NumberOf(double strokes)
        {
            return Math.Abs(strokes - Math.Round(strokes)) < 1e-6 ? Math.Round(strokes).ToString(CultureInfo.InvariantCulture) : strokes.ToString("0.0", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The list of the comparisons of a swim: none, the other swims of this video, the swims kept on this computer (the same style; the
        /// same swimmer first). opening: the list is about to open (the swims of this analysis are kept first, so they are in it).
        /// </summary>
        private void RefreshSwimCompareItems(SwimTechPhase phase, bool opening)
        {
            SwimRace race = manager.Race;
            List<SwimCompareItem> items = new List<SwimCompareItem> { new SwimCompareItem(null, SwimLang.T("Χωρίς σύγκριση")) };
            SwimTestSnapshot chosen = null;
            if (phase != null && race != null)
            {
                if (race.SwimTestCompare != null)
                    race.SwimTestCompare.TryGetValue(phase.Id, out chosen);
                foreach (SwimTestSnapshot s in manager.SwimCompareCandidates(phase, opening))
                    items.Add(new SwimCompareItem(s, s.Label(race) + (s.Variant != race.SwimTest ? (s.IsPush ? SwimLang.T(" · από μέσα") : SwimLang.T(" · με εκκίνηση")) : "")));
                // The one chosen even when it is no longer on this computer (it came with the analysis).
                if (chosen != null && !items.Any(i => i.Snapshot != null && i.Snapshot.Key == chosen.Key))
                    items.Add(new SwimCompareItem(chosen, chosen.Label(race)));
            }

            string sig = string.Join("|", items.Select(i => i.Text).ToArray());
            updating = true;
            try
            {
                if (cmbSwimCompare.Tag as string != sig)
                {
                    cmbSwimCompare.Tag = sig;
                    cmbSwimCompare.BeginUpdate();
                    cmbSwimCompare.Items.Clear();
                    foreach (SwimCompareItem i in items)
                        cmbSwimCompare.Items.Add(i);
                    cmbSwimCompare.EndUpdate();
                }

                int index = chosen == null ? 0 : items.FindIndex(i => i.Snapshot != null && i.Snapshot.Key == chosen.Key);
                if (index < 0)
                    index = 0;
                if (cmbSwimCompare.SelectedIndex != index)
                    cmbSwimCompare.SelectedIndex = index;
                cmbSwimCompare.Enabled = phase != null;
            }
            finally
            {
                updating = false;
            }
        }
    }
}
