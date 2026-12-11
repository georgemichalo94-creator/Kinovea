#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace Kinovea.Camera.GoPro
{
    /// <summary>The state of the link with a camera.</summary>
    internal enum GoProLink
    {
        Idle,
        NoBluetooth,
        BluetoothOff,
        Searching,
        Connecting,
        Pairing,
        NeedsPairing,
        Connected
    }

    /// <summary>What a screen shows of a camera at one moment (a copy, safe on any thread).</summary>
    internal sealed class GoProState
    {
        public string Alias;
        public string BleName;
        public string ModelName;
        public string Firmware;
        public GoProLink Link;
        public double LinkSeconds;
        public string Problem;

        public bool Recording;
        public bool CommandPending;
        public long RecordingSeconds;
        public double LastStartOffset = double.NaN;
        public DateTime LastStartAt = DateTime.MinValue;

        public int BatteryPercent = -1;
        public int BatteryBars = -1;
        public bool Hot;
        public bool Cold;
        public bool Busy;
        public int PrimaryStorage = -1;
        public long RemainingVideoSeconds = -1;
        public long SdRemainingKB = -1;
        public bool SdSpeedError;
        public bool WifiOn;

        public int Resolution = -1;
        public int Fps = -1;
        public int Lens = -1;
        public int AntiFlicker = -1;
        public int Hypersmooth = -1;

        public short Rssi;
        public DateTime ClockSetAt = DateTime.MinValue;
        public bool PreviewOn;

        /// <summary>The seconds before the live image closes by itself (-1 when it is not on).</summary>
        public int PreviewSecondsLeft = -1;

        /// <summary>How an action went (a set of settings), for a while; amber when something did not go.</summary>
        public string Notice;
        public bool NoticeError;
    }

    /// <summary>
    /// (Swim 2.20.0) The Bluetooth connection with one GoPro (HERO9 Black and later, the Open GoPro interface): pairing the first time,
    /// the commands (shutter, clock, Wi-Fi), the statuses and settings pushed by the camera, the keep alive every 3 s, and the
    /// connection again when it is lost. One object per camera, shared by the screens that show it.
    /// </summary>
    internal sealed class GoProDevice
    {
        #region Registry
        private static readonly object registryLock = new object();
        private static readonly Dictionary<ulong, GoProDevice> registry = new Dictionary<ulong, GoProDevice>();

        /// <summary>The camera at this address, connected while at least one screen holds it.</summary>
        public static GoProDevice Acquire(ulong address)
        {
            GoProDevice device;
            bool begin;
            lock (registryLock)
            {
                if (!registry.TryGetValue(address, out device))
                {
                    device = new GoProDevice(address);
                    registry[address] = device;
                }

                device.refs++;
                begin = device.refs == 1;
            }

            if (begin)
                device.Begin();

            return device;
        }

        /// <summary>A screen lets the camera go; the connection ends with the last one (the recording on the camera goes on).</summary>
        public void Release()
        {
            lock (registryLock)
            {
                if (refs == 0)
                    return;

                refs--;
                if (refs > 0)
                    return;
            }

            End();
        }

        /// <summary>The cameras held by a screen now.</summary>
        public static List<GoProDevice> Active()
        {
            lock (registryLock)
            {
                return registry.Values.Where(d => d.refs > 0).ToList();
            }
        }

        /// <summary>The camera at this address if a screen holds it, else null.</summary>
        public static GoProDevice FindActive(ulong address)
        {
            lock (registryLock)
            {
                GoProDevice device;
                return registry.TryGetValue(address, out device) && device.refs > 0 ? device : null;
            }
        }
        #endregion

        #region Events and properties
        /// <summary>The recording of the camera (or what was asked of it while a command is on its way) changed. Any thread.</summary>
        public event EventHandler RecordingChanged;

        public ulong Address { get; private set; }

        public bool IsConnected
        {
            get { lock (locker) { return connected; } }
        }

        /// <summary>(2.21.0) The serial number of the camera (from its connection; "" before).</summary>
        public string SerialNumber
        {
            get { lock (locker) { return serialNumber ?? ""; } }
        }

        /// <summary>(2.21.0) Seconds from the start command of that time to the camera recording (NaN: not measured for it).</summary>
        public double StartOffsetOf(DateTime commandTime)
        {
            lock (locker)
            {
                if (commandTime == DateTime.MinValue || lastCommandTime != commandTime || lastStartAt < commandTime)
                    return double.NaN;

                return lastStartOffset;
            }
        }

        /// <summary>(2.21.0) The time of the last start command the camera did not do (MinValue when none).</summary>
        public DateTime FailedStart
        {
            get { lock (locker) { return failedStart; } }
        }

        /// <summary>(2.21.0) The model ("HERO9 Black"; "" before the first connection).</summary>
        public string ModelName
        {
            get { lock (locker) { return modelName ?? ""; } }
        }

        /// <summary>The camera records (what it says; while a command is on its way, what was asked).</summary>
        public bool EffectiveRecording
        {
            get { lock (locker) { return EffectiveUnlocked(); } }
        }
        #endregion

        #region Members
        private int refs;
        private readonly object locker = new object();
        private CancellationTokenSource cancel;
        private Task loop;

        // Bluetooth objects (set by the connection, read under the lock).
        private BluetoothLEDevice ble;
        private GattSession session;
        private readonly List<GattDeviceService> services = new List<GattDeviceService>();
        private GattCharacteristic command;
        private GattCharacteristic commandResponse;
        private GattCharacteristic settings;
        private GattCharacteristic settingsResponse;
        private GattCharacteristic query;
        private GattCharacteristic queryResponse;
        private GattCharacteristic networkCommand;
        private GattCharacteristic networkResponse;
        private GattCharacteristic wifiSsid;
        private GattCharacteristic wifiPassword;
        private readonly SemaphoreSlim writeLock = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, TaskCompletionSource<byte[]>> pending = new Dictionary<string, TaskCompletionSource<byte[]>>();
        private readonly Dictionary<Guid, GoProAssembler> assemblers = new Dictionary<Guid, GoProAssembler>();

        // State (under the lock).
        private bool connected;
        private bool lostSignal;
        private GoProLink link = GoProLink.Idle;
        private DateTime linkSince = DateTime.UtcNow;
        private string problem;
        private DateTime problemUntil = DateTime.MinValue;
        private string notice;
        private bool noticeError;
        private DateTime noticeUntil = DateTime.MinValue;
        private int applying;
        private string modelName;
        private string firmware;
        private string serialNumber;
        private int batteryPercent = -1;
        private int batteryBars = -1;
        private int primaryStorage = -1;
        private long remainingVideo = -1;
        private long sdRemainingKB = -1;
        private long encodingSeconds = -1;
        private bool hot;
        private bool cold;
        private bool busy;
        private bool encoding;
        private bool encodingKnown;
        private bool apOn;
        private bool sdSpeedError;
        private int resolution = -1;
        private int fps = -1;
        private int lens = -1;
        private int antiFlicker = -1;
        private int hypersmooth = -1;
        private DateTime clockSetAt = DateTime.MinValue;
        private DateTime encodingSince = DateTime.MinValue;
        private bool desiredRecording;
        private DateTime pendingUntil = DateTime.MinValue;
        private DateTime lastCommandTime = DateTime.MinValue;
        private bool lastCommandStart;
        private DateTime failedStart = DateTime.MinValue;
        private double lastStartOffset = double.NaN;
        private DateTime lastStartAt = DateTime.MinValue;
        private bool reportedRecording;
        private bool previewWanted;

        // (2.55.1) The Wi-Fi of the camera is on for a download of its videos (from the moment it is asked until the download ends): a
        // recording asked meanwhile turns it off before it starts.
        private bool downloadWifi;

        // (2.22.0) A stop asked while the camera could not be reached (under the water): it waits and goes as soon as the camera is
        // connected again, and the screens show the recording stopped from the press. The moment the connection was lost, the last
        // time the search was written to the log (every 30 s), and a wake of the search when the camera is heard (out of the water).
        private bool stopWaiting;
        private DateTime stopWaitingSince = DateTime.MinValue;
        private DateTime lostAt = DateTime.MinValue;
        private DateTime lostLoggedAt = DateTime.MinValue;
        private TaskCompletionSource<bool> heardAgain = new TaskCompletionSource<bool>();
        private int attemptsSinceLoss;
        private string lastNote;
        private DateTime lastNoteAt = DateTime.MinValue;

        // (2.22.0) A HERO9 often ignores the plain connection of the computer outside pairing mode, but it takes the one that Windows
        // holds itself (a kept session): at the pool (12.11.2026) the HERO9 reconnected 5 times out of 6 without pairing, in 5 s to
        // 2 min, the kept session from the third attempt. A HERO9 now has a kept session from its first attempt, kept between the
        // attempts (Windows looks for it in the background); pairing mode stays the way to connect at once. A HERO12 connects by
        // itself in 6–7 s. The steps of a first connection that does not come go to the log from the third attempt (at most 12 lines).
        private int attemptsSinceBegin;
        private int firstNotes;
        private int heardModel = -1;
        private GattSession searchSession;
        private static readonly object pairedLock = new object();
        private static bool adapterLogged;

        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        #endregion

        private GoProDevice(ulong address)
        {
            Address = address;
            GoProScanner.Heard += Scanner_Heard;
        }

        /// <summary>(2.22.0) The camera is heard (it advertises, so it is not connected): the search tries at once.</summary>
        private void Scanner_Heard(ulong address)
        {
            if (address != Address)
                return;

            TaskCompletionSource<bool> tcs;
            lock (locker)
            {
                if (connected)
                    return;

                tcs = heardAgain;
            }

            tcs.TrySetResult(true);
        }

        #region Life
        private void Begin()
        {
            lock (locker)
            {
                attemptsSinceBegin = 0;
                firstNotes = 0;
            }

            Task previous = loop;
            cancel = new CancellationTokenSource();
            CancellationToken token = cancel.Token;
            loop = Task.Run(async () =>
            {
                // The previous connection of this camera finishes first.
                if (previous != null)
                {
                    try { await previous.ConfigureAwait(false); }
                    catch (Exception) { }
                }

                await RunAsync(token).ConfigureAwait(false);
            });
        }

        private void End()
        {
            if (cancel != null)
                cancel.Cancel();
        }

        private async Task RunAsync(CancellationToken token)
        {
            int ticks = 0;
            int failures = 0;
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (!IsConnected)
                    {
                        GoProScanner.Want();
                        LogSearch();
                        await ConnectAsync(token).ConfigureAwait(false);
                        ticks = 0;
                        failures = 0;
                    }
                    else
                    {
                        bool lost;
                        lock (locker)
                            lost = lostSignal;

                        if (lost)
                        {
                            bool wasRecording;
                            lock (locker)
                            {
                                wasRecording = encoding;
                                lostAt = DateTime.UtcNow;
                                lostLoggedAt = DateTime.UtcNow;
                            }

                            log.WarnFormat("GoPro {0:X12}: the connection was lost (recording: {1}).", Address, wasRecording);
                            GoProScanner.Verbose(TimeSpan.FromMinutes(5));
                            DisconnectGatt();
                            SetNotReached();
                        }
                        else
                        {
                            // The keep alive every 3 s; the main statuses asked again every 15 s in case a change was not pushed.
                            bool ok = await WriteAsync(Get(c => c.settings), new byte[] { GoProIds.SettingLed, 0x01, GoProIds.KeepAliveValue }).ConfigureAwait(false);
                            failures = ok ? 0 : failures + 1;
                            if (failures >= 3)
                            {
                                lock (locker)
                                    lostSignal = true;
                            }
                            else if (ticks % 5 == 4)
                            {
                                await QueryStatusesAsync(MainStatuses).ConfigureAwait(false);
                            }

                            // (2.22.0) A stop that waited and was not taken at the connection: tried again.
                            bool waits;
                            lock (locker)
                                waits = stopWaiting;

                            if (ok && waits)
                                await DeliverWaitingStopAsync().ConfigureAwait(false);

                            ticks++;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception e)
                {
                    // The details go to the log; the screen says what happens next.
                    log.Error(string.Format("Error with the GoPro {0:X12}.", Address), e);
                    DisconnectGatt();
                    SetLink(GoProLink.Searching, GoProText.T("Η σύνδεση δεν ολοκληρώθηκε: ξαναδοκιμάζεται σε λίγα δευτερόλεπτα…",
                        "The connection did not complete: it is tried again in a few seconds…"));
                }

                try
                {
                    if (IsConnected)
                    {
                        await Task.Delay(3000, token).ConfigureAwait(false);
                    }
                    else
                    {
                        // (2.22.0) Looked for again after 1 to 2 s: at once when the camera is heard (out of the water).
                        TaskCompletionSource<bool> tcs;
                        lock (locker)
                        {
                            if (heardAgain.Task.IsCompleted)
                                heardAgain = new TaskCompletionSource<bool>();

                            tcs = heardAgain;
                        }

                        await Task.Delay(1000, token).ConfigureAwait(false);
                        await Task.WhenAny(Task.Delay(1000, token), tcs.Task).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            DisconnectGatt();
            SetLink(GoProLink.Idle, null);
        }
        #endregion

        #region Connection
        private async Task ConnectAsync(CancellationToken token)
        {
            // The Bluetooth of the computer.
            BluetoothAdapter adapter = await BluetoothAdapter.GetDefaultAsync().AsTask(token).ConfigureAwait(false);
            if (adapter == null || !adapter.IsLowEnergySupported)
            {
                SetLink(GoProLink.NoBluetooth, GoProText.T("Δεν βρέθηκε Bluetooth στον υπολογιστή.", "No Bluetooth was found on this computer."));
                return;
            }

            try
            {
                Radio radio = await adapter.GetRadioAsync().AsTask(token).ConfigureAwait(false);
                if (radio != null && radio.State != RadioState.On)
                {
                    SetLink(GoProLink.BluetoothOff, GoProText.T("Το Bluetooth του υπολογιστή είναι κλειστό: άνοιξέ το από τις ρυθμίσεις των Windows.",
                        "The Bluetooth of the computer is off: turn it on in the settings of Windows."));
                    return;
                }
            }
            catch (Exception)
            {
                // The state of the radio is not always given to desktop programs.
            }

            LogAdapter(adapter);
            GoProSighting heardNow = GoProScanner.Find(Address);
            bool pairingModeNow = InPairingMode();
            bool onlyInPairingMode;
            lock (locker)
            {
                if (heardNow != null && heardNow.ModelId >= 0)
                    heardModel = heardNow.ModelId;

                onlyInPairingMode = OnlyInPairingModeUnlocked();
            }

            // (2.22.0) A HERO9 out of pairing mode is still tried (in case it takes it), but its screen asks for pairing mode at once.
            if (onlyInPairingMode && !pairingModeNow)
                SetNotReached();
            else
                SetLink(GoProLink.Connecting, LostHint());
            bool afterLoss;
            int attempt;
            lock (locker)
            {
                afterLoss = lostAt != DateTime.MinValue || stopWaiting;
                if (afterLoss)
                    attemptsSinceLoss++;

                attemptsSinceBegin++;
                attempt = afterLoss ? attemptsSinceLoss : attemptsSinceBegin;
            }

            // (2.22.0) A first connection that does not come: what is heard goes to the log for 2 minutes.
            if (!afterLoss && attempt == 3)
                GoProScanner.Verbose(TimeSpan.FromMinutes(2));

            BluetoothLEDevice device = await BluetoothLEDevice.FromBluetoothAddressAsync(Address).AsTask(token).ConfigureAwait(false);
            if (device == null)
            {
                Note("Windows gave no device");
                SetNotReached();
                return;
            }

            // Pairing, once per computer: the camera must be in pairing mode. (Windows can give a device without its information
            // while it is still being added: tried again at the next round.)
            DeviceInformation information = device.DeviceInformation;
            DeviceInformationPairing pairing = information != null ? information.Pairing : null;
            if (pairing == null)
            {
                device.Dispose();
                log.WarnFormat("The GoPro {0:X12} came without its pairing information: tried again.", Address);
                SetLink(GoProLink.Searching, GoProText.T("Η κάμερα βρέθηκε, η σύνδεση ξαναδοκιμάζεται…", "The camera was found, the connection is tried again…"));
                return;
            }

            bool inPairingMode = InPairingMode();
            bool pairedNow = false;
            if (!pairing.IsPaired)
            {
                if (!pairing.CanPair || !InPairingMode())
                {
                    Note("Windows says it is not paired (can pair: " + pairing.CanPair + ")");
                    device.Dispose();
                    SetLink(GoProLink.NeedsPairing, PairingHint());
                    return;
                }

                SetLink(GoProLink.Pairing, GoProText.T("Σύζευξη με τον υπολογιστή…", "Pairing with the computer…"));
                DeviceInformationCustomPairing custom = pairing.Custom;
                DevicePairingResult result;
                custom.PairingRequested += Custom_PairingRequested;
                try
                {
                    DevicePairingKinds kinds = DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch | DevicePairingKinds.DisplayPin;
                    result = await custom.PairAsync(kinds, DevicePairingProtectionLevel.Encryption).AsTask(token).ConfigureAwait(false);
                }
                finally
                {
                    custom.PairingRequested -= Custom_PairingRequested;
                }

                DevicePairingResultStatus status = result != null ? result.Status : DevicePairingResultStatus.Failed;
                log.WarnFormat("Pairing with the GoPro {0:X12}: {1}.", Address, status);
                if (status != DevicePairingResultStatus.Paired && status != DevicePairingResultStatus.AlreadyPaired)
                {
                    device.Dispose();
                    SetLink(GoProLink.NeedsPairing, PairingHint() + " (" + status + ")");
                    return;
                }

                pairedNow = status == DevicePairingResultStatus.Paired;
            }

            // (2.22.0) After a loss, from the third attempt on: Windows is asked to hold the connection itself (a kept session) before the
            // services are asked, which reaches a camera that the plain query does not (a HERO9 out of the water that advertises).
            GattSession early = null;
            bool keepSearching;
            lock (locker)
            {
                keepSearching = OnlyInPairingModeUnlocked();
                if (keepSearching)
                {
                    early = searchSession;
                    searchSession = null;
                }
            }

            if (keepSearching && early != null)
            {
                // (2.22.0) The kept session of the previous attempt (Windows looked for the camera meanwhile).
                for (int i = 0; i < 4 && early.SessionStatus != GattSessionStatus.Active; i++)
                    await Task.Delay(500, token).ConfigureAwait(false);
            }
            else if (keepSearching || (afterLoss && attempt >= 3))
            {
                try
                {
                    early = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId).AsTask(token).ConfigureAwait(false);
                    if (early != null)
                    {
                        early.MaintainConnection = true;
                        for (int i = 0; i < 16 && early.SessionStatus != GattSessionStatus.Active; i++)
                            await Task.Delay(500, token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Note("kept session: " + e.Message);
                }
            }

            // The services of the camera: this is the connection itself.
            GattDeviceServicesResult found = await device.GetGattServicesForUuidAsync(GoProIds.ControlQueryService, BluetoothCacheMode.Uncached).AsTask(token).ConfigureAwait(false);
            if (found.Status != GattCommunicationStatus.Success || found.Services.Count == 0)
            {
                string linkNow;
                try { linkNow = device.ConnectionStatus.ToString(); }
                catch (Exception) { linkNow = "?"; }

                string addressType;
                try { addressType = device.BluetoothAddressType.ToString(); }
                catch (Exception) { addressType = "?"; }

                Note("services: " + found.Status + " (" + found.Services.Count + " found), link of Windows " + linkNow +
                    (early != null ? ", kept session " + early.SessionStatus : "") + ", address " + addressType);
                KeepOrDrop(early, keepSearching);
                device.Dispose();
                if (found.Status == GattCommunicationStatus.AccessDenied)
                    SetLink(GoProLink.NeedsPairing, PairingHint());
                else
                    SetNotReached();

                return;
            }

            lock (locker)
            {
                ble = device;
                services.Add(found.Services[0]);
            }

            device.ConnectionStatusChanged += Device_ConnectionStatusChanged;

            GattCharacteristicsResult characteristics = await found.Services[0].GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(token).ConfigureAwait(false);
            if (characteristics.Status != GattCommunicationStatus.Success)
            {
                Note("characteristics: " + characteristics.Status);
                KeepOrDrop(early, keepSearching);
                Fail(characteristics.Status);
                return;
            }

            lock (locker)
            {
                foreach (GattCharacteristic c in characteristics.Characteristics)
                {
                    if (c.Uuid == GoProIds.Command) command = c;
                    else if (c.Uuid == GoProIds.CommandResponse) commandResponse = c;
                    else if (c.Uuid == GoProIds.Settings) settings = c;
                    else if (c.Uuid == GoProIds.SettingsResponse) settingsResponse = c;
                    else if (c.Uuid == GoProIds.Query) query = c;
                    else if (c.Uuid == GoProIds.QueryResponse) queryResponse = c;
                }
            }

            if (Get(c => c.command) == null || Get(c => c.commandResponse) == null || Get(c => c.settings) == null ||
                Get(c => c.settingsResponse) == null || Get(c => c.query) == null || Get(c => c.queryResponse) == null)
            {
                Note("characteristics missing");
                KeepOrDrop(early, keepSearching);
                Fail(GattCommunicationStatus.Unreachable);
                return;
            }

            foreach (GattCharacteristic c in new GattCharacteristic[] { Get(x => x.commandResponse), Get(x => x.settingsResponse), Get(x => x.queryResponse) })
            {
                GattCommunicationStatus status = await c.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(token).ConfigureAwait(false);
                if (status != GattCommunicationStatus.Success)
                {
                    Note("notifications: " + status);
                    KeepOrDrop(early, keepSearching);
                    // Windows keeps a pairing that the camera forgot (a reset): it is dropped, the camera in pairing mode pairs again.
                    if ((status == GattCommunicationStatus.AccessDenied || status == GattCommunicationStatus.ProtocolError) && InPairingMode())
                    {
                        try { await device.DeviceInformation.Pairing.UnpairAsync().AsTask(token).ConfigureAwait(false); }
                        catch (Exception e) { log.Debug("Could not drop the old pairing.", e); }
                    }

                    Fail(status);
                    return;
                }

                c.ValueChanged += Response_ValueChanged;
            }

            // Optional services: the network management (the end of the pairing) and the Wi-Fi of the camera (the live image).
            await FindOptionalAsync(device, token).ConfigureAwait(false);

            try
            {
                GattSession s = early ?? await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId).AsTask(token).ConfigureAwait(false);
                if (s != null)
                {
                    s.MaintainConnection = true;
                    lock (locker)
                        session = s;
                }
            }
            catch (Exception e)
            {
                log.Debug("Could not keep the Bluetooth session.", e);
            }

            lock (locker)
            {
                connected = true;
                lostSignal = false;
            }

            SetLink(GoProLink.Connected, null);
            log.DebugFormat("Connected to the GoPro {0:X12}.", Address);

            DateTime lostSince;
            lock (locker)
            {
                lostSince = lostAt;
                lostAt = DateTime.MinValue;
            }

            if (lostSince != DateTime.MinValue)
                log.WarnFormat("GoPro {0:X12}: connected again {1:0} s after the loss (attempt {2}{3}).", Address, (DateTime.UtcNow - lostSince).TotalSeconds,
                    attempt, early != null ? ", kept session" : "");

            int attempts;
            lock (locker)
            {
                attempts = attemptsSinceBegin;
                attemptsSinceLoss = 0;
                attemptsSinceBegin = 0;
                firstNotes = 0;
                lastNote = null;
            }

            // (2.22.0) A stop that waited for the camera goes first (it records on meanwhile), then the preparation, then again if it
            // was not taken.
            await DeliverWaitingStopAsync().ConfigureAwait(false);
            await PrepareAsync(token, inPairingMode, pairedNow, attempts).ConfigureAwait(false);
            await DeliverWaitingStopAsync().ConfigureAwait(false);
        }

        private async Task FindOptionalAsync(BluetoothLEDevice device, CancellationToken token)
        {
            string networkNote = "not asked";
            try
            {
                GattDeviceServicesResult network = await device.GetGattServicesForUuidAsync(GoProIds.NetworkService, BluetoothCacheMode.Uncached).AsTask(token).ConfigureAwait(false);
                networkNote = "service " + network.Status + " (" + network.Services.Count + ")";
                if (network.Status == GattCommunicationStatus.Success && network.Services.Count > 0)
                {
                    lock (locker)
                        services.Add(network.Services[0]);

                    GattCharacteristicsResult chars = await network.Services[0].GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(token).ConfigureAwait(false);
                    networkNote += ", characteristics " + chars.Status;
                    if (chars.Status == GattCommunicationStatus.Success)
                    {
                        GattCharacteristic cmd = chars.Characteristics.FirstOrDefault(c => c.Uuid == GoProIds.NetworkCommand);
                        GattCharacteristic rsp = chars.Characteristics.FirstOrDefault(c => c.Uuid == GoProIds.NetworkResponse);
                        networkNote += " (" + string.Join(" ", chars.Characteristics.Select(c => c.Uuid.ToString("D").Substring(4, 4))) + ")";
                        if (cmd != null && rsp != null)
                        {
                            GattCommunicationStatus status = await rsp.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(token).ConfigureAwait(false);
                            networkNote += ", notifications " + status;
                            if (status == GattCommunicationStatus.Success)
                            {
                                rsp.ValueChanged += Response_ValueChanged;
                                lock (locker)
                                {
                                    networkCommand = cmd;
                                    networkResponse = rsp;
                                }
                            }
                        }
                    }
                }

                GattDeviceServicesResult wifi = await device.GetGattServicesForUuidAsync(GoProIds.WifiApService, BluetoothCacheMode.Uncached).AsTask(token).ConfigureAwait(false);
                if (wifi.Status == GattCommunicationStatus.Success && wifi.Services.Count > 0)
                {
                    lock (locker)
                        services.Add(wifi.Services[0]);

                    GattCharacteristicsResult chars = await wifi.Services[0].GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(token).ConfigureAwait(false);
                    if (chars.Status == GattCommunicationStatus.Success)
                    {
                        lock (locker)
                        {
                            wifiSsid = chars.Characteristics.FirstOrDefault(c => c.Uuid == GoProIds.WifiApSsid);
                            wifiPassword = chars.Characteristics.FirstOrDefault(c => c.Uuid == GoProIds.WifiApPassword);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                log.Debug("The optional services of the camera were not found.", e);
                networkNote += ", " + e.Message;
            }

            log.WarnFormat("GoPro {0:X12}: network management (the end of the pairing): {1}.", Address, networkNote);
        }

        /// <summary>
        /// After the connection: wait until the camera answers, finish the pairing, the clock of the computer, all the statuses and
        /// settings with their changes, the Wi-Fi off (unless the live image is on).
        /// </summary>
        private async Task PrepareAsync(CancellationToken token, bool inPairingMode, bool pairedNow, int attempts)
        {
            for (int i = 0; i < 10 && !token.IsCancellationRequested; i++)
            {
                byte[] info = await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdGetHardwareInfo, new byte[] { GoProIds.CmdGetHardwareInfo }, 1000).ConfigureAwait(false);
                if (info != null && info.Length >= 2 && info[1] == 0)
                {
                    ReadHardwareInfo(info);
                    break;
                }

                await Task.Delay(500, token).ConfigureAwait(false);
            }

            GattCharacteristic network = Get(c => c.networkCommand);
            byte[] finish = null;
            if (network != null)
            {
                // RequestPairingFinish { result = SUCCESS (0), phoneName = "Kinovea" } on the feature 0x03, action 0x01.
                byte[] name = Encoding.ASCII.GetBytes("Kinovea");
                List<byte> message = new List<byte> { GoProIds.FeatureWirelessManagement, GoProIds.ActionSetPairingState, 0x08, 0x00, 0x12, (byte)name.Length };
                message.AddRange(name);
                finish = await RequestAsync(network, GoProIds.NetworkResponse, GoProIds.FeatureWirelessManagement, message.ToArray(), 1500).ConfigureAwait(false);
            }

            // (2.22.0) How the camera keeps this computer (a HERO9 took it again only in pairing mode), in the log at each connection.
            await LogPairingAsync(network != null, finish, inPairingMode, pairedNow, attempts).ConfigureAwait(false);

            await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdSetThirdPartyClient, new byte[] { GoProIds.CmdSetThirdPartyClient }, 1000).ConfigureAwait(false);
            await SetClockAsync(token).ConfigureAwait(false);
            await LogClockAsync().ConfigureAwait(false);
            await RequestAsync(Get(c => c.query), GoProIds.QueryResponse, GoProIds.QueryRegisterStatuses, new byte[] { GoProIds.QueryRegisterStatuses }, 4000).ConfigureAwait(false);
            await RequestAsync(Get(c => c.query), GoProIds.QueryResponse, GoProIds.QueryRegisterSettings, new byte[] { GoProIds.QueryRegisterSettings }, 4000).ConfigureAwait(false);

            bool preview;
            lock (locker)
                preview = previewWanted;

            if (!preview && await SetWifiAsync(false).ConfigureAwait(false))
            {
                lock (locker)
                    downloadWifi = false;
            }
        }

        /// <summary>The clock of the camera from the computer, sent at the start of a second (the files of all the cameras then share it).</summary>
        private async Task SetClockAsync(CancellationToken token)
        {
            int wait = 1000 - DateTime.Now.Millisecond;
            if (wait > 0 && wait < 1000)
                await Task.Delay(wait, token).ConfigureAwait(false);

            DateTime now = DateTime.Now;
            byte[] message = new byte[]
            {
                GoProIds.CmdSetDateTime, 0x07,
                (byte)(now.Year >> 8), (byte)(now.Year & 0xFF), (byte)now.Month, (byte)now.Day, (byte)now.Hour, (byte)now.Minute, (byte)now.Second
            };

            byte[] response = await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdSetDateTime, message, 1500).ConfigureAwait(false);
            if (response != null && response.Length >= 2 && response[1] == 0)
            {
                lock (locker)
                    clockSetAt = now;
            }
        }

        /// <summary>
        /// (Swim 2.55.0) The clock of the camera read back after it was set, in the log, with its time zone when it has one (HERO11 and
        /// later): the times of its files on the card (for the videos of the recordings) are on this clock.
        /// </summary>
        private async Task LogClockAsync()
        {
            try
            {
                byte[] plain = await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdGetDateTime, new byte[] { GoProIds.CmdGetDateTime }, 1000).ConfigureAwait(false);
                DateTime now = DateTime.Now;
                string model;
                lock (locker)
                    model = modelName ?? "";

                // The time zone only from the HERO11 on (Open GoPro: not on a HERO9 or HERO10).
                string zone = "not on this model";
                if (model.IndexOf("HERO9", StringComparison.OrdinalIgnoreCase) < 0 && model.IndexOf("HERO10", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    byte[] local = await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdGetLocalDateTime, new byte[] { GoProIds.CmdGetLocalDateTime }, 1000).ConfigureAwait(false);
                    zone = ClockText(local, true);
                }

                log.DebugFormat("The clock of the GoPro {0:X12} ({1}): {2}; with its zone: {3}; the computer: {4}.", Address, model, ClockText(plain, false), zone,
                    now.ToString("dd/MM/yyyy HH:mm:ss.f", System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception e)
            {
                log.Debug("Could not read the clock of the camera.", e);
            }
        }

        /// <summary>The answer of the camera to Get Date Time (0x0E) or Get Local Date Time (0x10) as text: [id, status, length, year (2), month, day, hour, minute, second, …].</summary>
        internal static string ClockText(byte[] m, bool zone)
        {
            if (m == null)
                return "no answer";

            if (m.Length < 2 || m[1] != 0)
                return "refused (" + BitConverter.ToString(m) + ")";

            const int p = 3;
            if (m.Length < p + 7)
                return "? (" + BitConverter.ToString(m) + ")";

            int year = (m[p] << 8) | m[p + 1];
            int month = m[p + 2], day = m[p + 3], hour = m[p + 4], minute = m[p + 5], second = m[p + 6];
            if (year < 2000 || year > 2100 || month < 1 || month > 12 || day < 1 || day > 31 || hour > 23 || minute > 59 || second > 59)
                return "? (" + BitConverter.ToString(m) + ")";

            string text = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:00}/{1:00}/{2} {3:00}:{4:00}:{5:00}", day, month, year, hour, minute, second);
            if (zone && m.Length >= p + 10)
            {
                short offset = (short)((m[p + 7] << 8) | m[p + 8]);
                text += string.Format(System.Globalization.CultureInfo.InvariantCulture, " (UTC {0:+0;-0;0} min, summer time {1})", offset, m[p + 9]);
            }

            return text;
        }

        private void ReadHardwareInfo(byte[] message)
        {
            // [id, status, (length, value)…]: model number, model name, (deprecated), firmware, serial number, AP SSID, AP MAC.
            List<byte[]> fields = GoProPackets.ParseLengthValues(message, 2);
            lock (locker)
            {
                if (fields.Count > 1)
                    modelName = GoProPackets.Text(fields[1]);

                if (fields.Count > 3)
                    firmware = GoProPackets.Text(fields[3]);

                // (2.21.0) The serial number: the camera of a file of a card (it is written in its files too).
                if (fields.Count > 4)
                    serialNumber = GoProPackets.Text(fields[4]);
            }

            GoProSighting seen = GoProScanner.Find(Address);
            log.DebugFormat("The GoPro {0:X12} is \"{1}\", {2}, firmware {3}, serial number {4}.", Address, seen != null ? seen.Name : "?", modelName, firmware, serialNumber);
        }

        /// <summary>(2.22.0) A step of a connection that failed after a loss, in the log (the same one once every 30 s).</summary>
        private void Note(string what)
        {
            int attempt;
            string when;
            lock (locker)
            {
                bool afterLoss = lostAt != DateTime.MinValue || stopWaiting;

                // (2.22.0) A first connection that does not come: its steps too, from the third attempt (at most 12 lines).
                if (!afterLoss && (attemptsSinceBegin < 3 || firstNotes >= 12))
                    return;

                if (what == lastNote && (DateTime.UtcNow - lastNoteAt).TotalSeconds < 30)
                    return;

                lastNote = what;
                lastNoteAt = DateTime.UtcNow;
                attempt = afterLoss ? attemptsSinceLoss : attemptsSinceBegin;
                when = lostAt != DateTime.MinValue ? "after the loss" : (stopWaiting ? "with the stop waiting" : "to connect");
                if (!afterLoss)
                    firstNotes++;
            }

            log.WarnFormat("GoPro {0:X12}: attempt {1} {2}: {3}.", Address, attempt, when, what);
        }

        /// <summary>
        /// (2.22.0) The end of the pairing as the camera answered it and the pairing statuses (19 state: 4 completed; 20 last type;
        /// 21 last success, ms after boot; 27 remote; 28 legacy state; 31 connected devices), in the log at each connection.
        /// </summary>
        private async Task LogPairingAsync(bool hasNetwork, byte[] finish, bool inPairingMode, bool pairedNow, int attempts)
        {
            byte[] ids = new byte[] { 19, 20, 21, 27, 28, 31 };
            byte[] message = new byte[ids.Length + 1];
            message[0] = GoProIds.QueryGetStatuses;
            Array.Copy(ids, 0, message, 1, ids.Length);
            byte[] response = await RequestAsync(Get(c => c.query), GoProIds.QueryResponse, GoProIds.QueryGetStatuses, message, 2000).ConfigureAwait(false);
            Dictionary<int, byte[]> values = response != null && response.Length >= 2 ? GoProPackets.ParseTlv(response, 2) : new Dictionary<int, byte[]>();

            string model;
            lock (locker)
                model = modelName;

            string answer = !hasNetwork ? "not sent (no network management)" : (finish == null ? "no answer" : BitConverter.ToString(finish));
            log.WarnFormat("GoPro {0:X12} ({1}): connected at attempt {2}, in pairing mode {3}, paired now {4}; pairing finish {5}; pairing state {6}, last type {7}, last success {8}, remote {9}, legacy state {10}, connected devices {11}{12}.",
                Address, model ?? "?", attempts, inPairingMode, pairedNow, answer, StatusText(values, 19), StatusText(values, 20), StatusText(values, 21),
                StatusText(values, 27), StatusText(values, 28), StatusText(values, 31), response == null ? " (no answer)" : "");
        }

        private static string StatusText(Dictionary<int, byte[]> values, int id)
        {
            byte[] v;
            return values.TryGetValue(id, out v) ? GoProPackets.Number(v).ToString(System.Globalization.CultureInfo.InvariantCulture) : "–";
        }

        /// <summary>(2.22.0) The Bluetooth of the computer, once per session in the log.</summary>
        private static void LogAdapter(BluetoothAdapter adapter)
        {
            lock (pairedLock)
            {
                if (adapterLogged)
                    return;

                adapterLogged = true;
            }

            try
            {
                log.WarnFormat("Bluetooth of the computer: {0:X12}, LE secure connections {1}, central {2}, peripheral {3}.", adapter.BluetoothAddress,
                    adapter.AreLowEnergySecureConnectionsSupported, adapter.IsCentralRoleSupported, adapter.IsPeripheralRoleSupported);
            }
            catch (Exception e)
            {
                log.Debug("Could not describe the Bluetooth of the computer.", e);
            }
        }

        /// <summary>(2.22.0) The kept session of an attempt that did not connect: kept for the next attempt (a HERO9), else it goes.</summary>
        private void KeepOrDrop(GattSession s, bool keep)
        {
            if (s == null)
                return;

            if (keep)
            {
                GattSession old;
                lock (locker)
                {
                    old = searchSession;
                    searchSession = s;
                }

                if (old != null && old != s)
                    DropSession(old);

                return;
            }

            DropSession(s);
        }

        /// <summary>(2.22.0) A kept session of an attempt that did not connect goes.</summary>
        private static void DropSession(GattSession s)
        {
            if (s == null)
                return;

            try
            {
                s.MaintainConnection = false;
                s.Dispose();
            }
            catch (Exception)
            {
            }
        }

        private void Fail(GattCommunicationStatus status)
        {
            DisconnectGatt();
            if (status == GattCommunicationStatus.AccessDenied || status == GattCommunicationStatus.ProtocolError)
                SetLink(GoProLink.NeedsPairing, PairingHint());
            else
                SetNotReached();
        }

        /// <summary>The camera was heard in pairing mode in the last 20 s.</summary>
        private bool InPairingMode()
        {
            GoProSighting seen = GoProScanner.Find(Address);
            return seen != null && seen.Pairing && (DateTime.UtcNow - seen.LastSeen).TotalSeconds < 20;
        }

        private void Custom_PairingRequested(DeviceInformationCustomPairing sender, DevicePairingRequestedEventArgs args)
        {
            // GoPro pairs without a code ("just works").
            args.Accept();
        }

        private void Device_ConnectionStatusChanged(BluetoothLEDevice sender, object args)
        {
            try
            {
                if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
                {
                    lock (locker)
                    {
                        if (connected)
                            lostSignal = true;
                    }
                }
            }
            catch (Exception e)
            {
                log.Error("Error with the connection status of the camera.", e);
            }
        }

        /// <summary>Lets the Bluetooth objects go (the camera keeps recording if it does).</summary>
        private void DisconnectGatt()
        {
            List<GattCharacteristic> notified = new List<GattCharacteristic>();
            List<GattDeviceService> held;
            BluetoothLEDevice device;
            GattSession s;
            GattSession searching;
            List<TaskCompletionSource<byte[]>> waiting;
            lock (locker)
            {
                searching = searchSession;
                searchSession = null;
                foreach (GattCharacteristic c in new GattCharacteristic[] { commandResponse, settingsResponse, queryResponse, networkResponse })
                {
                    if (c != null)
                        notified.Add(c);
                }

                held = services.ToList();
                services.Clear();
                device = ble;
                s = session;
                ble = null;
                session = null;
                command = commandResponse = settings = settingsResponse = query = queryResponse = null;
                networkCommand = networkResponse = wifiSsid = wifiPassword = null;
                connected = false;
                lostSignal = false;
                waiting = pending.Values.ToList();
                pending.Clear();
                assemblers.Clear();
            }

            foreach (TaskCompletionSource<byte[]> tcs in waiting)
                tcs.TrySetResult(null);

            DropSession(searching);

            foreach (GattCharacteristic c in notified)
            {
                try { c.ValueChanged -= Response_ValueChanged; }
                catch (Exception) { }
            }

            try
            {
                if (s != null)
                {
                    s.MaintainConnection = false;
                    s.Dispose();
                }
            }
            catch (Exception) { }

            foreach (GattDeviceService service in held)
            {
                try { service.Dispose(); }
                catch (Exception) { }
            }

            if (device != null)
            {
                try
                {
                    device.ConnectionStatusChanged -= Device_ConnectionStatusChanged;
                    device.Dispose();
                }
                catch (Exception) { }
            }
        }
        #endregion

        #region Messages
        private GattCharacteristic Get(Func<GoProDevice, GattCharacteristic> pick)
        {
            lock (locker)
                return pick(this);
        }

        /// <summary>Writes a message in its packets, one message at a time. False if it could not be written.</summary>
        private async Task<bool> WriteAsync(GattCharacteristic characteristic, byte[] message)
        {
            if (characteristic == null)
                return false;

            await writeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                GattWriteOption option = characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write) ?
                    GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse;

                foreach (byte[] packet in GoProPackets.Split(message))
                {
                    GattCommunicationStatus status = await characteristic.WriteValueAsync(GoProBuffers.FromBytes(packet), option).AsTask().ConfigureAwait(false);
                    if (status != GattCommunicationStatus.Success)
                        return false;
                }

                return true;
            }
            catch (Exception e)
            {
                log.Debug("Could not write to the camera.", e);
                return false;
            }
            finally
            {
                writeLock.Release();
            }
        }

        /// <summary>Writes a message and waits for its response (identified by its first byte on its response characteristic).</summary>
        private async Task<byte[]> RequestAsync(GattCharacteristic characteristic, Guid response, byte id, byte[] message, int timeoutMs)
        {
            if (characteristic == null)
                return null;

            TaskCompletionSource<byte[]> tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            string key = Key(response, id);
            lock (locker)
            {
                TaskCompletionSource<byte[]> previous;
                if (pending.TryGetValue(key, out previous))
                    previous.TrySetResult(null);

                pending[key] = tcs;
            }

            try
            {
                if (!await WriteAsync(characteristic, message).ConfigureAwait(false))
                    return null;

                Task done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)).ConfigureAwait(false);
                return done == tcs.Task ? tcs.Task.Result : null;
            }
            finally
            {
                lock (locker)
                {
                    TaskCompletionSource<byte[]> current;
                    if (pending.TryGetValue(key, out current) && current == tcs)
                        pending.Remove(key);
                }
            }
        }

        private static string Key(Guid characteristic, byte id)
        {
            return characteristic.ToString("N") + ":" + id.ToString("X2");
        }

        private void Response_ValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
        {
            try
            {
                byte[] packet = GoProBuffers.ToBytes(args.CharacteristicValue);
                Guid uuid = sender.Uuid;
                byte[] message;
                lock (locker)
                {
                    GoProAssembler assembler;
                    if (!assemblers.TryGetValue(uuid, out assembler))
                    {
                        assembler = new GoProAssembler();
                        assemblers[uuid] = assembler;
                    }

                    message = assembler.Push(packet);
                }

                if (message == null || message.Length == 0)
                    return;

                Handle(uuid, message);
            }
            catch (Exception e)
            {
                log.Error("Error while reading a message of the camera.", e);
            }
        }

        private void Handle(Guid uuid, byte[] message)
        {
            byte id = message[0];
            if (uuid == GoProIds.QueryResponse && message.Length >= 2)
            {
                if (id == GoProIds.QueryGetStatuses || id == GoProIds.QueryRegisterStatuses || id == GoProIds.QueryStatusPush)
                    ApplyStatuses(GoProPackets.ParseTlv(message, 2));
                else if (id == GoProIds.QueryGetSettings || id == GoProIds.QueryRegisterSettings || id == GoProIds.QuerySettingPush)
                    ApplySettings(GoProPackets.ParseTlv(message, 2));
            }

            TaskCompletionSource<byte[]> tcs = null;
            lock (locker)
            {
                string key = Key(uuid, id);
                if (pending.TryGetValue(key, out tcs))
                    pending.Remove(key);
            }

            if (tcs != null)
                tcs.TrySetResult(message);

            CheckRecordingChange();
        }

        private static readonly byte[] MainStatuses = new byte[]
        {
            GoProIds.StatusBatteryPercent, GoProIds.StatusBatteryBars, GoProIds.StatusHot, GoProIds.StatusBusy, GoProIds.StatusEncoding,
            GoProIds.StatusEncodingSeconds, GoProIds.StatusPrimaryStorage, GoProIds.StatusRemainingVideo, GoProIds.StatusSdRemaining,
            GoProIds.StatusApMode
        };

        private async Task QueryStatusesAsync(byte[] ids)
        {
            byte[] message = new byte[ids.Length + 1];
            message[0] = GoProIds.QueryGetStatuses;
            Array.Copy(ids, 0, message, 1, ids.Length);
            await RequestAsync(Get(c => c.query), GoProIds.QueryResponse, GoProIds.QueryGetStatuses, message, 2000).ConfigureAwait(false);
        }

        /// <summary>(2.55.0) Some statuses as the camera answers them now (empty when it does not answer).</summary>
        private async Task<Dictionary<int, byte[]>> StatusesNowAsync(byte[] ids)
        {
            byte[] message = new byte[ids.Length + 1];
            message[0] = GoProIds.QueryGetStatuses;
            Array.Copy(ids, 0, message, 1, ids.Length);
            byte[] response = await RequestAsync(Get(c => c.query), GoProIds.QueryResponse, GoProIds.QueryGetStatuses, message, 2000).ConfigureAwait(false);
            return response != null && response.Length >= 2 && response[1] == 0 ? GoProPackets.ParseTlv(response, 2) : new Dictionary<int, byte[]>();
        }

        /// <summary>
        /// (2.55.0) Waits until the camera is free: not busy, not recording (it closes its video a moment after the stop), up to
        /// `timeoutMs`. The milliseconds it took, -1 when it is still busy.
        /// </summary>
        public async Task<long> WaitFreeAsync(int timeoutMs, CancellationToken token)
        {
            DateTime start = DateTime.UtcNow;
            while (!token.IsCancellationRequested && IsConnected)
            {
                Dictionary<int, byte[]> values = await StatusesNowAsync(new byte[] { GoProIds.StatusBusy, GoProIds.StatusEncoding }).ConfigureAwait(false);
                byte[] v;
                bool busyNow = values.TryGetValue(GoProIds.StatusBusy, out v) && GoProPackets.Number(v) > 0;
                bool encodingNow = values.TryGetValue(GoProIds.StatusEncoding, out v) && GoProPackets.Number(v) > 0;
                long elapsed = (long)(DateTime.UtcNow - start).TotalMilliseconds;

                // The answer to this question only, with its two statuses: another question of the same kind at the same moment (the
                // statuses every 15 s, the check of the stop) can come back in its place, without one of them.
                bool answered = values.ContainsKey(GoProIds.StatusBusy) && values.ContainsKey(GoProIds.StatusEncoding);
                if (answered && !busyNow && !encodingNow)
                    return elapsed;

                if (elapsed >= timeoutMs)
                    break;

                await Task.Delay(400, token).ConfigureAwait(false);
            }

            return -1;
        }

        /// <summary>
        /// (2.55.0) Waits until the camera says its Wi-Fi is on (status 69), up to `timeoutMs`: true when it says so, or when three of
        /// its answers come without that status (a camera that does not give it: nothing to wait for). An answer without it can also
        /// be the answer to another question of the same kind at the same moment: not taken for a camera that is on.
        /// </summary>
        public async Task<bool> WaitWifiOnAsync(int timeoutMs, CancellationToken token)
        {
            DateTime start = DateTime.UtcNow;
            int without = 0;
            while (!token.IsCancellationRequested && IsConnected)
            {
                Dictionary<int, byte[]> values = await StatusesNowAsync(new byte[] { GoProIds.StatusApMode }).ConfigureAwait(false);
                byte[] v;
                if (values.TryGetValue(GoProIds.StatusApMode, out v))
                {
                    if (GoProPackets.Number(v) > 0)
                    {
                        lock (locker)
                            apOn = true;

                        return true;
                    }
                }
                else if (values.Count > 0 && ++without >= 3)
                {
                    return true;
                }

                if ((DateTime.UtcNow - start).TotalMilliseconds >= timeoutMs)
                    break;

                await Task.Delay(400, token).ConfigureAwait(false);
            }

            return false;
        }

        private void ApplyStatuses(Dictionary<int, byte[]> values)
        {
            lock (locker)
            {
                byte[] v;
                if (values.TryGetValue(GoProIds.StatusBatteryPercent, out v)) batteryPercent = (int)GoProPackets.Number(v);
                if (values.TryGetValue(GoProIds.StatusBatteryBars, out v)) batteryBars = (int)GoProPackets.Number(v);
                if (values.TryGetValue(GoProIds.StatusHot, out v)) hot = GoProPackets.Number(v) > 0;
                if (values.TryGetValue(GoProIds.StatusCold, out v)) cold = GoProPackets.Number(v) > 0;
                if (values.TryGetValue(GoProIds.StatusBusy, out v)) busy = GoProPackets.Number(v) > 0;
                if (values.TryGetValue(GoProIds.StatusPrimaryStorage, out v) && v.Length > 0) primaryStorage = (sbyte)v[v.Length - 1];
                if (values.TryGetValue(GoProIds.StatusRemainingVideo, out v)) remainingVideo = GoProPackets.Number(v);
                if (values.TryGetValue(GoProIds.StatusSdRemaining, out v)) sdRemainingKB = GoProPackets.Number(v);
                if (values.TryGetValue(GoProIds.StatusApMode, out v)) apOn = GoProPackets.Number(v) > 0;
                if (values.TryGetValue(GoProIds.StatusSdSpeedError, out v)) sdSpeedError = GoProPackets.Number(v) > 0;

                if (values.TryGetValue(GoProIds.StatusEncoding, out v))
                {
                    bool now = GoProPackets.Number(v) > 0;
                    if (!encodingKnown || now != encoding)
                    {
                        if (now)
                        {
                            encodingSince = DateTime.Now;
                            if (lastCommandStart && lastCommandTime != DateTime.MinValue && (DateTime.Now - lastCommandTime).TotalSeconds < 15)
                            {
                                lastStartOffset = (DateTime.Now - lastCommandTime).TotalSeconds;
                                lastStartAt = DateTime.Now;
                                log.DebugFormat("The GoPro {0:X12} started recording {1:0.000} s after the command.", Address, lastStartOffset);
                            }
                        }
                        else
                        {
                            encodingSince = DateTime.MinValue;
                        }

                        encoding = now;
                        encodingKnown = true;
                    }

                    // The command is confirmed by the camera.
                    if (pendingUntil > DateTime.UtcNow && desiredRecording == encoding)
                        pendingUntil = DateTime.MinValue;
                }

                if (values.TryGetValue(GoProIds.StatusEncodingSeconds, out v))
                {
                    encodingSeconds = GoProPackets.Number(v);

                    // A recording that started before the connection: its time from the camera.
                    if (encoding && encodingSeconds > 0)
                    {
                        DateTime since = DateTime.Now - TimeSpan.FromSeconds(encodingSeconds);
                        if (encodingSince == DateTime.MinValue || Math.Abs((since - encodingSince).TotalSeconds) > 2)
                            encodingSince = since;
                    }
                }
            }
        }

        private void ApplySettings(Dictionary<int, byte[]> values)
        {
            lock (locker)
            {
                byte[] v;
                if (values.TryGetValue(GoProIds.SettingResolution, out v)) resolution = (int)GoProPackets.Number(v);
                if (values.TryGetValue(GoProIds.SettingFps, out v)) fps = (int)GoProPackets.Number(v);
                if (values.TryGetValue(GoProIds.SettingLens, out v)) lens = (int)GoProPackets.Number(v);
                if (values.TryGetValue(GoProIds.SettingAntiFlicker, out v)) antiFlicker = (int)GoProPackets.Number(v);
                if (values.TryGetValue(GoProIds.SettingHypersmooth, out v)) hypersmooth = (int)GoProPackets.Number(v);
            }
        }
        #endregion

        #region Recording
        /// <summary>
        /// Start or stop the recording. Returns at once; the screens see the asked state until the camera confirms it (or for 8 s).
        /// The moment of the command is shared by the cameras started together: the start of each is measured from it.
        /// </summary>
        public void SetRecording(bool record, DateTime commandTime)
        {
            bool waits = false;
            lock (locker)
            {
                desiredRecording = record;
                pendingUntil = DateTime.UtcNow.AddSeconds(record ? 15 : 8);
                lastCommandTime = commandTime;
                lastCommandStart = record;

                // The message of a previous command goes (the one of the link stays).
                if (problemUntil != DateTime.MinValue)
                {
                    problem = null;
                    problemUntil = DateTime.MinValue;
                }

                // (2.22.0) A new command replaces a stop that waited. A stop while the camera cannot be reached (under the water)
                // waits for it: it goes as soon as the camera is connected again.
                stopWaiting = false;
                if (!record && !connected)
                {
                    stopWaiting = true;
                    stopWaitingSince = DateTime.UtcNow;
                    pendingUntil = DateTime.MinValue;
                    waits = true;
                }
            }

            if (waits)
            {
                log.WarnFormat("GoPro {0:X12}: not connected, the stop waits for the camera.", Address);
                ShowWaitingStop();
                CheckRecordingChange();
                return;
            }

            CheckRecordingChange();
            Task.Run(() => SendShutterAsync(record));
        }

        /// <summary>(2.22.0) The screen says that the stop waits (while the camera is looked for).</summary>
        private void ShowWaitingStop()
        {
            lock (locker)
            {
                if (!connected && (link == GoProLink.Searching || link == GoProLink.Connecting || link == GoProLink.NeedsPairing))
                {
                    problem = NotReachedHintUnlocked();
                    problemUntil = DateTime.MinValue;
                }
            }
        }

        /// <summary>
        /// (2.22.0) A stop that waited for the camera (out of reach, under the water), now that it is connected: sent unless the camera
        /// no longer records; tried again while connected until it is taken.
        /// </summary>
        private async Task DeliverWaitingStopAsync()
        {
            bool waiting;
            DateTime since;
            lock (locker)
            {
                waiting = stopWaiting && !desiredRecording;
                since = stopWaitingSince;
            }

            if (!waiting)
                return;

            await QueryStatusesAsync(new byte[] { GoProIds.StatusEncoding, GoProIds.StatusEncodingSeconds }).ConfigureAwait(false);
            bool recordsNow;
            lock (locker)
                recordsNow = !encodingKnown || encoding;

            bool accepted = false;
            if (recordsNow)
            {
                for (int attempt = 0; attempt < 3 && !accepted && IsConnected; attempt++)
                {
                    byte[] message = new byte[] { GoProIds.CmdSetShutter, 0x01, 0x00 };
                    byte[] response = await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdSetShutter, message, 2500).ConfigureAwait(false);
                    accepted = response != null && response.Length >= 2 && response[1] == 0;
                    if (!accepted)
                        await Task.Delay(400).ConfigureAwait(false);
                }

                if (!accepted)
                {
                    log.WarnFormat("GoPro {0:X12}: the stop that waited was not taken yet.", Address);
                    return;
                }

                for (int i = 0; i < 4; i++)
                {
                    await Task.Delay(1200).ConfigureAwait(false);
                    await QueryStatusesAsync(new byte[] { GoProIds.StatusEncoding, GoProIds.StatusEncodingSeconds }).ConfigureAwait(false);
                    bool stopped;
                    lock (locker)
                        stopped = encodingKnown && !encoding;

                    if (stopped)
                        break;
                }
            }

            bool done;
            lock (locker)
            {
                done = stopWaiting && encodingKnown && !encoding;
                if (done)
                    stopWaiting = false;
            }

            if (done)
            {
                log.WarnFormat("GoPro {0:X12}: {1} {2:0} s after the stop was asked.", Address, recordsNow ? "stopped by the stop that waited" : "it was not recording when it connected", (DateTime.UtcNow - since).TotalSeconds);
                if (recordsNow)
                    SetNotice(GoProText.T("Σταμάτησε: η στάση στάλθηκε μόλις συνδέθηκε.", "Stopped: the stop was sent as soon as it connected."), false, 60);
            }

            CheckRecordingChange();
        }

        private async Task SendShutterAsync(bool record)
        {
            bool accepted = false;
            bool refused = false;
            bool wifiChecked = false;
            try
            {
                for (int attempt = 0; attempt < 4 && !accepted; attempt++)
                {
                    // Not connected yet: the command waits up to 4 s.
                    for (int w = 0; w < 20 && !IsConnected; w++)
                        await Task.Delay(200).ConfigureAwait(false);

                    if (!IsConnected)
                        break;

                    // (2.55.1) The Wi-Fi of a download off before the start (once); a stop pressed meanwhile replaces this start.
                    if (record && !wifiChecked)
                    {
                        wifiChecked = true;
                        await WifiOffBeforeRecordingAsync().ConfigureAwait(false);
                        bool replaced;
                        lock (locker)
                            replaced = !desiredRecording;

                        if (replaced)
                            return;
                    }

                    byte[] message = new byte[] { GoProIds.CmdSetShutter, 0x01, (byte)(record ? 1 : 0) };
                    byte[] response = await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdSetShutter, message, 2500).ConfigureAwait(false);
                    if (response != null && response.Length >= 2 && response[1] == 0)
                        accepted = true;
                    else
                    {
                        if (response != null)
                            refused = true;

                        await Task.Delay(400).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception e)
            {
                log.Error("Error while sending the command of the shutter.", e);
            }

            if (!accepted)
            {
                // (2.22.0) A stop that got no answer (the camera went out of reach, under the water): it waits for the camera.
                bool waits = false;
                lock (locker)
                {
                    if (!record && !refused && desiredRecording == record && (!connected || lostSignal))
                    {
                        stopWaiting = true;
                        stopWaitingSince = DateTime.UtcNow;
                        pendingUntil = DateTime.MinValue;
                        waits = true;
                    }
                }

                if (waits)
                {
                    log.WarnFormat("GoPro {0:X12}: no answer to the stop, it waits for the camera.", Address);
                    ShowWaitingStop();
                    CheckRecordingChange();
                    return;
                }

                lock (locker)
                {
                    if (desiredRecording == record)
                    {
                        pendingUntil = DateTime.MinValue;
                        if (record)
                            failedStart = lastCommandTime;

                        // (2.22.0) Not reached: the recording it was known to do may have been stopped meanwhile (by its remote).
                        if (record && !connected)
                        {
                            encoding = false;
                            encodingKnown = false;
                        }

                        string reason = record ? BlockedReasonUnlocked() : null;
                        problem = reason ?? (record ?
                            GoProText.T("Η κάμερα δεν δέχτηκε την εντολή έναρξης: δες αν είναι συνδεδεμένη και όχι σε μενού.",
                                "The camera did not take the start command: check that it is connected and not in a menu.") :
                            GoProText.T("Η κάμερα δεν δέχτηκε την εντολή σταματήματος: σταμάτα την από το κουμπί της.",
                                "The camera did not take the stop command: stop it with its own button."));
                        problemUntil = DateTime.UtcNow.AddSeconds(90);
                    }
                }

                log.WarnFormat("The GoPro {0:X12} did not take the command to {1} recording.", Address, record ? "start" : "stop");
                CheckRecordingChange();
                return;
            }

            // The camera says when it starts or stops (pushed); asked again in case the change is not pushed.
            bool confirmed = false;
            for (int i = 0; i < 3 && !confirmed; i++)
            {
                await Task.Delay(1200).ConfigureAwait(false);
                lock (locker)
                    confirmed = encodingKnown && encoding == record;

                if (confirmed)
                    break;

                await QueryStatusesAsync(new byte[] { GoProIds.StatusEncoding, GoProIds.StatusEncodingSeconds }).ConfigureAwait(false);
                lock (locker)
                    confirmed = encodingKnown && encoding == record;

                CheckRecordingChange();
            }

            if (confirmed)
                return;

            // Taken but not done: the screen says why once the time of the command is over.
            await Task.Delay(TimeSpan.FromSeconds(4.5)).ConfigureAwait(false);
            await QueryStatusesAsync(MainStatuses).ConfigureAwait(false);
            lock (locker)
            {
                confirmed = encodingKnown && encoding == record;
                if (!confirmed && desiredRecording == record)
                {
                    pendingUntil = DateTime.MinValue;
                    if (record)
                        failedStart = lastCommandTime;

                    string reason = record ? BlockedReasonUnlocked() : null;
                    problem = reason ?? (record ?
                        GoProText.T("Η κάμερα δέχτηκε την εντολή αλλά δεν ξεκίνησε να γράφει: δες την οθόνη της.",
                            "The camera took the command but did not start recording: look at its screen.") :
                        GoProText.T("Η κάμερα δέχτηκε την εντολή αλλά γράφει ακόμη: σταμάτα την από το κουμπί της.",
                            "The camera took the command but is still recording: stop it with its own button."));
                    problemUntil = DateTime.UtcNow.AddSeconds(90);
                }
            }

            if (!confirmed)
                log.WarnFormat("The GoPro {0:X12} took the command to {1} recording but did not do it.", Address, record ? "start" : "stop");

            CheckRecordingChange();
        }

        /// <summary>Why the camera cannot record, from what it said (null when nothing it said explains it). Under the lock.</summary>
        private string BlockedReasonUnlocked()
        {
            switch (primaryStorage)
            {
                case 1:
                    return GoProText.T("Δεν γράφει: η κάρτα είναι γεμάτη.", "Not recording: the card is full.");
                case 2:
                    return GoProText.T("Δεν γράφει: η κάμερα δεν έχει κάρτα.", "Not recording: the camera has no card.");
                case 3:
                    return GoProText.T("Δεν γράφει: η κάρτα έχει πρόβλημα (φορμάρισμα από το μενού της κάμερας).", "Not recording: the card has a problem (format it from the menu of the camera).");
                case 4:
                    return GoProText.T("Δεν γράφει: η κάρτα είναι απασχολημένη (σύνδεση USB ή μεταφορά αρχείων;).", "Not recording: the card is busy (USB connection or file transfer?).");
            }

            if (hot)
                return GoProText.T("Δεν γράφει: η κάμερα ζεστάθηκε πολύ (σκιά, άνοιξε το πορτάκι της μπαταρίας).", "Not recording: the camera is too hot (shade, open the battery door).");

            if (batteryPercent >= 0 && batteryPercent <= 2)
                return GoProText.T("Δεν γράφει: η μπαταρία τελείωσε.", "Not recording: the battery is empty.");

            if (busy)
                return GoProText.T("Δεν γράφει: η κάμερα είναι απασχολημένη (μενού ή αναπαραγωγή στην οθόνη της).", "Not recording: the camera is busy (a menu or playback on its screen).");

            return null;
        }

        private bool EffectiveUnlocked()
        {
            if (pendingUntil > DateTime.UtcNow)
                return desiredRecording;

            // (2.22.0) A stop that waits for the camera (under the water): stopped for the screens from the press.
            if (stopWaiting)
                return false;

            return encoding;
        }

        /// <summary>Raises RecordingChanged if what the screens should show changed (also when a command expired).</summary>
        public void CheckRecordingChange()
        {
            bool changed;
            lock (locker)
            {
                bool now = EffectiveUnlocked();
                changed = now != reportedRecording;
                reportedRecording = now;
            }

            if (changed)
            {
                EventHandler handler = RecordingChanged;
                if (handler != null)
                    handler(this, EventArgs.Empty);
            }
        }
        #endregion

        #region Sets of settings
        /// <summary>
        /// Puts a set of settings in the camera (the video mode first): each setting with the values its model takes, twice when one
        /// depends on another (a resolution that needs another frame rate first). The screen says how it went. Not while it records.
        /// </summary>
        public async Task ApplyPresetAsync(GoProPreset preset)
        {
            if (preset == null)
                return;

            if (Interlocked.Exchange(ref applying, 1) == 1)
                return;

            try
            {
                string name = preset.Name;
                if (!IsConnected)
                {
                    SetNotice(name + ": " + GoProText.T("η κάμερα δεν είναι συνδεδεμένη ακόμη.", "the camera is not connected yet."), true, 60);
                    return;
                }

                bool recording;
                lock (locker)
                    recording = encoding || (pendingUntil > DateTime.UtcNow && desiredRecording);

                if (recording)
                {
                    SetNotice(name + ": " + GoProText.T("σταμάτα πρώτα την εγγραφή.", "stop the recording first."), true, 60);
                    return;
                }

                SetNotice(name + "…", false, 30);
                log.DebugFormat("Putting \"{0}\" in the GoPro {1:X12}.", preset.Id, Address);

                // The video mode (not photos or time lapses).
                byte[] group = new byte[] { GoProIds.CmdLoadPresetGroup, 0x02, (byte)(GoProIds.PresetGroupVideo >> 8), (byte)(GoProIds.PresetGroupVideo & 0xFF) };
                byte[] groupResponse = await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdLoadPresetGroup, group, 2500).ConfigureAwait(false);
                if (groupResponse == null || groupResponse.Length < 2 || groupResponse[1] != 0)
                    log.DebugFormat("The GoPro {0:X12} did not load the video presets: {1}.", Address, groupResponse != null && groupResponse.Length >= 2 ? groupResponse[1].ToString() : "no answer");

                List<GoProSettingValue> left = preset.Settings.ToList();
                for (int pass = 0; pass < 2 && left.Count > 0; pass++)
                {
                    List<GoProSettingValue> failed = new List<GoProSettingValue>();
                    foreach (GoProSettingValue setting in left)
                    {
                        bool ok = false;
                        foreach (int value in setting.Values)
                        {
                            byte[] message = new byte[] { setting.Setting, 0x01, (byte)value };
                            byte[] response = await RequestAsync(Get(c => c.settings), GoProIds.SettingsResponse, setting.Setting, message, 2500).ConfigureAwait(false);
                            if (response != null && response.Length >= 2 && response[1] == 0)
                            {
                                ok = true;
                                break;
                            }

                            log.DebugFormat("The GoPro {0:X12} did not take {1} for the setting {2}: {3}.", Address, value, setting.Setting,
                                response != null && response.Length >= 2 ? response[1].ToString() : "no answer");
                        }

                        if (!ok && !setting.Optional)
                            failed.Add(setting);
                    }

                    left = failed;
                }

                // The settings as the camera has them now (the tile of the settings shows them).
                byte[] query = new byte[] { GoProIds.QueryGetSettings, GoProIds.SettingResolution, GoProIds.SettingFps, GoProIds.SettingLens, GoProIds.SettingAntiFlicker, GoProIds.SettingHypersmooth };
                await RequestAsync(Get(c => c.query), GoProIds.QueryResponse, GoProIds.QueryGetSettings, query, 2500).ConfigureAwait(false);
                await Task.Delay(300).ConfigureAwait(false);

                // A camera can take each value and still change one by itself (a resolution without that frame rate).
                GoProState now = Snapshot(null);
                if (left.Count == 0 && now.Resolution >= 0 && !preset.Matches(now))
                {
                    SetNotice(name + ": " + GoProText.T("η κάμερα έμεινε σε ", "the camera stayed at ") + GoProPresets.Describe(now) +
                        GoProText.T(" αντί για ", " instead of ") + preset.Description + GoProText.T(". Ξαναπάτα το κουμπί ή άλλαξέ το στην κάμερα.", ". Press the button again or change it on the camera."), true, 180);
                    log.WarnFormat("\"{0}\" taken by the GoPro {1:X12} but it stayed at {2}.", preset.Id, Address, GoProPresets.Describe(now));
                }
                else if (left.Count == 0 && preset.MatchesWithOtherResolution(now))
                {
                    // Still the set (the camera gives this frame rate only at a lower resolution): said, in green.
                    SetNotice(name + " ✓  " + GoProPresets.Describe(now) + GoProText.T(" (η κάμερα δεν δίνει υψηλότερη ανάλυση στα ", " (the camera does not give a higher resolution at ") +
                        preset.Fps + " fps)", false, 120);
                    log.DebugFormat("\"{0}\" is in the GoPro {1:X12} at {2}.", preset.Id, Address, GoProPresets.Describe(now));
                }
                else if (left.Count == 0)
                {
                    SetNotice(name + " ✓  " + preset.Description, false, 90);
                    log.DebugFormat("\"{0}\" is in the GoPro {1:X12}.", preset.Id, Address);
                }
                else
                {
                    string missing = string.Join(", ", left.Select(s => s.Label));
                    SetNotice(name + ": " + GoProText.T("η κάμερα δεν δέχτηκε ", "the camera did not take ") + missing +
                        GoProText.T(" (άλλαξέ τα στην κάμερα· αν είναι σε μενού, βγες από αυτό).", " (change them on the camera; if it is in a menu, leave it)."), true, 180);
                    log.WarnFormat("\"{0}\" is not all in the GoPro {1:X12}: {2}.", preset.Id, Address, missing);
                }
            }
            catch (Exception e)
            {
                log.Error("Error while putting a set of settings in the GoPro.", e);
                SetNotice(preset.Name + ": " + GoProText.T("δεν ολοκληρώθηκε, ξαναδοκίμασε.", "did not complete, try again."), true, 90);
            }
            finally
            {
                Interlocked.Exchange(ref applying, 0);
            }
        }

        internal void SetNotice(string text, bool error, int seconds)
        {
            lock (locker)
            {
                notice = text;
                noticeError = error;
                noticeUntil = DateTime.UtcNow.AddSeconds(seconds);
            }
        }
        #endregion

        #region Wi-Fi
        /// <summary>The access point of the camera on or off (off saves battery and heat; on for the live image).</summary>
        public async Task<bool> SetWifiAsync(bool on)
        {
            byte[] response = await RequestAsync(Get(c => c.command), GoProIds.CommandResponse, GoProIds.CmdSetWifiAp, new byte[] { GoProIds.CmdSetWifiAp, 0x01, (byte)(on ? 1 : 0) }, 2500).ConfigureAwait(false);
            return response != null && response.Length >= 2 && response[1] == 0;
        }

        /// <summary>The name and password of the Wi-Fi of the camera (null if they could not be read).</summary>
        public async Task<string[]> ReadWifiCredentialsAsync()
        {
            GattCharacteristic ssid = Get(c => c.wifiSsid);
            GattCharacteristic password = Get(c => c.wifiPassword);
            if (ssid == null || password == null)
                return null;

            GattReadResult name = await ssid.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask().ConfigureAwait(false);
            GattReadResult key = await password.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask().ConfigureAwait(false);
            if (name.Status != GattCommunicationStatus.Success || key.Status != GattCommunicationStatus.Success)
                return null;

            string n = GoProPackets.Text(GoProBuffers.ToBytes(name.Value));
            string k = GoProPackets.Text(GoProBuffers.ToBytes(key.Value));
            if (string.IsNullOrEmpty(n) || string.IsNullOrEmpty(k))
                return null;

            return new string[] { n, k };
        }

        /// <summary>The live image wants the Wi-Fi of the camera on (it is not turned off at the next connection).</summary>
        public void SetPreviewWanted(bool wanted)
        {
            lock (locker)
                previewWanted = wanted;
        }

        // (Swim 2.55.5) The lighter connections asked of the cameras while a motion sensor gives its log.
        private static readonly object lighterLock = new object();
        private static readonly List<IDisposable> lighter = new List<IDisposable>();

        /// <summary>
        /// (Swim 2.55.5) A motion sensor began or ended to give its log (MotionSensors.DownloadingChanged): the connections of the cameras
        /// asked lighter of Windows meanwhile (PowerOptimized, Windows 11: fewer events, room for the sensor), then back. The cameras stay
        /// connected (the next recording starts as before). At the pool (10.12.2026) the link of the sensor dropped while the cameras were
        /// connected, never with them off. A camera that records is left as it is. Each camera and its connection before, in the log.
        /// </summary>
        internal static void SensorDownloading(bool on)
        {
            // (2.56.6) The listening for the cameras paused meanwhile too.
            try
            {
                GoProScanner.Pause(on);
            }
            catch (Exception e)
            {
                log.Error("Could not pause the listening for the cameras.", e);
            }

            try
            {
                if (on)
                {
                    foreach (GoProDevice d in Active())
                    {
                        BluetoothLEDevice device;
                        bool records;
                        lock (d.locker)
                        {
                            device = d.connected ? d.ble : null;
                            records = d.desiredRecording || d.encoding;
                        }

                        if (device == null || records)
                            continue;

                        string before = BleParameters.Describe(device);
                        string said;
                        IDisposable held = BleParameters.Request(device, false, out said);
                        if (held != null)
                        {
                            lock (lighterLock)
                                lighter.Add(held);
                        }

                        log.WarnFormat("GoPro {0:X12}: its connection lighter while the motion sensor gives its log ({1}{2}).", d.Address, said,
                            before.Length > 0 ? "; it was " + before : "");
                    }
                }
                else
                {
                    List<IDisposable> release;
                    lock (lighterLock)
                    {
                        release = lighter.ToList();
                        lighter.Clear();
                    }

                    foreach (IDisposable held in release)
                    {
                        try { held.Dispose(); }
                        catch (Exception) { }
                    }

                    if (release.Count > 0)
                        log.WarnFormat("GoPro: the connections of {0} cameras as before, the log of the motion sensor down.", release.Count);
                }
            }
            catch (Exception e)
            {
                log.Error("Error while making the connections of the cameras lighter for the motion sensor.", e);
            }
        }

        /// <summary>(2.55.1) A recording is asked of the camera (its start, until its stop is asked).</summary>
        public bool RecordingAsked
        {
            get
            {
                lock (locker)
                    return desiredRecording;
            }
        }

        /// <summary>
        /// (2.55.1) The Wi-Fi of the camera on for a download of its videos: not while a recording is asked (false: the download goes
        /// on after its stop). A recording asked while it is on turns it off before it starts (WifiOffBeforeRecordingAsync).
        /// </summary>
        public async Task<bool> SetDownloadWifiAsync()
        {
            lock (locker)
            {
                if (desiredRecording)
                    return false;

                downloadWifi = true;
            }

            return await SetWifiAsync(true).ConfigureAwait(false);
        }

        /// <summary>(2.55.1) The download of the videos ended and turned the Wi-Fi of the camera off.</summary>
        public void DownloadWifiEnded()
        {
            lock (locker)
                downloadWifi = false;
        }

        /// <summary>
        /// (2.55.1) A recording asked while the Wi-Fi of the camera is on for a download (or stayed on after one): the Wi-Fi off first,
        /// until the camera says so (2 s at most, usually a few tenths), then the recording. At the pool (9.12.2026) a HERO9 went off
        /// («battery low», at 23 % and at 46 %, with two batteries) each time it started to record while its Wi-Fi still sent the
        /// videos of the recording before (the videos after «Στοπ», 5 GHz): the start of a recording with the Wi-Fi sending asks more
        /// than its battery gives at once. The live image keeps its Wi-Fi. The start of the camera is measured from the command as
        /// before. Nothing here keeps the recording from starting.
        /// </summary>
        private async Task WifiOffBeforeRecordingAsync()
        {
            bool needed;
            lock (locker)
                needed = downloadWifi || (apOn && !previewWanted);

            if (!needed)
                return;

            DateTime asked = DateTime.UtcNow;
            bool taken = false;
            bool off = false;
            try
            {
                // The command (1.2 s at most), then what the camera says (0.8 s at most).
                Task<bool> ask = SetWifiAsync(false);
                if (await Task.WhenAny(ask, Task.Delay(1200)).ConfigureAwait(false) == ask)
                    taken = await ask.ConfigureAwait(false);
                else
                    _ = ask.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);

                off = taken && await WaitWifiOffAsync(800).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                log.Error("Error while turning the Wi-Fi of the GoPro off before its recording.", e);
            }

            if (off)
            {
                lock (locker)
                {
                    apOn = false;
                    downloadWifi = false;
                }
            }

            log.WarnFormat(System.Globalization.CultureInfo.InvariantCulture,
                "GoPro {0:X12}: its Wi-Fi turned off before the recording ({1}) in {2:0} ms.", Address,
                off ? "said off" : (taken ? "taken, not said off" : "not taken"), (DateTime.UtcNow - asked).TotalMilliseconds);
        }

        /// <summary>
        /// (2.55.1) Waits until the camera says its Wi-Fi is off (status 69), up to `timeoutMs`: true when it says so, or when three of
        /// its answers come without that status (a camera that does not give it: nothing to wait for).
        /// </summary>
        private async Task<bool> WaitWifiOffAsync(int timeoutMs)
        {
            DateTime start = DateTime.UtcNow;
            int without = 0;
            while (IsConnected)
            {
                Dictionary<int, byte[]> values = await StatusesNowAsync(new byte[] { GoProIds.StatusApMode }).ConfigureAwait(false);
                byte[] v;
                if (values.TryGetValue(GoProIds.StatusApMode, out v))
                {
                    if (GoProPackets.Number(v) == 0)
                        return true;
                }
                else if (values.Count > 0 && ++without >= 3)
                {
                    return true;
                }

                if ((DateTime.UtcNow - start).TotalMilliseconds >= timeoutMs)
                    break;

                await Task.Delay(200).ConfigureAwait(false);
            }

            return false;
        }
        #endregion

        #region State
        private void SetLink(GoProLink value, string hint)
        {
            lock (locker)
            {
                if (link != value)
                {
                    link = value;
                    linkSince = DateTime.UtcNow;
                }

                problem = hint;
                problemUntil = DateTime.MinValue;
            }
        }

        /// <summary>(2.22.0) The hint while the camera is looked for after a loss, else none (a first connection says nothing).</summary>
        private string LostHint()
        {
            lock (locker)
                return lostAt != DateTime.MinValue || stopWaiting ? NotReachedHintUnlocked() : null;
        }

        /// <summary>(2.22.0) What the screen says while the camera is looked for: after a loss (under the water), with a stop that waits.</summary>
        private string NotReachedHint()
        {
            lock (locker)
                return NotReachedHintUnlocked();
        }

        private string NotReachedHintUnlocked()
        {
            // (2.22.0) A HERO9 connects only in pairing mode, and a camera that records cannot be put in pairing mode (its menus are
            // closed): while it records it is stopped by the remote (which reconnects by itself) or by its button, then paired.
            if (OnlyInPairingModeUnlocked())
            {
                if (stopWaiting)
                    return GoProText.T("⏳ Η στάση περιμένει: φεύγει μόλις η HERO9 ξανασυνδεθεί (συχνά μόνη της σε 1–2′). Για αμέσως: στάση με το remote ή το κουμπί της.",
                        "⏳ The stop waits: it goes once the HERO9 connects again (often by itself in 1–2 min). At once: stop it with the remote or its button.");

                if (encoding)
                    return GoProText.T("Η HERO9 ξανασυνδέεται συχνά μόνη της σε 1–2′. Όσο γράφει δεν μπαίνει σε σύζευξη: για αμέσως, στάση με το remote ή το κουμπί της.",
                        "A HERO9 often connects again by itself in 1–2 min. While it records it cannot be paired: at once, stop it with the remote or its button.");

                return GoProText.T("Η HERO9 ξανασυνδέεται συχνά μόνη της σε 1–2′. Για αμέσως: σύζευξη, Connections › Connect Device › GoPro Quik (1–2″).",
                    "A HERO9 often connects again by itself in 1–2 min. At once: pairing mode, Connections › Connect Device › GoPro Quik (1–2 s).");
            }

            if (stopWaiting)
                return GoProText.T("⏳ Η στάση περιμένει: στέλνεται μόλις η κάμερα βγει από το νερό και συνδεθεί. Αν δεν συνδεθεί σε 20″: στάση με το remote ή το κουμπί της.",
                    "⏳ The stop waits: it is sent as soon as the camera is out of the water and connects. If it does not connect in 20 s: stop it with the remote or its button.");

            if (lostAt != DateTime.MinValue)
                return GoProText.T("Η σύνδεση χάθηκε (μέσα στο νερό;): ξανασυνδέεται μόνη της μόλις βγει. Αν δεν συνδεθεί σε 20″ και γράφει: στάση με το remote ή το κουμπί της.",
                    "The connection was lost (under the water?): it connects again by itself once out. If it does not connect in 20 s while it records: stop it with the remote or its button.");

            return NotAnsweringHint();
        }

        /// <summary>(2.22.0) The search after a loss in the log, every 30 s: when the camera was heard last and how.</summary>
        private void LogSearch()
        {
            DateTime since;
            lock (locker)
            {
                if (lostAt == DateTime.MinValue || (DateTime.UtcNow - lostLoggedAt).TotalSeconds < 30)
                    return;

                since = lostAt;
                lostLoggedAt = DateTime.UtcNow;
            }

            GoProScanner.Verbose(TimeSpan.FromMinutes(2));
            GoProSighting seen = GoProScanner.Find(Address);
            string heard = seen == null || seen.LastSeen < since ? "not heard since" :
                string.Format("heard {0:0} s ago ({1}, pairing {2}, awake {3}, {4} dBm)", (DateTime.UtcNow - seen.LastSeen).TotalSeconds, seen.Kind, seen.Pairing, seen.Awake, seen.Rssi);
            log.WarnFormat("GoPro {0:X12}: not connected again {1:0} s after the loss; {2}.", Address, (DateTime.UtcNow - since).TotalSeconds, heard);
        }

        /// <summary>(2.22.0) The camera is not reached: a HERO9 needs pairing mode (said at once), another is looked for.</summary>
        private void SetNotReached()
        {
            SetLink(GoProLink.Searching, NotReachedHint());
        }

        /// <summary>(2.22.0) A HERO9 (by its model, or by the model of its advertisement): it takes a computer only in pairing mode.</summary>
        private bool OnlyInPairingModeUnlocked()
        {
            if (!string.IsNullOrEmpty(modelName))
                return modelName.StartsWith("HERO9", StringComparison.OrdinalIgnoreCase);

            return heardModel == 55;
        }

        private static string NotAnsweringHint()
        {
            return GoProText.T("Δεν απαντά. Άναψέ την με τις ασύρματες συνδέσεις ανοιχτές. Αν είναι συνδεδεμένη στο Quik του κινητού, κλείσε το Quik: δέχεται μία σύνδεση τη φορά.",
                "It does not answer. Turn it on with the wireless connections on. If it is connected to Quik on a phone, close Quik: it takes one connection at a time.");
        }

        private static string PairingHint()
        {
            return GoProText.T("Πρώτη φορά σε αυτόν τον υπολογιστή: βάλε την κάμερα σε σύζευξη (Συνδέσεις › Σύνδεση συσκευής › GoPro Quik). Συνδέεται μόνη της.",
                "First time on this computer: put the camera in pairing mode (Connections › Connect Device › GoPro Quik). It connects by itself.");
        }

        /// <summary>A copy of the state for the screens (the alias is the name given by the user).</summary>
        public GoProState Snapshot(string alias)
        {
            GoProSighting seen = GoProScanner.Find(Address);
            GoProState s = new GoProState();
            lock (locker)
            {
                s.Alias = alias;
                s.ModelName = modelName;
                s.Firmware = firmware;
                s.Link = link;
                s.LinkSeconds = (DateTime.UtcNow - linkSince).TotalSeconds;
                s.Problem = problemUntil == DateTime.MinValue || problemUntil > DateTime.UtcNow ? problem : null;
                s.Recording = EffectiveUnlocked();
                s.CommandPending = pendingUntil > DateTime.UtcNow && (!encodingKnown || desiredRecording != encoding);
                s.RecordingSeconds = encoding && encodingSince != DateTime.MinValue ? (long)(DateTime.Now - encodingSince).TotalSeconds : 0;
                s.LastStartOffset = lastStartOffset;
                s.LastStartAt = lastStartAt;
                s.BatteryPercent = batteryPercent;
                s.BatteryBars = batteryBars;
                s.Hot = hot;
                s.Cold = cold;
                s.Busy = busy;
                s.PrimaryStorage = primaryStorage;
                s.RemainingVideoSeconds = remainingVideo;
                s.SdRemainingKB = sdRemainingKB;
                s.SdSpeedError = sdSpeedError;
                s.WifiOn = apOn;
                s.Resolution = resolution;
                s.Fps = fps;
                s.Lens = lens;
                s.AntiFlicker = antiFlicker;
                s.Hypersmooth = hypersmooth;
                s.ClockSetAt = clockSetAt;
                s.PreviewOn = previewWanted;
                if (noticeUntil > DateTime.UtcNow)
                {
                    s.Notice = notice;
                    s.NoticeError = noticeError;
                }
            }

            if (seen != null)
            {
                s.BleName = seen.Name;
                s.Rssi = seen.Rssi;
                if (string.IsNullOrEmpty(s.ModelName))
                    s.ModelName = GoProIds.ModelName(seen.ModelId);
            }

            return s;
        }
        #endregion
    }
}
