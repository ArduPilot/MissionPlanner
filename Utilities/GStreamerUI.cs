using MissionPlanner.Controls;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace MissionPlanner.Utilities
{
    public class GStreamerUI
    {
        public static void DownloadGStreamer()
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT && !GStreamer.VcRuntimeOk() &&
                !InstallVcRuntime())
                return;

            if (Environment.OSVersion.Platform == PlatformID.Win32NT && GStreamer.VcRuntimeRestartNeeded())
            {
                CustomMessageBox.Show(
                    "Mission Planner still uses an older Microsoft Visual C++ runtime. Restart Mission Planner, " +
                    "then start the video again.", "GStreamer");
                return;
            }

            string error = null;
            ProgressReporterDialogue prd = new ProgressReporterDialogue();
            ThemeManager.ApplyThemeTo(prd);
            prd.DoWork += sender =>
            {
                GStreamer.DownloadGStreamer(((i, s) =>
                {
                    if (i < 0)
                        error = s;
                    prd.UpdateProgressAndStatus(i, s);
                    if (prd.doWorkArgs.CancelRequested) throw new Exception("User Request");
                }));
            };
            prd.RunBackgroundOperationAsync();

            GStreamer.GstLaunch = GStreamer.LookForGstreamer();

            if (error != null && !GStreamer.GstLaunchExists)
                CustomMessageBox.Show(error, Strings.ERROR);
        }

        // the official GStreamer runtime is installed per user and does not bring the VC++ runtime
        private static bool InstallVcRuntime()
        {
            var installed = GStreamer.VcRuntimeVersion();
            if (CustomMessageBox.Show(
                    "GStreamer " + GStreamer.WindowsVersion + " needs the Microsoft Visual C++ Redistributable " +
                    GStreamer.MinVcRuntime + " or newer (installed: " + (installed?.ToString() ?? "none") + ").\n" +
                    "Download and install it from Microsoft now? Windows will ask for administrator rights.",
                    "GStreamer", MessageBoxButtons.YesNo) != (int)DialogResult.Yes)
                return false;

            var url = Environment.Is64BitProcess ? GStreamer.VcRuntimeUrlX64 : GStreamer.VcRuntimeUrlX86;
            var file = Path.Combine(Settings.GetDataDirectory(), Path.GetFileName(url));

            ProgressReporterDialogue prd = new ProgressReporterDialogue();
            ThemeManager.ApplyThemeTo(prd);
            prd.DoWork += sender =>
            {
                if (!Download.getFilefromNet(url, file, status: (i, s) => prd.UpdateProgressAndStatus(i, s)))
                    throw new Exception("Could not download " + url);
            };
            prd.RunBackgroundOperationAsync();

            try
            {
                using (var process = Process.Start(new ProcessStartInfo(file, "/install /passive /norestart")
                           {UseShellExecute = true, Verb = "runas"}))
                    process?.WaitForExit();
            }
            catch (Exception ex)
            {
                // the user declined the UAC prompt, or the download failed
                CustomMessageBox.Show(ex.Message, Strings.ERROR);
            }
            finally
            {
                try
                {
                    File.Delete(file);
                }
                catch
                {
                }
            }

            return GStreamer.VcRuntimeOk();
        }
    }
}