using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Where a node is in the world, following the same rules as a scene object.
    //
    // A rotated node below a parent with uneven scale is skewed, and then no position, rotation and scale can describe it.
    // Linear is always exact. Rotation and LossyScale are exact without skew. With skew, Rotation is the local rotations
    // multiplied together and LossyScale is the closest fit along its axes.
    public struct WorldPose
    {
        public float3 Position;
        public quaternion Rotation;

        // Rotation, scale and skew: localToWorldMatrix without its translation.
        public float3x3 Linear;

        // 1 or -1 on each axis: the signs of the local scales down to this node, multiplied together.
        // A mirrored parent turns its children the other way, and Linear alone can't tell which axes are mirrored.
        public float3 Mirror;

        public static WorldPose Identity => new WorldPose
        {
            Rotation = quaternion.identity,
            Linear = float3x3.identity,
            Mirror = 1f
        };

        public readonly float3 LossyScale
        {
            get
            {
                var axes = new float3x3(Rotation);
                return new float3(math.dot(axes.c0, Linear.c0), math.dot(axes.c1, Linear.c1), math.dot(axes.c2, Linear.c2));
            }
        }

        public readonly bool IsFinite =>
            math.all(math.isfinite(Position)) && math.all(math.isfinite(Rotation.value)) &&
            math.all(math.isfinite(Linear.c0)) && math.all(math.isfinite(Linear.c1)) && math.all(math.isfinite(Linear.c2));

        // From a localToWorldMatrix and a world rotation, for parents whose local scales aren't known.
        // Mirror is a guess then. It is always right for up to two levels of scale. With more levels it can be wrong when the
        // skew is strong, and it can't see the sign of an axis that is scaled to zero. Set Mirror yourself if you know the scales.
        public static WorldPose FromMatrix(float4x4 localToWorld, quaternion rotation)
        {
            var pose = new WorldPose
            {
                Position = localToWorld.c3.xyz,
                Rotation = rotation,
                Linear = new float3x3(localToWorld.c0.xyz, localToWorld.c1.xyz, localToWorld.c2.xyz)
            };
            pose.Mirror = Signs(pose.LossyScale);
            return pose;
        }

        public readonly float4x4 ToMatrix() => new float4x4(Linear, Position);

        public readonly float3 TransformPoint(float3 point) => Position + math.mul(Linear, point);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly WorldPose Child(in LocalPose local)
        {
            var axes = new float3x3(local.Rotation);
            axes.c0 *= local.Scale.x;
            axes.c1 *= local.Scale.y;
            axes.c2 *= local.Scale.z;
            return new WorldPose
            {
                Position = TransformPoint(local.Position),
                // Normalized at every level, or the length drifts in deep hierarchies.
                Rotation = math.normalize(math.mul(Rotation, Mirrored(local.Rotation))),
                Linear = math.mul(Linear, axes),
                Mirror = Mirror * Signs(local.Scale)
            };
        }

        // A rotation as it looks through the mirrored axes. Applying it twice gives the original.
        internal readonly quaternion Mirrored(quaternion rotation) =>
            new quaternion(rotation.value * new float4(Mirror.yzx * Mirror.zxy, 1f));

        private static float3 Signs(float3 scale) => math.select(new float3(1f), new float3(-1f), scale < 0f);
    }
}
