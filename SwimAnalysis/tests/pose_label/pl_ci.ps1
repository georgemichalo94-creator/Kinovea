# pl_ci.ps1: the CI check of the marking of the skeleton of Kinovea Swim 2.57.0 (SwimPoseLabels, FormSwimPoseLabel) on FICTIONAL data:
# what a video is from its name (the style, the kind, under the water or not, the athlete; videos side by side, comparisons and graphics
# left out), the choice of the pictures of a video (small grey pictures of a shape crossing a pool: the pictures where it is, apart in
# time and in shape), the same with ffmpeg on a video it makes (a white box crossing a blue background: its length and size, the pictures
# where the box is, a picture taken out whole and smaller), the proposals from the pictures marked before and after (between them, moved
# with the swimmer, the points not seen), the dataset saved and opened again, the athletes kept for the check (the same for the same
# names), the order of the pictures (the athlete with the fewest first), the English of the new texts; the window drawn into a picture
# (fictional athletes, a drawn swimmer) to -out and into the log (JPEG, gzip, base64 between marks).
# Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
#   powershell -File pl_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls and ffmpeg.exe> [-out <folder>]
param([string]$sm, [string]$bin, [string]$out)
$ErrorActionPreference = 'Stop'
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path
if ($out) { New-Item -ItemType Directory -Force -Path $out | Out-Null; $out = (Resolve-Path $out).Path }
$script:resolving = $false
[System.AppDomain]::CurrentDomain.add_AssemblyResolve({ param($s, $e)
  $n = $e.Name.Split(',')[0]
  if ($script:resolving -or $n.EndsWith('.resources')) { return $null }
  $p = [System.IO.Path]::Combine($bin, $n + '.dll')
  if (-not [System.IO.File]::Exists($p)) { return $null }
  $script:resolving = $true
  try { return [System.Reflection.Assembly]::LoadFrom($p) } finally { $script:resolving = $false } })
