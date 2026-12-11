# mv_ci.ps1: the CI check of the motion sensor of Kinovea Swim 2.55.0 (Movesense Flash): its recording format (SBEM) read from the
# real test files of Movesense's tools (fixtures, MIT; the same numbers as their sbem2json, value by value), a log cut in the middle,
# the anchor of the sensor's clock to the time of day; and the conversation with a FICTIONAL sensor over the GATT SensorData Protocol
# (GSP): who it is, its battery, a recording started (the time of day, acc + gyro at 208 Hz, /Time/Detailed, logging) and stopped
# (ready, a restart), its logbook, a log fetched in packets out of order back whole, a log with a lost packet refused; and (2.55.0)
# a whole attempt with a fictional sensor that restarts to close its log (the link drops, it is connected again, its last log saved
# whole) and one that does not come back after its restart. (2.55.4) A fetch whose link drops in the middle ends at once (not after
# its pause) and is fetched again on a link made again, what came kept; one that stalls the same; a log whose end was not heard but
# whose bytes all came is whole; one that never comes whole is given up after its tries; the videos of the cameras wait meanwhile.
# Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
#   powershell -File mv_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls> -fx <folder of the fixtures>
param([string]$sm, [string]$bin, [string]$fx)
$ErrorActionPreference = 'Stop'
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path; $fx = (Resolve-Path $fx).Path
$script:resolving = $false
[System.AppDomain]::CurrentDomain.add_AssemblyResolve({ param($s, $e)
  $n = $e.Name.Split(',')[0]
  if ($script:resolving -or $n.EndsWith('.resources')) { return $null }
  $p = [System.IO.Path]::Combine($bin, $n + '.dll')
  if (-not [System.IO.File]::Exists($p)) { return $null }
  $script:resolving = $true
  try { return [System.Reflection.Assembly]::LoadFrom($p) } finally { $script:resolving = $false } })
