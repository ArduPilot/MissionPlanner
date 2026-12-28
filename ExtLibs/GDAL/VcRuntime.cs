using log4net;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace GDAL
{
    // GDAL.Native brings its own VC++ runtime (14.29). A process uses one copy of each of these DLLs, the first
    // one loaded, and the GStreamer plugins need 14.44, so the system's runtime is loaded before GDAL when it
    // is not older. Without one (no VC++ redistributable on the PC) GDAL loads the copy next to it.
    internal static class VcRuntime
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        // in load order: the later ones import the earlier ones
        private static readonly string[] names =
        {
            "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll", "msvcp140_2.dll",
            "concrt140.dll"
        };

        private static bool done;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        public static void PreferSystem()
        {
            if (done || Environment.OSVersion.Platform != PlatformID.Win32NT)
                return;
            done = true;

            try
            {
                var gdal = Path.Combine(AppContext.BaseDirectory, "gdal", Environment.Is64BitProcess ? "x64" : "x86");
                var shipped = names.Where(name => File.Exists(Path.Combine(gdal, name))).ToArray();

                // all or none: the DLLs of one runtime belong together
                foreach (var name in shipped)
                {
                    var system = FileVersion(Path.Combine(Environment.SystemDirectory, name));
                    if (system == null || system < FileVersion(Path.Combine(gdal, name)))
                    {
                        log.InfoFormat("VC++ runtime: the one in {0}, system {1} is {2}", gdal, name,
                            system?.ToString() ?? "missing");
                        return;
                    }
                }

                foreach (var name in shipped)
                {
                    var file = Path.Combine(Environment.SystemDirectory, name);
                    if (LoadLibrary(file) == IntPtr.Zero)
                        log.WarnFormat("VC++ runtime: {0} did not load, error {1}", file, Marshal.GetLastWin32Error());
                }
            }
            catch (Exception ex)
            {
                log.Error(ex);
            }
        }

        private static Version FileVersion(string file)
        {
            if (!File.Exists(file))
                return null;
            var info = FileVersionInfo.GetVersionInfo(file);
            return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
        }
    }
}
