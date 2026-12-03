using System.Reflection;
using Keen.VRage.Input;
using SE2Core;

namespace SE2Hosas.Game;

/// <summary>
/// Tells the plugin when a game screen (terminal, pause menu, dialogs, our own settings page...) is
/// blocking gameplay input, so the sticks and the plugin's own buttons stop too: they reach the game
/// directly, past the game's own blocking.
///
/// The game's input is a stack of contexts; a screen's "capture all" context starves everything below
/// it. GameInputProcessorComponent keeps the result in _possibleActions (actions that can act right
/// now), recomputed in ProcessContextChanges every input frame. A postfix there asks: can any of the
/// game's own movement / look actions act? If none can, a menu is in the way. If those actions can't be
/// found (renamed in an update), it never pauses and says so once: the old behaviour, not a dead ship.
/// </summary>
internal static class MenuBlocking
{
    public static FieldInfo? PossibleField;
    private static readonly string[] Probe = { "MoveForward", "MoveBack", "LookUp", "LookDown", "LookLeft", "LookRight" };
    private static readonly List<InputActionDefinition> _probe = new();
    private static object? _probeFor;
    private static bool _warned;

    public static void Postfix(GameInputProcessorComponent __instance)
    {
        if (PossibleField?.GetValue(__instance) is not HashSet<InputActionDefinition> possible) return;
        if (!ReferenceEquals(_probeFor, __instance) || _probe.Count == 0)
        {
            _probe.Clear();
            _probeFor = __instance;
            foreach (var (action, _) in __instance.Mapping.ControlsPerAction)
                if (Array.IndexOf(Probe, action.Name.String) >= 0) _probe.Add(action);
            if (_probe.Count == 0)
            {
                // At startup the mapping is still empty: only warn once there are actions to search.
                if (!_warned && __instance.Mapping.ActionCount > 0) { _warned = true; Log.Write("Menu pause: the game's movement actions weren't found; sticks won't pause in menus."); }
                Set(false);
                return;
            }
        }
        bool blocked = true;
        foreach (var a in _probe) if (possible.Contains(a)) { blocked = false; break; }
        Set(blocked);
    }

    private static void Set(bool blocked)
    {
        if (Controls.GameMenuOpen == blocked) return;
        Controls.GameMenuOpen = blocked;
        Log.Write(blocked ? "Game menu open: sticks and plugin buttons paused." : "Game menu closed: sticks and plugin buttons back.");
    }
}
