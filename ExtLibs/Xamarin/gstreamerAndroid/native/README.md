# GStreamer for Android

`Jars/android-tutorial-5-debug.aar` carries GStreamer for the Android app: `libgstreamer_android.so`
(GStreamer and its plugins in one library), the `org.freedesktop.gstreamer.GStreamer` class whose
`Init(Context)` `MainActivity` calls, the `androidmedia` callbacks (hardware decoding through
MediaCodec), fonts and CA certificates. It started as GStreamer's android-tutorial-5 example, which
is why the tutorial classes and `libtutorial-5.so` are in it too (only `AndroidApp1` uses them).

Current version: **GStreamer 1.28.9** from the official Android release, built with NDK r29.

## Rebuilding

1. On Linux (WSL works), with `curl`, `unzip`, `python3`:
   `./build.sh [workdir]`
   Downloads NDK r29 and `gstreamer-1.0-android-universal-<version>.tar.xz` (checked against their
   SHA-256), builds all four ABIs with `ndk-build`, and writes the NDK's `libc++_shared.so` into
   `../../Xamarin.Android/lib/<abi>/`.
2. Anywhere with Python, a JDK and the Android SDK platform jar:
   `python assemble_aar.py Jars/android-tutorial-5-debug.aar <workdir>/tutorial5 <sdk>/platforms/android-33/android.jar <jdk>/bin/javac Jars/android-tutorial-5-debug.aar`
   Keeps the tutorial / FileDialog classes and the resources of the existing aar, and replaces the
   native libraries, the GStreamer Java classes and the assets.

## Things that are not obvious

- **API 24.** GStreamer's Android release is built for Android 7.0 (Cerbero's `ANDROID_NOUGAT`);
  `minSdkVersion` of the app is 24 for that reason.
- **libc++_shared.so** comes from the app project (`Xamarin.Android/lib/<abi>`), not from this aar.
  GStreamer's prebuilt libraries need the libc++ of the NDK they were built with; GDAL for Android
  ships an older one, and the first copy that goes into the APK wins (warning XA4301). The newer
  libc++ is backward compatible, so GDAL runs on it too.
- **Rust and LCEVC plugins are left out.** Their pkg-config files list libraries that
  `gstreamer-1.0.mk` passes to the linker without `-l`; `build.sh` filters them out of the plugin
  list (nothing in Mission Planner uses them).
- **`gstreamer-app-1.0` in `GSTREAMER_EXTRA_DEPS`.** Mission Planner calls `gst_app_sink_*`
  directly; without it only the parts the plugins use are linked in and those functions are not
  exported.
- **Assets** (fonts, CA certificates) are in the aar's `assets/`; the old aar had them inside
  `classes.jar`, where `GStreamer.Init` could not find them.
