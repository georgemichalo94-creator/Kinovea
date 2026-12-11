#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kinovea.Camera;

namespace Kinovea.ScreenManager
{
    /// <summary>(2.55.0) Where the sensor of an attempt is.</summary>
    public enum SwimSensorStage
    {
        Idle,
        Connecting,
        Ready,
        Recording,

        /// <summary>The stop waits for the sensor: the swimmer is still in the water (Bluetooth does not go through water).</summary>
        OutOfReach,
        Closing,
        Downloading,
        Done,
        Failed
    }

    /// <summary>(2.55.0) What the end of an attempt gave: the log of the sensor saved next to the videos, or why not.</summary>
    public sealed class SwimSensorResult
    {
        public bool Ok;
        public string Path;
        public byte[] Bytes;
        public SwimSensorLogEntry Entry;

        /// <summary>Why there is no log (for the screen); null when there is one.</summary>
        public string Problem;

        /// <summary>The download was stopped by the next attempt: the log stays on the sensor.</summary>
        public bool Cancelled;
    }

    /// <summary>
    /// (2.55.0) The sensor through an attempt: connected and asked who it is before the start; at the start the time of day of the
    /// computer, what to record and the logging; at the end the logging stopped and a restart, which closes its log (the link drops),
    /// then connected again, its last log fetched whole and saved. Each step says where it is (for the screen) and what happened (for
    /// the log). Nothing here waits on the window: the window listens to Changed.
    /// </summary>
    public sealed class SwimSensorSession : IDisposable
    {
        private readonly ISwimSensorDevice device;
        private readonly SwimMovesense talk;
        private readonly object sync = new object();
        private readonly List<string> notes = new List<string>();
        private SwimSensorStage stage = SwimSensorStage.Idle;
        private string status = "";
        private long downloaded;
        private long toDownload;
        private DateTime lastProgress = DateTime.MinValue;
        private volatile bool logging;

        /// <summary>The rate of the recording (Hz): 104 or 208 (acc and gyro).</summary>
        public int Rate = 208;

        /// <summary>How long a connection is tried (the sensor may be still restarting).</summary>
        public TimeSpan ConnectWait = TimeSpan.FromSeconds(20);

        /// <summary>The pause after the restart before the sensor is asked again (it restarts in about 4 s).</summary>
        public TimeSpan RestartPause = TimeSpan.FromSeconds(3.5);

        /// <summary>A pause of the data of the log this long ends its fetch (2.55.4: then it is fetched again on a link made again).</summary>
        public TimeSpan FetchStall = TimeSpan.FromSeconds(5);

        /// <summary>How long the stop waits for a sensor out of reach (the swimmer still in the water).</summary>
        public TimeSpan StopWait = TimeSpan.FromMinutes(4);

        /// <summary>(2.55.3) How many times the logbook is asked after the stop when its answer does not come, and the pause between.</summary>
        public int LogbookTries = 4;
        public TimeSpan LogbookPause = TimeSpan.FromSeconds(1.5);

        /// <summary>(2.55.3) How long the emptying of the logbook is waited for.</summary>
        public TimeSpan ClearWait = TimeSpan.FromSeconds(60);

        /// <summary>
        /// (2.55.4) How many times a log is fetched (again on a link made again when one ends before its end) and how long in all, at
        /// most; the pause before the link is made again. At the pool (10.12.2026) the link of the sensor dropped in the middle of its
        /// log and the fetch again, at once on no link, failed at once.
        /// </summary>
        public int FetchTries = 4;
        public TimeSpan FetchBudget = TimeSpan.FromMinutes(3);
        public TimeSpan RefetchPause = TimeSpan.FromSeconds(1);

        /// <summary>
        /// (2.56.0) The first fetch slower than FirstFetchSlowRate (bytes/s) FirstFetchSlowAfter after its data began ends and is fetched
        /// again on a link made again (11.12.2026: the first came at 0.7 kB/s for a minute, the next at 21 kB/s in 5 s). The next ones go on
        /// at any rate (a sensor far away is slow on every link).
        /// </summary>
        public TimeSpan FirstFetchSlowAfter = TimeSpan.FromSeconds(3);

        /// <summary>
        /// (2.56.5) 3 kB/s (5 before). At the pool (11.12.2026, evening) the links of the sensor's own parameters gave a steady 4.6–4.7 kB/s
        /// (a log of 110 kB in ~24 s); ended as slow, the fetch after each was «no answer» (the sensor still sending the one ended) and the
        /// log did not come in several rounds. Slower than 3 kB/s: a link at rest (latency 2: 0.9–1.8 kB/s) or in the water.
        /// </summary>
        public double FirstFetchSlowRate = 3 * 1024;

        /// <summary>(2.55.3) The logbook of the sensor is known empty: emptied (or found empty) by this session, nothing recorded since.</summary>
        public bool LogbookEmpty { get; private set; }

