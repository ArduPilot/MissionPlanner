# USV Planner Phase 1 - handover notes

## Baseline

| | |
|---|---|
| Fork | <https://github.com/roboteering-usv/USV-Planner> |
| Upstream | <https://github.com/ArduPilot/MissionPlanner> |
| Phase 1 branch base | `master` at `adbcb309d049e414687c1c1748abe9a8ca305220` (3 Dec 2026, upstream commit "Program: don't assume an entry assembly when configuring log4net") |
| Application version | Mission Planner 1.3.83 (unchanged) |
| Phase 1 branch | `usv/phase1-windows-build` |
| Release tag scheme | `usv-vMAJOR.MINOR.PATCH`, e.g. `usv-v0.1.0` for the Phase 1 acceptance build; `usv-v0.1.0-rc1` for pre-releases |

## What Phase 1 adds

| Deliverable (brief section 2) | Where |
|---|---|
| Source in the Roboteering repository, upstream history/credits/licences kept | This branch; no history rewritten, no notices removed |
| Portable Windows ZIP as a GitHub Release, tied to a commit/tag | `.github/workflows/usv-windows-release.yml` (tag `usv-v*`) + `BUILD-INFO.txt` in the ZIP |
| Repeatable Windows build with notes | `Windows/build-portable.ps1`, [BUILD-WINDOWS.md](BUILD-WINDOWS.md) |
| Runs alongside installed Mission Planner; shared settings listed | [SIDE-BY-SIDE.md](SIDE-BY-SIDE.md); self-updater disabled in `app.config` |
| Rover boat SITL connectivity retained, connection settings | Unchanged code; [SITL-BOAT.md](SITL-BOAT.md) |
| Licences and external dependencies affecting distribution | [LICENSES-AND-DISTRIBUTION.md](LICENSES-AND-DISTRIBUTION.md), `THIRD-PARTY-FILES.csv` in each ZIP |
| Known issues, differences from upstream, next steps | This file |

## Differences from upstream

Application behaviour is identical to upstream Mission Planner at the baseline
commit except for one configuration change:

1. **`app.config` - self-updater disabled.** All `*Update*Location*` values are
   empty (upstream values kept in a comment). Without this, the daily start-up
   check would offer to "update" the USV Planner folder to the stock ArduPilot
   release, silently replacing the fork. Effects:
   - No update prompt on start-up.
   - **Help > Check for Updates** does nothing.
   - **Help > Check for BETA Updates** shows "Update Failed ..." (invalid URI) and
     changes nothing. (Expected; new builds come from GitHub Releases.)
   - Firmware downloads, parameter metadata and SITL downloads are **not**
     affected; they use their own upstream URLs as before.

Added files only (no effect on the application): `Windows/build-portable.ps1`,
`.github/workflows/usv-windows-release.yml`, `USV-Planner-docs/*`, a pointer at
the top of `README.md`, and `/dist/` in `.gitignore`.

To list every difference against upstream at any time:

```sh
git remote add upstream https://github.com/ArduPilot/MissionPlanner.git
git fetch upstream master
git diff --stat upstream/master...HEAD
```

## Known issues

| Issue | Impact | Workaround |
|---|---|---|
| Settings, logs and SITL files are shared with the installed Mission Planner (upstream design) | Preferences changed in one copy appear in the other | See SIDE-BY-SIDE.md; `logo.txt` option or the isolation change below |
| UDP 14550/14551 auto-listen is held by whichever copy starts first | Second copy gets no telemetry on 14550 | Connect USV Planner explicitly (UDP 14560 or TCP) |
| Explorer file associations (`.tlog`, `.bin`) open the installed copy | Convenience only | Open logs from inside USV Planner |
| Executable is not code-signed | SmartScreen warning on first run | More info > Run anyway; sign in a later phase |
| Downloaded ZIP carries the "mark of the web" | Plugins may fail to load if not unblocked | Unblock the ZIP before extracting |
| Window title, icon and "Mission Planner" name unchanged | Two identical-looking windows when both are open | Expected for Phase 1 (branding is in the interface phase) |
| The fork still contains upstream's branches, tags and workflows. Upstream's `DotNet Build` workflow publishes a "Beta Build" release when a tag named `beta` is pushed | A stray `beta` tag would create a confusingly named release | Only use `usv-v*` tags for Roboteering releases |
| Built-in SITL fetches default parameter files from ArduPilot `master` and the SITL binary from `firmware.ardupilot.org` (upstream behaviour) | Needs internet; defaults may change over time | Use **Skip Download** to reuse cached files, or external SITL pinned to a release |

