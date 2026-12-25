using UnityEditor;

namespace YanK.Yasp.Editor
{
    // Which components draw themselves in the Scene view.
    internal enum SceneDisplay
    {
        // Saved as numbers, so those never change.
        Selected = 0,
        All = 1,
        None = 2
    }

    // Choices of the person at this computer, for all projects.
    internal static class UserOptions
    {
        private const string kShowSetupHints = "YanK.Yasp.ShowSetupHints";
        private const string kSceneDisplay = "YanK.Yasp.SceneDisplay";

        public static bool ShowSetupHints
        {
            get => EditorPrefs.GetBool(kShowSetupHints, true);
            set => EditorPrefs.SetBool(kShowSetupHints, value);
        }

        public static SceneDisplay SceneDisplay
        {
            get => (SceneDisplay)EditorPrefs.GetInt(kSceneDisplay);
            set
            {
                EditorPrefs.SetInt(kSceneDisplay, (int)value);
                SceneView.RepaintAll();
            }
        }
    }
}