        // (2.55.3) The sensor refused to empty its logbook once: not asked again in this session.
        private bool clearRefused;

        public SwimSensorHello Hello { get; private set; }
        public int Battery { get; private set; }

        /// <summary>When the recording was started and stopped (the clock of the computer, UTC).</summary>
        public DateTime StartedUtc { get; private set; }
        public DateTime StoppedUtc { get; private set; }

        /// <summary>A step was taken or the download went on (on any thread).</summary>
        public event Action Changed;

        /// <summary>What happened, for the log (on any thread).</summary>
        public event Action<string> Trace;

        public SwimSensorSession(ISwimSensorDevice device)
        {
            this.device = device;
            Battery = -1;
            talk = new SwimMovesense(device);
        }

        public void Dispose()
        {
            talk.Dispose();
        }

        public string Name
        {
            get { return device.Name ?? ""; }
        }

        public SwimSensorStage Stage
        {
            get { lock (sync) return stage; }
        }

        /// <summary>The sensor records a recording started here and not closed yet.</summary>
        public bool Logging
        {
            get { return logging; }
        }

        public bool IsConnected
        {
            get { return device.IsConnected; }
        }

        /// <summary>Where it is, in the language of the analysis ("καταγράφει 208 Hz").</summary>
        public string Status
        {
            get { lock (sync) return status; }
        }

        /// <summary>The bytes of the log downloaded and in all (0 while not known).</summary>
        public long Downloaded
        {
            get { lock (sync) return downloaded; }
        }

        public long ToDownload
        {
            get { lock (sync) return toDownload; }
        }

        /// <summary>What happened so far (for the log of the attempt).</summary>
        public List<string> Notes
        {
            get { lock (sync) return notes.ToList(); }
        }

        /// <summary>Connects, asks who it is and its battery; a recording left on by an earlier attempt is closed (its log stays).</summary>
        public async Task<bool> ConnectAsync(CancellationToken token)
        {
            Set(SwimSensorStage.Connecting, SwimLang.T("σύνδεση…"));
            string why = await ReachAsync(ConnectWait, token).ConfigureAwait(false);
            if (why != null)
            {
                Set(SwimSensorStage.Failed, SwimLang.T("δεν συνδέθηκε"));
                return false;
            }

            SwimSensorHello hello = await talk.HelloAsync(token).ConfigureAwait(false);
            if (hello == null)
            {
                Note("no answer to hello");
                Set(SwimSensorStage.Failed, SwimLang.T("συνδέθηκε αλλά δεν απαντά"));
                return false;
            }

            Hello = hello;
            Battery = await talk.BatteryAsync(token).ConfigureAwait(false);
            Note(string.Format(CultureInfo.InvariantCulture, "sensor {0}, {1} {2}, battery {3} %", hello.Serial, hello.App, hello.AppVersion, Battery));

            // (2.55.4) The link as Windows made it (its interval, the size of a packet): how fast a log can come down.
            string link = Describe();
            if (link.Length > 0)
                Note("link: " + link);
            int state = await talk.StateAsync(token).ConfigureAwait(false);
            if (state == SwimGsp.StateLogging)
            {
                Set(SwimSensorStage.Connecting, SwimLang.T("κλείνει μια παλιά καταγραφή…"));
                string closed = await CloseLeftOnAsync(token).ConfigureAwait(false);
                Note("a recording left on was closed" + (closed != null ? ": " + closed : ""));
                if (closed != null)
                {
                    Set(SwimSensorStage.Failed, SwimLang.T("δεν συνδέθηκε"));
                    return false;
                }
            }

            logging = false;
            Set(SwimSensorStage.Ready, Battery >= 0 ? SwimLang.F($"έτοιμος · μπαταρία {Battery} %") : SwimLang.T("έτοιμος"));
            return true;
        }

        /// <summary>Starts the recording (connects first when it is not connected).</summary>
        public async Task<bool> StartAsync(CancellationToken token)
        {
            if (!device.IsConnected || Hello == null)
            {
                if (!await ConnectAsync(token).ConfigureAwait(false))
                    return false;
            }
            else if (logging)
            {
                // A recording of before that was not ended here (its recording of the cameras went): its log is closed first.
                string closed = await CloseLeftOnAsync(token).ConfigureAwait(false);
                Note("the recording of before was closed first" + (closed != null ? ": " + closed : ""));
                if (closed != null)
                {
                    Set(SwimSensorStage.Failed, SwimLang.T("δεν ξεκίνησε η καταγραφή"));
                    return false;
                }
            }

            DateTime now = DateTime.UtcNow;
            string why = await talk.StartAsync(Rate, now, token).ConfigureAwait(false);
            if (why != null)
            {
                Note("start: " + why);
                Set(SwimSensorStage.Failed, SwimLang.T("δεν ξεκίνησε η καταγραφή"));
                return false;
            }

            StartedUtc = now;
            logging = true;
            LogbookEmpty = false;
            Note(string.Format(CultureInfo.InvariantCulture, "recording at {0} Hz from {1:HH:mm:ss.fff} UTC", Rate, now));
            Set(SwimSensorStage.Recording, SwimLang.F($"καταγράφει {Rate} Hz"));
            return true;
        }

