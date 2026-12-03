# SE2Hosas handoff (2026-12-03)

Read this first when picking the project up on a new machine or in a new Claude session.
The backlog lives in TODO.md, what the plugin does in README.md.

## Where it stands
Builds clean against SE2 4.0.0.3169 (Steam). Loads with 3 features ON (11 hooks).

Verified in game (8BitDo Ultimate 2C in Nintendo/"Pro Controller" mode, "Red Ship" in the
"HOSAS Dev World", space):
- Pairing client/server grid, thrust + gyro + rotation hooks live.
- CA-on/CA-off (Computer Assist) feel; ship-as-built numbers update live as thrusters/gyros toggle.
- Z toggles translation assist (vanilla dampeners), Shift+Z toggles rotation assist.
- Mouse chase steering (indicator can wander, ship chases) felt better.

Built but NOT yet tested in game (last build of the session):
1. Camera follows the ship's aim reticle again. The plugin keeps its own mouse-aim
   (`ShipControl._aim`), leaves `TargetControlData.TargetOrientation` on the ship (the vanilla
   3rd-person camera aims along it), and draws the indicator via `ControlInputVector`.
2. Indicator snaps onto the reticle while the stick is turning (and sits there when the mouse
   is idle and the ship has caught up), so it's effectively hidden unless the mouse is used.
3. Teleport dev aid: Numpad 9 (`TeleportToPlanet`) drops the ship `TeleportAltitude` (2000 m)
   above the nearest planet's highest hills, using the game's own
   `EntityAdmin.TeleportEntity` (what its debug screens use; admin-gated, unverified whether
   single player passes). Motion is zeroed when the physics hook sees a >1 km jump.
4. Two-stage dampeners in gravity (needs a planet, hence 3): Z = on -> ALT HOLD -> off -> on.
   `TwoStageDampeners` tuning switch. Vanilla SE2 does NOT have this (binary toggle; gravity
   counter with dampeners off is a dev flag, `GameFeatureConfig.ThrustAlwaysDampensGravity`).
5. Free-cam toggle (Numpad 5 / Pro Controller Button12) after the camera rework.

## Test plan for the next run
- Space: camera centred on the ship's reticle with the stick; indicator hidden while sticking;
  mouse still chases. Free cam toggles cleanly both ways.
- Numpad 9: lands above a planet at rest (check plugin log for "Teleport:" or "Teleport failed").
- On the planet: Z stages (tuning page shows ON / ALT HOLD / OFF), Shift+Z only flips rotation.

## Known quirks
- The 8BitDo auto-sleeps: "joystick stopped working" was the pad turning itself off.
- Camera repositions when a gyro is toggled (vanilla; accepted).
- Thrust override passthrough accepted as-is.

## Moving machines
- `Game2Dir.local.props` is per machine and regenerates itself on first build; don't copy it.
- Live `bin\Deploy\bindings.json` and `tuning.json` hold the current bindings and tuning;
  the bundle keeps them in `deploy-settings\`. Copy them into `bin\Deploy\` after the first build.
- The user's own verified API notes: `%LOCALAPPDATA%\prototype-engineers\local-discoveries.md`
  (bundled as `local-discoveries.md`).
- On the HOSAS machine the first job is building real "HOSAS A"/"HOSAS B" binding sets from the
  live device names on the tuning page (http://localhost:8742/).
