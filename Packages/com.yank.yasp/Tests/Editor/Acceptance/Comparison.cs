using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // Compares a simulated motion with the measured one. Whether a metric applies depends on the measurement,
    // so a wrong simulation can't turn a check off.
    internal sealed class Comparison
    {
        private const int kMaxShift = 5;
        // Position, rotation and scale of a driven node.
        private const int kChannels = 10;
        private const double kRestSeconds = 0.5;
        // A bone that still moves by more than this part of its unit has no rest pose yet.
        private const float kRestMotion = 0.01f;
        // Relative error when only one of the two motions swings.
        private const double kCompletelyDifferent = 1;
        // Nobody sees movements below this part of the unit. The noise can be 0, and then they could be rounding errors.
        private const double kSmallestMotion = 0.0001;

        public readonly CaseErrors Errors = new CaseErrors();
        public readonly Skeleton Skeleton;
        // Where PositionMax is.
        public int WorstFrame { get; private set; }
        public int WorstBone { get; private set; }

        private readonly MeasuredCase _case;
        private readonly CaseInput _input;
        private readonly Trajectory _measured;
        private readonly Trajectory _simulated;
        private readonly double[] _times;
        private readonly int _restFrom;
        // First and last frame with a driven pose that differs from the frame before. Both are 0 when none does.
        private readonly int _firstChange;
        private readonly int _lastChange;
        // From this frame on there are no changes and no events, so the bones are left to themselves.
        private readonly int _freeFrom;

        public Comparison(MeasuredCase measuredCase, Trajectory simulated)
        {
            _case = measuredCase;
            _input = measuredCase.Input;
            _measured = measuredCase.Measured;
            _simulated = simulated;
            _times = _input.Times();
            _restFrom = Array.FindIndex(_times, time => time >= _times[_times.Length - 1] - kRestSeconds);
            for (int frame = 1; frame < _input.Frames; frame++)
            {
                if (!InputChanges(frame)) continue;
                if (_firstChange == 0) _firstChange = frame;
                _lastChange = frame;
            }
            _freeFrom = _input.Events.Select(change => change.Frame).Append(_lastChange).Max();

            Skeleton = new Skeleton(_input);
            Errors.PositionNoise = _case.PositionNoise / Skeleton.Unit.Min();
            Errors.RotationNoise = _case.RotationNoise;
            MeasurePositions();
            MeasureRotations();
            MeasureTimeShift();
            MeasureFreeSwing();
            MeasureSineAnswer();
            MeasureRest();
            MeasureLimits();
            MeasurePenetration();
            // Until MeasureFpsDifference, as it needs another case.
            Errors[Metric.FpsDifference] = null;
        }

        // Compares the position errors with those of the same motion at another frame rate.
        public void MeasureFpsDifference(Comparison other)
        {
            if (!BoneNames.SequenceEqual(other.BoneNames)) throw new DataSetException($"{_case.Id} and {other._case.Id} are in one group but observe different nodes");
            double squares = 0;
            int count = 0, next = 1;
            for (int frame = _case.CompareFrom; frame < _input.Frames; frame++)
            {
                double time = _times[frame];
                while (next < other._times.Length && other._times[next] < time) next++;
                if (next >= other._times.Length) break;
                double from = other._times[next - 1], to = other._times[next];
                if (next - 1 < other._case.CompareFrom || time < from) continue;
                float blend = to > from ? (float)((time - from) / (to - from)) : 0;
                for (int bone = 0; bone < _measured.Bones; bone++)
                {
                    float3 otherError = math.lerp(other.PositionError(next - 1, bone), other.PositionError(next, bone), blend);
                    squares += math.lengthsq(PositionError(frame, bone) - otherError);
                    count++;
                }
            }
            if (count == 0) throw new DataSetException($"{_case.Id} and {other._case.Id} are in one group but have no time in common");
            Errors[Metric.FpsDifference] = Math.Sqrt(squares / count);
        }

        private double SmallestMotion => Math.Max(Errors.PositionNoise, kSmallestMotion);

        private IEnumerable<string> BoneNames => _input.ObservedNodes.Select(node => _input.Nodes[node].Name);

        private float3 PositionError(int frame, int bone) => (_simulated[frame, bone].pos - _measured[frame, bone].pos) / Skeleton.Unit[bone];

        private void MeasurePositions()
        {
            int bones = _measured.Bones;
            var distances = new float[(_input.Frames - _case.CompareFrom) * bones];
            for (int i = 0; i < distances.Length; i++) distances[i] = math.length(PositionError(_case.CompareFrom + i / bones, i % bones));

            float max = distances.Max();
            int worst = Array.IndexOf(distances, max);
            WorstFrame = _case.CompareFrom + worst / bones;
            WorstBone = worst % bones;
            Errors[Metric.PositionMax] = max;
            Errors[Metric.PositionRms] = Rms(distances, 0, distances.Length);
            Errors.Grows = ErrorGrows(distances);
            Array.Sort(distances);
            Errors[Metric.PositionP95] = distances[(int)Math.Ceiling(distances.Length * 0.95) - 1];
        }

        // Compares thirds of the time without input, as errors come and go with the input.
        private bool ErrorGrows(float[] distances)
        {
            int from = math.max(_freeFrom, _case.CompareFrom);
            if (from >= _restFrom) return false;
            int start = (from - _case.CompareFrom) * _measured.Bones, third = (distances.Length - start) / 3;
            double first = Rms(distances, start, third), second = Rms(distances, start + third, third), last = Rms(distances, start + 2 * third, third);
            return first < second && second < last && last > 2 * first && last > 3 * SmallestMotion;
        }

        private void MeasureRotations()
        {
            double angle = 0, swing = 0, twist = 0;
            for (int frame = _case.CompareFrom; frame < _input.Frames; frame++)
            {
                for (int bone = 0; bone < _measured.Bones; bone++)
                {
                    quaternion error = math.mul(math.inverse(_measured[frame, bone].rot), _simulated[frame, bone].rot);
                    angle = Math.Max(angle, Angle(error));
                    swing = Math.Max(swing, Swing(error, Skeleton.Axis[bone]));
                    twist = Math.Max(twist, Twist(error, Skeleton.Axis[bone]));
                }
            }
            Errors[Metric.RotationMax] = angle;
            Errors[Metric.SwingMax] = Skeleton.HasFixedAxes ? swing : (double?)null;
            Errors[Metric.TwistMax] = Skeleton.HasFixedAxes ? twist : (double?)null;
        }

        private void MeasureTimeShift()
        {
            Errors[Metric.TimeShift] = null;
            Errors[Metric.AlignedRms] = null;
            // The same frames for every shift, otherwise their errors can't be compared.
            int from = math.max(_case.CompareFrom, kMaxShift), to = _input.Frames - kMaxShift;
            if (to - from < 2 * kMaxShift) return;
            // The movement in a quarter of a frame has to be visible above the noise.
            if (0.25 * MeasuredMotion(from, to) <= SmallestMotion) return;

            double best = double.PositiveInfinity, shift = 0;
            // From the middle outwards, so that the smallest shift wins when several fit.
            foreach (int whole in Enumerable.Range(-kMaxShift, 2 * kMaxShift).OrderBy(i => Math.Abs(i + 0.5)))
            {
                // Between two frames the error is |a + fraction * b|², which has one lowest point.
                double aa = 0, ab = 0, bb = 0;
                for (int frame = from; frame < to; frame++)
                {
                    for (int bone = 0; bone < _measured.Bones; bone++)
                    {
                        float3 a = (_simulated[frame + whole, bone].pos - _measured[frame, bone].pos) / Skeleton.Unit[bone];
                        float3 b = (_simulated[frame + whole + 1, bone].pos - _simulated[frame + whole, bone].pos) / Skeleton.Unit[bone];
                        aa += math.lengthsq(a);
                        ab += math.dot(a, b);
                        bb += math.lengthsq(b);
                    }
                }
                double fraction = bb > 0 ? math.clamp(-ab / bb, 0, 1) : 0;
                double squares = Math.Max(0, aa + fraction * (2 * ab + fraction * bb));
                if (squares >= best) continue;
                best = squares;
                shift = whole + fraction;
            }
            Errors[Metric.TimeShift] = shift;
            Errors[Metric.AlignedRms] = Math.Sqrt(best / ((to - from) * _measured.Bones));
        }

        // Root mean square of the movement in one frame.
        private double MeasuredMotion(int from, int to)
        {
            double squares = 0;
            for (int frame = from; frame < to; frame++)
                for (int bone = 0; bone < _measured.Bones; bone++)
                    squares += math.lengthsq((_measured[frame, bone].pos - _measured[frame - 1, bone].pos) / Skeleton.Unit[bone]);
            return Math.Sqrt(squares / ((to - from) * _measured.Bones));
        }

        private void MeasureFreeSwing()
        {
            Errors[Metric.Period] = null;
            Errors[Metric.Decay] = null;
            int from = math.max(_freeFrom, _case.CompareFrom);
            double[] times = Part(_times, from, _input.Frames);
            foreach (Skeleton.Chain chain in Skeleton.Chains.Where(Skeleton.HasFixedTip))
            {
                SwingPlane(chain, from, out float3 down, out float3 side);
                double[] measured = SwingAngles(_measured, chain, down, side, from);
                double[] simulated = SwingAngles(_simulated, chain, down, side, from);
                double threshold = Math.Max(0.05 * (measured.Max() - measured.Min()), 10 * SmallestMotion);
                List<Extremum> a = Signals.Extrema(times, measured, threshold), b = Signals.Extrema(times, simulated, threshold);
                // Looser when some are missing, as a last small swing near the threshold may be there in only one of them. Not always:
                // that also finds smaller ones in between, and then the same motion would have another period.
                if (b.Count < a.Count) b = Signals.Extrema(times, simulated, threshold / 2);
                // A bone that was measured without a swing has nothing to compare, unless the simulation does swing.
                bool onlySimulated = a.Count < 2 && Signals.Extrema(times, simulated, Math.Max(2 * threshold, 0.01)).Count >= a.Count + 2;
                if (a.Count < 2 && !onlySimulated) continue;

                int count = math.min(a.Count, b.Count);
                Keep(Metric.Period, onlySimulated || count < 2 ? kCompletelyDifferent : RelativeError(Period(b, count), Period(a, count)));
                if (onlySimulated || a.Count >= 3) Keep(Metric.Decay, onlySimulated || count < 3 ? kCompletelyDifferent : RelativeError(Decay(b, count), Decay(a, count)));
            }
        }

        // The largest value of all chains or bones.
        private void Keep(Metric metric, double value) => Errors[metric] = Math.Max(value, Errors[metric] ?? 0);

        private static double RelativeError(double value, double reference) => Math.Abs(value / reference - 1);

        private static double Period(List<Extremum> extrema, int count) => 2 * (extrema[count - 1].Time - extrema[0].Time) / (count - 1);

        private static double Decay(List<Extremum> extrema, int count)
        {
            double Size(int swing) => Math.Abs(extrema[swing + 1].Value - extrema[swing].Value);
            return Math.Pow(Size(count - 2) / Size(0), 1.0 / (count - 2));
        }

        // From the base of the chain to its tip. A chain with a single bone has only the rotation of that bone.
        private float3 Direction(Trajectory poses, Skeleton.Chain chain, int frame)
        {
            if (_input.ObservedNodes[chain.Tip] == chain.Root) return math.rotate(poses[frame, chain.Tip].rot, Skeleton.Axis[chain.Tip]);
            return math.normalizesafe(poses[frame, chain.Tip].pos - Skeleton.Position(poses, frame, chain.Root));
        }

        // The measured direction at the end, and the side to which it swings the most.
        private void SwingPlane(Skeleton.Chain chain, int from, out float3 down, out float3 side)
        {
            float3 sum = 0;
            for (int frame = _restFrom; frame < _input.Frames; frame++) sum += Direction(_measured, chain, frame);
            down = math.normalizesafe(sum, -math.up());
            side = 0;
            for (int frame = from; frame < _input.Frames; frame++)
            {
                float3 direction = Direction(_measured, chain, frame);
                direction -= down * math.dot(direction, down);
                if (math.lengthsq(direction) > math.lengthsq(side)) side = direction;
            }
            side = math.normalizesafe(side, Skeleton.Across(down));
        }

        // Radians, without jumps at half a turn.
        private double[] SwingAngles(Trajectory poses, Skeleton.Chain chain, float3 down, float3 side, int from)
        {
            var angles = new double[_input.Frames - from];
            for (int i = 0; i < angles.Length; i++)
            {
                float3 direction = Direction(poses, chain, from + i);
                angles[i] = Math.Atan2(math.dot(direction, side), math.dot(direction, down));
                if (i > 0) angles[i] -= 2 * math.PI_DBL * Math.Round((angles[i] - angles[i - 1]) / (2 * math.PI_DBL));
            }
            return angles;
        }

        private void MeasureSineAnswer()
        {
            Errors[Metric.Gain] = null;
            Errors[Metric.Phase] = null;
            if (_firstChange == 0 || !FindSineInput(_firstChange - 1, _lastChange + 1, out double frequency)) return;

            // In the first half the bones are still getting into the motion. An event starts it again.
            int start = _input.Events.Select(change => change.Frame).Where(frame => frame <= _lastChange).Append(_firstChange).Max();
            int from = math.max((start + _lastChange) / 2, _case.CompareFrom), to = _lastChange + 1;
            if (to - from < 8 || (_times[to - 1] - _times[from]) * frequency < 0.75) return;
            double[] times = Part(_times, from, to);
            foreach (Skeleton.Chain chain in Skeleton.Chains.Where(Skeleton.HasFixedTip))
            {
                double measured = 0, simulated = 0;
                double2 product = 0;
                for (int axis = 0; axis < 3; axis++)
                {
                    SineFit a = Fit(_measured, chain, axis), b = Fit(_simulated, chain, axis);
                    measured += a.Cos * a.Cos + a.Sin * a.Sin;
                    simulated += b.Cos * b.Cos + b.Sin * b.Sin;
                    product += new double2(a.Cos * b.Cos + a.Sin * b.Sin, a.Cos * b.Sin - a.Sin * b.Cos);
                }
                if (Math.Sqrt(measured) <= 10 * SmallestMotion) continue;
                Keep(Metric.Gain, RelativeError(Math.Sqrt(simulated), Math.Sqrt(measured)));
                Keep(Metric.Phase, Math.Abs(math.degrees(Math.Atan2(product.y, product.x))));
            }

            SineFit Fit(Trajectory poses, Skeleton.Chain chain, int axis) =>
                Signals.FitSine(times, Enumerable.Range(from, to - from).Select(frame => (double)Direction(poses, chain, frame)[axis]).ToArray(), frequency);
        }

        private bool FindSineInput(int from, int to, out double frequency)
        {
            frequency = 0;
            double[] strongest = null;
            double strongestRange = 0;
            for (int i = 0; i < _input.DrivenNodes.Length; i++)
            {
                for (int channel = 0; channel < kChannels; channel++)
                {
                    var values = new double[to - from];
                    for (int frame = from; frame < to; frame++) values[frame - from] = Channel(_input.Driven[frame, i], channel);
                    double range = values.Max() - values.Min();
                    if (range <= strongestRange) continue;
                    strongest = values;
                    strongestRange = range;
                }
            }
            double[] times = Part(_times, from, to);
            List<Extremum> extrema = Signals.Extrema(times, strongest, 0.05 * strongestRange);
            if (extrema.Count < 2) return false;
            double guess = 1 / Period(extrema, extrema.Count);
            frequency = Signals.FindFrequency(times, strongest, 0.85 * guess, 1.15 * guess);
            SineFit fit = Signals.FitSine(times, strongest, frequency);
            return fit.Residual < 0.05 * fit.Amplitude;
        }

        private static float Channel(LocalPose pose, int channel)
        {
            if (channel < 3) return pose.Position[channel];
            // q and -q are the same rotation.
            if (channel < 7) return pose.Rotation.value[channel - 3] * (pose.Rotation.value.w < 0 ? -1 : 1);
            return pose.Scale[channel - 7];
        }

        private bool InputChanges(int frame)
        {
            for (int i = 0; i < _input.DrivenNodes.Length; i++)
                for (int channel = 0; channel < kChannels; channel++)
                    if (math.abs(Channel(_input.Driven[frame, i], channel) - Channel(_input.Driven[frame - 1, i], channel)) > 1e-6f) return true;
            return false;
        }

        private void MeasureRest()
        {
            Errors[Metric.RestPosition] = null;
            Errors[Metric.RestRotation] = null;
            if (_freeFrom > _restFrom || _restFrom < _case.CompareFrom) return;
            var rest = Enumerable.Range(0, _measured.Bones).Select(bone => RestPose(_measured, bone)).ToArray();
            for (int frame = _restFrom; frame < _input.Frames; frame++)
                for (int bone = 0; bone < rest.Length; bone++)
                    if (math.distance(_measured[frame, bone].pos, rest[bone].pos) > kRestMotion * Skeleton.Unit[bone]) return;

            for (int bone = 0; bone < rest.Length; bone++)
            {
                RigidTransform measured = rest[bone], simulated = RestPose(_simulated, bone);
                Keep(Metric.RestPosition, math.distance(simulated.pos, measured.pos) / Skeleton.Unit[bone]);
                Keep(Metric.RestRotation, Angle(math.mul(math.inverse(measured.rot), simulated.rot)));
            }
        }

        private RigidTransform RestPose(Trajectory poses, int bone)
        {
            double3 position = 0;
            double4 rotation = 0;
            float4 first = poses[_restFrom, bone].rot.value;
            for (int frame = _restFrom; frame < poses.Frames; frame++)
            {
                position += poses[frame, bone].pos;
                float4 value = poses[frame, bone].rot.value;
                rotation += math.dot(value, first) < 0 ? -value : value;
            }
            return new RigidTransform(new quaternion((float4)math.normalize(rotation)), (float3)(position / (poses.Frames - _restFrom)));
        }

        // The limits themselves aren't needed: a limit case pushes the bones against them, so the measurement ends there.
        // An event can change them, so the frames between two events are compared on their own.
        private void MeasureLimits()
        {
            Errors[Metric.LimitExcess] = null;
            if (!Skeleton.HasFixedBends) return;
            int[] starts = _input.Events.Select(change => change.Frame).Where(frame => frame > _case.CompareFrom).Append(_case.CompareFrom).Distinct().OrderBy(frame => frame).ToArray();
            for (int i = 0; i < starts.Length; i++)
            {
                int to = i + 1 < starts.Length ? starts[i + 1] : _input.Frames;
                for (int bone = 0; bone < _measured.Bones; bone++)
                    if (Skeleton.ChainOf[bone] >= 0) Keep(Metric.LimitExcess, AngleLimit(_simulated, bone, starts[i], to) - AngleLimit(_measured, bone, starts[i], to));
            }
        }

        private double AngleLimit(Trajectory poses, int bone, int from, int to)
        {
            NodeData node = _input.Nodes[_input.ObservedNodes[bone]];
            double max = 0;
            for (int frame = from; frame < to; frame++)
            {
                quaternion unbent = math.mul(Skeleton.Rotation(poses, frame, node.Parent), node.Rest.Rotation);
                max = Math.Max(max, Swing(math.mul(math.inverse(unbent), poses[frame, bone].rot), Skeleton.Axis[bone]));
            }
            return max;
        }

        // The deepest places and not every frame, because hitting a collider one frame late isn't a wrong depth.
        private void MeasurePenetration()
        {
            Errors[Metric.Penetration] = null;
            // An event can change what collides with what.
            if (_input.Events.Length > 0) return;
            var penetration = new Penetration(_input, Skeleton);
            float[] measured = penetration.Deepest(_measured, _case.CompareFrom), simulated = penetration.Deepest(_simulated, _case.CompareFrom);
            for (int i = 0; i < measured.Length; i++) Keep(Metric.Penetration, Math.Abs(simulated[i] - measured[i]));
        }

        private static double[] Part(double[] values, int from, int to)
        {
            var part = new double[to - from];
            Array.Copy(values, from, part, 0, part.Length);
            return part;
        }

        private static double Rms(float[] values, int from, int count)
        {
            double squares = 0;
            for (int i = from; i < from + count; i++) squares += (double)values[i] * values[i];
            return Math.Sqrt(squares / count);
        }

        private static double Angle(quaternion q) => Degrees(math.length(q.value.xyz), q.value.w);

        private static double Twist(quaternion q, float3 axis) => Degrees(math.abs(math.dot(q.value.xyz, axis)), q.value.w);

        private static double Swing(quaternion q, float3 axis)
        {
            float along = math.dot(q.value.xyz, axis);
            return Degrees(math.length(q.value.xyz - along * axis), math.sqrt(along * along + q.value.w * q.value.w));
        }

        // Atan2 and not Acos, which is off by up to 0.04 degrees for small angles in float.
        private static double Degrees(double sin, double cos) => math.degrees(2 * Math.Atan2(sin, Math.Abs(cos)));
    }
}