        /// <summary>Stops the recording, closes its log (a restart), connects again and saves the last log at `path`.</summary>
        public async Task<SwimSensorResult> StopAsync(string path, CancellationToken token)
        {
            List<SwimSensorLogEntry> entries = await CloseAsync(token).ConfigureAwait(false);
            if (entries == null)
                return new SwimSensorResult { Path = path, Problem = Status };

            return await SaveAsync(entries.OrderBy(e => e.Id).Last(), path, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Stops the recording and closes its log: a restart, then connected again. The logbook after it (its last log is the one of
        /// this recording); null when it went wrong (Status says why). A sensor that cannot be reached at the stop (the swimmer is
        /// still in the water: Bluetooth does not go through water) is waited for, StopWait at most: it records on meanwhile.
        /// </summary>
        public async Task<List<SwimSensorLogEntry>> CloseAsync(CancellationToken token)
        {
            StoppedUtc = DateTime.UtcNow;
            Set(SwimSensorStage.Closing, SwimLang.T("κλείνει την καταγραφή…"));

            string why = device.IsConnected ? await talk.StopAsync(true, token).ConfigureAwait(false) : "not connected";
            if (why != null)
            {
                Note("stop: " + why);
                Set(SwimSensorStage.OutOfReach, SwimLang.T("περιμένει να βγει από το νερό…"));
                if (await ReachAsync(StopWait, token).ConfigureAwait(false) == null)
                    why = await talk.StopAsync(true, token).ConfigureAwait(false);

                if (why != null)
                {
                    Fail("stop: " + why, SwimLang.T("δεν σταμάτησε η καταγραφή"));
                    return null;
                }
            }

            // (2.55.4) The sensor reached (out of the water): the videos of the cameras wait from here to its logbook (the radio of the
            // computer for it); its log comes down after this (SaveAsync waits them too).
            using (MotionSensors.Download())
            {
                // The restart drops the link; the sensor is back in about 4 s, its log closed.
                await WaitLostAsync(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
                device.Disconnect();
                await Task.Delay(RestartPause, token).ConfigureAwait(false);
                Set(SwimSensorStage.Closing, SwimLang.T("ξανασυνδέεται…"));
                why = await ReachAsync(ConnectWait, token).ConfigureAwait(false);
                if (why != null)
                {
                    Fail("after the restart: " + why, SwimLang.T("δεν ξαναβρέθηκε μετά την επανεκκίνηση"));
                    return null;
                }

                // (2.55.3) The restart closed the recording: whatever its logbook answers, the sensor no longer records (a stop that failed
                // here left it «on»: the next start asked it to stop again, «stop 403», and did not start).
                logging = false;
                List<SwimSensorLogEntry> entries = await LogbookAsync(token).ConfigureAwait(false);
                if (entries == null)
                {
                    Fail("no logbook", SwimLang.T("δεν έδωσε τις καταγραφές του"));
                    return null;
                }

                SwimSensorLogEntry last = entries.OrderBy(e => e.Id).Last();
                Note(string.Format(CultureInfo.InvariantCulture, "{0} logs, the last {1} of {2} bytes", entries.Count, last.Id, last.Size));
                return entries;
            }
        }

        /// <summary>(2.55.4) The logbook of the sensor now (asked again when its answer does not come), for the logs still waited for; null when it did not come whole.</summary>
        public Task<List<SwimSensorLogEntry>> LogsAsync(CancellationToken token)
        {
            return LogbookAsync(token);
        }

        /// <summary>(2.55.4) How many logs the sensor keeps (asked once): int.MaxValue for a list too long for one answer, -1 when it did not answer.</summary>
        public async Task<int> LogCountAsync(CancellationToken token)
        {
            if (!device.IsConnected)
                return -1;

            KeyValuePair<int, List<SwimSensorLogEntry>> r = await talk.LogbookAsync(token).ConfigureAwait(false);
            if (r.Key == 100)
                return int.MaxValue;

            return r.Key == 200 && r.Value != null ? r.Value.Count : -1;
        }

        /// <summary>A recording left on is stopped and its log closed (a restart), then connected again. Null when done.</summary>
        private async Task<string> CloseLeftOnAsync(CancellationToken token)
        {
            string why = await talk.StopAsync(true, token).ConfigureAwait(false);

            // (2.55.3) 403: its logger was stopped already (its log closed by a restart before): nothing to close.
            if (why == "stop 403")
            {
                logging = false;
                Note("the recording of before was stopped already");
                return null;
            }

            if (why != null)
                return why;

            await WaitLostAsync(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
            device.Disconnect();
            await Task.Delay(RestartPause, token).ConfigureAwait(false);
            why = await ReachAsync(ConnectWait, token).ConfigureAwait(false);
            if (why != null)
                return why;

            logging = false;
            return null;
        }

        /// <summary>
        /// (2.55.3) The logbook of the sensor, asked again a few times when its answer does not come (at the pool its first answer after
        /// the restart did not come whole: «δεν έδωσε τις καταγραφές του»). Its list must come whole in one answer: status 100 is only
        /// its first part, a logbook too long for one answer (5 logs did not fit, 4 did): not used, its last log would be an older one;
        /// the logbook is emptied after the downloads so that this does not happen. Each answer in the log; null when it never came whole.
        /// </summary>
        private async Task<List<SwimSensorLogEntry>> LogbookAsync(CancellationToken token)
        {
            for (int attempt = 1; attempt <= LogbookTries; attempt++)
            {
                if (!device.IsConnected && await ReachAsync(TimeSpan.FromSeconds(8), token).ConfigureAwait(false) != null)
                    return null;

                KeyValuePair<int, List<SwimSensorLogEntry>> r = await talk.LogbookAsync(token).ConfigureAwait(false);
                int count = r.Value != null ? r.Value.Count : 0;
                if (r.Key == 200 && count > 0)
                {
                    if (attempt > 1)
                        Note("logbook at attempt " + attempt);
                    return r.Value;
                }

                Note(string.Format(CultureInfo.InvariantCulture, "logbook {0}: {1}", attempt,
                    r.Key == 0 ? "no answer" : r.Key == 100 ? "only its first " + count + " logs: too long for one answer" :
                    r.Key == 200 ? "empty" : "status " + r.Key));

                // The same answer again: a logbook too long, or one without this log.
                if (r.Key == 100 || r.Key == 200)
                    return null;

                if (attempt < LogbookTries)
                    await Task.Delay(LogbookPause, token).ConfigureAwait(false);
            }

            return null;
        }

        /// <summary>
        /// (2.55.3) Empties the logbook of the sensor when nothing on it is waited for (the caller knows): `always`, or only when its list
        /// is long (it does not come whole in one answer, or it has 3 logs or more: before a recording, its stop must find its log).
        /// What the sensor answers and how long it took, in the log. Never while it records.
        /// </summary>
        public async Task TidyLogbookAsync(bool always, CancellationToken token)
        {
            if (logging || clearRefused || LogbookEmpty || !device.IsConnected)
                return;

            if (!always)
            {
                KeyValuePair<int, List<SwimSensorLogEntry>> r = await talk.LogbookAsync(token).ConfigureAwait(false);
                int count = r.Value != null ? r.Value.Count : 0;
                if (r.Key == 200 && count == 0)
                    LogbookEmpty = true;

                if (r.Key == 0 || (r.Key == 200 && count < 3))
                    return;

                Note(string.Format(CultureInfo.InvariantCulture, "logbook before the recording: {0}",
                    r.Key == 100 ? "too long for one answer" : r.Key == 200 ? count + " logs" : "status " + r.Key));
            }

            DateTime asked = DateTime.UtcNow;
            string why = await talk.ClearLogbookAsync(ClearWait, token).ConfigureAwait(false);
            Note(string.Format(CultureInfo.InvariantCulture, "logbook emptied: {0} in {1:0.0} s", why ?? "done",
                (DateTime.UtcNow - asked).TotalSeconds));
            if (why == null)
                LogbookEmpty = true;
            else if (why != "clear 0")
                clearRefused = true;
        }

        /// <summary>
        /// Fetches a log of the sensor whole and saves it at `path`. (2.55.4) While it comes down the videos of the cameras wait (the
        /// radio of the computer for it: MotionSensors.Download) and Windows is asked for a link made for throughput (Windows 11). A
        /// fetch that ends before its end (its link lost, its data stalled) is fetched again on a link made again, FetchTries times
        /// within FetchBudget, what came kept (each fetch fills the holes of the one before). Each fetch in the log: how it ended, how
        /// much came and how fast, the link. A cancelled fetch (the next attempt starts) leaves the log on the sensor: Cancelled.
        /// </summary>
        public Task<SwimSensorResult> SaveAsync(SwimSensorLogEntry entry, string path, CancellationToken token)
        {
            return SaveAsync(entry, path, token, FetchTries, false);
        }

        /// <summary>
        /// (2.56.3) As above; `probe`: one fetch only, ended when it comes slower than FirstFetchSlowRate FirstFetchSlowAfter after its
        /// data began (a sensor still in the water or far away: tried again by itself a little later), not a round of FetchTries. At the
        /// pool (11.12.2026) the log came at 1–2 kB/s with its link dropping while the athlete was in the water, at 21 kB/s in 5 s near
        /// the computer.
        /// </summary>
        public Task<SwimSensorResult> SaveAsync(SwimSensorLogEntry entry, string path, CancellationToken token, bool probe)
        {
            return SaveAsync(entry, path, token, probe ? 1 : FetchTries, probe);
        }

        /// <summary>
        /// (2.56.4) `tries` fetches at most; `slowEndsEach`: each fetch ends when it comes slower than FirstFetchSlowRate FirstFetchSlowAfter
        /// after its data began (not only the first of several), and a log that did not come whole lets its link go (the sensor stops
        /// sending it: the next try starts on a link made again, which near the computer comes at full speed).
        /// </summary>
        public async Task<SwimSensorResult> SaveAsync(SwimSensorLogEntry entry, string path, CancellationToken token, int tries, bool slowEndsEach)
        {
            tries = Math.Max(1, tries);
            SwimSensorResult result = new SwimSensorResult { Path = path, Entry = entry };
            lock (sync)
            {
                toDownload = (long)entry.Size;
                downloaded = 0;
            }

            Set(SwimSensorStage.Downloading, SwimLang.T("κατεβαίνει…"));
            SwimLogAssembler log = new SwimLogAssembler();
            string why = "not fetched";
            bool cancelled = false;
            DateTime begun = DateTime.UtcNow;
            using (MotionSensors.Download())
            {
                try
                {
                    for (int attempt = 1; attempt <= tries && why != null; attempt++)
                    {
                        token.ThrowIfCancellationRequested();
                        if (attempt > 1 && DateTime.UtcNow - begun >= FetchBudget)
                        {
                            Note(string.Format(CultureInfo.InvariantCulture, "fetch: {0:0} s gone, no more fetches", (DateTime.UtcNow - begun).TotalSeconds));
                            break;
                        }

                        if (attempt > 1)
                        {
                            // A link made again: the sensor stops sending the fetch of before when its link goes.
                            Set(SwimSensorStage.Downloading, SwimLang.F($"κατεβαίνει · ξανά ({attempt}/{tries})…"));
                            device.Disconnect();
                            await Task.Delay(RefetchPause, token).ConfigureAwait(false);
                        }
                        else if (device.IsConnected)
                        {
                            // (2.56.5) A link at rest (the sensor asked for latency after its recording: 1–3 kB/s) made again before the
                            // first fetch, which starts on the parameters of a new link (latency 0), not ended as slow after 3 s.
                            string rest = Describe();
                            if (LinkAtRest(rest))
                            {
                                Note("fetch: the link at rest (" + rest + "): made again first");
                                device.Disconnect();
                                await Task.Delay(RefetchPause, token).ConfigureAwait(false);
                            }
                        }

                        if (!device.IsConnected)
                        {
                            string reach = await ReachAsync(ConnectWait, token).ConfigureAwait(false);
                            if (reach != null)
                            {
                                why = "no link";
                                Note(string.Format(CultureInfo.InvariantCulture, "fetch {0}: no link ({1})", attempt, reach));
                                continue;
                            }
                        }

                        long arrived = log.Arrived;
                        DateTime started;
                        string said;
                        string fast;
                        string link;
                        int renewed;

                        // (2.56.6) The parameters for throughput asked, waited for before the fetch and asked again when they go.
                        FastHold hold = new FastHold(this);
                        CancellationTokenSource keep = CancellationTokenSource.CreateLinkedTokenSource(token);
                        try
                        {
                            said = hold.Said;
                            fast = await WaitFastAsync(hold, token).ConfigureAwait(false);
                            started = DateTime.UtcNow;
                            Task keeping = KeepFastAsync(hold, keep.Token);
                            why = await talk.FetchIntoAsync(entry.Id, log, new Counter(this), FetchStall,
                                (attempt == 1 && tries > 1) || slowEndsEach ? FirstFetchSlowAfter : TimeSpan.Zero, FirstFetchSlowRate, token).ConfigureAwait(false);
                        }
                        finally
                        {
                            keep.Cancel();
                            link = Describe();
                            renewed = hold.Renewed;
                            hold.Dispose();
                            keep.Dispose();
                        }

                        // Its end not heard (its last packets lost) but all its bytes here: whole.
                        if (why != null && why != "cancelled" && entry.Size > 0 && log.Received >= (long)entry.Size && log.Missing == 0)
                            why = null;

                        double seconds = Math.Max(0.001, (DateTime.UtcNow - started).TotalSeconds);
                        Note(string.Format(CultureInfo.InvariantCulture, "fetch {0}: {1} after {2:0.0} s, {3} of {4} bytes ({5:0.0} kB/s){6}{7}{8}{9}",
                            attempt, why ?? "whole", seconds, log.Received, entry.Size, (log.Arrived - arrived) / 1024.0 / seconds,
                            said.Length > 0 ? " · " + said : "", fast, renewed > 0 ? " · asked again " + renewed + " time" + (renewed == 1 ? "" : "s") : "",
                            link.Length > 0 ? " · " + link : ""));
                        if (why == "cancelled")
                            token.ThrowIfCancellationRequested();
                    }
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }
            }

            if (cancelled || (why != null && token.IsCancellationRequested))
            {
                // The sensor goes on sending the log: the link is let go (the next connection starts clean).
                device.Disconnect();
                result.Cancelled = true;
                result.Problem = SwimLang.T("διακόπηκε: θα κατέβει μετά την επόμενη");
                Note(string.Format(CultureInfo.InvariantCulture, "fetch of log {0} cancelled", entry.Id));
                Set(SwimSensorStage.Idle, result.Problem);
                return result;
            }

            if (why != null)
            {
                // (2.56.4) The sensor goes on sending what was asked last: its link let go (made again at the next try).
                if (slowEndsEach)
                    device.Disconnect();
                return Fail(result, "fetch: " + why, SwimLang.T("η καταγραφή δεν κατέβηκε ολόκληρη"));
            }

            byte[] bytes = log.ToArray();

            try
            {
                string folder = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder))
                    Directory.CreateDirectory(folder);

                string part = path + ".part";
                File.WriteAllBytes(part, bytes);
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(part, path);
            }
            catch (Exception e)
            {
                return Fail(result, "save: " + e.Message, SwimLang.T("δεν αποθηκεύτηκε η καταγραφή"));
            }

            result.Bytes = bytes;
            result.Ok = true;
            Note(string.Format(CultureInfo.InvariantCulture, "log {0}: saved {1} bytes", entry.Id, bytes.Length));
            Set(SwimSensorStage.Done, SwimLang.F($"κατέβηκε · {Math.Max(1, (bytes.Length + 512) / 1024)} kB"));
            return result;
        }

        /// <summary>Lets the sensor go.</summary>
        public void Disconnect()
        {
            device.Disconnect();
            Set(SwimSensorStage.Idle, "");
        }

        /// <summary>
        /// (2.55.4) A link lost in a download made again, the screen left as it is: a sensor connected stays awake for the next
        /// recording (one without a link sleeps after a minute and must be woken by hand). True when connected.
        /// </summary>
        public Task<bool> KeepAsync(CancellationToken token)
        {
            return KeepAsync(ConnectWait, token);
        }

        /// <summary>(2.56.4) The same, listening `wait` at most (the tries by themselves: a sensor in the water is tried again a little later).</summary>
        public async Task<bool> KeepAsync(TimeSpan wait, CancellationToken token)
        {
            if (device.IsConnected)
                return true;

            if (logging)
                return false;

            string why = await ReachAsync(wait, token).ConfigureAwait(false);
            Note(why == null ? "connected again, to keep it awake" : "not connected again: " + why);
            return why == null;
        }

        /// <summary>(2.56.6) How long a fetch waits for the parameters for throughput (asked again halfway); Windows saying nothing: not waited.</summary>
        public TimeSpan FastWait = TimeSpan.FromSeconds(3);

        /// <summary>
        /// (2.56.6) A link on the parameters of Windows for throughput (ThroughputOptimized: latency 0, a link timeout of 2 s at most). At the
        /// pool (11.12.2026, the sensor beside the computer) the 20 fetches on them came at 20–23 kB/s; on the sensor's own (latency 0, 4 s)
        /// at 4.5–4.7 kB/s at best, at rest (latency 2) at 1–3 kB/s. Nothing said: not known (false).
        /// </summary>
        public static bool FastLink(string describe)
        {
            if (string.IsNullOrEmpty(describe))
                return false;

            System.Text.RegularExpressions.Match l = System.Text.RegularExpressions.Regex.Match(describe, @"latency (\d+)");
            System.Text.RegularExpressions.Match t = System.Text.RegularExpressions.Regex.Match(describe, @"timeout (\d+) ms");
            int latency, timeout;
            return l.Success && t.Success && int.TryParse(l.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out latency) &&
                int.TryParse(t.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out timeout) && latency == 0 && timeout <= 2000;
        }

        /// <summary>(2.56.6) The request for throughput held for one fetch, asked again (Renew) when Windows is not, or no longer, on it.</summary>
        private sealed class FastHold : IDisposable
        {
            private readonly SwimSensorSession session;
            private readonly object gate = new object();
            private IDisposable held;
            private bool disposed;
            private int renewed;

            public FastHold(SwimSensorSession session)
            {
                this.session = session;
                string said;
                held = session.Faster(out said);
                Said = said ?? "";
            }

            /// <summary>What Windows said of the first request ("" when it cannot be asked).</summary>
            public string Said { get; private set; }

            /// <summary>How many times it was asked again.</summary>
            public int Renewed
            {
                get { lock (gate) return renewed; }
            }

            public void Renew()
            {
                lock (gate)
                {
                    if (disposed)
                        return;

                    if (held != null)
                    {
                        try { held.Dispose(); }
                        catch (Exception) { }
                    }

                    string said;
                    held = session.Faster(out said);
                    renewed++;
                }
            }

            public void Dispose()
            {
                lock (gate)
                {
                    disposed = true;
                    if (held != null)
                    {
                        try { held.Dispose(); }
                        catch (Exception) { }
                        held = null;
                    }
                }
            }
        }

        /// <summary>
        /// (2.56.6) Waits (FastWait at most, asked again halfway) for the link to be on the parameters for throughput before a fetch: one
        /// begun on others stayed slow, one begun while they changed was «no answer» (8 times, 11.12.2026). What it found, for the note
        /// ("" when Windows says nothing of the link: not waited).
        /// </summary>
        private async Task<string> WaitFastAsync(FastHold hold, CancellationToken token)
        {
            string d = Describe();
            if (d.Length == 0)
                return "";

            if (FastLink(d))
                return " · fast at once";

            DateTime began = DateTime.UtcNow;
            bool again = false;
            while (DateTime.UtcNow - began < FastWait)
            {
                await Task.Delay(100, token).ConfigureAwait(false);
                d = Describe();
                if (d.Length == 0)
                    return "";

                if (FastLink(d))
                    return string.Format(CultureInfo.InvariantCulture, " · fast after {0:0.0} s{1}", (DateTime.UtcNow - began).TotalSeconds, again ? " (asked again)" : "");

                if (!again && DateTime.UtcNow - began >= TimeSpan.FromTicks(FastWait.Ticks / 2))
                {
                    hold.Renew();
                    again = true;
                }
            }

            return string.Format(CultureInfo.InvariantCulture, " · not fast after {0:0.0} s", (DateTime.UtcNow - began).TotalSeconds);
        }

        /// <summary>(2.56.6) During a fetch: the link looked at every second, the parameters for throughput asked again when they went (4 times at most).</summary>
        private async Task KeepFastAsync(FastHold hold, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested && hold.Renewed < 4)
                {
                    await Task.Delay(1000, token).ConfigureAwait(false);
                    string d = Describe();
                    if (d.Length > 0 && !FastLink(d))
                        hold.Renew();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                Note("throughput kept: " + e.Message);
            }
        }

        /// <summary>
        /// (2.56.5) A link at rest by what Windows says of it ("interval 15 ms, latency 2, timeout 4000 ms, …"): a latency above 0 (the sensor
        /// may skip events: its log comes at 1–3 kB/s). Nothing said: not at rest.
        /// </summary>
        public static bool LinkAtRest(string describe)
        {
            if (string.IsNullOrEmpty(describe))
                return false;

            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(describe, @"latency (\d+)");
            int latency;
            return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out latency) && latency > 0;
        }

        /// <summary>(2.55.4) The link as Windows says it ("" when it says nothing: Windows 10, a fictional sensor).</summary>
        private string Describe()
        {
            IMotionSensorLinkTuning tuning = device as IMotionSensorLinkTuning;
            if (tuning == null)
                return "";

            try { return tuning.Describe() ?? ""; }
            catch (Exception) { return ""; }
        }

        /// <summary>(2.55.4) A link made for throughput asked of Windows for a fetch (null when it cannot be asked; what Windows said in `said`).</summary>
        private IDisposable Faster(out string said)
        {
            said = "";
            IMotionSensorLinkTuning tuning = device as IMotionSensorLinkTuning;
            if (tuning == null)
                return null;

            try
            {
                IDisposable held = tuning.Faster(out said);
                said = said ?? "";
                return held;
            }
            catch (Exception e)
            {
                said = "throughput: " + e.Message;
                return null;
            }
        }

        /// <summary>Connects, again and again for `wait`. Null when connected, else the last reason.</summary>
        private async Task<string> ReachAsync(TimeSpan wait, CancellationToken token)
        {
            DateTime until = DateTime.UtcNow + wait;
            for (int attempt = 1; ; attempt++)
            {
                string why = await device.ConnectAsync(token).ConfigureAwait(false);
                if (why == null)
                {
                    if (attempt > 1)
                        Note("connected at attempt " + attempt);
                    return null;
                }

                Note("connection " + attempt + ": " + why);
                if (DateTime.UtcNow + TimeSpan.FromSeconds(1) >= until)
                    return why;

                await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
            }
        }

        /// <summary>Waits until the link drops (the restart), at most `wait`.</summary>
        private async Task WaitLostAsync(TimeSpan wait, CancellationToken token)
        {
            DateTime until = DateTime.UtcNow + wait;
            while (device.IsConnected && DateTime.UtcNow < until)
                await Task.Delay(100, token).ConfigureAwait(false);
        }

        private SwimSensorResult Fail(SwimSensorResult result, string note, string problem)
        {
            Fail(note, problem);
            result.Problem = problem;
            return result;
        }

        private void Fail(string note, string problem)
        {
            Note(note);
            Set(SwimSensorStage.Failed, problem);
        }

        private void Set(SwimSensorStage to, string text)
        {
            lock (sync)
            {
                stage = to;
                status = text ?? "";
            }

            Raise();
        }

        private void Note(string text)
        {
            lock (sync)
                notes.Add(text);

            Action<string> trace = Trace;
            if (trace != null)
                trace(text);
        }

        private void Raise()
        {
            Action changed = Changed;
            if (changed != null)
                changed();
        }

        /// <summary>The bytes of the log as they come (Changed at most 5 times a second).</summary>
        private sealed class Counter : IProgress<long>
        {
            private readonly SwimSensorSession session;

            public Counter(SwimSensorSession session)
            {
                this.session = session;
            }

            public void Report(long value)
            {
                bool raise;
                lock (session.sync)
                {
                    session.downloaded = value;
                    DateTime now = DateTime.UtcNow;
                    raise = (now - session.lastProgress).TotalMilliseconds >= 200;
                    if (raise)
                        session.lastProgress = now;
                }

                if (raise)
                    session.Raise();
            }
        }
    }

