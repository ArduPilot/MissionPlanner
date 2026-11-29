#if !LIB
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms;

namespace MissionPlanner
{
    partial class temp
    {
        private static readonly ComponentResourceManager ToolResources = new ComponentResourceManager(typeof(temp));
        private static readonly CultureInfo English = CultureInfo.InvariantCulture;

        private sealed class Tool
        {
            public string Category { get; }
            public string Section { get; }
            public string Name { get; }
            public string Description { get; }
            public string LegacyName { get; }
            public string TranslatedLegacyName { get; }
            public string ActionText { get; }
            public EventHandler Handler { get; }
            public bool RequiresVehicle { get; }
            public Func<string> Scope { get; }

            public Tool(string category, string id, EventHandler handler, string action, bool requiresVehicle,
                string section, Func<string> scope)
            {
                Category = TextFor("Category." + category);
                Section = section == null ? null : TextFor("Section." + section);
                LegacyName = ToolResources.GetString(id + ".Text", English);
                TranslatedLegacyName = ToolResources.GetString(id + ".Text");
                var nameKey = "Advanced.Tool." + id + ".Name";
                Name = ToolResources.GetString(nameKey);
                if (Name == ToolResources.GetString(nameKey, English) && TranslatedLegacyName != LegacyName)
                    Name = TranslatedLegacyName;
                Description = TextFor("Tool." + id + ".Description");
                ActionText = TextFor(action);
                Handler = handler;
                RequiresVehicle = requiresVehicle;
                Scope = scope;
            }

            public bool Matches(string term)
            {
                var comparison = CultureInfo.CurrentCulture.CompareInfo;
                return Contains(comparison, Name, term) || Contains(comparison, Description, term) ||
                       Contains(comparison, LegacyName, term) || Contains(comparison, TranslatedLegacyName, term) ||
                       Contains(comparison, Category, term) || Contains(comparison, Section, term);
            }

            private static bool Contains(CompareInfo comparison, string value, string term)
            {
                return value != null && comparison.IndexOf(value, term,
                    CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
            }
        }

        private static string TextFor(string key)
        {
            return ToolResources.GetString("Advanced." + key);
        }

