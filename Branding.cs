using MissionPlanner.Utilities;

namespace MissionPlanner
{
    /// <summary>
    /// HCDI GCS product identity. This program is a modified version of Mission Planner
    /// (Copyright Michael Oborne and contributors), distributed under the GNU GPL v3; the upstream
    /// copyright and licence notices in the source are kept intact and the credit below is shown
    /// on the splash screen.
    /// </summary>
    public static class Branding
    {
        public const string ProductName = "HCDI GCS";

        /// <summary>Name of the upstream product, still found in window titles set by upstream code.</summary>
        public const string UpstreamName = "Mission Planner";

        public const string Creator = "Vasilis Simos";

        public const string CreatorLine = "Created by " + Creator;

        public const string Credit = "Based on Mission Planner © Michael Oborne · GPLv3";

        /// <summary>
        /// Off by default: no update checks, crash reports or usage analytics leave the machine.
        /// Set the Mission Planner setting "hcdi_phonehome" to true to restore upstream behaviour.
        /// </summary>
        public static bool PhoneHome
        {
            get
            {
                try
                {
                    return Settings.Instance.GetBoolean("hcdi_phonehome", false);
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
