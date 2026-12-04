using System.Text.Json.Nodes;
using SE2Hosas.Config;
using SE2Hosas.Flight;
using SE2Hosas.Input;

namespace SE2Hosas;

/// <summary>Immutable control state for one moment: what the physics hook reads each tick.</summary>
public sealed class ControlState
{
    public static readonly ControlState Zero = new();
    public Commands Commands { get; init; }
    public float Throttle { get; init; }          // incremental throttle setpoint (0 when that mode is off)
}

/// <summary>Live ship numbers for the tuning page (written by the physics hook).</summary>
public sealed class Telemetry
{
    public bool Piloting { get; init; }
    public float Speed { get; init; }
    public float AngularSpeed { get; init; }
    public float Mass { get; init; }
    public float Gravity { get; init; }
    public float MaxTorque { get; init; }
    public string Thrust { get; init; } = "";
    public string Force { get; init; } = "";
    public float SpeedLimit { get; init; }
    public float AngularLimit { get; init; }
    public string Accel { get; init; } = "";
    public string TurnAccel { get; init; } = "";
    public string TurnRateMax { get; init; } = "";

    // Velocity HUD: velocity relative to world space (planets don't move), split along the cockpit's
    // axes (m/s; + = forward / right / up), and the climb rate along gravity (NaN outside gravity).
    public float VelForward { get; init; }
    public float VelRight { get; init; }
    public float VelUp { get; init; }
    public float Climb { get; init; } = float.NaN;
    // Gravity's "down" as a unit vector along the cockpit's axes (all 0 outside gravity).
    public float DownForward { get; init; }
    public float DownRight { get; init; }
    public float DownUp { get; init; }
}

/// <summary>
/// Glue between devices, bindings, tuning and the physics hook. Runs on the input thread: evaluates
/// the bindings after every poll, detects button presses, and hot-reloads the config files
/// (ConfigStore) when they change on disk.
/// </summary>
public static class Controls
{
    public static volatile ControlState State = ControlState.Zero;
    public static volatile Telemetry Ship = new();
    public static volatile Tuning Tuning = new();
    public static volatile BindingConfig Bindings = BindingConfig.Empty;

    private static float _throttle;
    private static long _lastTicks;
    private static readonly Dictionary<string, bool> _held = new();
    private static int _reloadCounter;
    private static readonly List<string> _log = new();

    public static IReadOnlyList<string> TakeLog() { lock (_log) { var l = _log.ToList(); _log.Clear(); return l; } }
    private static void Note(string s) { lock (_log) _log.Add(s); }

    public static void Start()
    {
        foreach (var n in ConfigStore.Init()) Note(n);
        Note($"Config folder: {ConfigStore.Root}");
        Reload("Config loaded");
        State = new ControlState();
        InputDevices.Polled += OnPolled;
        InputDevices.Start();
    }

    // ---- computer assist (CA) --------------------------------------------------------------
    // Translation assist IS the game's inertia dampeners (Z, shown on the vanilla HUD). Rotation
    // assist follows the dampeners whenever they change, and can be flipped on its own
    // (ToggleRotationAssist, default Shift+Z).

    /// <summary>
    /// Translation assist stage. Full = the game's dampeners are on. Turning them off steps to
    /// AltitudeHold when in gravity (and TwoStageDampeners is on), else to Off; the next Z press
    /// from AltitudeHold is swallowed and steps to Off; the one after turns the game's dampeners on.
    /// </summary>
    public static volatile TranslationAssist Translation = TranslationAssist.Full;
    public static bool Dampeners => Translation == TranslationAssist.Full;
    public static volatile bool RotationAssist = true;
    /// <summary>Raised (on the input/web thread) when the player asks to toggle CA; the game side presses the game's own dampener toggle.</summary>
    public static event Action? ToggleDampenersRequested;
    /// <summary>"Target-based" or "Angular": the cockpit's gyro mode, as last seen by the physics hook.</summary>
    public static volatile string GyroMode = "";

    public static void ToggleComputerAssist()
    {
        if (ToggleDampenersRequested == null) Note("CA toggle ignored: not seated.");
        ToggleDampenersRequested?.Invoke();
    }

    public static void ToggleRotationAssist() { RotationAssist = !RotationAssist; Note($"Rotation assist {(RotationAssist ? "ON" : "OFF")}"); }

