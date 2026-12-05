# rj_ci.ps1: the CI check of the compression of the recordings of the gray cameras with libjpeg-turbo (Kinovea Swim 2.51.0,
# SwimRecordJpeg): the Baumer cameras give Y800 (a raw Bayer image), whose MJPEG encoding by FFmpeg at qscale 1 took longer than the 20 ms
# of a frame at 50 fps, so that with five cameras 10-20% of the frames were dropped (a file whose time runs faster than the race).
# A fictional pool seen raw through a Bayer filter (RGGB, 1920x1088, drawn by RecordBench.cs) is written as Kinovea writes a recording
# (MJPEGWriter, as mp4, avi and mkv): every frame compressed by libjpeg-turbo, a valid JPEG of the same kind (gray in YUV 4:2:0), the
# file read back by the reader of Kinovea and by ffmpeg (every frame, in order, 50 fps, the same length as a file of the encoder of FFmpeg),
# the image read back the gray given (PSNR, no shift of the levels, no colour); the cases where nothing changes (not gray, bottom-up,
# uncompressed); the time against the encoder of FFmpeg, one camera and five at once. libjpeg-turbo at other qualities as information.
# Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
#   powershell -File rj_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls, turbojpeg.dll and ffmpeg.exe>
param([string]$sm, [string]$bin)
$ErrorActionPreference = 'Stop'
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path
# The native libraries (ffmpeg, turbojpeg.dll) are found by the program next to it, not by this host.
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
Add-Type -Path (Join-Path $PSScriptRoot 'RecordBench.cs') -ReferencedAssemblies @($sm, $services, $video, $ffmpegDll, 'System.Drawing')
$ff = Join-Path $bin 'ffmpeg.exe'
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
function Native($argList) {
  # ffmpeg writes its messages on stderr: not errors of this script.
  $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
  try { return (& $ff @argList 2>&1 | ForEach-Object { "$_" }) } finally { $ErrorActionPreference = $old }
}
$Y800 = [Kinovea.Services.ImageFormat]::Y800
# (PowerShell names are not case sensitive: $w below would be $W, so the size has its own names.)
$width = [RecordBench]::W; $height = [RecordBench]::H
$quality = [Kinovea.ScreenManager.SwimRecordJpeg]::Quality

$then = Get-Date
$made = [RecordBench]::MakeFrames(25)
Write-Output ('info ' + $made + ' fictional frames of ' + $width + 'x' + $height + ' (raw Bayer RGGB) drawn in ' + [Math]::Round(((Get-Date) - $then).TotalSeconds, 1) + ' s')

# When the program compresses: gray (Y800) stored top-down and compressed recording; otherwise the encoder of FFmpeg as before.
$c = [RecordBench]::Compressor($Y800, $true, $false)
Check ($null -ne $c) ('gray top-down frames are compressed with libjpeg-turbo (quality ' + $quality + ')')
Check ($null -eq [RecordBench]::Compressor($Y800, $false, $false)) 'gray frames stored bottom-up: the encoder of FFmpeg as before'
Check ($null -eq [RecordBench]::Compressor($Y800, $true, $true)) 'an uncompressed recording: as before'
Check ($null -eq [RecordBench]::Compressor([Kinovea.Services.ImageFormat]::RGB24, $true, $false)) 'colour frames (RGB24): as before'
Check ($null -eq [RecordBench]::Compressor([Kinovea.Services.ImageFormat]::JPEG, $true, $false)) 'frames already in JPEG: as before'

