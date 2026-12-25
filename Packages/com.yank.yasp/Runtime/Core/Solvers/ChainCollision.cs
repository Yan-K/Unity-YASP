using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    public enum ColliderKind : byte
    {
        // Touches nothing.
        None,

        Sphere,
        Capsule,
        Plane
    }

    // The shape of a collider, in the space of its node.
    public struct ColliderSettings
    {
        public ColliderKind Kind;
        public float Radius;

        // Including the round ends.
        public float Height;

        public float3 Position;
        public quaternion Rotation;
        private byte _inside;
        private byte _bonesAsSpheres;

        // Keeps bones inside instead of outside.
        public bool Inside
        {
            readonly get => _inside != 0;
            set => _inside = value ? (byte)1 : (byte)0;
        }

        // Only the ends of bones collide, as balls.
        public bool BonesAsSpheres
        {
            readonly get => _bonesAsSpheres != 0;
            set => _bonesAsSpheres = value ? (byte)1 : (byte)0;
        }
    }

    // A collider where it is in one step. Positions are in the same space as World: relative to the origin of the block.
    public struct PlacedCollider
    {
        public ColliderKind Kind;
        public float3 Center;

        // Length 1. Along the capsule, or to the outside of the plane.
        public float3 Up;

        public float Radius;

        // From the center to the middle of a round end.
        public float HalfHeight;

        private byte _inside;
        private byte _bonesAsSpheres;

        public bool Inside
        {
            readonly get => _inside != 0;
            set => _inside = value ? (byte)1 : (byte)0;
        }

        public bool BonesAsSpheres
        {
            readonly get => _bonesAsSpheres != 0;
            set => _bonesAsSpheres = value ? (byte)1 : (byte)0;
        }
    }

    // What colliders have to know of a bone, in meters and in the space of PlacedCollider.
    internal struct CollidingBone
    {
        public float3 Start;

        // rA and rB of collision.md C5, already scaled.
        public float StartRadius;
        public float EndRadius;

        // What the length is kept between (C10). Both are the length of the rest pose if the bone can't stretch.
        public float Shortest;
        public float Longest;
    }

    // Colliders, collision.md C1 to C11, for a single bone and a single collider. Nothing here knows about chains or steps.
    internal static class ChainCollision
    {
        // C2. What is left of the velocity of a bone that was pushed, by any number of colliders. Only for the simple rules.
        public const float KeptVelocity = 0.75f;

        // In meters. Anything shorter has no direction.
        private const float kShortest = 1e-8f;

        // In meters. Closer than this, the way from one line to the other is mostly rounding errors.
        private const float kCrossing = 1e-4f;

        // C1, in meters. Closer than this, a bone is in the very middle of a collider.
        private const float kMiddle = 1e-6f;

        // Squares of the sine of an angle. Below the first one lines are parallel, and below the second one it isn't clear enough
        // which way is across both of them.
        private const float kParallel = 1e-12f;
        private const float kNearlyParallel = 1e-6f;

        // Far more than the rounding errors of everything below, as a part of the numbers that go into it.
        private const float kRounding = 1e-5f;

        // C4. Node is the world pose of the collider's node at the end of the step.
        //
        // The Scene view and the acceptance tests get the shape from here too.
        // Negative scale wasn't measured. The rotation is mirrored like the one of a child of the node.
        public static PlacedCollider Place(in ColliderSettings settings, in WorldPose node)
        {
            if (settings.Kind == ColliderKind.None) return default;
            float size = math.cmax(math.abs(node.LossyScale));
            float3 up = math.rotate(math.mul(node.Rotation, node.Mirrored(settings.Rotation)), math.up());
            return new PlacedCollider
            {
                Kind = settings.Kind,
                Center = node.TransformPoint(settings.Position),
                Up = math.normalizesafe(up, math.up()),
                Radius = settings.Radius * size,
                HalfHeight = settings.Kind == ColliderKind.Capsule ? math.max(0f, settings.Height / 2f - settings.Radius) * size : 0f,
                Inside = settings.Inside,
                BonesAsSpheres = settings.BonesAsSpheres
            };
        }

        // Moves the end of the bone out of the collider, or into it. False if it didn't have to: nothing has changed then.
        // Called for one collider after the other, so direction and length are what the ones before left.
        //
        // direction: from Start to the end of the bone, length 1 before and after.
        // length: of the bone, in meters.
        public static bool Push(in PlacedCollider collider, in CollidingBone bone, ref float3 direction, ref float length)
        {
            if (IsOutOfReach(collider, bone, direction, length) || !Touches(collider, bone, direction, length, out float3 way, out float depth)) return false;

            float3 end = length * direction + depth * way;
            float distance = math.length(end);
            if (!(distance < float.PositiveInfinity)) return false;
            if (distance > kShortest) direction = end / distance;

            // C10: a push can make the bone shorter, but never longer.
            length = math.clamp(math.min(length, distance), bone.Shortest, bone.Longest);
            return true;
        }

        // How far the collider wants to move the end of the bone, and which way. Where a collider touches the bone closer to its
        // start, the end still moves only by the depth there. The bone keeps some of that depth, also because nothing is done twice.
        //
        // The way is zero for a bone that is already where Inside wants it. Then it counts as touched but doesn't move.
        public static bool Touches(in PlacedCollider collider, in CollidingBone bone, float3 direction, float length, out float3 way, out float depth)
        {
            way = float3.zero;
            depth = 0f;
            if (collider.Kind == ColliderKind.None) return false;

            // Everything from here on is relative to the start of the bone.
            float3 center = collider.Center - bone.Start;
            float3 end = length * direction;
            if (collider.Kind == ColliderKind.Plane)
            {
                // C7. Only the end, also when the bone has no radius. Inside makes no difference.
                way = collider.Up;
                depth = bone.EndRadius - math.dot(end - center, collider.Up);
                return depth > 0f;
            }

            if (collider.Inside)
            {
                // C8. Both shapes bulge outwards, so the whole bone is inside when its ends are, and only one of them can move.
                // The end of a bone that is thicker than the collider goes to the middle. This is different from what was measured: there it
                // jumps from one side of the middle to the other in every step, and never comes to rest.
                float3 back = NearestOnLine(collider, center, end) - end;
                float farness = math.length(back);
                if (farness > kShortest) way = back / farness;
                depth = farness - math.max(0f, collider.Radius - bone.EndRadius);
                return depth > 0f;
            }

            // C5. Only from the outside.
            if (bone.StartRadius <= 0f && bone.EndRadius <= 0f) return false;

            // C1, and C9 for spheres. The bone only begins at its own radius (C5), so that it doesn't reach back over the joint.
            float first = collider.BonesAsSpheres ? length : math.min(bone.StartRadius, length);
            float along = FindClosest(collider, center, direction, first, length, out float3 across);
            float radius = along < length ? math.lerp(bone.StartRadius, bone.EndRadius, along / length) : bone.EndRadius;
            float3 point = along * direction;
            float3 away = point - NearestOnLine(collider, center, point);
            float distance = math.length(away);
            // Where nothing else says which way is out, it's always the same one.
            if (distance < kCrossing && math.any(across != 0f)) way = math.dot(across, away) < 0f ? -across : across;
            else way = distance < kMiddle ? math.right() : away / distance;
            depth = collider.Radius + radius - distance;
            return depth > 0f;
        }

        // Where the part of the bone from first to last, in meters from its start, is closest to the line of the collider.
        // Across: the way out where the two lines pass each other, and zero where an end of one of them is the closest.
        //
        // This is different from what collision.md, C6, measured: there only the end of the bone decides which point of a capsule
        // counts, and a bone that crosses it isn't pushed out far enough. The user decided to use the real distance (2026-12-19).
        // For a sphere both are the same.
        private static float FindClosest(in PlacedCollider collider, float3 center, float3 direction, float first, float last, out float3 across)
        {
            across = float3.zero;
            float3 normal = math.cross(direction, collider.Up);
            float square = math.lengthsq(normal);

            // Between parallel lines the distance is the same everywhere, so the end of the bone will do.
            float endless = square > kParallel ? math.dot(math.cross(center, collider.Up), normal) / square : last;
            float along = math.clamp(endless, first, last);
            float3 point = along * direction;
            if (math.abs(math.dot(point - center, collider.Up)) >= collider.HalfHeight)
            {
                // Closest to an end of the capsule, and that can be another part of the bone.
                return math.clamp(math.dot(NearestOnLine(collider, center, point), direction), first, last);
            }
            if (along == endless && square > kNearlyParallel) across = normal / math.sqrt(square);
            return along;
        }

        private static float3 NearestOnLine(in PlacedCollider collider, float3 center, float3 point) =>
            center + math.clamp(math.dot(point - center, collider.Up), -collider.HalfHeight, collider.HalfHeight) * collider.Up;

        // Most colliders are nowhere near the bone, and this takes less time than Touches. It can't be true when Touches would be:
        // it allows for rounding errors, which grow with the distance from the origin.
        public static bool IsOutOfReach(in PlacedCollider collider, in CollidingBone bone, float3 direction, float length)
        {
            if (collider.Kind == ColliderKind.Plane || collider.Inside) return false;
            float half = length / 2f;
            float reach = collider.HalfHeight + collider.Radius + half + math.max(bone.StartRadius, bone.EndRadius);
            reach += kRounding * (reach + math.cmax(math.abs(bone.Start)));
            return math.lengthsq(collider.Center - bone.Start - half * direction) > reach * reach;
        }
    }
}
