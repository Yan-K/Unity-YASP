using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // Limits through a whole simulation. The bones point along X.
    public class ChainLimitsSceneTests
    {
        private const float kStep = ChainScene.kStep;

        private static readonly LimitKind[] kKinds = { LimitKind.Cone, LimitKind.Hinge, LimitKind.Polar };

        private static readonly float3[] kScales =
        {
            1f, new float3(1f, 3f, 0.5f), new float3(-1f, 1f, 1f), new float3(1f, -2f, 1f), new float3(-2f, 1f, -0.3f), new float3(-1f, -1f, -1f)
        };

        // Whatever the scale is, a bone that only follows its rest pose must not be moved by its limit.
        [Test]
        public void ScaledParentsDoNotMoveTheRestPose([ValueSource(nameof(kKinds))] LimitKind kind, [ValueSource(nameof(kScales))] float3 scale)
        {
            using ChainScene free = Scene(LimitSettings.FromDegrees(LimitKind.None, 0f, 0f, 0f)), limited = Scene(LimitSettings.FromDegrees(kind, 15f, 15f, 0f));
            var parent = new LocalPose(0f, quaternion.EulerXYZ(0.2f, -0.5f, 0.9f), scale);
            for (int frame = 0; frame < 120; frame++)
            {
                free.Frame(kStep, parent);
                limited.Frame(kStep, parent);
            }
            Assert.IsTrue(limited.IsFinite);
            for (int bone = 0; bone < 3; bone++) PoseAssert.Near(free.Bone(bone), limited.Bone(bone), 1e-5f, $"Bone {bone}");
        }

        // limits.md, A2: the angle is right for the joint, and not in the world.
        [Test]
        public void LimitsAreSkewedWithTheirParent([ValueSource(nameof(kScales))] float3 scale)
        {
            using var scene = new ChainScene(1, new JointSettings { ReturnStrength = 0.4f, Gravity = 0.9f, Limit = LimitSettings.FromDegrees(LimitKind.Cone, 20f, 0f, 0f) });
            // Flat enough to turn the bone as far as it can.
            scene.Frames(200, kStep, new LocalPose(0f, quaternion.RotateZ(0.3f), scale));
            float3 local = math.rotate(scene.Scene.GetOutputLocal(1).Rotation, new float3(1f, 0f, 0f));
            Assert.AreEqual(20f, math.degrees(math.acos(local.x)), 1e-2f);
            PoseAssert.Near(0.1f * math.rotate(quaternion.RotateZ(0.3f), scale * local), scene.Bone(0), 1e-6f, "Bone");
        }

        // The target is exactly on the other side of the middle, and Return is high enough to get there in one step.
        [Test]
        public void BonesPulledToTheOtherSideStandStill(
            [ValueSource(nameof(kKinds))] LimitKind kind, [Values(0f, 45f, 120f)] float angle, [Values(1f, 0.9f, 0.2f)] float returnStrength, [Values(60, 90)] int rate)
        {
            var settings = new JointSettings { ReturnStrength = returnStrength, Gravity = 1f, Limit = LimitSettings.FromDegrees(kind, angle, angle, 0f) };
            using var scene = new ChainScene(3, settings);
            // Away from the origin the rounding errors are larger. The bones point up.
            var parent = new LocalPose(new float3(0.7f, 1.3f, -0.4f), quaternion.RotateZ(math.radians(90f)), 1f);
            scene.Frames(rate * 4, 1f / rate, parent);
            var before = new float3[3];
            for (int bone = 0; bone < 3; bone++) before[bone] = scene.Bone(bone);
            for (int frame = 0; frame < rate; frame++)
            {
                scene.Frame(1f / rate, parent);
                Assert.IsTrue(scene.IsFinite);
                for (int bone = 0; bone < 3; bone++) PoseAssert.Near(before[bone], scene.Bone(bone), 2e-4f, $"Bone {bone} in frame {frame}");
            }
        }

        // The same while the parent moves, so that every step has other rounding errors. They are large for a bone of 2 cm. With the limit
        // turned around, the rest pose is what is exactly opposite.
        [Test]
        public void BonesPulledToTheOtherSideDoNotJumpWhileTheyMove([ValueSource(nameof(kKinds))] LimitKind kind)
        {
            var settings = new JointSettings { ReturnStrength = 1f, Limit = LimitSettings.FromDegrees(kind, 45f, 45f, new float3(180f, 0f, 0f)) };
            using var scene = new ChainScene(1, settings);
            quaternion turned = quaternion.EulerXYZ(0.4f, 1.1f, -0.7f);
            float3 before = 0f;
            for (int frame = 0; frame < 300; frame++)
            {
                scene.Frame(kStep, new LocalPose(new float3(0.7f + 0.0013f * frame, 1.3f, -0.4f), turned, 0.2f));
                float3 bone = scene.Bone(0) / 0.02f;
                if (frame > 0) PoseAssert.Near(before, bone, 1e-3f, $"Frame {frame}");
                before = bone;
            }
        }

        // The limit holds the bones back from where gravity pulls them. Nothing moves any more, so nothing may go on swinging, whatever Sway is.
        // By limits.md, A6, they would.
        [Test]
        public void HighSwayStillComesToRestAtTheLimit(
            [ValueSource(nameof(kKinds))] LimitKind kind, [Values(0f, 75f)] float up, [Values(0.4f, 0.8f)] float returnStrength, [Values(0.8f, 0.95f)] float sway,
            [Values(1f, 1.5f)] float scale)
        {
            var settings = new JointSettings { ReturnStrength = returnStrength, Bounce = sway, Gravity = 0.8f, Limit = LimitSettings.FromDegrees(kind, 60f, 20f, 0f) };
            using var scene = new ChainScene(2, settings);
            for (int frame = 0; frame < 60; frame++) scene.Frame(kStep, Parent(0.01f * (60 - frame)));
            scene.Frames(1200, kStep, Parent(0f));
            LocalPose[] before = scene.Shown();
            for (int frame = 0; frame < 60; frame++)
            {
                scene.Frame(kStep, Parent(0f));
                LocalPose[] shown = scene.Shown();
                for (int node = 1; node < shown.Length; node++) PoseAssert.Near(before[node].Rotation, shown[node].Rotation, 1e-3f, $"Frame {frame}, node {node}");
            }

            // Turned a bit, so that nothing is symmetric.
            LocalPose Parent(float turn) => new LocalPose(0f, quaternion.EulerXYZ(0.3f + turn, turn, math.radians(up)), new float3(1f, scale, 1f));
        }

        // A1: the pose between two steps is limited too.
        [Test]
        public void PreviewsStayInsideTheLimit([Values(60, 72, 90, 144)] int rate)
        {
            var settings = new JointSettings { ReturnStrength = 0.4f, Bounce = 0.6f, Gravity = 0.9f, Limit = LimitSettings.FromDegrees(LimitKind.Cone, 20f, 0f, 0f) };
            using var scene = new ChainScene(1, settings);
            for (int frame = 0; frame < rate * 2; frame++)
            {
                scene.Frame(1f / rate, LocalPose.Identity);
                Assert.GreaterOrEqual(scene.Angle(0), -20.001f, $"Frame {frame}");
            }
            Assert.AreEqual(-20f, scene.Angle(0), 1e-3f);
        }

        private static ChainScene Scene(LimitSettings limit) => new ChainScene(3, new JointSettings { ReturnStrength = 0.3f, Bounce = 0.4f, Limit = limit });
    }
}
