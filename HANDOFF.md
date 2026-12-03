# SE2Hosas handoff (updated 2026-12-03)

Read this first when picking the project up on a new machine or in a new Claude session.
What the plugin does: README.md. Backlog and open bugs: TODO.md.

**Working rule:** update README.md (and TODO.md) in the same step as every change to behaviour,
bindings or design. Decisions that live only in a conversation get lost at the next compaction.

## Where it stands
Builds clean against SE2 4.0.0.3169 (Steam). Loads with 4 features ON (seat, flight model, mouse
look, camera-mode button). Developed on a Virpil WarBRD-D HOSAS; the 8BitDo pad is secondary.

Design, as decided with the user:
- With a bound controller connected the plugin flies; the mouse is camera only (look around, never
  steers); scroll wheel stays vanilla.
- With no bound controller the plugin is completely passive: vanilla keyboard and mouse in both
  gyro modes, plugin keys ignored (`RequireController`, default on). 1 s disconnect debounce, then
  0.5 s hand-over that parks the aim point on the nose.
- CA = Computer Assist (never "FA"; no references to other games; no legacy aliases).
- Every game control that can be bound to a key should be bindable to a controller button.
- Device sets (built 2026-12-03, being tested): config in `%APPDATA%\SpaceEngineers2\Hosas\`
  (bindings.json v3 = active set + keyboard; settings.json = global tuning; devicesets\*.json =
  devices, bindings, per-set tuning). One set at a time, no merging. See README "Config files".
- **Every config write is versioned** (Config\VersionedFile.cs, history\ folder); never replace
  or delete a player's file. Players prune history\ by hand until a pruning setting exists.
- Respect the game's own key binds: plugin keys only for plugin-only actions (Numpad5, Numpad9,
  Shift+Z).
- The real config UI is meant to be in game. Decided 2026-12-03: the web page stays a thin
  dev/debug tool; spike SE2's in-game UI first (the user wants to learn early if in game is a bad
  idea), then the velocity HUD, then the binding UI in game.
- User's priorities after device sets: velocity vectors HUD for CA-off, then an interactive binding UI
  (tree + search, "listen for the button"); swap those two by whichever is easier.

Verified in game (Virpils, "Red Ship" in "HOSAS Dev World"): HOSAS A axes and buttons, CA on/off
(CA-off rotation Newtonian), analog thrust/speed proportional, unplug/replug hand-over, vanilla in
target and angular gyro modes when passive, mouse look in first and third person (third person
orbits the camera), CenterView on R Button12 in both views, V toggle on R Button30.

Open: see TODO "Bugs / open".

## User's hardware
- Left stick L-VPC `VID_3344&PID_83EB`, right stick R-VPC `VID_3344&PID_03EB`. Windows names both
  "RIGHT VPC Stick WarBRD-D" (registry OEMName), so bindings match by USB id.
- Axes: X, Y, Z (twist), RX/RY (grip thumb stick), Slider0 (pinky lever, no centre, unbound).
- Live layout: `%APPDATA%\SpaceEngineers2\Hosas\devicesets\virpil-warbrd-hosas.json` (also the
  README example).
  L Button5 (thumb-stick click) is deliberately unbound, reserved for thumb-stick camera look.
- 8BitDo Ultimate 2C (Nintendo mode): noisy on this PC, set disabled, usually unplugged.

## Moving machines
- `Game2Dir.local.props` is per machine and regenerates itself on first build; don't copy it.
- Copy the whole `%APPDATA%\SpaceEngineers2\Hosas\` folder (config + history) to the new machine.
  (The old `bin\Deploy\bindings.json` / `tuning.json` are pre-device-set leftovers, no longer read.)
- The user's own verified API notes: `%LOCALAPPDATA%\prototype-engineers\local-discoveries.md`.
