#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using log4net;
using MissionPlanner.Controls;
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
    /// This walks a control tree, scaling bounds, fonts and the common size-bearing
    /// properties of each control it has not scaled before by MonoDpi.Scale. It is hooked
    /// into ThemeManager.ApplyThemeTo, which every screen, dialog and backstage page already
    /// passes through. MonoDpi decides whether it runs (never on Windows, at 96 DPI, or with
    /// MP_HIDPI=0).
    /// </summary>
    public static class MonoHiDpi
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(MonoHiDpi));

        /// <summary>Per-control record of what has been scaled.</summary>
        private sealed class State
        {
            /// <summary>
            /// False while the location is still in 96 DPI units: the control was scaled as a
            /// root before its parent was, so its position belongs to the parent's pass.
            /// </summary>
            public bool Placed;
        }

        private enum Pass
        {
            /// <summary>Scale everything, location included.</summary>
            Full,
            /// <summary>Scale everything but the location (root under an unscaled parent).</summary>
            KeepLocation,
            /// <summary>Already scaled; only the location is still unscaled.</summary>
            LocationOnly,
            /// <summary>
            /// Added at runtime to a parent scaled earlier. Code that adds controls usually
            /// starts from a scaled sibling (label8.Bottom) and steps by unscaled sizes
            /// (y += ax.Height), so scale each control's offset from the top-left of the
            /// controls added alongside it, and keep that corner where the code put it.
            /// </summary>
            Relative,
        }

        private struct Node
        {
            public Control Control;
            public Rectangle Bounds;
            public Pass Pass;
            public Point Origin;
        }

        private static readonly ConditionalWeakTable<Control, State> scaledControls =
            new ConditionalWeakTable<Control, State>();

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

            if (!MonoDpi.Active)
                return;

            try
            {
                float dpiScale = MonoDpi.Scale;
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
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
        /// Scale every control in the tree that has not been scaled yet. Safe to call
        /// repeatedly: a re-themed screen only scales the controls added since.
        /// </summary>
        public static void Apply(Control root)
        {
            if (root == null || !Active)
                return;

            // Snapshot first: resizing a parent moves anchored children, so every control's
            // original bounds must be read before anything changes.
            var nodes = new List<Node>();
            Collect(root, false, nodes);
            if (nodes.Count == 0)
                return;
            SetRelativeOrigins(nodes);

            root.SuspendLayout();
            try
            {
                foreach (var node in nodes)
                {
                    try
                    {
                        if (node.Pass == Pass.LocationOnly)
                            ScaleLocation(node.Control, node.Bounds);
                        else
                            ScaleControl(node.Control, node.Bounds, node.Pass, node.Origin);
                    }
                    catch (Exception ex)
                    {
                        log.Debug("HiDPI scale failed for " + node.Control.GetType().Name, ex);
                    }
                }
            }
            finally
            {
                root.ResumeLayout(true);
            }
        }

        /// <summary>Whether Apply has scaled this control.</summary>
        public static bool IsScaled(Control c)
        {
            State state;
            return c != null && scaledControls.TryGetValue(c, out state);
        }

        /// <summary>
        /// Decide what each control in the tree still needs. parentScaledNow: the parent is
        /// being scaled in this pass, so the control's location must scale with it.
        /// </summary>
        private static void Collect(Control c, bool parentScaledNow, List<Node> nodes)
        {
            bool scaledNow = false;
            State state;
            if (!scaledControls.TryGetValue(c, out state))
            {
                Pass pass;
                bool placed;
                if (parentScaledNow)
                {
                    pass = Pass.Full;
                    placed = true;
                }
                else if (c is Form || IsScaled(c.Parent))
                {
                    pass = Pass.Relative;
                    placed = true;
                }
                else
                {
                    // A root whose parent is not scaled yet: the parent's pass scales the
                    // location.
                    pass = Pass.KeepLocation;
                    placed = false;
                }
                scaledControls.Add(c, new State { Placed = placed });

                // BackstageView sizes its own menu and buttons for DPI.
                if (c is BackStageViewMenuPanel || c is BackstageViewButton)
                    return;

                nodes.Add(new Node { Control = c, Bounds = c.Bounds, Pass = pass });
                scaledNow = true;
            }
            else
            {
                if (c is BackStageViewMenuPanel || c is BackstageViewButton)
                    return;

                if (!state.Placed && parentScaledNow)
                {
                    // Scaled earlier as a root; its parent is being scaled now.
                    state.Placed = true;
                    nodes.Add(new Node { Control = c, Bounds = c.Bounds, Pass = Pass.LocationOnly });
                }
            }

            foreach (Control child in c.Controls)
                Collect(child, scaledNow, nodes);
        }

        /// <summary>
        /// Relative nodes added to the same parent share an origin: the top-left corner of
        /// their original bounds. A control added on its own keeps its location.
        /// </summary>
        private static void SetRelativeOrigins(List<Node> nodes)
        {
            var origins = new Dictionary<Control, Point>();
            foreach (var n in nodes)
            {
                if (n.Pass != Pass.Relative || n.Control.Parent == null)
                    continue;
                Point o;
                origins[n.Control.Parent] = origins.TryGetValue(n.Control.Parent, out o)
                    ? new Point(Math.Min(o.X, n.Bounds.X), Math.Min(o.Y, n.Bounds.Y))
                    : n.Bounds.Location;
            }
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.Pass != Pass.Relative)
                    continue;
                Point o;
                n.Origin = n.Control.Parent != null && origins.TryGetValue(n.Control.Parent, out o)
                    ? o : n.Bounds.Location;
                nodes[i] = n;
            }
        }

        private static void ScaleLocation(Control c, Rectangle original)
        {
            if (c.Dock == DockStyle.None)
                c.Location = new Point(S(original.X), S(original.Y));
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

        private static void ScaleControl(Control c, Rectangle original, Pass pass, Point origin)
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
                Point location;
                if (pass == Pass.Full)
                    location = new Point(S(original.X), S(original.Y));
                else if (pass == Pass.Relative)
                    location = new Point(origin.X + S(original.X - origin.X), origin.Y + S(original.Y - origin.Y));
                else
                    location = original.Location;
                c.Bounds = new Rectangle(location, S(original.Size));
            }

            if (c is CheckBox || c is RadioButton)
                ScaleGlyph((ButtonBase)c);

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
                // Styles with their own Font (the designer often sets one on the headers)
                // don't inherit the grid's scaled Font.
                ScaleStyleFont(grid.ColumnHeadersDefaultCellStyle);
                ScaleStyleFont(grid.RowHeadersDefaultCellStyle);
                ScaleStyleFont(grid.DefaultCellStyle);
                ScaleStyleFont(grid.RowsDefaultCellStyle);
                ScaleStyleFont(grid.AlternatingRowsDefaultCellStyle);
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    if (col.HasDefaultCellStyle)
                        ScaleStyleFont(col.DefaultCellStyle);
                    col.MinimumWidth = Math.Max(2, S(col.MinimumWidth));
                    col.Width = S(col.Width);
                }
                grid.RowTemplate.Height = S(grid.RowTemplate.Height);
                if (grid.ColumnHeadersHeightSizeMode != DataGridViewColumnHeadersHeightSizeMode.AutoSize)
                    grid.ColumnHeadersHeight = S(grid.ColumnHeadersHeight);

                // AutoSize headers keep the height measured for the old font under Mono, and
                // libgdiplus draws nothing for text that doesn't fit. Size them for the
                // scaled font the way the Label rule does.
                var headerFont = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
                int header = (int)Math.Ceiling(headerFont.Height * 1.4f) + S(4);
                if (grid.ColumnHeadersHeight < header)
                {
                    if (grid.ColumnHeadersHeightSizeMode == DataGridViewColumnHeadersHeightSizeMode.AutoSize)
                        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
                    grid.ColumnHeadersHeight = header;
                }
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

        private static void ScaleStyleFont(DataGridViewCellStyle style)
        {
            var font = style == null ? null : ScaledFont(style.Font);
            if (font != null)
                style.Font = font;
        }

        // Mono's theme draws the CheckBox/RadioButton glyph at a fixed 13px and lays the
        // text out after it (ThemeWin32Classic.CheckSize).
        private const int MonoGlyphSize = 13;

        private static ContentAlignment CheckAlign(ButtonBase b) =>
            b is CheckBox cb ? cb.CheckAlign : ((RadioButton)b).CheckAlign;

        /// <summary>
        /// Make room for a scaled glyph by widening the left padding, and paint it over
        /// Mono's 13px one.
        /// </summary>
        private static void ScaleGlyph(ButtonBase b)
        {
            var appearance = b is CheckBox cb ? cb.Appearance : ((RadioButton)b).Appearance;
            var align = CheckAlign(b);
            if (appearance != Appearance.Normal ||
                (align != ContentAlignment.MiddleLeft && align != ContentAlignment.TopLeft))
                return;

            int extra = S(MonoGlyphSize) - MonoGlyphSize;
            if (extra <= 0)
                return;

            var p = b.Padding;
            b.Padding = new Padding(p.Left + extra, p.Top, p.Right, p.Bottom);
            if (!b.AutoSize)
                b.Width += extra;

            // Text-less checkboxes (JoystickAxis' reverse box) are sized for the 13px glyph.
            int height = S(MonoGlyphSize) + p.Vertical;
            if (b.AutoSize)
                b.MinimumSize = new Size(b.MinimumSize.Width, Math.Max(b.MinimumSize.Height, height));
            else if (b.Height < height)
                b.Height = height;

            b.Paint += PaintGlyph;
        }

        private static void PaintGlyph(object sender, PaintEventArgs e)
        {
            var b = (ButtonBase)sender;
            int size = S(MonoGlyphSize);
            int left = b.Padding.Left - (size - MonoGlyphSize);
            int top = CheckAlign(b) == ContentAlignment.TopLeft
                ? b.Padding.Top
                : b.Padding.Top + (b.ClientSize.Height - b.Padding.Vertical - size) / 2;

            var back = b.BackColor;
            for (var parent = b.Parent; back.A < 255 && parent != null; parent = parent.Parent)
                back = parent.BackColor;
            using (var brush = new SolidBrush(back.A < 255 ? SystemColors.Control : back))
                e.Graphics.FillRectangle(brush, 0, 0, b.Padding.Left + MonoGlyphSize, b.Height);

            var state = ButtonState.Flat;
            if (!b.Enabled)
                state |= ButtonState.Inactive;
            var rect = new Rectangle(left, Math.Max(0, top), size, size);
            if (b is CheckBox check)
            {
                if (check.CheckState != CheckState.Unchecked)
                    state |= ButtonState.Checked;
                ControlPaint.DrawCheckBox(e.Graphics, rect, state);
            }
            else
            {
                // ControlPaint.DrawRadioButton's dot is hard to see at this size under Mono.
                var g = e.Graphics;
                var mode = g.SmoothingMode;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var circle = new Rectangle(rect.X, rect.Y, rect.Width - 2, rect.Height - 2);
                g.FillEllipse(b.Enabled ? Brushes.White : SystemBrushes.ControlLight, circle);
                using (var pen = new Pen(SystemColors.ControlDark, Math.Max(1f, layoutScale)))
                    g.DrawEllipse(pen, circle);
                if (((RadioButton)b).Checked)
                {
                    int inset = circle.Width / 4;
                    g.FillEllipse(b.Enabled ? Brushes.Black : SystemBrushes.ControlDark,
                        Rectangle.Inflate(circle, -inset, -inset));
                }
                g.SmoothingMode = mode;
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
