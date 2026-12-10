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

        /// <summary>
        /// (2.55.6) How much later than the clock of the computer said them the horns are taken (s): as the videos of the recording heard
        /// them («hornLate» of the companion, kept by «όλα μαζί»), else as they were last heard on this computer (its speaker gives the
        /// horn later than its clock says: 0.7 s on 10.12.2026).
        /// </summary>
        public double HornShift;

        private DateTime written;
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

            if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
                return null;

            DateTime stamp = File.GetLastWriteTimeUtc(logPath);
            lock (locker)
            {
                SwimSensorTrack track;
                if (read.TryGetValue(logPath, out track) && track.written == stamp)
                    return track;

                track = Load(logPath);
                if (track != null)
                {
                    track.written = stamp;
                    read[logPath] = track;
                }

                return track;
            }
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
                // (2.55.6) The horns as the videos heard them (HornShift).
                JToken kept = o["hornLate"];
                track.HornShift = kept != null && (kept.Type == JTokenType.Float || kept.Type == JTokenType.Integer) ? (double)kept : SwimSensorAttempts.Settings.HornLate;
                if (double.IsNaN(track.HornShift) || Math.Abs(track.HornShift) > 3)
                    track.HornShift = 0;

                JArray horns = o["hornsUtc"] as JArray;
                if (horns != null)
                {
                    foreach (JToken h in horns)
                    {
                        DateTime utc;
                        if (DateTime.TryParse((string)h, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc))
                        {
                            long micros = (utc.AddTicks((long)Math.Round(track.HornShift * TimeSpan.TicksPerSecond)) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10;
                            double? s = rec.SecondsOfUtc(micros);
                            if (s.HasValue)
                                track.Horns.Add(s.Value);
                        }
                    }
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
            try
            {
                string companion = System.IO.Path.ChangeExtension(logPath, ".json");
                if (double.IsNaN(total) || Math.Abs(total) > 3 || !File.Exists(companion))
                    return;

                SwimSensorAttempts.SetHornLate(total);
                JObject o = Companion(companion);
                JArray horns = o["hornsUtc"] as JArray;
                if (horns == null || horns.Count == 0)
                    return;

                JArray heard = new JArray();
                foreach (JToken h in horns)
                {
                    DateTime utc;
                    if (DateTime.TryParse((string)h, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc))
                        heard.Add(utc.AddTicks((long)Math.Round(total * TimeSpan.TicksPerSecond)).ToString("o", CultureInfo.InvariantCulture));
                }

                if (heard.Count != horns.Count)
                    return;

                o["hornLate"] = Math.Round(total, 4);
                o["hornsHeardUtc"] = heard;
                File.WriteAllText(companion, o.ToString(Formatting.Indented), new UTF8Encoding(false));
                lock (locker)
                    read.Remove(logPath);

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
}
