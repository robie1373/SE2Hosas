using System.Diagnostics;
using System.Runtime.InteropServices;
using SharpDX.DirectInput;
using SharpDX.XInput;
using DIDeviceType = SharpDX.DirectInput.DeviceType;

namespace SE2Hosas.Input;

/// <summary>One device as seen in one poll. Axes are -1..1 (triggers 0..1), buttons are pressed/not.</summary>
public sealed class DeviceSnapshot
{
    public required string Id { get; init; }          // "xinput:0", "di:<guid>", "keyboard"
    public required string Kind { get; init; }        // XInput, DirectInput, Keyboard
    public required string Name { get; init; }        // product name ("Controller (Xbox)", "VKB-Sim Gladiator NXT")
    public int SameNameIndex { get; init; }           // 0 for the first device with this name, 1 for the second... (HOSAS = two identical sticks)
    /// <summary>USB vendor/product id from the device firmware, "VID_3344&amp;PID_83EB" (DirectInput only, else ""). Survives renames and port changes.</summary>
    public string UsbId { get; init; } = "";
    public required string[] AxisNames { get; init; }
    public required float[] Axes { get; init; }
    public required string[] ButtonNames { get; init; }
    public required bool[] Buttons { get; init; }

    public bool TryGet(string input, out float value)
    {
        int i = Array.IndexOf(AxisNames, input);
        if (i >= 0) { value = Axes[i]; return true; }
        i = Array.IndexOf(ButtonNames, input);
        if (i >= 0) { value = Buttons[i] ? 1f : 0f; return true; }
        value = 0f;
        return false;
    }
}

public sealed class InputSnapshot
{
    public static readonly InputSnapshot Empty = new() { Devices = Array.Empty<DeviceSnapshot>() };
    public required DeviceSnapshot[] Devices { get; init; }
    public long Sequence { get; init; }
    public bool GameFocused { get; init; }
}

/// <summary>
/// Polls every controller on a background thread (~250 Hz) and publishes an immutable snapshot.
/// XInput covers Xbox-style pads (separate triggers); DirectInput covers sticks, throttles, pedals,
/// wheels and everything else. Xbox pads are skipped on the DirectInput side so they don't appear
/// twice. Keyboard keys named in the bindings are read too (only while the game window has focus).
/// The game itself registers only keyboard + mouse, so nothing here conflicts with it.
/// </summary>
public static class InputDevices
{
    public static volatile InputSnapshot Current = InputSnapshot.Empty;
    /// <summary>Called on the poll thread after each new snapshot (edge detection lives there).</summary>
    public static event Action<InputSnapshot>? Polled;
    /// <summary>Keyboard keys the bindings reference (names from <see cref="Keys"/>).</summary>
    public static volatile string[] WatchedKeys = Array.Empty<string>();

    private static Thread? _thread;
    private static volatile bool _stop;
    private static readonly List<string> _log = new();

    public static IReadOnlyList<string> TakeLog() { lock (_log) { var l = _log.ToList(); _log.Clear(); return l; } }
    private static void Note(string s) { lock (_log) _log.Add(s); }

