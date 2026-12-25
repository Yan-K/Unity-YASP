using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // The three parts of a frame, in this order.

    [BurstCompile]
    internal struct BeginFrameJob : IJob
    {
        public SimData Data;

        // There is no last frame yet, so act as if it was the same as this one. Otherwise everything would start with a jump.
        public bool FirstFrame;

        // See SimBlock.
        public bool IgnoreMovement;

        // Of the frame. Only for movement bases.
        public float DeltaTime;

        public void Execute()
        {
            for (int i = 0; i < Data.Nodes.Length; i++)
            {
                SimErrors errors = SimErrors.None;
                if (Data.Nodes[i].Has(NodeFlags.WorldInput))
                {
                    if (!Data.World[i].IsFinite)
                    {
                        Data.World[i] = Data.PreviousWorld[i];
                        errors = SimErrors.InvalidInput;
                    }
                }
                else if (!Data.InputLocal[i].IsFinite)
                {
                    Data.InputLocal[i] = Data.PreviousInputLocal[i];
                    errors = SimErrors.InvalidInput;
                }
                Data.Errors[i] = errors;
                FindJump(i, Data.CarriedBy.Length > 0 ? CarryLastFrame(i) : float3.zero);
                Data.OutputLocal[i] = ConstraintSolver.StartPose(ref Data, i);
                Hierarchy.UpdateNode(ref Data, i);
            }

            if (Data.CarriedBy.Length > 0 || AnyBaseLast()) CarryChains();
            ConstraintSolver.BeginFrame(ref Data);
            ChainStepper.UseRestPoses(ref Data);
            GlobalCollision.FindNear(ref Data, FirstFrame || IgnoreMovement);
            if (!FirstFrame) return;
            Data.PreviousInputLocal.CopyFrom(Data.InputLocal);
            Data.PreviousWorld.CopyFrom(Data.World);
        }

        // Carried: how far the movement base of a chain has taken the node in this frame, if this is the highest one that rides on it. That
        // part of its movement doesn't count.
        private void FindJump(int node, float3 carried)
        {
            int parent = Data.Nodes[node].Parent;
            bool jumped = Data.Jumped[node];
            bool byItself = false;
            if (!Data.Nodes[node].Has(NodeFlags.WorldInput))
            {
                float3 movement = Data.InputLocal[node].Position - Data.PreviousInputLocal[node].Position;
                byItself = !FirstFrame && SimData.IsJump(math.mul(Data.ParentWorld(node).Linear, movement) - carried, Data.JumpDistance);
                jumped = byItself || (parent >= 0 && Data.Jumped[parent]);
                Data.Jumped[node] = jumped;
            }
            if (jumped || IgnoreMovement) BringLastFrame(node, byItself || parent < 0);
        }

        // A node that rides on a movement base: the last frame goes where the base has taken it. Returns how far that is for the highest
        // node that rides on it.
        private float3 CarryLastFrame(int node)
        {
            int chain = Data.CarriedBy[node];
            if (chain < 0 || FirstFrame) return float3.zero;
            ChainRecord record = Data.Chains[chain];
            ChainClock clock = Data.Clocks[chain];
            if (!record.HasBase || clock.BaseState == BaseState.None) return float3.zero;
            WorldPose before = Data.PreviousWorld[node];
            Data.PreviousWorld[node] = new Relocation(clock.BasePosition, clock.BaseRotation, record.Base.Position, record.Base.Rotation).Pose(before);
            return node == record.CarriedFrom ? Data.PreviousWorld[node].Position - before.Position : float3.zero;
        }

        private bool AnyBaseLast()
        {
            for (int i = 0; i < Data.Clocks.Length; i++)
                if (Data.Clocks[i].BaseState != BaseState.None) return true;
            return false;
        }

        // What chains remember in the world comes along with their bases too, and the speed of their bones becomes relative to the base when
        // they get on, and relative to the world when they get off. A chain that starts while it rides starts without speed on the base.
        // One that comes along with a jump has its speed relative to its root already.
        private void CarryChains()
        {
            for (int chain = 0; chain < Data.Chains.Length; chain++)
            {
                ChainRecord record = Data.Chains[chain];
                ChainClock clock = Data.Clocks[chain];
                bool moves = record.Active && clock.State != ClockState.Reset;
                bool jumps = record.IgnoresJumps && Data.Jumped[Data.Joints[record.FirstJoint].Node];
                if (!record.HasBase)
                {
                    if (clock.BaseState == BaseState.None) continue;
                    if (clock.BaseState == BaseState.Riding && moves && !jumps) ChainStepper.AddSpeed(ref Data, chain, clock, 1f);
                    clock.BaseState = BaseState.None;
                    Data.Clocks[chain] = clock;
                    continue;
                }
                float3 position = record.Base.Position;
                quaternion rotation = record.Base.Rotation;
                if (!moves) clock.BaseState = BaseState.Riding;
                else if (clock.BaseState != BaseState.None && !FirstFrame)
                {
                    quaternion turn = math.normalize(math.mul(rotation, math.conjugate(clock.BaseRotation)));
                    float part = Data.StepRule.StepSeconds / Data.StepRule.MovementTime(DeltaTime);
                    clock.BaseStepMove = part * (position - clock.BasePosition);
                    clock.BaseStepTurn = math.slerp(quaternion.identity, turn, part);
                    if (clock.BaseState == BaseState.Known) ChainStepper.AddSpeed(ref Data, chain, clock, -1f);
                    Data.Clocks[chain] = clock;
                    ChainStepper.Carry(ref Data, chain, new Relocation(clock.BasePosition, clock.BaseRotation, position, rotation));
                    clock = Data.Clocks[chain];
                    clock.BaseState = BaseState.Riding;
                }
                else if (clock.BaseState == BaseState.None) clock.BaseState = jumps ? BaseState.Riding : BaseState.Known;
                clock.BasePosition = position;
                clock.BaseRotation = rotation;
                Data.Clocks[chain] = clock;
            }
        }

        // Puts PreviousWorld where the last frame would have been. OutputLocal still has its shape.
        private void BringLastFrame(int node, bool byItself)
        {
            if (Data.Nodes[node].Has(NodeFlags.WorldInput))
            {
                Data.PreviousWorld[node] = Data.World[node];
                return;
            }
            LocalPose last = Data.OutputLocal[node];
            if (byItself)
            {
                LocalPose from = Data.PreviousInputLocal[node];
                LocalPose to = Data.InputLocal[node];
                quaternion turn = math.mul(to.Rotation, math.conjugate(from.Rotation));
                last.Position = to.Position + math.rotate(turn, last.Position - from.Position);
                last.Rotation = math.mul(turn, last.Rotation);
                Data.PreviousInputLocal[node] = to;
            }
            int parent = Data.Nodes[node].Parent;
            WorldPose above = parent >= 0 ? Data.PreviousWorld[parent] : Data.ParentWorld(node);
            Data.PreviousWorld[node] = above.Child(last);
        }
    }

    [BurstCompile]
    internal struct IslandJob : IJobParallelFor
    {
        public SimData Data;
        public float DeltaTime;

        public void Execute(int index)
        {
            Island island = Data.Islands[index];

            // Its own copy, for the places of the global colliders in this island.
            SimData data = Data;
            bool hasPlaces = GlobalCollision.StartPlaces(ref data, island);
            bool anyChain = false;
            for (int i = 0; i < island.TaskCount; i++)
            {
                SimTask task = data.Tasks[island.FirstTask + i];
                switch (task.Kind)
                {
                    case TaskKind.Chain:
                        // After the constraints that don't need a chain, or bones would swing because of where those put them.
                        if (!anyChain) ChainStepper.StartTogether(ref data, island);
                        anyChain = true;
                        if (data.Chains[task.Index].Active) ChainStepper.Run(ref data, task.Index, DeltaTime);
                        break;
                    case TaskKind.Constraint:
                        ConstraintSolver.Solve(ref data, task.Index, DeltaTime);
                        if (data.Constraints[task.Index].Active) FollowJump(task.Index);
                        break;
                }
            }
            if (hasPlaces) GlobalCollision.EndPlaces(data.Globals.Places);
        }

        // A target goes where its sources are. So it can jump without anything above it, or stay behind when that does.
        internal void FollowJump(int constraint)
        {
            ConstraintRecord record = Data.Constraints[constraint];
            bool jumped = Data.Jumped[record.Target];
            for (int i = 0; i < record.SourceCount && !jumped; i++)
            {
                SourceRecord source = Data.Sources[record.FirstSource + i];
                jumped = source.Weight != 0f && Data.Jumped[source.Node];
            }
            if (!jumped) return;

            WorldPose from = Data.PreviousWorld[record.Target];
            WorldPose to = Data.World[record.Target];
            if (!SimData.IsJump(to.Position - from.Position, Data.JumpDistance)) return;
            var relocation = new Relocation(from, to);
            for (int node = record.Target; node < Data.Nodes[record.Target].SubtreeEnd; node++)
            {
                Data.Jumped[node] = true;
                Data.PreviousWorld[node] = relocation.Pose(Data.PreviousWorld[node]);
            }
        }
    }

    [BurstCompile]
    internal struct EndFrameJob : IJob
    {
        public SimData Data;

        public void Execute()
        {
            Data.PreviousInputLocal.CopyFrom(Data.InputLocal);
            Data.PreviousWorld.CopyFrom(Data.World);
            for (int i = 0; i < Data.AnimatedParts.Length; i++) Data.AnimatedParts[i] = PoseParts.None;
        }
    }
}
