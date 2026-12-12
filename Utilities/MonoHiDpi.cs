#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using log4net;
using MissionPlanner.Controls.BackstageView;

namespace MissionPlanner.Utilities
{
    /// <summary>
    /// HiDPI support for Mono/X11.
    ///
    /// On Windows the manifest declares dpiAware=false, so the OS bitmap-scales the whole
    /// window and every form can (and does) set AutoScaleMode.None. Mono has no equivalent:
    /// layout stays at 96 DPI pixel sizes, and libgdiplus (Pango backend) lays text out at
    /// 96 DPI even though Graphics.DpiX reports Xft.dpi. On a 2x display everything renders
    /// at half size.
    ///
    /// This walks a control tree once, scaling bounds, fonts and the common size-bearing
    /// properties by DpiX/96. It is hooked into ThemeManager.ApplyThemeTo, which every
    /// screen, dialog and backstage page already passes through. It does nothing on
    /// Windows, at 96 DPI, or when MP_HIDPI=0.
    /// </summary>
    public static class MonoHiDpi
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(MonoHiDpi));

        private static readonly ConditionalWeakTable<Control, object> scaledControls =
            new ConditionalWeakTable<Control, object>();

        private static readonly ConditionalWeakTable<Font, object> scaledFonts =
            new ConditionalWeakTable<Font, object>();

        private static readonly object marker = new object();

        private static bool initialised;
        private static float layoutScale = 1f;
        private static float fontScale = 1f;

        /// <summary>Layout scale factor (DpiX / 96), 1 when inactive.</summary>
        public static float LayoutScale
        {
            get { Init(); return layoutScale; }
        }

        /// <summary>Font size multiplier needed for text to render at LayoutScale.</summary>
        public static float FontScale
        {
            get { Init(); return fontScale; }
        }

        public static bool Active => LayoutScale > 1f;

        private static void Init()
        {
            if (initialised)
                return;
            initialised = true;

            if (Type.GetType("Mono.Runtime") == null)
                return;
            if (Environment.GetEnvironmentVariable("MP_HIDPI") == "0")
                return;

            try
            {
                float dpiScale;
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpiScale = g.DpiX / 96f;

                    float forced;
                    var env = Environment.GetEnvironmentVariable("MP_HIDPI_SCALE");
                    if (!string.IsNullOrEmpty(env) && float.TryParse(env,
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out forced) && forced >= 1f)
                        dpiScale = forced;

                    if (dpiScale <= 1.05f)
                    {
                        Console.WriteLine("[HIDPI] DpiX={0}: scaling off", g.DpiX);
                        return;
                    }

                    // Does text honour DpiX? Compare a font's line height with the height
                    // Pango actually lays it out at.
                    using (var probe = new Font(FontFamily.GenericSansSerif, 20f, GraphicsUnit.Pixel))
                    {
                        float measured = g.MeasureString("Xg", probe).Height;
                        float ratio = measured > 0 ? probe.GetHeight(g) / measured : 1f;
                        float textStuckAt96 = g.DpiX / 96f;
                        // text stuck at 96 DPI: ratio ~ DpiX/96, so fonts need the full layout scale
                        // text honouring DpiX: ratio ~ 1, so fonts need only layout/(DpiX/96)
                        fontScale = ratio > 1f + (textStuckAt96 - 1f) / 2f
                            ? dpiScale
                            : dpiScale / Math.Max(1f, textStuckAt96);
                        layoutScale = dpiScale;

                        Console.WriteLine("[HIDPI] DpiX={0} LayoutScale={1} FontScale={2} (line/measured ratio {3:0.00})",
                            g.DpiX, layoutScale, fontScale, ratio);
                        log.InfoFormat("Mono HiDPI: DpiX={0} LayoutScale={1} FontScale={2} ratio={3:0.00}",
                            g.DpiX, layoutScale, fontScale, ratio);
                    }
                }
            }
            catch (Exception ex)
            {
                layoutScale = fontScale = 1f;
                log.Warn("Mono HiDPI detection failed, scaling off", ex);
            }
        }

        /// <summary>
        /// Scale a control tree once. Safe to call repeatedly: controls and fonts already
        /// scaled are skipped.
        /// </summary>
        public static void Apply(Control root)
        {
            if (root == null || !Active)
                return;

            object dummy;
            if (scaledControls.TryGetValue(root, out dummy))
                return;

            // Snapshot first: resizing a parent moves anchored children, so every control's
            // original bounds must be read before anything changes.
            var nodes = new List<KeyValuePair<Control, Rectangle>>();
            Collect(root, nodes);
            if (nodes.Count == 0)
                return;

            root.SuspendLayout();
            try
            {
                foreach (var node in nodes)
                {
                    try
                    {
                        ScaleControl(node.Key, node.Value, node.Key == root);
                    }
                    catch (Exception ex)
                    {
                        log.Debug("HiDPI scale failed for " + node.Key.GetType().Name, ex);
                    }
                }
            }
            finally
            {
                root.ResumeLayout(true);
            }
        }

        private static void Collect(Control c, List<KeyValuePair<Control, Rectangle>> nodes)
        {
            object dummy;
            if (scaledControls.TryGetValue(c, out dummy))
                return;
            scaledControls.Add(c, marker);

            // BackstageView sizes its own menu and buttons for DPI.
            if (c is BackStageViewMenuPanel || c is BackstageViewButton)
                return;

            nodes.Add(new KeyValuePair<Control, Rectangle>(c, c.Bounds));
            foreach (Control child in c.Controls)
                Collect(child, nodes);
        }

        private static int S(int v) => (int)Math.Round(v * layoutScale);
        private static Size S(Size v) => new Size(S(v.Width), S(v.Height));
        private static Padding S(Padding p) => new Padding(S(p.Left), S(p.Top), S(p.Right), S(p.Bottom));

        private static Font ScaledFont(Font f)
        {
            object dummy;
            if (f == null || scaledFonts.TryGetValue(f, out dummy))
                return null;
            var nf = new Font(f.FontFamily, f.Size * fontScale, f.Style, f.Unit, f.GdiCharSet, f.GdiVerticalFont);
            scaledFonts.Add(nf, marker);
            return nf;
        }

        private static void ScaleControl(Control c, Rectangle original, bool isRoot)
        {
            // Font. A child with an ambient font returns its (already scaled) parent's Font
            // object, which is in scaledFonts, so it is skipped and keeps inheriting.
            var font = ScaledFont(c.Font);
            if (font != null)
                c.Font = font;

            c.Margin = S(c.Margin);
            c.Padding = S(c.Padding);

            if (c.MaximumSize != Size.Empty)
                c.MaximumSize = S(c.MaximumSize);
            if (c.MinimumSize != Size.Empty)
                c.MinimumSize = S(c.MinimumSize);

            if (c is Form form)
            {
                ScaleForm(form);
            }
            else if (c.Dock != DockStyle.Fill)
            {
                // The root keeps its position in a parent that was not scaled with it.
                var location = isRoot && c.Parent != null ? original.Location
                    : new Point(S(original.X), S(original.Y));
                c.Bounds = new Rectangle(location, S(original.Size));
            }

            // With libgdiplus pinned at 96 DPI, Mono draws a fixed-height Label's text line
            // whole or not at all: a box shorter than the rendered line is left blank
            // (measured: 16.5pt, Font.Height 30, PreferredHeight 34, blank at 30px, drawn at
            // 40px). Designs sized for a 13px Windows line hit that. Leave headroom.
            if (!c.AutoSize && (c is Label || c is CheckBox || c is RadioButton) && c.Dock == DockStyle.None)
            {
                int line = Math.Max((int)Math.Ceiling(c.Font.Height * 1.4f), c.PreferredSize.Height + S(3))
                           + c.Padding.Vertical;
                if (c.Height < line)
                    c.Height = line;
            }

            if (c is ScrollableControl sc && sc.AutoScrollMinSize != Size.Empty)
                sc.AutoScrollMinSize = S(sc.AutoScrollMinSize);

            if (c is SplitContainer split)
            {
                split.Panel1MinSize = S(split.Panel1MinSize);
                split.Panel2MinSize = S(split.Panel2MinSize);
                split.SplitterWidth = Math.Max(1, S(split.SplitterWidth));
                split.SplitterDistance = S(split.SplitterDistance);
            }
            else if (c is ToolStrip strip)
            {
                strip.ImageScalingSize = S(strip.ImageScalingSize);
                foreach (ToolStripItem item in strip.Items)
                    ScaleToolStripItem(item);
            }
            else if (c is TabControl tabs)
            {
                if (tabs.SizeMode == TabSizeMode.Fixed)
                    tabs.ItemSize = S(tabs.ItemSize);
                tabs.Padding = new Point(S(tabs.Padding.X), S(tabs.Padding.Y));
            }
            else if (c is TableLayoutPanel table)
            {
                foreach (ColumnStyle cs in table.ColumnStyles)
                    if (cs.SizeType == SizeType.Absolute)
                        cs.Width = cs.Width * layoutScale;
                foreach (RowStyle rs in table.RowStyles)
                    if (rs.SizeType == SizeType.Absolute)
                        rs.Height = rs.Height * layoutScale;
            }
            else if (c is DataGridView grid)
            {
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    col.MinimumWidth = Math.Max(2, S(col.MinimumWidth));
                    col.Width = S(col.Width);
                }
                grid.RowTemplate.Height = S(grid.RowTemplate.Height);
                if (grid.ColumnHeadersHeightSizeMode != DataGridViewColumnHeadersHeightSizeMode.AutoSize)
                    grid.ColumnHeadersHeight = S(grid.ColumnHeadersHeight);
                if (grid.RowHeadersWidthSizeMode == DataGridViewRowHeadersWidthSizeMode.EnableResizing ||
                    grid.RowHeadersWidthSizeMode == DataGridViewRowHeadersWidthSizeMode.DisableResizing)
                    grid.RowHeadersWidth = Math.Max(4, S(grid.RowHeadersWidth));
            }
            else if (c is ListView list)
            {
                foreach (ColumnHeader col in list.Columns)
                    if (col.Width > 0)
                        col.Width = S(col.Width);
            }
        }

        private static void ScaleToolStripItem(ToolStripItem item)
        {
            var font = ScaledFont(item.Font);
            if (font != null && item.Owner != null && !ReferenceEquals(item.Font, item.Owner.Font))
                item.Font = font;
            item.Margin = S(item.Margin);
            item.Padding = S(item.Padding);
            if (!item.AutoSize)
                item.Size = S(item.Size);
            if (item is ToolStripDropDownItem dd)
                foreach (ToolStripItem sub in dd.DropDownItems)
                    ScaleToolStripItem(sub);
        }

        private static void ScaleForm(Form form)
        {
            if (form.WindowState == FormWindowState.Maximized)
                return;
            var area = Screen.FromControl(form).WorkingArea;
            var size = S(form.ClientSize);
            form.ClientSize = new Size(Math.Min(size.Width, area.Width), Math.Min(size.Height, area.Height));
        }
    }
}
#endif
