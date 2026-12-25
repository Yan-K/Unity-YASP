using System.Linq;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The settings of the project. The file doesn't exist until someone changes a setting. It is one of the Preloaded Assets, so
    // that it is in builds without being used in a scene.
    internal static class SettingsFile
    {
        public const string DefaultPath = "Assets/YASP Settings.asset";

        // Null: the project uses the defaults. The file can have been moved.
        public static YaspSettings Find() => PlayerSettings.GetPreloadedAssets().OfType<YaspSettings>().FirstOrDefault(settings => settings != null);

        // For settings that aren't in a file yet.
        public static void Save(YaspSettings settings)
        {
            // Unity refuses to save objects with other flags.
            settings.hideFlags = HideFlags.None;
            AssetDatabase.CreateAsset(settings, AssetDatabase.GenerateUniqueAssetPath(DefaultPath));
            PlayerSettings.SetPreloadedAssets(PlayerSettings.GetPreloadedAssets().Append(settings).ToArray());
        }
    }
}
