using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    public class ConstraintMathTests
    {
        // Including looking almost and exactly straight up and down, where yaw and roll can hardly be told apart.
        [Test]
        public void AnglesLeadBackToTheSameRotation([Values(0f, 37f, 89f, 89.9f, 89.99f, 89.9999f, 90f, -89.99f, -90f)] float pitch)
        {
            var random = new Random(5);
            for (int i = 0; i < 200; i++)
            {
                quaternion rotation = ConstraintRig.Degrees(pitch, random.NextFloat(-180f, 180f), random.NextFloat(-180f, 180f));
                float3 angles = ConstraintMath.ToEuler(rotation);
                Assert.IsTrue(math.all(math.abs(angles) <= math.PI + 1e-5f), angles.ToString());
                PoseAssert.Near(rotation, ConstraintMath.FromEuler(angles), 1e-6f, angles.ToString());
            }
        }

        [Test]
        public void AnglesAreLikeInTheInspector() =>
            PoseAssert.Near(new float3(20f, -30f, 40f), math.degrees(ConstraintMath.ToEuler(ConstraintRig.Degrees(20f, -30f, 40f))), 1e-4f, "Degrees");

        [Test]
        public void SlerpTurnsAtAnEvenSpeedAndGoesOn([Values(0.001f, 0.1f, 3f, 120f, 179f)] float degrees, [Values(-0.5f, 0f, 0.3f, 1f, 1.5f)] float t)
        {
            float3 axis = math.normalize(new float3(1f, 2f, -1f));
            quaternion from = quaternion.Euler(0.4f, 1.2f, -0.3f);
            quaternion to = math.mul(from, quaternion.AxisAngle(axis, math.radians(degrees)));
            quaternion expected = math.mul(from, quaternion.AxisAngle(axis, math.radians(degrees) * t));
            PoseAssert.Near(expected, ConstraintMath.Slerp(from, to, t), 1e-6f, "Slerp");
            PoseAssert.Near(expected, ConstraintMath.Slerp(from, new quaternion(-to.value), t), 1e-6f, "The same rotation with the other sign");
        }

        [Test]
        public void ShortestTurnsOneDirectionIntoTheOther([Values(0f, 1e-6f, 1e-3f, 1f, 3.14f, 3.1415f, 3.14159f, math.PI)] float angle)
        {
            var random = new Random(9);
            for (int i = 0; i < 100; i++)
            {
                float3 from = random.NextFloat3Direction();
                float3 axis = ConstraintMath.Across(from);
                Assert.AreEqual(0f, math.dot(from, axis), 1e-6f);
                float3 to = math.normalize(math.rotate(quaternion.AxisAngle(axis, angle), from));
                quaternion turn = ConstraintMath.Shortest(from, to);
                Assert.AreEqual(1f, math.length(turn.value), 1e-6f);
                PoseAssert.Near(to, math.rotate(turn, from), 2e-6f, "Turned");
                Assert.AreEqual(math.cos(angle / 2f), math.abs(turn.value.w), 1e-6f);
            }
        }

        [Test]
        public void LookNeedsTwoDirections()
        {
            Assert.IsTrue(ConstraintMath.TryLook(new float3(0f, 0f, 1e-30f), new float3(0f, 1e30f, 1f), out quaternion rotation));
            PoseAssert.Near(quaternion.identity, rotation, 1e-6f, "Length doesn't matter");
            Assert.IsFalse(ConstraintMath.TryLook(float3.zero, math.up(), out _));
            Assert.IsFalse(ConstraintMath.TryLook(math.up(), float3.zero, out _));
            Assert.IsFalse(ConstraintMath.TryLook(math.up(), 3f * math.down(), out _));
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity })
            {
                Assert.IsFalse(ConstraintMath.TryLook(new float3(1f, bad, 0f), math.up(), out _));
                Assert.IsFalse(ConstraintMath.TryLook(math.forward(), new float3(1f, bad, 0f), out _));
            }

            // This close to the line, rounding errors are a part of it (constraints.md, C24).
            Assert.IsTrue(ConstraintMath.TryLook(new float3(2e-6f, 1f, 0f), math.up(), out rotation));
            PoseAssert.Near(math.left(), math.rotate(rotation, math.up()), 1e-5f, "Up");
            Assert.IsFalse(ConstraintMath.TryLook(new float3(5e-7f, 1f, 0f), math.up(), out _));
            Assert.IsFalse(ConstraintMath.TryLook(new float3(0f, -1f, 5e-7f), math.up(), out _));
        }

        [Test]
        public void HalfTurnsAreAroundTheChosenAxis()
        {
            PoseAssert.Near(quaternion.RotateY(math.PI), ConstraintMath.Shortest(math.forward(), math.back(), new float3(0f, 3f, 5f)), 1e-6f, "Across");
            PoseAssert.Near(math.back(), math.rotate(ConstraintMath.Shortest(math.forward(), math.back(), math.back()), math.forward()), 1e-6f, "On the same line");
            PoseAssert.Near(quaternion.RotateX(1f), ConstraintMath.Shortest(math.forward(), math.rotate(quaternion.RotateX(1f), math.forward()), math.up()), 1e-6f, "Less than that");
        }

        [Test]
        public void PowersKeepTheSign() => Assert.AreEqual(new float3(-4f, 0f, 9f), ConstraintMath.SignedPower(new float3(-2f, 0f, 3f), 2f));
    }
}
