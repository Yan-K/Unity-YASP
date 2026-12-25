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

        // Writing back what was read normalizes it again. It still counts as an animation for everything else.
        [Test]
        public void TheLastBitsOfARotationAreNoAnimationToBlendWith()
        {
            LocalPose scene = kWritten;
            scene.Rotation.value.x += 3e-7f;
            AssertSame(kAnimated, TakeInput(scene, BoneInput.Animated, out LocalPose animated, out PoseParts parts, PoseParts.Rotation));
            AssertSame(kAnimated, animated);
            Assert.AreEqual(PoseParts.Rotation, parts);
            LocalPose expected = kAnimated;
            expected.Rotation = scene.Rotation;
            AssertSame(expected, TakeInput(scene, BoneInput.Animated, out _, out _, PoseParts.Position));
            scene.Rotation.value.x += 1e-5f;
            expected.Rotation = scene.Rotation;
            AssertSame(expected, TakeInput(scene, BoneInput.Animated, out _, out _, PoseParts.Rotation));
        }

        private static LocalPose Pose(float value) => new LocalPose(value, quaternion.RotateX(0.1f * value), 10f * value);

        private static LocalPose TakeInput(
            LocalPose scene, BoneInput input, out LocalPose animated, out PoseParts parts, PoseParts blended = PoseParts.None)
        {
            using var nodes = Array(new NodeRecord { Parent = -1, Constrained = blended, Blended = blended });
            using var bones = Array(new Bone { Node = 0, Input = input });
            using var objects = new NativeArray<WorldObject>(0, Allocator.TempJob);
            using var mirror = new NativeArray<float3>(0, Allocator.TempJob);
            using var world = new NativeArray<WorldPose>(1, Allocator.TempJob);
            using var rest = Array(kRest);
            using var scenes = Array(scene);
            using var written = Array(kWritten);
            using var animations = Array(kAnimated);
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

        private static NativeArray<T> Array<T>(T item) where T : struct => new NativeArray<T>(new[] { item }, Allocator.TempJob);

        private static void AssertSame(LocalPose expected, LocalPose actual)
        {
            Assert.Less(math.distance(expected.Position, actual.Position), 1e-5f, "Position");
            Assert.Less(math.distance(expected.Rotation.value, actual.Rotation.value), 1e-5f, "Rotation");
            Assert.Less(math.distance(expected.Scale, actual.Scale), 1e-5f, "Scale");
        }
    }
}
