# USV Planner (Roboteering fork of ArduPilot Mission Planner)

USV Planner is Roboteering's fork of [ArduPilot Mission Planner](https://github.com/ArduPilot/MissionPlanner),
the basis for a ground-control interface for uncrewed surface vessels.
Phase 1 delivers a repeatable, portable Windows build of the existing
application that runs alongside an installed Mission Planner.

| Document | Read it for |
|---|---|
| [BUILD-WINDOWS.md](BUILD-WINDOWS.md) | Tools needed, building from a commit, launching, publishing a release |
| [SIDE-BY-SIDE.md](SIDE-BY-SIDE.md) | What the portable build shares with an installed Mission Planner |
| [SITL-BOAT.md](SITL-BOAT.md) | Connecting to the ArduPilot Rover boat simulator and the acceptance check |
| [LICENSES-AND-DISTRIBUTION.md](LICENSES-AND-DISTRIBUTION.md) | GPLv3 obligations and third-party items affecting distribution |
| [HANDOVER.md](HANDOVER.md) | Baseline, differences from upstream, known issues, next steps |

Quick start (Windows, Visual Studio 2022 installed with `vs2022.vsconfig`):

```bat
git clone https://github.com/roboteering-usv/USV-Planner.git
cd USV-Planner
powershell -ExecutionPolicy Bypass -File Windows\build-portable.ps1
```

Releases: <https://github.com/roboteering-usv/USV-Planner/releases> (tags `usv-v*`).

Mission Planner is © Michael Oborne and contributors, licensed under the GNU
GPL v3 (see `COPYING.txt`). This fork keeps that licence and all upstream
notices.
