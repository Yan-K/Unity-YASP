using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    public class PoseBlendTests
    {
        private const float kTolerance = 2e-6f;

        [Test]
        public void EndsAreExact()
        {
            var random = new Random(1);
            for (int i = 0; i < 100; i++)
            {
                LocalPose from = RandomPose(ref random);
                LocalPose to = RandomPose(ref random);
                Assert.AreEqual(from, PoseBlend.Local(from, to, 0f));
                Assert.AreEqual(to, PoseBlend.Local(from, to, 1f));
                WorldPose worldFrom = WorldPose.Identity.Child(from).Child(to);
                WorldPose worldTo = WorldPose.Identity.Child(to).Child(from);
                Assert.AreEqual(worldFrom, PoseBlend.World(worldFrom, worldTo, 0f));
                Assert.AreEqual(worldTo, PoseBlend.World(worldFrom, worldTo, 1f));
            }
        }

        [Test]
        public void TurnsTheShortestWayAtAConstantSpeed([Values(0.01f, 1f, 90f, 179f)] float degrees, [Values] bool negated)
        {
            float angle = math.radians(degrees);
            float3 axis = math.normalize(new float3(1f, 2f, -3f));
            quaternion start = math.normalize(new quaternion(0.1f, -0.7f, 0.3f, 0.5f));
            quaternion end = math.mul(quaternion.AxisAngle(axis, angle), start);

            // The same rotation, but it looks as if it was far away.
            if (negated) end.value = -end.value;
            var from = new LocalPose(float3.zero, start, 1f);
            var to = new LocalPose(float3.zero, end, 1f);
            for (int i = 1; i < 10; i++)
            {
                quaternion expected = math.mul(quaternion.AxisAngle(axis, angle * i / 10f), start);
                PoseAssert.Near(expected, PoseBlend.Local(from, to, i / 10f).Rotation, kTolerance, $"{degrees} degrees, {i}/10");
            }
        }

        [Test]
        public void RotationsStayUnitLength()
        {
            var random = new Random(2);
            for (int i = 0; i < 1000; i++)
            {
                LocalPose from = RandomPose(ref random);
                LocalPose to = RandomPose(ref random);

                // As far apart as two rotations can be, where no way is shorter than the other, and a few degrees apart, where math.slerp is least precise.
                if (i % 3 == 0) to.Rotation = math.normalize(math.mul(from.Rotation, new quaternion(random.NextBool() ? 1f : -1f, 0f, 0f, 0f)));
                if (i % 3 == 1) to.Rotation = math.normalize(math.mul(from.Rotation, quaternion.RotateX(random.NextFloat(0.03f, 0.2f))));
                float t = random.NextFloat();
                Assert.AreEqual(1f, math.length(PoseBlend.Local(from, to, t).Rotation.value), 1e-6f);
                Assert.AreEqual(1f, math.length(PoseBlend.World(WorldPose.Identity.Child(from), WorldPose.Identity.Child(to), t).Rotation.value), 1e-6f);
                Assert.AreEqual(1f, math.length(PoseBlend.Change(from, to).Rotation.value), 1e-6f);
            }
        }

        [Test]
        public void WorldPosesBlendLikeTheLocalPosesBehindThem()
        {
            var random = new Random(3);
            for (int i = 0; i < 100; i++)
            {
                LocalPose from = RandomPose(ref random);
                LocalPose to = RandomPose(ref random);
                // Mirrored on the same axes.
                to.Scale = math.abs(to.Scale) * math.sign(from.Scale);
                float t = random.NextFloat();
                WorldPose expected = WorldPose.Identity.Child(PoseBlend.Local(from, to, t));
                WorldPose blended = PoseBlend.World(WorldPose.Identity.Child(from), WorldPose.Identity.Child(to), t);
                PoseAssert.Near(expected.Position, blended.Position, kTolerance, "Position");
                PoseAssert.Near(expected.Rotation, blended.Rotation, kTolerance, "Rotation");
                PoseAssert.Near(expected.Linear, blended.Linear, 2f * kTolerance, "Linear");
                Assert.AreEqual(expected.Mirror, blended.Mirror);
            }
        }

        // chain.md, N9.
        [Test]
        public void ScaleIsNotBlended()
        {
            var from = new LocalPose(float3.zero, quaternion.identity, 1f);
            var to = new LocalPose(float3.zero, quaternion.RotateZ(1f), new float3(1f, 2f, 3f));
            Assert.AreEqual(to.Scale, PoseBlend.Local(from, to, 0.25f).Scale);
            PoseAssert.Near(to.Scale, PoseBlend.World(WorldPose.Identity.Child(from), WorldPose.Identity.Child(to), 0.25f).LossyScale, 1e-6f, "Scale");
        }

        [Test]
        public void FlippedAxesDoNotPassThroughZero()
        {
            WorldPose from = WorldPose.Identity.Child(new LocalPose(float3.zero, quaternion.identity, 1f));
            WorldPose to = WorldPose.Identity.Child(new LocalPose(new float3(2f, 0f, 0f), quaternion.RotateY(1f), new float3(-1f, 1f, 1f)));
            WorldPose middle = PoseBlend.World(from, to, 0.5f);
            Assert.AreEqual(new float3(1f, 0f, 0f), middle.Position);
            Assert.AreEqual(to.Linear, middle.Linear);
            Assert.AreEqual(to.Rotation, middle.Rotation);
            Assert.AreEqual(to.Mirror, middle.Mirror);
        }

        [Test]
        public void AddingAChangeGivesTheOtherPose()
        {
            var random = new Random(4);
            for (int i = 0; i < 100; i++)
            {
                LocalPose from = RandomPose(ref random);
                LocalPose to = RandomPose(ref random);
                LocalPose added = PoseBlend.Add(from, PoseBlend.Change(from, to));
                PoseAssert.Near(to.Position, added.Position, kTolerance, "Position");
                PoseAssert.Near(to.Rotation, added.Rotation, kTolerance, "Rotation");
                PoseAssert.Near(to.Scale, added.Scale, kTolerance, "Scale");
            }
        }

        private static LocalPose RandomPose(ref Random random) => new LocalPose(
            random.NextFloat3(-2f, 2f),
            random.NextQuaternionRotation(),
            random.NextFloat3(0.3f, 2f) * math.select(new float3(1f), new float3(-1f), random.NextBool3()));
    }
}
