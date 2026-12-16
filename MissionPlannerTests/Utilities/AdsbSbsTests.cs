using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MissionPlanner.Utilities;

namespace MissionPlannerTests.Utilities
{
    [TestClass]
    public class AdsbSbsTests
    {
        // MemoryStream throws on ReadTimeout, which adsb.ReadMessage sets before reading
        private class TimeoutMemoryStream : MemoryStream
        {
            public TimeoutMemoryStream(byte[] buffer) : base(buffer) { }
            public override bool CanTimeout => true;
            public override int ReadTimeout { get; set; }
        }

        private static string Sbs(string type, string hex, string callsign, string altitude = "", string lat = "", string lon = "", string squawk = "")
        {
            // 22 fields: MSG,type,session,aircraft,hex,flight,4 x date/time,callsign,alt,gs,track,lat,lon,vrate,squawk,alert,emergency,spi,ground
            return "MSG," + type + ",1,1," + hex + ",1,2026/12/15,12:00:00.000,2026/12/15,12:00:00.000," +
                   callsign + "," + altitude + ",,," + lat + "," + lon + ",," + squawk + ",0,0,0,0\n";
        }

        private static List<string> Feed(string hex, params string[] lines)
        {
            var callsigns = new List<string>();
            System.EventHandler<adsb.PointLatLngAltHdg> handler = (sender, plla) =>
            {
                if (plla.Tag == hex)
                    callsigns.Add(plla.CallSign);
            };

            // skip the constructor, it starts the network reader thread
            var reader = (adsb)FormatterServices.GetUninitializedObject(typeof(adsb));

            var planes = (Hashtable)typeof(adsb)
                .GetField("Planes", BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null);
            var hadPrior = planes != null && planes.ContainsKey(hex);
            var priorPlane = hadPrior ? planes[hex] : null;
            planes?.Remove(hex);

            adsb.UpdatePlanePosition += handler;
            try
            {
                using (var stream = new TimeoutMemoryStream(Encoding.ASCII.GetBytes(string.Concat(lines))))
                {
                    reader.ReadMessage(stream);
                }
            }
            finally
            {
                adsb.UpdatePlanePosition -= handler;
                if (planes != null)
                {
                    if (hadPrior)
                        planes[hex] = priorPlane;
                    else
                        planes.Remove(hex);
                }
            }

            return callsigns;
        }

        [TestMethod]
        public void EmptyCallsignOnMsg5AndMsg6KeepsLastCallsign()
        {
            const string hex = "36230A";
            var callsigns = Feed(hex,
                Sbs("1", hex, "SAS2801"),
                Sbs("3", hex, "", "33000", "59.65000", "17.92000"),
                Sbs("5", hex, "", "33000"),
                Sbs("3", hex, "", "33000", "59.65100", "17.92100"),
                Sbs("6", hex, "", "", "", "", "1234"),
                Sbs("3", hex, "", "33000", "59.65200", "17.92200"),
                Sbs("5", hex, "        ", "33000"),
                Sbs("3", hex, "", "33000", "59.65300", "17.92300"));

            CollectionAssert.AreEqual(new[] { "SAS2801", "SAS2801", "SAS2801", "SAS2801" }, callsigns,
                "callsigns seen: [" + string.Join("|", callsigns) + "]");
        }

        [TestMethod]
        public void NewCallsignOnMsg1ReplacesOldCallsign()
        {
            const string hex = "36230B";
            var callsigns = Feed(hex,
                Sbs("1", hex, "SAS2801"),
                Sbs("3", hex, "", "33000", "59.65000", "17.92000"),
                Sbs("1", hex, "SAS2802"),
                Sbs("3", hex, "", "33000", "59.65100", "17.92100"));

            CollectionAssert.AreEqual(new[] { "SAS2801", "SAS2802" }, callsigns,
                "callsigns seen: [" + string.Join("|", callsigns) + "]");
        }

        [TestMethod]
        public void BlankMsg5BeforeMsg1EmitsEmptyStringNotNull()
        {
            const string hex = "36230C";
            var callsigns = Feed(hex,
                Sbs("5", hex, "", "33000"),
                Sbs("3", hex, "", "33000", "59.65000", "17.92000"),
                Sbs("1", hex, "SAS2801"),
                Sbs("3", hex, "", "33000", "59.65100", "17.92100"));

            CollectionAssert.AreEqual(new[] { "", "SAS2801" }, callsigns,
                "callsigns seen: [" + string.Join("|", callsigns) + "]");
        }
    }
}
