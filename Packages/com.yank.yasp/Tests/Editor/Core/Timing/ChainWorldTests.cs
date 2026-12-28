using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // ChainStepper leaves out every World that ChainSolver works out itself or never looks at, and those of a rest pose that hasn't changed.
    // Everything that runs after that still has to find the right ones. Every comparison here is of all bits.
    public class ChainWorldTests
    {
        public enum Situation
        {
            Swings,
            IsAnimated,
            GoesToAnotherRestPose,
            IsGrabbed,
            IsPosed,
            Pauses,
            Settles,
            Resumes
        }

        private const int kFrames = 60;

        // Chains.
        private const int kHair = 0, kRibbon = 1;

        // Nodes of the scene. The hair has branches and two objects that don't belong to it, one in the middle and one at the end. A ribbon hangs
        // from the last one, and what a constraint moves hangs from the hair.
        private const int kHead = 0, kRoot = 1, kClip = 2, kMiddle = 3, kBranch = 4, kEnd = 5, kPin = 6, kRibbonRoot = 7, kRibbonEnd = 8, kPulled = 9, kSource = 10;

        private static readonly int[] kParents = { -1, kHead, kRoot, kClip, kMiddle, kMiddle, kEnd, kPin, kRibbonRoot, kEnd, -1 };

        // Without any steps, with a preview that shows a part of one, at the end of one, and with several.
        private static readonly float[] kSeconds = { 1f / 60f, 1f / 144f, 0.031f, 0f, 1f / 60f, 1f / 45f };

        [Test]
        public void WorldFitsTheLocalPoses([Values] Situation situation)
        {
            using SimScene scene = NewScene(situation);
            var solver = new ChainSolver();
            for (int frame = 0; frame < kFrames; frame++)
            {
                Prepare(scene, situation, frame);
                Run(scene.Block, kSeconds[frame % kSeconds.Length], ref solver, $"Frame {frame}");
            }
        }

        [Test]
        public void WorldFitsTheLocalPosesOfEverythingElse()
        {
            using var scenario = new StateScenario(useJobs: false);
            var solver = new ChainSolver();
            for (int frame = 0; frame < StateScenario.kFrames; frame++)
            {
                scenario.SetSettings(frame);
                scenario.SetInput(frame);
                Run(scenario.Block, kSeconds[frame % kSeconds.Length], ref solver, $"Frame {frame}");
            }
        }

        [Test]
        public void StepsOnlyReadWhatTheyAskFor([Values] Situation situation)
        {
            using SimScene expected = NewScene(situation), scene = NewScene(situation);
            var solver = new BlindSolver();
            for (int frame = 0; frame < kFrames; frame++)
            {
                float seconds = kSeconds[frame % kSeconds.Length];
                Prepare(expected, situation, frame);
                Prepare(scene, situation, frame);
                expected.Advance(seconds);
                Run(scene.Block, seconds, ref solver, $"Frame {frame}");
                AssertSame(expected.Block.Data, scene.Block.Data, $"Frame {frame}");
            }
        }

        [Test]
        public void StepsOfEverythingElseOnlyReadWhatTheyAskFor()
        {
            using StateScenario expected = new StateScenario(useJobs: false), scenario = new StateScenario(useJobs: false);
            var solver = new BlindSolver();
            for (int frame = 0; frame < StateScenario.kFrames; frame++)
            {
                float seconds = kSeconds[frame % kSeconds.Length];
                foreach (StateScenario each in new[] { expected, scenario })
                {
                    each.SetSettings(frame);
                    each.SetInput(frame);
                }
                expected.Scene.Advance(seconds);
                Run(scenario.Block, seconds, ref solver, $"Frame {frame}");
                AssertSame(expected.Block.Data, scenario.Block.Data, $"Frame {frame}");
            }
        }

        // TakeInputJob relies on this.
        [Test]
        public void RestPosesHaveUnitRotations()
        {
            var description = new SimDescription();
            var random = new Random(5);
            for (int i = 0; i < 200; i++)
            {
                var rotation = new quaternion(random.NextFloat(0.1f, 10f) * random.NextQuaternionRotation().value);
                description.Nodes.Add(new NodeDescription { Rest = new LocalPose(0f, rotation, 1f) });
            }
            using var block = new SimBlock(description);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < block.NodeCount; i++)
                {
                    Assert.AreEqual(1f, math.length(block.Data.RestLocal[i].Rotation.value), 2e-7f, $"Pass {pass}, node {i}");
                    block.SetRestLocal(i, new LocalPose(0f, new quaternion(random.NextFloat(0.1f, 10f) * random.NextQuaternionRotation().value), 1f));
                }
            }
        }

        private static SimScene NewScene(Situation situation)
        {
            var description = new SimDescription();
            var random = new Random(11);
            foreach (int parent in kParents)
            {
                var rest = new LocalPose(random.NextFloat3(-0.1f, 0.1f) - new float3(0f, 0.1f, 0f), random.NextQuaternionRotation(), random.NextFloat3(0.8f, 1.2f));
                description.Nodes.Add(new NodeDescription { Parent = parent, Rest = rest, WorldInput = parent < 0 });
            }
            foreach (int node in new[] { kHead, kPin, kEnd })
            {
                var settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.08f, Rotation = quaternion.identity };
                description.Colliders.Add(new ColliderDescription { Node = node, Settings = settings });
            }
            AddChain(description, situation, new[] { kRoot, kMiddle, kBranch, kEnd });
            AddChain(description, situation, new[] { kRibbonRoot, kRibbonEnd });
            var constraint = new ConstraintDescription { Kind = ConstraintKind.Parent, Target = kPulled, Weight = 0.5f };
            constraint.Sources.Add(new SourceDescription(kSource));
            description.Constraints.Add(constraint);
            return new SimScene(description, new float3(0.4f, -0.3f, 1.2f));
        }

        // Also with colliders on the chain itself, which stay where they were in the last frame.
        private static void AddChain(SimDescription description, Situation situation, int[] nodes)
        {
            var motion = new ChainMotion { BonesAreAnimated = situation == Situation.IsAnimated, Joints = new JointSettings[nodes.Length] };
            for (int i = 0; i < nodes.Length; i++)
                motion.Joints[i] = new JointSettings
                {
                    ReturnStrength = 0.2f, Bounce = 0.7f, Gravity = 0.3f, GravityFalloff = 0.4f, Steadiness = 0.1f, Wind = 0.5f, StretchLimit = 0.4f, SquashLimit = 0.2f,
                    StretchResponse = 0.5f, StartRadius = 0.02f, EndRadius = 0.03f
                };
            var chain = new ChainDescription { Motion = motion, BranchTurn = BranchTurn.Average };
            chain.Nodes.AddRange(nodes);
            chain.Colliders.AddRange(new[] { 0, 1, 2 });
            description.Chains.Add(chain);
        }

        private static void Prepare(SimScene scene, Situation situation, int frame)
        {
            float time = 0.05f * frame;
            var head = new LocalPose(new float3(math.sin(3f * time), 0.2f * time, 0f), quaternion.Euler(math.sin(5f * time), time, 0.3f), new float3(1f, 1.2f, 0.9f));
            scene.SetInputWorld(kHead, WorldPose.Identity.Child(head));
            scene.SetInputWorld(kSource, WorldPose.Identity.Child(new LocalPose(new float3(0.5f, math.cos(4f * time), 0.2f), quaternion.RotateY(2f * time), 1f)));

            // Something animates the objects between the bones.
            scene.SetInputLocal(kClip, new LocalPose(new float3(0f, 0.02f * math.sin(6f * time), 0f), quaternion.RotateX(time), 1f));
            scene.SetInputLocal(kPin, new LocalPose(new float3(0.02f, 0.03f, 0f), quaternion.RotateZ(3f * time), 1.1f));
            scene.Block.SetWind(kHair, new ChainWind { Direction = new float3(1f, 0f, 0.3f), Strength = 0.4f, Turbulence = 0.5f, GustSpeed = 1f });
            switch (situation)
            {
                case Situation.IsAnimated:
                    scene.SetInputLocal(kMiddle, new LocalPose(new float3(0f, -0.1f, 0f), quaternion.RotateX(math.sin(7f * time)), 1f));
                    break;
                case Situation.GoesToAnotherRestPose:
                    if (frame % 20 != 10) break;
                    scene.Block.SetRestLocal(scene.Block.NodeIndex(kMiddle), new LocalPose(new float3(0f, -0.1f, 0.01f * frame), quaternion.RotateX(time), 1f));
                    break;
                case Situation.IsGrabbed:
                    if (frame == 10) scene.Grab(kHair, kEnd, head.Position);
                    if (frame > 10 && frame < 40) scene.MoveGrab(kHair, kEnd, head.Position + new float3(0.1f, -0.3f, 0.2f * math.sin(8f * time)));
                    if (frame == 40) scene.Release(kHair, kEnd);
                    break;
                case Situation.IsPosed:
                    if (frame == 10) scene.SetPose(kHair, kMiddle, quaternion.Euler(0.4f, 0f, 0.3f));
                    if (frame == 40) scene.ClearPose(kHair);
                    break;
                case Situation.Pauses:
                    scene.SetChainPaused(kHair, frame >= 10 && frame < 40);
                    break;
                case Situation.Settles:
                    if (frame % 20 == 10) scene.Settle(0.1f);
                    break;
                case Situation.Resumes:
                    if (frame % 20 == 10) scene.ResumeChain(kHair);
                    if (frame % 20 == 15) scene.Block.RestartChain(kRibbon);
                    break;
            }
        }

        // The same as SimBlock.Run with another solver, and with a look at World wherever something else could use it.
        private static void Run<T>(SimBlock block, float deltaTime, ref T solver, string when) where T : struct, IChainSolver
        {
            BeginFrameJob begin = block.BeginFrame(deltaTime);
            begin.Execute();
            SimData data = begin.Data;
            AssertWorldFits(data, when + ", at the start");
            var islands = new IslandJob { Data = data, DeltaTime = deltaTime };
            foreach (Island island in data.Islands)
            {
                bool anyChain = false;
                for (int i = island.FirstTask; i < island.FirstTask + island.TaskCount; i++)
                {
                    SimTask task = data.Tasks[i];
                    if (task.Kind == TaskKind.Constraint)
                    {
                        ConstraintSolver.Solve(ref data, task.Index, deltaTime);
                        if (data.Constraints[task.Index].Active) islands.FollowJump(task.Index);
                    }
                    else
                    {
                        if (!anyChain) ChainStepper.StartTogether(ref data, island);
                        anyChain = true;
                        if (data.Chains[task.Index].Active) ChainStepper.Run(ref data, task.Index, deltaTime, ref solver);
                    }
                    AssertWorldFits(data, $"{when}, after {task.Kind} {task.Index}");
                }
            }
            new EndFrameJob { Data = data }.Execute();
        }

        private static void AssertWorldFits(in SimData data, string when)
        {
            for (int node = 0; node < data.Nodes.Length; node++)
            {
                if (data.Nodes[node].Has(NodeFlags.WorldInput)) continue;
                WorldPose expected = data.ParentWorld(node).Child(data.OutputLocal[node]);
                WorldPose actual = data.World[node];
                if (!IsSame(expected, actual)) Assert.Fail($"{when}: node {node} is at {actual.Position} instead of {expected.Position}, or turned another way.");
            }
        }

        private static bool IsSame(in LocalPose a, in LocalPose b) => IsSame(a.Position, b.Position) && IsSame(a.Rotation, b.Rotation) && IsSame(a.Scale, b.Scale);

        private static bool IsSame(in WorldPose a, in WorldPose b) =>
            IsSame(a.Position, b.Position) && IsSame(a.Rotation, b.Rotation) && IsSame(a.Linear.c0, b.Linear.c0) && IsSame(a.Linear.c1, b.Linear.c1) &&
            IsSame(a.Linear.c2, b.Linear.c2) && IsSame(a.Mirror, b.Mirror);

        private static bool IsSame(float3 a, float3 b) => math.all(math.asuint(a) == math.asuint(b));

        private static bool IsSame(quaternion a, quaternion b) => math.all(math.asuint(a.value) == math.asuint(b.value));

        private static void AssertSame(in SimData expected, in SimData actual, string when)
        {
            for (int node = 0; node < expected.Nodes.Length; node++)
            {
                if (!IsSame(expected.OutputLocal[node], actual.OutputLocal[node])) Assert.Fail($"{when}: another local pose of node {node}.");
                if (!IsSame(expected.World[node], actual.World[node])) Assert.Fail($"{when}: another pose of node {node} in the world.");
            }
        }

        // ChainSolver, but before each step World is NaN for the root and everything below it, unless it has asked for the input pose there.
        private struct BlindSolver : IChainSolver
        {
            private static WorldPose Unknown => new WorldPose
            {
                Position = float.NaN,
                Rotation = new quaternion(new float4(float.NaN)),
                Linear = new float3x3(float.NaN),
                Mirror = float.NaN
            };

            private ChainSolver _solver;

            public void Step(ref SimData data, int chain, in ChainStep step)
            {
                int root = data.Joints[data.Chains[chain].FirstJoint].Node;
                if (!ReadsInputWorld(data.Chains[chain]))
                    for (int node = root; node < data.Nodes[root].SubtreeEnd; node++) data.World[node] = Unknown;
                _solver.Step(ref data, chain, step);
            }

            public readonly bool ReadsInputWorld(in ChainRecord chain) => _solver.ReadsInputWorld(chain);

            public readonly bool KeepsWorld => _solver.KeepsWorld;

            public void Restart(ref SimData data, int chain) => _solver.Restart(ref data, chain);

            public void Relocate(ref SimData data, int chain, in Relocation relocation) => _solver.Relocate(ref data, chain, relocation);
        }
    }
}
