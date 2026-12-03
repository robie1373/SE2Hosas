using System.Text.Json;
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
    public const string ToggleCA = "ToggleCA", ToggleRotationAssist = "ToggleRotationAssist", ThrottleZero = "ThrottleZero", CenterView = "CenterView", ToggleCameraMode = "ToggleCameraMode", TeleportToPlanet = "TeleportToPlanet";
    public static readonly string[] All = { ToggleCA, ToggleRotationAssist, ThrottleZero, CenterView, ToggleCameraMode, TeleportToPlanet };
}

public sealed class Binding
{
    /// <summary>An <see cref="AxisAction"/> or <see cref="ButtonAction"/> name.</summary>
    public string Action { get; set; } = "";
    /// <summary>Device product name (exact or substring, case-insensitive), a USB id "VID_3344&amp;PID_83EB" (exact; most robust), "XInput" for any Xbox pad, or "Keyboard".</summary>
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
}

public sealed class BindingSet
{
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public List<Binding> Bindings { get; set; } = new();
}

/// <summary>Action values for one moment, merged from every enabled set.</summary>
public readonly struct Commands
{
    public readonly float Forward, Right, Up, Pitch, Yaw, Roll;
    public Commands(float f, float r, float u, float p, float y, float ro) { Forward = f; Right = r; Up = u; Pitch = p; Yaw = y; Roll = ro; }
    public bool IsZero => Forward == 0 && Right == 0 && Up == 0 && Pitch == 0 && Yaw == 0 && Roll == 0;
}

/// <summary>
/// bindings.json next to the plugin DLL: a list of binding sets, all merged. The game keeps its own
/// keyboard/mouse bindings; these are additions for controllers. Default sets: "Gamepad" (Xbox pad),
/// "HOSAS A" and "HOSAS B" (empty until you bind your sticks), "Keyboard extras".
/// </summary>
public sealed class BindingsFile
{
    public int Version { get; set; } = 1;
    public List<BindingSet> Sets { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
        PropertyNameCaseInsensitive = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static BindingsFile Defaults()
    {
        Binding X(string action, string input, bool invert = false, float scale = 1f, float dz = 0.08f, float expo = 0.25f) =>
            new() { Action = action, Device = "XInput", Input = input, Invert = invert, Scale = scale, Deadzone = dz, Expo = expo };
        Binding P(string action, string input, bool invert = false) =>
            new() { Action = action, Device = "Pro Controller", Input = input, Invert = invert, Deadzone = 0.08f, Expo = 0.25f };
        Binding PB(string action, string input, float scale = 1f) =>
            new() { Action = action, Device = "Pro Controller", Input = input, Scale = scale, Deadzone = 0f, Expo = 0f };
        return new BindingsFile
        {
            Sets =
            {
                new BindingSet
                {
                    Name = "Gamepad",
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
                },
                new BindingSet
                {
                    Name = "Pro Controller (8BitDo Nintendo mode)",
                    Bindings =
                    {
                        P(AxisAction.Forward, "Y", invert: true), P(AxisAction.Yaw, "X"), P(AxisAction.Pitch, "RY"), P(AxisAction.Roll, "RX"),
                        PB(AxisAction.Up, "Button8"), PB(AxisAction.Up, "Button7", -1f),
                        PB(AxisAction.Right, "Button6"), PB(AxisAction.Right, "Button5", -1f),
                        PB(ButtonAction.ToggleCA, "Button9"), PB(ButtonAction.ThrottleZero, "Button11"), PB(ButtonAction.CenterView, "Button12"),
                    },
                },
                new BindingSet { Name = "HOSAS A" },
                new BindingSet { Name = "HOSAS B" },
                new BindingSet
                {
                    Name = "Keyboard extras",
                    Bindings =
                    {
                        new Binding { Action = ButtonAction.ToggleCA, Device = "Keyboard", Input = "Numpad0", Deadzone = 0 },
                        new Binding { Action = ButtonAction.CenterView, Device = "Keyboard", Input = "Numpad5", Deadzone = 0 },
                        new Binding { Action = ButtonAction.TeleportToPlanet, Device = "Keyboard", Input = "Numpad9", Deadzone = 0 },
                        new Binding { Action = ButtonAction.ToggleRotationAssist, Device = "Keyboard", Input = "Shift+Z", Deadzone = 0 },
                    },
                },
            },
        };
    }

    public static BindingsFile Load(string path, out string? error)
    {
        error = null;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<BindingsFile>(File.ReadAllText(path), Json) ?? Defaults();
        }
        catch (Exception ex) { error = ex.Message; return Defaults(); }
        var d = Defaults();
        d.Save(path);
        return d;
    }

