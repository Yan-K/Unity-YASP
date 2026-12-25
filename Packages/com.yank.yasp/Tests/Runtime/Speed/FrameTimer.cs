using System;
using Unity.Profiling;

namespace YanK.Yasp.Tests.Speed
{
    // Times YaspSimulation.Simulate. Only once in each frame of the engine: the recorders add up everything in a frame, and only
    // know it when that is over.
    internal sealed class FrameTimer : IDisposable
    {
        private const float kStep = 1f / 60f;

        private readonly ProfilerRecorder _check = Record(FrameMarkers.Check);
        private readonly ProfilerRecorder _rebuild = Record(FrameMarkers.Rebuild);
        private readonly ProfilerRecorder _prepare = Record(FrameMarkers.Prepare);
        private readonly ProfilerRecorder _schedule = Record(FrameMarkers.Schedule);
        private readonly ProfilerRecorder _wait = Record(FrameMarkers.Wait);
        private readonly Action _simulate = () => YaspSimulation.Simulate(kStep);
        private double _total;

        // These are for the last frame.
        public double Check => Milliseconds(_check);
        public double Rebuild => Milliseconds(_rebuild);
        public double Prepare => Milliseconds(_prepare);
        public double Schedule => Milliseconds(_schedule);
        public double Wait => Milliseconds(_wait);

        public void Simulate() => _total = Samples.Time(_simulate);

        // In the frame after Simulate. Only what the row has samples for.
        public void AddTo(SpeedRow row)
        {
            row.Total.Add(_total);
            row.Main?.Add(_total - Wait);
            row.Wait?.Add(Wait);
            row.Jobs?.Add(Schedule + Wait);
            row.Check?.Add(Check);
            row.Rebuild?.Add(Rebuild);
            row.Prepare?.Add(Prepare);
            row.Schedule?.Add(Schedule);
        }

        public void Dispose()
        {
            _check.Dispose();
            _rebuild.Dispose();
            _prepare.Dispose();
            _schedule.Dispose();
            _wait.Dispose();
        }

        private static ProfilerRecorder Record(ProfilerMarker marker) =>
            new ProfilerRecorder(marker, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately);

        private static double Milliseconds(in ProfilerRecorder recorder) => recorder.LastValue * 1e-6;
    }
}
