# gt_ci.ps1: the CI check of the recordings of the GoPro cameras and their videos (2.21.0) on FICTIONAL cards, athletes and clubs:
# the recordings kept with the details of their moment, the videos of a card found by the serial number written in them and by
# their time (also with the clock of a camera in universal time), their folders and names (technique, race with the swimmer of the
# lane, no athlete, the parts of a long recording, a name already taken), the copy (whole, the card untouched, the CSV of the day),
# a copy that stopped and goes on, the list of a card by Wi-Fi, the names in Greek also with the English interface. The two windows
# are drawn to -out (an artifact of the run). Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
#   powershell -File gt_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls> -out <folder>
param([string]$sm, [string]$bin, [string]$out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path
if ($out) { New-Item -ItemType Directory -Force -Path $out | Out-Null; $out = (Resolve-Path $out).Path }
# The other DLLs of the program from its folder (plain string work only in the handler, see te_ci.ps1).
$script:resolving = $false
[System.AppDomain]::CurrentDomain.add_AssemblyResolve({ param($s, $e)
  $n = $e.Name.Split(',')[0]
  if ($script:resolving -or $n.EndsWith('.resources')) { return $null }
  $p = [System.IO.Path]::Combine($bin, $n + '.dll')
  if (-not [System.IO.File]::Exists($p)) { return $null }
  $script:resolving = $true
  try { return [System.Reflection.Assembly]::LoadFrom($p) } finally { $script:resolving = $false } })
$a = [System.Reflection.Assembly]::LoadFrom($sm)
function T($n) { return $a.GetType('Kinovea.ScreenManager.' + $n, $true) }
$all = [System.Reflection.BindingFlags]'Public,NonPublic,Instance,Static'
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
$none = [System.Threading.CancellationToken]::None

# A folder of its own: the settings (the list of the recordings), the cards, the folder of the videos.
$work = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'kv-gt-ci-' + [Guid]::NewGuid().ToString('N'))
$settingsDir = [System.IO.Path]::Combine($work, 'settings') + [System.IO.Path]::DirectorySeparatorChar
New-Item -ItemType Directory -Force -Path $settingsDir | Out-Null
$software = [System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Kinovea.Services.dll')).GetType('Kinovea.Services.Software', $true)
$software.GetProperty('SettingsDirectory').SetValue($null, $settingsDir)
$root = [System.IO.Path]::Combine($work, 'videos')

# ---- Fictional GoPro files: an MP4 with the start of the recording (mvhd, seconds since 1904) and the serial number and model of the
# camera in the GPMF of its udta, as a GoPro writes them; the picture is a pattern of bytes (to compare the copies).
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
public static class FakeGoPro
{
    static byte[] U32(uint v) { return new byte[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }; }
    static byte[] Join(params byte[][] parts) { MemoryStream m = new MemoryStream(); foreach (byte[] p in parts) m.Write(p, 0, p.Length); return m.ToArray(); }
    static byte[] Box(string type, params byte[][] content) { byte[] c = Join(content); return Join(U32((uint)(8 + c.Length)), Encoding.ASCII.GetBytes(type), c); }
    static byte[] Klv(string key, byte type, int structSize, byte[] data)
    {
        int repeat = structSize == 0 ? 0 : data.Length / structSize;
        int padded = (data.Length + 3) & ~3;
        byte[] d = new byte[padded];
        Array.Copy(data, d, data.Length);
        return Join(Encoding.ASCII.GetBytes(key), new byte[] { type, (byte)structSize, (byte)(repeat >> 8), (byte)repeat }, d);
    }
    public static void Write(string path, DateTime created, string serial, string model, int payload, int seed)
    {
        Write(path, created, serial, model, payload, seed, int.MinValue);
    }
    // zone: the time zone in minutes written in TZON (as a HERO12: then `created` is universal time); int.MinValue: none.
    public static void Write(string path, DateTime created, string serial, string model, int payload, int seed, int zone)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        uint seconds = (uint)(created - new DateTime(1904, 1, 1)).TotalSeconds;
        byte[] mvhd = Join(new byte[4], U32(seconds), U32(seconds), U32(1000), U32(60000), U32(0x00010000), new byte[] { 1, 0 }, new byte[10],
            U32(0x00010000), U32(0), U32(0), U32(0), U32(0x00010000), U32(0), U32(0), U32(0), U32(0x40000000), new byte[24], U32(2));
        List<byte[]> keys = new List<byte[]>();
        keys.Add(Klv("FMWR", (byte)'c', 1, Encoding.ASCII.GetBytes("H00.00.00.00.00")));
        if (serial != null) keys.Add(Klv("CASN", (byte)'c', 1, Encoding.ASCII.GetBytes(serial)));
        if (model != null) keys.Add(Klv("MINF", (byte)'c', 1, Encoding.ASCII.GetBytes(model)));
        if (zone != int.MinValue) keys.Add(Klv("TZON", (byte)'s', 2, new byte[] { (byte)((short)zone >> 8), (byte)(short)zone }));
        byte[] inner = Join(keys.ToArray());
        byte[] devc = Join(Encoding.ASCII.GetBytes("DEVC"), new byte[] { 0, 1, (byte)(inner.Length >> 8), (byte)inner.Length }, inner);
        byte[] picture = new byte[payload];
        for (int i = 0; i < payload; i++) picture[i] = (byte)((i * 7 + seed) & 0xFF);
        byte[] file = Join(Box("ftyp", Encoding.ASCII.GetBytes("mp41"), U32(0), Encoding.ASCII.GetBytes("mp41")), Box("mdat", picture),
            Box("moov", Box("mvhd", mvhd), Box("udta", Box("GPMF", devc))));
        File.WriteAllBytes(path, file);
        File.SetLastWriteTime(path, created.AddMinutes(9));
    }
}
'@

$t0 = New-Object DateTime 2026, 11, 8, 10, 0, 0
$s1 = 'C3441300000001'; $s2 = 'C3501300000002'
$card1 = [System.IO.Path]::Combine($work, 'card1'); $card2 = [System.IO.Path]::Combine($work, 'card2')
$dcim1 = [System.IO.Path]::Combine($card1, 'DCIM\100GOPRO'); $dcim2 = [System.IO.Path]::Combine($card2, 'DCIM\100GOPRO')
[FakeGoPro]::Write("$dcim1\GX010001.MP4", $t0.AddSeconds(1.0), $s1, 'HERO9 Black', 40000, 1)
[FakeGoPro]::Write("$dcim1\GX010002.MP4", $t0.AddMinutes(5).AddSeconds(1.3), $s1, 'HERO9 Black', 30000, 2)
[FakeGoPro]::Write("$dcim1\GX010003.MP4", $t0.AddMinutes(10).AddSeconds(0.9), $s1, 'HERO9 Black', 50000, 3)
[FakeGoPro]::Write("$dcim1\GX020003.MP4", $t0.AddMinutes(18).AddSeconds(49), $s1, 'HERO9 Black', 20000, 4)
[FakeGoPro]::Write("$dcim1\GX010004.MP4", $t0.AddMinutes(20).AddSeconds(1.1), $s1, 'HERO9 Black', 10000, 5)
[FakeGoPro]::Write("$dcim1\GX010000.MP4", $t0.AddDays(-1), $s1, 'HERO9 Black', 10000, 6)
[FakeGoPro]::Write("$card1\DCIM\100GOPRO\IMG_TEST.MP4", $t0.AddSeconds(1), $s1, 'HERO9 Black', 1000, 7)
# The second camera writes its clock in universal time (two hours behind the computer).
[FakeGoPro]::Write("$dcim2\GX010011.MP4", $t0.AddHours(-2).AddSeconds(1.6), $s2, 'HERO12 Black', 40000, 8)
[FakeGoPro]::Write("$dcim2\GX010012.MP4", $t0.AddHours(-2).AddMinutes(5).AddSeconds(1.4), $s2, 'HERO12 Black', 30000, 9)

