using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace YanK.Yasp.Tests.Speed
{
    // How long the same thing took each time, in milliseconds.
    public sealed class Samples
    {
        private readonly List<double> _times;

        // With enough room, adding one creates no garbage between two frames that are measured.
        public Samples(int capacity) => _times = new List<double>(capacity);

        public int Count => _times.Count;

        public double Median => At(50);

        public double P95 => At(95);

        public static double Time(Action action)
        {
            long start = Stopwatch.GetTimestamp();
            action();
            return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        }

        public void Add(double milliseconds) => _times.Add(milliseconds);

        // The shortest time that this many percent of all didn't exceed.
        private double At(int percent)
        {
            var sorted = new List<double>(_times);
            sorted.Sort();
            return sorted[Math.Max(0, (percent * sorted.Count + 99) / 100 - 1)];
        }
    }
}
