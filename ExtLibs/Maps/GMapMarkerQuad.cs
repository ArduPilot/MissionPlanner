using System;
using System.Drawing;
using GMap.NET;
using GMap.NET.WindowsForms;

namespace MissionPlanner.Maps
{
    [Serializable]
    public class GMapMarkerQuad : GMapMarkerVehicle
    {
        private static readonly Bitmap icon = global::MissionPlanner.Maps.Resources.quadicon;

        public float warn = -1;
        public float danger = -1;

        private static Pen _greenpen;
        private static Pen _transparent_greenpen;
        private static Pen _bluepen;
        private static Pen _transparent_bluepen;
        private static SolidBrush _greenbrush;
        private static SolidBrush _transparent_greenbrush;
        private static SolidBrush _textbrush;
        private static SolidBrush _transparent_textbrush;

        static Pen greenpen
        {
            set
            {
                _greenpen = value;
                _transparent_greenpen = new Pen(Color.FromArgb(100, _greenpen.Color), _greenpen.Width);
            }
        }
        static Pen bluepen
        {
            set
            {
                _bluepen = value;
                _transparent_bluepen = new Pen(Color.FromArgb(100, _bluepen.Color), _bluepen.Width);
            }
        }
        static SolidBrush greenbrush
        {
            set
            {
                _greenbrush = value;
                _transparent_greenbrush = new SolidBrush(Color.FromArgb(100, _greenbrush.Color));
            }
        }

        static SolidBrush textbrush
        {
            set
            {
                _textbrush = value;
                _transparent_textbrush = new SolidBrush(Color.FromArgb(100, _textbrush.Color));
            }
        }

        private Pen thisgreenpen
        {
            get
            {
                return IsTransparent ? _transparent_greenpen : _greenpen;
            }
        }

        private Pen thisbluepen
        {
            get
            {
                return IsTransparent ? _transparent_bluepen : _bluepen;
            }
        }

        private SolidBrush thisgreenbrush
        {
            get
            {
                return IsTransparent ? _transparent_greenbrush : _greenbrush;
            }
        }

        private SolidBrush thistextbrush
        {
            get
            {
                return IsTransparent ? _transparent_textbrush : _textbrush;
            }
        }

        public long Sysid { get; set; } = -1;
        public float framerotation { get; set; } = 0;

        static GMapMarkerQuad()
        {
            greenpen = new Pen(ExtensionsMaps.ColorFromHex("8dc63f"), 3);
            bluepen = new Pen(ExtensionsMaps.ColorFromHex("00aeef"), _greenpen.Width);
            greenbrush = new SolidBrush(_greenpen.Color);
            textbrush = new SolidBrush(Color.Red);
        }

        public GMapMarkerQuad(PointLatLng p, float heading, float cog, float target, long sysid)
            : base(p, heading, cog, -1, target)
        {
            this.Sysid = sysid;
            Size = icon.Size;
            // for hitzone
            Offset = new Point(-icon.Width / 2, -icon.Width / 2);
        }

        protected override bool ShowNavBearing => false;

        protected override void DrawVehicle(IGraphics g)
        {
            //g.DrawImageUnscaled(icon, icon.Width / -2 + 2, icon.Height / -2);

            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                g.RotateTransform(framerotation);

                //motors
                g.DrawArc(thisgreenpen, 35f - 10 + Offset.X, 12f - 10 + Offset.Y, 20, 20, 0, 360);
                g.DrawArc(thisgreenpen, 35f - 10 + Offset.X, 57f - 10 + Offset.Y, 20, 20, 0, 360);
                g.DrawArc(thisgreenpen, 57f - 10 + Offset.X, 35f - 10 + Offset.Y, 20, 20, 0, 360);
                g.DrawArc(thisgreenpen, 12f - 10 + Offset.X, 35f - 10 + Offset.Y, 20, 20, 0, 360);

                g.DrawArc(thisgreenpen, 35f - 2.5f + Offset.X, 12f - 2.5f + Offset.Y, 5, 5, 0, 360);
                g.DrawArc(thisgreenpen, 35f - 2.5f + Offset.X, 57f - 2.5f + Offset.Y, 5, 5, 0, 360);
                g.DrawArc(thisgreenpen, 57f - 2.5f + Offset.X, 35f - 2.5f + Offset.Y, 5, 5, 0, 360);
                g.DrawArc(thisgreenpen, 12f - 2.5f + Offset.X, 35f - 2.5f + Offset.Y, 5, 5, 0, 360);
                                
                g.DrawLine(thisbluepen, 35 + Offset.X, 12 + Offset.Y, 35 + Offset.X, 35 + Offset.Y);
                g.DrawLine(thisgreenpen, 35 + Offset.X, 36 + Offset.Y, 35 + Offset.X, 57 + Offset.Y);
                g.DrawLine(thisgreenpen, 57 + Offset.X, 35 + Offset.Y, 12 + Offset.X, 35 + Offset.Y);

                g.FillRectangle(thisgreenbrush, 32 + Offset.X, 30 + Offset.Y, 5, 8);

                g.RotateTransform(-framerotation);
            }

            g.DrawString(Sysid.ToString(), new Font(FontFamily.GenericMonospace, 15, FontStyle.Bold), thistextbrush, -8, -8);
        }

        protected override void DrawAfter(IGraphics g)
        {
            {
                double width =
                    (Overlay.Control.MapProvider.Projection.GetDistance(Overlay.Control.FromLocalToLatLng(0, 0),
                         Overlay.Control.FromLocalToLatLng(Overlay.Control.Width, 0)) * 1000.0);
                // size of a square meter in pixels on our map
                double m2pixelwidth = Overlay.Control.Width / width;

                GPoint loc = new GPoint((int) (LocalPosition.X - (m2pixelwidth * warn * 2)), LocalPosition.Y);

                var markerDimension = (int)Math.Abs(loc.X - LocalPosition.X);
                if (markerDimension == 0)
                {
                    return;
                }

                if (m2pixelwidth > 0.001 && warn > 0)
                    g.DrawArc(Pens.Orange,
                        new System.Drawing.Rectangle(
                            LocalPosition.X - Offset.X - (int) (Math.Abs(loc.X - LocalPosition.X) / 2),
                            LocalPosition.Y - Offset.Y - (int) Math.Abs(loc.X - LocalPosition.X) / 2,
                            markerDimension, markerDimension), 0,
                        360);

                loc = new GPoint((int) (LocalPosition.X - (m2pixelwidth * danger * 2)), LocalPosition.Y);
                markerDimension = (int)Math.Abs(loc.X - LocalPosition.X);
                if (markerDimension == 0)
                {
                    return;
                }

                if (m2pixelwidth > 0.001 && danger > 0)
                    g.DrawArc(Pens.Red,
                        new System.Drawing.Rectangle(
                            LocalPosition.X - Offset.X - (int) (Math.Abs(loc.X - LocalPosition.X) / 2),
                            LocalPosition.Y - Offset.Y - (int) Math.Abs(loc.X - LocalPosition.X) / 2,
                            markerDimension, markerDimension), 0,
                        360);
            }
        }
    }
}