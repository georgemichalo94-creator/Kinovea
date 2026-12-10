#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace Kinovea.Camera.GoPro
{
    /// <summary>
    /// (Swim 2.55.0) The motion sensors (Movesense) by the Bluetooth of Windows: heard by the start of their name, reached by one
    /// service. Its own listening, apart from the one of the cameras, so that the cameras are not touched.
    /// </summary>
    internal sealed class MotionSensorHub : IMotionSensorHub
    {
        private readonly object locker = new object();
        private readonly Dictionary<ulong, MotionSensorSighting> sightings = new Dictionary<ulong, MotionSensorSighting>();
        private readonly HashSet<string> prefixes = new HashSet<string>(StringComparer.Ordinal);
        private BluetoothLEAdvertisementWatcher watcher;
        private DateTime lastWanted = DateTime.MinValue;
        private Timer idleTimer;
        private static readonly TimeSpan idleAfter = TimeSpan.FromSeconds(60);
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public string LastError { get; private set; }

        public void Listen(string namePrefix)
        {
            if (string.IsNullOrEmpty(namePrefix))
                return;

            lock (locker)
            {
                prefixes.Add(namePrefix);
                lastWanted = DateTime.UtcNow;
                try
                {
                    if (watcher != null && watcher.Status == BluetoothLEAdvertisementWatcherStatus.Aborted)
                        Release();

                    if (watcher == null)
                    {
                        watcher = new BluetoothLEAdvertisementWatcher();
                        watcher.ScanningMode = BluetoothLEScanningMode.Active;
                        watcher.Received += Watcher_Received;
                        watcher.Stopped += Watcher_Stopped;
                    }

                    if (watcher.Status != BluetoothLEAdvertisementWatcherStatus.Started)
                    {
                        watcher.Start();
                        LastError = null;
                        log.Debug("Listening to the advertisements of the motion sensors.");
                    }

                    if (idleTimer == null)
                        idleTimer = new Timer(IdleCheck, null, 5000, 5000);
                }
                catch (Exception e)
                {
                    LastError = e.Message;
                    log.Error("Could not listen to the advertisements of the motion sensors.", e);
                    Release();
                }
            }
        }

        public IList<MotionSensorSighting> Heard(TimeSpan maxAge)
        {
            DateTime limit = DateTime.UtcNow - maxAge;
            lock (locker)
            {
                return sightings.Values
                    .Where(s => s.LastSeen >= limit && !string.IsNullOrEmpty(s.Name))
                    .OrderByDescending(s => s.Rssi)
                    .Select(s => s.Copy())
                    .ToList();
            }
        }

        public IMotionSensorLink Open(ulong address, Guid service, Guid writeCharacteristic, Guid notifyCharacteristic)
        {
            return new MotionSensorLink(address, service, writeCharacteristic, notifyCharacteristic);
        }

        private void Watcher_Received(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
        {
            try
            {
                string name = args.Advertisement.LocalName;
                lock (locker)
                {
                    // The name comes in the scan response, apart from the advertisement: the address joins them.
                    MotionSensorSighting sighting;
                    bool known = sightings.TryGetValue(args.BluetoothAddress, out sighting);
                    bool named = !string.IsNullOrEmpty(name) && prefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal));
                    if (!known && !named)
                        return;

                    if (!known)
                    {
                        sighting = new MotionSensorSighting { Address = args.BluetoothAddress, Name = "" };
                        sightings[args.BluetoothAddress] = sighting;
                        log.DebugFormat("Motion sensor heard: {0:X12}.", args.BluetoothAddress);
                    }

                    if (named)
                        sighting.Name = name;

                    sighting.Rssi = args.RawSignalStrengthInDBm;
                    sighting.LastSeen = DateTime.UtcNow;
                }
            }
            catch (Exception e)
            {
                log.Error("Error while reading the advertisement of a motion sensor.", e);
            }
        }

        private void Watcher_Stopped(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs args)
        {
            if (args.Error != BluetoothError.Success)
            {
                LastError = args.Error.ToString();
                log.ErrorFormat("The listening to the motion sensors stopped: {0}.", args.Error);
            }
        }

        private void IdleCheck(object state)
        {
            lock (locker)
            {
                if (DateTime.UtcNow - lastWanted < idleAfter)
                    return;

                Release();
                log.Debug("Stopped listening to the advertisements of the motion sensors.");
            }
        }

        /// <summary>Stops listening (under the lock).</summary>
        private void Release()
        {
            if (idleTimer != null)
            {
                idleTimer.Dispose();
                idleTimer = null;
            }

            if (watcher == null)
                return;

            try
            {
                watcher.Received -= Watcher_Received;
                watcher.Stopped -= Watcher_Stopped;
                if (watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started)
                    watcher.Stop();
            }
            catch (Exception e)
            {
                log.Error("Error while stopping the listening to the motion sensors.", e);
            }

            watcher = null;
        }
    }

    /// <summary>
    /// (Swim 2.55.0) The link to one motion sensor: its service, the characteristic of the commands (written with response when it
    /// takes it) and the one of the notifications. Windows is asked to hold the connection while it is used (a kept session); after a
    /// loss everything is let go and the next ConnectAsync starts again from the device (a sensor that restarted forgot its subscriptions).
    /// (2.55.4) What Windows says of the connection (its interval, the size of a packet) and a connection made for throughput asked
    /// for the transfer of a log (Windows 11).
    /// </summary>
    internal sealed class MotionSensorLink : IMotionSensorLink, IMotionSensorLinkTuning
    {
        private readonly Guid serviceUuid;
        private readonly Guid writeUuid;
        private readonly Guid notifyUuid;
        private readonly object locker = new object();
        private readonly SemaphoreSlim writeLock = new SemaphoreSlim(1, 1);
        private BluetoothLEDevice device;
        private GattDeviceService service;
        private GattCharacteristic write;
        private GattCharacteristic notify;
        private GattSession session;
        private bool connected;
        private bool disposed;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public ulong Address { get; private set; }

        public bool IsConnected
        {
            get
            {
                lock (locker)
                    return connected;
            }
        }

        public event Action<byte[]> Notified;
        public event EventHandler ConnectionChanged;

        public MotionSensorLink(ulong address, Guid service, Guid writeCharacteristic, Guid notifyCharacteristic)
        {
            Address = address;
            serviceUuid = service;
            writeUuid = writeCharacteristic;
            notifyUuid = notifyCharacteristic;
        }

        public async Task<string> ConnectAsync(CancellationToken token)
        {
            lock (locker)
            {
                if (disposed)
                    return "closed";
            }

            Release();

            BluetoothLEDevice found;
            try
            {
                found = await BluetoothLEDevice.FromBluetoothAddressAsync(Address).AsTask(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                return "device: " + e.Message;
            }

            if (found == null)
                return "Windows gave no device";

            // Windows holds the connection while the session is kept (between the start and the end of an attempt nothing is said).
            GattSession kept = null;
            try
            {
                kept = await GattSession.FromDeviceIdAsync(found.BluetoothDeviceId).AsTask(token).ConfigureAwait(false);
                if (kept != null)
                    kept.MaintainConnection = true;
            }
            catch (OperationCanceledException)
            {
                found.Dispose();
                throw;
            }
            catch (Exception e)
            {
                log.Debug("Could not keep the session of the motion sensor.", e);
            }

            lock (locker)
            {
                device = found;
                session = kept;
            }

            try
            {
                GattDeviceServicesResult services = await found.GetGattServicesForUuidAsync(serviceUuid, BluetoothCacheMode.Uncached).AsTask(token).ConfigureAwait(false);
                if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0)
                {
                    string status = services.Status + " (" + services.Services.Count + " found)";
                    Release();
                    return "service: " + status;
                }

                GattDeviceService s = services.Services[0];
                for (int i = 1; i < services.Services.Count; i++)
                    services.Services[i].Dispose();

                lock (locker)
                    service = s;

                GattCharacteristicsResult characteristics = await s.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(token).ConfigureAwait(false);
                if (characteristics.Status != GattCommunicationStatus.Success)
                {
                    Release();
                    return "characteristics: " + characteristics.Status;
                }

                GattCharacteristic w = characteristics.Characteristics.FirstOrDefault(c => c.Uuid == writeUuid);
                GattCharacteristic n = characteristics.Characteristics.FirstOrDefault(c => c.Uuid == notifyUuid);
                if (w == null || n == null)
                {
                    Release();
                    return "characteristics missing";
                }

                n.ValueChanged += Notify_ValueChanged;
                lock (locker)
                {
                    write = w;
                    notify = n;
                }

                GattCommunicationStatus subscribed = await n.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(token).ConfigureAwait(false);
                if (subscribed != GattCommunicationStatus.Success)
                {
                    Release();
                    return "notifications: " + subscribed;
                }

                found.ConnectionStatusChanged += Device_ConnectionStatusChanged;
                bool closed;
                lock (locker)
                {
                    closed = disposed;
                    connected = !closed;
                }

                if (closed)
                {
                    Release();
                    return "closed";
                }
            }
            catch (OperationCanceledException)
            {
                Release();
                throw;
            }
            catch (Exception e)
            {
                Release();
                return "connection: " + e.Message;
            }

            log.DebugFormat("Connected to the motion sensor {0:X12}.", Address);
            Raise();
            return null;
        }

        public void Disconnect()
        {
            Release();
        }

        public void Dispose()
        {
            lock (locker)
                disposed = true;

            Release();
        }

        public async Task<bool> WriteAsync(byte[] data)
        {
            GattCharacteristic w;
            lock (locker)
                w = connected ? write : null;

            if (w == null || data == null)
                return false;

            await writeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                GattWriteOption option = w.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write) ?
                    GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse;
                GattCommunicationStatus status = await w.WriteValueAsync(GoProBuffers.FromBytes(data), option).AsTask().ConfigureAwait(false);
                return status == GattCommunicationStatus.Success;
            }
            catch (Exception e)
            {
                log.Debug("Could not write to the motion sensor.", e);
                return false;
            }
            finally
            {
                writeLock.Release();
            }
        }

        private void Notify_ValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
        {
            try
            {
                byte[] packet = GoProBuffers.ToBytes(args.CharacteristicValue);
                Action<byte[]> handler = Notified;
                if (handler != null && packet.Length > 0)
                    handler(packet);
            }
            catch (Exception e)
            {
                log.Error("Error while reading a notification of the motion sensor.", e);
            }
        }

        private void Device_ConnectionStatusChanged(BluetoothLEDevice sender, object args)
        {
            try
            {
                if (sender.ConnectionStatus != BluetoothConnectionStatus.Disconnected)
                    return;

                bool was;
                lock (locker)
                {
                    was = connected;
                    connected = false;
                }

                if (was)
                {
                    log.DebugFormat("The motion sensor {0:X12} was lost.", Address);
                    Raise();
                }
            }
            catch (Exception e)
            {
                log.Error("Error with the connection status of the motion sensor.", e);
            }
        }

        /// <summary>Lets the Bluetooth objects go (the connection ends with them, and the subscriptions of the sensor with it).</summary>
        private void Release()
        {
            BluetoothLEDevice d;
            GattDeviceService s;
            GattCharacteristic n;
            GattSession k;
            bool was;
            lock (locker)
            {
                d = device;
                s = service;
                n = notify;
                k = session;
                was = connected;
                device = null;
                service = null;
                write = null;
                notify = null;
                session = null;
                connected = false;
            }

            if (n != null)
            {
                try { n.ValueChanged -= Notify_ValueChanged; }
                catch (Exception) { }
            }

            if (k != null)
            {
                try
                {
                    k.MaintainConnection = false;
                    k.Dispose();
                }
                catch (Exception) { }
            }

            if (s != null)
            {
                try { s.Dispose(); }
                catch (Exception) { }
            }

            if (d != null)
            {
                try
                {
                    d.ConnectionStatusChanged -= Device_ConnectionStatusChanged;
                    d.Dispose();
                }
                catch (Exception) { }
            }

            if (was)
                Raise();
        }

        private void Raise()
        {
            EventHandler handler = ConnectionChanged;
            if (handler == null)
                return;

            try { handler(this, EventArgs.Empty); }
            catch (Exception e) { log.Error("Error in a listener of the motion sensor link.", e); }
        }

        #region The connection parameters (Windows 11)
        /// <summary>The link now, for the log: its interval, latency and timeout, its PHY (Windows 11) and the size of a packet; "" when not connected.</summary>
        public string Describe()
        {
            BluetoothLEDevice d;
            GattSession k;
            lock (locker)
            {
                d = connected ? device : null;
                k = session;
            }

            if (d == null)
                return "";

            List<string> parts = new List<string>();
            string link = BleParameters.Describe(d);
            if (link.Length > 0)
                parts.Add(link);

            try
            {
                if (k != null)
                    parts.Add("packets of " + k.MaxPduSize.ToString(CultureInfo.InvariantCulture) + " bytes");
            }
            catch (Exception)
            {
            }

            return string.Join(", ", parts);
        }

        /// <summary>Asks Windows for a connection made for throughput until the result is disposed (null: not asked; why in `said`).</summary>
        public IDisposable Faster(out string said)
        {
            BluetoothLEDevice d;
            lock (locker)
                d = connected ? device : null;

            if (d == null)
            {
                said = "not connected";
                return null;
            }

            return BleParameters.Request(d, true, out said);
        }

        /// <summary>(Swim 2.55.4) What this Windows offers of the parameters of a connection (for the log and the checks).</summary>
        internal static string Probe()
        {
            return BleParameters.Probe();
        }
        #endregion
    }

    /// <summary>
    /// (Swim 2.55.4) The parameters of a Bluetooth LE connection as Windows 11 gives them (10.0.22000: BluetoothLEDevice.GetConnectionParameters,
    /// GetConnectionPhy and RequestPreferredConnectionParameters), by reflection: the library is built against Windows 10 2004, which has
    /// none of them; on Windows 10 nothing is read or asked. Looked up once. (2.55.5) For the sensor (a connection made for throughput
    /// while its log comes down) and for the cameras (a lighter one meanwhile, so that they leave the radio to the sensor).
    /// </summary>
    internal static class BleParameters
    {
        private static readonly object locker = new object();
        private static bool looked;
        private static MethodInfo getParameters;
        private static MethodInfo getPhy;
        private static MethodInfo requestParameters;
        private static object throughputOptimized;
        private static object powerOptimized;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>The connection now: "interval 15 ms, latency 0, timeout 4000 ms, PHY 2M" ("" when Windows says nothing).</summary>
        public static string Describe(BluetoothLEDevice d)
        {
            if (d == null)
                return "";

            LookUp();
            List<string> parts = new List<string>();
            if (getParameters != null)
            {
                try
                {
                    object p = getParameters.Invoke(d, null);
                    object interval = p != null ? Property(p, "ConnectionInterval") : null;
                    object latency = p != null ? Property(p, "ConnectionLatency") : null;
                    object timeout = p != null ? Property(p, "LinkTimeout") : null;
                    if (interval != null && latency != null && timeout != null)
                    {
                        // The interval in steps of 1.25 ms, the timeout in steps of 10 ms (Bluetooth).
                        parts.Add(string.Format(CultureInfo.InvariantCulture, "interval {0:0.##} ms, latency {1}, timeout {2:0} ms",
                            Convert.ToDouble(interval, CultureInfo.InvariantCulture) * 1.25, latency, Convert.ToDouble(timeout, CultureInfo.InvariantCulture) * 10));
                    }
                    else
                    {
                        parts.Add("parameters not readable");
                    }
                }
                catch (Exception e)
                {
                    parts.Add("parameters: " + Inner(e).Message);
                }
            }

            if (getPhy != null)
            {
                try
                {
                    object phy = getPhy.Invoke(d, null);
                    string tx = phy != null ? PhyText(Property(phy, "TransmitInfo")) : "?";
                    string rx = phy != null ? PhyText(Property(phy, "ReceiveInfo")) : "?";
                    parts.Add(tx == rx ? "PHY " + tx : "PHY tx " + tx + " rx " + rx);
                }
                catch (Exception e)
                {
                    parts.Add("PHY: " + Inner(e).Message);
                }
            }

            return string.Join(", ", parts);
        }

        /// <summary>
        /// Asks Windows for connection parameters made for throughput (`throughput`) or lighter ones (PowerOptimized: fewer events, room for
        /// other connections) until the result is disposed; null when it could not be asked (why in `said`).
        /// </summary>
        public static IDisposable Request(BluetoothLEDevice d, bool throughput, out string said)
        {
            LookUp();
            object wanted = throughput ? throughputOptimized : powerOptimized;
            string name = throughput ? "throughput" : "lighter";
            if (d == null || requestParameters == null || wanted == null)
            {
                said = d == null ? "not connected" : "not on this Windows";
                return null;
            }

            try
            {
                object request = requestParameters.Invoke(d, new object[] { wanted });
                object status = request != null ? Property(request, "Status") : null;
                said = name + " asked: " + (status != null ? status.ToString() : "?");
                IDisposable held = request as IDisposable;
                if (held == null && request != null)
                    said += " (not held)";

                return held;
            }
            catch (Exception e)
            {
                said = name + ": " + Inner(e).Message;
                return null;
            }
        }

        /// <summary>What this Windows offers (for the log and the checks).</summary>
        public static string Probe()
        {
            LookUp();
            return string.Format(CultureInfo.InvariantCulture, "read {0}, asked {1}, throughput {2}, lighter {3}, PHY {4}", getParameters != null,
                requestParameters != null, throughputOptimized != null, powerOptimized != null, getPhy != null);
        }

        private static string PhyText(object info)
        {
            if (info == null)
                return "?";

            if (Property(info, "IsUncoded2MPhy") is bool two && two)
                return "2M";
            if (Property(info, "IsUncoded1MPhy") is bool one && one)
                return "1M";
            if (Property(info, "IsCodedPhy") is bool coded && coded)
                return "coded";
            return "?";
        }

        private static void LookUp()
        {
            lock (locker)
            {
                if (looked)
                    return;

                looked = true;
                try
                {
                    Type deviceType = typeof(BluetoothLEDevice);
                    getParameters = deviceType.GetMethod("GetConnectionParameters", Type.EmptyTypes);
                    getPhy = deviceType.GetMethod("GetConnectionPhy", Type.EmptyTypes);
                    Type preferred = FindType(deviceType, "Windows.Devices.Bluetooth.BluetoothLEPreferredConnectionParameters");
                    if (preferred != null)
                    {
                        requestParameters = deviceType.GetMethod("RequestPreferredConnectionParameters", new[] { preferred });
                        PropertyInfo fast = preferred.GetProperty("ThroughputOptimized", BindingFlags.Public | BindingFlags.Static);
                        throughputOptimized = fast != null ? fast.GetValue(null, null) : null;
                        PropertyInfo light = preferred.GetProperty("PowerOptimized", BindingFlags.Public | BindingFlags.Static);
                        powerOptimized = light != null ? light.GetValue(null, null) : null;
                    }
                }
                catch (Exception e)
                {
                    log.WarnFormat("Motion sensor link: the connection parameters of Windows 11 could not be looked up: {0}", Inner(e).Message);
                }

                log.WarnFormat("Motion sensor link: the connection parameters of Windows {0} (read {1}, asked {2}, PHY {3}).",
                    getParameters != null && requestParameters != null && throughputOptimized != null ? "can be read and asked" : "are not all there",
                    getParameters != null, requestParameters != null && throughputOptimized != null && powerOptimized != null, getPhy != null);
            }
        }

        private static Type FindType(Type sibling, string name)
        {
            Type found = null;
            try { found = sibling.Assembly.GetType(name, false); }
            catch (Exception) { }

            foreach (string assembly in new[] { "Windows.Devices", "Windows" })
            {
                if (found != null)
                    break;

                try { found = Type.GetType(name + ", " + assembly + ", ContentType=WindowsRuntime", false); }
                catch (Exception) { }
            }

            return found;
        }

        private static object Property(object o, string name)
        {
            PropertyInfo p = o.GetType().GetProperty(name);
            return p != null ? p.GetValue(o, null) : null;
        }

        private static Exception Inner(Exception e)
        {
            while (e is TargetInvocationException && e.InnerException != null)
                e = e.InnerException;

            return e;
        }
    }
}
