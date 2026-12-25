using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // Chains that keep the shape that a hand has left them in. Unless something else is said, four bones of 0.1 m go along X from zero, and the
    // hand holds the last joint, node 5.
    public class ChainPoseTests
    {
        private const float kStep = ChainScene.kStep;
        private const int kTip = 5;

        private static readonly JointSettings kSagging = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.5f, Gravity = 0.6f };
        private static readonly float3 kHand = new float3(0.22f, 0.2f, 0.1f);

        private static float3[] Directions(ChainScene scene) => Enumerable.Range(0, 4).Select(bone => math.normalize(scene.Bone(bone))).ToArray();

        private static float Degrees(float3 a, float3 b) => math.degrees(math.acos(math.clamp(math.dot(math.normalize(a), math.normalize(b)), -1f, 1f)));

        private static float MostDegrees(float3[] a, float3[] b) => a.Zip(b, Degrees).Max();

        private static float3[] Places(ChainScene scene) => Enumerable.Range(0, kTip + 1).Select(scene.Position).ToArray();

        private static float LargestMove(float3[] from, float3[] to) => from.Zip(to, (a, b) => math.distance(a, b)).Max();

        // Held long enough to come to rest there.
        private static ChainScene Posed(JointSettings settings, int rate = 60, bool advanced = false)
        {
            var scene = new ChainScene(4, settings, advanced);
            scene.Scene.Grab(0, kTip, kHand);
            scene.Frames(2 * rate, 1f / rate, LocalPose.Identity);
            Assert.IsTrue(scene.Scene.ReleaseAndPose(0, kTip));
            return scene;
        }

        [Test]
        public void APoseKeepsItsShape([Values] bool advanced)
        {
            JointSettings settings = kSagging;
            using var scene = Posed(settings, advanced: advanced);
            float3[] posed = Directions(scene);
            Assert.IsTrue(scene.Scene.IsPosed(0));
            Assert.IsFalse(scene.Scene.IsGrabbed(0));
            scene.Frames(300, kStep, LocalPose.Identity);
            Assert.Less(MostDegrees(posed, Directions(scene)), 1f, "Gravity doesn't pull posed bones");

            // Without the pose they sag.
            using var released = new ChainScene(4, settings, advanced);
            released.Scene.Grab(0, kTip, kHand);
            released.Frames(120, kStep, LocalPose.Identity);
            released.Scene.Release(0, kTip);
            released.Frames(300, kStep, LocalPose.Identity);
            Assert.Greater(MostDegrees(posed, Directions(released)), 20f);
        }

        [Test]
        public void PosedBonesHaveNoGravity()
        {
            var settings = new JointSettings { ReturnStrength = 0.3f, Gravity = 0.8f };
            using var posed = new ChainScene(4, settings);
            using var free = new ChainScene(4, settings);
            for (int node = 1; node < kTip; node++) posed.Scene.SetPose(0, node, quaternion.identity);
            posed.Frames(300, kStep, LocalPose.Identity);
            free.Frames(300, kStep, LocalPose.Identity);
            for (int bone = 0; bone < 4; bone++) Assert.AreEqual(0f, posed.Angle(bone), 0.01f, $"Bone {bone}");
            Assert.Less(free.Angle(3), -30f);
        }

        // The limit stays around the input pose. Around the pose, every new one could go a little further.
        [Test]
        public void PosingAgainAndAgainStaysWithinTheLimit([Values(LimitKind.Cone, LimitKind.Hinge)] LimitKind kind)
        {
            const float limit = 30f;
            JointSettings settings = kSagging;
            settings.Limit = LimitSettings.FromDegrees(kind, limit, limit, float3.zero);
            using var scene = new ChainScene(4, settings);
            float most = 0f;
            for (int time = 0; time < 20; time++)
            {
                scene.Scene.Grab(0, kTip, new float3(0f, 0.4f, 0f));
                for (int i = 0; i < 40; i++)
                {
                    scene.Frame(kStep, LocalPose.Identity);
                    for (int node = 1; node < kTip; node++)
                        most = math.max(most, Degrees(math.rotate(scene.Scene.GetOutputLocal(node).Rotation, math.right()), math.right()));
                }
                Assert.IsTrue(scene.Scene.ReleaseAndPose(0, kTip));
                scene.Frames(20, kStep, LocalPose.Identity);
            }
            Assert.Less(most, limit + 0.1f);
            Assert.Greater(most, limit - 1f, "The hand has pulled them to the limit");
        }

        // They swing back like after any other change, and end where they would have been without a pose.
        [Test]
        public void ClearingAPoseSwingsBack([Values] bool advanced)
        {
            JointSettings settings = kSagging;
            using var scene = Posed(settings, advanced: advanced);
            scene.Frames(120, kStep, LocalPose.Identity);
            scene.Scene.ClearPose(0);
            Assert.IsFalse(scene.Scene.IsPosed(0));
            Assert.IsFalse(scene.Scene.TryGetPose(0, 1, out quaternion none));
            Assert.AreEqual(quaternion.identity, none);
            // Starting again from the rest pose would be a jump of about 0.3 m.
            float3[] last = Places(scene);
            for (int i = 0; i < 10; i++)
            {
                scene.Frame(kStep, LocalPose.Identity);
                Assert.Less(LargestMove(last, Places(scene)), 0.08f, $"Frame {i}");
                last = Places(scene);
            }
            scene.Frames(900, kStep, LocalPose.Identity);

            using var never = new ChainScene(4, settings, advanced);
            never.Frames(1030, kStep, LocalPose.Identity);
            Assert.Less(LargestMove(Places(never), Places(scene)), 1e-3f);
        }

        // As a chain that is switched on again takes the pose that it is shown in as its rest pose (events.md, E2), the pose comes out of that.
        // Otherwise it would count twice.
        [Test]
        public void SwitchingOffAndOnKeepsTheShape([Values] bool takesRestPose)
        {
            using var scene = Posed(kSagging);
            scene.Frames(300, kStep, LocalPose.Identity);
            float3[] posed = Directions(scene);
            float most = 0f;
            for (int time = 0; time < 10; time++)
            {
                LocalPose[] shown = scene.Shown();
                scene.Scene.Block.SetChainActive(0, false);
                scene.Frames(3, kStep, LocalPose.Identity);
                if (takesRestPose)
                    for (int node = 1; node <= kTip; node++) scene.Scene.Block.SetRestLocal(scene.Scene.Block.NodeIndex(node), scene.Scene.WithoutPose(node, shown[node]));
                scene.Scene.Block.SetChainActive(0, true);
                for (int i = 0; i < 30; i++)
                {
                    scene.Frame(kStep, LocalPose.Identity);
                    most = math.max(most, MostDegrees(posed, Directions(scene)));
                }
            }
            Assert.Less(most, 0.5f);
        }

        // What a chain does with Reset On Disable: the pose goes away with everything else.
        [Test]
        public void AResetChainForgetsThePose()
        {
            using var scene = Posed(kSagging);
            scene.Frames(60, kStep, LocalPose.Identity);
            scene.Scene.Block.SetChainActive(0, false);
            scene.Scene.ClearPose(0);
            scene.Scene.Block.SetChainActive(0, true);
            using var fresh = new ChainScene(4, kSagging);
            for (int i = 0; i < 10; i++)
            {
                scene.Frame(kStep, LocalPose.Identity);
                fresh.Frame(kStep, LocalPose.Identity);
                Assert.Less(LargestMove(Places(fresh), Places(scene)), 1e-5f, $"Frame {i} starts again from the rest pose");
            }
        }

        // For example to send it to another computer. A chain that starts with it starts in it.
        [Test]
        public void APoseCanBeTakenOutAndPutBack()
        {
            using var scene = Posed(kSagging);
            scene.Frames(300, kStep, LocalPose.Identity);
            float3[] posed = Directions(scene);

            using var other = new ChainScene(4, kSagging);
            for (int node = 1; node <= kTip; node++)
            {
                Assert.AreEqual(node < kTip, scene.Scene.TryGetPose(0, node, out quaternion pose), $"Node {node}");
                if (node < kTip) other.Scene.SetPose(0, node, pose);
            }
            other.Frame(kStep, LocalPose.Identity);
            Assert.Less(MostDegrees(posed, Directions(other)), 0.5f, "In the first frame");
            other.Frames(300, kStep, LocalPose.Identity);
            Assert.Less(MostDegrees(posed, Directions(other)), 0.5f);
        }

        [Test]
        public void ATwistAroundTheBoneIsLeftOut()
        {
            using var scene = new ChainScene(4, kSagging);
            scene.Scene.SetPose(0, 2, math.mul(quaternion.RotateZ(0.5f), quaternion.RotateX(0.8f)));
            Assert.IsTrue(scene.Scene.TryGetPose(0, 2, out quaternion pose));
            PoseAssert.Near(quaternion.RotateZ(0.5f), pose, 1e-5f, "Only the swing");
            scene.Scene.SetPose(0, 3, quaternion.RotateX(0.8f));
            Assert.IsTrue(scene.Scene.TryGetPose(0, 3, out pose), "Still posed, only without gravity");
            PoseAssert.Near(quaternion.identity, pose, 1e-5f, "Only the twist");
            Assert.Throws<System.ArgumentException>(() => scene.Scene.SetPose(0, 1, default));
            Assert.Throws<System.ArgumentException>(() => scene.Scene.SetPose(0, 1, new quaternion(float.NaN, 0f, 0f, 1f)));
        }

        // Below the hand, the bones hang as before.
        [Test]
        public void OnlyTheBonesUpToTheHandArePosed()
        {
            using var scene = new ChainScene(4, kSagging);
            Assert.IsFalse(scene.Scene.ReleaseAndPose(0, 3), "Nothing holds it");
            scene.Scene.Grab(0, 3, new float3(0.1f, 0.15f, 0f));
            scene.Frames(120, kStep, LocalPose.Identity);
            Assert.IsTrue(scene.Scene.ReleaseAndPose(0, 3));
            Assert.IsFalse(scene.Scene.ReleaseAndPose(0, 3), "Already let go");
            for (int node = 1; node <= kTip; node++) Assert.AreEqual(node < 3, scene.Scene.TryGetPose(0, node, out _), $"Node {node}");
            scene.Frames(300, kStep, LocalPose.Identity);
            Assert.Less(scene.Angle(3), -30f, "The last bone sags");
        }

        // Another hand can still hold it, and a hand that holds it again doesn't take the pose away.
        [Test]
        public void APosedChainCanBeGrabbedAgain()
        {
            using var scene = Posed(kSagging);
            scene.Frames(120, kStep, LocalPose.Identity);
            float3[] posed = Directions(scene);
            scene.Scene.Grab(0, kTip, new float3(0.2f, -0.25f, -0.1f));
            scene.Frames(120, kStep, LocalPose.Identity);
            Assert.Greater(MostDegrees(posed, Directions(scene)), 20f, "It goes to the hand");
            scene.Scene.Release(0, kTip);
            scene.Frames(600, kStep, LocalPose.Identity);
            Assert.Less(MostDegrees(posed, Directions(scene)), 1f, "It goes back to the pose");
        }

        [Test]
        public void ABlockThatTakesOverKeepsThePose()
        {
            using var scene = Posed(kSagging);
            scene.Frames(120, kStep, LocalPose.Identity);
            float3[] posed = Directions(scene);
            SimBlock old = scene.Scene.Block;
            using var block = new SimBlock(ChainScene.Line(4, kSagging), new float3(3f, 2f, 1f));
            var sameNode = new int[block.NodeCount];
            for (int i = 0; i < block.NodeCount; i++) sameNode[block.NodeIndex(i)] = old.NodeIndex(i);
            block.ContinueFrom(old, sameNode);
            block.ContinueChain(0, old, 0, sameNode);
            for (int node = 1; node <= kTip; node++)
            {
                Assert.AreEqual(old.TryGetPose(0, old.NodeIndex(node), out quaternion expected), block.TryGetPose(0, block.NodeIndex(node), out quaternion actual));
                Assert.AreEqual(expected, actual, $"Node {node}");
            }
            for (int i = 0; i < 300; i++) block.Run(kStep);
            float3 Place(int node) => block.GetOutputWorld(block.NodeIndex(node)).Position;
            float3[] now = Enumerable.Range(0, 4).Select(bone => Place(bone + 2) - Place(bone + 1)).ToArray();
            Assert.Less(MostDegrees(posed, now), 1f);
        }

        // A state from before the pose has none, so restoring it takes the pose away. The same for hands.
        [Test]
        public void StatesHaveThePosesAndHandsOfTheirTime()
        {
            using var scene = new ChainScene(4, kSagging);
            scene.Frames(10, kStep, LocalPose.Identity);
            var before = new SimState();
            scene.Scene.Save(before);
            scene.Scene.Grab(0, kTip, kHand);
            scene.Frames(60, kStep, LocalPose.Identity);
            var held = new SimState();
            scene.Scene.Save(held);
            scene.Scene.ReleaseAndPose(0, kTip);
            scene.Frames(10, kStep, LocalPose.Identity);
            var posed = new SimState();
            scene.Scene.Save(posed);
            Assert.IsTrue(scene.Scene.TryGetPose(0, 2, out quaternion pose));

            scene.Scene.Restore(before);
            Assert.IsFalse(scene.Scene.IsPosed(0));
            Assert.IsFalse(scene.Scene.IsGrabbed(0));
            scene.Scene.Restore(held);
            Assert.IsFalse(scene.Scene.IsPosed(0));
            Assert.IsTrue(scene.Scene.IsGrabbed(0));

            using var other = new ChainScene(4, kSagging);
            other.Scene.Restore(posed);
            Assert.IsTrue(other.Scene.TryGetPose(0, 2, out quaternion restored));
            Assert.AreEqual(pose, restored);
            Assert.IsFalse(other.Scene.IsGrabbed(0));
        }

        [Test]
        public void APoseIsTheSameAtEveryFrameRate()
        {
            float3[] Run(int rate)
            {
                using ChainScene scene = Posed(kSagging, rate);
                scene.Frames(3 * rate, 1f / rate, LocalPose.Identity);
                return Directions(scene);
            }
            float3[] expected = Run(60);
            foreach (int rate in new[] { 30, 144 }) Assert.Less(MostDegrees(expected, Run(rate)), 0.5f, $"{rate} fps");
        }

        // Grabs and poses need memory for every joint, but only from the first time that something in the block uses them.
        [Test]
        public void NothingIsKeptForHandsAndPosesUntilTheyAreUsed()
        {
            using var scene = new ChainScene(4, kSagging);
            scene.Frames(3, kStep, LocalPose.Identity);
            Assert.AreEqual(0, scene.Data.Grabs.Length);
            Assert.AreEqual(0, scene.Data.GrabbedJoints.Length);
            Assert.AreEqual(0, scene.Data.Poses.Length);
            var state = new SimState();
            scene.Scene.Save(state);
            int size = state.SizeInBytes;

            scene.Scene.SetPose(0, 2, quaternion.RotateZ(0.2f));
            Assert.AreEqual(5, scene.Data.Poses.Length);
            Assert.AreEqual(0, scene.Data.Grabs.Length);
            scene.Scene.Grab(0, kTip, kHand);
            Assert.AreEqual(5, scene.Data.Grabs.Length);
            Assert.AreEqual(5, scene.Data.GrabbedJoints.Length);
            scene.Scene.Save(state);
            Assert.AreEqual(size + 5 * (16 + Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<JointGrab>()), state.SizeInBytes);
        }
    }
}
