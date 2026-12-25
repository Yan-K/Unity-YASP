using System;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    [Flags]
    public enum AxisFlags : byte
    {
        None = 0,
        X = 1,
        Y = 2,
        Z = 4,
        All = X | Y | Z
    }

    [Flags]
    public enum ConstraintOptions : byte
    {
        None = 0,

        // Uses the local poses of the sources and the target as they are, wherever their parents are. Otherwise those in the world.
        LocalSpace = 1,

        // Ignores the sources and stays in the world.
        HoldInWorld = 2,

        // Changes the offsets when HoldInWorld ends, so that the target stays there.
        RebakeOnRelease = 4,

        // Blends with SimData.InputLocal instead of Rest. That has to be the animated pose, also in frames without a new one.
        TargetIsAnimated = 8
    }

    // What up is for a constraint that turns toward its sources.
    public enum UpMode : byte
    {
        WorldY,

        // From the target to UpNode.
        TowardNode,

        // UpVector in the space of UpNode.
        NodeRotation,

        Vector,

        // The target turns as little as possible.
        None
    }

    // Everything about a constraint that isn't about its sources, as plain numbers. The kinds only use what they need.
    public struct ConstraintSettings
    {
        public ConstraintOptions Options;
        public AxisFlags PositionAxes;
        public AxisFlags RotationAxes;
        public AxisFlags ScaleAxes;

        // 0: none.
        public float SmoothingSeconds;

        // The local pose of the target without any influence of the sources, unless it has TargetIsAnimated.
        public LocalPose Rest;

        // The scale is a factor. Parent constraints have an offset for each source instead.
        public LocalPose Offset;

        // Any length, and they don't have to be at a right angle.
        public float3 AimAxis;
        public float3 UpAxis;
        public float3 UpVector;
        public UpMode UpMode;

        // Around the axis that points at the sources, before Offset.
        public float RollRadians;

        public static ConstraintSettings Default => new ConstraintSettings
        {
            PositionAxes = AxisFlags.All,
            RotationAxes = AxisFlags.All,
            ScaleAxes = AxisFlags.All,
            Rest = LocalPose.Identity,
            Offset = LocalPose.Identity,
            AimAxis = math.forward(),
            UpAxis = math.up(),
            UpVector = math.up()
        };

        public readonly bool Has(ConstraintOptions option) => (Options & option) != 0;

        // The jobs expect unit rotations.
        internal readonly ConstraintSettings Normalized
        {
            get
            {
                ConstraintSettings settings = this;
                settings.Rest = Rest.Normalized;
                settings.Offset = Offset.Normalized;
                return settings;
            }
        }
    }
}
