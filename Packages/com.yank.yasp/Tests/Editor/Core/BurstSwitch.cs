using System;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace YanK.Yasp.Editor.Tests
{
    public enum RunMode
    {
        // Calls the jobs directly on this thread.
        Direct,
        JobsWithoutBurst,
        JobsWithBurst
    }

    // Turns Burst on or off for jobs until it is disposed, and checks that it really happened.
    public sealed class BurstSwitch : IDisposable
    {
        private readonly bool _enabled = JobsUtility.JobCompilerEnabled;
        private readonly bool _synchronous = BurstCompiler.Options.EnableBurstCompileSynchronously;

        public BurstSwitch(RunMode mode)
        {
            if (mode == RunMode.Direct) return;
            bool burst = mode == RunMode.JobsWithBurst;
            // Not Assume: Unity ends with an error when a test is inconclusive.
            if (burst && !BurstCompiler.IsEnabled) Assert.Ignore("Burst is turned off in this editor.");
            JobsUtility.JobCompilerEnabled = burst;

            // Otherwise the first frames would run without Burst while it is still compiling.
            BurstCompiler.Options.EnableBurstCompileSynchronously = true;

            using var compiled = new NativeArray<int>(1, Allocator.TempJob);
            new ProbeJob { Compiled = compiled }.Schedule().Complete();
            bool worked = compiled[0] == (burst ? 1 : 0);
            if (!worked) Dispose();
            Assert.IsTrue(worked, "Burst could not be switched " + (burst ? "on." : "off."));
        }

        public void Dispose()
        {
            JobsUtility.JobCompilerEnabled = _enabled;
            BurstCompiler.Options.EnableBurstCompileSynchronously = _synchronous;
        }

        [BurstCompile]
        private struct ProbeJob : IJob
        {
            public NativeArray<int> Compiled;

            public void Execute()
            {
                int compiled = 1;
                ClearWithoutBurst(ref compiled);
                Compiled[0] = compiled;
            }

            [BurstDiscard]
            private static void ClearWithoutBurst(ref int compiled) => compiled = 0;
        }
    }
}
