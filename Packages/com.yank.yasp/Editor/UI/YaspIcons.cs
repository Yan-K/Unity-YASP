using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The pictures in Editor/Icons, in the purple of YASP. Those with d_ are for the dark theme.
    [NoAutoStaticsCleanup]
    internal static class YaspIcons
    {
        public const string Folder = "Packages/com.yank.yasp/Editor/Icons/";
        public const string Edit = "EditYasp", Grab = "GrabChain", Title = "Yasp";

        private static readonly Dictionary<string, Texture2D> s_icons = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        // For the button of a tool. Its name instead, if the picture isn't there.
        public static GUIContent Content(string icon, string name)
        {
            Texture2D picture = Load(icon, EditorGUIUtility.isProSkin);
            return picture != null ? new GUIContent(picture, name) : new GUIContent(name);
        }

        public static Texture2D Load(string icon, bool isDark)
        {
            string path = $"{Folder}{(isDark ? "d_" : "")}{icon}.png";
            // Unity can unload it, for example when a scene is opened.
            if (!s_icons.TryGetValue(path, out Texture2D picture) || picture == null)
                s_icons[path] = picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            return picture;
        }
    }
}