    /// <summary>Called by the physics hook every tick with the game's dampener state.</summary>
    public static void ReportDampeners(bool on, bool inGravity)
    {
        var cur = Translation;
        if (on)
        {
            if (cur == TranslationAssist.Full) return;
            Translation = TranslationAssist.Full;
            RotationAssist = true;
            Note("Dampeners ON: computer assist ON (translation + rotation)");
        }
        else if (cur == TranslationAssist.Full)
        {
            bool hold = inGravity && Tuning.TwoStageDampeners;
            Translation = hold ? TranslationAssist.AltitudeHold : TranslationAssist.Off;
            RotationAssist = false;
            Note(hold ? "Dampeners stage 2: altitude hold (vertical speed held, forward/lateral Newtonian), rotation assist OFF"
                      : "Dampeners OFF: computer assist OFF (translation + rotation)");
        }
    }

    /// <summary>
    /// Called from the cockpit's Z handler. True = we were in altitude hold and stepped to fully off,
    /// so the game's own toggle must be skipped (its dampeners are already off).
    /// </summary>
    public static bool StepPastAltitudeHold()
    {
        if (Translation != TranslationAssist.AltitudeHold) return false;
        Translation = TranslationAssist.Off;
        Note("Dampeners stage 3: all translation assist OFF");
        return true;
    }

    public static string TranslationLabel => Translation switch
    {
        TranslationAssist.Full => "ON",
        TranslationAssist.AltitudeHold => "ALT HOLD",
        _ => "OFF",
    };

    /// <summary>Dev aid: raised when the player asks to be dropped above the nearest planet; the game side does it.</summary>
    public static event Action? TeleportRequested;
    public static void RequestTeleport()
    {
        if (TeleportRequested == null) { Note("Teleport ignored: not seated."); return; }
        TeleportRequested.Invoke();
    }

    /// <summary>Set by the CenterView action; the camera code consumes it and puts the mouse-look view back on the nose.</summary>
    public static volatile bool CenterViewRequested;

    /// <summary>Raised (input thread) by the ToggleCameraMode action; the game side presses the game's own 1st/3rd-person toggle.</summary>
    public static event Action? ToggleCameraModeRequested;

    /// <summary>A controller that an enabled binding uses is connected (updated every poll).</summary>
    public static volatile bool ControllerConnected;
    private static long _lastControllerSeenMs;   // input thread only
    private const long ControllerGoneMs = 1000;

    /// <summary>The plugin flies the ship: switched on, and (unless RequireController is off) a bound controller is connected. Otherwise vanilla flight.</summary>
    public static bool Active => Tuning.Enabled && (ControllerConnected || !Tuning.RequireController);

    /// <summary>The in-game controller settings page is open (set by Game\ControllerSettingsScreen).</summary>
    public static volatile bool SettingsPageOpen;

    /// <summary>A game screen is blocking gameplay input (set by Game\MenuBlocking, UI thread).</summary>
    public static volatile bool GameMenuOpen;

    // ---- config files (ConfigStore: %APPDATA%\SpaceEngineers2\Hosas, every write versioned) ---

    private static readonly object _configLock = new();
    private static JsonObject? _global;
    private static string _signature = "";
    /// <summary>Files that couldn't be read on the last load (shown on the tuning page).</summary>
    public static volatile string[] Problems = Array.Empty<string>();

    /// <summary>Re-read every file and rebuild bindings + tuning (any thread).</summary>
    private static void Reload(string why)
    {
        lock (_configLock)
        {
            var l = ConfigStore.Load(Bindings, _global);
            var oldProblems = Problems;
            Bindings = l.Bindings;
            _global = l.Global;
            Tuning = Tuning.Compose(l.Global, l.Bindings.Active?.Tuning);
            InputDevices.WatchedKeys = l.Bindings.KeyboardKeys();
            Problems = l.Problems.ToArray();
            _signature = ConfigStore.Signature();
            foreach (var p in l.Problems.Except(oldProblems)) Note(p);
            Note($"{why}: device set '{l.Bindings.Active?.Name ?? "(none)"}' ({l.Bindings.Active?.Bindings.Count ?? 0} bindings) + {l.Bindings.Top.Keyboard.Count} keyboard; " +
                 $"available: {string.Join(", ", l.Bindings.Available.Select(i => i.Error == null ? i.Name : i.Id + " (unreadable)"))}");
        }
    }

