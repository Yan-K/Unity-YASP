using System.Collections.Generic;
using System.Linq;

namespace YanK.Yasp.Core
{
    // What has to be the same in two simulations so that one can go on from the other's state: the nodes, and what belongs to each chain
    // and constraint. Numbers are those of the description. It never changes, so states can share it.
    internal sealed class SimStructure
    {
        private readonly (int Parent, bool WorldInput)[] _nodes;
        private readonly int[][] _chains;
        private readonly int[][] _constraints;

        public SimStructure(SimDescription description)
        {
            _nodes = description.Nodes.Select(node => (node.Parent, node.WorldInput)).ToArray();
            _chains = description.Chains.Select(chain => Join(chain.Nodes, chain.LocomotionNode, (int)chain.BranchTurn)).ToArray();
            _constraints = description.Constraints
                .Select(constraint => Join(constraint.Sources.Select(source => source.Node), (int)constraint.Kind, constraint.Target, constraint.UpNode)).ToArray();
        }

        // Null if they are the same.
        public string FindDifference(SimStructure other)
        {
            if (ReferenceEquals(this, other)) return null;
            if (_nodes.Length != other._nodes.Length) return $"It has {other._nodes.Length} nodes instead of {_nodes.Length}.";
            if (_chains.Length != other._chains.Length) return $"It has {other._chains.Length} chains instead of {_chains.Length}.";
            if (_constraints.Length != other._constraints.Length) return $"It has {other._constraints.Length} constraints instead of {_constraints.Length}.";
            for (int i = 0; i < _nodes.Length; i++)
                if (_nodes[i] != other._nodes[i]) return $"Node {i} has another parent, or only one of them is a WorldInput.";
            for (int i = 0; i < _chains.Length; i++)
                if (!_chains[i].SequenceEqual(other._chains[i])) return $"Chain {i} has other nodes, another LocomotionNode or another BranchTurn.";
            for (int i = 0; i < _constraints.Length; i++)
                if (!_constraints[i].SequenceEqual(other._constraints[i])) return $"Constraint {i} has another Kind or Target, other sources or another UpNode.";
            return null;
        }

        private static int[] Join(IEnumerable<int> nodes, params int[] first) => first.Concat(nodes).ToArray();
    }
}
