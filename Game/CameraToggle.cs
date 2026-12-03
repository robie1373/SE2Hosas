using System.Reflection;
using Keen.VRage.Core;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2Hosas.Game;

/// <summary>
/// The ToggleCameraMode action presses the game's own first/third-person toggle (V):
/// CameraSystemComponent.ToggleCameraView, a private trigger handler on the client's camera system.
/// The instance is captured when the camera system initialises or picks a new camera.
/// </summary>
internal static class CameraToggle
{
    public static MethodBase? ToggleMethod;
    private static volatile object? _cameraSystem;
    private static bool _subscribed;

    public static void Captured(object __instance)
    {
        _cameraSystem = __instance;
        if (_subscribed) return;
        _subscribed = true;
        Controls.ToggleCameraModeRequested += Press;
        Log.Write("Camera system found: ToggleCameraMode presses the game's camera toggle.");
    }

    /// <summary>Any thread: run the game's toggle on the engine thread.</summary>
    private static void Press()
    {
        var cs = _cameraSystem;
        var m = ToggleMethod;
        if (cs == null || m == null) { Log.Write("Camera toggle ignored: no camera system yet."); return; }
        Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
        {
            try { m.Invoke(cs, null); }
            catch (Exception ex) { Log.Write($"Camera toggle failed: {ex.InnerException?.Message ?? ex.Message}"); }
        });
    }
}
