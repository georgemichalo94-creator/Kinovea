#region License
/*
Copyright © Joan Charmant 2013.
jcharmant@gmail.com 
 
This file is part of Kinovea.

Kinovea is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License version 2 
as published by the Free Software Foundation.

Kinovea is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with Kinovea. If not, see http://www.gnu.org/licenses/.
*/
#endregion
using System;
using System.ComponentModel;
using System.Globalization;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Kinovea.ScreenManager.Languages;
using Kinovea.Services;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// This is the main implementation of ICaptureScreenView.
    /// This implementation is used in the actual capture screens.
    /// </summary>
    public partial class CaptureScreenView : KinoveaControl
    {
        #region Properties
        public CaptureFolder CaptureFolder
        {
            get 
            {
                if (cbCaptureFolder.SelectedItem == null)
                    return null;

                var cb = (CaptureFolder)cbCaptureFolder.SelectedItem;
                if (cb.Id == Guid.Empty)
                    return null;
                
                return cb; 
            }
        }
        
        public string CurrentFilename
        {
            get { return tbFilename.Text; }
        }

        public bool CapturedFilesPanelForceCollapsed
        {
            get { return capturedFilesPanelForceCollapsed; }
        }

        /// <summary>
        /// Return true if we are manually changing the context in this screen.
        /// Used to avoid disconnecting/reconnecting the camera.
        /// </summary>
        public bool ChangingContext
        {
            get { return changingContext; }
        }

        /// <summary>(Swim 2.27.0) Width over height of the image of the camera (0 before the first image).</summary>
        public double SwimImageAspect
        {
            get { return viewport != null ? viewport.SwimImageAspect : 0; }
        }

        /// <summary>(Swim 2.27.0) The screen is on the wall of cameras (only its image).</summary>
        public bool SwimWallOn
        {
            get { return swimWall; }
        }
        #endregion

        #region Events
        public event EventHandler<EventArgs<HotkeyCommand>> DualCommandReceived;

        /// <summary>(Swim 2.27.0) The image asks to be alone on the wall of cameras (or for all the cameras back).</summary>
        public event EventHandler SwimSoloAsked;

        /// <summary>(Swim 2.27.0) The shape of the image changed (the wall places the screen again).</summary>
        public event EventHandler SwimAspectChanged;
        #endregion

        #region Members
        private CaptureScreen presenter;
        // (Swim 2.20.0) The live image of a camera that records on its own card (GoPro).
        private Button btnLivePreview;
        private Label lblRecordsOnCamera;
        private bool? livePreviewOn;
        private readonly List<Button> presetButtons = new List<Button>();
        private Button btnTakeDetails;
        private bool takesHooked;

        // (Swim 2.55.0) A camera that records on its own card (a GoPro): the screen in the dark colors of the program.
        private bool swimChrome;
        // (Swim 2.22.0) A continuous recording: «⏭ Επόμενος», «↶», and «🏁 Ολοκλήρωση συνεδρίας».
        private Button btnNextAthlete;
        private Button btnUndoAthlete;
        private Button btnEndSession;
        private Button btnSignal;
        private Timer flashTimer;
        // The buttons of the second line shown or not (the Visible of a control says false while its screen is not shown yet).
        private readonly Dictionary<Button, bool> goproShown = new Dictionary<Button, bool>();
        private CapturedFilesView capturedFilesView;
        private bool capturedFilesPanelForceCollapsed = false;
        private bool recording;
        private bool grabbing;
        private bool armed = true;
        private bool delayedDisplay = true;
        private bool delayUpdating;
        private bool contextEnabled = true;
        private bool changingContext;
        private Func<bool, string> buildRecordingPath;
        private string memoContext = "";

        // (Swim 2.27.0) The wall of cameras: only the image of the camera, the rows of the screen hidden (the list of the recorded
        // videos comes back as it was when the wall ends).
        private Viewport viewport;
        private bool swimWall;
        private bool swimCapturedShown;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        #endregion

        public CaptureScreenView(CaptureScreen presenter)
        {
            InitializeComponent();

            pnlContext.Left = 0;
            pnlContext.Width = pnlTitle.Width;
            pnlContext.Height = pnlTitle.Bottom - pnlContext.Top;
            pnlContext.Padding = new Padding(2, 2, 2, 2);

            contextEnabled = PreferencesManager.CapturePreferences.ContextEnabled;
            UpdateContextBar();
            
            lblCameraTitle.Text = "";
            this.presenter = presenter;
            ToggleCapturedVideosPanel();
            sldrDelay.ValueChanged += SldrDelay_ValueChanged;
            
            nudDelay.Minimum = 0;
            nudDelay.Maximum = 100;
            NudHelper.FixNudScroll(nudDelay);

            nudDuration.Minimum = 0;
            nudDuration.Maximum = 300;
            NudHelper.FixNudScroll(nudDuration);

            tbFilename.Text = PreferencesManager.CapturePreferences.CapturePathConfiguration.DefaultFileName;

            this.Hotkeys = HotkeySettingsManager.LoadHotkeys("CaptureScreen");
        }

        #region Public methods
        public void SetBuildRecordingPathDelegate(Func<bool, string> buildRecordingPath)
        {
            this.buildRecordingPath = buildRecordingPath;
        }

        public void DisplayAsActiveScreen(bool active)
        {
        }
        
        public void FullScreen(bool fullScreen)
        {
        }
        
        public void RefreshUICulture()
        {
            capturedFilesView.RefreshUICulture();
            ReloadTooltipsCulture();

            contextEnabled = PreferencesManager.CapturePreferences.ContextEnabled;
            UpdateContextBar();
            UpdateCaptureFolder();
        }
        
        public void AddImageDrawing(string filename, bool svg)
        {
        }
        
        public void AddImageDrawing(Bitmap bmp)
        {
        }
        
        public void BeforeClose()
        {
        }

        public void SetViewport(Viewport viewport)
        {
            this.viewport = viewport;
            pnlViewport.Controls.Add(viewport);
            viewport.Dock = DockStyle.Fill;

            // (Swim 2.27.0) The wall of cameras.
            viewport.SwimWallSource = () => presenter != null ? presenter.SwimWallState() : null;
            viewport.SwimSoloAsked += (s, e) => SwimSoloAsked?.Invoke(this, EventArgs.Empty);
            viewport.SwimAspectChanged += (s, e) => SwimAspectChanged?.Invoke(this, EventArgs.Empty);
            viewport.SwimButtonClicked += Viewport_SwimButtonClicked;

            // (Swim 2.29.0) The line dragged onto its mark in the pool, the two marks of the pole for the scale of the image.
            viewport.SwimLineMoved += line =>
            {
                if (presenter != null)
                    presenter.SwimLineMoved(line);
            };
            viewport.SwimPoleMeasured += (a, b, width) =>
            {
                if (presenter != null)
                    presenter.SwimPoleMeasured(a, b, width);
            };
        }

        /// <summary>(Swim 2.29.0) The two marks of a pole are clicked next on the image of the camera (its scale).</summary>
        public void SwimMeasurePole()
        {
            if (viewport != null)
                viewport.SwimMeasurePole();
        }

        /// <summary>
        /// (Swim 2.27.0) The wall of cameras on or off: only the image of the camera (its number, its name and its state over it), or
        /// the screen with all its rows again.
        /// </summary>
        public void SwimWall(bool on)
        {
            if (viewport != null)
                viewport.SwimWall(on);

            if (on == swimWall)
                return;

            SuspendLayout();
            if (on)
            {
                swimCapturedShown = pnlCapturedVideos.Visible;
                swimWall = true;
                pnlTitle.Visible = false;
                pnlDrawingToolsBar.Visible = false;
                pnlCapturedVideos.Visible = false;
                pnlControls.Visible = false;
                pnlViewport.Dock = DockStyle.Fill;
            }
            else
            {
                swimWall = false;
                pnlViewport.Dock = DockStyle.None;
                pnlViewport.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                pnlViewport.Left = 0;
                pnlViewport.Width = ClientSize.Width;
                pnlTitle.Visible = true;
                pnlControls.Visible = true;
                pnlDrawingToolsBar.Visible = true;
                pnlCapturedVideos.Visible = swimCapturedShown;
            }

            ResumeLayout(true);
            if (!on)
                AfterCapturedVideosChange();
        }

        /// <summary>(Swim 2.27.0) The capture folder chosen for all the cameras in the common row.</summary>
        public void SwimSetCaptureFolder(Guid id)
        {
            SelectCaptureFolder(id);
        }

        /// <summary>(Swim 2.27.0) The pattern of the file names (the common row makes the names of the cameras that share a folder different).</summary>
        public void SwimSetFilename(string pattern)
        {
            tbFilename.Text = pattern ?? "";
        }

        /// <summary>(Swim 2.27.0) The screen is alone on the wall (the button over its image then puts all the cameras back).</summary>
        public void SwimWallSolo(bool solo)
        {
            if (viewport != null)
                viewport.SwimWallSolo(solo);
        }

        private void Viewport_SwimButtonClicked(int button)
        {
            if (presenter == null)
                return;

            switch (button)
            {
                case SwimCaptureWall.ButtonSolo:
                    SwimSoloAsked?.Invoke(this, EventArgs.Empty);
                    break;
                case SwimCaptureWall.ButtonSnapshot:
                    presenter.View_SnapshotAsked();
                    break;
                case SwimCaptureWall.ButtonConfigure:
                    if (!recording)
                        presenter.View_Configure();
                    break;
            }
        }
        public void SetCapturedFilesView(CapturedFilesView capturedFilesView)
        {
            this.capturedFilesView = capturedFilesView;
            pnlCapturedVideos.Controls.Add(capturedFilesView);
            capturedFilesView.Dock = DockStyle.Fill;
        }
        public void SetToolbarView(Control toolbar)
        {
            pnlDrawingToolsBar.Controls.Add(toolbar);
        }

        public void UpdateTitle(string title, Bitmap icon)
        {
            btnIcon.BackgroundImage = icon;
            lblCameraTitle.Text = title;
            infobarCapture.Left = lblCameraTitle.Right + 5;
        }
        
        public void UpdateInfo(string signal, string bandwidth, string load, string drops)
        {
            infobarCapture.Visible = true;
            infobarCapture.UpdateValues(signal, bandwidth, load, drops);
        }

        /// <summary>
        /// Initialize or re-initialize the context bar.
        /// By this point the contextEnabled MUST have been set correctly, 
        /// this will not re-read it from preferences.
        /// </summary>
        public void UpdateContextBar()
        {
            if (changingContext)
                return;

            log.DebugFormat("UpdateContextBar: contextEnabled={0}, HasVariables={1}", contextEnabled, VariablesRepository.HasVariables);

            pnlContext.Controls.Clear();
            pnlContext.Controls.Add(btnContextInfo);
            toolTips.SetToolTip(btnContextToggle, contextEnabled ?
                Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_DisableCaptureContext :
                Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_EnableCaptureContext);

            btnContextToggle.Visible = VariablesRepository.HasVariables;

            if (contextEnabled && VariablesRepository.HasVariables)
            {
                pnlTitle.Height = 57;

                for (int i = 0; i < VariablesRepository.VariableTables.Count; i++)
                {
                    var tablePair = VariablesRepository.VariableTables.ElementAt(i);

                    var cb = new ComboBox();
                    cb.DropDownStyle = ComboBoxStyle.DropDownList;
                    cb.FormattingEnabled = true;
                    cb.Size = new Size(146, 21);
                    cb.TabIndex = 0;
                    cb.Items.Clear();
                    cb.Margin = new Padding(10, 2, 0, 2);

                    // A table may have multiple variables (columns) but only the 
                    // first one is used for context selection.
                    // The header row becomes the tooltip.
                    foreach (var variable in tablePair.Value.Keys)
                    {
                        cb.Items.Add(variable);

                        if (variable == tablePair.Value.CurrentKey)
                            cb.SelectedItem = variable;
                    }

                    // Only assign the event handler after setting the initial value,
                    // to avoid triggering the preferences save (and signal to other instances) during initialization.
                    cb.SelectedIndexChanged += (s, e) =>
                    {
                        if (cb.SelectedItem != null)
                        {
                            // Guard this with a flag as it will trigger a global "preferences updated" event,
                            // that we'll want to ignore in certain places.
                            changingContext = true;
                            tablePair.Value.CurrentKey = cb.SelectedItem.ToString();
                            VariablesRepository.SaveContext(UpdateCaptureFolder);
                            AfterContextUpdate();
                            changingContext = false;
                        }
                    };

                    toolTips.SetToolTip(cb, tablePair.Key.ToString());

                    pnlContext.Controls.Add(cb);
                }
            }
            else
            {
                pnlTitle.Height = 24;
            }

            AfterContextUpdate();

            FitViewport();
        }

        /// <summary>
        /// If the context string changed we may need to reload the default annotations.
        /// </summary>
        private void AfterContextUpdate()
        {
            if (presenter == null)
                return;

            string newContext = VariablesRepository.GetContextString();
            if (newContext != memoContext)
            {
                string defaultCaptureKVA = PreferencesManager.CapturePreferences.CaptureKVA;
                if (DynamicPathResolver.IsDynamicPath(defaultCaptureKVA))
                {
                    presenter.ReloadDefaultAnnotations(false, true);
                }
            }

            memoContext = newContext;
        }

        public void UpdateLoadStatus(float load)
        {
            if (load < 85)
                infobarCapture.UpdateLoadStatus(LoadStatus.OK);
            else if (load < 100)
                infobarCapture.UpdateLoadStatus(LoadStatus.Warning);
            else
                infobarCapture.UpdateLoadStatus(LoadStatus.Critical);
        }
        
        public void UpdateGrabbingStatus(bool grabbing)
        {
            this.grabbing = grabbing;

            if (grabbing)
            {
                btnGrab.Image = Properties.Capture.pause_16;
                toolTips.SetToolTip(btnGrab, ScreenManagerLang.ToolTip_PauseCamera);
                btnDelayedDisplay.Enabled = true;
            }
            else
            {
                btnGrab.Image = Properties.Capture.circled_play_16;
                toolTips.SetToolTip(btnGrab, ScreenManagerLang.ToolTip_StartCamera);
                btnDelayedDisplay.Enabled = false;
            }
        }

        public void UpdateDelayedDisplay(bool delayedDisplay)
        {
            this.delayedDisplay = delayedDisplay;

            // Only show as "delayed" if there is actual delay set.
            bool hasDelay = (sldrDelay.Value > sldrDelay.Minimum);
            if (this.delayedDisplay && hasDelay)
            {
                btnDelayedDisplay.Image = Properties.Capture.live_photos_16;
                toolTips.SetToolTip(btnDelayedDisplay, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_ViewIsDelayed);
            }
            else
            {
                btnDelayedDisplay.Image = Properties.Capture.live_orange;
                toolTips.SetToolTip(btnDelayedDisplay, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_ViewIsLive);
            }
        }

        public void UpdateArmedStatus(bool armed)
        {
            this.armed = armed;

            if (armed)
            {
                btnArm.Image = Properties.Capture.quick_mode_on_green_16;
                toolTips.SetToolTip(btnArm, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_TheCaptureTriggerIsArmed);
            }
            else
            {
                btnArm.Image = Properties.Capture.quick_mode_off_16;
                toolTips.SetToolTip(btnArm, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_TheCaptureTriggerIsDisarmed);
            }
        }

        /// <summary>
        /// (Swim 2.20.0) A camera that records on its own card (GoPro): no delay, duration, capture folder or file name (nothing is
        /// written on the computer); a line that says so and, for a camera with a live image, its button.
        /// </summary>
        public void SetRecordsOnCamera(bool onCamera, bool livePreview)
        {
            SetRecordsOnCamera(onCamera, livePreview, null);
        }

        /// <summary>
        /// (Swim 2.20.0) The same, with the buttons of the sets of settings of the camera (GoPro: race, technique analysis) on the
        /// second line: a click puts the set in all the cameras of the screens, a right click only in this one.
        /// </summary>
        public void SetRecordsOnCamera(bool onCamera, bool livePreview, IList<Kinovea.Camera.CameraPreset> presets)
        {
            SetRecordsOnCamera(onCamera, livePreview, presets, false);
        }

        /// <summary>
        /// (Swim 2.21.0) The same, with the buttons of the recordings of a camera that gives its files (a GoPro): «📝» the details of the
        /// next recordings (it shows the athlete or the event), «📥» their videos to the folder (from the cards or by Wi-Fi).
        /// </summary>
        public void SetRecordsOnCamera(bool onCamera, bool livePreview, IList<Kinovea.Camera.CameraPreset> presets, bool media)
        {
            foreach (Control c in new Control[] { btnDelay, nudDelay, sldrDelay, btnDuration, nudDuration, cbCaptureFolder, btnCaptureFolders, tbFilename })
                c.Visible = !onCamera;

            if (onCamera)
                ApplySwimChrome();

            if (onCamera && btnLivePreview == null)
            {
                btnLivePreview = new Button
                {
                    Location = new Point(223, 11),
                    Size = new Size(190, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.White,
                    Cursor = Cursors.Hand,
                    TextAlign = ContentAlignment.MiddleCenter
                };
                btnLivePreview.FlatAppearance.BorderColor = Color.Silver;
                DarkButton(btnLivePreview);
                btnLivePreview.Click += (s, e) => presenter.View_ToggleLivePreview();

                lblRecordsOnCamera = new Label
                {
                    AutoSize = true,
                    Location = new Point(8, 64),
                    ForeColor = swimChrome ? SwimTheme.Dim : Color.DimGray
                };

                pnlControls.Controls.Add(btnLivePreview);
                pnlControls.Controls.Add(lblRecordsOnCamera);
            }

            if (btnLivePreview != null)
            {
                btnLivePreview.Visible = onCamera && livePreview;
                lblRecordsOnCamera.Text = SwimLang.T("Εγγραφή στην κάρτα της κάμερας: τίποτα δεν γράφεται στον υπολογιστή.");
                livePreviewOn = null;
                UpdateLivePreview(false);
            }

            SetPresetButtons(onCamera ? presets : null, onCamera && media);
            if (lblRecordsOnCamera != null)
                lblRecordsOnCamera.Visible = onCamera && presetButtons.Count == 0;
        }

        /// <summary>The buttons of the sets of settings (none when the camera has no sets), then the ones of the recordings.</summary>
        private void SetPresetButtons(IList<Kinovea.Camera.CameraPreset> presets, bool media)
        {
            foreach (Button b in presetButtons)
            {
                pnlControls.Controls.Remove(b);
                b.Dispose();
            }

            presetButtons.Clear();
            btnTakeDetails = null;
            btnNextAthlete = null;
            btnUndoAthlete = null;
            btnEndSession = null;
            btnSignal = null;
            goproShown.Clear();
            if (!takesHooked)
            {
                takesHooked = true;
                SwimGoProTakes.Changed += SwimGoProTakes_Changed;
                pnlControls.Resize += (s, e) => FitTakeDetails();
                Disposed += (s, e) => SwimGoProTakes.Changed -= SwimGoProTakes_Changed;
            }

            int x = 8;
            if (presets == null)
                presets = new List<Kinovea.Camera.CameraPreset>();

            foreach (Kinovea.Camera.CameraPreset preset in presets)
            {
                string id = preset.Id;
                Button button = new Button
                {
                    Location = new Point(x, 58),
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Height = 28,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.White,
                    Cursor = Cursors.Hand,
                    Text = "⚙ " + preset.ShortName,
                    Padding = new Padding(4, 0, 4, 0)
                };
                button.FlatAppearance.BorderColor = Color.Silver;
                DarkButton(button);
                button.Click += (s, e) => presenter.View_ApplyCameraPreset(id, true);
                button.MouseUp += (s, e) =>
                {
                    if (e.Button != MouseButtons.Right)
                        return;

                    ContextMenuStrip menu = new ContextMenuStrip();
                    menu.Items.Add(new ToolStripMenuItem(SwimLang.T("Μόνο σε αυτή την κάμερα"), null, (s2, e2) => presenter.View_ApplyCameraPreset(id, false)));
                    menu.Closed += (s2, e2) => BeginInvoke((Action)(() => menu.Dispose()));
                    menu.Show(button, e.Location);
                };

                toolTips.SetToolTip(button, string.Format(SwimLang.T("{0} σε όλες τις GoPro των οθονών: {1}.\nΤο βλέπεις στην οθόνη κάθε κάμερας. Δεξί κλικ: μόνο σε αυτή την κάμερα."),
                    preset.Name, preset.Description));

                pnlControls.Controls.Add(button);
                presetButtons.Add(button);
                x += button.PreferredSize.Width + 6;
            }

            if (!media)
                return;

            // (2.21.0) The videos of the recordings, then the details of the next recordings (the athlete or the event, on the button:
            // the last one, as wide as the screen leaves it, so that no button goes out of a narrow screen).
            Button btnTakes = SmallButton(x, SwimLang.T("📥 Βίντεο"));
            btnTakes.Click += (s, e) => presenter.View_ShowTakes();
            toolTips.SetToolTip(btnTakes, SwimLang.T("Οι εγγραφές των GoPro και τα βίντεό τους: από τις κάρτες (card reader) ή με το Wi-Fi της κάμερας στον φάκελο, με τα ονόματα των αθλητών."));
            x += btnTakes.PreferredSize.Width + 6;

            // (2.22.0) A continuous recording: the end of the session (with an order of athletes), the next athlete and its undo (while it records).
            btnEndSession = SmallButton(x, SwimLang.T("🏁 Τέλος"));
            btnEndSession.Click += (s, e) => presenter.View_EndSession();
            toolTips.SetToolTip(btnEndSession, SwimLang.T("🏁 Ολοκλήρωση συνεδρίας: η σειρά των αθλητών αδειάζει και ανοίγει το «📥 Βίντεο» για τις κάρτες (κοπή των συνεχόμενων βίντεο για κάθε αθλητή)."));
            ShowGoProButton(btnEndSession, false);

            btnNextAthlete = SmallButton(x, SwimLang.T("⏭ Επόμενος"));
            btnNextAthlete.Font = new Font(btnNextAthlete.Font.FontFamily, 10f, FontStyle.Bold);
            btnNextAthlete.BackColor = swimChrome ? SwimTheme.AccentDark : Color.FromArgb(222, 240, 255);
            btnNextAthlete.FlatAppearance.BorderColor = swimChrome ? SwimTheme.Accent : Color.FromArgb(0, 120, 215);
            btnNextAthlete.Click += (s, e) => NextAthleteClicked();
            toolTips.SetToolTip(btnNextAthlete, SwimLang.T("Στο τέλος της προσπάθειας του αθλητή: τελειώνει το κομμάτι του, αρχίζει του επόμενου της σειράς (και το «επόμενο» ενός presenter)."));
            ShowGoProButton(btnNextAthlete, false);

            btnSignal = SmallButton(x, SwimLang.T("📣 Σήμα"));
            btnSignal.Click += (s, e) => Flash(btnSignal, presenter != null && presenter.View_StartSignal());
            toolTips.SetToolTip(btnSignal, SwimLang.T("Σήμα εκκίνησης: «Take your marks» και μετά από 1 s η κόρνα. Η κόρνα ακούγεται σε όλες τις κάμερες: τις συγχρονίζει από τον ήχο και δίνει τη στιγμή της εκκίνησης. Με ηχείο δίπλα στο νερό ακούγεται και στις κάμερες μέσα στο νερό."));

            btnUndoAthlete = SmallButton(x, "↶");
            btnUndoAthlete.Click += (s, e) => UndoAthleteClicked();
            toolTips.SetToolTip(btnUndoAthlete, SwimLang.T("Αναίρεση του τελευταίου «⏭ Επόμενος»."));
            ShowGoProButton(btnUndoAthlete, false);

            btnTakeDetails = SmallButton(x, "📝");
            btnTakeDetails.AutoSize = false;
            btnTakeDetails.AutoEllipsis = true;
            btnTakeDetails.TextAlign = ContentAlignment.MiddleLeft;
            btnTakeDetails.Size = new Size(120, 28);
            btnTakeDetails.Click += (s, e) => presenter.View_EditTakeDetails();
            UpdateTakeDetails();
        }

        /// <summary>(Swim 2.22.0) The buttons of the second line one after the other (the visible ones), the details last.</summary>
        private void LayoutGoProRow()
        {
            Button details = btnTakeDetails;
            if (details == null || details.IsDisposed)
                return;

            int x = 8;
            foreach (Button b in presetButtons)
            {
                bool shown;
                if (b == details || (goproShown.TryGetValue(b, out shown) && !shown))
                    continue;

                b.Left = x;
                x += (b.AutoSize ? b.PreferredSize.Width : b.Width) + 6;
            }

            details.Left = x;
            FitTakeDetails();
        }

        private void ShowGoProButton(Button b, bool show)
        {
            if (b == null)
                return;

            b.Visible = show;
            goproShown[b] = show;
        }

        private void NextAthleteClicked()
        {
            if (presenter == null || btnNextAthlete == null)
                return;

            // (2.55.0) While a continuous recording goes on: the next part; else the next athlete of an order one at a time.
            string message;
            SwimTake open;
            int parts;
            SwimTake current = recording ? SwimGoProTakes.Continuous(out open, out parts) : null;
            bool ok = current != null ? presenter.View_NextAthlete(out message) : presenter.View_NextInOrder(out message);
            Flash(btnNextAthlete, ok);
            toolTips.SetToolTip(btnNextAthlete, message);
        }

        private void UndoAthleteClicked()
        {
            if (presenter == null || btnUndoAthlete == null)
                return;

            string message;
            bool ok = presenter.View_UndoNextAthlete(out message);
            Flash(btnUndoAthlete, ok);
            toolTips.SetToolTip(btnUndoAthlete, message);
        }

        /// <summary>A press taken (green) or not (orange: the same press, nothing to undo), for half a second.</summary>
        private void Flash(Button button, bool ok)
        {
            if (button == null || button.IsDisposed)
                return;

            Color normal = button == btnNextAthlete ? (swimChrome ? SwimTheme.AccentDark : Color.FromArgb(222, 240, 255)) : (swimChrome ? SwimTheme.Raised : Color.White);
            button.BackColor = swimChrome ? (ok ? Color.FromArgb(18, 92, 64) : SwimTheme.AmberDark) : (ok ? Color.FromArgb(170, 230, 180) : Color.FromArgb(255, 205, 150));
            if (flashTimer == null)
            {
                flashTimer = new Timer { Interval = 600 };
                Disposed += (s, e) => flashTimer.Dispose();
            }

            flashTimer.Stop();
            flashTimer.Tick -= FlashTimer_Tick;
            flashTimer.Tick += FlashTimer_Tick;
            flashTimer.Tag = new object[] { button, normal };
            flashTimer.Start();
        }

        private void FlashTimer_Tick(object sender, EventArgs e)
        {
            flashTimer.Stop();
            object[] state = flashTimer.Tag as object[];
            Button button = state != null ? state[0] as Button : null;
            if (button != null && !button.IsDisposed)
                button.BackColor = (Color)state[1];
        }

        /// <summary>The button of the details as wide as its text, within the screen.</summary>
        private void FitTakeDetails()
        {
            Button button = btnTakeDetails;
            if (button == null || button.IsDisposed)
                return;

            int wanted = TextRenderer.MeasureText(button.Text, button.Font).Width + 24;
            int room = pnlControls.ClientSize.Width - button.Left - 8;
            button.Width = Math.Max(56, Math.Min(wanted, room));
        }

        /// <summary>
        /// (Swim 2.55.0) A camera that records on its own card (a GoPro): its screen in the dark colors of the program (the bar of its
        /// title, its buttons, the place of its image); its sets of settings and recordings in dark buttons.
        /// </summary>
        private void ApplySwimChrome()
        {
            if (swimChrome)
                return;

            swimChrome = true;
            BackColor = SwimTheme.Back;
            pnlTitle.BackColor = SwimTheme.Surface;
            pnlTitle.ForeColor = SwimTheme.Text;
            lblCameraTitle.ForeColor = SwimTheme.Text;
            pnlControls.BackColor = SwimTheme.Surface;
            pnlControls.ForeColor = SwimTheme.Text;
            pnlCaptureDock.BackgroundImage = null;
            pnlCaptureDock.BackColor = SwimTheme.Raised;
            pnlViewport.BackColor = SwimTheme.Back;
            pnlCapturedVideos.BackColor = SwimTheme.Back;
            foreach (Button b in new[] { btnRecord, btnSnapshot, btnGrab, btnSettings, btnArm, btnDelayedDisplay, btnContextToggle, btnContextInfo })
            {
                if (b == null)
                    continue;

                b.FlatAppearance.MouseOverBackColor = SwimTheme.RaisedHover;
                b.FlatAppearance.MouseDownBackColor = SwimTheme.Pressed;
            }

            if (btnLivePreview != null)
                DarkButton(btnLivePreview);

            if (lblRecordsOnCamera != null)
                lblRecordsOnCamera.ForeColor = SwimTheme.Dim;

            SwimTheme.Apply(pnlControls);

            // The place of the screens around this one too (its borders and the gap between two screens), now and when it moves.
            DarkenContainers();
            ParentChanged += (s, e) => DarkenContainers();
        }

        /// <summary>
        /// (Swim 2.55.0) The panels that hold the screens of the cameras in the dark of the program, up to the place of all the screens
        /// (not further: the rest of the window keeps its colors).
        /// </summary>
        private void DarkenContainers()
        {
            Control p = Parent;
            while (p != null && !(p is Form))
            {
                if (p is Panel || p is SplitContainer || p is UserControl)
                    p.BackColor = SwimTheme.Back;

                if (p.GetType().Name == "ScreenManagerUserInterface")
                    break;

                p = p.Parent;
            }
        }

        /// <summary>(Swim 2.55.0) A flat button of the second line in the dark colors (with the screen of a GoPro).</summary>
        private void DarkButton(Button button)
        {
            if (!swimChrome || button == null)
                return;

            button.BackColor = SwimTheme.Raised;
            button.ForeColor = SwimTheme.Text;
            button.FlatAppearance.BorderColor = SwimTheme.Border;
            button.FlatAppearance.MouseOverBackColor = SwimTheme.RaisedHover;
            button.FlatAppearance.MouseDownBackColor = SwimTheme.Pressed;
        }

        private Button SmallButton(int x, string text)
        {
            Button button = new Button
            {
                Location = new Point(x, 58),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                Cursor = Cursors.Hand,
                Text = text,
                Padding = new Padding(4, 0, 4, 0)
            };
            button.FlatAppearance.BorderColor = Color.Silver;
            DarkButton(button);
            pnlControls.Controls.Add(button);
            presetButtons.Add(button);
            return button;
        }

        private void SwimGoProTakes_Changed(object sender, EventArgs e)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated)
                    return;

                if (InvokeRequired)
                    BeginInvoke((Action)UpdateTakeDetails);
                else
                    UpdateTakeDetails();
            }
            catch (Exception)
            {
                // The screen is closing.
            }
        }

        /// <summary>The button of the details says who the next recordings are of.</summary>
        private void UpdateTakeDetails()
        {
            Button button = btnTakeDetails;
            if (button == null || button.IsDisposed)
                return;

            SwimTakeDetails next = SwimGoProTakes.Next;
            string alias = presenter != null ? presenter.CameraAlias : "";

            // (2.22.0) A continuous recording of this camera: the athlete in the water, «⏭ Επόμενος» and «↶» instead of the settings.
            SwimTake open = null;
            int parts = 0;
            SwimTake current = recording ? SwimGoProTakes.Continuous(out open, out parts) : null;
            bool continuous = current != null && current.Cameras.Any(c => c.Alias == alias);
            foreach (Button b in presetButtons)
            {
                if (b != button && b != btnNextAthlete && b != btnUndoAthlete && b != btnEndSession)
                    ShowGoProButton(b, !continuous);
            }

            // (2.55.0) An order of athletes one at a time: «⏭ Επόμενος αθλητής» between the recordings.
            bool order = !continuous && !recording && next.HasOrder;
            ShowGoProButton(btnNextAthlete, continuous || order);
            if (btnNextAthlete != null && !btnNextAthlete.IsDisposed)
            {
                btnNextAthlete.Text = continuous ? SwimLang.T("⏭ Επόμενος") : SwimLang.T("⏭ Επόμενος αθλητής");
                if (order)
                {
                    int place = Math.Max(0, Math.Min(next.Queue.Count - 1, next.Current));
                    toolTips.SetToolTip(btnNextAthlete, place + 1 < next.Queue.Count ?
                        string.Format(CultureInfo.InvariantCulture, SwimLang.T("Οι επόμενες εγγραφές του επόμενου της σειράς: {0} ({1}/{2})."), next.Queue[place + 1].Athlete, place + 2, next.Queue.Count) :
                        SwimLang.T("Τέλος της σειράς: αυτός είναι ο τελευταίος αθλητής."));
                }
                else
                {
                    toolTips.SetToolTip(btnNextAthlete, SwimLang.T("Στο τέλος της προσπάθειας του αθλητή: τελειώνει το κομμάτι του, αρχίζει του επόμενου της σειράς (και το «επόμενο» ενός presenter)."));
                }
            }

            ShowGoProButton(btnSignal, true);
            ShowGoProButton(btnUndoAthlete, continuous && current.Marks != null && current.Marks.Count > 0);
            ShowGoProButton(btnEndSession, !continuous && next.IsContinuous);

            if (continuous)
            {
                int total = current.Details.Queue.Count;
                string who = open != null ? open.Details.SwimmerName : "";
                string summary = open != null ?
                    string.Format(CultureInfo.InvariantCulture, "🏊 {0}/{1} · {2}", open.Index, total, who.Length > 0 ? who : SwimLang.T("χωρίς όνομα")) :
                    string.Format(CultureInfo.InvariantCulture, SwimLang.T("✓ {0}/{1} · τέλος της σειράς"), Math.Min(parts, total), total);
                button.Text = summary.Length > 40 ? summary.Substring(0, 39) + "…" : summary;
                toolTips.SetToolTip(button, SwimLang.T("Συνεχόμενη εγγραφή: ο αθλητής στο νερό τώρα. «⏭ Επόμενος» στο τέλος της προσπάθειάς του.") + "\n" + summary);
            }
            else
            {
                string summary = next.Summary;

                // (2.55.0) The attempt of the athlete that the next recording is (the recordings of the day of the same athlete).
                if (!next.IsRace && !next.IsContinuous && next.SwimmerName.Length > 0)
                    summary += string.Format(CultureInfo.InvariantCulture, SwimLang.T(" · {0}η"), SwimGoProTakes.AttemptsBefore(next.SwimmerName, DateTime.Today, DateTime.MaxValue) + 1);

                string shown = summary.Length > 44 ? summary.Substring(0, 43) + "…" : summary;
                button.Text = "📝 " + shown;
                SwimTakeDetails sample = next.IsContinuous ? next.ForAthlete(next.Queue[0]) : next;
                string root = SwimGoProTakes.Root;
                string path = root.Length > 0 ?
                    SwimGoProTakes.TargetPath(root, new SwimTake { Start = DateTime.Now, Details = sample }, alias, 1) :
                    SwimLang.T("(διάλεξε τον φάκελο των βίντεο)");
                toolTips.SetToolTip(button, SwimLang.T("Τα στοιχεία των επόμενων εγγραφών (αθλητής, στροφή ή εκκίνηση, αγώνας): δίνουν τον φάκελο και το όνομα των βίντεο.") +
                    "\n" + summary + "\n" + path);
            }

            LayoutGoProRow();
        }

        /// <summary>(Swim 2.20.0) The text of the button of the live image (only when it changes).</summary>
        public void UpdateLivePreview(bool on)
        {
            if (btnLivePreview == null || livePreviewOn == on)
                return;

            livePreviewOn = on;
            btnLivePreview.Text = on ? SwimLang.T("👁 Κλείσιμο εικόνας") : SwimLang.T("👁 Ζωντανή εικόνα (Wi-Fi)");
            toolTips.SetToolTip(btnLivePreview, SwimLang.T("Η εικόνα της κάμερας από το Wi-Fi της, μία κάμερα τη φορά (περίπου 0,3 s πίσω). Ο υπολογιστής μπαίνει στο Wi-Fi της κάμερας όσο είναι ανοιχτή· κλείνει μόνη της σε 3 λεπτά."));
        }

        public void UpdateRecordingStatus(bool recording)
        {
            this.recording = recording;

            if(recording)
            {
                btnRecord.Image = Properties.Capture.record_stop;
                toolTips.SetToolTip(btnRecord, ScreenManagerLang.ToolTip_StopRecording);
            }
            else
            {
                btnRecord.Image = Properties.Capture.circle_16;
                toolTips.SetToolTip(btnRecord, ScreenManagerLang.ToolTip_StartRecording);
            }
            
            btnSettings.Enabled = !recording;

            btnCaptureFolders.Enabled = !recording;
            cbCaptureFolder.Enabled = !recording;
            tbFilename.Enabled = !recording;

            // (Swim 2.22.0) «⏭ Επόμενος» while a continuous recording goes on.
            if (btnTakeDetails != null)
                UpdateTakeDetails();
        }
        public void UpdateDelayMax(double delaySeconds, int delayFrames)
        {
            if (delayFrames <= 0)
            {
                sldrDelay.Enabled = false;
                nudDelay.Enabled = false;
                return;
            }

            sldrDelay.Enabled = true;
            nudDelay.Enabled = true;

            sldrDelay.Maximum = (double)delayFrames;
            nudDelay.Minimum = 0;
            nudDelay.Maximum = (decimal)delaySeconds;

            // Force back the current user value.
            // This ensures the coherence of the delay in seconds and in frames after a change in camera framerate.
            NudDelay_ValueChanged(nudDelay, EventArgs.Empty);
            UpdateDelayedDisplay(delayedDisplay);
        }

        /// <summary>
        /// Configure the state of the UI based on the passed screen descriptor.
        /// </summary>
        public void ConfigureScreen(ScreenDescriptorCapture sdc)
        {
            // Delay
            float epsilon = 0.001f;
            float delaySeconds = Math.Min(Math.Max(sdc.Delay, (float)nudDelay.Minimum), (float)nudDelay.Maximum - epsilon);
            nudDelay.Value = (decimal)delaySeconds;
            UpdateDelayedDisplay(delayedDisplay);

            // Max recording duration.
            float maxDuration = Math.Min(Math.Max(sdc.MaxDuration, (float)nudDuration.Minimum), (float)nudDuration.Maximum);
            nudDuration.Value = (decimal)maxDuration;

            SelectCaptureFolder(sdc.CaptureFolder);

            tbFilename.Text = sdc.FileName; 

            capturedFilesPanelForceCollapsed = sdc.CapturedFilesPanelForceCollapsed;
        }

        public void UpdateNextVideoFilename(string filename)
        {
            tbFilename.Text = filename;
            tbFilename.Enabled = true;
        }
        
        public void ShowThumbnails()
        {
            // (Swim 2.27.0) On the wall of cameras the list of the recorded videos shows when the wall ends.
            if (swimWall)
            {
                if (!capturedFilesPanelForceCollapsed)
                    swimCapturedShown = true;

                return;
            }

            if(!pnlCapturedVideos.Visible && !capturedFilesPanelForceCollapsed)
                ToggleCapturedVideosPanel();
        }
        
        /// <summary>
        /// Disposes resources used by the control.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (components != null)
                    components.Dispose();

                capturedFilesView.Dispose();
            }

            base.Dispose(disposing);
        }
        #endregion

        #region Event handlers
        private void btnContextToggle_Click(object sender, EventArgs e)
        {
            contextEnabled = !contextEnabled;

            // Update the UI. We do need to go through the whole UpdateContextBar, 
            // because if we started disabled we haven't build the combos yet.
            // Do it immediately before sending the global message to avoid having
            // the other instances be updated before the local one.
            UpdateContextBar();

            changingContext = true;
            VariablesRepository.SaveContextEnabled(contextEnabled, UpdateCaptureFolder);
            changingContext = false;
        }
        private void BtnCapturedVideosFold_Click(object sender, EventArgs e)
        {
            // If we are currently visible, we are going to force collapse it.
            // If we are not visible we are going to force expand it.
            capturedFilesPanelForceCollapsed = pnlCapturedVideos.Visible;
            
            ToggleCapturedVideosPanel();
        }
        private void BtnClose_Click(object sender, EventArgs e)
        {
            presenter.View_Close();
        }
        private void SldrDelay_ValueChanged(object sender, EventArgs e)
        {
            if (!delayUpdating && nudDelay.Maximum != 0)
            {
                // recalculate nud value and update nud
                double framerate = sldrDelay.Maximum / (double)nudDelay.Maximum;
                nudDelay.Value = (decimal)(sldrDelay.Value / framerate);
            }

            presenter.View_DelayChanged(sldrDelay.Value);
            UpdateDelayedDisplay(delayedDisplay);
        }
        private void NudDelay_ValueChanged(object sender, EventArgs e)
        {
            if (nudDelay.Maximum == 0)
                return;

            double framerate = sldrDelay.Maximum / (double)nudDelay.Maximum;
            double frames = Math.Round((double)nudDelay.Value * framerate);
            delayUpdating = true;
            sldrDelay.Force(frames);
            delayUpdating = false;
            UpdateDelayedDisplay(delayedDisplay);
        }
        private void nudDuration_ValueChanged(object sender, EventArgs e)
        {
            presenter.View_DurationChanged((float)nudDuration.Value);
        }
        private void BtnSettingsClick(object sender, EventArgs e)
        {
            presenter.View_Configure();
        }
        private void BtnGrabClick(object sender, EventArgs e)
        {
            presenter.View_ToggleGrabbing();
        }
        private void btnDelayedDisplay_Click(object sender, EventArgs e)
        {
            presenter.View_ToggleDelayedDisplay();
        }
        private void LblCameraInfoClick(object sender, EventArgs e)
        {
            presenter.View_Configure();
        }

        private void BtnSnapshot_Click(object sender, EventArgs e)
        {
            presenter.View_SnapshotAsked();
        }
        private void BtnRecordClick(object sender, EventArgs e)
        {
            presenter.View_ToggleRecording();
        }
        private void btnArm_Click(object sender, EventArgs e)
        {
            presenter.View_ToggleArmingTrigger();
        }
        #endregion

        #region Private methods (pure Form logic)
        private void ToggleCapturedVideosPanel()
        {
            if (swimWall)
            {
                swimCapturedShown = !swimCapturedShown;
                return;
            }

            pnlCapturedVideos.Visible = !pnlCapturedVideos.Visible;
            AfterCapturedVideosChange();
        }
        private void AfterCapturedVideosChange()
        {
            // (Swim 2.27.0) On the wall of cameras the image fills the screen.
            if (swimWall)
                return;

            if(pnlCapturedVideos.Visible)
            {
                btnFoldCapturedVideosPanel.BackgroundImage = Properties.Capture.section_fold;
                pnlDrawingToolsBar.Top = pnlCapturedVideos.Top - pnlDrawingToolsBar.Height;
                pnlViewport.Height = pnlDrawingToolsBar.Top - pnlViewport.Top;
            }
            else
            {
                btnFoldCapturedVideosPanel.BackgroundImage = Properties.Capture.section_unfold;
                pnlDrawingToolsBar.Top = pnlControls.Top - pnlDrawingToolsBar.Height;
            }

            FitViewport();
        }

        private void FitViewport()
        {
            if (swimWall)
                return;

            pnlViewport.Top = pnlTitle.Bottom;
            pnlViewport.Height = pnlDrawingToolsBar.Top - pnlViewport.Top;
        }
        private void ReloadTooltipsCulture()
        {
            toolTips.SetToolTip(btnContextInfo, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_CaptureContext);

            toolTips.SetToolTip(btnContextToggle, contextEnabled ?
                Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_DisableCaptureContext :
                Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_EnableCaptureContext);
            
            toolTips.SetToolTip(btnSettings, ScreenManagerLang.ToolTip_ConfigureCamera);
            toolTips.SetToolTip(btnSnapshot, ScreenManagerLang.Generic_SaveImage);

            toolTips.SetToolTip(btnDelay, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_DelayInSeconds);
            toolTips.SetToolTip(btnDuration, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_TotalLengthOfTheRecordingInSeconds);

            if (recording)
                toolTips.SetToolTip(btnRecord, ScreenManagerLang.ToolTip_StopRecording);
            else
                toolTips.SetToolTip(btnRecord, ScreenManagerLang.ToolTip_StartRecording);

            if (grabbing)
                toolTips.SetToolTip(btnGrab, ScreenManagerLang.ToolTip_PauseCamera);
            else
                toolTips.SetToolTip(btnGrab, ScreenManagerLang.ToolTip_StartCamera);

            if (armed)
                toolTips.SetToolTip(btnArm, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_TheCaptureTriggerIsArmed);
            else
                toolTips.SetToolTip(btnArm, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_TheCaptureTriggerIsDisarmed);

            if (delayedDisplay)
                toolTips.SetToolTip(btnDelayedDisplay, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_ViewIsDelayed);
            else
                toolTips.SetToolTip(btnDelayedDisplay, Kinovea.ScreenManager.Languages.ScreenManagerLang.tooltip_ViewIsLive);

            toolTips.SetToolTip(btnCaptureFolders, Kinovea.ScreenManager.Languages.ScreenManagerLang.mnuConfigureCaptureFolders);
        }
        #endregion

        #region Capture folder
        /// <summary>
        /// Initialize or re-initialize the capture folder selector.
        /// </summary>
        public void UpdateCaptureFolder()
        {
            CaptureFolder memoCaptureFolder = this.CaptureFolder;

            // Rebuild the drop down.
            cbCaptureFolder.Items.Clear();

            // Add a fake entry for "default".
            cbCaptureFolder.Items.Add(new CaptureFolder() 
            { 
                Id = Guid.Empty, 
                ShortName = Kinovea.ScreenManager.Languages.ScreenManagerLang.cbSelectCaptureFolder, 
                Path = "" 
            });

            List<CaptureFolder> ccff = PreferencesManager.CapturePreferences.CapturePathConfiguration.CaptureFolders;
            foreach (var cf in ccff)
            {
                cbCaptureFolder.Items.Add(cf);
                if (memoCaptureFolder != null && cf.Id == memoCaptureFolder.Id)
                    cbCaptureFolder.SelectedItem = cf;
            }

            // The selected capture folder may be null if it's the first time loading.
            // In this case we set it to the first entry which is the dummy entry.
            // We may get the true value from the window descriptor later in ForcePopulate().
            if (cbCaptureFolder.SelectedIndex < 0 && cbCaptureFolder.Items.Count > 0)
            {
                cbCaptureFolder.SelectedIndex = 0;
            }
        }

        /// <summary>
        /// Force the selection of the capture folder.
        /// </summary>
        private void SelectCaptureFolder(Guid selected)
        {
            foreach (var item in cbCaptureFolder.Items)
            {
                CaptureFolder cf = (CaptureFolder)item;
                if (cf.Id == selected)
                {
                    cbCaptureFolder.SelectedItem = item;
                    break;
                }
            }
        }

        private void btnCaptureFolders_Click(object sender, EventArgs e)
        {
            presenter.View_OpenPreferences(PreferenceTab.Capture_Paths);
        }

        private void cbCaptureFolder_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateCaptureFolderToolTip();
        }

        private void UpdateCaptureFolderToolTip()
        {
            // Update the tooltip to show the resolved folder path.
            if (cbCaptureFolder.SelectedItem == null)
                return;
            
            if (buildRecordingPath != null)
            {
                string path = buildRecordingPath(true);
                if (string.IsNullOrEmpty(path))
                {
                    toolTips.SetToolTip(cbCaptureFolder, Kinovea.ScreenManager.Properties.Capture.cmbSelectACaptureFolder);
                }
                else
                {
                    toolTips.SetToolTip(cbCaptureFolder, Path.GetDirectoryName(path));
                }
            }
        }

        #endregion

        #region Commands
        protected override bool ExecuteCommand(int commandCode)
        {
            if (tbFilename.Focused)
                return false;

            if (capturedFilesView.Editing)
                return false;

            // If we are not in a dual screen context just run the command for this screen.
            if (!presenter.Synched || DualCommandReceived == null)
                return ExecuteScreenCommand(commandCode);

            // Try to see if that command is handled by the dual capture controller.
            // At this point the command code is still the one from the single screen context.
            // Get the full command with the target shortcut key.
            HotkeyCommand command = Hotkeys.FirstOrDefault(h => h != null && h.CommandCode == commandCode);
            if (command == null)
                return false;

            // Look for a matching handler in the dual capture context.
            HotkeyCommand command2 = HotkeySettingsManager.FindCommand("DualCapture", command.KeyData);
            if (command2 == null)
            {
                // The shortcut isn't handled at the dual screen level, run it normally.
                return ExecuteScreenCommand(commandCode);
            }
            else
            {
                DualCommandReceived(this, new EventArgs<HotkeyCommand>(command2));
                return true;
            }
        }

        public bool ExecuteScreenCommand(int cmd)
        {
            CaptureScreenCommands command = (CaptureScreenCommands)cmd;

            // (Swim 2.22.0) A continuous recording: the keys of a presenter («next»: Page Down or →, «back»: Page Up or ←) are
            // «⏭ Επόμενος» and «↶».
            bool nextShown;
            if (btnNextAthlete != null && goproShown.TryGetValue(btnNextAthlete, out nextShown) && nextShown)
            {
                if (command == CaptureScreenCommands.ForwardRound10Percent || command == CaptureScreenCommands.GotoNextImage)
                {
                    NextAthleteClicked();
                    return true;
                }

                if (command == CaptureScreenCommands.BackwardRound10Percent || command == CaptureScreenCommands.GotoPreviousImage)
                {
                    UndoAthleteClicked();
                    return true;
                }
            }

            switch (command)
            {
                case CaptureScreenCommands.ToggleGrabbing:
                    presenter.View_ToggleGrabbing();
                    break;
                case CaptureScreenCommands.ToggleRecording:
                    presenter.View_ToggleRecording();
                    break;
                case CaptureScreenCommands.TakeSnapshot:
                    presenter.View_SnapshotAsked();
                    break;
                case CaptureScreenCommands.ToggleDelayedDisplay:
                    presenter.View_ToggleDelayedDisplay();
                    break;
                case CaptureScreenCommands.ToggleArmCaptureTrigger:
                    presenter.View_ToggleArmingTrigger();
                    break;
                case CaptureScreenCommands.ResetViewport:
                    presenter.View_DeselectTool();
                    break;
                case CaptureScreenCommands.IncreaseZoom:
                    // Not supported currently, will need to be a command at viewport level.
                    break;
                case CaptureScreenCommands.DecreaseZoom:
                    // Not supported currently, will need to be a command at viewport level.
                    break;
                case CaptureScreenCommands.ResetZoom:
                    // Not supported currently, will need to be a command at viewport level.
                    break;
                case CaptureScreenCommands.OpenConfiguration:
                    presenter.View_Configure();
                    break;

                case CaptureScreenCommands.GotoPreviousImage:
                    sldrDelay.Force(sldrDelay.Value - 1);
                    break;
                case CaptureScreenCommands.GotoFirstImage:
                    sldrDelay.Force(sldrDelay.Minimum);
                    break;
                case CaptureScreenCommands.BackwardRound10Percent:
                        sldrDelay.StepJump(-0.1);
                        break;
                case CaptureScreenCommands.BackwardRound1Percent:
                    sldrDelay.StepJump(-0.01);
                    break;
                case CaptureScreenCommands.GotoNextImage:
                    sldrDelay.Force(sldrDelay.Value + 1);
                    break;
                case CaptureScreenCommands.GotoLastImage:
                    sldrDelay.Force(sldrDelay.Maximum);
                    break;
                case CaptureScreenCommands.ForwardRound10Percent:
                    sldrDelay.StepJump(0.1);
                    break;
                case CaptureScreenCommands.ForwardRound1Percent:
                    sldrDelay.StepJump(0.01);
                    break;
                case CaptureScreenCommands.IncreaseDelayOneFrame:
                    sldrDelay.Force(sldrDelay.Value + 1);
                    break;
                case CaptureScreenCommands.IncreaseDelayHalfSecond:
                    {
                        double framerate = sldrDelay.Maximum / (double)nudDelay.Maximum;
                        double target = framerate / 2.0;
                        sldrDelay.StepJump(target / sldrDelay.Maximum);
                        break;
                    }
                case CaptureScreenCommands.IncreaseDelayOneSecond:
                    {
                        double framerate = sldrDelay.Maximum / (double)nudDelay.Maximum;
                        double target = framerate;
                        sldrDelay.StepJump(target / sldrDelay.Maximum);
                        break;
                    }
                case CaptureScreenCommands.DecreaseDelayOneFrame:
                    sldrDelay.Force(sldrDelay.Value - 1);
                    break;
                case CaptureScreenCommands.DecreaseDelayHalfSecond:
                    {
                        double framerate = sldrDelay.Maximum / (double)nudDelay.Maximum;
                        double target = framerate / 2.0;
                        sldrDelay.StepJump( - target / sldrDelay.Maximum);
                        break;
                    }
                case CaptureScreenCommands.DecreaseDelayOneSecond:
                    {
                        double framerate = sldrDelay.Maximum / (double)nudDelay.Maximum;
                        double target = framerate;
                        sldrDelay.StepJump( - target / sldrDelay.Maximum);
                        break;
                    }
                case CaptureScreenCommands.Close:
                    presenter.View_Close();
                    break;
                default:
                    return base.ExecuteCommand(cmd);
            }

            return true;
        }

        #endregion
    }
}
