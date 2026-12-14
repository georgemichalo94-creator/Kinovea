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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Kinovea.Camera;
using Kinovea.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The settings of the motion sensor: on or off, which sensor, how fast it records. In their own file: the window of the
    /// analysis saves its settings from the copy it holds.
    /// </summary>
    public sealed class SwimSensorSettings
    {
        /// <summary>The sensor records with each recording of the cameras.</summary>
        public bool On;

        /// <summary>Its Bluetooth name ("Movesense 233830000123"); "" for the only one heard.</summary>
        public string Name = "";

        /// <summary>The rate of the recording (Hz): 104 or 208.</summary>
        public int Rate = 208;

        /// <summary>(2.55.0) After the stop the videos of the recording come down by themselves (Wi-Fi), one camera at a time.</summary>
        public bool AutoVideos;

        /// <summary>(2.55.0) The window of the data of the sensor opens by itself when the log of a recording came down.</summary>
        public bool AutoResults = true;

        /// <summary>(2.55.0) The panel of the athlete under the screens of the GoPro cameras in one line.</summary>
        public bool DeckFolded;

        /// <summary>
        /// (2.55.6) How much later than the clock of this computer the videos last heard its horn (s; 0 before it was measured): the
        /// horns of a log that no video heard yet are taken this much later (the speaker: 0.7 s on 10.12.2026). (2.56.11) The median of
        /// HornLates; a value out of HornLateMin – HornLateMax (2.93 s learned on 14.12.2026 from a recording without a start) is not
        /// taken (HornLateNow).
        /// </summary>
        public double HornLate;

        /// <summary>(2.56.11) The last lateness of the horn heard with a start of the swimmer right after it (s), newest last.</summary>
        public List<double> HornLates = new List<double>();

        /// <summary>
        /// (2.56.11) How late the speaker of a computer can give its horn (s): the clocks of the cameras and of the sensor a tenth before,
        /// up to 1.5 s after (0.62 – 0.87 s on 10 and 14.12.2026).
        /// </summary>
        public const double HornLateMin = -0.1, HornLateMax = 1.5;

        /// <summary>(2.56.11) Taken before any horn was heard on this computer (s): as heard on 10.12 and 14.12.2026.</summary>
        public const double HornLateDefault = 0.7;

        /// <summary>(2.56.11) A lateness of the horn that can be: within HornLateMin – HornLateMax.</summary>
        public static bool HornLateFits(double seconds)
        {
            return !double.IsNaN(seconds) && seconds >= HornLateMin && seconds <= HornLateMax;
        }

        /// <summary>(2.56.11) The lateness taken for the horns no video heard: HornLate when it fits and was measured, else HornLateDefault.</summary>
        [JsonIgnore]
        public double HornLateNow
        {
            get { return HornLate != 0 && HornLateFits(HornLate) ? HornLate : HornLateDefault; }
        }

        private static string FilePath
        {
            get { return Path.Combine(Software.SettingsDirectory, "SwimSensor.json"); }
        }

        public static SwimSensorSettings Load()
        {
            SwimSensorSettings settings = null;
            try
            {
                if (File.Exists(FilePath))
                    settings = SwimFiles.ReadJson<SwimSensorSettings>(FilePath);
            }
            catch (Exception)
            {
            }

            settings = settings ?? new SwimSensorSettings();
            if (settings.Name == null)
                settings.Name = "";
            if (settings.Rate != 104)
                settings.Rate = 208;
            // (2.56.11) The latenesses that cannot be (2.93 s on 14.12.2026) out.
            settings.HornLates = (settings.HornLates ?? new List<double>()).Where(HornLateFits).ToList();
            if (!HornLateFits(settings.HornLate))
                settings.HornLate = settings.HornLates.Count > 0 ? Median(settings.HornLates) : 0;
            return settings;
        }

        /// <summary>(2.56.11) The median of values (NaN: none).</summary>
        public static double Median(IList<double> values)
        {
            if (values == null || values.Count == 0)
                return double.NaN;

            List<double> s = values.OrderBy(x => x).ToList();
            return s.Count % 2 == 1 ? s[s.Count / 2] : 0.5 * (s[s.Count / 2 - 1] + s[s.Count / 2]);
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                SwimFiles.WriteText(FilePath, JsonConvert.SerializeObject(this, Formatting.Indented), Encoding.UTF8);
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>
    /// (2.55.0) The motion sensor with the recordings of the GoPro cameras: when it is on, it records from the start of each recording
    /// (the first camera that records) to its stop (the first camera that stops); then its log is closed (the sensor restarts),
    /// downloaded by Bluetooth and saved next to the videos of the recording, with what the analysis needs to put it on them (its
    /// time against the horn). A sensor still in the water at the stop is waited for. One step at a time, in order; the next
    /// recording stops a download going on (it comes down after that recording). The row of the capture screens shows where it is.
    /// </summary>
    public static class SwimSensorAttempts
    {
        /// <summary>The name of the sensor in the names of the files (always in Greek, as the cameras).</summary>
        public const string FileAlias = "Αισθητήρας";

        private static readonly object locker = new object();
        private static SwimSensorSettings settings;
        private static SwimSensorBluetooth device;
        private static SwimSensorSession session;
        private static Task chain = Task.FromResult(0);
        private static string recordingTake;
        private static CancellationTokenSource fetching;
        private static int startsWaiting;
        private static SwimSensorStage localStage = SwimSensorStage.Idle;
        private static string localStatus = "";
        private static string lastPath = "";
        private static bool calibrating;
        private static string calibrationText = "";

        /// <summary>(2.55.0) A log came down and is being saved with its recording (its path, its companion): not down yet for the row.</summary>
        private static volatile bool saving;

        // (2.56.3) A log that did not come whole is tried again by itself while the sensor does not record: a short fetch every
        // RetryEvery (a whole round every RetryRoundEvery-th time), for RetryFor after its last failed round. It is never given up for
        // its tries: only a logbook emptied before a recording gives it up (TidyAsync). At the pool (11.12.2026) the log came at 1–2 kB/s
        // with its link dropping while the athlete was in the water, at 21 kB/s in 5 s near the computer; the second round that failed
        // («Σύνδεση τώρα» pressed right away) gave it up and the logbook was emptied: the log was lost.
        private static System.Threading.Timer retryTimer;
        private static int retryQueued;
        private static DateTime retrySince = DateTime.MinValue;
        private static int retryRounds;

        /// <summary>(2.56.3) How often a log that did not come whole is tried again by itself (shorter in the checks). (2.56.4) 10 s.</summary>
        public static TimeSpan RetryEvery = TimeSpan.FromSeconds(10);

        /// <summary>(2.56.4) How long a try by itself listens for a sensor without a link (in the water: tried again at the next one).</summary>
        public static TimeSpan RetryReach = TimeSpan.FromSeconds(6);

        /// <summary>
        /// (2.56.4) How a log is fetched: a round of FetchTries fetches, the first ended when slow («Σύνδεση τώρα», every RetryRoundEvery-th
        /// try by itself); a quick round, each fetch ended when slow (after the stop: the athlete is often still in the water); one short
        /// fetch ended when slow (the tries by themselves).
        /// </summary>
        private enum FetchWay { Round, Quick, Probe }

        /// <summary>(2.56.3) How long after its last failed round it is tried again by itself.</summary>
        public static TimeSpan RetryFor = TimeSpan.FromMinutes(20);

        /// <summary>(2.56.3) Every this many tries by itself, a whole round (a link slow but steady comes down whole at its pace).</summary>
        public const int RetryRoundEvery = 4;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>Where the sensor is changed (on any thread).</summary>
        public static event Action Changed;

        /// <summary>
        /// (2.55.0) The log of a recording is saved next to its videos, with its companion and its path in the recording (the id of the
        /// recording, the path of the log): on the thread of the sensor.
        /// </summary>
        public static event Action<string, string> Saved;

        #region State
        /// <summary>The Bluetooth of Windows can reach the sensors.</summary>
        public static bool Available
        {
            get { return SwimSensorBluetooth.Available; }
        }

        public static SwimSensorSettings Settings
        {
            get
            {
                lock (locker)
                {
                    if (settings == null)
                        settings = SwimSensorSettings.Load();
                    return settings;
                }
            }
        }

        public static bool On
        {
            get { return Settings.On; }
        }

        /// <summary>Where it is: the step of the session, or of here before there is one (looking for it) and after an error.</summary>
        public static SwimSensorStage Stage
        {
            get
            {
                SwimSensorSession s;
                SwimSensorStage local;
                lock (locker)
                {
                    s = session;
                    local = localStage;
                }

                SwimSensorStage stage = s == null || local != SwimSensorStage.Idle ? local : s.Stage;
                // (2.55.0) Down once it is saved with its recording (its path, its companion): until then still coming down.
                return stage == SwimSensorStage.Done && saving ? SwimSensorStage.Downloading : stage;
            }
        }

        /// <summary>Where it is, in words (for the tooltip and the menu).</summary>
        public static string Status
        {
            get
            {
                SwimSensorSession s;
                SwimSensorStage local;
                string localText;
                lock (locker)
                {
                    s = session;
                    local = localStage;
                    localText = localStatus;
                }

                string text = s == null || local != SwimSensorStage.Idle ? localText : s.Status;
                string name = s != null ? s.Name : Settings.Name;
                return string.IsNullOrEmpty(name) ? text : (string.IsNullOrEmpty(text) ? name : name + " · " + text);
            }
        }

        /// <summary>The short state on the button of the row ("ΓΡΑΦΕΙ", "45 %"), "" when off.</summary>
        public static string Short
        {
            get
            {
                if (!On && Stage == SwimSensorStage.Idle)
                    return "";

                SwimSensorSession s = Current;
                switch (Stage)
                {
                    case SwimSensorStage.Connecting: return SwimLang.T("ΣΥΝΔΕΣΗ");
                    case SwimSensorStage.Ready: return s != null && s.Battery >= 0 ? s.Battery.ToString(CultureInfo.InvariantCulture) + " %" : SwimLang.T("ΕΤΟΙΜΟΣ");
                    case SwimSensorStage.Recording: return SwimLang.T("ΓΡΑΦΕΙ");
                    case SwimSensorStage.OutOfReach: return SwimLang.T("ΣΤΟ ΝΕΡΟ");
                    case SwimSensorStage.Closing: return SwimLang.T("ΚΛΕΙΝΕΙ");
                    case SwimSensorStage.Downloading: return Progress >= 0 ? ((int)Math.Round(Progress * 100)).ToString(CultureInfo.InvariantCulture) + " %" : "…";
                    case SwimSensorStage.Done: return "✓";
                    case SwimSensorStage.Failed: return "⚠";
                    default: return On ? SwimLang.T("ΑΝΑΜΟΝΗ") : "";
                }
            }
        }

        /// <summary>The part of the log downloaded (0…1), -1 when nothing comes down.</summary>
        public static double Progress
        {
            get
            {
                SwimSensorSession s = Current;
                if (s == null || s.Stage != SwimSensorStage.Downloading || s.ToDownload <= 0)
                    return -1;

                return Math.Min(1.0, (double)s.Downloaded / s.ToDownload);
            }
        }

        /// <summary>(2.55.0) The calibration of the sensor goes on (it records still poses).</summary>
        public static bool Calibrating
        {
            get { lock (locker) return calibrating; }
        }

        /// <summary>Where the calibration is, or how it went (in the language of the analysis).</summary>
        public static string CalibrationText
        {
            get { lock (locker) return calibrationText; }
        }

        /// <summary>The last log saved ("" when none yet).</summary>
        public static string LastPath
        {
            get { lock (locker) return lastPath; }
        }

        private static SwimSensorSession Current
        {
            get { lock (locker) return session; }
        }

        /// <summary>(2.55.0) The battery of the sensor connected now (%), -1 when not known.</summary>
        public static int Battery
        {
            get
            {
                SwimSensorSession s = Current;
                return s != null ? s.Battery : -1;
            }
        }

        /// <summary>(2.55.0) The calibration of the sensor connected now (null: none yet, or not connected).</summary>
        public static SwimImuCalibration CalibrationNow
        {
            get
            {
                SwimSensorSession s = Current;
                return s != null && s.Hello != null ? CalibrationOf(s.Hello.Serial) : null;
            }
        }
        #endregion

        #region Settings
        public static void SetOn(bool on)
        {
            SwimSensorSettings s = Settings;
            lock (locker)
                s.On = on;

            s.Save();
            log.WarnFormat("Motion sensor {0}.", on ? "on" : "off");
            if (on)
                Run("connect", ConnectJob);
            else
                Run("let go", DisconnectJob);

            Raise();
        }

        /// <summary>Another sensor (its name; "" for the only one heard). Not while it records.</summary>
        public static bool Choose(string name)
        {
            SwimSensorSession s = Current;
            if (s != null && s.Logging)
                return false;

            SwimSensorSettings settingsNow = Settings;
            lock (locker)
                settingsNow.Name = name ?? "";

            settingsNow.Save();
            Run("let go", DisconnectJob);
            if (settingsNow.On)
                Run("connect", ConnectJob);

            Raise();
            return true;
        }

        public static void SetRate(int rate)
        {
            SwimSensorSettings s = Settings;
            lock (locker)
                s.Rate = rate == 104 ? 104 : 208;

            s.Save();
            Raise();
        }

        /// <summary>(2.55.0) The videos come down by themselves after the stop (Wi-Fi).</summary>
        public static void SetAutoVideos(bool on)
        {
            SwimSensorSettings s = Settings;
            lock (locker)
                s.AutoVideos = on;

            s.Save();
            log.WarnFormat("Videos after the stop {0}.", on ? "on" : "off");
            Raise();
        }

        /// <summary>
        /// (2.55.6) How much later than the clock of this computer the videos heard its horn, measured by «όλα μαζί». (2.56.11) Only a
        /// horn the swimmer started right after (SwimTakeTogether.StartFollows) and that fits (HornLateFits): the median of the last 7.
        /// </summary>
        public static void SetHornLate(double seconds)
        {
            if (!SwimSensorSettings.HornLateFits(seconds))
            {
                log.WarnFormat(CultureInfo.InvariantCulture, "Motion sensor: a horn heard {0:0.000} s after the clock of the computer not taken (it cannot be).", seconds);
                return;
            }

            SwimSensorSettings s = Settings;
            double median;
            lock (locker)
            {
                s.HornLates = s.HornLates ?? new List<double>();
                s.HornLates.Add(Math.Round(seconds, 4));
                while (s.HornLates.Count > 7)
                    s.HornLates.RemoveAt(0);
                median = Math.Round(SwimSensorSettings.Median(s.HornLates), 4);
                s.HornLate = median;
            }

            s.Save();
            log.WarnFormat(CultureInfo.InvariantCulture, "Motion sensor: the horn of this computer heard {0:0.000} s after its clock said it; {1:0.000} s taken for the horns not heard yet (the median of the last {2}).",
                seconds, median, s.HornLates.Count);
        }

        /// <summary>(2.55.0) The window of the data of the sensor opens by itself after the stop.</summary>
        public static void SetAutoResults(bool on)
        {
            SwimSensorSettings s = Settings;
            lock (locker)
                s.AutoResults = on;

            s.Save();
            Raise();
        }

        /// <summary>(2.55.0) The panel of the athlete under the screens of the GoPro cameras in one line, or whole.</summary>
        public static void SetDeckFolded(bool folded)
        {
            SwimSensorSettings s = Settings;
            lock (locker)
                s.DeckFolded = folded;

            s.Save();
        }

        /// <summary>Connects now (to see its battery before the recordings).</summary>
        public static void ConnectNow()
        {
            Run("connect", ConnectJob);
        }
        #endregion

        #region The calibration of the sensor
        /// <summary>
        /// Starts the calibration: the sensor records (104 Hz) while it is laid still on each of its six sides. False while it records
        /// a recording of the cameras or calibrates already.
        /// </summary>
        public static bool StartCalibration()
        {
            lock (locker)
            {
                if (recordingTake != null || calibrating)
                    return false;
                calibrating = true;
                calibrationText = SwimLang.T("σύνδεση…");
            }

            Run("calibration", async () =>
            {
                SwimSensorSession s = await EnsureSessionAsync(ConnectFind).ConfigureAwait(false);
                if (s == null)
                {
                    EndCalibrationWith(Status);
                    return;
                }

                s.Rate = 104;
                bool ok = await s.StartAsync(CancellationToken.None).ConfigureAwait(false);
                if (!ok)
                {
                    EndCalibrationWith(SwimLang.T("δεν ξεκίνησε") + ": " + s.Status);
                    return;
                }

                SetCalibrationText(SwimLang.T("γράφει: άφησέ τον ακίνητο 3 δευτερόλεπτα σε κάθε πλευρά του, και μετά «Τέλος»"));
            });

            Raise();
            return true;
        }

        /// <summary>Ends the calibration: the log comes down, its still poses give the zero and the scale of the accelerometer, kept by its serial.</summary>
        public static void EndCalibration()
        {
            Run("calibration end", async () =>
            {
                SwimSensorSession s = Current;
                if (s == null || !Calibrating || !s.Logging)
                    return;

                SetCalibrationText(SwimLang.T("κλείνει και κατεβαίνει η καταγραφή…"));
                List<SwimSensorLogEntry> entries = await s.CloseAsync(CancellationToken.None).ConfigureAwait(false);
                if (entries == null)
                {
                    EndCalibrationWith(s.Status);
                    return;
                }

                string path = Path.Combine(Software.SettingsDirectory, "SwimSensorCalibration.sbem");
                SwimSensorResult result = await s.SaveAsync(entries.OrderBy(e => e.Id).Last(), path, CancellationToken.None).ConfigureAwait(false);
                if (!result.Ok)
                {
                    EndCalibrationWith(result.Problem ?? s.Status);
                    return;
                }

                SwimImuRecording rec = SwimSbem.Decode(result.Bytes);
                List<double[]> poses = SwimImuCalibration.StillPoses(rec);
                string problem;
                SwimImuCalibration c = SwimImuCalibration.Fit(poses, out problem);
                if (c == null)
                {
                    log.WarnFormat("Motion sensor: no calibration ({0}).", problem);
                    string why = poses.Count < 6 ? SwimLang.F($"βρέθηκαν {poses.Count} ακίνητες πλευρές από τις 6: άφησέ τον περισσότερο ακίνητο σε κάθε πλευρά") :
                        problem != null && problem.Contains("not seen") ? SwimLang.T("δεν γύρισε σε όλες τις πλευρές του (κάθε άξονας πάνω και κάτω)") :
                        SwimLang.T("δεν ήταν αρκετά ακίνητος: ξαναδοκίμασε πάνω σε τραπέζι");
                    EndCalibrationWith("⚠ " + why);
                    return;
                }

                SwimSensorHello hello = s.Hello;
                c.Serial = hello != null && !string.IsNullOrEmpty(hello.Serial) ? hello.Serial : s.Name;
                SwimImuCalibrations.Keep(c);
                log.WarnFormat("Motion sensor {0} calibrated: zero {1:0.000} {2:0.000} {3:0.000} m/s², scale {4:0.0000} {5:0.0000} {6:0.0000}, left {7:0.000} m/s².",
                    c.Serial, c.Bias[0], c.Bias[1], c.Bias[2], c.Scale[0], c.Scale[1], c.Scale[2], c.Residual);
                EndCalibrationWith("✓ " + SwimLang.F($"βαθμονομήθηκε: μηδέν {c.Bias[0]:0.000} / {c.Bias[1]:0.000} / {c.Bias[2]:0.000} m/s², κλίμακα {c.Scale[0]:0.000} / {c.Scale[1]:0.000} / {c.Scale[2]:0.000}· το σφάλμα από {c.ResidualBefore:0.000} έγινε {c.Residual:0.000} m/s²"));

                // (2.55.3) The calibration kept: the logbook of the sensor emptied (after the message: it may take a few seconds).
                await TidyAsync(s, true).ConfigureAwait(false);
            });
        }

        /// <summary>The calibration of a sensor, by its serial (null: none yet).</summary>
        public static SwimImuCalibration CalibrationOf(string serial)
        {
            return SwimImuCalibrations.Of(serial);
        }

        private static void SetCalibrationText(string text)
        {
            lock (locker)
                calibrationText = text ?? "";

            Raise();
        }

        private static void EndCalibrationWith(string text)
        {
            lock (locker)
            {
                calibrating = false;
                calibrationText = text ?? "";
            }

            Raise();
        }
        #endregion

        #region The recordings of the cameras
        /// <summary>A recording of the cameras started (SwimGoProTakes): the sensor records with it.</summary>
        internal static void TakeStarted(string takeId)
        {
            if (!Available || !On)
                return;

            // Not during its calibration (it records its still poses).
            if (Calibrating)
            {
                log.Warn("Motion sensor: a recording of the cameras during its calibration; the sensor does not record it.");
                return;
            }

            // A download going on stops: the log stays on the sensor and comes down after this recording.
            Interlocked.Increment(ref startsWaiting);
            CancelFetch();
            Run("start", () => StartJob(takeId));
        }

        /// <summary>A recording of the cameras stopped (its first camera): the sensor stops, its log closes and comes down.</summary>
        internal static void TakeStopped(string takeId)
        {
            if (!Available)
                return;

            Run("stop", () => StopJob(takeId));
        }
        #endregion

        #region Jobs
        /// <summary>One job after the other, in the order asked.</summary>
        private static void Run(string what, Func<Task> job)
        {
            lock (locker)
            {
                chain = chain.ContinueWith(async previous =>
                {
                    try
                    {
                        await job().ConfigureAwait(false);
                    }
                    catch (Exception e)
                    {
                        log.Error("Motion sensor, " + what + ".", e);
                        SetLocal(SwimSensorStage.Failed, SwimLang.T("σφάλμα") + ": " + e.Message);
                    }
                    finally
                    {
                        Raise();
                    }
                }, TaskScheduler.Default).Unwrap();
            }
        }

        private static async Task ConnectJob()
        {
            // (2.55.4) «Σύνδεση τώρα» listens 30 s for the sensor (it was woken a moment before: «δεν ακούγεται» after 10 s at the pool).
            SwimSensorSession s = await EnsureSessionAsync(ConnectFind).ConfigureAwait(false);
            if (s != null && !s.IsConnected && !s.Logging)
                await s.ConnectAsync(CancellationToken.None).ConfigureAwait(false);

            // (2.55.4) Connected: the logs still waited for come down first (a download that did not come whole is fetched again here).
            if (s != null && s.IsConnected && !s.Logging && Waited(s.Name).Count > 0)
            {
                List<SwimSensorLogEntry> entries = await s.LogsAsync(CancellationToken.None).ConfigureAwait(false);
                if (entries != null)
                    await FetchPendingAsync(s, entries, false, FetchWay.Round).ConfigureAwait(false);
            }

            // (2.55.3) Connected (at «Σύνδεση τώρα»): its logbook emptied when none of its logs is waited for.
            await TidyAsync(s, true).ConfigureAwait(false);
        }

        /// <summary>(2.55.4) How long the log of a recording waits for its videos (coming down by themselves) at most.</summary>
        private static readonly TimeSpan VideosFirst = TimeSpan.FromMinutes(6);

        /// <summary>
        /// (2.55.4) While the videos of the recording come down by themselves (Wi-Fi) the log of its sensor waits (closed already: the
        /// sensor no longer records); a camera that waits to be tried again does not keep it. The next recording ends the wait (its
        /// log comes down after that one).
        /// </summary>
        private static async Task WaitVideosAsync(string takeId)
        {
            if (Volatile.Read(ref startsWaiting) > 0 || !SwimTakeAutoVideos.Busy(takeId))
                return;

            SetLocal(SwimSensorStage.Downloading, SwimLang.T("περιμένει να κατέβουν πρώτα τα βίντεο…"));
            DateTime start = DateTime.UtcNow;
            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                lock (locker)
                    fetching = cts;

                try
                {
                    while (Volatile.Read(ref startsWaiting) == 0 && SwimTakeAutoVideos.Busy(takeId) && DateTime.UtcNow - start < VideosFirst)
                        await Task.Delay(500, cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    lock (locker)
                        fetching = null;
                }
            }

            log.WarnFormat(CultureInfo.InvariantCulture, "Motion sensor: its log waited {0:0} s for the videos of the recording.", (DateTime.UtcNow - start).TotalSeconds);
            SetLocal(SwimSensorStage.Idle, "");
        }

        /// <summary>(2.55.4) How long «Σύνδεση τώρα» and the calibration listen for the sensor; a start of the cameras listens 10 s.</summary>
        private static readonly TimeSpan ConnectFind = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan StartFind = TimeSpan.FromSeconds(10);

        /// <summary>(2.55.4) The recordings whose log is on this sensor and waited for (not down yet).</summary>
        private static List<SwimTake> Waited(string name)
        {
            return SwimGoProTakes.Takes.Where(t => t.Sensor != null && t.Sensor.Pending && t.Sensor.Name == name).ToList();
        }

        /// <summary>
        /// (2.55.3) Empties the logbook of the sensor when none of its recordings waits to come down from it: the list of its logs must come
        /// whole in one answer after each stop, and a long one does not (at the pool, 5 logs on it: «δεν έδωσε τις καταγραφές του»).
        /// `always`: whatever its list (after the downloads, at «Σύνδεση τώρα», after the calibration); else only a long one (before a
        /// recording). Its logs are on the computer by then (the calibration kept, the recordings beside their videos).
        /// </summary>
        private static async Task TidyAsync(SwimSensorSession s, bool always)
        {
            if (s == null || s.Logging || !s.IsConnected || s.LogbookEmpty)
                return;

            List<SwimTake> waited = Waited(s.Name);
            if (waited.Count > 0)
            {
                if (always)
                    return;

                // (2.55.4) Before a recording: a logbook grown long with logs still waited for (downloads that did not come whole) is
                // emptied all the same, they given up: with 4 logs on it the stop of this recording would not find its log (5 logs did
                // not come in one answer at the pool, 4 did).
                int count = await s.LogCountAsync(CancellationToken.None).ConfigureAwait(false);
                if (count < 4)
                    return;

                foreach (SwimTake t in waited)
                    SwimGoProTakes.SetSensor(t.Id, x => x.Problem = SwimLang.T("η καταγραφή δεν κατέβηκε: ο αισθητήρας άδειασε για τις επόμενες"));

                log.WarnFormat("Motion sensor: {0} logs waited for given up before a recording: its logbook had {1}.", waited.Count,
                    count == int.MaxValue ? "too many for one answer" : count.ToString(CultureInfo.InvariantCulture));
                await s.TidyLogbookAsync(true, CancellationToken.None).ConfigureAwait(false);
                return;
            }

            await s.TidyLogbookAsync(always, CancellationToken.None).ConfigureAwait(false);
        }

        private static Task DisconnectJob()
        {
            SwimSensorSession s;
            SwimSensorBluetooth d;
            StopRetries();
            lock (locker)
            {
                // Not while it records: its stop closes the log first (and lets it go when the sensor is off).
                if (recordingTake != null)
                    return Task.FromResult(0);

                s = session;
                d = device;
                session = null;
                device = null;
                localStage = SwimSensorStage.Idle;
                localStatus = "";
            }

            if (s != null)
            {
                s.Changed -= SessionChanged;
                s.Dispose();
            }

            if (d != null)
                d.Dispose();

            return Task.FromResult(0);
        }

        private static async Task StartJob(string takeId)
        {
            try
            {
                SwimSensorSession s = await EnsureSessionAsync(StartFind).ConfigureAwait(false);
                if (s == null)
                {
                    string wanted = Settings.Name;
                    string why = Status;
                    SwimGoProTakes.SetSensor(takeId, x => { x.Name = wanted; x.Problem = why; });
                    return;
                }

                s.Rate = Settings.Rate;

                // (2.55.3) A logbook too long for one answer is emptied first (when nothing on it is waited for): the stop must find this log.
                if (!s.LogbookEmpty && !s.Logging)
                {
                    if (!s.IsConnected)
                        await s.ConnectAsync(CancellationToken.None).ConfigureAwait(false);
                    await TidyAsync(s, false).ConfigureAwait(false);
                }

                bool ok = await s.StartAsync(CancellationToken.None).ConfigureAwait(false);
                SwimSensorHello hello = s.Hello;
                DateTime started = ok ? s.StartedUtc.ToLocalTime() : DateTime.Now;
                string name = s.Name;
                string serial = hello != null ? hello.Serial : "";
                int rate = s.Rate;
                string problem = ok ? "" : s.Status;
                SwimGoProTakes.SetSensor(takeId, x =>
                {
                    x.Name = name;
                    x.Serial = serial;
                    x.Rate = rate;
                    x.Start = started;
                    x.Problem = problem;
                });

                lock (locker)
                    recordingTake = ok ? takeId : null;

                log.WarnFormat("Motion sensor: {0}.", ok ? "recording with the cameras" : "did not start (" + s.Status + ")");
            }
            finally
            {
                Interlocked.Decrement(ref startsWaiting);
            }
        }

        private static async Task StopJob(string takeId)
        {
            SwimSensorSession s;
            lock (locker)
            {
                if (recordingTake != takeId)
                    return;

                recordingTake = null;
                s = session;
            }

            if (s == null)
                return;

            List<SwimSensorLogEntry> entries = await s.CloseAsync(CancellationToken.None).ConfigureAwait(false);
            DateTime stopped = s.StoppedUtc.ToLocalTime();
            if (entries == null)
            {
                string why = s.Status;
                SwimGoProTakes.SetSensor(takeId, x => { x.Stop = stopped; x.Problem = why; });
            }
            else
            {
                SwimSensorLogEntry last = entries.OrderBy(e => e.Id).Last();
                SwimGoProTakes.SetSensor(takeId, x => { x.Stop = stopped; x.LogId = last.Id; x.Size = (long)last.Size; });

                // (2.55.4) The videos of the recording first (Wi-Fi), then the log of its sensor (Bluetooth): one at a time on the radio
                // of the computer (at the pool, the two together, the log came at 1 kB/s and its link dropped).
                await WaitVideosAsync(takeId).ConfigureAwait(false);
                await FetchPendingAsync(s, entries, false, FetchWay.Quick).ConfigureAwait(false);

                // (2.55.3) All its logs on the computer: its logbook emptied, so that the next stop finds its log in one answer.
                if (Volatile.Read(ref startsWaiting) == 0)
                    await TidyAsync(s, true).ConfigureAwait(false);

                // (2.55.4) Its link lost in a download: made again (20 s at most, stopped by the next recording), so that the sensor
                // stays awake for the next recording.
                if (On && !s.IsConnected && !s.Logging && Volatile.Read(ref startsWaiting) == 0)
                {
                    using (CancellationTokenSource cts = new CancellationTokenSource())
                    {
                        lock (locker)
                            fetching = cts;

                        if (Volatile.Read(ref startsWaiting) > 0)
                            cts.Cancel();

                        try
                        {
                            await s.KeepAsync(cts.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                        }
                        finally
                        {
                            lock (locker)
                                fetching = null;
                        }
                    }
                }
            }

            // The sensor turned off while it recorded: let go now.
            if (!On)
                await DisconnectJob().ConfigureAwait(false);
        }

        /// <summary>
        /// The logs of this sensor on it and not downloaded yet, the latest recording first; a recording that starts stops the
        /// download (they come down after it). (2.56.3) `byItself`: tried again by itself (RetryJob), the time of the tries not counted
        /// again from now; a short fetch (FetchWay.Probe): none after the first that does not come.
        /// </summary>
        private static async Task FetchPendingAsync(SwimSensorSession s, List<SwimSensorLogEntry> entries, bool byItself, FetchWay way)
        {
            bool probe = way == FetchWay.Probe;
            List<SwimTake> pending = SwimGoProTakes.Takes
                .Where(t => t.Sensor != null && t.Sensor.Pending && t.Sensor.Name == s.Name)
                .OrderByDescending(t => t.Start)
                .ToList();

            foreach (SwimTake take in pending)
            {
                if (Volatile.Read(ref startsWaiting) > 0)
                    return;

                SwimSensorLogEntry entry = entries.FirstOrDefault(e => e.Id == take.Sensor.LogId);
                if (entry == null)
                {
                    SwimGoProTakes.SetSensor(take.Id, x => x.Problem = SwimLang.T("η καταγραφή δεν υπάρχει πια στον αισθητήρα"));
                    continue;
                }

                string path = SensorPath(take);
                SwimSensorResult result;
                saving = true;
                try
                {
                    using (CancellationTokenSource cts = new CancellationTokenSource())
                    {
                        lock (locker)
                            fetching = cts;

                        if (Volatile.Read(ref startsWaiting) > 0)
                            cts.Cancel();

                        try
                        {
                            result = await s.SaveAsync(entry, path, cts.Token, probe ? 1 : s.FetchTries, way != FetchWay.Round).ConfigureAwait(false);
                        }
                        finally
                        {
                            lock (locker)
                                fetching = null;
                        }
                    }

                    if (result.Cancelled)
                    {
                        log.WarnFormat("Motion sensor: the download of log {0} stopped by the next recording.", entry.Id);
                        return;
                    }

                    if (!result.Ok)
                    {
                        // (2.55.4) A log that did not come whole stays on the sensor, waited for (its logbook is not emptied meanwhile).
                        // (2.56.3) Tried again by itself (RetryJob), after the next stop and at «Σύνδεση τώρα»; never given up for its tries.
                        int tries = take.Sensor.Tries + (probe ? 0 : 1);
                        SwimGoProTakes.SetSensor(take.Id, x =>
                        {
                            x.Tries = Math.Max(1, tries);
                            x.Problem = "";
                        });

                        if (probe)
                            log.DebugFormat("Motion sensor: log {0} did not come whole in a short fetch: tried again by itself.", entry.Id);
                        else
                            log.WarnFormat(CultureInfo.InvariantCulture, "Motion sensor: log {0} did not come whole ({1} {2}): it stays on the sensor, tried again by itself every {3:0} s and after the next stop.",
                                entry.Id, Math.Max(1, tries), tries <= 1 ? "time" : "times", RetryEvery.TotalSeconds);
                        SetLocal(SwimSensorStage.Failed, SwimLang.T("η καταγραφή δεν κατέβηκε ακόμα · ξαναδοκιμάζει μόνη της: φέρε τον αισθητήρα έξω από το νερό, κοντά στον υπολογιστή"));
                        StartRetries(!byItself);

                        // A short fetch that did not come: the others not now (the sensor is out of reach for them too).
                        if (probe)
                            return;
                        continue;
                    }

                    WriteCompanion(take, path, entry, result.Bytes);
                    SwimGoProTakes.SetSensor(take.Id, x => { x.Path = path; x.Problem = ""; });
                    lock (locker)
                        lastPath = path;

                    log.WarnFormat("Motion sensor: log {0} saved ({1} bytes){2}.", entry.Id, result.Bytes.Length,
                        take.Sensor.Tries > 0 ? string.Format(CultureInfo.InvariantCulture, ", after {0} rounds that did not come whole{1}", take.Sensor.Tries, byItself ? ", tried again by itself" : "") : "");
                }
                finally
                {
                    saving = false;
                    Raise();
                }

                RaiseSaved(take.Id, path);
            }
        }

        /// <summary>(2.56.3) The logs that did not come whole tried again by itself every RetryEvery; `fresh`: for RetryFor from now.</summary>
        private static void StartRetries(bool fresh)
        {
            lock (locker)
            {
                if (fresh || retrySince == DateTime.MinValue)
                    retrySince = DateTime.UtcNow;

                if (retryTimer == null)
                {
                    retryRounds = 0;
                    retryTimer = new System.Threading.Timer(_ => RetryTick(), null, RetryEvery, RetryEvery);
                }
            }
        }

        private static void StopRetries()
        {
            lock (locker)
            {
                if (retryTimer != null)
                {
                    retryTimer.Dispose();
                    retryTimer = null;
                }

                retrySince = DateTime.MinValue;
            }
        }

        /// <summary>(2.56.3) One try by itself in the line of the jobs, never two waiting there.</summary>
        private static void RetryTick()
        {
            if (Interlocked.CompareExchange(ref retryQueued, 1, 0) != 0)
                return;

            Run("retry", async () =>
            {
                try
                {
                    await RetryJob().ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Exchange(ref retryQueued, 0);
                }
            });
        }

        /// <summary>
        /// (2.56.3) The logs of the sensor still waited for, tried again by itself: not while it records or a recording starts, nor
        /// while the videos of a recording come down (Wi-Fi), nor during its calibration. A short fetch (a slow one ends at once: the
        /// sensor still in the water or far away), a whole round every RetryRoundEvery-th time. Once none is waited for, the tries end
        /// and its logbook is emptied; RetryFor after the last failed round they end too (the logs then come down after the next stop
        /// or at «Σύνδεση τώρα»). A recording that starts stops a try at once.
        /// </summary>
        private static async Task RetryJob()
        {
            SwimSensorSession s;
            string recording;
            DateTime since;
            lock (locker)
            {
                s = session;
                recording = recordingTake;
                since = retrySince;
            }

            if (s == null || !On || Waited(s.Name).Count == 0)
            {
                StopRetries();
                return;
            }

            if (since != DateTime.MinValue && DateTime.UtcNow - since > RetryFor)
            {
                log.WarnFormat(CultureInfo.InvariantCulture, "Motion sensor: the logs still on the sensor no longer tried again by themselves after {0:0} min: they come down after the next stop or at «Σύνδεση τώρα».",
                    RetryFor.TotalMinutes);
                StopRetries();
                return;
            }

            if (recording != null || Calibrating || s.Logging || Volatile.Read(ref startsWaiting) > 0 || SwimTakeAutoVideos.AnyBusy)
                return;

            List<SwimSensorLogEntry> entries = null;
            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                lock (locker)
                    fetching = cts;

                try
                {
                    if (Volatile.Read(ref startsWaiting) > 0)
                        cts.Cancel();

                    if (!s.IsConnected && !await s.KeepAsync(RetryReach, cts.Token).ConfigureAwait(false))
                        return;

                    entries = await s.LogsAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                finally
                {
                    lock (locker)
                        fetching = null;
                }
            }

            if (entries == null || Volatile.Read(ref startsWaiting) > 0)
                return;

            int round;
            lock (locker)
                round = ++retryRounds;

            await FetchPendingAsync(s, entries, true, round % RetryRoundEvery != 0 ? FetchWay.Probe : FetchWay.Round).ConfigureAwait(false);
            if (Waited(s.Name).Count == 0)
            {
                StopRetries();
                if (Volatile.Read(ref startsWaiting) == 0)
                    await TidyAsync(s, true).ConfigureAwait(false);
            }
        }

        /// <summary>The session with the sensor of the settings, found (`find` at most; 30 s at «Σύνδεση τώρα») and made when there is none. Null: not found.</summary>
        private static async Task<SwimSensorSession> EnsureSessionAsync(TimeSpan find)
        {
            SwimSensorSession s = Current;
            if (s != null)
                return s;

            string name = Settings.Name;
            SetLocal(SwimSensorStage.Connecting, SwimLang.T("αναζήτηση…"));
            SwimSensorBluetooth found = await SwimSensorBluetooth.FindAsync(name, find, CancellationToken.None).ConfigureAwait(false);
            if (found == null)
            {
                int heard = SwimSensorBluetooth.Around(TimeSpan.FromSeconds(15)).Count;
                log.WarnFormat(CultureInfo.InvariantCulture, "Motion sensor: not heard in {0:0} s ({1} sensors heard{2}).", find.TotalSeconds, heard,
                    SwimSensorBluetooth.ListenError != null ? ", the listening: " + SwimSensorBluetooth.ListenError : "");
                string why = !string.IsNullOrEmpty(name) ? SwimLang.T("δεν ακούγεται: είναι ανοιχτός και κοντά;") :
                    heard > 1 ? SwimLang.T("ακούγονται πολλοί: διάλεξε έναν") : SwimLang.T("δεν ακούγεται κανένας αισθητήρας");
                SetLocal(SwimSensorStage.Failed, why);
                return null;
            }

            if (string.IsNullOrEmpty(name))
            {
                SwimSensorSettings now = Settings;
                lock (locker)
                    now.Name = found.Name;
                now.Save();
            }

            s = new SwimSensorSession(found) { Rate = Settings.Rate };
            s.Changed += SessionChanged;
            // (2.55.2) Each step of the sensor in the log of the program at the level the daily keeps (WARN): what happened with it at the
            // pool can be read afterwards (a few lines an attempt: its connection, its firmware and battery, the start, the stop, the log).
            s.Trace += text => log.WarnFormat("Motion sensor: {0}", text);
            lock (locker)
            {
                session = s;
                device = found;
                localStage = SwimSensorStage.Idle;
                localStatus = "";
            }

            return s;
        }

        private static void CancelFetch()
        {
            lock (locker)
            {
                if (fetching != null)
                    fetching.Cancel();
            }
        }
        #endregion

        #region Files
        /// <summary>Where the log of a recording goes: next to its videos, named as them with the sensor as camera (.sbem).</summary>
        public static string SensorPath(SwimTake take)
        {
            string root = SwimGoProTakes.Root;
            if (string.IsNullOrWhiteSpace(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Kinovea Swim");

            string video = SwimGoProTakes.TargetPath(root, take, FileAlias, 0);
            return SwimGoProTakes.FreePath(Path.ChangeExtension(video, ".sbem"), null);
        }

        /// <summary>
        /// Next to the log (.json): what the analysis needs to put it on the videos — the sensor, its rate, when it recorded and the
        /// horns of the start signal (UTC, the clock of the computer that the sensor took at its start), the kind and the style.
        /// </summary>
        private static void WriteCompanion(SwimTake take, string path, SwimSensorLogEntry entry, byte[] bytes)
        {
            try
            {
                SwimTakeSensor sensor = take.Sensor ?? new SwimTakeSensor();
                JObject o = new JObject();
                o["format"] = "Kinovea Swim motion sensor 1";
                o["sensor"] = sensor.Name ?? "";
                o["serial"] = sensor.Serial ?? "";
                o["rate"] = sensor.Rate;
                o["startUtc"] = sensor.Start == DateTime.MinValue ? "" : sensor.Start.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
                o["stopUtc"] = sensor.Stop == DateTime.MinValue ? "" : sensor.Stop.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
                o["hornsUtc"] = new JArray((take.Signals ?? new List<DateTime>()).Select(h => h.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)));
                SwimTakeDetails d = take.Details ?? new SwimTakeDetails();
                o["kind"] = d.Kind ?? "";
                o["style"] = d.Style ?? "";
                o["distance"] = d.Distance;
                o["log"] = entry.Id;
                o["bytes"] = bytes.Length;

                // The calibration of its accelerometer (the analysis on another computer finds it here).
                SwimImuCalibration calibration = SwimImuCalibrations.Of(sensor.Serial);
                if (calibration != null)
                    o["calibration"] = JObject.FromObject(calibration);
                File.WriteAllText(Path.ChangeExtension(path, ".json"), o.ToString(Formatting.Indented), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                log.Error("Could not write the companion of the log of the motion sensor.", e);
            }
        }
        #endregion

        #region The menu of the row
        /// <summary>The menu of the sensor (the button of the row of the capture screens).</summary>
        public static ContextMenuStrip Menu(IWin32Window owner)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = true;

            ToolStripMenuItem title = new ToolStripMenuItem(SwimLang.T("Αισθητήρας κίνησης (Movesense)")) { Enabled = false };
            title.Font = new Font(menu.Font, FontStyle.Bold);
            menu.Items.Add(title);
            string status = Status;
            if (!string.IsNullOrEmpty(status))
                menu.Items.Add(new ToolStripMenuItem(status) { Enabled = false });

            ToolStripMenuItem on = new ToolStripMenuItem(SwimLang.T("Γράφει με κάθε εγγραφή των καμερών")) { Checked = On };
            on.Click += (s, e) => SetOn(!On);
            menu.Items.Add(on);
            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add(new ToolStripMenuItem(SwimLang.T("Αισθητήρες κοντά")) { Enabled = false });
            IList<MotionSensorSighting> heard = SwimSensorBluetooth.Around(TimeSpan.FromSeconds(20));
            string chosen = Settings.Name;
            foreach (MotionSensorSighting sighting in heard)
            {
                string name = sighting.Name;
                ToolStripMenuItem item = new ToolStripMenuItem(name + "   " + sighting.Rssi.ToString(CultureInfo.InvariantCulture) + " dBm") { Checked = name == chosen };
                item.Click += (s, e) =>
                {
                    if (!Choose(name))
                        MessageBox.Show(owner, SwimLang.T("Ο αισθητήρας γράφει τώρα: άλλαξέ τον μετά το «Στοπ»."), SwimLang.T("Αισθητήρας κίνησης"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                };
                menu.Items.Add(item);
            }

            if (!string.IsNullOrEmpty(chosen) && heard.All(x => x.Name != chosen))
                menu.Items.Add(new ToolStripMenuItem(chosen + "   " + SwimLang.T("(δεν ακούγεται τώρα)")) { Checked = true, Enabled = false });

            if (heard.Count == 0)
            {
                string why = SwimSensorBluetooth.ListenError;
                menu.Items.Add(new ToolStripMenuItem(why != null ? SwimLang.T("Το Bluetooth δεν ακούει") + ": " + why :
                    SwimLang.T("κανένας ακόμα · άνοιξε ξανά το μενού σε λίγα δευτερόλεπτα")) { Enabled = false });
            }

            ToolStripMenuItem rate = new ToolStripMenuItem(SwimLang.T("Συχνότητα καταγραφής"));
            foreach (int hz in new[] { 104, 208 })
            {
                int value = hz;
                ToolStripMenuItem item = new ToolStripMenuItem(value == 104 ? SwimLang.T("104 Hz · κατεβαίνει πιο γρήγορα") : SwimLang.T("208 Hz · πιο λεπτομερής")) { Checked = Settings.Rate == value };
                item.Click += (s, e) => SetRate(value);
                rate.DropDownItems.Add(item);
            }

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(rate);

            // (2.55.0) After the stop: the data of the sensor at once, the videos behind (by themselves).
            ToolStripMenuItem results = new ToolStripMenuItem(SwimLang.T("Τα δεδομένα του ανοίγουν μόνα τους μετά το «Στοπ»")) { Checked = Settings.AutoResults };
            results.Click += (s, e) => SetAutoResults(!Settings.AutoResults);
            menu.Items.Add(results);
            ToolStripMenuItem videos = new ToolStripMenuItem(SwimLang.T("Τα βίντεο κατεβαίνουν μόνα τους μετά το «Στοπ» (Wi-Fi)")) { Checked = Settings.AutoVideos };
            videos.Click += (s, e) =>
            {
                if (!Settings.AutoVideos)
                {
                    string text = SwimLang.T("Μετά από κάθε «Στοπ» ο υπολογιστής μπαίνει με τη σειρά στο Wi-Fi κάθε κάμερας και κατεβάζει τα βίντεο της εγγραφής: όσο κρατά δεν έχει ίντερνετ (με ένα Wi-Fi) και μετά ξαναγυρίζει μόνος του στο δίκτυό του.\n\nΜια κάμερα που γράφει ακόμα ή είναι μέσα στο νερό περιμένει. Η επόμενη «Έναρξη» σταματά το κατέβασμα, που συνεχίζει μετά το «Στοπ» της.\n\nΝα κατεβαίνουν μόνα τους;");
                    if (MessageBox.Show(owner, text, SwimLang.T("Αισθητήρας κίνησης"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                        return;
                }

                SetAutoVideos(!Settings.AutoVideos);
            };
            menu.Items.Add(videos);
            string lastLog = LastPath;
            if (!string.IsNullOrEmpty(lastLog) && File.Exists(lastLog))
            {
                ToolStripMenuItem show = new ToolStripMenuItem(SwimLang.T("Τα δεδομένα της τελευταίας καταγραφής"));
                show.Click += (s, e) => FormSwimSensorResults.ShowLog(owner, lastLog);
                menu.Items.Add(show);
            }

            // (2.56.11) The data of an attempt of before: the window opens by itself only after its stop, and «the last» only in this
            // session of Kinovea (after an update the attempts of the day had no way back to it). The latest recordings with their log
            // on this computer, the newest first.
            try
            {
                List<SwimTake> withLog = SwimGoProTakes.Takes
                    .Where(t => !t.IsPart && t.Sensor != null && !string.IsNullOrEmpty(t.Sensor.Path) && File.Exists(t.Sensor.Path))
                    .OrderByDescending(t => t.Start).Take(12).ToList();
                if (withLog.Count > 0)
                {
                    ToolStripMenuItem attempts = new ToolStripMenuItem(SwimLang.T("Τα δεδομένα μιας προσπάθειας"));
                    foreach (SwimTake t in withLog)
                    {
                        SwimTake take = t;
                        string who = take.Details != null && !string.IsNullOrWhiteSpace(take.Details.Athlete) ? take.Details.Athlete.Trim() : "";
                        string kind = take.Details != null ? take.Details.KindName : "";
                        string when = take.Start.ToString(take.Start.Date == DateTime.Today ? "HH:mm:ss" : "d/M HH:mm", CultureInfo.InvariantCulture);
                        ToolStripMenuItem item = new ToolStripMenuItem(when + (who.Length > 0 ? "  ·  " + who : "") + (kind.Length > 0 ? "  ·  " + kind : ""));
                        item.Click += (s, e) => FormSwimSensorResults.ShowLog(owner, take.Sensor.Path, take.Id);
                        attempts.DropDownItems.Add(item);
                    }

                    menu.Items.Add(attempts);
                }
            }
            catch (Exception e)
            {
                log.Error("The attempts with a log could not be listed in the menu of the sensor.", e);
            }

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem connect = new ToolStripMenuItem(SwimLang.T("Σύνδεση τώρα (μπαταρία)")) { Enabled = Stage != SwimSensorStage.Recording };
            connect.Click += (s, e) => ConnectNow();
            menu.Items.Add(connect);

            // (2.55.0) The calibration of its accelerometer, once for each sensor.
            SwimSensorSession current = Current;
            SwimImuCalibration known = current != null && current.Hello != null ? CalibrationOf(current.Hello.Serial) : null;
            string calibrateText = SwimLang.T("Βαθμονόμηση του αισθητήρα…") + (known != null ? "   ✓ " + known.When.ToString("d/M/yyyy", CultureInfo.InvariantCulture) : "");
            ToolStripMenuItem calibrate = new ToolStripMenuItem(calibrateText) { Enabled = Stage != SwimSensorStage.Recording };
            calibrate.Click += (s, e) => FormSwimSensorCalibration.ShowWindow(owner);
            menu.Items.Add(calibrate);

            string last = LastPath;
            if (!string.IsNullOrEmpty(last) && File.Exists(last))
            {
                ToolStripMenuItem folder = new ToolStripMenuItem(SwimLang.T("Ο φάκελος της τελευταίας καταγραφής"));
                folder.Click += (s, e) =>
                {
                    try { Process.Start("explorer.exe", "/select,\"" + last + "\""); }
                    catch (Exception ex) { log.Error("Could not open the folder of the log.", ex); }
                };
                menu.Items.Add(folder);
            }

            return menu;
        }
        #endregion

        /// <summary>A step of the session: it says where the sensor is again (an error of here is behind it).</summary>
        private static void SessionChanged()
        {
            lock (locker)
            {
                localStage = SwimSensorStage.Idle;
                localStatus = "";
            }

            Raise();
        }

        private static void SetLocal(SwimSensorStage stage, string status)
        {
            lock (locker)
            {
                localStage = stage;
                localStatus = status ?? "";
            }

            Raise();
        }

        private static void RaiseSaved(string takeId, string path)
        {
            Action<string, string> saved = Saved;
            if (saved == null)
                return;

            try { saved(takeId, path); }
            catch (Exception e) { log.Error("Error in a listener of the saved logs of the motion sensor.", e); }
        }

        private static void Raise()
        {
            Action changed = Changed;
            if (changed == null)
                return;

            try { changed(); }
            catch (Exception e) { log.Error("Error in a listener of the motion sensor.", e); }
        }
    }
}
