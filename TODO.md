# SE2Hosas to-do

## Next
- [ ] Velocity HUD: signed velocity components relative to (1) locked target, (2) entity under the
      reticle, (3) the planet whose gravity the grid is in, (4) world origin, in that priority.
- [ ] Bindings screen: remap every axis/button, keyboard + mouse plus 2 HOSAS sets, backup /
      export / import, "Save Settings" and "Save and Backup Settings" buttons, live axis monitor.

## Later
- [ ] Atmospheric flight model: drag, lift, control surfaces, scaled by air density (zero-g vacuum,
      low-g thin, 1g+ thick). Decide what produces lift (hull shape vs designated blocks).
- [ ] Ground vehicles: joystick-style driving and tank-style twin stick / twin pedal (each side
      drives one side's wheels/tracks).
- [ ] Steering wheel + pedals (DirectInput wheels such as Logitech/Thrustmaster/Fanatec):
  - Rovers: wheel = steering, throttle / brake pedals, clutch pedal free to bind (e.g. handbrake).
  - Ships: a wheel-and-pedals "freighter helm": wheel = yaw (or roll, user's choice), throttle
    pedal = forward thrust, brake pedal = reverse thrust / braking, clutch = vertical or a modifier.
    Fun for big heavy haulers.
  - Pedal axes usually read 0..1 or are inverted: needs `Range: "Unit"` + invert, maybe a
    combined-pedals option. Force feedback is out of scope unless it turns out cheap.
- [ ] Own per-grid gyro / thruster power controls; switch to the game's own when SE2 adds them.
- [ ] Migrate the project to the HOSAS machine and build real HOSAS default sets.

## Accepted as-is (revisit only if a reason comes up)
- K-menu thrust override is added on top of the flight model's thrust; not deeply tested.
- 3rd-person camera shifts relative to the ship when a gyro is toggled (vanilla behaviour).
