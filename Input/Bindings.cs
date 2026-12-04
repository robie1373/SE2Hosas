using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace SE2Hosas.Input;

/// <summary>Analog actions the flight model reads. Positive = forward / right / up / nose up / nose right / right wing down.</summary>
public static class AxisAction
{
    public const string Forward = "Forward", Right = "Right", Up = "Up", Pitch = "Pitch", Yaw = "Yaw", Roll = "Roll";
    public static readonly string[] All = { Forward, Right, Up, Pitch, Yaw, Roll };
}

/// <summary>Button actions (fire once per press).</summary>
public static class ButtonAction
{
    /// <summary>ToggleCA (computer assist) presses the game's own dampener toggle (rotation assist follows it); ToggleRotationAssist flips rotational dampening alone.</summary>
    public const string ToggleCA = "ToggleCA", ToggleRotationAssist = "ToggleRotationAssist", ThrottleZero = "ThrottleZero", CenterView = "CenterView", ToggleCameraMode = "ToggleCameraMode", NextDeviceSet = "NextDeviceSet", TeleportToPlanet = "TeleportToPlanet",
        OpenControllerSettings = "OpenControllerSettings";
    public static readonly string[] All = { ToggleCA, ToggleRotationAssist, ThrottleZero, CenterView, ToggleCameraMode, NextDeviceSet, TeleportToPlanet, OpenControllerSettings };
    /// <summary>Key used for OpenControllerSettings when no binding in the files names that action (nothing is written to the files).</summary>
    public const string OpenControllerSettingsDefaultKey = "Numpad8";
}

/// <summary>
/// Which of an action's bindings a settings-page slot means. Button actions: Any (file order).
/// Axis actions: Axis = bindings on a real axis; ButtonPlus / ButtonMinus = buttons that push the
/// axis full positive / full negative while held (Scale +1 / -1).
/// </summary>
public enum SlotKind { Any, Axis, ButtonPlus, ButtonMinus }

public static class SlotKinds
{
    private static readonly string[] XInputButtons = { "A", "B", "X", "Y", "LB", "RB", "Back", "Start", "LS", "RS", "DUp", "DDown", "DLeft", "DRight" };

