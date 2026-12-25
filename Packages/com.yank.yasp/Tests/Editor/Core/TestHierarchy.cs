using System;
using System.Collections.Generic;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    public enum HierarchyShape
    {
        // Uneven scale below rotated parents, so almost every node is skewed.
        Skewed,
        ExtremeSkew,
        Mirrored,
        ZeroScale,
        Deep,
        FarAway
    }

    // Random local poses for a hierarchy, the same every time for the same seed. Parents come before their children.
    public sealed class TestHierarchy
    {
        public readonly int[] Parents;
        public readonly LocalPose[] Local;

        public TestHierarchy(HierarchyShape shape, uint seed)
        {
            var random = new Random(seed * 7919 + (uint)shape + 1);
            int count = shape == HierarchyShape.Deep ? 200 : 40;
            Parents = new int[count];
            Local = new LocalPose[count];
            for (int i = 0; i < count; i++)
            {
                Parents[i] = i == 0 ? -1 : shape == HierarchyShape.Deep ? i - 1 : random.NextInt(math.max(0, i - 6), i);
                Local[i] = new LocalPose(random.NextFloat3(-2f, 2f), random.NextQuaternionRotation(), Scale(shape, ref random));
            }
            if (shape == HierarchyShape.FarAway) Local[0].Position = new float3(1000000f, -50000f, 2000000f);
        }

        public SimDescription Describe()
        {
            var description = new SimDescription();
            for (int i = 0; i < Parents.Length; i++)
                description.Nodes.Add(new NodeDescription { Parent = Parents[i], Rest = Local[i] });
            return description;
        }

        private static float3 Scale(HierarchyShape shape, ref Random random)
        {
            switch (shape)
            {
                case HierarchyShape.ExtremeSkew:
                    return math.exp(random.NextFloat3(-3f, 3f));
                case HierarchyShape.Mirrored:
                    return math.exp(random.NextFloat3(-0.5f, 0.5f)) * math.select(new float3(1f), new float3(-1f), random.NextBool3());
                case HierarchyShape.ZeroScale:
                    return math.select(math.exp(random.NextFloat3(-0.5f, 0.5f)), float3.zero, random.NextFloat3() < 0.1f);
                case HierarchyShape.Deep:
                    return math.exp(random.NextFloat3(-0.05f, 0.05f));
                default:
                    return math.exp(random.NextFloat3(-0.5f, 0.5f));
            }
        }
    }

    // How far two correct ways of working out the same world pose can be apart, from rounding alone.
    //
    // Both multiply one level after the other. Each level rounds a dozen or so times, each time by up to kRounding of the
    // numbers involved, and both sides do that. Those roundings mostly cancel out, so kStepsPerLevel is for both sides together.
    // Compared with double precision, Core uses about half of it.
    public sealed class RoundingBounds
    {
        // Half the distance from 1 to the next float.
        public const float kRounding = 1f / (1 << 24);

        public const float kStepsPerLevel = 16f;

        public readonly float[] Rotation;
        public readonly float[] Linear;
        public readonly float[] Position;

        // World positions are the correct ones to within a few roundings. The origin is the one given to the simulation:
        // only distances from there add up, and the large world position is rounded just once on each side.
        public RoundingBounds(IReadOnlyList<int> parents, IReadOnlyList<LocalPose> local, Func<int, float3> worldPosition, float3 origin)
        {
            int count = parents.Count;
            Rotation = new float[count];
            Linear = new float[count];
            Position = new float[count];
            var largestScale = new float[count];
            var offset = new float[count];
            for (int i = 0; i < count; i++)
            {
                int parent = parents[i];
                float distance = math.length(local[i].Position - (parent < 0 ? origin : float3.zero));
                float parentScale = parent < 0 ? 1f : largestScale[parent];
                largestScale[i] = parentScale * math.cmax(math.abs(local[i].Scale));
                Rotation[i] = (parent < 0 ? 0f : Rotation[parent]) + kStepsPerLevel * kRounding;
                Linear[i] = Rotation[i] * largestScale[i];
                offset[i] = (parent < 0 ? 0f : offset[parent]) + Rotation[i] * parentScale * distance +
                    kRounding * math.length(worldPosition(i) - origin);
                Position[i] = offset[i] + 2f * kRounding * math.length(worldPosition(i));
            }
        }
    }
}
