using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // What has to be remembered of one joint.
    // Everything is relative to the parent, so it stays right when the character or the origin of the block moves.
    public struct JointHistory
    {
        // The pose to swing around in this frame, and the one that the last step came to. These aren't always InputLocal: see
        // ChainStepper.UseRestPoses, and a constraint that runs before the chain can have changed it.
        public LocalPose Input;
        public LocalPose StepInput;

        // Input before any constraint changed it.
        public LocalPose Own;

        // The last pose that the chain gave this joint, in a step or to show it.
        public LocalPose Output;

        // The rotation of Output after the last step. Between two steps, Output has the one that is shown.
        public quaternion StepRotation;
    }
}