$a = [System.Reflection.Assembly]::LoadFrom($sm)
$work = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'kv-pl-ci-' + [Guid]::NewGuid().ToString('N'))
$settingsDir = [System.IO.Path]::Combine($work, 'settings') + [System.IO.Path]::DirectorySeparatorChar
New-Item -ItemType Directory -Force -Path $settingsDir | Out-Null
$software = [System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Kinovea.Services.dll')).GetType('Kinovea.Services.Software', $true)
$software.GetProperty('SettingsDirectory').SetValue($null, $settingsDir)
$ff = [System.IO.Path]::Combine($bin, 'ffmpeg.exe')
# The ffmpeg the window takes (SwimTakeComposite.CurrentFfmpeg): the current one beside the program when it is there.
$ffCurrent = [System.IO.Path]::Combine($bin, 'ffmpeg-swim', 'ffmpeg.exe')
if (Test-Path $ffCurrent) { $ff = $ffCurrent }
Write-Output ('ffmpeg: ' + $ff)
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
function Cause($e) { $x = $e; while ($null -ne $x.InnerException) { $x = $x.InnerException }; return ($x.GetType().Name + ': ' + $x.Message + ' @ ' + (($x.StackTrace -split "`n" | Select-Object -First 3 | ForEach-Object { $_.Trim() }) -join ' < ')) }

try {
  Add-Type -ReferencedAssemblies @($sm, 'System.Core', 'System.Drawing') -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Kinovea.ScreenManager;
public static class PoseCheck
{
    public static List<string> Lines = new List<string>();
    static void Check(bool ok, string what) { Lines.Add((ok ? "ok   " : "FAIL ") + what); }
    static string R(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

    static SwimPoseClip Guess(string path)
    {
        SwimPoseClip c = new SwimPoseClip();
        c.Path = path;
        SwimPoseDataset.Guess(c);
        return c;
    }

    static string Say(SwimPoseClip c)
    {
        return "[" + c.Style + "|" + c.Kind + "|" + c.View + "|" + c.Underwater + "|" + c.Athlete + "|" + c.Note + "]";
    }

    /// <summary>What a video is from its name and its folders.</summary>
    public static void Names()
    {
        SwimPoseClip a = Guess(@"C:\v\Σύγκριση\9.12.2026video\Ομάδα Χ\Αθλητής Α\Αθλητής_Α_Εκκίνηση_20261209_Υποβρύχια.mp4");
        Check(a.Underwater == 1 && a.Kind == "start" && a.Athlete == "Αθλητής Α" && a.Style == "", "an underwater start of a recording, its athlete from its folder " + Say(a));
        SwimPoseClip b = Guess(@"E:\x\TechnicalAnalysis\Βίντεο Στροφή Αθλητής Β\201_ Αθλητής Β (Δ40) πρόσθιο – στροφή-τοίχος (2025-12-22) - βάθος-vg.mp4");
        Check(b.Underwater == 1 && b.Kind == "turn" && b.Style == "br" && b.View == "below" && b.Athlete == "Αθλητής Β", "a breaststroke turn from below, the athlete from «Βίντεο Στροφή …» " + Say(b));
        SwimPoseClip c = Guess(@"E:\x\TechnicalAnalysis\103 (101 & 102)_ Αθλητής Γ πρόσθιο side & front-vg.mp4");
        Check(c.Underwater == 0 && c.Note == "σύνθεση ή γραφικά", "two cameras side by side left out " + Say(c));
        SwimPoseClip d = Guess(@"E:\x\TechnicalAnalysis\Βίντεο Αθλητής Γ\101_ Αθλητής Γ πεταλούδα – εκκίνηση-βατήρας-vg.mp4");
        Check(d.Underwater == 0 && d.Kind == "start" && d.Style == "fly", "the block above the water left out " + Say(d));
        SwimPoseClip e = Guess(@"C:\v\NOK\9un\GX011790.MP4");
        Check(e.Underwater == 1 && e.Athlete == "", "a folder of the underwater camera, no athlete " + Say(e));
        SwimPoseClip f = Guess(@"C:\v\NOK\Above\GX011824.MP4");
        Check(f.Underwater == 0, "a folder of the camera above the water left out " + Say(f));
        SwimPoseClip g = Guess(@"C:\v\NOK\Αθλητής Δ\GX011820.MP4");
        Check(g.Underwater == -1 && g.Athlete == "Αθλητής Δ", "a video of an athlete not known as underwater yet " + Say(g));
        SwimPoseClip h = Guess(@"E:\x\TechnicalAnalysis\Αθλητής Ε_Πρόσθιο_side-vg-vertical velocity.mp4");
        Check(h.Underwater == 0, "a video with the graph of the speed on it left out " + Say(h));
        SwimPoseClip i = Guess(@"E:\x\TechnicalAnalysis\Βίντεο Αθλητής Ε\301- Αθλητής Ε (Δ42) ελεύθερο 25-side (2025-12-22)-vg.mp4");
        Check(i.Underwater == 1 && i.Style == "fs" && i.Kind == "swim" && i.View == "side" && i.Athlete == "Αθλητής Ε", "freestyle from the side " + Say(i));
        SwimPoseClip j = Guess(@"C:\v\Ύπτιο\12\GX011853.MP4");
        Check(j.Style == "bk" && j.Athlete == "", "backstroke from the folder, a folder of numbers is no athlete " + Say(j));
        SwimPoseClip k = Guess(@"C:\v\όλα μαζί\Αθλητής Ζ όλα μαζί.mp4");
        Check(k.Underwater == 0, "the videos «όλα μαζί» of the program left out " + Say(k));
        Check(SwimPoseDataset.Plain("Ύπτιο ΕΚΚΊΝΗΣΗ") == "υπτιο εκκινησ" + "η", "lower case without accents: " + SwimPoseDataset.Plain("Ύπτιο ΕΚΚΊΝΗΣΗ"));
        SwimTake take = new SwimTake();
        take.Details.Style = "bk";
        take.Details.Kind = SwimTakeDetails.KindStart;
        take.Details.Athlete = "Αθλήτρια Κ ";
        SwimPoseClip r = Guess(@"C:\v\Σύγκριση\Ομάδα\Αθλήτρια Κ2\Κ_Εκκίνηση_20261215_Υποβρύχια.mp4");
        SwimPoseDataset.FromTake(r, take);
        Check(r.Style == "bk" && r.Kind == "start" && r.Athlete == "Αθλήτρια Κ" && r.Underwater == 1, "a video of a recording of the program: its details " + Say(r));
        SwimTake medley = new SwimTake();
        medley.Details.Style = "im";
        medley.Details.Kind = SwimTakeDetails.KindTurn;
        SwimPoseClip q = Guess(@"C:\v\x\πρόσθιο_στροφή_Υποβρύχια.mp4");
        SwimPoseDataset.FromTake(q, medley);
        Check(q.Style == "br" && q.Kind == "turn", "a medley recording keeps the style of the name " + Say(q));
        Check(SwimPoseDataset.KeyOf(@"C:\a\b.mp4") == SwimPoseDataset.KeyOf(@"c:\A\B.MP4") && SwimPoseDataset.KeyOf(@"C:\a\b.mp4").Length == 12,
            "the key of a video: 12 letters, the same whatever the case");
    }

    /// <summary>Small grey pictures of a shape crossing a pool (10 a second, 10 s; the shape from 2 s to 8 s).</summary>
    public static List<byte[]> Crossing(out double first, out double last)
    {
        Random random = new Random(3);
        List<byte[]> frames = new List<byte[]>();
        first = 2.0;
        last = 8.0;
        for (int n = 0; n < 100; n++)
        {
            byte[] f = new byte[SwimPosePick.W * SwimPosePick.H];
            for (int p = 0; p < f.Length; p++)
                f[p] = (byte)(80 + random.Next(-3, 4));
            if (n >= 20 && n <= 80)
            {
                int x0 = (n - 20) * 54 / 60;
                int y0 = 14 + (n % 7 == 0 ? 2 : 0);
                for (int y = y0; y < y0 + 4; y++)
                    for (int x = x0; x < x0 + 10 && x < SwimPosePick.W; x++)
                        f[y * SwimPosePick.W + x] = 220;
            }

            frames.Add(f);
        }

        return frames;
    }

    /// <summary>The choice of the pictures among the small grey ones.</summary>
    public static void Choice()
    {
        double first, last;
        List<byte[]> frames = Crossing(out first, out last);
        List<float> cx, cy;
        List<double> picks = SwimPosePick.Choose(frames, 10, 0, out cx, out cy);
        bool inside = picks.All(t => t >= first - 1e-6 && t <= last + 1e-6);
        bool apart = true, ordered = true, follows = true;
        for (int i = 1; i < picks.Count; i++)
        {
            if (picks[i] - picks[i - 1] < SwimPosePick.MinGap - 1e-6) apart = false;
            if (picks[i] < picks[i - 1]) ordered = false;
            if (cx[i] < cx[i - 1]) follows = false;
        }

        Check(picks.Count == SwimPosePick.CountFor(6.1), "as many pictures as 1.25 a second of the swimmer (" + picks.Count + ")");
        Check(inside, "only pictures with the swimmer in them (" + string.Join(" ", picks.Select(R)) + ")");
        Check(apart && ordered, "the pictures in their order, at least 0.15 s apart");
        Check(follows && cx[0] < 0.3 && cx[cx.Count - 1] > 0.7, "the middle of what moves follows the swimmer (" + R(cx[0]) + " → " + R(cx[cx.Count - 1]) + ")");
        double spread = picks[picks.Count - 1] - picks[0];
        Check(spread > 4.5, "spread over the time of the swimmer (" + R(spread) + " s of 6)");
        List<double> six = SwimPosePick.Choose(frames, 10, 6, out cx, out cy);
        Check(six.Count == 6, "the number asked (6)");
        List<byte[]> still = new List<byte[]>();
        for (int n = 0; n < 30; n++) still.Add(new byte[SwimPosePick.W * SwimPosePick.H]);
        List<double> none = SwimPosePick.Choose(still, 10, 0, out cx, out cy);
        Check(none.Count > 0 && none.Count <= SwimPosePick.CountFor(3), "a video where nothing moves still gives pictures (" + none.Count + ")");
        Check(SwimPosePick.Choose(new List<byte[]>(), 10, 0, out cx, out cy).Count == 0, "no pictures: nothing chosen");
    }

    /// <summary>The same with ffmpeg: a video it makes of a white box crossing a blue background (2 s to 8 s of 10).</summary>
    public static void Video(string ffmpeg, string dir)
    {
        string video = Path.Combine(dir, "crossing.mp4");
        ProcessStartInfo info = new ProcessStartInfo(ffmpeg,
            "-hide_banner -nostdin -loglevel error -y -f lavfi -i \"color=c=0x1a6a90:s=320x180:r=25:d=10\" -f lavfi -i \"color=c=white:s=40x16:r=25:d=10\" " +
            "-filter_complex \"[0][1]overlay=x='if(between(t,2,8),(t-2)*45,-200)':y=80:shortest=1\" -c:v mpeg4 -q:v 3 -pix_fmt yuv420p \"" + video + "\"");
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardError = true;
        using (Process p = Process.Start(info))
        {
            string err = p.StandardError.ReadToEnd();
            p.WaitForExit(60000);
            Check(File.Exists(video), "ffmpeg made the video of the check " + err.Trim());
        }

        SwimPoseClip c = new SwimPoseClip();
        c.Path = video;
        string error;
        bool read = SwimPoseVideo.Probe(ffmpeg, c, out error);
        Check(read && Math.Abs(c.Duration - 10) < 0.2 && Math.Abs(c.Fps - 25) < 0.1 && c.Width == 320 && c.Height == 180,
            "its length, images a second and size (" + R(c.Duration) + " s, " + R(c.Fps) + ", " + c.Width + "×" + c.Height + ") " + error);
        List<byte[]> gray = SwimPoseVideo.Gray(ffmpeg, video, CancellationToken.None, out error);
        Check(gray.Count >= 98 && gray.Count <= 101, "small grey pictures 10 a second (" + gray.Count + ") " + error);
        List<float> cx, cy;
        List<double> picks = SwimPosePick.Choose(gray, SwimPosePick.Rate, 0, out cx, out cy);
        Check(picks.Count >= 6 && picks.All(t => t >= 1.95 && t <= 8.1), "the pictures where the box is (" + string.Join(" ", picks.Select(R)) + ")");
        string jpeg = Path.Combine(dir, "images", "one.jpg");
        bool taken = SwimPoseVideo.Extract(ffmpeg, video, picks[0], jpeg, 0, out error);
        int w = 0;
        if (taken)
        {
            using (System.Drawing.Image img = System.Drawing.Image.FromFile(jpeg))
                w = img.Width;
        }

        Check(taken && w == 320 && !File.Exists(jpeg + ".part.jpg"), "a picture taken out whole (" + w + " px) " + error);
        string small = Path.Combine(dir, "thumbs", "small.jpg");
        taken = SwimPoseVideo.Extract(ffmpeg, video, 5.0, small, 160, out error);
        w = 0;
        if (taken)
        {
            using (System.Drawing.Image img = System.Drawing.Image.FromFile(small))
                w = img.Width;
        }

        Check(taken && w == 160, "a small picture 160 px wide (" + w + ") " + error);
        SwimPoseClip missing = new SwimPoseClip();
        missing.Path = Path.Combine(dir, "none.mp4");
        Check(!SwimPoseVideo.Probe(ffmpeg, missing, out error) && error == "δεν βρέθηκε το αρχείο", "a video that is not there: " + error);
    }

    static SwimPoseFrame Marked(SwimPoseDataset d, SwimPoseClip c, double t, float shift, float center)
    {
        SwimPoseFrame f = d.FramesOf(c.Key).First(x => Math.Abs(x.Time - t) < 1e-6);
        for (int k = 0; k < SwimPoseKeys.Count; k++)
        {
            f.X[k] = 100 + 50 * k + shift;
            f.Y[k] = 300 + 10 * k;
            f.S[k] = SwimPoseKeys.IsLeft(k) ? SwimPoseState.Hidden : SwimPoseState.Visible;
        }

        f.S[SwimPoseKeys.LToe] = SwimPoseState.Out;
        f.CenterX = center;
        f.CenterY = 400;
        SwimPoseDataset.Accept(f, 20);
        return f;
    }

    /// <summary>The proposals, the dataset saved and opened again, the athletes kept, the order of the pictures.</summary>
    public static void Data(string dir)
    {
        SwimPoseDataset d = new SwimPoseDataset();
        d.Root = Path.Combine(dir, "data");
        Directory.CreateDirectory(d.Root);
        SwimPoseClip c = new SwimPoseClip();
        c.Key = "c1"; c.Path = @"C:\v\Αθλητής Α\one.mp4"; c.Athlete = "Αθλητής Α"; c.Style = "br"; c.Kind = "start"; c.Underwater = 1; c.Width = 1920; c.Height = 1080;
        d.Clips.Add(c);
        d.SetPicks(c, new List<double> { 1.0, 1.5, 2.0, 5.0 }, new List<float> { 500, 550, 600, 900 }, new List<float> { 400, 400, 400, 400 });
        Check(d.FramesOf("c1").Count == 4 && d.FramesOf("c1")[0].Image == "images/c1_0001000.jpg", "a picture to mark at each second chosen (" + d.FramesOf("c1")[0].Image + ")");
        d.SetPicks(c, new List<double> { 1.0, 1.5, 2.0, 5.0 }, null, null);
        Check(d.FramesOf("c1").Count == 4, "chosen again: no picture twice");
        Marked(d, c, 1.0, 0, 500);
        Marked(d, c, 2.0, 40, 600);
        SwimPoseFrame between = d.FramesOf("c1")[1];
        bool proposed = d.Propose(between);
        Check(proposed && between.Source == "between" && Math.Abs(between.X[3] - (100 + 150 + 20)) < 0.01 && between.P[3] && between.S[3] == SwimPoseState.Visible,
            "between two marked pictures: halfway (" + R(between.X[3]) + ")");
        Check(between.S[SwimPoseKeys.LElbow] == SwimPoseState.Hidden && between.S[SwimPoseKeys.LToe] == SwimPoseState.Out, "the hidden points stay hidden, the points not seen not seen");
        Check(SwimPoseDataset.Missing(between).Count == 0, "with the proposals no point is missing");
        SwimPoseFrame far = d.FramesOf("c1")[3];
        d.Propose(far);
        Check(far.Source == "near" && Math.Abs(far.X[3] - (100 + 150 + 40 + 300)) < 0.01, "far from the others: the nearest moved with the swimmer (" + R(far.X[3]) + ")");
        SwimPoseFrame done = d.FramesOf("c1")[0];
        float before = done.X[3];
        Check(!d.Propose(done) && done.X[3] == before, "a marked picture gets no proposals");
        far.X[3] = 77;
        far.P[3] = false;
        far.S[5] = SwimPoseState.Unset;
        far.P[5] = false;
        d.Propose(far);
        Check(far.X[3] == 77 && far.S[5] != SwimPoseState.Unset, "the points placed stay, the others are proposed");
        SwimPoseDataset.Accept(far, 30);
        Check(far.P.All(x => !x) && far.Status == SwimPoseFrame.Done && far.Seconds == 30, "accepted: the proposals become its points");
        string snap = far.Snapshot();
        far.SwapSides();
        Check(far.X[SwimPoseKeys.RElbow] != 77 && far.X[SwimPoseKeys.LElbow] == 77, "left and right exchanged");
        far.Restore(snap);
        Check(far.X[SwimPoseKeys.RElbow] == 77, "undone");
        d.LearnNear(c);
        Check(c.Near == "R", "the side towards the camera: the side seen (" + c.Near + ")");

        d.Save();
        SwimPoseDataset e = SwimPoseDataset.Open(d.Root);
        SwimPoseFrame again = e.FramesOf("c1")[3];
        Check(e.Clips.Count == 1 && e.Frames.Count == 4 && again.X[3] == 77 && again.Status == SwimPoseFrame.Done && again.S[SwimPoseKeys.LToe] == SwimPoseState.Out
            && e.Keypoints.Length == 18 && e.Keypoints[0] == "head_top", "saved and opened again, the same");
        Check(File.ReadAllText(Path.Combine(d.Root, SwimPoseDataset.FileName)).Contains("\"r_fingertips\""), "the names of the points in the file of the training");

        // The athletes kept for the check: from 8 athletes, 15 in 100 (3 at least), the same for the same names.
        SwimPoseDataset h = new SwimPoseDataset();
        SwimPoseDataset h2 = new SwimPoseDataset();
        for (int n = 1; n <= 10; n++)
        {
            SwimPoseClip x = new SwimPoseClip();
            x.Key = "k" + n; x.Path = "v" + n + ".mp4"; x.Athlete = "Αθλητής " + n; x.Underwater = 1;
            h.Clips.Add(x);
            SwimPoseClip y = new SwimPoseClip();
            y.Key = "k" + (11 - n); y.Path = "v" + (11 - n) + ".mp4"; y.Athlete = "Αθλητής " + (11 - n); y.Underwater = 1;
            h2.Clips.Add(y);
        }

        h.AutoHold();
        h2.AutoHold();
        Check(h.Held.Count == 3 && h.Held.OrderBy(s => s).SequenceEqual(h2.Held.OrderBy(s => s)), "3 of 10 athletes kept, the same for the same names (" + string.Join(", ", h.Held) + ")");
        h.AutoHold();
        Check(h.Held.Count == 3, "kept once");
        SwimPoseDataset few = new SwimPoseDataset();
        for (int n = 1; n <= 5; n++)
        {
            SwimPoseClip x = new SwimPoseClip();
            x.Key = "f" + n; x.Path = "f" + n + ".mp4"; x.Athlete = "Α" + n; x.Underwater = 1;
            few.Clips.Add(x);
        }

        few.AutoHold();
        Check(few.Held.Count == 0, "with 5 athletes none kept yet");

        // The order: the next picture of the same video, then the athlete with the fewest marked pictures.
        SwimPoseDataset o = new SwimPoseDataset();
        o.Root = d.Root;
        string[] who = { "Αθλητής Α", "Αθλητής Β", "Αθλητής Γ" };
        for (int n = 0; n < 3; n++)
        {
            SwimPoseClip x = new SwimPoseClip();
            x.Key = "o" + n; x.Path = "o" + n + ".mp4"; x.Athlete = who[n]; x.Underwater = 1; x.Width = 100; x.Height = 100; x.Style = "fs"; x.Kind = "start";
            o.Clips.Add(x);
            o.SetPicks(x, new List<double> { 1, 2, 3 }, null, null);
        }

        foreach (SwimPoseFrame f in o.FramesOf("o0").Concat(o.FramesOf("o1").Take(1)))
            SwimPoseDataset.Accept(f, 10);
        SwimPoseFrame next = o.Next(null);
        Check(next != null && next.Clip == "o2" && Math.Abs(next.Time - 1) < 1e-6, "the athlete with no marked picture first (" + (next != null ? next.Clip : "none") + ")");
        SwimPoseFrame same = o.Next(o.FramesOf("o1")[1]);
        Check(same != null && same.Clip == "o1" && Math.Abs(same.Time - 3) < 1e-6, "then the next picture of the same video");
        o.Clips[2].Underwater = 0;
        SwimPoseFrame skip = o.Next(null);
        Check(skip != null && skip.Clip == "o1", "a video left out is not marked");
        SwimPoseTotals t = o.Count();
        Check(t.Done == 4 && t.Todo == 2 && t.Clips == 2, "the totals (" + t.Done + " done, " + t.Todo + " to do, " + t.Clips + " videos)");

        // The folders: the videos under them, the dataset folder itself passed by.
        string videos = Path.Combine(dir, "videos");
        Directory.CreateDirectory(Path.Combine(videos, "Αθλητής Β", "sub"));
        Directory.CreateDirectory(Path.Combine(videos, "x.swim"));
        File.WriteAllBytes(Path.Combine(videos, "Αθλητής Β", "Β_Εκκίνηση_Υποβρύχια.mp4"), new byte[300 * 1024]);
        File.WriteAllBytes(Path.Combine(videos, "Αθλητής Β", "sub", "two.MOV"), new byte[300 * 1024]);
        File.WriteAllBytes(Path.Combine(videos, "Αθλητής Β", "tiny.mp4"), new byte[10]);
        File.WriteAllBytes(Path.Combine(videos, "x.swim", "inside.mp4"), new byte[300 * 1024]);
        File.WriteAllBytes(Path.Combine(videos, "notes.txt"), new byte[300 * 1024]);
        SwimPoseDataset s2 = new SwimPoseDataset();
        s2.Root = Path.Combine(videos, "Αθλητής Β", "sub");
        int added = s2.Scan(new[] { videos });
        Check(added == 1 && s2.Clips[0].Athlete == "Αθλητής Β" && s2.Clips[0].Underwater == 1, "the videos of the folders (" + added + "), the folder of the data and the small files passed by");
        Check(s2.Scan(new[] { videos }) == 0 && s2.Folders.Count == 1, "scanned again: nothing twice");
    }
}
'@
} catch {
  Write-Output ('FAIL the code of the check did not compile: ' + (Cause $_.Exception))
  exit 1
}

$dir = [System.IO.Path]::Combine($work, 'files')
New-Item -ItemType Directory -Force -Path $dir | Out-Null
try { [PoseCheck]::Names() } catch { Write-Output ('FAIL Names: ' + (Cause $_.Exception)); $fails++ }
try { [PoseCheck]::Choice() } catch { Write-Output ('FAIL Choice: ' + (Cause $_.Exception)); $fails++ }
try { [PoseCheck]::Data($dir) } catch { Write-Output ('FAIL Data: ' + (Cause $_.Exception)); $fails++ }

if (Test-Path $ff) {
  try { [PoseCheck]::Video($ff, $dir) } catch { Write-Output ('FAIL Video: ' + (Cause $_.Exception)); $fails++ }
} else {
  Write-Output ('FAIL no ffmpeg.exe next to the program: ' + $ff); $fails++
}

[PoseCheck]::Lines | ForEach-Object { Write-Output $_; if ($_ -like 'FAIL *') { $fails++ } }

# ---- The English of the new texts.
$static = [System.Reflection.BindingFlags]'Static, Public, NonPublic'
$map = $a.GetType('Kinovea.ScreenManager.SwimLangEnglish', $true).GetField('Map', $static).GetValue($null)
$keys = @('Σημάδεμα σκελετού', 'Σημάδεμα σκελετού…', 'ΣΗΜΑΔΕΜΑ ΣΚΕΛΕΤΟΥ', 'ΛΗΨΕΙΣ', 'ΣΗΜΕΙΑ', 'ΚΕΦΑΛΙ', 'ΔΕΞΙΑ', 'ΑΡΙΣΤΕΡΑ', 'ΑΝΑ ΣΤΥΛ', 'ΑΝΑ ΦΑΣΗ',
  'ΚΑΡΕ ΑΠΟ ΑΥΤΗ ΤΗ ΛΗΨΗ', 'Κορυφή κεφαλιού', 'Πηγούνι', 'Καρπός', 'Άκρη δαχτύλων', 'Άκρη ποδιού', '{0} Δ', '{0} Α',
  'Σωστά → επόμενο καρέ', 'Καρέ {0} / {1} · {2:0.00} s', 'Σήμερα {0} καρέ · {1} λεπτά', '{0} αθλητές · {1} κρατιούνται για τον έλεγχο',
  'διαλέχτηκαν {0} καρέ{1}: όλες οι φάσεις, όχι σχεδόν ίδια καρέ', '✨ πρόταση · σύρε όσα είναι λάθος · Enter = σωστά', 'σύνθεση ή γραφικά',
  'πάνω από το νερό', 'δεν βρέθηκε το αρχείο', 'δεν βγήκε η εικόνα', 'δεν βρέθηκαν καρέ', 'ακυρώθηκε', 'Στοιχεία λήψης',
  'Τα 18 σημεία του σώματος σε καρέ των υποβρύχιων βίντεο, για να εκπαιδευτεί το δικό μας μοντέλο· όλα μένουν σε αυτόν τον υπολογιστή.')
$missing = @($keys | Where-Object { -not $map.ContainsKey($_) })
Check ($missing.Count -eq 0) ('the English of the new texts (' + $missing.Count + ' missing: ' + ($missing -join ' | ') + ')')

# ---- The window drawn (fictional athletes, a drawn swimmer), to -out and into the log.
try {
  $png = [System.IO.Path]::Combine($(if ($out) { $out } else { $dir }), 'pl_window.png')
  $a.GetType('Kinovea.ScreenManager.FormSwimPoseLabel', $true).GetMethod('Picture').Invoke($null, @($png))
  Check ((Test-Path $png) -and (Get-Item $png).Length -gt 50000) ('the window drawn (' + $(if (Test-Path $png) { (Get-Item $png).Length } else { 0 }) + ' bytes)')
  Add-Type -AssemblyName System.Drawing
  $img = [System.Drawing.Image]::FromFile($png)
  try {
    $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
    $ep = New-Object System.Drawing.Imaging.EncoderParameters(1)
    $ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]82)
    $ms = New-Object System.IO.MemoryStream
    $img.Save($ms, $codec, $ep)
    $bytes = $ms.ToArray()
  } finally { $img.Dispose() }
  $gzms = New-Object System.IO.MemoryStream
  $gz = New-Object System.IO.Compression.GZipStream($gzms, [System.IO.Compression.CompressionLevel]::Optimal)
  $gz.Write($bytes, 0, $bytes.Length); $gz.Close()
  $b64 = [Convert]::ToBase64String($gzms.ToArray())
  $sha = [BitConverter]::ToString([System.Security.Cryptography.SHA256]::Create().ComputeHash($bytes)).Replace('-', '').ToLowerInvariant()
  Write-Output ('=====B64-BEGIN pl_window.jpg ' + $bytes.Length + ' ' + $sha + '=====')
  for ($i = 0; $i -lt $b64.Length; $i += 2000) { Write-Output ('B64:' + $b64.Substring($i, [Math]::Min(2000, $b64.Length - $i))) }
  Write-Output '=====B64-END pl_window.jpg====='
} catch {
  Write-Output ('FAIL the window drawn: ' + (Cause $_.Exception)); $fails++
}

try { Remove-Item -Recurse -Force $work } catch { }
Write-Output ('marking of the skeleton: ' + $(if ($fails -eq 0) { 'all checks passed' } else { [string]$fails + ' failed' }))
if ($fails -gt 0) { exit 1 }
exit 0
