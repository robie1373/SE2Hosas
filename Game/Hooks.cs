using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Movement;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using SE2Core;

namespace SE2Hosas.Game;

/// <summary>
/// The plugin's features and every game hook each one needs (see the skill's "Structure that
/// survives game updates"). A missing hook switches its feature off with a log line instead of crashing.
/// </summary>
[FeatureDeclarations]
internal static class Hooks
{
    public static Feature Seat = null!, Flight = null!;

    public static void Declare()
    {
        Seat = Feature.Define("Know which ship you're flying", f =>
        {
            f.Postfix(typeof(CockpitInputHandlerComponent), "Activate", typeof(ShipControl), nameof(ShipControl.CockpitActivated));
            f.Postfix(typeof(CockpitInputHandlerComponent), "Deactivate", typeof(ShipControl), nameof(ShipControl.CockpitDeactivated));
            ShipControl.ObservedBlock = f.NeedField(typeof(CockpitInputHandlerComponent), "_observedBlock");
            ShipControl.ToggleDampenersMethod = f.NeedMethod(typeof(CockpitInputHandlerComponent), "ToggleDampeners");
            f.Prefix(typeof(CockpitInputHandlerComponent), "ToggleDampeners", typeof(ShipControl), nameof(ShipControl.DampenersPrefix));
        });

        Flight = Feature.Define("Controller flight model (CA on/off)", f =>
        {
            f.Prefix(typeof(ThrustComponent), "ComputeThrust", typeof(ShipControl), nameof(ShipControl.ThrustPrefix));
            f.Postfix(typeof(ThrustComponent), "ComputeThrust", typeof(ShipControl), nameof(ShipControl.ThrustPostfix));
            f.Postfix(typeof(ThrustComponent), "ApplyThrust", typeof(ShipControl), nameof(ShipControl.ApplyPostfix));
            f.Prefix(typeof(GridGyroscopesComponent), "ComputeTorqueAngular", typeof(ShipControl), nameof(ShipControl.GyroAngularPrefix));
            f.Prefix(typeof(GridGyroscopesComponent), "ComputeTorqueTarget", typeof(ShipControl), nameof(ShipControl.GyroTargetPrefix),
                pick: m => m.GetParameters().Length > 0 && m.GetParameters()[0].ParameterType.Name == "DEntity");
            f.Prefix(typeof(GridGyroscopesComponent), "ApplyAngularImpulseAngular", typeof(ShipControl), nameof(ShipControl.GyroApplyPrefix));
            f.Prefix(typeof(GridGyroscopesComponent), "ApplyAngularImpulseTarget", typeof(ShipControl), nameof(ShipControl.GyroApplyPrefix));
        }, Seat);

        Camera = Feature.Define("Mouse looks around while the plugin flies", f =>
        {
            f.Postfix(typeof(CockpitInputHandlerComponent), "ComputeReticlePositioning", typeof(ShipControl), nameof(ShipControl.ReticlePostfix));
        }, Seat, Flight);

        CameraMode = Feature.Define("Controller button toggles 1st/3rd person (the game's V)", f =>
        {
            CameraToggle.ToggleMethod = f.NeedMethod(typeof(CameraSystemComponent), "ToggleCameraView");
            f.Postfix(typeof(CameraSystemComponent), "Init", typeof(CameraToggle), nameof(CameraToggle.Captured));
            f.Postfix(typeof(CameraSystemComponent), "GetNewCamera", typeof(CameraToggle), nameof(CameraToggle.Captured));
        });
    }

    public static Feature Camera = null!;

    public static Feature CameraMode = null!;

    /// <summary>Engine thread, 1 Hz (called by the plugin's pump).</summary>
    public static void Tick()
    {
        Flight.Run(() =>
        {
            ShipControl.Tick();
            ShipControl.ClearTelemetryIfIdle();
        });
    }
}
