using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance.ToolTests
{
    // A straight chain of 0.3 m that turns as a whole around its first bone. The angle is any function of time,
    // so the errors between two of them are known. It isn't meant to look like physics.
    internal static class Fake
    {
        public const float Length = 0.3f;
        public const double Duration = 6;
        // Seconds without any motion at the start.
        public const double Still = 2;

        public static MeasuredCase Case(float[] deltaTimes, Func<double, double> degrees, Func<double, float3> root = null, string category = "swing")
        {
            var down = new LocalPose(new float3(0, -0.1f, 0), quaternion.identity, 1);
            var input = new CaseInput
            {
                ParamsRevision = 1,
                Nodes = new[]
                {
                    new NodeData { Name = "root", Parent = -1, Rest = new LocalPose(new float3(0, 1, 0), quaternion.identity, 1) },
                    new NodeData { Name = "bone1", Parent = 0, Rest = LocalPose.Identity },
                    new NodeData { Name = "bone2", Parent = 1, Rest = down },
                    new NodeData { Name = "bone3", Parent = 2, Rest = down },
                    new NodeData { Name = "tip", Parent = 3, Rest = down }
                },
                Components = new[] { new ComponentData { Type = "chain", Root = 1, Target = -1, Params = Json.Parse("{}", "fake") } },
                DeltaTimes = deltaTimes,
                DrivenNodes = new[] { 0 },
                ObservedNodes = new[] { 1, 2, 3, 4 },
                Driven = new LocalPose[deltaTimes.Length, 1]
            };
            double[] times = input.Times();
            for (int frame = 0; frame < times.Length; frame++)
                input.Driven[frame, 0] = new LocalPose(new float3(0, 1, 0) + (root?.Invoke(times[frame]) ?? 0), quaternion.identity, 1);
            return new MeasuredCase
            {
                Id = "fake",
                Category = category,
                Input = input,
                Measured = Motion(input, degrees),
                CompareFrom = Array.FindIndex(times, time => time >= Still)
            };
        }

        public static Trajectory Motion(CaseInput input, Func<double, double> degrees)
        {
            double[] times = input.Times();
            var poses = new Trajectory(times.Length, 4);
            for (int frame = 0; frame < times.Length; frame++)
            {
                quaternion rotation = quaternion.RotateZ((float)math.radians(degrees(times[frame])));
                for (int bone = 0; bone < 4; bone++)
                    poses[frame, bone] = new RigidTransform(rotation, input.Driven[frame, 0].Position + math.rotate(rotation, new float3(0, -0.1f * bone, 0)));
            }
            return poses;
        }

        public static Trajectory Change(MeasuredCase source, Func<int, int, RigidTransform, RigidTransform> change)
        {
            var poses = new Trajectory(source.Measured.Frames, source.Measured.Bones);
            for (int frame = 0; frame < poses.Frames; frame++)
                for (int bone = 0; bone < poses.Bones; bone++) poses[frame, bone] = change(frame, bone, source.Measured[frame, bone]);
            return poses;
        }

        // fps 0 is an irregular frame rate between 30 and 120.
        public static float[] Frames(int fps)
        {
            var random = new Unity.Mathematics.Random(1);
            var deltaTimes = new List<float>();
            for (double time = 0; time < Duration; time += deltaTimes[deltaTimes.Count - 1]) deltaTimes.Add(fps > 0 ? 1f / fps : 1 / random.NextFloat(30, 120));
            return deltaTimes.ToArray();
        }

        public static Func<double, double> Sine(double degrees, double frequency, double delay = 0) =>
            time => time - delay < Still ? 0 : degrees * Math.Sin(2 * Math.PI * frequency * (time - delay - Still));

        // At rest before the end.
        public static double Settling(double time) => FadingSine(30, 1, 0.5)(time);

        // Becomes smaller by a factor of e in the given seconds.
        public static Func<double, double> FadingSine(double degrees, double frequency, double seconds) =>
            time => Sine(degrees, frequency)(time) * Math.Exp(-Math.Max(0, time - Still) / seconds);
    }

    internal sealed class FakeSolver : ICaseSolver
    {
        private readonly Func<CaseInput, Trajectory> _solve;

        public FakeSolver(Func<CaseInput, Trajectory> solve) => _solve = solve;

        public Trajectory Solve(CaseInput input) => _solve(input);
    }

    // A folder like data\, deleted when it's disposed.
    internal sealed class FakeDataSet : IDisposable
    {
        public readonly string Folder = Path.Combine(Path.GetTempPath(), "yasp-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> _entries = new List<string>();

        public FakeDataSet() => Directory.CreateDirectory(Folder);

        public DataSet Open() => new DataSet(Folder);

        public void Dispose() => Directory.Delete(Folder, true);

        public void Add(MeasuredCase source, string id, string set = "derive", string status = "required", string more = "", string events = null)
        {
            string folder = Path.Combine(Folder, set, id);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "case.json"), CaseJson(source, id, events));
            File.WriteAllBytes(Path.Combine(folder, "track.bin"), Track(source));
            _entries.Add($"{{ \"id\": \"{id}\", \"category\": \"{source.Category}\", \"set\": \"{set}\", \"status\": \"{status}\"{more} }}");
            WriteIndex($"{{ \"revision\": 3, \"cases\": [ {string.Join(", ", _entries)} ] }}");
        }

        public void WriteIndex(string text) => File.WriteAllText(Path.Combine(Folder, "index.json"), text);

        public static string CaseJson(MeasuredCase source, string id, string events = null)
        {
            CaseInput input = source.Input;
            IEnumerable<string> nodes = input.Nodes.Select((node, index) =>
                $"{{ \"name\": \"{node.Name}\", \"parent\": {node.Parent}"
                + (input.DrivenNodes.Contains(index) ? ", \"driven\": true" : "") + (input.ObservedNodes.Contains(index) ? ", \"observed\": true" : "")
                + $", \"pos\": {List(Floats(node.Rest.Position))}, \"rot\": {List(Floats(node.Rest.Rotation.value))}, \"scale\": {List(Floats(node.Rest.Scale))} }}");
            return $@"{{
  ""format"": 1,
  ""id"": ""{id}"",
  ""category"": ""{source.Category}"",
  ""source"": {{ ""recordedAt"": ""2026-12-20"", ""method"": ""fake"", ""paramsRevision"": {input.ParamsRevision} }},
  ""nodes"": [ {string.Join(",\n    ", nodes)} ],
  ""components"": [ {{ ""type"": ""chain"", ""node"": 0, ""root"": {input.Components[0].Root}, ""params"": {{ ""gravity"": {{ ""value"": 0.123456, ""useCurve"": false }} }} }} ],
  ""frames"": {input.Frames},{(events == null ? "" : $"\n  \"events\": {events},")}
  ""compareFrom"": {source.CompareFrom},
  ""noise"": {{ ""position"": {Number(source.PositionNoise)}, ""rotationDeg"": {Number(source.RotationNoise)} }}
}}";
        }

        public static byte[] Track(MeasuredCase source)
        {
            CaseInput input = source.Input;
            var values = new List<float>();
            for (int frame = 0; frame < input.Frames; frame++)
            {
                values.Add(input.DeltaTimes[frame]);
                for (int i = 0; i < input.DrivenNodes.Length; i++)
                {
                    LocalPose pose = input.Driven[frame, i];
                    values.AddRange(Floats(pose.Position).Concat(Floats(pose.Rotation.value)).Concat(Floats(pose.Scale)));
                }
                for (int i = 0; i < input.ObservedNodes.Length; i++)
                    values.AddRange(Floats(source.Measured[frame, i].pos).Concat(Floats(source.Measured[frame, i].rot.value)));
            }
            var bytes = new byte[values.Count * sizeof(float)];
            Buffer.BlockCopy(values.ToArray(), 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private static float[] Floats(float3 v) => new[] { v.x, v.y, v.z };

        private static float[] Floats(float4 v) => new[] { v.x, v.y, v.z, v.w };

        private static string List(float[] values) => "[" + string.Join(", ", values.Select(Number)) + "]";

        private static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
    }
}
