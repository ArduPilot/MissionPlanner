using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.OpsGCS.Core
{
    /// <summary>
    /// The shared zone picture (no-fly and threat zones), kept in one JSON file so it survives restarts and
    /// is the same for every mission and vehicle. Fence zones are not stored here: they belong to a mission.
    /// The page owns the format; this side keeps it as page JSON and maps it to <see cref="Zone"/> for checks.
    /// </summary>
    public class ZoneStore
    {
        public readonly string File;
        private readonly object _lock = new object();
        private JArray _zones = new JArray();
        public int Revision { get; private set; }

        public ZoneStore(string file)
        {
            File = file;
        }

        public void Load()
        {
            lock (_lock)
            {
                try
                {
                    if (System.IO.File.Exists(File))
                    {
                        var o = JObject.Parse(System.IO.File.ReadAllText(File));
                        _zones = Clean(o["zones"] as JArray);
                    }
                }
                catch (Exception)
                {
                    // keep a damaged file for inspection and start empty rather than fail start-up
                    try
                    {
                        System.IO.File.Copy(File, File + ".bad", true);
                    }
                    catch (Exception)
                    {
                    }

                    _zones = new JArray();
                }

                Revision++;
            }
        }

        public JArray Json()
        {
            lock (_lock)
                return (JArray)_zones.DeepClone();
        }

        public List<Zone> Zones()
        {
            lock (_lock)
                return _zones.OfType<JObject>().Select(FromJson).Where(z => z != null).ToList();
        }

        /// <summary>Replaces the whole picture. Only no-fly and threat zones are kept.</summary>
        public void Save(JArray zones)
        {
            lock (_lock)
            {
                _zones = Clean(zones);
                Revision++;
                Directory.CreateDirectory(Path.GetDirectoryName(File));
                var tmp = File + ".tmp";
                System.IO.File.WriteAllText(tmp, new JObject { ["version"] = 1, ["zones"] = _zones }.ToString(Formatting.Indented));
                if (System.IO.File.Exists(File))
                    System.IO.File.Replace(tmp, File, null);
                else
                    System.IO.File.Move(tmp, File);
            }
        }

        private static JArray Clean(JArray zones)
        {
            var r = new JArray();
            if (zones == null)
                return r;
            foreach (var z in zones.OfType<JObject>())
            {
                if (ZoneKind.IsShared((string)z["kind"]) && FromJson(z) != null)
                    r.Add(z.DeepClone());
            }

            return r;
        }

        /// <summary>Page zone JSON to a zone, or null when it is not usable.</summary>
        public static Zone FromJson(JObject o)
        {
            if (o == null)
                return null;
            var z = new Zone
            {
                Id = (string)o["id"] ?? Guid.NewGuid().ToString("N"),
                Kind = (string)o["kind"],
                Shape = (string)o["shape"] ?? "circle",
                Name = (string)o["name"] ?? "",
                Lat = Num(o, "lat") ?? 0,
                Lon = Num(o, "lon") ?? 0,
                Radius = Num(o, "radius") ?? 0,
                Floor = Num(o, "floor"),
                Ceiling = Num(o, "ceiling"),
                Enforce = o.Value<bool?>("enforce") ?? false,
                Preset = (string)o["preset"],
                SiteHeight = Num(o, "siteH") ?? 2,
                EffCeiling = Num(o, "effCeil") ?? 0,
                EffFloor = Num(o, "effFloor") ?? 0,
                NeedsLos = o.Value<bool?>("los") ?? true,
                Notes = (string)o["notes"]
            };
            var pts = o["points"] as JArray;
            if (pts != null)
            {
                foreach (var p in pts.OfType<JArray>())
                {
                    if (p.Count >= 2)
                        z.Points.Add(new[] { p[0].Value<double>(), p[1].Value<double>() });
                }
            }

            if (z.IsCircle)
                return z.Radius > 0 && Math.Abs(z.Lat) <= 90 && Math.Abs(z.Lon) <= 180 ? z : null;
            return z.Points.Count >= 3 ? z : null;
        }

        private static double? Num(JObject o, string k)
        {
            var t = o[k];
            if (t == null || t.Type == JTokenType.Null)
                return null;
            if (t.Type == JTokenType.String)
            {
                double d;
                return double.TryParse((string)t, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : (double?)null;
            }

            return t.Value<double>();
        }
    }
}
