using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Client.UI.Library;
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

        // Public API only (GameInputProcessorComponent.Hold/Release); checked at compile time and by
        // the core's reference check, so nothing to resolve here.
        GameActions = Feature.Define("Controller buttons press any game control (Game:<action> bindings)", _ => GameInput.Start());

        // Reads the flight hook's telemetry; draws on the game's Avalonia overlay layer (public API).
        // Started from Tick once the game's main window exists (see VelocityHud.TryStart).
        Hud = Feature.Define("Velocity HUD", _ => { }, Flight);

        Menus = Feature.Define("Sticks and plugin buttons pause while a game menu is open", f =>
        {
            MenuBlocking.PossibleField = f.NeedField(typeof(Keen.VRage.Input.GameInputProcessorComponent), "_possibleActions");
            f.Postfix(typeof(Keen.VRage.Input.GameInputProcessorComponent), "ProcessContextChanges", typeof(MenuBlocking), nameof(MenuBlocking.Postfix));
        });

        SettingsPage = Feature.Define("In-game controller settings page (test)", f =>
        {
            f.Postfix(typeof(SharedUIComponent), "ConfigureSession", typeof(ControllerSettingsScreen), nameof(ControllerSettingsScreen.Captured));
        });
    }

    public static Feature GameActions = null!, SettingsPage = null!, Menus = null!, Hud = null!;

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
        Hud.Run(VelocityHud.TryStart);
    }
}
