#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kinovea.Camera;

namespace Kinovea.ScreenManager
{
    /// <summary>(2.55.0) Where a camera of a recording is in the download of its video after the stop.</summary>
    public enum SwimAutoVideoState
    {
        /// <summary>In line: one camera at a time by Wi-Fi.</summary>
        Queued,

        /// <summary>Not yet: it still records, it is out of reach (under the water), its file is not on its card yet; tried again.</summary>
        Waiting,

        Downloading,
        Done,

        /// <summary>Given up (no screen, no folder of the videos, too long): the window of the recordings downloads it by hand.</summary>
        Failed
    }

    /// <summary>(2.55.0) A camera of a recording in the downloads after the stop: where it is, how much came, in words.</summary>
    public sealed class SwimAutoVideoCamera
    {
        public string Alias = "";
        public SwimAutoVideoState State = SwimAutoVideoState.Queued;
        public long Done;
        public long Total;
        public string Text = "";

        public SwimAutoVideoCamera Copy()
        {
            return (SwimAutoVideoCamera)MemberwiseClone();
        }
    }

    /// <summary>
    /// (2.55.0) The videos of a recording come down by themselves after its stop, by the Wi-Fi of the cameras, one camera at a time
    /// (the computer joins the Wi-Fi of each camera and goes back to its network), when chosen in the menu of the sensor. A camera
    /// still recording (one under the water hears the stop when it is out of it) or out of reach waits and is tried again every 15 s,
    /// for 10 minutes at most. The next recording stops a download going on (the cameras record): it goes on after the stop of that
    /// one, the latest recording first; what came whole is kept. When all the videos of a recording are on the computer it is said
    /// (Ready): its sensor and its videos can be seen together.
    /// </summary>
    public static class SwimTakeAutoVideos
    {
        private enum Outcome { AllDone, Waiting, GaveUp, Stopped }

        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly object locker = new object();

        // The recordings to download, the latest first; the cameras of each (for the windows); when each is given up.
        private static readonly List<string> queue = new List<string>();
        private static readonly Dictionary<string, List<SwimAutoVideoCamera>> cameras = new Dictionary<string, List<SwimAutoVideoCamera>>();
        private static readonly Dictionary<string, DateTime> giveUpAt = new Dictionary<string, DateTime>();
        private static CancellationTokenSource cancel;
        private static bool working;
        private static bool paused;
        private static string current = "";

        /// <summary>Seconds between two tries of the cameras that wait.</summary>
        public const int RetrySeconds = 15;

        /// <summary>Minutes after the stop after which a camera that never came is left to the window of the recordings.</summary>
        public const int GiveUpMinutes = 10;

        /// <summary>Where the downloads are changed (on any thread).</summary>
        public static event Action Changed;

        /// <summary>All the videos of a recording are on the computer (its id; on any thread).</summary>
        public static event Action<string> Ready;

        /// <summary>The videos come down by themselves after the stop (the menu of the sensor).</summary>
        public static bool On
        {
            get { return SwimSensorAttempts.Settings.AutoVideos; }
        }

        /// <summary>The recording whose videos come down now ("" when none).</summary>
        public static string Current
        {
            get { lock (locker) return current; }
        }

        /// <summary>
        /// (2.55.4) The videos of a recording come down now or are next in line (a camera downloading or in line; not one that waits to
        /// be tried again): the log of its sensor comes down after them, one at a time on the radio of the computer.
        /// </summary>
        public static bool Busy(string takeId)
        {
            if (string.IsNullOrEmpty(takeId) || !On)
                return false;

            lock (locker)
            {
                List<SwimAutoVideoCamera> list;
                if (paused || !queue.Contains(takeId) || !cameras.TryGetValue(takeId, out list))
                    return false;

                return list.Any(c => c.State == SwimAutoVideoState.Queued || c.State == SwimAutoVideoState.Downloading);
            }
        }

        /// <summary>
        /// (2.56.3) Videos of any recording come down now or are next in line (as Busy): the logs of the sensor tried again by themselves
        /// wait meanwhile (one at a time on the radio of the computer). A camera that waits to be tried again does not count.
        /// </summary>
        public static bool AnyBusy
        {
            get
            {
                if (!On)
                    return false;

                lock (locker)
                {
                    if (paused)
                        return false;

                    foreach (string id in queue)
                    {
                        List<SwimAutoVideoCamera> list;
                        if (cameras.TryGetValue(id, out list) && list.Any(c => c.State == SwimAutoVideoState.Queued || c.State == SwimAutoVideoState.Downloading))
                            return true;
                    }

                    return false;
                }
            }
        }

