using System;
using System.Linq;
using System.Threading.Tasks;
using MissionPlanner.ArduPilot;
using MissionPlanner.Controls;
using MissionPlanner.OpsGCS.Core;
using MissionPlanner.OpsGCS.UI;
using MissionPlanner.OpsGCS.WebUI;
using MissionPlanner.Utilities;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.OpsGCS
{
    /// <summary>
    /// PLAN screen of the web UI: read, check and write missions. The page edits a draft; this side
    /// supplies terrain profiles and does the MAVLink mission transfer through Mission Planner.
    /// </summary>
    public partial class OpsGcsPlugin
    {
        private volatile bool _planBusy;

        /// <summary>True when the message was a PLAN request.</summary>
        private bool HandlePlanMessage(string type, JObject m)
        {
            switch (type)
            {
                case "planGet":
                    PlanGet((string)m["key"], m.Value<bool?>("fromVehicle") ?? false);
                    return true;
                case "planProfile":
                    PlanProfile(m);
                    return true;
                case "planWrite":
                    PlanWrite(m);
                    return true;
                case "planNative":
                    if (_role == OpsRole.Engineer)
                    {
                        SetNativeTopBar(true);
                        MainV2.instance.MenuFlightPlanner.PerformClick();
                    }

                    return true;
            }

            return false;
        }

        private static double Clamp(double v, double lo, double hi)
        {
            return double.IsNaN(v) ? lo : Math.Max(lo, Math.Min(hi, v));
        }

        private void PostPlan(JObject msg)
        {
            MainV2.instance.BeginInvokeIfRequired(() =>
            {
                if (_web != null)
                    _web.Post(msg);
            });
        }

        private void PlanResult(string op, bool ok, string text)
        {
            PostPlan(new JObject { ["type"] = "planResult", ["op"] = op, ["ok"] = ok, ["text"] = text });
        }

        private JObject PlanDefaults()
        {
            return new JObject
            {
                ["minClearance"] = _cfg.PlanMinClearanceM,
                ["defaultAlt"] = _cfg.PlanDefaultAltM,
                ["defaultFrame"] = _cfg.PlanDefaultFrame
            };
        }

        // ------------------------------------------------------------------ read

        private void PlanGet(string key, bool fromVehicle)
        {
            var row = FindRow(key);
            if (row == null)
            {
                PlanResult("read", false, "Vehicle " + key + " not found");
                return;
            }

            if (!fromVehicle)
            {
                // what Mission Planner already holds for this vehicle; no link traffic
                var cached = row.Mav.wps.ToArray().OrderBy(kv => kv.Key).Select(kv => (Locationwp)kv.Value).ToList();
                SendPlanData(row, cached, "cache");
                return;
            }

            if (_planBusy)
            {
                PlanResult("read", false, "A mission transfer is already running");
                return;
            }

            if (row.Snapshot == null || !row.Snapshot.Connected)
            {
                PlanResult("read", false, row.Name + " is not connected");
                return;
            }

            _planBusy = true;
            var port = row.Port;
            var sysid = row.Mav.sysid;
            var compid = row.Mav.compid;
            Task.Run(async () =>
            {
                try
                {
                    var list = await mav_mission.download(port, sysid, compid, MAVLink.MAV_MISSION_TYPE.MISSION,
                        (pct, text) => PostPlan(new JObject { ["type"] = "planProgress", ["op"] = "read", ["pct"] = pct, ["text"] = text }))
                        .ConfigureAwait(false);
                    // the fence comes along when the vehicle supports mission-protocol fences
                    JArray fence = null;
                    var fenceNote = "";
                    if (SupportsFence(port, sysid, compid))
                    {
                        try
                        {
                            var fl = await mav_mission.download(port, sysid, compid, MAVLink.MAV_MISSION_TYPE.FENCE,
                                (pct, text) => PostPlan(new JObject { ["type"] = "planProgress", ["op"] = "read", ["pct"] = pct, ["text"] = "Fence: " + text }))
                                .ConfigureAwait(false);
                            fence = FenceCodec.ToZones(fl);
                            fenceNote = fence.Count > 0 ? " and " + fence.Count + " fence zones" : ", no fence";
                        }
                        catch (Exception fex)
                        {
                            log.Warn("OpsGCS fence read", fex);
                            fenceNote = "; fence not read (" + (fex.InnerException ?? fex).Message + ")";
                        }
                    }

                    SendPlanData(row, list, "vehicle", fence);
                    PlanResult("read", true, "Read " + Math.Max(0, list.Count - 1) + " items" + fenceNote + " from " + row.Name);
                }
                catch (Exception ex)
                {
                    log.Error("OpsGCS plan read", ex);
                    PlanResult("read", false, "Read failed: " + (ex.InnerException ?? ex).Message);
                }
                finally
                {
                    _planBusy = false;
                }
            });
        }

        /// <summary>
        /// Turns the uploaded fence on: FENCE_TYPE gets the polygon bit (and the max-altitude bit when a
        /// ceiling is given), FENCE_ALT_MAX the ceiling, FENCE_ENABLE 1. The breach action (FENCE_ACTION)
        /// is left as the vehicle has it. Returns a note for the result line.
        /// </summary>
        private static async Task<string> EnableFence(MAVLinkInterface port, uint sysid, byte compid, double? altMax)
        {
            var p = port.MAVlist[sysid, compid].param;
            if (!p.ContainsKey("FENCE_ENABLE") || !p.ContainsKey("FENCE_TYPE"))
                return "; fence NOT enabled: parameters not loaded on this vehicle";
            var type = (int)p["FENCE_TYPE"].Value | 4;
            if (altMax.HasValue && altMax.Value > 0 && p.ContainsKey("FENCE_ALT_MAX"))
            {
                type |= 1;
                await port.setParamAsync(sysid, compid, "FENCE_ALT_MAX", altMax.Value).ConfigureAwait(false);
            }

            await port.setParamAsync(sysid, compid, "FENCE_TYPE", type).ConfigureAwait(false);
            var ok = await port.setParamAsync(sysid, compid, "FENCE_ENABLE", 1).ConfigureAwait(false);
            var action = p.ContainsKey("FENCE_ACTION") ? " · FENCE_ACTION " + p["FENCE_ACTION"].Value : "";
            return ok
                ? "; fence enabled (FENCE_TYPE " + type + (altMax.HasValue && altMax.Value > 0 ? ", ceiling " + altMax.Value + " m" : "") + action + ")"
                : "; fence NOT enabled: FENCE_ENABLE was not accepted";
        }

        private static bool SupportsFence(MAVLinkInterface port, uint sysid, byte compid)
        {
            try
            {
                return (port.MAVlist[sysid, compid].cs.capabilities & (uint)MAVLink.MAV_PROTOCOL_CAPABILITY.MISSION_FENCE) > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void SendPlanData(FleetRow row, System.Collections.Generic.IList<Locationwp> list, string source, JArray fence = null)
        {
            JObject home;
            JArray items;
            PlanCodec.Split(list, out home, out items);
            if (home == null && row.Snapshot != null && row.Snapshot.HasHome)
                home = new JObject { ["lat"] = row.Snapshot.HomeLat, ["lon"] = row.Snapshot.HomeLon, ["alt"] = row.Snapshot.HomeAltAmsl };

            var msg = new JObject
            {
                ["type"] = "planData",
                ["key"] = row.Mav.sysid + ":" + row.Mav.compid,
                ["vehicle"] = row.Name,
                ["source"] = source,
                ["home"] = home,
                ["items"] = items,
                ["defaults"] = PlanDefaults()
            };
            if (fence != null)
                msg["fence"] = fence;
            PostPlan(msg);
        }

        // ------------------------------------------------------------------ terrain profile

        private void PlanProfile(JObject m)
        {
            var id = m.Value<int?>("id") ?? 0;
            var home = m["home"] as JObject;
            var items = m["items"] as JArray;
            Task.Run(() =>
            {
                var reply = new JObject { ["type"] = "planProfile", ["id"] = id, ["minClearance"] = _cfg.PlanMinClearanceM };
                try
                {
                    if (home == null)
                    {
                        reply["error"] = "no home";
                        PostPlan(reply);
                        return;
                    }

                    var hl = home.Value<double>("lat");
                    var hn = home.Value<double>("lon");
                    Func<double, double, double?> terrain = (la, lo) =>
                    {
                        var a = srtm.getAltitude(la, lo);
                        if (a == null) return null;
                        if (a.currenttype == srtm.tiletype.valid) return a.alt;
                        if (a.currenttype == srtm.tiletype.ocean) return 0;
                        return null;
                    };

                    var homeAlt = home["alt"];
                    var homeTerrain = terrain(hl, hn);
                    reply["homeTerrain"] = homeTerrain.HasValue ? Math.Round(homeTerrain.Value, 1) : (JToken)null;
                    double homeAmsl;
                    if (homeAlt != null && homeAlt.Type != JTokenType.Null)
                        homeAmsl = homeAlt.Value<double>();
                    else if (homeTerrain.HasValue)
                        homeAmsl = homeTerrain.Value;
                    else
                    {
                        // never guess 0: relative altitudes would all be wrong. SRTM is usually still
                        // downloading the tile; the page asks again in a few seconds.
                        reply["pending"] = "terrain height at home is still loading (SRTM)";
                        PostPlan(reply);
                        return;
                    }

                    var input = PlanCodec.ProfileItems(hl, hn, homeAmsl, items);
                    var prof = MissionProfile.Build(input, homeAmsl, terrain, 400);
                    reply["homeAmsl"] = Math.Round(homeAmsl, 1);
                    reply["terrainMissing"] = prof.TerrainMissing;
                    reply["totalM"] = Math.Round(prof.TotalM, 1);
                    reply["legs"] = new JArray(prof.Legs.Select(l => new JObject
                    {
                        ["to"] = l.To,
                        ["len"] = Math.Round(l.Len, 1),
                        ["minClear"] = l.MinClear == double.MaxValue ? (JToken)null : Math.Round(l.MinClear, 1),
                        ["minClearD"] = Math.Round(l.MinClearD, 1),
                        ["checked"] = l.Checked
                    }));
                    // line of sight from the GCS antenna (at home, mast above the ground there) to every sample
                    var los = m["los"] as JObject;
                    var losOn = los != null && homeTerrain.HasValue;
                    var mast = los != null ? Clamp(los.Value<double?>("mast") ?? 2, 0, 100) : 2;
                    var mhz = los != null ? Clamp(los.Value<double?>("mhz") ?? 900, 0, 100000) : 900;
                    var fres = los == null || (los.Value<bool?>("fresnel") ?? true);
                    var gAmsl = (homeTerrain ?? homeAmsl) + mast;
                    if (losOn)
                    {
                        reply["losAntenna"] = new JObject { ["lat"] = hl, ["lon"] = hn, ["amsl"] = Math.Round(gAmsl, 1), ["mast"] = mast, ["mhz"] = mhz, ["fresnel"] = fres };
                    }

                    // anti-UAV threat zones the page wants checked against the route
                    var threats = new System.Collections.Generic.List<Tuple<Zone, double>>();
                    var thrIn = m["threats"] as JArray;
                    if (thrIn != null)
                    {
                        foreach (var tz in thrIn.OfType<JObject>())
                        {
                            var z = ZoneStore.FromJson(tz);
                            if (z == null || z.Kind != ZoneKind.Threat || !z.IsCircle)
                                continue;
                            var g = SiteGround(z);
                            if (g.HasValue)
                                threats.Add(Tuple.Create(z, g.Value));
                            else
                                reply["threatPending"] = "terrain at a threat site is still loading (SRTM)";
                        }
                    }

                    reply["profile"] = new JArray(prof.Profile.Select(p =>
                    {
                        var o = new JObject
                        {
                            ["d"] = Math.Round(p.D, 1), ["amsl"] = Math.Round(p.Amsl, 1), ["terrain"] = Math.Round(p.Terrain, 1),
                            ["lat"] = Math.Round(p.Lat, 6), ["lon"] = Math.Round(p.Lon, 6)
                        };
                        if (losOn)
                        {
                            var r = LineOfSight.Check(hl, hn, gAmsl, p.Lat, p.Lon, p.Amsl, terrain, mhz, fres && mhz > 0, 60, 100);
                            o["los"] = (int)r.State;
                            o["losM"] = Math.Round(r.Margin, 1);
                            if (r.State != LosState.Clear)
                                o["losAt"] = new JArray(Math.Round(r.WorstLat, 6), Math.Round(r.WorstLon, 6));
                        }

                        JArray thr = null;
                        foreach (var t in threats)
                        {
                            if (Viewshed.DistanceM(t.Item1.Lat, t.Item1.Lon, p.Lat, p.Lon) > t.Item1.Radius)
                                continue;
                            if (ZoneGeo.Exposure(t.Item1, t.Item2, p.Lat, p.Lon, p.Amsl, terrain).Exposed)
                                (thr ?? (thr = new JArray())).Add(t.Item1.Id);
                        }

                        if (thr != null)
                            o["thr"] = thr;

                        return o;
                    }));
                    reply["wpMarks"] = new JArray(prof.WpMarks.Select((p, i) => new JObject
                    {
                        ["seq"] = prof.NavItems[i].Seq, ["d"] = Math.Round(p.D, 1), ["amsl"] = Math.Round(p.Amsl, 1),
                        ["terrain"] = Math.Round(p.Terrain, 1), ["lat"] = Math.Round(p.Lat, 6), ["lon"] = Math.Round(p.Lon, 6)
                    }));
                }
                catch (Exception ex)
                {
                    log.Debug("OpsGCS plan profile", ex);
                    reply["error"] = (ex.InnerException ?? ex).Message;
                }

                PostPlan(reply);
            });
        }

        // ------------------------------------------------------------------ write

        private void PlanWrite(JObject m)
        {
            var key = (string)m["key"];
            var row = FindRow(key);
            if (row == null || row.Snapshot == null || !row.Snapshot.Connected)
            {
                PlanResult("write", false, "Not written: vehicle " + key + " is not connected");
                return;
            }

            if (_planBusy)
            {
                PlanResult("write", false, "Not written: a mission transfer is already running");
                return;
            }

            System.Collections.Generic.List<Locationwp> list;
            try
            {
                list = PlanCodec.BuildUpload(m["home"], m["items"] as JArray);
            }
            catch (ArgumentException ex)
            {
                PlanResult("write", false, "Not written: " + ex.Message);
                return;
            }

            // fence: written after the mission when the page sends zones, or cleared on request
            System.Collections.Generic.List<Locationwp> fenceList = null;
            var fence = m["fence"] as JObject;
            var fenceOn = false;
            double? fenceAlt = null;
            if (fence != null)
            {
                try
                {
                    fenceList = FenceCodec.Build(fence["zones"] as JArray);
                }
                catch (ArgumentException ex)
                {
                    PlanResult("write", false, "Not written: fence " + ex.Message);
                    return;
                }

                if (fenceList.Count == 0 && fence.Value<bool?>("clear") != true)
                    fenceList = null;
                fenceOn = fence.Value<bool?>("enable") ?? false;
                fenceAlt = fence.Value<double?>("altMax");
                if (fenceList != null && !SupportsFence(row.Port, row.Mav.sysid, row.Mav.compid))
                {
                    PlanResult("write", false, "Not written: " + row.Name + " does not take mission-protocol fences (needs ArduPilot 4.0 or later)");
                    return;
                }
            }

            if (m.Value<bool?>("override") == true)
                _alerts.Add(row.Name, HealthLevel.Caution, "Mission written with failed checks overridden (" + _role + ")");

            _planBusy = true;
            var port = row.Port;
            var sysid = row.Mav.sysid;
            var compid = row.Mav.compid;
            var name = row.Name;
            _alerts.Add(name, HealthLevel.Unknown, "Writing mission: " + (list.Count - 1) + " items");
            Task.Run(async () =>
            {
                try
                {
                    await mav_mission.upload(port, sysid, compid, MAVLink.MAV_MISSION_TYPE.MISSION, list,
                        (pct, text) => PostPlan(new JObject { ["type"] = "planProgress", ["op"] = "write", ["pct"] = pct, ["text"] = text }))
                        .ConfigureAwait(false);
                    MainV2.instance.BeginInvokeIfRequired(() =>
                        _alerts.Add(name, HealthLevel.Ok, "Mission written: " + (list.Count - 1) + " items"));
                    var fenceNote = "";
                    if (fenceList != null)
                    {
                        try
                        {
                            await mav_mission.upload(port, sysid, compid, MAVLink.MAV_MISSION_TYPE.FENCE, fenceList,
                                (pct, text) => PostPlan(new JObject { ["type"] = "planProgress", ["op"] = "write", ["pct"] = pct, ["text"] = "Fence: " + text }))
                                .ConfigureAwait(false);
                            fenceNote = fenceList.Count == 0 ? "; fence removed" : "; fence written (" + fenceList.Count + " items)";
                            if (fenceList.Count > 0 && fenceOn)
                                fenceNote += await EnableFence(port, sysid, compid, fenceAlt).ConfigureAwait(false);
                            var fn = fenceNote;
                            MainV2.instance.BeginInvokeIfRequired(() => _alerts.Add(name, HealthLevel.Ok, fn.TrimStart(';', ' ')));
                        }
                        catch (Exception fex)
                        {
                            log.Error("OpsGCS fence write", fex);
                            var why = (fex.InnerException ?? fex).Message;
                            MainV2.instance.BeginInvokeIfRequired(() => _alerts.Add(name, HealthLevel.Warning, "Fence write failed: " + why));
                            PlanResult("write", false, "Mission written to " + name + ", but the fence failed: " + why);
                            return;
                        }
                    }

                    PlanResult("write", true, "Mission written to " + name + ": " + (list.Count - 1) + " items" + fenceNote);
                }
                catch (Exception ex)
                {
                    log.Error("OpsGCS plan write", ex);
                    var why = (ex.InnerException ?? ex).Message;
                    MainV2.instance.BeginInvokeIfRequired(() => _alerts.Add(name, HealthLevel.Warning, "Mission write failed: " + why));
                    PlanResult("write", false, "Write failed: " + why);
                }
                finally
                {
                    _planBusy = false;
                }
            });
        }
    }
}
