using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using static YanK.Yasp.Editor.Tests.ConstraintRig;

namespace YanK.Yasp.Editor.Tests
{
    // Constraints that follow something that they move themselves, alone or together. ConstraintSpecTests has the numbers of C21.
    public class ConstraintLoopTests
    {
        private const float kTolerance = 1e-5f;
        private const int kFrames = 600;

        private static readonly ConstraintKind[] kKinds = (ConstraintKind[])Enum.GetValues(typeof(ConstraintKind));

        // WAITING FOR DATA. With the pose of the source from the last frame, a target with an offset would move a bit further in every
        // frame, and one that aims would spin.
        [Test]
        public void ASourceBelowTheTargetDoesNotRunAway([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values] bool inLocalSpace)
        {
            using var rig = new ConstraintRig(kind, new LocalPose(new float3(0.2f, 0.3f, 0.1f), Degrees(5f, 10f, 0f), 1.1f));
            rig.Description.Nodes[FirstSource].Parent = Target;
            rig.Constraint.Sources[0] = new SourceDescription(FirstSource, 1f, new RigidTransform(Degrees(0f, 0f, 3f), new float3(0.1f, 0f, 0f)));
            rig.Constraint.Settings.Offset = new LocalPose(new float3(0.1f, 0f, 0f), Degrees(0f, 3f, 0f), 1.1f);
            if (inLocalSpace) rig.Constraint.Settings.Options = ConstraintOptions.LocalSpace;
            LocalPose first = rig.Run().Local;
            Assert.AreEqual(1, rig.Scene.Block.Loops.Count);
            AssertStays(first, rig);

            // It still follows the rest of the scene.
            rig.Scene.SetInputLocal(Parent, At(5f, 0f, 0f));
            rig.Run();
            if (!inLocalSpace) PoseAssert.Near(first.Position, rig.Local.Position, kTolerance, "Position");
        }

