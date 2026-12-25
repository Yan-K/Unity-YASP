using System;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    internal sealed class NodeData
    {
        public string Name;
        public int Parent;
        public LocalPose Rest;
    }

    internal sealed class ComponentData
    {
        public string Type;
        // The node that the component is on. Several on one node run in the order of the list.
        public int Node;
        // Node index of the first bone of a chain, or -1.
        public int Root;
        // Node index of what a constraint moves, or -1.
        public int Target;
        // The settings, with YASP field names. The solver checks them.
        public Json Params;
    }

    internal enum CaseEventKind
    {
        // Turns a component on or off.
        ComponentEnabled,
        // Turns a whole object on or off.
        NodeActive,
        Parent,
        // Changes settings of a component.
        Params
    }

    // Something that happens during the recording. Only the fields of its kind are set.
    internal sealed class CaseEvent
    {
        public int Frame;
        public CaseEventKind Kind;
        // Index into Components.
        public int Component = -1;
        // Index into Nodes.
        public int Node = -1;
        public bool On;
        // The new parent, or -1 for none.
        public int Parent = -1;
        // Whether the node stays where it is in the world. Otherwise it keeps its local pose.
        public bool KeepWorld;
        // The settings that change, written as in params.
        public Json Params;
    }

    // What a solver may know about a case. The measured motion isn't here.
    internal sealed class CaseInput
    {
        public int ParamsRevision;
        // Parents come before their children.
        public NodeData[] Nodes;
        public ComponentData[] Components;
        // Seconds from the previous frame to this one, as recorded.
        public float[] DeltaTimes;
        // Node indices. Their order is the order of Driven and of the bones in a Trajectory.
        public int[] DrivenNodes;
        public int[] ObservedNodes;
        // [frame, driven node]
        public LocalPose[,] Driven;
        // In the order they happen. NodeData.Parent is the parent before any of them.
        public CaseEvent[] Events = new CaseEvent[0];

        public int Frames => DeltaTimes.Length;

        // Seconds since the recording started.
        public double[] Times()
        {
            var times = new double[Frames];
            double time = 0;
            for (int i = 0; i < Frames; i++) times[i] = time += DeltaTimes[i];
            return times;
        }
    }

    // World poses, [frame, bone]. Bones are CaseInput.ObservedNodes.
    internal sealed class Trajectory
    {
        public readonly int Frames;
        public readonly int Bones;
        private readonly RigidTransform[] _poses;

        public Trajectory(int frames, int bones)
        {
            Frames = frames;
            Bones = bones;
            _poses = new RigidTransform[frames * bones];
        }

        public ref RigidTransform this[int frame, int bone] => ref _poses[frame * Bones + bone];

        public bool IsFinite => Array.TrueForAll(_poses, pose => math.all(math.isfinite(pose.pos)) && math.all(math.isfinite(pose.rot.value)));

        // The same motion, but with these frames from another one. Last is one of them.
        public Trajectory With(Trajectory other, int first, int last)
        {
            if (first < 0 || last >= Frames) throw new DataSetException($"there are no frames {first} to {last}");
            var poses = new Trajectory(Frames, Bones);
            Array.Copy(_poses, poses._poses, _poses.Length);
            Array.Copy(other._poses, first * Bones, poses._poses, first * Bones, (last + 1 - first) * Bones);
            return poses;
        }
    }

    internal sealed class MeasuredCase
    {
        public string Id;
        public string Category;
        public CaseInput Input;
        public Trajectory Measured;
        // The frames before this only let the bones settle.
        public int CompareFrom;
        // Difference between recordings of the same case from CompareFrom on, in meters and degrees.
        public float PositionNoise;
        public float RotationNoise;

        // The same recording, but compared only after this frame.
        public MeasuredCase After(int frame)
        {
            if (frame >= Input.Frames - 1) throw new DataSetException($"{Id} has no frames after {frame}");
            var later = (MeasuredCase)MemberwiseClone();
            later.CompareFrom = Math.Max(CompareFrom, frame + 1);
            return later;
        }
    }
}