if ($null -ne $c) {
  $f = [RecordBench]::Original(0)
  $n = $c.Compress($f, $f.Length)
  $b = $c.Buffer
  Check ($n -gt 1000 -and $b[0] -eq 0xFF -and $b[1] -eq 0xD8 -and $b[$n - 2] -eq 0xFF -and $b[$n - 1] -eq 0xD9) ('a frame is a whole JPEG (' + $n + ' bytes, from FF D8 to FF D9)')
  # The markers: baseline (SOF0) of 3 components, 2x2 1x1 1x1 (YUV 4:2:0), the size of the image.
  $sof = -1
  for ($i = 2; $i -lt [Math]::Min($n, 2000) - 1; $i++) { if ($b[$i] -eq 0xFF -and $b[$i + 1] -eq 0xC0) { $sof = $i; break } }
  $ok = $sof -gt 0 -and $b[$sof + 9] -eq 3 -and (256 * $b[$sof + 5] + $b[$sof + 6]) -eq $height -and (256 * $b[$sof + 7] + $b[$sof + 8]) -eq $width -and $b[$sof + 11] -eq 0x22 -and $b[$sof + 14] -eq 0x11 -and $b[$sof + 17] -eq 0x11
  Check $ok 'baseline JPEG of 3 components in YUV 4:2:0 of the size of the frame (as the encoder of FFmpeg made it)'
  $short = New-Object byte[] 1000
  Check ($c.Compress($short, $short.Length) -eq 0) 'a frame too short is not compressed (it goes to the encoder of FFmpeg)'
  $n2 = $c.Compress($f, $f.Length)
  Check ($n2 -eq $n -and $c.Frames -eq 2) ('the next frame is compressed again, the same bytes (' + $c.Frames + ' frames counted)')
  $c.Dispose()
  Check ($c.Compress($f, $f.Length) -eq 0) 'after Dispose nothing is compressed (no crash)'
}

