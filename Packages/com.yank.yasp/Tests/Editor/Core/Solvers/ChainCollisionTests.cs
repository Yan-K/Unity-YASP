using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // C is collision.md. Bones start at zero, hang down and are 0.2 m long, unless a test says something else.
    public class ChainCollisionTests
    {
        private const float kLength = 0.2f;

        private static readonly float3 kRight = new float3(1f, 0f, 0f);
        private static readonly float3 kDown = new float3(0f, -1f, 0f);

        // C1: the end moves by the depth, and then the bone gets its length back.
        [Test]
        public void ASphereTurnsTheBone()
        {
            Result result = Push(Sphere(new float3(0.05f, -0.1f, 0f), 0.05f), Bone(0.02f));
            Assert.IsTrue(result.Touched);
            AssertNear(math.normalize(new float3(-0.02f, -0.2f, 0f)), result.Direction);
            Assert.AreEqual(kLength, result.Length);
        }

        [TestCase(0.069f, ExpectedResult = true)]
        [TestCase(0.071f, ExpectedResult = false)]
        public bool BothRadiiCount(float x) => Push(Sphere(new float3(x, -0.1f, 0f), 0.05f), Bone(0.02f)).Touched;

        // The example of time-058, with 30 frames a second and so two steps each. The angle is how far the bone is from straight down.
        // The specification doesn't say how high the sphere is. kPassingHeight is the only height that gives all four angles.
        [Test]
        public void FollowsTheExampleOfAPassingSphere()
        {
            var bone = new SteppedBone(0.02f);
            float Step(float x) => bone.Step(Sphere(new float3(x, kPassingHeight, 0f), 0.05f));

            Step(0.063f);
            Assert.AreEqual(4.20716f, Step(0.0553333f), 2e-4f);
            Step(0.0476667f);
            Assert.AreEqual(8.64675f, Step(0.04f), 2e-4f);
            for (int i = 0; i < 59; i++) Step(0.04f);
            Assert.AreEqual(8.69865f, Step(0.04f), 2e-4f);
            Step(0.0655556f);
            Assert.AreEqual(5.60755f, Step(0.0911111f), 2e-4f);
        }

        private const float kPassingHeight = -0.2f;

        // The example of case 16. The bone only begins at its own radius, so near the joint it is pushed less than the depth of the
        // whole line. The push is what turns the bone, at its length. Part is where the line is closest to the sphere.
        [TestCase(0.063f, 0.1f, 1f)]
        [TestCase(0.0553333f, 0.092f, 0.9959f)]
        [TestCase(0.04f, 0.0685f, 0.9535f)]
        [TestCase(0.04f, 0.03f, 0.8434f)]
        public void FollowsTheExampleNearTheJoint(float x, float part, float expected)
        {
            var center = new float3(x, -0.02f, 0f);
            float angle = math.atan2(center.x, -center.y) - math.acos(math.min(1f, part * kLength / math.length(center)));
            var direction = new float3(math.sin(angle), -math.cos(angle), 0f);
            float depthOfLine = 0.07f - math.distance(center, part * kLength * direction);

            Result result = Push(Sphere(center, 0.05f), Bone(0.02f), direction, kLength);
            Assert.AreEqual(expected, kLength * math.tan(Angle(direction, result.Direction)) / depthOfLine, 3e-4f);
        }

        // The example of case 55. The bone rests a little behind the plane, as it is pulled back at every step.
        [Test]
        public void FollowsTheExampleOfAPlane()
        {
            PlacedCollider plane = Placed(ColliderKind.Plane, new float3(0.02f, -0.15f, 0f), 0f);
            plane.Up = kRight;
            plane.Inside = true;
            var bone = new SteppedBone(0.02f);
            for (int i = 0; i < 600; i++) bone.Step(plane);
            Assert.AreEqual(0.0397f, bone.End.x, 5e-5f);
        }

        // The examples of cases 91 and 92: a radius from 0 to 0.05 along 4 bones, touched in the middle of the second and of the last one.
        [TestCase(2, 0.01875f)]
        [TestCase(4, 0.04375f)]
        public void TheRadiusChangesAlongTheBone(int number, float expected)
        {
            CollidingBone bone = Bone(0.05f * (number - 1) / 4f, 0.05f * number / 4f);
            Assert.IsTrue(ChainCollision.Touches(Sphere(new float3(0.06f, -0.1f, 0f), 0.05f), bone, kDown, kLength, out float3 way, out float depth));
            Assert.AreEqual(expected, depth + 0.06f - 0.05f, 1e-6f);
            AssertNear(-kRight, way);
        }

        // Not as in C6: the line of the capsule passes the bone 0.04 m away from it, but that isn't the point closest to the end.
        [Test]
        public void ACapsuleCountsWhereItIsClosestToTheBone()
        {
            PlacedCollider capsule = Capsule(new float3(0f, -0.1f, 0.04f), new float3(1f, -1f, 0f), 0.2f);
            Assert.IsTrue(ChainCollision.Touches(capsule, Bone(0.02f), kDown, kLength, out float3 way, out float depth));
            Assert.AreEqual(0.03f, depth, 1e-6f);
            AssertNear(new float3(0f, 0f, -1f), way);
        }

        // Through the middle, through both ends, crossing in space and in one plane, along the bone, and with no room between the round
        // ends. One push only moves the end by the depth, like for a sphere, so it takes several until the bone is out.
        [TestCase(0.04f, -0.1f, 0f, 0f, 1f, 0f, 0.03f, TestName = "Beside the middle")]
        [TestCase(0.03f, -0.2f, 0f, 0f, 0f, 1f, 0.15f, TestName = "At the end of the bone")]
        [TestCase(0.05f, -0.06f, 0f, 0f, 0f, 1f, 0.15f, TestName = "Near the joint")]
        [TestCase(0.02f, -0.33f, 0f, 0f, 1f, 0f, 0.15f, TestName = "Upper end of the capsule")]
        [TestCase(0.02f, -0.12f, 0.17f, 0f, 0f, 1f, 0.15f, TestName = "Front end of the capsule")]
        [TestCase(0f, -0.1f, 0.03f, 1f, -1f, 0f, 0.2f, TestName = "Crossing in front")]
        [TestCase(0.01f, -0.15f, -0.02f, 1f, 0.3f, 0.2f, 0.2f, TestName = "Crossing at an angle")]
        [TestCase(0f, -0.12f, 0f, 1f, -1f, 0f, 0.2f, TestName = "Crossing in one plane")]
        [TestCase(0.02f, -0.15f, 0.01f, 1f, 1f, 1f, 0f, TestName = "As short as a sphere")]
        public void CapsulesPushBonesOut(float x, float y, float z, float upX, float upY, float upZ, float halfHeight)
        {
            PlacedCollider capsule = Capsule(new float3(x, y, z), new float3(upX, upY, upZ), halfHeight);
            CollidingBone bone = Bone(0.02f);
            float depth = DepthOf(capsule, bone, kDown, kLength);
            Assert.Greater(depth, 0.01f);
            var result = new Result { Direction = kDown, Length = kLength };
            for (int i = 0; i < 200; i++)
            {
                result = Push(capsule, bone, result.Direction, result.Length);
                float now = DepthOf(capsule, bone, result.Direction, result.Length);
                Assert.Less(now, depth + 1e-6f, $"push {i}");
                depth = now;
            }
            Assert.Less(depth, 1e-5f);
            Assert.AreEqual(kLength, result.Length);
        }

        // Also with any other numbers, as long as the joint itself isn't inside, where nothing could help. Radii are the same on both ends,
        // or the closest points of the lines wouldn't have to be where the bone is the deepest.
        [Test]
        public void CapsulesPushAnyBoneOut()
        {
            var random = new Random(11);
            int touched = 0;
            foreach (Situation s in Situations(ref random, 50000))
            {
                if (s.Collider.Kind != ColliderKind.Capsule || s.Collider.Inside || s.Collider.BonesAsSpheres) continue;
                CollidingBone bone = Bone(0.02f);
                double3 half = (double3)(s.Collider.HalfHeight * s.Collider.Up);
                double3 nearest = Specification.Nearest(s.Collider.Center - half, s.Collider.Center + half, 0);
                if (math.length(nearest) < s.Collider.Radius + 0.06) continue;
                float before = DepthOf(s.Collider, bone, s.Direction, kLength);
                if (before <= 0f) continue;
                touched++;
                var result = new Result { Direction = s.Direction, Length = kLength };
                for (int i = 0; i < 400; i++) result = Push(s.Collider, bone, result.Direction, result.Length);
                float after = DepthOf(s.Collider, bone, result.Direction, result.Length);
                if (after > 1e-4f) Assert.Fail($"{s}: {before}, then {after}");
            }
            Assert.Greater(touched, 200);
        }

        // A capsule without a line between its ends is a sphere, to the last bit.
        [Test]
        public void AShortCapsuleIsASphere()
        {
            var random = new Random(12);
            foreach (Situation s in Situations(ref random, 5000))
            {
                PlacedCollider sphere = s.Collider, capsule = s.Collider;
                sphere.Kind = ColliderKind.Sphere;
                capsule.Kind = ColliderKind.Capsule;
                sphere.HalfHeight = capsule.HalfHeight = 0f;
                Assert.AreEqual(Push(sphere, s.Bone, s.Direction, s.Length), Push(capsule, s.Bone, s.Direction, s.Length));
            }
        }

        // Just before and just after the lines meet, the bone has to go to its own side. At the very moment there are two ways that are
        // equally short, and it always takes the same one.
        [TestCase(1e-3f)]
        [TestCase(1e-5f)]
        [TestCase(1e-7f)]
        [TestCase(0f)]
        [TestCase(-1e-7f)]
        [TestCase(-1e-5f)]
        [TestCase(-1e-3f)]
        public void CrossingLinesKeepTheirSides(float z)
        {
            PlacedCollider capsule = Capsule(new float3(0.02f, -0.1f, z), new float3(1f, 0.4f, 0f), 0.1f);
            Assert.IsTrue(ChainCollision.Touches(capsule, Bone(0.02f), kDown, kLength, out float3 way, out float depth));
            if (z == 0f) way = math.abs(way);
            Assert.Less(math.distance(new float3(0f, 0f, z > 0f ? -1f : 1f), way), 1e-5f);
            Assert.AreEqual(0.07f - math.abs(z), depth, 1e-6f);
        }

        [Test]
        public void ACapsuleEndsInBalls()
        {
            PlacedCollider capsule = Placed(ColliderKind.Capsule, new float3(0.06f, -0.4f, 0f), 0.05f);
            capsule.HalfHeight = 0.18f;
            Assert.IsTrue(ChainCollision.Touches(capsule, Bone(0.02f), kDown, kLength, out _, out float depth));
            Assert.AreEqual(0.07f - math.length(new float2(0.06f, 0.02f)), depth, 1e-6f);
            capsule.HalfHeight = 0.1f;
            Assert.IsFalse(ChainCollision.Touches(capsule, Bone(0.02f), kDown, kLength, out _, out _));
        }

        // C7.
        [TestCase(0f, 0.01f)]
        [TestCase(0.02f, 0.03f)]
        public void APlaneOnlyStopsTheEnd(float radius, float expected)
        {
            PlacedCollider plane = Placed(ColliderKind.Plane, new float3(5f, -0.19f, 0f), 0f);
            Assert.IsTrue(ChainCollision.Touches(plane, Bone(radius), kDown, kLength, out float3 way, out float depth));
            Assert.AreEqual(expected, depth, 1e-6f);
            AssertNear(-kDown, way);

            // Now the joint is far behind it, and the end isn't.
            plane.Center = new float3(0f, -0.1f, 0f);
            plane.Up = kDown;
            Assert.IsFalse(ChainCollision.Touches(plane, Bone(radius), kDown, kLength, out _, out _));
        }

        // C8, with the end 0.1 m below the middle of a sphere, or of the lower round end of a capsule.
        [TestCase(0f)]
        [TestCase(0.3f)]
        public void InsideKeepsTheEnd(float halfHeight)
        {
            PlacedCollider collider = Placed(halfHeight > 0f ? ColliderKind.Capsule : ColliderKind.Sphere, new float3(0f, -0.1f + halfHeight, 0f), 0.09f);
            collider.HalfHeight = halfHeight;
            collider.Inside = true;
            Assert.IsTrue(ChainCollision.Touches(collider, Bone(0.02f), kDown, kLength, out float3 way, out float depth));
            Assert.AreEqual(0.03f, depth, 1e-6f);
            AssertNear(-kDown, way);

            collider.Radius = 0.121f;
            Assert.IsFalse(ChainCollision.Touches(collider, Bone(0.02f), kDown, kLength, out _, out _));

            // The bone is thicker than the collider.
            collider.Radius = 0.01f;
            Assert.IsTrue(ChainCollision.Touches(collider, Bone(0.02f), kDown, kLength, out _, out depth));
            Assert.AreEqual(0.1f, depth, 1e-6f);
        }

        // C9.
        [TestCase(-0.1f, ExpectedResult = false)]
        [TestCase(-0.18f, ExpectedResult = true)]
        public bool AsASphereOnlyTheEndCollides(float y)
        {
            PlacedCollider sphere = Sphere(new float3(0.06f, y, 0f), 0.05f);
            Assert.IsTrue(Push(sphere, Bone(0.02f)).Touched);
            sphere.BonesAsSpheres = true;
            return Push(sphere, Bone(0.02f)).Touched;
        }

        // C10. A sphere below pushes the end towards the joint. One beside it pulls the bone longer.
        [TestCase(true, 0f, 0f, 0.2f)]
        [TestCase(true, 0.3f, 0f, 0.19f)]
        [TestCase(true, 0.02f, 0f, 0.196f)]
        [TestCase(true, 0.3f, 1f, 0.19f)]
        [TestCase(false, 0.3f, 1f, 0.2f)]
        public void APushOnlyMakesBonesShorter(bool fromBelow, float squash, float stretch, float expected)
        {
            CollidingBone bone = Bone(0.02f);
            bone.Shortest = kLength * (1f - squash);
            bone.Longest = kLength * (1f + stretch);
            float3 center = fromBelow ? new float3(0f, -0.26f, 0f) : new float3(0.06f, -0.2f, 0f);
            Result result = Push(Sphere(center, 0.05f), bone);
            Assert.IsTrue(result.Touched);
            Assert.AreEqual(expected, result.Length, 1e-6f);
        }

        [Test]
        public void ABoneCanBePushedTogetherCompletely()
        {
            CollidingBone bone = Bone(0f);
            bone.Shortest = 0f;
            Result result = Push(Placed(ColliderKind.Plane, float3.zero, 0f), bone);
            Assert.IsTrue(result.Touched);
            Assert.AreEqual(0f, result.Length);
            Assert.AreEqual(kDown, result.Direction);

            // It still collides then.
            bone.EndRadius = 0.02f;
            result = Push(Sphere(new float3(0.03f, 0f, 0f), 0.02f), bone, result.Direction, result.Length);
            Assert.IsTrue(result.Touched);
            AssertNear(-kRight, result.Direction);
        }

        // C5. Inside, the collider has its whole radius for them.
        [Test]
        public void WithoutARadiusNothingPushesBonesAway([Values(ColliderKind.Sphere, ColliderKind.Capsule)] ColliderKind kind, [Values] bool inside)
        {
            PlacedCollider collider = Placed(kind, new float3(0.01f, inside ? 0f : -0.1f, 0f), 0.05f);
            collider.Inside = inside;
            Assert.AreEqual(inside, ChainCollision.Touches(collider, Bone(0f), kDown, kLength, out _, out float depth));
            if (inside) Assert.AreEqual(math.distance(collider.Center, kLength * kDown) - 0.05f, depth, 1e-6f);
            Assert.IsTrue(Push(collider, Bone(0f, 0.001f)).Touched);
        }

        // C4.
        [Test]
        public void ThePlaceFollowsTheNode()
        {
            quaternion turn = quaternion.RotateZ(math.radians(90f));
            WorldPose node = WorldPose.Identity.Child(new LocalPose(new float3(5f, 0f, 0f), turn, new float3(1f, 2f, 3f)));
            PlacedCollider placed = ChainCollision.Place(new ColliderSettings
            {
                Kind = ColliderKind.Capsule, Radius = 0.1f, Height = 0.5f, Position = new float3(0.1f, 0.1f, 0.1f), Rotation = turn, Inside = true, BonesAsSpheres = true
            }, node);
            AssertNear(new float3(4.8f, 0.1f, 0.3f), placed.Center);
            AssertNear(kDown, placed.Up);
            Assert.AreEqual(0.3f, placed.Radius, 1e-6f);
            Assert.AreEqual(0.45f, placed.HalfHeight, 1e-6f);
            Assert.IsTrue(placed.Inside && placed.BonesAsSpheres);
        }

        // The sign of the scale makes nothing smaller.
        [Test]
        public void AMirroredNodeHasTheSameSize()
        {
            WorldPose node = WorldPose.Identity.Child(new LocalPose(0f, quaternion.identity, new float3(-3f, 1f, 2f)));
            PlacedCollider placed = ChainCollision.Place(new ColliderSettings { Kind = ColliderKind.Capsule, Radius = 0.1f, Height = 0.5f, Rotation = quaternion.identity }, node);
            Assert.AreEqual(0.3f, placed.Radius, 1e-6f);
            Assert.AreEqual(0.45f, placed.HalfHeight, 1e-6f);
        }

        [TestCase(ColliderKind.Capsule, 0.1f)]
        [TestCase(ColliderKind.Capsule, 0f)]
        [TestCase(ColliderKind.Sphere, 5f)]
        [TestCase(ColliderKind.Plane, 5f)]
        public void WhatHasNoLineIsRound(ColliderKind kind, float height) =>
            Assert.AreEqual(0f, ChainCollision.Place(new ColliderSettings { Kind = kind, Radius = 0.1f, Height = height, Rotation = quaternion.identity }, WorldPose.Identity).HalfHeight);

        [Test]
        public void NoColliderTouchesNothing()
        {
            PlacedCollider none = ChainCollision.Place(default, WorldPose.Identity);
            Assert.AreEqual(ColliderKind.None, none.Kind);
            Assert.IsFalse(Push(none, Bone(1f)).Touched);
        }

        // C1, the example of case 137.
        [TestCase(0f, false)]
        [TestCase(5e-7f, false)]
        [TestCase(0f, true)]
        public void TheWayOutOfTheVeryMiddleIsAlwaysTheSame(float z, bool capsule)
        {
            PlacedCollider collider = capsule ? Capsule(new float3(0f, -0.2f, 0f), math.up(), 0.1f) : Sphere(new float3(0f, -0.2f, z), 0.05f);
            Result result = Push(collider, Bone(0.02f));
            Assert.IsTrue(result.Touched);
            Assert.Less(math.distance(new float3(0.06607f, -0.18877f, 0f), result.Length * result.Direction), 1e-5f);
        }

        // C8. What was measured never comes to rest.
        [TestCase(ColliderKind.Sphere)]
        [TestCase(ColliderKind.Capsule)]
        public void BonesThatAreTooThickForAColliderStandStillInIt(ColliderKind kind)
        {
            // The end of the bone can reach it.
            float3 middle = kLength * math.normalize(new float3(0.05f, -1f, 0f));
            PlacedCollider collider = Placed(kind, middle, 0.05f);
            if (kind == ColliderKind.Capsule) collider.HalfHeight = 0.1f;
            collider.Inside = true;
            var bone = new SteppedBone(0.08f);
            for (int i = 0; i < 100; i++) bone.Step(collider);
            float3 before = bone.End;
            for (int i = 0; i < 10; i++)
            {
                bone.Step(collider);
                Assert.Less(math.distance(before, bone.End), 1e-6f);
            }
            Assert.AreEqual(middle.x, bone.End.x, 5e-4f);
        }

        // C11: in the order of the calls. Whichever comes last has the bone at its surface.
        [Test]
        public void TheOrderOfTheCollidersMatters()
        {
            PlacedCollider right = Sphere(new float3(0.05f, -0.15f, 0f), 0.05f), left = Sphere(new float3(-0.05f, -0.18f, 0f), 0.05f);
            CollidingBone bone = Bone(0.02f);
            Assert.Greater(Push(left, bone, Push(right, bone).Direction, kLength).Direction.x, 0.01f);
            Assert.Less(Push(right, bone, Push(left, bone).Direction, kLength).Direction.x, -0.01f);
        }

        // The end hasn't reached the line of the capsule yet, so the way back is the shortest, however close it is.
        [Test]
        public void AnEndThatOnlyJustMeetsACapsuleGoesBack()
        {
            PlacedCollider capsule = Capsule(new float3(0.03f, -0.20005f, 0f), kRight, 0.1f);
            Assert.IsTrue(ChainCollision.Touches(capsule, Bone(0.02f), kDown, kLength, out float3 way, out _));
            Assert.Less(math.distance(-kDown, way), 1e-3f);
        }

        // Compares with the formulas of the specification, written once more from its text and in double. Capsules are different on purpose.
        [Test]
        public void FollowsTheSpecificationAnywhere()
        {
            var random = new Random(8);
            int touched = 0;
            foreach (Situation s in Situations(ref random, 20000))
            {
                Result result = Push(s.Collider, s.Bone, s.Direction, s.Length);
                bool expected = Specification.Push(s.Collider, s.Bone, s.Direction, s.Length, out double3 direction, out double length, out double depth);

                // Right at the surface, rounding decides.
                if (math.abs(depth) < 1e-5) continue;
                if (expected != result.Touched || math.distance(direction, result.Direction) > 2e-4 || math.abs(length - result.Length) > 2e-5)
                    Assert.Fail($"{s}: {result.Touched} {result.Direction} {result.Length}, expected {expected} {direction} {length}");
                if (expected) touched++;
            }
            Assert.Greater(touched, 4000);
        }

        // What is left out to save time must never make a difference, also far away from the origin, where rounding errors are large.
        [TestCase(0f)]
        [TestCase(1f)]
        [TestCase(100f)]
        [TestCase(5000f)]
        public void OnlyLeavesOutWhatCantTouch(float far)
        {
            var random = new Random(9);
            int skipped = 0, atTheEdge = 0;
            foreach (Situation s in Situations(ref random, 40000))
            {
                PlacedCollider collider = s.Collider;
                CollidingBone bone = s.Bone;
                bone.Start += new float3(far, -far, far / 3f);
                collider.Center += bone.Start;
                bool isClose = random.NextBool();
                if (isClose)
                {
                    // In line with the bone and only just touching its end, or only just not.
                    collider.Up = random.NextBool() ? s.Direction : -s.Direction;
                    bone.EndRadius = math.max(bone.StartRadius, bone.EndRadius);
                    collider.Center = bone.Start + (s.Length + collider.HalfHeight + collider.Radius + bone.EndRadius) * random.NextFloat(0.9999f, 1.0001f) * s.Direction;
                }
                bool touches = ChainCollision.Touches(collider, bone, s.Direction, s.Length, out _, out _);
                if (isClose && touches) atTheEdge++;
                if (!ChainCollision.IsOutOfReach(collider, bone, s.Direction, s.Length)) continue;
                skipped++;
                if (touches) Assert.Fail(s.ToString());
            }
            Assert.Greater(atTheEdge, 1000);
            Assert.Greater(skipped, 1000);
        }

        [Test]
        public void RepeatsExactly()
        {
            var random = new Random(10);
            Situation[] all = Situations(ref random, 2000).ToArray();
            Result[] first = all.Select(s => Push(s.Collider, s.Bone, s.Direction, s.Length)).ToArray();
            for (int i = all.Length - 1; i >= 0; i--) Assert.AreEqual(first[i], Push(all[i].Collider, all[i].Bone, all[i].Direction, all[i].Length));
        }

        private static readonly float3[] kScales = { 1f, 0f, -1f, new float3(1f, 2f, 3f), new float3(1f, 0f, 1f), new float3(-1f, 2f, 0.1f), new float3(-0.5f, -2f, -3f), 1e-20f, 1e15f };

        // Every combination of what can be zero, far too large or in exactly the same place. The length is always allowed.
        [Test]
        public void NothingLeadsToNaN(
            [Values(ColliderKind.Sphere, ColliderKind.Capsule, ColliderKind.Plane)] ColliderKind kind, [Values] bool inside, [Values] bool bonesAsSpheres, [ValueSource(nameof(kScales))] float3 scale)
        {
            float[] sizes = { 0f, 0.05f, 1e-30f, 1e18f }, lengths = { 0f, kLength }, radii = { 0f, 0.02f, 1f };
            float3[] places = { 0f, new float3(0f, -0.1f, 0f), new float3(0f, -0.2f, 0f), new float3(0f, -0.02f, 0f), new float3(1e-30f, -0.1f, 0f), 1e18f };

            // Below the second parent, the node is skewed.
            WorldPose uneven = WorldPose.Identity.Child(new LocalPose(0f, quaternion.EulerXYZ(0.4f, 1f, 2f), new float3(1f, 3f, 1f)));
            foreach (WorldPose parent in new[] { WorldPose.Identity, uneven })
            foreach (float radius in sizes)
            foreach (float height in sizes)
            {
                var settings = new ColliderSettings { Kind = kind, Radius = radius, Height = height, Rotation = quaternion.identity, Inside = inside, BonesAsSpheres = bonesAsSpheres };
                PlacedCollider placed = ChainCollision.Place(settings, parent.Child(new LocalPose(0f, quaternion.RotateX(0.3f), scale)));
                foreach (float3 place in places)
                foreach (float length in lengths)
                foreach (float startRadius in radii)
                foreach (float endRadius in radii)
                {
                    placed.Center = place;
                    CollidingBone bone = Bone(startRadius, endRadius);
                    bone.Shortest = 0f;
                    Result result = Push(placed, bone, kDown, length);
                    bool isValid = math.abs(math.length(result.Direction) - 1f) < 1e-5f && result.Length >= 0f && result.Length <= kLength;
                    bool isUnchanged = math.all(result.Direction == kDown) && result.Length == length;
                    if (!isValid || (!result.Touched && !isUnchanged))
                        Assert.Fail($"radius {radius}, height {height}, place {place}, length {length}, bone {startRadius} {endRadius}: {result.Touched} {result.Direction} {result.Length}");
                }
            }
        }

        private struct Result
        {
            public bool Touched;
            public float3 Direction;
            public float Length;
        }

        private static Result Push(PlacedCollider collider, CollidingBone bone) => Push(collider, bone, kDown, kLength);

        private static Result Push(PlacedCollider collider, CollidingBone bone, float3 direction, float length)
        {
            var result = new Result { Direction = direction, Length = length };
            result.Touched = ChainCollision.Push(collider, bone, ref result.Direction, ref result.Length);
            return result;
        }

        private static PlacedCollider Placed(ColliderKind kind, float3 center, float radius) => new PlacedCollider { Kind = kind, Center = center, Up = math.up(), Radius = radius };

        private static PlacedCollider Sphere(float3 center, float radius) => Placed(ColliderKind.Sphere, center, radius);

        private static PlacedCollider Capsule(float3 center, float3 up, float halfHeight)
        {
            PlacedCollider capsule = Placed(ColliderKind.Capsule, center, 0.05f);
            capsule.Up = math.normalize(up);
            capsule.HalfHeight = halfHeight;
            return capsule;
        }

        // Independent of the solver. Negative when they don't touch.
        private static float DepthOf(PlacedCollider collider, CollidingBone bone, float3 direction, float length)
        {
            Specification.Push(collider, bone, direction, length, out _, out _, out double depth);
            return (float)depth;
        }

        private static CollidingBone Bone(float radius) => Bone(radius, radius);

        // Doesn't stretch.
        private static CollidingBone Bone(float startRadius, float endRadius) =>
            new CollidingBone { StartRadius = startRadius, EndRadius = endRadius, Shortest = kLength, Longest = kLength };

        // In radians.
        private static float Angle(float3 from, float3 to) => math.atan2(math.length(math.cross(from, to)), math.dot(from, to));

        private static void AssertNear(float3 expected, float3 actual) => Assert.Less(math.distance(expected, actual), 2e-6f, $"{expected}, {actual}");

        private struct Situation
        {
            public PlacedCollider Collider;
            public CollidingBone Bone;
            public float3 Direction;
            public float Length;

            public override readonly string ToString() =>
                $"{Collider.Kind} at {Collider.Center} up {Collider.Up} radius {Collider.Radius} half {Collider.HalfHeight} inside {Collider.Inside} spheres {Collider.BonesAsSpheres}, "
                + $"bone {Direction} * {Length}, radii {Bone.StartRadius} {Bone.EndRadius}, between {Bone.Shortest} and {Bone.Longest}";
        }

        // Bones that can stretch or not, with colliders around them.
        private static List<Situation> Situations(ref Random random, int count)
        {
            var all = new List<Situation>();
            for (int i = 0; i < count; i++)
            {
                var kind = (ColliderKind)random.NextInt(1, 4);
                var bone = new CollidingBone
                {
                    StartRadius = random.NextInt(4) > 0 ? random.NextFloat(0.05f) : 0f, EndRadius = random.NextInt(4) > 0 ? random.NextFloat(0.05f) : 0f,
                    Shortest = kLength * (random.NextBool() ? 1f : random.NextFloat(0.1f, 1f)), Longest = kLength * (random.NextBool() ? 1f : random.NextFloat(1f, 2f))
                };
                all.Add(new Situation
                {
                    Collider = new PlacedCollider
                    {
                        Kind = kind, Center = random.NextFloat3Direction() * random.NextFloat(0.4f), Up = random.NextFloat3Direction(), Radius = random.NextFloat(0.15f),
                        HalfHeight = kind == ColliderKind.Capsule ? random.NextFloat(0.3f) : 0f, Inside = random.NextInt(4) == 0, BonesAsSpheres = random.NextInt(4) == 0
                    },
                    Bone = bone,
                    Direction = random.NextFloat3Direction(),
                    Length = random.NextFloat(bone.Shortest, bone.Longest)
                });
            }
            return all;
        }

        // Steps of the simple rules (forces.md, F2 and F7) with restore 0.2, bounce 0.2 and no gravity. The joint doesn't move.
        private sealed class SteppedBone
        {
            private const float kRestore = 0.2f, kKept = 0.99f * 0.2f;

            private readonly CollidingBone _bone;
            private float3 _velocity;

            public SteppedBone(float radius)
            {
                _bone = Bone(radius);
                End = kLength * kDown;
            }

            public float3 End { get; private set; }

            // Returns how far it is from straight down, in degrees.
            public float Step(PlacedCollider collider)
            {
                float3 move = kKept * _velocity + (1f - kKept) * kRestore * (kLength * kDown - End);
                Result result = Push(collider, _bone, math.normalize(End + move), kLength);
                _velocity = result.Touched ? ChainCollision.KeptVelocity * move : move;
                if (math.dot(result.Direction, kDown) > 0.999999f) result.Direction = kDown;
                End = result.Length * result.Direction;
                return math.degrees(Angle(kDown, result.Direction));
            }
        }

        // collision.md once more, in the same order and with its names. Only C6 is different: the real shortest distance.
        private static class Specification
        {
            // depth is negative when they don't touch.
            public static bool Push(in PlacedCollider collider, in CollidingBone bone, double3 w, double len, out double3 direction, out double length, out double depth)
            {
                double rA = bone.StartRadius, rB = bone.EndRadius, hh = collider.HalfHeight;
                double3 A = bone.Start, B = A + len * w, C = collider.Center, up = collider.Up, push;
                direction = w;
                length = len;
                depth = -1;
                if (collider.Kind == ColliderKind.Plane)
                {
                    double above = math.dot(B - C, up) - rB;
                    depth = -above;
                    push = -above * up;
                }
                else
                {
                    if (rA == 0 && rB == 0 && !collider.Inside) return false;
                    double3 E = collider.Kind == ColliderKind.Sphere ? C : Nearest(C - hh * up, C + hh * up, B);
                    if (collider.Inside)
                    {
                        double D = math.length(B - E), limit = math.max(0.0, collider.Radius - rB);
                        depth = D - limit;
                        push = (B - E) / D * (limit - D);
                    }
                    else
                    {
                        double3 inset = A + math.min(rA, math.length(B - A)) * math.normalize(B - A);
                        double3 K = collider.BonesAsSpheres ? B : Nearest(inset, B, E);
                        if (!collider.BonesAsSpheres && collider.Kind == ColliderKind.Capsule) FindClosest(inset, B, C - hh * up, C + hh * up, out K, out E);
                        double br = collider.BonesAsSpheres ? rB : rA + (rB - rA) * math.length(K - A) / math.length(B - A);
                        double D = math.length(K - E), R = collider.Radius + br;
                        depth = R - D;
                        push = (K - E) / D * (R - D);
                    }
                }
                if (depth <= 0) return false;
                double3 z = B + push - A;
                direction = math.normalize(z);
                length = math.clamp(math.min(len, math.length(z)), bone.Shortest, bone.Longest);
                return true;
            }

            // Between two lines from a to b and from c to d. Tries all four ends, and where the lines pass each other.
            private static void FindClosest(double3 a, double3 b, double3 c, double3 d, out double3 onFirst, out double3 onSecond)
            {
                var pairs = new List<(double3 First, double3 Second)> { (b, Nearest(c, d, b)), (a, Nearest(c, d, a)), (Nearest(a, b, c), c), (Nearest(a, b, d), d) };
                double3 across = math.cross(b - a, d - c);
                double square = math.dot(across, across);
                if (square > 1e-20)
                {
                    double s = math.dot(math.cross(c - a, d - c), across) / square, t = math.dot(math.cross(c - a, b - a), across) / square;
                    if (s > 0 && s < 1 && t > 0 && t < 1) pairs.Add((a + s * (b - a), c + t * (d - c)));
                }
                (onFirst, onSecond) = pairs.OrderBy(pair => math.distance(pair.First, pair.Second)).First();
            }

            public static double3 Nearest(double3 from, double3 to, double3 point)
            {
                double3 line = to - from;
                double square = math.dot(line, line);
                return square > 0 ? from + math.saturate(math.dot(point - from, line) / square) * line : from;
            }
        }
    }
}
