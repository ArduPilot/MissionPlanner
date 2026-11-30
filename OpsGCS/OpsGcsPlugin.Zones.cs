using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MissionPlanner.ArduPilot;
using MissionPlanner.Controls;
using MissionPlanner.OpsGCS.Core;
using MissionPlanner.OpsGCS.UI;
using MissionPlanner.Utilities;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.OpsGCS
{
    /// <summary>
    /// Zones: the shared no-fly and threat picture (kept in a file), threat coverage maps for the page,
    /// and live checks of every vehicle against the picture on FLY. Fence transfer is in the PLAN part.
    /// </summary>
    public partial class OpsGcsPlugin
    {
        private ZoneStore _zoneStore;
        private DateTime _zonesNext = DateTime.MinValue;
        private volatile bool _zonesBusy;
        private readonly ConcurrentDictionary<string, List<string>> _zoneHits = new ConcurrentDictionary<string, List<string>>();
        private readonly ConcurrentDictionary<string, double?> _siteGround = new ConcurrentDictionary<string, double?>();

        private ZoneStore Zones
        {
            get
            {
                if (_zoneStore == null)
                {
                    _zoneStore = new ZoneStore(Path.Combine(Settings.GetUserDataDirectory(), "OpsGCS", "zones.json"));
                    _zoneStore.Load();
                }

                return _zoneStore;
            }
        }

        private static double? Terrain(double la, double lo)
        {
            var a = srtm.getAltitude(la, lo);
            if (a == null) return null;
            if (a.currenttype == srtm.tiletype.valid) return a.alt;
            if (a.currenttype == srtm.tiletype.ocean) return 0;
            return null;
        }

        /// <summary>True when the message was a zone request.</summary>
        private bool HandleZoneMessage(string type, JObject m)
        {
            switch (type)
            {
                case "zonesGet":
                    PostPlan(ZonesData());
                    return true;
                case "zonesSave":
                    try
                    {
                        Zones.Save(m["zones"] as JArray ?? new JArray());
                        _siteGround.Clear();
                        _zonesNext = DateTime.MinValue;
                        PostPlan(ZonesData());
                    }
                    catch (Exception ex)
                    {
                        log.Error("OpsGCS zones save", ex);
                        PostPlan(new JObject { ["type"] = "zonesResult", ["ok"] = false, ["text"] = "Zones not saved: " + ex.Message });
                    }

                    return true;
                case "zoneCoverage":
                    ZoneCoverage(m);
                    return true;
                case "zonesImport":
                    ZonesImportDialog();
                    return true;
                case "zonesImportData":
                    ZonesImportData((string)m["name"], (string)m["b64"]);
                    return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ KML / KMZ import

        /// <summary>Native dialog, like the mission library: Windows scales it with Mission Planner.</summary>
        private void ZonesImportDialog()
        {
            MainV2.instance.BeginInvokeIfRequired(() =>
            {
                using (var d = new System.Windows.Forms.OpenFileDialog
                {
                    Title = "Import zones from KML or KMZ",
                    Filter = "Google Earth (*.kml;*.kmz)|*.kml;*.kmz|All files (*.*)|*.*"
                })
                {
                    if (d.ShowDialog(MainV2.instance) != System.Windows.Forms.DialogResult.OK)
                        return;
                    var file = d.FileName;
                    Task.Run(() =>
                    {
                        try
                        {
                            var len = new FileInfo(file).Length;
                            if (len > KmlImport.MaxBytes)
                                throw new InvalidDataException("the file is larger than " + KmlImport.MaxBytes / (1024 * 1024) + " MB");
                            ZonesImportReply(Path.GetFileName(file), File.ReadAllBytes(file));
                        }
                        catch (Exception ex)
                        {
                            ZonesImportFail(Path.GetFileName(file), ex);
                        }
                    });
                }
            });
        }

        /// <summary>A file dropped on the PLAN map, sent by the page as base64.</summary>
        private void ZonesImportData(string name, string b64)
        {
            name = Path.GetFileName(name ?? "dropped file");
            Task.Run(() =>
            {
                try
                {
                    if (string.IsNullOrEmpty(b64) || b64.Length > KmlImport.MaxBytes / 3 * 4 + 8)
                        throw new InvalidDataException("the file is empty or larger than " + KmlImport.MaxBytes / (1024 * 1024) + " MB");
                    ZonesImportReply(name, Convert.FromBase64String(b64));
                }
                catch (Exception ex)
                {
                    ZonesImportFail(name, ex);
                }
            });
        }

        private void ZonesImportReply(string name, byte[] data)
        {
            var r = KmlImport.Read(data, name);
            var o = KmlImport.ToJson(r, name);
            o["type"] = "zonesImportResult";
            o["ok"] = true;
            PostPlan(o);
        }

        private void ZonesImportFail(string name, Exception ex)
        {
            log.Info("OpsGCS KML import " + name, ex);
            var msg = ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException
                ? ex.Message : (ex.InnerException ?? ex).Message;
            PostPlan(new JObject { ["type"] = "zonesImportResult", ["ok"] = false, ["file"] = name, ["text"] = "Could not import " + name + ": " + msg });
        }

        private JObject ZonesData()
        {
            return new JObject { ["type"] = "zonesData", ["zones"] = Zones.Json(), ["rev"] = Zones.Revision, ["file"] = Zones.File };
        }

        /// <summary>Where a threat can engage an aircraft at a given height above the ground.</summary>
        private void ZoneCoverage(JObject m)
        {
            var req = m.Value<int?>("req") ?? 0;
            var zone = ZoneStore.FromJson(m["zone"] as JObject);
            var against = Clamp(m.Value<double?>("against") ?? 120, 0, 10000);
            Task.Run(() =>
            {
                var reply = new JObject { ["type"] = "zoneCoverage", ["req"] = req, ["id"] = zone != null ? zone.Id : null, ["against"] = against };
                try
                {
                    if (zone == null || zone.Kind != ZoneKind.Threat)
                    {
                        reply["error"] = "not a threat zone";
                    }
                    else
                    {
                        var c = ZoneGeo.Coverage(zone, against, Terrain, 240);
                        reply["siteGround"] = Math.Round(c.SiteGround, 1);
                        reply["terrainMissing"] = c.TerrainMissing;
                        if (c.SiteTerrainMissing)
                            reply["pending"] = "terrain height at the site is still loading (SRTM)";
                        reply["covered"] = Math.Round(ZoneGeo.CoveredFraction(c, zone.Radius), 3);
                        reply["rays"] = new JArray(c.Rays.Select(r => new JArray(r.Az, new JArray(r.Segs.Select(s => new JArray(s[0], s[1]))))));
                    }
                }
                catch (Exception ex)
                {
                    log.Debug("OpsGCS zone coverage", ex);
                    reply["error"] = (ex.InnerException ?? ex).Message;
                }

                PostPlan(reply);
            });
        }

        private double? SiteGround(Zone z)
        {
            var key = z.Id + "|" + z.Lat.ToString("R") + "|" + z.Lon.ToString("R");
            double? g;
            if (_siteGround.TryGetValue(key, out g) && g.HasValue)
                return g;
            g = Terrain(z.Lat, z.Lon);
            _siteGround[key] = g;
            return g;
        }

        // ------------------------------------------------------------------ live checks (FLY)

        /// <summary>Called on every state tick; runs the checks in the background every 2 s.</summary>
        private void ZonesObserve(List<FleetRow> rows)
        {
            if (_zonesBusy || DateTime.UtcNow < _zonesNext)
                return;
            _zonesNext = DateTime.UtcNow.AddSeconds(2);
            var zones = Zones.Zones();
            var targets = rows.Where(r => r.Snapshot != null && r.Snapshot.Connected && r.Snapshot.HasPosition)
                .Select(r => new { r.Name, Key = r.Mav.sysid + ":" + r.Mav.compid, r.Snapshot.Lat, r.Snapshot.Lon, r.Snapshot.AltAmsl })
                .ToList();
            foreach (var k in _zoneHits.Keys.ToList())
            {
                if (targets.All(t => t.Key != k))
                {
                    List<string> gone;
                    _zoneHits.TryRemove(k, out gone);
                }
            }

            if (zones.Count == 0 || targets.Count == 0)
            {
                foreach (var t in targets)
                    Hits(t.Name, t.Key, new List<string>());
                return;
            }

            _zonesBusy = true;
            Task.Run(() =>
            {
                try
                {
                    foreach (var t in targets)
                    {
                        var hits = new List<string>();
                        foreach (var z in zones)
                        {
                            if (z.Kind == ZoneKind.NoFly && ZoneGeo.InsideNoFly(z, t.Lat, t.Lon, t.AltAmsl))
                            {
                                hits.Add("Inside no-fly zone " + z.Name);
                            }
                            else if (z.Kind == ZoneKind.Threat && z.IsCircle)
                            {
                                if (Viewshed.DistanceM(z.Lat, z.Lon, t.Lat, t.Lon) > z.Radius)
                                    continue;
                                var g = SiteGround(z);
                                if (!g.HasValue)
                                    continue;
                                var e = ZoneGeo.Exposure(z, g.Value, t.Lat, t.Lon, t.AltAmsl, Terrain);
                                if (e.Exposed)
                                    hits.Add("Exposed to " + z.Name + " · " + (e.DistM / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km" +
                                             (z.NeedsLos ? ", line of sight" : ""));
                            }
                        }

                        Hits(t.Name, t.Key, hits);
                    }
                }
                catch (Exception ex)
                {
                    log.Debug("OpsGCS zone checks", ex);
                }
                finally
                {
                    _zonesBusy = false;
                }
            });
        }

        /// <summary>Raises an alert when a vehicle enters a zone and a note when it is clear again.</summary>
        private void Hits(string name, string key, List<string> hits)
        {
            List<string> before;
            _zoneHits.TryGetValue(key, out before);
            before = before ?? new List<string>();
            Func<string, string> zoneOf = s => s.Split('·')[0].Trim();
            var beforeZones = before.Select(zoneOf).ToList();
            var nowZones = hits.Select(zoneOf).ToList();
            foreach (var h in hits.Where(h => !beforeZones.Contains(zoneOf(h))))
            {
                var text = h;
                MainV2.instance.BeginInvokeIfRequired(() => _alerts.Add(name, HealthLevel.Warning, text));
            }

            foreach (var b in beforeZones.Where(b => !nowZones.Contains(b)))
            {
                var text = "Clear: " + b.Replace("Inside ", "").Replace("Exposed to ", "");
                MainV2.instance.BeginInvokeIfRequired(() => _alerts.Add(name, HealthLevel.Ok, text));
            }

            _zoneHits[key] = hits;
        }

        private void ZoneJson(FleetRow r, JObject v)
        {
            List<string> hits;
            if (_zoneHits.TryGetValue(r.Mav.sysid + ":" + r.Mav.compid, out hits) && hits.Count > 0)
                v["zones"] = new JArray(hits);
        }
    }
}
