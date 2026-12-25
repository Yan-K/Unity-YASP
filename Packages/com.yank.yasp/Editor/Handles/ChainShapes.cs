using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Finds the bones of chains, and remembers them until the scene changes.
    internal sealed class ChainShapes
    {
        private readonly Dictionary<YaspChain, ChainShape> _shapes = new Dictionary<YaspChain, ChainShape>();
        private readonly HashSet<YaspChain> _known = new HashSet<YaspChain>();

        // For every chain that could be drawn. A new one can take bones away from others that were drawn before.
        public void Notice(YaspChain chain)
        {
            if (_known.Add(chain)) Forget();
        }

        public ChainShape Get(YaspChain chain)
        {
            Notice(chain);
            if (_shapes.TryGetValue(chain, out ChainShape shape) && shape.IsCurrent()) return shape;
            FindBones(chain.transform.root);
            return _shapes[chain];
        }

        // After objects or components were added, moved or deleted. Lets go of what doesn't exist any more, and finds out about
        // chains that are never drawn, like those on inactive objects.
        public void SceneChanged()
        {
            _known.RemoveWhere(chain => chain == null);
            var characters = new Dictionary<Transform, HashSet<YaspChain>>();
            foreach (KeyValuePair<YaspChain, ChainShape> shape in _shapes.ToArray())
            {
                if (shape.Value.IsCurrent())
                {
                    Transform root = shape.Value.Chain.transform.root;
                    if (!characters.TryGetValue(root, out HashSet<YaspChain> chains))
                        characters.Add(root, chains = new HashSet<YaspChain>(root.GetComponentsInChildren<YaspChain>(true)));
                    if (shape.Value.HasAllChains(chains)) continue;
                }
                _shapes.Remove(shape.Key);
            }
        }

        public bool Remembers(YaspChain chain) => _shapes.ContainsKey(chain);

        // Also lets go of objects that don't exist any more.
        private void Forget()
        {
            _shapes.Clear();
            _known.RemoveWhere(chain => chain == null);
        }

        // All chains of a character at once, as they depend on each other.
        private void FindBones(Transform root)
        {
            YaspChain[] chains = root.GetComponentsInChildren<YaspChain>(true);
            foreach (YaspChain chain in chains) _known.Add(chain);
            (YaspChain Chain, Transform Subject)[] character = chains.Select(chain => (chain, chain.Subject)).ToArray();
            SceneDescription description = SceneDescriptionBuilder.Build(root, chains);

            var bones = new List<Transform>();
            var parents = new List<int>();
            var rest = new List<LocalPose>();
            var places = new Dictionary<int, int>();
            for (int i = 0; i < description.Chains.Count; i++)
            {
                bones.Clear();
                parents.Clear();
                rest.Clear();
                places.Clear();
                foreach (int node in description.Simulation.Chains[i].Nodes)
                {
                    NodeDescription about = description.Simulation.Nodes[node];
                    // The root also has a parent if something else moves that.
                    parents.Add(places.TryGetValue(about.Parent, out int parent) ? parent : -1);
                    places.Add(node, bones.Count);
                    bones.Add(description.Nodes[node]);
                    rest.Add(about.Rest);
                }
                ChainLink link = description.Chains[i];
                _shapes[link.Component] = new ChainShape(link.Component, character, bones, parents, rest, link.CurvePositions);
            }

            var resting = new HashSet<YaspChain>(description.Problems.Where(problem => problem.Kind == ProblemKind.NothingToMove)
                .Select(problem => (YaspChain)problem.Component));
            var subjects = new HashSet<Transform>(character.Select(other => other.Subject));
            var simulated = new HashSet<YaspChain>(description.Chains.Select(link => link.Component));
            foreach (YaspChain chain in chains)
            {
                if (simulated.Contains(chain)) continue;
                bones.Clear();
                parents.Clear();
                rest.Clear();
                if (resting.Contains(chain)) AddRestingBones(chain, subjects, bones, parents);
                foreach (Transform bone in bones) rest.Add(new LocalPose(bone.localPosition, bone.localRotation, bone.localScale));
                _shapes[chain] = new ChainShape(chain, character, bones, parents, rest, CurvePositions.Find(parents.ToArray(), chain.BranchMode));
            }
        }

        // The description leaves out chains that can't move, but the user has to see their last bones to give them a tip. These
        // only have a root, or stay still wherever bones hang from them.
        private static void AddRestingBones(YaspChain chain, HashSet<Transform> subjects, List<Transform> bones, List<int> parents)
        {
            Transform root = chain.Subject;
            if (chain.Ignored.Contains(root)) return;
            bones.Add(root);
            parents.Add(-1);
            for (int bone = 0; bone < bones.Count; bone++)
            {
                for (int i = 0; i < bones[bone].childCount; i++)
                {
                    Transform child = bones[bone].GetChild(i);
                    if (chain.Ignored.Contains(child) || (chain.ExcludeOtherChains && subjects.Contains(child))) continue;
                    bones.Add(child);
                    parents.Add(bone);
                }
            }
        }
    }
}
