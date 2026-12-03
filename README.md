# SE2Hosas

Fly ships in **Space Engineers 2** with a gamepad, HOSAS, HOTAS or HOSTAS. With **Computer Assist
(CA)** on, the ship's flight computer turns your stick into a target velocity and turn rate; with
it off, you fly fully Newtonian.

Space Engineers 2 only supports keyboard and mouse. SE2Hosas is a game plugin that reads Xbox-style
pads and DirectInput sticks, throttles, pedals and wheels, and flies the ship you're sitting in with
the ship's own thrusters and gyros. Keyboard and mouse keep working alongside your controllers.

> **Status: prototype.** Single player only. Built against Space Engineers 2 **4.0.0.3169**
> (Steam); a game update can break it.

## Contents

- [Features](#features)
- [How it fits with Space Engineers](#how-it-fits-with-space-engineers)
- [Before you run it](#before-you-run-it)
- [Install and run](#install-and-run)
- [Default controls](#default-controls)
- [Computer Assist (CA)](#computer-assist-ca)
- [Binding a HOSAS, HOTAS or other stick](#binding-a-hosas-hotas-or-other-stick)
- [Live tuning page](#live-tuning-page)
- [Troubleshooting](#troubleshooting)
- [Known limits](#known-limits)
- [Building from source](#building-from-source)
- [Roadmap](#roadmap)
- [Feedback and contributing](#feedback-and-contributing)
- [Credits and licence](#credits-and-licence)

## Features

- **Any controller**: Xbox-style pads (XInput) plus any DirectInput device: sticks, throttles,
  pedals, wheels, and Nintendo-mode pads such as the 8BitDo Ultimate 2C. Use several at once;
  their inputs are merged.
- **CA-on** (Computer Assist, default): the stick asks for a velocity and a turn rate, and the ship's real thrusters
  and gyros get it there. Let go and the ship stops. Holds altitude in gravity.
- **CA-off**: Newtonian. The stick is raw thrust and torque; nothing damps; momentum is yours.
- **Two-stage dampeners in gravity**, SE1-style: on → altitude hold → off.
- **Ship as built**: turn rates and acceleration come from the grid's actual gyros, thrusters and
  mass, and update live as blocks are added, damaged or switched off.
- **Mouse steering** in target-orientation cockpits that chases the aim indicator like vanilla.
- **Hot-reloaded config**: edit `bindings.json` or `tuning.json` while flying and changes apply
  within a second.
- **Live tuning page** in your browser: every controller's axes and buttons, the merged commands,
  ship telemetry and every feel value, editable while you fly.

## How it fits with Space Engineers

SE2Hosas tries to feel like part of the game: it uses the game's own controls, limits and ship
hardware wherever it can, borrows a few things players liked in Space Engineers 1, and adds what
controller flight needs on top.

### Keeps SE2's own behaviour

- **Dampeners are the game's dampeners.** Z, the HUD icon and the cockpit's dampener state are all
  vanilla; the plugin reads and presses the game's own toggle rather than inventing a second one.
- **The ship flies on its own hardware.** Thrust comes from the grid's real thrusters and turning
  from its real gyros, so a badly built or damaged ship flies like one.
- **The game's limits still apply**: its speed limit and turn-rate limit (tuning values scale
  them, `1` = vanilla).
- **Keyboard and mouse are untouched.** The game's own bindings keep working and blend with the
  controllers.
- **Mouse steering works like vanilla** target-orientation flight: the ship chases the aim
  indicator.
- **The vanilla third-person camera** still follows the ship's aim.
- **K-menu thrust overrides** still work (added on top of the flight model).
- **Other ships are left alone**: only the one you are piloting is affected.
- `Enabled` off on the tuning page gives you vanilla flight back without restarting.

### Brings back from Space Engineers 1

- **Joystick and gamepad flight.** SE1 could be flown with a controller; SE2 can't (yet).
- **Two-stage dampeners in gravity**: on → altitude hold → off, instead of SE2's plain on/off.
- **Gyro and thruster power limits**: SE1 had per-block power sliders. SE2 doesn't yet, so the
  tuning page's authority multipliers stand in for them (whole grid), until the game adds its own.

### Adds

- **Computer Assist (CA) flight model**: CA-on turns stick deflection
  into a target velocity and turn rate; CA-off is fully Newtonian, in rotation as well as
  translation.
- **Rotation assist as its own switch** (Shift+Z), so you can drift and rotate freely with
  translation assist still on, or the other way round.
- **Multi-device input**: any mix of pads, sticks, throttles and pedals at once, with per-binding
  deadzone, expo, invert, scale and throttle-lever range.
- **Incremental throttle**: an optional throttle that stays where you leave it.
- **Free-cam toggle**: leave the camera world-fixed and watch the ship fly past.
- **Live tuning page and hot-reloaded config files**, so you can tune the feel without restarting.
- **Dev aid**: Numpad 9 drops the ship above the nearest planet for quick atmosphere testing.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust where you got it, and back up any save you care about
first.

## Install and run

You need Space Engineers 2 from **Steam** (the plugin finds the game through Steam), on Windows.

1. Download the latest `SE2Hosas_v*.zip` from this repository's
   [Releases](https://github.com/robie1373/SE2Hosas/releases) page, or
   [build it yourself](#building-from-source).
2. Unzip it anywhere and plug in your controller(s).
3. Double-click **`launch.cmd`**. It finds the game through Steam and starts it with the plugin.
   If Steam asks whether to allow the custom launch arguments, allow it.
4. Load a world, sit in a ship's cockpit, and fly.
5. Optional: open <http://localhost:8742/> in a browser for live axes and tuning.

`launch.cmd` can't find Steam? Open PowerShell in the unzipped folder and run this once (it's
remembered afterwards):

```powershell
.\find-game.ps1 -SteamDir "D:\Path\To\Steam"
```

Prefer starting the game from Steam? Put this in the game's **Launch Options** (Steam → Space
Engineers 2 → Properties), using the full path to your unzipped folder:

```
-plugins:"C:\full\path\to\SE2Hosas.dll"
```

To stop using the plugin, start the game normally (or clear that launch option).

## Default controls

The plugin adds controller bindings on top of the game's own keyboard and mouse controls.

### Xbox-style gamepad

| Input | Action |
|---|---|
| Left stick Y | Forward / back |
| Left stick X | Yaw |
| Right stick Y | Pitch (pull back = nose up) |
| Right stick X | Roll |
| RT / LT | Up / down |
| RB / LB | Strafe right / left |
| View (Back) | Toggle computer assist (same as Z) |
| Left stick click | Throttle to zero (only with `IncrementalThrottle` on) |
| Right stick click | Camera: follow ship / free |

An equivalent set for an **8BitDo pad in Nintendo ("Pro Controller") mode** is included too.

### Keyboard

| Key | Action |
|---|---|
| Z | Dampeners / computer assist (the game's own key; see [Computer Assist](#computer-assist-ca)) |
| Shift+Z | Toggle rotation assist on its own |
| Numpad 0 | Toggle computer assist (same as Z) |
| Numpad 5 | Camera: follow ship / free (world-fixed) |
| Numpad 9 | Dev aid: drop the ship 2 km above the nearest planet's highest hills |

HOSAS and HOTAS have no defaults, because every stick is different: see
[Binding a HOSAS, HOTAS or other stick](#binding-a-hosas-hotas-or-other-stick).

## Computer Assist (CA)

Computer Assist (CA) is the ship's flight computer flying for you. It has two halves, translation
assist and rotation assist.

Translation assist **is** the game's inertia dampeners: Z toggles it and the vanilla HUD icon
shows it. Rotation assist follows the dampeners whenever they change, and **Shift+Z** flips it on
its own.

| Dampeners | Stick asks for | When you let go |
|---|---|---|
| **ON** (CA-on) | a velocity and a turn rate | the ship stops moving and turning; holds altitude in gravity |
| **ALT HOLD** (gravity only) | thrust forward/sideways, a vertical speed | vertical speed relative to the planet is held; everything else drifts |
| **OFF** (CA-off) | raw thrust and torque | nothing changes: momentum is yours |

In gravity, Z steps **ON → ALT HOLD → OFF → ON**. In space it's simply **ON ↔ OFF**. Set
`TwoStageDampeners` to off on the tuning page to skip ALT HOLD everywhere.

**Mouse steering**: in a cockpit using target-orientation gyro mode, the mouse moves an aim
indicator up to `MouseMaxAngle` (30°) off the nose and the ship turns toward it, slowing as it
lines up. While you steer with a stick, the indicator snaps back onto the reticle.

**Camera**: the third-person camera follows the ship. The free-cam toggle leaves it world-fixed so
you can watch the ship fly past.

## Binding a HOSAS, HOTAS or other stick

Bindings live in **`bindings.json`** next to `SE2Hosas.dll`. The plugin writes the defaults the
first time it runs, and reloads the file within a second of you saving it, so you can edit it
while flying.

1. Start the game with the plugin and open <http://localhost:8742/>. Every connected controller is
   listed with its exact **name** and its live **axis and button names**: move a stick or press a
   button to see which input it is.
2. Open `bindings.json` in a text editor (Notepad is fine). Find the empty `"HOSAS A"` set (or
   `"HOSAS B"`, or add a set of your own) and add a binding for each axis or button.
3. Save. Check the tuning page: the merged commands should move when you move the stick.

A binding names an **action**, the **device** and the **input**:

```json
{
  "Name": "HOSAS A",
  "Enabled": true,
  "Bindings": [
    { "Action": "Pitch",   "Device": "Right stick name", "Input": "Y", "Invert": true },
    { "Action": "Roll",    "Device": "Right stick name", "Input": "X" },
    { "Action": "Yaw",     "Device": "Right stick name", "Input": "RZ", "Expo": 0.3 },
    { "Action": "Forward", "Device": "Left stick name",  "Input": "Y", "Invert": true },
    { "Action": "Right",   "Device": "Left stick name",  "Input": "X" },
    { "Action": "Up",      "Device": "Left stick name",  "Input": "RZ" },
    { "Action": "ToggleCA", "Device": "Left stick name", "Input": "Button1" }
  ]
}
```

Replace the device names with the ones the tuning page shows. A part of the name is enough
(matching ignores upper and lower case).

**Actions**

| Kind | Actions |
|---|---|
| Axes | `Forward`, `Right`, `Up`, `Pitch`, `Yaw`, `Roll` (positive = forward, right, up, nose up, nose right, right wing down) |
| Buttons | `ToggleCA`, `ToggleRotationAssist`, `ToggleFreeCam`, `ThrottleZero`, `TeleportToPlanet` |

A button can also drive an axis action: bind it to `Up` with `"Scale": -1` and holding it means
"down".

**Binding fields**

| Field | Meaning | Default |
|---|---|---|
| `Action` | One of the actions above | (required) |
| `Device` | Product name or part of it; `XInput` for any Xbox pad; `Keyboard` | (required) |
| `Input` | DirectInput: `X`, `Y`, `Z`, `RX`, `RY`, `RZ`, `Slider0`, `Slider1`, `Button1`…, `Hat1Up`…<br>Xbox pad: `LeftX`, `LeftY`, `RightX`, `RightY`, `LT`, `RT`, `A`, `B`, `X`, `Y`, `LB`, `RB`, `Back`, `Start`, `LS`, `RS`, `DUp`…<br>Keyboard: `Numpad0`, `Shift+Z`… | (required) |
| `DeviceIndex` | Which of two identically named devices (two of the same stick): `0` or `1` | `0` |
| `DeviceGuid` | Exact DirectInput instance GUID. Most precise, but changes if the device moves USB port or PC | none |
| `Invert` | Flip the direction | `false` |
| `Deadzone` | Ignore movement below this fraction of travel (0–0.95) | `0.05` |
| `Expo` | Softens the centre for fine control: `0` linear, `1` fully cubic | `0` |
| `Scale` | Output multiplier; for a button on an axis action, the value it gives (e.g. `-1`) | `1` |
| `Range` | `Full` for sticks (−1..1); `Unit` for throttle levers and sliders (0..1) | `Full` |

All enabled sets are merged, so a stick set and the gamepad set can stay on together. Set
`"Enabled": false` to switch a set off without deleting it. If `bindings.json` won't parse, the
plugin falls back to the defaults and says so in its log.

## Live tuning page

While the game is running, <http://localhost:8742/> (or the next free port up to 8761) shows:

- every controller with its live axes and buttons
- the merged flight commands
- computer-assist, rotation-assist and camera state, with buttons to toggle them
- ship telemetry: mass, thrust, torque, speed and turn limits, acceleration
- every tuning value, editable while you fly

Changes apply instantly; **Save tuning** writes them to `tuning.json` next to the DLL. Most values
are multipliers on what the ship can do as built (`1` = exactly as designed). A few you may want:

| Setting | What it does | Default |
|---|---|---|
| `Enabled` | Master switch. Off = vanilla flight | on |
| `ThrustAuthority` / `TorqueAuthority` | Share of the ship's thrusters / gyro torque the controls may use | `1` |
| `PitchAuthority`, `YawAuthority`, `RollAuthority` | Per-axis share of gyro torque | `1` |
| `SpeedLimitScale` | CA-on top speed, as a multiplier on the game's speed limit | `1` |
| `TurnRampTime` | CA-on top turn rate = what the gyros reach in this many seconds | `1` |
| `IncrementalThrottle` | Forward stick moves a throttle that stays put, instead of springing back | off |
| `TwoStageDampeners` | ON → ALT HOLD → OFF in gravity; off = plain on/off | on |
| `MouseMaxAngle` | How far (degrees) the mouse aim indicator can lead the nose | `30` |
| `TeleportAltitude` | Height for the Numpad 9 dev teleport (metres) | `2000` |

The page describes every value when you hover over it.

## Troubleshooting

| Problem | Try |
|---|---|
| Nothing happens in game | Check the game log in `%APPDATA%\SpaceEngineers2\Temp\Logs\` for "Plugin NOT loaded". Make sure Steam allowed the launch arguments. |
| A controller does nothing | Is it listed on the tuning page? Wireless pads often go to sleep: wake it up. Check the binding's `Device` matches the name shown. |
| An axis moves the wrong way | Set `"Invert": true` on that binding. |
| The ship drifts with sticks centred | Raise that binding's `Deadzone`. |
| The plugin stopped working after a game update | The game changed under it; see the plugin log and check for a newer build. |

Logs:

- Plugin: `%APPDATA%\SpaceEngineers2\Hosas\`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\`

## Known limits

- Prototype: single player only.
- Only the ship you are piloting is affected.
- While you pilot, the plugin owns rotation: in target-orientation cockpits the mouse indicator
  becomes a turn request instead of driving the gyros directly.
- SE2 has no per-grid gyro or thruster power sliders yet; the tuning page's authority multipliers
  stand in for them (whole grid) until the game adds its own.
- K-menu thrust overrides are added on top of the flight model's thrust.
- No atmospheric aerodynamics or ground-vehicle modes yet.
- Built against Space Engineers 2 4.0.0.3169 (Steam). A game update can break it.

## Building from source

Requirements:

- Windows, with Space Engineers 2 installed through Steam (the build references the game's DLLs)
- [.NET SDK](https://dotnet.microsoft.com/download) 9 or newer (10 works)

```powershell
git clone https://github.com/robie1373/SE2Hosas.git
cd SE2Hosas
.\run-game.ps1
```

`run-game.ps1` finds the game through Steam (remembered in `Game2Dir.local.props`, which is per
machine and not committed), builds, copies the plugin to `bin\Deploy\` and starts the game with it.
The game locks the DLL it loaded, so it always runs that copy. Close the game before running it
again.

| Command | Does |
|---|---|
| `.\run-game.ps1` | Build, deploy, launch |
| `.\run-game.ps1 -NoLaunch` | Build and deploy only, then start the game yourself |
| `.\run-game.ps1 -NoBuild` | Deploy and launch the last build |
| `.\package.ps1 -Version 0.2.0` | Release build and a shareable zip in `dist\` |

Project layout:

| Path | What's there |
|---|---|
| `HosasPlugin.cs` | Plugin entry point |
| `Controls.cs` | Glue: bindings → commands, button presses, computer-assist state, hot reload |
| `Input/` | Device polling (XInput, DirectInput, keyboard) and bindings |
| `Flight/` | The flight model and tuning values |
| `Game/` | Harmony hooks into the game and the per-ship controller |
| `TuningServer.cs` | The local tuning web page |
| `SE2Core/` | Shared plugin plumbing from the PrototypeEngineers skill (feature switches, logging, version checks) |
| `tools/` | Launcher scripts and licence files that ship in the zip |

## Roadmap

Planned features, grouped by theme (not in priority order).

### Configuration

- **In-game configuration GUI** to replace the external browser page: bindings for every axis and
  button (keyboard, mouse, pads, two HOSAS sets), all tuning values, a live axis monitor, and
  backup / export / import.
- **Default HOSAS binding sets**, built and tested on real hardware.

### Controllers

- **Steering wheel and pedals** (Logitech, Thrustmaster, Fanatec and other DirectInput wheels).
  The input side should mostly work already: wheels and pedals are ordinary DirectInput axes, and
  `Range: "Unit"` and `Invert` handle pedals that read 0..1 or backwards. What's left is deciding
  how a wheel and two or three pedals map onto six degrees of freedom:
  - rovers: wheel = steering, throttle and brake pedals, clutch free to bind (handbrake, say)
  - ships: a "freighter helm" for big haulers, with the wheel on yaw or roll (player's choice),
    throttle = forward thrust, brake = reverse thrust or braking, clutch = vertical or a modifier
  - whether pedals can be combined into one axis, and how a modifier pedal switches what the
    wheel does
- **Tank-style controls for rovers**: twin sticks or twin pedals, each side driving its own side's
  wheels or tracks.

### Atmospheric flight

- **Atmospheric flight model**: drag and lift scaled by air density (none in vacuum, thin in low
  gravity, thick at 1 g and above).
- **Control and lift surfaces**. Two possible routes, still to be decided:
  - new blocks (wings, ailerons, elevators, rudders) with their own aerodynamic characteristics
  - a paint-gun style tool that marks existing blocks as lift or control surfaces, so any hull can
    become an aircraft

### Flight and HUD

- **Velocity HUD**: signed velocity relative to the locked target, else the thing under the
  reticle, else the planet you're in the gravity of, else world origin.
- **Per-grid gyro and thruster power controls**, until SE2 adds its own.

The working list is in [TODO.md](TODO.md). Ideas welcome: see below.

## Feedback and contributing

This is a hobby prototype. Bug reports, controller reports ("my stick shows up as …") and ideas
are welcome as [GitHub issues](https://github.com/robie1373/SE2Hosas/issues). When reporting a
problem, include the game version, your controllers, and the plugin log from
`%APPDATA%\SpaceEngineers2\Hosas\`. Pull requests are welcome too; for anything big, open an issue
first so we can talk it over.

## Credits and licence

SE2Hosas is MIT-licensed: see [LICENSE](LICENSE).

- Uses [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence: see
  `0Harmony-LICENSE.txt`.
- `SE2Core/` and the build scaffolding come from Keen Software House's
  [PrototypeEngineers skill](https://github.com/KeenSoftwareHouse/Se2PrototypeHubandSkill) (MIT).
- Controller input uses the game's own SharpDX libraries.

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Space Engineers 2 is © Keen Software House;
this project is not affiliated with or endorsed by Keen Software House.
