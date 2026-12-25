using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    public class BoneRulesTests
    {
        private static readonly float3 kRight = new float3(1f, 0f, 0f);

        // length.md, case 24. Without stretching, every length becomes 1 (L1).
        [TestCase(0.9992074f, 1f, 0.9996037f)]
        [TestCase(0.9967143f, 0.9988489f, 0.9977816f)]
        [TestCase(0.9917980f, 1.0237899f, 0.9958990f)]
        [TestCase(0.9075289f, 0.9063804f, 0.9075289f)]
        [TestCase(1.0645030f, 1.0623359f, 1.0634195f)]
        public void StretchOfTheSpec(float wanted, float previous, float expected)
        {
            var settings = new JointSettings { StretchLimit = 0.5f, SquashLimit = 0.5f, StretchResponse = 0.5f };
            Assert.AreEqual(expected, BoneRules.Stretch(wanted, previous, settings), 2e-7f);
            Assert.AreEqual(1f, BoneRules.Stretch(wanted, previous, default));
        }

        [TestCase(9f, 1f, 1.25f)]
        [TestCase(0.01f, 1f, 0.9f)]
        [TestCase(1.5f, 1.25f, 1.25f)]
        [TestCase(1.1f, 1.25f, 1.1f)]
        public void StretchStaysInItsLimits(float wanted, float previous, float expected) =>
            Assert.AreEqual(expected, BoneRules.Stretch(wanted, previous, new JointSettings { StretchLimit = 0.25f, SquashLimit = 0.1f, StretchResponse = 1f }), 1e-6f);

        // forces.md, F4, case 23. In the second one, the joint was shown at -9.30575 degrees before its parent turned by 30.
        [TestCase(0f, 0f, 0.987007f, -0.160676f)]
        [TestCase(30f, 30f - 9.30575f, 0.933755f, 0.357913f)]
        public void AimOfTheSpec(float rest, float last, float x, float y)
        {
            var settings = new JointSettings { Gravity = 0.2f, GravityFalloff = 0.3f };
            float3 restDirection = math.rotate(quaternion.RotateZ(math.radians(rest)), kRight);
            float3 aim = BoneRules.Aim(restDirection, math.rotate(quaternion.RotateZ(math.radians(last)), math.down()), settings);
            PoseAssert.Near(new float3(x, y, 0f), aim, 1e-6f, "Aim");
        }

        // forces.md, F4, the example of event-120. With uneven scale, the directions in the world don't turn like the joint does.
        [Test]
        public void AimOfTheSpecWithUnevenScale()
        {
            var last = new quaternion(-0.681987f, 0f, -0.672885f, 0.286564f);
            float3 down = new float3(1.97f, 0.54f, 1.04f) * math.rotate(last, new float3(1.300606f, 0.011297f, -1.3182f));
            float3 aim = BoneRules.Aim(new float3(0.881718f, -0.002099f, -0.471772f), down, new JointSettings { Gravity = 0.4f, GravityFalloff = 0.64f });
            PoseAssert.Near(new float3(0.78107f, -0.46399f, -0.41792f), aim, 2e-5f, "Aim");
        }

        [Test]
        public void GravityBetweenOppositeDirectionsKeepsTheRestPose()
        {
            float3 aim = BoneRules.Aim(math.up(), math.down(), new JointSettings { Gravity = 0.5f });
            Assert.AreEqual(math.up(), aim);
        }

        // F4: the same on the other side of the rest direction, and beyond a right angle nothing is left of the falloff.
        [Test]
        public void NegativeGravityPullsUp()
        {
            var down = new JointSettings { Gravity = 0.4f };
            var up = new JointSettings { Gravity = -0.4f };
            float3 aim = BoneRules.Aim(kRight, math.down(), down);
            PoseAssert.Near(math.normalize(new float3(0.6f, -0.4f, 0f)), aim, 1e-6f, "Down");
            PoseAssert.Near(aim * new float3(1f, -1f, 1f), BoneRules.Aim(kRight, math.down(), up), 1e-6f, "Up");
        }

        [Test]
        public void FalloffEndsAtARightAngle()
        {
            var settings = new JointSettings { Gravity = 0.4f };
            float3 all = BoneRules.Aim(kRight, math.down(), settings);
            settings.GravityFalloff = 0.5f;
            foreach (float degrees in new[] { 91f, 135f, 180f })
                PoseAssert.Near(all, BoneRules.Aim(kRight, math.rotate(quaternion.RotateZ(math.radians(degrees)), math.down()), settings), 1e-6f, $"{degrees} degrees");
            Assert.Greater(math.distance(all, BoneRules.Aim(kRight, math.rotate(quaternion.RotateZ(math.radians(60f)), math.down()), settings)), 0.01f);
        }

        [Test]
        public void SnapsBelowEightHundredthsOfADegree()
        {
            float3 near = math.rotate(quaternion.RotateZ(math.radians(0.07f)), kRight), far = math.rotate(quaternion.RotateZ(math.radians(0.09f)), kRight);
            Assert.AreEqual(kRight, BoneRules.Snap(near, kRight));
            Assert.AreEqual(far, BoneRules.Snap(far, kRight));
        }

        // With this Sway, 0.8 of a swing is left after a step. The pull takes it closer to what it turns around, and the way back makes it
        // larger again: to 0.9, 0.95 and 1.
        [TestCase(0.88889f, 1f)]
        [TestCase(0.84211f, 0.5f)]
        [TestCase(0.8f, 0f)]
        [TestCase(0f, 0f)]
        public void BonesThatHardlyStopLoseTheSpeedThatIsHeldBack(float left, float kept)
        {
            var settings = new JointSettings { ReturnStrength = 1f, Bounce = 0.8f / 0.99f };
            // The limit has pushed it along Z. How much of that goes along the bone doesn't matter.
            float3 velocity = BoneRules.Settle(new float3(0.3f, 0.2f, -0.1f), 1.5f * kRight, new float3(0.2f, 0f, -0.4f), left, settings);
            PoseAssert.Near(new float3(kept * 0.3f, 0.2f, kept * -0.1f), velocity, 1e-4f, "Velocity");
            velocity = BoneRules.Settle(new float3(0.3f, 0.2f, -0.1f), 1.5f * kRight, 0f, left, settings);
            PoseAssert.Near(new float3(kept * 0.3f, 0.2f, -0.1f), velocity, 1e-4f, "Velocity without a limit");
        }

        [Test]
        public void BonesThatNothingHoldsBackKeepTheirSpeed([Values(0f, 0.5f, 0.95f, 1f)] float sway)
        {
            var settings = new JointSettings { ReturnStrength = 1f, Bounce = sway };
            var velocity = new float3(0.3f, 0.2f, -0.1f);
            Assert.AreEqual(velocity, BoneRules.Settle(velocity, 1.5f * kRight, new float3(0f, 0f, -0.4f), 0.9999999f, settings));
        }

        [Test]
        public void TurnsTheShortestWay()
        {
            var random = new Random(3);
            for (int i = 0; i < 200; i++)
            {
                float3 from = random.NextFloat3Direction();
                // Every other one is almost or exactly opposite.
                float3 to = i % 2 == 0 ? random.NextFloat3Direction() : math.normalize(-from + i % 4 / 3 * 1e-3f * random.NextFloat3Direction());
                quaternion turn = BoneRules.Turn(from, to);
                Assert.AreEqual(1f, math.length(turn.value), 1e-6f);
                PoseAssert.Near(to, math.rotate(turn, from), 2e-3f, $"Turn {i}");
                Assert.AreEqual(0f, math.dot(turn.value.xyz, from), 1e-3f, $"Twist of turn {i}");
            }
            Assert.AreEqual(quaternion.identity, BoneRules.Turn(kRight, kRight));
        }
    }
}