    private static void Report(string? error, string what)
    {
        if (error != null) Note($"Couldn't save {what}: {error}. The change lasts until the game closes.");
    }

    /// <summary>
    /// Call under _configLock before writing. Picks up hand edits made since the last reload (so a
    /// write never starts from a stale copy), then refuses if any of the files doesn't read right now:
    /// writing would replace the player's file with the last good version. Returns the problem, or null.
    /// </summary>
    private static string? WriteBlocked(params string[] files)
    {
        if (ConfigStore.Signature() != _signature) Reload("Config files changed");
        var bad = Problems.FirstOrDefault(p => files.Any(f => p.StartsWith(f + ":", StringComparison.OrdinalIgnoreCase)));
        if (bad != null) Note($"Not saved: {bad} Fix or restore the file first.");
        return bad;
    }

    /// <summary>Applies tuning now; with save, writes the global values to settings.json and the per-device-set values to the active device set's file.</summary>
    public static void SetTuning(Tuning t, bool save)
    {
        Tuning = t;
        if (!save) return;
        lock (_configLock)
        {
            var blocked = WriteBlocked("settings.json", $"devicesets/{Bindings.ActiveId}.json");
            Tuning = t;   // a reload in WriteBlocked recomposed it from the files; keep the live edit
            if (blocked != null) return;
            Report(ConfigStore.WriteSettings(t.Values(perDeviceSet: false), "tuning saved"), "settings.json");
            var b = Bindings;
            if (b.Active != null)
            {
                var s = b.Active.Clone();
                s.Tuning = t.Values(perDeviceSet: true);
                Report(ConfigStore.WriteDeviceSet(b.ActiveId, s, "tuning saved"), $"devicesets/{b.ActiveId}.json");
            }
            Reload("Tuning saved");
        }
    }

    /// <summary>Make a device set active (remembered in bindings.json as the last used). Unsaved tuning edits are dropped.</summary>
    public static void SetActiveDeviceSet(string id)
    {
        lock (_configLock)
        {
            if (WriteBlocked("bindings.json") != null) return;
            var b = Bindings;
            var info = b.Available.FirstOrDefault(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (info == null) { Note($"No device set '{id}'."); return; }
            if (info.Error != null) { Note($"Device set '{id}' can't be read ({info.Error}); fix or restore the file first."); return; }
            var top = TopBindings.Parse(b.Top.ToJson());
            top.ActiveDeviceSet = info.Id;
            Report(ConfigStore.WriteTop(top, "switched to " + info.Id), "bindings.json");
            Reload($"Device set: {info.Name}");
        }
    }

    public static void NextDeviceSet()
    {
        var b = Bindings;
        var ok = b.Available.Where(i => i.Error == null).ToList();
        if (ok.Count < 2) return;
        int i = ok.FindIndex(x => x.Id.Equals(b.ActiveId, StringComparison.OrdinalIgnoreCase));
        SetActiveDeviceSet(ok[(i + 1) % ok.Count].Id);
    }

    /// <summary>Give a device (by USB id) a friendly name in the active device set; empty clears it.</summary>
    public static void SetDeviceName(string usbId, string name)
    {
        if (!usbId.StartsWith("VID_", StringComparison.OrdinalIgnoreCase)) return;
        name = name.Trim();
        lock (_configLock)
        {
            if (WriteBlocked($"devicesets/{Bindings.ActiveId}.json") != null) return;
            var b = Bindings;
            if (b.Active == null) { Note("No device set active to keep the name in."); return; }
            var s = b.Active.Clone();
            foreach (var k in s.Devices.Keys.Where(k => k.Equals(usbId, StringComparison.OrdinalIgnoreCase)).ToList()) s.Devices.Remove(k);
            if (name.Length > 0) s.Devices[usbId.ToUpperInvariant()] = name;
            Report(ConfigStore.WriteDeviceSet(b.ActiveId, s, name.Length > 0 ? "renamed device" : "cleared device name"), $"devicesets/{b.ActiveId}.json");
            Reload(name.Length > 0 ? $"Device {usbId} is now '{name}'" : $"Device {usbId}: name cleared");
        }
    }

    /// <summary>Put an old version of a file back (itself versioned). rel = "bindings.json", "devicesets/x.json"...</summary>
    public static string? RestoreVersion(string rel, string entry)
    {
        lock (_configLock)
        {
            string? path = ConfigStore.ResolveHistoryFile(Bindings, rel);
            if (path == null) return "unknown file";
            if (VersionedFile.Restore(path, entry) is string err) return err;
            Reload($"Restored {rel} to {entry}");
            return null;
        }
    }

    // ---- editing bindings from the in-game settings page --------------------------------------

    private static BindingCapture? _capture;          // guarded by _captureLock
    private static readonly object _captureLock = new();

    /// <summary>
    /// Listen for the next press (button, or axis move when axis is true) on a controller of the
    /// active device set; done runs once on the input thread with the result. A new listen cancels
    /// the old one.
    /// </summary>
    public static void StartCapture(bool axis, Action<CaptureResult> done)
    {
        var snap = InputDevices.Current;
        var b = Bindings;
        CancelCapture();
        if (b.Active == null) { done(new CaptureResult(null, "No device set is active.")); return; }
        // Devices of the active set only (one set at a time): named in its Devices, used by one of
        // its bindings, or any Xbox pad when the set uses XInput. An empty set takes any controller.
        bool usesXInput = b.Active.Bindings.Any(x => x.Device.Equals("XInput", StringComparison.OrdinalIgnoreCase));
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in snap.Devices)
        {
            if (d.Kind == "Keyboard") continue;
            bool inSet = b.Active.Bindings.Count == 0
                || (usesXInput && d.Kind == "XInput")
                || (d.UsbId.Length > 0 && b.Active.Devices.Keys.Any(k => k.Equals(d.UsbId, StringComparison.OrdinalIgnoreCase)))
                || b.Active.Bindings.Any(x => !x.Device.Equals("Keyboard", StringComparison.OrdinalIgnoreCase) && ReferenceEquals(b.FindDevice(snap, x), d));
            if (inSet) allowed.Add(d.Id);
        }
        if (allowed.Count == 0) { done(new CaptureResult(null, "No controller of this device set is connected.")); return; }
        lock (_captureLock) _capture = new BindingCapture(axis, allowed, done);
    }