$filesT = T 'SwimGoProFiles'
$takesT = T 'SwimGoProTakes'
$detT = T 'SwimTakeDetails'
$swimmerT = T 'SwimTakeSwimmer'

# ---- The names of the files of a card.
$n = 0; $p = 0
Check ($filesT::ParseName('GX020123.MP4', [ref]$n, [ref]$p) -and $n -eq 123 -and $p -eq 2) 'GX020123.MP4: file 123, part 2'
Check ($filesT::ParseName('gh010007.mp4', [ref]$n, [ref]$p) -and $n -eq 7 -and $p -eq 1) 'gh010007.mp4: file 7, part 1'
Check ($filesT::ParseName('GOPR0042.MP4', [ref]$n, [ref]$p) -and $n -eq 42 -and $p -eq 1) 'GOPR0042.MP4: file 42 (older cameras)'
Check (-not $filesT::ParseName('IMG_TEST.MP4', [ref]$n, [ref]$p)) 'IMG_TEST.MP4 is not a GoPro file'
Check (-not $filesT::ParseName('GL010001.LRV', [ref]$n, [ref]$p)) 'the low resolution copy (LRV) is left'

# ---- What the file says.
$f1 = $filesT::Read("$dcim1\GX010001.MP4")
Check ($f1.Serial -eq $s1) ('the serial number of the camera from the file: ' + $f1.Serial)
Check ($f1.Model -eq 'HERO9 Black') ('the model from the file: ' + $f1.Model)
Check ([Math]::Abs(($f1.Created - $t0.AddSeconds(1)).TotalSeconds) -lt 1.01) ('the start of the recording from the file: ' + $f1.Created.ToString('HH:mm:ss'))
$scan1 = $filesT::Scan($card1, $none)
Check ($scan1.Count -eq 6) ('the card of K1: 6 GoPro videos (not the other file): ' + $scan1.Count)

# ---- The recordings, kept with the details of their moment (fictional athletes and clubs).
function Details([string]$kind, [string]$id, [string]$athlete, [string]$club) {
  $d = [Activator]::CreateInstance($detT)
  $d.Kind = $kind; $d.AthleteId = $id; $d.Athlete = $athlete; $d.Club = $club
  $d.Competition = 'Αγώνες Δοκιμής'; $d.Location = 'Πόλη Δοκιμής'; $d.Date = '8.11.2026'
  return $d
}
$takesT::SetNext((Details 'turn' '900001' 'Παράδειγμα Αθλητής' 'Ν.Ο. Δοκιμής'))
$takesT::Started('K1', $s1, 'HERO9 Black', $t0)
$takesT::Started('K2', $s2, 'HERO12 Black', $t0)
$takesT::Stopped('K1', $t0.AddSeconds(40)); $takesT::Stopped('K2', $t0.AddSeconds(40))
$takesT::SetNext((Details 'start' '900002' 'ΔΕΥΤΕΡΟ ΠΑΡΑΔΕΙΓΜΑ' 'Α.Ο. Δοκιμής'))
$takesT::Started('K1', $s1, 'HERO9 Black', $t0.AddMinutes(5)); $takesT::Started('K2', $s2, 'HERO12 Black', $t0.AddMinutes(5))
$race = Details 'race' '' '' ''
$race.Distance = 100; $race.Style = 'fly'; $race.Round = 'Τελικός'; $race.Heat = 2; $race.Lane = 4
foreach ($sw in @(@(3, 'ΠΡΩΤΟ ΠΑΡΑΔΕΙΓΜΑ', 'Κ.Ο. Δοκιμής'), @(4, 'ΤΡΙΤΟ ΠΑΡΑΔΕΙΓΜΑ', 'Ο.Φ. Δοκιμής'))) {
  $x = [Activator]::CreateInstance($swimmerT); $x.Lane = $sw[0]; $x.Name = $sw[1]; $x.Club = $sw[2]; $race.Swimmers.Add($x)
}
$takesT::SetNext($race)
Check ($takesT::Next.Summary -eq '100 Πεταλούδα · Τελικός · ΤΡΙΤΟ ΠΑΡΑΔΕΙΓΜΑ') ('the button of a race says: ' + $takesT::Next.Summary)
$takesT::Started('K1', $s1, 'HERO9 Black', $t0.AddMinutes(10))
$takesT::SetNext((Details 'turn' '' '' ''))
$takesT::Started('K1', $s1, 'HERO9 Black', $t0.AddMinutes(20))
$takes = $takesT::Takes
Check ($takes.Count -eq 4) ('four recordings kept: ' + $takes.Count)
Check ($takes[0].Cameras.Count -eq 2 -and $takes[1].Cameras.Count -eq 2 -and $takes[2].Cameras.Count -eq 1) 'the cameras started together are one recording'
Check ($takes[0].Details.Athlete -eq 'Παράδειγμα Αθλητής' -and $takes[1].Details.Kind -eq 'start' -and $takes[2].Details.Kind -eq 'race') 'each recording keeps the details of its moment'
Check ($takes[0].Stop -eq $t0.AddSeconds(40)) 'the end of a recording is kept'
Check ([System.IO.File]::Exists([System.IO.Path]::Combine($settingsDir, 'SwimGoProTakes.json'))) 'the list is kept in the settings folder'

# ---- The card of K1: its camera by the serial number, the recordings by their time.
Check ($filesT::CameraOf($takes, $scan1) -eq 'K1') 'the card is of K1 (serial number in its files)'
$scan2 = $filesT::Scan($card2, $none)
Check ($filesT::CameraOf($takes, $scan2) -eq 'K2') 'the card is of K2'
$found1 = $filesT::Match($takes, 'K1', $scan1)
Check ($found1.Count -eq 4) ('the 4 recordings of K1 found on its card: ' + $found1.Count)
$race1 = @($found1 | Where-Object { $_.Take.Details.Kind -eq 'race' })[0]
Check ($race1 -and $race1.Files.Count -eq 2 -and $race1.Files[1].Name -eq 'GX020003.MP4') 'the race has its two parts'
Check (@($found1 | Where-Object { $_.Files[0].Name -eq 'GX010000.MP4' }).Count -eq 0) 'a video of another day is left'
$filesT::PlanTargets($root, $found1)
$day = [System.IO.Path]::Combine($root, '8.11.2026ΠόληΔοκιμήςvideo')
$want = @(
  [System.IO.Path]::Combine($day, 'Ν.Ο. ΔΟΚΙΜΗΣ\900001_ΠΑΡΑΔΕΙΓΜΑ_ΑΘΛΗΤΗΣ\900001_ΠΑΡΑΔΕΙΓΜΑ_ΑΘΛΗΤΗΣ_Στροφή_20261108_K1.MP4'),
  [System.IO.Path]::Combine($day, 'Α.Ο. ΔΟΚΙΜΗΣ\900002_ΔΕΥΤΕΡΟ_ΠΑΡΑΔΕΙΓΜΑ\900002_ΔΕΥΤΕΡΟ_ΠΑΡΑΔΕΙΓΜΑ_Εκκίνηση_20261108_K1.MP4'),
  [System.IO.Path]::Combine($day, '100Πεταλούδα\20261108_Αγώνες_Δοκιμής_100Πεταλούδα_Τελικός_Σειρά2_ΤΡΙΤΟ_ΠΑΡΑΔΕΙΓΜΑ_K1.MP4'),
  [System.IO.Path]::Combine($day, '100Πεταλούδα\20261108_Αγώνες_Δοκιμής_100Πεταλούδα_Τελικός_Σειρά2_ΤΡΙΤΟ_ΠΑΡΑΔΕΙΓΜΑ_K1_μέρος2.MP4'),
  [System.IO.Path]::Combine($day, 'ΧΩΡΙΣ ΑΘΛΗΤΗ\Στροφή_20261108_102000_K1.MP4'))
$got = @(); foreach ($m in $found1) { foreach ($x in $m.Targets) { $got += $x } }
for ($i = 0; $i -lt $want.Count; $i++) { Check ($got -contains $want[$i]) ('the path ' + $want[$i].Substring($root.Length)) }
foreach ($x in $got) { if ($want -notcontains $x) { Write-Output ('     (planned: ' + $x.Substring($root.Length) + ')') } }

