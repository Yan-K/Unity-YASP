using System;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // What the tools of YASP put in the Tool Settings overlay of the Scene view.
    internal static class ToolSettings
    {
        public static string[] EditElements => new[]
        {
            ShowChainsToggle.Id, ShowCollidersToggle.Id, ShowConstraintsToggle.Id, SyncSelectionToggle.Id, DragTargetStrip.Id
        };

        public static string[] GrabElements => new[] { AutoPreviewToggle.Id, AllChainsToggle.Id };
    }

    // Shows what an option is, also when something else has changed it.
    internal abstract class OptionToggle : EditorToolbarToggle
    {
        private readonly Func<bool> _read;

        protected OptionToggle(string label, string tip, Func<bool> read, Action<bool> write)
        {
            _read = read;
            text = label;
            tooltip = tip;
            this.RegisterValueChangedCallback(change => write(change.newValue));
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                ToolOptions.Changed += Refresh;
                Refresh();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => ToolOptions.Changed -= Refresh);
        }

        private void Refresh() => SetValueWithoutNotify(_read());
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class ShowChainsToggle : OptionToggle
    {
        public const string Id = "YanK.Yasp/EditChains";

        public ShowChainsToggle() : base(UiText.Chains, UiText.EditChainsTooltip, () => (ToolOptions.EditKinds & EditKinds.Chains) != 0,
            isOn => ToolOptions.Show(EditKinds.Chains, isOn))
        {
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class ShowCollidersToggle : OptionToggle
    {
        public const string Id = "YanK.Yasp/EditColliders";

        public ShowCollidersToggle() : base(UiText.Colliders, UiText.EditCollidersTooltip, () => (ToolOptions.EditKinds & EditKinds.Colliders) != 0,
            isOn => ToolOptions.Show(EditKinds.Colliders, isOn))
        {
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class ShowConstraintsToggle : OptionToggle
    {
        public const string Id = "YanK.Yasp/EditConstraints";

        public ShowConstraintsToggle() : base(UiText.Constraints, UiText.EditConstraintsTooltip,
            () => (ToolOptions.EditKinds & EditKinds.Constraints) != 0, isOn => ToolOptions.Show(EditKinds.Constraints, isOn))
        {
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class SyncSelectionToggle : OptionToggle
    {
        public const string Id = "YanK.Yasp/SyncSelection";

        public SyncSelectionToggle() : base(UiText.SyncSelection, UiText.SyncSelectionTooltip, () => ToolOptions.SyncSelection,
            isOn => ToolOptions.SyncSelection = isOn)
        {
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class AutoPreviewToggle : OptionToggle
    {
        public const string Id = "YanK.Yasp/AutoPreview";

        public AutoPreviewToggle() : base(UiText.AutoPreview, UiText.AutoPreviewTooltip, () => ToolOptions.AutoPreview, isOn => ToolOptions.AutoPreview = isOn)
        {
        }
    }

    // Grayed out in Play Mode, where only Can Be Grabbed counts.
    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class AllChainsToggle : OptionToggle
    {
        public const string Id = "YanK.Yasp/AllChains";

        public AllChainsToggle() : base(UiText.AllChains, UiText.GrabAllTooltip, () => ToolOptions.GrabAll, isOn => ToolOptions.GrabAll = isOn)
        {
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
                OnPlayModeChanged(default);
            });
            RegisterCallback<DetachFromPanelEvent>(_ => EditorApplication.playModeStateChanged -= OnPlayModeChanged);
        }

        private void OnPlayModeChanged(PlayModeStateChange change) => SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
    }

    // Drag changes: Value | This bone. One of the two is always on.
    [EditorToolbarElement(Id, typeof(SceneView))]
    internal sealed class DragTargetStrip : VisualElement
    {
        public const string Id = "YanK.Yasp/DragTarget";

        private readonly EditorToolbarToggle _value, _bone;

        public DragTargetStrip()
        {
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            Add(new Label(UiText.DragChanges) { style = { unityTextAlign = UnityEngine.TextAnchor.MiddleLeft, marginLeft = 4f, marginRight = 4f } });
            var strip = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            _value = Choice(DragTarget.Value, UiText.DragValue, UiText.DragValueTooltip);
            _bone = Choice(DragTarget.ThisBone, UiText.DragThisBone, UiText.DragThisBoneTooltip);
            strip.Add(_value);
            strip.Add(_bone);
            EditorToolbarUtility.SetupChildrenAsButtonStrip(strip);
            Add(strip);
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                ToolOptions.Changed += Refresh;
                Refresh();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => ToolOptions.Changed -= Refresh);
        }

        private EditorToolbarToggle Choice(DragTarget target, string label, string tip)
        {
            var toggle = new EditorToolbarToggle { text = label, tooltip = tip };
            toggle.RegisterValueChangedCallback(_ =>
            {
                ToolOptions.DragTarget = target;
                // Clicking the one that is on leaves it on.
                Refresh();
            });
            return toggle;
        }

        private void Refresh()
        {
            DragTarget target = ToolOptions.DragTarget;
            _value.SetValueWithoutNotify(target == DragTarget.Value);
            _bone.SetValueWithoutNotify(target == DragTarget.ThisBone);
        }
    }
}
