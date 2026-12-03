# In-game UI spike (2026-12-03, SE2 4.0.0.3169)

Question: is building the config / binding UI inside the game a bad idea? Answered by reading
the decompiled game code (not yet tried in game). Cache:
`%LOCALAPPDATA%\prototype-engineers\api-cache\4.0.0.3169\decompiled\`.

## Result (2026-12-03): proof test PASSED in game

Our own page (Game\ControllerSettingsScreen.cs, Numpad 8) opened via
`SharedUIComponent.CreateScreen<T>(vm, showCursor: true)`; the game blocked flight and mouse look,
showed the cursor, the TextBox search worked, Escape closed it. The game's controls list rendered
with categories, names, keys and ids. `Game:TerminalScreen` on a stick button opened the terminal
through `GameInputProcessorComponent.Hold/Release`. Decision: our own page (opened from the pause
menu later), not columns on the game's Controls page. Unknowns 1-3 below are answered.

## Verdict before the test: yellow-green (go, after one small proof screen)

Nothing found that makes it a bad idea. The game has a real screen system that does the hard part
(blocking flight and mouse look while a menu is open) for any screen built its way. Three things
are unproven and are exactly what the proof screen tests.

## What the code says

**Our own full-screen menu (works the game's way)**
- `Keen.VRage.UI.Screens.ScreenManager` (public; reach it through `IScreenManager`):
  `ScreenView CreateAdvancedScreen(SubclassOf<ScreenView> type, object model, ScreenLayer layer = Normal)`
  (ScreenManager.cs:660), then `ScreenView.Open()` (ScreenView.cs:322) adds it.
  Close: `ScreenView.Terminate()` (:353) or `CloseNoDispose()` (:459), both public.
- Input blocking is automatic: while a screen with `AllowsInputBelowUI = false` (the default) is
  open, the manager activates a capture-all "inert" input context, so gameplay input (flight, mouse
  look) stops; it is restored when the screen closes (ScreenManager.cs:683-692, 783-863, 1200-1227).
  The game's Options screen uses exactly these flags (OptionsScreenViewModel.cs:67-69).
- Keyboard, text and pointer events are routed to `ScreenView`s (ScreenView.cs:249-254).
  `ScreenViewModel.ClosingAction` (init-only) closes on Escape via `OnCloseRequested`.
- A loose control on the OverlayLayer gets none of this: fine for the HUD (no input), wrong for
  the config UI.

**A tab in the game's own Options screen: no.** Tabs are fixed properties on
`OptionsScreenViewModel` and fixed XAML parts on `OptionsScreen`; there is no registry. Possible
only by heavy patching; not worth it. Our own screen instead (could be opened from a button we add
to the pause menu later).

**The game's own control list: yes.** `Keen.VRage.Input.EngineComponents.ControlCustomizationViewModel`
(VRage.Input.dll) is what the Controls tab is built from: `Actions`, `ActionsPerCategory`
(by `ActionCategoryDefinition`, with display names, in the game's order), each entry with
`Definition` (id `Name`, `DisplayName`), `PrimaryControl`, `SecondaryControl`, conflicts.
That is the tree, the names, the categories and "what key is it on now" for the binding UI.

**Pressing a game control from a controller button: likely, needs Harmony.**
`InputContext.Dispatch(action, control, activation)` is internal (InputContext.cs:190);
`GameInputProcessorComponent.DispatchActions` (:409) is the per-frame path. Unproven.

## Unproven (the proof screen tests these)
1. How a plugin gets the `IScreenManager` instance (DI / singleton / captured by a postfix).
2. Whether a code-built `ScreenView` subclass (no XAML) renders on SE2's custom Avalonia platform.
3. Whether the mouse cursor appears for our screen, and whether an Avalonia `TextBox` takes typing
   (the game's own screens seem not to use TextBox; `InputManager.TextBoxInputContext` exists).

## Proof screen (smallest thing that proves it, est. half a day)
A key opens a plugin screen that lists the game's controls by category with their current keys
(read from the game), has a search box that filters it, and closes on Escape. Pass = it opens,
the ship stops responding to sticks/mouse while it's open, the cursor shows, typing filters, Escape
closes and flight comes back. Fail on any of 1-3 with no workaround = rethink (web page stays).

## HUD (priority 2)
No blocker: OverlayLayer for 2D panels and world-space drawing via `DrawHUDMarkers` are known to
work (cookbook "HUD").
