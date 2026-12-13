#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.56.8) The attempts of the same athlete on the same day, of the same kind (a start, a turn) and style, each with the log of its
    /// sensor: drawn together on the charts of the window of the data of the sensor and of «όλα μαζί», the one open in cyan, each of the
    /// others in the colour of its number (it keeps it); any of them hidden by a press of its button (for the session of Kinovea).
    /// </summary>
    internal static class SwimSensorDay
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly object locker = new object();
        private static readonly HashSet<string> hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> madeWith = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Kept> cache = new Dictionary<string, Kept>(StringComparer.Ordinal);
        private static readonly List<string> cacheOrder = new List<string>();
        private const int CacheSize = 30;

        /// <summary>The most attempts of the day taken besides the one open (the latest).</summary>
        public const int MostOthers = 11;

        /// <summary>The colours of the other attempts by their number (the one open is always cyan): violet, coral, green, pink, yellow, blue.</summary>
        private static readonly Color[] palette =
        {
            Color.FromArgb(183, 156, 255), Color.FromArgb(255, 159, 107), Color.FromArgb(61, 235, 160),
            Color.FromArgb(255, 126, 182), Color.FromArgb(255, 216, 77), Color.FromArgb(127, 168, 255)
        };

        /// <summary>An attempt is hidden or shown again (any thread).</summary>
        public static event Action Changed;

        private sealed class Kept
        {
            public SwimImuAnalysis A;
            public double Horn = double.NaN;
            public string Style = "fs";
        }

        /// <summary>The colour of another attempt by its number (1, 2…).</summary>
        public static Color ColorOf(int number)
        {
            return palette[(Math.Max(1, number) - 1) % palette.Length];
        }

        #region Shown or hidden
        /// <summary>The attempt is hidden (its key: the id of its recording, else the path of its log).</summary>
        public static bool IsHidden(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;

            lock (locker)
                return hidden.Contains(key);
        }

        /// <summary>An attempt hidden when shown, shown when hidden.</summary>
        public static void Toggle(string key)
        {
            if (string.IsNullOrEmpty(key))
                return;

            lock (locker)
            {
                if (!hidden.Remove(key))
                    hidden.Add(key);
            }

            Raise();
        }

        /// <summary>The attempts given all shown.</summary>
        public static void ShowAll(IEnumerable<string> keys)
        {
            lock (locker)
            {
                foreach (string k in keys)
                {
                    if (!string.IsNullOrEmpty(k))
                        hidden.Remove(k);
                }
            }

            Raise();
        }

        /// <summary>Only one of the attempts given shown, the others hidden.</summary>
        public static void OnlyOne(string keep, IEnumerable<string> keys)
        {
            lock (locker)
            {
                foreach (string k in keys)
                {
                    if (string.IsNullOrEmpty(k))
                        continue;

                    if (string.Equals(k, keep, StringComparison.OrdinalIgnoreCase))
                        hidden.Remove(k);
                    else
                        hidden.Add(k);
                }
            }

            Raise();
        }

        private static void Raise()
        {
            Action changed = Changed;
            if (changed == null)
                return;

            try { changed(); }
            catch (Exception e) { log.Error("An attempt shown or hidden.", e); }
        }
        #endregion

        #region The attempts of the day
        /// <summary>
        /// The recordings of the same athlete as a recording, on its day, of its kind and style, with the log of their sensor on this
        /// computer, by time (it among them, the latest ones when there are many); none for a race or a recording without an athlete.
        /// </summary>
        public static List<SwimTake> SameAs(SwimTake take)
        {
            List<SwimTake> none = new List<SwimTake>();
            if (take == null || take.Details == null || take.Details.IsRace)
                return none;

            string who = (take.Details.SwimmerName ?? "").Trim();
            if (who.Length == 0)
                return none;

            string kind = take.Details.Kind ?? "", style = string.IsNullOrEmpty(take.Details.Style) ? "fs" : take.Details.Style;
            List<SwimTake> same = SwimGoProTakes.Takes.Where(t => !t.IsPart && !t.IsContinuous && t.Start.Date == take.Start.Date && t.Details != null &&
                !t.Details.IsRace && string.Equals((t.Details.SwimmerName ?? "").Trim(), who, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.Details.Kind ?? "", kind, StringComparison.Ordinal) &&
                string.Equals(string.IsNullOrEmpty(t.Details.Style) ? "fs" : t.Details.Style, style, StringComparison.OrdinalIgnoreCase) &&
                t.Sensor != null && !string.IsNullOrEmpty(t.Sensor.Path) && File.Exists(t.Sensor.Path)).OrderBy(t => t.Start).ToList();
            if (same.Count > MostOthers + 1)
            {
                // The latest ones, the recording itself among them.
                List<SwimTake> latest = same.Where(t => t.Id != take.Id).Skip(Math.Max(0, same.Count - 1 - MostOthers)).ToList();
                SwimTake itself = same.FirstOrDefault(t => t.Id == take.Id);
                if (itself != null)
                    latest.Add(itself);
                same = latest.OrderBy(t => t.Start).ToList();
            }

            return same;
        }

        /// <summary>The number of an attempt among the recordings of its athlete that day (1, 2…), as the window of the data says it; 0 without an athlete.</summary>
        public static int NumberOf(SwimTake take)
        {
            if (take == null || take.Details == null)
                return 0;

            string who = take.Details.SwimmerName;
            return string.IsNullOrWhiteSpace(who) ? 0 : SwimGoProTakes.AttemptsBefore(who, take.Start, take.Start) + 1;
        }

        /// <summary>The other attempts of a recording shown now: their ids in order (what «όλα μαζί» was made with).</summary>
        public static string Signature(SwimTake take)
        {
            if (take == null)
                return "";

            return string.Join(",", SameAs(take).Where(t => t.Id != take.Id && !IsHidden(t.Id)).Select(t => t.Id));
        }

        /// <summary>«Όλα μαζί» of a recording was made with these other attempts.</summary>
        public static void MadeWith(string takeId, string signature)
        {
            if (string.IsNullOrEmpty(takeId))
                return;

            lock (locker)
                madeWith[takeId] = signature ?? "";
        }

        /// <summary>
        /// «Όλα μαζί» of a recording shows other attempts than those shown now (made before this session of Kinovea: with all of them).
        /// </summary>
        public static bool TogetherDiffers(SwimTake take)
        {
            if (take == null)
                return false;

            string then;
            lock (locker)
            {
                if (!madeWith.TryGetValue(take.Id, out then))
                    then = null;
            }

            if (then == null)
                then = string.Join(",", SameAs(take).Where(t => t.Id != take.Id).Select(t => t.Id));
            return !string.Equals(then, Signature(take), StringComparison.Ordinal);
        }
        #endregion

        #region Analyses
        /// <summary>
        /// The analysis of the log of a recording with the distances given (as its page analyses its own), kept while the log, its
        /// companion, the distances and the lateness of the horn stay the same. Null when the log is not read.
        /// </summary>
        public static SwimImuAnalysis Analysis(string path, string styleOf, IList<KeyValuePair<double, double>> marks, double touch, out double horn, out string style)
        {
            horn = double.NaN;
            style = string.IsNullOrEmpty(styleOf) ? "fs" : styleOf;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;

            string key = Key(path, styleOf, marks, touch);
            lock (locker)
            {
                Kept k;
                if (key != null && cache.TryGetValue(key, out k))
                {
                    horn = k.Horn;
                    style = k.Style;
                    return k.A;
                }
            }

            SwimSensorTrack track = SwimSensorTrack.Load(path);
            if (track == null)
                return null;

            if (!string.IsNullOrEmpty(track.Style))
                style = track.Style;
            horn = track.Horns.Count > 0 ? track.Horns[track.Horns.Count - 1] : double.NaN;
            SwimImuAnalysis a = SwimImuAnalysis.Analyze(track.Recording, style, horn, marks, touch);
            if (key != null)
            {
                lock (locker)
                {
                    cache[key] = new Kept { A = a, Horn = horn, Style = style };
                    cacheOrder.Remove(key);
                    cacheOrder.Add(key);
                    while (cacheOrder.Count > CacheSize)
                    {
                        cache.Remove(cacheOrder[0]);
                        cacheOrder.RemoveAt(0);
                    }
                }
            }

            return a;
        }

        private static string Key(string path, string styleOf, IList<KeyValuePair<double, double>> marks, double touch)
        {
            try
            {
                FileInfo log = new FileInfo(path);
                string companion = Path.ChangeExtension(path, ".json");
                long companionTime = File.Exists(companion) ? File.GetLastWriteTimeUtc(companion).Ticks : 0;
                string m = marks == null ? "null" : string.Join(";", marks.Select(x => x.Key.ToString("R", CultureInfo.InvariantCulture) + "=" + x.Value.ToString("R", CultureInfo.InvariantCulture)));
                return string.Join("|", path.ToLowerInvariant(), log.Length.ToString(CultureInfo.InvariantCulture), log.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                    companionTime.ToString(CultureInfo.InvariantCulture), styleOf ?? "", m, touch.ToString("R", CultureInfo.InvariantCulture),
                    SwimSensorAttempts.Settings.HornLate.ToString("R", CultureInfo.InvariantCulture));
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The other attempts of a recording shown now (not hidden), each analysed as «όλα μαζί» analyses its own (its clicks, the touch
        /// of 25 m): its number, its zero (the horn, else the first movement). What was taken is given back as the signature.
        /// </summary>
        public static List<SwimSensorOther> OthersFor(SwimTake take, out string signature)
        {
            List<SwimSensorOther> others = new List<SwimSensorOther>();
            List<string> ids = new List<string>();
            signature = "";
            if (take == null)
                return others;

            foreach (SwimTake t in SameAs(take))
            {
                if (t.Id == take.Id || IsHidden(t.Id))
                    continue;

                ids.Add(t.Id);
                try
                {
                    List<KeyValuePair<double, double>> marks = SwimTakeTogether.MarksOf(t);
                    double touch = marks != null && marks.Count > 0 && marks[marks.Count - 1].Value > 22 ? marks[marks.Count - 1].Key : double.NaN;
                    double horn;
                    string style;
                    SwimImuAnalysis a = Analysis(t.Sensor.Path, t.Details != null ? t.Details.Style : "fs", marks != null && marks.Count > 0 ? marks : null, touch, out horn, out style);
                    if (a == null || a.T.Length == 0 || double.IsNaN(a.Motion) || a.Speed.Length != a.T.Length || a.Roll.Length != a.T.Length)
                        continue;

                    bool fromHorn = !double.IsNaN(horn) && horn <= a.Motion + 0.5;
                    others.Add(new SwimSensorOther { TakeId = t.Id, Number = NumberOf(t), Start = t.Start, A = a, Zero = fromHorn ? horn : a.Motion, FromHorn = fromHorn });
                }
                catch (Exception e)
                {
                    log.Error("Another attempt of the athlete could not be read for «όλα μαζί».", e);
                }
            }

            signature = string.Join(",", ids);
            return others;
        }
        #endregion

        #region Drawing
        /// <summary>The line of another attempt: thin, in its colour, without a glow.</summary>
        public static void Thin(Graphics g, List<PointF> pts, Color color, float width)
        {
            if (pts == null || pts.Count < 2)
                return;

            using (Pen p = new Pen(Color.FromArgb(235, color), width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(p, pts.ToArray());
        }

        /// <summary>A label of an attempt for the charts and the buttons: «Προσπάθεια 3».</summary>
        public static string Name(int number)
        {
            return number > 0 ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("Προσπάθεια {0}"), number) : SwimLang.T("Αυτή η καταγραφή");
        }
        #endregion
    }

    /// <summary>(2.56.8) Another attempt of the athlete on «όλα μαζί»: its analysis, its number and its zero on the clock of its sensor.</summary>
    internal sealed class SwimSensorOther
    {
        public string TakeId = "";
        public int Number;
        public DateTime Start;
        public SwimImuAnalysis A;
        public double Zero = double.NaN;
        public bool FromHorn;

        public Color Color
        {
            get { return SwimSensorDay.ColorOf(Number); }
        }
    }
}
