using System;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // A chain in a real simulation, below a parent that the test moves. Node 0 is the parent and node 1 the root.
    internal sealed class ChainScene : IDisposable
    {
        public const float kStep = 1f / 60f;

        public readonly SimScene Scene;
        private readonly int _nodes;
        private readonly BurstSwitch _burst;

        // Bones along X, 0.1 m each, with the same settings for all of them.
        public ChainScene(int bones, JointSettings settings, bool advanced = false, RunMode mode = RunMode.Direct)
            : this(Line(bones, settings, advanced), mode) { }

        public ChainScene(SimDescription description, RunMode mode = RunMode.Direct)
        {
            _burst = new BurstSwitch(mode);
            _nodes = description.Nodes.Count;
            Scene = new SimScene(description, useJobs: mode != RunMode.Direct);
        }

        public static SimDescription Line(int bones, JointSettings settings, bool advanced = false) =>
            Tree(Enumerable.Range(-1, bones + 2).ToArray(), _ => new float3(0.1f, 0f, 0f), settings, advanced);

        // Everything below node 0 is one chain. Places are relative to the parent.
        public static SimDescription Tree(int[] parents, Func<int, float3> place, JointSettings settings, bool advanced = false)
        {
            var description = new SimDescription();
            var chain = new ChainDescription { Motion = new ChainMotion { Advanced = advanced, Joints = Enumerable.Repeat(settings, parents.Length - 1).ToArray() } };
            for (int node = 0; node < parents.Length; node++)
            {
                LocalPose rest = LocalPose.Identity;
                if (node > 1) rest.Position = place(node);
                description.Nodes.Add(new NodeDescription { Parent = parents[node], Rest = rest });
                if (node > 0) chain.Nodes.Add(node);
            }
            description.Chains.Add(chain);
            return description;
        }

        public SimData Data => Scene.Block.Data;

        // Joints are in the order of the sorted nodes, so for a line this is also the number of the bone.
        public JointState State(int joint) => Data.States[joint];

        public void Frame(float deltaTime, float3 position, quaternion rotation) => Frame(deltaTime, new LocalPose(position, rotation, 1f));

        public void Frame(float deltaTime, in LocalPose parent)
        {
            Scene.SetInputLocal(0, parent);
            Scene.Advance(deltaTime);
        }

        public void Frames(int count, float deltaTime, in LocalPose parent)
        {
            for (int i = 0; i < count; i++) Frame(deltaTime, parent);
        }

        public float3 Position(int node) => Scene.GetOutputWorld(node).Position;

        public float3 Bone(int bone) => Position(bone + 2) - Position(bone + 1);

        public float Angle(int bone) => Degrees(Bone(bone));

        // From X to Y in the world.
        public static float Degrees(float3 bone) => math.degrees(math.atan2(bone.y, bone.x));

        public LocalPose[] Shown() => Enumerable.Range(0, _nodes).Select(node => Scene.GetOutputLocal(node)).ToArray();

        public bool IsFinite =>
            Enumerable.Range(0, _nodes).All(node => Scene.GetOutputLocal(node).IsFinite && Scene.GetOutputWorld(node).IsFinite) &&
            Data.States.All(state => math.all(math.isfinite(state.End + state.Bone + state.Velocity)) && math.isfinite(state.Stretch));

        public void Dispose()
        {
            Scene.Dispose();
            _burst.Dispose();
        }
    }
}
