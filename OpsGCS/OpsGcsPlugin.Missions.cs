using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MissionPlanner.Controls;
using MissionPlanner.OpsGCS.Core;
using MissionPlanner.Utilities;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.OpsGCS
{
    /// <summary>
    /// The mission library behind PLAN's MISSIONS button. Files are written by the host: a download
    /// from the page opens WebView2's download panel, which a DPI-unaware window places off screen.
    /// </summary>
    public partial class OpsGcsPlugin
    {
        private MissionRepo _repo;

        private MissionRepo Repo
        {
            get
            {
                return _repo ?? (_repo = new MissionRepo(Path.Combine(Settings.GetUserDataDirectory(), "OpsGCS", "missions")));
            }
        }

        private bool HandleMissionMessage(string type, JObject m)
        {
            switch (type)
            {
                case "missionList":
                    Task.Run(() => PostMissionList());
                    return true;
                case "missionSave":
                    Task.Run(() => MissionSave(m));
                    return true;
                case "missionLoad":
                    Task.Run(() => MissionLoad((string)m["id"]));
                    return true;
                case "missionRemove":
                    Task.Run(() => MissionRemove((string)m["id"]));
                    return true;
                case "missionOpen":
                    MissionOpenDialog();
                    return true;
                case "missionExport":
                    MissionExportDialog((string)m["text"], (string)m["name"]);
                    return true;
                case "missionFolder":
                    try
                    {
                        Directory.CreateDirectory(Repo.Root);
                        Process.Start("explorer.exe", "\"" + Repo.Root + "\"");
                    }
                    catch (Exception ex)
                    {
                        MissionResult("folder", false, "Could not open the folder: " + ex.Message);
                    }

                    return true;
            }

            return false;
        }

        private void MissionResult(string op, bool ok, string text, string id = null)
        {
            PostPlan(new JObject { ["type"] = "missionResult", ["op"] = op, ["ok"] = ok, ["text"] = text, ["id"] = id });
        }

        private void PostMissionList()
        {
            try
            {
                var arr = new JArray(Repo.List().Select(e => new JObject
                {
                    ["id"] = e.Id,
                    ["name"] = e.Meta.Name,
                    ["source"] = e.Meta.Source,
                    ["vehicle"] = e.Meta.Vehicle,
                    ["savedUtc"] = e.Meta.SavedUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
                    ["items"] = e.Meta.Items,
                    ["routeM"] = Math.Round(e.Meta.RouteM)
                }));
                PostPlan(new JObject { ["type"] = "missionList", ["root"] = Repo.Root, ["items"] = arr });
            }
            catch (Exception ex)
            {
                MissionResult("list", false, "Mission library unreadable: " + ex.Message);
            }
        }

        private void MissionSave(JObject m)
        {
            var source = (string)m["source"] ?? "saved";
            if (source != "saved" && source != "read" && source != "written")
                source = "saved";
            try
            {
                var meta = new MissionMeta
                {
                    Name = ((string)m["name"] ?? "").Trim().Length > 0 ? ((string)m["name"]).Trim() : "Untitled mission",
                    Source = source,
                    Vehicle = (string)m["vehicle"],
                    Items = m.Value<int?>("items") ?? 0,
                    RouteM = m.Value<double?>("routeM") ?? 0,
                    SavedUtc = DateTime.UtcNow
                };
                var replace = (string)m["replaceId"];
                if (replace != null && !File.Exists(Path.Combine(Repo.Root, replace)))
                    replace = null; // it was removed meanwhile: save as new
                var id = Repo.Save((string)m["text"], meta, replace);
                if (source == "saved")
                    MissionResult("save", true, "Saved \"" + meta.Name + "\" to the mission library", id);
                PostMissionList();
            }
            catch (Exception ex)
            {
                // copies kept automatically never interrupt the operator; only a requested save reports failure
                log.Info("OpsGCS mission save: " + ex.Message);
                if (source == "saved")
                    MissionResult("save", false, "Not saved: " + ex.Message);
            }
        }

        private void MissionLoad(string id)
        {
            try
            {
                var text = Repo.Load(id);
                var meta = Repo.Meta(id);
                PostPlan(new JObject
                {
                    ["type"] = "missionData", ["id"] = id, ["name"] = meta.Name, ["source"] = meta.Source, ["text"] = text
                });
            }
            catch (Exception ex)
            {
                MissionResult("load", false, "Could not load: " + ex.Message);
            }
        }

        private void MissionRemove(string id)
        {
            try
            {
                Repo.Remove(id);
                MissionResult("remove", true, "Removed from the library (kept in its _removed folder)");
                PostMissionList();
            }
            catch (Exception ex)
            {
                MissionResult("remove", false, "Not removed: " + ex.Message);
            }
        }

        // native dialogs: Windows scales them with Mission Planner, so they open where expected
        private void MissionOpenDialog()
        {
            MainV2.instance.BeginInvokeIfRequired(() =>
            {
                using (var d = new OpenFileDialog
                {
                    Title = "Open a mission",
                    Filter = "Waypoint files (*.waypoints;*.txt;*.mission)|*.waypoints;*.txt;*.mission|All files (*.*)|*.*",
                    InitialDirectory = Directory.Exists(Repo.Root) ? Repo.Root : Settings.GetUserDataDirectory()
                })
                {
                    if (d.ShowDialog(MainV2.instance) != DialogResult.OK)
                        return;
                    try
                    {
                        var text = File.ReadAllText(d.FileName);
                        if (!MissionRepo.LooksLikeWaypoints(text))
                            throw new Exception("not a QGC WPL waypoint file");
                        _web?.Post(new JObject
                        {
                            ["type"] = "missionData", ["name"] = Path.GetFileNameWithoutExtension(d.FileName).Replace('_', ' '),
                            ["source"] = "file", ["text"] = text
                        });
                    }
                    catch (Exception ex)
                    {
                        MissionResult("open", false, "Could not open " + Path.GetFileName(d.FileName) + ": " + ex.Message);
                    }
                }
            });
        }

        private void MissionExportDialog(string text, string name)
        {
            if (!MissionRepo.LooksLikeWaypoints(text))
            {
                MissionResult("export", false, "Nothing to export");
                return;
            }

            MainV2.instance.BeginInvokeIfRequired(() =>
            {
                using (var d = new SaveFileDialog
                {
                    Title = "Export the mission",
                    Filter = "Waypoint file (*.waypoints)|*.waypoints",
                    FileName = MissionRepo.Slug(name) + MissionRepo.Ext,
                    OverwritePrompt = true
                })
                {
                    if (d.ShowDialog(MainV2.instance) != DialogResult.OK)
                        return;
                    try
                    {
                        File.WriteAllText(d.FileName, text);
                        MissionResult("export", true, "Exported to " + d.FileName);
                    }
                    catch (Exception ex)
                    {
                        MissionResult("export", false, "Not exported: " + ex.Message);
                    }
                }
            });
        }
    }
}
