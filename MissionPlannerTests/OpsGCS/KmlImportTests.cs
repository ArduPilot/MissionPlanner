using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using MissionPlanner.OpsGCS.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MissionPlannerTests.OpsGCS
{
    [TestClass]
    public class KmlImportTests
    {
        private const string Ns = "xmlns=\"http://www.opengis.net/kml/2.2\" xmlns:gx=\"http://www.google.com/kml/ext/2.2\"";

        private static KmlResult Kml(string body, string ns = Ns)
        {
            return KmlImport.Read(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><kml " + ns + "><Document><name>Doc</name>" + body + "</Document></kml>"), "t.kml");
        }

        private static string Square(double lat, double lon, double d, string alt = "0", bool close = true)
        {
            var c = new[] { new[] { lon, lat }, new[] { lon + d, lat }, new[] { lon + d, lat + d }, new[] { lon, lat + d } };
            var s = string.Join(" ", c.Select(p => p[0].ToString(CultureInfo.InvariantCulture) + "," + p[1].ToString(CultureInfo.InvariantCulture) + "," + alt));
            if (close)
                s += " " + lon.ToString(CultureInfo.InvariantCulture) + "," + lat.ToString(CultureInfo.InvariantCulture) + "," + alt;
            return s;
        }

        private static string Poly(string name, string coords, string extra = "", string holes = "")
        {
            return "<Placemark><name>" + name + "</name>" + extra + "<Polygon><outerBoundaryIs><LinearRing><coordinates>" + coords +
                   "</coordinates></LinearRing></outerBoundaryIs>" + holes + "</Polygon></Placemark>";
        }

        [TestMethod]
        public void PolygonDropsClosingPointAndSwapsToLatLon()
        {
            var r = Kml(Poly("Box", Square(38.0, 23.0, 0.1)));
            Assert.AreEqual(1, r.Shapes.Count);
            var s = r.Shapes[0];
            Assert.AreEqual("polygon", s.Shape);
            Assert.AreEqual("Box", s.Name);
            Assert.AreEqual(4, s.Points.Count);
            Assert.AreEqual(38.0, s.Points[0][0], 1e-9);
            Assert.AreEqual(23.0, s.Points[0][1], 1e-9);
            Assert.IsFalse(s.SelfIntersecting);
            Assert.AreEqual("Doc", r.Title);
        }

        [TestMethod]
        public void OlderNamespaceAndNoNamespaceRead()
        {
            Assert.AreEqual(1, Kml(Poly("A", Square(38, 23, 0.1)), "xmlns=\"http://earth.google.com/kml/2.1\"").Shapes.Count);
            Assert.AreEqual(1, Kml(Poly("A", Square(38, 23, 0.1)), "").Shapes.Count);
        }

        [TestMethod]
        public void CoordinatesWithLineBreaksAndSpacesAfterCommas()
        {
            var c = KmlImport.Coords("\n  23.0, 38.0,0\n\t23.1,38.0  23.1,38.1,5 ");
            Assert.AreEqual(3, c.Count);
            Assert.AreEqual(38.0, c[0][1], 1e-9);
            Assert.AreEqual(5, c[2][2], 1e-9);
        }

        [TestMethod]
        public void MultiGeometryPartsAndFolderName()
        {
            var r = Kml("<Folder><name>Restricted</name><Placemark><name>Pair</name><MultiGeometry>" +
                        "<Polygon><outerBoundaryIs><LinearRing><coordinates>" + Square(38, 23, 0.05) + "</coordinates></LinearRing></outerBoundaryIs></Polygon>" +
                        "<Point><coordinates>23.5,38.5,0</coordinates></Point></MultiGeometry></Placemark></Folder>");
            Assert.AreEqual(2, r.Shapes.Count);
            Assert.AreEqual("Pair (1)", r.Shapes[0].Name);
            Assert.AreEqual("Pair (2)", r.Shapes[1].Name);
            Assert.AreEqual("point", r.Shapes[1].Shape);
            Assert.AreEqual(38.5, r.Shapes[1].Lat, 1e-9);
            Assert.AreEqual("Restricted", r.Shapes[0].Folder);
        }

        [TestMethod]
        public void OpenLinesSkippedClosedLinesBecomeAreas()
        {
            var r = Kml("<Placemark><name>Path</name><LineString><coordinates>23,38 23.1,38.1</coordinates></LineString></Placemark>" +
                        "<Placemark><name>Ring</name><LineString><coordinates>" + Square(38, 23, 0.1) + "</coordinates></LineString></Placemark>");
            Assert.AreEqual(1, r.Shapes.Count);
            Assert.AreEqual("Ring", r.Shapes[0].Name);
            Assert.AreEqual("polygon", r.Shapes[0].Shape);
            Assert.IsTrue(r.Skipped.Single().Contains("open line"));
        }

        [TestMethod]
        public void RingOfManyCornersReadAsCircle()
        {
            var sb = new StringBuilder();
            for (var a = 0; a <= 360; a += 10)
            {
                double la, lo;
                ZoneGeo.Destination(38.0, 23.5, a, 1500, out la, out lo);
                sb.Append(lo.ToString("R", CultureInfo.InvariantCulture) + "," + la.ToString("R", CultureInfo.InvariantCulture) + ",0 ");
            }

            var s = Kml(Poly("Circle", sb.ToString())).Shapes.Single();
            Assert.AreEqual("circle", s.Shape);
            Assert.AreEqual(1500, s.Radius, 15);
            Assert.AreEqual(38.0, s.Lat, 1e-4);
            Assert.AreEqual(23.5, s.Lon, 1e-4);
        }

        [TestMethod]
        public void IrregularManyCornerPolygonStaysPolygon()
        {
            var sb = new StringBuilder();
            for (var a = 0; a < 360; a += 15)
            {
                double la, lo;
                ZoneGeo.Destination(38.0, 23.5, a, a % 30 == 0 ? 1500 : 1000, out la, out lo);
                sb.Append(lo.ToString("R", CultureInfo.InvariantCulture) + "," + la.ToString("R", CultureInfo.InvariantCulture) + " ");
            }

            Assert.AreEqual("polygon", Kml(Poly("Star", sb.ToString())).Shapes.Single().Shape);
        }

        [TestMethod]
        public void HolesKept()
        {
            var hole = "<innerBoundaryIs><LinearRing><coordinates>" + Square(38.02, 23.02, 0.02) + "</coordinates></LinearRing></innerBoundaryIs>";
            var s = Kml(Poly("Donut", Square(38, 23, 0.1), "", hole)).Shapes.Single();
            Assert.AreEqual(1, s.Holes.Count);
            Assert.AreEqual(4, s.Holes[0].Count);
            Assert.IsNotNull(s.ToJson()["holes"]);
        }

        [TestMethod]
        public void SelfIntersectionFlagged()
        {
            // bow tie
            var s = Kml(Poly("Bow", "23,38 23.1,38.1 23.1,38 23,38.1 23,38")).Shapes.Single();
            Assert.IsTrue(s.SelfIntersecting);
        }

        [TestMethod]
        public void BadCoordinatesSkipped()
        {
            var r = Kml(Poly("Bad", "23,38 200,38 23.1,38.1 23,38") + "<Placemark><name>Few</name><Polygon><outerBoundaryIs><LinearRing><coordinates>23,38 23.1,38 23,38</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>");
            Assert.AreEqual(0, r.Shapes.Count);
            Assert.AreEqual(2, r.Skipped.Count);
        }

        [TestMethod]
        public void ExtrudedAbsolutePolygonGivesCeiling()
        {
            var r = Kml("<Placemark><name>CTR</name><Polygon><extrude>1</extrude><altitudeMode>absolute</altitudeMode><outerBoundaryIs><LinearRing><coordinates>" +
                        Square(38, 23, 0.1, "760") + "</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>");
            Assert.AreEqual(760, r.Shapes[0].Ceiling.Value, 1e-6);
            Assert.IsNull(r.Shapes[0].Floor);

            var g = Kml("<Placemark><name>AGL</name><Polygon><extrude>1</extrude><altitudeMode>relativeToGround</altitudeMode><outerBoundaryIs><LinearRing><coordinates>" +
                        Square(38, 23, 0.1, "120") + "</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>");
            Assert.IsNull(g.Shapes[0].Ceiling);
            Assert.IsTrue(g.Shapes[0].Notes.Any(n => n.Contains("above ground")));
        }

        [TestMethod]
        public void ExtendedDataBand()
        {
            var ext = "<ExtendedData><Data name=\"Lower\"><value>SFC</value></Data><Data name=\"upper\"><value>FL95</value></Data></ExtendedData>";
            var s = Kml(Poly("R-12", Square(38, 23, 0.1), ext)).Shapes.Single();
            Assert.IsNull(s.Floor);
            Assert.AreEqual(9500 * 0.3048, s.Ceiling.Value, 1e-6);

            var ext2 = "<ExtendedData><SchemaData schemaUrl=\"#s\"><SimpleData name=\"floor_ft\">1000</SimpleData><SimpleData name=\"CEILING\">2500 ft AMSL</SimpleData></SchemaData></ExtendedData>";
            var s2 = Kml(Poly("D-1", Square(38, 23, 0.1), ext2)).Shapes.Single();
            Assert.AreEqual(304.8, s2.Floor.Value, 1e-6);
            Assert.AreEqual(762, s2.Ceiling.Value, 1e-6);
        }

        [TestMethod]
        public void LimitParsing()
        {
            bool g, u;
            string note;
            Assert.AreEqual(500, KmlImport.ParseLimit("500 m", null, out g, out u, out note).Value, 1e-9);
            Assert.IsNull(note);
            Assert.AreEqual(500, KmlImport.ParseLimit("500", null, out g, out u, out note).Value, 1e-9);
            Assert.IsNotNull(note); // unit not stated
            Assert.IsNull(KmlImport.ParseLimit("UNL", null, out g, out u, out note));
            Assert.IsTrue(u);
            Assert.IsNull(KmlImport.ParseLimit("GND", null, out g, out u, out note));
            Assert.IsTrue(g);
            Assert.IsNull(KmlImport.ParseLimit("400 ft AGL", null, out g, out u, out note));
            Assert.IsFalse(g);
            Assert.IsTrue(note.Contains("above ground"));
            Assert.IsNull(KmlImport.ParseLimit("whatever", null, out g, out u, out note));
            Assert.IsTrue(note.Contains("not understood"));
        }

        [TestMethod]
        public void KmzReadsDocKml()
        {
            var kml = "<?xml version=\"1.0\"?><kml " + Ns + "><Document>" + Poly("Zipped", Square(38, 23, 0.1)) + "</Document></kml>";
            byte[] data;
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    using (var w = new StreamWriter(zip.CreateEntry("files/other.kml").Open()))
                        w.Write("<kml/>");
                    using (var w = new StreamWriter(zip.CreateEntry("doc.kml").Open()))
                        w.Write(kml);
                }

                data = ms.ToArray();
            }

            var r = KmlImport.Read(data, "t.kmz");
            Assert.AreEqual("Zipped", r.Shapes.Single().Name);
            Assert.IsTrue(r.Warnings.Any(w => w.Contains("2 KML files")));
        }

        [TestMethod]
        public void NotKmlRejected()
        {
            Assert.ThrowsException<InvalidDataException>(() => KmlImport.Read(Encoding.UTF8.GetBytes("<gpx></gpx>"), "x.kml"));
            Assert.ThrowsException<InvalidDataException>(() => KmlImport.Read(Encoding.UTF8.GetBytes("not xml"), "x.kml"));
            Assert.ThrowsException<InvalidDataException>(() => KmlImport.Read(new byte[0], "x.kml"));
        }

        [TestMethod]
        public void ExternalEntitiesNotResolved()
        {
            var xml = "<?xml version=\"1.0\"?><!DOCTYPE kml [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><kml " + Ns +
                      "><Document><Placemark><name>&x;</name><Point><coordinates>23,38</coordinates></Point></Placemark></Document></kml>";
            try
            {
                var r = KmlImport.Read(Encoding.UTF8.GetBytes(xml), "x.kml");
                Assert.IsFalse(r.Shapes.Any(s => s.Name.Contains("[fonts]") || s.Name.Contains("for 16-bit")));
            }
            catch (InvalidDataException)
            {
                // refusing the file is also fine
            }
        }

        [TestMethod]
        public void JsonMatchesPageFormat()
        {
            var s = Kml(Poly("Box", Square(38, 23, 0.1))).Shapes.Single();
            var j = s.ToJson();
            Assert.AreEqual("polygon", (string)j["shape"]);
            Assert.AreEqual(4, ((Newtonsoft.Json.Linq.JArray)j["points"]).Count);
            Assert.AreEqual(38.0, (double)j["points"][0][0], 1e-9);
        }
    }
}
