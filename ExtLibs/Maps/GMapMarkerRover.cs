using System;
using System.Drawing;
using GMap.NET;
using GMap.NET.WindowsForms;

namespace MissionPlanner.Maps
{
    [Serializable]
    public class GMapMarkerRover : GMapMarkerVehicle
    {
        private static readonly Bitmap icon = global::MissionPlanner.Maps.Resources.rover;

        public GMapMarkerRover(PointLatLng p, float heading, float cog, float nav_bearing, float target)
            : base(p, heading, cog, nav_bearing, target)
        {
            Size = icon.Size;
        }

        protected override void DrawVehicle(IGraphics g)
        {
            DrawIcon(g, icon, Size.Width / -2, Size.Height / -2);
        }
    }
}