    /// <summary>True for a button, hat direction or key (XInput's X / Y are buttons, DirectInput's are axes).</summary>
    public static bool IsButton(Binding b)
    {
        if (b.Device.Equals("XInput", StringComparison.OrdinalIgnoreCase))
            return XInputButtons.Contains(b.Input, StringComparer.OrdinalIgnoreCase);
        if (b.Device.Equals("Keyboard", StringComparison.OrdinalIgnoreCase)) return true;
        return b.Input.StartsWith("Button", StringComparison.OrdinalIgnoreCase) || b.Input.StartsWith("Hat", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Output sign of a button binding while held.</summary>
    public static float Sign(Binding b) => b.Scale * (b.Invert ? -1f : 1f);

    public static bool Matches(Binding b, SlotKind kind) => kind switch
    {
        SlotKind.Axis => !IsButton(b),
        SlotKind.ButtonPlus => IsButton(b) && Sign(b) > 0,
        SlotKind.ButtonMinus => IsButton(b) && Sign(b) < 0,
        _ => true,
    };
}

/// <summary>Display names for the plugin's own actions (settings page); the id stays what the files use.</summary>
public static class ActionLabels
{
    public static string For(string action) => action switch
    {
        AxisAction.Forward => "Forward / Backward axis",
        AxisAction.Right => "Strafe Right / Left axis",
        AxisAction.Up => "Up / Down axis",
        AxisAction.Pitch => "Pitch axis (nose up / down)",
        AxisAction.Yaw => "Yaw axis (nose right / left)",
        AxisAction.Roll => "Roll axis (right wing down / up)",
        ButtonAction.ToggleCA => "Toggle Computer Assist (dampeners)",
        ButtonAction.ToggleRotationAssist => "Toggle rotation assist",
        ButtonAction.ThrottleZero => "Throttle to zero",
        ButtonAction.CenterView => "Center view on the nose",
        ButtonAction.ToggleCameraMode => "Toggle 1st / 3rd person",
        ButtonAction.NextDeviceSet => "Next device set",
        ButtonAction.TeleportToPlanet => "Dev: teleport above the nearest planet",
        ButtonAction.OpenControllerSettings => "Open controller settings",
        _ => action,
    };
}

/// <summary>
/// Any of the game's own input actions, pressed as if its key was: Action = "Game:" + the action's
/// internal name (shown on the in-game controller settings page), e.g. "Game:ToggleLights".
/// Held while the button is held.
/// </summary>
public static class GameAction
{
    public const string Prefix = "Game:";
    public static bool Is(string action) => action.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && action.Length > Prefix.Length;
    public static string Name(string action) => action.Substring(Prefix.Length);
}

public sealed class Binding
{
    /// <summary>An <see cref="AxisAction"/> or <see cref="ButtonAction"/> name.</summary>
    public string Action { get; set; } = "";
    /// <summary>A friendly name from the device set's Devices, a USB id "VID_3344&amp;PID_83EB" (exact; most robust), the device's Windows name (exact or substring, case-insensitive), "XInput" for any Xbox pad, or "Keyboard".</summary>
    public string Device { get; set; } = "";
    /// <summary>Which of several same-named devices (two identical sticks = 0 and 1). Ignored when DeviceGuid matches.</summary>
    public int DeviceIndex { get; set; }
    /// <summary>Optional exact DirectInput instance GUID; most precise, but changes if the device moves USB port or PC.</summary>
    public string? DeviceGuid { get; set; }
    /// <summary>Axis or button name on that device: X, RZ, Slider0, Button5, Hat1Up, LeftY, RT, A, Numpad0...</summary>
    public string Input { get; set; } = "";
    public bool Invert { get; set; }
    public float Deadzone { get; set; } = 0.05f;
    /// <summary>0 = linear, 1 = fully cubic. Softens the centre for fine control.</summary>
    public float Expo { get; set; }
    /// <summary>Output multiplier; for a button bound to an axis action this is the value it contributes (e.g. -1).</summary>
    public float Scale { get; set; } = 1f;
    /// <summary>"Full" (default) or "Unit": remap -1..1 to 0..1, for throttle levers and sliders.</summary>
    public string Range { get; set; } = "Full";

    public Binding Copy() => (Binding)MemberwiseClone();
}

/// <summary>Action values for one moment, merged from the active device set and the keyboard bindings.</summary>
public readonly struct Commands
{
    public readonly float Forward, Right, Up, Pitch, Yaw, Roll;
    public Commands(float f, float r, float u, float p, float y, float ro) { Forward = f; Right = r; Up = u; Pitch = p; Yaw = y; Roll = ro; }
    public bool IsZero => Forward == 0 && Right == 0 && Up == 0 && Pitch == 0 && Yaw == 0 && Roll == 0;
}

internal static class JsonFiles
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
        PropertyNameCaseInsensitive = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Normalise(List<Binding>? list)
    {
        if (list == null) return;
        list.RemoveAll(b => b == null);
        foreach (var b in list) { b.Action ??= ""; b.Device ??= ""; b.Input ??= ""; b.Range ??= "Full"; }
    }
}

/// <summary>
/// One file in devicesets\: a complete controller setup (a pad; a HOSAS pair; two sticks and
/// pedals...). Exactly one is active. Self-contained so it can be shared: its devices' friendly
/// names, its bindings, and its own tuning (the per-device-set values: authority, feel, signs).
/// </summary>
public sealed class DeviceSet
{
    public string Name { get; set; } = "";
    /// <summary>USB id ("VID_3344&amp;PID_83EB") to a friendly name, shown everywhere and usable as a binding's Device.</summary>
    public Dictionary<string, string> Devices { get; set; } = new();
    public List<Binding> Bindings { get; set; } = new();
    /// <summary>This set's values for the per-device-set tuning fields; missing = default.</summary>
    public JsonObject? Tuning { get; set; }

    public static DeviceSet Parse(string json)
    {
        var s = JsonSerializer.Deserialize<DeviceSet>(json, JsonFiles.Options) ?? throw new JsonException("empty file");
        s.Name ??= "";
        s.Devices ??= new();
        foreach (var k in s.Devices.Where(kv => kv.Key == null || string.IsNullOrWhiteSpace(kv.Value)).Select(kv => kv.Key).ToList()) s.Devices.Remove(k);
        s.Bindings ??= new();
        JsonFiles.Normalise(s.Bindings);
        return s;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonFiles.Options);
    public DeviceSet Clone() => Parse(ToJson());
}

/// <summary>
/// bindings.json, the top level: which device set is active (the last one picked; the file stem in
/// devicesets\) and the keyboard keys for plugin-only actions, which work with every device set.
/// Switching device sets writes only this file, so device-set files change only when their
/// bindings or tuning do.
/// </summary>
public sealed class TopBindings
{
    public const int CurrentVersion = 3;
    public int Version { get; set; } = CurrentVersion;
    public string ActiveDeviceSet { get; set; } = "";
    public List<Binding> Keyboard { get; set; } = new();

