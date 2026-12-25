using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // A paused chain keeps the pose that it was shown in, and goes on from there without any speed. Four bones of 0.1 m go along X from
    // zero, gravity pulls them down, and the parent swings.
    public class ChainPauseTests
    {
        private const float kStep = ChainScene.kStep;

        private static readonly JointSettings kSwinging = new JointSettings { ReturnStrength = 0.1f, Bounce = 0.7f, Gravity = 0.5f };

        [Test]
        public void ItKeepsItsLocalPose()
        {
            using var scene = new ChainScene(4, kSwinging);
            for (int i = 0; i < 20; i++) scene.Frame(kStep, Parent(i));
            LocalPose[] shown = scene.Shown();
            scene.Scene.SetChainPaused(0, true);
            for (int i = 20; i < 40; i++)
            {
                scene.Frame(kStep, Parent(i));
                LocalPose[] now = scene.Shown();
                for (int node = 1; node < 6; node++) Assert.AreEqual(shown[node], now[node], $"Frame {i}, node {node}");
                PoseAssert.Near(Parent(i).Position, scene.Position(0), 1e-6f, "The parent moves.");
            }
        }

        // Wherever the parent has gone meanwhile. Without Return and gravity, nothing changes the shape once the speed is gone.
        [Test]
        public void ItGoesOnWithItsShapeAndWithoutSpeed()
        {
            using var scene = new ChainScene(4, kSwinging);
            for (int i = 0; i < 20; i++) scene.Frame(kStep, Parent(i));
            float3 before = scene.Bone(3);
            scene.Frame(kStep, Parent(20));
            float swinging = Angle(before, scene.Bone(3));
            Assert.Greater(swinging, 1f);
            var joints = new JointSettings[5];
            for (int i = 0; i < joints.Length; i++) joints[i] = new JointSettings { Bounce = 0.95f };
            scene.Scene.Block.SetChainMotion(0, new ChainMotion { Joints = joints });
            scene.Scene.SetChainPaused(0, true);
            scene.Frame(kStep, Parent(21));
            LocalPose[] shown = scene.Shown();
            scene.Frames(10, kStep, new LocalPose(new float3(5f, 1f, 2f), quaternion.RotateY(2f), 1f));
            scene.Scene.SetChainPaused(0, false);
            scene.Frame(kStep, new LocalPose(new float3(5f, 1f, 2f), quaternion.RotateY(2f), 1f));
            LocalPose[] now = scene.Shown();
            for (int node = 2; node < 5; node++)
                Assert.Less(math.degrees(Angle(shown[node].Rotation, now[node].Rotation)), 0.01f, $"Node {node}");
            scene.Frames(10, kStep, new LocalPose(new float3(5f, 1f, 2f), quaternion.RotateY(2f), 1f));
            for (int node = 2; node < 5; node++)
                Assert.Less(math.degrees(Angle(shown[node].Rotation, scene.Scene.GetOutputLocal(node).Rotation)), 0.01f, $"Later, node {node}");
        }

        // It is still switched on. One that starts while it is paused shows its input pose.
        [Test]
        public void ItCanStartPaused()
        {
            using var scene = new ChainScene(4, kSwinging);
            LocalPose[] input = scene.Shown();
            scene.Scene.SetChainPaused(0, true);
            scene.Frames(3, kStep, Parent(0));
            Assert.AreEqual(ClockState.Paused, scene.Data.Clocks[0].State);
            Assert.IsTrue(scene.Data.Chains[0].Active);
            LocalPose[] shown = scene.Shown();
            for (int node = 2; node < 6; node++) Assert.AreEqual(input[node], shown[node], $"Node {node}");
            scene.Scene.SetChainPaused(0, false);
            scene.Frames(10, kStep, Parent(0));
            Assert.AreEqual(ClockState.Running, scene.Data.Clocks[0].State);
            Assert.Greater(math.distance(scene.Bone(3), new float3(0.1f, 0f, 0f)), 1e-3f, "Gravity pulls it.");
        }

        // Coming along with a new parent is part of going on.
        [Test]
        public void ANewRootParentWaitsToo()
        {
            using var scene = new ChainScene(4, kSwinging);
            scene.Frames(3, kStep, Parent(0));
            scene.Scene.SetChainPaused(0, true);
            scene.Frame(kStep, Parent(1));
            ChainClock clock = scene.Data.Clocks[0];
            clock.ChangeRoot();
            Assert.AreEqual(ClockState.Paused, clock.State);
        }

        // It keeps the swing that it was shown with, wherever it goes. A root that never moves by itself waits in its place.
        [Test]
        public void ARootThatMovesStillGoesToItsPlace([Values] bool moves)
        {
            using var scene = new ChainScene(4, kSwinging);
            scene.Scene.Block.SetRootMoves(0, moves);
            NativeArray<LocalPose> rest = scene.Data.RestLocal;
            for (int i = 0; i < 20; i++) scene.Frame(kStep, Parent(i));
            LocalPose[] shown = scene.Shown();
            scene.Scene.SetChainPaused(0, true);
            for (int i = 0; i < 10; i++)
            {
                var turn = quaternion.RotateZ(0.1f * i);
                rest[1] = new LocalPose(new float3(0f, 0.2f * i, 0f), turn, 1f);
                scene.Frame(kStep, Parent(20));
                LocalPose[] now = scene.Shown();
                if (moves)
                {
                    PoseAssert.Near(new float3(0f, 0.2f * i, 0f), now[1].Position, 1e-6f, $"Frame {i}");
                    Assert.Less(math.degrees(Angle(math.mul(turn, shown[1].Rotation), now[1].Rotation)), 0.05f, $"Frame {i}");
                }
                else Assert.AreEqual(shown[1], now[1], $"Frame {i}");
                for (int node = 2; node < 6; node++) Assert.AreEqual(shown[node], now[node], $"Frame {i}, node {node}");
            }
        }

        private static LocalPose Parent(int frame) => new LocalPose(new float3(0.3f * math.sin(0.4f * frame), 0f, 0f), quaternion.RotateX(0.2f * math.sin(0.3f * frame)), 1f);

        private static float Angle(float3 a, float3 b) => math.degrees(math.acos(math.clamp(math.dot(math.normalize(a), math.normalize(b)), -1f, 1f)));

        private static float Angle(quaternion a, quaternion b) => 2f * math.acos(math.min(1f, math.abs(math.dot(a.value, b.value))));
    }
}
