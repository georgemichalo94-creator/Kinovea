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
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The motion sensor of a video: its log found next to it (the recording of this computer that made the video, else the
    /// same name with the sensor as camera), read with its companion (the horns of the start signal, the calibration of its
    /// accelerometer) and the analysis of each swim of the video on the time of the video. Read once and kept.
    /// </summary>
    public sealed class SwimSensorTrack
    {
        public string Path = "";
        public SwimImuRecording Recording;
        public string Serial = "";
        public string Style = "";

        /// <summary>The horns of the start signal of the recording, on the clock of the sensor (seconds), in their order.</summary>
        public List<double> Horns = new List<double>();

        /// <summary>(2.56.11) The same where the clock of the computer said them (the lateness of its speaker not added).</summary>
        public List<double> ClockHorns = new List<double>();

        /// <summary>(2.56.11) HornShift is the one the videos of this recording heard (else the one taken on this computer).</summary>
        public bool HornHeard;

        /// <summary>(2.56.11) Where the log was cut: a second after the cameras stopped (sensor seconds; NaN: not cut).</summary>
        public double CutAt = double.NaN;

        /// <summary>
        /// (2.55.6) How much later than the clock of the computer said them the horns are taken (s): as the videos of the recording heard
        /// them («hornLate» of the companion, kept by «όλα μαζί»), else as they were last heard on this computer (its speaker gives the
        /// horn later than its clock says: 0.7 s on 10.12.2026).
        /// </summary>
        public double HornShift;

        private DateTime written;

        /// <summary>(2.56.0) When its companion was written: the horns heard, the clicks of the distances, read again when it changes.</summary>
        private DateTime companionWritten;
        private readonly Dictionary<string, SwimSensorSwim> swims = new Dictionary<string, SwimSensorSwim>();
        private static readonly object locker = new object();
        private static readonly Dictionary<string, KeyValuePair<DateTime, string>> found = new Dictionary<string, KeyValuePair<DateTime, string>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, SwimSensorTrack> read = new Dictionary<string, SwimSensorTrack>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, SwimSensorSwim> given = new Dictionary<string, SwimSensorSwim>(StringComparer.OrdinalIgnoreCase);
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>The sensor of a swim of a video (null: no sensor, or it does not hold that swim).</summary>
        public static SwimSensorSwim SwimOf(string videoPath, SwimTechPhase phase, string style)
        {
            // (2.55.7) A swim of 25 m, or a start of the technique analysis (its head at 5/10/15 as the distances of the sensor).
            // A start of a race (Attempt 0) never: the race analysis stays as it is.
            if (phase == null || (!phase.SwimTest && !(phase.Kind == SwimPhaseKind.Start && phase.Attempt > 0)))
                return null;

            lock (locker)
            {
                SwimSensorSwim swim;
                if (given.TryGetValue((videoPath ?? "") + "|" + phase.Id, out swim))
                    return swim;
            }

            try
            {
                SwimSensorTrack track = Of(videoPath);
                return track != null ? track.Swim(phase, style) : null;
            }
            catch (Exception e)
            {
                log.Error("Could not read the motion sensor of the video.", e);
                return null;
            }
        }

        /// <summary>
        /// A swim of the sensor given as it is for a swim of a video (the checks draw the panel with a fictional sensor); null takes it back.
        /// </summary>
        public static void Give(string videoPath, string phaseId, SwimSensorSwim swim)
        {
            string key = (videoPath ?? "") + "|" + phaseId;
            lock (locker)
            {
                if (swim == null)
                    given.Remove(key);
                else
                    given[key] = swim;
            }
        }

        /// <summary>The sensor of a video, read (null: none). Where its log is, is looked for again every 20 s (a log comes down later).</summary>
        public static SwimSensorTrack Of(string videoPath)
        {
            if (string.IsNullOrEmpty(videoPath))
                return null;

            string logPath;
            lock (locker)
            {
                KeyValuePair<DateTime, string> known;
                if (found.TryGetValue(videoPath, out known) && (DateTime.UtcNow - known.Key).TotalSeconds < 20)
                {
                    logPath = known.Value;
                }
                else
                {
                    logPath = FindLog(videoPath);
                    found[videoPath] = new KeyValuePair<DateTime, string>(DateTime.UtcNow, logPath);
                }
            }

            return OfLog(logPath);
        }

        /// <summary>(2.56.0) The sensor of a log, read (null: none): read again when the log or its companion changed.</summary>
        public static SwimSensorTrack OfLog(string logPath)
        {
            if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
                return null;

            DateTime stamp = File.GetLastWriteTimeUtc(logPath);
            DateTime companionStamp = CompanionStamp(logPath);
            lock (locker)
            {
                SwimSensorTrack track;
                if (read.TryGetValue(logPath, out track) && track.written == stamp && track.companionWritten == companionStamp)
                    return track;

                track = Load(logPath);
                if (track != null)
                {
                    track.written = stamp;
                    track.companionWritten = companionStamp;
                    read[logPath] = track;
                }

                return track;
            }
        }

        /// <summary>(2.56.0) When the companion of a log was written (MinValue: none).</summary>
        private static DateTime CompanionStamp(string logPath)
        {
            try
            {
                string companion = System.IO.Path.ChangeExtension(logPath, ".json");
                return File.Exists(companion) ? File.GetLastWriteTimeUtc(companion) : DateTime.MinValue;
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }

        /// <summary>(2.56.0) A log read again the next time (its companion changed in this program).</summary>
        public static void Forget(string logPath)
        {
            if (string.IsNullOrEmpty(logPath))
                return;

            lock (locker)
                read.Remove(logPath);
        }

        /// <summary>
        /// The log of the sensor of a video: the recording of this computer whose camera made the video, else in its folder the log named
        /// as it with the sensor as camera (the same number after it when the video has one: a second attempt of the day).
        /// </summary>
        public static string FindLog(string videoPath)
        {
            string byTake = SwimGoProTakes.SensorLogOf(videoPath);
            if (!string.IsNullOrEmpty(byTake) && File.Exists(byTake))
                return byTake;

            string folder = System.IO.Path.GetDirectoryName(videoPath);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                return null;

            string video = System.IO.Path.GetFileNameWithoutExtension(videoPath);
            string marker = "_" + SwimSensorAttempts.FileAlias;
            List<string> matches = new List<string>();
            foreach (string sbem in Directory.GetFiles(folder, "*.sbem"))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(sbem);
                int at = name.LastIndexOf(marker, StringComparison.Ordinal);
                if (at <= 0)
                    continue;

                string prefix = name.Substring(0, at);
                string number = name.Substring(at + marker.Length);
                if (!video.StartsWith(prefix + "_", StringComparison.Ordinal))
                    continue;

                // The rest of the name of the video: its camera, and the same number as the log (none, or "_2"…).
                string rest = video.Substring(prefix.Length + 1);
                bool numbered = number.Length > 0;
                bool videoNumbered = System.Text.RegularExpressions.Regex.IsMatch(rest, "_[0-9]+$");
                if (numbered != videoNumbered || (numbered && !rest.EndsWith(number, StringComparison.Ordinal)))
                    continue;

                matches.Add(sbem);
            }

            return matches.Count == 1 ? matches[0] : null;
        }

        /// <summary>A log and its companion (.json), calibrated by the calibration of its sensor.</summary>
        public static SwimSensorTrack Load(string logPath)
        {
            byte[] bytes = File.ReadAllBytes(logPath);
            SwimImuRecording rec = SwimSbem.Decode(bytes);
            if (rec == null || rec.Count < 50)
                return null;

            SwimSensorTrack track = new SwimSensorTrack { Path = logPath, Recording = rec };
            string companion = System.IO.Path.ChangeExtension(logPath, ".json");
            SwimImuCalibration calibration = null;
            if (File.Exists(companion))
            {
                JObject o = Companion(companion);
                track.Serial = (string)o["serial"] ?? "";
                track.Style = (string)o["style"] ?? "";
                // (2.55.6) The horns as the videos heard them (HornShift). (2.56.11) Only a lateness that can be (2.93 s was kept on
                // 14.12.2026 from a recording without a start, and taken for the next ones: their signal 2 s late), else the one taken on
                // this computer (the median of the horns heard with a start right after them).
                JToken kept = o["hornLate"];
                double heard = kept != null && (kept.Type == JTokenType.Float || kept.Type == JTokenType.Integer) ? (double)kept : double.NaN;
                track.HornHeard = SwimSensorSettings.HornLateFits(heard);
                track.HornShift = track.HornHeard ? heard : SwimSensorAttempts.Settings.HornLateNow;

                JArray horns = o["hornsUtc"] as JArray;
                if (horns != null)
                {
                    foreach (JToken h in horns)
                    {
                        DateTime utc;
                        if (DateTime.TryParse((string)h, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc))
                        {
                            long clock = (utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10;
                            long micros = (utc.AddTicks((long)Math.Round(track.HornShift * TimeSpan.TicksPerSecond)) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10;
                            double? s = rec.SecondsOfUtc(micros), saidAt = rec.SecondsOfUtc(clock);
                            if (s.HasValue && saidAt.HasValue)
                            {
                                track.Horns.Add(s.Value);
                                track.ClockHorns.Add(saidAt.Value);
                            }
                        }
                    }
                }

                // (2.56.11) Not after the cameras stopped: the log goes on until it comes down (30 – 80 s more on 14.12.2026, the swimmer
                // standing in the water, getting out: taken for strokes, a touch at 98 s, speeds below 0).
                string stopText = o["stopUtc"] != null && o["stopUtc"].Type == JTokenType.String ? (string)o["stopUtc"] : null;
                DateTime stop;
                if (!string.IsNullOrEmpty(stopText) && DateTime.TryParse(stopText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out stop))
                {
                    double? s = rec.SecondsOfUtc((stop - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10);
                    if (s.HasValue && rec.CutAfter(s.Value + 1.0))
                        track.CutAt = s.Value + 1.0;
                }

                JObject c = o["calibration"] as JObject;
                if (c != null)
                    calibration = c.ToObject<SwimImuCalibration>();
            }

            if (calibration == null)
                calibration = SwimImuCalibrations.Of(track.Serial);
            if (calibration != null)
                calibration.Apply(rec);

            return track;
        }

        /// <summary>
        /// (2.55.6) The companion of a log, its times as they were written: Json.NET reads a time of ISO text as a date, and its text then
        /// is without the fractions of a second (the horns were off by up to a second).
        /// </summary>
        private static JObject Companion(string path)
        {
            using (StringReader text = new StringReader(File.ReadAllText(path, Encoding.UTF8)))
            using (JsonTextReader reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }

        /// <summary>
        /// (2.55.6) The horns of a log as the videos of its recording heard them (total: s after the clock of the computer said them, as
        /// «όλα μαζί» measured it), kept in its companion: «hornLate» (read as HornShift) and «hornsHeardUtc» (to read by eye); the last
        /// heard on this computer for the logs whose horns no video heard yet (SwimSensorSettings.HornLate).
        /// </summary>
        public static void KeepLate(string logPath, double total)
        {
            KeepLate(logPath, total, true);
        }

        /// <summary>
        /// (2.56.11) As above; learn: taken for the logs no video heard yet too (only a horn the swimmer started right after: a horn heard
        /// in a recording without a start, 2.93 s late, was taken for all the next ones on 14.12.2026). Not a lateness that cannot be.
        /// </summary>
        public static void KeepLate(string logPath, double total, bool learn)
        {
            try
            {
                string companion = System.IO.Path.ChangeExtension(logPath, ".json");
                if (!SwimSensorSettings.HornLateFits(total) || !File.Exists(companion))
                    return;

                if (learn)
                    SwimSensorAttempts.SetHornLate(total);

                // (2.56.0) Through the store of the companions: one writer at a time across the programs, its other parts kept.
                bool kept = false;
                SwimSensorCompanion.Change(logPath, o =>
                {
                    JArray horns = o["hornsUtc"] as JArray;
                    if (horns == null || horns.Count == 0)
                        return false;

                    JArray heard = new JArray();
                    foreach (JToken h in horns)
                    {
                        DateTime utc;
                        if (DateTime.TryParse((string)h, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc))
                            heard.Add(utc.AddTicks((long)Math.Round(total * TimeSpan.TicksPerSecond)).ToString("o", CultureInfo.InvariantCulture));
                    }

                    if (heard.Count != horns.Count)
                        return false;

                    o["hornLate"] = Math.Round(total, 4);
                    o["hornsHeardUtc"] = heard;
                    kept = true;
                    return true;
                });

                if (!kept)
                    return;

                log.WarnFormat(CultureInfo.InvariantCulture, "Motion sensor: its horns as the videos heard them kept with its log ({0:0.000} s after the clock of the computer).", total);
            }
            catch (Exception e)
            {
                log.Error("The horns heard could not be kept with the log of the sensor.", e);
            }
        }

        /// <summary>
        /// The analysis of a swim of the video on its time: the clock of the sensor set on the swim (the dive by its entry, which the
        /// sensor feels as the end of the flight at 0 g, against the entry of the video; the push from the water by the end of the push;
        /// else by the horn of the start signal, else by the first movement), then the distances of the swim (5/10/15/20 and its 25) as
        /// the measurements of the speed.
        /// </summary>
        public SwimSensorSwim Swim(SwimTechPhase p, string style)
        {
            SwimTest25 swim = p.Swim;
            string s = !string.IsNullOrEmpty(style) ? style : (!string.IsNullOrEmpty(Style) ? Style : "fs");
            StringBuilder key = new StringBuilder(p.Id ?? "").Append('|').Append(s).Append('|').Append(p.Entry).Append('|').Append(p.Reaction);
            if (swim != null)
            {
                foreach (int d in SwimTest25.Marks)
                    key.Append('|').Append(swim.TimeAt(d));
            }

            // (2.55.7) The clicks of a start (the head at 5/10/15): each one changes the speed.
            foreach (KeyValuePair<int, double> split in p.Splits)
                key.Append('|').Append(split.Key).Append(':').Append(split.Value.ToString("R", CultureInfo.InvariantCulture));

            lock (swims)
            {
                SwimSensorSwim known;
                if (swims.TryGetValue(key.ToString(), out known))
                    return known;
            }

            SwimSensorSwim result = Align(p, s);
            lock (swims)
                swims[key.ToString()] = result;

            return result;
        }

        private SwimSensorSwim Align(SwimTechPhase p, string style)
        {
            bool push = p.Swim != null && p.Swim.Push;
            // (2.55.0) The last horn, as the window of the sensor and «όλα μαζί» (after a false start, the horn again).
            double signal = Horns.Count > 0 ? Horns[Horns.Count - 1] : double.NaN;
            SwimImuAnalysis first = SwimImuAnalysis.Analyze(Recording, style, signal, null, double.NaN);
            if (double.IsNaN(first.Motion))
                return null;

            double offset;
            string by;
            if (push)
            {
                double off = PushEnd(first);
                if (double.IsNaN(off))
                    return null;
                offset = off;
                by = "push-off";
            }
            else if (!double.IsNaN(signal))
            {
                // (2.55.7) The horn first: heard by the cameras (SwimSensorTrack.HornShift) as the signal of the video is, the same moment
                // as «όλα μαζί»; the entry of the sensor (the end of its flight, at the hips) is not the entry of the head of the video.
                offset = signal;
                by = "horn";
            }
            else if (p.Entry.HasValue && !double.IsNaN(first.Entry))
            {
                offset = first.Entry - p.Entry.Value;
                by = "entry";
            }
            else if (p.Reaction.HasValue)
            {
                offset = first.Motion - p.Reaction.Value;
                by = "first movement";
            }
            else
            {
                return null;
            }

            // The distances of the swim on the clock of the sensor: the head at 5/10/15/20, at the end the head at 25 (a pool of 50 m) or
            // the touch (the head 0.7 m short of the hands).
            List<KeyValuePair<double, double>> splits = new List<KeyValuePair<double, double>>();
            double touch = double.NaN;
            if (p.Swim == null && p.Kind == SwimPhaseKind.Start)
            {
                // (2.55.7) A start: the head at 5/10/15 as clicked (t from the signal), in metres (a pool in yards: 5 and 10 yd, its «15»
                // at the 15 m mark, 16.4 yd, as the panel has them).
                double k = Math.Abs(p.Mark - 15.0) > 1e-6 ? SwimRace.Yard : 1.0;
                foreach (int d in new[] { 5, 10, 15 })
                {
                    double t;
                    if (p.Splits.TryGetValue(d, out t))
                        splits.Add(new KeyValuePair<double, double>(offset + t, (d == 15 ? p.Mark : d) * k));
                }
            }

            if (p.Swim != null)
            {
                foreach (int d in new[] { 5, 10, 15, 20 })
                {
                    double? t = p.Swim.TimeAt(d);
                    if (t.HasValue)
                        splits.Add(new KeyValuePair<double, double>(offset + t.Value, d));
                }

                double? end = p.Swim.Final;
                if (end.HasValue)
                {
                    splits.Add(new KeyValuePair<double, double>(offset + end.Value, p.Swim.HeadAt25 ? 25.0 : 24.3));
                    if (!p.Swim.HeadAt25)
                        touch = offset + end.Value;
                }
            }

            // (2.55.6) Without a horn the time 0 of the video stands for the signal: the movement is not looked for only after it.
            // (2.55.7) One distance is enough: the rest at the first movement is the other end.
            SwimImuAnalysis a = SwimImuAnalysis.Analyze(Recording, style, double.IsNaN(signal) ? offset : signal, splits.Count >= 1 ? splits : null, touch, !double.IsNaN(signal));
            if (a.Speed.Length == 0 || double.IsNaN(a.Motion))
                return null;

            log.DebugFormat("Motion sensor of a swim: set by its {0} ({1:0.000} s), {2} distances, ±{3:0.000} m/s, head {4:0.00} m ahead. {5}",
                by, offset, splits.Count, a.SpeedError, a.HeadOffset, string.Join("; ", a.Notes));
            return new SwimSensorSwim { Analysis = a, Offset = offset, AlignedBy = by, Distances = splits.Count };
        }

        /// <summary>The end of the push from the wall (the feet leave it): after the first movement, the forward acceleration back under zero.</summary>
        private static double PushEnd(SwimImuAnalysis a)
        {
            int i0 = Array.BinarySearch(a.T, a.Motion);
            if (i0 < 0)
                i0 = ~i0;
            bool pushed = false;
            for (int i = i0; i < a.T.Length && a.T[i] < a.Motion + 1.5; i++)
            {
                if (a.Forward[i] > 2.0)
                    pushed = true;
                else if (pushed && a.Forward[i] < 0)
                    return a.T[i];
            }

            return double.NaN;
        }
    }

    /// <summary>(2.55.0) The sensor on a swim of a video: its analysis and where its clock is on the time of the swim.</summary>
    public sealed class SwimSensorSwim
    {
        public SwimImuAnalysis Analysis;

        /// <summary>The time of the sensor at the origin of the swim (its t = 0), and how it was set ("entry", "push-off", "horn"…).</summary>
        public double Offset;
        public string AlignedBy = "";

        /// <summary>The distances of the video it was tied to.</summary>
        public int Distances;

        /// <summary>The speed of the hips at a time of the swim (s from its origin).</summary>
        public double SpeedAt(double t)
        {
            return Analysis.SpeedAt(Offset + t);
        }

        /// <summary>Its uncertainty there (1 σ, m/s).</summary>
        public double SigmaAt(double t)
        {
            return SwimImuAnalysis.Interp(Analysis.T, Analysis.SpeedSigma, Offset + t);
        }

        public double RollAt(double t)
        {
            return Analysis.RollAt(Offset + t);
        }

        /// <summary>A time of the sensor on the time of the swim (NaN stays NaN).</summary>
        public double OnSwim(double sensorTime)
        {
            return sensorTime - Offset;
        }

        /// <summary>From the first movement to the touch (or the end of the log), on the time of the swim.</summary>
        public double From
        {
            get { return Analysis.Motion - Offset; }
        }

        public double To
        {
            get { return (!double.IsNaN(Analysis.Touch) ? Analysis.Touch : Analysis.T[Analysis.T.Length - 1]) - Offset; }
        }
    }

    /// <summary>
    /// (2.56.0) The companion of a log of the sensor (its .json beside it) as the store of what its recording keeps for more than one
    /// Kinovea: the window of the cameras makes «όλα μαζί», the window of the videos «Προβολή Swim» shows it and takes the clicks of the
    /// distances. In it: where each video of the recording is on the clock of the sensor («videos»: the second of the sensor at second 0
    /// of the video) and its horn («horn»), kept by «όλα μαζί»; the clicks («clicks»). One writer at a time across the programs (a named
    /// mutex), each change made on the companion read again just then and written whole (a file beside it, then put in its place): the
    /// file of the recordings is written by the window of the cameras only.
    /// </summary>
    public static class SwimSensorCompanion
    {
        private const string MutexName = "Local\\KinoveaSwimSensorCompanion";
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public static string PathOf(string logPath)
        {
            return System.IO.Path.ChangeExtension(logPath, ".json");
        }

        /// <summary>The companion of a log as it is now (null: none, or not readable). Its times stay text (as written).</summary>
        public static JObject Read(string logPath)
        {
            if (string.IsNullOrEmpty(logPath))
                return null;

            string path = PathOf(logPath);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (!File.Exists(path))
                        return null;

                    using (StringReader text = new StringReader(File.ReadAllText(path, Encoding.UTF8)))
                    using (JsonTextReader reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                        return JObject.Load(reader);
                }
                catch (IOException)
                {
                    // Being put in its place by the other program: a moment later.
                    Thread.Sleep(30);
                }
                catch (Exception e)
                {
                    log.Error("The companion of a log of the sensor could not be read.", e);
                    return null;
                }
            }

            return null;
        }

        /// <summary>
        /// A change of the companion of a log: `change` gets it as it is now and says whether to write it. False: no companion, nothing to
        /// change, or not written.
        /// </summary>
        public static bool Change(string logPath, Func<JObject, bool> change)
        {
            if (string.IsNullOrEmpty(logPath) || change == null)
                return false;

            // A log without its companion (not written when it came down): one made for it.
            string path = PathOf(logPath);
            if (!File.Exists(path) && !File.Exists(logPath))
                return false;

            using (Mutex mutex = new Mutex(false, MutexName))
            {
                bool owned = false;
                try
                {
                    try
                    {
                        owned = mutex.WaitOne(TimeSpan.FromSeconds(3));
                    }
                    catch (AbandonedMutexException)
                    {
                        owned = true;
                    }

                    bool exists = File.Exists(path);
                    JObject o = exists ? Read(logPath) : new JObject();
                    if (o == null || !change(o))
                        return false;

                    string temp = path + ".tmp";
                    File.WriteAllText(temp, o.ToString(Formatting.Indented), new UTF8Encoding(false));
                    for (int attempt = 0; ; attempt++)
                    {
                        try
                        {
                            if (exists)
                                File.Replace(temp, path, null);
                            else
                                File.Move(temp, path);
                            break;
                        }
                        catch (IOException)
                        {
                            if (attempt >= 4)
                                throw;
                            Thread.Sleep(40);
                        }
                    }

                    SwimSensorTrack.Forget(logPath);
                    return true;
                }
                catch (Exception e)
                {
                    log.Error("The companion of a log of the sensor could not be written.", e);
                    return false;
                }
                finally
                {
                    if (owned)
                        mutex.ReleaseMutex();
                }
            }
        }

        /// <summary>
        /// Kept by «όλα μαζί»: where its videos are on the clock of the sensor (the second of the sensor at second 0 of each), its horn on
        /// the clock of the sensor (NaN: none) and whether the videos heard it; the clicks it was made with («madeFor»: the change of the
        /// clicks then, "" for none).
        /// </summary>
        public static bool KeepVideos(string logPath, IDictionary<string, double> videos, double horn, bool heard, string madeFor)
        {
            return Change(logPath, o =>
            {
                JObject v = o["videos"] as JObject ?? new JObject();

                // The videos of before stay (a «όλα μαζί» replaced may still be open): the ones gone from the disk not.
                foreach (JProperty p in v.Properties().ToList())
                {
                    if (!videos.Keys.Any(k => string.Equals(k, p.Name, StringComparison.OrdinalIgnoreCase)) && !File.Exists(p.Name))
                        p.Remove();
                }

                foreach (KeyValuePair<string, double> kv in videos)
                {
                    if (!string.IsNullOrEmpty(kv.Key) && !double.IsNaN(kv.Value))
                        v[kv.Key] = Math.Round(kv.Value, 4);
                }

                o["videos"] = v;
                if (!double.IsNaN(horn))
                {
                    o["horn"] = Math.Round(horn, 4);
                    o["hornHeard"] = heard;
                }

                // (2.56.11) Its horn looked for where the clock of the computer said it, with the start after it (SyncVersion).
                o["sync"] = SyncVersion;

                JObject c = o["clicks"] as JObject;
                if (c != null && madeFor != null)
                    c["madeFor"] = madeFor;

                return true;
            });
        }

        /// <summary>
        /// (2.56.11) The way «όλα μαζί» was made, kept with the videos: 2 from 2.56.11 (the horn looked for where the clock of the
        /// computer said it, with the start of the swimmer after it; before, none: its signal could be 2 s late, 14.12.2026); 3 from
        /// 2.56.12 (the attempt only: from a little before the signal to a little after the last click).
        /// </summary>
        public const int SyncVersion = 3;

        /// <summary>(2.56.12) The way «όλα μαζί» of a log with horns was made (0: before 2.56.11), -1 when it has none or no horn.</summary>
        public static int SyncOf(JObject o)
        {
            if (o == null)
                return -1;

            JArray horns = o["hornsUtc"] as JArray;
            JObject videos = o["videos"] as JObject;
            if (horns == null || horns.Count == 0 || videos == null || videos.Count == 0)
                return -1;

            JToken sync = o["sync"];
            return sync != null && sync.Type == JTokenType.Integer ? (int)sync : 0;
        }

        /// <summary>(2.56.11) «όλα μαζί» of a log with horns made before SyncVersion.</summary>
        public static bool SyncOld(JObject o)
        {
            int sync = SyncOf(o);
            return sync >= 0 && sync < SyncVersion;
        }

        /// <summary>The second of the sensor at second 0 of a video of the recording (NaN: not known: «όλα μαζί» not made yet).</summary>
        public static double VideoAt0(JObject o, string videoPath)
        {
            JObject v = o == null ? null : o["videos"] as JObject;
            if (v == null || string.IsNullOrEmpty(videoPath))
                return double.NaN;

            foreach (JProperty p in v.Properties())
            {
                if (string.Equals(p.Name, videoPath, StringComparison.OrdinalIgnoreCase) && (p.Value.Type == JTokenType.Float || p.Value.Type == JTokenType.Integer))
                    return (double)p.Value;
            }

            return double.NaN;
        }

        /// <summary>The horn on the clock of the sensor as «όλα μαζί» took it (NaN: none); heard: the videos heard it.</summary>
        public static double Horn(JObject o, out bool heard)
        {
            heard = false;
            JToken h = o == null ? null : o["horn"];
            if (h == null || (h.Type != JTokenType.Float && h.Type != JTokenType.Integer))
                return double.NaN;

            JToken k = o["hornHeard"];
            heard = k != null && k.Type == JTokenType.Boolean && (bool)k;
            return (double)h;
        }

        /// <summary>The clicks of the distances of a recording (null: none yet).</summary>
        public static SwimSensorClicks ClicksOf(JObject o)
        {
            JObject c = o == null ? null : o["clicks"] as JObject;
            if (c == null)
                return null;

            try
            {
                return c.ToObject<SwimSensorClicks>();
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static SwimSensorClicks ClicksOf(string logPath)
        {
            return ClicksOf(Read(logPath));
        }

        /// <summary>The clicks written whole («changed» now unless asked to keep it: «full» only), their marks for the speed with them.</summary>
        public static bool KeepClicks(string logPath, SwimSensorClicks clicks)
        {
            if (clicks == null)
                return false;

            return Change(logPath, o =>
            {
                // What «όλα μαζί» was made with is said by «όλα μαζί» only (KeepVideos): kept as the companion has it.
                JObject before = o["clicks"] as JObject;
                JToken made = before != null ? before["madeFor"] : null;
                JToken pdf = before != null ? before["pdfFor"] : null;
                JObject now = JObject.FromObject(clicks);
                if (made != null)
                    now["madeFor"] = made;
                // (2.56.15) Kept as the companion has it too (said by the making again for a PDF missing only).
                if (pdf != null)
                    now["pdfFor"] = pdf;
                o["clicks"] = now;
                return true;
            });
        }

        /// <summary>
        /// «Όλα μαζί» wanted again for the clicks: changed after it was made last with them, and asked («Πλήρης ανάλυση ▶»: then at once)
        /// or not changed for `quiet` (the analysis of the technique: once it rests). Asked: shown when made.
        /// </summary>
        public static bool RemakeWanted(SwimSensorClicks c, DateTime nowUtc, TimeSpan quiet, out bool asked)
        {
            asked = false;
            if (c == null || c.Kind == SwimSensorClicks.KindTurn)
                return false;

            DateTime changed = SwimSensorClicks.Utc(c.Changed), made = SwimSensorClicks.Utc(c.MadeFor), full = SwimSensorClicks.Utc(c.Full);
            if (changed == DateTime.MinValue || (made != DateTime.MinValue && made >= changed))
                return false;

            // No click, and «όλα μαζί» never made with clicks: as it is.
            if (c.At.Count == 0 && made == DateTime.MinValue)
                return false;

            asked = full != DateTime.MinValue && full >= changed;
            return asked || nowUtc - changed >= quiet;
        }
    }

    /// <summary>
    /// (2.56.0) The clicks of the distances of a recording (the bar above its videos, or the analysis of the technique), kept in the
    /// companion of its log: each click the distance (a start 5 · 10 · 15; a swim 5 · 10 · 15 · 20 · 25 the touch; a turn −5 · +5 · +10 · +15)
    /// and its time on the clock of the sensor. Head: the head at those distances for the speed (the touch: the head 0.7 m short of
    /// the hands at the wall, as the analysis of the swim takes it).
    /// </summary>
    public sealed class SwimSensorClicks
    {
        public const string KindStart = "start";
        public const string KindSwim = "swim";
        public const string KindTurn = "turn";

        /// <summary>The head 0.7 m short of the hands at the touch of 25 m.</summary>
        public const double TouchHead = 24.3;

        [JsonProperty("kind")]
        public string Kind = KindStart;

        [JsonProperty("at")]
        public List<SwimSensorClick> At = new List<SwimSensorClick>();

        /// <summary>When they changed last, when «Πλήρης ανάλυση ▶» was asked, the change «όλα μαζί» was made with (UTC, ISO; "": none).</summary>
        [JsonProperty("changed")]
        public string Changed = "";

        [JsonProperty("full")]
        public string Full = "";

        [JsonProperty("madeFor")]
        public string MadeFor = "";

        /// <summary>(2.56.15) The change of the clicks a PDF missing was last made again for («όλα μαζί» made again once for it).</summary>
        [JsonProperty("pdfFor")]
        public string PdfFor = "";

        /// <summary>"bar" (the bar above the videos) or "analysis" (the analysis of the technique).</summary>
        [JsonProperty("source")]
        public string Source = "";

        /// <summary>The distances of a kind, in their order.</summary>
        public static int[] DistancesOf(string kind)
        {
            switch (kind)
            {
                case KindSwim: return new[] { 5, 10, 15, 20, 25 };
                // (2.56.14) The 0 of a turn: the wall (the moment of the contact), clicked as the others.
                case KindTurn: return new[] { -5, 0, 5, 10, 15 };
                default: return new[] { 5, 10, 15 };
            }
        }

        /// <summary>The click of a distance (null: not clicked).</summary>
        public SwimSensorClick Of(int metres)
        {
            return At.FirstOrDefault(c => c.Metres == metres);
        }

        /// <summary>A click (again: at its new time).</summary>
        public void Set(int metres, double sensor)
        {
            Set(metres, sensor, null);
        }

        /// <summary>A click of the analysis of the technique: the head where it put it (exact) when not at a whole metre.</summary>
        public void Set(int metres, double sensor, double? exact)
        {
            At.RemoveAll(c => c.Metres == metres);
            double? d = exact.HasValue && !double.IsNaN(exact.Value) && Math.Abs(exact.Value - metres) > 1e-6 ? Math.Round(exact.Value, 4) : (double?)null;
            At.Add(new SwimSensorClick { Metres = metres, Sensor = Math.Round(sensor, 4), Exact = d });
            At.Sort((a, b) => a.Metres.CompareTo(b.Metres));
        }

        /// <summary>
        /// The head at its distances on the clock of the sensor, for the speed (none for a turn: its speed comes later). In the order of
        /// the time; the touch as the head 0.7 m short of 25 m.
        /// </summary>
        public List<KeyValuePair<double, double>> Head()
        {
            List<KeyValuePair<double, double>> head = new List<KeyValuePair<double, double>>();
            if (Kind == KindTurn)
                return head;

            foreach (SwimSensorClick c in At)
            {
                if (c.Metres > 0 && !double.IsNaN(c.Sensor))
                    head.Add(new KeyValuePair<double, double>(c.Sensor, c.Exact.HasValue ? c.Exact.Value : (c.Metres >= 25 ? TouchHead : c.Metres)));
            }

            head.Sort((a, b) => a.Key.CompareTo(b.Key));
            return head;
        }

        /// <summary>(2.56.14) The time of a distance clicked on the clock of the sensor (NaN: not clicked).</summary>
        public double TimeAt(int metres)
        {
            SwimSensorClick c = Of(metres);
            return c != null ? c.Sensor : double.NaN;
        }

        /// <summary>The time of the touch on the clock of the sensor (NaN: none).</summary>
        public double Touch
        {
            get
            {
                SwimSensorClick t = Kind == KindTurn ? null : Of(25);
                return t != null ? t.Sensor : double.NaN;
            }
        }

        public static string Now()
        {
            return DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        }

        /// <summary>The same kind and the same clicks (each within a thousandth of a second).</summary>
        public static bool Same(SwimSensorClicks a, SwimSensorClicks b)
        {
            if (a == null || b == null)
                return a == null && b == null;
            if (a.Kind != b.Kind || a.At.Count != b.At.Count)
                return false;

            for (int i = 0; i < a.At.Count; i++)
            {
                SwimSensorClick o = b.Of(a.At[i].Metres);
                if (o == null || Math.Abs(o.Sensor - a.At[i].Sensor) > 1e-3)
                    return false;
            }

            return true;
        }

        public static DateTime Utc(string text)
        {
            DateTime utc;
            return !string.IsNullOrEmpty(text) && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc)
                ? utc : DateTime.MinValue;
        }
    }

    public sealed class SwimSensorClick
    {
        /// <summary>The distance: 5, 10, 15, 20, 25 (the touch); a turn −5, 5, 10, 15.</summary>
        [JsonProperty("m")]
        public int Metres;

        /// <summary>Its time on the clock of the sensor (s).</summary>
        [JsonProperty("s")]
        public double Sensor = double.NaN;

        /// <summary>
        /// The head where the analysis of the technique put it when not at a whole metre (a pool in yards: 15 yd = 13.716 m), else none:
        /// the speed tied to it there.
        /// </summary>
        [JsonProperty("d", NullValueHandling = NullValueHandling.Ignore)]
        public double? Exact;
    }
}
