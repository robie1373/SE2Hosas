using Keen.VRage.Library.Mathematics;
using SE2Hosas.Input;

namespace SE2Hosas.Flight;

/// <summary>What the game side hands the flight model each physics tick. All vectors in GRID-local space.</summary>
public struct ShipState
{
    public Vector3 Velocity;          // m/s
    public Vector3 AngularVelocity;   // rad/s
    public float Mass;                // kg
    public Vector3 Inertia;           // kg·m² about the grid's X, Y, Z axes (through the centre of mass)
    public Vector3 ThrustPositive;    // N available along +X (right), +Y (up), +Z (back)
    public Vector3 ThrustNegative;    // N available along -X, -Y, -Z (positive magnitudes)
    public float MaxTorque;           // N·m per axis from the grid's gyros
    public Vector3 Gravity;           // m/s² as the game reports it
    public float SpeedLimit;          // m/s, the game's speed cap for this grid
    public float AngularLimit;        // rad/s, the game's turn-rate cap
    public Quaternion CockpitToGrid;  // rotates cockpit-local vectors into grid space
    public Vector3 GameMovement;      // the game's own keyboard input (grid-local, -1..1)
    public Vector3 GameTurnRate;      // the game's own target turn rate (grid-local rad/s): mouse pitch/yaw + roll keys in Angular gyro mode
    public Vector3 ThrustOverride;    // N, grid-local: thrust overrides set on thrusters in the K menu (added on top, like vanilla)
}

/// <summary>Translation assist phases. In gravity Z steps Full → AltitudeHold → Off; in space Full ↔ Off.</summary>
public enum TranslationAssist
{
    /// <summary>Dampeners on: stick = fraction of top speed on every axis, gravity countered.</summary>
    Full,
    /// <summary>Newtonian forward/lateral; vertical speed (along gravity, i.e. altitude above sea level) held, gravity countered.</summary>
    AltitudeHold,
    /// <summary>Fully Newtonian translation.</summary>
    Off,
}

public struct FlightOutput
{
    public Vector3 Force;             // N, grid-local, to apply this tick
    public Vector3 ThrustFraction;    // -1..1 per axis, for thruster flames
    public Vector3 AngularImpulse;    // N·m·s, grid-local, to apply this tick
    // Derived ship capabilities (cockpit frame: pitch, yaw, roll), for the tuning page.
    public Vector3 TurnAccel;         // rad/s² at full authority
    public Vector3 TurnRateMax;       // rad/s that full stick asks for in CA-on
}

/// <summary>
/// The flight model. Everything is derived from the grid as built: thrust/mass gives linear
/// acceleration, gyro torque / moment of inertia gives angular acceleration, the game's own limits
/// cap speed and turn rate. Tuning values are multipliers on those stats (1.0 = the ship as built).
///
/// CA-on (computer assist): stick = fraction of the ship's top speed / turn rate; the computer
/// uses the real thrusters and gyros to get there. CA-off (Newtonian): stick = fraction of the
/// ship's thrust and torque; nothing damps.
/// </summary>
public static class FlightModel
{
    public const float Dt = 1f / 60f;

    // Altitude hold's integral term (m/s², along "down"). Only one piloted grid at a time, and Compute
    // runs on the server physics thread only, so a static is enough.
    private static float _altIntegral;
    private static bool _altIntegralUsed;

