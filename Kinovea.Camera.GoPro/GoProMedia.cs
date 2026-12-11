#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Kinovea.Camera.GoPro
{
    /// <summary>
    /// (Swim 2.21.0) The videos of the card of a GoPro by its Wi-Fi: the camera turns its Wi-Fi on (by Bluetooth), the computer joins it
    /// (as for the live image, which stops first), lists the videos of the card (Open GoPro: /gopro/media/list), downloads the chosen
    /// ones (/videos/DCIM/…) to a temporary name then to their name, and goes back to its network; the camera turns its Wi-Fi off.
    /// One camera at a time.
    /// </summary>
    internal static class GoProMedia
    {
        private const string CameraAddress = "http://10.5.5.9:8080";

        /// <summary>(Swim 2.55.4) How long a download waits for the log of a motion sensor before it starts, and a file going on.</summary>
        private static readonly TimeSpan SensorWait = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan FilePause = TimeSpan.FromMinutes(2);
        private static int busy;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>A download takes the Wi-Fi of the computer now.</summary>
        public static bool Busy
        {
            get { return Volatile.Read(ref busy) == 1; }
        }

        public static async Task<string> DownloadAsync(GoProDevice device, string alias, Func<IList<RemoteMediaFile>, IList<RemoteMediaDownload>> choose,
            IProgress<RemoteMediaProgress> progress, CancellationToken token)
        {
            if (device == null || !device.IsConnected)
                return GoProText.T("η κάμερα δεν είναι συνδεδεμένη (Bluetooth).", "the camera is not connected (Bluetooth).");

            if (Interlocked.Exchange(ref busy, 1) == 1)
                return GoProText.T("γίνεται ήδη ένα κατέβασμα: μία κάμερα τη φορά.", "a download is already running: one camera at a time.");

            GoProWifi wifi = null;
            try
            {
                // (2.55.4) A motion sensor gives its log now (Bluetooth): this download waits for it (the radio of the computer for it).
                await WaitForSensorAsync(device, alias, progress, token).ConfigureAwait(false);

                // The live image of any camera ends first: the Wi-Fi of the computer is one.
                await GoProPreview.StopAnyAsync().ConfigureAwait(false);

                Report(progress, alias + ": " + GoProText.T("ανοίγει το Wi-Fi της κάμερας…", "turning the Wi-Fi of the camera on…"), 0, 0);
                device.SetPreviewWanted(true);

                // (2.55.0) Right after the stop the camera still closes its video: its Wi-Fi asked then did not come up and the computer
                // waited 30 s for nothing (the HERO9 at each recording, then 15 s more before it came again). Asked once the camera is
                // free (not busy, not recording; up to 15 s), again until the camera takes it (up to 10 times), then until it says it is
                // on (up to 8 s).
                // (2.55.1) Not while a recording is asked: its start turns this Wi-Fi off first (a HERO9 went off when it started to record
                // with its Wi-Fi sending); the download goes on after its stop.
                DateTime asked = DateTime.UtcNow;
                long free = await device.WaitFreeAsync(15000, token).ConfigureAwait(false);
                bool taken = false;
                for (int i = 0; i < 10 && !taken && !token.IsCancellationRequested && !device.RecordingAsked; i++)
                {
                    taken = await device.SetDownloadWifiAsync().ConfigureAwait(false);
                    if (!taken)
                        await Task.Delay(1000, token).ConfigureAwait(false);
                }

                if (device.RecordingAsked)
                    return RecordsNow();

                bool on = taken && await device.WaitWifiOnAsync(8000, token).ConfigureAwait(false);

                // (2.55.4) The steps of a download at the level the daily keeps (WARN): why the videos of a camera did not come (the
                // HERO9 at the pool, 10.12.2026) can be read afterwards.
                log.WarnFormat(CultureInfo.InvariantCulture, "GoPro {0:X12} videos: the camera free after {1} ms, its Wi-Fi {2} after {3:0} ms.", device.Address, free,
                    on ? "on" : (taken ? "asked (not said on)" : "not taken"), (DateTime.UtcNow - asked).TotalMilliseconds);
                string[] credentials = null;
                for (int i = 0; i < 6 && credentials == null && !token.IsCancellationRequested; i++)
                {
                    credentials = await device.ReadWifiCredentialsAsync().ConfigureAwait(false);
                    if (credentials == null)
                        await Task.Delay(1000, token).ConfigureAwait(false);
                }

                if (credentials == null)
                {
                    log.WarnFormat("GoPro {0:X12} videos: its Wi-Fi could not be read by Bluetooth.", device.Address);
                    return GoProText.T("δεν διαβάστηκε το Wi-Fi της κάμερας από το Bluetooth.", "the Wi-Fi of the camera could not be read by Bluetooth.");
                }

                if (device.RecordingAsked)
                    return RecordsNow();

                // (2.55.4) A sensor that started to give its log meanwhile: the computer joins the camera after it.
                await WaitForSensorAsync(device, alias, progress, token).ConfigureAwait(false);
                Report(progress, alias + ": " + GoProText.T("ο υπολογιστής μπαίνει στο Wi-Fi της κάμερας…", "the computer joins the Wi-Fi of the camera…"), 0, 0);
                wifi = new GoProWifi();
                GoProWifi w = wifi;
                string ssid = credentials[0];
                string password = credentials[1];
                // (2.56.2) Its network not on the air 12 s after the join began: its Wi-Fi off and on again by Bluetooth, once.
                Func<bool> restart = () =>
                {
                    if (device.RecordingAsked || token.IsCancellationRequested)
                        return false;

                    bool off = device.SetWifiAsync(false).GetAwaiter().GetResult();
                    Thread.Sleep(2000);
                    bool takenAgain = device.SetDownloadWifiAsync().GetAwaiter().GetResult();
                    bool onAgain = takenAgain && device.WaitWifiOnAsync(8000, token).GetAwaiter().GetResult();
                    log.WarnFormat("GoPro {0:X12} videos: its network not heard: its Wi-Fi off ({1}), on again ({2}, said on {3}).", device.Address, off, takenAgain, onAgain);
                    return onAgain;
                };

                string error = await Task.Run(() => w.Join(ssid, password, 30000, token, restart)).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (error != null)
                {
                    // (2.56.2) What the camera says of itself then (a HERO9 that ran low or hot may say its Wi-Fi is on without sending it).
                    GoProState state = device.Snapshot("");
                    log.WarnFormat(CultureInfo.InvariantCulture, "GoPro {0:X12} videos: the computer did not join its Wi-Fi (the camera says: Wi-Fi on {1}, battery {2} %, hot {3}, cold {4}, busy {5}).",
                        device.Address, state.WifiOn, state.BatteryPercent, state.Hot, state.Cold, state.Busy);
                    return error;
                }

                using (HttpClient http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan })
                {
                    // The list of the card (the HTTP server of the camera may need a few seconds after the join).
                    IList<RemoteMediaFile> files = null;
                    for (int i = 0; i < 10 && files == null && !token.IsCancellationRequested; i++)
                    {
                        files = await ListAsync(http, token).ConfigureAwait(false);
                        if (files == null)
                            await Task.Delay(1000, token).ConfigureAwait(false);
                    }

                    if (files == null)
                    {
                        log.WarnFormat("GoPro {0:X12} videos: the list of its card did not come (10 times).", device.Address);
                        return GoProText.T("η κάμερα δεν έδωσε τη λίστα της κάρτας της (Wi-Fi).", "the camera did not give the list of its card (Wi-Fi).");
                    }

                    log.DebugFormat("The card of the GoPro {0:X12} has {1} files.", device.Address, files.Count);
                    log.DebugFormat("The latest videos of the card of {0} (its clock): {1}.", alias, Latest(files, 6));
                    IList<RemoteMediaDownload> wanted = choose(files) ?? new List<RemoteMediaDownload>();
                    long total = 0;
                    foreach (RemoteMediaDownload d in wanted)
                        total += Math.Max(0, d.File.Size);

                    log.WarnFormat(CultureInfo.InvariantCulture, "GoPro {0:X12} videos: its card has {1} videos, {2} to download ({3:0.0} MB).", device.Address, files.Count, wanted.Count, total / 1048576.0);

                    long done = 0;
                    int n = 0;
                    foreach (RemoteMediaDownload d in wanted)
                    {
                        token.ThrowIfCancellationRequested();
                        n++;
                        string label = string.Format(CultureInfo.InvariantCulture, "{0}: {1} ({2}/{3})", alias, d.File.Name, n, wanted.Count);
                        long before = done;
                        Action<long> onBytes = bytes =>
                        {
                            Report(progress, label, before + bytes, total);
                            device.SetNotice(GoProText.T("Κατέβασμα βίντεο ", "Downloading videos ") +
                                (total > 0 ? ((before + bytes) * 100 / total).ToString(CultureInfo.InvariantCulture) + " %" : "…"), false, 20);
                        };

                        DateTime fileStart = DateTime.UtcNow;
                        string failed = await DownloadFileAsync(http, d, token, onBytes).ConfigureAwait(false);

                        // (2.55.0) A download cut in the middle (Windows left the network of the camera, which has no internet): once more,
                        // back on the network of the camera first, on a new connection.
                        if (failed != null && !File.Exists(d.TargetPath) && !token.IsCancellationRequested)
                        {
                            log.WarnFormat("GoPro {0:X12} videos: the download of {1} stopped: once more.", device.Address, d.File.Name);
                            await Task.Delay(1500, token).ConfigureAwait(false);
                            string back = null;
                            if (!w.OnCamera())
                            {
                                Report(progress, alias + ": " + GoProText.T("ο υπολογιστής ξαναμπαίνει στο Wi-Fi της κάμερας…", "the computer joins the Wi-Fi of the camera again…"), before, total);
                                back = await Task.Run(() => w.Rejoin(20000, token)).ConfigureAwait(false);
                                token.ThrowIfCancellationRequested();
                            }

                            if (back == null)
                            {
                                using (HttpClient again = new HttpClient { Timeout = Timeout.InfiniteTimeSpan })
                                    failed = await DownloadFileAsync(again, d, token, onBytes).ConfigureAwait(false);

                                if (failed == null)
                                    log.DebugFormat("{0} came whole the second time.", d.File.Name);
                            }
                        }

                        if (failed != null)
                        {
                            log.WarnFormat("GoPro {0:X12} videos: {1} did not come whole.", device.Address, d.File.Name);
                            return d.File.Name + ": " + failed;
                        }

                        // (2.55.0) How fast the Wi-Fi of the camera gave it (the band of the camera: 2.4 or 5 GHz).
                        double seconds = Math.Max(0.001, (DateTime.UtcNow - fileStart).TotalSeconds);
                        log.WarnFormat(CultureInfo.InvariantCulture, "GoPro {0:X12} videos: {1}: {2:0.0} MB in {3:0.0} s ({4:0.0} MB/s).", device.Address, d.File.Name, Math.Max(0, d.File.Size) / 1048576.0, seconds,
                            Math.Max(0, d.File.Size) / 1048576.0 / seconds);

                        done += Math.Max(0, d.File.Size);
                    }

                    device.SetNotice(GoProText.T("Τα βίντεο κατέβηκαν στον υπολογιστή ✓", "The videos are on the computer ✓"), false, 60);
                    return null;
                }
            }
            catch (OperationCanceledException)
            {
                return GoProText.T("σταμάτησε.", "stopped.");
            }
            catch (Exception e)
            {
                log.Error("Error while downloading the videos of the GoPro.", e);
                return GoProText.T("το κατέβασμα σταμάτησε από λάθος: ξαναδοκίμασε.", "the download stopped on an error: try again.");
            }
            finally
            {
                if (wifi != null)
                {
                    try { wifi.Dispose(); }
                    catch (Exception e) { log.Error("Error while giving the Wi-Fi back.", e); }
                }

                device.SetPreviewWanted(false);

                // (2.55.1) A recording asked turns this Wi-Fi off itself before it starts (one command at a time): left to it.
                if (!device.RecordingAsked)
                {
                    try
                    {
                        if (device.IsConnected)
                            await device.SetWifiAsync(false).ConfigureAwait(false);
                    }
                    catch (Exception) { }

                    device.DownloadWifiEnded();
                }

                Interlocked.Exchange(ref busy, 0);
            }
        }

        /// <summary>
        /// (Swim 2.55.4) While a motion sensor gives its log by Bluetooth the download waits (SensorWait at most): its Wi-Fi and the
        /// Bluetooth of the cameras take the radio of the computer that the log needs (at the pool its log came at 1 kB/s instead of 20
        /// and its link dropped while the videos came down).
        /// </summary>
        private static async Task WaitForSensorAsync(GoProDevice device, string alias, IProgress<RemoteMediaProgress> progress, CancellationToken token)
        {
            if (!MotionSensors.Downloading)
                return;

            Report(progress, alias + ": " + GoProText.T("περιμένει να κατέβει η καταγραφή του αισθητήρα…", "waits for the log of the motion sensor…"), 0, 0);
            TimeSpan waited = await MotionSensors.WaitDownloadAsync(SensorWait, token).ConfigureAwait(false);
            log.WarnFormat(CultureInfo.InvariantCulture, "GoPro {0:X12} videos: waited {1:0.0} s for the log of the motion sensor.", device.Address, waited.TotalSeconds);
        }

        /// <summary>(2.55.1) The answer of a download stopped by a recording asked of the camera.</summary>
        private static string RecordsNow()
        {
            return GoProText.T("η κάμερα ξεκινά εγγραφή: το κατέβασμα συνεχίζει μετά το «Στοπ».",
                "the camera starts recording: the download goes on after the stop.");
        }

        private static void Report(IProgress<RemoteMediaProgress> progress, string text, long done, long total)
        {
            if (progress != null)
                progress.Report(new RemoteMediaProgress { Text = text, Done = done, Total = total });
        }

        /// <summary>The videos of the card (MP4), or null when the camera did not answer.</summary>
        private static async Task<IList<RemoteMediaFile>> ListAsync(HttpClient http, CancellationToken token)
        {
            try
            {
                using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(10));
                    using (HttpResponseMessage response = await http.GetAsync(CameraAddress + "/gopro/media/list", timeout.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return null;

                        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return ParseList(json);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested)
                    throw;

                return null;
            }
            catch (Exception e)
            {
                log.Debug("The list of the card did not come.", e);
                return null;
            }
        }

        /// <summary>{"media":[{"d":"100GOPRO","fs":[{"n":"GX010123.MP4","cre":"1731320000","s":"123456"}…]}…]}: the MP4 files.</summary>
        internal static IList<RemoteMediaFile> ParseList(string json)
        {
            List<RemoteMediaFile> result = new List<RemoteMediaFile>();
            JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(json);
            object media;
            if (root == null || !root.TryGetValue("media", out media) || !(media is ArrayList))
                return result;

            foreach (object folderObject in (ArrayList)media)
            {
                Dictionary<string, object> folder = folderObject as Dictionary<string, object>;
                if (folder == null)
                    continue;

                string d = folder.ContainsKey("d") ? Convert.ToString(folder["d"], CultureInfo.InvariantCulture) : "";
                object fs;
                if (!folder.TryGetValue("fs", out fs) || !(fs is ArrayList))
                    continue;

                foreach (object fileObject in (ArrayList)fs)
                {
                    Dictionary<string, object> file = fileObject as Dictionary<string, object>;
                    if (file == null || !file.ContainsKey("n"))
                        continue;

                    string name = Convert.ToString(file["n"], CultureInfo.InvariantCulture);
                    if (!name.EndsWith(".MP4", StringComparison.OrdinalIgnoreCase))
                        continue;

                    long created = 0;
                    long modified = 0;
                    long size = -1;
                    if (file.ContainsKey("cre"))
                        long.TryParse(Convert.ToString(file["cre"], CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out created);

                    if (file.ContainsKey("mod"))
                        long.TryParse(Convert.ToString(file["mod"], CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out modified);

                    if (file.ContainsKey("s"))
                        long.TryParse(Convert.ToString(file["s"], CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out size);

                    // The camera writes its own clock as seconds since 1970: the local time of the computer since it took its clock.
                    // (2.55.0) "mod": the same time as "cre" on the HERO9 and the HERO12 (not the end of the recording).
                    result.Add(new RemoteMediaFile
                    {
                        Folder = d,
                        Name = name,
                        Created = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Unspecified).AddSeconds(created),
                        Modified = modified > 0 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Unspecified).AddSeconds(modified) : DateTime.MinValue,
                        Size = size
                    });
                }
            }

            // (2.55.0) The HERO9 and the HERO12 give the seconds of these times halved (the 2-second field of the directory of the card,
            // not doubled): a video started at 15:50:38.9 comes as 15:50:19, its hour and minute right (seen at the pool, both cameras the
            // same). When no time of the list has 30 seconds or more, its seconds are doubled, +1 for the middle of their 2 seconds: within
            // a second of the true start of the file. A list with a time of 30 seconds or more is taken as it is.
            if (result.Count > 0 && result.All(f => HalfSeconds(f.Created) && HalfSeconds(f.Modified)))
            {
                foreach (RemoteMediaFile f in result)
                {
                    f.Created = Doubled(f.Created);
                    f.Modified = Doubled(f.Modified);
                }

                log.DebugFormat("The list of the card gives the seconds halved ({0} videos, all under 30 s): doubled.", result.Count);
            }

            return result;
        }

        /// <summary>A time of the list that can be one with its seconds halved (none, or under 30 seconds).</summary>
        private static bool HalfSeconds(DateTime t)
        {
            return t == DateTime.MinValue || t.Year <= 1970 || t.Second < 30;
        }

        /// <summary>The seconds of a time of the list doubled, +1: the middle of the 2 seconds they stand for.</summary>
        private static DateTime Doubled(DateTime t)
        {
            if (t == DateTime.MinValue || t.Year <= 1970)
                return t;

            return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, t.Kind).AddSeconds(2 * t.Second + 1);
        }

        /// <summary>
        /// (Swim 2.55.0) The last videos of a list (by their number), with their start and end on the clock of the camera and their size:
        /// for the log (what the recordings were matched against).
        /// </summary>
        internal static string Latest(IList<RemoteMediaFile> files, int count)
        {
            if (files == null || files.Count == 0)
                return "none";

            List<RemoteMediaFile> sorted = files.OrderBy(f => NumberOf(f.Name)).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
            return string.Join("; ", sorted.Skip(Math.Max(0, sorted.Count - count)).Select(f => string.Format(CultureInfo.InvariantCulture,
                "{0}/{1} {2} to {3}, {4:0.0} MB", f.Folder, f.Name, Stamp(f.Created), Stamp(f.Modified), f.Size / 1048576.0)));
        }

        /// <summary>The number of a GoPro file (GX020123.MP4: 123, then its part), for the order of the recordings.</summary>
        private static long NumberOf(string name)
        {
            int number, part;
            if (name != null && name.Length >= 8 && int.TryParse(name.Substring(4, 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out number) &&
                int.TryParse(name.Substring(2, 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out part))
                return number * 100L + part;

            return 0;
        }

        private static string Stamp(DateTime t)
        {
            return t == DateTime.MinValue || t.Year <= 1970 ? "?" : t.ToString("dd/MM HH:mm:ss", CultureInfo.InvariantCulture);
        }

        /// <summary>One file to a temporary name next to its place, then renamed (a stopped download leaves no file that looks whole).</summary>
        private static async Task<string> DownloadFileAsync(HttpClient http, RemoteMediaDownload d, CancellationToken token, Action<long> onBytes)
        {
            string target = d.TargetPath;
            string partial = target + ".part";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target))
                    return GoProText.T("υπάρχει ήδη αρχείο με αυτό το όνομα.", "a file with this name already exists.");

                string url = CameraAddress + "/videos/DCIM/" + Uri.EscapeDataString(d.File.Folder) + "/" + Uri.EscapeDataString(d.File.Name);
                using (HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return GoProText.T("η κάμερα δεν έδωσε το αρχείο (", "the camera did not give the file (") + (int)response.StatusCode + ").";

                    using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (FileStream output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true))
                    {
                        byte[] buffer = new byte[1 << 20];
                        long written = 0;
                        DateTime lastReport = DateTime.MinValue;
                        while (true)
                        {
                            // (2.55.4) A motion sensor gives its log: the file pauses (FilePause at most), the radio for the sensor;
                            // a connection the camera closed meanwhile is downloaded once more as a cut one.
                            if (MotionSensors.Downloading)
                            {
                                TimeSpan paused = await MotionSensors.WaitDownloadAsync(FilePause, token).ConfigureAwait(false);
                                log.WarnFormat(CultureInfo.InvariantCulture, "GoPro videos: {0} paused {1:0.0} s at {2:0.0} MB for the log of the motion sensor.", d.File.Name, paused.TotalSeconds, written / 1048576.0);
                            }

                            int read = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false);
                            if (read <= 0)
                                break;

                            await output.WriteAsync(buffer, 0, read, token).ConfigureAwait(false);
                            written += read;
                            if ((DateTime.UtcNow - lastReport).TotalMilliseconds > 400)
                            {
                                lastReport = DateTime.UtcNow;
                                onBytes(written);
                            }
                        }

                        onBytes(written);
                        if (d.File.Size > 0 && written != d.File.Size)
                            return GoProText.T("το αρχείο δεν ήρθε ολόκληρο.", "the file did not come whole.");
                    }
                }

                File.Move(partial, target);
                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                log.Error("Error while downloading a video of the GoPro.", e);
                return GoProText.T("το αρχείο δεν κατέβηκε: ", "the file did not download: ") + e.Message;
            }
            finally
            {
                try
                {
                    if (File.Exists(partial))
                        File.Delete(partial);
                }
                catch (Exception) { }
            }
        }
    }
}
