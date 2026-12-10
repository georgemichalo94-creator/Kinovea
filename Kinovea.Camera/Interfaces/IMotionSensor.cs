#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Kinovea.Camera
{
    /// <summary>
    /// (Swim 2.55.0) A motion sensor heard by Bluetooth (a Movesense on the swimmer): its address, its name and its signal.
    /// </summary>
    public sealed class MotionSensorSighting
    {
        public ulong Address { get; set; }

        /// <summary>Its Bluetooth name ("Movesense 233830000123"); "" while only its advertisement without the name was heard.</summary>
        public string Name { get; set; }

        /// <summary>The signal of its last advertisement (dBm).</summary>
        public short Rssi { get; set; }

        /// <summary>When it was heard last (UTC).</summary>
        public DateTime LastSeen { get; set; }

        public MotionSensorSighting Copy()
        {
            return (MotionSensorSighting)MemberwiseClone();
        }
    }

    /// <summary>
    /// (Swim 2.55.0) The Bluetooth link to a motion sensor: one service with a characteristic that takes the commands (written with
    /// response) and one whose notifications bring the answers and the data. The link does not come back by itself: after a loss (the
    /// sensor restarts to close its log) it is asked again with ConnectAsync.
    /// </summary>
    public interface IMotionSensorLink : IDisposable
    {
        /// <summary>The Bluetooth address of the sensor.</summary>
        ulong Address { get; }

        /// <summary>Connected, with the notifications on.</summary>
        bool IsConnected { get; }

        /// <summary>
        /// Connects: finds the service and its two characteristics and turns the notifications on (what was held of an earlier connection
        /// goes first). Returns null when connected, else what went wrong (for the log).
        /// </summary>
        Task<string> ConnectAsync(CancellationToken token);

        /// <summary>Lets the sensor go (it is free for another computer).</summary>
        void Disconnect();

        /// <summary>Writes a command. False when it could not be written.</summary>
        Task<bool> WriteAsync(byte[] data);

        /// <summary>A notification of the sensor (on any thread).</summary>
        event Action<byte[]> Notified;

        /// <summary>The link was made or lost (on any thread).</summary>
        event EventHandler ConnectionChanged;
    }

    /// <summary>
    /// (Swim 2.55.0) Finds the motion sensors around (by the start of their Bluetooth name) and opens a link to one of them, by the
    /// Bluetooth of Windows. Given by the GoPro library, which has it.
    /// </summary>
    public interface IMotionSensorHub
    {
        /// <summary>Listens (or keeps listening) to the advertisements of the sensors whose name starts so; it stops a minute after the last call.</summary>
        void Listen(string namePrefix);

        /// <summary>The sensors heard within maxAge (copies), the nearest first.</summary>
        IList<MotionSensorSighting> Heard(TimeSpan maxAge);

        /// <summary>The last error of the listening (null when it works).</summary>
        string LastError { get; }

        /// <summary>A link (not connected yet) to the sensor at this address, by its service and its two characteristics.</summary>
        IMotionSensorLink Open(ulong address, Guid service, Guid writeCharacteristic, Guid notifyCharacteristic);
    }

    /// <summary>
    /// (Swim 2.55.4) What Windows says of the link to a sensor, and a link made for throughput asked for a download (Windows 11; on
    /// Windows 10 nothing is known or asked). Given by the link of the GoPro library besides IMotionSensorLink.
    /// </summary>
    public interface IMotionSensorLinkTuning
    {
        /// <summary>The link now, for the log ("interval 30 ms, latency 0, timeout 5000 ms, packets of 247 bytes"); "" when nothing is known.</summary>
        string Describe();

        /// <summary>
        /// Asks Windows for connection parameters made for throughput (the transfer of a log) until the result is disposed; null when
        /// it could not be asked. What Windows answered, for the log, in `said`.
        /// </summary>
        IDisposable Faster(out string said);
    }

    /// <summary>(Swim 2.55.0) Where the hub of the motion sensors is found: null while the Bluetooth of Windows is not there.</summary>
    public static class MotionSensors
    {
        public static IMotionSensorHub Hub { get; set; }

        /// <summary>(Swim 2.55.4) A hold longer than this is not waited for (a download that never said its end).</summary>
        public static readonly TimeSpan LongestDownload = TimeSpan.FromMinutes(5);

        private static readonly object locker = new object();
        private static int downloads;
        private static DateTime since = DateTime.MinValue;

        /// <summary>
        /// (Swim 2.55.5) A sensor began (true) or ended (false) to give its log: the first hold and the last released (on the thread of
        /// the sensor). The GoPro library asks Windows meanwhile for lighter connections of the cameras (they stay connected).
        /// </summary>
        public static event Action<bool> DownloadingChanged;

        /// <summary>
        /// (Swim 2.55.4) A sensor gives its log now (Bluetooth): the downloads of the videos of the cameras by Wi-Fi wait meanwhile (one
        /// does not start, a file going on pauses), the radio of the computer for the sensor alone. At the pool (10.12.2026) the log of a
        /// recording came at 1 kB/s instead of 20 and its link dropped while the videos of that recording came down by Wi-Fi.
        /// </summary>
        public static bool Downloading
        {
            get
            {
                lock (locker)
                    return downloads > 0 && DateTime.UtcNow - since < LongestDownload;
            }
        }

        /// <summary>(Swim 2.55.4) The download of a log starts; it ends when the result is disposed (once).</summary>
        public static IDisposable Download()
        {
            bool first;
            lock (locker)
            {
                first = downloads <= 0;
                if (first)
                {
                    downloads = 0;
                    since = DateTime.UtcNow;
                }

                downloads++;
            }

            if (first)
                RaiseChanged(true);

            return new Hold();
        }

        private static void RaiseChanged(bool on)
        {
            Action<bool> changed = DownloadingChanged;
            if (changed == null)
                return;

            try { changed(on); }
            catch (Exception) { }
        }

        /// <summary>(Swim 2.55.4) Waits while a sensor gives its log, `max` at most. The time waited.</summary>
        public static async Task<TimeSpan> WaitDownloadAsync(TimeSpan max, CancellationToken token)
        {
            DateTime start = DateTime.UtcNow;
            while (Downloading && DateTime.UtcNow - start < max)
                await Task.Delay(250, token).ConfigureAwait(false);

            return DateTime.UtcNow - start;
        }

        private sealed class Hold : IDisposable
        {
            private int done;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref done, 1) != 0)
                    return;

                bool last;
                lock (locker)
                {
                    if (downloads > 0)
                        downloads--;

                    last = downloads == 0;
                }

                if (last)
                    RaiseChanged(false);
            }
        }
    }
}
