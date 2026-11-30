using System;
using System.IO;
using System.Linq;
using MissionPlanner.OpsGCS.Core;
using MissionPlanner.OpsGCS.WebUI;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace MissionPlannerTests.OpsGCS
{
    [TestClass]
    public class ZonesTests
    {
        // flat ground at 100 m; optional north-south ridge at longitude 23.55
        private static Func<double, double, double?> Ground(double ridge)
        {
            return (la, lo) => Math.Abs(lo - 23.55) < 0.002 ? 100 + ridge : 100.0;
        }

        private static Zone Square()
        {
            return new Zone
            {
                Kind = ZoneKind.NoFly, Shape = "polygon", Name = "Box",
                Points = { new[] { 38.0, 23.0 }, new[] { 38.0, 23.1 }, new[] { 38.1, 23.1 }, new[] { 38.1, 23.0 } }
            };
        }

        private static Zone Threat(double radius = 8000)
        {
            return new Zone { Id = "t1", Kind = ZoneKind.Threat, Shape = "circle", Name = "T1", Lat = 38.0, Lon = 23.50, Radius = radius, SiteHeight = 2 };
        }

        [TestMethod]
        public void PolygonAndCircleContainment()
        {
            var sq = Square();
            Assert.IsTrue(ZoneGeo.Contains(sq, 38.05, 23.05));
            Assert.IsFalse(ZoneGeo.Contains(sq, 38.05, 23.15));
            Assert.IsFalse(ZoneGeo.Contains(sq, 38.15, 23.05));
            var c = new Zone { Shape = "circle", Lat = 38.0, Lon = 23.0, Radius = 1000 };
            Assert.IsTrue(ZoneGeo.Contains(c, 38.005, 23.0));   // ~555 m
            Assert.IsFalse(ZoneGeo.Contains(c, 38.01, 23.0));   // ~1110 m
        }

        [TestMethod]
        public void NoFlyBandLimitsContainment()
        {
            var z = Square();
            z.Floor = 500;
            z.Ceiling = 1500;
            Assert.IsFalse(ZoneGeo.InsideNoFly(z, 38.05, 23.05, 300));
            Assert.IsTrue(ZoneGeo.InsideNoFly(z, 38.05, 23.05, 800));
            Assert.IsFalse(ZoneGeo.InsideNoFly(z, 38.05, 23.05, 2000));
        }

        [TestMethod]
        public void ThreatNeedsRangeBandAndLineOfSight()
        {
            var t = Threat();
            // 8.8 km east, beyond the 8 km range
            Assert.IsFalse(ZoneGeo.Exposure(t, 100, 38.0, 23.60, 400, Ground(0)).Exposed);
            // 4.4 km east over flat ground: exposed
            var e = ZoneGeo.Exposure(t, 100, 38.0, 23.55 + 0.003, 400, Ground(0));
            Assert.IsTrue(e.Exposed);
            // a 600 m ridge just before the aircraft masks it
            Assert.IsFalse(ZoneGeo.Exposure(t, 100, 38.0, 23.56, 400, Ground(600)).Exposed);
            // without the line-of-sight rule the ridge does not matter
            t.NeedsLos = false;
            Assert.IsTrue(ZoneGeo.Exposure(t, 100, 38.0, 23.56, 400, Ground(600)).Exposed);
            // above the engagement ceiling
            t.EffCeiling = 200;
            Assert.IsFalse(ZoneGeo.Exposure(t, 100, 38.0, 23.56, 400, Ground(0)).Exposed);
        }

        [TestMethod]
        public void CoverageIsFullOverFlatGroundAndShadowedBehindARidge()
        {
            var t = Threat();
            var flat = ZoneGeo.Coverage(t, 120, Ground(0), 72, 100);
            Assert.AreEqual(72, flat.Rays.Count);
            Assert.IsTrue(ZoneGeo.CoveredFraction(flat, t.Radius) > 0.97);

            // a 300 m ridge 4.4 km east: on the eastward ray the aircraft at 120 m is hidden behind it
            var ridge = ZoneGeo.Coverage(t, 120, Ground(300), 72, 100);
            var east = ridge.Rays.First(r => Math.Abs(r.Az - 90) < 0.01);
            Assert.IsTrue(east.Segs.Count >= 1);
            Assert.IsTrue(east.Segs[0][0] < 100);
            var lastEnd = east.Segs.Max(s => s[1]);
            // visible up to and on the ridge, nothing beyond it to the 8 km edge
            Assert.IsTrue(lastEnd > 4000 && lastEnd < 4800, "east ray ends at " + lastEnd);
            var west = ridge.Rays.First(r => Math.Abs(r.Az - 270) < 0.01);
            Assert.IsTrue(west.Segs.Max(s => s[1]) > 7900);
        }

        [TestMethod]
        public void FenceRoundTrip()
        {
            var zones = JArray.Parse(@"[
              {kind:'fence-in', shape:'polygon', name:'Ops box', points:[[38,23],[38,23.1],[38.1,23.1],[38.1,23]]},
              {kind:'fence-out', shape:'circle', name:'Village', lat:38.05, lon:23.05, radius:500},
              {kind:'fence-return', shape:'point', lat:38.02, lon:23.02}
            ]");
            var list = FenceCodec.Build(zones);
            Assert.AreEqual(6, list.Count);
            Assert.AreEqual(FenceCodec.PolyIn, list[0].id);
            Assert.AreEqual(4f, list[0].p1);
            Assert.AreEqual(FenceCodec.CircleOut, list[4].id);
            Assert.AreEqual(500f, list[4].p1);
            Assert.AreEqual(FenceCodec.ReturnPoint, list[5].id);

            var back = FenceCodec.ToZones(list);
            Assert.AreEqual(3, back.Count);
            Assert.AreEqual("fence-in", (string)back[0]["kind"]);
            Assert.AreEqual(4, ((JArray)back[0]["points"]).Count);
            Assert.AreEqual(500, (double)back[1]["radius"], 0.01);
            Assert.AreEqual("fence-return", (string)back[2]["kind"]);
        }

        [TestMethod]
        [ExpectedException(typeof(ArgumentException))]
        public void FenceRejectsTwoPointPolygon()
        {
            FenceCodec.Build(JArray.Parse("[{kind:'fence-out', shape:'polygon', points:[[38,23],[38,23.1]]}]"));
        }

        [TestMethod]
        public void StoreKeepsOnlySharedZones()
        {
            var dir = Path.Combine(Path.GetTempPath(), "opsgcs-zones-" + Guid.NewGuid().ToString("N"));
            try
            {
                var file = Path.Combine(dir, "zones.json");
                var s = new ZoneStore(file);
                s.Save(JArray.Parse(@"[
                  {id:'a', kind:'nfz', shape:'circle', name:'Airfield', lat:38, lon:23, radius:3000},
                  {id:'b', kind:'threat', shape:'circle', name:'Gun', lat:38.1, lon:23.1, radius:2000, siteH:3, effCeil:1500},
                  {id:'c', kind:'fence-in', shape:'circle', lat:38, lon:23, radius:100},
                  {id:'d', kind:'nfz', shape:'polygon', points:[[38,23]]}
                ]"));
                var again = new ZoneStore(file);
                again.Load();
                var z = again.Zones();
                Assert.AreEqual(2, z.Count);
                Assert.AreEqual(3, z[1].SiteHeight, 1e-9);
                Assert.AreEqual(1500, z[1].EffCeiling, 1e-9);
                Assert.IsTrue(z[1].NeedsLos);
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }
    }
}
