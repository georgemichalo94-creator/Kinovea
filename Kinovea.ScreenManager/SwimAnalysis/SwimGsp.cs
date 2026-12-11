#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The Bluetooth link to a motion sensor: writes to its command characteristic (with response) and hears its
    /// notifications. Made by the Bluetooth of Windows (the GoPro library), and by a fictional sensor in the checks.
    /// </summary>
    public interface ISwimSensorLink
    {
        bool IsConnected { get; }
        Task<bool> WriteAsync(byte[] data);
        event Action<byte[]> Notified;
    }

    /// <summary>
    /// (2.55.0) A link that connects again: the sensor drops it when it restarts to close its log, and it is asked again a few seconds
    /// later. Its name is the one the sensor gives itself ("Movesense 233830000123").
    /// </summary>
    public interface ISwimSensorDevice : ISwimSensorLink
    {
        string Name { get; }

        /// <summary>Null when connected, else what went wrong (for the log).</summary>
        Task<string> ConnectAsync(CancellationToken token);

        void Disconnect();
    }

    /// <summary>A log of the sensor: its id, its last change (seconds on the sensor's clock) and its size in bytes.</summary>
    public sealed class SwimSensorLogEntry
    {
        public uint Id;
        public uint LastModified;
        public ulong Size;
    }

    /// <summary>What a sensor says of itself (HELLO).</summary>
    public sealed class SwimSensorHello
    {
        public int ProtocolVersion;
        public string Serial = "";
        public string Product = "";
        public string DfuMac = "";
        public string App = "";
        public string AppVersion = "";
    }

    /// <summary>
    /// (2.55.0) The GATT SensorData Protocol of Movesense (GSP, firmware 2.3 and later; the protocol of Movesense's own tools for a
    /// computer): a command is its code, a reference chosen by us and its data; the sensor answers with the same reference: a
    /// COMMAND_RESPONSE (its HTTP-like status, then data; HELLO without a status), or DATA / DATA_PART2 (a subscription, a log being
    /// fetched). Logging: the config (the paths to record, /Time/Detailed always for the time of day), the state (3 logging, 2 ready),
    /// a restart (system mode 5) to close the log; the entries of the logbook; FETCH_LOG streams the bytes of a log with their offset,
    /// an offset at the size with no bytes at its end.
    /// </summary>
    public static class SwimGsp
    {
        public static readonly Guid Service = new Guid("34802252-7185-4d5d-b431-630e7050e8f0");
        public static readonly Guid WriteCharacteristic = new Guid("34800001-7185-4d5d-b431-630e7050e8f0");
        public static readonly Guid NotifyCharacteristic = new Guid("34800002-7185-4d5d-b431-630e7050e8f0");

        public const byte Hello = 0, Subscribe = 1, Unsubscribe = 2, FetchLog = 3, Get = 4, ClearLogbook = 5, PutDataLoggerConfig = 6,
            PutSystemMode = 7, PutUtcTime = 8, PutDataLoggerState = 9;
        public const byte CommandResponse = 1, Data = 2, DataPart2 = 3;
        public const byte StateReady = 2, StateLogging = 3;
        public const byte ModeApplication = 5;

        /// <summary>The name a sensor advertises: «Movesense» and its serial number.</summary>
        public const string NamePrefix = "Movesense";

        public static byte[] Command(byte code, byte reference, byte[] data)
        {
            byte[] b = new byte[2 + (data == null ? 0 : data.Length)];
            b[0] = code;
            b[1] = reference;
            if (data != null)
                Array.Copy(data, 0, b, 2, data.Length);
            return b;
        }

        /// <summary>Paths as the sensor reads them: UTF-8, each ended by a zero byte.</summary>
        public static byte[] Paths(params string[] paths)
        {
            List<byte> b = new List<byte>();
            foreach (string p in paths)
            {
                b.AddRange(Encoding.UTF8.GetBytes(p));
                b.Add(0);
            }
            return b.ToArray();
        }

        /// <summary>µs since 1970-01-01 UTC, little endian (PUT_UTCTIME).</summary>
        public static byte[] UtcMicroseconds(DateTime utc)
        {
            long us = (utc.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10;
            return BitConverter.GetBytes(us);
        }

        /// <summary>The IMU paths of a rate: acc + gyro (IMU6) and the time of day.</summary>
        public static string[] LogPaths(int rate)
        {
            return new[] { "/Meas/IMU6/" + rate, "/Time/Detailed" };
        }

        public static SwimSensorHello ParseHello(byte[] data, int at)
        {
            SwimSensorHello h = new SwimSensorHello();
            if (data == null || data.Length <= at)
                return h;
            h.ProtocolVersion = data[at];
            List<string> parts = new List<string>();
            int p = at + 1;
            while (p < data.Length && parts.Count < 5)
            {
                int end = Array.IndexOf(data, (byte)0, p);
                if (end < 0)
                    end = data.Length;
                parts.Add(Encoding.UTF8.GetString(data, p, end - p));
                p = end + 1;
            }
            if (parts.Count > 0) h.Serial = parts[0];
            if (parts.Count > 1) h.Product = parts[1];
            if (parts.Count > 2) h.DfuMac = parts[2];
            if (parts.Count > 3) h.App = parts[3];
            if (parts.Count > 4) h.AppVersion = parts[4];
            return h;
        }

        /// <summary>GET /Mem/Logbook/entries: a count (uint8), then 16 bytes an entry (id uint32, last change uint32, size uint64).</summary>
        public static List<SwimSensorLogEntry> ParseEntries(byte[] data)
        {
            List<SwimSensorLogEntry> list = new List<SwimSensorLogEntry>();
            if (data == null || data.Length < 1)
                return list;
            int count = data[0];
            for (int k = 0; k < count && 1 + k * 16 + 16 <= data.Length; k++)
            {
                int at = 1 + k * 16;
                list.Add(new SwimSensorLogEntry
                {
                    Id = BitConverter.ToUInt32(data, at),
                    LastModified = BitConverter.ToUInt32(data, at + 4),
                    Size = BitConverter.ToUInt64(data, at + 8)
                });
            }
            return list;
        }
    }

    /// <summary>
    /// (2.55.0) The bytes of a log as FETCH_LOG sends them: each packet its offset (uint32) and the bytes from there, put in their
    /// place (packets are not acknowledged: a hole is a missing packet); an offset with no bytes is the end of the log.
    /// </summary>
    public sealed class SwimLogAssembler
    {
        private readonly SortedDictionary<long, byte[]> parts = new SortedDictionary<long, byte[]>();
        public bool Ended { get; private set; }
        public long EndOffset { get; private set; }
        public long Received { get; private set; }

        /// <summary>(2.55.4) All the bytes of data that came, a packet sent again counted again (the data of a fetch going on).</summary>
        public long Arrived { get; private set; }

        /// <summary>A DATA payload (after the response code and the reference): true at the end of the log.</summary>
        public bool Add(byte[] payload)
        {
            if (payload == null || payload.Length < 4)
                return false;
            long offset = BitConverter.ToUInt32(payload, 0);
            if (payload.Length == 4)
            {
                Ended = true;
                EndOffset = offset;
                return true;
            }
            byte[] bytes = new byte[payload.Length - 4];
            Array.Copy(payload, 4, bytes, 0, bytes.Length);
            Arrived += bytes.Length;
            if (!parts.ContainsKey(offset))
                Received += bytes.Length;
            parts[offset] = bytes;
            return false;
        }

        /// <summary>The bytes missing before the end (0: whole).</summary>
        public long Missing
        {
            get
            {
                long next = 0, missing = 0;
                foreach (KeyValuePair<long, byte[]> p in parts)
                {
                    if (p.Key > next)
                        missing += p.Key - next;
                    next = Math.Max(next, p.Key + p.Value.Length);
                }
                if (Ended && EndOffset > next)
                    missing += EndOffset - next;
                return missing;
            }
        }

        public byte[] ToArray()
        {
            long size = Ended ? EndOffset : parts.Count == 0 ? 0 : parts.Max(p => p.Key + p.Value.Length);
            byte[] all = new byte[size];
            foreach (KeyValuePair<long, byte[]> p in parts)
            {
                int n = (int)Math.Min(p.Value.Length, Math.Max(0, size - p.Key));
                Array.Copy(p.Value, 0, all, (int)p.Key, n);
            }
            return all;
        }
    }

    /// <summary>
    /// (2.55.0) A conversation with a Movesense sensor over a link: commands matched to their answers by reference, the data of a log
    /// being fetched gathered by its reference. One command at a time with an answer (the sensor has few request slots; a request
    /// without an answer keeps one, a restart frees them).
    /// </summary>
    public sealed class SwimMovesense : IDisposable
    {
        private readonly ISwimSensorLink link;
        private readonly SemaphoreSlim one = new SemaphoreSlim(1, 1);
        private readonly object sync = new object();
        private TaskCompletionSource<KeyValuePair<int, byte[]>> pending;
        private byte pendingReference;
        private bool pendingHello;
        private SwimLogAssembler fetching;
        private byte fetchingReference;
        private TaskCompletionSource<bool> fetchEnded;
        private int nextReference = 10;

        /// <summary>A packet arrived (for the log): its first bytes.</summary>
        public event Action<string> Trace;

        public TimeSpan CommandTimeout = TimeSpan.FromSeconds(6);

        public SwimMovesense(ISwimSensorLink link)
        {
            this.link = link;
            link.Notified += OnNotified;
        }

        public void Dispose()
        {
            link.Notified -= OnNotified;
        }

        private byte NewReference()
        {
            lock (sync)
            {
                nextReference = nextReference >= 250 ? 10 : nextReference + 1;
                return (byte)nextReference;
            }
        }

        private void OnNotified(byte[] packet)
        {
            if (packet == null || packet.Length < 2)
                return;
            byte code = packet[0], reference = packet[1];
            if (Trace != null)
                Trace(string.Format("← {0} ref {1} · {2} bytes", code, reference, packet.Length));

            lock (sync)
            {
                if (code == SwimGsp.CommandResponse && pending != null && reference == pendingReference)
                {
                    int status;
                    byte[] data;
                    if (pendingHello)
                    {
                        status = 200;
                        data = packet.Skip(2).ToArray();
                    }
                    else
                    {
                        status = packet.Length >= 4 ? BitConverter.ToUInt16(packet, 2) : 0;
                        data = packet.Length > 4 ? packet.Skip(4).ToArray() : new byte[0];
                    }
                    TaskCompletionSource<KeyValuePair<int, byte[]>> done = pending;
                    pending = null;
                    done.TrySetResult(new KeyValuePair<int, byte[]>(status, data));
                    return;
                }

                if ((code == SwimGsp.Data || code == SwimGsp.DataPart2) && fetching != null && reference == fetchingReference)
                {
                    if (fetching.Add(packet.Skip(2).ToArray()) && fetchEnded != null)
                        fetchEnded.TrySetResult(true);
                }
            }
        }

        /// <summary>A command and its answer (status, data); status 0 when the sensor did not answer in time.</summary>
        public Task<KeyValuePair<int, byte[]>> SendAsync(byte code, byte[] data, CancellationToken token)
        {
            return SendAsync(code, data, CommandTimeout, token);
        }

        /// <summary>A command and its answer, waited for so long at most.</summary>
        public async Task<KeyValuePair<int, byte[]>> SendAsync(byte code, byte[] data, TimeSpan wait, CancellationToken token)
        {
            await one.WaitAsync(token).ConfigureAwait(false);
            try
            {
                byte reference = NewReference();
                // The answer goes on apart from the thread of the notification (which holds the lock of the answers).
                TaskCompletionSource<KeyValuePair<int, byte[]>> tcs = new TaskCompletionSource<KeyValuePair<int, byte[]>>(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (sync)
                {
                    pending = tcs;
                    pendingReference = reference;
                    pendingHello = code == SwimGsp.Hello;
                }

                if (Trace != null)
                    Trace(string.Format("→ {0} ref {1}", code, reference));
                if (!await link.WriteAsync(SwimGsp.Command(code, reference, data)).ConfigureAwait(false))
                {
                    lock (sync)
                        pending = null;
                    return new KeyValuePair<int, byte[]>(0, new byte[0]);
                }

                Task finished = await Task.WhenAny(tcs.Task, Task.Delay(wait, token)).ConfigureAwait(false);
                if (finished != tcs.Task)
                {
                    lock (sync)
                        pending = null;
                    return new KeyValuePair<int, byte[]>(0, new byte[0]);
                }
                return tcs.Task.Result;
            }
            finally
            {
                one.Release();
            }
        }

        public async Task<SwimSensorHello> HelloAsync(CancellationToken token)
        {
            KeyValuePair<int, byte[]> r = await SendAsync(SwimGsp.Hello, null, token).ConfigureAwait(false);
            return r.Key == 200 ? SwimGsp.ParseHello(r.Value, 0) : null;
        }

        /// <summary>The state of the logger (2 ready, 3 logging), -1 without an answer.</summary>
        public async Task<int> StateAsync(CancellationToken token)
        {
            KeyValuePair<int, byte[]> r = await SendAsync(SwimGsp.Get, SwimGsp.Paths("/Mem/DataLogger/State"), token).ConfigureAwait(false);
            return r.Key == 200 && r.Value.Length > 0 ? r.Value[0] : -1;
        }

        /// <summary>The battery, %, -1 without an answer.</summary>
        public async Task<int> BatteryAsync(CancellationToken token)
        {
            KeyValuePair<int, byte[]> r = await SendAsync(SwimGsp.Get, SwimGsp.Paths("/System/Energy/Level"), token).ConfigureAwait(false);
            return r.Key == 200 && r.Value.Length > 0 ? r.Value[0] : -1;
        }

        /// <summary>
        /// Starts a recording: the time of day of the computer to the sensor, what to record (acc + gyro at the rate, the time of day),
        /// logging. Null when it started, else why not.
        /// </summary>
        public async Task<string> StartAsync(int rate, DateTime utcNow, CancellationToken token)
        {
            KeyValuePair<int, byte[]> r = await SendAsync(SwimGsp.PutUtcTime, SwimGsp.UtcMicroseconds(utcNow), token).ConfigureAwait(false);
            if (r.Key != 200)
                return "time " + r.Key;
            r = await SendAsync(SwimGsp.PutDataLoggerConfig, SwimGsp.Paths(SwimGsp.LogPaths(rate)), token).ConfigureAwait(false);
            if (r.Key != 200)
                return "config " + r.Key;
            r = await SendAsync(SwimGsp.PutDataLoggerState, new[] { SwimGsp.StateLogging }, token).ConfigureAwait(false);
            return r.Key == 200 ? null : "start " + r.Key;
        }

        /// <summary>Stops logging; then a restart closes the log (the link drops, the sensor is back in about 4 s).</summary>
        public async Task<string> StopAsync(bool restart, CancellationToken token)
        {
            KeyValuePair<int, byte[]> r = await SendAsync(SwimGsp.PutDataLoggerState, new[] { SwimGsp.StateReady }, token).ConfigureAwait(false);
            if (r.Key != 200)
                return "stop " + r.Key;
            if (!restart)
                return null;

            // The answer may not come: the sensor restarts at once.
            r = await SendAsync(SwimGsp.PutSystemMode, new[] { SwimGsp.ModeApplication }, TimeSpan.FromSeconds(1.5), token).ConfigureAwait(false);
            return r.Key == 200 || r.Key == 202 || r.Key == 0 ? null : "restart " + r.Key;
        }

        public async Task<List<SwimSensorLogEntry>> EntriesAsync(CancellationToken token)
        {
            KeyValuePair<int, byte[]> r = await SendAsync(SwimGsp.Get, SwimGsp.Paths("/Mem/Logbook/entries"), token).ConfigureAwait(false);
            return r.Key == 200 ? SwimGsp.ParseEntries(r.Value) : null;
        }

        /// <summary>
        /// (2.55.3) The logbook with the status of its answer: 200 its whole list; 100 only its first part (Movesense: «If the status was
        /// HTTP_OK, the list is complete»; an answer is at most the size of one packet); 0 no answer in time; another status, none.
        /// </summary>
        public async Task<KeyValuePair<int, List<SwimSensorLogEntry>>> LogbookAsync(CancellationToken token)
        {
            KeyValuePair<int, byte[]> r = await SendAsync(SwimGsp.Get, SwimGsp.Paths("/Mem/Logbook/entries"), token).ConfigureAwait(false);
            List<SwimSensorLogEntry> list = r.Key == 200 || r.Key == 100 ? SwimGsp.ParseEntries(r.Value) : null;
            return new KeyValuePair<int, List<SwimSensorLogEntry>>(r.Key, list);
        }

        /// <summary>(2.55.3) Empties the logbook of the sensor (CLEAR_LOGBOOK): null when done, else why ("clear 0": no answer in time).</summary>
        public async Task<string> ClearLogbookAsync(TimeSpan wait, CancellationToken token)
        {
            KeyValuePair<int, byte[]> r = await SendAsync(SwimGsp.ClearLogbook, null, wait, token).ConfigureAwait(false);
            return r.Key == 200 || r.Key == 202 || r.Key == 204 ? null : "clear " + r.Key;
        }

        /// <summary>
        /// The bytes of a log (SBEM); null when the sensor refused or the log came with a hole. Waits for its end; a pause of the data
        /// longer than <paramref name="stall"/> ends it.
        /// </summary>
        public async Task<byte[]> FetchAsync(uint id, IProgress<long> progress, TimeSpan stall, CancellationToken token)
        {
            SwimLogAssembler log = new SwimLogAssembler();
            string why = await FetchIntoAsync(id, log, progress, stall, token).ConfigureAwait(false);
            return why == null ? log.ToArray() : null;
        }

        /// <summary>(2.55.4) How often a fetch going on looks at its data and its link.</summary>
        public TimeSpan FetchTick = TimeSpan.FromMilliseconds(200);

        /// <summary>
        /// (2.55.4) Fetches a log into `log`: what came before stays there (a fetch again, which the sensor sends from its start, fills
        /// the holes of the one before). Null when it came whole, else why it ended: "refused N", "no answer", "not written", "link lost"
        /// (at once, not after the pause: at the pool the link dropped in the middle of a log and the fetch again found no link),
        /// "stalled" (no data for <paramref name="stall"/>), "holes" (its end came, bytes missing), "cancelled". The progress: the bytes of
        /// the log known so far, as they come.
        /// </summary>
        public Task<string> FetchIntoAsync(uint id, SwimLogAssembler log, IProgress<long> progress, TimeSpan stall, CancellationToken token)
        {
            return FetchIntoAsync(id, log, progress, stall, TimeSpan.Zero, 0, token);
        }

        /// <summary>
        /// (2.56.0) As above; also "slow": slower than `slowRate` (bytes/s) `slowAfter` after its data began (TimeSpan.Zero: never). At the
        /// pool (11.12.2026) the first fetch after the videos came at 0.7 kB/s for a minute before its link dropped, the next one on a
        /// link made again at 21 kB/s in 5 s.
        /// </summary>
        public async Task<string> FetchIntoAsync(uint id, SwimLogAssembler log, IProgress<long> progress, TimeSpan stall, TimeSpan slowAfter, double slowRate,
            CancellationToken token)
        {
            TaskCompletionSource<bool> ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            byte reference;
            try
            {
                await one.WaitAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return "cancelled";
            }

            try
            {
                reference = NewReference();
                TaskCompletionSource<KeyValuePair<int, byte[]>> tcs = new TaskCompletionSource<KeyValuePair<int, byte[]>>(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (sync)
                {
                    pending = tcs;
                    pendingReference = reference;
                    pendingHello = false;
                    fetching = log;
                    fetchingReference = reference;
                    fetchEnded = ended;
                }

                if (!await link.WriteAsync(SwimGsp.Command(SwimGsp.FetchLog, reference, BitConverter.GetBytes(id))).ConfigureAwait(false))
                    return link.IsConnected ? "not written" : "link lost";

                Task first = await Task.WhenAny(tcs.Task, Task.Delay(CommandTimeout, token)).ConfigureAwait(false);
                if (token.IsCancellationRequested)
                    return "cancelled";
                if (first != tcs.Task)
                    return link.IsConnected ? "no answer" : "link lost";
                if (tcs.Task.Result.Key != 200)
                    return "refused " + tcs.Task.Result.Key;

                long seen = -1;
                DateTime lastData = DateTime.UtcNow;
                long arrivedAtStart = log.Arrived;
                DateTime dataBegan = DateTime.MinValue;
                while (!ended.Task.IsCompleted)
                {
                    Task t = await Task.WhenAny(ended.Task, Task.Delay(FetchTick, token)).ConfigureAwait(false);
                    if (t == ended.Task)
                        break;
                    if (token.IsCancellationRequested)
                        return "cancelled";

                    long now = log.Arrived;
                    if (now != seen)
                    {
                        seen = now;
                        lastData = DateTime.UtcNow;
                        if (dataBegan == DateTime.MinValue && now > arrivedAtStart)
                            dataBegan = DateTime.UtcNow;
                        if (progress != null)
                            progress.Report(log.Received);
                    }

                    if (!link.IsConnected)
                        return "link lost";
                    if (DateTime.UtcNow - lastData >= stall)
                        return "stalled";
                    if (slowAfter > TimeSpan.Zero && dataBegan != DateTime.MinValue && DateTime.UtcNow - dataBegan >= slowAfter &&
                        TooSlow(now - arrivedAtStart, (DateTime.UtcNow - dataBegan).TotalSeconds, slowRate))
                        return "slow";
                }
            }
            finally
            {
                lock (sync)
                {
                    fetching = null;
                    fetchEnded = null;
                    pending = null;
                }
                one.Release();
            }

            if (progress != null)
                progress.Report(log.Received);
            return log.Ended && log.Missing == 0 ? null : "holes";
        }

        /// <summary>(2.56.0) Bytes come slower than `rate` (bytes/s) over `seconds`.</summary>
        public static bool TooSlow(long bytes, double seconds, double rate)
        {
            return rate > 0 && seconds > 0 && bytes / seconds < rate;
        }
    }
}
