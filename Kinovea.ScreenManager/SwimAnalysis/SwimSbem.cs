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
using System.Text;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The recording of a motion sensor (Movesense Flash on the swimmer's hips): the accelerometer and the gyroscope at their
    /// rate, the magnetometer when it was recorded, and the anchors of the clock of the sensor to the time of day.
    /// </summary>
    public sealed class SwimImuRecording
    {
        /// <summary>The time of each sample, seconds on the clock of the sensor (its milliseconds / 1000).</summary>
        public double[] Time = new double[0];

        /// <summary>Acceleration, m/s², three values a sample (x, y, z), gravity included.</summary>
        public float[] Acc = new float[0];

        /// <summary>Angular rate, degrees a second, three values a sample (x, y, z).</summary>
        public float[] Gyro = new float[0];

        /// <summary>Magnetic field, µT, three values a sample; empty when not recorded.</summary>
        public float[] Magn = new float[0];

        /// <summary>Pairs of the clock of the sensor (ms) and the UTC time of the same moment (µs since 1970), from /Time/Detailed.</summary>
        public List<KeyValuePair<long, long>> Anchors = new List<KeyValuePair<long, long>>();

        /// <summary>(2.55.0) The calibration of the sensor was applied to its accelerations (SwimImuCalibration).</summary>
        public bool Calibrated;

        /// <summary>The stream the samples came from (MeasIMU6, MeasIMU9, MeasAcc…).</summary>
        public string Stream = "";

        /// <summary>What did not decode, for the log.</summary>
        public List<string> Warnings = new List<string>();

        public int Count { get { return Time.Length; } }

        /// <summary>Samples a second, from the times (the median step).</summary>
        public double Rate
        {
            get
            {
                if (Time.Length < 3)
                    return 0;
                List<double> steps = new List<double>();
                for (int i = 1; i < Time.Length; i++)
                    steps.Add(Time[i] - Time[i - 1]);
                steps.Sort();
                double median = steps[steps.Count / 2];
                return median > 0 ? 1.0 / median : 0;
            }
        }

        /// <summary>The UTC time (µs) of a time of the clock of the sensor (s), from the nearest anchor; null without anchors.</summary>
        public long? UtcOf(double sensorSeconds)
        {
            if (Anchors.Count == 0)
                return null;
            long ms = (long)Math.Round(sensorSeconds * 1000.0);
            KeyValuePair<long, long> near = Anchors.OrderBy(a => Math.Abs(a.Key - ms)).First();
            return near.Value + (ms - near.Key) * 1000L;
        }

        /// <summary>
        /// (2.56.11) The samples after a time of the clock of the sensor (s) taken out (the log of an attempt after the cameras stopped:
        /// it records until it is downloaded, 30 – 80 s more on 14.12.2026: the swimmer standing, getting out). Not when fewer than 50
        /// samples would stay. True when some were taken out.
        /// </summary>
        public bool CutAfter(double seconds)
        {
            int n = Time.Length;
            if (double.IsNaN(seconds) || n == 0 || seconds >= Time[n - 1])
                return false;

            int keep = Array.BinarySearch(Time, seconds);
            keep = keep < 0 ? ~keep : keep + 1;
            if (keep < 50 || keep >= n)
                return false;

            double[] time = new double[keep];
            Array.Copy(Time, time, keep);
            Time = time;
            if (Acc.Length >= 3 * n)
            {
                float[] acc = new float[3 * keep];
                Array.Copy(Acc, acc, 3 * keep);
                Acc = acc;
            }

            if (Gyro.Length >= 3 * n)
            {
                float[] gyro = new float[3 * keep];
                Array.Copy(Gyro, gyro, 3 * keep);
                Gyro = gyro;
            }

            if (Magn.Length >= 3 * n)
            {
                float[] magn = new float[3 * keep];
                Array.Copy(Magn, magn, 3 * keep);
                Magn = magn;
            }

            return true;
        }

        /// <summary>(2.55.0) A time of day (UTC, µs since 1970) on the clock of the sensor (seconds), by its nearest anchor.</summary>
        public double? SecondsOfUtc(long utcMicroseconds)
        {
            if (Anchors.Count == 0)
                return null;
            KeyValuePair<long, long> near = Anchors.OrderBy(a => Math.Abs(a.Value - utcMicroseconds)).First();
            return (near.Key + (utcMicroseconds - near.Value) / 1000.0) / 1000.0;
        }
    }

    /// <summary>
    /// (2.55.0) SBEM, the binary format of the recordings of a Movesense sensor (a whole log downloaded with FETCH_LOG): an 8-byte
    /// header ("SBEM0112") and chunks of id, length and payload. Id 0 is a descriptor (the data id it defines, then lines: &lt;PTH&gt;
    /// the path of the value, &lt;FRM&gt; its binary type, &lt;MOD&gt; its scale, &lt;GRP&gt; the ids of a group, &lt;PTH&gt;[ and ]
    /// around repeated elements); any other id is data laid out as its descriptor says (a Flash log carries its descriptors inline).
    /// A chunk whose size is not the size of its descriptor is skipped, as the reference tool does.
    /// After the description of the format by movesense-commander (MIT) and Movesense's sbem-tools (MIT), checked against their test
    /// files in CI.
    /// </summary>
    public static class SwimSbem
    {
        public const int Escape = 0xFF;

        private sealed class Desc
        {
            public int Id;
            public string Path;
            public string Format;
            public int Size;
            public double Scale = 1.0;
            public List<int> Group;
            public bool Marker;
            public bool Dummy;
        }

        private static readonly Dictionary<string, int> sizes = new Dictionary<string, int>
        {
            { "int8", 1 }, { "uint8", 1 }, { "bool", 1 }, { "int16", 2 }, { "uint16", 2 }, { "int32", 4 }, { "uint32", 4 },
            { "float32", 4 }, { "int64", 8 }, { "uint64", 8 }, { "float64", 8 }
        };

        /// <summary>The chunks of a file: id and payload; false when the file ended in the middle of a chunk.</summary>
        public static bool ReadChunks(byte[] bytes, List<KeyValuePair<int, byte[]>> chunks, List<string> warnings)
        {
            if (bytes == null || bytes.Length < 8)
            {
                warnings.Add("too short for the header");
                return false;
            }

            string header = Encoding.ASCII.GetString(bytes, 0, 8);
            if (!header.StartsWith("SBEM", StringComparison.Ordinal))
                warnings.Add("header " + header);

            int p = 8;
            while (p < bytes.Length)
            {
                int start = p;
                int id = bytes[p++];
                if (id == Escape)
                {
                    if (p + 2 > bytes.Length)
                        return Truncated(warnings, start);
                    id = bytes[p] | (bytes[p + 1] << 8);
                    p += 2;
                }

                if (p >= bytes.Length)
                    return Truncated(warnings, start);
                long length = bytes[p++];
                if (length == Escape)
                {
                    if (p + 4 > bytes.Length)
                        return Truncated(warnings, start);
                    length = (long)BitConverter.ToUInt32(bytes, p);
                    p += 4;
                }

                if (p + length > bytes.Length)
                    return Truncated(warnings, start);
                byte[] payload = new byte[length];
                Array.Copy(bytes, p, payload, 0, (int)length);
                p += (int)length;
                chunks.Add(new KeyValuePair<int, byte[]>(id, payload));
            }

            return true;
        }

        private static bool Truncated(List<string> warnings, int at)
        {
            warnings.Add("truncated at byte " + at);
            return false;
        }

        private static Desc ParseDescriptor(byte[] payload)
        {
            if (payload.Length < 2)
                return null;
            Desc d = new Desc { Id = payload[0] | (payload[1] << 8) };
            int end = payload.Length;
            if (end > 2 && payload[end - 1] == 0)
                end--;
            string text = Encoding.UTF8.GetString(payload, 2, end - 2);
            string mod = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim().TrimEnd('\0');
                if (line.StartsWith("<PTH>", StringComparison.Ordinal))
                {
                    d.Path = line.Substring(5).Trim();
                }
                else if (line.StartsWith("<FRM>", StringComparison.Ordinal))
                {
                    string[] parts = line.Substring(5).Split(',');
                    d.Format = parts[0].Trim();
                    if (parts.Length > 1)
                        mod = parts[1].Trim();
                }
                else if (line.StartsWith("<MOD>", StringComparison.Ordinal))
                {
                    mod = line.Substring(5).Trim();
                }
                else if (line.StartsWith("<GRP>", StringComparison.Ordinal))
                {
                    d.Group = new List<int>();
                    foreach (string part in line.Substring(5).Split(','))
                    {
                        int child;
                        if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out child))
                            d.Group.Add(child);
                    }
                }
            }

            if (d.Group != null)
                return d;
            if (d.Path == "[" || d.Path == "]")
            {
                d.Marker = true;
                return d;
            }
            if (d.Path == null || d.Path.StartsWith("+", StringComparison.Ordinal))
            {
                d.Dummy = true;
                return d;
            }

            d.Path = d.Path.Replace("Samples+Array.", "Samples+").Replace("Samples.Array.", "Samples.");
            int size;
            d.Size = d.Format != null && sizes.TryGetValue(d.Format, out size) ? size : -1;
            if (!string.IsNullOrEmpty(mod))
            {
                // The decode expression first: «x*0.001,…».
                string first = mod.Split(',')[0].Replace(" ", "");
                double scale;
                if (first.StartsWith("x*", StringComparison.Ordinal) &&
                    double.TryParse(first.Substring(2), NumberStyles.Float, CultureInfo.InvariantCulture, out scale) && scale != 0)
                    d.Scale = scale;
            }

            return d;
        }

        /// <summary>The leaves of an id in order (groups expanded, repeats kept); null when a part is unknown or of no fixed size.</summary>
        private static List<Desc> Flatten(int id, Dictionary<int, Desc> descs, HashSet<int> visiting)
        {
            Desc d;
            if (!descs.TryGetValue(id, out d))
                return null;
            if (d.Marker || d.Dummy)
                return new List<Desc>();
            if (d.Group == null)
                return d.Size > 0 ? new List<Desc> { d } : null;
            if (!visiting.Add(id))
                return null;
            List<Desc> list = new List<Desc>();
            foreach (int child in d.Group)
            {
                List<Desc> sub = Flatten(child, descs, visiting);
                if (sub == null)
                {
                    visiting.Remove(id);
                    return null;
                }
                list.AddRange(sub);
            }
            visiting.Remove(id);
            return list;
        }

        private static double Read(byte[] b, int at, string format)
        {
            switch (format)
            {
                case "int8": return (sbyte)b[at];
                case "uint8": return b[at];
                case "bool": return b[at] != 0 ? 1 : 0;
                case "int16": return BitConverter.ToInt16(b, at);
                case "uint16": return BitConverter.ToUInt16(b, at);
                case "int32": return BitConverter.ToInt32(b, at);
                case "uint32": return BitConverter.ToUInt32(b, at);
                case "float32": return BitConverter.ToSingle(b, at);
                case "int64": return BitConverter.ToInt64(b, at);
                case "uint64": return BitConverter.ToUInt64(b, at);
                case "float64": return BitConverter.ToDouble(b, at);
                default: return double.NaN;
            }
        }

        /// <summary>The segment of a path after its root («Samples»): the stream (MeasIMU9, TimeDetailed…).</summary>
        private static string StreamOf(string path)
        {
            string[] parts = path.Split('.', '+');
            return parts.Length > 1 ? parts[1] : parts[0];
        }

        /// <summary>
        /// The motion samples of a log: each chunk of an IMU stream (MeasIMU6, MeasIMU9, or MeasAcc with MeasGyro) is its timestamp
        /// (ms) and N samples of each sensor one after the other (acc x,y,z × N, gyro × N, magn × N); the time of each sample between
        /// the timestamps of two chunks; the anchors from TimeDetailed (relativeTime ms, utcTime µs).
        /// </summary>
        public static SwimImuRecording Decode(byte[] bytes)
        {
            SwimImuRecording rec = new SwimImuRecording();
            List<KeyValuePair<int, byte[]>> chunks = new List<KeyValuePair<int, byte[]>>();
            ReadChunks(bytes, chunks, rec.Warnings);

            Dictionary<int, Desc> descs = new Dictionary<int, Desc>();
            Dictionary<int, List<Desc>> flat = new Dictionary<int, List<Desc>>();

            // Per chunk of samples: its timestamp and its vectors.
            List<long> chunkTimes = new List<long>();
            List<List<float[]>> chunkAcc = new List<List<float[]>>();
            List<List<float[]>> chunkGyro = new List<List<float[]>>();
            List<List<float[]>> chunkMagn = new List<List<float[]>>();
            // Separate streams of acc and gyro (MeasAcc, MeasGyro): matched by their timestamps.
            Dictionary<long, List<float[]>> gyroByTime = new Dictionary<long, List<float[]>>();
            int skipped = 0;

            foreach (KeyValuePair<int, byte[]> chunk in chunks)
            {
                if (chunk.Key == 0)
                {
                    Desc d = ParseDescriptor(chunk.Value);
                    if (d != null)
                    {
                        descs[d.Id] = d;
                        flat.Clear();
                    }
                    continue;
                }

                List<Desc> leaves;
                if (!flat.TryGetValue(chunk.Key, out leaves))
                {
                    leaves = Flatten(chunk.Key, descs, new HashSet<int>());
                    flat[chunk.Key] = leaves;
                }

                if (leaves == null || leaves.Sum(l => l.Size) != chunk.Value.Length)
                {
                    skipped++;
                    continue;
                }

                string stream = leaves.Count > 0 ? StreamOf(leaves[0].Path) : "";
                int at = 0;
                long? timestamp = null;
                long? rel = null, utc = null;
                List<float[]> acc = new List<float[]>(), gyro = new List<float[]>(), magn = new List<float[]>();
                foreach (Desc leaf in leaves)
                {
                    double v = Read(chunk.Value, at, leaf.Format) * leaf.Scale;
                    at += leaf.Size;
                    string[] parts = leaf.Path.Split('.', '+');
                    string name = parts[parts.Length - 1];
                    string parent = parts.Length > 1 ? parts[parts.Length - 2] : "";

                    if (stream == "TimeDetailed")
                    {
                        if (name == "relativeTime")
                            rel = (long)v;
                        else if (name == "utcTime")
                            utc = leaf.Format == "uint64" ? (long)BitConverter.ToUInt64(chunk.Value, at - leaf.Size) : BitConverter.ToInt64(chunk.Value, at - leaf.Size);
                        continue;
                    }

                    if (name == "Timestamp")
                    {
                        timestamp = (long)v;
                        continue;
                    }

                    List<float[]> into = parent == "ArrayAcc" ? acc : parent == "ArrayGyro" ? gyro : parent == "ArrayMagn" ? magn : null;
                    if (into == null)
                        continue;
                    int axis = name == "x" ? 0 : name == "y" ? 1 : name == "z" ? 2 : -1;
                    if (axis < 0)
                        continue;
                    if (axis == 0 || into.Count == 0)
                        into.Add(new float[3]);
                    into[into.Count - 1][axis] = (float)v;
                }

                if (stream == "TimeDetailed")
                {
                    if (rel.HasValue && utc.HasValue)
                        rec.Anchors.Add(new KeyValuePair<long, long>(rel.Value, utc.Value));
                    continue;
                }

                if (!timestamp.HasValue)
                    continue;

                if (acc.Count > 0)
                {
                    if (string.IsNullOrEmpty(rec.Stream))
                        rec.Stream = stream;
                    chunkTimes.Add(timestamp.Value);
                    chunkAcc.Add(acc);
                    chunkGyro.Add(gyro);
                    chunkMagn.Add(magn);
                }
                else if (gyro.Count > 0)
                {
                    gyroByTime[timestamp.Value] = gyro;
                }
            }

            if (skipped > 0)
                rec.Warnings.Add(skipped + " chunks of another size than their descriptor");

            // Gyroscope from its own stream (MeasGyro) where the accelerometer had none in its chunk.
            for (int c = 0; c < chunkTimes.Count; c++)
            {
                List<float[]> g;
                if (chunkGyro[c].Count == 0 && gyroByTime.TryGetValue(chunkTimes[c], out g) && g.Count == chunkAcc[c].Count)
                    chunkGyro[c] = g;
            }

            // The time of each sample: the step between the timestamps of two chunks over the samples of the first; the last chunk
            // with the step before it.
            List<double> time = new List<double>();
            List<float> a = new List<float>(), gy = new List<float>(), mg = new List<float>();
            bool withGyro = chunkGyro.Any(x => x.Count > 0);
            bool withMagn = chunkMagn.Any(x => x.Count > 0);
            double lastStep = 0;
            for (int c = 0; c < chunkTimes.Count; c++)
            {
                int n = chunkAcc[c].Count;
                double step = c + 1 < chunkTimes.Count ? (chunkTimes[c + 1] - chunkTimes[c]) / (double)n : lastStep;
                if (c + 1 < chunkTimes.Count)
                    lastStep = step;
                for (int i = 0; i < n; i++)
                {
                    time.Add((chunkTimes[c] + step * i) / 1000.0);
                    a.AddRange(chunkAcc[c][i]);
                    if (withGyro)
                        gy.AddRange(i < chunkGyro[c].Count ? chunkGyro[c][i] : new[] { float.NaN, float.NaN, float.NaN });
                    if (withMagn)
                        mg.AddRange(i < chunkMagn[c].Count ? chunkMagn[c][i] : new[] { float.NaN, float.NaN, float.NaN });
                }
            }

            rec.Time = time.ToArray();
            rec.Acc = a.ToArray();
            rec.Gyro = gy.ToArray();
            rec.Magn = mg.ToArray();
            return rec;
        }
    }
}
