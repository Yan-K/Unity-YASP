using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // Nodes in these tests are described depth first, so they keep their numbers.
    public class TaskGraphTests
    {
        [Test]
        public void EmptyGraph()
        {
            TaskGraph graph = Build(Describe());
            Assert.IsEmpty(graph.Tasks);
            Assert.IsEmpty(graph.Islands);
            Assert.IsEmpty(graph.Loops);

            graph = Build(Describe(-1, 0, 0));
            Assert.IsEmpty(graph.Tasks);
            Assert.IsEmpty(graph.Islands);
        }

        [Test]
        public void ChainsBelowChainsRunFromTheTopDown()
        {
            SimDescription description = Describe(-1, 0, 1, 2, 3, 4, 5);
            AddChain(description, 5, 6);
            AddChain(description, 1, 2);
            // Node 4 moves with the first chain, although this one isn't directly below it.
            AddChain(description, 4);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "chain 1, chain 2, chain 0");
            Assert.AreEqual(1, graph.Islands.Length);
            Assert.IsEmpty(graph.Loops);
        }

        [Test]
        public void ConstraintThenPhysicsThenConstraint()
        {
            // 1 is moved to 5, the chain hangs from 1, and 4 follows the end of the chain.
            SimDescription description = Describe(-1, 0, 1, 2, 0, 0);
            AddConstraint(description, 4, 3);
            AddChain(description, 2, 3);
            AddConstraint(description, 1, 5);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 1, chain 0, constraint 0");
            Assert.AreEqual(1, graph.Islands.Length);
            Assert.IsEmpty(graph.Loops);
            Assert.IsEmpty(graph.LateSources);
        }

        [Test]
        public void SourcesWaitForEverythingAboveThem()
        {
            // The source is 3. The constraint on 1 and the one on 2 both move it.
            SimDescription description = Describe(-1, 0, 1, 2, 0, 0);
            AddConstraint(description, 2, 5);
            AddConstraint(description, 4, 3);
            AddConstraint(description, 1, 5);
            AssertTasks(Build(description), "constraint 2, constraint 0, constraint 1");
        }

        [Test]
        public void ConstraintsWaitForWhatDefinesUp()
        {
            // 2 and 4 are only there to say what up is. The chain moves 2, and the second constraint moves 4.
            SimDescription description = Describe(-1, 0, 1, 0, 0);
            AddConstraint(description, 4).UpNode = 2;
            AddConstraint(description, 3).UpNode = 4;
            AddChain(description, 1, 2);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "chain 0, constraint 0, constraint 1");
            Assert.AreEqual(1, graph.Islands.Length);
            Assert.IsEmpty(graph.LateUpNodes);
        }

        [Test]
        public void UpThatDependsOnTheConstraintIsLate()
        {
            SimDescription description = Describe(-1, 0, 1, 0);
            AddConstraint(description, 3);
            AddConstraint(description, 1, 0).UpNode = 2;
            TaskGraph graph = Build(description);
            AssertLoops(graph, "constraint 1");
            Assert.AreEqual(new[] { 1 }, graph.LateUpNodes);
            Assert.IsEmpty(graph.LateSources);
        }

        [Test]
        public void ChainsWaitForTheirColliders()
        {
            SimDescription description = Describe(-1, 0, 1, 0, 3);
            description.Colliders.Add(new ColliderDescription { Node = 0 });
            description.Colliders.Add(new ColliderDescription { Node = 4 });
            AddChain(description, 1, 2).Colliders.AddRange(new[] { 0, 1 });
            AddChain(description, 3, 4).Colliders.Add(0);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "chain 1, chain 0");
            Assert.AreEqual(1, graph.Islands.Length);
        }

        // mixed.md, M7. Chain 0 is the highest task, but chain 1 starts together with it, and that has to be where constraint 0 puts it.
        [Test]
        public void ConstraintsThatNeedNoChainRunBeforeAllChains()
        {
            SimDescription description = Describe(-1, 0, 1, 0, 3, 0, 0);
            description.Colliders.Add(new ColliderDescription { Node = 2 });
            AddChain(description, 1, 2);
            AddChain(description, 4).Colliders.Add(0);
            AddConstraint(description, 3, 5);
            AddConstraint(description, 6, 2);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 0, chain 0, chain 1, constraint 1");
            Assert.AreEqual(1, graph.Islands.Length);
        }

        [Test]
        public void TasksOnTheSameNodeRunInInspectorOrderButConstraintsFirst()
        {
            SimDescription description = Describe(-1, 0, 1);
            AddConstraint(description, 1).Order = 3;
            AddConstraint(description, 1).Order = -5;
            AddConstraint(description, 1).Order = 1;
            AddConstraint(description, 1).Order = 1;
            AddChain(description, 1, 2).Order = 2;
            AddChain(description, 1, 2).Order = -9;
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 1, constraint 2, constraint 3, constraint 0, chain 1, chain 0");
            Assert.AreEqual(1, graph.Islands.Length);
            Assert.IsEmpty(graph.Loops);
        }

        [Test]
        public void SeveralConstraintsOnOneNodeAreNotShared()
        {
            SimDescription description = Describe(-1, 0);
            AddConstraint(description, 1);
            AddConstraint(description, 1);
            Assert.IsEmpty(Build(description).SharedNodes);
        }

        // A tail whose first bone is bound to the hips. If the physics went first, the constraint would undo it.
        [Test]
        public void TailBoundToTheHipsHasItsConstraintFirst([Values(0, 1, 2)] int chainOrder, [Values(0, 1, 2)] int constraintOrder)
        {
            // 1 is the hips, and the tail is 2, 3, 4.
            SimDescription description = Describe(-1, 0, 0, 2, 3);
            AddChain(description, 2, 3, 4).Order = chainOrder;
            ConstraintDescription constraint = AddConstraint(description, 2, 1);
            constraint.Kind = ConstraintKind.Parent;
            constraint.Order = constraintOrder;
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 0, chain 0");
            Assert.IsEmpty(graph.Loops);
            Assert.IsEmpty(graph.LateSources);
        }

        // The chain also moves the parent of every bone but the first, and the constraint moves the bones after its own.
        [Test]
        public void ConstraintOnAnyBoneOfAChainRunsBeforeIt([Values(1, 3, 4)] int bone, [Values(0, 1)] int chainOrder, [Values(0, 1)] int constraintOrder)
        {
            SimDescription description = Describe(-1, 0, 1, 2, 3, 0, 0);
            AddChain(description, 1, 2, 3, 4).Order = chainOrder;
            AddConstraint(description, bone, 5).Order = constraintOrder;
            // Reads the end of the chain, so it waits for both.
            AddConstraint(description, 6, 4);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 0, chain 0, constraint 1");
            Assert.IsEmpty(graph.Loops);
            Assert.AreEqual(1, graph.SharedNodes.Length);
            Assert.AreEqual((bone, 0, 0), (graph.SharedNodes[0].Node, graph.SharedNodes[0].Chain, graph.SharedNodes[0].Constraint));
        }

        [TestCase(1, 3)]
        [TestCase(3, 1)]
        [TestCase(2, 2)]
        public void ConstraintThatFollowsTheChainItIsOnIsALoop(int bone, int source)
        {
            SimDescription description = Describe(-1, 0, 1, 2);
            AddConstraint(description, bone, 0, source).Order = 1;
            AddChain(description, 1, 2, 3);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 0, chain 0");
            AssertLoops(graph, "constraint 0, chain 0");
            Assert.AreEqual(new[] { 1 }, graph.LateSources);
        }

        [Test]
        public void ConstraintBelowItsOwnTargetIsALoop()
        {
            SimDescription description = Describe(-1, 0, 1, 0);
            AddConstraint(description, 1, 3, 2);
            AddConstraint(description, 3);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 1, constraint 0");
            AssertLoops(graph, "constraint 0");
            Assert.AreEqual(new[] { 1 }, graph.LateSources);
        }

        [Test]
        public void ChainWithAColliderOnItselfIsALoop()
        {
            SimDescription description = Describe(-1, 0, 1, 2);
            description.Colliders.Add(new ColliderDescription { Node = 3 });
            description.Colliders.Add(new ColliderDescription { Node = 0 });
            AddChain(description, 1, 2).Colliders.AddRange(new[] { 1, 0 });
            TaskGraph graph = Build(description);
            AssertTasks(graph, "chain 0");
            AssertLoops(graph, "chain 0");
            Assert.AreEqual(new[] { 1 }, graph.LateColliders);
        }

        [Test]
        public void OnlyOneTaskOfALoopReadsTooEarly()
        {
            // Each of the five needs the next one, and the last one needs the first. 6 only reads from the loop.
            SimDescription description = Describe(-1, 0, 0, 0, 0, 0, 0);
            for (int i = 1; i <= 5; i++) AddConstraint(description, i, i % 5 + 1);
            AddConstraint(description, 6, 3);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 0, constraint 4, constraint 3, constraint 2, constraint 1, constraint 5");
            AssertLoops(graph, "constraint 0, constraint 4, constraint 3, constraint 2, constraint 1");
            Assert.AreEqual(new[] { 0 }, graph.LateSources);
            Assert.IsEmpty(graph.LateColliders);
        }

        // constraints.md, C21. The place in the hierarchy doesn't matter.
        [Test]
        public void ALoopStartsInInspectorOrder([Values(0, 1)] int first, [Values] bool below)
        {
            SimDescription description = Describe(-1, 0, below ? 1 : 0, 0);
            AddConstraint(description, 1, 3);
            AddConstraint(description, 2, 3);
            AddConstraint(description, 3, 1, 2);
            description.Constraints[2].Order = first == 0 ? -1 : 1;
            TaskGraph graph = Build(description);
            AssertTasks(graph, first == 0 ? "constraint 2, constraint 0, constraint 1" : "constraint 0, constraint 1, constraint 2");
            Assert.AreEqual(1, graph.Loops.Length);
        }

        [Test]
        public void ParentsStayFirstInALoop()
        {
            // 1 needs 4, which needs 3, which needs the end of the chain below 1. Only the first of those can be late.
            SimDescription description = Describe(-1, 0, 1, 0, 0);
            AddConstraint(description, 1, 4);
            AddChain(description, 2);
            AddConstraint(description, 3, 2);
            AddConstraint(description, 4, 3);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 0, chain 0, constraint 1, constraint 2");
            Assert.AreEqual(new[] { 0 }, graph.LateSources);
        }

        [Test]
        public void TwoLoopsAreReportedSeparately()
        {
            // 1 and 2 need each other, 3 and 4 too, and 3 also needs 1.
            SimDescription description = Describe(-1, 0, 0, 0, 0);
            AddConstraint(description, 3, 4, 1);
            AddConstraint(description, 4, 3);
            AddConstraint(description, 1, 2);
            AddConstraint(description, 2, 1);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 2, constraint 3, constraint 0, constraint 1");
            AssertLoops(graph, "constraint 2, constraint 3", "constraint 0, constraint 1");
            Assert.AreEqual(1, graph.Islands.Length);
        }

        [Test]
        public void NodeBetweenTwoJointsIsALoop()
        {
            // The chain moves 1 and 3, and the constraint 2 in between: each one moves a parent of the other.
            SimDescription description = Describe(-1, 0, 1, 2);
            AddConstraint(description, 2);
            AddChain(description, 1, 3);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "chain 0, constraint 0");
            AssertLoops(graph, "chain 0, constraint 0");
            Assert.IsEmpty(graph.SharedNodes);
        }

        [Test]
        public void ConstraintsOnSeveralBonesOfAChainAreNoLoop()
        {
            // 2 is the parent of 3. Where the chain is in the Inspector doesn't matter.
            SimDescription description = Describe(-1, 0, 1, 2, 3);
            AddConstraint(description, 3).Order = 1;
            AddConstraint(description, 2).Order = 3;
            AddChain(description, 1, 2, 3, 4).Order = 2;
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 1, constraint 0, chain 0");
            Assert.IsEmpty(graph.Loops);
        }

        [Test]
        public void SharedNodesWinOverTheHierarchy()
        {
            // The constraint goes before the first chain, as both move 3, and that before the second one, as both move 2. But 2 is the
            // parent of 3, and the second chain leaves 3 out.
            SimDescription description = Describe(-1, 0, 1, 2, 2);
            AddChain(description, 1, 2, 3);
            AddChain(description, 2, 4).Order = 1;
            AddConstraint(description, 3).Order = 2;
            TaskGraph graph = Build(description);
            AssertTasks(graph, "constraint 0, chain 0, chain 1");
            AssertLoops(graph, "constraint 0, chain 0, chain 1");
        }

        [Test]
        public void ConstraintWaitsForEveryChainThatMovesItsParent()
        {
            // The first chain also has the bone of the constraint, so the constraint goes before it. The other two share 3, and the
            // last one goes first there: it doesn't wait for the second one, although that moves its parent. The constraint has to
            // wait for both.
            SimDescription description = Describe(-1, 0, 1, 2, 3, 4, 3);
            AddChain(description, 1, 4, 5, 6).Order = 2;
            AddChain(description, 2, 3, 6).Order = 1;
            AddChain(description, 3, 4);
            AddConstraint(description, 5);
            TaskGraph graph = Build(description);
            AssertTasks(graph, "chain 2, chain 1, constraint 0, chain 0");
            Assert.IsEmpty(graph.Loops);
        }

        [Test]
        public void UnconnectedTasksAreSeparateIslands()
        {
            // Two chains and a constraint on the same head, which nothing moves. The constraint follows the second chain.
            SimDescription description = Describe(-1, 0, 1, 2, 1, 4, 1, 1);
            AddChain(description, 4, 5);
            AddChain(description, 2, 3);
            AddConstraint(description, 7, 6);
            AddConstraint(description, 6, 3);
            AddConstraint(description, 0).Active = false;
            TaskGraph graph = Build(description);
            Assert.AreEqual(1, graph.Islands.Length, "Turning a constraint on doesn't build the graph again, so it has to count");

            description.Constraints.RemoveAt(2);
            graph = Build(description);
            AssertTasks(graph, "chain 1, constraint 1, constraint 0, chain 0");
            Assert.AreEqual(new[] { (0, 3), (3, 1) }, graph.Islands.Select(i => (i.FirstTask, i.TaskCount)).ToArray());
        }

        [TestCase(3, 3)]
        [TestCase(6, 2)]
        [TestCase(12, 1)]
        [TestCase(24, 2)]
        public void RandomGraphsFollowTheRules(int taskCount, int readCount)
        {
            for (uint seed = 1; seed <= 400; seed++)
            {
                SimDescription description = RandomDescription(seed, taskCount, readCount);
                var layout = new SimLayout(description);
                var graph = new TaskGraph(layout, description);
                try
                {
                    new ExpectedOrder(layout, description).Check(graph);
                }
                catch (AssertionException e)
                {
                    throw new AssertionException($"Seed {seed}: {e.Message}", e);
                }
                AssertSame(graph, new TaskGraph(layout, description));
                AssertSame(graph, Build(RandomDescription(seed, taskCount, readCount)));
            }
        }

        // Each of the three needs the next one, and the last one needs the first. One is off or has no weight.
        [TestCase("active", 0, "constraint 0, constraint 2, constraint 1")]
        [TestCase("active", 1, "constraint 0, constraint 1, constraint 2")]
        [TestCase("active", 2, "constraint 1, constraint 0, constraint 2")]
        [TestCase("weight", 0, "constraint 0, constraint 2, constraint 1")]
        [TestCase("weight", 1, "constraint 1, constraint 0, constraint 2")]
        [TestCase("weight", 2, "constraint 2, constraint 1, constraint 0")]
        [TestCase("source", 0, "constraint 0, constraint 2, constraint 1")]
        [TestCase("source", 1, "constraint 1, constraint 0, constraint 2")]
        [TestCase("source", 2, "constraint 2, constraint 1, constraint 0")]
        public void WhatIsOffIsNoReasonToWait(string way, int off, string expected)
        {
            SimDescription description = Describe(-1, 0, 0, 0);
            for (int i = 0; i < 3; i++) AddConstraint(description, i + 1, (i + 1) % 3 + 1);
            var layout = new SimLayout(description);
            string before = Names(layout.Tasks);
            switch (way)
            {
                case "active": layout.Constraints[off].Active = false; break;
                case "weight": layout.Constraints[off].Weight = 0f; break;
                case "source": layout.Sources[off].Weight = 0f; break;
            }
            layout.Sort();
            Assert.AreEqual(expected, Names(layout.Tasks));
            for (int i = 0; i < 3; i++) Assert.IsFalse(i != off && layout.Sources[i].Late, $"Constraint {i}");
            layout.Constraints[off].Active = true;
            layout.Constraints[off].Weight = layout.Sources[off].Weight = 1f;
            layout.Sort();
            Assert.AreEqual(before, Names(layout.Tasks));
            Assert.AreEqual(1, layout.Sources.Count(source => source.Late));
        }

        // Without any weight and with an animated target, it changes nothing. But it still looks at its sources for its smoothing.
        [Test]
        public void NothingWaitsForAConstraintThatLeavesTheAnimationAlone([Values(0, 1)] int off)
        {
            SimDescription description = Describe(-1, 0, 0);
            AddConstraint(description, 1, 2);
            AddConstraint(description, 2, 1);
            foreach (ConstraintDescription constraint in description.Constraints) constraint.Settings.Options = ConstraintOptions.TargetIsAnimated;
            description.Constraints[off].Weight = 0f;
            var layout = new SimLayout(description);
            layout.Sort();
            Assert.AreEqual($"constraint {1 - off}, constraint {off}", Names(layout.Tasks));
            Assert.IsEmpty(layout.Sources.Where(source => source.Late));
        }

        [TestCase(3, 3)]
        [TestCase(6, 2)]
        [TestCase(12, 1)]
        [TestCase(24, 2)]
        public void RandomGraphsFollowTheRulesForWhatIsOn(int taskCount, int readCount)
        {
            int sorted = 0;
            for (uint seed = 1; seed <= 200; seed++)
            {
                SimDescription description = RandomDescription(seed, taskCount, readCount);
                foreach (ConstraintDescription constraint in description.Constraints.Where(constraint => constraint.UpNode >= 0))
                {
                    constraint.Kind = ConstraintKind.Aim;
                    constraint.Settings.UpMode = UpMode.TowardNode;
                }
                var layout = new SimLayout(description);
                if (layout.Loops.Length == 0) continue;
                sorted++;
                SimLayout untouched = new SimLayout(description), other = new SimLayout(description);
                var random = new Random(seed);
                for (int round = 0; round < 4; round++)
                {
                    Switch(layout, seed, ref random);
                    layout.Sort();
                    var graph = new TaskGraph(other, description);
                    CopyRecords(layout, other);
                    graph.Sort();
                    try
                    {
                        new ExpectedOrder(layout, description, true).Check(graph);
                    }
                    catch (AssertionException e)
                    {
                        throw new AssertionException($"Seed {seed}, round {round}: {e.Message}", e);
                    }

                    // The order is right for everything there, so it never changes.
                    foreach (Island island in graph.Islands)
                    {
                        if (graph.Loops.Any(loop => loop.FirstTask >= island.FirstTask && loop.FirstTask < island.FirstTask + island.TaskCount)) continue;
                        string Of(SimTask[] tasks) => Names(tasks.Skip(island.FirstTask).Take(island.TaskCount));
                        Assert.AreEqual(Of(untouched.Tasks), Of(layout.Tasks), $"Seed {seed}, round {round}");
                    }

                    // What was on before makes no difference.
                    Assert.AreEqual(Names(graph.Tasks), Names(layout.Tasks), $"Seed {seed}, round {round}");
                }

                CopyRecords(untouched, layout);
                layout.Sort();
                Assert.AreEqual(Names(untouched.Tasks), Names(layout.Tasks), $"Seed {seed}, with everything on");
                AssertSame(untouched.Sources.Select(source => (source.Late, source.LateChain)).ToArray(), layout.Sources.Select(source => (source.Late, source.Late ? source.LateChain : 0)).ToArray());
                AssertSame(untouched.Constraints.Select(constraint => constraint.UpLate).ToArray(), layout.Constraints.Select(constraint => constraint.UpLate).ToArray());
                AssertSame(untouched.ChainColliders.Select(collider => collider.Late).ToArray(), layout.ChainColliders.Select(collider => collider.Late).ToArray());
            }
            Assert.Greater(sorted, 20);
        }

        private static void Switch(SimLayout layout, uint seed, ref Random random)
        {
            // From nearly everything on to nearly everything off.
            int chance = 2 + (int)(seed % 5);
            for (int i = 0; i < layout.Chains.Length; i++) layout.Chains[i].Active = random.NextInt(chance) > 0;
            for (int i = 0; i < layout.Colliders.Length; i++) layout.Colliders[i].Active = random.NextInt(chance) > 0;
            for (int i = 0; i < layout.Sources.Length; i++) layout.Sources[i].Weight = random.NextInt(chance) > 0 ? 0.5f : 0f;
            for (int i = 0; i < layout.Constraints.Length; i++)
            {
                layout.Constraints[i].Kind = (ConstraintKind)random.NextInt(6);
                layout.Constraints[i].Active = random.NextInt(chance) > 0;
                layout.Constraints[i].Weight = random.NextInt(chance) > 0 ? 0.5f : 0f;
                layout.Constraints[i].Settings.Options = (random.NextBool() ? ConstraintOptions.TargetIsAnimated : 0) | (random.NextInt(5) == 0 ? ConstraintOptions.HoldInWorld : 0);
                layout.Constraints[i].Settings.UpMode = (UpMode)random.NextInt(5);
            }
        }

        private static void CopyRecords(SimLayout from, SimLayout to)
        {
            from.Chains.CopyTo(to.Chains, 0);
            from.Colliders.CopyTo(to.Colliders, 0);
            from.Sources.CopyTo(to.Sources, 0);
            from.Constraints.CopyTo(to.Constraints, 0);
        }

        [Test]
        public void OrderOfTheDescriptionDoesNotMatter()
        {
            for (uint seed = 1; seed <= 200; seed++)
            {
                SimDescription description = RandomDescription(seed, 12, 2);
                var random = new Random(seed);
                int[] order = Shuffled(description.Chains.Count + description.Constraints.Count, ref random);
                for (int i = 0; i < order.Length; i++)
                {
                    if (i < description.Chains.Count) description.Chains[i].Order = order[i];
                    else description.Constraints[i - description.Chains.Count].Order = order[i];
                }
                int[] chains = Shuffled(description.Chains.Count, ref random);
                int[] constraints = Shuffled(description.Constraints.Count, ref random);
                var other = new SimDescription();
                other.Nodes.AddRange(description.Nodes);
                other.Colliders.AddRange(description.Colliders);
                other.Chains.AddRange(chains.Select(i => description.Chains[i]));
                other.Constraints.AddRange(constraints.Select(i => description.Constraints[i]));

                var expected = Build(description).Tasks.Select(t => (t.Kind, t.Index));
                var found = Build(other).Tasks.Select(t => (t.Kind, t.Kind == TaskKind.Chain ? chains[t.Index] : constraints[t.Index]));
                Assert.AreEqual(expected.ToArray(), found.ToArray(), $"Seed {seed}");
            }
        }

        [Test]
        public void ThousandsOfNestedConstraints()
        {
            const int count = 20000;
            SimDescription description = Describe(Enumerable.Range(-1, count).ToArray());
            for (int i = count - 1; i > 0; i--) AddConstraint(description, i, i - 1);
            TaskGraph graph = Build(description);
            Assert.AreEqual(Enumerable.Range(0, count - 1).Reverse().ToArray(), graph.Tasks.Select(t => t.Index).ToArray());
            Assert.IsEmpty(graph.Loops);
        }

        [Test]
        public void ThousandsOfTasksInOneLoop()
        {
            // Every constraint needs both of its neighbours, so there is a loop between each two.
            const int count = 20000;
            SimDescription description = Describe(Enumerable.Range(-1, count + 1).Select(i => Math.Min(i, 0)).ToArray());
            for (int i = 1; i <= count; i++) AddConstraint(description, i, Math.Max(i - 1, 1), Math.Min(i + 1, count));
            TaskGraph graph = Build(description);
            Assert.AreEqual(1, graph.Loops.Length);
            Assert.AreEqual(count, graph.Loops[0].TaskCount);
            Assert.AreEqual(Enumerable.Range(0, count).ToArray(), graph.Tasks.Select(t => t.Index).ToArray());
        }

        [Test]
        public void ThousandsOfConstraintsOnOneChain()
        {
            const int count = 20000;
            SimDescription description = Describe(Enumerable.Range(-1, count).ToArray());
            AddChain(description, Enumerable.Range(0, count).ToArray()).Order = -1;
            for (int i = 0; i < count; i++) AddConstraint(description, i);
            TaskGraph graph = Build(description);
            Assert.AreEqual(Enumerable.Range(0, count).ToArray(), graph.Tasks.Take(count).Select(t => t.Index).ToArray());
            Assert.AreEqual(TaskKind.Chain, graph.Tasks[count].Kind);
            Assert.AreEqual(count, graph.SharedNodes.Length);
            Assert.IsEmpty(graph.Loops);
        }

        private static void AssertTasks(TaskGraph graph, string expected) => Assert.AreEqual(expected, Names(graph.Tasks));

        private static void AssertLoops(TaskGraph graph, params string[] expected) =>
            Assert.AreEqual(expected, graph.Loops.Select(l => Names(graph.Tasks.Skip(l.FirstTask).Take(l.TaskCount))).ToArray());

        private static string Names(IEnumerable<SimTask> tasks) =>
            string.Join(", ", tasks.Select(t => (t.Kind == TaskKind.Chain ? "chain " : "constraint ") + t.Index));

        private static void AssertSame(TaskGraph a, TaskGraph b)
        {
            AssertSame(a.Tasks, b.Tasks);
            AssertSame(a.Islands, b.Islands);
            AssertSame(a.Loops, b.Loops);
            AssertSame(a.SharedNodes, b.SharedNodes);
            AssertSame(a.LateSources.ToArray(), b.LateSources.ToArray());
            AssertSame(a.LateUpNodes.ToArray(), b.LateUpNodes.ToArray());
            AssertSame(a.LateColliders.ToArray(), b.LateColliders.ToArray());
        }

        // Assert looks at every item, which is slow, so it only gets lists that differ.
        private static void AssertSame<T>(T[] a, T[] b)
        {
            if (!a.SequenceEqual(b)) Assert.AreEqual(a, b);
        }

        private static TaskGraph Build(SimDescription description) => new TaskGraph(new SimLayout(description), description);

        // Chains skip some of the nodes below their root, and everything overlaps, so all rules get in each other's way.
        internal static SimDescription RandomDescription(uint seed, int taskCount, int readCount)
        {
            var random = new Random(seed * 7919 + (uint)taskCount);
            int nodeCount = random.NextInt(2, 4 * taskCount);
            var parents = new int[nodeCount];
            for (int i = 0; i < nodeCount; i++) parents[i] = random.NextInt(Math.Max(-1, i - 5), i);
            SimDescription description = Describe(parents);
            for (int i = random.NextInt(1, 5); i > 0; i--)
                description.Colliders.Add(new ColliderDescription { Node = random.NextInt(nodeCount) });
            for (int i = 0; i < taskCount; i++)
            {
                int node = random.NextInt(nodeCount);
                int reads = random.NextInt(readCount + 1);
                int order = random.NextInt(4);
                if (random.NextInt(3) > 0)
                {
                    ConstraintDescription constraint = AddConstraint(description, node, Enumerable.Range(0, reads).Select(_ => random.NextInt(nodeCount)).ToArray());
                    constraint.Order = order;
                    if (random.NextInt(4) == 0) constraint.UpNode = random.NextInt(nodeCount);
                    continue;
                }
                var inside = new HashSet<int> { node };
                for (int k = node + 1; k < nodeCount; k++)
                    if (inside.Contains(parents[k])) inside.Add(k);
                ChainDescription chain = AddChain(description, inside.Where(k => k == node || random.NextInt(4) > 0).ToArray());
                chain.Order = order;
                for (int k = 0; k < reads; k++) chain.Colliders.Add(random.NextInt(description.Colliders.Count));
            }
            return description;
        }

        private static int[] Shuffled(int count, ref Random random)
        {
            int[] items = Enumerable.Range(0, count).ToArray();
            for (int i = count - 1; i > 0; i--)
            {
                int other = random.NextInt(i + 1);
                (items[i], items[other]) = (items[other], items[i]);
            }
            return items;
        }

        private static SimDescription Describe(params int[] parents)
        {
            var description = new SimDescription();
            foreach (int parent in parents) description.Nodes.Add(new NodeDescription { Parent = parent });
            return description;
        }

        private static ChainDescription AddChain(SimDescription description, params int[] nodes)
        {
            var chain = new ChainDescription();
            chain.Nodes.AddRange(nodes);
            description.Chains.Add(chain);
            return chain;
        }

        private static ConstraintDescription AddConstraint(SimDescription description, int target, params int[] sources)
        {
            var constraint = new ConstraintDescription { Target = target };
            foreach (int source in sources) constraint.Sources.Add(new SourceDescription(source));
            description.Constraints.Add(constraint);
            return constraint;
        }
    }
}
