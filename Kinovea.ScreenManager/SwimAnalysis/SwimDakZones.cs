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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.44.0) The zones of the ΔΑΚ of an event (Apps Script 2.30.0, sheet «Ζώνες ΔΑΚ»): from the mean ΔΑΚ of our analyses of the same gender,
    /// stroke, distance and pool, ELITE up to the best 10%, ΥΨΗΛΟ up to 25%, ΜΕΤΡΙΟ up to 75%, above it ΧΑΜΗΛΟ (a smaller ΔΑΚ is better),
    /// with the scale of the dial. A value is compared with two decimals, as it is shown (Round2, as swimDak2_ of the Apps Script).
    /// </summary>
    public sealed class SwimDakZones
    {
        /// <summary>How many analyses the zones come from (the zones need 10; fewer: only the count).</summary>
        public int N;

        public double? Elite;
        public double? High;
        public double? Avg;

        /// <summary>The scale of the dial (halves).</summary>
        public double? Min;
        public double? Max;

        /// <summary>The limits typed in the sheet («Χειροκίνητα»).</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool Manual;

        /// <summary>The names of the zones, best first.</summary>
        public static readonly string[] Names = { "ELITE", "ΥΨΗΛΟ", "ΜΕΤΡΙΟ", "ΧΑΜΗΛΟ" };

        /// <summary>The limits are there and in their order.</summary>
        [JsonIgnore]
        public bool HasZones
        {
            get { return Elite.HasValue && High.HasValue && Avg.HasValue && Elite.Value <= High.Value && High.Value <= Avg.Value; }
        }

        /// <summary>A ΔΑΚ with two decimals as it is shown (half up), the same number as Math.round(v * 100 + 1e-9) / 100 of the Apps Script.</summary>
        public static double Round2(double v)
        {
            return Math.Floor(v * 100 + 1e-9 + 0.5) / 100;
        }

        /// <summary>The text of a ΔΑΚ (two decimals, as Round2).</summary>
        public static string Text(double v)
        {
            return Round2(v).ToString("0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>The zone of a value (0 ELITE, 1 ΥΨΗΛΟ, 2 ΜΕΤΡΙΟ, 3 ΧΑΜΗΛΟ) with two decimals, -1 without zones.</summary>
        public int ZoneOf(double value)
        {
            if (!HasZones || double.IsNaN(value) || double.IsInfinity(value))
                return -1;

            double v = Round2(value);
            return v <= Round2(Elite.Value) ? 0 : (v <= Round2(High.Value) ? 1 : (v <= Round2(Avg.Value) ? 2 : 3));
        }

        /// <summary>The zones of an answer of the Google Sheet (dakZones), null when there are none (or no answer).</summary>
        public static SwimDakZones FromJson(JToken token)
        {
            JObject o = token as JObject;
            if (o == null)
                return null;

            Func<string, double?> num = key =>
            {
                JToken v = o[key];
                if (v == null || v.Type == JTokenType.Null)
                    return null;
                double d;
                if (v.Type == JTokenType.Float || v.Type == JTokenType.Integer)
                    d = v.Value<double>();
                else if (!double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    return null;
                return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d;
            };
            SwimDakZones z = new SwimDakZones
            {
                N = (int)Math.Max(0, Math.Round(num("n") ?? 0)),
                Elite = num("elite"),
                High = num("high"),
                Avg = num("avg"),
                Min = num("min"),
                Max = num("max"),
                Manual = o.Value<bool?>("manual") ?? false
            };
            if (!z.HasZones)
            {
                z.Elite = z.High = z.Avg = z.Min = z.Max = null;
                z.Manual = false;
            }

            return z;
        }

        public JObject ToJson()
        {
            JObject o = new JObject();
            o["n"] = N;
            if (HasZones)
            {
                o["elite"] = Elite.Value;
                o["high"] = High.Value;
                o["avg"] = Avg.Value;
                if (Min.HasValue)
                    o["min"] = Min.Value;
                if (Max.HasValue)
                    o["max"] = Max.Value;
                if (Manual)
                    o["manual"] = true;
            }

            return o;
        }

        /// <summary>(2.47.0) The same zones of the legs of a relay (both null too).</summary>
        public static bool SameLegs(List<SwimDakZones> a, List<SwimDakZones> b)
        {
            if (a == null || b == null)
                return a == null && b == null;
            return a.Count == b.Count && a.Zip(b, (x, y) => Same(x, y)).All(same => same);
        }

        /// <summary>The same zones (both null too).</summary>
        public static bool Same(SwimDakZones a, SwimDakZones b)
        {
            if (a == null || b == null)
                return a == null && b == null;
            return a.N == b.N && a.Elite == b.Elite && a.High == b.High && a.Avg == b.Avg && a.Min == b.Min && a.Max == b.Max && a.Manual == b.Manual;
        }

        /// <summary>
        /// The scale of the dial: the zones' (halves around them), else around the values of the race (4 wide, halves), else 8–12.
        /// </summary>
        public static void Scale(SwimDakZones zones, IEnumerable<double> values, out double min, out double max)
        {
            if (zones != null && zones.HasZones)
            {
                double span = Math.Max(0.6, zones.Avg.Value - zones.Elite.Value);
                min = zones.Min.HasValue && zones.Min.Value < zones.Elite.Value ? zones.Min.Value : Math.Max(0, Math.Floor((zones.Elite.Value - 0.6 * span) * 2 + 1e-9) / 2);
                max = zones.Max.HasValue && zones.Max.Value > zones.Avg.Value ? zones.Max.Value : Math.Ceiling((zones.Avg.Value + 0.6 * span) * 2 - 1e-9) / 2;
                if (max - min < 2)
                {
                    min = Math.Floor(((min + max) / 2 - 1) * 2) / 2;
                    max = min + 2;
                }

                return;
            }

            List<double> list = values == null ? new List<double>() : values.Where(v => v > 0 && v < 100).ToList();
            if (list.Count == 0)
            {
                min = 8;
                max = 12;
                return;
            }

            double mid = list.Average();
            min = Math.Max(0, Math.Floor((mid - 2) * 2) / 2);
            max = min + 4;
        }
    }
}
