using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // Joints that are held in their input pose. The chain goes along X from zero, with bones of 0.1 m. Joint 0 is node 1, and bone 0 starts there.
    public class JointPinTests
    {
        private const float kStep = ChainScene.kStep;
        private const float kBone = 0.1f;

        private static readonly JointSettings kHanging = new JointSettings { ReturnStrength = 0.5f, Gravity = 0.2f };

        // Slower to come back, and it swings.
        private static readonly JointSettings kSwinging = new JointSettings { ReturnStrength = 0.25f, Bounce = 0.7f, Gravity = 0.2f };

        // Everything that can turn or stretch a bone.
        private static readonly JointSettings kPulled = new JointSettings
        {
            ReturnStrength = 0.4f, Bounce = 0.6f, Stiffness = 0.2f, Gravity = 0.5f, Wind = 1f, StretchLimit = 0.5f, SquashLimit = 0.5f, StretchResponse = 0.5f, StartRadius = 0.01f, EndRadius = 0.01f
        };

        private static ChainScene NewScene(int bones, JointSettings settings, bool advanced = false, RunMode mode = RunMode.Direct, Action<SimDescription> change = null)
        {
            SimDescription description = ChainScene.Line(bones, settings, advanced);
            description.Chains[0].Motion.BonesAreAnimated = true;
            change?.Invoke(description);
            return new ChainScene(description, mode);
        }

        // The input pose of the joint at the start of this bone.
        private static void Turn(ChainScene scene, int bone, quaternion rotation) =>
            scene.Scene.SetInputLocal(bone + 1, new LocalPose(new float3(bone == 0 ? 0f : kBone, 0f, 0f), rotation, 1f));

        private static void Pin(ChainScene scene, int bones, float amount = 1f)
        {
            for (int bone = 0; bone < bones; bone++) scene.Scene.SetPin(0, bone + 1, amount);
        }

        private static quaternion Around(float3 axis, float degrees) => quaternion.AxisAngle(math.normalize(axis), math.radians(degrees));

        private static float AngleBetween(float3 a, float3 b) => math.degrees(math.acos(math.clamp(math.dot(math.normalize(a), math.normalize(b)), -1f, 1f)));

        private static float AngleBetween(quaternion a, quaternion b)
        {
            float4 difference = math.dot(a, b) < 0f ? a.value + b.value : a.value - b.value;
            return math.degrees(4f * math.asin(math.min(1f, 0.5f * math.length(difference))));
        }

        // Every bit of the rotation. With place, also where it is below its parent.
        private static void AssertInInputPose(ChainScene scene, int node, string what, bool place = true)
        {
            LocalPose input = scene.Data.InputLocal[scene.Scene.Block.NodeIndex(node)], shown = scene.Scene.GetOutputLocal(node);
            if (math.any(math.asuint(input.Rotation.value) != math.asuint(shown.Rotation.value)) || (place && math.any(input.Position != shown.Position)))
                Assert.Fail($"{what}, node {node}: {shown.Position} {shown.Rotation} instead of {input.Position} {input.Rotation}");
        }

        [Test]
        public void NothingMovesAPinnedJoint(
            [Values] bool advanced, [Values(LimitKind.None, LimitKind.Cone, LimitKind.Hinge, LimitKind.Polar)] LimitKind limit, [Values] RunMode mode)
        {
            JointSettings settings = kPulled;
            settings.Limit = LimitSettings.FromDegrees(limit, 25f, 25f, new float3(40f, 0f, 30f));
            foreach (int rate in new[] { 30, 60, 144 })
            {
                using ChainScene scene = NewScene(8, settings, advanced, mode, description =>
                {
                    description.Nodes.Add(new NodeDescription { Rest = LocalPose.Identity });
                    description.Colliders.Add(new ColliderDescription
                    {
                        Node = 10, Settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.15f, Rotation = quaternion.identity }
                    });
                    description.Chains[0].Colliders.Add(0);
                });
                scene.Scene.SetWind(0, new ChainWind { Direction = new float3(0f, 0f, 1f), Strength = 0.6f, Turbulence = 0.5f, GustSpeed = 1f });
                Pin(scene, 5);
                float free = 0f;
                for (int frame = 0; frame < 2 * rate; frame++)
                {
                    float time = (float)frame / rate;
                    for (int bone = 0; bone < 8; bone++) Turn(scene, bone, Around(new float3(0.2f, 0.1f * bone, 1f), 30f * math.sin(3f * time + bone)));
                    scene.Scene.SetInputLocal(10, new LocalPose(new float3(0.25f, 0.1f * math.sin(7f * time), 0f), quaternion.identity, 1f));
                    scene.Frame(1f / rate, new float3(0f, 0.2f * math.sin(5f * time), 0f), quaternion.RotateY(math.sin(2f * time)));
                    for (int node = 1; node <= 5; node++) AssertInInputPose(scene, node, $"{rate} fps, frame {frame}");
                    free = math.max(free, AngleBetween(scene.Data.InputLocal[scene.Scene.Block.NodeIndex(7)].Rotation, scene.Scene.GetOutputLocal(7).Rotation));
                }
                Assert.IsTrue(scene.IsFinite);
                Assert.Greater(free, 5f, "The ones that aren't pinned move.");
            }
        }

        // A chain takes a pose that is nearly the one that it was shown in for its own. A pinned joint is shown in the pose that it was given, so there
        // any difference is a new one.
        [Test]
        public void APinnedJointFollowsTheSlowestAnimation()
        {
            using ChainScene scene = NewScene(3, kHanging);
            Pin(scene, 3);
            for (int frame = 0; frame < 200; frame++)
            {
                for (int bone = 0; bone < 3; bone++) Turn(scene, bone, quaternion.RotateZ(math.radians(0.002f * frame)));
                scene.Frame(kStep, LocalPose.Identity);
                for (int node = 1; node <= 3; node++) AssertInInputPose(scene, node, $"Frame {frame}");
            }
        }

        // Without BonesAreAnimated, the input pose is the rest pose.
        [Test]
        public void APinnedJointStaysInItsRestPose()
        {
            using var scene = new ChainScene(4, kHanging);
            Pin(scene, 2);
            scene.Frames(60, kStep, LocalPose.Identity);
            Assert.AreEqual(0f, scene.Angle(0));
            Assert.AreEqual(0f, scene.Angle(1));
            Assert.Less(scene.Angle(2), -5f);
        }

        // Nearly once around a line that isn't level, and then straight on. The straight part hangs down from where the pinned part ends, and not
        // from somewhere else.
        [Test]
        public void TheFreePartHangsStraightDown()
        {
            float Away(bool isPinned)
            {
                using ChainScene scene = NewScene(12, kHanging);
                using ChainScene given = NewScene(12, kHanging);
                if (isPinned) Pin(scene, 8);
                Pin(given, 12);
                for (int frame = 0; frame < 300; frame++)
                {
                    foreach (ChainScene each in new[] { scene, given })
                    {
                        for (int bone = 0; bone < 8; bone++) Turn(each, bone, Around(new float3(0.3f, 0.2f, 1f), 40f));
                        each.Frame(kStep, LocalPose.Identity);
                    }
                }
                float3 along = math.normalize(given.Position(13) - given.Position(9)), moved = math.normalize(scene.Position(13) - scene.Position(9));
                Assert.Greater(AngleBetween(along, moved), 5f);
                return AngleBetween(moved - math.dot(moved, along) * along, math.down() - math.dot(math.down(), along) * along);
            }
            Assert.Less(Away(true), 0.1f);
            Assert.Greater(Away(false), 2f);
        }

        // Like a chain that only has those bones, below an object that moves like the last pinned bone.
        [Test]
        public void TheJointsBelowFeelHowItMoves([Values] bool advanced)
        {
            JointSettings settings = kSwinging;
            settings.Gravity = 0f;
            using ChainScene scene = NewScene(8, settings, advanced);
            using ChainScene alone = NewScene(4, settings, advanced);
            Pin(scene, 4);
            float furthest = 0f;
            for (int frame = 0; frame < 240; frame++)
            {
                for (int bone = 0; bone < 4; bone++) Turn(scene, bone, quaternion.RotateZ(0.2f * math.sin(5f * frame * kStep + bone)));
                scene.Frame(kStep, LocalPose.Identity);
                WorldPose end = scene.Scene.GetOutputWorld(4);
                alone.Frame(kStep, end.TransformPoint(new float3(kBone, 0f, 0f)), end.Rotation);
                if (frame < 30) continue;
                for (int node = 1; node <= 4; node++)
                {
                    quaternion shown = scene.Scene.GetOutputLocal(node + 4).Rotation;
                    Assert.Less(AngleBetween(alone.Scene.GetOutputLocal(node).Rotation, shown), 0.3f, $"Frame {frame}, node {node}");
                    furthest = math.max(furthest, AngleBetween(quaternion.identity, shown));
                }
            }
            Assert.Greater(furthest, 10f);
        }

        // While nothing moves, like a chain that starts in this pose.
        [Test]
        public void LettingGoStartsFromThePinnedPose([Values] bool advanced)
        {
            using ChainScene scene = NewScene(4, kSwinging, advanced);
            using ChainScene started = NewScene(4, kSwinging, advanced);
            foreach (ChainScene each in new[] { scene, started })
                for (int bone = 0; bone < 4; bone++) Turn(each, bone, Around(new float3(1f, 1f, 1f), 20f));
            Pin(scene, 4);
            scene.Frames(60, kStep, LocalPose.Identity);
            scene.Scene.ClearPins(0);
            started.Scene.Advance(0f);
            scene.Scene.Advance(0f);
            for (int frame = 0; frame < 60; frame++)
            {
                for (int node = 1; node <= 5; node++) PoseAssert.Near(started.Position(node), scene.Position(node), 1e-3f, $"Frame {frame}, node {node}");
                foreach (ChainScene each in new[] { scene, started }) each.Scene.Advance(kStep);
            }
        }

        // The bone goes on in the direction that it was turning in, a little slower, as it is pulled behind now.
        [Test]
        public void LettingGoKeepsTheSpeed([Values] bool advanced)
        {
            JointSettings settings = kSwinging;
            settings.Gravity = 0f;
            using ChainScene scene = NewScene(1, settings, advanced);
            Pin(scene, 1);
            float last = 0f;
            for (int frame = 0; frame < 30; frame++)
            {
                if (frame == 20) scene.Scene.ClearPins(0);
                Turn(scene, 0, quaternion.RotateZ(math.radians(3f * frame)));
                scene.Frame(kStep, LocalPose.Identity);
                float turned = scene.Angle(0) - last;
                last = scene.Angle(0);
                if (frame > 0) Assert.That(turned, Is.InRange(frame < 20 ? 2.99f : 1f, frame < 20 ? 3.01f : 5f), $"Frame {frame}");
            }
        }

        // Steadiness takes the bones along with the character, so that doesn't count as speed.
        [Test]
        public void ASteadyBoneHasNoSpeedFromItsCharacter([Values] bool advanced, [Values(0.999f, 1f)] float pin)
        {
            using ChainScene scene = NewScene(3, new JointSettings { ReturnStrength = 0.1f, Bounce = 0.9f, Steadiness = 1f }, advanced);
            Pin(scene, 3, pin);
            for (int frame = 0; frame < 60; frame++)
            {
                if (frame == 30) scene.Scene.ClearPins(0);
                scene.Frame(kStep, new float3(0f, 0.02f * frame, 0f), quaternion.identity);
                for (int bone = 0; bone < 3; bone++) Assert.AreEqual(0f, scene.Angle(bone), 0.05f, $"Frame {frame}, bone {bone}");
            }
        }

        // A steady pull moves it 1 - pin times as far. The same at every frame rate, and it doesn't flicker between two steps.
        [Test]
        public void APartOfAPinLeavesAPartOfTheSwing([Values(0.25f, 0.5f, 0.75f)] float pin, [Values] bool advanced, [Values] RunMode mode)
        {
            float Bend(float amount, int rate)
            {
                using ChainScene scene = NewScene(1, kHanging, advanced, mode);
                Pin(scene, 1, amount);
                scene.Frames(4 * rate, 1f / rate, LocalPose.Identity);
                float bend = scene.Angle(0);
                for (int frame = 0; frame < 20; frame++)
                {
                    scene.Frame(1f / rate, LocalPose.Identity);
                    Assert.AreEqual(bend, scene.Angle(0), 0.01f, $"{rate} fps, frame {frame}");
                }
                return bend;
            }
            float free = Bend(0f, 60), pinned = Bend(pin, 60);
            Assert.Less(free, -5f);
            Assert.AreEqual(1f - pin, pinned / free, 0.03f);
            foreach (int rate in new[] { 30, 90, 144 }) Assert.AreEqual(pinned, Bend(pin, rate), 0.02f, $"{rate} fps");
        }

        // From one amount to the next nothing jumps, up to the largest number below 1.
        [Test]
        public void NearlyPinnedIsNearlyInTheInputPose(
            [Values(0.99f, 0.9999f, 0.99999994f)] float pin, [Values(0f, 0.05f, 0.5f, 0.9f, 1f)] float returnStrength, [Values] bool advanced, [Values] bool isHeld)
        {
            JointSettings settings = kPulled;
            settings.ReturnStrength = returnStrength;
            using ChainScene scene = NewScene(4, settings, advanced);
            Pin(scene, 4, pin);
            if (isHeld) scene.Scene.Grab(0, 5, new float3(0.1f, 0.2f, 0f));
            for (int frame = 0; frame < 200; frame++)
            {
                scene.Frame(1f / 144f, LocalPose.Identity);
                Assert.IsTrue(scene.IsFinite, $"Frame {frame}");
                if (!isHeld) Assert.AreEqual(0f, scene.Angle(0), 100f * (1f - pin) + 0.1f, $"Frame {frame}");
            }
        }

        [Test]
        public void AHandOnlyMovesTheOtherBones([Values] bool advanced, [Values] bool pinnedWhileHeld)
        {
            using ChainScene scene = NewScene(8, kSwinging, advanced, change: description => description.Chains[0].Motion.GrabFollow = 1f);
            if (!pinnedWhileHeld) Pin(scene, 4);
            scene.Frames(10, kStep, LocalPose.Identity);
            var hand = new float3(0.55f, 0.2f, 0.1f);
            scene.Scene.Grab(0, 9, hand);
            scene.Frames(10, kStep, LocalPose.Identity);
            if (pinnedWhileHeld) Pin(scene, 4);
            for (int frame = 0; frame < 60; frame++)
            {
                scene.Frame(1f / 144f, LocalPose.Identity);
                for (int node = 1; node <= 4; node++) AssertInInputPose(scene, node, $"Frame {frame}");
                PoseAssert.Near(hand, scene.Position(9), 1e-3f, $"Frame {frame}, the hand");
            }

            // Out of reach for the free bones, until the others are let go.
            hand = new float3(0.1f, 0.3f, 0f);
            scene.Scene.MoveGrab(0, 9, hand);
            scene.Frames(60, kStep, LocalPose.Identity);
            for (int node = 1; node <= 4; node++) AssertInInputPose(scene, node, "Too far away");
            Assert.Greater(math.distance(hand, scene.Position(9)), 0.02f);
            scene.Scene.ClearPins(0);
            scene.Frames(60, kStep, LocalPose.Identity);
            PoseAssert.Near(hand, scene.Position(9), 1e-3f, "After letting go of the pins");
        }

        [Test]
        public void WhatIsPinnedCannotBeGrabbed()
        {
            using ChainScene scene = NewScene(8, kSwinging);
            scene.Scene.Advance(0f);
            bool Finds(int node) => scene.Scene.TryFindBone(0, new float3(kBone * (node - 1.5f), 0f, 0f), 0.01f, out FoundBone found) && found.Node == node;
            for (int node = 2; node <= 9; node++) Assert.IsTrue(scene.Scene.CanBeMoved(0, node) && Finds(node), $"Node {node}");
            Pin(scene, 4);
            for (int node = 2; node <= 9; node++)
            {
                Assert.AreEqual(node > 5, scene.Scene.CanBeMoved(0, node), $"Node {node}");
                Assert.AreEqual(node > 5, Finds(node), $"Node {node}");
            }

            // A hand that pulls anyway moves nothing, and still holds on.
            Pin(scene, 8);
            scene.Scene.Grab(0, 9, new float3(0.3f, 0.4f, 0f));
            for (int frame = 0; frame < 30; frame++)
            {
                scene.Frame(1f / 90f, LocalPose.Identity);
                for (int node = 1; node <= 9; node++) AssertInInputPose(scene, node, $"Frame {frame}");
            }
            Assert.IsTrue(scene.Scene.IsGrabbed(0));
            scene.Scene.ClearPins(0);
            scene.Frames(120, kStep, LocalPose.Identity);
            Assert.Less(math.distance(new float3(0.3f, 0.4f, 0f), scene.Position(9)), 0.05f);
        }

        [Test]
        public void PinsStayUntilTheyAreCleared(
            [Values("Nothing", "Restart", "Off and on", "New settings", "Teleport", "Settle", "Pause", "Another block", "Another block while it is off")] string what)
        {
            using ChainScene first = NewScene(4, kHanging);
            using ChainScene second = NewScene(4, kHanging);
            ChainScene scene = first;
            Assert.AreEqual(0f, scene.Scene.GetPin(0, 2));
            scene.Scene.SetPin(0, 2, 1f);
            scene.Scene.SetPin(0, 3, 0.4f);
            scene.Frames(30, kStep, LocalPose.Identity);
            SimBlock block = scene.Scene.Block;
            LocalPose place = LocalPose.Identity;
            int[] sameNode = Enumerable.Range(0, block.NodeCount).ToArray();
            switch (what)
            {
                case "Restart":
                    block.RestartChain(0);
                    break;
                case "Off and on":
                    block.SetChainActive(0, false);
                    scene.Frame(kStep, place);
                    block.SetChainActive(0, true);
                    break;
                case "New settings":
                    block.SetChainMotion(0, new ChainMotion { BonesAreAnimated = true, Joints = Enumerable.Repeat(kSwinging, 5).ToArray() });
                    break;
                case "Teleport":
                    place.Position = new float3(100f, 0f, 0f);
                    block.BringChain(0);
                    break;
                case "Settle":
                    block.Settle(0, 1f);
                    break;
                case "Pause":
                    block.SetChainPaused(0, true);
                    scene.Frame(kStep, place);
                    block.SetChainPaused(0, false);
                    break;
                case "Another block":
                    scene = second;
                    scene.Scene.Block.ContinueFrom(block, sameNode);
                    scene.Scene.Block.ContinueChain(0, block, 0, sameNode);
                    break;
                case "Another block while it is off":
                    scene = second;
                    scene.Scene.Block.ContinueFrom(block, sameNode);
                    scene.Scene.Block.ContinueStoppedChain(0, block, 0, sameNode);
                    break;
            }
            Assert.AreEqual(new[] { 0f, 1f, 0.4f, 0f }, Enumerable.Range(1, 4).Select(node => scene.Scene.GetPin(0, node)).ToArray());
            for (int frame = 0; frame < 30; frame++)
            {
                scene.Frame(kStep, place);
                AssertInInputPose(scene, 2, $"Frame {frame}");
            }
            Assert.Less(scene.Angle(0), -3f);
            scene.Scene.ClearPins(0);
            Assert.AreEqual(0f, scene.Scene.GetPin(0, 2));
            scene.Frames(30, kStep, place);
            Assert.Less(scene.Angle(1) - scene.Angle(0), -3f);
        }

        // It was the same as setting nothing then.
        [Test]
        public void AStateFromBeforeThePinsClearsThem()
        {
            using ChainScene scene = NewScene(4, kHanging);
            scene.Scene.ClearPins(0);
            scene.Scene.SetPin(0, 2, 0f);
            Assert.AreEqual(0, scene.Data.Pins.Length, "Nothing is kept until something is pinned.");
            scene.Frames(30, kStep, LocalPose.Identity);
            var state = new SimState();
            scene.Scene.Save(state);
            int size = state.SizeInBytes;
            scene.Scene.SetPin(0, 2, 1f);
            scene.Frames(30, kStep, LocalPose.Identity);
            scene.Scene.Restore(state);
            Assert.AreEqual(0f, scene.Scene.GetPin(0, 2));
            scene.Scene.Save(state);
            Assert.AreEqual(size + 5 * sizeof(float), state.SizeInBytes);
        }

        // With a branch, uneven scale, and a bone above that stretches. Only what is pinned keeps its rotation, and it still hangs from the others.
        [Test]
        public void TheShapeOfTheChainDoesNotMatter([Values] BranchTurn branchTurn, [Values] bool advanced)
        {
            SimDescription description = ChainScene.Tree(new[] { -1, 0, 1, 2, 3, 3, 4, 5 }, node => new float3(kBone, node == 5 ? 0.05f : 0f, 0f), kPulled, advanced);
            description.Chains[0].BranchTurn = branchTurn;
            description.Chains[0].Motion.BonesAreAnimated = true;
            using var scene = new ChainScene(description);
            scene.Scene.SetPin(0, 3, 1f);
            scene.Scene.SetPin(0, 4, 1f);
            bool isStretched = false;
            for (int frame = 0; frame < 120; frame++)
            {
                scene.Scene.SetInputLocal(3, new LocalPose(new float3(kBone, 0f, 0f), quaternion.RotateZ(0.5f * math.sin(0.2f * frame)), new float3(1f, 2f, 0.7f)));
                scene.Frame(1f / 90f, new LocalPose(new float3(0.3f * math.sin(0.15f * frame), 0f, 0f), quaternion.RotateZ(0.3f), new float3(1f, 1.5f, 0.5f)));
                foreach (int node in new[] { 3, 4 }) AssertInInputPose(scene, node, $"Frame {frame}", false);
                isStretched |= math.abs(scene.Scene.GetOutputLocal(3).Position.x - kBone) > 0.01f;
                Assert.AreEqual(kBone, scene.Scene.GetOutputLocal(4).Position.x, "A pinned bone keeps its length.");
            }
            Assert.IsTrue(isStretched);
            Assert.IsTrue(scene.IsFinite);
        }

        [Test]
        public void WrongNumbersAreRefused([Values(-0.1f, 1.1f, float.NaN, float.PositiveInfinity)] float amount)
        {
            using ChainScene scene = NewScene(2, kHanging);
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Scene.SetPin(0, 1, amount));
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Scene.Block.SetJointPin(0, 0, amount));
            Assert.Throws<ArgumentException>(() => scene.Scene.SetPin(0, 0, 1f), "The parent isn't part of the chain.");
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Scene.Block.SetJointPin(0, 3, 1f), "It has three joints.");
        }
    }
}
