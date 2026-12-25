using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // The larger pieces of YASP Manager, taken from Yan-K Avatar Toolbox (MIT).

    // Underlined tabs for the pages of a window.
    internal sealed class YaspTabs : VisualElement
    {
        private readonly Button[] _tabs;

        public event Action<int> Picked;

        public YaspTabs(params string[] names)
        {
            AddToClassList("yasp-tabs");
            _tabs = new Button[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                _tabs[i] = YaspUI.Button(null, names[i], () => Pick(index));
                _tabs[i].AddToClassList("yasp-tab");
                Add(_tabs[i]);
            }
        }

        public int Count => _tabs.Length;

        // What a click on a tab does.
        public void Pick(int index) => Picked?.Invoke(index);

        // One tab, to write another text on it.
        public Button At(int index) => _tabs[index];

        // Which one is lit; doesn't call Picked.
        public void Set(int index)
        {
            for (int i = 0; i < _tabs.Length; i++) YaspUI.SetOn(_tabs[i], i == index);
        }
    }

    // A few choices side by side, one of them lit.
    internal sealed class YaspChoice : VisualElement
    {
        private readonly Button[] _buttons;

        public event Action<int> Picked;

        public YaspChoice(params string[] names)
        {
            AddToClassList("yasp-segment");
            AddToClassList("yasp-segment--wide");
            _buttons = new Button[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                _buttons[i] = YaspUI.Button(null, names[i], () => Picked?.Invoke(index), names[i]);
                Add(_buttons[i]);
            }
            if (names.Length == 0) return;
            _buttons[0].AddToClassList("yasp-segment__first");
            _buttons[names.Length - 1].AddToClassList("yasp-segment__last");
        }

        public Button At(int index) => _buttons[index];

        public void Set(int index)
        {
            for (int i = 0; i < _buttons.Length; i++) YaspUI.SetOn(_buttons[i], i == index);
        }
    }

    // A block that opens and closes by its title.
    internal sealed class YaspFold : VisualElement
    {
        private readonly VisualElement _body = new VisualElement(), _after = new VisualElement();
        private readonly string _key;

        public event Action<bool> Opened;

        // key: the EditorPrefs key it is kept under; null: not kept.
        public YaspFold(string title, string key, bool isOpen = true)
        {
            _key = key;
            AddToClassList("yasp-block");
            var opener = new Button(() => IsOpen = !IsOpen);
            opener.AddToClassList("yasp-fold__opener");
            opener.Add(Arrow(YaspIcon.Right, "yasp-fold__open"));
            opener.Add(Arrow(YaspIcon.Down, "yasp-fold__close"));
            opener.Add(YaspUI.Text(title, "yasp-title__text"));
            _after.AddToClassList("yasp-fold__after");
            hierarchy.Add(YaspUI.Box("yasp-title", opener, _after));
            _body.AddToClassList("yasp-fold__body");
            hierarchy.Add(_body);
            Put(key != null ? EditorPrefs.GetBool(key, isOpen) : isOpen);
        }

        public override VisualElement contentContainer => _body;

        // For buttons at the end of the title's line.
        public VisualElement After => _after;

        public bool IsOpen
        {
            get => !ClassListContains("yasp-fold--closed");
            set
            {
                if (IsOpen == value) return;
                Put(value);
                if (_key != null) EditorPrefs.SetBool(_key, value);
                Opened?.Invoke(value);
            }
        }

        private static YaspIcon Arrow(string icon, string className)
        {
            var arrow = new YaspIcon(icon, 10f);
            arrow.AddToClassList(className);
            return arrow;
        }

        private void Put(bool isOpen) => EnableInClassList("yasp-fold--closed", !isOpen);
    }

    // Unity's object field that shows only the name of the object, not its type behind it.
    internal sealed class YaspField : ObjectField
    {
        private readonly Label _name;
        private readonly string _none;

        public YaspField(Type type, bool sceneObjects, string none, Action<Object> picked = null)
        {
            objectType = type;
            allowSceneObjects = sceneObjects;
            _none = none;
            AddToClassList("yasp-field");
            _name = new Label { pickingMode = PickingMode.Ignore };
            _name.AddToClassList("yasp-name");
            (this.Q(className: "unity-object-field-display") ?? this).Add(_name);
            Write();
            if (picked != null) this.RegisterValueChangedCallback(e => picked(e.newValue));
        }

        public override void SetValueWithoutNotify(Object newValue)
        {
            base.SetValueWithoutNotify(newValue);
            Write();
        }

        private void Write()
        {
            // The base class sets a value before there is a name.
            if (_name == null) return;
            _name.text = value != null ? value.name : _none;
            EnableInClassList("yasp-field--none", value == null);
        }
    }

    // An object that can only be looked at: its picture and name. A click shows where it is, a double-click selects it.
    internal sealed class YaspObject : VisualElement
    {
        private readonly Image _picture = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
        private readonly Label _name = new Label { pickingMode = PickingMode.Ignore };
        private Object _object;

        public YaspObject(Object shown = null)
        {
            AddToClassList("yasp-object");
            _picture.AddToClassList("yasp-object__picture");
            _name.AddToClassList("yasp-name");
            Add(_picture);
            Add(_name);
            RegisterCallback<ClickEvent>(e =>
            {
                if (_object == null) return;
                if (e.clickCount == 2) Selection.activeObject = _object;
                else EditorGUIUtility.PingObject(_object);
            });
            Set(shown);
        }

        public void Set(Object shown)
        {
            _object = shown;
            _picture.image = shown != null ? AssetPreview.GetMiniThumbnail(shown) : null;
            _name.text = shown != null ? shown.name : string.Empty;
            tooltip = shown != null ? shown.name : null;
        }
    }
}
