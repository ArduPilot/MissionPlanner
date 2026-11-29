#if !LIB
using MissionPlanner.Controls;
using MissionPlanner.Utilities;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MissionPlanner
{
    partial class temp
    {
        private const int ToolColumnPercent = 32;
        private readonly IContainer advancedComponents = new Container();
        private readonly List<(Tool Tool, MyButton Button, Label Description)> toolRows =
            new List<(Tool, MyButton, Label)>();
        private readonly List<(Label Heading, IEnumerable<Tool> Tools)> headings =
            new List<(Label, IEnumerable<Tool>)>();
        private readonly Dictionary<string, Label> groupHeadings = new Dictionary<string, Label>();
        private TextBox toolSearch;
        private ComboBox groupJump;
        private MyButton statusButton;
        private Label connection;
        private Label emptyMessage;
        private Label toolProgress;
        private Panel toolScroll;
        private TableLayoutPanel toolIndex;
        private ToolTip toolDetails;
        private DataGridView statusGrid;
        private Font headingFont;
        private MAVLink.MAVLinkMessage displayedStatus;
        private bool showingStatus;
        private bool runningTool;
        private int columnLayoutWidth;

        private void InitializeAdvancedTools()
        {
            SuspendLayout();
            Name = "temp";
            Text = TextFor("Title");
            AccessibleName = Text;
            ClientSize = new Size(930, 560);
            MinimumSize = new Size(690, 360);
            headingFont = new Font(Font.FontFamily, 11, FontStyle.Bold);

            var shell = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 3
            };
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            shell.Controls.Add(CreateToolbar(), 0, 0);

            toolScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
            toolIndex = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, Margin = Padding.Empty
            };
            toolIndex.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, ToolColumnPercent));
            toolIndex.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100 - ToolColumnPercent));
            toolScroll.Controls.Add(toolIndex);
            toolDetails = new ToolTip(advancedComponents);
            toolIndex.SuspendLayout();
            BuildToolIndex();
            toolIndex.ResumeLayout(false);
            toolIndex.SizeChanged += (sender, args) => FitToolRows();
            toolIndex.DpiChangedAfterParent += (sender, args) =>
            {
                columnLayoutWidth = 0;
                FitToolRows();
            };

            var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            statusGrid = CreateStatusGrid();
            emptyMessage = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Padding = new Padding(12, 8, 12, 8)
            };
            body.Controls.Add(emptyMessage);
            body.Controls.Add(toolScroll);
            body.Controls.Add(statusGrid);
            shell.Controls.Add(body, 0, 1);
            toolProgress = new Label { Dock = DockStyle.Fill, AutoSize = true, Visible = false };
            shell.Controls.Add(toolProgress, 0, 2);
            Controls.Add(shell);

            toolSearch.TextChanged += (sender, args) => ShowStatus(false, resetScroll: true);
            toolSearch.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Down || showingStatus)
                    return;
                var next = toolRows.FirstOrDefault(row => row.Button.Visible && row.Button.Enabled).Button;
                if (next != null && next.Focus())
                    args.SuppressKeyPress = true;
            };
            var vehicleTimer = new Timer(advancedComponents) { Interval = 500 };
            vehicleTimer.Tick += (sender, args) => UpdateVehicle();
            Shown += (sender, args) =>
            {
                toolSearch.Focus();
                UpdateVehicle();
                vehicleTimer.Start();
            };

            ThemeManager.ApplyThemeTo(this);
            groupJump.BackColor = ThemeManager.BGColorTextBox;
            groupJump.ForeColor = ForeColor;
            foreach (var heading in groupHeadings.Values)
                heading.BackColor = ThemeManager.ControlBGColor;
            foreach (var row in toolRows)
            {
                row.Button.TextColorNotEnabled = ForeColor;
                ShowButtonFocus(row.Button);
            }
            ShowButtonFocus(statusButton);

            // ThemeManager sets AutoScaleMode to None by default.
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            RefreshTools();
            UpdateVehicle();
            ResumeLayout(true);
        }

        private TableLayoutPanel CreateToolbar()
        {
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, Margin = new Padding(0, 0, 0, 12)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var searchLabel = new Label
            {
                Text = TextFor("Search"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0)
            };
            toolSearch = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, AccessibleName = searchLabel.Text };
            groupJump = new ComboBox
            {
                AccessibleName = TextFor("JumpToGroup"), DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left, Width = 155, FlatStyle = FlatStyle.Flat, Margin = new Padding(8, 3, 8, 3)
            };
            groupJump.Items.Add(TextFor("JumpToGroup"));
            groupJump.SelectedIndex = 0;
            groupJump.SelectionChangeCommitted += (sender, args) =>
            {
                var group = groupJump.SelectedItem as string;
                groupJump.SelectedIndex = 0;
                if (group != null && groupHeadings.TryGetValue(group, out var heading))
                    toolScroll.AutoScrollPosition = new Point(0, heading.Top);
            };
            statusButton = new MyButton
            {
                Text = TextFor("Status"), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(90, 27), Padding = new Padding(7, 0, 7, 0), Anchor = AnchorStyles.Left
            };
            statusButton.Click += (sender, args) => ShowStatus(!showingStatus);
            connection = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(9, 0, 0, 0) };
            header.Controls.Add(searchLabel, 0, 0);
            header.Controls.Add(toolSearch, 1, 0);
            header.Controls.Add(groupJump, 2, 0);
            header.Controls.Add(statusButton, 3, 0);
            header.Controls.Add(connection, 4, 0);
            return header;
        }

        private void BuildToolIndex()
        {
            foreach (var group in BuildToolCatalog().GroupBy(tool => tool.Category))
            {
                var heading = AddToolHeading(group.Key, group, true);
                groupHeadings.Add(group.Key, heading);
                groupJump.Items.Add(group.Key);

                foreach (var section in group.GroupBy(tool => tool.Section))
                {
                    if (section.Key != null)
                        AddToolHeading(section.Key, section, false);

                    foreach (var tool in section)
                    {
                        var button = new MyButton
                        {
                            Text = tool.Name, AccessibleName = tool.Name, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                            MinimumSize = new Size(0, 28), Margin = new Padding(6, 3, 10, 3)
                        };
                        button.Click += (sender, args) => RunTool(tool, sender, args);
                        var description = new Label
                        {
                            AutoSize = true, UseMnemonic = false, Text = tool.Description,
                            Anchor = AnchorStyles.Left, Margin = new Padding(6, 4, 14, 4)
                        };
                        int row = toolIndex.RowCount++;
                        toolIndex.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                        toolIndex.Controls.Add(button, 0, row);
                        toolIndex.Controls.Add(description, 1, row);
                        toolRows.Add((tool, button, description));
                    }
                }
            }
        }

        private Label AddToolHeading(string title, IEnumerable<Tool> tools, bool isGroup)
        {
            var heading = new Label
            {
                Text = title, AutoSize = true, UseMnemonic = false, Dock = DockStyle.Fill,
                Font = isGroup ? headingFont : Font,
                Margin = new Padding(0, isGroup && toolIndex.RowCount > 0 ? 12 : 0, 0, 4),
                Padding = isGroup ? new Padding(7, 5, 7, 5) : new Padding(6, 5, 0, 0)
            };
            toolIndex.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            toolIndex.Controls.Add(heading, 0, toolIndex.RowCount++);
            toolIndex.SetColumnSpan(heading, 2);
            headings.Add((heading, tools));
            return heading;
        }

        private void FitToolRows()
        {
            int width = toolIndex.ClientSize.Width;
            if (width <= 0 || width == columnLayoutWidth)
                return;
            columnLayoutWidth = width;
            int buttonColumn = width * ToolColumnPercent / 100;
            int minHeight = LogicalToDeviceUnits(28);
            toolIndex.SuspendLayout();
            foreach (var row in toolRows)
            {
                row.Description.MaximumSize = new Size(Math.Max(1, width - buttonColumn - row.Description.Margin.Horizontal - 2), 0);
                int textWidth = Math.Max(1, buttonColumn - row.Button.Margin.Horizontal - LogicalToDeviceUnits(20));
                var size = TextRenderer.MeasureText(row.Tool.Name, row.Button.Font, new Size(textWidth, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                row.Button.Height = Math.Max(minHeight, size.Height + LogicalToDeviceUnits(10));
            }
            toolIndex.ResumeLayout(true);
        }

        private void ShowButtonFocus(MyButton button)
        {
            var outline = button.Outline;
            button.GotFocus += (sender, args) => button.Outline = ForeColor;
            button.LostFocus += (sender, args) => button.Outline = outline;
        }

        private void ShowStatus(bool show, bool resetScroll = false)
        {
            showingStatus = show;
            statusButton.Text = TextFor(show ? "BackToTools" : "Status");
            if (show)
            {
                toolScroll.Hide();
                groupJump.Enabled = false;
            }
            else
            {
                statusGrid.Hide();
                RefreshTools(resetScroll);
            }
            UpdateVehicle();
        }

        private void RefreshTools(bool resetScroll = true)
        {
            var terms = toolSearch.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var matches = new HashSet<Tool>(toolRows.Select(row => row.Tool).Where(tool => terms.All(tool.Matches)));
            toolIndex.SuspendLayout();
            foreach (var group in headings)
                group.Heading.Visible = group.Tools.Any(matches.Contains);
            foreach (var row in toolRows)
                row.Button.Visible = row.Description.Visible = matches.Contains(row.Tool);
            toolIndex.ResumeLayout(true);
            if (resetScroll)
                toolScroll.AutoScrollPosition = Point.Empty;

            groupJump.Enabled = terms.Length == 0;
            toolScroll.Visible = matches.Count > 0;
            emptyMessage.Visible = matches.Count == 0;
            emptyMessage.Text = TextFor("NoResults");
            FitToolRows();
        }

        private static bool HasLiveVehicle()
        {
            var port = MainV2.comPort;
            return port?.BaseStream?.IsOpen == true && !port.logreadmode && port.MAV?.sysid > 0;
        }

        private void UpdateToolAvailability()
        {
            bool connected = HasLiveVehicle();
            foreach (var row in toolRows)
            {
                bool available = connected || !row.Tool.RequiresVehicle;
                row.Button.Enabled = !runningTool && available;
                row.Description.Text = available ? row.Tool.Description
                    : row.Tool.Description + " · " + TextFor("VehicleRequired");
                if (row.Tool.Scope != null)
                {
                    var scope = row.Tool.Scope();
                    if (toolDetails.GetToolTip(row.Description) != scope)
                    {
                        toolDetails.SetToolTip(row.Description, scope);
                        toolDetails.SetToolTip(row.Button, scope);
                        row.Button.AccessibleDescription = scope;
                    }
                }
            }
        }

        private void RunTool(Tool tool, object sender, EventArgs args)
        {
            if (runningTool || (tool.RequiresVehicle && !HasLiveVehicle()))
                return;

            runningTool = true;
            UpdateToolAvailability();
            try
            {
                tool.Handler(sender, args);
            }
            finally
            {
                runningTool = false;
                if (!IsDisposed)
                {
                    toolProgress.Hide();
                    UpdateToolAvailability();
                }
            }
        }

        private void ShowToolProgress(string message)
        {
            if (IsDisposed)
                return;
            toolProgress.Text = message;
            toolProgress.Show();
            toolProgress.Refresh();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F))
            {
                if (showingStatus)
                    ShowStatus(false);
                toolSearch.Focus();
                toolSearch.SelectAll();
                return true;
            }
            if (keyData == Keys.Escape)
            {
                if (showingStatus)
                    ShowStatus(false);
                else if (toolSearch.TextLength > 0)
                    toolSearch.Clear();
                else
                {
                    Close();
                    return true;
                }
                toolSearch.Focus();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                advancedComponents.Dispose();
            base.Dispose(disposing);
            if (disposing)
                headingFont?.Dispose();
        }
    }
}
#endif