    public void Save(string path)
    {
        try { File.WriteAllText(path, JsonSerializer.Serialize(this, Json)); } catch { }
    }

    public string[] KeyboardKeys() => Sets.Where(s => s.Enabled).SelectMany(s => s.Bindings)
        .Where(b => b.Device != null && b.Input != null && b.Device.Equals("Keyboard", StringComparison.OrdinalIgnoreCase)).Select(b => b.Input).Distinct().ToArray();

    // ---- evaluation ------------------------------------------------------------------------

    public static DeviceSnapshot? FindDevice(InputSnapshot snap, Binding b)
    {
        if (b.Device == null || b.Input == null || b.Action == null) return null;
        if (b.DeviceGuid is { Length: > 0 } guid)
            foreach (var d in snap.Devices)
                if (d.Id.EndsWith(guid, StringComparison.OrdinalIgnoreCase)) return d;
        if (b.Device.Equals("XInput", StringComparison.OrdinalIgnoreCase))
            return snap.Devices.Where(d => d.Kind == "XInput").Skip(b.DeviceIndex).FirstOrDefault();
        if (b.Device.Equals("Keyboard", StringComparison.OrdinalIgnoreCase))
            return snap.Devices.FirstOrDefault(d => d.Kind == "Keyboard");
        if (b.Device.StartsWith("VID_", StringComparison.OrdinalIgnoreCase))
            return snap.Devices.Where(d => d.UsbId.Equals(b.Device, StringComparison.OrdinalIgnoreCase)).Skip(b.DeviceIndex).FirstOrDefault();
        var exact = snap.Devices.Where(d => d.Name.Equals(b.Device, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 0)
            exact = snap.Devices.Where(d => d.Name.Contains(b.Device, StringComparison.OrdinalIgnoreCase)).ToList();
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
        foreach (var set in Sets)
        {
            if (!set.Enabled) continue;
            foreach (var b in set.Bindings)
            {
                int i = Array.IndexOf(AxisAction.All, b.Action);
                if (i < 0) continue;
                var dev = FindDevice(snap, b);
                if (dev != null && dev.TryGet(b.Input, out float raw))
                    acc[i] += Shape(b, raw);
            }
        }
        for (int i = 0; i < acc.Length; i++) acc[i] = Math.Clamp(acc[i], -1f, 1f);
        return new Commands(acc[0], acc[1], acc[2], acc[3], acc[4], acc[5]);
    }

    /// <summary>True if a controller that an enabled binding uses is connected (keyboard bindings don't count).</summary>
    public bool AnyControllerConnected(InputSnapshot snap)
    {
        foreach (var set in Sets)
        {
            if (!set.Enabled) continue;
            foreach (var b in set.Bindings)
                if (b.Device != null && !b.Device.Equals("Keyboard", StringComparison.OrdinalIgnoreCase) && FindDevice(snap, b) != null)
                    return true;
        }
        return false;
    }

    /// <summary>True if any binding for this button action is held.</summary>
    public bool IsHeld(InputSnapshot snap, string action)
    {
        foreach (var set in Sets)
        {
            if (!set.Enabled) continue;
            foreach (var b in set.Bindings)
            {
                if (b.Action != action) continue;
                var dev = FindDevice(snap, b);
                if (dev != null && dev.TryGet(b.Input, out float raw) && MathF.Abs(raw) > 0.5f) return true;
            }
        }
        return false;
    }
}
