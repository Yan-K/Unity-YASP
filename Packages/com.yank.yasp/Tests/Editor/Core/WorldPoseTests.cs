using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    public class WorldPoseTests
    {
        private const int kSeeds = 50;

        [Test]
        public void LinearIsTheProductOfAllLevels([Values] HierarchyShape shape)
        {
            for (uint seed = 1; seed <= kSeeds; seed++)
            {
                var hierarchy = new TestHierarchy(shape, seed);
                WorldPose[] world = World(hierarchy);
                var bounds = new RoundingBounds(hierarchy.Parents, hierarchy.Local, i => world[i].Position, float3.zero);
                var matrices = new double4x4[world.Length];
                for (int i = 0; i < world.Length; i++)
                {
                    matrices[i] = Matrix(hierarchy.Local[i]);
                    if (hierarchy.Parents[i] >= 0) matrices[i] = math.mul(matrices[hierarchy.Parents[i]], matrices[i]);

                    // Compared with exact values, so only one side rounds.
                    string what = $"Seed {seed}, node {i}";
                    PoseAssert.Near((float3)matrices[i].c0.xyz, world[i].Linear.c0, bounds.Linear[i] / 2f, what + " x axis");
                    PoseAssert.Near((float3)matrices[i].c1.xyz, world[i].Linear.c1, bounds.Linear[i] / 2f, what + " y axis");
                    PoseAssert.Near((float3)matrices[i].c2.xyz, world[i].Linear.c2, bounds.Linear[i] / 2f, what + " z axis");
                    PoseAssert.Near((float3)matrices[i].c3.xyz, world[i].Position, bounds.Position[i] / 2f, what + " position");
                }
            }
        }

        [Test]
        public void RotationAndScaleRebuildLinearWithoutSkew()
        {
            var random = new Random(1);
            for (int i = 0; i < 100; i++)
            {
                // Uneven and mirrored scale only on the last level.
                float3 scale = random.NextFloat3(-2f, 2f);
                WorldPose pose = WorldPose.Identity
                    .Child(new LocalPose(random.NextFloat3(), random.NextQuaternionRotation(), random.NextFloat(0.5f, 2f)))
                    .Child(new LocalPose(random.NextFloat3(), random.NextQuaternionRotation(), scale));
                float3x3 rebuilt = math.mul(new float3x3(pose.Rotation), float3x3.Scale(pose.LossyScale));
                PoseAssert.Near(rebuilt, pose.Linear, 1e-5f, "Pose " + i);
            }
        }

        [Test]
        public void MirroredParentTurnsTheChildTheOtherWay()
        {
            WorldPose parent = WorldPose.Identity.Child(new LocalPose(float3.zero, quaternion.identity, new float3(-1f, 1f, 1f)));
            WorldPose child = parent.Child(new LocalPose(float3.zero, quaternion.RotateY(0.5f), 1f));
            PoseAssert.Near(quaternion.RotateY(-0.5f), child.Rotation, 1e-6f, "Around an axis in the mirror");
            child = parent.Child(new LocalPose(float3.zero, quaternion.RotateX(0.5f), 1f));
            PoseAssert.Near(quaternion.RotateX(0.5f), child.Rotation, 1e-6f, "Around the axis that is mirrored");
        }

        [Test]
        public void FromMatrixFindsTheMirroredAxes([Values] HierarchyShape shape)
        {
            for (uint seed = 1; seed <= kSeeds; seed++)
            {
                // Node 1 is a child of node 0: two levels of scale.
                WorldPose expected = World(new TestHierarchy(shape, seed))[1];
                WorldPose actual = WorldPose.FromMatrix(expected.ToMatrix(), expected.Rotation);
                Assert.AreEqual(expected.Mirror, actual.Mirror, "Seed " + seed);
            }
        }

        internal static WorldPose[] World(TestHierarchy hierarchy)
        {
            var world = new WorldPose[hierarchy.Parents.Length];
            for (int i = 0; i < world.Length; i++)
                world[i] = (hierarchy.Parents[i] < 0 ? WorldPose.Identity : world[hierarchy.Parents[i]]).Child(hierarchy.Local[i]);
            return world;
        }

        // The same as float4x4.TRS, in double precision.
        private static double4x4 Matrix(in LocalPose pose)
        {
            double4 q = math.normalize((double4)pose.Rotation.value);
            double3 s = pose.Scale;
            return new double4x4(
                new double4(1 - 2 * (q.y * q.y + q.z * q.z), 2 * (q.x * q.y + q.z * q.w), 2 * (q.x * q.z - q.y * q.w), 0) * s.x,
                new double4(2 * (q.x * q.y - q.z * q.w), 1 - 2 * (q.x * q.x + q.z * q.z), 2 * (q.y * q.z + q.x * q.w), 0) * s.y,
                new double4(2 * (q.x * q.z + q.y * q.w), 2 * (q.y * q.z - q.x * q.w), 1 - 2 * (q.x * q.x + q.y * q.y), 0) * s.z,
                new double4(pose.Position, 1));
        }
    }
}