    public static FlightOutput Compute(in ShipState s, in Commands c, float throttle, TranslationAssist translation, bool rotationAssist, Tuning t)
    {
        var o = new FlightOutput();
        Quaternion q = s.CockpitToGrid;
        Quaternion qi = Quaternion.Inverse(q);

        // Cockpit frame: +X right, +Y up, -Z forward. Angular: +X nose up, +Y nose left, +Z right wing up.
        float fwd = Math.Clamp(c.Forward + throttle, -1f, 1f);
        Vector3 moveCockpit = new(c.Right, c.Up, -fwd);
        Vector3 turnCockpit = new(c.Pitch * t.PitchSign, -c.Yaw * t.YawSign, -c.Roll * t.RollSign);

        // --- what this grid can do -------------------------------------------------------
        // Per-axis torque available (grid frame), after authority multipliers set per cockpit axis.
        Vector3 authority = Abs(q * new Vector3(t.PitchAuthority, t.YawAuthority, t.RollAuthority)) * t.TorqueAuthority;
        Vector3 torqueCap = authority * s.MaxTorque;
        Vector3 accel = new(Div(torqueCap.X, s.Inertia.X), Div(torqueCap.Y, s.Inertia.Y), Div(torqueCap.Z, s.Inertia.Z));
        float rateCeiling = s.AngularLimit > 0 ? s.AngularLimit * t.TurnRateLimitScale : float.MaxValue;
        Vector3 rateMax = Min(accel * t.TurnRampTime, rateCeiling);
        o.TurnAccel = Abs(qi * accel);
        o.TurnRateMax = Abs(qi * rateMax);

        float vMax = s.SpeedLimit * t.SpeedLimitScale;

        // The game's own keyboard input, blended in as stick-equivalent commands. The mouse never
        // steers while the plugin flies (it looks around instead), so of the game's turn rate only
        // roll (the roll keys) is kept; pitch and yaw there come from the mouse.
        Vector3 gameTurnCockpit = s.AngularLimit > 0 ? qi * (s.GameTurnRate / s.AngularLimit) : Vector3.Zero;
        Vector3 gameTurnCmd = q * new Vector3(0, 0, gameTurnCockpit.Z);
        Vector3 move = Clamp1(q * moveCockpit + s.GameMovement);
        Vector3 turn = Clamp1(q * turnCockpit + gameTurnCmd);

        float gLen = s.Gravity.Length();
        _altIntegralUsed = false;
        if (translation == TranslationAssist.AltitudeHold && gLen > 0.05f)
        {
            // Newtonian across the gravity direction; along it, stick = fraction of top vertical speed
            // (0 = hold altitude above sea level) and gravity is countered.
            Vector3 down = s.Gravity / gLen;
            Vector3 newton = Sample(move, s.ThrustPositive, s.ThrustNegative) * t.ThrustAuthority;
            // Only the up/down input sets the climb rate; forward/lateral thrust never changes altitude.
            Vector3 cockpitUp = q * Vector3.UnitY;
            float upCmd = Math.Clamp(moveCockpit.Y + Vector3.Dot(s.GameMovement, cockpitUp), -1f, 1f);
            float vTargetDown = upCmd * t.VerticalSpeedScale * vMax * Vector3.Dot(cockpitUp, down);
            float vDown = Vector3.Dot(s.Velocity, down);
            // Integral term: with the game's dampeners off, the ship sank at a steady ~16 m/s although
            // the proportional term asked for enough thrust (2026-12-04; the game's gravity handling
            // differs with dampeners off, root cause not found yet). The integral builds the missing
            // thrust until the vertical speed error is gone. Clamped to 3 g, bled off when leaving.
            float err = vTargetDown - vDown;
            _altIntegral = Math.Clamp(_altIntegral + err * t.VelocityGain * 0.6f * Dt, -3f * 9.81f, 3f * 9.81f);
            _altIntegralUsed = true;
            float fDown = (err * t.VelocityGain + _altIntegral) * s.Mass + gLen * s.Mass * -t.GravityCompensation;
            Vector3 force = newton - down * Vector3.Dot(newton, down) + down * fDown;
            o.Force = ClampThrust(force, s.ThrustPositive * t.ThrustAuthority, s.ThrustNegative * t.ThrustAuthority);
        }
        else if (translation != TranslationAssist.Full)
        {
            // Newtonian translation: thrust straight from the stick.
            o.Force = Sample(move, s.ThrustPositive, s.ThrustNegative) * t.ThrustAuthority;
        }
        else
        {
            // Assisted translation: stick = fraction of top speed on that axis.
            Vector3 scaleCockpit = new(t.LateralSpeedScale, t.VerticalSpeedScale, moveCockpit.Z < 0 ? t.ForwardSpeedScale : t.BackwardSpeedScale);
            Vector3 vTarget = q * Mul(moveCockpit, scaleCockpit) * vMax + s.GameMovement * vMax;
            Vector3 a = (vTarget - s.Velocity) * t.VelocityGain;
            Vector3 force = a * s.Mass - s.Gravity * (s.Mass * t.GravityCompensation);
            o.Force = ClampThrust(force, s.ThrustPositive * t.ThrustAuthority, s.ThrustNegative * t.ThrustAuthority);
        }
        if (!_altIntegralUsed) _altIntegral = 0;
        o.Force += s.ThrustOverride;

        if (!rotationAssist)
        {
            // Newtonian rotation: torque straight from the stick.
            o.AngularImpulse = Mul(turn, torqueCap) * Dt;
        }
        else
        {
            // Assisted rotation: stick = fraction of the ship's top turn rate on that axis.
            Vector3 wTarget = Mul(turn, rateMax);
            float k = Math.Min(1f, t.RotationGain * Dt);
            Vector3 dw = (wTarget - s.AngularVelocity) * k;
            Vector3 impulse = Mul(dw, s.Inertia);
            Vector3 cap = torqueCap * Dt;
            o.AngularImpulse = new(Math.Clamp(impulse.X, -cap.X, cap.X), Math.Clamp(impulse.Y, -cap.Y, cap.Y), Math.Clamp(impulse.Z, -cap.Z, cap.Z));
        }

        o.ThrustFraction = new Vector3(
            Frac(o.Force.X, s.ThrustPositive.X, s.ThrustNegative.X),
            Frac(o.Force.Y, s.ThrustPositive.Y, s.ThrustNegative.Y),
            Frac(o.Force.Z, s.ThrustPositive.Z, s.ThrustNegative.Z));
        return o;
    }

    private static float Div(float a, float b) => b > 1e-3f ? a / b : 0f;
    private static Vector3 Abs(Vector3 v) => new(MathF.Abs(v.X), MathF.Abs(v.Y), MathF.Abs(v.Z));
    private static Vector3 Mul(Vector3 a, Vector3 b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);
    private static Vector3 Min(Vector3 v, float m) => new(Math.Min(v.X, m), Math.Min(v.Y, m), Math.Min(v.Z, m));
    private static Vector3 Clamp1(Vector3 v) => new(Math.Clamp(v.X, -1f, 1f), Math.Clamp(v.Y, -1f, 1f), Math.Clamp(v.Z, -1f, 1f));

    private static Vector3 Sample(Vector3 dir, Vector3 pos, Vector3 neg) =>
        new(dir.X * (dir.X >= 0 ? pos.X : neg.X), dir.Y * (dir.Y >= 0 ? pos.Y : neg.Y), dir.Z * (dir.Z >= 0 ? pos.Z : neg.Z));

    private static Vector3 ClampThrust(Vector3 f, Vector3 pos, Vector3 neg) =>
        new(Math.Clamp(f.X, -neg.X, pos.X), Math.Clamp(f.Y, -neg.Y, pos.Y), Math.Clamp(f.Z, -neg.Z, pos.Z));

    private static float Frac(float f, float pos, float neg)
    {
        float cap = f >= 0 ? pos : neg;
        return cap > 1e-3f ? Math.Clamp(f / cap, -1f, 1f) : 0f;
    }
}
