# OpsGCS — operational GCS layer on Mission Planner

A purpose-built operational Ground Control Station (GCS) for ArduPlane/QuadPlane, ArduCopter and Rover/Boat. It is a fork of
ArduPilot Mission Planner that keeps full MAVLink and ArduPilot compatibility.
It adds a separate interface layer and changes upstream code as little as possible.

## Design

| Layer | Where | Upstream diff |
|---|---|---|
| Role model, menus, shortcuts, map menu | `OpsGCS/OpsGcsPlugin.cs` | none (compiled into the exe, loaded by `PluginLoader` "self" scan) |
| Health/mission logic (pure, unit-tested) | `OpsGCS/Core/*` | none |
| Dashboard panels, map layers | `OpsGCS/UI/*`, `OpsGCS/Services/*` | none |
| Shortcut hook | `MainV2.ShortcutFilter` | +13 lines in `MainV2.cs` |
| Dark theme | `custom.mpsystheme` (applied once per profile, re-applied when the file changes) | new file + csproj copy rule |
| Skin (menu bar, fonts, tabs, buttons, Quick view, HUD) | `OpsGCS/UI/OpsSkin.cs`, re-applied after every screen switch | none |
| Deployment config | `opsgcs.json` | new file + csproj copy rule |
| Auto-update off | `app.config` | 2 values blanked |
| CI | `.github/workflows/opsgcs.yml`; upstream jobs guarded to `ArduPilot/MissionPlanner` | 1 line per upstream job |

Hiding is done through upstream `DisplayView` flags wherever they exist. That way upstream's own code removes tabs and pages,
and the fork does not patch the designer files. Those files are where merge conflicts would otherwise build up.

## Roles

- **Operator** (default at every start): Flight Data and Flight Plan only. The Setup, Config, Simulation and Help menus are hidden.
  Flight Data keeps the Quick, Pre-Flight, Actions (simple), Telemetry logs, Messages and Payload tabs, plus OPS.
  Standard flight modes only. Map right-click is limited to `OperatorMapMenuAllowlist`.
  Developer shortcuts are blocked (F4 and Ctrl+F/P/G/X/L/W/Z/T/Y/J).
- **Engineer**: the stock Advanced view. To switch, press Ctrl+Shift+E or the button on the OPS tab, then enter the PIN.
  Engineer mode is disabled until a PIN hash is set.

Set the PIN hash (PowerShell):

```powershell
$pin = Read-Host -AsSecureString "PIN"
$plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($pin))
-join ([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($plain)) | % { $_.ToString("x2") })
```

Paste the output into `EngineerPinSha256` in `opsgcs.json`, which sits next to `MissionPlanner.exe`.

> The role lock is a UI restriction, not a security boundary. Anyone with write access to the install folder or to
> `%USERPROFILE%\Documents\Mission Planner\config.xml` can get around it. Lock down those folders with NTFS permissions
> on fielded laptops.

## Dashboard

- **Health strip** (top of the map): vehicle, mode, arm/failsafe state, and LINK / BATT / GPS / EKF / VIBE tiles.
  Each tile is green, amber or red against the `Thresholds` set in `opsgcs.json`. Hover a tile for detail.
- **Mission strip** (bottom of the map): WP n/N, distance and ETA to the active waypoint, ground speed, altitude,
  distance to home, time in air, and a progress bar with one tick per mission item.
- **OPS tab** (Flight Data left pane): a fleet table showing every vehicle on every open link, plus a health breakdown of
  the active vehicle. Click a row to make that vehicle the active one.

The overlay always shows SI units (m, m/s), whatever display units are set in the Planner settings.

## Operator web UI (FLY)

In operator mode the FLY screen is a web page (`opsgcs-web/`) rendered in WebView2 on top of the Flight Data view. It reproduces the mockups: Inter and JetBrains Mono fonts, a Leaflet map, vehicle callouts, map layers, the weather card, the attitude display, hold-to-confirm commands, alerts and the altitude-profile timeline. Mission Planner remains the engine underneath.

- **State:** Mission Planner pushes state to the page 4 times a second.
- **Page requests:** select vehicle, mode change (only after the 1.5 s hold), connect/disconnect, layer toggles, PLAN, and engineer unlock. The page sends these back and Mission Planner carries them out.
- **Map tiles:** these come from Mission Planner's own map provider and tile cache (`https://tiles.opsgcs.local/{z}/{x}/{y}`). The web map shows the same imagery as before, and cached areas work offline.
- **Fallback screens:** PLAN and the engineer screens are still Mission Planner's own, skinned. If WebView2 isn't available, FLY falls back to Layout v2 and the alert list says so. `"Ui": "native"` in `opsgcs.json` turns the web UI off.
- **Runtime:** WebView2 ships with Windows 10 and 11. On older or stripped images, install the Evergreen runtime. The page stores its data in `%USERPROFILE%\Documents\Mission Planner\opsgcs-webview2`.
- **Review without Mission Planner:** open `opsgcs-web/index.html` in a normal browser. It runs on built-in demo data (`demo.js`).
- **Licences:** fonts are SIL OFL 1.1 and Leaflet is BSD-2. Both licence files are under `opsgcs-web/`.

## Layout v2 (FLY screen)

Set `"Layout": "stock"` in `opsgcs.json` to get Mission Planner's own layout back.

Layout v2 re-hosts Mission Planner's own controls in three columns rather than copying them:

| Column | Contents |
|---|---|
| Left | Fleet list (click a row to select that vehicle) above Mission Planner's tabs (HEALTH, LAYERS, Quick, Messages, Actions…) |
| Centre | The map. The distance bar, wind indicator, legend, hdop/sats labels and tuning graph are hidden, because the strips above and below replace them |
| Right | Compact HUD, command buttons for the selected vehicle, alert history |

