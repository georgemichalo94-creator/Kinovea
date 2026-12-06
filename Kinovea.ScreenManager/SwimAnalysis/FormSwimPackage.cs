#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.10.0) «📦 Δημιουργία αποστολής»: while the package is made, the progress of the video with the graphics and of the PDF; then the
    /// preview of both (the pages of the PDF, pictures of the video and its player), the recipients, the subject and the message that
    /// can be changed, and OK: the sending with Smash (FormSwimSmash).
    /// </summary>
    public class FormSwimPackage : Form
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private readonly SwimPackage package;
        private readonly Func<BackgroundWorker, string> render;
        private readonly Action beforeRender;
        private readonly Action afterRender;
        private readonly Action retryPdf;
        private readonly Func<bool, string, string> bodyFor;
        private readonly BackgroundWorker worker;
        private readonly ToolTip tips = new ToolTip();

        private readonly Label pdfStatus;
        private readonly FlowLayoutPanel pdfPages;
        private readonly Panel pdfScroll;
        private readonly SwimButton btnOpenPdf;
        private readonly SwimButton btnRetryPdf;
        private readonly Label videoStatus;
        private readonly ProgressBar videoProgress;
        private readonly PictureBox videoPicture;
        private readonly FlowLayoutPanel thumbs;
        private readonly SwimButton btnPlay;

        /// <summary>(2.39.0) The slides of the race (at the end of the video, the posts in the folder «Instagram») and their folder.</summary>
        private readonly Label slidesStatus;
        private readonly SwimButton btnSocial;
        private readonly TextBox txtTo;
        private readonly TextBox txtSubject;
        private readonly TextBox txtBody;
        private readonly TextBox txtSignature;
        private readonly Label lblInfo;
        private readonly SwimButton btnOk;
        private readonly SwimButton btnClose;
        private readonly SwimButton btnFolder;
        private readonly SwimButton btnBackground;

        private bool videoRunning;
        private bool videoDone;
        private string videoError;
        private bool cancelled;

        // (2.25.0) The package finished in the background («Συνέχισε με άλλον αθλητή»): the window shown once (its video starts then), its
        // video waiting for the one of another package (one video at a time), the window closed for good.
        private bool shownOnce;
        private bool waiting;
        private bool closingForGood;
        private bool leaving;
        private readonly Timer waitTimer = new Timer { Interval = 1000 };

        /// <summary>(2.25.0) The button «Συνέχισε με άλλον αθλητή» is offered (the analysis can let its package go to the background).</summary>
        public bool AllowBackground
        {
            get { return allowBackground; }
            set
            {
                allowBackground = value;
                btnBackground.Visible = value;
                UpdateState();
            }
        }

        private bool allowBackground;

        /// <summary>
        /// (2.25.0) The package goes on in the background: its window was left with «Συνέχισε με άλλον αθλητή» (ShowDialog returns Ignore),
        /// its video goes on; the window opens again from the box of the packages (not modal).
        /// </summary>
        public bool Background { get; private set; }

        /// <summary>(2.25.0) The video of the package ended (made, failed or stopped): on the window's thread, after what it does then.</summary>
        public event EventHandler VideoFinished;

        /// <summary>(2.25.0) The video is being made.</summary>
        public bool VideoRunning
        {
            get { return videoRunning; }
        }

        /// <summary>(2.25.0) The video waits for the one of another package.</summary>
        public bool VideoWaiting
        {
            get { return waiting; }
        }

        /// <summary>(2.25.0) The video is made.</summary>
        public bool VideoDone
        {
            get { return videoDone; }
        }

        /// <summary>(2.25.0) The video was not made (its error), null otherwise.</summary>
        public string VideoFailure
        {
            get { return !videoRunning && !waiting && !videoDone && !cancelled && shownOnce && !ready ? (string.IsNullOrEmpty(videoError) ? SwimLang.T("Το βίντεο δεν έγινε.") : videoError) : null; }
        }

        /// <summary>(2.25.0) How much of the video is made (0 to 100) and the text of its progress.</summary>
        public int VideoPercent
        {
            get { return videoDone ? 100 : videoProgress.Value; }
        }

        public string VideoText
        {
            get { return videoStatus.Text; }
        }

        /// <summary>(2.25.0) The package of this window.</summary>
        public SwimPackage Package
        {
            get { return package; }
        }

        /// <summary>(2.25.0) Whose package this is (the line of a video that waits for this one).</summary>
        public string QueueTitle { get; set; }
        private bool filling;
        private bool toEdited;
        private bool bodyEdited;
        private int pdfRenderSeq;
        private string pdfShown;
        private List<Bitmap> pageImages = new List<Bitmap>();

        // (2.24.3) A package made before, opened as it is: no video made, its pictures by ffmpeg.
        private bool ready;
        private string readyFfmpeg;

        /// <summary>(2.24.3) «Νέα δημιουργία» in the window of a package made before: it is made again.</summary>
        public bool Remake { get; private set; }

        /// <summary>The signature as the analyst left it (saved in the settings for the next packages).</summary>
        public string Signature
        {
            get { return txtSignature.Text.Trim(); }
        }

        public bool VideoCancelled
        {
            get { return cancelled; }
        }

        /// <param name="render">Makes the video (on a thread of its own), reports its progress (the pictures as UserState): the error or null.</param>
        /// <param name="bodyFor">The text of the message for (the report is in the KOE App, the signature).</param>
        public FormSwimPackage(SwimPackage package, string title, string signature, Func<BackgroundWorker, string> render, Action beforeRender,
            Action afterRender, Action retryPdf, Func<bool, string, string> bodyFor)
        {
            this.package = package;
            this.render = render;
            this.beforeRender = beforeRender;
            this.afterRender = afterRender;
            this.retryPdf = retryPdf;
            this.bodyFor = bodyFor;

            Text = SwimLang.T("📦 Αποστολή σε προπονητές") + (string.IsNullOrEmpty(title) ? "" : " – " + title);
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1240, 860);
            MinimumSize = new Size(940, 680);
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = SwimTheme.Back;
            ForeColor = SwimTheme.Text;
            Font = SwimTheme.Ui(9f, FontStyle.Regular);
            KeyPreview = true;

            // The PDF (left) and the video (right).
            SplitContainer split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                BackColor = SwimTheme.Back,
                SplitterWidth = 8
            };
            split.Panel1.BackColor = SwimTheme.Surface;
            split.Panel2.BackColor = SwimTheme.Surface;
            split.Panel1.Padding = new Padding(10);
            split.Panel2.Padding = new Padding(10);

            Label pdfTitle = Title(SwimLang.T("📄 Αναφορά (PDF)"));
            pdfStatus = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = SwimTheme.Dim, AutoEllipsis = true, Padding = new Padding(0, 2, 0, 0) };
            pdfScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = SwimTheme.Input };
            pdfPages = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Location = new Point(0, 0), BackColor = SwimTheme.Input };
            pdfScroll.Controls.Add(pdfPages);
            pdfScroll.Resize += (s, e) => LayoutPages();
            FlowLayoutPanel pdfButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 6, 0, 0) };
            btnOpenPdf = new SwimButton(true) { Text = SwimLang.T("Άνοιγμα PDF"), AutoSize = true, Height = 30, Enabled = false };
            btnOpenPdf.Click += (s, e) => OpenPdf();
            btnRetryPdf = new SwimButton(true) { Text = SwimLang.T("Ξαναδοκίμασε το PDF"), AutoSize = true, Height = 30, Visible = false };
            btnRetryPdf.Click += (s, e) =>
            {
                btnRetryPdf.Visible = false;
                if (retryPdf != null)
                    retryPdf();
                PdfChanged();
            };
            pdfButtons.Controls.Add(btnOpenPdf);
            pdfButtons.Controls.Add(btnRetryPdf);
            split.Panel1.Controls.Add(pdfScroll);
            split.Panel1.Controls.Add(pdfButtons);
            split.Panel1.Controls.Add(pdfStatus);
            split.Panel1.Controls.Add(pdfTitle);

            Label videoTitle = Title(SwimLang.T("🎬 Βίντεο με τα γραφικά"));
            videoStatus = new Label { Dock = DockStyle.Top, Height = 24, ForeColor = SwimTheme.Dim, AutoEllipsis = true };
            videoProgress = new ProgressBar { Dock = DockStyle.Top, Height = 10, Maximum = 100 };
            videoPicture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black, Cursor = Cursors.Hand };
            videoPicture.DoubleClick += (s, e) => PlayVideo();
            thumbs = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 104, AutoScroll = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 6, 0, 0) };
            FlowLayoutPanel videoButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 6, 0, 0) };
            btnPlay = new SwimButton(true) { Text = SwimLang.T("▶ Αναπαραγωγή"), AutoSize = true, Height = 30, Enabled = false, Primary = true };
            btnPlay.Click += (s, e) => PlayVideo();
            videoButtons.Controls.Add(btnPlay);
            btnSocial = new SwimButton(true) { Text = SwimLang.T("📱 Εικόνες Instagram"), AutoSize = true, Height = 30, Enabled = false, Visible = false };
            btnSocial.Click += (s, e) =>
            {
                if (Directory.Exists(package.SocialFolder))
                    Open(package.SocialFolder);
            };
            tips.SetToolTip(btnSocial, SwimLang.T("Ο φάκελος «Instagram» της αποστολής: οι εικόνες του αγώνα για τα social (4:5), μόνο με τα νούμερα του αγώνα."));
            videoButtons.Controls.Add(btnSocial);
            slidesStatus = new Label { Dock = DockStyle.Top, Height = 22, ForeColor = SwimTheme.Dim, AutoEllipsis = true, Visible = false, Padding = new Padding(0, 4, 0, 0) };
            split.Panel2.Controls.Add(videoPicture);
            split.Panel2.Controls.Add(thumbs);
            split.Panel2.Controls.Add(videoButtons);
            split.Panel2.Controls.Add(slidesStatus);
            split.Panel2.Controls.Add(videoProgress);
            split.Panel2.Controls.Add(videoStatus);
            split.Panel2.Controls.Add(videoTitle);

            // The message.
            TableLayoutPanel message = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 268, ColumnCount = 2, RowCount = 5, Padding = new Padding(10, 8, 10, 0), BackColor = SwimTheme.Back };
            message.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            message.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            message.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            message.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            message.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            message.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            message.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            txtTo = Field(false);
            txtSubject = Field(false);
            txtBody = Field(true);
            txtSignature = Field(false);
            message.Controls.Add(FieldLabel(SwimLang.T("Προς:")), 0, 0);
            message.Controls.Add(txtTo, 1, 0);
            message.Controls.Add(FieldLabel(SwimLang.T("Θέμα:")), 0, 1);
            message.Controls.Add(txtSubject, 1, 1);
            message.Controls.Add(FieldLabel(SwimLang.T("Μήνυμα:")), 0, 2);
            message.Controls.Add(txtBody, 1, 2);
            message.Controls.Add(FieldLabel(SwimLang.T("Υπογραφή:")), 0, 3);
            message.Controls.Add(txtSignature, 1, 3);
            lblInfo = new Label { Dock = DockStyle.Fill, ForeColor = SwimTheme.Dim, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
            message.Controls.Add(lblInfo, 0, 4);
            message.SetColumnSpan(lblInfo, 2);

            Panel buttons = new Panel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(10, 8, 10, 8), BackColor = SwimTheme.Back };
            btnOk = new SwimButton(true) { Text = SwimLang.T("✓ OK – Αποστολή με Smash"), AutoSize = true, Height = 34, Primary = true, Enabled = false, Dock = DockStyle.Right };
            btnClose = new SwimButton(true) { Text = SwimLang.T("Ακύρωση"), AutoSize = true, Height = 34, Dock = DockStyle.Right };
            btnFolder = new SwimButton(true) { Text = SwimLang.T("Άνοιγμα φακέλου"), AutoSize = true, Height = 34, Dock = DockStyle.Left };
            // (2.25.0) The package finishes by itself in the background and the screens are free for the next athlete.
            btnBackground = new SwimButton(true) { Text = SwimLang.T("⏩ Συνέχισε με άλλον αθλητή"), AutoSize = true, Height = 34, Dock = DockStyle.Left, Primary = true, Visible = false };
            tips.SetToolTip(btnBackground, SwimLang.T("Η αποστολή τελειώνει μόνη της στο παρασκήνιο, με τις ίδιες οθόνες και την ίδια ανάλυση (κρυμμένες): οι οθόνες αδειάζουν για τον επόμενο αθλητή. Η πρόοδος φαίνεται κάτω δεξιά."));
            Panel gap = new Panel { Width = 8, Dock = DockStyle.Right };
            Panel gapLeft = new Panel { Width = 8, Dock = DockStyle.Left };
            // Docked from the last added: «Άνοιγμα φακέλου» on the left edge, the button of the background next to it.
            buttons.Controls.Add(btnClose);
            buttons.Controls.Add(gap);
            buttons.Controls.Add(btnOk);
            buttons.Controls.Add(btnBackground);
            buttons.Controls.Add(gapLeft);
            buttons.Controls.Add(btnFolder);
            btnOk.Click += (s, e) => Ok();
            btnClose.Click += (s, e) => CloseOrCancel();
            btnFolder.Click += (s, e) => OpenFolder();
            btnBackground.Click += (s, e) => GoBackground();

            Controls.Add(split);
            Controls.Add(message);
            Controls.Add(buttons);
            AcceptButton = null;

            filling = true;
            txtTo.Text = string.Join(", ", package.Recipients.ToArray());
            txtSubject.Text = package.Subject;
            txtSignature.Text = signature ?? "";
            txtBody.Text = (package.Body ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            filling = false;
            txtTo.TextChanged += (s, e) => { if (!filling) toEdited = true; };
            txtBody.TextChanged += (s, e) => { if (!filling) bodyEdited = true; };
            txtSignature.TextChanged += (s, e) =>
            {
                if (!filling && !bodyEdited)
                    SetBody(bodyFor != null ? bodyFor(package.Archived == true, txtSignature.Text) : txtBody.Text);
            };

            // (2.25.0) The line of a video that waits follows the progress of the one it waits for.
            waitTimer.Tick += (s, e) =>
            {
                if (!waiting)
                {
                    waitTimer.Stop();
                    return;
                }

                videoStatus.Text = SwimPackageQueue.WaitingText();
            };

            worker = new BackgroundWorker { WorkerReportsProgress = true, WorkerSupportsCancellation = true };
            worker.DoWork += (s, e) => e.Result = render != null ? render((BackgroundWorker)s) : SwimLang.T("Χωρίς βίντεο.");
            worker.ProgressChanged += Worker_ProgressChanged;
            worker.RunWorkerCompleted += Worker_RunWorkerCompleted;

            Shown += (s, e) =>
            {
                // (2.25.0) Shown again (back from «Συνέχισε με άλλον αθλητή», or from the box of the packages): as it is.
                if (shownOnce)
                {
                    PdfChanged();
                    return;
                }

                shownOnce = true;
                split.SplitterDistance = (int)(split.Width * 0.44);
                if (ready)
                    LoadPictures();
                else
                    StartVideo();
                PdfChanged();
            };
            FormClosed += (s, e) =>
            {
                // (2.24.3) The recipients, the subject and the text kept with the package also without OK (OK writes them): the window of
                // the ready package has them next time.
                if (videoDone && !cancelled && !Remake && DialogResult != DialogResult.OK)
                    KeepMessage();
            };
            FormClosing += (s, e) =>
            {
                // (2.25.0) Left for the background (ShowDialog returns, the window is not closed for good): the video goes on, the window
                // comes back from the box of the packages.
                if (leaving)
                {
                    leaving = false;
                    return;
                }

                // (2.25.0) The window of a package in the background (not modal) leaves: Kinovea in front again, not another program.
                bool front = Background && Owner != null && ActiveForm == this;

                // (2.25.0) A package in the background: its window only hides while its video is made (Ακύρωση stops it).
                if (Background && !closingForGood && (videoRunning || waiting) && !cancelled)
                {
                    e.Cancel = true;
                    Hide();
                    if (front)
                        SwimAnalysisManager.FrontAgain(Owner);
                    return;
                }

                if (front && !videoRunning)
                    SwimAnalysisManager.FrontAgain(Owner);

                // (2.25.0) A video waiting for the one of another package: it does not start.
                if (waiting)
                {
                    cancelled = true;
                    waiting = false;
                    SwimPackageQueue.Forget(this);
                    return;
                }

                // The video is being made: it stops first (the reader of the video is given back), then the window closes.
                if (videoRunning)
                {
                    e.Cancel = true;
                    cancelled = true;
                    worker.CancelAsync();
                    btnClose.Enabled = false;
                    videoStatus.Text = SwimLang.T("Σταματά…");
                }
            };
            UpdateState();
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposing)
            {
                base.Dispose(false);
                return;
            }

            // The images after the controls that show them.
            waitTimer.Stop();
            waitTimer.Dispose();
            worker.Dispose();
            tips.Dispose();
            videoPicture.Image = null;
            List<Image> images = pageImages.Cast<Image>().Concat(package.Thumbs.Where(t => t.Image != null).Select(t => (Image)t.Image)).ToList();
            base.Dispose(true);
            foreach (Image image in images)
                image.Dispose();
            pageImages.Clear();
            foreach (SwimPackageThumb t in package.Thumbs)
                t.Image = null;
        }

        private static Label Title(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Top, Height = 28, Font = SwimTheme.Ui(11f, FontStyle.Bold), ForeColor = SwimTheme.AccentLight };
        }

        private static Label FieldLabel(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = SwimTheme.Dim };
        }

        private static TextBox Field(bool multiline)
        {
            return new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = multiline,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                AcceptsReturn = multiline,
                BackColor = SwimTheme.Input,
                ForeColor = SwimTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 3, 0, 3)
            };
        }

        private void SetBody(string text)
        {
            filling = true;
            txtBody.Text = (text ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            filling = false;
        }

        /// <summary>
        /// (2.24.3) The window of a package made before, as it is (its video and PDF in its folder, its message from its file), called before
        /// it is shown: a line on top with when it was made and «Νέα δημιουργία» (amber when the analysis changed after it; null: not known,
        /// a package of an earlier version); the pictures of its video by ffmpeg.
        /// </summary>
        public void ShowReady(string made, bool? changed, string ffmpeg)
        {
            ready = true;
            readyFfmpeg = ffmpeg;
            videoDone = true;
            videoProgress.Visible = false;
            if (package.MessageKept)
            {
                // The recipients and the text as they were kept (not made again from the analysis).
                toEdited = true;
                bodyEdited = true;
            }

            bool warn = changed == true;
            string when = string.IsNullOrWhiteSpace(made) ? "" : string.Format(SwimLang.T(" · φτιάχτηκε {0}"), made.Trim());
            string text = warn
                ? SwimLang.T("⚠ Η ανάλυση άλλαξε μετά την έτοιμη αποστολή: το βίντεο και το PDF της αποστολής δεν έχουν τις αλλαγές. Για να μπουν: «Νέα δημιουργία».")
                : changed == false
                    ? SwimLang.T("📦 Έτοιμη αποστολή") + when + SwimLang.T(" — άνοιξε όπως ήταν, το βίντεο και το PDF δεν ξαναγίνονται.")
                    : SwimLang.T("📦 Έτοιμη αποστολή") + when + SwimLang.T(" — άνοιξε όπως ήταν· αν άλλαξες την ανάλυση μετά, «Νέα δημιουργία».");
            Color accent = warn ? SwimTheme.Amber : SwimTheme.Accent;
            Panel bar = new Panel { Name = "readyBar", Dock = DockStyle.Top, Height = 46, Padding = new Padding(16, 6, 10, 6), BackColor = warn ? SwimTheme.AmberDark : Color.FromArgb(7, 42, 58) };
            bar.Paint += (s, e) =>
            {
                using (SolidBrush b = new SolidBrush(accent))
                    e.Graphics.FillRectangle(b, 0, 0, 4, bar.Height);
            };
            Label label = new Label
            {
                Name = "readyText",
                Text = text,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = warn ? SwimTheme.Amber : SwimTheme.Text
            };
            SwimButton remake = new SwimButton(true) { Name = "btnRemake", Text = SwimLang.T("🔄 Νέα δημιουργία"), AutoSize = true, Height = 34, Dock = DockStyle.Right, Highlighted = warn };
            tips.SetToolTip(remake, SwimLang.T("Το βίντεο και το PDF γίνονται ξανά από την ανάλυση όπως είναι τώρα (στη θέση των παλιών)."));
            remake.Click += (s, e) =>
            {
                Remake = true;
                DialogResult = DialogResult.Retry;
                Close();
            };
            bar.Controls.Add(label);
            bar.Controls.Add(remake);
            Controls.Add(bar);
            UpdateState();
        }

        /// <summary>(2.24.3) The pictures of the video of a ready package, read by ffmpeg on a thread of the pool, shown as they come.</summary>
        private void LoadPictures()
        {
            List<SwimPackageMoment> moments = (package.Moments ?? new List<SwimPackageMoment>()).ToList();
            string video = package.VideoPath;
            string ffmpeg = readyFfmpeg;
            if (moments.Count == 0 || string.IsNullOrEmpty(ffmpeg))
                return;

            Task.Factory.StartNew(() =>
            {
                foreach (SwimPackageMoment m in moments)
                {
                    if (IsDisposed)
                        return;
                    Bitmap image = SwimVideoEncoder.Frame(ffmpeg, video, m.Seconds, 480);
                    if (image == null)
                        continue;
                    SwimPackageThumb thumb = new SwimPackageThumb { Label = m.Label, Seconds = m.Seconds, Image = image };
                    Action show = () =>
                    {
                        if (IsDisposed)
                        {
                            image.Dispose();
                            return;
                        }

                        package.Thumbs.Add(thumb);
                        AddThumb(thumb);
                    };

                    try
                    {
                        if (IsDisposed || !IsHandleCreated)
                        {
                            image.Dispose();
                            return;
                        }

                        BeginInvoke(show);
                    }
                    catch (InvalidOperationException)
                    {
                        // The window closed meanwhile.
                        image.Dispose();
                        return;
                    }
                }
            });
        }

        /// <summary>(2.24.3) The recipients, the subject and the text of the window into the package and its message file (quietly).</summary>
        private void KeepMessage()
        {
            package.Recipients = SwimPackage.ParseRecipients(txtTo.Text);
            package.Subject = txtSubject.Text.Trim();
            package.Body = txtBody.Text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            try
            {
                package.WriteMessage();
            }
            catch (Exception)
            {
                // Kept for the next time only: the sending does not need it.
            }
        }

        #region Video
        private void StartVideo()
        {
            if (render == null || videoRunning || cancelled)
                return;

            // (2.25.0) One video at a time: the one of a package made in the background first.
            if (!SwimPackageQueue.Take(this))
            {
                waiting = true;
                videoStatus.Text = SwimPackageQueue.WaitingText();
                waitTimer.Start();
                UpdateState();
                return;
            }

            waiting = false;
            waitTimer.Stop();
            videoRunning = true;
            videoStatus.Text = SwimLang.T("Το βίντεο γίνεται με τα γραφικά…");
            if (beforeRender != null)
                beforeRender();
            worker.RunWorkerAsync();
            UpdateState();
        }

        /// <summary>(2.25.0) The video of another package ended: this one starts (called on the window's thread).</summary>
        internal void StartQueued()
        {
            if (IsDisposed || !waiting)
                return;
            waiting = false;
            StartVideo();
        }

        /// <summary>
        /// (2.25.0) «Συνέχισε με άλλον αθλητή»: the window is left (ShowDialog returns Ignore) and the package goes on in the background;
        /// StayHere when it cannot.
        /// </summary>
        private void GoBackground()
        {
            if (!AllowBackground || Background || cancelled || (!videoRunning && !waiting))
                return;

            Background = true;
            leaving = true;
            DialogResult = DialogResult.Ignore;
        }

        /// <summary>(2.25.0) The package could not go to the background (the drawings of a screen kept by the analyst): back in its window.</summary>
        public void StayHere()
        {
            Background = false;
            leaving = false;
            DialogResult = DialogResult.None;
            UpdateState();
        }

        /// <summary>(2.25.0) The package is in the background: its window from the box of the packages, not modal.</summary>
        public void ShowAgain(Form owner)
        {
            if (IsDisposed)
                return;

            if (!Visible)
            {
                DialogResult = DialogResult.None;
                if (owner != null && !owner.IsDisposed)
                    Show(owner);
                else
                    Show();
            }

            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Activate();
        }

        /// <summary>(2.25.0) A package in the background whose video ended: its window closed as with «Κλείσιμο» (from the box of the packages).</summary>
        public void CloseForGood()
        {
            if (IsDisposed || videoRunning || waiting)
                return;
            closingForGood = true;
            DialogResult = DialogResult.Cancel;
            Close();
        }

        /// <summary>(2.25.0) Kinovea closes: the video of a package in the background stops (true when it was being made or waited).</summary>
        public bool StopForClose()
        {
            if (waiting)
            {
                waiting = false;
                cancelled = true;
                SwimPackageQueue.Forget(this);
                return true;
            }

            if (!videoRunning)
                return false;

            cancelled = true;
            worker.CancelAsync();
            return true;
        }

        private void Worker_ProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            videoProgress.Value = Math.Max(0, Math.Min(100, e.ProgressPercentage));
            SwimPackageThumb thumb = e.UserState as SwimPackageThumb;
            if (thumb != null)
                AddThumb(thumb);
            else if (e.UserState is string)
                videoStatus.Text = (string)e.UserState;
        }

        private void Worker_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            videoRunning = false;
            if (afterRender != null)
                afterRender();
            videoError = e.Error != null ? e.Error.Message : e.Result as string;
            videoDone = !cancelled && string.IsNullOrEmpty(videoError) && package.VideoReady;

            // (2.25.0) The next video (of a package in the background, or waiting in its window) can start.
            SwimPackageQueue.Release(this);
            EventHandler finished = VideoFinished;
            if (finished != null)
            {
                try
                {
                    finished(this, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    log.Error("Error after the video of the package.", ex);
                }
            }

            if (cancelled)
            {
                closingForGood = true;
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }

            videoProgress.Value = videoDone ? 100 : 0;
            videoProgress.Visible = false;
            UpdateState();
        }

        private void AddThumb(SwimPackageThumb thumb)
        {
            if (thumb.Image == null)
                return;
            PictureBox box = new PictureBox
            {
                Image = thumb.Image,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(144, 81),
                Margin = new Padding(0, 0, 6, 0),
                BackColor = Color.Black,
                Cursor = Cursors.Hand
            };
            tips.SetToolTip(box, thumb.Label);
            Label label = new Label { Text = thumb.Label, AutoSize = false, Size = new Size(144, 16), ForeColor = SwimTheme.Dim, Font = SwimTheme.Ui(7.5f, FontStyle.Regular), TextAlign = ContentAlignment.MiddleCenter };
            Panel cell = new Panel { Size = new Size(150, 98), Margin = new Padding(0) };
            box.Location = new Point(0, 0);
            label.Location = new Point(0, 82);
            cell.Controls.Add(box);
            cell.Controls.Add(label);
            box.Click += (s, e) => videoPicture.Image = thumb.Image;
            box.DoubleClick += (s, e) => PlayVideo();
            thumbs.Controls.Add(cell);
            videoPicture.Image = thumb.Image;
        }

        private void PlayVideo()
        {
            if (!videoDone || !File.Exists(package.VideoPath))
                return;
            Open(package.VideoPath);
        }
        #endregion

        #region PDF
        /// <summary>The PDF arrived, failed or is asked again (called by the analysis, on the window's thread): its state and pages.</summary>
        public void PdfChanged()
        {
            if (IsDisposed)
                return;

            if (package.PdfReady && File.Exists(package.PdfPath))
            {
                pdfStatus.ForeColor = SwimTheme.Green;
                pdfStatus.Text = "✓ " + package.PdfFileName + " · " + SwimPackage.SizeText(new FileInfo(package.PdfPath).Length) +
                    (package.PdfShortReady && File.Exists(package.PdfShortPath)
                        ? "\n✓ " + Path.GetFileName(package.PdfShortPath) + " · " + SwimPackage.SizeText(new FileInfo(package.PdfShortPath).Length) : "") +
                    (string.IsNullOrEmpty(package.ArchiveNote) ? "" : "\n" + package.ArchiveNote);
                btnOpenPdf.Enabled = true;
                btnRetryPdf.Visible = false;
                if (pdfShown != package.PdfPath + "|" + File.GetLastWriteTimeUtc(package.PdfPath).Ticks.ToString(CultureInfo.InvariantCulture))
                    RenderPages();
            }
            else if (package.PdfWaiting && string.IsNullOrEmpty(package.PdfError))
            {
                pdfStatus.ForeColor = SwimTheme.Dim;
                pdfStatus.Text = SwimLang.T("Το PDF γίνεται στο Google Sheet…");
                btnOpenPdf.Enabled = false;
            }
            else
            {
                pdfStatus.ForeColor = SwimTheme.Warn;
                string text = !string.IsNullOrEmpty(package.PdfError) ? "⚠ " + package.PdfError : "⚠ " + (package.PdfNote ?? SwimLang.T("Χωρίς PDF."));
                pdfStatus.Text = text;
                btnOpenPdf.Enabled = !string.IsNullOrEmpty(package.PdfUrl);
                btnRetryPdf.Visible = retryPdf != null && !string.IsNullOrEmpty(package.PdfError);
            }

            // The recipients and the line of the KOE App in the message (unless the analyst changed them).
            if (!toEdited)
            {
                filling = true;
                txtTo.Text = string.Join(", ", package.Recipients.ToArray());
                filling = false;
            }

            if (!bodyEdited && bodyFor != null)
                SetBody(bodyFor(package.Archived == true, txtSignature.Text));
            UpdateState();
        }

        private void RenderPages()
        {
            string path = package.PdfPath;
            pdfShown = path + "|" + File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture);
            int seq = ++pdfRenderSeq;
            int width = Math.Max(600, Math.Min(1400, pdfScroll.ClientSize.Width * 2));
            // Drawn on a thread of the pool, shown on the thread of the window (BeginInvoke: whatever the synchronization context).
            Task.Factory.StartNew(() =>
            {
                string error;
                List<Bitmap> pages = SwimPdfPages.Render(path, width, 16, out error);
                Action show = () =>
                {
                    if (IsDisposed || seq != pdfRenderSeq)
                    {
                        if (pages != null)
                            pages.ForEach(b => b.Dispose());
                        return;
                    }

                    ShowPages(pages, error);
                };

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(show);
                    else if (pages != null)
                        pages.ForEach(b => b.Dispose());
                }
                catch (InvalidOperationException)
                {
                    // The window closed meanwhile.
                    if (pages != null)
                        pages.ForEach(b => b.Dispose());
                }
            });
        }

        private void ShowPages(List<Bitmap> pages, string error)
        {
            pdfPages.SuspendLayout();
            foreach (Control c in pdfPages.Controls.Cast<Control>().ToList())
            {
                pdfPages.Controls.Remove(c);
                c.Dispose();
            }

            foreach (Bitmap b in pageImages)
                b.Dispose();
            pageImages = pages ?? new List<Bitmap>();
            if (pages == null || pages.Count == 0)
            {
                Label none = new Label
                {
                    Text = SwimLang.T("Η προεπισκόπηση των σελίδων δεν έγινε σε αυτόν τον υπολογιστή: «Άνοιγμα PDF».") +
                        (string.IsNullOrEmpty(error) ? "" : "\n(" + error + ")"),
                    AutoSize = false,
                    Size = new Size(Math.Max(200, pdfScroll.ClientSize.Width - 24), 80),
                    ForeColor = SwimTheme.Dim,
                    Margin = new Padding(12)
                };
                pdfPages.Controls.Add(none);
            }
            else
            {
                foreach (Bitmap page in pages)
                {
                    PictureBox box = new PictureBox { Image = page, SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(12, 12, 12, 0), BackColor = Color.White };
                    box.DoubleClick += (s, e) => OpenPdf();
                    pdfPages.Controls.Add(box);
                }
            }

            pdfPages.ResumeLayout();
            LayoutPages();
        }

        private void LayoutPages()
        {
            int width = Math.Max(120, pdfScroll.ClientSize.Width - 24 - SystemInformation.VerticalScrollBarWidth);
            foreach (Control c in pdfPages.Controls)
            {
                PictureBox box = c as PictureBox;
                if (box == null || box.Image == null)
                    continue;
                box.Size = new Size(width, (int)Math.Round(width * box.Image.Height / (double)Math.Max(1, box.Image.Width)));
            }
        }

        private void OpenPdf()
        {
            if (package.PdfReady && File.Exists(package.PdfPath))
                Open(package.PdfPath);
            else if (!string.IsNullOrEmpty(package.PdfUrl))
                Open(package.PdfUrl);
        }
        #endregion

        private void UpdateState()
        {
            if (IsDisposed)
                return;

            bool pdfWaiting = package.PdfWaiting && !package.PdfReady && string.IsNullOrEmpty(package.PdfError);

            // (2.25.0) The button of the background while the video is made or waits.
            btnBackground.Enabled = !Background && !cancelled && (videoRunning || waiting);
            if (videoRunning || waiting)
            {
                btnClose.Text = SwimLang.T("Ακύρωση");
                if (waiting)
                {
                    videoStatus.ForeColor = SwimTheme.Dim;
                    videoStatus.Text = SwimPackageQueue.WaitingText();
                }
            }
            else if (videoDone)
            {
                string size = File.Exists(package.VideoPath) ? SwimPackage.SizeText(new FileInfo(package.VideoPath).Length) : "";
                TimeSpan d = TimeSpan.FromSeconds(Math.Max(0, package.VideoSeconds));
                videoStatus.ForeColor = SwimTheme.Green;
                // (2.24.3) A package made before: what is known about its video.
                videoStatus.Text = "✓ " + package.VideoFileName +
                    (package.VideoSeconds > 0 ? " · " + string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", (int)d.TotalMinutes, d.Seconds) : "") +
                    (package.VideoSize.Width > 0 ? " · " + package.VideoSize.Width + "x" + package.VideoSize.Height : "") +
                    (size.Length > 0 ? " · " + size : "") +
                    (package.VideoHasSound ? SwimLang.T(" · με ήχο") : SwimLang.T(" · χωρίς ήχο")) +
                    (package.VideoScreens >= 2 ? string.Format(CultureInfo.InvariantCulture, SwimLang.T(" · {0} οθόνες μαζί"), package.VideoScreens) : "") +
                    (package.VideoSlides > 0 ? string.Format(CultureInfo.InvariantCulture, SwimLang.T(" · {0} διαφάνειες στο τέλος"), package.VideoSlides) : "");
                btnPlay.Enabled = true;
                btnClose.Text = SwimLang.T("Κλείσιμο");
            }
            else
            {
                videoStatus.ForeColor = SwimTheme.Warn;
                videoStatus.Text = "⚠ " + (string.IsNullOrEmpty(videoError) ? SwimLang.T("Το βίντεο δεν έγινε.") : videoError);
                btnClose.Text = SwimLang.T("Κλείσιμο");
            }

            btnOk.Enabled = videoDone && !pdfWaiting;
            btnOk.Text = videoDone && pdfWaiting ? SwimLang.T("Περιμένω το PDF…") : SwimLang.T("✓ OK – Αποστολή με Smash");
            SlidesChanged();
            string[] files = package.Files;
            long bytes = files.Sum(f => new FileInfo(f).Length);

            // (2.25.0) While the video is made, the line says what the button of the background does.
            if (allowBackground && btnBackground.Enabled)
            {
                lblInfo.ForeColor = SwimTheme.AccentLight;
                lblInfo.Text = SwimLang.T("Με «Συνέχισε με άλλον αθλητή» η αποστολή τελειώνει μόνη της στο παρασκήνιο και οι οθόνες αδειάζουν για τον επόμενο αθλητή.");
                return;
            }

            lblInfo.ForeColor = SwimTheme.Dim;
            lblInfo.Text = SwimLang.T("Φάκελος: ") + package.Folder + (files.Length > 0 ? "   ·   " + files.Length + SwimLang.T(" αρχεία, ") + SwimPackage.SizeText(bytes) : "") +
                (bytes > 25L * 1024 * 1024 ? SwimLang.T("   ·   μεγάλο για email: με Smash") : "");
        }

        /// <summary>
        /// (2.39.0) The slides of the race: being made with the PDF, made (for the end of the video, and the posts in the folder
        /// «Instagram»), put in the video, or why not (called by the analysis too, on the window's thread).
        /// </summary>
        public void SlidesChanged()
        {
            if (IsDisposed)
                return;

            int social = package.SocialCount;
            int slides;
            lock (package.Slides)
                slides = package.Slides.Count;
            bool shown = package.SlidesWanted || social > 0;
            slidesStatus.Visible = shown;
            btnSocial.Visible = shown;
            btnSocial.Enabled = social > 0;
            if (!shown)
                return;

            string posts = social > 0 ? string.Format(CultureInfo.InvariantCulture, SwimLang.T(" · 📱 {0} εικόνες για τα social στον φάκελο «Instagram»"), social) : "";
            if (package.SlidesWaiting)
            {
                slidesStatus.ForeColor = SwimTheme.Dim;
                slidesStatus.Text = package.Technique ? SwimLang.T("🎞️ Οι διαφάνειες της ανάλυσης γίνονται με το PDF…") : SwimLang.T("🎞️ Οι διαφάνειες του αγώνα γίνονται με το PDF…");
            }
            else if (package.VideoSlides > 0)
            {
                slidesStatus.ForeColor = SwimTheme.Green;
                slidesStatus.Text = string.Format(CultureInfo.InvariantCulture, SwimLang.T("✓ 🎞️ {0} διαφάνειες στο τέλος του βίντεο ({1}″)"), package.VideoSlides,
                    Math.Round(package.VideoSlidesSeconds)) + posts;
            }
            else if (slides > 0 && !package.VideoReady)
            {
                slidesStatus.ForeColor = SwimTheme.Dim;
                slidesStatus.Text = string.Format(CultureInfo.InvariantCulture, SwimLang.T("🎞️ {0} διαφάνειες έτοιμες για το τέλος του βίντεο"), slides) + posts;
            }
            else if (!string.IsNullOrEmpty(package.SlidesNote))
            {
                slidesStatus.ForeColor = SwimTheme.Warn;
                slidesStatus.Text = "⚠ " + package.SlidesNote + posts;
            }
            else
            {
                slidesStatus.ForeColor = SwimTheme.Dim;
                slidesStatus.Text = social > 0 ? posts.TrimStart(' ', '·').Trim() : SwimLang.T("🎞️ Χωρίς διαφάνειες στο βίντεο.");
            }
        }

        private void Ok()
        {
            package.Recipients = SwimPackage.ParseRecipients(txtTo.Text);
            package.Subject = txtSubject.Text.Trim();
            package.Body = txtBody.Text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            try
            {
                package.WriteMessage();
            }
            catch (Exception e)
            {
                MessageBox.Show(this, SwimLang.T("Το μήνυμα δεν γράφτηκε στον φάκελο: ") + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            closingForGood = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void CloseOrCancel()
        {
            if (videoRunning)
            {
                cancelled = true;
                worker.CancelAsync();
                btnClose.Enabled = false;
                videoStatus.Text = SwimLang.T("Σταματά…");
                UpdateState();
                return;
            }

            // (2.25.0) A video that waited for another one: it does not start.
            if (waiting)
            {
                waiting = false;
                cancelled = true;
                SwimPackageQueue.Forget(this);
            }

            closingForGood = true;
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void OpenFolder()
        {
            string[] files = package.Files;
            if (files.Length > 0)
                Open("explorer.exe", "/select,\"" + files[0] + "\"");
            else if (Directory.Exists(package.Folder))
                Open(package.Folder);
        }

        internal static void Open(string target, string arguments = null)
        {
            try
            {
                if (arguments == null)
                    Process.Start(target);
                else
                    Process.Start(target, arguments);
            }
            catch (Exception)
            {
                // Nothing to open it with: the folder of the package is shown in the window.
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                CloseOrCancel();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>
    /// (2.10.0) After the OK of the package: a small window over the others while the analyst sends with Smash (opened in the browser):
    /// the files dragged from here onto the page, the recipients, the subject and the message copied one by one, and «Στάλθηκε».
    /// </summary>
    public class FormSwimSmash : Form
    {
        private readonly SwimPackage package;
        private readonly Action sent;

        public FormSwimSmash(SwimPackage package, Action sent)
        {
            this.package = package;
            this.sent = sent;

            Text = SwimLang.T("📤 Αποστολή με Smash");
            StartPosition = FormStartPosition.Manual;
            Size = new Size(470, 640);
            MinimumSize = new Size(420, 560);
            TopMost = true;
            ShowInTaskbar = true;
            MaximizeBox = false;
            MinimizeBox = true;
            BackColor = SwimTheme.Back;
            ForeColor = SwimTheme.Text;
            Font = SwimTheme.Ui(9f, FontStyle.Regular);
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(area.Right - Width - 16, area.Top + 40);

            TableLayoutPanel t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12), BackColor = SwimTheme.Back };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            string[] files = package.Files;
            long bytes = files.Sum(f => new FileInfo(f).Length);
            t.Controls.Add(Step(SwimLang.T("1. Σύρε τα αρχεία με το ποντίκι από εδώ στη σελίδα του Smash")));
            Label drag = new Label
            {
                Text = "📎  " + string.Join("\n      ", files.Select(Path.GetFileName).ToArray()) + "\n      " + files.Length + SwimLang.T(" αρχεία, ") + SwimPackage.SizeText(bytes),
                AutoSize = false,
                Height = 78,
                Dock = DockStyle.Top,
                BackColor = SwimTheme.AccentDark,
                ForeColor = SwimTheme.Text,
                Padding = new Padding(8),
                Cursor = Cursors.SizeAll,
                Margin = new Padding(0, 2, 0, 4)
            };
            drag.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || files.Length == 0)
                    return;
                DataObject data = new DataObject(DataFormats.FileDrop, files);
                drag.DoDragDrop(data, DragDropEffects.Copy);
            };
            t.Controls.Add(drag);
            FlowLayoutPanel fileButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 8) };
            SwimButton open = new SwimButton(true) { Text = SwimLang.T("Άνοιγμα Smash"), AutoSize = true, Height = 30 };
            open.Click += (s, e) => FormSwimPackage.Open("https://fromsmash.com/");
            SwimButton folder = new SwimButton(true) { Text = SwimLang.T("Άνοιγμα φακέλου"), AutoSize = true, Height = 30 };
            folder.Click += (s, e) =>
            {
                if (files.Length > 0)
                    FormSwimPackage.Open("explorer.exe", "/select,\"" + files[0] + "\"");
            };
            fileButtons.Controls.Add(open);
            fileButtons.Controls.Add(folder);
            t.Controls.Add(fileButtons);

            AddCopy(t, SwimLang.T("2. Παραλήπτες (email)"), string.Join(", ", package.Recipients.ToArray()), false);
            AddCopy(t, SwimLang.T("3. Τίτλος (θέμα)"), package.Subject, false);
            AddCopy(t, SwimLang.T("4. Μήνυμα"), package.Body, true);

            FlowLayoutPanel end = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 10, 0, 0) };
            SwimButton done = new SwimButton(true) { Text = SwimLang.T("✓ Στάλθηκε"), AutoSize = true, Height = 32, Primary = true };
            done.Click += (s, e) =>
            {
                if (this.sent != null)
                    this.sent();
                Close();
            };
            SwimButton close = new SwimButton(true) { Text = SwimLang.T("Κλείσιμο"), AutoSize = true, Height = 32 };
            close.Click += (s, e) => Close();
            end.Controls.Add(done);
            end.Controls.Add(close);
            t.Controls.Add(end);
            Controls.Add(t);
        }

        private static Label Step(string text)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = SwimTheme.AccentLight, Font = SwimTheme.Ui(9f, FontStyle.Bold), Margin = new Padding(0, 6, 0, 2) };
        }

        private static void AddCopy(TableLayoutPanel t, string title, string value, bool multiline)
        {
            t.Controls.Add(Step(title));
            TableLayoutPanel row = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, Height = multiline ? 150 : 32, Margin = new Padding(0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            TextBox box = new TextBox
            {
                Text = (value ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine),
                ReadOnly = true,
                Multiline = multiline,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                Dock = DockStyle.Fill,
                BackColor = SwimTheme.Input,
                ForeColor = SwimTheme.Text,
                BorderStyle = BorderStyle.FixedSingle
            };
            SwimButton copy = new SwimButton(true) { Text = SwimLang.T("Αντιγραφή"), AutoSize = true, Height = 28, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            copy.Click += (s, e) =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(box.Text))
                        Clipboard.SetText(box.Text);
                    copy.Text = SwimLang.T("✓ Αντιγράφηκε");
                }
                catch (Exception)
                {
                    copy.Text = SwimLang.T("Αντιγραφή");
                }
            };
            row.Controls.Add(box, 0, 0);
            row.Controls.Add(copy, 1, 0);
            t.Controls.Add(row);
        }
    }

    /// <summary>
    /// (2.25.0) One video of a package at a time (they read their screens and draw their graphics on the thread of the window): a package
    /// whose window opens while another makes its video in the background waits for it, as does one sent to the background meanwhile.
    /// On the UI thread.
    /// </summary>
    internal static class SwimPackageQueue
    {
        private static FormSwimPackage running;
        private static readonly List<FormSwimPackage> waiting = new List<FormSwimPackage>();

        /// <summary>The window whose video is being made (null: none).</summary>
        public static FormSwimPackage Running
        {
            get { return running != null && !running.IsDisposed ? running : null; }
        }

        /// <summary>The video of this window can start now (true), else it waits its turn.</summary>
        public static bool Take(FormSwimPackage form)
        {
            if (Running == null || running == form)
            {
                running = form;
                waiting.Remove(form);
                return true;
            }

            if (!waiting.Contains(form))
                waiting.Add(form);
            return false;
        }

        /// <summary>The video of this window ended: the next one starts.</summary>
        public static void Release(FormSwimPackage form)
        {
            waiting.Remove(form);
            if (running != form)
                return;
            running = null;
            StartNext();
        }

        /// <summary>A window that waited does not wait anymore (its package stopped, Kinovea closes).</summary>
        public static void Forget(FormSwimPackage form)
        {
            waiting.Remove(form);
            if (running == form)
            {
                running = null;
                StartNext();
            }
        }

        private static void StartNext()
        {
            while (waiting.Count > 0)
            {
                FormSwimPackage next = waiting[0];
                waiting.RemoveAt(0);
                if (next == null || next.IsDisposed)
                    continue;

                running = next;
                if (next.IsHandleCreated)
                    next.BeginInvoke((Action)next.StartQueued);
                else
                    next.StartQueued();
                return;
            }
        }

        /// <summary>The line of a window whose video waits.</summary>
        public static string WaitingText()
        {
            FormSwimPackage r = Running;
            string title = r != null ? r.QueueTitle : "";
            return string.IsNullOrEmpty(title)
                ? SwimLang.T("⏳ Το βίντεο περιμένει να τελειώσει το βίντεο της αποστολής που φτιάχνεται στο παρασκήνιο.")
                : string.Format(CultureInfo.InvariantCulture, SwimLang.T("⏳ Το βίντεο περιμένει να τελειώσει το βίντεο της αποστολής «{0}» ({1}%)."), title, r.VideoPercent);
        }
    }
}
