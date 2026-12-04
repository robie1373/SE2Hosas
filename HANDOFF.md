# SE2Hosas handoff (updated 2026-12-03)

Read this first when picking the project up on a new machine or in a new Claude session.
What the plugin does: README.md. Backlog and open bugs: TODO.md.

**Working rule:** update README.md (and TODO.md) in the same step as every change to behaviour,
bindings or design. Decisions that live only in a conversation get lost at the next compaction.

## Where it stands
Builds clean against SE2 4.0.0.3169 (Steam). Loads with 7 features ON (seat, flight model, mouse
look, camera-mode button, Game:<action> buttons, menu pause, in-game settings page test).
Developed on a Virpil WarBRD-D HOSAS; the 8BitDo pad is secondary.

**Right now (2026-12-04):** settings page axis rows reworked (two axis-only slots + "+/-" button
pair, shaping only on axis slots, "No centre (lever)"), fire/tool and hidden game actions listed
under "Other". Built, reviewed (0 high/medium), launched for the user to test; not committed yet.
Next: in-game device-set manager (TODO).

**Earlier (2026-12-03, end of session):**
- All work committed (history list limited to files in play, in-game settings page test,
  Game:<action> bindings, menu pause).
- Menu pause verified: postfix on GameInputProcessorComponent.ProcessContextChanges; blocked =
  none of MoveForward/MoveBack/LookUp/LookDown/LookLeft/LookRight is in _possibleActions. (First
  attempt, wrapping ScreenManager._setLowerInputBlocking, paused permanently: stays true in world.)
- Verified this session: device sets (switch, per-set tuning, rename persists, last set
  remembered), history list refresh, in-game page (opens, blocks flight/mouse, cursor, search,
  Escape), Game:TerminalScreen on L Button7 (the user's Virpil set now has this binding), menu
  pause (G terminal and pause menu stop sticks and plugin buttons; Button7 still closes the terminal).
- Velocity HUD first cut built (Game\VelocityHud.cs, uncommitted), testing. Trap hit: touching
  Dispatcher.UIThread before the game's main window exists = black screen (no error logged);
  the HUD now starts from the 1 Hz tick once MainWindow is non-null. Table version passed CA on/off
  and menu hide; replaced (user's ask) by a 3D axis gizmo (VelocityGizmo, custom Render), verified
  2026-12-04, low-speed zoom verified. Altitude hold sank; integral-term workaround verified, root
  cause open (TODO Bugs). "Terminal won't open" was the player stuck in spectator mode, not us:
  the game log's "Interactor Comp: ...Spectator_ClientComposite" is the tell.
- Committed and pushed: HUD (e7c22ee), editable settings page first cut (96fea2e, verified).
  Now: axis-row editing (invert / lever / deadzone / expo + live bar, SlotTuner), uncommitted, testing. Then the real editable
  settings page (listen for input, save versioned, axis rows, pause-menu button).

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
- Respect the game's own key binds: plugin keys only for plugin-only actions (Numpad5, Numpad8,
  Numpad9, Shift+Z). Numpad8 (OpenControllerSettings) is a built-in fallback added in memory only
  when no binding names that action; nothing is written to the files.
- The real config UI is meant to be in game. Decided 2026-12-03: the web page stays a thin
  dev/debug tool. Spike (docs/in-game-ui-spike.md) and first test PASSED. Plan: our own ScreenView
  page opened from the pause menu, controllers only (keyboard/mouse stay on the game's page; we
  never write the game's keybinding file), two controller slots per action, axis rows for flight,
  "SE2Hosas" category for plugin actions. Details in TODO "In-game controller settings page".
- Any game control on a button: `"Action": "Game:<action id>"` (ids on the settings page), via the
  game's public simulated input (GameInputProcessorComponent.Hold/Release), held while held.
  Works wherever the real key would (on foot too). Only actions with a key in the game's Controls.
- Menus pause the plugin: while a game screen blocks gameplay input, sticks are zeroed and plugin
  buttons ignored; Game: buttons are not paused (the game filters them itself).
- User's priorities after device sets: velocity vectors HUD for CA-off, then an interactive binding UI
  (tree + search, "listen for the button"); swap those two by whichever is easier.

Verified in game (Virpils, "Red Ship" in "HOSAS Dev World"): HOSAS A axes and buttons, CA on/off
(CA-off rotation Newtonian), analog thrust/speed proportional, unplug/replug hand-over, vanilla in
target and angular gyro modes when passive, mouse look in first and third person (third person
orbits the camera), CenterView on R Button12 in both views, V toggle on R Button30, device sets,
in-game settings page, Game:TerminalScreen on L Button7.

Useful game API facts found this session (also in docs/in-game-ui-spike.md):
- Open a full-screen page the game's way: capture SharedUIComponent (postfix ConfigureSession),
  then on the Avalonia UI thread `CreateScreen<TView>(vm, showCursor: true)`. TView : ScreenView
  with a code-built Content; the VM : ScreenViewModel sets KeepsOtherScreensVisible=false and calls
  InitializeInputContext() (Escape closes). Read game data on the engine thread, post rows to UI.
- Game controls list: GameInputProcessorComponent.Mapping.ControlsPerAction, grouped by
  action.Category per ActionCategoryConfiguration (OrderedControlCategories, HiddenActionCategory);
  text via LocKey.EvaluateText(); key text via InputControl.GuiString/DebugString.
- Processor: `Singleton<VRageCore>.Instance.Engine.TryGet<GameInputProcessorComponent>()`.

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
