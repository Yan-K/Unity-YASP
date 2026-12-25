using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // A group of settings that can be folded, on a card of its own. Open at first. Whether it is open is the same for all components
    // with a section of that title, and stays that way.
    internal sealed class Section : Foldout
    {
        // Of the card that it is on.
        public const string ClassName = "yasp-section";

        private readonly Label _summary = YaspUI.Text(null, "yasp-section__summary");

        public Section(string title)
        {
            string key = Key(title);
            AddToClassList(ClassName);
            text = title;
            value = EditorPrefs.GetBool(key, true);
            MakeTitleBold(this);
            this.RegisterValueChangedCallback(change =>
            {
                // The toggles inside send the same event.
                if (change.target == this) EditorPrefs.SetBool(key, change.newValue);
            });
        }

        // What should be known about the settings in it also while it is closed, in its title row. The row is as high without it, and
        // USS hides it while the section is open. Empty: nothing.
        public string Summary
        {
            get => _summary.text;
            set
            {
                if (_summary.parent == null)
                {
                    AddToClassList("yasp-section--summary");
                    this.Q<Toggle>(className: toggleUssClassName).Q(className: Toggle.inputUssClassName).Add(_summary);
                }
                _summary.text = _summary.tooltip = value;
            }
        }

        public static string Key(string title) => "YanK.Yasp.Section." + title;

        public static void MakeTitleBold(Foldout foldout) =>
            foldout.Q<Toggle>(className: toggleUssClassName).style.unityFontStyleAndWeight = FontStyle.Bold;
    }
}