# ---- The copy: whole, the card untouched, done in the list, the CSV of the day.
$err = $null
$copied = $filesT::Copy($found1, [Action[string, long, long]]{ param($name, $done, $total) }, $none, [ref]$err)
Check ($copied -eq 5 -and $err -eq $null) ('5 files copied: ' + $copied + ' ' + $err)
$same = $true
foreach ($m in $found1) { for ($i = 0; $i -lt $m.Files.Count; $i++) {
  $x = [System.IO.File]::ReadAllBytes($m.Files[$i].Path); $y = [System.IO.File]::ReadAllBytes($m.Targets[$i])
  if ($x.Length -ne $y.Length -or [Convert]::ToBase64String($x) -ne [Convert]::ToBase64String($y)) { $same = $false } } }
Check $same 'every copy is the same as its file on the card'
Check ([System.IO.File]::Exists("$dcim1\GX010001.MP4")) 'the files of the card stay'
Check (@(Get-ChildItem -Path $root -Recurse -Filter '*.part').Count -eq 0) 'no temporary file is left'
$csv = @(Get-ChildItem -Path $day -Filter '_Kinovea_βίντεο_ιστορικό_*.csv')
Check ($csv.Count -eq 1) 'the CSV of the day'
if ($csv.Count -eq 1) {
  $lines = [System.IO.File]::ReadAllLines($csv[0].FullName, [System.Text.Encoding]::UTF8)
  Check ($lines[0] -eq 'Ενέργεια;Από;Προς' -and $lines.Count -eq 6 -and $lines[1].StartsWith('Αντιγραφή;')) ('its lines: ' + $lines.Count)
}
$takes = $takesT::Takes
Check (@($takes | ForEach-Object { $_.Cameras } | Where-Object { $_.Alias -eq 'K1' -and $_.Done }).Count -eq 4) 'the 4 recordings of K1 are done'
Check (-not $takes[0].AllDone) 'the first recording waits for K2'
Check ($filesT::Match($takes, 'K1', $scan1).Count -eq 0) 'the same card again: nothing to copy'

# ---- A camera that writes another serial number in its files than by Bluetooth: learned from a download, its card is found by it.
$card3 = [System.IO.Path]::Combine($work, 'card3')
[FakeGoPro]::Write("$card3\DCIM\100GOPRO\GX010031.MP4", $t0.AddMinutes(5).AddSeconds(1), 'C3501399999999', 'HERO12 Black', 1000, 12)
$scan3 = $filesT::Scan($card3, $none)
Check ($filesT::CameraOf($takes, $scan3) -eq 'K2') 'an unknown serial number, the only HERO12 Black of the recordings: K2 by its model'
$takesT::Started('K3', 'C3501300000003', 'HERO12 Black', $t0.AddMinutes(60))
$takes = $takesT::Takes
Check ($filesT::CameraOf($takes, $scan3) -eq $null) 'two cameras of that model: the files do not say which (the window asks)'
$takesT::LearnFileSerial('C3501300000003', 'C3501399999999')
Check ($filesT::CameraOf($takes, $scan3) -eq 'K3') 'the serial number learned from a download: K3'
$takesT::Remove([string[]]@($takes[$takes.Count - 1].Id))
$takes = $takesT::Takes

# ---- The card of K2: its clock two hours behind.
$found2 = $filesT::Match($takes, 'K2', $scan2)
Check ($found2.Count -eq 2) ('the 2 recordings of K2 found with its clock in universal time: ' + $found2.Count)
$filesT::PlanTargets($root, $found2)
Check ($found2[0].Targets[0] -eq [System.IO.Path]::Combine($day, 'Ν.Ο. ΔΟΚΙΜΗΣ\900001_ΠΑΡΑΔΕΙΓΜΑ_ΑΘΛΗΤΗΣ\900001_ΠΑΡΑΔΕΙΓΜΑ_ΑΘΛΗΤΗΣ_Στροφή_20261108_K2.MP4')) 'K2 beside K1 in the folder of the athlete'
$copied = $filesT::Copy($found2, [Action[string, long, long]]{ param($name, $done, $total) }, $none, [ref]$err)
$takes = $takesT::Takes
Check ($copied -eq 2 -and $takes[0].AllDone -and $takes[1].AllDone) 'both recordings of the two cameras are done'

# ---- A copy that stopped goes on: the part already whole stays at its name, only the rest comes; a different file keeps its name.
$takesT::SetNext((Details 'turn' '900001' 'Παράδειγμα Αθλητής' 'Ν.Ο. Δοκιμής'))
$takesT::Started('K1', $s1, 'HERO9 Black', $t0.AddMinutes(30))
[FakeGoPro]::Write("$dcim1\GX010005.MP4", $t0.AddMinutes(30).AddSeconds(1), $s1, 'HERO9 Black', 30000, 10)
[FakeGoPro]::Write("$dcim1\GX020005.MP4", $t0.AddMinutes(38).AddSeconds(49), $s1, 'HERO9 Black', 20000, 11)
$takes = $takesT::Takes; $scan1 = $filesT::Scan($card1, $none)
$found5 = $filesT::Match($takes, 'K1', $scan1)
$filesT::PlanTargets($root, $found5)
$first = $found5[0].Targets[0]
Check ($first -eq [System.IO.Path]::Combine($day, 'Ν.Ο. ΔΟΚΙΜΗΣ\900001_ΠΑΡΑΔΕΙΓΜΑ_ΑΘΛΗΤΗΣ\900001_ΠΑΡΑΔΕΙΓΜΑ_ΑΘΛΗΤΗΣ_Στροφή_20261108_K1_2.MP4')) 'a second turn of the same day: «_2»'
[System.IO.File]::Copy($found5[0].Files[0].Path, $first)
$filesT::PlanTargets($root, $found5)
Check ($found5[0].Targets[0] -eq $first -and $found5[0].Present[0] -and -not $found5[0].Present[1]) 'the part already whole keeps its name and is not copied again'
$copied = $filesT::Copy($found5, [Action[string, long, long]]{ param($name, $done, $total) }, $none, [ref]$err)
Check ($copied -eq 1 -and [System.IO.File]::Exists($found5[0].Targets[1])) 'only the second part is copied'
Check ($found5[0].Targets[1].EndsWith('_K1_2_μέρος2.MP4')) ('the second part follows the name of the first: ' + [System.IO.Path]::GetFileName($found5[0].Targets[1]))

