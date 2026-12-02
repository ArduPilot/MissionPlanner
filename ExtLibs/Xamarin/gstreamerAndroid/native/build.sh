#!/bin/bash
# Builds the native part of Jars/android-tutorial-5-debug.aar against the official GStreamer Android
# release, on Linux (WSL works). See README.md for the second step (assemble_aar.py).
#
#   ./build.sh [workdir]     default workdir: ~/gst-android-build
set -e
GST_VERSION=1.28.9
GST_SHA256=04ca3f41c8fc7359c4f92f3705ffee0533890b1f5ea94a49509f1ede0d241a53
NDK=android-ndk-r29
NDK_SHA256=4abbbcdc842f3d4879206e9695d52709603e52dd68d3c1fff04b3b5e7a308ecf

here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../../../.." && pwd)
w=${1:-$HOME/gst-android-build}
mkdir -p "$w"
cd "$w"

if [ ! -d "$NDK" ]; then
  curl -sSL -o ndk.zip "https://dl.google.com/android/repository/$NDK-linux.zip"
  echo "$NDK_SHA256  ndk.zip" | sha256sum -c -
  unzip -q ndk.zip && rm ndk.zip
fi
if [ ! -d "gst-$GST_VERSION" ]; then
  tarball=gstreamer-1.0-android-universal-$GST_VERSION.tar.xz
  curl -sSL -o "$tarball" "https://gstreamer.freedesktop.org/data/pkg/android/$GST_VERSION/$tarball"
  echo "$GST_SHA256  $tarball" | sha256sum -c -
  mkdir "gst-$GST_VERSION" && tar -xJf "$tarball" -C "gst-$GST_VERSION" && rm "$tarball"
fi

# the GStreamer android-tutorial-5 project: its native part is rebuilt, its Java part is kept
rm -rf tutorial5 && mkdir -p tutorial5/jni
cp "$here/Android.mk" "$here/Application.mk" tutorial5/jni/
src=https://raw.githubusercontent.com/GStreamer/gstreamer/$GST_VERSION/subprojects/gst-docs/examples/tutorials/android/android-tutorial-5/jni
curl -sSL -o tutorial5/jni/tutorial-5.c "$src/tutorial-5.c"
: > tutorial5/jni/dummy.cpp

# Rust plugins (through libgstrsworkspace) and LCEVC list libraries that gstreamer-1.0.mk passes to
# the linker without -l ("no such file or directory: gstrsworkspace"); leave them out
skip=$(cd "gst-$GST_VERSION/arm64/lib/gstreamer-1.0/pkgconfig" && grep -l -E 'gstrsworkspace|lcevc' gst*.pc | sed 's/^gst//; s/\.pc$//' | tr '\n' ' ')
sed -i "s|^include \$(GSTREAMER_NDK_BUILD_PATH)/gstreamer-1.0.mk|GSTREAMER_PLUGINS := \$(filter-out $skip,\$(GSTREAMER_PLUGINS))\n&|" tutorial5/jni/Android.mk

cd tutorial5
"$w/$NDK/ndk-build" -j"$(nproc)" NDK_PROJECT_PATH=. APP_BUILD_SCRIPT=jni/Android.mk \
  NDK_APPLICATION_MK=jni/Application.mk GSTREAMER_ROOT_ANDROID="$w/gst-$GST_VERSION" \
  GSTREAMER_JAVA_SRC_DIR=src GSTREAMER_ASSETS_DIR=assets > "$w/ndk-build.log" 2>&1 \
  || { tail -30 "$w/ndk-build.log"; exit 1; }

strip=$w/$NDK/toolchains/llvm/prebuilt/linux-x86_64/bin/llvm-strip
# GStreamer's prebuilt libraries need libc++_shared; it is shipped by the app project instead
# (Xamarin.Android/lib/<abi>), so that it wins over the older copy another package brings
find libs -name 'libc++_shared.so' -delete
"$strip" --strip-unneeded libs/*/*.so
declare -A triple=([arm64-v8a]=aarch64-linux-android [armeabi-v7a]=arm-linux-androideabi [x86]=i686-linux-android [x86_64]=x86_64-linux-android)
for abi in "${!triple[@]}"; do
  out="$repo/ExtLibs/Xamarin/Xamarin.Android/lib/$abi"
  mkdir -p "$out"
  cp "$w/$NDK/toolchains/llvm/prebuilt/linux-x86_64/sysroot/usr/lib/${triple[$abi]}/libc++_shared.so" "$out/"
  "$strip" --strip-unneeded "$out/libc++_shared.so"
done

ls -la libs/*/
echo "native build done in $w/tutorial5 (libs/, src/, assets/); next: assemble_aar.py"
