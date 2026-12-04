using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SE2Hosas.Flight;

/// <summary>Marks a tuning value that belongs to the device set (saved in its file), not to settings.json.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class PerDeviceSetAttribute : Attribute { }

/// <summary>
/// Every feel value, live-editable from the tuning page. Global values are saved in settings.json,
/// [PerDeviceSet] values in the active device set's file (so a HOSAS can be tuned differently from a pad).
/// The flight model derives everything from the grid as built; these are multipliers on those stats
/// (1.0 = the ship exactly as designed). Add a property here and it appears on the page.
/// </summary>
public sealed class Tuning
{
    [Description("Master switch. Off = vanilla flight.")]
    public bool Enabled { get; set; } = true;
    [Description("Fly with the plugin only while a controller that your bindings use is connected. With none connected (keyboard and mouse play), flight is vanilla.")]
    public bool RequireController { get; set; } = true;

    [Description("Forward stick moves a throttle that stays where you leave it, instead of springing back.")]
    [PerDeviceSet]
    public bool IncrementalThrottle { get; set; } = false;
    [Description("Incremental throttle: throttle travel per second at full stick.")]
    [PerDeviceSet]
    public float IncrementalThrottleRate { get; set; } = 0.6f;

    // --- authority over the grid's own hardware
    [Description("Share of the ship's thrusters the controls may use (1 = all of them).")]
    [PerDeviceSet]
    public float ThrustAuthority { get; set; } = 1.0f;
    [Description("Share of the ship's gyro torque the controls may use, all axes (1 = all of it).")]
    [PerDeviceSet]
    public float TorqueAuthority { get; set; } = 1.0f;
    [Description("Share of gyro torque on the pitch axis. Scales pitch acceleration and CA-on top pitch rate.")]
    [PerDeviceSet]
    public float PitchAuthority { get; set; } = 1.0f;
    [Description("Share of gyro torque on the yaw axis.")]
    [PerDeviceSet]
    public float YawAuthority { get; set; } = 1.0f;
    [Description("Share of gyro torque on the roll axis.")]
    [PerDeviceSet]
    public float RollAuthority { get; set; } = 1.0f;

    // --- CA-on
    [Description("CA-on top turn rate = what the gyros reach in this many seconds of full torque (capped by the game's turn limit). Bigger = faster top rates.")]
    [PerDeviceSet]
    public float TurnRampTime { get; set; } = 1.0f;
    [Description("Multiplier on the game's own turn-rate cap.")]
    [PerDeviceSet]
    public float TurnRateLimitScale { get; set; } = 1.0f;
    [Description("CA-on: how hard the assist chases the commanded turn rate (1/s).")]
    [PerDeviceSet]
    public float RotationGain { get; set; } = 6f;
    [Description("CA-on top speed as a multiplier on the game's speed limit.")]
    [PerDeviceSet]
    public float SpeedLimitScale { get; set; } = 1.0f;
    [Description("CA-on forward top speed, multiplier on the above.")]
    [PerDeviceSet]
    public float ForwardSpeedScale { get; set; } = 1.0f;
    [Description("CA-on reverse top speed multiplier.")]
    [PerDeviceSet]
    public float BackwardSpeedScale { get; set; } = 1.0f;
    [Description("CA-on strafe top speed multiplier.")]
    [PerDeviceSet]
    public float LateralSpeedScale { get; set; } = 1.0f;
    [Description("CA-on up/down top speed multiplier.")]
    [PerDeviceSet]
    public float VerticalSpeedScale { get; set; } = 1.0f;
    [Description("CA-on: how hard the assist chases the commanded velocity (1/s). Acceleration is always limited by the ship's thrust.")]
    [PerDeviceSet]
    public float VelocityGain { get; set; } = 1.2f;
    [Description("CA-on holds altitude with thrust. Multiplier on the gravity the game reports (the game simulates 2x what it displays).")]
    public float GravityCompensation { get; set; } = 2.0f;

