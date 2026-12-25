using System;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    [Flags]
    public enum PoseParts : byte
    {
        None = 0,
        Position = 1,
        Rotation = 2,
        Scale = 4,
        All = Position | Rotation | Scale
    }

    // Position, rotation and scale relative to the parent: what a scene object stores.
    public struct LocalPose : IEquatable<LocalPose>
    {
        public float3 Position;
        public quaternion Rotation;
        public float3 Scale;

        public LocalPose(float3 position, quaternion rotation, float3 scale)
        {
            Position = position;
            Rotation = rotation;
            Scale = scale;
        }

        public static LocalPose Identity => new LocalPose(float3.zero, quaternion.identity, 1f);

        public readonly bool IsFinite => math.all(math.isfinite(Position)) && math.all(math.isfinite(Rotation.value)) && math.all(math.isfinite(Scale));

        // Exactly the same numbers. Without this, comparing two poses creates garbage.
        public readonly bool Equals(LocalPose other) =>
            Position.Equals(other.Position) && Rotation.Equals(other.Rotation) && Scale.Equals(other.Scale);

        // This pose, but with these parts of another one.
        internal readonly LocalPose With(in LocalPose other, PoseParts parts) => new LocalPose(
            (parts & PoseParts.Position) != 0 ? other.Position : Position,
            (parts & PoseParts.Rotation) != 0 ? other.Rotation : Rotation,
            (parts & PoseParts.Scale) != 0 ? other.Scale : Scale);

        // The jobs expect unit rotations. An all-zero rotation becomes the identity.
        internal readonly LocalPose Normalized => new LocalPose(Position, math.normalizesafe(Rotation, quaternion.identity), Scale);
    }
}
