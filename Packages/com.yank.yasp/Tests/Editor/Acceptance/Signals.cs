using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    internal struct Extremum
    {
        public double Time;
        public double Value;
    }

    // x = constant + Cos * cos(2 pi f t) + Sin * sin(2 pi f t)
    internal struct SineFit
    {
        public double Cos;
        public double Sin;
        // Root mean square of what the sine doesn't explain.
        public double Residual;

        public double Amplitude => Math.Sqrt(Cos * Cos + Sin * Sin);
    }

    internal static class Signals
    {
        // Turning points that the signal moves away from by more than threshold. The start and the end never count.
        public static List<Extremum> Extrema(double[] times, double[] values, double threshold)
        {
            var found = new List<Extremum>();
            int low = 0, high = 0, direction = 0;
            for (int i = 1; i < values.Length; i++)
            {
                if (values[i] > values[high]) high = i;
                if (values[i] < values[low]) low = i;
                if (direction <= 0 && values[i] > values[low] + threshold)
                {
                    if (direction < 0) found.Add(Refine(times, values, low));
                    direction = 1;
                    high = i;
                }
                else if (direction >= 0 && values[i] < values[high] - threshold)
                {
                    if (direction > 0) found.Add(Refine(times, values, high));
                    direction = -1;
                    low = i;
                }
            }
            return found;
        }

        public static SineFit FitSine(double[] times, double[] values, double frequency)
        {
            double speed = 2 * math.PI_DBL * frequency;
            var matrix = new double3x3();
            double3 right = 0;
            for (int i = 0; i < values.Length; i++)
            {
                var row = new double3(1, Math.Cos(speed * times[i]), Math.Sin(speed * times[i]));
                matrix += new double3x3(row * row.x, row * row.y, row * row.z);
                right += row * values[i];
            }
            double3 x = math.mul(math.inverse(matrix), right);
            double squares = 0;
            for (int i = 0; i < values.Length; i++)
            {
                double error = x.x + x.y * Math.Cos(speed * times[i]) + x.z * Math.Sin(speed * times[i]) - values[i];
                squares += error * error;
            }
            return new SineFit { Cos = x.y, Sin = x.z, Residual = Math.Sqrt(squares / values.Length) };
        }

        // The frequency between low and high with the smallest residual.
        public static double FindFrequency(double[] times, double[] values, double low, double high)
        {
            double golden = (Math.Sqrt(5) - 1) / 2;
            for (int i = 0; i < 40; i++)
            {
                double a = high - golden * (high - low), b = low + golden * (high - low);
                if (FitSine(times, values, a).Residual < FitSine(times, values, b).Residual) high = b;
                else low = a;
            }
            return (low + high) / 2;
        }

        // The top of the parabola through the point and its neighbors, as the real peak is between two frames.
        private static Extremum Refine(double[] times, double[] values, int at)
        {
            var peak = new Extremum { Time = times[at], Value = values[at] };
            if (at == 0 || at == values.Length - 1) return peak;
            double before = times[at - 1] - times[at], after = times[at + 1] - times[at];
            if (before == 0 || after == 0) return peak;
            double left = (values[at - 1] - values[at]) / before, right = (values[at + 1] - values[at]) / after;
            double curve = (right - left) / (after - before), slope = left - curve * before;
            if (curve == 0) return peak;
            double offset = -slope / (2 * curve);
            return new Extremum { Time = peak.Time + offset, Value = peak.Value + slope * offset / 2 };
        }
    }
}
