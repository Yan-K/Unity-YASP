using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
using YanK.Yasp.Core;
using Object = UnityEngine.Object;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Tests.Driver
{
    // What WriteTransformsJob remembers for the next frame. Every comparison here is exact, as the next frame takes any other number for an
    // animation.
    public class WriteTransformsTests : DriverFixture
    {
        [Flags]
        public enum Changes
        {
            Nothing = 0,
            Position = 1,
            Rotation = 2,
            Scale = 4
        }

        private const int kBones = 20;

        // The rotations are a little longer or shorter than 1, so Unity never keeps them as they are.
        [Test]
        public void WhatItRemembersIsWhatTheSceneHas(
            [Values(Changes.Nothing, Changes.Position, Changes.Rotation, Changes.Scale, Changes.Position | Changes.Rotation, Changes.Position | Changes.Scale,
                Changes.Rotation | Changes.Scale, Changes.Position | Changes.Rotation | Changes.Scale)] Changes changes)
        {
            var random = new Random(3);
            Transform[] bones = NewBones(ref random);
            using var link = new Link(bones);
            for (int frame = 0; frame < 30; frame++)
            {
                NativeArray<LocalPose> scene = link.Job.Scene, output = link.Job.OutputLocal;
                for (int i = 0; i < kBones; i++)
                {
                    scene[i] = output[i] = TransformLink.ReadLocal(bones[i]);
                    LocalPose pose = scene[i];
                    if ((changes & Changes.Position) != 0) pose.Position += random.NextFloat3(-0.1f, 0.1f);
                    if ((changes & Changes.Rotation) != 0) pose.Rotation = random.NextFloat(0.9999f, 1.0001f) * random.NextQuaternionRotation().value;
                    if ((changes & Changes.Scale) != 0) pose.Scale *= random.NextFloat3(0.9f, 1.1f);
                    output[i] = pose;
                }
                link.Job.Schedule(link.Transforms).Complete();
                for (int i = 0; i < kBones; i++)
                {
                    LocalPose shown = TransformLink.ReadLocal(bones[i]);
                    Assert.AreEqual(shown, link.Job.Written[i], $"Frame {frame}, bone {i}");
                    if ((changes & Changes.Position) != 0) Assert.AreEqual(output[i].Position, shown.Position, $"Frame {frame}, bone {i}");
                    if ((changes & Changes.Scale) != 0) Assert.AreEqual(output[i].Scale, shown.Scale, $"Frame {frame}, bone {i}");
                    if ((changes & Changes.Rotation) != 0) AssertSame(math.normalize(output[i].Rotation), shown.Rotation, $"Frame {frame}, bone {i}");
                }
            }
        }

        // With ScheduleReadOnly, which also comes to objects that are gone.
        [Test]
        public void ABoneThatIsGoneIsLeftOut()
        {
            var random = new Random(4);
            Transform[] bones = NewBones(ref random);
            using var link = new Link(bones);
            NativeArray<LocalPose> scene = link.Job.Scene, output = link.Job.OutputLocal, written = link.Job.Written;
            for (int i = 0; i < kBones; i++)
            {
                scene[i] = written[i] = TransformLink.ReadLocal(bones[i]);
                output[i] = new LocalPose(random.NextFloat3(), random.NextQuaternionRotation(), 2f);
            }
            for (int i = 0; i < kBones; i += 5) Object.DestroyImmediate(bones[i].gameObject);
            link.Job.ScheduleReadOnly(link.Transforms, 1).Complete();
            for (int i = 0; i < kBones; i++)
            {
                Assert.AreEqual(scene[i], link.Job.Written[i], $"Bone {i}");
                Assert.AreEqual(0f, link.Job.SinceMoved[i], $"Bone {i}");
            }
        }

        private Transform[] NewBones(ref Random random)
        {
            var bones = new Transform[kBones];
            for (int i = 0; i < kBones; i++)
            {
                bones[i] = New("Bone " + i, i % 5 == 0 ? null : bones[i - 1]);
                bones[i].localPosition = random.NextFloat3(-1f, 1f);
                bones[i].localRotation = random.NextQuaternionRotation();
                bones[i].localScale = random.NextFloat3(0.5f, 2f);
            }
            return bones;
        }

        // The job with a node for each bone.
        private sealed class Link : IDisposable
        {
            public readonly WriteTransformsJob Job;
            public TransformAccessArray Transforms;

            public Link(Transform[] bones)
            {
                Transforms = new TransformAccessArray(bones);
                Job = new WriteTransformsJob
                {
                    Bones = new NativeArray<Bone>(bones.Length, Allocator.Persistent),
                    Scene = new NativeArray<LocalPose>(bones.Length, Allocator.Persistent),
                    OutputLocal = new NativeArray<LocalPose>(bones.Length, Allocator.Persistent),
                    Written = new NativeArray<LocalPose>(bones.Length, Allocator.Persistent),
                    SinceMoved = new NativeArray<float>(bones.Length, Allocator.Persistent),
                    DeltaTime = kStep
                };
                NativeArray<Bone> nodes = Job.Bones;
                for (int i = 0; i < bones.Length; i++) nodes[i] = new Bone { Node = i, Input = BoneInput.Rest };
            }

            public void Dispose()
            {
                Transforms.Dispose();
                Job.Bones.Dispose();
                Job.Scene.Dispose();
                Job.OutputLocal.Dispose();
                Job.Written.Dispose();
                Job.SinceMoved.Dispose();
            }
        }
    }
}
