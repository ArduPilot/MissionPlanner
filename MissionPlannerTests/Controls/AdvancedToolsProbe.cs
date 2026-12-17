using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using MissionPlanner;
using MissionPlanner.Comms;
using MissionPlanner.GCSViews.ConfigurationView;
using MissionPlanner.Utilities;

namespace MissionPlannerTests.Controls
{
    // This probe also runs under Mono without a test runner. Call on an STA thread.
    internal static class AdvancedToolsProbe
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        private static T Field<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, Private).GetValue(owner);

        private static void Check(bool success, string name)
        {
            if (!success)
                throw new InvalidOperationException(name);
        }

        public static void Run()
        {
            var originalPort = MainV2.comPort;
            var originalOptOut = Tracking.OptOut;
            var originalCulture = CultureInfo.CurrentUICulture;
            using (var port = new MAVLinkInterface())
            {
                try
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
                    Tracking.OptOut = true;
                    MainV2.comPort = port;
                    ExerciseWindow(port);
                }
                finally
                {
                    MainV2.comPort = originalPort;
                    Tracking.OptOut = originalOptOut;
                    CultureInfo.CurrentUICulture = originalCulture;
                }
            }
        }

        private static void ExerciseWindow(MAVLinkInterface port)
        {
            using (var planner = new ConfigPlanner())
            using (var stream = new CommsInjection())
            using (var log = new BinaryReader(new MemoryStream()))
            {
                port.BaseStream = stream;
                port.sysidcurrent = 7;
                port.compidcurrent = 1;
                port.MAV.lastvalidpacket = DateTime.UtcNow.AddMinutes(-1);
                using (var window = (temp)typeof(temp).GetMethod("ShowAdvancedTools",
                    BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null))
                {
                    Application.DoEvents();
                    var check = Field<CheckBox>(planner, "chk_temp");
                    Check(check.Checked, "shortcut synchronises checkbox");
                    using (var late = new ConfigPlanner())
                        Check(Field<CheckBox>(late, "chk_temp").Checked, "planner opened after shortcut");
                    var buttons = Field<Panel>(window, "toolIndex").Controls.Cast<Panel>()
                        .SelectMany(panel => panel.Controls.OfType<Button>()).ToList();
                    var search = Field<TextBox>(window, "toolSearch");
                    search.Text = "rip all fw";
                    Check(buttons.Single(button => button.Visible).Text == "Archive Firmware Catalog", "legacy search");
                    search.Clear();
                    Check(buttons.All(button => button.Visible), "clearing search restores the catalog");
                    var proximity = buttons.Single(button => button.Text == "Proximity Display");
                    Action update = () => typeof(temp).GetMethod("UpdateVehicle", Private).Invoke(window, null);
                    var download = buttons.Single(button => button.Text == "Download Autopilot File");
                    var connection = Field<Label>(window, "connection");
                    Check(download.Enabled && connection.Text.Contains("no recent data"), "quiet link remains usable");
                    port.MAV.lastvalidpacket = DateTime.UtcNow;
                    update();
                    Check(download.Enabled && !connection.Text.Contains("no recent data"), "fresh link");
                    // A Linux display server need not have a window manager that supports minimising.
                    bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
                    if (windows)
                        window.WindowState = FormWindowState.Minimized;
                    else
                        window.Hide();
                    Application.DoEvents();
                    var timer = Field<System.ComponentModel.IContainer>(window, "advancedComponents")
                        .Components.OfType<Timer>().Single();
                    Check(!timer.Enabled, "polling stops when hidden or minimised");
                    port.MAV.lastvalidpacket = DateTime.UtcNow.AddMinutes(-1);
                    if (windows)
                        window.WindowState = FormWindowState.Normal;
                    else
                        window.Show();
                    Application.DoEvents();
                    Check(timer.Enabled && download.Enabled && connection.Text.Contains("no recent data"),
                        "restore refreshes the warning without disabling tools");
                    using (var graphics = window.CreateGraphics())
                        foreach (int width in new[] { 820, 1070, 1085, 1140 })
                        {
                            window.Width = width;
                            Application.DoEvents();
                            Check(buttons.All(b => graphics.MeasureString(b.Text, b.Font, b.Width).Height <= b.Height),
                                "painted titles fit at " + width);
                        }
                    stream.Close();
                    update();
                    Check(!download.Enabled, "closed link disables live tools");
                    port.logplaybackfile = log;
                    port.logreadmode = true;
                    port.lastlogread = DateTime.Now.AddYears(-1);
                    update();
                    Check(proximity.Enabled && !download.Enabled, "playback allows proximity and blocks live tools");
                    var status = new MAVLink.mavlink_sys_status_t
                    {
                        onboard_control_sensors_present = 0x80000001,
                        onboard_control_sensors_enabled = 1,
                        onboard_control_sensors_health = 1,
                        onboard_control_sensors_present_extended = 3,
                        onboard_control_sensors_enabled_extended = 3,
                        onboard_control_sensors_health_extended = 1
                    };
                    var bytes = new MAVLink.MavlinkParse().GenerateMAVLinkPacket20(
                        MAVLink.MAVLINK_MSG_ID.SYS_STATUS, status, false, 7, 1);
                    port.MAV.addPacket(new MAVLink.MAVLinkMessage(bytes, port.lastlogread));
                    Field<Button>(window, "statusButton").PerformClick();
                    var grid = Field<DataGridView>(window, "statusGrid");
                    var rows = grid.Rows.Cast<DataGridViewRow>().ToList();
                    DataGridViewRow Sensor(Enum sensor) => rows.Single(row => sensor.Equals(row.Tag));
                    var recovery = Sensor(MAVLink.MAV_SYS_STATUS_SENSOR_EXTENDED.MAV_SYS_STATUS_RECOVERY_SYSTEM);
                    var leak = Sensor(MAVLink.MAV_SYS_STATUS_SENSOR_EXTENDED.MAV_SYS_STATUS_SENSOR_LEAK);
                    Check(grid.Visible && recovery.Visible && leak.Visible &&
                        (string)recovery.Cells[3].Value == "Healthy" &&
                        (string)leak.Cells[3].Value == "Unhealthy", "independent extended fields");
                    Check((string)Sensor(MAVLink.MAV_SYS_STATUS_SENSOR.MAV_SYS_STATUS_AHRS).Cells[0].Value == "AHRS" &&
                        rows.All(row => !row.Cells[0].Value.ToString().Contains("_")), "readable sensor names");
                    port.logreadmode = false;
                    update();
                    Check(grid.Visible && proximity.Enabled && !download.Enabled, "pause retains recorded status");
                    port.logreadmode = true;
                    port.lastlogread = port.lastlogread.AddSeconds(-1);
                    update();
                    Check(!grid.Visible, "seek rejects future status");
                    port.lastlogread = port.lastlogread.AddMinutes(1);
                    update();
                    Check(!grid.Visible, "seek rejects expired status");
                    status.onboard_control_sensors_present = 1;
                    bytes = new MAVLink.MavlinkParse().GenerateMAVLinkPacket20(
                        MAVLink.MAVLINK_MSG_ID.SYS_STATUS, status, false, 7, 1);
                    port.MAV.addPacket(new MAVLink.MAVLinkMessage(bytes, port.lastlogread));
                    update();
                    Check(grid.Visible && rows.All(row => row.Visible == (row.Tag is MAVLink.MAV_SYS_STATUS_SENSOR)) &&
                        (string)Sensor(MAVLink.MAV_SYS_STATUS_SENSOR._3D_GYRO).Cells[3].Value == "Healthy",
                        "legacy status after seek");
                    window.Close();
                    Check(!check.Checked, "closing clears checkbox");
                    check.Checked = true;
                    Application.DoEvents();
                    Check(Application.OpenForms.OfType<temp>().Count() == 1, "checkbox opens one window");
                    check.Checked = false;
                    Check(!Application.OpenForms.OfType<temp>().Any(), "checkbox closes window");
                }
                port.logreadmode = false;
                port.logplaybackfile = null;
                port.BaseStream = null;
            }
        }
    }
}