    /// <summary>
    /// (2.55.0) A Movesense reached by the Bluetooth of Windows (through the GoPro library) as the conversation wants it, and the
    /// sensors heard around.
    /// </summary>
    public sealed class SwimSensorBluetooth : ISwimSensorDevice, IMotionSensorLinkTuning, IDisposable
    {
        private readonly IMotionSensorLink link;

        public string Name { get; private set; }

        public ulong Address
        {
            get { return link.Address; }
        }

        public bool IsConnected
        {
            get { return link.IsConnected; }
        }

        public event Action<byte[]> Notified;

        private SwimSensorBluetooth(IMotionSensorLink link, string name)
        {
            this.link = link;
            Name = name ?? "";
            link.Notified += Link_Notified;
        }

        /// <summary>The Bluetooth of Windows can reach the sensors (the GoPro library is there).</summary>
        public static bool Available
        {
            get { return MotionSensors.Hub != null; }
        }

        /// <summary>The sensors heard in the last `maxAge`, the nearest first (listening starts with the first call).</summary>
        public static IList<MotionSensorSighting> Around(TimeSpan maxAge)
        {
            IMotionSensorHub hub = MotionSensors.Hub;
            if (hub == null)
                return new List<MotionSensorSighting>();

            hub.Listen(SwimGsp.NamePrefix);
            return hub.Heard(maxAge);
        }

