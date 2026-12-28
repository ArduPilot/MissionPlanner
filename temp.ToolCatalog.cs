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
            public EventHandler Handler { get; }
            public bool RequiresVehicle { get; }
            public Func<string> Scope { get; }

            public Tool(string category, string id, EventHandler handler, bool requiresVehicle,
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

        // Desktop builds use this catalog. Keep tool registrations in sync with
        // temp.Designer.cs, which supplies the original form for LIB builds.
        private List<Tool> BuildToolCatalog()
        {
            var catalog = new List<Tool>();
            void Add(string category, string id, EventHandler handler,
                bool requiresVehicle = false, string section = null, Func<string> scope = null)
            {
                catalog.Add(new Tool(category, id, handler, requiresVehicle, section, scope));
            }

            // Diagnostics
            Add("Diagnostics", "but_mavinspector", but_mavinspector_Click);
            Add("Diagnostics", "button3", button3_Click);
            Add("Diagnostics", "but_proximity", but_proximity_Click);
            Add("Diagnostics", "but_optflowcalib", but_optflowcalib_Click, true);
            Add("Diagnostics", "but_hwids", but_hwids_Click);
            Add("Diagnostics", "but_td", but_td_Click, true);
            Add("Diagnostics", "but_gimbaltest", but_gimbaltest_Click, true);

            // Logs & Analysis
            Add("Logs", "butlogindex", butlogindex_Click);
            Add("Logs", "BUT_sorttlogs", BUT_sorttlogs_Click);
            Add("Logs", "but_sortlogs", but_sortlogs_Click, scope: () =>
            {
                var directory = Utilities.Settings.Instance["logdirectory"];
                // The tooltip only needs the path. The log action creates the directory if needed.
                return string.IsNullOrEmpty(directory)
                    ? System.IO.Path.Combine(Utilities.Settings.GetUserDataDirectory(), "logs")
                    : directory;
            });
            Add("Logs", "but_remotedflogger", but_remotedflogger_Click, true);
            Add("Logs", "but_logdlscp", but_logdlscp_Click);
            Add("Logs", "but_anonlog", but_anonlog_Click);
            Add("Logs", "myButton1", myButton1_Click_2);
            Add("Logs", "but_gpsinj", but_gpsinj_Click);
            Add("Logs", "BUT_fft", BUT_fft_Click);
            Add("Logs", "but_maplogs", but_maplogs_Click);
            Add("Logs", "but_dashware", but_dashware_Click);

            // Maps & Terrain
            Add("Maps", "BUT_georefimage", BUT_georefimage_Click);
            Add("Maps", "BUT_shptopoly", BUT_shptopoly_Click);
            Add("Maps", "but_GDAL", but_GDAL_Click);
            Add("Maps", "but_dem", but_dem_Click);
            Add("Maps", "but_3dmap", but_3dmap_Click);
            Add("Maps", "BUT_geinjection", BUT_geinjection_Click);
            Add("Maps", "BUT_clearcustommaps", BUT_clearcustommaps_Click);
            Add("Maps", "but_agemapdata", but_agemapdata_Click);

            // Telemetry & Connections
            Add("Telemetry", "BUT_movingbase", BUT_movingbase_Click);
            Add("Telemetry", "BUT_outputnmea", BUT_outputnmea_Click);
            Add("Telemetry", "BUT_outputMD", myButton1_Click);
            Add("Telemetry", "BUT_outputMavlink", BUT_outputMavlink_Click);
            Add("Telemetry", "but_mavserialport", but_mavserialport_Click);
            Add("Telemetry", "BUT_CoT", BUT_CoT_Click);
            Add("Telemetry", "but_messageinterval", but_messageinterval_Click, true);
            Add("Telemetry", "but_signkey", but_signkey_Click);

            // Video & Overlays
            Add("Video", "but_osdvideo", but_osdvideo_Click);
            Add("Video", "myButton_vlc", myButton_vlc_Click);

            // Vehicle Maintenance
            Add("Maintenance", "but_blupdate", but_blupdate_Click, true);
            Add("Maintenance", "but_reboot", but_reboot_Click, true);
            Add("Maintenance", "but_dfumode", but_dfumode_Click, true);
            Add("Maintenance", "but_paramrestore", but_paramrestore_Click, true);
            Add("Maintenance", "BUT_forcecal_accel", BUT_forcecal_accel_Click, true);
            Add("Maintenance", "BUT_forcecal_mag", BUT_forcecal_mag_Click, true);
            Add("Maintenance", "BUT_QNH", BUT_QNH_Click, true);
            Add("Maintenance", "but_acbarohight", but_acbarohight_Click, true);
            Add("Maintenance", "BUT_magfit2", BUT_magfit2_Click);
            Add("Maintenance", "but_apjtool", but_signfw_Click);
            Add("Maintenance", "but_getfw", but_getfw_Click,
                scope: () => System.IO.Path.Combine(Utilities.Settings.GetDataDirectory(), "History"));
            Add("Maintenance", "but_driverclean", BUT_driverclean_Click);

            // Flight & Swarm
            Add("Flight", "BUT_follow_me", BUT_follow_me_Click, false, "Controllers");
            Add("Flight", "BUT_swarm", BUT_swarm_Click, false, "Controllers");
            Add("Flight", "BUT_followleader", BUT_followleader_Click, false, "Controllers");
            Add("Flight", "but_trimble", but_trimble_Click, false, "Controllers");
            Add("Flight", "but_followswarm", but_followswarm_Click, false, "Controllers");
            Add("Flight", "but_armandtakeoff", but_armandtakeoff_Click, true, "Direct");
            Add("Flight", "but_disablearmswitch", but_disablearmswitch_Click, true, "Direct");

            // Developer & Bench
            Add("Development", "but_hexmavlink", but_hexmavlink_Click, false, "Development");
            Add("Development", "but_packetbytes", but_packetbytes_Click, false, "Development");
            Add("Development", "but_sitl_comb", but_sitl_comb_Click, false, "Development");
            Add("Development", "but_structtest", but_structtest_Click, false, "Development");
            Add("Development", "BUT_paramgen", BUT_paramgen_Click, false, "Development");
            Add("Development", "BUT_lang_edit", BUT_lang_edit_Click, false, "Development");
            Add("Development", "but_ManageCMDList", but_ManageCMDList_Click, false, "Development");
            Add("Development", "but_lockup", but_lockup_Click, true, "Bench");

            return catalog;
        }
    }
}
#endif
