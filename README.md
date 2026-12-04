# SE2Hosas

Fly ships in **Space Engineers 2** with a gamepad, HOSAS, HOTAS or HOSTAS. With **Computer Assist
(CA)** on, the ship's flight computer turns your stick into a target velocity and turn rate; with
it off, you fly fully Newtonian.

Space Engineers 2 only supports keyboard and mouse. SE2Hosas is a game plugin that reads Xbox-style
pads and DirectInput sticks, throttles, pedals and wheels, and flies the ship you're sitting in with
the ship's own thrusters and gyros. The keyboard keeps working alongside your controllers, and the
mouse becomes a look-around camera. Unplug your controllers and the game is plain vanilla again.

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
- [Config files](#config-files)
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
- **Device sets**: one file per controller setup (its devices, bindings and its own tuning),
  switched on the tuning page and remembered. Built in: Xbox pad, Virpil WarBRD-D HOSAS, 8BitDo
  Pro Controller.
- **Every config change is versioned**: each version of every bindings and settings file is kept
  and can be restored from the tuning page. Nothing is ever overwritten without a copy.
- **Friendly device names**: rename a stick that Windows names wrongly; bindings can use the name.
- **CA-on** (Computer Assist, default): the stick asks for a velocity and a turn rate, and the ship's real thrusters
  and gyros get it there. It's proportional: a small deflection asks for a small speed, full
  deflection for the ship's top speed. Let go and the ship stops. Holds altitude in gravity.
- **CA-off**: Newtonian. The stick is raw thrust and torque; nothing damps; momentum is yours.
- **Velocity HUD** (being tested): a small 3D axis gizmo right of the reticle, like the axes widget
  of a 3D modelling program. The ship's axes (forward blue, right red, up green) seen from behind
  and above, your velocity as an amber arrow with its shadow on the floor, and the signed m/s of
  each component at the axis tips, so you know which thrusters to fire with CA off. Arrow length
  eases out: half way = 20 m/s (the inner floor ring). Below 5 m/s on every axis it zooms in
  (inner ring = 2 m/s, its label turns amber) for fine positioning. In gravity a faint "g" arrow shows which
  way is down, plus your climb rate.
- **Two-stage dampeners in gravity**, SE1-style: on → altitude hold → off.
- **Ship as built**: turn rates and acceleration come from the grid's actual gyros, thrusters and
  mass, and update live as blocks are added, damaged or switched off.
- **Mouse look**: with a controller connected, the mouse looks around and never steers; the scroll
  wheel stays the game's own (zoom where the game supports it).
- **Vanilla without a controller**: no controller connected, no plugin; plug one in and it flies.
- **Hot-reloaded config**: edit any of the [config files](#config-files) while flying and changes
  apply within a second.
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
- **Keyboard flight keys keep working** and blend with the controllers.
- **No controller = vanilla.** With no bound controller connected the plugin does nothing at all:
  keyboard and mouse fly exactly as in the unmodded game, in either gyro mode.
- **The game's own controls.** The mouse look moves the game's own cockpit camera, and controller
  buttons for game functions (dampeners, first/third person) press the game's own handlers, so
  the HUD and the game's state always agree.
- **K-menu thrust overrides** still work (added on top of the flight model).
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
- **Mouse look**: with a controller connected, the mouse only looks around (the view turns with
  the ship) and never steers. CenterView puts the view back on the nose.
- **Passive without a controller**: no bound controller connected means plain vanilla keyboard and
  mouse flight; the plugin takes over again the moment you plug a controller back in.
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

The plugin adds controller bindings on top of the game's own keyboard and mouse controls. Its
keys below only work while a controller from the active device set is connected; without one, the
game is vanilla.

### Device sets

Controller bindings come in **device sets**, one per controller setup (a stick pair plus pedals is
one set). Exactly one is active; pick it from the **Device set** list on the
[tuning page](#live-tuning-page) (or bind `NextDeviceSet` to a button). The choice is saved, so
next time the game starts with the set you used last. Each set also keeps its own feel tuning
(thrust and torque authority, speed scales and so on), so switching from a pad to a HOSAS brings
that setup's tuning with it. The keyboard keys below are the same in every set. Built-in sets:

| Device set | File | For |
|---|---|---|
| Xbox pad | `xbox-pad.json` | Any Xbox-style (XInput) pad (active on a fresh install) |
| Virpil WarBRD-D HOSAS | `virpil-warbrd-hosas.json` | A pair of Virpil WarBRD-D sticks (the author's tested layout; see the [binding example](#binding-a-hosas-hotas-or-other-stick)) |
| 8BitDo Pro Controller (Nintendo mode) | `8bitdo-pro-controller.json` | An 8BitDo pad in Nintendo ("Pro Controller") mode |

If you switch to a set whose controller isn't plugged in, the plugin goes passive (vanilla) until
you plug it in or switch back on the tuning page.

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
| Right stick click | Center view (mouse look back on the nose) |


### Keyboard

| Key | Action |
|---|---|
| Z | Dampeners / computer assist (the game's own key; see [Computer Assist](#computer-assist-ca)) |
| Shift+Z | Toggle rotation assist on its own |
| Numpad 5 | Center view (mouse look back on the nose) |
| Numpad 8 | Open the in-game controller settings page (click a slot, press a button to bind it; works even with no controller; Escape closes it). Rebind by giving `OpenControllerSettings` a binding |
| Numpad 9 | Dev aid: drop the ship 2 km above the nearest planet's highest hills (uses the game's admin teleport; not yet verified in every setup) |

The plugin only adds keys for things the game has no key for. Game controls (Z, V, ...) stay on
whatever key you gave them in the game's own settings; the plugin doesn't duplicate them.

Other sticks have no built-in device set, because every stick is different: see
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

**Mouse**: while the plugin flies, the mouse never steers; the sticks own the ship. (Mouse and
sticks steering at once felt wrong in testing, and the mouse's aim point fought CA-off Newtonian
rotation.) In a cockpit using target-based gyro mode the mouse looks around instead: the look is
held relative to the ship, so the view turns with it, and the aim indicator stays on the nose. In
first person you turn your head in the cockpit; in third person the camera orbits the ship.
**CenterView** puts the view back on the nose. The scroll wheel is left to the game. In Angular
gyro mode the game has no aim point to look with, so the mouse does nothing. The same rule (mouse =
camera) is meant to carry over to controllable turrets and cameras if SE2 adds them.

**No controller, no plugin**: with `RequireController` on (the default), the plugin only flies
while a controller that your bindings use is connected. With none connected it is completely
passive: its buttons and keys (Numpad 5/9, Shift+Z) do nothing and Z, mouse and keyboard behave
exactly as in vanilla, in either gyro mode. Unplug mid-flight and, after a 1-second grace period (so
one dropped USB read doesn't hand the ship over), the plugin parks the aim point on the nose for
half a second so the ship doesn't swing, then lets go. Plug the controller back in and the plugin
takes over again.

**Menus pause the plugin** (verified): while a game screen that blocks gameplay input is open (the G
terminal, the pause menu, a dialog, the controller settings page), the sticks stop flying the ship
and the plugin's own buttons (computer assist, camera, CenterView, teleport...) do nothing, just as
the game ignores its own keys there. `Game:` buttons still reach the game, which decides for itself
what a menu lets through (a menu's own key still closes it).

**Game keys on the controller** (being tested): any game control you can bind to a key can also be
bound to a controller button, with `"Action": "Game:<action id>"`. Find the id on the in-game
controller settings page (Numpad 8, column "Action id"). The button acts like holding the key:
held while you hold it. The game only presses actions that have a key in its own Settings >
Controls, and only where that key would work (a ship control does nothing on foot). `ToggleCA`
(Z) and `ToggleCameraMode` (V) keep their own built-in actions.

**In-game controller settings page** (being tested): Numpad 8 opens a full-screen page listing
the game's controls by category with their keys and your active device set's two controller
bindings, plus a search box. While it's open the ship ignores the sticks; Escape closes it.
- **Bind:** click a Controller 1 or Controller 2 slot, then press the button you want on a
  controller of the active device set (buttons already held when you click are ignored until
  released). On the axis rows (Forward, Right, Up, Pitch, Yaw, Roll) move the axis instead,
  toward the positive direction (forward, right, up, nose up, nose right, right wing down);
  pushing it the other way saves it inverted. Click the slot again to cancel; 10 s timeout.
- **Clear:** right-click a slot.
- Every change is saved at once into the device-set file (the old version is kept in `history\`)
  and takes effect immediately. Replacing a slot keeps its deadzone, expo, scale and range. A slot
  past the end becomes the action's next binding. If the input is already used by another action,
  the page says so (it still saves; both actions fire).
- **Axis rows** (Forward / Backward axis ... Roll axis) have two axis slots (Controller 1 and 2,
  axes only) and a button pair below them: "+ forward" and "- backward" (and so on per axis).
  A button there drives the axis full that way while held, e.g. a hat for strafing.
- **Shaping on the axis slots:** Invert, No centre (lever) (for a throttle lever or slider without
  a centre detent: all the way back = 0, all the way forward = full; unticked, the centre is 0
  and back is full reverse), Deadzone (0 to 0.5) and Expo (0 = linear, 1 = fully cubic, softer
  centre), plus a live bar: the grey marker is the raw input, the amber fill what the ship gets.
  Edits show on the bar at once and are saved (versioned) 0.8 s after you stop changing them.
  Button slots have no shaping.
- **Fire and tools:** in a ship, `ToolPrimaryAction` fires the guns or runs the drill (whichever
  the toolbar has selected), and `ToolSecondaryAction` is the right-click mode (the drill's
  terrain-clearing mode); `ShootPrimary` is shooting on foot and does nothing in a ship. None of
  these is on the game's own Controls page; they're listed under "Other (not on the game's Controls
  page)" at the bottom and can be bound to a trigger like anything else.
  That group also has the game's hidden actions. Actions with no key at all can't be pressed (the
  game presses an action through its key), so they're left out; the plugin log names them.
- Not yet: a button in the pause menu. Keyboard and mouse keys stay on the game's own Settings >
  Controls page.

## Binding a HOSAS, HOTAS or other stick

Each controller setup is a **device set** file in `%APPDATA%\SpaceEngineers2\Hosas\devicesets\`
(see [Config files](#config-files)). The plugin reloads it within a second of you saving it, so
you can edit it while flying, and keeps a copy of every version. (An interactive "press the
button you want" binding screen is on the [roadmap](#roadmap).)

1. Start the game with the plugin and open <http://localhost:8742/>. Every connected controller is
   listed with its **name**, **USB id** and live **axis and button names**: move a stick or press
   a button to see which input it is. Press **Rename** next to a stick to give it a friendly name
   (handy when Windows names it wrongly).
2. Copy one of the files in `devicesets\` to a new name (say `my-hotas.json`) and open it in a
   text editor (Notepad is fine). Give it a `Name` and a binding for each axis or button.
3. Save, pick your set on the tuning page, and check that the merged commands move with the
   stick.

A device set file looks like this (shortened):

```json
{
  "Name": "Virpil WarBRD-D HOSAS",
  "Devices": {
    "VID_3344&PID_83EB": "Left VPC WarBRD-D",
    "VID_3344&PID_03EB": "Right VPC WarBRD-D"
  },
  "Bindings": [
    { "Action": "Pitch",   "Device": "VID_3344&PID_03EB", "Input": "Y", "Deadzone": 0.03, "Expo": 0.2 },
    { "Action": "Roll",    "Device": "VID_3344&PID_03EB", "Input": "X", "Deadzone": 0.03, "Expo": 0.2 },
    { "Action": "Yaw",     "Device": "VID_3344&PID_03EB", "Input": "Z", "Deadzone": 0.05, "Expo": 0.2 },
    { "Action": "CenterView",       "Device": "VID_3344&PID_03EB", "Input": "Button12", "Deadzone": 0 },
    { "Action": "ToggleCameraMode", "Device": "VID_3344&PID_03EB", "Input": "Button30", "Deadzone": 0 },
    { "Action": "Forward", "Device": "VID_3344&PID_83EB", "Input": "Y", "Deadzone": 0.03 },
    { "Action": "Right",   "Device": "VID_3344&PID_83EB", "Input": "X", "Deadzone": 0.03 },
    { "Action": "Up",      "Device": "VID_3344&PID_83EB", "Input": "Z", "Deadzone": 0.05 },
    { "Action": "ToggleCA", "Device": "VID_3344&PID_83EB", "Input": "Button30", "Deadzone": 0 }
  ],
  "Tuning": { "ThrustAuthority": 1, "TorqueAuthority": 1 }
}
```

- `Name`: what the tuning page's list shows. The file name (without `.json`) is the set's id.
- `Devices`: friendly names by USB id (the tuning page's Rename button writes these). A binding's
  `Device` can then say `"Left VPC WarBRD-D"` instead of the id. Every device listed in the file's
  bindings counts towards "a controller is connected".
- `Bindings`: every axis and button of this setup. Several devices in one set work together (a
  stick pair plus pedals, say).
- `Tuning`: this set's own values for the [device-set settings](#live-tuning-page); the tuning
  page's **Save tuning** writes them. Missing values take the defaults.

That's the author's Virpil WarBRD-D pair, as flown and tested:

- right stick `VID_3344&PID_03EB`: forward = nose down, back = nose up, left/right = roll, twist =
  yaw; Button12 = CenterView (it's also the author's eye-tracker toggle, so one press recentres
  both); Button30 = first/third person
- left stick `VID_3344&PID_83EB`: forward/back = forward/back, left/right = strafe, twist clockwise =
  up, anticlockwise = down; Button30 = computer assist
- deadzones: `0.03` on the main axes, `0.05` on the twists; expo `0.2` on rotation, none on
  translation (omitted fields take the defaults below)

For `Device`, use what the tuning page shows for your stick: its **friendly name** (if you gave
it one), its **USB id** (`VID_xxxx&PID_xxxx`, exact) or its Windows **name** (a part is enough;
case is ignored). Prefer the USB id: Windows sometimes gives two different sticks the
same name (both Virpils above report themselves as "RIGHT VPC Stick"), and the USB id doesn't
change when you move the stick to another port.

**Actions**

| Kind | Actions |
|---|---|
| Axes | `Forward`, `Right`, `Up`, `Pitch`, `Yaw`, `Roll` (positive = forward, right, up, nose up, nose right, right wing down) |
| Buttons | `ToggleCA`, `ToggleRotationAssist`, `CenterView`, `ToggleCameraMode`, `NextDeviceSet`, `ThrottleZero`, `TeleportToPlanet`, `OpenControllerSettings` |
| Game controls | `Game:<action id>`: any game control, ids on the in-game controller settings page (see [Computer Assist](#computer-assist-ca), "Game keys on the controller") |

A button can also drive an axis action: bind it to `Up` with `"Scale": -1` and holding it means
"down".

**Binding fields**

| Field | Meaning | Default |
|---|---|---|
| `Action` | One of the actions above | (required) |
| `Device` | Friendly name from the set's `Devices`, USB id (`VID_xxxx&PID_xxxx`), or Windows product name or part of it; `XInput` for any Xbox pad; `Keyboard` | (required) |
| `Input` | DirectInput: `X`, `Y`, `Z`, `RX`, `RY`, `RZ`, `Slider0`, `Slider1`, `Button1`…, `Hat1Up`…<br>Xbox pad: `LeftX`, `LeftY`, `RightX`, `RightY`, `LT`, `RT`, `A`, `B`, `X`, `Y`, `LB`, `RB`, `Back`, `Start`, `LS`, `RS`, `DUp`…<br>Keyboard: `Numpad5`, `Shift+Z`… | (required) |
| `DeviceIndex` | Which of two devices with the same name or USB id (two of the same stick): `0` or `1` | `0` |
| `DeviceGuid` | Exact DirectInput instance GUID. Most precise, but changes if the device moves USB port or PC | none |
| `Invert` | Flip the direction | `false` |
| `Deadzone` | Ignore movement below this fraction of travel (0–0.95) | `0.05` |
| `Expo` | Softens the centre for fine control: `0` linear, `1` fully cubic | `0` |
| `Scale` | Output multiplier; for a button on an axis action, the value it gives (e.g. `-1`) | `1` |
| `Range` | `Full` for sticks (−1..1); `Unit` for throttle levers and sliders (0..1) | `Full` |

If a file won't parse, the plugin keeps flying with the last version that did, leaves your file
untouched, and shows the problem at the top of the tuning page and in its log. A device set that
won't parse is greyed out in the list until you fix it. While a file won't parse, the plugin also
refuses to save over it (Save tuning, switching set, Rename), so your broken edit is never replaced
by the last good version; fix or restore the file first.

## Config files

Your config lives in **`%APPDATA%\SpaceEngineers2\Hosas\`**, outside the plugin folder, so
installing a new version of the plugin never touches it:

| File | Holds |
|---|---|
| `bindings.json` | Which device set is active, and the plugin's keyboard keys |
| `settings.json` | Global settings (the same whatever controller you use) |
| `devicesets\*.json` | One file per controller setup: its devices, bindings and its own tuning |
| `history\` | Every version of each of the files above |

The plugin writes the defaults only for files that don't exist yet. Edit any file while flying;
changes apply within a second.

### Every version is kept

Every time the plugin writes one of these files (switching device set, renaming a device, saving
tuning, restoring), it first keeps a copy, and every edit you make by hand is copied the next time
the plugin reads the file. Copies go to `history\<file>\` with a date-time stamp and a reason in
the name, for example `history\devicesets\xbox-pad\20261203-141502-317_saved-tuning.json`. Nothing
is ever deleted or overwritten without a copy, and restoring an old version is itself a new
version, so a restore can be undone too.

To go back, use **History and restore** on the tuning page: pick a file under **Files which can be
restored**, pick a version under **Version of File Selected Above to Restore**, then Restore. The
page only offers the files in use right now (`bindings.json`, `settings.json` and the active
device set's file), plus any device set that won't parse, marked "(unreadable)", so you can repair
it. To restore a different device set, switch to it first. Every set's history stays in
`history\` either way, and you can always copy a file out of there by hand.

> **You have to clean up `history\` yourself for now.** The plugin never deletes anything, so the
> folder grows a little with every change (each copy is a few kB). Delete old copies whenever you
> like. A "keep the last N versions" setting is on the [roadmap](#roadmap).

## Live tuning page

While the game is running, <http://localhost:8742/> (or the next free port up to 8761) shows:

- the **Device set** list (switch sets; the choice is saved) and whether the plugin is flying
  (a controller from the set is connected) or passive
- problems reading any config file, if there are any
- every connected controller with its name, USB id and live axes and buttons (a controller
  disappears from the list when you unplug it and comes back when you plug it in), with a
  **Rename** button for a friendly name
- the merged flight commands
- computer-assist and rotation-assist state, with buttons to toggle them
- ship telemetry: mass, thrust, torque, speed and turn limits, acceleration
- every tuning value, editable while you fly, in two coloured groups: **Global** (green, saved to
  `settings.json`) and the **active device set's** own values (amber, saved to that set's file)
- **History and restore**: every saved version of the config files in use, with Restore (see
  [Every version is kept](#every-version-is-kept), including the cleanup warning)

Changes apply instantly; **Save tuning** writes both groups (keeping a copy of each file's old
version). Most values are multipliers on what the ship can do as built (`1` = exactly as
designed). A few you may want:

| Setting | Group | What it does | Default |
|---|---|---|---|
| `Enabled` | Global | Master switch. Off = vanilla flight | on |
| `TwoStageDampeners` | Global | ON → ALT HOLD → OFF in gravity; off = plain on/off | on |
| `VelocityHud` | Global | Show the velocity gizmo (forward / right / up, gravity and climb rate) while the plugin flies | on |
| `RequireController` | Global | Fly with the plugin only while a bound controller is connected; otherwise vanilla | on |
| `TeleportAltitude` | Global | Height for the Numpad 9 dev teleport (metres) | `2000` |
| `ThrustAuthority` / `TorqueAuthority` | Device set | Share of the ship's thrusters / gyro torque the controls may use | `1` |
| `PitchAuthority`, `YawAuthority`, `RollAuthority` | Device set | Per-axis share of gyro torque | `1` |
| `SpeedLimitScale` | Device set | CA-on top speed, as a multiplier on the game's speed limit | `1` |
| `TurnRampTime` | Device set | CA-on top turn rate = what the gyros reach in this many seconds | `1` |
| `IncrementalThrottle` | Device set | Forward stick moves a throttle that stays put, instead of springing back | off |

The page describes every value when you hover over it.

## Troubleshooting

| Problem | Try |
|---|---|
| Nothing happens in game | Check the game log in `%APPDATA%\SpaceEngineers2\Temp\Logs\` for "Plugin NOT loaded". Make sure Steam allowed the launch arguments. |
| A controller does nothing | Is it listed on the tuning page? Wireless pads often go to sleep: wake it up. Check the binding's `Device` matches the name or USB id (`VID_xxxx&PID_xxxx`) shown. Two sticks with the same name? Use the USB id. |
| An axis moves the wrong way | Set `"Invert": true` on that binding. |
| The ship drifts with sticks centred | Raise that binding's `Deadzone`. |
| The plugin stopped working after a game update | The game changed under it; see the plugin log and check for a newer build. |

Logs:

- Plugin: `%APPDATA%\SpaceEngineers2\Hosas\`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\`

## Known limits

- Prototype: single player only.
- While the plugin flies, the mouse can't steer. In Angular gyro mode it does nothing at all.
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

- **Interactive binding** (in game or in the web page): browse every control in a tree, or search
  for it, pick it, then just move the axis or press the button you want; no button numbers to
  memorise. Covers the plugin's actions and every game control that can take a key.
- **In-game configuration GUI** to replace the external browser page: bindings, all tuning values,
  a live axis monitor, and backup / export / import.
- **More built-in device sets** for common sticks and HOTAS sets, as players report their layouts.
- **History pruning**: a "keep the last N versions" setting or a small cleanup tool for
  `history\`.
- **Pinky lever** (the Virpil's centreless Slider0): find it a job, e.g. boost, brake or the speed
  limiter's cap.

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
- **Every game control on a controller button**: anything the game lets you bind to a key
  (lights, parking brake, power, camera, toolbar slots…) bindable to a controller button too.
- **Stick camera look**: look around with a thumb stick or hat, like the mouse does.
- **Eye tracking** (Tobii or similar) for camera look, with a toggle that also recentres.

### Atmospheric flight

- **Atmospheric flight model**: drag and lift scaled by air density (none in vacuum, thin in low
  gravity, thick at 1 g and above).
- **Control and lift surfaces**. Two possible routes, still to be decided:
  - new blocks (wings, ailerons, elevators, rudders) with their own aerodynamic characteristics
  - a paint-gun style tool that marks existing blocks as lift or control surfaces, so any hull can
    become an aircraft

### Flight and HUD

- **Velocity vectors HUD**, to make CA-off flight readable: signed velocity relative to the locked target, else the thing under the
  reticle, else the planet you're in the gravity of, else world origin.
- **Per-grid gyro and thruster power controls**, until SE2 adds its own.
- **Speed limiter** with a 20 m/s notch, to stay under SE2's no-crash-damage speed.
- **Free cam** (if players ask for it): a world-fixed camera that doesn't turn with the ship.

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