- **Commands:** Loiter (Hold on rovers), Return (RTL), Resume mission (Auto), and Change mode… with the vehicle's full mode list.
  - Each one opens a dialog that shows the target vehicle, the mode change, distance home, battery and mission position.
  - The command is sent only after the button (or Space) is held for 1.5 s.
  - About 3 s later the alert list shows whether the vehicle confirmed the new mode.
- **Alerts:** a health item getting worse, recovering, a mode change, and vehicle messages of WARNING or higher severity.
- **HUD/map swap:** the context-menu option to swap the HUD and the map is hidden. Double-clicking the HUD still pops it out into its own window.

## Map layers (LAYERS tab)

Both layers are off by default. Each toggle is saved per user.

**Live viewshed** is computed on a background thread from the SRTM terrain data (about 30 m resolution). It recomputes when the observer moves `RecomputeMoveM` or climbs, at most every `MinIntervalSec`.

- **From vehicle sensor:** the ground the vehicle can see within `SensorRangeM` of its position and altitude. It checks visibility all the way round and ignores where the gimbal is pointing.
- **GCS radio coverage:** where a vehicle at its current altitude keeps line of sight to an antenna `GcsMastHeightM` above home, within `RadioRangeM`. This is geometry only: it doesn't model signal fade or antenna patterns.
- **Map colours:** blue means visible, hatched means hidden by terrain, and grey means no terrain data yet. The grey clears by itself once Mission Planner's terrain cache has the tile.
- **Accuracy:** earth curvature and atmospheric refraction are included (k is 0.07 for optical and 0.13 for radio). SRTM includes neither buildings nor trees, so in towns and forest the shading is too optimistic.

**Weather** (needs internet) refreshes every `RefreshMin` minutes, or when the vehicle has moved a third of the grid away.

- **Forecast grid from api.open-meteo.com:** a `GridN`×`GridN` grid over `GridSpanKm`, centred on the vehicle or on the map. The map shows a wind barb per grid point and violet cells for precipitation.
- **Airport observation (METAR) from aviationweather.gov:** the nearest station within `MetarSearchKm`, or a fixed `MetarStation`. It supplies cloud ceiling, visibility and observed wind.
- **Vehicle wind:** the wind the vehicle itself estimates (from its EKF), always taken from telemetry.
- **Weather card:** shows which source each value came from and how old it is. It turns amber after `StaleMin` minutes and shows a precipitation alert above `PrecipCautionMm`.
- **Network access:** the laptop needs outbound HTTPS to `api.open-meteo.com` and `aviationweather.gov`. If one source fails, the other keeps working.

> **Open-Meteo licence:** the free endpoint is for non-commercial use and requires attribution (CC BY 4.0). For government or contract use, buy an API key and set
> `"OpenMeteoUrl": "https://customer-api.open-meteo.com/v1/forecast"` and `"OpenMeteoApiKey"`.
> The aviationweather.gov data API is public and needs no key.

## Zones: KML / KMZ import (PLAN → ZONES)

**Import KML / KMZ…** (or drop a .kml/.kmz on the PLAN map) reads zones from Google Earth or GIS exports.
The host parses the file (`Core/KmlImport.cs`, unit-tested); the page shows a review in the right rail
before anything changes.

- **Read:** Polygon (outer ring; holes kept), LinearRing, closed LineString, Point, MultiGeometry parts.
  KML 2.0–2.2 and gx namespaces. No DTDs or external entities. Limits: 20 MB file, 500 shapes, 5000 corners.
- **Skipped and listed:** open lines, tracks, 3-D models, bad coordinates, rings under 3 corners.
- **Circles:** a ring of 12+ corners within 2 % of one radius is read as a circle (one fence item, and a threat needs a circle).
- **Altitude band (no-fly):** an extruded polygon at one absolute height gives its ceiling (AMSL);
  ExtendedData `floor`/`lower`/… and `ceiling`/`upper`/… in m, ft, FL, SFC/GND, UNL. Heights above ground are reported and left out.
- **Kinds:** import all as no-fly, fence keep-in, fence keep-out or threat, with a per-shape override.
  Points become threats (preset range) or the fence return point. A keep-in's holes become keep-out zones;
  for no-fly and keep-out the holes are ignored (zone treated as solid) and the review says so.
- **Review warnings:** duplicates of existing zones (unticked), crossing edges, fence corner total over ~100, bands the 2-D fence cannot hold.
- One undo step (Ctrl+Z). Messages: `zonesImport` (native file dialog), `zonesImportData {name, b64}` (drop) → `zonesImportResult {ok, file, title, items[], skipped[], warnings[]}`.

## Build

Building needs Windows. Push to any `opsgcs/**` branch: the **OpsGCS Windows Build** workflow builds `MissionPlanner.sln`,
runs the OpsGCS tests and uploads `OpsGCS-<sha>.zip`. Push a tag `ops-vX.Y.Z` to publish a pre-release.

To build locally, use VS 2022 with `vs2022.vsconfig`. Run `git submodule update --init` first, then
`msbuild -restore -p:Configuration=Release MissionPlanner.sln`.

## Keeping up with upstream

```bash
git remote add upstream https://github.com/ArduPilot/MissionPlanner.git
git fetch upstream
git merge upstream/master     # conflicts are limited to MainV2.cs, MissionPlanner.csproj, app.config and the workflows
```

## Licence

Mission Planner is GPL-3.0, so this fork is GPL-3.0 too. If binaries go to anyone outside your organisation
(for example an industry partner or another nation), the matching source must go with them or be offered to them.
Internal MoD use creates no distribution obligation.
