using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // The only place that knows the format of case.json and track.bin.
    internal static class CaseReader
    {
        private const int kFormat = 1;
        private const int kDrivenFloats = 10;
        private const int kObservedFloats = 7;

        public static MeasuredCase Read(string folder, CaseEntry entry)
        {
            string name = Path.GetFileName(folder);
            Json json = Json.Parse(ReadFile(folder, "case.json", File.ReadAllText), name + "/case.json");
            if (json["format"].Int != kFormat) throw json["format"].Error($"only format {kFormat} is supported");
            if (json["id"].Text != entry.Id) throw json["id"].Error("isn't the id in index.json");
            if (json["category"].Text != entry.Category) throw json["category"].Error("isn't the category in index.json");

            Json source = json["source"];
            // These only say how it was recorded.
            foreach (string note in new[] { "recordedAt", "method", "recordings", "drift", "settleNoise" }) source.Optional(note);

            var driven = new List<int>();
            var observed = new List<int>();
            var input = new CaseInput
            {
                ParamsRevision = source["paramsRevision"].Int,
                Nodes = json["nodes"].Items.Select((node, index) => ReadNode(node, index, driven, observed)).ToArray()
            };
            input.Components = json["components"].Items.Select(component => ReadComponent(component, input.Nodes)).ToArray();
            input.DrivenNodes = driven.ToArray();
            input.ObservedNodes = observed.ToArray();
            if (observed.Count == 0) throw json["nodes"].Error("no node is observed");

            int frames = json["frames"].Int;
            if (frames < 1) throw json["frames"].Error("expected at least 1");
            Json events = json.Optional("events");
            if (events != null) input.Events = ReadEvents(events.Items, input, frames);
            Json noise = json["noise"];
            var result = new MeasuredCase
            {
                Id = entry.Id,
                Category = entry.Category,
                Input = input,
                CompareFrom = json["compareFrom"].Index(frames, "frames"),
                PositionNoise = ReadNoise(noise["position"]),
                RotationNoise = ReadNoise(noise["rotationDeg"])
            };
            source.RejectOthers();
            noise.RejectOthers();
            json.RejectOthers();

            ReadTrack(ReadFile(folder, "track.bin", File.ReadAllBytes), name + "/track.bin", frames, result);
            return result;
        }

        private static T ReadFile<T>(string folder, string name, Func<string, T> read)
        {
            string path = Path.Combine(folder, name);
            return File.Exists(path) ? read(path) : throw new DataSetException($"{Path.GetFileName(folder)}/{name} doesn't exist");
        }

        private static NodeData ReadNode(Json json, int index, List<int> driven, List<int> observed)
        {
            var node = new NodeData
            {
                Name = json["name"].Text,
                Parent = json["parent"].Int,
                Rest = new LocalPose(json["pos"].Float3, json["rot"].Rotation, json["scale"].Float3)
            };
            if (node.Parent < -1 || node.Parent >= index) throw json["parent"].Error("expected -1 or an earlier node");
            if (json.Optional("driven")?.Bool == true) driven.Add(index);
            if (json.Optional("observed")?.Bool == true) observed.Add(index);
            json.RejectOthers();
            return node;
        }

        private static ComponentData ReadComponent(Json json, NodeData[] nodes)
        {
            var component = new ComponentData { Type = json["type"].Text, Node = json["node"].Index(nodes.Length, "nodes"), Root = OptionalNode("root"), Target = OptionalNode("target"), Params = json["params"] };
            if (component.Type == "chain" && component.Root < 0) throw json.Error("a chain needs a 'root'");
            if (!component.Params.IsObject) throw component.Params.Error("expected an object");
            KnownSettings.Check(component.Type, component.Params);
            json.RejectOthers();
            return component;

            int OptionalNode(string name) => json.Optional(name) is Json node ? node.Index(nodes.Length, "nodes") : -1;
        }

        private static CaseEvent[] ReadEvents(List<Json> items, CaseInput input, int frames)
        {
            int[] parents = input.Nodes.Select(node => node.Parent).ToArray();
            int before = 0;
            return items.Select(Read).ToArray();

            CaseEvent Read(Json json)
            {
                var result = new CaseEvent { Frame = json["frame"].Index(frames, "frames"), Kind = json["kind"].OneOf<CaseEventKind>() };
                if (result.Frame < before) throw json["frame"].Error("is before the event in front of it");
                before = result.Frame;
                Json value = json["value"];
                if (result.Kind == CaseEventKind.ComponentEnabled || result.Kind == CaseEventKind.Params) result.Component = json["component"].Index(input.Components.Length, "components");
                else result.Node = json["node"].Index(input.Nodes.Length, "nodes");

                if (result.Kind == CaseEventKind.Parent)
                {
                    result.KeepWorld = json["keepWorld"].Bool;
                    result.Parent = value.Int == -1 ? -1 : value.Index(input.Nodes.Length, "nodes");
                    // The track has its pose below the old parent.
                    if (input.DrivenNodes.Contains(result.Node)) throw json["node"].Error("a driven node can't change its parent");
                    for (int node = result.Parent; node >= 0; node = parents[node])
                        if (node == result.Node) throw value.Error("would put the node below itself");
                    parents[result.Node] = result.Parent;
                }
                else if (result.Kind == CaseEventKind.Params)
                {
                    if (!value.IsObject) throw value.Error("expected an object");
                    if (!value.Names.Any()) throw value.Error("has no settings");
                    KnownSettings.Check(input.Components[result.Component].Type, value);
                    result.Params = value;
                }
                else result.On = value.Bool;
                json.RejectOthers();
                return result;
            }
        }

        private static float ReadNoise(Json json) => json.Number >= 0 ? (float)json.Number : throw json.Error("expected 0 or more");

        private static void ReadTrack(byte[] bytes, string file, int frames, MeasuredCase result)
        {
            CaseInput input = result.Input;
            int width = 1 + input.DrivenNodes.Length * kDrivenFloats + input.ObservedNodes.Length * kObservedFloats;
            long expected = (long)frames * width * sizeof(float);
            if (bytes.Length != expected) throw new DataSetException($"{file}: {bytes.Length} bytes, expected {expected} from case.json");

            var values = new float[frames * width];
            Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
            int bad = Array.FindIndex(values, value => !math.isfinite(value));
            if (bad >= 0) throw new DataSetException($"{file}: frame {bad / width}, value {bad % width} isn't a finite number");

            input.DeltaTimes = new float[frames];
            input.Driven = new LocalPose[frames, input.DrivenNodes.Length];
            result.Measured = new Trajectory(frames, input.ObservedNodes.Length);
            int at = 0;
            float3 NextFloat3() => new float3(values[at++], values[at++], values[at++]);
            quaternion NextRotation(int frame)
            {
                var rotation = new quaternion(values[at++], values[at++], values[at++], values[at++]);
                if (!Json.IsRotation(rotation)) throw new DataSetException($"{file}: frame {frame}, value {(at - 4) % width} doesn't start a rotation with length 1");
                return math.normalize(rotation);
            }

            for (int frame = 0; frame < frames; frame++)
            {
                input.DeltaTimes[frame] = values[at++];
                if (input.DeltaTimes[frame] < 0) throw new DataSetException($"{file}: frame {frame} has a negative deltaTime");
                for (int i = 0; i < input.DrivenNodes.Length; i++)
                    input.Driven[frame, i] = new LocalPose(NextFloat3(), NextRotation(frame), NextFloat3());
                for (int i = 0; i < input.ObservedNodes.Length; i++)
                {
                    float3 position = NextFloat3();
                    result.Measured[frame, i] = new RigidTransform(NextRotation(frame), position);
                }
            }
        }
    }
}
