using UnityEngine;

namespace YanK.Yasp
{
    internal enum ProblemKind : byte
    {
        // These components are left out of the simulation.

        // Saved by a newer version of YASP.
        NewerVersion,

        // The assigned root or constrained object doesn't exist any more.
        MissingSubject,

        // It controls something that isn't below the root of the simulation.
        OutsideRoot,

        // No bone of the chain has a length. It needs a tip offset.
        NothingToMove,

        // These are simulated, as well as possible.

        // Item is the place in the list that is empty or whose object doesn't exist any more. It is skipped.
        MissingCollider,
        MissingSource,

        // Other controls the same object. They run one after the other, and the last one wins.
        SharedObject,

        // The rest pose has NaN or infinity. Zero is used instead.
        InvalidPose
    }

    // Something in the setup of a component that the user should know about.
    internal readonly struct SceneProblem
    {
        public readonly ProblemKind Kind;

        // Null for InvalidPose.
        public readonly YaspComponent Component;

        // The object it is about, if there is one.
        public readonly Transform Object;

        // -1 if it isn't about an item of a list.
        public readonly int Item;

        public readonly YaspComponent Other;

        public SceneProblem(ProblemKind kind, YaspComponent component, Transform obj = null, int item = -1, YaspComponent other = null)
        {
            Kind = kind;
            Component = component;
            Object = obj;
            Item = item;
            Other = other;
        }
    }
}
