namespace YanK.Yasp.Core
{
    // How a chain moves, as plain numbers.
    public sealed class ChainMotion
    {
        // Which rules the bones follow: forces.md, F3 instead of F2.
        public bool Advanced;

        // The bones swing around their input pose. Otherwise only scales come from the input, and the bones swing around their rest
        // pose. Either way, a constraint that runs before the chain can still move that pose.
        public bool BonesAreAnimated;

        // Steadiness only takes away how the whole character moves through the scene: carryMode world instead of all. That is how
        // ChainDescription.LocomotionNode moves.
        public bool OnlyLocomotion;

        // How much of the way to a hand that holds the chain the bones go in every step, on top of what Return and Bounce do. 1: they are always
        // there, as far as they can reach. 0: only Return and Bounce bring them there. Makes no difference while nothing holds the chain.
        public float GrabFollow = 0.5f;

        // In the order of ChainDescription.Nodes.
        public JointSettings[] Joints = new JointSettings[0];
    }

    // For the bone that turns a joint. The name in the spec is given where it is another one.
    public struct JointSettings
    {
        // restore
        public float ReturnStrength;

        // bounce. This is Sway in the simple rules and Inertia in the advanced ones.
        public float Bounce;

        // Only for the advanced rules.
        public float Stiffness;

        public float Gravity;

        // gravityFade
        public float GravityFalloff;

        // How much of the wind of the chain this bone feels, 0 to 1. Without it, none: see SimBlock.SetWind.
        public float Wind;

        // carry
        public float Steadiness;

        // Both are multiples of the length in the rest pose.
        public float StretchLimit;
        public float SquashLimit;

        // stretchFromMotion
        public float StretchResponse;

        // radiusMeters, where the bone starts and where it ends. In the space of the joint.
        public float StartRadius;
        public float EndRadius;

        public LimitSettings Limit;

        internal readonly bool CanStretch => StretchLimit > 0f || SquashLimit > 0f;
    }
}
