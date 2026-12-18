# ph_ci.ps1: the CI check of the videos of the phone with their heats (2.43.0) on FICTIONAL labels, videos and results (no real heat,
# name or number): the labels of the shortcut «Σειρά» (KSW2 with the title in base64url, KSW1, the time of the label) and their QR
# codes in the images as the phone saves them (a pixel per module, a large code, black on transparent without a quiet zone, a JPEG),
# none in a photo or an image without a code; the start and the length of a video from its QuickTime boxes (the start of the
# recording of the phone, the time of the movie, a 64-bit header, a large mdat before the moov); each video with the label just before
# it (the longest after a label, a Live Photo, a label long before), the heats near a video without a label; the titles and the event
# of a title; the new names; the heat written with the analyses of a video (a new file, one of before kept), the video renamed with its
# analyses and drawings, the labels to their folder; the heat into a race; the official times of the swimmer of a lane of the heat
# from fictional KOE live results (no question), the list of the heat, results not out yet; the window on a fictional folder; the
# English of the new texts. Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
#   powershell -File ph_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls> [-out <folder of the pictures>]
param([string]$sm, [string]$bin, [string]$out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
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
[void][System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Newtonsoft.Json.dll'))
# The native OpenCV library of the program (OpenCvSharpExtern) is found by the program next to it, not by this host.
$native = Get-ChildItem -Path $bin -Recurse -Filter 'OpenCvSharpExtern.dll' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($native) { $env:PATH = $native.DirectoryName + ';' + $bin + ';' + $env:PATH }
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
function T($n) { return $a.GetType('Kinovea.ScreenManager.' + $n, $true) }
$static = [System.Reflection.BindingFlags]'NonPublic,Public,Static'
$all = [System.Reflection.BindingFlags]'Public,NonPublic,Instance,Static'
$inv = [Globalization.CultureInfo]::InvariantCulture
$heats = T 'SwimPhoneHeats'; $tLabel = T 'SwimHeatLabel'; $tVideo = T 'SwimPhoneVideo'; $tHeat = T 'SwimPhoneHeat'
$tUnit = T 'SwimOfficialUnit'; $tResults = T 'SwimOfficialResults'; $tManager = T 'SwimAnalysisManager'; $tRace = T 'SwimRace'
$tFile = T 'SwimVideoFile'
function M($name) { return $heats.GetMethod($name, $static) }
function B64($text) { return [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text)).Replace('+', '-').Replace('/', '_') }
function Offset($h) { return [TimeSpan]::FromHours($h) }
$athens = Offset 2
$U = { param($n) return '0F1E2D3C-4B5A-6978-8796-A5B4C3D2E1F' + $n }

# ---- 1. The labels of the shortcut.
$parse = $tLabel.GetMethod('Parse')
$l = $parse.Invoke($null, [object[]]@('KSW2;9001;' + (& $U 1) + ';2026-12-18;' + (B64 '200 Ελεύθερο Γυναικών · Τελικός Α') + ';2026-12-18T18:46:30+02:00'))
Check ($l -ne $null -and $l.Competition -eq '9001' -and $l.Unit -eq (& $U 1) -and $l.Day -eq '2026-12-18' -and $l.Label -ceq '200 Ελεύθερο Γυναικών · Τελικός Α') ('a label KSW2: its heat and its title from base64url (' + $(if ($l) { $l.Label } else { 'null' }) + ')')
Check ($l -ne $null -and $l.Taken -ne $null -and $l.Taken -eq [DateTimeOffset]::new(2026, 12, 18, 18, 46, 30, $athens)) ('the time of the label with its zone (' + $(if ($l) { $l.Taken } else { '' }) + ')')
$padded = 'KSW2;9001;' + (& $U 2) + ';2026-12-18;' + (B64 '100 Πεταλούδα Ανδρών · Σειρά 2').TrimEnd('=') + ';2026-12-18T17:24:05+0200'
$l2 = $parse.Invoke($null, [object[]]@($padded))
Check ($l2 -ne $null -and $l2.Label -ceq '100 Πεταλούδα Ανδρών · Σειρά 2' -and $l2.Taken -eq [DateTimeOffset]::new(2026, 12, 18, 17, 24, 5, $athens)) 'base64url without its padding, a zone without its colon'
$l3 = $parse.Invoke($null, [object[]]@('KSW1;9001;' + (& $U 4) + ';2026-12-18;50 FREE TEST, HEAT 1;2026-12-18T16:40:00Z'))
Check ($l3 -ne $null -and $l3.Label -eq '50 FREE TEST, HEAT 1' -and $l3.Taken -eq [DateTimeOffset]::new(2026, 12, 18, 16, 40, 0, [TimeSpan]::Zero)) 'a label KSW1 with its title as it is, a time in UTC'
$l4 = $parse.Invoke($null, [object[]]@('KSW2;9001;' + (& $U 1) + ';2026-12-18;' + (B64 '50 Ύπτιο Γυναικών · Σειρά 1')))
Check ($l4 -ne $null -and $l4.Taken -eq $null -and $l4.Label -ceq '50 Ύπτιο Γυναικών · Σειρά 1') 'a label without its time (not made by the shortcut): read, no time'
$bad = @('', 'hello', 'KSW3;9001;U;2026-12-18;x;2026-12-18T18:00:00Z', 'KSW2;ABC;U;2026-12-18;eA;2026-12-18T18:00:00Z',
  'KSW2;9001;U;18/12/2026;eA;2026-12-18T18:00:00Z', 'KSW2;9001;;2026-12-18;eA;2026-12-18T18:00:00Z', 'KSW2;9001;U;2026-12-18;!!;2026-12-18T18:00:00Z',
  'https://example.org/qr')
$read = @($bad | ForEach-Object { $parse.Invoke($null, [object[]]@([string]$_)) } | Where-Object { $_ -ne $null })
Check ($read.Count -eq 0) ('not labels: another text, a code, a meet, a day, a heat or a title that is not one (' + $read.Count + ' read)')

# ---- 2. The QR codes of the images (fictional labels made for the check).
$qr = M 'ReadQr'
$codes = @(
  @('label_small.png', '100 Πεταλούδα Ανδρών · Σειρά 2', 'a code of a pixel per module (49 px)'),
  @('label_big.png', '200 Ελεύθερο Γυναικών · Τελικός Α', 'a large code (588 px)'),
  @('label_alpha.png', '800 Ελεύθερο Γυναικών · Σειρά 2', 'black on transparent, without a quiet zone'),
  @('label_ksw1.jpg', '50 FREE TEST, HEAT 1', 'a JPEG'))
foreach ($c in $codes) {
  $text = $qr.Invoke($null, [object[]]@([string](Join-Path $here $c[0])))
  $lab = $parse.Invoke($null, [object[]]@($text))
  Check ($lab -ne $null -and $lab.Label -ceq $c[1]) ('the label of ' + $c[2] + ': ' + $(if ($lab) { $lab.Label } elseif ($text) { 'text ' + $text.Substring(0, [Math]::Min(20, $text.Length)) } else { 'nothing read' }))
}
$none = @('photo_not_label.jpg', 'square_no_code.png') | ForEach-Object { $qr.Invoke($null, [object[]]@([string](Join-Path $here ([string]$_)))) } | Where-Object { $_ }
Check (@($none).Count -eq 0) 'no code in a photo (not square) or a square image without one'
Check ($qr.Invoke($null, [object[]]@([string](Join-Path $here 'missing.png'))) -eq $null) 'a file that is not there: nothing'

# ---- 3. The start and the length of a video from its boxes.
function U32($v) { $b = [BitConverter]::GetBytes([uint32]$v); [Array]::Reverse($b); return ,$b }
function U64($v) { $b = [BitConverter]::GetBytes([uint64]$v); [Array]::Reverse($b); return ,$b }
function Ascii([string]$s) { return ,[Text.Encoding]::ASCII.GetBytes($s) }
function Concat() { $list = New-Object System.Collections.Generic.List[byte]; foreach ($p in $args) { $list.AddRange([byte[]]$p) }; return ,$list.ToArray() }
function Box([string]$type, [byte[]]$body) { return ,(Concat (U32 (8 + $body.Length)) (Ascii $type) $body) }
function Zeros([int]$n) { return ,(New-Object byte[] $n) }
$epoch = [DateTimeOffset]::new(1904, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
function Since1904([DateTimeOffset]$t) { return [uint64][Math]::Round(($t - $epoch).TotalSeconds) }
function Mvhd0([DateTimeOffset]$t, [int]$scale, [int]$duration) { return ,(Box 'mvhd' (Concat (Zeros 4) (U32 (Since1904 $t)) (U32 (Since1904 $t)) (U32 $scale) (U32 $duration) (Zeros 80))) }
function Mvhd1([DateTimeOffset]$t, [int]$scale, [long]$duration) { return ,(Box 'mvhd' (Concat ([byte[]]@(1, 0, 0, 0)) (U64 (Since1904 $t)) (U64 (Since1904 $t)) (U32 $scale) (U64 $duration) (Zeros 80))) }
function AppleMeta([string]$creation) {
  # The metadata of the phone in the moov (QuickTime: its boxes at once): the keys, then their values (UTF-8).
  $k1 = Ascii 'com.apple.quicktime.make'; $k2 = Ascii 'com.apple.quicktime.creationdate'
  $keys = Box 'keys' (Concat (Zeros 4) (U32 2) (U32 (8 + $k1.Length)) (Ascii 'mdta') $k1 (U32 (8 + $k2.Length)) (Ascii 'mdta') $k2)
  $v1 = Box 'data' (Concat (U32 1) (Zeros 4) (Ascii 'Apple')); $v2 = Box 'data' (Concat (U32 1) (Zeros 4) ([Text.Encoding]::UTF8.GetBytes($creation)))
  $i1 = Concat (U32 (8 + $v1.Length)) (U32 1) $v1; $i2 = Concat (U32 (8 + $v2.Length)) (U32 2) $v2
  $hdlr = Box 'hdlr' (Concat (Zeros 8) (Ascii 'mdta') (Zeros 13))
  return ,(Box 'meta' (Concat $hdlr $keys (Box 'ilst' (Concat $i1 $i2))))
}
function Movie([DateTimeOffset]$start, [double]$seconds, [string]$creation, [switch]$Large, [switch]$V1) {
  $ftyp = Box 'ftyp' (Concat (Ascii 'qt  ') (Zeros 4) (Ascii 'qt  '))
  $media = Zeros 300
  $mdat = $(if ($Large) { Concat (U32 1) (Ascii 'mdat') (U64 (16 + $media.Length)) $media } else { Box 'mdat' $media })
  $scale = 600; $duration = [long][Math]::Round($seconds * $scale)
  $mvhd = $(if ($V1) { Mvhd1 $start $scale $duration } else { Mvhd0 $start $scale $duration })
  $moov = $(if ($creation) { Box 'moov' (Concat $mvhd (AppleMeta $creation)) } else { Box 'moov' $mvhd })
  return ,(Concat $ftyp $mdat $moov)
}
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('swim_ph_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
$readMovie = M 'ReadMovie'
function ReadMov([string]$path) { $p = [object[]]@($path, $null, $null, [double]0); $ok = $readMovie.Invoke($null, $p); return @{ Ok = $ok; Start = $p[1]; From = $p[2]; Seconds = [double]$p[3] } }
try {
  $r = ReadMov (Join-Path $here 'fict_phone.mov')
  Check ($r.Ok -and $r.From -eq 'apple' -and $r.Start -eq [DateTimeOffset]::new(2026, 12, 18, 18, 47, 12, $athens) -and [Math]::Abs($r.Seconds - 6.0) -lt 0.05) ('a video made by ffmpeg with the keys of the phone (MP4 metadata in udta): ' + $r.From + ' ' + $r.Start + ' ' + $r.Seconds.ToString('0.00', $inv) + ' s')

  $f1 = Join-Path $tmp 'quicktime.MOV'
  [IO.File]::WriteAllBytes($f1, (Movie ([DateTimeOffset]::new(2026, 12, 18, 16, 47, 20, [TimeSpan]::Zero)) 161.4 '2026-12-18T18:47:12+0200'))
  $r = ReadMov $f1
  Check ($r.Ok -and $r.From -eq 'apple' -and $r.Start -eq [DateTimeOffset]::new(2026, 12, 18, 18, 47, 12, $athens) -and [Math]::Abs($r.Seconds - 161.4) -lt 0.01) ('the start of the recording from the metadata of the moov (QuickTime), the length from its header: ' + $r.Start + ', ' + $r.Seconds.ToString('0.00', $inv) + ' s')

  $f2 = Join-Path $tmp 'large.MOV'
  [IO.File]::WriteAllBytes($f2, (Movie ([DateTimeOffset]::new(2026, 12, 18, 17, 16, 0, [TimeSpan]::Zero)) 648.0 $null -Large -V1))
  $r = ReadMov $f2
  Check ($r.Ok -and $r.From -eq 'movie' -and $r.Start -eq [DateTimeOffset]::new(2026, 12, 18, 17, 16, 0, [TimeSpan]::Zero) -and [Math]::Abs($r.Seconds - 648.0) -lt 0.01) ('without the keys of the phone: the time of the movie from a 64-bit header after a large mdat: ' + $r.From + ' ' + $r.Start)

  $f3 = Join-Path $tmp 'not_a_video.mov'
  [IO.File]::WriteAllBytes($f3, [Text.Encoding]::ASCII.GetBytes('this is not a QuickTime file at all, only text'))
  $r = ReadMov $f3
  Check (-not $r.Ok -and $r.Start -eq $null) 'a file that is not a video: nothing'

  # ---- 4. Each video with the label just before it.
  function NewLabel([int]$h, [int]$m, [int]$s, [string]$title, [string]$unit) {
    $x = [Activator]::CreateInstance($tLabel); $x.Competition = '9001'; $x.Unit = $unit; $x.Day = '2026-12-18'; $x.Label = $title
    $x.Taken = [DateTimeOffset]::new(2026, 12, 18, $h, $m, $s, $athens); return $x
  }
  function NewVideo([string]$name, [int]$h, [int]$m, [int]$s, [double]$seconds) {
    $x = [Activator]::CreateInstance($tVideo); $x.File = $name; $x.Start = [DateTimeOffset]::new(2026, 12, 18, $h, $m, $s, $athens)
    $x.StartFrom = 'apple'; $x.Seconds = $seconds; $x.TooShort = $seconds -lt 4.5; return $x
  }
  function ListOf($type, $items) { $list = [Activator]::CreateInstance([System.Collections.Generic.List``1].MakeGenericType($type)); foreach ($i in $items) { $list.Add($i) }; return ,$list }
  $L1 = (NewLabel 17 24 5 '100 Πεταλούδα Ανδρών · Σειρά 2' (& $U 2)).psobject.BaseObject
  $L2 = (NewLabel 18 46 30 '200 Ελεύθερο Γυναικών · Τελικός Α' (& $U 1)).psobject.BaseObject
  $L3 = (NewLabel 19 15 10 '800 Ελεύθερο Γυναικών · Σειρά 2' (& $U 3)).psobject.BaseObject
  $L0 = (NewLabel 15 0 0 '50 Ύπτιο Γυναικών · Σειρά 1' (& $U 5)).psobject.BaseObject
  $V1 = (NewVideo 'v1' 17 25 0 72).psobject.BaseObject; $V2 = (NewVideo 'v2' 18 47 12 161).psobject.BaseObject; $V3 = (NewVideo 'v3' 18 58 10 58).psobject.BaseObject; $V4 = (NewVideo 'v4' 19 16 0 648).psobject.BaseObject
  $V5 = (NewVideo 'v5' 18 50 0 3).psobject.BaseObject; $V6 = (NewVideo 'v6' 16 0 0 30).psobject.BaseObject; $V7 = (NewVideo 'v7' 14 30 0 40).psobject.BaseObject
  $labels = ListOf $tLabel @($L3, $L1, $L2, $L0)
  $videos = ListOf $tVideo @($V3, $V1, $V5, $V2, $V4, $V6, $V7)
  [void](M 'Pair').Invoke($null, [object[]]@($labels.psobject.BaseObject, $videos.psobject.BaseObject))
  Check ($V1.Label -eq $L1 -and $V2.Label -eq $L2 -and $V4.Label -eq $L3) 'each video gets the label made just before it'
  Check ($V3.Label -eq $null -and $V3.SharedLabel -eq $L2) 'a second video after the same label: the label goes to the longest (the race), this one is checked'
  Check ($V5.Label -eq $null -and $V5.SharedLabel -eq $null) 'a Live Photo (3 s): no label'
  Check ($V6.Label -eq $L0 -and $V6.LabelOld -and -not $V2.LabelOld) 'a label an hour before its video: taken, to be checked'
  Check ($V7.Label -eq $null -and $V7.SharedLabel -eq $null) 'a video before the first label: none'
  $W1 = (NewVideo 'w1' 18 47 0 12).psobject.BaseObject; $W2 = (NewVideo 'w2' 18 48 0 150).psobject.BaseObject
  [void](M 'Pair').Invoke($null, [object[]]@((ListOf $tLabel @($L2)).psobject.BaseObject, (ListOf $tVideo @($W1, $W2)).psobject.BaseObject))
  Check ($W2.Label -eq $L2 -and $W1.SharedLabel -eq $L2) 'a short video before the race after the same label: the race keeps the label'
  $late = (NewVideo 'late' 18 46 32 150).psobject.BaseObject
  [void](M 'Pair').Invoke($null, [object[]]@((ListOf $tLabel @($L2)).psobject.BaseObject, (ListOf $tVideo @($late)).psobject.BaseObject))
  Check ($late.Label -eq $L2) 'a label two seconds after the start of the video (the rounding of the clock): its label'

  # ---- 5. The heats near a video without a label (the program of the day, its times as the computer's).
  $local = [TimeZoneInfo]::Local.GetUtcOffset([DateTime]::new(2026, 12, 18, 12, 0, 0))
  function NewUnit([string]$code, [int]$distance, [string]$style, [bool]$relay, [string]$gender, [string]$round, [string]$phase, [int]$heat, [int]$h, [int]$m, [string]$category) {
    $x = [Activator]::CreateInstance($tUnit); $x.Source = 'koe'; $x.CompetitionCode = '9001'; $x.UnitCode = $code; $x.Distance = $distance; $x.Style = $style
    $x.Relay = $relay; $x.Gender = $gender; $x.Round = $round; $x.Phase = $phase; $x.Heat = $heat; $x.Category = $category
    $x.Date = [DateTime]::new(2026, 12, 18, $h, $m, 0); return $x
  }
  $back1 = (NewUnit (& $U 6) 50 'bk' $false 'F' 'heats' 'HEATS' 1 18 55 'WOMEN - GENERAL').psobject.BaseObject
  $back2 = (NewUnit (& $U 7) 50 'bk' $false 'F' 'heats' 'HEATS' 2 18 58 'WOMEN - GENERAL').psobject.BaseObject
  $back3 = (NewUnit (& $U 8) 50 'bk' $false 'F' 'heats' 'HEATS' 3 19 1 'WOMEN - GENERAL').psobject.BaseObject
  $free8 = (NewUnit (& $U 9) 800 'fs' $false 'F' 'timed' 'TIMED FINAL' 1 19 2 'WOMEN - GENERAL').psobject.BaseObject
  $other = (NewUnit (& $U 0) 100 'fly' $false 'M' 'heats' 'HEATS' 1 10 0 'MEN - GENERAL').psobject.BaseObject
  $v = [Activator]::CreateInstance($tVideo); $v.File = 'v'; $v.Start = [DateTimeOffset]::new(2026, 12, 18, 18, 58, 10, $local); $v.Seconds = 58
  $near = @((M 'Suggest').Invoke($null, [object[]]@($v, (ListOf $tUnit @($free8, $other, $back3, $back1, $back2)).psobject.BaseObject, 3)))
  Check ($near.Count -eq 3 -and $near[0] -eq $back2 -and $near[1] -eq $back3 -and $near[2] -eq $back1) ('the heats near its time, the nearest first, not an 800 for a video of 58 s: ' + (($near | ForEach-Object { $_.Heat.ToString() + '@' + $_.Date.ToString('HH:mm') }) -join ', '))

  # ---- 6. The titles: as the Apps Script writes them, and the event of a title.
  $final = (NewUnit (& $U 1) 200 'fs' $false 'F' 'final' 'FINAL A' 1 18 48 'WOMEN - GENERAL').psobject.BaseObject
  $relay = (NewUnit (& $U 3) 400 'im' $true 'X' 'timed' 'TIMED FINAL' 3 19 30 'MIXED - JUNIORS').psobject.BaseObject
  $semi = (NewUnit (& $U 4) 100 'fly' $false 'M' 'semi' 'SEMIFINAL 2' 2 10 0 'MEN - GENERAL').psobject.BaseObject
  $titles = @(@($final, '200 Ελεύθερο Γυναικών · Τελικός Α'), @($relay, '4x100 Μικτή Α+Γ · Juniors · Σειρά 3'), @($semi, '100 Πεταλούδα Ανδρών · Ημιτελικός 2'), @($back2, '50 Ύπτιο Γυναικών · Σειρά 2'))
  $wrong = @($titles | Where-Object { (M 'UnitTitle').Invoke($null, [object[]]@($_[0].psobject.BaseObject)) -cne $_[1] } | ForEach-Object { (M 'UnitTitle').Invoke($null, [object[]]@($_[0].psobject.BaseObject)) })
  Check ($wrong.Count -eq 0) ('the titles of the heats as in the list of the shortcut' + $(if ($wrong.Count) { ': ' + ($wrong -join ' | ') } else { '' }))
  $events = @(
    @('200 Ελεύθερο Γυναικών · Τελικός Α', 200, $false, 'fs', 'F', 'final'),
    @('4x100 Μικτή Α+Γ · Juniors · Σειρά 3', 400, $true, 'im', 'X', 'heats'),
    @('100 Πεταλούδα Ανδρών · Ημιτελικός 2', 100, $false, 'fly', 'M', 'semi'),
    @('1500 Ελεύθερο Ανδρών · Σειρά 1', 1500, $false, 'fs', 'M', 'heats'),
    @('50 Πρόσθιο Γυναικών · Προκριματικά', 50, $false, 'br', 'F', 'heats'))
  foreach ($e in $events) {
    $ev = (M 'EventOfTitle').Invoke($null, [object[]]@([string]$e[0]))
    Check ($ev.Distance -eq $e[1] -and $ev.Relay -eq $e[2] -and $ev.Style -eq $e[3] -and $ev.Gender -eq $e[4] -and $ev.Round -eq $e[5]) ('the event of «' + $e[0] + '»: ' + $ev.Distance + ' ' + $ev.Style + ' ' + $ev.Gender + ' ' + $ev.Round)
  }

  # ---- 7. The names.
  $name = (M 'NewName').Invoke($null, [object[]]@('2026-12-18', '200 Ελεύθερο Γυναικών · Τελικός Α', '.MOV'))
  Check ($name -ceq '2026-12-18 · 200 Ελεύθερο Γυναικών · Τελικός Α.mov') ('the new name: ' + $name)
  $safe = (M 'SafeName').Invoke($null, [object[]]@('a/b:c*d?e"f<g>h|i   j. '))
  Check ($safe -eq 'a-b-c-d-e-f-g-h-i j') ('what a file name cannot have: ' + $safe)
  [IO.File]::WriteAllBytes((Join-Path $tmp 'x.mov'), [byte[]]@(1)); [IO.File]::WriteAllBytes((Join-Path $tmp 'x (2).mov.swim.json'), [byte[]]@(1))
  $free = (M 'FreeName').Invoke($null, [object[]]@([string]$tmp, 'x.mov', $null))
  $own = (M 'FreeName').Invoke($null, [object[]]@([string]$tmp, 'x.mov', [string](Join-Path $tmp 'x.mov')))
  Check ($free -eq 'x (3).mov' -and $own -eq 'x.mov') ('a name taken (a video, the analyses of another): ' + $free + '; the video''s own name: ' + $own)

  # ---- 8. The heat with the analyses of a video; the video renamed with them; the labels to their folder.
  $heat = $heats.GetMethod('HeatOf', [Type[]]@($tLabel, $tVideo)).Invoke($null, [object[]]@($L2.psobject.BaseObject, $V2.psobject.BaseObject))
  Check ($heat.Competition -eq '9001' -and $heat.Unit -eq (& $U 1) -and $heat.Distance -eq 200 -and $heat.Style -eq 'fs' -and $heat.Gender -eq 'F' -and $heat.Round -eq 'final' -and $heat.Source -eq 'label' -and $heat.LabelTime -eq '2026-12-18T18:46:30+02:00' -and $heat.Recorded -eq '2026-12-18T18:47:12+02:00') ('the heat of a label, its event from its title: ' + $heat.Distance + ' ' + $heat.Style + ' ' + $heat.Round + ' · ' + $heat.LabelTime)
  Check ($heat.Link -eq ('https://live.koe.org.gr/#/swimming-result/1/9001/' + (& $U 1))) ('its link: the heat in the live results (' + $heat.Link + ')')
  $vid = Join-Path $tmp 'IMG_0102.MOV'
  Copy-Item (Join-Path $here 'fict_phone.mov') $vid
  [void](M 'WriteHeat').Invoke($null, [object[]]@([string]$vid, $heat))
  $json = [IO.File]::ReadAllText($vid + '.swim.json', [Text.Encoding]::UTF8)
  $file = [Newtonsoft.Json.JsonConvert]::DeserializeObject($json, $tFile)
  Check ($file -ne $null -and $file.Heat -ne $null -and $file.Heat.Label -ceq '200 Ελεύθερο Γυναικών · Τελικός Α' -and $file.Races.Count -eq 0 -and $file.VideoPath -eq $vid) 'a new file of analyses with the heat and no analysis yet (read as the program reads it)'
  $kept = Join-Path $tmp 'IMG_0104.MOV'
  Copy-Item (Join-Path $here 'fict_phone.mov') $kept
  [IO.File]::WriteAllText($kept + '.swim.json', '{ "Version": 2, "VideoPath": "x", "ActiveRaceId": "r1", "Races": [ { "Id": "r1", "Athlete": "Δοκιμή" } ], "Calibrations": [], "Later": 5 }', [Text.Encoding]::UTF8)
  [void](M 'WriteHeat').Invoke($null, [object[]]@([string]$kept, $heat))
  $o = [Newtonsoft.Json.Linq.JObject]::Parse([IO.File]::ReadAllText($kept + '.swim.json', [Text.Encoding]::UTF8))
  Check ([string]$o['Races'][0]['Athlete'] -ceq 'Δοκιμή' -and [int]$o['Later'] -eq 5 -and [string]$o['Heat']['Unit'] -eq (& $U 1)) 'an analysis of before kept as it is (a field of a later version too), the heat added'
  $back = (M 'ExistingHeat').Invoke($null, [object[]]@([string]$kept))
  Check ($back -ne $null -and $back.Label -ceq $heat.Label -and $back.Distance -eq 200) 'the heat of a video read back (an import of before)'
  [IO.File]::WriteAllText((Join-Path $tmp 'IMG_0102.kva'), '<KinoveaVideoAnalysis/>')
  $target = Join-Path $tmp $name
  $now = (M 'Rename').Invoke($null, [object[]]@([string]$vid, [string]$target))
  Check ($now -eq $target -and (Test-Path -LiteralPath $target) -and (Test-Path -LiteralPath ($target + '.swim.json')) -and (Test-Path -LiteralPath (Join-Path $tmp ([IO.Path]::GetFileNameWithoutExtension($name) + '.kva'))) -and -not (Test-Path -LiteralPath $vid)) 'the video renamed with its analyses and its drawings'
  $img = Join-Path $tmp 'IMG_0100.PNG'
  Copy-Item (Join-Path $here 'label_big.png') $img
  $moved = (M 'MoveLabel').Invoke($null, [object[]]@([string]$img))
  Copy-Item (Join-Path $here 'label_big.png') $img
  $moved2 = (M 'MoveLabel').Invoke($null, [object[]]@([string]$img))
  Check ($moved -eq (Join-Path (Join-Path $tmp 'ετικέτες') 'IMG_0100.PNG') -and $moved2 -eq (Join-Path (Join-Path $tmp 'ετικέτες') 'IMG_0100 (2).PNG')) ('the labels to their folder, a name taken: (2) (' + [IO.Path]::GetFileName($moved2) + ')')
  Check ((M 'MoveLabel').Invoke($null, [object[]]@([string]$moved)) -eq $moved) 'a label in its folder stays'

  # ---- 9. The heat into a race: the event of a race without marks, the link; a race with marks keeps its event.
  $into = $tManager.GetMethod('HeatIntoRace', $static)
  $heat.CompetitionName = 'ΦΑΝΤΑΣΤΙΚΟ ΠΡΩΤΑΘΛΗΜΑ'; $heat.City = 'Θεσσαλονίκη'
  $race = [Activator]::CreateInstance($tRace)
  $race.Date = '30.11.2026'; $race.Round = ''; $race.AthleteGender = ''; $race.Competition = ''; $race.Location = ''
  [void]$into.Invoke($null, [object[]]@($race, $heat))
  $cps = ($race.Checkpoints | ForEach-Object { $_ }) -join ','
  Check ($race.Distance -eq 200 -and $race.Style -eq 'fs' -and -not $race.Relay -and $race.Round -eq 'Τελικός' -and $race.AthleteGender -eq 'Γυναικών' -and $race.Date -eq '18.12.2026' -and $race.Competition -eq 'ΦΑΝΤΑΣΤΙΚΟ ΠΡΩΤΑΘΛΗΜΑ' -and $race.Location -eq 'Θεσσαλονίκη') ('a new race takes the event of the heat: ' + $race.Distance + ' ' + $race.Style + ' · ' + $race.Round + ' · ' + $race.AthleteGender + ' · ' + $race.Date)
  Check ($cps -eq '15,25,35,45,50,65,75,85,95,100,115,125,135,145,150,165,175,185,195,200' -and $race.ResultsLink -eq $heat.Link) ('its checkpoints of the 200 and the link of the heat (' + $cps + ')')
  $marked = [Activator]::CreateInstance($tRace)
  $mark = [Activator]::CreateInstance((T 'SwimMark')); $marked.Marks.Add($mark)
  [void]$into.Invoke($null, [object[]]@($marked, $heat))
  Check ($marked.Distance -eq 100 -and $marked.ResultsLink -eq $heat.Link) 'a race with marks keeps its event (the link only)'
  $mine = [Activator]::CreateInstance($tRace); $mine.ResultsLink = 'https://example.org/results'
  [void]$into.Invoke($null, [object[]]@($mine, $heat))
  $without = [Activator]::CreateInstance($tRace)
  $heat2 = $heat.Copy(); $heat2.Official = $false
  [void]$into.Invoke($null, [object[]]@($without, $heat2))
  Check ($mine.ResultsLink -eq 'https://example.org/results' -and [string]::IsNullOrEmpty($without.ResultsLink) -and $without.Distance -eq 200) 'a link of the analyst stays; without the official times of the heat, its event only'

  # ---- 10. The official times of the swimmer of a lane of the heat: fictional answers of the KOE live results.
  $offset = $athens - $local
  $fmt = { param($h, $m) return [DateTime]::new(2026, 12, 18, $h, $m, 0).Subtract($offset).ToString('yyyy-MM-ddTHH:mm:ss', $inv) }
  $names = @('ΑΘΛΗΤΡΙΑ Α', 'ΑΘΛΗΤΡΙΑ Β', 'ΑΘΛΗΤΡΙΑ Γ', 'ΑΘΛΗΤΡΙΑ Δ', 'ΑΘΛΗΤΡΙΑ Ε', 'ΑΘΛΗΤΡΙΑ Ζ', 'ΑΘΛΗΤΡΙΑ Η', 'ΑΘΛΗΤΡΙΑ Θ')
  $finals = @('2:09.84', '2:07.15', '2:05.62', '2:04.11', '2:04.97', '2:06.30', '2:08.02', '2:10.45')
  $entries = for ($i = 0; $i -lt 8; $i++) {
    $splits = $(if ($i -eq 3) { '{ "Code": "RT", "Value": "0.68" }, { "Code": "INTERMEDIATE", "Pos": "50.00", "Value": "29.84" }, { "Code": "INTERMEDIATE", "Pos": "100.00", "Value": "1:01.52" }, { "Code": "INTERMEDIATE", "Pos": "150.00", "Value": "1:33.40" }' } else { '{ "Code": "INTERMEDIATE", "Pos": "50.00", "Value": "30.' + $i + '0" }, { "Code": "INTERMEDIATE", "Pos": "100.00", "Value": "1:02.' + $i + '0" }, { "Code": "INTERMEDIATE", "Pos": "150.00", "Value": "1:34.' + $i + '0" }' })
    '{ "StartOrder": ' + ($i + 1) + ', "CompetitorCode": ' + (990300 + $i) + ', "OrganisationCode": "ΟΜΙΛΟΣ ' + ($i + 1) + '", "IRM_ENG": "", "Result": "' + $finals[$i] + '", "NationCode": "GRE", "Composition": { "Athlete": [ { "Description": [ { "FamilyName": "' + $names[$i] + '", "GivenName": "Δείγμα", "FamilyName_ENG": "SAMPLE", "GivenName_ENG": "Test", "GenderCode_ENG": "W", "BirthDate": "2008-01-01T00:00:00", "NationCode": "GRE", "IFId": "" } ] } ] }, "ExtendedResults": { "ExtendedResult": [ ' + $splits + ' ] } }'
  }
  $resultsOut = '{ "Results": [ { "Results": { "Results": [ ' + ($entries -join ', ') + ' ] } } ] }'
  $schedule = '{ "Schedules": [ { "Schedules": { "Schedule": [ ' +
    '{ "UnitCode": "' + (& $U 1) + '", "Event_Description_ENG": "200m FREESTYLE", "GenderCode_ENG": "W", "Category_Description_ENG": "WOMEN - GENERAL", "PhaseType_ENG": "FINAL", "PhaseDescription_ENG": "FINAL A", "UnitNum": 1, "StartDate": "' + (& $fmt 18 48) + '" }, ' +
    '{ "UnitCode": "' + (& $U 2) + '", "Event_Description_ENG": "100m BUTTERFLY", "GenderCode_ENG": "M", "Category_Description_ENG": "MEN - GENERAL", "PhaseType_ENG": "HEATS", "PhaseDescription_ENG": "HEATS", "UnitNum": 2, "StartDate": "' + (& $fmt 17 25) + '" }, ' +
    '{ "UnitCode": "' + (& $U 3) + '", "Event_Description_ENG": "800m FREESTYLE", "GenderCode_ENG": "W", "Category_Description_ENG": "WOMEN - GENERAL", "PhaseType_ENG": "TIMED FINAL", "PhaseDescription_ENG": "TIMED FINAL", "UnitNum": 2, "StartDate": "' + (& $fmt 19 16) + '" }, ' +
    '{ "UnitCode": "' + (& $U 6) + '", "Event_Description_ENG": "50m BACKSTROKE", "GenderCode_ENG": "W", "Category_Description_ENG": "WOMEN - GENERAL", "PhaseType_ENG": "HEATS", "PhaseDescription_ENG": "HEATS", "UnitNum": 1, "StartDate": "' + (& $fmt 18 55) + '" }, ' +
    '{ "UnitCode": "' + (& $U 7) + '", "Event_Description_ENG": "50m BACKSTROKE", "GenderCode_ENG": "W", "Category_Description_ENG": "WOMEN - GENERAL", "PhaseType_ENG": "HEATS", "PhaseDescription_ENG": "HEATS", "UnitNum": 2, "StartDate": "' + (& $fmt 18 58) + '" }, ' +
    '{ "UnitCode": "' + (& $U 8) + '", "Event_Description_ENG": "50m BACKSTROKE", "GenderCode_ENG": "W", "Category_Description_ENG": "WOMEN - GENERAL", "PhaseType_ENG": "HEATS", "PhaseDescription_ENG": "HEATS", "UnitNum": 3, "StartDate": "' + (& $fmt 19 1) + '" } ] } } ] }'
  $orgs = '{ "Organizations": [ { "SportCode": 1, "CompetitionCode": 9001, "OrganizationID": "x", "Description": "ΦΑΝΤΑΣΤΙΚΟ ΠΡΩΤΑΘΛΗΜΑ", "Description_ENG": "FICTIONAL CHAMPIONSHIP", "Place": "ΠΟΣΕΙΔΩΝΙΟ-1- (ΘΕΣΣΑΛΟΝΙΚΗ)", "Place_Short": "ΘΕΣΣΑΛΟΝΙΚ", "DateOfStart": "2026-12-18T00:00:00", "DateOfEnd": "2026-12-20T00:00:00", "RacingSeason": 2027 } ] }'
  Add-Type -ReferencedAssemblies @([System.IO.Path]::Combine($bin, 'Newtonsoft.Json.dll')) -TypeDefinition @'
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
public static class FakeKoeLive
{
    public static readonly List<KeyValuePair<string, string>> Answers = new List<KeyValuePair<string, string>>();
    public static readonly List<string> Asked = new List<string>();
    public static JObject Fetch(string url)
    {
        lock (Asked) { Asked.Add(url); }
        foreach (KeyValuePair<string, string> kv in Answers)
            if (url.Contains(kv.Key))
                return kv.Value == null ? null : JObject.Parse(kv.Value);
        return null;
    }
}
'@
  $fetchField = $tResults.GetField('Fetch', $static)
  $realFetch = $fetchField.GetValue($null)
  function Answer([string]$key, [string]$json) { [FakeKoeLive]::Answers.Add((New-Object 'System.Collections.Generic.KeyValuePair[string,string]' $key, $json)) }
  Answer ('UnitCode=' + (& $U 1)) $resultsOut
  Answer ('UnitCode=' + (& $U 2)) '{ "Results": [] }'
  Answer ('UnitCode=') $resultsOut
  Answer '/api/Schedules' $schedule
  Answer 'RacingSeason=2027' $orgs
  Answer 'RacingSeason=' '{ "Organizations": [] }'
  $fetchField.SetValue($null, [Delegate]::CreateDelegate($fetchField.FieldType, [FakeKoeLive].GetMethod('Fetch')))
  try {
    $tQuery = $a.GetType('Kinovea.ScreenManager.SwimAnalysisManager+OfficialQuery', $true)
    $find = $tManager.GetMethod('FindOfficial', $static)
    function Query([string]$unit, [int]$lane, [bool]$isHeat) {
      $q = [Activator]::CreateInstance($tQuery, $true)
      $tQuery.GetField('Link').SetValue($q, 'https://live.koe.org.gr/#/swimming-result/1/9001/' + $unit)
      # A race of another event: the heat decides.
      $tQuery.GetField('Distance').SetValue($q, 1500); $tQuery.GetField('Style').SetValue($q, 'fly')
      $tQuery.GetField('Lane').SetValue($q, $lane)
      $tQuery.GetField('Heat').SetValue($q, $isHeat)
      if ($isHeat) { $tQuery.GetField('HeatCompetition').SetValue($q, 9001); $tQuery.GetField('HeatUnit').SetValue($q, $unit) }
      return $q
    }
    function Field($o, $n) { return $o.GetType().GetField($n).GetValue($o) }
    $found = $find.Invoke($null, [object[]]@((Query (& $U 1) 4 $true).psobject.BaseObject))
    $entry = Field $found 'Entry'; $unitFound = Field $found 'LinkUnit'
    $times = $(if ($entry) { @($entry.OfficialTimes()) } else { @() })
    Check ($entry -ne $null -and $entry.Lane -eq 4 -and $entry.FamilyName -eq 'ΑΘΛΗΤΡΙΑ Δ' -and (Field $found 'Choices').Count -eq 0) ('the swimmer of lane 4 of the heat, without a question (' + $(if ($entry) { $entry.FamilyName } else { Field $found 'Error' }) + ')')
    Check ($times.Count -eq 4 -and [Math]::Abs($times[0] - 29.84) -lt 0.001 -and [Math]::Abs($times[3] - 124.11) -lt 0.001 -and [Math]::Abs($entry.Reaction - 0.68) -lt 0.001) ('her official times and reaction: ' + (($times | ForEach-Object { $_.ToString('0.00', $inv) }) -join ' ') + ' · RT ' + $(if ($entry) { $entry.Reaction } else { '' }))
    Check ($unitFound -ne $null -and $unitFound.UnitCode -eq (& $U 1) -and $unitFound.Distance -eq 200 -and (Field $found 'How') -eq 'με τη σειρά του κινητού και τον διάδρομο') ('the heat of the label decides, whatever the race''s event: ' + $(if ($unitFound) { $unitFound.Event } else { 'none' }))
    $comp = Field $found 'Competition'
    Check ($comp -ne $null -and $comp.Name -eq 'ΦΑΝΤΑΣΤΙΚΟ ΠΡΩΤΑΘΛΗΜΑ' -and $comp.City -eq 'Θεσσαλονίκη') 'the competition of the heat and its city'
    $list = $find.Invoke($null, [object[]]@((Query (& $U 1) 0 $true).psobject.BaseObject))
    $choices = @(Field $list 'Choices')
    Check ($choices.Count -eq 8 -and $choices[0].Value.Lane -eq 4 -and $choices[7].Value.Lane -eq 8) ('without a lane: the eight swimmers of the heat to choose from, the fastest first (' + $choices.Count + ')')
    $notOut = $find.Invoke($null, [object[]]@((Query (& $U 2) 3 $true).psobject.BaseObject))
    Check ((Field $notOut 'Entry') -eq $null -and (Field $notOut 'Error') -like 'τα αποτελέσματα της σειράς δεν βγήκαν ακόμα*') ('results not out yet: said (' + (Field $notOut 'Error') + ')')
    $plain = $find.Invoke($null, [object[]]@((Query (& $U 1) 4 $false).psobject.BaseObject))
    Check ((Field $plain 'Entry') -eq $null -and @(Field $plain 'Choices').Count -eq 1) 'the same link without the heat of a label: asked as before (the lane alone, no time read)'
  } finally {
    $fetchField.SetValue($null, $realFetch)
  }

  # ---- 10c. (2.57.2) A competition not seeded in the program of the live results (its rounds one unit 99, "To be seeded") whose
  # timing published its results as files (…/#/swimming-result-json/1/<organization>/…): the heats of the round from the files, the
  # swimmer of the lane by the time of the video (else the swimmers of the lane in its heats to choose from), a final in heats, a
  # page of the files pasted (a round, the competition), the link of the competition kept for its next races. All fictional. The
  # answers of 10 come back after it (11 reads them).
  $saved10 = @([FakeKoeLive]::Answers.ToArray())
  [FakeKoeLive]::Answers.Clear()
  $org = '11111111-2222-3333-4444-555555555555'
  $P1 = '0F0F0F0F-0000-4000-8000-000000000101'
  $P2 = '0F0F0F0F-0000-4000-8000-000000000102'
  function MpTime([double]$s) {
    if ($s -ge 60) { $mm = [Math]::Floor($s / 60); return ([int]$mm).ToString($inv) + "'" + ($s - 60 * $mm).ToString('00.00', $inv) }
    return $s.ToString('0.00', $inv)
  }
  function FinTime([int]$h, [int]$l, [int]$dist) {
    if ($dist -eq 200) { return 120.0 + (3 - $h) * 3.0 + [Math]::Abs($l - 4.5) * 0.8 }
    return 930.0 + (2 - $h) * 20.0 + [Math]::Abs($l - 4.5) * 3.0
  }
  function MpRows([int]$heats, [int]$dist) {
    $rows = @()
    for ($h = 1; $h -le $heats; $h++) {
      for ($l = 1; $l -le 8; $l++) {
        $fin = FinTime $h $l $dist
        $f = @((0.60 + $l * 0.01).ToString('0.00', $inv))
        if ($dist -eq 200) { $f += @((MpTime ($fin * 0.235)), (MpTime ($fin * 0.49)), (MpTime ($fin * 0.745))) }
        $f += @((MpTime $fin))
        while ($f.Count -lt 9) { $f += @('') }
        $fields = ($f | ForEach-Object { '{ "V": "' + $_ + '" }' }) -join ', '
        $rows += '{ "b": "' + $h + '", "PlaLane": "' + $l + '", "PlaCod": "' + (880000 + $h * 10 + $l) + '", "PlaSurname": "ΑΘΛΗΤΗΣ ' + $h + '-' + $l + '", "PlaName": "Δείγμα", "PlaNat": "GRE", "PlaBirth": "2005", "TeamDescrIta": "ΟΜΙΛΟΣ ' + $l + '", "MemPrest": "' + (MpTime $fin) + '", "MemFields": [ ' + $fields + ' ] }'
      }
    }
    return ($rows -join ', ')
  }
  $clas200 = '{ "ExtraDetails": { "Eng": [ { "Field": "R.T." }, { "Field": "50m" }, { "Field": "100m" }, { "Field": "150m" }, { "Field": "FINISH" } ] }, "data": [ ' + (MpRows 3 200) + ' ] }'
  $clas1500 = '{ "ExtraDetails": { "Eng": [ { "Field": "R.T." }, { "Field": "FINISH" } ] }, "data": [ ' + (MpRows 2 1500) + ' ] }'
  $contatori = '{ "contatori": [ { "c0": "", "c3": "001", "cod": "CAT", "nomefile": "categorie.JSON" }, { "c0": "ASM", "c1": "003", "c2": "001", "c3": "001", "cod": "CGR1", "nomefile": "NUASM003CLAS01 001.JSON" }, { "c0": "ASM", "c1": "007", "c2": "007", "c3": "001", "cod": "CGR1", "nomefile": "NUASM007CLAS07 001.JSON" } ] }'
  $byEvent = '{ "e": [ { "c0": "ASM", "c1": "003", "c2": "001", "c3": "001", "d_en": "200m FREESTYLE", "d1_en": "HEATS", "d3_en": "MEN - GENERAL", "gi": "18/12/2026" }, { "c0": "ASM", "c1": "003", "c2": "005", "c3": "001", "d_en": "200m FREESTYLE", "d1_en": "FINAL", "d3_en": "MEN - GENERAL", "gi": "18/12/2026" }, { "c0": "ASM", "c1": "007", "c2": "007", "c3": "001", "d_en": "1500m FREESTYLE", "d1_en": "HEATS", "d3_en": "MEN - GENERAL", "gi": "18/12/2026" } ] }'
  $sched2 = '{ "Schedules": [ { "Schedules": { "Schedule": [ ' +
    '{ "UnitCode": "' + $P1 + '", "Event_Description_ENG": "200m FREESTYLE", "GenderCode_ENG": "M", "Category_Description_ENG": "MEN - GENERAL", "PhaseType_ENG": "PRE", "PhaseDescription_ENG": "QUALIFIERS", "UnitNum": 99, "ScheduleStatus": "To be seeded", "StartDate": "2026-12-18T00:00:00" }, ' +
    '{ "UnitCode": "' + $P2 + '", "Event_Description_ENG": "1500m FREESTYLE", "GenderCode_ENG": "M", "Category_Description_ENG": "MEN - GENERAL", "PhaseType_ENG": "TIM", "PhaseDescription_ENG": "FINAL SERIES", "UnitNum": 99, "ScheduleStatus": "To be seeded", "StartDate": "2026-12-18T00:00:00" } ] } } ] }'
  $orgs2 = '{ "Organizations": [ { "SportCode": 1, "CompetitionCode": 9002, "OrganizationID": "' + $org + '", "Description": "ΦΑΝΤΑΣΤΙΚΟ ΧΕΙΜΕΡΙΝΟ", "Description_ENG": "FICTIONAL WINTER", "Place": "ΠΟΣΕΙΔΩΝΙΟ-1- (ΘΕΣΣΑΛΟΝΙΚΗ)", "Place_Short": "ΘΕΣΣΑΛΟΝΙΚ", "DateOfStart": "2026-12-18T00:00:00", "DateOfEnd": "2026-12-20T00:00:00", "RacingSeason": 2027 } ] }'
  Answer 'NUASM003CLAS01%20001.JSON' $clas200
  Answer 'NUASM007CLAS07%20001.JSON' $clas1500
  Answer ('/assets/export/' + $org + '/Contatori.json') $contatori
  Answer ('/assets/export/' + $org + '/ScheduleByEvent_ASM.JSON') $byEvent
  Answer ('UnitCode=' + $P1) ('{ "Results": [ { "UnitCode": "' + $P1 + '" } ] }')
  Answer ('UnitCode=' + $P2) ('{ "Results": [ { "UnitCode": "' + $P2 + '" } ] }')
  Answer '/api/Schedules' $sched2
  Answer 'RacingSeason=2027' $orgs2
  Answer 'RacingSeason=' '{ "Organizations": [] }'
  $fetchField.SetValue($null, [Delegate]::CreateDelegate($fetchField.FieldType, [FakeKoeLive].GetMethod('Fetch')))
  try {
    $tQuery = $a.GetType('Kinovea.ScreenManager.SwimAnalysisManager+OfficialQuery', $true)
    $find = $tManager.GetMethod('FindOfficial', $static)
    function Field($o, $n) { return $o.GetType().GetField($n).GetValue($o) }
    function QueryFiles([string]$link, [string]$unit, [int]$dist, [int]$lane, $final) {
      $q = [Activator]::CreateInstance($tQuery, $true)
      $tQuery.GetField('Link').SetValue($q, $link)
      $tQuery.GetField('Distance').SetValue($q, $dist); $tQuery.GetField('Style').SetValue($q, 'fs'); $tQuery.GetField('Gender').SetValue($q, 'M')
      $tQuery.GetField('Date').SetValue($q, [DateTime]::new(2026, 12, 18))
      $tQuery.GetField('Lane').SetValue($q, $lane)
      if ($final -ne $null) { $tQuery.GetField('Final').SetValue($q, [double]$final) }
      if ($unit.Length -gt 0) { $tQuery.GetField('Heat').SetValue($q, $true); $tQuery.GetField('HeatCompetition').SetValue($q, 9002); $tQuery.GetField('HeatUnit').SetValue($q, $unit) }
      return $q
    }
    $heatLink = 'https://live.koe.org.gr/#/swimming-result/1/9002/'
    # The heat of a label of the phone (the round not seeded: unit 99), lane 4, the time of the video of the swimmer of heat 2.
    $f1 = $find.Invoke($null, [object[]]@((QueryFiles ($heatLink + $P1) $P1 200 4 (FinTime 2 4 200)).psobject.BaseObject))
    $e1 = Field $f1 'Entry'
    $t1 = $(if ($e1) { @($e1.OfficialTimes()) } else { @() })
    Check ($e1 -ne $null -and $e1.Heat -eq 2 -and $e1.Lane -eq 4 -and $e1.FamilyName -eq 'ΑΘΛΗΤΗΣ 2-4' -and (Field $f1 'How') -eq 'με τον διάδρομο και τον χρόνο που διαβάστηκε') ('files of the timing: the swimmer of lane 4 by the time of the video, heat 2 of 3 (' + $(if ($e1) { 'heat ' + $e1.Heat + ' · ' + $e1.FamilyName } else { Field $f1 'Error' }) + ')')
    Check ($t1.Count -eq 4 -and [Math]::Abs($t1[3] - (FinTime 2 4 200)) -lt 0.006 -and [Math]::Abs($t1[0] - (FinTime 2 4 200) * 0.235) -lt 0.006 -and $e1 -ne $null -and [Math]::Abs($e1.Reaction - 0.64) -lt 0.001) ('files of the timing: the splits 50/100/150 (1''57.14 as they write the minutes), the final time and the reaction: ' + (($t1 | ForEach-Object { $_.ToString('0.00', $inv) }) -join ' '))
    # Without the time of the video: the swimmers of lane 4 in the three heats, each with his heat.
    $f2 = $find.Invoke($null, [object[]]@((QueryFiles ($heatLink + $P1) $P1 200 4 $null).psobject.BaseObject))
    $c2 = @(Field $f2 'Choices')
    $heats2 = ($c2 | ForEach-Object { $_.Value.Heat }) -join ','
    Check ((Field $f2 'Entry') -eq $null -and $c2.Count -eq 3 -and $heats2 -eq '1,2,3' -and @($c2 | Where-Object { $_.Value.Lane -ne 4 }).Count -eq 0) ('files of the timing: without the time of the video, the swimmers of lane 4 of heats ' + $heats2 + ' to choose from')
    # A final in heats (1500, "FINAL SERIES" in the program, "HEATS" in the files): its final time only.
    $f3 = $find.Invoke($null, [object[]]@((QueryFiles ($heatLink + $P2) $P2 1500 3 (FinTime 2 3 1500)).psobject.BaseObject))
    $e3 = Field $f3 'Entry'
    $t3 = $(if ($e3) { @($e3.OfficialTimes()) } else { @() })
    Check ($e3 -ne $null -and $e3.Heat -eq 2 -and $e3.Lane -eq 3 -and $t3.Count -eq 1 -and [Math]::Abs($t3[0] - (FinTime 2 3 1500)) -lt 0.006) ('files of the timing: a final in heats (1500), heat 2 lane 3, its final time ' + $(if ($t3.Count) { $t3[-1].ToString('0.00', $inv) } else { Field $f3 'Error' }))
    # A page of the files pasted: its round (whatever the race's event), the competition of the organization and its city.
    $page = 'https://live.koe.org.gr/#/swimming-result-json/1/' + $org + '/ASM/003/001/001/1_2_3'
    $f4 = $find.Invoke($null, [object[]]@((QueryFiles $page '' 200 5 (FinTime 1 5 200)).psobject.BaseObject))
    $e4 = Field $f4 'Entry'; $u4 = Field $f4 'LinkUnit'; $c4 = Field $f4 'Competition'
    Check ($e4 -ne $null -and $e4.Heat -eq 1 -and $e4.Lane -eq 5 -and $u4 -ne $null -and $u4.UnitCode -eq 'NUASM003CLAS01 001.JSON' -and $u4.Distance -eq 200) ('a page of the files pasted: its round, heat 1 lane 5 (' + $(if ($e4) { $e4.FamilyName } else { Field $f4 'Error' }) + ')')
    Check ($c4 -ne $null -and $c4.Name -eq 'ΦΑΝΤΑΣΤΙΚΟ ΧΕΙΜΕΡΙΝΟ' -and $c4.City -eq 'Θεσσαλονίκη' -and (Field $f4 'CompetitionOfLink')) 'a page of the files pasted: the competition of its organization and its city'
    # The page of the competition only (the link kept for its next races): the round of the race's event.
    $whole = 'https://live.koe.org.gr/#/swimming-result-json/1/' + $org
    $f5 = $find.Invoke($null, [object[]]@((QueryFiles $whole '' 200 6 (FinTime 3 6 200)).psobject.BaseObject))
    $e5 = Field $f5 'Entry'
    Check ($e5 -ne $null -and $e5.Heat -eq 3 -and $e5.Lane -eq 6) ('the files of the competition: the round of the race''s event, heat 3 lane 6 (' + $(if ($e5) { $e5.FamilyName } else { Field $f5 'Error' }) + ')')
    $keptLink = $tManager.GetMethod('CompetitionLink', $static).Invoke($null, [object[]]@($page))
    Check ($keptLink -eq $whole) ('the link kept for the next races: the files of the competition (' + $keptLink + ')')
    Check ([bool]$tManager.GetMethod('IsResultsLink', $static).Invoke($null, [object[]]@($page))) 'a page of the files: searched as soon as it is pasted'
    $none = $find.Invoke($null, [object[]]@((QueryFiles 'https://live.koe.org.gr/#/swimming-result-json/1/99999999-2222-3333-4444-555555555555/ASM/003/001/001' '' 200 5 $null).psobject.BaseObject))
    Check ((Field $none 'Entry') -eq $null -and (Field $none 'Error') -like 'τα αποτελέσματα της σελίδας*') ('files not read: said (' + (Field $none 'Error') + ')')
  } finally {
    $fetchField.SetValue($null, $realFetch)
    [FakeKoeLive]::Answers.Clear()
    foreach ($kv in $saved10) { [FakeKoeLive]::Answers.Add($kv) }
  }
  $map2 = $a.GetType('Kinovea.ScreenManager.SwimLangEnglish', $true).GetField('Map', $static).GetValue($null)
  $missing2 = @(@('τα αποτελέσματα της σελίδας (αρχεία της χρονομέτρησης στα live της ΚΟΕ) δεν διαβάστηκαν: έλεγξε τη σύνδεση στο διαδίκτυο ή αν βγήκαν', 'ΚΟΕ live') | Where-Object { -not $map2.ContainsKey($_) })
  Check ($missing2.Count -eq 0) ('the English of the files of the timing (' + $missing2.Count + ' missing)')

  # ---- 10b. The folder of the phone copied as it is (DCIM\202612__): its videos and labels a level down; a folder with videos: not deeper.
  $dcim = Join-Path $tmp 'DCIM'
  $month = Join-Path $dcim '202612__'
  New-Item -ItemType Directory -Path (Join-Path $month 'ετικέτες') | Out-Null
  Copy-Item (Join-Path $here 'label_big.png') (Join-Path $month 'IMG_0300.PNG')
  Copy-Item (Join-Path $here 'label_small.png') (Join-Path (Join-Path $month 'ετικέτες') 'IMG_0299.PNG')
  Copy-Item (Join-Path $here 'fict_phone.mov') (Join-Path $month 'IMG_0301.MOV')
  $filesOf = (T 'FormSwimPhoneImport').GetMethod('Files', $static)
  $found = @($filesOf.Invoke($null, [object[]]@([string]$dcim)) | ForEach-Object { [IO.Path]::GetFileName([string]$_) })
  Check ($found.Count -eq 3 -and $found -contains 'IMG_0300.PNG' -and $found -contains 'IMG_0299.PNG' -and $found -contains 'IMG_0301.MOV') ('a folder without videos: its folders a level down (' + ($found -join ', ') + ')')
  Copy-Item (Join-Path $here 'fict_phone.mov') (Join-Path $dcim 'IMG_0302.MOV')
  $found = @($filesOf.Invoke($null, [object[]]@([string]$dcim)) | ForEach-Object { [IO.Path]::GetFileName([string]$_) })
  Check ($found.Count -eq 1 -and $found[0] -eq 'IMG_0302.MOV') ('a folder with videos: not deeper (' + ($found -join ', ') + ')')

  # ---- 11. The window on a fictional folder of the phone (the program of the fictional live results again).
  $folder = Join-Path $tmp 'phone'
  New-Item -ItemType Directory -Path $folder | Out-Null
  Copy-Item (Join-Path $here 'label_small.png') (Join-Path $folder 'IMG_0100.PNG')
  Copy-Item (Join-Path $here 'label_big.png') (Join-Path $folder 'IMG_0101.PNG')
  Copy-Item (Join-Path $here 'label_alpha.png') (Join-Path $folder 'IMG_0103.PNG')
  Copy-Item (Join-Path $here 'photo_not_label.jpg') (Join-Path $folder 'IMG_0099.JPG')
  $clips = @(@('IMG_0201.MOV', 17, 25, 0, 72), @('IMG_0202.MOV', 18, 47, 12, 161), @('IMG_0203.MOV', 18, 58, 10, 58), @('IMG_0204.MOV', 19, 16, 0, 648), @('IMG_0205.MOV', 18, 50, 0, 3))
  foreach ($c in $clips) {
    $t = [DateTimeOffset]::new(2026, 12, 18, $c[1], $c[2], $c[3], $athens)
    [IO.File]::WriteAllBytes((Join-Path $folder $c[0]), (Movie $t.ToUniversalTime() $c[4] $t.ToString('yyyy-MM-ddTHH:mm:sszzz', $inv).Replace('+02:00', '+0200')))
  }
  $fetchField.SetValue($null, [Delegate]::CreateDelegate($fetchField.FieldType, [FakeKoeLive].GetMethod('Fetch')))
  # Drawn as in Kinovea (Program.cs: EnableVisualStyles), the check boxes of the list included.
  [System.Windows.Forms.Application]::EnableVisualStyles()
  try {
    $tSettings = T 'SwimSettings'
    $settings = [Activator]::CreateInstance($tSettings)
    $settings.ReadOnly = $true
    $settings.PhoneFolder = $folder
    $tForm = T 'FormSwimPhoneImport'
    $form = $tForm.GetConstructors($all)[0].Invoke([object[]]@($settings))
    $form.StartPosition = 'Manual'; $form.Location = New-Object System.Drawing.Point(0, 0); $form.ShowInTaskbar = $false
    $form.Show()
    $grid = $tForm.GetField('grid', $all).GetValue($form)
    $button = $tForm.GetField('btnImport', $all).GetValue($form)
    $status = $tForm.GetField('lblStatus', $all).GetValue($form)
    $deadline = [DateTime]::Now.AddSeconds(40)
    while ([DateTime]::Now -lt $deadline -and -not ($grid.Rows.Count -eq 5 -and $status.Text -like '*Επίσημα αποτελέσματα έτοιμα*')) {
      [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50
    }
    $rows = @($grid.Rows | ForEach-Object { $_ })
    $cell = { param($r, $c) return [string]$rows[$r].Cells[$c].Value }
    Write-Output ('info the window: ' + $rows.Count + ' videos; ' + $status.Text)
    Check ($rows.Count -eq 5) ('the five videos of the folder (' + $rows.Count + ')')
    if ($rows.Count -eq 5) {
      Check ((& $cell 0 4) -ceq '100 Πεταλούδα Ανδρών · Σειρά 2' -and (& $cell 1 4) -ceq '200 Ελεύθερο Γυναικών · Τελικός Α' -and (& $cell 4 4) -ceq '800 Ελεύθερο Γυναικών · Σειρά 2') 'the heats of the labels'
      Check ((& $cell 0 6) -ceq '2026-12-18 · 100 Πεταλούδα Ανδρών · Σειρά 2.mov') ('the new name: ' + (& $cell 0 6))
      Check ((& $cell 2 3) -like 'Live Photo*' -and -not [bool]$rows[2].Cells[0].Value) 'the Live Photo: not imported'
      Check ($rows[3].Cells[4] -is [System.Windows.Forms.DataGridViewComboBoxCell] -and (& $cell 3 4) -like '50 Ύπτιο Γυναικών · Σειρά 2*' -and -not [bool]$rows[3].Cells[0].Value) ('the video after the same label: the heat of its time proposed, to confirm (' + (& $cell 3 4) + ')')
      Check ((& $cell 1 5) -eq '✓ έτοιμα' -and (& $cell 0 5) -eq 'όχι ακόμα') ('the results out or not: ' + (& $cell 1 5) + ' / ' + (& $cell 0 5))
      Check ($button.Text -eq 'Εισαγωγή 3 βίντεο' -and $button.Enabled) ('the button: ' + $button.Text)
      $tbMeet = $tForm.GetField('tbMeet', $all).GetValue($form)
      Check ($tbMeet.Text -eq 'live.koe.org.gr · ΦΑΝΤΑΣΤΙΚΟ ΠΡΩΤΑΘΛΗΜΑ') ('the competition: ' + $tbMeet.Text)
      Check ($grid.SelectedRows.Count -eq 0 -and $grid.SelectedCells.Count -eq 0) ('no row lit at first (' + $grid.SelectedRows.Count + ' rows, ' + $grid.SelectedCells.Count + ' cells)')
      # Each check box drawn as what goes in (the current cell is drawn from its editing value).
      $unlike = @($rows | Where-Object { [bool]$_.Cells[0].EditedFormattedValue -ne [bool]$_.Cells[0].Value } | ForEach-Object { $_.Index })
      Check ($unlike.Count -eq 0 -and ($grid.CurrentCell -eq $null -or $grid.CurrentCell.ColumnIndex -ne 0)) ('the check boxes show what goes in (rows unlike: ' + ($unlike -join ',') + ')')
      if ($out) {
        try {
          $bmp = New-Object System.Drawing.Bitmap($form.Width, $form.Height)
          $form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle(0, 0, $form.Width, $form.Height)))
          $bmp.Save((Join-Path $out 'phone_import_1.png'), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        } catch { Write-Output ('note: no picture: ' + $_.Exception.Message) }
      }
      # The heat proposed confirmed: the video goes in.
      $combo = $rows[3].Cells[4]
      $combo.Value = [string]$combo.Items[1]
      [System.Windows.Forms.Application]::DoEvents()
      Check ([bool]$rows[3].Cells[0].Value -and $button.Text -eq 'Εισαγωγή 4 βίντεο') ('a heat chosen for it: it goes in (' + $button.Text + ')')
      $unlike = @($rows | Where-Object { [bool]$_.Cells[0].EditedFormattedValue -ne [bool]$_.Cells[0].Value } | ForEach-Object { $_.Index })
      Check ($unlike.Count -eq 0) ('the check boxes show what goes in after the choice (rows unlike: ' + ($unlike -join ',') + ')')
      if ($out) {
        try {
          $bmp = New-Object System.Drawing.Bitmap($form.Width, $form.Height)
          $form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle(0, 0, $form.Width, $form.Height)))
          $bmp.Save((Join-Path $out 'phone_import_2.png'), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        } catch { Write-Output ('note: no picture: ' + $_.Exception.Message) }
      }
    }
    $form.Close()
  } finally {
    $fetchField.SetValue($null, $realFetch)
  }
} finally {
  Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

# ---- 12. The English of the new texts.
$map = $a.GetType('Kinovea.ScreenManager.SwimLangEnglish', $true).GetField('Map', $static).GetValue($null)
$keys = @('📱 Βίντεο κινητού με σειρές…', 'Εισαγωγή σειρών από κινητό', '✓ {0} (διάδρομος {1}): {2} μπήκαν στην ανάλυση. «Αναίρεση» (Ctrl+Z): πίσω.',
  'με τη σειρά του κινητού και τον διάδρομο', 'Χωρίς σειρά: θα βρεθεί από τον αθλητή', 'Εισαγωγή {0} βίντεο', 'Επίσημα αποτελέσματα έτοιμα για {0} από {1} σειρές.',
  'τα αποτελέσματα της σειράς δεν βγήκαν ακόμα στα live της ΚΟΕ (ή δεν διαβάστηκαν): όταν βγουν, πάτα «🔗 Επίσημα αποτελέσματα» ή γράψε ξανά τον διάδρομο',
  'Βίντεο από τους υποφακέλους: ', '1 ετικέτα QR', 'Τα επίσημα αποτελέσματα της σειράς είναι έτοιμα.', 'Έτοιμο 1 βίντεο με τη σειρά του',
  '✓ {0} (διάδρομος {1}): {2} στην ανάλυση. «Αναίρεση» (Ctrl+Z): πίσω.', 'ο επίσημος τελικός χρόνος μπήκε', '{0} επίσημα περάσματα και ο τελικός χρόνος μπήκαν',
  'Ο φάκελος δεν διαβάστηκε: ')
$missing = @($keys | Where-Object { -not $map.ContainsKey($_) })
Check ($missing.Count -eq 0) ('the English of the new texts (' + $missing.Count + ' missing)')

# ---- 13. What of the official times went in: the final time alone (results without all the splits), one split, several.
$what = (T 'SwimAnalysisManager').GetMethod('OfficialWhat', $static)
$w0 = [string]$what.Invoke($null, [object[]]@([int]0, $false))
$w1 = [string]$what.Invoke($null, [object[]]@([int]1, $true))
$w3 = [string]$what.Invoke($null, [object[]]@([int]3, $false))
Check ($w0 -eq 'ο επίσημος τελικός χρόνος μπήκε') ('the final time alone: ' + $w0)
Check ($w1 -eq 'η αντίδραση, 1 επίσημο πέρασμα και ο τελικός χρόνος μπήκαν') ('one split with the reaction: ' + $w1)
Check ($w3 -eq '3 επίσημα περάσματα και ο τελικός χρόνος μπήκαν') ('three splits: ' + $w3)

# ---- 14. (2.43.1) The athlete the official times of the heat gave stays with the analysis (another lane, the video opened again).
$race = [Activator]::CreateInstance($tRace)
$tRace.GetField('HeatAthlete').SetValue($race, '990303|ΑΘΛΗΤΡΙΑ Δ')
$json = [Newtonsoft.Json.JsonConvert]::SerializeObject($race)
$back = [Newtonsoft.Json.JsonConvert]::DeserializeObject($json, $tRace)
Check ([string]$tRace.GetField('HeatAthlete').GetValue($back) -eq '990303|ΑΘΛΗΤΡΙΑ Δ') 'the athlete the heat gave, saved and read again with the analysis'
$none = [Activator]::CreateInstance($tRace)
Check (-not ([Newtonsoft.Json.JsonConvert]::SerializeObject($none)).Contains('HeatAthlete')) 'a race without it: nothing written for it'

if ($fails -gt 0) { Write-Output ('FAILED ' + $fails); exit 1 }
Write-Output 'all phone heat checks passed'
