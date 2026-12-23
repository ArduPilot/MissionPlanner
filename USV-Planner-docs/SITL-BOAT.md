# Boat simulation (ArduPilot Rover SITL) with USV Planner

Phase 1 keeps Mission Planner's simulation support unchanged. The connection
settings are the same as upstream Mission Planner; the only build-specific
advice is about ports when the installed Mission Planner is open at the same
time (see [SIDE-BY-SIDE.md](SIDE-BY-SIDE.md#network-ports-only-when-both-are-open-at-the-same-time)).

Summary of connection settings:

| Simulator | USV Planner connection | Port |
|---|---|---|
| Built-in (Simulation screen) | Automatic, TCP to `127.0.0.1` | 5760 |
| External SITL with MAVProxy (WSL2/Linux) | **UDP**, listen | 14560 (recommended; avoids the 14550 auto-listener of the other copy) |
| External SITL without MAVProxy | **TCP**, host = SITL machine | 5760 |
| Second GCS watching the built-in SITL | **TCP** `127.0.0.1` | 5762 (SITL SERIAL1) |

## Option A - built-in simulator (Windows only, nothing to install)

Needs internet access the first time (it downloads the Rover SITL binary from
`firmware.ardupilot.org` and default parameter files from
`raw.githubusercontent.com` into `<Documents>\Mission Planner\sitl\`).

1. Start USV Planner and open the **SIMULATION** screen (top menu).
2. **Model**: select `motorboat` from the list (it is the ArduPilot Rover boat
   frame; it loads `rover.parm` + `motorboat.parm` defaults).
3. Drag the home marker on the map to the start position and set **Heading**.
4. Optional: tick **Wipe** to start from default parameters (the simulated
   EEPROM is otherwise kept between runs), set **Sim Speed** to 1.
5. Choose the firmware version in the version box (**Stable** is recommended
   for acceptance testing), then click the **Rover** picture.
6. Allow the Windows Firewall prompt for `ArduRover.elf` (private networks) the
   first time.
7. USV Planner switches to the DATA screen and connects automatically
   (TCP `127.0.0.1:5760`).

The simulator runs as a separate minimised window; closing it ends the
simulation.

## Option B - external SITL on WSL2 or Linux

Use this to match ArduPilot's standard developer setup
(<https://ardupilot.org/dev/docs/building-setup-linux.html>).

```sh
cd ardupilot
Tools/autotest/sim_vehicle.py -v Rover -f motorboat --console --map \
    --out=udp:<WINDOWS_IP>:14560
```

`<WINDOWS_IP>` is `127.0.0.1` with WSL2 mirrored networking; with the default
WSL2 NAT networking use the Windows host address shown by
`ip route show default | awk '{print $3}'` inside WSL.

In USV Planner: connection type **UDP** (top right) > **Connect** > enter local
port `14560` > OK.

Without MAVProxy (`--no-mavproxy`), choose **TCP** > **Connect** > host = the
WSL/Linux IP address > port `5760`.

## Acceptance check (as described in the Phase 1 brief)

1. **Live telemetry**: HUD heading and ground speed respond, GPS shows a 3D fix,
   the mode is shown, and the vehicle icon is on the map at the home location.
   **Messages** (DATA screen tab) lists the ArduRover version.
2. **Boat frame and outputs**: **CONFIG > Full Parameter List** should show
   `FRAME_CLASS` = 2 (Boat), `SERVO1_FUNCTION` = 26 (GroundSteering) and
   `SERVO3_FUNCTION` = 70 (Throttle) - the same output functions used in the
   Nautix 2.1 bench check.
3. **Waypoint mission upload**: **PLAN** screen > click the map to add 3-4
   waypoints near home > **Write**. Then **Read** and confirm the same waypoints
   come back.
4. **Mission monitoring**: DATA screen > **Actions** tab > set mode **AUTO** and
   **Arm** (wait for the pre-arm checks to clear, normally under a minute after
   start). The boat follows the mission on the map, and the current waypoint
   and distance to it update (to show them as numbers, double-click the
   **Quick** tab and add `wpno` and `wp_dist`). Set **HOLD** or **RTL** to stop.
5. Optional: **SETUP > Mandatory Hardware > Servo Output** shows output 1
   (steering) and output 3 (throttle) moving while the mission runs.

## Troubleshooting

| Symptom | Fix |
|---|---|
| "Failed to connect to SITL instance" | Another simulator already uses TCP 5760 (e.g. started from the installed Mission Planner); close it and retry. |
| Download errors on the Simulation screen | Check access to `firmware.ardupilot.org` and `raw.githubusercontent.com`; or choose **Skip Download** to reuse files already in `<Documents>\Mission Planner\sitl\`. |
| No telemetry over UDP with both copies open | The other copy is holding UDP 14550; use port 14560 as above. |
| Boat does not arm | Wait for GPS/EKF to settle; check the Messages tab for the pre-arm reason. |
