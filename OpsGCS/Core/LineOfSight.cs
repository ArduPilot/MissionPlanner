using System;

namespace MissionPlanner.OpsGCS.Core
{
    /// <summary>Outcome of one ground-antenna to aircraft check.</summary>
    public enum LosState
    {
        /// <summary>Terrain cuts the straight line: no radio line of sight.</summary>
        Blocked = 0,

        /// <summary>The line is clear, but terrain intrudes into 60 % of the first Fresnel zone: a weak, fading link.</summary>
        Fresnel = 1,

        /// <summary>Clear, with the Fresnel clearance kept.</summary>
        Clear = 2
    }

    public struct LosResult
    {
        public LosState State;

        /// <summary>Smallest clearance (m) over terrain, after curvature and, if asked, the Fresnel allowance. Negative when not clear.</summary>
        public double Margin;

        /// <summary>Where along the ray that smallest clearance is (worst obstruction).</summary>
        public double WorstLat, WorstLon, WorstD;
    }

    /// <summary>
    /// Line of sight between a ground antenna and a point in the air, over terrain. Earth curvature uses an
    /// effective radius (radio refraction, k = 4/3 by default); clearance of 60 % of the first Fresnel zone
    /// is the usual planning margin for a dependable link. Pure for testing.
    /// </summary>
    public static class LineOfSight
    {
        /// <summary>Refraction coefficient as in Viewshed: 0.25 gives the standard 4/3 effective Earth radius for radio.</summary>
        public const double RadioRefraction = 0.25;

        public static LosResult Check(double gLat, double gLon, double gAmsl, double aLat, double aLon, double aAmsl,
            Func<double, double, double?> terrain, double freqMHz = 900, bool fresnel = true,
            double stepM = 50, int maxSamples = 160, double refraction = RadioRefraction)
        {
            var res = new LosResult { State = LosState.Clear, Margin = double.MaxValue, WorstLat = aLat, WorstLon = aLon };
            var total = Viewshed.DistanceM(gLat, gLon, aLat, aLon);
            if (total < 1)
            {
                res.Margin = aAmsl - gAmsl;
                return res;
            }

            var reff = Viewshed.EarthRadiusM / Math.Max(0.01, 1.0 - refraction);
            var lambda = freqMHz > 0 ? 299.792458 / freqMHz : 0;
            var n = Math.Max(2, Math.Min(maxSamples, (int)Math.Ceiling(total / stepM)));
            var geometricBlocked = false;

            // the ends themselves are the antenna and the aircraft: test the points between them
            for (int k = 1; k < n; k++)
            {
                var f = (double)k / n;
                var la = gLat + (aLat - gLat) * f;
                var lo = gLon + (aLon - gLon) * f;
                var t = terrain != null ? terrain(la, lo) : null;
                if (!t.HasValue || double.IsNaN(t.Value))
                    continue;

                var d1 = total * f;
                var d2 = total - d1;
                var bulge = d1 * d2 / (2 * reff);
                var line = gAmsl + (aAmsl - gAmsl) * f;
                var over = line - (t.Value + bulge);
                if (over < 0)
                    geometricBlocked = true;
                var margin = over;
                if (fresnel && lambda > 0)
                    margin -= 0.6 * Math.Sqrt(lambda * d1 * d2 / total);
                if (margin < res.Margin)
                {
                    res.Margin = margin;
                    res.WorstLat = la;
                    res.WorstLon = lo;
                    res.WorstD = d1;
                }
            }

            if (res.Margin == double.MaxValue)
                res.Margin = 0; // no terrain known anywhere between: nothing to say
            res.State = geometricBlocked ? LosState.Blocked : res.Margin < 0 ? LosState.Fresnel : LosState.Clear;
            return res;
        }

        /// <summary>Radius (m) of the first Fresnel zone at a point d1 / d2 metres from the two ends.</summary>
        public static double FresnelRadius(double freqMHz, double d1, double d2)
        {
            var lambda = 299.792458 / freqMHz;
            return Math.Sqrt(lambda * d1 * d2 / (d1 + d2));
        }
    }
}
