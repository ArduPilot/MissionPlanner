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

                var enumName = sensor.ToString();
                var name = TextFor("Sensor." + enumName) ??
                    CultureInfo.InvariantCulture.TextInfo.ToTitleCase(enumName.Replace("MAV_SYS_STATUS_", "")
                        .Replace('_', ' ').Trim().ToLowerInvariant());
                int index = grid.Rows.Add(name);
                grid.Rows[index].Tag = (uint)sensor;
            }

            return grid;
        }

        private void UpdateVehicle()
        {
            var port = MainV2.comPort;
            bool playback = port?.logreadmode == true;
            var vehicle = playback || port?.BaseStream?.IsOpen == true ? port.MAV : null;
            if (vehicle?.sysid == 0)
                vehicle = null;
            connection.Text = vehicle == null ? TextFor("Disconnected")
                : string.Format(TextFor(playback ? "ReplayStatus" : "Connected"), vehicle.sysid, vehicle.compid);

            if (!showingStatus)
            {
                UpdateToolAvailability();
                return;
            }

            var packet = vehicle?.getPacketLast((uint)MAVLink.MAVLINK_MSG_ID.SYS_STATUS);
            if (!playback && packet != null && DateTime.UtcNow - packet.rxtime > VehicleStatusTimeout)
                packet = null;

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

            foreach (DataGridViewRow row in statusGrid.Rows)
            {
                uint mask = (uint)row.Tag;
                bool present = (status.onboard_control_sensors_present & mask) != 0;
                bool enabled = (status.onboard_control_sensors_enabled & mask) != 0;
                bool healthy = (status.onboard_control_sensors_health & mask) != 0;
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
