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
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using static Kinovea.ScreenManager.SwimSensorPaint;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) «Όλα μαζί»: one video of a recording with its cameras lined up (as the video of all the cameras: by their sound, else by
    /// the starts of the cameras) and the motion sensor on them, in the place of the window of its data: the first camera big, the
    /// others under it, the values of the moment over the first (time, distance, speed, roll, hips) and the line of the time under
    /// them; at the right the speed with its band, the roll, the hips, the values and the distances, a line at the moment on each
    /// chart. (2.55.6) The sensor on the time of the videos by the measured starts of the cameras (the earliest of them, less how much the
    /// image of a camera is behind its word), the horn of the start signal heard in the videos where that clock puts it (the attempt
    /// from it); without the measured starts by the horn (its time of day on the sensor, its sound in the videos). The sensor alone gives the speed and the distances (≈: an
    /// estimate) until the distances of the video are marked in the analysis. The drawing goes to ffmpeg image by image (RGBA, 25 a second)
    /// over the videos, written under a temporary name and renamed when whole, beside the video of the first camera; it plays anywhere
    /// and can be sent to the athlete.
    /// </summary>
    public static class SwimTakeTogether
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public const int Width = 1920;
        public const int Height = 1080;

        /// <summary>
        /// The images of the drawing a second at most when the video has none known. (2.56.1) The drawing is made at the images a second
        /// of the video itself (DrawRate): each image its own moment, the graphics of the sensor moving with every image. At 25 a second
        /// they stood still for 3 images of 4 in a video at 100 and looked like images jumped when it was gone through image by image
        /// (11.12.2026).
        /// </summary>
        public const double DrawFps = 25;

        /// <summary>(2.56.1) The images of the drawing a second: those of the video made (DrawFps without them).</summary>
        public static double DrawRate(double fps)
        {
            return fps > 0 && !double.IsNaN(fps) && !double.IsInfinity(fps) ? fps : DrawFps;
        }

        /// <summary>The camera label of the video «all together» in the names of the files.</summary>
        public const string FileLabel = "Όλα μαζί";

        /// <summary>
        /// (2.55.6) How much older than the moment a GoPro says it records its first image is (s): its image goes through its
        /// stabilization before it is written. Measured on 10.12.2026 on a HERO9 at 100 images a second (the sensor lifted from the table
        /// in its picture: 0.255 s; the graphs of «όλα μαζί» were 0.25 s ahead of the picture); a HERO12 says it a little later than a
        /// HERO9 on the same pole (0.05 – 0.2 s in the recordings of 12.11 – 10.12.2026): 0.30.
        /// </summary>
        public const double CameraLatency = 0.255, Hero12Latency = 0.30;

        /// <summary>
        /// (2.55.6) A camera stops at most this long after the command to stop (s; 0.06 – 0.21 s measured): the start a single camera said
        /// later than its length allows was said late (a second late at times: its word lost for a while).
        /// </summary>
        public const double StopLatency = 0.3;

        /// <summary>
        /// (2.55.6) Where the videos hear the horn of the computer, from where its clock puts it (s): a little before, up to 2 s after (the
        /// speaker gives it later than the clock of the computer says: 0.69 s on 10.12.2026).
        /// </summary>
        public const double HornEarly = 0.3, HornLate = 2.0;

        /// <summary>
        /// (2.56.11) «Όλα μαζί» of the attempt only: from this long before its signal to this long after its last click (s); the charts on
        /// its time, not on the whole of the videos (50 s and more, the attempt in a fifth of them: 14.12.2026).
        /// </summary>
        public const double TrimBefore = 1.0, TrimAfter = 1.0;

        /// <summary>Where the video goes: beside the video of the first camera, named as its videos with the camera «Όλα μαζί».</summary>
        public static string OutputPath(SwimTake take)
        {
            SwimCompositeView first = SwimTakeComposite.Views(take).FirstOrDefault();
            if (first == null)
                return null;

            string folder = Path.GetDirectoryName(first.Path);
            string root = SwimGoProTakes.Root.Length > 0 ? SwimGoProTakes.Root : folder;
            string name = Path.GetFileName(SwimGoProTakes.TargetPath(root, take, FileLabel, 1));
            return SwimGoProTakes.FreePath(Path.Combine(folder, name), null);
        }

        /// <summary>
        /// The video of a recording with its cameras and its sensor (its log in the recording; without one, the cameras only). Null when
        /// made, else what went wrong (in the language of the interface). progress: the part done (0 – 1).
        /// </summary>
        public static string Make(string ffmpeg, SwimTake take, string output, Action<double> progress, CancellationToken token)
        {
            List<SwimCompositeView> views = SwimTakeComposite.Views(take);
            if (views.Count == 0)
                return SwimLang.T("δεν είναι στον υπολογιστή κανένα βίντεο της εγγραφής");

            if (string.IsNullOrEmpty(ffmpeg) || !File.Exists(ffmpeg))
                return SwimLang.T("λείπει το ffmpeg του προγράμματος");

            foreach (SwimCompositeView v in views)
            {
                string error;
                if (!SwimTakeComposite.Probe(ffmpeg, v, out error))
                    return v.Camera + ": " + error;
            }

            if (views.Count > 1)
                SwimTakeComposite.LineUp(ffmpeg, views, token, take);

            SwimSensorTrack track = null;
            if (take.Sensor != null && !string.IsNullOrEmpty(take.Sensor.Path) && File.Exists(take.Sensor.Path))
            {
                try { track = SwimSensorTrack.Load(take.Sensor.Path); }
                catch (Exception e) { log.Error("«All together»: the log of the sensor could not be read.", e); }
            }

            string style = track != null && !string.IsNullOrEmpty(track.Style) ? track.Style : (take.Details != null && !string.IsNullOrEmpty(take.Details.Style) ? take.Details.Style : "fs");

            // (2.56.0) The clicks of the distances as they are now: «όλα μαζί» made with them says so (madeFor) when it is made.
            SwimSensorClicks clicks = track != null ? SwimSensorCompanion.ClicksOf(track.Path) : null;
            double late, sensorAtFirst, from, horn;
            bool heard, started;
            // (2.56.11) The horns looked for where the clock of the computer said them (before: where the lateness taken said them, and
            // a wrong one was never found again: 14.12.2026), each with the start of the swimmer after it.
            string made = MakeFrom(ffmpeg, take, views, track != null ? track.Recording : null, track != null ? track.Horns : null, track != null ? track.ClockHorns : null,
                style, output, progress, token, out late, out sensorAtFirst, out from, out horn, out heard, out started);

            // (2.55.6) The horns as the videos heard them, kept with the log: its window, its PDF and the attempts of the day on them too.
            // (2.56.11) Late from the clock of the computer; taken for the next recordings only when the swimmer started right after it.
            if (made == null && track != null && !double.IsNaN(late))
                SwimSensorTrack.KeepLate(track.Path, late, started);

            // (2.56.0) Where each video of the recording is on the clock of the sensor, and its horn: the clicks above its videos on the
            // clock of the sensor (in any Kinovea), the signal at 0 m by itself.
            if (made == null && track != null && !double.IsNaN(sensorAtFirst))
                SwimSensorCompanion.KeepVideos(track.Path, VideosAt0(take, views, output, sensorAtFirst, from), horn, heard, clicks != null ? clicks.Changed : null);

            return made;
        }

        /// <summary>
        /// (2.56.1) Where each video of a recording is on the clock of the sensor and its horn, found as «όλα μαζί» finds them, without
        /// making it, and kept with the log: the bar of the clicks above a video of a recording made before 2.56.0, or of a camera before
        /// «όλα μαζί» is made. False when they could not be found.
        /// </summary>
        public static bool KeepPositions(string ffmpeg, SwimTake take, CancellationToken token)
        {
            try
            {
                if (take == null || take.Sensor == null || string.IsNullOrEmpty(take.Sensor.Path) || !File.Exists(take.Sensor.Path) ||
                    string.IsNullOrEmpty(ffmpeg) || !File.Exists(ffmpeg))
                    return false;

                List<SwimCompositeView> views = SwimTakeComposite.Views(take);
                if (views.Count == 0)
                    return false;

                foreach (SwimCompositeView v in views)
                {
                    string error;
                    if (!SwimTakeComposite.Probe(ffmpeg, v, out error))
                        return false;
                }

                // The window of the videos «Προβολή Swim» does not write the file of the recordings (what the sound said of the starts
                // of the cameras is kept by the window of the cameras): the same offsets either way, for a recording that is not a part.
                if (views.Count > 1)
                {
                    if (Kinovea.Services.LaunchSettingsManager.SwimViewer)
                        SwimTakeComposite.LineUp(ffmpeg, views, token);
                    else
                        SwimTakeComposite.LineUp(ffmpeg, views, token, take);
                }

                SwimSensorTrack track = SwimSensorTrack.Load(take.Sensor.Path);
                if (track == null || track.Recording == null)
                    return false;

                double from, to;
                if (views.Count == 1)
                {
                    from = 0;
                    to = views[0].Duration;
                }
                else if (!SwimTakeComposite.Common(views, out from, out to))
                {
                    return false;
                }

                List<double> known = track.Horns == null ? new List<double>() : track.Horns.Where(h => !double.IsNaN(h)).OrderBy(h => h).ToList();
                List<double> clock = track.ClockHorns == null ? new List<double>() : track.ClockHorns.Where(h => !double.IsNaN(h)).OrderBy(h => h).ToList();
                double sensorHorn = known.Count > 0 ? known[known.Count - 1] : double.NaN;
                string way, camera;
                List<double> heard;
                bool started;
                double sensorAtFirst = SensorAtFirst(ffmpeg, take, views, track.Recording, clock, token, out way, out heard, out camera, out started);
                if (double.IsNaN(sensorAtFirst))
                    return false;

                bool hornHeard = false;
                if (heard != null && heard.Count == clock.Count && clock.Count > 0)
                {
                    sensorHorn = heard[heard.Count - 1];
                    hornHeard = true;
                    SwimSensorTrack.KeepLate(track.Path, heard[heard.Count - 1] - clock[clock.Count - 1], started);
                }

                string together = !string.IsNullOrEmpty(take.Together) && File.Exists(take.Together) ? take.Together : null;
                // (2.56.11) An «όλα μαζί» already placed keeps where it was made from (from 2.56.11 a little before its signal, not the
                // start of the common part of the videos).
                if (together != null && !double.IsNaN(SwimSensorCompanion.VideoAt0(SwimSensorCompanion.Read(track.Path), together)))
                    together = null;
                bool kept = SwimSensorCompanion.KeepVideos(track.Path, VideosAt0(take, views, together, sensorAtFirst, from), sensorHorn, hornHeard, null);
                log.WarnFormat(CultureInfo.InvariantCulture, "«All together»: the videos of the recording {0} put on the clock of the sensor by {1} ({2:0.000} s at 0 of the first view), kept {3}.",
                    take.Id, way.Length > 0 ? way : "nothing", sensorAtFirst, kept);
                return kept;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception e)
            {
                log.Error("The videos of a recording could not be put on the clock of the sensor.", e);
                return false;
            }
        }

        /// <summary>
        /// (2.56.0) The second of the sensor at second 0 of each video of a recording: «όλα μαζί» and the video of all the cameras (both from
        /// second `from` of the first view), each camera (its second Offset at second 0 of the first view).
        /// </summary>
        public static Dictionary<string, double> VideosAt0(SwimTake take, List<SwimCompositeView> views, string output, double sensorAtFirst, double from)
        {
            Dictionary<string, double> at0 = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(output))
                at0[output] = sensorAtFirst + from;
            // (2.56.11) The video of all the cameras from the start of their common part («όλα μαζί» from a little before the signal).
            double common = from, commonFrom, commonTo;
            if (views != null && views.Count == 1)
                common = 0;
            else if (views != null && views.Count > 1 && SwimTakeComposite.Common(views, out commonFrom, out commonTo))
                common = commonFrom;
            if (take != null && !string.IsNullOrEmpty(take.Composite))
                at0[take.Composite] = sensorAtFirst + common;
            foreach (SwimCompositeView v in views)
            {
                if (!string.IsNullOrEmpty(v.Path))
                    at0[v.Path] = sensorAtFirst - v.Offset;
            }

            return at0;
        }

        /// <summary>
        /// The video from views read and lined up (Offset from the first view) and a recording of the sensor (null: none) whose horn is at
        /// `sensorHorn` on its clock (NaN: none).
        /// </summary>
        public static string MakeFrom(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, double sensorHorn, string style,
            string output, Action<double> progress, CancellationToken token)
        {
            return MakeFrom(ffmpeg, take, views, recording, double.IsNaN(sensorHorn) ? new double[0] : new[] { sensorHorn }, style, output, progress, token);
        }

        /// <summary>
        /// The video from views read and lined up (Offset from the first view) and a recording of the sensor (null: none) with the horns of
        /// the start signal of its recording on its clock (null or none: no horn; the attempt from the last one).
        /// </summary>
        public static string MakeFrom(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, IList<double> horns, string style,
            string output, Action<double> progress, CancellationToken token)
        {
            double late;
            return MakeFrom(ffmpeg, take, views, recording, horns, style, output, progress, token, out late);
        }

        /// <summary>
        /// (2.55.6) As above; late: how much later than the clock of the computer said it the videos heard the horn (s; NaN: not heard
        /// where the clock puts it, or the sensor not on the clock of the cameras). The attempt then from the horn heard.
        /// </summary>
        public static string MakeFrom(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, IList<double> horns, string style,
            string output, Action<double> progress, CancellationToken token, out double late)
        {
            double sensorAt, start, horn;
            bool heardHorn;
            return MakeFrom(ffmpeg, take, views, recording, horns, style, output, progress, token, out late, out sensorAt, out start, out horn, out heardHorn);
        }

        /// <summary>
        /// (2.56.0) As above; also the second of the sensor at second 0 of the first view (NaN: no sensor on the cameras), the second of
        /// the first view at second 0 of the video made, the horn on the clock of the sensor (NaN: none) and whether the videos heard it.
        /// </summary>
        public static string MakeFrom(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, IList<double> horns, string style,
            string output, Action<double> progress, CancellationToken token, out double late, out double sensorAtFirstOut, out double fromOut, out double hornOut,
            out bool hornHeard)
        {
            bool started;
            return MakeFrom(ffmpeg, take, views, recording, horns, horns, style, output, progress, token, out late, out sensorAtFirstOut, out fromOut, out hornOut,
                out hornHeard, out started);
        }

        /// <summary>
        /// (2.56.11) As above, the horns looked for where the clock of the computer said them (clockHorns; null: as `horns`), `horns`
        /// taken when the videos did not hear them; late from the clock; started: the swimmer started right after the horn heard.
        /// </summary>
        public static string MakeFrom(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, IList<double> horns,
            IList<double> clockHorns, string style, string output, Action<double> progress, CancellationToken token, out double late, out double sensorAtFirstOut,
            out double fromOut, out double hornOut, out bool hornHeard, out bool started)
        {
            late = double.NaN;
            sensorAtFirstOut = double.NaN;
            fromOut = 0;
            hornOut = double.NaN;
            hornHeard = false;
            started = false;
            List<double> known = horns == null ? new List<double>() : horns.Where(h => !double.IsNaN(h)).OrderBy(h => h).ToList();
            List<double> clock = clockHorns == null ? known : clockHorns.Where(h => !double.IsNaN(h)).OrderBy(h => h).ToList();
            double sensorHorn = known.Count > 0 ? known[known.Count - 1] : double.NaN;
            double from, to;
            if (views.Count == 1)
            {
                from = 0;
                to = views[0].Duration;
            }
            else if (!SwimTakeComposite.Common(views, out from, out to))
            {
                return SwimLang.T("τα βίντεο των καμερών δεν έχουν κοινό κομμάτι (τουλάχιστον 1 s)");
            }

            double length = to - from;
            if (length < 1)
                return SwimLang.T("τα βίντεο των καμερών δεν έχουν κοινό κομμάτι (τουλάχιστον 1 s)");

            fromOut = from;
            if (progress != null)
                progress(0.03);

            // The sensor on the time of the first view.
            double sensorAtFirst = double.NaN;
            string way = "";
            if (recording != null)
            {
                string camera;
                List<double> heard;
                sensorAtFirst = SensorAtFirst(ffmpeg, take, views, recording, clock, token, out way, out heard, out camera, out started);
                if (heard != null && heard.Count == clock.Count && clock.Count > 0)
                {
                    late = heard[heard.Count - 1] - clock[clock.Count - 1];
                    sensorHorn = heard[heard.Count - 1];
                    hornHeard = true;
                }

                sensorAtFirstOut = sensorAtFirst;
                hornOut = sensorHorn;

                log.WarnFormat(CultureInfo.InvariantCulture, "«All together»: the sensor on the cameras by {0} ({1:0.000} s at 0 of the first view{2}){3}.",
                    way.Length > 0 ? way : "nothing", sensorAtFirst, camera.Length > 0 ? ", by the start of a camera less " + CameraLatencyOf(ModelOf(take, camera)).ToString("0.000", CultureInfo.InvariantCulture) + " s" : "",
                    double.IsNaN(late) ? "" : string.Format(CultureInfo.InvariantCulture, ", the horn heard {0:0.000} s after the clock of the computer said it", late));
            }

            // (2.56.11) The attempt only: from TrimBefore before its signal to TrimAfter after its last click (none yet: to the end of the
            // videos, to click its distances on it). The video of all the cameras and each camera keep the whole.
            List<KeyValuePair<double, double>> marks = MarksOf(take);
            if (!double.IsNaN(sensorAtFirst) && !double.IsNaN(sensorHorn))
            {
                double start = sensorHorn - sensorAtFirst - TrimBefore;
                if (start > from && start < to - 2)
                    from = start;
                if (marks != null && marks.Count > 0)
                {
                    double end = marks.Max(mk => mk.Key) - sensorAtFirst + TrimAfter;
                    if (end > from + 2 && end < to)
                        to = end;
                }

                length = to - from;
                fromOut = from;
                log.WarnFormat(CultureInfo.InvariantCulture, "«All together»: {0:0.00} – {1:0.00} s of the first view ({2:0.00} s), from {3:0.00} s before the signal to {4}.",
                    from, to, length, TrimBefore, marks != null && marks.Count > 0 ? "its last click and " + TrimAfter.ToString("0.00", CultureInfo.InvariantCulture) + " s" : "the end (no click)");
            }

            TogetherPage page = new TogetherPage(take, views, from, length);
            if (recording != null)
            {
                // (2.55.7) With the distances of the analysis on the clock of the sensor, when they are kept with the recording.
                if (!double.IsNaN(sensorAtFirst))
                {
                    page.SetSensor(recording, style, sensorHorn, sensorAtFirst, way, marks);

                    // (2.56.8) The other attempts of the athlete that day, of the kind and style, shown in the window of the data: on its
                    // charts under this one, each in its colour.
                    try
                    {
                        string signature;
                        page.SetOthers(SwimSensorDay.OthersFor(take, out signature));
                        if (take != null)
                            SwimSensorDay.MadeWith(take.Id, signature);
                    }
                    catch (Exception e)
                    {
                        log.Error("The other attempts of the athlete could not be put on «όλα μαζί».", e);
                    }
                }
            }

            string folder = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);

            string partial = output + ".part";
            try
            {
                double fps = SwimTakeComposite.OutputFps(views);
                string pipe = "kinovea_swim_together_" + Guid.NewGuid().ToString("N");
                string arguments = Arguments(views, page.Layout, from, length, fps, @"\\.\pipe\" + pipe, partial);
                log.DebugFormat("«All together»: {0} cameras ({1}), the sensor {2}.", views.Count,
                    string.Join(", ", views.Select(v => string.Format(CultureInfo.InvariantCulture, "{0} {1:0.000} s ({2})", v.Camera, v.Offset, v.Way))), page.Way);
                // (2.55.0) With the current ffmpeg (faster, the same arguments); the one of the program again if it fails.
                string used = SwimTakeComposite.CurrentFfmpeg(ffmpeg);
                string timing;
                Stopwatch watch = Stopwatch.StartNew();
                string error = Run(used, arguments, pipe, page, length, DrawRate(fps), partial, progress, token, out timing);
                SwimTakeComposite.LastCurrentError = "";
                if (error != null && used != ffmpeg)
                {
                    log.ErrorFormat("«All together» with the current ffmpeg failed ({0}): again with the ffmpeg of the program.", error);
                    SwimTakeComposite.LastCurrentError = error;
                    TryDelete(partial);
                    used = ffmpeg;
                    pipe = "kinovea_swim_together_" + Guid.NewGuid().ToString("N");
                    arguments = Arguments(views, page.Layout, from, length, fps, @"\\.\pipe\" + pipe, partial);
                    error = Run(used, arguments, pipe, page, length, DrawRate(fps), partial, progress, token, out timing);
                }

                if (error != null)
                {
                    TryDelete(partial);
                    return error;
                }

                if (!File.Exists(partial) || new FileInfo(partial).Length == 0)
                {
                    TryDelete(partial);
                    return SwimLang.T("το ffmpeg δεν έγραψε το βίντεο");
                }

                TryDelete(output);
                File.Move(partial, output);
                log.WarnFormat(CultureInfo.InvariantCulture, "«All together» made in {0:0.0} s ({1:0.00} × its {2:0.0} s) by {3}; {4}.", watch.Elapsed.TotalSeconds,
                    watch.Elapsed.TotalSeconds / Math.Max(0.001, length), length, SwimTakeComposite.VersionOf(used), timing);

                // (2.55.0) The PDF of the attempt beside it (its sensor on the time of the videos); «all together» stands either way.
                if (page.Analysis != null && !double.IsNaN(sensorAtFirst))
                {
                    string report = SwimSensorReport.Make(ffmpeg, take, views, page.Analysis, sensorHorn, sensorAtFirst, output, token);
                    if (report != null)
                        log.ErrorFormat("«All together» made, not its PDF: {0}", report);
                }

                return null;
            }
            catch (OperationCanceledException)
            {
                TryDelete(partial);
                throw;
            }
            finally
            {
                page.Dispose();
            }
        }

        /// <summary>
        /// (2.55.7) The distances of the analysis kept with a recording ({seconds of the sensor, metres of the head}; null: none). (2.56.0) The
        /// clicks kept in the companion of its log first (the bar above its videos, the analysis of the technique); the ones 2.55.7 kept in
        /// the file of the recordings else.
        /// </summary>
        public static List<KeyValuePair<double, double>> MarksOf(SwimTake take)
        {
            if (take == null)
                return null;

            if (take.Sensor != null && !string.IsNullOrEmpty(take.Sensor.Path))
            {
                SwimSensorClicks clicks = SwimSensorCompanion.ClicksOf(take.Sensor.Path);
                if (clicks != null && clicks.Kind != SwimSensorClicks.KindTurn)
                {
                    List<KeyValuePair<double, double>> head = clicks.Head();
                    if (head.Count > 0)
                        return head;
                }
            }

            if (take.SensorMarks == null || take.SensorMarks.Count == 0)
                return null;

            return take.SensorMarks.Where(m => m != null && m.Length >= 2 && !double.IsNaN(m[0]) && !double.IsNaN(m[1]))
                .Select(m => new KeyValuePair<double, double>(m[0], m[1])).OrderBy(m => m.Key).ToList();
        }

        /// <summary>
        /// The time of the sensor at second 0 of the first view: by the horn of the start signal (its time on the sensor and its sound in a
        /// view: the clearest signal of the two tones of the computer's horn), else by the measured start of the first camera (its command,
        /// the time of day of the computer and of the sensor). NaN: neither.
        /// </summary>
        public static double SensorAtFirst(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, double sensorHorn, CancellationToken token, out string way)
        {
            return SensorAtFirst(ffmpeg, take, views, recording, double.IsNaN(sensorHorn) ? new double[0] : new[] { sensorHorn }, token, out way);
        }

        /// <summary>
        /// (2.55.0) As above with all the horns of the recording (a false start, a horn again): each beep a view heard paired with the
        /// horn it is (Pair), not the first beep with the last horn.
        /// </summary>
        public static double SensorAtFirst(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, IList<double> horns, CancellationToken token, out string way)
        {
            List<double> heard;
            string camera;
            return SensorAtFirst(ffmpeg, take, views, recording, horns, token, out way, out heard, out camera);
        }

        /// <summary>
        /// (2.55.6) The time of the sensor at second 0 of the first view by the measured starts of the cameras when they are known
        /// (SensorAtFirstByClock: the earliest camera, less how much its image is behind its word), the horns looked for in the sound of
        /// the views only where that clock puts them, from HornEarly before to HornLate after (the speaker of the computer gives them
        /// later than its clock says; the beep of a camera at its start, far from there, was taken for the horn on 10.12.2026: the sensor
        /// 4.6 s off): `heard`, the horns on the clock of the sensor as the videos heard them (null: not heard there; way "start-horn"
        /// when heard, else "start"). Without the measured starts, by the horn (Pair, way "horn"). camera: the camera of the clock.
        /// </summary>
        public static double SensorAtFirst(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, IList<double> horns, CancellationToken token,
            out string way, out List<double> heard, out string camera)
        {
            bool started;
            return SensorAtFirst(ffmpeg, take, views, recording, horns, token, out way, out heard, out camera, out started);
        }

        /// <summary>
        /// (2.56.11) As above, a beep heard where the clock puts a horn taken when the swimmer started right after it, else when it is
        /// within 0.25 s of the lateness taken on this computer (LateChecked); started: the first.
        /// </summary>
        public static double SensorAtFirst(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, IList<double> horns, CancellationToken token,
            out string way, out List<double> heard, out string camera, out bool started)
        {
            way = "";
            heard = null;
            started = false;
            double byClock = SensorAtFirstByClock(take, views, recording, out camera);
            List<double> known = horns == null ? new List<double>() : horns.Where(h => !double.IsNaN(h)).OrderBy(h => h).ToList();
            if (known.Count > 0)
            {
                foreach (SwimCompositeView v in views.Where(x => x.Sound))
                {
                    token.ThrowIfCancellationRequested();
                    string error;
                    float[] samples = SwimStartSound.Read(ffmpeg, v.Path, 0, Math.Min(v.Duration, 120), token, out error);
                    List<SwimBeep> found = samples == null ? new List<SwimBeep>() : SwimStartSound.Find(samples)
                        .Where(b => !b.Single && Math.Abs(b.Low - SwimStartSignal.LowTone) < 40 && Math.Abs(b.High - SwimStartSignal.HighTone) < 40)
                        .OrderBy(b => b.Onset)
                        .ToList();
                    List<double> beeps = found.Select(b => b.Onset - v.Offset).ToList();
                    if (!double.IsNaN(byClock))
                    {
                        double late = LateChecked(beeps, found.Select(b => b.Score).ToList(), known, byClock, recording, out started);
                        if (double.IsNaN(late))
                            continue;

                        heard = known.Select(h => h + late).ToList();
                        way = "start-horn";
                        return byClock;
                    }

                    double paired = Pair(beeps, known, byClock);
                    if (double.IsNaN(paired))
                        continue;

                    way = "horn";
                    return paired;
                }
            }

            if (!double.IsNaN(byClock))
            {
                way = "start";
                return byClock;
            }

            return double.NaN;
        }

        /// <summary>
        /// (2.55.6) The time of the sensor at second 0 of the first view by the measured starts of the cameras: the first camera, and each
        /// other lined up with it by their motion or their sound, puts it at its measured start less how much its image is behind the
        /// moment it says it records (CameraLatencyOf), plus its offset. A camera says its start late at times (by a second, 10.12.2026:
        /// its word lost for a while), never early: the earliest of them; a single camera no later than its end allows (StopLatency
        /// after the command to stop). NaN: no measured start. camera: the camera taken ("" when none).
        /// </summary>
        public static double SensorAtFirstByClock(SwimTake take, List<SwimCompositeView> views, SwimImuRecording recording, out string camera)
        {
            camera = "";
            double best = double.NaN;
            if (take == null || views == null || views.Count == 0 || recording == null)
                return best;

            bool firstLinedUp = Measured(views[0]);
            List<SwimCompositeView> usable = new List<SwimCompositeView>();
            for (int i = 0; i < views.Count; i++)
            {
                SwimCompositeView v = views[i];
                if (!double.IsNaN(v.StartOffset) && (i == 0 || (firstLinedUp && Measured(v))))
                    usable.Add(v);
            }

            foreach (SwimCompositeView v in usable)
            {
                double start = v.StartOffset;
                if (usable.Count == 1 && !take.IsPart && take.Stop > take.Start && v.Duration > 1)
                {
                    double latest = (take.Stop - take.Start).TotalSeconds + StopLatency - v.Duration;
                    if (latest > 0 && latest < start)
                        start = latest;
                }

                DateTime utc = take.Start.AddSeconds(start - CameraLatencyOf(ModelOf(take, v.Camera))).ToUniversalTime();
                long micros = (utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10;
                double? s = recording.SecondsOfUtc(micros);
                if (!s.HasValue)
                    continue;

                double at = s.Value + v.Offset;
                if (double.IsNaN(best) || at < best)
                {
                    best = at;
                    camera = v.Camera;
                }
            }

            return best;
        }

        /// <summary>(2.55.6) A view whose place among the others its picture or its sound gave (not the clocks).</summary>
        private static bool Measured(SwimCompositeView v)
        {
            return v.Way == "first" || v.Way == "motion" || v.Way == "sound";
        }

        /// <summary>(2.55.6) The model of a camera of the recording ("" when unknown).</summary>
        private static string ModelOf(SwimTake take, string camera)
        {
            SwimTakeCamera c = take != null ? take.Cameras.FirstOrDefault(x => x.Alias == camera) : null;
            return c != null ? c.Model ?? "" : "";
        }

        /// <summary>(2.55.6) How much older than its word «I record» the first image of a camera of this model is (s).</summary>
        public static double CameraLatencyOf(string model)
        {
            return !string.IsNullOrEmpty(model) && model.IndexOf("HERO12", StringComparison.OrdinalIgnoreCase) >= 0 ? Hero12Latency : CameraLatency;
        }

        /// <summary>
        /// (2.55.6) How much later than the clock of the computer said them the videos heard its horns (s): from the last horn back, the
        /// clearest beep heard (scores) from HornEarly before to HornLate after where the clock puts that horn (byClock: the sensor at
        /// second 0 of the first view; beeps on the time of the first view). NaN: none heard there.
        /// </summary>
        public static double Late(IList<double> beeps, IList<double> scores, IList<double> horns, double byClock)
        {
            if (beeps == null || horns == null || double.IsNaN(byClock))
                return double.NaN;

            for (int i = horns.Count - 1; i >= 0; i--)
            {
                double expected = horns[i] - byClock;
                int best = -1;
                for (int j = 0; j < beeps.Count; j++)
                {
                    double d = beeps[j] - expected;
                    if (d < -HornEarly || d > HornLate)
                        continue;

                    double score = scores != null && j < scores.Count ? scores[j] : 0;
                    double bestScore = best >= 0 && scores != null && best < scores.Count ? scores[best] : 0;
                    if (best < 0 || score > bestScore)
                        best = j;
                }

                if (best >= 0)
                    return beeps[best] - expected;
            }

            return double.NaN;
        }

        /// <summary>
        /// (2.56.11) As Late, each beep heard where the clock puts a horn taken when the swimmer started right after it (StartFollows),
        /// the clearest of those; else the clearest within 0.25 s of the lateness taken on this computer (a horn without a start after
        /// it, a start from the water); from the last horn back. On 14.12.2026 a beep 2.93 s after the clock, in a recording without a
        /// start, was taken for its horn and then for the lateness of the next ones. started: the start followed (only such a lateness
        /// is learned). NaN: none.
        /// </summary>
        public static double LateChecked(IList<double> beeps, IList<double> scores, IList<double> horns, double byClock, SwimImuRecording recording, out bool started)
        {
            started = false;
            if (beeps == null || horns == null || double.IsNaN(byClock))
                return double.NaN;

            double taken = SwimSensorAttempts.Settings.HornLateNow;
            for (int i = horns.Count - 1; i >= 0; i--)
            {
                double expected = horns[i] - byClock;
                int best = -1, near = -1;
                for (int j = 0; j < beeps.Count; j++)
                {
                    double d = beeps[j] - expected;
                    if (d < -HornEarly || d > HornLate)
                        continue;

                    double score = scores != null && j < scores.Count ? scores[j] : 0;
                    if (StartFollows(recording, horns[i] + d))
                    {
                        if (best < 0 || score > ScoreOf(scores, best))
                            best = j;
                    }
                    else if (Math.Abs(d - taken) <= 0.25 && (near < 0 || score > ScoreOf(scores, near)))
                    {
                        near = j;
                    }
                }

                if (best >= 0)
                {
                    started = true;
                    return beeps[best] - expected;
                }

                if (near >= 0)
                    return beeps[near] - expected;
            }

            return double.NaN;
        }

        private static double ScoreOf(IList<double> scores, int j)
        {
            return scores != null && j < scores.Count ? scores[j] : 0;
        }

        /// <summary>
        /// (2.56.11) The swimmer started right after a horn heard at `at` (sensor seconds): still before it (the gyroscope under 40 °/s
        /// in 9 samples of 10 from 1 s to 0.1 s before) and turning over 80 °/s (over 0.05 s) from 0.15 s to 1.6 s after. The starts of
        /// 14.12.2026 turned at 445 – 585 °/s, a recording without a start at 27 °/s at most. False without the samples.
        /// </summary>
        public static bool StartFollows(SwimImuRecording rec, double at)
        {
            if (rec == null || double.IsNaN(at) || rec.Count < 50 || rec.Gyro.Length < 3 * rec.Count)
                return false;

            int n = rec.Count;
            double[] norm = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = rec.Gyro[3 * i], y = rec.Gyro[3 * i + 1], z = rec.Gyro[3 * i + 2];
                norm[i] = Math.Sqrt(x * x + y * y + z * z);
            }

            double rate = rec.Rate > 0 ? rec.Rate : 100;
            int w = Math.Max(1, (int)(0.025 * rate));
            List<double> before = new List<double>();
            double strongest = 0;
            for (int i = 0; i < n; i++)
            {
                double t = rec.Time[i];
                if (t < at - 1.0)
                    continue;
                if (t > at + 1.6)
                    break;

                if (t < at - 0.1)
                {
                    before.Add(norm[i]);
                }
                else if (t >= at + 0.15)
                {
                    double sum = 0;
                    int count = 0;
                    for (int k = Math.Max(0, i - w); k <= Math.Min(n - 1, i + w); k++)
                    {
                        sum += norm[k];
                        count++;
                    }

                    strongest = Math.Max(strongest, sum / count);
                }
            }

            if (before.Count < 10)
                return false;

            before.Sort();
            return before[(int)(0.9 * (before.Count - 1))] < 40 && strongest > 80;
        }

        /// <summary>
        /// (2.55.0) The time of the sensor at second 0 of the first view from the beeps of the horn heard in a view (on the time of the
        /// first view) and the horns on the sensor: the offset that pairs the most beeps with horns (the spacing of the horns is the one of
        /// their beeps); among equals, the nearest to the measured start of the cameras (byClock; NaN: unknown), else the last beep with
        /// the last horn. NaN: no beep or no horn.
        /// </summary>
        public static double Pair(IList<double> beeps, IList<double> horns, double byClock)
        {
            const double tolerance = 0.1;
            double best = double.NaN;
            int bestCount = 0;
            double bestDistance = double.MaxValue;
            if (beeps == null || horns == null)
                return best;

            for (int j = 0; j < beeps.Count; j++)
            {
                for (int i = 0; i < horns.Count; i++)
                {
                    double d = horns[i] - beeps[j];
                    int count = beeps.Count(b => horns.Any(h => Math.Abs(h - b - d) < tolerance));
                    double distance = double.IsNaN(byClock) ? 0 : Math.Abs(d - byClock);
                    bool better = count > bestCount || (count == bestCount && (double.IsNaN(byClock) || distance < bestDistance));
                    if (!better)
                        continue;

                    best = d;
                    bestCount = count;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>
        /// The arguments of ffmpeg: each video from its image nearest to the start of the common part (as the video of all the cameras),
        /// in its place, the drawing of each moment over all (from `drawing`, a named pipe: RGBA, as many images a second as the video).
        /// </summary>
        public static string Arguments(List<SwimCompositeView> views, TogetherLayout layout, double from, double length, double fps, string drawing, string output)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            StringBuilder a = new StringBuilder("-hide_banner -nostdin -nostats -loglevel error -y ");
            foreach (SwimCompositeView v in views)
            {
                double wanted = Math.Max(0, from + v.Offset);
                double seek = wanted - 0.5 / v.Fps;
                a.AppendFormat(ci, "-seek_timestamp 1 -ss {0:0.0000} -t {1:0.000} -i \"{2}\" ", seek, length + 1 / v.Fps, v.Path);
            }

            // (2.55.0) BGRA with straight alpha, as a bitmap of .NET keeps its pixels (sent as they are, no swap of their bytes). Without
            // -thread_queue_size: the current ffmpeg refuses it on this input («Error parsing options for input file … Invalid argument»,
            // then «όλα μαζί» was made again by the ffmpeg of the program), and 8 images ahead were already the default of the old one.
            a.AppendFormat(ci, "-f rawvideo -pix_fmt bgra -s {0}x{1} -framerate {2:0.###} -i \"{3}\" ", Width, Height, DrawRate(fps), drawing);

            StringBuilder f = new StringBuilder();
            f.AppendFormat(ci, "color=c=0x030E17:s={0}x{1}:r={2:0.###}:d={3:0.000}[bg];", Width, Height, fps, length);
            for (int i = 0; i < views.Count; i++)
            {
                Rectangle r = layout.Cameras[i];
                f.AppendFormat(ci, "[{0}:v]setpts=PTS-STARTPTS,scale={1}:{2}:force_original_aspect_ratio=decrease,pad={1}:{2}:(ow-iw)/2:(oh-ih)/2,setsar=1[c{0}];",
                    i, r.Width, r.Height);
            }

            string last = "bg";
            for (int i = 0; i < views.Count; i++)
            {
                Rectangle r = layout.Cameras[i];
                f.AppendFormat(ci, "[{0}][c{1}]overlay={2}:{3}:shortest=1[o{1}];", last, i, r.X, r.Y);
                last = "o" + i.ToString(ci);
            }

            // (The ffmpeg of the program is an old one: the overlay with its default format, its last image kept at the end.)
            f.AppendFormat(ci, "[{0}:v]setpts=PTS-STARTPTS,format=bgra[draw];[{1}][draw]overlay=0:0[out]", views.Count, last);
            a.Append("-filter_complex \"" + f + "\" -map \"[out]\" ");

            int sound = views.FindIndex(v => v.Sound);
            if (sound >= 0)
                a.AppendFormat(ci, "-map {0}:a:0 -c:a aac -strict -2 -b:a 128k -ac 2 ", sound);

            // (2.55.6) Without the details of the files of the cameras (their place: a HERO9 writes where it was).
            a.Append("-map_metadata -1 ");
            a.AppendFormat(ci, "-t {0:0.000} -c:v libx264 -preset veryfast -crf 20 -pix_fmt yuv420p -r {1:0.###} -g {2} ", length, fps, Math.Max(1, (int)Math.Round(fps)));
            a.Append("-movflags +faststart -f mp4 \"" + output + "\"");
            return a.ToString();
        }

        /// <summary>
        /// ffmpeg with the drawing of each moment through a pipe of its own, named `pipe` (not its standard input: the one of a process of
        /// .NET may start with bytes of its text encoding, which shift every pixel of the drawing and turn its colors); null when it went,
        /// else its last error lines.
        /// </summary>
        private static string Run(string ffmpeg, string arguments, string pipe, TogetherPage page, double length, double drawFps, string partial, Action<double> progress,
            CancellationToken token, out string timing)
        {
            timing = "";
            ProcessStartInfo info = new ProcessStartInfo(ffmpeg, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            };

            StringBuilder errors = new StringBuilder();
            int frames = Math.Max(1, (int)Math.Ceiling(length * drawFps));
            using (NamedPipeServerStream server = new NamedPipeServerStream(pipe, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 1 << 20))
            using (Process p = new Process { StartInfo = info })
            {
                p.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data == null)
                        return;

                    lock (errors)
                        errors.AppendLine(e.Data);
                };

                p.Start();
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; }
                catch (Exception) { }

                p.BeginErrorReadLine();

                // ffmpeg opens the drawing after the videos.
                if (!Connect(server, p, token))
                {
                    if (!p.HasExited)
                    {
                        try { p.Kill(); } catch (Exception) { }
                        p.WaitForExit(5000);
                    }

                    token.ThrowIfCancellationRequested();
                    return Failed(p, errors, SwimLang.T("το ffmpeg δεν άνοιξε το σχέδιο"));
                }

                // (2.55.0) Each image drawn straight into the buffer sent (a bitmap over it, BGRA as ffmpeg reads it): what does not move
                // copied as bytes, the moment drawn on them; no copy out of a bitmap nor swap of bytes (the same pixels as before).
                byte[] buffer = new byte[Width * Height * 4];
                bool broken = false;
                int sent = 0;
                Stopwatch drawing = new Stopwatch(), waiting = new Stopwatch();
                GCHandle pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                try
                {
                    using (Bitmap over = new Bitmap(Width, Height, Width * 4, PixelFormat.Format32bppArgb, pinned.AddrOfPinnedObject()))
                    {
                        for (int k = 0; k < frames; k++)
                        {
                            if (token.IsCancellationRequested)
                                break;

                            drawing.Start();
                            page.DrawOn(over, buffer, k / drawFps);
                            drawing.Stop();

                            try
                            {
                                waiting.Start();
                                server.Write(buffer, 0, buffer.Length);
                                waiting.Stop();
                                sent++;
                            }
                            catch (IOException)
                            {
                                waiting.Stop();
                                broken = true;
                                break;
                            }

                            if (progress != null && k % 10 == 0)
                                progress(Math.Max(0.05, Math.Min(0.98, 0.05 + 0.93 * k / frames)));
                        }
                    }

                    // All of it read before the end of the pipe (its last images not lost).
                    if (!broken && !token.IsCancellationRequested)
                    {
                        try { server.WaitForPipeDrain(); }
                        catch (IOException) { broken = true; }
                    }
                }
                finally
                {
                    pinned.Free();
                    try { server.Dispose(); }
                    catch (IOException) { }
                }

                timing = string.Format(CultureInfo.InvariantCulture, "{0} images of the drawing in {1:0.0} s, {2:0.0} s waiting for ffmpeg", sent,
                    drawing.Elapsed.TotalSeconds, waiting.Elapsed.TotalSeconds);

                while (!p.WaitForExit(200))
                {
                    if (token.IsCancellationRequested)
                    {
                        try { p.Kill(); } catch (Exception) { }
                        p.WaitForExit(5000);
                        token.ThrowIfCancellationRequested();
                    }
                }

                p.WaitForExit();
                token.ThrowIfCancellationRequested();
                if (p.ExitCode == 0)
                {
                    // (ffmpeg may end at the end of the common part before the last images of the drawing.)
                    if (broken)
                        log.Debug("«All together»: ffmpeg ended before the last images of the drawing.");

                    return null;
                }

                return Failed(p, errors, null);
            }
        }

        /// <summary>The pipe of the drawing opened by ffmpeg; false when ffmpeg ended first, the making was stopped or a minute went by.</summary>
        private static bool Connect(NamedPipeServerStream server, Process p, CancellationToken token)
        {
            IAsyncResult connecting = server.BeginWaitForConnection(null, null);
            DateTime limit = DateTime.UtcNow.AddMinutes(1);
            while (!connecting.AsyncWaitHandle.WaitOne(200))
            {
                if (p.HasExited || token.IsCancellationRequested || DateTime.UtcNow > limit)
                    return false;
            }

            try
            {
                server.EndWaitForConnection(connecting);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }

        /// <summary>What went wrong with ffmpeg: its last error lines (else `fallback`, else its exit code).</summary>
        private static string Failed(Process p, StringBuilder errors, string fallback)
        {
            string text;
            lock (errors)
                text = errors.ToString();

            int code = p.HasExited ? p.ExitCode : -1;
            string[] lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            log.ErrorFormat("ffmpeg failed for «all together» ({0}): {1}", code, text);
            if (lines.Length > 0)
                return "ffmpeg: " + string.Join(" ", lines.Skip(Math.Max(0, lines.Length - 2)));

            return fallback ?? "ffmpeg: " + code.ToString(CultureInfo.InvariantCulture);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception) { }
        }
    }

    /// <summary>
    /// (2.55.0) «All together» made by itself when all the videos of a recording came down after its stop (SwimTakeAutoVideos.Ready),
    /// one recording at a time, then said (Made) so that the screens open it.
    /// </summary>
    public static class SwimTogetherAuto
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly object locker = new object();
        private static readonly Queue<string> queue = new Queue<string>();
        private static readonly Dictionary<string, double> making = new Dictionary<string, double>();

        /// <summary>(2.56.4) The recording whose «όλα μαζί» the worker is making now (null: none).</summary>
        private static string begunId;
        private static readonly Dictionary<string, string> problems = new Dictionary<string, string>();
        private static bool working;
        private static bool installed;

        // (2.55.4) Recordings whose videos came down before the log of their sensor: made once it is down (or failed, or after
        // SensorWait), so that the sensor is in it. When each began to wait.
        private static readonly Dictionary<string, DateTime> waitingSensor = new Dictionary<string, DateTime>();
        private static readonly TimeSpan SensorWait = TimeSpan.FromMinutes(6);

        // (2.55.6) Recordings whose «all together» is made again, over the one made before.
        private static readonly HashSet<string> again = new HashSet<string>();
        private static Timer sensorTimer;

        // (2.55.7) Made again for the clicks of the analysis: not opened by itself when made (the analysis goes on in Kinovea). Made
        // again over a video open now (in Kinovea: it cannot be written over): once it is closed, looked at every 15 s.
        private static readonly HashSet<string> quiet = new HashSet<string>();
        private static readonly HashSet<string> waitingFree = new HashSet<string>();
        private static Timer freeTimer;

        // (2.56.0) Asked («Πλήρης ανάλυση ▶» of the bar above the videos): made at once, beside the video when it is open (in the window
        // of the videos), then shown there in its place; the one it replaces and its PDF go once nothing has them open.
        private static readonly HashSet<string> asked = new HashSet<string>();
        private static readonly List<KeyValuePair<string, DateTime>> superseded = new List<KeyValuePair<string, DateTime>>();

        // (2.56.0) The clicks of the distances (in the companions of the logs) looked at every 2 s by the window of the cameras: the
        // recordings of the last seven days with a log, each change once.
        private static Timer clicksTimer;
        private static int checkingClicks;
        private static List<KeyValuePair<string, string>> recentLogs;
        private static DateTime recentAt = DateTime.MinValue;
        private static readonly Dictionary<string, string> triggered = new Dictionary<string, string>();
        private static readonly Dictionary<string, KeyValuePair<DateTime, SwimSensorClicks>> clicksRead = new Dictionary<string, KeyValuePair<DateTime, SwimSensorClicks>>(StringComparer.OrdinalIgnoreCase);

        // (2.56.15) The recordings (and changes of their clicks) looked at for a PDF missing in this session.
        private static readonly HashSet<string> pdfLooked = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>(2.56.0) The analysis of the technique rests this long before «όλα μαζί» is made again quietly for its clicks.</summary>
        public static readonly TimeSpan ClicksQuiet = TimeSpan.FromSeconds(8);

        /// <summary>Where the making is changed (any thread).</summary>
        public static event Action Changed;

        /// <summary>«All together» of a recording is made (its id, its path; any thread).</summary>
        public static event Action<string, string> Made;

        /// <summary>Made by itself after the downloads of the videos (once).</summary>
        public static void Install()
        {
            lock (locker)
            {
                if (installed)
                    return;

                installed = true;
            }

            // (2.55.4) After the log of the sensor of the recording when it has one (the videos come down first, then the log).
            SwimTakeAutoVideos.Ready += VideosReady;
            SwimGoProTakes.Changed += (s, e) => CheckSensors();

            // (2.56.3) A log of the sensor that came after «όλα μαζί» was made without it: made again with it.
            SwimSensorAttempts.Saved += SensorSaved;

            // (2.56.0) The clicks of the distances, from the bar above the videos in any Kinovea: the window of the cameras makes «όλα
            // μαζί» again for them, not the window of the videos «Προβολή Swim» (another Kinovea with the same recordings).
            if (Kinovea.Services.LaunchSettingsManager.SwimViewer)
                return;

            lock (locker)
            {
                if (clicksTimer == null)
                    clicksTimer = new Timer(_ => CheckClicks(), null, 3000, 2000);
            }
        }

        /// <summary>
        /// (2.56.0) The clicks of the recordings of the last seven days: «όλα μαζί» made again for a change of them, at once when asked
        /// («Πλήρης ανάλυση ▶»: shown when made), quietly once they rest (the analysis of the technique); the files it replaced let go.
        /// </summary>
        public static void CheckClicks()
        {
            if (Interlocked.Exchange(ref checkingClicks, 1) == 1)
                return;

            try
            {
                CleanSuperseded();
                if (recentLogs == null || DateTime.UtcNow - recentAt > TimeSpan.FromSeconds(30))
                {
                    DateTime since = DateTime.Now.AddDays(-7);
                    recentLogs = SwimGoProTakes.Takes
                        .Where(t => t.Sensor != null && !string.IsNullOrEmpty(t.Sensor.Path) && t.Start >= since)
                        .Select(t => new KeyValuePair<string, string>(t.Id, t.Sensor.Path)).ToList();
                    recentAt = DateTime.UtcNow;
                }

                foreach (KeyValuePair<string, string> r in recentLogs)
                {
                    // Read again only when its companion changed (the time of its writing).
                    string companion = SwimSensorCompanion.PathOf(r.Value);
                    if (!File.Exists(companion))
                        continue;

                    DateTime stamp = File.GetLastWriteTimeUtc(companion);
                    SwimSensorClicks c;
                    KeyValuePair<DateTime, SwimSensorClicks> known;
                    if (clicksRead.TryGetValue(r.Value, out known) && known.Key == stamp)
                    {
                        c = known.Value;
                    }
                    else
                    {
                        c = SwimSensorCompanion.ClicksOf(r.Value);
                        clicksRead[r.Value] = new KeyValuePair<DateTime, SwimSensorClicks>(stamp, c);
                    }

                    bool wantedAsked;
                    if (!SwimSensorCompanion.RemakeWanted(c, DateTime.UtcNow, ClicksQuiet, out wantedAsked))
                    {
                        // (2.56.15) Made with its clicks but without its PDF (a start of 15 m: none before 2.56.15, 14.12.2026): made
                        // again once for it, quietly.
                        if (PdfMissing(r.Key, r.Value, c))
                        {
                            log.WarnFormat("«All together» of the recording {0} again for its PDF.", r.Key);
                            Again(r.Key, true, false);
                        }

                        continue;
                    }

                    // Each change of the clicks once (and again when asked after a quiet one).
                    string key = c.Changed + (wantedAsked ? "|asked" : "");
                    lock (locker)
                    {
                        string done;
                        if (triggered.TryGetValue(r.Key, out done) && done == key)
                            continue;
                        triggered[r.Key] = key;
                    }

                    log.WarnFormat("«All together» of the recording {0} again for its clicks{1}.", r.Key, wantedAsked ? " (asked)" : "");
                    Again(r.Key, !wantedAsked, wantedAsked);
                }
            }
            catch (Exception e)
            {
                log.Error("The clicks of the recordings could not be looked at.", e);
            }
            finally
            {
                Interlocked.Exchange(ref checkingClicks, 0);
            }
        }

        /// <summary>
        /// (2.56.15) A recording with clicks of distances whose «όλα μαζί» was made with them, without its PDF and not made again for it
        /// with these clicks yet (kept with its log, «pdfFor»: once, a restart of Kinovea included). Each recording and change of its clicks
        /// looked at once in a session.
        /// </summary>
        private static bool PdfMissing(string takeId, string logPath, SwimSensorClicks c)
        {
            if (c == null || c.Kind == SwimSensorClicks.KindTurn || c.At.Count == 0 || string.IsNullOrEmpty(c.MadeFor) || string.IsNullOrEmpty(c.Changed) ||
                string.Equals(c.PdfFor, c.Changed, StringComparison.Ordinal))
                return false;

            string key = takeId + "|" + c.Changed;
            lock (locker)
            {
                if (!pdfLooked.Add(key))
                    return false;
            }

            SwimTake take = SwimGoProTakes.Find(takeId);
            if (take == null || string.IsNullOrEmpty(take.Together) || !File.Exists(take.Together) || File.Exists(SwimSensorReport.OutputPath(take.Together)))
                return false;

            string changed = c.Changed;
            return SwimSensorCompanion.Change(logPath, o =>
            {
                Newtonsoft.Json.Linq.JObject clicks = o["clicks"] as Newtonsoft.Json.Linq.JObject;
                if (clicks == null)
                    return false;

                clicks["pdfFor"] = changed;
                return true;
            });
        }

        /// <summary>(2.56.0) The videos replaced by the ones made for the clicks, and their PDF, deleted once nothing has them open (10 min at most).</summary>
        private static void CleanSuperseded()
        {
            List<KeyValuePair<string, DateTime>> list;
            lock (locker)
                list = superseded.ToList();

            foreach (KeyValuePair<string, DateTime> s in list)
            {
                // (2.56.2) A video with an analysis of its own beside it (its .swim.json, its .swim folder) stays, with its PDF: what was
                // analysed on it is not left without its video.
                if (SwimAnalysisManager.HasAnalysis(s.Key))
                {
                    log.WarnFormat("«All together» replaced for the clicks kept: it has an analysis of its own.");
                    lock (locker)
                        superseded.Remove(s);
                    continue;
                }

                string pdf = SwimSensorReport.OutputPath(s.Key);
                bool gone = true;
                foreach (string path in new[] { s.Key, pdf })
                {
                    if (string.IsNullOrEmpty(path) || !File.Exists(path))
                        continue;
                    if (Open(path))
                    {
                        gone = false;
                        continue;
                    }

                    try
                    {
                        File.Delete(path);
                    }
                    catch (Exception)
                    {
                        gone = false;
                    }
                }

                if (gone || DateTime.UtcNow - s.Value > TimeSpan.FromMinutes(10))
                {
                    lock (locker)
                        superseded.Remove(s);
                }
            }
        }

        /// <summary>
        /// (2.55.4) All the videos of a recording came down: «all together» now. (2.56.4) At once, without waiting for the log of its sensor
        /// (it waited while the athlete was still in the water, 11.12.2026): the athlete sees the videos right away; the log, when it comes
        /// (the athlete out of the water, near the computer), makes it again with the sensor and shows it (SensorSaved).
        /// </summary>
        public static void VideosReady(string takeId)
        {
            if (SensorComing(takeId))
                log.WarnFormat("«All together» of the recording {0} made at once: made again with the log of its motion sensor when it comes.", takeId);
            Enqueue(takeId);
        }

        /// <summary>
        /// (2.56.3) «Όλα μαζί» of a recording made again for the log of its sensor that came later: made already without it (before the log
        /// was written), the log there now. (2.56.4) Known by their times: «όλα μαζί» made before the log was saved.
        /// </summary>
        public static bool RemakeForLateLog(SwimTake take)
        {
            try
            {
                return take != null && take.Sensor != null && !string.IsNullOrEmpty(take.Sensor.Path) && File.Exists(take.Sensor.Path) &&
                    !string.IsNullOrEmpty(take.Together) && File.Exists(take.Together) &&
                    File.GetLastWriteTimeUtc(take.Together) < File.GetLastWriteTimeUtc(take.Sensor.Path);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// (2.56.7) Where «όλα μαζί» of a recording is made: a free name by its videos; a remake beside the one there, never over it
        /// (`before`: the one it replaces, null when there is none).
        /// </summary>
        public static string RemakeOutput(SwimTake take, bool remake, out string before)
        {
            before = remake && take != null && !string.IsNullOrEmpty(take.Together) && File.Exists(take.Together) ? take.Together : null;
            string output = take != null ? SwimTakeTogether.OutputPath(take) : null;
            if (output != null && before != null && string.Equals(Path.GetFullPath(output), Path.GetFullPath(before), StringComparison.OrdinalIgnoreCase))
                output = SwimGoProTakes.FreePath(before, null);
            return output;
        }

        /// <summary>(2.56.4) The most recent recording (the last one started): its «όλα μαζί» made again for its sensor is shown.</summary>
        private static bool Latest(SwimTake take)
        {
            if (take == null)
                return false;

            SwimTake last = null;
            foreach (SwimTake t in SwimGoProTakes.Takes)
            {
                if (last == null || t.Start >= last.Start)
                    last = t;
            }

            return last != null && last.Id == take.Id;
        }

        /// <summary>(2.56.3) A log of the sensor saved (on the thread of the sensor): «όλα μαζί» made again quietly when it was made without it.</summary>
        private static void SensorSaved(string takeId, string path)
        {
            try
            {
                SwimTake take = SwimGoProTakes.Find(takeId);
                bool begun, inLine;
                lock (locker)
                {
                    begun = begunId == takeId;
                    inLine = queue.Contains(takeId);
                }

                // In line and not begun: made with the log. Being made now without it (begun before the log came): made again after it.
                if (inLine)
                    return;
                if (!begun && !RemakeForLateLog(take))
                    return;

                // (2.56.4) The most recent recording: shown (the athlete out of the water, the clicks of the distances next); an older
                // one quietly (the window shows a newer recording).
                bool latest = Latest(take);
                log.WarnFormat("«All together» of the recording {0} made again with the log of its sensor, which came later{1}.", takeId, latest ? ": shown" : "");
                Again(takeId, !latest, latest);
            }
            catch (Exception e)
            {
                log.Error("«All together» could not be made again for the log of its sensor.", e);
            }
        }

        /// <summary>(2.55.4) The recordings waiting for their sensor: in line once its log is down, failed, or waited for long enough.</summary>
        private static void CheckSensors()
        {
            List<KeyValuePair<string, DateTime>> waiting;
            lock (locker)
            {
                if (waitingSensor.Count == 0)
                    return;

                waiting = waitingSensor.ToList();
            }

            List<string> ready = waiting.Where(w => !SensorComing(w.Key) || DateTime.UtcNow - w.Value >= SensorWait).Select(w => w.Key).ToList();
            if (ready.Count == 0)
                return;

            lock (locker)
            {
                foreach (string id in ready)
                    waitingSensor.Remove(id);

                if (waitingSensor.Count == 0 && sensorTimer != null)
                {
                    sensorTimer.Dispose();
                    sensorTimer = null;
                }
            }

            foreach (string id in ready)
                Enqueue(id);
        }

        /// <summary>(2.55.4) The recording has a sensor whose log is still to come (its stop or its download not done, not failed).</summary>
        private static bool SensorComing(string takeId)
        {
            SwimTake take = SwimGoProTakes.Find(takeId);
            SwimTakeSensor sensor = take != null ? take.Sensor : null;
            if (sensor == null)
                return false;

            return string.IsNullOrEmpty(sensor.Path) && string.IsNullOrEmpty(sensor.Problem) && sensor.Tries == 0;
        }

        /// <summary>(2.55.4) «All together» of the recording waits for the log of its sensor.</summary>
        public static bool WaitsForSensor(string takeId)
        {
            lock (locker)
                return takeId != null && waitingSensor.ContainsKey(takeId);
        }

        /// <summary>How far the video of a recording is made (0 – 1), -1 when it is not being made.</summary>
        public static double ProgressOf(string takeId)
        {
            lock (locker)
            {
                double p;
                return takeId != null && making.TryGetValue(takeId, out p) ? p : -1;
            }
        }

        /// <summary>What went wrong with the video of a recording ("" when nothing).</summary>
        public static string ProblemOf(string takeId)
        {
            lock (locker)
            {
                string p;
                return takeId != null && problems.TryGetValue(takeId, out p) ? p : "";
            }
        }

        /// <summary>
        /// (2.55.6) «All together» of a recording made again over the one made before (the button «🎬» of the window of the recordings
        /// makes the videos of the chosen recordings again: those with a log of the sensor get theirs with the sensor as this version puts
        /// it on the videos).
        /// </summary>
        public static void Again(string takeId)
        {
            Again(takeId, false);
        }

        /// <summary>
        /// (2.55.7) The same; quietly: not opened by itself when made (made again for the clicks of the analysis, which goes on). Asked
        /// while it is being made: made again after it, with what is asked last.
        /// </summary>
        public static void Again(string takeId, bool quietly)
        {
            Again(takeId, quietly, false);
        }

        /// <summary>
        /// (2.56.0) The same; asked («Πλήρης ανάλυση ▶»): at once, beside its video when it is open (it cannot be written over), shown
        /// in the window of the videos when made.
        /// </summary>
        public static void Again(string takeId, bool quietly, bool wanted)
        {
            if (string.IsNullOrEmpty(takeId))
                return;

            lock (locker)
            {
                again.Add(takeId);
                if (quietly)
                    quiet.Add(takeId);
                else
                    quiet.Remove(takeId);
                if (wanted)
                {
                    asked.Add(takeId);
                    waitingFree.Remove(takeId);
                }
                else if (waitingFree.Contains(takeId))
                {
                    return;
                }
            }

            Enqueue(takeId);
        }

        /// <summary>(2.55.7) The recordings whose «all together» waits for its video to be closed: in line once it is.</summary>
        private static void CheckFree()
        {
            List<string> waiting;
            lock (locker)
                waiting = waitingFree.ToList();

            List<string> ready = new List<string>();
            foreach (string id in waiting)
            {
                SwimTake take = SwimGoProTakes.Find(id);
                if (take == null || string.IsNullOrEmpty(take.Together) || !File.Exists(take.Together) || !Open(take.Together))
                    ready.Add(id);
            }

            if (ready.Count == 0)
                return;

            lock (locker)
            {
                foreach (string id in ready)
                    waitingFree.Remove(id);

                if (waitingFree.Count == 0 && freeTimer != null)
                {
                    freeTimer.Dispose();
                    freeTimer = null;
                }
            }

            foreach (string id in ready)
                Enqueue(id);
        }

        /// <summary>(2.55.7) A file open by a program now (Kinovea plays it): it cannot be written over.</summary>
        private static bool Open(string path)
        {
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    return false;
            }
            catch (IOException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>The video of a recording, made after the ones in line.</summary>
        public static void Enqueue(string takeId)
        {
            bool start;
            lock (locker)
            {
                if (string.IsNullOrEmpty(takeId) || queue.Contains(takeId) || making.ContainsKey(takeId))
                    return;

                queue.Enqueue(takeId);
                making[takeId] = 0;
                problems.Remove(takeId);
                start = !working;
                working = true;
            }

            Raise();
            if (start)
                System.Threading.Tasks.Task.Run(() => Work());
        }

        private static void Work()
        {
            while (true)
            {
                string id;
                lock (locker)
                {
                    if (queue.Count == 0)
                    {
                        working = false;
                        return;
                    }

                    id = queue.Dequeue();

                    // (2.56.4) Begun: a log of its sensor saved from now on makes it again after it (SensorSaved); one saved while it
                    // was still in line is in it.
                    begunId = id;
                }

                string made = null;
                bool silent = false;
                bool wanted = false;
                string replaced = null;
                try
                {
                    SwimTake take = SwimGoProTakes.Find(id);
                    bool remake;
                    lock (locker)
                    {
                        remake = again.Remove(id);
                        silent = quiet.Remove(id);
                        wanted = asked.Remove(id);
                    }

                    bool open = take != null && remake && !string.IsNullOrEmpty(take.Together) && File.Exists(take.Together) && Open(take.Together);
                    if (open && wanted)
                    {
                        // (2.56.0) Asked while it is open (the window of the videos shows it): beside it, then in its place there.
                        replaced = take.Together;
                        string output = SwimTakeTogether.OutputPath(take);
                        string error = output == null ? SwimLang.T("δεν είναι στον υπολογιστή κανένα βίντεο της εγγραφής") :
                            SwimTakeTogether.Make(SwimTakeComposite.Ffmpeg, take, output, p =>
                            {
                                lock (locker)
                                    making[id] = p;
                                Raise();
                            }, CancellationToken.None);

                        if (error == null)
                        {
                            SwimGoProTakes.SetTogether(id, output);
                            made = output;
                            lock (locker)
                                superseded.Add(new KeyValuePair<string, DateTime>(replaced, DateTime.UtcNow));
                        }
                        else
                        {
                            lock (locker)
                                problems[id] = error;
                            log.ErrorFormat("«All together» of the recording {0} was not made: {1}", id, error);
                        }
                    }
                    else if (open)
                    {
                        // (2.55.7) Open in Kinovea now (its analysis): made again once it is closed.
                        lock (locker)
                        {
                            again.Add(id);
                            if (silent)
                                quiet.Add(id);
                            waitingFree.Add(id);
                            if (freeTimer == null)
                                freeTimer = new Timer(_ => CheckFree(), null, 15000, 15000);
                        }

                        log.InfoFormat("«All together» of the recording {0} is open: made again once it is closed.", id);
                    }
                    else if (take != null && !remake && !string.IsNullOrEmpty(take.Together) && File.Exists(take.Together))
                    {
                        made = take.Together;
                    }
                    else if (take != null)
                    {
                        // (2.56.7) A remake beside the one there (a new name), never over it: the window of the videos may open that one
                        // meanwhile (shown when it was made). At 22:50 on 11.12.2026 «όλα μαζί» made again for the log of the sensor could not
                        // take its place («Cannot create a file when that file already exists») and was not shown. The one before goes once
                        // nothing has it open (CleanSuperseded; kept with an analysis of its own).
                        string before;
                        string output = RemakeOutput(take, remake, out before);
                        string error = output == null ? SwimLang.T("δεν είναι στον υπολογιστή κανένα βίντεο της εγγραφής") :
                            SwimTakeTogether.Make(SwimTakeComposite.Ffmpeg, take, output, p =>
                            {
                                lock (locker)
                                    making[id] = p;
                                Raise();
                            }, CancellationToken.None);

                        if (error == null)
                        {
                            SwimGoProTakes.SetTogether(id, output);
                            made = output;
                            if (before != null)
                            {
                                replaced = before;
                                lock (locker)
                                    superseded.Add(new KeyValuePair<string, DateTime>(before, DateTime.UtcNow));
                            }
                        }
                        else
                        {
                            lock (locker)
                                problems[id] = error;
                            log.ErrorFormat("«All together» of the recording {0} was not made: {1}", id, error);
                        }
                    }
                }
                catch (Exception e)
                {
                    log.Error("«All together» stopped on an error.", e);
                    lock (locker)
                        problems[id] = SwimLang.T("σταμάτησε από λάθος");
                }
                finally
                {
                    lock (locker)
                    {
                        making.Remove(id);
                        begunId = null;
                    }
                }

                // (2.55.7) Asked again while it was made (newer clicks of the analysis): again, with them.
                bool more;
                lock (locker)
                    more = again.Contains(id) && !waitingFree.Contains(id);
                if (more)
                    Enqueue(id);

                Raise();

                // (2.56.0) Asked: shown in the window of the videos (in the place of the one it replaces), whichever recording it is.
                if (made != null && wanted)
                {
                    log.WarnFormat("«All together» of the recording {0} made again: shown.", id);
                    try
                    {
                        SwimKinoveaViewer.Open(made);
                    }
                    catch (Exception e)
                    {
                        log.Error("«All together» made for the clicks could not be shown.", e);
                    }
                }
                else if (made != null && !silent)
                {
                    Action<string, string> handler = Made;
                    if (handler != null)
                    {
                        try { handler(id, made); }
                        catch (Exception e) { log.Error("Error in a listener of «all together».", e); }
                    }
                }
            }
        }

        private static void Raise()
        {
            Action changed = Changed;
            if (changed == null)
                return;

            try { changed(); }
            catch (Exception e) { log.Error("Error in a listener of «all together».", e); }
        }
    }

    /// <summary>(2.55.0) The places of the video «all together»: the cameras (the first big), the values of the moment, the line of the time, the page of the sensor.</summary>
    public sealed class TogetherLayout
    {
        public List<Rectangle> Cameras = new List<Rectangle>();
        public Rectangle Values;
        public Rectangle Timeline;
        public Rectangle Panel;

        /// <summary>(2.55.0) Two cameras one over the other (a pole: above the water on top, under it below); the values of the moment
        /// and the line of the time in the panel.</summary>
        public bool Stacked;

        /// <summary>
        /// (2.55.0) The places for the views of a recording, in their order: two cameras one over the other, the one named as under the
        /// water below (else the second); one or three and more: the first big, the others under it.
        /// </summary>
        public static TogetherLayout For(List<SwimCompositeView> views)
        {
            if (views == null || views.Count != 2)
                return For(views == null ? 0 : views.Count);

            TogetherLayout l = new TogetherLayout { Stacked = true };
            bool firstUnder = Underwater(views[0].Camera) && !Underwater(views[1].Camera);
            Rectangle top = new Rectangle(0, 0, 960, 540), bottom = new Rectangle(0, 540, 960, 540);
            l.Cameras.Add(firstUnder ? bottom : top);
            l.Cameras.Add(firstUnder ? top : bottom);
            l.Panel = new Rectangle(960, 0, SwimTakeTogether.Width - 960, SwimTakeTogether.Height);
            int x = l.Panel.X + 36, w = l.Panel.Width - 72;
            // (2.55.6) Bigger: the values of the moment and the line of the time larger, the speed 1.6 times higher (layout A of 10.12.2026).
            // (2.56.8) Lower and larger: the line of the attempts of the athlete over them, larger letters.
            l.Values = new Rectangle(x, 154, w, 128);
            l.Timeline = new Rectangle(x, 920, w, 88);
            return l;
        }

        /// <summary>(2.55.0) A camera named as under the water («κάτω», «μέσα», «υποβρύχια», «under»…, not «πάνω», «έξω», «above»).</summary>
        public static bool Underwater(string camera)
        {
            if (string.IsNullOrWhiteSpace(camera))
                return false;

            StringBuilder b = new StringBuilder();
            foreach (char c in camera.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    b.Append(c);
            }

            string n = b.ToString();
            string[] above = { "πανω", "εξω", "above", "over", "top" };
            string[] under = { "κατω", "μεσα", "υποβρυχ", "under", "below", "uw" };
            return under.Any(k => n.Contains(k)) && !above.Any(k => n.Contains(k));
        }

        public static TogetherLayout For(int cameras)
        {
            TogetherLayout l = new TogetherLayout();
            Rectangle main = new Rectangle(0, 0, 1152, 648);
            l.Cameras.Add(main);
            int others = Math.Max(0, Math.Min(3, cameras - 1));
            int small = others > 0 ? 1152 / Math.Max(2, others) : 0;
            int smallHeight = small * 9 / 16;
            for (int i = 0; i < others; i++)
                l.Cameras.Add(new Rectangle(i * small, 648, small, smallHeight));

            int top = 648 + (others > 0 ? smallHeight : 0);
            l.Values = new Rectangle(16, 648 - 16 - 126, 720, 126);
            l.Timeline = new Rectangle(0, top, 1152, SwimTakeTogether.Height - top);
            l.Panel = new Rectangle(1152, 0, SwimTakeTogether.Width - 1152, SwimTakeTogether.Height);
            return l;
        }
    }

    /// <summary>(2.55.0) The drawing of the video «all together» at each moment: what does not move drawn once, the moment over it.</summary>
    internal sealed class TogetherPage : IDisposable
    {
        private readonly SwimTake take;
        private readonly List<SwimCompositeView> views;
        private readonly double from;
        private readonly double length;
        private Bitmap still;
        private byte[] stillBytes;

        // The sensor: its analysis (the sensor alone), its time at second 0 of the first view, its zero (the horn, else the first movement).
        private SwimImuAnalysis a;
        private double sensorAtFirst = double.NaN;
        private double zero = double.NaN;
        private bool fromHorn;
        private double headOffset = 1.0;
        private readonly List<KeyValuePair<int, double>> splits = new List<KeyValuePair<int, double>>();
        private SwimPlot speed, roll, hips, path;
        // (2.56.14) The change of the speed under the speed (none when it is the main chart), the clicks of a turn (null: not a turn).
        private SwimPlot change;

        // (2.56.24) The phases in the place of the change of the speed and of the roll: their four parts and where each is drawn (the one
        // the video is in lit as it plays).
        private List<SwimImuAnalysis.Part> phaseParts = new List<SwimImuAnalysis.Part>();
        private readonly List<RectangleF> partRows = new List<RectangleF>();
        private SwimSensorClicks turnClicks;

        // (2.56.8) The other attempts of the athlete that day shown in the window of the data (their analyses, numbers and zeros), and
        // the number of this one.
        private List<SwimSensorOther> others = new List<SwimSensorOther>();
        private int number;

        // (2.55.7) The path of the hips on the distance (tied to the clicks), else on the time; a start (its 15 m, no touch).
        private bool pathOnDistance;
        private bool startKind;

        public TogetherLayout Layout { get; private set; }

        /// <summary>How the sensor is on the time of the videos: "horn", "start", "" (no sensor).</summary>
        public string Way { get; private set; }

        /// <summary>(2.55.0) The analysis of the sensor drawn (null: none).</summary>
        public SwimImuAnalysis Analysis
        {
            get { return a; }
        }

        public TogetherPage(SwimTake take, List<SwimCompositeView> views, double from, double length)
        {
            this.take = take;
            this.views = views;
            this.from = from;
            this.length = length;
            Layout = TogetherLayout.For(views);
            Way = "";
        }

        public void SetSensor(SwimImuRecording recording, string style, double horn, double sensorAtFirstView, string way)
        {
            SetSensor(recording, style, horn, sensorAtFirstView, way, null);
        }

        /// <summary>
        /// (2.55.7) With the distances of the analysis on the clock of the sensor (SwimTake.SensorMarks, {seconds, metres of the head};
        /// null: none): the speed and the distances known through them. Without them no distance is taken for granted: the change of the
        /// speed, the path of the hips and the roll.
        /// </summary>
        public void SetSensor(SwimImuRecording recording, string style, double horn, double sensorAtFirstView, string way, IList<KeyValuePair<double, double>> marks)
        {
            // (2.56.0) The touch of 25 m (the head 0.7 m short of it, the last mark) as the touch: its own uncertainty, as in Kinovea.
            double touch = marks != null && marks.Count > 0 && marks[marks.Count - 1].Value > 22 ? marks[marks.Count - 1].Key : double.NaN;
            SwimImuAnalysis analysis = SwimImuAnalysis.Analyze(recording, style, horn, marks != null && marks.Count > 0 ? marks : null, touch);
            if (analysis.T.Length == 0 || double.IsNaN(analysis.Motion) || analysis.Speed.Length != analysis.T.Length || analysis.Roll.Length != analysis.T.Length)
                return;

            a = analysis;
            sensorAtFirst = sensorAtFirstView;
            fromHorn = !double.IsNaN(horn) && horn <= a.Motion + 0.5;
            zero = fromHorn ? horn : a.Motion;
            headOffset = !double.IsNaN(a.HeadOffset) ? a.HeadOffset : 1.0;
            Way = way ?? "";
            startKind = take != null && take.Details != null && take.Details.Kind == SwimTakeDetails.KindStart;
            turnClicks = null;
            try
            {
                if (take != null && take.Sensor != null && !string.IsNullOrEmpty(take.Sensor.Path))
                {
                    SwimSensorClicks c = SwimSensorCompanion.ClicksOf(take.Sensor.Path);
                    if (c != null && c.Kind == SwimSensorClicks.KindTurn)
                        turnClicks = c;
                }
            }
            catch (Exception)
            {
                turnClicks = null;
            }

            // (2.55.7) The distances: the ones clicked (the head; the touch at 25), none without a click.
            splits.Clear();
            if (a.SpeedKnown)
            {
                // The touch (the head 0.7 m short of the hands at the wall, or the head at 25) as the 25.
                foreach (KeyValuePair<double, double> m in a.Anchors)
                    splits.Add(new KeyValuePair<int, double>(m.Value > 22 ? 25 : (int)Math.Round(m.Value), m.Key));
            }
        }

        /// <summary>(2.56.8) The other attempts of the athlete drawn under this one on the charts, each in its colour.</summary>
        public void SetOthers(List<SwimSensorOther> list)
        {
            others = list ?? new List<SwimSensorOther>();
            number = SwimSensorDay.NumberOf(take);
        }

        /// <summary>
        /// (2.56.8) The same from recordings given (the pictures of the build): numbered 1, 2… before this one, each with its distances
        /// on the clock of its sensor (null: none).
        /// </summary>
        public void SetOthersFrom(IList<SwimImuRecording> recordings, IList<double> horns, IList<IList<KeyValuePair<double, double>>> marks, string style)
        {
            List<SwimSensorOther> list = new List<SwimSensorOther>();
            for (int k = 0; recordings != null && k < recordings.Count; k++)
            {
                double h = horns != null && k < horns.Count ? horns[k] : double.NaN;
                IList<KeyValuePair<double, double>> mk = marks != null && k < marks.Count ? marks[k] : null;
                double touch = mk != null && mk.Count > 0 && mk[mk.Count - 1].Value > 22 ? mk[mk.Count - 1].Key : double.NaN;
                SwimImuAnalysis oa = SwimImuAnalysis.Analyze(recordings[k], style, h, mk != null && mk.Count > 0 ? mk : null, touch);
                if (oa.T.Length == 0 || double.IsNaN(oa.Motion) || oa.Speed.Length != oa.T.Length || oa.Roll.Length != oa.T.Length)
                    continue;

                bool fh = !double.IsNaN(h) && h <= oa.Motion + 0.5;
                list.Add(new SwimSensorOther { TakeId = "fictional-" + (k + 1).ToString(CultureInfo.InvariantCulture), Number = k + 1, A = oa, Zero = fh ? h : oa.Motion, FromHorn = fh });
            }

            others = list;
            number = (recordings != null ? recordings.Count : 0) + 1;
        }

        /// <summary>(2.56.8) The second of the video of a time of another attempt: lined up with this one at its zero (its horn, else its first movement).</summary>
        private double OtherAt(SwimSensorOther o, double time)
        {
            return VideoAt(zero + (time - o.Zero));
        }

        /// <summary>(2.56.8) A series of another attempt on a chart of the time of the video (every other sample; NaN left out, its end at `end`).</summary>
        private List<PointF> OtherPoints(SwimPlot p, SwimSensorOther o, Func<int, double> value, double end)
        {
            List<PointF> pts = new List<PointF>();
            SwimImuAnalysis oa = o.A;
            for (int i = 0; i < oa.T.Length && oa.T[i] <= end; i += 2)
            {
                double t = OtherAt(o, oa.T[i]);
                if (t < 0 || t > length || oa.T[i] < oa.Motion - 0.5)
                    continue;

                double v = value(i);
                if (!double.IsNaN(v))
                    pts.Add(new PointF(p.X(t), p.Y(v)));
            }

            return pts;
        }

        /// <summary>(2.56.8) The time of another attempt for its label: to its touch, else to the 15 m of the head (s from its zero; NaN: none).</summary>
        private static double KeyTimeOf(SwimImuAnalysis oa, double zero0)
        {
            if (!double.IsNaN(oa.Touch))
                return oa.Touch - zero0;

            double offset = !double.IsNaN(oa.HeadOffset) ? oa.HeadOffset : 1.0;
            if (!oa.SpeedKnown || oa.Distance.Length != oa.T.Length)
                return double.NaN;

            for (int i = 1; i < oa.T.Length; i++)
            {
                if (oa.T[i] < oa.Motion)
                    continue;

                double h0 = oa.Distance[i - 1] + offset, h1 = oa.Distance[i] + offset;
                if (h0 < 15 && h1 >= 15)
                    return oa.T[i - 1] + (15 - h0) / Math.Max(1e-9, h1 - h0) * (oa.T[i] - oa.T[i - 1]) - zero0;
            }

            return double.NaN;
        }

        /// <summary>
        /// (2.56.8) The line of the attempts on the charts under the name: this one (cyan, «αυτή») and the others (their colours), with their
        /// times; none without other attempts.
        /// </summary>
        private void DrawAttemptsLine(Graphics g, float x, float y, float right)
        {
            if (others.Count == 0)
                return;

            Font hf = Px(14, FontStyle.Bold), lf = Px(17, FontStyle.Bold), sf = Px(16);
            using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Στα γραφήματα")), hf, dim, x, y + 8, 0.1f);
            float cx = x + SwimTheme.TrackedWidth(g, SwimLang.Upper(SwimLang.T("Στα γραφήματα")), hf, 0.1f) + 18;
            List<KeyValuePair<string, KeyValuePair<string, Color>>> chips = new List<KeyValuePair<string, KeyValuePair<string, Color>>>();
            double own = a != null ? KeyTimeOf(a, zero) : double.NaN;
            chips.Add(new KeyValuePair<string, KeyValuePair<string, Color>>(SwimSensorDay.Name(number) + " · " + SwimLang.T("αυτή"),
                new KeyValuePair<string, Color>(double.IsNaN(own) ? "" : own.ToString("0.00", CultureInfo.InvariantCulture) + " s", SwimTheme.Accent)));
            foreach (SwimSensorOther o in others.OrderByDescending(q => q.Number))
            {
                double kt = KeyTimeOf(o.A, o.Zero);
                chips.Add(new KeyValuePair<string, KeyValuePair<string, Color>>(SwimSensorDay.Name(o.Number),
                    new KeyValuePair<string, Color>(double.IsNaN(kt) ? "" : kt.ToString("0.00", CultureInfo.InvariantCulture) + " s", o.Color)));
            }

            // (2.56.9) The forms, the first that fits whole with the gaps between the chips: the names and the times; short names
            // («Π3»); short names with the time of this one alone. Past that the chips that fit and «+N» for the rest.
            Func<int, int, string> labelOf = (i, form) => form == 0 ? chips[i].Key : chips[i].Key.Replace(SwimLang.T("Προσπάθεια") + " ", SwimLang.T("Π"));
            Func<int, int, string> timeOf = (i, form) => form == 2 && i > 0 ? "" : chips[i].Value.Key;
            Func<int, int, float> widthOf = (i, form) =>
            {
                string t = timeOf(i, form);
                return 46 + Width(g, labelOf(i, form), lf) + (t.Length > 0 ? 10 + Width(g, t, sf) : 0);
            };
            Func<int, float> all = form =>
            {
                float w = 0;
                for (int i = 0; i < chips.Count; i++)
                    w += widthOf(i, form) + 10;
                return w - 10;
            };

            int use = 0;
            while (use < 2 && cx + all(use) > right)
                use++;
            bool whole = cx + all(use) <= right;
            string plus = "";
            int drawn = 0;
            for (int i = 0; i < chips.Count; i++)
            {
                float w = widthOf(i, use);
                plus = "+" + (chips.Count - i - 1).ToString(CultureInfo.InvariantCulture);
                float reserve = whole || i == chips.Count - 1 ? 0 : 10 + Width(g, plus, lf);
                if (cx + w > right - reserve)
                    break;

                string label = labelOf(i, use), time = timeOf(i, use);
                Color colour = chips[i].Value.Value;
                RectangleF r = new RectangleF(cx, y, w, 34);
                using (GraphicsPath path = SwimTheme.Rounded(r, 17))
                using (SolidBrush fill = new SolidBrush(colour == SwimTheme.Accent ? Color.FromArgb(6, 48, 63) : Color.FromArgb(10, 34, 49)))
                using (Pen pen = new Pen(colour, 1.4f))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }

                using (SolidBrush dot = new SolidBrush(colour))
                    g.FillEllipse(dot, r.X + 12, r.Y + 10, 14, 14);
                Say(g, label, lf, SwimTheme.Text, r.X + 34, r.Y + 6);
                if (time.Length > 0)
                    Say(g, time, sf, SwimTheme.Dim, r.X + 34 + Width(g, label, lf) + 10, r.Y + 7);
                cx += w + 10;
                drawn++;
            }

            if (drawn < chips.Count)
                Say(g, "+" + (chips.Count - drawn).ToString(CultureInfo.InvariantCulture), lf, SwimTheme.Dim, cx, y + 6);
        }

        /// <summary>The time of the sensor at a second of the video.</summary>
        private double SensorAt(double t)
        {
            return sensorAtFirst + from + t;
        }

        /// <summary>The second of the video of a time of the sensor.</summary>
        private double VideoAt(double sensorTime)
        {
            return sensorTime - sensorAtFirst - from;
        }

        public void Draw(Bitmap frame, double t)
        {
            Bitmap s = Still();
            using (Graphics g = Graphics.FromImage(frame))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(s, 0, 0);
                g.CompositingMode = CompositingMode.SourceOver;
                Prepare(g);
                DrawMoment(g, t);
            }
        }

        /// <summary>
        /// (2.55.0) The image of moment t in `buffer` (BGRA with straight alpha, as a 32bppArgb bitmap keeps it), `over` a bitmap of
        /// 32bppArgb over that buffer: what does not move copied as bytes (made once, as Draw puts it on a bitmap), the moment drawn on
        /// them. The same pixels as Draw, without drawing the whole page and copying it out again at each image.
        /// </summary>
        public void DrawOn(Bitmap over, byte[] buffer, double t)
        {
            if (stillBytes == null || stillBytes.Length != buffer.Length)
            {
                int w = SwimTakeTogether.Width, h = SwimTakeTogether.Height, row = w * 4;
                byte[] bytes = new byte[row * h];
                using (Bitmap plain = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(plain))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImageUnscaled(Still(), 0, 0);
                    }

                    BitmapData data = plain.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        for (int y = 0; y < h; y++)
                            Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), bytes, y * row, row);
                    }
                    finally
                    {
                        plain.UnlockBits(data);
                    }
                }

                stillBytes = bytes;
            }

            Buffer.BlockCopy(stillBytes, 0, buffer, 0, stillBytes.Length);
            using (Graphics g = Graphics.FromImage(over))
            {
                Prepare(g);
                DrawMoment(g, t);
            }
        }

        /// <summary>What does not move, drawn once.</summary>
        private Bitmap Still()
        {
            if (still == null)
            {
                still = new Bitmap(SwimTakeTogether.Width, SwimTakeTogether.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(still))
                {
                    Prepare(g);
                    DrawStill(g);
                }
            }

            return still;
        }

        private static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        public void Dispose()
        {
            if (still != null)
            {
                still.Dispose();
                still = null;
            }
        }

        /// <summary>(2.55.0) How a camera was lined up with the first one, for its picture.</summary>
        public static string WithFirst(string first, string way)
        {
            switch (way)
            {
                case "motion": return string.Format(SwimLang.T("με την «{0}»: από την κίνησή τους"), first);
                case "sound": return string.Format(SwimLang.T("με την «{0}»: από τον ήχο τους"), first);
                case "start": return string.Format(SwimLang.T("με την «{0}»: από την έναρξή τους (±0.1 s)"), first);
                case "clock": return string.Format(SwimLang.T("με την «{0}»: από τον ήχο της εγγραφής"), first);
                case "file": return string.Format(SwimLang.T("με την «{0}»: από την ώρα του αρχείου (±1 s)"), first);
                default: return string.Format(SwimLang.T("χωρίς συγχρονισμό με την «{0}»"), first);
            }
        }

        #region What does not move
        private void DrawStill(Graphics g)
        {
            g.Clear(Color.Transparent);
            TogetherLayout l = Layout;

            // The names of the cameras over their pictures; (2.55.0) under the others, how each was lined up with the first.
            for (int i = 0; i < views.Count && i < l.Cameras.Count; i++)
            {
                Rectangle r = l.Cameras[i];
                string name = views[i].Camera;
                Font f = Px(i == 0 ? 21 : 19, FontStyle.Bold);
                SizeF s = g.MeasureString(name, f);
                RectangleF chip = new RectangleF(r.X + 10, r.Y + 10, Width(g, name, f) + 16, s.Height + 6);
                Card(g, chip, Color.FromArgb(205, 3, 14, 23), Color.FromArgb(160, SwimTheme.Border));
                Say(g, name, f, SwimTheme.Text, chip.X + 8, chip.Y + 3);
                if (i == 0)
                    continue;

                string with = WithFirst(views[0].Camera, views[i].Way);
                Font fw = Px(15);
                SizeF sw = g.MeasureString(with, fw);
                RectangleF wchip = new RectangleF(r.X + 10, r.Bottom - 10 - sw.Height - 6, Width(g, with, fw) + 16, sw.Height + 6);
                Card(g, wchip, Color.FromArgb(205, 3, 14, 23), Color.FromArgb(160, SwimTheme.Border));
                Say(g, with, fw, views[i].Way == "motion" || views[i].Way == "sound" ? SwimTheme.Dim : SwimTheme.Warn, wchip.X + 8, wchip.Y + 3);
            }

            if (Way.Length > 0)
            {
                Rectangle r = l.Cameras[0];
                string text = Way == "horn" ? SwimLang.T("αισθητήρας: από την κόρνα") : Way == "start-horn" ? SwimLang.T("αισθητήρας: από την έναρξη των καμερών · σήμα: η κόρνα στο βίντεο") :
                    SwimLang.T("αισθητήρας: από την έναρξη των καμερών (±0.1 s)");
                Font f = Px(16);
                SizeF s = g.MeasureString(text, f);
                float w = Width(g, text, f);
                RectangleF chip = new RectangleF(r.Right - 10 - w - 16, r.Y + 10, w + 16, s.Height + 6);
                Card(g, chip, Color.FromArgb(205, 3, 14, 23), Color.FromArgb(160, SwimTheme.Border));
                Say(g, text, f, SwimTheme.Dim, chip.X + 8, chip.Y + 3);
            }

            // The strip of the time (stacked: in the panel, after it).
            if (!l.Stacked)
            {
                using (SolidBrush strip = new SolidBrush(SwimTheme.Surface))
                    g.FillRectangle(strip, l.Timeline);
                if (l.Timeline.Height >= 40)
                    DrawTimelineStill(g, l.Timeline);
            }

            // The page of the sensor.
            using (SolidBrush back = new SolidBrush(SwimTheme.Back))
                g.FillRectangle(back, l.Panel);
            DrawPanelStill(g, l.Panel);
            if (l.Stacked)
            {
                Card(g, l.Timeline, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
                DrawTimelineStill(g, l.Timeline);
            }

            if (a != null)
            {
                RectangleF hud = l.Values;
                Card(g, hud, Color.FromArgb(210, 3, 14, 23), SwimTheme.Border);
            }
        }

        private float TimeX(RectangleF track, double t)
        {
            return track.Left + (float)(Math.Max(0, Math.Min(length, t)) / length) * track.Width;
        }

        private RectangleF Track(Rectangle strip)
        {
            // (2.56.8) Room for the larger time on the left and two rows of names over it.
            float h = Layout.Stacked ? 9 : 6;
            return new RectangleF(strip.X + 170, strip.Y + strip.Height / 2f - h / 2 + (Layout.Stacked ? 8 : 4), strip.Width - 200, h);
        }

        private void DrawTimelineStill(Graphics g, Rectangle strip)
        {
            RectangleF track = Track(strip);
            Card(g, track, SwimTheme.Input, SwimTheme.GridLine);
            if (a == null)
                return;

            Font f = Px(Layout.Stacked ? 16 : 15, FontStyle.Bold);
            // (2.56.11) Two rows of names, each name in the lower one where it fits, else the upper one, else after the last of it (the
            // entry and the breakout were written over each other: 14.12.2026).
            float lowRight = float.MinValue, highRight = float.MinValue;
            using (Pen amber = new Pen(SwimTheme.Amber, 2))
            using (Pen dim = new Pen(SwimTheme.Dim, 2))
            {
                foreach (KeyValuePair<double, string> e in new[]
                {
                    new KeyValuePair<double, string>(fromHorn ? zero : double.NaN, SwimLang.T("ΣΗΜΑ")),
                    new KeyValuePair<double, string>(a.Entry, SwimLang.T("ΕΙΣΟΔΟΣ")),
                    new KeyValuePair<double, string>(a.Breakout, SwimLang.T("ΕΞΟΔΟΣ")),
                    new KeyValuePair<double, string>(startKind ? double.NaN : a.Touch, SwimLang.T("ΑΓΓΙΓΜΑ"))
                })
                {
                    if (double.IsNaN(e.Key))
                        continue;

                    double t = VideoAt(e.Key);
                    if (t < 0 || t > length)
                        continue;

                    float x = TimeX(track, t);
                    float w = Width(g, e.Value, f);
                    float lx = Math.Max(track.Left - 4, Math.Min(track.Right - w + 4, x - w / 2));
                    bool up = lx < lowRight + 8;
                    if (up && lx < highRight + 8)
                        lx = Math.Min(track.Right - w + 4, highRight + 8);
                    g.DrawLine(amber, x, track.Top - (up ? 30 : 10), x, track.Bottom + 4);
                    Say(g, e.Value, f, SwimTheme.Amber, lx, track.Top - (up ? 50 : 30));
                    if (up)
                        highRight = lx + w;
                    else
                        lowRight = lx + w;
                }

                // (2.55.7) The distances clicked, under the line.
                using (Pen green = new Pen(SwimTheme.Green, 2))
                {
                    foreach (KeyValuePair<int, double> d in splits)
                    {
                        if (double.IsNaN(d.Value))
                            continue;

                        double t = VideoAt(d.Value);
                        if (t < 0 || t > length)
                            continue;

                        float x = TimeX(track, t);
                        g.DrawLine(green, x, track.Top - 2, x, track.Bottom + 9);
                        string s = d.Key.ToString(CultureInfo.InvariantCulture) + " m";
                        Font sf = Px(Layout.Stacked ? 15 : 14, FontStyle.Bold);
                        Say(g, s, sf, SwimTheme.Green, x - Width(g, s, sf) / 2, track.Bottom + 10);
                    }
                }
            }
        }

        private void DrawPanelStill(Graphics g, Rectangle panel)
        {
            RectangleF P = new RectangleF(panel.X + 14, panel.Y + 14, panel.Width - 28, panel.Height - 28);
            Card(g, P, SwimTheme.Surface, SwimTheme.Border);
            SwimTakeDetails d = take != null ? take.Details : null;
            string who = d != null && !string.IsNullOrWhiteSpace(d.Athlete) ? d.Athlete.Trim() : SwimLang.T("Όλα μαζί");
            // (2.56.8) Larger: the name, what it is and the big time; the line of the attempts of the athlete under them. (2.56.14) The
            // name smaller where it would run into the times.
            List<string[]> tiles = a != null ? TimeTiles() : new List<string[]>();
            bool stackedLayout = Layout.Stacked;
            float nameRoom = P.Width - 44 - (tiles.Count > 0 ? TilesWidth(g, tiles, stackedLayout) + 16 : 0);
            float ns = 36;
            Font nameFont = Display(ns);
            while (ns > 22 && Width(g, who, nameFont) > nameRoom)
            {
                ns -= 1;
                nameFont = Display(ns);
            }

            Say(g, who, nameFont, SwimTheme.Amber, P.X + 22, P.Y + 16 + (36 - ns) * 0.5f);
            List<string> parts = new List<string>();
            if (d != null)
                parts.Add(d.Kind == SwimTakeDetails.KindStart ? SwimLang.T("με εκκίνηση") : d.Kind == SwimTakeDetails.KindTurn ? SwimLang.T("με στροφή") : "");
            if (take != null)
                parts.Add(take.Start.ToString("d/M/yyyy HH:mm", CultureInfo.InvariantCulture));
            if (number > 0 && others.Count > 0)
                parts.Add(SwimSensorDay.Name(number).ToLowerInvariant());
            Say(g, string.Join("  ·  ", parts.Where(x => !string.IsNullOrEmpty(x))), Px(18), SwimTheme.Dim, P.X + 22, P.Y + 66);

            if (a == null)
            {
                string none = SwimLang.T("χωρίς αισθητήρα σε αυτή την εγγραφή");
                Say(g, none, Px(22), SwimTheme.Faint, P.X + 22, P.Y + 150);
                return;
            }

            // (2.56.14) The times of the attempt at the top right, large and bold in amber frames: a start its 15 m, a swim of 25 m its
            // 15 and its 25 m, a turn −5 → +15 m and the wall → +15 m (its clicks). A time from the sensor alone keeps its «≈».
            bool large = Layout.Stacked;
            bool known = a.SpeedKnown;
            DrawTiles(g, tiles, P.Right - 22, P.Y + (large ? 8 : 6), large);

            string marksText = string.Join(" · ", splits.Select(x => x.Key.ToString(CultureInfo.InvariantCulture)));
            string clicksText = startKind ? "5 · 10 · 15" : "5 · 10 · 15 · 25";
            string rate = a.Recording != null && a.Recording.Rate > 0 ? " (" + Math.Round(a.Recording.Rate).ToString(CultureInfo.InvariantCulture) + " Hz)" : "";
            if (large)
            {
                DrawAttemptsLine(g, P.X + 22, P.Y + 102, P.Right - 22);

                // (2.56.24) With the phases (the speed tied to the clicks): no card of what the numbers are (said under the panel), the speed
                // in its place, the phases where the change of the speed and the roll were.
                bool phased = known && a.Phases.Count > 0;
                phaseParts = new List<SwimImuAnalysis.Part>();
                partRows.Clear();
                if (phased)
                {
                    change = null;
                    hips = null;
                    path = null;
                    roll = null;
                    DrawSpeed(g, new RectangleF(P.X + 22, P.Y + 280, P.Width - 44, 406), true);
                    DrawPhases(g, new RectangleF(P.X + 22, P.Y + 698, P.Width - 44, 196), true);
                    SayWithin(g, string.Format(CultureInfo.InvariantCulture, SwimLang.T("Ταχύτητα, απόσταση: αισθητήρας δεμένος στα κλικ {0} μ."), marksText) + "  ·  " +
                        SwimLang.T("φάσεις, χεριές: αισθητήρας") + rate, 15, 12, SwimTheme.Faint, P.X + 22, P.Y + 1004, P.Width - 44);
                    return;
                }

                // (2.55.7) What the numbers are: tied to the clicks (green), or not yet (the change of the speed).
                RectangleF note = new RectangleF(P.X + 22, P.Y + 280, P.Width - 44, 62);
                if (known)
                {
                    Card(g, note, Color.FromArgb(8, 40, 24), SwimTheme.Green, 1.5f);
                    Tick(g, note.X + 16, note.Y + 17, 26, SwimTheme.Green);
                    Say(g, string.Format(CultureInfo.InvariantCulture, SwimLang.T("Δεμένο στα κλικ {0} μ. και στο σήμα (0 μ.)"), marksText), Px(19, FontStyle.Bold), SwimTheme.Green, note.X + 54, note.Y + 6);
                    // (2.56.13) The speed as it is: no «±» and no «μετά τα … δεν μετράει».
                    Say(g, SwimLang.T("στιγμιαία ταχύτητα ισχίου") + "  ·  " + SwimLang.T("απόσταση σε κάθε καρέ"), Px(16), SwimTheme.Text, note.X + 54, note.Y + 34);
                }
                else
                {
                    Card(g, note, Color.FromArgb(6, 30, 44), SwimTheme.Accent, 1.2f);
                    Say(g, SwimLang.T("Χωρίς κλικ: πώς αλλάζει η ταχύτητα κάθε στιγμή, η τροχιά και το ρολάρισμα (ακριβή)"), Px(18, FontStyle.Bold), SwimTheme.AccentPale, note.X + 18, note.Y + 6);
                    Say(g, string.Format(CultureInfo.InvariantCulture, SwimLang.T("η ταχύτητα σε m/s και η απόσταση έρχονται με τα κλικ {0} μ. της ανάλυσης στο Kinovea"), clicksText), Px(16), SwimTheme.Dim, note.X + 18, note.Y + 34);
                }

                // (2.56.14) The speed taller (no path of the hips under it); the change of the speed and the roll side by side under it
                // (no speed yet: the change of the speed in its place and the roll under it, the whole width).
                RectangleF main = new RectangleF(P.X + 22, P.Y + 354, P.Width - 44, 404);
                change = null;
                hips = null;
                path = null;
                if (known)
                {
                    DrawSpeed(g, main, true);
                    float half = (P.Width - 44 - 12) / 2f;
                    change = DrawChange(g, new RectangleF(P.X + 22, P.Y + 770, half, 124), false);
                    DrawRoll(g, new RectangleF(P.X + 22 + half + 12, P.Y + 770, half, 124), false);
                }
                else
                {
                    speed = DrawChange(g, main, true);
                    DrawRoll(g, new RectangleF(P.X + 22, P.Y + 770, P.Width - 44, 124), false);
                }

                SayWithin(g, known
                    ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("Ταχύτητα, απόσταση: αισθητήρας δεμένος στα κλικ {0} μ."), marksText) + "  ·  " + SwimLang.T("μεταβολή, ρολάρισμα, χεριές: αισθητήρας") + rate
                    : SwimLang.T("Μεταβολή ταχύτητας, ρολάρισμα, χεριές: αισθητήρας") + rate + "  ·  " + SwimLang.T("m/s και μέτρα με τα κλικ"),
                    15, 12, SwimTheme.Faint, P.X + 22, P.Y + 1004, P.Width - 44);
                return;
            }

            // Not one over the other (one camera, or two side by side): the line of the attempts, what the numbers are.
            DrawAttemptsLine(g, P.X + 22, P.Y + 98, P.Right - 22);
            float top = others.Count > 0 ? P.Y + 140 : P.Y + 102;
            RectangleF card = new RectangleF(P.X + 22, top, P.Width - 44, 38);
            Card(g, card, known ? Color.FromArgb(8, 40, 24) : Color.FromArgb(6, 30, 44), known ? SwimTheme.Green : SwimTheme.Accent);
            Say(g, known
                ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("Δεμένο στα κλικ {0} μ. και στο σήμα (0 μ.)"), marksText)
                : string.Format(CultureInfo.InvariantCulture, SwimLang.T("η ταχύτητα σε m/s και η απόσταση έρχονται με τα κλικ {0} μ. της ανάλυσης στο Kinovea"), clicksText),
                Px(15.5f), known ? SwimTheme.Green : SwimTheme.AccentPale, card.X + 12, card.Y + 9);

            // The values.
            float y0 = top + 50, cw = (P.Width - 44) / 6f;
            // (2.56.11) From the breakout (a breaststroke: its first regular cycle) to the end of the swim.
            double strokes = !double.IsNaN(a.SwimStart) ? a.Strokes.Count(s => s >= a.SwimStart - 0.05 && s <= (!double.IsNaN(a.SwimTo) ? a.SwimTo : (double.IsNaN(a.Touch) ? double.MaxValue : a.Touch))) : 0;
            string[][] values =
            {
                new[] { SwimLang.T("Αντίδραση"), fromHorn ? Num(a.Motion - zero, "0.00") : "–", "s" },
                new[] { SwimLang.T("Έξοδος"), Num(a.Breakout - zero, "0.00"), "s" },
                new[] { SwimLang.T("Χεριές"), SwimImuAnalysis.StrokesText((int)strokes, a.PerCycle), "" },
                new[] { SwimLang.T("Συχνότητα"), Num(a.StrokeRate, "0.0"), SwimLang.T("κ/λ") },
                new[] { SwimLang.T("Μήκος κύκλου"), Num(a.CycleLength, "0.00"), "m" },
                new[] { SwimLang.T("Διακύμ. ταχ."), Num(a.SpeedVariation, "0"), "%" }
            };

            for (int k = 0; k < values.Length; k++)
            {
                float x = P.X + 22 + k * cw;
                using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                    SwimTheme.Tracked(g, SwimLang.Upper(values[k][0]), Px(12.5f, FontStyle.Bold), dim, x, y0, 0.06f);
                Font vf = Light(32);
                Say(g, values[k][1], vf, SwimTheme.Text, x, y0 + 16);
                if (values[k][2].Length > 0)
                    Say(g, values[k][2], Px(14), SwimTheme.Dim, x + Width(g, values[k][1], vf) + 3, y0 + 37);
            }

            // (2.56.14) No movement of the hips: the speed, the roll and the change of the speed under them (no speed yet: the change of
            // the speed in its place, taller, and the roll under it).
            change = null;
            hips = null;
            path = null;
            phaseParts = new List<SwimImuAnalysis.Part>();
            partRows.Clear();
            if (known && a.Phases.Count > 0)
            {
                // (2.56.24) The phases where the roll and the change of the speed were.
                RectangleF chart = new RectangleF(P.X + 22, top + 122, P.Width - 44, P.Y + 518 - (top + 122));
                DrawSpeed(g, chart, false);
                roll = null;
                change = null;
                DrawPhases(g, new RectangleF(P.X + 22, P.Y + 530, P.Width - 44, 312), false);
            }
            else if (known)
            {
                RectangleF chart = new RectangleF(P.X + 22, top + 122, P.Width - 44, P.Y + 518 - (top + 122));
                DrawSpeed(g, chart, false);
                DrawRoll(g, new RectangleF(P.X + 22, P.Y + 530, P.Width - 44, 150), false);
                change = DrawChange(g, new RectangleF(P.X + 22, P.Y + 692, P.Width - 44, 150), false);
            }
            else
            {
                RectangleF chart = new RectangleF(P.X + 22, top + 122, P.Width - 44, P.Y + 680 - (top + 122));
                speed = DrawChange(g, chart, false);
                DrawRoll(g, new RectangleF(P.X + 22, P.Y + 692, P.Width - 44, 150), false);
            }

            // The distances clicked, the speed of each part.
            if (known)
            {
                RectangleF table = new RectangleF(P.X + 22, P.Y + 854, P.Width - 44, 98);
                Card(g, table, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
                using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                    SwimTheme.Tracked(g, SwimLang.Upper(SwimLang.T("Αποστάσεις")), Px(17, FontStyle.Bold), amber, table.X + 18, table.Y + 8, 0.12f);
                float tw = (table.Width - 36) / 5f;
                double previous = fromHorn ? zero : a.Motion;
                int previousD = 0;
                for (int k = 0; k < splits.Count && k < 5; k++)
                {
                    float x = table.X + 18 + k * tw;
                    double at = splits[k].Value;
                    string dist = splits[k].Key.ToString(CultureInfo.InvariantCulture) + " m";
                    Font df = Px(15, FontStyle.Bold);
                    Say(g, dist, df, SwimTheme.Dim, x, table.Y + 44);
                    Say(g, (at - zero).ToString("0.00", CultureInfo.InvariantCulture), Light(28), SwimTheme.Text, x + Width(g, dist, df) + 6, table.Y + 34);
                    if (at > previous && splits[k].Key > previousD)
                        Say(g, ((splits[k].Key - previousD) / (at - previous)).ToString("0.00", CultureInfo.InvariantCulture) + " m/s", Px(14), SwimTheme.Amber, x, table.Y + 72);
                    previous = at;
                    previousD = splits[k].Key;
                }
            }

            SayWithin(g, (known ? SwimLang.T("Ταχύτητα, απόσταση: αισθητήρας δεμένος στα κλικ") + "  ·  " : "") + SwimLang.T("Ταχύτητα, ρολάρισμα, ισχίο, χεριές: αισθητήρας") + rate,
                15, 12, SwimTheme.Faint, P.X + 22, P.Y + 964, P.Width - 44);
        }

        /// <summary>
        /// (2.56.24) The phases: the four parts of the attempt (the start, the glide, under the water, the swim). Against the fastest other
        /// attempt of the day on the charts of the same style: how much faster or slower at its last click, and each part «κερδίζει» or
        /// «χάνει» how much, a bar from the middle (right: gains, left: loses; at the same distance of the head, their sum the difference).
        /// Alone: each part its mean as a bar. Under them the kicks, or the legs and the arms of a breaststroke. The row of each part kept
        /// (the one the video is in is lit as it plays).
        /// </summary>
        private void DrawPhases(Graphics g, RectangleF box, bool big)
        {
            Card(g, box, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
            phaseParts = a.Parts();
            partRows.Clear();
            SwimSensorOther rival = others.Where(o => o.A != null && o.A.SpeedKnown && o.A.Phases.Count > 0 && o.A.Style == a.Style && !double.IsNaN(o.Zero))
                .OrderBy(o => { double h = o.A.TimeAtHead(15, !double.IsNaN(o.A.HeadOffset) ? o.A.HeadOffset : 1.0); return double.IsNaN(h) ? double.MaxValue : h - o.Zero; })
                .FirstOrDefault();
            List<KeyValuePair<SwimImuAnalysis.Part, double>> gains = rival != null
                ? a.GainsOver(zero, headOffset, rival.A, rival.Zero, !double.IsNaN(rival.A.HeadOffset) ? rival.A.HeadOffset : 1.0)
                : new List<KeyValuePair<SwimImuAnalysis.Part, double>>();
            bool compare = gains.Count == phaseParts.Count && gains.Count > 0 && gains.All(x => !double.IsNaN(x.Value));

            Font tf = Px(big ? 22 : 19, FontStyle.Bold);
            string caps = SwimLang.Upper(SwimLang.T("Φάσεις"));
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, caps, tf, amber, box.X + 16, box.Y + 10, 0.12f);
            float tx = box.X + 16 + SwimTheme.TrackedWidth(g, caps, tf, 0.12f) + 14;
            if (compare)
            {
                Font sf = Px(big ? 16 : 15);
                string with = SwimLang.T("σε σύγκριση με την");
                Say(g, with, sf, SwimTheme.Dim, tx, box.Y + 14);
                float dx = tx + Width(g, with, sf) + 8;
                using (SolidBrush dot = new SolidBrush(rival.Color))
                    g.FillEllipse(dot, dx, box.Y + 18, 12, 12);
                Say(g, SwimSensorDay.Name(rival.Number).ToLowerInvariant(), Px(big ? 16 : 15, FontStyle.Bold), rival.Color, dx + 18, box.Y + 14);
                double sum = gains.Sum(x => x.Value);
                string metres = (startKind ? 15 : 25).ToString(CultureInfo.InvariantCulture);
                string verdict = Math.Abs(sum).ToString("0.00", CultureInfo.InvariantCulture) + " s " + (sum <= 0 ? SwimLang.T("πιο γρήγορη") : SwimLang.T("πιο αργή")) + " " +
                    string.Format(CultureInfo.InvariantCulture, SwimLang.T("στα {0} μ."), metres);
                Font vf = Px(big ? 25 : 21, FontStyle.Bold);
                Say(g, verdict, vf, sum <= 0 ? SwimTheme.Green : SwimTheme.Red, box.Right - 16 - Width(g, verdict, vf), box.Y + 8);
            }
            else
            {
                Say(g, SwimLang.T("μέση ταχύτητα (m/s)"), Px(big ? 16 : 15), SwimTheme.Dim, tx, box.Y + 14);
            }

            float top = box.Y + (big ? 48 : 46), bottom = box.Bottom - (big ? 30 : 32);
            float rowH = Math.Min(big ? 36 : 56, (bottom - top) / Math.Max(1, phaseParts.Count));
            float nameW = big ? 180 : 170, valueW = big ? 200 : 190;
            float barL = box.X + 16 + nameW, barR = box.Right - 16 - valueW;
            double most = compare ? Math.Max(0.05, gains.Max(x => Math.Abs(x.Value))) : Math.Max(0.5, phaseParts.Where(p => !double.IsNaN(p.Mean)).Select(p => p.Mean).DefaultIfEmpty(1).Max());
            Font nf = Px(big ? 18 : 17, FontStyle.Bold), rf = Px(big ? 18 : 17, FontStyle.Bold);
            for (int k = 0; k < phaseParts.Count; k++)
            {
                SwimImuAnalysis.Part p = phaseParts[k];
                float y = top + k * rowH, cy = y + rowH / 2;
                partRows.Add(new RectangleF(box.X + 6, y + 1, box.Width - 12, rowH - 2));
                Say(g, p.Name, nf, SwimTheme.Text, box.X + 16, cy - 12);
                RectangleF track = new RectangleF(barL, cy - 7, barR - barL, 14);
                using (GraphicsPath tp = SwimTheme.Rounded(track, 7))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(13, 42, 56)))
                    g.FillPath(tb, tp);
                string right;
                Color rc;
                if (compare)
                {
                    double v = gains[k].Value;
                    bool gain = v <= 0;
                    float mid = (barL + barR) / 2, len = (float)(Math.Abs(v) / most * (barR - barL) / 2 * 0.95);
                    rc = gain ? SwimTheme.Green : SwimTheme.Red;
                    RectangleF bar = new RectangleF(gain ? mid : mid - len, track.Y, Math.Max(3, len), track.Height);
                    using (GraphicsPath bp = SwimTheme.Rounded(bar, 7))
                    using (SolidBrush bb = new SolidBrush(rc))
                        g.FillPath(bb, bp);
                    using (Pen line = new Pen(SwimTheme.Dim, 2))
                        g.DrawLine(line, mid, track.Y - 5, mid, track.Bottom + 5);
                    right = (gain ? SwimLang.T("κερδίζει") : SwimLang.T("χάνει")) + " " + Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture) + " s";
                }
                else
                {
                    rc = SwimTheme.Text;
                    if (!double.IsNaN(p.Mean))
                    {
                        RectangleF bar = new RectangleF(track.X, track.Y, Math.Max(3, (float)(p.Mean / most * track.Width)), track.Height);
                        using (GraphicsPath bp = SwimTheme.Rounded(bar, 7))
                        using (SolidBrush bb = new SolidBrush(SwimTheme.Accent))
                            g.FillPath(bb, bp);
                    }

                    right = double.IsNaN(p.Mean) ? "–" : p.Mean.ToString("0.00", CultureInfo.InvariantCulture) + " m/s";
                }

                Say(g, right, rf, rc, box.Right - 16 - Width(g, right, rf), cy - 12);
            }

            List<string> notes = new List<string>();
            int kicks = a.Phases.Count(p => p.Kind == "kick");
            if (kicks > 0)
            {
                notes.Add(string.Format(CultureInfo.InvariantCulture, SwimLang.T("{0} δελφινισμοί"), kicks) + " · " + (double.IsNaN(a.KickRate) ? "–" : a.KickRate.ToString("0.0", CultureInfo.InvariantCulture)) + " Hz");
                if (!double.IsNaN(a.KickRatio))
                    notes.Add(SwimLang.T("upkick / downkick") + " " + a.KickRatio.ToString("0.00", CultureInfo.InvariantCulture));
            }

            List<SwimImuAnalysis.Phase> legs = a.Phases.Where(p => p.Kind == "legs" && !double.IsNaN(p.Mean)).ToList(), arms = a.Phases.Where(p => p.Kind == "arms" && !double.IsNaN(p.Mean)).ToList();
            if (legs.Count > 0 && arms.Count > 0)
                notes.Add(SwimLang.T("ποδιά") + " " + legs.Average(p => p.Mean).ToString("0.00", CultureInfo.InvariantCulture) + " · " + SwimLang.T("χεριά") + " " +
                    arms.Average(p => p.Mean).ToString("0.00", CultureInfo.InvariantCulture) + " m/s");
            if (notes.Count > 0)
                SayWithin(g, string.Join("   ·   ", notes), big ? 15 : 14.5f, 12, SwimTheme.Dim, box.X + 16, box.Bottom - (big ? 26 : 28), box.Width - 32);
        }

        /// <summary>
        /// (2.56.10) A line of text within a width: smaller, down to `least` px, where it would run past it (the note under the panel
        /// of three cameras side by side was cut at its end), cut with «…» only past that.
        /// </summary>
        private static void SayWithin(Graphics g, string text, float size, float least, Color color, float x, float y, float width)
        {
            float s = size;
            Font f = Px(s);
            while (s > least && Width(g, text, f) > width)
            {
                s -= 0.5f;
                f = Px(s);
            }

            string shown = text ?? "";
            if (shown.Length > 0 && Width(g, shown, f) > width)
            {
                while (shown.Length > 1 && Width(g, shown + "…", f) > width)
                    shown = shown.Substring(0, shown.Length - 1);
                shown = shown.TrimEnd() + "…";
            }

            Say(g, shown, f, color, x, y + (size - s) * 0.8f);
        }

        /// <summary>(2.55.7) A tick (✓) drawn: two strokes from the top left of a box of size s.</summary>
        private static void Tick(Graphics g, float x, float y, float s, Color color)
        {
            using (Pen pen = new Pen(color, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(x, y + s * 0.55f), new PointF(x + s * 0.38f, y + s * 0.9f), new PointF(x + s, y + s * 0.1f) });
        }

        /// <summary>
        /// (2.55.7) The speed known (tied to the clicks): its band, its line to the last distance clicked (after it the sensor alone does not
        /// know it), the clicks on it, the strokes on its axis.
        /// </summary>
        private void DrawSpeed(Graphics g, RectangleF box, bool big)
        {
            double end = !double.IsNaN(a.KnownTo) ? a.KnownTo + 0.02 : double.MaxValue;
            double top = 0;
            for (int i = 0; i < a.T.Length && a.T[i] <= end; i++)
            {
                if (a.T[i] >= a.Motion)
                    top = Math.Max(top, a.Speed[i]);
            }

            // (2.56.8) The others with their speed known (their clicks), to their last distance clicked.
            List<SwimSensorOther> known = others.Where(o => o.A.SpeedKnown).ToList();
            foreach (SwimSensorOther o in known)
            {
                double oend = !double.IsNaN(o.A.KnownTo) ? o.A.KnownTo + 0.02 : double.MaxValue;
                for (int i = 0; i < o.A.T.Length && o.A.T[i] <= oend; i++)
                {
                    if (o.A.T[i] >= o.A.Motion)
                        top = Math.Max(top, o.A.Speed[i]);
                }
            }

            top = Math.Max(3, Math.Ceiling(top + 0.5));
            // (2.56.13) The speed as it is: no «η σκιά: η ακρίβεια ±» and no band around it.
            speed = ChartStill(g, box, SwimLang.T("Ταχύτητα"), "m/s",
                null, 0, top, 1, v => v.ToString("0", CultureInfo.InvariantCulture), false, big, true);
            List<PointF> curve = new List<PointF>();
            for (int i = 0; i < a.T.Length && a.T[i] <= end; i += 2)
            {
                double t = VideoAt(a.T[i]);
                if (t < 0 || t > length)
                    continue;

                curve.Add(new PointF(speed.X(t), speed.Y(a.Speed[i])));
            }

            foreach (SwimSensorOther o in known)
            {
                SwimSensorOther oo = o;
                double oend = !double.IsNaN(oo.A.KnownTo) ? oo.A.KnownTo + 0.02 : double.MaxValue;
                SwimSensorDay.Thin(g, OtherPoints(speed, oo, i => oo.A.Speed[i], oend), oo.Color, big ? 2.6f : 2f);
            }

            Curve(g, curve, others.Count > 0 ? SwimTheme.Accent : SwimTheme.AccentPale, big ? 3.5f : 2, true, speed.Area.Bottom);
            Strokes(g, speed, big, end);
            // (2.56.22) The highest, the mean and the lowest on the axis, as in the window of the sensor and in the PDF.
            AxisValues(g, speed, a.MaxSpeed, a.MeanSpeed, a.MinSpeed, big, Color.FromArgb(9, 17, 29));
        }

        /// <summary>
        /// (2.55.7) Without a click: how the speed changes at each moment (m/s²: over 0 it gains, under 0 it loses), its gains green and its
        /// losses amber from the 0 to the line; the cursor on it as on the speed. (2.56.14) Its plot given back: the main chart without a
        /// speed, else under the speed; the unit short in a low card.
        /// </summary>
        private SwimPlot DrawChange(Graphics g, RectangleF box, bool big)
        {
            double top = 10;
            List<KeyValuePair<double, double>> values = new List<KeyValuePair<double, double>>();
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = VideoAt(a.T[i]);
                if (t < 0 || t > length)
                    continue;

                double c = a.ChangeAt(a.T[i]);
                if (double.IsNaN(c))
                    continue;

                values.Add(new KeyValuePair<double, double>(t, c));
                top = Math.Max(top, Math.Abs(c));
            }

            top = Math.Ceiling(top / 10) * 10;
            bool low = box.Height < 200;
            SwimPlot p = ChartStill(g, box, SwimLang.T("Μεταβολή ταχύτητας"), low ? "m/s²" : "m/s²  ·  " + SwimLang.T("πάνω από το 0 κερδίζει, κάτω χάνει"),
                null, -top, top, low ? top : (top > 30 ? 20 : 10), v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true, big, false);
            float y0 = p.Y(0);
            using (Pen gain = new Pen(Color.FromArgb(150, SwimTheme.Green), big ? 3f : 2f))
            using (Pen loss = new Pen(Color.FromArgb(150, SwimTheme.Amber), big ? 3f : 2f))
            {
                foreach (KeyValuePair<double, double> v in values)
                {
                    float x = p.X(v.Key), y = p.Y(v.Value);
                    if (Math.Abs(y - y0) >= 1)
                        g.DrawLine(v.Value >= 0 ? gain : loss, x, y0, x, y);
                }
            }

            foreach (SwimSensorOther o in others)
            {
                SwimSensorOther oo = o;
                SwimSensorDay.Thin(g, OtherPoints(p, oo, i => oo.A.ChangeAt(oo.A.T[i]), double.MaxValue), oo.Color, big ? 2.2f : 1.8f);
            }

            Curve(g, values.Select(v => new PointF(p.X(v.Key), p.Y(v.Value))).ToList(), others.Count > 0 ? SwimTheme.Accent : SwimTheme.AccentPale, big ? 2.5f : 2, false, 0);
            Strokes(g, p, big, double.MaxValue);
            return p;
        }

        /// <summary>
        /// (2.56.14) The times of the attempt shown large: {label, value, "1" when the sensor alone gives it}. A turn: −5 → +15 m and the
        /// wall (its 0) → +15 m from its clicks; else the 15 m, and the 25 m of a swim to the wall (its click, else the touch the sensor
        /// felt).
        /// </summary>
        private List<string[]> TimeTiles()
        {
            List<string[]> tiles = new List<string[]>();
            if (turnClicks != null)
            {
                double m5 = turnClicks.TimeAt(-5), w0 = turnClicks.TimeAt(0), p15 = turnClicks.TimeAt(15);
                tiles.Add(new[] { SwimLang.T("−5 → +15 μ."), !double.IsNaN(m5) && !double.IsNaN(p15) && p15 > m5 ? (p15 - m5).ToString("0.00", CultureInfo.InvariantCulture) : "—", "" });
                tiles.Add(new[] { SwimLang.T("Τοίχος → +15 μ."), !double.IsNaN(w0) && !double.IsNaN(p15) && p15 > w0 ? (p15 - w0).ToString("0.00", CultureInfo.InvariantCulture) : "—", "" });
                return tiles;
            }

            double at15 = SplitAt(15), at25 = SplitAt(25);
            bool to25 = !startKind || !double.IsNaN(at25);
            string label15 = to25 ? (fromHorn ? SwimLang.T("Σήμα → 15 μ.") : SwimLang.T("Κίνηση → 15 μ.")) : (fromHorn ? SwimLang.T("Σήμα → 15 μ. (κεφάλι)") : SwimLang.T("Κίνηση → 15 μ. (κεφάλι)"));
            tiles.Add(new[] { label15, !double.IsNaN(at15) ? (at15 - zero).ToString("0.00", CultureInfo.InvariantCulture) : "—", "" });
            if (to25)
            {
                string label25 = fromHorn ? SwimLang.T("Σήμα → 25 μ.") : SwimLang.T("Κίνηση → 25 μ.");
                if (!double.IsNaN(at25))
                    tiles.Add(new[] { label25, (at25 - zero).ToString("0.00", CultureInfo.InvariantCulture), "" });
                else if (!double.IsNaN(a.Touch))
                    tiles.Add(new[] { label25, (a.Touch - zero).ToString("0.0", CultureInfo.InvariantCulture), "1" });
                else
                    tiles.Add(new[] { label25, "—", "" });
            }

            return tiles;
        }

        /// <summary>(2.56.14) The time of a distance clicked on the clock of the sensor (NaN: not clicked).</summary>
        private double SplitAt(int metres)
        {
            foreach (KeyValuePair<int, double> s in splits)
            {
                if (s.Key == metres)
                    return s.Value;
            }

            return double.NaN;
        }

        private static Font TileNumber(bool large)
        {
            return Px(large ? 52 : 44, FontStyle.Bold);
        }

        /// <summary>(2.56.14) The width the times take (their frames and the gaps between them).</summary>
        private static float TilesWidth(Graphics g, List<string[]> tiles, bool large)
        {
            float w = 0;
            foreach (string[] t in tiles)
                w += TileWidth(g, t, large) + 12;
            return Math.Max(0, w - 12);
        }

        private static float TileWidth(Graphics g, string[] t, bool large)
        {
            Font lf = Px(13f, FontStyle.Bold), uf = Px(large ? 26 : 22);
            string shown = (t[2] == "1" ? "≈ " : "") + t[1];
            return Math.Max(SwimTheme.TrackedWidth(g, SwimLang.Upper(t[0]), lf, 0.1f), Width(g, shown, TileNumber(large)) + 6 + Width(g, "s", uf)) + 32;
        }

        /// <summary>(2.56.14) The times in amber frames from `right` leftwards: the label above, the number large and bold.</summary>
        private static void DrawTiles(Graphics g, List<string[]> tiles, float right, float top, bool large)
        {
            Font nf = TileNumber(large), uf = Px(large ? 26 : 22), lf = Px(13f, FontStyle.Bold);
            float h = large ? 96 : 84, x = right;
            for (int k = tiles.Count - 1; k >= 0; k--)
            {
                string[] t = tiles[k];
                bool none = t[1] == "—";
                string shown = (t[2] == "1" ? "≈ " : "") + t[1];
                float w = TileWidth(g, t, large);
                RectangleF r = new RectangleF(x - w, top, w, h);
                Card(g, r, Color.FromArgb(26, 20, 6), none ? Color.FromArgb(107, 83, 32) : SwimTheme.Amber, 2f);
                using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                    SwimTheme.Tracked(g, SwimLang.Upper(t[0]), lf, amber, r.X + 16, r.Y + 10, 0.1f);
                float sx = r.Right - 16 - Width(g, "s", uf);
                float vw = Width(g, shown, nf);
                Say(g, shown, nf, none ? SwimTheme.Faint : SwimTheme.Text, none ? r.Right - 16 - vw : sx - 6 - vw, r.Y + h - (large ? 66 : 58));
                if (!none)
                    Say(g, "s", uf, SwimTheme.Dim, sx, r.Y + h - (large ? 38 : 33));
                x = r.X - 12;
            }
        }

        /// <summary>The arm strokes as ticks on the axis of a chart, to a time of the sensor.</summary>
        private void Strokes(Graphics g, SwimPlot p, bool big, double end)
        {
            using (Pen stroke = new Pen(SwimTheme.Amber, big ? 2.5f : 2))
            {
                foreach (double s in a.Strokes)
                {
                    double t = VideoAt(s);
                    if (t >= 0 && t <= length && s <= end)
                        g.DrawLine(stroke, p.X(t), p.Area.Bottom - (big ? 9 : 6), p.X(t), p.Area.Bottom);
                }
            }
        }

        /// <summary>The roll of the pelvis (left +, right −) on the time of the video. (2.56.14) No lines of the distances on a low card.</summary>
        private void DrawRoll(Graphics g, RectangleF box, bool big)
        {
            bool splitsOn = !big && box.Height >= 140;
            string rollLegend = !double.IsNaN(a.RollLeft) && !double.IsNaN(a.RollRight) ? SwimLang.T("αριστερά") + " " + Math.Round(a.RollLeft).ToString(CultureInfo.InvariantCulture) + "°  ·  " + SwimLang.T("δεξιά") + " " + Math.Round(a.RollRight).ToString(CultureInfo.InvariantCulture) + "°" : null;
            roll = ChartStill(g, box, big ? SwimLang.T("ΡΟΛΑΡΙΣΜΑ") : SwimLang.T("Ρολάρισμα λεκάνης"), "°", rollLegend, -50, 50, 50,
                v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true, big, splitsOn);
            foreach (SwimSensorOther o in others)
            {
                SwimSensorOther oo = o;
                SwimSensorDay.Thin(g, OtherPoints(roll, oo, i => oo.A.Roll[i], double.MaxValue), oo.Color, big ? 2.2f : 1.8f);
            }

            Curve(g, Points(roll, a.Roll), others.Count > 0 ? SwimTheme.Accent : SwimTheme.AccentPale, big ? 2.5f : 2, false, 0);
        }

        /// <summary>
        /// (2.55.7) The path of the hips from the side: their height from the signal (cm). Known (tied to the clicks): on the distance
        /// they went (m, to the last distance clicked); else on the time of the video. Its cursor follows the moment (DrawMoment).
        /// </summary>
        private void DrawPath(Graphics g, RectangleF box)
        {
            int n = a.T.Length;
            double low = -50, high = 50, far = 1;
            bool known = a.SpeedKnown && a.Height.Length == n && a.Distance.Length == n;
            double end = known && !double.IsNaN(a.KnownTo) ? a.KnownTo : double.MaxValue;
            for (int i = 0; i < n && i < a.Height.Length; i++)
            {
                if (double.IsNaN(a.Height[i]) || a.T[i] > end)
                    continue;

                low = Math.Min(low, a.Height[i] * 100);
                high = Math.Max(high, a.Height[i] * 100);
                if (known)
                    far = Math.Max(far, a.Distance[i]);
            }

            // (2.56.8) The others on the same scale: on the distance those with their speed known (when this one is), else on the time.
            List<SwimSensorOther> drawn = others.Where(o => o.A.Height.Length == o.A.T.Length && (!known || (o.A.SpeedKnown && o.A.Distance.Length == o.A.T.Length))).ToList();
            foreach (SwimSensorOther o in drawn)
            {
                double oend = known && !double.IsNaN(o.A.KnownTo) ? o.A.KnownTo : double.MaxValue;
                for (int i = 0; i < o.A.T.Length; i++)
                {
                    if (double.IsNaN(o.A.Height[i]) || o.A.T[i] > oend)
                        continue;

                    low = Math.Min(low, o.A.Height[i] * 100);
                    high = Math.Max(high, o.A.Height[i] * 100);
                    if (known)
                        far = Math.Max(far, o.A.Distance[i]);
                }
            }

            low = Math.Floor(low / 50) * 50;
            high = Math.Ceiling(high / 50) * 50;
            string deepest = !double.IsNaN(a.Deepest) ? SwimLang.T("βαθύτερα") + " " + (a.Deepest * 100).ToString("0", CultureInfo.InvariantCulture) + " cm" : null;
            // (2.56.11) 0: the surface of the water (the path from it), else the hips at the signal. (2.56.12) Short enough to be read
            // whole in the card at its size (the longer one was cut with «…»).
            bool surfaceZero = !double.IsNaN(a.SignalHeight);
            string unitText = surfaceZero ? SwimLang.T("cm · 0: η επιφάνεια του νερού") :
                (known ? SwimLang.T("βάθος (cm) στην απόσταση (m)") : SwimLang.T("βάθος, cm"));
            path = ChartStill(g, box, SwimLang.T("ΤΡΟΧΙΑ ΙΣΧΙΟΥ"), unitText, deepest, low, high, 50,
                v => v > 0 ? "+" + v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture), true, true, false);
            pathOnDistance = known;
            if (!known)
            {
                foreach (SwimSensorOther o in drawn)
                {
                    SwimSensorOther oo = o;
                    SwimSensorDay.Thin(g, OtherPoints(path, oo, i => oo.A.Height[i] * 100, double.MaxValue), oo.Color, 2f);
                }

                Lines(g, path, a.Height, 100, others.Count > 0 ? SwimTheme.Accent : SwimTheme.AccentPale, 2.5f);
                return;
            }

            // On the distance: the axis of the metres under it.
            far = Math.Ceiling(far / 5) * 5;
            path.T0 = 0;
            path.T1 = far;
            Font f = Px(15);
            for (double m = 0; m <= far + 1e-9; m += 5)
            {
                string s = m.ToString("0", CultureInfo.InvariantCulture);
                Say(g, s, f, SwimTheme.Dim, path.X(m) - Width(g, s, f) / 2, path.Area.Bottom + 3);
            }

            foreach (SwimSensorOther o in drawn)
            {
                double oend = !double.IsNaN(o.A.KnownTo) ? o.A.KnownTo : double.MaxValue;
                List<PointF> opts = new List<PointF>();
                for (int i = 0; i < o.A.T.Length && o.A.T[i] <= oend; i += 2)
                {
                    if (!double.IsNaN(o.A.Height[i]) && o.A.T[i] >= o.A.Motion)
                        opts.Add(new PointF(path.X(o.A.Distance[i]), path.Y(o.A.Height[i] * 100)));
                }

                SwimSensorDay.Thin(g, opts, o.Color, 2f);
            }

            List<PointF> pts = new List<PointF>();
            for (int i = 0; i < n && a.T[i] <= end; i += 2)
            {
                if (!double.IsNaN(a.Height[i]) && a.T[i] >= a.Motion)
                    pts.Add(new PointF(path.X(a.Distance[i]), path.Y(a.Height[i] * 100)));
            }

            Curve(g, pts, others.Count > 0 ? SwimTheme.Accent : SwimTheme.AccentPale, 2.5f, false, 0);
        }

        private List<PointF> Points(SwimPlot p, double[] y)
        {
            List<PointF> pts = new List<PointF>();
            for (int i = 0; i < a.T.Length && i < y.Length; i += 2)
            {
                double t = VideoAt(a.T[i]);
                if (t >= 0 && t <= length && !double.IsNaN(y[i]))
                    pts.Add(new PointF(p.X(t), p.Y(y[i])));
            }

            return pts;
        }

        /// <summary>A series with gaps (NaN): one line for each part.</summary>
        private void Lines(Graphics g, SwimPlot p, double[] y, double factor, Color color, float width)
        {
            List<PointF> part = new List<PointF>();
            using (Pen pen = new Pen(color, width) { LineJoin = LineJoin.Round })
            {
                for (int i = 0; i < a.T.Length && i < y.Length; i += 2)
                {
                    double t = VideoAt(a.T[i]);
                    bool inside = t >= 0 && t <= length && !double.IsNaN(y[i]);
                    if (inside)
                        part.Add(new PointF(p.X(t), p.Y(y[i] * factor)));
                    if ((!inside || i + 2 >= a.T.Length) && part.Count > 1)
                        g.DrawLines(pen, part.ToArray());
                    if (!inside)
                        part.Clear();
                }
            }
        }

        /// <summary>
        /// A chart of the panel: its card, its name, unit and legend, the lines of its values and the distances of the swim. (2.55.6) big:
        /// larger names and values (two cameras one over the other); splits: the distances on it (not on the small charts side by side).
        /// </summary>
        private SwimPlot ChartStill(Graphics g, RectangleF box, string title, string unit, string right, double v0, double v1, double step, Func<double, string> format, bool zeroLine,
            bool big = false, bool splitsToo = true)
        {
            Card(g, box, Color.FromArgb(9, 17, 29), Color.FromArgb(30, 60, 80));
            string caps = SwimLang.Upper(title);
            // (2.56.8) Larger: the name, the unit, the value on the right and the numbers of the axis.
            Font tf = Px(big ? 22 : 19, FontStyle.Bold);
            using (SolidBrush amber = new SolidBrush(SwimTheme.Amber))
                SwimTheme.Tracked(g, caps, tf, amber, box.X + 16, box.Y + 10, 0.12f);
            float ux = box.X + 16 + SwimTheme.TrackedWidth(g, caps, tf, 0.12f) + 12;
            // (2.56.9) The unit within the card: smaller where it would run out of it (12 px at least), cut with «…» only past that.
            float usize = big ? 17 : 15.5f, uroom = box.Right - 16 - ux;
            Font uf = Px(usize);
            string unitShown = unit ?? "";
            while (unitShown.Length > 0 && Width(g, unitShown, uf) > uroom && usize > 12)
            {
                usize -= 0.5f;
                uf = Px(usize);
            }

            if (unitShown.Length > 0 && Width(g, unitShown, uf) > uroom)
            {
                while (unitShown.Length > 1 && Width(g, unitShown + "…", uf) > uroom)
                    unitShown = unitShown.Substring(0, unitShown.Length - 1);
                unitShown = unitShown.TrimEnd() + "…";
            }

            Say(g, unitShown, uf, SwimTheme.Dim, ux, box.Y + (big ? 14 : 12) + ((big ? 17 : 15.5f) - usize) * 0.8f);
            if (!string.IsNullOrEmpty(right))
            {
                // (2.55.7) The value on the right only where it does not run into the unit (a narrow chart: what it is comes first).
                Font rf = Px(big ? 17 : 15.5f, FontStyle.Bold);
                float rx = box.Right - 16 - Width(g, right, rf);
                if (unitShown.Length == 0 || rx >= ux + Width(g, unitShown, uf) + 10)
                    Say(g, right, rf, SwimTheme.Text, rx, box.Y + (big ? 14 : 12));
            }

            SwimPlot p = new SwimPlot { Area = new RectangleF(box.X + 58, box.Y + (big ? 52 : 46), box.Width - 74, box.Height - (big ? 76 : 64)), T0 = 0, T1 = length, V0 = v0, V1 = v1 };
            Font sf = Px(big ? 16 : 14.5f);
            using (Pen grid = new Pen(SwimTheme.GridLine))
            using (Pen zero0 = new Pen(Color.FromArgb(40, 90, 110)))
            {
                for (double v = v0; v <= v1 + 1e-9; v += step)
                {
                    float y = p.Y(v);
                    g.DrawLine(zeroLine && Math.Abs(v) < 1e-9 ? zero0 : grid, p.Area.Left, y, p.Area.Right, y);
                    string s = format(v);
                    Say(g, s, sf, SwimTheme.Dim, p.Area.Left - 8 - Width(g, s, sf), y - 10);
                }
            }

            // The distances of the swim under the chart (≈), the events as dashed lines.
            foreach (KeyValuePair<int, double> d in splits)
            {
                if (double.IsNaN(d.Value) || !splitsToo)
                    continue;

                double t = VideoAt(d.Value);
                if (t < 0 || t > length)
                    continue;

                float x = p.X(t);
                using (Pen line = new Pen(Color.FromArgb(170, SwimTheme.Amber), big ? 1.5f : 1f))
                    g.DrawLine(line, x, p.Area.Top, x, p.Area.Bottom);
                string s = d.Key.ToString(CultureInfo.InvariantCulture) + " m";
                Font f = Px(big ? 15 : 13.5f, FontStyle.Bold);
                Say(g, s, f, SwimTheme.Amber, x + 4, p.Area.Top + 2);
            }

            return p;
        }
        #endregion

        #region The moment
        private void DrawMoment(Graphics g, double t)
        {
            TogetherLayout l = Layout;
            if (l.Timeline.Height >= 40)
            {
                RectangleF track = Track(l.Timeline);
                float x = TimeX(track, t);
                RectangleF done = new RectangleF(track.X, track.Y, Math.Max(0, x - track.X), track.Height);
                using (SolidBrush accent = new SolidBrush(SwimTheme.Accent))
                    g.FillRectangle(accent, done);
                float knob = l.Stacked ? 10 : 8;
                using (SolidBrush white = new SolidBrush(SwimTheme.Text))
                using (Pen ring = new Pen(SwimTheme.Accent, 2))
                {
                    g.FillEllipse(white, x - knob, track.Y + track.Height / 2 - knob, 2 * knob, 2 * knob);
                    g.DrawEllipse(ring, x - knob, track.Y + track.Height / 2 - knob, 2 * knob, 2 * knob);
                }

                string now = a != null ? (SensorAt(t) - zero).ToString("0.00", CultureInfo.InvariantCulture) + " s" : t.ToString("0.00", CultureInfo.InvariantCulture) + " s";
                if (l.Stacked)
                    Say(g, now, Light(32), SwimTheme.Text, l.Timeline.X + 20, track.Y + track.Height / 2 - 21);
                else
                    Say(g, now, Px(19), SwimTheme.Dim, l.Timeline.X + 20, track.Y - 12);
            }

            if (a == null)
                return;

            double s = SensorAt(t);
            // (2.55.7) The speed and the distance known (tied to the clicks) to the last distance clicked: after it they are not measured
            // (a start: after its 15 m). Not known: the change of the speed in the place of the speed, no distance.
            bool known = a.SpeedKnown;
            bool over = known && !double.IsNaN(a.KnownTo) && s > a.KnownTo + 0.02;
            double v = a.SpeedAt(s), r = a.RollAt(s), h = a.HeaveAt(s), dist = SwimImuAnalysis.Interp(a.T, a.Distance, over ? a.KnownTo : s) + headOffset;
            double change0 = a.ChangeAt(s);
            bool moving = s >= a.Motion;

            // (2.56.24) With the phases: the phase of the moment and its mean in the place of the roll.
            bool phased = known && a.Phases.Count > 0;
            SwimImuAnalysis.Phase phaseNow = phased ? a.Phases.LastOrDefault(p => p.From <= s) : null;
            if (phaseNow != null && s > phaseNow.To + 0.05)
                phaseNow = null;

            // (2.56.14) No value of the hips (their path is not shown).
            // The values of the moment over the first camera.
            RectangleF hud = l.Values;
            string[][] items =
            {
                new[] { SwimLang.T("ΧΡΟΝΟΣ"), (s - zero).ToString("0.00", CultureInfo.InvariantCulture), "s" },
                known
                    ? new[] { SwimLang.T("ΑΠΟΣΤΑΣΗ"), moving ? Math.Max(0, dist).ToString("0.0", CultureInfo.InvariantCulture) : "0.0", "m" }
                    : new[] { SwimLang.T("ΑΠΟΣΤΑΣΗ"), "—", "" },
                known
                    ? new[] { SwimLang.T("ΤΑΧΥΤΗΤΑ"), over ? "—" : moving ? Math.Max(0, v).ToString("0.00", CultureInfo.InvariantCulture) : "0.00", over ? "" : "m/s" }
                    : new[] { SwimLang.T("ΜΕΤΑΒΟΛΗ"), double.IsNaN(change0) ? "–" : change0.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture), "m/s²" },
                new[] { SwimLang.T("ΡΟΛΑΡΙΣΜΑ"), double.IsNaN(r) ? "–" : Math.Abs(r).ToString("0", CultureInfo.InvariantCulture) + "°", r > 2 ? SwimLang.T("αριστερά") : r < -2 ? SwimLang.T("δεξιά") : "" }
            };

            float x0 = hud.X + 18, w = (hud.Width - 36) / items.Length;
            bool large = l.Stacked;
            for (int k = 0; k < items.Length; k++)
            {
                float x = x0 + k * w;
                if (phased && k == items.Length - 1)
                {
                    // (2.56.24) The phase: its name (smaller where it would run past its column), its mean under it.
                    using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                        SwimTheme.Tracked(g, SwimLang.T("ΦΑΣΗ"), Px(large ? 16 : 15, FontStyle.Bold), dim, x, hud.Y + 12, 0.12f);
                    string name = phaseNow != null ? phaseNow.Name : "–";
                    float size = large ? 34 : 28;
                    Font pf = Px(size, FontStyle.Bold);
                    float room = Math.Max(60, hud.Right - 12 - x);
                    while (size > 16 && Width(g, name, pf) > room)
                    {
                        size -= 1;
                        pf = Px(size, FontStyle.Bold);
                    }

                    Say(g, name, pf, SwimTheme.Text, x, hud.Y + (large ? 44 : 38));
                    if (phaseNow != null && !double.IsNaN(phaseNow.Mean))
                        Say(g, SwimLang.T("μέση") + " " + phaseNow.Mean.ToString("0.00", CultureInfo.InvariantCulture) + " m/s", Px(large ? 17 : 15), SwimTheme.Dim, x, hud.Y + (large ? 92 : 78));
                    continue;
                }

                using (SolidBrush dim = new SolidBrush(SwimTheme.Dim))
                    SwimTheme.Tracked(g, items[k][0], Px(large ? 16 : 15, FontStyle.Bold), dim, x, hud.Y + 12, 0.12f);
                if (!large)
                {
                    // (2.56.8) Larger.
                    Font vf = Light(42);
                    Say(g, items[k][1], vf, SwimTheme.Text, x, hud.Y + 34);
                    if (items[k][2].Length > 0)
                    {
                        // (2.55.7) A long unit under the value when it does not fit beside it (inside the box).
                        Font sf = Px(16);
                        float sx = x + Width(g, items[k][1], vf) + 4;
                        if (sx + Width(g, items[k][2], sf) <= Math.Min(x + w + 6, hud.Right - 8))
                            Say(g, items[k][2], sf, SwimTheme.Dim, sx, hud.Y + 64);
                        else
                            Say(g, items[k][2], Px(14), SwimTheme.Dim, x, hud.Y + 94);
                    }

                    continue;
                }

                // (2.55.6) Larger, the speed the largest and in the colour of its curve; a long unit under the value when it does not fit beside it.
                // (2.56.8) Larger still.
                bool lead = k == 2;
                Font lf = Light(lead ? 70 : 54);
                Say(g, items[k][1], lf, lead ? SwimTheme.Accent : SwimTheme.Text, x, hud.Y + (lead ? 28 : 42));
                if (items[k][2].Length == 0)
                    continue;

                Font uf = Px(17);
                float ux = x + Width(g, items[k][1], lf) + 5, uw = Width(g, items[k][2], uf);
                if (ux + uw <= x + w + 6 || k == items.Length - 1 && ux + uw <= hud.Right - 8)
                    Say(g, items[k][2], uf, SwimTheme.Dim, ux, hud.Y + 74);
                else
                    Say(g, items[k][2], Px(15), SwimTheme.Dim, x, hud.Y + 104);
            }

            // (2.56.24) The part of the phases the moment is in, lit.
            if (phased && partRows.Count == phaseParts.Count)
            {
                int lit = -1;
                for (int k = 0; k < phaseParts.Count; k++)
                {
                    if (s >= phaseParts[k].From && s < phaseParts[k].To + (k == phaseParts.Count - 1 ? 0.05 : 0))
                        lit = k;
                }

                if (lit >= 0)
                {
                    using (GraphicsPath rp = SwimTheme.Rounded(partRows[lit], 8))
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(24, SwimTheme.Accent)))
                    using (Pen ring = new Pen(SwimTheme.Accent, 2))
                    {
                        g.FillPath(fill, rp);
                        g.DrawPath(ring, rp);
                    }
                }
            }

            // A line at the moment on each chart, the value of the speed (or of its change) beside it. (2.56.22) The dot of the speed says
            // its time too (from the signal, else from the first movement).
            if (known)
                Cursor(g, speed, t, over ? double.NaN : moving ? Math.Max(0, v) : 0, true, large, "0.00", (s - zero).ToString("0.00", CultureInfo.InvariantCulture) + " s");
            else
                Cursor(g, speed, t, change0, true, large, "+0.0;-0.0;0.0");
            Cursor(g, roll, t, r, false, large);
            Cursor(g, change, t, change0, false, large);
            Cursor(g, hips, t, double.IsNaN(h) ? double.NaN : h * 100, false, large);
            if (path != null)
            {
                double hipsHeight = a.HeightAt(over ? a.KnownTo : s);
                if (!pathOnDistance)
                {
                    Cursor(g, path, t, double.IsNaN(hipsHeight) ? double.NaN : hipsHeight * 100, false, large);
                }
                else if (!double.IsNaN(hipsHeight) && moving)
                {
                    // On the distance: a dot where the hips are.
                    float x = path.X(SwimImuAnalysis.Interp(a.T, a.Distance, over ? a.KnownTo : s)), y = path.Y(hipsHeight * 100);
                    using (SolidBrush halo = new SolidBrush(Color.FromArgb(110, SwimTheme.AccentDark)))
                        g.FillEllipse(halo, x - 13, y - 13, 26, 26);
                    using (SolidBrush dot = new SolidBrush(SwimTheme.Text))
                    using (Pen ring = new Pen(SwimTheme.Accent, 2))
                    {
                        g.FillEllipse(dot, x - 7, y - 7, 14, 14);
                        g.DrawEllipse(ring, x - 7, y - 7, 14, 14);
                    }
                }
            }
        }

        /// <summary>A line at the moment on a chart, a dot at its value; label: the value beside it. (2.55.6) big: thicker, the dot with a halo,
        /// the value larger in a box.</summary>
        private void Cursor(Graphics g, SwimPlot p, double t, double value, bool label, bool big = false, string format = "0.00", string when = null)
        {
            if (p == null || t < 0 || t > length)
                return;

            float x = p.X(t);
            using (Pen line = new Pen(Color.FromArgb(230, 255, 255, 255), big ? 2.5f : 1.5f))
                g.DrawLine(line, x, p.Area.Top, x, p.Area.Bottom);
            if (double.IsNaN(value))
                return;

            float y = p.Y(value), r = big ? (label ? 9 : 6.5f) : 5;
            if (big)
            {
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(110, SwimTheme.AccentDark)))
                    g.FillEllipse(halo, x - r - 6, y - r - 6, 2 * r + 12, 2 * r + 12);
            }

            using (SolidBrush dot = new SolidBrush(SwimTheme.Text))
            using (Pen ring = new Pen(SwimTheme.Accent, 2))
            {
                g.FillEllipse(dot, x - r, y - r, 2 * r, 2 * r);
                g.DrawEllipse(ring, x - r, y - r, 2 * r, 2 * r);
            }

            if (!label)
                return;

            string s = value.ToString(format, CultureInfo.InvariantCulture);
            Font f = Light(big ? 48 : 34);
            float sw = Width(g, s, f);
            // (2.56.22) Its time under the value, smaller (the dot of the speed).
            Font wf = Px(big ? 19 : 15, FontStyle.Bold);
            float ww = string.IsNullOrEmpty(when) ? 0 : Width(g, when, wf);
            if (!big)
            {
                float lw = Math.Max(sw, ww);
                float lx = x + 10 + lw > p.Area.Right ? x - 10 - lw : x + 10;
                float ly = Math.Max(p.Area.Top, y - 46 - (ww > 0 ? 18 : 0));
                Say(g, s, f, SwimTheme.Text, lx, ly);
                if (ww > 0)
                    Say(g, when, wf, SwimTheme.Dim, lx, ly + 40);
                return;
            }

            float bw = Math.Max(sw, ww) + 24, bh = ww > 0 ? 88 : 64;
            float bx = x + 16 + bw > p.Area.Right ? x - 16 - bw : x + 16;
            float by = Math.Max(p.Area.Top, y - bh - 14);
            Card(g, new RectangleF(bx, by, bw, bh), Color.FromArgb(235, 3, 14, 23), SwimTheme.Accent, 1.5f);
            Say(g, s, f, SwimTheme.Text, bx + 12, by + 4);
            if (ww > 0)
                Say(g, when, wf, SwimTheme.Dim, bx + 12, by + 60);
        }
        #endregion
    }
}
