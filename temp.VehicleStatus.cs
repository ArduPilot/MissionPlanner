#if !LIB
using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace MissionPlanner
{
    partial class temp
    {
        private static readonly TimeSpan VehicleStatusTimeout = TimeSpan.FromSeconds(10);

        private static DataGridView NewGrid(string accessibleName)
        {
            return new DataGridView
            {
                AccessibleName = accessibleName,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AllowUserToResizeColumns = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                StandardTab = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                ScrollBars = ScrollBars.Vertical,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                CellBorderStyle = DataGridViewCellBorderStyle.None,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    WrapMode = DataGridViewTriState.True,
                    Padding = new Padding(10, 6, 10, 6)
                }
            };
        }

        private static void AddGridColumn(DataGridView grid, string key, float weight)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = key,
                HeaderText = TextFor(key),
                FillWeight = weight,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }

        private static string SensorName(string enumName)
        {
            var label = TextFor("Sensor." + enumName);
            if (label != null)
                return label;

            var words = enumName.Replace("MAV_SYS_STATUS_SENSOR_", "").Replace("MAV_SYS_STATUS_", "")
                .Replace('_', ' ').Trim().ToLowerInvariant();
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words);
        }

        private DataGridView CreateStatusGrid()
        {
            var grid = NewGrid(TextFor("Status"));
            AddGridColumn(grid, "System", 42);
            AddGridColumn(grid, "Present", 18);
            AddGridColumn(grid, "Enabled", 18);
            AddGridColumn(grid, "Health", 22);

            foreach (MAVLink.MAV_SYS_STATUS_SENSOR sensor in Enum.GetValues(typeof(MAVLink.MAV_SYS_STATUS_SENSOR)))
            {
                if (sensor == MAVLink.MAV_SYS_STATUS_SENSOR.MAV_SYS_STATUS_EXTENSION_USED)
                    continue;

                int index = grid.Rows.Add(SensorName(sensor.ToString()));
                grid.Rows[index].Tag = sensor;
            }

            foreach (MAVLink.MAV_SYS_STATUS_SENSOR_EXTENDED sensor in
                Enum.GetValues(typeof(MAVLink.MAV_SYS_STATUS_SENSOR_EXTENDED)))
            {
                int index = grid.Rows.Add(SensorName(sensor.ToString()));
                grid.Rows[index].Tag = sensor;
            }

            return grid;
        }

        private void UpdateVehicle()
        {
            var port = MainV2.comPort;
            bool open = port?.BaseStream?.IsOpen == true;
            bool playback = port?.logreadmode == true || (!open && port?.logplaybackfile != null);
            var vehicle = playback || open ? port.MAV : null;
            if (vehicle?.sysid == 0)
                vehicle = null;
            bool stale = !playback && vehicle != null && !IsReceiving(vehicle);
            var connectionKey = playback ? (port.logreadmode ? "ReplayStatus" : "PlaybackStopped")
                : stale ? "Stale" : "Connected";
            connection.Text = vehicle == null ? TextFor("Disconnected")
                : string.Format(TextFor(connectionKey), vehicle.sysid, vehicle.compid);

            if (!showingStatus)
            {
                UpdateToolAvailability();
                return;
            }

            var packet = stale ? null : vehicle?.getPacketLast((uint)MAVLink.MAVLINK_MSG_ID.SYS_STATUS);
            if (packet != null)
            {
                // Playback timestamps use the log clock, which can pause or move backwards.
                var now = playback ? port.lastlogread : DateTime.UtcNow;
                if (packet.rxtime > now || now - packet.rxtime > VehicleStatusTimeout)
                    packet = null;
            }

            var status = packet?.data as MAVLink.mavlink_sys_status_t?;
            if (!status.HasValue)
            {
                statusGrid.Hide();
                emptyMessage.Text = TextFor(vehicle == null ? "Disconnected" : "Waiting");
                emptyMessage.Show();
                displayedStatus = null;
                return;
            }

            if (!ReferenceEquals(displayedStatus, packet))
            {
                UpdateStatusRows(status.Value);
                displayedStatus = packet;
            }
            emptyMessage.Hide();
            statusGrid.Show();
        }

        private void UpdateStatusRows(MAVLink.mavlink_sys_status_t status)
        {
            var unknown = TextFor("Unknown");
            var presentText = TextFor("Present");
            var absentText = TextFor("Absent");
            var enabledText = TextFor("Enabled");
            var disabledText = TextFor("Disabled");
            var healthyText = TextFor("Healthy");
            var faultText = TextFor("Fault");
            var background = statusGrid.RowsDefaultCellStyle.BackColor;
            var faultColor = background.GetBrightness() < 0.5f ? Color.LightSalmon : Color.DarkRed;

            bool hasExtensions = (status.onboard_control_sensors_present &
                (uint)MAVLink.MAV_SYS_STATUS_SENSOR.MAV_SYS_STATUS_EXTENSION_USED) != 0;
            foreach (DataGridViewRow row in statusGrid.Rows)
            {
                bool extended = row.Tag is MAVLink.MAV_SYS_STATUS_SENSOR_EXTENDED;
                if (extended)
                {
                    row.Visible = hasExtensions;
                    if (!hasExtensions)
                        continue;
                }
                uint mask = (uint)row.Tag;
                bool present = ((extended ? status.onboard_control_sensors_present_extended : status.onboard_control_sensors_present) & mask) != 0;
                bool enabled = ((extended ? status.onboard_control_sensors_enabled_extended : status.onboard_control_sensors_enabled) & mask) != 0;
                bool healthy = ((extended ? status.onboard_control_sensors_health_extended : status.onboard_control_sensors_health) & mask) != 0;
                bool reportHealth = present && enabled;
                row.Cells[1].Value = present ? presentText : absentText;
                row.Cells[2].Value = enabled ? enabledText : present ? disabledText : unknown;
                row.Cells[3].Value = reportHealth ? (healthy ? healthyText : faultText) : unknown;
                row.Cells[3].Style.ForeColor = reportHealth && !healthy && !SystemInformation.HighContrast
                    ? faultColor : Color.Empty;
            }
        }
    }
}
#endif
