using System;
using System.Linq;
using NUnit.Framework;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    public class SimLayoutTests
    {
        [Test]
        public void NodesAreSortedDepthFirst()
        {
            // 0 and 5 are roots. 3 is a parent that comes after its child.
            SimDescription description = Describe(-1, 3, 0, 0, 2, -1, 3, 5);
            var layout = new SimLayout(description);
            // Order: 0, 2, 4, 3, 1, 6, 5, 7
            Assert.AreEqual(new[] { 0, 4, 1, 3, 2, 6, 5, 7 }, layout.NodeIndices);
            Assert.AreEqual(new[] { -1, 0, 1, 0, 3, 3, -1, 6 }, layout.Nodes.Select(n => n.Parent).ToArray());
            Assert.AreEqual(new[] { 6, 3, 3, 6, 5, 6, 8, 8 }, layout.Nodes.Select(n => n.SubtreeEnd).ToArray());
        }

        [Test]
        public void VeryDeepHierarchy()
        {
            const int count = 20000;
            var layout = new SimLayout(Describe(Enumerable.Range(-1, count).ToArray()));
            Assert.AreEqual(count - 2, layout.Nodes[count - 1].Parent);
            Assert.IsTrue(layout.Nodes.All(n => n.SubtreeEnd == count));
        }

        [Test]
        public void JointsHangFromTheClosestNodeInTheChain()
        {
            // 1 - 2 - 3 - 4, and 5 - 6 also below 1. Node 3 isn't part of the chain.
            SimDescription description = Describe(-1, 0, 1, 2, 3, 1, 5);
            description.Nodes[6].Virtual = true;
            var other = new ChainDescription();
            other.Nodes.Add(0);
            var chain = new ChainDescription();
            chain.Nodes.AddRange(new[] { 6, 4, 2, 5, 1 });
            description.Chains.Add(other);
            description.Chains.Add(chain);

            var layout = new SimLayout(description);
            Assert.AreEqual(1, layout.Chains[1].FirstJoint);
            Assert.AreEqual(new[] { 0, 1, 2, 4, 5, 6 }, layout.Joints.Select(j => j.Node).ToArray());
            Assert.AreEqual(new[] { -1, -1, 1, 2, 1, 4 }, layout.Joints.Select(j => j.Parent).ToArray());
            Assert.IsFalse(layout.Nodes[3].Has(NodeFlags.Written));
            Assert.AreEqual(NodeFlags.Written | NodeFlags.Virtual, layout.Nodes[6].Flags);
        }

        [Test]
        public void ReferencesPointToTheSortedNodes()
        {
            // Sorted as 0, 2, 1.
            SimDescription description = Describe(-1, 0, 0);
            description.Nodes[2].Parent = 0;
            description.Nodes.Insert(1, new NodeDescription { Parent = 2 });
            // Now 0 - 2 - 1 and 0 - 3.
            description.Colliders.Add(new ColliderDescription { Node = 3 });
            description.Colliders.Add(new ColliderDescription { Node = 1, Active = false });
            var chain = new ChainDescription();
            chain.Nodes.Add(3);
            chain.Colliders.Add(1);
            description.Chains.Add(chain);
            var constraint = new ConstraintDescription { Kind = ConstraintKind.Aim, Target = 1, Weight = 0.5f };
            constraint.Sources.Add(new SourceDescription(3, 0.25f));
            constraint.Sources.Add(new SourceDescription(2));
            description.Constraints.Add(constraint);
            description.Constraints.Add(new ConstraintDescription { Target = 3, UpNode = 1 });

            var layout = new SimLayout(description);
            Assert.AreEqual(new[] { 0, 2, 1, 3 }, layout.NodeIndices);
            Assert.AreEqual(new[] { 3, 2 }, layout.Colliders.Select(c => c.Node).ToArray());
            Assert.AreEqual(new[] { true, false }, layout.Colliders.Select(c => c.Active).ToArray());
            Assert.AreEqual(new[] { -1, 2 }, layout.Constraints.Select(c => c.UpNode).ToArray());
            Assert.AreEqual(new[] { 1 }, layout.ChainColliders.Select(c => c.Index).ToArray());
            Assert.AreEqual(ConstraintKind.Aim, layout.Constraints[0].Kind);
            Assert.AreEqual(2, layout.Constraints[0].Target);
            Assert.AreEqual(0.5f, layout.Constraints[0].Weight);
            Assert.AreEqual(new[] { 3, 1 }, layout.Sources.Select(s => s.Node).ToArray());
            Assert.AreEqual(new[] { 0.25f, 1f }, layout.Sources.Select(s => s.Weight).ToArray());
        }

        [Test]
        public void ConstraintsRunBeforeTheChainOnTheSameNode()
        {
            SimDescription description = Describe(-1, 0);
            description.Constraints.Add(new ConstraintDescription { Target = 1, Order = 2 });
            description.Constraints.Add(new ConstraintDescription { Target = 1, Order = 0 });
            var chain = new ChainDescription { Order = 1 };
            chain.Nodes.Add(1);
            description.Chains.Add(chain);

            var layout = new SimLayout(description);
            Assert.AreEqual(
                new[] { (TaskKind.Constraint, 1), (TaskKind.Constraint, 0), (TaskKind.Chain, 0) },
                layout.Tasks.Select(t => (t.Kind, t.Index)).ToArray());
            Assert.AreEqual(3, layout.Islands.Sum(i => i.TaskCount));
        }

        [Test]
        public void EmptyDescription()
        {
            var layout = new SimLayout(new SimDescription());
            Assert.IsEmpty(layout.Nodes);
            Assert.IsEmpty(layout.Islands);
        }

        [TestCase("doesn't exist", -1, 2)]
        [TestCase("doesn't exist", -2)]
        [TestCase("loop", 0)]
        [TestCase("loop", -1, 2, 1)]
        public void BadParentsAreRefused(string message, params int[] parents) => AssertRefused(Describe(parents), message);

        [Test]
        public void BadReferencesAreRefused()
        {
            AssertRefused(message: "no nodes", change: d => d.Chains.Add(new ChainDescription()));
            AssertRefused("doesn't exist", d => AddChain(d, 4));
            AssertRefused("twice", d => AddChain(d, 1, 1));
            AssertRefused("below one root", d => AddChain(d, 1, 2));
            AssertRefused("collider 0", d => AddChain(d, 1).Colliders.Add(0));
            AssertRefused("doesn't exist", d => d.Colliders.Add(new ColliderDescription { Node = -1 }));
            AssertRefused("doesn't exist", d => d.Constraints.Add(new ConstraintDescription { Target = 9 }));
            AssertRefused("doesn't exist", d =>
            {
                d.Constraints.Add(new ConstraintDescription { Target = 1 });
                d.Constraints[0].Sources.Add(new SourceDescription(7));
            });
            AssertRefused("doesn't exist", d => d.Constraints.Add(new ConstraintDescription { Target = 1, UpNode = 4 }));
            AssertRefused("doesn't exist", d => d.Constraints.Add(new ConstraintDescription { Target = 1, UpNode = -2 }));
            AssertRefused("from outside", d => AddChain(d, 3));
            AssertRefused("from outside", d => d.Constraints.Add(new ConstraintDescription { Target = 3 }));
            AssertRefused("can't have a parent", d => d.Nodes[1].WorldInput = true);
            AssertRefused("NaN", d => d.Nodes[1].Rest.Position.x = float.NaN);
        }

        // 1 and 2 are below 0, and 3 is a world input.
        private static void AssertRefused(string message, Action<SimDescription> change)
        {
            SimDescription description = Describe(-1, 0, 0, -1);
            description.Nodes[3].WorldInput = true;
            change(description);
            AssertRefused(description, message);
        }

        private static void AssertRefused(SimDescription description, string message)
        {
            var error = Assert.Throws<ArgumentException>(() => new SimLayout(description));
            StringAssert.Contains(message, error.Message);
        }

        private static ChainDescription AddChain(SimDescription description, params int[] nodes)
        {
            var chain = new ChainDescription();
            chain.Nodes.AddRange(nodes);
            description.Chains.Add(chain);
            return chain;
        }

        private static SimDescription Describe(params int[] parents)
        {
            var description = new SimDescription();
            foreach (int parent in parents) description.Nodes.Add(new NodeDescription { Parent = parent });
            return description;
        }
    }
}
