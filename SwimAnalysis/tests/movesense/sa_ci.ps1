# sa_ci.ps1: the CI check of the motion sensor with the recordings of the GoPro cameras (Kinovea Swim 2.55.0), with a FICTIONAL
# sensor reached through a fictional Bluetooth (the hub of Kinovea.Camera) and FICTIONAL athletes: turned on, the only sensor heard
# is found, connected and remembered; a recording of the cameras starts it (the time of day, acc + gyro, logging); its stop waits
# for a sensor still in the water, then closes its log (a restart), connects again and saves the log next to the videos with its
# companion (the horn of the start signal in UTC, the kind, the style); the next recording stops a download going on and the log
# that was coming down comes down after it, with the log of the next one; turned off, the sensor is let go. (2.55.4) A log whose
# link drops at each of its fetches stays on the sensor, waited for (its logbook not emptied), and comes down after the next stop.
# Windows PowerShell 5.1 (.NET Framework, as Kinovea). Exit code 1 when a check fails.
# The button of the sensor in the row of the capture screens is drawn at each step to -out (an artifact of the run).
#   powershell -File sa_ci.ps1 -sm <Kinovea.ScreenManager.dll> -bin <folder of the other dlls> -fx <folder of the fixtures> [-out <folder>]
param([string]$sm, [string]$bin, [string]$fx, [string]$out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$sm = (Resolve-Path $sm).Path; $bin = (Resolve-Path $bin).Path; $fx = (Resolve-Path $fx).Path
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
$camPath = [System.IO.Path]::Combine($bin, 'Kinovea.Camera.dll')
$cam = [System.Reflection.Assembly]::LoadFrom($camPath)
function T($n) { return $a.GetType('Kinovea.ScreenManager.' + $n, $true) }
$fails = 0
function Check($ok, $what) { if ($ok) { Write-Output ('ok   ' + $what) } else { Write-Output ('FAIL ' + $what); $script:fails++ } }
function Cause($e) { $x = $e; while ($null -ne $x.InnerException) { $x = $x.InnerException }; return ($x.GetType().Name + ': ' + $x.Message) }
# The row of the capture screens with the button of the sensor as it is now.
function BarPicture([string]$file) {
  if (-not $out) { return }
  $b = New-Object System.Drawing.Bitmap 1600, 56
  $g = [System.Drawing.Graphics]::FromImage($b)
  $bar = [Activator]::CreateInstance((T 'SwimCaptureBar'))
  try {
    $bar.SensorAvailable = $true; $bar.WallAvailable = $true; $bar.SwapAvailable = $true
    $bar.FolderText = [Func[string]]{ 'Φάκελος: Δοκιμές' }; $bar.FolderMissing = [Func[bool]]{ $false }
    $bar.Draw($g, [System.Drawing.Rectangle]::new(0, 0, 1600, 56))
    $b.Save([System.IO.Path]::Combine($out, $file), [System.Drawing.Imaging.ImageFormat]::Png)
  } finally { $bar.Dispose(); $g.Dispose(); $b.Dispose() }
}
function WaitFor([scriptblock]$cond, [double]$seconds) {
  $until = [DateTime]::UtcNow.AddSeconds($seconds)
  while ([DateTime]::UtcNow -lt $until) { if (& $cond) { return $true }; Start-Sleep -Milliseconds 40 }
  return [bool](& $cond)
}

# A folder of its own: the settings (the recordings, the sensor), the folder of the videos.
$work = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'kv-sa-ci-' + [Guid]::NewGuid().ToString('N'))
$settingsDir = [System.IO.Path]::Combine($work, 'settings') + [System.IO.Path]::DirectorySeparatorChar
New-Item -ItemType Directory -Force -Path $settingsDir | Out-Null
$software = [System.Reflection.Assembly]::LoadFrom([System.IO.Path]::Combine($bin, 'Kinovea.Services.dll')).GetType('Kinovea.Services.Software', $true)
$software.GetProperty('SettingsDirectory').SetValue($null, $settingsDir)
$root = [System.IO.Path]::Combine($work, 'videos')
$bytes = [System.IO.File]::ReadAllBytes([System.IO.Path]::Combine($fx, 'imu9-prefix.sbem'))

