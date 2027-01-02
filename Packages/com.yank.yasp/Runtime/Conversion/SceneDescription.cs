using System.Collections.Generic;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // A description of components in the scene, and what its numbers stand for.
    internal sealed class SceneDescription
    {
        public readonly SimDescription Simulation = new SimDescription();

        // Each of these has the same order as the list in Simulation.
        // Null for the point at the end of a last bone.
        public readonly List<Transform> Nodes = new List<Transform>();
        public readonly List<ChainLink> Chains = new List<ChainLink>();
        public readonly List<ConstraintLink> Constraints = new List<ConstraintLink>();
        public readonly List<YaspCollider> Colliders = new List<YaspCollider>();

        // Places in Colliders: the global ones on objects that a component moves. Other characters need to know where those end up.
        public readonly List<int> MovedGlobals = new List<int>();

        public readonly List<SceneProblem> Problems = new List<SceneProblem>();

        // For each chain: whether its first bone goes wherever something puts it, and rests there from then on. Not if an animation can move it,
        // and not if it is also a bone of another chain.
        public bool[] FindMovedRoots()
        {
            var inside = new HashSet<int>();
            foreach (ChainDescription chain in Simulation.Chains)
                for (int i = 1; i < chain.Nodes.Count; i++) inside.Add(chain.Nodes[i]);
            var moved = new bool[Chains.Count];
            for (int i = 0; i < moved.Length; i++)
            {
                int root = Simulation.Chains[i].Nodes[0];
                Transform above = Nodes[root].parent;
                moved[i] = !inside.Contains(root) && (above == null || !IsAnimated(above));
            }
            return moved;
        }

        // By something on it or above it.
        public static bool IsAnimated(Transform obj) =>
            obj.GetComponentInParent<Animator>(true) != null || obj.GetComponentInParent<Animation>(true) != null;
    }

    internal readonly struct ChainLink
    {
        public readonly YaspChain Component;

        // Where each node of the chain is on the curves of the settings, in the order of ChainDescription.Nodes.
        public readonly CurvePosition[] CurvePositions;

        public ChainLink(YaspChain component, CurvePosition[] curvePositions)
        {
            Component = component;
            CurvePositions = curvePositions;
        }

        // For SimBlock.SetChainMotion when settings have changed. The ChainMotion of the description can be used for it again.
        public void ReadMotion(ChainMotion into) => ChainMotionReader.Read(Component.ReadSettings(), Component.BonesAreAnimated, CurvePositions, into);
    }

    internal sealed class ConstraintLink
    {
        public readonly YaspConstraint Component;

        // The place in the component's list of every source in the description, as missing ones are skipped.
        public readonly int[] SourceItems;

        // As they were in the last Update. Before the first one they have no object, so all of them are different.
        private readonly ConstraintSource[] _sources;
        private RotationReader _rest;
        private RotationReader _offset;

        // What the last Update wrote into this simulation, and the fields that the settings came from.
        private SimBlock _simulation;
        private bool _hasWritten;
        private float _weight;
        private ConstraintFields _fields;
        private LastWritten<ConstraintSettings> _settings;

        public ConstraintLink(YaspConstraint component, int[] sourceItems)
        {
            Component = component;
            SourceItems = sourceItems;
            _sources = new ConstraintSource[sourceItems.Length];
        }

        // Everything that can change without building again. Can be called before every frame, but always for the same simulation.
        // Index is the place in there.
        public void Update(SimBlock simulation, int index)
        {
            if (!ReferenceEquals(simulation, _simulation))
            {
                _simulation = simulation;
                _hasWritten = false;
                _settings = default;
            }
            float weight = Component.ReadWeight();
            if (!_hasWritten || weight != _weight)
            {
                _weight = weight;
                simulation.SetConstraintWeight(index, weight);
            }
            if (!_hasWritten || !Component.HasFields(_fields))
            {
                Component.CopyFields(ref _fields);
                ConstraintSettings settings = ConstraintSettingsReader.Read(_fields, ref _rest, ref _offset);
                // NaN is read again in every frame, but always as 0.
                if (_settings.Changes(settings)) simulation.SetConstraintSettings(index, settings);
            }
            _hasWritten = true;
            for (int i = 0; i < SourceItems.Length; i++)
            {
                if (Component.HasSource(SourceItems[i], _sources[i])) continue;
                ConstraintSource source = Component.GetSource(SourceItems[i]);
                // HasSource never says so with NaN.
                if (source.Equals(_sources[i])) continue;
                _sources[i] = source;
                source.LimitValues();
                simulation.SetSourceWeight(index, i, source.Weight);
                simulation.SetSourceOffset(index, i, ConstraintSettingsReader.ReadOffset(source));
            }
        }
    }
}
