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
using System.Net;
using System.Text;
using System.Threading;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The PDF of an attempt (mockups P3 – P5), made beside its video «all together»: 1. the attempt (its values, its speed,
    /// the path of the hips from the side, each 5 m, the roll of each cycle, its phases); 2. the technique in pictures (the moments the
    /// sensor finds, each seen by two cameras at the same time, the mean cycle, the hips from behind); 3. the attempts of the day of the
    /// athlete side by side (when there are more than one). Pages of HTML (A4, 794 × 1123 px) printed by the printer of the reports
    /// (Edge, SwimPdfPrinter). What needs the video is an estimate of the sensor, marked «≈».
    /// </summary>
    public static class SwimSensorReport
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly CultureInfo ci = CultureInfo.InvariantCulture;

        /// <summary>The label of the PDF in the names of the files (in the place of «Όλα μαζί»).</summary>
        public const string FileLabel = "Αναφορά";

        // The colours of paper.
        private const string Ink = "#0e1e2c", Ink2 = "#40505e", Muted = "#808e9b", Rule = "#dee5eb", Acc = "#0080a5", AccPale = "#d6eef5",
            Amb = "#cd780a", AmbPale = "#fdf0dc", Grey = "#78889a", PhaseStart = "#faf4e8", PhaseUnder = "#e8f4fa", AxisLine = "#b9c6d0",
            GainInk = "#1f9d6b";

        #region The data
        /// <summary>One attempt: its analysis by the sensor and the values drawn from it (times in s from its zero).</summary>
        public sealed class Attempt
        {
            public int Number;
            public DateTime Start;
            public SwimImuAnalysis A;

            /// <summary>Time 0 on the clock of the sensor: the horn (FromHorn), else the first movement.</summary>
            public double Zero = double.NaN;
            public bool FromHorn;

            public double Time = double.NaN;
            public double Reaction = double.NaN;
            public double Entry = double.NaN;
            public double Under = double.NaN;
            public double Breakout = double.NaN;
            public double BreakoutAt = double.NaN;
            public double SwimSpeed = double.NaN;
            public double HeadOffset = 1.0;
            public int Strokes;
            public int Kicks;

            /// <summary>≈ When the head reached 5, 10, 15, 20, 25 m (s from 0; NaN: not reached).</summary>
            public double[] Splits = { double.NaN, double.NaN, double.NaN, double.NaN, double.NaN };

            /// <summary>(2.56.15) The distances of Splits clicked on the video (exact: said without «≈»).</summary>
            public bool[] Clicked = new bool[5];

            /// <summary>
            /// (2.56.15) The end of the attempt (s from 0): its touch, else its last distance clicked (a start of 15 m: no touch since
            /// 2.56.11, and then no PDF, 14.12.2026); the metres of it (25: the touch).
            /// </summary>
            public double End = double.NaN;
            public int EndMetres;

            /// <summary>(2.56.15) It ends with a touch of the wall.</summary>
            public bool Touched
            {
                get { return !double.IsNaN(Time); }
            }

            /// <summary>(2.56.15) The time it is measured by: its touch, else the time of its last distance clicked (the 15 m of a start).</summary>
            public double Main
            {
                get { return Touched ? Time : (EndMetres >= 5 && EndMetres <= 20 ? Splits[EndMetres / 5 - 1] : double.NaN); }
            }

            /// <summary>The cycles of the swim: two strokes each (their start and end on the clock of the sensor).</summary>
            public List<double[]> Cycles = new List<double[]>();

            public static Attempt Of(SwimImuAnalysis a, double horn, int number, DateTime start)
            {
                Attempt at = new Attempt { A = a, Number = number, Start = start };
                if (a == null || a.T.Length == 0 || double.IsNaN(a.Motion) || a.Speed.Length != a.T.Length || a.Distance.Length != a.T.Length)
                    return at;

                at.FromHorn = !double.IsNaN(horn) && horn <= a.Motion + 0.5;
                at.Zero = at.FromHorn ? horn : a.Motion;
                at.Time = !double.IsNaN(a.Touch) ? a.Touch - at.Zero : double.NaN;
                at.Reaction = at.FromHorn ? a.Motion - horn : double.NaN;
                at.Entry = !double.IsNaN(a.Entry) ? a.Entry - at.Zero : double.NaN;
                at.Breakout = !double.IsNaN(a.Breakout) ? a.Breakout - at.Zero : double.NaN;
                // Under the water: to the breakout from time 0 (as the window of the sensor and «all together»).
                at.Under = at.Breakout;
                at.HeadOffset = !double.IsNaN(a.HeadOffset) ? a.HeadOffset : 1.0;
                at.BreakoutAt = !double.IsNaN(a.Breakout) ? SwimImuAnalysis.Interp(a.T, a.Distance, a.Breakout) + at.HeadOffset : double.NaN;
                at.Kicks = a.Kicks.Count;
                // (2.56.11) As the window of the sensor: the swim from the breakout (a breaststroke: its first regular cycle) to its end,
                // the speed known to the last click when there is no touch, the clicks as the times of their distances.
                double swimTo = !double.IsNaN(a.SwimTo) ? a.SwimTo : (!double.IsNaN(a.Touch) ? a.Touch : a.T[a.T.Length - 1]);
                double swimFrom = a.SwimStart;
                // (2.56.16) The speed as before (SwimOn); the strokes and the cycles to the last distance clicked (swimTo).
                double swimOn = !double.IsNaN(a.SwimOn) ? a.SwimOn : swimTo;
                double speedTo = a.SpeedKnown && double.IsNaN(a.Touch) && !double.IsNaN(a.KnownTo) ? Math.Min(swimOn, a.KnownTo + 0.3) : swimOn;
                if (!double.IsNaN(swimFrom))
                    at.Strokes = a.Strokes.Count(s => s >= swimFrom - 0.05 && s <= swimTo);

                // ≈ The speed of the swim: from a second after the breakout to its end (as the window of the sensor).
                if (!double.IsNaN(swimFrom) && speedTo - swimFrom > 2)
                {
                    double sum = 0;
                    int count = 0;
                    for (int i = 0; i < a.T.Length; i++)
                    {
                        if (a.T[i] >= swimFrom + 1 && a.T[i] <= speedTo - 0.3)
                        {
                            sum += a.Speed[i];
                            count++;
                        }
                    }

                    if (count > 10)
                        at.SwimSpeed = sum / count;
                }

                // The head at each 5 m: a click of the video where there is one, else ≈ from the curve (short of the last click
                // without a touch).
                int[] metres = { 5, 10, 15, 20, 25 };
                double farthest = a.Anchors.Count > 0 ? a.Anchors.Max(s => s.Value) : 0;
                for (int k = 0; k < metres.Length; k++)
                {
                    int d = metres[k];
                    KeyValuePair<double, double> clicked = a.Anchors.FirstOrDefault(s => Math.Abs(s.Value - d) < 0.01);
                    if (d < 25 && clicked.Key > 0)
                    {
                        at.Splits[k] = clicked.Key - at.Zero;
                        at.Clicked[k] = true;
                        continue;
                    }

                    if (a.SpeedKnown && double.IsNaN(a.Touch) && d >= farthest)
                        continue;

                    for (int i = 1; i < a.T.Length; i++)
                    {
                        if (a.T[i] < a.Motion)
                            continue;

                        double h0 = a.Distance[i - 1] + at.HeadOffset, h1 = a.Distance[i] + at.HeadOffset;
                        if (h0 < d && h1 >= d)
                        {
                            at.Splits[k] = a.T[i - 1] + (d - h0) / Math.Max(1e-9, h1 - h0) * (a.T[i] - a.T[i - 1]) - at.Zero;
                            break;
                        }
                    }
                }

                if (!double.IsNaN(at.Time))
                    at.Splits[4] = at.Time;

                // (2.56.15) The end: the touch, else the last distance clicked (its whole 5 m: a click of the analysis of the technique at
                // 14.8 m is the one of 15 m).
                if (!double.IsNaN(at.Time))
                {
                    at.End = at.Time;
                    at.EndMetres = 25;
                }
                else if (a.SpeedKnown && !double.IsNaN(a.KnownTo) && farthest >= 4)
                {
                    at.EndMetres = Math.Max(5, Math.Min(20, 5 * (int)Math.Round(farthest / 5)));
                    double main = at.Splits[at.EndMetres / 5 - 1], last = a.KnownTo - at.Zero;
                    at.End = !double.IsNaN(main) ? Math.Max(main, last) : last;
                }

                // The cycles: two strokes each (a breaststroke, a butterfly: one), from the first stroke after the breakout.
                if (!double.IsNaN(swimFrom))
                {
                    int step = Math.Max(1, a.PerCycle);
                    List<double> strokes = a.Strokes.Where(s => s >= swimFrom - 0.05 && s <= swimTo - 0.1).ToList();
                    for (int k = 0; k + step < strokes.Count; k += step)
                        at.Cycles.Add(new[] { strokes[k], strokes[k + step] });
                }

                return at;
            }

            public bool Valid
            {
                get { return A != null && !double.IsNaN(Zero); }
            }

            /// <summary>The speed of the sensor at a time of its clock.</summary>
            public double SpeedAt(double t)
            {
                return SwimImuAnalysis.Interp(A.T, A.Speed, t);
            }
        }

        /// <summary>A moment the sensor finds, with its values and the pictures of the cameras at it (label, JPEG; null: none).</summary>
        public sealed class Moment
        {
            public string Title = "";
            public double Time;
            public List<KeyValuePair<string, string>> Values = new List<KeyValuePair<string, string>>();
            public List<KeyValuePair<string, byte[]>> Pictures = new List<KeyValuePair<string, byte[]>>();
        }

        /// <summary>All a report shows.</summary>
        public sealed class Report
        {
            public string Who = "";
            public string Club = "";
            public string What = "";
            public string Equipment = "";
            public string Video = "";
            public string Footer = "";
            public Attempt Current;
            public List<Attempt> Day = new List<Attempt>();
            public List<Moment> Moments = new List<Moment>();
        }
        #endregion

        #region Making it
        /// <summary>Where the PDF goes: beside the video «all together», named as it with «Αναφορά» in the place of «Όλα μαζί».</summary>
        public static string OutputPath(string together)
        {
            string folder = Path.GetDirectoryName(together) ?? "";
            string name = Path.GetFileNameWithoutExtension(together) ?? "report";
            name = name.Contains(SwimTakeTogether.FileLabel) ? name.Replace(SwimTakeTogether.FileLabel, FileLabel) : name + "_" + FileLabel;
            return Path.Combine(folder, name + ".pdf");
        }

        /// <summary>
        /// The PDF of the attempt of a recording made beside its video «all together» (after it): the analysis of its sensor, its views
        /// lined up (Offset from the first) and the time of the sensor at second 0 of the first view. Null when made, else what went
        /// wrong (it is logged; «all together» stands either way).
        /// </summary>
        public static string Make(string ffmpeg, SwimTake take, List<SwimCompositeView> views, SwimImuAnalysis a, double horn, double sensorAtFirst,
            string together, CancellationToken token)
        {
            try
            {
                if (a == null || take == null)
                    return SwimLang.T("χωρίς αισθητήρα");

                // (2.55.7) The report gives the speed and the distances: with the clicks of the analysis only (none taken for granted).
                if (!a.SpeedKnown)
                    return SwimLang.T("χωρίς κλικ αποστάσεων: βγαίνει με τα κλικ της ανάλυσης");

                Attempt current = Attempt.Of(a, horn, 1, take.Start);
                if (!current.Valid || double.IsNaN(current.Main))
                    return SwimLang.T("ο αισθητήρας δεν βρήκε την προσπάθεια");

                Report r = new Report { Current = current };
                Describe(r, take, views);
                r.Day = Day(take, current, token);
                r.Moments = Moments(current);
                foreach (Moment m in r.Moments)
                {
                    token.ThrowIfCancellationRequested();
                    m.Pictures = Pictures(ffmpeg, views, m.Time - sensorAtFirst);
                }

                string html = Html(r);
                SwimPdfPrinter.Result printed = SwimPdfPrinter.Print(html, null, 120);
                if (!printed.Ok)
                {
                    log.ErrorFormat("The PDF of the attempt was not printed: {0}", printed.Error);
                    return printed.Error;
                }

                string output = OutputPath(together);
                string partial = output + ".part";
                File.WriteAllBytes(partial, printed.Pdf);
                if (File.Exists(output))
                    File.Delete(output);
                File.Move(partial, output);
                log.InfoFormat("The PDF of the attempt: {0} pages in {1:0.0} s ({2}).", printed.Pages, printed.Seconds, printed.Method);
                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                log.Error("The PDF of the attempt was not made.", e);
                return e.Message;
            }
        }

        /// <summary>Who, the club, what, and the equipment of a recording.</summary>
        private static void Describe(Report r, SwimTake take, List<SwimCompositeView> views)
        {
            SwimTakeDetails d = take.Details ?? new SwimTakeDetails();
            r.Who = !string.IsNullOrWhiteSpace(d.SwimmerName) ? d.SwimmerName.Trim() : SwimLang.T("Χωρίς αθλητή");
            r.Club = (d.SwimmerClub ?? "").Trim();
            string kind = d.Kind == SwimTakeDetails.KindStart ? SwimLang.T("με εκκίνηση") : d.Kind == SwimTakeDetails.KindTurn ? SwimLang.T("με στροφή") : "";
            r.What = (StyleName(d.Style) + " " + kind).Trim();
            int rate = take.Sensor != null && take.Sensor.Rate > 0 ? take.Sensor.Rate : (int)Math.Round(r.Current.A.Recording != null ? r.Current.A.Recording.Rate : 0);
            r.Equipment = SwimLang.T("Αισθητήρας στη λεκάνη") + (rate > 0 ? ", " + rate.ToString(ci) + " Hz" : "");
            if (views != null && views.Count > 0)
                r.Video = string.Join(" · ", views.Select(v => v.Camera));
            r.Footer = "Kinovea Swim  ·  " + DateTime.Now.ToString("dd.MM.yyyy, HH:mm", ci);
        }

        /// <summary>
        /// The attempts of the day of the athlete with a log of the sensor, by time, up to the current one (it among them). (2.56.15) As
        /// «όλα μαζί» and the window of the sensor take them: of the same kind and style, each read with its own clicks and touch (before:
        /// without them and of any kind, 14.12.2026), numbered as the window numbers them; only the ones measured as the current one (to
        /// the touch, or to the same distance clicked last: the 15 m of a start).
        /// </summary>
        private static List<Attempt> Day(SwimTake take, Attempt current, CancellationToken token)
        {
            List<Attempt> day = new List<Attempt>();
            List<SwimTake> takes = SwimSensorDay.SameAs(take).Where(t => t.Id != take.Id && t.Start < take.Start).OrderBy(t => t.Start).ToList();
            foreach (SwimTake t in takes.Skip(Math.Max(0, takes.Count - 9)))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    List<KeyValuePair<double, double>> marks = SwimTakeTogether.MarksOf(t);
                    double touch = marks != null && marks.Count > 0 && marks[marks.Count - 1].Value > 22 ? marks[marks.Count - 1].Key : double.NaN;
                    double h;
                    string style;
                    SwimImuAnalysis a = SwimSensorDay.Analysis(t.Sensor.Path, t.Details != null ? t.Details.Style : "fs", marks != null && marks.Count > 0 ? marks : null, touch,
                        out h, out style);
                    if (a == null)
                        continue;

                    Attempt at = Attempt.Of(a, h, SwimSensorDay.NumberOf(t), t.Start);
                    if (at.Valid && !double.IsNaN(at.Main) && at.EndMetres == current.EndMetres)
                        day.Add(at);
                }
                catch (Exception e)
                {
                    log.Error("An attempt of the day could not be read for the PDF.", e);
                }
            }

            int number = SwimSensorDay.NumberOf(take);
            current.Number = number > 0 ? number : day.Count + 1;
            day.Add(current);
            return day;
        }

        /// <summary>(2.56.15) The name of the end of an attempt: «Άγγιγμα», else its last distance («15 μ.»).</summary>
        private static string EndName(Attempt at, bool capital)
        {
            if (at.Touched)
                return capital ? SwimLang.T("Άγγιγμα") : SwimLang.T("άγγιγμα");
            return SwimLang.F($"{at.EndMetres} μ.");
        }

        /// <summary>
        /// The moments the sensor finds: the entry (else the first movement), a kick under the water, the fastest and the slowest moment
        /// of a cycle in the middle of the swim; their values.
        /// </summary>
        public static List<Moment> Moments(Attempt at)
        {
            List<Moment> list = new List<Moment>();
            SwimImuAnalysis a = at.A;
            if (!at.Valid)
                return list;

            double entry = !double.IsNaN(a.Entry) ? a.Entry : a.Motion;
            Moment m1 = new Moment { Title = !double.IsNaN(a.Entry) ? SwimLang.T("Είσοδος στο νερό") : SwimLang.T("Η πρώτη κίνηση"), Time = entry };
            m1.Values.Add(Pair(SwimLang.T("ταχύτητα"), Num(at.SpeedAt(entry), "0.00") + " m/s"));
            // (2.56.14) No value of the hips (their path is not shown until it is checked with a video).
            list.Add(m1);

            if (!double.IsNaN(a.Breakout))
            {
                double mid = (entry + a.Breakout) / 2;
                List<double> kicks = a.Kicks.Where(k => k > entry + 0.2 && k < a.Breakout - 0.1).ToList();
                double kick = kicks.Count > 0 ? kicks.OrderBy(k => Math.Abs(k - mid)).First() : mid;
                Moment m2 = new Moment { Title = SwimLang.T("Υποβρύχια") + "  ·  " + (kicks.Count > 0 ? SwimLang.T("κτύπημα") : SwimLang.T("ολίσθηση")), Time = kick };
                m2.Values.Add(Pair(SwimLang.T("ταχύτητα"), Num(at.SpeedAt(kick), "0.00") + " m/s"));
                list.Add(m2);
            }

            // A cycle in the middle of the swim: its fastest and its slowest moment.
            if (at.Cycles.Count > 0)
            {
                double[] c = at.Cycles[at.Cycles.Count / 2];
                int fast = -1, slow = -1;
                for (int i = 0; i < a.T.Length; i++)
                {
                    if (a.T[i] < c[0] || a.T[i] >= c[1])
                        continue;

                    if (fast < 0 || a.Speed[i] > a.Speed[fast])
                        fast = i;
                    if (slow < 0 || a.Speed[i] < a.Speed[slow])
                        slow = i;
                }

                foreach (int i in new[] { fast, slow })
                {
                    if (i < 0)
                        continue;

                    Moment m = new Moment { Title = SwimLang.T("Κύκλος") + "  ·  " + (i == fast ? SwimLang.T("η ταχύτερη στιγμή") : SwimLang.T("η πιο αργή στιγμή")), Time = a.T[i] };
                    m.Values.Add(Pair(SwimLang.T("ταχύτητα"), Num(a.Speed[i], "0.00") + " m/s"));
                    if (a.Roll.Length == a.T.Length)
                        m.Values.Add(Pair(SwimLang.T("ρολάρισμα"), Num(Math.Abs(a.Roll[i]), "0") + "° " + (a.Roll[i] >= 0 ? SwimLang.T("αριστερά") : SwimLang.T("δεξιά"))));
                    list.Add(m);
                }
            }

            return list;
        }

        /// <summary>
        /// The pictures of the first two views (the one over the water first) at a second of the first view: each at its own time
        /// (its Offset), 640 px wide, as JPEG. A view whose picture could not be taken has null.
        /// </summary>
        private static List<KeyValuePair<string, byte[]>> Pictures(string ffmpeg, List<SwimCompositeView> views, double atFirst)
        {
            List<KeyValuePair<string, byte[]>> pictures = new List<KeyValuePair<string, byte[]>>();
            if (views == null || views.Count == 0)
                return pictures;

            List<SwimCompositeView> two = views.OrderBy(v => TogetherLayout.Underwater(v.Camera) ? 1 : 0).Take(2).ToList();
            foreach (SwimCompositeView v in two)
            {
                double t = atFirst + v.Offset;
                byte[] jpeg = null;
                if (!string.IsNullOrEmpty(ffmpeg) && File.Exists(ffmpeg) && t >= 0 && (v.Duration <= 0 || t <= v.Duration))
                    jpeg = Still(ffmpeg, v.Path, t);
                pictures.Add(new KeyValuePair<string, byte[]>(v.Camera, jpeg));
            }

            return pictures;
        }

        /// <summary>The picture of a video at a second, 640 px wide, as JPEG (null: none).</summary>
        public static byte[] Still(string ffmpeg, string video, double t)
        {
            string file = Path.Combine(Path.GetTempPath(), "kinovea-swim-still-" + Guid.NewGuid().ToString("N") + ".jpg");
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(ffmpeg,
                    string.Format(ci, "-hide_banner -nostdin -nostats -loglevel error -y -ss {0:0.000} -i \"{1}\" -frames:v 1 -vf scale=960:-2 -q:v 3 \"{2}\"", t, video, file))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                };

                using (Process p = Process.Start(info))
                {
                    string errors = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(60000))
                    {
                        try { p.Kill(); }
                        catch (Exception) { }
                        return null;
                    }

                    if (p.ExitCode != 0 || !File.Exists(file))
                    {
                        log.DebugFormat("No picture of {0} at {1:0.000} s: {2}", Path.GetFileName(video), t, errors.Trim());
                        return null;
                    }
                }

                byte[] bytes = File.ReadAllBytes(file);
                return bytes.Length > 0 ? bytes : null;
            }
            catch (Exception e)
            {
                log.Error("A picture of a video for the PDF.", e);
                return null;
            }
            finally
            {
                try
                {
                    if (File.Exists(file))
                        File.Delete(file);
                }
                catch (Exception)
                {
                    // A temporary file.
                }
            }
        }
        #endregion

        #region The pages
        // (2.56.17) Everything some 30 % larger (15.12.2026: «να μεγαλώσουν όλα, γραμματοσειρές και οι εικόνες»): five pages or so instead of three.
        private const string Css =
            "@page{size:210mm 297mm;margin:0}*{box-sizing:border-box}html,body{margin:0;padding:0;background:#fff}" +
            "body{font-family:'Inter','Segoe UI',sans-serif;color:#0e1e2c;font-size:13px;line-height:1.35;-webkit-print-color-adjust:exact;print-color-adjust:exact}" +
            ".page{width:794px;height:1123px;position:relative;overflow:hidden;padding:34px 46px 0;page-break-after:always;break-after:page}" +
            ".page:last-child{page-break-after:auto;break-after:auto}" +
            ".kicker{font-size:11px;font-weight:700;letter-spacing:.16em;color:#0080a5}" +
            ".pageno{position:absolute;right:46px;top:34px;font-size:11px;color:#808e9b}" +
            "h1{font-family:'Inter Display','Inter',sans-serif;font-weight:600;font-size:28px;line-height:1.15;margin:8px 0 4px;letter-spacing:-.01em;max-width:430px}" +
            ".sub{font-size:13.5px;color:#40505e;max-width:430px}" +
            ".big{position:absolute;right:46px;top:52px;text-align:right}" +
            ".big b{display:block;font-family:'Inter Display','Inter',sans-serif;font-weight:500;font-size:50px;line-height:1;letter-spacing:-.02em}" +
            ".big b i{font-style:normal;font-size:30px;margin-left:3px}" +
            ".big small{display:block;font-size:11.5px;color:#40505e;margin-top:6px}" +
            ".big.two{display:flex;gap:26px}.big.two b{font-weight:700}.big.one b{font-weight:700}" +
            ".rule{border-top:1.5px solid #dee5eb;margin:16px 0 9px}" +
            ".note{font-size:12.5px;color:#40505e}" +
            ".cols{display:flex;gap:28px;margin-top:14px}.cols>div{flex:1;min-width:0}" +
            ".sec{font-size:10.5px;font-weight:700;letter-spacing:.16em;color:#0080a5;margin:0 0 6px}" +
            ".sec span{font-weight:400;letter-spacing:0;color:#808e9b;margin-left:8px}.sec .e{color:#cd780a}" +
            ".kv{display:flex;justify-content:space-between;align-items:baseline;border-bottom:1px solid #dee5eb;padding:6px 0 5px;font-size:12.5px;color:#40505e;white-space:nowrap}" +
            ".kv b{font-size:18px;font-weight:600;color:#0e1e2c}" +
            ".kv i{font-style:normal;font-size:10.5px;color:#808e9b;margin-left:3px}" +
            ".kv .e{color:#cd780a;font-weight:600;font-size:15px;margin-right:3px}" +
            ".block{margin-top:16px}" +
            "table{border-collapse:collapse;width:100%;font-size:13px}" +
            "th{font-size:10px;font-weight:600;letter-spacing:.12em;color:#808e9b;text-align:right;padding:6px 8px;border-bottom:1px solid #c8d2da;white-space:nowrap}" +
            "th:first-child,td:first-child{text-align:left}" +
            "td{text-align:right;padding:7px 8px;border-bottom:1px solid #dee5eb;white-space:nowrap;font-variant-numeric:tabular-nums}" +
            "table.day{font-size:12px}table.day th{font-size:9px;padding:6px}table.day td{padding:6px}" +
            "th.e{color:#cd780a}tr.cur td{background:#d6eef5;color:#0080a5;font-weight:600}td.best{font-weight:700;color:#0080a5}" +
            ".foot{font-size:10.5px;color:#808e9b;margin-top:5px}" +
            ".row{display:flex;gap:22px;align-items:flex-start}.row>div{min-width:0}" +
            ".pagefoot{position:absolute;left:46px;right:46px;bottom:26px;border-top:1px solid #dee5eb;padding-top:7px;font-size:10.5px;color:#808e9b}" +
            ".how{display:grid;grid-template-columns:205px 1fr;row-gap:5px;font-size:12.5px;color:#40505e}.how b{color:#0e1e2c;font-weight:600}.how .e{color:#cd780a;font-weight:600}" +
            ".moment{margin-top:18px}.mhead{display:flex;align-items:center;gap:14px;flex-wrap:wrap}" +
            ".badge{display:inline-flex;width:24px;height:24px;border-radius:12px;background:#0080a5;color:#fff;font-size:13px;font-weight:700;align-items:center;justify-content:center}" +
            ".mt{font-size:11px;font-weight:700;letter-spacing:.14em;color:#0e1e2c}" +
            ".mbig{font-family:'Inter Display','Inter',sans-serif;font-weight:600;font-size:26px}.mbig i{font-style:normal;font-size:16px;margin-left:2px}" +
            ".mkv{font-size:12.5px;color:#808e9b}.mkv b{color:#0e1e2c;font-weight:600;margin:0 12px 0 4px}" +
            ".shots{display:flex;gap:16px;margin-top:9px}" +
            ".shot{position:relative;flex:1 1 0;min-width:0;max-width:343px;aspect-ratio:16/9;background:#24384a;overflow:hidden;border-radius:3px}" +
            ".shot img{width:100%;height:100%;object-fit:cover;display:block}" +
            ".shot span{position:absolute;left:8px;top:8px;background:rgba(10,20,30,.82);color:#fff;font-size:11px;font-weight:600;padding:3px 8px;border-radius:3px}" +
            ".shot.none{display:flex;align-items:center;justify-content:center;color:#9fb1bf;font-size:12px;text-align:center;padding:0 14px}" +
            ".bul{margin:5px 0 0;padding:0;list-style:none;font-size:13px;color:#0e1e2c}.bul li{margin:4px 0;padding-left:16px;position:relative}" +
            ".bul li:before{content:'';position:absolute;left:1px;top:6px;width:6px;height:6px;background:#0080a5;transform:rotate(45deg)}";

        /// <summary>(2.56.17) How much larger the charts are shown than drawn: their text and lines with them, their layout as before.</summary>
        private const double Grow = 1.32;

        /// <summary>
        /// The pages of a report. (2.56.17) Larger: the attempt on two pages (its values and charts; each 5 m, the roll, the phases), the
        /// pictures three moments a page, the day on one page (on two past six attempts).
        /// </summary>
        public static string Html(Report r)
        {
            int pictures = PicturePages(r), days = r.Day.Count > 1 ? (r.Day.Count > 6 ? 2 : 1) : 0;
            // (2.56.23) The phases on a page of their own (after the numbers), when the speed is known.
            int phases = r.Current != null && r.Current.A != null && r.Current.A.Phases.Count > 0 ? 1 : 0;
            int pages = 2 + phases + pictures + days;
            StringBuilder b = new StringBuilder();
            b.Append("<!DOCTYPE html><html lang=\"el\"><head><meta charset=\"utf-8\"><title>").Append(E(SwimLang.T("Αναφορά προσπάθειας"))).Append("</title><style>")
                .Append(Css).Append("</style></head><body>");
            b.Append(PageAttempt(r, pages));
            b.Append(PageNumbers(r, pages));
            if (phases > 0)
                b.Append(PagePhases(r, 3, pages));
            b.Append(PagesPictures(r, 3 + phases, pages));
            if (days > 0)
                b.Append(PageDay(r, 3 + phases + pictures, pages, days == 2));
            b.Append("</body></html>");
            return b.ToString();
        }

        /// <summary>(2.56.17) The pages of the pictures: three moments a page, the mean cycle after the last where it fits (two moments or fewer on it).</summary>
        private static int PicturePages(Report r)
        {
            int n = r.Moments.Count;
            int pages = Math.Max(1, (n + 2) / 3);
            if (n - 3 * (pages - 1) > 2 && CleanCycles(r.Current).Count > 0)
                pages++;
            return pages;
        }

        private static string Head(int page, int pages, string title, string sub, string big, string bigSmall, string first = null, string firstSmall = null, bool bold = false)
        {
            StringBuilder b = new StringBuilder("<section class=\"page\">");
            b.Append("<div class=\"kicker\">KINOVEA SWIM  ·  ").Append(E(SwimLang.Upper(SwimLang.T("Αναφορά προσπάθειας")))).Append("</div>");
            b.Append("<div class=\"pageno\">").Append(E(string.Format(SwimLang.T("σελίδα {0} / {1}"), page, pages))).Append("</div>");
            b.Append("<h1>").Append(E(title)).Append("</h1><div class=\"sub\">").Append(E(sub)).Append("</div>");
            // (2.56.14) A time before the big one (the 15 m before the 25 m), the two side by side.
            if (!string.IsNullOrEmpty(big) && !string.IsNullOrEmpty(first))
                b.Append("<div class=\"big two\"><div><b>").Append(E(first)).Append("<i>s</i></b><small>").Append(E(firstSmall)).Append("</small></div><div><b>")
                    .Append(E(big)).Append("<i>s</i></b><small>").Append(E(bigSmall)).Append("</small></div></div>");
            else if (!string.IsNullOrEmpty(big))
                b.Append(bold ? "<div class=\"big one\"><b>" : "<div class=\"big\"><b>").Append(E(big)).Append("<i>s</i></b><small>").Append(E(bigSmall)).Append("</small></div>");
            b.Append("<div class=\"rule\"></div>");
            return b.ToString();
        }

        private static string Foot(Report r)
        {
            return "<div class=\"pagefoot\">" + E(r.Footer) + "</div></section>";
        }

        private static string Sec(string title, string rest = null, bool estimate = false)
        {
            string tail = string.IsNullOrEmpty(rest) ? "" : "<span" + (estimate ? " class=\"e\"" : "") + ">" + E(rest) + "</span>";
            return "<div class=\"sec\">" + E(SwimLang.Upper(title)) + tail + "</div>";
        }

        private static string Kv(string label, string value, string unit = null, bool estimate = false, string sub = null)
        {
            bool none = value == "–";
            return "<div class=\"kv\"><span>" + E(label) + "</span><span>" + (estimate && !none ? "<span class=\"e\">≈</span>" : "") + "<b>" + E(value) + "</b>" +
                (!none && !string.IsNullOrEmpty(unit) ? "<i>" + E(unit) + "</i>" : "") + (!none && !string.IsNullOrEmpty(sub) ? "<i>" + E(sub) + "</i>" : "") + "</span></div>";
        }

        private static string Subtitle(Report r, Attempt at, bool time)
        {
            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(r.Club))
                parts.Add(r.Club);
            if (!string.IsNullOrEmpty(r.What))
                parts.Add(r.What);
            parts.Add(string.Format(SwimLang.T("προσπάθεια {0}"), at.Number));
            parts.Add(at.Start.ToString(time ? "dd.MM.yyyy, HH:mm" : "dd.MM.yyyy", ci));
            return string.Join("  ·  ", parts);
        }

        /// <summary>Page 1: the attempt.</summary>
        private static string PageAttempt(Report r, int pages)
        {
            Attempt at = r.Current;
            SwimImuAnalysis a = at.A;
            StringBuilder b = new StringBuilder();
            // (2.56.14) The 15 m and the 25 m (the touch) at the top, large. (2.56.15) Without a touch (a start of 15 m): its last distance
            // clicked alone, bold.
            if (at.Touched)
                b.Append(Head(1, pages, r.Who, Subtitle(r, at, true), Num(at.Time, "0.00"),
                    at.FromHorn ? SwimLang.T("σήμα → 25 μ. (άγγιγμα)") : SwimLang.T("πρώτη κίνηση → 25 μ. (άγγιγμα)"),
                    !double.IsNaN(at.Splits[2]) ? Num(at.Splits[2], "0.00") : null, at.FromHorn ? SwimLang.T("σήμα → 15 μ.") : SwimLang.T("πρώτη κίνηση → 15 μ.")));
            else
                b.Append(Head(1, pages, r.Who, Subtitle(r, at, true), Num(at.Main, "0.00"),
                    at.FromHorn ? SwimLang.F($"σήμα → {at.EndMetres} μ. (κεφάλι)") : SwimLang.F($"πρώτη κίνηση → {at.EndMetres} μ. (κεφάλι)"), null, null, true));
            b.Append("<div class=\"note\">").Append(E(r.Equipment + (r.Video.Length > 0 ? "  ·  " + SwimLang.T("βίντεο") + ": " + r.Video : ""))).Append("</div>");

            string diff = !double.IsNaN(a.RollLeft) && !double.IsNaN(a.RollRight) ? "· " + SwimLang.T("διαφορά") + " " + Num(Math.Abs(Math.Round(a.RollLeft) - Math.Round(a.RollRight)), "0") + "°" : null;
            b.Append("<div class=\"cols\"><div>").Append(Sec(SwimLang.T("Εκκίνηση & υποβρύχια")))
                .Append(Kv(SwimLang.T("Αντίδραση"), Num(at.Reaction, "0.00"), "s"))
                .Append(Kv(SwimLang.T("Είσοδος στο νερό"), Num(at.Entry, "0.00"), "s"))
                .Append(Kv(SwimLang.T("Μέγιστη ταχύτητα"), Num(a.MaxSpeed, "0.00"), "m/s"))
                .Append(Kv(SwimLang.T("Υποβρύχια"), Num(at.Under, "0.00"), "s", false, at.Kicks > 0 ? "· " + at.Kicks.ToString(ci) + " " + SwimLang.T("κτυπήματα") : null))
                .Append(Kv(SwimLang.T("Έξοδος στα"), Num(at.BreakoutAt, "0.0"), "m", true))
                .Append("</div><div>").Append(Sec(SwimLang.T("Κολύμβηση")))
                .Append(Kv(SwimLang.T("Ταχύτητα"), Num(at.SwimSpeed, "0.00"), "m/s"))
                .Append(Kv(SwimLang.T("Συχνότητα"), Num(a.StrokeRate, "0.0"), SwimLang.T("κύκλοι/λεπτό")))
                .Append(Kv(SwimLang.T("Μήκος κύκλου"), Num(a.CycleLength, "0.00"), "m", true))
                .Append(Kv(SwimLang.T("Χεριές"), at.Strokes > 0 ? at.Strokes.ToString(ci) : "–", null, a.PerCycle == 1))
                .Append(Kv(SwimLang.T("Διακύμανση"), Num(a.SpeedVariation, "0"), "%", false, SwimLang.T("μέσα στον κύκλο")))
                .Append("</div><div>").Append(Sec(SwimLang.T("Σώμα"), SwimLang.T("αισθητήρας στη λεκάνη")))
                .Append(Kv(SwimLang.T("Ρολάρισμα αριστερά"), Num(a.RollLeft, "0"), "°"))
                .Append(Kv(SwimLang.T("Ρολάρισμα δεξιά"), Num(a.RollRight, "0"), "°", false, diff))
                .Append("</div></div>");

            // (2.56.13) The speed as it is: no «η σκιά: η ακρίβεια ±», no band, no «≈».
            b.Append("<div class=\"block\">").Append(Sec(SwimLang.T("Ταχύτητα"), "m/s  ·  | " + SwimLang.T("χεριές"))).Append(SpeedChart(at, 532, 242)).Append("</div>");
            // (2.56.14) How the speed changes in the place of the path of the hips.
            b.Append("<div class=\"block\">").Append(Sec(SwimLang.T("Μεταβολή ταχύτητας"), "m/s²  ·  " + SwimLang.T("πάνω από το 0 κερδίζει, κάτω χάνει")))
                .Append(ChangeChart(at, 532, 118)).Append("</div>");
            b.Append(Foot(r));
            return b.ToString();
        }

        /// <summary>(2.56.17) Page 2: each 5 m, the roll in each cycle, the phases, how it was measured (on page 1 before).</summary>
        private static string PageNumbers(Report r, int pages)
        {
            Attempt at = r.Current;
            SwimImuAnalysis a = at.A;
            StringBuilder b = new StringBuilder();
            b.Append(Head(2, pages, r.Who, Subtitle(r, at, true), null, null));
            b.Append("<div class=\"block\" style=\"margin-top:6px\">").Append(Sec(SwimLang.T("Ανά 5 μέτρα"), SwimLang.T("≈ εκτίμηση του αισθητήρα"), true)).Append(FiveMetres(at)).Append("</div>");
            b.Append("<div class=\"block\">").Append(Sec(SwimLang.T("Ρολάρισμα ανά κύκλο"), "°")).Append(RollBars(at, 532, 150)).Append("</div>");
            b.Append("<div class=\"block\">").Append(Sec(SwimLang.T("Οι φάσεις της προσπάθειας"), at.FromHorn ? SwimLang.T("s από το σήμα") : SwimLang.T("s από την πρώτη κίνηση")))
                .Append(PhasesBar(at, 532, 62)).Append("</div>");
            // (2.56.15) The distances clicked on the video said apart (exact); a start of 15 m without «άγγιγμα».
            string clicked = string.Join(" · ", a.Anchors.Select(x => x.Value > 22 ? 25 : (int)Math.Round(x.Value)).Where(m => m > 0).Distinct().OrderBy(m => m)
                .Select(m => m.ToString(ci)));
            b.Append("<div class=\"block\">").Append(Sec(SwimLang.T("Πώς μετρήθηκε"))).Append("<div class=\"how\">")
                .Append("<b>").Append(E(SwimLang.T("Ακριβή, από τον αισθητήρα:"))).Append("</b><span>")
                .Append(E(at.Touched ? SwimLang.T("σήμα, αντίδραση, είσοδος, έξοδος, χεριές, συχνότητα, ρολάρισμα, άγγιγμα.") : SwimLang.T("σήμα, αντίδραση, είσοδος, έξοδος, χεριές, συχνότητα, ρολάρισμα.")))
                .Append("</span>");
            if (clicked.Length > 0)
                b.Append("<b>").Append(E(SwimLang.T("Από το βίντεο:"))).Append("</b><span>").Append(E(SwimLang.F($"{clicked} μ. (τα κλικ των αποστάσεων)."))).Append("</span>");
            b.Append("<span class=\"e\">").Append(E("≈ " + SwimLang.T("Εκτίμηση:"))).Append("</span><span>")
                .Append(E(SwimLang.T("ό,τι είναι ανάμεσα στα κλικ") + ": " + SwimLang.T("η κάμερα κινείται μαζί με τον κολυμβητή."))).Append("</span>");
            if (r.Video.Length > 0)
                b.Append("<b>").Append(E(SwimLang.T("Βίντεο:"))).Append("</b><span>").Append(E(r.Video + "  ·  " + SwimLang.T("το «όλα μαζί» στον φάκελο της προσπάθειας."))).Append("</span>");
            b.Append("</div></div>");
            b.Append(Foot(r));
            return b.ToString();
        }

        /// <summary>
        /// (2.56.23) Page 3: the phases. Against the best other attempt of the day of the same style and distance (else none): how much
        /// faster or slower at its end, and where, in four parts (the start, the glide, under the water, the swim), what each gained or
        /// lost at the same distance of the head (their sum: the difference at the end). Then each phase: its time, its mean, its speed at
        /// its end, its change from the one before; each kick against the swim; the kicks a second and the upkick against the downkick;
        /// a breaststroke the legs and the arms of its cycles.
        /// </summary>
        private static string PagePhases(Report r, int page, int pages)
        {
            Attempt at = r.Current;
            SwimImuAnalysis a = at.A;
            StringBuilder b = new StringBuilder();
            b.Append(Head(page, pages, r.Who, Subtitle(r, at, true), null, null));
            Attempt rival = Rival(r);
            if (rival != null)
            {
                b.Append("<div class=\"block\" style=\"margin-top:6px\">")
                    .Append(Sec(string.Format(ci, SwimLang.T("Σύγκριση με την προσπάθεια {0}"), rival.Number), SwimLang.T("η καλύτερη άλλη της μέρας")))
                    .Append(GainsChart(at, rival, 532)).Append("</div>");
            }

            b.Append("<div class=\"block\"").Append(rival == null ? " style=\"margin-top:6px\"" : "").Append(">")
                .Append(Sec(SwimLang.T("Οι φάσεις"), at.FromHorn ? SwimLang.T("χρόνοι σε s από το σήμα · ταχύτητες σε m/s") : SwimLang.T("χρόνοι σε s από την πρώτη κίνηση · ταχύτητες σε m/s")))
                .Append(PhasesTable(at)).Append("</div>");
            b.Append(Foot(r));
            return b.ToString();
        }

        /// <summary>(2.56.23) The best other attempt of the day of the same style and distance with its speed (its main time the lowest); null when none.</summary>
        private static Attempt Rival(Report r)
        {
            Attempt at = r.Current;
            if (at == null || at.A == null || double.IsNaN(at.Main))
                return null;

            return r.Day.Where(x => x != null && x != at && x.Number != at.Number && x.A != null && x.A.SpeedKnown && x.A.Phases.Count > 0 &&
                    x.A.Style == at.A.Style && x.EndMetres == at.EndMetres && x.Touched == at.Touched && !double.IsNaN(x.Main))
                .OrderBy(x => x.Main).FirstOrDefault();
        }

        /// <summary>
        /// (2.56.23) The comparison drawn: the difference at the end large (green: faster, red: slower), the difference at each 5 m under
        /// it, then each part a line: its name, «κερδίζει» or «χάνει» and how much, a bar from the middle (right: gains, left: loses), its
        /// mean and the other's.
        /// </summary>
        private static string GainsChart(Attempt at, Attempt rival, double w)
        {
            SwimImuAnalysis a = at.A;
            List<KeyValuePair<SwimImuAnalysis.Part, double>> gains = a.GainsOver(at.Zero, at.HeadOffset, rival.A, rival.Zero, rival.HeadOffset);
            List<SwimImuAnalysis.Part> theirs = rival.A.Parts();
            double diff = at.Main - rival.Main;
            const double row = 34;
            double h = 62 + row * gains.Count + 6;
            Svg s = new Svg(w, h);
            bool faster = diff < 0;
            string ink = faster ? GainInk : "#c0392b";
            s.Rect(0, 0, w, 52, faster ? "#e8f7f0" : "#fbecea", 6, ink);
            s.Text(14, 36, Num(Math.Abs(diff), "0.00") + " s", 26, 700, ink);
            string words = (faster ? SwimLang.T("πιο γρήγορη") : SwimLang.T("πιο αργή")) + " " + string.Format(ci, SwimLang.T("στα {0} μ."), at.Touched ? 25 : at.EndMetres);
            s.Text(118, 25, words, 12, 700, Ink);
            List<string> fives = new List<string>();
            for (int k = 0; k < 5; k++)
            {
                if (double.IsNaN(at.Splits[k]) || double.IsNaN(rival.Splits[k]))
                    continue;
                double d = at.Splits[k] - rival.Splits[k];
                fives.Add(string.Format(ci, SwimLang.T("{0} μ."), (k + 1) * 5) + " " + (d <= 0 ? "−" : "+") + Num(Math.Abs(d), "0.00"));
            }

            s.Text(118, 42, string.Join("  ·  ", fives) + "  s", 9, 400, Ink2);
            double left = 150, right = w - 70, mid = (left + right) / 2, top = 0.05;
            foreach (KeyValuePair<SwimImuAnalysis.Part, double> g in gains)
                if (!double.IsNaN(g.Value))
                    top = Math.Max(top, Math.Abs(g.Value));
            double scale = (right - mid) / (top * 1.1);
            for (int k = 0; k < gains.Count; k++)
            {
                SwimImuAnalysis.Part p = gains[k].Key;
                double g = gains[k].Value, y = 62 + k * row;
                SwimImuAnalysis.Part other = theirs.FirstOrDefault(x => x.Kind == p.Kind);
                s.Text(0, y + 12, p.Name, 10.5, 700, Ink);
                s.Text(0, y + 25, SwimLang.T("μέση") + " " + Num(p.Mean, "0.00") + (other != null ? "  ·  " + string.Format(ci, SwimLang.T("Π{0}"), rival.Number) + " " + Num(other.Mean, "0.00") : "") + " m/s", 7.5, 400, Muted);
                s.Rect(left, y + 6, right - left, 10, "#eef2f5", 5);
                s.Line(mid, y + 2, mid, y + 20, "#9fb1bf", 1);
                if (double.IsNaN(g))
                {
                    s.Text(w, y + 15, "–", 10, 700, Muted, "end");
                    continue;
                }

                bool gain = g < 0;
                double len = Math.Abs(g) * scale;
                string col = gain ? GainInk : "#c0392b";
                s.Rect(gain ? mid : mid - len, y + 6, Math.Max(1.5, len), 10, col, 5);
                s.Text(w, y + 15, (gain ? SwimLang.T("κερδίζει") : SwimLang.T("χάνει")) + " " + Num(Math.Abs(g), "0.00") + " s", 9.5, 700, col, "end");
            }

            return s.ToString();
        }

        /// <summary>(2.56.23) Each phase a line; a kick against the mean of the swim; under them the kicks a second and the upkick against the downkick, or the legs and the arms of a breaststroke.</summary>
        private static string PhasesTable(Attempt at)
        {
            SwimImuAnalysis a = at.A;
            SwimImuAnalysis.Phase swim = a.Phases.FirstOrDefault(p => p.Kind == "swim");
            bool kicks = a.Phases.Any(p => p.Kind == "kick");
            StringBuilder b = new StringBuilder("<table><tr>");
            List<string> heads = new List<string> { SwimLang.T("Φάση"), SwimLang.T("Από → ως"), SwimLang.T("Διάρκεια"), SwimLang.T("Μέση"), SwimLang.T("Στο τέλος"), SwimLang.T("Μεταβολή") };
            if (kicks && swim != null)
                heads.Add(string.Format(ci, SwimLang.T("Με την κολύμβηση ({0})"), Num(swim.Mean, "0.00")));
            foreach (string head in heads)
                b.Append("<th>").Append(E(SwimLang.Upper(head))).Append("</th>");
            b.Append("</tr>");
            double previous = double.NaN;
            foreach (SwimImuAnalysis.Phase p in a.Phases)
            {
                string change = double.IsNaN(previous) || double.IsNaN(p.Mean) || previous <= 0 ? "–" : ((p.Mean - previous) / previous * 100).ToString("+0;−0;0", ci) + " %";
                b.Append("<tr><td>").Append(E(p.Name)).Append("</td><td>").Append(E(Num(p.From - at.Zero, "0.00") + " → " + Num(p.To - at.Zero, "0.00")))
                    .Append("</td><td>").Append(E(Num(p.To - p.From, "0.00"))).Append("</td><td><b>").Append(E(Num(p.Mean, "0.00"))).Append("</b></td><td>")
                    .Append(E(Num(p.End, "0.00"))).Append("</td><td>").Append(E(change)).Append("</td>");
                if (kicks && swim != null)
                {
                    string versus = p.Kind != "kick" || double.IsNaN(p.Mean) ? "" : (p.Mean >= swim.Mean ? SwimLang.T("πιο γρήγορα") : SwimLang.T("πιο αργά"));
                    b.Append("<td>").Append(E(versus)).Append("</td>");
                }

                b.Append("</tr>");
                previous = p.Mean;
            }

            b.Append("</table><div class=\"foot\">");
            List<string> notes = new List<string>();
            int count = a.Phases.Count(p => p.Kind == "kick");
            if (count > 0)
            {
                notes.Add(string.Format(ci, SwimLang.T("{0} δελφινισμοί"), count) + "  ·  " + Num(a.KickRate, "0.0") + " Hz");
                if (!double.IsNaN(a.KickRatio))
                    notes.Add(SwimLang.T("upkick / downkick") + " " + Num(a.KickRatio, "0.00") + " (" + SwimLang.T("η ταχύτητα που κέρδισαν: κοντά στο 1 σπρώχνει και το upkick") + ")");
            }

            List<SwimImuAnalysis.Phase> legs = a.Phases.Where(p => p.Kind == "legs" && !double.IsNaN(p.Mean)).ToList(), arms = a.Phases.Where(p => p.Kind == "arms" && !double.IsNaN(p.Mean)).ToList();
            if (legs.Count > 0 && arms.Count > 0)
                notes.Add(SwimLang.T("ποδιά") + " " + Num(legs.Average(p => p.Mean), "0.00") + "  ·  " + SwimLang.T("χεριά") + " " + Num(arms.Average(p => p.Mean), "0.00") + " m/s " + SwimLang.T("(μέσος όρος των κύκλων)"));
            notes.Add(SwimLang.T("μεταβολή: η μέση της φάσης δίπλα στην προηγούμενη"));
            b.Append(E(string.Join("  ·  ", notes))).Append("</div>");
            return b.ToString();
        }

        /// <summary>
        /// Pages 3 (and 4): the moments in pictures, the mean cycle. (2.56.17) Larger: each moment in a row of its own, its pictures side
        /// by side half the width each (before 242 × 136 beside its text), three a page.
        /// </summary>
        private static string PagesPictures(Report r, int first, int pages)
        {
            Attempt at = r.Current;
            StringBuilder b = new StringBuilder();
            List<double[]> cycles = CleanCycles(at);
            int count = PicturePages(r);
            for (int page = 0; page < count; page++)
            {
                b.Append(Head(first + page, pages, SwimLang.T("Η τεχνική σε εικόνες"), r.Who + "  ·  " + Subtitle(r, at, false), null, null));
                if (page == 0)
                    b.Append("<div class=\"note\">").Append(E(SwimLang.T("Οι στιγμές τις βρίσκει μόνος του ο αισθητήρας· οι εικόνες είναι από τις κάμερες της προσπάθειας, την ίδια στιγμή."))).Append("</div>");
                for (int k = 3 * page; k < Math.Min(r.Moments.Count, 3 * page + 3); k++)
                    b.Append(MomentHtml(r.Moments[k], k + 1, at));

                if (page == count - 1 && cycles.Count > 0)
                {
                    // (2.56.14) The mean cycle the whole width (no hips from behind).
                    b.Append("<div class=\"block\" style=\"margin-top:20px\">")
                        .Append(Sec(SwimLang.T("Ο μέσος κύκλος"), string.Format(SwimLang.T("οι κύκλοι της κολύμβησης ({0})"), cycles.Count) + "  ·  " +
                            SwimLang.T("πάνω η ταχύτητα (m/s), κάτω το ρολάρισμα (°, + αριστερά)")))
                        .Append(MeanCycle(at, cycles, r.Moments, 532, 230)).Append("</div>");
                }

                b.Append(Foot(r));
            }

            return b.ToString();
        }

        /// <summary>(2.56.17) A moment: its number, name, time and values in a line, its pictures side by side under it.</summary>
        private static string MomentHtml(Moment m, int number, Attempt at)
        {
            StringBuilder b = new StringBuilder("<div class=\"moment\"><div class=\"mhead\"><span class=\"badge\">");
            b.Append(number.ToString(ci)).Append("</span><span class=\"mt\">").Append(E(SwimLang.Upper(m.Title))).Append("</span><span class=\"mbig\">")
                .Append(E(Num(m.Time - at.Zero, "0.00"))).Append("<i>s</i></span><span class=\"mkv\">");
            foreach (KeyValuePair<string, string> v in m.Values)
                b.Append(E(v.Key)).Append("<b>").Append(E(v.Value)).Append("</b>");
            b.Append("</span></div><div class=\"shots\">");
            if (m.Pictures.Count == 0)
                b.Append("<div class=\"shot none\">").Append(E(SwimLang.T("χωρίς βίντεο"))).Append("</div>");
            foreach (KeyValuePair<string, byte[]> p in m.Pictures)
            {
                if (p.Value == null)
                    b.Append("<div class=\"shot none\">").Append(E(p.Key + ": " + SwimLang.T("χωρίς εικόνα σε αυτή τη στιγμή"))).Append("</div>");
                else
                    b.Append("<div class=\"shot\"><img src=\"data:image/jpeg;base64,").Append(Convert.ToBase64String(p.Value)).Append("\"><span>").Append(E(p.Key)).Append("</span></div>");
            }

            b.Append("</div></div>");
            return b.ToString();
        }

        /// <summary>The last page(s): the attempts of the day of the athlete. (2.56.17) Past six of them, their charts on a page of their own.</summary>
        private static string PageDay(Report r, int page, int pages, bool split)
        {
            Attempt cur = r.Current;
            List<Attempt> day = r.Day;
            StringBuilder b = new StringBuilder();
            string sub = string.Join("  ·  ", new[] { r.Who, r.What, string.Format(SwimLang.T("{0} προσπάθειες"), day.Count),
                day[0].Start.ToString("dd.MM.yyyy, HH:mm", ci) + " – " + day[day.Count - 1].Start.ToString("HH:mm", ci) }.Where(s => !string.IsNullOrEmpty(s)));
            b.Append(Head(page, pages, SwimLang.T("Σύγκριση των προσπαθειών"), sub, null, null));
            b.Append("<div class=\"note\">").Append(E(string.Format(SwimLang.T("Η τρέχουσα προσπάθεια ({0}) με γαλάζιο· η καλύτερη τιμή κάθε στήλης με έντονα γράμματα."), cur.Number))).Append("</div>");

            // The table: the best of the columns that have a best.
            Func<Attempt, double>[] values =
            {
                x => x.Main, x => x.Reaction, x => x.BreakoutAt, x => x.SwimSpeed, x => x.A.CycleLength, x => x.A.SpeedVariation
            };
            bool[] lowIsBest = { true, true, false, false, false, true };
            double[] best = new double[values.Length];
            for (int c = 0; c < values.Length; c++)
            {
                // A best only where the attempts differ.
                List<double> got = day.Select(values[c]).Where(v => !double.IsNaN(v)).ToList();
                best[c] = got.Count < 2 || got.Max() - got.Min() < 1e-9 ? double.NaN : (lowIsBest[c] ? got.Min() : got.Max());
            }

            b.Append("<div class=\"block\"><table class=\"day\"><tr>");
            // (2.56.15) A start of 15 m: its 15 m (the attempts of the day measured as it).
            string[] heads = { "#", SwimLang.T("Ώρα"), cur.Touched ? SwimLang.T("Χρόνος") : SwimLang.F($"{cur.EndMetres} μ."), SwimLang.T("Αντίδρ."), SwimLang.T("Υποβρύχια"), SwimLang.T("Έξοδος"), SwimLang.T("Ταχύτητα"),
                SwimLang.T("Συχν."), SwimLang.T("Μήκος κύκλ."), SwimLang.T("Διακ."), SwimLang.T("Ρολ. Α / Δ") };
            // (2.56.14) No column of the hips; the speed as it is (2.56.13: no «≈»).
            bool[] estimate = { false, false, false, false, false, true, false, false, true, false, false };
            for (int c = 0; c < heads.Length; c++)
                b.Append("<th").Append(estimate[c] ? " class=\"e\"" : "").Append(">").Append(E(SwimLang.Upper(heads[c]))).Append("</th>");
            b.Append("</tr>");
            foreach (Attempt x in day)
            {
                Func<int, double, string, string, string> cell = (c, v, text, prefix) =>
                    "<td" + (!double.IsNaN(best[c]) && !double.IsNaN(v) && Math.Abs(v - best[c]) < 1e-9 && x != cur ? " class=\"best\"" : "") + ">" + E(double.IsNaN(v) ? "–" : prefix + text) + "</td>";
                b.Append("<tr").Append(x == cur ? " class=\"cur\"" : "").Append(">")
                    .Append("<td>").Append(x.Number.ToString(ci)).Append("</td><td>").Append(x.Start.ToString("HH:mm", ci)).Append("</td>")
                    .Append(cell(0, x.Main, Num(x.Main, "0.00"), ""))
                    .Append(cell(1, x.Reaction, Num(x.Reaction, "0.00"), ""))
                    .Append("<td>").Append(E(Num(x.Under, "0.00") + (x.Kicks > 0 && !double.IsNaN(x.Under) ? " · " + x.Kicks.ToString(ci) : ""))).Append("</td>")
                    .Append(cell(2, x.BreakoutAt, Num(x.BreakoutAt, "0.0"), "≈ "))
                    .Append(cell(3, x.SwimSpeed, Num(x.SwimSpeed, "0.00"), ""))
                    .Append("<td>").Append(E(Num(x.A.StrokeRate, "0.0"))).Append("</td>")
                    .Append(cell(4, x.A.CycleLength, Num(x.A.CycleLength, "0.00"), "≈ "))
                    .Append(cell(5, x.A.SpeedVariation, Num(x.A.SpeedVariation, "0") + " %", ""))
                    .Append("<td>").Append(E(!double.IsNaN(x.A.RollLeft) && !double.IsNaN(x.A.RollRight) ? Num(x.A.RollLeft, "0") + " / " + Num(x.A.RollRight, "0") : "–")).Append("</td>")
                    .Append("</tr>");
            }

            b.Append("</table><div class=\"foot\">").Append(E(cur.Touched ? SwimLang.T("χρόνος, αντίδραση, υποβρύχια σε s (· κτυπήματα)  ·  έξοδος, μήκος κύκλου σε m  ·  ταχύτητα σε m/s  ·  συχνότητα σε κύκλους/λεπτό") :
                SwimLang.F($"{cur.EndMetres} μ., αντίδραση, υποβρύχια σε s (· κτυπήματα)  ·  έξοδος, μήκος κύκλου σε m  ·  ταχύτητα σε m/s  ·  συχνότητα σε κύκλους/λεπτό")))
                .Append("</div></div>");

            // The speed of three attempts: the current one, the fastest and the slowest of the others (else the first).
            List<Attempt> three = new List<Attempt> { cur };
            List<Attempt> others = day.Where(x => x != cur).OrderBy(x => x.Main).ToList();
            if (others.Count > 0)
            {
                Attempt fastest = others[0], slowest = others[others.Count - 1];
                if (fastest.Main < cur.Main)
                    three.Add(fastest);
                if (!three.Contains(slowest))
                    three.Add(slowest);
                if (three.Count < 3)
                {
                    Attempt more = others.FirstOrDefault(x => !three.Contains(x));
                    if (more != null)
                        three.Add(more);
                }
            }

            List<string> changes = Changes(day, cur);
            string changed = "";
            if (changes.Count > 0)
            {
                StringBuilder c = new StringBuilder("<div class=\"block\">").Append(Sec(SwimLang.T("Τι άλλαξε στη διάρκεια της ημέρας"))).Append("<ul class=\"bul\">");
                foreach (string line in changes)
                    c.Append("<li>").Append(E(line)).Append("</li>");
                changed = c.Append("</ul></div>").ToString();
            }

            // (2.56.17) Past six attempts the table and what changed on this page, the charts on the next one (larger, they do not fit).
            if (split)
            {
                b.Append(changed).Append(Foot(r));
                b.Append(Head(page + 1, pages, SwimLang.T("Σύγκριση των προσπαθειών"), sub, null, null));
            }

            string upTo = cur.Touched ? (cur.FromHorn ? SwimLang.T("από το σήμα ως το άγγιγμα") : SwimLang.T("από την πρώτη κίνηση ως το άγγιγμα")) :
                (cur.FromHorn ? SwimLang.F($"από το σήμα ως τα {cur.EndMetres} μ.") : SwimLang.F($"από την πρώτη κίνηση ως τα {cur.EndMetres} μ."));
            b.Append("<div class=\"block\">").Append(Sec(string.Format(SwimLang.T("Ταχύτητα σε {0} προσπάθειες"), three.Count), "m/s  ·  " + upTo))
                .Append(SpeedOfThree(three, day, 532, 190)).Append("</div>");
            b.Append("<div class=\"row block\"><div style=\"width:340px\">").Append(Sec(SwimLang.T("Συχνότητα και μήκος κύκλου"), "≈ m")).Append(RateAndLength(day, cur, 257, 152))
                .Append("</div><div style=\"flex:1\">").Append(Sec(cur.Touched ? SwimLang.T("Χρόνος ανά προσπάθεια") : SwimLang.F($"{cur.EndMetres} μ. ανά προσπάθεια"), "s"))
                .Append(TimeBars(day, cur, 257, 152)).Append("</div></div>");
            if (!split)
                b.Append(changed);

            b.Append(Foot(r));
            return b.ToString();
        }
        #endregion

        #region The charts
        /// <summary>
        /// (2.56.14) How the speed changes at each moment (m/s²: over 0 it gains, under 0 it loses), its gains green and its losses amber
        /// from the 0, to the touch; the entry, the breakout and the touch on it.
        /// </summary>
        private static string ChangeChart(Attempt at, double w, double h)
        {
            SwimImuAnalysis a = at.A;
            double end = (!double.IsNaN(at.End) ? at.End : a.T[a.T.Length - 1] - at.Zero) + 0.4;
            List<KeyValuePair<double, double>> values = new List<KeyValuePair<double, double>>();
            double top = 10;
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = a.T[i] - at.Zero;
                if (t < 0 || t > end)
                    continue;

                double c = a.ChangeAt(a.T[i]);
                if (double.IsNaN(c))
                    continue;

                values.Add(new KeyValuePair<double, double>(t, c));
                top = Math.Max(top, Math.Abs(c));
            }

            top = Math.Ceiling(top / 10) * 10;
            Svg s = new Svg(w, h);
            Plot p = new Plot(s, 30, 8, w - 14, h - 18, 0, Math.Ceiling(end * 2) / 2, -top, top);
            p.Grid(new[] { -top, 0, top }, v => v > 0 ? "+" + Num(v, "0") : Num(v, "0"), 0);
            double y0 = p.Y(0);
            foreach (KeyValuePair<double, double> v in values)
            {
                double x = p.X(v.Key), y = p.Y(v.Value);
                if (Math.Abs(y - y0) >= 0.5)
                    s.Line(x, y0, x, y, v.Value >= 0 ? GainInk : Amb, 1.1);
            }

            Event(s, p, at.Entry, SwimLang.T("Είσοδος"), false);
            Event(s, p, at.Breakout, SwimLang.T("Έξοδος"), false);
            Event(s, p, at.End, EndName(at, true), true);
            p.XTicks(Steps(0, p.X1, 2), v => Num(v, "0"), " s");
            return s.ToString();
        }

        private static string SpeedChart(Attempt at, double w, double h)
        {
            SwimImuAnalysis a = at.A;
            double end = (!double.IsNaN(at.End) ? at.End : a.T[a.T.Length - 1] - at.Zero) + 0.4;
            // A metre a second over the highest: the names of the phases and of the events above it.
            double top = Math.Max(3, Math.Ceiling(MaxOf(a.Speed, a.T, at.Zero, at.Zero + end) + 1.0));
            Svg s = new Svg(w, h);
            Plot p = new Plot(s, 30, 16, w - 14, h - 18, 0, Math.Ceiling(end * 2) / 2, 0, top);
            double entry = at.Entry, breakout = at.Breakout, touch = at.End;
            double startEnd = !double.IsNaN(entry) ? entry : (!double.IsNaN(at.Reaction) ? at.Reaction : 0);
            if (!double.IsNaN(entry))
                s.Rect(p.X(0), p.T, p.X(entry) - p.X(0), p.B - p.T, PhaseStart);
            if (!double.IsNaN(breakout))
                s.Rect(p.X(startEnd), p.T, p.X(breakout) - p.X(startEnd), p.B - p.T, PhaseUnder);
            p.Grid(Steps(0, top, 1), v => Num(v, "0"), double.NaN);
            if (!double.IsNaN(breakout))
            {
                if (!double.IsNaN(entry))
                    s.Text((p.X(0) + p.X(entry)) / 2, p.T + 9, SwimLang.Upper(SwimLang.T("Εκκίνηση")), 7, 700, Muted, "middle", 0.14);
                s.Text((p.X(startEnd) + p.X(breakout)) / 2, p.T + 9, SwimLang.Upper(SwimLang.T("Υποβρύχια")), 7, 700, Muted, "middle", 0.14);
                if (!double.IsNaN(touch))
                    s.Text((p.X(breakout) + p.X(touch)) / 2, p.T + 9, SwimLang.Upper(SwimLang.T("Κολύμβηση")), 7, 700, Muted, "middle", 0.14);
            }

            Event(s, p, entry, SwimLang.T("Είσοδος"), false);
            Event(s, p, breakout, SwimLang.T("Έξοδος"), false);
            Event(s, p, touch, EndName(at, true), true);

            // The speed (2.56.13: no band around it), the strokes, the head at each 5 m, the highest speed, the speed of the swim.
            List<PointF> line = new List<PointF>();
            for (int i = 0; i < a.T.Length; i += 2)
            {
                double t = a.T[i] - at.Zero;
                if (t < 0 || t > end)
                    continue;

                line.Add(new PointF((float)p.X(t), (float)p.Y(a.Speed[i])));
            }

            s.Poly(line, Acc, 1.6);
            foreach (double st in a.Strokes)
            {
                double t = st - at.Zero;
                if (t >= 0 && t <= end)
                    s.Line(p.X(t), p.B - 5, p.X(t), p.B, Amb, 1.3);
            }

            for (int k = 0; k < 4; k++)
            {
                if (double.IsNaN(at.Splits[k]))
                    continue;

                double x = p.X(at.Splits[k]);
                s.Line(x, p.B - 12, x, p.B - 7, Amb, 1.3);
                s.Text(x, p.B - 15, (at.Clicked[k] ? "" : "≈ ") + ((k + 1) * 5).ToString(ci) + " m", 7.5, 600, Amb, "middle");
            }

            // (2.56.22) The highest, the mean and the lowest on the axis (as the charts of the laboratory; the values of the analysis, the
            // same in the window and on «όλα μαζί»), a ring where the highest and the lowest are.
            AxisValues(s, p, a.MaxSpeed, a.MeanSpeed, a.MinSpeed);
            foreach (double[] ring in new[] { new[] { a.MaxSpeedTime, a.MaxSpeed }, new[] { a.MinSpeedTime, a.MinSpeed } })
            {
                double t = ring[0] - at.Zero;
                if (double.IsNaN(t) || double.IsNaN(ring[1]) || t < 0 || t > end)
                    continue;

                s.Circle(p.X(t), p.Y(ring[1]), 3.5, "none", Amb, 1.6);
            }

            // (2.56.15) Above the highest of the cycles of the swim (it was written over them).
            if (!double.IsNaN(at.SwimSpeed) && !double.IsNaN(breakout) && !double.IsNaN(touch))
            {
                double high = Math.Max(at.SwimSpeed, MaxOf(a.Speed, a.T, at.Zero + breakout + 0.7, at.Zero + touch));
                s.Text((p.X(breakout + 0.7) + p.X(touch)) / 2, Math.Max(p.T + 30, p.Y(high) - 9), SwimLang.T("κολύμβηση") + " " + Num(at.SwimSpeed, "0.00") + " m/s", 8.5, 600, Ink, "middle");
            }
            p.XTicks(Steps(0, p.X1, 2), v => Num(v, "0"), " s");
            return s.ToString();
        }

        /// <summary>
        /// (2.56.22) The highest, the mean and the lowest speed on the axis: each value bold in the margin at its height (the number of the
        /// axis under it covered), its name small inside the chart over it, the mean a dashed line across; values closer than a line apart
        /// pushed apart (their places kept by a short tick). NaN: not shown.
        /// </summary>
        private static void AxisValues(Svg s, Plot p, double max, double mean, double min)
        {
            List<KeyValuePair<string, double>> shown = new List<KeyValuePair<string, double>>
            {
                new KeyValuePair<string, double>(SwimLang.T("μέγιστη"), max),
                new KeyValuePair<string, double>(SwimLang.T("μέση"), mean),
                new KeyValuePair<string, double>(SwimLang.T("ελάχιστη"), min)
            }.Where(v => !double.IsNaN(v.Value)).ToList();
            if (shown.Count == 0)
                return;

            if (!double.IsNaN(mean))
                s.Line(p.L, p.Y(Math.Min(p.Y1, mean)), p.R, p.Y(Math.Min(p.Y1, mean)), Ink2, 0.8, "2 2.5");

            const double line = 10.5;
            double[] at = shown.Select(v => p.Y(Math.Max(p.Y0, Math.Min(p.Y1, v.Value)))).ToArray();
            double[] y = (double[])at.Clone();
            for (int k = 1; k < y.Length; k++)
                y[k] = Math.Max(y[k], y[k - 1] + line);
            double over = y[y.Length - 1] - (p.B + 4);
            if (over > 0)
            {
                for (int k = 0; k < y.Length; k++)
                    y[k] -= over;
                for (int k = y.Length - 2; k >= 0; k--)
                    y[k] = Math.Min(y[k], y[k + 1] - line);
            }

            for (int k = 0; k < shown.Count; k++)
            {
                s.Rect(p.L - 30, y[k] - 5.5, 28, 11, "#ffffff");
                s.Text(p.L - 5, y[k] + 3, Num(shown[k].Value, "0.00"), 8, 700, Ink, "end");
                s.Line(p.L - 3, at[k], p.L, at[k], Ink, 0.9);
                bool under = at[k] - 9 < p.T;
                s.Text(p.L + 3, under ? at[k] + 8 : at[k] - 2.5, shown[k].Key, 6.5, 400, Muted);
            }
        }

        private static void Event(Svg s, Plot p, double t, string label, bool right)
        {
            if (double.IsNaN(t))
                return;

            double x = p.X(t);
            s.Line(x, p.T, x, p.B, "#9fb1bf", 0.8, "3 3");
            s.Text(x + (right ? -3 : 3), p.T + 19, SwimLang.Upper(label), 7, 700, Ink2, right ? "end" : null, 0.1);
        }

        /// <summary>
        /// The path of the hips from the side (as in the window of the sensor, on paper): their height from the signal over how far they
        /// went (≈); null without a path.
        /// </summary>
        private static string PathChart(Attempt at, double w, double h)
        {
            SwimImuAnalysis a = at.A;
            int n = a.T.Length;
            if (a.Height.Length != n || a.Distance.Length != n || double.IsNaN(a.SwimLevel) || double.IsNaN(a.Deepest) || double.IsNaN(a.DeepestTime))
                return null;

            double endTime = at.Zero + (!double.IsNaN(at.Time) ? at.Time + 0.4 : 1e9);
            List<int> path = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (!double.IsNaN(a.Height[i]) && a.T[i] <= endTime)
                    path.Add(i);
            }

            if (path.Count < 20)
                return null;

            double surface = a.SwimLevel + SwimImuAnalysis.SwimUnderSurface;
            // (2.56.11) From the surface (0): a dive when the hips were over it at the signal.
            bool dive = !double.IsNaN(a.Entry) && a.SignalHeight >= 0.25;
            double blockTop = Math.Min(surface + 0.75, a.SignalHeight - 0.25);
            double high = Math.Max(0, path.Max(i => a.Height[i])), low = Math.Min(surface, path.Min(i => a.Height[i]));
            if (dive)
                high = Math.Max(high, blockTop);
            double maxX = path.Max(i => a.Distance[i]);
            const double topRoom = 18, bottomRoom = 18;
            double plotH = h - 14;
            double perMetre = (plotH - topRoom - bottomRoom) / Math.Max(0.5, high - low);
            double y1 = high + topRoom / perMetre, y0 = low - bottomRoom / perMetre;
            Svg s = new Svg(w, h);
            Plot p = new Plot(s, 30, 0, w - 14, plotH, dive ? -1.3 : -0.4, Math.Max(5, Math.Ceiling(maxX / 5 - 1e-9) * 5), y0, y1);
            double ys = p.Y(surface);
            if (ys < p.B)
                s.Rect(p.L, Math.Max(p.T, ys), p.R - p.L, p.B - Math.Max(p.T, ys), "#eaf4f8");
            double step = y1 - y0 > 4 ? 1.0 : 0.5;
            p.Grid(Steps(Math.Ceiling(y0 / step) * step, y1, step), v => Math.Abs(v) < 1e-9 ? "0" : (v > 0 ? "+" : "") + Num(v, "0.0"), 0);
            List<Box> taken = new List<Box>();
            if (ys > p.T && ys < p.B)
            {
                s.Line(p.L, ys, p.R, ys, "#6fb7cf", 0.9);
                string label = SwimLang.T("επιφάνεια ≈");
                s.Text(p.R - 3, ys - 4, label, 7.5, 400, "#3c8fae", "end");
                taken.Add(new Box(p.R - 3 - Width(label, 7.5, false, 0), ys - 12, Width(label, 7.5, false, 0), 10));
            }

            if (dive)
            {
                double bx0 = p.X(-1.2), bx1 = p.X(-0.1), bt = p.Y(blockTop);
                s.Rect(bx0, bt, bx1 - bx0, ys - bt, "#dfe6ec", 0, AxisLine);
                s.Text(bx0 + 2, bt + 8, SwimLang.T("βατήρας"), 6.5, 400, Muted);
                taken.Add(new Box(bx0, bt, bx1 - bx0, ys - bt));
            }

            List<PointF> curve = new List<PointF>();
            for (int k = 0; k < path.Count; k += 2)
                curve.Add(new PointF((float)p.X(a.Distance[path[k]]), (float)p.Y(a.Height[path[k]])));
            s.Poly(curve, Acc, 1.6);

            // The marks: the start, the hips into the water (a dive), the deepest, the breakout.
            int first = path[0];
            double sx = p.X(a.Distance[first]), sy = p.Y(a.Height[first]);
            double entryX = double.NaN, entryT = double.NaN;
            if (dive)
            {
                for (int k = 1; k < path.Count; k++)
                {
                    int i = path[k], j = path[k - 1];
                    if (a.T[i] > a.DeepestTime)
                        break;

                    if (a.Height[j] > surface && a.Height[i] <= surface)
                    {
                        double f = (a.Height[j] - surface) / Math.Max(1e-9, a.Height[j] - a.Height[i]);
                        entryX = a.Distance[j] + f * (a.Distance[i] - a.Distance[j]);
                        entryT = a.T[j] + f * (a.T[i] - a.T[j]);
                        break;
                    }
                }
            }

            double deepX = SwimImuAnalysis.Interp(a.T, a.Distance, a.DeepestTime);
            double breakX = double.NaN, breakH = double.NaN;
            if (!double.IsNaN(a.Breakout))
            {
                breakX = SwimImuAnalysis.Interp(a.T, a.Distance, a.Breakout);
                breakH = a.HeightAt(a.Breakout);
            }

            s.Circle(sx, sy, 3.2, Amb, "#ffffff", 1.2);
            if (!double.IsNaN(entryX))
                s.Circle(p.X(entryX), ys, 3.2, Amb, "#ffffff", 1.2);
            s.Circle(p.X(deepX), p.Y(a.Deepest), 3.2, Amb, "#ffffff", 1.2);
            if (!double.IsNaN(breakH))
                s.Circle(p.X(breakX), p.Y(breakH), 3.2, Amb, "#ffffff", 1.2);

            Mark(s, taken, curve, p, at.FromHorn ? SwimLang.T("Σήμα") : SwimLang.T("Αρχή"), "",
                new[] { sx + 6, p.T + 1, 0 }, new[] { sx + 6, sy - 14, 0 }, new[] { sx + 6, sy + 4, 0 });
            if (!double.IsNaN(entryX))
            {
                double ex = p.X(entryX);
                Mark(s, taken, curve, p, SwimLang.T("Το ισχίο στο νερό"), "≈ " + Num(entryX, "0.0") + " m  ·  " + Num(entryT - at.Zero, "0.00") + " s",
                    new[] { ex + 8, ys - 13, 0 }, new[] { ex + 8, ys + 3, 0 }, new[] { ex - 8, ys - 13, 1 });
            }

            double dx = p.X(deepX), dy = p.Y(a.Deepest);
            Mark(s, taken, curve, p, SwimLang.T("Το βαθύτερο"), "≈ " + Num(deepX, "0.0") + " m  ·  " + Num(a.DeepestTime - at.Zero, "0.00") + " s",
                new[] { dx - 16, dy + 5, 0 }, new[] { dx + 8, dy - 5, 0 }, new[] { dx - 8, dy + 5, 1 });
            if (!double.IsNaN(breakH))
            {
                double bx = p.X(breakX), by = p.Y(breakH);
                Mark(s, taken, curve, p, SwimLang.T("Έξοδος"), Num(a.Breakout - at.Zero, "0.00") + " s",
                    new[] { bx + 8, by + 4, 0 }, new[] { bx + 8, ys - 13, 0 }, new[] { bx - 8, by + 4, 1 });
            }

            if (!double.IsNaN(a.HeaveSwim) && !double.IsNaN(breakH))
            {
                string note = SwimLang.T("κολύμβηση: το πάνω - κάτω κάθε κύκλου") + " (" + Num(a.HeaveSwim * 100, "0.0") + " cm)";
                double nw = Width(note, 7.5, false, 0), yl = p.Y(a.SwimLevel);
                Box free = Free(taken, curve, p, nw, 10, new[] { p.R - 3 - nw, yl + 4 }, new[] { p.R - 3 - nw, ys - 24 });
                if (free != null)
                {
                    s.Text(free.X, free.Y + 8, note, 7.5, 400, Muted);
                    taken.Add(free);
                }
            }

            p.XTicks(Steps(0, p.X1, 5), v => Num(v, "0"), " m");
            return s.ToString();
        }

        /// <summary>The name of a mark (amber capitals) and its values after it, where it hides neither the path nor another name.</summary>
        private static void Mark(Svg s, List<Box> taken, List<PointF> curve, Plot p, string name, string values, params double[][] places)
        {
            string caps = SwimLang.Upper(name);
            double nw = Width(caps, 7, true, 0.08), w = nw + (string.IsNullOrEmpty(values) ? 0 : 6 + Width(values, 8, false, 0));
            double[][] tops = places.Select(q => new[] { q[2] > 0 ? q[0] - w : q[0], q[1] }).ToArray();
            Box box = Free(taken, curve, p, w, 10, tops) ?? new Box(tops[0][0], tops[0][1], w, 10);
            s.Text(box.X, box.Y + 8, caps, 7, 700, Amb, null, 0.08);
            if (!string.IsNullOrEmpty(values))
                s.Text(box.X + nw + 6, box.Y + 8, values, 8, 400, Ink2);
            taken.Add(box);
        }

        private sealed class Box
        {
            public readonly double X, Y, W, H;

            public Box(double x, double y, double w, double h)
            {
                X = x;
                Y = y;
                W = w;
                H = h;
            }

            public bool Hits(Box o, double gap)
            {
                return X - gap < o.X + o.W && o.X < X + W + gap && Y - gap < o.Y + o.H && o.Y < Y + H + gap;
            }

            public bool Holds(PointF q, double gap)
            {
                return q.X >= X - gap && q.X <= X + W + gap && q.Y >= Y - gap && q.Y <= Y + H + gap;
            }
        }

        /// <summary>The first place where a box of this size stays in the chart and hides neither the path nor what is taken (null: none).</summary>
        private static Box Free(List<Box> taken, List<PointF> curve, Plot p, double w, double h, params double[][] places)
        {
            foreach (double[] q in places)
            {
                Box b = new Box(q[0], q[1], w, h);
                if (b.X < p.L - 2 || b.X + b.W > p.R + 2 || b.Y < p.T - 2 || b.Y + b.H > p.B + 2)
                    continue;

                if (taken.Any(t => t.Hits(b, 2)) || curve.Any(c => b.Holds(c, 2)))
                    continue;

                return b;
            }

            return null;
        }

        /// <summary>≈ Each 5 m: when the head got there, the time of the 5 m, its speed, its strokes, the rate and the length of a cycle.</summary>
        private static string FiveMetres(Attempt at)
        {
            SwimImuAnalysis a = at.A;
            StringBuilder b = new StringBuilder("<table><tr>");
            foreach (string head in new[] { SwimLang.T("Τμήμα"), SwimLang.T("Χρόνος"), SwimLang.T("Ενδιάμεσος"), SwimLang.T("Ταχύτητα"), SwimLang.T("Χεριές"), SwimLang.T("Συχν."), SwimLang.T("Μήκος κύκλου") })
                b.Append("<th>").Append(E(SwimLang.Upper(head))).Append("</th>");
            b.Append("</tr>");
            double previous = 0;
            bool previousExact = true;
            int rows = at.Touched ? 5 : Math.Max(1, Math.Min(5, at.EndMetres / 5));
            for (int k = 0; k < rows; k++)
            {
                double end = at.Splits[k];
                double from = previous;
                bool exact = at.Clicked[k] || (k == 4 && at.Touched), both = exact && previousExact;
                previous = end;
                previousExact = exact;
                string segment = (k * 5).ToString(ci) + "–" + ((k + 1) * 5).ToString(ci) + " " + SwimLang.T("μ.");
                if (double.IsNaN(end) || double.IsNaN(from))
                {
                    b.Append("<tr><td>").Append(E(segment)).Append("</td><td>–</td><td>–</td><td>–</td><td>–</td><td>–</td><td>–</td></tr>");
                    continue;
                }

                double split = end - from, speed = 5 / Math.Max(1e-9, split);
                List<double> strokes = a.Strokes.Select(st => st - at.Zero).Where(st => st >= from && st < end && (double.IsNaN(at.Breakout) || st >= at.Breakout - 0.05)).ToList();
                // The rate from the strokes in the 5 m (two strokes a cycle; (2.56.15) a breaststroke, a butterfly: one), the length of a
                // cycle from it and the speed.
                double rate = double.NaN;
                if (strokes.Count >= 3)
                    rate = 60.0 / (Math.Max(1, a.PerCycle) * (strokes[strokes.Count - 1] - strokes[0]) / (strokes.Count - 1));
                string approx = exact ? "" : "≈ ";
                b.Append("<tr><td>").Append(E(segment)).Append("</td><td>").Append(E(approx + Num(end, "0.00"))).Append("</td><td>").Append(E((both ? "" : "≈ ") + Num(split, "0.00")))
                    .Append("</td><td>").Append(E(Num(speed, "0.00"))).Append("</td><td>").Append(E(SwimImuAnalysis.StrokesText(strokes.Count, a.PerCycle)))
                    .Append("</td><td>").Append(E(Num(rate, "0.0"))).Append("</td><td>").Append(E(double.IsNaN(rate) ? "–" : "≈ " + Num(speed / (rate / 60), "0.00"))).Append("</td></tr>");
            }

            b.Append("</table><div class=\"foot\">").Append(E(SwimLang.T("χρόνος σε s από το σήμα  ·  ταχύτητα σε m/s  ·  συχνότητα σε κύκλους/λεπτό  ·  μήκος κύκλου σε m"))).Append("</div>");
            return b.ToString();
        }

        /// <summary>The roll of each cycle: to the left up, to the right down (°).</summary>
        private static string RollBars(Attempt at, double w, double h)
        {
            SwimImuAnalysis a = at.A;
            List<double[]> bars = new List<double[]>();
            if (a.Roll.Length == a.T.Length)
            {
                foreach (double[] c in at.Cycles.Take(10))
                {
                    double left = double.MinValue, right = double.MaxValue;
                    for (int i = 0; i < a.T.Length; i++)
                    {
                        if (a.T[i] >= c[0] && a.T[i] < c[1])
                        {
                            left = Math.Max(left, a.Roll[i]);
                            right = Math.Min(right, a.Roll[i]);
                        }
                    }

                    if (left > double.MinValue)
                        bars.Add(new[] { Math.Max(0, left), Math.Max(0, -right) });
                }
            }

            Svg s = new Svg(w, h);
            int count = Math.Max(1, bars.Count);
            Plot p = new Plot(s, 22, 8, w - 2, h - 16, 0.5, count + 0.5, -50, 50);
            p.Grid(new[] { -50.0, -25, 0, 25, 50 }, v => Num(Math.Abs(v), "0"), 0);
            if (bars.Count == 0)
            {
                s.Text((p.L + p.R) / 2, (p.T + p.B) / 2 - 8, SwimLang.T("χωρίς κύκλους χεριών"), 8, 400, Muted, "middle");
                return s.ToString();
            }

            double bw = Math.Min(16, (p.R - p.L) / count * 0.45);
            for (int k = 0; k < bars.Count; k++)
            {
                double x = p.X(k + 1), l = Math.Min(50, bars[k][0]), r = Math.Min(50, bars[k][1]);
                s.Rect(x - bw / 2, p.Y(l), bw, p.Y(0) - p.Y(l), Acc, 2);
                s.Rect(x - bw / 2, p.Y(0), bw, p.Y(-r) - p.Y(0), Grey, 2);
                s.Text(x, p.Y(l) - 3, Num(bars[k][0], "0"), 7, 600, Ink2, "middle");
                s.Text(x, p.Y(-r) + 9, Num(bars[k][1], "0"), 7, 600, Ink2, "middle");
                s.Text(x, p.B + 11, (k + 1).ToString(ci), 7.5, 400, Muted, "middle");
            }

            s.Text(p.L + 4, p.T + 7, SwimLang.T("αριστερά"), 7.5, 600, Acc);
            s.Text(p.L + 4, p.B - 3, SwimLang.T("δεξιά"), 7.5, 600, Grey);
            return s.ToString();
        }

        /// <summary>The phases in one line: the reaction, the start, under the water, the swim (s), the head at each 5 m above.</summary>
        private static string PhasesBar(Attempt at, double w, double h)
        {
            Svg s = new Svg(w, h);
            double total = at.End;
            if (double.IsNaN(total) || total <= 0)
                return s.ToString();

            double y0 = 14, y1 = 40;
            Func<double, double> X = t => t / total * w;
            List<object[]> parts = new List<object[]>();
            double motion = !double.IsNaN(at.Reaction) ? at.Reaction : 0;
            if (motion > 0)
                parts.Add(new object[] { 0.0, motion, SwimLang.T("αντίδραση"), "#e2e8ee", Ink2 });
            double under0 = motion;
            if (!double.IsNaN(at.Entry))
            {
                parts.Add(new object[] { motion, at.Entry, SwimLang.T("εκκίνηση"), AmbPale, Ink2 });
                under0 = at.Entry;
            }

            if (!double.IsNaN(at.Breakout))
            {
                parts.Add(new object[] { under0, at.Breakout, SwimLang.T("υποβρύχια"), AccPale, Ink });
                parts.Add(new object[] { at.Breakout, total, SwimLang.T("κολύμβηση") + (at.Strokes > 0 ? "  ·  " + at.Strokes.ToString(ci) + " " + SwimLang.T("χεριές") : ""), "#e1f1f7", Ink });
            }
            else
            {
                parts.Add(new object[] { under0, total, SwimLang.T("κολύμβηση"), "#e1f1f7", Ink });
            }

            foreach (object[] q in parts)
            {
                double a = (double)q[0], b = (double)q[1];
                double xa = X(a), xb = X(b);
                s.Rect(xa + 1, y0, xb - xa - 2, y1 - y0, (string)q[3], 2);
                string text = (string)q[2] + "  " + Num(b - a, "0.00");
                if (Width(text, 8.5, true, 0) + 10 < xb - xa)
                    s.Text((xa + xb) / 2, (y0 + y1) / 2 + 3.5, text, 8.5, 600, (string)q[4], "middle");
                else if (xb - xa > 26)
                    s.Text((xa + xb) / 2, (y0 + y1) / 2 + 3.5, Num(b - a, "0.00"), 8, 600, (string)q[4], "middle");
            }

            for (int k = 0; k < 4; k++)
            {
                // (2.56.15) Not the end itself (the 15 m of a start); a distance clicked without «≈».
                if (double.IsNaN(at.Splits[k]) || (!at.Touched && (k + 1) * 5 >= at.EndMetres))
                    continue;

                double x = X(at.Splits[k]);
                s.Line(x, y0 - 5, x, y0, Amb, 1.2);
                s.Text(x, y0 - 7, (at.Clicked[k] ? "" : "≈ ") + ((k + 1) * 5).ToString(ci) + " m", 7, 600, Amb, "middle");
            }

            s.Text(0, y1 + 11, at.FromHorn ? SwimLang.T("σήμα") : SwimLang.T("πρώτη κίνηση"), 7.5, 400, Ink2);
            if (!double.IsNaN(at.Entry))
                s.Text(X(at.Entry), y1 + 11, SwimLang.T("είσοδος") + " " + Num(at.Entry, "0.00"), 7.5, 400, Ink2, "middle");
            if (!double.IsNaN(at.Breakout))
                s.Text(X(at.Breakout), y1 + 11, SwimLang.T("έξοδος") + " " + Num(at.Breakout, "0.00"), 7.5, 400, Ink2, "middle");
            s.Text(w, y1 + 11, EndName(at, false) + " " + Num(total, "0.00"), 7.5, 400, Ink2, "end");
            return s.ToString();
        }

        /// <summary>The cycles of the clean swim (from the third stroke after the breakout, as the values of the hips).</summary>
        private static List<double[]> CleanCycles(Attempt at)
        {
            return at.Cycles.Count > 2 ? at.Cycles.Skip(1).ToList() : at.Cycles.ToList();
        }

        /// <summary>The mean cycle: the speed (with its spread) and the roll over the cycle (%); the moments of the cycle on it.</summary>
        private static string MeanCycle(Attempt at, List<double[]> cycles, List<Moment> moments, double w, double h)
        {
            SwimImuAnalysis a = at.A;
            const int samples = 101;
            double[] speed = new double[samples], speed2 = new double[samples], roll = new double[samples];
            foreach (double[] c in cycles)
            {
                for (int j = 0; j < samples; j++)
                {
                    double t = c[0] + (c[1] - c[0]) * j / (samples - 1.0);
                    double v = SwimImuAnalysis.Interp(a.T, a.Speed, t);
                    speed[j] += v;
                    speed2[j] += v * v;
                    if (a.Roll.Length == a.T.Length)
                        roll[j] += SwimImuAnalysis.Interp(a.T, a.Roll, t);
                }
            }

            int n = cycles.Count;
            double[] sd = new double[samples];
            for (int j = 0; j < samples; j++)
            {
                speed[j] /= n;
                roll[j] /= n;
                sd[j] = Math.Sqrt(Math.Max(0, speed2[j] / n - speed[j] * speed[j]));
            }

            double lo = Math.Floor((speed.Select((v, j) => v - sd[j]).Min() - 0.05) * 10) / 10, hi = Math.Ceiling((speed.Select((v, j) => v + sd[j]).Max() + 0.05) * 10) / 10;
            Svg s = new Svg(w, h);
            double h1 = (h - 16) * 0.52;
            Plot p = new Plot(s, 30, 10, w - 14, h1, 0, 100, lo, hi);
            p.Grid(Steps(lo, hi, hi - lo > 1.2 ? 0.4 : 0.2), v => Num(v, "0.0"), double.NaN);
            List<PointF> band = new List<PointF>();
            for (int j = 0; j < samples; j++)
                band.Add(new PointF((float)p.X(j), (float)p.Y(speed[j] + sd[j])));
            for (int j = samples - 1; j >= 0; j--)
                band.Add(new PointF((float)p.X(j), (float)p.Y(speed[j] - sd[j])));
            s.Poly(band, "none", 0, Acc, 0.18);
            s.Poly(Enumerable.Range(0, samples).Select(j => new PointF((float)p.X(j), (float)p.Y(speed[j]))).ToList(), Acc, 1.6);
            double rmax = Math.Max(30, Math.Ceiling(roll.Select(Math.Abs).Max() / 15) * 15);
            Plot q = new Plot(s, 30, h1 + 14, w - 14, h - 16, 0, 100, -rmax, rmax);
            q.Grid(new[] { -rmax, 0, rmax }, v => Math.Abs(v) < 1e-9 ? "0" : (v > 0 ? "+" : "") + Num(v, "0"), 0);
            if (a.Roll.Length == a.T.Length)
                s.Poly(Enumerable.Range(0, samples).Select(j => new PointF((float)q.X(j), (float)q.Y(roll[j]))).ToList(), Grey, 1.5);

            // The moments of the cycle (the third and fourth): where they are in it.
            for (int k = 0; k < moments.Count; k++)
            {
                double t = moments[k].Time;
                double[] c = cycles.FirstOrDefault(cy => t >= cy[0] && t < cy[1]) ?? at.Cycles.FirstOrDefault(cy => t >= cy[0] && t < cy[1]);
                if (c == null)
                    continue;

                double x = p.X((t - c[0]) / (c[1] - c[0]) * 100);
                s.Line(x, p.T + 10, x, q.B, Amb, 1.2);
                s.Circle(x, p.T + 4, 6.5, Amb);
                s.Text(x, p.T + 7, (k + 1).ToString(ci), 8, 700, "#ffffff", "middle");
            }

            q.XTicks(new[] { 0.0, 25, 50, 75, 100 }, v => Num(v, "0"), " %");
            return s.ToString();
        }

        /// <summary>The hips from behind: their mean cycle (cm), its spans.</summary>
        private static string HipsBehind(Attempt at, List<double[]> cycles, double w, double h)
        {
            SwimImuAnalysis a = at.A;
            Svg s = new Svg(w, h);
            double side = Math.Min(w - 96, h - 30), x0 = 4, y0 = 12;
            double cx = x0 + side / 2, cy = y0 + side / 2, sc = side / 2 / 4.5;
            s.Rect(x0, y0, side, side, "#fafcfd", 0, Rule);
            foreach (int c in new[] { -4, -2, 2, 4 })
            {
                s.Line(cx + c * sc, y0, cx + c * sc, y0 + side, "#edf1f4", 0.6);
                s.Line(x0, cy - c * sc, x0 + side, cy - c * sc, "#edf1f4", 0.6);
            }

            s.Line(cx, y0, cx, y0 + side, "#c8d2da", 0.8);
            s.Line(x0, cy, x0 + side, cy, "#c8d2da", 0.8);
            s.Text(cx + 3, y0 + 9, SwimLang.Upper(SwimLang.T("πάνω")), 6.5, 700, Muted);
            s.Text(cx + 3, y0 + side - 4, SwimLang.Upper(SwimLang.T("κάτω")), 6.5, 700, Muted);
            s.Text(x0 + 3, cy - 3, SwimLang.Upper(SwimLang.T("αριστερά")), 6.5, 700, Muted);
            s.Text(x0 + side - 3, cy - 3, SwimLang.Upper(SwimLang.T("δεξιά")), 6.5, 700, Muted, "end");
            if (a.Heave.Length == a.T.Length && a.Sway.Length == a.T.Length && cycles.Count > 0)
            {
                const int samples = 120;
                double[] mx = new double[samples], my = new double[samples];
                int[] counts = new int[samples];
                foreach (double[] c in cycles)
                {
                    for (int j = 0; j < samples; j++)
                    {
                        double t = c[0] + (c[1] - c[0]) * j / samples;
                        double hx = SwimImuAnalysis.Interp(a.T, a.Sway, t), hy = SwimImuAnalysis.Interp(a.T, a.Heave, t);
                        if (double.IsNaN(hx) || double.IsNaN(hy))
                            continue;

                        mx[j] += hx * 100;
                        my[j] += hy * 100;
                        counts[j]++;
                    }
                }

                List<PointF> pts = new List<PointF>();
                for (int j = 0; j < samples; j++)
                {
                    if (counts[j] > 0)
                        pts.Add(new PointF((float)(cx - Math.Max(-4.5, Math.Min(4.5, mx[j] / counts[j])) * sc), (float)(cy - Math.Max(-4.5, Math.Min(4.5, my[j] / counts[j])) * sc)));
                }

                if (pts.Count > 2)
                {
                    pts.Add(pts[0]);
                    s.Poly(pts, Acc, 1.6);
                }
            }

            double vx = x0 + side + 12;
            string[][] rows =
            {
                new[] { SwimLang.T("πάνω - κάτω"), Num(a.HeaveSwim * 100, "0.0"), SwimLang.T("δύο φορές τον κύκλο") },
                new[] { SwimLang.T("πλάγια"), Num(a.SwaySwim * 100, "0.0"), SwimLang.T("μία φορά τον κύκλο") }
            };
            for (int k = 0; k < rows.Length; k++)
            {
                double y = y0 + 10 + k * 62;
                s.Text(vx, y, rows[k][0], 8, 400, Muted);
                s.Text(vx, y + 22, rows[k][1], 18, 500, Ink, null, 0, "'Inter Display','Inter',sans-serif");
                if (rows[k][1] != "–")
                    s.Text(vx + Width(rows[k][1], 18, false, 0) + 3, y + 22, "cm", 8, 400, Muted);
                s.Text(vx, y + 34, rows[k][2], 7.5, 400, Muted);
            }

            return s.ToString();
        }

        /// <summary>The speed of a few attempts of the day over their time (the current one strong).</summary>
        private static string SpeedOfThree(List<Attempt> three, List<Attempt> day, double w, double h)
        {
            double end = three.Max(x => x.End) + 0.6;
            double top = Math.Max(3, Math.Ceiling(three.Max(x => MaxOf(x.A.Speed, x.A.T, x.Zero, x.Zero + x.End + 0.4)) + 0.5));
            Svg s = new Svg(w, h);
            Plot p = new Plot(s, 30, 8, w - 14, h - 18, 0, Math.Ceiling(end), 0, top);
            p.Grid(Steps(0, top, 1), v => Num(v, "0"), double.NaN);
            string[] colours = { Acc, Amb, Grey };
            for (int k = three.Count - 1; k >= 0; k--)
            {
                Attempt x = three[k];
                List<PointF> pts = new List<PointF>();
                for (int i = 0; i < x.A.T.Length; i += 3)
                {
                    double t = x.A.T[i] - x.Zero;
                    if (t >= 0 && t <= x.End + 0.4)
                        pts.Add(new PointF((float)p.X(t), (float)p.Y(x.A.Speed[i])));
                }

                s.Poly(pts, colours[k % colours.Length], k == 0 ? 1.8 : 1.2);
            }

            Attempt fastest = day.OrderBy(x => x.Main).First();
            for (int k = 0; k < three.Count; k++)
            {
                Attempt x = three[k];
                double y = p.T + 10 + k * 13, lx = p.X(p.X1 * 0.34);
                string tag = x == three[0] ? (x == fastest ? " (" + SwimLang.T("η τρέχουσα, η ταχύτερη") + ")" : " (" + SwimLang.T("η τρέχουσα") + ")") :
                    (x == fastest ? " (" + SwimLang.T("η ταχύτερη") + ")" : "");
                s.Line(lx, y - 3, lx + 18, y - 3, colours[k % colours.Length], 2);
                s.Text(lx + 24, y, string.Format(SwimLang.T("η {0}η"), x.Number) + " · " + Num(x.Main, "0.00") + " s" + tag, 8.5, k == 0 ? 600 : 400, k == 0 ? Ink : Ink2);
            }

            p.XTicks(Steps(0, p.X1, 2), v => Num(v, "0"), " s");
            return s.ToString();
        }

        /// <summary>The rate and the length of the cycle of each attempt (numbered, in their order).</summary>
        private static string RateAndLength(List<Attempt> day, Attempt cur, double w, double h)
        {
            List<Attempt> known = day.Where(x => !double.IsNaN(x.A.StrokeRate) && !double.IsNaN(x.A.CycleLength)).ToList();
            Svg s = new Svg(w, h);
            if (known.Count == 0)
            {
                s.Text(w / 2, h / 2, SwimLang.T("χωρίς κύκλους χεριών"), 8, 400, Muted, "middle");
                return s.ToString();
            }

            double x0 = Math.Floor(known.Min(x => x.A.StrokeRate) - 1), x1 = Math.Ceiling(known.Max(x => x.A.StrokeRate) + 1);
            double y0 = Math.Floor(known.Min(x => x.A.CycleLength) * 20 - 1) / 20, y1 = Math.Ceiling(known.Max(x => x.A.CycleLength) * 20 + 1) / 20;
            Plot p = new Plot(s, 30, 8, w - 14, h - 18, x0, x1, y0, y1);
            p.Grid(Steps(y0, y1, y1 - y0 > 0.5 ? 0.1 : 0.05), v => Num(v, "0.00"), double.NaN);
            s.Poly(known.Select(x => new PointF((float)p.X(x.A.StrokeRate), (float)p.Y(x.A.CycleLength))).ToList(), "#c8d2da", 1);
            foreach (Attempt x in known)
            {
                string colour = x == cur ? Acc : (x.Number > cur.Number ? Amb : "#9aa7b3");
                s.Circle(p.X(x.A.StrokeRate), p.Y(x.A.CycleLength), 8, colour, "#ffffff", 1.5);
                s.Text(p.X(x.A.StrokeRate), p.Y(x.A.CycleLength) + 3, x.Number.ToString(ci), 8, 700, "#ffffff", "middle");
            }

            s.Text(p.L + 6, p.B - 6, SwimLang.T("πιο συχνά, πιο κοντά →"), 7.5, 400, Muted);
            p.XTicks(Steps(x0, x1, x1 - x0 > 12 ? 4 : 2), v => Num(v, "0"), " " + SwimLang.T("κ/λ"));
            return s.ToString();
        }

        /// <summary>The time of each attempt as a bar (the current one coloured).</summary>
        private static string TimeBars(List<Attempt> day, Attempt cur, double w, double h)
        {
            Svg s = new Svg(w, h);
            double lo = day.Min(x => x.Main), hi = day.Max(x => x.Main);
            double y0 = Math.Floor(lo * 5 - 1) / 5, y1 = Math.Ceiling(hi * 5 + 0.6) / 5;
            double step = y1 - y0 > 2 ? 0.5 : 0.2;
            Plot p = new Plot(s, 34, 8, w - 6, h - 18, 0.5, day.Count + 0.5, y0, y1);
            p.Grid(Steps(y0, y1, step), v => Num(v, "0.0"), double.NaN);
            double bw = Math.Min(34, (p.R - p.L) / day.Count * 0.55);
            // (2.56.15) In their order (their numbers are the ones of the window: not always 1, 2, 3…).
            for (int k = 0; k < day.Count; k++)
            {
                Attempt x = day[k];
                double xx = p.X(k + 1);
                s.Rect(xx - bw / 2, p.Y(x.Main), bw, p.B - p.Y(x.Main), x == cur ? Acc : "#cfd8e0", 2);
                s.Text(xx, p.Y(x.Main) - 4, Num(x.Main, "0.00"), 8, 600, Ink, "middle");
                s.Text(xx, p.B + 12, x.Number.ToString(ci), 8, 400, Muted, "middle");
            }

            return s.ToString();
        }

        /// <summary>What changed over the day, in a few lines: the fastest and the slowest; from the fastest to the last one.</summary>
        private static List<string> Changes(List<Attempt> day, Attempt cur)
        {
            List<string> lines = new List<string>();
            if (day.Count < 2)
                return lines;

            Attempt fast = day.OrderBy(x => x.Main).First(), slow = day.OrderBy(x => x.Main).Last(), last = day[day.Count - 1];
            if (slow.Main - fast.Main < 0.005)
                lines.Add(string.Format(SwimLang.T("Ίδιος χρόνος σε όλες: {0} s."), Num(fast.Main, "0.00")));
            else
                lines.Add(string.Format(SwimLang.T("Ταχύτερη η {0}η ({1} s)· η {2}η {3} s ({4} s)."), fast.Number, Num(fast.Main, "0.00"), slow.Number, Num(slow.Main, "0.00"),
                    "+" + Num(slow.Main - fast.Main, "0.00")));
            Attempt from = fast != last ? fast : day[0];
            if (from != last)
            {
                string head = string.Format(SwimLang.T("Από την {0}η στην {1}η:"), from.Number, last.Number) + " ";
                if (!double.IsNaN(from.A.StrokeRate) && !double.IsNaN(last.A.StrokeRate))
                    lines.Add(head + SwimLang.T("συχνότητα") + " " + Num(from.A.StrokeRate, "0.0") + " → " + Num(last.A.StrokeRate, "0.0") + " " + SwimLang.T("κ/λ") +
                        (!double.IsNaN(from.A.CycleLength) && !double.IsNaN(last.A.CycleLength) ? ", " + SwimLang.T("μήκος κύκλου") + " ≈ " + Num(from.A.CycleLength, "0.00") + " → ≈ " + Num(last.A.CycleLength, "0.00") + " m" : "") + ".");
                if (!double.IsNaN(from.Under) && !double.IsNaN(last.Under))
                    lines.Add(SwimLang.T("Υποβρύχια") + ": " + Num(from.Under, "0.00") + " → " + Num(last.Under, "0.00") + " s" +
                        (from.Kicks > 0 || last.Kicks > 0 ? ", " + from.Kicks.ToString(ci) + " → " + last.Kicks.ToString(ci) + " " + SwimLang.T("κτυπήματα") : "") +
                        (!double.IsNaN(from.BreakoutAt) && !double.IsNaN(last.BreakoutAt) ? ", " + SwimLang.T("έξοδος") + " ≈ " + Num(from.BreakoutAt, "0.0") + " → ≈ " + Num(last.BreakoutAt, "0.0") + " m" : "") + ".");
                if (!double.IsNaN(from.A.RollLeft) && !double.IsNaN(last.A.RollLeft) && !double.IsNaN(from.A.RollRight) && !double.IsNaN(last.A.RollRight))
                    lines.Add(SwimLang.T("Ρολάρισμα: η διαφορά αριστερά - δεξιά") + " " + Num(Math.Abs(from.A.RollLeft - from.A.RollRight), "0") + "° → " +
                        Num(Math.Abs(last.A.RollLeft - last.A.RollRight), "0") + "°" + ".");
            }

            return lines;
        }
        #endregion

        #region Small helpers
        private sealed class Svg
        {
            private readonly StringBuilder b = new StringBuilder();
            private readonly double width, height;

            public Svg(double width, double height)
            {
                this.width = width;
                this.height = height;
            }

            public void Line(double x1, double y1, double x2, double y2, string stroke, double w, string dash = null)
            {
                b.Append("<line x1=\"").Append(F(x1)).Append("\" y1=\"").Append(F(y1)).Append("\" x2=\"").Append(F(x2)).Append("\" y2=\"").Append(F(y2))
                    .Append("\" stroke=\"").Append(stroke).Append("\" stroke-width=\"").Append(F(w)).Append('"');
                if (dash != null)
                    b.Append(" stroke-dasharray=\"").Append(dash).Append('"');
                b.Append("/>");
            }

            public void Rect(double x, double y, double w, double h, string fill, double rx = 0, string stroke = null)
            {
                b.Append("<rect x=\"").Append(F(x)).Append("\" y=\"").Append(F(y)).Append("\" width=\"").Append(F(Math.Max(0, w))).Append("\" height=\"").Append(F(Math.Max(0, h)))
                    .Append("\" fill=\"").Append(fill).Append('"');
                if (rx > 0)
                    b.Append(" rx=\"").Append(F(rx)).Append('"');
                if (stroke != null)
                    b.Append(" stroke=\"").Append(stroke).Append('"');
                b.Append("/>");
            }

            public void Poly(IList<PointF> pts, string stroke, double w, string fill = "none", double fillOpacity = 1)
            {
                if (pts.Count < 2)
                    return;

                b.Append("<path d=\"M");
                for (int i = 0; i < pts.Count; i++)
                    b.Append(i > 0 ? " L" : "").Append(F(pts[i].X)).Append(' ').Append(F(pts[i].Y));
                if (fill != "none")
                    b.Append(" Z");
                b.Append("\" fill=\"").Append(fill).Append('"');
                if (fill != "none" && fillOpacity < 1)
                    b.Append(" fill-opacity=\"").Append(F(fillOpacity)).Append('"');
                b.Append(" stroke=\"").Append(stroke).Append("\" stroke-width=\"").Append(F(w)).Append("\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/>");
            }

            public void Circle(double x, double y, double r, string fill, string stroke = null, double w = 1.5)
            {
                b.Append("<circle cx=\"").Append(F(x)).Append("\" cy=\"").Append(F(y)).Append("\" r=\"").Append(F(r)).Append("\" fill=\"").Append(fill).Append('"');
                if (stroke != null)
                    b.Append(" stroke=\"").Append(stroke).Append("\" stroke-width=\"").Append(F(w)).Append('"');
                b.Append("/>");
            }

            public void Text(double x, double y, string text, double size, int weight, string fill, string anchor = null, double spacing = 0, string family = null)
            {
                b.Append("<text x=\"").Append(F(x)).Append("\" y=\"").Append(F(y)).Append("\" font-size=\"").Append(F(size)).Append("\" font-weight=\"").Append(weight)
                    .Append("\" fill=\"").Append(fill).Append('"');
                if (anchor != null)
                    b.Append(" text-anchor=\"").Append(anchor).Append('"');
                if (spacing > 0)
                    b.Append(" letter-spacing=\"").Append(F(spacing * size)).Append('"');
                if (family != null)
                    b.Append(" font-family=\"").Append(family.Replace("\"", "'")).Append('"');
                b.Append('>').Append(E(text)).Append("</text>");
            }

            public override string ToString()
            {
                // (2.56.17) Shown Grow times larger than drawn (the text and the lines with them, the layout as before).
                return "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"" + F(width * Grow) + "\" height=\"" + F(height * Grow) + "\" viewBox=\"0 0 " + F(width) + " " + F(height) + "\">" + b + "</svg>";
            }
        }

        /// <summary>A chart in an SVG: its place and its scales.</summary>
        private sealed class Plot
        {
            public readonly Svg S;
            public readonly double L, T, R, B, X0, X1, Y0, Y1;

            public Plot(Svg s, double l, double t, double r, double b, double x0, double x1, double y0, double y1)
            {
                S = s;
                L = l;
                T = t;
                R = r;
                B = b;
                X0 = x0;
                X1 = x1 > x0 ? x1 : x0 + 1;
                Y0 = y0;
                Y1 = y1 > y0 ? y1 : y0 + 1;
            }

            public double X(double x)
            {
                return L + (x - X0) / (X1 - X0) * (R - L);
            }

            public double Y(double y)
            {
                return B - (y - Y0) / (Y1 - Y0) * (B - T);
            }

            public void Grid(IEnumerable<double> ys, Func<double, string> format, double zero)
            {
                foreach (double v in ys)
                {
                    double y = Y(v);
                    S.Line(L, y, R, y, !double.IsNaN(zero) && Math.Abs(v - zero) < 1e-9 ? AxisLine : Rule, 0.8);
                    S.Text(L - 6, y + 3, format(v), 8, 400, Muted, "end");
                }
            }

            public void XTicks(IList<double> xs, Func<double, string> format, string unit)
            {
                for (int k = 0; k < xs.Count; k++)
                {
                    double x = X(xs[k]);
                    S.Line(x, B, x, B + 3, AxisLine, 0.8);
                    S.Text(x, B + 12, format(xs[k]) + (k == xs.Count - 1 ? unit : ""), 8, 400, Muted, "middle");
                }
            }
        }

        /// <summary>The values from a to b (both included) every step.</summary>
        private static List<double> Steps(double a, double b, double step)
        {
            List<double> list = new List<double>();
            if (step <= 0)
                return list;

            for (int k = 0; k < 200; k++)
            {
                double v = Math.Round((a + k * step) * 1e6) / 1e6;
                if (v > b + 1e-9)
                    break;
                list.Add(v);
            }

            return list;
        }

        private static double MaxOf(double[] y, double[] t, double from, double to)
        {
            double m = 0;
            for (int i = 0; i < y.Length && i < t.Length; i++)
            {
                if (t[i] >= from && t[i] <= to && !double.IsNaN(y[i]))
                    m = Math.Max(m, y[i]);
            }

            return m;
        }

        /// <summary>
        /// About how wide a text is on the page (px): the letters of Inter at their size, capitals and bold wider, with the spacing of
        /// the letters (em); to keep the names of the marks clear of each other.
        /// </summary>
        private static double Width(string text, double size, bool bold, double spacing)
        {
            double w = 0;
            foreach (char c in text ?? "")
            {
                double k;
                if (c == ' ')
                    k = 0.27;
                else if (char.IsDigit(c))
                    k = 0.58;
                else if (char.IsUpper(c))
                    k = 0.68;
                else if (char.IsLetter(c))
                    k = 0.54;
                else
                    k = 0.36;
                w += (k * (bold ? 1.06 : 1.0) + spacing) * size;
            }

            return w;
        }

        private static KeyValuePair<string, string> Pair(string key, string value)
        {
            return new KeyValuePair<string, string>(key, value);
        }

        private static string Num(double v, string format)
        {
            if (double.IsNaN(v) || double.IsInfinity(v))
                return "–";
            string s = v.ToString(format, ci);
            return s.StartsWith("-", StringComparison.Ordinal) && s.Trim('-', '0', '.').Length == 0 ? s.Substring(1) : s;
        }

        private static string Signed(double v, string format)
        {
            string s = Num(v, format);
            return v > 0 && s != "–" && s.Trim('0', '.').Length > 0 ? "+" + s : s;
        }

        private static string F(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v))
                return "0";
            string s = v.ToString("0.#", ci);
            return s == "-0" ? "0" : s;
        }

        private static string E(string text)
        {
            return WebUtility.HtmlEncode(text ?? "");
        }

        private static string StyleName(string style)
        {
            switch (style)
            {
                case "bk": return SwimLang.T("ύπτιο");
                case "br": return SwimLang.T("πρόσθιο");
                case "fly": return SwimLang.T("πεταλούδα");
                default: return SwimLang.T("ελεύθερο");
            }
        }
        #endregion
    }
}
