using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using static YanK.Yasp.Editor.Tests.ConstraintRig;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // How the weights of several sources count. C is constraints.md.
    public class SourceBlendTests
    {
        private const float kTolerance = 2e-6f;

        private static readonly ConstraintKind[] kTurning = { ConstraintKind.Rotation, ConstraintKind.Parent };

        // C4. As if the source wasn't in the list, wherever it is.
        [Test]
        public void ASourceWithoutWeightDoesNotTurnTheTarget([ValueSource(nameof(kTurning))] ConstraintKind kind)
        {
            LocalPose away = Turned(0f, 0f, 0f), there = Turned(0f, 90f, 0f);
            AssertTurned(there.Rotation, kind, new[] { away, there, there }, 0f, 0.5f, 0.5f);
            AssertTurned(there.Rotation, kind, new[] { there, away, there }, 0.5f, 0f, 0.5f);
            AssertTurned(there.Rotation, kind, new[] { there, there, away }, 0.5f, 0.5f, 0f);
            AssertTurned(there.Rotation, kind, new[] { away, away, there }, 0f, 0f, 1f);
            AssertTurned(there.Rotation, kind, new[] { away, there, away }, 0f, 1f, 0f);

            LocalPose other = Turned(70f, -20f, 15f), third = Turned(-30f, 10f, 60f);
            quaternion three = Follow(kind, new[] { other, there, third }, 0.3f, 0.2f, 0.5f);
            AssertTurned(three, kind, new[] { away, other, there, third }, 0f, 0.3f, 0.2f, 0.5f);
            AssertTurned(three, kind, new[] { other, away, there, third }, 0.3f, 0f, 0.2f, 0.5f);
            AssertTurned(three, kind, new[] { other, there, third, away }, 0.3f, 0.2f, 0.5f, 0f);
            quaternion two = Follow(kind, new[] { other, third }, 0.3f, 0.5f);
            AssertTurned(two, kind, new[] { away, other, away, third }, 0f, 0.3f, 0f, 0.5f);
            AssertTurned(two, kind, new[] { away, away, other, third }, 0f, 0f, 0.3f, 0.5f);
        }

        // C4. Only the relation between the weights counts.
        [Test]
        public void TheSizeOfAllWeightsDoesNotMatter([ValueSource(nameof(kTurning))] ConstraintKind kind, [Values(1e-25f, 0.01f, 30f, 1e25f)] float size)
        {
            LocalPose[] sources = { Turned(0f, 40f, 0f), Turned(70f, -20f, 15f), Turned(-30f, 10f, 60f) };
            AssertTurned(Follow(kind, sources, 0.3f, 1f, 0.5f), kind, sources, 0.3f * size, size, 0.5f * size);
        }

        // C4. As long as no two of them are 120 degrees or more apart. Otherwise the order can decide which way is the short one.
        [Test]
        public void TheOrderDoesNotMatter([ValueSource(nameof(kTurning))] ConstraintKind kind, [Values(2, 3, 4)] int count)
        {
            var random = new Random((uint)count);
            for (int round = 0; round < 100; round++)
            {
                quaternion middle = random.NextQuaternionRotation();
                var sources = new (LocalPose Pose, float Weight)[count];
                for (int i = 0; i < count; i++)
                {
                    quaternion turn = quaternion.AxisAngle(random.NextFloat3Direction(), math.radians(random.NextFloat(59.9f)));
                    sources[i] = (new LocalPose(random.NextFloat3(-1f, 1f), math.mul(middle, turn), 1f), random.NextFloat(0.05f, 1f));
                }
                quaternion expected = Follow(kind, sources.Select(s => s.Pose).ToArray(), sources.Select(s => s.Weight).ToArray());
                for (int i = 0; i < 5; i++)
                {
                    int[] order = Enumerable.Range(0, count).OrderBy(_ => random.NextFloat()).ToArray();
                    AssertTurned(expected, kind, order.Select(o => sources[o].Pose).ToArray(), order.Select(o => sources[o].Weight).ToArray());
                }
            }
        }

        // C4. This was measured, and both ways to calculate it give the same.
        [Test]
        public void BetweenTwoSourcesItIsAStraightLine([ValueSource(nameof(kTurning))] ConstraintKind kind)
        {
            var random = new Random(1);
            for (int round = 0; round < 200; round++)
            {
                LocalPose first = new LocalPose(0f, random.NextQuaternionRotation(), 1f), second = new LocalPose(0f, random.NextQuaternionRotation(), 1f);
                float2 weights = random.NextFloat2(0.01f, 2f);
                AssertTurned(math.nlerp(first.Rotation, second.Rotation, weights.y / math.csum(weights)), kind, new[] { first, second }, weights.x, weights.y);
            }
        }

        // The last step to 0 changes as little as the one before it.
        [Test]
        public void NothingJumpsWhenAWeightGoesToZero(
            [Values(ConstraintKind.Rotation, ConstraintKind.Parent, ConstraintKind.Scale)] ConstraintKind kind, [Values(0, 1, 2)] int fading)
        {
            LocalPose[] sources =
            {
                new LocalPose(0f, Degrees(0f, 0f, 0f), new float3(1f, 2f, 0.5f)), new LocalPose(0f, Degrees(0f, 90f, 0f), new float3(2f, 1f, 1f)),
                new LocalPose(0f, Degrees(50f, 60f, 0f), new float3(0.7f, 1f, 3f))
            };
            using var rig = new ConstraintRig(kind, sources);
            rig.Constraint.Settings.Offset.Scale = new float3(2f, 0.5f, -1.5f);
            LocalPose last = rig.Run().Local;
            for (int i = 999; i >= 0; i--)
            {
                rig.Scene.Block.SetSourceWeight(0, fading, i / 1000f);
                LocalPose next = rig.Run().Local;
                PoseAssert.Near(last.Rotation, next.Rotation, 0.002f, $"Rotation at {i / 1000f}");
                PoseAssert.Near(last.Scale, next.Scale, 0.05f, $"Scale at {i / 1000f}");
                last = next;
            }
            rig.Scene.Block.SetSourceWeight(0, fading, 1e-6f);
            PoseAssert.Near(last.Rotation, rig.Run().Local.Rotation, 1e-5f, "Almost no weight");
            PoseAssert.Near(last.Scale, rig.Local.Scale, 1e-3f, "Almost no weight");
        }

        // C5, C7b.
        [TestCase(2f, 0f, 1f, 1f)]
        [TestCase(2f, 1f, 0f, 1f)]
        [TestCase(2f, 1f, 1f, 0f)]
        [TestCase(2f, 0f, 0f, 1f)]
        [TestCase(2f, 1f, 1f, 1f)]
        [TestCase(2f, 1f, 1f, 0.05f)]
        [TestCase(2f, 0.3f, 1f, 0.6f)]
        [TestCase(2f, 0.5f, 1f)]
        [TestCase(4f, 0.5f)]
        [TestCase(4f, 0.5f, 0.5f)]
        [TestCase(4f, 0f, 0.5f, 0.5f)]
        [TestCase(4f, 0.5f, 0.5f, 0.5f)]
        [TestCase(4f, 0.1f, 0.5f, 0.2f)]
        [TestCase(1.414214f, 2f, 1f)]
        public void TheScaleOffsetGoesByTheLargestWeight(float expected, params float[] weights)
        {
            LocalPose[] sources = weights.Select(_ => LocalPose.Identity).ToArray();
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, sources).WithSourceWeights(weights);
            rig.Constraint.Settings.Offset.Scale = new float3(2f, 1f, 1f);
            PoseAssert.Near(new float3(expected, 1f, 1f), rig.Run().Local.Scale, 1e-5f, "Scale");
        }

        // Neither suddenly nor slowly. Only the sources themselves count less and less.
        [TestCase(2f, 1f, 1f)]
        [TestCase(2f, 1f, 0.3f)]
        [TestCase(4f, 0.5f)]
        public void TheScaleOffsetStaysTheSameWhileASourceFadesOut(float expected, params float[] others)
        {
            LocalPose[] sources = others.Select(_ => LocalPose.Identity).Prepend(LocalPose.Identity).ToArray();
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, sources).WithSourceWeights(others.Prepend(0.2f).ToArray());
            rig.Constraint.Settings.Offset.Scale = new float3(2f, 1f, 1f);
            for (int i = 200; i >= 0; i--)
            {
                rig.Scene.Block.SetSourceWeight(0, 0, i / 1000f);
                PoseAssert.Near(new float3(expected, 1f, 1f), rig.Run().Local.Scale, 1e-5f, $"Scale at {i / 1000f}");
            }
        }

        // The offset gets stronger and stronger then, as with a single source. Without any weight at all there is only the rest pose.
        [Test]
        public void NothingBreaksWhenAllWeightsGoToZero()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, LocalPose.Identity, LocalPose.Identity).WithSourceWeights(0.2f, 0.1f);
            rig.Constraint.Settings.Offset.Scale = new float3(1.1f, 1f, 1f);
            rig.Constraint.Settings.Rest.Scale = new float3(3f, 1f, 1f);
            float last = rig.Run().Local.Scale.x;
            for (int i = 199; i >= 20; i--)
            {
                rig.Scene.Block.SetSourceWeight(0, 0, i / 1000f);
                rig.Scene.Block.SetSourceWeight(0, 1, i / 2000f);
                float next = rig.Run().Local.Scale.x;
                Assert.AreEqual(1f, next / last, 0.3f, $"Scale at {i / 1000f}");
                Assert.Greater(next, last);
                last = next;
            }
            rig.Scene.Block.SetSourceWeight(0, 0, 0f);
            rig.Scene.Block.SetSourceWeight(0, 1, 0f);
            PoseAssert.Near(new float3(3f, 1f, 1f), rig.Run().Local.Scale, 0f, "Without any weight");
            Assert.AreEqual(SimErrors.None, rig.Errors);
        }

        // C7b. As measured: the number of sources divided by the sum of the weights.
        [Test]
        public void WithEqualWeightsTheScaleOffsetIsAsMeasured([Values(0.02f, 0.05f, 0.1f, 0.5f, 3f)] float weight, [Values(1, 2, 3)] int count)
        {
            var sources = new LocalPose[count];
            for (int i = 0; i < count; i++) sources[i] = LocalPose.Identity;
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, sources).WithSourceWeights(sources.Select(_ => weight).ToArray());
            rig.Constraint.Settings.Offset.Scale = new float3(1.1f, 1f, 1f);
            Assert.AreEqual(1f / weight, math.log(rig.Run().Local.Scale.x) / math.log(1.1f), 1e-4f / weight);
        }

        // C17, C18. The offset that leads to this scale, both with Activate and when the target is released.
        [TestCase(2f, 0f, 1f, 1f)]
        [TestCase(2f, 1f, 1f, 0.05f)]
        [TestCase(4f, 0.5f)]
        [TestCase(4f, 0.5f, 0.5f)]
        [TestCase(4f, 0.1f, 0.5f, 0.2f)]
        public void TheCalculatedScaleOffsetGoesByTheLargestWeight(float scale, params float[] weights)
        {
            LocalPose target = Scaled(scale, 1f, 1f / scale);
            LocalPose[] sources = weights.Select(_ => LocalPose.Identity).ToArray();
            using (ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, sources).WithTarget(target).WithSourceWeights(weights))
            {
                Assert.IsTrue(rig.Scene.Block.BakeConstraint(0));
                PoseAssert.Near(new float3(2f, 1f, 0.5f), rig.Scene.Block.GetConstraintOffset(0).Scale, 1e-5f, "Activate");
                PoseAssert.Near(target.Scale, rig.Run().Local.Scale, 1e-5f, "Scale");
            }

            // Held before it ever followed.
            using (ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, sources).WithTarget(target).WithSourceWeights(weights))
            {
                rig.Constraint.Settings.Options = ConstraintOptions.HoldInWorld | ConstraintOptions.RebakeOnRelease;
                rig.Run();
                ConstraintSettings settings = rig.Constraint.Settings;
                settings.Options = ConstraintOptions.RebakeOnRelease;
                rig.Change(settings);
                PoseAssert.Near(target.Scale, rig.Run().Local.Scale, 1e-5f, "Released");
                PoseAssert.Near(new float3(2f, 1f, 0.5f), rig.Scene.Block.GetConstraintOffset(0).Scale, 1e-5f, "Offset after it was released");
            }
        }

        // C18. Also when one of them has little weight.
        [Test]
        public void ActivateKeepsTheTargetInItsPlace(
            [Values(ConstraintKind.Rotation, ConstraintKind.Parent, ConstraintKind.Scale)] ConstraintKind kind, [Values(0f, 0.05f)] float weight)
        {
            LocalPose target = new LocalPose(new float3(1f, 2f, 3f), Degrees(10f, 20f, 30f), new float3(1.5f, 0.6f, 2f));
            LocalPose[] sources =
            {
                new LocalPose(1f, Degrees(0f, 0f, 0f), new float3(1f, 2f, 0.5f)), new LocalPose(2f, Degrees(0f, 90f, 0f), new float3(2f, 1f, 1f)),
                new LocalPose(3f, Degrees(50f, 60f, 0f), new float3(0.7f, 1f, 3f))
            };
            using ConstraintRig rig = new ConstraintRig(kind, sources).WithTarget(target).WithSourceWeights(weight, 1f, 0.7f);
            Assert.IsTrue(rig.Scene.Block.BakeConstraint(0));
            rig.Run();
            PoseAssert.Near(target.Position, rig.Local.Position, 1e-5f, "Position");
            PoseAssert.Near(target.Rotation, rig.Local.Rotation, 1e-5f, "Rotation");
            PoseAssert.Near(target.Scale, rig.Local.Scale, 1e-5f, "Scale");
        }

        // C4. Both ways around are equally short, and rounding must not decide which one it is. Otherwise the target could turn around
        // whenever all of them move together.
        [Test]
        public void HalfATurnApartItStaysOnOneSide([ValueSource(nameof(kTurning))] ConstraintKind kind)
        {
            var random = new Random(1);
            foreach (float3 axis in new[] { math.right(), math.up(), math.forward(), new float3(1f, -1f, 0f), new float3(-1f, 1f, 1f), new float3(1f, -2f, 1f) })
            {
                quaternion half = new quaternion(new float4(math.normalize(axis), 0f));
                quaternion? between = null;
                for (int round = 0; round < 100; round++)
                {
                    quaternion all = round == 0 ? quaternion.identity : random.NextQuaternionRotation(), opposite = math.mul(all, half);
                    if (random.NextBool()) opposite.value = -opposite.value;
                    quaternion followed = Follow(kind, new[] { new LocalPose(0f, all, 1f), new LocalPose(0f, opposite, 1f) }, 0.5f, 0.5f);
                    quaternion turn = math.mul(math.conjugate(all), followed);
                    Assert.AreEqual(math.sqrt(0.5f), math.abs(turn.value.w), 1e-5f, $"A quarter turn around {axis}");
                    between ??= turn;
                    PoseAssert.Near(between.Value, turn, 1e-5f, $"Around {axis} in round {round}");
                }
            }
        }

        // The sum can't become 0, however the sources are turned.
        [Test]
        public void ThereIsAlwaysARotation([ValueSource(nameof(kTurning))] ConstraintKind kind)
        {
            LocalPose none = Turned(0f, 0f, 0f), x = Turned(180f, 0f, 0f), y = Turned(0f, 180f, 0f), z = Turned(0f, 0f, 180f);
            foreach (LocalPose[] sources in new[]
                { new[] { none, y }, new[] { none, y, none }, new[] { none, x, y, z }, new[] { Turned(0f, 0f, 0f), Turned(0f, 120f, 0f), Turned(0f, 240f, 0f) } })
            {
                quaternion followed = Follow(kind, sources, sources.Select(_ => 1f).ToArray());
                Assert.AreEqual(1f, math.length(followed.value), 1e-5f);
                PoseAssert.Near(followed, Follow(kind, sources, sources.Select(_ => 1f).ToArray()), 0f, "The same again");
            }
        }

        private static quaternion Follow(ConstraintKind kind, LocalPose[] sources, params float[] weights)
        {
            using ConstraintRig rig = new ConstraintRig(kind, sources).WithSourceWeights(weights);
            quaternion rotation = rig.Run().Local.Rotation;
            Assert.AreEqual(SimErrors.None, rig.Errors);
            return rotation;
        }

        private static void AssertTurned(quaternion expected, ConstraintKind kind, LocalPose[] sources, params float[] weights) =>
            PoseAssert.Near(expected, Follow(kind, sources, weights), kTolerance, $"{kind} with {string.Join(", ", weights)}");
    }
}
