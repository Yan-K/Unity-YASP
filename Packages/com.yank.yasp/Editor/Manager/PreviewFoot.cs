using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // The preview in the foot of YASP Manager, below every page while there is a root object: Preview, Grab and Restart, its speed, Test
    // Motion, and Show in Scene View. Changes in the pages go straight into the components, which the preview reads in every frame.
    //
    // A preview started here goes on while something else is selected, and stops when the window closes or a root object with another
    // top object is chosen. Play Mode stops it like every preview. Speed and Test Motion are for the preview of the root object of the
    // window, also one that was started elsewhere, as long as the window is open. While another tool has paused it, the notice of the
    // window says so, and Preview starts it again.
    internal sealed class PreviewFoot : VisualElement
    {
        public const float kMostSpeed = 2f;

        private readonly Button _preview, _grab, _restart;
        private readonly Slider _speed;
        private readonly Label _speedName, _obstacle;
        private readonly PopupField<TestMotionKind> _motion;
        private readonly YaspField _controller;
        private readonly PopupField<SceneDisplay> _display;

        // The session of the preview that was started here, which this keeps. 0: none.
        private int _session;

        // The session of the preview that got the speed and the test motion from here. 0: none.
        private int _changed;

        // What PreviewOptions.Controller had when the window was built, or what was chosen since. Also one that isn't an asset.
        private RuntimeAnimatorController _chosen;
        private bool _isListening;

        public PreviewFoot(YaspManager window)
        {
            Window = window;
            AddToClassList("yasp-foot__preview");
            _chosen = PreviewOptions.Controller;

            _preview = YaspUI.Button(null, UiText.Preview, SwitchPreview, UiText.WindowPreviewTooltip);
            _grab = YaspUI.Button(null, UiText.Grab, SwitchGrab, UiText.GrabTooltip);
            _restart = YaspUI.Button(null, UiText.Restart, Restart, UiText.RestartTooltip);
            _speed = new Slider(0f, kMostSpeed) { showInputField = true, tooltip = UiText.SpeedTooltip };
            _speed.style.flexGrow = 1f;
            _speed.style.flexShrink = 1f;
            _speed.style.flexBasis = 0f;
            _speed.style.minWidth = 60f;
            _speed.SetValueWithoutNotify(1f);
            _speed.RegisterValueChangedCallback(change => SetSpeed(change.newValue));
            _speedName = YaspUI.Text(UiText.Speed);
            _speedName.tooltip = UiText.SpeedTooltip;
            // Or the slider goes over it.
            _speedName.style.flexShrink = 0f;
            // In the place of the speed, so that nothing moves.
            _obstacle = YaspUI.Text(null);
            _obstacle.AddToClassList("yasp-foot__obstacle");
            _obstacle.AddToClassList("yasp-dim");
            Add(YaspUI.Line(_preview, _grab, _restart, _speedName, _speed, _obstacle));

            _motion = new PopupField<TestMotionKind>(Enum.GetValues(typeof(TestMotionKind)).Cast<TestMotionKind>().ToList(), PreviewOptions.Motion,
                UiText.Name, UiText.Name) { tooltip = UiText.TestMotionTooltip };
            _motion.RegisterValueChangedCallback(change => SetMotion(change.newValue));
            _controller = new YaspField(typeof(RuntimeAnimatorController), false, UiText.None, picked => SetController(picked as RuntimeAnimatorController))
            {
                tooltip = UiText.ControllerTooltip
            };
            _controller.style.flexGrow = 1f;
            _controller.style.flexShrink = 1f;
            _controller.style.flexBasis = 0f;
            _controller.style.minWidth = 0f;
            _controller.style.marginLeft = 4f;
            Add(LineOf(YaspUI.Row(UiText.TestMotion, _motion, _controller)));

            _display = new PopupField<SceneDisplay>(Enum.GetValues(typeof(SceneDisplay)).Cast<SceneDisplay>().ToList(), UserOptions.SceneDisplay,
                UiText.Name, UiText.Name) { tooltip = UiText.SceneDisplayTooltip };
            _display.RegisterValueChangedCallback(change => SetDisplay(change.newValue));
            Add(LineOf(YaspUI.Row(UiText.SceneDisplay, _display)));

            // Nothing says when the Animation window starts, or when the Preferences change what the Scene view shows.
            RegisterCallback<PointerEnterEvent>(_ => ShowState());
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Listen();
                ShowState();
            });
            Listen();
            ShowState();
        }

        internal YaspManager Window { get; }

        // For the tests.
        internal Button PreviewButton => _preview;
        internal Button GrabButton => _grab;
        internal Button RestartButton => _restart;
        internal Slider SpeedSlider => _speed;
        internal Label ObstacleText => _obstacle;
        internal PopupField<TestMotionKind> MotionField => _motion;
        internal YaspField ControllerField => _controller;
        internal PopupField<SceneDisplay> DisplayField => _display;

        private Transform RootObject => Window.RootObject;

        // The object at the top of the scene that the preview of the root object simulates.
        private Transform Top => RootObject != null ? RootObject.root : null;

        // Whether the preview that runs is the one of the root object of the window, wherever it was started.
        internal bool ShowsRootObject
        {
            get
            {
                CharacterPreview preview = CharacterPreview.instance;
                return preview.IsOn && Top != null && preview.Root == Top;
            }
        }

        // Whether the preview that runs was started here.
        internal bool IsOwn => _session != 0 && CharacterPreview.instance.IsOn && CharacterPreview.instance.Session == _session;

        // Another root object was chosen in the window, or none. The preview from here stops, unless it simulates that one too.
        public void RootObjectChanged()
        {
            if (IsOwn && CharacterPreview.instance.Root != Top) CharacterPreview.instance.Stop();
            TakeBack();
            Apply();
            ShowState();
        }

        // After changes, undo and redo in the scene, as the shown page.
        public void Refresh()
        {
            Listen();
            Apply();
            ShowState();
        }

        // The window closes, or the scripts are about to be compiled.
        public void Close()
        {
            CharacterPreview preview = CharacterPreview.instance;
            if (IsOwn) preview.Stop();
            else if (_changed != 0 && preview.IsOn && preview.Session == _changed)
            {
                preview.Speed = 1f;
                preview.SetMotion(null);
            }
            _changed = 0;
            TakeBack();
            StopListening();
        }

        // What Preview does: starts the preview of the root object, also when it is paused, or stops the one that runs for it.
        internal void SwitchPreview()
        {
            CharacterPreview preview = CharacterPreview.instance;
            if (ShowsRootObject && preview.IsRunning) preview.Stop();
            else
            {
                preview.Show(Top);
                if (preview.IsOn)
                {
                    _session = preview.Session;
                    preview.Keep(this);
                }
                Apply();
            }
            ShowState();
        }

        // What Grab does: chooses Grab YASP Chain, or the tool before it when it is chosen already. With Auto Preview, the tool starts the
        // preview of the root object rather than of the selected character, and stops it again with the next tool, as it does with its own.
        internal void SwitchGrab()
        {
            if (ToolManager.activeToolType == typeof(GrabTool))
            {
                ToolManager.RestorePreviousPersistentTool();
                return;
            }
            if (ToolOptions.AutoPreview && !CharacterPreview.instance.IsOn && !EditorApplication.isPlayingOrWillChangePlaymode && ToolPreview.Start(Top)) Apply();
            ToolManager.SetActiveTool<GrabTool>();
            ShowState();
        }

        internal void Restart()
        {
            if (ShowsRootObject) CharacterPreview.instance.Restart();
        }

        internal void SetSpeed(float speed)
        {
            _speed.SetValueWithoutNotify(speed);
            Apply();
        }

        internal void SetMotion(TestMotionKind kind)
        {
            PreviewOptions.Motion = kind;
            Apply();
            ShowState();
        }

        internal void SetController(RuntimeAnimatorController controller)
        {
            _chosen = controller;
            PreviewOptions.Controller = controller;
            Apply();
        }

        internal void SetDisplay(SceneDisplay display)
        {
            UserOptions.SceneDisplay = display;
            ShowState();
        }

        // Gives the preview of the root object the speed and the test motion of the foot, and takes them back from a preview of another one.
        private void Apply()
        {
            CharacterPreview preview = CharacterPreview.instance;
            if (!preview.IsOn) return;
            if (!ShowsRootObject)
            {
                if (_changed != preview.Session) return;
                preview.Speed = 1f;
                preview.SetMotion(null);
                _changed = 0;
                return;
            }
            preview.Speed = _speed.value;
            if (!HasWanted(preview.Motion)) preview.SetMotion(MakeMotion());
            _changed = preview.Session;
        }

        private bool HasWanted(TestMotion motion)
        {
            switch (PreviewOptions.Motion)
            {
                case TestMotionKind.None:
                    return motion == null;
                case TestMotionKind.AnimatorController:
                    RuntimeAnimatorController controller = _chosen;
                    return controller == null
                        ? motion == null
                        : motion is ControllerMotion played && played.Controller == controller && played.Top == ControllerMotion.TopOf(RootObject);
                default:
                    return motion is ShapeMotion shape && shape.Kind == PreviewOptions.Motion && shape.Objects[0] == RootObject;
            }
        }

        private TestMotion MakeMotion()
        {
            switch (PreviewOptions.Motion)
            {
                case TestMotionKind.None:
                    return null;
                case TestMotionKind.AnimatorController:
                    RuntimeAnimatorController controller = _chosen;
                    return controller != null ? new ControllerMotion(ControllerMotion.TopOf(RootObject), controller) : null;
                default:
                    return new ShapeMotion(RootObject, PreviewOptions.Motion, SizeOf(RootObject));
            }
        }

        // The height of what the object shows, in the space of its parent. Without anything to show, that of a person.
        internal static float SizeOf(Transform obj)
        {
            const float kPerson = 1.6f;
            Bounds bounds = default;
            bool found = false;
            foreach (Renderer renderer in obj.GetComponentsInChildren<Renderer>())
            {
                if (found) bounds.Encapsulate(renderer.bounds);
                else bounds = renderer.bounds;
                found = true;
            }
            float height = found && bounds.size.y > 0.01f ? bounds.size.y : kPerson;
            float scale = obj.parent != null ? Mathf.Abs(obj.parent.lossyScale.y) : 1f;
            return height / Mathf.Max(scale, 1e-4f);
        }

        // No longer keeps the preview that was started here, which goes on or has stopped already.
        private void TakeBack()
        {
            if (_session != 0 && IsOwn && CharacterPreview.instance.Root == Top) return;
            CharacterPreview.instance.Release(this);
            _session = 0;
        }

        private void OnPreviewChanged()
        {
            if (_session != 0 && !IsOwn)
            {
                CharacterPreview.instance.Release(this);
                _session = 0;
            }
            if (_changed != 0 && !(CharacterPreview.instance.IsOn && CharacterPreview.instance.Session == _changed)) _changed = 0;
            // Also a preview of the root object that was started elsewhere.
            Apply();
            ShowState();
        }

        private void ShowState()
        {
            bool isShown = ShowsRootObject && CharacterPreview.instance.IsRunning;
            PreviewObstacle obstacle = isShown ? PreviewObstacle.None : CharacterPreview.FindObstacle(Top);
            bool canShow = obstacle == PreviewObstacle.None;
            YaspUI.SetOn(_preview, isShown);
            _preview.tooltip = canShow ? UiText.WindowPreviewTooltip : UiText.Tooltip(obstacle);
            _preview.SetEnabled(canShow);
            YaspUI.Show(_speedName, canShow);
            YaspUI.Show(_speed, canShow);
            YaspUI.Show(_obstacle, !canShow);
            _obstacle.text = UiText.Name(obstacle);
            _obstacle.tooltip = UiText.Tooltip(obstacle);
            YaspUI.SetOn(_grab, ToolManager.activeToolType == typeof(GrabTool));
            _restart.SetEnabled(isShown);
            _motion.SetValueWithoutNotify(PreviewOptions.Motion);
            _controller.SetValueWithoutNotify(_chosen);
            YaspUI.Show(_controller, PreviewOptions.Motion == TestMotionKind.AnimatorController);
            _display.SetValueWithoutNotify(UserOptions.SceneDisplay);

            bool canMove = canShow || obstacle == PreviewObstacle.OtherPreview;
            string pausedBy = canMove ? YaspPreview.PausedBy(Top) : null;
            if (pausedBy == null) Window.Notice.Hush(this);
            else Window.Notice.Say(new NoticeMessage { Owner = this, Text = UiText.PreviewPausedBy(pausedBy), IsProblem = true, HasIcon = true, IsAboutSelection = true });
        }

        // Only once, however often the window is built or shown.
        private void Listen()
        {
            if (_isListening) return;
            _isListening = true;
            CharacterPreview.instance.Changed += OnPreviewChanged;
            YaspPreview.RequestsChanged += ShowState;
            ToolManager.activeToolChanged += ShowState;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void StopListening()
        {
            if (!_isListening) return;
            _isListening = false;
            CharacterPreview.instance.Changed -= OnPreviewChanged;
            YaspPreview.RequestsChanged -= ShowState;
            ToolManager.activeToolChanged -= ShowState;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        }

        private void OnPlayModeChanged(PlayModeStateChange change) => ShowState();

        // A row with its name, as wide as the foot.
        private static VisualElement LineOf(VisualElement row)
        {
            row.AddToClassList("yasp-grow");
            return YaspUI.Line(row);
        }
    }

    // The choices of the foot of YASP Manager, for all projects, except the controller, which is an asset of this one. Not the speed,
    // which is 1 whenever the window opens, so that a preview never seems broken because it once stood still.
    internal static class PreviewOptions
    {
        private const string kMotion = "YanK.Yasp.TestMotion";
        private const string kController = "YanK.Yasp.TestMotionController";

        public static TestMotionKind Motion
        {
            get
            {
                var kind = (TestMotionKind)EditorPrefs.GetInt(kMotion, (int)TestMotionKind.None);
                return Enum.IsDefined(typeof(TestMotionKind), kind) ? kind : TestMotionKind.None;
            }
            set => EditorPrefs.SetInt(kMotion, (int)value);
        }

        // Kept in the user settings of the project, as other projects have other assets.
        public static RuntimeAnimatorController Controller
        {
            get
            {
                string guid = EditorUserSettings.GetConfigValue(kController);
                if (string.IsNullOrEmpty(guid)) return null;
                string path = AssetDatabase.GUIDToAssetPath(guid);
                return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(path);
            }
            set
            {
                string guid = value != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string found, out long _) ? found : "";
                EditorUserSettings.SetConfigValue(kController, guid);
            }
        }
    }
}
