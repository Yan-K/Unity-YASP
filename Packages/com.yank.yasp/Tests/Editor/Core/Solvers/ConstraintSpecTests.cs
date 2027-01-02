using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using static YanK.Yasp.Editor.Tests.ConstraintRig;

namespace YanK.Yasp.Editor.Tests
{
    // The numbers under "數字範例" in constraints.md. The comment is the case and the frame. They are rounded there, and so are their inputs.
    public class ConstraintSpecTests
    {
        private const float kPosition = 2e-5f;
        private const float kRotation = 5e-6f;

        private static readonly LocalPose H = new LocalPose(new float3(0.2f, -0.1f, 0.1f), new quaternion(0.2447923f, 0.182148f, 0.2831141f, 0.9092553f), 1f);
        private static readonly LocalPose A = new LocalPose(new float3(0.3f, 0.1f, 0.2f), new quaternion(0f, 0.173648f, 0f, 0.984808f), 1f);
        private static readonly LocalPose B = new LocalPose(new float3(-0.2f, 0.3f, 0.1f), new quaternion(0.258819f, 0f, 0f, 0.965926f), 1f);
        private static readonly LocalPose C = new LocalPose(float3.zero, new quaternion(0f, 0f, 0.422618f, 0.906308f), 1f);
        private static readonly float3 kRestDegrees = new float3(20f, -30f, 40f);

