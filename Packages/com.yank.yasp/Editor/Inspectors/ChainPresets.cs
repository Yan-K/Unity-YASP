using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Applying a preset copies its settings. Chains and presets stay independent. Presets have no Radius, so that stays with each chain,
    // the same as with YaspPreset.ApplyTo.
    internal static class ChainPresets
    {
        // Those that come with YASP: Hair, Tail, Skirt and Ears.
        public const string BuiltInFolder = "Packages/com.yank.yasp/Presets/";

        public static void ShowMenu(Rect button, SerializedObject chains) =>
            ListScope.Menu(Choices(preset => Apply(preset, chains), chains.isEditingMultipleObjects ? (Action)null : () => AskWhereToSave(chains))).DropDown(button);

        // Those that come with YASP, those of the project, and Save as New Preset, with lines between them. Save: null while it can't.
        public static List<MenuChoice> Choices(Action<YaspPreset> apply, Action save)
        {
            YaspPreset[] all = AssetDatabase.FindAssets("t:" + nameof(YaspPreset))
                .Select(guid => AssetDatabase.LoadAssetAtPath<YaspPreset>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(preset => preset != null)
                .OrderBy(preset => preset.name).ThenBy(AssetDatabase.GetAssetPath, StringComparer.Ordinal)
                .ToArray();
            ILookup<bool, YaspPreset> presets = all.ToLookup(preset => AssetDatabase.GetAssetPath(preset).StartsWith(BuiltInFolder, StringComparison.Ordinal));
            // Those of the project say their folder where another one has the same name, also one that comes with YASP.
            string NameOf(YaspPreset preset, bool isBuiltIn)
            {
                if (isBuiltIn || all.Count(other => other.name == preset.name) == 1) return preset.name;
                string path = AssetDatabase.GetAssetPath(preset);
                return UiText.WithPath(preset.name, path.Substring(0, path.LastIndexOf('/')));
            }
            var choices = new List<MenuChoice>();
            foreach (bool isBuiltIn in new[] { true, false })
            {
                foreach (YaspPreset preset in presets[isBuiltIn]) choices.Add(new MenuChoice(NameOf(preset, isBuiltIn), false, () => apply(preset)));
                if (presets[isBuiltIn].Any()) choices.Add(MenuChoice.Line);
            }
            choices.Add(new MenuChoice(UiText.SavePreset, false, save));
            return choices;
        }

        public static void Apply(YaspPreset preset, SerializedObject chains)
        {
            using var source = new SerializedObject(preset);
            Undo.IncrementCurrentGroup();
            chains.Update();
            CopySettings(source, chains);
            if (chains.ApplyModifiedProperties()) Undo.SetCurrentGroupName(UiText.ApplyPreset);
        }

        public static YaspPreset Save(SerializedObject chain, string path)
        {
            // Writes into the file if it is a preset already, as it may be used somewhere.
            var preset = AssetDatabase.LoadAssetAtPath<YaspPreset>(path);
            bool isNew = preset == null;
            if (isNew) preset = ScriptableObject.CreateInstance<YaspPreset>();
            chain.Update();
            using (var target = new SerializedObject(preset))
            {
                CopySettings(chain, target);
                if (isNew) target.ApplyModifiedPropertiesWithoutUndo();
                else target.ApplyModifiedProperties();
            }
            if (isNew) AssetDatabase.CreateAsset(preset, path);
            AssetDatabase.SaveAssetIfDirty(preset);
            return preset;
        }

        // The settings that both have, into every object that "to" has.
        private static void CopySettings(SerializedObject from, SerializedObject to)
        {
            SerializedProperty setting = from.FindProperty("settings");
            SerializedProperty end = setting.GetEndProperty();
            for (bool more = setting.Next(true); more && !SerializedProperty.EqualContents(setting, end); more = setting.Next(false))
                if (to.FindProperty(setting.propertyPath) != null) to.CopyFromSerializedProperty(setting);
        }

        private static void AskWhereToSave(SerializedObject chain)
        {
            string path = EditorUtility.SaveFilePanelInProject(UiText.SavePresetTitle, chain.targetObject.name, "asset", "");
            if (!string.IsNullOrEmpty(path)) EditorGUIUtility.PingObject(Save(chain, path));
        }
    }
}
