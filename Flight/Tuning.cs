using System.ComponentModel;
using System.Reflection;
using System.Text.Json;

namespace SE2Hosas.Flight;

/// <summary>
/// Every feel value, live-editable from the tuning page and saved to tuning.json next to the DLL.
/// The flight model derives everything from the grid as built; these are multipliers on those stats
/// (1.0 = the ship exactly as designed). Add a property here and it appears on the page.
/// </summary>
public sealed class Tuning
{
    [Description("Master switch. Off = vanilla flight.")]
    public bool Enabled { get; set; } = true;

    [Description("Forward stick moves a throttle that stays where you leave it (gamepad ED-style), instead of springing back.")]
    public bool IncrementalThrottle { get; set; } = false;
    [Description("Incremental throttle: throttle travel per second at full stick.")]
    public float IncrementalThrottleRate { get; set; } = 0.6f;

    // --- authority over the grid's own hardware
    [Description("Share of the ship's thrusters the controls may use (1 = all of them).")]
    public float ThrustAuthority { get; set; } = 1.0f;
    [Description("Share of the ship's gyro torque the controls may use, all axes (1 = all of it).")]
    public float TorqueAuthority { get; set; } = 1.0f;
    [Description("Share of gyro torque on the pitch axis. Scales pitch acceleration and FA-on top pitch rate.")]
    public float PitchAuthority { get; set; } = 1.0f;
    [Description("Share of gyro torque on the yaw axis.")]
    public float YawAuthority { get; set; } = 1.0f;
    [Description("Share of gyro torque on the roll axis.")]
    public float RollAuthority { get; set; } = 1.0f;

    // --- FA-on
    [Description("FA-on top turn rate = what the gyros reach in this many seconds of full torque (capped by the game's turn limit). Bigger = faster top rates.")]
    public float TurnRampTime { get; set; } = 1.0f;
    [Description("Multiplier on the game's own turn-rate cap.")]
    public float TurnRateLimitScale { get; set; } = 1.0f;
    [Description("FA-on: how hard the assist chases the commanded turn rate (1/s).")]
    public float RotationGain { get; set; } = 6f;
    [Description("FA-on top speed as a multiplier on the game's speed limit.")]
    public float SpeedLimitScale { get; set; } = 1.0f;
    [Description("FA-on forward top speed, multiplier on the above.")]
    public float ForwardSpeedScale { get; set; } = 1.0f;
    [Description("FA-on reverse top speed multiplier.")]
    public float BackwardSpeedScale { get; set; } = 1.0f;
    [Description("FA-on strafe top speed multiplier.")]
    public float LateralSpeedScale { get; set; } = 1.0f;
    [Description("FA-on up/down top speed multiplier.")]
    public float VerticalSpeedScale { get; set; } = 1.0f;
    [Description("FA-on: how hard the assist chases the commanded velocity (1/s). Acceleration is always limited by the ship's thrust.")]
    public float VelocityGain { get; set; } = 1.2f;
    [Description("FA-on holds altitude with thrust. Multiplier on the gravity the game reports (the game simulates 2x what it displays).")]
    public float GravityCompensation { get; set; } = 2.0f;

    [Description("SE1-style two-stage dampeners in gravity: first Z press keeps altitude hold (vertical speed relative to the planet held, forward/lateral Newtonian), second press turns all translation assist off, third turns it back on. Off = Z is a plain on/off toggle (current SE2 vanilla).")]
    public bool TwoStageDampeners { get; set; } = true;

    [Description("Dev aid (TeleportToPlanet, Numpad 9): height in metres above the nearest planet's highest hills to drop the ship, straight 'above' where it is now.")]
    public float TeleportAltitude { get; set; } = 2000f;

    [Description("Mouse steering (target-gyro cockpits): how far, in degrees, the aim indicator can move away from the ship's nose. The ship turns toward it and slows as it catches up.")]
    public float MouseMaxAngle { get; set; } = 30f;
    [Description("Mouse steering: indicator offset, in degrees, that asks for the ship's full turn rate. Smaller = snappier, larger = finer control.")]
    public float MouseFullTurnAngle { get; set; } = 25f;

    // --- used only if the game doesn't provide its limits
    [Description("Speed limit used when the game reports none (m/s).")]
    public float FallbackSpeedLimit { get; set; } = 100f;
    [Description("Turn-rate limit used when the game reports none (rad/s).")]
    public float FallbackAngularLimit { get; set; } = 3.14f;

    // --- sign fixes
    [Description("1 or -1: flip if pitch turns the wrong way (prefer the per-binding Invert).")]
    public float PitchSign { get; set; } = 1f;
    [Description("1 or -1: flip yaw.")]
    public float YawSign { get; set; } = 1f;
    [Description("1 or -1: flip roll.")]
    public float RollSign { get; set; } = 1f;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, AllowTrailingCommas = true, PropertyNameCaseInsensitive = true };

    public static Tuning Load(string path)
    {
        try { if (File.Exists(path)) return JsonSerializer.Deserialize<Tuning>(File.ReadAllText(path), Json) ?? new Tuning(); }
        catch { }
        return new Tuning();
    }

    public void Save(string path)
    {
        try { File.WriteAllText(path, JsonSerializer.Serialize(this, Json)); } catch { }
    }

    public Tuning Clone() => (Tuning)MemberwiseClone();

    public static IEnumerable<PropertyInfo> Fields() => typeof(Tuning).GetProperties(BindingFlags.Public | BindingFlags.Instance);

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
