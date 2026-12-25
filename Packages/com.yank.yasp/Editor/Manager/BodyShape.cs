using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // The collider that Body Setup gives a part, with the values of a YaspCollider on its bone.
    internal struct BodyShape
    {
        // Sizes and places that differ less than this part of the radius count as the same, so that rounding doesn't matter.
        private const float kTolerance = 0.01f;
        private const float kAngleTolerance = 0.5f;
        private const float kDigits = 0.001f;

        public bool IsValid;

        // From the vertices of a mesh. Otherwise from the height of the character.
        public bool IsMeasured;

        public ColliderShape Shape;
        public float Radius;
        public float Height;
        public Vector3 Position;
        public Vector3 RotationDegrees;

        // A shape in the world around the bone: center is the offset from the bone, axis the direction of a capsule.
        public static BodyShape FromWorld(Transform bone, ColliderShape shape, float3 center, float3 axis, float radius, float height, bool isMeasured)
        {
            WorldPose pose = PlacedFrame.Pose(bone);
            float size = math.cmax(math.abs(pose.LossyScale));
            if (!(size > 1e-12f) || !(math.abs(math.determinant(pose.Linear)) > 1e-30f)) return default;
            float local = radius / size, digits = local * kDigits;
            var result = new BodyShape
            {
                IsValid = true,
                IsMeasured = isMeasured,
                Shape = shape,
                Radius = Round(local, digits),
                Height = Round(shape == ColliderShape.Capsule ? height / size : local * 2f, digits)
            };
            float3 position = math.mul(math.inverse(pose.Linear), center);
            result.Position = new Vector3(Round(position.x, digits), Round(position.y, digits), Round(position.z, digits));
            if (shape != ColliderShape.Capsule) return result;

            // Around Z first, then X, like the Inspector of a Transform. Y stays 0, as a capsule looks the same all the way around.
            float3 up = math.normalizesafe(math.rotate(math.conjugate(pose.Rotation), axis), math.up());
            float x = math.degrees(math.atan2(up.z, up.y)), z = math.degrees(math.asin(math.clamp(-up.x, -1f, 1f)));
            // Mirrored axes turn the other way.
            float3 turn = pose.Mirror.yzx * pose.Mirror.zxy;
            result.RotationDegrees = new Vector3(Round(x * turn.x, 0.1f), 0f, Round(z * turn.z, 0.1f));
            return result;
        }

        // Whether the collider has this size and place.
        public bool Matches(YaspCollider collider)
        {
            if (!IsValid || collider.Shape != Shape) return false;
            float tolerance = Mathf.Max(Radius * kTolerance, 1e-12f);
            if (Mathf.Abs(collider.Radius - Radius) > tolerance || (collider.Position - Position).magnitude > tolerance) return false;
            if (Shape != ColliderShape.Capsule) return true;
            if (Mathf.Abs(collider.Height - Height) > tolerance) return false;
            float3 a = math.rotate(quaternion.EulerZXY(math.radians((float3)collider.RotationDegrees)), math.up());
            float3 b = math.rotate(quaternion.EulerZXY(math.radians((float3)RotationDegrees)), math.up());
            return math.degrees(math.acos(math.clamp(math.dot(a, b), -1f, 1f))) <= kAngleTolerance;
        }

        // Everything about the size and the place. Global and the other options stay as they are.
        public void WriteTo(YaspCollider collider)
        {
            collider.Shape = Shape;
            collider.Radius = Radius;
            collider.Height = Height;
            collider.Position = Position;
            collider.RotationDegrees = RotationDegrees;
        }

        // To about a thousandth of the radius, which is easier to read in the Inspector. Adding 0 turns -0 into 0.
        private static float Round(float value, float precision) => (precision >= 1e-6f ? HandleMath.Tidy(value, precision) : value) + 0f;
    }
}
