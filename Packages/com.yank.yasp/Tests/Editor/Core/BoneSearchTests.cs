using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // Finding the bone that a hand or a mouse is at.
    public class BoneSearchTests
    {
        [TestCase(0.5f, 2f, 0f, 0.5f, 2f)]
        [TestCase(-3f, 4f, 0f, 0f, 5f)]
        [TestCase(5f, 0f, 3f, 1f, 5f)]
        public void PointsHaveAClosestPlace(float x, float y, float z, float expectedAlong, float expectedDistance)
        {
            float distance = BoneSearch.FindClosest(float3.zero, new float3(1f, 0f, 0f), new float3(x, y, z), out float along);
            Assert.AreEqual(expectedAlong, along, 1e-6f);
            Assert.AreEqual(expectedDistance, distance, 1e-6f);
        }

        // The bone goes along X, from 0 to 1.
        [TestCase("across", 0.25f, 5f, 1f)]
        [TestCase("past the end", 1f, 5f, 2f)]
        [TestCase("behind", 0.5f, 0f, 5f)]
        [TestCase("starts at the bone", 0.75f, 0f, 0f)]
        public void RaysHaveAClosestPlace(string ray, float expectedAlong, float expectedDepth, float expectedDistance)
        {
            float3 origin = new float3(0.25f, 1f, -5f);
            float3 direction = math.forward();
            if (ray == "past the end") origin = new float3(3f, 0f, -5f);
            if (ray == "behind") origin = new float3(0.5f, 0f, 5f);
            if (ray == "starts at the bone") origin = new float3(0.75f, 0f, 0f);
            float distance = BoneSearch.FindClosest(float3.zero, new float3(1f, 0f, 0f), origin, direction, out float along, out float depth);
            Assert.AreEqual(expectedAlong, along, 1e-6f);
            Assert.AreEqual(expectedDepth, depth, 1e-5f);
            Assert.AreEqual(expectedDistance, distance, 1e-5f);
        }

        // Against trying many places. Some of the rays go along the bone, and some bones have no length.
        [Test]
        public void NothingIsCloserThanTheClosestPlace()
        {
            var random = new Random(4);
            for (int round = 0; round < 500; round++)
            {
                float3 start = random.NextFloat3(-1f, 1f);
                float3 direction = random.NextFloat3Direction();
                float3 end = round % 10 == 0 ? start : round % 10 == 1 ? start + direction * random.NextFloat(-1f, 1f) : random.NextFloat3(-1f, 1f);
                float3 origin = random.NextFloat3(-1f, 1f);
                float distance = BoneSearch.FindClosest(start, end, origin, direction, out float along, out float depth);
                Assert.AreEqual(distance, math.distance(math.lerp(start, end, along), origin + depth * direction), 1e-5f, $"Round {round}");
                Assert.IsTrue(along >= 0f && along <= 1f && depth >= 0f, $"Round {round}");
                float point = BoneSearch.FindClosest(start, end, origin, out _);
                for (int i = 0; i <= 50; i++)
                {
                    float3 place = math.lerp(start, end, i / 50f);
                    Assert.LessOrEqual(point, math.distance(place, origin) + 1e-5f, $"Round {round}");
                    float ahead = math.max(0f, math.dot(place - origin, direction));
                    Assert.LessOrEqual(distance, math.distance(place, origin + ahead * direction) + 1e-5f, $"Round {round}");
                }
            }
        }

        // The first bone goes along X and the second one up from there. Only where bones are shown counts, also with another origin.
        [Test]
        public void TheClosestBoneIsFound()
        {
            using ChainScene scene = Corner(0f);
            Assert.IsTrue(scene.Scene.TryFindBone(0, new float3(0.05f, 0.02f, 0f), 0.03f, out FoundBone found));
            Assert.AreEqual(0, found.Chain);
            Assert.AreEqual(2, found.Node, "The joint at the end of the bone");
            Assert.AreEqual(0.02f, found.Distance, 1e-6f);
            PoseAssert.Near(new float3(0.05f, 0f, 0f), found.Place, 1e-6f, "Place");

            Assert.IsTrue(scene.Scene.TryFindBone(0, new float3(0.12f, 0.07f, 0f), 0.03f, out found));
            Assert.AreEqual(3, found.Node);
            Assert.IsFalse(scene.Scene.TryFindBone(0, new float3(0.14f, 0.07f, 0f), 0.03f, out _), "Too far away");

            scene.Frame(1f, new LocalPose(new float3(5f, 0f, 0f), quaternion.identity, 1f));
            scene.Scene.Block.MoveOrigin(new float3(5f, 1f, 0f));
            Assert.IsFalse(scene.Scene.TryFindBone(0, new float3(0.05f, 0.02f, 0f), 0.03f, out _), "It isn't there any more.");
            scene.Frames(300, ChainScene.kStep, new LocalPose(new float3(5f, 0f, 0f), quaternion.identity, 1f));
            Assert.IsTrue(scene.Scene.TryFindBone(0, new float3(5.05f, 0.02f, 0f), 0.03f, out found));
            PoseAssert.Near(new float3(5.05f, 0f, 0f), found.Place, 1e-5f, "Place");
        }

        // The radius of the bone counts, with the size of the character. Inside of several, the one whose middle is closest.
        [TestCase(1f)]
        [TestCase(2f)]
        public void ThickBonesAreEasierToReach(float scale)
        {
            using ChainScene scene = Corner(0.03f);
            scene.Frame(1f, new LocalPose(float3.zero, quaternion.identity, scale));
            Assert.IsTrue(scene.Scene.TryFindBone(0, scale * new float3(0.05f, -0.04f, 0f), 0.011f * scale, out FoundBone found));
            Assert.AreEqual(0.01f * scale, found.Outside, 1e-5f);
            Assert.AreEqual(0.04f * scale, found.Distance, 1e-5f);
            Assert.IsFalse(scene.Scene.TryFindBone(0, scale * new float3(0.05f, -0.045f, 0f), 0.01f * scale, out _));

            Assert.IsTrue(scene.Scene.TryFindBone(0, scale * new float3(0.09f, 0.02f, 0f), 0f, out found));
            Assert.AreEqual(3, found.Node);
            Assert.AreEqual(0f, found.Outside);
            Assert.IsTrue(scene.Scene.TryFindBone(0, scale * new float3(0.08f, 0.01f, 0f), 0f, out found));
            Assert.AreEqual(2, found.Node);
        }

        // From the right, the second bone is in front. From above it's the same bone, seen from its end. From below, the first one is in front.
        [Test]
        public void TheBoneInFrontIsFoundOnARay()
        {
            using ChainScene scene = Corner(0.01f);
            Assert.IsTrue(scene.Scene.TryFindBoneOnRay(0, new float3(1f, 0.005f, 0f), new float3(-3f, 0f, 0f), 0.01f, out FoundBone found));
            Assert.AreEqual(3, found.Node);
            Assert.AreEqual(0.9f, found.Depth, 0.01f);
            Assert.IsTrue(scene.Scene.TryFindBoneOnRay(0, new float3(-1f, 0.005f, 0f), new float3(1f, 0f, 0f), 0.01f, out found));
            Assert.AreEqual(2, found.Node);
            Assert.IsTrue(scene.Scene.TryFindBoneOnRay(0, new float3(0.04f, 0.03f, -1f), math.forward(), 0.021f, out found));
            Assert.AreEqual(2, found.Node);
            Assert.AreEqual(1f, found.Depth, 1e-5f);
            Assert.AreEqual(0.02f, found.Outside, 1e-5f);
            Assert.IsFalse(scene.Scene.TryFindBoneOnRay(0, new float3(0.04f, 0.03f, -1f), math.forward(), 0.019f, out _), "Too far away");
            Assert.IsFalse(scene.Scene.TryFindBoneOnRay(0, new float3(0.04f, 0f, -1f), math.back(), 0.01f, out _), "Behind the camera");
            Assert.IsFalse(scene.Scene.TryFindBoneOnRay(0, new float3(0.04f, 0f, 0f), float3.zero, 0.01f, out _), "No direction");
        }

        // Grabbing the result has to do something, so bones below a joint that doesn't turn are left out.
        [Test]
        public void OnlyBonesThatCanMoveAreFound()
        {
            SimDescription description = ChainScene.Tree(new[] { -1, 0, 1, 1, 2 }, node => node == 3 ? new float3(0f, 0.1f, 0f) : new float3(0.1f, 0f, 0f), default);
            description.Chains[0].BranchTurn = BranchTurn.None;
            using (var scene = new ChainScene(description))
            {
                Assert.IsFalse(scene.Scene.TryFindBone(0, new float3(0f, 0.05f, 0f), 0.02f, out _));
                Assert.IsTrue(scene.Scene.TryFindBone(0, new float3(0.05f, 0f, 0f), 1f, out FoundBone found));
                Assert.AreEqual(4, found.Node);
            }
            description.Chains[0].BranchTurn = BranchTurn.Average;
            using (var scene = new ChainScene(description))
            {
                Assert.IsTrue(scene.Scene.TryFindBone(0, new float3(0f, 0.05f, 0f), 0.02f, out FoundBone found));
                Assert.AreEqual(3, found.Node);
            }
        }

        // For the closest bone of several chains.
        [Test]
        public void ResultsCanBeCompared()
        {
            var near = new FoundBone { Outside = 0f, Distance = 0.02f, Depth = 1f };
            var behind = new FoundBone { Outside = 0f, Distance = 0.01f, Depth = 2f };
            var beside = new FoundBone { Outside = 0.01f, Distance = 0.01f, Depth = 0.5f };
            var sameDepth = new FoundBone { Outside = 0f, Distance = 0.01f, Depth = 1f };
            Assert.IsTrue(near.IsCloserThan(behind) && near.IsCloserThan(beside) && sameDepth.IsCloserThan(near));
            Assert.IsFalse(behind.IsCloserThan(near) || beside.IsCloserThan(near) || near.IsCloserThan(near));
        }

        // Two bones of 0.1 m that keep still.
        private static ChainScene Corner(float radius)
        {
            SimDescription description = ChainScene.Line(2, new JointSettings { ReturnStrength = 1f, StartRadius = radius, EndRadius = radius });
            description.Nodes[3].Rest.Position = new float3(0f, 0.1f, 0f);
            return new ChainScene(description);
        }
    }
}
