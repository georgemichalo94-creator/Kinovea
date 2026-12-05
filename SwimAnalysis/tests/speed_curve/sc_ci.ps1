# sc_ci.ps1: the CI check of the instantaneous speed after an attempt on the wall of cameras (Kinovea Swim 2.52.0, SwimAttemptSpeed):
# FICTIONAL swims only (SpeedScene.cs). The scale along an image from the marks of a pole at several places (a lens that holds more metres
# at its sides); a start from the signal seen by five cameras of a swimmer in lane 3 (the block and the flight from the camera out of the
# water, four cameras under the water whose images overlap): one curve from the block to 18 m against the true speed, the entry, the
# highest speeds; then two cameras under the water drawn and written as Kinovea writes the recordings of the gray cameras, read again as
# after an attempt (SwimLineFile): the kicks of the swimmer in the instantaneous speed; the flight read on a file (the pose models load).
# Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
#   powershell -File sc_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls, turbojpeg.dll and ffmpeg>
param([string]$sm, [string]$bin)
$ErrorActionPreference = 'Stop'
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path
# The native libraries (ffmpeg, turbojpeg.dll, OpenCV) are found by the program next to it, not by this host.
$env:PATH = $bin + ';' + $env:PATH
Set-Location $bin
$script:resolving = $false
[System.AppDomain]::CurrentDomain.add_AssemblyResolve({ param($s, $e)
  $n = $e.Name.Split(',')[0]
  if ($script:resolving -or $n.EndsWith('.resources')) { return $null }
  $p = [System.IO.Path]::Combine($bin, $n + '.dll')
  if (-not [System.IO.File]::Exists($p)) { return $null }
  $script:resolving = $true
  try { return [System.Reflection.Assembly]::LoadFrom($p) } finally { $script:resolving = $false } })
Add-Type -AssemblyName System.Drawing
$services = Join-Path $bin 'Kinovea.Services.dll'
$video = Join-Path $bin 'Kinovea.Video.dll'
$ffmpegDll = Join-Path $bin 'Kinovea.Video.FFMpeg.dll'
foreach ($d in @($services, $video, $ffmpegDll, $sm)) { [void][System.Reflection.Assembly]::LoadFrom($d) }
Add-Type -Path (Join-Path $PSScriptRoot 'SpeedScene.cs') -ReferencedAssemblies @($sm, $services, $video, $ffmpegDll, 'System.Drawing')
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
function F([double]$v, [string]$format) { return $v.ToString($format, [System.Globalization.CultureInfo]::InvariantCulture) }
$Scale = [Kinovea.ScreenManager.SwimWallScale]
$Speed = [Kinovea.ScreenManager.SwimAttemptSpeed]