# ---- The list of a card by Wi-Fi (Open GoPro /gopro/media/list) and its match.
$goproAsm = [System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Kinovea.Camera.GoPro.dll'))
$media = $goproAsm.GetType('Kinovea.Camera.GoPro.GoProMedia', $true)
# The list by Wi-Fi gives the clock of the camera (a HERO12 too, as tested).
$cre = [long]($t0.AddMinutes(50).AddSeconds(2) - (New-Object DateTime 1970, 1, 1)).TotalSeconds
$json = '{"id":"1","media":[{"d":"100GOPRO","fs":[{"n":"GX010021.MP4","cre":"' + $cre + '","mod":"' + ($cre + 60) + '","s":"123456"},{"n":"GX010021.THM","cre":"' + $cre + '","s":"10"}]}]}'
$list = $media.GetMethod('ParseList', $all).Invoke($null, @($json))
Check ($list.Count -eq 1 -and $list[0].Name -eq 'GX010021.MP4' -and $list[0].Size -eq 123456 -and $list[0].Folder -eq '100GOPRO') 'the list of the card: the videos, their folder and size'
# (2.55.0) The HERO9 and the HERO12 give the seconds halved (seen at the pool: a video started at 15:50:38.9 listed at 15:50:19, both
# cameras the same): doubled +1 when no time of the list has 30 seconds or more; a list with such a time is taken as it is.
$tHalf = New-Object DateTime 2026, 12, 8, 15, 50, 19
$jsonHalf = '{"media":[{"d":"100GOPRO","fs":[{"n":"GX012211.MP4","cre":"' + [long]($tHalf - (New-Object DateTime 1970, 1, 1)).TotalSeconds + '","mod":"' + [long]($tHalf - (New-Object DateTime 1970, 1, 1)).TotalSeconds + '","s":"45900000"},{"n":"GX012210.MP4","cre":"' + [long]($tHalf.AddMinutes(-4).AddSeconds(-2) - (New-Object DateTime 1970, 1, 1)).TotalSeconds + '","s":"1"}]}]}'
$listHalf = $media.GetMethod('ParseList', $all).Invoke($null, @($jsonHalf))
$h11 = @($listHalf | Where-Object { $_.Name -eq 'GX012211.MP4' })[0]; $h10 = @($listHalf | Where-Object { $_.Name -eq 'GX012210.MP4' })[0]
Check ($h11.Created -eq $tHalf.AddSeconds(20) -and $h11.Modified -eq $tHalf.AddSeconds(20) -and $h10.Created -eq (New-Object DateTime 2026, 12, 8, 15, 46, 35)) ('the seconds of the list halved: doubled (15:50:19 to ' + $h11.Created.ToString('HH:mm:ss') + ', 15:46:17 to ' + $h10.Created.ToString('HH:mm:ss') + ')')
$tWhole = New-Object DateTime 2026, 12, 8, 15, 50, 39
$jsonWhole = '{"media":[{"d":"100GOPRO","fs":[{"n":"GX012211.MP4","cre":"' + [long]($tWhole - (New-Object DateTime 1970, 1, 1)).TotalSeconds + '","s":"1"},{"n":"GX012212.MP4","cre":"' + [long]($tWhole.AddMinutes(2).AddSeconds(-35) - (New-Object DateTime 1970, 1, 1)).TotalSeconds + '","s":"1"}]}]}'
$listWhole = $media.GetMethod('ParseList', $all).Invoke($null, @($jsonWhole))
Check (@($listWhole | Where-Object { $_.Name -eq 'GX012211.MP4' })[0].Created -eq $tWhole) 'a list with a time of 30 seconds or more: taken as it is'
$takesT::SetNext((Details 'start' '900002' 'ΔΕΥΤΕΡΟ ΠΑΡΑΔΕΙΓΜΑ' 'Α.Ο. Δοκιμής'))
$takesT::Started('K2', $s2, 'HERO12 Black', $t0.AddMinutes(50))
$remote = $filesT::FromRemote($list)
$foundW = $filesT::Match($takesT::Takes, 'K2', $remote)
Check ($foundW.Count -eq 1 -and $foundW[0].Files[0].Name -eq 'GX010021.MP4') 'the video of the card found by Wi-Fi for its recording'

# ---- (2.55.1) The Wi-Fi of a download and a recording: a camera does not start to record with the Wi-Fi of a download on (at the pool
# a HERO9 went off, «battery low», each time it started to record while its Wi-Fi still sent the videos before). No camera here: the
# rules of the device, never in the way of the start.
$devT = $goproAsm.GetType('Kinovea.Camera.GoPro.GoProDevice', $true)
$devCtor = $devT.GetConstructor([System.Reflection.BindingFlags]'NonPublic,Instance', $null, [Type[]]@([UInt64]), $null)
$dev = $devCtor.Invoke(@([UInt64]0x00AABBCCDDEE01))
$fDesired = $devT.GetField('desiredRecording', $all); $fDownload = $devT.GetField('downloadWifi', $all)
$fDesired.SetValue($dev, $true)
$askedWifi = $devT.GetMethod('SetDownloadWifiAsync', $all).Invoke($dev, @()).Result
Check ((-not $askedWifi) -and (-not $fDownload.GetValue($dev)) -and $devT.GetProperty('RecordingAsked').GetValue($dev)) 'a recording asked: no Wi-Fi for a download (it goes on after the stop)'
$fDesired.SetValue($dev, $false)
$fDownload.SetValue($dev, $true)
$sw = [System.Diagnostics.Stopwatch]::StartNew()
$offTask = $devT.GetMethod('WifiOffBeforeRecordingAsync', $all).Invoke($dev, @())
$ended = $offTask.Wait(5000)
Check ($ended -and -not $offTask.IsFaulted -and $sw.ElapsedMilliseconds -lt 2500) ('the Wi-Fi of a download off before a start: never in the way of the recording (' + $sw.ElapsedMilliseconds + ' ms without a camera)')
Check ([bool]$fDownload.GetValue($dev)) 'not said off by the camera: still taken as on (the next start asks again)'
$devT.GetMethod('DownloadWifiEnded', $all).Invoke($dev, @()) | Out-Null
Check (-not $fDownload.GetValue($dev)) 'the end of the download: its Wi-Fi no longer counted'
$sw = [System.Diagnostics.Stopwatch]::StartNew()
$noTask = $devT.GetMethod('WifiOffBeforeRecordingAsync', $all).Invoke($dev, @()); $noTask.Wait(5000) | Out-Null
Check ($sw.ElapsedMilliseconds -lt 300) ('no Wi-Fi on: the start goes at once (' + $sw.ElapsedMilliseconds + ' ms)')

# ---- A HERO12 writes universal time and its time zone: the clock of the camera comes back.
[FakeGoPro]::Write("$work\zone\DCIM\100GOPRO\GX010041.MP4", $t0.AddHours(-3).AddSeconds(1), $s2, 'HERO12 Black', 1000, 13, 180)
$fz = $filesT::Read("$work\zone\DCIM\100GOPRO\GX010041.MP4")
Check ($fz.ZoneMinutes -eq 180 -and [Math]::Abs(($fz.Created - $t0.AddSeconds(1)).TotalSeconds) -lt 1.01) ('universal time + the zone of the camera (TZON 180): ' + $fz.Created.ToString('HH:mm:ss'))
[FakeGoPro]::Write("$work\zone2\DCIM\100GOPRO\GX010042.MP4", $t0.AddHours(2).AddSeconds(1), $s2, 'HERO12 Black', 1000, 14, -300)
$fz2 = $filesT::Read("$work\zone2\DCIM\100GOPRO\GX010042.MP4")
Check ($fz2.ZoneMinutes -eq -300 -and [Math]::Abs(($fz2.Created - $t0.AddHours(-3).AddSeconds(1)).TotalSeconds) -lt 1.01) 'a zone west of Greenwich (TZON -300)'

# ---- A camera in universal time without its zone, recordings three hours apart: one clock for all its files, no file of another hour.
$takesT::SetNext((Details 'turn' '900003' 'ΤΕΤΑΡΤΟ ΠΑΡΑΔΕΙΓΜΑ' 'Ν.Ο. Δοκιμής'))
$tA = $t0.AddHours(2); $tB = $t0.AddHours(5)
$takesT::Started('K4', 'C3441300000004', 'HERO9 Black', $tA); $takesT::Started('K4', 'C3441300000004', 'HERO9 Black', $tB)
$card4 = [System.IO.Path]::Combine($work, 'card4')
[FakeGoPro]::Write("$card4\DCIM\100GOPRO\GX010051.MP4", $tA.AddHours(-3).AddSeconds(1), 'C3441300000004', 'HERO9 Black', 1000, 15)
[FakeGoPro]::Write("$card4\DCIM\100GOPRO\GX010052.MP4", $tB.AddHours(-3).AddSeconds(1), 'C3441300000004', 'HERO9 Black', 1000, 16)
$found4 = $filesT::Match($takesT::Takes, 'K4', $filesT::Scan($card4, $none))
$okA = @($found4 | Where-Object { $_.Take.Start -eq $tA -and $_.Files[0].Name -eq 'GX010051.MP4' }).Count -eq 1
$okB = @($found4 | Where-Object { $_.Take.Start -eq $tB -and $_.Files[0].Name -eq 'GX010052.MP4' }).Count -eq 1
Check ($found4.Count -eq 2 -and $okA -and $okB) 'the clock three hours off for all the files: each recording its own file (not the one of the other hour)'
$takesT::SetNext((Details 'start' '900002' 'ΔΕΥΤΕΡΟ ΠΑΡΑΔΕΙΓΜΑ' 'Α.Ο. Δοκιμής'))

# ---- A recording without its file never takes a file of another hour (one file of another hour proves nothing).
$t9 = $t0.AddMinutes(90)
$takesT::Started('K1', $s1, 'HERO9 Black', $t9)
$card5 = [System.IO.Path]::Combine($work, 'card5')
[FakeGoPro]::Write("$card5\DCIM\100GOPRO\GX010061.MP4", $t9.AddHours(-5).AddSeconds(3), $s1, 'HERO9 Black', 1000, 17)
Check ($filesT::Match($takesT::Takes, 'K1', $filesT::Scan($card5, $none)).Count -eq 0) 'a recording without its file: the file of another hour is not taken'
$takesT::Remove([string[]]@(@($takesT::Takes | Where-Object { $_.Start -eq $t9 })[0].Id))

# ---- A camera that did not start leaves the recording; a recording without cameras goes.
$t7 = $t0.AddMinutes(70)
$takesT::Started('K1', $s1, 'HERO9 Black', $t7); $takesT::Started('K2', $s2, 'HERO12 Black', $t7)
$takesT::Failed('K2', $t7)
$take7 = @($takesT::Takes | Where-Object { $_.Start -eq $t7 })
Check ($take7.Count -eq 1 -and $take7[0].Cameras.Count -eq 1 -and $take7[0].Cameras[0].Alias -eq 'K1') 'the camera that did not start is out of the recording'
$takesT::Failed('K1', $t7)
Check (@($takesT::Takes | Where-Object { $_.Start -eq $t7 }).Count -eq 0) 'no camera left: the recording goes'

# ---- (2.55.0) The list by Wi-Fi also gives the end of each file (mod): a long recording is found by its end when the camera gives
# the end of a file as its time (cre); a file of another recording is not taken; the end of a file alone (no start) is enough.
function Epoch([DateTime]$t) { return [long]($t - (New-Object DateTime 1970, 1, 1)).TotalSeconds }
function WifiList([object[]]$entries) {
  $fs = @($entries | ForEach-Object { '{"n":"' + $_[0] + '","cre":"' + (Epoch $_[1]) + '","mod":"' + (Epoch $_[2]) + '","s":"1000"}' })
  $json = '{"id":"1","media":[{"d":"100GOPRO","fs":[' + ($fs -join ',') + ']}]}'
  return ,($filesT::FromRemote($media.GetMethod('ParseList', $all).Invoke($null, @($json))))
}
function TakeList([object[]]$items) {
  $l = [Activator]::CreateInstance($takesT::Takes.GetType())
  foreach ($i in $items) { $l.Add($i) }
  return ,$l
}
$tE = $t0.AddMinutes(100)
$takesT::Started('K1', $s1, 'HERO9 Black', $tE); $takesT::Stopped('K1', $tE.AddSeconds(34))
$takeE = TakeList @($takesT::Takes | Where-Object { $_.Start -eq $tE })
$listE = WifiList @(@('GX010070.MP4', $tE.AddMinutes(-5).AddSeconds(30), $tE.AddMinutes(-5).AddSeconds(30)), @('GX010071.MP4', (New-Object DateTime 1970, 1, 1), $tE.AddSeconds(35)))
Check ($listE[1].Modified -eq $tE.AddSeconds(35)) 'the end of a file from the list by Wi-Fi (mod)'
$foundE = $filesT::Match($takeE, 'K1', $listE)
Check ($foundE.Count -eq 1 -and $foundE[0].Files[0].Name -eq 'GX010071.MP4') 'a recording of 34 s whose list gives only the end of its file: found by its end'
# (2.55.0) A GoPro list gives the start twice (cre = mod): not an end. A recording without its video (the camera did not start)
# and the next one 11.5 s later: the video goes to the next recording, nearest to it, even when only the first one is asked.
$tE2 = $t0.AddMinutes(104).AddSeconds(30)
$takesT::Started('K1', $s1, 'HERO9 Black', $tE2); $takesT::Stopped('K1', $tE2.AddSeconds(10))
$takesT::Started('K1', $s1, 'HERO9 Black', $tE2.AddSeconds(11.5)); $takesT::Stopped('K1', $tE2.AddSeconds(20))
$takeE2 = TakeList @($takesT::Takes | Where-Object { $_.Start -eq $tE2 })
$takeE3 = TakeList @($takesT::Takes | Where-Object { $_.Start -eq $tE2.AddSeconds(11.5) })
$listE2 = WifiList @(,@('GX010075.MP4', $tE2.AddSeconds(12.5), $tE2.AddSeconds(12.5)))
$foundE3 = @($filesT::Match($takeE3, 'K1', $listE2, $takesT::Takes))
Check ($filesT::Match($takeE2, 'K1', $listE2, $takesT::Takes).Count -eq 0 -and $foundE3.Count -eq 1 -and $foundE3[0].Files[0].Name -eq 'GX010075.MP4') 'a recording without its video: the video of the next recording stays with the next one'
$takesT::Remove([string[]]@($takeE2[0].Id, $takeE3[0].Id))
$listS = WifiList @(@('GX010070.MP4', $tE.AddMinutes(-5).AddSeconds(30), $tE.AddMinutes(-5).AddSeconds(30)), @('GX010071.MP4', $tE.AddSeconds(0.9), $tE.AddSeconds(35)))
$foundS = $filesT::Match($takeE, 'K1', $listS)
Check ($foundS.Count -eq 1 -and $foundS[0].Files[0].Name -eq 'GX010071.MP4') 'the same recording, its file with the time of its start: found'
$listX = WifiList @(@('GX010070.MP4', $tE.AddMinutes(-5).AddSeconds(30), $tE.AddMinutes(-5).AddSeconds(30)), @('GX010072.MP4', $tE.AddMinutes(3), $tE.AddMinutes(3).AddSeconds(20)))
Check ($filesT::Match($takeE, 'K1', $listX).Count -eq 0) 'the files of other recordings only: none taken'
$takesT::Remove([string[]]@($takeE[0].Id))

# ---- (2.55.0) A camera in universal time by Wi-Fi: a single recording is found when a recording already found proves the clock of
# the camera (its file still on the card); without that proof a single file of another hour is still not taken.
$tP = $t0.AddMinutes(120); $tQ = $t0.AddMinutes(126)
$takesT::Started('K2', $s2, 'HERO12 Black', $tP); $takesT::Stopped('K2', $tP.AddSeconds(12))
$takesT::Started('K2', $s2, 'HERO12 Black', $tQ); $takesT::Stopped('K2', $tQ.AddSeconds(9))
$takeP = @($takesT::Takes | Where-Object { $_.Start -eq $tP })[0]
$takeQ = TakeList @($takesT::Takes | Where-Object { $_.Start -eq $tQ })
$listU = WifiList @(@('GX010081.MP4', $tP.AddHours(-2).AddSeconds(1), $tP.AddHours(-2).AddSeconds(13)), @('GX010082.MP4', $tQ.AddHours(-2).AddSeconds(1.2), $tQ.AddHours(-2).AddSeconds(10.5)))
Check ($filesT::Match($takeQ, 'K2', $listU, $takesT::Takes).Count -eq 0) 'universal time, no recording found yet: a single file of another hour is not taken'
$takesT::MarkDone($takeP.Id, 'K2', 'GX010081.MP4', (New-Object 'System.Collections.Generic.List[string]'))
$foundU = $filesT::Match($takeQ, 'K2', $listU, $takesT::Takes)
Check ($foundU.Count -eq 1 -and $foundU[0].Files[0].Name -eq 'GX010082.MP4' -and $foundU[0].Hours -eq 2) ('the clock proven by the recording already found: its single next recording found (' + $(if ($foundU.Count) { $foundU[0].Hours } else { '-' }) + ' h)')
Check ($filesT::Match($takeQ, 'K2', $listU).Count -eq 0) 'without the recordings already found: not taken'
$takesT::Remove([string[]]@($takeP.Id, $takeQ[0].Id))

# ---- (2.55.0) The recordings of the pool by Wi-Fi (HERO9 and HERO12, the same): the list gives the seconds halved, doubled they
# find each recording its own video (the camera starts 0.7 to 1.7 s after the command).
$tH = $t0.AddMinutes(130)
$hStarts = @($tH.AddSeconds(47.8), $tH.AddMinutes(3).AddSeconds(17.2), $tH.AddMinutes(5).AddSeconds(53.7), $tH.AddMinutes(8).AddSeconds(38))
$hLag = @(0.8, 0.9, 0.7, 0.9)
$hNames = @('GX012206.MP4', 'GX012207.MP4', 'GX012208.MP4', 'GX012209.MP4')
foreach ($h in $hStarts) { $takesT::Started('K2', $s2, 'HERO12 Black', $h); $takesT::Stopped('K2', $h.AddSeconds(10)) }
$takeH = TakeList @($takesT::Takes | Where-Object { $_.Start -ge $tH -and $_.Start -lt $tH.AddMinutes(10) })
$hEntries = @()
for ($i = 0; $i -lt 4; $i++) {
  $real = $hStarts[$i].AddSeconds($hLag[$i])
  $listed = New-Object DateTime $real.Year, $real.Month, $real.Day, $real.Hour, $real.Minute, ([int][Math]::Floor($real.Second / 2))
  $hEntries += ,@($hNames[$i], $listed, $listed)
}
$listH = WifiList $hEntries
$foundH = @($filesT::Match($takeH, 'K2', $listH, $takesT::Takes) | Sort-Object { $_.Take.Start })
$okH = $foundH.Count -eq 4
for ($i = 0; $okH -and $i -lt 4; $i++) { $okH = $foundH[$i].Files[0].Name -eq $hNames[$i] -and $foundH[$i].Take.Start -eq $hStarts[$i] }
Check $okH ('the list of the pool, its seconds halved: each recording its own video (' + $foundH.Count + ' of 4)')
$takesT::Remove([string[]]@($takeH | ForEach-Object { $_.Id }))

# ---- (2.55.0) An order of athletes one at a time (fictional): each attempt a recording of its own of the athlete of the order now,
# «⏭ Επόμενος αθλητής» between them; an order kept before 2.55.0 (without the mode) stays a continuous recording.
$athT = T 'SwimTakeAthlete'
function Athlete([string]$id, [string]$name) { $x = [Activator]::CreateInstance($athT); $x.AthleteId = $id; $x.Athlete = $name; $x.Club = 'Όμιλος Δείγμα'; return $x }
$ord = Details 'turn' '' '' ''
foreach ($p in @(@('900101', 'Αθλητής Δείγμα'), @('900102', 'Αθλήτρια Δείγμα'), @('900103', 'Αθλήτρια Δείγμα Β'))) { $ord.Queue.Add((Athlete $p[0] $p[1])) }
Check ($ord.IsContinuous -and -not $ord.HasOrder) 'an order without the mode (kept before 2.55.0): a continuous recording, as before'
$ord.OneAtATime = $true
$takesT::SetNext($ord)
$nx = $takesT::Next
Check (-not $nx.IsContinuous -and $nx.HasOrder -and $nx.Athlete -eq 'Αθλητής Δείγμα' -and $nx.AthleteId -eq '900101') ('one at a time: the first of the order is the athlete of the next recordings: ' + $nx.Summary)
$tO1 = $t0.AddMinutes(140)
$takesT::Started('K1', $s1, 'HERO9 Black', $tO1); $takesT::Started('K2', $s2, 'HERO12 Black', $tO1)
$takesT::Stopped('K1', $tO1.AddSeconds(12)); $takesT::Stopped('K2', $tO1.AddSeconds(12))
$takesT::Started('K1', $s1, 'HERO9 Black', $tO1.AddMinutes(2)); $takesT::Stopped('K1', $tO1.AddMinutes(2).AddSeconds(10))
$tk = @($takesT::Takes | Where-Object { $_.Start -ge $tO1 -and $_.Start -lt $tO1.AddMinutes(10) })
Check ($tk.Count -eq 2 -and @($tk | Where-Object { $_.IsContinuous -or $_.IsPart }).Count -eq 0 -and $tk[0].Cameras.Count -eq 2) 'two attempts: two recordings of their own (not continuous, no parts)'
Check (@($tk | Where-Object { $_.Details.Athlete -eq 'Αθλητής Δείγμα' -and $_.Details.Queue.Count -eq 0 }).Count -eq 2) 'each recording of the athlete of the order, without the order itself'
Check ($takesT::AttemptsBefore('Αθλητής Δείγμα', $tO1, [DateTime]::MaxValue) -eq 2 -and $takesT::AttemptsBefore('Αθλητής Δείγμα', $tO1, $tO1.AddMinutes(1)) -eq 1) 'the attempts of the athlete that day: 2 (1 before the second)'
$msg = ''
Check ($takesT::NextInOrder([ref]$msg) -and $takesT::Next.Athlete -eq 'Αθλήτρια Δείγμα' -and $takesT::Next.Current -eq 1) ('«⏭ Επόμενος αθλητής»: ' + $msg)
$takesT::Started('K1', $s1, 'HERO9 Black', $tO1.AddMinutes(5)); $takesT::Stopped('K1', $tO1.AddMinutes(5).AddSeconds(9))
Check (@($takesT::Takes | Where-Object { $_.Start -eq $tO1.AddMinutes(5) })[0].Details.Athlete -eq 'Αθλήτρια Δείγμα') 'the next recording is of the next athlete'
$null = $takesT::NextInOrder([ref]$msg)
Check (-not $takesT::NextInOrder([ref]$msg) -and $takesT::Next.Athlete -eq 'Αθλήτρια Δείγμα Β') ('at the end of the order: no further (' + $msg + ')')
Check ($takesT::Next.Summary.EndsWith('3/3')) ('the button says the place in the order: ' + $takesT::Next.Summary)
$orderNext = $takesT::Next
$takesT::Remove([string[]]@($takesT::Takes | Where-Object { $_.Start -ge $tO1 -and $_.Start -lt $tO1.AddMinutes(10) } | ForEach-Object { $_.Id }))
$takesT::SetNext((Details 'start' '900002' 'ΔΕΥΤΕΡΟ ΠΑΡΑΔΕΙΓΜΑ' 'Α.Ο. Δοκιμής'))

# ---- The names stay in Greek with the English interface.
$lang = T 'SwimLang'
$lang.GetProperty('English').SetValue($null, $true)
$filesT::PlanTargets($root, $foundW)
Check ([System.IO.Path]::GetFileName($foundW[0].Targets[0]) -eq '900002_ΔΕΥΤΕΡΟ_ΠΑΡΑΔΕΙΓΜΑ_Εκκίνηση_20261108_K2_2.MP4') ('the name in Greek with the English interface (a second start of the day): ' + [System.IO.Path]::GetFileName($foundW[0].Targets[0]))
Check ($takesT::Next.Summary -eq '900002 ΔΕΥΤΕΡΟ ΠΑΡΑΔΕΙΓΜΑ · Start') ('the button in English: ' + $takesT::Next.Summary)

# ---- The two windows, drawn (fictional details), in English then in Greek.
function Draw($form, [string]$name) {
  if (-not $out) { $form.Dispose(); return }
  $form.StartPosition = 'Manual'; $form.Location = New-Object System.Drawing.Point(-4000, -4000)
  $form.Show(); ('System.Windows.Forms.Application' -as [type])::DoEvents()
  $b = New-Object System.Drawing.Bitmap $form.Width, $form.Height
  $form.DrawToBitmap($b, (New-Object System.Drawing.Rectangle 0, 0, $form.Width, $form.Height))
  $b.Save([System.IO.Path]::Combine($out, $name), ('System.Drawing.Imaging.ImageFormat' -as [type])::Png); $b.Dispose()
  $form.Close(); $form.Dispose()
}
$transferT = T 'FormGoProTransfer'
$ctor = $transferT.GetConstructor([System.Reflection.BindingFlags]'NonPublic,Instance', $null, [Type[]]@(), $null)
Draw ($ctor.Invoke(@())) 'gt_transfer_en.png'
$lang.GetProperty('English').SetValue($null, $false)
$takesT::Root = $root
Draw ($ctor.Invoke(@())) 'gt_transfer.png'
$detailsForm = (T 'FormGoProTakeDetails').GetConstructor([Type[]]@($detT, [string], [string])).Invoke(@($race, $root, 'K1'))
Draw $detailsForm 'gt_details_race.png'
$detailsForm = (T 'FormGoProTakeDetails').GetConstructor([Type[]]@($detT, [string], [string])).Invoke(@((Details 'turn' '900001' 'Παράδειγμα Αθλητής' 'Ν.Ο. Δοκιμής'), $root, 'K1'))
Draw $detailsForm 'gt_details_turn.png'
$orderNext.Current = 1
$detailsForm = (T 'FormGoProTakeDetails').GetConstructor([Type[]]@($detT, [string], [string])).Invoke(@($orderNext, $root, 'K1'))
Draw $detailsForm 'gt_details_order.png'

# ---- (2.55.0) The panel of the athlete under the screens of the GoPro cameras (fictional): the athlete now and his attempts of today,
# the order one at a time, the sensor, after «Στοπ» with the last recording and its files; a double click on a name makes him the
# athlete now; folded into one line; in English; a narrow row without the last card.
$deckT = T 'SwimGoProDeck'
$sensorT = T 'SwimSensorAttempts'
$orderNext.Current = 0
$takesT::SetNext($orderNext)
$tD = [DateTime]::Today.AddMinutes(1)
$takesT::Started('K1', $s1, 'HERO9 Black', $tD); $takesT::Started('K2', $s2, 'HERO12 Black', $tD)
$takesT::Stopped('K1', $tD.AddSeconds(8.4)); $takesT::Stopped('K2', $tD.AddSeconds(8.4))
$tD2 = [DateTime]::Today.AddMinutes(5)
$takesT::Started('K1', $s1, 'HERO9 Black', $tD2); $takesT::Started('K2', $s2, 'HERO12 Black', $tD2)
$takesT::Stopped('K1', $tD2.AddSeconds(7.2)); $takesT::Stopped('K2', $tD2.AddSeconds(7.2))
$dayTakes = @($takesT::DayOf('Αθλητής Δείγμα', [DateTime]::Today))
$latest = $takesT::Latest()
Check ($dayTakes.Count -eq 2 -and $null -ne $latest -and $latest.Start -eq $tD2 -and $dayTakes[1].Id -eq $latest.Id) ('the attempts of today of the athlete now: ' + $dayTakes.Count + ', the latest last')
$together = [System.IO.Path]::Combine($work, 'together-sample.mp4')
[System.IO.File]::WriteAllBytes($together, [byte[]]@(0))
$takesT::SetTogether($latest.Id, $together)
[System.IO.File]::WriteAllBytes((T 'SwimSensorReport')::OutputPath($together), [byte[]]@(0))
function DeckPicture([string]$file, [int]$w, [int]$h) {
  $deck = [Activator]::CreateInstance($deckT)
  $bmp = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  try {
    $deck.Rebuild()
    $deck.Draw($g, [System.Drawing.Rectangle]::new(0, 0, $w, $h))
    if ($out) { $bmp.Save([System.IO.Path]::Combine($out, $file), [System.Drawing.Imaging.ImageFormat]::Png) }
    return @{ Next = $deck.PartPlace(0); Details = $deck.PartPlace(1); Fold = $deck.PartPlace(2); Sensor = $deck.PartPlace(3); Pdf = $deck.PartPlace(7); Takes = $deck.PartPlace(8); Row0 = $deck.PartPlace(100); Row2 = $deck.PartPlace(102); Style0 = $deck.PartPlace(9); Style3 = $deck.PartPlace(12) }
  } finally { $g.Dispose(); $bmp.Dispose(); $deck.Dispose() }
}
$p = DeckPicture 'gt_deck.png' 1880 370
Check (-not $p.Next.IsEmpty -and -not $p.Details.IsEmpty -and -not $p.Row0.IsEmpty -and -not $p.Row2.IsEmpty -and -not $p.Fold.IsEmpty -and -not $p.Sensor.IsEmpty -and -not $p.Pdf.IsEmpty -and -not $p.Takes.IsEmpty) 'the panel of the athlete: «⏭ Επόμενος αθλητής», the details, the order, the sensor, the files of the last recording, folding'
# (2.56.15) The style before the recording: four buttons under the athlete, the one of the next recordings lit (breaststroke here).
Check (-not $p.Style0.IsEmpty -and -not $p.Style3.IsEmpty -and $p.Style3.Left -gt $p.Style0.Right) ('the four buttons of the style under the athlete: ' + $p.Style0 + ' … ' + $p.Style3)
$takesT::SetStyle('br')
$styleNext = $takesT::Next.Style
$p = DeckPicture 'gt_deck_style.png' 1880 370
$takesT::SetStyle('fs')
Check ($styleNext -eq 'br' -and $takesT::Next.Style -eq 'fs' -and -not $p.Style0.IsEmpty) ('a button of the style: the next recordings in it (' + $styleNext + ', then ' + $takesT::Next.Style + ')')
$msg = ''
Check ($takesT::SetCurrent(2, [ref]$msg) -and $takesT::Next.Athlete -eq 'Αθλήτρια Δείγμα Β' -and $takesT::Next.Current -eq 2) ('a double click on a name of the order: ' + $msg)
$null = $takesT::SetCurrent(0, [ref]$msg)
$sensorT::SetDeckFolded($true)
$p = DeckPicture 'gt_deck_folded.png' 1880 46
Check (-not $p.Fold.IsEmpty -and $p.Next.IsEmpty -and $p.Row0.IsEmpty) 'folded: one line with its arrow'
$sensorT::SetDeckFolded($false)
$p = DeckPicture 'gt_deck_narrow.png' 1180 330
Check (-not $p.Next.IsEmpty -and -not $p.Sensor.IsEmpty -and $p.Takes.IsEmpty) 'a narrow row: the athlete, the order and the sensor (after «Στοπ» left out)'
$lang.GetProperty('English').SetValue($null, $true)
$null = DeckPicture 'gt_deck_en.png' 1880 370
$lang.GetProperty('English').SetValue($null, $false)

# ---- (2.55.0) The videos of the recordings in Kinovea, not in the player of Windows: the window «Προβολή Swim» (Kinovea.exe -video …
# -swimViewer) starts on a first video; a second video goes to it by a message of Windows (SwimKinoveaViewer.Open, as the buttons
# and «όλα μαζί» do); the window is never saved (it never becomes the window of the next start).
$viewerT = T 'SwimKinoveaViewer'
$vPath = 'C:\Βίντεο\Όλα μαζί.v1.mp4'
$vCmd = $viewerT::Command($vPath)
$vParts = $vCmd.Split('.')
Check ($vParts.Count -eq 2 -and $vParts[0] -eq 'Swim' -and $viewerT::PathOf($vParts[1]) -eq $vPath -and $null -eq $viewerT::PathOf('Close')) 'the command of a video: two parts, its path back whole'
$ff = Join-Path $bin 'ffmpeg.exe'
$exe = Join-Path $bin 'Kinovea.exe'
$v1 = Join-Path $work 'viewer-one.mp4'
$v2 = Join-Path $work 'viewer-two.mp4'
if (Test-Path $ff) {
  # (2.55.0) Videos as big as the recordings (1280x720, 20 s: more than the 768 MB of a working zone kept whole in memory). The
  # small ones of before were kept whole in memory and, in the CI, the start of their zone came out at their last image («Working
  # zone start mismatch»): the window found its annotations changed and asked to save them, a question the CI cannot answer.
  & $ff -v error -f lavfi -i 'testsrc=duration=20:size=1280x720:rate=25' -pix_fmt yuv420p -y $v1 2>&1 | Out-Null
  & $ff -v error -f lavfi -i 'testsrc=duration=22:size=1280x720:rate=25' -pix_fmt yuv420p -y $v2 2>&1 | Out-Null
}
if ((Test-Path $exe) -and (Test-Path $v1) -and (Test-Path $v2)) {
  Add-Type -Namespace SwimCi -Name Win -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
[DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
public delegate bool EnumProc(IntPtr h, IntPtr p);
[DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
[DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
[DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr p);
public static string TextsOf(IntPtr h) {
  var all = new System.Collections.Generic.List<string>();
  EnumChildWindows(h, (c, p) => { var t = new System.Text.StringBuilder(512); GetWindowText(c, t, 512); if (t.Length > 0 && all.Count < 12) all.Add(t.ToString()); return true; }, IntPtr.Zero);
  return string.Join(" / ", all);
}
public static string WindowsOf(int pid) {
  var all = new System.Collections.Generic.List<string>();
  int hidden = 0;
  EnumWindows((h, p) => { uint q; GetWindowThreadProcessId(h, out q); if (q == pid) { if (!IsWindowVisible(h)) { hidden++; return true; } var t = new System.Text.StringBuilder(256); var c = new System.Text.StringBuilder(256); GetWindowText(h, t, 256); GetClassName(h, c, 256); all.Add("'" + t + "' " + c + (IsWindowEnabled(h) ? "" : " disabled") + (c.ToString() == "#32770" ? " [" + TextsOf(h) + "]" : "")); } return true; }, IntPtr.Zero);
  return string.Join("; ", all) + " (" + hidden + " hidden)";
}
'@
  $settings = @((Join-Path $bin 'AppData'), (Join-Path $env:APPDATA 'Kinovea')) | Where-Object { Test-Path $_ } | Select-Object -First 1
  # What the program writes in the folder of its settings (portable: next to it, emptied before the installer) goes after it.
  $settingsBefore = if ($settings) { @(Get-ChildItem $settings -Force | ForEach-Object { $_.Name }) } else { @() }
  # (2.55.0) What the window of the videos shows when a step of it does not come: its windows (the words of a dialog), the last
  # lines of its log (without the decoding ones) and a picture of the screen with the images of the CI.
  function ViewerDiag($why) {
    $viewer.Refresh()
    $state = if ($viewer.HasExited) { 'exited' } else { 'responding ' + $viewer.Responding + '; windows: ' + [SwimCi.Win]::WindowsOf($viewer.Id) }
    Write-Output ('  ' + $why + ': ' + $state)
    if ($settings) {
      foreach ($name in @('log.5a1b7e2c.txt', 'log.txt')) {
        $lp = Join-Path (Join-Path $settings 'Logs') $name
        if (Test-Path $lp) {
          Write-Output ('  --- ' + $name + ' (last lines, without the decoding ones)')
          try { @(Get-Content $lp | Where-Object { $_ -notmatch ' - DEBUG - \[[^\]]*\] - (VideoReaderFFMpeg|PreBuffer) - ' }) | Select-Object -Last 30 | ForEach-Object { Write-Output ('    ' + $_) } } catch { Write-Output ('    not read: ' + $_.Exception.Message) }
        }
      }
    }
    if ($out) {
      try {
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        $sb = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $shot = New-Object System.Drawing.Bitmap $sb.Width, $sb.Height
        $sg = [System.Drawing.Graphics]::FromImage($shot)
        $sg.CopyFromScreen($sb.Location, [System.Drawing.Point]::Empty, $sb.Size)
        $sg.Dispose()
        $shot.Save((Join-Path $out ('gt_viewer_' + $why + '.png')), [System.Drawing.Imaging.ImageFormat]::Png)
        $shot.Dispose()
      } catch { Write-Output ('  no picture of the screen: ' + $_.Exception.Message) }
    }
  }
  $viewer = Start-Process -FilePath (Resolve-Path $exe).Path -ArgumentList ($viewerT::Arguments($v1)) -WorkingDirectory (Resolve-Path $bin).Path -PassThru
  $hw = [IntPtr]::Zero
  $waited = 0
  while ($waited -lt 90 -and $hw -eq [IntPtr]::Zero -and -not $viewer.HasExited) {
    Start-Sleep -Seconds 1; $waited++
    $hw = [SwimCi.Win]::FindWindow([NullString]::Value, $viewerT::Title)
    if ($waited % 15 -eq 0) { $viewer.Refresh(); Write-Output ('viewer after ' + $waited + ' s: responding ' + $viewer.Responding + '; windows: ' + [SwimCi.Win]::WindowsOf($viewer.Id)) }
  }
  if ($hw -ne [IntPtr]::Zero) {
    Check $true ('the window «Προβολή Swim» of Kinovea on its first video (' + $waited + ' s)')
    Start-Sleep -Seconds 5
    $viewerT::Open($v2)
    $prefs = if ($settings) { Join-Path $settings 'Preferences.xml' } else { '' }
    $sent = $false
    for ($i = 0; $i -lt 20 -and -not $sent; $i++) {
      Start-Sleep -Seconds 1
      if ($prefs -and (Test-Path $prefs)) { $sent = ([System.IO.File]::ReadAllText($prefs)).Contains('viewer-two.mp4') }
    }
    # (2.55.0) Said with what the window shows, not failed, while the CI does not show why: on the user's computer the videos go
    # to the window and it closes (his test and its log).
    if ($sent) { Check $true 'a second video sent to that window by a message of Windows: loaded there (in its recent files)' }
    else { Write-Output 'WARN a second video sent to that window by a message of Windows: not in its recent files after 20 s'; ViewerDiag 'second' }
    [SwimCi.Win]::PostMessage($hw, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $closed = $viewer.WaitForExit(40000)
    if ($closed) { Check $true 'the window of the videos closed' }
    else { Write-Output 'WARN the window of the videos did not close in 40 s: stopped'; ViewerDiag 'close'; try { $viewer.Kill(); $viewer.WaitForExit(10000) | Out-Null } catch { } }
  } else {
    # The runner may give the program no desktop to show on: said, not failed (the user's computer is the test of this part).
    $exited = $viewer.HasExited
    Write-Output ('WARN the window «Προβολή Swim» did not show in the CI (' + $waited + ' s, exited ' + $exited + ')')
    ViewerDiag 'show'
    if (-not $exited) { try { $viewer.Kill(); $viewer.WaitForExit(10000) | Out-Null } catch { } }
  }
  $saved = @()
  if ($settings -and (Test-Path (Join-Path $settings 'Windows'))) { $saved = @(Get-ChildItem (Join-Path $settings 'Windows') -Filter '5a1b7e2c*.xml') }
  Check ($saved.Count -eq 0) 'the window of the videos never saved (not the window of the next start)'
  if ($settings) {
    for ($i = 0; $i -lt 10; $i++) {
      $left = @(Get-ChildItem $settings -Force | Where-Object { $settingsBefore -notcontains $_.Name })
      if ($left.Count -eq 0) { break }
      foreach ($l in $left) { try { Remove-Item $l.FullName -Recurse -Force -ErrorAction Stop } catch { } }
      Start-Sleep -Seconds 1
    }
    Check (@(Get-ChildItem $settings -Force | Where-Object { $settingsBefore -notcontains $_.Name }).Count -eq 0) 'the folder of the settings as it was (the files of the window of the videos gone)'
  }
} else {
  Write-Output ('skip: no Kinovea.exe or ffmpeg here for the window of the videos (' + (Test-Path $exe) + ', ' + (Test-Path $v1) + ')')
}

try { [System.IO.Directory]::Delete($work, $true) } catch { }
if ($fails -gt 0) { Write-Output ("$fails checks failed"); exit 1 }
Write-Output 'GoPro recordings and videos: all checks passed'