        [TestCase(0.25f, 0.11972f, 0.18906f, -0.06001f)] // 5, 0
        [TestCase(-0.5f, 0.06056f, 0.22188f, -0.17998f)] // 3, 0
        public void PositionWeight(float weight, float x, float y, float z)
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Position, A).WithParent(H).WithWeight(weight);
            rig.Constraint.Settings.Rest.Position = new float3(0.1f, 0.2f, -0.1f);
            PoseAssert.Near(new float3(x, y, z), rig.Run().Local.Position, kPosition, "Position");
        }

        [Test] // 21, 0
        public void PositionOffset()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Position, A).WithParent(H);
            rig.Constraint.Settings.Offset.Position = new float3(0.1f, 0f, 0f);
            PoseAssert.Near(new float3(0.27888f, 0.15623f, 0.05996f), rig.Run().Local.Position, kPosition, "Position");
        }

        [Test] // 13, 0
        public void PositionSourceWeights()
        {
            using ConstraintRig two = new ConstraintRig(ConstraintKind.Position, A, B).WithSourceWeights(0.3f, 0.2f);
            PoseAssert.Near(new float3(0.1f, 0.18f, 0.16f), two.Run().Local.Position, kPosition, "Two");
        }

        [TestCase(0.25f, 0.005162f, -0.242611f, 0.207842f, 0.947584f)] // 60, 0
        [TestCase(1.5f, -0.286653f, 0.133714f, -0.615768f, 0.721652f)] // 63, 0
        public void RotationWeight(float weight, float x, float y, float z, float w)
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Rotation, A).WithParent(H).WithWeight(weight);
            rig.Constraint.Settings.Rest.Rotation = ConstraintMath.FromEuler(math.radians(kRestDegrees));
            PoseAssert.Near(new quaternion(x, y, z, w), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 70, 0. Not as measured: with three or more sources, the average is another one on purpose.
        public void RotationSourceWeights()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Rotation, A, B, C).WithSourceWeights(1f, 0.5f, 0.25f);
            PoseAssert.Near(new quaternion(0.075616f, 0.101466f, 0.061736f, 0.990038f), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 78, 0
        public void RotationOffset()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Rotation, A).WithParent(H);
            rig.Constraint.Settings.Offset.Rotation = Degrees(30f, 40f, 50f);
            PoseAssert.Near(new quaternion(0.225394f, 0.106337f, -0.0251f, 0.968122f), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 81, 0
        public void RotationAxis()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Rotation, A).WithParent(H).WithTarget(Turned(0f, 30f, 10f));
            rig.Constraint.Settings.RotationAxes = AxisFlags.X;
            PoseAssert.Near(new float3(-21.6935f, 30f, 10f), math.degrees(ConstraintMath.ToEuler(rig.Run().Local.Rotation)), 5e-4f, "Degrees");
        }

        [Test] // 90, 1
        public void RotationSmoothing()
        {
            using var rig = new ConstraintRig(ConstraintKind.Rotation, A);
            rig.Constraint.Settings.SmoothingSeconds = 0.1f;
            PoseAssert.Near(new quaternion(0f, 0.049454f, 0f, 0.998776f), rig.Run().Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 120, 0
        public void ScaleSourceWeights()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, Scaled(1f, 1f, 1f), Scaled(1.2f, 0.8f, 1.5f)).WithSourceWeights(0.25f, 0.75f);
            PoseAssert.Near(new float3(1.14653f, 0.8459f, 1.3554f), rig.Run().Local.Scale, kPosition, "Scale");
        }

        [Test] // 115, 135 and 155, 150
        public void ScaleSettings()
        {
            LocalPose source = Scaled(0.85612f, 0.76637f, 0.74442f);
            using ConstraintRig weighted = new ConstraintRig(ConstraintKind.Scale, source).WithWeight(0.25f);
            weighted.Constraint.Settings.Rest.Scale = new float3(0.5f, 1.5f, 2f);
            PoseAssert.Near(new float3(0.58903f, 1.31659f, 1.68611f), weighted.Run().Local.Scale, kPosition, "Weight");

            using ConstraintRig offset = new ConstraintRig(ConstraintKind.Scale, source).WithSourceWeights(0.5f);
            offset.Constraint.Settings.Offset.Scale = new float3(1.5f, 1f, 0.5f);
            PoseAssert.Near(new float3(1.92627f, 0.76637f, 0.18611f), offset.Run().Local.Scale, kPosition, "Offset");

            using ConstraintRig scaled = new ConstraintRig(ConstraintKind.Scale, source).WithParent(Scaled(2f, 1f, 0.5f));
            PoseAssert.Near(new float3(0.42806f, 0.76637f, 1.48885f), scaled.Run().Local.Scale, kPosition, "Parent");
        }

        [Test] // 1095 and 1040, 0. Not as measured with different weights: the largest one decides how strong the offset is on purpose.
        public void ScaleOffsetOfSeveralSources()
        {
            using ConstraintRig three = new ConstraintRig(ConstraintKind.Scale, Scaled(1f, 1f, 1f), Scaled(0.91f, 0.69f, 1.11f), Scaled(1.39f, 0.83f, 0.69f));
            three.Constraint.Settings.Offset.Scale = new float3(1.58f, 0.68f, 1.38f);
            PoseAssert.Near(new float3(1.70874f, 0.5647f, 1.26261f), three.Run().Local.Scale, kPosition, "Three sources");

            using ConstraintRig weighted = new ConstraintRig(ConstraintKind.Scale, Scaled(0.77f, 0.77f, 0.77f), Scaled(0.8778f, 0.7854f, 0.6083f));
            weighted.WithSourceWeights(0.46f, 0.76f).WithParent(Scaled(1.31f, 1.31f, 1.31f));
            weighted.Constraint.Settings.Offset.Scale = new float3(1.24f, 0.54f, 1.46f);
            PoseAssert.Near(new float3(0.84643f, 0.26452f, 0.83503f), weighted.Run().Local.Scale, kPosition, "Weights");
        }

        [Test] // 180, 0
        public void ParentOffset()
        {
            using var rig = new ConstraintRig(ConstraintKind.Parent, A);
            rig.Constraint.Sources[0] = new SourceDescription(FirstSource, 1f, new RigidTransform(Degrees(30f, 40f, 50f), new float3(0.1f, -0.2f, 0.05f)));
            rig.Run();
            PoseAssert.Near(new float3(0.41107f, -0.1f, 0.21278f), rig.Local.Position, kPosition, "Position");
            PoseAssert.Near(new quaternion(0.407252f, 0.342986f, 0.236242f, 0.812832f), rig.Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 167, 0
        public void ParentSourceWeights()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Parent, A, B).WithSourceWeights(0.25f, 0.75f);
            rig.Run();
            PoseAssert.Near(new float3(-0.075f, 0.25f, 0.125f), rig.Local.Position, kPosition, "Position");
            PoseAssert.Near(new quaternion(0.195913f, 0.043814f, 0f, 0.979642f), rig.Local.Rotation, kRotation, "Rotation");
        }

        [TestCase(UpMode.WorldY, -0.118905f, 0.467547f, 0.063636f, 0.87362f)] // 214, 0
        [TestCase(UpMode.NodeRotation, -0.180853f, 0.447248f, -0.054724f, 0.874223f)] // 313, 0
        [TestCase(UpMode.None, -0.152558f, 0.457673f, 0f, 0.875934f)] // 315, 0
        public void AimUp(UpMode mode, float x, float y, float z, float w)
        {
            using var rig = new ConstraintRig(ConstraintKind.Aim, A);
            rig.Constraint.Settings.UpMode = mode;
            rig.Constraint.Settings.UpVector = new float3(1f, 0.5f, 0f);
            rig.Constraint.UpNode = rig.Description.Nodes.Count;
            rig.Description.Nodes.Add(new NodeDescription { Rest = Turned(0f, 0f, 40f) });
            PoseAssert.Near(new quaternion(x, y, z, w), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 223, 0
        public void AimSourceWeights()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Aim, A, B).WithSourceWeights(0.25f, 0.75f);
            PoseAssert.Near(new quaternion(-0.480063f, -0.231458f, -0.13297f, 0.835635f), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 216, 0
        public void AimNegativeWeight()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Aim, A).WithParent(H).WithTarget(At(0.05f, 0.1f, 0f)).WithWeight(-0.5f);
            rig.Constraint.Settings.Rest.Rotation = ConstraintMath.FromEuler(math.radians(kRestDegrees));
            PoseAssert.Near(new quaternion(0.222151f, 0.040012f, 0.291557f, 0.929539f), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 421, 150
        public void AimStraightUp()
        {
            using var rig = new ConstraintRig(ConstraintKind.Aim, At(0f, 0.4f, 0f));
            PoseAssert.Near(new quaternion(-0.707107f, 0f, 0f, 0.707107f), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 1127, 150
        public void LookAtStraightUpHasNoRoll()
        {
            using var rig = new ConstraintRig(ConstraintKind.LookAt, At(0f, 0.57f, 0f));
            rig.Constraint.Settings.RollRadians = math.radians(93f);
            PoseAssert.Near(new quaternion(-0.707107f, 0f, 0f, 0.707107f), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        [Test] // 434, 0
        public void AimWithoutItsUpNode()
        {
            using var rig = new ConstraintRig(ConstraintKind.Aim, A);
            rig.Constraint.Settings.UpMode = UpMode.TowardNode;
            PoseAssert.Near(new quaternion(-0.152558f, 0.457673f, 0f, 0.875934f), rig.Run().Local.Rotation, kRotation, "Rotation");
        }

        // mixed-048, with the sources standing still. Each target follows a source and the other target. Which of them comes first in
        // the hierarchy doesn't matter, only the order of the constraints.
        [Test]
        public void TwoInALoop([Values] bool lowerFirst)
        {
            using var rig = new ConstraintRig(ConstraintKind.Position, A, B);
            rig.Description.Nodes.Add(new NodeDescription { Parent = Parent });
            int last = rig.Description.Nodes.Count - 1;
            int first = lowerFirst ? last : Target;
            int second = lowerFirst ? Target : last;
            rig.Description.Nodes[first].Rest = At(0.05f, 0.1f, 0f);
            rig.Description.Nodes[second].Rest = At(0.1f, 0.2f, -0.1f);
            rig.Description.Constraints.Clear();
            AddHalfway(0, first, FirstSource, second);
            AddHalfway(1, second, FirstSource + 1, first);

            rig.Run();
            PoseAssert.Near(new float3(0.2f, 0.15f, 0.05f), rig.Scene.GetOutputLocal(first).Position, kPosition, "First target");
            PoseAssert.Near(new float3(0f, 0.225f, 0.075f), rig.Scene.GetOutputLocal(second).Position, kPosition, "Second target");
            rig.Run();
            PoseAssert.Near(new float3(0.15f, 0.1625f, 0.1375f), rig.Scene.GetOutputLocal(first).Position, kPosition, "First target in the next frame");

            void AddHalfway(int order, int target, int a, int b)
            {
                var constraint = new ConstraintDescription { Kind = ConstraintKind.Position, Target = target, Order = order };
                constraint.Sources.Add(new SourceDescription(a, 0.5f));
                constraint.Sources.Add(new SourceDescription(b, 0.5f));
                rig.Description.Constraints.Add(constraint);
            }
        }

        [Test] // 327, 0 and 332, 0
        public void LookAtRoll()
        {
            using var plain = new ConstraintRig(ConstraintKind.LookAt, A);
            plain.Constraint.Settings.RollRadians = math.radians(20f);
            PoseAssert.Near(new quaternion(-0.198287f, 0.439796f, -0.089033f, 0.871398f), plain.Run().Local.Rotation, kRotation, "Roll");

            using var withNode = new ConstraintRig(ConstraintKind.LookAt, A);
            withNode.Constraint.Settings.RollRadians = math.radians(30f);
            withNode.Constraint.Settings.UpMode = UpMode.TowardNode;
            withNode.Constraint.UpNode = withNode.Description.Nodes.Count;
            withNode.Description.Nodes.Add(new NodeDescription { Rest = At(0.2f, 0.6f, -0.3f) });
            PoseAssert.Near(new quaternion(-0.342572f, 0.339681f, -0.395047f, 0.781793f), withNode.Run().Local.Rotation, kRotation, "Up node");
        }

        [Test] // 283, 0
        public void LookAtOffset()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.LookAt, A).WithParent(H);
            rig.Constraint.Settings.Offset.Rotation = Degrees(30f, 40f, 50f);
            PoseAssert.Near(new quaternion(-0.034538f, 0.500659f, -0.190671f, 0.843678f), rig.Run().Local.Rotation, kRotation, "Rotation");
        }
    }
}
