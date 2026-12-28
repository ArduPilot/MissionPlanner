using System;
using System.ComponentModel;
using System.Drawing;
using log4net;

namespace MissionPlanner.Controls
{
    /// <summary>
    /// The one place that decides the HiDPI layout scale under Mono. BackstageView and
    /// MissionPlanner.Utilities.MonoHiDpi both read it, so they always agree.
    ///
    /// Windows: always 1. The manifest declares dpiAware=false and every form uses
    /// AutoScaleMode.None, so the UI is laid out in 96 DPI pixels even when a compatibility
    /// override makes the process DPI aware.
    ///
    /// Mono: DpiX / 96, or MP_HIDPI_SCALE when Linux/run.sh has pinned libgdiplus at 96 DPI
    /// and passed the real scale. MP_HIDPI=0 forces 1. Scales up to 1.05 count as 1.
    /// </summary>
    public static class MonoDpi
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(MonoDpi));

        private static float? scale;

        public static bool IsMono { get; } = Type.GetType("Mono.Runtime") != null;

        /// <summary>Layout scale factor, 1 when HiDPI scaling is off.</summary>
        public static float Scale
        {
            get
            {
                if (scale == null)
                    scale = Detect();
                return scale.Value;
            }
        }

        public static bool Active => Scale > 1f;

        private static float Detect()
        {
            if (!IsMono || LicenseManager.UsageMode == LicenseUsageMode.Designtime)
                return 1f;

            float result = 1f;
            try
            {
                if (Environment.GetEnvironmentVariable("MP_HIDPI") == "0")
                    return 1f;

                // libgdiplus reads Xft.dpi once, at GdiplusStartup. Creating a Graphics
                // guarantees that has happened before RestoreEnvironment drops run.sh's
                // XENVIRONMENT override.
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                    result = g.DpiX / 96f;

                float forced;
                var env = Environment.GetEnvironmentVariable("MP_HIDPI_SCALE");
                if (!string.IsNullOrEmpty(env) &&
                    float.TryParse(env, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out forced) && forced >= 1f)
                    result = forced;

                if (result <= 1.05f)
                    result = 1f;
            }
            catch (Exception ex)
            {
                log.Warn("Unable to read screen DPI, HiDPI scaling off", ex);
                result = 1f;
            }
            finally
            {
                RestoreEnvironment();
            }
            return result;
        }

        /// <summary>
        /// Linux/run.sh's HiDPI variables are meant for this process only. Put XENVIRONMENT
        /// back and drop the rest so processes Mission Planner starts don't inherit them.
        /// </summary>
        private static void RestoreEnvironment()
        {
            try
            {
                if (Environment.GetEnvironmentVariable("MP_HIDPI_XENV_SET") != "1")
                    return;
                var orig = Environment.GetEnvironmentVariable("MP_HIDPI_ORIG_XENVIRONMENT");
                Environment.SetEnvironmentVariable("XENVIRONMENT", string.IsNullOrEmpty(orig) ? null : orig);
                Environment.SetEnvironmentVariable("MP_HIDPI_ORIG_XENVIRONMENT", null);
                Environment.SetEnvironmentVariable("MP_HIDPI_XENV_SET", null);
                Environment.SetEnvironmentVariable("MP_HIDPI_SCALE", null);
            }
            catch (Exception ex)
            {
                log.Debug("Unable to restore HiDPI environment", ex);
            }
        }
    }
}