        // C21. With something else to follow, they come to a place and stay there.
        [Test]
        public void TwoThatAlsoFollowSomethingElseComeToRest([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig rig = TwoWays(kind);
            int fixedNode = rig.Description.Nodes.Count;
            rig.Description.Nodes.Add(new NodeDescription { Rest = new LocalPose(new float3(1f, 2f, 3f), Degrees(0f, 20f, 0f), 1.2f) });
            foreach (ConstraintDescription constraint in rig.Description.Constraints) constraint.Sources.Insert(0, new SourceDescription(fixedNode));
            for (int frame = 0; frame < 100; frame++) rig.Run();
            AssertStays(rig.Local, rig);
        }

        // It follows from C21: each one adds its offset to what the other one did in the frame before. Only with all of the weight, and
        // nothing else to follow.
        [Test]
        public void TwoThatOnlyFollowEachOtherAddTheirOffsetsInEveryFrame()
        {
            using ConstraintRig rig = TwoWays(ConstraintKind.Position);
            float start = rig.Run().Local.Position.x;
            for (int frame = 1; frame <= 10; frame++) Assert.AreEqual(start + 0.2f * frame, rig.Run().Local.Position.x, 1e-4f);
        }

        // Such as two objects of which either one can lead. Only the one that is on counts, without any delay.
        [Test]
        public void OnlyOneOfTwoIsOn([Values(0, 1)] int off)
        {
            using ConstraintRig rig = TwoWays(ConstraintKind.Position);
            rig.Description.Constraints[off].Active = false;
            int leader = off == 0 ? Target : FirstSource;
            int follower = off == 0 ? FirstSource : Target;
            for (int frame = 0; frame < 5; frame++)
            {
                rig.Scene.SetInputLocal(leader, At(frame, 2f * frame, 0f));
                rig.Run();
                PoseAssert.Near(new float3(frame + 0.1f, 2f * frame, 0f), rig.Scene.GetOutputWorld(follower).Position, kTolerance, $"Frame {frame}");
            }
        }

        [Test]
        public void AnUpNodeBelowTheTargetDoesNotSpinIt()
        {
            using var rig = new ConstraintRig(ConstraintKind.Aim, At(1f, 2f, 3f));
            rig.Constraint.Settings.UpMode = UpMode.TowardNode;
            rig.Constraint.Settings.Offset.Rotation = Degrees(0f, 0f, 10f);
            rig.Constraint.UpNode = rig.Description.Nodes.Count;
            rig.Description.Nodes.Add(new NodeDescription { Parent = Target, Rest = At(0.5f, 1f, 0f) });
            LocalPose first = rig.Run().Local;
            Assert.IsTrue(rig.Scene.Block.Data.Constraints[0].UpLate);
            AssertStays(first, rig);
        }

        // The target carries a chain and follows its end. How the chain has bent is only known from the last frame, but where it hangs
        // has to be the place of this frame.
        [Test]
        public void TheShapeOfAChainComesFromTheLastFrame([Values(ConstraintKind.Position, ConstraintKind.Parent)] ConstraintKind kind)
        {
            using var rig = new ConstraintRig(kind, At(0f, 1f, 0f));
            rig.Constraint.Settings.Offset.Position = new float3(0.1f, 0f, 0f);
            rig.Description.Nodes[FirstSource].Parent = rig.Description.Nodes.Count;
            int root = rig.Description.Nodes.Count;
            rig.Description.Nodes.Add(new NodeDescription { Parent = Target, Rest = At(0f, 1f, 0f) });
            var chain = new ChainDescription { Active = false };
            chain.Nodes.AddRange(new[] { root, FirstSource });
            rig.Description.Chains.Add(chain);
            SimBlock block = rig.Scene.Block;
            Assert.IsTrue(block.Data.Sources[0].Late);
            Assert.AreEqual(block.NodeIndex(root), block.Data.Sources[0].LateChain);

            rig.Run();
            for (int frame = 0; frame < kFrames; frame++)
            {
                // What the chain would have done at the end of the last frame.
                SimData data = block.Data;
                data.PreviousWorld[block.NodeIndex(FirstSource)] = data.World[block.NodeIndex(Target)].Child(new LocalPose(new float3(0.5f, 1.8f, 0f), Degrees(0f, 0f, -40f), 1f));
                rig.Scene.SetInputLocal(Parent, new LocalPose(new float3(0.1f * frame, 0f, 0f), Degrees(0f, 0.7f * frame, 0f), 1f));
                rig.Run();
                PoseAssert.Near(new float3(kind == ConstraintKind.Position ? 0.6f : 0.5f, 1.8f, 0f), rig.Local.Position, 5e-5f, $"Frame {frame}");
                if (kind == ConstraintKind.Parent) PoseAssert.Near(Degrees(0f, 0f, -40f), rig.Local.Rotation, kTolerance, $"Frame {frame}");
            }
        }

        // The first constraint moves the target, and the other one the source.
        private static ConstraintRig TwoWays(ConstraintKind kind)
        {
            var rig = new ConstraintRig(kind, new LocalPose(new float3(0.2f, 0.3f, 0.1f), Degrees(5f, 10f, 0f), 1.1f));
            var back = new ConstraintDescription { Kind = kind, Target = FirstSource };
            var offset = new RigidTransform(Degrees(0f, 0f, 3f), new float3(0.1f, 0f, 0f));
            rig.Constraint.Sources[0] = new SourceDescription(FirstSource, 1f, offset);
            back.Sources.Add(new SourceDescription(Target, 1f, offset));
            rig.Description.Constraints.Add(back);
            foreach (ConstraintDescription constraint in rig.Description.Constraints)
                constraint.Settings.Offset = new LocalPose(new float3(0.1f, 0f, 0f), Degrees(0f, 3f, 0f), 1.1f);
            return rig;
        }

        private static void AssertStays(LocalPose first, ConstraintRig rig)
        {
            for (int frame = 0; frame < kFrames; frame++) rig.Run();
            PoseAssert.Near(first.Position, rig.Local.Position, kTolerance, "Position");
            PoseAssert.Near(first.Rotation, rig.Local.Rotation, kTolerance, "Rotation");
            PoseAssert.Near(first.Scale, rig.Local.Scale, kTolerance, "Scale");
        }
    }
}
