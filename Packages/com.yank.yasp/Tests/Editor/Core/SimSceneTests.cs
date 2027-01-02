using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    public class SimSceneTests
    {
        // The length of this rotation is exactly 1, so normalizing it changes nothing.
        private static readonly LocalPose kMoved =
            new LocalPose(new float3(1f, 2f, 3f), new quaternion(0.5f, -0.5f, 0.5f, 0.5f), new float3(1f, 2f, 1f));

        [Test]
        public void RestPoseIsTheFirstOutput([Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            var hierarchy = new TestHierarchy(HierarchyShape.Mirrored, 1);
            WorldPose[] expected = WorldPoseTests.World(hierarchy);
            using var scene = new SimScene(hierarchy.Describe(), useJobs: mode != RunMode.Direct);
            for (int frame = 0; frame < 3; frame++)
            {
                var bounds = new RoundingBounds(hierarchy.Parents, hierarchy.Local, i => expected[i].Position, float3.zero);
                for (int i = 0; i < expected.Length; i++)
                {
                    Assert.AreEqual(hierarchy.Local[i].Position, scene.GetOutputLocal(i).Position);
                    PoseAssert.Near(expected[i].Linear, scene.GetOutputWorld(i).Linear, bounds.Linear[i], $"Frame {frame}, node {i}");
                    PoseAssert.Near(expected[i].Position, scene.GetOutputWorld(i).Position, bounds.Position[i], $"Frame {frame}, node {i}");
                }
                scene.Advance(1f / 60f);
            }
        }

        [Test]
        public void InactiveComponentsKeepTheInputPose([Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            SimDescription description = Line(4);
            var chain = new ChainDescription { Active = false };
            chain.Nodes.AddRange(new[] { 1, 2, 3 });
            description.Chains.Add(chain);
            var constraint = new ConstraintDescription { Target = 1 };
            constraint.Sources.Add(new SourceDescription(0));
            description.Constraints.Add(constraint);
            using var scene = new SimScene(description, useJobs: mode != RunMode.Direct);
            scene.Block.SetConstraintActive(0, false);
            for (int frame = 0; frame < 5; frame++)
            {
                LocalPose pose = kMoved;
                pose.Position.x = frame;
                scene.SetInputLocal(1, pose);
                scene.Advance(0.1f);
                Assert.AreEqual(pose, scene.GetOutputLocal(1));
                Assert.AreEqual(LocalPose.Identity, scene.GetOutputLocal(2));
            }
        }

        [Test]
        public void CollidersCanBeSwitchedWithoutBuildingAgain()
        {
            SimDescription description = Line(2);
            description.Colliders.Add(new ColliderDescription { Node = 0 });
            description.Colliders.Add(new ColliderDescription { Node = 1, Active = false });
            using var block = new SimBlock(description);
            block.Schedule(0.1f);
            block.SetColliderActive(0, false);
            block.SetColliderActive(1, true);
            Assert.IsFalse(block.Data.Colliders[0].Active);
            Assert.IsTrue(block.Data.Colliders[1].Active);
            Assert.AreEqual(1, block.Data.Colliders[1].Node);
        }

        [Test]
        public void RemembersTheLastFrame()
        {
            using var scene = new SimScene(Line(2));
            LocalPose first = kMoved;
            scene.SetInputLocal(0, first);
            scene.Advance(0.1f);
            // The first frame has nothing before it, so it must not look like a jump from the rest pose.
            Assert.AreEqual(first, scene.Block.Data.PreviousInputLocal[0]);

            LocalPose second = first;
            second.Position.x += 5f;
            scene.SetInputLocal(0, second);
            Assert.AreEqual(first, scene.Block.Data.PreviousInputLocal[0]);
            Assert.AreEqual(first.Position, scene.Block.Data.PreviousWorld[0].Position);
            scene.Advance(0.1f);
            Assert.AreEqual(second, scene.Block.Data.PreviousInputLocal[0]);
            Assert.AreEqual(second.Position, scene.Block.Data.PreviousWorld[0].Position);
        }

        [Test]
        public void InvalidInputUsesTheLastGoodOne([Values(float.NaN, float.PositiveInfinity)] float bad)
        {
            SimDescription description = Line(2);
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            description.Nodes.Add(new NodeDescription { Parent = 2 });
            using var scene = new SimScene(description);
            WorldPose world = WorldPose.Identity.Child(kMoved);
            scene.SetInputLocal(0, kMoved);
            scene.SetInputWorld(2, world);
            scene.Advance(0.1f);

            LocalPose badLocal = kMoved;
            badLocal.Scale.y = bad;
            scene.SetInputLocal(0, badLocal);
            WorldPose badWorld = world;
            badWorld.Linear.c1.x = bad;
            scene.SetInputWorld(2, badWorld);
            scene.Advance(0.1f);
            Assert.AreEqual(kMoved, scene.GetOutputLocal(0));
            Assert.AreEqual(world, scene.GetOutputWorld(2));
            Assert.AreEqual(world.Position, scene.GetOutputWorld(3).Position);
            Assert.AreEqual(SimErrors.InvalidInput, scene.GetErrors(0));
            Assert.AreEqual(SimErrors.InvalidInput, scene.GetErrors(2));
            Assert.AreEqual(SimErrors.None, scene.GetErrors(1));

            scene.SetInputLocal(0, LocalPose.Identity);
            scene.SetInputWorld(2, WorldPose.Identity);
            scene.Advance(0.1f);
            Assert.AreEqual(LocalPose.Identity, scene.GetOutputLocal(0));
            Assert.AreEqual(SimErrors.None, scene.GetErrors(0));
            Assert.AreEqual(SimErrors.None, scene.GetErrors(2));
        }

        [Test]
        public void SameInputGivesTheSameBits([Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            var hierarchy = new TestHierarchy(HierarchyShape.Deep, 2);
            using var first = new SimScene(hierarchy.Describe(), useJobs: mode != RunMode.Direct);
            using var second = new SimScene(hierarchy.Describe(), useJobs: mode != RunMode.Direct);
            for (int frame = 0; frame < 10; frame++)
            {
                LocalPose pose = kMoved;
                pose.Position.y = math.sin(frame);
                first.SetInputLocal(0, pose);
                second.SetInputLocal(0, pose);
                first.Advance(1f / 60f);
                second.Advance(1f / 60f);
            }
            for (int i = 0; i < hierarchy.Parents.Length; i++) Assert.AreEqual(first.GetOutputWorld(i), second.GetOutputWorld(i));
        }

        [Test]
        public void MovingTheOriginKeepsTheWorld()
        {
            // Numbers that are exact in binary, so nothing may change at all.
            SimDescription description = Line(2);
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            using var scene = new SimScene(description, new float3(64f, 0f, 0f));
            scene.SetInputLocal(0, new LocalPose(new float3(100f, 2f, -3f), quaternion.identity, 1f));
            WorldPose world = WorldPose.Identity;
            world.Position = new float3(5f, 6f, 7f);
            scene.SetInputWorld(2, world);
            scene.Advance(0.1f);
            Assert.AreEqual(new float3(36f, 2f, -3f), scene.Block.Data.World[0].Position);

            scene.Block.MoveOrigin(new float3(96f, 0f, 1f));
            Assert.AreEqual(new float3(4f, 2f, -4f), scene.Block.Data.World[0].Position);
            Assert.AreEqual(new float3(4f, 2f, -4f), scene.Block.Data.PreviousWorld[0].Position);
            for (int frame = 0; frame < 2; frame++)
            {
                Assert.AreEqual(new float3(100f, 2f, -3f), scene.GetOutputWorld(1).Position);
                Assert.AreEqual(world.Position, scene.GetOutputWorld(2).Position);
                scene.Advance(0.1f);
            }
        }

        // What a solver does after it changes a node.
        [Test]
        public void UpdatingABranchMovesOnlyThatBranch()
        {
            var hierarchy = new TestHierarchy(HierarchyShape.Mirrored, 3);
            using var changed = new SimBlock(hierarchy.Describe());
            changed.Run(0.1f);
            SimData data = changed.Data;
            for (int node = 0; node < data.Nodes.Length; node++)
            {
                WorldPose[] before = data.World.ToArray();
                LocalPose pose = data.OutputLocal[node];
                pose.Position += 1f;
                pose.Scale *= -0.5f;
                data.OutputLocal[node] = pose;
                Hierarchy.UpdateBranch(ref data, node);
                for (int i = 0; i < before.Length; i++)
                {
                    bool below = i >= node && i < data.Nodes[node].SubtreeEnd;
                    Assert.AreEqual(below, !before[i].Equals(data.World[i]), $"Node {i} after changing {node}");
                    Assert.AreEqual(data.ParentWorld(i).Child(data.OutputLocal[i]), data.World[i], $"Node {i} after changing {node}");
                }
            }
        }

        [Test]
        public void InputOfTheWrongKindIsRefused()
        {
            SimDescription description = Line(1);
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            using var scene = new SimScene(description);
            Assert.Throws<ArgumentException>(() => scene.SetInputWorld(0, WorldPose.Identity));
            Assert.Throws<ArgumentException>(() => scene.SetInputLocal(1, LocalPose.Identity));
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Advance(-1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Advance(float.NaN));
        }

        // An end without an object has no input of its own, also when the input of the bones counts.
        [Test]
        public void TheEndGoesWhereItsRestPoseIs([Values] RunMode mode, [Values] bool animated)
        {
            const int kBones = 2, kTip = kBones + 1;
            SimDescription Describe(float3 tip)
            {
                SimDescription description = ChainScene.Line(kBones, new JointSettings { ReturnStrength = 0.2f, Gravity = 1f });
                description.Chains[0].Motion.BonesAreAnimated = animated;
                description.Nodes[kTip].Virtual = true;
                description.Nodes[kTip].Rest = new LocalPose(tip, quaternion.identity, 1f);
                return description;
            }
            var tip = new float3(0f, 0f, 0.3f);
            using var changed = new ChainScene(Describe(new float3(0.1f, 0f, 0f)), mode);
            using var expected = new ChainScene(Describe(tip), mode);
            changed.Frames(5, ChainScene.kStep, LocalPose.Identity);
            changed.Scene.Block.SetRestLocal(changed.Scene.Block.NodeIndex(kTip), new LocalPose(tip, quaternion.identity, 1f));
            changed.Scene.Block.RestartChain(0);
            for (int frame = 0; frame < 20; frame++)
            {
                changed.Frame(ChainScene.kStep, LocalPose.Identity);
                expected.Frame(ChainScene.kStep, LocalPose.Identity);
                for (int node = 0; node <= kTip; node++)
                    Assert.Less(math.distance(expected.Position(node), changed.Position(node)), 1e-5f, $"Frame {frame}, node {node}");
            }
        }

        [Test]
        public void EmptySceneRuns([Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            using var scene = new SimScene(new SimDescription(), useJobs: mode != RunMode.Direct);
            scene.Advance(0.1f);
        }

        [Test]
        public void FreesItsMemory()
        {
            NativeLeakDetectionMode before = NativeLeakDetection.Mode;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.Enabled;
            try
            {
                // Leaks of other tests don't count.
                UnsafeUtility.CheckForLeaks();

                var scene = new SimScene(new TestHierarchy(HierarchyShape.Skewed, 1).Describe(), useJobs: true);
                scene.Advance(0.1f);
                scene.Dispose();
                scene.Dispose();

                // Disposed while its jobs are still running.
                var block = new SimBlock(new TestHierarchy(HierarchyShape.Deep, 1).Describe());
                block.Schedule(0.1f);
                block.Dispose();
                block.Dispose();

                Assert.Throws<ArgumentException>(() => new SimScene(new SimDescription { Nodes = { new NodeDescription { Parent = 3 } } }));
                Assert.AreEqual(0, UnsafeUtility.CheckForLeaks());
            }
            finally
            {
                NativeLeakDetection.Mode = before;
            }
        }

        private static SimDescription Line(int count)
        {
            var description = new SimDescription();
            for (int i = 0; i < count; i++) description.Nodes.Add(new NodeDescription { Parent = i - 1 });
            return description;
        }
    }
}