$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('swim_rj_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
  [RecordBench]::LoadReaders()
  $count = 50
  # The encoder of FFmpeg as before (mp4): the reference of the time, the size and the image.
  $refPath = [System.IO.Path]::Combine($tmp, 'ffmpeg_path.mp4')
  [void][RecordBench]::Write($refPath, 'mp4', 5, $false)
  $ref = [RecordBench]::Write($refPath, 'mp4', $count, $false)
  $refRead = [RecordBench]::Read($refPath, $count)
  Write-Output ('info the encoder of FFmpeg (qscale 1) as before: {0:0.0} ms a frame, {1:0} KB a frame; read back {2} frames, PSNR {3:0.0} dB, mean {4:+0.00;-0.00}, max {5}' -f $ref.MsWrite, $ref.KbFrame, $refRead.Frames, $refRead.Psnr, $refRead.MeanDiff, $refRead.MaxDiff)

  foreach ($k in @(@{ C = 'mp4'; E = '.mp4' }, @{ C = 'avi'; E = '.avi' }, @{ C = 'matroska'; E = '.mkv' })) {
    $path = [System.IO.Path]::Combine($tmp, 'turbo' + $k.E)
    $w = [RecordBench]::Write($path, $k.C, $count, $true)
    Check ("$($w.Open)" -eq 'Success' -and $w.Saved -eq $count -and $w.Compressed -eq $count) ($k.E + ': ' + $count + ' frames compressed by libjpeg-turbo and written (' + $w.Open + ', ' + $w.Saved + ' written, ' + $w.Compressed + ' compressed)')
    $r = [RecordBench]::Read($path, $count)
    Check ("$($r.Open)" -eq 'Success' -and $r.Frames -eq $count -and $r.InOrder) ($k.E + ': the reader of Kinovea reads ' + $r.Frames + ' frames, in order: ' + $r.InOrder)
    Check ($r.Width -eq $width -and $r.Height -eq $height) ($k.E + ': ' + $r.Width + 'x' + $r.Height)
    Check ([Math]::Abs($r.Fps - 50) -lt 0.01) ($k.E + ': ' + $r.Fps + ' fps')
    Check ($r.Compared -ge 7 -and $r.Psnr -ge 38) ($k.E + (': the image read back is the frame given: PSNR {0:0.0} dB over {1} frames (the encoder of FFmpeg before: {2:0.0} dB)' -f $r.Psnr, $r.Compared, $refRead.Psnr))
    Check ([Math]::Abs($r.MeanDiff) -le 0.5) ($k.E + (': the levels kept (mean difference {0:+0.00;-0.00}, largest {1})' -f $r.MeanDiff, $r.MaxDiff))
    Check ($r.MaxChroma -le 4) ($k.E + ': gray read back gray (red and blue at most ' + $r.MaxChroma + ' from green)')
    if ($k.C -eq 'mp4') {
      Check ($r.PerFrame -eq $refRead.PerFrame -and $r.Duration -eq $refRead.Duration -and $r.Frames -eq $refRead.Frames) ('.mp4: the same time as a file of the encoder of FFmpeg (' + $r.PerFrame + ' a frame, ' + $r.Duration + ' in all)')
      Check (($w.MsCompress + $w.MsWrite) -lt $ref.MsWrite) ('.mp4 (' + ('one camera: {0:0.0} ms a frame (compression {1:0.0} + writing {2:0.0}) against {3:0.0} ms with the encoder of FFmpeg, x{4:0.0} faster; {5:0} KB a frame against {6:0}' -f ($w.MsCompress + $w.MsWrite), $w.MsCompress, $w.MsWrite, $ref.MsWrite, ($ref.MsWrite / [Math]::Max(0.01, $w.MsCompress + $w.MsWrite)), $w.KbFrame, $ref.KbFrame) + ')')
    }
    # ffmpeg reads it too: mjpeg of the size, every frame.
    $out = (Native @('-nostdin', '-i', $path, '-map', '0:v', '-f', 'null', '-')) -join "`n"
    $m = [regex]::Matches($out, 'frame=\s*([0-9]+)')
    $frames = if ($m.Count -gt 0) { [int]$m[$m.Count - 1].Groups[1].Value } else { -1 }
    Check ($out -match 'mjpeg' -and $out -match ('' + $width + 'x' + $height) -and $frames -eq $count) ($k.E + ': ffmpeg reads mjpeg ' + $width + 'x' + $height + ', ' + $frames + ' frames')
    Remove-Item -Force $path -ErrorAction SilentlyContinue
  }

  # Five cameras at once, 2 s of 50 fps each (each its thread, as in Kinovea): the seconds it takes (2 s or less: it keeps up).
  $cams = 5; $each = 100
  $t1 = [RecordBench]::Together([string]$tmp, 'mp4', $cams, $each, $true)
  $t0 = [RecordBench]::Together([string]$tmp, 'mp4', $cams, $each, $false)
  Write-Output ('info processors of this computer: ' + [Environment]::ProcessorCount)
  Check ($t1.Saved -eq $cams * $each -and $t0.Saved -eq $cams * $each) ('five cameras at once: ' + $t1.Saved + ' and ' + $t0.Saved + ' frames written')
  Check ($t1.Seconds -lt $t0.Seconds) (('five cameras at once, 2 s of video each: {0:0.00} s with libjpeg-turbo against {1:0.00} s with the encoder of FFmpeg (x{2:0.0})' -f $t1.Seconds, $t0.Seconds, ($t0.Seconds / [Math]::Max(0.001, $t1.Seconds))))

  # libjpeg-turbo at other qualities (information for the choice of the quality).
  foreach ($q in @(85, 90, 92, 95, 97, 98)) {
    $bq = [RecordBench]::Bench($q, 2, $false)
    Write-Output ('info libjpeg-turbo quality {0}: {1:0.0} ms a frame, {2:0} KB, PSNR {3:0.0} dB' -f $bq.Q, $bq.Ms, $bq.Kb, $bq.Psnr)
  }
  $bq = [RecordBench]::Bench($quality, 2, $true)
  Write-Output ('info libjpeg-turbo quality {0} as a gray JPEG (one component, not used): {1:0.0} ms a frame, {2:0} KB, PSNR {3:0.0} dB' -f $bq.Q, $bq.Ms, $bq.Kb, $bq.Psnr)
} catch {
  Check $false ('the recording with libjpeg-turbo: ' + $_.Exception.ToString())
} finally {
  Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}

if ($fails -gt 0) { Write-Output ('FAIL ' + $fails + ' check(s) of the recording with libjpeg-turbo'); exit 1 }
Write-Output 'all checks of the recording with libjpeg-turbo passed'
