using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    public class ChainSolverTests
    {
        private const float kStep = ChainScene.kStep;

        private static readonly JointSettings kSwinging = new JointSettings { ReturnStrength = 0.1f, Bounce = 0.8f, Stiffness = 0.1f };
        private static readonly JointSettings kEverything = new JointSettings
        {
            ReturnStrength = 0.15f, Bounce = 0.7f, Stiffness = 0.1f, Gravity = 0.3f, GravityFalloff = 0.5f, Steadiness = 0.2f,
            StretchLimit = 0.4f, SquashLimit = 0.3f, StretchResponse = 0.6f
        };

        // chain.md, N6. Only the place and the rotation come from the rest pose.
        [Test]
        public void BonesKeepTheScaleOfTheScene()
        {
            using var scene = new ChainScene(2, new JointSettings { ReturnStrength = 0.2f });
            scene.Scene.SetInputLocal(2, new LocalPose(new float3(5f, 0f, 0f), quaternion.RotateZ(1f), 2f));
            scene.Frame(ChainScene.kStep, LocalPose.Identity);
            Assert.AreEqual(new float3(2f), scene.Scene.GetOutputLocal(2).Scale);
            Assert.AreEqual(0.1f, math.length(scene.Bone(0)), 1e-6f);
            Assert.AreEqual(0.2f, math.length(scene.Bone(1)), 1e-6f);
        }

        [Test]
        public void RestPoseStays([Values] bool advanced)
        {
            SimDescription description = ChainScene.Line(4, kSwinging, advanced);
            var random = new Random(9);
            foreach (NodeDescription node in description.Nodes)
                node.Rest = new LocalPose(random.NextFloat3(-1f, 1f), random.NextQuaternionRotation(), random.NextFloat(0.5f, 2f));
            using var scene = new ChainScene(description);
            LocalPose[] rest = scene.Shown();
            for (int i = 0; i < 100; i++)
            {
                scene.Scene.Advance(random.NextFloat(0f, 0.05f));
                LocalPose[] shown = scene.Shown();
                for (int node = 0; node < rest.Length; node++)
                {
                    Assert.AreEqual(rest[node].Position, shown[node].Position);
                    PoseAssert.Near(rest[node].Rotation, shown[node].Rotation, 3e-7f, $"Frame {i}, node {node}");
                }
            }
            // Only rounding errors, on bones of some meters.
            for (int bone = 0; bone < 4; bone++) Assert.Less(math.length(scene.State(bone).Velocity), 5e-6f);
        }

        // chain.md, N9. The bone doesn't go along an axis of its joint, so the scale of the joint turns it.
        [Test]
        public void RestPoseStaysWithUnevenJoints([Values(LimitKind.None, LimitKind.Cone)] LimitKind limit)
        {
            JointSettings settings = kSwinging;
            settings.Limit = LimitSettings.FromDegrees(limit, 10f, 0f, 0f);
            SimDescription description = ChainScene.Line(2, settings);
            description.Nodes[1].Rest = new LocalPose(0f, quaternion.EulerXYZ(0.4f, 1.1f, -0.7f), new float3(1f, 3f, 0.5f));
            description.Nodes[2].Rest = new LocalPose(new float3(0.1f, 0.1f, 0.1f), quaternion.identity, new float3(0.5f, 1f, 2f));
            description.Nodes[3].Rest.Position = new float3(0.1f, -0.1f, 0.05f);
            using var scene = new ChainScene(description);
            scene.Frames(60, kStep, LocalPose.Identity);
            for (int node = 1; node < 3; node++) PoseAssert.Near(description.Nodes[node].Rest.Rotation, scene.Scene.GetOutputLocal(node).Rotation, 1e-6f, $"Node {node}");
        }

        // The steps get the same input at every frame rate, so the chain is in the same state after the same time.
        [Test]
        public void MotionIsTheSameAtEveryFrameRate([Values] bool advanced, [Values(0f, 0.5f, 1f)] float falloff)
        {
            JointSettings settings = kEverything;
            settings.GravityFalloff = falloff;
            float3[][] expected = States(60);
            foreach (int rate in new[] { 20, 30, 90, 144 })
            {
                float3[][] actual = States(rate);
                for (int second = 0; second < 4; second++)
                    for (int bone = 0; bone < 3; bone++)
                        PoseAssert.Near(expected[second][bone], actual[second][bone], 3e-5f, $"{rate} fps, time {second}, bone {bone}");
            }

            // Four times, half a second apart and in the middle between two steps, so that rounding doesn't matter.
            float3[][] States(int rate)
            {
                using var scene = new ChainScene(3, settings, advanced);
                scene.Frame(0f, LocalPose.Identity);
                var states = new List<float3[]>();
                double time = 0.0;
                for (int i = 0; i < 4; i++)
                {
                    double until = 0.5 * (i + 1) + 0.5 / 60.0;
                    while (time < until - 1e-6)
                    {
                        double next = math.min(until, time + 1.0 / rate);
                        scene.Frame((float)(next - time), new float3(2f, -1f, 0.5f) * (float)next, quaternion.RotateZ(1.5f * (float)next));
                        time = next;
                    }
                    states.Add(Enumerable.Range(0, 3).Select(bone => scene.State(bone).End).ToArray());
                }
                return states.ToArray();
            }
        }

        [Test]
        public void BonesKeepTheirLengthAndComeToRest([Values(1, 5)] int bones, [Values] bool advanced)
        {
            using var scene = new ChainScene(bones, kSwinging, advanced);
            scene.Frame(kStep, LocalPose.Identity);
            var turned = new LocalPose(new float3(0.3f, 0.2f, -0.1f), quaternion.RotateZ(1f), 1f);
            for (int i = 0; i < 1500; i++)
            {
                scene.Frame(1f / 72f, turned);
                for (int bone = 0; bone < bones; bone++) Assert.AreEqual(0.1f, math.length(scene.Bone(bone)), 1e-6f);
                if (i == 5) Assert.Greater(math.degrees(1f) - scene.Angle(0), 1f, "It takes some time.");
            }
            for (int bone = 0; bone < bones; bone++)
            {
                Assert.AreEqual(math.degrees(1f), scene.Angle(bone), 1e-3f);
                Assert.AreEqual(new float3(0.1f, 0f, 0f), scene.Scene.GetOutputLocal(bone + 2).Position, "Nothing stretches.");
            }
            Assert.AreEqual(quaternion.identity, scene.Scene.GetOutputLocal(bones + 1).Rotation, "The last joint has no bone.");
        }

        [Test]
        public void BonesWithoutLengthAreLeftOut()
        {
            SimDescription description = ChainScene.Line(4, kEverything);
            description.Nodes[3].Rest.Position = float3.zero;
            using var scene = new ChainScene(description);
            var turned = new LocalPose(float3.zero, quaternion.RotateZ(1f), 1f);
            for (int i = 0; i < 60; i++)
            {
                scene.Frame(kStep, i < 5 ? LocalPose.Identity : turned);
                Assert.IsTrue(scene.IsFinite);
                Assert.AreEqual(quaternion.identity, scene.Scene.GetOutputLocal(2).Rotation);
                Assert.AreEqual(scene.Position(2), scene.Position(3));
                if (i == 10) Assert.Greater(math.abs(scene.Angle(2) - scene.Angle(0)), 0.5f);
                for (int node = 0; node < 6; node++) Assert.AreEqual(SimErrors.None, scene.Scene.GetErrors(node));
            }
        }

        // The whole world in a mirror: the same motion, with X the other way around.
        [Test]
        public void MirroredParentsGiveMirroredMotion([Values] bool advanced)
        {
            using var scene = new ChainScene(3, kEverything, advanced);
            using var mirrored = new ChainScene(3, kEverything, advanced);
            var mirror = new float3(-1f, 1f, 1f);
            float3 axis = math.normalize(new float3(1f, 2f, 3f));
            for (int i = 0; i < 200; i++)
            {
                float time = i / 72f;
                var position = new float3(math.sin(5f * time), 0.5f * time, math.cos(3f * time));
                quaternion rotation = quaternion.AxisAngle(axis, 4f * math.sin(2f * time));
                scene.Frame(1f / 72f, position, rotation);
                mirrored.Frame(1f / 72f, new LocalPose(position * mirror, new quaternion(rotation.value * new float4(1f, -1f, -1f, 1f)), mirror));
                for (int node = 1; node < 5; node++)
                    PoseAssert.Near(scene.Position(node) * mirror, mirrored.Position(node), 2e-5f, $"Frame {i}, node {node}");
            }
        }

        [Test]
        public void LargerCharactersMoveTheSameWay()
        {
            using var scene = new ChainScene(3, kEverything);
            using var larger = new ChainScene(3, kEverything);
            for (int i = 0; i < 200; i++)
            {
                var position = new float3(math.sin(i * 0.1f), 0f, 0f);
                quaternion rotation = quaternion.RotateZ(math.sin(i * 0.07f));
                scene.Frame(1f / 72f, position, rotation);
                larger.Frame(1f / 72f, new LocalPose(8f * position, rotation, 8f));
                for (int node = 1; node < 5; node++) PoseAssert.Near(8f * scene.Position(node), larger.Position(node), 2e-4f, $"Frame {i}, node {node}");
            }
        }

        [Test]
        public void UnevenScaleStillComesToRest()
        {
            SimDescription description = ChainScene.Line(3, kSwinging);
            description.Nodes[2].Rest.Rotation = quaternion.RotateZ(0.6f);
            description.Nodes[3].Rest.Rotation = quaternion.RotateY(0.8f);
            using var scene = new ChainScene(description);
            LocalPose[] rest = scene.Shown();
            for (int i = 0; i < 1500; i++)
            {
                scene.Frame(kStep, new LocalPose(float3.zero, quaternion.RotateZ(i < 20 ? 0f : 1f), new float3(1f, 3f, -0.5f)));
                Assert.IsTrue(scene.IsFinite);
            }
            LocalPose[] shown = scene.Shown();
            for (int node = 1; node < rest.Length; node++)
            {
                Assert.AreEqual(rest[node].Position, shown[node].Position);
                PoseAssert.Near(rest[node].Rotation, shown[node].Rotation, 1e-6f, $"Node {node}");
            }
        }

        // Nothing moves, so nothing may go on swinging, whatever Sway is. The measured one does (chain.md, N9).
        [Test]
        public void HighSwayStillComesToRestWithUnevenScale([Values(1f, 1.2f, 1.5f, 3f)] float scale, [Values(0.4f, 0.8f)] float restore, [Values(0.8f, 0.95f)] float bounce)
        {
            using var scene = new ChainScene(ChainScene.Line(3, new JointSettings { ReturnStrength = restore, Bounce = bounce, Gravity = 0.8f }));
            var parent = new LocalPose(float3.zero, quaternion.identity, new float3(1f, scale, 1f));
            scene.Frames(1200, kStep, parent);
            LocalPose[] before = scene.Shown();
            for (int i = 0; i < 60; i++)
            {
                scene.Frame(kStep, parent);
                LocalPose[] shown = scene.Shown();
                for (int node = 1; node < shown.Length; node++) PoseAssert.Near(before[node].Rotation, shown[node].Rotation, 1e-3f, $"Frame {i}, node {node}");
            }
        }

        // Gravity pulls the bones by 0.09 to 0.14 degrees, a bit more than they snap at. By forces.md, F7, they would leave the rest pose and come
        // back to it for ever.
        [Test]
        public void HighSwayStillComesToRestCloseToTheRestPose(
            [Values(0.0015f, 0.002f, 0.0025f)] float gravity, [Values(0.6f, 0.9f)] float restore, [Values(0.85f, 0.95f)] float bounce)
        {
            using var scene = new ChainScene(3, new JointSettings { ReturnStrength = restore, Bounce = bounce, Gravity = gravity });
            scene.Frames(1200, kStep, LocalPose.Identity);
            LocalPose[] before = scene.Shown();
            for (int i = 0; i < 60; i++)
            {
                scene.Frame(kStep, LocalPose.Identity);
                LocalPose[] shown = scene.Shown();
                for (int node = 1; node < shown.Length; node++) PoseAssert.Near(before[node].Rotation, shown[node].Rotation, 1e-5f, $"Frame {i}, node {node}");
            }
        }

        // forces.md, F4, the example of event-120: the first bone at rest.
        [Test]
        public void GravityFallsOffWithTheScaledJoint()
        {
            var scale = new float3(1.97f, 0.54f, 1.04f);
            var rest = math.normalize(new quaternion(-0.5049f, 0f, -0.4981f, 0.7049f));
            SimDescription description = ChainScene.Line(1, new JointSettings { ReturnStrength = 0.2f, Bounce = 0.5f, Gravity = 0.4f, GravityFalloff = 0.64f });
            description.Nodes[1].Rest.Rotation = rest;
            description.Nodes[2].Rest.Position = 0.1f * math.rotate(math.conjugate(rest), math.normalize(new float3(0.881718f, -0.002099f, -0.471772f) / scale));
            using var scene = new ChainScene(description);
            scene.Frames(420, kStep, new LocalPose(0f, quaternion.identity, scale));
            PoseAssert.Near(new float3(0.78107f, -0.46399f, -0.41792f), math.normalize(scene.Bone(0)), 1e-4f, "Bone");
        }

        // F4: nothing is left of it in the pose that the chain started from, as long as the scale is even.
        [TestCase(2f, 2f, -2f, false)]
        [TestCase(1f, 3f, -0.5f, true)]
        public void FullFalloffKeepsTheStartPose(float x, float y, float z, bool sags)
        {
            // The first bone is scaled too, and not only what it hangs from.
            SimDescription description = ChainScene.Line(3, new JointSettings { ReturnStrength = 0.2f, Gravity = 0.5f, GravityFalloff = 1f });
            description.Nodes[1].Rest.Scale = new float3(x, y, z);
            using var scene = new ChainScene(description);
            var parent = new LocalPose(0f, quaternion.EulerXYZ(0.4f, 1.1f, -0.7f), new float3(x, y, z));
            float Turned(int node) => math.length(scene.Scene.GetOutputLocal(node).Rotation.value.xyz);
            scene.Frames(60, kStep, parent);
            if (sags) Assert.Greater(Turned(1), 0.01f, "Nothing is left of it.");
            else for (int node = 1; node < 4; node++) Assert.Less(Turned(node), 1e-4f, $"Node {node}");
            parent.Rotation = quaternion.identity;
            float before = Turned(1);
            scene.Frames(120, kStep, parent);
            Assert.Greater(math.abs(Turned(1) - before), 0.01f, "Gravity does nothing at all.");
        }

        // F4, the way it's written there: from the top down, turned back and mirrored by every level, but never scaled. Also for bones
        // that the chain only gets later.
        [Test]
        public void StartDownIgnoresTheSizeOfEveryLevel([Values] bool newBones)
        {
            var random = new Random(5);
            for (int run = 0; run < 50; run++)
            {
                SimDescription description = ChainScene.Line(3, kSwinging);
                foreach (NodeDescription node in description.Nodes)
                {
                    node.Rest.Rotation = random.NextQuaternionRotation();
                    node.Rest.Scale = random.NextFloat3(0.4f, 2f) * math.select(new float3(-1f), new float3(1f), random.NextBool3());
                }
                using var scene = new ChainScene(description);
                scene.Frame(kStep, description.Nodes[0].Rest);
                if (newBones)
                {
                    SimData data = scene.Data;
                    for (int bone = 0; bone < 3; bone++) data.States[bone] = new JointState { Stretch = 1f, IsNew = true };
                    scene.Frame(kStep, description.Nodes[0].Rest);
                }
                float3 down = math.down();
                for (int node = 0; node < 4; node++)
                {
                    LocalPose rest = description.Nodes[node].Rest;
                    down = math.sign(rest.Scale) * math.rotate(math.conjugate(rest.Rotation), down);
                    if (node > 0) PoseAssert.Near(down, scene.State(node - 1).StartDown, 1e-5f, $"Run {run}, node {node}");
                }
            }
        }

        // F4: so it makes no difference when the scale changes.
        [Test]
        public void LaterScaleCountsLikeTheOneAtTheStart()
        {
            using ChainScene always = Tilted(), later = Tilted();
            var parent = new LocalPose(0f, quaternion.RotateX(0.5f), new float3(0.7f, 1.8f, 1f));
            var root = new LocalPose(0f, quaternion.RotateZ(0.6f), new float3(1.4f, 0.6f, 0.9f));
            always.Scene.SetInputLocal(1, root);
            later.Frames(30, kStep, new LocalPose(0f, parent.Rotation, 1f));
            float3 before = later.Bone(1);
            later.Scene.SetInputLocal(1, root);
            foreach (ChainScene scene in new[] { always, later }) scene.Frames(400, kStep, parent);
            Assert.Greater(math.distance(math.normalize(before), math.normalize(later.Bone(1))), 0.05f, "The scale does nothing.");
            AssertSameRest(always, later);
        }

        // F4: gravity goes on being compared with the first pose, however the chain gets into another one. Only a restart begins again.
        [Test]
        public void OnlyARestartForgetsTheFirstPose()
        {
            var first = new LocalPose(0f, quaternion.RotateX(0.5f), new float3(0.7f, 1.8f, 1f));
            var turned = new LocalPose(new float3(5f, 0f, 0f), quaternion.RotateZ(-0.9f), first.Scale);
            using ChainScene moved = Tilted(), brought = Tilted(), changed = Tilted(), restarted = Tilted(), started = Tilted();
            foreach (ChainScene scene in new[] { moved, brought, changed, restarted }) scene.Frames(30, kStep, first);
            brought.Scene.Block.BringChain(0);
            restarted.Scene.Block.RestartChain(0);
            // As SimBlock.ContinueChain does it for bones that go to another end now.
            SimData data = changed.Data;
            for (int bone = 0; bone < 3; bone++)
            {
                JointState state = data.States[bone];
                state.IsNew = true;
                data.States[bone] = state;
            }
            foreach (ChainScene scene in new[] { moved, brought, changed, restarted, started }) scene.Frames(400, kStep, turned);
            AssertSameRest(moved, brought);
            AssertSameRest(moved, changed);
            AssertSameRest(started, restarted);
            Assert.Greater(math.distance(math.normalize(moved.Bone(0)), math.normalize(started.Bone(0))), 0.01f, "The first pose makes no difference.");
        }

        private static ChainScene Tilted()
        {
            SimDescription description = ChainScene.Line(3, new JointSettings { ReturnStrength = 0.2f, Bounce = 0.5f, Gravity = 0.4f, GravityFalloff = 0.8f });
            description.Nodes[1].Rest.Rotation = quaternion.RotateZ(0.6f);
            description.Nodes[2].Rest.Rotation = quaternion.RotateY(0.8f);
            return new ChainScene(description);
        }

        private static void AssertSameRest(ChainScene expected, ChainScene actual)
        {
            for (int bone = 0; bone < 3; bone++)
            {
                PoseAssert.Near(expected.State(bone).StartDown, actual.State(bone).StartDown, 1e-6f, $"Start of bone {bone}");
                PoseAssert.Near(math.normalize(expected.Bone(bone)), math.normalize(actual.Bone(bone)), 2e-5f, $"Bone {bone}");
            }
        }

        // length.md, L4: between two steps the bone is as long as the next one makes it, and right after one as long as that one did.
        // They are the same at rest, also when the bone has another length in the world than before it turned.
        [Test]
        public void TheLengthIsRememberedWithUnevenScale()
        {
            using var scene = new ChainScene(1, new JointSettings { ReturnStrength = 0.4f, Gravity = 0.5f, StretchLimit = 0.5f, SquashLimit = 0.5f, StretchResponse = 0.8f });
            var parent = new LocalPose(0f, quaternion.identity, new float3(1f, 3f, 1f));
            scene.Frames(300, kStep, parent);
            float after = scene.Scene.GetOutputLocal(2).Position.x;
            Assert.AreEqual(0.1f * scene.State(0).Stretch, after, 1e-6f);
            Assert.AreEqual(scene.State(0).Length, 0.1f * scene.State(0).Stretch, 1e-6f);
            Assert.Greater(math.abs(math.length(scene.State(0).Bone) - scene.State(0).Length), 0.01f, "It isn't turned enough.");
            scene.Frame(0.5f * kStep, parent);
            Assert.AreEqual(after, scene.Scene.GetOutputLocal(2).Position.x, 1e-5f);
        }

        // chain.md, N9: with uneven scale a bone gets longer or shorter when it turns, but that isn't stretching.
        [Test]
        public void OnlyBonesThatCanStretchDo([Values] bool canStretch)
        {
            JointSettings settings = kSwinging;
            settings.StretchLimit = settings.SquashLimit = canStretch ? 0.5f : 0f;
            settings.StretchResponse = 1f;
            using var scene = new ChainScene(ChainScene.Line(3, settings));
            float furthest = 0f;
            for (int i = 0; i < 100; i++)
            {
                scene.Frame(kStep, new LocalPose(float3.zero, quaternion.RotateZ(i < 20 ? 0f : 1f), new float3(1f, 3f, 1f)));
                for (int joint = 0; joint < 3; joint++) furthest = math.max(furthest, math.abs(scene.State(joint).Stretch - 1f));
            }
            if (canStretch) Assert.Greater(furthest, 0.01f);
            else Assert.AreEqual(0f, furthest);
        }

        [Test]
        public void InvalidResultsStayWhereTheyAre()
        {
            SimDescription description = ChainScene.Line(3, kSwinging);
            using var scene = new ChainScene(description);
            scene.Frames(10, kStep, LocalPose.Identity);
            ChainMotion motion = description.Chains[0].Motion;
            motion.Joints[1].Bounce = float.NaN;
            motion.Joints[2].ReturnStrength = float.NaN;
            scene.Scene.Block.SetChainMotion(0, motion);
            var turned = new LocalPose(float3.zero, quaternion.RotateZ(1f), 1f);
            for (int i = 0; i < 10; i++)
            {
                scene.Frame(1f / 90f, turned);
                Assert.IsTrue(scene.IsFinite);
                Assert.AreEqual(SimErrors.None, scene.Scene.GetErrors(1));
                Assert.AreEqual(SimErrors.InvalidResult, scene.Scene.GetErrors(2));
                Assert.AreEqual(SimErrors.InvalidResult, scene.Scene.GetErrors(3));
                PoseAssert.Near(quaternion.identity, scene.Scene.GetOutputLocal(2).Rotation, 1e-6f, "Rest pose");
            }

            motion.Joints[1] = motion.Joints[2] = kSwinging;
            scene.Scene.Block.SetChainMotion(0, motion);
            scene.Frame(1f / 90f, turned);
            for (int node = 0; node < 5; node++) Assert.AreEqual(SimErrors.None, scene.Scene.GetErrors(node));
        }

        [Test]
        public void ExtremeInputLeavesNothingBehind([Values] bool advanced)
        {
            var random = new Random(6);
            float[] sizes = { 0f, 1e-30f, 1e-6f, 1f, 1e4f, 1e18f, 1e30f };
            using var scene = new ChainScene(3, kEverything, advanced);
            scene.Scene.Advance(kStep);
            for (int i = 0; i < 3000; i++)
            {
                if (i % 10 == 0)
                {
                    JointSettings[] joints = Enumerable.Range(0, 4).Select(_ => new JointSettings
                    {
                        ReturnStrength = Part(), Bounce = Part(), Stiffness = Part(), Gravity = 2f * Part() - 1f, GravityFalloff = Part(), Steadiness = Part(),
                        StretchLimit = 3f * Part(), SquashLimit = Part(), StretchResponse = Part()
                    }).ToArray();
                    scene.Scene.Block.SetChainMotion(0, new ChainMotion { Advanced = advanced, Joints = joints });
                }
                var parent = new LocalPose(Size() * random.NextFloat3(-1f, 1f), random.NextQuaternionRotation(), Size() * random.NextFloat3(-1f, 1f));
                scene.Frame(random.NextFloat(0f, 0.1f), parent);
                Assert.IsTrue(scene.Shown().All(pose => pose.IsFinite), $"Frame {i}");
            }

            scene.Scene.Block.SetChainMotion(0, new ChainMotion { Advanced = advanced, Joints = Enumerable.Repeat(kSwinging, 4).ToArray() });
            scene.Frames(1000, kStep, LocalPose.Identity);
            Assert.IsTrue(scene.IsFinite);
            for (int bone = 0; bone < 3; bone++) Assert.AreEqual(0f, scene.Angle(bone), 1e-3f);

            // Often exactly 0 or 1.
            float Part() => math.saturate(random.NextFloat(-0.5f, 1.5f));
            float Size() => sizes[random.NextInt(sizes.Length)];
        }

        [Test]
        public void SameInputGivesTheSameBits([Values] RunMode mode, [Values] bool advanced)
        {
            using var first = new ChainScene(4, kEverything, advanced, mode);
            using var second = new ChainScene(4, kEverything, advanced, mode);
            using var direct = new ChainScene(4, kEverything, advanced);
            var random = new Random(8);
            for (int i = 0; i < 300; i++)
            {
                float deltaTime = random.NextFloat(0.002f, 0.04f);
                var parent = new LocalPose(random.NextFloat3(-0.1f, 0.1f), quaternion.RotateZ(math.sin(0.1f * i)), 1f);
                foreach (ChainScene scene in new[] { first, second, direct }) scene.Frame(deltaTime, parent);
            }
            CollectionAssert.AreEqual(first.Data.States.ToArray(), second.Data.States.ToArray());
            CollectionAssert.AreEqual(first.Shown(), second.Shown());
            for (int node = 0; node < 6; node++) PoseAssert.Near(direct.Position(node), first.Position(node), 1e-4f, $"Node {node} with other code");
        }

        [Test]
        public void StretchingMovesTheNextJoint()
        {
            JointSettings settings = kEverything;
            settings.ReturnStrength = 0.8f;
            settings.StretchResponse = 1f;
            settings.SquashLimit = 1f;
            using var scene = new ChainScene(2, settings);
            scene.Frame(kStep, LocalPose.Identity);
            float longest = 1f, shortest = 1f;
            for (int i = 0; i < 200; i++)
            {
                scene.Frame(1f / 90f, new float3(0.2f * math.sin(0.4f * i), 0f, 0f), quaternion.identity);
                Assert.IsTrue(scene.IsFinite);
                for (int bone = 0; bone < 2; bone++)
                {
                    float stretch = scene.State(bone).Stretch;
                    Assert.AreEqual(0.1f * stretch, math.length(scene.Bone(bone)), 1e-6f);
                    Assert.AreEqual(0.1f * stretch, scene.Scene.GetOutputLocal(bone + 2).Position.x, 1e-6f);
                    longest = math.max(longest, stretch);
                    shortest = math.min(shortest, stretch);
                }
            }
            Assert.That(longest, Is.InRange(1.2f, 1.40001f));
            Assert.That(shortest, Is.InRange(0f, 0.8f));
        }

        [Test]
        public void AnimatedBonesSwingAroundTheirInput([Values] bool animated)
        {
            SimDescription description = ChainScene.Line(2, kSwinging);
            description.Chains[0].Motion.BonesAreAnimated = animated;
            using var scene = new ChainScene(description);
            scene.Scene.Advance(kStep);
            var root = new LocalPose(new float3(0f, 0.3f, 0f), quaternion.RotateZ(0.5f), 1f);
            scene.Scene.SetInputLocal(1, root);
            scene.Scene.SetInputLocal(2, new LocalPose(new float3(0.2f, 0f, 0f), root.Rotation, 1f));
            for (int i = 0; i < 1000; i++) scene.Scene.Advance(kStep);

            Assert.AreEqual(animated ? root.Position : float3.zero, scene.Position(1));
            Assert.AreEqual(animated ? 0.2f : 0.1f, math.length(scene.Bone(0)), 1e-6f);
            Assert.AreEqual(animated ? math.degrees(0.5f) : 0f, scene.Angle(0), 1e-3f);
            Assert.AreEqual(animated ? math.degrees(1f) : 0f, scene.Angle(1), 1e-3f);
        }

        // chain.md, N6, the example of case 199. A bone that hardly moves could also be one that nothing has animated.
        [Test]
        public void VerySlowAnimationsCountEveryFewFrames()
        {
            SimDescription description = ChainScene.Line(2, kSwinging);
            description.Chains[0].Motion.BonesAreAnimated = true;
            using var scene = new ChainScene(description);
            scene.Frames(5, kStep, LocalPose.Identity);
            float[] expected = { 0f, 0.02f, 0.02f, 0.04f };
            for (int i = 0; i < expected.Length; i++)
            {
                scene.Scene.SetInputLocal(1, new LocalPose(float3.zero, quaternion.RotateZ(math.radians(0.01f * (i + 1))), 1f));
                scene.Frame(kStep, LocalPose.Identity);
                Assert.AreEqual(expected[i], scene.Angle(0), 1e-4f, $"Frame {i}");
            }
        }

        // chain.md, N6. With two steps in the frame both of them already have the new pose, so this is the second frame of the example
        // of case 21 in forces.md. When the parent turns instead, or a constraint turns the root, it's 5.05107 degrees.
        [TestCase(60, 2.93056f)]
        [TestCase(30, 7.07515f)]
        public void AnimatedBonesAreThereInTheFirstStep(int rate, float expected)
        {
            SimDescription description = ChainScene.Line(3, new JointSettings { ReturnStrength = 0.2f, Bounce = 0.5f });
            description.Chains[0].Motion.BonesAreAnimated = true;
            using var scene = new ChainScene(description);
            scene.Frames(10, 1f / rate, LocalPose.Identity);
            scene.Scene.SetInputLocal(1, new LocalPose(float3.zero, quaternion.RotateZ(math.radians(30f)), 1f));
            scene.Frame(1f / rate, LocalPose.Identity);
            Assert.AreEqual(expected, scene.Angle(0), 3e-5f);
        }

        // limits.md, A1. Between two steps, the bone is shown on the way from where it was allowed to be before its parent turned.
        [Test]
        public void ShownBonesAreWithinTheirLimit([Values(45, 60, 144)] int rate, [Values] bool advanced)
        {
            JointSettings settings = kSwinging;
            settings.Limit = LimitSettings.FromDegrees(LimitKind.Cone, 15f, 0f, float3.zero);
            using var scene = new ChainScene(2, settings, advanced);
            scene.Frame(kStep, LocalPose.Identity);
            float widest = 0f;
            for (int frame = 0; frame < 2 * rate; frame++)
            {
                var parent = new LocalPose(float3.zero, quaternion.RotateZ(math.sin(8f * frame / rate)), 1f);
                scene.Frame(1f / rate, parent);
                for (int bone = 0; bone < 2; bone++)
                {
                    float3 rest = math.rotate(scene.Scene.GetOutputWorld(bone).Rotation, math.right());
                    float angle = math.degrees(math.acos(math.min(1f, math.dot(rest, math.normalize(scene.Bone(bone))))));
                    Assert.Less(angle, 15.02f, $"Frame {frame}, bone {bone}");
                    widest = math.max(widest, angle);
                }
            }
            Assert.Greater(widest, 14.9f, "It never came that far.");
        }

        // events.md, E6.
        [Test]
        public void SettingsCountAtOnceAndKeepTheSwing([Values] bool advanced)
        {
            SimDescription description = ChainScene.Line(2, kSwinging, advanced);
            using ChainScene scene = new ChainScene(description), same = new ChainScene(description);
            var turned = new LocalPose(float3.zero, quaternion.RotateZ(1f), 1f);
            foreach (ChainScene each in new[] { scene, same }) each.Frames(6, kStep, turned);
            JointState before = scene.State(0);
            ChainMotion motion = description.Chains[0].Motion;
            for (int i = 0; i < motion.Joints.Length; i++) motion.Joints[i].Gravity = 0.8f;
            scene.Scene.Block.SetChainMotion(0, motion);
            Assert.AreEqual(before, scene.State(0));
            Assert.AreEqual(ClockState.Running, scene.Data.Clocks[0].State);

            float angle = scene.Angle(0);
            foreach (ChainScene each in new[] { scene, same }) each.Frame(kStep, turned);
            Assert.Less(scene.Angle(0), same.Angle(0) - 0.5f, "Gravity counts in this very frame.");
            Assert.Less(math.abs(scene.Angle(0) - angle), 30f, "It goes on from where it was.");
            Assert.AreEqual(before.StartDown, scene.State(0).StartDown);
        }

        // events.md, E6. It gets the state that SimBlock.ContinueChain gives to a bone that wasn't there. The movement of its parent before
        // that has nothing to do with it, and neither has gravity in the pose that it starts in.
        [Test]
        public void NewBonesStartWhereTheyAre([Values] bool betweenSteps)
        {
            using var scene = new ChainScene(1, new JointSettings { ReturnStrength = 0.2f, Gravity = 0.5f, GravityFalloff = 1f, Steadiness = 1f });
            scene.Frames(10, kStep, LocalPose.Identity);
            SimData data = scene.Data;
            data.States[0] = new JointState { Stretch = 1f, IsNew = true };
            var moved = new LocalPose(new float3(0f, 0.3f, 0f), quaternion.identity, 1f);
            scene.Frame((betweenSteps ? 0.5f : 1f) * kStep, moved);
            Assert.AreEqual(betweenSteps, scene.State(0).IsNew);
            Assert.AreEqual(0f, scene.Angle(0), 1e-3f);
            for (int frame = 0; frame < 60; frame++)
            {
                scene.Frame(kStep, moved);
                Assert.IsFalse(scene.State(0).IsNew);
                // Where the parent was in the last step: it can still be on its way.
                float3 start = data.Clocks[0].RootParent.Position;
                PoseAssert.Near(start + new float3(0.1f, 0f, 0f), scene.State(0).End, 1e-5f, $"Frame {frame}");
                Assert.AreEqual(0f, scene.Angle(0), 1e-2f, $"Frame {frame}");
            }
        }

        // Nodes 2 and 3 hang from the root, along X and Y. Node 4 hangs from 2, and 5 from 3.
        [TestCase(BranchTurn.None, false, null)]
        [TestCase(BranchTurn.FirstChild, false, 0f)]
        [TestCase(BranchTurn.FirstChild, true, 90f)]
        [TestCase(BranchTurn.Average, false, 45f)]
        public void RootWithSeveralChildren(BranchTurn branchTurn, bool backwards, float? direction)
        {
            SimDescription description = ChainScene.Tree(new[] { -1, 0, 1, 1, 2, 3 }, node => node % 2 == 0 ? new float3(0.1f, 0f, 0f) : new float3(0f, 0.1f, 0f), kSwinging);
            description.Chains[0].BranchTurn = branchTurn;
            // The order in the description decides which child is the first.
            if (backwards) description.Chains[0].Nodes.Reverse();
            using var scene = new ChainScene(description);
            scene.Scene.Advance(kStep);
            float3 bone = scene.State(0).Bone;
            if (direction == null) Assert.AreEqual(float3.zero, bone);
            else Assert.AreEqual(direction.Value, ChainScene.Degrees(bone), 1e-3f);
            if (branchTurn == BranchTurn.Average) PoseAssert.Near(new float3(0.05f, 0.05f, 0f), bone, 1e-6f, "It ends in the middle of both children.");

            scene.Frames(3, kStep, new LocalPose(float3.zero, quaternion.RotateZ(1f), 1f));
            Assert.AreEqual(direction != null, math.abs(scene.Scene.GetOutputLocal(1).Rotation.value.z) > 1e-3f);
            foreach (int node in new[] { 2, 3 })
            {
                Assert.AreEqual(0.1f, math.length(scene.Position(node) - scene.Position(1)), 1e-6f);
                Assert.Greater(math.abs(scene.Scene.GetOutputLocal(node).Rotation.value.z), 1e-3f, "Every branch swings.");
            }
        }

        // chain.md, N2 and length.md, L5: the branch point isn't the root. All of its children move in the same way, by as much as the
        // bone got longer, also the one that it doesn't go to.
        [TestCase(BranchTurn.None, 0f, 0f)]
        [TestCase(BranchTurn.FirstChild, 0.1f, 0f)]
        [TestCase(BranchTurn.Average, 0.1f, 0.025f)]
        public void BranchesFurtherDownWorkTheSameWay(BranchTurn branchTurn, float endX, float endY)
        {
            JointSettings settings = kEverything;
            settings.StretchResponse = 1f;
            float3 Place(int node) => node == 4 ? new float3(0.1f, 0.05f, 0f) : new float3(0.1f, 0f, 0f);
            SimDescription description = ChainScene.Tree(new[] { -1, 0, 1, 2, 2, 3, 4 }, Place, settings);
            description.Chains[0].BranchTurn = branchTurn;
            using var scene = new ChainScene(description);
            scene.Frame(kStep, LocalPose.Identity);
            float furthest = 0f;
            bool turned = false;
            for (int i = 0; i < 60; i++)
            {
                scene.Frame(1f / 72f, new LocalPose(new float3(0.1f * math.sin(0.5f * i), 0f, 0f), quaternion.RotateZ(math.sin(0.3f * i)), 1f));
                float3 a = scene.Scene.GetOutputLocal(3).Position, b = scene.Scene.GetOutputLocal(4).Position;
                float3 expected = (scene.State(1).Stretch - 1f) * new float3(endX, endY, 0f);
                PoseAssert.Near(Place(3) + expected, a, 1e-6f, "First child");
                PoseAssert.Near(Place(4) + expected, b, 1e-6f, "Second child");
                furthest = math.max(furthest, math.length(expected));
                turned |= math.abs(scene.Scene.GetOutputLocal(2).Rotation.value.z) > 1e-2f;
            }
            Assert.AreEqual(branchTurn != BranchTurn.None, turned);
            Assert.AreEqual(branchTurn != BranchTurn.None, furthest > 1e-3f);
        }

        // forces.md, F5. Nothing is left of the motion when all of it is carried.
        [Test]
        public void CarriedChainsMoveAsOnePiece([Values] bool advanced, [Values(30, 60, 144)] int rate)
        {
            using var scene = new ChainScene(3, new JointSettings { ReturnStrength = 0.1f, Bounce = 0.8f, Steadiness = 1f }, advanced);
            scene.Frame(kStep, LocalPose.Identity);
            for (int i = 0; i < 100; i++)
            {
                scene.Frame(1f / rate, new float3(0.1f * i, math.sin(0.2f * i), 0f), quaternion.Euler(0.1f * i, 0.05f * i, 0f));
                for (int node = 2; node < 5; node++) PoseAssert.Near(new float3(0.1f, 0f, 0f), scene.Scene.GetOutputLocal(node).Position, 1e-6f, "Place");
                for (int node = 1; node < 4; node++) PoseAssert.Near(quaternion.identity, scene.Scene.GetOutputLocal(node).Rotation, 2e-2f / rate, $"Frame {i}, node {node}");
            }
        }

        // forces.md, F5, carryMode world. Node 0 is the parent, and it hangs from a node that only the mode is about.
        [Test]
        public void OnlyLocomotionIsCarried([Values] bool originMoves)
        {
            float3[] Play(bool locomotion, float steadiness, bool turns)
            {
                SimDescription description = ChainScene.Line(3, new JointSettings { ReturnStrength = 0.1f, Bounce = 0.8f, Steadiness = steadiness });
                description.Nodes.Add(new NodeDescription());
                description.Nodes[0].Parent = 5;
                description.Chains[0].LocomotionNode = 5;
                description.Chains[0].Motion.OnlyLocomotion = true;
                using var scene = new ChainScene(description);
                var bones = new List<float3>();
                for (int i = 0; i < 120; i++)
                {
                    if (originMoves && i == 60) scene.Scene.Block.MoveOrigin(new float3(3f, 2f, 1f));
                    float3 place = locomotion ? new float3(0.02f * i, 0.1f * math.sin(0.2f * i), 0f) : float3.zero;
                    scene.Scene.SetInputLocal(5, new LocalPose(place, quaternion.identity, 1f));
                    scene.Frame(1f / 90f, float3.zero, quaternion.RotateZ(turns ? math.sin(0.1f * i) : 0f));
                    for (int bone = 0; bone < 3; bone++) bones.Add(scene.Bone(bone));
                }
                return bones.ToArray();
            }
            // As if it had never moved, whatever the animation does below.
            AssertSame(Play(false, 0f, true), Play(true, 1f, true));
            AssertSame(Play(false, 0f, false), Play(true, 1f, false));
            AssertSame(Play(false, 0f, true), Play(false, 1f, true));
            Assert.Greater(Play(true, 0.5f, false).Zip(Play(false, 0f, false), (a, b) => math.distance(a, b)).Max(), 0.01f);

            void AssertSame(float3[] expected, float3[] actual)
            {
                for (int i = 0; i < expected.Length; i++) PoseAssert.Near(expected[i], actual[i], 1e-5f, $"Frame {i / 3}, bone {i % 3}");
            }
        }

        // mixed.md, M7. The second chain hangs from the first one, which swings down from the very first step.
        [Test]
        public void ChainsThatStartTogetherPullEachOther()
        {
            JointSettings settings = kSwinging;
            settings.Gravity = 0.5f;
            SimDescription description = ChainScene.Line(4, settings);
            var below = new ChainDescription { Motion = new ChainMotion { Joints = new[] { kSwinging, kSwinging } } };
            below.Nodes.AddRange(new[] { 4, 5 });
            description.Chains[0].Nodes.RemoveRange(3, 2);
            description.Chains[0].Motion.Joints = new[] { settings, settings, settings };
            description.Chains.Add(below);
            using var scene = new ChainScene(description);
            scene.Scene.Advance(kStep);
            int joint = scene.Data.Chains[1].FirstJoint;
            // Small, after one step of gravity. It would be nothing at all if this one had started where the first one brought it.
            Assert.Greater(math.length(scene.State(joint).Velocity), 1e-5f);

            // The first one is already running here, so this one starts below it and has nothing to follow yet.
            scene.Scene.Block.RestartChain(1);
            scene.Frame(0f, LocalPose.Identity);
            Assert.AreEqual(0f, math.length(scene.State(joint).Velocity));
        }

        // events.md, E2: the pose that a chain is switched on in becomes its rest pose.
        [Test]
        public void ChainsCanStartFromAnotherRestPose()
        {
            using var scene = new ChainScene(2, kSwinging);
            scene.Frames(5, kStep, LocalPose.Identity);
            SimBlock block = scene.Scene.Block;
            block.SetChainActive(0, false);
            var bent = new LocalPose(new float3(0.1f, 0f, 0f), quaternion.RotateZ(0.5f), 1f);
            block.SetRestLocal(block.NodeIndex(2), bent);
            block.SetChainActive(0, true);
            scene.Frames(3, kStep, LocalPose.Identity);
            PoseAssert.Near(bent.Rotation, scene.Scene.GetOutputLocal(2).Rotation, 1e-6f, "It starts there.");
            Assert.AreEqual(0f, math.length(scene.State(1).Velocity), 1e-7f);
            Assert.Throws<ArgumentException>(() => block.SetRestLocal(0, new LocalPose(float.NaN, quaternion.identity, 1f)));
        }

        // Doesn't come from a scene, but a description can have it.
        [Test]
        public void NodesBetweenTwoJointsBelongToTheBone()
        {
            SimDescription description = ChainScene.Line(3, kSwinging);
            description.Nodes[3].Rest = new LocalPose(new float3(0f, 0.1f, 0f), quaternion.RotateZ(0.5f), 2f);
            description.Chains[0].Nodes.Remove(3);
            description.Chains[0].Motion.Joints = new[] { kSwinging, kSwinging, kSwinging };
            using var scene = new ChainScene(description);
            float3 bone = scene.Position(4) - scene.Position(2);
            scene.Scene.Advance(kStep);
            PoseAssert.Near(bone, scene.State(1).Bone, 1e-6f, "Bone");
            scene.Frames(4, kStep, new LocalPose(float3.zero, quaternion.RotateZ(1f), 1f));
            PoseAssert.Near(scene.State(1).Bone, scene.Position(4) - scene.Position(2), 1e-6f, "Bone after a turn");
        }

        [Test]
        public void BonesStretchThroughNodesBetweenTheJoints()
        {
            JointSettings settings = kEverything;
            settings.StretchResponse = 1f;
            SimDescription description = ChainScene.Line(3, settings);
            description.Nodes[3].Rest = new LocalPose(new float3(0f, 0.1f, 0f), quaternion.RotateZ(0.5f), new float3(2f, 0.5f, 1f));
            description.Chains[0].Nodes.Remove(3);
            description.Chains[0].Motion.Joints = new[] { settings, settings, settings };
            using var scene = new ChainScene(description);
            float length = math.length(scene.Position(4) - scene.Position(2)), longest = 1f;
            for (int i = 0; i < 60; i++)
            {
                scene.Frame(1f / 72f, new LocalPose(new float3(0.1f * math.sin(0.5f * i), 0f, 0f), quaternion.RotateZ(math.sin(0.3f * i)), 1f));
                float stretch = scene.State(1).Stretch;
                Assert.AreEqual(stretch * length, math.length(scene.Position(4) - scene.Position(2)), 2e-6f, $"Frame {i}");
                longest = math.max(longest, stretch);
            }
            Assert.Greater(longest, 1.1f);
        }

        [Test]
        public void SettingsFollowTheOrderOfTheDescription()
        {
            SimDescription description = ChainScene.Line(3, default);
            ChainDescription chain = description.Chains[0];
            chain.Nodes.Reverse();
            for (int i = 0; i < 4; i++) chain.Motion.Joints[i].ReturnStrength = chain.Nodes[i];
            using var scene = new ChainScene(description);
            Assert.AreEqual(new[] { 1f, 2f, 3f, 4f }, scene.Data.JointSettings.Select(settings => settings.ReturnStrength).ToArray());

            chain.Motion.Joints = new JointSettings[3];
            Assert.Throws<ArgumentException>(() => scene.Scene.Block.SetChainMotion(0, chain.Motion));
            Assert.Throws<ArgumentException>(() => new SimBlock(description));
        }

        [Test]
        public void MovingTheOriginChangesNothing()
        {
            using var scene = new ChainScene(3, kEverything);
            using var moved = new ChainScene(3, kEverything);
            for (int i = 0; i < 60; i++)
            {
                if (i == 30) moved.Scene.Block.MoveOrigin(new float3(2f, -3f, 1f));
                var parent = new LocalPose(new float3(0.02f * i, 0f, 0f), quaternion.RotateZ(0.05f * i), 1f);
                scene.Frame(1f / 72f, parent);
                moved.Frame(1f / 72f, parent);
                for (int node = 1; node < 5; node++) PoseAssert.Near(scene.Position(node), moved.Position(node), 2e-5f, $"Frame {i}, node {node}");
            }
        }

        // The second simulation takes over while the chain swings, and its numbers have their zero point somewhere else.
        [Test]
        public void AnotherSimulationCarriesOnWithTheSwing([Values] bool advanced, [Values(50, 60, 144)] int rate)
        {
            SimDescription description = ChainScene.Line(3, kEverything, advanced);
            description.Chains[0].LocomotionNode = 0;
            using SimScene whole = new SimScene(description), first = new SimScene(description), second = new SimScene(description, new float3(4f, -2f, 1f));
            for (int frame = 0; frame < 2 * rate; frame++)
            {
                if (frame == rate)
                {
                    int[] sameNode = Enumerable.Range(0, description.Nodes.Count).ToArray();
                    second.Block.ContinueFrom(first.Block, sameNode);
                    second.Block.ContinueChain(0, first.Block, 0, sameNode);
                    Assert.Greater(math.length(second.Block.Data.States[2].Velocity), 1e-4f, "It isn't swinging.");
                }
                float time = (float)frame / rate;
                var pose = new LocalPose(new float3(0.1f * math.sin(9f * time), 0f, 0f), quaternion.RotateZ(math.sin(7f * time)), 1f);
                SimScene part = frame < rate ? first : second;
                foreach (SimScene scene in new[] { whole, part })
                {
                    scene.SetInputLocal(0, pose);
                    scene.Advance(1f / rate);
                }
                for (int node = 1; node < description.Nodes.Count; node++)
                {
                    WorldPose expected = whole.GetOutputWorld(node), shown = part.GetOutputWorld(node);
                    PoseAssert.Near(expected.Position, shown.Position, 1e-3f, $"Frame {frame}, node {node}");
                    PoseAssert.Near(expected.Rotation, shown.Rotation, 1e-3f, $"Frame {frame}, node {node}");
                }
            }
        }

        // One of two equal chains jumps while both swing, and then both have to go on in the same way. The jump turns only around Y, as
        // gravity doesn't come along.
        [Test]
        public void JumpsKeepTheShapeAndTheSwing([Values] bool advanced, [Values] bool onlyLocomotion, [Values(50, 60, 144)] int rate)
        {
            ChainScene NewScene()
            {
                SimDescription description = ChainScene.Line(3, kEverything, advanced);
                description.Chains[0].LocomotionNode = 0;
                description.Chains[0].Motion.OnlyLocomotion = onlyLocomotion;
                return new ChainScene(description);
            }
            using ChainScene still = NewScene(), jumping = NewScene();
            var place = new LocalPose(new float3(30f, -3f, 20f), quaternion.RotateY(2f), 1f);
            for (int frame = 0; frame < 2 * rate; frame++)
            {
                // Still for an eighth of a second until the jump, because whatever moves in that frame isn't seen as movement. At high frame
                // rates the steps only get closer and closer to a pose that stands still (time.md, T3).
                float time = (float)(frame <= rate ? math.min(frame, rate - rate / 8) : frame) / rate;
                var pose = new LocalPose(new float3(0.1f * math.sin(9f * time), 0f, 0f), quaternion.RotateZ(math.sin(7f * time)), 1f);
                still.Frame(1f / rate, pose);
                if (frame == rate) jumping.Scene.Block.BringChain(0);
                jumping.Frame(1f / rate, frame < rate ? pose
                    : new LocalPose(place.Position + math.rotate(place.Rotation, pose.Position), math.mul(place.Rotation, pose.Rotation), 1f));
                LocalPose[] expected = still.Shown(), shown = jumping.Shown();
                // Rounding can make a bone snap a step earlier or later, which is up to 0.08 degrees.
                for (int node = 1; node < expected.Length; node++) PoseAssert.Near(expected[node].Rotation, shown[node].Rotation, 1e-3f, $"Frame {frame}, node {node}");
                if (frame == rate) Assert.Greater(math.length(jumping.State(2).Velocity), 1e-4f, "It isn't swinging.");
            }
        }

        // Also when the preview fails.
        [Test]
        public void FramesWithoutAStepLeaveTheStateAlone([Values(0.15f, float.NaN)] float returnStrength)
        {
            SimDescription description = ChainScene.Line(3, kEverything);
            using var scene = new ChainScene(description);
            scene.Frames(10, kStep, LocalPose.Identity);
            scene.Frames(3, kStep, new LocalPose(float3.zero, quaternion.RotateZ(1f), 1f));
            JointState[] before = scene.Data.States.ToArray();
            for (int i = 0; i < 4; i++) description.Chains[0].Motion.Joints[i].ReturnStrength = returnStrength;
            scene.Scene.Block.SetChainMotion(0, description.Chains[0].Motion);
            scene.Frame(0.3f * kStep, new LocalPose(float3.zero, quaternion.RotateZ(1.5f), 1f));
            Assert.AreEqual(float.IsNaN(returnStrength) ? SimErrors.InvalidResult : SimErrors.None, scene.Scene.GetErrors(1));
            for (int bone = 0; bone < 3; bone++)
            {
                JointState after = scene.State(bone);
                after.Stretch = before[bone].Stretch;
                after.EndMove = before[bone].EndMove;
                Assert.AreEqual(before[bone], after);
            }
        }
    }
}