# ---- The scale along an image: a lens that holds 8 % more metres at its sides, three marks of a pole (left, middle, right).
$lens = 0.35; $nominal = 6.8
$marks = [SpeedScene]::Marks($nominal, $lens)
$three = New-Object 'System.Collections.Generic.List[Kinovea.ScreenManager.SwimPoleMark]'
foreach ($m in $marks) { $three.Add($m) }
$fit = $Scale::Of(0, $three)
$whole = $fit.Across(0, 1); $truthWhole = [SpeedScene]::LensMetres(1, $nominal, $lens) - [SpeedScene]::LensMetres(0, $nominal, $lens)
Check ([Math]::Abs($whole - $truthWhole) -le 0.01) ('three marks of the pole: ' + (F $whole '0.000') + ' m across the image (truth ' + (F $truthWhole '0.000') + ')')
function Worst($scale) {
  # (A double from the start: [Math]::Max of an int and a double gives an int in PowerShell.)
  $worst = 0.0
  for ($i = 0; $i -le 20; $i++) {
    $x = $i / 20.0
    $d = $scale.Across(0.5, $x) - ([SpeedScene]::LensMetres($x, $nominal, $lens) - [SpeedScene]::LensMetres(0.5, $nominal, $lens))
    $worst = [Math]::Max($worst, [Math]::Abs($d))
  }
  return $worst
}
$w3 = Worst $fit
Check ($w3 -le 0.01) ('every place of the image within 1 cm with three marks (worst ' + (F (100 * $w3) '0.0') + ' cm)')
$ratio = $fit.At(0.02) / $fit.At(0.5); $trueRatio = 1 + $lens * 0.48 * 0.48
Check ([Math]::Abs($ratio - $trueRatio) -le 0.02) ('the side of the lens: ' + (F $ratio '0.000') + ' times the scale of the middle (truth ' + (F $trueRatio '0.000') + ')')
$two = New-Object 'System.Collections.Generic.List[Kinovea.ScreenManager.SwimPoleMark]'
$two.Add($marks[1]); $two.Add($marks[2])
$w2 = Worst ($Scale::Of(0, $two))
Check ($w2 -le 0.02) ('two marks (middle, right): the bend of the lens the same on the left, every place within 2 cm (worst ' + (F (100 * $w2) '0.0') + ' cm)')
$flat = Worst ($Scale::Of($truthWhole, $null))
Write-Output ('info without the marks (the same scale everywhere): worst ' + (F (100 * $flat) '0.0') + ' cm')
$one = New-Object 'System.Collections.Generic.List[Kinovea.ScreenManager.SwimPoleMark]'
$one.Add($marks[1])
$s1 = $Scale::Of(0, $one)
Check ([Math]::Abs($s1.At(0.1) - $s1.At(0.9)) -lt 1e-9 -and [Math]::Abs($s1.At(0.5) * 0.28 - $marks[1].Metres) -lt 1e-6) 'one mark: the same scale everywhere (as before 2.52.0)'
Check ([Math]::Abs($Scale::Of(5.2, $null).Across(0, 1) - 5.2) -lt 1e-9 -and [Math]::Abs($Scale::Of(0, $null).Across(0, 1) - 3.0) -lt 1e-9) 'no marks: the width measured, else the estimate of 3 m'
$bad = New-Object 'System.Collections.Generic.List[Kinovea.ScreenManager.SwimPoleMark]'
$bad.Add($marks[0]); $bad.Add($marks[1])
$wrong = New-Object Kinovea.ScreenManager.SwimPoleMark
$wrong.A = [single]0.66; $wrong.B = [single]0.94; $wrong.Metres = 9.0
$bad.Add($wrong)
$sb = $Scale::Of(0, $bad)
$lo = [double]::MaxValue; $hi = 0.0
for ($i = 0; $i -le 20; $i++) { $v = $sb.At($i / 20.0); $lo = [Math]::Min($lo, $v); $hi = [Math]::Max($hi, $v) }
Check ($lo -gt 0 -and $hi / $lo -le $Scale::MaxBend + 1e-9) ('a wrong mark (9 m for a third of the image): no bend beyond ' + $Scale::MaxBend + ' (' + (F ($hi / $lo) '0.00') + ')')

# ---- A fictional start from the signal: the camera out of the water (block, flight) and four under the water, a swimmer in lane 3.
$tracks = [SpeedScene]::StartTracks($true, $true)
$curve = $Speed::Compute($tracks)
$entryTruth = [SpeedScene]::StartPlace([SpeedScene]::Entry)
Check ($curve.HasFlight -and [Math]::Abs($curve.EntryMetres - $entryTruth) -le 0.05) ('the entry into the water at ' + (F $curve.EntryMetres '0.00') + ' m (truth ' + (F $entryTruth '0.00') + ')')
$instant = @($curve.Instant)
$end = $(if ($instant.Count -gt 0) { $p = $instant[$instant.Count - 1]; $p[$p.Count - 1].Metres } else { 0 })
$begin = $(if ($instant.Count -gt 0) { $instant[0][0].Metres } else { 0 })
Check ($instant.Count -eq 1 -and $begin -lt 0.6 -and $end -gt 17) ('one curve without a gap from the block to the farthest camera: ' + $instant.Count + ' part(s), ' + (F $begin '0.0') + ' to ' + (F $end '0.0') + ' m')
$air = [SpeedScene]::CompareStart($curve.Instant, 0.5, $curve.EntryMetres - 0.1)
Check ($air.Count -gt 20 -and $air.Rms -le 0.2) ('the block and the flight against the truth: ' + $air.Count + ' points, ' + (F $air.Rms '0.000') + ' m/s rms (worst ' + (F $air.Worst '0.00') + ' at ' + (F $air.At '0.0') + ' m)')
$water = [SpeedScene]::CompareStart($curve.Instant, $curve.EntryMetres + 0.3, 17.5)
Check ($water.Count -gt 500 -and $water.Rms -le 0.12) ('under the water against the truth: ' + $water.Count + ' points, ' + (F $water.Rms '0.000') + ' m/s rms (worst ' + (F $water.Worst '0.00') + ' at ' + (F $water.At '0.0') + ' m)')
$kicks = [SpeedScene]::CompareStart($curve.Instant, 6.0, 17.5)
Check ($kicks.Correlation -ge 0.9) ('every kick seen (6 to 17.5 m): the instantaneous speed follows the truth, correlation ' + (F $kicks.Correlation '0.000'))
$topAir = [SpeedScene]::StartTopAir()
Check ([Math]::Abs($curve.TopAir.Speed - $topAir) -le 0.2) ('the highest speed in the air ' + (F $curve.TopAir.Speed '0.00') + ' m/s (truth ' + (F $topAir '0.00') + ')')
$topWater = [SpeedScene]::StartTopWater($curve.EntryMetres + $Speed::WaterAfterEntry)
Check ([Math]::Abs($curve.TopWater.Speed - $topWater) -le 0.15) ('the highest speed in the water ' + (F $curve.TopWater.Speed '0.00') + ' m/s at ' + (F $curve.TopWater.Metres '0.0') + ' m (truth ' + (F $topWater '0.00') + ')')
$cams = @($curve.Cameras)
$usedOk = $cams.Count -eq 5 -and $cams[0].Air
for ($i = 1; $i -lt $cams.Count - 1; $i++) { if (-not ($cams[$i].UsedTo -le $cams[$i + 1].UsedFrom + 0.05)) { $usedOk = $false } }
Check $usedOk ('the cameras along the bottom: ' + (($cams | ForEach-Object { $(if ($_.Air) { 'out' } else { [string]$_.Distance }) + ' ' + (F $_.UsedFrom '0.0') + '-' + (F $_.UsedTo '0.0') }) -join ', '))
$trend = [SpeedScene]::CompareStart($curve.Trend, 6.0, 17.5)
Write-Output ('info the trend under the water: ' + (F $trend.Rms '0.000') + ' m/s rms from the truth with its kicks')

