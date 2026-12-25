using System;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // The objects of a case, which behave like those of a scene: what hangs from what, where it is, and what is switched on.
    internal sealed class CaseScene
    {
        public readonly LocalPose[] Local;
        private readonly int[] _parents;
        private readonly bool[] _active;

        public CaseScene(NodeData[] nodes)
        {
            Local = nodes.Select(node => node.Rest).ToArray();
            _parents = nodes.Select(node => node.Parent).ToArray();
            _active = nodes.Select(_ => true).ToArray();
        }

        // -1: none.
        public int Parent(int node) => _parents[node];

        // The one at the top of the scene, or -1 for a node that has no parent.
        public int TopAbove(int node)
        {
            int top = -1;
            for (int above = _parents[node]; above >= 0; above = _parents[above]) top = above;
            return top;
        }

        // -1 stands for the scene itself.
        public WorldPose World(int node) => node < 0 ? WorldPose.Identity : World(_parents[node]).Child(Local[node]);

        // Together with everything above it.
        public bool IsActive(int node)
        {
            for (; node >= 0; node = _parents[node])
                if (!_active[node]) return false;
            return true;
        }

        public void SetActive(int node, bool active) => _active[node] = active;

        // Like Transform.SetParent.
        public void SetParent(int node, int parent, bool keepWorld)
        {
            for (int above = parent; above >= 0; above = _parents[above])
                if (above == node) throw new ArgumentException("A node can't hang from itself.");
            WorldPose world = World(node);
            _parents[node] = parent;
            if (!keepWorld) return;

            WorldPose place = World(parent);
            SimErrors errors = SimErrors.None;
            LocalPose local = Local[node];
            local.Position = WorldToLocal.Position(place, world.Position, local.Position, ref errors);
            local.Rotation = WorldToLocal.Rotation(place, world.Rotation);
            local.Scale = WorldToLocal.Scale(place, local.Rotation, world.LossyScale, local.Scale, ref errors);
            Local[node] = local;
        }
    }
}
