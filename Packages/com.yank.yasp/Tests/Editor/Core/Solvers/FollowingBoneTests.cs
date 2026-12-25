using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // A constraint gives one joint of a chain another pose before the chain runs, for a tail that is tied to the hips: the tail has
    // to follow them and swing. What the constraint itself calculates doesn't matter here.
    public class FollowingBoneTests
    {
        private const float kStep = ChainScene.kStep;
        private static readonly JointSettings kSimple = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.5f };
        private static readonly quaternion kTurned = quaternion.RotateZ(math.radians(30f));

        // time.md, the examples for several steps in one frame. The root turns instead of its parent, which has to look the same: no
        // frame later, and a part of the way in every step.
        [TestCase(60, 2.93056f)]
        [TestCase(30, 5.05107f)]
        [TestCase(20, 7.22065f)]
        [TestCase(10, 13.03302f)]
        public void TurningTheRootIsTheSameAsTurningItsParent(int rate, float expected)
        {
            foreach (bool animated in new[] { false, true })
            {
                using var tail = new Tail(3, animated);
                for (int i = 0; i < 10; i++) tail.Frame(1f / rate);
                tail.Frame(1f / rate, 1, new LocalPose(float3.zero, kTurned, 1f));
                Assert.AreEqual(expected, tail.Scene.Angle(0), 3e-5f);
            }
        }

        // An animation as slow as that would only count every few frames.
        [Test]
        public void ItAlsoFollowsVerySlowly([Values] bool animated)
        {
            using var tail = new Tail(2, animated);
            for (int i = 0; i < 5; i++) tail.Frame(kStep);
            for (int i = 1; i < 5; i++)
            {
                tail.Frame(kStep, 1, new LocalPose(float3.zero, quaternion.RotateZ(math.radians(0.01f * i)), 1f));
                Assert.AreEqual(0.01f * i, tail.Scene.Angle(0), 1e-4f);
            }
        }

        [Test]
        public void TheTailFollowsAndSwings([Values] bool moves, [Values] bool turns, [Values] bool animated)
        {
            using var tail = new Tail(3, animated);
            for (int i = 0; i < 10; i++) tail.Frame(kStep);
            var hips = new LocalPose(moves ? new float3(0.1f, 0.2f, 0f) : float3.zero, turns ? kTurned : quaternion.identity, 1f);
            float angle = turns ? 30f : 0f, furthest = 0f;
            for (int i = 0; i < 400; i++)
            {
                tail.Frame(kStep, 1, hips);
                PoseAssert.Near(hips.Position, tail.Scene.Position(1), 1e-6f, "The root is always where the hips are.");
                furthest = math.max(furthest, math.abs(tail.Scene.Angle(2) - angle));
            }
            Assert.AreEqual(moves || turns, furthest > 5f, "It takes some time.");
            for (int bone = 0; bone < 3; bone++) Assert.AreEqual(angle, tail.Scene.Angle(bone), 1e-3f);
        }

        // Only this joint gets another pose to swing around.
        [Test]
        public void JointsInTheMiddleFollowToo()
        {
            using var tail = new Tail(4);
            var bent = new LocalPose(new float3(0.1f, 0f, 0f), kTurned, 1f);
            for (int i = 0; i < 400; i++) tail.Frame(kStep, 3, i < 10 ? (LocalPose?)null : bent);
            float[] expected = { 0f, 0f, 30f, 30f };
            for (int bone = 0; bone < 4; bone++) Assert.AreEqual(expected[bone], tail.Scene.Angle(bone), 1e-3f);
        }

        [Test]
        public void SwitchingItOffLeadsBackToTheRestPose([Values] bool animated, [Values(1, 3)] int joint, [Values(1f, 0.5f)] float weight)
        {
            using var tail = new Tail(4, animated);
            LocalPose rest = tail.Scene.Scene.GetOutputLocal(joint);
            var there = new LocalPose(rest.Position, math.slerp(quaternion.identity, kTurned, weight), 1f);
            for (int i = 0; i < 400; i++) tail.Frame(kStep, joint, there);
            Assert.AreEqual(30f * weight, tail.Scene.Angle(3), 1e-3f);
            // It swings back from there, and nothing from before shows up again.
            float last = tail.Scene.Angle(joint - 1);
            for (int i = 0; i < 400; i++)
            {
                tail.Frame(kStep);
                float now = tail.Scene.Angle(joint - 1);
                Assert.Less(math.abs(now - last), 5f, $"Frame {i}");
                last = now;
            }
            for (int bone = 0; bone < 4; bone++) Assert.AreEqual(0f, tail.Scene.Angle(bone), 1e-3f);
            PoseAssert.Near(rest.Position, tail.Scene.Scene.GetOutputLocal(joint).Position, 1e-6f, "Place");
        }

        // Nothing animates the bones, so they still have what the chain gave them. A chain that starts again swings around that.
        [Test]
        public void StartingAgainKeepsTheBend()
        {
            using var tail = new Tail(3, true);
            for (int i = 0; i < 10; i++) tail.Frame(kStep);
            for (int i = 0; i < 3; i++) tail.Frame(kStep, 1, new LocalPose(new float3(0f, 0.1f, 0f), quaternion.identity, 1f));
            float[] bent = { tail.Scene.Angle(0), tail.Scene.Angle(1), tail.Scene.Angle(2) };
            Assert.Greater(math.abs(bent[0]), 5f);
            tail.LeaveBonesAlone();
            tail.Scene.Scene.Block.RestartChain(0);
            for (int i = 0; i < 100; i++)
            {
                tail.Frame(kStep);
                for (int bone = 0; bone < 3; bone++) Assert.AreEqual(bent[bone], tail.Scene.Angle(bone), 1e-3f, $"Frame {i}, bone {bone}");
            }
        }

        // The same when only the constraint is switched off: then the bone has the pose of the constraint, but that isn't its own.
        [Test]
        public void ThePoseOfTheConstraintIsNotKept()
        {
            using var tail = new Tail(2, true);
            for (int i = 0; i < 400; i++) tail.Frame(kStep, 1, new LocalPose(float3.zero, kTurned, 1f));
            Assert.AreEqual(30f, tail.Scene.Angle(0), 1e-3f);
            for (int i = 0; i < 400; i++)
            {
                tail.LeaveBonesAlone();
                tail.Frame(kStep);
            }
            Assert.AreEqual(0f, tail.Scene.Angle(0), 1e-3f);
        }

        // The constraint takes the tail to another place at the same time. No step of the frame starts from the old one.
        [Test]
        public void ComingAlongIsNotSwinging([Values(60, 30, 20)] int rate)
        {
            using var tail = new Tail(3);
            for (int i = 0; i < 10; i++) tail.Frame(1f / rate);
            tail.Scene.Scene.Block.BringChain(0);
            for (int i = 0; i < 30; i++)
            {
                tail.Frame(1f / rate, 1, new LocalPose(new float3(0f, 2f, 0f), kTurned, 1f));
                for (int bone = 0; bone < 3; bone++) Assert.AreEqual(30f, tail.Scene.Angle(bone), 1e-3f, $"Frame {i}, bone {bone}");
            }
        }

        // A weight that goes to zero ends exactly where the chain is without the constraint.
        [Test]
        public void FadingOutHasNoJumpAtTheEnd()
        {
            using var faded = new Tail(2);
            using var other = new Tail(2);
            for (int i = 0; i < 200; i++)
            {
                float weight = math.saturate(1f - i / 100f);
                var pose = new LocalPose(new float3(0f, 0.1f, 0f) * weight, quaternion.RotateZ(0.5f * weight), 1f);
                faded.Frame(1f / 90f, 1, pose);
                other.Frame(1f / 90f, 1, weight > 0f ? pose : (LocalPose?)null);
            }
            for (int node = 1; node < 4; node++) Assert.AreEqual(faded.Scene.Position(node), other.Scene.Position(node));
        }

        // Node 0 is what the tail hangs from in the hierarchy. It never moves.
        private sealed class Tail : IDisposable
        {
            public readonly ChainScene Scene;
            private bool _firstFrame = true;

            public Tail(int bones, bool animated = false)
            {
                SimDescription description = ChainScene.Line(bones, kSimple);
                description.Chains[0].Motion.BonesAreAnimated = animated;
                Scene = new ChainScene(description);
            }

            // The input is what the chain left there.
            public void LeaveBonesAlone()
            {
                for (int node = 1; node < Scene.Scene.Block.NodeCount; node++) Scene.Scene.SetInputLocal(node, Scene.Scene.GetOutputLocal(node));
            }

            public void Frame(float deltaTime, int node = 0, LocalPose? constrained = null)
            {
                SimData data = Scene.Data;
                new BeginFrameJob { Data = data, FirstFrame = _firstFrame }.Execute();
                _firstFrame = false;
                if (constrained != null)
                {
                    data.OutputLocal[node] = constrained.Value;
                    Hierarchy.UpdateBranch(ref data, node);
                }
                ChainStepper.Run(ref data, 0, deltaTime);
                new EndFrameJob { Data = data }.Execute();
            }

            public void Dispose() => Scene.Dispose();
        }
    }
}
