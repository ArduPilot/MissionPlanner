using System;
using MissionPlanner.OpsGCS.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MissionPlannerTests.OpsGCS
{
    [TestClass]
    public class LineOfSightTests
    {
        // flat ground at 100 m with an optional ridge across the path at longitude 23.55
        private static Func<double, double, double?> Ground(double ridge)
        {
            return (la, lo) => Math.Abs(lo - 23.55) < 0.002 ? 100 + ridge : 100.0;
        }

        [TestMethod]
        public void ClearOverFlatGroundAtShortRange()
        {
            // 8.8 km, antenna 2 m up, aircraft 300 m above ground
            var r = LineOfSight.Check(38.0, 23.50, 102, 38.0, 23.60, 400, Ground(0));
            Assert.AreEqual(LosState.Clear, r.State);
            Assert.IsTrue(r.Margin > 0);
        }

        [TestMethod]
        public void RidgeBlocksAndIsLocated()
        {
            var r = LineOfSight.Check(38.0, 23.50, 102, 38.0, 23.60, 400, Ground(400));
            Assert.AreEqual(LosState.Blocked, r.State);
            Assert.IsTrue(r.Margin < 0);
            Assert.AreEqual(23.55, r.WorstLon, 0.003); // the worst point is on the ridge
        }

        [TestMethod]
        public void RidgeJustBelowTheLineIsFresnelOnly()
        {
            // mid-path the straight line is about 150 m above flat ground (after the 1.1 m Earth bulge) and
            // 60 % of the first Fresnel zone at 900 MHz is about 16 m: a 140 m ridge clears the line, not the zone
            var r = LineOfSight.Check(38.0, 23.50, 102, 38.0, 23.60, 400, Ground(140));
            Assert.AreEqual(LosState.Fresnel, r.State);
            var noFresnel = LineOfSight.Check(38.0, 23.50, 102, 38.0, 23.60, 400, Ground(140), 900, false);
            Assert.AreEqual(LosState.Clear, noFresnel.State);
        }

        [TestMethod]
        public void EarthBulgeHidesALowAircraftFarAway()
        {
            // 60 km over flat ground: at 20 m above ground the aircraft is below the radio horizon
            var low = LineOfSight.Check(38.0, 23.0, 102, 38.0, 23.0 + 60000 / 87700.0, 120, Ground(-1000), 900, false);
            Assert.AreEqual(LosState.Blocked, low.State);
            var high = LineOfSight.Check(38.0, 23.0, 102, 38.0, 23.0 + 60000 / 87700.0, 400, Ground(-1000), 900, false);
            Assert.AreEqual(LosState.Clear, high.State);
        }

        [TestMethod]
        public void FresnelRadiusMatchesTheTextbook()
        {
            // 900 MHz, 10 km path, mid-point: about 28.9 m
            Assert.AreEqual(28.9, LineOfSight.FresnelRadius(900, 5000, 5000), 0.2);
        }
    }
}