try {
  Add-Type -ReferencedAssemblies @($sm, $camPath, 'System.Core') -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kinovea.Camera;

// A fictional Movesense Flash over GSP, as the Bluetooth of the GoPro library gives it: it answers, records, restarts to close its
// log (the link drops, it is back 2.2 s later), keeps its logs, sends a log in packets (slowly when asked) and stops sending when
// the link is let go. Submerge: out of reach for a while (the swimmer in the water).
public class FakeFlash : IMotionSensorLink
{
    public byte[] Log;
    public int State = 2;
    public int Mode = -1;
    public int PacketDelay;
    public long UtcMicros;
    public string Config = "";
    public int Connects;
    public int Fetches;
    public int Cleared;
    // (2.55.4) The link drops in the middle of this many fetches; whether the videos waited during the fetches.
    public int DropFetches;
    public bool HoldSeen;
    public bool FreeSeen;
    public List<uint> Logs = new List<uint> { 1, 2 };
    uint highest = 2;
    bool recorded;
    volatile bool connected;
    DateTime backAt = DateTime.MinValue;
    public ulong Address { get { return 0x0000AABBCCDDEEFF; } }
    public bool IsConnected { get { return connected; } }
    public event Action<byte[]> Notified;
    public event EventHandler ConnectionChanged;
    public void Submerge(double seconds) { connected = false; backAt = DateTime.UtcNow.AddSeconds(seconds); }
    public Task<string> ConnectAsync(CancellationToken token)
    {
        Connects++;
        if (DateTime.UtcNow < backAt) { Thread.Sleep(150); return Task.FromResult("Unreachable"); }
        connected = true;
        EventHandler h = ConnectionChanged; if (h != null) h(this, EventArgs.Empty);
        return Task.FromResult((string)null);
    }
    public void Disconnect() { connected = false; }
    public void Dispose() { connected = false; }
    public Task<bool> WriteAsync(byte[] data)
    {
        if (!connected) return Task.FromResult(false);
        byte code = data[0], rf = data[1];
        byte[] body = data.Skip(2).ToArray();
        Task.Run(delegate { Thread.Sleep(5); Respond(code, rf, body); });
        return Task.FromResult(true);
    }
    void Send(params byte[][] parts)
    {
        if (!connected) return;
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
                    List<byte> e = new List<byte> { (byte)Logs.Count };
                    foreach (uint id in Logs) { e.AddRange(BitConverter.GetBytes(id)); e.AddRange(BitConverter.GetBytes((uint)(100 * id))); e.AddRange(BitConverter.GetBytes((ulong)Log.Length)); }
                    Send(Ok(rf), e.ToArray());
                }
                else Send(new byte[] { 1, rf, 0x94, 1 });
                break;
            case 6: Config = Encoding.UTF8.GetString(body); Send(Ok(rf)); break;
            case 7:
                Mode = body[0];
                // The restart: the link drops before the answer; the log of the recording is closed; back 2.2 s later.
                connected = false;
                State = 2;
                // (2.55.3) Its numbers go on after its logbook is emptied.
                if (recorded) { highest = Math.Max(highest, Logs.Count > 0 ? Logs.Max() : 0u) + 1; Logs.Add(highest); recorded = false; }
                backAt = DateTime.UtcNow.AddSeconds(2.2);
                break;
            case 5: Logs.Clear(); Cleared++; Send(Ok(rf)); break;
            case 8: UtcMicros = BitConverter.ToInt64(body, 0); Send(Ok(rf)); break;
            case 9:
                State = body[0];
                if (State == 3) recorded = true;
                Send(Ok(rf));
                break;
            case 3:
                uint want = BitConverter.ToUInt32(body, 0);
                if (!Logs.Contains(want)) { Send(new byte[] { 1, rf, 0x94, 1 }); break; }
                Fetches++;
                if (Kinovea.Camera.MotionSensors.Downloading) HoldSeen = true; else FreeSeen = true;
                Send(Ok(rf));
                for (int o = 0; o < Log.Length; o += 240)
                {
                    if (!connected) return;
                    if (DropFetches > 0 && o >= 1200) { DropFetches--; connected = false; return; }
                    if (PacketDelay > 0) Thread.Sleep(PacketDelay);
                    int n = Math.Min(240, Log.Length - o);
                    byte[] part = new byte[n]; Array.Copy(Log, o, part, 0, n);
                    Send(new byte[] { 2, rf }, BitConverter.GetBytes((uint)o), part);
                }
                Send(new byte[] { 2, rf }, BitConverter.GetBytes((uint)Log.Length));
                break;
        }
    }
}

