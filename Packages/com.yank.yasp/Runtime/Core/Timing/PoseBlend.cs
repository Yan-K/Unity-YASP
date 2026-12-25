using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Poses between two others. At 0 and 1 the result is exactly the first or the second one. In between only the place and the
    // rotation are blended, and the scale is already the second one (chain.md, N9).
    internal static class PoseBlend
    {
        public static LocalPose Local(in LocalPose from, in LocalPose to, float t)
        {
            if (t <= 0f) return from;
            if (t >= 1f) return to;
            return new LocalPose(math.lerp(from.Position, to.Position, t), Rotation(from.Rotation, to.Rotation, t), to.Scale);
        }

        public static WorldPose World(in WorldPose from, in WorldPose to, float t)
        {
            if (t <= 0f) return from;
            if (t >= 1f) return to;
            WorldPose pose = to;
            pose.Position = math.lerp(from.Position, to.Position, t);

            // There is nothing between an axis and its mirror image, so only the place is blended.
            if (math.any(from.Mirror != to.Mirror)) return pose;
            pose.Rotation = Rotation(from.Rotation, to.Rotation, t);
            pose.Linear = math.mul(new float3x3(math.mul(pose.Rotation, math.conjugate(to.Rotation))), to.Linear);
            return pose;
        }

        // What has to be added to the first pose to get the second one. The rotation is relative to the first pose, so the
        // change turns along when it is added to a pose that points somewhere else.
        public static LocalPose Change(in LocalPose from, in LocalPose to) => new LocalPose(
            to.Position - from.Position,
            math.normalize(math.mul(math.conjugate(from.Rotation), to.Rotation)),
            to.Scale - from.Scale);

        public static LocalPose Add(in LocalPose pose, in LocalPose change) => new LocalPose(
            pose.Position + change.Position,
            math.normalize(math.mul(pose.Rotation, change.Rotation)),
            pose.Scale + change.Scale);

        // math.slerp takes the shortest way, but it doesn't normalize.
        private static quaternion Rotation(quaternion from, quaternion to, float t) => math.normalize(math.slerp(from, to, t));
    }
}
