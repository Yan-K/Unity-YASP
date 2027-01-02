using System.Linq;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // The Burst and Mathematics dependencies work in this Unity version.
    public class BurstTests
    {
        [Test]
        public void JobAddsUpPoints()
        {
            RunJob(out float3 sum, out _);
            Assert.AreEqual(new float3(4950, 9900, -4950), sum);
        }

        [Test]
        public void JobIsCompiledByBurst()
        {
            if (!BurstCompiler.IsEnabled) Assert.Ignore("Burst is turned off in this editor.");
            RunJob(out _, out bool compiled);
            Assert.IsTrue(compiled);
        }

        // Other tools call it in their own jobs. Burst rounds differently.
        [Test]
        public void AConstraintFollowerWorksInAJob([Values] ConstraintKind kind)
        {
            if (!BurstCompiler.IsEnabled) Assert.Ignore("Burst is turned off in this editor.");
            const int kFrames = 64;
            using var first = new NativeArray<LocalPose>(kFrames, Allocator.TempJob);
            using var second = new NativeArray<LocalPose>(kFrames, Allocator.TempJob);
            using var animated = new NativeArray<LocalPose>(kFrames, Allocator.TempJob);
            using var results = new NativeArray<LocalPose>(kFrames, Allocator.TempJob);
            using var follows = new NativeArray<bool>(kFrames, Allocator.TempJob);
            using var compiledFlags = new NativeArray<int>(kFrames, Allocator.TempJob);
            var random = new Random(1);
            foreach (NativeArray<LocalPose> poses in new[] { first, second, animated })
            {
                NativeArray<LocalPose> writable = poses;
                for (int i = 0; i < kFrames; i++)
                    writable[i] = new LocalPose(random.NextFloat3(-2f, 2f), random.NextQuaternionRotation(), random.NextFloat3(0.3f, 2f));
            }

            ConstraintSettings settings = ConstraintSettings.Default;
            settings.Options = ConstraintOptions.TargetIsAnimated;
            settings.Offset = new LocalPose(0.1f, quaternion.RotateX(0.3f), 1.5f);
            settings.UpMode = UpMode.TowardNode;
            var job = new FollowerJob
            {
                Kind = kind, Settings = settings, Parent = WorldPose.Identity.Child(new LocalPose(1f, quaternion.RotateY(0.5f), new float3(1f, 2f, 0.5f))),
                First = first, Second = second, Animated = animated, Results = results, Follows = follows, Compiled = compiledFlags
            };
            job.Schedule(kFrames, 8).Complete();
            LocalPose[] burst = results.ToArray();
            for (int i = 0; i < kFrames; i++)
            {
                Assert.AreEqual(1, compiledFlags[i], "Compiled by Burst");
                Assert.IsTrue(follows[i], $"Frame {i}");
                job.Execute(i);
                PoseAssert.Near(results[i].Position, burst[i].Position, 1e-4f, $"Position in frame {i}");
                PoseAssert.Near(results[i].Rotation, burst[i].Rotation, 1e-4f, $"Rotation in frame {i}");
                PoseAssert.Near(results[i].Scale, burst[i].Scale, 1e-4f, $"Scale in frame {i}");
            }
        }

        private static void RunJob(out float3 sum, out bool compiled)
        {
            using var points = new NativeArray<float3>(Enumerable.Range(0, 100).Select(i => new float3(i, 2 * i, -i)).ToArray(), Allocator.TempJob);
            using var sums = new NativeArray<float3>(1, Allocator.TempJob);
            using var compiledFlags = new NativeArray<int>(1, Allocator.TempJob);
            new SumJob { Points = points, Sum = sums, Compiled = compiledFlags }.Schedule().Complete();
            sum = sums[0];
            compiled = compiledFlags[0] == 1;
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct SumJob : IJob
        {
            [ReadOnly] public NativeArray<float3> Points;
            public NativeArray<float3> Sum;
            public NativeArray<int> Compiled;

            public void Execute()
            {
                float3 sum = float3.zero;
                for (int i = 0; i < Points.Length; i++) sum += Points[i];
                Sum[0] = sum;

                int compiled = 1;
                ClearWithoutBurst(ref compiled);
                Compiled[0] = compiled;
            }

            [BurstDiscard]
            private static void ClearWithoutBurst(ref int compiled) => compiled = 0;
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct FollowerJob : IJobParallelFor
        {
            public ConstraintKind Kind;
            public ConstraintSettings Settings;
            public WorldPose Parent;
            [ReadOnly] public NativeArray<LocalPose> First;
            [ReadOnly] public NativeArray<LocalPose> Second;
            [ReadOnly] public NativeArray<LocalPose> Animated;
            public NativeArray<LocalPose> Results;
            public NativeArray<bool> Follows;
            public NativeArray<int> Compiled;

            public void Execute(int frame)
            {
                LocalPose first = First[frame], second = Second[frame];
                var follower = new ConstraintFollower(Kind);
                if (Kind == ConstraintKind.Scale)
                {
                    follower.AddScale(first.Scale, 1f);
                    follower.AddScale(second.Scale, 0.4f);
                }
                else if (Kind == ConstraintKind.Parent)
                {
                    follower.Add(new RigidTransform(first.Rotation, first.Position), 1f, new RigidTransform(quaternion.RotateZ(0.2f), 0.3f));
                    follower.Add(new RigidTransform(second.Rotation, second.Position), 0.4f, RigidTransform.identity);
                }
                else
                {
                    follower.Add(new RigidTransform(first.Rotation, first.Position), 1f);
                    follower.Add(new RigidTransform(second.Rotation, second.Position), 0.4f);
                }
                follower.SetUpNode(new RigidTransform(quaternion.identity, new float3(0f, 9f, 0f)));

                SimErrors errors = SimErrors.None;
                Follows[frame] = follower.TrySolve(Settings, 0.8f, Parent, Animated[frame], out LocalPose result, ref errors);
                Results[frame] = result;

                int compiled = 1;
                ClearWithoutBurst(ref compiled);
                Compiled[frame] = compiled;
            }

            [BurstDiscard]
            private static void ClearWithoutBurst(ref int compiled) => compiled = 0;
        }
    }
}