        /// <summary>The cameras of a recording in the downloads (copies; empty when it is not one of them).</summary>
        public static List<SwimAutoVideoCamera> CamerasOf(string takeId)
        {
            lock (locker)
            {
                List<SwimAutoVideoCamera> list;
                if (string.IsNullOrEmpty(takeId) || !cameras.TryGetValue(takeId, out list))
                    return new List<SwimAutoVideoCamera>();

                return list.Select(c => c.Copy()).ToList();
            }
        }

        /// <summary>A recording starts: a download going on stops (it goes on after the stop of this one).</summary>
        public static void TakeStarted()
        {
            CancellationTokenSource c;
            lock (locker)
            {
                paused = true;
                c = cancel;
            }

            if (c != null)
            {
                log.Debug("Videos after the stop: the next recording stops the download.");
                c.Cancel();
            }
        }

        /// <summary>A recording stopped: its videos come down (first), then those of the recordings before still waiting.</summary>
        public static void TakeStopped(string takeId)
        {
            bool start;
            lock (locker)
            {
                paused = false;
                start = !working && queue.Count > 0;
                if (start)
                    working = true;
            }

            if (On && !string.IsNullOrEmpty(takeId))
            {
                SwimTake take = SwimGoProTakes.Find(takeId);
                if (take != null && !take.IsPart && !take.IsContinuous && take.Cameras.Count > 0 && !take.AllDone)
                {
                    lock (locker)
                    {
                        queue.Remove(takeId);
                        queue.Insert(0, takeId);
                        giveUpAt[takeId] = DateTime.UtcNow.AddMinutes(GiveUpMinutes);
                        cameras[takeId] = take.Cameras.Select(c => new SwimAutoVideoCamera
                        {
                            Alias = c.Alias,
                            State = c.Done ? SwimAutoVideoState.Done : SwimAutoVideoState.Queued,
                            Text = c.Done ? SwimLang.T("στον υπολογιστή") : SwimLang.T("σε σειρά · μία κάμερα τη φορά από Wi-Fi")
                        }).ToList();

                        if (!working)
                        {
                            working = true;
                            start = true;
                        }
                    }

                    log.DebugFormat("Videos after the stop: the recording {0} in line ({1} cameras).", takeId, take.Cameras.Count);
                }
            }

            Raise();
            if (start)
                Task.Run(() => WorkAsync());
        }