    public static void CancelCapture()
    {
        BindingCapture? c;
        lock (_captureLock) { c = _capture; _capture = null; }
        c?.Cancel("Cancelled.");
    }

    /// <summary>
    /// Set (binding != null) or clear one settings-page slot in the active device set: slot = index
    /// among the action's bindings of that kind, in file order (SlotKind). An axis slot keeps a
    /// plain axis binding's deadzone / expo; a button slot of an axis action is full +1 or -1 while
    /// held. Saved through the versioned path. Returns an error, or null when saved.
    /// </summary>
    public static string? SetSlot(string action, SlotKind kind, int slot, Binding? binding)
    {
        lock (_configLock)
        {
            var b = Bindings;
            if (b.Active == null) return "No device set is active.";
            string file = $"devicesets/{b.ActiveId}.json";
            if (WriteBlocked(file) is string bad) return bad;
            b = Bindings;
            if (b.Active == null) return "No device set is active.";
            var s = b.Active.Clone();
            var all = s.Bindings.Where(x => x.Action.Equals(action, StringComparison.OrdinalIgnoreCase)).ToList();
            var mine = all.Where(x => SlotKinds.Matches(x, kind)).ToList();
            string slotName = kind switch { SlotKind.ButtonPlus => "button +", SlotKind.ButtonMinus => "button -", _ => $"slot {slot + 1}" };
            bool buttonSlot = kind is SlotKind.ButtonPlus or SlotKind.ButtonMinus;
            void AsButton(Binding x)
            {
                x.Scale = kind == SlotKind.ButtonMinus ? -1f : 1f;
                x.Invert = false; x.Deadzone = 0f; x.Expo = 0f; x.Range = "Full";
            }
            string what;
            if (binding == null)
            {
                if (slot >= mine.Count) return null;   // already empty
                s.Bindings.Remove(mine[slot]);
                what = $"cleared {action} {slotName}";
            }
            else if (slot < mine.Count)
            {
                var old = mine[slot];
                if (buttonSlot) AsButton(old);
                else
                {
                    // Keep deadzone / expo only from a plain axis binding (a button-style one: Scale -1,
                    // Unit range or no deadzone, would make the new input fly wrong); else defaults.
                    bool plainAxis = old.Scale > 0 && old.Range.Equals("Full", StringComparison.OrdinalIgnoreCase) && old.Deadzone > 0;
                    if (!plainAxis) { var d = new Binding(); old.Scale = d.Scale; old.Range = d.Range; old.Deadzone = d.Deadzone; old.Expo = d.Expo; }
                    old.Invert = binding.Invert;
                }
                old.Device = binding.Device; old.DeviceIndex = binding.DeviceIndex; old.DeviceGuid = null;
                old.Input = binding.Input;
                what = $"{action} {slotName} = {binding.Device} {binding.Input}";
            }
            else
            {
                binding.Action = action;
                if (buttonSlot) AsButton(binding);
                else if (kind == SlotKind.Any && SlotKinds.IsButton(binding)) binding.Deadzone = 0f;
                // A slot past the end becomes the next binding of that kind, after the action's others.
                int at = all.Count > 0 ? s.Bindings.IndexOf(all[^1]) + 1 : s.Bindings.Count;
                s.Bindings.Insert(at, binding);
                what = $"{action} {(buttonSlot ? slotName : $"slot {mine.Count + 1}")} = {binding.Device} {binding.Input}";
            }
            if (ConfigStore.WriteDeviceSet(b.ActiveId, s, what) is string err) return err;
            Reload($"Binding saved ({what})");
            return null;
        }
    }