    public static TopBindings Parse(string json)
    {
        var t = JsonSerializer.Deserialize<TopBindings>(json, JsonFiles.Options) ?? throw new JsonException("empty file");
        if (t.Version != CurrentVersion) throw new JsonException($"format version {t.Version}; this build reads version {CurrentVersion} (see the README)");
        t.ActiveDeviceSet ??= "";
        t.Keyboard ??= new();
        JsonFiles.Normalise(t.Keyboard);
        return t;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonFiles.Options);

    public static TopBindings Defaults() => new()
    {
        ActiveDeviceSet = "xbox-pad",
        Keyboard =
        {
            new Binding { Action = ButtonAction.CenterView, Device = "Keyboard", Input = "Numpad5", Deadzone = 0f },
            new Binding { Action = ButtonAction.TeleportToPlanet, Device = "Keyboard", Input = "Numpad9", Deadzone = 0f },
            new Binding { Action = ButtonAction.ToggleRotationAssist, Device = "Keyboard", Input = "Shift+Z", Deadzone = 0f },
        },
    };
}

/// <summary>The built-in device sets, written to devicesets\ only on the very first run.</summary>
public static class BuiltInDeviceSets
{
    public static IEnumerable<(string Id, DeviceSet Set)> All()
    {
        Binding X(string action, string input, bool invert = false, float scale = 1f, float dz = 0.08f, float expo = 0.25f) =>
            new() { Action = action, Device = "XInput", Input = input, Invert = invert, Scale = scale, Deadzone = dz, Expo = expo };
        Binding P(string action, string input, bool invert = false) =>
            new() { Action = action, Device = "Pro Controller", Input = input, Invert = invert, Deadzone = 0.08f, Expo = 0.25f };
        Binding PB(string action, string input, float scale = 1f) =>
            new() { Action = action, Device = "Pro Controller", Input = input, Scale = scale, Deadzone = 0f, Expo = 0f };
        const string L = "VID_3344&PID_83EB", R = "VID_3344&PID_03EB";   // Virpil WarBRD-D left / right
        Binding V(string action, string dev, string input, float dz = 0.03f, float expo = 0f) =>
            new() { Action = action, Device = dev, Input = input, Deadzone = dz, Expo = expo };
        Binding VB(string action, string dev, string input) => new() { Action = action, Device = dev, Input = input, Deadzone = 0f };

        yield return ("xbox-pad", new DeviceSet
        {
            Name = "Xbox pad",
            Bindings =
            {
                X(AxisAction.Forward, "LeftY"),
                X(AxisAction.Yaw, "LeftX"),
                X(AxisAction.Pitch, "RightY", invert: true),   // pull back = nose up
                X(AxisAction.Roll, "RightX"),
                X(AxisAction.Up, "RT", dz: 0.02f, expo: 0f),
                X(AxisAction.Up, "LT", scale: -1f, dz: 0.02f, expo: 0f),
                X(AxisAction.Right, "RB", expo: 0f),
                X(AxisAction.Right, "LB", scale: -1f, expo: 0f),
                X(ButtonAction.ToggleCA, "Back"),
                X(ButtonAction.ThrottleZero, "LS"),
                X(ButtonAction.CenterView, "RS"),
            },
        });
        yield return ("virpil-warbrd-hosas", new DeviceSet
        {
            Name = "Virpil WarBRD-D HOSAS",
            Devices = { [L] = "Left VPC WarBRD-D", [R] = "Right VPC WarBRD-D" },
            Bindings =
            {
                V(AxisAction.Pitch, R, "Y", expo: 0.2f), V(AxisAction.Roll, R, "X", expo: 0.2f), V(AxisAction.Yaw, R, "Z", 0.05f, 0.2f),
                VB(ButtonAction.CenterView, R, "Button12"), VB(ButtonAction.ToggleCameraMode, R, "Button30"),
                V(AxisAction.Forward, L, "Y"), V(AxisAction.Right, L, "X"), V(AxisAction.Up, L, "Z", 0.05f),
                VB(ButtonAction.ToggleCA, L, "Button30"),
            },
        });
        yield return ("8bitdo-pro-controller", new DeviceSet
        {
            Name = "8BitDo Pro Controller (Nintendo mode)",
            Bindings =
            {
                P(AxisAction.Forward, "Y", invert: true), P(AxisAction.Yaw, "X"), P(AxisAction.Pitch, "RY"), P(AxisAction.Roll, "RX"),
                PB(AxisAction.Up, "Button8"), PB(AxisAction.Up, "Button7", -1f),
                PB(AxisAction.Right, "Button6"), PB(AxisAction.Right, "Button5", -1f),
                PB(ButtonAction.ToggleCA, "Button9"), PB(ButtonAction.ThrottleZero, "Button11"), PB(ButtonAction.CenterView, "Button12"),
            },
        });
    }
}

/// <summary>A device-set file as found on disk: its id (file stem), name, and the error if it couldn't be read.</summary>
public sealed record DeviceSetInfo(string Id, string Name, string? Error);

/// <summary>
/// What the input thread evaluates: the keyboard bindings plus the active device set. Immutable once
/// built; changes build a new one.
/// </summary>
public sealed class BindingConfig
{
    public static readonly BindingConfig Empty = new(new TopBindings(), null, "", new());