        private static async Task WorkAsync()
        {
            try
            {
                while (true)
                {
                    string takeId;
                    CancellationToken token;
                    lock (locker)
                    {
                        if (paused || queue.Count == 0 || !On)
                        {
                            working = false;
                            current = "";
                            if (cancel != null)
                            {
                                cancel.Dispose();
                                cancel = null;
                            }

                            break;
                        }

                        takeId = queue[0];
                        current = takeId;
                        if (cancel == null || cancel.IsCancellationRequested)
                        {
                            if (cancel != null)
                                cancel.Dispose();
                            cancel = new CancellationTokenSource();
                        }

                        token = cancel.Token;
                    }

                    Raise();
                    Outcome outcome = await TakeAsync(takeId, token).ConfigureAwait(false);
                    if (outcome == Outcome.AllDone || outcome == Outcome.GaveUp)
                    {
                        lock (locker)
                            queue.Remove(takeId);

                        Raise();
                        if (outcome == Outcome.AllDone)
                            RaiseReady(takeId);

                        continue;
                    }

                    if (outcome == Outcome.Waiting)
                    {
                        try
                        {
                            await Task.Delay(TimeSpan.FromSeconds(RetrySeconds), token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                        }
                    }
                }
            }
            catch (Exception e)
            {
                log.Error("Videos after the stop: the downloads stopped on an error.", e);
                lock (locker)
                {
                    working = false;
                    current = "";
                }
            }

            Raise();
        }

        /// <summary>One pass over the cameras of a recording whose videos are not on the computer yet.</summary>
        private static async Task<Outcome> TakeAsync(string takeId, CancellationToken token)
        {
            SwimTake take = SwimGoProTakes.Find(takeId);
            if (take == null)
                return Outcome.GaveUp;

            string root = SwimGoProTakes.Root;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                foreach (SwimTakeCamera c in take.Cameras.Where(x => !x.Done))
                    Set(takeId, c.Alias, SwimAutoVideoState.Failed, 0, 0, SwimLang.T("δεν ορίστηκε ο φάκελος των βίντεο («Βίντεο GoPro»)"));
                return Outcome.GaveUp;
            }

            List<KeyValuePair<string, IRemoteMediaSource>> sources = SwimGoProTakes.MediaSources();
            foreach (SwimTakeCamera camera in take.Cameras)
            {
                if (token.IsCancellationRequested)
                    return Outcome.Stopped;

                string alias = camera.Alias;
                if (camera.Done)
                {
                    Set(takeId, alias, SwimAutoVideoState.Done, 0, 0, SwimLang.T("στον υπολογιστή"));
                    continue;
                }

                IRemoteMediaSource source = sources.Where(s => s.Key == alias).Select(s => s.Value).FirstOrDefault();
                if (source == null)
                {
                    Set(takeId, alias, SwimAutoVideoState.Failed, 0, 0, SwimLang.T("δεν είναι σε οθόνη εγγραφής"));
                    continue;
                }

                if (SwimGoProTakes.Recording(alias))
                {
                    Set(takeId, alias, SwimAutoVideoState.Waiting, 0, 0, SwimLang.T("γράφει ακόμα · σταματά μόλις τη φτάσει το Bluetooth"));
                    continue;
                }

                Set(takeId, alias, SwimAutoVideoState.Downloading, 0, 0, SwimLang.T("ανοίγει το Wi-Fi της…"));
                List<SwimGoProMatch> matched = null;
                SwimTake one = take;
                string error = await source.DownloadAsync(list =>
                {
                    List<SwimGoProFile> files = SwimGoProFiles.FromRemote(list);
                    matched = SwimGoProFiles.Match(new List<SwimTake> { one }, alias, files, SwimGoProTakes.Takes);
                    SwimGoProFiles.PlanTargets(root, matched);
                    List<RemoteMediaDownload> downloads = new List<RemoteMediaDownload>();
                    foreach (SwimGoProMatch m in matched)
                    {
                        for (int i = 0; i < m.Files.Count; i++)
                        {
                            if (m.Present[i])
                                continue;

                            SwimGoProFile f = m.Files[i];
                            RemoteMediaFile r = list.FirstOrDefault(x => x.Folder == f.Folder && x.Name == f.Name);
                            if (r != null)
                                downloads.Add(new RemoteMediaDownload { File = r, TargetPath = m.Targets[i] });
                        }
                    }

                    return downloads;
                }, new Reporter(takeId, alias), token).ConfigureAwait(false);

                // What came whole is kept, even when the download stopped later (as the window of the recordings does).
                bool whole = false;
                List<KeyValuePair<string, string>> downloaded = new List<KeyValuePair<string, string>>();
                foreach (SwimGoProMatch m in matched ?? new List<SwimGoProMatch>())
                {
                    bool all = m.Files.Count > 0;
                    for (int i = 0; i < m.Files.Count; i++)
                        all &= SwimGoProFiles.IsWhole(m.Targets[i], m.Files[i].Size) || (m.Files[i].Size <= 0 && File.Exists(m.Targets[i]));

                    if (!all)
                        continue;

                    SwimGoProTakes.MarkDone(m.Take.Id, alias, string.Join(", ", m.Files.Select(x => x.Name)), m.Targets);
                    for (int i = 0; i < m.Files.Count; i++)
                    {
                        if (!m.Present[i])
                            downloaded.Add(new KeyValuePair<string, string>(alias + ":" + m.Files[i].Folder + "/" + m.Files[i].Name, m.Targets[i]));
                    }

                    whole = true;
                }

                SwimGoProFiles.LogDownloads(downloaded);
                if (whole)
                {
                    Set(takeId, alias, SwimAutoVideoState.Done, -1, -1, SwimLang.T("κατέβηκε"));
                    continue;
                }

                if (token.IsCancellationRequested)
                {
                    Set(takeId, alias, SwimAutoVideoState.Queued, 0, 0, SwimLang.T("σταμάτησε για την επόμενη εγγραφή · συνεχίζει μετά το «Στοπ» της"));
                    return Outcome.Stopped;
                }

                string why = error ?? (matched == null || matched.Count == 0 ? SwimLang.T("δεν είναι ακόμα στην κάρτα της") : SwimLang.T("δεν κατέβηκε ολόκληρο"));
                Set(takeId, alias, SwimAutoVideoState.Waiting, 0, 0, why.TrimEnd('.') + " · " + SwimLang.T("ξαναδοκιμάζει"));
                log.DebugFormat("Videos after the stop: {0} of the recording {1} waits ({2}).", alias, takeId, why);

                // (2.55.4) At the level the daily keeps (WARN), in English (the steps of the download are above it): which camera waits.
                log.WarnFormat("Videos after the stop: camera {0} of {1} of the recording {2} waits ({3}).", take.Cameras.IndexOf(camera) + 1, take.Cameras.Count, takeId,
                    error != null ? "its download stopped" : (matched == null || matched.Count == 0 ? "its video is not on its card yet" : "its video did not come whole"));
            }

            SwimTake now = SwimGoProTakes.Find(takeId);
            if (now != null && now.AllDone)
            {
                try
                {
                    int turned;
                    SwimVideoTurn.Repair(new[] { now }, out turned);
                }
                catch (Exception e)
                {
                    log.Error("Videos after the stop: the turn of the videos.", e);
                }

                log.DebugFormat("Videos after the stop: all the videos of the recording {0} came.", takeId);
                return Outcome.AllDone;
            }

            DateTime until;
            lock (locker)
            {
                if (!giveUpAt.TryGetValue(takeId, out until))
                    until = DateTime.UtcNow;
            }

            if (DateTime.UtcNow < until)
                return Outcome.Waiting;

            foreach (SwimAutoVideoCamera c in CamerasOf(takeId).Where(x => x.State != SwimAutoVideoState.Done))
                Set(takeId, c.Alias, SwimAutoVideoState.Failed, 0, 0, SwimLang.T("δεν ήρθε σε 10 λεπτά: κατέβασέ το από «Βίντεο GoPro»"));
            return Outcome.GaveUp;
        }

