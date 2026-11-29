# HCDI GCS

HCDI GCS is a ground control station for ArduPilot vehicles, built for the Hellenic Centre for
Defence Innovation (HCDI). Created by **Vasilis Simos**. It is a modified version of **Mission Planner**
(https://github.com/ArduPilot/MissionPlanner), Copyright © Michael Oborne and contributors.

## Licence

Mission Planner is licensed under the GNU General Public License v3, and so is this modified
version (see `COPYING.txt`). Upstream copyright and licence notices in the source files are kept
unchanged. Anyone who receives a binary of HCDI GCS is entitled to the corresponding source code
under the same licence.

## Modifications (GPLv3 section 5a)

Modified by Vasilis Simos (HCDI), 2026. Main changes from upstream:

- `OpsGCS/`: the operator interface (FLY and PLAN screens in WebView2), multi-link connections,
  line of sight, terrain profile, mission library and weather.
- Product name, icons, splash and installer metadata changed to HCDI GCS (`Branding.cs`,
  `Resources/Branding/`). The splash screen credits Mission Planner.
- Network calls home are off by default: upstream update checks, crash reports to the upstream
  author's server and usage analytics. Set the setting `hcdi_phonehome` to `true` to restore
  the upstream behaviour.

"Mission Planner" and "ArduPilot" are names of their respective projects. HCDI GCS is not an
official ArduPilot or Mission Planner release.

## Brand assets

The HCDI mark (`Resources/Branding/hcdi-mark.png`) is HCDI artwork. It is included for this build;
check with HCDI before reusing it elsewhere. Every icon, splash and logo is generated from it by
`Resources/Branding/make_assets.py`.
