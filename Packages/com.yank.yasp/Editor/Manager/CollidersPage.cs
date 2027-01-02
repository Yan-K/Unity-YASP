using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // The colliders of the root object, or of the open scenes. The selected ones can be added to chains in one go.
    internal sealed class CollidersPage : ListPage<YaspCollider>
    {
        private Button _addToChains;

        public CollidersPage(YaspManager window) : base(window) { }

        public override string Title => UiText.Colliders;

        protected override string Count(int shown, int all) => UiText.ColliderCount(shown, all);

        // Several can be on one object, for example two parts of the Body tab. In brackets, as in the menus: it comes right after the name.
        protected internal override string KindOf(YaspCollider collider) => UiText.InBrackets(UiText.Name(collider.Shape));

        protected override void AddActions(VisualElement line)
        {
            _addToChains = YaspUI.Opener(UiText.AddToChains, () => ListScope.Menu(ChainChoices()), UiText.AddToChainsTooltip);
            line.Add(_addToChains);
        }

        protected override void RefreshActions() => _addToChains.SetEnabled(ChainChoices().Any(choice => choice.Do != null));

        internal Button AddToChainsButton => _addToChains;

        protected internal override Bounds BoundsOf(YaspCollider collider)
        {
            PlacedFrame frame = ColliderPainter.FrameOf(collider);
            if (!frame.IsUsable) return base.BoundsOf(collider);
            float size = Mathf.Max(collider.Radius, collider.Height) * frame.Scale * 3f;
            return new Bounds(frame.Position, Vector3.one * Mathf.Max(size, 0.1f));
        }

        internal List<MenuChoice> ChainChoices() => ColliderLists.ChainChoices(Picked, RootObject, Refresh);
    }
}
