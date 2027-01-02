using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The constraints of the root object, or of the open scenes, of every kind. Each kind of the selected ones has its own Inspector.
    internal sealed class ConstraintsPage : ListPage<YaspConstraint>
    {
        public ConstraintsPage(YaspManager window) : base(window) { }

        public override string Title => UiText.Constraints;

        protected override string Count(int shown, int all) => UiText.ConstraintCount(shown, all);

        // In brackets like the shapes of colliders: it comes right after the name.
        protected internal override string KindOf(YaspConstraint constraint) => UiText.InBrackets(UiText.ConstraintKind(constraint.GetType()));

        protected override bool HasKinds => true;

        // What it moves and what it follows.
        protected internal override Bounds BoundsOf(YaspConstraint constraint)
        {
            Transform subject = constraint.Subject != null ? constraint.Subject : constraint.transform;
            var bounds = new Bounds(subject.position, Vector3.zero);
            foreach (ConstraintSource source in constraint.Sources)
                if (source.Transform != null) bounds.Encapsulate(source.Transform.position);
            bounds.size = Vector3.Max(bounds.size, Vector3.one * 0.3f);
            return bounds;
        }
    }
}
