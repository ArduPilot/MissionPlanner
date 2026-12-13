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
        private IEnumerable<ToolRow> ToolRows => groups.SelectMany(group => group.Rows);

        private sealed class ToolGroup
        {
            public Panel Panel;
            public Label Heading;
            public LinkLabel Link;
            public bool HasMatches = true;
            public readonly List<ToolRow> Rows = new List<ToolRow>();
        }

        private sealed class ToolRow
        {
            public Tool Tool;
            public MyButton Button;
            public Label Description;
            public Label SectionHeading;
            public bool Matches = true;
            public int DividerY;
        }

        private sealed class ToolPanel : Panel
        {
            public bool KeepScrollOnFocus { get; set; }

            public ToolPanel()
            {
                DoubleBuffered = true;
            }

            protected override Point ScrollToControl(Control activeControl)
            {
                // A partially visible row must stay under the pointer as it receives focus.
                return KeepScrollOnFocus || MouseButtons != MouseButtons.None
                    ? DisplayRectangle.Location
                    : base.ScrollToControl(activeControl);
            }
        }

        private TextBox toolSearch;
        private FlowLayoutPanel groupLinks;
        private MyButton statusButton;
        private Label connection;
        private Label emptyMessage;
        private Label toolProgress;
        private ToolPanel toolScroll;
        private Panel toolIndex;
        private ToolTip toolDetails;
        private DataGridView statusGrid;
        private Font headingFont;
        private MAVLink.MAVLinkMessage displayedStatus;
        private bool showingStatus;
        private bool runningTool;
        private bool toolsHadLiveVehicle;
        private bool arrangingTools;
        private int savedToolScroll;

        internal static event Action<temp> AdvancedToolsOpened;
        internal static temp OpenAdvancedTools => Application.OpenForms.OfType<temp>().FirstOrDefault(form => !form.IsDisposed);

        internal static temp ShowAdvancedTools()
        {
            var window = OpenAdvancedTools;
            if (window == null)
            {
                window = new temp();
                window.Show();
                AdvancedToolsOpened?.Invoke(window);
            }
            else
            {
                if (window.WindowState == FormWindowState.Minimized)
                    window.WindowState = FormWindowState.Normal;
                window.Activate();
            }
            return window;
        }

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
            shell.SuspendLayout();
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

            toolScroll = new ToolPanel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
            toolIndex = new ToolPanel { Dock = DockStyle.Top, Margin = Padding.Empty };
            toolScroll.Controls.Add(toolIndex);
            toolDetails = new ToolTip(advancedComponents);
            toolsHadLiveVehicle = HasLiveVehicle();
            BuildToolIndex();
            toolScroll.ClientSizeChanged += (sender, args) => ArrangeToolGroups();

            var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            statusGrid = CreateStatusGrid();
            statusGrid.Hide();
            emptyMessage = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Padding = new Padding(12, 8, 12, 8),
                Visible = false
            };
            body.Controls.Add(emptyMessage);
            body.Controls.Add(toolScroll);
            body.Controls.Add(statusGrid);
            shell.Controls.Add(body, 0, 2);
            toolProgress = new Label
            {
                Dock = DockStyle.Fill, AutoSize = false, AutoEllipsis = true, Visible = false,
                MinimumSize = new Size(0, Font.Height + 4)
            };
            shell.Controls.Add(toolProgress, 0, 3);
            Controls.Add(shell);

            toolSearch.TextChanged += (sender, args) => ShowStatus(false, resetScroll: true);
            toolSearch.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Down || showingStatus)
                    return;
                var next = ToolRows.FirstOrDefault(row => row.Button.Visible && row.Button.Enabled)?.Button;
                if (next != null && next.Focus())
                    args.SuppressKeyPress = true;
            };
            var vehicleTimer = new Timer(advancedComponents) { Interval = 500 };
            vehicleTimer.Tick += (sender, args) => UpdateVehicle();
            void UpdatePolling()
            {
                bool poll = Visible && !Disposing && WindowState != FormWindowState.Minimized;
                if (poll == vehicleTimer.Enabled)
                    return;
                vehicleTimer.Enabled = poll;
                if (poll)
                    UpdateVehicle();
            }
            VisibleChanged += (sender, args) => UpdatePolling();
            Resize += (sender, args) => UpdatePolling();
            Shown += (sender, args) => toolSearch.Focus();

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
            UpdateVehicle();
            shell.ResumeLayout(false);
            ResumeLayout(true);
            ArrangeToolGroups();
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

        private void BuildToolIndex()
        {
            foreach (var category in BuildToolCatalog().GroupBy(tool => tool.Category))
            {
                var group = new ToolGroup
                {
                    Panel = new ToolPanel(),
                    Link = new LinkLabel
                    {
                        Text = category.Key, AutoSize = true, UseMnemonic = false, LinkBehavior = LinkBehavior.AlwaysUnderline,
                        Margin = new Padding(0, 2, 14, 2)
                    }
                };
                group.Link.LinkClicked += (sender, args) => JumpToGroup(group);
                groupLinks.Controls.Add(group.Link);
                groups.Add(group);

                group.Panel.SuspendLayout();
                group.Heading = AddToolHeading(group.Panel, category.Key, true);
                foreach (var section in category.GroupBy(tool => tool.Section))
                {
                    var sectionHeading = section.Key == null ? null : AddToolHeading(group.Panel, section.Key, false);
                    foreach (var tool in section)
                    {
                        bool available = toolsHadLiveVehicle || !tool.RequiresVehicle;
                        var button = new MyButton
                        {
                            Text = tool.Name, AccessibleName = tool.Name, Enabled = available, UseMnemonic = false
                        };
                        button.Click += (sender, args) => RunTool(tool, sender, args);
                        var description = new Label
                        {
                            UseMnemonic = false, Text = ToolDescription(tool, available),
                            TextAlign = ContentAlignment.MiddleLeft
                        };
                        group.Panel.Controls.Add(button);
                        group.Panel.Controls.Add(description);
                        group.Rows.Add(new ToolRow
                        {
                            Tool = tool, Button = button, Description = description, SectionHeading = sectionHeading
                        });
                    }
                }
                group.Panel.ResumeLayout(false);
                group.Panel.Paint += (sender, args) => PaintDescriptionDividers(group, args);
                toolIndex.Controls.Add(group.Panel);
            }
        }

        private Label AddToolHeading(Panel panel, string title, bool isGroup)
        {
            var heading = new Label
            {
                Text = title, UseMnemonic = false, Font = isGroup ? headingFont : Font,
                Padding = isGroup ? new Padding(6, 3, 6, 3) : new Padding(4, 3, 0, 0)
            };
            panel.Controls.Add(heading);
            return heading;
        }

        // Mono's WinForms lacks LogicalToDeviceUnits. Use the same DPI for spacing and text.
        private float toolScale = 1f;
        private int Pixels(int logical) => (int)Math.Round(logical * toolScale);

        private void ArrangeToolGroups()
        {
            if (arrangingTools || toolScroll.Width <= 0 || toolScroll.Height <= 0)
                return;

            int scrollY = -toolScroll.AutoScrollPosition.Y;
            var anchor = scrollY == 0 ? null : ToolRows.Where(row => row.Matches)
                .Where(row => RowTop(row) + row.Button.Height > scrollY).OrderBy(RowTop).FirstOrDefault();
            int anchorOffset = anchor == null ? 0 : RowTop(anchor) - scrollY;

            // Match MyButton's GDI+ DrawString wrapping without creating a window handle during startup.
            using (var graphics = IsHandleCreated ? CreateGraphics() : Graphics.FromHwnd(IntPtr.Zero))
            {
                toolScale = graphics.DpiX / 96f;
                arrangingTools = true;
                toolIndex.SuspendLayout();
                try
                {
                    var visibleGroups = groups.Where(group => group.HasMatches).ToList();
                    bool wide = toolScroll.Width >= Pixels(TwoColumnWidth) && visibleGroups.Count > 1;
                    int width = toolScroll.Width;
                    // Measure before positioning so the scrollbar never obscures the right column.
                    if (PlaceGroups(graphics, visibleGroups, wide, width, applyBounds: false) > toolScroll.Height)
                    {
                        int scrollbarWidth = toolScroll.Width - toolScroll.ClientSize.Width;
                        width = Math.Max(1, width - (scrollbarWidth > 0 ? scrollbarWidth : SystemInformation.VerticalScrollBarWidth));
                    }

                    toolIndex.Height = PlaceGroups(graphics, visibleGroups, wide, width, applyBounds: true);
                    if (anchor != null)
                        SetToolScroll(RowTop(anchor) - anchorOffset);
                }
                finally
                {
                    toolIndex.ResumeLayout(false);
                    arrangingTools = false;
                }
            }
        }

        private static int RowTop(ToolRow row)
        {
            return row.Button.Parent.Top + row.Button.Top;
        }

        private void SetToolScroll(int scrollY)
        {
            scrollY = Math.Max(0, scrollY);
            if (scrollY != -toolScroll.AutoScrollPosition.Y)
                toolScroll.AutoScrollPosition = new Point(0, scrollY);
        }

        private int PlaceGroups(Graphics graphics, List<ToolGroup> visibleGroups, bool wide, int width, bool applyBounds)
        {
            int gap = wide ? Pixels(14) : 0;
            int split = wide ? (visibleGroups.Count + 1) / 2 : visibleGroups.Count;
            int leftWidth = wide ? (width - gap) / 2 : width;
            int rightX = leftWidth + gap;
            int leftHeight = 0;
            int rightHeight = 0;
            for (int index = 0; index < visibleGroups.Count; index++)
            {
                var group = visibleGroups[index];
                bool onLeft = index < split;
                int columnWidth = onLeft ? leftWidth : width - rightX;
                int top = onLeft ? leftHeight : rightHeight;
                int groupHeight = PlaceGroupRows(graphics, group, columnWidth, applyBounds);
                if (applyBounds)
                    group.Panel.SetBounds(onLeft ? 0 : rightX, top, columnWidth, groupHeight);
                if (onLeft)
                    leftHeight += groupHeight + Pixels(8);
                else
                    rightHeight += groupHeight + Pixels(8);
            }

            return Math.Max(leftHeight, rightHeight);
        }

        private int PlaceGroupRows(Graphics graphics, ToolGroup group, int width, bool applyBounds)
        {
            int buttonColumn = Math.Min(Pixels(242), width * 38 / 100);
            int buttonX = Pixels(4);
            int buttonWidth = Math.Max(1, buttonColumn - Pixels(12));
            int descriptionX = buttonColumn + Pixels(3);
            int descriptionWidth = Math.Max(1, width - descriptionX - Pixels(8));
            int top = PlaceHeading(group.Heading, width, 0, applyBounds);
            Label previousSection = null;
            ToolRow previousRow = null;
            int previousDividerY = -1;

            if (applyBounds)
                group.Panel.SuspendLayout();
            try
            {
                foreach (var row in group.Rows)
                {
                    if (!row.Matches)
                        continue;

                    if (row.SectionHeading != previousSection && row.SectionHeading != null)
                        top = PlaceHeading(row.SectionHeading, width, top, applyBounds);
                    previousSection = row.SectionHeading;

                    var titleSize = graphics.MeasureString(row.Tool.Name, row.Button.Font, buttonWidth);
                    int buttonHeight = Math.Max(Pixels(ToolButtonHeight),
                        (int)Math.Ceiling(titleSize.Height) + Pixels(7));
                    int descriptionHeight = row.Description.GetPreferredSize(new Size(descriptionWidth, 0)).Height;
                    int rowHeight = Math.Max(buttonHeight + Pixels(2),
                        descriptionHeight + Pixels(4));

                    if (applyBounds)
                    {
                        row.Button.SetBounds(buttonX, top + (rowHeight - buttonHeight) / 2, buttonWidth, buttonHeight);
                        row.Description.SetBounds(descriptionX, top + (rowHeight - descriptionHeight) / 2,
                            descriptionWidth, descriptionHeight);
                        row.DividerY = -1;
                        if (previousRow != null)
                            previousRow.DividerY = previousDividerY;
                        previousRow = row;
                        previousDividerY = top + rowHeight - 1;
                    }
                    top += rowHeight;
                }
            }
            finally
            {
                if (applyBounds)
                    group.Panel.ResumeLayout(false);
            }
            if (applyBounds)
                group.Panel.Invalidate();
            return top;
        }

        private int PlaceHeading(Label heading, int width, int top, bool applyBounds)
        {
            int height = heading.GetPreferredSize(new Size(width, 0)).Height;
            if (applyBounds)
                heading.SetBounds(0, top, width, height);
            return top + height + Pixels(2);
        }

        private void PaintDescriptionDividers(ToolGroup group, PaintEventArgs args)
        {
            var color = SystemInformation.HighContrast ? ForeColor : Color.FromArgb(
                (BackColor.R * 5 + ForeColor.R) / 6,
                (BackColor.G * 5 + ForeColor.G) / 6,
                (BackColor.B * 5 + ForeColor.B) / 6);
            using (var brush = new SolidBrush(color))
            {
                foreach (var row in group.Rows)
                {
                    if (row.Matches && row.DividerY >= 0)
                        args.Graphics.FillRectangle(brush, row.Description.Left, row.DividerY,
                            group.Panel.Width - row.Description.Left - Pixels(6), 1);
                }
            }
        }

        private void JumpToGroup(ToolGroup group)
        {
            if (showingStatus)
                ShowStatus(false);
            SetToolScroll(group.Panel.Top);
        }

        private void ShowButtonFocus(MyButton button)
        {
            var outline = button.Outline;
            button.GotFocus += (sender, args) => button.Outline = ForeColor;
            button.LostFocus += (sender, args) => button.Outline = outline;
        }

        private void ShowStatus(bool show, bool resetScroll = false)
        {
            bool returningToTools = showingStatus && !show && !resetScroll;
            showingStatus = show;
            statusButton.Text = TextFor(show ? "BackToTools" : "Status");
            if (show)
            {
                savedToolScroll = -toolScroll.AutoScrollPosition.Y;
                toolScroll.Hide();
            }
            else
            {
                statusGrid.Hide();
                RefreshTools(resetScroll);
            }
            UpdateVehicle();
            if (returningToTools)
                SetToolScroll(savedToolScroll);
        }

        private void RefreshTools(bool resetScroll = true)
        {
            var terms = toolSearch.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            bool hasResults = false;
            foreach (var group in groups)
            {
                var matchingSections = new HashSet<Label>();
                foreach (var row in group.Rows)
                {
                    row.Matches = terms.All(row.Tool.Matches);
                    row.Button.Visible = row.Description.Visible = row.Matches;
                    if (row.Matches && row.SectionHeading != null)
                        matchingSections.Add(row.SectionHeading);
                }

                group.HasMatches = group.Rows.Any(row => row.Matches);
                group.Panel.Visible = group.Link.Enabled = group.HasMatches;
                foreach (var row in group.Rows)
                {
                    if (row.SectionHeading != null)
                        row.SectionHeading.Visible = matchingSections.Contains(row.SectionHeading);
                }
                hasResults |= group.HasMatches;
            }
            toolScroll.Visible = hasResults;
            ArrangeToolGroups();
            if (resetScroll)
                SetToolScroll(0);
            emptyMessage.Visible = !hasResults;
            emptyMessage.Text = TextFor("NoResults");
        }

        private static bool HasLiveVehicle()
        {
            var port = MainV2.comPort;
            return port?.BaseStream?.IsOpen == true && !port.logreadmode && IsReceiving(port.MAV);
        }

        private static bool IsReceiving(MAVState vehicle) =>
            vehicle?.sysid > 0 && DateTime.UtcNow - vehicle.lastvalidpacket <= VehicleStatusTimeout;

        private void UpdateToolAvailability()
        {
            bool connected = HasLiveVehicle();
            if (connected != toolsHadLiveVehicle)
            {
                foreach (var row in ToolRows)
                {
                    bool available = connected || !row.Tool.RequiresVehicle;
                    row.Button.Enabled = available;
                    row.Description.Text = ToolDescription(row.Tool, available);
                }
                toolsHadLiveVehicle = connected;
                ArrangeToolGroups();
            }

            foreach (var row in ToolRows.Where(row => row.Tool.Scope != null))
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

        private static string ToolDescription(Tool tool, bool available)
        {
            return available ? tool.Description : tool.Description + " \u00B7 " + TextFor("VehicleRequired");
        }

        private void RunTool(Tool tool, object sender, EventArgs args)
        {
            if (runningTool || (tool.RequiresVehicle && !HasLiveVehicle()))
                return;

            runningTool = true;
            toolScroll.KeepScrollOnFocus = true;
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
                    toolScroll.KeepScrollOnFocus = false;
                    UpdateToolAvailability();
                }
            }
        }

        private void ShowToolProgress(string message)
        {
            if (IsDisposed)
                return;
            int scrollY = -toolScroll.AutoScrollPosition.Y;
            toolProgress.Text = message;
            toolProgress.Show();
            SetToolScroll(scrollY);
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
