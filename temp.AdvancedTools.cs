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
        private const int TwoColumnWidth = 1020;
        private const int ToolButtonHeight = 24;
        private readonly IContainer advancedComponents = new Container();
        private readonly List<ToolGroup> groups = new List<ToolGroup>();
        private IEnumerable<(Tool Tool, MyButton Button, Label Description)> ToolRows =>
            groups.SelectMany(group => group.Rows);

        private sealed class ToolGroup
        {
            public TableLayoutPanel Layout;
            public Label Heading;
            public LinkLabel Link;
            public int MeasuredWidth;
            public readonly List<(Tool Tool, MyButton Button, Label Description)> Rows =
                new List<(Tool, MyButton, Label)>();
            public readonly List<(Label Heading, IEnumerable<Tool> Tools)> Sections =
                new List<(Label, IEnumerable<Tool>)>();
        }
        private TextBox toolSearch;
        private FlowLayoutPanel groupLinks;
        private MyButton statusButton;
        private Label connection;
        private Label emptyMessage;
        private Label toolProgress;
        private Panel toolScroll;
        private TableLayoutPanel toolIndex;
        private TableLayoutPanel leftColumn;
        private TableLayoutPanel rightColumn;
        private ToolTip toolDetails;
        private DataGridView statusGrid;
        private Font headingFont;
        private MAVLink.MAVLinkMessage displayedStatus;
        private bool showingStatus;
        private bool runningTool;
        private int columnSplit = -1;

        private void InitializeAdvancedTools()
        {
            SuspendLayout();
            Name = "temp";
            Text = TextFor("Title");
            AccessibleName = Text;
            ClientSize = new Size(1120, 560);
            MinimumSize = new Size(690, 360);
            headingFont = new Font(Font.FontFamily, 11, FontStyle.Bold);

            var shell = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 4
            };
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            shell.Controls.Add(CreateToolbar(), 0, 0);
            groupLinks = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 0, 0, 8)
            };
            shell.Controls.Add(groupLinks, 0, 1);

            toolScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
            toolIndex = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, Margin = Padding.Empty
            };
            toolIndex.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolIndex.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 0));
            leftColumn = CreateToolColumn();
            rightColumn = CreateToolColumn();
            leftColumn.SizeChanged += (sender, args) => ConstrainGroupWidths(leftColumn);
            rightColumn.SizeChanged += (sender, args) => ConstrainGroupWidths(rightColumn);
            toolIndex.Controls.Add(leftColumn, 0, 0);
            toolIndex.Controls.Add(rightColumn, 1, 0);
            toolScroll.Controls.Add(toolIndex);
            toolDetails = new ToolTip(advancedComponents);
            BuildToolIndex();
            toolScroll.SizeChanged += (sender, args) => ArrangeToolColumns();
            toolScroll.DpiChangedAfterParent += (sender, args) => ArrangeToolColumns();

            var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            statusGrid = CreateStatusGrid();
            emptyMessage = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Padding = new Padding(12, 8, 12, 8)
            };
            body.Controls.Add(emptyMessage);
            body.Controls.Add(toolScroll);
            body.Controls.Add(statusGrid);
            shell.Controls.Add(body, 0, 2);
            toolProgress = new Label { Dock = DockStyle.Fill, AutoSize = true, Visible = false };
            shell.Controls.Add(toolProgress, 0, 3);
            Controls.Add(shell);

            toolSearch.TextChanged += (sender, args) => ShowStatus(false, resetScroll: true);
            toolSearch.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Down || showingStatus)
                    return;
                var next = ToolRows.FirstOrDefault(row => row.Button.Visible && row.Button.Enabled).Button;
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

            ArrangeToolColumns();
            ThemeManager.ApplyThemeTo(this);
            foreach (var group in groups)
            {
                group.Heading.BackColor = ThemeManager.ControlBGColor;
                group.Link.LinkColor = ForeColor;
                group.Link.ActiveLinkColor = ForeColor;
                group.Link.DisabledLinkColor = SystemColors.GrayText;
            }
            foreach (var row in ToolRows)
            {
                row.Button.TextColorNotEnabled = ForeColor;
                ShowButtonFocus(row.Button);
            }
            ShowButtonFocus(statusButton);

            // ThemeManager sets AutoScaleMode to None by default.
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ArrangeToolColumns();
            RefreshTools();
            UpdateVehicle();
            ResumeLayout(true);
        }

        private TableLayoutPanel CreateToolbar()
        {
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new Padding(0, 0, 0, 5)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var searchLabel = new Label
            {
                Text = TextFor("Search"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0)
            };
            toolSearch = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, AccessibleName = searchLabel.Text };
            statusButton = new MyButton
            {
                Text = TextFor("Status"), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(90, 27), Padding = new Padding(7, 0, 7, 0), Anchor = AnchorStyles.Left
            };
            statusButton.Click += (sender, args) => ShowStatus(!showingStatus);
            connection = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(9, 0, 0, 0) };
            header.Controls.Add(searchLabel, 0, 0);
            header.Controls.Add(toolSearch, 1, 0);
            header.Controls.Add(statusButton, 2, 0);
            header.Controls.Add(connection, 3, 0);
            return header;
        }

        private static TableLayoutPanel CreateToolColumn()
        {
            return new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, Margin = Padding.Empty
            };
        }

        private void BuildToolIndex()
        {
            foreach (var category in BuildToolCatalog().GroupBy(tool => tool.Category))
            {
                var group = new ToolGroup
                {
                    Layout = new TableLayoutPanel
                    {
                        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                        ColumnCount = 2, Margin = new Padding(0, 0, 0, 8)
                    },
                    Link = new LinkLabel
                    {
                        Text = category.Key, AutoSize = true, UseMnemonic = false, LinkBehavior = LinkBehavior.AlwaysUnderline,
                        Margin = new Padding(0, 2, 14, 2)
                    }
                };
                group.Layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
                group.Layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                group.Link.LinkClicked += (sender, args) => JumpToGroup(group);
                groupLinks.Controls.Add(group.Link);
                groups.Add(group);

                group.Layout.SuspendLayout();
                group.Heading = AddToolHeading(group.Layout, category.Key, true);
                foreach (var section in category.GroupBy(tool => tool.Section))
                {
                    if (section.Key != null)
                        group.Sections.Add((AddToolHeading(group.Layout, section.Key, false), section));

                    foreach (var tool in section)
                    {
                        var button = new MyButton
                        {
                            Text = tool.Name, AccessibleName = tool.Name, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                            MinimumSize = new Size(0, ToolButtonHeight), Margin = new Padding(4, 1, 8, 1)
                        };
                        button.Click += (sender, args) => RunTool(tool, sender, args);
                        var description = new Label
                        {
                            AutoSize = true, UseMnemonic = false, Text = tool.Description,
                            Anchor = AnchorStyles.Left, Margin = new Padding(3, 2, 6, 2)
                        };
                        int row = group.Layout.RowCount++;
                        group.Layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                        group.Layout.Controls.Add(button, 0, row);
                        group.Layout.Controls.Add(description, 1, row);
                        group.Rows.Add((tool, button, description));
                    }
                }
                group.Layout.ResumeLayout(false);
                group.Layout.CellPaint += (sender, args) => PaintDescriptionDivider(group, args);
                group.Layout.SizeChanged += (sender, args) => FitToolRows(group);
                group.Layout.DpiChangedAfterParent += (sender, args) =>
                {
                    group.MeasuredWidth = 0;
                    FitToolRows(group);
                };
            }
        }

        private void PaintDescriptionDivider(ToolGroup group, TableLayoutCellPaintEventArgs args)
        {
            if (args.Column != 1 || !(group.Layout.GetControlFromPosition(0, args.Row) is MyButton) ||
                !(group.Layout.GetControlFromPosition(1, args.Row) is Label description) ||
                !description.Visible || description == group.Rows.LastOrDefault(row => row.Description.Visible).Description)
                return;

            var color = SystemInformation.HighContrast ? ForeColor : Color.FromArgb(
                (BackColor.R * 5 + ForeColor.R) / 6,
                (BackColor.G * 5 + ForeColor.G) / 6,
                (BackColor.B * 5 + ForeColor.B) / 6);
            var cell = args.CellBounds;
            using (var brush = new SolidBrush(color))
                args.Graphics.FillRectangle(brush, cell.Left + description.Margin.Left, cell.Bottom - 1,
                    cell.Width - description.Margin.Horizontal, 1);
        }

        private Label AddToolHeading(TableLayoutPanel layout, string title, bool isGroup)
        {
            var heading = new Label
            {
                Text = title, AutoSize = true, UseMnemonic = false, Dock = DockStyle.Fill,
                Font = isGroup ? headingFont : Font,
                Margin = new Padding(0, 0, 0, 2),
                Padding = isGroup ? new Padding(6, 3, 6, 3) : new Padding(4, 3, 0, 0)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(heading, 0, layout.RowCount++);
            layout.SetColumnSpan(heading, 2);
            return heading;
        }

        private void ArrangeToolColumns()
        {
            var visibleGroups = groups.Where(group => group.Link.Enabled).ToList();
            bool wide = toolScroll.Width >= LogicalToDeviceUnits(TwoColumnWidth) && visibleGroups.Count > 1;
            int split = wide ? groups.IndexOf(visibleGroups[(visibleGroups.Count + 1) / 2]) : groups.Count;
            if (split == columnSplit)
                return;
            columnSplit = split;

            toolIndex.SuspendLayout();
            leftColumn.SuspendLayout();
            rightColumn.SuspendLayout();
            leftColumn.Controls.Clear();
            rightColumn.Controls.Clear();
            toolIndex.ColumnStyles[0].Width = wide ? 50 : 100;
            toolIndex.ColumnStyles[1].Width = wide ? 50 : 0;
            leftColumn.Margin = new Padding(0, 0, wide ? LogicalToDeviceUnits(7) : 0, 0);
            rightColumn.Margin = new Padding(wide ? LogicalToDeviceUnits(7) : 0, 0, 0, 0);
            rightColumn.Visible = wide;

            // Keep the catalog order down each column and the groups intact.
            for (int index = 0; index < groups.Count; index++)
            {
                var column = wide && index >= split ? rightColumn : leftColumn;
                column.Controls.Add(groups[index].Layout, 0, column.Controls.Count);
            }

            rightColumn.ResumeLayout(true);
            leftColumn.ResumeLayout(true);
            toolIndex.ResumeLayout(true);
            ConstrainGroupWidths(leftColumn);
            ConstrainGroupWidths(rightColumn);
            foreach (var group in groups)
                FitToolRows(group);
        }

        private static void ConstrainGroupWidths(TableLayoutPanel column)
        {
            int width = column.ClientSize.Width;
            if (width <= 0)
                return;

            // The preferred width of an autosized child can exceed its table cell after reflow.
            column.SuspendLayout();
            foreach (Control group in column.Controls)
            {
                if (group.MaximumSize.Width != width)
                    group.MaximumSize = new Size(width, 0);
            }
            column.ResumeLayout(true);
        }

        private void FitToolRows(ToolGroup group)
        {
            var layout = group.Layout;
            int width = layout.ClientSize.Width;
            if (width <= 0 || width == group.MeasuredWidth)
                return;
            group.MeasuredWidth = width;
            int buttonColumn = Math.Min(LogicalToDeviceUnits(242), width * 38 / 100);
            int minHeight = LogicalToDeviceUnits(ToolButtonHeight);
            layout.SuspendLayout();
            layout.ColumnStyles[0].Width = buttonColumn;
            foreach (var row in group.Rows)
            {
                row.Description.MaximumSize = new Size(Math.Max(1, width - buttonColumn - row.Description.Margin.Horizontal - 2), 0);
                int textWidth = Math.Max(1, buttonColumn - row.Button.Margin.Horizontal - LogicalToDeviceUnits(12));
                var size = TextRenderer.MeasureText(row.Tool.Name, row.Button.Font, new Size(textWidth, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                row.Button.Height = Math.Max(minHeight, size.Height + LogicalToDeviceUnits(7));
            }
            layout.ResumeLayout(true);
        }

        private void JumpToGroup(ToolGroup group)
        {
            if (showingStatus)
                ShowStatus(false);
            int headingY = toolScroll.PointToClient(group.Heading.PointToScreen(Point.Empty)).Y;
            toolScroll.AutoScrollPosition = new Point(0, headingY - toolScroll.AutoScrollPosition.Y);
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
                toolScroll.Hide();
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
            var matches = new HashSet<Tool>(ToolRows.Select(row => row.Tool).Where(tool => terms.All(tool.Matches)));
            toolIndex.SuspendLayout();
            foreach (var group in groups)
            {
                group.Layout.SuspendLayout();
                bool hasMatch = group.Rows.Any(row => matches.Contains(row.Tool));
                group.Layout.Visible = hasMatch;
                group.Link.Enabled = hasMatch;
                foreach (var section in group.Sections)
                    section.Heading.Visible = section.Tools.Any(matches.Contains);
                foreach (var row in group.Rows)
                    row.Button.Visible = row.Description.Visible = matches.Contains(row.Tool);
                group.Layout.ResumeLayout(true);
                group.Layout.Invalidate();
            }
            toolIndex.ResumeLayout(true);
            toolScroll.Visible = matches.Count > 0;
            ArrangeToolColumns();
            if (resetScroll)
                toolScroll.AutoScrollPosition = Point.Empty;
            emptyMessage.Visible = matches.Count == 0;
            emptyMessage.Text = TextFor("NoResults");
        }

        private static bool HasLiveVehicle()
        {
            var port = MainV2.comPort;
            return port?.BaseStream?.IsOpen == true && !port.logreadmode && port.MAV?.sysid > 0;
        }

        private void UpdateToolAvailability()
        {
            bool connected = HasLiveVehicle();
            foreach (var row in ToolRows)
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
