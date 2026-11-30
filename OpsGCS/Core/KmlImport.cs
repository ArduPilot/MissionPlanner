using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.OpsGCS.Core
{
    /// <summary>One shape found in a KML file. The page decides which zone kind it becomes.</summary>
    public class KmlShape
    {
        public string Name;
        public string Folder;

        /// <summary>"polygon", "circle" or "point".</summary>
        public string Shape;

        /// <summary>Polygon corners as [lat, lon], without the repeated closing point.</summary>
        public List<double[]> Points = new List<double[]>();

        /// <summary>Inner rings (holes) of a polygon, as [lat, lon].</summary>
        public List<List<double[]>> Holes = new List<List<double[]>>();

        public double Lat, Lon, Radius;

        /// <summary>Altitude band, metres AMSL, when the file states one. Null floor: the ground; null ceiling: unlimited.</summary>
        public double? Floor, Ceiling;

        public bool SelfIntersecting;
        public List<string> Notes = new List<string>();

        public JObject ToJson()
        {
            var o = new JObject { ["name"] = Name, ["shape"] = Shape };
            if (!string.IsNullOrEmpty(Folder))
                o["folder"] = Folder;
            if (Shape == "polygon")
            {
                o["points"] = Pts(Points);
                if (Holes.Count > 0)
                    o["holes"] = new JArray(Holes.Select(Pts));
            }
            else
            {
                o["lat"] = Math.Round(Lat, 8);
                o["lon"] = Math.Round(Lon, 8);
                if (Shape == "circle")
                    o["radius"] = Math.Round(Radius, 1);
            }

            if (Floor.HasValue)
                o["floor"] = Math.Round(Floor.Value, 1);
            if (Ceiling.HasValue)
                o["ceiling"] = Math.Round(Ceiling.Value, 1);
            if (SelfIntersecting)
                o["selfX"] = true;
            if (Notes.Count > 0)
                o["notes"] = new JArray(Notes);
            return o;
        }

        private static JArray Pts(List<double[]> pts)
        {
            return new JArray(pts.Select(p => new JArray(Math.Round(p[0], 8), Math.Round(p[1], 8))));
        }
    }

    public class KmlResult
    {
        public string Title;
        public List<KmlShape> Shapes = new List<KmlShape>();

        /// <summary>What was in the file but cannot be a zone (open lines, tracks, models), one line each.</summary>
        public List<string> Skipped = new List<string>();

        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Reads polygons, circles and points from KML or KMZ for the zone picture. Namespace-agnostic (KML 2.0 to 2.2,
    /// gx extensions), no DTDs or external entities. Altitude bands come from an extruded absolute-height polygon
    /// or from ExtendedData fields (floor/lower, ceiling/upper; m, ft or FL; SFC/GND, UNL).
    /// </summary>
    public static class KmlImport
    {
        public const int MaxBytes = 20 * 1024 * 1024;
        public const int MaxKmlBytes = 50 * 1024 * 1024;
        public const int MaxShapes = 500;
        public const int MaxCorners = 5000;
        private const double EarthR = 6371000.0;

        public static KmlResult Read(byte[] data, string fileName)
        {
            if (data == null || data.Length == 0)
                throw new InvalidDataException("the file is empty");
            if (data.Length > MaxBytes)
                throw new InvalidDataException("the file is larger than " + MaxBytes / (1024 * 1024) + " MB");
            var isZip = data.Length > 4 && data[0] == 'P' && data[1] == 'K' && data[2] == 3 && data[3] == 4;
            return isZip ? ReadKmz(data) : ReadKml(data);
        }

        private static KmlResult ReadKmz(byte[] data)
        {
            using (var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read))
            {
                var kmls = zip.Entries.Where(e => e.FullName.EndsWith(".kml", StringComparison.OrdinalIgnoreCase)).ToList();
                // KMZ convention: the main document is the first .kml at the root, normally doc.kml
                var entry = kmls.FirstOrDefault(e => e.FullName.Equals("doc.kml", StringComparison.OrdinalIgnoreCase)) ??
                            kmls.FirstOrDefault(e => !e.FullName.Contains("/")) ?? kmls.FirstOrDefault();
                if (entry == null)
                    throw new InvalidDataException("the KMZ holds no .kml document");
                using (var s = entry.Open())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[81920];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        if (ms.Length > MaxKmlBytes)
                            throw new InvalidDataException("the KML inside the KMZ is larger than " + MaxKmlBytes / (1024 * 1024) + " MB");
                    }

                    var r = ReadKml(ms.ToArray());
                    if (kmls.Count > 1)
                        r.Warnings.Add("The KMZ holds " + kmls.Count + " KML files; only " + entry.FullName + " was read.");
                    return r;
                }
            }
        }

        public static KmlResult ReadKml(byte[] data)
        {
            XDocument doc;
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true,
                MaxCharactersInDocument = MaxKmlBytes * 2L
            };
            try
            {
                using (var r = XmlReader.Create(new MemoryStream(data), settings))
                    doc = XDocument.Load(r);
            }
            catch (XmlException ex)
            {
                throw new InvalidDataException("not readable KML (" + ex.Message + ")");
            }

            if (doc.Root == null || doc.Root.Name.LocalName != "kml")
                throw new InvalidDataException("not a KML document");

            var res = new KmlResult();
            var docEl = doc.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "Document" || e.Name.LocalName == "Folder");
            res.Title = Child(docEl, "name");
            var skipped = new Dictionary<string, int>();
            var count = 0;
            foreach (var pm in doc.Root.Descendants().Where(e => e.Name.LocalName == "Placemark"))
            {
                var name = (Child(pm, "name") ?? "").Trim();
                if (name == "")
                    name = "Placemark " + (++count);
                else
                    count++;
                var folder = pm.Ancestors().Where(a => a.Name.LocalName == "Folder").Select(a => Child(a, "name"))
                    .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
                var band = BandFromData(pm);
                var geoms = Geometries(pm).ToList();
                if (geoms.Count == 0)
                {
                    Bump(skipped, "placemark without a shape");
                    continue;
                }

                var part = 0;
                foreach (var g in geoms)
                {
                    var shape = Shape(g, skipped);
                    if (shape == null)
                        continue;
                    part++;
                    shape.Name = geoms.Count > 1 ? name + " (" + part + ")" : name;
                    shape.Folder = folder;
                    if (band.Floor.HasValue || band.FloorGround)
                        shape.Floor = band.Floor;
                    if (band.Ceiling.HasValue)
                        shape.Ceiling = band.Ceiling;
                    shape.Notes.AddRange(band.Notes);
                    if (res.Shapes.Count >= MaxShapes)
                    {
                        res.Warnings.Add("Only the first " + MaxShapes + " shapes were read.");
                        goto done;
                    }

                    res.Shapes.Add(shape);
                }
            }

            done:
            res.Skipped.AddRange(skipped.Select(kv => kv.Value + " " + kv.Key + (kv.Value > 1 && !kv.Key.EndsWith(")") ? "s" : "")));
            if (res.Shapes.Count == 0 && res.Skipped.Count == 0)
                res.Warnings.Add("No placemarks found.");
            return res;
        }

        private static void Bump(Dictionary<string, int> d, string k)
        {
            int n;
            d.TryGetValue(k, out n);
            d[k] = n + 1;
        }

        private static string Child(XElement e, string local)
        {
            if (e == null)
                return null;
            var c = e.Elements().FirstOrDefault(x => x.Name.LocalName == local);
            return c != null ? c.Value : null;
        }

        /// <summary>The placemark's geometries, with MultiGeometry flattened.</summary>
        private static IEnumerable<XElement> Geometries(XElement pm)
        {
            foreach (var e in pm.Elements())
            {
                foreach (var g in Flatten(e))
                    yield return g;
            }
        }

        private static IEnumerable<XElement> Flatten(XElement e)
        {
            switch (e.Name.LocalName)
            {
                case "MultiGeometry":
                case "MultiTrack":
                    foreach (var c in e.Elements())
                    foreach (var g in Flatten(c))
                        yield return g;
                    break;
                case "Polygon":
                case "LineString":
                case "LinearRing":
                case "Point":
                case "Track":
                case "Model":
                    yield return e;
                    break;
            }
        }

        private static KmlShape Shape(XElement g, Dictionary<string, int> skipped)
        {
            switch (g.Name.LocalName)
            {
                case "Point":
                {
                    var c = Coords(Child(g, "coordinates"));
                    if (c.Count == 0 || !Valid(c[0]))
                    {
                        Bump(skipped, "point with bad coordinates");
                        return null;
                    }

                    return new KmlShape { Shape = "point", Lat = c[0][1], Lon = c[0][0] };
                }
                case "Polygon":
                {
                    var outer = g.Elements().FirstOrDefault(x => x.Name.LocalName == "outerBoundaryIs");
                    var ring = outer != null ? outer.Descendants().FirstOrDefault(x => x.Name.LocalName == "coordinates") : null;
                    var raw = Coords(ring != null ? ring.Value : null);
                    var s = Ring(raw, skipped);
                    if (s == null)
                        return null;
                    foreach (var inner in g.Elements().Where(x => x.Name.LocalName == "innerBoundaryIs"))
                    {
                        var ic = inner.Descendants().FirstOrDefault(x => x.Name.LocalName == "coordinates");
                        var hole = Clean(Coords(ic != null ? ic.Value : null));
                        if (hole.Count >= 3)
                            s.Holes.Add(hole);
                    }

                    ExtrudedCeiling(g, raw, s);
                    return Circleish(s);
                }
                case "LinearRing":
                {
                    var s = Ring(Coords(Child(g, "coordinates")), skipped);
                    return s != null ? Circleish(s) : null;
                }
                case "LineString":
                {
                    var c = Coords(Child(g, "coordinates"));
                    // a closed line is an area drawn as a path (common from GIS exports)
                    if (c.Count >= 4 && Same(c[0], c[c.Count - 1]))
                    {
                        var s = Ring(c, skipped);
                        return s != null ? Circleish(s) : null;
                    }

                    Bump(skipped, "open line (path)");
                    return null;
                }
                case "Track":
                    Bump(skipped, "track");
                    return null;
                default:
                    Bump(skipped, "3-D model");
                    return null;
            }
        }

        private static KmlShape Ring(List<double[]> raw, Dictionary<string, int> skipped)
        {
            if (raw.Any(p => !Valid(p)))
            {
                Bump(skipped, "polygon with bad coordinates");
                return null;
            }

            var pts = Clean(raw);
            if (pts.Count < 3)
            {
                Bump(skipped, "polygon with fewer than 3 corners");
                return null;
            }

            if (pts.Count > MaxCorners)
            {
                Bump(skipped, "polygon with more than " + MaxCorners + " corners");
                return null;
            }

            var s = new KmlShape { Shape = "polygon", Points = pts };
            s.SelfIntersecting = pts.Count <= 2000 && SelfIntersects(pts);
            return s;
        }

        /// <summary>KML lon,lat[,alt] tuples. Tolerates line breaks and stray spaces after commas.</summary>
        public static List<double[]> Coords(string text)
        {
            var r = new List<double[]>();
            if (string.IsNullOrWhiteSpace(text))
                return r;
            text = Regex.Replace(text.Trim(), @"\s*,\s*", ",");
            foreach (var tok in Regex.Split(text, @"\s+"))
            {
                var p = tok.Split(',');
                if (p.Length < 2)
                    continue;
                double lon, lat, alt = double.NaN;
                if (!double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out lon) ||
                    !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lat))
                {
                    r.Add(new[] { double.NaN, double.NaN, double.NaN });
                    continue;
                }

                if (p.Length > 2)
                    double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out alt);
                r.Add(new[] { lon, lat, alt });
            }

            return r;
        }

        private static bool Valid(double[] p)
        {
            return !double.IsNaN(p[0]) && !double.IsNaN(p[1]) && Math.Abs(p[1]) <= 90 && Math.Abs(p[0]) <= 180;
        }

        private static bool Same(double[] a, double[] b)
        {
            return Math.Abs(a[0] - b[0]) < 1e-9 && Math.Abs(a[1] - b[1]) < 1e-9;
        }

        /// <summary>KML lon,lat,alt to [lat, lon]; drops repeated corners and the closing point.</summary>
        private static List<double[]> Clean(List<double[]> c)
        {
            var r = new List<double[]>();
            foreach (var p in c.Where(Valid))
            {
                if (r.Count == 0 || !Same(new[] { r[r.Count - 1][1], r[r.Count - 1][0] }, p))
                    r.Add(new[] { p[1], p[0] });
            }

            if (r.Count > 1 && Math.Abs(r[0][0] - r[r.Count - 1][0]) < 1e-9 && Math.Abs(r[0][1] - r[r.Count - 1][1]) < 1e-9)
                r.RemoveAt(r.Count - 1);
            return r;
        }

        /// <summary>A polygon drawn with all corners at one altitude, extruded, absolute: that altitude is its ceiling (AMSL).</summary>
        private static void ExtrudedCeiling(XElement poly, List<double[]> raw, KmlShape s)
        {
            var extrude = (Child(poly, "extrude") ?? "").Trim();
            if (extrude != "1" && !extrude.Equals("true", StringComparison.OrdinalIgnoreCase))
                return;
            var mode = (Child(poly, "altitudeMode") ?? "clampToGround").Trim();
            var alts = raw.Select(p => p[2]).Where(a => !double.IsNaN(a)).ToList();
            if (alts.Count == 0 || alts.Max() - alts.Min() > 1 || alts.Max() <= 0)
                return;
            if (mode == "absolute")
            {
                s.Ceiling = alts.Max();
                s.Notes.Add("ceiling from the extruded KML height");
            }
            else if (mode == "relativeToGround")
            {
                s.Notes.Add("extruded " + Math.Round(alts.Max()) + " m above ground in the file; set the band in m AMSL");
            }
        }

        // ------------------------------------------------------------------ circles

        /// <summary>
        /// Circle tools in Google Earth and GIS export a ring of many corners. Read such a ring as a circle: the
        /// vehicle fence stores a circle as one item, and threats are circles.
        /// </summary>
        public static KmlShape Circleish(KmlShape s)
        {
            var pts = s.Points;
            if (pts.Count < 12 || s.Holes.Count > 0)
                return s;
            double clat = pts.Average(p => p[0]), clon = pts.Average(p => p[1]);
            var k = Math.Cos(clat * Math.PI / 180);
            var radii = new List<double>();
            var angles = new List<double>();
            foreach (var p in pts)
            {
                var y = (p[0] - clat) * Math.PI / 180 * EarthR;
                var x = (p[1] - clon) * Math.PI / 180 * EarthR * k;
                radii.Add(Math.Sqrt(x * x + y * y));
                angles.Add(Math.Atan2(y, x) * 180 / Math.PI);
            }

            var mean = radii.Average();
            if (mean < 5 || radii.Any(r => Math.Abs(r - mean) / mean > 0.02))
                return s;
            angles.Sort();
            var gap = 360 - angles[angles.Count - 1] + angles[0];
            for (var i = 1; i < angles.Count; i++)
                gap = Math.Max(gap, angles[i] - angles[i - 1]);
            if (gap > 45)
                return s;
            s.Shape = "circle";
            s.Lat = clat;
            s.Lon = clon;
            s.Radius = Math.Round(mean, 1);
            s.Notes.Add("read as a circle (" + pts.Count + " corners in the file)");
            s.Points = new List<double[]>();
            s.SelfIntersecting = false;
            return s;
        }

        // ------------------------------------------------------------------ self-intersection

        public static bool SelfIntersects(List<double[]> pts)
        {
            var n = pts.Count;
            if (n < 4)
                return false;
            var k = Math.Cos(pts[0][0] * Math.PI / 180);
            var q = pts.Select(p => new[] { p[1] * k, p[0] }).ToList();
            for (var i = 0; i < n; i++)
            {
                var a = q[i];
                var b = q[(i + 1) % n];
                for (var j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1)
                        continue; // shares a corner with the first edge
                    if (Cross(a, b, q[j], q[(j + 1) % n]))
                        return true;
                }
            }

            return false;
        }

        private static bool Cross(double[] a, double[] b, double[] c, double[] d)
        {
            Func<double[], double[], double[], double> o = (p, r, s) => (r[0] - p[0]) * (s[1] - p[1]) - (r[1] - p[1]) * (s[0] - p[0]);
            double d1 = o(c, d, a), d2 = o(c, d, b), d3 = o(a, b, c), d4 = o(a, b, d);
            return (d1 > 0) != (d2 > 0) && (d3 > 0) != (d4 > 0) && d1 != 0 && d2 != 0 && d3 != 0 && d4 != 0;
        }

        // ------------------------------------------------------------------ altitude bands from ExtendedData

        private class Band
        {
            public double? Floor, Ceiling;
            public bool FloorGround;
            public readonly List<string> Notes = new List<string>();
        }

        private static readonly string[] FloorKeys = { "floor", "lower", "lowerlimit", "lowerlim", "bottom", "minalt", "altmin", "minaltitude", "lowalt" };
        private static readonly string[] CeilKeys = { "ceiling", "upper", "upperlimit", "upperlim", "top", "maxalt", "altmax", "maxaltitude", "highalt" };

        private static Band BandFromData(XElement pm)
        {
            var b = new Band();
            var ext = pm.Elements().FirstOrDefault(e => e.Name.LocalName == "ExtendedData");
            if (ext == null)
                return b;
            var fields = new List<KeyValuePair<string, string>>();
            foreach (var d in ext.Descendants())
            {
                var key = (string)d.Attribute("name");
                if (key == null)
                    continue;
                if (d.Name.LocalName == "Data")
                    fields.Add(new KeyValuePair<string, string>(key, Child(d, "value") ?? ""));
                else if (d.Name.LocalName == "SimpleData")
                    fields.Add(new KeyValuePair<string, string>(key, d.Value));
            }

            foreach (var f in fields)
            {
                var raw = f.Key.ToLowerInvariant();
                var unit = raw.EndsWith("_ft") || raw.EndsWith("ft") ? "ft" : raw.EndsWith("_m") ? "m" : null;
                var key = Regex.Replace(raw, @"(_ft|_m|ft)$", "").Replace("_", "").Replace(" ", "").Replace("-", "");
                var isFloor = FloorKeys.Contains(key);
                var isCeil = CeilKeys.Contains(key);
                if (!isFloor && !isCeil)
                    continue;
                string note;
                bool ground, unlimited;
                var v = ParseLimit(f.Value, unit, out ground, out unlimited, out note);
                if (note != null)
                    b.Notes.Add((isFloor ? "floor" : "ceiling") + " \"" + f.Value.Trim() + "\": " + note);
                if (isFloor)
                {
                    if (ground)
                        b.FloorGround = true;
                    else if (v.HasValue)
                        b.Floor = v;
                }
                else if (v.HasValue && !unlimited)
                {
                    b.Ceiling = v;
                }
            }

            return b;
        }

        /// <summary>
        /// An airspace limit to metres AMSL. "SFC"/"GND" is the ground, "UNL" no limit, "FL95" a flight level
        /// (standard pressure, read as 9500 ft), numbers in m or ft. Heights above ground cannot be held as AMSL:
        /// they are reported and left out.
        /// </summary>
        public static double? ParseLimit(string text, string unitHint, out bool ground, out bool unlimited, out string note)
        {
            ground = unlimited = false;
            note = null;
            var t = (text ?? "").Trim().ToUpperInvariant();
            if (t == "")
                return null;
            if (t == "SFC" || t == "GND" || t == "GROUND" || t == "SURFACE")
            {
                ground = true;
                return null;
            }

            if (t == "UNL" || t == "UNLIMITED" || t == "UNLTD")
            {
                unlimited = true;
                return null;
            }

            var fl = Regex.Match(t, @"^FL\s*(\d{1,3})$");
            if (fl.Success)
            {
                note = "flight level read as pressure altitude, " + int.Parse(fl.Groups[1].Value) * 100 + " ft";
                return int.Parse(fl.Groups[1].Value) * 100 * 0.3048;
            }

            var m = Regex.Match(t, @"^(-?\d+(?:[.,]\d+)?)\s*(M|METERS?|METRES?|FT|FEET|')?\s*(AMSL|MSL|ALT|AGL|SFC|GND)?$");
            if (!m.Success)
            {
                note = "not understood, left out";
                return null;
            }

            var ref_ = m.Groups[3].Value;
            if (ref_ == "AGL" || ref_ == "SFC" || ref_ == "GND")
            {
                if (double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) == 0)
                {
                    ground = true;
                    return null;
                }

                note = "height above ground, not AMSL; left out";
                return null;
            }

            var val = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            var u = m.Groups[2].Value;
            var ft = u == "FT" || u == "FEET" || u == "'" || (u == "" && unitHint == "ft");
            if (u == "" && unitHint == null)
                note = "no unit given, read as metres";
            return ft ? val * 0.3048 : val;
        }

        public static JObject ToJson(KmlResult r, string file)
        {
            return new JObject
            {
                ["file"] = file,
                ["title"] = r.Title,
                ["items"] = new JArray(r.Shapes.Select(s => s.ToJson())),
                ["skipped"] = new JArray(r.Skipped),
                ["warnings"] = new JArray(r.Warnings)
            };
        }
    }
}
