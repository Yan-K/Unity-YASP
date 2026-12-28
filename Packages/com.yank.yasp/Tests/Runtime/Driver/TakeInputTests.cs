using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Tests.Driver
{
    // Telling animated poses from what the simulation wrote in the last frame.
    public class TakeInputTests
    {
        private static readonly LocalPose kRest = Pose(1f);
        private static readonly LocalPose kAnimated = Pose(2f);
        private static readonly LocalPose kWritten = Pose(3f);
        private static readonly LocalPose kNew = Pose(4f);

        [Test]
        public void ItsOwnResultIsNotAnAnimation()
        {
            AssertSame(kAnimated, TakeInput(kWritten, BoneInput.Animated, out _, out PoseParts parts));
            Assert.AreEqual(PoseParts.None, parts);
        }

        [Test]
        public void AnythingElseIsAnAnimation()
        {
            AssertSame(kNew, TakeInput(kNew, BoneInput.Animated, out _, out PoseParts parts));
            Assert.AreEqual(PoseParts.Position | PoseParts.Rotation | PoseParts.Scale, parts);
        }

        // Most animations only turn bones.
        [Test]
        public void EachPartCountsByItself()
        {
            LocalPose scene = kWritten;
            scene.Rotation = kNew.Rotation;
            LocalPose expected = kAnimated;
            expected.Rotation = kNew.Rotation;
            AssertSame(expected, TakeInput(scene, BoneInput.Animated, out LocalPose animated, out PoseParts parts));
            AssertSame(expected, animated);
            Assert.AreEqual(PoseParts.Rotation, parts);

            scene = kWritten;
            scene.Scale = kNew.Scale;
            expected = kAnimated;
            expected.Scale = kNew.Scale;
            AssertSame(expected, TakeInput(scene, BoneInput.Animated, out _, out parts));
            Assert.AreEqual(PoseParts.Scale, parts);
        }

        [Test]
        public void TheRestPoseKeepsTheScaleOfTheScene()
        {
            LocalPose expected = kRest;
            expected.Scale = kNew.Scale;
            AssertSame(expected, TakeInput(kNew, BoneInput.Rest, out LocalPose animated, out _));
            AssertSame(kNew, animated);
        }

        // Nothing is simulated there, so whatever the scene has is right. The animated pose is still known when that changes.
        [Test]
        public void BonesThatNothingControlsStayAsTheyAre()
        {
            AssertSame(kWritten, TakeInput(kWritten, BoneInput.Scene, out LocalPose animated, out _));
            AssertSame(kAnimated, animated);
        }

        // Also if a chain without Bones Are Animated has the bone too. Only the parts that the constraint controls.
        [Test]
        public void WhatIsBlendedWithTheAnimationIsNotTheRestPose()
        {
            LocalPose expected = kRest;
            expected.Rotation = kNew.Rotation;
            expected.Scale = kNew.Scale;
            AssertSame(expected, TakeInput(kNew, BoneInput.Rest, out _, out _, PoseParts.Rotation));
            expected = kAnimated;
            expected.Rotation = kRest.Rotation;
            AssertSame(expected, TakeInput(kWritten, BoneInput.Rest, out _, out _, PoseParts.Position));
        }

        // Something reads what the simulation wrote and sets it again, which rounds it. Through angles, it can get the other sign.
        [Test]
        public void ARotationThatIsWrittenBackIsNotAnAnimation([Values] bool otherSign, [Values(PoseParts.None, PoseParts.Rotation)] PoseParts blended)
        {
            LocalPose scene = kWritten;
            scene.Rotation.value.x += 3e-6f;
            if (otherSign) scene.Rotation.value *= -1f;
            AssertSame(kAnimated, TakeInput(scene, BoneInput.Animated, out LocalPose animated, out PoseParts parts, blended));
            AssertSame(kAnimated, animated);
            Assert.AreEqual(PoseParts.None, parts);

            scene.Rotation.value.x += otherSign ? -2e-5f : 2e-5f;
            LocalPose expected = kAnimated;
            expected.Rotation = scene.Rotation;
            AssertSame(expected, TakeInput(scene, BoneInput.Animated, out _, out parts, blended));
            Assert.AreEqual(PoseParts.Rotation, parts);
        }

        // Without Bones Are Animated nothing changes, except that the animated pose is known for later. Constraints go on from what has been
        // written, unless they blend with the animated pose.
        [Test]
        public void OnlyTheAnimatedPoseIgnoresWhatIsWrittenBack()
        {
            LocalPose scene = kWritten;
            scene.Rotation.value.x += 3e-6f;
            LocalPose expected = kRest;
            expected.Scale = kAnimated.Scale;
            AssertSame(expected, TakeInput(scene, BoneInput.Rest, out LocalPose animated, out PoseParts parts));
            AssertSame(kAnimated, animated);
            Assert.AreEqual(PoseParts.Rotation, parts);

            expected = kAnimated;
            expected.Rotation = scene.Rotation;
            AssertSame(expected, TakeInput(scene, BoneInput.Constrained, out animated, out parts));
            AssertSame(kAnimated, animated);
            Assert.AreEqual(PoseParts.Rotation, parts);
            AssertSame(kAnimated, TakeInput(scene, BoneInput.Constrained, out _, out _, PoseParts.Rotation));
        }

        // The further away from the center of the world, the more is lost on the way there and back.
        [Test]
        public void APositionThatIsWrittenBackIsNotAnAnimation([Values(1f, 0.01f, 100f)] float scale, [Values(0f, 5f, 1000f)] float place)
        {
            WorldPose above = WorldPose.Identity.Child(new LocalPose(new float3(0f, place, 0f), quaternion.Euler(0.4f, 1.2f, -0.7f), scale));
            float lost = 3e-6f * math.max(place, 3f * scale) / scale;
            LocalPose scene = kWritten;
            scene.Position.x += lost;
            AssertSame(kAnimated, TakeInput(scene, BoneInput.Animated, out LocalPose animated, out PoseParts parts, above: above));
            AssertSame(kAnimated, animated);
            Assert.AreEqual(PoseParts.None, parts);

            scene.Position.x = kWritten.Position.x + 5f * lost;
            Assert.AreEqual(scene.Position, TakeInput(scene, BoneInput.Animated, out _, out parts, above: above).Position);
            Assert.AreEqual(PoseParts.Position, parts);
        }

        // Something that adds a little in every frame has to get somewhere.
        [Test]
        public void SmallChangesOfABoneThatHasNotMovedAreAnAnimation()
        {
            LocalPose scene = kWritten;
            scene.Position.x += 1e-6f;
            scene.Rotation.value.x += 1e-6f;
            LocalPose input = TakeInput(scene, BoneInput.Animated, out LocalPose animated, out PoseParts parts, last: kWritten, above: WorldPose.Identity);
            Assert.AreEqual(scene.Position, input.Position);
            Assert.AreEqual(scene, animated);
            Assert.AreEqual(PoseParts.Position | PoseParts.Rotation, parts);
        }

        // Only what goes through the world is rounded.
        [Test]
        public void EveryOtherPositionIsAnAnimation([Values("Nothing above", "No size")] string what)
        {
            LocalPose scene = kWritten;
            scene.Position.x += 1e-6f;
            WorldPose above = WorldPose.Identity.Child(new LocalPose(5f, quaternion.identity, what == "No size" ? new float3(0f, 1f, 1f) : 1f));
            LocalPose input = TakeInput(scene, BoneInput.Animated, out _, out PoseParts parts, above: what == "Nothing above" ? (WorldPose?)null : above);
            Assert.AreEqual(scene.Position, input.Position);
            Assert.AreEqual(PoseParts.Position, parts);
        }

        private static LocalPose Pose(float value) => new LocalPose(value, quaternion.RotateX(0.1f * value), 10f * value);

        private static LocalPose TakeInput(
            LocalPose scene, BoneInput input, out LocalPose animated, out PoseParts parts, PoseParts blended = PoseParts.None, WorldPose? above = null,
            LocalPose? last = null)
        {
            // The bone, and what is above it.
            using var nodes = Array(
                new NodeRecord { Parent = above.HasValue ? 1 : -1, Constrained = blended, Blended = blended }, new NodeRecord { Parent = -1 });
            using var bones = Array(new Bone { Node = 0, Input = input });
            using var objects = new NativeArray<WorldObject>(0, Allocator.TempJob);
            using var mirror = new NativeArray<float3>(0, Allocator.TempJob);
            using var world = Array(WorldPose.Identity, above ?? WorldPose.Identity);
            using var rest = Array(kRest);
            using var scenes = Array(scene);
            using var written = Array(kWritten);
            using var animations = Array(last ?? kAnimated);
            using var inputs = Array(LocalPose.Identity);
            using var allParts = Array(PoseParts.None);
            new TakeInputJob
            {
                Bones = bones,
                WorldObjects = objects,
                Nodes = nodes,
                Rest = rest,
                Scene = scenes,
                Written = written,
                Animated = animations,
                Mirror = mirror,
                InputLocal = inputs,
                AnimatedParts = allParts,
                World = world
            }.Execute();
            animated = animations[0];
            parts = allParts[0];
            return inputs[0];
        }

        private static NativeArray<T> Array<T>(params T[] items) where T : struct => new NativeArray<T>(items, Allocator.TempJob);

        private static void AssertSame(LocalPose expected, LocalPose actual)
        {
            Assert.Less(math.distance(expected.Position, actual.Position), 1e-5f, "Position");
            Assert.Less(math.distance(expected.Rotation.value, actual.Rotation.value), 1e-5f, "Rotation");
            Assert.Less(math.distance(expected.Scale, actual.Scale), 1e-5f, "Scale");
        }
    }
}
