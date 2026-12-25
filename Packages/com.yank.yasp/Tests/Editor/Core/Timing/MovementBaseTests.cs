using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // A chain rides on a base that goes fast and turns. It swings like a twin whose parent moves the same way on the ground. Four bones of
    // 0.1 m go along X from the parent, and gravity pulls them down.
    public class MovementBaseTests
    {
        private const float kStep = ChainScene.kStep;

        private static readonly JointSettings kSwinging = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.6f, Gravity = 0.5f };

        // Base: its node, or -1. Below the top, something that stands still is above it.
        [Test]
        public void OnlyMovementOnTheBaseCounts([Values] bool detectsJumps, [Values(-1, 0, 1)] int baseNode)
        {
            using var riding = new ChainScene(baseNode < 0 ? ChainScene.Line(4, kSwinging) : WithBaseAbove(baseNode + 1));
            using var twin = new ChainScene(4, kSwinging);
            int parent = baseNode + 1, first = parent + 1;
            if (detectsJumps)
            {
                riding.Scene.Block.JumpDistance = 0.5f;
                riding.Scene.Block.SetChainIgnoresJumps(0, true);
            }
            for (int frame = 0; frame < 120; frame++)
            {
                WorldPose onBase = Base(frame);
                LocalPose sway = Sway(frame);
                if (baseNode < 0)
                    riding.Scene.SetInputLocal(0, new LocalPose(onBase.Position + math.rotate(onBase.Rotation, sway.Position), math.mul(onBase.Rotation, sway.Rotation), 1f));
                else
                {
                    if (baseNode > 0) riding.Scene.SetInputLocal(0, LocalPose.Identity);
                    riding.Scene.SetInputLocal(baseNode, new LocalPose(onBase.Position, onBase.Rotation, 1f));
                    riding.Scene.SetInputLocal(parent, sway);
                }
                riding.Scene.SetMovementBase(0, onBase, baseNode);
                riding.Scene.Advance(kStep);
                twin.Frame(kStep, sway);
                Assert.IsFalse(riding.Data.Jumped[riding.Scene.Block.NodeIndex(first)], $"Frame {frame}");
                for (int node = 1; node < 5; node++)
                    PoseAssert.Near(twin.Scene.GetOutputLocal(node + 1).Rotation, riding.Scene.GetOutputLocal(node + first).Rotation, 1e-3f, $"Frame {frame}, joint {node}");
            }
        }

        // Without Return and gravity the bones keep their speed. Riding on a base that goes at the same speed as the parent, they don't move
        // relative to it, and they go on like that when they get off, and on again after the base has moved on.
        [Test]
        public void GettingOnAndOff()
        {
            using var scene = new ChainScene(4, new JointSettings { Bounce = 1f });
            float3 last = float3.zero;
            float largest = 0f;
            for (int frame = 0; frame < 120; frame++)
            {
                WorldPose onBase = WorldPose.Identity;
                onBase.Position = new float3(0f, 0f, 0.02f * frame);
                bool rides = frame < 60 || frame >= 70;
                if (rides) scene.Scene.SetMovementBase(0, onBase);
                else scene.Scene.ClearMovementBase(0);
                scene.Frame(kStep, new LocalPose(onBase.Position, quaternion.identity, 1f));
                Assert.AreEqual(rides, scene.Scene.Block.HasMovementBase(0));
                float3 bone = scene.Bone(3);
                if (frame > 0) largest = math.max(largest, math.distance(last, bone));
                last = bone;
            }
            Assert.Less(largest, 0.004f);
        }

        [Test]
        public void WrongPosesAreRefused()
        {
            using var scene = new ChainScene(4, kSwinging);
            var pose = WorldPose.Identity;
            pose.Position.x = float.NaN;
            Assert.Throws<ArgumentException>(() => scene.Scene.SetMovementBase(0, pose));
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Scene.Block.SetMovementBase(0, WorldPose.Identity, 99));
            Assert.IsFalse(scene.Scene.Block.HasMovementBase(0));
        }

        // The base and whatever is above it, then the parent of the chain.
        private static SimDescription WithBaseAbove(int above)
        {
            int[] parents = Enumerable.Range(-1, above + 6).ToArray();
            SimDescription description = ChainScene.Tree(parents, node => node == above + 1 ? float3.zero : new float3(0.1f, 0f, 0f), kSwinging);
            ChainDescription chain = description.Chains[0];
            for (int node = 1; node <= above; node++) chain.Nodes.Remove(node);
            chain.Motion.Joints = chain.Motion.Joints.Skip(above).ToArray();
            return description;
        }

        private static WorldPose Base(int frame)
        {
            float time = frame * kStep;
            WorldPose pose = WorldPose.Identity;
            pose.Position = new float3(90f * time + 15f * time * time, 0.2f * math.sin(7f * time), 3f);
            pose.Rotation = quaternion.RotateY(1.2f * time);
            return pose;
        }

        private static LocalPose Sway(int frame) => new LocalPose(new float3(0.3f * math.sin(0.25f * frame), 0f, 0f), quaternion.RotateX(0.2f * math.sin(0.2f * frame)), 1f);
    }
}
