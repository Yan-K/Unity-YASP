namespace YanK.Yasp
{
    // Saved as numbers, so those never change. A new value also needs a new data version, or older versions of YASP would read
    // data that they don't understand.

    /// <summary>The rules that turn the settings of a chain into motion. New rules never change existing chains.</summary>
    public enum BehaviourModel
    {
        /// <summary>The rules of the first version of YASP.</summary>
        V1 = 1
    }

    /// <summary>What a bone does when it has more than one child.</summary>
    public enum BranchMode
    {
        /// <summary>It stays in place, and every child moves on its own.</summary>
        Still = 0,

        /// <summary>It moves with the first child.</summary>
        FirstChild = 1,

        /// <summary>It moves with the average of all children.</summary>
        Average = 2
    }

    /// <summary>Which settings shape the motion.</summary>
    public enum MotionMode
    {
        /// <summary>Only Sway. Easy to set up, and stable.</summary>
        Simple = 0,

        /// <summary>Inertia and Stiffness.</summary>
        Advanced = 1
    }

    /// <summary>Which motion steadiness takes away.</summary>
    public enum SteadyMode
    {
        /// <summary>Everything the parent of the root does.</summary>
        All = 0,

        /// <summary>
        /// Only how the object at the top of the hierarchy moves through the scene, not how it turns. Turning and animation still
        /// swing the bones.
        /// </summary>
        Locomotion = 1
    }

    /// <summary>How far bones can turn.</summary>
    public enum LimitMode
    {
        /// <summary>As far as they want.</summary>
        None = 0,

        /// <summary>The same angle in every direction.</summary>
        Cone = 1,

        /// <summary>Only in one plane.</summary>
        Hinge = 2,

        /// <summary>One angle in the plane of the hinge and another one sideways.</summary>
        Polar = 3
    }
}
