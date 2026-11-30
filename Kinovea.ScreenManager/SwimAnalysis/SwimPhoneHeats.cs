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
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.43.0) The heat of a video of the phone, from the label of the shortcut «Σειρά» made just before it (a QR code in the photos,
    /// SwimHeatLabel), kept with the analyses of the video (SwimVideoFile.Heat): its event goes into the new analyses of the video and,
    /// once the analyst gives the lane, the official times of its swimmer from the KOE live results.
    /// </summary>
    public class SwimPhoneHeat
    {
        public const string SourceLabel = "label";
        public const string SourceChosen = "chosen";

        /// <summary>The competition and the heat in the KOE live results (CompetitionCode, UnitCode).</summary>
        public string Competition = "";
        public string Unit = "";

        /// <summary>The day of the heat ("yyyy-MM-dd") and its title ("200 Ελεύθερο Γυναικών · Τελικός Α").</summary>
        public string Day = "";
        public string Label = "";

        /// <summary>When the label was made and when the video began (ISO 8601 with the time zone; "" when not known).</summary>
        public string LabelTime = "";
        public string Recorded = "";

        /// <summary>"label": the label just before the video; "chosen": chosen at the import (a video without a label of its own).</summary>
        public string Source = SourceLabel;

        /// <summary>The official times of the heat go into the analysis when its lane is given (the choice of the import).</summary>
        public bool Official = true;

        /// <summary>
        /// The event of the heat, from the program of the live results at the import, else from the title (0 or "" when not known): the
        /// whole distance (a relay: legs x leg), the style ("fs", "bk", "br", "fly", "im"), the gender ("M", "F", "X"), the round
        /// ("heats", "semi", "final", "timed").
        /// </summary>
        public int Distance;
        public bool Relay;
        public string Style = "";
        public string Gender = "";
        public string Round = "";

        /// <summary>The competition's name and city (read from the live results at the import; "" when not read).</summary>
        public string CompetitionName = "";
        public string City = "";

        /// <summary>The page of the heat in the KOE live results (its results), else of its competition.</summary>
        [JsonIgnore]
        public string Link
        {
            get { return SwimPhoneHeats.KoeLink(Competition, Unit); }
        }

        /// <summary>The competition's code as a number (0 when it is not one).</summary>
        [JsonIgnore]
        public int CompetitionCode
        {
            get
            {
                int code;
                return int.TryParse((Competition ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out code) ? code : 0;
            }
        }

        /// <summary>The day of the heat (null when not known).</summary>
        [JsonIgnore]
        public DateTime? Date
        {
            get { return SwimPhoneHeats.ParseDay(Day); }
        }

        /// <summary>The event as the details of a race take it: distance, style, gender, round, day, competition and city.</summary>
        public SwimEventInfo Event()
        {
            SwimEventInfo ev = new SwimEventInfo();
            ev.Distance = Distance;
            ev.Relay = Relay;
            ev.Style = Style ?? "";
            ev.Gender = Gender == "M" || Gender == "F" ? Gender : "";
            ev.Round = Round == "timed" ? "final" : (Round ?? "");
            ev.Date = Date;
            ev.Competition = (CompetitionName ?? "").Trim();
            ev.Location = (City ?? "").Trim();
            return ev;
        }

        public SwimPhoneHeat Copy()
        {
            return (SwimPhoneHeat)MemberwiseClone();
        }
    }

    /// <summary>
    /// (2.43.0) A label of the shortcut «Σειρά»: the text of the QR code it saves in the photos just before a video,
    /// "KSW2;competition;heat;day;title in base64url;time of the label" (Apps Script 2.29.0; the shortcut adds the time). A label
    /// "KSW1;…" with its title as it is is read too.
    /// </summary>
    public class SwimHeatLabel
    {
        public string Competition = "";
        public string Unit = "";
        public string Day = "";
        public string Label = "";

        /// <summary>When the label was made (the phone's clock, with its time zone); null when it has no time.</summary>
        public DateTimeOffset? Taken;

        /// <summary>The image of the label.</summary>
        public string File = "";

        /// <summary>The label of a text (null when it is not one).</summary>
        public static SwimHeatLabel Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            string[] parts = text.Trim().Split(';');
            if (parts.Length < 5)
                return null;

            string kind = parts[0].Trim().ToUpperInvariant();
            if (kind != "KSW1" && kind != "KSW2")
                return null;

            // The time of the label is the last part (the shortcut adds it); the title of a KSW1 label keeps the ';' it has.
            DateTimeOffset? taken = null;
            int end = parts.Length;
            if (parts.Length >= 6)
            {
                taken = SwimPhoneHeats.ParseStamp(parts[parts.Length - 1]);
                if (taken.HasValue)
                    end = parts.Length - 1;
            }

            string title = string.Join(";", parts, 4, end - 4).Trim();
            if (kind == "KSW2")
                title = SwimPhoneHeats.FromBase64Url(title);
            if (string.IsNullOrWhiteSpace(title))
                return null;

            SwimHeatLabel label = new SwimHeatLabel
            {
                Competition = parts[1].Trim(),
                Unit = parts[2].Trim(),
                Day = parts[3].Trim(),
                Label = Regex.Replace(title.Trim(), @"\s+", " "),
                Taken = taken
            };

            if (!Regex.IsMatch(label.Competition, @"^\d{1,9}$") || label.Unit.Length == 0 || label.Unit.Length > 80 ||
                !SwimPhoneHeats.ParseDay(label.Day).HasValue)
                return null;

            return label;
        }
    }

    /// <summary>(2.43.0) A video of the folder of the phone: when it began, its length, the label before it.</summary>
    public class SwimPhoneVideo
    {
        public string File = "";

        /// <summary>When it began (the phone's clock); null when it is not known.</summary>
        public DateTimeOffset? Start;

        /// <summary>Where the start comes from: "apple" (the start of the recording, as the phone writes it), "movie" (the time of the movie), "".</summary>
        public string StartFrom = "";
        public double Seconds;

        /// <summary>The label just before it (null: none).</summary>
        public SwimHeatLabel Label;

        /// <summary>The label just before it went to another video after it too (the longest): the same heat, or a label forgotten.</summary>
        public SwimHeatLabel SharedLabel;

        /// <summary>The label is long before the video (the label of a heat after it forgotten?).</summary>
        public bool LabelOld;

        /// <summary>A Live Photo or a video too short to be a race: no label goes to it.</summary>
        public bool TooShort;

        /// <summary>The heat its analyses already have (an import of before), null if none.</summary>
        public SwimPhoneHeat Existing;
    }

    /// <summary>
    /// (2.43.0) The videos of the phone with their heats (Αρχείο › Βίντεο κινητού με σειρές): the labels of the shortcut «Σειρά» read
    /// from the photos (QR codes), the start and the length of each video from its QuickTime boxes, each video with the label made just
    /// before it, the heats of the program of the live results that can be the one of a video without a label, the new names and the
    /// heat written with the analyses of the video.
    /// </summary>
    public static class SwimPhoneHeats
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public static readonly string[] VideoExtensions = { ".mov", ".mp4", ".m4v" };
        public static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        /// <summary>Photos of the phone in its own format, not read by Windows without its extension (the labels are PNG).</summary>
        public static readonly string[] OtherImageExtensions = { ".heic", ".heif" };

        /// <summary>The folder of the labels once their videos are in (under the folder of the videos).</summary>
        public const string LabelsFolder = "ετικέτες";

        /// <summary>A label longer than this before its video is checked: a label of a later heat may have been forgotten.</summary>
        public static readonly TimeSpan LabelFresh = TimeSpan.FromMinutes(45);

        /// <summary>The label and the video have the clock of the phone: a few seconds for the rounding of their times.</summary>
        public static readonly TimeSpan ClockSlack = TimeSpan.FromSeconds(3);

        /// <summary>A video shorter than this (seconds) is no race: the Live Photos of the phone are about 3 s.</summary>
        public const double ShortestVideo = 4.5;

        /// <summary>Heats of the program further than this from the start of a video without a label are not proposed (minutes).</summary>
        public const double SuggestReach = 30;

        private const long MaxImageBytes = 40L * 1024 * 1024;

        #region Labels
        /// <summary>The page of a heat in the KOE live results (its results), else of its competition; "" without a competition.</summary>
        public static string KoeLink(string competition, string unit)
        {
            string c = (competition ?? "").Trim();
            if (!Regex.IsMatch(c, @"^\d{1,9}$"))
                return "";
            return IsUnitCode(unit) ? SwimOfficialResults.KoeLive + "/#/swimming-result/1/" + c + "/" + unit.Trim()
                : SwimOfficialResults.KoeLive + "/#/athletic-sports-schedule/1/" + c;
        }

        /// <summary>A code of a heat of the KOE live results as their links carry it (36 letters, digits and dashes).</summary>
        public static bool IsUnitCode(string unit)
        {
            return Regex.IsMatch((unit ?? "").Trim(), @"^[0-9A-Fa-f\-]{36}$");
        }

        /// <summary>A day "yyyy-MM-dd" (null when it is not one).</summary>
        public static DateTime? ParseDay(string day)
        {
            DateTime d;
            return DateTime.TryParseExact((day ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : (DateTime?)null;
        }

        /// <summary>
        /// A time in ISO 8601 as the phone writes it: "2026-12-18T18:47:12+02:00" (the shortcut), "2026-12-18T18:47:12+0200" (the
        /// camera), "…Z", with or without the seconds' fraction; without a time zone, the computer's. Null when it is not one.
        /// </summary>
        public static DateTimeOffset? ParseStamp(string text)
        {
            Match m = Regex.Match((text ?? "").Trim(), @"^(\d{4}-\d{2}-\d{2})[T ](\d{2}:\d{2})(:\d{2})?(?:[.,]\d+)?\s*(Z|[+\-]\d{2}:?\d{2})?$", RegexOptions.IgnoreCase);
            if (!m.Success)
                return null;

            string local = m.Groups[1].Value + "T" + m.Groups[2].Value + (m.Groups[3].Success ? m.Groups[3].Value : ":00");
            DateTime t;
            if (!DateTime.TryParseExact(local, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                return null;

            string zone = m.Groups[4].Success ? m.Groups[4].Value.ToUpperInvariant() : "";
            if (zone.Length == 0)
                return new DateTimeOffset(t, TimeZoneInfo.Local.GetUtcOffset(t));
            if (zone == "Z")
                return new DateTimeOffset(t, TimeSpan.Zero);

            string digits = zone.Substring(1).Replace(":", "");
            int hours = int.Parse(digits.Substring(0, 2), CultureInfo.InvariantCulture);
            int minutes = int.Parse(digits.Substring(2, 2), CultureInfo.InvariantCulture);
            if (hours > 14 || minutes > 59)
                return null;
            TimeSpan offset = new TimeSpan(hours, minutes, 0);
            return new DateTimeOffset(t, zone[0] == '-' ? offset.Negate() : offset);
        }

        /// <summary>A text from its UTF-8 in base64url (with or without its padding); null when it is not one.</summary>
        public static string FromBase64Url(string text)
        {
            string s = (text ?? "").Trim().Replace('-', '+').Replace('_', '/');
            if (s.Length == 0 || !Regex.IsMatch(s, @"^[A-Za-z0-9+/]+={0,2}$"))
                return null;
            s = s.TrimEnd('=');
            s += new string('=', (4 - s.Length % 4) % 4);
            try
            {
                return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(s));
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The base64url of the UTF-8 of a text (as the Apps Script writes the title of a label).</summary>
        public static string ToBase64Url(string text)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? "")).Replace('+', '-').Replace('/', '_');
        }

        /// <summary>
        /// The text of the QR code of an image (a label of the shortcut is a PNG of the code alone), null when it has none or it cannot be
        /// read. Images far from square are not labels (the photos of the camera): not read.
        /// </summary>
        public static string ReadQr(string path)
        {
            try
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists || info.Length == 0 || info.Length > MaxImageBytes)
                    return null;

                // From memory: the file stays free (it may be moved to the labels' folder).
                using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(path)))
                using (Image image = Image.FromStream(ms, false, false))
                {
                    if (image.Width < 21 || image.Height < 21)
                        return null;
                    double ratio = (double)image.Width / image.Height;
                    if (ratio < 0.75 || ratio > 1.33)
                        return null;

                    // The code with a quiet zone around it, its modules big enough to be found (a code of a pixel per module: 53 px) and an
                    // image not too big to read fast; then larger or as black and white when not read.
                    foreach (int target in new[] { 900, 1400, 600 })
                    {
                        string text = DecodeQr(image, target, false);
                        if (!string.IsNullOrEmpty(text))
                            return text;
                    }

                    return DecodeQr(image, 900, true);
                }
            }
            catch (Exception e)
            {
                log.DebugFormat("No QR code read in {0}: {1}", Path.GetFileName(path), e.Message);
                return null;
            }
        }

        /// <summary>The image drawn on white at about 'target' pixels with a quiet zone, then the code read with OpenCV.</summary>
        private static string DecodeQr(Image image, int target, bool binary)
        {
            int side = Math.Max(image.Width, image.Height);
            double scale = (double)target / side;
            bool up = scale > 1;

            // Upscaled by a whole factor (the modules stay square and sharp).
            if (up)
                scale = Math.Max(1, Math.Floor(scale));
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
            int pad = Math.Max(16, Math.Max(w, h) / 10);

            using (Bitmap canvas = new Bitmap(w + 2 * pad, h + 2 * pad, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = up ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = up ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
                    g.DrawImage(image, new Rectangle(pad, pad, w, h));
                }

                using (OpenCvSharp.Mat color = OpenCvSharp.Extensions.BitmapConverter.ToMat(canvas))
                using (OpenCvSharp.Mat gray = new OpenCvSharp.Mat())
                using (OpenCvSharp.QRCodeDetector detector = new OpenCvSharp.QRCodeDetector())
                {
                    OpenCvSharp.Cv2.CvtColor(color, gray, OpenCvSharp.ColorConversionCodes.BGR2GRAY);
                    if (binary)
                        OpenCvSharp.Cv2.Threshold(gray, gray, 0, 255, OpenCvSharp.ThresholdTypes.Binary | OpenCvSharp.ThresholdTypes.Otsu);

                    OpenCvSharp.Point2f[] corners;
                    string text = detector.DetectAndDecode(gray, out corners, null);
                    return string.IsNullOrEmpty(text) ? null : text;
                }
            }
        }
        #endregion

        #region Videos
        /// <summary>
        /// When a video of the phone began and its length, from its QuickTime boxes: the start of the recording with its time zone as the
        /// phone writes it (com.apple.quicktime.creationdate), else the time of the movie (mvhd, UTC). False when it is not a QuickTime
        /// or MP4 file, or neither is in it.
        /// </summary>
        public static bool ReadMovie(string path, out DateTimeOffset? start, out string origin, out double seconds)
        {
            start = null;
            origin = "";
            seconds = 0;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    Box moov = Boxes(fs, 0, fs.Length).FirstOrDefault(b => b.Type == "moov");
                    if (moov.Type == null)
                        return false;

                    DateTimeOffset? movie = null;
                    string apple = null;
                    foreach (Box b in Boxes(fs, moov.Body, moov.End).ToList())
                    {
                        if (b.Type == "mvhd")
                            ReadMovieHeader(fs, b, out movie, out seconds);
                        else if (b.Type == "meta" && apple == null)
                            apple = AppleCreation(fs, b);
                        else if (b.Type == "udta" && apple == null)
                        {
                            foreach (Box u in Boxes(fs, b.Body, b.End).Where(x => x.Type == "meta").ToList())
                            {
                                apple = apple ?? AppleCreation(fs, u);
                            }
                        }
                    }

                    DateTimeOffset? recorded = ParseStamp(apple);
                    if (recorded.HasValue && recorded.Value.Year >= 2000)
                    {
                        start = recorded;
                        origin = "apple";
                    }
                    else if (movie.HasValue)
                    {
                        start = movie;
                        origin = "movie";
                    }

                    return start.HasValue || seconds > 0;
                }
            }
            catch (Exception e)
            {
                log.DebugFormat("The QuickTime boxes of {0} were not read: {1}", Path.GetFileName(path), e.Message);
                start = null;
                origin = "";
                seconds = 0;
                return false;
            }
        }

        /// <summary>A box of a QuickTime / MP4 file: its type ("moov"; the index of an item of a list of metadata as its 4 bytes), where its content begins and where it ends.</summary>
        private struct Box
        {
            public string Type;
            public uint Code;
            public long Start;
            public long Body;
            public long End;
        }

        /// <summary>The boxes between two places of the file (they stop at the first that does not fit).</summary>
        private static IEnumerable<Box> Boxes(Stream s, long start, long end)
        {
            long pos = start;
            int count = 0;
            byte[] head = new byte[16];
            while (pos + 8 <= end && count++ < 10000)
            {
                s.Seek(pos, SeekOrigin.Begin);
                if (ReadFully(s, head, 8) < 8)
                    yield break;

                long size = BigEndian(head, 0, 4);
                uint code = (uint)BigEndian(head, 4, 4);
                long header = 8;
                if (size == 1)
                {
                    if (ReadFully(s, head, 8) < 8)
                        yield break;
                    size = BigEndian(head, 0, 8);
                    header = 16;
                }
                else if (size == 0)
                {
                    size = end - pos;
                }

                if (size < header || pos + size > end)
                    yield break;

                yield return new Box { Type = TypeName(code), Code = code, Start = pos, Body = pos + header, End = pos + size };
                pos += size;
            }
        }

        private static string TypeName(uint code)
        {
            char[] c = new char[4];
            for (int i = 0; i < 4; i++)
                c[i] = (char)((code >> (24 - 8 * i)) & 0xFF);
            return new string(c);
        }

        private static int ReadFully(Stream s, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = s.Read(buffer, read, count - read);
                if (n <= 0)
                    break;
                read += n;
            }

            return read;
        }

        private static long BigEndian(byte[] b, int offset, int count)
        {
            long v = 0;
            for (int i = 0; i < count; i++)
                v = (v << 8) | b[offset + i];
            return v;
        }

        /// <summary>The time of the movie (seconds from 1904 in UTC; none when 0) and its length, from its header (version 0 or 1).</summary>
        private static void ReadMovieHeader(Stream s, Box b, out DateTimeOffset? created, out double seconds)
        {
            created = null;
            seconds = 0;
            byte[] d = new byte[32];
            s.Seek(b.Body, SeekOrigin.Begin);
            int n = ReadFully(s, d, (int)Math.Min(32, b.End - b.Body));
            long time, scale, duration;
            if (n >= 32 && d[0] == 1)
            {
                time = BigEndian(d, 4, 8);
                scale = BigEndian(d, 20, 4);
                duration = BigEndian(d, 24, 8);
            }
            else if (n >= 20 && d[0] == 0)
            {
                time = BigEndian(d, 4, 4);
                scale = BigEndian(d, 12, 4);
                duration = BigEndian(d, 16, 4);
            }
            else
            {
                return;
            }

            if (scale > 0 && duration > 0 && duration != 0xFFFFFFFFL)
                seconds = (double)duration / scale;
            if (time > 0)
            {
                DateTimeOffset t = new DateTimeOffset(1904, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(time);
                if (t.Year >= 2000 && t.Year < 2100)
                    created = t;
            }
        }

        /// <summary>
        /// The text of com.apple.quicktime.creationdate in a box of metadata (the keys, then the list of their values), null when it is
        /// not there. The box of QuickTime has its boxes at once, the one of MP4 after its version.
        /// </summary>
        private static string AppleCreation(Stream s, Box meta)
        {
            byte[] peek = new byte[8];
            s.Seek(meta.Body, SeekOrigin.Begin);
            if (ReadFully(s, peek, 8) < 8)
                return null;
            string first = Encoding.ASCII.GetString(peek, 4, 4);
            long inner = Regex.IsMatch(first, "^[a-z]{4}$") ? meta.Body : meta.Body + 4;

            List<string> keys = new List<string>();
            Box? list = null;
            foreach (Box b in Boxes(s, inner, meta.End).ToList())
            {
                if (b.Type == "keys")
                {
                    byte[] h = new byte[8];
                    s.Seek(b.Body, SeekOrigin.Begin);
                    if (ReadFully(s, h, 8) < 8)
                        continue;
                    long entries = BigEndian(h, 4, 4);
                    long pos = b.Body + 8;
                    for (long i = 0; i < entries && i < 1000 && pos + 8 <= b.End; i++)
                    {
                        s.Seek(pos, SeekOrigin.Begin);
                        if (ReadFully(s, h, 8) < 8)
                            break;
                        long size = BigEndian(h, 0, 4);
                        if (size < 8 || pos + size > b.End || size > 4096)
                            break;
                        byte[] name = new byte[size - 8];
                        ReadFully(s, name, name.Length);
                        keys.Add(Encoding.UTF8.GetString(name));
                        pos += size;
                    }
                }
                else if (b.Type == "ilst")
                {
                    list = b;
                }
            }

            int index = keys.IndexOf("com.apple.quicktime.creationdate") + 1;
            if (index <= 0 || !list.HasValue)
                return null;

            foreach (Box item in Boxes(s, list.Value.Body, list.Value.End).ToList())
            {
                if (item.Code != (uint)index)
                    continue;

                foreach (Box data in Boxes(s, item.Body, item.End).Where(x => x.Type == "data").ToList())
                {
                    // The kind of value and its locale, then the text (UTF-8).
                    long length = data.End - data.Body - 8;
                    if (length <= 0 || length > 256)
                        continue;
                    byte[] value = new byte[length];
                    s.Seek(data.Body + 8, SeekOrigin.Begin);
                    if (ReadFully(s, value, value.Length) == value.Length)
                        return Encoding.UTF8.GetString(value).Trim('\0', ' ');
                }
            }

            return null;
        }

        /// <summary>The video of a file of the folder: its start and length (from its boxes), the heat its analyses already have.</summary>
        public static SwimPhoneVideo ReadVideo(string path)
        {
            SwimPhoneVideo v = new SwimPhoneVideo { File = path };
            DateTimeOffset? start;
            string origin;
            double seconds;
            if (ReadMovie(path, out start, out origin, out seconds))
            {
                v.Start = start;
                v.StartFrom = origin;
                v.Seconds = seconds;
            }

            v.TooShort = v.Seconds > 0 && v.Seconds < ShortestVideo;
            v.Existing = ExistingHeat(path);
            return v;
        }
        #endregion

        #region Pairs
        /// <summary>
        /// Each video gets the label made just before it (its time at most a few seconds after the start of the video). Several videos
        /// after the same label: the label goes to the longest (the race; a short video before it, or the race in two videos), the others
        /// keep it as SharedLabel to be checked. A Live Photo, a video of unknown start or time from the file only: no label.
        /// </summary>
        public static void Pair(IList<SwimHeatLabel> labels, IList<SwimPhoneVideo> videos)
        {
            List<SwimHeatLabel> byTime = labels.Where(l => l != null && l.Taken.HasValue).OrderBy(l => l.Taken.Value).ToList();
            Dictionary<SwimHeatLabel, List<SwimPhoneVideo>> after = new Dictionary<SwimHeatLabel, List<SwimPhoneVideo>>();
            foreach (SwimPhoneVideo v in videos)
            {
                v.Label = null;
                v.SharedLabel = null;
                v.LabelOld = false;
                if (v.TooShort || !v.Start.HasValue || v.StartFrom == "file")
                    continue;

                SwimHeatLabel last = byTime.LastOrDefault(l => l.Taken.Value <= v.Start.Value + ClockSlack);
                if (last == null)
                    continue;

                List<SwimPhoneVideo> list;
                if (!after.TryGetValue(last, out list))
                {
                    list = new List<SwimPhoneVideo>();
                    after[last] = list;
                }

                list.Add(v);
            }

            foreach (KeyValuePair<SwimHeatLabel, List<SwimPhoneVideo>> pair in after)
            {
                SwimPhoneVideo main = pair.Value.OrderByDescending(x => x.Seconds).ThenBy(x => x.Start.Value).First();
                foreach (SwimPhoneVideo v in pair.Value)
                {
                    if (v == main)
                    {
                        v.Label = pair.Key;
                        v.LabelOld = v.Start.Value - pair.Key.Taken.Value > LabelFresh;
                    }
                    else
                    {
                        v.SharedLabel = pair.Key;
                    }
                }
            }
        }

        /// <summary>
        /// The heats of the program that can be the one of a video without its own label: of its day, starting near its start (its
        /// recording begins a little before the heat), the shortest race of the event not longer than the video; the nearest first.
        /// </summary>
        public static List<SwimOfficialUnit> Suggest(SwimPhoneVideo v, IEnumerable<SwimOfficialUnit> units, int max)
        {
            List<SwimOfficialUnit> list = new List<SwimOfficialUnit>();
            if (v == null || !v.Start.HasValue || units == null)
                return list;

            DateTime start = v.Start.Value.ToLocalTime().DateTime;
            List<KeyValuePair<double, SwimOfficialUnit>> scored = new List<KeyValuePair<double, SwimOfficialUnit>>();
            foreach (SwimOfficialUnit u in units)
            {
                if (u == null || !u.Date.HasValue || u.Date.Value.TimeOfDay == TimeSpan.Zero || u.Date.Value.Date != start.Date)
                    continue;

                double minutes = (u.Date.Value - start).TotalMinutes;
                if (Math.Abs(minutes) > SuggestReach)
                    continue;

                // A video shorter than the fastest race of the event is not the whole race of it: far after the others.
                double score = Math.Abs(minutes);
                if (v.Seconds > 0 && v.Seconds < ShortestRace(u.Distance, u.Relay))
                    score += 60;
                scored.Add(new KeyValuePair<double, SwimOfficialUnit>(score, u));
            }

            return scored.OrderBy(x => x.Key).ThenBy(x => x.Value.Date.Value).Take(Math.Max(1, max)).Select(x => x.Value).ToList();
        }

        /// <summary>The fastest a race of the distance can be (seconds, about the world records): a video shorter is not the whole race.</summary>
        public static double ShortestRace(int distance, bool relay)
        {
            if (distance <= 0)
                return 0;
            int leg = relay ? distance / 4 : distance;
            double one = leg <= 50 ? 20 : leg <= 100 ? 45 : leg <= 200 ? 100 : leg <= 400 ? 220 : leg <= 800 ? 450 : 870;
            return relay ? 4 * one * 0.95 : one;
        }
        #endregion

        #region Titles and names
        /// <summary>
        /// The event of a title of a label ("200 Ελεύθερο Γυναικών · Τελικός Α", "4x100 Μικτή Α+Γ · Juniors · Σειρά 3"): what it says,
        /// the rest empty.
        /// </summary>
        public static SwimEventInfo EventOfTitle(string title)
        {
            SwimEventInfo ev = new SwimEventInfo();
            string s = (title ?? "").Trim();
            Match m = Regex.Match(s, @"^(\d)\s*[xXχΧ×]\s*(\d{2,4})(?=\D|$)");
            if (m.Success)
            {
                ev.Relay = true;
                ev.Distance = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            }
            else
            {
                m = Regex.Match(s, @"^(\d{2,4})(?=\D|$)");
                if (m.Success)
                    ev.Distance = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }

            string first = s.Split(new[] { " · " }, StringSplitOptions.None)[0];
            if (first.Contains("Ελεύθερο"))
                ev.Style = "fs";
            else if (first.Contains("Ύπτιο"))
                ev.Style = "bk";
            else if (first.Contains("Πρόσθιο"))
                ev.Style = "br";
            else if (first.Contains("Πεταλούδα"))
                ev.Style = "fly";
            else if (first.Contains("Μικτή"))
                ev.Style = "im";

            if (first.Contains("Ανδρών"))
                ev.Gender = "M";
            else if (first.Contains("Γυναικών"))
                ev.Gender = "F";
            else if (first.Contains("Α+Γ"))
                ev.Gender = "X";

            string rest = s.Length > first.Length ? s.Substring(first.Length) : "";
            if (rest.Contains("Ημιτελικός"))
                ev.Round = "semi";
            else if (rest.Contains("Τελικός"))
                ev.Round = "final";
            else if (rest.Contains("Σειρά") || rest.Contains("Σειρές") || rest.Contains("Προκριματικ"))
                ev.Round = "heats";
            return ev;
        }

        /// <summary>The title of a heat of the program, as the Apps Script writes it for the list of the shortcut ("200 Ελεύθερο Γυναικών · Τελικός Α").</summary>
        public static string UnitTitle(SwimOfficialUnit u)
        {
            if (u == null || u.Distance <= 0)
                return "";

            string distance = u.Relay ? "4x" + (u.Distance / 4).ToString(CultureInfo.InvariantCulture) : u.Distance.ToString(CultureInfo.InvariantCulture);
            string style;
            switch (u.Style)
            {
                case "fs": style = "Ελεύθερο"; break;
                case "bk": style = "Ύπτιο"; break;
                case "br": style = "Πρόσθιο"; break;
                case "fly": style = "Πεταλούδα"; break;
                case "im": style = "Μικτή"; break;
                default: style = ""; break;
            }

            string gender = u.Gender == "M" ? "Ανδρών" : u.Gender == "F" ? "Γυναικών" : u.Gender == "X" ? "Α+Γ" : "";
            List<string> parts = new List<string> { string.Join(" ", new[] { distance, style, gender }.Where(x => x.Length > 0).ToArray()) };
            string category = CategoryTitle(u.Category);
            if (category.Length > 0)
                parts.Add(category);
            string round = RoundTitle(u);
            if (round.Length > 0)
                parts.Add(round);
            return string.Join(" · ", parts.ToArray());
        }

        /// <summary>The category when it is not the general one ("Juniors"), else "".</summary>
        private static string CategoryTitle(string category)
        {
            string s = Regex.Replace(RemoveAccents(category ?? "").ToUpperInvariant(), @"^(MEN|WOMEN|MIXED|BOYS|GIRLS)\s*-\s*", "").Trim();
            if (s.Length == 0 || Regex.IsMatch(s, "GENERAL|OPEN|ABSOLUTE|ΓΕΝΙΚ|ΑΝΟΙΧΤ|ΑΝΔΡ|ΓΥΝΑΙΚ"))
                return "";
            return s.Substring(0, 1) + s.Substring(1).ToLowerInvariant();
        }

        /// <summary>«Σειρά 3», «Ημιτελικός 1», «Τελικός Α», or "".</summary>
        private static string RoundTitle(SwimOfficialUnit u)
        {
            string phase = (u.Phase ?? "").ToUpperInvariant();
            Match m = Regex.Match(phase, @"FINAL\s*([A-D])\b");
            if (!m.Success)
                m = Regex.Match(phase, @"\b([A-D])\s*FINAL");
            string letter = m.Success ? "ΑΒΓΔ"["ABCD".IndexOf(m.Groups[1].Value[0])].ToString() : "";
            string heat = u.Heat > 0 ? " " + u.Heat.ToString(CultureInfo.InvariantCulture) : "";
            switch (u.Round)
            {
                case "timed": return heat.Length > 0 ? "Σειρά" + heat : "Σειρές";
                case "semi": return "Ημιτελικός" + heat;
                case "heats": return heat.Length > 0 ? "Σειρά" + heat : "Προκριματικά";
                case "final": return "Τελικός" + (letter.Length > 0 ? " " + letter : "");
                default: return heat.Length > 0 ? "Σειρά" + heat : "";
            }
        }

        private static string RemoveAccents(string text)
        {
            string d = (text ?? "").Normalize(NormalizationForm.FormD);
            StringBuilder b = new StringBuilder(d.Length);
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    b.Append(c);
            }

            return b.ToString().Normalize(NormalizationForm.FormC);
        }

        /// <summary>The heat of a label (its event from its title until the program of the live results is read).</summary>
        public static SwimPhoneHeat HeatOf(SwimHeatLabel label, SwimPhoneVideo video)
        {
            SwimPhoneHeat heat = new SwimPhoneHeat
            {
                Competition = label.Competition,
                Unit = label.Unit,
                Day = label.Day,
                Label = label.Label,
                LabelTime = label.Taken.HasValue ? Stamp(label.Taken.Value) : "",
                Recorded = video != null && video.Start.HasValue ? Stamp(video.Start.Value) : "",
                Source = SwimPhoneHeat.SourceLabel
            };
            SetEvent(heat, EventOfTitle(label.Label));
            return heat;
        }

        /// <summary>The heat of a heat of the program chosen for a video without its own label.</summary>
        public static SwimPhoneHeat HeatOf(SwimOfficialUnit unit, SwimPhoneVideo video)
        {
            SwimPhoneHeat heat = new SwimPhoneHeat
            {
                Competition = unit.CompetitionCode ?? "",
                Unit = unit.UnitCode ?? "",
                Day = unit.Date.HasValue ? unit.Date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
                Label = UnitTitle(unit),
                Recorded = video != null && video.Start.HasValue ? Stamp(video.Start.Value) : "",
                Source = SwimPhoneHeat.SourceChosen
            };
            SetUnit(heat, unit);
            return heat;
        }

        /// <summary>The event of a heat of the program into a heat (it is surer than its title).</summary>
        public static void SetUnit(SwimPhoneHeat heat, SwimOfficialUnit unit)
        {
            if (heat == null || unit == null || unit.Distance <= 0)
                return;
            heat.Distance = unit.Distance;
            heat.Relay = unit.Relay;
            heat.Style = unit.Style ?? "";
            heat.Gender = unit.Gender ?? "";
            heat.Round = unit.Round ?? "";
        }

        private static void SetEvent(SwimPhoneHeat heat, SwimEventInfo ev)
        {
            heat.Distance = ev.Distance;
            heat.Relay = ev.Relay;
            heat.Style = ev.Style;
            heat.Gender = ev.Gender;
            heat.Round = ev.Round;
        }

        private static string Stamp(DateTimeOffset t)
        {
            return t.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        }

        /// <summary>The new name of a video: "2026-12-18 · 200 Ελεύθερο Γυναικών · Τελικός Α.mov" (what a file name cannot have taken out).</summary>
        public static string NewName(string day, string title, string extension)
        {
            string name = SafeName(((day ?? "").Trim() + " · " + (title ?? "").Trim()).Trim(' ', '·'));
            return name + (extension ?? "").ToLowerInvariant();
        }

        /// <summary>A text as a file name: the letters a file name cannot have become '-', the spaces one, at most 150 letters.</summary>
        public static string SafeName(string text)
        {
            char[] bad = Path.GetInvalidFileNameChars();
            StringBuilder b = new StringBuilder();
            foreach (char c in text ?? "")
                b.Append(bad.Contains(c) || c < ' ' ? '-' : c);
            string s = Regex.Replace(b.ToString(), @"\s+", " ").Trim().TrimEnd('.', ' ');
            if (s.Length > 150)
                s = s.Substring(0, 150).TrimEnd('.', ' ');
            return s.Length == 0 ? "video" : s;
        }

        /// <summary>A name not taken in the folder (" (2)", " (3)"… before the extension); the video's own name is free for it.</summary>
        public static string FreeName(string folder, string name, string current)
        {
            string stem = Path.GetFileNameWithoutExtension(name);
            string extension = Path.GetExtension(name);
            string candidate = name;
            for (int i = 2; i < 1000; i++)
            {
                string path = Path.Combine(folder, candidate);
                if (string.Equals(path, current, StringComparison.OrdinalIgnoreCase) || (!File.Exists(path) && !File.Exists(path + ".swim.json")))
                    return candidate;
                candidate = stem + " (" + i.ToString(CultureInfo.InvariantCulture) + ")" + extension;
            }

            return candidate;
        }
        #endregion

        #region Files
        /// <summary>The heat the analyses of a video already have (its .swim.json beside it), null if none.</summary>
        public static SwimPhoneHeat ExistingHeat(string video)
        {
            try
            {
                string file = video + ".swim.json";
                if (!File.Exists(file))
                    return null;
                JObject o = JObject.Parse(File.ReadAllText(file, Encoding.UTF8));
                JObject heat = o["Heat"] as JObject;
                return heat == null ? null : heat.ToObject<SwimPhoneHeat>();
            }
            catch (Exception e)
            {
                log.DebugFormat("The heat of {0} was not read: {1}", Path.GetFileName(video), e.Message);
                return null;
            }
        }

        /// <summary>
        /// The heat written with the analyses of a video: in its .swim.json, what is there kept as it is (an analysis of before), else a
        /// file of analyses without any yet (the first is made with the event of the heat when the video is opened).
        /// </summary>
        public static void WriteHeat(string video, SwimPhoneHeat heat)
        {
            string file = video + ".swim.json";
            JObject o;
            if (File.Exists(file))
            {
                o = JObject.Parse(File.ReadAllText(file, Encoding.UTF8));
            }
            else
            {
                SwimVideoFile created = new SwimVideoFile();
                created.VideoPath = video;
                o = JObject.FromObject(created);
            }

            o["Heat"] = JObject.FromObject(heat);
            SwimFiles.WriteText(file, o.ToString(Formatting.Indented), Encoding.UTF8);
        }

        /// <summary>
        /// A video renamed with what goes with it: its analyses (.swim.json) and the drawings of Kinovea (.kva) when the new names are
        /// free. The new path (the same when nothing changed); an exception when the video itself cannot be renamed (open in Kinovea).
        /// </summary>
        public static string Rename(string video, string newPath)
        {
            if (string.Equals(video, newPath, StringComparison.OrdinalIgnoreCase))
                return video;

            File.Move(video, newPath);
            MoveIfFree(video + ".swim.json", newPath + ".swim.json");
            string kva = Path.Combine(Path.GetDirectoryName(video), Path.GetFileNameWithoutExtension(video) + ".kva");
            MoveIfFree(kva, Path.Combine(Path.GetDirectoryName(newPath), Path.GetFileNameWithoutExtension(newPath) + ".kva"));
            return newPath;
        }

        /// <summary>A label into the labels' folder (its name kept, " (2)"… when taken); its new path.</summary>
        public static string MoveLabel(string image)
        {
            string folder = Path.Combine(Path.GetDirectoryName(image), LabelsFolder);
            if (string.Equals(Path.GetFileName(Path.GetDirectoryName(image)), LabelsFolder, StringComparison.OrdinalIgnoreCase))
                return image;
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, FreeName(folder, Path.GetFileName(image), null));
            File.Move(image, target);
            return target;
        }

        private static void MoveIfFree(string from, string to)
        {
            try
            {
                if (File.Exists(from) && !File.Exists(to))
                    File.Move(from, to);
            }
            catch (Exception e)
            {
                log.Warn("Could not rename " + Path.GetFileName(from) + " with its video: " + e.Message);
            }
        }
        #endregion
    }
}