        private List<Tool> BuildToolCatalog()
        {
            var catalog = new List<Tool>();
            void Add(string category, string id, EventHandler handler, string action,
                bool requiresVehicle = false, string section = null, Func<string> scope = null)
            {
                catalog.Add(new Tool(category, id, handler, action, requiresVehicle, section, scope));
            }

            // Diagnostics
            Add("Diagnostics", "but_mavinspector", but_mavinspector_Click, "OpenInspector");
            Add("Diagnostics", "button3", button3_Click, "Open");
            Add("Diagnostics", "but_proximity", but_proximity_Click, "Open", true);
            Add("Diagnostics", "but_optflowcalib", but_optflowcalib_Click, "Open", true);
            Add("Diagnostics", "but_hwids", but_hwids_Click, "EnterIds");
            Add("Diagnostics", "but_td", but_td_Click, "ChoosePath", true);
            Add("Diagnostics", "but_gimbaltest", but_gimbaltest_Click, "RunTest", true);

            // Logs & Analysis
            Add("Logs", "butlogindex", butlogindex_Click, "Open");
            Add("Logs", "BUT_sorttlogs", BUT_sorttlogs_Click, "ChooseFolder");
            Add("Logs", "but_sortlogs", but_sortlogs_Click, "SortLogs", scope: () => Utilities.Settings.Instance.LogDir);
            Add("Logs", "but_remotedflogger", but_remotedflogger_Click, "StartLogging", true);
            Add("Logs", "but_logdlscp", but_logdlscp_Click, "Open");
            Add("Logs", "but_anonlog", but_anonlog_Click, "ChooseLog");
            Add("Logs", "myButton1", myButton1_Click_2, "ChooseLog");
            Add("Logs", "but_gpsinj", but_gpsinj_Click, "ChooseLog");
            Add("Logs", "BUT_fft", BUT_fft_Click, "Open");
            Add("Logs", "but_maplogs", but_maplogs_Click, "ChooseFolder");
            Add("Logs", "but_dashware", but_dashware_Click, "ChooseLog");

            // Maps & Terrain
            Add("Maps", "BUT_georefimage", BUT_georefimage_Click, "Open");
            Add("Maps", "BUT_shptopoly", BUT_shptopoly_Click, "ChooseFile");
            Add("Maps", "but_GDAL", but_GDAL_Click, "ChooseFolder");
            Add("Maps", "but_dem", but_dem_Click, "Open");
            Add("Maps", "but_3dmap", but_3dmap_Click, "Open");
            Add("Maps", "BUT_geinjection", BUT_geinjection_Click, "ChooseFolder");
            Add("Maps", "BUT_clearcustommaps", BUT_clearcustommaps_Click, "DeleteTiles");
            Add("Maps", "but_agemapdata", but_agemapdata_Click, "DeleteTiles");

            // Telemetry & Connections
            Add("Telemetry", "BUT_movingbase", BUT_movingbase_Click, "Open");
            Add("Telemetry", "BUT_outputnmea", BUT_outputnmea_Click, "Open");
            Add("Telemetry", "BUT_outputMD", myButton1_Click, "Open");
            Add("Telemetry", "BUT_outputMavlink", BUT_outputMavlink_Click, "Open");
            Add("Telemetry", "but_mavserialport", but_mavserialport_Click, "ToggleBridge");
            Add("Telemetry", "BUT_CoT", BUT_CoT_Click, "Open");
            Add("Telemetry", "but_messageinterval", but_messageinterval_Click, "Open", true);
            Add("Telemetry", "but_signkey", but_signkey_Click, "Open");

            // Video & Overlays
            Add("Video", "but_osdvideo", but_osdvideo_Click, "Open");
            Add("Video", "myButton_vlc", myButton_vlc_Click, "EnterUrl");

            // Vehicle Maintenance
            Add("Maintenance", "but_blupdate", but_blupdate_Click, "Upgrade", true);
            Add("Maintenance", "but_reboot", but_reboot_Click, "Reboot", true);
            Add("Maintenance", "but_dfumode", but_dfumode_Click, "EnterDfu", true);
            Add("Maintenance", "but_paramrestore", but_paramrestore_Click, "ChooseParamFile", true);
            Add("Maintenance", "BUT_forcecal_accel", BUT_forcecal_accel_Click, "MarkCalibrated", true);
            Add("Maintenance", "BUT_forcecal_mag", BUT_forcecal_mag_Click, "MarkCalibrated", true);
            Add("Maintenance", "BUT_QNH", BUT_QNH_Click, "EnterPressure", true);
            Add("Maintenance", "but_acbarohight", but_acbarohight_Click, "Adjust", true);
            Add("Maintenance", "BUT_magfit2", BUT_magfit2_Click, "ChooseLog");
            Add("Maintenance", "but_apjtool", but_signfw_Click, "ChooseApj");
            Add("Maintenance", "but_getfw", but_getfw_Click, "Download",
                scope: () => System.IO.Path.Combine(Utilities.Settings.GetDataDirectory(), "History"));
            Add("Maintenance", "but_driverclean", BUT_driverclean_Click, "RemoveDrivers");

            // Flight & Swarm
            Add("Flight", "BUT_follow_me", BUT_follow_me_Click, "Open", false, "Controllers");
            Add("Flight", "BUT_swarm", BUT_swarm_Click, "Open", false, "Controllers");
            Add("Flight", "BUT_followleader", BUT_followleader_Click, "Open", false, "Controllers");
            Add("Flight", "but_trimble", but_trimble_Click, "Open", false, "Controllers");
            Add("Flight", "but_followswarm", but_followswarm_Click, "Open", false, "Controllers");
            Add("Flight", "but_armandtakeoff", but_armandtakeoff_Click, "ArmTakeOff", true, "Direct");
            Add("Flight", "but_disablearmswitch", but_disablearmswitch_Click, "ToggleSafety", true, "Direct");

            // Developer & Bench
            Add("Development", "but_hexmavlink", but_hexmavlink_Click, "EnterPacket", false, "Development");
            Add("Development", "but_packetbytes", but_packetbytes_Click, "EnterPacket", false, "Development");
            Add("Development", "but_sitl_comb", but_sitl_comb_Click, "Start", false, "Development");
            Add("Development", "but_structtest", but_structtest_Click, "RunTest", false, "Development");
            Add("Development", "BUT_paramgen", BUT_paramgen_Click, "Regenerate", false, "Development");
            Add("Development", "BUT_lang_edit", BUT_lang_edit_Click, "Open", false, "Development");
            Add("Development", "but_ManageCMDList", but_ManageCMDList_Click, "Open", false, "Development");
            Add("Development", "but_lockup", but_lockup_Click, "RunTest", true, "Bench");

            return catalog;
        }
    }
}
#endif
