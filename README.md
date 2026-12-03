# SE2Hosas

Space Engineers 2 prototype plugin: fly ships with a gamepad, HOSAS, HOTAS or HOSTAS, with an
Elite-style flight-assist (FA-on) model and a fully Newtonian FA-off model.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

## Try it

1. Unzip anywhere. Plug in your controller(s).
2. Double-click `launch.cmd`. It finds Space Engineers 2 through Steam and starts it with the plugin.
   If it can't find Steam, run `.\find-game.ps1 -SteamDir "<folder containing steam.exe>"` once in PowerShell.
   If Steam asks whether to allow the custom launch arguments, allow it.
3. Load a world, sit in a ship's cockpit, and fly with the controller.
4. Open `http://localhost:8742/` in a browser on the same PC for live axes and tuning.

Prefer starting from Steam? Add this to the game's Launch Options instead:
`-plugins:"C:\full\path\to\SE2Hosas.dll"`

## What it does

- Reads Xbox-style pads (XInput) and any DirectInput stick, throttle, pedals or wheel. The game
  itself only supports keyboard and mouse; those keep working and blend with the controller.
- **FA-on** (default): the stick sets a target velocity and turn rate; the ship's real thrusters
  and gyros get it there. Release the stick and the ship stops. Holds altitude in gravity.
- **FA-off**: Newtonian. The stick is raw thrust and torque; nothing damps; momentum is yours.
- Translation assist **is** the game's dampeners (Z, vanilla HUD icon). In gravity Z steps through
  three stages, SE1-style: on → altitude hold (vertical speed relative to the planet held,
  forward/lateral Newtonian) → off → on. In space it's on ↔ off. `TwoStageDampeners` in tuning
  turns the middle stage off.
- Rotation assist follows the dampeners when they change; **Shift+Z** flips it on its own.
- Turn rate and acceleration come from the grid as built (gyro torque / moment of inertia,
  thrust / mass, the game's speed and turn limits). Tuning values are multipliers on those.
- 3rd-person camera follows the ship; `ToggleFreeCam` (Numpad 5, Button12 on the Pro Controller)
  leaves it world-fixed.
- Mouse steering (target-gyro cockpits) chases the aim indicator like vanilla: the indicator can
  sit up to `MouseMaxAngle` off the nose and the ship turns toward it, slowing as it lines up.
- K-menu thrust overrides are added on top of the flight model's thrust.
- Only the ship you are piloting is affected.
- Live tuning page with every controller's axes and buttons, the merged commands, ship telemetry
  and every feel value (saved to `tuning.json`).

## Controls

Default gamepad layout (edit `bindings.json` next to the DLL; it reloads within a second):

| Input | Action |
|---|---|
| Left stick Y | Forward / back |
| Left stick X | Yaw |
| Right stick Y | Pitch (pull back = nose up) |
| Right stick X | Roll |
| RT / LT | Up / down |
| RB / LB | Strafe right / left |
| View (Back) | Toggle flight assist (`ToggleFA`) |
| Left stick click | Throttle to zero (`ThrottleZero`, only with IncrementalThrottle on) |
| Numpad 0 (keyboard) | Toggle flight assist (`ToggleFA`) |
| Numpad 5 (keyboard) | Camera follow / free (`ToggleFreeCam`) |
| Shift+Z (keyboard) | Toggle rotation assist (`ToggleRotationAssist`) |

`bindings.json` holds binding **sets** that are all merged: "Gamepad", "HOSAS A", "HOSAS B" and
"Keyboard extras". Each binding names an `Action` (Forward, Right, Up, Pitch, Yaw, Roll, ToggleFA,
ThrottleZero, ToggleRotationAssist, ToggleFreeCam), a `Device` (product name or part of it, `XInput`, or `Keyboard`), a `DeviceIndex`
for two identical sticks, an `Input` (X, Y, Z, RX, RY, RZ, Slider0, Slider1, Button1..,
Hat1Up..; for pads LeftX, LeftY, RightX, RightY, LT, RT, A, B, X, Y, LB, RB, Back, Start, LS, RS,
DUp..), plus `Invert`, `Deadzone`, `Expo`, `Scale` and `Range` ("Unit" for throttle levers).
The tuning page shows the exact device names and input names to use.

## Known limits

- Prototype: single player only.
- Rotation is owned by the plugin while you pilot: in the cockpit's target-orientation gyro mode
  the mouse indicator becomes a turn request (see above) instead of driving the gyros directly.
- Gyro and thruster power sliders aren't in SE2 yet; the tuning page's authority multipliers stand
  in for them (whole grid) until the game adds its own.
- No atmospheric aerodynamics or ground-vehicle modes yet (planned).
- Built against Space Engineers 2 4.0.0.3169 (Steam). A game update can break it.

## Logs

- Plugin: `%APPDATA%\SpaceEngineers2\Hosas\`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\` (search for "Plugin NOT loaded" if nothing happens)

## Third-party

Uses [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence - see
`0Harmony-LICENSE.txt`. Controller input uses the game's own SharpDX libraries.
`SE2Core/` and the build scaffolding come from Keen Software House's PrototypeEngineers skill (MIT).
See `THIRD-PARTY-NOTICES.md`.

## Licence

MIT - see `LICENSE`.

## Build from source

`run-game.ps1` builds, deploys a copy to `bin\Deploy` and launches the game.
`package.ps1` makes the shareable zip in `dist\`.
