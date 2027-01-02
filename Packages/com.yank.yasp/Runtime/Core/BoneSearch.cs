using System;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // The bone that is closest to a point or a ray.
    public struct FoundBone
    {
        public int Chain;

        // The joint at the end of the bone, for Grab.
        public int Node;

        // The closest place on the middle line of the bone, in world space.
        public float3 Place;

        // From there to the point or the ray, and how much of that is outside of the radius of the bone.
        public float Distance;
        public float Outside;

        // How far away that is along the ray. 0 for a point.
        public float Depth;

        // For comparing the bones of several chains, and for finding the one in front where the ray goes through more than one.
        public readonly bool IsCloserThan(in FoundBone other)
        {
            if (Outside != other.Outside) return Outside < other.Outside;
            return Depth != other.Depth ? Depth < other.Depth : Distance < other.Distance;
        }
    }

    // The closest places between a bone and something else. Pure geometry: nothing here knows about a simulation.
    public static class BoneSearch
    {
        // Squares of lengths, and of the sine of an angle. Below them, a bone has no direction, and a ray goes along the bone.
        private const float kShortest = 1e-16f;
        private const float kParallel = 1e-8f;

        // Along: 0 is the start of the bone, and 1 the end. The result is the distance.
        public static float FindClosest(float3 start, float3 end, float3 point, out float along)
        {
            float3 bone = end - start;
            float square = math.lengthsq(bone);
            along = square > kShortest ? math.saturate(math.dot(point - start, bone) / square) : 0f;
            return math.distance(start + along * bone, point);
        }

        // The ray ends at its origin, and goes on forever in the other direction. Direction has the length 1. Depth goes along the ray.
        public static float FindClosest(float3 start, float3 end, float3 origin, float3 direction, out float along, out float depth)
        {
            float3 bone = end - start;
            float3 offset = start - origin;
            float square = math.lengthsq(bone);
            float ahead = math.dot(bone, direction);
            float across = square - ahead * ahead;
            along = across > kParallel * square && square > kShortest ? math.saturate((ahead * math.dot(direction, offset) - math.dot(bone, offset)) / across) : 0f;
            depth = math.dot(direction, offset + along * bone);
            if (depth >= 0f) return math.distance(offset + along * bone, depth * direction);

            // Only the origin of the ray counts for bones behind it.
            depth = 0f;
            return FindClosest(start, end, origin, out along);
        }
    }

    public sealed partial class SimBlock
    {
        // Whether Grab can move this joint: there is a bone above it that can turn.
        public bool CanBeMoved(int chain, int node)
        {
            int joint = FindJoint(chain, node);
            Complete();
            return CanBeMoved(joint);
        }

        // The closest bone of this chain that Grab can move, as it was shown last. Reach: how far away its surface can be. False if there is none.
        public bool TryFindBone(int chain, float3 point, float reach, out FoundBone found) => TryFindBone(chain, point, float3.zero, reach, out found);

        // The same for a ray, for example from a camera through the mouse. Where it goes through several bones, the first one counts.
        public bool TryFindBoneOnRay(int chain, float3 origin, float3 direction, float reach, out FoundBone found)
        {
            direction = math.normalizesafe(direction);
            if (math.any(direction != 0f)) return TryFindBone(chain, origin, direction, reach, out found);
            found = default;
            return false;
        }

        // Without a direction it's a point.
        private bool TryFindBone(int chain, float3 origin, float3 direction, float reach, out FoundBone found)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            origin -= _data.Origin;
            found = default;
            bool any = false;
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                if (!CanBeMoved(i)) continue;
                int parent = _data.Joints[i].Parent;
                WorldPose world = _data.World[_data.Joints[parent].Node];
                float3 start = world.Position;
                float3 end = _data.World[_data.Joints[i].Node].Position;
                var bone = new FoundBone { Chain = chain, Node = _data.Joints[i].Node };
                float along;
                if (math.any(direction != 0f)) bone.Distance = BoneSearch.FindClosest(start, end, origin, direction, out along, out bone.Depth);
                else bone.Distance = BoneSearch.FindClosest(start, end, origin, out along);
                JointSettings settings = _data.JointSettings[parent];
                float radius = math.lerp(settings.StartRadius, settings.EndRadius, along) * math.cmax(math.abs(world.LossyScale));
                bone.Outside = math.max(0f, bone.Distance - radius);
                bone.Place = math.lerp(start, end, along) + _data.Origin;
                if (!(bone.Outside <= reach) || (any && !bone.IsCloserThan(found))) continue;
                found = bone;
                any = true;
            }
            return any;
        }

        private bool CanBeMoved(int joint)
        {
            for (int above = _data.Joints[joint].Parent; above >= 0; above = _data.Joints[above].Parent)
                if (_data.Joints[above].End >= 0 && !JointPin.IsFixed(_data, above)) return true;
            return false;
        }
    }
}
