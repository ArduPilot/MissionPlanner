using System;
using System.Collections.Generic;
using System.Linq;

namespace MissionPlanner.OpsGCS.Core
{
    /// <summary>Zone kinds. Fence zones belong to a mission and go to the vehicle; no-fly and threat zones are the shared picture.</summary>
    public static class ZoneKind
    {
        public const string FenceIn = "fence-in";
        public const string FenceOut = "fence-out";
        public const string FenceReturn = "fence-return";
        public const string NoFly = "nfz";
        public const string Threat = "threat";

        public static bool IsShared(string kind)
        {
            return kind == NoFly || kind == Threat;
        }
    }

    /// <summary>
    /// A planning zone. Circles use Lat/Lon/Radius, polygons use Points ([lat, lon] pairs), the return
    /// point uses Lat/Lon. Altitudes are metres AMSL for no-fly bands; threat heights are metres above
    /// the ground at the site.
    /// </summary>
    public class Zone
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public string Shape { get; set; } = "circle";
        public string Name { get; set; }
        public double Lat { get; set; }
        public double Lon { get; set; }
        public double Radius { get; set; }
        public List<double[]> Points { get; set; } = new List<double[]>();

        /// <summary>No-fly band, metres AMSL. Null floor means the ground; null ceiling means unlimited.</summary>
        public double? Floor { get; set; }
        public double? Ceiling { get; set; }

        /// <summary>No-fly zone also uploaded to the vehicle as a keep-out fence.</summary>
        public bool Enforce { get; set; }

        // threat (anti-UAV) parameters
        public string Preset { get; set; }

        /// <summary>Height of the weapon or sensor above the ground at the site, m.</summary>
        public double SiteHeight { get; set; } = 2;

        /// <summary>Highest engagement height above the site ground, m. 0 or less means no limit.</summary>
        public double EffCeiling { get; set; }

        /// <summary>Lowest engagement height above the site ground, m.</summary>
        public double EffFloor { get; set; }

        /// <summary>Effective only with terrain line of sight from the site to the aircraft.</summary>
        public bool NeedsLos { get; set; } = true;

        public string Notes { get; set; }

