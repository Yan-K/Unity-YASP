using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // Settle runs a chain where it is before a frame. Four bones of 0.1 m go along X from zero, and gravity pulls them down.
    public class ChainSettleTests
    {
        private const float kStep = ChainScene.kStep;

        private static readonly JointSettings kHanging = new JointSettings { ReturnStrength = 0.1f, Bounce = 0.6f, Gravity = 0.8f, Wind = 1f };

        private static readonly LocalPose kParent = new LocalPose(new float3(0.3f, -0.2f, 0.1f), quaternion.RotateY(0.4f), 1f);

        // A second of steps comes first, so the frame shows what the 61st frame would have shown.
        [Test]
        public void ItIsLikeRunningThatLongBefore([Values] bool allChains)
        {
            using var settled = new ChainScene(4, kHanging);
            using var running = new ChainScene(4, kHanging);
            if (allChains) settled.Scene.Settle(1f);
            else settled.Scene.Settle(0, 1f);
            settled.Frame(kStep, kParent);
            running.Frames(61, kStep, kParent);
            AssertSame(running, settled);
            Assert.Less(running.Position(5).y, -0.1f, "The bones hang down.");
        }

        [Test]
        public void TheLongestCounts([Values] bool longestFirst)
        {
            using var once = new ChainScene(4, kHanging);
            using var twice = new ChainScene(4, kHanging);
            once.Scene.Settle(0, 1f);
            twice.Scene.Settle(0, longestFirst ? 1f : 0.5f);
            twice.Scene.Settle(0, longestFirst ? 0.5f : 1f);
            once.Frame(kStep, kParent);
            twice.Frame(kStep, kParent);
            AssertSame(once, twice);

            // Only once.
            once.Frame(kStep, kParent);
            twice.Frame(kStep, kParent);
            AssertSame(once, twice);
            using var running = new ChainScene(4, kHanging);
            running.Frames(62, kStep, kParent);
            AssertSame(running, once);
        }

        // Also when the restart is asked for after it. It starts from the input pose, so the swing from before is gone.
        [Test]
        public void AfterARestartItStartsFromTheInputPose([Values] bool restartFirst)
        {
            using var settled = new ChainScene(4, kHanging);
            for (int i = 0; i < 30; i++) settled.Frame(kStep, new float3(math.sin(0.3f * i), 0f, 0f), quaternion.RotateX(0.1f * i));
            if (restartFirst) settled.Scene.Block.RestartChain(0);
            settled.Scene.Settle(0, 0.5f);
            if (!restartFirst) settled.Scene.Block.RestartChain(0);
            settled.Frame(kStep, kParent);

            using var fresh = new ChainScene(4, kHanging);
            fresh.Scene.Settle(0, 0.5f);
            fresh.Frame(kStep, kParent);
            AssertSame(fresh, settled);
        }

        // It goes on from there: nothing swings because of where the parent or the animation was before, also in a frame of several steps.
        [Test]
        public void ItCountsAsHavingBeenThereAllAlong([Values("Parent", "Animation", "Hand")] string what)
        {
            float Swing(bool settles)
            {
                using var scene = new ChainScene(4, kHanging);
                var joints = new JointSettings[5];
                for (int i = 0; i < joints.Length; i++) joints[i] = kHanging;
                scene.Scene.Block.SetChainMotion(0, new ChainMotion { BonesAreAnimated = true, Joints = joints });
                if (what == "Hand") scene.Scene.Grab(0, 5, new float3(0.3f, -0.1f, 0f));
                scene.Frames(30, kStep, LocalPose.Identity);
                if (settles) scene.Scene.Settle(0, 3f);
                if (what == "Hand") scene.Scene.MoveGrab(0, 5, new float3(0.1f, -0.2f, 0.2f));
                if (what == "Animation") scene.Scene.SetInputLocal(2, new LocalPose(new float3(0.1f, 0f, 0f), quaternion.RotateZ(1.2f), 1f));
                scene.Frame(3f * kStep, what == "Parent" ? kParent : LocalPose.Identity);
                float moved = 0f;
                for (int i = 0; i < 20; i++)
                {
                    float3 before = scene.Position(5);
                    scene.Frame(kStep, what == "Parent" ? kParent : LocalPose.Identity);
                    moved += math.distance(before, scene.Position(5));
                }
                return moved;
            }
            float swing = Swing(false);
            Assert.Greater(swing, 0.05f);
            Assert.Less(Swing(true), 0.1f * swing);
        }

        [Test]
        public void AChainThatIsOffDoesItWhenItIsSwitchedOn()
        {
            using var settled = new ChainScene(4, kHanging);
            settled.Scene.Block.SetChainActive(0, false);
            settled.Scene.Settle(0, 1f);
            settled.Frames(5, kStep, kParent);
            settled.Scene.Block.SetChainActive(0, true);
            settled.Frame(kStep, kParent);
            using var fresh = new ChainScene(4, kHanging);
            fresh.Scene.Settle(0, 1f);
            fresh.Frame(kStep, kParent);
            AssertSame(fresh, settled);
        }

        [Test]
        public void WrongSecondsAreRefused([Values(-1f, float.NaN, float.PositiveInfinity)] float seconds)
        {
            using var scene = new ChainScene(4, kHanging);
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Scene.Settle(0, seconds));
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Scene.Settle(seconds));
            Assert.AreEqual(0f, scene.Data.Clocks[0].Settle);
        }

        private static void AssertSame(ChainScene expected, ChainScene actual)
        {
            for (int node = 1; node < 6; node++) Assert.Less(math.distance(expected.Position(node), actual.Position(node)), 1e-5f, $"Node {node}");
        }
    }
}
