# st_ci.ps1: the CI check of the technique analysis of swimming (Kinovea 2.54.0) on FICTIONAL swims of 25 m (a training video with
# «Κολύμβηση 25 μ.»: race.SwimTest «dive» with a start, «push» from the water). Each swim is measured as the race analysis measures the
# first 25 m of a race in the pool of the video (SwimTest25): the same rows as a race of 25 m made here from the same marks (the
# times, the speeds, the strokes at the marks, the rate and the length only in the clean swimming: 15–20 in a pool of 25 m, 15–25 in a
# pool of 50 m, where the 25 m is the head there and not a touch), the ΔΑΚ with the formula of the race (strokes + seconds from 15 to
# 25, per 10 m); T in a pool of 50 m marks the 25 too, in a pool of 25 m it stops at the 20 (the touch is W); the swim from the water
# from its push-off, its signal only its reaction; the panel of the video with the same numbers (the 25 m, the ΔΑΚ, the rate, the
# length), the best swim the fastest; what the Google Sheet gets (SwimPayload) with the comparison of a swim (SwimTestSnapshot), and a
# race of 25 m from the same marks for the script's own analysis (st_check.js: the same numbers in the report and in the video).
# Pictures of the panel of a swim as an artifact. Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
#   powershell -File st_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls> -dir <folder of the cases> -out <pictures>
param([string]$sm, [string]$bin, [string]$dir, [string]$out)
$ErrorActionPreference = 'Stop'
try { Add-Type -AssemblyName System.Drawing } catch { }
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path
[void][System.IO.Directory]::CreateDirectory($dir)
if ($out) { [void][System.IO.Directory]::CreateDirectory($out) }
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
$json = [System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Newtonsoft.Json.dll'))
function T($n) { return $a.GetType('Kinovea.ScreenManager.' + $n, $true) }
$all = [System.Reflection.BindingFlags]'Public,NonPublic,Instance,Static'
$tRace = T 'SwimRace'; $tMark = T 'SwimMark'; $tType = T 'SwimMarkType'; $tTiming = T 'SwimTiming'; $tCalc = T 'SwimCalculator'
$tTech = T 'SwimTechCalculator'; $tClient = T 'SwimPayload'; $tSettings = T 'SwimSettings'; $tSnap = T 'SwimTestSnapshot'; $tKind = T 'SwimPhaseKind'
$tSwim25 = T 'SwimTest25'
$serialize = $json.GetType('Newtonsoft.Json.JsonConvert', $true).GetMethod('SerializeObject', [Type[]]@([object]))
$utf8 = New-Object System.Text.UTF8Encoding($false)
$inv = [System.Globalization.CultureInfo]::InvariantCulture
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
function Near($v, $x, $tol) { return ($null -ne $v -and $null -ne $x -and [Math]::Abs([double]$v - [double]$x) -le $tol) }
function Same($x, $y) { if ($null -eq $x -or $null -eq $y) { return ($null -eq $x -and $null -eq $y) }; return [Math]::Abs([double]$x - [double]$y) -le 1e-9 }
function F($o, $name) { return $o.GetType().GetField($name, $all).GetValue($o) }
# The object itself for a call by reflection (not its PowerShell wrapper; a list stays one argument).
function B($x) { if ($null -eq $x) { return $null }; return ,($x.psobject.BaseObject) }
function Cause($e) { $x = $e; while ($null -ne $x.InnerException) { $x = $x.InnerException }; return ($x.GetType().Name + ': ' + $x.Message + ' @ ' + (($x.StackTrace -split "`n" | Select-Object -First 3 | ForEach-Object { $_.Trim() }) -join ' < ')) }

# As with the Apps Script of the repository (2.19.0 on): the stroke length from the speed and the rate.
$tCalc.GetField('LengthFromRate').SetValue($null, $true)
$settings = [Activator]::CreateInstance($tSettings)
$rounding = [double]$settings.StrokeRounding
$tTech.GetField('SwimRounding').SetValue($null, $rounding)
# 50 fps, a timestamp = 1 ms.
$timing = [Activator]::CreateInstance($tTiming); $timing.AverageTimestampsPerFrame = 20; $timing.FrameIntervalMilliseconds = 20; $timing.HighSpeedFactor = 1

function NewSwimRace($variant, $pool, $style) {
  $race = [Activator]::CreateInstance($tRace)
  $race.Kind = 'training'; $race.SwimTest = $variant; $race.Style = $style; $race.Pool = $pool; $race.PoolUnit = 'm'; $race.Distance = 50
  $race.Athlete = 'Αθλητής Δείγμα'; $race.AthleteId = '990101'; $race.AthleteGender = 'Ανδρών'; $race.Date = '06.12.2026'; $race.Location = 'Πισίνα δείγμα'
  return $race
}
function Mark($race, $type, [long]$ts, $dist) {
  $m = [Activator]::CreateInstance($tMark); $m.Type = [Enum]::Parse($tType, $type); $m.Timestamp = $ts; $m.Wall = -1
  if ($null -ne $dist) { $m.Distance = [int]$dist }
  $race.Marks.Add($m)
  return $m
}
# A swim with a start (G at o): first movement, release, entry of the head, five kicks, breakout, strokes every 0.56 s, the head at
# 5/10/15/20 (T) and the touch at 25 (W). slower: seconds added from the 10 on (a second swim of the video).
function DiveSwim($race, [long]$o, [double]$slower) {
  $g = Mark $race 'Signal' $o $null
  [void](Mark $race 'Reaction' ($o + 180) $null); [void](Mark $race 'FeetOff' ($o + 700) $null); [void](Mark $race 'Entry' ($o + 1000) $null)
  foreach ($k in @(1300, 1700, 2100, 2500, 2900)) { [void](Mark $race 'Kick' ($o + $k) $null) }
  [void](Mark $race 'Breakout' ($o + 3500) $null)
  $add = [long][Math]::Round($slower * 1000)
  for ($s = 3580; $s -le 11980; $s += 560) { $x = $s; if ($s -gt 4040) { $x = $s + [long]($add * ($s - 4040) / 8580.0) }; [void](Mark $race 'Stroke' ($o + $x) $null) }
  [void](Mark $race 'TechSplit' ($o + 1620) 5); [void](Mark $race 'TechSplit' ($o + 4040 + [long]($add * 0)) 10)
  [void](Mark $race 'TechSplit' ($o + 6940 + [long]($add * 0.34)) 15); [void](Mark $race 'TechSplit' ($o + 9740 + [long]($add * 0.67)) 20)
  [void](Mark $race 'WallContact' ($o + 12620 + $add) $null)
  $pv = $race.GetPhaseValues($g.Id, $true); $pv.EntryDist = 3.1; $pv.BreakoutDist = 8.6
  return $g
}
# A swim from the water (F at o, the push-off is t = 0), its signal 0.62 s before (its reaction only), butterfly: a stroke a cycle.
function PushSwim($race, [long]$o) {
  [void](Mark $race 'Signal' ($o - 620) $null)
  $f = Mark $race 'FeetOff' $o $null
  foreach ($k in @(400, 800, 1200, 1600, 2000, 2400)) { [void](Mark $race 'Kick' ($o + $k) $null) }
  [void](Mark $race 'Breakout' ($o + 3300) $null)
  for ($s = 3360; $s -le 13260; $s += 1100) { [void](Mark $race 'Stroke' ($o + $s) $null) }
  [void](Mark $race 'TechSplit' ($o + 1800) 5); [void](Mark $race 'TechSplit' ($o + 4360) 10); [void](Mark $race 'TechSplit' ($o + 7340) 15); [void](Mark $race 'TechSplit' ($o + 10360) 20)
  [void](Mark $race 'WallContact' ($o + 13460) $null)
  $pv = $race.GetPhaseValues($f.Id, $true); $pv.BreakoutDist = 8.2
  return $f
}
function Compute($race) {
  $computed = $tCalc.GetMethod('Compute').Invoke($null, [object[]]@((B $race), (B $timing), $rounding))
  $phases = $tTech.GetMethod('Compute').Invoke($null, [object[]]@((B $race), (B $computed), (B $timing)))
  return @{ Computed = $computed; Phases = $phases }
}
# A race of 25 m in the pool of the video from the marks of a swim, made here (not by the program): its origin the start, its T the
# splits, its first contact the 25, its strokes, kicks, breakout and start events to the 25; in a pool of 50 m all its strokes, after
# the 25 too (the 25 of a race of 50 m is in the middle of the pool: its strokes go on).
function EqRace($race, $p) {
  $eq = [Activator]::CreateInstance($tRace)
  $eq.Kind = 'race'; $eq.Style = $race.Style; $eq.Distance = 25; $eq.Pool = $(if ($race.Pool -eq 50) { 50 } else { 25 }); $eq.PoolUnit = 'm'
  $eq.Athlete = $race.Athlete; $eq.AthleteId = $race.AthleteId; $eq.AthleteGender = $race.AthleteGender; $eq.Date = $race.Date
  $cps = New-Object 'System.Collections.Generic.List[int]'; foreach ($d in @(5, 10, 15, 20, 25)) { $cps.Add($d) }
  $eq.Checkpoints = $cps
  $eq.StartTimestamp = [long]$p.Origin
  $window = @($race.Marks | Where-Object { $_.Timestamp -ge $p.Origin -and $_.Timestamp -lt $p.EventEnd } | Sort-Object Timestamp)
  $touch = $window | Where-Object { $_.Type.ToString() -eq 'WallContact' -and $_.Timestamp -gt $p.Origin } | Select-Object -First 1
  $end = $(if ($touch) { $touch.Timestamp } else { $p.EventEnd })
  foreach ($x in $window) {
    $tn = $x.Type.ToString()
    if ($tn -eq 'TechSplit' -and $x.Distance -gt 0 -and $x.Distance -lt 25 -and $x.Timestamp -gt $p.Origin -and $x.Timestamp -lt $end) { [void](Mark $eq 'Split' $x.Timestamp $x.Distance) }
    elseif (@('Stroke', 'Kick', 'Breakout', 'FeetOff', 'Entry', 'Reaction', 'HandsOff', 'BackFoot') -contains $tn -and ($x.Timestamp -le $end -or ($eq.Pool -eq 50 -and $tn -eq 'Stroke'))) { [void](Mark $eq $tn $x.Timestamp $null) }
  }
  if ($touch) { [void](Mark $eq 'Split' $touch.Timestamp 25) }
  return $eq
}
function Rows($computed) {
  $list = @()
  foreach ($r in $computed.Rows) { $list += [ordered]@{ d = $r.D; from = $r.PrevD; t = $r.T; seg = $r.SegTime; v = $r.Vel; n = $r.Strokes; sr = $r.Sr; sl = $r.Sl; clean = [bool]$r.IsFree } }
  return ,$list
}

# The manager of the panel (only what the panel reads).
$mt = T 'SwimAnalysisManager'
$m = [System.Runtime.Serialization.FormatterServices]::GetUninitializedObject($mt)
[GC]::SuppressFinalize($m)
function UsePhases($race, $phases) {
  $mt.GetField('currentRace', $all).SetValue($m, (B $race))
  $mt.GetField('currentTiming', $all).SetValue($m, (B $timing))
  $mt.GetProperty('TechPhases', $all).GetSetMethod($true).Invoke($m, [object[]]@(,(B $phases)))
}
function Panel($p) {
  $d = $mt.GetMethod('BuildPanel', $all).Invoke($m, [object[]]@((B $p)))
  $vals = @()
  foreach ($g in (F $d 'Groups')) { foreach ($v in (F $g 'Values')) { $vals += [ordered]@{ g = [string](F $g 'Title'); l = [string](F $v 'Label'); t = [string](F $v 'Text') } } }
  $segs = @(); foreach ($sg in (F $d 'Segments')) { $segs += [ordered]@{ from = (F $sg 'From'); to = (F $sg 'To'); v = (F $sg 'Speed'); cmp = (F $sg 'Compare') } }
  $events = @(); foreach ($e in (F $d 'Events')) { $events += [string]$e.GetType().GetField('Label', $all).GetValue($e) }
  $lines = @(); foreach ($e in (F $d 'Lines')) { $lines += [string]$e.GetType().GetField('Label', $all).GetValue($e) }
  $measured = @(); foreach ($e in (F $d 'Measured')) { $measured += [string]$e.GetType().GetField('Label', $all).GetValue($e) }
  return [ordered]@{ values = $vals; segments = $segs; main = (F $d 'MainTime'); mainLabel = [string](F $d 'MainLabel'); events = $events; lines = $lines; measured = $measured; cmpLabel = [string](F $d 'CompareLabel'); speedTo = (F $d 'SpeedTo') }
}
function PanelValue($panel, $group, $label) { foreach ($v in $panel.values) { if ($v.g -eq $group -and $v.l -eq $label) { return $v.t } }; return $null }
function Pictures($name, $p, $moments) {
  if (-not $out) { return }
  $paint = $mt.GetMethod('PaintGroupDashboard', $all)
  foreach ($at in $moments) {
    $b = New-Object System.Drawing.Bitmap 1280, 720
    $g = [System.Drawing.Graphics]::FromImage($b)
    try {
      $paint.Invoke($m, [object[]]@($g.psobject.BaseObject, [System.Drawing.Size]::new(1280, 720), [long]($p.Origin + $at)))
      $b.Save([System.IO.Path]::Combine($out, ('swim-' + $name + '-' + $at + '.png')), [System.Drawing.Imaging.ImageFormat]::Png)
      Check $true ('the panel of ' + $name + ' drawn at ' + $at + ' ms')
    } catch { Check $false ('the panel of ' + $name + ' at ' + $at + ' ms: ' + (Cause $_.Exception)) }
    finally { $g.Dispose(); $b.Dispose() }
  }
}
function Save($name, $race, $c, $p, $eq, $eqc, $panel) {
  $body = [string]$tClient.GetMethod('Build').Invoke($null, [object[]]@((B $race), (B $c.Computed), (B $c.Phases), (B $timing), [long]0, (B $settings), 'demo.mp4', 'update', $null, $false, $null))
  Check (-not ($body -cmatch 'NaN|Infinity')) ($name + ': what the Sheet gets has only numbers')
  $eqPhases = $tTech.GetMethod('Compute').Invoke($null, [object[]]@((B $eq), (B $eqc), (B $timing)))
  $eqBody = [string]$tClient.GetMethod('Build').Invoke($null, [object[]]@((B $eq), (B $eqc), (B $eqPhases), (B $timing), [long]0, (B $settings), 'demo.mp4', 'update', $null, $false, $null))
  $s = $p.Swim
  $k = [ordered]@{ name = $name; pool = $s.Pool; final = $s.Final; dak = $s.Block.Dak; dakStrokes = $s.DakStrokes; dakTime = $s.DakTime; sr = $s.Block.Sr; sl = $s.Block.Sl
    vClean = $s.CleanSpeed; strokeMarks = $s.StrokeMarks; rows = (Rows $s.Computed); panel = $panel }
  $kj = $k | ConvertTo-Json -Depth 6 -Compress
  [System.IO.File]::WriteAllText([System.IO.Path]::Combine($dir, 'st_' + $name + '.json'), ('{"body":' + $body + ',"eq":' + $eqBody + ',"k":' + $kj + '}'), $utf8)
}

# The rows of a swim and of the race of 25 m made here: the same, value by value.
function SameAsRace($name, $s, $eqc) {
  $bad = @()
  $rs = @($s.Computed.Rows); $re = @($eqc.Rows)
  if ($rs.Count -ne 5 -or $re.Count -ne 5) { $bad += ('rows ' + $rs.Count + ' / ' + $re.Count) }
  for ($i = 0; $i -lt [Math]::Min($rs.Count, $re.Count); $i++) {
    foreach ($f in @('D', 'T', 'SegTime', 'Vel', 'Strokes', 'Sr', 'Sl', 'Dps')) { if (-not (Same $rs[$i].$f $re[$i].$f)) { $bad += ($rs[$i].D.ToString() + '.' + $f + ' ' + $rs[$i].$f + ' / ' + $re[$i].$f) } }
    if ([bool]$rs[$i].IsFree -ne [bool]$re[$i].IsFree) { $bad += ($rs[$i].D.ToString() + '.IsFree') }
  }
  Check ($bad.Count -eq 0) ($name + ': the 25 m as a race of 25 m in a pool of ' + $s.Pool + ' m, value by value' + $(if ($bad.Count) { ': ' + ($bad -join ', ') } else { '' }))
}
# The ΔΑΚ with the formula of the race: the strokes and the seconds in whole milliseconds from the 15 to the 25, per 10 m.
function DakOf($s) {
  $r15 = $s.Row(15); $r20 = $s.Row(20); $r25 = $s.Row(25)
  if ($null -eq $r15 -or $null -eq $r25 -or $null -eq $r25.T -or $null -eq $r20.Strokes -or $null -eq $r25.Strokes) { return $null }
  $ms = { param($x) [Math]::Floor($x * 1000 + 1e-6) / 1000 }
  return ($r20.Strokes + $r25.Strokes) + ((& $ms $r25.T) - (& $ms $r15.T))
}
function NextOffset($race, $phases, [long]$ts) {
  $callArgs = [object[]]@((B $race), (B $timing), (B $phases), $ts, $null)
  return $tTech.GetMethod('NextOffset').Invoke($null, $callArgs)
}

try {
  # ---- 1) A swim with a start in a pool of 25 m.
  $race = NewSwimRace 'dive' 25 'fs'
  $g = DiveSwim $race 10000 0
  $c = Compute $race
  $ps = @($c.Phases)
  Check ($ps.Count -eq 1 -and $ps[0].SwimTest -and $ps[0].Kind.ToString() -eq 'Start' -and $ps[0].TitleGreek -eq 'Κολύμβηση 1') ('one swim with a start: ' + $ps.Count + ' ' + $ps[0].TitleGreek)
  $p = $ps[0]; $s = $p.Swim
  Check ($null -ne $s -and (Near $s.Final 12.62 1e-9) -and $s.Pool -eq 25 -and -not $s.HeadAt25) ('its 25 m: ' + $s.Final + ' s, pool ' + $s.Pool)
  $eq = EqRace $race $p; $eqc = $tCalc.GetMethod('Compute').Invoke($null, [object[]]@((B $eq), (B $timing), $rounding))
  SameAsRace 'dive25' $s $eqc
  $clean = @($s.Computed.Rows | Where-Object { $null -ne $_.Sr } | ForEach-Object { $_.D })
  Check (($clean -join ',') -eq '20') ('the rate only in the clean swimming 15–20: ' + ($clean -join ','))
  $dak = DakOf $s
  Check ((Near $s.Block.Dak $dak 1e-9) -and (Near $s.DakTime 5.68 1e-9)) ('the ΔΑΚ with the formula of the race: ' + $s.Block.Dak + ' = ' + $dak + ' (' + $s.DakStrokes + ' strokes + ' + $s.DakTime + ' s)')
  Check ((Near $s.CleanSpeed $s.Row(20).Vel 1e-12) -and (Near $s.Block.Sr $s.Row(20).Sr 1e-9) -and (Near $s.Block.Sl $s.Row(20).Sl 1e-9)) ('the clean swimming of a pool of 25 m is its 15–20: ' + $s.CleanSpeed + ' m/s, ' + $s.Block.Sr + ', ' + $s.Block.Sl)
  # The values of the start as the technique analysis has them.
  Check ((Near $p.Reaction 0.18 1e-9) -and (Near $p.Block 0.70 1e-9) -and (Near $p.Entry 1.00 1e-9) -and $p.Kicks.Count -eq 5 -and (Near $p.Breakout 3.50 1e-9)) ('its start: reaction ' + $p.Reaction + ', release ' + $p.Block + ', entry ' + $p.Entry + ', ' + $p.Kicks.Count + ' kicks, breakout ' + $p.Breakout)
  Check ($null -eq $p.Value('in5') -and $null -ne $p.Value('t15')) ('a swim, not a start of a training: no −5, its 15 ' + $p.Value('t15'))
  # T: in a pool of 25 m after the 20 nothing (W is the touch); the 20 not marked yet, T before it is the 20.
  $n1 = NextOffset $race $c.Phases ([long](10000 + 11000))
  $t20 = @($race.Marks | Where-Object { $_.Type.ToString() -eq 'TechSplit' -and $_.Distance -eq 20 })[0]
  [void]$race.Marks.Remove($t20)
  $cNo20 = Compute $race
  $n0 = NextOffset $race $cNo20.Phases ([long](10000 + 9000))
  $race.Marks.Add($t20)
  Check ($null -eq $n1 -and $n0 -eq 20) ('T in a pool of 25 m: after the 20 ' + $(if ($null -eq $n1) { 'nothing' } else { $n1 }) + ', without the 20 before it ' + $n0)
  UsePhases $race $c.Phases
  $panel = Panel $p
  $pt = PanelValue $panel '25 Μ.' 'ΧΡΟΝΟΣ'; $pd = PanelValue $panel '25 Μ.' 'ΔΑΚ'; $psr = PanelValue $panel '25 Μ.' 'ΣΥΧΝΟΤΗΤΑ'; $psl = PanelValue $panel '25 Μ.' 'ΜΗΚΟΣ ΚΥΚΛΟΥ'
  Check ($pt -eq $s.Final.ToString('0.00', $inv) -and $pd -eq $s.Block.Dak.ToString('0.00', $inv) -and $psr -eq $s.Block.Sr.ToString('0.0', $inv) -and $psl -eq $s.Block.Sl.ToString('0.00', $inv)) ('the panel: the 25 m ' + $pt + ', ΔΑΚ ' + $pd + ', rate ' + $psr + ', length ' + $psl)
  Check ((Near $panel.main $s.Final 1e-9) -and $panel.segments.Count -eq 5 -and $panel.events -contains 'άγγιγμα') ('the panel ends at the touch (' + $panel.mainLabel + '), five segments, the touch on its line')
  $segOk = $true; $rws = @($s.Computed.Rows); for ($i = 0; $i -lt [Math]::Min(5, $panel.segments.Count); $i++) { if (-not (Near $panel.segments[$i].v $rws[$i].Vel 1e-9)) { $segOk = $false } }
  Check $segOk 'the segments of the panel at the speeds of the rows'
  foreach ($grp in @('ΕΚΚΙΝΗΣΗ', 'ΥΠΟΒΡΥΧΙΑ', 'ΑΠΟΣΤΑΣΕΙΣ', '25 Μ.')) { Check (@($panel.values | Where-Object { $_.g -eq $grp }).Count -gt 0) ('the group ' + $grp + ' on the panel') }
  Pictures 'dive25' $p @(1000, 6000, 12000, 13500)
  Save 'dive25' $race $c $p $eq $eqc $panel

  # ---- 2) The same swim in a pool of 50 m: the 25 m is the head there, the 20–25 clean swimming, T marks the 25.
  $race50 = NewSwimRace 'dive' 50 'fs'
  [void](DiveSwim $race50 10000 0)
  # The swimmer goes on after the 25 m: the strokes after it marked (C after W), as in a race of 50 m.
  [void](Mark $race50 'Stroke' (10000 + 12700) $null); [void](Mark $race50 'Stroke' (10000 + 13260) $null)
  $c50 = Compute $race50
  $p50 = @($c50.Phases)[0]; $s50 = $p50.Swim
  Check ($s50.Pool -eq 50 -and $s50.HeadAt25 -and (Near $s50.Final 12.62 1e-9)) ('a pool of 50 m: pool ' + $s50.Pool + ', the head at 25 ' + $s50.HeadAt25)
  Check ($s50.StrokeAfterMarked -and -not $s50.StrokeAfterEstimated -and $s50.StrokeMarks -eq 16) ('the stroke after the 25 m marked, the strokes of the swim ' + $s50.StrokeMarks + ' (to the 25)')
  $eq50 = EqRace $race50 $p50; $eqc50 = $tCalc.GetMethod('Compute').Invoke($null, [object[]]@((B $eq50), (B $timing), $rounding))
  SameAsRace 'dive50' $s50 $eqc50
  $clean50 = @($s50.Computed.Rows | Where-Object { $null -ne $_.Sr } | ForEach-Object { $_.D })
  Check (($clean50 -join ',') -eq '20,25') ('the rate in the clean swimming 15–25: ' + ($clean50 -join ','))
  $r20 = $s50.Row(20); $r25 = $s50.Row(25)
  $wSr = ($r20.Sr * $r20.SegTime + $r25.Sr * $r25.SegTime) / ($r20.SegTime + $r25.SegTime)
  $wV = 10.0 / ($r20.SegTime + $r25.SegTime)
  Check ((Near $s50.Block.Sr $wSr 1e-9) -and (Near $s50.CleanSpeed $wV 1e-12)) ('the clean swimming of a pool of 50 m: rate ' + $s50.Block.Sr + ' (weighted ' + $wSr + '), speed ' + $s50.CleanSpeed + ' (10 m / ' + ($r20.SegTime + $r25.SegTime) + ' s)')
  Check (Near $s50.Block.Dak (DakOf $s50) 1e-9) ('its ΔΑΚ with the same formula: ' + $s50.Block.Dak)
  $n50 = NextOffset $race50 $c50.Phases ([long](10000 + 11000)); $nAfter = NextOffset $race50 $c50.Phases ([long](10000 + 13000))
  Check ($n50 -eq 25 -and $null -eq $nAfter) ('T in a pool of 50 m: after the 20 the 25 (' + $n50 + '), after the end nothing')
  UsePhases $race50 $c50.Phases
  $panel50 = Panel $p50
  Check ($panel50.events -contains '25 m' -and (PanelValue $panel50 '25 Μ.' 'ΣΥΧΝΟΤΗΤΑ') -eq $s50.Block.Sr.ToString('0.0', $inv)) ('the panel of a pool of 50 m: the 25 m on its line, the rate ' + (PanelValue $panel50 '25 Μ.' 'ΣΥΧΝΟΤΗΤΑ'))
  Pictures 'dive50' $p50 @(12000)
  Save 'dive50' $race50 $c50 $p50 $eq50 $eqc50 $panel50
  # Without a stroke marked after the 25 m: one at the pace of the last cycle when it comes after the 25 (the 25 at 12.30, the last
  # stroke 11.98, a cycle 1.12 s: the next one 12.54), the same as a race with that stroke marked; none when the next one would be
  # before the 25 (the 25 at 12.62: no stroke marked there, the count stops at the last stroke, as in the race from the same marks).
  $raceE = NewSwimRace 'dive' 50 'fs'
  [void](DiveSwim $raceE 10000 0)
  $wcE = @($raceE.Marks | Where-Object { $_.Type.ToString() -eq 'WallContact' })[0]; $wcE.Timestamp = [long](10000 + 12300)
  $cE = Compute $raceE; $pE = @($cE.Phases)[0]; $sE = $pE.Swim
  $eqE = EqRace $raceE $pE; [void](Mark $eqE 'Stroke' (10000 + 12540) $null)
  $eqcE = $tCalc.GetMethod('Compute').Invoke($null, [object[]]@((B $eqE), (B $timing), $rounding))
  Check ($sE.StrokeAfterEstimated -and -not $sE.StrokeAfterMarked -and (Near $sE.Final 12.30 1e-9)) ('without the stroke after the 25 m: at the pace of the last cycle (' + $sE.StrokeAfterEstimated + ')')
  SameAsRace 'dive50 estimated' $sE $eqcE
  $raceN = NewSwimRace 'dive' 50 'fs'
  [void](DiveSwim $raceN 10000 0)
  $cN = Compute $raceN; $pN = @($cN.Phases)[0]; $sN = $pN.Swim
  $eqN = EqRace $raceN $pN; $eqcN = $tCalc.GetMethod('Compute').Invoke($null, [object[]]@((B $eqN), (B $timing), $rounding))
  Check (-not $sN.StrokeAfterEstimated -and -not $sN.StrokeAfterMarked) 'no stroke after the 25 m when the next one would be before it'
  SameAsRace 'dive50 without' $sN $eqcN
  Check ($s50.Row(25).Strokes -gt $sN.Row(25).Strokes) ('the 20–25 counts to the stroke after the 25 m: ' + $s50.Row(25).Strokes + ' strokes (to the last stroke ' + $sN.Row(25).Strokes + ')')

  # ---- 3) A swim from the water (butterfly): t = 0 at the push-off, the signal before it its reaction, no start.
  $raceP = NewSwimRace 'push' 25 'fly'
  $f = PushSwim $raceP 20000
  $cP = Compute $raceP
  $psP = @($cP.Phases)
  Check ($psP.Count -eq 1 -and $psP[0].Kind.ToString() -eq 'Turn' -and $psP[0].SwimTest -and $psP[0].Origin -eq $f.Timestamp) ('one swim from the water, from its push-off: ' + $psP.Count)
  $pP = $psP[0]; $sP = $pP.Swim
  Check ($sP.Push -and (Near $sP.Final 13.46 1e-9) -and (Near $pP.PushSignal -0.62 1e-9) -and (Near $pP.Value('pushReaction') 0.62 1e-9)) ('its 25 m ' + $sP.Final + ' s, its signal ' + $pP.PushSignal + ' s, its reaction ' + $pP.Value('pushReaction'))
  Check ($null -eq $pP.Value('in5') -and $null -eq $pP.Value('turnTime') -and $null -eq $pP.LastStroke -and -not $pP.Splits.ContainsKey(-5)) 'no approach and no turn in a swim from the water'
  $eqP = EqRace $raceP $pP; $eqcP = $tCalc.GetMethod('Compute').Invoke($null, [object[]]@((B $eqP), (B $timing), $rounding))
  SameAsRace 'push25' $sP $eqcP
  UsePhases $raceP $cP.Phases
  $panelP = Panel $pP
  Check (@($panelP.values | Where-Object { $_.g -eq 'ΕΚΚΙΝΗΣΗ' }).Count -eq 0 -and $panelP.mainLabel -like 'ΑΠΟΚΟΛΛΗΣΗ*') ('the panel from the water: no start, ' + $panelP.mainLabel)
  Check ($panelP.events -notcontains 'επαφή' -and $panelP.events -contains 'αποκόλληση' -and $panelP.events -contains '5 m' -and @($panelP.events | Where-Object { $_ -like '+*' }).Count -eq 0) ('the events of the swim from the water: its push-off, its distances without + (' + ($panelP.events -join ', ') + ')')
  Check ($panelP.lines -contains 'ΑΠΟΚΟΛΛΗΣΗ' -and $panelP.lines -notcontains 'ΕΠΑΦΗ' -and @($panelP.measured | Where-Object { $_ -like '+*' }).Count -eq 0) ('its chart from the push-off (' + ($panelP.lines -join ', ') + '; ' + ($panelP.measured -join ', ') + ')')
  Check ($mt.GetMethod('ClockLabelOf', $all).Invoke($null, [object[]]@((B $pP))) -eq 'ΑΠΟ ΤΗΝ ΑΠΟΚΟΛΛΗΣΗ' -and $mt.GetMethod('ClockLabelOf', $all).Invoke($null, [object[]]@((B $p))) -eq 'ΑΠΟ ΤΟ ΣΗΜΑ') 'the clock of a swim from the water counts from its push-off, of a swim with a start from its signal'
  Pictures 'push25' $pP @(12000)
  Save 'push25' $raceP $cP $pP $eqP $eqcP $panelP

  # ---- 4) Two swims of a video, the second compared with the first (SwimTestSnapshot); the best the fastest.
  $race2 = NewSwimRace 'dive' 25 'fs'
  [void](DiveSwim $race2 10000 0); [void](DiveSwim $race2 70000 0.3)
  $c2 = Compute $race2
  $ps2 = @($c2.Phases)
  Check ($ps2.Count -eq 2 -and $ps2[1].TitleGreek -eq 'Κολύμβηση 2' -and (Near $ps2[1].Swim.Final 12.92 1e-9)) ('two swims: ' + $ps2.Count + ', the second ' + $ps2[1].Swim.Final + ' s')
  $snap = $tSnap.GetMethod('Of').Invoke($null, [object[]]@((B $race2), (B $ps2[0])))
  Check ($null -ne $snap -and (Near $snap.Times[25] 12.62 1e-9) -and (Near $snap.Dak $ps2[0].Swim.Block.Dak 1e-4) -and (Near $snap.VClean $ps2[0].Swim.CleanSpeed 1e-4)) ('the comparison keeps the numbers of the first swim: 25 m ' + $snap.Times[25] + ', ΔΑΚ ' + $snap.Dak)
  # The name of the first swim in the list of the second: the same swimmer (the same analysis), with a name or before it has one;
  # a swim of another analysis without a name stays «Άλλος αθλητής».
  $lblNamed = [string]$tSnap.GetMethod('Label').Invoke((B $snap), [object[]]@((B $race2)))
  $race2.Athlete = ''; $race2.AthleteId = ''
  $snapU = $tSnap.GetMethod('Of').Invoke($null, [object[]]@((B $race2), (B $ps2[0])))
  $lblUnnamed = [string]$tSnap.GetMethod('Label').Invoke((B $snapU), [object[]]@((B $race2)))
  $sameU = [bool]$tSnap.GetMethod('SameAthlete').Invoke((B $snapU), [object[]]@((B $race2)))
  $other = $tSnap.GetMethod('Copy').Invoke((B $snapU), $null); $other.Key = 'another-analysis|' + $ps2[0].Id
  $lblOther = [string]$tSnap.GetMethod('Label').Invoke((B $other), [object[]]@((B $race2)))
  $race2.Athlete = 'Αθλητής Δείγμα'; $race2.AthleteId = '990101'
  Check ($lblNamed -eq 'Κολύμβηση 1' -and $lblUnnamed -eq 'Κολύμβηση 1' -and $sameU -and $lblOther -eq 'Άλλος αθλητής · Κολ. 1 (06.12)') ('the name of the comparison: ' + $lblNamed + ' / without a name ' + $lblUnnamed + ' / of another analysis ' + $lblOther)
  $dt = [System.Collections.Generic.Dictionary``2].MakeGenericType([string], $tSnap)
  $dict = [Activator]::CreateInstance($dt); $dict[$ps2[1].Id] = (B $snap); $race2.SwimTestCompare = $dict
  $c2 = Compute $race2
  $ps2 = @($c2.Phases)
  UsePhases $race2 $c2.Phases
  $best = $mt.GetMethod('BestPhase', $all).Invoke($m, [object[]]@([Enum]::Parse($tKind, 'Start')))
  Check ($null -ne $best -and $best.Id -eq $ps2[0].Id) 'the best swim is the fastest (its panel at the end of the video, its slides)'
  $panel2 = Panel $ps2[1]
  # (2.54.1) The comparison on the chart of the speed of the video, as in the report: the speed of each 5 m of the first swim dashed
  # on the same 5 m of the second, its name; nothing on the first (no comparison).
  $segs2 = @($panel2.segments); $badCmp = @()
  for ($i = 0; $i -lt $segs2.Count; $i++) { $want = $snap.Speeds[5 * ($i + 1)]; if (-not (Near $segs2[$i].cmp $want 1e-9)) { $badCmp += ('' + (5 * ($i + 1)) + ': ' + $segs2[$i].cmp + ' / ' + $want) } }
  $panel1 = Panel $ps2[0]
  Check ($segs2.Count -eq 5 -and $badCmp.Count -eq 0 -and $panel2.cmpLabel -eq 'Κολύμβηση 1' -and @($panel1.segments | Where-Object { $null -ne $_.cmp }).Count -eq 0 -and [string]::IsNullOrEmpty($panel1.cmpLabel)) ('the comparison on the chart of the speed of the video: ' + $segs2.Count + ' segments, ' + $panel2.cmpLabel + $(if ($badCmp.Count) { ', ' + ($badCmp -join '; ') } else { '' }))
  Pictures 'two25' $ps2[1] @(6000, 13500)
  $eq2 = EqRace $race2 $ps2[1]; $eqc2 = $tCalc.GetMethod('Compute').Invoke($null, [object[]]@((B $eq2), (B $timing), $rounding))
  SameAsRace 'two25' $ps2[1].Swim $eqc2
  Save 'two25' $race2 $c2 $ps2[1] $eq2 $eqc2 $panel2
  $sent = [System.IO.File]::ReadAllText([System.IO.Path]::Combine($dir, 'st_two25.json'), $utf8)
  Check ($sent.Contains('"swimCompare"') -and $sent.Contains('"swimTest":"dive"')) 'the Sheet gets the comparison of the second swim and the kind of the video'
  # The other way round: the first swim compared with the second (slower), the values of the comparison under its dashes; pictures.
  $snapB = $tSnap.GetMethod('Of').Invoke($null, [object[]]@((B $race2), (B $ps2[1])))
  $dictB = [Activator]::CreateInstance($dt); $dictB[$ps2[1].Id] = (B $snap); $dictB[$ps2[0].Id] = (B $snapB); $race2.SwimTestCompare = $dictB
  $c2b = Compute $race2
  UsePhases $race2 $c2b.Phases
  $panelB = Panel @($c2b.Phases)[0]
  Check (@($panelB.segments | Where-Object { $null -ne $_.cmp }).Count -eq 5 -and $panelB.cmpLabel -eq 'Κολύμβηση 2') ('the first swim compared with the second: ' + @($panelB.segments | Where-Object { $null -ne $_.cmp }).Count + ' segments, ' + $panelB.cmpLabel)
  Pictures 'two25b' @($c2b.Phases)[0] @(6000, 13500)

  # ---- 6) (2.55.0) A swim with the motion sensor: the line of the speed is the sensor's, with its band and its «±», and the group of
  # its values on the panel; a FICTIONAL sensor given for the first swim (the speed of the hips on the time of its marks). Without
  # it the panel is as before.
  $tImu = T 'SwimImuAnalysis'; $tSSwim = T 'SwimSensorSwim'; $tTrack = T 'SwimSensorTrack'
  UsePhases $race $c.Phases
  $ts = New-Object 'System.Collections.Generic.List[double]'; $vs = New-Object 'System.Collections.Generic.List[double]'
  $sg = New-Object 'System.Collections.Generic.List[double]'; $rl = New-Object 'System.Collections.Generic.List[double]'
  $means = @(@(4.04, 2.07), @(6.94, 1.72), @(9.74, 1.79), @(12.62, 1.74))
  for ($i = -100; $i -le 1400; $i++) {
    $t = $i / 100.0; $v = 0.0; $r = 0.0
    if ($t -ge 0.18 -and $t -lt 0.70) { $x = ($t - 0.18) / 0.52; $v = 4.5 * $x * $x * (3 - 2 * $x) }
    elseif ($t -ge 0.70 -and $t -lt 1.00) { $v = 4.5 }
    elseif ($t -ge 1.00 -and $t -lt 3.50) { $v = 2.1 + 2.4 * [Math]::Exp(-($t - 1.0) / 0.55); if ($t -gt 1.3) { $v += 0.15 * [Math]::Sin(2 * [Math]::PI * 2.5 * ($t - 1.3)) } }
    elseif ($t -ge 3.50 -and $t -le 12.62) {
      $base = 1.74; foreach ($mm in $means) { if ($t -le $mm[0]) { $base = $mm[1]; break } }
      $v = $base + 0.17 * [Math]::Sin(2 * [Math]::PI * ($t - 3.58) / 0.56)
      $ph = [Math]::Sin([Math]::PI * ($t - 3.58) / 0.56); $r = if ($ph -gt 0) { 38 * $ph } else { 33 * $ph }
    }
    elseif ($t -gt 12.62) { $v = 1.6 * [Math]::Exp(-($t - 12.62) / 0.1) }
    $ts.Add($t); $vs.Add($v); $sg.Add($(if ($t -lt 1.62) { 0.08 } else { 0.05 })); $rl.Add($r)
  }
  $an = [Activator]::CreateInstance($tImu)
  $an.T = $ts.ToArray(); $an.Speed = $vs.ToArray(); $an.SpeedSigma = $sg.ToArray(); $an.Roll = $rl.ToArray()
  $an.Motion = 0.18; $an.Release = 0.70; $an.Entry = 1.00; $an.Touch = 12.62; $an.SpeedError = 0.05
  $an.RollLeft = 38.0; $an.RollRight = 33.0; $an.SpeedVariation = 9.4; $an.MaxSpeed = 4.5
  # (2.55.7) Tied to the distances of the video: its speed known (without them the line of the video stays, below).
  $an.SpeedKnown = $true
  for ($k = 0; $k -lt 16; $k++) { $an.Strokes.Add(3.58 + 0.56 * $k) }
  $sw = [Activator]::CreateInstance($tSSwim); $sw.Analysis = (B $an); $sw.Offset = 0.0; $sw.AlignedBy = 'entry'; $sw.Distances = 5
  $tTrack.GetMethod('Give').Invoke($null, [object[]]@('', $p.Id, (B $sw)))
  $panelS = Panel $p
  $sMax = PanelValue $panelS 'ΑΙΣΘΗΤΗΡΑΣ' 'ΜΕΓΙΣΤΗ'; $sRoll = PanelValue $panelS 'ΑΙΣΘΗΤΗΡΑΣ' 'ΡΟΛΑΡΙΣΜΑ Α/Δ'; $sAcc = PanelValue $panelS 'ΑΙΣΘΗΤΗΡΑΣ' 'ΑΚΡΙΒΕΙΑ ±'; $sVar = PanelValue $panelS 'ΑΙΣΘΗΤΗΡΑΣ' 'ΔΙΑΚΥΜΑΝΣΗ'
  $tSame = (PanelValue $panelS '25 Μ.' 'ΧΡΟΝΟΣ') -eq $s.Final.ToString('0.00', $inv) -and $panelS.segments.Count -eq 5
  Check ($sMax -eq '4.50' -and $sRoll -eq '38/33' -and $sAcc -eq '0.05' -and $sVar -eq '9' -and $tSame) ('the panel with the sensor: its group (highest ' + $sMax + ' m/s, roll ' + $sRoll + '°, variation ' + $sVar + ' %, ±' + $sAcc + ' m/s), the 25 m and the segments of the video kept')
  Pictures 'dive25sensor' $p @(6000, 13500)
  # (2.55.7) The sensor not tied to distances of the video (no click): its speed not known, the panel as without it.
  $an.SpeedKnown = $false
  $panelU = Panel $p
  Check (@($panelU.values | Where-Object { $_.g -eq 'ΑΙΣΘΗΤΗΡΑΣ' }).Count -eq 0 -and $panelU.segments.Count -eq 5) 'the sensor without distances of the video: no group of it, the line and the segments of the video'
  $tTrack.GetMethod('Give').Invoke($null, [object[]]@('', $p.Id, $null))
  $panelN = Panel $p
  Check (@($panelN.values | Where-Object { $_.g -eq 'ΑΙΣΘΗΤΗΡΑΣ' }).Count -eq 0) 'without the sensor the panel has no group of it'

  # ---- (2.55.7) A start of the technique analysis (training, not a swim of 25 m) with the motion sensor tied to the head at 5/10/15:
  # the group of the sensor on its panel, its line to the 15 m (after it the speed is not known); a start of a race never. FICTIONAL.
  $raceT = NewSwimRace $null 25 'fs'
  $o = 3000
  $gT = Mark $raceT 'Signal' $o $null
  [void](Mark $raceT 'Reaction' ($o + 180) $null); [void](Mark $raceT 'FeetOff' ($o + 700) $null); [void](Mark $raceT 'Entry' ($o + 1000) $null)
  foreach ($k in @(1300, 1700, 2100, 2500, 2900)) { [void](Mark $raceT 'Kick' ($o + $k) $null) }
  [void](Mark $raceT 'Breakout' ($o + 3500) $null)
  for ($s2 = 3580; $s2 -le 7500; $s2 += 560) { [void](Mark $raceT 'Stroke' ($o + $s2) $null) }
  [void](Mark $raceT 'TechSplit' ($o + 1620) 5); [void](Mark $raceT 'TechSplit' ($o + 4040) 10); [void](Mark $raceT 'TechSplit' ($o + 6940) 15)
  $cT = Compute $raceT
  $pT = @(@($cT.Phases) | Where-Object { "$($_.Kind)" -eq 'Start' })[0]
  UsePhases $raceT $cT.Phases
  $anT = [Activator]::CreateInstance($tImu)
  $tsT = New-Object 'System.Collections.Generic.List[double]'; $vsT = New-Object 'System.Collections.Generic.List[double]'; $sgT = New-Object 'System.Collections.Generic.List[double]'; $rlT = New-Object 'System.Collections.Generic.List[double]'
  for ($i = -100; $i -le 900; $i++) {
    $t = $i / 100.0; $v = 0.0
    if ($t -ge 0.18 -and $t -lt 0.70) { $x = ($t - 0.18) / 0.52; $v = 4.4 * $x * $x * (3 - 2 * $x) } elseif ($t -ge 0.70 -and $t -lt 1.00) { $v = 4.4 } elseif ($t -ge 1.00) { $v = 1.9 + 2.5 * [Math]::Exp(-($t - 1.0) / 0.6) }
    $tsT.Add($t); $vsT.Add($v); $sgT.Add(0.04); $rlT.Add($(if ($t -gt 3.58) { 36 * [Math]::Sin([Math]::PI * ($t - 3.58) / 0.56) } else { 0 }))
  }
  $anT.T = $tsT.ToArray(); $anT.Speed = $vsT.ToArray(); $anT.SpeedSigma = $sgT.ToArray(); $anT.Roll = $rlT.ToArray()
  $anT.Motion = 0.18; $anT.Release = 0.70; $anT.Entry = 1.00; $anT.SpeedError = 0.04; $anT.RollLeft = 36.0; $anT.RollRight = 34.0; $anT.SpeedVariation = 8.0; $anT.MaxSpeed = 4.4
  for ($k = 0; $k -lt 8; $k++) { $anT.Strokes.Add(3.58 + 0.56 * $k) }
  $anT.SpeedKnown = $true; $anT.KnownTo = 6.94
  $swT = [Activator]::CreateInstance($tSSwim); $swT.Analysis = (B $anT); $swT.Offset = 0.0; $swT.AlignedBy = 'horn'; $swT.Distances = 3
  $tTrack.GetMethod('Give').Invoke($null, [object[]]@('', $pT.Id, (B $swT)))
  $panelT = Panel $pT
  $tMax = PanelValue $panelT 'ΑΙΣΘΗΤΗΡΑΣ' 'ΜΕΓΙΣΤΗ'
  Check ($null -ne $pT -and $pT.Attempt -gt 0 -and -not $pT.SwimTest -and $tMax -eq '4.40' -and (Near $panelT.speedTo 6.94 1e-6)) ('a start of the technique analysis with the sensor: its group (highest ' + $tMax + ' m/s), its line to the 15 m (' + $panelT.speedTo + ' s)')
  $anT.SpeedKnown = $false
  $panelT0 = Panel $pT
  Check (@($panelT0.values | Where-Object { $_.g -eq 'ΑΙΣΘΗΤΗΡΑΣ' }).Count -eq 0) 'the start before its clicks: no group of the sensor (its speed not known)'
  $anT.SpeedKnown = $true
  $pT.Attempt = 0
  $panelR = Panel $pT
  Check (@($panelR.values | Where-Object { $_.g -eq 'ΑΙΣΘΗΤΗΡΑΣ' }).Count -eq 0) 'a start of a race (attempt 0): never the sensor'
  $pT.Attempt = 1
  Pictures 'start-sensor' $pT @(2000, 6000)
  $tTrack.GetMethod('Give').Invoke($null, [object[]]@('', $pT.Id, $null))
} catch {
  Check $false ('the swims: ' + (Cause $_.Exception))
}

if ($fails -gt 0) { Write-Output ('FAILED: ' + $fails + ' checks'); exit 1 }
Write-Output 'st_ci ok: the swims of 25 m measured as the race analysis, their panel and what the Sheet gets'