    public static void Start()
    {
        if (_thread != null) return;
        _thread = new Thread(Run) { IsBackground = true, Name = "SE2Hosas input", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public static void Stop() => _stop = true;

    private sealed class DiDevice
    {
        public required Joystick Joy;
        public required string Name;
        public required Guid Guid;
        public required string UsbId;
        public required string[] AxisNames;
        public required int ButtonCount;
        public required int PovCount;
        public bool Acquired;
        public bool FailLogged;
    }

    private static readonly string[] AllDiAxes = { "X", "Y", "Z", "RX", "RY", "RZ", "Slider0", "Slider1" };
    private static readonly string[] XAxes = { "LeftX", "LeftY", "RightX", "RightY", "LT", "RT" };
    private static readonly (string Name, GamepadButtonFlags Flag)[] XButtons =
    {
        ("A", GamepadButtonFlags.A), ("B", GamepadButtonFlags.B), ("X", GamepadButtonFlags.X), ("Y", GamepadButtonFlags.Y),
        ("LB", GamepadButtonFlags.LeftShoulder), ("RB", GamepadButtonFlags.RightShoulder),
        ("Back", GamepadButtonFlags.Back), ("Start", GamepadButtonFlags.Start),
        ("LS", GamepadButtonFlags.LeftThumb), ("RS", GamepadButtonFlags.RightThumb),
        ("DUp", GamepadButtonFlags.DPadUp), ("DDown", GamepadButtonFlags.DPadDown),
        ("DLeft", GamepadButtonFlags.DPadLeft), ("DRight", GamepadButtonFlags.DPadRight),
    };
    private static readonly string[] XButtonNames = XButtons.Select(b => b.Name).ToArray();

    private static void Run()
    {
        DirectInput? di = null;
        var diDevices = new List<DiDevice>();
        var pads = new[] { new Controller(UserIndex.One), new Controller(UserIndex.Two), new Controller(UserIndex.Three), new Controller(UserIndex.Four) };
        var padSeen = new bool[4];
        var enumerateTimer = Stopwatch.StartNew();
        bool firstEnumeration = true;
        long seq = 0;

        try { di = new DirectInput(); }
        catch (Exception ex) { Note($"DirectInput unavailable: {ex.Message}"); }

        while (!_stop)
        {
            try
            {
                if (di != null && (firstEnumeration || enumerateTimer.Elapsed.TotalSeconds > 3))
                {
                    enumerateTimer.Restart();
                    Enumerate(di, diDevices, firstEnumeration);
                    firstEnumeration = false;
                }

                var list = new List<DeviceSnapshot>();
                var nameCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int NextIndex(string name) { nameCount.TryGetValue(name, out int n); nameCount[name] = n + 1; return n; }

                for (int i = 0; i < pads.Length; i++)
                {
                    bool connected = false;
                    State st = default;
                    try { connected = pads[i].GetState(out st); } catch { }
                    if (connected != padSeen[i]) { padSeen[i] = connected; Note($"XInput pad {i}: {(connected ? "connected" : "disconnected")}"); }
                    if (!connected) continue;
                    var g = st.Gamepad;
                    var buttons = new bool[XButtons.Length];
                    for (int b = 0; b < XButtons.Length; b++) buttons[b] = (g.Buttons & XButtons[b].Flag) != 0;
                    const string padName = "Xbox Controller";
                    list.Add(new DeviceSnapshot
                    {
                        Id = $"xinput:{i}", Kind = "XInput", Name = padName, SameNameIndex = NextIndex(padName),
                        AxisNames = XAxes,
                        Axes = new[] { Thumb(g.LeftThumbX), Thumb(g.LeftThumbY), Thumb(g.RightThumbX), Thumb(g.RightThumbY), g.LeftTrigger / 255f, g.RightTrigger / 255f },
                        ButtonNames = XButtonNames, Buttons = buttons,
                    });
                }

                foreach (var d in diDevices.OrderBy(d => d.Name).ThenBy(d => d.Guid))
                {
                    var snap = PollDi(d, NextIndex(d.Name));
                    if (snap != null) list.Add(snap);
                }

                bool focused = GameHasFocus();
                var keys = WatchedKeys;
                if (keys.Length > 0)
                {
                    var pressed = new bool[keys.Length];
                    if (focused)
                        for (int k = 0; k < keys.Length; k++)
                            pressed[k] = KeyHeld(keys[k]);
                    list.Add(new DeviceSnapshot
                    {
                        Id = "keyboard", Kind = "Keyboard", Name = "Keyboard", AxisNames = Array.Empty<string>(), Axes = Array.Empty<float>(),
                        ButtonNames = keys, Buttons = pressed,
                    });
                }

                var snapshot = new InputSnapshot { Devices = list.ToArray(), Sequence = ++seq, GameFocused = focused };
                Current = snapshot;
                try { Polled?.Invoke(snapshot); } catch (Exception ex) { Note($"Input handler error: {ex.Message}"); }
            }
            catch (Exception ex)
            {
                Note($"Input poll error: {ex.Message}");
                Thread.Sleep(500);
            }
            Thread.Sleep(4);
        }

        foreach (var d in diDevices) { try { d.Joy.Unacquire(); d.Joy.Dispose(); } catch { } }
        di?.Dispose();
    }

    private static float Thumb(short v) => Math.Clamp(v / 32767f, -1f, 1f);

    private static void Enumerate(DirectInput di, List<DiDevice> devices, bool first)
    {
        IList<DeviceInstance> found;
        try { found = di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly); }
        catch (Exception ex) { Note($"DirectInput enumerate failed: {ex.Message}"); return; }

        // Drop devices that went away.
        for (int i = devices.Count - 1; i >= 0; i--)
        {
            if (found.Any(f => f.InstanceGuid == devices[i].Guid)) continue;
            Note($"DirectInput device removed: {devices[i].Name}");
            try { devices[i].Joy.Dispose(); } catch { }
            devices.RemoveAt(i);
        }

        IntPtr hwnd = IntPtr.Zero;
        try { using var p = Process.GetCurrentProcess(); hwnd = p.MainWindowHandle; } catch { }
        if (hwnd == IntPtr.Zero)
        {
            if (first) Note("Game window not up yet; opening DirectInput devices once it is.");
            return; // a device opened without a window can't be acquired; retry on the next enumeration
        }

        foreach (var inst in found)
        {
            if (devices.Any(d => d.Guid == inst.InstanceGuid)) continue;
            string name = (inst.ProductName ?? inst.InstanceName ?? "Unknown device").Trim();
            if (IsXInputPad(name))
            {
                if (first) Note($"DirectInput: skipping '{name}' (read through XInput instead)");
                continue;
            }
            try
            {
                var joy = new Joystick(di, inst.InstanceGuid);
                joy.SetCooperativeLevel(hwnd, CooperativeLevel.Background | CooperativeLevel.NonExclusive);
                joy.Properties.Range = new InputRange(-32768, 32767);
                var axes = new List<string>();
                foreach (var obj in joy.GetObjects(DeviceObjectTypeFlags.Axis))
                {
                    string? a = obj.ObjectType == ObjectGuid.XAxis ? "X" : obj.ObjectType == ObjectGuid.YAxis ? "Y" : obj.ObjectType == ObjectGuid.ZAxis ? "Z"
                        : obj.ObjectType == ObjectGuid.RxAxis ? "RX" : obj.ObjectType == ObjectGuid.RyAxis ? "RY" : obj.ObjectType == ObjectGuid.RzAxis ? "RZ"
                        : obj.ObjectType == ObjectGuid.Slider ? (axes.Contains("Slider0") ? "Slider1" : "Slider0") : null;
                    if (a != null && !axes.Contains(a)) axes.Add(a);
                }
                var caps = joy.Capabilities;
                var dev = new DiDevice
                {
                    Joy = joy, Name = name, Guid = inst.InstanceGuid, UsbId = UsbIdOf(inst.ProductGuid),
                    AxisNames = AllDiAxes.Where(axes.Contains).ToArray(),
                    ButtonCount = Math.Min(caps.ButtonCount, 128), PovCount = Math.Min(caps.PovCount, 4),
                };
                devices.Add(dev);
                Note($"DirectInput device: '{name}' {dev.UsbId} type={inst.Type} axes=[{string.Join(",", dev.AxisNames)}] buttons={dev.ButtonCount} hats={dev.PovCount} guid={inst.InstanceGuid}");
            }
            catch (Exception ex)
            {
                Note($"DirectInput: can't open '{name}': {ex.Message}");
            }
        }
    }

    /// <summary>DirectInput's product GUID for a USB/HID device is {PPPPVVVV-0000-0000-0000-504944564944}: PID high word, VID low word.</summary>
    private static string UsbIdOf(Guid productGuid)
    {
        var b = productGuid.ToByteArray();
        if (!(b[10] == 'P' && b[11] == 'I' && b[12] == 'D' && b[13] == 'V' && b[14] == 'I' && b[15] == 'D')) return "";
        uint data1 = BitConverter.ToUInt32(b, 0);
        return $"VID_{data1 & 0xFFFF:X4}&PID_{data1 >> 16:X4}";
    }

    private static bool IsXInputPad(string name) =>
        name.Contains("xbox", StringComparison.OrdinalIgnoreCase) || name.Contains("xinput", StringComparison.OrdinalIgnoreCase);

    private static DeviceSnapshot? PollDi(DiDevice d, int sameNameIndex)
    {
        JoystickState st;
        try
        {
            if (!d.Acquired) { d.Joy.Acquire(); d.Acquired = true; }
            d.Joy.Poll();
            st = d.Joy.GetCurrentState();
        }
        catch (Exception ex)
        {
            if (d.Acquired || !d.FailLogged) { d.FailLogged = true; Note($"DirectInput '{d.Name}' not readable: {ex.Message}"); }
            d.Acquired = false;
            return null;
        }

        var axes = new float[d.AxisNames.Length];
        for (int i = 0; i < axes.Length; i++)
        {
            int raw = d.AxisNames[i] switch
            {
                "X" => st.X, "Y" => st.Y, "Z" => st.Z, "RX" => st.RotationX, "RY" => st.RotationY, "RZ" => st.RotationZ,
                "Slider0" => st.Sliders[0], "Slider1" => st.Sliders[1], _ => 0,
            };
            axes[i] = Math.Clamp(raw / 32767f, -1f, 1f);
        }

        int nb = d.ButtonCount, np = d.PovCount;
        var names = new string[nb + np * 4];
        var pressed = new bool[names.Length];
        for (int b = 0; b < nb; b++) { names[b] = $"Button{b + 1}"; pressed[b] = st.Buttons[b]; }
        for (int p = 0; p < np; p++)
        {
            int pov = st.PointOfViewControllers[p];          // hundredths of a degree, -1 = centred
            bool c = pov < 0 || pov > 36000;
            float deg = pov / 100f;
            int o = nb + p * 4;
            names[o] = $"Hat{p + 1}Up"; pressed[o] = !c && (deg >= 315 || deg <= 45);
            names[o + 1] = $"Hat{p + 1}Right"; pressed[o + 1] = !c && deg >= 45 && deg <= 135;
            names[o + 2] = $"Hat{p + 1}Down"; pressed[o + 2] = !c && deg >= 135 && deg <= 225;
            names[o + 3] = $"Hat{p + 1}Left"; pressed[o + 3] = !c && deg >= 225 && deg <= 315;
        }

        return new DeviceSnapshot
        {
            Id = $"di:{d.Guid}", Kind = "DirectInput", Name = d.Name, SameNameIndex = sameNameIndex, UsbId = d.UsbId,
            AxisNames = d.AxisNames, Axes = axes, ButtonNames = names, Buttons = pressed,
        };
    }

    /// <summary>"Z", "Shift+Z", "Ctrl+Alt+F5"... A plain key does NOT fire while Shift/Ctrl/Alt is held, so "Z" and "Shift+Z" stay separate.</summary>
    public static bool KeyHeld(string combo)
    {
        var parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool wantShift = false, wantCtrl = false, wantAlt = false;
        foreach (var p in parts)
        {
            if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) { wantShift = true; continue; }
            if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) { wantCtrl = true; continue; }
            if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) { wantAlt = true; continue; }
            if (!Keys.TryGetVk(p, out int vk) || (GetAsyncKeyState(vk) & 0x8000) == 0) return false;
        }
        return Down(0x10) == wantShift && Down(0x11) == wantCtrl && Down(0x12) == wantAlt;
    }

    public static bool ShiftHeld() => Down(0x10);
    private static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static bool GameHasFocus()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            GetWindowThreadProcessId(fg, out uint pid);
            return pid == (uint)Environment.ProcessId;
        }
        catch { return false; }
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}

