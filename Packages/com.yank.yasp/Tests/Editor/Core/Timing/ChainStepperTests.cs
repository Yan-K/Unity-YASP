using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    public class ChainStepperTests
    {
        private const float kStep = 1f / 60f;
        private const float kTolerance = 2e-5f;

        // The last one is irregular.
        private static readonly int[] kRates = { 30, 60, 90, 144, 0 };

        [Test]
        public void StepsGetTheSameInputAtEveryFrameRate([Values(30, 60, 90, 144, 0)] int rate, [Values] RunMode mode)
        {
            using var rig = new ChainRig(StepRule.Default, mode);
            var frames = new List<double> { 0.0 };
            var counts = new List<int> { 0 };
            Play(rig, rate, 2.02, time =>
            {
                frames.Add(time);
                counts.Add(rig.Solver.StepCount[0]);
            });
            Assert.That(rig.Solver.StepCount[0], Is.InRange(120, 121));
            for (int i = 0; i < 120; i++)
            {
                double time = (i + 1) * (double)kStep;
                StepRecord record = rig.Solver.Records[i];
                AssertWorld(rig, ChainRig.kParent, time - kStep, record.PreviousRootParent, i);
                AssertWorld(rig, ChainRig.kParent, time, record.RootParent, i);

                int frame = counts.FindIndex(count => count > i);
                AssertJoint(rig, ChainRig.kRoot, time, frames[frame], record.Root, i);
                AssertJoint(rig, ChainRig.kBetween, time, frames[frame], record.Between, i);
                AssertJoint(rig, ChainRig.kTip, time, frames[frame], record.Tip, i);

                // Colliders take the same part of the way, but of the way since the last frame.
                AssertWorld(rig, ChainRig.kOutside, math.lerp(frames[frame - 1], frames[frame], record.Moment), record.Outside, i);
            }
        }

        [Test]
        public void MovementIsTheSameAtEveryFrameRate()
        {
            var points = new List<float3[]>();
            foreach (int rate in kRates)
            {
                using var rig = new ChainRig(StepRule.Default) { JointsAreStill = true };
                Play(rig, rate, 2.02);
                points.Add(Enumerable.Range(0, 120).Select(i => rig.Solver.Records[i].TipPoint).ToArray());
            }
            for (int i = 0; i < 120; i++)
                for (int rate = 1; rate < points.Count; rate++)
                    PoseAssert.Near(points[0][i], points[rate][i], kTolerance, $"Step {i} at rate {kRates[rate]}");
        }

        [Test]
        public void ShownPoseIsNotBehind([Values(30, 60, 90, 144, 0)] int rate)
        {
            using var rig = new ChainRig(StepRule.Default);
            Play(rig, rate, 1.0, time => AssertShown(rig, time, time / kStep));
        }

        [Test]
        public void EveryFrameEndsWithOnePreviewOfItsOwnInput([Values(30, 144, 0)] int rate)
        {
            using var rig = new ChainRig(StepRule.Default);
            int frames = 1;
            Play(rig, rate, 1.0, time =>
            {
                Assert.AreEqual(++frames, rig.Solver.PreviewCount[0]);
                StepRecord preview = rig.Solver.LastPreview[0];
                Assert.AreEqual(rig.Block.Data.World[ChainRig.kParent], preview.RootParent);
                Assert.AreEqual(rig.Block.Data.World[ChainRig.kOutside], preview.Outside);
                Assert.AreEqual(rig.Clock.RootParent, preview.PreviousRootParent);
                AssertWorld(rig, ChainRig.kTip, time, preview.Tip, -1);
            });
        }

        [Test]
        public void FramesWithoutTimeKeepTheShownPose([Values(0f, -1f, float.NaN)] float deltaTime)
        {
            using var rig = new ChainRig(StepRule.Default);
            Play(rig, 144, 0.5);
            LocalPose[] before = Shown(rig);
            ChainClock clock = rig.Clock;
            int steps = rig.Solver.StepCount[0];
            for (int i = 0; i < 3; i++) rig.Frame(0.5, deltaTime);
            CollectionAssert.AreEqual(before, Shown(rig));
            Assert.AreEqual(clock, rig.Clock);
            Assert.AreEqual(steps, rig.Solver.StepCount[0]);
        }

        [Test]
        public void SlowFramesStillCoverTheWholeMovement([Values(0.5f, 1e30f, float.PositiveInfinity)] float deltaTime)
        {
            using var rig = new ChainRig(StepRule.Default);
            rig.Frame(0.0, 0f);
            rig.Frame(0.5, deltaTime);
            Assert.AreEqual(6, rig.Solver.StepCount[0]);
            for (int i = 0; i < 6; i++) AssertJoint(rig, ChainRig.kRoot, 0.5 * (i + 1) / 6.0, 0.5, rig.Solver.Records[i].Root, i);
            AssertShown(rig, 0.5, 6.0);

            // The next frame is an ordinary one again.
            rig.Frame(0.5 + kStep, kStep);
            Assert.AreEqual(7, rig.Solver.StepCount[0]);
            AssertWorld(rig, ChainRig.kRoot, 0.5 + kStep, rig.Solver.Records[6].Root, 6);
        }

        [Test]
        public void TimeOfTheFirstFrameCounts()
        {
            using var rig = new ChainRig(StepRule.Default);
            rig.Frame(0.3, 2.5f * kStep);
            Assert.AreEqual(1, rig.Solver.RestartCount[0]);
            Assert.AreEqual(2, rig.Solver.StepCount[0]);
            // There is no movement to spread over the steps yet.
            for (int i = 0; i < 2; i++) AssertWorld(rig, ChainRig.kTip, 0.3, rig.Solver.Records[i].Tip, i);
            AssertShown(rig, 0.3, 2.5);
        }

        [Test]
        public void ResetForgetsEverything()
        {
            using var rig = new ChainRig(StepRule.Default);
            Play(rig, 144, 0.5);
            int steps = rig.Solver.StepCount[0];
            Assert.AreNotEqual(0f, rig.Clock.Remainder);

            rig.Jump = 10f;
            rig.Block.BringChain(0);
            rig.Block.RestartChain(0);
            rig.Block.BringChain(0);
            rig.Frame(0.5, 2f * kStep);
            Assert.AreEqual(2, rig.Solver.RestartCount[0]);
            Assert.AreEqual(steps + 2, rig.Solver.StepCount[0]);
            AssertShown(rig, 0.5, 2.0);
            for (int i = steps; i < steps + 2; i++)
            {
                // As if it had just been created there. Only colliders still come from where the last frame left them (collision.md, C3).
                StepRecord record = rig.Solver.Records[i];
                AssertWorld(rig, ChainRig.kParent, 0.5, record.PreviousRootParent, i);
                AssertWorld(rig, ChainRig.kTip, 0.5, record.Tip, i);
                WorldPose before = ChainRig.InputWorld(ChainRig.kOutside, 0.5), now = ChainRig.InputWorld(ChainRig.kOutside, 0.5 + rig.Jump);
                AssertNear(Relative(rig, PoseBlend.World(before, now, 0.5f * (i - steps + 1))), record.Outside, "Collider");
            }

            rig.Frame(0.5 + 1.5 * kStep, 1.5f * kStep);
            Assert.AreEqual(steps + 3, rig.Solver.StepCount[0]);
            AssertJoint(rig, ChainRig.kTip, 0.5 + kStep, 0.5 + 1.5 * kStep, rig.Solver.Records[steps + 2].Tip, steps + 2);
        }

        [Test]
        public void ChainsThatComeAlongGoOn()
        {
            using var rig = new ChainRig(StepRule.Default);
            Play(rig, 144, 0.5);
            int steps = rig.Solver.StepCount[0];
            float remainder = rig.Clock.Remainder;

            rig.Jump = 10f;
            rig.Block.BringChain(0);
            rig.Frame(0.5, 0f);
            Assert.AreEqual(1, rig.Solver.RestartCount[0]);
            Assert.AreEqual(steps, rig.Solver.StepCount[0]);
            Assert.AreEqual(remainder, rig.Clock.Remainder);

            // As if it had always been there.
            rig.Frame(0.5 + kStep, kStep);
            Assert.AreEqual(steps + 1, rig.Solver.StepCount[0]);
            AssertWorld(rig, ChainRig.kParent, 0.5, rig.Solver.Records[steps].PreviousRootParent, steps);
        }

        [Test]
        public void EnablingAgainIsANewStart()
        {
            using var rig = new ChainRig(StepRule.Default);
            Play(rig, 144, 0.5);
            int steps = rig.Solver.StepCount[0];
            rig.Block.SetChainActive(0, false);
            rig.Frame(0.6, 0.1f);
            rig.Frame(3.0, 0.1f);
            Assert.AreEqual(steps, rig.Solver.StepCount[0]);
            rig.Block.SetChainActive(0, true);
            rig.Frame(3.1, kStep);
            Assert.AreEqual(2, rig.Solver.RestartCount[0]);
            AssertWorld(rig, ChainRig.kTip, 3.1, rig.Solver.Records[steps].Tip, steps);
            AssertShown(rig, 3.1, 1.0);

            // Switching on what is already on changes nothing.
            rig.Block.SetChainActive(0, true);
            rig.Frame(3.1 + kStep, kStep);
            Assert.AreEqual(2, rig.Solver.RestartCount[0]);
        }

        // Then it is on its way from one step to the next, exactly like a parent. Otherwise the first step of a frame already sees it in its new
        // place, and the bones swing less or more, depending on the frame rate (chain.md, N6). At 60 frames there is only one step in each.
        [Test]
        public void ARootThatMovesIsLikeAParentThatMoves([Values(30, 144)] int rate, [Values] bool moves)
        {
            var settings = new JointSettings { ReturnStrength = 0.1f, Bounce = 0.6f, Gravity = 0.3f };
            using var parent = new ChainScene(4, settings);
            using var root = new ChainScene(4, settings);
            root.Scene.Block.SetRootMoves(0, moves);
            NativeArray<LocalPose> rest = root.Data.RestLocal;
            float worst = 0f;
            for (int i = 0; i < 2 * rate; i++)
            {
                float time = (float)i / rate;
                var pose = new LocalPose(new float3(math.sin(4f * time), 0f, 0f), quaternion.RotateZ(math.sin(3f * time)), 1f);
                parent.Frame(1f / rate, pose);
                rest[1] = pose;
                root.Frame(1f / rate, LocalPose.Identity);
                for (int node = 1; node < 6; node++) worst = math.max(worst, math.distance(parent.Position(node), root.Position(node)));
            }
            if (moves) Assert.Less(worst, 1e-3f);
            else Assert.Greater(worst, 5e-3f);
        }


        [Test]
        public void ConstraintBeforeTheChainIsPartOfTheInput()
        {
            using var rig = new ChainRig(StepRule.Default);
            var offset = new float3(0f, 0f, 4f);
            rig.Frame(0.0, 0f, offset);
            for (int i = 1; i <= 41; i++) rig.Frame(i / 40.0, 1f / 40f, offset);
            for (int i = 0; i < 60; i++)
            {
                double time = (i + 1) * (double)kStep;
                LocalPose root = ChainRig.Input(ChainRig.kRoot, time);
                root.Position += offset;
                float3 expected = ChainRig.InputWorld(ChainRig.kParent, time).Child(root).Position - rig.Block.Data.Origin;
                PoseAssert.Near(expected, rig.Solver.Records[i].Root.Position, kTolerance, $"Step {i}");
            }
        }

        [Test]
        public void LastPoseOfEachJointIsRemembered()
        {
            using var rig = new ChainRig(StepRule.Default);
            rig.Frame(0.0, 0f);
            rig.Frame(0.01, 0.01f);
            CollectionAssert.AreEqual(Shown(rig), ChainRig.kJoints.Select((_, i) => rig.Block.Data.History[i].Output).ToArray());
        }

        [Test]
        public void MovingTheOriginChangesNothing()
        {
            using var rig = new ChainRig(StepRule.Default);
            using var other = new ChainRig(StepRule.Default);
            Play(rig, 90, 0.5);
            Play(other, 90, 0.5);
            rig.Block.MoveOrigin(new float3(-3f, 2f, 5f));
            int step = rig.Solver.StepCount[0];
            rig.Frame(0.53, 0.03f);
            other.Frame(0.53, 0.03f);
            Assert.Greater(rig.Solver.StepCount[0], step);
            float3 shift = other.Block.Data.Origin - rig.Block.Data.Origin;
            StepRecord moved = rig.Solver.Records[step], expected = other.Solver.Records[step];
            PoseAssert.Near(expected.PreviousRootParent.Position + shift, moved.PreviousRootParent.Position, kTolerance, "Parent of the root before");
            PoseAssert.Near(expected.RootParent.Position + shift, moved.RootParent.Position, kTolerance, "Parent of the root");
            PoseAssert.Near(expected.Tip.Position + shift, moved.Tip.Position, kTolerance, "Tip");
            PoseAssert.Near(expected.Outside.Position + shift, moved.Outside.Position, kTolerance, "Collider");
            for (int i = 0; i < rig.Block.NodeCount; i++)
                PoseAssert.Near(other.Block.GetOutputWorld(i).Position, rig.Block.GetOutputWorld(i).Position, kTolerance, $"Node {i}");
        }

        [Test]
        public void SameInputGivesTheSameBits([Values] RunMode mode)
        {
            using var first = new ChainRig(StepRule.Default, mode);
            using var second = new ChainRig(StepRule.Default, mode);
            Play(first, 0, 2.0);
            Play(second, 0, 2.0);
            Assert.AreEqual(first.Clock, second.Clock);
            Assert.AreEqual(first.Solver.TipPoint[0], second.Solver.TipPoint[0]);
            for (int i = 0; i < first.Block.NodeCount; i++)
            {
                Assert.AreEqual(first.Block.Data.OutputLocal[i], second.Block.Data.OutputLocal[i]);
                Assert.AreEqual(first.Block.Data.World[i], second.Block.Data.World[i]);
            }
        }

        [Test]
        public void EverythingStaysFinite()
        {
            var random = new Random(5);
            float[] deltaTimes = { 0f, 1e-40f, 1e-10f, 0.001f, 0.016f, 0.3f, 1e20f, float.PositiveInfinity, float.NaN, -1f };
            using var rig = new ChainRig(StepRule.Default);
            for (int i = 0; i < 2000; i++)
            {
                if (random.NextInt(40) == 0) rig.Block.RestartChain(0);
                if (random.NextInt(40) == 0) rig.Block.BringChain(0);
                if (random.NextInt(20) == 0) rig.Block.StepRule = StepRule.Fixed(random.NextDouble(0.001, 0.1), random.NextInt(1, 8));
                rig.Frame(random.NextFloat(-5f, 5f), deltaTimes[random.NextInt(deltaTimes.Length)]);
                Assert.That(rig.Clock.Remainder, Is.InRange(0f, 1f));
                for (int node = 0; node < rig.Block.NodeCount; node++)
                    Assert.IsTrue(rig.Block.Data.OutputLocal[node].IsFinite && rig.Block.Data.World[node].IsFinite, $"Frame {i}, node {node}");
            }
        }

        [Test]
        public void BlocksStepTheirChains([Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            var description = new SimDescription();
            description.Nodes.Add(new NodeDescription());
            description.Nodes.Add(new NodeDescription { Parent = 0 });
            for (int i = 0; i < 2; i++)
            {
                var chain = new ChainDescription { Active = i == 0 };
                chain.Nodes.Add(i);
                description.Chains.Add(chain);
            }
            using var scene = new SimScene(description, useJobs: mode != RunMode.Direct);
            scene.Block.StepRule = StepRule.Fixed(0.1, 3);
            scene.Advance(0.03f);
            scene.Advance(0.03f);
            Assert.AreEqual(0.6f, scene.Block.Data.Clocks[0].Remainder, 1e-6f);
            Assert.AreEqual(default(ChainClock), scene.Block.Data.Clocks[1]);

            // Every chain has its own time.
            scene.Block.SetChainActive(1, true);
            scene.Advance(0.01f);
            scene.Advance(0.01f);
            Assert.AreEqual(0.8f, scene.Block.Data.Clocks[0].Remainder, 1e-6f);
            Assert.AreEqual(0.2f, scene.Block.Data.Clocks[1].Remainder, 1e-6f);
        }

        // Frames from 0 until this time. A rate of 0 stands for irregular frames.
        private static void Play(ChainRig rig, int rate, double until, Action<double> afterFrame = null)
        {
            var random = new Random(7);
            rig.Frame(0.0, 0f);
            double time = 0.0;
            for (int i = 1; until - time > 1e-6; i++)
            {
                double next = math.min(until, rate > 0 ? i / (double)rate : time + random.NextFloat(0.001f, 0.08f));
                rig.Frame(next, (float)(next - time));
                time = next;
                afterFrame?.Invoke(time);
            }
        }

        private static LocalPose[] Shown(ChainRig rig) => ChainRig.kJoints.Select(node => rig.Block.Data.OutputLocal[node]).ToArray();

        // The pose on screen: the input of this very frame, turned by this many steps of the solver.
        private static void AssertShown(ChainRig rig, double time, double steps)
        {
            WorldPose parent = Relative(rig, ChainRig.InputWorld(ChainRig.kParent, time + rig.Jump));
            for (int node = ChainRig.kRoot; node <= ChainRig.kTip; node++)
            {
                LocalPose local = ChainRig.Input(node, time + rig.Jump);
                if (node != ChainRig.kBetween) local.Rotation = math.mul(local.Rotation, quaternion.RotateY((float)(steps * RigSolver.kTurn)));
                parent = parent.Child(local);
                AssertNear(parent, rig.Block.Data.World[node], $"Shown node {node} at {time}");
            }
        }

        private static void AssertWorld(ChainRig rig, int node, double time, in WorldPose actual, int step) =>
            AssertNear(Relative(rig, ChainRig.InputWorld(node, time + rig.Jump)), actual, $"Node {node} in step {step}");

        // The parent of the chain is on its way, but animated joints already have the pose of the frame (chain.md, N6).
        private static void AssertJoint(ChainRig rig, int node, double time, double frame, in WorldPose actual, int step)
        {
            WorldPose expected = ChainRig.InputWorld(ChainRig.kParent, time + rig.Jump);
            for (int joint = ChainRig.kRoot; joint <= node; joint++) expected = expected.Child(ChainRig.Input(joint, frame + rig.Jump));
            AssertNear(Relative(rig, expected), actual, $"Node {node} in step {step}");
        }

        private static WorldPose Relative(ChainRig rig, WorldPose pose)
        {
            pose.Position -= rig.Block.Data.Origin;
            return pose;
        }

        private static void AssertNear(in WorldPose expected, in WorldPose actual, string what)
        {
            PoseAssert.Near(expected.Position, actual.Position, kTolerance, what);
            PoseAssert.Near(expected.Rotation, actual.Rotation, kTolerance, what);
            PoseAssert.Near(expected.Linear, actual.Linear, kTolerance, what);
        }
    }
}