    [Description("SE1-style two-stage dampeners in gravity: first Z press keeps altitude hold (vertical speed relative to the planet held, forward/lateral Newtonian), second press turns all translation assist off, third turns it back on. Off = Z is a plain on/off toggle (current SE2 vanilla).")]
    public bool TwoStageDampeners { get; set; } = true;

    [Description("Velocity HUD: while the plugin flies, a panel shows the ship's velocity split along the cockpit's axes (forward / right / up, m/s, signed) and, in gravity, the climb rate. Makes CA-off flyable: it tells you which thrusters to fire.")]
    public bool VelocityHud { get; set; } = true;

    [Description("Dev aid (TeleportToPlanet, Numpad 9): height in metres above the nearest planet's highest hills to drop the ship, straight 'above' where it is now.")]
    public float TeleportAltitude { get; set; } = 2000f;


    // --- used only if the game doesn't provide its limits
    [Description("Speed limit used when the game reports none (m/s).")]
    public float FallbackSpeedLimit { get; set; } = 100f;
    [Description("Turn-rate limit used when the game reports none (rad/s).")]
    public float FallbackAngularLimit { get; set; } = 3.14f;

    // --- sign fixes
    [Description("1 or -1: flip if pitch turns the wrong way (prefer the per-binding Invert).")]
    [PerDeviceSet]
    public float PitchSign { get; set; } = 1f;
    [Description("1 or -1: flip yaw.")]
    [PerDeviceSet]
    public float YawSign { get; set; } = 1f;
    [Description("1 or -1: flip roll.")]
    [PerDeviceSet]
    public float RollSign { get; set; } = 1f;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public Tuning Clone() => (Tuning)MemberwiseClone();

    public static IEnumerable<PropertyInfo> Fields() => typeof(Tuning).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    /// <summary>Saved in the active device set's file (feel, authority, signs); everything else is global (settings.json).</summary>
    public static bool IsPerDeviceSet(PropertyInfo p) => p.GetCustomAttribute<PerDeviceSetAttribute>() != null;

    /// <summary>The effective tuning: defaults, then the global values from settings.json, then the device set's own values.</summary>
    public static Tuning Compose(JsonObject? global, JsonObject? deviceSet)
    {
        var t = new Tuning();
        foreach (var p in Fields())
        {
            var src = IsPerDeviceSet(p) ? deviceSet : global;
            if (src == null) continue;
            var node = src.FirstOrDefault(kv => kv.Key.Equals(p.Name, StringComparison.OrdinalIgnoreCase)).Value;
            if (node == null) continue;
            try
            {
                if (p.PropertyType == typeof(bool)) p.SetValue(t, node.GetValue<bool>());
                else if (p.PropertyType == typeof(float)) p.SetValue(t, (float)node.GetValue<double>());
            }
            catch { /* wrong type in a hand edit: keep the default */ }
        }
        return t;
    }

    /// <summary>The global or the per-device-set values, as a JSON object.</summary>
    public JsonObject Values(bool perDeviceSet)
    {
        var o = new JsonObject();
        foreach (var p in Fields().Where(p => IsPerDeviceSet(p) == perDeviceSet))
            o[p.Name] = p.PropertyType == typeof(bool) ? JsonValue.Create((bool)p.GetValue(this)!) : JsonValue.Create((float)p.GetValue(this)!);
        return o;
    }

    public static string ToJson(JsonObject o) => o.ToJsonString(Json);

    public static string Help(PropertyInfo p) => p.GetCustomAttribute<DescriptionAttribute>()?.Description ?? "";

    /// <summary>Returns a copy with one field changed (copy-on-write: readers never see a half-edited object).</summary>
    public Tuning With(string name, string value)
    {
        var copy = Clone();
        var p = typeof(Tuning).GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (p == null) return this;
        if (p.PropertyType == typeof(bool)) p.SetValue(copy, value is "1" or "true" or "True" or "on");
        else if (p.PropertyType == typeof(float) && float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) p.SetValue(copy, f);
        return copy;
    }
}
