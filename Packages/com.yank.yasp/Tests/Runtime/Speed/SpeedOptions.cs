using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs.LowLevel.Unsafe;

namespace YanK.Yasp.Tests.Speed
{
    // What the editor only does to find mistakes is off until this is disposed, as a build doesn't do it either.
    internal sealed class SpeedOptions : IDisposable
    {
        private readonly bool _burst = JobsUtility.JobCompilerEnabled;
        private readonly bool _debugger = JobsUtility.JobDebuggerEnabled;
        private readonly bool _synchronous = BurstCompiler.Options.EnableBurstCompileSynchronously;
        private readonly bool _checks = BurstCompiler.Options.EnableBurstSafetyChecks;
        private readonly NativeLeakDetectionMode _leaks = NativeLeakDetection.Mode;

        public SpeedOptions()
        {
            JobsUtility.JobDebuggerEnabled = false;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.Disabled;

            // Otherwise the first frames would run without Burst while it is still compiling.
            BurstCompiler.Options.EnableBurstCompileSynchronously = true;
            BurstCompiler.Options.EnableBurstSafetyChecks = false;
        }

        // Not when Unity was started with --burst-disable-compilation.
        public static bool HasBurst => BurstCompiler.IsEnabled;

        public bool UseBurst
        {
            set => JobsUtility.JobCompilerEnabled = value;
        }

        // Without any worker, the main thread runs all jobs while it waits for them.
        public bool UseWorkers
        {
            set
            {
                if (value) JobsUtility.ResetJobWorkerCount();
                else JobsUtility.JobWorkerCount = 0;
            }
        }

        public void Dispose()
        {
            UseWorkers = true;
            JobsUtility.JobCompilerEnabled = _burst;
            JobsUtility.JobDebuggerEnabled = _debugger;
            NativeLeakDetection.Mode = _leaks;
            BurstCompiler.Options.EnableBurstCompileSynchronously = _synchronous;
            BurstCompiler.Options.EnableBurstSafetyChecks = _checks;
        }
    }
}
