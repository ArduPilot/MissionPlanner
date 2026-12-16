#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
if [[ -f "$script_dir/MissionPlanner.exe" ]]; then
    app_dir=$script_dir
elif [[ -f "$script_dir/../bin/linux/MissionPlanner-linux-x86_64/MissionPlanner.exe" ]]; then
    app_dir="$script_dir/../bin/linux/MissionPlanner-linux-x86_64"
else
    echo 'MissionPlanner.exe not found. Run Linux/build.sh or extract the complete Linux archive.' >&2
    exit 1
fi
if ! command -v mono >/dev/null; then
    echo 'Mono runtime is required. See README.md for the runtime-only installation command.' >&2
    exit 1
fi
if [[ $(uname -m) != x86_64 ]]; then
    echo 'This download is built for Linux x86_64.' >&2
    exit 1
fi
if [[ -z ${DISPLAY:-} ]]; then
    echo 'An X11 display is required (use XWayland on a Wayland desktop).' >&2
    exit 1
fi

cd -- "$app_dir"
export MONO_IOMAP=drive:case
export PATH="$PWD/mono-tools:$PATH"
export MONO_PATH="$PWD/mono-facades${MONO_PATH:+:$MONO_PATH}"
# Ubuntu's legacy GTK overlay-scrollbar module can crash Mono WinForms at startup.
export LIBOVERLAY_SCROLLBAR=0
export GTK_MODULES=
export LD_LIBRARY_PATH="$PWD:$PWD/x64:$PWD/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
if [[ ${1:-} == --self-test ]]; then
    shift
    exec mono LinuxSmokeTest.exe "$@"
fi
if [[ ${1:-} == --gl-test ]]; then
    shift
    exec mono OpenGLSelfTest.exe "$@"
fi
# HiDPI: libgdiplus reports Xft.dpi as Graphics.DpiX and sizes font metrics with it, but
# its Pango backend lays text out at 96 DPI, so controls sized from Font.Height come out
# twice too tall. Give Mission Planner a consistent 96 DPI view and let it scale the UI
# itself (MP_HIDPI_SCALE, read by MissionPlanner.Controls.MonoDpi, which also restores
# XENVIRONMENT so child processes don't inherit the override). MP_HIDPI=0 disables.
# Best effort: nothing here may stop Mission Planner from starting.
if [[ ${MP_HIDPI:-1} != 0 && -z ${MP_HIDPI_SCALE:-} ]] && command -v xrdb >/dev/null; then
    xft_dpi=$(xrdb -query 2>/dev/null | awk '/^Xft\.dpi:/ {v=$2} END {print v}' || true)
    if [[ $xft_dpi =~ ^[0-9]+([.][0-9]+)?$ ]] && awk "BEGIN {exit !($xft_dpi > 100)}"; then
        if [[ -n ${XDG_RUNTIME_DIR:-} && -d $XDG_RUNTIME_DIR && -O $XDG_RUNTIME_DIR && -w $XDG_RUNTIME_DIR ]]; then
            xenv=$XDG_RUNTIME_DIR/missionplanner.Xresources
        else
            xenv=$(mktemp "${TMPDIR:-/tmp}/missionplanner.XXXXXX" 2>/dev/null || true)
        fi
        if [[ -n $xenv ]] &&
            { { [[ -n ${XENVIRONMENT:-} && -r $XENVIRONMENT ]] && cat -- "$XENVIRONMENT"; } || true
              echo 'Xft.dpi: 96'; } > "$xenv" 2>/dev/null; then
            export MP_HIDPI_SCALE=$(awk "BEGIN {printf \"%.4f\", $xft_dpi / 96}")
            export MP_HIDPI_ORIG_XENVIRONMENT=${XENVIRONMENT:-}
            export MP_HIDPI_XENV_SET=1
            export XENVIRONMENT=$xenv
        fi
    fi
fi
exec mono MissionPlanner.exe "$@"