// The fictional Bluetooth: one sensor heard, its link.
public class FakeHub : IMotionSensorHub
{
    public FakeFlash Sensor;
    public void Listen(string namePrefix) { }
    public IList<MotionSensorSighting> Heard(TimeSpan maxAge)
    {
        return new List<MotionSensorSighting> { new MotionSensorSighting { Address = Sensor.Address, Name = "Movesense 990000000001", Rssi = -58, LastSeen = DateTime.UtcNow } };
    }
    public string LastError { get { return null; } }
    public IMotionSensorLink Open(ulong address, Guid service, Guid write, Guid notify) { return Sensor; }
}

// The steps the sensor went through, as the row of the screens hears them.
public static class Steps
{
    public static List<string> Seen = new List<string>();
    public static List<string> SavedLogs = new List<string>();
    public static void Hook()
    {
        Kinovea.ScreenManager.SwimSensorAttempts.Changed += delegate
        {
            string s = Kinovea.ScreenManager.SwimSensorAttempts.Stage.ToString();
            lock (Seen) { if (Seen.Count == 0 || Seen[Seen.Count - 1] != s) Seen.Add(s); }
        };
        Kinovea.ScreenManager.SwimSensorAttempts.Saved += delegate(string id, string path) { lock (SavedLogs) SavedLogs.Add(id + "|" + path); };
    }
    public static string Joined() { lock (Seen) return string.Join(" ", Seen); }
    public static string SavedJoined() { lock (SavedLogs) return string.Join(" ; ", SavedLogs); }
    public static void Clear() { lock (Seen) Seen.Clear(); }
}
'@
  $fake = New-Object FakeFlash
  $fake.Log = $bytes
  $hub = New-Object FakeHub
  $hub.Sensor = $fake
  $cam.GetType('Kinovea.Camera.MotionSensors', $true).GetProperty('Hub').SetValue($null, $hub.psobject.BaseObject)
  [Steps]::Hook()

  $tTakes = T 'SwimGoProTakes'
  $tAtt = T 'SwimSensorAttempts'
  function Stage { return "" + $tAtt.GetProperty('Stage').GetValue($null) }
  function Short { return "" + $tAtt.GetProperty('Short').GetValue($null) }
  $tTakes.GetProperty('Root').SetValue($null, $root)
  $details = [Activator]::CreateInstance((T 'SwimTakeDetails'))
  $details.Kind = 'start'; $details.Style = 'fs'; $details.Distance = 25
  $details.AthleteId = '000001'; $details.Athlete = 'Αθλητής Δείγμα'; $details.Club = 'Όμιλος Δείγμα'; $details.Location = 'Δοκιμή'
  $tTakes.GetMethod('SetNext').Invoke($null, @($details.psobject.BaseObject))

  # ---- 1) Turned on: the only sensor heard is found, connected (its battery) and remembered.
  Check ($tAtt.GetProperty('Available').GetValue($null)) 'the sensors can be reached (the fictional Bluetooth)'
  BarPicture 'sensor-0-off.png'
  $tAtt.GetMethod('SetOn').Invoke($null, @($true))
  $ready = WaitFor { (Stage) -eq 'Ready' } 15
  $saved = [System.IO.File]::ReadAllText([System.IO.Path]::Combine($settingsDir, 'SwimSensor.json'))
  Check ($ready -and (Short) -eq '91 %' -and $saved -like '*"On": true*' -and $saved -like '*Movesense 990000000001*') ('turned on: ' + (Stage) + ' «' + (Short) + '», the sensor remembered · ' + [Steps]::Joined())
  BarPicture 'sensor-1-ready.png'

  # ---- 2) A recording of the cameras starts it.
  [Steps]::Clear()
  $t0 = [DateTime]::Now
  $tTakes.GetMethod('Started').Invoke($null, @('Πάνω', 'C0000000000001', 'HERO12 Black', $t0))
  # (The sensor is kept with the recording as its log starts: a moment after the stage turns to recording.)
  $rec = WaitFor { (Stage) -eq 'Recording' -and $null -ne (@($tTakes.GetProperty('Takes').GetValue($null))[-1]).Sensor -and (@($tTakes.GetProperty('Takes').GetValue($null))[-1]).Sensor.Rate -eq 208 } 10
  $take = @($tTakes.GetProperty('Takes').GetValue($null))[-1]
  Check ($rec -and $fake.State -eq 3 -and $fake.Config -eq "/Meas/IMU6/208`0/Time/Detailed`0" -and $null -ne $take.Sensor -and $take.Sensor.Name -eq 'Movesense 990000000001' -and $take.Sensor.Serial -eq '990000000001' -and $take.Sensor.Rate -eq 208) ('the recording of the cameras started the sensor: ' + (Stage) + ' «' + (Short) + '», logging (state ' + $fake.State + '), kept with the recording')
  $horn = $t0.AddSeconds(3)
  $tTakes.GetMethod('AddSignal').Invoke($null, @($horn))
  BarPicture 'sensor-2-recording.png'

  # ---- 3) The stop: the swimmer is still in the water for 3 s; then the log closes, comes down and is saved next to the videos.
  [Steps]::Clear()
  $fake.Submerge(3.0)
  $fake.PacketDelay = 40
  $tTakes.GetMethod('Stopped').Invoke($null, @('Πάνω', [DateTime]::Now))
  if (WaitFor { (Stage) -eq 'OutOfReach' } 10) { BarPicture 'sensor-3-in-the-water.png' }
  if (WaitFor { (Stage) -eq 'Downloading' -and $tAtt.GetProperty('Progress').GetValue($null) -gt 0.3 } 30) { BarPicture 'sensor-4-downloading.png' }
  $done = WaitFor { (Stage) -eq 'Done' } 45
  $fake.PacketDelay = 0
  BarPicture 'sensor-5-done.png'
  $take = $tTakes.GetMethod('Find').Invoke($null, @($take.Id))
  $path = if ($take.Sensor) { $take.Sensor.Path } else { '' }
  $video = $tTakes.GetMethod('TargetPath').Invoke($null, @($root, $take.psobject.BaseObject, 'Πάνω', 0))
  $same = $path -ne '' -and [System.IO.File]::Exists($path) -and [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($path)) -eq [Convert]::ToBase64String($bytes)
  $steps = [Steps]::Joined()
  $announced = $path -ne '' -and [Steps]::SavedJoined() -like ('*' + $take.Id + '|' + $path + '*')
  Check ($done -and $same -and $announced -and $steps -like '*OutOfReach*' -and $fake.Mode -eq 5 -and $take.Sensor.LogId -eq 3 -and [System.IO.Path]::GetDirectoryName($path) -eq [System.IO.Path]::GetDirectoryName($video) -and [System.IO.Path]::GetFileName($path) -like '*Αισθητήρας.sbem') ('the stop waited for the swimmer out of the water, closed the log (log ' + $take.Sensor.LogId + ') and saved it whole next to the videos as «' + [System.IO.Path]::GetFileName($path) + '», down once saved with its recording and announced (' + $announced + ') · ' + $steps + $(if ($take.Sensor.Problem) { ' · problem «' + $take.Sensor.Problem + '»' } else { '' }))
  $companion = [System.IO.Path]::ChangeExtension($path, '.json')
  $json = if ([System.IO.File]::Exists($companion)) { [System.IO.File]::ReadAllText($companion) } else { '' }
  $hornUtc = $horn.ToUniversalTime().ToString('o', [System.Globalization.CultureInfo]::InvariantCulture)
  Check ($json -like ('*"' + $hornUtc + '"*') -and $json -like '*"kind": "start"*' -and $json -like '*"style": "fs"*' -and $json -like '*"rate": 208*' -and $json -like '*"log": 3*') ('its companion: the horn in UTC (' + $hornUtc + '), the kind, the style, the rate, the log')

  # ---- 4) The next recording stops a download going on; that log comes down after it, with the log of the next one.
  $fake.PacketDelay = 60
  $tTakes.GetMethod('Started').Invoke($null, @('Πάνω', 'C0000000000001', 'HERO12 Black', [DateTime]::Now))
  $null = WaitFor { (Stage) -eq 'Recording' } 10
  $takeB = @($tTakes.GetProperty('Takes').GetValue($null))[-1]
  $tTakes.GetMethod('Stopped').Invoke($null, @('Πάνω', [DateTime]::Now))
  $downloading = WaitFor { (Stage) -eq 'Downloading' } 20
  Start-Sleep -Milliseconds 300
  $tTakes.GetMethod('Started').Invoke($null, @('Πάνω', 'C0000000000001', 'HERO12 Black', [DateTime]::Now))
  $recC = WaitFor { (Stage) -eq 'Recording' } 20
  $takeC = @($tTakes.GetProperty('Takes').GetValue($null))[-1]
  $b = $tTakes.GetMethod('Find').Invoke($null, @($takeB.Id))
  Check ($downloading -and $recC -and $takeC.Id -ne $takeB.Id -and $b.Sensor.Pending) ('a download stopped by the next recording: the log ' + $b.Sensor.LogId + ' stays on the sensor (' + $(if ($b.Sensor.Pending) { 'pending' } else { 'not pending: «' + $b.Sensor.Path + '» «' + $b.Sensor.Problem + '»' }) + ')')
  $fake.PacketDelay = 0
  $tTakes.GetMethod('Stopped').Invoke($null, @('Πάνω', [DateTime]::Now))
  $bothDone = WaitFor {
    $x = $tTakes.GetMethod('Find').Invoke($null, @($takeB.Id)); $y = $tTakes.GetMethod('Find').Invoke($null, @($takeC.Id))
    $x.Sensor.Path -ne '' -and $y.Sensor -ne $null -and $y.Sensor.Path -ne ''
  } 45
  $b = $tTakes.GetMethod('Find').Invoke($null, @($takeB.Id)); $c = $tTakes.GetMethod('Find').Invoke($null, @($takeC.Id))
  Check ($bothDone -and [System.IO.File]::Exists($b.Sensor.Path) -and [System.IO.File]::Exists($c.Sensor.Path) -and $b.Sensor.Path -ne $c.Sensor.Path -and $b.Sensor.LogId -ne $c.Sensor.LogId) ('after the next recording both logs came down (' + $b.Sensor.LogId + ' and ' + $c.Sensor.LogId + '), each in its own file')

  # (2.55.3) All its logs on the computer: its logbook emptied, so that the next stop finds its log in one answer.
  # (2.55.7) Waited for until it is empty: an earlier emptying (Cleared already 1) does not end the wait before this one.
  $emptied = WaitFor { $fake.Cleared -ge 1 -and $fake.Logs.Count -eq 0 } 15
  Check ($emptied -and $fake.Logs.Count -eq 0) ('its logbook emptied once its logs came down (' + $fake.Cleared + ' times, ' + $fake.Logs.Count + ' logs left on it)')

  # ---- 4b) (2.55.4) A log whose link drops at each of its fetches: it stays on the sensor, waited for (the logbook not emptied),
  # and comes down after the next stop with the log of that recording; then the logbook is emptied.
  $clearedBefore = $fake.Cleared
  $fake.DropFetches = 4
  $tTakes.GetMethod('Started').Invoke($null, @('Πάνω', 'C0000000000001', 'HERO12 Black', [DateTime]::Now))
  $null = WaitFor { (Stage) -eq 'Recording' } 15
  $takeD = @($tTakes.GetProperty('Takes').GetValue($null))[-1]
  $tTakes.GetMethod('Stopped').Invoke($null, @('Πάνω', [DateTime]::Now))
  $kept = WaitFor { $x = $tTakes.GetMethod('Find').Invoke($null, @($takeD.Id)); $null -ne $x.Sensor -and $x.Sensor.Tries -eq 1 } 60
  $d = $tTakes.GetMethod('Find').Invoke($null, @($takeD.Id))
  Start-Sleep -Milliseconds 500
  Check ($kept -and $d.Sensor.Pending -and $d.Sensor.Path -eq '' -and $fake.Logs.Contains([uint32]$d.Sensor.LogId) -and $fake.Cleared -eq $clearedBefore -and $fake.Fetches -ge 4) ('a log whose link dropped at each of its 4 fetches stays on the sensor, waited for (log ' + $d.Sensor.LogId + ', tries ' + $d.Sensor.Tries + ', the logbook not emptied: ' + $fake.Logs.Count + ' logs) · «' + (Short) + '» ' + $tAtt.GetProperty('Status').GetValue($null))
  $tTakes.GetMethod('Started').Invoke($null, @('Πάνω', 'C0000000000001', 'HERO12 Black', [DateTime]::Now))
  $null = WaitFor { (Stage) -eq 'Recording' } 20
  $takeE = @($tTakes.GetProperty('Takes').GetValue($null))[-1]
  $tTakes.GetMethod('Stopped').Invoke($null, @('Πάνω', [DateTime]::Now))
  $bothE = WaitFor {
    $x = $tTakes.GetMethod('Find').Invoke($null, @($takeD.Id)); $y = $tTakes.GetMethod('Find').Invoke($null, @($takeE.Id))
    $x.Sensor.Path -ne '' -and $null -ne $y.Sensor -and $y.Sensor.Path -ne ''
  } 60
  $d = $tTakes.GetMethod('Find').Invoke($null, @($takeD.Id)); $e = $tTakes.GetMethod('Find').Invoke($null, @($takeE.Id))
  $emptiedE = WaitFor { $fake.Cleared -gt $clearedBefore } 10
  $sameD = $bothE -and [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($d.Sensor.Path)) -eq [Convert]::ToBase64String($bytes)
  Check ($bothE -and $sameD -and [System.IO.File]::Exists($e.Sensor.Path) -and $d.Sensor.Problem -eq '' -and $emptiedE -and $fake.HoldSeen -and -not $fake.FreeSeen) ('after the next stop it came down whole with the log of that recording (' + $d.Sensor.LogId + ' and ' + $e.Sensor.LogId + '), then the logbook emptied; the videos waited during every fetch')

  # ---- 4b2) (2.56.3) A log that did not come whole is tried again by itself while the sensor does not record (at the pool the
  # athlete was still in the water: a short fetch every RetryEvery, a whole round every 4th), never given up for its tries (two
  # rounds that failed: still waited for, its logbook not emptied), and comes down without another recording; then the logbook is
  # emptied. Here: 4 fetches dropped after the stop, 3 short ones, a round of 4, one short more; the next short one whole.
  try {
    $tAtt.GetField('RetryEvery').SetValue($null, [TimeSpan]::FromSeconds(1))
    $clearedG = $fake.Cleared
    $fetchesG = $fake.Fetches
    $fake.DropFetches = 12
    $tTakes.GetMethod('Started').Invoke($null, @('Πάνω', 'C0000000000001', 'HERO12 Black', [DateTime]::Now))
    $null = WaitFor { (Stage) -eq 'Recording' } 20
    $takeG = @($tTakes.GetProperty('Takes').GetValue($null))[-1]
    $tTakes.GetMethod('Stopped').Invoke($null, @('Πάνω', [DateTime]::Now))
    $twoRounds = WaitFor { $x = $tTakes.GetMethod('Find').Invoke($null, @($takeG.Id)); $null -ne $x.Sensor -and $x.Sensor.Tries -ge 2 } 90
    $g2 = $tTakes.GetMethod('Find').Invoke($null, @($takeG.Id))
    $stillWaited = $twoRounds -and $g2.Sensor.Pending -and $g2.Sensor.Problem -eq '' -and $fake.Logs.Contains([uint32]$g2.Sensor.LogId) -and $fake.Cleared -eq $clearedG
    $statusG = "" + $tAtt.GetProperty('Status').GetValue($null)
    $cameG = WaitFor { $x = $tTakes.GetMethod('Find').Invoke($null, @($takeG.Id)); $x.Sensor.Path -ne '' } 60
    $g3 = $tTakes.GetMethod('Find').Invoke($null, @($takeG.Id))
    $emptiedG = WaitFor { $fake.Cleared -gt $clearedG } 15
    $sameG = $cameG -and [System.IO.File]::Exists($g3.Sensor.Path) -and [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($g3.Sensor.Path)) -eq [Convert]::ToBase64String($bytes)
    $fetchedG = $fake.Fetches - $fetchesG
    Check ($stillWaited -and $cameG -and $sameG -and $emptiedG -and $fetchedG -ge 13 -and $fake.DropFetches -eq 0 -and $g3.Sensor.Problem -eq '') ('a log that did not come whole, tried again by itself: still waited for after ' + $g2.Sensor.Tries + ' rounds that failed (not given up, the logbook not emptied: ' + $stillWaited + '), then down whole without another recording after ' + $fetchedG + ' fetches (' + $sameG + '), the logbook emptied after it (' + $emptiedG + ') · «' + $statusG + '»')
  } catch { Check $false ('a log tried again by itself: ' + (Cause $_.Exception)) }
  finally { $tAtt.GetField('RetryEvery').SetValue($null, [TimeSpan]::FromSeconds(15)); $fake.DropFetches = 0 }

  # ---- 4c) (2.55.4) The videos of a recording first, then the log of its sensor: while a camera of the recording downloads by
  # itself the log waits (the sensor closed already), then comes down. (2.56.4) «all together» is made at once when the videos are
  # down, without waiting for the log (made again with it when it comes).
  $tAuto = T 'SwimTakeAutoVideos'
  $tTog = T 'SwimTogetherAuto'
  $priv = [System.Reflection.BindingFlags]'NonPublic,Static'
  $queueF = $tAuto.GetField('queue', $priv).GetValue($null)
  $camsF = $tAuto.GetField('cameras', $priv).GetValue($null)
  $tTog.GetMethod('Install').Invoke($null, $null)
  $tAtt.GetMethod('SetAutoVideos').Invoke($null, @($true))
  # A folder of the videos that is not there: the downloads by themselves give the recording up at once (no camera here), and the
  # fictional download below takes its place in the line.
  $tTakes.GetProperty('Root').SetValue($null, [System.IO.Path]::Combine($work, 'videos-order'))
  $tTakes.GetMethod('Started').Invoke($null, @('Πάνω', 'C0000000000001', 'HERO12 Black', [DateTime]::Now))
  $null = WaitFor { (Stage) -eq 'Recording' } 20
  $takeF = @($tTakes.GetProperty('Takes').GetValue($null))[-1]
  $tTakes.GetMethod('Stopped').Invoke($null, @('Πάνω', [DateTime]::Now))
  $workingF = $tAuto.GetField('working', $priv)
  $gaveUp = WaitFor { -not $queueF.Contains($takeF.Id) -and -not $workingF.GetValue($null) } 10
  $camF = [Activator]::CreateInstance((T 'SwimAutoVideoCamera'))
  $camF.Alias = 'Πάνω'; $camF.State = [Enum]::Parse((T 'SwimAutoVideoState'), 'Downloading')
  $listF = [Activator]::CreateInstance([System.Collections.Generic.List``1].MakeGenericType(@((T 'SwimAutoVideoCamera'))))
  $listF.Add($camF)
  $camsF[$takeF.Id] = $listF
  $queueF.Insert(0, $takeF.Id)
  $busyF = $tAuto.GetMethod('Busy').Invoke($null, @($takeF.Id))
  $waitsF = WaitFor { "" + $tAtt.GetProperty('Status').GetValue($null) -like '*πρώτα τα βίντεο*' } 30
  $tTog.GetMethod('VideosReady').Invoke($null, @($takeF.Id))
  # (2.56.4) Made at once (here it cannot be: no video of it on the disk, so its problem says it was tried), the log not down yet.
  $triedF = WaitFor { $tTog.GetMethod('ProblemOf').Invoke($null, @($takeF.Id)) -ne '' } 15
  $f = $tTakes.GetMethod('Find').Invoke($null, @($takeF.Id))
  $atOnce = $triedF -and $f.Sensor.Path -eq '' -and -not $tTog.GetMethod('WaitsForSensor').Invoke($null, @($takeF.Id))
  $camF.State = [Enum]::Parse((T 'SwimAutoVideoState'), 'Done')
  $downF = WaitFor { $x = $tTakes.GetMethod('Find').Invoke($null, @($takeF.Id)); $x.Sensor.Path -ne '' } 45
  $queueF.Remove($takeF.Id) | Out-Null
  Check ($gaveUp -and $busyF -and $waitsF -and $atOnce -and $downF) ('the videos first: the log waited while a camera of its recording downloaded (' + $waitsF + '), came down after it (' + $downF + '); «all together» made at once when the videos were down, before the log (' + $atOnce + ')')
  $tAtt.GetMethod('SetAutoVideos').Invoke($null, @($false))
  $tTakes.GetProperty('Root').SetValue($null, $root)

  # ---- 5) Turned off: let go.
  $tAtt.GetMethod('SetOn').Invoke($null, @($false))
  $idle = WaitFor { (Stage) -eq 'Idle' -and (Short) -eq '' } 10
  Check ($idle -and -not $fake.IsConnected) ('turned off: the sensor let go (' + (Stage) + ')')
} catch { Check $false ('the motion sensor with the recordings: ' + (Cause $_.Exception)) }

try { Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue } catch { }
if ($fails -gt 0) { Write-Output ('sa_ci: ' + $fails + ' checks failed'); exit 1 }
Write-Output 'sa_ci ok: the motion sensor records with the recordings of the cameras, waits for the swimmer out of the water and saves its logs next to the videos'
exit 0
