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
        private readonly IContainer advancedComponents = new Container();
        private List<Tool> toolCatalog;
        private TextBox toolSearch;
        private ListBox categoryList;
        private Label viewTitle;
        private Label connection;
        private Label emptyMessage;
        private Label actionContext;
        private DataGridView toolsGrid;
        private MyButton toolAction;
        private TableLayoutPanel actionBar;
        private DataGridView statusGrid;
        private Font headingFont;
        private MAVLink.MAVLinkMessage displayedStatus;
        private int currentCategory;
        private bool updatingCategories;
        private bool updatingRows;
        private bool runningTool;

        private void InitializeAdvancedTools()
        {
            SuspendLayout();
            Name = "temp";
            Text = TextFor("Title");
            AccessibleName = Text;
            ClientSize = new Size(930, 560);
            MinimumSize = new Size(690, 360);
            headingFont = new Font(Font.FontFamily, 11, FontStyle.Bold);
            toolCatalog = BuildToolCatalog();

            var shell = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 2,
                RowCount = 2
            };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 184));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, 0, 0, 14)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var searchLabel = new Label
            {
                Text = TextFor("Search"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0)
            };
            toolSearch = new TextBox { Dock = DockStyle.Fill, AccessibleName = searchLabel.Text, Margin = Padding.Empty };
            connection = new Label { AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(14, 0, 0, 0) };
            header.Controls.Add(searchLabel, 0, 0);
            header.Controls.Add(toolSearch, 1, 0);
            header.Controls.Add(connection, 2, 0);
            shell.Controls.Add(header, 0, 0);
            shell.SetColumnSpan(header, 2);

            categoryList = new ListBox
            {
                AccessibleName = TextFor("Categories"),
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                IntegralHeight = false,
                ItemHeight = 32,
                Margin = new Padding(0, 0, 14, 0)
            };
            categoryList.Items.AddRange(toolCatalog.Select(tool => tool.Category).Distinct().Cast<object>().ToArray());
            categoryList.Items.Add(TextFor("Status"));
            categoryList.SelectedIndex = currentCategory;
            categoryList.DrawItem += DrawCategory;
            categoryList.HandleCreated += (sender, args) => ResizeCategoryRows();
            categoryList.DpiChangedAfterParent += (sender, args) => ResizeCategoryRows();
            shell.Controls.Add(categoryList, 0, 1);

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            viewTitle = new Label { AutoSize = true, UseMnemonic = false, Font = headingFont, Margin = new Padding(0, 0, 0, 8) };
            content.Controls.Add(viewTitle, 0, 0);

            var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            toolsGrid = NewGrid(TextFor("Tool"));
            AddGridColumn(toolsGrid, "Tool", 34);
            AddGridColumn(toolsGrid, "Description", 66);
            AddGridColumn(toolsGrid, "Category", 25);
            toolsGrid.ColumnHeadersVisible = false;
            toolsGrid.SelectionChanged += (sender, args) =>
            {
                if (!updatingRows)
                    UpdateAction();
            };
            statusGrid = CreateStatusGrid();
            emptyMessage = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Padding = new Padding(12, 8, 12, 8)
            };
            body.Controls.Add(emptyMessage);
            body.Controls.Add(toolsGrid);
            body.Controls.Add(statusGrid);
            content.Controls.Add(body, 0, 1);

            actionBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 12, 0, 0)
            };
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionContext = new Label
            {
                Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 10, 0)
            };
            toolAction = new MyButton
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(112, 34),
                Padding = new Padding(12, 0, 12, 0),
                Margin = Padding.Empty
            };
            toolAction.Click += RunSelectedTool;
            actionBar.Controls.Add(actionContext, 0, 0);
            actionBar.Controls.Add(toolAction, 1, 0);
            content.Controls.Add(actionBar, 0, 2);
            shell.Controls.Add(content, 1, 1);
            Controls.Add(shell);

            toolSearch.TextChanged += (sender, args) => RefreshTools();
            toolSearch.KeyDown += (sender, args) =>
            {
                if (args.KeyCode == Keys.Down && toolsGrid.Visible)
                {
                    toolsGrid.Focus();
                    args.SuppressKeyPress = true;
                }
            };
            categoryList.SelectedIndexChanged += (sender, args) =>
            {
                if (updatingCategories || categoryList.SelectedIndex < 0)
                    return;
                currentCategory = categoryList.SelectedIndex;
                if (toolSearch.Text.Length > 0)
                    toolSearch.Clear();
                else
                    RefreshTools();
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
            var actionOutline = toolAction.Outline;
            toolAction.GotFocus += (sender, args) => toolAction.Outline = ForeColor;
            toolAction.LostFocus += (sender, args) => toolAction.Outline = actionOutline;
            categoryList.BackColor = BackColor;
            categoryList.ForeColor = ForeColor;
            if (!SystemInformation.HighContrast)
            {
                var surface = ThemeManager.ControlBGColor;
                var accent = ThemeManager.ButBG;
                var selectedSurface = Color.FromArgb(
                    (surface.R * 3 + accent.R) / 4, (surface.G * 3 + accent.G) / 4,
                    (surface.B * 3 + accent.B) / 4);
                toolsGrid.RowsDefaultCellStyle.SelectionBackColor = selectedSurface;
                toolsGrid.RowsDefaultCellStyle.SelectionForeColor = ForeColor;
            }
            // ThemeManager sets AutoScaleMode to None by default.
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            RefreshTools();
            ResumeLayout(true);
        }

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

        private void ResizeCategoryRows()
        {
            categoryList.ItemHeight = (int)Math.Round(32 * categoryList.DeviceDpi / 96d);
        }

        private void DrawCategory(object sender, DrawItemEventArgs args)
        {
            if (args.Index < 0)
                return;
            bool selected = (args.State & DrawItemState.Selected) != 0;
            bool highContrast = SystemInformation.HighContrast;
            var background = selected && !highContrast ? ThemeManager.ControlBGColor : args.BackColor;
            using (var brush = new SolidBrush(background))
                args.Graphics.FillRectangle(brush, args.Bounds);
            if (selected && !highContrast)
            {
                using (var brush = new SolidBrush(ThemeManager.ButBG))
                    args.Graphics.FillRectangle(brush, args.Bounds.X, args.Bounds.Y, 3, args.Bounds.Height);
            }
            var bounds = Rectangle.Inflate(args.Bounds, -8, 0);
            TextRenderer.DrawText(args.Graphics, categoryList.Items[args.Index].ToString(), categoryList.Font,
                bounds, highContrast ? args.ForeColor : categoryList.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            args.DrawFocusRectangle();
        }

        private bool IsStatusView => currentCategory == categoryList.Items.Count - 1 && string.IsNullOrWhiteSpace(toolSearch.Text);
        private Tool SelectedTool => toolsGrid.SelectedRows.Count == 0 ? null : toolsGrid.SelectedRows[0].Tag as Tool;

        private void RefreshTools()
        {
            var terms = toolSearch.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            bool searching = terms.Length > 0;
            updatingCategories = true;
            categoryList.SelectedIndex = searching ? -1 : currentCategory;
            updatingCategories = false;

            var category = categoryList.Items[currentCategory].ToString();
            viewTitle.Text = searching ? TextFor("Results") : category;
            var matches = searching
                ? toolCatalog.Where(tool => terms.All(tool.Matches)).ToList()
                : toolCatalog.Where(tool => tool.Category == category).ToList();
            bool showSection = !searching && matches.Any(tool => tool.Section != null);
            var grouping = toolsGrid.Columns["Category"];
            grouping.HeaderText = TextFor(showSection ? "Section" : "Category");
            grouping.Visible = searching || showSection;
            toolsGrid.ColumnHeadersVisible = grouping.Visible;

            updatingRows = true;
            toolsGrid.SuspendLayout();
            toolsGrid.Rows.Clear();
            foreach (var tool in matches)
            {
                var row = toolsGrid.Rows[toolsGrid.Rows.Add(tool.Name, tool.Description, searching ? tool.Category : tool.Section)];
                row.Tag = tool;
                row.Cells[0].Style.Font = headingFont;
            }
            if (toolsGrid.Rows.Count > 0)
                toolsGrid.CurrentCell = toolsGrid.Rows[0].Cells[0];
            toolsGrid.ResumeLayout();
            updatingRows = false;

            actionBar.Visible = !IsStatusView && matches.Count > 0;
            toolsGrid.Visible = !IsStatusView && matches.Count > 0;
            statusGrid.Visible = false;
            emptyMessage.Visible = IsStatusView || matches.Count == 0;
            emptyMessage.Text = IsStatusView ? TextFor("Waiting") : TextFor("NoResults");
            UpdateVehicle();
        }

        private static bool HasLiveVehicle()
        {
            var port = MainV2.comPort;
            return port?.BaseStream?.IsOpen == true && !port.logreadmode && port.MAV?.sysid > 0;
        }

        private void UpdateAction()
        {
            if (runningTool)
                return;
            var tool = SelectedTool;
            toolAction.Text = tool?.ActionText ?? TextFor("Open");
            bool needsConnection = tool?.RequiresVehicle == true && !HasLiveVehicle();
            toolAction.Enabled = tool != null && !needsConnection;
            actionContext.Text = needsConnection ? TextFor("VehicleRequired")
                : tool?.RequiresVehicle == true ? connection.Text : tool?.Scope?.Invoke() ?? string.Empty;
        }

        private void RunSelectedTool(object sender, EventArgs args)
        {
            var tool = SelectedTool;
            if (runningTool || tool == null || (tool.RequiresVehicle && !HasLiveVehicle()))
                return;

            runningTool = true;
            toolAction.Enabled = false;
            try
            {
                tool.Handler(sender, args);
            }
            finally
            {
                runningTool = false;
                if (!IsDisposed)
                    UpdateAction();
            }
        }

        private void ShowToolProgress(string message)
        {
            if (IsDisposed)
                return;
            actionContext.Text = message;
            actionContext.Refresh();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F))
            {
                toolSearch.Focus();
                toolSearch.SelectAll();
                return true;
            }
            if (keyData == Keys.Escape)
            {
                if (toolSearch.TextLength > 0)
                {
                    toolSearch.Clear();
                    toolSearch.Focus();
                }
                else
                {
                    Close();
                }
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
