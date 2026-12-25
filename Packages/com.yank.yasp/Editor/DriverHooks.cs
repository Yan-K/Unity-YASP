using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // What the driver can't do for itself in the editor.
    internal static class DriverHooks
    {
        [InitializeOnLoadMethod]
        private static void Listen()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredPlayMode) UseProjectSettings();
                // Static state survives when domain reload is off.
                if (change == PlayModeStateChange.EnteredEditMode) Stop();
            };
            EditorApplication.projectChanged += UpdateWhilePlaying;
            EditorApplication.update += CheckLoop;
            // Scripts can be compiled again while the scene plays.
            UpdateWhilePlaying();
        }

        // Before the first component is enabled, so that the first frame already has them.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void UseProjectSettings() => YaspSimulation.StartDriver().Settings = SettingsFile.Find();

        // The settings can be created or deleted at any time.
        private static void UpdateWhilePlaying()
        {
            if (EditorApplication.isPlaying) UseProjectSettings();
        }

        // The driver does this when something is rendered, but the Game view can be hidden while the Scene view shows the bones.
        private static void CheckLoop()
        {
            if (EditorApplication.isPlaying && YaspSimulation.Driver is SimulationDriver driver) driver.CheckLoop();
        }

        // Native memory isn't freed by itself.
        private static void Stop() => YaspSimulation.ReplaceDriver(null);
    }
}
