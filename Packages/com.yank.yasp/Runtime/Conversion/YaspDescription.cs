using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>
    /// What the YASP components of a character simulate, as plain numbers. For tools that run the simulation by themselves with a
    /// <see cref="SimScene"/>, also outside of Play Mode. Nothing in the scene moves, except with <see cref="WriteOutputs"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="Read"/>, <see cref="UpdateSettings"/>, <see cref="ReadInputs"/>, <see cref="WriteOutputs"/> and IndexOf only work on the main
    /// thread. Everything else works on any thread, but not while <see cref="UpdateSettings"/> runs, and a <see cref="SimScene"/> can only be
    /// used by one thread at a time.
    /// </remarks>
    public sealed class YaspDescription
    {
        // Everything that comes from the components. UpdateSettings replaces all of it at once.
        private sealed class Contents
        {
            public readonly SceneDescription Scene;
            public readonly Dictionary<Transform, int> Places = new Dictionary<Transform, int>();
            public readonly int[] MovedNodes;

            // See SceneDescription.FindMovedRoots, for each chain and for each node.
            public readonly bool[] RootMoves;
            public readonly bool[] IsMovedRoot;

            // For each chain.
            public readonly float[] SettleSeconds;

            public Contents(SceneDescription scene)
            {
                Scene = scene;
                SimDescription simulation = scene.Simulation;
                for (int i = 0; i < scene.Nodes.Count; i++)
                    if (!(scene.Nodes[i] is null)) Places.Add(scene.Nodes[i], i);

                var moved = new SortedSet<int>();
                foreach (ChainDescription chain in simulation.Chains) moved.UnionWith(chain.Nodes);
                foreach (ConstraintDescription constraint in simulation.Constraints) moved.Add(constraint.Target);
                moved.RemoveWhere(node => scene.Nodes[node] is null);
                MovedNodes = new int[moved.Count];
                moved.CopyTo(MovedNodes);

                RootMoves = scene.FindMovedRoots();
                IsMovedRoot = new bool[scene.Nodes.Count];
                SettleSeconds = new float[RootMoves.Length];
                for (int i = 0; i < RootMoves.Length; i++)
                {
                    if (RootMoves[i]) IsMovedRoot[simulation.Chains[i].Nodes[0]] = true;
                    SettleSeconds[i] = scene.Chains[i].Component.SettleSeconds;
                }
            }
        }

        private readonly Transform _root;
        private readonly IReadOnlyDictionary<Transform, LocalPose> _rest;
        private readonly List<YaspCollider> _globalColliders;
        private readonly Action<YaspDescription> _adjust;
        private Contents _contents;

        private YaspDescription(
            Transform root, IReadOnlyDictionary<Transform, LocalPose> rest, IEnumerable<YaspCollider> globalColliders, Action<YaspDescription> adjust)
        {
            _root = root;
            _rest = rest;
            _globalColliders = globalColliders == null ? new List<YaspCollider>() : new List<YaspCollider>(globalColliders);
            _adjust = adjust;
        }

        /// <summary>
        /// Reads all YASP components on an object and below it, also those that are switched off. Colliders in the list of a chain count
        /// wherever they are. Only reads the scene.
        /// </summary>
        /// <param name="root">The object at the top of the character. It can be below other objects.</param>
        /// <param name="rest">
        /// The local poses from before anything moved the character. Objects that aren't in it are in their rest pose now. Null: all of them.
        /// </param>
        /// <param name="globalColliders">
        /// Colliders from elsewhere in the scene that are <see cref="YaspCollider.IsGlobal"/>. Those below the root don't have to be in here. The
        /// list is copied, so adding another one needs a new description.
        /// </param>
        /// <param name="adjust">
        /// Called every time after the components were read, here and in <see cref="UpdateSettings"/>. It can change settings in
        /// <see cref="Simulation"/>, and the components stay as they are. It can't add or remove nodes, chains, constraints or colliders.
        /// </param>
        /// <exception cref="ArgumentNullException">There is no root.</exception>
        public static YaspDescription Read(
            Transform root, IReadOnlyDictionary<Transform, LocalPose> rest = null, IEnumerable<YaspCollider> globalColliders = null,
            Action<YaspDescription> adjust = null)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            var description = new YaspDescription(root, rest, globalColliders, adjust);
            description.ReadComponents();
            return description;
        }

        /// <summary>
        /// Everything that <see cref="CreateScene"/> makes a simulation from. Changing it has no effect on those that were already made, and
        /// <see cref="UpdateSettings"/> reads it again. To keep a change, make it in the adjust argument of <see cref="Read"/>.
        /// </summary>
        public SimDescription Simulation => _contents.Scene.Simulation;

        /// <summary>
        /// The object of each node: number i is node i of <see cref="Simulation"/> and of every <see cref="SimScene"/> that is made from it. Null
        /// for the end of a last bone with a Tip Offset, which needs no input.
        /// </summary>
        public IReadOnlyList<Transform> Nodes => _contents.Scene.Nodes;

        /// <summary>The nodes with an object that a chain or a constraint can move, also one that is switched off.</summary>
        public IReadOnlyList<int> MovedNodes => _contents.MovedNodes;

        /// <summary>The node of an object. -1: it has none.</summary>
        public int IndexOf(Transform obj) => !(obj is null) && _contents.Places.TryGetValue(obj, out int node) ? node : -1;

        /// <summary>The place of a chain in the Chains of <see cref="Simulation"/>. -1: it isn't in there, for example because it has nothing to move.</summary>
        public int IndexOf(YaspChain chain) => _contents.Scene.Chains.FindIndex(link => ReferenceEquals(link.Component, chain));

        /// <summary>The place of a constraint in the Constraints of <see cref="Simulation"/>. -1: it isn't in there.</summary>
        public int IndexOf(YaspConstraint constraint) => _contents.Scene.Constraints.FindIndex(link => ReferenceEquals(link.Component, constraint));

        /// <summary>
        /// A new simulation, which starts like the character does when it is switched on. With new SimScene(Simulation) the Settle Seconds of
        /// the chains are missing, and first bones that nothing animates stay where they are. Whoever asks for it disposes it.
        /// </summary>
        /// <param name="useJobs">Runs as jobs, and with Burst when that is on. Then it only works on the main thread.</param>
        public SimScene CreateScene(bool useJobs = false)
        {
            Contents contents = _contents;
            var scene = new SimScene(contents.Scene.Simulation, FindOrigin(contents.Scene.Simulation), useJobs);
            for (int i = 0; i < contents.RootMoves.Length; i++)
            {
                scene.Block.SetRootMoves(i, contents.RootMoves[i]);
                if (contents.SettleSeconds[i] > 0f) scene.Settle(i, contents.SettleSeconds[i]);
            }
            return scene;
        }

        /// <summary>
        /// Gives an object the local pose that it has in the next frame. Use this instead of <see cref="SimScene.SetInputLocal"/>, with which
        /// the first bone of a chain would stay where it is if nothing animates it. Does nothing for a node without an object.
        /// </summary>
        /// <param name="scene">One that <see cref="CreateScene"/> made.</param>
        /// <param name="node">Its number in <see cref="Nodes"/>.</param>
        /// <param name="pose">The pose of the animation, and never the result of a frame before this one.</param>
        /// <exception cref="ArgumentException">The node is a WorldInput, which takes <see cref="SimScene.SetInputWorld"/>.</exception>
        public void SetInput(SimScene scene, int node, in LocalPose pose)
        {
            Contents contents = _contents;
            if (contents.Scene.Nodes[node] is null) return;
            scene.SetInputLocal(node, pose);

            // It rests wherever it is put. With NaN, it stays where it was.
            if (contents.IsMovedRoot[node] && pose.IsFinite) scene.Block.SetRestLocal(scene.Block.NodeIndex(node), pose);
        }

        /// <summary>
        /// Gives every chain the wind where its first bone is. After the inputs of a frame and before <see cref="SimScene.Advance"/>, as winds can
        /// have a <see cref="YaspWind.Range"/>.
        /// </summary>
        /// <param name="scene">One that <see cref="CreateScene"/> made.</param>
        /// <param name="winds">Null: no wind.</param>
        public void SetWinds(SimScene scene, YaspWinds winds)
        {
            SimBlock block = scene.Block;
            block.Complete();
            SimData data = block.Data;
            List<ChainDescription> chains = Simulation.Chains;
            for (int i = 0; i < chains.Count; i++)
                scene.SetWind(i, winds == null ? default : winds.At(FindInput(data, block.NodeIndex(chains[i].Nodes[0])).Position + data.Origin));
        }

        /// <summary>
        /// Gives all objects the pose that they have in the scene now. The character has to be in the pose of the animation, and not in the
        /// result of the last frame.
        /// </summary>
        /// <param name="scene">One that <see cref="CreateScene"/> made.</param>
        /// <param name="shownAs">The object to read instead of one in <see cref="Nodes"/>, such as the same bone of a copy. Null: that one itself.</param>
        public void ReadInputs(SimScene scene, Func<Transform, Transform> shownAs = null)
        {
            for (int i = 0; i < Nodes.Count; i++)
            {
                Transform obj = Nodes[i];
                if (obj is null) continue;
                Transform copy = shownAs?.Invoke(obj);
                if (copy != null) obj = copy;

                // A destroyed one stays where it was.
                if (obj == null) continue;
                if (Simulation.Nodes[i].WorldInput) scene.SetInputWorld(i, ScenePose.World(obj));
                else SetInput(scene, i, TransformLink.ReadLocal(obj));
            }
        }

        /// <summary>Moves the objects of <see cref="MovedNodes"/> to where the last frame has put them.</summary>
        /// <param name="scene">One that <see cref="CreateScene"/> made.</param>
        /// <param name="shownAs">The object to move instead of one in <see cref="Nodes"/>. Null: none, and that one stays as it is too.</param>
        public void WriteOutputs(SimScene scene, Func<Transform, Transform> shownAs = null)
        {
            foreach (int node in MovedNodes)
            {
                Transform obj = shownAs == null ? Nodes[node] : shownAs(Nodes[node]);
                LocalPose pose = scene.GetOutputLocal(node);
                if (obj == null || !pose.IsFinite) continue;
                obj.SetLocalPositionAndRotation(pose.Position, pose.Rotation);
                obj.localScale = pose.Scale;
            }
        }

        /// <summary>
        /// Reads the components again after something in them has changed, and gives the scene the new settings. They count from the next frame on,
        /// and the motion carries on. States that were saved before still have the motion with the old settings.
        /// </summary>
        /// <param name="scene">One that <see cref="CreateScene"/> made.</param>
        /// <returns>
        /// False if the scene can't go on with what is there now, for example with other bones, sources, colliders or another Tip Offset.
        /// Nothing has changed then, and it needs a new description and a new scene.
        /// </returns>
        public bool UpdateSettings(SimScene scene)
        {
            if (scene == null) throw new ArgumentNullException(nameof(scene));
            if (_root == null) return false;
            Contents before = _contents;
            bool isSame = false;
            try
            {
                ReadComponents();
                isSame = HasSameStructure(before.Scene, _contents.Scene);
            }
            finally
            {
                if (!isSame) _contents = before;
            }
            if (isSame) WriteSettings(scene.Block);
            return isSame;
        }

        // Adjust sees the new contents. Whoever calls this puts the old ones back if it can't use them.
        private void ReadComponents()
        {
            var components = new List<YaspComponent>(_root.GetComponentsInChildren<YaspComponent>(true));
            components.AddRange(_globalColliders);
            SceneDescription scene = SceneDescriptionBuilder.BuildAlone(_root, components, _rest);
            _contents = new Contents(scene);
            if (_adjust == null) return;
            _adjust(this);
            SimDescription simulation = scene.Simulation;
            if (simulation.Nodes.Count != scene.Nodes.Count || simulation.Chains.Count != scene.Chains.Count ||
                simulation.Constraints.Count != scene.Constraints.Count || simulation.Colliders.Count != scene.Colliders.Count)
                throw new InvalidOperationException("Adjust can only change settings. It can't add or remove nodes, chains, constraints or colliders.");
        }

        private void WriteSettings(SimBlock block)
        {
            SimDescription simulation = Simulation;
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                NodeDescription node = simulation.Nodes[i];
                if (node.WorldInput || node.Virtual) continue;
                int index = block.NodeIndex(i);
                LocalPose rest = _contents.IsMovedRoot[i] ? block.Data.InputLocal[index] : node.Rest;
                if (rest.IsFinite) block.SetRestLocal(index, rest);
            }
            for (int i = 0; i < simulation.Chains.Count; i++)
            {
                ChainDescription chain = simulation.Chains[i];
                bool starts = chain.Active && !block.Data.Chains[i].Active;
                block.SetRootMoves(i, _contents.RootMoves[i]);
                block.SetChainMotion(i, chain.Motion);
                block.SetChainActive(i, chain.Active);
                if (starts && _contents.SettleSeconds[i] > 0f) block.Settle(i, _contents.SettleSeconds[i]);
            }
            for (int i = 0; i < simulation.Constraints.Count; i++)
            {
                ConstraintDescription constraint = simulation.Constraints[i];
                block.SetConstraintSettings(i, constraint.Settings);
                block.SetConstraintWeight(i, constraint.Weight);
                for (int k = 0; k < constraint.Sources.Count; k++)
                {
                    block.SetSourceWeight(i, k, constraint.Sources[k].Weight);
                    block.SetSourceOffset(i, k, constraint.Sources[k].Offset);
                }
                block.SetConstraintActive(i, constraint.Active);
            }
            for (int i = 0; i < simulation.Colliders.Count; i++)
            {
                block.SetColliderSettings(i, simulation.Colliders[i].Settings);
                block.SetColliderActive(i, simulation.Colliders[i].Active);
            }
        }

        // Where the input of this frame puts a node. Relative to the origin of the block.
        private static WorldPose FindInput(in SimData data, int node)
        {
            NodeRecord record = data.Nodes[node];
            if (record.Has(NodeFlags.WorldInput)) return data.World[node];
            return (record.Parent < 0 ? data.ParentWorld(node) : FindInput(data, record.Parent)).Child(data.InputLocal[node]);
        }

        // Somewhere at the character, as floats are only exact close to it.
        private static float3 FindOrigin(SimDescription simulation)
        {
            foreach (NodeDescription node in simulation.Nodes)
                if (node.WorldInput || node.Parent < 0) return node.Rest.Position;
            return float3.zero;
        }

        // Whether only settings are different that WriteSettings can write.
        private static bool HasSameStructure(SceneDescription before, SceneDescription now)
        {
            SimDescription old = before.Simulation, simulation = now.Simulation;
            if (!IsSame(before.Nodes, now.Nodes, ReferenceEquals) || !IsSame(before.Colliders, now.Colliders, ReferenceEquals) ||
                !IsSame(before.Chains, now.Chains, (a, b) => ReferenceEquals(a.Component, b.Component)) ||
                !IsSame(before.Constraints, now.Constraints, (a, b) => ReferenceEquals(a.Component, b.Component))) return false;

            // The end of a last bone only gets its place when the simulation is made.
            return IsSame(old.Nodes, simulation.Nodes, (a, b) =>
                    a.Parent == b.Parent && a.WorldInput == b.WorldInput && a.Virtual == b.Virtual && (!a.Virtual || a.Rest.Equals(b.Rest))) &&
                IsSame(old.Chains, simulation.Chains, (a, b) =>
                    a.BranchTurn == b.BranchTurn && a.LocomotionNode == b.LocomotionNode && a.Order == b.Order &&
                    IsSame(a.Nodes, b.Nodes, (x, y) => x == y) && IsSame(a.Colliders, b.Colliders, (x, y) => x == y)) &&
                IsSame(old.Constraints, simulation.Constraints, (a, b) =>
                    a.Kind == b.Kind && a.Target == b.Target && a.UpNode == b.UpNode && a.HasEmptySources == b.HasEmptySources && a.Order == b.Order &&
                    IsSame(a.Sources, b.Sources, (x, y) => x.Node == y.Node)) &&
                IsSame(old.Colliders, simulation.Colliders, (a, b) => a.Node == b.Node);
        }

        private static bool IsSame<T>(List<T> a, List<T> b, Func<T, T, bool> isSame)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!isSame(a[i], b[i])) return false;
            return true;
        }
    }
}
