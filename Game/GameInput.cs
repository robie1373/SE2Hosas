using System.Collections.Concurrent;
using Keen.VRage.Core;
using Keen.VRage.Core.Input;
using Keen.VRage.Input;
using Keen.VRage.Input.EngineComponents;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2Hosas.Game;

/// <summary>
/// "Game:&lt;name&gt;" bindings press the game's own input actions through its public simulated-input
/// API (GameInputProcessorComponent.Hold / Release; simulated input is on by default), so any
/// control the game lets you bind to a key can be on a controller button. The game only acts on an
/// action while some screen or seat listens for it, exactly as with the real key.
///
/// The input thread only records what each button wants (down/up); the engine thread reconciles that
/// with what we hold. Rules that keep us in step with the game's own bookkeeping (its Update asserts
/// when asked to release something it isn't holding):
///  - at most one change per action per reconcile, and a release never in the same 40 ms as its hold
///    (a down-up-down inside one engine frame would otherwise leave the game and us disagreeing);
///  - what we hold belongs to one processor instance: a new one (world reload) starts empty.
/// </summary>
internal static class GameInput
{
    private const long MinHoldMs = 40;
    private static readonly ConcurrentDictionary<string, bool> _want = new(StringComparer.OrdinalIgnoreCase);
    private static int _queued;
    private static Timer? _retry;

    // engine thread only
    private static readonly Dictionary<InputActionDefinition, long> _held = new();
    private static GameInputProcessorComponent? _heldOn;
    private static readonly Dictionary<string, InputActionDefinition> _byName = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _reported = new(StringComparer.OrdinalIgnoreCase);

    public static void Start()
    {
        _retry = new Timer(_ => Queue(), null, Timeout.Infinite, Timeout.Infinite);
        Controls.GameActionChanged += (name, down) => { _want[name] = down; Queue(); };
    }

    private static void Queue()
    {
        if (Interlocked.CompareExchange(ref _queued, 1, 0) != 0) return;
        Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
        {
            Interlocked.Exchange(ref _queued, 0);
            Hooks.GameActions.Run(Reconcile);
        });
    }

    public static GameInputProcessorComponent? Processor() => Singleton<VRageCore>.Instance.Engine.TryGet<GameInputProcessorComponent>();

    private static void Reconcile()
    {
        var p = Processor();
        if (p == null) { foreach (var (n, d) in _want) if (d) Report(n, "the game's input system isn't up yet"); return; }
        if (!ReferenceEquals(p, _heldOn)) { _held.Clear(); _heldOn = p; }   // new processor holds nothing

        var mapping = p.Mapping;   // re-indexed each time (rare): the player may have rebound keys
        _byName.Clear();
        foreach (var (action, _) in mapping.ControlsPerAction) _byName[action.Name.String] = action;
        // The game can't release what its mapping no longer has (it looks the action's key up): forget it.
        foreach (var gone in _held.Keys.Where(a => !mapping.ContainsAction(a)).ToList()) _held.Remove(gone);

        long now = Environment.TickCount64;
        bool retry = false;
        foreach (var (name, down) in _want)
        {
            if (!_byName.TryGetValue(name, out var a))
            {
                if (down) Report(name, "no such game action, or it has no key in the game's own Controls settings (the game only presses actions that have one)");
                continue;
            }
            if (a.ExpectedInputType != InputType.Digital && a.ExpectedInputType != InputType.Analog)
            {
                if (down) Report(name, "it's a pointer (mouse-movement) action, which a button can't drive");
                continue;
            }
            bool held = _held.TryGetValue(a, out long since);
            if (down && !held) { p.Hold(a); _held[a] = now; }
            else if (!down && held)
            {
                if (now - since < MinHoldMs) { retry = true; continue; }   // release on a later frame
                p.Release(a);
                _held.Remove(a);
            }
        }
        if (retry) _retry?.Change(MinHoldMs, Timeout.Infinite);
    }

    private static void Report(string name, string why)
    {
        if (_reported.Add(name + why)) Log.Write($"Game action '{name}' not pressed: {why}.");
    }
}
