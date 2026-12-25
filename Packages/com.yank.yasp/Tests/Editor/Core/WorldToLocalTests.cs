using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    public class WorldToLocalTests
    {
        private const int kSeeds = 50;

        [Test]
        public void DirectionsComeBackInTheWorld([Values(HierarchyShape.Skewed, HierarchyShape.Mirrored, HierarchyShape.FarAway)] HierarchyShape shape)
        {
            for (uint seed = 1; seed <= kSeeds; seed++)
            {
                var random = new Random(seed);
                foreach (WorldPose parent in WorldPoseTests.World(new TestHierarchy(shape, seed)))
                {
                    float3 wanted = random.NextFloat3Direction();
                    float3 local = WorldToLocal.Direction(parent, wanted);
                    Assert.AreEqual(1f, math.length(local), 1e-5f);
                    PoseAssert.Near(wanted, math.normalize(math.mul(parent.Linear, local)), 1e-3f, $"Seed {seed}");
                }
            }
        }

        // chain.md, N9, event-013. The numbers there belong to a Y scale of 0.5.
        [Test]
        public void UnevenScaleChangesAngles()
        {
            WorldPose parent = WorldPose.Identity.Child(new LocalPose(float3.zero, quaternion.RotateZ(math.radians(3.80f)), new float3(1f, 0.5f, 1f)));
            float3 local = WorldToLocal.Direction(parent, math.rotate(quaternion.RotateZ(math.radians(-3.03f)), new float3(1f, 0f, 0f)));
            Assert.AreEqual(-13.47f, math.degrees(math.atan2(local.y, local.x)), 0.01f);
        }

        [Test]
        public void DirectionsStayFiniteInFlatParents([Values(0f, 1e-30f, 1e30f)] float size, [Values] bool even)
        {
            var random = new Random(5);
            for (int i = 0; i < 50; i++)
            {
                var pose = new LocalPose(float3.zero, random.NextQuaternionRotation(), even ? (float3)size : new float3(1f, size, -2f));
                float3 local = WorldToLocal.Direction(WorldPose.Identity.Child(pose), random.NextFloat3Direction());
                Assert.AreEqual(1f, math.length(local), 1e-5f);
            }
        }

        // Below a zero scale it can't always be reached. FlatParentGetsAsCloseAsPossible covers that.
        [Test]
        public void ReachesTheWantedWorldPose(
            [Values(HierarchyShape.Skewed, HierarchyShape.ExtremeSkew, HierarchyShape.Mirrored, HierarchyShape.Deep, HierarchyShape.FarAway)]
            HierarchyShape shape)
        {
            int reached = 0;
            for (uint seed = 1; seed <= kSeeds; seed++)
            {
                var hierarchy = new TestHierarchy(shape, seed);
                WorldPose[] world = WorldPoseTests.World(hierarchy);
                var random = new Random(seed);
                for (int i = 1; i < world.Length; i++)
                {
                    WorldPose parent = world[hierarchy.Parents[i]];
                    float3 position = world[i].Position + random.NextFloat3(-3f, 3f);
                    quaternion rotation = random.NextQuaternionRotation();
                    float3 scale = random.NextFloat3(-2f, 2f);

                    SimErrors errors = SimErrors.None;
                    LocalPose local = hierarchy.Local[i];
                    local.Position = WorldToLocal.Position(parent, position, local.Position, ref errors);
                    local.Rotation = WorldToLocal.Rotation(parent, rotation);
                    local.Scale = WorldToLocal.Scale(parent, local.Rotation, scale, local.Scale, ref errors);

                    // Many levels of extreme scale really do end up flat. Nothing else may.
                    if (shape == HierarchyShape.ExtremeSkew && errors != SimErrors.None) continue;
                    Assert.AreEqual(SimErrors.None, errors);
                    reached++;

                    LocalPose before = hierarchy.Local[i];
                    hierarchy.Local[i] = local;
                    var bounds = new RoundingBounds(hierarchy.Parents, hierarchy.Local, n => world[n].Position, float3.zero);
                    hierarchy.Local[i] = before;
                    WorldPose result = parent.Child(local);
                    string what = $"Seed {seed}, node {i}";
                    PoseAssert.Near(position, result.Position, bounds.Position[i], what + " position");
                    PoseAssert.Near(rotation, result.Rotation, bounds.Rotation[i], what + " rotation");
                    PoseAssert.Near(scale, result.LossyScale, bounds.Linear[i], what + " lossy scale");
                }
            }
            Assert.Greater(reached, 500);
        }

        [Test]
        public void AxisScaledToZeroKeepsItsValue()
        {
            WorldPose parent = WorldPose.Identity.Child(new LocalPose(new float3(1f, 2f, 3f), quaternion.identity, new float3(2f, 0f, 4f)));
            var current = new float3(5f, 6f, 7f);
            SimErrors errors = SimErrors.None;
            PoseAssert.Near(new float3(4f, 6f, 2f), WorldToLocal.Position(parent, new float3(9f, 9f, 11f), current, ref errors), 1e-5f, "Position");
            Assert.AreEqual(SimErrors.CollapsedScale, errors);

            errors = SimErrors.None;
            PoseAssert.Near(new float3(0.5f, 6f, 0.25f), WorldToLocal.Scale(parent, quaternion.identity, 1f, current, ref errors), 1e-5f, "Scale");
            Assert.AreEqual(SimErrors.CollapsedScale, errors);
        }

        [Test]
        public void EverythingScaledToZeroKeepsItsValue()
        {
            WorldPose parent = WorldPose.Identity.Child(new LocalPose(float3.zero, quaternion.RotateX(1f), 0f));
            var current = new float3(5f, 6f, 7f);
            SimErrors errors = SimErrors.None;
            Assert.AreEqual(current, WorldToLocal.Position(parent, 1f, current, ref errors));
            Assert.AreEqual(SimErrors.CollapsedScale, errors);
            Assert.AreEqual(current, WorldToLocal.Scale(parent, quaternion.RotateZ(1f), 1f, current, ref errors));
        }

        // Flat in a direction that isn't one of the axes, which rotated levels below a zero scale give.
        [Test]
        public void FlatParentGetsAsCloseAsPossible([Values(0f, 1e-9f, 1e-7f)] float thickness)
        {
            var random = new Random(3);
            for (int i = 0; i < 1000; i++)
            {
                quaternion plane = random.NextQuaternionRotation();
                WorldPose parent = WorldPose.Identity
                    .Child(new LocalPose(random.NextFloat3(-2f, 2f), plane, new float3(random.NextFloat2(0.3f, 3f), thickness)))
                    .Child(new LocalPose(random.NextFloat3(-2f, 2f), random.NextQuaternionRotation(), random.NextFloat3(0.3f, 3f)));
                float3 wanted = random.NextFloat3(-5f, 5f);
                float3 current = random.NextFloat3(-5f, 5f);
                SimErrors errors = SimErrors.None;
                float3 local = WorldToLocal.Position(parent, wanted, current, ref errors);

                // All that's left is the part that sticks out of the plane. The numbers involved go up to about 100.
                float3 missing = wanted - parent.TransformPoint(local);
                float3 outOfPlane = math.mul(plane, new float3(0f, 0f, 1f));
                PoseAssert.Near(outOfPlane * math.dot(missing, outOfPlane), missing, 3e-5f, "Case " + i);
                Assert.Less(math.length(local), 1000f, "Case " + i);
                Assert.AreEqual(SimErrors.CollapsedScale, errors, "Case " + i);
            }
        }

        [Test]
        public void WorksInsideAJob([Values(RunMode.JobsWithoutBurst, RunMode.JobsWithBurst)] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            foreach (float scale in new[] { 2f, 0f })
            {
                WorldPose parent = WorldPose.Identity.Child(new LocalPose(1f, quaternion.RotateZ(1f), new float3(scale, -1f, 3f)));
                var wanted = new LocalPose(new float3(4f, 5f, 6f), quaternion.RotateX(1f), 2f);
                using var local = new NativeArray<LocalPose>(new[] { LocalPose.Identity }, Allocator.TempJob);
                using var errors = new NativeArray<SimErrors>(1, Allocator.TempJob);
                new PlaceJob { Parent = parent, Wanted = wanted, Local = local, Errors = errors }.Schedule().Complete();

                LocalPose expected = Place(parent, wanted, LocalPose.Identity, out SimErrors expectedErrors);
                PoseAssert.Near(expected.Position, local[0].Position, 1e-5f, "Position");
                PoseAssert.Near(expected.Rotation, local[0].Rotation, 1e-6f, "Rotation");
                PoseAssert.Near(expected.Scale, local[0].Scale, 1e-5f, "Scale");
                Assert.AreEqual(expectedErrors, errors[0]);
            }
        }

        [Test]
        public void FiniteInputGivesFiniteOutput()
        {
            var random = new Random(4);
            float[] sizes = { 0f, 1e-30f, 1e-20f, 1e-12f, 1e-6f, 1f, 1e6f };
            for (int i = 0; i < 20000; i++)
            {
                WorldPose parent = WorldPose.Identity;
                for (int level = 0; level < 3; level++)
                {
                    var scale = new float3(sizes[random.NextInt(sizes.Length)], sizes[random.NextInt(sizes.Length)], sizes[random.NextInt(sizes.Length)]);
                    parent = parent.Child(new LocalPose(random.NextFloat3(-2f, 2f), random.NextQuaternionRotation(), scale * math.sign(random.NextFloat3(-1f, 1f))));
                }
                SimErrors errors = SimErrors.None;
                quaternion rotation = WorldToLocal.Rotation(parent, random.NextQuaternionRotation());
                var local = new LocalPose(
                    WorldToLocal.Position(parent, random.NextFloat3(-100f, 100f), random.NextFloat3(-5f, 5f), ref errors), rotation,
                    WorldToLocal.Scale(parent, rotation, random.NextFloat3(-2f, 2f), random.NextFloat3(-5f, 5f), ref errors));
                Assert.IsTrue(local.IsFinite, $"Case {i}: {local.Position} {local.Rotation} {local.Scale}, parent {parent.Linear}");
            }
        }

        private static LocalPose Place(in WorldPose parent, in LocalPose wanted, in LocalPose current, out SimErrors errors)
        {
            errors = SimErrors.None;
            quaternion rotation = WorldToLocal.Rotation(parent, wanted.Rotation);
            return new LocalPose(
                WorldToLocal.Position(parent, wanted.Position, current.Position, ref errors), rotation,
                WorldToLocal.Scale(parent, rotation, wanted.Scale, current.Scale, ref errors));
        }

        [BurstCompile]
        private struct PlaceJob : IJob
        {
            public WorldPose Parent;
            public LocalPose Wanted;
            public NativeArray<LocalPose> Local;
            public NativeArray<SimErrors> Errors;

            public void Execute()
            {
                Local[0] = Place(Parent, Wanted, Local[0], out SimErrors errors);
                Errors[0] = errors;
            }
        }
    }
}
