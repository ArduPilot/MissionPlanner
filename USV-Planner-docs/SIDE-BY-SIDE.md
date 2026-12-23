# Running USV Planner alongside an installed Mission Planner

The portable ZIP is self-contained program-wise: extracting it creates a new
folder, and nothing in the installed Mission Planner folder
(`C:\Program Files (x86)\Mission Planner\`) is read, overwritten or registered.
No installer runs, no drivers are installed, no file associations or registry
keys are written.

What the two copies *do* share comes from upstream Mission Planner itself: it
stores user and cache data in fixed folders named after the product, and
Phase 1 deliberately leaves that code unchanged (see "Optional isolation" below).

## Shared settings and data

`<Documents>` is the Windows Documents folder of the signed-in user.

| Location | Contents | Effect of sharing |
|---|---|---|
| `<Documents>\Mission Planner\config.xml` | All application preferences: last COM port/baud, map provider, units, screen layout, HUD items, log folder, language, theme, update-check date, etc. | Both copies read it at start-up and write it when they close. Changing a preference in one changes it in the other; with both open, the copy closed last wins. |
| `<Documents>\Mission Planner\logs\` | Telemetry logs (`.tlog`) and downloaded DataFlash logs (default log folder) | Logs from both copies are mixed in one folder, sorted by vehicle type and date. |
| `<Documents>\Mission Planner\sitl\` | SITL binaries, Cygwin DLLs, default parameter files and the per-model simulated EEPROM downloaded by the **Simulation** screen | Shared simulator state; e.g. parameters changed in a motorboat simulation persist for either copy. Use **Wipe** on the Simulation screen for a clean start. |
| `<Documents>\Mission Planner\` (other files) | `authkeys.xml` (MAVLink signing keys), `ParameterMetaData.xml`, joystick configs, `checklist.xml`, `warnings.xml`, POIs, themes, downloaded firmware | Shared. Signing keys added in one copy are available in the other. |
| `C:\ProgramData\Mission Planner\` | Map tile cache (`gmapcache`), terrain (`srtm`), parameter caches (`paramcache`), parameter and log-message definitions, compiled plugin cache (`plugins\`), user alerts, no-fly-zone data, GStreamer download, application log `MissionPlanner.log` | Caches; safe to share. The application log is locked by the copy that started first, so while both are open the second copy's log messages are not written there. |

## Installed by the Mission Planner MSI only (the ZIP relies on, but does not change, these)

| Item | Notes |
|---|---|
| USB drivers for flight controllers ("UAV Drivers") | Installed by the MSI. The portable build uses them if present. The ZIP contains the same `Drivers\` folder but never installs it. |
| File associations for `.tlog`, `.bin`, `.log` and the Explorer `.tlog` thumbnail handler | Double-clicking a log in Explorer still opens the **installed** Mission Planner. Open logs from inside USV Planner instead. |
| Start Menu shortcut, `HKCU\Software\MichaelOborne\MissionPlanner`, signing certificate | Belong to the installed copy only. |
| .NET Framework 4.7.2 or later | Required by both; included with current Windows 10/11 (4.8). |

## Network ports (only when both are open at the same time)

| Port | Used for | Behaviour |
|---|---|---|
| UDP 14550 and 14551 | Automatic MAVLink listening on start-up | Only the copy started **first** can listen. The second logs a bind error and does not receive telemetry sent to these ports. |
| TCP 56781 | Built-in web/KML server | First copy only; the second copy's server does not start (no effect on normal use). |
| TCP 5760, UDP 5501 | Built-in SITL (Simulation screen) | Only one built-in simulator can run at a time. |

For simulation and bench work with both copies open, connect USV Planner
explicitly (TCP, or UDP on another port such as 14560) - see
[SITL-BOAT.md](SITL-BOAT.md). A serial/USB port can only be opened by one
program at a time.

## Not shared

- Program files, `plugins\` folder and `MissionPlanner.exe.config` (each copy
  uses the ones next to its own exe).
- Updates: the USV Planner build has the self-updater disabled, so it cannot
  download upstream Mission Planner over itself. The installed Mission Planner
  keeps updating normally and never touches the USV Planner folder.

## Optional isolation

If the shared `config.xml` gets in the way, a no-code option exists in upstream
Mission Planner: a text file named `logo.txt` next to `MissionPlanner.exe`
whose first line is e.g. `USV Planner` makes that copy use
`<Documents>\Mission Planner\USV Planner.xml` instead of `config.xml`. It also
changes the splash/window title to that text, so it is not shipped in Phase 1
(branding is outside Phase 1). Logs, SITL files and caches stay shared.

Full isolation (separate `Documents\...` and `ProgramData\...` folders) would
be a small code change in `ExtLibs\Utilities\Settings.cs` and is proposed as a
follow-on item in [HANDOVER.md](HANDOVER.md#suggested-next-steps).
