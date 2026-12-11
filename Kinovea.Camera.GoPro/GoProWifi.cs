#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;

namespace Kinovea.Camera.GoPro
{
    /// <summary>
    /// (Swim 2.20.0) The Wi-Fi of the computer for the live image of a GoPro: joins the network of the camera (a free adapter first, so
    /// that the computer keeps its internet when it has a second one) and goes back to the network it was on. Native Wi-Fi API of
    /// Windows (wlanapi.dll); the profile of the camera is for the user only and is removed when the computer leaves it.
    /// </summary>
    internal sealed class GoProWifi : IDisposable
    {
        #region Native
        private const uint ClientVersion = 2;
        private const uint ProfileUser = 0x00000002;
        private const int OpcodeCurrentConnection = 7;
        private const int OpcodeChannelNumber = 8;
        private const int StateConnected = 1;
        private const int StateDisconnected = 4;
        private const int ModeProfile = 0;
        private const int BssInfrastructure = 1;
        private const int InterfaceInfoSize = 532;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WlanConnectionParameters
        {
            public int ConnectionMode;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string Profile;
            public IntPtr Ssid;
            public IntPtr DesiredBssidList;
            public int BssType;
            public uint Flags;
        }

        [DllImport("wlanapi.dll")]
        private static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr clientHandle);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanCloseHandle(IntPtr clientHandle, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanEnumInterfaces(IntPtr clientHandle, IntPtr reserved, out IntPtr interfaceList);

        [DllImport("wlanapi.dll")]
        private static extern void WlanFreeMemory(IntPtr memory);

        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
        private static extern uint WlanSetProfile(IntPtr clientHandle, ref Guid interfaceGuid, uint flags, string profileXml, string allUserProfileSecurity,
            [MarshalAs(UnmanagedType.Bool)] bool overwrite, IntPtr reserved, out uint reasonCode);

        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
        private static extern uint WlanDeleteProfile(IntPtr clientHandle, ref Guid interfaceGuid, string profileName, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanConnect(IntPtr clientHandle, ref Guid interfaceGuid, ref WlanConnectionParameters parameters, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanDisconnect(IntPtr clientHandle, ref Guid interfaceGuid, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanScan(IntPtr clientHandle, ref Guid interfaceGuid, IntPtr dot11Ssid, IntPtr ieData, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanQueryInterface(IntPtr clientHandle, ref Guid interfaceGuid, int opCode, IntPtr reserved, out uint dataSize, out IntPtr data, out int opcodeValueType);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanGetAvailableNetworkList(IntPtr clientHandle, ref Guid interfaceGuid, uint flags, IntPtr reserved, out IntPtr availableNetworkList);

        // (Swim 2.55.4) WLAN_AVAILABLE_NETWORK: 628 bytes (its SSID at 512, connectable at 556 and why not at 560, its kinds of Wi-Fi
        // at 564 and 568, its signal at 604); the list starts with its count and an index (8 bytes).
        private const int AvailableNetworkSize = 628;
        #endregion

        private sealed class Interface
        {
            public Guid Id;
            public string Description;
            public int State;
        }

        private IntPtr handle = IntPtr.Zero;
        private Guid used;
        private string previousProfile;
        private string cameraProfile;
        private bool joined;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>The adapter that joined the camera (for the messages).</summary>
        public string AdapterName { get; private set; }

        /// <summary>The adapter that joined the camera was the one of the network of the computer (no internet meanwhile).</summary>
        public bool SharedAdapter { get; private set; }

        /// <summary>
        /// True when joining a camera would take the computer off its network: it is on Wi-Fi and has no other Wi-Fi adapter that is free.
        /// False when it has a free adapter, or no Wi-Fi network now (a cable, or nothing to lose).
        /// </summary>
        public static bool WouldTakeTheNetwork()
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                uint negotiated;
                if (WlanOpenHandle(ClientVersion, IntPtr.Zero, out negotiated, out h) != 0)
                    return false;

                List<Interface> interfaces = Interfaces(h);
                bool free = interfaces.Exists(i => i.State == StateDisconnected);
                bool connected = interfaces.Exists(i => i.State == StateConnected);
                return connected && !free;
            }
            catch (Exception e)
            {
                log.Debug("Could not look at the Wi-Fi adapters.", e);
                return false;
            }
            finally
            {
                if (h != IntPtr.Zero)
                    WlanCloseHandle(h, IntPtr.Zero);
            }
        }

        /// <summary>
        /// Joins the network of the camera and waits until the computer is on it (up to `timeoutMs`; the network of the camera is looked
        /// for again every few seconds while it comes up). Returns null when it worked, else what went wrong.
        /// </summary>
        public string Join(string ssid, string password, int timeoutMs, CancellationToken token)
        {
            return Join(ssid, password, timeoutMs, token, null);
        }

        /// <summary>After this long without the network of the camera heard, its Wi-Fi is turned off and on again once (restartNetwork).</summary>
        public const int RestartAfterMs = 12000;

        /// <summary>
        /// (Swim 2.56.2) As above; `restartNetwork`: turns the Wi-Fi of the camera off and on again (by Bluetooth), asked once when its
        /// network is still not heard RestartAfterMs after the join began (11.12.2026: a HERO9 said its Wi-Fi was on, its network was not
        /// on the air at all for an hour), the join going on after it.
        /// </summary>
        public string Join(string ssid, string password, int timeoutMs, CancellationToken token, Func<bool> restartNetwork)
        {
            uint negotiated;
            uint error = WlanOpenHandle(ClientVersion, IntPtr.Zero, out negotiated, out handle);
            if (error != 0)
                return GoProText.T("το Wi-Fi των Windows δεν απαντά (κωδικός " + error + ").", "the Wi-Fi of Windows does not answer (code " + error + ").");

            List<Interface> interfaces = Interfaces(handle);
            if (interfaces.Count == 0)
                return GoProText.T("δεν βρέθηκε Wi-Fi στον υπολογιστή.", "no Wi-Fi was found on this computer.");

            // A free adapter first (a second Wi-Fi keeps the internet of the computer), else the one of the computer.
            Interface chosen = interfaces.Find(i => i.State == StateDisconnected) ?? interfaces.Find(i => i.State == StateConnected) ?? interfaces[0];
            used = chosen.Id;
            AdapterName = chosen.Description;
            SharedAdapter = chosen.State == StateConnected;
            previousProfile = CurrentProfile(used);
            if (previousProfile == ssid)
                previousProfile = null;

            uint reason;
            error = WlanSetProfile(handle, ref used, ProfileUser, ProfileXml(ssid, password), null, true, IntPtr.Zero, out reason);
            if (error != 0)
                return GoProText.T("το δίκτυο της κάμερας δεν μπήκε στα Windows (κωδικός " + error + "/" + reason + ").",
                    "the network of the camera could not be added to Windows (code " + error + "/" + reason + ").");

            cameraProfile = ssid;
            log.DebugFormat("Joining the Wi-Fi of the camera with \"{0}\" (the only adapter: {1}).", AdapterName, SharedAdapter);

            joined = true;
            Stopwatch watch = Stopwatch.StartNew();
            long nextAttempt = 0;
            long held = 0;
            uint lastError = 0;
            bool restarted = restartNetwork == null;
            long restartTime = 0;
            long heardAt = -1;
            while (watch.ElapsedMilliseconds < timeoutMs + held + restartTime && !token.IsCancellationRequested)
            {
                if (CurrentProfile(used) == ssid)
                {
                    // (2.55.4) At the level the daily keeps (WARN): the link to the camera (its channel and band, its signal).
                    // (2.56.4) And when its network was first heard (how much of the join is Windows joining after it is heard).
                    log.WarnFormat("On the Wi-Fi of the camera after {0} ms ({1}; \"{2}\", the only adapter: {3}; its network heard after {4}).", watch.ElapsedMilliseconds, LinkText(used), AdapterName, SharedAdapter,
                        heardAt >= 0 ? heardAt + " ms" : "?");
                    return null;
                }

                if (heardAt < 0 && IsHeard(ssid))
                    heardAt = watch.ElapsedMilliseconds;

                // (2.55.4) No scan and no join while a motion sensor gives its log by Bluetooth (2 minutes at most): the radio for it.
                if (MotionSensors.Downloading && held < 120000)
                {
                    Thread.Sleep(300);
                    held += 300;
                    continue;
                }

                // (2.56.2) Its network still not on the air: the Wi-Fi of the camera off and on again, once; the time it takes added.
                if (!restarted && watch.ElapsedMilliseconds >= RestartAfterMs + held)
                {
                    restarted = true;
                    if (IsHeard(ssid))
                        continue;

                    log.WarnFormat("The Wi-Fi of the camera not heard after {0} ms ({1}): turned off and on again.", watch.ElapsedMilliseconds, OthersText(ssid));
                    long before = watch.ElapsedMilliseconds;
                    bool again = false;
                    try
                    {
                        again = restartNetwork();
                    }
                    catch (Exception e)
                    {
                        log.Error("The Wi-Fi of the camera could not be turned off and on again.", e);
                    }

                    restartTime += watch.ElapsedMilliseconds - before;
                    nextAttempt = watch.ElapsedMilliseconds;
                    log.WarnFormat("The Wi-Fi of the camera turned off and on again in {0} ms (said on: {1}).", watch.ElapsedMilliseconds - before, again);
                    continue;
                }

                // The network of the camera may not be heard yet (it just turned on): looked for, then asked again.
                if (watch.ElapsedMilliseconds >= nextAttempt)
                {
                    Scan(ssid);
                    Thread.Sleep(1500);
                    WlanConnectionParameters parameters = new WlanConnectionParameters
                    {
                        ConnectionMode = ModeProfile,
                        Profile = ssid,
                        Ssid = IntPtr.Zero,
                        DesiredBssidList = IntPtr.Zero,
                        BssType = BssInfrastructure,
                        Flags = 0
                    };

                    error = WlanConnect(handle, ref used, ref parameters, IntPtr.Zero);
                    if (error != 0)
                    {
                        lastError = error;
                        log.DebugFormat("Joining the Wi-Fi of the camera: {0}.", error);
                    }

                    nextAttempt = watch.ElapsedMilliseconds + 6000;
                }

                Thread.Sleep(300);
            }

            if (token.IsCancellationRequested)
                return null;

            // (2.55.4) Why not, at the level the daily keeps: whether the computer hears the network of the camera at all (its band).
            log.WarnFormat("Did not join the Wi-Fi of the camera in {0} s (\"{1}\", the only adapter: {2}, last error {3}; its network {4}; {5}).",
                timeoutMs / 1000, AdapterName, SharedAdapter, lastError, Heard(ssid), OthersText(ssid));

            return GoProText.T("ο υπολογιστής δεν μπήκε στο Wi-Fi της κάμερας σε " + (timeoutMs / 1000) + " s: δες αν το Wi-Fi του υπολογιστή είναι ανοιχτό.",
                "the computer did not join the Wi-Fi of the camera within " + (timeoutMs / 1000) + " s: check that the Wi-Fi of the computer is on.");
        }

        /// <summary>(Swim 2.55.0) The computer is still on the network of the camera (Windows may leave a network without internet).</summary>
        public bool OnCamera()
        {
            try
            {
                return handle != IntPtr.Zero && joined && !string.IsNullOrEmpty(cameraProfile) && CurrentProfile(used) == cameraProfile;
            }
            catch (Exception e)
            {
                log.Debug("Could not look at the network of the computer.", e);
                return false;
            }
        }

        /// <summary>
        /// (Swim 2.55.0) Back on the network of the camera after the computer left it in the middle of a download (up to `timeoutMs`).
        /// Returns null when it worked, else what went wrong.
        /// </summary>
        public string Rejoin(int timeoutMs, CancellationToken token)
        {
            if (handle == IntPtr.Zero || !joined || string.IsNullOrEmpty(cameraProfile))
                return GoProText.T("ο υπολογιστής δεν είναι πια στο Wi-Fi της κάμερας.", "the computer is no longer on the Wi-Fi of the camera.");

            Stopwatch watch = Stopwatch.StartNew();
            long nextAttempt = 0;
            while (watch.ElapsedMilliseconds < timeoutMs && !token.IsCancellationRequested)
            {
                if (CurrentProfile(used) == cameraProfile)
                {
                    log.DebugFormat("Back on the Wi-Fi of the camera after {0} ms.", watch.ElapsedMilliseconds);
                    return null;
                }

                if (watch.ElapsedMilliseconds >= nextAttempt)
                {
                    WlanConnectionParameters parameters = new WlanConnectionParameters
                    {
                        ConnectionMode = ModeProfile,
                        Profile = cameraProfile,
                        Ssid = IntPtr.Zero,
                        DesiredBssidList = IntPtr.Zero,
                        BssType = BssInfrastructure,
                        Flags = 0
                    };

                    uint error = WlanConnect(handle, ref used, ref parameters, IntPtr.Zero);
                    if (error != 0)
                        log.DebugFormat("Joining the Wi-Fi of the camera again: {0}.", error);

                    nextAttempt = watch.ElapsedMilliseconds + 6000;
                }

                Thread.Sleep(300);
            }

            return GoProText.T("ο υπολογιστής δεν ξαναμπήκε στο Wi-Fi της κάμερας.", "the computer did not join the Wi-Fi of the camera again.");
        }

        /// <summary>Back to the network of before (or off the network of the camera); the profile of the camera is removed.</summary>
        public void Leave()
        {
            if (handle == IntPtr.Zero || !joined)
                return;

            try
            {
                bool back = false;
                if (!string.IsNullOrEmpty(previousProfile))
                {
                    WlanConnectionParameters parameters = new WlanConnectionParameters
                    {
                        ConnectionMode = ModeProfile,
                        Profile = previousProfile,
                        Ssid = IntPtr.Zero,
                        DesiredBssidList = IntPtr.Zero,
                        BssType = BssInfrastructure,
                        Flags = 0
                    };

                    uint error = WlanConnect(handle, ref used, ref parameters, IntPtr.Zero);
                    back = error == 0;
                    if (!back)
                        log.ErrorFormat("Could not go back to the previous Wi-Fi network: {0}.", error);
                    else
                        log.Debug("Back to the previous Wi-Fi network.");
                }

                if (!back)
                    WlanDisconnect(handle, ref used, IntPtr.Zero);

                // Not left in the list of the networks of the user (once the computer has moved on).
                if (!string.IsNullOrEmpty(cameraProfile))
                {
                    for (int i = 0; i < 20 && back && CurrentProfile(used) == cameraProfile; i++)
                        Thread.Sleep(100);

                    WlanDeleteProfile(handle, ref used, cameraProfile, IntPtr.Zero);
                }
            }
            catch (Exception e)
            {
                log.Error("Error while leaving the Wi-Fi of the camera.", e);
            }
            finally
            {
                joined = false;
            }
        }

        public void Dispose()
        {
            Leave();
            if (handle != IntPtr.Zero)
            {
                WlanCloseHandle(handle, IntPtr.Zero);
                handle = IntPtr.Zero;
            }
        }

        /// <summary>A scan for the network of the camera (by its name, so that it is heard at once).</summary>
        private void Scan(string ssid)
        {
            IntPtr dot11 = IntPtr.Zero;
            try
            {
                byte[] name = Encoding.UTF8.GetBytes(ssid);
                if (name.Length > 32)
                    return;

                // DOT11_SSID: the length (4 bytes) and 32 bytes.
                dot11 = Marshal.AllocHGlobal(36);
                for (int i = 0; i < 36; i++)
                    Marshal.WriteByte(dot11, i, 0);

                Marshal.WriteInt32(dot11, 0, name.Length);
                Marshal.Copy(name, 0, IntPtr.Add(dot11, 4), name.Length);
                WlanScan(handle, ref used, dot11, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception e)
            {
                log.Debug("Could not scan for the Wi-Fi of the camera.", e);
            }
            finally
            {
                if (dot11 != IntPtr.Zero)
                    Marshal.FreeHGlobal(dot11);
            }
        }

        private static List<Interface> Interfaces(IntPtr h)
        {
            List<Interface> result = new List<Interface>();
            IntPtr list;
            if (WlanEnumInterfaces(h, IntPtr.Zero, out list) != 0 || list == IntPtr.Zero)
                return result;

            try
            {
                int count = Marshal.ReadInt32(list, 0);
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = IntPtr.Add(list, 8 + i * InterfaceInfoSize);
                    Interface info = new Interface();
                    info.Id = (Guid)Marshal.PtrToStructure(item, typeof(Guid));
                    info.Description = Marshal.PtrToStringUni(IntPtr.Add(item, 16));
                    info.State = Marshal.ReadInt32(item, 16 + 512);
                    result.Add(info);
                }
            }
            finally
            {
                WlanFreeMemory(list);
            }

            return result;
        }

        /// <summary>The profile (network) an adapter is connected to, or null.</summary>
        /// <summary>
        /// (2.55.0) The link to the camera for the log: its channel and band, the kind of Wi-Fi, the signal and the rates (kbit/s from
        /// Windows): a camera on 2.4 GHz gives its videos at about 5 MB/s.
        /// </summary>
        private string LinkText(Guid id)
        {
            try
            {
                string channelText = "channel ?";
                uint size;
                IntPtr data;
                int type;
                if (WlanQueryInterface(handle, ref id, OpcodeChannelNumber, IntPtr.Zero, out size, out data, out type) == 0 && data != IntPtr.Zero)
                {
                    try
                    {
                        int channel = Marshal.ReadInt32(data, 0);
                        channelText = "channel " + channel + (channel >= 1 && channel <= 14 ? ", 2.4 GHz" : (channel >= 32 ? ", 5 GHz" : ""));
                    }
                    finally
                    {
                        WlanFreeMemory(data);
                    }
                }

                if (WlanQueryInterface(handle, ref id, OpcodeCurrentConnection, IntPtr.Zero, out size, out data, out type) != 0 || data == IntPtr.Zero)
                    return channelText;

                try
                {
                    if (size < 588)
                        return channelText;

                    // WLAN_CONNECTION_ATTRIBUTES: its association attributes at 520 (the kind at 568, the signal at 576, the rates at 580).
                    int phy = Marshal.ReadInt32(data, 568);
                    int signal = Marshal.ReadInt32(data, 576);
                    int rx = Marshal.ReadInt32(data, 580);
                    int tx = Marshal.ReadInt32(data, 584);
                    string kind = phy == 4 ? "802.11a" : phy == 6 ? "802.11g" : phy == 7 ? "802.11n" : phy == 8 ? "802.11ac" : phy == 10 ? "802.11ax" : phy == 11 ? "802.11be" : "phy " + phy;
                    return string.Format("{0}, {1}, signal {2} %, {3}/{4} Mbit/s", channelText, kind, signal, rx / 1000, tx / 1000);
                }
                finally
                {
                    WlanFreeMemory(data);
                }
            }
            catch (Exception e)
            {
                log.Debug("Could not read the link to the camera.", e);
                return "?";
            }
        }

        /// <summary>(2.56.2) The network of the camera is in the list of the networks heard.</summary>
        private bool IsHeard(string ssid)
        {
            return Heard(ssid).StartsWith("heard", StringComparison.Ordinal);
        }

        /// <summary>
        /// (2.56.2) What else is heard, for the log (no names): how many networks named as the networks of GoPro cameras ("GP" and digits),
        /// and whether one of them has a name close to that of this camera (another name than the one it gave by Bluetooth).
        /// </summary>
        private string OthersText(string ssid)
        {
            IntPtr list = IntPtr.Zero;
            try
            {
                if (WlanGetAvailableNetworkList(handle, ref used, 0, IntPtr.Zero, out list) != 0 || list == IntPtr.Zero)
                    return "the others not listed";

                int count = Marshal.ReadInt32(list, 0), gopro = 0, close = 0;
                string wanted = (ssid ?? "").Trim().ToUpperInvariant();
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = IntPtr.Add(list, 8 + i * AvailableNetworkSize);
                    int length = Marshal.ReadInt32(item, 512);
                    if (length <= 0 || length > 32)
                        continue;

                    byte[] seen = new byte[length];
                    Marshal.Copy(IntPtr.Add(item, 516), seen, 0, length);
                    string name = Encoding.UTF8.GetString(seen).Trim().ToUpperInvariant();
                    if ((name.Length >= 4 && name.StartsWith("GP", StringComparison.Ordinal) && char.IsDigit(name[2])) || name.Contains("GOPRO") || name.Contains("HERO"))
                        gopro++;
                    if (name != wanted && wanted.Length >= 4 && name.Length >= 4 && (name.Contains(wanted) || wanted.Contains(name) ||
                        (name.Length >= 6 && wanted.Length >= 6 && name.Substring(name.Length - 4) == wanted.Substring(wanted.Length - 4))))
                        close++;
                }

                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "networks of GoPro cameras heard: {0}, with a name close to its own: {1}", gopro, close);
            }
            catch (Exception e)
            {
                log.Debug("Could not list the networks heard.", e);
                return "the others ?";
            }
            finally
            {
                if (list != IntPtr.Zero)
                    WlanFreeMemory(list);
            }
        }

        /// <summary>
        /// (Swim 2.55.4) Whether the adapter hears the network of the camera, for the log: its signal, whether it can be joined (and why
        /// not) and its kinds of Wi-Fi (802.11a/ac: 5 GHz), or how many other networks it hears. Not its name.
        /// </summary>
        private string Heard(string ssid)
        {
            IntPtr list = IntPtr.Zero;
            try
            {
                if (WlanGetAvailableNetworkList(handle, ref used, 0, IntPtr.Zero, out list) != 0 || list == IntPtr.Zero)
                    return "not listed";

                byte[] name = Encoding.UTF8.GetBytes(ssid ?? "");
                int count = Marshal.ReadInt32(list, 0);
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = IntPtr.Add(list, 8 + i * AvailableNetworkSize);
                    int length = Marshal.ReadInt32(item, 512);
                    if (length != name.Length || length > 32)
                        continue;

                    byte[] seen = new byte[length];
                    Marshal.Copy(IntPtr.Add(item, 516), seen, 0, length);
                    bool same = true;
                    for (int k = 0; k < length && same; k++)
                        same = seen[k] == name[k];

                    if (!same)
                        continue;

                    bool connectable = Marshal.ReadInt32(item, 556) != 0;
                    int reason = Marshal.ReadInt32(item, 560);
                    int phyCount = Math.Min(8, Marshal.ReadInt32(item, 564));
                    List<string> kinds = new List<string>();
                    for (int k = 0; k < phyCount; k++)
                    {
                        int phy = Marshal.ReadInt32(item, 568 + 4 * k);
                        kinds.Add(phy == 4 ? "a" : phy == 6 ? "g" : phy == 7 ? "n" : phy == 8 ? "ac" : phy == 10 ? "ax" : phy == 11 ? "be" : phy.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }

                    int signal = Marshal.ReadInt32(item, 604);
                    return string.Format(System.Globalization.CultureInfo.InvariantCulture, "heard: signal {0} %, {1}, 802.11 {2}",
                        signal, connectable ? "can be joined" : "cannot be joined (reason " + reason + ")", string.Join("/", kinds));
                }

                return "not heard (" + count + " other networks heard)";
            }
            catch (Exception e)
            {
                log.Debug("Could not list the networks heard.", e);
                return "?";
            }
            finally
            {
                if (list != IntPtr.Zero)
                    WlanFreeMemory(list);
            }
        }

        private string CurrentProfile(Guid id)
        {
            uint size;
            IntPtr data;
            int type;
            if (WlanQueryInterface(handle, ref id, OpcodeCurrentConnection, IntPtr.Zero, out size, out data, out type) != 0 || data == IntPtr.Zero)
                return null;

            try
            {
                int state = Marshal.ReadInt32(data, 0);
                if (state != StateConnected)
                    return null;

                return Marshal.PtrToStringUni(IntPtr.Add(data, 8));
            }
            finally
            {
                WlanFreeMemory(data);
            }
        }

        private static string ProfileXml(string ssid, string password)
        {
            string name = SecurityElement.Escape(ssid);
            string key = SecurityElement.Escape(password);
            return "<?xml version=\"1.0\"?>" +
                "<WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\">" +
                "<name>" + name + "</name>" +
                "<SSIDConfig><SSID><name>" + name + "</name></SSID></SSIDConfig>" +
                "<connectionType>ESS</connectionType>" +
                "<connectionMode>manual</connectionMode>" +
                "<MSM><security>" +
                "<authEncryption><authentication>WPA2PSK</authentication><encryption>AES</encryption><useOneX>false</useOneX></authEncryption>" +
                "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>" + key + "</keyMaterial></sharedKey>" +
                "</security></MSM>" +
                "</WLANProfile>";
        }
    }
}
