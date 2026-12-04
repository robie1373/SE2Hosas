namespace SE2Hosas.Input;

/// <summary>What a listen produced: a filled-in binding (device + input, invert for axes), or why not.</summary>
public sealed record CaptureResult(Binding? Binding, string Message);

/// <summary>
/// "Press the button you want": watches the input snapshots (input thread) for the next fresh press
/// on a controller of the active device set and turns it into a binding. Buttons and hats that are
/// already held when listening starts are ignored until released, so the click or a resting hat
/// can't be captured by accident. For axis actions it waits for an axis to move more than half way
/// from where it rested and records the direction (pushed negative = Invert).
/// Plain logic, no game types.
/// </summary>
public sealed class BindingCapture
{
    private const float AxisTrigger = 0.5f;
    private const long TimeoutMs = 10_000;

    private readonly bool _axis;
    private readonly HashSet<string> _allowed;          // DeviceSnapshot.Id values of the set's devices
    private readonly Dictionary<string, float[]> _rest = new();
    private readonly Dictionary<string, bool[]> _held = new();
    private readonly long _startMs = Environment.TickCount64;
    private readonly Action<CaptureResult> _done;
    private bool _first = true;
    private volatile bool _finished;

    public BindingCapture(bool axis, IEnumerable<string> allowedDeviceIds, Action<CaptureResult> done)
    {
        _axis = axis;
        _allowed = new HashSet<string>(allowedDeviceIds, StringComparer.OrdinalIgnoreCase);
        _done = done;
    }

    public bool Finished => _finished;

    public void Cancel(string why) => Finish(new CaptureResult(null, why));

    /// <summary>Input thread, every poll.</summary>
    public void Poll(InputSnapshot snap)
    {
        if (_finished) return;
        if (Environment.TickCount64 - _startMs > TimeoutMs) { Cancel("Nothing pressed in 10 seconds; not changed."); return; }

        var devices = snap.Devices.Where(d => d.Kind != "Keyboard" && _allowed.Contains(d.Id)).ToList();
        if (_first)
        {
            _first = false;
            foreach (var d in devices) { _rest[d.Id] = (float[])d.Axes.Clone(); _held[d.Id] = (bool[])d.Buttons.Clone(); }
            return;
        }

        foreach (var d in devices)
        {
            if (!_rest.ContainsKey(d.Id)) { _rest[d.Id] = (float[])d.Axes.Clone(); _held[d.Id] = (bool[])d.Buttons.Clone(); continue; }
            if (_axis)
            {
                var rest = _rest[d.Id];
                for (int i = 0; i < d.Axes.Length && i < rest.Length; i++)
                {
                    float delta = d.Axes[i] - rest[i];
                    if (MathF.Abs(delta) < AxisTrigger) continue;
                    var b = Describe(snap, d, d.AxisNames[i]);
                    b.Invert = delta < 0;
                    Finish(new CaptureResult(b, ""));
                    return;
                }
            }
            else
            {
                var held = _held[d.Id];
                for (int i = 0; i < d.Buttons.Length && i < held.Length; i++)
                {
                    if (!d.Buttons[i]) { held[i] = false; continue; }
                    if (held[i]) continue;   // was down when listening started: wait for a release
                    Finish(new CaptureResult(Describe(snap, d, d.ButtonNames[i]), ""));
                    return;
                }
            }
        }
    }

    // Cancel can come from the UI thread while Poll runs on the input thread: exactly one wins.
    private int _finishedFlag;

    private void Finish(CaptureResult r)
    {
        if (Interlocked.Exchange(ref _finishedFlag, 1) != 0) return;
        _finished = true;
        _done(r);
    }

    /// <summary>
    /// The binding's device part, the way the README recommends: USB id (index among devices with
    /// the same id), else "XInput" + pad index, else the Windows name + same-name index.
    /// </summary>
    public static Binding Describe(InputSnapshot snap, DeviceSnapshot d, string input)
    {
        var b = new Binding { Input = input };
        if (d.UsbId.Length > 0)
        {
            b.Device = d.UsbId.ToUpperInvariant();
            b.DeviceIndex = snap.Devices.Where(x => x.UsbId.Equals(d.UsbId, StringComparison.OrdinalIgnoreCase)).ToList().IndexOf(d);
        }
        else if (d.Kind == "XInput")
        {
            b.Device = "XInput";
            b.DeviceIndex = snap.Devices.Where(x => x.Kind == "XInput").ToList().IndexOf(d);
        }
        else
        {
            b.Device = d.Name;
            b.DeviceIndex = d.SameNameIndex;
        }
        if (b.DeviceIndex < 0) b.DeviceIndex = 0;
        return b;
    }
}
