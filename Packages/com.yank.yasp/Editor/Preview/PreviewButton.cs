using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Starts and stops the preview of the character that a component moves. While another tool has paused it, the button starts it again.
    internal sealed class PreviewButton : VisualElement
    {
        private readonly YaspComponent _component;
        private readonly Button _button;

        // It looked again at what it shows. PausedBy can be another one.
        public event Action Refreshed;

        public PreviewButton(YaspComponent component)
        {
            _component = component;
            _button = new Button { style = { alignSelf = Align.FlexEnd } };
            _button.clicked += Switch;
            Add(_button);

            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                CharacterPreview.instance.Changed += Refresh;
                YaspPreview.RequestsChanged += Refresh;
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
                Refresh();
            });
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                CharacterPreview.instance.Changed -= Refresh;
                YaspPreview.RequestsChanged -= Refresh;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            });
            // Nothing tells when the Animation window starts or stops.
            RegisterCallback<PointerEnterEvent>(_ => Refresh());
        }

        // The tool that has paused the previews of the character. Null: none, or there is nothing to preview.
        public string PausedBy => CharacterPreview.CanShow(Root) ? YaspPreview.PausedBy(Root) : null;

        private Transform Root => _component != null && _component.Subject != null ? _component.Subject.root : null;

        private bool IsShown => CharacterPreview.instance.IsRunning && CharacterPreview.instance.Root == Root;

        private void Switch()
        {
            if (IsShown) CharacterPreview.instance.Stop();
            else CharacterPreview.instance.Show(Root);
            Refresh();
        }

        private void Refresh()
        {
            bool isShown = IsShown;
            bool isBusy = !CharacterPreview.instance.IsRunning && AnimationMode.InAnimationMode();
            style.display = isShown || CharacterPreview.CanShow(Root) ? DisplayStyle.Flex : DisplayStyle.None;
            _button.text = isShown ? UiText.StopPreview : UiText.Preview;
            _button.tooltip = isBusy ? UiText.PreviewBusyTooltip : UiText.PreviewTooltip;
            _button.SetEnabled(!isBusy);
            Refreshed?.Invoke();
        }

        private void OnPlayModeChanged(PlayModeStateChange change) => Refresh();
    }
}
