#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.57.0) «Σημάδεμα σκελετού»: the 18 points of the body marked on pictures of the underwater videos, for the training of a model
    /// of our own. The program chooses the pictures of each video (the swimmer in them, as different as can be) and proposes the points
    /// (from the pictures of the same video already marked); the points are dragged where they are and Enter accepts the picture. The
    /// pictures and the points stay in the folder of the dataset, on this computer. Drawn on a page of 1920 × 1080 scaled to the window.
    /// </summary>
    public sealed class FormSwimPoseLabel : Form
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly CultureInfo ci = CultureInfo.InvariantCulture;
        private static FormSwimPoseLabel open;

        private const float PageWidth = 1920f;
        private const float PageHeight = 1080f;
        private static readonly RectangleF TopArea = new RectangleF(0, 0, 1920, 56);
        private static readonly RectangleF LeftArea = new RectangleF(0, 60, 292, 1020);
        private static readonly RectangleF ViewArea = new RectangleF(300, 64, 1280, 720);
        private static readonly RectangleF StripArea = new RectangleF(300, 792, 1280, 288);
        private static readonly RectangleF RightArea = new RectangleF(1590, 60, 330, 1020);
        private const int RowHeight = 62;
        private const int ListTop = 112;
        private const int ListBottom = 584;

        private static readonly Color PanelBack = Color.FromArgb(7, 16, 25);
        private static readonly Color BarBack = Color.FromArgb(15, 34, 48);
        private static readonly Color ViewBack = Color.FromArgb(11, 22, 32);
        private static readonly Color RowBack = Color.FromArgb(13, 29, 40);
        private static readonly Color RowLine = Color.FromArgb(24, 54, 70);
        private static readonly Color RowCurrent = Color.FromArgb(18, 58, 74);
        private static readonly Color RightColor = Color.FromArgb(255, 159, 67);
        private static readonly Color LeftColor = Color.FromArgb(56, 225, 255);
        private static readonly Color HeadColor = Color.FromArgb(234, 252, 255);
        private static readonly Color ProposalColor = Color.FromArgb(180, 140, 255);
        private static readonly Color Muted = Color.FromArgb(159, 211, 223);
        private static readonly Color Quiet = Color.FromArgb(95, 151, 168);
        private static readonly Color Track = Color.FromArgb(26, 66, 86);
        private static readonly Color Ink = Color.FromArgb(26, 20, 6);

        private readonly bool picture;
        private SwimPoseLabelSettings settings;
        private SwimPoseDataset data;
        private string ffmpeg = "";

        private SwimPoseClip clip;
        private SwimPoseFrame frame;
        private Bitmap image;
        private string imageId = "";
        private int current;
        private readonly Stack<string> undo = new Stack<string>();
        private DateTime shownAt = DateTime.Now;
        private bool changed;

        // The view of the picture: its zoom and the point of the picture at the middle of the view (-1: the whole picture).
        private float zoom = 1f;
        private PointF focus = new PointF(-1, -1);
        private RectangleF shown;
        private float shownScale = 1f;

        // The page in the window.
        private float scale = 1f;
        private PointF shift;

        private int dragging = -1;
        private bool panning;
        private PointF panFrom;
        private PointF focusFrom;
        private PointF mouse = new PointF(-1, -1);

        // The pictures just before and after (← →): the offset shown (0: the picture itself) and those taken out.
        private double near;
        private readonly Dictionary<long, Bitmap> nears = new Dictionary<long, Bitmap>();

        private string message = "";
        private bool messageBad;
        private DateTime messageAt = DateTime.MinValue;
        private int listFirst;
        private readonly List<KeyValuePair<RectangleF, Action>> links = new List<KeyValuePair<RectangleF, Action>>();
        private readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();
        private readonly Dictionary<string, Bitmap> smalls = new Dictionary<string, Bitmap>();
        private readonly HashSet<string> failed = new HashSet<string>();

        // The work in the background (ffmpeg): one job at a time, chosen and applied on the thread of the window.
        private readonly System.Windows.Forms.Timer pump;
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();
        private Job running;
        private bool scanning;

        private sealed class Job
        {
            public string Kind = "";
            public string ClipKey = "";
            public string FrameId = "";
            public string Video = "";
            public string File = "";
            public double Seconds;
            public long NearKey;
            public int Width;
            public List<string> Folders;
            public SwimPoseClip Probe;
            public bool Ok;
            public string Error = "";
            public List<double> Picks;
            public List<float> CenterX;
            public List<float> CenterY;
            public List<string> Files;
        }

        #region Opening
        /// <summary>The window (one at a time), 92 in 100 of the screen of the program.</summary>
        public static void ShowFor(Form owner)
        {
            if (open == null || open.IsDisposed)
            {
                open = new FormSwimPoseLabel(false);
                Rectangle area = Screen.FromPoint(owner != null ? new Point(owner.Left + owner.Width / 2, owner.Top + owner.Height / 2) : Cursor.Position).WorkingArea;
                int w = (int)(area.Width * 0.92), h = (int)(area.Height * 0.92);
                open.StartPosition = FormStartPosition.Manual;
                open.Bounds = new Rectangle(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);
                if (owner != null)
                    open.Show(owner);
                else
                    open.Show();
            }
            else if (!open.Visible)
            {
                open.Show();
            }

            if (open.WindowState == FormWindowState.Minimized)
                open.WindowState = FormWindowState.Normal;
            open.Activate();
        }

        private FormSwimPoseLabel(bool picture)
        {
            this.picture = picture;
            Text = SwimLang.T("Σημάδεμα σκελετού");
            BackColor = SwimTheme.Back;
            ForeColor = SwimTheme.Text;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            ResizeRedraw = true;
            KeyPreview = true;
            MinimumSize = new Size(1100, 640);
            ShowInTaskbar = true;
            pump = new System.Windows.Forms.Timer { Interval = 250 };
            if (!picture)
                pump.Tick += (s, e) => Pump();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SwimTheme.DarkTitleBar(Handle);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (picture)
                return;

            ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            try
            {
                ffmpeg = SwimTakeComposite.CurrentFfmpeg(ffmpeg);
            }
            catch (Exception)
            {
                // The ffmpeg of the program.
            }

            settings = SwimPoseLabelSettings.Load();
            OpenData(settings.Root);
            pump.Start();
        }

        private void OpenData(string root)
        {
            try
            {
                data = SwimPoseDataset.Open(root);
            }
            catch (Exception ex)
            {
                log.Error("The dataset of the skeleton could not be opened.", ex);
                data = new SwimPoseDataset { Root = root };
                Say(SwimLang.T("Ο φάκελος των δεδομένων δεν ανοίγει: ") + ex.Message, true);
            }

            foreach (string f in settings.Folders)
            {
                if (!data.Folders.Any(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase)))
                    data.Folders.Add(f);
            }

            ClearPictures();
            frame = null;
            clip = null;
            SwimPoseFrame last = data.Frames.FirstOrDefault(f => f.Id == settings.Last && f.Status == SwimPoseFrame.Todo);
            ShowFrame(last ?? data.Next(null));
            StartScan();
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (picture)
                return;

            pump.Stop();
            cancel.Cancel();
            SaveAll();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pump.Dispose();
                ClearPictures();
                foreach (Bitmap b in thumbs.Values)
                    b.Dispose();
                thumbs.Clear();
                cancel.Dispose();
            }

            base.Dispose(disposing);
        }

        private void SaveAll()
        {
            if (data == null || picture)
                return;

            try
            {
                data.Save();
                changed = false;
            }
            catch (Exception ex)
            {
                log.Error("The dataset of the skeleton could not be saved.", ex);
                Say(SwimLang.T("Δεν αποθηκεύτηκε: ") + ex.Message, true);
            }

            if (settings != null)
            {
                settings.Root = data.Root;
                settings.Folders = data.Folders.ToList();
                settings.Last = frame != null ? frame.Id : "";
                settings.Save();
            }
        }
        #endregion

        #region The picture shown
        private void ShowFrame(SwimPoseFrame f)
        {
            if (changed)
                SaveAll();

            frame = f;
            clip = f != null ? data.Clip(f.Clip) : null;
            undo.Clear();
            near = 0;
            foreach (Bitmap b in nears.Values)
                b.Dispose();
            nears.Clear();
            zoom = 1f;
            focus = new PointF(-1, -1);
            dragging = -1;
            shownAt = DateTime.Now;
            if (image != null)
            {
                image.Dispose();
                image = null;
            }

            imageId = "";
            if (f == null)
            {
                Invalidate();
                return;
            }

            if (f.Status == SwimPoseFrame.Todo && f.Placed() == 0 && data.Propose(f))
                changed = true;

            current = FirstOpen(-1);
            LoadImage();
            KeepVisible();
            Invalidate();
        }

        private void LoadImage()
        {
            if (frame == null || image != null)
                return;

            string path = data.ImagePath(frame);
            Bitmap b = ReadBitmap(path);
            if (b == null)
                return;

            image = b;
            imageId = frame.Id;
            if (frame.Width <= 0 || frame.Height <= 0)
            {
                frame.Width = b.Width;
                frame.Height = b.Height;
            }
        }

        private static Bitmap ReadBitmap(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return null;

                byte[] bytes = File.ReadAllBytes(path);
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms))
                    return new Bitmap(img);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void ClearPictures()
        {
            if (image != null)
            {
                image.Dispose();
                image = null;
            }

            foreach (Bitmap b in nears.Values)
                b.Dispose();
            nears.Clear();
            foreach (Bitmap b in smalls.Values)
                b.Dispose();
            smalls.Clear();
        }

        /// <summary>The first point after `after` still to place or to look at (a proposal); `after` itself when there is none.</summary>
        private int FirstOpen(int after)
        {
            if (frame == null)
                return 0;

            for (int i = 1; i <= SwimPoseKeys.Count; i++)
            {
                int k = (after + i + SwimPoseKeys.Count) % SwimPoseKeys.Count;
                if (frame.S[k] == SwimPoseState.Unset || frame.P[k])
                    return k;
            }

            return after < 0 ? 0 : after;
        }

        private void Remember()
        {
            if (frame == null)
                return;

            undo.Push(frame.Snapshot());
            if (undo.Count > 200)
            {
                List<string> keep = undo.Take(100).Reverse().ToList();
                undo.Clear();
                foreach (string s in keep)
                    undo.Push(s);
            }

            changed = true;
        }

        private void Say(string text, bool bad = false)
        {
            message = text ?? "";
            messageBad = bad;
            messageAt = DateTime.Now;
            Invalidate();
        }

        /// <summary>The list of the videos scrolled to the video of the picture.</summary>
        private void KeepVisible()
        {
            if (clip == null || data == null)
                return;

            List<SwimPoseClip> list = ListedClips();
            int i = list.IndexOf(clip);
            int rows = (ListBottom - ListTop) / RowHeight;
            if (i < 0)
                return;
            if (i < listFirst)
                listFirst = i;
            else if (i >= listFirst + rows)
                listFirst = i - rows + 1;
        }

        private List<SwimPoseClip> ListedClips()
        {
            if (data == null)
                return new List<SwimPoseClip>();

            return data.Clips.Where(c => c.Underwater != 0 && string.IsNullOrEmpty(c.Error))
                .Concat(data.Clips.Where(c => c.Underwater == 0 || !string.IsNullOrEmpty(c.Error))).ToList();
        }
        #endregion

        #region Actions
        private void Accept()
        {
            if (frame == null)
                return;

            if (near != 0)
            {
                near = 0;
                Invalidate();
                return;
            }

            List<int> missing = SwimPoseDataset.Missing(frame);
            if (missing.Count > 0)
            {
                current = missing[0];
                string names = string.Join(", ", missing.Take(3).Select(SwimPoseKeys.Name));
                if (missing.Count > 3)
                    names += SwimLang.F($" και άλλα {missing.Count - 3}");
                Say(SwimLang.T("Λείπουν: ") + names + SwimLang.T(" · X: δεν φαίνεται"), true);
                return;
            }

            SwimPoseDataset.Accept(frame, (DateTime.Now - shownAt).TotalSeconds);
            if (clip != null)
                data.LearnNear(clip);
            DropSmall(frame.Id);
            changed = true;
            SwimPoseFrame next = data.Next(frame);
            if (next == null)
                Say(SwimLang.T("Όλα τα καρέ που διαλέχτηκαν είναι σημαδεμένα."));
            else
                Say("");
            ShowFrame(next);
        }

        private void MarkBad()
        {
            if (frame == null)
                return;

            frame.Status = SwimPoseFrame.Bad;
            changed = true;
            DropSmall(frame.Id);
            Say(SwimLang.T("Το καρέ βγήκε έξω (θολό, φυσαλίδες)."));
            ShowFrame(data.Next(frame));
        }

        private void Step(int direction)
        {
            if (frame == null)
                return;

            List<SwimPoseFrame> list = data.FramesOf(frame.Clip);
            int i = list.FindIndex(f => f.Id == frame.Id);
            int j = i + direction;
            if (j >= 0 && j < list.Count)
                ShowFrame(list[j]);
        }

        private void OpenClip(SwimPoseClip c)
        {
            if (c == null)
                return;

            if (c.Underwater == 0)
            {
                Say(SwimLang.T("Η λήψη είναι έξω από το σημάδεμα: F2 για να μπει."));
                clip = c;
                frame = null;
                ClearPictures();
                Invalidate();
                return;
            }

            List<SwimPoseFrame> list = data.FramesOf(c.Key);
            SwimPoseFrame f = list.FirstOrDefault(x => x.Status == SwimPoseFrame.Todo) ?? list.FirstOrDefault();
            if (f != null)
            {
                ShowFrame(f);
                return;
            }

            if (changed)
                SaveAll();
            ClearPictures();
            frame = null;
            clip = c;
            Say(c.Picks == null ? SwimLang.T("Διαλέγονται τα καρέ της λήψης…") : SwimLang.T("Η λήψη δεν έχει καρέ με κολυμβητή."));
            Invalidate();
        }

        private void ToggleUnderwater()
        {
            if (clip == null)
                return;

            clip.Underwater = clip.Underwater == 0 ? 1 : 0;
            changed = true;
            if (clip.Underwater == 0)
            {
                Say(SwimLang.T("Η λήψη βγήκε από το σημάδεμα (U ξανά για να μπει)."));
                SwimPoseFrame next = data.Next(frame);
                if (next != null && next.Clip != clip.Key)
                    ShowFrame(next);
                else
                    Invalidate();
            }
            else
            {
                Say(SwimLang.T("Η λήψη μπήκε στο σημάδεμα."));
                OpenClip(clip);
            }
        }

        private void AddFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = SwimLang.T("Φάκελος με υποβρύχια βίντεο (και οι υποφάκελοί του)");
                d.ShowNewFolderButton = false;
                if (d.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(d.SelectedPath))
                    return;

                if (!data.Folders.Any(f => string.Equals(f, d.SelectedPath, StringComparison.OrdinalIgnoreCase)))
                    data.Folders.Add(d.SelectedPath);
                changed = true;
                SaveAll();
                StartScan();
            }
        }

        private void ChangeRoot()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = SwimLang.T("Φάκελος των δεδομένων του σημαδέματος (καρέ και σημεία)");
                d.SelectedPath = data.Root;
                d.ShowNewFolderButton = true;
                if (d.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(d.SelectedPath) ||
                    string.Equals(d.SelectedPath, data.Root, StringComparison.OrdinalIgnoreCase))
                    return;

                SaveAll();
                settings.Root = d.SelectedPath;
                settings.Save();
                OpenData(d.SelectedPath);
            }
        }

        private void OpenRoot()
        {
            try
            {
                Process.Start("explorer.exe", "\"" + data.Root + "\"");
            }
            catch (Exception ex)
            {
                Say(ex.Message, true);
            }
        }

        private void StartScan()
        {
            if (picture || data == null || data.Folders.Count == 0)
                return;

            scanning = true;
        }

        /// <summary>The details of the video (F2): the athlete, the style, the kind, under the water, kept for the check.</summary>
        private void EditClip()
        {
            if (clip == null)
                return;

            using (Form d = new Form())
            {
                d.Text = SwimLang.T("Στοιχεία λήψης");
                d.FormBorderStyle = FormBorderStyle.FixedDialog;
                d.MaximizeBox = false;
                d.MinimizeBox = false;
                d.ShowInTaskbar = false;
                d.StartPosition = FormStartPosition.CenterParent;
                d.BackColor = SwimTheme.Surface;
                d.ForeColor = SwimTheme.Text;
                d.Font = SwimTheme.Ui(10f, FontStyle.Regular);
                d.ClientSize = new Size(520, 330);

                Label file = new Label { Text = Path.GetFileName(clip.Path), Left = 16, Top = 12, Width = 488, Height = 22, ForeColor = SwimTheme.Dim };
                Label la = new Label { Text = SwimLang.T("Αθλητής"), Left = 16, Top = 48, Width = 150 };
                TextBox athlete = new TextBox { Text = clip.Athlete, Left = 170, Top = 45, Width = 330 };
                Label ls = new Label { Text = SwimLang.T("Στυλ"), Left = 16, Top = 86, Width = 150 };
                ComboBox style = new ComboBox { Left = 170, Top = 83, Width = 330, DropDownStyle = ComboBoxStyle.DropDownList };
                string[] styleCodes = { "", "fly", "bk", "br", "fs" };
                style.Items.AddRange(new object[] { "—", SwimLang.T("Πεταλούδα"), SwimLang.T("Ύπτιο"), SwimLang.T("Πρόσθιο"), SwimLang.T("Ελεύθερο") });
                style.SelectedIndex = Math.Max(0, Array.IndexOf(styleCodes, clip.Style ?? ""));
                Label lk = new Label { Text = SwimLang.T("Είδος"), Left = 16, Top = 124, Width = 150 };
                ComboBox kind = new ComboBox { Left = 170, Top = 121, Width = 330, DropDownStyle = ComboBoxStyle.DropDownList };
                string[] kindCodes = { "", "start", "turn", "swim" };
                kind.Items.AddRange(new object[] { "—", SwimLang.T("Εκκίνηση"), SwimLang.T("Στροφή"), SwimLang.T("Κολύμβηση") });
                kind.SelectedIndex = Math.Max(0, Array.IndexOf(kindCodes, clip.Kind ?? ""));
                Label lv = new Label { Text = SwimLang.T("Κάμερα"), Left = 16, Top = 162, Width = 150 };
                ComboBox view = new ComboBox { Left = 170, Top = 159, Width = 330, DropDownStyle = ComboBoxStyle.DropDownList };
                string[] viewCodes = { "", "side", "front", "below" };
                view.Items.AddRange(new object[] { "—", SwimLang.T("Πλάγια"), SwimLang.T("Εμπρός"), SwimLang.T("Από κάτω") });
                view.SelectedIndex = Math.Max(0, Array.IndexOf(viewCodes, clip.View ?? ""));
                CheckBox under = new CheckBox { Text = SwimLang.T("Υποβρύχια λήψη (μπαίνει στο σημάδεμα)"), Left = 170, Top = 198, Width = 330, Checked = clip.Underwater != 0 };
                CheckBox held = new CheckBox { Text = SwimLang.T("Ο αθλητής κρατιέται για τον έλεγχο"), Left = 170, Top = 228, Width = 330, Checked = data.IsHeld(clip) };
                Button ok = new Button { Text = "OK", Left = 300, Top = 280, Width = 96, Height = 32, DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat };
                Button no = new Button { Text = SwimLang.T("Άκυρο"), Left = 404, Top = 280, Width = 96, Height = 32, DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat };
                d.Controls.AddRange(new Control[] { file, la, athlete, ls, style, lk, kind, lv, view, under, held, ok, no });
                d.AcceptButton = ok;
                d.CancelButton = no;
                SwimTheme.Apply(d);
                if (d.ShowDialog(this) != DialogResult.OK)
                    return;

                string before = clip.Athlete;
                clip.Athlete = athlete.Text.Trim();
                clip.Style = styleCodes[Math.Max(0, style.SelectedIndex)];
                clip.Kind = kindCodes[Math.Max(0, kind.SelectedIndex)];
                clip.View = viewCodes[Math.Max(0, view.SelectedIndex)];
                int was = clip.Underwater;
                clip.Underwater = under.Checked ? 1 : 0;
                if (!string.Equals(before, clip.Athlete, StringComparison.Ordinal))
                    data.SetHeld(before, false);
                data.SetHeld(clip.Athlete, held.Checked);
                changed = true;
                SaveAll();
                if (was == 0 && clip.Underwater != 0)
                    OpenClip(clip);
                Invalidate();
            }
        }
        #endregion

        #region The work in the background
        private void Pump()
        {
            if (data == null || IsDisposed)
                return;

            if (!string.IsNullOrEmpty(message) && !messageBad && (DateTime.Now - messageAt).TotalSeconds > 8)
            {
                message = "";
                Invalidate();
            }

            if (running != null)
                return;

            Job job = NextJob();
            if (job == null)
                return;

            running = job;
            CancellationToken token = cancel.Token;
            ThreadPool.QueueUserWorkItem(o =>
            {
                try
                {
                    Run(job, token);
                }
                catch (Exception ex)
                {
                    job.Ok = false;
                    job.Error = ex.Message;
                    log.Error("A job of the marking of the skeleton.", ex);
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(new Action(() => Apply(job)));
                }
                catch (InvalidOperationException)
                {
                    // The window is closing.
                }
            });
        }

        /// <summary>
        /// The next job: the picture shown (when it is not taken out yet), a picture before or after it (← →), the next pictures of the
        /// video, the choice of the pictures of this video and of the next ones (4 ahead), the small pictures of the list.
        /// </summary>
        private Job NextJob()
        {
            if (scanning)
            {
                scanning = false;
                return new Job { Kind = "scan", Folders = data.Folders.ToList() };
            }

            if (frame != null && image == null && clip != null && !failed.Contains(frame.Id))
                return ImageJob(frame, clip);

            if (frame != null && clip != null && near != 0)
            {
                long key = NearKey(near);
                if (!nears.ContainsKey(key) && !failed.Contains(frame.Id + "/" + key))
                {
                    return new Job
                    {
                        Kind = "near", FrameId = frame.Id, ClipKey = clip.Key, Video = clip.Path, Seconds = Math.Max(0, frame.Time + near),
                        NearKey = key, Width = 1280, File = Path.Combine(data.Root, "cache", frame.Id + "_" + key.ToString(ci) + ".jpg")
                    };
                }
            }

            if (frame != null && clip != null)
            {
                foreach (SwimPoseFrame f in data.FramesOf(clip.Key).Where(f => f.Time > frame.Time && f.Status == SwimPoseFrame.Todo).Take(2))
                {
                    if (!File.Exists(data.ImagePath(f)) && !failed.Contains(f.Id))
                        return ImageJob(f, clip);
                }
            }

            SwimPoseClip choose = data.NextToChoose(clip != null ? clip.Key : null);
            int ahead = data.Usable().Count(c => c.Picks != null && (clip == null || c.Key != clip.Key) && data.Frames.Any(f => f.Clip == c.Key && f.Status == SwimPoseFrame.Todo));
            if (choose != null && !failed.Contains("pick/" + choose.Key) && (frame == null || (clip != null && choose.Key == clip.Key) || ahead < 4))
                return new Job { Kind = "pick", ClipKey = choose.Key, Video = choose.Path, Probe = new SwimPoseClip { Key = choose.Key, Path = choose.Path } };

            if (frame == null && clip == null)
            {
                SwimPoseFrame next = data.Next(null);
                if (next != null)
                {
                    ShowFrame(next);
                    return null;
                }
            }

            foreach (SwimPoseClip c in data.Clips)
            {
                if (c.Underwater == 0 || failed.Contains("thumb/" + c.Key) || File.Exists(data.ThumbPath(c)))
                    continue;

                return new Job { Kind = "thumb", ClipKey = c.Key, Video = c.Path, File = data.ThumbPath(c), Width = 192, Probe = new SwimPoseClip { Key = c.Key, Path = c.Path } };
            }

            return null;
        }

        private Job ImageJob(SwimPoseFrame f, SwimPoseClip c)
        {
            return new Job { Kind = "image", FrameId = f.Id, ClipKey = c.Key, Video = c.Path, Seconds = f.Time, File = data.ImagePath(f) };
        }

        private static long NearKey(double offset)
        {
            return (long)Math.Round(offset * 1000);
        }

        private void Run(Job job, CancellationToken token)
        {
            string error;
            switch (job.Kind)
            {
                case "scan":
                    job.Files = new List<string>();
                    SwimPoseDataset walker = new SwimPoseDataset { Root = data.Root };
                    foreach (string f in job.Folders)
                    {
                        if (token.IsCancellationRequested)
                            break;
                        job.Files.AddRange(walker.Videos(f));
                    }

                    job.Ok = true;
                    break;
                case "image":
                case "near":
                    job.Ok = SwimPoseVideo.Extract(ffmpeg, job.Video, job.Seconds, job.File, job.Kind == "near" ? job.Width : 0, out error);
                    job.Error = error ?? "";
                    break;
                case "thumb":
                    double at = 2;
                    if (SwimPoseVideo.Probe(ffmpeg, job.Probe, out error))
                        at = job.Probe.Duration / 2;
                    job.Ok = SwimPoseVideo.Extract(ffmpeg, job.Video, at, job.File, job.Width, out error);
                    job.Error = error ?? "";
                    break;
                case "pick":
                    if (!SwimPoseVideo.Probe(ffmpeg, job.Probe, out error))
                    {
                        job.Ok = false;
                        job.Error = error ?? "";
                        break;
                    }

                    List<byte[]> gray = SwimPoseVideo.Gray(ffmpeg, job.Video, token, out error);
                    if (gray.Count == 0)
                    {
                        job.Ok = false;
                        job.Error = error ?? "";
                        break;
                    }

                    List<float> cx, cy;
                    job.Picks = SwimPosePick.Choose(gray, SwimPosePick.Rate, 0, out cx, out cy);
                    job.CenterX = cx.Select(v => v >= 0 ? v * job.Probe.Width : -1f).ToList();
                    job.CenterY = cy.Select(v => v >= 0 ? v * job.Probe.Height : -1f).ToList();
                    job.Ok = job.Picks.Count > 0;
                    if (!job.Ok)
                        job.Error = "δεν βρέθηκαν καρέ";
                    break;
            }
        }

        private void Apply(Job job)
        {
            running = null;
            if (IsDisposed || data == null)
                return;

            switch (job.Kind)
            {
                case "scan":
                    int added = data.AddFiles(job.Files ?? new List<string>());
                    if (added > 0)
                    {
                        changed = true;
                        SaveAll();
                        Say(SwimLang.F($"Βρέθηκαν {added} νέα βίντεο."));
                    }

                    if (frame == null)
                        ShowFrame(data.Next(null));
                    break;
                case "image":
                    if (!job.Ok)
                    {
                        failed.Add(job.FrameId);
                        if (frame != null && frame.Id == job.FrameId)
                            Say(SwimLang.T("Το καρέ δεν βγήκε από το βίντεο: ") + SwimLang.T(job.Error), true);
                    }
                    else if (frame != null && frame.Id == job.FrameId)
                    {
                        LoadImage();
                    }

                    break;
                case "near":
                    if (!job.Ok)
                    {
                        failed.Add(job.FrameId + "/" + job.NearKey.ToString(ci));
                    }
                    else if (frame != null && frame.Id == job.FrameId)
                    {
                        Bitmap b = ReadBitmap(job.File);
                        if (b != null)
                            nears[job.NearKey] = b;
                    }

                    try
                    {
                        File.Delete(job.File);
                    }
                    catch (Exception)
                    {
                        // A picture of the cache.
                    }

                    break;
                case "thumb":
                    if (!job.Ok)
                        failed.Add("thumb/" + job.ClipKey);
                    break;
                case "pick":
                    SwimPoseClip c = data.Clip(job.ClipKey);
                    if (c == null)
                        break;

                    if (!job.Ok)
                    {
                        failed.Add("pick/" + job.ClipKey);
                        if (job.Error == "δεν βρέθηκε το αρχείο")
                        {
                            // A disk not plugged in (E:): the video is tried again the next time the window is opened.
                            break;
                        }

                        c.Error = job.Error;
                        if (c.Picks == null && job.Error != "ακυρώθηκε")
                            c.Picks = new List<double>();
                        changed = true;
                        break;
                    }

                    c.Duration = job.Probe.Duration;
                    c.Fps = job.Probe.Fps;
                    c.Width = job.Probe.Width;
                    c.Height = job.Probe.Height;
                    c.Error = "";
                    data.SetPicks(c, job.Picks, job.CenterX, job.CenterY);
                    changed = true;
                    SaveAll();
                    if (frame == null && (clip == null || clip.Key == c.Key))
                        OpenClip(c);
                    break;
            }

            Invalidate();
        }
        #endregion

        #region Keys
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (OnKey(keyData))
                return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool OnKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            bool shift = (keyData & Keys.Shift) == Keys.Shift;
            bool control = (keyData & Keys.Control) == Keys.Control;
            switch (key)
            {
                case Keys.Enter:
                    Accept();
                    return true;
                case Keys.Tab:
                    if (frame != null)
                        current = (current + (shift ? SwimPoseKeys.Count - 1 : 1)) % SwimPoseKeys.Count;
                    Invalidate();
                    return true;
                case Keys.H:
                    if (control || frame == null)
                        return false;
                    if (frame.HasPlace(current))
                    {
                        Remember();
                        frame.S[current] = frame.S[current] == SwimPoseState.Hidden ? SwimPoseState.Visible : SwimPoseState.Hidden;
                        frame.P[current] = false;
                    }

                    Invalidate();
                    return true;
                case Keys.X:
                    if (control || frame == null)
                        return false;
                    Remember();
                    if (shift)
                    {
                        for (int k = 0; k < SwimPoseKeys.Count; k++)
                        {
                            if (frame.S[k] == SwimPoseState.Unset)
                                frame.S[k] = SwimPoseState.Out;
                        }
                    }
                    else
                    {
                        frame.S[current] = SwimPoseState.Out;
                        frame.P[current] = false;
                        current = FirstOpen(current);
                    }

                    Invalidate();
                    return true;
                case Keys.Back:
                    if (frame == null)
                        return false;
                    Remember();
                    frame.S[current] = SwimPoseState.Unset;
                    frame.P[current] = false;
                    Invalidate();
                    return true;
                case Keys.L:
                    if (control || frame == null)
                        return false;
                    Remember();
                    frame.SwapSides();
                    Invalidate();
                    return true;
                case Keys.Z:
                    if (!control || frame == null)
                        return false;
                    if (undo.Count > 0)
                    {
                        frame.Restore(undo.Pop());
                        changed = true;
                    }

                    Invalidate();
                    return true;
                case Keys.S:
                    if (!control)
                        return false;
                    SaveAll();
                    Say(SwimLang.T("Αποθηκεύτηκε."));
                    return true;
                case Keys.Delete:
                    MarkBad();
                    return true;
                case Keys.PageDown:
                    Step(1);
                    return true;
                case Keys.PageUp:
                    Step(-1);
                    return true;
                case Keys.Left:
                case Keys.Right:
                    if (frame == null)
                        return true;
                    near = Math.Max(-0.4, Math.Min(0.4, Math.Round((near + (key == Keys.Right ? 0.04 : -0.04)) * 100) / 100));
                    Invalidate();
                    return true;
                case Keys.Escape:
                    if (dragging >= 0)
                    {
                        if (undo.Count > 0)
                            frame.Restore(undo.Pop());
                        dragging = -1;
                    }
                    else
                    {
                        near = 0;
                    }

                    Invalidate();
                    return true;
                case Keys.U:
                    if (control)
                        return false;
                    ToggleUnderwater();
                    return true;
                case Keys.F2:
                    EditClip();
                    return true;
                case Keys.O:
                    if (!control)
                        return false;
                    ChangeRoot();
                    return true;
                case Keys.Home:
                case Keys.D0:
                case Keys.NumPad0:
                    zoom = 1f;
                    focus = new PointF(-1, -1);
                    Invalidate();
                    return true;
            }

            return false;
        }
        #endregion

        #region Mouse
        private PointF ToPage(Point p)
        {
            return new PointF((p.X - shift.X) / scale, (p.Y - shift.Y) / scale);
        }

        private PointF ToPicture(PointF page)
        {
            return new PointF((page.X - shown.X) / shownScale, (page.Y - shown.Y) / shownScale);
        }

        private PointF FromPicture(float x, float y)
        {
            return new PointF(shown.X + x * shownScale, shown.Y + y * shownScale);
        }

        /// <summary>The placed point under the page point (12 px of the page), the current one first; -1 none.</summary>
        private int PointAt(PointF page)
        {
            if (frame == null || image == null)
                return -1;

            int best = -1;
            double bestD = 12;
            for (int i = 0; i <= SwimPoseKeys.Count; i++)
            {
                int k = i == 0 ? current : i - 1;
                if (!frame.HasPlace(k))
                    continue;

                PointF s = FromPicture(frame.X[k], frame.Y[k]);
                double d = Math.Sqrt((s.X - page.X) * (s.X - page.X) + (s.Y - page.Y) * (s.Y - page.Y));
                if (d < bestD - (i == 0 ? 0 : 0.5))
                {
                    bestD = d;
                    best = k;
                }
            }

            return best;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            PointF p = ToPage(e.Location);
            mouse = p;
            if (ViewArea.Contains(p) && frame != null && image != null && near == 0)
            {
                if (e.Button == MouseButtons.Left)
                {
                    int k = PointAt(p);
                    PointF q = ToPicture(p);
                    if (k >= 0)
                    {
                        Remember();
                        dragging = k;
                        current = k;
                    }
                    else if (q.X >= 0 && q.Y >= 0 && q.X < image.Width && q.Y < image.Height)
                    {
                        Remember();
                        Place(current, q);
                        current = FirstOpen(current);
                    }

                    Invalidate();
                    return;
                }

                if (e.Button == MouseButtons.Right)
                {
                    int k = PointAt(p);
                    if (k >= 0)
                    {
                        Remember();
                        frame.S[k] = frame.S[k] == SwimPoseState.Hidden ? SwimPoseState.Visible : SwimPoseState.Hidden;
                        frame.P[k] = false;
                        current = k;
                        Invalidate();
                        return;
                    }
                }

                if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle)
                {
                    panning = true;
                    panFrom = p;
                    focusFrom = focus.X < 0 ? new PointF(image.Width / 2f, image.Height / 2f) : focus;
                }

                return;
            }

            if (e.Button != MouseButtons.Left)
                return;

            foreach (KeyValuePair<RectangleF, Action> link in links.ToList())
            {
                if (link.Key.Contains(p))
                {
                    link.Value();
                    Invalidate();
                    return;
                }
            }
        }

        private void Place(int k, PointF q)
        {
            if (frame == null || image == null)
                return;

            frame.X[k] = Math.Max(0, Math.Min(image.Width - 1, q.X));
            frame.Y[k] = Math.Max(0, Math.Min(image.Height - 1, q.Y));
            if (frame.S[k] != SwimPoseState.Hidden)
                frame.S[k] = SwimPoseState.Visible;
            frame.P[k] = false;
            changed = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = ToPage(e.Location);
            mouse = p;
            if (dragging >= 0 && frame != null && image != null)
            {
                Place(dragging, ToPicture(p));
                Invalidate();
                return;
            }

            if (panning && image != null)
            {
                focus = new PointF(focusFrom.X - (p.X - panFrom.X) / shownScale, focusFrom.Y - (p.Y - panFrom.Y) / shownScale);
                Invalidate();
                return;
            }

            bool hand = links.Any(l => l.Key.Contains(p));
            Cursor = hand ? Cursors.Hand : ViewArea.Contains(p) && image != null ? Cursors.Cross : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging >= 0)
            {
                current = dragging;
                dragging = -1;
                Invalidate();
            }

            panning = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            PointF p = ToPage(e.Location);
            if (LeftArea.Contains(p) && p.Y < ListBottom)
            {
                int rows = (ListBottom - ListTop) / RowHeight;
                int count = ListedClips().Count;
                listFirst = Math.Max(0, Math.Min(Math.Max(0, count - rows), listFirst + (e.Delta < 0 ? 3 : -3)));
                Invalidate();
                return;
            }

            if (!ViewArea.Contains(p) || image == null)
                return;

            PointF under = ToPicture(p);
            float z = Math.Max(1f, Math.Min(8f, zoom * (e.Delta > 0 ? 1.25f : 0.8f)));
            if (Math.Abs(z - zoom) < 1e-3)
                return;

            float fit = Math.Min(ViewArea.Width / image.Width, ViewArea.Height / image.Height);
            float s = fit * z;
            // The point under the mouse stays under the mouse.
            float cx = ViewArea.X + ViewArea.Width / 2f, cy = ViewArea.Y + ViewArea.Height / 2f;
            zoom = z;
            focus = z <= 1.001f ? new PointF(-1, -1) : new PointF(under.X - (p.X - cx) / s, under.Y - (p.Y - cy) / s);
            Invalidate();
        }
        #endregion

        #region Drawing
        protected override void OnPaint(PaintEventArgs e)
        {
            Draw(e.Graphics, ClientSize);
        }

        private Font F(float px, FontStyle style = FontStyle.Regular)
        {
            return SwimTheme.Ui(px * 0.75f, style);
        }

        private void Write(Graphics g, string s, float px, Color color, float x, float y, FontStyle style = FontStyle.Regular, bool right = false, bool center = false)
        {
            if (string.IsNullOrEmpty(s))
                return;

            Font font = F(px, style);
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                sf.Alignment = right ? StringAlignment.Far : center ? StringAlignment.Center : StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Far;
                g.DrawString(s, font, b, new PointF(x, y + px * 0.22f), sf);
            }
        }

        private float Measure(Graphics g, string s, float px, FontStyle style = FontStyle.Regular)
        {
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                return g.MeasureString(s ?? "", F(px, style), PointF.Empty, sf).Width;
            }
        }

        /// <summary>A text cut with "…" to a width.</summary>
        private string Fit(Graphics g, string s, float px, float width, FontStyle style = FontStyle.Regular)
        {
            if (string.IsNullOrEmpty(s) || Measure(g, s, px, style) <= width)
                return s;

            string t = s;
            while (t.Length > 1 && Measure(g, t + "…", px, style) > width)
                t = t.Substring(0, t.Length - 1);
            return t + "…";
        }

        private static void Fill(Graphics g, Color c, RectangleF r)
        {
            using (SolidBrush b = new SolidBrush(c))
                g.FillRectangle(b, r);
        }

        private static void Box(Graphics g, Color fill, Color line, RectangleF r, float radius, float width = 1f)
        {
            using (GraphicsPath path = RoundRect(r, radius))
            {
                if (fill.A > 0)
                {
                    using (SolidBrush b = new SolidBrush(fill))
                        g.FillPath(b, path);
                }

                if (line.A > 0)
                {
                    using (Pen p = new Pen(line, width))
                        g.DrawPath(p, path);
                }
            }
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }

            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void Link(RectangleF r, Action action)
        {
            links.Add(new KeyValuePair<RectangleF, Action>(r, action));
        }

        private void Draw(Graphics g, Size size)
        {
            g.Clear(SwimTheme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            scale = Math.Min(size.Width / PageWidth, size.Height / PageHeight);
            if (scale <= 0)
                return;

            shift = new PointF((size.Width - PageWidth * scale) / 2f, (size.Height - PageHeight * scale) / 2f);
            g.TranslateTransform(shift.X, shift.Y);
            g.ScaleTransform(scale, scale);
            links.Clear();
            Fill(g, Color.FromArgb(11, 22, 32), new RectangleF(0, 0, PageWidth, PageHeight));
            if (data == null)
                return;

            SwimPoseTotals totals = data.Count();
            DrawTop(g, totals);
            DrawLeft(g, totals);
            DrawView(g);
            DrawStrip(g);
            DrawRight(g);
        }

        private void DrawTop(Graphics g, SwimPoseTotals totals)
        {
            Fill(g, BarBack, TopArea);
            Write(g, SwimLang.T("ΣΗΜΑΔΕΜΑ ΣΚΕΛΕΤΟΥ"), 21, SwimTheme.Amber, 18, 37, FontStyle.Bold);
            float x = 18 + Measure(g, SwimLang.T("ΣΗΜΑΔΕΜΑ ΣΚΕΛΕΤΟΥ"), 21, FontStyle.Bold) + 28;

            // The chips on the right: where the data are, today, where the proposals come from.
            float right = 1906;
            string where = SwimLang.T("Μένουν σε αυτόν τον υπολογιστή");
            right = Chip(g, right, where, Color.FromArgb(201, 255, 230), Color.FromArgb(18, 48, 31), SwimTheme.Green, OpenRoot);
            string today = SwimLang.F($"Σήμερα {totals.DoneToday} καρέ · {Math.Round(totals.SecondsToday / 60.0)} λεπτά");
            right = Chip(g, right - 10, today, SwimTheme.Text, RowCurrent, Color.FromArgb(44, 138, 166), null);
            string source = frame == null ? "" : frame.Source == "between" ? SwimLang.T("✨ Προτάσεις: από τα διπλανά καρέ")
                : frame.Source == "near" ? SwimLang.T("✨ Προτάσεις: από το πιο κοντινό καρέ")
                : frame.Source == "model" ? SwimLang.T("✨ Προτάσεις: μοντέλο") : SwimLang.T("Τοποθέτηση με κλικ");
            if (source.Length > 0)
                right = Chip(g, right - 10, source, Color.FromArgb(230, 220, 255), Color.FromArgb(31, 26, 51), ProposalColor, null);

            if (clip != null)
            {
                string what = ClipTitle(clip);
                string fit = Fit(g, what, 17, right - x - 20, FontStyle.Bold);
                Write(g, fit, 17, Muted, x, 37, FontStyle.Bold);
                Link(new RectangleF(x, 10, Measure(g, fit, 17, FontStyle.Bold), 36), EditClip);
            }
        }

        private float Chip(Graphics g, float right, string s, Color fg, Color bg, Color line, Action action)
        {
            float w = Measure(g, s, 14.5f, FontStyle.Bold) + 26;
            RectangleF r = new RectangleF(right - w, 11, w, 34);
            Box(g, bg, line, r, 8);
            Write(g, s, 14.5f, fg, r.X + 13, 34, FontStyle.Bold);
            if (action != null)
                Link(r, action);
            return r.X;
        }

        private string ClipTitle(SwimPoseClip c)
        {
            List<string> parts = new List<string>();
            parts.Add(string.IsNullOrWhiteSpace(c.Athlete) ? SwimLang.T("Αθλητής χωρίς όνομα (F2)") : c.Athlete);
            if (!string.IsNullOrEmpty(c.Style))
                parts.Add(StyleName(c.Style).ToLowerInvariant());
            if (!string.IsNullOrEmpty(c.Kind))
                parts.Add(KindName(c.Kind).ToLowerInvariant());
            parts.Add(Path.GetFileName(c.Path));
            return string.Join(" · ", parts);
        }

        private static string StyleName(string code)
        {
            switch (code)
            {
                case "fly": return SwimLang.T("Πεταλούδα");
                case "bk": return SwimLang.T("Ύπτιο");
                case "br": return SwimLang.T("Πρόσθιο");
                case "fs": return SwimLang.T("Ελεύθερο");
                default: return SwimLang.T("Στυλ;");
            }
        }

        private static string KindName(string code)
        {
            switch (code)
            {
                case "start": return SwimLang.T("Εκκίνηση");
                case "turn": return SwimLang.T("Στροφή");
                case "swim": return SwimLang.T("Κολύμβηση");
                default: return SwimLang.T("Είδος;");
            }
        }

        private void DrawLeft(Graphics g, SwimPoseTotals totals)
        {
            Fill(g, PanelBack, LeftArea);
            Write(g, SwimLang.T("ΛΗΨΕΙΣ"), 19, SwimTheme.Amber, 16, 96, FontStyle.Bold);
            string add = SwimLang.T("+ Φάκελος");
            float aw = Measure(g, add, 14, FontStyle.Bold) + 18;
            RectangleF addBox = new RectangleF(276 - aw, 76, aw, 28);
            Box(g, RowBack, Color.FromArgb(44, 108, 132), addBox, 6);
            Write(g, add, 14, Muted, addBox.X + 9, 96, FontStyle.Bold);
            Link(addBox, AddFolder);

            List<SwimPoseClip> list = ListedClips();
            int rows = (ListBottom - ListTop) / RowHeight;
            listFirst = Math.Max(0, Math.Min(listFirst, Math.Max(0, list.Count - rows)));
            float y = ListTop;
            if (list.Count == 0)
            {
                Write(g, SwimLang.T("Πρόσθεσε τους φακέλους με τα"), 15, Muted, 16, y + 28);
                Write(g, SwimLang.T("υποβρύχια βίντεο: «+ Φάκελος»."), 15, Muted, 16, y + 50);
                if (data.Folders.Count > 0)
                    Write(g, SwimLang.T("Ψάχνω τα βίντεο των φακέλων…"), 14, Quiet, 16, y + 80);
            }

            for (int i = listFirst; i < list.Count && i < listFirst + rows; i++)
            {
                SwimPoseClip c = list[i];
                bool cur = clip != null && c.Key == clip.Key;
                bool outside = c.Underwater == 0 || !string.IsNullOrEmpty(c.Error);
                RectangleF r = new RectangleF(10, y, 272, 56);
                Box(g, cur ? RowCurrent : RowBack, cur ? LeftColor : RowLine, r, 8);
                Bitmap t = Thumb(c);
                RectangleF tr = new RectangleF(16, y + 6, 78, 44);
                if (t != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(t, tr);
                }
                else
                {
                    Fill(g, Color.FromArgb(12, 68, 99), tr);
                }

                if (outside)
                    Fill(g, Color.FromArgb(150, 7, 16, 25), tr);

                List<SwimPoseFrame> frames = data.Frames.Where(f => f.Clip == c.Key).ToList();
                int done = frames.Count(f => f.Status != SwimPoseFrame.Todo);
                int all = frames.Count;
                string name = string.IsNullOrWhiteSpace(c.Athlete) ? Path.GetFileNameWithoutExtension(c.Path) : c.Athlete;
                Write(g, Fit(g, name, 15, 120, FontStyle.Bold), 15, outside ? Quiet : SwimTheme.Text, 102, y + 23, FontStyle.Bold);
                string sub = outside ? (string.IsNullOrEmpty(c.Error) ? SwimLang.T(!string.IsNullOrEmpty(c.Note) ? c.Note : "έξω από το σημάδεμα") : SwimLang.T(c.Error))
                    : StyleName(c.Style) + " · " + KindName(c.Kind).ToLowerInvariant();
                bool held = !outside && data.IsHeld(c);
                Write(g, Fit(g, sub, 12.5f, held ? 112 : 170), 12.5f, outside ? Quiet : Muted, 102, y + 43);
                if (!outside)
                {
                    bool finished = all > 0 && done == all;
                    string count = c.Picks == null ? "…" : all == 0 ? "0" : SwimLang.F($"{done}/{all}");
                    Write(g, count + (finished ? " ✓" : ""), 14, finished ? SwimTheme.Green : SwimTheme.Text, 274, y + 23, FontStyle.Bold, true);
                    if (all > 0)
                    {
                        Fill(g, Track, new RectangleF(102, y + 49, 172, 3));
                        Fill(g, finished ? SwimTheme.Green : LeftColor, new RectangleF(102, y + 49, 172f * done / all, 3));
                    }

                    if (c.Underwater < 0)
                        Write(g, "?", 14, SwimTheme.Amber, 86, y + 22, FontStyle.Bold, true);
                    if (held)
                        Write(g, SwimLang.T("έλεγχος"), 11.5f, SwimTheme.Amber, 274, y + 43, FontStyle.Bold, true);
                }

                SwimPoseClip target = c;
                Link(r, () => OpenClip(target));
                y += RowHeight;
            }

            if (list.Count > rows)
                Write(g, SwimLang.F($"{listFirst + 1}–{Math.Min(list.Count, listFirst + rows)} από {list.Count} λήψεις · ροδέλα"), 13, Quiet, 22, ListBottom + 4);
            else if (list.Count > 0)
                Write(g, SwimLang.F($"{totals.Clips} υποβρύχιες λήψεις"), 13, Quiet, 22, ListBottom + 4);

            // The totals.
            float ty = 618;
            Write(g, SwimLang.T("ΣΥΝΟΛΟ"), 15, SwimTheme.Dim, 16, ty, FontStyle.Bold);
            Write(g, totals.Done.ToString(ci), 38, LeftColor, 14, ty + 46);
            float nw = Measure(g, totals.Done.ToString(ci), 38);
            Write(g, SwimLang.F($"/ {data.Target:N0} καρέ"), 18, Muted, 22 + nw, ty + 44);
            Fill(g, Track, new RectangleF(16, ty + 58, 260, 8));
            Fill(g, LeftColor, new RectangleF(16, ty + 58, 260f * Math.Min(1, totals.Done / (float)Math.Max(1, data.Target)), 8));

            float by = ty + 92;
            Write(g, SwimLang.T("ΑΝΑ ΣΤΥΛ"), 13.5f, SwimTheme.Dim, 16, by, FontStyle.Bold);
            by += 14;
            int quarter = Math.Max(1, data.Target / 4);
            foreach (string code in new[] { "fly", "bk", "br", "fs" })
            {
                int n;
                totals.ByStyle.TryGetValue(code, out n);
                Bar(g, by, StyleName(code), n, quarter, false);
                by += 28;
            }

            int unknownStyle;
            if (totals.ByStyle.TryGetValue("", out unknownStyle) && unknownStyle > 0)
            {
                Bar(g, by, SwimLang.T("Χωρίς στυλ"), unknownStyle, quarter, true);
                by += 28;
            }

            by += 14;
            Write(g, SwimLang.T("ΑΝΑ ΦΑΣΗ"), 13.5f, SwimTheme.Dim, 16, by, FontStyle.Bold);
            by += 14;
            int[] goals = { Round50(data.Target * 0.42), Round50(data.Target * 0.37), Round50(data.Target * 0.21) };
            string[] kinds = { "start", "swim", "turn" };
            for (int k = 0; k < kinds.Length; k++)
            {
                int n;
                totals.ByKind.TryGetValue(kinds[k], out n);
                bool few = kinds[k] == "turn" && n < goals[k] / 3 && totals.Done > 100;
                Bar(g, by, KindName(kinds[k]), n, Math.Max(1, goals[k]), few);
                by += 28;
            }

            Write(g, SwimLang.F($"{totals.Athletes} αθλητές · {totals.Held} κρατιούνται για τον έλεγχο"), 14, SwimTheme.Text, 16, by + 22, FontStyle.Bold);
            Write(g, SwimLang.T("το μοντέλο δεν τους βλέπει ποτέ"), 13, Muted, 16, by + 42);
            if (totals.ClipsUnknown > 0)
                Write(g, SwimLang.F($"? {totals.ClipsUnknown} λήψεις: υποβρύχιες; (U: έξω)"), 13, SwimTheme.Amber, 16, by + 64, FontStyle.Bold);
        }

        private static int Round50(double v)
        {
            return Math.Max(50, (int)Math.Round(v / 50.0) * 50);
        }

        private void Bar(Graphics g, float y, string label, int value, int goal, bool warn)
        {
            Write(g, label, 14.5f, SwimTheme.Text, 16, y + 15, FontStyle.Bold);
            Fill(g, Track, new RectangleF(112, y + 8, 104, 7));
            Fill(g, warn ? SwimTheme.Amber : Color.FromArgb(47, 184, 216), new RectangleF(112, y + 8, 104f * Math.Min(1, value / (float)goal), 7));
            Write(g, SwimLang.F($"{value}/{goal}"), 13.5f, warn ? SwimTheme.Amber : Muted, 276, y + 15, FontStyle.Bold, true);
        }

        private Bitmap Thumb(SwimPoseClip c)
        {
            Bitmap b;
            if (thumbs.TryGetValue(c.Key, out b))
                return b;

            string path = data.ThumbPath(c);
            if (!File.Exists(path))
                return null;

            b = ReadBitmap(path);
            if (b != null)
                thumbs[c.Key] = b;
            return b;
        }

        private void DrawView(Graphics g)
        {
            Fill(g, ViewBack, ViewArea);
            GraphicsState state = g.Save();
            g.SetClip(ViewArea);
            try
            {
                if (frame == null || image == null)
                {
                    string s = data.Clips.Count == 0 ? SwimLang.T("Πρόσθεσε τους φακέλους με τα υποβρύχια βίντεο («+ Φάκελος» αριστερά).")
                        : frame == null && clip != null && clip.Underwater == 0 ? SwimLang.T("Η λήψη είναι έξω από το σημάδεμα (F2 για να μπει).")
                        : frame == null ? SwimLang.T("Διαλέγονται τα καρέ των λήψεων…") : SwimLang.T("Βγαίνει το καρέ από το βίντεο…");
                    Write(g, s, 20, Muted, ViewArea.X + ViewArea.Width / 2, ViewArea.Y + ViewArea.Height / 2, FontStyle.Bold, false, true);
                    return;
                }

                float fit = Math.Min(ViewArea.Width / image.Width, ViewArea.Height / image.Height);
                shownScale = fit * zoom;
                PointF f = focus.X < 0 ? new PointF(image.Width / 2f, image.Height / 2f) : focus;
                shown = new RectangleF(ViewArea.X + ViewArea.Width / 2f - f.X * shownScale, ViewArea.Y + ViewArea.Height / 2f - f.Y * shownScale,
                    image.Width * shownScale, image.Height * shownScale);
                g.InterpolationMode = zoom > 2.5f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
                Bitmap nearImage = null;
                if (near != 0)
                    nears.TryGetValue(NearKey(near), out nearImage);
                Bitmap drawn = nearImage ?? image;
                RectangleF visible = RectangleF.Intersect(shown, ViewArea);
                if (visible.Width > 0 && visible.Height > 0)
                {
                    float rs = (float)drawn.Width / image.Width;
                    RectangleF source = new RectangleF((visible.X - shown.X) / shownScale * rs, (visible.Y - shown.Y) / shownScale * rs,
                        visible.Width / shownScale * rs, visible.Height / shownScale * rs);
                    g.DrawImage(drawn, visible, source, GraphicsUnit.Pixel);
                }
                if (near != 0 && nearImage == null)
                    Fill(g, Color.FromArgb(110, 7, 16, 25), ViewArea);

                DrawSkeleton(g, near != 0 ? 0.55f : 1f);
                if (dragging >= 0)
                    DrawLoupe(g, dragging);

                // The details of the picture.
                List<SwimPoseFrame> list = data.FramesOf(frame.Clip);
                int i = list.FindIndex(x => x.Id == frame.Id) + 1;
                string head = SwimLang.F($"Καρέ {i} / {list.Count} · {frame.Time:0.00} s");
                if (frame.Status == SwimPoseFrame.Done)
                    head += SwimLang.T(" · σημαδεμένο ✓");
                else if (frame.Status == SwimPoseFrame.Bad)
                    head += SwimLang.T(" · έξω");
                float hw = Measure(g, head, 16, FontStyle.Bold) + 28;
                Box(g, Color.FromArgb(200, 7, 16, 25), Color.FromArgb(44, 108, 132), new RectangleF(ViewArea.X + 14, ViewArea.Y + 14, hw, 34), 8);
                Write(g, head, 16, SwimTheme.Text, ViewArea.X + 28, ViewArea.Y + 37, FontStyle.Bold);

                if (near != 0)
                {
                    string ns = SwimLang.F($"{(near > 0 ? "+" : "−")}{Math.Abs(near):0.00} s · Esc: πίσω στο καρέ");
                    float nw = Measure(g, ns, 16, FontStyle.Bold) + 28;
                    RectangleF nr = new RectangleF(ViewArea.X + ViewArea.Width / 2 - nw / 2, ViewArea.Y + 14, nw, 34);
                    Box(g, Color.FromArgb(220, 70, 48, 16), SwimTheme.Amber, nr, 8);
                    Write(g, ns, 16, SwimTheme.Amber, nr.X + 14, nr.Y + 23, FontStyle.Bold);
                }
                else if (frame.P.Any(p => p))
                {
                    string ps = SwimLang.T("✨ πρόταση · σύρε όσα είναι λάθος · Enter = σωστά");
                    float pw = Measure(g, ps, 15, FontStyle.Bold) + 28;
                    RectangleF pr = new RectangleF(ViewArea.Right - 14 - pw, ViewArea.Y + 14, pw, 34);
                    Box(g, Color.FromArgb(225, 31, 26, 51), ProposalColor, pr, 8);
                    Write(g, ps, 15, Color.FromArgb(230, 220, 255), pr.X + 14, pr.Y + 23, FontStyle.Bold);
                }
                else if (frame.S[current] == SwimPoseState.Unset)
                {
                    string cs = SwimLang.F($"Κλικ: {SwimPoseKeys.Name(current)}");
                    float cw = Measure(g, cs, 16, FontStyle.Bold) + 28;
                    RectangleF cr = new RectangleF(ViewArea.Right - 14 - cw, ViewArea.Y + 14, cw, 34);
                    Box(g, Color.FromArgb(220, 7, 16, 25), SideColor(current), cr, 8);
                    Write(g, cs, 16, SideColor(current), cr.X + 14, cr.Y + 23, FontStyle.Bold);
                }

                if (zoom > 1.001f)
                    Write(g, SwimLang.F($"×{zoom:0.0} · 0: όλο το καρέ"), 14, Muted, ViewArea.Right - 16, ViewArea.Bottom - 16, FontStyle.Bold, true);
                if (clip != null && !string.IsNullOrEmpty(clip.View))
                {
                    string vs = SwimLang.T("Υποβρύχια κάμερα") + " · " + ViewName(clip.View);
                    float vw = Measure(g, vs, 15, FontStyle.Bold) + 28;
                    Box(g, Color.FromArgb(180, 7, 16, 25), Color.FromArgb(44, 108, 132), new RectangleF(ViewArea.X + 14, ViewArea.Bottom - 46, vw, 32), 8);
                    Write(g, vs, 15, Muted, ViewArea.X + 28, ViewArea.Bottom - 24, FontStyle.Bold);
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static string ViewName(string code)
        {
            switch (code)
            {
                case "side": return SwimLang.T("πλάγια");
                case "front": return SwimLang.T("εμπρός");
                case "below": return SwimLang.T("από κάτω");
                default: return "";
            }
        }

        private static Color SideColor(int k)
        {
            return SwimPoseKeys.IsRight(k) ? RightColor : SwimPoseKeys.IsLeft(k) ? LeftColor : HeadColor;
        }

        private void DrawSkeleton(Graphics g, float alpha)
        {
            if (frame == null)
                return;

            int a = (int)(255 * alpha);
            // The lines: the right side solid, the left side dashed, the head white; the neck to the middle of the shoulders.
            foreach (int[] bone in SwimPoseKeys.Bones)
            {
                if (!frame.HasPlace(bone[0]) || !frame.HasPlace(bone[1]))
                    continue;

                bool across = (SwimPoseKeys.IsRight(bone[0]) && SwimPoseKeys.IsLeft(bone[1])) || (SwimPoseKeys.IsLeft(bone[0]) && SwimPoseKeys.IsRight(bone[1]));
                Color c = across ? Color.FromArgb((int)(a * 0.7), HeadColor) : Color.FromArgb(a, SideColor(bone[0]));
                using (Pen p = new Pen(c, across ? 1.6f : SwimPoseKeys.IsLeft(bone[0]) ? 2.6f : 3f))
                {
                    if (SwimPoseKeys.IsLeft(bone[0]) && !across)
                        p.DashPattern = new[] { 2.7f, 1.9f };
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawLine(p, FromPicture(frame.X[bone[0]], frame.Y[bone[0]]), FromPicture(frame.X[bone[1]], frame.Y[bone[1]]));
                }
            }

            if (frame.HasPlace(SwimPoseKeys.Chin) && (frame.HasPlace(SwimPoseKeys.RShoulder) || frame.HasPlace(SwimPoseKeys.LShoulder)))
            {
                float sx = 0, sy = 0;
                int n = 0;
                foreach (int k in new[] { SwimPoseKeys.RShoulder, SwimPoseKeys.LShoulder })
                {
                    if (!frame.HasPlace(k))
                        continue;
                    sx += frame.X[k];
                    sy += frame.Y[k];
                    n++;
                }

                using (Pen p = new Pen(Color.FromArgb(a, HeadColor), 2.4f))
                    g.DrawLine(p, FromPicture(frame.X[SwimPoseKeys.Chin], frame.Y[SwimPoseKeys.Chin]), FromPicture(sx / n, sy / n));
            }

            // The points: the far side first, the current one last.
            List<int> order = Enumerable.Range(0, SwimPoseKeys.Count).Where(k => k != current).OrderBy(k => SwimPoseKeys.IsLeft(k) ? 0 : 1).ToList();
            order.Add(current);
            foreach (int k in order)
            {
                if (!frame.HasPlace(k))
                    continue;

                PointF s = FromPicture(frame.X[k], frame.Y[k]);
                DrawPoint(g, k, s, alpha, k == current);
            }
        }

        private void DrawPoint(Graphics g, int k, PointF s, float alpha, bool isCurrent)
        {
            int a = (int)(255 * alpha);
            Color side = SideColor(k);
            if (frame.P[k])
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(a * 0.22), ProposalColor)))
                    g.FillEllipse(b, s.X - 8.5f, s.Y - 8.5f, 17, 17);
                using (Pen p = new Pen(Color.FromArgb(a, ProposalColor), 2.2f) { DashPattern = new[] { 1.8f, 1.4f } })
                    g.DrawEllipse(p, s.X - 8.5f, s.Y - 8.5f, 17, 17);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, ProposalColor)))
                    g.FillEllipse(b, s.X - 2.6f, s.Y - 2.6f, 5.2f, 5.2f);
            }
            else if (frame.S[k] == SwimPoseState.Hidden)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(a * 0.35), 6, 18, 26)))
                    g.FillEllipse(b, s.X - 6.5f, s.Y - 6.5f, 13, 13);
                using (Pen p = new Pen(Color.FromArgb(a, side), 2.4f) { DashPattern = new[] { 1.25f, 1.05f } })
                    g.DrawEllipse(p, s.X - 6.5f, s.Y - 6.5f, 13, 13);
            }
            else
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, side)))
                    g.FillEllipse(b, s.X - 6.5f, s.Y - 6.5f, 13, 13);
                using (Pen p = new Pen(Color.FromArgb(a, 6, 18, 26), 2f))
                    g.DrawEllipse(p, s.X - 6.5f, s.Y - 6.5f, 13, 13);
            }

            if (!isCurrent)
                return;

            using (Pen p = new Pen(Color.FromArgb(a, Color.White), 3f))
                g.DrawEllipse(p, s.X - 10, s.Y - 10, 20, 20);
            using (Pen p = new Pen(Color.FromArgb(a, Color.White), 1.6f))
            {
                g.DrawLine(p, s.X - 22, s.Y, s.X - 12, s.Y);
                g.DrawLine(p, s.X + 12, s.Y, s.X + 22, s.Y);
                g.DrawLine(p, s.X, s.Y - 22, s.X, s.Y - 12);
                g.DrawLine(p, s.X, s.Y + 12, s.X, s.Y + 22);
            }

            string name = SwimPoseKeys.Name(k);
            float w = Measure(g, name, 14, FontStyle.Bold) + 16;
            RectangleF r = new RectangleF(s.X + 16, s.Y + 14, w, 24);
            if (r.Right > ViewArea.Right - 4)
                r.X = s.X - 16 - w;
            Box(g, Color.FromArgb((int)(a * 0.85), 7, 16, 25), Color.FromArgb(a, side), r, 6);
            Write(g, name, 14, Color.FromArgb(a, side), r.X + 8, r.Y + 17, FontStyle.Bold);
        }

        /// <summary>The magnifier (×3 of what is shown) around the point dragged, beside it.</summary>
        private void DrawLoupe(Graphics g, int k)
        {
            if (image == null || !frame.HasPlace(k))
                return;

            PointF s = FromPicture(frame.X[k], frame.Y[k]);
            const float R = 92f, Zoom = 3f;
            PointF c = new PointF(s.X - 125, s.Y - 155);
            if (c.X - R < ViewArea.X + 4)
                c.X = s.X + 125;
            if (c.Y - R < ViewArea.Y + 4)
                c.Y = s.Y + 155;

            float k3 = shownScale * Zoom;
            float half = R / k3;
            RectangleF source = new RectangleF(frame.X[k] - half, frame.Y[k] - half, 2 * half, 2 * half);
            RectangleF dest = new RectangleF(c.X - R, c.Y - R, 2 * R, 2 * R);
            using (GraphicsPath circle = new GraphicsPath())
            {
                circle.AddEllipse(c.X - R, c.Y - R, 2 * R, 2 * R);
                GraphicsState state = g.Save();
                g.SetClip(circle, CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(image, dest, source, GraphicsUnit.Pixel);
                // The lines of the point in the magnifier.
                foreach (int[] bone in SwimPoseKeys.Bones)
                {
                    if ((bone[0] != k && bone[1] != k) || !frame.HasPlace(bone[0]) || !frame.HasPlace(bone[1]))
                        continue;

                    using (Pen p = new Pen(SideColor(bone[0]), 3f))
                        g.DrawLine(p, Magnified(c, k, bone[0], k3), Magnified(c, k, bone[1], k3));
                }

                DrawPoint(g, k, c, 1f, false);
                g.Restore(state);
            }

            using (Pen p = new Pen(Color.White, 3f))
                g.DrawEllipse(p, c.X - R, c.Y - R, 2 * R, 2 * R);
            using (Pen p = new Pen(Color.FromArgb(200, Color.White), 1.4f))
            {
                g.DrawLine(p, c.X - 18, c.Y, c.X - 8, c.Y);
                g.DrawLine(p, c.X + 8, c.Y, c.X + 18, c.Y);
                g.DrawLine(p, c.X, c.Y - 18, c.X, c.Y - 8);
                g.DrawLine(p, c.X, c.Y + 8, c.X, c.Y + 18);
                double dx = s.X - c.X, dy = s.Y - c.Y, d = Math.Sqrt(dx * dx + dy * dy);
                if (d > R + 16)
                    g.DrawLine(p, (float)(c.X + dx / d * R), (float)(c.Y + dy / d * R), (float)(s.X - dx / d * 14), (float)(s.Y - dy / d * 14));
            }

            Write(g, "×3 · " + SwimPoseKeys.Name(k), 15, Color.White, c.X, c.Y + R + 22, FontStyle.Bold, false, true);
        }

        private PointF Magnified(PointF c, int k, int j, float k3)
        {
            return new PointF(c.X + (frame.X[j] - frame.X[k]) * k3, c.Y + (frame.Y[j] - frame.Y[k]) * k3);
        }

        private void DrawStrip(Graphics g)
        {
            Fill(g, BarBack, StripArea);
            float x0 = StripArea.X + 18;
            Write(g, SwimLang.T("ΚΑΡΕ ΑΠΟ ΑΥΤΗ ΤΗ ΛΗΨΗ"), 14.5f, SwimTheme.Dim, x0, 822, FontStyle.Bold);
            if (clip == null)
            {
                DrawMessage(g);
                return;
            }

            List<SwimPoseFrame> list = data.FramesOf(clip.Key);
            string of = clip.Duration > 0 ? SwimLang.F($" από {clip.Duration:0.0} s") : "";
            string note = clip.Picks == null ? SwimLang.T("διαλέγονται…")
                : SwimLang.F($"διαλέχτηκαν {list.Count} καρέ{of}: όλες οι φάσεις, όχι σχεδόν ίδια καρέ");
            Write(g, note, 14.5f, Quiet, x0 + Measure(g, SwimLang.T("ΚΑΡΕ ΑΠΟ ΑΥΤΗ ΤΗ ΛΗΨΗ"), 14.5f, FontStyle.Bold) + 14, 822);

            int per = list.Count <= 12 ? 12 : list.Count;
            float step = Math.Min(104f, 1244f / Math.Max(1, per));
            float tw = step - 8, th = Math.Min(54f, tw * 9f / 16f);
            float x = x0;
            for (int i = 0; i < list.Count; i++)
            {
                SwimPoseFrame f = list[i];
                RectangleF r = new RectangleF(x, 838, tw, th);
                Bitmap small = Small(f);
                if (small != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(small, r);
                }
                else
                {
                    Fill(g, Color.FromArgb(12, 68, 99), r);
                }

                bool cur = frame != null && f.Id == frame.Id;
                if (f.Status == SwimPoseFrame.Done)
                {
                    Box(g, Color.Empty, SwimTheme.Green, r, 5, 2f);
                    using (SolidBrush b = new SolidBrush(SwimTheme.Green))
                        g.FillEllipse(b, r.Right - 19, r.Y + 1, 18, 18);
                    Write(g, "✓", 12, Color.FromArgb(6, 32, 48), r.Right - 10, r.Y + 15, FontStyle.Bold, false, true);
                }
                else if (f.Status == SwimPoseFrame.Bad)
                {
                    Fill(g, Color.FromArgb(150, 7, 16, 25), r);
                    Write(g, "✕", 16, SwimTheme.Red, r.X + r.Width / 2, r.Y + r.Height / 2 + 6, FontStyle.Bold, false, true);
                }
                else
                {
                    Box(g, Color.Empty, Color.FromArgb(44, 76, 92), r, 5, 1.5f);
                }

                if (cur)
                    Box(g, Color.Empty, LeftColor, RectangleF.Inflate(r, 1.5f, 1.5f), 6, 3.5f);
                Write(g, (i + 1).ToString(ci), 14, cur ? SwimTheme.Text : Quiet, r.X + r.Width / 2, 912, cur ? FontStyle.Bold : FontStyle.Regular, false, true);
                SwimPoseFrame target = f;
                Link(r, () => ShowFrame(target));
                x += step;
            }

            // The time line of the video with its pictures.
            float x1 = x0, x2 = x0 + 1244;
            double length = clip.Duration > 0 ? clip.Duration : list.Count > 0 ? list[list.Count - 1].Time + 1 : 1;
            Fill(g, Track, new RectangleF(x1, 962, x2 - x1, 8));
            foreach (SwimPoseFrame f in list)
            {
                float tx = x1 + (float)((x2 - x1) * f.Time / length);
                Color c = f.Status == SwimPoseFrame.Done ? SwimTheme.Green : frame != null && f.Id == frame.Id ? LeftColor : f.Status == SwimPoseFrame.Bad ? SwimTheme.Red : Color.FromArgb(95, 127, 140);
                using (Pen p = new Pen(c, frame != null && f.Id == frame.Id ? 3f : 2.2f))
                    g.DrawLine(p, tx, 958, tx, 976);
            }

            if (frame != null)
                Write(g, SwimLang.F($"{frame.Time:0.00} s"), 15, SwimTheme.Text, x1 + (float)((x2 - x1) * frame.Time / length), 998, FontStyle.Bold, false, true);
            int ticks = (int)Math.Floor(length);
            int every = ticks > 60 ? 10 : ticks > 20 ? 5 : 1;
            for (int s = 0; s <= ticks; s += every)
                Write(g, s.ToString(ci), 12.5f, Color.FromArgb(79, 127, 144), x1 + (float)((x2 - x1) * s / length), 1016, FontStyle.Regular, false, true);
            Write(g, "s", 12.5f, Color.FromArgb(79, 127, 144), x2, 1016, FontStyle.Regular, true);
            DrawMessage(g);
        }

        private void DrawMessage(Graphics g)
        {
            string s = message;
            Color c = messageBad ? SwimTheme.Amber : Muted;
            if (string.IsNullOrEmpty(s))
            {
                s = running != null ? Working(running) : SwimLang.T("Οι προτάσεις βγαίνουν από τα καρέ της ίδιας λήψης που έχεις ήδη σημαδέψει, πριν και μετά.");
                c = running != null ? Quiet : Muted;
            }

            Write(g, Fit(g, s, 14.5f, 1240), 14.5f, c, StripArea.X + 18, 1052, messageBad ? FontStyle.Bold : FontStyle.Regular);
        }

        private string Working(Job j)
        {
            SwimPoseClip c = data.Clip(j.ClipKey);
            string name = c != null ? (string.IsNullOrWhiteSpace(c.Athlete) ? Path.GetFileName(c.Path) : c.Athlete) : "";
            switch (j.Kind)
            {
                case "scan": return SwimLang.T("Ψάχνω τα βίντεο των φακέλων…");
                case "pick": return SwimLang.T("Διαλέγω καρέ: ") + name + "…";
                case "image": return SwimLang.T("Βγάζω το καρέ από το βίντεο…");
                case "near": return SwimLang.T("Βγάζω το διπλανό καρέ…");
                case "thumb": return SwimLang.T("Μικρή εικόνα: ") + name + "…";
                default: return "";
            }
        }

        private Bitmap Small(SwimPoseFrame f)
        {
            Bitmap b;
            if (smalls.TryGetValue(f.Id, out b))
                return b;

            string path = data.ImagePath(f);
            if (!File.Exists(path) || smalls.Count > 64)
                return null;

            Bitmap big = frame != null && f.Id == frame.Id && image != null ? image : ReadBitmap(path);
            if (big == null)
                return null;

            try
            {
                b = new Bitmap(192, Math.Max(1, (int)Math.Round(192.0 * big.Height / Math.Max(1, big.Width))));
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(big, new Rectangle(0, 0, b.Width, b.Height));
                }
            }
            finally
            {
                if (big != image)
                    big.Dispose();
            }

            smalls[f.Id] = b;
            return b;
        }

        private void DropSmall(string id)
        {
            Bitmap b;
            if (smalls.TryGetValue(id, out b))
            {
                b.Dispose();
                smalls.Remove(id);
            }
        }

        private void DrawRight(Graphics g)
        {
            float x0 = RightArea.X;
            Fill(g, PanelBack, RightArea);
            Write(g, SwimLang.T("ΣΗΜΕΙΑ"), 19, SwimTheme.Amber, x0 + 16, 96, FontStyle.Bold);
            if (frame != null)
            {
                int ready = Enumerable.Range(0, SwimPoseKeys.Count).Count(k => frame.S[k] != SwimPoseState.Unset && !frame.P[k]);
                Write(g, SwimLang.F($"{ready} / {SwimPoseKeys.Count} έτοιμα"), 15, LeftColor, x0 + 316, 96, FontStyle.Bold, true);
            }

            // What the marks are.
            float ly = 122;
            using (SolidBrush b = new SolidBrush(RightColor))
                g.FillEllipse(b, x0 + 18, ly - 6, 12, 12);
            Write(g, SwimLang.T("σωστό"), 13.5f, Muted, x0 + 36, ly + 5);
            using (Pen p = new Pen(RightColor, 2.2f) { DashPattern = new[] { 1.4f, 1.1f } })
                g.DrawEllipse(p, x0 + 112, ly - 6, 12, 12);
            Write(g, SwimLang.T("κρυμμένο: εκτίμηση"), 13.5f, Muted, x0 + 130, ly + 5);
            using (Pen p = new Pen(ProposalColor, 2f) { DashPattern = new[] { 2f, 1.5f } })
                g.DrawEllipse(p, x0 + 16, ly + 19, 15, 15);
            Write(g, SwimLang.T("πρόταση: έλεγξέ τη"), 13.5f, Muted, x0 + 36, ly + 31);
            Write(g, SwimLang.T("✕ δεν φαίνεται"), 13.5f, Muted, x0 + 186, ly + 31);

            float y = 186;
            y = Group(g, y, SwimLang.T("ΚΕΦΑΛΙ"), "", 0, 2);
            string nearR = clip != null && clip.Near == "R" ? SwimLang.T("προς την κάμερα") : clip != null && clip.Near == "L" ? SwimLang.T("η μακρινή πλευρά") : "";
            string nearL = clip != null && clip.Near == "L" ? SwimLang.T("προς την κάμερα") : clip != null && clip.Near == "R" ? SwimLang.T("η μακρινή πλευρά") : "";
            y = Group(g, y + 22, SwimLang.T("ΔΕΞΙΑ"), nearR, SwimPoseKeys.RShoulder, 8);
            y = Group(g, y + 22, SwimLang.T("ΑΡΙΣΤΕΡΑ"), nearL, SwimPoseKeys.LShoulder, 8);

            RectangleF enter = new RectangleF(x0 + 12, y + 12, 306, 44);
            Box(g, Color.FromArgb(29, 74, 46), SwimTheme.Green, enter, 9);
            Box(g, SwimTheme.Amber, Color.Empty, new RectangleF(x0 + 22, y + 21, 62, 26), 5);
            Write(g, "Enter", 14.5f, Ink, x0 + 53, y + 40, FontStyle.Bold, false, true);
            Write(g, SwimLang.T("Σωστά → επόμενο καρέ"), 16, SwimTheme.Text, x0 + 96, y + 40, FontStyle.Bold);
            Link(enter, Accept);

            string[][] keys =
            {
                new[] { "Tab", SwimLang.T("επόμενο σημείο") },
                new[] { "H", SwimLang.T("κρυμμένο: κρατά την εκτίμηση") },
                new[] { "X", SwimLang.T("δεν φαίνεται (Shift: και τα υπόλοιπα)") },
                new[] { "L", SwimLang.T("αλλαγή αριστερά ⇄ δεξιά") },
                new[] { "← →", SwimLang.T("γειτονικά καρέ (δες την κίνηση)") },
                new[] { "Del", SwimLang.T("το καρέ δεν κάνει (θολό)") },
                new[] { "Ctrl+Z", SwimLang.T("αναίρεση") },
                new[] { "U · F2", SwimLang.T("όχι υποβρύχια · στοιχεία λήψης") }
            };
            float ky = y + 78;
            foreach (string[] k in keys)
            {
                float kw = Math.Max(26, Measure(g, k[0], 13.5f, FontStyle.Bold) + 12);
                Box(g, SwimTheme.Amber, Color.Empty, new RectangleF(x0 + 16, ky - 16, kw, 22), 5);
                Write(g, k[0], 13.5f, Ink, x0 + 16 + kw / 2, ky, FontStyle.Bold, false, true);
                Write(g, Fit(g, k[1], 14, 300 - kw - 10), 14, Muted, x0 + 16 + kw + 10, ky);
                ky += 25.5f;
                if (ky > 1076)
                    break;
            }
        }

        private float Group(Graphics g, float y, string title, string sub, int first, int count)
        {
            float x0 = RightArea.X;
            Write(g, title, 13.5f, SwimTheme.Dim, x0 + 16, y, FontStyle.Bold);
            if (sub.Length > 0)
                Write(g, sub, 13, Quiet, x0 + 16 + Measure(g, title, 13.5f, FontStyle.Bold) + 18, y);
            float yy = y + 10;
            for (int k = first; k < first + count; k++)
            {
                bool cur = frame != null && k == current;
                RectangleF r = new RectangleF(x0 + 12, yy, 306, 27);
                Box(g, cur ? RowCurrent : RowBack, cur ? SideColor(k) : RowLine, r, 6);
                Color side = SideColor(k);
                int st = frame != null ? frame.S[k] : SwimPoseState.Unset;
                bool prop = frame != null && frame.P[k];
                if (prop)
                {
                    using (Pen p = new Pen(ProposalColor, 2f) { DashPattern = new[] { 2f, 1.5f } })
                        g.DrawEllipse(p, x0 + 21, yy + 7f, 13, 13);
                }
                else if (st == SwimPoseState.Hidden)
                {
                    using (Pen p = new Pen(side, 2f) { DashPattern = new[] { 1.4f, 1.1f } })
                        g.DrawEllipse(p, x0 + 22, yy + 8.5f, 11, 11);
                }
                else if (st == SwimPoseState.Unset)
                {
                    using (Pen p = new Pen(Color.FromArgb(90, side), 1.5f))
                        g.DrawEllipse(p, x0 + 22, yy + 8.5f, 11, 11);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(st == SwimPoseState.Out ? Color.FromArgb(70, side) : side))
                        g.FillEllipse(b, x0 + 22, yy + 8.5f, 11, 11);
                }

                Write(g, SwimPoseKeys.Name(k), 15, SwimTheme.Text, x0 + 42, yy + 18.5f, cur ? FontStyle.Bold : FontStyle.Regular);
                string state; Color sc;
                if (cur && dragging == k)
                {
                    state = SwimLang.T("σέρνεται…");
                    sc = Color.White;
                }
                else if (prop)
                {
                    state = SwimLang.T("✨ πρόταση");
                    sc = ProposalColor;
                }
                else if (st == SwimPoseState.Visible)
                {
                    state = "✓";
                    sc = SwimTheme.Green;
                }
                else if (st == SwimPoseState.Hidden)
                {
                    state = SwimLang.T("κρυμμένο");
                    sc = Muted;
                }
                else if (st == SwimPoseState.Out)
                {
                    state = SwimLang.T("✕ δεν φαίνεται");
                    sc = Quiet;
                }
                else
                {
                    state = cur ? SwimLang.T("κλικ στο καρέ") : "—";
                    sc = cur ? SwimTheme.Amber : Quiet;
                }

                Write(g, state, st == SwimPoseState.Visible && !prop ? 17 : 14, sc, x0 + 308, yy + 18.5f, FontStyle.Bold, true);
                int target = k;
                Link(r, () => { current = target; Invalidate(); });
                yy += 29.5f;
            }

            return yy;
        }
        #endregion

        #region The picture of the checks of the build
        /// <summary>
        /// (2.57.0) The window drawn into a picture of 1920 × 1080 for the checks of the build: a fictional dataset (athletes by letters, a
        /// drawn swimmer, no real picture), a picture half marked, the right ankle being dragged with its magnifier.
        /// </summary>
        public static void Picture(string file)
        {
            string root = Path.Combine(Path.GetTempPath(), "kv-pose-picture-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (FormSwimPoseLabel form = new FormSwimPoseLabel(true))
                {
                    form.data = Fictional(root, out form.clip, out form.frame);
                    form.image = Drawn(form.frame);
                    form.imageId = form.frame.Id;
                    form.current = SwimPoseKeys.RAnkle;
                    form.dragging = SwimPoseKeys.RAnkle;
                    form.shownAt = DateTime.Now;
                    using (Bitmap b = new Bitmap((int)PageWidth, (int)PageHeight))
                    {
                        using (Graphics g = Graphics.FromImage(b))
                            form.Draw(g, b.Size);
                        b.Save(file, ImageFormat.Png);
                    }
                }
            }
            finally
            {
                try
                {
                    if (Directory.Exists(root))
                        Directory.Delete(root, true);
                }
                catch (Exception)
                {
                    // A temporary folder.
                }
            }
        }

        /// <summary>The fictional points of the picture of the checks (pixels of a picture of 1920 × 1080): a breaststroke recovery.</summary>
        public static readonly float[,] FictionalPoints =
        {
            { 1387.5f, 474f }, { 1320f, 528f },
            { 1230f, 495f }, { 1357.5f, 528f }, { 1474.5f, 537f }, { 1555.5f, 534f }, { 1009.5f, 541.5f }, { 918f, 714f }, { 829.5f, 540f }, { 772.5f, 637.5f },
            { 1218f, 480f }, { 1347f, 514.5f }, { 1464f, 523.5f }, { 1545f, 520.5f }, { 1002f, 528f }, { 909f, 699f }, { 822f, 525f }, { 765f, 621f }
        };

        private static SwimPoseDataset Fictional(string root, out SwimPoseClip clip, out SwimPoseFrame frame)
        {
            SwimPoseDataset d = new SwimPoseDataset { Root = root };
            string[][] clips =
            {
                new[] { "Αθλητής Δ", "br", "start", "1" }, new[] { "Αθλήτρια Β", "bk", "start", "1" }, new[] { "Αθλητής Α", "fly", "start", "1" },
                new[] { "Αθλήτρια Ε", "fs", "turn", "1" }, new[] { "Αθλητής Ζ", "br", "swim", "1" }, new[] { "Αθλήτρια Η", "fly", "swim", "-1" },
                new[] { "Αθλητής Θ", "bk", "turn", "1" }, new[] { "Αθλήτρια Ι", "fs", "start", "0" }
            };
            Random random = new Random(7);
            foreach (string[] c in clips)
            {
                SwimPoseClip x = new SwimPoseClip
                {
                    Key = SwimPoseDataset.KeyOf(Path.Combine(root, c[0] + ".mp4")), Path = Path.Combine(root, "video-" + c[1] + "-" + c[2] + ".mp4"),
                    Athlete = c[0], Style = c[1], Kind = c[2], View = "side", Underwater = int.Parse(c[3], ci), Duration = 9.4, Fps = 100, Width = 1920, Height = 1080
                };
                if (x.Underwater == 0)
                    x.Note = "πάνω από το νερό";
                d.Clips.Add(x);
                List<double> times = new List<double> { 0.85, 1.30, 1.85, 2.40, 2.95, 3.42, 3.85, 4.40, 5.30, 6.20, 7.10, 8.00 };
                d.SetPicks(x, times, null, null);
            }

            // Marked pictures of the other athletes (the totals), and of the first video until its sixth picture.
            int clipIndex = 0;
            foreach (SwimPoseClip x in d.Clips)
            {
                List<SwimPoseFrame> frames = d.FramesOf(x.Key);
                int done = clipIndex == 0 ? 5 : clipIndex <= 2 ? 12 : clipIndex == 3 ? 4 : 0;
                for (int i = 0; i < done && i < frames.Count; i++)
                {
                    SwimPoseFrame f = frames[i];
                    for (int k = 0; k < SwimPoseKeys.Count; k++)
                    {
                        f.X[k] = FictionalPoints[k, 0] + (float)(random.NextDouble() * 40 - 20);
                        f.Y[k] = FictionalPoints[k, 1] + (float)(random.NextDouble() * 40 - 20);
                        f.S[k] = SwimPoseKeys.IsLeft(k) ? SwimPoseState.Hidden : SwimPoseState.Visible;
                    }

                    SwimPoseDataset.Accept(f, 27);
                }

                clipIndex++;
            }

            clip = d.Clips[0];
            frame = d.FramesOf(clip.Key)[5];
            for (int k = 0; k < SwimPoseKeys.Count; k++)
            {
                frame.X[k] = FictionalPoints[k, 0];
                frame.Y[k] = FictionalPoints[k, 1];
                frame.S[k] = SwimPoseKeys.IsLeft(k) && k < SwimPoseKeys.LKnee ? SwimPoseState.Hidden : SwimPoseState.Visible;
                frame.P[k] = k == SwimPoseKeys.RToe || k >= SwimPoseKeys.LKnee;
            }

            frame.Source = "between";
            clip.Near = "R";
            d.Held.Add(SwimPoseDataset.AthleteKey("Αθλήτρια Ε"));
            return d;
        }

        /// <summary>A drawn swimmer under the water on the fictional points (no real picture).</summary>
        private static Bitmap Drawn(SwimPoseFrame f)
        {
            Bitmap b = new Bitmap(1920, 1080);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (LinearGradientBrush water = new LinearGradientBrush(new Rectangle(0, 0, 1920, 1080), Color.FromArgb(58, 156, 194), Color.FromArgb(10, 59, 87), 90f))
                    g.FillRectangle(water, 0, 0, 1920, 1080);
                using (SolidBrush surface = new SolidBrush(Color.FromArgb(140, 143, 214, 236)))
                    g.FillRectangle(surface, 0, 0, 1920, 66);
                using (SolidBrush floor = new SolidBrush(Color.FromArgb(200, 7, 26, 37)))
                    g.FillRectangle(floor, 0, 963, 1920, 39);

                Color far = Color.FromArgb(122, 116, 132), body = Color.FromArgb(181, 151, 141), suit = Color.FromArgb(20, 40, 74);
                Action<int, int, Color, float> limb = (a, c, color, w) =>
                {
                    using (Pen p = new Pen(color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(p, f.X[a], f.Y[a], f.X[c], f.Y[c]);
                };
                limb(SwimPoseKeys.LHip, SwimPoseKeys.LKnee, far, 75);
                limb(SwimPoseKeys.LKnee, SwimPoseKeys.LAnkle, far, 54);
                limb(SwimPoseKeys.LAnkle, SwimPoseKeys.LToe, far, 30);
                limb(SwimPoseKeys.LShoulder, SwimPoseKeys.LElbow, far, 45);
                limb(SwimPoseKeys.LElbow, SwimPoseKeys.LWrist, far, 39);
                limb(SwimPoseKeys.LWrist, SwimPoseKeys.LFingers, far, 27);
                limb(SwimPoseKeys.RShoulder, SwimPoseKeys.RHip, body, 126);
                limb(SwimPoseKeys.RHip, SwimPoseKeys.RKnee, body, 81);
                using (Pen p = new Pen(suit, 88) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(p, f.X[SwimPoseKeys.RHip], f.Y[SwimPoseKeys.RHip], (f.X[SwimPoseKeys.RHip] + f.X[SwimPoseKeys.RKnee]) / 2, (f.Y[SwimPoseKeys.RHip] + f.Y[SwimPoseKeys.RKnee]) / 2);
                limb(SwimPoseKeys.RKnee, SwimPoseKeys.RAnkle, body, 57);
                limb(SwimPoseKeys.RAnkle, SwimPoseKeys.RToe, body, 30);
                using (SolidBrush head = new SolidBrush(body))
                    g.FillEllipse(head, f.X[SwimPoseKeys.HeadTop] - 72, f.Y[SwimPoseKeys.HeadTop] - 26, 100, 100);
                using (SolidBrush cap = new SolidBrush(Color.FromArgb(228, 87, 46)))
                    g.FillPie(cap, f.X[SwimPoseKeys.HeadTop] - 74, f.Y[SwimPoseKeys.HeadTop] - 30, 104, 104, 200, 160);
                limb(SwimPoseKeys.RShoulder, SwimPoseKeys.RElbow, body, 48);
                limb(SwimPoseKeys.RElbow, SwimPoseKeys.RWrist, body, 40);
                limb(SwimPoseKeys.RWrist, SwimPoseKeys.RFingers, body, 28);
                using (SolidBrush tint = new SolidBrush(Color.FromArgb(46, 13, 95, 134)))
                    g.FillRectangle(tint, 0, 0, 1920, 1080);
            }

            return b;
        }
        #endregion
    }
}
