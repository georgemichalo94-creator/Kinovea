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
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.43.0) Αρχείο › Βίντεο κινητού με σειρές: the videos of a folder of the phone with the labels of the shortcut «Σειρά» (the QR
    /// codes it saves in the photos before each video). Each video gets the heat of the label made just before it; a video without one
    /// (or after a label that went to another video) gets the heats of the program of the live results near its time to choose from.
    /// The videos checked are renamed with their day and heat, the labels go to their folder, the heat is written with the analyses of
    /// each video: its event in its analysis and, once the analyst gives the lane, the official times of the swimmer.
    /// </summary>
    internal class FormSwimPhoneImport : Form
    {
        private const int ColImport = 0, ColTaken = 1, ColLength = 2, ColLabel = 3, ColHeat = 4, ColResults = 5, ColName = 6;

        private static readonly Color CheckRow = Color.FromArgb(31, 24, 8);
        private static readonly Color CheckRowSelected = Color.FromArgb(70, 52, 16);

        private readonly SwimSettings settings;
        private readonly TextBox tbFolder = new TextBox();
        private readonly TextBox tbMeet = new TextBox();
        private readonly Label lblFromLabels = new Label();
        private readonly FlowLayoutPanel chips = new FlowLayoutPanel();
        private readonly DataGridView grid = new DataGridView();
        private readonly CheckBox cbRename = new CheckBox();
        private readonly CheckBox cbLabels = new CheckBox();
        private readonly CheckBox cbOfficial = new CheckBox();
        private readonly Label lblStatus = new Label();
        private readonly SwimButton btnImport = new SwimButton(true);
        private readonly SwimButton btnCancel = new SwimButton(true);
        private readonly SwimButton btnFolder = new SwimButton(true);
        private CancellationTokenSource cancel;
        private string folder = "";
        private List<Row> rows = new List<Row>();
        private List<SwimHeatLabel> labels = new List<SwimHeatLabel>();
        private int otherPhotos;
        private bool busy;
        private bool filling;

        /// <summary>The live results answered (null: not asked yet or asking).</summary>
        private bool? online;

        /// <summary>A video of the folder and the heat that goes with it.</summary>
        private class Row
        {
            public SwimPhoneVideo Video;

            /// <summary>The heat that goes in (null: none).</summary>
            public SwimPhoneHeat Heat;

            /// <summary>Heats to choose from (a video without its own label); empty when its label decides.</summary>
            public List<Choice> Choices = new List<Choice>();

            /// <summary>The video waits for the analyst (a heat proposed, a label long before it): not imported until checked.</summary>
            public bool Check;

            /// <summary>The official results of its heat: true out, false not yet, null unknown.</summary>
            public bool? Results;

            /// <summary>The analyst chose its heat in the list (the program read after it does not change it).</summary>
            public bool UserChose;
        }

        private class Choice
        {
            public string Text = "";
            public SwimPhoneHeat Heat;
            public bool? Results;
        }

        public FormSwimPhoneImport(SwimSettings settings)
        {
            this.settings = settings;
            Text = SwimLang.T("📱 Βίντεο κινητού με σειρές");
            Font = SwimTheme.Ui(9f, FontStyle.Regular);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1120, 660);
            MinimumSize = new Size(860, 480);
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = SwimTheme.Back;
            ForeColor = SwimTheme.Text;
            HandleCreated += (s, e) => SwimTheme.DarkTitleBar(Handle);

            // The title, the folder and the competition, the counts.
            TableLayoutPanel top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(20, 16, 20, 6) };
            Label title = new Label
            {
                Text = SwimLang.T("Εισαγωγή σειρών από κινητό"),
                AutoSize = true,
                Font = SwimTheme.Display(16f),
                ForeColor = SwimTheme.Text,
                Margin = new Padding(0, 0, 0, 2)
            };
            Label subtitle = new Label
            {
                Text = SwimLang.T("Κάθε βίντεο παίρνει τη σειρά της ετικέτας που πατήθηκε ακριβώς πριν από αυτό."),
                AutoSize = true,
                ForeColor = SwimTheme.Dim,
                Margin = new Padding(0, 0, 0, 10)
            };
            top.Controls.Add(title);
            top.Controls.Add(subtitle);

            TableLayoutPanel fields = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new Padding(0, 0, 0, 8) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.Controls.Add(Caption(SwimLang.T("Φάκελος βίντεο")), 0, 0);
            fields.Controls.Add(Caption(SwimLang.T("Αγώνας")), 2, 0);
            tbFolder.ReadOnly = true;
            tbFolder.Dock = DockStyle.Fill;
            tbFolder.Margin = new Padding(0, 2, 6, 0);
            btnFolder.Text = SwimLang.T("Αλλαγή…");
            btnFolder.Size = new Size(96, 28);
            btnFolder.Margin = new Padding(0, 0, 18, 0);
            btnFolder.Click += (s, e) => ChooseFolder();
            tbMeet.ReadOnly = true;
            tbMeet.Dock = DockStyle.Fill;
            tbMeet.Margin = new Padding(0, 2, 6, 0);
            lblFromLabels.AutoSize = true;
            lblFromLabels.Padding = new Padding(8, 5, 8, 5);
            lblFromLabels.Margin = new Padding(0, 0, 0, 0);
            lblFromLabels.BackColor = Color.FromArgb(6, 38, 31);
            lblFromLabels.ForeColor = SwimTheme.Green;
            lblFromLabels.Visible = false;
            fields.Controls.Add(tbFolder, 0, 1);
            fields.Controls.Add(btnFolder, 1, 1);
            fields.Controls.Add(tbMeet, 2, 1);
            fields.Controls.Add(lblFromLabels, 3, 1);
            top.Controls.Add(fields);

            chips.AutoSize = true;
            chips.WrapContents = true;
            chips.Dock = DockStyle.Fill;
            chips.Margin = new Padding(0, 0, 0, 4);
            top.Controls.Add(chips);

            // The videos.
            Panel middle = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 4, 20, 4) };
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.RowTemplate.Height = 30;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = 30;
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "", FillWeight = 4, MinimumWidth = 34, FlatStyle = FlatStyle.Standard });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = SwimLang.T("Λήψη"), FillWeight = 8, MinimumWidth = 60, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = SwimLang.T("Διάρκεια"), FillWeight = 8, MinimumWidth = 64, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = SwimLang.T("Ετικέτα"), FillWeight = 13, MinimumWidth = 100, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = SwimLang.T("Σειρά"), FillWeight = 28, MinimumWidth = 200 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = SwimLang.T("Επίσημα"), FillWeight = 10, MinimumWidth = 84, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = SwimLang.T("Νέο όνομα"), FillWeight = 35, MinimumWidth = 180, ReadOnly = true });
            foreach (DataGridViewColumn c in grid.Columns)
                c.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (grid.IsCurrentCellDirty)
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += Grid_CellValueChanged;
            grid.DataError += (s, e) => { e.ThrowException = false; };
            grid.EditingControlShowing += (s, e) =>
            {
                ComboBox combo = e.Control as ComboBox;
                if (combo == null)
                    return;
                combo.FlatStyle = FlatStyle.Flat;
                combo.BackColor = SwimTheme.Input;
                combo.ForeColor = SwimTheme.Text;
            };
            middle.Controls.Add(grid);

            // What goes with the import, the state, the buttons.
            TableLayoutPanel bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1, Padding = new Padding(20, 6, 20, 14) };
            FlowLayoutPanel options = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
            cbRename.Text = SwimLang.T("Μετονομασία των βίντεο");
            cbLabels.Text = SwimLang.T("Οι ετικέτες πάνε στον υποφάκελο «ετικέτες»");
            cbOfficial.Text = SwimLang.T("Επίσημα αποτελέσματα και περάσματα από τα live");
            foreach (CheckBox cb in new[] { cbRename, cbLabels, cbOfficial })
            {
                cb.AutoSize = true;
                cb.Checked = true;
                cb.ForeColor = SwimTheme.Text;
                cb.Margin = new Padding(0, 0, 26, 0);
                options.Controls.Add(cb);
            }

            cbRename.CheckedChanged += (s, e) => RefreshNames();
            cbOfficial.CheckedChanged += (s, e) => RefreshSummary();
            bottom.Controls.Add(options);

            TableLayoutPanel footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lblStatus.AutoSize = false;
            lblStatus.Dock = DockStyle.Fill;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus.ForeColor = SwimTheme.Dim;
            lblStatus.Height = 40;
            btnCancel.Text = SwimLang.T("Άκυρο");
            btnCancel.Size = new Size(96, 34);
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Margin = new Padding(8, 3, 0, 3);
            btnImport.Text = SwimLang.T("Εισαγωγή");
            btnImport.Size = new Size(180, 34);
            btnImport.Primary = true;
            btnImport.Margin = new Padding(8, 3, 0, 3);
            btnImport.Click += (s, e) => Import();
            footer.Controls.Add(lblStatus, 0, 0);
            footer.Controls.Add(btnCancel, 1, 0);
            footer.Controls.Add(btnImport, 2, 0);
            bottom.Controls.Add(footer);

            Controls.Add(middle);
            Controls.Add(bottom);
            Controls.Add(top);
            SwimTheme.Apply(this);
            grid.RowsDefaultCellStyle.SelectionBackColor = SwimTheme.AccentDark;
            CancelButton = btnCancel;

            Shown += (s, e) =>
            {
                string last = settings != null ? settings.PhoneFolder : "";
                if (!string.IsNullOrEmpty(last) && Directory.Exists(last))
                    Scan(last);
                else
                    ChooseFolder();
            };
            FormClosed += (s, e) =>
            {
                if (cancel != null)
                    cancel.Cancel();
            };
            RefreshSummary();
        }

        /// <summary>The window (modal): the import of a folder of the phone.</summary>
        public static void ShowFor(IWin32Window owner)
        {
            SwimSettings settings = SwimAnalysisManager.Instance.Settings;
            using (FormSwimPhoneImport form = new FormSwimPhoneImport(settings))
                form.ShowDialog(owner);
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = SwimTheme.Dim, Margin = new Padding(0, 0, 0, 4) };
        }

        #region Reading
        private void ChooseFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = SwimLang.T("Ο φάκελος με τα βίντεο και τις φωτογραφίες του κινητού (οι ετικέτες είναι φωτογραφίες).");
                dialog.ShowNewFolderButton = false;
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                    dialog.SelectedPath = folder;
                else if (settings != null && !string.IsNullOrEmpty(settings.PhoneFolder) && Directory.Exists(settings.PhoneFolder))
                    dialog.SelectedPath = settings.PhoneFolder;
                if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(dialog.SelectedPath))
                {
                    if (string.IsNullOrEmpty(folder))
                        lblStatus.Text = SwimLang.T("Διάλεξε τον φάκελο όπου πέρασες τα βίντεο και τις φωτογραφίες του κινητού.");
                    return;
                }

                if (settings != null)
                {
                    settings.PhoneFolder = dialog.SelectedPath;
                    settings.Save();
                }

                Scan(dialog.SelectedPath);
            }
        }

        /// <summary>The labels and the videos of the folder (in the background), then the program of the live results.</summary>
        private void Scan(string path)
        {
            if (cancel != null)
                cancel.Cancel();
            cancel = new CancellationTokenSource();
            CancellationToken token = cancel.Token;
            folder = path;
            tbFolder.Text = path;
            tbMeet.Text = "";
            lblFromLabels.Visible = false;
            rows = new List<Row>();
            labels = new List<SwimHeatLabel>();
            online = null;
            busy = true;
            FillGrid();
            lblStatus.Text = SwimLang.T("Ανάγνωση των ετικετών και των βίντεο…");
            RefreshSummary();

            Task.Run(() =>
            {
                try
                {
                    ScanFiles(path, token);
                }
                catch (Exception e)
                {
                    Ui(token, () =>
                    {
                        busy = false;
                        RefreshSummary();
                        lblStatus.Text = SwimLang.T("Ο φάκελος δεν διαβάστηκε: ") + e.Message;
                    });
                }
            }, token);
        }

        /// <summary>Background: the labels and the videos of the folder, each video with its label, then the program.</summary>
        private void ScanFiles(string path, CancellationToken token)
        {
            List<SwimHeatLabel> found = new List<SwimHeatLabel>();
            List<SwimPhoneVideo> videos = new List<SwimPhoneVideo>();
            int other = 0;
            foreach (string file in Files(path))
            {
                if (token.IsCancellationRequested)
                    return;

                string extension = Path.GetExtension(file).ToLowerInvariant();
                bool inLabels = string.Equals(Path.GetFileName(Path.GetDirectoryName(file)), SwimPhoneHeats.LabelsFolder, StringComparison.OrdinalIgnoreCase);
                if (!inLabels && SwimPhoneHeats.VideoExtensions.Contains(extension))
                {
                    videos.Add(SwimPhoneHeats.ReadVideo(file));
                }
                else if (SwimPhoneHeats.ImageExtensions.Contains(extension))
                {
                    SwimHeatLabel label = SwimHeatLabel.Parse(SwimPhoneHeats.ReadQr(file));
                    if (label != null)
                    {
                        label.File = file;
                        found.Add(label);
                    }
                }
                else if (SwimPhoneHeats.OtherImageExtensions.Contains(extension))
                {
                    other++;
                }
            }

            SwimPhoneHeats.Pair(found, videos);
            List<Row> made = videos.OrderBy(v => v.Start ?? DateTimeOffset.MaxValue).ThenBy(v => v.File, StringComparer.OrdinalIgnoreCase)
                .Select(v => NewRow(v)).ToList();
            Ui(token, () =>
            {
                labels = found;
                rows = made;
                otherPhotos = other;
                busy = false;
                FillGrid();
                RefreshSummary();
                if (rows.Any(r => r.Heat != null || r.Choices.Count > 0 || NeedsProgram(r)))
                    ReadProgram(token);
            });
        }

        /// <summary>
        /// The files of the folder and of its labels' folder; a folder without videos (the DCIM of the iPhone copied as it is, the folders
        /// of the months of an import): those of its folders a level down, each with its labels' folder (not deeper).
        /// </summary>
        private static List<string> Files(string path)
        {
            List<string> files = new List<string>();
            AddFiles(files, path);
            if (files.Any(IsVideo))
                return files;

            string[] subs;
            try
            {
                subs = Directory.GetDirectories(path);
            }
            catch (Exception)
            {
                return files;
            }

            foreach (string sub in subs.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
            {
                if (!string.Equals(Path.GetFileName(sub), SwimPhoneHeats.LabelsFolder, StringComparison.OrdinalIgnoreCase))
                    AddFiles(files, sub);
            }

            return files;
        }

        /// <summary>The files of a folder and of its labels' folder.</summary>
        private static void AddFiles(List<string> files, string path)
        {
            try
            {
                files.AddRange(Directory.GetFiles(path));
                string labels = Path.Combine(path, SwimPhoneHeats.LabelsFolder);
                if (Directory.Exists(labels))
                    files.AddRange(Directory.GetFiles(labels));
            }
            catch (Exception)
            {
                // A folder gone or not allowed: nothing from it.
            }
        }

        private static bool IsVideo(string file)
        {
            return SwimPhoneHeats.VideoExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());
        }

        /// <summary>The folders a level down the videos were found in (none: the videos are in the folder itself).</summary>
        private List<string> VideoSubfolders()
        {
            string top = (folder ?? "").TrimEnd('\\', '/');
            return rows.Select(r => Path.GetDirectoryName(r.Video.File) ?? "")
                .Where(d => !string.Equals(d.TrimEnd('\\', '/'), top, StringComparison.OrdinalIgnoreCase))
                .Select(d => Path.GetFileName(d.TrimEnd('\\', '/')))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>The row of a video: its label's heat, or what to choose from once the program is read.</summary>
        private static Row NewRow(SwimPhoneVideo v)
        {
            Row row = new Row { Video = v };
            if (v.Label != null)
            {
                row.Heat = SwimPhoneHeats.HeatOf(v.Label, v);
                row.Check = v.LabelOld;
            }
            else if (v.SharedLabel != null)
            {
                // The label went to another video after it: the same heat (a race in two videos) to confirm, or another heat.
                row.Choices.Add(new Choice { Text = SameHeatText(v.SharedLabel), Heat = SwimPhoneHeats.HeatOf(v.SharedLabel, v) });
                row.Check = true;
            }
            else
            {
                row.Check = true;
            }

            return row;
        }

        private static string SameHeatText(SwimHeatLabel label)
        {
            return label.Label + SwimLang.T(" (ίδια ετικέτα)");
        }

        /// <summary>A video without a label of its own that the program of its time can help (its start known, not a Live Photo).</summary>
        private static bool NeedsProgram(Row r)
        {
            return r.Video.Label == null && !r.Video.TooShort && r.Video.Start.HasValue && r.Video.Existing == null;
        }

        /// <summary>
        /// The program of the live results (in the background): the competitions of the labels (else those of the days of the videos),
        /// their heats; each heat of a label gets its event from it and whether its results are out; a video without a label gets the
        /// heats near its time to choose from.
        /// </summary>
        private void ReadProgram(CancellationToken token)
        {
            List<Row> snapshot = rows.ToList();
            List<SwimHeatLabel> known = labels.ToList();
            lblStatus.Text = SwimLang.T("Το πρόγραμμα και τα αποτελέσματα από τα live της ΚΟΕ…");
            Task.Run(() =>
            {
                try
                {
                    ReadProgram(snapshot, known, token);
                }
                catch (Exception e)
                {
                    Ui(token, () =>
                    {
                        online = false;
                        RefreshSummary();
                        lblStatus.Text = lblStatus.Text + " (" + e.Message + ")";
                    });
                }
            }, token);
        }

        /// <summary>Background: the program of the live results for the rows (see ReadProgram).</summary>
        private void ReadProgram(List<Row> snapshot, List<SwimHeatLabel> known, CancellationToken token)
        {
            Dictionary<string, List<SwimOfficialUnit>> program = new Dictionary<string, List<SwimOfficialUnit>>();
            Dictionary<string, SwimKoeCompetition> meets = new Dictionary<string, SwimKoeCompetition>();
            Dictionary<int, List<SwimKoeCompetition>> seasons = new Dictionary<int, List<SwimKoeCompetition>>();
            bool answered = false;

            // The competitions of the labels, and of the days of the videos without one (those of the labels first).
            List<KeyValuePair<string, DateTime?>> wanted = known.Select(l => new KeyValuePair<string, DateTime?>(l.Competition, SwimPhoneHeats.ParseDay(l.Day)))
                .GroupBy(x => x.Key).Select(g => g.First()).ToList();
            foreach (DateTime day in snapshot.Where(NeedsProgram).Select(r => r.Video.Start.Value.ToLocalTime().Date).Distinct())
            {
                if (token.IsCancellationRequested)
                    return;
                foreach (SwimKoeCompetition c in CompetitionsOn(day, seasons))
                {
                    string code = c.Code.ToString(CultureInfo.InvariantCulture);
                    meets[code] = c;
                    if (!wanted.Any(w => w.Key == code))
                        wanted.Add(new KeyValuePair<string, DateTime?>(code, day));
                }
            }

            foreach (KeyValuePair<string, DateTime?> w in wanted)
            {
                if (token.IsCancellationRequested)
                    return;
                int code;
                if (!int.TryParse(w.Key, NumberStyles.None, CultureInfo.InvariantCulture, out code))
                    continue;

                List<SwimOfficialUnit> units = SwimOfficialResults.KoeSchedule(code);
                program[w.Key] = units;
                answered |= units.Count > 0;
                if (!meets.ContainsKey(w.Key) && w.Value.HasValue)
                {
                    SwimKoeCompetition c = CompetitionOf(code, w.Value.Value, seasons);
                    if (c != null)
                        meets[w.Key] = c;
                }
            }

            // The heats of the labels: their event and their results; the heats near the videos without a label.
            Dictionary<Row, SwimOfficialUnit> unitOf = new Dictionary<Row, SwimOfficialUnit>();
            Dictionary<Row, List<SwimOfficialUnit>> near = new Dictionary<Row, List<SwimOfficialUnit>>();
            Dictionary<SwimOfficialUnit, bool> results = new Dictionary<SwimOfficialUnit, bool>();
            List<SwimOfficialUnit> all = program.Values.SelectMany(x => x).ToList();
            foreach (Row r in snapshot)
            {
                if (token.IsCancellationRequested)
                    return;

                List<SwimPhoneHeat> heats = new List<SwimPhoneHeat>();
                if (r.Heat != null)
                    heats.Add(r.Heat);
                heats.AddRange(r.Choices.Where(c => c.Heat != null).Select(c => c.Heat));
                foreach (SwimPhoneHeat h in heats)
                {
                    SwimOfficialUnit u = all.FirstOrDefault(x => x.CompetitionCode == h.Competition && string.Equals(x.UnitCode, h.Unit, StringComparison.OrdinalIgnoreCase));
                    if (u != null && h == r.Heat)
                        unitOf[r] = u;
                    if (u != null && !results.ContainsKey(u))
                        results[u] = Out(u);
                }

                if (NeedsProgram(r))
                {
                    List<SwimOfficialUnit> list = SwimPhoneHeats.Suggest(r.Video, all, 3);
                    near[r] = list;
                    foreach (SwimOfficialUnit u in list.Where(x => !results.ContainsKey(x)))
                        results[u] = Out(u);
                }
            }

            Ui(token, () => ProgramRead(answered, meets, unitOf, near, results, all));
        }

        /// <summary>The results of a heat are out (one swimmer with a time at least).</summary>
        private static bool Out(SwimOfficialUnit u)
        {
            try
            {
                return SwimOfficialResults.KoeResults(u) && u.Entries.Any(e => e.Time.HasValue);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>The swimming competitions of the KOE live results on a day (a day before or after too; the seasons read once).</summary>
        private static List<SwimKoeCompetition> CompetitionsOn(DateTime day, Dictionary<int, List<SwimKoeCompetition>> seasons)
        {
            List<SwimKoeCompetition> list = new List<SwimKoeCompetition>();
            foreach (int season in new[] { day.Year, day.Year + 1 })
                list.AddRange(Season(season, seasons));
            return list.Where(c => c.From.HasValue && c.From.Value.Date <= day && (c.To ?? c.From).Value.Date >= day)
                .GroupBy(c => c.Code).Select(g => g.First()).ToList();
        }

        /// <summary>A competition by its code, in the seasons of its day (the season of a competition: the year it ends in).</summary>
        private static SwimKoeCompetition CompetitionOf(int code, DateTime day, Dictionary<int, List<SwimKoeCompetition>> seasons)
        {
            foreach (int season in day.Month >= 9 ? new[] { day.Year + 1, day.Year } : new[] { day.Year, day.Year + 1 })
            {
                SwimKoeCompetition c = Season(season, seasons).FirstOrDefault(x => x.Code == code);
                if (c != null)
                    return c;
            }

            return null;
        }

        private static List<SwimKoeCompetition> Season(int season, Dictionary<int, List<SwimKoeCompetition>> seasons)
        {
            List<SwimKoeCompetition> list;
            if (!seasons.TryGetValue(season, out list))
            {
                try
                {
                    list = SwimOfficialResults.KoeCompetitions(season) ?? new List<SwimKoeCompetition>();
                }
                catch (Exception)
                {
                    list = new List<SwimKoeCompetition>();
                }

                seasons[season] = list;
            }

            return list;
        }

        /// <summary>What the live results gave, into the rows (on the window's thread).</summary>
        private void ProgramRead(bool answered, Dictionary<string, SwimKoeCompetition> meets, Dictionary<Row, SwimOfficialUnit> unitOf,
            Dictionary<Row, List<SwimOfficialUnit>> near, Dictionary<SwimOfficialUnit, bool> results, List<SwimOfficialUnit> all)
        {
            online = answered;
            foreach (Row r in rows)
            {
                SwimOfficialUnit u;
                if (r.Heat != null && unitOf.TryGetValue(r, out u))
                {
                    SwimPhoneHeats.SetUnit(r.Heat, u);
                    bool done;
                    r.Results = results.TryGetValue(u, out done) ? done : (bool?)null;
                }

                foreach (Choice c in r.Choices.Where(x => x.Heat != null))
                {
                    SwimOfficialUnit cu = all.FirstOrDefault(x => x.CompetitionCode == c.Heat.Competition && string.Equals(x.UnitCode, c.Heat.Unit, StringComparison.OrdinalIgnoreCase));
                    if (cu == null)
                        continue;
                    SwimPhoneHeats.SetUnit(c.Heat, cu);
                    bool done;
                    c.Results = results.TryGetValue(cu, out done) ? done : (bool?)null;
                }

                // The heats of the program near its time first (the nearest first), the heat of the label it shared after them (a race in
                // two videos is rarer than a label forgotten); the first proposed until the analyst chooses.
                List<SwimOfficialUnit> list;
                if (near.TryGetValue(r, out list))
                {
                    int at = 0;
                    foreach (SwimOfficialUnit n in list)
                    {
                        if (r.Choices.Any(c => c.Heat != null && c.Heat.Competition == n.CompetitionCode && string.Equals(c.Heat.Unit, n.UnitCode, StringComparison.OrdinalIgnoreCase)))
                            continue;
                        bool done;
                        r.Choices.Insert(at++, new Choice
                        {
                            Text = SwimPhoneHeats.UnitTitle(n) + " (" + n.Date.Value.ToString("HH:mm", CultureInfo.InvariantCulture) + ")",
                            Heat = SwimPhoneHeats.HeatOf(n, r.Video),
                            Results = results.TryGetValue(n, out done) ? done : (bool?)null
                        });
                    }

                    if (!r.UserChose && r.Choices.Count > 0)
                    {
                        r.Heat = r.Choices[0].Heat;
                        r.Results = r.Choices[0].Results;
                    }
                }
            }

            // The competition's name and city into the heats (the analysis takes them).
            foreach (Row r in rows)
            {
                foreach (SwimPhoneHeat h in new[] { r.Heat }.Concat(r.Choices.Select(c => c.Heat)).Where(x => x != null))
                {
                    SwimKoeCompetition c;
                    if (meets.TryGetValue(h.Competition ?? "", out c))
                    {
                        h.CompetitionName = c.Name ?? "";
                        h.City = c.City ?? "";
                    }
                }
            }

            List<string> names = rows.SelectMany(r => new[] { r.Heat }.Concat(r.Choices.Select(c => c.Heat)))
                .Where(h => h != null && !string.IsNullOrEmpty(h.Competition)).Select(h => h.Competition).Distinct()
                .Select(code => meets.ContainsKey(code) && meets[code].Name.Length > 0 ? meets[code].Name : SwimLang.T("κωδικός ") + code).ToList();
            if (names.Count > 0)
                tbMeet.Text = "live.koe.org.gr · " + string.Join(" · ", names.ToArray());
            FillGrid();
            RefreshSummary();
        }

        /// <summary>A step of the background on the window's thread, unless the window closed or another folder was chosen.</summary>
        private void Ui(CancellationToken token, Action action)
        {
            if (token.IsCancellationRequested || IsDisposed || !IsHandleCreated)
                return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (!token.IsCancellationRequested && !IsDisposed)
                        action();
                }));
            }
            catch (InvalidOperationException)
            {
                // Closed meanwhile.
            }
        }
        #endregion

        #region The list
        private void FillGrid()
        {
            filling = true;
            try
            {
                // A heat being chosen in a list: the list is made again.
                grid.CurrentCell = null;
            }
            catch (InvalidOperationException)
            {
                grid.CancelEdit();
            }

            grid.Rows.Clear();
            bool days = rows.Where(r => r.Video.Start.HasValue).Select(r => r.Video.Start.Value.ToLocalTime().Date).Distinct().Count() > 1;
            foreach (Row r in rows)
            {
                int i = grid.Rows.Add();
                DataGridViewRow g = grid.Rows[i];
                g.Tag = r;
                SwimPhoneVideo v = r.Video;
                g.Cells[ColTaken].Value = v.Start.HasValue ? v.Start.Value.ToLocalTime().ToString(days ? "dd/MM HH:mm" : "HH:mm", CultureInfo.InvariantCulture) : "—";
                g.Cells[ColLength].Value = v.Seconds > 0 ? Length(v.Seconds) : "—";

                string label;
                Color labelColor = SwimTheme.Amber;
                if (v.Existing != null)
                {
                    label = SwimLang.T("✓ ήδη: ") + v.Existing.Label;
                    labelColor = SwimTheme.Dim;
                }
                else if (v.TooShort)
                {
                    label = SwimLang.T("Live Photo / πολύ σύντομο");
                    labelColor = SwimTheme.Dim;
                }
                else if (v.Label != null)
                {
                    label = (v.LabelOld ? "⚠ " : "✓ ") + Clock(v.Label.Taken);
                    labelColor = v.LabelOld ? SwimTheme.Amber : SwimTheme.Green;
                }
                else if (v.SharedLabel != null)
                {
                    label = SwimLang.T("δεύτερο μετά την ") + Clock(v.SharedLabel.Taken);
                }
                else if (!v.Start.HasValue)
                {
                    label = SwimLang.T("χωρίς ώρα λήψης");
                }
                else
                {
                    label = SwimLang.T("χωρίς ετικέτα");
                }

                g.Cells[ColLabel].Value = label;
                g.Cells[ColLabel].Style.ForeColor = labelColor;

                if (r.Choices.Count > 0 && v.Existing == null && !v.TooShort)
                {
                    DataGridViewComboBoxCell combo = new DataGridViewComboBoxCell
                    {
                        FlatStyle = FlatStyle.Flat,
                        DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
                    };
                    foreach (Choice c in r.Choices)
                        combo.Items.Add(c.Text);
                    combo.Items.Add(NoHeatText());
                    g.Cells[ColHeat] = combo;
                    Choice chosen = r.Heat != null ? r.Choices.FirstOrDefault(c => c.Heat == r.Heat) : null;
                    if (chosen == null && r.Heat == null)
                    {
                        chosen = r.Choices[0];
                        r.Heat = chosen.Heat;
                        r.Results = chosen.Results;
                    }

                    combo.Value = chosen != null ? chosen.Text : NoHeatText();
                    g.Cells[ColHeat].ReadOnly = false;
                }
                else
                {
                    g.Cells[ColHeat].Value = r.Heat != null ? r.Heat.Label : (v.Existing != null || v.TooShort ? "" : NoHeatText());
                    g.Cells[ColHeat].ReadOnly = true;
                }

                g.Cells[ColResults].Value = ResultsText(r);
                g.Cells[ColResults].Style.ForeColor = r.Results == true ? SwimTheme.Green : r.Results == false ? SwimTheme.Amber : SwimTheme.Dim;
                g.Cells[ColImport].Value = r.Heat != null && !r.Check && v.Existing == null;
                g.Cells[ColImport].ReadOnly = r.Heat == null;
                ColourRow(g, r);
            }

            filling = false;

            // The first check box, made the current cell when the rows were added (before its value was set), was drawn as it was then: the
            // first video looked left out while it went in. The current cell is one without a check box (each box then shows its value),
            // and no row is lit (a row lit looked chosen).
            if (grid.Rows.Count > 0)
            {
                try
                {
                    grid.CurrentCell = grid.Rows[0].Cells[ColTaken];
                }
                catch (InvalidOperationException)
                {
                    grid.CancelEdit();
                }
            }

            grid.ClearSelection();
            RefreshNames();
        }

        private void ColourRow(DataGridViewRow g, Row r)
        {
            bool check = r.Check && r.Heat != null && !Checked(g);
            g.DefaultCellStyle.BackColor = check ? CheckRow : Color.Empty;
            g.DefaultCellStyle.SelectionBackColor = check ? CheckRowSelected : Color.Empty;
        }

        private static bool Checked(DataGridViewRow g)
        {
            object value = g.Cells[ColImport].Value;
            return value is bool && (bool)value;
        }

        private void Grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (filling || e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count)
                return;

            DataGridViewRow g = grid.Rows[e.RowIndex];
            Row r = g.Tag as Row;
            if (r == null)
                return;

            if (e.ColumnIndex == ColHeat && g.Cells[ColHeat] is DataGridViewComboBoxCell)
            {
                // A heat chosen is a heat confirmed: the video goes in; «Χωρίς σειρά» leaves it out.
                string text = g.Cells[ColHeat].Value as string ?? "";
                Choice c = r.Choices.FirstOrDefault(x => x.Text == text);
                r.Heat = c != null ? c.Heat : null;
                r.Results = c != null ? c.Results : null;
                r.UserChose = true;
                filling = true;
                g.Cells[ColImport].Value = r.Heat != null;
                g.Cells[ColImport].ReadOnly = r.Heat == null;
                g.Cells[ColResults].Value = ResultsText(r);
                g.Cells[ColResults].Style.ForeColor = r.Results == true ? SwimTheme.Green : r.Results == false ? SwimTheme.Amber : SwimTheme.Dim;
                filling = false;
                ColourRow(g, r);
                RefreshName(g, r);
                RefreshSummary();
            }
            else if (e.ColumnIndex == ColImport)
            {
                if (r.Heat == null && Checked(g))
                {
                    filling = true;
                    g.Cells[ColImport].Value = false;
                    filling = false;
                }

                ColourRow(g, r);
                RefreshSummary();
            }
        }

        private void RefreshNames()
        {
            foreach (DataGridViewRow g in grid.Rows)
            {
                Row r = g.Tag as Row;
                if (r != null)
                    RefreshName(g, r);
            }

            RefreshSummary();
        }

        private void RefreshName(DataGridViewRow g, Row r)
        {
            string name = "";
            if (r.Heat != null && r.Video.Existing == null)
                name = cbRename.Checked ? SwimPhoneHeats.NewName(r.Heat.Day, r.Heat.Label, Path.GetExtension(r.Video.File)) : Path.GetFileName(r.Video.File);
            else
                name = Path.GetFileName(r.Video.File);
            bool same = string.Equals(name, Path.GetFileName(r.Video.File), StringComparison.OrdinalIgnoreCase);
            g.Cells[ColName].Value = name;
            g.Cells[ColName].Style.ForeColor = same ? SwimTheme.Faint : SwimTheme.Dim;
        }

        private static string ResultsText(Row r)
        {
            if (r.Heat == null)
                return "";
            if (r.Results == true)
                return SwimLang.T("✓ έτοιμα");
            if (r.Results == false)
                return SwimLang.T("όχι ακόμα");
            return "—";
        }

        private static string NoHeatText()
        {
            return SwimLang.T("Χωρίς σειρά: θα βρεθεί από τον αθλητή");
        }

        private static string Clock(DateTimeOffset? t)
        {
            return t.HasValue ? t.Value.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) : "—";
        }

        private static string Length(double seconds)
        {
            int s = (int)Math.Round(seconds);
            return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>The counts, the state and the button.</summary>
        private void RefreshSummary()
        {
            chips.Controls.Clear();
            List<DataGridViewRow> all = grid.Rows.Cast<DataGridViewRow>().ToList();
            int chosen = all.Count(g => Checked(g));
            int withLabel = rows.Count(r => r.Video.Label != null);
            int check = all.Count(g => !Checked(g) && g.Tag is Row && ((Row)g.Tag).Heat != null && ((Row)g.Tag).Check && ((Row)g.Tag).Video.Existing == null);
            if (!busy)
            {
                chips.Controls.Add(Chip(string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} βίντεο"), rows.Count), SwimTheme.Raised, SwimTheme.Text));
                chips.Controls.Add(Chip(labels.Count == 1 ? SwimLang.T("1 ετικέτα QR") : string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} ετικέτες QR"), labels.Count),
                    SwimTheme.Raised, SwimTheme.Text));
                if (withLabel > 0)
                    chips.Controls.Add(Chip(string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} με ετικέτα"), withLabel), Color.FromArgb(6, 38, 31), SwimTheme.Green));
                if (check > 0)
                    chips.Controls.Add(Chip(string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} για έλεγχο"), check), Color.FromArgb(58, 42, 14), SwimTheme.Amber));
            }

            lblFromLabels.Text = SwimLang.T("✓ από τις ετικέτες");
            lblFromLabels.Visible = labels.Count > 0;

            btnImport.Text = chosen > 0 ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("Εισαγωγή {0} βίντεο"), chosen) : SwimLang.T("Εισαγωγή");
            btnImport.Enabled = chosen > 0 && !busy;

            if (busy || string.IsNullOrEmpty(folder))
                return;

            List<string> parts = new List<string>();
            List<string> subfolders = VideoSubfolders();
            if (subfolders.Count > 0)
                parts.Add(SwimLang.T("Βίντεο από τους υποφακέλους: ") + string.Join(", ", subfolders.Take(4).ToArray()) + (subfolders.Count > 4 ? "…" : "."));
            if (rows.Count == 0)
                parts.Add(SwimLang.T("Ο φάκελος δεν έχει βίντεο (.mov, .mp4)."));
            else if (labels.Count == 0)
                parts.Add(otherPhotos > 0
                    ? SwimLang.T("Δεν βρέθηκαν ετικέτες QR (οι ετικέτες είναι PNG· οι φωτογραφίες HEIC δεν διαβάζονται): πέρασε και τις φωτογραφίες του κινητού στον φάκελο.")
                    : SwimLang.T("Δεν βρέθηκαν ετικέτες QR: πέρασε και τις φωτογραφίες του κινητού στον ίδιο φάκελο."));

            List<Row> withHeat = rows.Where(r => r.Heat != null && r.Video.Existing == null).ToList();
            if (online == true && cbOfficial.Checked && withHeat.Count == 1)
                parts.Add(withHeat[0].Results == true
                    ? SwimLang.T("Τα επίσημα αποτελέσματα της σειράς είναι έτοιμα.")
                    : SwimLang.T("Τα επίσημα αποτελέσματα της σειράς δεν βγήκαν ακόμα."));
            else if (online == true && cbOfficial.Checked && withHeat.Count > 1)
                parts.Add(string.Format(CultureInfo.InvariantCulture, SwimLang.T("Επίσημα αποτελέσματα έτοιμα για {0} από {1} σειρές."),
                    withHeat.Count(r => r.Results == true), withHeat.Count));
            else if (online == false)
                parts.Add(SwimLang.T("Τα live της ΚΟΕ δεν απάντησαν: οι σειρές μένουν από τις ετικέτες, τα αποτελέσματα μπαίνουν όταν δώσεις τον διάδρομο με ίντερνετ."));
            else if (online == null && rows.Any(r => r.Heat != null || NeedsProgram(r)))
                parts.Add(SwimLang.T("Το πρόγραμμα και τα αποτελέσματα από τα live της ΚΟΕ…"));

            List<string> waiting = all.Where(g => !Checked(g) && g.Tag is Row && ((Row)g.Tag).Heat != null && ((Row)g.Tag).Check && ((Row)g.Tag).Video.Existing == null)
                .Select(g => Clock(((Row)g.Tag).Video.Start)).ToList();
            if (waiting.Count == 1)
                parts.Add(string.Format(CultureInfo.InvariantCulture, SwimLang.T("Το βίντεο {0} περιμένει επιβεβαίωση."), waiting[0]));
            else if (waiting.Count > 1)
                parts.Add(string.Format(CultureInfo.InvariantCulture, SwimLang.T("Τα βίντεο {0} περιμένουν επιβεβαίωση."), string.Join(", ", waiting.ToArray())));

            lblStatus.Text = string.Join(" ", parts.ToArray());
        }

        private static Label Chip(string text, Color back, Color fore)
        {
            return new Label { Text = text, AutoSize = true, BackColor = back, ForeColor = fore, Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 8, 0) };
        }
        #endregion

        #region Import
        /// <summary>
        /// The videos checked: renamed with their day and heat (when chosen; a video open in Kinovea keeps its name), the heat written with
        /// their analyses, the labels to their folder.
        /// </summary>
        private void Import()
        {
            List<Row> chosen = grid.Rows.Cast<DataGridViewRow>().Where(g => Checked(g) && g.Tag is Row && ((Row)g.Tag).Heat != null)
                .Select(g => (Row)g.Tag).ToList();
            if (chosen.Count == 0 || busy)
                return;

            int done = 0, renamed = 0, moved = 0;
            List<string> failed = new List<string>();
            List<string> kept = new List<string>();
            SwimAnalysisManager manager = SwimAnalysisManager.Current;
            foreach (Row r in chosen)
            {
                string path = r.Video.File;
                SwimPhoneHeat heat = r.Heat.Copy();
                heat.Official = cbOfficial.Checked;
                try
                {
                    if (cbRename.Checked)
                    {
                        string target = Path.Combine(folder, SwimPhoneHeats.FreeName(folder, SwimPhoneHeats.NewName(heat.Day, heat.Label, Path.GetExtension(path)), path));
                        try
                        {
                            string now = SwimPhoneHeats.Rename(path, target);
                            if (!string.Equals(now, path, StringComparison.OrdinalIgnoreCase))
                                renamed++;
                            path = now;
                        }
                        catch (IOException)
                        {
                            kept.Add(Path.GetFileName(path));
                        }
                        catch (UnauthorizedAccessException)
                        {
                            kept.Add(Path.GetFileName(path));
                        }
                    }

                    SwimPhoneHeats.WriteHeat(path, heat);
                    if (manager != null)
                        manager.PhoneHeatImported(path, heat);
                    r.Video.File = path;
                    done++;
                }
                catch (Exception e)
                {
                    failed.Add(Path.GetFileName(path) + ": " + e.Message);
                }
            }

            if (cbLabels.Checked)
            {
                foreach (SwimHeatLabel l in labels)
                {
                    try
                    {
                        if (!string.Equals(Path.GetFileName(Path.GetDirectoryName(l.File)), SwimPhoneHeats.LabelsFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            l.File = SwimPhoneHeats.MoveLabel(l.File);
                            moved++;
                        }
                    }
                    catch (Exception)
                    {
                        // A label that cannot be moved stays where it is (it is read there next time too).
                    }
                }
            }

            string message = (done == 1 ? SwimLang.T("Έτοιμο 1 βίντεο με τη σειρά του") : string.Format(CultureInfo.InvariantCulture, SwimLang.T("Έτοιμα {0} βίντεο με τη σειρά τους"), done)) +
                (renamed > 0 && renamed == done && done == 1 ? SwimLang.T(" (με νέο όνομα)") : "") +
                (renamed > 0 && !(renamed == done && done == 1) ? string.Format(CultureInfo.InvariantCulture, SwimLang.T(" ({0} με νέο όνομα)"), renamed) : "") +
                (moved == 1 ? SwimLang.T(", 1 ετικέτα στον υποφάκελο «ετικέτες»") : "") +
                (moved > 1 ? string.Format(CultureInfo.InvariantCulture, SwimLang.T(", {0} ετικέτες στον υποφάκελο «ετικέτες»"), moved) : "") + ".\n\n" +
                SwimLang.T("Άνοιξε ένα βίντεο και γράψε τον διάδρομο του αθλητή στα «Στοιχεία και αποτελέσματα»: τα επίσημα περάσματα μπαίνουν μόνα τους.");
            if (kept.Count > 0)
                message += "\n\n" + SwimLang.T("Κράτησαν το όνομά τους (ανοιχτά σε κάποιο πρόγραμμα): ") + string.Join(", ", kept.ToArray());
            if (failed.Count > 0)
                message += "\n\n" + SwimLang.T("Δεν έγιναν: ") + string.Join("; ", failed.ToArray());
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, failed.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        #endregion
    }
}