## Verification status

Record the results of the first release build here (the repository copy of
this file is the handover record):

| Check | Result |
|---|---|
| `USV Planner Windows Release` workflow, tag `usv-v0.1.0` | _pending_ |
| Local build with `Windows\build-portable.ps1` on a clean Windows 11 PC | _pending_ |
| ZIP launches while installed Mission Planner is open | _pending_ |
| Motorboat SITL: live telemetry | _pending_ |
| Motorboat SITL: mission upload, read-back and AUTO run | _pending_ |
| Nautix 2.1 bench check (Roboteering hardware) | _Roboteering_ |

## Build walkthrough (outline for the recording / live session)

About 15 minutes plus build time:

1. Show prerequisites: Git for Windows, Visual Studio 2022 with
   `vs2022.vsconfig` imported (Visual Studio Installer > More > Import
   configuration).
2. `git clone https://github.com/roboteering-usv/USV-Planner.git`,
   `git checkout usv-v0.1.0`, `git log -1` to show the commit.
3. `powershell -ExecutionPolicy Bypass -File Windows\build-portable.ps1`;
   explain each stage as it prints (source identity, submodules, MSBuild,
   staging, ZIP, SHA-256).
4. Open `dist\...\BUILD-INFO.txt` and compare the commit with step 2.
5. Compare the SHA-256 printed by the script with `Get-FileHash`; open the
   GitHub Release for the same tag and show its asset and notes.
6. Start the installed Mission Planner, then `MissionPlanner.exe` from the
   extracted folder; show both running (Task Manager > Open file location).
7. In USV Planner: SIMULATION > Model `motorboat` > Rover; show telemetry, the
   parameter checks, a 4-waypoint mission written, read back and run in AUTO
   (SITL-BOAT.md acceptance check).
8. Close both; show `Documents\Mission Planner\config.xml` and explain the
   shared items (SIDE-BY-SIDE.md).
9. Show the GitHub Actions run and how to cut the next release (push a new
   `usv-v*` tag).

## Suggested next steps

1. **Separate data folders (small code change).** Make the data-folder name
   configurable (e.g. `AppConfigName` in `ExtLibs/Utilities/Settings.cs` read
   from an `app.config` key) so USV Planner uses `Documents\USV Planner\` and
   `ProgramData\USV Planner\`, removing every shared-settings item above.
   Needs a decision on whether to import the operator's existing Mission
   Planner settings on first run.
2. **Branding and operator screens** (the planned interface phase): product
   name, icon, splash, twin-thruster and outboard-steering views. Do the
   rename together with item 1.
3. **Code signing** of the release ZIP contents with a Roboteering certificate,
   added as a step in the release workflow (certificate held as a GitHub secret).
4. **Upstream sync routine.** Merge `ArduPilot/MissionPlanner` `master` (or a
   stable tag) into the fork on a fixed schedule, re-run the release workflow
   and keep fork changes small and isolated (plugins or clearly marked files)
   to keep merges easy.
5. **Trim the distribution** of items Roboteering does not need (flight
   controller USB drivers, `adb`), after confirming the Nautix USB connection
   does not depend on them.
6. **Automated SITL smoke test** in CI: start the motorboat SITL on the Windows
   runner, connect, upload/read back a mission (upstream already has SITL-based
   tests in `MissionPlannerTests/Mavlink` to build on).
