using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using log4net;
using gsize = System.UInt64;
using GstClockTime = System.UInt64;
using guint = System.UInt32;

namespace MissionPlanner.Utilities
{
    public class GStreamer
    {
        private static readonly ILog log =
            LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private event EventHandler<Bitmap> _onNewImage;
        public event EventHandler<Bitmap> OnNewImage
        {
            add { _onNewImage += value; }
            remove { _onNewImage -= value; }
        }

        // one per Start: Stop can give up on a thread stuck in GStreamer, and that thread must not go on
        // running when the next Start begins a new run
        private sealed class RunState
        {
            public volatile bool ShouldRun = true;
        }

        private RunState _run = new RunState();

        // padded frames are packed into this buffer. The OnNewImage handlers wrap the pixels without copying
        // them, as they do with GStreamer's own (pooled) buffers, so it must outlive the frame: it is reused,
        // and a smaller one is left allocated when the frame size grows, as it may still back the image shown
        private IntPtr _packed;
        private int _packedSize;
        private Thread _backgroundWorker;

#pragma warning disable IDE1006 // Naming Styles

        public static class NativeMethods
        {
            public enum BackendEnum
            {
                Windows,
                Linux,
                Android
            }

            public static BackendEnum Backend
            {
                get
                {
                    if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                        return BackendEnum.Windows;
                    if (Environment.OSVersion.Platform == PlatformID.Unix)
                    {
                        var doc = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                        if (doc.StartsWith("/data/user/"))
                            return BackendEnum.Android;
                        return BackendEnum.Linux;
                    }

                    return BackendEnum.Windows;
                }
            }

            public static void gst_init(IntPtr argc, IntPtr argv)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_init(argc, argv);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_init(argc, argv);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_init(argc, argv);
                        break;
                }
            }

