# SE2Hosas to-do

Grouped by theme, not priority. The README's Roadmap is the public version of this list.

## Priorities (user's order, 2026-12-03)
1. **Device sets** (built 2026-12-03, testing; replaced the v2 "profiles").
2. **Velocity vectors HUD** for CA-off flight (see Flight and HUD).
3. **Interactive binding UI** (see Configuration).
2 and 3 can swap: do whichever is the lower-hanging fruit first.

## Configuration
- [ ] **Interactive binding UI** (in game or in the web page). Map any mappable control (every
      plugin action and every game control that can take a key) to a stick without knowing button
      numbers:
  - browse controls in a tree / folders (e.g. Flight > Rotation > Pitch, Camera > Center view,
    Ship > Lights), plus a search box
  - pick a control, choose "set / edit binding", and the UI listens: move an axis or press a
    button on any controller and that becomes the binding (axis vs button detected; invert and
    deadzone editable after)
  - shows the current binding with the device's friendly name
- [ ] In-game configuration GUI replacing the external tuning page (http://localhost:8742/).
      Decided 2026-12-03 (user OK): the web page stays a thin dev/debug tool; no rich UI (binding UI
      included) gets built there. Spike SE2's in-game UI (terminal tab / overlay) before the
      binding UI. Spike done (code reading): yellow-green, see docs/in-game-ui-spike.md. Next: the
      half-day proof screen described there. Wanted:
      remap every axis/button (keyboard + mouse, pads, 2 HOSAS sets), all tuning values, live axis
      monitor, backup / export / import, "Save Settings" and "Save and Backup Settings" buttons.
- [ ] Device sets (built, testing). Files in %APPDATA%\SpaceEngineers2\Hosas: bindings.json v3
      (ActiveDeviceSet + Keyboard), settings.json (global tuning), devicesets\<id>.json (Name,
      Devices friendly names, Bindings, per-set Tuning incl. thrust/torque authority). One set
      active at a time, no merging (HOSAS + pedals is its own set). Tuning page: Device set list,
      Global (green) / device-set (amber) tuning groups, problems box, History + Restore.
      NextDeviceSet action. Numpad0 CA duplicate removed (game's own keys are respected).
      Live files migrated by script from the old bin\Deploy v2 bindings.json + tuning.json (old
      files left in place).
- [ ] **Versioning is a hard rule**: every write of any config file keeps a restorable copy in
      history\ (hand edits snapshotted on read; restore is itself versioned; nothing deleted).
- [ ] History pruning: "keep last N versions" setting or small cleanup tool. Until then the README
      and tuning page warn that players clean up history\ themselves.
- [ ] Read the game's own key bindings when pressing game controls (so a rebound Z/V still works).

## Bugs / open
- [ ] Angular-gyro mode with a controller connected: mouse should do nothing; never reported.
- [ ] 8BitDo Pro Controller is noisy on the HOSAS PC (sticks pegged at -1, buttons flicker, mappings
      differ from the old PC); its set is disabled. Investigate connection mode / Steam Input.
- [ ] Hot-plug each Virpil on its own (only both together tested).

## Controllers
- [ ] Every game control that can be bound to a key bindable to a controller button (lights,
      parking brake, power, toolbar slots...). Done so far: ToggleCA (Z), ToggleCameraMode (V).
      Ideally generic: press the game's own input action rather than one hand-written hook each.
- [ ] Thumb-stick camera look: an axis action (left stick RX/RY on the Virpil) that turns the
      mouse-look view like the mouse does (left stick Button5 click is free for it).
- [ ] Free cam, if players ask for it: a world-fixed camera that doesn't turn with the ship (watch
      your attitude while tumbling CA-off, screenshots). Removed in favour of mouse look.
- [ ] Eye tracking (Tobii or similar): head/eye look for the camera, with a toggle button that
      also recentres (CenterView already on right-stick Button12).
- [ ] Find a use for the left stick's pinky lever (Slider0, no centre): boost, brake or speed limiter.
- [ ] Steering wheel + pedals (DirectInput wheels such as Logitech/Thrustmaster/Fanatec). Input
      should mostly work already (plain DirectInput axes); the open work is the mapping to 6DOF:
  - Rovers: wheel = steering, throttle / brake pedals, clutch pedal free to bind (e.g. handbrake).
  - Ships: a wheel-and-pedals "freighter helm": wheel = yaw (or roll, user's choice), throttle
    pedal = forward thrust, brake pedal = reverse thrust / braking, clutch = vertical or a modifier.
    Fun for big heavy haulers.
  - Pedal axes usually read 0..1 or are inverted: `Range: "Unit"` + invert, maybe a
    combined-pedals option. Decide how a modifier pedal changes what the wheel does.
  - Force feedback is out of scope unless it turns out cheap.
- [ ] Tank-style rover controls: twin stick / twin pedal, each side drives one side's wheels/tracks.
      (Also plain joystick-style rover driving.)

## Atmospheric flight
- [ ] Atmospheric flight model: drag and lift scaled by air density (zero-g vacuum, low-g thin,
      1g+ thick).
- [ ] Control and lift surfaces. Decide between:
  - new blocks (wings, ailerons, elevators, rudders) with aerodynamic characteristics, or
  - a paint-gun style tool that paints lift/control surfaces onto existing blocks.

## Flight and HUD
- [ ] Speed limiter with a 20 m/s "notch", to make it easy to stay under SE2's no-crash-damage
      speed. Settable cap (bindable up/down or a lever), with a detent at 20 m/s.
- [ ] Velocity vectors HUD (priority 2; makes CA-off flyable): signed velocity components relative to (1) locked target, (2) entity under the
      reticle, (3) the planet whose gravity the grid is in, (4) world origin, in that priority.
- [ ] Own per-grid gyro / thruster power controls; switch to the game's own when SE2 adds them.

## Done
- [x] Migrate the project to the HOSAS machine (2026-12-03).
- [x] Virpil HOSAS A layout built and verified in game; sticks matched by USB id (both report the
      same Windows name).
- [x] CA-off rotation is fully Newtonian (verified).
- [x] Passive/vanilla with no controller; unplug/replug hand-over verified.
- [x] Mouse never steers with a controller connected (mouse = camera). Chase steering and vanilla
      mouse steering removed.
- [x] Free cam removed (README roadmap: back if players ask).
- [x] CenterView (R Button12, verified in first and third person) and the game's V camera toggle
      (R Button30).
- [x] Mouse look in first and third person (verified). First person: the cockpit writes the
      camera's RotationData from the look. Third person: the game's spring camera only re-aims while
      the ship moves, so ShipControl.ThirdPersonLook orbits it with the public
      ThirdPersonCameraComponent.ForceRotation(yaw, pitch).

## Accepted as-is (revisit only if a reason comes up)
- K-menu thrust override is added on top of the flight model's thrust; not deeply tested.
- 3rd-person camera shifts relative to the ship when a gyro is toggled (vanilla behaviour).
