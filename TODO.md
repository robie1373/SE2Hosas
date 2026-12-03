# SE2Hosas to-do

Grouped by theme, not priority. The README's Roadmap is the public version of this list.

## Configuration
- [ ] In-game configuration GUI replacing the external tuning page (http://localhost:8742/):
      remap every axis/button (keyboard + mouse, pads, 2 HOSAS sets), all tuning values, live axis
      monitor, backup / export / import, "Save Settings" and "Save and Backup Settings" buttons.
- [ ] Ship the verified Virpil "HOSAS A" layout (live in bin\Deploy\bindings.json, matched by USB
      id) as a code default. HOSAS B still empty.
- [ ] **Profiles (next).** Replace the merged binding sets with profiles: one active at a time,
      picked by hand, defaulting to the last one used. Keyboard extras as a shared layer; devices
      merged within a profile. New bindings.json format (no legacy aliases).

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
- [ ] Velocity HUD: signed velocity components relative to (1) locked target, (2) entity under the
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
- [x] CenterView (R Button12) and the game's V camera toggle (R Button30).
- [x] Mouse look in first and third person (verified). First person: the cockpit writes the
      camera's RotationData from the look. Third person: the game's spring camera only re-aims while
      the ship moves, so ShipControl.ThirdPersonLook orbits it with the public
      ThirdPersonCameraComponent.ForceRotation(yaw, pitch).

## Accepted as-is (revisit only if a reason comes up)
- K-menu thrust override is added on top of the flight model's thrust; not deeply tested.
- 3rd-person camera shifts relative to the ship when a gyro is toggled (vanilla behaviour).