            public static void gst_init(ref int argc, string[] argv)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_init(ref argc, argv);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_init(ref argc, argv);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_init(ref argc, argv);
                        break;
                }
            }

            public static bool gst_init_check(IntPtr argc, IntPtr argv, out IntPtr error)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_init_check(argc, argv, out error);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_init_check(argc, argv, out error);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_init_check(argc, argv, out error);
                }
            }


            public static void gst_version(out guint major,
              out guint minor,
              out guint micro,
              out guint nano)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_version(out major, out minor, out micro, out nano);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_version(out major, out minor, out micro, out nano);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_version(out major, out minor, out micro, out nano);
                        break;
                }
            }

            public static IntPtr gst_version_string()
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_version_string();
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_version_string();
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_version_string();
                }
            }


            public static UIntPtr gst_buffer_extract(IntPtr raw, UIntPtr offset, byte[] dest, UIntPtr size)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_buffer_extract(raw, offset, dest, size);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_buffer_extract(raw, offset, dest, size);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_buffer_extract(raw, offset, dest, size);
                }
            }

            public static IntPtr gst_bus_timed_pop_filtered(IntPtr raw, ulong timeout, int types)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_bus_timed_pop_filtered(raw, timeout, types);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_bus_timed_pop_filtered(raw, timeout, types);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_bus_timed_pop_filtered(raw, timeout, types);
                }
            }

            public static void gst_buffer_extract_dup(IntPtr raw, UIntPtr offset, UIntPtr size, out IntPtr dest,
              out UIntPtr dest_size)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_buffer_extract_dup(raw, offset, size, out dest, out dest_size);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_buffer_extract_dup(raw, offset, size, out dest, out dest_size);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_buffer_extract_dup(raw, offset, size, out dest, out dest_size);
                        break;
                }
            }



            public static GstStateChangeReturn gst_element_set_state(IntPtr pipeline, GstState gST_STATE_PLAYING)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_element_set_state(pipeline, gST_STATE_PLAYING);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_element_set_state(pipeline, gST_STATE_PLAYING);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_element_set_state(pipeline, gST_STATE_PLAYING);
                }
            }


            public static IntPtr gst_parse_launch(string cmdline, out IntPtr error)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_parse_launch(cmdline, out error);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_parse_launch(cmdline, out error);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_parse_launch(cmdline, out error);
                }
            }



            public static IntPtr gst_element_get_bus(IntPtr pipeline)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_element_get_bus(pipeline);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_element_get_bus(pipeline);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_element_get_bus(pipeline);
                }
            }


            public static void gst_debug_bin_to_dot_file(IntPtr pipeline, GstDebugGraphDetails details,
              string file_name)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_debug_bin_to_dot_file(pipeline, details, file_name);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_debug_bin_to_dot_file(pipeline, details, file_name);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_debug_bin_to_dot_file(pipeline, details, file_name);
                        break;
                }
            }




            public static IntPtr gst_app_sink_try_pull_sample(IntPtr appsink,
              GstClockTime timeout)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_app_sink_try_pull_sample(appsink, timeout);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_app_sink_try_pull_sample(appsink, timeout);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_app_sink_try_pull_sample(appsink, timeout);
                }
            }



            public static void gst_app_sink_set_max_buffers(IntPtr appsink, guint max)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_app_sink_set_max_buffers(appsink, max);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_app_sink_set_max_buffers(appsink, max);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_app_sink_set_max_buffers(appsink, max);
                        break;
                }
            }


            public static IntPtr gst_bin_get_by_name(IntPtr pipeline, string name)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_bin_get_by_name(pipeline, name);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_bin_get_by_name(pipeline, name);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_bin_get_by_name(pipeline, name);
                }
            }


            public static IntPtr gst_sample_get_buffer(IntPtr sample)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_sample_get_buffer(sample);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_sample_get_buffer(sample);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_sample_get_buffer(sample);
                }
            }


            public static IntPtr
              gst_sample_get_caps(IntPtr sample)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_sample_get_caps(sample);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_sample_get_caps(sample);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_sample_get_caps(sample);
                }
            }

            public static bool
              gst_structure_get_int(IntPtr structure,
                  string fieldname,
                  out int value)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_structure_get_int(structure, fieldname, out value);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_structure_get_int(structure, fieldname, out value);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_structure_get_int(structure, fieldname, out value);
                }
            }


            public static IntPtr
              gst_caps_get_structure(IntPtr caps,
                  guint index)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_caps_get_structure(caps, index);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_caps_get_structure(caps, index);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_caps_get_structure(caps, index);
                }
            }



            public static bool gst_buffer_map(IntPtr buffer, out GstMapInfo info, GstMapFlags GstMapFlags)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_buffer_map(buffer, out info, GstMapFlags);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_buffer_map(buffer, out info, GstMapFlags);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_buffer_map(buffer, out info, GstMapFlags);
                }
            }


            public static void gst_buffer_unmap(IntPtr buffer, out GstMapInfo info)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_buffer_unmap(buffer, out info);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_buffer_unmap(buffer, out info);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_buffer_unmap(buffer, out info);
                        break;
                }
            }

            public static void gst_sample_unref(IntPtr sample)
            {
                gst_mini_object_unref(sample);
            }

            public static void gst_buffer_unref(IntPtr buffer)
            {
                gst_mini_object_unref(buffer);
            }



            public static void
              gst_mini_object_unref(IntPtr mini_object)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_mini_object_unref(mini_object);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_mini_object_unref(mini_object);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_mini_object_unref(mini_object);
                        break;
                }
            }


            public static bool gst_app_sink_is_eos(IntPtr appsink)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        return WinNativeMethods.gst_app_sink_is_eos(appsink);
                    case BackendEnum.Linux:
                        return LinuxNativeMethods.gst_app_sink_is_eos(appsink);
                    case BackendEnum.Android:
                        return AndroidNativeMethods.gst_app_sink_is_eos(appsink);
                }
            }


            public static void gst_app_sink_set_drop(IntPtr appsink, bool v)
            {
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_app_sink_set_drop(appsink, v);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_app_sink_set_drop(appsink, v);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_app_sink_set_drop(appsink, v);
                        break;
                }
            }

            public static void gst_object_unref(IntPtr obj)
            {
                if (obj == IntPtr.Zero)
                    return;
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_object_unref(obj);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_object_unref(obj);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_object_unref(obj);
                        break;
                }
            }

            // returns the message of a GError and frees it
            public static string TakeGError(IntPtr error)
            {
                if (error == IntPtr.Zero)
                    return null;
                // GError { GQuark domain; gint code; gchar *message; }
                var message = Utf8PtrToString(Marshal.ReadIntPtr(error, 8));
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.g_error_free(error);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.g_error_free(error);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.g_error_free(error);
                        break;
                }
                return message;
            }

            // text of an ERROR message from the bus, with the debug details
            public static string ParseErrorMessage(IntPtr msg)
            {
                IntPtr err, debug;
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        WinNativeMethods.gst_message_parse_error(msg, out err, out debug);
                        break;
                    case BackendEnum.Linux:
                        LinuxNativeMethods.gst_message_parse_error(msg, out err, out debug);
                        break;
                    case BackendEnum.Android:
                        AndroidNativeMethods.gst_message_parse_error(msg, out err, out debug);
                        break;
                }

                var text = TakeGError(err);
                var details = Utf8PtrToString(debug);
                if (debug != IntPtr.Zero)
                {
                    switch (Backend)
                    {
                        default:
                        case BackendEnum.Windows:
                            WinNativeMethods.g_free(debug);
                            break;
                        case BackendEnum.Linux:
                            LinuxNativeMethods.g_free(debug);
                            break;
                        case BackendEnum.Android:
                            AndroidNativeMethods.g_free(debug);
                            break;
                    }
                }

                return details == null ? text : text + " (" + details + ")";
            }

            public static string gst_caps_to_string(IntPtr capsS)
            {
                IntPtr raw_ret;
                switch (Backend)
                {
                    default:
                    case BackendEnum.Windows:
                        raw_ret = WinNativeMethods.gst_caps_to_string(capsS);
                        break;
                    case BackendEnum.Linux:
                        raw_ret = LinuxNativeMethods.gst_caps_to_string(capsS);
                        break;
                    case BackendEnum.Android:
                        raw_ret = AndroidNativeMethods.gst_caps_to_string(capsS);
                        break;
                }

                string ret = PtrToStringGFree(raw_ret);
                return ret;
            }


            public static string Utf8PtrToString(IntPtr ptr)
            {
                if (ptr == IntPtr.Zero)
                    return null;

                int len = (int)(uint)strlen(ptr);
                byte[] bytes = new byte[len];
                Marshal.Copy(ptr, bytes, 0, len);
                return System.Text.Encoding.UTF8.GetString(bytes);
            }

            public static string[] Utf8PtrToString(IntPtr[] ptrs)
            {
                // The last pointer is a null terminator.
                string[] ret = new string[ptrs.Length - 1];
                for (int i = 0; i < ret.Length; i++)
                    ret[i] = Utf8PtrToString(ptrs[i]);
                return ret;
            }

            public static string PtrToStringGFree(IntPtr ptr)
            {
                string ret = Utf8PtrToString(ptr);
                return ret;
            }

            public static string[] PtrToStringGFree(IntPtr[] ptrs)
            {
                // The last pointer is a null terminator.
                string[] ret = new string[ptrs.Length - 1];
                for (int i = 0; i < ret.Length; i++)
                {
                    ret[i] = Utf8PtrToString(ptrs[i]);
                }
                return ret;
            }

            static ulong strlen(IntPtr s)
            {
                ulong cnt = 0;
                byte b = Marshal.ReadByte(s, (int)cnt);
                while (b != 0)
                {
                    cnt++;
                    b = Marshal.ReadByte(s, (int)cnt);
                }
                return cnt;
            }
        }

        public static class AndroidNativeMethods
        {
            public const string lib = "libgstreamer_android.so";

            public const string applib = "libgstreamer_android.so";

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_object_unref(IntPtr obj);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void g_error_free(IntPtr error);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void g_free(IntPtr mem);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_init(ref int argc, ref IntPtr[] argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_init(IntPtr argc, IntPtr argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_init(ref int argc, string[] argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_init_check(ref int argc, ref IntPtr[] argv, out IntPtr error);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_init_check(IntPtr argc, IntPtr argv, out IntPtr error);


            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_version(out guint major,
                out guint minor,
                out guint micro,
                out guint nano);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_version_string();

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern UIntPtr gst_buffer_extract(IntPtr raw, UIntPtr offset, byte[] dest, UIntPtr size);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bus_timed_pop_filtered(IntPtr raw, ulong timeout, int types);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_buffer_extract_dup(IntPtr raw, UIntPtr offset, UIntPtr size, out IntPtr dest,
                out UIntPtr dest_size);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_pipeline_new(string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_element_factory_make(string factoryname, string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_message_parse_error(IntPtr msg, out IntPtr err, out IntPtr debug);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_message_get_stream_status_object(IntPtr raw);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern GstStateChangeReturn gst_element_set_state(IntPtr pipeline, GstState gST_STATE_PLAYING);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_parse_launch(string cmdline, out IntPtr error);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bus_timed_pop_filtered(IntPtr bus, ulong gST_CLOCK_TIME_NONE,
                GstMessageType gstMessageType);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_element_get_bus(IntPtr pipeline);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_debug_bin_to_dot_file(IntPtr pipeline, GstDebugGraphDetails details,
                string file_name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_message_set_stream_status_object(IntPtr raw, IntPtr value);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_app_sink_try_pull_sample(IntPtr appsink,
                GstClockTime timeout);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_app_sink_get_caps(IntPtr appsink);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_max_buffers(IntPtr appsink, guint max);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bin_get_by_name(IntPtr pipeline, string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_sample_get_buffer(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_sample_get_caps(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_sample_get_info(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern
                StringBuilder
                gst_structure_to_string(IntPtr structure);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool
                gst_structure_get_int(IntPtr structure,
                    string fieldname,
                    out int value);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_caps_get_structure(IntPtr caps,
                    guint index);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern
                IntPtr gst_caps_to_string(IntPtr caps);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_buffer_map(IntPtr buffer, out GstMapInfo info, GstMapFlags GstMapFlags);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_buffer_unmap(IntPtr buffer, out GstMapInfo info);

            public static void gst_sample_unref(IntPtr sample)
            {
                gst_mini_object_unref(sample);
            }

            public static void gst_buffer_unref(IntPtr buffer)
            {
                gst_mini_object_unref(buffer);
            }

            [DllImport(lib, CallingConvention = CallingConvention.StdCall)]
            public static extern void
                gst_caps_unref(IntPtr caps);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_structure_free(IntPtr structure);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void
                gst_mini_object_unref(IntPtr mini_object);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_app_sink_is_eos(IntPtr appsink);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_drop(IntPtr appsink, bool v);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_callbacks(IntPtr appsink, GstAppSinkCallbacks callbacks,
                IntPtr user_data, IntPtr notify);
        }

        public static class LinuxNativeMethods
        {
            public const string lib = "libgstreamer-1.0.so.0";

            public const string applib = "libgstapp-1.0.so.0";

            public const string gliblib = "libglib-2.0.so.0";

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_object_unref(IntPtr obj);

            [DllImport(gliblib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void g_error_free(IntPtr error);

            [DllImport(gliblib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void g_free(IntPtr mem);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_init(ref int argc, ref IntPtr[] argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_init(IntPtr argc, IntPtr argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_init(ref int argc, string[] argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_init_check(ref int argc, ref IntPtr[] argv, out IntPtr error);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_init_check(IntPtr argc, IntPtr argv, out IntPtr error);


            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_version(out guint major,
                out guint minor,
                out guint micro,
                out guint nano);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_version_string();

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern UIntPtr gst_buffer_extract(IntPtr raw, UIntPtr offset, byte[] dest, UIntPtr size);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bus_timed_pop_filtered(IntPtr raw, ulong timeout, int types);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_buffer_extract_dup(IntPtr raw, UIntPtr offset, UIntPtr size, out IntPtr dest,
                out UIntPtr dest_size);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_pipeline_new(string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_element_factory_make(string factoryname, string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_message_parse_error(IntPtr msg, out IntPtr err, out IntPtr debug);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_message_get_stream_status_object(IntPtr raw);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern GstStateChangeReturn gst_element_set_state(IntPtr pipeline, GstState gST_STATE_PLAYING);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_parse_launch(string cmdline, out IntPtr error);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bus_timed_pop_filtered(IntPtr bus, ulong gST_CLOCK_TIME_NONE,
                GstMessageType gstMessageType);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_element_get_bus(IntPtr pipeline);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_debug_bin_to_dot_file(IntPtr pipeline, GstDebugGraphDetails details,
                string file_name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_message_set_stream_status_object(IntPtr raw, IntPtr value);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_app_sink_try_pull_sample(IntPtr appsink,
                GstClockTime timeout);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_app_sink_get_caps(IntPtr appsink);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_max_buffers(IntPtr appsink, guint max);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bin_get_by_name(IntPtr pipeline, string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_sample_get_buffer(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_sample_get_caps(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_sample_get_info(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern
                StringBuilder
                gst_structure_to_string(IntPtr structure);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool
                gst_structure_get_int(IntPtr structure,
                    string fieldname,
                    out int value);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_caps_get_structure(IntPtr caps,
                    guint index);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern
                IntPtr gst_caps_to_string(IntPtr caps);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_buffer_map(IntPtr buffer, out GstMapInfo info, GstMapFlags GstMapFlags);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_buffer_unmap(IntPtr buffer, out GstMapInfo info);

            public static void gst_sample_unref(IntPtr sample)
            {
                gst_mini_object_unref(sample);
            }

            public static void gst_buffer_unref(IntPtr buffer)
            {
                gst_mini_object_unref(buffer);
            }

            [DllImport(lib, CallingConvention = CallingConvention.StdCall)]
            public static extern void
                gst_caps_unref(IntPtr caps);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_structure_free(IntPtr structure);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void
                gst_mini_object_unref(IntPtr mini_object);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_app_sink_is_eos(IntPtr appsink);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_drop(IntPtr appsink, bool v);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_callbacks(IntPtr appsink, GstAppSinkCallbacks callbacks,
                IntPtr user_data, IntPtr notify);
        }

        public static class WinNativeMethods
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]

            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetDllDirectory(string lpPathName);

            public const uint LOAD_LIBRARY_SEARCH_DEFAULT_DIRS = 0x00001000;

            [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
            public static extern bool SetDefaultDllDirectories(uint DirectoryFlags);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern int AddDllDirectory(string NewDirectory);

            [DllImport("kernel32", SetLastError = true)]
            public static extern IntPtr LoadLibrary(string lpFileName);

            public const uint LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR = 0x00000100;

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hFile, uint dwFlags);

            // official MSVC builds (gstreamer.freedesktop.org); the old MinGW builds used a "lib" prefix
            public const string lib = "gstreamer-1.0-0.dll";

            public const string applib = "gstapp-1.0-0.dll";

            public const string gliblib = "glib-2.0-0.dll";

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_object_unref(IntPtr obj);

            [DllImport(gliblib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void g_error_free(IntPtr error);

            [DllImport(gliblib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void g_free(IntPtr mem);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_init(ref int argc, ref IntPtr[] argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_init(IntPtr argc, IntPtr argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
            public static extern void gst_init(ref int argc, string[] argv);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_init_check(ref int argc, ref IntPtr[] argv, out IntPtr error);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_init_check(IntPtr argc, IntPtr argv, out IntPtr error);


            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_version(out guint major,
                out guint minor,
                out guint micro,
                out guint nano);

            [DllImport (lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_version_string ();

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern UIntPtr gst_buffer_extract(IntPtr raw, UIntPtr offset, byte[] dest, UIntPtr size);



            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bus_timed_pop_filtered(IntPtr raw, ulong timeout, int types);


            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_buffer_extract_dup(IntPtr raw, UIntPtr offset, UIntPtr size, out IntPtr dest,
                out UIntPtr dest_size);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_pipeline_new(string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_element_factory_make(string factoryname, string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_message_parse_error(IntPtr msg, out IntPtr err, out IntPtr debug);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_message_get_stream_status_object(IntPtr raw);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern GstStateChangeReturn gst_element_set_state(IntPtr pipeline, GstState gST_STATE_PLAYING);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_parse_launch(string cmdline, out IntPtr error);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bus_timed_pop_filtered(IntPtr bus, ulong gST_CLOCK_TIME_NONE,
                GstMessageType gstMessageType);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_element_get_bus(IntPtr pipeline);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_debug_bin_to_dot_file(IntPtr pipeline, GstDebugGraphDetails details,
                string file_name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_message_set_stream_status_object(IntPtr raw, IntPtr value);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_app_sink_try_pull_sample(IntPtr appsink,
                GstClockTime timeout);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_app_sink_get_caps(IntPtr appsink);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_max_buffers(IntPtr appsink, guint max);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_bin_get_by_name(IntPtr pipeline, string name);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr gst_sample_get_buffer(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_sample_get_caps(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_sample_get_info(IntPtr sample);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern
                StringBuilder
                gst_structure_to_string(IntPtr structure);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool
                gst_structure_get_int(IntPtr structure,
                    string fieldname,
                    out int value);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr
                gst_caps_get_structure(IntPtr caps,
                    guint index);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern
                IntPtr gst_caps_to_string(IntPtr caps);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_buffer_map(IntPtr buffer, out GstMapInfo info, GstMapFlags GstMapFlags);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_buffer_unmap(IntPtr buffer, out GstMapInfo info);

            public static void gst_sample_unref(IntPtr sample)
            {
                gst_mini_object_unref(sample);
            }

            public static void gst_buffer_unref(IntPtr buffer)
            {
                gst_mini_object_unref(buffer);
            }

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void
                gst_caps_unref(IntPtr caps);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_structure_free(IntPtr structure);

            [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void
                gst_mini_object_unref(IntPtr mini_object);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern bool gst_app_sink_is_eos(IntPtr appsink);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_drop(IntPtr appsink, bool v);

            [DllImport(applib, CallingConvention = CallingConvention.Cdecl)]
            public static extern void gst_app_sink_set_callbacks(IntPtr appsink, GstAppSinkCallbacks callbacks,
                IntPtr user_data, IntPtr notify);
        }
#pragma warning restore IDE1006 // Naming Styles

        public const UInt64 GST_CLOCK_TIME_NONE = 18446744073709551615;

        public const UInt64 G_USEC_PER_SEC = 1000000;
        public const UInt64 GST_SECOND = ((G_USEC_PER_SEC * (1000)));

        [StructLayout(LayoutKind.Sequential, Size = 200)]
        public struct GstMapInfo
        {
            public IntPtr memory;
            public GstMapFlags flags;
            public IntPtr data;
            public gsize size;

            public gsize maxsize;
        }

        public delegate void eos(IntPtr sink, IntPtr user_data);

        public delegate GstFlowReturn new_preroll(IntPtr sink, IntPtr user_data);

        public delegate GstFlowReturn new_buffer(IntPtr sink, IntPtr user_data);

        public delegate GstFlowReturn new_buffer_list(IntPtr sink, IntPtr user_data);

        public struct GstAppSinkCallbacks
        {
            public eos eos; //void (* eos) (GstAppSink* sink, gpointer user_data);
            public new_preroll new_preroll; //GstFlowReturn(*new_preroll)      (GstAppSink* sink, gpointer user_data);
            public new_buffer new_buffer; //GstFlowReturn(*new_buffer)       (GstAppSink* sink, gpointer user_data);

            public IntPtr _gst_reserved1;
            public IntPtr _gst_reserved2;
            public IntPtr _gst_reserved3;
            public IntPtr _gst_reserved4;
        }

        public enum GstFlowReturn
        {
            /* custom success starts here */
            GST_FLOW_CUSTOM_SUCCESS_2 = 102,
            GST_FLOW_CUSTOM_SUCCESS_1 = 101,
            GST_FLOW_CUSTOM_SUCCESS = 100,

            /* core predefined */
            GST_FLOW_RESEND = 1,
            GST_FLOW_OK = 0,

            /* expected failures */
            GST_FLOW_NOT_LINKED = -1,
            GST_FLOW_WRONG_STATE = -2,

            /* error cases */
            GST_FLOW_UNEXPECTED = -3,
            GST_FLOW_NOT_NEGOTIATED = -4,
            GST_FLOW_ERROR = -5,
            GST_FLOW_NOT_SUPPORTED = -6,

            /* custom error starts here */
            GST_FLOW_CUSTOM_ERROR = -100,
            GST_FLOW_CUSTOM_ERROR_1 = -101,
            GST_FLOW_CUSTOM_ERROR_2 = -102
        }


        public enum GstDebugGraphDetails
        {

            GST_DEBUG_GRAPH_SHOW_MEDIA_TYPE = (1 << 0),

            GST_DEBUG_GRAPH_SHOW_CAPS_DETAILS = (1 << 1),

            GST_DEBUG_GRAPH_SHOW_NON_DEFAULT_PARAMS = (1 << 2),

            GST_DEBUG_GRAPH_SHOW_STATES = (1 << 3),

            GST_DEBUG_GRAPH_SHOW_FULL_PARAMS = (1 << 4),

            GST_DEBUG_GRAPH_SHOW_ALL = ((1 << 4) - 1),

            GST_DEBUG_GRAPH_SHOW_VERBOSE = (-1)

        }

        public enum GstMapFlags
        {
            GST_MAP_READ = 1,
            GST_MAP_WRITE = 2,
            GST_MAP_FLAG_LAST = 65536
        }

        public enum GstState
        {
            GST_STATE_VOID_PENDING = 0,
            GST_STATE_NULL = 1,
            GST_STATE_READY = 2,
            GST_STATE_PAUSED = 3,
            GST_STATE_PLAYING = 4
        }

        public enum GstStateChangeReturn
        {
            GST_STATE_CHANGE_FAILURE = 0,
            GST_STATE_CHANGE_SUCCESS = 1,
            GST_STATE_CHANGE_ASYNC = 2,
            GST_STATE_CHANGE_NO_PREROLL = 3
        }

        public enum GstMessageType
        {
            GST_MESSAGE_UNKNOWN = 0,
            GST_MESSAGE_EOS = (1 << 0),
            GST_MESSAGE_ERROR = (1 << 1),
            GST_MESSAGE_WARNING = (1 << 2),
            GST_MESSAGE_INFO = (1 << 3),
            GST_MESSAGE_TAG = (1 << 4),
            GST_MESSAGE_BUFFERING = (1 << 5),
            GST_MESSAGE_STATE_CHANGED = (1 << 6),
            GST_MESSAGE_STATE_DIRTY = (1 << 7),
            GST_MESSAGE_STEP_DONE = (1 << 8),
            GST_MESSAGE_CLOCK_PROVIDE = (1 << 9),
            GST_MESSAGE_CLOCK_LOST = (1 << 10),
            GST_MESSAGE_NEW_CLOCK = (1 << 11),
            GST_MESSAGE_STRUCTURE_CHANGE = (1 << 12),
            GST_MESSAGE_STREAM_STATUS = (1 << 13),
            GST_MESSAGE_APPLICATION = (1 << 14),
            GST_MESSAGE_ELEMENT = (1 << 15),
            GST_MESSAGE_SEGMENT_START = (1 << 16),
            GST_MESSAGE_SEGMENT_DONE = (1 << 17),
            GST_MESSAGE_DURATION = (1 << 18),
            GST_MESSAGE_LATENCY = (1 << 19),
            GST_MESSAGE_ASYNC_START = (1 << 20),
            GST_MESSAGE_ASYNC_DONE = (1 << 21),
            GST_MESSAGE_REQUEST_STATE = (1 << 22),
            GST_MESSAGE_STEP_START = (1 << 23),
            GST_MESSAGE_QOS = (1 << 24),
            GST_MESSAGE_PROGRESS = (1 << 25),
            GST_MESSAGE_ANY = ~0
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct GError
        {
            public UInt32 domain; // typedef guint32 GQuark;
            public int code;
            public string message;
        }

        // GStreamer installed by DownloadGStreamer on Windows: the official MSVC build
        public const string WindowsVersion = "1.28.9";

        // the official MSVC builds are linked with toolset 14.44 and need at least that VC++ runtime
        public static readonly Version MinVcRuntime = new Version(14, 44);

        public const string VcRuntimeUrlX64 = "https://aka.ms/vc14/vc_redist.x64.exe";
        public const string VcRuntimeUrlX86 = "https://aka.ms/vc14/vc_redist.x86.exe";

        // the last error the pipeline reported
        public string LastError { get; private set; }

        private static readonly object initLock = new object();
        private static bool initialised;

        // GstMiniObject, the head of GstMessage: the message type follows it
        [StructLayout(LayoutKind.Sequential)]
        private struct GstMiniObject
        {
            public IntPtr type;
            public int refcount;
            public int lockstate;
            public uint flags;
            public IntPtr copy;
            public IntPtr dispose;
            public IntPtr free;
            public uint priv_uint;
            public IntPtr priv_pointer;
        }

        private static readonly int MessageTypeOffset = Marshal.SizeOf(typeof(GstMiniObject));

        [HandleProcessCorruptedStateExceptions, SecurityCritical]
        public Thread Start(string stringpipeline)
        {
            Stop();
            var run = new RunState();
            _run = run;
            _backgroundWorker = new Thread(() => ThreadStart(stringpipeline, run)) {IsBackground = true, Name = "gstreamer"};
            _backgroundWorker.Start();

            return _backgroundWorker;
        }

        [HandleProcessCorruptedStateExceptions, SecurityCritical]
        private static bool Init()
        {
            lock (initLock)
            {
                if (initialised)
                    return true;

                // GStreamer's own messages go to the console; 2 = errors and warnings
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GST_DEBUG")))
                    Environment.SetEnvironmentVariable("GST_DEBUG", "*:2");

                try
                {
                    NativeMethods.gst_version(out uint v1, out uint v2, out uint v3, out uint v4);
                    log.InfoFormat("GStreamer {0}.{1}.{2}.{3}", v1, v2, v3, v4);
                }
                catch (DllNotFoundException ex)
                {
                    CustomMessageBox.Show("The file was not found at " + GstLaunch +
                                          "\nPlease verify permissions " + ex.ToString());
                    return false;
                }
                catch (BadImageFormatException)
                {
                    CustomMessageBox.Show("The incorrect exe architecture has been detected at " + GstLaunch +
                                          "\nPlease install gstreamer for the correct architecture");
                    return false;
                }

                if (!NativeMethods.gst_init_check(IntPtr.Zero, IntPtr.Zero, out IntPtr error))
                {
                    log.Error("gst_init_check: " + NativeMethods.TakeGError(error));
                    return false;
                }

                initialised = true;
                return true;
            }
        }

        [HandleProcessCorruptedStateExceptions, SecurityCritical]
        void ThreadStart(string stringpipeline, RunState run)
        {
            if (Init())
            {
                var retryDelay = 1000;
                while (run.ShouldRun && RunPipeline(stringpipeline, run))
                {
                    // the pipeline failed, e.g. the camera is not up yet or the link dropped: start it again
                    log.InfoFormat("GStreamer restart in {0} ms", retryDelay);
                    for (int waited = 0; waited < retryDelay && run.ShouldRun; waited += 100)
                        Thread.Sleep(100);
                    retryDelay = Math.Min(retryDelay * 2, 5000);
                }
            }

            // cleanup; a thread that Stop gave up on must not blank the video of the run that replaced it
            if (_run == run)
                _onNewImage?.Invoke(null, null);

            log.Info("Gstreamer Exit");
        }

        // runs the pipeline until Stop, an error or the end of the stream; true = it failed and is worth a restart
        [HandleProcessCorruptedStateExceptions, SecurityCritical]
        private bool RunPipeline(string stringpipeline, RunState run)
        {
            log.InfoFormat("GStreamer parse {0}", stringpipeline);
            var pipeline = NativeMethods.gst_parse_launch(stringpipeline, out IntPtr error);
            // with a recoverable parse error (e.g. an unknown element in the middle) there is still a
            // pipeline, which then fails at once: run it, but do not restart it
            var parseError = error != IntPtr.Zero;
            if (parseError)
            {
                LastError = NativeMethods.TakeGError(error);
                log.Error("gst_parse_launch: " + LastError);
            }

            // a syntax error or a missing element: starting again will not help
            if (pipeline == IntPtr.Zero)
                return false;

            var appsink = IntPtr.Zero;
            var bus = IntPtr.Zero;
            try
            {
                NativeMethods.gst_debug_bin_to_dot_file(pipeline, GstDebugGraphDetails.GST_DEBUG_GRAPH_SHOW_ALL,
                    "pipeline");
                log.Info("graphviz of pipeline is at " + Path.GetTempPath() + "pipeline.dot");

                // appsink is part of the parse launch
                appsink = NativeMethods.gst_bin_get_by_name(pipeline, "outsink");
                if (appsink != IntPtr.Zero)
                {
                    NativeMethods.gst_app_sink_set_drop(appsink, true);
                    NativeMethods.gst_app_sink_set_max_buffers(appsink, 1);
                }

                bus = NativeMethods.gst_element_get_bus(pipeline);

                if (NativeMethods.gst_element_set_state(pipeline, GstState.GST_STATE_PLAYING) ==
                    GstStateChangeReturn.GST_STATE_CHANGE_FAILURE)
                {
                    // the reason is on the bus
                    PopBus(bus, 0);
                    return !parseError;
                }

                var firstFrame = true;
                var frameErrors = 0;
                while (run.ShouldRun)
                {
                    if (appsink != IntPtr.Zero)
                    {
                        var sample = NativeMethods.gst_app_sink_try_pull_sample(appsink, GST_SECOND / 10);
                        if (sample != IntPtr.Zero)
                        {
                            try
                            {
                                DeliverFrame(sample);
                                frameErrors = 0;
                            }
                            catch (Exception ex)
                            {
                                log.Error(ex);
                                if (++frameErrors > 12)
                                    return false;
                            }
                            finally
                            {
                                NativeMethods.gst_sample_unref(sample);
                            }

                            if (firstFrame)
                            {
                                firstFrame = false;
                                // after negotiation: shows the decoder decodebin picked
                                NativeMethods.gst_debug_bin_to_dot_file(pipeline,
                                    GstDebugGraphDetails.GST_DEBUG_GRAPH_SHOW_ALL, "pipeline-playing");
                            }
                        }
                    }

                    var ended = PopBus(bus, appsink == IntPtr.Zero ? GST_SECOND / 10 : 0);
                    if (ended != null)
                        return ended.Value && !parseError;
                }

                return false;
            }
            finally
            {
                NativeMethods.gst_element_set_state(pipeline, GstState.GST_STATE_NULL);
                NativeMethods.gst_object_unref(appsink);
                NativeMethods.gst_object_unref(bus);
                NativeMethods.gst_object_unref(pipeline);
            }
        }

        // null = nothing on the bus, true = an error, false = end of stream
        private bool? PopBus(IntPtr bus, ulong timeout)
        {
            var msg = NativeMethods.gst_bus_timed_pop_filtered(bus, timeout,
                (int)(GstMessageType.GST_MESSAGE_ERROR | GstMessageType.GST_MESSAGE_EOS));
            if (msg == IntPtr.Zero)
                return null;

            try
            {
                var type = (GstMessageType)Marshal.ReadInt32(msg, MessageTypeOffset);
                if (type == GstMessageType.GST_MESSAGE_EOS)
                {
                    log.Info("GStreamer end of stream");
                    return false;
                }

                LastError = NativeMethods.ParseErrorMessage(msg);
                log.Error("GStreamer error: " + LastError);
                return true;
            }
            finally
            {
                NativeMethods.gst_mini_object_unref(msg);
            }
        }

        private void DeliverFrame(IntPtr sample)
        {
            var caps = NativeMethods.gst_sample_get_caps(sample);
            var caps_s = NativeMethods.gst_caps_get_structure(caps, 0);
            NativeMethods.gst_structure_get_int(caps_s, "width", out int width);
            NativeMethods.gst_structure_get_int(caps_s, "height", out int height);

            var buffer = NativeMethods.gst_sample_get_buffer(sample);
            if (buffer == IntPtr.Zero || width <= 0 || height <= 0)
                return;

            if (!NativeMethods.gst_buffer_map(buffer, out GstMapInfo info, GstMapFlags.GST_MAP_READ))
                return;

            try
            {
                // BGRA / BGRx rows can be padded: then the mapped size is a whole number of longer rows
                // (GstMapInfo.size is only laid out right for 64 bit, where gsize is 8 bytes)
                var stride = 4 * width;
                if (IntPtr.Size == 8)
                {
                    var size = (long)info.size;
                    if (size < (long)stride * height)
                        return;
                    if (size % height == 0 && size / height % 4 == 0)
                        stride = (int)(size / height);
                }

                var data = info.data;
                var packed = 4 * width;
                if (stride != packed)
                {
                    // Bitmap ignores the stride it is given and the handlers expect rows of 4 * width bytes
                    if (packed * height > _packedSize)
                    {
                        _packed = Marshal.AllocHGlobal(packed * height);
                        _packedSize = packed * height;
                    }

                    PackRows(info.data, stride, _packed, width, height);
                    data = _packed;
                }

                _onNewImage?.Invoke(null, new Bitmap(width, height, packed, SkiaSharp.SKColorType.Bgra8888, data));
            }
            finally
            {
                NativeMethods.gst_buffer_unmap(buffer, out info);
            }
        }

        // copies BGRA rows of srcStride bytes into rows of 4 * width bytes
        public static void PackRows(IntPtr src, int srcStride, IntPtr dst, int width, int height)
        {
            var packed = 4 * width;
            var row = new byte[packed];
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(src + y * srcStride, row, 0, packed);
                Marshal.Copy(row, 0, dst + y * packed, packed);
            }
        }

        ~GStreamer()
        {
            Stop();
        }

        static GStreamer()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                return;

            var dll = WindowsRuntimeDirs().Select(a => Path.Combine(a, "bin", WinNativeMethods.lib))
                .FirstOrDefault(File.Exists);
            if (dll != null)
                SetGSTPath(dll);
        }

        private static void SetGSTPath(string gstdir)
        {
            var orig = gstdir;

            if (!File.Exists(gstdir))
                return;

            var bindir = Path.GetDirectoryName(gstdir);
            gstdir = Path.GetDirectoryName(bindir);

            // Prepend native path to environment path, to ensure the
            // right libs are being used. - worsk in 461, break in 48
            var path = Environment.GetEnvironmentVariable("PATH");
            if (!path.Contains(bindir))
            {
                path = bindir + ";" + path;

                Environment.SetEnvironmentVariable("PATH", path);
            }

            Environment.SetEnvironmentVariable("GSTREAMER_ROOT", gstdir);

            Environment.SetEnvironmentVariable("GST_DEBUG_DUMP_DOT_DIR", Path.GetTempPath());

            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                return;

            Environment.SetEnvironmentVariable(WindowsRootVariable, gstdir);

            try
            {
                // fix for 48
                WinNativeMethods.SetDefaultDllDirectories(WinNativeMethods.LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
                WinNativeMethods.AddDllDirectory(bindir);
                // by full path, so the DllImports bind to this copy and not to another GStreamer on the system
                foreach (var dll in new[] {orig, Path.Combine(bindir, WinNativeMethods.applib), Path.Combine(bindir, WinNativeMethods.gliblib)})
                {
                    if (WinNativeMethods.LoadLibraryEx(dll, IntPtr.Zero,
                            WinNativeMethods.LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR |
                            WinNativeMethods.LOAD_LIBRARY_SEARCH_DEFAULT_DIRS) == IntPtr.Zero)
                        log.Error("LoadLibraryEx failed " + dll + " " + Marshal.GetLastWin32Error());
                }
            }
            catch (Exception ex)
            {
                log.Error(ex);
            }
        }

        private static string WindowsArch => Environment.Is64BitProcess ? "x86_64" : "x86";

        private static string WindowsRootVariable =>
            Environment.Is64BitProcess ? "GSTREAMER_1_0_ROOT_MSVC_X86_64" : "GSTREAMER_1_0_ROOT_MSVC_X86";

        // where DownloadGStreamer installs the runtime
        public static string WindowsInstallDir =>
            Path.Combine(Settings.GetDataDirectory(), "gstreamer", "1.0", "msvc_" + WindowsArch);

        // Windows runtimes in the order they are used: MP's own install, a copy next to the exe,
        // then a GStreamer installed on the system
        private static IEnumerable<string> WindowsRuntimeDirs()
        {
            var arch = "msvc_" + WindowsArch;

            yield return WindowsInstallDir;
            yield return Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "gstreamer",
                "1.0", arch);
            if (!string.IsNullOrEmpty(Settings.CustomUserDataDirectory))
                yield return Path.Combine(Settings.CustomUserDataDirectory, "gstreamer", "1.0", arch);

            foreach (var target in new[]
                         {EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine})
            {
                string root = null;
                try
                {
                    root = Environment.GetEnvironmentVariable(WindowsRootVariable, target);
                }
                catch
                {
                }

                if (!string.IsNullOrEmpty(root))
                    yield return root;
            }

            // installer defaults: per user, all users, and the old MSI installer
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "gstreamer", "1.0", arch);
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "gstreamer",
                "1.0", arch);
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.IsReady && drive.DriveType == DriveType.Fixed)
                    yield return Path.Combine(drive.RootDirectory.Name, "gstreamer", "1.0", arch);
            }
        }

        public static string GstLaunch
        {
            get { return Settings.Instance["gstlaunchexe"]; }
            set { Settings.Instance["gstlaunchexe"] = value; }
        }

        public static bool GstLaunchExists
        {
            get
            {
                if (Android)
                    return true;
                return File.Exists(GstLaunch);
            }
        }

        public static string LookForGstreamer()
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                return LookForWindowsGstreamer();

            List<string> dirs = new List<string>
            {
                // linux
                "/usr/lib/x86_64-linux-gnu",
                // rpi
                "/usr/lib/arm-linux-gnueabihf",
                // current
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location),
                // settings
                Settings.GetDataDirectory(),
                // custom settings
                Settings.CustomUserDataDirectory,
                // sitl bindle
                GStreamer.BundledPath
            };

            foreach (var dir in dirs)
            {
                log.Info($"look in dir {dir}");
                if (Directory.Exists(dir))
                {
                    var ans = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories).Where(a => a.ToLower().Contains("libgstreamer-1.0.so.0") || a.ToLower().Contains("libgstreamer_android.so")).ToArray();

                    if (ans.Length > 0)
                    {
                        log.Info("Found gstreamer " + ans.First());
                        SetGSTPath(ans.First());
                        try
                        {
                            uint v1 = 0, v2 = 0, v3 = 0, v4 = 0;
                            NativeMethods.gst_version(out v1, out v2, out v3, out v4);

                            log.InfoFormat("GStreamer {0}.{1}.{2}.{3}", v1, v2, v3, v4);
                        }
                        catch (Exception ex)
                        {
                            log.Error(ex);
                            return "";
                        }

                        return ans.First();
                    }
                }
            }

            log.Info("No gstreamer found");
            return "";
        }

        private static string LookForWindowsGstreamer()
        {
            foreach (var dir in WindowsRuntimeDirs())
            {
                var dll = Path.Combine(dir, "bin", WinNativeMethods.lib);
                log.Info($"look for {dll}");
                if (!File.Exists(dll))
                    continue;

                log.Info("Found gstreamer " + dll);
                SetGSTPath(dll);
                try
                {
                    NativeMethods.gst_version(out uint v1, out uint v2, out uint v3, out uint v4);
                    log.InfoFormat("GStreamer {0}.{1}.{2}.{3}", v1, v2, v3, v4);
                }
                catch (Exception ex)
                {
                    log.Error(ex);
                    return "";
                }

                return dll;
            }

            log.Info("No gstreamer found");
            return "";
        }

        // custom search path for .so
        public static string BundledPath { get; set; }
        public static bool Android { get; set; }

        // Stop runs on the UI thread (menu, closing MP); a pipeline can block in set_state(NULL) much longer,
        // e.g. rtspsrc against a camera that went away
        private const int StopTimeout = 5000;

        public void Stop()
        {
            _run.ShouldRun = false;
            var worker = _backgroundWorker;
            if (worker != null && worker != Thread.CurrentThread && !worker.Join(StopTimeout))
                log.WarnFormat("GStreamer thread did not stop within {0} ms, left to end in the background",
                    StopTimeout);
        }

        // version of the VC++ runtime in the system folder, null if there is none
        public static Version VcRuntimeVersion()
        {
            try
            {
                var file = Path.Combine(Environment.SystemDirectory, "msvcp140.dll");
                if (!File.Exists(file))
                    return null;
                var info = FileVersionInfo.GetVersionInfo(file);
                return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
            }
            catch (Exception ex)
            {
                log.Error(ex);
                return null;
            }
        }

        public static bool VcRuntimeOk()
        {
            var version = VcRuntimeVersion();
            return version != null && version >= MinVcRuntime;
        }

        // an older runtime is already loaded (GDAL loads one at startup) and stays until Mission Planner restarts,
        // also after a newer one was installed
        public static bool VcRuntimeRestartNeeded()
        {
            try
            {
                using (var process = Process.GetCurrentProcess())
                    return process.Modules.Cast<ProcessModule>()
                        .Where(m => m.ModuleName.Equals("msvcp140.dll", StringComparison.OrdinalIgnoreCase))
                        .Any(m => new Version(m.FileVersionInfo.FileMajorPart, m.FileVersionInfo.FileMinorPart) <
                                  MinVcRuntime);
            }
            catch (Exception ex)
            {
                log.Error(ex);
                return false;
            }
        }

        // downloads the official installer from gstreamer.freedesktop.org, checks its SHA-256 and installs
        // the runtime for this user only (no admin rights, no environment variables or registry entries)
        // into WindowsInstallDir
        public static void DownloadGStreamer(Action<int, string> status = null)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                return;
            if (RuntimeInformation.OSArchitecture == Architecture.Arm || RuntimeInformation.OSArchitecture == Architecture.Arm64)
                return;

            var name = $"gstreamer-1.0-msvc-{WindowsArch}-{WindowsVersion}.exe";
            var url = $"https://gstreamer.freedesktop.org/data/pkg/windows/{WindowsVersion}/msvc/{name}";
            var installer = Path.Combine(Settings.GetDataDirectory(), name);
            var target = WindowsInstallDir;

            try
            {
                status?.Invoke(0, "Downloading checksum..");
                var sumfile = installer + ".sha256sum";
                if (!Download.getFilefromNet(url + ".sha256sum", sumfile))
                    throw new Exception("Could not download " + url + ".sha256sum");
                var expected = File.ReadAllText(sumfile).Trim().Split(' ', '\t', '*')[0].ToLowerInvariant();
                File.Delete(sumfile);

                var retry = 3;
                while (true)
                {
                    status?.Invoke(0, "Downloading " + name + "..");
                    if (Download.getFilefromNet(url, installer,
                            status: (p, s) => status?.Invoke(p * 80 / 100, s)) &&
                        Sha256(installer) == expected)
                        break;

                    TryDelete(installer);
                    if (--retry == 0)
                        throw new Exception("Download failed or the SHA-256 of " + name + " does not match");
                    status?.Invoke(0, "Retry");
                }

                status?.Invoke(80, "Installing GStreamer " + WindowsVersion + "..");
                var args = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /portable=1 /TYPE=runtime " +
                           $"/DIR=\"{target}\" /LOG=\"{installer}.log\"";
                using (var process = Process.Start(new ProcessStartInfo(installer, args) {UseShellExecute = false}))
                {
                    if (!process.WaitForExit(15 * 60 * 1000))
                        throw new Exception("The GStreamer installer did not finish");
                    if (process.ExitCode != 0)
                        throw new Exception("The GStreamer installer failed with exit code " + process.ExitCode +
                                            ", see " + installer + ".log");
                }

                if (!File.Exists(Path.Combine(target, "bin", WinNativeMethods.lib)))
                    throw new Exception("GStreamer is not in " + target + " after the install, see " + installer + ".log");

                TryDelete(installer);
                TryDelete(installer + ".log");
                RemoveOldMinGWRuntime();

                status?.Invoke(100, "Done.");
            }
            catch (Exception ex)
            {
                log.Error(ex);
                TryDelete(installer);
                status?.Invoke(-1, "Error installing GStreamer: " + ex.Message);
            }
        }

        private static string Sha256(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        // the MinGW 1.14 build that older versions downloaded into the data directory
        private static void RemoveOldMinGWRuntime()
        {
            try
            {
                var data = Settings.GetDataDirectory();
                foreach (var zip in Directory.GetFiles(data, "gstreamer-1.0-x86*-1.14.4.zip"))
                    TryDelete(zip);
                var old = Path.Combine(data, "gstreamer", "1.0", Environment.Is64BitProcess ? "x86_64" : "x86");
                if (File.Exists(Path.Combine(old, "bin", "libgstreamer-1.0-0.dll")))
                    Directory.Delete(old, true);
            }
            catch (Exception ex)
            {
                log.Error(ex);
            }
        }

        private static void TryDelete(string file)
        {
            try
            {
                if (File.Exists(file))
                    File.Delete(file);
            }
            catch
            {
            }
        }
    }
}
