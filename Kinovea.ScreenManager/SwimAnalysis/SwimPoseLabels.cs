#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Kinovea.Services;
using Newtonsoft.Json;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.57.0) The 18 points of the skeleton marked by hand on pictures of the underwater videos, to train a model of our own for the
    /// swimmer under the water (the model of the program was made for people on land: it loses the body in the water). The order is the
    /// order of the marking: the head, then the right side, then the left one.
    /// </summary>
    public static class SwimPoseKeys
    {
        public const int Count = 18;
        public const int HeadTop = 0, Chin = 1;
        public const int RShoulder = 2, RElbow = 3, RWrist = 4, RFingers = 5, RHip = 6, RKnee = 7, RAnkle = 8, RToe = 9;
        public const int LShoulder = 10, LElbow = 11, LWrist = 12, LFingers = 13, LHip = 14, LKnee = 15, LAnkle = 16, LToe = 17;

        /// <summary>The names of the points of the head and of one side (the side is added by Name).</summary>
        private static readonly string[] names = { "Κορυφή κεφαλιού", "Πηγούνι", "Ώμος", "Αγκώνας", "Καρπός", "Άκρη δαχτύλων", "Ισχίο", "Γόνατο", "Αστράγαλος", "Άκρη ποδιού" };

        /// <summary>The names of the points in the files of the training (stable, never translated).</summary>
        public static readonly string[] Codes =
        {
            "head_top", "chin",
            "r_shoulder", "r_elbow", "r_wrist", "r_fingertips", "r_hip", "r_knee", "r_ankle", "r_toe",
            "l_shoulder", "l_elbow", "l_wrist", "l_fingertips", "l_hip", "l_knee", "l_ankle", "l_toe"
        };

        /// <summary>The lines of the skeleton (the neck, from the chin to the middle of the shoulders, is drawn apart).</summary>
        public static readonly int[][] Bones =
        {
            new[] { HeadTop, Chin },
            new[] { RShoulder, LShoulder }, new[] { RHip, LHip },
            new[] { RShoulder, RElbow }, new[] { RElbow, RWrist }, new[] { RWrist, RFingers }, new[] { RShoulder, RHip },
            new[] { RHip, RKnee }, new[] { RKnee, RAnkle }, new[] { RAnkle, RToe },
            new[] { LShoulder, LElbow }, new[] { LElbow, LWrist }, new[] { LWrist, LFingers }, new[] { LShoulder, LHip },
            new[] { LHip, LKnee }, new[] { LKnee, LAnkle }, new[] { LAnkle, LToe }
        };

        public static bool IsRight(int k)
        {
            return k >= RShoulder && k <= RToe;
        }

        public static bool IsLeft(int k)
        {
            return k >= LShoulder && k <= LToe;
        }

        /// <summary>The same point on the other side (the points of the head stay).</summary>
        public static int Mirror(int k)
        {
            if (IsRight(k))
                return k + 8;
            if (IsLeft(k))
                return k - 8;
            return k;
        }

        /// <summary>The name of a point in the language of the analysis, with its side ("Ώμος Δ").</summary>
        public static string Name(int k)
        {
            if (k < 0 || k >= Count)
                return "";

            string n = SwimLang.T(names[IsLeft(k) ? k - 8 : k]);
            if (IsRight(k))
                return SwimLang.F($"{n} Δ");
            if (IsLeft(k))
                return SwimLang.F($"{n} Α");
            return n;
        }
    }

    /// <summary>(2.57.0) What is known of a point of a picture.</summary>
    public static class SwimPoseState
    {
        /// <summary>Not placed yet.</summary>
        public const int Unset = 0;

        /// <summary>Hidden behind the body or the bubbles: placed where it should be (an estimate).</summary>
        public const int Hidden = 1;

        /// <summary>Seen and placed.</summary>
        public const int Visible = 2;

        /// <summary>Neither seen nor guessed (out of the picture): no place.</summary>
        public const int Out = 3;
    }

    /// <summary>(2.57.0) A video of the dataset (one camera, one recording).</summary>
    public sealed class SwimPoseClip
    {
        /// <summary>Its key: the start of the SHA-1 of its path (the names of the files of its pictures, without the name of anyone).</summary>
        public string Key = "";
        public string Path = "";
        public string Athlete = "";

        /// <summary>"fly", "bk", "br", "fs" (the codes of the recordings), "" not known.</summary>
        public string Style = "";

        /// <summary>"start", "turn", "swim", "" not known.</summary>
        public string Kind = "";

        /// <summary>"side", "front", "below", "" not known.</summary>
        public string View = "";

        /// <summary>1: under the water, 0: not (left out of the marking), -1: not known yet.</summary>
        public int Underwater = -1;

        /// <summary>Why it is left out without being looked at (a video of two cameras side by side, graphics on it); "" none.</summary>
        public string Note = "";

        public double Duration;
        public double Fps;
        public int Width;
        public int Height;
        public long Bytes;

        /// <summary>The seconds of the pictures chosen to be marked, null while not chosen.</summary>
        public List<double> Picks;

        /// <summary>The side towards the camera ("R", "L"), "" not known yet.</summary>
        public string Near = "";

        /// <summary>Why it could not be read ("" when all went well).</summary>
        public string Error = "";
    }

    /// <summary>(2.57.0) A picture of a video with its 18 points.</summary>
    public sealed class SwimPoseFrame
    {
        public const string Todo = "todo";
        public const string Done = "done";
        public const string Bad = "bad";

        public string Id = "";
        public string Clip = "";

        /// <summary>The second of the picture in its video.</summary>
        public double Time;

        public int Width;
        public int Height;

        /// <summary>The picture, from the folder of the dataset ("images/….jpg").</summary>
        public string Image = "";

        public string Status = Todo;

        /// <summary>The points (pixels of the picture) and what is known of each (SwimPoseState).</summary>
        public float[] X = new float[SwimPoseKeys.Count];
        public float[] Y = new float[SwimPoseKeys.Count];
        public int[] S = new int[SwimPoseKeys.Count];

        /// <summary>The points proposed and not looked at yet (they count as they are when the picture is accepted).</summary>
        public bool[] P = new bool[SwimPoseKeys.Count];

        /// <summary>The middle of what moves in the picture (the swimmer, pixels of the picture; -1: not known): the proposals follow it.</summary>
        public float CenterX = -1;
        public float CenterY = -1;

        /// <summary>When it was accepted, and the seconds spent on it.</summary>
        public DateTime? DoneAt;
        public double Seconds;

        /// <summary>Where the proposals came from: "", "between" (two marked pictures of the video), "near" (the nearest one), "model".</summary>
        public string Source = "";

        /// <summary>The points placed (not Unset).</summary>
        public int Placed()
        {
            int n = 0;
            for (int k = 0; k < SwimPoseKeys.Count; k++)
            {
                if (S[k] != SwimPoseState.Unset)
                    n++;
            }

            return n;
        }

        /// <summary>A point with a place in the picture (seen or estimated).</summary>
        public bool HasPlace(int k)
        {
            return k >= 0 && k < SwimPoseKeys.Count && (S[k] == SwimPoseState.Visible || S[k] == SwimPoseState.Hidden);
        }

        /// <summary>The points as text (for the undo).</summary>
        public string Snapshot()
        {
            return JsonConvert.SerializeObject(new object[] { X, Y, S, P });
        }

        public void Restore(string snapshot)
        {
            try
            {
                Newtonsoft.Json.Linq.JArray a = Newtonsoft.Json.Linq.JArray.Parse(snapshot);
                float[] x = a[0].ToObject<float[]>();
                float[] y = a[1].ToObject<float[]>();
                int[] s = a[2].ToObject<int[]>();
                bool[] p = a[3].ToObject<bool[]>();
                if (x.Length != SwimPoseKeys.Count || y.Length != SwimPoseKeys.Count || s.Length != SwimPoseKeys.Count || p.Length != SwimPoseKeys.Count)
                    return;

                X = x;
                Y = y;
                S = s;
                P = p;
            }
            catch (Exception)
            {
                // Not a snapshot of the points: nothing changes.
            }
        }

        /// <summary>The right and the left sides exchanged (the model, or the eye, took one for the other).</summary>
        public void SwapSides()
        {
            for (int k = SwimPoseKeys.RShoulder; k <= SwimPoseKeys.RToe; k++)
            {
                int m = SwimPoseKeys.Mirror(k);
                float x = X[k], y = Y[k];
                int s = S[k];
                bool p = P[k];
                X[k] = X[m];
                Y[k] = Y[m];
                S[k] = S[m];
                P[k] = P[m];
                X[m] = x;
                Y[m] = y;
                S[m] = s;
                P[m] = p;
            }
        }

        /// <summary>The arrays of the right length (a file of before, written by hand).</summary>
        public void Repair()
        {
            X = Fit(X);
            Y = Fit(Y);
            if (S == null || S.Length != SwimPoseKeys.Count)
            {
                int[] s = new int[SwimPoseKeys.Count];
                if (S != null)
                    Array.Copy(S, s, Math.Min(S.Length, s.Length));
                S = s;
            }

            if (P == null || P.Length != SwimPoseKeys.Count)
                P = new bool[SwimPoseKeys.Count];

            for (int k = 0; k < SwimPoseKeys.Count; k++)
            {
                if (S[k] < SwimPoseState.Unset || S[k] > SwimPoseState.Out)
                    S[k] = SwimPoseState.Unset;
            }

            if (Status != Todo && Status != Done && Status != Bad)
                Status = Todo;
        }

        private static float[] Fit(float[] a)
        {
            if (a != null && a.Length == SwimPoseKeys.Count)
                return a;

            float[] b = new float[SwimPoseKeys.Count];
            if (a != null)
                Array.Copy(a, b, Math.Min(a.Length, b.Length));
            return b;
        }
    }

    /// <summary>(2.57.0) The numbers of the marking so far.</summary>
    public sealed class SwimPoseTotals
    {
        public int Done;
        public int Bad;
        public int Todo;
        public int Clips;
        public int ClipsUnknown;
        public int Athletes;
        public int Held;
        public int DoneToday;
        public double SecondsToday;
        public double SecondsPerFrame;
        public readonly Dictionary<string, int> ByStyle = new Dictionary<string, int>();
        public readonly Dictionary<string, int> ByKind = new Dictionary<string, int>();
    }

    /// <summary>
    /// (2.57.0) The dataset of the marked pictures: its folder (dataset.json, the pictures in "images", the small pictures of the videos
    /// in "thumbs", a copy of the file of each day in "backup"). Everything stays on this computer.
    /// </summary>
    public sealed class SwimPoseDataset
    {
        public const string FileName = "dataset.json";
        public const int DefaultTarget = 1200;

        public int Version = 1;
        public List<string> Folders = new List<string>();
        public List<SwimPoseClip> Clips = new List<SwimPoseClip>();
        public List<SwimPoseFrame> Frames = new List<SwimPoseFrame>();

        /// <summary>The athletes kept for the check (Plain of their names): the model never sees them in its training.</summary>
        public List<string> Held = new List<string>();

        public int Target = DefaultTarget;

        /// <summary>The names of the points, for the training.</summary>
        public string[] Keypoints = (string[])SwimPoseKeys.Codes.Clone();

        [JsonIgnore]
        public string Root = "";

        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>The dataset of a folder (a new one when it has none).</summary>
        public static SwimPoseDataset Open(string root)
        {
            Directory.CreateDirectory(root);
            SwimPoseDataset d = SwimFiles.ReadJson<SwimPoseDataset>(Path.Combine(root, FileName)) ?? new SwimPoseDataset();
            d.Root = root;
            d.Repair();
            return d;
        }

        public void Save()
        {
            string path = Path.Combine(Root, FileName);
            try
            {
                SwimFiles.BackupDaily(path, Path.Combine(Root, "backup"), "dataset", ".json", 60, 512L * 1024 * 1024);
            }
            catch (Exception e)
            {
                log.Error("The copy of the day of the dataset of the skeleton.", e);
            }

            Keypoints = (string[])SwimPoseKeys.Codes.Clone();
            string json = JsonConvert.SerializeObject(this, Formatting.None);
            SwimFiles.WriteText(path, json, new UTF8Encoding(false), true);
        }

        private void Repair()
        {
            if (Folders == null)
                Folders = new List<string>();
            if (Clips == null)
                Clips = new List<SwimPoseClip>();
            if (Frames == null)
                Frames = new List<SwimPoseFrame>();
            if (Held == null)
                Held = new List<string>();
            if (Target <= 0)
                Target = DefaultTarget;

            Clips.RemoveAll(c => c == null || string.IsNullOrEmpty(c.Key));
            Frames.RemoveAll(f => f == null || string.IsNullOrEmpty(f.Id));
            Clips = Clips.GroupBy(c => c.Key).Select(g => g.First()).ToList();
            Frames = Frames.GroupBy(f => f.Id).Select(g => g.First()).ToList();
            foreach (SwimPoseFrame f in Frames)
                f.Repair();
        }

        public string ImagesFolder
        {
            get { return Path.Combine(Root, "images"); }
        }

        public string ThumbsFolder
        {
            get { return Path.Combine(Root, "thumbs"); }
        }

        public string ImagePath(SwimPoseFrame f)
        {
            return Path.Combine(Root, f.Image.Replace('/', Path.DirectorySeparatorChar));
        }

        public string ThumbPath(SwimPoseClip c)
        {
            return Path.Combine(ThumbsFolder, c.Key + ".jpg");
        }

        public SwimPoseClip Clip(string key)
        {
            return Clips.FirstOrDefault(c => c.Key == key);
        }

        /// <summary>The pictures of a video in their order.</summary>
        public List<SwimPoseFrame> FramesOf(string key)
        {
            return Frames.Where(f => f.Clip == key).OrderBy(f => f.Time).ToList();
        }

        /// <summary>The videos to mark: under the water first, then those not known yet; the others left out.</summary>
        public IEnumerable<SwimPoseClip> Usable()
        {
            return Clips.Where(c => c.Underwater != 0 && string.IsNullOrEmpty(c.Error));
        }

        #region Folders
        private static readonly string[] videoExtensions = { ".mp4", ".mov", ".mts", ".m4v", ".avi", ".mkv" };

        /// <summary>
        /// The videos of the folders (and of their folders) added to the dataset: their kind guessed from their names (Guess). The videos
        /// already in it stay as they are. Returns the number of the new ones.
        /// </summary>
        public int Scan(IEnumerable<string> folders)
        {
            List<string> files = new List<string>();
            foreach (string folder in folders)
            {
                if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                    continue;

                if (!Folders.Any(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase)))
                    Folders.Add(folder);
                files.AddRange(Videos(folder));
            }

            return AddFiles(files);
        }

        /// <summary>The videos not in the dataset yet added to it, their kind guessed from their names. Returns the number of the new ones.</summary>
        public int AddFiles(IEnumerable<string> files)
        {
            HashSet<string> known = new HashSet<string>(Clips.Select(c => c.Key));
            Dictionary<string, SwimTake> takes = null;
            int added = 0;
            foreach (string file in files)
            {
                string key = KeyOf(file);
                if (known.Contains(key))
                    continue;

                SwimPoseClip c = new SwimPoseClip { Key = key, Path = file };
                try
                {
                    c.Bytes = new FileInfo(file).Length;
                }
                catch (Exception)
                {
                    // Its size is not needed to mark it.
                }

                Guess(c);
                if (takes == null)
                    takes = TakesByVideo();
                SwimTake take;
                if (takes.TryGetValue(file, out take))
                    FromTake(c, take);
                Clips.Add(c);
                known.Add(key);
                added++;
            }

            AutoHold();
            return added;
        }

        /// <summary>The recordings of the program by the paths of their videos (the details given before the recording).</summary>
        private static Dictionary<string, SwimTake> TakesByVideo()
        {
            Dictionary<string, SwimTake> map = new Dictionary<string, SwimTake>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (SwimTake t in SwimGoProTakes.Takes)
                {
                    foreach (SwimTakeCamera camera in t.Cameras)
                    {
                        foreach (string target in camera.Targets ?? new List<string>())
                        {
                            if (!string.IsNullOrEmpty(target) && !map.ContainsKey(target))
                                map[target] = t;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                log.Debug("The recordings could not be read for the marking of the skeleton: " + e.Message);
            }

            return map;
        }

        /// <summary>The style, the start or the turn and the athlete of a video of a recording of the program (better than its name).</summary>
        public static void FromTake(SwimPoseClip c, SwimTake take)
        {
            if (take == null || take.Details == null)
                return;

            string style = take.Details.Style ?? "";
            if (style == "fly" || style == "bk" || style == "br" || style == "fs")
                c.Style = style;
            if (take.Details.Kind == SwimTakeDetails.KindStart || take.Details.Kind == SwimTakeDetails.KindTurn)
                c.Kind = take.Details.Kind;
            if (!string.IsNullOrWhiteSpace(take.Details.Athlete))
                c.Athlete = take.Details.Athlete.Trim();
        }

        /// <summary>The videos under a folder, in the order of their paths (the folders that cannot be read are passed by).</summary>
        public List<string> Videos(string folder)
        {
            List<string> found = new List<string>();
            Stack<string> folders = new Stack<string>();
            folders.Push(folder);
            string root = string.IsNullOrEmpty(Root) ? null : Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar);
            while (folders.Count > 0)
            {
                string f = folders.Pop();
                try
                {
                    if (root != null && string.Equals(Path.GetFullPath(f).TrimEnd(Path.DirectorySeparatorChar), root, StringComparison.OrdinalIgnoreCase))
                        continue;

                    foreach (string file in Directory.GetFiles(f))
                    {
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        if (!videoExtensions.Contains(ext))
                            continue;

                        try
                        {
                            FileInfo info = new FileInfo(file);
                            if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || info.Length < 256 * 1024)
                                continue;
                        }
                        catch (Exception)
                        {
                            continue;
                        }

                        found.Add(file);
                    }

                    foreach (string d in Directory.GetDirectories(f))
                    {
                        string name = Path.GetFileName(d);
                        if (name.StartsWith(".", StringComparison.Ordinal) || name.EndsWith(".swim", StringComparison.OrdinalIgnoreCase))
                            continue;

                        try
                        {
                            if ((new DirectoryInfo(d).Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                                continue;
                        }
                        catch (Exception)
                        {
                            continue;
                        }

                        folders.Push(d);
                    }
                }
                catch (Exception e)
                {
                    log.Debug("A folder of videos that cannot be read: " + e.Message);
                }
            }

            found.Sort(StringComparer.OrdinalIgnoreCase);
            return found;
        }

        public static string KeyOf(string path)
        {
            string full = path;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception)
            {
                // The path as it is.
            }

            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(full.ToLowerInvariant()));
                StringBuilder b = new StringBuilder();
                for (int i = 0; i < 6; i++)
                    b.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return b.ToString();
            }
        }

        /// <summary>Lower case without the accents (the names of the files are written in every way).</summary>
        public static string Plain(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";

            string d = s.Normalize(NormalizationForm.FormD);
            StringBuilder b = new StringBuilder(d.Length);
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    b.Append(c);
            }

            return b.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant().Replace('ς', 'σ');
        }

        private static bool Has(string plain, params string[] words)
        {
            foreach (string w in words)
            {
                if (plain.Contains(w))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// What a video is, from its name and the names of its folders: the style, the start, the turn or the swim, under the water or
        /// not, the athlete (the folder of the video, when it is not a folder of a day or of a camera). Videos of two cameras side by side,
        /// comparisons and videos with graphics on them are left out (the lines of the graphics would be learnt as the body).
        /// </summary>
        public static void Guess(SwimPoseClip c)
        {
            string file = Plain(Path.GetFileNameWithoutExtension(c.Path));
            string folder = Plain(Path.GetDirectoryName(c.Path) ?? "");
            string all = folder + "\\" + file;

            if (Has(all, "πεταλουδ", "butterfly", "fly"))
                c.Style = "fly";
            else if (Has(all, "υπτι", "backstroke", "back"))
                c.Style = "bk";
            else if (Has(all, "προσθι", "breaststroke", "breast"))
                c.Style = "br";
            else if (Has(all, "ελευθερ", "freestyle", "free", "crawl"))
                c.Style = "fs";

            if (Has(file, "στροφ", "turn"))
                c.Kind = "turn";
            else if (Has(file, "εκκινησ", "start", "βατηρ", "dive"))
                c.Kind = "start";
            else if (Has(file, "side", "front", "κολυμβ", "swim", " 25 m", "25m", "στυλ"))
                c.Kind = "swim";
            else if (Has(folder, "στροφ", "turn"))
                c.Kind = "turn";
            else if (Has(folder, "εκκινησ", "start"))
                c.Kind = "start";

            if (Has(file, "front", "εμπρος", "μπροστ"))
                c.View = "front";
            else if (Has(file, "βαθο", "below"))
                c.View = "below";
            else if (Has(file, "side", "πλαγι"))
                c.View = "side";

            // Left out: two cameras side by side, comparisons, graphics drawn on the video, the videos the program makes.
            if (Has(file, "&", " vs ", "-vs-", "_vs_", "velocity", "ολα μαζι", "together", "ενοποιημ", "composite", "συγκρισ"))
            {
                c.Underwater = 0;
                c.Note = "σύνθεση ή γραφικά";
            }
            else if (Has(all, "υποβρυχ", "underwater", "\\under", "\\9un", "βαθο", "dolphin", "breakout", "χερια", "ποδια") || Has(file, "side", "front"))
            {
                c.Underwater = 1;
            }
            else if (Has(all, "βατηρ", "εξωτερικ", "\\above", "\\9ab", "εξω", "above"))
            {
                c.Underwater = 0;
                c.Note = "πάνω από το νερό";
            }

            if (string.IsNullOrEmpty(c.Athlete))
                c.Athlete = AthleteOf(c.Path);
        }

        private static readonly Regex dayFolder = new Regex(@"^\d{1,2}[.\-_]\d{1,2}[.\-_]\d{2,4}", RegexOptions.CultureInvariant);

        /// <summary>The athlete of a video: its folder, when it is not a folder of a day, of a camera or of a kind of video ("" else).</summary>
        public static string AthleteOf(string path)
        {
            string folder = Path.GetFileName(Path.GetDirectoryName(path) ?? "") ?? "";
            string p = Plain(folder).Trim();
            if (p.Length == 0 || p.Length > 48 || dayFolder.IsMatch(p) || (p.Any(char.IsDigit) && (!p.Any(char.IsLetter) || p.Length <= 5)))
                return "";

            string[] generic = { "video", "under", "above", "front", "side", "gopro", "dcim", "camera", "υποβρυχ", "εξωτερικ", "technical",
                "olympic", "test", "συγκρισ", "αναλυσ", "εκκινησ", "στροφ", "κολυμβ", "βιντεο", "σημαδεμ" };
            string rest = p;
            if (rest.StartsWith("βιντεο ", StringComparison.Ordinal))
            {
                // "Βίντεο <κάτι> <όνομα>": the words of the kind of video out, the name stays.
                string[] words = folder.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                List<string> kept = new List<string>();
                foreach (string w in words.Skip(1))
                {
                    string pw = Plain(w);
                    if (Has(pw, "εκκινησ", "στροφ", "στυλ", "κολυμβ", "πεταλουδ", "υπτι", "προσθι", "ελευθερ"))
                        continue;
                    kept.Add(w);
                }

                return string.Join(" ", kept);
            }

            if (generic.Any(g => rest.Contains(g)) || rest.Length <= 2)
                return "";

            return folder;
        }
        #endregion

        #region The athletes kept for the check
        public static string AthleteKey(string athlete)
        {
            return Plain(athlete ?? "").Trim();
        }

        public bool IsHeld(SwimPoseClip c)
        {
            string k = AthleteKey(c.Athlete);
            return k.Length > 0 && Held.Contains(k);
        }

        public void SetHeld(string athlete, bool held)
        {
            string k = AthleteKey(athlete);
            if (k.Length == 0)
                return;

            if (held && !Held.Contains(k))
                Held.Add(k);
            else if (!held)
                Held.Remove(k);
        }

        /// <summary>
        /// The athletes kept for the check, chosen once there are 8 known athletes: about 15 in 100 of them (3 at least), always the same
        /// for the same names (by a hash of the name, not by chance). Those already chosen stay.
        /// </summary>
        public void AutoHold()
        {
            List<string> athletes = Usable().Select(c => AthleteKey(c.Athlete)).Where(a => a.Length > 0).Distinct().ToList();
            if (athletes.Count < 8)
                return;

            int want = Math.Max(3, (int)Math.Round(athletes.Count * 0.15));
            int have = Held.Count(h => athletes.Contains(h));
            if (have >= want)
                return;

            foreach (string a in athletes.OrderBy(Hash, StringComparer.Ordinal))
            {
                if (have >= want)
                    break;

                if (Held.Contains(a))
                    continue;

                Held.Add(a);
                have++;
            }
        }

        private static string Hash(string s)
        {
            using (SHA1 sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                return BitConverter.ToString(h).Replace("-", "");
            }
        }
        #endregion

        #region The pictures chosen
        /// <summary>The pictures of a video once chosen (SwimPosePick): one picture to mark at each chosen second.</summary>
        public void SetPicks(SwimPoseClip c, IList<double> seconds, IList<float> centerX, IList<float> centerY)
        {
            c.Picks = seconds.ToList();
            HashSet<string> ids = new HashSet<string>(Frames.Where(f => f.Clip == c.Key).Select(f => f.Id));
            for (int i = 0; i < seconds.Count; i++)
            {
                string id = FrameId(c, seconds[i]);
                if (ids.Contains(id))
                    continue;

                SwimPoseFrame f = new SwimPoseFrame
                {
                    Id = id,
                    Clip = c.Key,
                    Time = seconds[i],
                    Width = c.Width,
                    Height = c.Height,
                    Image = "images/" + id + ".jpg",
                    CenterX = centerX != null && i < centerX.Count ? centerX[i] : -1,
                    CenterY = centerY != null && i < centerY.Count ? centerY[i] : -1
                };
                Frames.Add(f);
                ids.Add(id);
            }
        }

        public static string FrameId(SwimPoseClip c, double seconds)
        {
            return c.Key + "_" + ((long)Math.Round(seconds * 1000)).ToString("D7", CultureInfo.InvariantCulture);
        }
        #endregion

        #region The next picture
        /// <summary>
        /// The next picture to mark after `after` (null: from the start): the next one of its video; at the end of the video the first one
        /// still to mark of the video of the athlete (and of the style and the kind) with the fewest marked pictures, so that the first
        /// pictures are of many athletes. Null when there is none.
        /// </summary>
        public SwimPoseFrame Next(SwimPoseFrame after)
        {
            if (after != null)
            {
                SwimPoseFrame same = FramesOf(after.Clip).FirstOrDefault(f => f.Status == SwimPoseFrame.Todo && f.Time > after.Time + 1e-6);
                if (same != null && Usable().Any(c => c.Key == after.Clip))
                    return same;
            }

            Dictionary<string, int> doneByAthlete = new Dictionary<string, int>();
            Dictionary<string, int> doneByGroup = new Dictionary<string, int>();
            Dictionary<string, SwimPoseClip> clips = Clips.ToDictionary(c => c.Key);
            foreach (SwimPoseFrame f in Frames.Where(f => f.Status == SwimPoseFrame.Done))
            {
                SwimPoseClip c;
                if (!clips.TryGetValue(f.Clip, out c))
                    continue;

                string a = AthleteKey(c.Athlete);
                int n;
                doneByAthlete.TryGetValue(a, out n);
                doneByAthlete[a] = n + 1;
                string g = c.Style + "/" + c.Kind;
                doneByGroup.TryGetValue(g, out n);
                doneByGroup[g] = n + 1;
            }

            SwimPoseFrame best = null;
            double bestScore = double.MaxValue;
            foreach (SwimPoseClip c in Usable())
            {
                if (after != null && c.Key == after.Clip)
                    continue;

                SwimPoseFrame first = FramesOf(c.Key).FirstOrDefault(f => f.Status == SwimPoseFrame.Todo);
                if (first == null)
                    continue;

                int a, g;
                doneByAthlete.TryGetValue(AthleteKey(c.Athlete), out a);
                doneByGroup.TryGetValue(c.Style + "/" + c.Kind, out g);
                double score = a + 0.5 * g + (c.Underwater == 1 ? 0 : 1000);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = first;
                }
            }

            if (best == null && after != null)
                best = FramesOf(after.Clip).FirstOrDefault(f => f.Status == SwimPoseFrame.Todo);
            return best;
        }

        /// <summary>The video whose pictures are to be chosen next (the order of Next), null: none.</summary>
        public SwimPoseClip NextToChoose(string current)
        {
            SwimPoseClip c = Clip(current);
            if (c != null && c.Picks == null && Usable().Contains(c))
                return c;

            Dictionary<string, int> doneByAthlete = new Dictionary<string, int>();
            Dictionary<string, SwimPoseClip> clips = Clips.ToDictionary(x => x.Key);
            foreach (SwimPoseFrame f in Frames.Where(f => f.Status == SwimPoseFrame.Done))
            {
                SwimPoseClip x;
                if (!clips.TryGetValue(f.Clip, out x))
                    continue;

                string a = AthleteKey(x.Athlete);
                int n;
                doneByAthlete.TryGetValue(a, out n);
                doneByAthlete[a] = n + 1;
            }

            return Usable().Where(x => x.Picks == null)
                .OrderBy(x => x.Underwater == 1 ? 0 : 1)
                .ThenBy(x => { int n; doneByAthlete.TryGetValue(AthleteKey(x.Athlete), out n); return n; })
                .FirstOrDefault();
        }
        #endregion

        #region Proposals
        /// <summary>
        /// The points not placed yet of a picture, proposed from the marked pictures of the same video: between the one before and the one
        /// after when they are less than 1.2 s apart, else from the nearest one moved with the swimmer (the middle of what moves). The
        /// points already placed stay. False when nothing was proposed.
        /// </summary>
        public bool Propose(SwimPoseFrame f)
        {
            if (f == null || f.Status == SwimPoseFrame.Done)
                return false;

            List<SwimPoseFrame> done = FramesOf(f.Clip).Where(x => x.Status == SwimPoseFrame.Done && x.Id != f.Id).ToList();
            if (done.Count == 0)
                return false;

            SwimPoseFrame before = done.LastOrDefault(x => x.Time < f.Time);
            SwimPoseFrame after = done.FirstOrDefault(x => x.Time > f.Time);
            bool between = before != null && after != null && after.Time - before.Time <= 1.2;
            bool any = false;
            for (int k = 0; k < SwimPoseKeys.Count; k++)
            {
                if (f.S[k] != SwimPoseState.Unset)
                    continue;

                if (between && before.HasPlace(k) && after.HasPlace(k))
                {
                    double w = (f.Time - before.Time) / (after.Time - before.Time);
                    f.X[k] = (float)(before.X[k] + (after.X[k] - before.X[k]) * w);
                    f.Y[k] = (float)(before.Y[k] + (after.Y[k] - before.Y[k]) * w);
                    f.S[k] = before.S[k] == SwimPoseState.Visible && after.S[k] == SwimPoseState.Visible ? SwimPoseState.Visible : SwimPoseState.Hidden;
                    f.P[k] = true;
                    any = true;
                    continue;
                }

                SwimPoseFrame near = Nearest(f, before, after, k);
                if (near == null)
                    continue;

                if (near.S[k] == SwimPoseState.Out)
                {
                    f.S[k] = SwimPoseState.Out;
                    f.P[k] = true;
                    any = true;
                    continue;
                }

                float dx = 0, dy = 0;
                if (f.CenterX >= 0 && near.CenterX >= 0 && f.Width == near.Width)
                {
                    dx = f.CenterX - near.CenterX;
                    dy = f.CenterY - near.CenterY;
                }

                f.X[k] = Clamp(near.X[k] + dx, 0, Math.Max(1, f.Width - 1));
                f.Y[k] = Clamp(near.Y[k] + dy, 0, Math.Max(1, f.Height - 1));
                f.S[k] = near.S[k];
                f.P[k] = true;
                any = true;
            }

            if (any && string.IsNullOrEmpty(f.Source))
                f.Source = between ? "between" : "near";
            return any;
        }

        private static SwimPoseFrame Nearest(SwimPoseFrame f, SwimPoseFrame before, SwimPoseFrame after, int k)
        {
            bool b = before != null && before.S[k] != SwimPoseState.Unset;
            bool a = after != null && after.S[k] != SwimPoseState.Unset;
            if (b && a)
                return f.Time - before.Time <= after.Time - f.Time ? before : after;
            if (b)
                return before;
            if (a)
                return after;
            return null;
        }

        private static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : v > hi ? hi : v;
        }

        /// <summary>The names of the points still to place (the proposals count as placed).</summary>
        public static List<int> Missing(SwimPoseFrame f)
        {
            List<int> missing = new List<int>();
            for (int k = 0; k < SwimPoseKeys.Count; k++)
            {
                if (f.S[k] == SwimPoseState.Unset)
                    missing.Add(k);
            }

            return missing;
        }

        /// <summary>The picture accepted as it is: its proposals become its points.</summary>
        public static void Accept(SwimPoseFrame f, double seconds)
        {
            for (int k = 0; k < SwimPoseKeys.Count; k++)
                f.P[k] = false;

            f.Status = SwimPoseFrame.Done;
            f.DoneAt = DateTime.Now;
            f.Seconds += Math.Max(0, Math.Min(seconds, 300));
        }

        /// <summary>The side towards the camera from the marked pictures of a video: the side with more points seen than hidden.</summary>
        public void LearnNear(SwimPoseClip c)
        {
            int right = 0, left = 0;
            foreach (SwimPoseFrame f in Frames.Where(x => x.Clip == c.Key && x.Status == SwimPoseFrame.Done))
            {
                for (int k = SwimPoseKeys.RShoulder; k <= SwimPoseKeys.RToe; k++)
                {
                    if (f.S[k] == SwimPoseState.Visible)
                        right++;
                    if (f.S[SwimPoseKeys.Mirror(k)] == SwimPoseState.Visible)
                        left++;
                }
            }

            if (right > left + 2)
                c.Near = "R";
            else if (left > right + 2)
                c.Near = "L";
        }
        #endregion

        #region Totals
        public SwimPoseTotals Count()
        {
            SwimPoseTotals t = new SwimPoseTotals();
            Dictionary<string, SwimPoseClip> clips = Clips.ToDictionary(c => c.Key);
            HashSet<string> usable = new HashSet<string>(Usable().Select(c => c.Key));
            DateTime today = DateTime.Today;
            double seconds = 0;
            int timed = 0;
            foreach (SwimPoseFrame f in Frames)
            {
                if (!usable.Contains(f.Clip))
                    continue;

                if (f.Status == SwimPoseFrame.Bad)
                {
                    t.Bad++;
                    continue;
                }

                if (f.Status != SwimPoseFrame.Done)
                {
                    t.Todo++;
                    continue;
                }

                t.Done++;
                SwimPoseClip c = clips[f.Clip];
                int n;
                t.ByStyle.TryGetValue(c.Style ?? "", out n);
                t.ByStyle[c.Style ?? ""] = n + 1;
                t.ByKind.TryGetValue(c.Kind ?? "", out n);
                t.ByKind[c.Kind ?? ""] = n + 1;
                if (f.DoneAt.HasValue && f.DoneAt.Value.Date == today)
                {
                    t.DoneToday++;
                    t.SecondsToday += f.Seconds;
                }

                if (f.Seconds > 0)
                {
                    seconds += f.Seconds;
                    timed++;
                }
            }

            t.SecondsPerFrame = timed > 0 ? seconds / timed : 0;
            t.Clips = usable.Count;
            t.ClipsUnknown = Clips.Count(c => usable.Contains(c.Key) && c.Underwater < 0);
            List<string> athletes = Usable().Select(c => AthleteKey(c.Athlete)).Where(a => a.Length > 0).Distinct().ToList();
            t.Athletes = athletes.Count;
            t.Held = athletes.Count(a => Held.Contains(a));
            return t;
        }
        #endregion
    }

    /// <summary>(2.57.0) The folder of the dataset and the folders of the videos (the settings of the program, AppData).</summary>
    public sealed class SwimPoseLabelSettings
    {
        public string Root = "";
        public List<string> Folders = new List<string>();
        public string Last = "";

        private static string FilePath
        {
            get { return Path.Combine(Software.SettingsDirectory, "SwimPoseLabel.json"); }
        }

        public static string DefaultRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "KinoveaSwimPose"); }
        }

        public static SwimPoseLabelSettings Load()
        {
            SwimPoseLabelSettings s = null;
            try
            {
                s = SwimFiles.ReadJson<SwimPoseLabelSettings>(FilePath);
            }
            catch (Exception)
            {
                // A new one.
            }

            if (s == null)
                s = new SwimPoseLabelSettings();
            if (string.IsNullOrWhiteSpace(s.Root))
                s.Root = DefaultRoot;
            if (s.Folders == null)
                s.Folders = new List<string>();
            return s;
        }

        public void Save()
        {
            try
            {
                SwimFiles.WriteText(FilePath, JsonConvert.SerializeObject(this, Formatting.Indented), new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // The settings of the marking are not worth an error.
            }
        }
    }

    /// <summary>(2.57.0) What ffmpeg says of a video and the pictures it takes out of it.</summary>
    public static class SwimPoseVideo
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly CultureInfo ci = CultureInfo.InvariantCulture;
        private static readonly Regex sizePattern = new Regex(@"Video:.*?[\s,](\d{2,5})x(\d{2,5})[\s,\[]", RegexOptions.CultureInvariant);
        private static readonly Regex fpsPattern = new Regex(@"([\d.]+)\s*(k?)\s*fps", RegexOptions.CultureInvariant);
        private static readonly Regex durationPattern = new Regex(@"Duration:\s*(\d+):(\d+):([\d.]+)", RegexOptions.CultureInvariant);

        /// <summary>The length, the images per second and the size of a video (false: ffmpeg could not read it).</summary>
        public static bool Probe(string ffmpeg, SwimPoseClip c, out string error)
        {
            error = null;
            if (!File.Exists(c.Path))
            {
                error = "δεν βρέθηκε το αρχείο";
                return false;
            }

            string text = Run(ffmpeg, "-hide_banner -nostdin -i \"" + c.Path + "\"", 30000, null);
            if (text == null)
            {
                error = "το ffmpeg δεν απάντησε";
                return false;
            }

            foreach (string line in text.Split('\n'))
            {
                if (!line.Contains("Stream #") || !line.Contains("Video:"))
                    continue;

                Match m = sizePattern.Match(line);
                if (m.Success && c.Width <= 0)
                {
                    c.Width = int.Parse(m.Groups[1].Value, ci);
                    c.Height = int.Parse(m.Groups[2].Value, ci);
                }

                Match f = fpsPattern.Match(line);
                double fps;
                if (f.Success && c.Fps <= 0 && double.TryParse(f.Groups[1].Value, NumberStyles.Float, ci, out fps))
                {
                    if (f.Groups[2].Value == "k")
                        fps *= 1000;
                    if (fps > 0 && fps < 1000)
                        c.Fps = fps;
                }

                if (c.Width > 0)
                    break;
            }

            Match d = durationPattern.Match(text);
            if (d.Success)
            {
                c.Duration = int.Parse(d.Groups[1].Value, ci) * 3600 + int.Parse(d.Groups[2].Value, ci) * 60 +
                    double.Parse(d.Groups[3].Value, NumberStyles.Float, ci);
            }

            if (c.Width <= 0 || c.Height <= 0 || c.Duration <= 0)
            {
                error = "δεν διαβάστηκε το βίντεο";
                return false;
            }

            if (c.Fps <= 0)
                c.Fps = 30;
            return true;
        }

        /// <summary>
        /// The video as small grey pictures (SwimPosePick.W × SwimPosePick.H, SwimPosePick.Rate a second) for the choice of its pictures.
        /// With the decoder of the graphics card first (faster), without it when that gives nothing.
        /// </summary>
        public static List<byte[]> Gray(string ffmpeg, string video, CancellationToken token, out string error)
        {
            error = null;
            int size = SwimPosePick.W * SwimPosePick.H;
            foreach (bool hw in new[] { true, false })
            {
                List<byte[]> frames = new List<byte[]>();
                string args = string.Format(ci,
                    "-hide_banner -nostdin -nostats -loglevel error {0}-i \"{1}\" -an -sn -vf \"fps={2},scale={3}:{4}:flags=area,format=gray\" -f rawvideo -",
                    hw ? "-hwaccel auto " : "", video, SwimPosePick.Rate, SwimPosePick.W, SwimPosePick.H);
                try
                {
                    ProcessStartInfo info = new ProcessStartInfo(ffmpeg, args)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };

                    StringBuilder errors = new StringBuilder();
                    using (Process p = new Process { StartInfo = info })
                    {
                        p.ErrorDataReceived += (s, e) => { if (e.Data != null && errors.Length < 4000) errors.AppendLine(e.Data); };
                        p.Start();
                        p.BeginErrorReadLine();
                        using (token.Register(() => { try { if (!p.HasExited) p.Kill(); } catch (Exception) { } }))
                        {
                            Stream output = p.StandardOutput.BaseStream;
                            byte[] buffer = new byte[size];
                            int filled = 0;
                            while (true)
                            {
                                int n = output.Read(buffer, filled, size - filled);
                                if (n <= 0)
                                    break;

                                filled += n;
                                if (filled == size)
                                {
                                    frames.Add(buffer);
                                    buffer = new byte[size];
                                    filled = 0;
                                }
                            }

                            p.WaitForExit();
                        }
                    }

                    if (token.IsCancellationRequested)
                    {
                        error = "ακυρώθηκε";
                        return new List<byte[]>();
                    }

                    if (frames.Count > 0)
                        return frames;

                    error = errors.ToString().Trim();
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
            }

            if (string.IsNullOrEmpty(error))
                error = "δεν διαβάστηκε το βίντεο";
            return new List<byte[]>();
        }

        /// <summary>The picture of a second of a video into a JPEG file (whole size, or `width` wide when above 0). False: none.</summary>
        public static bool Extract(string ffmpeg, string video, double seconds, string file, int width, out string error)
        {
            error = null;
            try
            {
                string folder = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(folder))
                    Directory.CreateDirectory(folder);

                string temp = file + ".part.jpg";
                string scale = width > 0 ? string.Format(ci, "-vf scale={0}:-2 ", width) : "";
                string args = string.Format(ci, "-hide_banner -nostdin -nostats -loglevel error -y -ss {0:0.000} -i \"{1}\" -frames:v 1 {2}-q:v 2 \"{3}\"",
                    Math.Max(0, seconds), video, scale, temp);
                string text = Run(ffmpeg, args, 120000, null);
                if (text == null || !File.Exists(temp) || new FileInfo(temp).Length == 0)
                {
                    error = string.IsNullOrWhiteSpace(text) ? "δεν βγήκε η εικόνα" : text.Trim();
                    TryDelete(temp);
                    return false;
                }

                if (File.Exists(file))
                    File.Delete(file);
                File.Move(temp, file);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                log.Error("A picture of a video for the marking of the skeleton.", e);
                return false;
            }
        }

        /// <summary>What ffmpeg writes (its errors), null when it did not finish in time.</summary>
        private static string Run(string ffmpeg, string args, int timeout, CancellationToken? token)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(ffmpeg, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                };

                using (Process p = Process.Start(info))
                {
                    System.Threading.Tasks.Task<string> output = p.StandardOutput.ReadToEndAsync();
                    string text = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(timeout))
                    {
                        try
                        {
                            p.Kill();
                        }
                        catch (Exception)
                        {
                            // Gone already.
                        }

                        return null;
                    }

                    output.Wait(2000);
                    return text;
                }
            }
            catch (Exception e)
            {
                log.Error("ffmpeg for the marking of the skeleton.", e);
                return null;
            }
        }

        private static void TryDelete(string file)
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

    /// <summary>
    /// (2.57.0) The choice of the pictures of a video to mark: the pictures where the swimmer is (what differs from the background, the
    /// median of the video), as different from each other as they can be (the farthest from those already chosen, in the shape of what
    /// moves and in time), at least 0.15 s apart.
    /// </summary>
    public static class SwimPosePick
    {
        public const int W = 64;
        public const int H = 36;
        public const double Rate = 10;
        public const double MinGap = 0.15;
        private const int Threshold = 20;

        /// <summary>How many pictures for the seconds the swimmer is in the video: 1.25 a second, 6 to 24.</summary>
        public static int CountFor(double seconds)
        {
            return Math.Max(6, Math.Min(24, (int)Math.Round(seconds * 1.25)));
        }

        /// <summary>
        /// The seconds of the pictures to mark (in their order) among the small grey pictures of a video, with the middle of what moves in
        /// each (0 to 1 of the width and the height, -1: nothing moves). `want` 0: CountFor the seconds the swimmer is in.
        /// </summary>
        public static List<double> Choose(IList<byte[]> frames, double rate, int want, out List<float> centerX, out List<float> centerY)
        {
            centerX = new List<float>();
            centerY = new List<float>();
            List<double> chosen = new List<double>();
            int n = frames.Count;
            if (n == 0)
                return chosen;

            int size = W * H;
            byte[] background = Median(frames);
            int[] amount = new int[n];
            float[] cx = new float[n], cy = new float[n];
            float[][] shape = new float[n][];
            for (int i = 0; i < n; i++)
            {
                byte[] f = frames[i];
                double sx = 0, sy = 0, sw = 0;
                float[] s = new float[(W / 2) * (H / 2)];
                for (int y = 0; y < H; y++)
                {
                    for (int x = 0; x < W; x++)
                    {
                        int d = Math.Abs(f[y * W + x] - background[y * W + x]);
                        if (d <= Threshold)
                            continue;

                        amount[i]++;
                        sx += x * d;
                        sy += y * d;
                        sw += d;
                        s[(y / 2) * (W / 2) + x / 2] += d;
                    }
                }

                cx[i] = sw > 0 ? (float)((sx / sw + 0.5) / W) : -1;
                cy[i] = sw > 0 ? (float)((sy / sw + 0.5) / H) : -1;
                double norm = Math.Sqrt(s.Sum(v => (double)v * v));
                if (norm > 0)
                {
                    for (int k = 0; k < s.Length; k++)
                        s[k] = (float)(s[k] / norm);
                }

                shape[i] = s;
            }

            int[] sorted = amount.OrderBy(a => a).ToArray();
            int p90 = sorted[Math.Min(n - 1, (int)(n * 0.9))];
            int threshold = Math.Max(12, (int)(p90 * 0.3));
            List<int> present = Enumerable.Range(0, n).Where(i => amount[i] >= threshold).ToList();
            if (present.Count < 3)
                present = Enumerable.Range(0, n).ToList();

            if (want <= 0)
                want = CountFor(present.Count / rate);

            double span = Math.Max(1.0 / rate, (present[present.Count - 1] - present[0]) / rate);
            List<int> picks = new List<int>();
            int first = present.OrderByDescending(i => amount[i]).First();
            picks.Add(first);
            double[] nearestShape = new double[n];
            double[] nearestTime = new double[n];
            for (int i = 0; i < n; i++)
            {
                nearestShape[i] = double.MaxValue;
                nearestTime[i] = double.MaxValue;
            }

            Update(first, present, shape, rate, nearestShape, nearestTime);
            while (picks.Count < want)
            {
                int best = -1;
                double bestScore = double.MinValue;
                foreach (int i in present)
                {
                    if (nearestTime[i] < MinGap - 1e-9)
                        continue;

                    double score = Math.Min(nearestShape[i], 2.0) + 0.6 * nearestTime[i] / span;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = i;
                    }
                }

                if (best < 0)
                    break;

                picks.Add(best);
                Update(best, present, shape, rate, nearestShape, nearestTime);
            }

            picks.Sort();
            foreach (int i in picks)
            {
                chosen.Add(i / rate);
                centerX.Add(cx[i]);
                centerY.Add(cy[i]);
            }

            return chosen;
        }

        private static void Update(int pick, List<int> present, float[][] shape, double rate, double[] nearestShape, double[] nearestTime)
        {
            float[] a = shape[pick];
            foreach (int i in present)
            {
                float[] b = shape[i];
                double d2 = 0;
                for (int k = 0; k < a.Length; k++)
                {
                    double d = a[k] - b[k];
                    d2 += d * d;
                }

                double d1 = Math.Sqrt(d2);
                if (d1 < nearestShape[i])
                    nearestShape[i] = d1;
                double t = Math.Abs(i - pick) / rate;
                if (t < nearestTime[i])
                    nearestTime[i] = t;
            }
        }

        /// <summary>The background: the median of each pixel over at most 301 pictures spread over the video.</summary>
        public static byte[] Median(IList<byte[]> frames)
        {
            int size = W * H;
            byte[] m = new byte[size];
            int n = frames.Count;
            if (n == 0)
                return m;

            int take = Math.Min(n, 301);
            int[] index = new int[take];
            for (int j = 0; j < take; j++)
                index[j] = take == 1 ? 0 : (int)Math.Round((double)j * (n - 1) / (take - 1));

            int[] histogram = new int[256];
            for (int p = 0; p < size; p++)
            {
                Array.Clear(histogram, 0, 256);
                for (int j = 0; j < take; j++)
                    histogram[frames[index[j]][p]]++;

                int half = (take + 1) / 2, sum = 0;
                for (int v = 0; v < 256; v++)
                {
                    sum += histogram[v];
                    if (sum >= half)
                    {
                        m[p] = (byte)v;
                        break;
                    }
                }
            }

            return m;
        }
    }
}
