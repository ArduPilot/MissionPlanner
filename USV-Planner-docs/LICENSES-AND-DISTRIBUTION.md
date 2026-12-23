# Licences, credits and Windows distribution notes

This is a summary to help Roboteering distribute the Windows build. It is not
legal advice; where a redistribution question matters commercially, check the
original licence texts.

## Mission Planner itself

- Mission Planner is licensed under the **GNU General Public License v3**
  (`COPYING.txt`, also copied into every ZIP). Copyright notices, credits and
  licence headers in the source are unchanged in this fork; upstream history is
  preserved in git.
- When the ZIP is given to anyone outside Roboteering, GPLv3 requires the
  complete corresponding source to be available to them. Each GitHub Release
  is built from a tagged commit in this repository and `BUILD-INFO.txt` names
  that commit, which satisfies this as long as the repository (or a copy of the
  tagged source) stays accessible to recipients. If the repository is private,
  provide the source another way (e.g. a source ZIP of the tag next to the
  binary).
- Files modified in this fork carry a note saying so and when (GPLv3 section
  5a); see [HANDOVER.md](HANDOVER.md#differences-from-upstream).
- GPLv3 allows commercial use and charging for copies, but not adding further
  restrictions; any Roboteering-specific code linked into the application is
  distributed under GPLv3 as part of the combined work.

## Third-party components in the Windows ZIP

Every ZIP contains `THIRD-PARTY-FILES.csv`, generated at build time, listing
each `.dll`, `.exe` and `.sys` with its version, product, company and copyright
fields. Use it as the definitive inventory for a given release.

Most managed dependencies are NuGet packages under permissive licences
(MIT / Apache-2.0 / BSD), for example Newtonsoft.Json, log4net, SkiaSharp,
OpenTK, SharpDX, IronPython, SSH.NET, MQTTnet, BouncyCastle and the GDAL
bindings. Their licences permit redistribution in binary form with their
notices. Items that deserve a closer look before wider distribution:

| Component (in ZIP) | Origin | Note |
|---|---|---|
| `Drivers\DPInstx64.exe`, `DPInstx86.exe`, `devcon.exe` | Microsoft Windows Driver Kit tools | Redistributable under the WDK licence terms; not run by the portable build. |
| `Drivers\*.inf`, `*.cat`, `ubloxusb*.sys`, `signed.cer` | Flight-controller/GPS USB driver packages, catalogues signed by the upstream Mission Planner maintainer | Only installed by the upstream MSI. Could be removed from a Roboteering distribution if not needed. |
| `adb.exe`, `AdbWinApi.dll` | Android SDK Platform-Tools (Google) | Covered by the Android SDK licence terms; used only for Android-based companion devices. |
| `System.Speech.dll` | Microsoft .NET Framework assembly copied from `ExtLibs` | Part of the .NET Framework that Windows already includes. |
| GDAL native libraries (`GDAL.Native` package) | OSGeo GDAL and its bundled libraries | MIT-style for GDAL; the native bundle includes other open-source libraries with their own notices. |
| `JetBrains.Profiler.*` | JetBrains profiler API | Only used by the optional `example11-trace` plugin; it downloads JetBrains tools when a trace is started. |

## Online services used at run time

These are not distributed in the ZIP but are contacted by the application;
their terms apply to how the application is used rather than to distribution:

- Map tiles (Google, Bing, Esri and other providers selectable in the map
  settings) - each provider's terms of use apply.
- `firmware.ardupilot.org`, `raw.githubusercontent.com`, `autotest.ardupilot.org`:
  firmware, SITL binaries, parameter and log metadata.
- The self-updater's upstream locations are disabled in this fork (see
  [HANDOVER.md](HANDOVER.md#differences-from-upstream)).

## Distribution restrictions specific to Windows

- **No code signing.** `MissionPlanner.exe` and the fork's DLLs are not signed
  with a Roboteering certificate, so SmartScreen warns on first launch of a
  downloaded copy. Signing with a Roboteering code-signing certificate is a
  suggested next step.
- **Mark of the web.** Unblock downloaded ZIPs before extracting (see
  [BUILD-WINDOWS.md](BUILD-WINDOWS.md#4-launch-alongside-the-installed-mission-planner)).
- **.NET Framework 4.7.2+** must be present (standard on Windows 10 1803+ and
  Windows 11).
- **Name and logo.** The Phase 1 build still presents itself as "Mission
  Planner" with the upstream icon. Renaming/branding is planned for the
  operator-interface phase; when distributing outside Roboteering, make it clear
  the build is a modified version and not an official ArduPilot release.
