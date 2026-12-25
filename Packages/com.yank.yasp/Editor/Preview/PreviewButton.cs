using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Starts and stops the preview of the character that a component moves.
    internal sealed class PreviewButton : VisualElement
    {
        private readonly YaspComponent _component;
        private readonly Button _button;

        public PreviewButton(YaspComponent component)
        {
            _component = component;
            _button = new Button { style = { alignSelf = Align.FlexEnd } };
            _button.clicked += Switch;
            Add(_button);

            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                CharacterPreview.instance.Changed += Refresh;
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
                Refresh();
            });
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                CharacterPreview.instance.Changed -= Refresh;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            });
            // Nothing tells when the Animation window starts or stops.
            RegisterCallback<PointerEnterEvent>(_ => Refresh());
        }

        private Transform Root => _component != null && _component.Subject != null ? _component.Subject.root : null;

        private bool IsShown => CharacterPreview.instance.IsOn && CharacterPreview.instance.Root == Root;

        private void Switch()
        {
            if (IsShown) CharacterPreview.instance.Stop();
            else CharacterPreview.instance.Show(Root);
            Refresh();
        }

        private void Refresh()
        {
            bool isShown = IsShown;
            bool isBusy = !CharacterPreview.instance.IsOn && AnimationMode.InAnimationMode();
            style.display = isShown || CharacterPreview.CanShow(Root) ? DisplayStyle.Flex : DisplayStyle.None;
            _button.text = isShown ? UiText.StopPreview : UiText.Preview;
            _button.tooltip = isBusy ? UiText.PreviewBusyTooltip : UiText.PreviewTooltip;
            _button.SetEnabled(!isBusy);
        }

        private void OnPlayModeChanged(PlayModeStateChange change) => Refresh();
    }
}
