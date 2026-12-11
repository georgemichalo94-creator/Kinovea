#region License
/*
Copyright © Joan Charmant 2008.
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
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Linq;

using Kinovea.Camera;
using Kinovea.ScreenManager.Languages;
using Kinovea.Services;
using Kinovea.Video;
using Kinovea.ScreenManager;

namespace Kinovea.ScreenManager
{
    public class ScreenManagerKernel : IKernel
    {
        #region Properties
        public UserControl UI
        {
            get { return view; }
        }
        public ScreenManagerUserInterface View
        {
            get { return view;}
        }
        public ResourceManager resManager
        {
            get { return new ResourceManager("Kinovea.ScreenManager.Languages.ScreenManagerLang", Assembly.GetExecutingAssembly()); }
        }
        public int ScreenCount
        {
            get { return screenList.Count;}
        }
        #endregion

        #region Members
        /// <summary>
        /// Most playback screens in one window: 3 in a row, 2 + 2, 3 on top and 2 below.
        /// </summary>
        public const int MaxPlayerScreens = 5;

        /// <summary>
        /// (Swim 2.20.0) Most capture screens in one window, in the same grid as the playback screens. A camera and a video side by side
        /// stay at two screens.
        /// </summary>
        public const int MaxCaptureScreens = 5;

        private ScreenManagerUserInterface view;
        private DualPlayerController dualPlayer = new DualPlayerController();
        private DualCaptureController dualCapture = new DualCaptureController();
        private List<AbstractScreen> screenList = new List<AbstractScreen>();
        private IEnumerable<PlayerScreen> playerScreens;
        private IEnumerable<CaptureScreen> captureScreens;
        private AbstractScreen activeScreen = null;
        private bool canShowCommonControls;
        private bool inFullScreen;

        // (Swim 2.14.0) Big screens: with two or more screens each shows only its image in the window (VideoBigScreens).
        private bool bigScreens;

        // (Swim 2.27.0) The wall of cameras: asked for (the button of the common controls, on by default), shown now, and its live panel.
        private bool captureWallWanted = true;
        private bool captureWallActive;
        private SwimLivePanel swimLivePanel;
        private SwimAttemptReport swimReport;

        /// <summary>(Swim 2.18.0) The main menu of Kinovea Swim (the menus of Kinovea in groups by task, or the classic menu).</summary>
        private SwimMainMenu swimMenu;
        private List<string> camerasToDiscover = new List<string>();
        private bool autoLaunchInProgress;
        private AudioInputLevelMonitor audioInputLevelMonitor = new AudioInputLevelMonitor();
        private UDPMonitor udpMonitor = new UDPMonitor();

        #region Menus

        // File
        private ToolStripMenuItem mnuLoadAnnotations = new ToolStripMenuItem();
        private ToolStripMenuItem mnuSave = new ToolStripMenuItem();
        private ToolStripMenuItem mnuSaveAs = new ToolStripMenuItem();
        private ToolStripMenuItem mnuUnloadAnnotations = new ToolStripMenuItem();

        private ToolStripMenuItem mnuExportVideo = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportVideoVideo = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportVideoSlideshow = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportVideoWithPauses = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportVideoSideBySide = new ToolStripMenuItem();

        private ToolStripMenuItem mnuExportImage = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportImageImage = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportImageKeys = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportImageSequence = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportImageSideBySide = new ToolStripMenuItem();

        private ToolStripMenuItem mnuExportSpreadsheet = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportODS = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportXLSX = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportCSVTrajectory = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportCSVChronometer = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportTXTTrajectory = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportJSON = new ToolStripMenuItem();


        private ToolStripMenuItem mnuExportDocument = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportODT = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportDOCX = new ToolStripMenuItem();
        private ToolStripMenuItem mnuExportMarkdown = new ToolStripMenuItem();

        private ToolStripMenuItem mnuCloseFile = new ToolStripMenuItem();
        private ToolStripMenuItem mnuCloseFile2 = new ToolStripMenuItem();

        private ToolStripMenuItem mnuCutDrawing = new ToolStripMenuItem();
        private ToolStripMenuItem mnuCopyDrawing = new ToolStripMenuItem();
        private ToolStripMenuItem mnuPasteDrawing = new ToolStripMenuItem();

        // View
        private ToolStripMenuItem mnuOnePlayer = new ToolStripMenuItem();
        private ToolStripMenuItem mnuTwoPlayers = new ToolStripMenuItem();
        private ToolStripMenuItem mnuOneCapture = new ToolStripMenuItem();
        private ToolStripMenuItem mnuTwoCaptures = new ToolStripMenuItem();
        private ToolStripMenuItem mnuTwoMixed = new ToolStripMenuItem();
        private ToolStripMenuItem mnuThreePlayers = new ToolStripMenuItem();
        private ToolStripMenuItem mnuFourPlayers = new ToolStripMenuItem();
        private ToolStripMenuItem mnuFivePlayers = new ToolStripMenuItem();
        // (Swim 2.20.0) Three, four or five capture screens in the grid, as the playback screens.
        private ToolStripMenuItem mnuThreeCaptures = new ToolStripMenuItem();
        private ToolStripMenuItem mnuFourCaptures = new ToolStripMenuItem();
        private ToolStripMenuItem mnuFiveCaptures = new ToolStripMenuItem();
        // (Swim 2.20.0) The GoPro cameras found by Bluetooth, each in a capture screen.
        private ToolStripMenuItem mnuGoProScreens = new ToolStripMenuItem();
        private ToolStripMenuItem mnuVerticalLayout = new ToolStripMenuItem();
        private ToolStripMenuItem mnuToggleCommonCtrls = new ToolStripMenuItem();
        private ToolStripMenuItem mnuSwapScreens = new ToolStripMenuItem();

        // Image
        private ToolStripMenuItem mnuDeinterlace = new ToolStripMenuItem();

        private ToolStripMenuItem mnuDemosaic = new ToolStripMenuItem();
        private ToolStripMenuItem mnuDemosaicNone = new ToolStripMenuItem();
        private ToolStripMenuItem mnuDemosaicRGGB = new ToolStripMenuItem();
        private ToolStripMenuItem mnuDemosaicBGGR = new ToolStripMenuItem();
        private ToolStripMenuItem mnuDemosaicGRBG = new ToolStripMenuItem();
        private ToolStripMenuItem mnuDemosaicGBRG = new ToolStripMenuItem();

        private ToolStripMenuItem mnuAspectRatio = new ToolStripMenuItem();
        private ToolStripMenuItem mnuAspectRatioAuto = new ToolStripMenuItem();
        private ToolStripMenuItem mnuAspectRatioForce43 = new ToolStripMenuItem();
        private ToolStripMenuItem mnuAspectRatioForce169 = new ToolStripMenuItem();

        private ToolStripMenuItem mnuRotation = new ToolStripMenuItem();
        private ToolStripMenuItem mnuRotation0 = new ToolStripMenuItem();
        private ToolStripMenuItem mnuRotation90 = new ToolStripMenuItem();
        private ToolStripMenuItem mnuRotation180 = new ToolStripMenuItem();
        private ToolStripMenuItem mnuRotation270 = new ToolStripMenuItem();

        private ToolStripMenuItem mnuMirror = new ToolStripMenuItem();
        private ToolStripMenuItem mnuStabilization = new ToolStripMenuItem();
        private ToolStripMenuItem mnuStabilizationTrackNone = new ToolStripMenuItem();

        // Video
        private List<ToolStripMenuItem> filterMenus = new List<ToolStripMenuItem>();

        // Tools
        private ToolStripMenuItem mnuImportImage = new ToolStripMenuItem();
        private ToolStripMenuItem mnuBackground = new ToolStripMenuItem();
        private ToolStripMenuItem mnuTestGrid = new ToolStripMenuItem();
        private ToolStripMenuItem mnuTimeCalibration = new ToolStripMenuItem();
        private ToolStripMenuItem mnuCoordinateSystem = new ToolStripMenuItem();
        private ToolStripMenuItem mnuLensCalibration = new ToolStripMenuItem();
        private ToolStripMenuItem mnuLensCalibrationOpen = new ToolStripMenuItem();
        private ToolStripMenuItem mnuLensCalibrationMode = new ToolStripMenuItem();
        private ToolStripMenuItem mnuLensCalibrationManual = new ToolStripMenuItem();
        private ToolStripMenuItem mnuLensCalibrationNone = new ToolStripMenuItem();
        private ToolStripMenuItem mnuCalibrationValidation = new ToolStripMenuItem();
        private ToolStripMenuItem mnuScatterDiagram = new ToolStripMenuItem();
        private ToolStripMenuItem mnuLinearKinematics = new ToolStripMenuItem();
        private ToolStripMenuItem mnuAngularKinematics = new ToolStripMenuItem();
        private ToolStripMenuItem mnuAngleAngleDiagram = new ToolStripMenuItem();
        private ToolStripMenuItem mnuSwimAnalysis = new ToolStripMenuItem();

        // Options
        private ToolStripMenuItem mnuVariables = new ToolStripMenuItem();
        private ToolStripMenuItem mnuImportVariables = new ToolStripMenuItem();

        #endregion

        #region Toolbar
        private ToolStripButton toolSave = new ToolStripButton();
        private ToolStripButton toolToggleNavigationPane = new ToolStripButton();
        private ToolStripButton toolExplorer = new ToolStripButton();
        private ToolStripButton toolOnePlayer = new ToolStripButton();
        private ToolStripButton toolTwoPlayers = new ToolStripButton();
        private ToolStripButton toolOneCapture = new ToolStripButton();
        private ToolStripButton toolTwoCaptures = new ToolStripButton();
        private ToolStripButton toolTwoMixed = new ToolStripButton();
        private ToolStripDropDownButton toolMorePlayers = new ToolStripDropDownButton();
        private ToolStripMenuItem toolThreePlayers = new ToolStripMenuItem();
        private ToolStripMenuItem toolFourPlayers = new ToolStripMenuItem();
        private ToolStripMenuItem toolFivePlayers = new ToolStripMenuItem();
        private ToolStripDropDownButton toolMoreCaptures = new ToolStripDropDownButton();
        private ToolStripMenuItem toolThreeCaptures = new ToolStripMenuItem();
        private ToolStripMenuItem toolFourCaptures = new ToolStripMenuItem();
        private ToolStripMenuItem toolFiveCaptures = new ToolStripMenuItem();
        private ToolStripMenuItem toolGoProScreens = new ToolStripMenuItem();
        private ToolStripButton toolFullScreen = new ToolStripButton();
        #endregion

        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        #endregion

        #region Constructor & initialization
        public ScreenManagerKernel()
        {
            log.Debug("Module Construction: ScreenManager.");

            view = new ScreenManagerUserInterface();
            view.FileLoadAsked += View_FileLoadAsked;
            view.AutoLaunchAsked += View_AutoLaunchAsked;
            view.SwimSwapAsked += (s, e) => SwapScreens(e.First, e.Second);
            PlayerScreenUserInterface.SwimGroupStartAsked = SwimGroupStart;
            PlayerScreenUserInterface.SwimGroupTiedAsked = SwimGroupTied;
            PlayerScreenUserInterface.SwimGroupStepAsked = SwimGroupStep;
            view.SetSwimPlayback(SwimPlaybackNow);

            // (Swim 2.16.0) The panel of a group of screens comes or goes: the screens are placed again.
            SwimAnalysisManager.ScreensRelayoutAsked = () => OrganizeScreens();
            SwimCaptureWall.RecheckAsked = SwimCaptureWallRecheck;

            // (Swim 2.28.0) The report of the attempts over the wall of cameras, shown after an attempt.
            SwimLiveAttempts.Changed += SwimAttemptsChanged;

            // (Swim 2.25.0) A package for the coaches finished in the background: its screens leave the window as they are, new empty
            // screens take their places.
            SwimAnalysisManager.ScreensKeepAsked = SwimScreensKeep;
            SwimAnalysisManager.ScreensLendAsked = SwimScreensLend;
            SwimAnalysisManager.LentScreensCloseAsked = SwimLentScreensClose;
            AddCommonControlsEventHandlers();

            // (Swim 2.20.0) The texts that the camera modules draw on their images (GoPro) in the language of the swim analysis.
            CameraUiLanguage.English = SwimLang.English;
            SwimLang.Changed += (s, e) => CameraUiLanguage.English = SwimLang.English;

            dualPlayer.ExportImageAsked += (s, e) => ExportImages(ImageExportFormat.SideBySide);
            dualPlayer.ExportVideoAsked += (s, e) => ExportVideo(VideoExportFormat.SideBySide);

            audioInputLevelMonitor.Enabled = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.EnableAudioTrigger;
            audioInputLevelMonitor.Threshold = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.AudioTriggerThreshold;
            audioInputLevelMonitor.Triggered += (s, e) => TriggerCapture(e.Value);
            audioInputLevelMonitor.DeviceLost += (s, e) => AudioDeviceLost();

            udpMonitor.Enabled = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.EnableUDPTrigger;
            udpMonitor.Port = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.UDPPort;
            udpMonitor.Triggered += (s, e) => TriggerCapture(e.Value);

            InitializeVideoFilters();

            CameraTypeManager.CameraLoadAsked += CameraTypeManager_CameraLoadAsked;
            NotificationCenter.LoadVideoAsked += NotificationCenter_LoadVideoAsked;
            NotificationCenter.StopPlaybackAsked += (s, e) => DoStopPlaying();
            NotificationCenter.PreferencesOpened += NotificationCenter_PreferencesOpened;
            NotificationCenter.ReceivedExternalCommand += NotificationCenter_ReceivedExternalCommand;

            playerScreens = screenList.Where(s => s is PlayerScreen).Select(s => s as PlayerScreen);
            captureScreens = screenList.Where(s => s is CaptureScreen).Select(s => s as CaptureScreen);
        }

        private void InitializeVideoFilters()
        {
            filterMenus.Add(CreateFilterMenu(VideoFilterType.None));
            filterMenus.Add(CreateFilterMenu(VideoFilterType.Kinogram));
            filterMenus.Add(CreateFilterMenu(VideoFilterType.CameraMotion));
            filterMenus.Add(CreateFilterMenu(VideoFilterType.LensCalibration));
        }

        private ToolStripMenuItem CreateFilterMenu(VideoFilterType type)
        {
            ToolStripMenuItem menu = new ToolStripMenuItem(VideoFilterFactory.GetFriendlyName(type), VideoFilterFactory.GetIcon(type));
            menu.MergeAction = MergeAction.Append;
            menu.Tag = type;
            menu.Click += (s, e) =>
            {
                PlayerScreen screen = activeScreen as PlayerScreen;
                if(screen == null)
                    return;

                VideoFilterType filterType = (VideoFilterType)((ToolStripMenuItem)s).Tag;
                if (filterType == VideoFilterType.None)
                {
                    screen.DeactivateVideoFilter();
                }
                else
                {
                    if (filterType != screen.ActiveVideoFilterType)
                        screen.ActivateVideoFilter(filterType);
                }

                OrganizeMenus();
            };

            return menu;
        }

        public void RecoverCrash()
        {
            // Import recovered screens into launch settings.
            log.DebugFormat("Running crash recovery.");
            try
            {
                List<ScreenDescriptorPlayback> recoverables = RecoveryManager.GetRecoverables();
                if (recoverables != null && recoverables.Count > 0)
                {
                    FormCrashRecovery fcr = new FormCrashRecovery(recoverables);
                    fcr.StartPosition = FormStartPosition.CenterScreen;
                    if (fcr.ShowDialog() != DialogResult.OK)
                    {
                        log.DebugFormat("Recovery procedure cancelled. Deleting files.");
                        FilesystemHelper.DeleteOrphanFiles();
                    }
                }
            }
            catch (Exception)
            {
                log.Error("An error happened while running crash detection and recovery routine.");
                FilesystemHelper.DeleteOrphanFiles();
            }
        }

        #endregion

        #region IKernel Implementation
        public void BuildSubTree()
        {
            // No sub modules.
        }
        public void ExtendMenu(ToolStrip menu)
        {
            #region File
            ToolStripMenuItem mnuCatchFile = new ToolStripMenuItem();
            mnuCatchFile.MergeIndex = 0; // (File)
            mnuCatchFile.MergeAction = MergeAction.MatchOnly;

            int index = 0;  // Open video
            index++;        // Open replay observer = 1
            index++;        // History = 2

            // ----
            index++;        // Separator = 3

            index++;
            mnuLoadAnnotations.Image = Properties.Resources.notes2_16;
            mnuLoadAnnotations.Click += mnuLoadAnnotationsOnClick;
            mnuLoadAnnotations.MergeIndex = index;
            mnuLoadAnnotations.MergeAction = MergeAction.Insert;

            index++;
            mnuSave.Image = Properties.Resources.save_annotations;
            mnuSave.Click += mnuSaveOnClick;
            mnuSave.ShortcutKeys = System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.S;
            mnuSave.MergeIndex = index;
            mnuSave.MergeAction = MergeAction.Insert;

            index++;
            mnuSaveAs.Image = Properties.Resources.save_annotations;
            mnuSaveAs.Click += mnuSaveAsOnClick;
            mnuSaveAs.MergeIndex = index;
            mnuSaveAs.MergeAction = MergeAction.Insert;

            index++;
            mnuUnloadAnnotations.Image = Properties.Resources.delete_notes;
            mnuUnloadAnnotations.Click += mnuUnloadAnnotationsOnClick;
            mnuUnloadAnnotations.MergeIndex = index;
            mnuUnloadAnnotations.MergeAction = MergeAction.Insert;

            //----
            index++;    // Separator

            index++;
            mnuExportVideo.Image = Properties.Resources.film_save;
            mnuExportVideo.MergeIndex = index;
            mnuExportVideo.MergeAction = MergeAction.Insert;
            mnuExportVideoVideo.Image = Properties.Resources.export_video_video;
            mnuExportVideoSlideshow.Image = Properties.Resources.export_video_slideshow;
            mnuExportVideoWithPauses.Image = Properties.Resources.export_video_with_pauses;
            mnuExportVideoSideBySide.Image = Properties.Resources.export_video_sidebyside;
            mnuExportVideoVideo.Click += (s, e) => ExportVideo(VideoExportFormat.Video);
            mnuExportVideoSlideshow.Click += (s, e) => ExportVideo(VideoExportFormat.VideoSlideShow);
            mnuExportVideoWithPauses.Click += (s, e) => ExportVideo(VideoExportFormat.VideoWithPauses);
            mnuExportVideoSideBySide.Click += (s, e) => ExportVideo(VideoExportFormat.SideBySide);
            mnuExportVideo.DropDownItems.AddRange(new ToolStripItem[] {
                mnuExportVideoVideo,
                mnuExportVideoSlideshow,
                mnuExportVideoWithPauses,
                mnuExportVideoSideBySide,
            });

            index++;
            mnuExportImage.Image = Properties.Resources.picture_save;
            mnuExportImage.MergeIndex = index;
            mnuExportImage.MergeAction = MergeAction.Insert;
            mnuExportImageImage.Image = Properties.Resources.image;
            mnuExportImageSequence.Image = Properties.Resources.images;
            mnuExportImageKeys.Image = Properties.Resources.export_image_keys;
            mnuExportImageSideBySide.Image = Properties.Resources.export_image_sidebyside;
            mnuExportImageImage.Click += (s, e) => ExportImages(ImageExportFormat.Image);
            mnuExportImageSequence.Click += (s, e) => ExportImages(ImageExportFormat.ImageSequence);
            mnuExportImageKeys.Click += (s, e) => ExportImages(ImageExportFormat.KeyImages);
            mnuExportImageSideBySide.Click += (s, e) => ExportImages(ImageExportFormat.SideBySide);
            mnuExportImage.DropDownItems.AddRange(new ToolStripItem[] {
                mnuExportImageImage,
                mnuExportImageSequence,
                mnuExportImageKeys,
                mnuExportImageSideBySide,
            });

            index++;
            mnuExportDocument.Image = Properties.Resources.export_document;
            mnuExportDocument.MergeIndex = index;
            mnuExportDocument.MergeAction = MergeAction.Insert;
            mnuExportODT.Image = Properties.Resources.file_odt;
            mnuExportDOCX.Image = Properties.Resources.file_doc;
            mnuExportMarkdown.Image = Properties.Resources.file_markdown;
            mnuExportODT.Click += (s, e) => ExportDocument(DocumentExportFormat.ODT);
            mnuExportDOCX.Click += (s, e) => ExportDocument(DocumentExportFormat.DOCX);
            mnuExportMarkdown.Click += (s, e) => ExportDocument(DocumentExportFormat.Mardown);
            mnuExportDocument.DropDownItems.AddRange(new ToolStripItem[] {
                mnuExportODT,
                mnuExportDOCX,
                new ToolStripSeparator(),
                mnuExportMarkdown,
            });

            index++;
            mnuExportSpreadsheet.Image = Properties.Resources.export_spreadsheet;
            mnuExportSpreadsheet.MergeIndex = index;
            mnuExportSpreadsheet.MergeAction = MergeAction.Insert;
            mnuExportODS.Image = Properties.Resources.file_ods;
            mnuExportXLSX.Image = Properties.Resources.file_xls;
            mnuExportCSVTrajectory.Image = Properties.Resources.file_csv;
            mnuExportCSVChronometer.Image = Properties.Resources.file_csv;
            mnuExportTXTTrajectory.Image = Properties.Resources.file_txt;
            mnuExportJSON.Image = Properties.Resources.json;
            mnuExportODS.Click += (s, e) => ExportSpreadsheet(SpreadsheetExportFormat.ODS);
            mnuExportXLSX.Click += (s, e) => ExportSpreadsheet(SpreadsheetExportFormat.XLSX);
            mnuExportCSVTrajectory.Click += (s, e) => ExportSpreadsheet(SpreadsheetExportFormat.CSVTrajectory);
            mnuExportCSVChronometer.Click += (s, e) => ExportSpreadsheet(SpreadsheetExportFormat.CSVChronometer);
            mnuExportTXTTrajectory.Click += (s, e) => ExportSpreadsheet(SpreadsheetExportFormat.TXTTrajectory);
            mnuExportJSON.Click += (s, e) => ExportSpreadsheet(SpreadsheetExportFormat.JSON);
            mnuExportSpreadsheet.DropDownItems.AddRange(new ToolStripItem[] {
                mnuExportODS,
                mnuExportXLSX,
                mnuExportCSVTrajectory,
                mnuExportTXTTrajectory,
                mnuExportCSVChronometer,
                new ToolStripSeparator(),
                mnuExportJSON,
            });

            //------------------------
            index++; // Separator

            index++;
            mnuCloseFile.Image = Properties.Resources.close_player;
            mnuCloseFile.Enabled = false;
            mnuCloseFile.Click += mnuCloseFileOnClick;
            mnuCloseFile.MergeIndex = index;
            mnuCloseFile.MergeAction = MergeAction.Insert;

            index++;
            mnuCloseFile2.Image = Properties.Resources.close_player;
            mnuCloseFile2.Enabled = false;
            mnuCloseFile2.Visible = false;
            mnuCloseFile2.Click += mnuCloseFile2OnClick;
            mnuCloseFile2.MergeIndex = index;
            mnuCloseFile2.MergeAction = MergeAction.Insert;

            //----
            index++;    // Separator
            index++;    // Quit

            ToolStripItem[] subFile = new ToolStripItem[] {
                // Open file
                // Open replay observer,
                // Recent,
                // ----
                mnuLoadAnnotations,
                mnuSave,
                mnuSaveAs,
                mnuUnloadAnnotations,
                // ----
                mnuExportVideo,
                mnuExportImage,
                mnuExportDocument,
                mnuExportSpreadsheet,
                //----
                mnuCloseFile,
                mnuCloseFile2,
                //----
                // Quit.
                };

            mnuCatchFile.DropDownItems.AddRange(subFile);
            #endregion

            #region Edit
            ToolStripMenuItem mnuCatchEdit = new ToolStripMenuItem();
            mnuCatchEdit.MergeIndex = 1; // (Edit)
            mnuCatchEdit.MergeAction = MergeAction.MatchOnly;

            mnuCutDrawing.Image = Properties.Drawings.cut;
            mnuCutDrawing.Click += mnuCutDrawing_OnClick;
            mnuCutDrawing.MergeAction = MergeAction.Append;
            mnuCopyDrawing.Image = Properties.Drawings.copy;
            mnuCopyDrawing.Click += mnuCopyDrawing_OnClick;
            mnuCopyDrawing.MergeAction = MergeAction.Append;
            mnuPasteDrawing.Image = Properties.Drawings.paste;
            mnuPasteDrawing.Click += mnuPasteDrawing_OnClick;
            mnuPasteDrawing.MergeAction = MergeAction.Append;

            ToolStripItem[] subEdit = new ToolStripItem[] {
                new ToolStripSeparator(),
                mnuCutDrawing,
                mnuCopyDrawing,
                mnuPasteDrawing
            };
            mnuCatchEdit.DropDownItems.AddRange(subEdit);
            #endregion

            #region View
            ToolStripMenuItem mnuCatchScreens = new ToolStripMenuItem();
            mnuCatchScreens.MergeIndex = 2; // (Screens)
            mnuCatchScreens.MergeAction = MergeAction.MatchOnly;

            mnuOnePlayer.Image = Properties.Resources.television;
            mnuOnePlayer.Click += mnuOnePlayerOnClick;
            mnuOnePlayer.MergeAction = MergeAction.Append;
            mnuTwoPlayers.Image = Properties.Resources.dualplayback;
            mnuTwoPlayers.Click += mnuTwoPlayersOnClick;
            mnuTwoPlayers.MergeAction = MergeAction.Append;
            mnuOneCapture.Image = Properties.Resources.camera_video;
            mnuOneCapture.Click += mnuOneCaptureOnClick;
            mnuOneCapture.MergeAction = MergeAction.Append;
            mnuTwoCaptures.Image = Properties.Resources.dualcapture2;
            mnuTwoCaptures.Click += mnuTwoCapturesOnClick;
            mnuTwoCaptures.MergeAction = MergeAction.Append;
            mnuTwoMixed.Image = Properties.Resources.dualmixed3;
            mnuTwoMixed.Click += mnuTwoMixedOnClick;
            mnuTwoMixed.MergeAction = MergeAction.Append;

            mnuThreePlayers.Image = GridIcon(3);
            mnuThreePlayers.Click += (s, e) => SetPlayerScreenCount(3);
            mnuThreePlayers.MergeAction = MergeAction.Append;
            mnuFourPlayers.Image = GridIcon(4);
            mnuFourPlayers.Click += (s, e) => SetPlayerScreenCount(4);
            mnuFourPlayers.MergeAction = MergeAction.Append;
            mnuFivePlayers.Image = GridIcon(5);
            mnuFivePlayers.Click += (s, e) => SetPlayerScreenCount(5);
            mnuFivePlayers.MergeAction = MergeAction.Append;

            mnuThreeCaptures.Image = GridIcon(3, true);
            mnuThreeCaptures.Click += (s, e) => SetCaptureScreenCount(3);
            mnuThreeCaptures.MergeAction = MergeAction.Append;
            mnuFourCaptures.Image = GridIcon(4, true);
            mnuFourCaptures.Click += (s, e) => SetCaptureScreenCount(4);
            mnuFourCaptures.MergeAction = MergeAction.Append;
            mnuFiveCaptures.Image = GridIcon(5, true);
            mnuFiveCaptures.Click += (s, e) => SetCaptureScreenCount(5);
            mnuFiveCaptures.MergeAction = MergeAction.Append;
            mnuGoProScreens.Image = Properties.Resources.camera_video;
            mnuGoProScreens.Click += (s, e) => GoProsInScreens();
            mnuGoProScreens.MergeAction = MergeAction.Append;

            mnuSwapScreens.Image = Properties.Resources.flatswap3d;
            mnuSwapScreens.Enabled = false;
            mnuSwapScreens.Click += mnuSwapScreensOnClick;
            mnuSwapScreens.MergeAction = MergeAction.Append;

            mnuVerticalLayout.Image = Properties.Resources.application_split;
            mnuVerticalLayout.Enabled = false;
            mnuVerticalLayout.Click += mnuVerticalLayout_Click;
            mnuVerticalLayout.MergeAction = MergeAction.Append;

            mnuToggleCommonCtrls.Image = Properties.Resources.application_common_controls2;
            mnuToggleCommonCtrls.Enabled = false;
            mnuToggleCommonCtrls.ShortcutKeys = Keys.F5;
            mnuToggleCommonCtrls.Click += mnuToggleCommonCtrlsOnClick;
            mnuToggleCommonCtrls.MergeAction = MergeAction.Append;

            ToolStripItem[] subScreens = new ToolStripItem[] { 		
                mnuOnePlayer,
                mnuTwoPlayers,
                mnuThreePlayers,
                mnuFourPlayers,
                mnuFivePlayers,
                mnuOneCapture,
                mnuTwoCaptures,
                mnuThreeCaptures,
                mnuFourCaptures,
                mnuFiveCaptures,
                mnuGoProScreens,
                mnuTwoMixed,
                new ToolStripSeparator(),
                mnuToggleCommonCtrls,
                mnuVerticalLayout,
                mnuSwapScreens
            };
            
            mnuCatchScreens.DropDownItems.AddRange(subScreens);
            #endregion

            #region Image
            ToolStripMenuItem mnuCatchImage = new ToolStripMenuItem();
            mnuCatchImage.MergeIndex = 3; // (Image)
            mnuCatchImage.MergeAction = MergeAction.MatchOnly;

            mnuDeinterlace.Image = Properties.Resources.deinterlace;
            mnuDeinterlace.Checked = false;
            mnuDeinterlace.ShortcutKeys = Keys.Control | Keys.D;
            mnuDeinterlace.Click += mnuDeinterlaceOnClick;
            mnuDeinterlace.MergeAction = MergeAction.Append;

            mnuDemosaicNone.Click += mnuDemosaicNone_Click;
            mnuDemosaicRGGB.Click += mnuDemosaicRGGB_Click;
            mnuDemosaicBGGR.Click += mnuDemosaicBGGR_Click;
            mnuDemosaicGRBG.Click += mnuDemosaicGRBG_Click;
            mnuDemosaicGBRG.Click += mnuDemosaicGBRG_Click;
            mnuDemosaicRGGB.Image = Properties.Resources.rggb;
            mnuDemosaicBGGR.Image = Properties.Resources.bggr;
            mnuDemosaicGRBG.Image = Properties.Resources.grbg;
            mnuDemosaicGBRG.Image = Properties.Resources.gbrg;
            mnuDemosaic.Image = Properties.Resources.rggb;
            mnuDemosaic.MergeAction = MergeAction.Append;
            mnuDemosaic.DropDownItems.AddRange(new ToolStripItem[] { mnuDemosaicNone, new ToolStripSeparator(), mnuDemosaicRGGB, mnuDemosaicBGGR, mnuDemosaicGRBG, mnuDemosaicGBRG });

            mnuAspectRatioAuto.Checked = true;
            mnuAspectRatioAuto.Click += mnuFormatAutoOnClick;
            mnuAspectRatioAuto.MergeAction = MergeAction.Append;
            mnuAspectRatioForce43.Image = Properties.Resources.format43;
            mnuAspectRatioForce43.Click += mnuFormatForce43OnClick;
            mnuAspectRatioForce43.MergeAction = MergeAction.Append;
            mnuAspectRatioForce169.Image = Properties.Resources.format169;
            mnuAspectRatioForce169.Click += mnuFormatForce169OnClick;
            mnuAspectRatioForce169.MergeAction = MergeAction.Append;
            mnuAspectRatio.Image = Properties.Resources.picture_in_picture_16;
            mnuAspectRatio.MergeAction = MergeAction.Append;
            mnuAspectRatio.DropDownItems.AddRange(new ToolStripItem[] { mnuAspectRatioAuto, new ToolStripSeparator(), mnuAspectRatioForce43, mnuAspectRatioForce169});

            mnuRotation0.Click += mnuRotation0_Click;
            mnuRotation90.Image = Properties.Resources.rotate90;
            mnuRotation90.Click += mnuRotation90_Click;
            mnuRotation180.Image = Properties.Resources.rotate180;
            mnuRotation180.Click += mnuRotation180_Click;
            mnuRotation270.Image = Properties.Resources.rotate270;
            mnuRotation270.Click += mnuRotation270_Click;
            mnuRotation.Image = Properties.Resources.tilt_16;
            mnuRotation.MergeAction = MergeAction.Append;
            mnuRotation.DropDownItems.AddRange(new ToolStripItem[] { mnuRotation0, mnuRotation90, mnuRotation270, mnuRotation180 });

            mnuMirror.Image = Properties.Resources.shape_mirror;
            mnuMirror.Checked = false;
            mnuMirror.ShortcutKeys = Keys.Control | Keys.M;
            mnuMirror.Click += mnuMirror_Click;
            mnuMirror.MergeAction = MergeAction.Append;

            mnuStabilization.Image = Properties.Resources.pin;
            mnuStabilization.MergeAction = MergeAction.Append;
            mnuStabilizationTrackNone.Image = Properties.Resources.null_symbol_16;
            mnuStabilizationTrackNone.Tag = Guid.Empty;
            mnuStabilizationTrackNone.Checked = true;
            mnuStabilizationTrackNone.Click += mnuStabilizationTrack_OnClick;
            // The drop down items are rebuilt on the fly.
            mnuStabilization.DropDownItems.Clear();
            mnuStabilization.DropDownItems.Add(mnuStabilizationTrackNone);

            mnuCatchImage.DropDownItems.Add(mnuAspectRatio);
            mnuCatchImage.DropDownItems.Add(mnuRotation);
            mnuCatchImage.DropDownItems.Add(mnuMirror);
            mnuCatchImage.DropDownItems.Add(mnuDeinterlace);
            mnuCatchImage.DropDownItems.Add(mnuDemosaic);
            mnuCatchImage.DropDownItems.Add(mnuStabilization);

            #endregion

            #region Video
            ToolStripMenuItem mnuCatchVideo = new ToolStripMenuItem();
            mnuCatchVideo.MergeIndex = 4;
            mnuCatchVideo.MergeAction = MergeAction.MatchOnly;

            ConfigureVideoFilterMenus(null);
            mnuCatchVideo.DropDownItems.Add(filterMenus[0]);
            mnuCatchVideo.DropDownItems.Add(new ToolStripSeparator());
            for (int i = 1; i < filterMenus.Count; i++)
                mnuCatchVideo.DropDownItems.Add(filterMenus[i]);

            #endregion

            #region Tools
            ToolStripMenuItem mnuCatchTools = new ToolStripMenuItem();
            mnuCatchTools.MergeIndex = 5;
            mnuCatchTools.MergeAction = MergeAction.MatchOnly;

            mnuImportImage.Image = Properties.Resources.image;
            mnuImportImage.Click += mnuImportImage_OnClick;
            mnuImportImage.MergeAction = MergeAction.Append;

            mnuBackground.Image = Properties.Resources.shading;
            mnuBackground.Click += mnuBackgroundColor_Click;
            mnuBackground.MergeAction = MergeAction.Append;

            mnuTestGrid.Image = Properties.Resources.grid2;
            mnuTestGrid.Click += mnuTestGrid_OnClick;
            mnuTestGrid.MergeAction = MergeAction.Append;

            mnuTimeCalibration.Image = Properties.Drawings.clock_frame;
            mnuTimeCalibration.Click += mnuTimebase_OnClick;
            mnuTimeCalibration.MergeAction = MergeAction.Append;

            mnuLensCalibration.Image = Properties.Resources.checkerboard;
            mnuLensCalibration.MergeAction = MergeAction.Append;
            mnuLensCalibrationOpen.Image = Properties.Resources.folder;
            mnuLensCalibrationMode.Image = Properties.Resources.checkerboard;
            mnuLensCalibrationManual.Image = Properties.Resources.border_all;
            mnuLensCalibrationNone.Image = Properties.Resources.null_symbol_16;
            mnuLensCalibrationOpen.Click += mnuLensCalibrationOpen_OnClick;
            mnuLensCalibrationMode.Click += mnuLensCalibrationMode_OnClick;
            mnuLensCalibrationManual.Click += mnuLensCalibrationManual_OnClick;
            mnuLensCalibrationNone.Click += mnuLensCalibrationNone_OnClick;

            BuildLensCalibrationMenu();

            mnuCoordinateSystem.Image = Properties.Resources.coordinate_axis;
            mnuCoordinateSystem.Click += mnuCoordinateSystem_OnClick;
            mnuCoordinateSystem.MergeAction = MergeAction.Append;

            mnuCalibrationValidation.Image = Properties.Resources.ruler_triangle;
            mnuCalibrationValidation.Click += mnuCalibrationValidation_OnClick;
            mnuCalibrationValidation.MergeAction = MergeAction.Append;

            mnuScatterDiagram.Image = Properties.Resources.scatter_plot_16;
            mnuScatterDiagram.Click += mnuScatterDiagram_OnClick;
            mnuScatterDiagram.MergeAction = MergeAction.Append;

            mnuLinearKinematics.Image = Properties.Resources.plot_16;
            mnuLinearKinematics.Click += mnuLinearKinematics_OnClick;
            mnuLinearKinematics.MergeAction = MergeAction.Append;

            mnuAngularKinematics.Image = Properties.Resources.sine_16;
            mnuAngularKinematics.Click += mnuAngularKinematics_OnClick;
            mnuAngularKinematics.MergeAction = MergeAction.Append;

            mnuAngleAngleDiagram.Image = Properties.Resources.plot_16;
            mnuAngleAngleDiagram.Click += mnuAngleAngleDiagram_OnClick;
            mnuAngleAngleDiagram.MergeAction = MergeAction.Append;

            mnuSwimAnalysis.Image = Properties.Resources.plot_16;
            mnuSwimAnalysis.Click += mnuSwimAnalysis_OnClick;
            mnuSwimAnalysis.MergeAction = MergeAction.Append;

            mnuCatchTools.DropDownItems.AddRange(new ToolStripItem[] {
                mnuImportImage,
                mnuBackground,
                mnuTestGrid,
                new ToolStripSeparator(),
                mnuTimeCalibration,
                mnuCoordinateSystem,
                mnuLensCalibration,
                mnuCalibrationValidation,
                new ToolStripSeparator(),
                mnuScatterDiagram,
                mnuLinearKinematics,
                mnuAngularKinematics,
                mnuAngleAngleDiagram,
                new ToolStripSeparator(),
                mnuSwimAnalysis
            });

            #endregion

            #region Options
            ToolStripMenuItem mnuCatchOptions = new ToolStripMenuItem();
            mnuCatchOptions.MergeIndex = 7;
            mnuCatchOptions.MergeAction = MergeAction.MatchOnly;

            // Language     = 0
            // Time         = 1
            // Pointer      = 2
            // ----         = 3
            // Variables    = 4
            // ----         = 5
            // Preferences  = 6

            mnuVariables.Image = Properties.Capture.id3_16;
            mnuVariables.MergeIndex = 4;
            mnuVariables.MergeAction = MergeAction.Insert;
            mnuImportVariables.Image = Properties.Resources.folder;
            mnuImportVariables.Click += mnuImportVariables_OnClick;

            // It's possible that by this point the menu was already built,
            // if we imported a profile from the command line or preferences.
            // In that case the import menu is already there, if not we must add it.
            if (mnuVariables.DropDownItems.Count == 0)
            {
                mnuVariables.DropDownItems.Add(mnuImportVariables);
            }

            ToolStripItem[] subOptions = new ToolStripItem[] {
                mnuVariables,
            };
            
            mnuCatchOptions.DropDownItems.AddRange(subOptions);

            #endregion

            MenuStrip ThisMenu = new MenuStrip();
            ThisMenu.Items.AddRange(new ToolStripItem[] { 
                mnuCatchFile, mnuCatchEdit, mnuCatchScreens, mnuCatchImage, mnuCatchVideo, mnuCatchTools, mnuCatchOptions });
            ThisMenu.AllowMerge = true;

            ToolStripManager.Merge(ThisMenu, menu);

            RefreshCultureMenu();

            // (Swim 2.18.0) The menu of Kinovea Swim, laid out at the first RefreshUICulture (when all the modules are in it).
            SwimMainMenu.NameFields(this);
            swimMenu = new SwimMainMenu(menu as MenuStrip, new SwimMenuHost
            {
                OpenAnalysis = ShowSwimView,
                TakeUpAnalysis = TakeUpSwimAnalysis,
                BigScreensOn = () => bigScreens,
                CanBigScreens = () => playerScreens.Count() >= 2,
                SetBigScreens = on => BigScreens(on),
                ShowGroupMenu = () => ShowGroupMenu(null)
            });
        }

        public void ExtendToolBar(ToolStrip toolbar)
        {
            // Save
            toolSave.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolSave.Image = Properties.Resources.save_annotations;
            toolSave.Click += mnuSaveOnClick;

            toolToggleNavigationPane.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolToggleNavigationPane.Image = Properties.Resources.navigation_pane;
            toolToggleNavigationPane.Click += toolToggleNavigationPanel_Click;

            toolExplorer.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolExplorer.Image = Properties.Resources.file_browser;
            toolExplorer.Click += mnuExplorer_OnClick;

            toolOnePlayer.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolOnePlayer.Image = Properties.Resources.television;
            toolOnePlayer.Click += mnuOnePlayerOnClick;

            toolTwoPlayers.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolTwoPlayers.Image = Properties.Resources.dualplayback;
            toolTwoPlayers.Click += mnuTwoPlayersOnClick;

            toolOneCapture.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolOneCapture.Image = Properties.Resources.camera_video;
            toolOneCapture.Click += mnuOneCaptureOnClick;

            toolTwoCaptures.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolTwoCaptures.Image = Properties.Resources.dualcapture2;
            toolTwoCaptures.Click += mnuTwoCapturesOnClick;

            toolTwoMixed.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolTwoMixed.Image = Properties.Resources.dualmixed3;
            toolTwoMixed.Click += mnuTwoMixedOnClick;

            toolMorePlayers.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolMorePlayers.Image = GridIcon(5);
            toolThreePlayers.Image = GridIcon(3);
            toolThreePlayers.Click += (s, e) => SetPlayerScreenCount(3);
            toolFourPlayers.Image = GridIcon(4);
            toolFourPlayers.Click += (s, e) => SetPlayerScreenCount(4);
            toolFivePlayers.Image = GridIcon(5);
            toolFivePlayers.Click += (s, e) => SetPlayerScreenCount(5);
            toolMorePlayers.DropDownItems.AddRange(new ToolStripItem[] { toolThreePlayers, toolFourPlayers, toolFivePlayers });

            // (Swim 2.20.0) Three to five capture screens, and the GoPro cameras found by Bluetooth each in a screen.
            toolMoreCaptures.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolMoreCaptures.Image = GridIcon(5, true);
            toolThreeCaptures.Image = GridIcon(3, true);
            toolThreeCaptures.Click += (s, e) => SetCaptureScreenCount(3);
            toolFourCaptures.Image = GridIcon(4, true);
            toolFourCaptures.Click += (s, e) => SetCaptureScreenCount(4);
            toolFiveCaptures.Image = GridIcon(5, true);
            toolFiveCaptures.Click += (s, e) => SetCaptureScreenCount(5);
            toolGoProScreens.Image = Properties.Resources.camera_video;
            toolGoProScreens.Click += (s, e) => GoProsInScreens();
            toolMoreCaptures.DropDownItems.AddRange(new ToolStripItem[] { toolThreeCaptures, toolFourCaptures, toolFiveCaptures, new ToolStripSeparator(), toolGoProScreens });

            // Full screen: only the images of the screens, joined (F11 or Esc to come back), as View > Full screen.
            toolFullScreen.DisplayStyle = ToolStripItemDisplayStyle.Image;
            toolFullScreen.Image = Properties.Resources.expand_16;
            toolFullScreen.Click += (s, e) => NotificationCenter.RaiseFullScreenToggle();

            ToolStrip ts = new ToolStrip(new ToolStripItem[] {
                                            toolSave,
                                            new ToolStripSeparator(),
                                            toolToggleNavigationPane,
                                            new ToolStripSeparator(),
                                            toolExplorer,
                                            toolOnePlayer,
                                            toolTwoPlayers,
                                            toolMorePlayers,
                                            toolOneCapture,
                                            toolTwoCaptures,
                                            toolMoreCaptures,
                                            toolTwoMixed,
                                            new ToolStripSeparator(),
                                            toolFullScreen });

            ToolStripManager.Merge(ts, toolbar);

            SwimMainMenu.NameFields(this);
            if (swimMenu != null)
                swimMenu.SetToolbar(toolbar);
        }
        public void ExtendStatusBar(ToolStrip statusbar)
        {
            // Nothing at this level.
            // No sub modules.
        }
        public void ExtendUI()
        {
            // No sub modules.
        }

        /// <summary>
        /// Called after a change in preferences.
        /// </summary>
        public void RefreshUICulture()
        {
            // We may have changed the trigger source/parameters.
            audioInputLevelMonitor.Enabled = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.EnableAudioTrigger;
            audioInputLevelMonitor.Threshold = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.AudioTriggerThreshold;
            udpMonitor.Enabled = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.EnableUDPTrigger;
            udpMonitor.Port = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.UDPPort;
            if (captureScreens.Count() > 0)
            {
                if (audioInputLevelMonitor.Enabled)
                {
                    string id = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.AudioInputDevice;
                    audioInputLevelMonitor.Start(id);
                }

                if (udpMonitor.Enabled)
                {
                    int port = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.UDPPort;
                    udpMonitor.Start(port);
                }
            }

            // Local
            RefreshCultureMenu();
            OrganizeMenus();
            RefreshCultureToolbar();
            NotificationCenter.RaiseUpdateStatus();

            dualPlayer.RefreshUICulture();
            dualCapture.RefreshUICulture();
            view.RefreshUICulture();

            // Screens
            foreach (AbstractScreen screen in screenList)
                screen.RefreshUICulture();

            // (Swim 2.18.0) The menu of Kinovea Swim after the texts of Kinovea.
            if (swimMenu != null)
                swimMenu.Apply();
        }

        /// <summary>
        /// Close the screen manager and its components.
        /// Returns true if the closing was cancelled. This happens when there are unsaved changes and the user cancelled.
        /// </summary>
        public bool CloseSubModules()
        {
            // (Swim 2.25.0) A package for the coaches still being made in the background: asked first (closing stops it).
            if (!SwimAnalysisManager.CanCloseWithBackgroundPackages())
                return true;

            view.Closing = true;
            for(int i = screenList.Count - 1; i >= 0; i--)
            {
                screenList[i].BeforeClose();
                CloseFile(i);
                AfterSharedBufferChange();
            }

            bool cancelled = screenList.Count > 0;
            if (cancelled)
                view.Closing = false;

            return cancelled;
        }
        public void PreferencesUpdated()
        {
            RefreshUICulture();
        }
        #endregion

        #region Event handlers for screens
        private void Screen_Activated(object sender, EventArgs e)
        {
            AbstractScreen screen = sender as AbstractScreen;
            SetActiveScreen(screen);
        }
        private void Screen_LoadAnnotationsAsked(object sender, EventArgs e)
        {
            int index = IndexOfScreen(sender);
            if (index < 0)
                return;

            LoadAnnotations(index);
        }
        private void Screen_DualCommandReceived(object sender, EventArgs<HotkeyCommand> e)
        {
            // A screen has received a hotkey that must be handled at manager level.
            if (dualPlayer.Active)
                dualPlayer.ExecuteDualCommand(e.Value);
            else if (dualCapture.Active)
                dualCapture.ExecuteDualCommand(e.Value);
        }
        private void Screen_CloseAsked(object sender, EventArgs e)
        {
            AbstractScreen screen = sender as AbstractScreen;
            if (screen == null)
                return;

            // Reorganise screens.
            int index = screenList.IndexOf(screen);
            if (index < 0)
                return;

            CloseFile(index);

            AfterSharedBufferChange();
        }
        private void Player_OpenVideoAsked(object sender, EventArgs e)
        {
            string title = ScreenManagerLang.mnuOpenVideo;
            string filter = ScreenManagerLang.FileFilter_All + "|*.*";
            string filename = FilePicker.OpenVideo(title, filter);
            if (string.IsNullOrEmpty(filename))
                return;

            int index = Math.Max(0, IndexOfScreen(sender));
            NotificationCenter.RaiseLoadVideoAsked(filename, index);
        }
        private void Player_OpenReplayWatcherAsked(object sender, EventArgs<CaptureFolder> e)
        {
            // Replay watcher asked from the context menu in the player screen.
            // This ends up in FrameServerPlayer.Load(path) which can handle
            // capture folder id or normal paths.

            int index = Math.Max(0, IndexOfScreen(sender));
            
            // Start from the current screen descriptor if any. To get UI state.
            ScreenDescriptorPlayback sdp;
            if (sender is PlayerScreen ps)
            {
                sdp = (ScreenDescriptorPlayback)ps.GetScreenDescriptor();
            }
            else
            {
                sdp = new ScreenDescriptorPlayback();
            }

            string path = "";
            if (e.Value == null)
            {
                // Open a random folder on the file system.
                path = FilePicker.OpenReplayWatcher();
                if (string.IsNullOrEmpty(path))
                    return;

                // Add it to capture folders.
                CaptureFolder cf = PreferencesManager.CapturePreferences.AddCaptureFolder(path);
                sdp.FullPath = cf.Id.ToString();
                path = sdp.FullPath;

                // TODO: trigger preferences updated.
            }
            else
            {
                // Open a known capture folder.
                string id = e.Value.Id.ToString();
                CaptureFolder cf = FilesystemHelper.GetCaptureFolder(id);
                if (cf == null)
                {
                    log.ErrorFormat("Capture folder not found: \"{0}\"", id);
                    return;
                }

                sdp.FullPath = id;
                var context = DynamicPathResolver.BuildDateContext();
                path = DynamicPathResolver.Resolve(cf.Path, context);

                if (!FilesystemHelper.IsValidPath(path))
                {
                    log.ErrorFormat("Invalid capture folder path: \"{0}\"", path);
                    return;
                }

                // If the watched folder doesn't exist we create it.
                // This may happen when we have a dynamic path with a date and it's the first session of the day.
                // The capture screen would only create the folder on the first recording, it would be too late.
                // The watcher needs an actual folder to watch before the capture puts the recording in it.
                if (!Directory.Exists(path))
                {
                    log.DebugFormat("Replay watcher asked for a non-existent capture folder. Creating the folder on the file system.");
                    Directory.CreateDirectory(path);
                }

                path = sdp.FullPath;
            }
                
            sdp.IsReplayWatcher = true;
            sdp.Autoplay = true;
            sdp.Stretch = true;
            sdp.SpeedPercentage = PreferencesManager.PlayerPreferences.DefaultReplaySpeed;
            LoaderVideo.LoadVideoInScreen(this, path, index, sdp);
        }
        private void Player_Loaded(object sender, EventArgs e)
        {
            // We just received an event that one player screen finished loading.
            // For dual replay we can never really tell if this is the first or the last event of a dual recording,
            // or an isolated event.
            // Instead of trying to keep track of that we will check the creation dates of the files for 
            // auto-play of dual recordings. The other contexts don't need to auto-start.
            // The screens themselves know they are in dual replay context and won't auto-play.
            ResetSync();
            dualPlayer.CommitLaunchSettings();
            OrganizeMenus();
            NotificationCenter.RaiseUpdateStatus();

            // (Swim 2.25.0) The analysis of the screens after a package went to the background: it comes on the video loaded in the
            // place of the screen of the analysis, as on the video loaded in the same screen before.
            PlayerScreen loaded = sender as PlayerScreen;
            if (loaded != null && loaded.view != null && SwimAnalysisManager.Current != null)
                SwimAnalysisManager.Current.VideoLoadedIn(loaded.view, loaded.FrameServer);

            // (Swim 2.56.0) The bar of the clicks of the distances above a video of a recording with the motion sensor (any window).
            if (loaded != null && loaded.view != null)
                SwimClicksBar.VideoLoaded(loaded.view, loaded.FrameServer);
            return;
        }
        private void Player_SelectionChanged(object sender, EventArgs<bool> e)
        {
            ResetSync();
            OrganizeMenus();
        }
        private void Player_KVAImported(object sender, EventArgs e)
        {
            OrganizeMenus();
        }

        private void Player_FilterExited(object sender, EventArgs e)
        {
            OrganizeMenus();
        }

        private void Player_ResetAsked(object sender, EventArgs e)
        {
            // A screen was reset. (ex: a video was reloded in place).
            // We need to also reset all the sync states.
            ResetSync();
        }

        private void Player_DrawingAdded(object sender, EventArgs e)
        {
            // Make sure the export options are correctly enabled.
            OrganizeMenus();
        }

        private void Capture_CameraDiscoveryComplete(object sender, EventArgs<string> e)
        {
            // A capture screen has just completed its camera discovery,
            // either by finding and loading the camera or by timeout.
            // Tick off that camera from the list and stop the whole discovery process if we are done.
            if (camerasToDiscover.Contains(e.Value))
                camerasToDiscover.Remove(e.Value);

            if (camerasToDiscover.Count == 0)
                CameraTypeManager.StopDiscoveringCameras();
        }
        #endregion

        #region Common controls event handlers
        private void AddCommonControlsEventHandlers()
        {
            dualPlayer.View.SwapAsked += CCtrl_SwapAsked;
            dualCapture.View.SwapAsked += CCtrl_SwapAsked;
            dualPlayer.View.BigScreensAsked += (s, e) => BigScreens(!bigScreens);
            dualPlayer.View.GroupAsked += (s, e) => ShowGroupMenu(s as Control);

            // (Swim 2.27.0) The wall of cameras on or off.
            dualCapture.View.WallAsked += (s, e) =>
            {
                captureWallWanted = !captureWallWanted;
                OrganizeScreens();
            };
        }
        private void CCtrl_SwapAsked(object sender, EventArgs e)
        {
            mnuSwapScreensOnClick(null, EventArgs.Empty);
        }
        #endregion

        #region Public Methods
        public void SetActiveScreen(AbstractScreen screen)
        {
            if(screen == null )
                return;

            if (screen == activeScreen)
                return;

            if (screenList.Count == 1)
            {
                activeScreen = screen;
                OrganizeMenus();
            }
            else
            {
                activeScreen = screen;

                foreach (AbstractScreen s in screenList)
                    s.DisplayAsActiveScreen(s == screen);
                
                OrganizeMenus();
            }

            // (Swim 2.14.0) Several cameras of the same swimmer: the swim analysis follows the screen the analyst works on.
            PlayerScreen activePlayer = screen as PlayerScreen;
            if (activePlayer != null && activePlayer.FrameServer != null && SwimAnalysisManager.Current != null)
                SwimAnalysisManager.Current.ScreenActivated(activePlayer.view, activePlayer.FrameServer);
        }
        public void SetAllToInactive()
        {
            foreach (AbstractScreen screen in screenList)
                screen.DisplayAsActiveScreen(false);
        }
        public AbstractScreen GetScreenAt(int index)
        {
            return (index >= 0 && index < screenList.Count) ? screenList[index] : null;
        }

        public void RemoveFirstEmpty()
        {
            foreach (AbstractScreen screen in screenList)
            {
                if (screen.Full)
                    continue;

                RemoveScreen(screen);
                break;
            }

            AfterRemoveScreen();
        }
        public void RemoveScreen(AbstractScreen screen)
        {
            RemoveScreenEventHandlers(screen);

            screen.BeforeClose();
            screenList.Remove(screen);
            screen.AfterClose();

            AfterRemoveScreen();
        }
        private void AfterRemoveScreen()
        {
            if (screenList.Count > 0)
                SetActiveScreen(screenList[0]);
            else
                activeScreen = null;

            foreach (PlayerScreen p in playerScreens)
                p.Synched = false;

            IdentifyScreens();
        }

        public void SwapScreens()
        {
            if (screenList.Count != 2)
                return;

            AbstractScreen temp = screenList[0];
            screenList[0] = screenList[1];
            screenList[1] = temp;

            IdentifyScreens();
        }

        /// <summary>
        /// (Swim 2.14.0) Two screens change places (one dragged onto the other by its top row or its grip): their videos, their analyses,
        /// their group and their synchronisation go with them.
        /// </summary>
        public void SwapScreens(int first, int second)
        {
            if (first == second || first < 0 || second < 0 || first >= screenList.Count || second >= screenList.Count)
                return;

            AbstractScreen temp = screenList[first];
            screenList[first] = screenList[second];
            screenList[second] = temp;

            OrganizeScreens();
            OrganizeMenus();
            NotificationCenter.RaiseUpdateStatus();
            dualPlayer.ScreenOrderChanged(screenList);
            if (screenList[second] != null)
                SetActiveScreen(screenList[second]);
        }

        /// <summary>
        /// Make sure the screens know their index in the list.
        /// Should be called after any change to the screen list.
        /// </summary>
        private void IdentifyScreens()
        {
            for (int i = 0; i < screenList.Count; i++)
            {
                screenList[i].Identify(i);
                PlayerScreen player = screenList[i] as PlayerScreen;
                if (player != null && player.view != null)
                    player.view.SwimScreenNumber = i + 1;
            }
        }

        /// <summary>
        /// This is called after the screen list changed.
        /// </summary>
        public void OrganizeScreens()
        {
            IdentifyScreens();
            PlayerScreenUserInterface.PlayerScreenCount = Math.Max(1, playerScreens.Count());

            // (Swim 2.14.0) The group of screens keeps the screens still open with a video, in their order.
            UpdateSwimGroup(null, null);

            // Big screens only with two screens or more (the common controls drive them): one screen gets its controls back.
            if (bigScreens && playerScreens.Count() < 2)
            {
                bigScreens = false;
                view.SetBigScreens(false);
                dualPlayer.View.SetBigScreens(false);
                foreach (AbstractScreen screen in screenList)
                    screen.FullScreen(inFullScreen);
            }

            // Full screen (or big screens): a screen opened meanwhile also shows only its image.
            if (inFullScreen || bigScreens)
            {
                foreach (AbstractScreen screen in screenList)
                    screen.FullScreen(true);
            }

            // (Swim 2.27.0) The wall of cameras: two capture screens or more, and nothing else.
            bool wall = CaptureWallEligible();
            ApplyCaptureWall(wall);

            // (Swim 2.16.0) The panel of a group of screens in one more cell of the grid, when its graphics are shown there.
            view.SetSwimExtraCell(!wall && SwimAnalysisManager.Current != null ? SwimAnalysisManager.Current.GroupDashboardCell : null);
            view.OrganizeScreens(screenList);
            UpdateVideoFullScreen();
            UpdateVideoBigScreens();
            NotificationCenter.RaiseUpdateStatus();

            if (captureScreens.Count() == 0)
            {
                audioInputLevelMonitor.Stop();
                udpMonitor.Stop();
            }
            else
            {
                if (audioInputLevelMonitor.Enabled)
                {
                    string id = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.AudioInputDevice;
                    audioInputLevelMonitor.Start(id);
                }
                else
                {
                   audioInputLevelMonitor.Stop();
                }

                if (udpMonitor.Enabled)
                {
                    int port = PreferencesManager.CapturePreferences.CaptureAutomationConfiguration.UDPPort;
                    udpMonitor.Start(port);
                }
                else
                {
                    udpMonitor.Stop();
                }
            }

            // If we are in "Continue where you left off" mode, save immediately.
            // This is not strictly necessary as we will save on close but it helps 
            // the other windows get a more up to date state of this window.
            // We must only do this if we are not in the process of closing though
            // otherwise we always save an empty state as this also runs *after* the screens are closed.
            if (WindowManager.ActiveWindow.StartupMode == WindowStartupMode.Continue &&
                !autoLaunchInProgress && 
                !view.Closing)
            {
                var descriptors = GetScreenDescriptors();
                WindowManager.ActiveWindow.ReplaceScreens(descriptors);
                WindowManager.SaveActiveWindow();
            }
        }

        /// <summary>
        /// Get the current status string for the status bar.
        /// </summary>
        public string GetStatus()
        {
            // (Swim 2.25.0) Asked from another thread than the one of the window, its texts would follow the language of that thread:
            // written down (a few times, with where it came from) and asked again on the thread of the window.
            if (view != null && view.IsHandleCreated && view.InvokeRequired)
            {
                if (statusOffThread < 3)
                {
                    statusOffThread++;
                    log.WarnFormat("The status of the screens asked from the thread {0}.{1}{2}", Thread.CurrentThread.ManagedThreadId, Environment.NewLine, Environment.StackTrace);
                }

                if (!statusAgainPending)
                {
                    statusAgainPending = true;
                    try
                    {
                        view.BeginInvoke((Action)(() =>
                        {
                            statusAgainPending = false;
                            NotificationCenter.RaiseUpdateStatus();
                        }));
                    }
                    catch (InvalidOperationException)
                    {
                        // The window is closing.
                        statusAgainPending = false;
                    }
                }
            }

            String statusString = "";
            switch(screenList.Count)
            {
                case 0:
                    statusString = view.GetBrowserStatusString();
                    break;
                case 1:
                    statusString = screenList[0].Status;
                    break;
                default:
                    statusString = string.Join(" | ", screenList.Select(s => s.Status));
                    break;
            }

            return statusString;
        }
        public void OrganizeCommonControls()
        {
            dualPlayer.ScreenListChanged(screenList);
            dualCapture.ScreenListChanged(screenList);

            if (screenList.Count == 2)
            {
                Pair<Type, Type> types = new Pair<Type, Type>(screenList[0].GetType(), screenList[1].GetType());
                bool show = types.First == types.Second;
                view.ShowCommonControls(show, types, dualPlayer.View, dualCapture.View);
                canShowCommonControls = show;
            }
            else if (screenList.Count > 2 && screenList.All(s => s is PlayerScreen))
            {
                // Grid of player screens: the common controls drive all of them.
                Pair<Type, Type> types = new Pair<Type, Type>(typeof(PlayerScreen), typeof(PlayerScreen));
                view.ShowCommonControls(true, types, dualPlayer.View, dualCapture.View);
                canShowCommonControls = true;
            }
            else if (screenList.Count > 2 && screenList.All(s => s is CaptureScreen))
            {
                // (Swim 2.20.0) Grid of capture screens: the common controls start, stop and pause all the cameras together.
                Pair<Type, Type> types = new Pair<Type, Type>(typeof(CaptureScreen), typeof(CaptureScreen));
                view.ShowCommonControls(true, types, dualPlayer.View, dualCapture.View);
                canShowCommonControls = true;
            }
            else
            {
                view.ShowCommonControls(false, null, null, null);
                canShowCommonControls = false;
            }
        }
        public void AfterSharedBufferChange()
        {
            // The screen list has changed and involve capture screens.
            // Update their shared state to trigger a memory buffer reset.
            // (Swim 2.20.0) The memory of the delay buffers is shared by all the screens of the window (up to five).
            foreach (CaptureScreen screen in captureScreens)
                screen.SetShareCount(screenList.Count);
        }
        /// <summary>
        /// Full screen of the window (F11, View > Full screen, the button of the toolbar, Escape on a screen to leave it):
        /// only the images of the screens, joined edge to edge; leaving it puts everything back as it was.
        /// </summary>
        public void FullScreen(bool fullScreen)
        {
            inFullScreen = fullScreen;
            view.SetFullScreen(fullScreen);

            // (Swim 2.26.0) The panel of the digital assistant leaves the full screen to the screens (and comes back after it).
            if (swimMenu != null)
                swimMenu.SetFullScreen(fullScreen);

            foreach (AbstractScreen screen in screenList)
                screen.FullScreen(fullScreen || bigScreens);

            // The screens in the grid without gaps, or back in their places.
            if (screenList.Count > 0)
                view.OrganizeScreens(screenList);

            UpdateVideoFullScreen();
            UpdateVideoBigScreens();
        }

        /// <summary>
        /// (Swim 2.14.0) Big screens on or off (the button of the common controls): with two screens or more each shows only its image,
        /// the common controls stay and drive them, the screens are arranged so that the videos are as big as they can be.
        /// </summary>
        public void BigScreens(bool on)
        {
            if (on && playerScreens.Count() < 2)
                on = false;

            bigScreens = on;
            view.SetBigScreens(on);
            dualPlayer.View.SetBigScreens(on);
            foreach (AbstractScreen screen in screenList)
                screen.FullScreen(inFullScreen || on);

            if (screenList.Count > 0)
                view.OrganizeScreens(screenList);

            UpdateVideoBigScreens();
        }

        #region Swim: wall of cameras (2.27.0)
        /// <summary>
        /// The screens make a wall of cameras: asked for, two capture screens or more and nothing else, none with a camera that records
        /// on its own card (a GoPro keeps its buttons on its screen).
        /// </summary>
        private bool CaptureWallEligible()
        {
            return captureWallWanted && screenList.Count >= 2 && screenList.All(s => s is CaptureScreen) && !captureScreens.Any(s => s.RecordsOnCamera);
        }

        /// <summary>The wall of cameras on or off: each capture screen with its place on the wall, the live panel, the button of the wall.</summary>
        private void ApplyCaptureWall(bool wall)
        {
            if (wall && swimLivePanel == null)
            {
                swimLivePanel = new SwimLivePanel();
                swimLivePanel.SetProvider(() => captureScreens.Select(s => s.SwimWallState()).ToList());
            }

            if (wall && swimReport == null)
            {
                swimReport = new SwimAttemptReport();
                swimReport.BackAsked += () => SwimLiveAttempts.ShowReport(false);
                swimReport.ClearAsked += () => SwimLiveAttempts.Clear();
            }

            int number = 0;
            foreach (AbstractScreen screen in screenList)
            {
                number++;
                CaptureScreen capture = screen as CaptureScreen;
                if (capture != null)
                    capture.SwimWall(wall, number, screenList.Count);
            }

            if (wall != captureWallActive)
                log.DebugFormat("Wall of cameras {0} ({1} screens).", wall ? "on" : "off", screenList.Count);

            captureWallActive = wall;
            view.SetCaptureWall(wall, wall ? swimLivePanel : null, wall ? swimReport : null);
            view.ShowWallReport(wall && SwimLiveAttempts.Report);
            bool available = screenList.Count >= 2 && screenList.All(s => s is CaptureScreen);
            dualCapture.View.SetWall(captureWallWanted, available, screenList.Count == 2);
        }

        /// <summary>(2.28.0) The attempts changed, or their report is asked for or put away: the report over the wall shown or hidden.</summary>
        private void SwimAttemptsChanged()
        {
            if (view == null || view.IsDisposed || !view.IsHandleCreated)
                return;

            try
            {
                view.BeginInvoke((Action)(() =>
                {
                    if (view.IsDisposed)
                        return;

                    view.ShowWallReport(captureWallActive && SwimLiveAttempts.Report);
                    if (swimReport != null)
                        swimReport.Invalidate();
                }));
            }
            catch (InvalidOperationException)
            {
                // The window is closing.
            }
        }

        /// <summary>A screen got or lost a camera that records on its own card: the screens are organized again if the wall changes.</summary>
        private void SwimCaptureWallRecheck()
        {
            if (view == null || view.IsDisposed || !view.IsHandleCreated)
                return;

            try
            {
                view.BeginInvoke((Action)(() =>
                {
                    if (!view.IsDisposed && CaptureWallEligible() != captureWallActive)
                        OrganizeScreens();
                }));
            }
            catch (InvalidOperationException)
            {
                // The window is closing.
            }
        }
        #endregion

        #region Swim: group of screens (2.14.0)
        /// <summary>
        /// The menu of the button «Ομάδα» of the common controls: the screens with a video (checked: in the group), all, none, and the
        /// screen whose video keeps the analysis of the group. It stays open while screens are checked; each change applies at once.
        /// </summary>
        private void ShowGroupMenu(Control button)
        {
            List<PlayerScreen> players = screenList.OfType<PlayerScreen>().Where(p => p.Full).ToList();
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowCheckMargin = true;
            menu.ShowImageMargin = false;
            menu.Closing += (s, e) =>
            {
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked)
                    e.Cancel = true;
            };
            menu.Closed += (s, e) => BeginInvokeDispose(menu);

            ToolStripLabel title = new ToolStripLabel(SwimLang.T("Ομάδα: οι οθόνες του ίδιου αγώνα (άλλες κάμερες)"));
            title.Font = new Font(menu.Font, FontStyle.Bold);
            menu.Items.Add(title);

            if (players.Count < 2)
            {
                menu.Items.Add(new ToolStripLabel(SwimLang.T("Χρειάζονται δύο οθόνες ή περισσότερες με βίντεο.")) { Enabled = false });
            }
            else
            {
                List<ToolStripMenuItem> screenItems = new List<ToolStripMenuItem>();
                foreach (PlayerScreen p in players)
                {
                    PlayerScreen screen = p;
                    string file = Path.GetFileName(screen.FilePath ?? "");
                    ToolStripMenuItem item = new ToolStripMenuItem(string.Format(System.Globalization.CultureInfo.InvariantCulture, SwimLang.T("Οθόνη {0}"), screenList.IndexOf(screen) + 1) +
                        (string.IsNullOrEmpty(file) ? "" : "  ·  " + file));
                    item.Checked = VideoScreenGroup.Members.Contains(screen.view);
                    item.Click += (s, e) =>
                    {
                        item.Checked = !item.Checked;
                        ApplyGroupMenu(players, screenItems, null);
                    };
                    screenItems.Add(item);
                    menu.Items.Add(item);
                }

                menu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem all = new ToolStripMenuItem(SwimLang.T("Όλες οι οθόνες"));
                all.Click += (s, e) =>
                {
                    foreach (ToolStripMenuItem i in screenItems)
                        i.Checked = true;
                    ApplyGroupMenu(players, screenItems, null);
                };
                menu.Items.Add(all);
                ToolStripMenuItem none = new ToolStripMenuItem(SwimLang.T("Χωρίς ομάδα (κάθε οθόνη η δική της ανάλυση)"));
                none.Click += (s, e) =>
                {
                    foreach (ToolStripMenuItem i in screenItems)
                        i.Checked = false;
                    ApplyGroupMenu(players, screenItems, null);
                };
                menu.Items.Add(none);

                // The screen whose video keeps the race of the group.
                ToolStripMenuItem leadMenu = new ToolStripMenuItem(SwimLang.T("Η ανάλυση της ομάδας στο βίντεο της"));
                leadMenu.DropDownOpening += (s, e) =>
                {
                    leadMenu.DropDownItems.Clear();
                    foreach (PlayerScreen p in players)
                    {
                        PlayerScreen screen = p;
                        if (!VideoScreenGroup.Members.Contains(screen.view))
                            continue;
                        ToolStripMenuItem choice = new ToolStripMenuItem(string.Format(System.Globalization.CultureInfo.InvariantCulture, SwimLang.T("Οθόνη {0}"), screenList.IndexOf(screen) + 1));
                        choice.Checked = VideoScreenGroup.Lead == screen.view;
                        choice.Click += (s2, e2) => ApplyGroupMenu(players, screenItems, screen.view);
                        leadMenu.DropDownItems.Add(choice);
                    }
                };
                leadMenu.DropDownItems.Add(new ToolStripMenuItem("…"));
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(leadMenu);
                ToolStripLabel hint = new ToolStripLabel(SwimLang.T("Πρώτα συγχρονισμός στο σήμα εκκίνησης."));
                hint.Enabled = false;
                menu.Items.Add(hint);

                // (2.14.1) The screens lined up by what their cameras heard.
                ToolStripMenuItem bySound = new ToolStripMenuItem(SwimLang.T("Συγχρονισμός από τον ήχο"));
                bySound.ToolTipText = SwimLang.T("Οι οθόνες της ομάδας (χωρίς ομάδα: όλες) ευθυγραμμίζονται με την οθόνη της ανάλυσης από όσα άκουσαν όλες οι κάμερες (σφυρίχτρες, σήμα εκκίνησης, φωνές, πιτσιλιές).");
                bySound.Click += (s, e) =>
                {
                    menu.Close(ToolStripDropDownCloseReason.CloseCalled);
                    if (view != null && view.IsHandleCreated)
                        view.BeginInvoke((Action)SyncBySound);
                    else
                        SyncBySound();
                };
                menu.Items.Add(bySound);

                // (2.23.0) Where each camera of the group films from (out of the water, in the water): the snapshot of each event of a
                // start or a turn takes the picture of the camera that shows it.
                if (SwimAnalysisManager.Current != null)
                {
                    ToolStripMenuItem cameras = new ToolStripMenuItem(SwimLang.T("Κάμερες της ομάδας (στιγμιότυπα)…"));
                    cameras.ToolTipText = SwimLang.T("Από πού γράφει κάθε κάμερα της ομάδας (έξω από το νερό, μέσα στο νερό): το στιγμιότυπο κάθε γεγονότος παίρνει την εικόνα της κάμερας που το δείχνει.");
                    cameras.Click += (s, e) =>
                    {
                        menu.Close(ToolStripDropDownCloseReason.CloseCalled);
                        Action edit = () =>
                        {
                            if (SwimAnalysisManager.Current != null)
                                SwimAnalysisManager.Current.EditGroupCameras();
                        };
                        if (view != null && view.IsHandleCreated)
                            view.BeginInvoke(edit);
                        else
                            edit();
                    };
                    menu.Items.Add(cameras);
                }
            }

            if (button != null && !button.IsDisposed)
                menu.Show(button, new Point(button.Width, 0), ToolStripDropDownDirection.AboveLeft);
            else
                menu.Show(Cursor.Position);
        }

        private void BeginInvokeDispose(ContextMenuStrip menu)
        {
            try
            {
                if (view != null && view.IsHandleCreated)
                    view.BeginInvoke((Action)(() => menu.Dispose()));
                else
                    menu.Dispose();
            }
            catch (Exception e)
            {
                log.Error("Error while closing the menu of the group of screens.", e);
            }
        }

        #region Swim: screens synchronized by their sound
        private sealed class SoundSyncJob
        {
            public PlayerScreen Screen;
            public string Path;
            public double From;
            public double Seconds;
            public SwimSoundMatch Match;
            public bool NoSound;
        }

        /// <summary>
        /// (Swim 2.14.1) The screens of the group (without a group: all the screens with a video) lined up by their sound with the screen
        /// of the group's analysis (else the screen of the swim analysis, else the active screen): what every camera heard of the pool
        /// (whistles, the start signal, voices, splashes) gives the difference of their clocks (SwimSoundSync). A screen whose sound does
        /// not match (an underwater camera that hears only the water) is told and kept as it was.
        /// </summary>
        private void SyncBySound()
        {
            List<PlayerScreen> players = screenList.OfType<PlayerScreen>().Where(p => p.Full && p.view != null && !p.view.IsDisposed).ToList();
            if (players.Count < 2)
                return;

            List<PlayerScreen> scope = VideoScreenGroup.Active ? players.Where(p => VideoScreenGroup.Contains(p.view)).ToList() : players;
            if (scope.Count < 2)
                scope = players;

            PlayerScreenUserInterface analysis = SwimAnalysisManager.Current != null ? SwimAnalysisManager.Current.AnalysisScreen : null;
            PlayerScreen reference = scope.FirstOrDefault(p => VideoScreenGroup.Active && p.view == VideoScreenGroup.Lead)
                ?? scope.FirstOrDefault(p => analysis != null && p.view == analysis)
                ?? scope.FirstOrDefault(p => p == activeScreen)
                ?? scope[0];

            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            string title = SwimLang.T("Συγχρονισμός από τον ήχο");
            Func<PlayerScreen, int> number = p => screenList.IndexOf(p) + 1;
            string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            double refFrom, refSeconds;
            if (!File.Exists(ffmpeg) || string.IsNullOrEmpty(reference.FilePath) || !File.Exists(reference.FilePath) || !reference.view.SwimSoundZone(out refFrom, out refSeconds))
            {
                MessageBox.Show(string.Format(ci, SwimLang.T("Η οθόνη {0} (η αναφορά) δεν έχει ήχο σε πραγματικό χρόνο: ο συγχρονισμός από τον ήχο δεν γίνεται."), number(reference)),
                    title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            refSeconds = Math.Min(refSeconds, SwimSoundSync.MaxSeconds);
            string refPath = reference.FilePath;
            List<string> lines = new List<string>();
            List<SoundSyncJob> jobs = new List<SoundSyncJob>();
            foreach (PlayerScreen p in scope)
            {
                if (p == reference)
                    continue;
                double from, seconds;
                if (string.IsNullOrEmpty(p.FilePath) || !File.Exists(p.FilePath) || !p.view.SwimSoundZone(out from, out seconds))
                {
                    lines.Add(string.Format(ci, SwimLang.T("Οθόνη {0}: αργή κίνηση (high speed), ο ήχος της δεν είναι σε πραγματικό χρόνο: συγχρόνισέ τη με το χέρι."), number(p)));
                    continue;
                }

                jobs.Add(new SoundSyncJob { Screen = p, Path = p.FilePath, From = from, Seconds = Math.Min(seconds, SwimSoundSync.MaxSeconds) });
            }

            bool refSilent = false, cancelled = false;
            Exception error = null;
            if (jobs.Count > 0)
            {
                using (CancellationTokenSource stop = new CancellationTokenSource())
                using (BackgroundWorker worker = new BackgroundWorker { WorkerReportsProgress = true })
                using (FormProgressBar progress = new FormProgressBar(true))
                {
                    progress.Text = title;
                    progress.CancelAsked += (s, e) =>
                    {
                        cancelled = true;
                        stop.Cancel();
                    };
                    worker.ProgressChanged += (s, e) => progress.Update(e.ProgressPercentage, 100, true);
                    worker.DoWork += (s, e) =>
                    {
                        BackgroundWorker w = (BackgroundWorker)s;
                        string err;
                        w.ReportProgress(5);
                        float[] a = SwimSoundSync.Half(SwimStartSound.Read(ffmpeg, refPath, refFrom, refSeconds, stop.Token, out err));
                        if (a == null)
                        {
                            refSilent = !stop.IsCancellationRequested;
                            return;
                        }

                        for (int i = 0; i < jobs.Count && !stop.IsCancellationRequested; i++)
                        {
                            w.ReportProgress((int)(10 + 90.0 * (i + 0.5) / jobs.Count));
                            float[] b = SwimSoundSync.Half(SwimStartSound.Read(ffmpeg, jobs[i].Path, jobs[i].From, jobs[i].Seconds, stop.Token, out err));
                            if (b == null)
                            {
                                jobs[i].NoSound = true;
                                continue;
                            }

                            jobs[i].Match = SwimSoundSync.Match(a, b, Math.Max(refSeconds, jobs[i].Seconds));
                            jobs[i].NoSound = jobs[i].Match == null;
                        }
                    };
                    worker.RunWorkerCompleted += (s, e) =>
                    {
                        error = e.Error;
                        progress.Close();
                    };
                    worker.RunWorkerAsync();
                    progress.ShowDialog();
                }
            }

            if (cancelled)
                return;

            if (error != null || refSilent)
            {
                if (error != null)
                    log.Error("The screens could not be synchronized by their sound.", error);
                MessageBox.Show(error != null ? SwimLang.T("Ο ήχος δεν διαβάστηκε: ") + error.Message :
                    string.Format(ci, SwimLang.T("Η οθόνη {0} (η αναφορά) δεν έχει ήχο σε πραγματικό χρόνο: ο συγχρονισμός από τον ήχο δεν γίνεται."), number(reference)),
                    title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // The time origin of the reference stays; each screen that matched gets the same moment of its own clock.
            double refOrigin = reference.view.SwimTimeOriginSeconds;
            Dictionary<PlayerScreen, long> origins = new Dictionary<PlayerScreen, long>();
            foreach (SoundSyncJob job in jobs)
            {
                if (job.NoSound)
                {
                    lines.Add(string.Format(ci, SwimLang.T("Οθόνη {0}: χωρίς ήχο: συγχρόνισέ τη με το χέρι."), number(job.Screen)));
                }
                else if (!job.Match.Reliable)
                {
                    log.DebugFormat(ci, "Sound sync of screen {0}: not reliable (lag {1:0.000} s, clarity {2:0.0}/{3:0.0}, spread {4:0.000}, check {5:0.000}).",
                        number(job.Screen), job.Match.LagSeconds, job.Match.Clarity, job.Match.ClarityHigh, job.Match.Spread, job.Match.Check);
                    lines.Add(string.Format(ci, SwimLang.T("Οθόνη {0}: ο ήχος της δεν ταιριάζει με της οθόνης {1} (π.χ. κάμερα κάτω από το νερό που ακούει μόνο το νερό): συγχρόνισέ τη με το χέρι."),
                        number(job.Screen), number(reference)));
                }
                else
                {
                    double offset = job.From - refFrom + job.Match.LagSeconds;
                    origins[job.Screen] = job.Screen.view.SwimLocalTimeAtSeconds(refOrigin + offset);
                    log.DebugFormat(ci, "Sound sync of screen {0} on screen {1}: {2:0.0000} s (clarity {3:0.0}/{4:0.0}, spread {5:0.000}, check {6:0.000}).",
                        number(job.Screen), number(reference), offset, job.Match.Clarity, job.Match.ClarityHigh, job.Match.Spread, job.Match.Check);
                    lines.Add(string.Format(ci, SwimLang.T("Οθόνη {0}: συγχρονίστηκε από τον ήχο (διαφορά {1} s από την οθόνη {2})."),
                        number(job.Screen), offset.ToString("+0.000;-0.000;0.000", ci), number(reference)));
                }
            }

            if (origins.Count > 0)
            {
                origins[reference] = reference.LocalTimeOriginPhysical;
                dualPlayer.SyncAt(origins, reference);
            }

            lines.Sort(StringComparer.Ordinal);
            if (origins.Count > 0)
                lines.Add(SwimLang.T("Ο ήχος φτάνει περίπου 3 ms αργότερα για κάθε μέτρο απόστασης: για κάμερες μακριά η μία από την άλλη, έλεγξε τη στιγμή του σήματος (το φως) και διόρθωσε με τον Συγχρονισμό."));
            int lined = origins.Count > 0 ? origins.Count - 1 : 0;
            MessageBox.Show(string.Join(Environment.NewLine, lines.ToArray()), title, MessageBoxButtons.OK,
                lined == scope.Count - 1 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        #endregion

        /// <summary>
        /// (Swim 2.14.1) The start signal marked on a screen of a synchronised group: the time origins of the group's screens move together
        /// (see DualPlayerController.ShiftOrigins). False otherwise.
        /// </summary>
        private bool SwimGroupStart(PlayerScreenUserInterface screen, long timestamp)
        {
            try
            {
                if (screen == null || !VideoScreenGroup.Active || !VideoScreenGroup.Contains(screen))
                    return false;

                List<PlayerScreen> members = screenList.OfType<PlayerScreen>().Where(p => p.view != null && VideoScreenGroup.Contains(p.view)).ToList();
                PlayerScreen marked = members.FirstOrDefault(p => p.view == screen);
                if (marked == null || !dualPlayer.ShiftOrigins(members, marked, screen.SwimLocalTime(timestamp)))
                    return false;

                foreach (PlayerScreen p in members)
                    p.view.SwimTimeOriginMoved();
                return true;
            }
            catch (Exception e)
            {
                log.Error("The time origins of the group could not be moved to the start.", e);
                return false;
            }
        }

        /// <summary>
        /// (Swim 2.23.0) The screen is tied to other screens by the synchronisation (DualPlayerController.IsTied): the snapshots of a
        /// group move such a screen to the moment of a mark for its picture; a screen that is not tied gives the frame it shows.
        /// </summary>
        private bool SwimGroupTied(PlayerScreenUserInterface screen)
        {
            try
            {
                PlayerScreen player = screenList.OfType<PlayerScreen>().FirstOrDefault(p => p.view == screen);
                return player != null && dualPlayer.IsTied(player);
            }
            catch (Exception e)
            {
                log.Error("Could not tell whether a screen is tied by the synchronisation.", e);
                return false;
            }
        }

        /// <summary>
        /// (Swim 2.16.1) The wheel on a screen of a group of screens: the screens of the group move together one frame forward (1) or back
        /// (-1), on the time of their synchronisation (DualPlayerController.StepGroup); not synchronised, each one frame of its own.
        /// False when the screen is not in a group (the wheel then moves that screen alone, as before).
        /// </summary>
        private bool SwimGroupStep(PlayerScreenUserInterface screen, int direction)
        {
            try
            {
                if (screen == null || direction == 0 || !VideoScreenGroup.Active || !VideoScreenGroup.Contains(screen))
                    return false;

                List<PlayerScreen> members = screenList.OfType<PlayerScreen>().Where(p => p.Full && p.view != null && !p.view.IsDisposed && VideoScreenGroup.Contains(p.view)).ToList();
                if (members.Count < 2 || !members.Any(p => p.view == screen))
                    return false;

                if (dualPlayer.StepGroup(members, direction))
                    return true;

                foreach (PlayerScreen p in members)
                {
                    if (direction > 0)
                        p.view.buttonGotoNext_Click(null, EventArgs.Empty);
                    else
                        p.view.buttonGotoPrevious_Click(null, EventArgs.Empty);
                }

                return true;
            }
            catch (Exception e)
            {
                log.Error("The screens of the group could not move together.", e);
                return false;
            }
        }

        // (Swim 2.16.1) What the playback bar of the full screen drives (kept while it is the same).
        private SwimPlaybackScreens swimPlaybackScreens;
        private SwimPlaybackScreen swimPlaybackScreen;

        /// <summary>
        /// (Swim 2.16.1) What the playback bar of the full screen drives now: the screens together when two or more are synchronised (as
        /// the common controls), else the screen with a video (the active one when there are more); null without a video.
        /// </summary>
        private ISwimPlayback SwimPlaybackNow()
        {
            if (dualPlayer.Active && dualPlayer.SwimSynching)
            {
                if (swimPlaybackScreens == null)
                    swimPlaybackScreens = new SwimPlaybackScreens(dualPlayer);
                return swimPlaybackScreens;
            }

            List<PlayerScreen> loaded = screenList.OfType<PlayerScreen>().Where(p => p.Full && p.view != null && !p.view.IsDisposed).ToList();
            if (loaded.Count == 0)
                return null;

            PlayerScreen active = activeScreen as PlayerScreen;
            PlayerScreen player = active != null && loaded.Contains(active) ? active : loaded[0];
            if (swimPlaybackScreen == null || swimPlaybackScreen.Player != player)
                swimPlaybackScreen = new SwimPlaybackScreen(player);
            return swimPlaybackScreen;
        }

        /// <summary>The group as the menu has it (its checked screens; the lead asked for, or kept).</summary>
        private void ApplyGroupMenu(List<PlayerScreen> players, List<ToolStripMenuItem> items, PlayerScreenUserInterface lead)
        {
            List<PlayerScreenUserInterface> members = new List<PlayerScreenUserInterface>();
            for (int i = 0; i < players.Count && i < items.Count; i++)
            {
                if (items[i].Checked && players[i].view != null && !players[i].view.IsDisposed)
                    members.Add(players[i].view);
            }

            UpdateSwimGroup(members, lead);
        }

        /// <summary>
        /// The group of screens (its screens in the order of the screens, those still open with a video): the given ones, or the ones it
        /// has (null). Its lead: the one asked for, else the one it had, else the screen of the swim analysis, else the first. The
        /// button of the group follows.
        /// </summary>
        private void UpdateSwimGroup(List<PlayerScreenUserInterface> members, PlayerScreenUserInterface lead)
        {
            List<PlayerScreenUserInterface> open = screenList.OfType<PlayerScreen>().Where(p => p.Full && p.view != null && !p.view.IsDisposed).Select(p => p.view).ToList();

            // (Swim 2.25.0) After a package went to the background with the screens of a group, the group comes back on the new screens
            // in their places as their videos are loaded (as it stayed on the same screens when their videos were replaced), with the
            // lead in the place of the lead. A group chosen by the analyst replaces it.
            if (members != null)
            {
                swimGroupWanted = null;
                swimGroupWantedLead = null;
            }
            else if (swimGroupWanted != null)
            {
                swimGroupWanted.RemoveAll(v => v == null || v.IsDisposed || !screenList.OfType<PlayerScreen>().Any(p => p.view == v));
                if (swimGroupWanted.Count < 2)
                {
                    swimGroupWanted = null;
                    swimGroupWantedLead = null;
                }
            }

            List<PlayerScreenUserInterface> wanted = members ?? swimGroupWanted ?? VideoScreenGroup.Members.ToList();
            List<PlayerScreenUserInterface> next = open.Where(v => wanted.Contains(v)).ToList();

            PlayerScreenUserInterface nextLead = lead;
            if (members == null && swimGroupWantedLead != null && next.Contains(swimGroupWantedLead))
                nextLead = swimGroupWantedLead;
            if (nextLead == null || !next.Contains(nextLead))
                nextLead = VideoScreenGroup.Lead;
            if (nextLead == null || !next.Contains(nextLead))
            {
                PlayerScreenUserInterface analysis = SwimAnalysisManager.Current != null ? SwimAnalysisManager.Current.AnalysisScreen : null;
                nextLead = analysis != null && next.Contains(analysis) ? analysis : null;
            }

            VideoScreenGroup.Set(next, nextLead);

            // (Swim 2.25.0) All the new screens of the group have their videos: the group is whole again, it goes on as any group.
            if (members == null && swimGroupWanted != null && swimGroupWanted.All(v => next.Contains(v)))
            {
                swimGroupWanted = null;
                swimGroupWantedLead = null;
            }

            if (VideoScreenGroup.Active)
            {
                string numbers = string.Join(", ", VideoScreenGroup.Members.Select(v => v.SwimScreenNumber).OrderBy(n => n).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                dualPlayer.View.SetGroup(true, SwimScreensIcons.GroupTip(numbers, VideoScreenGroup.Lead.SwimScreenNumber));
            }
            else
            {
                dualPlayer.View.SetGroup(false, SwimScreensIcons.GroupTip(null, 0));
            }
        }

        /// <summary>
        /// (Swim 2.25.0) The group of screens to make again on the new screens that took the places of the screens of a group whose package
        /// went to the background (null: none), and its lead.
        /// </summary>
        private List<PlayerScreenUserInterface> swimGroupWanted;
        private PlayerScreenUserInterface swimGroupWantedLead;

        /// <summary>(Swim 2.25.0) How many times the status was asked from another thread (written down at most three times).</summary>
        private int statusOffThread;

        /// <summary>(Swim 2.25.0) The status asked again on the thread of the window, not done yet.</summary>
        private volatile bool statusAgainPending;

        /// <summary>
        /// (Swim 2.25.0) The screens of these views are in the window and their drawings can leave it: Kinovea's question when a video
        /// is replaced in a screen whose drawings are not saved (save, leave them, cancel). False: a screen is not in the window, or cancelled.
        /// </summary>
        private bool SwimScreensKeep(List<PlayerScreenUserInterface> views)
        {
            if (views == null || views.Count == 0)
                return false;

            List<PlayerScreen> screens = screenList.OfType<PlayerScreen>().Where(p => p.view != null && views.Contains(p.view) && p.Full).ToList();
            if (screens.Count != views.Distinct().Count())
                return false;

            foreach (PlayerScreen p in screens)
            {
                if (!p.BeforeUnloadingAnnotations())
                    return false;
            }

            return true;
        }

        /// <summary>
        /// (Swim 2.25.0) The screens of these views leave the window as they are, with their videos, their drawings and their time origins
        /// (the package makes its video with them): their controls go into host (hidden, their handles kept: the graphics are drawn on
        /// their thread). A new empty screen takes the place of each, the group of screens comes back on the new ones as their videos are
        /// loaded. Returns each screen taken with the view of the new screen in its place (empty: none taken).
        /// </summary>
        private List<KeyValuePair<PlayerScreen, PlayerScreenUserInterface>> SwimScreensLend(List<PlayerScreenUserInterface> views, Control host)
        {
            List<KeyValuePair<PlayerScreen, PlayerScreenUserInterface>> taken = new List<KeyValuePair<PlayerScreen, PlayerScreenUserInterface>>();
            if (views == null || host == null)
                return taken;

            List<PlayerScreenUserInterface> groupBefore = VideoScreenGroup.Active ? VideoScreenGroup.Members.ToList() : new List<PlayerScreenUserInterface>();
            PlayerScreenUserInterface leadBefore = VideoScreenGroup.Active ? VideoScreenGroup.Lead : null;
            AbstractScreen nextActive = null;
            for (int i = 0; i < screenList.Count; i++)
            {
                PlayerScreen p = screenList[i] as PlayerScreen;
                if (p == null || p.view == null || !views.Contains(p.view))
                    continue;

                RemoveScreenEventHandlers(p);
                p.Loaded -= Player_Loaded;

                // Its view may still be synchronized with the other screens: the images it reports go nowhere now (the dual player
                // lets go of it below, and the screen forwards them without asking whether anyone listens).
                p.ImageChanged += (s, e) => { };
                PlayerScreen fresh = new PlayerScreen();
                fresh.RefreshUICulture();
                AddScreenEventHandlers(fresh);
                screenList[i] = fresh;
                if (p == activeScreen || nextActive == null)
                    nextActive = fresh;
                taken.Add(new KeyValuePair<PlayerScreen, PlayerScreenUserInterface>(p, fresh.view));
            }

            if (taken.Count == 0)
                return taken;

            // Out of the window as they are: the same size, not docked anymore.
            foreach (KeyValuePair<PlayerScreen, PlayerScreenUserInterface> kv in taken)
            {
                UserControl ui = kv.Key.UI;
                if (ui == null || ui.IsDisposed)
                    continue;
                Size size = ui.Size;
                ui.Dock = DockStyle.None;
                host.Controls.Add(ui);
                ui.Size = size;
            }

            // The group again on the new screens, with the lead in its place.
            List<PlayerScreenUserInterface> wanted = new List<PlayerScreenUserInterface>();
            foreach (PlayerScreenUserInterface m in groupBefore)
            {
                KeyValuePair<PlayerScreen, PlayerScreenUserInterface> kv = taken.FirstOrDefault(t => t.Key.view == m);
                if (kv.Key != null)
                    wanted.Add(kv.Value);
                else if (m != null && !m.IsDisposed)
                    wanted.Add(m);
            }

            KeyValuePair<PlayerScreen, PlayerScreenUserInterface> lead = taken.FirstOrDefault(t => t.Key.view == leadBefore);
            swimGroupWanted = wanted.Count >= 2 ? wanted : null;
            swimGroupWantedLead = swimGroupWanted == null ? null : (lead.Key != null ? lead.Value : leadBefore);

            activeScreen = null;
            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();
            SetActiveScreen(nextActive);
            NotificationCenter.RaiseUpdateStatus();
            return taken;
        }

        /// <summary>(Swim 2.25.0) The screens a package made its video with in the background closed (their videos given back), quietly.</summary>
        private void SwimLentScreensClose(List<PlayerScreen> screens)
        {
            if (screens == null)
                return;

            foreach (PlayerScreen p in screens)
            {
                try
                {
                    p.BeforeClose();
                    p.AfterClose();
                }
                catch (Exception e)
                {
                    log.Error("Could not close a screen of a package made in the background.", e);
                }
            }
        }
        #endregion

        /// <summary>Tells the swim analysis whether the screens show only their images in the window, then places the images again.</summary>
        private void UpdateVideoBigScreens()
        {
            bool active = bigScreens && !inFullScreen && screenList.Count > 1;
            if (VideoBigScreens.Active == active)
                return;

            VideoBigScreens.Set(active);
            foreach (AbstractScreen screen in screenList)
            {
                PlayerScreenUserInterface player = screen.UI as PlayerScreenUserInterface;
                if (player != null)
                    player.SwimLayoutChanged();
            }
        }

        /// <summary>
        /// Tells the swim analysis whether the videos are in full screen (VideoFullScreen: the window in full screen with
        /// at least one screen), once the layout is in place, then places the images again with its answer (its bars
        /// on the sides of the image, or none). On the UI thread, after a change of the full screen or of the screens.
        /// </summary>
        private void UpdateVideoFullScreen()
        {
            bool active = inFullScreen && screenList.Count > 0;
            if (VideoFullScreen.Active == active)
                return;

            VideoFullScreen.Set(active);
            foreach (AbstractScreen screen in screenList)
            {
                PlayerScreenUserInterface player = screen.UI as PlayerScreenUserInterface;
                if (player != null)
                    player.SwimLayoutChanged();
            }
        }
        public static void AlertInvalidFileName()
        {
            string msgTitle = ScreenManagerLang.Error_Capture_InvalidFile_Title;
            string msgText = ScreenManagerLang.Error_Capture_InvalidFile_Text.Replace("\\n", "\n");

            msgText += "\n";
            msgText += "\\ / : * ? ' < > %";

            MessageBox.Show(msgText, msgTitle, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
        }
        public static void AlertDirectoryNotCreated()
        {
            string msgTitle = ScreenManagerLang.Error_Capture_DirectoryNotCreated_Title;
            string msgText = ScreenManagerLang.Error_Capture_DirectoryNotCreated_Text.Replace("\\n", "\n");

            MessageBox.Show(msgText, msgTitle, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
        }

        public static void AlertCaptureFolderNotDefined()
        {
            string msgTitle = "Capture folder not defined";
            string msgText = "Select a capture folder from the drop down list in the lower left";
            MessageBox.Show(msgText, msgTitle, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
        }

        /// <summary>
        /// Ask all screens for an up to date screen descriptor.
        /// </summary>
        public List<IScreenDescriptor> GetScreenDescriptors()
        {
            List<IScreenDescriptor> screenDescriptors = new List<IScreenDescriptor>();
            foreach (var screen in screenList)
                screenDescriptors.Add(screen.GetScreenDescriptor());

            return screenDescriptors;
        }
        #endregion

        #region Menu organization
        public void OrganizeMenus()
        {
            DoOrganizeMenu();
        }
        private void DoOrganizeMenu()
        {
            // Enable / disable menus depending on state of active screen
            // and global screen configuration.

            #region Menus depending only on the state of the active screen
            bool activeScreenIsEmpty = false;
            if (activeScreen != null && screenList.Count > 0)
            {
                if(!activeScreen.Full)
                {
                    activeScreenIsEmpty = true;
                }
                else if (activeScreen is PlayerScreen)
                {
                    PlayerScreen player = activeScreen as PlayerScreen;

                    // 1. Video is loaded : save-able and analysis is loadable.

                    // File
                    mnuLoadAnnotations.Enabled = true;
                    mnuSave.Enabled = true;
                    mnuSaveAs.Enabled = true;
                    mnuUnloadAnnotations.Enabled = true;
                    mnuExportVideo.Enabled = true;
                    mnuExportImage.Enabled = true;
                    mnuExportSpreadsheet.Enabled = player.FrameServer.Metadata.HasVisibleData;
                    mnuExportDocument.Enabled = true;

                    ConfigureSaveMenu(activeScreen);
                        
                    // Edit
                    HistoryMenuManager.SwitchContext(activeScreen.HistoryStack);
                    ConfigureClipboardMenus(player);

                    // Image
                    mnuDeinterlace.Enabled = player.FrameServer.VideoReader.CanChangeDeinterlacing;
                    mnuMirror.Enabled = true;
                    mnuStabilization.Enabled = true;
                    mnuDeinterlace.Checked = player.Deinterlaced;
                    mnuMirror.Checked = activeScreen.Mirrored;

                    if (!player.IsSingleFrame)
                    {
                        ConfigureImageFormatMenus(activeScreen);
                        ConfigureImageRotationMenus(activeScreen);
                        ConfigureImageDemosaicingMenus(activeScreen);
                        ConfigureImageStabilizationMenus(activeScreen);
                    }
                    else
                    {
                        ConfigureImageFormatMenus(null);
                        ConfigureImageRotationMenus(null);
                        ConfigureImageDemosaicingMenus(null);
                        ConfigureImageStabilizationMenus(null);
                    }

                    // Video
                    ConfigureVideoFilterMenus(player);

                    // Tools
                    mnuImportImage.Enabled = true;
                    mnuBackground.Enabled = true;
                    mnuTestGrid.Enabled = true;
                    mnuTimeCalibration.Enabled = true;
                    mnuCoordinateSystem.Enabled = true;
                    mnuLensCalibration.Enabled = true;
                    ConfigureLensCalibrationMenus(player);
                    mnuCalibrationValidation.Enabled = true;
                    mnuScatterDiagram.Enabled = true;
                    mnuLinearKinematics.Enabled = true;
                    mnuAngularKinematics.Enabled = true;
                    mnuAngleAngleDiagram.Enabled = true;
                    mnuSwimAnalysis.Enabled = true;

                    mnuCoordinateSystem.Checked = activeScreen.CoordinateSystemVisible;
                    mnuTestGrid.Checked = activeScreen.TestGridVisible;

                    // Toolbar
                    toolSave.Enabled = true;
                }
                else if(activeScreen is CaptureScreen)
                {
                    CaptureScreen captureScreen = activeScreen as CaptureScreen;

                    // File
                    mnuLoadAnnotations.Enabled = true;
                    mnuSave.Enabled = true;
                    mnuSaveAs.Enabled = true;
                    mnuUnloadAnnotations.Enabled = true;

                    ConfigureSaveMenu(activeScreen);

                    mnuExportVideo.Enabled = false;
                    mnuExportImage.Enabled = false;
                    mnuExportSpreadsheet.Enabled = false;
                    mnuExportDocument.Enabled = false;

                    // Edit
                    HistoryMenuManager.SwitchContext(activeScreen.HistoryStack);
                    ConfigureClipboardMenus(activeScreen);

                    // Image
                    mnuDeinterlace.Enabled = false;
                    mnuMirror.Enabled = true;
                    mnuDeinterlace.Checked = false;
                    mnuMirror.Checked = activeScreen.Mirrored;

                    ConfigureImageFormatMenus(activeScreen);
                    ConfigureImageRotationMenus(activeScreen);
                    ConfigureImageDemosaicingMenus(activeScreen);
                    ConfigureImageStabilizationMenus(activeScreen);

                    // Video
                    ConfigureVideoFilterMenus(null);

                    // Tools
                    mnuImportImage.Enabled = false;
                    mnuBackground.Enabled = false;
                    mnuTestGrid.Enabled = true;
                    mnuTimeCalibration.Enabled = false;
                    mnuCoordinateSystem.Enabled = true;
                    mnuLensCalibration.Enabled = false;
                    mnuCalibrationValidation.Enabled = true;
                    mnuScatterDiagram.Enabled = false;
                    mnuLinearKinematics.Enabled = false;
                    mnuAngularKinematics.Enabled = false;
                    mnuAngleAngleDiagram.Enabled = false;
                    mnuSwimAnalysis.Enabled = false;

                    mnuCoordinateSystem.Checked = activeScreen.CoordinateSystemVisible;
                    mnuTestGrid.Checked = activeScreen.TestGridVisible;

                    // Toolbar
                    toolSave.Enabled = true;
                }
                else
                {
                    // KO ?
                    activeScreenIsEmpty = true;
                }
            }
            else
            {
                // No active screen. ( = no screens)
                activeScreenIsEmpty = true;
            }

            if (activeScreenIsEmpty)
            {
                // File
                mnuLoadAnnotations.Enabled = false;
                mnuSave.Enabled = false;
                mnuSaveAs.Enabled = false;
                mnuUnloadAnnotations.Enabled = false;
                mnuExportVideo.Enabled = false;
                mnuExportImage.Enabled = false;
                mnuExportSpreadsheet.Enabled = false;
                mnuExportDocument.Enabled = false;
                toolSave.Enabled = false;

                ConfigureSaveMenu(activeScreen);

                // Edit
                HistoryMenuManager.SwitchContext(null);
                ConfigureClipboardMenus(null);

                // Image
                mnuDeinterlace.Enabled = false;
                mnuDeinterlace.Checked = false;
                mnuMirror.Enabled = false;
                mnuMirror.Checked = false;
                mnuBackground.Enabled = false;
                ConfigureImageFormatMenus(null);
                ConfigureImageRotationMenus(null);
                ConfigureImageDemosaicingMenus(null);
                ConfigureImageStabilizationMenus(null);

                // Video
                ConfigureVideoFilterMenus(null);

                // Tools
                mnuTimeCalibration.Enabled = false;
                mnuImportImage.Enabled = false;
                mnuTestGrid.Enabled = false;
                mnuCoordinateSystem.Enabled = false;
                mnuLensCalibration.Enabled = false;
                mnuCalibrationValidation.Enabled = false;
                mnuScatterDiagram.Enabled = false;
                mnuLinearKinematics.Enabled = false;
                mnuAngularKinematics.Enabled = false;
                mnuAngleAngleDiagram.Enabled = false;
                mnuSwimAnalysis.Enabled = false;

                mnuCoordinateSystem.Checked = false;
                mnuTestGrid.Checked = false;
            }
            #endregion

            #region Menus depending on the specifc screen configuration
            // File
            mnuCloseFile.Visible  = false;
            mnuCloseFile.Enabled  = false;
            mnuCloseFile2.Visible = false;
            mnuCloseFile2.Enabled = false;
            string strClosingText = ScreenManagerLang.Generic_Close;

            bool hasNothingToClose = false;
            bool canSaveSideBySide = true;
            switch (screenList.Count)
            {
                case 0:
                    mnuToggleCommonCtrls.Enabled = false;
                    mnuVerticalLayout.Enabled = false;
                    mnuSwapScreens.Enabled = false;
                    hasNothingToClose = true;
                    canSaveSideBySide = false;
                    break;

                case 1:
                    mnuToggleCommonCtrls.Enabled = false;
                    mnuVerticalLayout.Enabled = false;
                    mnuSwapScreens.Enabled = false;
                    canSaveSideBySide = false;

                    if(!screenList[0].Full)
                    {
                        hasNothingToClose = true;
                    }
                    else if(screenList[0] is PlayerScreen)
                    {
                        // The only screen is a loaded PlayerScreen.
                        mnuCloseFile.Text = string.Format("{0} ({1})", strClosingText, ((PlayerScreen)screenList[0]).FileName);
                        mnuCloseFile.Enabled = true;
                        mnuCloseFile.Visible = true;

                        mnuCloseFile2.Visible = false;
                        mnuCloseFile2.Enabled = false;
                    }
                    else if(screenList[0] is CaptureScreen)
                    {
                        hasNothingToClose = true;
                    }
                    break;

                case 2:
                    mnuToggleCommonCtrls.Enabled = canShowCommonControls;
                    mnuVerticalLayout.Enabled = true;
                    mnuVerticalLayout.Checked = view.IsTopBottomLayout;
                    mnuSwapScreens.Enabled = true;

                    // Left Screen
                    if (screenList[0] is PlayerScreen)
                    {
                        if (screenList[0].Full)
                        {
                            hasNothingToClose = false;

                            mnuCloseFile.Text = string.Format("{0} ({1})", strClosingText, ((PlayerScreen)screenList[0]).FileName);
                            mnuCloseFile.Enabled = true;
                            mnuCloseFile.Visible = true;
                        }
                        else
                        {
                            // Left screen is an empty PlayerScreen.
                            // Global emptiness might be changed below.
                            hasNothingToClose = true;
                            canSaveSideBySide = false;
                        }
                    }
                    else if(screenList[0] is CaptureScreen)
                    {
                        // Global emptiness might be changed below.
                        hasNothingToClose = true;
                        canSaveSideBySide = false;
                    }

                    // Right Screen.
                    if (screenList[1] is PlayerScreen)
                    {
                        if (screenList[1].Full)
                        {
                            hasNothingToClose = false;
                            
                            mnuCloseFile2.Text = string.Format("{0} ({1})", strClosingText, ((PlayerScreen)screenList[1]).FileName);
                            mnuCloseFile2.Enabled = true;
                            mnuCloseFile2.Visible = true;
                        }
                        else
                        {
                            // Right screen is an empty player screen, nothing to do.
                            // The final value of hasNothingToClose stays at whatever the value was for the left screen.
                            canSaveSideBySide = false;
                        }
                    }
                    else if (screenList[1] is CaptureScreen)
                    {
                        // Right screen is a capture screen, nothing to do.
                        // The final value of hasNothingToClose stays at whatever the value was for the left screen.
                        canSaveSideBySide = false;
                    }
                    break;

                default:
                    // Grid of player screens: the close menu is for the active screen.
                    mnuToggleCommonCtrls.Enabled = canShowCommonControls;
                    mnuVerticalLayout.Enabled = false;
                    mnuSwapScreens.Enabled = false;
                    canSaveSideBySide = false;

                    PlayerScreen activePlayer = activeScreen as PlayerScreen;
                    if (activePlayer != null && activePlayer.Full)
                    {
                        hasNothingToClose = false;
                        mnuCloseFile.Text = string.Format("{0} ({1})", strClosingText, activePlayer.FileName);
                        mnuCloseFile.Enabled = true;
                        mnuCloseFile.Visible = true;
                    }
                    else
                    {
                        hasNothingToClose = true;
                    }
                    break;
            }

            if (hasNothingToClose)
            {
                // No screens or all screens are either capture or empty players.
                // Single menu visible but disabled.
                mnuCloseFile.Text = strClosingText;
                mnuCloseFile.Visible = true;
                mnuCloseFile.Enabled = false;
                mnuCloseFile2.Visible = false;
            }

            mnuExportImageSideBySide.Enabled = canSaveSideBySide;
            mnuExportVideoSideBySide.Enabled = canSaveSideBySide;

            #endregion

            BuildVariablesMenu();
        }

        /// <summary>
        /// Inject the name of the working KVA file in the Save menu.
        /// </summary>
        private void ConfigureSaveMenu(AbstractScreen screen)
        {
            if (screen == null || screen.Metadata == null || string.IsNullOrEmpty(screen.Metadata.LastKVAPath))
            {
                mnuSave.Text = ScreenManagerLang.Generic_SaveKVA;
                return;
            }

            mnuSave.Text = string.Format("{0} ({1})", 
                ScreenManagerLang.Generic_SaveKVA, 
                Path.GetFileName(screen.Metadata.LastKVAPath));
        }

        private void ConfigureVideoFilterMenus(PlayerScreen player)
        {
            bool hasVideo = player != null && player.Full;
            foreach(ToolStripMenuItem menu in filterMenus)
            {
                VideoFilterType filterType = (VideoFilterType)menu.Tag;
                menu.Visible = VideoFilterFactory.GetExperimental(filterType) ? Software.Experimental : true;
                menu.Enabled = hasVideo && (filterType == VideoFilterType.None || player.IsCaching);
                menu.Checked = hasVideo && player.ActiveVideoFilterType == filterType;
            }
        }
        
        private void ConfigureImageFormatMenus(AbstractScreen screen)
        {
            // Set the enable and check prop of the image formats menu according of current screen state.
            bool canChangeAspectRatio = screen != null && screen.Full && screen is PlayerScreen && ((PlayerScreen)screen).FrameServer.VideoReader.CanChangeAspectRatio;
            mnuAspectRatio.Enabled = canChangeAspectRatio;
            mnuAspectRatioAuto.Enabled = canChangeAspectRatio;
            mnuAspectRatioForce43.Enabled = canChangeAspectRatio;
            mnuAspectRatioForce169.Enabled = canChangeAspectRatio;

            if (!canChangeAspectRatio)
                return;

            mnuAspectRatioAuto.Checked = screen.AspectRatio == ImageAspectRatio.Auto;
            mnuAspectRatioForce43.Checked = screen.AspectRatio == ImageAspectRatio.Force43;
            mnuAspectRatioForce169.Checked = screen.AspectRatio == ImageAspectRatio.Force169;
        }
        
        private void ConfigureImageDemosaicingMenus(AbstractScreen screen)
        {
            bool canChangeDemosaicing = screen != null && screen.Full && screen is PlayerScreen && ((PlayerScreen)screen).FrameServer.VideoReader.CanChangeDemosaicing;
            mnuDemosaic.Enabled = canChangeDemosaicing;
            mnuDemosaicNone.Enabled = canChangeDemosaicing;
            mnuDemosaicRGGB.Enabled = canChangeDemosaicing;
            mnuDemosaicBGGR.Enabled = canChangeDemosaicing;
            mnuDemosaicGRBG.Enabled = canChangeDemosaicing;
            mnuDemosaicGBRG.Enabled = canChangeDemosaicing;

            if (!canChangeDemosaicing)
                return;

            mnuDemosaicNone.Checked = screen.Demosaicing == Demosaicing.None;
            mnuDemosaicRGGB.Checked = screen.Demosaicing == Demosaicing.RGGB;
            mnuDemosaicBGGR.Checked = screen.Demosaicing == Demosaicing.BGGR;
            mnuDemosaicGRBG.Checked = screen.Demosaicing == Demosaicing.GRBG;
            mnuDemosaicGBRG.Checked = screen.Demosaicing == Demosaicing.GBRG;
        }
        
        private void ConfigureImageRotationMenus(AbstractScreen screen)
        {
            bool screenIsFull = screen != null && screen.Full;
            bool playerCanChangeRotation = screenIsFull && screen is PlayerScreen && ((PlayerScreen)screen).FrameServer.VideoReader.CanChangeImageRotation;
            bool canChangeImageRotation = screenIsFull && (screen is CaptureScreen || playerCanChangeRotation);
            mnuRotation.Enabled = canChangeImageRotation;
            mnuRotation0.Enabled = canChangeImageRotation;
            mnuRotation90.Enabled = canChangeImageRotation;
            mnuRotation180.Enabled = canChangeImageRotation;
            mnuRotation270.Enabled = canChangeImageRotation;

            if (!canChangeImageRotation)
                return;

            mnuRotation0.Checked = screen.ImageRotation == ImageRotation.Rotate0;
            mnuRotation90.Checked = screen.ImageRotation == ImageRotation.Rotate90;
            mnuRotation180.Checked = screen.ImageRotation == ImageRotation.Rotate180;
            mnuRotation270.Checked = screen.ImageRotation == ImageRotation.Rotate270;
        }
        
        private void ConfigureImageStabilizationMenus(AbstractScreen screen)
        {

            bool canStabilize = screen != null && screen.Full && screen is PlayerScreen && ((PlayerScreen)screen).FrameServer.VideoReader.CanStabilize;
            mnuStabilization.Enabled = canStabilize;
            if (!canStabilize)
                return;

            // Rebuild the menu on the fly since it's dependent on the metadata content.
            mnuStabilization.DropDownItems.Clear();

            // Add available tracks to the sub-menu.
            var metadata = ((PlayerScreen)screen).FrameServer.Metadata;
            bool found = false;
            foreach (var track in metadata.Tracks())
            {
                // Add one track menu.
                ToolStripMenuItem mnuStabilizationTrack = new ToolStripMenuItem();
                mnuStabilizationTrack.Text = track.Name;
                mnuStabilizationTrack.Tag = track.Id;
                mnuStabilizationTrack.Click += mnuStabilizationTrack_OnClick;
                mnuStabilizationTrack.MergeAction = MergeAction.Append;

                if (metadata.StabilizationTrack == track.Id)
                {
                    mnuStabilizationTrack.Checked = true;
                    found = true;
                }

                // Add to parent.
                mnuStabilization.DropDownItems.Add(mnuStabilizationTrack);
            }

            if (mnuStabilization.DropDownItems.Count > 0)
            {
                // Add a separator and the menu entry to forget stabilization.
                mnuStabilization.DropDownItems.Add(new ToolStripSeparator());
                mnuStabilization.DropDownItems.Add(mnuStabilizationTrackNone);
                mnuStabilizationTrackNone.Checked = !found;
            }
            else
            {
                mnuStabilization.Enabled = false;
            }
        }

        private void ConfigureClipboardMenus(AbstractScreen screen)
        {
            if (screen is PlayerScreen)
            {
                PlayerScreen player = screen as PlayerScreen;
                bool canCutOrCopy = player.FrameServer.Metadata.HitDrawing != null && player.FrameServer.Metadata.HitDrawing.IsCopyPasteable;
                mnuCutDrawing.Enabled = canCutOrCopy;
                mnuCopyDrawing.Enabled = canCutOrCopy;
                if (!canCutOrCopy)
                {
                    mnuCutDrawing.Text = ScreenManagerLang.mnuCutDrawing;
                    mnuCopyDrawing.Text = ScreenManagerLang.mnuCopyDrawing;
                }
                else
                {
                    mnuCutDrawing.Text = string.Format("{0} ({1})", ScreenManagerLang.mnuCutDrawing, player.FrameServer.Metadata.HitDrawing.Name);
                    mnuCopyDrawing.Text = string.Format("{0} ({1})", ScreenManagerLang.mnuCopyDrawing, player.FrameServer.Metadata.HitDrawing.Name);
                }

                mnuPasteDrawing.Enabled = DrawingClipboard.HasContent;
                if (DrawingClipboard.HasContent)
                {
                    mnuPasteDrawing.Text = string.Format("{0} ({1})", ScreenManagerLang.mnuPasteDrawing, DrawingClipboard.Name);
                }
            }
            else
            {
                mnuCutDrawing.Enabled = false;
                mnuCopyDrawing.Enabled = false;
                mnuPasteDrawing.Enabled = false;
            }
        }

        private void ConfigureLensCalibrationMenus(PlayerScreen player)
        {
            // Note: the menu contains entries that are not calibration files,
            // like the menu for manual estimation, the menu for "None" or even separators.
            // We still treat them collectively and check for the "Tag" property
            // containing the filename if any. If other menus in this drop down ever
            // need to have a check or have a Tag containing a file name, we'll need
            // to identify them and ignore them.

            // Default state: all unchecked except "None".
            foreach (object m in mnuLensCalibration.DropDownItems)
            {
                ToolStripMenuItem item = m as ToolStripMenuItem;
                if (item != null)
                    item.Checked = false;
            }

            // Bail out if we don't have a lens calibration.
            DistortionParameters parameters = player?.FrameServer?.Metadata?.CalibrationHelper?.DistortionHelper?.Parameters;
            if (parameters == null)
            {
                mnuLensCalibrationNone.Checked = true;
                return;
            }

            // The parameters themselves may or may not come from a specific file.
            if (string.IsNullOrEmpty(parameters.Path))
            {
                mnuLensCalibrationNone.Checked = true;
                return;
            }

            // Special case for manual calibration. This is when we use the Manual estimation and 
            // the file isn't saved yet.
            if (parameters.Path == "::Manual")
            {
                mnuLensCalibrationManual.Checked = true;
                return;
            }
            
            // Otherwise see if there is a lens calibration menu corresponding to the currently loaded file.
            foreach (object m in mnuLensCalibration.DropDownItems)
            {
                ToolStripMenuItem item = m as ToolStripMenuItem;
                if (item == null)
                    continue;

                if ((string)item.Tag == parameters.Path)
                {
                    item.Checked = true;
                    break;
                }
            }
        }

        private void BuildLensCalibrationMenu()
        {
            mnuLensCalibration.DropDownItems.Clear();
            mnuLensCalibration.DropDownItems.Add(mnuLensCalibrationOpen);
            mnuLensCalibration.DropDownItems.Add(mnuLensCalibrationMode);
            mnuLensCalibration.DropDownItems.Add(mnuLensCalibrationManual);
            mnuLensCalibration.DropDownItems.Add(new ToolStripSeparator());
            int count = AddLensCalibrationMenus(Software.CameraCalibrationDirectory, mnuLensCalibration);
            if (count > 0)
                mnuLensCalibration.DropDownItems.Add(new ToolStripSeparator());

            mnuLensCalibration.DropDownItems.Add(mnuLensCalibrationNone);
        }

        /// <summary>
        /// Recursively browse the passed directory for lens calibration xml files.
        /// Adds sub-directories as drop-down menus and files as leaf menus.
        /// </summary>
        private int AddLensCalibrationMenus(string dir, ToolStripMenuItem menu)
        {
            if (!Directory.Exists(dir))
                return 0;

            int count = 0;
            
            // Loop sub directories.
            string[] subDirs = Directory.GetDirectories(dir);
            foreach (string subDir in subDirs)
            {
                // Create a menu
                ToolStripMenuItem mnuSubDir = new ToolStripMenuItem();
                mnuSubDir.Text = Path.GetFileName(subDir);
                mnuSubDir.Image = Properties.Resources.folder;
                mnuSubDir.MergeAction = MergeAction.Append;

                // Build sub tree.
                AddLensCalibrationMenus(subDir, mnuSubDir);

                // Add to parent if non-empty.
                if (mnuSubDir.HasDropDownItems)
                {
                    menu.DropDownItems.Add(mnuSubDir);
                    count += mnuSubDir.DropDownItems.Count;
                }
            }

            // Loop files within the sub directory.
            foreach (string file in Directory.GetFiles(dir))
            {
                if (!Path.GetExtension(file).ToLower().Equals(".xml"))
                    continue;

                // Create a menu. 
                ToolStripMenuItem mnuLensCalibrationFile = new ToolStripMenuItem();
                mnuLensCalibrationFile.Text = Path.GetFileNameWithoutExtension(file);
                mnuLensCalibrationFile.Tag = file;
                mnuLensCalibrationFile.Image = Properties.Resources.vector;
                mnuLensCalibrationFile.Click += mnuLensCalibrationFile_OnClick;
                mnuLensCalibrationFile.MergeAction = MergeAction.Append;

                // Add to parent.
                menu.DropDownItems.Add(mnuLensCalibrationFile);
                count++;
            }

            return count;
        }

        private bool ImportLensCalibration(string xmlFile)
        {
            PlayerScreen player = activeScreen as PlayerScreen;
            if (player == null || !player.FrameServer.Loaded)
                return false;

            var calibHelper = player.FrameServer.Metadata.CalibrationHelper;
            DistortionParameters dp = DistortionImporterKinovea.Import(xmlFile, calibHelper.ImageSize);
            bool loaded = dp != null;
            if (loaded)
            {
                calibHelper.DistortionHelper.Initialize(dp, calibHelper.ImageSize);
                calibHelper.AfterDistortionUpdated();
                player.RefreshImage();
            }

            ConfigureLensCalibrationMenus(player);
            return loaded;
        }

        /// <summary>
        /// Rebuild the whole variables menu. 
        /// This should be done after files are added or changed externally.
        /// Does not reset the current active profile.
        /// </summary>
        private void BuildVariablesMenu()
        {
            mnuVariables.DropDownItems.Clear();
            mnuVariables.DropDownItems.Add(mnuImportVariables);

            // Bail out if there are no variables.
            if (VariablesRepository.VariableTables.Count == 0)
            {
                return;
            }

            mnuVariables.DropDownItems.Add(new ToolStripSeparator());

            foreach (var pair in VariablesRepository.VariableTables)
            {
                // Add a menu for the table.
                var mnuTable = new ToolStripMenuItem();
                mnuTable.Text = pair.Key;
                mnuTable.Tag = pair.Value;

                mnuVariables.DropDownItems.Add(mnuTable);
                VariableTable table = pair.Value;

                // TODO: it's not clear if the next/previous menus are useful or risky.
                // It's probably always better to let the user explicitly select the profile they want,
                // rather than rely on prev/next.
                //AddNextPrevMenus(mnuTable);

                // Add menus for profiles.
                foreach (var key in table.Keys)
                {
                    ToolStripMenuItem mnuProfile = new ToolStripMenuItem();
                    mnuProfile.Text = key;
                    mnuProfile.Tag = key;
                    mnuProfile.Checked = (key == table.CurrentKey);
                    mnuProfile.Click += (s, e) => {
                        table.CurrentKey = key;
                        CheckCurrentProfileKey(mnuTable);
                        VariablesRepository.SaveContext(null);
                    };

                    mnuTable.DropDownItems.Add(mnuProfile);
                }
            }
        }

        private void AddNextPrevMenus(ToolStripMenuItem mnuTable)
        {
            // Menus to move to next/previous profile.
            ToolStripMenuItem mnuNext = new ToolStripMenuItem();
            mnuNext.Text = Kinovea.ScreenManager.Languages.ScreenManagerLang.mnuNext;
            mnuNext.Image = Properties.Resources.arrow_down2_16;
            mnuNext.Click += (s, e) => {
                MoveToNextProfile(mnuTable, true);
            };

            ToolStripMenuItem mnuPrev = new ToolStripMenuItem();
            mnuPrev.Text = Kinovea.ScreenManager.Languages.ScreenManagerLang.mnuPrevious;
            mnuPrev.Image = Properties.Resources.arrow_up2_16;
            mnuPrev.Click += (s, e) => {
                MoveToNextProfile(mnuTable, false);
            };

            mnuTable.DropDownItems.Add(mnuPrev);
            mnuTable.DropDownItems.Add(mnuNext);
            mnuTable.DropDownItems.Add(new ToolStripSeparator());
        }

        private void MoveToNextProfile(ToolStripMenuItem mnuTable, bool down)
        {
            VariableTable table = mnuTable.Tag as VariableTable;
            if (table == null)
                return;

            // This is implemented at the menu level because the 
            // table uses a dictionary and isn't particularly sorted.
            for (int i = 0; i < mnuTable.DropDownItems.Count; i++)
            {
                ToolStripMenuItem item = mnuTable.DropDownItems[i] as ToolStripMenuItem;
                if (item == null || !(item.Tag is string) || (string)item.Tag != table.CurrentKey)
                    continue;
                
                // Found the current key, move to the next one.
                // First 3 entries are Next, Previous and separator.
                ToolStripMenuItem nextItem = null;
                if (down && ((i + 1) < mnuTable.DropDownItems.Count))
                {
                    nextItem = mnuTable.DropDownItems[i + 1] as ToolStripMenuItem;
                }
                else if (!down && ((i - 1) > 2))
                {
                    nextItem = mnuTable.DropDownItems[i - 1] as ToolStripMenuItem;
                }

                if (nextItem == null || !(nextItem.Tag is string))
                    return;

                table.CurrentKey = (string)nextItem.Tag;
                item.Checked = false;
                nextItem.Checked = true;
                break;
            }
        }

        /// <summary>
        /// Check the profile key menu corresponding to the current key.
        /// </summary>
        private void CheckCurrentProfileKey(ToolStripMenuItem mnuTable)
        {
            VariableTable table = mnuTable.Tag as VariableTable;
            if (table == null)
                return;

            // Note: the menu contains entries that are not profile entries
            // like the menu for Next, Previous, separators, etc.
            foreach (object m in mnuTable.DropDownItems)
            {
                ToolStripMenuItem item = m as ToolStripMenuItem;
                if (item != null)
                {
                    item.Checked = (item.Tag is string && (string)item.Tag == table.CurrentKey);
                }
            }
        }

        #endregion

        #region Culture
        private void RefreshCultureToolbar()
        {
            toolSave.ToolTipText = ScreenManagerLang.Generic_SaveKVA;
            toolToggleNavigationPane.ToolTipText = "Navigation pane";
            toolExplorer.ToolTipText = "File browser";
            toolOnePlayer.ToolTipText = ScreenManagerLang.mnuOnePlayer;
            toolTwoPlayers.ToolTipText = ScreenManagerLang.mnuTwoPlayers;
            toolOneCapture.ToolTipText = ScreenManagerLang.mnuOneCapture;
            toolTwoCaptures.ToolTipText = ScreenManagerLang.mnuTwoCaptures;
            toolTwoMixed.ToolTipText = ScreenManagerLang.mnuTwoMixed;
            toolMorePlayers.ToolTipText = PlayerScreensText(0);
            toolThreePlayers.Text = PlayerScreensText(3);
            toolFourPlayers.Text = PlayerScreensText(4);
            toolFivePlayers.Text = PlayerScreensText(5);
            toolMoreCaptures.ToolTipText = CaptureScreensText(0);
            toolThreeCaptures.Text = CaptureScreensText(3);
            toolFourCaptures.Text = CaptureScreensText(4);
            toolFiveCaptures.Text = CaptureScreensText(5);
            toolGoProScreens.Text = CaptureScreensText(-1);
            toolFullScreen.ToolTipText = ScreenManagerLang.ToolTip_FullScreen;
        }
        private void RefreshCultureMenu()
        {
            // File
            mnuCloseFile.Text = ScreenManagerLang.Generic_Close;
            mnuCloseFile2.Text = ScreenManagerLang.Generic_Close;

            mnuLoadAnnotations.Text = ScreenManagerLang.mnuLoadAnalysis;
            mnuSave.Text = ScreenManagerLang.Generic_SaveKVA;
            mnuSaveAs.Text = ScreenManagerLang.Generic_SaveKVAAs;
            mnuUnloadAnnotations.Text = Kinovea.ScreenManager.Languages.ScreenManagerLang.mnuUnloadAnnotations;

            mnuExportVideo.Text = ScreenManagerLang.mnuExport_Video;
            mnuExportVideoVideo.Text = ScreenManagerLang.mnuExport_Video_Video;
            mnuExportVideoSlideshow.Text = ScreenManagerLang.mnuExport_Video_Slideshow;
            mnuExportVideoWithPauses.Text = ScreenManagerLang.mnuExport_Video_WithPauses;
            mnuExportVideoSideBySide.Text = ScreenManagerLang.mnuExport_Video_SideBySide;

            mnuExportImage.Text = ScreenManagerLang.mnuExport_Image;
            mnuExportImageImage.Text = ScreenManagerLang.mnuExport_Images_Image;
            mnuExportImageKeys.Text = ScreenManagerLang.mnuExport_Images_Keys;
            mnuExportImageSequence.Text = ScreenManagerLang.mnuExport_Images_Sequence;
            mnuExportImageSideBySide.Text = ScreenManagerLang.mnuExport_Images_SideBySide;

            mnuExportSpreadsheet.Text = ScreenManagerLang.mnuExport_Spreadsheet;
            mnuExportODS.Text = "LibreOffice Calc…";
            mnuExportXLSX.Text = "Microsoft Excel…";
            mnuExportCSVTrajectory.Text = ScreenManagerLang.mnuExport_Spreadsheet_TrajectoryCSV;
            mnuExportCSVChronometer.Text = ScreenManagerLang.mnuExport_Spreadsheet_ChronoCSV;
            mnuExportTXTTrajectory.Text = "Trajectory text…";
            mnuExportJSON.Text = "JSON…";

            mnuExportDocument.Text = ScreenManagerLang.mnuExport_Document;
            mnuExportODT.Text = "LibreOffice Writer…";
            mnuExportDOCX.Text = "Microsoft Word…";
            mnuExportMarkdown.Text = "Markdown…";

            // Edit
            mnuCutDrawing.Text = ScreenManagerLang.mnuCutDrawing;
            mnuCopyDrawing.Text = ScreenManagerLang.mnuCopyDrawing;
            mnuPasteDrawing.Text = ScreenManagerLang.mnuPasteDrawing;
            mnuCutDrawing.ShortcutKeys = HotkeySettingsManager.GetMenuShortcut("PlayerScreen", (int)PlayerScreenCommands.CutDrawing);
            mnuCopyDrawing.ShortcutKeys = HotkeySettingsManager.GetMenuShortcut("PlayerScreen", (int)PlayerScreenCommands.CopyDrawing);
            mnuPasteDrawing.ShortcutKeys = HotkeySettingsManager.GetMenuShortcut("PlayerScreen", (int)PlayerScreenCommands.PasteDrawing);

            // View
            mnuOnePlayer.Text = ScreenManagerLang.mnuOnePlayer;
            mnuTwoPlayers.Text = ScreenManagerLang.mnuTwoPlayers;
            mnuOneCapture.Text = ScreenManagerLang.mnuOneCapture;
            mnuTwoCaptures.Text = ScreenManagerLang.mnuTwoCaptures;
            mnuTwoMixed.Text = ScreenManagerLang.mnuTwoMixed;
            mnuThreePlayers.Text = PlayerScreensText(3);
            mnuFourPlayers.Text = PlayerScreensText(4);
            mnuFivePlayers.Text = PlayerScreensText(5);
            mnuThreeCaptures.Text = CaptureScreensText(3);
            mnuFourCaptures.Text = CaptureScreensText(4);
            mnuFiveCaptures.Text = CaptureScreensText(5);
            mnuGoProScreens.Text = CaptureScreensText(-1);
            mnuToggleCommonCtrls.Text = ScreenManagerLang.mnuToggleCommonCtrls;
            mnuVerticalLayout.Text = Kinovea.ScreenManager.Languages.ScreenManagerLang.mnuVerticalLayout;
            mnuSwapScreens.Text = ScreenManagerLang.mnuSwapScreens;

            // Image
            mnuAspectRatio.Text = ScreenManagerLang.mnuFormat;
            mnuAspectRatioAuto.Text = ScreenManagerLang.mnuFormatAuto;
            mnuAspectRatioForce43.Text = ScreenManagerLang.mnuFormatForce43;
            mnuAspectRatioForce169.Text = ScreenManagerLang.mnuFormatForce169;

            mnuRotation.Text = ScreenManagerLang.mnuRotation;
            mnuRotation0.Text = ScreenManagerLang.mnuRotation0;
            mnuRotation90.Text = ScreenManagerLang.mnuRotation90;
            mnuRotation180.Text = ScreenManagerLang.mnuRotation180;
            mnuRotation270.Text = ScreenManagerLang.mnuRotation270;

            mnuMirror.Text = ScreenManagerLang.mnuMirror;
            mnuDeinterlace.Text = ScreenManagerLang.mnuDeinterlace;

            mnuDemosaic.Text = ScreenManagerLang.mnuDemosaic;
            mnuDemosaicNone.Text = ScreenManagerLang.mnuDemosaicNone;
            mnuDemosaicRGGB.Text = "RGGB";
            mnuDemosaicBGGR.Text = "BGGR";
            mnuDemosaicGRBG.Text = "GRBG";
            mnuDemosaicGBRG.Text = "GBRG";

            mnuStabilization.Text = Kinovea.ScreenManager.Languages.ScreenManagerLang.mnuStabilization;
            mnuStabilizationTrackNone.Text = ScreenManagerLang.ScreenManagerKernel_LensCalibration_None;

            RefreshCultureMenuFilters();

            // Tools
            mnuImportImage.Text = ScreenManagerLang.mnuImportImage;
            mnuBackground.Text = ScreenManagerLang.PlayerScreenUserInterface_Background;
            mnuTestGrid.Text = ScreenManagerLang.DrawingName_TestGrid;
            mnuTimeCalibration.Text = ScreenManagerLang.mnuTimeCalibration;
            mnuLensCalibration.Text = ScreenManagerLang.mnuLensCalibration;
            mnuLensCalibrationOpen.Text = ScreenManagerLang.Generic_Import;
            mnuLensCalibrationMode.Text = ScreenManagerLang.ScreenManagerKernel_LensCalibration_LensCalibrationMode;
            mnuLensCalibrationManual.Text = ScreenManagerLang.ScreenManagerKernel_LensCalibration_ManualEstimation;
            mnuLensCalibrationNone.Text = ScreenManagerLang.ScreenManagerKernel_LensCalibration_None;
            mnuCoordinateSystem.Text = ScreenManagerLang.mnuCoordinateSystem;
            mnuCalibrationValidation.Text = ScreenManagerLang.ScreenManagerKernel_LensCalibration_CalibrationValidation;
            mnuScatterDiagram.Text = ScreenManagerLang.DataAnalysis_ScatterDiagram + "…";
            mnuLinearKinematics.Text = ScreenManagerLang.DataAnalysis_LinearKinematics + "…";
            mnuAngularKinematics.Text = ScreenManagerLang.DataAnalysis_AngularKinematics + "…";
            mnuAngleAngleDiagram.Text = ScreenManagerLang.DataAnalysis_AngleAngleDiagrams + "…";
            mnuSwimAnalysis.Text = SwimLang.English ? "Swim race analysis…" : "Ανάλυση αγώνα κολύμβησης (Swim race analysis)…";

            // Options
            mnuVariables.Text = Kinovea.ScreenManager.Languages.ScreenManagerLang.mnuContext;
            mnuImportVariables.Text = Kinovea.ScreenManager.Languages.ScreenManagerLang.Generic_Import;
        }

        private void RefreshCultureMenuFilters()
        {
            foreach(ToolStripMenuItem menu in filterMenus)
            {
                VideoFilterType filterType = (VideoFilterType)menu.Tag;
                menu.Text = VideoFilterFactory.GetFriendlyName(filterType);
            }
        }

        #endregion

        #region Menus events handlers

        #region File
        private void mnuCloseFileOnClick(object sender, EventArgs e)
        {
            // More than two screens: the active one.
            int index = screenList.Count > 2 ? IndexOfScreen(activeScreen) : 0;
            if (index < 0)
                return;

            CloseFile(index);
        }
        private void mnuCloseFile2OnClick(object sender, EventArgs e)
        {
            CloseFile(1);
        }
        private void CloseFile(int screenIndex)
        {
            ScreenRemover.RemoveScreen(this, screenIndex);
            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();

            // The screens that are left (grid) are synchronized again.
            if (screenList.Count >= 2)
                ResetSync();
        }
        private void mnuLoadAnnotationsOnClick(object sender, EventArgs e)
        {
            if (activeScreen != null)
            {
                int index = IndexOfScreen(activeScreen);
                if (index >= 0)
                    LoadAnnotations(index);
            }
        }

        private void mnuUnloadAnnotationsOnClick(object sender, EventArgs e)
        {
            if (activeScreen == null)
                return;
            
            int index = IndexOfScreen(activeScreen);
            if (index < 0)
                return;

            if (screenList[index] is PlayerScreen)
                DoStopPlaying();

            screenList[index].UnloadAnnotations();
        }

        /// <summary>
        /// Open a dialog box to select an annotation file.
        /// </summary>
        private void LoadAnnotations(int targetScreen)
        {
            if (screenList[targetScreen] == null)
                return;

            if (screenList[targetScreen] is PlayerScreen)
                DoStopPlaying();

            string title = ScreenManagerLang.dlgLoadAnalysis_Title;
            string filter = FilesystemHelper.OpenKVAFilter(ScreenManagerLang.FileFilter_AllSupported);
            string filename = FilePicker.OpenAnnotations(title, filter);
            if (filename == null)
                return;

            screenList[targetScreen].LoadKVA(filename);
        }
        private void mnuSaveOnClick(object sender, EventArgs e)
        {
            if (activeScreen == null)
                return;

            DoStopPlaying();
            activeScreen.SaveAnnotations();
        }

        private void mnuSaveAsOnClick(object sender, EventArgs e)
        {
            if (activeScreen == null)
                return;

            DoStopPlaying();
            activeScreen.SaveAnnotationsAs();
        }

        // TODO: save as default.
        // TODO: unload.

        private void ExportVideo(VideoExportFormat format)
        {
            DoStopPlaying();
            if (format == VideoExportFormat.SideBySide)
            {
                if (screenList.Count != 2)
                    return;

                // For side-by-side we don't care about the active screen but the order is important.
                AbstractScreen screen0 = GetScreenAt(0);
                AbstractScreen screen1 = GetScreenAt(1);
                PlayerScreen player1 = screen0 as PlayerScreen;
                PlayerScreen player2 = screen1 as PlayerScreen;
                if (player1 == null || player2 == null)
                    return;

                if (!player1.Full || !player2.Full)
                    return;

                VideoExporter exporter = new VideoExporter();
                exporter.Export(format, player1, player2, dualPlayer);
            }
            else
            {
                PlayerScreen player = activeScreen as PlayerScreen;
                if (player == null)
                    return;

                VideoExporter exporter = new VideoExporter();
                exporter.Export(format, player, null, null);
            }
        }

        private void ExportImages(ImageExportFormat format)
        {
            DoStopPlaying();
            if (format == ImageExportFormat.SideBySide)
            {
                if (screenList.Count != 2)
                    return;

                // For side-by-side we don't care about the active screen but the order is important.
                AbstractScreen screen0 = GetScreenAt(0);
                AbstractScreen screen1 = GetScreenAt(1);
                PlayerScreen player1 = screen0 as PlayerScreen;
                PlayerScreen player2 = screen1 as PlayerScreen;
                if (player1 == null || player2 == null)
                    return;

                if (!player1.Full || !player2.Full)
                    return;

                ImageExporter exporter = new ImageExporter();
                exporter.Export(format, player1, player2);
            }
            else
            {
                PlayerScreen player = activeScreen as PlayerScreen;
                if (player == null)
                    return;

                ImageExporter exporter = new ImageExporter();
                exporter.Export(format, player, null);
            }
        }

        private void ExportDocument(DocumentExportFormat format)
        {
            DoStopPlaying();
            PlayerScreen player = activeScreen as PlayerScreen;
            if (player == null)
                return;

            DocumentExporter exporter = new DocumentExporter();
            exporter.Export(format, player);
        }

        private void ExportSpreadsheet(SpreadsheetExportFormat format)
        {
            DoStopPlaying();
            PlayerScreen player = activeScreen as PlayerScreen;
            if (player == null || !player.FrameServer.Metadata.HasVisibleData)
                return;

            SpreadsheetExporter exporter = new SpreadsheetExporter();
            exporter.Export(format, player);
        }
        #endregion

        #region Edit
        private void mnuCutDrawing_OnClick(object sender, EventArgs e)
        {
            if (activeScreen is PlayerScreen)
            {
                PlayerScreen player = activeScreen as PlayerScreen;
                player.ExecuteScreenCommand((int)PlayerScreenCommands.CutDrawing);
            }
            else if (activeScreen is CaptureScreen)
            {
                //CaptureScreen captureScreen = activeScreen as CaptureScreen;
                //captureScreen.ExecuteScreenCommand((int)CaptureScreenCommands.CutDrawing);
            }
        }
        private void mnuCopyDrawing_OnClick(object sender, EventArgs e)
        {
            if (activeScreen is PlayerScreen)
            {
                PlayerScreen player = activeScreen as PlayerScreen;
                player.ExecuteScreenCommand((int)PlayerScreenCommands.CopyDrawing);
            }
        }
        private void mnuPasteDrawing_OnClick(object sender, EventArgs e)
        {
            if (activeScreen is PlayerScreen)
            {
                PlayerScreen player = activeScreen as PlayerScreen;
                player.ExecuteScreenCommand((int)PlayerScreenCommands.PasteInPlaceDrawing);
            }
        }
        #endregion

        #region View
        private void toolToggleNavigationPanel_Click(object sender, EventArgs e)
        {
            NotificationCenter.RaiseToggleNavigationPane();
        }

        private void mnuExplorer_OnClick(object sender, EventArgs e)
        {
            // Remove all screens.
            if (screenList.Count <= 0)
                return;

            if (ScreenRemover.RemoveScreen(this, 0))
            {
                // Second screen is now in [0] spot.
                if (screenList.Count > 0)
                    ScreenRemover.RemoveScreen(this, 0);
            }

            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();
        }
        private void mnuOnePlayerOnClick(object sender, EventArgs e)
        {
            if (screenList.Count > 2)
            {
                SetPlayerScreenCount(1);
                return;
            }

            //------------------------------------------------------------
            // - Reorganize the list so it conforms to the asked combination.
            // - Display the new list.
            //
            // Here : One player screen.
            //------------------------------------------------------------

            switch (screenList.Count)
            {
                case 0:
                    {
                        AddPlayerScreen();
                        break;
                    }
                case 1:
                    {
                        if(screenList[0] is CaptureScreen)
                        {
                            // Currently : 1 capture. -> remove and add a player.
                            ScreenRemover.RemoveScreen(this, 0);
                            AddPlayerScreen();
                        }
                        else
                        {
                            // Currently : 1 player. -> do nothing.
                        }
                        break;
                    }
                case 2:
                    {
                        // We need to decide which screen(s) to remove.
                        // Possible cases :
                        // [capture][capture] -> remove both and add player.
                        // [capture][player] -> remove capture.
                        // [player][capture] -> remove capture.
                        // [player][player] -> depends on emptiness.

                        if(screenList[0] is CaptureScreen && screenList[1] is CaptureScreen)
                        {
                            // [capture][capture] -> remove both and add player.
                            ScreenRemover.RemoveScreen(this, 0);
                            ScreenRemover.RemoveScreen(this, 0);
                            AddPlayerScreen();
                        }
                        else if(screenList[0] is CaptureScreen && screenList[1] is PlayerScreen)
                        {
                            // [capture][player] -> remove capture.
                            ScreenRemover.RemoveScreen(this, 0);
                        }
                        else if(screenList[0] is PlayerScreen && screenList[1] is CaptureScreen)
                        {
                            // [player][capture] -> remove capture.
                            ScreenRemover.RemoveScreen(this, 1);
                        }
                        else
                        {
                            //---------------------------------------------
                            // [player][player] -> depends on emptiness :
                            //
                            // [empty][full] -> remove empty.
                            // [full][full] -> remove second one (right).
                            // [full][empty] -> remove empty (right).
                            // [empty][empty] -> remove second one (right).
                            //---------------------------------------------

                            if(!screenList[0].Full && screenList[1].Full)
                                ScreenRemover.RemoveScreen(this, 0);
                            else
                                ScreenRemover.RemoveScreen(this, 1);
                        }
                        break;
                    }
                default:
                    break;
            }

            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();
        }
        private void mnuTwoPlayersOnClick(object sender, EventArgs e)
        {
            if (screenList.Count > 2)
            {
                SetPlayerScreenCount(2);
                return;
            }

            //------------------------------------------------------------
            // - Reorganize the list so it conforms to the asked combination.
            // - Display the new list.
            //
            // Here : Two player screens.
            //------------------------------------------------------------

            switch (screenList.Count)
            {
                case 0:
                    {
                        // Currently : 0 screens. -> add two players.
                        // We use two different commands to keep the undo history working.
                        AddPlayerScreen();
                        AddPlayerScreen();
                        break;
                    }
                case 1:
                    {
                        if(screenList[0] is CaptureScreen)
                        {
                            // Currently : 1 capture. -> remove and add 2 players.
                            ScreenRemover.RemoveScreen(this, 0);
                            AddPlayerScreen();
                            AddPlayerScreen();
                        }
                        else
                        {
                            // Currently : 1 player. -> add another.
                            AddPlayerScreen();
                        }
                        break;
                    }
                case 2:
                    {
                        // We need to decide which screen(s) to remove.
                        // Possible cases :
                        // [capture][capture] -> remove both and add two players.
                        // [capture][player] -> remove capture and add player.
                        // [player][capture] -> remove capture and add player.
                        // [player][player] -> do nothing.

                        if(screenList[0] is CaptureScreen && screenList[1] is CaptureScreen)
                        {
                            // [capture][capture] -> remove both and add two players.
                            ScreenRemover.RemoveScreen(this, 0);
                            ScreenRemover.RemoveScreen(this, 0);
                            AddPlayerScreen();
                            AddPlayerScreen();
                        }
                        else if(screenList[0] is CaptureScreen && screenList[1] is PlayerScreen)
                        {
                            // [capture][player] -> remove capture and add player.
                            ScreenRemover.RemoveScreen(this, 0);
                            AddPlayerScreen();
                        }
                        else if(screenList[0] is PlayerScreen && screenList[1] is CaptureScreen)
                        {
                            // [player][capture] -> remove capture and add player.
                            ScreenRemover.RemoveScreen(this, 1);
                            AddPlayerScreen();
                        }
                        else
                        {
                            // [player][player] -> do nothing.
                        }

                        break;
                    }
                default:
                    break;
            }

            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();
        }
        private void mnuOneCaptureOnClick(object sender, EventArgs e)
        {
            if (!ReduceScreens(2))
                return;

            //------------------------------------------------------------
            // - Reorganize the list so it conforms to the asked combination.
            // - Display the new list.
            //
            // Here : One capture screens.
            //------------------------------------------------------------

            switch (screenList.Count)
            {
                case 0:
                    {
                        // Currently : 0 screens. -> add a capture.
                        AddCaptureScreen();
                        break;
                    }
                case 1:
                    {
                        if(screenList[0] is PlayerScreen)
                        {
                            // Currently : 1 player. -> remove and add a capture.
                            if(ScreenRemover.RemoveScreen(this, 0))
                                AddCaptureScreen();
                        }
                        else
                        {
                            // Currently : 1 capture. -> do nothing.
                        }
                        break;
                    }
                case 2:
                    {
                        // We need to decide which screen(s) to remove.
                        // Possible cases :
                        // [capture][capture] -> depends on emptiness.
                        // [capture][player] -> remove player.
                        // [player][capture] -> remove player.
                        // [player][player] -> remove both and add capture.

                        if(screenList[0] is CaptureScreen && screenList[1] is CaptureScreen)
                        {
                            //---------------------------------------------
                            // [capture][capture] -> depends on emptiness.
                            //
                            // [empty][full] -> remove empty.
                            // [full][full] -> remove second one (right).
                            // [full][empty] -> remove empty (right).
                            // [empty][empty] -> remove second one (right).
                            //---------------------------------------------

                            if(!screenList[0].Full && screenList[1].Full)
                                ScreenRemover.RemoveScreen(this, 0);
                            else
                                ScreenRemover.RemoveScreen(this, 1);
                        }
                        else if(screenList[0] is CaptureScreen && screenList[1] is PlayerScreen)
                        {
                            // [capture][player] -> remove player.
                            ScreenRemover.RemoveScreen(this, 1);
                        }
                        else if(screenList[0] is PlayerScreen && screenList[1] is CaptureScreen)
                        {
                            // [player][capture] -> remove player.
                            ScreenRemover.RemoveScreen(this, 0);
                        }
                        else
                        {
                            // remove both and add one capture.
                            if(ScreenRemover.RemoveScreen(this, 0))
                            {
                                // remaining player has moved in [0] spot.
                                if(ScreenRemover.RemoveScreen(this, 0))
                                    AddCaptureScreen();
                            }
                        }
                        break;
                    }
                default:
                    break;
            }

            AfterSharedBufferChange();

            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();
        }
        private void mnuTwoCapturesOnClick(object sender, EventArgs e)
        {
            if (!ReduceScreens(2))
                return;

            //------------------------------------------------------------
            // - Reorganize the list so it conforms to the asked combination.
            // - Display the new list.
            //
            // Here : Two capture screens.
            //------------------------------------------------------------

            switch (screenList.Count)
            {
                case 0:
                    {
                        // Currently : 0 screens. -> add two capture.
                        AddCaptureScreen();
                        AddCaptureScreen();
                        break;
                    }
                case 1:
                    {
                        if(screenList[0] is CaptureScreen)
                        {
                            // Currently : 1 capture. -> add another.
                            AddCaptureScreen();
                        }
                        else
                        {
                            // Currently : 1 player. -> remove and add 2 capture.
                            if(ScreenRemover.RemoveScreen(this, 0))
                            {
                                AddCaptureScreen();
                                AddCaptureScreen();
                            }
                        }
                        break;
                    }
                case 2:
                    {
                        // We need to decide which screen(s) to remove.
                        // Possible cases :
                        // [capture][capture] -> do nothing.
                        // [capture][player] -> remove player and add capture.
                        // [player][capture] -> remove player and add capture.
                        // [player][player] -> remove both and add 2 capture.

                        if(screenList[0] is CaptureScreen && screenList[1] is CaptureScreen)
                        {
                            // [capture][capture] -> do nothing.
                        }
                        else if(screenList[0] is CaptureScreen && screenList[1] is PlayerScreen)
                        {
                            // [capture][player] -> remove player and add capture.
                            if(ScreenRemover.RemoveScreen(this, 1))
                                AddCaptureScreen();
                        }
                        else if(screenList[0] is PlayerScreen && screenList[1] is CaptureScreen)
                        {
                            // [player][capture] -> remove player and add capture.
                            if(ScreenRemover.RemoveScreen(this, 0))
                                AddCaptureScreen();
                        }
                        else
                        {
                            // [player][player] -> remove both and add 2 capture.
                            if(ScreenRemover.RemoveScreen(this, 0))
                            {
                                // remaining player has moved in [0] spot.
                                if(ScreenRemover.RemoveScreen(this, 0))
                                {
                                    AddCaptureScreen();
                                    AddCaptureScreen();
                                }
                            }
                        }

                        break;
                    }
                default:
                    break;
            }

            AfterSharedBufferChange();

            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();
        }
        private void mnuTwoMixedOnClick(object sender, EventArgs e)
        {
            if (!ReduceScreens(2))
                return;

            //------------------------------------------------------------
            // - Reorganize the list so it conforms to the asked combination.
            // - Display the new list.
            //
            // Here : Mixed screen. The workspace preset is : [capture][player]
            //------------------------------------------------------------

            switch (screenList.Count)
            {
                case 0:
                    {
                        // Currently : 0 screens. -> add a capture and a player.
                        AddCaptureScreen();
                        AddPlayerScreen();
                        break;
                    }
                case 1:
                    {
                        if(screenList[0] is CaptureScreen)
                        {
                            // Currently : 1 capture. -> add a player.
                            AddPlayerScreen();
                        }
                        else
                        {
                            // Currently : 1 player. -> add a capture.
                            AddCaptureScreen();
                        }
                        break;
                    }
                case 2:
                    {
                        // We need to decide which screen(s) to remove/replace.

                        if(screenList[0] is CaptureScreen && screenList[1] is CaptureScreen)
                        {
                            // [capture][capture] -> remove right and add player.
                            ScreenRemover.RemoveScreen(this, 1);
                            AddPlayerScreen();
                        }
                        else if(screenList[0] is CaptureScreen && screenList[1] is PlayerScreen)
                        {
                            // [capture][player] -> do nothing.
                        }
                        else if(screenList[0] is PlayerScreen && screenList[1] is CaptureScreen)
                        {
                            // [player][capture] -> do nothing.
                        }
                        else
                        {
                            // [player][player] -> remove right and add capture.
                            if(ScreenRemover.RemoveScreen(this, 1))
                                AddCaptureScreen();
                        }

                        break;
                    }
                default:
                    break;
            }

            AfterSharedBufferChange();

            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();
        }

        /// <summary>
        /// Only playback screens, `count` of them (1 to MaxPlayerScreens).
        /// Capture screens are closed, then empty player screens, then the last ones (asking about unsaved annotations).
        /// </summary>
        private void SetPlayerScreenCount(int count)
        {
            count = Math.Max(1, Math.Min(MaxPlayerScreens, count));

            for (int i = screenList.Count - 1; i >= 0; i--)
            {
                if (screenList[i] is CaptureScreen && !ScreenRemover.RemoveScreen(this, i))
                {
                    AfterScreenListChange();
                    return;
                }
            }

            AfterSharedBufferChange();

            if (ReduceScreens(count))
            {
                while (screenList.Count < count)
                    AddPlayerScreen();
            }

            AfterScreenListChange();
        }

        /// <summary>
        /// (Swim 2.20.0) Only capture screens, `count` of them (1 to MaxCaptureScreens), in the grid of the playback screens.
        /// The playback screens are closed (asking about unsaved annotations), then the empty capture screens, then the last ones;
        /// the cameras already in a screen stay in it.
        /// </summary>
        private void SetCaptureScreenCount(int count)
        {
            count = Math.Max(1, Math.Min(MaxCaptureScreens, count));

            for (int i = screenList.Count - 1; i >= 0; i--)
            {
                if (screenList[i] is PlayerScreen && !ScreenRemover.RemoveScreen(this, i))
                {
                    AfterScreenListChange();
                    return;
                }
            }

            if (ReduceScreens(count))
            {
                while (screenList.Count < count)
                    AddCaptureScreen();
            }

            AfterSharedBufferChange();
            AfterScreenListChange();
        }

        /// <summary>
        /// (Swim 2.20.0) The GoPro cameras (found by Bluetooth, or known from before), each in a capture screen of its own, in the order
        /// of their names (K1, K2, K3…), at most MaxCaptureScreens. The cameras already in a screen stay in it; the other screens of
        /// the window are closed. The camera module needs a few seconds to hear the cameras the first time.
        /// </summary>
        private async void GoProsInScreens()
        {
            CameraManager manager = CameraTypeManager.CameraManagers.FirstOrDefault(m => m.CameraType == GoProCameraType);
            if (manager == null)
            {
                MessageBox.Show(SwimLang.T("Η σύνδεση με GoPro δεν φορτώθηκε: χρειάζονται Windows 10 ή νεότερα με Bluetooth."),
                    "GoPro", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<CameraSummary> found = new List<CameraSummary>();
            Cursor memoCursor = view.Cursor;
            view.Cursor = Cursors.WaitCursor;
            try
            {
                // The first call starts listening; the cameras that are on answer within a few seconds.
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    found = manager.DiscoverCameras(PreferencesManager.CapturePreferences.CameraBlurbs);
                    if (found.Count > 0 && attempt >= 4)
                        break;

                    await Task.Delay(500);
                }
            }
            catch (Exception e)
            {
                log.Error("Error while looking for the GoPro cameras.", e);
            }
            finally
            {
                if (view != null)
                    view.Cursor = memoCursor;
            }

            found = found.OrderBy(s => s.Alias, StringComparer.CurrentCultureIgnoreCase).Take(MaxCaptureScreens).ToList();
            if (found.Count == 0)
            {
                MessageBox.Show(SwimLang.T("Δεν βρέθηκε GoPro. Άναψε τις κάμερες με τις ασύρματες συνδέσεις ανοιχτές. Την πρώτη φορά βάλε την καθεμιά σε σύζευξη (Προτιμήσεις › Συνδέσεις › Σύνδεση συσκευής › GoPro Quik) και ξαναπάτα."),
                    "GoPro", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SetCaptureScreenCount(found.Count);
            if (screenList.Count != found.Count || !screenList.All(s => s is CaptureScreen))
                return;

            // The cameras already in a screen stay there; the others go to the remaining screens in their order.
            List<CameraSummary> missing = found.Where(s => !captureScreens.Any(c => c.Full && c.CameraAlias == s.Alias)).ToList();
            foreach (CameraSummary summary in missing)
            {
                int target = screenList.FindIndex(s => s is CaptureScreen && (!s.Full || !found.Any(f => f.Alias == ((CaptureScreen)s).CameraAlias)));
                if (target < 0)
                    break;

                DoLoadCameraInScreen(summary, target);
            }

            AfterScreenListChange();
        }

        /// <summary>(Swim 2.20.0) The type of the camera manager of the GoPro cameras (Kinovea.Camera.GoPro).</summary>
        private const string GoProCameraType = "5B2F7C1E-3A94-4D6B-9E0F-0C7A1D2E8B64";

        /// <summary>
        /// Close screens down to `count`: the empty ones first, then from the end.
        /// Returns false if the user cancelled the closing of a screen with unsaved annotations.
        /// </summary>
        private bool ReduceScreens(int count)
        {
            bool changed = false;
            while (screenList.Count > count)
            {
                int index = screenList.FindLastIndex(s => !s.Full);
                if (index < 0)
                    index = screenList.Count - 1;

                if (!ScreenRemover.RemoveScreen(this, index))
                {
                    AfterScreenListChange();
                    return false;
                }

                changed = true;
            }

            if (changed)
                AfterScreenListChange();

            return true;
        }

        private void AfterScreenListChange()
        {
            OrganizeScreens();
            OrganizeCommonControls();
            OrganizeMenus();

            // The screens that have a video are synchronized again.
            ResetSync();
        }

        /// <summary>
        /// Index of a screen in the screen list, -1 if not found.
        /// </summary>
        private int IndexOfScreen(object screen)
        {
            AbstractScreen s = screen as AbstractScreen;
            return s == null ? -1 : screenList.IndexOf(s);
        }

        /// <summary>
        /// Text of the menus for several playback screens.
        /// </summary>
        private static string PlayerScreensText(int count)
        {
            bool greek = Thread.CurrentThread.CurrentUICulture.TwoLetterISOLanguageName == "el";
            switch (count)
            {
                case 3: return greek ? "Τρεις Οθόνες Αναπαραγωγής" : "Three playback screens";
                case 4: return greek ? "Τέσσερις Οθόνες Αναπαραγωγής" : "Four playback screens";
                case 5: return greek ? "Πέντε Οθόνες Αναπαραγωγής" : "Five playback screens";
                default: return greek ? "Περισσότερες Οθόνες Αναπαραγωγής" : "More playback screens";
            }
        }

        /// <summary>
        /// (Swim 2.20.0) Text of the menus for several capture screens (-1: the GoPro cameras each in a screen).
        /// </summary>
        private static string CaptureScreensText(int count)
        {
            bool greek = Thread.CurrentThread.CurrentUICulture.TwoLetterISOLanguageName == "el";
            switch (count)
            {
                case 3: return greek ? "Τρεις Οθόνες Εγγραφής" : "Three capture screens";
                case 4: return greek ? "Τέσσερις Οθόνες Εγγραφής" : "Four capture screens";
                case 5: return greek ? "Πέντε Οθόνες Εγγραφής" : "Five capture screens";
                case -1: return greek ? "Οι GoPro σε οθόνες εγγραφής (Bluetooth)" : "The GoPro cameras in capture screens (Bluetooth)";
                default: return greek ? "Περισσότερες Οθόνες Εγγραφής" : "More capture screens";
            }
        }

        /// <summary>
        /// 16x16 icon of the screen grid: 3 in a row, 2 + 2, 3 + 2 (in red for the capture screens).
        /// </summary>
        private static Bitmap GridIcon(int count, bool capture = false)
        {
            int[] rows = count == 3 ? new int[] { 3 } : (count == 4 ? new int[] { 2, 2 } : new int[] { 3, 2 });
            Bitmap bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (SolidBrush fill = new SolidBrush(capture ? Color.FromArgb(236, 150, 130) : Color.FromArgb(120, 170, 220)))
            using (Pen border = new Pen(capture ? Color.FromArgb(150, 50, 40) : Color.FromArgb(40, 80, 130)))
            {
                g.Clear(Color.Transparent);
                int areaTop = rows.Length == 1 ? 4 : 2;
                int areaHeight = rows.Length == 1 ? 8 : 12;
                int rowHeight = (areaHeight - (rows.Length - 1)) / rows.Length;
                for (int r = 0; r < rows.Length; r++)
                {
                    int top = areaTop + r * (rowHeight + 1);
                    int colWidth = (14 - (rows[r] - 1)) / rows[r];
                    for (int c = 0; c < rows[r]; c++)
                    {
                        int left = 1 + c * (colWidth + 1);
                        g.FillRectangle(fill, left, top, colWidth, rowHeight);
                        g.DrawRectangle(border, left, top, colWidth - 1, rowHeight - 1);
                    }
                }
            }

            return bmp;
        }

        private void mnuVerticalLayout_Click(object sender, EventArgs e)
        {
            view.ToggleDualScreenOrientation();
            mnuVerticalLayout.Checked = view.IsTopBottomLayout;
        }


        private void mnuSwapScreensOnClick(object sender, EventArgs e)
        {
            if (screenList.Count != 2)
                return;

            SwapScreens();
            OrganizeScreens();
            OrganizeMenus();
            NotificationCenter.RaiseUpdateStatus();

            dualPlayer.SwapSync();
        }
        private void mnuToggleCommonCtrlsOnClick(object sender, EventArgs e)
        {
            view.ToggleCommonControls();

            // Reset synchronization.
            // This will allow the shortcuts to only be routed to the active screen if the dual controls aren't visible.
            ResetSync();
        }
        #endregion

        #region Image
        private void mnuDeinterlaceOnClick(object sender, EventArgs e)
        {
            PlayerScreen player = activeScreen as PlayerScreen;
            if(player != null)
            {
                mnuDeinterlace.Checked = !mnuDeinterlace.Checked;
                player.Deinterlaced = mnuDeinterlace.Checked;
            }
        }
        private void mnuFormatAutoOnClick(object sender, EventArgs e)
        {
            ChangeAspectRatio(ImageAspectRatio.Auto);
        }
        private void mnuFormatForce43OnClick(object sender, EventArgs e)
        {
            ChangeAspectRatio(ImageAspectRatio.Force43);
        }
        private void mnuFormatForce169OnClick(object sender, EventArgs e)
        {
            ChangeAspectRatio(ImageAspectRatio.Force169);
        }
        private void ChangeAspectRatio(ImageAspectRatio aspect)
        {
            if(activeScreen == null)
                return;

            if(activeScreen.AspectRatio != aspect)
                activeScreen.AspectRatio = aspect;

            mnuAspectRatioForce43.Checked = aspect == ImageAspectRatio.Force43;
            mnuAspectRatioForce169.Checked = aspect == ImageAspectRatio.Force169;
            mnuAspectRatioAuto.Checked = aspect == ImageAspectRatio.Auto;
        }
        private void mnuDemosaicNone_Click(object sender, EventArgs e)
        {
            ChangeDemosaic(Demosaicing.None);
        }
        private void mnuDemosaicRGGB_Click(object sender, EventArgs e)
        {
            ChangeDemosaic(Demosaicing.RGGB);
        }
        private void mnuDemosaicBGGR_Click(object sender, EventArgs e)
        {
            ChangeDemosaic(Demosaicing.BGGR);
        }
        private void mnuDemosaicGRBG_Click(object sender, EventArgs e)
        {
            ChangeDemosaic(Demosaicing.GRBG);
        }
        private void mnuDemosaicGBRG_Click(object sender, EventArgs e)
        {
            ChangeDemosaic(Demosaicing.GBRG);
        }
        private void ChangeDemosaic(Demosaicing demosaic)
        {
            if (activeScreen == null)
                return;

            if (activeScreen.Demosaicing != demosaic)
                activeScreen.Demosaicing = demosaic;

            mnuDemosaicNone.Checked = activeScreen.Demosaicing == Demosaicing.None;
            mnuDemosaicRGGB.Checked = activeScreen.Demosaicing == Demosaicing.RGGB;
            mnuDemosaicBGGR.Checked = activeScreen.Demosaicing == Demosaicing.BGGR;
            mnuDemosaicGRBG.Checked = activeScreen.Demosaicing == Demosaicing.GRBG;
            mnuDemosaicGBRG.Checked = activeScreen.Demosaicing == Demosaicing.GBRG;
        }
        private void mnuRotation0_Click(object sender, EventArgs e)
        {
            ChangeImageRotation(ImageRotation.Rotate0);
        }
        private void mnuRotation90_Click(object sender, EventArgs e)
        {
            ChangeImageRotation(ImageRotation.Rotate90);
        }
        private void mnuRotation180_Click(object sender, EventArgs e)
        {
            ChangeImageRotation(ImageRotation.Rotate180);
        }
        private void mnuRotation270_Click(object sender, EventArgs e)
        {
            ChangeImageRotation(ImageRotation.Rotate270);
        }
        private void ChangeImageRotation(ImageRotation rot)
        {
            if (activeScreen == null)
                return;

            if (activeScreen.ImageRotation != rot)
                activeScreen.ImageRotation = rot;

            mnuRotation0.Checked = rot == ImageRotation.Rotate0;
            mnuRotation90.Checked = rot == ImageRotation.Rotate90;
            mnuRotation180.Checked = rot == ImageRotation.Rotate180;
            mnuRotation270.Checked = rot == ImageRotation.Rotate270;
        }
        private void mnuMirror_Click(object sender, EventArgs e)
        {
            if (activeScreen == null)
                return;

            mnuMirror.Checked = !mnuMirror.Checked;
            activeScreen.Mirrored = mnuMirror.Checked;
        }

        private void mnuStabilizationTrack_OnClick(object sender, EventArgs e)
        {
            PlayerScreen player = activeScreen as PlayerScreen;
            if (player == null)
                return;

            ToolStripMenuItem menu = sender as ToolStripMenuItem;
            if (menu == null)
                return;

            Guid id = (Guid)menu.Tag;
            player.StabilizationTrack = id;
        }

        private void mnuBackgroundColor_Click(object sender, EventArgs e)
        {
            // TODO: implement for both Playback and Capture screen.
            PlayerScreen player = activeScreen as PlayerScreen;
            if (player != null)
            {
                // Launch Background color/opacity dialog.
                Color memo = player.BackgroundColor;
                FormBackgroundColor fbc = new FormBackgroundColor(player.FrameServer.Metadata, player.view);
                fbc.StartPosition = FormStartPosition.CenterScreen;
                fbc.ShowDialog();
                if (fbc.DialogResult != DialogResult.OK)
                {
                    player.BackgroundColor = memo;
                }

                fbc.Dispose();
            }
        }

        private void mnuImportImage_OnClick(object sender, EventArgs e)
        {
            if(activeScreen == null || !activeScreen.CapabilityDrawings)
                return;

            // Display file open dialog and launch the drawing.
            OpenFileDialog openFileDialog = new OpenFileDialog();
            openFileDialog.Title = ScreenManagerLang.dlgImportReference_Title;
            openFileDialog.Filter = FilesystemHelper.OpenImageFilter(ScreenManagerLang.FileFilter_AllSupported);
            openFileDialog.FilterIndex = 1;

            if (openFileDialog.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(openFileDialog.FileName))
            {
                bool isSVG = Path.GetExtension(openFileDialog.FileName).ToLower() == ".svg";
                LoadDrawing(openFileDialog.FileName, isSVG);
            }
        }
        private void LoadDrawing(string path, bool isSVG)
        {
            if(path != null && path.Length > 0 && activeScreen != null && activeScreen.CapabilityDrawings)
            {
                activeScreen.AddImageDrawing(path, isSVG);
            }
        }
        private void mnuCoordinateSystem_OnClick(object sender, EventArgs e)
        {
            mnuCoordinateSystem.Checked = !mnuCoordinateSystem.Checked;
            activeScreen.CoordinateSystemVisible = mnuCoordinateSystem.Checked;
            activeScreen.RefreshImage();
        }

        private void mnuTestGrid_OnClick(object sender, EventArgs e)
        {
            mnuTestGrid.Checked = !mnuTestGrid.Checked;
            activeScreen.TestGridVisible = mnuTestGrid.Checked;
            activeScreen.RefreshImage();
        }

        private void mnuCalibrationValidation_OnClick(object sender, EventArgs e)
        {
            // Collect the metadata of both screens for 3D validation when available.
            PlayerScreen thisScreen = null;
            PlayerScreen otherScreen = null;
            foreach (AbstractScreen screen in screenList)
            {
                var ps = screen as PlayerScreen;
                if (ps == null)
                    continue;

                if (ps == activeScreen)
                {
                    thisScreen = ps;
                }
                else
                {
                    otherScreen = ps;
                }
            }

            if (thisScreen == null)
                return;

            thisScreen.ShowCalibrationValidation(otherScreen);
        }

        private void mnuScatterDiagram_OnClick(object sender, EventArgs e)
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps == null)
                return;

            ps.ShowScatterDiagram();
        }
        private void mnuLinearKinematics_OnClick(object sender, EventArgs e)
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps == null)
                return;

            ps.ShowLinearKinematics();
        }
        private void mnuAngularKinematics_OnClick(object sender, EventArgs e)
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps == null)
                return;

            ps.ShowAngularKinematics();
        }
        private void mnuAngleAngleDiagram_OnClick(object sender, EventArgs e)
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps == null)
                return;

            ps.ShowAngleAngleDiagram();
        }
        private void mnuSwimAnalysis_OnClick(object sender, EventArgs e)
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps == null)
                return;

            ps.ShowSwimAnalysis();
        }

        /// <summary>
        /// (Swim 2.18.0) The window of the swim analysis from the main menu: of the video of the active screen, else of the first screen
        /// with a video; in its race view (false), technical view (true) or the view it has (null), at a page. False without a video.
        /// </summary>
        private bool ShowSwimView(bool? technical, string page)
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps == null || !ps.Full)
                ps = screenList.OfType<PlayerScreen>().FirstOrDefault(p => p.Full);

            return ps != null && ps.ShowSwimAnalysis(technical, page);
        }

        /// <summary>
        /// (Swim 2.26.1) The swim analysis of the video of the active screen (else of the first screen with a video) taken up without its
        /// window, as a key of the analysis takes it up: the buttons of the bars of the digital assistant. False without a video.
        /// </summary>
        private bool TakeUpSwimAnalysis()
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps == null || !ps.Full)
                ps = screenList.OfType<PlayerScreen>().FirstOrDefault(p => p.Full);

            if (ps == null || ps.view == null || ps.FrameServer == null || !ps.FrameServer.Loaded)
                return false;

            SwimAnalysisManager.Instance.TakeUp(ps.view, ps.FrameServer);
            return true;
        }
        #endregion

        #region Tools
        private void mnuTimebase_OnClick(object sender, EventArgs e)
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps != null)
                ps.ConfigureTimebase();
        }

        private void mnuLensCalibrationFile_OnClick(object sender, EventArgs e)
        {
            // One of the dynamically added lens calibration file menu has been clicked.
            ToolStripMenuItem menu = sender as ToolStripMenuItem;
            if (menu != null)
            {
                string xmlFile = menu.Tag as string;

                bool loaded = ImportLensCalibration(xmlFile);
                // TODO: Alert if couldn't be loaded.
                // TODO: Toast if successfuly loaded.
            }
        }

        private void mnuLensCalibrationOpen_OnClick(object sender, EventArgs e)
        {
            OpenFileDialog openFileDialog = new OpenFileDialog();
            openFileDialog.Title = ScreenManagerLang.dlgCameraCalibration_OpenDialogTitle;
            openFileDialog.Filter = FilesystemHelper.OpenXMLFilter();
            openFileDialog.FilterIndex = 1;
            openFileDialog.InitialDirectory = Software.CameraCalibrationDirectory;

            if (openFileDialog.ShowDialog() != DialogResult.OK || string.IsNullOrEmpty(openFileDialog.FileName))
                return;

            string path = openFileDialog.FileName;
            bool loaded = ImportLensCalibration(path);
            // TODO: Alert if couldn't be loaded.
            // TODO: Toast if successfuly loaded.

            // Copy this file to the special folder if it doesn't exist yet,
            // this way it will be available directly from the menu from now on.
            string target = Path.Combine(Software.CameraCalibrationDirectory, Path.GetFileName(path));
            if (loaded && !File.Exists(target))
            {
                File.Copy(path, target);
                BuildLensCalibrationMenu();
                OrganizeMenus();
            }
        }

        private void mnuLensCalibrationManual_OnClick(object sender, EventArgs e)
        {
            PlayerScreen ps = activeScreen as PlayerScreen;
            if (ps == null)
                return;

            ps.ShowCameraCalibration();
            ConfigureLensCalibrationMenus(ps);
        }

        private void mnuLensCalibrationMode_OnClick(object sender, EventArgs e)
        {
            PlayerScreen player = activeScreen as PlayerScreen;
            if (player == null || !player.FrameServer.Loaded)
                return;

            player.ActivateVideoFilter(VideoFilterType.LensCalibration);
        }

        private void mnuLensCalibrationNone_OnClick(object sender, EventArgs e)
        {
            PlayerScreen player = activeScreen as PlayerScreen;
            if (player == null || !player.FrameServer.Loaded)
                return;

            var calibHelper = player.FrameServer.Metadata.CalibrationHelper;
            calibHelper.DistortionHelper.Uninitialize();
            calibHelper.AfterDistortionUpdated();
            player.RefreshImage();
            ConfigureLensCalibrationMenus(player);
        }
        #endregion

        #region Options
        private void mnuImportVariables_OnClick(object sender, EventArgs e)
        {
            OpenFileDialog openFileDialog = new OpenFileDialog();
            openFileDialog.Title = "Import variables";
            openFileDialog.Filter = FilesystemHelper.OpenVariableTableFilter(ScreenManagerLang.FileFilter_AllSupported);
            openFileDialog.FilterIndex = 1;
            openFileDialog.InitialDirectory = Software.VariablesDirectory;

            if (openFileDialog.ShowDialog() != DialogResult.OK || string.IsNullOrEmpty(openFileDialog.FileName))
                return;

            // "Importing" a variable table means we copy the file to the variables directory and reload.
            // Copy the file to the variables directory.
            string filename = Path.GetFileName(openFileDialog.FileName);
            string target = Path.Combine(Software.VariablesDirectory, filename);
            bool canCopy = true;
            bool inPlace = target == openFileDialog.FileName;
            if (File.Exists(target) && !inPlace)
            {
                // Ask for confirmation.
                //string msgTitle = "File already exists";
                string msgTitle = ScreenManagerLang.Error_Capture_FileExists_Title;
                string msgText = String.Format(ScreenManagerLang.Error_Capture_FileExists_Text, filename).Replace("\\n", "\n");

                DialogResult result = MessageBox.Show(msgText, msgTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation);
                if (result != DialogResult.Yes)
                    canCopy = false;
            }
            
            if (!canCopy)
            {
                log.Warn("Import of Variable table cancelled.");
                return;
            }

            if (!inPlace)
            {
                File.Copy(openFileDialog.FileName, target, true);
            }
            
            // Load the variable table.
            VariablesRepository.LoadFile(target);
            OrganizeMenus();

            // Alert the other instances that they need to reload the variables from the file system.
            NotificationCenter.RaiseTriggerPreferencesUpdated(false);
            WindowManager.SendMessage("Kinovea:Window.VariableTableImported");
        }
        #endregion
        #endregion

        #region Services
        private void NotificationCenter_LoadVideoAsked(object sender, VideoLoadAskedEventArgs e)
        {
            DoLoadVideoInScreen(e.Path, e.Target);
        }

        private void DoLoadVideoInScreen(string path, int targetScreen)
        {
            if (FilesystemHelper.IsReplayWatcher(path))
            {
                ScreenDescriptorPlayback sdp = new ScreenDescriptorPlayback();
                sdp.FullPath = path;
                sdp.IsReplayWatcher = true;
                sdp.Autoplay = true;
                sdp.Stretch = true;
                sdp.SpeedPercentage = PreferencesManager.PlayerPreferences.DefaultReplaySpeed;
                LoaderVideo.LoadVideoInScreen(this, path, sdp);
            }
            else
            {
                if (!File.Exists(path))
                    return;

                if (MetadataSerializer.IsMetadataFile(path) && targetScreen >= 0)
                {
                    // Special case of loading a KVA file on top of a loaded video.
                    AbstractScreen screen = GetScreenAt(targetScreen);
                    if (screen == null || !screen.Full)
                        return;

                    screen.LoadKVA(path);
                    screen.RefreshImage();
                }
                else
                {
                    log.DebugFormat("Loading a new video in an existing screen.");

                    // Assume empty screen for starters.
                    ScreenDescriptorPlayback sdp = new ScreenDescriptorPlayback();
                    sdp.FullPath = path;
                    sdp.IsReplayWatcher = false;
                    sdp.Autoplay = false;
                    sdp.Stretch = false;
                    sdp.SpeedPercentage = PreferencesManager.PlayerPreferences.DefaultReplaySpeed;

                    // Here we detect the case where we load a video in an existing player screen.
                    // We keep the existing screen descriptor as much as possible.
                    // This includes keeping a watcher watching the original folder, even if we just 
                    // loaded a video from a completely different place. 
                    // This is to make it possible to quickly review older videos without stopping the watcher.
                    // This should also generally handle the case of carrying over the screen state into the 
                    // next video, like the speed slider.
                    AbstractScreen screen = GetScreenAt(targetScreen);
                    if (screen != null && screen is PlayerScreen && screen.Full)
                    {
                        var view = ((PlayerScreen)screen).view;
                        if (view.ScreenDescriptor != null)
                        {
                            sdp = view.ScreenDescriptor;
                        
                            // If we are NOT a watcher though, we must update to reflect the actual file.
                            if (!sdp.IsReplayWatcher)
                                sdp.FullPath = path;

                            // Update to latest state.
                            sdp.Stretch = view.ImageFill;
                            sdp.SpeedPercentage = view.SpeedPercentage;
                        }
                    }

                    LoaderVideo.LoadVideoInScreen(this, path, targetScreen, sdp);
                }
            }
        }

        private void DoLoadCameraInScreen(CameraSummary summary, int targetScreen)
        {
            if(summary == null)
                return;

            // Manually load a camera in a screen.
            ScreenDescriptorCapture sdc;
            
            // Initialize with the backup configuration if possible.
            // If we are loading on top of a full screen we will swap for that later.
            var wd = WindowManager.ActiveWindow;
            if (wd.ScreenDescriptorCaptureBackup != null)
            {
                sdc = (ScreenDescriptorCapture)wd.ScreenDescriptorCaptureBackup.Clone();
            }
            else
            {
                // Very first load of a camera in this screen.
                sdc = new ScreenDescriptorCapture();
                sdc.FileName = PreferencesManager.CapturePreferences.CapturePathConfiguration.DefaultFileName;
            }

            LoaderCamera.LoadCameraInScreen(this, summary, targetScreen, sdc);
        }

        private void DoStopPlaying()
        {
            foreach (PlayerScreen player in playerScreens)
                player.StopPlaying();

            dualPlayer.Pause();
        }

        private void View_FileLoadAsked(object source, FileLoadAskedEventArgs e)
        {
            DoLoadVideoInScreen(e.Source, e.Target);
        }

        private void CameraTypeManager_CameraLoadAsked(object source, CameraLoadAskedEventArgs e)
        {
            DoLoadCameraInScreen(e.Source, e.Target);
        }

        private void View_AutoLaunchAsked(object source, EventArgs e)
        {
            var screenDescriptors = WindowManager.ActiveWindow.ScreenList;
            int count = screenDescriptors.Count;
            // (Swim 2.20.0) Up to five capture screens too; a camera with a video stays at two screens.
            int max = screenDescriptors.All(sd => sd is ScreenDescriptorPlayback) ? MaxPlayerScreens :
                (screenDescriptors.All(sd => sd is ScreenDescriptorCapture) ? MaxCaptureScreens : 2);
            if (count > max)
            {
                log.ErrorFormat("More than {0} screen descriptors.", max);
                screenDescriptors.RemoveRange(max, count - max);
                count = max;
            }

            // Start by collecting the list of cameras to be found.
            // We will keep the camera discovery system active until we have found all of them or time out.
            camerasToDiscover.Clear();
            foreach (IScreenDescriptor sd in screenDescriptors)
            {
                if (sd is ScreenDescriptorCapture)
                    camerasToDiscover.Add(((ScreenDescriptorCapture)sd).CameraName);
            }

            if (camerasToDiscover.Count == 0)
                CameraTypeManager.StopDiscoveringCameras();

            int added = 0;
            autoLaunchInProgress = true;
            foreach (IScreenDescriptor sd in screenDescriptors)
            {
                // Note: the screens should work with copies of the screen descriptors, 
                // to avoid saving the screen descriptor when they shouldn't. 
                // If the window is in "specific screens" startup mode we should not 
                // save descriptors except from within the Window properties dialog.
                // Plus an exception for the post-recording command.
                
                if (sd is ScreenDescriptorCapture)
                {
                    AddCaptureScreen();
                    ScreenDescriptorCapture sdc = sd.Clone() as ScreenDescriptorCapture;
                    CameraSummary summary = new CameraSummary(sdc.CameraName);

                    // (Swim 2.20.0) The screen just added, whichever its place in the grid.
                    int targetScreen = screenList.Count - 1;
                    LoaderCamera.LoadCameraInScreen(this, summary, targetScreen, sdc);
                    added++;
                }
                else if (sd is ScreenDescriptorPlayback)
                {
                    AddPlayerScreen();
                    ScreenDescriptorPlayback sdp = sd.Clone() as ScreenDescriptorPlayback;
                    LoaderVideo.LoadVideoInScreen(this, sdp.FullPath, sdp);
                    added++;
                }
            }

            autoLaunchInProgress = false;

            if (added > 0)
            {
                OrganizeScreens();
                OrganizeCommonControls();
                OrganizeMenus();
            }

        }

        private void TriggerCapture(float triggerAgeMilliseconds)
        {
            foreach (CaptureScreen screen in captureScreens)
                screen.TriggerCapture(triggerAgeMilliseconds);
        }

        private void AudioDeviceLost()
        {
            foreach (CaptureScreen screen in captureScreens)
                screen.AudioDeviceLost();
        }

        private void NotificationCenter_PreferencesOpened(object sender, EventArgs e)
        {
            audioInputLevelMonitor.Enabled = false;
            udpMonitor.Enabled = false;
        }

        private void NotificationCenter_ReceivedExternalCommand(object source, EventArgs<string> e)
        {
            // Parses the payload of the external command string and send it to the correct handler.
            // The payload is in the form "<Handler>.<Command>", for example "CaptureScreen.ToggleRecording".

            string[] tokens = e.Value.Split(new char[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 2)
            {
                log.ErrorFormat("Malformed external command. \"{0\"}", e.Value);
                return;
            }

            switch (tokens[0])
            {
                case "Window":
                    // Handled in Kernel.cs.
                    break;
                case "CaptureScreen":
                    {
                        CaptureScreenCommands command;
                        bool parsed = Enum.TryParse(tokens[1], out command);
                        if (!parsed)
                        {
                            log.ErrorFormat("Unsupported capture screen command \"{0}\".", tokens[1]);
                            return;
                        }

                        foreach (CaptureScreen screen in captureScreens)
                            screen.ExecuteScreenCommand((int)command);

                        break;
                    }
                case "PlayerScreen":
                    {
                        PlayerScreenCommands command;
                        bool parsed = Enum.TryParse(tokens[1], out command);
                        if (!parsed)
                        {
                            log.ErrorFormat("Unsupported player screen command \"{0}\".", tokens[1]);
                            return;
                        }

                        foreach (PlayerScreen screen in playerScreens)
                            screen.ExecuteScreenCommand((int)command);

                        break;
                    }
                case "Swim":
                    {
                        // (Swim 2.55.0) "Swim.Open_<its path in base 64>": a video of the recordings sent by the window of the cameras.
                        string path = SwimKinoveaViewer.PathOf(tokens[1]);
                        if (path == null)
                            log.ErrorFormat("Unsupported swim command.");
                        else
                            OpenSwimVideo(path, 0);

                        break;
                    }
                default:
                    log.ErrorFormat("Unsupported handler in external command: \"{0}\"", tokens[0]);
                    break;
            }
        }

        /// <summary>
        /// (Swim 2.55.0) A video of the recordings sent to this window (the window of the videos): in its screen (the empty or the active
        /// one), this window in front; again a moment later while a screen still loads its video (the first one, from the command line).
        /// </summary>
        private void OpenSwimVideo(string path, int attempt)
        {
            if (!File.Exists(path))
            {
                log.Error("The video sent to the window of the videos is not there.");
                return;
            }

            if (playerScreens.Any(p => p.IsWaitingForIdle))
            {
                if (attempt >= 20)
                {
                    log.Error("The video sent to the window of the videos did not open: a screen still loads its video.");
                    return;
                }

                System.Windows.Forms.Timer later = new System.Windows.Forms.Timer { Interval = 500 };
                later.Tick += (s, e) =>
                {
                    later.Stop();
                    later.Dispose();
                    OpenSwimVideo(path, attempt + 1);
                };
                later.Start();
                return;
            }

            log.Debug("A video of the recordings sent to the window of the videos.");
            ScreenDescriptorPlayback sdp = new ScreenDescriptorPlayback { FullPath = path, Autoplay = true, Stretch = true, SpeedPercentage = 100 };
            LoaderVideo.LoadVideoInScreen(this, path, -1, sdp);
            Form form = view.FindForm();
            if (form != null)
            {
                if (form.WindowState == FormWindowState.Minimized)
                    form.WindowState = FormWindowState.Maximized;

                form.Activate();
            }
        }
        #endregion

        #region Screen organization
        /// <summary>
        /// Disable synchronization or reset it to the screens' time origins.
        /// This should be called any time the screen list change, working zones change, dual controls visiblity changes.
        /// </summary>
        private void ResetSync()
        {
            foreach (PlayerScreen p in playerScreens)
                p.Synched = false;

            if (view.CommonControlsVisible)
                dualPlayer.ResetSync();
        }
        public void AddPlayerScreen()
        {
            PlayerScreen screen = new PlayerScreen();
            screen.RefreshUICulture();
            AddScreen(screen);
        }
        public void AddCaptureScreen()
        {
            CaptureScreen screen = new CaptureScreen();
            if (screenList.Count > 0)
                screen.SetShareCount(screenList.Count + 1);

            screen.RefreshUICulture();
            AddScreen(screen);
        }

        /// <summary>
        /// Find the most appropriate screen to load into.
        /// Must be of the same type, and empty if possible.
        /// </summary>
        public int FindTargetScreen(Type type)
        {
            if (screenList.Count > 2)
            {
                // Grid: the first empty screen of this type, then the active one, then the last one.
                int empty = screenList.FindIndex(s => !s.Full && s.GetType() == type);
                if (empty >= 0)
                    return empty;

                if (activeScreen != null && activeScreen.GetType() == type)
                    return screenList.IndexOf(activeScreen);

                return screenList.FindLastIndex(s => s.GetType() == type);
            }

            AbstractScreen screen0 = GetScreenAt(0);
            AbstractScreen screen1 = GetScreenAt(1);
            if (screen0 != null && !screen0.Full && screen0.GetType() == type)
                return 0;

            if (screen1 != null && !screen1.Full && screen1.GetType() == type)
                return 1;

            // If no empty screen was found, overload, but start on the right.
            if (screen1 != null && screen1.GetType() == type)
                return 1;

            if (screen0 != null && screen0.GetType() == type)
                return 0;

            // We do not replace capture screens with videos or vice-versa.
            return -1;
        }

        private void AddScreen(AbstractScreen screen)
        {
            // We are about to add a new screen, signal it to a potential existing capture screen for buffer memory management.
            foreach (CaptureScreen captureScreen in captureScreens)
                captureScreen.SetShareCount(screenList.Count + 1);

            AddScreenEventHandlers(screen);
            screenList.Add(screen);
            IdentifyScreens();
        }
        private void AddScreenEventHandlers(AbstractScreen screen)
        {
            screen.Activated += Screen_Activated;
            screen.LoadAnnotationsAsked += Screen_LoadAnnotationsAsked;
            screen.DualCommandReceived += Screen_DualCommandReceived;
            screen.CloseAsked += Screen_CloseAsked;

            if (screen is PlayerScreen)
                AddPlayerScreenEventHandlers(screen as PlayerScreen);
            else if (screen is CaptureScreen)
                AddCaptureScreenEventHandlers(screen as CaptureScreen);
        }
        private void AddPlayerScreenEventHandlers(PlayerScreen screen)
        {
            screen.OpenVideoAsked += Player_OpenVideoAsked;
            screen.OpenReplayWatcherAsked += Player_OpenReplayWatcherAsked;
            screen.Loaded += Player_Loaded;
            screen.SelectionChanged += Player_SelectionChanged;
            screen.KVAImported += Player_KVAImported;
            screen.FilterExited += Player_FilterExited;
            screen.ResetAsked += Player_ResetAsked;
            screen.DrawingAdded += Player_DrawingAdded;
        }
        private void AddCaptureScreenEventHandlers(CaptureScreen screen)
        {
            screen.CameraDiscoveryComplete += Capture_CameraDiscoveryComplete;
        }
        private void RemoveScreenEventHandlers(AbstractScreen screen)
        {
            screen.Activated -= Screen_Activated;
            screen.LoadAnnotationsAsked -= Screen_LoadAnnotationsAsked;
            screen.DualCommandReceived -= Screen_DualCommandReceived;
            screen.CloseAsked -= Screen_CloseAsked;

            if (screen is PlayerScreen)
                RemovePlayerScreenEventHandlers(screen as PlayerScreen);
            else if (screen is CaptureScreen)
                RemoveCaptureScreenEventHandlers(screen as CaptureScreen);

        }
        private void RemovePlayerScreenEventHandlers(PlayerScreen screen)
        {
            screen.OpenVideoAsked -= Player_OpenVideoAsked;
            screen.OpenReplayWatcherAsked -= Player_OpenReplayWatcherAsked;
            screen.SelectionChanged -= Player_SelectionChanged;
            screen.KVAImported -= Player_KVAImported;
            screen.FilterExited -= Player_FilterExited;
            screen.ResetAsked -= Player_ResetAsked;
            screen.DrawingAdded -= Player_DrawingAdded;
        }

        private void RemoveCaptureScreenEventHandlers(CaptureScreen screen)
        {
            screen.CameraDiscoveryComplete -= Capture_CameraDiscoveryComplete;
        }

        #endregion
    }
}