        /// <summary>The error of the listening, null when it works.</summary>
        public static string ListenError
        {
            get
            {
                IMotionSensorHub hub = MotionSensors.Hub;
                return hub != null ? hub.LastError : "no Bluetooth";
            }
        }

        /// <summary>
        /// The sensor to use: the one with this name when it is heard, else the only one heard, else none. Listens for `wait` at most.
        /// </summary>
        public static async Task<SwimSensorBluetooth> FindAsync(string name, TimeSpan wait, CancellationToken token)
        {
            IMotionSensorHub hub = MotionSensors.Hub;
            if (hub == null)
                return null;

            DateTime until = DateTime.UtcNow + wait;
            while (true)
            {
                hub.Listen(SwimGsp.NamePrefix);
                IList<MotionSensorSighting> heard = hub.Heard(TimeSpan.FromSeconds(15));
                MotionSensorSighting pick = !string.IsNullOrEmpty(name) ?
                    heard.FirstOrDefault(s => s.Name == name) :
                    (heard.Count == 1 ? heard[0] : null);

                if (pick != null)
                    return new SwimSensorBluetooth(hub.Open(pick.Address, SwimGsp.Service, SwimGsp.WriteCharacteristic, SwimGsp.NotifyCharacteristic), pick.Name);

                if (DateTime.UtcNow >= until)
                    return null;

                await Task.Delay(300, token).ConfigureAwait(false);
            }
        }

        public Task<string> ConnectAsync(CancellationToken token)
        {
            return link.ConnectAsync(token);
        }

        public void Disconnect()
        {
            link.Disconnect();
        }

        public Task<bool> WriteAsync(byte[] data)
        {
            return link.WriteAsync(data);
        }

        /// <summary>(2.55.4) The link as Windows says it ("" without the tuning of the Bluetooth of Windows).</summary>
        public string Describe()
        {
            IMotionSensorLinkTuning tuning = link as IMotionSensorLinkTuning;
            return tuning != null ? tuning.Describe() : "";
        }

        /// <summary>(2.55.4) A link made for throughput asked of Windows until disposed (null when it cannot be asked).</summary>
        public IDisposable Faster(out string said)
        {
            IMotionSensorLinkTuning tuning = link as IMotionSensorLinkTuning;
            if (tuning == null)
            {
                said = "";
                return null;
            }

            return tuning.Faster(out said);
        }

        public void Dispose()
        {
            link.Notified -= Link_Notified;
            link.Dispose();
        }

        private void Link_Notified(byte[] packet)
        {
            Action<byte[]> handler = Notified;
            if (handler != null)
                handler(packet);
        }
    }
}