# The same images without the marks of the pole: the sides of the lens make the speed wrong where a camera sees the swimmer at its side.
$plain = $Speed::Compute([SpeedScene]::StartTracks($false, $true))
$plainWater = [SpeedScene]::CompareStart($plain.Instant, $plain.EntryMetres + 0.3, 17.5)
Check ($water.Rms -lt $plainWater.Rms) ('the marks of the pole correct the sides of the lens: ' + (F $water.Rms '0.000') + ' m/s rms with them, ' + (F $plainWater.Rms '0.000') + ' without')

# Without the camera of 10 m: a gap in the curve (no camera there), two parts.
$gap = $Speed::Compute([SpeedScene]::StartTracks($true, $false))
$gapParts = @($gap.Instant)
Check ($gapParts.Count -eq 2) ('without the camera of 10 m: ' + $gapParts.Count + ' parts (a gap where no camera sees the swimmer)')

# An attempt as the report reads it: its curve once, the highest speed, an estimate when a camera has no scale.
$attempt = New-Object Kinovea.ScreenManager.SwimLiveAttempt
$attempt.Number = 1
foreach ($t in $tracks) { $attempt.Tracks.Add($t) }
Check ([object]::ReferenceEquals($attempt.Curve, $attempt.Curve) -and @($attempt.Speed).Count -eq 1 -and -not $attempt.Estimated) 'an attempt: its curve computed once, one part, every camera measured'
$attempt.Tracks[0].Poles.Clear(); $attempt.Tracks[0].Width = 0
Check ($attempt.Estimated) 'the camera out of the water without a scale: the speed is said to be an estimate'

