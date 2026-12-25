using System;
using System.Collections.Generic;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // Positions are divided by Skeleton.Unit, rotations are in degrees. The JSON files use the same names in camelCase.
    internal enum Metric
    {
        PositionMax,
        PositionP95,
        PositionRms,
        RotationMax,
        SwingMax,
        TwistMax,
        // Frames. Positive when the simulation is late.
        TimeShift,
        // PositionRms after taking out TimeShift.
        AlignedRms,
        // Relative errors of the swing after the input has stopped. Decay is the size of one swing compared with the one before.
        Period,
        Decay,
        // Relative error and degrees of the answer to a sine input.
        Gain,
        Phase,
        // Average of the last half second, when the measured bones have settled.
        RestPosition,
        RestRotation,
        // How much farther than measured a bone bends away from its rest pose.
        LimitExcess,
        // How much the deepest place of a bone in a collider differs from the measured one.
        Penetration,
        // The part of the position error that changes with the frame rate.
        FpsDifference
    }

    internal static class Metrics
    {
        public static readonly Metric[] All = (Metric[])Enum.GetValues(typeof(Metric));

        public static string Name(this Metric metric) => Json.CamelCase(metric.ToString());

        // A JSON object with a number for each metric in it.
        public static Dictionary<Metric, double> Read(Json json)
        {
            var values = new Dictionary<Metric, double>();
            foreach (Metric metric in All)
            {
                Json value = json.Optional(metric.Name());
                if (value != null) values.Add(metric, value.Number);
            }
            json.RejectOthers();
            return values;
        }
    }

    // Only error numbers, so it's safe to show for a validate case.
    internal sealed class CaseErrors
    {
        // A metric that is in neither of these wasn't measured.
        public readonly Dictionary<Metric, double> Values = new Dictionary<Metric, double>();
        // Metrics that the measured motion says nothing about, such as the period of a bone that doesn't swing.
        public readonly HashSet<Metric> NotApplicable = new HashSet<Metric>();
        // Noise of the recording in the units of the metrics.
        public double PositionNoise;
        public double RotationNoise;
        // The error keeps growing after the input has stopped.
        public bool Grows;

        // Null means not applicable.
        public double? this[Metric metric]
        {
            get => Values.TryGetValue(metric, out double value) ? value : (double?)null;
            set
            {
                if (value.HasValue)
                {
                    Values[metric] = value.Value;
                    NotApplicable.Remove(metric);
                }
                else
                {
                    Values.Remove(metric);
                    NotApplicable.Add(metric);
                }
            }
        }

        public double Noise(Metric metric)
        {
            switch (metric)
            {
                case Metric.PositionMax:
                case Metric.PositionP95:
                case Metric.PositionRms:
                case Metric.AlignedRms:
                case Metric.RestPosition:
                case Metric.Penetration:
                case Metric.FpsDifference:
                    return PositionNoise;
                case Metric.RotationMax:
                case Metric.SwingMax:
                case Metric.TwistMax:
                case Metric.RestRotation:
                case Metric.LimitExcess:
                    return RotationNoise;
                default:
                    return 0;
            }
        }
    }
}
