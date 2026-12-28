using System;
using System.Drawing;
using GMap.NET;
using GMap.NET.WindowsForms;
using MissionPlanner.Utilities;

namespace MissionPlanner.Maps
{
    /// <summary>
    /// Common rendering for the vehicle position markers: draws the heading, nav bearing,
    /// course over ground and target bearing lines, then rotates to the vehicle heading and
    /// lets the subclass draw the vehicle itself.
    /// </summary>
    [Serializable]
    public abstract class GMapMarkerVehicle : GMapMarkerBase
    {
        protected GMapMarkerVehicle(PointLatLng p, float heading, float cog, float nav_bearing, float target)
            : base(p)
        {
            Heading = heading;
            Cog = cog;
            Nav_bearing = nav_bearing;
            Target = target;
        }

        public float Heading { get; set; } = 0;
        public float Cog { get; set; } = -1;
        public float Nav_bearing { get; set; } = -1;
        public float Target { get; set; } = -1;

        /// <summary>
        /// Counter-rotate by the map bearing so the lines and icon stay true to north.
        /// </summary>
        protected virtual bool RotateWithMap => true;

        /// <summary>
        /// Whether this vehicle type draws the nav bearing line.
        /// </summary>
        protected virtual bool ShowNavBearing => true;

        public override void OnRender(IGraphics g)
        {
            if (IsHidden)
            {
                return;
            }

            var temp = g.Transform;
            g.TranslateTransform(LocalPosition.X, LocalPosition.Y);
            // LocalPosition includes Offset (the hit area); render around the real position
            g.TranslateTransform(-Offset.X, -Offset.Y);

            if (RotateWithMap)
                g.RotateTransform(-Overlay.Control.Bearing);

            DrawBearingLines(g);

            DrawBeforeHeading(g);

            // anti NaN
            try
            {
                g.RotateTransform(Heading);
            }
            catch
            {
            }

            DrawVehicle(g);

            g.Transform = temp;

            DrawAfter(g);
        }

        /// <summary>
        /// Draw the vehicle, centred on the origin and rotated to <see cref="Heading"/>.
        /// </summary>
        protected abstract void DrawVehicle(IGraphics g);

        /// <summary>
        /// Draw extra overlays in the map-aligned frame, before rotating to heading.
        /// </summary>
        protected virtual void DrawBeforeHeading(IGraphics g)
        {
        }

        /// <summary>
        /// Draw extra overlays after the transform has been restored to the map frame.
        /// </summary>
        protected virtual void DrawAfter(IGraphics g)
        {
        }

        protected void DrawBearingLines(IGraphics g)
        {
            // anti NaN
            try
            {
                if (DisplayHeading)
                    DrawBearingLine(g, Color.Red, Heading);
            }
            catch
            {
            }

            if (ShowNavBearing && DisplayNavBearing)
                DrawBearingLine(g, Color.Green, Nav_bearing);
            if (DisplayCOG)
                DrawBearingLine(g, Color.Black, Cog);
            if (DisplayTarget)
                DrawBearingLine(g, Color.Orange, Target);
        }

        protected static void DrawBearingLine(IGraphics g, Color color, float bearing)
        {
            g.DrawLine(new Pen(color, 2), 0.0f, 0.0f,
                (float) Math.Cos((bearing - 90) * MathHelper.deg2rad) * length,
                (float) Math.Sin((bearing - 90) * MathHelper.deg2rad) * length);
        }

        /// <summary>
        /// Draw a vehicle icon centred on the origin, faded when <see cref="GMapMarkerBase.IsTransparent"/>.
        /// </summary>
        /// <param name="unscaledX">x position used on platforms without ImageAttributes</param>
        /// <param name="unscaledY">y position used on platforms without ImageAttributes</param>
        protected void DrawIcon(IGraphics g, Bitmap img, int unscaledX, int unscaledY)
        {
#if NET472_OR_GREATER
            var ia = new System.Drawing.Imaging.ImageAttributes();
            if (IsTransparent)
            {
                // Draw image with transparency using a color matrix
                var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.39f };
                ia.SetColorMatrix(cm, System.Drawing.Imaging.ColorMatrixFlag.Default, System.Drawing.Imaging.ColorAdjustType.Bitmap);
            }
            g.DrawImage(img, new Rectangle(-img.Width / 2, -img.Width / 2, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
#else
            g.DrawImageUnscaled(img, unscaledX, unscaledY);
#endif
        }
    }
}
