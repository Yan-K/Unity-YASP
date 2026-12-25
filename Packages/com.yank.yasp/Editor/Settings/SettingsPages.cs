using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    internal sealed class ProjectSettingsPage : SettingsProvider
    {
        private YaspSettings _settings;
        private UnityEditor.Editor _editor;

        private ProjectSettingsPage() : base("Project/" + UiText.Package, SettingsScope.Project)
        {
            var defaults = ScriptableObject.CreateInstance<YaspSettings>();
            using (var serialized = new SerializedObject(defaults)) keywords = GetSearchKeywordsFromSerializedObject(serialized);
            Object.DestroyImmediate(defaults);
        }

        [SettingsProvider]
        private static SettingsProvider Create() => new ProjectSettingsPage();

        public override void OnActivate(string searchContext, VisualElement rootElement)
        {
            _settings = SettingsFile.Find();
            if (_settings == null)
            {
                _settings = ScriptableObject.CreateInstance<YaspSettings>();
                _settings.hideFlags = HideFlags.DontSave;
            }
            _editor = UnityEditor.Editor.CreateEditor(_settings);

            VisualElement page = SettingsPage.Create(rootElement);
            // Room for the cards of the Inspector, which start left of its fields, as in the Inspector window.
            page.style.paddingLeft = 11f;
            page.Add(_editor.CreateInspectorGUI());
            if (!AssetDatabase.Contains(_settings))
            {
                string unchanged = EditorJsonUtility.ToJson(_settings);
                page.TrackSerializedObjectValue(_editor.serializedObject, _ =>
                {
                    if (!AssetDatabase.Contains(_settings) && EditorJsonUtility.ToJson(_settings) != unchanged) SettingsFile.Save(_settings);
                });
            }
            page.Bind(_editor.serializedObject);
        }

        public override void OnDeactivate()
        {
            Object.DestroyImmediate(_editor);
            if (_settings != null && !AssetDatabase.Contains(_settings)) Object.DestroyImmediate(_settings);
        }
    }

    internal sealed class PreferencesPage : SettingsProvider
    {
        private PreferencesPage() : base("Preferences/" + UiText.Package, SettingsScope.User, new[] { UiText.ShowSetupHints, UiText.SceneDisplay })
        {
        }

        [SettingsProvider]
        private static SettingsProvider Create() => new PreferencesPage();

        public override void OnActivate(string searchContext, VisualElement rootElement)
        {
            var showHints = new Toggle(UiText.ShowSetupHints) { value = UserOptions.ShowSetupHints, tooltip = UiText.ShowSetupHintsTooltip };
            showHints.AddToClassList(Toggle.alignedFieldUssClassName);
            showHints.RegisterValueChangedCallback(change =>
            {
                UserOptions.ShowSetupHints = change.newValue;
                ActiveEditorTracker.sharedTracker.ForceRebuild();
            });

            var display = new PopupField<SceneDisplay>(UiText.SceneDisplay, Enum.GetValues(typeof(SceneDisplay)).Cast<SceneDisplay>().ToList(),
                UserOptions.SceneDisplay, UiText.Name, UiText.Name) { tooltip = UiText.SceneDisplayTooltip };
            display.AddToClassList(PopupField<SceneDisplay>.alignedFieldUssClassName);
            display.RegisterValueChangedCallback(change => UserOptions.SceneDisplay = change.newValue);

            VisualElement page = SettingsPage.Create(rootElement);
            page.Add(showHints);
            page.Add(display);
        }
    }

    internal static class SettingsPage
    {
        // Unity only draws the title of pages that use IMGUI.
        public static VisualElement Create(VisualElement root)
        {
            root.Add(new Label(UiText.Package)
            {
                style = { fontSize = 19f, unityFontStyleAndWeight = FontStyle.Bold, marginLeft = 9f, marginTop = 1f, marginBottom = 9f }
            });
            var page = new VisualElement { style = { marginLeft = 6f, marginRight = 6f } };
            // Lines up the fields like in an Inspector.
            page.AddToClassList(InspectorElement.ussClassName);
            root.Add(page);
            return page;
        }
    }
}
