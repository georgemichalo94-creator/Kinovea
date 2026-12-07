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

    /// <summary>(Swim 2.55.0) Where the hub of the motion sensors is found: null while the Bluetooth of Windows is not there.</summary>
    public static class MotionSensors
    {
        public static IMotionSensorHub Hub { get; set; }
    }
}
