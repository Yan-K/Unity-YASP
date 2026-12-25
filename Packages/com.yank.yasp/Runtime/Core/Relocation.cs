using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // From where something was to where it is now. Brings along what was around it, in one piece. Scale isn't part of it.
    internal readonly struct Relocation
    {
        private readonly float3 _from;
        private readonly float3 _to;
        private readonly quaternion _turn;

        public Relocation(in WorldPose from, in WorldPose to)
        {
            _from = from.Position;
            _to = to.Position;
            _turn = math.normalize(math.mul(to.Rotation, math.conjugate(from.Rotation)));
        }

        public Relocation(float3 from, quaternion fromRotation, float3 to, quaternion toRotation)
        {
            _from = from;
            _to = to;
            _turn = math.normalize(math.mul(toRotation, math.conjugate(fromRotation)));
        }

        public float3 Point(float3 point) => _to + Direction(point - _from);

        public float3 Direction(float3 direction) => math.rotate(_turn, direction);

        public WorldPose Pose(WorldPose pose)
        {
            pose.Position = Point(pose.Position);
            pose.Rotation = math.normalize(math.mul(_turn, pose.Rotation));
            pose.Linear = math.mul(new float3x3(_turn), pose.Linear);
            return pose;
        }
    }
}
