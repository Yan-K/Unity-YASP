using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Moves the points of a chain. It knows nothing about frames: every step brings the input of its own moment.
    internal interface IChainSolver
    {
        // One step forward from the current state. When this is called, OutputLocal of the joints holds the input pose at the end of
        // the step. With ReadsInputWorld, so does World of the root and everything below it, and otherwise nobody knows what is there.
        // The new pose of the joints goes to OutputLocal. World below the root can be used freely, but see KeepsWorld. Colliders come
        // from ChainStep, and those that aren't active don't count.
        //
        // Every frame ends with a preview. That is the same step with the input of this frame, but it only makes the pose to show
        // and has to leave the state as it is. Each joint is shown between its state and where the step takes it, see ShownPart,
        // and the joints below it already hang from that shown pose.
        void Step(ref SimData data, int chain, in ChainStep step);

        // Whether Step looks at World of the root or anything below it before it has written it.
        bool ReadsInputWorld(in ChainRecord chain);

        // Whether Step leaves World right for the root and everything after it, up to the last joint of the chain.
        bool KeepsWorld { get; }

        // Puts the points where the joints are in World now, without any movement. Called for a new chain and after a reset.
        void Restart(ref SimData data, int chain);

        // The root went somewhere else without moving there. Takes the points and their velocity along, before the steps of the frame.
        // How the chain was turned when it started stays, because that is compared with where down is.
        void Relocate(ref SimData data, int chain, in Relocation relocation);
    }

    internal readonly struct ChainStep
    {
        // Between the last frame and this one. See FrameSteps.EndOf.
        public readonly float Moment;

        public readonly bool IsPreview;

        // Default: none.
        public readonly StepWind Wind;

        // What the root hangs from, at the end of this step and at the end of the one before.
        public readonly WorldPose RootParent;
        public readonly WorldPose PreviousRootParent;

        private readonly int _root;
        private readonly float _remainder;

        // How RootParent turned in this step.
        private readonly quaternion _turn;

        private readonly bool _onlyLocomotion;
        private readonly float3 _locomotion;

        private ChainStep(int root, in WorldPose previousRootParent, in WorldPose rootParent, float moment, bool isPreview, float remainder)
        {
            _turn = math.mul(rootParent.Rotation, math.conjugate(previousRootParent.Rotation));
            _onlyLocomotion = false;
            _locomotion = float3.zero;
            Wind = default;
            Moment = moment;
            IsPreview = isPreview;
            RootParent = rootParent;
            PreviousRootParent = previousRootParent;
            _root = root;
            _remainder = remainder;
        }

        public static ChainStep Real(int root, in WorldPose previousRootParent, in WorldPose rootParent, float moment) =>
            new ChainStep(root, previousRootParent, rootParent, moment, false, 0f);

        public static ChainStep Preview(int root, in WorldPose previousRootParent, in WorldPose rootParent, float remainder) =>
            new ChainStep(root, previousRootParent, rootParent, 1f, true, remainder);

        // The same step for ChainMotion.OnlyLocomotion. Moved: how far LocomotionNode moved in this step.
        private ChainStep(in ChainStep step, float3 moved)
        {
            this = step;
            _onlyLocomotion = true;
            _locomotion = moved;
        }

        public ChainStep WithLocomotion(float3 moved) => new ChainStep(this, moved);

        private ChainStep(in ChainStep step, in StepWind wind)
        {
            this = step;
            Wind = wind;
        }

        public ChainStep WithWind(in StepWind wind) => new ChainStep(this, wind);

        // Where a point goes that takes part in all of the motion that Steadiness is about (forces.md, F5).
        public float3 Carried(float3 point) =>
            _onlyLocomotion ? point + _locomotion : RootParent.Position + math.rotate(_turn, point - PreviousRootParent.Position);

        // For a preview: how far a joint with this restore setting is shown on the way from its state to the end of the step.
        // At 0 the state is shown as it is, also its length. Otherwise the length is the one of the step.
        //
        // This is remainder / (1 - (1 - remainder) * restore) from time.md, T5, written so that it can't divide by zero.
        public float ShownPart(float restore) => _remainder > 0f ? _remainder / (_remainder + (1f - _remainder) * (1f - restore)) : 0f;

        // What OutputLocal of a joint is relative to. SimData.ParentWorld is only right at the end of the frame.
        public WorldPose ParentWorld(in SimData data, int node) => node == _root ? RootParent : data.World[data.Nodes[node].Parent];

        // A collider from the list of the chain, at the end of the step. Where a late one goes in this frame isn't known yet, so it
        // stays where the last frame left it.
        // It starts from the last frame, and not from the last step like the input of the chain (collision.md, C3).
        public WorldPose ColliderWorld(in SimData data, in ChainColliderRecord collider)
        {
            int node = data.Colliders[collider.Index].Node;
            return collider.Late ? data.PreviousWorld[node] : PoseBlend.World(data.PreviousWorld[node], data.World[node], Moment);
        }
    }
}
