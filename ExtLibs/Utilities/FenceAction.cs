using System;
using System.Collections.Generic;

namespace MissionPlanner.Utilities
{
    /// <summary>
    /// Breach actions given to a fence area by a MAV_CMD_NAV_SET_FENCE_ACTION item placed
    /// immediately before the area's first item
    /// </summary>
    public static class FenceAction
    {
        public static bool IsVertex(ushort command)
        {
            return command == (ushort) MAVLink.MAV_CMD.FENCE_POLYGON_VERTEX_INCLUSION ||
                   command == (ushort) MAVLink.MAV_CMD.FENCE_POLYGON_VERTEX_EXCLUSION;
        }

        public static bool IsCircle(ushort command)
        {
            return command == (ushort) MAVLink.MAV_CMD.FENCE_CIRCLE_INCLUSION ||
                   command == (ushort) MAVLink.MAV_CMD.FENCE_CIRCLE_EXCLUSION ||
                   command == (ushort) MAVLink.MAV_CMD.FENCE_HOME_CIRCLE_INCLUSION;
        }

        /// <summary>
        /// Name of a MAV_FENCE_ACTION value, e.g. "RTL"
        /// </summary>
        public static string Name(float value)
        {
            if (float.IsNaN(value))
                return MAVLink.MAV_FENCE_ACTION.DEFAULT.ToString();
            var v = (int) value;
            if (v == value && Enum.IsDefined(typeof(MAVLink.MAV_FENCE_ACTION), v))
                return ((MAVLink.MAV_FENCE_ACTION) v).ToString();
            return value.ToString();
        }

        /// <summary>
        /// The actions of a SET_FENCE_ACTION item in the order they are tried, e.g. "RTL > LAND".
        /// DEFAULT (or NaN) ends the list.
        /// </summary>
        public static string Describe(Locationwp item)
        {
            var names = new List<string>();
            foreach (var p in new[] {item.p1, item.p2, item.p3})
            {
                if (float.IsNaN(p) || p == 0)
                    break;
                names.Add(Name(p));
            }

            if (names.Count == 0)
                return Name(0);
            return string.Join(" > ", names);
        }

        /// <summary>
        /// Index of the first item of the polygon or circle that contains items[index], or -1 if
        /// items[index] is not part of a polygon or circle. Polygons are grouped as the vehicle
        /// groups them: param1 vertices of the same type.
        /// </summary>
        public static int AreaStart(IList<Locationwp> items, int index)
        {
            int start = -1;
            int remaining = 0;
            ushort type = 0;
            for (int i = 0; i <= index && i < items.Count; i++)
            {
                var id = items[i].id;
                if (IsVertex(id))
                {
                    if (remaining == 0 || id != type)
                    {
                        start = i;
                        type = id;
                        remaining = Math.Max(1, (int) items[i].p1);
                    }

                    remaining--;
                    if (i == index)
                        return start;
                }
                else
                {
                    remaining = 0;
                    if (i == index)
                        return IsCircle(id) ? i : -1;
                }
            }

            return -1;
        }
    }
}