# ---- Two cameras under the water drawn and recorded as Kinovea records the gray cameras, read again after the attempt.
$live = New-Object Kinovea.ScreenManager.SwimLineWatch
Check ($live.Columns -eq 160 -and -not $live.Smooth) ('the live watch as before: ' + $live.Columns + ' columns')
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('swim_sc_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
  [SpeedScene]::LoadReaders()
  $then = Get-Date
  $view = 5.2
  $files = @(@(5.0, (Join-Path $tmp 'camera-5.mp4')), @(7.5, (Join-Path $tmp 'camera-7.5.mp4')))
  $written = @($files | ForEach-Object { [SpeedScene]::Write($_[1], $_[0], $view, $lens) })
  Check (@($written | Where-Object { $_ -ne '' }).Count -eq 0) ('two fictional recordings of ' + [SpeedScene]::W + 'x' + [SpeedScene]::H + ' at ' + [SpeedScene]::Fps + ' fps written as Kinovea writes them (' + (F ((Get-Date) - $then).TotalSeconds '0.0') + ' s) ' + ($written -join ' '))
  $hornFrame = [SpeedScene]::HornSeconds * [SpeedScene]::Fps
  $read = New-Object 'System.Collections.Generic.List[Kinovea.ScreenManager.SwimLiveTrack]'
  foreach ($f in $files) {
    $then = Get-Date
    $watch = [Kinovea.ScreenManager.SwimLineFile]::Read([string]$f[1], [double]$hornFrame, [double][SpeedScene]::Fps, [single]0.5, [int]1, [double]::NaN)
    $seconds = ((Get-Date) - $then).TotalSeconds
    if ($watch -eq $null) { Check $false ('the recording of ' + $f[0] + ' m read again'); continue }
    $truthLine = [SpeedScene]::KickTimeAt($f[0])
    $err = $watch.Crossed - $truthLine
    Check ([Math]::Abs($err) -le 0.015) ('the line of ' + $f[0] + ' m read again (' + $watch.Columns + ' columns, every 2 x 2 pixels): ' + (F $watch.Crossed '0.000') + ' s, truth ' + (F $truthLine '0.000') + ', ' + $watch.Samples.Count + ' places of the head, ' + (F $seconds '0.0') + ' s')
    $read.Add([SpeedScene]::Track('Κάμερα', $f[0], 0.5, $view, $lens, $watch.Samples, $false, $true))
  }

  if ($read.Count -eq 2) {
    $both = $Speed::Compute($read)
    $parts = @($both.Instant)
    $from = $(if ($parts.Count -gt 0) { $parts[0][0].Metres } else { 0 }); $to = $(if ($parts.Count -gt 0) { $p = $parts[$parts.Count - 1]; $p[$p.Count - 1].Metres } else { 0 })
    Check ($parts.Count -eq 1 -and $from -lt 3.5 -and $to -gt 9.0) ('the two cameras joined where their images overlap: ' + $parts.Count + ' part(s), ' + (F $from '0.0') + ' to ' + (F $to '0.0') + ' m')
    $kick = [SpeedScene]::CompareKick($both.Instant, $from + 0.2, $to - 0.2)
    Check ($kick.Rms -le 0.15 -and $kick.Correlation -ge 0.8) ('the kicks in the instantaneous speed from the files: ' + (F $kick.Rms '0.000') + ' m/s rms, correlation ' + (F $kick.Correlation '0.000') + ' (' + $kick.Count + ' points, worst ' + (F $kick.Worst '0.00') + ' at ' + (F $kick.At '0.0') + ' m)')
    $mean = [SpeedScene]::CompareConstant($both.Trend, 2.1, $from + 0.5, $to - 0.5)
    Check ($mean.Rms -le 0.1) ('the trend without the kicks: ' + (F $mean.Rms '0.000') + ' m/s rms from 2.10')
    Check ([Math]::Abs($both.ImagesPerSecond - [SpeedScene]::Fps) -le 2) ('every image of the files: ' + (F $both.ImagesPerSecond '0.0') + ' places of the head a second')
  }

  # The flight read in a file: the pose models load and read it without a swimmer out of the water (the view under the water).
  if ([Kinovea.ScreenManager.SwimPoseNet]::Available) {
    $then = Get-Date
    $outside = [SpeedScene]::Track('Κάμερα 1', 0, 0.12, 6.0, 0.2, (New-Object 'System.Collections.Generic.List[Kinovea.ScreenManager.SwimLineSample]'), $false, $true)
    $flight = [Kinovea.ScreenManager.SwimFlightFile]::Read([string]$files[0][1], [double]$hornFrame, [double][SpeedScene]::Fps, $outside)
    Check ($flight -ne $null -and $flight.Flight -and $flight.Camera -eq 'Κάμερα 1') ('the flight read in a recorded file with the pose models (' + (F ((Get-Date) - $then).TotalSeconds '0.0') + ' s, ' + $(if ($flight -ne $null) { $flight.Samples.Count } else { 0 }) + ' places of the nose)')
  } else {
    Write-Output 'info the pose models are not next to the program: the flight read is not checked'
  }
} catch { Check $false ('the recordings read again: ' + $_.Exception.ToString()) } finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }

if ($fails -gt 0) { Write-Output ('FAILED ' + $fails + ' speed curve checks'); exit 1 }
Write-Output 'all speed curve checks passed'
