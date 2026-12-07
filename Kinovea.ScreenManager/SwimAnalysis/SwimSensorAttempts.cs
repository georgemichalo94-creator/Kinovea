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
            return settings;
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
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>Where the sensor is changed (on any thread).</summary>
        public static event Action Changed;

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

                return s == null || local != SwimSensorStage.Idle ? local : s.Stage;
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

        /// <summary>The last log saved ("" when none yet).</summary>
        public static string LastPath
        {
            get { lock (locker) return lastPath; }
        }

        private static SwimSensorSession Current
        {
            get { lock (locker) return session; }
        }
        #endregion

        #region Settings
        public static void SetOn(bool on)
        {
            SwimSensorSettings s = Settings;
            lock (locker)
                s.On = on;

            s.Save();
            log.DebugFormat("Motion sensor {0}.", on ? "on" : "off");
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

        /// <summary>Connects now (to see its battery before the recordings).</summary>
        public static void ConnectNow()
        {
            Run("connect", ConnectJob);
        }
        #endregion

        #region The recordings of the cameras
        /// <summary>A recording of the cameras started (SwimGoProTakes): the sensor records with it.</summary>
        internal static void TakeStarted(string takeId)
        {
            if (!Available || !On)
                return;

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
            SwimSensorSession s = await EnsureSessionAsync().ConfigureAwait(false);
            if (s != null && !s.IsConnected && !s.Logging)
                await s.ConnectAsync(CancellationToken.None).ConfigureAwait(false);
        }

        private static Task DisconnectJob()
        {
            SwimSensorSession s;
            SwimSensorBluetooth d;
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
                SwimSensorSession s = await EnsureSessionAsync().ConfigureAwait(false);
                if (s == null)
                {
                    string wanted = Settings.Name;
                    string why = Status;
                    SwimGoProTakes.SetSensor(takeId, x => { x.Name = wanted; x.Problem = why; });
                    return;
                }

                s.Rate = Settings.Rate;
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

                log.DebugFormat("Motion sensor: {0}.", ok ? "recording with the cameras" : "did not start (" + s.Status + ")");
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
                await FetchPendingAsync(s, entries).ConfigureAwait(false);
            }

            // The sensor turned off while it recorded: let go now.
            if (!On)
                await DisconnectJob().ConfigureAwait(false);
        }

        /// <summary>
        /// The logs of this sensor on it and not downloaded yet, the latest recording first; a recording that starts stops the
        /// download (they come down after it).
        /// </summary>
        private static async Task FetchPendingAsync(SwimSensorSession s, List<SwimSensorLogEntry> entries)
        {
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
                using (CancellationTokenSource cts = new CancellationTokenSource())
                {
                    lock (locker)
                        fetching = cts;

                    if (Volatile.Read(ref startsWaiting) > 0)
                        cts.Cancel();

                    try
                    {
                        result = await s.SaveAsync(entry, path, cts.Token).ConfigureAwait(false);
                    }
                    finally
                    {
                        lock (locker)
                            fetching = null;
                    }
                }

                if (result.Cancelled)
                {
                    log.DebugFormat("Motion sensor: the download of log {0} stopped by the next recording.", entry.Id);
                    return;
                }

                if (!result.Ok)
                {
                    SwimGoProTakes.SetSensor(take.Id, x => x.Problem = result.Problem ?? "");
                    continue;
                }

                WriteCompanion(take, path, entry, result.Bytes);
                SwimGoProTakes.SetSensor(take.Id, x => { x.Path = path; x.Problem = ""; });
                lock (locker)
                    lastPath = path;

                log.DebugFormat("Motion sensor: log {0} saved ({1} bytes).", entry.Id, result.Bytes.Length);
            }
        }

        /// <summary>The session with the sensor of the settings, found (10 s at most) and made when there is none. Null: not found.</summary>
        private static async Task<SwimSensorSession> EnsureSessionAsync()
        {
            SwimSensorSession s = Current;
            if (s != null)
                return s;

            string name = Settings.Name;
            SetLocal(SwimSensorStage.Connecting, SwimLang.T("αναζήτηση…"));
            SwimSensorBluetooth found = await SwimSensorBluetooth.FindAsync(name, TimeSpan.FromSeconds(10), CancellationToken.None).ConfigureAwait(false);
            if (found == null)
            {
                int heard = SwimSensorBluetooth.Around(TimeSpan.FromSeconds(15)).Count;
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
            s.Trace += text => log.DebugFormat("Motion sensor: {0}", text);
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

            ToolStripMenuItem connect = new ToolStripMenuItem(SwimLang.T("Σύνδεση τώρα (μπαταρία)")) { Enabled = Stage != SwimSensorStage.Recording };
            connect.Click += (s, e) => ConnectNow();
            menu.Items.Add(connect);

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
