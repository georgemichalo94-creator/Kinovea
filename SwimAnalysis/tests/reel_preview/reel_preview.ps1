# Preview images of the technical view (reel) for the CI, with the fictional races of ReelPreview.cs.
# Windows PowerShell 5.1 (the program is built for the .NET Framework).
#   -Mode render  compiles ReelPreview.cs against the program in -Bin and draws the images in -Out.
#   -Mode emit    writes the images of the matrix part -Part (of -Parts) as notice annotations: base64 in chunks of
#                 -Chunk characters, chunks -First to -First + -Count - 1 (a step writes at most 10 annotations).
#                 Titles: "reel|<image>|<chunk>|<chunks>|<base64 length>", "reel-model|<i>|<n>", "reel-pose|<i>|<n>",
#                 "reel-errors|<i>|<n>".
param(
    [ValidateSet('render', 'emit')] [string]$Mode = 'render',
    [string]$Bin = 'portable',
    [string]$Out = 'reel-preview',
    [int]$Part = 0,
    [int]$Parts = 1,
    [int]$First = 0,
    [int]$Count = 10,
    [int]$Chunk = 3800
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

if ($Mode -eq 'render') {
    New-Item -ItemType Directory -Force -Path $Out | Out-Null
    $outFull = (Resolve-Path $Out).Path
    try {
        $binFull = (Resolve-Path $Bin).Path
        # The native OpenCV library of the program (OpenCvSharpExtern) is found by the program next to it, not by this host.
        $native = Get-ChildItem -Path $binFull -Recurse -Filter 'OpenCvSharpExtern.dll' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($native) {
            Write-Output ('OpenCvSharpExtern: ' + $native.FullName.Substring($binFull.Length))
            $env:PATH = $native.DirectoryName + ';' + $binFull + ';' + $env:PATH
        }
        $dll = Join-Path $binFull 'ReelPreview.dll'
        $refs = @((Join-Path $binFull 'Kinovea.ScreenManager.dll'))
        foreach ($name in @('Kinovea.Services.dll', 'Newtonsoft.Json.dll', 'OpenCvSharp.dll')) {
            if (Test-Path (Join-Path $binFull $name)) { $refs += (Join-Path $binFull $name) }
        }
        $refs += @('System.Drawing', 'System.Core', 'System.Windows.Forms')
        # (2.47.0) With the demo for the coaches (ReelDemo.cs: its clips only when SWIM_DEMO is 1).
        Add-Type -Path @((Join-Path $here 'ReelPreview.cs'), (Join-Path $here 'ReelDemo.cs')) -ReferencedAssemblies $refs -OutputAssembly $dll -OutputType Library
        $asm = [System.Reflection.Assembly]::LoadFrom($dll)
        # The charts of the PDF report first (they do not need the races).
        try {
            $sample = [string](Join-Path $here 'charts_sample.json')
            $charts = $asm.GetType('ReelPreview').GetMethod('RenderCharts').Invoke($null, [object[]]@($sample, [string]$outFull))
            Write-Output $charts
        }
        catch {
            $text = $_.Exception.ToString()
            if ($_.Exception.InnerException) { $text = $_.Exception.InnerException.ToString() + "`n" + $text }
            [System.IO.File]::AppendAllText((Join-Path $outFull 'errors.txt'), "charts: " + $text + "`n", [System.Text.Encoding]::UTF8)
            Write-Output $text
        }
        # The charts of the sample technique reports (a turn and a start, each without and with a comparison; fictional values),
        # in the folder tech (in the zip only).
        try {
            $techSample = [string](Join-Path $here 'charts_tech_samples.json')
            if (Test-Path $techSample) {
                $techOut = Join-Path $outFull 'tech'
                New-Item -ItemType Directory -Force -Path $techOut | Out-Null
                $tech = $asm.GetType('ReelPreview').GetMethod('RenderCharts').Invoke($null, [object[]]@($techSample, [string]$techOut))
                Write-Output $tech
            }
        }
        catch {
            $text = $_.Exception.ToString()
            if ($_.Exception.InnerException) { $text = $_.Exception.InnerException.ToString() + "`n" + $text }
            [System.IO.File]::AppendAllText((Join-Path $outFull 'errors.txt'), "tech charts: " + $text + "`n", [System.Text.Encoding]::UTF8)
            Write-Output $text
        }
        # (2.23.0) The window of the cameras of a group of screens with two fictional cameras, before and after they are said, in the
        # folder tech (in the zip only).
        try {
            Add-Type -AssemblyName System.Windows.Forms
            Add-Type -AssemblyName System.Drawing
            $screenManager = [System.Reflection.Assembly]::LoadFrom((Join-Path $binFull 'Kinovea.ScreenManager.dll'))
            $camerasType = $screenManager.GetType('Kinovea.ScreenManager.FormSwimGroupCameras', $false)
            if ($camerasType) {
                $techOut = Join-Path $outFull 'tech'
                New-Item -ItemType Directory -Force -Path $techOut | Out-Null
                # "Othoni" (screen) in Greek letters and a middle dot, by their codes (this file stays ASCII).
                $word = -join [char[]]@(0x39F, 0x3B8, 0x3CC, 0x3BD, 0x3B7)
                $dot = '  ' + [char]0xB7 + '  '
                $titles = [string[]]@(($word + ' 1' + $dot + 'GoPro A'), ($word + ' 2' + $dot + 'GoPro B'))
                $cases = @(@{ name = 'group_cameras_new.png'; roles = [int[]]@(0, 0); proposed = $false },
                    @{ name = 'group_cameras_set.png'; roles = [int[]]@(1, 2); proposed = $false },
                    @{ name = 'group_cameras_proposed.png'; roles = [int[]]@(1, 2); proposed = $true })
                foreach ($case in $cases) {
                    $window = [Activator]::CreateInstance($camerasType, [object[]]@($titles, $case.roles, [bool]$case.proposed))
                    try {
                        $window.StartPosition = 'Manual'; $window.Location = New-Object System.Drawing.Point(-4000, -4000); $window.ShowInTaskbar = $false
                        $window.Show(); [System.Windows.Forms.Application]::DoEvents()
                        $picture = New-Object System.Drawing.Bitmap $window.Width, $window.Height
                        $window.DrawToBitmap($picture, (New-Object System.Drawing.Rectangle 0, 0, $window.Width, $window.Height))
                        $picture.Save((Join-Path $techOut $case.name), [System.Drawing.Imaging.ImageFormat]::Png); $picture.Dispose()
                        Write-Output ('window: ' + $case.name)
                    }
                    finally { $window.Close(); $window.Dispose() }
                }
            }
        }
        catch {
            $text = $_.Exception.ToString()
            if ($_.Exception.InnerException) { $text = $_.Exception.InnerException.ToString() + "`n" + $text }
            [System.IO.File]::AppendAllText((Join-Path $outFull 'errors.txt'), "cameras window: " + $text + "`n", [System.Text.Encoding]::UTF8)
            Write-Output $text
        }
        $result = $asm.GetType('ReelPreview').GetMethod('Render').Invoke($null, [object[]]@($outFull))
        Write-Output $result
        # (2.47.0) The demo for the coaches: the clips of three fictional races by the ffmpeg of the build, the payloads of their reports.
        if ($env:SWIM_DEMO -eq '1') {
            try {
                $ff = Get-ChildItem -Path $binFull -Recurse -Filter 'ffmpeg.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
                if (-not $ff) { throw 'no ffmpeg.exe in the build' }
                $demo = $asm.GetType('ReelDemo').GetMethod('Render').Invoke($null, [object[]]@([string](Join-Path $outFull 'demo'), [string]$ff.FullName))
                Write-Output $demo
            }
            catch {
                $text = $_.Exception.ToString()
                if ($_.Exception.InnerException) { $text = $_.Exception.InnerException.ToString() + "`n" + $text }
                [System.IO.File]::AppendAllText((Join-Path $outFull 'errors.txt'), "demo: " + $text + "`n", [System.Text.Encoding]::UTF8)
                Write-Output $text
            }
        }
        # The same images in English, in the folder en (in the zip only).
        try {
            $sample = [string](Join-Path $here 'charts_sample.json')
            $english = $asm.GetType('ReelPreview').GetMethod('RenderEnglish').Invoke($null, [object[]]@($sample, [string](Join-Path $outFull 'en')))
            Write-Output $english
        }
        catch {
            $text = $_.Exception.ToString()
            if ($_.Exception.InnerException) { $text = $_.Exception.InnerException.ToString() + "`n" + $text }
            [System.IO.File]::AppendAllText((Join-Path $outFull 'errors.txt'), "english: " + $text + "`n", [System.Text.Encoding]::UTF8)
            Write-Output $text
        }
    }
    catch {
        $text = $_.Exception.ToString()
        if ($_.Exception.InnerException) { $text = $_.Exception.InnerException.ToString() + "`n" + $text }
        [System.IO.File]::AppendAllText((Join-Path $outFull 'errors.txt'), "render: " + $text + "`n", [System.Text.Encoding]::UTF8)
        Write-Output $text
        exit 1
    }

    Get-ChildItem $outFull | Format-Table Name, Length | Out-String | Write-Output
    exit 0
}

# Emit.
if (-not (Test-Path $Out)) {
    Write-Output ('::notice title=reel-errors|1|1::no images (the drawing step did not run)')
    exit 0
}

$outFull = (Resolve-Path $Out).Path
$items = New-Object System.Collections.Generic.List[object]

function Add-Text([string]$kind, [string]$text) {
    if ([string]::IsNullOrEmpty($text)) { return }
    $n = [int][Math]::Ceiling($text.Length / [double]$Chunk)
    for ($i = 0; $i -lt $n; $i++) {
        $start = $i * $Chunk
        $piece = $text.Substring($start, [Math]::Min($Chunk, $text.Length - $start))
        $items.Add(@(($kind + '|' + ($i + 1) + '|' + $n), $piece))
    }
}

if ($Part -eq 0) {
    foreach ($name in @('errors', 'model', 'pose')) {
        $path = Join-Path $outFull ($name + '.txt')
        if (Test-Path $path) { Add-Text ('reel-' + $name) ([System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)) }
    }
}

$framesPath = Join-Path $outFull 'frames.txt'
$frames = @()
if (Test-Path $framesPath) { $frames = @(Get-Content $framesPath | Where-Object { $_.Trim().Length -gt 0 }) }
for ($k = 0; $k -lt $frames.Count; $k++) {
    if (($k % $Parts) -ne $Part) { continue }
    $image = Join-Path $outFull ($frames[$k] + '.jpg')
    if (-not (Test-Path $image)) { continue }
    $b64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($image))
    $n = [int][Math]::Ceiling($b64.Length / [double]$Chunk)
    for ($i = 0; $i -lt $n; $i++) {
        $start = $i * $Chunk
        $items.Add(@(('reel|' + $frames[$k] + '|' + ($i + 1) + '|' + $n + '|' + $b64.Length), $b64.Substring($start, [Math]::Min($Chunk, $b64.Length - $start))))
    }
}

Write-Output ('part ' + $Part + ': ' + $items.Count + ' annotations in all, this step ' + $First + ' to ' + ($First + $Count - 1))
$last = [Math]::Min($items.Count, $First + $Count)
for ($i = $First; $i -lt $last; $i++) {
    $title = ([string]$items[$i][0]).Replace('%', '%25').Replace(',', '%2C').Replace(':', '%3A')
    $message = ([string]$items[$i][1]).Replace('%', '%25').Replace("`r", '').Replace("`n", '%0A')
    Write-Output ('::notice title=' + $title + '::' + $message)
}
