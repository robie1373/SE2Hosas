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
}

/// <summary>
/// Glue between devices, bindings, tuning and the physics hook. Runs on the input thread: evaluates
/// the bindings after every poll, detects button presses, and hot-reloads bindings.json /
/// tuning.json when they change on disk.
/// </summary>
public static class Controls
{
    public static volatile ControlState State = ControlState.Zero;
    public static volatile Telemetry Ship = new();
    public static volatile Tuning Tuning = new();
    public static volatile BindingsFile Bindings = BindingsFile.Defaults();

    public static string Folder => Path.GetDirectoryName(typeof(Controls).Assembly.Location) ?? AppContext.BaseDirectory;
    public static string BindingsPath => Path.Combine(Folder, "bindings.json");
    public static string TuningPath => Path.Combine(Folder, "tuning.json");

    private static float _throttle;
    private static long _lastTicks;
    private static readonly Dictionary<string, bool> _held = new();
    private static DateTime _bindingsStamp, _tuningStamp;
    private static int _reloadCounter;
    private static readonly List<string> _log = new();

    public static IReadOnlyList<string> TakeLog() { lock (_log) { var l = _log.ToList(); _log.Clear(); return l; } }
    private static void Note(string s) { lock (_log) _log.Add(s); }

    public static void Start()
    {
        LoadTuning();
        LoadBindings();
        State = new ControlState();
        InputDevices.Polled += OnPolled;
        InputDevices.Start();
    }

    public static void SetTuning(Tuning t, bool save)
    {
        Tuning = t;
        if (save) { t.Save(TuningPath); _tuningStamp = Stamp(TuningPath); }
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

    private static void LoadTuning()
    {
        if (!File.Exists(TuningPath)) Tuning.Save(TuningPath);
        Tuning = Tuning.Load(TuningPath);
        _tuningStamp = Stamp(TuningPath);
    }

    private static void LoadBindings()
    {
        var b = BindingsFile.Load(BindingsPath, out string? err);
        if (err != null) Note($"bindings.json unreadable, using defaults: {err}");
        Bindings = b;
        InputDevices.WatchedKeys = b.KeyboardKeys();
        _bindingsStamp = Stamp(BindingsPath);
        Note($"Bindings loaded: {string.Join(", ", b.Sets.Select(s => $"{s.Name} ({s.Bindings.Count}{(s.Enabled ? "" : ", off")})"))}");
    }

    private static DateTime Stamp(string p) { try { return File.GetLastWriteTimeUtc(p); } catch { return default; } }

    private static void OnPolled(InputSnapshot snap)
    {
        if (++_reloadCounter >= 250) // ~1 s
        {
            _reloadCounter = 0;
            if (Stamp(BindingsPath) != _bindingsStamp) LoadBindings();
            if (Stamp(TuningPath) != _tuningStamp) { Tuning = Tuning.Load(TuningPath); _tuningStamp = Stamp(TuningPath); Note("tuning.json reloaded"); }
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
        bool active = Active;
        if (Pressed(bindings, snap, ButtonAction.ToggleCA) && active) ToggleComputerAssist();
        if (Pressed(bindings, snap, ButtonAction.ToggleRotationAssist) && active) ToggleRotationAssist();
        if (Pressed(bindings, snap, ButtonAction.ThrottleZero) && active) _throttle = 0;
        if (Pressed(bindings, snap, ButtonAction.CenterView) && active) CenterViewRequested = true;
        if (Pressed(bindings, snap, ButtonAction.ToggleCameraMode) && active) ToggleCameraModeRequested?.Invoke();
        if (Pressed(bindings, snap, ButtonAction.TeleportToPlanet) && active) RequestTeleport();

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

    private static bool Pressed(BindingsFile b, InputSnapshot snap, string action)
    {
        bool held = b.IsHeld(snap, action);
        _held.TryGetValue(action, out bool was);
        _held[action] = held;
        return held && !was;
    }
}
