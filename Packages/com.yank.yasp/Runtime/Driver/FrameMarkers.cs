using Unity.Profiling;
using Unity.Scripting.LifecycleManagement;

namespace YanK.Yasp
{
    // The parts of a frame on the main thread, for the Profiler and the speed tests. Release builds leave them out.
    [NoAutoStaticsCleanup]
    internal static class FrameMarkers
    {
        // Looking for what has changed in the scene.
        public static readonly ProfilerMarker Check = new ProfilerMarker("YASP.Check");

        public static readonly ProfilerMarker Rebuild = new ProfilerMarker("YASP.Rebuild");

        // Taking over the settings of the components. Without global colliders, also scheduling everything but the jobs that write.
        public static readonly ProfilerMarker Prepare = new ProfilerMarker("YASP.Prepare");

        public static readonly ProfilerMarker Schedule = new ProfilerMarker("YASP.Schedule");

        // For the jobs. The main thread can also run some of them here.
        public static readonly ProfilerMarker Wait = new ProfilerMarker("YASP.Wait");
    }
}