/// <summary>Keyboard key names usable in bindings ("Numpad0", "F5", "A", "Space"...).</summary>
public static class Keys
{
    private static readonly Dictionary<string, int> Map = Build();

    private static Dictionary<string, int> Build()
    {
        var m = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (char c = 'A'; c <= 'Z'; c++) m[c.ToString()] = c;
        for (int i = 0; i <= 9; i++) { m[$"D{i}"] = '0' + i; m[$"Numpad{i}"] = 0x60 + i; }
        for (int i = 1; i <= 24; i++) m[$"F{i}"] = 0x6F + i;
        m["NumpadMultiply"] = 0x6A; m["NumpadAdd"] = 0x6B; m["NumpadSubtract"] = 0x6D; m["NumpadDecimal"] = 0x6E; m["NumpadDivide"] = 0x6F;
        m["Space"] = 0x20; m["Enter"] = 0x0D; m["Tab"] = 0x09; m["Escape"] = 0x1B; m["Backspace"] = 0x08;
        m["LeftShift"] = 0xA0; m["RightShift"] = 0xA1; m["LeftCtrl"] = 0xA2; m["RightCtrl"] = 0xA3; m["LeftAlt"] = 0xA4; m["RightAlt"] = 0xA5;
        m["Shift"] = 0x10; m["Ctrl"] = 0x11; m["Alt"] = 0x12;
        m["Insert"] = 0x2D; m["Delete"] = 0x2E; m["Home"] = 0x24; m["End"] = 0x23; m["PageUp"] = 0x21; m["PageDown"] = 0x22;
        m["Up"] = 0x26; m["Down"] = 0x28; m["Left"] = 0x25; m["Right"] = 0x27;
        return m;
    }

    public static bool TryGetVk(string name, out int vk) => Map.TryGetValue(name, out vk);
}