$a = [System.Reflection.Assembly]::LoadFrom($sm)
$camPath = [System.IO.Path]::Combine($bin, 'Kinovea.Camera.dll')
$cam = [System.Reflection.Assembly]::LoadFrom($camPath)
$json = [System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Newtonsoft.Json.dll'))
$tSbem = $a.GetType('Kinovea.ScreenManager.SwimSbem', $true)
$tGsp = $a.GetType('Kinovea.ScreenManager.SwimGsp', $true)
$tMs = $a.GetType('Kinovea.ScreenManager.SwimMovesense', $true)
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
function Cause($e) { $x = $e; while ($null -ne $x.InnerException) { $x = $x.InnerException }; return ($x.GetType().Name + ': ' + $x.Message) }
$jparse = $json.GetType('Newtonsoft.Json.Linq.JObject', $true).GetMethod('Parse', [Type[]]@([string]))

try {
  # ---- 1) The IMU9 log of Movesense's tools: 39 chunks of 4 samples, as sbem2json reads them.
  $bytes = [System.IO.File]::ReadAllBytes([System.IO.Path]::Combine($fx, 'imu9-prefix.sbem'))
  $rec = $tSbem.GetMethod('Decode').Invoke($null, [object[]]@(,$bytes))
  $exp = $jparse.Invoke($null, [object[]]@([System.IO.File]::ReadAllText([System.IO.Path]::Combine($fx, 'imu9-prefix.expected.json'))))
  $samples = $exp['Samples']
  $sets = [ordered]@{ ArrayAcc = $rec.Acc; ArrayGyro = $rec.Gyro; ArrayMagn = $rec.Magn }
  $bad = New-Object System.Collections.Generic.List[string]; $k = 0; $nChunks = 0
  for ($c = 0; $c -lt $samples.Count; $c++) {
    $m = $samples[$c]['MeasIMU9']
    if ($null -eq $m) { continue }
    $nChunks++
    $ts = [double]$m['MeasIMU9']['Timestamp']
    if ([Math]::Abs($rec.Time[$k] - $ts / 1000.0) -gt 1e-9) { $bad.Add('time ' + $k) }
    $n = $m['ArrayAcc'][0]['x'].Count
    for ($i = 0; $i -lt $n; $i++) {
      foreach ($key in $sets.Keys) {
        $arr = $m[$key][0]; $mine = $sets[$key]
        for ($ax = 0; $ax -lt 3; $ax++) {
          $want = [double]$arr[@('x', 'y', 'z')[$ax]][$i]
          $got = [double]$mine[3 * ($k + $i) + $ax]
          if ([Math]::Abs($want - $got) -gt 1e-6 -and $bad.Count -lt 5) { $bad.Add($key + ' ' + ($k + $i) + '.' + $ax + ': ' + $got + ' / ' + $want) }
        }
      }
    }
    $k += $n
  }
  Check ($nChunks -eq 39 -and $rec.Count -eq 156 -and $bad.Count -eq 0 -and $rec.Stream -eq 'MeasIMU9') ('the IMU9 log of Movesense''s tools: ' + $rec.Count + ' samples of ' + $nChunks + ' chunks, acc, gyro and magn as sbem2json' + $(if ($bad.Count) { ', ' + ($bad -join '; ') } else { '' }))
  $rate = $rec.Rate
  Check ($rate -gt 48 -and $rate -lt 56) ('its rate from the times of its chunks: ' + [Math]::Round($rate, 1) + ' Hz (IMU9/52)')
  # The time of each sample between the timestamps of two chunks: rising, no step longer than a chunk.
  $steps = @(); for ($i = 1; $i -lt $rec.Count; $i++) { $steps += ($rec.Time[$i] - $rec.Time[$i - 1]) }
  Check (@($steps | Where-Object { $_ -le 0 -or $_ -gt 0.1 }).Count -eq 0) 'the times of the samples rise, each between the timestamps of its chunk'

  # ---- 2) The ECG log: no motion, the anchor of the clock to the time of day.
  $ecg = [System.IO.File]::ReadAllBytes([System.IO.Path]::Combine($fx, 'ecg-flash-log.sbem'))
  $rec2 = $tSbem.GetMethod('Decode').Invoke($null, [object[]]@(,$ecg))
  $an = @($rec2.Anchors)
  Check ($rec2.Count -eq 0 -and $an.Count -eq 1 -and $an[0].Key -eq 24583 -and $an[0].Value -eq 1787165109516000) ('the ECG log: no motion, the time of day of the clock of the sensor (' + $(if ($an.Count) { '' + $an[0].Key + ' ms = ' + $an[0].Value + ' µs' } else { 'none' }) + ')')
  $utc = $rec2.UtcOf(25.583)
  Check ($utc -eq 1787165110516000) ('a time of the sensor to the time of day: 25.583 s → ' + $utc)

  # ---- 3) A log cut in the middle (a download with a hole): what came before is read, the rest is said.
  $cut = [byte[]]::new(4000); [Array]::Copy($bytes, $cut, 4000)
  $rec3 = $tSbem.GetMethod('Decode').Invoke($null, [object[]]@(,$cut))
  Check ($rec3.Count -gt 0 -and $rec3.Count -lt 156 -and @($rec3.Warnings | Where-Object { "$_" -like 'truncated*' }).Count -eq 1) ('a log cut at 4000 bytes: ' + $rec3.Count + ' samples, «' + ($rec3.Warnings -join '; ') + '»')

  # ---- 4) A fictional sensor over GSP.
  Add-Type -ReferencedAssemblies @($sm, $camPath, 'System.Core') -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
public class FakeMovesense : Kinovea.ScreenManager.ISwimSensorDevice
{
    public bool Connected = true;
    public bool IsConnected { get { return Connected; } }
    public string Name { get { return "Movesense 990000000001"; } }
    public bool Reboots;
    public bool NeverBack;
    public bool Rebooted;
    public int Connects;
    DateTime backAt = DateTime.MinValue;
    public Task<string> ConnectAsync(CancellationToken token)
    {
        Connects++;
        if (NeverBack && Rebooted) return Task.FromResult("Unreachable (never back)");
        if (DateTime.UtcNow < backAt) return Task.FromResult("Unreachable");
        Connected = true;
        return Task.FromResult((string)null);
    }
    public void Disconnect() { Connected = false; }
    public event Action<byte[]> Notified;
    public byte[] Log;
    public int State = 2;
    public bool DropOne;
    public List<string> Seen = new List<string>();
    public long UtcMicros;
    public string Config = "";
    public int Mode = -1;
    public int LogbookMiss;
    public bool LogbookContinue;
    public bool Strict403;
    public bool Empty;
    public int Cleared;
    // (2.55.4) A link that drops in the middle of a fetch (DropTimes fetches, at DropAtOffset), one that stops sending and stays
    // (StallTimes fetches, at StallAtOffset), a fetch without its end, the fetches and whether the videos waited during them.
    public int DropAtOffset = -1;
    public int DropTimes;
    public int StallAtOffset = -1;
    public int StallTimes;
    public bool NoEnd;
    public int Fetches;
    // (2.56.0) The first SlowFetches fetches slow (a packet every SlowPauseMs: 0.8 kB/s, as at the pool on 11.12.2026).
    public int SlowFetches;
    public int SlowPauseMs = 300;
    public bool HoldSeen;
    public bool FreeSeen;
    public Task<bool> WriteAsync(byte[] data)
    {
        if (!Connected) return Task.FromResult(false);
        byte code = data[0], rf = data[1];
        byte[] body = data.Skip(2).ToArray();
        lock (Seen) Seen.Add(code.ToString());
        Task.Run(delegate { Thread.Sleep(5); Respond(code, rf, body); });
        return Task.FromResult(true);
    }
    void Send(params byte[][] parts)
    {
        List<byte> b = new List<byte>();
        foreach (byte[] p in parts) b.AddRange(p);
        Action<byte[]> h = Notified;
        if (h != null) h(b.ToArray());
    }
    static byte[] Ok(byte rf) { return new byte[] { 1, rf, 200, 0 }; }
    void Respond(byte code, byte rf, byte[] body)
    {
        switch (code)
        {
            case 0:
                Send(new byte[] { 1, rf, 1 }, Encoding.UTF8.GetBytes("990000000001\0Movesense\0AA:BB\0Flash\0" + "2.3.1\0"));
                break;
            case 4:
                string path = Encoding.UTF8.GetString(body).TrimEnd('\0');
                if (path == "/Mem/DataLogger/State") Send(Ok(rf), new byte[] { (byte)State });
                else if (path == "/System/Energy/Level") Send(Ok(rf), new byte[] { 91 });
                else if (path == "/Mem/Logbook/entries")
                {
                    // (2.55.3) An answer that does not come; a logbook emptied; one too long for one answer (status 100, its first part).
                    if (LogbookMiss > 0) { LogbookMiss--; break; }
                    if (Empty) { Send(Ok(rf), new byte[] { 0 }); break; }
                    if (LogbookContinue)
                    {
                        List<byte> part = new List<byte> { 1 };
                        part.AddRange(BitConverter.GetBytes((uint)2)); part.AddRange(BitConverter.GetBytes((uint)100)); part.AddRange(BitConverter.GetBytes((ulong)512));
                        Send(new byte[] { 1, rf, 100, 0 }, part.ToArray());
                        break;
                    }
                    List<byte> e = new List<byte> { 2 };
                    e.AddRange(BitConverter.GetBytes((uint)2)); e.AddRange(BitConverter.GetBytes((uint)100)); e.AddRange(BitConverter.GetBytes((ulong)512));
                    e.AddRange(BitConverter.GetBytes((uint)3)); e.AddRange(BitConverter.GetBytes((uint)200)); e.AddRange(BitConverter.GetBytes((ulong)Log.Length));
                    Send(Ok(rf), e.ToArray());
                }
                else Send(new byte[] { 1, rf, 0x94, 1 });
                break;
            case 6: Config = Encoding.UTF8.GetString(body); Send(Ok(rf)); break;
            case 7:
                Mode = body[0];
                // A sensor that restarts drops the link before its answer and is back about 2 s later, its log closed.
                if (Reboots) { Connected = false; Rebooted = true; State = 2; backAt = DateTime.UtcNow.AddSeconds(2.2); }
                else Send(new byte[] { 1, rf, 202, 0 });
                break;
            case 5: Cleared++; Empty = true; LogbookContinue = false; Send(Ok(rf)); break;
            case 8: UtcMicros = BitConverter.ToInt64(body, 0); Send(Ok(rf)); break;
            case 9:
                // (2.55.3) As the real sensor: a logger stopped already refuses to stop (403).
                if (Strict403 && body[0] == 2 && State == 2) { Send(new byte[] { 1, rf, 0x93, 1 }); break; }
                State = body[0]; Send(Ok(rf)); break;
            case 3:
                uint id = BitConverter.ToUInt32(body, 0);
                if (id != 3) { Send(new byte[] { 1, rf, 0x94, 1 }); break; }
                Fetches++;
                if (Kinovea.Camera.MotionSensors.Downloading) HoldSeen = true; else FreeSeen = true;
                Send(Ok(rf));
                List<int> offsets = new List<int>();
                for (int o = 0; o < Log.Length; o += 240) offsets.Add(o);
                // Out of order: the second packet after the third.
                if (offsets.Count > 3) { int t = offsets[1]; offsets[1] = offsets[2]; offsets[2] = t; }
                int mine = Fetches;
                foreach (int o in offsets)
                {
                    if (mine <= SlowFetches) { Thread.Sleep(SlowPauseMs); if (!Connected || Fetches != mine) return; }
                    if (DropOne && o == 480) continue;
                    if (DropTimes > 0 && DropAtOffset >= 0 && o >= DropAtOffset) { DropTimes--; Connected = false; return; }
                    if (StallTimes > 0 && StallAtOffset >= 0 && o >= StallAtOffset) { StallTimes--; return; }
                    int n = Math.Min(240, Log.Length - o);
                    byte[] part = new byte[n]; Array.Copy(Log, o, part, 0, n);
                    Send(new byte[] { 2, rf }, BitConverter.GetBytes((uint)o), part);
                }
                if (NoEnd) break;
                Send(new byte[] { 2, rf }, BitConverter.GetBytes((uint)Log.Length));
                Send(new byte[] { 2, rf }, BitConverter.GetBytes((uint)Log.Length));
                break;
        }
    }
}
'@
  $fake = New-Object FakeMovesense
  $fake.Log = $bytes
  $ms = [Activator]::CreateInstance($tMs, [object[]]@($fake.psobject.BaseObject))
  $none = [System.Threading.CancellationToken]::None
  $hello = $ms.HelloAsync($none).Result
  Check ($null -ne $hello -and $hello.Serial -eq '990000000001' -and $hello.App -eq 'Flash' -and $hello.AppVersion -eq '2.3.1') ('who the sensor is: ' + $(if ($hello) { $hello.Serial + ' · ' + $hello.Product + ' · ' + $hello.App + ' ' + $hello.AppVersion } else { 'no answer' }))
  $batt = $ms.BatteryAsync($none).Result
  Check ($batt -eq 91) ('its battery: ' + $batt + ' %')
  $before = [DateTime]::UtcNow
  $start = $ms.StartAsync(208, $before, $none).Result
  $us = ($before - [DateTime]::new(1970, 1, 1, 0, 0, 0, [DateTimeKind]::Utc)).Ticks / 10
  Check ($null -eq $start -and $fake.State -eq 3 -and $fake.Config -eq "/Meas/IMU6/208`0/Time/Detailed`0" -and [Math]::Abs($fake.UtcMicros - $us) -lt 2) ('a recording started: the time of day, «' + $fake.Config.Replace("`0", ' ') + '», logging (state ' + $fake.State + ')' + $(if ($start) { ', ' + $start } else { '' }))
  $state = $ms.StateAsync($none).Result
  $stop = $ms.StopAsync($true, $none).Result
  Check ($state -eq 3 -and $null -eq $stop -and $fake.State -eq 2 -and $fake.Mode -eq 5) ('stopped: ready (' + $fake.State + ') and a restart that closes the log (mode ' + $fake.Mode + ')' + $(if ($stop) { ', ' + $stop } else { '' }))
  $entries = @($ms.EntriesAsync($none).Result)
  Check ($entries.Count -eq 2 -and $entries[1].Id -eq 3 -and $entries[1].Size -eq $bytes.Length) ('its logbook: ' + $entries.Count + ' logs, the last ' + $entries[1].Id + ' of ' + $entries[1].Size + ' bytes')
  $got = $ms.FetchAsync(3, $null, [TimeSpan]::FromSeconds(2), $none).Result
  $same = $null -ne $got -and $got.Length -eq $bytes.Length -and [Convert]::ToBase64String($got) -eq [Convert]::ToBase64String($bytes)
  Check $same ('the last log fetched in packets of 240 bytes, out of order: ' + $(if ($got) { '' + $got.Length + ' bytes, the same as the file' } else { 'nothing' }))
  if ($same) {
    $rec4 = $tSbem.GetMethod('Decode').Invoke($null, [object[]]@(,$got))
    Check ($rec4.Count -eq 156) ('and read: ' + $rec4.Count + ' samples')
  }
  $fake.DropOne = $true
  $lost = $ms.FetchAsync(3, $null, [TimeSpan]::FromSeconds(2), $none).Result
  Check ($null -eq $lost) 'a log with a lost packet is not taken (fetched again)'
  $missing = $ms.FetchAsync(9, $null, [TimeSpan]::FromSeconds(2), $none).Result
  Check ($null -eq $missing) 'a log the sensor does not have: nothing'
  Write-Output ('commands: ' + ($fake.Seen -join ' '))

  # ---- 5) An attempt: a fictional sensor connected, recording, then stopped; it restarts to close its log (the link drops), is
  # connected again (the first try too early) and its last log is saved whole. And a sensor that does not come back.
  $tSession = $a.GetType('Kinovea.ScreenManager.SwimSensorSession', $true)
  $dev = New-Object FakeMovesense
  $dev.Log = $bytes; $dev.Reboots = $true; $dev.Connected = $false
  $session = [Activator]::CreateInstance($tSession, [object[]]@($dev.psobject.BaseObject))
  $session.RestartPause = [TimeSpan]::FromMilliseconds(300)
  $session.ConnectWait = [TimeSpan]::FromSeconds(5)
  $c = $session.ConnectAsync($none).Result
  Check ($c -and "$($session.Stage)" -eq 'Ready' -and $session.Battery -eq 91 -and $session.Hello.Serial -eq '990000000001') ('the sensor of an attempt connected (' + $session.Stage + ', battery ' + $session.Battery + ')')
  $s = $session.StartAsync($none).Result
  Check ($s -and "$($session.Stage)" -eq 'Recording' -and $dev.State -eq 3 -and $dev.Config -eq "/Meas/IMU6/208`0/Time/Detailed`0") ('recording (' + $session.Stage + ', state ' + $dev.State + ')')
  $dir = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'mv_ci_attempt')
  $out = [System.IO.Path]::Combine($dir, 'attempt.sbem')
  if ([System.IO.File]::Exists($out)) { [System.IO.File]::Delete($out) }
  $t0 = [DateTime]::UtcNow
  $r = $session.StopAsync($out, $none).Result
  $secs = ([DateTime]::UtcNow - $t0).TotalSeconds
  $saved = [System.IO.File]::Exists($out) -and [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($out)) -eq [Convert]::ToBase64String($bytes)
  $notes = @($session.Notes)
  Check ($r.Ok -and $saved -and $dev.Mode -eq 5 -and $dev.Connects -ge 3 -and "$($session.Stage)" -eq 'Done' -and @($notes | Where-Object { "$_" -like 'connected at attempt 2*' }).Count -eq 1 -and $session.Downloaded -eq $bytes.Length) ('the end of the attempt in ' + [Math]::Round($secs, 1) + ' s: ' + $session.Stage + ', ' + $dev.Connects + ' connections, ' + $session.Downloaded + ' / ' + $session.ToDownload + ' bytes · ' + ($notes -join '; '))
  $dev2 = New-Object FakeMovesense
  $dev2.Log = $bytes; $dev2.Reboots = $true; $dev2.NeverBack = $true
  $session2 = [Activator]::CreateInstance($tSession, [object[]]@($dev2.psobject.BaseObject))
  $session2.RestartPause = [TimeSpan]::FromMilliseconds(300)
  $session2.ConnectWait = [TimeSpan]::FromSeconds(2)
  $null = $session2.StartAsync($none).Result
  $out2 = [System.IO.Path]::Combine($dir, 'lost.sbem')
  $r2 = $session2.StopAsync($out2, $none).Result
  Check (-not $r2.Ok -and $null -ne $r2.Problem -and "$($session2.Stage)" -eq 'Failed' -and -not [System.IO.File]::Exists($out2)) ('a sensor that does not come back after its restart: ' + $session2.Stage + ', nothing saved · ' + (@($session2.Notes) -join '; '))

  # ---- 6) (2.55.3) The logbook after the stop. At the pool its first answer after the restart did not come whole («δεν έδωσε τις
  # καταγραφές του», 5 logs on the sensor) and the next start was refused («stop 403»). Now: asked again when it does not come; a
  # logbook too long for one answer (status 100) is not used (its last log would be an older one) and leaves nothing «on»; a logger
  # stopped already is no reason not to start; the logbook is emptied when nothing on it is waited for (before a recording only a long one).
  $flags = [System.Reflection.BindingFlags]'NonPublic,Instance'
  $dev3 = New-Object FakeMovesense
  $dev3.Log = $bytes; $dev3.Reboots = $true; $dev3.Connected = $false; $dev3.Strict403 = $true; $dev3.LogbookMiss = 1
  $session3 = [Activator]::CreateInstance($tSession, [object[]]@($dev3.psobject.BaseObject))
  $session3.RestartPause = [TimeSpan]::FromMilliseconds(300); $session3.ConnectWait = [TimeSpan]::FromSeconds(5); $session3.LogbookPause = [TimeSpan]::FromMilliseconds(200)
  $talk3 = $tSession.GetField('talk', $flags).GetValue($session3)
  $talk3.CommandTimeout = [TimeSpan]::FromSeconds(1)
  $null = $session3.StartAsync($none).Result
  $out3 = [System.IO.Path]::Combine($dir, 'again.sbem')
  if ([System.IO.File]::Exists($out3)) { [System.IO.File]::Delete($out3) }
  $r3 = $session3.StopAsync($out3, $none).Result
  $n3 = @($session3.Notes)
  Check ($r3.Ok -and [System.IO.File]::Exists($out3) -and @($n3 | Where-Object { "$_" -like 'logbook 1: no answer*' }).Count -eq 1 -and @($n3 | Where-Object { "$_" -like 'logbook at attempt 2*' }).Count -eq 1) ('the logbook asked again when its answer did not come: ' + $(if ($r3.Ok) { 'the log saved' } else { $r3.Problem }))
  $dev3.LogbookContinue = $true
  $null = $session3.StartAsync($none).Result
  $out4 = [System.IO.Path]::Combine($dir, 'long.sbem')
  if ([System.IO.File]::Exists($out4)) { [System.IO.File]::Delete($out4) }
  $r4 = $session3.StopAsync($out4, $none).Result
  $n4 = @($session3.Notes)
  Check (-not $r4.Ok -and -not [System.IO.File]::Exists($out4) -and -not $session3.Logging -and @($n4 | Where-Object { "$_" -like '*only its first 1 logs*' }).Count -ge 1) ('a logbook too long for one answer: no log taken (not an older one), nothing left «on» (' + $session3.Stage + ')')
  $s5 = $session3.StartAsync($none).Result
  Check ($s5 -and "$($session3.Stage)" -eq 'Recording' -and $dev3.State -eq 3) ('the next start goes after it (' + $session3.Stage + ')')
  $dev3.LogbookContinue = $false
  $null = $session3.StopAsync([System.IO.Path]::Combine($dir, 'after.sbem'), $none).Result
  $tSession.GetField('logging', $flags).SetValue($session3, $true)
  $s6 = $session3.StartAsync($none).Result
  $n6 = @($session3.Notes)
  Check ($s6 -and $dev3.State -eq 3 -and @($n6 | Where-Object { "$_" -like '*stopped already*' }).Count -ge 1) ('a recording «left on» whose logger was stopped already (403): the start goes (' + $session3.Stage + ')')
  $null = $session3.StopAsync([System.IO.Path]::Combine($dir, 'after2.sbem'), $none).Result
  $session3.TidyLogbookAsync($false, $none).Wait()
  $short = $dev3.Cleared -eq 0 -and -not $session3.LogbookEmpty
  $dev3.LogbookContinue = $true
  $session3.TidyLogbookAsync($false, $none).Wait()
  $n7 = @($session3.Notes)
  Check ($short -and $dev3.Cleared -eq 1 -and $session3.LogbookEmpty -and @($n7 | Where-Object { "$_" -like 'logbook emptied: done*' }).Count -eq 1) ('before a recording: a logbook of 2 logs kept, one too long for one answer emptied (' + $dev3.Cleared + ')')
  $s7 = $session3.StartAsync($none).Result
  $notEmpty = -not $session3.LogbookEmpty
  $dev3.Empty = $false
  $null = $session3.StopAsync([System.IO.Path]::Combine($dir, 'after3.sbem'), $none).Result
  $session3.TidyLogbookAsync($true, $none).Wait()
  Check ($s7 -and $notEmpty -and $dev3.Cleared -eq 2 -and $session3.LogbookEmpty) ('a recording makes it not empty; after the downloads it is emptied whatever its list (' + $dev3.Cleared + ')')

  # ---- 7) (2.55.4) The download of a log. At the pool (10.12.2026) the log came at 1 kB/s, its link dropped in the middle and the
  # fetch again failed at once (no link): «η καταγραφή δεν κατέβηκε ολόκληρη». Now a fetch ends at once when its link drops, is
  # fetched again on a link made again with what came kept; the videos of the cameras wait while it comes down.
  $tAsm = $a.GetType('Kinovea.ScreenManager.SwimLogAssembler', $true)
  $tSensors = $cam.GetType('Kinovea.Camera.MotionSensors', $true)
  $dev7 = New-Object FakeMovesense
  $dev7.Log = $bytes; $dev7.DropAtOffset = 1200; $dev7.DropTimes = 1
  $ms7 = [Activator]::CreateInstance($tMs, [object[]]@($dev7.psobject.BaseObject))
  $asm = [Activator]::CreateInstance($tAsm)
  $t7 = [DateTime]::UtcNow
  $why7 = $ms7.FetchIntoAsync(3, $asm, $null, [TimeSpan]::FromSeconds(3), $none).Result
  $s7a = ([DateTime]::UtcNow - $t7).TotalSeconds
  $part7 = $asm.Received
  $dev7.Connected = $true
  $why7b = $ms7.FetchIntoAsync(3, $asm, $null, [TimeSpan]::FromSeconds(3), $none).Result
  $whole7 = $null -eq $why7b -and [Convert]::ToBase64String($asm.ToArray()) -eq [Convert]::ToBase64String($bytes)
  Check ($why7 -eq 'link lost' -and $s7a -lt 1.5 -and $part7 -gt 0 -and $part7 -lt $bytes.Length -and $whole7 -and $asm.Arrived -gt $asm.Received) ('a link lost in the middle of a fetch: «' + $why7 + '» after ' + [Math]::Round($s7a, 2) + ' s (not after its pause of 3 s), ' + $part7 + ' bytes kept; the fetch again filled it whole (' + $asm.Received + ' bytes, ' + $asm.Arrived + ' came)')

  # The same through an attempt: the link drops in the middle of the first fetch, the second on a link made again brings it whole;
  # the videos waited during both, not after.
  function Attempt7($dev, [double]$stall, [int]$tries) {
    $s = [Activator]::CreateInstance($tSession, [object[]]@($dev.psobject.BaseObject))
    $s.RestartPause = [TimeSpan]::FromMilliseconds(300); $s.ConnectWait = [TimeSpan]::FromSeconds(5); $s.RefetchPause = [TimeSpan]::FromMilliseconds(100)
    $s.FetchStall = [TimeSpan]::FromSeconds($stall); $s.FetchTries = $tries
    $null = $s.StartAsync($none).Result
    $o = [System.IO.Path]::Combine($dir, 'fetch7-' + [Guid]::NewGuid().ToString('N') + '.sbem')
    $r = $s.StopAsync($o, $none).Result
    $saved = $r.Ok -and [System.IO.File]::Exists($o) -and [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($o)) -eq [Convert]::ToBase64String($bytes)
    return @{ Session = $s; Result = $r; Saved = $saved; Notes = @($s.Notes) }
  }
  $d8 = New-Object FakeMovesense
  $d8.Log = $bytes; $d8.Reboots = $true; $d8.Connected = $false; $d8.DropAtOffset = 1200; $d8.DropTimes = 1
  $x8 = Attempt7 $d8 3 4
  $n8 = $x8.Notes
  Check ($x8.Saved -and $d8.Fetches -eq 2 -and @($n8 | Where-Object { "$_" -like 'fetch 1: link lost*' }).Count -eq 1 -and @($n8 | Where-Object { "$_" -like 'fetch 2: whole*' }).Count -eq 1 -and $d8.HoldSeen -and -not $d8.FreeSeen -and -not $tSensors.GetProperty('Downloading').GetValue($null)) ('an attempt whose link dropped in the middle of its log: fetched again on a link made again, saved whole; the videos waited during the fetches (' + (@($n8 | Where-Object { "$_" -like 'fetch*' }) -join '; ') + ')')

  # A sensor that stops sending and keeps its link: after the pause, fetched again on a link made again.
  $d9 = New-Object FakeMovesense
  $d9.Log = $bytes; $d9.Reboots = $true; $d9.Connected = $false; $d9.StallAtOffset = 2400; $d9.StallTimes = 1
  $x9 = Attempt7 $d9 0.6 4
  $n9 = $x9.Notes
  Check ($x9.Saved -and $d9.Fetches -eq 2 -and @($n9 | Where-Object { "$_" -like 'fetch 1: stalled*' }).Count -eq 1) ('a fetch that stalled with its link: fetched again, saved whole (' + (@($n9 | Where-Object { "$_" -like 'fetch*' }) -join '; ') + ')')

  # Its end not heard (its last packets lost) but all its bytes here: whole at once.
  $d10 = New-Object FakeMovesense
  $d10.Log = $bytes; $d10.Reboots = $true; $d10.Connected = $false; $d10.NoEnd = $true
  $x10 = Attempt7 $d10 0.6 4
  Check ($x10.Saved -and $d10.Fetches -eq 1) ('a log whose end was not heard but whose bytes all came: whole at the first fetch (' + (@($x10.Notes | Where-Object { "$_" -like 'fetch*' }) -join '; ') + ')')

  # A link that drops at each fetch: given up after its tries, nothing saved, the videos free again.
  $d11 = New-Object FakeMovesense
  $d11.Log = $bytes; $d11.Reboots = $true; $d11.Connected = $false; $d11.DropAtOffset = 1200; $d11.DropTimes = 99
  $x11 = Attempt7 $d11 3 3
  Check (-not $x11.Result.Ok -and $d11.Fetches -eq 3 -and "$($x11.Session.Stage)" -eq 'Failed' -and -not $tSensors.GetProperty('Downloading').GetValue($null)) ('a link that drops at each fetch: given up after 3 fetches (' + $x11.Session.Stage + ' «' + $x11.Result.Problem + '»), the videos no longer wait')

  # (2.56.0) A first fetch that comes slowly (at the pool on 11.12.2026 0.7 kB/s for a minute before its link dropped, the next on a
  # link made again 21 kB/s in 5 s): ended after its first 3 s and fetched again on a link made again, which brings it whole.
  $tGsp = $ms7.GetType()
  $slowA = [bool]$tGsp.GetMethod('TooSlow').Invoke($null, [object[]]@([long]2400, [double]3.0, [double]5120))
  $slowB = [bool]$tGsp.GetMethod('TooSlow').Invoke($null, [object[]]@([long]61440, [double]3.0, [double]5120))
  Check ($slowA -and -not $slowB) ('a fetch at 0.8 kB/s is slow, at 20 kB/s not (under 5 kB/s)')
  $d12 = New-Object FakeMovesense
  $d12.Log = $bytes; $d12.Reboots = $true; $d12.Connected = $false; $d12.SlowFetches = 1; $d12.SlowPauseMs = 300
  $t12 = [DateTime]::UtcNow
  $x12 = Attempt7 $d12 5 4
  $s12 = ([DateTime]::UtcNow - $t12).TotalSeconds
  $n12 = $x12.Notes
  Check ($x12.Saved -and $d12.Fetches -eq 2 -and @($n12 | Where-Object { "$_" -like 'fetch 1: slow*' }).Count -eq 1 -and @($n12 | Where-Object { "$_" -like 'fetch 2: whole*' }).Count -eq 1) ('a slow first fetch: ended after its first seconds, fetched again on a link made again, saved whole in ' + [Math]::Round($s12, 1) + ' s (' + (@($n12 | Where-Object { "$_" -like 'fetch*' }) -join '; ') + ')')

  # (2.56.3) A short fetch of a log tried again by itself (the athlete may still be in the water): one fetch only, a slow one ended
  # after its first seconds, not a round; the next short one on a good link brings it whole.
  try {
    $d13 = New-Object FakeMovesense
    $d13.Log = $bytes; $d13.Reboots = $true; $d13.Connected = $false; $d13.SlowFetches = 1; $d13.SlowPauseMs = 300
    $s13 = [Activator]::CreateInstance($tSession, [object[]]@($d13.psobject.BaseObject))
    $s13.RestartPause = [TimeSpan]::FromMilliseconds(300); $s13.ConnectWait = [TimeSpan]::FromSeconds(5); $s13.RefetchPause = [TimeSpan]::FromMilliseconds(100)
    $s13.FetchStall = [TimeSpan]::FromSeconds(5); $s13.FetchTries = 4
    $null = $s13.StartAsync($none).Result
    $entries13 = @($s13.CloseAsync($none).Result)
    $e13 = $entries13[$entries13.Count - 1]
    $o13 = [System.IO.Path]::Combine($dir, 'probe13-' + [Guid]::NewGuid().ToString('N') + '.sbem')
    $t13 = [DateTime]::UtcNow
    $r13 = $s13.SaveAsync($e13, $o13, $none, $true).Result
    $sec13 = ([DateTime]::UtcNow - $t13).TotalSeconds
    $f13 = $d13.Fetches
    $r13b = $s13.SaveAsync($e13, $o13, $none, $true).Result
    $saved13 = $r13b.Ok -and [System.IO.File]::Exists($o13) -and [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($o13)) -eq [Convert]::ToBase64String($bytes)
    $n13 = @($s13.Notes | Where-Object { "$_" -like 'fetch*' })
    Check ((-not $r13.Ok) -and $f13 -eq 1 -and $sec13 -lt 8 -and @($n13 | Where-Object { "$_" -like 'fetch 1: slow*' }).Count -eq 1 -and $saved13 -and $d13.Fetches -eq 2 -and -not $tSensors.GetProperty('Downloading').GetValue($null)) ('a short fetch tried again by itself: a slow one ended after ' + [Math]::Round($sec13, 1) + ' s in one fetch, the next short one whole (' + ($n13 -join '; ') + ')')
  } catch { Check $false ('a short fetch tried again by itself: ' + (Cause $_.Exception)) }

  # (2.56.4) A quick round (after the stop: the athlete often still in the water): each fetch ended when slow, not only the first; a
  # link made again for the next one, which near the computer brings it whole.
  try {
    $d14 = New-Object FakeMovesense
    $d14.Log = $bytes; $d14.Reboots = $true; $d14.Connected = $false; $d14.SlowFetches = 2; $d14.SlowPauseMs = 300
    $s14 = [Activator]::CreateInstance($tSession, [object[]]@($d14.psobject.BaseObject))
    $s14.RestartPause = [TimeSpan]::FromMilliseconds(300); $s14.ConnectWait = [TimeSpan]::FromSeconds(5); $s14.RefetchPause = [TimeSpan]::FromMilliseconds(100)
    $s14.FetchStall = [TimeSpan]::FromSeconds(5); $s14.FetchTries = 4
    $null = $s14.StartAsync($none).Result
    $entries14 = @($s14.CloseAsync($none).Result)
    $e14 = $entries14[$entries14.Count - 1]
    $o14 = [System.IO.Path]::Combine($dir, 'quick14-' + [Guid]::NewGuid().ToString('N') + '.sbem')
    $t14 = [DateTime]::UtcNow
    $r14 = $s14.SaveAsync($e14, $o14, $none, 4, $true).Result
    $sec14 = ([DateTime]::UtcNow - $t14).TotalSeconds
    $saved14 = $r14.Ok -and [System.IO.File]::Exists($o14) -and [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($o14)) -eq [Convert]::ToBase64String($bytes)
    $n14 = @($s14.Notes | Where-Object { "$_" -like 'fetch*' })
    Check ($saved14 -and $d14.Fetches -eq 3 -and @($n14 | Where-Object { "$_" -like 'fetch [12]: slow*' }).Count -eq 2 -and @($n14 | Where-Object { "$_" -like 'fetch 3: whole*' }).Count -eq 1 -and $sec14 -lt 20) ('a quick round: each slow fetch ended (' + ($n14 -join '; ') + '), saved whole in ' + [Math]::Round($sec14, 1) + ' s')
  } catch { Check $false ('a quick round: ' + (Cause $_.Exception)) }

  # (2.56.5) A steady link of ~4.5 kB/s (at the pool the sensor's own parameters gave 4.6–4.7 kB/s) goes on to its end, not ended as
  # slow (3 kB/s now: the fetch after one ended was «no answer»); a link at rest (latency above 0) is made again before a first fetch.
  try {
    $big15 = [byte[]]($bytes + $bytes + $bytes)
    $d15 = New-Object FakeMovesense
    $d15.Log = $big15; $d15.Reboots = $true; $d15.Connected = $false; $d15.SlowFetches = 4; $d15.SlowPauseMs = 40
    $s15 = [Activator]::CreateInstance($tSession, [object[]]@($d15.psobject.BaseObject))
    $s15.RestartPause = [TimeSpan]::FromMilliseconds(300); $s15.ConnectWait = [TimeSpan]::FromSeconds(5); $s15.RefetchPause = [TimeSpan]::FromMilliseconds(100)
    $s15.FetchStall = [TimeSpan]::FromSeconds(5); $s15.FetchTries = 4
    $null = $s15.StartAsync($none).Result
    $entries15 = @($s15.CloseAsync($none).Result)
    $e15 = $entries15[$entries15.Count - 1]
    $o15 = [System.IO.Path]::Combine($dir, 'steady15-' + [Guid]::NewGuid().ToString('N') + '.sbem')
    $t15 = [DateTime]::UtcNow
    $r15 = $s15.SaveAsync($e15, $o15, $none, 4, $true).Result
    $sec15 = ([DateTime]::UtcNow - $t15).TotalSeconds
    $saved15 = $r15.Ok -and [System.IO.File]::Exists($o15) -and [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($o15)) -eq [Convert]::ToBase64String($big15)
    $n15 = @($s15.Notes | Where-Object { "$_" -like 'fetch*' })
    $rest2 = $tSession::LinkAtRest('interval 15 ms, latency 2, timeout 4000 ms, PHY 1M')
    $rest0 = $tSession::LinkAtRest('interval 15 ms, latency 0, timeout 2000 ms, PHY 1M')
    $restN = $tSession::LinkAtRest('')
    Check ($saved15 -and $d15.Fetches -eq 1 -and $sec15 -gt 3 -and @($n15 | Where-Object { "$_" -like 'fetch 1: whole*' }).Count -eq 1 -and $rest2 -and (-not $rest0) -and (-not $restN) -and $s15.FirstFetchSlowRate -eq 3072) ('a steady link of ~4.5 kB/s went on to its end in one fetch in ' + [Math]::Round($sec15, 1) + ' s (' + ($n15 -join '; ') + '); a link at rest known by its latency: ' + $rest2 + ' (latency 0: ' + $rest0 + ', nothing said: ' + $restN + ')')
  } catch { Check $false ('a steady link of ~4.5 kB/s: ' + (Cause $_.Exception)) }

  # (2.56.6) The parameters of Windows for throughput known by what it says of the link (latency 0, a timeout of 2 s at most); a fetch
  # waits for them only when Windows says something of the link (a fictional sensor: not waited, as before).
  try {
    $f1 = $tSession::FastLink('interval 15 ms, latency 0, timeout 2000 ms, PHY 1M')
    $f2 = $tSession::FastLink('interval 15 ms, latency 0, timeout 4000 ms, PHY 1M')
    $f3 = $tSession::FastLink('interval 15 ms, latency 2, timeout 4000 ms, PHY 1M')
    $f4 = $tSession::FastLink('')
    $waitNotes = @($s15.Notes | Where-Object { "$_" -like '*fast*' })
    Check ($f1 -and (-not $f2) -and (-not $f3) -and (-not $f4) -and $waitNotes.Count -eq 0) ('the link on the parameters for throughput: ' + $f1 + ' (the sensor''s own: ' + $f2 + ', at rest: ' + $f3 + ', nothing said: ' + $f4 + '); a fictional sensor not waited for (' + $waitNotes.Count + ' notes)')
  } catch { Check $false ('the parameters for throughput: ' + (Cause $_.Exception)) }

  # The hold of the videos: waited for while a log comes down, at most as long as asked.
  $hold = $tSensors.GetMethod('Download').Invoke($null, $null)
  $busy = $tSensors.GetProperty('Downloading').GetValue($null)
  $waitTask = $tSensors.GetMethod('WaitDownloadAsync').Invoke($null, [object[]]@([TimeSpan]::FromSeconds(0.4), $none))
  $waited = $waitTask.Result.TotalSeconds
  $disposeHold = [IDisposable].GetMethod('Dispose')
  $null = $disposeHold.Invoke($hold, $null); $null = $disposeHold.Invoke($hold, $null)
  $free = -not $tSensors.GetProperty('Downloading').GetValue($null)
  Check ($busy -and $waited -ge 0.35 -and $waited -lt 1.5 -and $free) ('the videos wait while a log comes down (' + [Math]::Round($waited, 2) + ' s at most 0.4 s), free once it ended (released once)')

  # (2.55.5) The cameras are told when a log begins and ends to come down (their connections lighter meanwhile): once each, with
  # holds one inside the other.
  $script:changes = New-Object 'System.Collections.Generic.List[bool]'
  $onChange = [Action[bool]]{ param($on) $script:changes.Add($on) }
  $evt = $tSensors.GetEvent('DownloadingChanged')
  $evt.AddEventHandler($null, $onChange)
  $h1 = $tSensors.GetMethod('Download').Invoke($null, $null)
  $h2 = $tSensors.GetMethod('Download').Invoke($null, $null)
  $null = $disposeHold.Invoke($h2, $null); $null = $disposeHold.Invoke($h1, $null)
  $evt.RemoveEventHandler($null, $onChange)
  Check ($script:changes.Count -eq 2 -and $script:changes[0] -and -not $script:changes[1]) ('the cameras told when a log begins and ends to come down, once each with two holds (' + ($script:changes -join ', ') + ')')
} catch { Check $false ('the motion sensor: ' + (Cause $_.Exception)) }

