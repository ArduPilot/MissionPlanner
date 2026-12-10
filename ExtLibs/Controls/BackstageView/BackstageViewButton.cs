using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MissionPlanner.Controls.BackstageView
{
    public class BackstageViewButton : Control
    {
        private bool _isSelected;

        internal Color ContentPageColor = Color.Gray;
        internal Color PencilBorderColor = Color.White;
        internal Color SelectedTextColor = Color.White;
        internal Color UnSelectedTextColor = Color.Gray;
        internal Color HighlightColor1 = SystemColors.Highlight;
        internal Color HighlightColor2 = SystemColors.MenuHighlight;
        private bool _isMouseOver;

        // The old 10 * (100 / DpiX) pt was a no-op on Windows (DpiX is pinned at 96 by
        // dpiAware=false) but shrank labels to a few pixels under Mono on HiDPI displays.
        // 13.89px == 10.42pt at 96 DPI, the size Windows has always rendered.
        private const float LabelFontPixels = 10 * (100f / 96f) * (96f / 72f);

        private static float? _textCorrection;

        /// <summary>
        /// libgdiplus built with Pango reports DpiX from Xft.dpi but lays text out at Pango's
        /// default 96 DPI, so every font renders at 96/DpiX of its size. Detect that once by
        /// comparing the font's line height with the measured text height, and compensate.
        /// On Windows (and any renderer that honours DpiX) the correction is 1.
        /// </summary>
        private static float TextCorrection(Graphics g, Font font)
        {
            if (_textCorrection == null)
            {
                float scale = BackstageView.DpiScale;
                float correction = 1f;
                if (scale > 1f)
                {
                    float measured = g.MeasureString("Xg", font).Height;
                    float ratio = measured > 0 ? font.GetHeight(g) / measured : 1f;
                    // Text that honours DpiX gives ~1; text stuck at 96 DPI gives ~scale.
                    if (ratio > 1f + (scale - 1f) / 2f)
                        correction = scale;
                }
                _textCorrection = correction;
            }
            return _textCorrection.Value;
        }

        private static Font CreateLabelFont(Graphics g, FontFamily family)
        {
            var font = new Font(family, LabelFontPixels * BackstageView.DpiScale, FontStyle.Bold, GraphicsUnit.Pixel);
            float correction = TextCorrection(g, font);
            if (correction == 1f)
                return font;
            font.Dispose();
            return new Font(family, LabelFontPixels * BackstageView.DpiScale * correction, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        //internal Color HighlightColor1 = Color.FromArgb(0x94, 0xc1, 0x1f);
        //internal Color HighlightColor2 = Color.FromArgb(0xcd, 0xe2, 0x96);

        public BackstageViewButton()
        {
            this.SuspendLayout();

            SetStyle(ControlStyles.ResizeRedraw, true);

            this.Width = 150;
            this.Height = 30;
            
            this.ResumeLayout(false);
        }

        /// <summary>
        /// Whether this button should show the selected style
        /// </summary>
        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;

                    this.Invalidate();
                }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
            base.OnPaintBackground(pevent);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            if (this.Parent != null)
            {
                ((BackStageViewMenuPanel)this.Parent).PaintBackground(pevent);
            }

           Graphics g = pevent.Graphics;

            // Now the little 'arrow' thingy if we are selected and the selected bg grad
           if (_isSelected)
           {
               //var rect1 = new Rectangle(0, 0, Width / 1, Height);
               var rect2 = new Rectangle(0, 0, Width, Height);

              // g.FillRectangle(new LinearGradientBrush(rect1, HighlightColor1, HighlightColor2, LinearGradientMode.Horizontal), rect1);
               g.FillRectangle(new LinearGradientBrush(rect2, HighlightColor2, HighlightColor1, LinearGradientMode.Horizontal), rect2);

               var butPen = new Pen(HighlightColor1);
               g.DrawLine(butPen, 0, 0, Width, 0);
               g.DrawLine(butPen, 0, Height - 1, Width, Height - 1);

               var arrowBrush = new SolidBrush(this.ContentPageColor);

               var midheight = Height / 2;
               var arSize = (int)(8 * BackstageView.DpiScale);

               var arrowPoints = new[]
                                     {
                                         new Point(Width, midheight + arSize),
                                         new Point(Width - arSize, midheight),
                                         new Point(Width, midheight - arSize)
                                     };

               using (var font = CreateLabelFont(g, FontFamily.GenericSansSerif))
               using (var brush = new SolidBrush(SelectedTextColor))
                   g.DrawString(Text, font, brush, 5 * BackstageView.DpiScale, 6 * BackstageView.DpiScale);

               var pencilBrush = new Pen(this.PencilBorderColor);

               g.DrawLine(pencilBrush, Width - 1, 0, Width - 1, Height - 1);
               g.FillPolygon(arrowBrush, arrowPoints); 

               g.DrawPolygon(pencilBrush, arrowPoints);

               
           }
           else
           {
               if (_isMouseOver)
               {
                   var brush = new SolidBrush(Color.FromArgb(10, 0xA0, 0xA0, 0xA0));

                   g.FillRectangle(brush, this.ClientRectangle);

                   var butPen = new Pen(PencilBorderColor);
                   g.DrawLine(butPen, 0, 0, Width, 0);
                   g.DrawLine(butPen, 0, Height - 1, Width, Height - 1);
               }
                
                using (var font = CreateLabelFont(g, this.Font.FontFamily))
                using (var brush = new SolidBrush(this.UnSelectedTextColor))
                    g.DrawString(Text, font, brush, 5 * BackstageView.DpiScale, 6 * BackstageView.DpiScale);
           }
        }


        protected override void OnMouseEnter(EventArgs e)
        {
            _isMouseOver = true;
            base.OnMouseEnter(e);
            this.Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _isMouseOver = false;
            base.OnMouseLeave(e);
            this.Invalidate();

        }

        /*
        // This IS necessary for transparency - windows only..... remove it
        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_TRANSPARENT = 0x20;
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }
         */
    }
}