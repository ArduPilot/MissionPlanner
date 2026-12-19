using System;
using System.Drawing;
using GMap.NET;
using GMap.NET.WindowsForms;

namespace MissionPlanner.Maps
{
    [Serializable]
    public class GMapMarkerHeli : GMapMarkerVehicle
    {
        private static readonly Bitmap icon = global::MissionPlanner.Maps.Resources.heli;

        public GMapMarkerHeli(PointLatLng p, float heading, float cog, float target)
            : base(p, heading, cog, -1, target)
        {
            Size = icon.Size;
        }

        protected override bool RotateWithMap => false;

        protected override bool ShowNavBearing => false;

        protected override void DrawVehicle(IGraphics g)
        {
            DrawIcon(g, icon, icon.Width / -2 + 2, icon.Height / -2);
        }
    }
}