        /// <summary>A camera of a recording, changed (done and total: -1 keeps them, the total as done when done).</summary>
        private static void Set(string takeId, string alias, SwimAutoVideoState state, long done, long total, string text)
        {
            lock (locker)
            {
                List<SwimAutoVideoCamera> list;
                if (!cameras.TryGetValue(takeId, out list))
                {
                    list = new List<SwimAutoVideoCamera>();
                    cameras[takeId] = list;
                }

                SwimAutoVideoCamera c = list.FirstOrDefault(x => x.Alias == alias);
                if (c == null)
                {
                    c = new SwimAutoVideoCamera { Alias = alias };
                    list.Add(c);
                }

                c.State = state;
                if (done >= 0)
                    c.Done = done;
                if (total >= 0)
                    c.Total = total;
                if (state == SwimAutoVideoState.Done && c.Total > 0)
                    c.Done = c.Total;
                c.Text = text ?? "";
            }

            Raise();
        }

        private static void Raise()
        {
            Action changed = Changed;
            if (changed == null)
                return;

            try { changed(); }
            catch (Exception e) { log.Error("Error in a listener of the videos after the stop.", e); }
        }

        private static void RaiseReady(string takeId)
        {
            Action<string> ready = Ready;
            if (ready == null)
                return;

            try { ready(takeId); }
            catch (Exception e) { log.Error("Error in a listener of the videos after the stop.", e); }
        }

        /// <summary>The progress of the download of a camera into its state (on the thread of the download, at once).</summary>
        private sealed class Reporter : IProgress<RemoteMediaProgress>
        {
            private readonly string takeId;
            private readonly string alias;
            private DateTime last = DateTime.MinValue;

            public Reporter(string takeId, string alias)
            {
                this.takeId = takeId;
                this.alias = alias;
            }

            public void Report(RemoteMediaProgress value)
            {
                if (value == null)
                    return;

                // At most five times a second (the bytes come in small pieces).
                DateTime now = DateTime.UtcNow;
                if (value.Total > 0 && value.Done < value.Total && (now - last).TotalMilliseconds < 200)
                    return;

                last = now;
                string text = value.Total > 0 ? SwimLang.T("κατεβαίνει από Wi-Fi") : (value.Text ?? "");
                int colon = text.IndexOf(": ", StringComparison.Ordinal);
                if (value.Total <= 0 && colon > 0 && colon < 40)
                    text = text.Substring(colon + 2);

                Set(takeId, alias, SwimAutoVideoState.Downloading, Math.Max(0, value.Done), Math.Max(0, value.Total), text);
            }
        }
    }
}
