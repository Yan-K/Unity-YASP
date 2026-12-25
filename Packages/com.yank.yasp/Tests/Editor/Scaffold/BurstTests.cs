using System.Linq;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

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
    }
}
