using System;
using System.Collections.Generic;
using System.Globalization;
using MissionPlanner.OpsGCS.Core;
using MissionPlanner.Utilities;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.OpsGCS.WebUI
{
    /// <summary>
    /// Fence zones to and from ArduPilot mission-protocol fence items (MAV_MISSION_TYPE_FENCE):
    /// polygon vertices carry the vertex count in param 1, circles carry the radius in param 1.
    /// </summary>
    public static class FenceCodec
    {
        public const ushort ReturnPoint = 5000;
        public const ushort PolyIn = 5001;
        public const ushort PolyOut = 5002;
        public const ushort CircleIn = 5003;
        public const ushort CircleOut = 5004;

        /// <summary>Zones from the page (kinds fence-in, fence-out, fence-return; no-fly zones the page sends as fence-out).</summary>
        public static List<Locationwp> Build(JArray zones)
        {
            var list = new List<Locationwp>();
            if (zones == null)
                return list;
            var returns = 0;
            foreach (var zt in zones)
            {
                var z = zt as JObject;
                if (z == null)
                    continue;
                var kind = (string)z["kind"];
                var name = (string)z["name"] ?? kind;
                if (kind == ZoneKind.FenceReturn)
                {
                    if (++returns > 1)
                        throw new ArgumentException("only one fence return point is allowed");
                    list.Add(Item(ReturnPoint, 0, Num(z, "lat"), Num(z, "lon"), name));
                    continue;
                }

                if (kind != ZoneKind.FenceIn && kind != ZoneKind.FenceOut)
                    throw new ArgumentException("not a fence zone: " + name);
                var inside = kind == ZoneKind.FenceIn;
                if ((string)z["shape"] == "circle")
                {
                    var r = Num(z, "radius");
                    if (!(r > 0))
                        throw new ArgumentException(name + ": circle radius must be above 0 m");
                    list.Add(Item(inside ? CircleIn : CircleOut, r, Num(z, "lat"), Num(z, "lon"), name));
                    continue;
                }

                var pts = z["points"] as JArray;
                if (pts == null || pts.Count < 3)
                    throw new ArgumentException(name + ": a polygon needs at least 3 points");
                foreach (var p in pts)
                {
                    var a = (JArray)p;
                    list.Add(Item(inside ? PolyIn : PolyOut, pts.Count, a[0].Value<double>(), a[1].Value<double>(), name));
                }
            }

            return list;
        }

        /// <summary>Fence items read from a vehicle, back to page zones.</summary>
        public static JArray ToZones(IList<Locationwp> list)
        {
            var zones = new JArray();
            var i = 0;
            var n = 0;
            while (i < list.Count)
            {
                var it = list[i];
                n++;
                switch (it.id)
                {
                    case ReturnPoint:
                        zones.Add(new JObject
                        {
                            ["kind"] = ZoneKind.FenceReturn, ["shape"] = "point", ["name"] = "Fence return",
                            ["lat"] = it.lat, ["lon"] = it.lng
                        });
                        i++;
                        break;
                    case CircleIn:
                    case CircleOut:
                        zones.Add(new JObject
                        {
                            ["kind"] = it.id == CircleIn ? ZoneKind.FenceIn : ZoneKind.FenceOut, ["shape"] = "circle",
                            ["name"] = (it.id == CircleIn ? "Keep-in " : "Keep-out ") + n,
                            ["lat"] = it.lat, ["lon"] = it.lng, ["radius"] = Math.Round(it.p1, 1)
                        });
                        i++;
                        break;
                    case PolyIn:
                    case PolyOut:
                        var count = Math.Max(1, (int)Math.Round(it.p1));
                        var pts = new JArray();
                        for (var k = 0; k < count && i < list.Count && list[i].id == it.id; k++, i++)
                            pts.Add(new JArray(Math.Round(list[i].lat, 7), Math.Round(list[i].lng, 7)));
                        zones.Add(new JObject
                        {
                            ["kind"] = it.id == PolyIn ? ZoneKind.FenceIn : ZoneKind.FenceOut, ["shape"] = "polygon",
                            ["name"] = (it.id == PolyIn ? "Keep-in " : "Keep-out ") + n, ["points"] = pts
                        });
                        break;
                    default:
                        i++; // unknown item type: skip it rather than mangle the rest
                        break;
                }
            }

            return zones;
        }

        private static Locationwp Item(ushort cmd, double p1, double lat, double lon, string name)
        {
            if (double.IsNaN(lat) || double.IsNaN(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
                throw new ArgumentException(name + ": bad position");
            return new Locationwp { id = cmd, frame = 0, p1 = (float)p1, lat = lat, lng = lon, alt = 0 };
        }

        private static double Num(JObject o, string k)
        {
            var t = o[k];
            if (t == null || t.Type == JTokenType.Null)
                return double.NaN;
            return t.Type == JTokenType.String
                ? double.Parse((string)t, CultureInfo.InvariantCulture)
                : t.Value<double>();
        }
    }
}
