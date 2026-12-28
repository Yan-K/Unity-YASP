using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // What chains get in their steps when they run in the order of TaskGraph, together with everything else in random
    // descriptions: overlapping chains and constraints that wait for each other, also in loops.
    // There are so many values to compare that Assert only gets those that are wrong. It is far slower than comparing.
    public class StepOrderTests
    {
        private const float kTolerance = 1e-4f;

        // A scene without any movement has to stand still in every step of every frame. Mixing poses from before and after something
        // has run would make it shake.
        [Test]
        public void StillSceneStandsStillInEveryStep()
        {
            int colliders = 0;
            for (uint seed = 1; seed <= 300; seed++)
            {
                using var run = new GraphRun(seed) { IsRecording = false };
                for (int frame = 0; frame < 60; frame++) run.Frame(0.02f);

                run.IsRecording = true;
                run.Frame(0.02f);
                float3 origin = run.Block.Data.Origin;
                Dictionary<int, Seen> first = run.Steps.GroupBy(step => step.Chain).ToDictionary(steps => steps.Key, steps => steps.First());
                Assert.AreEqual(run.Block.Data.Chains.Length, first.Count);
                for (int frame = 0; frame < 12; frame++)
                {
                    if (frame == 6) run.Block.MoveOrigin(new float3(-3f, 2f, 5f));
                    run.Steps.Clear();
                    run.Frame(run.Random.NextFloat(0.001f, 0.05f));
                    float3 shift = run.Block.Data.Origin - origin;
                    foreach (Seen step in run.Steps)
                    {
                        Seen still = first[step.Chain];
                        WorldPose parent = Shifted(step.RootParent, shift);
                        if (!IsNear(still.RootParent, parent)) AssertNear(still.RootParent, parent, $"Seed {seed}, frame {frame}, chain {step.Chain}, parent of the root");
                        for (int i = 0; i < step.Branch.Length; i++)
                        {
                            WorldPose node = Shifted(step.Branch[i], shift);
                            if (!IsNear(still.Branch[i], node))
                                AssertNear(still.Branch[i], node, $"Seed {seed}, frame {frame}, chain {step.Chain}, node {i} of the branch");
                            if (!IsNear(step.BranchFromLocal[i], step.Branch[i]))
                                AssertNear(step.BranchFromLocal[i], step.Branch[i], $"Seed {seed}, frame {frame}, chain {step.Chain}, node {i} of the branch from its local pose");
                        }
                        for (int i = 0; i < step.Colliders.Length; i++)
                        {
                            WorldPose collider = Shifted(step.Colliders[i], shift);
                            if (!IsNear(still.Colliders[i], collider)) AssertNear(still.Colliders[i], collider, $"Seed {seed}, frame {frame}, chain {step.Chain}, collider {i}");
                            colliders++;
                        }
                    }
                }
            }
            Assert.Greater(colliders, 0);
        }

        // Everything jumps around, and chains and constraints are switched on and off.
        [Test]
        public void StepsOnlyReadWhatIsFinalOrFromTheLastFrame()
        {
            int late = 0, onTime = 0;
            for (uint seed = 1; seed <= 300; seed++)
            {
                using var run = new GraphRun(seed);
                SimData data = run.Block.Data;
                run.Frame(0.04f);
                Dictionary<int, WorldPose> lastParents = run.Parents.ToDictionary(parent => parent.Key, parent => parent.Value);
                for (int frame = 0; frame < 20; frame++)
                {
                    for (int node = 0; node < data.Nodes.Length; node++) run.Block.SetInputLocal(node, run.RandomPose());
                    var restarted = new HashSet<int>();
                    for (int chain = 0; chain < data.Chains.Length; chain++)
                    {
                        bool wasActive = data.Chains[chain].Active;
                        if (run.Random.NextInt(5) == 0) run.Block.SetChainActive(chain, !wasActive);
                        if (!wasActive && data.Chains[chain].Active) restarted.Add(chain);
                        if (run.Random.NextInt(10) != 0) continue;
                        // Either way, its steps don't come from where its parent was.
                        if (run.Random.NextBool()) run.Block.RestartChain(chain);
                        else run.Block.BringChain(chain);
                        restarted.Add(chain);
                    }
                    for (int i = 0; i < data.Constraints.Length; i++) run.Block.SetConstraintActive(i, run.Random.NextInt(5) > 0);

                    WorldPose[] last = data.PreviousWorld.ToArray();
                    run.Steps.Clear();
                    run.Reads.Clear();
                    run.Parents.Clear();
                    run.Frame(0.04f);
                    WorldPose[] now = data.World.ToArray();

                    string what = $"Seed {seed}, frame {frame}";
                    foreach ((int node, WorldPose pose) in run.Reads)
                        if (!IsSame(now[node], pose)) Assert.Fail($"{what}, node {node} read by a constraint: {Text(pose)} instead of {Text(now[node])}");
                    foreach (int chain in restarted.Where(run.Parents.ContainsKey)) lastParents[chain] = run.Parents[chain];
                    foreach (Seen step in run.Steps)
                    {
                        WorldPose parent = PoseBlend.World(lastParents[step.Chain], run.Parents[step.Chain], step.Moment);
                        // Blended here a second time, and Mono doesn't always round that the same way.
                        if (!IsNear(parent, step.RootParent)) Assert.Fail($"{what}, chain {step.Chain}: {Text(step.RootParent)} instead of {Text(parent)}");
                        for (int i = 0; i < step.Colliders.Length; i++)
                        {
                            ChainColliderRecord collider = data.ChainColliders[data.Chains[step.Chain].FirstCollider + i];
                            int node = data.Colliders[collider.Index].Node;
                            WorldPose expected = collider.Late ? last[node] : PoseBlend.World(last[node], now[node], step.Moment);
                            if (!IsSame(expected, step.Colliders[i]))
                                Assert.Fail($"{what}, chain {step.Chain}, collider {i}: {Text(step.Colliders[i])} instead of {Text(expected)}");
                            if (collider.Late) late++;
                            else onTime++;
                        }
                    }

                    // Every chain takes at least one step, also when it has just started again. The next frame goes on from the last one.
                    foreach (Seen step in run.Steps.Where(step => !step.IsPreview)) lastParents[step.Chain] = step.RootParent;
                    int[] active = Enumerable.Range(0, data.Chains.Length).Where(i => data.Chains[i].Active).ToArray();
                    Assert.AreEqual(active, run.Steps.Where(step => !step.IsPreview).Select(step => step.Chain).Distinct().OrderBy(i => i).ToArray(), what);
                    Assert.AreEqual(active, run.Steps.Where(step => step.IsPreview).Select(step => step.Chain).OrderBy(i => i).ToArray(), what);
                }
            }
            Assert.Greater(late, 1000);
            Assert.Greater(onTime, 1000);
        }

        // The last bone of a chain is a chain of its own, and it comes first in the Inspector. So it runs on a parent that the long
        // chain moves afterwards.
        [Test]
        public void ChainThatRunsBeforeTheOneAboveIsNotShaken()
        {
            var description = new SimDescription();
            for (int i = 0; i < 4; i++) description.Nodes.Add(new NodeDescription { Parent = i - 1 });
            var above = new ChainDescription { Order = 1 };
            above.Nodes.AddRange(new[] { 1, 2, 3 });
            var below = new ChainDescription();
            below.Nodes.Add(3);
            description.Chains.Add(above);
            description.Chains.Add(below);
            using var run = new GraphRun(1, description);
            for (int frame = 0; frame < 10; frame++) run.Frame(0.04f);
            Assert.AreEqual(1, run.Block.Data.Tasks[0].Index);
            Seen[] seen = run.Steps.Where(step => step.Chain == 1).ToArray();
            Assert.Greater(seen.Length, 10);
            foreach (Seen step in seen) AssertNear(seen[0].RootParent, step.RootParent, "Parent of the second chain");
        }

        // The first bone of a chain follows the last one. The constraint runs first, so it gets where the chain was in the last frame,
        // and not where the input has the bone now.
        [Test]
        public void ConstraintThatFollowsTheChainItIsOnGetsTheLastFrame()
        {
            var description = new SimDescription();
            for (int i = 0; i < 4; i++) description.Nodes.Add(new NodeDescription { Parent = i - 1 });
            var chain = new ChainDescription();
            chain.Nodes.AddRange(new[] { 1, 2, 3 });
            description.Chains.Add(chain);
            var constraint = new ConstraintDescription { Target = 1, Order = 1 };
            constraint.Sources.Add(new SourceDescription(3));
            description.Constraints.Add(constraint);
            using var run = new GraphRun(1, description);
            run.Frame(0.04f);
            for (int frame = 0; frame < 10; frame++)
            {
                WorldPose last = run.Block.Data.World[3];
                for (int node = 0; node < 4; node++) run.Block.SetInputLocal(node, run.RandomPose());
                run.LateReads.Clear();
                run.Frame(0.04f);
                Assert.AreEqual(new[] { (3, last) }, run.LateReads.ToArray(), $"Frame {frame}");
                Assert.AreNotEqual(last, run.Block.Data.World[3]);
            }
        }

        private static WorldPose Shifted(WorldPose pose, float3 shift)
        {
            pose.Position += shift;
            return pose;
        }

        // Every field. The Equals of a struct does the same, but it is slow.
        private static bool IsSame(in WorldPose expected, in WorldPose actual) =>
            expected.Position.Equals(actual.Position) && expected.Rotation.Equals(actual.Rotation) && expected.Linear.Equals(actual.Linear) &&
            expected.Mirror.Equals(actual.Mirror);

        private static string Text(in WorldPose pose) => $"({pose.Position}, {pose.Rotation}, {pose.Linear})";

        private static bool IsNear(in WorldPose expected, in WorldPose actual) =>
            PoseAssert.IsNear(expected.Position, actual.Position, kTolerance) && PoseAssert.IsNear(expected.Rotation, actual.Rotation, kTolerance) &&
            PoseAssert.IsNear(expected.Linear, actual.Linear, kTolerance);

        private static void AssertNear(in WorldPose expected, in WorldPose actual, string what)
        {
            PoseAssert.Near(expected.Position, actual.Position, kTolerance, what);
            PoseAssert.Near(expected.Rotation, actual.Rotation, kTolerance, what);
            PoseAssert.Near(expected.Linear, actual.Linear, kTolerance, what);
        }

        // What one chain got in one step.
        private struct Seen
        {
            public int Chain;
            public float Moment;
            public bool IsPreview;
            public WorldPose RootParent;
            public WorldPose[] Colliders;

            // The root and everything below it, and the same worked out from the local poses.
            public WorldPose[] Branch;
            public WorldPose[] BranchFromLocal;
        }

        // Runs the tasks of a block like IslandJob does. A task moves everything it controls by a fixed distance.
        private sealed class GraphRun : IDisposable
        {
            public readonly SimBlock Block;
            public readonly List<Seen> Steps = new List<Seen>();

            // What every node that a constraint reads and the parent of each root was at that time, unless it was late.
            public readonly List<(int Node, WorldPose Pose)> Reads = new List<(int, WorldPose)>();

            // What the sources that were late had in the last frame.
            public readonly List<(int Node, WorldPose Pose)> LateReads = new List<(int, WorldPose)>();

            public readonly Dictionary<int, WorldPose> Parents = new Dictionary<int, WorldPose>();

            public Random Random;

            // Off for frames that only have to pass.
            public bool IsRecording = true;

            private bool _firstFrame = true;

            public GraphRun(uint seed, SimDescription description = null)
            {
                Random = new Random(seed);
                description ??= TaskGraphTests.RandomDescription(seed, 12, 3);
                foreach (NodeDescription node in description.Nodes) node.Rest = RandomPose();
                Block = new SimBlock(description, new float3(1f, 2f, 3f)) { StepRule = StepRule.Fixed(1.0 / 60.0, 6) };
            }

            public LocalPose RandomPose() => new LocalPose(Random.NextFloat3(-1f, 1f), Random.NextQuaternionRotation(), 1f);

            public void Frame(float deltaTime)
            {
                SimData data = Block.Data;
                new BeginFrameJob { Data = data, FirstFrame = _firstFrame }.Execute();
                _firstFrame = false;
                var solver = new MovingSolver { Steps = IsRecording ? Steps : null };
                foreach (SimTask task in data.Tasks)
                {
                    if (task.Kind == TaskKind.Chain)
                    {
                        ChainRecord chain = data.Chains[task.Index];
                        if (!chain.Active) continue;
                        Parents[task.Index] = data.ParentWorld(data.Joints[chain.FirstJoint].Node);
                        ChainStepper.Run(ref data, task.Index, deltaTime, ref solver);
                        continue;
                    }
                    ConstraintRecord constraint = data.Constraints[task.Index];
                    if (!constraint.Active) continue;
                    for (int i = constraint.FirstSource; i < constraint.FirstSource + constraint.SourceCount; i++)
                    {
                        int node = data.Sources[i].Node;
                        if (data.Sources[i].Late) LateReads.Add((node, data.PreviousWorld[node]));
                        else Reads.Add((node, data.World[node]));
                    }
                    if (constraint.UpNode >= 0 && !constraint.UpLate) Reads.Add((constraint.UpNode, data.World[constraint.UpNode]));
                    Move(ref data, constraint.Target);
                    Hierarchy.UpdateBranch(ref data, constraint.Target);
                }
                new EndFrameJob { Data = data }.Execute();
            }

            public void Dispose() => Block.Dispose();

            public static void Move(ref SimData data, int node)
            {
                LocalPose pose = data.OutputLocal[node];
                pose.Position += new float3(0.3f, -0.2f, 0.5f);
                data.OutputLocal[node] = pose;
            }
        }

        private struct MovingSolver : IChainSolver
        {
            public List<Seen> Steps;

            public readonly bool ReadsInputWorld(in ChainRecord chain) => true;

            public readonly bool KeepsWorld => false;

            public void Step(ref SimData data, int chain, in ChainStep step)
            {
                ChainRecord record = data.Chains[chain];
                if (Steps != null) Steps.Add(Look(data, chain, record, step));
                for (int i = 0; i < record.JointCount; i++) GraphRun.Move(ref data, data.Joints[record.FirstJoint + i].Node);
            }

            private static Seen Look(in SimData data, int chain, in ChainRecord record, in ChainStep step)
            {
                int root = data.Joints[record.FirstJoint].Node;
                int count = data.Nodes[root].SubtreeEnd - root;
                var seen = new Seen
                {
                    Chain = chain,
                    Moment = step.Moment,
                    IsPreview = step.IsPreview,
                    RootParent = step.ParentWorld(data, root),
                    Colliders = new WorldPose[record.ColliderCount],
                    Branch = new WorldPose[count],
                    BranchFromLocal = new WorldPose[count]
                };
                for (int i = 0; i < count; i++)
                {
                    seen.Branch[i] = data.World[root + i];
                    seen.BranchFromLocal[i] = step.ParentWorld(data, root + i).Child(data.OutputLocal[root + i]);
                }
                for (int i = 0; i < record.ColliderCount; i++) seen.Colliders[i] = step.ColliderWorld(data, data.ChainColliders[record.FirstCollider + i]);
                return seen;
            }

            public void Restart(ref SimData data, int chain)
            {
            }

            public void Relocate(ref SimData data, int chain, in Relocation relocation)
            {
            }
        }
    }
}