    /// <summary>
    /// Change how one controller slot of an axis action shapes its input (invert, deadzone, expo,
    /// lever range). Same slot meaning as SetSlot; versioned save; returns an error or null.
    /// </summary>
    public static string? SetSlotTuning(string action, int slot, Binding expected, bool invert, float deadzone, float expo, bool lever)
    {
        lock (_configLock)
        {
            var b = Bindings;
            if (b.Active == null) return "No device set is active.";
            if (WriteBlocked($"devicesets/{b.ActiveId}.json") is string bad) return bad;
            b = Bindings;
            if (b.Active == null) return "No device set is active.";
            var s = b.Active.Clone();
            var mine = s.Bindings.Where(x => x.Action.Equals(action, StringComparison.OrdinalIgnoreCase) && SlotKinds.Matches(x, SlotKind.Axis)).ToList();
            if (slot >= mine.Count) return "That slot is empty.";
            var x = mine[slot];
            // The slot was rebound or shifted since the edit started: don't tune a different input.
            if (!x.Device.Equals(expected.Device, StringComparison.OrdinalIgnoreCase) || x.DeviceIndex != expected.DeviceIndex
                || !x.Input.Equals(expected.Input, StringComparison.OrdinalIgnoreCase))
                return "the slot changed before the tuning was saved; adjust it again.";
            x.Invert = invert;
            x.Deadzone = MathF.Round(Math.Clamp(deadzone, 0f, 0.9f), 3);
            x.Expo = MathF.Round(Math.Clamp(expo, 0f, 1f), 3);
            x.Range = lever ? "Unit" : "Full";
            string what = $"tuned {action} slot {slot + 1}: deadzone {x.Deadzone:0.00}, expo {x.Expo:0.00}{(invert ? ", inverted" : "")}{(lever ? ", lever" : "")}";
            if (ConfigStore.WriteDeviceSet(b.ActiveId, s, what) is string err) return err;
            Reload($"Binding saved ({what})");
            return null;
        }
    }

