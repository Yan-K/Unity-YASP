using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    public class ChainLimitsTests
    {
        private static readonly LimitKind[] kKinds = { LimitKind.Cone, LimitKind.Hinge, LimitKind.Polar };

        private static readonly float[] kAngles = { 0f, 0.001f, 30f, 89.99f, 90f, 150f, 179.99f, 180f };

        // The last ones are almost, but not exactly, the direction before them.
        private static readonly float3[] kRestAxes =
        {
            new float3(0f, 1f, 0f), new float3(1f, 0f, 0f), new float3(0f, 0f, -1f), math.normalize(new float3(1f, 2f, 3f)),
            math.normalize(new float3(-0.3f, -0.9f, 0.2f)), new float3(0f, -1f, 0f), math.normalize(new float3(3e-7f, -1f, -2e-7f))
        };

        // The number examples of limits.md. The spec has five decimals, and a few more places of the input matter.
        private const float kTolerance = 2e-5f;

        // limit-006.
        [Test]
        public void Case6IsPulledBackOntoTheCone() =>
            AssertLimited(Limit(LimitKind.Cone, 30f), new float3(0.47589f, 0.83549f, 0.27475f), new float3(0.43301f, 0.86603f, 0.25000f));

        // limit-020. Within the angle it's still moved into the plane.
        [TestCase(0.04111f, 0.99831f, 0.04111f, 0f, 0.99915f, 0.04115f)]
        [TestCase(0.03518f, 0.84400f, 0.53518f, 0f, 0.86603f, 0.50000f)]
        public void Case20StaysInThePlaneOfTheHinge(float x, float y, float z, float limitedX, float limitedY, float limitedZ) =>
            AssertLimited(Limit(LimitKind.Hinge, 30f), new float3(x, y, z), new float3(limitedX, limitedY, limitedZ));

        // limit-037.
        [Test]
        public void Case37LimitsBothAnglesOnTheirOwn() =>
            AssertLimited(Limit(LimitKind.Polar, 40f, 30f), new float3(0.52638f, 0.61885f, 0.58305f), new float3(0.50000f, 0.66341f, 0.55667f));

        // A2, against the same thing written as three turns, one after the other.
        [Test]
        public void TheLimitTurnsWithTheRestPoseAndItsTilt([ValueSource(nameof(kRestAxes))] float3 restAxis)
        {
            var random = new Random(7);
            for (int i = 0; i < 50; i++)
            {
                quaternion rest = random.NextQuaternionRotation();
                float3 tilt = i == 0 ? float3.zero : random.NextFloat3(-180f, 180f);
                float3 InWorld(float3 d)
                {
                    d = Turn(Turn(Turn(d, math.right(), tilt.x), math.up(), tilt.y), math.forward(), tilt.z);
                    float angle = math.degrees(math.acos(math.clamp(restAxis.y, -1f, 1f)));
                    float3 across = math.cross(math.up(), restAxis);
                    d = Turn(d, restAxis.y < -0.9999f ? math.right() : math.normalizesafe(across, math.right()), angle);
                    return math.rotate(rest, d);
                }

                // Nothing is allowed, so everything goes to the middle.
                float3 direction = random.NextFloat3Direction();
                foreach (LimitKind kind in kKinds)
                    PoseAssert.Near(InWorld(math.up()), ChainLimits.Apply(direction, rest, restAxis, Limit(kind, 0f, 0f, tilt)), 2e-3f, $"Middle of {kind}");

                // Only one direction is left on each side.
                LimitSettings sideways = Limit(LimitKind.Polar, 0f, 50f, tilt);
                float3 edge = InWorld(Turn(math.up(), math.forward(), -50f));
                PoseAssert.Near(edge, ChainLimits.Apply(InWorld(math.right()), rest, restAxis, sideways), 2e-3f, "Towards X");
                LimitSettings forward = Limit(LimitKind.Hinge, 50f, 0f, tilt);
                edge = InWorld(Turn(math.up(), math.right(), 50f));
                PoseAssert.Near(edge, ChainLimits.Apply(InWorld(math.forward()), rest, restAxis, forward), 2e-3f, "Around X");
            }
        }

        [Test]
        public void WithoutTiltTheMiddleIsTheRestPose([ValueSource(nameof(kRestAxes))] float3 restAxis, [ValueSource(nameof(kKinds))] LimitKind kind)
        {
            quaternion rest = quaternion.EulerXYZ(0.3f, 1f, 2f);
            float3 direction = math.rotate(rest, restAxis);
            foreach (float angle in kAngles)
                PoseAssert.Near(direction, ChainLimits.Apply(direction, rest, restAxis, Limit(kind, angle, angle)), 1e-6f, $"{angle} degrees");
        }

        [Test]
        public void NothingEndsUpOutsideTheLimit([ValueSource(nameof(kKinds))] LimitKind kind)
        {
            var random = new Random(11);
            foreach (float angleLimit in kAngles)
                foreach (float sideAngleLimit in kAngles)
                {
                    LimitSettings limit = Limit(kind, angleLimit, sideAngleLimit);
                    for (int i = 0; i < 100; i++)
                    {
                        float3 d = ChainLimits.Apply(random.NextFloat3Direction(), quaternion.identity, math.up(), limit);
                        Assert.AreEqual(1f, math.length(d), 1e-6f);
                        float fromMiddle = math.degrees(math.atan2(math.length(d.xz), d.y)), bend = math.degrees(math.atan2(math.abs(d.z), d.y));
                        if (kind == LimitKind.Cone) Assert.LessOrEqual(fromMiddle, angleLimit + 1e-3f);
                        // At 90 degrees to the side there is no bend that could be measured.
                        else if (math.length(d.yz) > 1e-2f) Assert.LessOrEqual(bend, angleLimit + 1e-3f);
                        if (kind == LimitKind.Hinge) Assert.AreEqual(0f, d.x, 1e-6f);
                        if (kind == LimitKind.Polar) Assert.LessOrEqual(math.abs(d.x), math.sin(math.radians(math.min(sideAngleLimit, 90f))) + 1e-6f);
                    }
                }
        }

        [Test]
        public void WhatIsAllowedStaysWhereItIs([ValueSource(nameof(kKinds))] LimitKind kind)
        {
            var random = new Random(13);
            for (int i = 0; i < 300; i++)
            {
                LimitSettings limit = Limit(kind, random.NextFloat(180f), random.NextFloat(90f), random.NextFloat3(-180f, 180f));
                quaternion rest = random.NextQuaternionRotation();
                float3 restAxis = random.NextFloat3Direction();
                float3 once = ChainLimits.Apply(random.NextFloat3Direction(), rest, restAxis, limit);
                PoseAssert.Near(once, ChainLimits.Apply(once, rest, restAxis, limit), 1e-5f, "Again");
            }
        }

        [Test]
        public void AWideLimitChangesNothing()
        {
            var random = new Random(17);
            for (int i = 0; i < 300; i++)
            {
                float3 direction = random.NextFloat3Direction(), restAxis = random.NextFloat3Direction(), tilt = random.NextFloat3(-180f, 180f);
                quaternion rest = random.NextQuaternionRotation();
                Assert.AreEqual(direction, ChainLimits.Apply(direction, rest, restAxis, Limit(LimitKind.Cone, 180f, 0f, tilt)));
                foreach (float sideAngleLimit in new[] { 90f, 180f })
                    PoseAssert.Near(direction, ChainLimits.Apply(direction, rest, restAxis, Limit(LimitKind.Polar, 180f, sideAngleLimit, tilt)), 1e-4f, "Polar");
            }
        }

        // Where all directions meet, rounding errors must not decide. A bone that is pulled there would jump in every step.
        [Test]
        public void NoiseDoesNotPickTheSide(
            [ValueSource(nameof(kKinds))] LimitKind kind, [Values(0f, 30f, 150f)] float angleLimit, [Values(0f, 40f, 90f)] float sideAngleLimit)
        {
            LimitSettings limit = Limit(kind, angleLimit, sideAngleLimit);
            var random = new Random(19);
            foreach (float3 way in new[] { math.down(), math.right(), math.left() })
            {
                float3 expected = ChainLimits.Apply(way, quaternion.identity, math.up(), limit);
                // To the side a cone has only one way back.
                for (int i = 0; i < 200; i++)
                {
                    float3 direction = math.normalize(way + random.NextFloat3(-3e-5f, 3e-5f));
                    PoseAssert.Near(expected, ChainLimits.Apply(direction, quaternion.identity, math.up(), limit), 2e-3f, $"{way} {i}");
                }
            }
        }

        [Test]
        public void ExactlyOppositeGoesToTheSideOfTheSpec()
        {
            PoseAssert.Near(new float3(0.5f, 0.8660254f, 0f), ChainLimits.Apply(math.down(), quaternion.identity, math.up(), Limit(LimitKind.Cone, 30f)), 1e-6f, "Cone");
            PoseAssert.Near(new float3(0f, 0.8660254f, 0.5f), ChainLimits.Apply(math.down(), quaternion.identity, math.up(), Limit(LimitKind.Hinge, 30f)), 1e-6f, "Hinge");
            PoseAssert.Near(math.up(), ChainLimits.Apply(math.right(), quaternion.identity, math.up(), Limit(LimitKind.Hinge, 30f)), 1e-6f, "Along the axis");
        }

        // As the solver does it below parents with any scale: the axis is the rest direction in the world, seen from the rotation.
        [Test]
        public void ScaledParentsKeepTheRestPoseInTheMiddle([ValueSource(nameof(kKinds))] LimitKind kind)
        {
            var random = new Random(23);
            float3[] scales = { 1f, new float3(1f, 3f, 0.5f), new float3(-1f, 1f, 1f), new float3(1f, -2f, 0.3f), new float3(-1f, -1f, -1f), new float3(0f, 1f, 1f) };
            foreach (float3 outer in scales)
                foreach (float3 inner in scales)
                    foreach (float3 restAxis in kRestAxes)
                    {
                        WorldPose joint = WorldPose.Identity.Child(new LocalPose(1f, random.NextQuaternionRotation(), outer))
                            .Child(new LocalPose(1f, random.NextQuaternionRotation(), inner));
                        float3 bone = math.mul(joint.Linear, restAxis);
                        if (math.length(bone) < 1e-3f) continue;
                        bone = math.normalize(bone);
                        float3 axis = math.rotate(math.conjugate(joint.Rotation), bone);
                        // Close to -Y, rounding errors turn the limit a bit more.
                        PoseAssert.Near(bone, ChainLimits.Apply(bone, joint.Rotation, axis, Limit(kind, 20f, 20f)), 1e-5f, $"{outer} {inner}");
                        float3 limited = ChainLimits.Apply(random.NextFloat3Direction(), joint.Rotation, axis, Limit(kind, 20f, 20f));
                        Assert.GreaterOrEqual(math.dot(limited, bone), math.cos(math.radians(29f)), $"{outer} {inner}");
                    }
        }

        // Without any Return a bone stays where it is, step after step.
        [Test]
        public void BonesDoNotCreep([ValueSource(nameof(kKinds))] LimitKind kind)
        {
            var random = new Random(29);
            for (int i = 0; i < 5; i++)
            {
                LimitSettings limit = Limit(kind, 60f, 40f, random.NextFloat3(-180f, 180f));
                quaternion rest = random.NextQuaternionRotation();
                float3 restAxis = random.NextFloat3Direction(), start = ChainLimits.Apply(random.NextFloat3Direction(), rest, restAxis, limit), direction = start;
                // Three minutes. Rounding errors don't add up forever: after half an hour it was still less than 1e-4.
                for (int step = 0; step < 10800; step++) direction = math.normalize(ChainLimits.Apply(direction, rest, restAxis, limit));
                PoseAssert.Near(start, direction, 3e-5f, $"Bone {i}");
            }
        }

        [Test]
        public void TheSameInputGivesTheSameBits([ValueSource(nameof(kKinds))] LimitKind kind)
        {
            uint3[] first = Run(kind).ToArray();
            CollectionAssert.AreEqual(first, Run(kind).ToArray());
            Assert.IsTrue(first.All(bits => math.all(math.isfinite(math.asfloat(bits)))));
        }

        // How far the pull leaves a bone from what it turns around: its start, or with a limit that holds it back the middle of the cone or the
        // axis of the hinge. The bone points along Y, and the pull goes 0.8 of the way.
        [TestCase(LimitKind.None, 0f, 1f, 1f)]
        [TestCase(LimitKind.None, 0f, 0.5f, 0.6f)]
        [TestCase(LimitKind.Cone, 50f, 1f, 1f)]
        [TestCase(LimitKind.Cone, 50f, 0.5f, 0.6f)]
        // sin(150) / sin(60)
        [TestCase(LimitKind.Cone, 150f, 1f, 0.66188f)]
        // cos(60), and with Polar divided by cos(20)
        [TestCase(LimitKind.Hinge, 60f, 1f, 0.6f)]
        [TestCase(LimitKind.Polar, 60f, 1f, 0.62567f)]
        [TestCase(LimitKind.Polar, 10f, 1f, 1f)]
        public void PullsPastALimitEndCloserToWhatTheBoneTurnsAround(LimitKind kind, float angle, float length, float expected)
        {
            float3 target = length * Turn(math.up(), math.forward(), angle);
            Assert.AreEqual(expected, ChainLimits.Left(target, 0.8f, quaternion.identity, math.up(), Limit(kind, 60f, 20f)), 1e-4f);
        }

        private static IEnumerable<uint3> Run(LimitKind kind)
        {
            var random = new Random(31);
            float3[] ways = { math.up(), math.down(), math.left(), math.right(), math.forward(), math.back() };
            foreach (float angleLimit in kAngles)
                foreach (float sideAngleLimit in kAngles)
                    foreach (float3 restAxis in kRestAxes)
                        for (int i = 0; i < 12; i++)
                        {
                            quaternion rest = i < 6 ? quaternion.identity : random.NextQuaternionRotation();
                            float3 direction = i < 6 ? ways[i] : random.NextFloat3Direction();
                            yield return math.asuint(ChainLimits.Apply(direction, rest, restAxis, Limit(kind, angleLimit, sideAngleLimit, random.NextFloat3(-180f, 180f))));
                        }
        }

        private static void AssertLimited(in LimitSettings limit, float3 direction, float3 expected) =>
            PoseAssert.Near(expected, ChainLimits.Apply(math.normalize(direction), quaternion.identity, math.up(), limit), kTolerance, "Direction");

        private static LimitSettings Limit(LimitKind kind, float angleLimit, float sideAngleLimit = 0f, float3 tilt = default) =>
            LimitSettings.FromDegrees(kind, angleLimit, sideAngleLimit, tilt);

        private static float3 Turn(float3 direction, float3 axis, float degrees) =>
            math.rotate(quaternion.AxisAngle(axis, math.radians(degrees)), direction);
    }
}
