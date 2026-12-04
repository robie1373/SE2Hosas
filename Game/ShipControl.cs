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
using Keen.Game2.Client.GameSystems.CameraSystems.Modes;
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
        Controls.CenterViewRequested = false;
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
        if (!Controls.Active) return true;   // vanilla flight: Z is the game's own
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

    private static Quaternion? _prevGridQ;                  // client frame thread only
    private static Quaternion _look = Quaternion.Identity;  // client frame thread only: mouse-look offset from the nose, ship-local

    /// <summary>
    /// Postfix on CockpitInputHandlerComponent.ComputeReticlePositioning (client, every frame, only in
    /// the cockpit's target-based gyro mode). In vanilla the mouse moves TargetControlData.TargetOrientation,
    /// the camera springs toward it and the gyros chase it. While the plugin flies the gyros ignore it
    /// (GyroTargetPrefix), so the mouse only looks around: the look is kept as an offset from the ship,
    /// so the view turns with the ship, and the aim indicator is drawn on the nose.
    /// Plugin stopping (no controller): during the hand-over, park the target on the nose so the game's
    /// gyros take over with nothing to chase; after that everything is vanilla.
    /// </summary>
    public static void ReticlePostfix(object __instance)
    {
        bool active = Controls.Active;
        bool flying = Flying();      // also keeps the hand-over clock fresh while active, even before the server pairs
        if (!active)
        {
            _prevGridQ = null;
            if (!flying) return;     // vanilla
        }
        if (ObservedBlock?.GetValue(__instance) is not CubeBlockComponent block) return;
        var grid = block.Grid;
        if (!grid.Data.TryGet<TargetControlData>(out var data)) return;
        Quaternion gridQ = grid.Data.GetWorldTransform().Orientation;

        if (!active || _prevGridQ is not Quaternion prev || Controls.CenterViewRequested)
        {
            _look = Quaternion.Identity;   // just seated, handing over, or CenterView
            Controls.CenterViewRequested = false;
        }
        else
        {
            // Last frame TargetOrientation was left at prev * _look; vanilla has since applied this
            // frame's mouse input to it. Read the new look back as an offset from the ship.
            _look = Quaternion.Normalize(Quaternion.Inverse(prev) * data.TargetOrientation);
        }
        _prevGridQ = active ? gridQ : null;

        // The camera aims along TargetOrientation; the indicator is drawn at ControlInputVector.
        Vector3D cockpitPos = block.Data.GetWorldTransform().Position;
        float dist = data.LastDistance > 1f ? data.LastDistance : 1000f;
        ThirdPersonLook(block, active);
        data.TargetOrientation = gridQ * _look;
        data.ControlInputVector = cockpitPos + (Vector3D)((gridQ * data.RelativeCockpitOrientation).GetForward() * dist);
        grid.Data.Set(data);
    }

    private static Vector2 _tpLast = new(float.NaN, float.NaN);

    /// <summary>
    /// Third person: the game's ThirdPersonCameraComponent only re-aims while the ship moves, so with
    /// the ship still the mouse look wouldn't show. Orbit the camera by the look angle instead
    /// (target-based gyro mode rests at 0,0, and ships carry no LookOffsetData to override it).
    /// First person needs nothing: the cockpit writes the camera's RotationData from the look.
    /// </summary>
    private static void ThirdPersonLook(CubeBlockComponent block, bool active)
    {
        var session = block.Entity.GetSession();
        ThirdPersonCameraComponent? cam = null;
        foreach (var e in session.GetEntitiesOfType<ThirdPersonCameraComponent>()) { cam = e.Get<ThirdPersonCameraComponent>(); break; }
        if (cam == null) { _tpLast = new(float.NaN, float.NaN); return; }
        Vector3 f = active ? _look.GetForward() : Vector3.Forward;
        float yaw = MathHelper.ToDegrees(MathF.Atan2(f.X, -f.Z)) * ThirdPersonYawSign;
        float pitch = Math.Clamp(MathHelper.ToDegrees(MathF.Asin(Math.Clamp(f.Y, -1f, 1f))) * ThirdPersonPitchSign, -85f, 80f);
        if (MathF.Abs(yaw - _tpLast.X) < 0.01f && MathF.Abs(pitch - _tpLast.Y) < 0.01f) return;
        _tpLast = new(yaw, pitch);
        cam.ForceRotation(new Vector3(yaw, pitch, 0f), instant: true);
    }
    // Same sign conventions as the first-person camera's RotationData (verified in game).
    private const float ThirdPersonYawSign = 1f, ThirdPersonPitchSign = 1f;

    private static long _lastActiveMs;
    /// <summary>When the plugin stops flying (controller unplugged), it keeps control this long so the
    /// client can park the aim target on the nose before the game's gyros take over.</summary>
    private const long HandoverMs = 500;

    /// <summary>The flight model flies the piloted ship: the plugin is active, or was a moment ago (hand-over).</summary>
    private static bool Flying()
    {
        long now = Environment.TickCount64;
        if (Controls.Active) { _lastActiveMs = now; return true; }
        return now - _lastActiveMs < HandoverMs;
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
        return t != null && t.Server == e && Flying();
    }

    /// <summary>For hooks that get no entity id: same grid if it sits where the piloted grid was this tick.</summary>
    private static bool IsPilotedAt(in WorldTransform wt, in RigidBodyData body)
    {
        if (_target == null || !Flying()) return false;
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

    /// <summary>Prefix on ComputeTorqueTarget (cockpit's target-orientation mode): we own rotation, ignore the target (the mouse only looks around).</summary>
    public static bool GyroTargetPrefix(DEntity grid, WorldTransform transform, in MaxTorqueData maxTorqueData)
    {
        if (!IsPiloted(grid)) return true;
        _maxTorque = maxTorqueData.MaxTorque;
        _gameTurnRate = Vector3.Zero;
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
        if (_target == null && Controls.Active) TryPair(entity, in worldTransform);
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
            Vector3 vc = Quaternion.Inverse(s.CockpitToGrid) * s.Velocity;   // cockpit frame: -Z forward
            float g = s.Gravity.Length();
            Vector3 gc = Quaternion.Inverse(s.CockpitToGrid) * s.Gravity;
            Controls.Ship = new Telemetry
            {
                Piloting = true, Speed = s.Velocity.Length(), AngularSpeed = s.AngularVelocity.Length(), Mass = s.Mass,
                Gravity = __state.Length(), MaxTorque = _maxTorque,
                Thrust = $"+{Fmt(s.ThrustPositive)} / -{Fmt(s.ThrustNegative)}", Force = Fmt(o.Force),
                SpeedLimit = s.SpeedLimit, AngularLimit = s.AngularLimit,
                Accel = $"fwd {Div(s.ThrustNegative.Z, s.Mass):0.0} · back {Div(s.ThrustPositive.Z, s.Mass):0.0} · right {Div(s.ThrustPositive.X, s.Mass):0.0} · up {Div(s.ThrustPositive.Y, s.Mass):0.0} m/s²",
                TurnAccel = $"pitch {o.TurnAccel.X:0.00} · yaw {o.TurnAccel.Y:0.00} · roll {o.TurnAccel.Z:0.00} rad/s²",
                TurnRateMax = $"pitch {o.TurnRateMax.X:0.00} · yaw {o.TurnRateMax.Y:0.00} · roll {o.TurnRateMax.Z:0.00} rad/s",
                VelForward = -vc.Z, VelRight = vc.X, VelUp = vc.Y,
                Climb = g > 0.05f ? -Vector3.Dot(s.Velocity, s.Gravity) / g : float.NaN,
                DownForward = g > 0.05f ? -gc.Z / g : 0, DownRight = g > 0.05f ? gc.X / g : 0, DownUp = g > 0.05f ? gc.Y / g : 0,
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
        if ((_target == null || !Controls.Active) && Controls.Ship.Piloting) Controls.Ship = new Telemetry();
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
