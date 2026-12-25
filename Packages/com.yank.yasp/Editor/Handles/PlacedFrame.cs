using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // A position and rotation that a component stores in the local space of an object. Follows the same rules as a child of that
    // object, also below uneven and negative scale.
    internal readonly struct PlacedFrame
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;

        // How large one meter of the object is in the world, along its longest axis. The same as in ChainCollision.Place.
        public readonly float Scale;

        private readonly WorldPose _space;

        public PlacedFrame(Transform space, Vector3 localPosition, Vector3 localDegrees) : this(Pose(space), localPosition, localDegrees)
        {
        }

        public PlacedFrame(in WorldPose space, Vector3 localPosition, Vector3 localDegrees)
        {
            _space = space;
            WorldPose pose = space.Child(new LocalPose(localPosition, quaternion.EulerZXY(math.radians(localDegrees)), 1f));
            Position = pose.Position;
            Rotation = pose.Rotation;
            Scale = math.cmax(math.abs(space.LossyScale));
        }

        // Without size, nothing can be turned back into local values.
        public bool IsUsable => math.abs(math.determinant(_space.Linear)) > 1e-18f;

        public Vector3 ToLocalPosition(Vector3 world) => math.mul(math.inverse(_space.Linear), (float3)world - _space.Position);

        public Quaternion ToLocalRotation(Quaternion world)
        {
            quaternion turned = math.mul(math.inverse(_space.Rotation), world);
            // The opposite of what Child does: mirrored axes turn the other way.
            return new quaternion(turned.value * new float4(_space.Mirror.yzx * _space.Mirror.zxy, 1f));
        }

        public static WorldPose Pose(Transform space) => WorldPose.FromMatrix(space.localToWorldMatrix, space.rotation);
    }
}
