using System.IO;
using System.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SharpKml.Base;
using SharpKml.Dom;
using SharpKml.Engine;

namespace MissionPlannerTests.Utilities
{
    [TestClass]
    public class KmlFileTests
    {
        [TestMethod]
        public void SaveWritesUtf8WithoutBomAndPreservesPlacemarkName()
        {
            const string name = "Z\u00FCrich \u2013 \u00DCn\u00EFc\u00F6d\u00E9 \U0001F681";
            var kml = new Kml { Feature = new Placemark { Name = name } };
            var output = new MemoryStream();
            using (output)
            {
                KmlFile.Create(kml, false).Save(output);
            }
            byte[] bytes = output.ToArray();
            Assert.IsTrue(bytes.Length > 0);
            Assert.AreEqual((byte)'<', bytes[0], "Expected XML without a byte order mark.");

            var xml = new XmlDocument();
            using (var input = new MemoryStream(bytes))
            {
                xml.Load(input);
            }
            var declaration = xml.FirstChild as XmlDeclaration;
            Assert.IsNotNull(declaration);
            Assert.AreEqual("utf-8", declaration.Encoding);
            var nodes = xml.GetElementsByTagName("name", "http://www.opengis.net/kml/2.2");
            Assert.AreEqual(1, nodes.Count);
            Assert.AreEqual(name, nodes[0].InnerText);
        }

        [TestMethod]
        public void SerializeDeclaresUtf8AndSerializeRawStartsWithKml()
        {
            var serializer = new Serializer();
            var kml = new Kml();
            serializer.Serialize(kml);
            StringAssert.StartsWith(serializer.Xml, "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            serializer.SerializeRaw(kml);
            StringAssert.StartsWith(serializer.Xml, "<kml");
        }
    }
}