    private static void OnPolled(InputSnapshot snap)
    {
        BindingCapture? capture;
        lock (_captureLock) capture = _capture;
        if (capture != null)
        {
            capture.Poll(snap);
            if (capture.Finished) lock (_captureLock) { if (ReferenceEquals(_capture, capture)) _capture = null; }
        }
        if (++_reloadCounter >= 250) // ~1 s
        {
            _reloadCounter = 0;
            if (ConfigStore.Signature() != _signature) Reload("Config files changed");
        }

        var bindings = Bindings;
        var tuning = Tuning;
        var cmd = bindings.Evaluate(snap);

        // Connected at once; disconnected only after a full second without the controller, so one
        // failed USB read doesn't hand the ship to vanilla mid-flight.
        long nowMs = Environment.TickCount64;
        if (bindings.AnyControllerConnected(snap)) _lastControllerSeenMs = nowMs;
        bool connected = _lastControllerSeenMs != 0 && nowMs - _lastControllerSeenMs < ControllerGoneMs;
        if (connected != ControllerConnected)
        {
            ControllerConnected = connected;
            Note(connected ? "Controller connected: the plugin flies, the mouse looks around." : "No bound controller connected: vanilla flight (RequireController).");
        }

        // Edges are tracked every poll, but actions only fire while the plugin flies: with no
        // controller the plugin is completely passive (vanilla keyboard and mouse).
        // While a game menu (or our settings page) blocks gameplay input the game ignores its own
        // controls; ours must too: sticks don't fly and the plugin's buttons don't fire.
        bool pageOpen = SettingsPageOpen;
        bool paused = pageOpen || GameMenuOpen;
        if (paused) cmd = default;
        bool active = Active && !paused;
        if (Pressed(bindings, snap, ButtonAction.ToggleCA) && active) ToggleComputerAssist();
        if (Pressed(bindings, snap, ButtonAction.ToggleRotationAssist) && active) ToggleRotationAssist();
        if (Pressed(bindings, snap, ButtonAction.ThrottleZero) && active) _throttle = 0;
        if (Pressed(bindings, snap, ButtonAction.CenterView) && active) CenterViewRequested = true;
        if (Pressed(bindings, snap, ButtonAction.ToggleCameraMode) && active) ToggleCameraModeRequested?.Invoke();
        if (Pressed(bindings, snap, ButtonAction.TeleportToPlanet) && active) RequestTeleport();
        if (Pressed(bindings, snap, ButtonAction.NextDeviceSet) && active) NextDeviceSet();
        // Settings are reachable even while passive (no controller): it's where you'd fix that.
        if (Pressed(bindings, snap, ButtonAction.OpenControllerSettings) && !paused) OpenControllerSettingsRequested?.Invoke();
        // Game:<action> buttons go through the game's own input system, which already respects its
        // menus (and lets a menu's own key close it), so only our page pauses them.
        UpdateGameActions(bindings, snap, Active && !pageOpen);

        long now = Environment.TickCount64;
        float dt = _lastTicks == 0 ? 0 : Math.Min(0.1f, (now - _lastTicks) / 1000f);
        _lastTicks = now;

        float throttle = 0;
        if (tuning.IncrementalThrottle)
        {
            _throttle = Math.Clamp(_throttle + cmd.Forward * tuning.IncrementalThrottleRate * dt, -1f, 1f);
            throttle = _throttle;
            cmd = new Commands(0, cmd.Right, cmd.Up, cmd.Pitch, cmd.Yaw, cmd.Roll);
        }
        else _throttle = 0;

        State = new ControlState { Commands = cmd, Throttle = throttle };
    }

    /// <summary>Raised on the input thread when the settings-page button is pressed.</summary>
    public static event Action? OpenControllerSettingsRequested;
    /// <summary>Raised on the input thread: a bound game action (internal name) goes down (true) or up (false).</summary>
    public static event Action<string, bool>? GameActionChanged;
    private static readonly HashSet<string> _gameDown = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>"Game:..." bindings: held while the button is held, only while the plugin flies. Anything
    /// we hold is released when its button lets go, its binding goes away or the plugin goes passive.</summary>
    private static void UpdateGameActions(BindingConfig b, InputSnapshot snap, bool active)
    {
        foreach (var a in b.GameActions)
        {
            string name = GameAction.Name(a);
            bool want = active && b.IsHeld(snap, a);
            if (want && _gameDown.Add(name)) GameActionChanged?.Invoke(name, true);
            else if (!want && _gameDown.Remove(name)) GameActionChanged?.Invoke(name, false);
        }
        if (_gameDown.Count > 0)
            foreach (var name in _gameDown.Where(n => !b.GameActions.Any(a => GameAction.Name(a).Equals(n, StringComparison.OrdinalIgnoreCase))).ToList())
            {
                _gameDown.Remove(name);
                GameActionChanged?.Invoke(name, false);
            }
    }

    private static bool Pressed(BindingConfig b, InputSnapshot snap, string action)
    {
        bool held = b.IsHeld(snap, action);
        _held.TryGetValue(action, out bool was);
        _held[action] = held;
        return held && !was;
    }
}
