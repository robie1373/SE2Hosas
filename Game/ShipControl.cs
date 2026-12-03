using System.Reflection;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Systems;
using Keen.VRage.Library.Utils;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;
using Keen.Game2.Simulation.GameSystems.Movement;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.GameSystems.AdminTools;
using Keen.VRage.Voxels.Components;
using SE2Core;
using SE2Hosas.Flight;

namespace SE2Hosas.Game;

/// <summary>
/// Owns the piloted ship's flight. Client side: notices when the local player sits in / leaves a
/// cockpit. Engine thread (1 Hz): finds the server copy of that ship (single player runs a client
/// and a server copy of every grid; movement is simulated on the server copy). Physics hooks
/// (server, every tick): replace that one grid's thrust and gyro output with the flight model's.
/// Every other grid is untouched.
/// </summary>
internal static class ShipControl
{
    private sealed class Target
    {
        public required DEntity Server;
        public required Quaternion CockpitToGrid;
    }

    // Client side (written on the client/engine thread).
    private static CubeGridComponent? _clientGrid;
    private static Quaternion _cockpitToGrid = Quaternion.Identity;
    // Server side, read by physics hooks. Immutable holder -> no torn reads.
    private static volatile Target? _target;

    // Per-tick values passed between hooks of the same grid (physics thread).
    private static float _maxTorque;
    private static Vector3 _gameTurnRate;
    private static Vector3D _serverPos;
    private static bool _havePending;
    private static FlightOutput _pending;
    private static int _telemetryCounter;
    private static bool _firstThrust, _firstGyro, _firstApply;

    public static FieldInfo? ObservedBlock;

    // ---------------------------------------------------------------- cockpit (client)

    public static MethodBase? ToggleDampenersMethod;
    private static object? _handler;
    private static bool _subscribed;

    public static void CockpitActivated(object __instance)
    {
        if (ObservedBlock?.GetValue(__instance) is not CubeBlockComponent block) return;
        _handler = __instance;
        if (!_subscribed)
        {
            _subscribed = true;
            Controls.ToggleDampenersRequested += PressGameDampenerToggle;
            Controls.TeleportRequested += TeleportToNearestPlanet;
        }
        _clientGrid = block.Grid;
        _cockpitToGrid = block.Data.GetRelativeTransform().Orientation;
        _target = null;
        Log.Write($"Seated: grid '{block.Grid.DisplayName}', cockpit orientation {_cockpitToGrid}");
    }

    public static void CockpitDeactivated()
    {
        if (_clientGrid != null) Log.Write("Left the cockpit.");
        _clientGrid = null;
        _handler = null;
        _target = null;
        _prevGridQ = null;
    }