    public TopBindings Top { get; }
    public DeviceSet? Active { get; }
    public string ActiveId { get; }
    public IReadOnlyList<DeviceSetInfo> Available { get; }
    private readonly List<Binding> _live;

    public BindingConfig(TopBindings top, DeviceSet? active, string activeId, List<DeviceSetInfo> available)
    {
        Top = top; Active = active; ActiveId = activeId; Available = available;
        _live = top.Keyboard.Concat(active?.Bindings ?? new()).ToList();
        if (!_live.Any(b => b.Action.Equals(ButtonAction.OpenControllerSettings, StringComparison.OrdinalIgnoreCase)))
            _live.Add(new Binding { Action = ButtonAction.OpenControllerSettings, Device = "Keyboard", Input = ButtonAction.OpenControllerSettingsDefaultKey, Deadzone = 0f });
        GameActions = _live.Where(b => GameAction.Is(b.Action)).Select(b => b.Action).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>The distinct "Game:..." actions bound (keyboard + active set).</summary>
    public string[] GameActions { get; }

    /// <summary>Bindings of the active device set (not the keyboard) for one action, in file order.</summary>
    public IEnumerable<Binding> SetBindingsFor(string action) =>
        (Active?.Bindings ?? new()).Where(b => b.Action.Equals(action, StringComparison.OrdinalIgnoreCase));

    /// <summary>The bindings one kind of settings-page slot covers, in file order.</summary>
    public IEnumerable<Binding> SetBindingsFor(string action, SlotKind kind) => SetBindingsFor(action).Where(b => SlotKinds.Matches(b, kind));

    /// <summary>"Right VPC WarBRD-D Button30": the device's friendly name (if it has one) and the input.</summary>
    public string Describe(Binding b) => $"{(b.Device.StartsWith("VID_", StringComparison.OrdinalIgnoreCase) ? FriendlyName(b.Device) ?? b.Device : b.Device)} {b.Input}";

    public IReadOnlyList<Binding> Live => _live;

    public string[] KeyboardKeys() => _live
        .Where(b => b.Device.Equals("Keyboard", StringComparison.OrdinalIgnoreCase)).Select(b => b.Input).Distinct().ToArray();

    // ---- device names (from the active device set) -----------------------------------------

    public string? FriendlyName(string usbId)
    {
        if (string.IsNullOrEmpty(usbId) || Active == null) return null;
        foreach (var kv in Active.Devices)
            if (kv.Key.Equals(usbId, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        return null;
    }

    private string? UsbIdForFriendlyName(string name)
    {
        if (Active == null) return null;
        foreach (var kv in Active.Devices)
            if (kv.Value.Equals(name, StringComparison.OrdinalIgnoreCase)) return kv.Key;
        return null;
    }

    // ---- evaluation ------------------------------------------------------------------------

    public DeviceSnapshot? FindDevice(InputSnapshot snap, Binding b)
    {
        if (b.Device.Length == 0 || b.Input.Length == 0) return null;
        if (b.DeviceGuid is { Length: > 0 } guid)
            foreach (var d in snap.Devices)
                if (d.Id.EndsWith(guid, StringComparison.OrdinalIgnoreCase)) return d;
        if (b.Device.Equals("XInput", StringComparison.OrdinalIgnoreCase))
            return snap.Devices.Where(d => d.Kind == "XInput").Skip(b.DeviceIndex).FirstOrDefault();
        if (b.Device.Equals("Keyboard", StringComparison.OrdinalIgnoreCase))
            return snap.Devices.FirstOrDefault(d => d.Kind == "Keyboard");
        string device = UsbIdForFriendlyName(b.Device) ?? b.Device;
        if (device.StartsWith("VID_", StringComparison.OrdinalIgnoreCase))
            return snap.Devices.Where(d => d.UsbId.Equals(device, StringComparison.OrdinalIgnoreCase)).Skip(b.DeviceIndex).FirstOrDefault();
        var exact = snap.Devices.Where(d => d.Name.Equals(device, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 0)
            exact = snap.Devices.Where(d => d.Name.Contains(device, StringComparison.OrdinalIgnoreCase)).ToList();
        return exact.FirstOrDefault(d => d.SameNameIndex == b.DeviceIndex) ?? (b.DeviceIndex == 0 ? exact.FirstOrDefault() : null);
    }

    /// <summary>Raw value of a binding after range, invert, deadzone, expo and scale.</summary>
    public static float Shape(Binding b, float raw)
    {
        float v = raw;
        if (b.Range.Equals("Unit", StringComparison.OrdinalIgnoreCase)) v = (v + 1f) * 0.5f;
        if (b.Invert) v = -v;
        float a = MathF.Abs(v);
        float dz = Math.Clamp(b.Deadzone, 0f, 0.95f);
        if (a <= dz) return 0f;
        a = (a - dz) / (1f - dz);
        float e = Math.Clamp(b.Expo, 0f, 1f);
        a = (1f - e) * a + e * a * a * a;
        return MathF.CopySign(Math.Min(a, 1f), v) * b.Scale;
    }

    public Commands Evaluate(InputSnapshot snap)
    {
        Span<float> acc = stackalloc float[AxisAction.All.Length];
        foreach (var b in _live)
        {
            int i = Array.IndexOf(AxisAction.All, b.Action);
            if (i < 0) continue;
            var dev = FindDevice(snap, b);
            if (dev != null && dev.TryGet(b.Input, out float raw))
                acc[i] += Shape(b, raw);
        }
        for (int i = 0; i < acc.Length; i++) acc[i] = Math.Clamp(acc[i], -1f, 1f);
        return new Commands(acc[0], acc[1], acc[2], acc[3], acc[4], acc[5]);
    }

    /// <summary>True if a controller that the active device set uses is connected (keyboard bindings don't count).</summary>
    public bool AnyControllerConnected(InputSnapshot snap)
    {
        if (Active == null) return false;
        foreach (var b in Active.Bindings)
            if (!b.Device.Equals("Keyboard", StringComparison.OrdinalIgnoreCase) && FindDevice(snap, b) != null)
                return true;
        return false;
    }

    /// <summary>Other actions in the active set already using the same device input as nb (resolved against snap).</summary>
    public IEnumerable<string> ActionsUsing(InputSnapshot snap, Binding nb, string exceptAction)
    {
        var dev = FindDevice(snap, nb);
        if (dev == null || Active == null) yield break;
        foreach (var x in Active.Bindings)
            if (!x.Action.Equals(exceptAction, StringComparison.OrdinalIgnoreCase)
                && x.Input.Equals(nb.Input, StringComparison.OrdinalIgnoreCase)
                && ReferenceEquals(FindDevice(snap, x), dev))
                yield return x.Action;
    }

    /// <summary>True if any binding for this button action is held.</summary>
    public bool IsHeld(InputSnapshot snap, string action)
    {
        foreach (var b in _live)
        {
            if (!b.Action.Equals(action, StringComparison.OrdinalIgnoreCase)) continue;
            var dev = FindDevice(snap, b);
            if (dev != null && dev.TryGet(b.Input, out float raw) && MathF.Abs(raw) > 0.5f) return true;
        }
        return false;
    }
}
