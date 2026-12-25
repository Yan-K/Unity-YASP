using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // Chains that a hand holds. Unless something else is said, the chain goes along X from zero, with bones of 0.1 m, and its last joint is held.
    public class ChainGrabTests
    {
        private const float kStep = ChainScene.kStep;
        private const float kBone = 0.1f;

        private static readonly JointSettings kSwinging = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.6f, Stiffness = 0.1f, Gravity = 0.3f };

        private static JointSettings With(Func<JointSettings, JointSettings> change) => change(kSwinging);

        private static ChainScene NewScene(int bones, JointSettings settings, float follow, bool advanced = false, RunMode mode = RunMode.Direct)
        {
            SimDescription description = ChainScene.Line(bones, settings, advanced);
            description.Chains[0].Motion.GrabFollow = follow;
            return new ChainScene(description, mode);
        }

        // The direction of every bone, and how long it is compared to the rest pose.
        private static float3[] Bones(ChainScene scene, int count) => Enumerable.Range(0, count).Select(scene.Bone).ToArray();

        private static float3[] Places(ChainScene scene, int nodes) => Enumerable.Range(0, nodes).Select(scene.Position).ToArray();

        private static float LargestMove(float3[] from, float3[] to) => from.Zip(to, (a, b) => math.distance(a, b)).Max();

        // How far the joints move in one frame at most, in this many frames.
        private static float PlayStill(ChainScene scene, int nodes, int frames, float deltaTime)
        {
            float most = 0f;
            float3[] last = Places(scene, nodes);
            for (int i = 0; i < frames; i++)
            {
                scene.Scene.Advance(deltaTime);
                float3[] now = Places(scene, nodes);
                most = math.max(most, LargestMove(last, now));
                last = now;
            }
            return most;
        }

        private static float3 Circle(float time) => new float3(0.25f * math.cos(2f * time), 0.3f * math.sin(3f * time), 0.2f);

        // With GrabFollow 1, in every frame that is shown, also between two steps and while the character moves.
        [Test]
        public void TheJointIsAlwaysInTheHand([Values(30, 60, 144)] int rate, [Values] bool advanced, [Values] RunMode mode)
        {
            using ChainScene scene = NewScene(6, kSwinging, 1f, advanced, mode);
            scene.Frame(0f, LocalPose.Identity);
            scene.Scene.Grab(0, 7, Circle(0f));
            for (int i = 1; i < 3 * rate; i++)
            {
                float time = (float)i / rate;
                scene.Scene.MoveGrab(0, 7, Circle(time));
                scene.Frame(1f / rate, new float3(0.1f * math.sin(5f * time), 0f, 0f), quaternion.RotateY(0.3f * time));
                PoseAssert.Near(Circle(time), scene.Position(7), 1e-5f, $"Frame {i}");
                for (int bone = 0; bone < 6; bone++) Assert.AreEqual(kBone, math.length(scene.Bone(bone)), 1e-6f, $"Frame {i}, bone {bone}");
            }
        }

        // Between two steps the bones that aren't held go from one step to the next, and not back and forth. So the way that they go in a second is
        // about as long as with one frame per step.
        [Test]
        public void BetweenStepsTheBonesDoNotFlicker([Values] bool advanced)
        {
            float Way(int rate)
            {
                using ChainScene scene = NewScene(8, new JointSettings { ReturnStrength = 0.1f, Bounce = 0.5f, Gravity = 0.8f }, 1f, advanced);
                scene.Frames(60, kStep, LocalPose.Identity);
                scene.Scene.Grab(0, 9, scene.Position(9));
                float way = 0f;
                for (int i = 1; i <= 3 * rate; i++)
                {
                    float time = (float)i / rate;
                    float3 before = scene.Position(5);
                    scene.Scene.MoveGrab(0, 9, new float3(0.4f + 0.2f * math.sin(4f * time), 0.2f * math.cos(3f * time), 0.1f));
                    scene.Frame(1f / rate, LocalPose.Identity);
                    if (time > 1f) way += math.distance(before, scene.Position(5));
                }
                return way;
            }
            float expected = Way(60);
            Assert.AreEqual(expected, Way(144), 0.1f * expected);
            Assert.AreEqual(expected, Way(90), 0.1f * expected);
        }

        // Also when no time passes at all, like in a game that is paused.
        [Test]
        public void TheHandCanMoveWithoutTime()
        {
            using ChainScene scene = NewScene(4, kSwinging, 1f);
            scene.Frames(10, kStep, LocalPose.Identity);
            scene.Scene.Grab(0, 5, new float3(0.2f, 0.2f, 0f));
            scene.Frame(0f, LocalPose.Identity);
            PoseAssert.Near(new float3(0.2f, 0.2f, 0f), scene.Position(5), 1e-5f, "Held");
            scene.Scene.MoveGrab(0, 5, new float3(0.1f, 0.3f, 0f));
            scene.Frame(0f, LocalPose.Identity);
            PoseAssert.Near(new float3(0.1f, 0.3f, 0f), scene.Position(5), 1e-5f, "Moved");
        }

        // One bone that nothing else moves, so the way that is left can be calculated: each step goes this part of it in a straight line, and then
        // the bone has its length again.
        [TestCase(0f, 0f)]
        [TestCase(0f, 0.25f)]
        [TestCase(0.5f, 0f)]
        [TestCase(0.5f, 0.25f)]
        [TestCase(1f, 0f)]
        public void EachStepGoesAPartOfTheWay(float follow, float returnStrength)
        {
            using ChainScene scene = NewScene(1, new JointSettings { ReturnStrength = returnStrength }, follow);
            scene.Frame(0f, LocalPose.Identity);
            scene.Scene.Grab(0, 2, new float3(0f, kBone, 0f));
            float3 expected = new float3(kBone, 0f, 0f);
            for (int i = 0; i < 10; i++)
            {
                scene.Frame(kStep, LocalPose.Identity);
                expected = math.lerp(expected, new float3(0f, kBone, 0f), math.lerp(returnStrength, 1f, follow));
                expected *= kBone / math.length(expected);
                PoseAssert.Near(expected, scene.Position(2), 1e-6f, $"Step {i}");
            }
        }

        // Then the bones swing to the hand and past it, as they do around their rest pose.
        [Test]
        public void WithoutFollowTheBonesSwingToTheHand([Values] bool advanced)
        {
            using ChainScene scene = NewScene(1, new JointSettings { ReturnStrength = 0.1f, Bounce = 0.9f }, 0f, advanced);
            scene.Frame(0f, LocalPose.Identity);
            scene.Scene.Grab(0, 2, new float3(0f, kBone, 0f));
            float furthest = 0f;
            for (int i = 0; i < 600; i++)
            {
                scene.Frame(kStep, LocalPose.Identity);
                if (i == 0) Assert.Less(scene.Angle(0), 10f, "It takes some time.");
                furthest = math.max(furthest, scene.Angle(0));
            }
            Assert.Greater(furthest, 95f);
            Assert.AreEqual(90f, scene.Angle(0), 0.1f);
        }

        // The first hand is too far away for straight bones, and the second one also for the longest ones.
        [Test]
        public void BonesGetStraightAndThenLonger([Values(0f, 0.5f, 1f)] float follow, [Values] bool advanced)
        {
            SimDescription description = ChainScene.Line(3, default, advanced);
            ChainMotion motion = description.Chains[0].Motion;
            motion.GrabFollow = follow;
            // StretchResponse is 0: a hand doesn't need it.
            for (int i = 0; i < 3; i++) motion.Joints[i] = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.3f, StretchLimit = 0.2f * (i + 1) };
            using var scene = new ChainScene(description);
            float3 toward = math.normalize(new float3(1f, 2f, 0.5f));

            void Check(float distance, float part)
            {
                if (!scene.Scene.MoveGrab(0, 4, distance * toward)) scene.Scene.Grab(0, 4, distance * toward);
                scene.Frames(600, kStep, LocalPose.Identity);
                for (int bone = 0; bone < 3; bone++)
                    PoseAssert.Near(kBone * (1f + part * 0.2f * (bone + 1)) * toward, scene.Bone(bone), 3e-4f, $"{distance} m, bone {bone}");
            }
            Check(0.3f, 0f);
            Check(0.36f, 0.5f);
            Check(0.42f, 1f);
            Check(5f, 1f);
            Check(0.33f, 0.25f);

            scene.Scene.ReleaseAll(0);
            scene.Frames(600, kStep, LocalPose.Identity);
            for (int bone = 0; bone < 3; bone++) PoseAssert.Near(new float3(kBone, 0f, 0f), scene.Bone(bone), 1e-4f, $"Released, bone {bone}");
        }

        // The other way around: they fold first. The middle bone is as long as both others together and a bit more.
        [Test]
        public void BonesFoldAndThenGetShorter()
        {
            SimDescription description = ChainScene.Line(3, new JointSettings { ReturnStrength = 0.2f, SquashLimit = 0.5f });
            description.Nodes[3].Rest.Position = new float3(0.3f, 0f, 0f);
            description.Chains[0].Motion.GrabFollow = 1f;
            using var scene = new ChainScene(description);
            scene.Scene.Grab(0, 4, new float3(0.12f, 0.05f, 0f));
            scene.Frames(300, kStep, LocalPose.Identity);
            PoseAssert.Near(new float3(0.12f, 0.05f, 0f), scene.Position(4), 1e-5f, "Folded");
            Assert.AreEqual(0.3f, math.length(scene.Bone(1)), 1e-5f);

            // Folded bones end at 0.1 m, and at 0.05 m with all that they can get shorter.
            scene.Scene.MoveGrab(0, 4, new float3(0.075f, 0f, 0f));
            scene.Frames(300, kStep, LocalPose.Identity);
            PoseAssert.Near(new float3(0.075f, 0f, 0f), scene.Position(4), 1e-4f, "Shorter");
            Assert.AreEqual(0.75f * 0.3f, math.length(scene.Bone(1)), 0.01f);
        }

        // The bones are in one line with the hand, so nothing says which way they should bend. They go down, or along the root.
        [Test]
        public void StraightBonesBendWhenTheHandComesCloser([Values(0f, 0.5f, 1f)] float follow, [Values] bool down)
        {
            JointSettings settings = kSwinging;
            if (!down) settings.Gravity = 0f;
            SimDescription description = ChainScene.Line(5, settings);
            float3 bone = down ? new float3(0f, -kBone, 0f) : new float3(kBone, 0f, 0f);
            for (int node = 2; node < 7; node++) description.Nodes[node].Rest.Position = bone;
            description.Chains[0].Motion.GrabFollow = follow;
            using var scene = new ChainScene(description);
            scene.Scene.Grab(0, 6, 3f * bone);
            scene.Frames(600, kStep, LocalPose.Identity);
            PoseAssert.Near(3f * bone, scene.Position(6), 1e-4f, "The held joint");
            for (int i = 0; i < 5; i++) Assert.AreEqual(kBone, math.length(scene.Bone(i)), 1e-5f);
        }

        // Loose bones hang down between the root and the hand, as they do without a hand.
        [Test]
        public void LooseBonesHangDown([Values(0f, 0.5f, 1f)] float follow)
        {
            using ChainScene scene = NewScene(6, new JointSettings { ReturnStrength = 0.3f, Bounce = 0.3f, Gravity = 0.8f }, follow);
            scene.Frames(100, kStep, LocalPose.Identity);
            float3 from = scene.Position(7);
            scene.Scene.Grab(0, 7, from);
            for (int i = 1; i <= 60; i++)
            {
                scene.Scene.MoveGrab(0, 7, math.lerp(from, new float3(0.4f, 0f, 0f), i / 60f));
                scene.Frame(kStep, LocalPose.Identity);
            }
            scene.Frames(600, kStep, LocalPose.Identity);
            PoseAssert.Near(new float3(0.4f, 0f, 0f), scene.Position(7), 1e-4f, "The held joint");
            Assert.Less(scene.Position(4).y, -0.1f);
        }

        private static readonly string[] kOutOfReach =
        {
            "cone", "wide cone", "hinge", "polar", "in a ball", "in the middle of a ball", "behind a ball", "behind a capsule", "in a capsule", "below the floor",
            "ball and cone", "too far", "just too far", "longer than long"
        };

        // As far as it can, and no further. These are the situations where the hand pulls a bone into something that stops it. The bones get there
        // soon, without Grab Follow by swinging, and then keep still for 5 seconds.
        [Test]
        public void BonesKeepStillWhereTheHandIsOutOfReach([ValueSource(nameof(kOutOfReach))] string situation, [Values(0f, 0.5f, 1f)] float follow)
        {
            // Each situation at each frame rate, and each Grab Follow at each frame rate, without three times as many cases: the frame rate goes
            // round with the situation. Both rules, without twice as many.
            int rate = new[] { 30, 60, 144 }[(Array.IndexOf(kOutOfReach, situation) + (int)(2f * follow)) % 3];
            bool advanced = rate == 60;
            JointSettings settings = kSwinging;
            settings.StartRadius = settings.EndRadius = 0.02f;
            float3 hand = new float3(0.35f, -0.35f, 0.05f);
            var colliders = new List<(float3 Place, quaternion Rotation, ColliderSettings Shape)>();
            void Ball(float3 place, float radius) => colliders.Add((place, quaternion.identity, new ColliderSettings { Kind = ColliderKind.Sphere, Radius = radius, Rotation = quaternion.identity }));
            void Limit(LimitKind kind, float bend) => settings.Limit = LimitSettings.FromDegrees(kind, bend, bend, 0f);
            switch (situation)
            {
                case "cone":
                    Limit(LimitKind.Cone, 20f);
                    hand = new float3(0.1f, 0.2f, 0.1f);
                    break;
                case "wide cone":
                    // Exactly behind, so it's as far to every side.
                    Limit(LimitKind.Cone, 60f);
                    hand = new float3(0f, 2f, 0f);
                    break;
                case "hinge":
                    Limit(LimitKind.Hinge, 30f);
                    break;
                case "polar":
                    Limit(LimitKind.Polar, 30f);
                    hand = new float3(-0.1f, 0.3f, 0.2f);
                    break;
                case "in a ball":
                    Ball(new float3(0.3f, -0.3f, 0f), 0.1f);
                    break;
                case "in the middle of a ball":
                    Ball(hand, 0.1f);
                    break;
                case "behind a ball":
                    Ball(new float3(0.2f, -0.2f, 0.01f), 0.1f);
                    break;
                case "behind a capsule":
                    colliders.Add((new float3(0.2f, -0.25f, 0f), quaternion.RotateX(0.5f * math.PI),
                        new ColliderSettings { Kind = ColliderKind.Capsule, Radius = 0.06f, Height = 0.6f, Rotation = quaternion.identity }));
                    hand = new float3(2f, -2f, 0f);
                    break;
                case "in a capsule":
                    colliders.Add((new float3(0.2f, -0.25f, 0f), quaternion.RotateX(0.5f * math.PI),
                        new ColliderSettings { Kind = ColliderKind.Capsule, Radius = 0.06f, Height = 0.6f, Rotation = quaternion.identity }));
                    hand = new float3(0.2f, -0.25f, 0.02f);
                    break;
                case "below the floor":
                    colliders.Add((new float3(0f, -0.3f, 0f), quaternion.identity, new ColliderSettings { Kind = ColliderKind.Plane, Rotation = quaternion.identity }));
                    hand = new float3(0.2f, -0.8f, 0f);
                    break;
                case "ball and cone":
                    Ball(new float3(0.25f, -0.25f, 0f), 0.1f);
                    Limit(LimitKind.Cone, 30f);
                    break;
                case "too far":
                    hand = new float3(3f, 2f, 1f);
                    break;
                case "just too far":
                    hand = new float3(0f, 0.6001f, 0f);
                    break;
                case "longer than long":
                    settings.StretchLimit = 0.5f;
                    hand = new float3(0f, 5f, 0f);
                    break;
            }
            SimDescription description = ChainScene.Line(6, settings, advanced);
            for (int node = 2; node < 8; node++) description.Nodes[node].Rest.Position = new float3(0f, -kBone, 0f);
            description.Chains[0].Motion.GrabFollow = follow;
            foreach ((float3 place, quaternion rotation, ColliderSettings shape) in colliders)
            {
                description.Chains[0].Colliders.Add(description.Colliders.Count);
                description.Colliders.Add(new ColliderDescription { Node = description.Nodes.Count, Settings = shape });
                description.Nodes.Add(new NodeDescription { Rest = new LocalPose(place, rotation, 1f) });
            }
            using var scene = new ChainScene(description);
            scene.Frame(0f, LocalPose.Identity);
            scene.Scene.Grab(0, 7, hand);
            scene.Frames((int)((follow == 0f ? 1.6f : 0.6f) * rate), 1f / rate, LocalPose.Identity);
            float most = PlayStill(scene, 8, 5 * rate, 1f / rate);

            Assert.IsTrue(scene.Scene.IsGrabbed(0), "It doesn't let go by itself.");
            Assert.Less(most, 1e-5f, "How far anything moves in a frame, in meters");
            Assert.IsTrue(scene.IsFinite);
            for (int bone = 0; bone < 6; bone++)
            {
                // In the space of its parent, the bone points down at rest.
                float angle = math.degrees(math.acos(math.clamp(math.rotate(scene.Scene.GetOutputLocal(bone + 1).Rotation, math.up()).y, -1f, 1f)));
                if (settings.Limit.Kind == LimitKind.Cone) Assert.LessOrEqual(angle, math.degrees(settings.Limit.AngleLimit) + 0.01f, $"Bone {bone}");
                Assert.AreEqual(kBone * (1f + settings.StretchLimit), math.length(scene.Bone(bone)), 1e-5f, $"Bone {bone}");
                Assert.Less(Depth(scene, bone, settings), 1e-4f, $"Bone {bone} in a collider");
            }
            if (situation == "in the middle of a ball") Assert.AreEqual(0.12f, math.distance(scene.Position(7), hand), 1e-3f, "On the surface");

            // Where the hinge holds a bone, a smaller part of the turn to the hand can bring the joint closer than the first one that helps. With
            // the first one, it stays 4 to 6 mm further away.
            if (situation == "hinge") Assert.Less(math.distance(scene.Position(7), hand), 0.363f, "How far the joint is from the hand");
            if (situation == "below the floor") Assert.AreEqual(-0.28f, scene.Position(7).y, 1e-4f, "On the floor");
            if (situation.Contains("far")) Assert.AreEqual(0.6f, math.length(scene.Position(7)), 1e-4f, "Straight");
        }

        // Colliders that aren't in the list of the chain stop a hand in the same way, to the last bit. Without Global Colliders the chain goes through.
        [Test]
        public void GlobalCollidersStopTheBonesToo([Values("in the middle of a ball", "behind a capsule", "below the floor")] string situation, [Values(0f, 1f)] float follow)
        {
            // Both frame rates with both of them, as in BonesKeepStillWhereTheHandIsOutOfReach.
            int rate = (situation == "behind a capsule") == (follow == 0f) ? 30 : 144;
            JointSettings settings = kSwinging;
            settings.StartRadius = settings.EndRadius = 0.02f;
            float3 hand = situation == "below the floor" ? new float3(0.2f, -0.8f, 0f) : situation == "behind a capsule" ? new float3(2f, -2f, 0f) : new float3(0.35f, -0.35f, 0.05f);
            var shape = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.1f, Rotation = quaternion.identity };
            var place = new LocalPose(hand, quaternion.identity, 1f);
            if (situation == "behind a capsule")
            {
                shape = new ColliderSettings { Kind = ColliderKind.Capsule, Radius = 0.06f, Height = 0.6f, Rotation = quaternion.identity };
                place = new LocalPose(new float3(0.2f, -0.25f, 0f), quaternion.RotateX(0.5f * math.PI), 1f);
            }
            if (situation == "below the floor")
            {
                shape = new ColliderSettings { Kind = ColliderKind.Plane, Rotation = quaternion.identity };
                place = new LocalPose(new float3(0f, -0.3f, 0f), quaternion.identity, 1f);
            }

            SimDescription Describe(bool listed)
            {
                SimDescription description = ChainScene.Line(6, settings);
                for (int node = 2; node < 8; node++) description.Nodes[node].Rest.Position = new float3(0f, -kBone, 0f);
                description.Chains[0].Motion.GrabFollow = follow;
                description.Nodes.Add(new NodeDescription { Rest = place });
                if (!listed) return description;
                description.Colliders.Add(new ColliderDescription { Node = 8, Settings = shape });
                description.Chains[0].Colliders.Add(0);
                return description;
            }
            float3[] Play(bool listed, bool isOn, out float most)
            {
                using var scene = new ChainScene(Describe(listed));
                using var globals = new GlobalColliders();
                if (!listed)
                {
                    int index = globals.Add(0);
                    globals.SetSettings(index, shape);
                    globals.SetPose(index, WorldPose.Identity.Child(place));
                    globals.Update();
                    scene.Scene.Block.Globals = globals;
                    scene.Scene.Block.SetChainGlobals(0, isOn);
                }
                scene.Frame(0f, LocalPose.Identity);
                scene.Scene.Grab(0, 7, hand);
                scene.Frames(5 * rate, 1f / rate, LocalPose.Identity);
                most = isOn ? PlayStill(scene, 8, 5 * rate, 1f / rate) : 0f;
                if (listed) for (int bone = 0; bone < 6; bone++) Assert.Less(Depth(scene, bone, settings), 1e-4f, $"Bone {bone} in the collider");
                return Places(scene, 8);
            }
            float3[] expected = Play(true, true, out _);
            float3[] global = Play(false, true, out float still);

            // A turned collider is placed with other rounding errors, also without a hand.
            if (situation == "behind a capsule") Assert.Less(LargestMove(expected, global), 1e-6f);
            else CollectionAssert.AreEqual(expected, global);
            Assert.Less(still, 1e-5f, "How far anything moves in a frame, in meters");
            float3[] through = Play(false, false, out _);
            if (situation == "in the middle of a ball") PoseAssert.Near(hand, through[7], 1e-4f, "Nothing stops it.");
            if (situation == "below the floor") Assert.Less(through[7].y, -0.35f, "Nothing stops it.");
            Assert.Greater(LargestMove(expected, through), 0.01f);
        }

        // How far a bone is inside of any collider, where it is shown.
        private static float Depth(ChainScene scene, int bone, in JointSettings settings)
        {
            float3 way = scene.Bone(bone);
            float length = math.length(way);
            var shape = new CollidingBone { Start = scene.Position(bone + 1), StartRadius = settings.StartRadius, EndRadius = settings.EndRadius };
            float most = 0f;
            foreach (PlacedCollider collider in scene.Data.PlacedColliders.ToArray())
                if (ChainCollision.Touches(collider, shape, way / length, length, out _, out float depth)) most = math.max(most, depth);
            return most;
        }

        // Hands of people are never still. Where two poses are equally good, such a small change can't make the bones jump from one to the other.
        [TestCase("behind a cone")]
        [TestCase("in the middle of a ball")]
        [TestCase("loose")]
        public void AShakingHandDoesNotMakeTheBonesJump(string situation)
        {
            JointSettings settings = kSwinging;
            settings.StartRadius = settings.EndRadius = 0.02f;
            if (situation == "behind a cone") settings.Limit = LimitSettings.FromDegrees(LimitKind.Cone, 50f, 0f, 0f);
            SimDescription description = ChainScene.Line(4, settings);
            description.Chains[0].Motion.GrabFollow = 1f;
            float3 hand = situation == "behind a cone" ? new float3(-0.5f, 0f, 0f) : new float3(0.2f, 0.1f, 0f);
            if (situation == "in the middle of a ball")
            {
                description.Nodes.Add(new NodeDescription { Rest = new LocalPose(hand, quaternion.identity, 1f) });
                description.Colliders.Add(new ColliderDescription { Node = 6, Settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.08f, Rotation = quaternion.identity } });
                description.Chains[0].Colliders.Add(0);
            }
            using var scene = new ChainScene(description);
            scene.Scene.Grab(0, 5, hand);
            scene.Frames(300, kStep, LocalPose.Identity);
            var random = new Random(5);
            float3[] last = Places(scene, 6);
            for (int i = 0; i < 600; i++)
            {
                scene.Scene.MoveGrab(0, 5, hand + random.NextFloat3(-1e-4f, 1e-4f));
                scene.Frame(kStep, LocalPose.Identity);
                float3[] now = Places(scene, 6);
                Assert.Less(LargestMove(last, now), 3e-3f, $"Frame {i}");
                last = now;
            }
        }

        // Bones that are bent into a circle push each other around it, when each one only looks at the bone above. That has to end.
        [Test]
        public void ACircleOfBonesComesToRest([Values(0f, 0.5f, 1f)] float follow, [Values(30, 60)] int rate, [Values(4, 8)] int bones, [Values(0.4f, 0.95f)] float returnStrength)
        {
            using ChainScene scene = NewScene(bones, new JointSettings { ReturnStrength = returnStrength, Bounce = 0.4f, Gravity = 0.2f }, follow);
            scene.Scene.Grab(0, bones + 1, new float3(-0.013f, 0.02f, 0.015f));
            scene.Frames(8 * rate, 1f / rate, LocalPose.Identity);
            Assert.Less(PlayStill(scene, bones + 2, 2 * rate, 1f / rate), 1e-4f);
        }

        // Where the bones could be anywhere else, the limits and colliders are different every time, and the hand is anywhere.
        [Test]
        public void NothingShakesInRandomSituations()
        {
            var random = new Random(77);
            for (int round = 0; round < 24; round++)
            {
                int bones = random.NextInt(1, 8);
                int rate = new[] { 30, 60, 144 }[random.NextInt(3)];
                JointSettings settings = new JointSettings
                {
                    ReturnStrength = random.NextFloat(0.05f, 0.8f), Bounce = random.NextFloat(0f, 0.9f), Stiffness = random.NextFloat(0f, 0.4f), Gravity = random.NextFloat(0f, 0.8f),
                    StretchLimit = random.NextBool() ? random.NextFloat(0f, 0.8f) : 0f, SquashLimit = random.NextBool() ? random.NextFloat(0f, 0.7f) : 0f, StartRadius = 0.01f, EndRadius = 0.02f
                };
                var kind = (LimitKind)random.NextInt(4);
                if (kind != LimitKind.None) settings.Limit = LimitSettings.FromDegrees(kind, random.NextFloat(10f, 100f), random.NextFloat(10f, 80f), random.NextFloat3(-20f, 20f));
                SimDescription description = ChainScene.Line(bones, settings, random.NextBool());
                description.Chains[0].Motion.GrabFollow = random.NextFloat();
                for (int i = random.NextInt(3); i > 0; i--)
                {
                    description.Chains[0].Colliders.Add(description.Colliders.Count);
                    description.Colliders.Add(new ColliderDescription
                    {
                        Node = description.Nodes.Count,
                        Settings = new ColliderSettings { Kind = random.NextBool() ? ColliderKind.Sphere : ColliderKind.Capsule, Radius = 0.06f, Height = 0.3f, Rotation = random.NextQuaternionRotation() }
                    });
                    description.Nodes.Add(new NodeDescription { Rest = new LocalPose(random.NextFloat3Direction() * random.NextFloat(0.25f, 0.5f), quaternion.identity, 1f) });
                }
                using var scene = new ChainScene(description);
                scene.Scene.Grab(0, bones + 1, random.NextFloat3Direction() * random.NextFloat(0f, 0.13f * bones));
                scene.Frames(8 * rate, 1f / rate, LocalPose.Identity);
                Assert.Less(PlayStill(scene, bones + 2, 2 * rate, 1f / rate), 1e-4f, $"Round {round}");
                Assert.IsTrue(scene.IsFinite, $"Round {round}");
            }
        }

        // Where a limit holds a bone in a collider, the bones can't get out of it. They still come to rest soon. Polar keeps them from going around
        // the capsule.
        [Test]
        public void BonesThatALimitHoldsInAColliderComeToRest()
        {
            JointSettings settings = kSwinging;
            settings.StartRadius = settings.EndRadius = 0.02f;
            settings.Limit = LimitSettings.FromDegrees(LimitKind.Polar, 35f, 35f, 0f);
            SimDescription description = ChainScene.Line(6, settings);
            for (int node = 2; node < 8; node++) description.Nodes[node].Rest.Position = new float3(0f, -kBone, 0f);
            description.Chains[0].Motion.GrabFollow = 0f;
            description.Nodes.Add(new NodeDescription { Rest = new LocalPose(new float3(0.1f, -0.3f, 0f), quaternion.RotateX(0.5f * math.PI), 1f) });
            description.Colliders.Add(new ColliderDescription { Node = 8, Settings = new ColliderSettings { Kind = ColliderKind.Capsule, Radius = 0.05f, Height = 0.4f, Rotation = quaternion.identity } });
            description.Chains[0].Colliders.Add(0);
            using var scene = new ChainScene(description);
            scene.Frame(0f, LocalPose.Identity);
            scene.Scene.Grab(0, 7, new float3(0.3f, -0.5f, 0f));
            scene.Frames(48, 1f / 30f, LocalPose.Identity);
            Assert.Less(PlayStill(scene, 8, 150, 1f / 30f), 1e-5f, "From 1.6 seconds on");
        }

        // Bones between the root and a hand that came slowly and keeps still hang like a rope. They come to rest soon, and in the same shape
        // whatever Grab Follow is: it only changes how they get there.
        [Test]
        public void BonesBetweenTheRootAndAStillHandComeToRest()
        {
            float3[] Rest(float follow, float seconds)
            {
                using ChainScene scene = NewScene(6, new JointSettings { ReturnStrength = 0.2f, Bounce = 0.3f, Gravity = 0.8f }, follow);
                scene.Frames(120, kStep, LocalPose.Identity);
                float3 from = scene.Position(7);
                scene.Scene.Grab(0, 7, from);
                for (int i = 1; i <= 60; i++)
                {
                    scene.Scene.MoveGrab(0, 7, math.lerp(from, new float3(0.25f, 0.1f, 0.05f), i / 60f));
                    scene.Frame(kStep, LocalPose.Identity);
                }
                scene.Frames((int)math.round(seconds / kStep), kStep, LocalPose.Identity);
                Assert.Less(PlayStill(scene, 8, 120, kStep), 1e-5f, $"Grab Follow {follow}, from {seconds} seconds on");
                return Places(scene, 8);
            }
            Assert.Less(LargestMove(Rest(0.3f, 0.5f), Rest(1f, 0.25f)), 1e-3f, "The same shape");
        }

        // Bones that a still hand holds come to rest soon and stay there. The pose that they go to can't creep away a little in every step, by
        // rounding errors, until another one is better: the bones would jump there seconds later, at a time that depends on how the runtime rounds.
        // That happened here in the middle of a ball after 2.8 seconds on CoreCLR only, and to the folded bones after 4.3 seconds on Mono and 7.2
        // on CoreCLR.
        [TestCase("in the middle of a ball")]
        [TestCase("folded near the root")]
        public void BonesThatCameToRestDoNotJumpLater(string situation)
        {
            int rate = 60, seconds = 4;
            JointSettings settings = kSwinging;
            settings.StartRadius = settings.EndRadius = 0.02f;
            var hand = new float3(0.35f, -0.35f, 0.05f);
            float follow = 0.5f;
            if (situation == "folded near the root")
            {
                // Found among situations like those of NothingShakesInRandomSituations.
                rate = 30;
                seconds = 8;
                settings = new JointSettings
                {
                    ReturnStrength = 0.7940689f, Bounce = 0.5475366f, Stiffness = 0.2877876f, Gravity = 0.11711531f, StretchLimit = 0.537844f, SquashLimit = 0.28133503f, StartRadius = 0.01f,
                    EndRadius = 0.02f, Limit = LimitSettings.FromDegrees(LimitKind.Cone, 72.13957f, 18.047188f, float3.zero)
                };
                settings.Limit.Tilt = new quaternion(0.0029582484f, -0.055260904f, 0.13931596f, 0.9887004f);
                hand = new float3(0.09564617f, 0.045352343f, -0.054598697f);
                follow = 0.2906139f;
            }
            SimDescription description = ChainScene.Line(6, settings, true);
            description.Chains[0].Motion.GrabFollow = follow;
            if (situation == "in the middle of a ball")
            {
                for (int node = 2; node < 8; node++) description.Nodes[node].Rest.Position = new float3(0f, -kBone, 0f);
                description.Nodes.Add(new NodeDescription { Rest = new LocalPose(hand, quaternion.identity, 1f) });
                description.Colliders.Add(new ColliderDescription { Node = 8, Settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.1f, Rotation = quaternion.identity } });
                description.Chains[0].Colliders.Add(0);
            }
            using var scene = new ChainScene(description);
            if (situation == "in the middle of a ball") scene.Frame(0f, LocalPose.Identity);
            scene.Scene.Grab(0, 7, hand);
            float3[] last = Places(scene, 8);
            int moved = 0;
            for (int i = 1; i <= seconds * rate; i++)
            {
                scene.Frame(1f / rate, LocalPose.Identity);
                float3[] now = Places(scene, 8);
                if (LargestMove(last, now) > 1e-5f) moved = i;
                last = now;
            }
            Assert.Less((float)moved / rate, 0.5f, "Until when anything moved more than 1e-5 m in a frame, in seconds");
        }

        // A frame between two steps only shows where the bones are on their way. The steps are the same to the last bit with or without it.
        [Test]
        public void FramesBetweenStepsChangeNothing()
        {
            JointSettings settings = kSwinging;
            settings.Limit = LimitSettings.FromDegrees(LimitKind.Hinge, 30f, 30f, 0f);
            SimDescription description = ChainScene.Line(6, settings);
            for (int node = 2; node < 8; node++) description.Nodes[node].Rest.Position = new float3(0f, -kBone, 0f);
            description.Chains[0].Motion.GrabFollow = 0.5f;
            using var steps = new ChainScene(description);
            using var shown = new ChainScene(description);
            foreach (ChainScene scene in new[] { steps, shown })
            {
                scene.Frame(0f, LocalPose.Identity);
                scene.Scene.Grab(0, 7, new float3(0.35f, -0.35f, 0.05f));
            }
            for (int i = 0; i < 120; i++)
            {
                steps.Frame(kStep, LocalPose.Identity);
                for (int frame = 0; frame < 3; frame++) shown.Frame(kStep / 3f, LocalPose.Identity);
                CollectionAssert.AreEqual(steps.Shown(), shown.Shown(), $"Step {i}");
            }
        }

        // Both hands need the bones before the branch point, and only one of them needs them longer. Then they get longer, so both are reached.
        [Test]
        public void TwoHandsThatNeedOtherLengthsAreBothReached()
        {
            JointSettings settings = kSwinging;
            settings.StretchLimit = 0.5f;
            SimDescription description = Branches(BranchTurn.Average, settings);
            description.Chains[0].Motion.GrabFollow = 1f;
            using var scene = new ChainScene(description);
            var far = new float3(0.38f, 0.1f, 0f);
            var near = new float3(0.15f, -0.12f, 0.03f);
            scene.Scene.Grab(0, 6, far);
            scene.Scene.Grab(0, 7, near);
            scene.Frames(30, kStep, LocalPose.Identity);
            PoseAssert.Near(far, scene.Position(6), 1e-4f, "The far hand");
            PoseAssert.Near(near, scene.Position(7), 1e-4f, "The near hand");
        }

        // Below a branch point that averages, the bone of the root doesn't end at the joint. So a collider around the hand only keeps bones away,
        // and the joint gets as close to the hand as turning the root brings it.
        [Test]
        public void AJointThatEndsNoBoneGoesIntoAColliderAroundTheHand()
        {
            JointSettings settings = kSwinging;
            settings.StartRadius = settings.EndRadius = 0.02f;
            SimDescription description = Branches(BranchTurn.Average, settings);
            description.Chains[0].Motion.GrabFollow = 1f;
            var hand = new float3(0.05f, 0.12f, 0f);
            description.Nodes.Add(new NodeDescription { Rest = new LocalPose(hand + new float3(0.01f, 0f, 0f), quaternion.identity, 1f) });
            description.Colliders.Add(new ColliderDescription { Node = 8, Settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.04f, Rotation = quaternion.identity } });
            description.Chains[0].Colliders.Add(0);
            using var scene = new ChainScene(description);
            scene.Scene.Grab(0, 2, hand);
            scene.Frames(60, kStep, LocalPose.Identity);
            Assert.AreEqual(math.length(hand) - math.length(new float3(0.1f, 0.05f, 0f)), math.distance(hand, scene.Position(2)), 1e-3f);
        }

        // A hand that is much further away than the bones reach pulls them in the same way, also where a float can't tell the length of a bone from
        // the distance any more. The way is the same from the other hand, where the bones start that only this one moves.
        [Test]
        public void AHandFarAwayPullsLikeOneThatIsCloser()
        {
            float3[] Pull(float distance)
            {
                using ChainScene scene = NewScene(6, kSwinging, 1f);
                var other = new float3(0.2f, 0.1f, 0.05f);
                scene.Scene.Grab(0, 4, other);
                scene.Scene.Grab(0, 7, other + distance * math.normalize(new float3(1f, -2f, 0.5f)));
                scene.Frames(60, kStep, LocalPose.Identity);
                return Places(scene, 8);
            }
            Assert.Less(LargestMove(Pull(100f), Pull(1e6f)), 1e-4f);
        }

        // A hand that is much further away than the bones reach: they point straight to it, also those below another hand. That is also where a
        // float can't tell the length of the chain from the distance any more.
        [Test]
        public void BonesPointStraightToAHandFarAway([Values(10f, 1e8f)] float chainLengths, [Values] bool belowAnotherHand)
        {
            using ChainScene scene = NewScene(6, kSwinging, 0.5f);
            float3 hand = chainLengths * 6f * kBone * math.normalize(new float3(1f, -2f, 0.5f));
            scene.Frame(0f, LocalPose.Identity);
            if (belowAnotherHand) scene.Scene.Grab(0, 4, new float3(0.2f, 0.1f, 0.05f));
            scene.Scene.Grab(0, 7, hand);
            scene.Frames(60, kStep, LocalPose.Identity);
            for (int bone = belowAnotherHand ? 3 : 0; bone < 6; bone++)
            {
                double3 way = math.normalize((double3)hand - scene.Position(bone + 1)), along = math.normalize((double3)scene.Bone(bone));
                Assert.Less(math.degrees(math.atan2(math.length(math.cross(way, along)), math.dot(way, along))), 0.1, $"Bone {bone}, in degrees");
            }
        }

        // One bone with a limit, and a hand that it can't reach: it ends where the limit lets it come closest to the hand. Every direction is tried
        // here to find that place.
        [Test]
        public void ABoneGetsAsCloseAsItsLimitLets()
        {
            var settings = new JointSettings { ReturnStrength = 0.16f, Bounce = 0.5f, Gravity = 0.15f, Limit = LimitSettings.FromDegrees(LimitKind.Polar, 23f, 67f, new float3(-13f, -7f, 12f)) };
            using ChainScene scene = NewScene(1, settings, 1f, true);
            var hand = new float3(-0.13f, 0.054f, -0.085f);
            scene.Frame(0f, LocalPose.Identity);
            scene.Scene.Grab(0, 2, hand);
            scene.Frames(60, kStep, LocalPose.Identity);
            Assert.AreEqual(Closest(scene, settings.Limit, hand), math.distance(hand, scene.Position(2)), 1e-3f);
        }

        // How close the end of the first bone can come to this place within its limit. The first joint has no rotation in the rest pose.
        private static float Closest(ChainScene scene, in LimitSettings limit, float3 place)
        {
            SimErrors errors = SimErrors.None;
            ChainStep step = ChainStep.Real(scene.Data.Joints[0].Node, WorldPose.Identity, WorldPose.Identity, 1f);
            ChainSolver.HangingJoint hanging = ChainSolver.Hang(scene.Data, 0, step, float3.zero, ref errors);
            hanging.Pose.Rotation = hanging.Rest = quaternion.identity;
            hanging.World = hanging.Parent.Child(hanging.Pose);
            float closest = float.PositiveInfinity;
            const int count = 40000;
            for (int i = 0; i < count; i++)
            {
                // Evenly over a sphere.
                float z = 1f - 2f * (i + 0.5f) / count, side = math.sqrt(1f - z * z), turn = 2.39996323f * i;
                quaternion rotation = ChainSolver.Turn(hanging, new float3(side * math.cos(turn), side * math.sin(turn), z), limit, false);
                float3 end = hanging.World.Position + math.mul(hanging.Parent.Child(new LocalPose(hanging.Pose.Position, rotation, hanging.Pose.Scale)).Linear, hanging.End);
                closest = math.min(closest, math.distance(end, place));
            }
            return closest;
        }

        // Bones that can reach around a ball do that, and get longer for it.
        [Test]
        public void BonesGoAroundWhatIsInTheWay([Values(0.5f, 1f)] float follow)
        {
            JointSettings settings = kSwinging;
            settings.StartRadius = settings.EndRadius = 0.02f;
            settings.StretchLimit = 0.5f;
            SimDescription description = ChainScene.Line(6, settings);
            description.Chains[0].Motion.GrabFollow = follow;
            description.Nodes.Add(new NodeDescription { Rest = new LocalPose(new float3(0.25f, -0.25f, 0f), quaternion.identity, 1f) });
            description.Colliders.Add(new ColliderDescription { Node = 8, Settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.12f, Rotation = quaternion.identity } });
            description.Chains[0].Colliders.Add(0);
            using var scene = new ChainScene(description);
            var hand = new float3(0.42f, -0.42f, 0f);
            scene.Scene.Grab(0, 7, hand);
            scene.Frames(600, kStep, LocalPose.Identity);
            PoseAssert.Near(hand, scene.Position(7), 1e-3f, "The held joint");
            for (int bone = 0; bone < 6; bone++) Assert.Less(Depth(scene, bone, settings), 1e-4f, $"Bone {bone}");
            Assert.Greater(Bones(scene, 6).Sum(bone => math.length(bone)), 0.61f);
        }

        // The steps get the same hand at every frame rate, so the chain is in the same state after the same time, as it is without a hand.
        [Test]
        public void TheMotionIsTheSameAtEveryFrameRate([Values(0f, 0.5f, 1f)] float follow, [Values] bool advanced)
        {
            float3[][] expected = States(60);
            foreach (int rate in new[] { 30, 144 })
            {
                float3[][] actual = States(rate);
                for (int second = 0; second < 4; second++)
                    for (int bone = 0; bone < 5; bone++)
                        PoseAssert.Near(expected[second][bone], actual[second][bone], 2e-3f, $"{rate} fps, time {second}, bone {bone}");
            }

            // Four times, half a second apart and in the middle between two steps. The hand goes along a straight line and lets go in the end.
            float3[][] States(int rate)
            {
                using ChainScene scene = NewScene(5, kSwinging, follow, advanced);
                float3 Hand(double at) => new float3(0.1f, -0.3f, 0.1f) + new float3(0.15f, 0.3f, 0.05f) * (float)at;
                scene.Frame(0f, LocalPose.Identity);
                scene.Scene.Grab(0, 6, Hand(0.0));
                var states = new List<float3[]>();
                double time = 0.0;
                for (int i = 0; i < 4; i++)
                {
                    double until = 0.5 * (i + 1) + 0.5 / 60.0;
                    while (time < until - 1e-6)
                    {
                        double next = math.min(until, time + 1.0 / rate);
                        scene.Scene.MoveGrab(0, 6, Hand(next));
                        scene.Frame((float)(next - time), LocalPose.Identity);
                        time = next;
                    }
                    states.Add(Enumerable.Range(0, 5).Select(bone => scene.State(bone).End).ToArray());
                    if (i == 2) scene.Scene.Release(0, 6);
                }
                return states.ToArray();
            }
        }

        // It goes on with the speed of the hand, and then swings back.
        [Test]
        public void ReleasedBonesKeepTheirSpeed([Values(0.5f, 1f)] float follow, [Values] bool advanced)
        {
            using ChainScene scene = NewScene(1, new JointSettings { ReturnStrength = 0.01f, Bounce = 0.95f }, follow, advanced);
            scene.Frame(0f, LocalPose.Identity);
            scene.Scene.Grab(0, 2, new float3(kBone, 0f, 0f));
            const float perStep = 0.05f;
            for (int i = 1; i <= 20; i++)
            {
                math.sincos(perStep * i, out float sin, out float cos);
                scene.Scene.MoveGrab(0, 2, new float3(cos, sin, 0f) * kBone);
                scene.Frame(kStep, LocalPose.Identity);
            }
            float angle = scene.Angle(0);
            Assert.AreEqual(kBone * perStep, math.length(scene.State(0).Velocity), 0.05f * kBone * perStep);
            Assert.IsTrue(scene.Scene.Release(0, 2));
            Assert.IsFalse(scene.Scene.IsGrabbed(0));
            scene.Frame(kStep, LocalPose.Identity);
            Assert.AreEqual(math.degrees(perStep), scene.Angle(0) - angle, 0.3f * math.degrees(perStep), "The next step");
            float furthest = 0f;
            for (int i = 0; i < 2000; i++)
            {
                scene.Frame(kStep, LocalPose.Identity);
                furthest = math.max(furthest, scene.Angle(0));
            }
            Assert.Greater(furthest, angle + 3f);
            Assert.AreEqual(0f, scene.Angle(0), 0.1f);
        }

        // Where the hand was doesn't matter any more, so from then on it's the same as for a chain that never had one and is in the same state.
        [Test]
        public void NothingIsLeftOfAHandThatLetGo()
        {
            using ChainScene scene = NewScene(4, kSwinging, 0.7f);
            using ChainScene other = NewScene(4, kSwinging, 0.7f);
            scene.Scene.Grab(0, 5, new float3(0.1f, 0.2f, 0.1f));
            scene.Scene.Grab(0, 3, new float3(0.1f, 0.1f, 0f));
            scene.Frames(20, 1f / 90f, LocalPose.Identity);
            scene.Scene.Release(0, 5);
            Assert.IsTrue(scene.Scene.IsGrabbed(0));
            scene.Scene.Release(0, 3);
            Assert.IsTrue(scene.Data.Grabs.All(grab => grab.Equals(default(JointGrab))));
            SimData from = scene.Data, to = other.Data;
            to.States.CopyFrom(from.States);
            to.History.CopyFrom(from.History);
            to.Clocks.CopyFrom(from.Clocks);
            to.OutputLocal.CopyFrom(from.OutputLocal);
            to.PreviousWorld.CopyFrom(from.PreviousWorld);
            for (int i = 0; i < 100; i++)
            {
                scene.Frame(1f / 90f, LocalPose.Identity);
                other.Frame(1f / 90f, LocalPose.Identity);
                if (i > 0) CollectionAssert.AreEqual(other.Shown(), scene.Shown(), $"Frame {i}");
            }
        }

        // The root has branches to nodes 2 and 3. 4 and 6 are below 2, and 5 and 7 below 3. Only the way to the hand bends, and everything else hangs
        // along. With BranchTurn.None the root can't turn, and with the others it helps.
        [Test]
        public void OnlyTheBranchWithTheHandBends([Values] BranchTurn branchTurn, [Values(0.5f, 1f)] float follow, [Values(6, 7)] int held)
        {
            SimDescription description = Branches(branchTurn, new JointSettings { ReturnStrength = 1f });
            description.Chains[0].Motion.GrabFollow = follow;
            using var scene = new ChainScene(description);
            float side = held == 6 ? 1f : -1f;
            float3 hand = branchTurn == BranchTurn.None ? new float3(0.15f, 0.12f * side, 0.05f) : new float3(-0.05f, 0.25f * side, 0.05f);
            scene.Scene.Grab(0, held, hand);
            scene.Frames(600, kStep, LocalPose.Identity);
            PoseAssert.Near(hand, scene.Position(held), 1e-4f, "The held joint");
            for (int node = 1; node < 8; node++)
            {
                bool leads = node == held - 2 || node == held - 4 || (node == 1 && branchTurn != BranchTurn.None);
                float turned = math.length(math.mul(math.conjugate(description.Nodes[node].Rest.Rotation), scene.Scene.GetOutputLocal(node).Rotation).value.xyz);
                if (leads) Assert.Greater(turned, 1e-3f, $"Node {node}");
                else Assert.Less(turned, 1e-6f, $"Node {node}");
            }
        }

        private static SimDescription Branches(BranchTurn branchTurn, JointSettings settings)
        {
            SimDescription description = ChainScene.Tree(new[] { -1, 0, 1, 1, 2, 3, 4, 5 },
                node => node == 2 ? new float3(0.1f, 0.05f, 0f) : node == 3 ? new float3(0.1f, -0.05f, 0f) : new float3(0.1f, 0f, 0f), settings);
            description.Chains[0].BranchTurn = branchTurn;
            return description;
        }

        // A joint that none of the bones above it can move: the first one, and the ones right below a branch point that doesn't turn.
        [TestCase(BranchTurn.None, 1, false)]
        [TestCase(BranchTurn.None, 2, false)]
        [TestCase(BranchTurn.None, 4, true)]
        [TestCase(BranchTurn.Average, 1, false)]
        [TestCase(BranchTurn.Average, 2, true)]
        public void SomeJointsCannotBeMoved(BranchTurn branchTurn, int node, bool canBeMoved)
        {
            SimDescription description = Branches(branchTurn, kSwinging);
            using var scene = new ChainScene(description);
            using var other = new ChainScene(description);
            Assert.AreEqual(canBeMoved, scene.Scene.CanBeMoved(0, node));
            scene.Scene.Grab(0, node, new float3(0.05f, 0.2f, 0f));
            scene.Frames(100, kStep, LocalPose.Identity);
            other.Frames(100, kStep, LocalPose.Identity);
            if (canBeMoved) Assert.Greater(math.distance(other.Position(node), scene.Position(node)), 0.05f);
            else CollectionAssert.AreEqual(other.Shown(), scene.Shown(), "As if nobody held it");
        }

        // On one line: the first hand decides about the bones above it, and the second one only about those in between.
        [Test]
        public void TwoHandsHoldTheSameLine([Values(0.5f, 1f)] float follow, [Values] bool secondIsTooFar)
        {
            using ChainScene scene = NewScene(8, kSwinging, follow);
            using ChainScene single = NewScene(8, kSwinging, follow);
            var first = new float3(0.2f, 0.15f, 0.05f);
            float3 second = secondIsTooFar ? new float3(0.2f, 3f, 0.05f) : new float3(0.35f, -0.1f, 0f);
            scene.Scene.Grab(0, 5, first);
            scene.Scene.Grab(0, 9, second);
            scene.Frames(600, kStep, LocalPose.Identity);
            PoseAssert.Near(first, scene.Position(5), 1e-4f, "The first joint");
            PoseAssert.Near(secondIsTooFar ? new float3(0.2f, 0.55f, 0.05f) : second, scene.Position(9), 1e-3f, "The second joint");
            Assert.Less(PlayStill(scene, 10, 60, kStep), 1e-5f);

            Assert.IsTrue(scene.Scene.TryGetGrab(0, 9, out float3 place));
            PoseAssert.Near(second, place, 1e-6f, "Where the second hand is");
            scene.Scene.Release(0, 5);
            Assert.IsFalse(scene.Scene.TryGetGrab(0, 5, out _));
            scene.Frames(600, kStep, LocalPose.Identity);
            PoseAssert.Near(secondIsTooFar ? 0.8f * math.normalize(second) : second, scene.Position(9), 1e-3f, "Without the first hand");
        }

        // On two branches that share bones, those go where both hands can be reached.
        [Test]
        public void TwoHandsHoldTwoBranches([Values(0.5f, 1f)] float follow, [Values] BranchTurn branchTurn)
        {
            SimDescription description = Branches(branchTurn, kSwinging);
            description.Chains[0].Motion.GrabFollow = follow;
            using var scene = new ChainScene(description);
            var first = new float3(0.15f, 0.13f, 0.03f);
            var second = new float3(0.17f, -0.12f, 0.03f);
            scene.Scene.Grab(0, 6, first);
            scene.Scene.Grab(0, 7, second);
            scene.Frames(600, kStep, LocalPose.Identity);
            PoseAssert.Near(first, scene.Position(6), 1e-3f, "The first joint");
            PoseAssert.Near(second, scene.Position(7), 1e-3f, "The second joint");
            Assert.Less(PlayStill(scene, 8, 60, kStep), 1e-5f);
        }

        // There is an object between two joints that isn't part of the chain, the character is mirrored or has uneven scale, and bones can get longer.
        [TestCase(1f, 1f, 1f)]
        [TestCase(-1f, 1f, 1f)]
        [TestCase(2f, 2f, 2f)]
        [TestCase(1f, 1.5f, 0.7f)]
        public void EveryHierarchyWorks(float x, float y, float z)
        {
            JointSettings settings = kSwinging;
            settings.StretchLimit = 0.3f;
            SimDescription description = ChainScene.Line(5, settings);
            var random = new Random(3);
            for (int node = 1; node < 7; node++) description.Nodes[node].Rest.Rotation = quaternion.Euler(random.NextFloat3(-0.6f, 0.6f));
            description.Nodes[4].Rest.Scale = new float3(0.8f, 1.2f, 1f);
            description.Nodes[3].Parent = 7;
            description.Nodes.Add(new NodeDescription { Parent = 2, Rest = new LocalPose(new float3(0f, 0.05f, 0f), quaternion.RotateX(0.5f), 1f) });
            description.Nodes.Add(new NodeDescription { Parent = 2, Rest = new LocalPose(new float3(0f, -0.05f, 0f), quaternion.RotateX(0.5f), 1f) });
            description.Chains[0].Motion.GrabFollow = 1f;
            using var scene = new ChainScene(description);
            float size = math.cmax(math.abs(new float3(x, y, z)));
            for (int i = 0; i < 4; i++)
            {
                // The last one is too far for bones that don't get longer, and the rest could be anywhere.
                float3 hand = size * new[] { new float3(0.2f, 0.2f, 0.1f), new float3(0.1f, -0.25f, 0f), new float3(-0.1f, 0.1f, 0.2f), new float3(0f, 0.6f, 0f) }[i] * (i == 3 ? math.sign(y) : 1f);
                if (i == 0) scene.Scene.Grab(0, 6, hand);
                else scene.Scene.MoveGrab(0, 6, hand);
                scene.Frames(120, 1f / 90f, new LocalPose(float3.zero, quaternion.identity, new float3(x, y, z)));
                if (i < 3 || x == y) PoseAssert.Near(hand, scene.Position(6), 2e-5f * size, $"Hand {i}");
                Assert.IsTrue(scene.IsFinite);
            }
        }

        // Everything comes along with another origin. Only rounding errors are different.
        [Test]
        public void TheOriginCanMoveWhileAHandHoldsOn([Values(0.5f, 1f)] float follow)
        {
            float3[] Play(bool moves)
            {
                using ChainScene scene = NewScene(5, kSwinging, follow);
                scene.Frame(0f, LocalPose.Identity);
                scene.Scene.Grab(0, 6, Circle(0f));
                var places = new List<float3>();
                for (int i = 1; i < 100; i++)
                {
                    if (moves && i % 10 == 5) scene.Scene.Block.MoveOrigin(new float3(0.1f * i, -0.05f * i, 1f));
                    scene.Scene.MoveGrab(0, 6, Circle(i / 90f));
                    scene.Frame(1f / 90f, LocalPose.Identity);
                    places.AddRange(Places(scene, 7));
                    Assert.IsTrue(scene.Scene.TryGetGrab(0, 6, out float3 place));
                    PoseAssert.Near(Circle(i / 90f), place, 2e-6f, "Where the hand is");
                }
                return places.ToArray();
            }
            Assert.Less(LargestMove(Play(false), Play(true)), 1e-3f);
        }

        // The hand comes along with the character, or it stays where it is and the bones get pulled straight. Either way nothing is faster than before.
        [Test]
        public void TeleportsDoNotShakeTheBones([Values] bool handComesAlong, [Values(0.5f, 1f)] float follow, [Values(30, 60, 144)] int rate)
        {
            using ChainScene scene = NewScene(5, kSwinging, follow);
            SimBlock block = scene.Scene.Block;
            block.JumpDistance = 2f;
            block.SetChainIgnoresJumps(0, true);
            var hand = new float3(0.2f, 0.2f, 0.1f);
            scene.Scene.Grab(0, 6, hand);
            scene.Frames(5 * rate, 1f / rate, LocalPose.Identity);
            var there = new LocalPose(new float3(10f, 3f, 0f), quaternion.RotateY(1f), 1f);
            float3[] expected = Places(scene, 7).Select(place => there.Position + math.rotate(there.Rotation, place)).ToArray();
            if (handComesAlong) scene.Scene.MoveGrab(0, 6, there.Position + math.rotate(there.Rotation, hand));
            for (int i = 0; i < 5 * rate; i++)
            {
                scene.Frame(1f / rate, there);
                for (int bone = 0; bone < 5; bone++) Assert.AreEqual(kBone, math.length(scene.Bone(bone)), 1e-4f, $"Frame {i}, bone {bone}");
                // Down is somewhere else for the joints, but it is the same down.
                if (handComesAlong) Assert.Less(LargestMove(expected, Places(scene, 7)), 0.03f, $"Frame {i}");
            }
            if (!handComesAlong) PoseAssert.Near(there.Position + 0.5f * math.normalize(hand - there.Position), scene.Position(6), 1e-3f, "Straight");
        }

        // SimBlock.RestartChain, for YaspChain.ResetMotion. The hand still holds it, but it has no speed and no shape from before.
        [Test]
        public void ARestartedChainStaysInTheHand([Values] bool isOff)
        {
            using ChainScene scene = NewScene(5, kSwinging, 1f);
            using ChainScene fresh = NewScene(5, kSwinging, 1f);
            scene.Scene.Grab(0, 6, new float3(0.1f, 0.3f, 0f));
            for (int i = 0; i < 50; i++)
            {
                scene.Scene.MoveGrab(0, 6, Circle(0.02f * i));
                scene.Frame(kStep, LocalPose.Identity);
            }
            SimBlock block = scene.Scene.Block;
            if (isOff)
            {
                block.SetChainActive(0, false);
                scene.Frames(5, kStep, LocalPose.Identity);
                Assert.IsTrue(scene.Scene.IsGrabbed(0));
                Assert.AreEqual(quaternion.identity, scene.Scene.GetOutputLocal(1).Rotation, "Nothing moves a chain that is off.");
                block.SetChainActive(0, true);
            }
            else block.RestartChain(0);

            // Where it was, so the pose that reached it before could still do.
            float3 hand = Circle(0.98f);
            scene.Scene.MoveGrab(0, 6, hand);
            fresh.Scene.Grab(0, 6, hand);
            for (int i = 0; i < 30; i++)
            {
                scene.Frame(1f / 90f, LocalPose.Identity);
                fresh.Frame(1f / 90f, LocalPose.Identity);
                Assert.Less(LargestMove(Places(fresh, 7), Places(scene, 7)), 1e-5f, $"Frame {i}");
                PoseAssert.Near(hand, scene.Position(6), 1e-5f, $"Frame {i}");
            }
        }

        // Another block takes over, as it does when something is added to the character.
        [TestCase("the same")]
        [TestCase("one more bone")]
        [TestCase("one bone less")]
        [TestCase("another parent")]
        [TestCase("the joint is gone")]
        public void AnotherBlockGoesOnWithTheHand(string change)
        {
            SimDescription Describe(string which)
            {
                SimDescription description = ChainScene.Line(5, kSwinging);
                description.Chains[0].Motion.GrabFollow = 1f;
                if (which == "one more bone")
                {
                    description.Chains[0].Nodes.Add(description.Nodes.Count);
                    description.Nodes.Add(new NodeDescription { Parent = 6, Rest = new LocalPose(new float3(kBone, 0f, 0f), quaternion.identity, 1f) });
                }
                if (which == "one bone less") description.Chains[0].Nodes.Remove(1);
                if (which == "another parent") description.Nodes[6].Parent = 4;
                if (which == "the joint is gone") description.Chains[0].Nodes.Remove(6);
                int count = description.Chains[0].Nodes.Count;
                if (count != description.Chains[0].Motion.Joints.Length) description.Chains[0].Motion.Joints = Enumerable.Repeat(kSwinging, count).ToArray();
                return description;
            }
            using ChainScene scene = NewScene(5, kSwinging, 1f);
            var hand = new float3(0.2f, 0.2f, 0.1f);
            scene.Scene.Grab(0, 6, hand);
            scene.Frames(100, 1f / 90f, LocalPose.Identity);

            SimBlock old = scene.Scene.Block;
            using var block = new SimBlock(Describe(change), new float3(3f, 2f, 1f));
            var sameNode = new int[block.NodeCount];
            for (int i = 0; i < block.NodeCount; i++) sameNode[block.NodeIndex(i)] = i < old.NodeCount ? old.NodeIndex(i) : -1;
            block.ContinueFrom(old, sameNode);
            block.ContinueChain(0, old, 0, sameNode);
            bool isHeld = change != "the joint is gone";
            Assert.AreEqual(isHeld, block.IsGrabbed(0));
            float3[] Now() => Enumerable.Range(0, 7).Select(node => block.GetOutputWorld(block.NodeIndex(node)).Position).ToArray();
            float3[] last = Places(scene, 7);
            for (int i = 0; i < 400; i++)
            {
                block.Run(1f / 90f);
                if (isHeld) PoseAssert.Near(hand, Now()[6], 2e-5f, $"Frame {i}");
                if (change != "another parent" || i > 0) Assert.Less(LargestMove(last, Now()), change == "the same" ? 1e-4f : isHeld ? 0.03f : 0.1f, $"Frame {i}");
                last = Now();
            }
            if (!isHeld) return;
            Assert.IsTrue(block.TryGetGrab(0, block.NodeIndex(6), out float3 place));
            PoseAssert.Near(hand, place, 1e-6f, "Where the hand is");
        }

        // Also while it is held already. It goes to the new hand from where it is now.
        [Test]
        public void AJointCanBeGrabbedAgain([Values(0.5f, 1f)] float follow)
        {
            using ChainScene scene = NewScene(5, kSwinging, follow);
            var random = new Random(8);
            for (int i = 0; i < 300; i++)
            {
                int node = random.NextInt(3, 7);
                if (i % 7 == 3) scene.Scene.Release(0, node);
                else if (i % 3 == 0) scene.Scene.Grab(0, node, random.NextFloat3(-0.6f, 0.6f));
                scene.Frame(random.NextFloat(0f, 0.04f), LocalPose.Identity);
                for (int bone = 0; bone < 5; bone++) Assert.AreEqual(kBone, math.length(scene.Bone(bone)), 1e-5f, $"Frame {i}");
                Assert.IsTrue(scene.IsFinite);
            }
            scene.Scene.ReleaseAll(0);
            scene.Frames(1000, kStep, LocalPose.Identity);
            using ChainScene untouched = NewScene(5, kSwinging, follow);
            untouched.Frames(1000, kStep, LocalPose.Identity);
            Assert.Less(LargestMove(Places(untouched, 7), Places(scene, 7)), 1e-3f, "Back where it was");
        }

        [Test]
        public void ExtremeHandsLeaveNothingBehind([Values] bool advanced, [Values(0f, 1f)] float follow)
        {
            SimDescription description = ChainScene.Line(5, new JointSettings { ReturnStrength = 0.5f, Bounce = 1f, StretchLimit = 1f, SquashLimit = 1f, Gravity = 1f, EndRadius = 0.02f }, advanced);
            description.Chains[0].Motion.GrabFollow = follow;
            // Two joints in the same place, so one of the bones has no length.
            description.Nodes[4].Rest.Position = float3.zero;
            description.Nodes.Add(new NodeDescription());
            description.Colliders.Add(new ColliderDescription { Node = 7, Settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.05f, Rotation = quaternion.identity } });
            description.Chains[0].Colliders.Add(0);
            using var scene = new ChainScene(description);
            var random = new Random(11);
            foreach (float3 hand in new[] { float3.zero, 1e30f, -1e18f, new float3(0f, 1e-20f, 0f), new float3(float.MaxValue, 0f, float.MinValue), new float3(0.5f, 0f, 0f), new float3(0.4f, 0f, 0f) })
            {
                scene.Scene.Grab(0, 6, hand);
                for (int i = 0; i < 30; i++)
                {
                    float3 scale = i % 10 == 5 ? 0f : i % 10 == 7 ? 1e-6f : 1f;
                    scene.Frame(random.NextFloat(0f, 0.05f), new LocalPose(random.NextFloat3(-1f, 1f), random.NextQuaternionRotation(), scale));
                    Assert.IsTrue(scene.IsFinite, $"Hand {hand}, frame {i}");
                }
            }
            scene.Scene.MoveGrab(0, 6, new float3(0.2f, 0.2f, 0f));
            scene.Frames(2000, kStep, LocalPose.Identity);
            PoseAssert.Near(new float3(0.2f, 0.2f, 0f), scene.Position(6), 1e-3f, "Everything is fine again.");
            for (int node = 0; node < 8; node++) Assert.AreEqual(SimErrors.None, scene.Scene.GetErrors(node));
        }

        // With and without jobs and Burst, and two simulations with the same input.
        [Test]
        public void SameHandGivesTheSameBits([Values] RunMode mode, [Values] bool advanced)
        {
            JointSettings settings = kSwinging;
            settings.StretchLimit = 0.3f;
            settings.EndRadius = 0.02f;
            settings.Limit = LimitSettings.FromDegrees(LimitKind.Cone, 60f, 0f, 0f);
            SimDescription description = ChainScene.Line(5, settings, advanced);
            description.Chains[0].Motion.GrabFollow = 0.7f;
            description.Nodes.Add(new NodeDescription { Rest = new LocalPose(new float3(0.25f, -0.1f, 0f), quaternion.identity, 1f) });
            description.Colliders.Add(new ColliderDescription { Node = 7, Settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.08f, Rotation = quaternion.identity } });
            description.Chains[0].Colliders.Add(0);
            using var first = new ChainScene(description, mode);
            using var second = new ChainScene(description, mode);
            using var direct = new ChainScene(description);
            var random = new Random(9);
            for (int i = 0; i < 300; i++)
            {
                float deltaTime = random.NextFloat(0.002f, 0.04f);
                var parent = new LocalPose(random.NextFloat3(-0.05f, 0.05f), quaternion.RotateZ(0.3f * math.sin(0.1f * i)), 1f);
                foreach (ChainScene scene in new[] { first, second, direct })
                {
                    if (i == 10) scene.Scene.Grab(0, 6, Circle(0f));
                    if (i > 10) scene.Scene.MoveGrab(0, 6, Circle(0.02f * i));
                    if (i == 250) scene.Scene.Release(0, 6);
                    scene.Frame(deltaTime, parent);
                }
            }
            CollectionAssert.AreEqual(first.Data.States.ToArray(), second.Data.States.ToArray());
            CollectionAssert.AreEqual(first.Shown(), second.Shown());
            for (int node = 0; node < 7; node++) PoseAssert.Near(direct.Position(node), first.Position(node), 1e-4f, $"Node {node} with other code");
        }

        // Not a single bit of it.
        [Test]
        public void OtherChainsDoNotNoticeAnything()
        {
            SimDescription description = ChainScene.Line(4, kSwinging);
            var other = new ChainDescription { Motion = new ChainMotion { Joints = Enumerable.Repeat(kSwinging, 4).ToArray() } };
            for (int i = 0; i < 4; i++)
            {
                other.Nodes.Add(description.Nodes.Count);
                description.Nodes.Add(new NodeDescription { Parent = i == 0 ? 0 : description.Nodes.Count - 1, Rest = new LocalPose(new float3(0f, kBone, 0f), quaternion.identity, 1f) });
            }
            description.Chains.Add(other);
            using var scene = new ChainScene(description);
            using var untouched = new ChainScene(description);
            scene.Scene.Grab(0, 5, new float3(0.1f, 0.2f, 0f));
            for (int i = 0; i < 100; i++)
            {
                var parent = new LocalPose(new float3(0.01f * i, 0f, 0f), quaternion.RotateZ(0.02f * i), 1f);
                scene.Frame(1f / 72f, parent);
                untouched.Frame(1f / 72f, parent);
                CollectionAssert.AreEqual(untouched.Shown().Skip(6), scene.Shown().Skip(6), $"Frame {i}");
            }
            Assert.IsFalse(scene.Scene.IsGrabbed(1));
            Assert.Greater(LargestMove(Places(untouched, 6), Places(scene, 6)), 0.03f);
        }

        // The nodes of the description are in another order than in the block.
        [Test]
        public void WrongCallsAreRefused()
        {
            var description = new SimDescription();
            foreach (int parent in new[] { 2, 0, 3, -1 }) description.Nodes.Add(new NodeDescription { Parent = parent, Rest = new LocalPose(new float3(0f, kBone, 0f), quaternion.identity, 1f) });
            var chain = new ChainDescription { Motion = new ChainMotion { GrabFollow = 1f, Joints = Enumerable.Repeat(kSwinging, 3).ToArray() } };
            chain.Nodes.AddRange(new[] { 2, 0, 1 });
            description.Chains.Add(chain);
            using var scene = new SimScene(description);
            Assert.IsFalse(scene.IsGrabbed(0));
            Assert.IsFalse(scene.MoveGrab(0, 1, 0f));
            Assert.IsFalse(scene.Release(0, 1));
            Assert.IsFalse(scene.TryGetGrab(0, 1, out _));
            Assert.Throws<ArgumentException>(() => scene.Grab(0, 3, 0f));
            Assert.Throws<ArgumentException>(() => scene.Grab(0, 1, new float3(float.NaN, 0f, 0f)));
            Assert.IsFalse(scene.IsGrabbed(0));

            scene.Grab(0, 1, new float3(0.1f, 0.25f, 0f));
            Assert.Throws<ArgumentException>(() => scene.MoveGrab(0, 1, float.PositiveInfinity));
            Assert.IsTrue(scene.MoveGrab(0, 1, new float3(0.05f, 0.25f, 0f)));
            for (int i = 0; i < 10; i++) scene.Advance(kStep);
            PoseAssert.Near(new float3(0.05f, 0.25f, 0f), scene.GetOutputWorld(1).Position, 1e-5f, "The held joint");
            Assert.IsTrue(scene.Release(0, 1));
            Assert.IsFalse(scene.Release(0, 1));
        }
    }
}