    /// <summary>The CA (computer assist) button presses the game's own dampener toggle (so the vanilla HUD shows it). Any thread.</summary>
    private static void PressGameDampenerToggle()
    {
        var h = _handler;
        var m = ToggleDampenersMethod;
        if (h == null || m == null) { Log.Write("CA toggle ignored: not seated."); return; }
        Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
        {
            try
            {
                var ps = m.GetParameters();
                var args = ps.Select(p => p.ParameterType == typeof(bool) ? (object)true : Activator.CreateInstance(p.ParameterType)!).ToArray();
                m.Invoke(h, args);
            }
            catch (Exception ex) { Log.Write($"Dampener toggle failed: {ex.Message}"); }
        });
    }

    /// <summary>
    /// Dev aid (any thread): drop the piloted ship TeleportAltitude metres above the nearest planet's
    /// highest hills, straight "above" where it is now, nose level with the horizon. Uses the game's
    /// own admin teleport (as its debug screens do); the physics hook zeroes motion when it sees the jump.
    /// </summary>
    private static void TeleportToNearestPlanet()
    {
        var grid = _clientGrid;
        var session = Sessions.Client;
        if (grid == null || session == null) { Log.Write("Teleport ignored: not seated."); return; }
        float altitude = Controls.Tuning.TeleportAltitude;
        Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
        {
            try
            {
                var wt = grid.Data.GetWorldTransform();
                Entity? best = null;
                double bestD = double.MaxValue;
                foreach (var p in session.GetEntitiesOfType<VoxelPlanetComponent>())
                {
                    var pp = p.Data.GetWorldTransform().Position;
                    double d = Vector3D.DistanceSquared(in pp, in wt.Position);
                    if (d < bestD) { bestD = d; best = p; }
                }
                if (best == null) { Log.Write("Teleport: no planet in this world."); return; }
                var planet = best.Get<VoxelPlanetComponent>();
                Vector3D center = best.Data.GetWorldTransform().Position;
                Vector3D offset = wt.Position - center;
                double len = offset.Length();
                Vector3D upD = len > 1 ? offset / len : new Vector3D(0, 1, 0);
                Vector3 up = (Vector3)upD;
                double r = planet.RadiusWithMaxHills + altitude;
                Vector3 fwd = wt.Orientation.GetForward();
                fwd -= up * Vector3.Dot(fwd, up);
                if (fwd.LengthSquared() < 1e-4f) fwd = Vector3.CalculatePerpendicularVector(up);
                fwd = fwd.GetNormalized();
                var target = new WorldTransform(center + upD * r, Quaternion.CreateFromForwardUp(fwd, up));
                EntityAdmin.TeleportEntity(grid.Entity, target).SkipWait();
                Log.Write($"Teleport: '{grid.DisplayName}' to {altitude:0} m above the hills of the nearest planet (radius {planet.Radius:0} m, {Math.Sqrt(bestD) / 1000:0} km away).");
            }
            catch (Exception ex) { Log.Write($"Teleport failed: {ex.Message}"); }
        });
    }
    private static volatile bool _clearMotion;
    private static Vector3D? _lastThrustPos;   // physics thread; reset whenever the pairing changes

    /// <summary>
    /// Prefix on the cockpit's own ToggleDampeners (Z, once per press). Shift held: ignore it, so
    /// Shift+Z only toggles rotation assist. In the altitude-hold stage: swallow it and step to fully
    /// off ourselves (the game's dampeners are already off, so the next press turns them back on).
    /// </summary>
    public static bool DampenersPrefix()
    {
        if (SE2Hosas.Input.InputDevices.ShiftHeld()) return false;
        return !Controls.StepPastAltitudeHold();
    }

    private sealed class ClientInfo
    {
        public required Vector3D Position;
        public required Vector3 Velocity;
        public required long TimeMs;
        public required Quaternion CockpitToGrid;
    }
    private static volatile ClientInfo? _client;

    /// <summary>
    /// Engine thread, 1 Hz: publish where the client copy of the piloted grid is. The server copy is
    /// paired from inside the server's own thrust job (<see cref="TryPair"/>), so the server scene
    /// is never read from this thread.
    /// </summary>
    public static void Tick()
    {
        ReadLimits();
        var grid = _clientGrid;
        if (grid == null || Sessions.Client == null) { _clientGrid = null; _client = null; _target = null; return; }
        try
        {
            var pos = grid.Data.GetWorldTransform().Position;
            var vel = grid.Data.Get<RigidBodyData>().LinearVelocity;
            _client = new ClientInfo { Position = pos, Velocity = vel, TimeMs = Environment.TickCount64, CockpitToGrid = _cockpitToGrid };
            // Paired grid drifted far from where the player is: pair again.
            if (_target != null && (_serverPos - pos).Length() > 100 + vel.Length())
            {
                Log.Write("Server copy no longer matches the piloted grid; re-pairing.");
                _target = null;
            }
        }
        catch (Exception ex)
        {
            Log.Write($"Piloted grid unavailable ({ex.Message}); waiting for the next cockpit.");
            _clientGrid = null; _client = null; _target = null;
        }
    }

    // ---------------------------------------------------------------- camera (client)

    private sealed class MouseTurn { public required Vector3 Fraction; public required long TimeMs; }
    private static volatile MouseTurn? _mouseTurn;
    private static Quaternion? _prevGridQ;   // client frame thread only

    /// <summary>
    /// Postfix on CockpitInputHandlerComponent.ComputeReticlePositioning (client, every frame, only in
    /// the cockpit's target-based gyro mode). The mouse moves TargetControlData.TargetOrientation
    /// (the aim indicator) and the 3rd-person camera springs toward it. Vanilla-style chase: the
    /// indicator stays where the mouse put it (clamped to MouseMaxAngle off the nose) and the ship
    /// turns toward it, at a rate proportional to how far away it is, so it slows as it lines up.
    /// While the stick is turning the ship, the indicator is carried along so the two don't fight.
    /// Free cam: leave it alone, so the camera stays world-fixed and the mouse orbits it.
    /// </summary>
    public static void ReticlePostfix(object __instance)
    {
        if (!Controls.Tuning.Enabled) return;
        if (Controls.FreeCam) { _prevGridQ = null; _mouseTurn = null; return; }
        if (ObservedBlock?.GetValue(__instance) is not CubeBlockComponent block) return;
        var grid = block.Grid;
        if (!grid.Data.TryGet<TargetControlData>(out var data)) return;
        var tuning = Controls.Tuning;
        Quaternion gridQ = grid.Data.GetWorldTransform().Orientation;
        Quaternion target;

        if (_prevGridQ is not Quaternion prev) target = gridQ;                                // just seated / back from free cam: recentre
        else
        {
            // Vanilla just moved TargetOrientation (which we left on the ship last frame) by this
            // frame's mouse input: that difference is the mouse delta. Apply it to our own aim.
            Quaternion mouseDelta = Quaternion.Inverse(prev) * data.TargetOrientation;
            target = Quaternion.Normalize(_aim * mouseDelta);
            // Stick turning: the stick has the ship, so the indicator sits on the reticle (out of sight).
            if (StickTurning()) target = gridQ;
        }
        _prevGridQ = gridQ;

        // Indicator offset from the nose, in grid space.
        Quaternion offset = Quaternion.Inverse(gridQ) * target;
        if (offset.W < 0) offset = new Quaternion(-offset.X, -offset.Y, -offset.Z, -offset.W);
        var xyz = new Vector3(offset.X, offset.Y, offset.Z);
        float sinHalf = xyz.Length();
        Vector3 axis = sinHalf > 1e-6f ? xyz / sinHalf : Vector3.Zero;
        float angle = 2f * MathF.Atan2(sinHalf, offset.W);
        const float deg = MathF.PI / 180f;
        float maxAngle = Math.Max(1f, tuning.MouseMaxAngle) * deg;
        if (angle > maxAngle && sinHalf > 1e-6f)
        {
            angle = maxAngle;
            target = gridQ * Quaternion.CreateFromAxisAngle(axis, angle);
        }
        _aim = target;
        float full = Math.Max(0.5f, tuning.MouseFullTurnAngle) * deg;
        _mouseTurn = new MouseTurn { Fraction = axis * Math.Min(1f, angle / full), TimeMs = Environment.TickCount64 };

        // The camera aims along TargetOrientation: keep it on the ship so the camera follows the
        // ship's reticle. The indicator is drawn at ControlInputVector: put it along our aim.
        Vector3D cockpitPos = block.Data.GetWorldTransform().Position;
        Quaternion aimCockpit = target * data.RelativeCockpitOrientation;
        float dist = data.LastDistance > 1f ? data.LastDistance : 1000f;
        data.TargetOrientation = gridQ;
        data.ControlInputVector = cockpitPos + (Vector3D)(aimCockpit.GetForward() * dist);
        grid.Data.Set(data);
    }

    private static Quaternion _aim = Quaternion.Identity;   // client frame thread only: world orientation of the aim indicator

    private static bool StickTurning()
    {
        var c = Controls.State.Commands;
        return MathF.Abs(c.Pitch) > 0.02f || MathF.Abs(c.Yaw) > 0.02f || MathF.Abs(c.Roll) > 0.02f;
    }

    private static Vector3 CurrentMouseTurn()
    {
        var m = _mouseTurn;
        return m != null && Environment.TickCount64 - m.TimeMs < 100 ? m.Fraction : Vector3.Zero;
    }

    /// <summary>Server thrust job, while unpaired: is this grid where the player's grid is?</summary>
    private static void TryPair(DEntity entity, in WorldTransform wt)
    {
        var c = _client;
        if (c == null) return;
        float age = Math.Min(2f, (Environment.TickCount64 - c.TimeMs) / 1000f);
        Vector3D predicted = c.Position + (Vector3D)(c.Velocity * age);
        double tol = 5 + c.Velocity.Length() * 0.25;
        double dist = (wt.Position - predicted).Length();
        if (dist > tol) return;
        _target = new Target { Server = entity, CockpitToGrid = c.CockpitToGrid };
        _serverPos = wt.Position;
        _lastThrustPos = null;
        Log.Write($"Flying server grid {entity} ({dist:0.00} m from client copy).");
    }

    private static bool IsPiloted(DEntity e)
    {
        var t = _target;
        return t != null && t.Server == e && Controls.Tuning.Enabled;
    }

    /// <summary>For hooks that get no entity id: same grid if it sits where the piloted grid was this tick.</summary>
    private static bool IsPilotedAt(in WorldTransform wt, in RigidBodyData body)
    {
        if (_target == null || !Controls.Tuning.Enabled) return false;
        double tol = 0.25 + body.LinearVelocity.Length() * (2.0 / 60.0);
        return (wt.Position - _serverPos).LengthSquared() < tol * tol;
    }

    // ---------------------------------------------------------------- gyros (server)

    /// <summary>Prefix on GridGyroscopesComponent.ComputeTorqueAngular: remember the game's turn request, skip vanilla gyros for our grid.</summary>
    public static bool GyroAngularPrefix(DEntity grid, WorldTransform transform, AngularControlData angularData, in MaxTorqueData maxTorqueData)
    {
        if (!IsPiloted(grid)) return true;
        _maxTorque = maxTorqueData.MaxTorque;
        _gameTurnRate = angularData.TargetAngularVelocity;
        _serverPos = transform.Position;
        Controls.GyroMode = "Angular";
        if (!_firstGyro) { _firstGyro = true; Log.Write($"Gyro hook live (max torque {_maxTorque:0} N·m)."); }
        return false;
    }

    /// <summary>Prefix on ComputeTorqueTarget (cockpit's target-orientation mode): we own rotation, ignore the target.</summary>
    public static bool GyroTargetPrefix(DEntity grid, WorldTransform transform, in MaxTorqueData maxTorqueData)
    {
        if (!IsPiloted(grid)) return true;
        _maxTorque = maxTorqueData.MaxTorque;
        _gameTurnRate = Vector3.Zero;   // mouse steering arrives as ShipState.MouseTurn (ReticlePostfix)
        _serverPos = transform.Position;
        Controls.GyroMode = "Target-based";
        if (!_firstGyro) { _firstGyro = true; Log.Write($"Gyro hook live, target mode (max torque {_maxTorque:0} N·m)."); }
        return false;
    }

    /// <summary>Prefix on ApplyAngularImpulseAngular/Target: don't apply a stale vanilla gyro impulse to our grid.</summary>
    public static bool GyroApplyPrefix(in WorldTransform worldTransform, Writable<RigidBodyData> body)
        => !IsPilotedAt(in worldTransform, body.Value);

    // ---------------------------------------------------------------- thrust (server)

    /// <summary>Prefix on ThrustComponent.ComputeThrust: remember gravity before vanilla hover edits it.</summary>
    public static void ThrustPrefix(DEntity entity, Optional<CustomGravity> gravityData, out Vector3 __state)
    {
        __state = gravityData.HasValue ? gravityData.Value.Value : Vector3.Zero;
    }

    /// <summary>Postfix on ThrustComponent.ComputeThrust: replace the piloted grid's thrust with the flight model's.</summary>
    public static void ThrustPostfix(DEntity entity, in MaxThrustData thrustData, Optional<OverriddenThrustData> overrideThrustData,
        in WorldTransform worldTransform, in RigidBodyData rigidBodyData,
        in ControlData controlData, in RigidBodyMassProperties massData, Optional<DampeningData> dampeningData, Optional<SoftSpeedLimitData> speedLimit,
        EntityData<ActiveThrustData> activeThrustData,
        Writable<VoluntaryThrustData> voluntaryThrustData, Optional<CustomGravity> gravityData, Vector3 __state)
    {
        if (_target == null && Controls.Tuning.Enabled) TryPair(entity, in worldTransform);
        if (!IsPiloted(entity)) return;
        var target = _target!;
        var control = Controls.State;
        var tuning = Controls.Tuning;

        // Undo vanilla's "hover by editing gravity": the flight model handles gravity itself.
        if (gravityData.HasValue) gravityData.Value.Value = __state;

        // Moment of inertia about each grid axis: the impulse needed for 1 rad/s about that axis.
        Vector3 ux = Vector3.UnitX, uy = Vector3.UnitY, uz = Vector3.UnitZ;
        var inertia = new Vector3(
            massData.LocalAngularVelocityToAngularImpulseLocal(in ux).Length(),
            massData.LocalAngularVelocityToAngularImpulseLocal(in uy).Length(),
            massData.LocalAngularVelocityToAngularImpulseLocal(in uz).Length());

        var s = new ShipState
        {
            Velocity = WorldTransform.TransformDirectionInv(rigidBodyData.LinearVelocity, worldTransform),
            AngularVelocity = WorldTransform.TransformDirectionInv(rigidBodyData.AngularVelocity, worldTransform),
            Mass = massData.Mass,
            Inertia = inertia,
            ThrustPositive = thrustData.Regular.Positive,
            ThrustNegative = thrustData.Regular.Negative,
            MaxTorque = _maxTorque,
            Gravity = WorldTransform.TransformDirectionInv(__state, worldTransform),
            SpeedLimit = speedLimit.HasValue && speedLimit.Value.Speed > 0 ? speedLimit.Value.Speed : (Limits.Linear > 0 ? Limits.Linear : tuning.FallbackSpeedLimit),
            AngularLimit = Limits.Angular > 0 ? Limits.Angular : tuning.FallbackAngularLimit,
            CockpitToGrid = target.CockpitToGrid,
            GameMovement = controlData.Movement,
            GameTurnRate = _gameTurnRate,
            ThrustOverride = overrideThrustData.HasValue ? overrideThrustData.Value.DirectionalThrust : Vector3.Zero,
            MouseTurn = Controls.GyroMode == "Target-based" ? CurrentMouseTurn() : Vector3.Zero,
        };
        Controls.ReportDampeners(dampeningData.HasValue, __state.LengthSquared() > 0.05f * 0.05f);
        var o = FlightModel.Compute(in s, control.Commands, control.Throttle, Controls.Translation, Controls.RotationAssist, tuning);

        Vector3 perFrame = o.Force * FlightModel.Dt;
        if (activeThrustData.IsPresentOn(entity)) activeThrustData.GetWritePtr(entity).ComputedThrustPerFrame = perFrame;
        else activeThrustData.WriteTo(entity, new ActiveThrustData { ComputedThrustPerFrame = perFrame });
        if (voluntaryThrustData.Value.VoluntaryThrust != o.ThrustFraction)
            voluntaryThrustData.WritableValue.VoluntaryThrust = o.ThrustFraction;

        _pending = o;
        _havePending = true;
        // A jump of over a kilometre in one tick is a teleport: arrive at rest.
        if (_lastThrustPos is Vector3D last && (worldTransform.Position - last).LengthSquared() > 1000.0 * 1000.0) _clearMotion = true;
        _lastThrustPos = worldTransform.Position;
        _serverPos = worldTransform.Position;

        if (!_firstThrust) { _firstThrust = true; Log.Write($"Thrust hook live: mass {s.Mass:0} kg, thrust +{s.ThrustPositive} / -{s.ThrustNegative} N."); }
        if (++_telemetryCounter >= 6)
        {
            _telemetryCounter = 0;
            Controls.Ship = new Telemetry
            {
                Piloting = true, Speed = s.Velocity.Length(), AngularSpeed = s.AngularVelocity.Length(), Mass = s.Mass,
                Gravity = __state.Length(), MaxTorque = _maxTorque,
                Thrust = $"+{Fmt(s.ThrustPositive)} / -{Fmt(s.ThrustNegative)}", Force = Fmt(o.Force),
                SpeedLimit = s.SpeedLimit, AngularLimit = s.AngularLimit,
                Accel = $"fwd {Div(s.ThrustNegative.Z, s.Mass):0.0} · back {Div(s.ThrustPositive.Z, s.Mass):0.0} · right {Div(s.ThrustPositive.X, s.Mass):0.0} · up {Div(s.ThrustPositive.Y, s.Mass):0.0} m/s²",
                TurnAccel = $"pitch {o.TurnAccel.X:0.00} · yaw {o.TurnAccel.Y:0.00} · roll {o.TurnAccel.Z:0.00} rad/s²",
                TurnRateMax = $"pitch {o.TurnRateMax.X:0.00} · yaw {o.TurnRateMax.Y:0.00} · roll {o.TurnRateMax.Z:0.00} rad/s",
            };
        }
    }

    /// <summary>Postfix on ThrustComponent.ApplyThrust: apply the flight model's rotation to the piloted grid.</summary>
    public static void ApplyPostfix(in WorldTransform transform, in RigidBodyMassProperties massProperties, ref RigidBodyData body)
    {
        if (!_havePending || !IsPilotedAt(in transform, in body)) return;
        _havePending = false;
        if (_clearMotion)
        {
            _clearMotion = false;
            body.LinearVelocity = Vector3.Zero;
            body.AngularVelocity = Vector3.Zero;
            return;
        }
        Vector3 impulse = _pending.AngularImpulse;
        if (impulse == Vector3.Zero) return;
        body.ApplyAngularImpulseLocal(in massProperties, in transform, in impulse);
        if (!_firstApply) { _firstApply = true; Log.Write("Rotation hook live."); }
    }

    public static void ClearTelemetryIfIdle()
    {
        if (_target == null && Controls.Ship.Piloting) Controls.Ship = new Telemetry();
    }

    private static string Fmt(Vector3 v) => $"({v.X:0},{v.Y:0},{v.Z:0})";
    private static float Div(float a, float b) => b > 0 ? a / b : 0;

    private static bool _limitsLogged;
    private static void ReadLimits()
    {
        var session = Sessions.Server ?? Sessions.Client;
        if (session == null) return;
        try
        {
            var p = session.Get<IVelocityLimitProvider>();
            if (p == null) return;
            Limits.Linear = p.LinearVelocityLimit;
            Limits.Angular = p.AngularVelocityLimit;
            if (!_limitsLogged) { _limitsLogged = true; Log.Write($"Game limits: speed {p.LinearVelocityLimit:0.##} m/s, turn {p.AngularVelocityLimit:0.##} rad/s."); }
        }
        catch (Exception ex)
        {
            if (!_limitsLogged) { _limitsLogged = true; Log.Write($"Game limits unavailable ({ex.Message}); using tuning fallbacks."); }
        }
    }

    /// <summary>The game's own speed / turn-rate caps (0 = unknown, use the tuning fallback).</summary>
    public static class Limits
    {
        public static volatile float Linear;
        public static volatile float Angular;
    }
}
