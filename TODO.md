# SE2Hosas to-do

Grouped by theme, not priority. The README's Roadmap is the public version of this list.

## Configuration
- [ ] In-game configuration GUI replacing the external tuning page (http://localhost:8742/):
      remap every axis/button (keyboard + mouse, pads, 2 HOSAS sets), all tuning values, live axis
      monitor, backup / export / import, "Save Settings" and "Save and Backup Settings" buttons.
- [ ] Build real "HOSAS A" / "HOSAS B" default sets on the HOSAS machine (Virpil sticks), from the
      device names on the tuning page.

## Controllers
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
- [ ] Velocity HUD: signed velocity components relative to (1) locked target, (2) entity under the
      reticle, (3) the planet whose gravity the grid is in, (4) world origin, in that priority.
- [ ] Own per-grid gyro / thruster power controls; switch to the game's own when SE2 adds them.

## Done
- [x] Migrate the project to the HOSAS machine (2026-12-03).

## Accepted as-is (revisit only if a reason comes up)
- K-menu thrust override is added on top of the flight model's thrust; not deeply tested.
- 3rd-person camera shifts relative to the ship when a gyro is toggled (vanilla behaviour).
