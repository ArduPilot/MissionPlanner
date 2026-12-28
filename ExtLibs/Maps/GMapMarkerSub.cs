using System;
using System.Drawing;
using GMap.NET;
using GMap.NET.WindowsForms;

namespace MissionPlanner.Maps
{
    [Serializable]
    public class GMapMarkerSub : GMapMarkerVehicle
    {
        private static readonly System.Drawing.Size SizeSt = new System.Drawing.Size(59, 59);

        private static readonly Bitmap icon = new Bitmap(global::MissionPlanner.Maps.Resources.sub, SizeSt);

        public GMapMarkerSub(PointLatLng p, float heading, float cog, float nav_bearing, float target)
            : base(p, heading, cog, nav_bearing, target)
        {
            Size = SizeSt;
        }

        protected override void DrawVehicle(IGraphics g)
        {
            DrawIcon(g, icon, SizeSt.Width / -2, SizeSt.Height / -2);
        }
    }
}
