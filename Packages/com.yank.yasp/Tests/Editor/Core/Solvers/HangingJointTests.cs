using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // The rotation that a bone goes back to doesn't have to be the one that its limit is around.
    public class HangingJointTests
    {
        [Test]
        public void TheRestCanBeAnotherRotation()
        {
            using var scene = new ChainScene(1, new JointSettings { ReturnStrength = 0.5f, Limit = LimitSettings.FromDegrees(LimitKind.Cone, 30f, 0f, 0f) });
            scene.Frame(ChainScene.kStep, LocalPose.Identity);
            SimData data = scene.Data;
            SimErrors errors = SimErrors.None;
            ChainStep step = ChainStep.Real(data.Joints[0].Node, WorldPose.Identity, WorldPose.Identity, 1f);
            ChainSolver.HangingJoint hanging = ChainSolver.Hang(data, 0, step, float3.zero, ref errors);
            Assert.AreEqual(hanging.Pose.Rotation, hanging.Rest, "Unless something says otherwise");
            ChainSolver.RestBone same = ChainSolver.FindRest(data, 0, hanging, data.States[0], step);
            PoseAssert.Near(new float3(1f, 0f, 0f), same.Direction, 1e-6f, "Rest direction");

            hanging.Rest = quaternion.RotateZ(0.5f * math.PI);
            ChainSolver.RestBone turned = ChainSolver.FindRest(data, 0, hanging, data.States[0], step);
            PoseAssert.Near(new float3(0f, 1f, 0f), turned.Direction, 1e-6f, "Turned rest direction");
            Assert.AreEqual(same.Length, turned.Length);

            // It snaps to the rest, and the limit stays where it was.
            Assert.AreEqual(hanging.Rest, ChainSolver.Turn(hanging, new float3(1e-5f, 1f, 0f), default, true));
            float3 limited = math.rotate(ChainSolver.Turn(hanging, new float3(0f, 1f, 0f), new JointSettings { Limit = LimitSettings.FromDegrees(LimitKind.Cone, 30f, 0f, 0f) }.Limit, false), math.right());
            Assert.AreEqual(30f, math.degrees(math.acos(math.clamp(limited.x, -1f, 1f))), 1e-3f);
        }
    }
}