        public bool IsCircle
        {
            get { return Shape == "circle"; }
        }
    }

    public class ThreatExposure
    {
        public bool InRange;
        public bool InBand;
        public bool LosClear;
        public bool TerrainMissing;
        public double DistM;

        public bool Exposed
        {
            get { return InRange && InBand && LosClear; }
        }
    }

    /// <summary>Visible stretches along one bearing from a threat site, metres from the site.</summary>
    public class CoverageRay
    {
        public double Az;
        public List<double[]> Segs = new List<double[]>();
    }

    public class CoverageResult
    {
        public double SiteGround;
        public bool TerrainMissing;
        public bool SiteTerrainMissing;
        public List<CoverageRay> Rays = new List<CoverageRay>();
    }

    public static class ZoneGeo
    {
        private const double EarthR = 6371000.0;

        /// <summary>Point at a distance and bearing (great circle).</summary>
        public static void Destination(double lat, double lon, double azDeg, double distM, out double lat2, out double lon2)
        {
            var d = distM / EarthR;
            var b = azDeg * Math.PI / 180;
            var p1 = lat * Math.PI / 180;
            var l1 = lon * Math.PI / 180;
            var p2 = Math.Asin(Math.Sin(p1) * Math.Cos(d) + Math.Cos(p1) * Math.Sin(d) * Math.Cos(b));
            var l2 = l1 + Math.Atan2(Math.Sin(b) * Math.Sin(d) * Math.Cos(p1), Math.Cos(d) - Math.Sin(p1) * Math.Sin(p2));
            lat2 = p2 * 180 / Math.PI;
            lon2 = (l2 * 180 / Math.PI + 540) % 360 - 180;
        }

        /// <summary>Horizontal containment. Polygons are tested in a local flat projection, fine for zones under ~200 km.</summary>
        public static bool Contains(Zone z, double lat, double lon)
        {
            if (z.IsCircle)
                return Viewshed.DistanceM(z.Lat, z.Lon, lat, lon) <= z.Radius;
            if (z.Points == null || z.Points.Count < 3)
                return false;
            var k = Math.Cos(lat * Math.PI / 180);
            var inside = false;
            for (int i = 0, j = z.Points.Count - 1; i < z.Points.Count; j = i++)
            {
                double yi = z.Points[i][0], xi = z.Points[i][1] * k, yj = z.Points[j][0], xj = z.Points[j][1] * k;
                var x = lon * k;
                if ((yi > lat) != (yj > lat) && x < (xj - xi) * (lat - yi) / (yj - yi) + xi)
                    inside = !inside;
            }

            return inside;
        }

        /// <summary>Inside a no-fly zone, including its altitude band.</summary>
        public static bool InsideNoFly(Zone z, double lat, double lon, double amsl)
        {
            if (!Contains(z, lat, lon))
                return false;
            if (z.Floor.HasValue && amsl < z.Floor.Value)
                return false;
            if (z.Ceiling.HasValue && amsl > z.Ceiling.Value)
                return false;
            return true;
        }

        /// <summary>Whether a threat can engage an aircraft at this point: range, height band above the site, terrain line of sight.</summary>
        public static ThreatExposure Exposure(Zone t, double siteGround, double lat, double lon, double amsl,
            Func<double, double, double?> terrain)
        {
            var r = new ThreatExposure();
            r.DistM = Viewshed.DistanceM(t.Lat, t.Lon, lat, lon);
            r.InRange = r.DistM <= t.Radius;
            var h = amsl - siteGround;
            r.InBand = h >= t.EffFloor && (t.EffCeiling <= 0 || h <= t.EffCeiling);
            if (!r.InRange || !r.InBand)
                return r;
            if (!t.NeedsLos)
            {
                r.LosClear = true;
                return r;
            }

            var los = LineOfSight.Check(t.Lat, t.Lon, siteGround + t.SiteHeight, lat, lon, amsl, terrain, 0, false, 60, 160);
            r.LosClear = los.State != LosState.Blocked;
            return r;
        }

        /// <summary>
        /// Where the threat can engage an aircraft flying a constant height above the ground: radial
        /// horizon scan from the site, with earth curvature and standard refraction, the threat's range
        /// and height band. Rays every 360/rays degrees; samples every stepM metres.
        /// </summary>
        public static CoverageResult Coverage(Zone t, double againstAgl, Func<double, double, double?> terrain,
            int rays = 240, double stepM = 0)
        {
            var res = new CoverageResult();
            var g0 = terrain(t.Lat, t.Lon);
            res.SiteTerrainMissing = !g0.HasValue;
            res.SiteGround = g0 ?? 0;
            var z0 = res.SiteGround + t.SiteHeight;
            if (stepM <= 0)
                stepM = Math.Max(30, t.Radius / 300);
            var n = (int)Math.Min(600, Math.Ceiling(t.Radius / stepM));
            var reff = EarthR / (1 - LineOfSight.RadioRefraction);

            for (var a = 0; a < rays; a++)
            {
                var az = a * 360.0 / rays;
                var ray = new CoverageRay { Az = az };
                var maxAngle = double.NegativeInfinity;
                double start = -1, last = -1;
                for (var i = 1; i <= n; i++)
                {
                    var d = Math.Min(t.Radius, i * stepM);
                    double la, lo;
                    Destination(t.Lat, t.Lon, az, d, out la, out lo);
                    var g = terrain(la, lo);
                    var visible = false;
                    if (!g.HasValue)
                    {
                        res.TerrainMissing = true;
                    }
                    else
                    {
                        var drop = d * d / (2 * reff);
                        var target = g.Value + againstAgl;
                        var h = target - res.SiteGround;
                        var inBand = h >= t.EffFloor && (t.EffCeiling <= 0 || h <= t.EffCeiling);
                        var angT = (target - drop - z0) / d;
                        visible = inBand && (!t.NeedsLos || angT >= maxAngle - 1e-9);
                        var angG = (g.Value - drop - z0) / d;
                        if (angG > maxAngle)
                            maxAngle = angG;
                    }

                    if (visible)
                    {
                        if (start < 0)
                            start = Math.Max(0, d - stepM / 2);
                        last = Math.Min(t.Radius, d + stepM / 2);
                    }
                    else if (start >= 0)
                    {
                        ray.Segs.Add(new[] { Math.Round(start, 1), Math.Round(last, 1) });
                        start = -1;
                    }
                }

                if (start >= 0)
                    ray.Segs.Add(new[] { Math.Round(start, 1), Math.Round(last, 1) });
                res.Rays.Add(ray);
            }

            return res;
        }

        /// <summary>Fraction of the ring area covered (for the summary line).</summary>
        public static double CoveredFraction(CoverageResult c, double radius)
        {
            if (c.Rays.Count == 0 || radius <= 0)
                return 0;
            var area = c.Rays.Sum(r => r.Segs.Sum(s => s[1] * s[1] - s[0] * s[0]));
            return area / (c.Rays.Count * radius * radius);
        }
    }
}
