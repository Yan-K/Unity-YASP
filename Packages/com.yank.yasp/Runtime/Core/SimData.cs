using Unity.Collections;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // The buffers of one SimBlock, which allocates and frees them. Jobs get a copy of this struct, which shares the buffers.
    // Positions in World, PreviousWorld, Clocks, States, Grabs and ConstraintStates are relative to Origin.
    public struct SimData
    {
        // Set when the block is built. Only Active, the weights, rest poses and the settings change afterwards, between frames. With loops also the
        // order of Tasks and what is Late, when the next frame is scheduled.
        [ReadOnly] public NativeArray<NodeRecord> Nodes;
        [ReadOnly] public NativeArray<LocalPose> RestLocal;
        [ReadOnly] public NativeArray<ChainRecord> Chains;
        [ReadOnly] public NativeArray<JointRecord> Joints;
        [ReadOnly] public NativeArray<JointSettings> JointSettings;
        [ReadOnly] public NativeArray<ChainColliderRecord> ChainColliders;
        [ReadOnly] public NativeArray<ConstraintRecord> Constraints;
        [ReadOnly] public NativeArray<SourceRecord> Sources;
        [ReadOnly] public NativeArray<ColliderRecord> Colliders;
        [ReadOnly] public NativeArray<SimTask> Tasks;
        [ReadOnly] public NativeArray<Island> Islands;

        // The latest animated pose. It stays until it is written again, so a node that wasn't animated this frame can be left out.
        [NativeDisableParallelForRestriction] public NativeArray<LocalPose> InputLocal;

        // One for each node: which parts of InputLocal are new in this frame, for example from an animation. Cleared after every frame.
        [NativeDisableParallelForRestriction] public NativeArray<PoseParts> AnimatedParts;

        // Starts every frame as a copy of InputLocal, except for joints that swing around their rest pose, see ChainStepper, and what
        // constraints control, see ConstraintSolver.
        [NativeDisableParallelForRestriction] public NativeArray<LocalPose> OutputLocal;

        // One for each node, but only for the targets of constraints: where the constraints have put it, in this frame or the last one. Has
        // nothing of what a chain has made of it. NaN until the first frame.
        [NativeDisableParallelForRestriction] public NativeArray<LocalPose> ShownLocal;

        // Up to date with OutputLocal whenever a task starts. For WorldInput nodes this is the input.
        [NativeDisableParallelForRestriction] public NativeArray<WorldPose> World;

        // InputLocal and World as they were at the end of the last frame.
        [NativeDisableParallelForRestriction] public NativeArray<LocalPose> PreviousInputLocal;
        [NativeDisableParallelForRestriction] public NativeArray<WorldPose> PreviousWorld;

        // One for each chain.
        [NativeDisableParallelForRestriction] public NativeArray<ChainClock> Clocks;

        // One for each joint.
        [NativeDisableParallelForRestriction] public NativeArray<JointHistory> History;
        [NativeDisableParallelForRestriction] public NativeArray<JointState> States;

        // One for each joint, but empty until anything in the block is grabbed. What holds it only comes from outside, between frames.
        [NativeDisableParallelForRestriction] public NativeArray<JointGrab> Grabs;

        // One for each joint, but empty like Grabs: what ChainGrab has found out in the current step of the chain. Only for chains with
        // ChainRecord.IsGrabbed.
        [NativeDisableParallelForRestriction] public NativeArray<GrabbedJoint> GrabbedJoints;

        // One for each joint, but empty until anything in the block is posed. Only comes from outside, between frames. See JointPose.
        [NativeDisableParallelForRestriction] public NativeArray<quaternion> Poses;

        // One for each joint, but empty until anything in the block is pinned. Only comes from outside, between frames. See SimBlock.SetPin.
        [NativeDisableParallelForRestriction] public NativeArray<float> Pins;

        // One for each of ChainColliders: where it is in the current step of the chain.
        [NativeDisableParallelForRestriction] public NativeArray<PlacedCollider> PlacedColliders;

        // One for each constraint.
        [NativeDisableParallelForRestriction] public NativeArray<ConstraintState> ConstraintStates;

        // One for each source. Like SourceRecord.Offset, until RebakeOnRelease changes it.
        [NativeDisableParallelForRestriction] public NativeArray<RigidTransform> SourceOffsets;

        // One for each node, cleared every frame.
        [NativeDisableParallelForRestriction] public NativeArray<SimErrors> Errors;

        // One for each node. It went somewhere else in this frame without moving there, like a character that teleports. PreviousWorld
        // is brought along before anything uses it, so nothing is hit or pulled on the way. WorldInput nodes need it from outside
        // before every frame, or never. The others find it out by themselves.
        [NativeDisableParallelForRestriction] public NativeArray<bool> Jumped;

        // One for each node, or none while no chain has a movement base: the chain whose base the node rides on, or -1. See
        // SimBlock.SetMovementBase.
        [ReadOnly] public NativeArray<int> CarriedBy;

        // Colliders that aren't in the list of any chain. Set again before every frame.
        public GlobalData Globals;

        public float3 Origin;
        public StepRule StepRule;

        // Further than this in one frame, in meters, is a jump. Infinity: never.
        public float JumpDistance;

        // Movement is only the own one of a node, in the world. Something isn't jumping when it is swung around by what is above it.
        public static bool IsJump(float3 movement, float jumpDistance) => math.lengthsq(movement) > jumpDistance * jumpDistance;

        // What the local pose of this node is relative to.
        public readonly WorldPose ParentWorld(int node)
        {
            int parent = Nodes[node].Parent;
            if (parent >= 0) return World[parent];
            WorldPose world = WorldPose.Identity;
            world.Position = -Origin;
            return world;
        }
    }
}
