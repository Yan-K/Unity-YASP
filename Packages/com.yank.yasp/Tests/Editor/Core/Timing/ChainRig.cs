using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // What the chain saw in one step.
    internal struct StepRecord
    {
        public float Moment;
        public WorldPose PreviousRootParent;
        public WorldPose RootParent;
        public WorldPose Root;
        public WorldPose Between;
        public WorldPose Tip;
        public WorldPose Outside;
        public float3 TipPoint;
    }

    // Simple movement with a known result, just for these tests. Every joint turns around its own Y axis by kTurn in each step, and
    // the tip is drawn to its input pose in the world. Everything else keeps the input pose.
    internal struct RigSolver : IChainSolver
    {
        public const float kTurn = 0.05f;
        public const float kPull = 0.1f;

        public NativeArray<StepRecord> Records;
        public NativeArray<StepRecord> LastPreview;
        public NativeArray<int> StepCount;
        public NativeArray<int> PreviewCount;
        public NativeArray<int> RestartCount;
        public NativeArray<int> Turns;
        public NativeArray<float3> TipPoint;

        public void Step(ref SimData data, int chain, in ChainStep step)
        {
            ChainRecord record = data.Chains[chain];
            var seen = new StepRecord
            {
                Moment = step.Moment,
                PreviousRootParent = step.PreviousRootParent,
                RootParent = step.ParentWorld(data, ChainRig.kRoot),
                Root = data.World[ChainRig.kRoot],
                Between = data.World[ChainRig.kBetween],
                Tip = data.World[ChainRig.kTip],
                Outside = step.ColliderWorld(data, data.ChainColliders[record.FirstCollider]),
                TipPoint = math.lerp(TipPoint[0], data.World[ChainRig.kTip].Position, kPull)
            };

            float turns;
            if (step.IsPreview)
            {
                PreviewCount[0]++;
                LastPreview[0] = seen;
                // Without restore the part is simply the remainder.
                turns = Turns[0] + step.ShownPart(0f);
            }
            else
            {
                int index = StepCount[0]++;
                if (index < Records.Length) Records[index] = seen;
                TipPoint[0] = seen.TipPoint;
                turns = ++Turns[0];
            }
            for (int i = 0; i < record.JointCount; i++)
            {
                int node = data.Joints[record.FirstJoint + i].Node;
                LocalPose pose = data.OutputLocal[node];
                pose.Rotation = math.normalize(math.mul(pose.Rotation, quaternion.RotateY(kTurn * turns)));
                data.OutputLocal[node] = pose;
            }
        }

        public readonly bool ReadsInputWorld(in ChainRecord chain) => true;

        public readonly bool KeepsWorld => false;

        public void Restart(ref SimData data, int chain)
        {
            RestartCount[0]++;
            Turns[0] = 0;
            TipPoint[0] = data.World[ChainRig.kTip].Position;
        }

        public void Relocate(ref SimData data, int chain, in Relocation relocation) => TipPoint[0] = relocation.Point(TipPoint[0]);
    }

    // A chain whose whole surroundings move at constant speed, so the right input is known for any moment.
    internal sealed class ChainRig : IDisposable
    {
        public const int kParent = 0;
        public const int kRoot = 1;
        public const int kMiddle = 2;

        // Between two joints, but not part of the chain itself.
        public const int kBetween = 3;
        public const int kTip = 4;

        // Below the root, next to the chain.
        public const int kBeside = 5;
        public const int kOutside = 6;

        public static readonly int[] kJoints = { kRoot, kMiddle, kTip };

        public readonly SimBlock Block;
        public readonly RigSolver Solver;

        // Added to the time of the movement: everything jumps when this changes.
        public float Jump;

        // The joints keep the pose of the start, and only their surroundings move.
        public bool JointsAreStill;

        private readonly RunMode _mode;
        private readonly BurstSwitch _burst;
        private bool _firstFrame = true;

        public ChainRig(StepRule rule, RunMode mode = RunMode.Direct)
        {
            _mode = mode;
            _burst = new BurstSwitch(mode);
            var description = new SimDescription();
            foreach (int parent in new[] { -1, kParent, kRoot, kMiddle, kBetween, kRoot, -1 })
                description.Nodes.Add(new NodeDescription { Parent = parent, WorldInput = parent < 0 });
            var chain = new ChainDescription { Motion = new ChainMotion { BonesAreAnimated = true, Joints = new JointSettings[kJoints.Length] } };
            chain.Nodes.AddRange(kJoints);
            chain.Colliders.Add(0);
            description.Colliders.Add(new ColliderDescription { Node = kOutside });
            description.Chains.Add(chain);
            Block = new SimBlock(description, new float3(1f, 0f, 0f)) { StepRule = rule };
            Solver = new RigSolver
            {
                Records = new NativeArray<StepRecord>(1000, Allocator.Persistent),
                LastPreview = new NativeArray<StepRecord>(1, Allocator.Persistent),
                StepCount = new NativeArray<int>(1, Allocator.Persistent),
                PreviewCount = new NativeArray<int>(1, Allocator.Persistent),
                RestartCount = new NativeArray<int>(1, Allocator.Persistent),
                Turns = new NativeArray<int>(1, Allocator.Persistent),
                TipPoint = new NativeArray<float3>(1, Allocator.Persistent)
            };
        }

        public ChainClock Clock => Block.Data.Clocks[0];

        // Where everything is at some time, relative to the world.
        public static LocalPose Input(int node, double time)
        {
            var t = (float)time;
            switch (node)
            {
                case kParent: return new LocalPose(new float3(2f * t, 1f, -t), quaternion.AxisAngle(math.normalize(new float3(1f, 1f, 0f)), 2f * t), 1.5f);
                case kRoot: return new LocalPose(new float3(0f, 0.1f + 0.2f * t, 0f), quaternion.RotateZ(-1.5f * t), 1f);
                case kMiddle: return new LocalPose(new float3(0f, 0.3f, 0f), quaternion.RotateX(0.5f * t), 1.1f);
                case kOutside: return new LocalPose(new float3(0f, 3f * t, 0f), quaternion.RotateX(t), 1f);
                default: return new LocalPose(new float3(0f, 0.5f, 0f), quaternion.identity, 1f);
            }
        }

        public static WorldPose InputWorld(int node, double time)
        {
            switch (node)
            {
                case kParent:
                case kOutside: return WorldPose.Identity.Child(Input(node, time));
                case kRoot: return InputWorld(kParent, time).Child(Input(node, time));
                case kBeside: return InputWorld(kRoot, time).Child(Input(node, time));
                default: return InputWorld(node - 1, time).Child(Input(node, time));
            }
        }

        // One frame that ends at this time. Offset stands for a constraint that moves the root before the chain runs.
        public void Frame(double time, float deltaTime, float3 offset = default)
        {
            time += Jump;
            for (int node = 0; node < Block.NodeCount; node++)
            {
                if (node == kParent || node == kOutside) Block.SetInputWorld(node, InputWorld(node, time));
                else Block.SetInputLocal(node, Input(node, JointsAreStill ? 0.0 : time));
            }
            // BeginFrame also prepares the arrays of the global colliders, which a job needs even if there are none.
            var job = new FrameJob { Data = Block.BeginFrame().Data, Solver = Solver, DeltaTime = deltaTime, Offset = offset, FirstFrame = _firstFrame };
            _firstFrame = false;
            if (_mode == RunMode.Direct) job.Execute();
            else job.Schedule().Complete();
        }

        public void Dispose()
        {
            Block.Dispose();
            Solver.Records.Dispose();
            Solver.LastPreview.Dispose();
            Solver.StepCount.Dispose();
            Solver.PreviewCount.Dispose();
            Solver.RestartCount.Dispose();
            Solver.Turns.Dispose();
            Solver.TipPoint.Dispose();
            _burst.Dispose();
        }

        [BurstCompile]
        private struct FrameJob : IJob
        {
            public SimData Data;
            public RigSolver Solver;
            public float DeltaTime;
            public float3 Offset;
            public bool FirstFrame;

            public void Execute()
            {
                new BeginFrameJob { Data = Data, FirstFrame = FirstFrame }.Execute();
                LocalPose root = Data.OutputLocal[kRoot];
                root.Position += Offset;
                Data.OutputLocal[kRoot] = root;
                Hierarchy.UpdateBranch(ref Data, kRoot);
                if (Data.Chains[0].Active) ChainStepper.Run(ref Data, 0, DeltaTime, ref Solver);
                new EndFrameJob { Data = Data }.Execute();
            }
        }
    }
}
