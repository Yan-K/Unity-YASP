using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // What a constraint remembers between frames.
    public struct ConstraintState
    {
        // Like the one in ConstraintSettings, until RebakeOnRelease changes it.
        public LocalPose Offset;

        // SimData.ShownLocal of the target at the end of the last frame.
        public LocalPose Last;

        // Where the target is held in the world. The position is relative to SimData.Origin.
        public LocalPose Held;

        // Toward the sources of an aim, the last time that they weren't in the same place as the target. In the space that the constraint
        // works in. Zero if there was none.
        public float3 Direction;

        // Where the constraint alone has brought the target in the last frame, smoothed but without its weight. Only with TargetIsAnimated,
        // as ShownLocal also has the animation then.
        public LocalPose Followed;

        private byte _holding;
        private byte _hasFollowed;

        public bool Holding
        {
            readonly get => _holding != 0;
            set => _holding = value ? (byte)1 : (byte)0;
        }

        // Whether there is a last frame for Followed. Without one, smoothing starts from where the target is.
        public bool HasFollowed
        {
            readonly get => _hasFollowed != 0;
            set => _hasFollowed = value ? (byte)1 : (byte)0;
        }
    }
}
