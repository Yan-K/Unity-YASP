using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Where the bone of one joint is after the last step, in the world.
    public struct JointState
    {
        // Relative to the origin of the block.
        public float3 End;

        // From the joint to End.
        public float3 Bone;

        // Meters per step, not per second.
        public float3 Velocity;

        // Where down was when the chain started, in the space of the joint (forces.md, F4). Only turned and mirrored like the joint, and
        // not scaled, but on the way back into the world it is. So with uneven scale it isn't down again, even if nothing has moved.
        public float3 StartDown;

        // In meters. With uneven scale this isn't the length of Bone (length.md, L4).
        public float Length;

        private byte _isNew;

        // The chain got this bone while it was running. It starts with the next step.
        public bool IsNew
        {
            readonly get => _isNew != 0;
            set => _isNew = value ? (byte)1 : (byte)0;
        }

        // Length of the bone in the last pose, as a multiple of the rest pose. Unlike the rest, a preview changes it too: the joints
        // below need it for their place. After a frame it's what is shown.
        public float Stretch;

        // How far that moves the end away from its place in the rest pose, in the space of the joint. Changes with Stretch.
        public float3 EndMove;
    }
}
