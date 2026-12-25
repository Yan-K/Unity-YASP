using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // constraints.md, C18: after Activate, the target stays where it is.
    public class ConstraintBakeTests
    {
        private static readonly ConstraintKind[] kKinds = (ConstraintKind[])Enum.GetValues(typeof(ConstraintKind));

        [Test]
        public void TheTargetStays([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(1, 2, 3)] int sources, [Values] bool inLocalSpace)
        {
            var random = new Random((uint)(1 + (int)kind * 10 + sources));
            for (int round = 0; round < 100; round++)
            {
                LocalPose Any() => new LocalPose(random.NextFloat3(-2f, 2f), random.NextQuaternionRotation(), math.exp(random.NextFloat3(-0.7f, 0.7f)) * Signs(ref random));
                var poses = new LocalPose[sources];
                for (int i = 0; i < sources; i++) poses[i] = Any();
                using ConstraintRig rig = new ConstraintRig(kind, poses).WithParent(Any()).WithTarget(Any()).WithWeight(random.NextFloat(-0.5f, 1.5f));
                for (int i = 0; i < sources; i++) rig.Description.Nodes[ConstraintRig.FirstSource + i].Parent = ConstraintRig.Parent;

                var weights = new float[sources];
                for (int i = 0; i < sources; i++) weights[i] = random.NextFloat(0.2f, 1f);
                rig.WithSourceWeights(weights);
                rig.Constraint.Settings.AimAxis = random.NextFloat3Direction();
                rig.Constraint.Settings.UpAxis = random.NextFloat3Direction();
                rig.Constraint.Settings.UpMode = (UpMode)random.NextInt(5);
                rig.Constraint.Settings.RollRadians = random.NextFloat(-3f, 3f);
                rig.Constraint.UpNode = rig.Description.Nodes.Count;
                rig.Description.Nodes.Add(new NodeDescription { Rest = Any() });
                rig.Constraint.Settings.Offset = Any();
                if (inLocalSpace) rig.Constraint.Settings.Options = ConstraintOptions.LocalSpace;

                LocalPose before = rig.Local;
                Assert.IsTrue(rig.Scene.Block.BakeConstraint(0), $"Round {round}");
                Assert.AreEqual(before, rig.Scene.Block.GetConstraintRest(0));
                for (int frame = 0; frame < 2; frame++)
                {
                    rig.Run();
                    PoseAssert.Near(before.Position, rig.Local.Position, 2e-5f, $"Position in round {round}");
                    PoseAssert.Near(before.Rotation, rig.Local.Rotation, 2e-5f, $"Rotation in round {round}");
                    PoseAssert.Near(before.Scale, rig.Local.Scale, 2e-5f, $"Scale in round {round}");
                }
            }
        }

        // There are no offsets that would help. The target still stays, because only the rest pose is left.
        [Test]
        public void WithoutSourcesOnlyTheRestPoseChanges([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            var pose = new LocalPose(new float3(1f, 2f, 3f), ConstraintRig.Degrees(10f, 20f, 30f), new float3(1f, 2f, 3f));
            using ConstraintRig rig = new ConstraintRig(kind, LocalPose.Identity).WithTarget(pose).WithSourceWeights(0f);
            LocalPose offset = rig.Constraint.Settings.Offset;
            Assert.IsFalse(rig.Scene.Block.BakeConstraint(0));
            Assert.AreEqual(offset, rig.Scene.Block.GetConstraintOffset(0));
            PoseAssert.Near(pose.Position, rig.Run().Local.Position, 1e-6f, "Position");
            PoseAssert.Near(pose.Rotation, rig.Local.Rotation, 1e-6f, "Rotation");
            PoseAssert.Near(pose.Scale, rig.Local.Scale, 1e-6f, "Scale");
        }

        [Test]
        public void AScaleThatIsGoneCanNotComeBack()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, ConstraintRig.Scaled(0f, 2f, 1f)).WithTarget(ConstraintRig.Scaled(3f, 3f, 3f));
            rig.Scene.Block.BakeConstraint(0);
            Assert.AreEqual(new float3(1f, 1.5f, 3f), rig.Scene.Block.GetConstraintOffset(0).Scale);
        }

        private static float3 Signs(ref Random random) => math.select(new float3(1f), new float3(-1f), random.NextFloat3() < 0.2f);
    }
}