# (2.55.4) What this Windows offers of the parameters of a Bluetooth connection (Windows 11: read and asked for a log).
try {
  $gp = [System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Kinovea.Camera.GoPro.dll'))
  $probe = $gp.GetType('Kinovea.Camera.GoPro.MotionSensorLink', $true).GetMethod('Probe', [System.Reflection.BindingFlags]'NonPublic,Static').Invoke($null, $null)
  Write-Output ('info the connection parameters of Bluetooth on ' + [Environment]::OSVersion.VersionString + ': ' + $probe)
  # (2.55.5) The cameras made lighter and back with no camera held by a screen: nothing to do, no error.
  $lighter = $gp.GetType('Kinovea.Camera.GoPro.GoProDevice', $true).GetMethod('SensorDownloading', [System.Reflection.BindingFlags]'NonPublic,Static')
  $null = $lighter.Invoke($null, @($true)); $null = $lighter.Invoke($null, @($false))
  Write-Output 'info the connections of the cameras made lighter and back with no camera: no error'
} catch { Write-Output ('info the connection parameters of Bluetooth: ' + (Cause $_.Exception)) }

if ($fails -gt 0) { Write-Output ('mv_ci: ' + $fails + ' checks failed'); exit 1 }
Write-Output 'mv_ci ok: the recordings of the sensor read as Movesense''s tools read them, the conversation with a sensor over GSP, an attempt from its start to its saved log'
exit 0
