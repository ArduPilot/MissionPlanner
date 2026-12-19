using System;
using System.Drawing;
using GMap.NET;
using GMap.NET.WindowsForms;
using MissionPlanner.Utilities;

namespace MissionPlanner.Maps
{
    [Serializable]
    public class GMapMarkerPlane : GMapMarkerVehicle
    {
        private static readonly Bitmap icon = global::MissionPlanner.Maps.Resources.planeicon;

        static SolidBrush shadow = new SolidBrush(Color.FromArgb(50, Color.Black));

        static Point[] plane = new Point[] {
            new Point(28,0),
            new Point(32,13),
            new Point(53,27),
            new Point(55,32),
            new Point(31,28),
            new Point(30,35),
            new Point(30,43),
            new Point(37,48),
            new Point(37,50),
            new Point(29,50),
            new Point(29,53),
            // inverse
            new Point(inv(29,28),53),
            new Point(inv(29,28),50),
            new Point(inv(37,28),50),
            new Point(inv(37,28),48),
            new Point(inv(30,28),43),
            new Point(inv(30,28),35),
            new Point(inv(31,28),28),
            new Point(inv(55,28),32),
            new Point(inv(53,28),27),
            new Point(inv(32,28),13),
            new Point(inv(28,28),0),
            };

        private static int inv(int input, int mid)
        {
            var delta = input - mid;

            return mid - delta;
        }

        long which = 0;

        public GMapMarkerPlane(long which, PointLatLng p, float heading, float cog, float nav_bearing, float target,
            float radius)
            : base(p, heading, cog, nav_bearing, target)
        {
            this.Radius = radius;
            this.which = which;
            Size = icon.Size;
        }

        public float Radius { get; set; } = -1;

        protected override void DrawBeforeHeading(IGraphics g)
        {
            // anti NaN
            try
            {
                if (DisplayRadius)
                {
                    float desired_lead_dist = 100;

                    double width =
                        (Overlay.Control.MapProvider.Projection.GetDistance(Overlay.Control.FromLocalToLatLng(0, 0),
                             Overlay.Control.FromLocalToLatLng(Overlay.Control.Width, 0)) * 1000.0);
                    double m2pixelwidth = Overlay.Control.Width / width;

                    float alpha = (float) (((desired_lead_dist * (float) m2pixelwidth) / Radius) * MathHelper.rad2deg);

                    var scaledradius = Radius * (float) m2pixelwidth;

                    if (Radius < -1 && alpha < -1)
                    {
                        // fixme

                        float p1 = (float) Math.Cos((Cog) * MathHelper.deg2rad) * scaledradius + scaledradius;

                        float p2 = (float) Math.Sin((Cog) * MathHelper.deg2rad) * scaledradius + scaledradius;

                        g.DrawArc(new Pen(Color.HotPink, 2), p1, p2, Math.Abs(scaledradius) * 2,
                            Math.Abs(scaledradius) * 2, Cog, alpha);
                    }

                    else if (Radius > 1 && alpha > 1)
                    {
                        // correct

                        float p1 = (float) Math.Cos((Cog - 180) * MathHelper.deg2rad) * scaledradius + scaledradius;

                        float p2 = (float) Math.Sin((Cog - 180) * MathHelper.deg2rad) * scaledradius + scaledradius;

                        g.DrawArc(new Pen(Color.HotPink, 2), -p1, -p2, scaledradius * 2, scaledradius * 2, Cog - 180,
                            alpha);
                    }
                }
            }
            catch
            {
            }
        }

        protected override void DrawVehicle(IGraphics g)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            // the shadow
            g.TranslateTransform(-26, -26);

            g.FillPolygon(shadow, plane);

            // the plane
            g.TranslateTransform(-2, -2);

            var color = Color.White;
            if (which % 7 == 0)
                color = Color.Red;
            if (which % 7 == 1)
                color = Color.Black;
            if (which % 7 == 2)
                color = Color.Blue;
            if (which % 7 == 3)
                color = Color.LimeGreen;
            if (which % 7 == 4)
                color = Color.Yellow;
            if (which % 7 == 5)
                color = Color.Orange;
            if (which % 7 == 6)
                color = Color.Pink;

            if(IsTransparent)
            {
                color = Color.FromArgb(100, color);
            }

            g.FillPolygon(new SolidBrush(color), plane);
        }
    }
}
