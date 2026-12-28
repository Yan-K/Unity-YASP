using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // SimBlock.ResumeChain: a new start from a pose that the bones are shown in, and not from their input pose.
    public class ChainResumeTests
    {
        private const float kStep = ChainScene.kStep;
        private const int kBones = 4;

        private static readonly JointSettings kSettings = new JointSettings { ReturnStrength = 0.1f, Bounce = 0.6f, Gravity = 0.5f, GravityFalloff = 1f };

        private static readonly LocalPose kAbove = new LocalPose(new float3(1f, 2f, 0f), quaternion.RotateZ(0.8f), 1f);

        private static LocalPose Unknown => new LocalPose(float.NaN, new quaternion(float.NaN, float.NaN, float.NaN, float.NaN), float.NaN);

        // Without any time, the first frame shows the pose itself.
        [Test]
        public void ItStartsFromThatPoseWithoutSpeed([Values] RunMode mode)
        {
            using ChainScene scene = NewScene(mode);
            LocalPose[] shape = Stop(scene, out _);
            Resume(scene, shape);
            scene.Frame(0f, kAbove);
            for (int i = 1; i <= kBones + 1; i++) AssertNear(shape[i], scene.Scene.GetOutputLocal(i), $"Node {i}");
            for (int i = 0; i < kBones; i++) Assert.AreEqual(float3.zero, scene.State(i).Velocity, $"Bone {i}");
            Assert.AreEqual(0f, scene.Data.Clocks[0].Remainder);

            scene.Frame(kStep, kAbove);
            for (int i = 1; i <= kBones; i++) Assert.Less(Between(shape[i], scene.Scene.GetOutputLocal(i)), 0.2f, $"Node {i}, one step later");
            Assert.IsTrue(scene.IsFinite);
        }

        // Without Restart taking down from the pose that it goes on from.
        [Test]
        public void InTheEndItIsAsIfItHadNeverStopped([Values] bool restarts)
        {
            using ChainScene scene = NewScene(), twin = NewScene();
            LocalPose[] shape = Stop(scene, out _);
            Stop(twin, out _);
            twin.Scene.Block.SetChainActive(0, true);
            Resume(scene, shape);
            if (restarts) scene.Scene.Block.RestartChain(0);
            scene.Frame(0f, kAbove);
            if (restarts) AssertNear(LocalPose.Identity, scene.Scene.GetOutputLocal(1), "RestartChain counts:");

            // The twin starts from its rest pose while it is upright.
            using ChainScene upright = NewScene();
            upright.Frames(1, 0f, LocalPose.Identity);
            upright.Frames(1200, kStep, kAbove);
            scene.Frames(1200, kStep, kAbove);
            float furthest = 0f;
            for (int i = 1; i <= kBones; i++) furthest = math.max(furthest, Between(upright.Scene.GetOutputLocal(i), scene.Scene.GetOutputLocal(i)));
            if (restarts) Assert.Greater(furthest, 0.1f, "Down is taken again from how it leans now.");
            else Assert.Less(furthest, 1e-3f);
        }

        [Test]
        public void WhatIsNotKnownStartsFromTheInput([Values("Position", "Rotation", "Everything")] string what)
        {
            // It can be longer, so the first frame keeps the length too.
            JointSettings settings = kSettings;
            settings.StretchLimit = 1f;
            using var scene = new ChainScene(kBones, settings);
            LocalPose[] shape = Stop(scene, out float3[] down);
            shape[3].Position += new float3(0.05f, 0f, 0f);
            LocalPose expected = shape[3];
            LocalPose input = scene.Data.RestLocal[3];
            if (what != "Rotation")
            {
                expected.Position = input.Position;
                shape[3].Position = float.NaN;
            }
            if (what != "Position")
            {
                expected.Rotation = input.Rotation;
                shape[3].Rotation = Unknown.Rotation;
            }
            Resume(scene, shape);
            scene.Frame(0f, kAbove);

            AssertNear(expected, scene.Scene.GetOutputLocal(3), "The one that isn't known:");
            AssertNear(shape[2], scene.Scene.GetOutputLocal(2), "The one above:");
            AssertNear(shape[4], scene.Scene.GetOutputLocal(4), "The one below:");

            // It rests in another pose from now on, and so does everything below it.
            float3 now = math.rotate(math.conjugate(kAbove.Rotation), math.down());
            for (int i = 0; i < kBones; i++)
                Assert.Less(math.distance(what != "Position" && i >= 2 ? now : down[i], scene.State(i).StartDown), 1e-4f, $"Down for bone {i}");
        }

        // Nobody knows yet how a joint is shown then, so a hand that lets go before the next frame can't leave it like that.
        [Test]
        public void WhatIsNotKnownIsNotPosed([Values] bool wasPosed)
        {
            using ChainScene scene = NewScene();
            quaternion pose = quaternion.RotateZ(0.3f);
            if (wasPosed) scene.Scene.SetPose(0, 3, pose);
            LocalPose[] shape = Stop(scene, out _);
            shape[3] = Unknown;
            Resume(scene, shape);
            scene.Scene.Grab(0, kBones + 1, new float3(1f, 2.2f, 0f));
            Assert.IsTrue(scene.Scene.ReleaseAndPose(0, kBones + 1));
            Assert.AreEqual(wasPosed, scene.Scene.TryGetPose(0, 3, out quaternion kept));
            Assert.IsTrue(math.all(math.isfinite(kept.value)), "NaN");
            Assert.Less(math.distance((wasPosed ? pose : quaternion.identity).value, kept.value), 1e-4f, "What it was posed like before");
            Assert.IsTrue(scene.Scene.TryGetPose(0, 2, out _), "The one above");
            scene.Frame(0f, kAbove);
            AssertNear(new LocalPose(scene.Data.RestLocal[3].Position, wasPosed ? pose : quaternion.identity, 1f), scene.Scene.GetOutputLocal(3), "Starts from the input:");
            scene.Frames(60, kStep, kAbove);
            Assert.IsTrue(scene.IsFinite);
        }

        [Test]
        public void APausedChainShowsThatPose()
        {
            using ChainScene scene = NewScene();
            LocalPose[] shape = Stop(scene, out _);
            Resume(scene, shape);
            scene.Scene.SetChainPaused(0, true);
            for (int frame = 0; frame < 3; frame++)
            {
                scene.Frame(kStep, kAbove);
                for (int i = 1; i <= kBones; i++) AssertNear(shape[i], scene.Scene.GetOutputLocal(i), $"Frame {frame}, node {i}");
            }
            scene.Scene.SetChainPaused(0, false);
            scene.Frame(0f, kAbove);
            for (int i = 1; i <= kBones; i++) AssertNear(shape[i], scene.Scene.GetOutputLocal(i), $"Goes on, node {i}");
            scene.Frames(1200, kStep, kAbove);
            Assert.Greater(Between(shape[1], scene.Scene.GetOutputLocal(1)), 0.05f, "In the end");
        }

        // Without SetResumePose it is the pose that the chain was shown in last. A new one has none.
        [Test]
        public void NobodyHasToSayWhichPose([Values] bool isNew)
        {
            using ChainScene scene = NewScene(), other = NewScene();
            LocalPose[] shape = other.Shown();
            if (!isNew) shape = Stop(scene, out _);
            else other.Frame(0f, kAbove);
            if (isNew) shape = other.Shown();
            else scene.Scene.Block.SetChainActive(0, true);
            scene.Scene.ResumeChain(0);
            scene.Frame(0f, kAbove);
            for (int i = 1; i <= kBones; i++) AssertNear(shape[i], scene.Scene.GetOutputLocal(i), $"Node {i}");
        }

        // Joints are sorted in the block, and the description can have them in any order.
        [Test]
        public void JointsAreCountedAsInTheDescription()
        {
            SimDescription description = ChainScene.Line(kBones, kSettings);
            description.Chains[0].Nodes.Reverse();
            using var scene = new ChainScene(description);
            scene.Frame(0f, LocalPose.Identity);
            for (int i = 0; i < description.Chains[0].Nodes.Count; i++)
                scene.Scene.SetResumePose(0, i, new LocalPose(float.NaN, quaternion.RotateZ(0.1f * description.Chains[0].Nodes[i]), 1f));
            scene.Scene.ResumeChain(0);
            scene.Frame(0f, LocalPose.Identity);
            for (int i = 1; i <= kBones; i++) Assert.Less(Between(new LocalPose(0f, quaternion.RotateZ(0.1f * i), 1f), scene.Scene.GetOutputLocal(i)), 1e-3f, $"Node {i}");
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Scene.SetResumePose(0, description.Chains[0].Nodes.Count, LocalPose.Identity));
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Scene.SetResumePose(0, -1, LocalPose.Identity));
        }

        // The lower chain hangs from the last bone of the upper one. Whatever it does, that one is still where it was shown.
        [Test]
        public void AChainOnAnotherOneIsNotPulled([Values] bool lowerRestarts)
        {
            SimDescription description = ChainScene.Line(2 * kBones, new JointSettings { ReturnStrength = 0.1f });
            var lower = new ChainDescription { Motion = new ChainMotion { Joints = description.Chains[0].Motion.Joints.Take(kBones).ToArray() } };
            for (int i = 0; i < kBones; i++) lower.Nodes.Add(kBones + 2 + i);
            foreach (int node in lower.Nodes) description.Chains[0].Nodes.Remove(node);
            description.Chains[0].Motion.Joints = description.Chains[0].Motion.Joints.Take(description.Chains[0].Nodes.Count).ToArray();
            description.Chains.Add(lower);
            using var scene = new ChainScene(description);
            scene.Frame(0f, kAbove);
            for (int chain = 0; chain < 2; chain++)
            {
                if (chain == 1 && lowerRestarts) scene.Scene.Block.RestartChain(1);
                else
                {
                    // The last joint has no bone that could turn it.
                    int last = description.Chains[chain].Nodes.Count - 1;
                    for (int i = 0; i <= last; i++) scene.Scene.SetResumePose(chain, i, new LocalPose(float.NaN, quaternion.RotateZ(i < last ? 0.3f : 0f), 1f));
                    scene.Scene.ResumeChain(chain);
                }
            }
            scene.Frame(kStep, kAbove);
            for (int i = 0; i < kBones - 1; i++)
            {
                float turned = Between(new LocalPose(0f, quaternion.RotateZ(lowerRestarts ? 0f : 0.3f), 1f), scene.Scene.GetOutputLocal(kBones + 2 + i));
                Assert.Less(turned, 0.05f, $"Bone {i} of the lower one");
            }
        }

        // Upright first, so that it leans over afterwards. Then it is switched off in the middle of a swing.
        private static LocalPose[] Stop(ChainScene scene, out float3[] down)
        {
            scene.Frame(0f, LocalPose.Identity);
            scene.Frames(8, kStep, kAbove);
            LocalPose[] shape = scene.Shown();
            Assert.Greater(Between(LocalPose.Identity, shape[1]), 0.1f, "It is bent.");
            down = Enumerable.Range(0, kBones).Select(i => scene.State(i).StartDown).ToArray();
            scene.Scene.Block.SetChainActive(0, false);
            scene.Frames(3, kStep, kAbove);
            return shape;
        }

        private static void Resume(ChainScene scene, LocalPose[] shape)
        {
            scene.Scene.Block.SetChainActive(0, true);
            for (int i = 0; i <= kBones; i++) scene.Scene.SetResumePose(0, i, shape[i + 1]);
            scene.Scene.ResumeChain(0);
        }

        private static ChainScene NewScene(RunMode mode = RunMode.Direct) => new ChainScene(kBones, kSettings, false, mode);

        // In radians.
        private static float Between(in LocalPose a, in LocalPose b) => 2f * math.acos(math.min(1f, math.abs(math.dot(a.Rotation.value, b.Rotation.value))));

        private static void AssertNear(in LocalPose expected, in LocalPose actual, string what)
        {
            Assert.Less(Between(expected, actual), 1e-3f, what + " rotation");
            Assert.Less(math.distance(expected.Position, actual.Position), 1e-5f, what + " position");
        }
    }
}
