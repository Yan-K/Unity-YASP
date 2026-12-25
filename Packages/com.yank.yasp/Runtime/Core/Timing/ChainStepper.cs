using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Takes one chain through a frame: the steps that are due, and then the pose to show.
    internal static class ChainStepper
    {
        // chain.md, N6. For each number of a rotation. About 0.015 degrees.
        private const float kSameRotation = 1e-4f;

        public static void Run(ref SimData data, int chain, float deltaTime)
        {
            var solver = new ChainSolver();
            Run(ref data, chain, deltaTime, ref solver);
        }

        // Before anything runs in a frame: puts the pose that the joints swing around into OutputLocal (chain.md, N6). Without
        // ChainMotion.BonesAreAnimated, whatever was animated is replaced by the rest pose, also where the root is (events.md, E3). Only
        // what a constraint blends with the animation stays.
        // With it, a rotation that is nearly the one that the chain itself gave the joint in the last frame isn't an animation, and the
        // joint keeps the rotation that it had on its own then. Where a constraint is on, ConstraintSolver.StartPose has already taken
        // care of that.
        public static void UseRestPoses(ref SimData data)
        {
            for (int chain = 0; chain < data.Chains.Length; chain++)
            {
                ChainRecord record = data.Chains[chain];
                if (!record.Active) continue;
                bool isRunning = data.Clocks[chain].State != ClockState.Reset;
                for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
                {
                    int node = data.Joints[i].Node;
                    JointHistory history = data.History[i];
                    LocalPose own = data.InputLocal[node];
                    LocalPose start = data.OutputLocal[node];
                    if (!record.BonesAreAnimated)
                    {
                        PoseParts animated = data.Nodes[node].Blended | PoseParts.Scale;
                        own = data.RestLocal[node].With(own, animated);
                        start = own.With(start, animated);
                    }
                    else if (data.Nodes[node].Constrained == PoseParts.None)
                    {
                        if (isRunning && math.all(math.abs(own.Rotation.value - history.Output.Rotation.value) < kSameRotation)) own.Rotation = history.Own.Rotation;
                        start = own;
                    }
                    history.Own = own;
                    data.History[i] = history;
                    data.OutputLocal[node] = start;
                }
                Hierarchy.UpdateBranch(ref data, data.Joints[record.FirstJoint].Node);
            }
        }

        // For chains that start in the same frame: all of them start from where they are before the first one moves, so a chain that
        // hangs from another one gets its first pull right away (mixed.md, M7). When some are already running, the others start
        // where those have just brought them.
        public static void StartTogether(ref SimData data, in Island island)
        {
            int end = island.FirstTask + island.TaskCount;
            for (int i = island.FirstTask; i < end; i++)
                if (IsActiveChain(data, data.Tasks[i]) && data.Clocks[data.Tasks[i].Index].State != ClockState.Reset) return;

            var solver = new ChainSolver();
            for (int i = island.FirstTask; i < end; i++)
                if (IsActiveChain(data, data.Tasks[i])) Start(ref data, data.Tasks[i].Index, ref solver);
        }

        public static void Run<T>(ref SimData data, int chain, float deltaTime, ref T solver) where T : struct, IChainSolver
        {
            ChainRecord record = data.Chains[chain];
            int root = data.Joints[record.FirstJoint].Node;
            ClockState state = data.Clocks[chain].State;
            if (record.Paused)
            {
                if (state == ClockState.Reset) Start(ref data, chain, ref solver);
                Hold(ref data, chain, record);
                return;
            }
            if (state == ClockState.Reset) Start(ref data, chain, ref solver);
            else if (state == ClockState.Paused)
            {
                ComeAlong(ref data, chain, ref solver);
                Stop(ref data, record);
                TakeInput(ref data, record);
            }
            else
            {
                // With a new root, RootParent is where the parent of that one was: see SimBlock.ContinueChain.
                bool jumped = record.IgnoresJumps && data.Jumped[root];
                if (jumped || state == ClockState.ComeAlong) ComeAlong(ref data, chain, ref solver);
                else if (state == ClockState.NewRoot) TakeRoot(ref data, chain, record);
                TakeInput(ref data, record);
            }

            ChainClock clock = data.Clocks[chain];
            WorldPose parent = data.ParentWorld(root);
            float3 locomotion = LocomotionOf(data, record);
            GlobalCollision.FindNear(ref data, record, clock.RootParent, parent);
            if (clock.Settle > 0f) Settle(ref data, chain, record, ref clock, parent, locomotion, ref solver);

            // All steps are between the input of the last step and the one of this frame. The time of the frame also counts after a restart.
            FrameSteps steps = data.StepRule.Divide(ref clock.Remainder, deltaTime);
            WorldPose from = clock.RootParent;
            float3 locomotionFrom = clock.Locomotion;
            float gusts = data.StepRule.StepSeconds * record.Wind.GustSpeed;
            for (int i = 1; i <= steps.Count; i++)
            {
                float moment = steps.EndOf(i);
                float3 locomotionTo = math.lerp(locomotionFrom, locomotion, moment);
                ChainStep step = ChainStep.Real(root, clock.RootParent, PoseBlend.World(from, parent, moment), moment);
                if (record.OnlyLocomotion) step = step.WithLocomotion(locomotionTo - clock.Locomotion);
                if (gusts != 0f) clock.WindTime = StepWind.Wrap(clock.WindTime + gusts);
                if (record.Wind.Strength > 0f) step = step.WithWind(new StepWind(record.Wind, clock.WindTime, data.Origin));
                Step(ref data, chain, record, step, ref solver);
                clock.RootParent = step.RootParent;
                clock.Locomotion = locomotionTo;
            }
            if (steps.Count > 0) KeepInput(ref data, record, steps.EndOf(steps.Count));

            // Also without any step or any time. The parent can have moved, and the joints would jump back to the input pose.
            ChainStep preview = ChainStep.Preview(root, clock.RootParent, parent, clock.Remainder);
            if (record.OnlyLocomotion) preview = preview.WithLocomotion(locomotion - clock.Locomotion);
            if (record.Wind.Strength > 0f) preview = preview.WithWind(new StepWind(record.Wind, StepWind.Wrap(clock.WindTime + clock.Remainder * gusts), data.Origin));
            Step(ref data, chain, record, preview, ref solver);
            Hierarchy.UpdateBranch(ref data, root);
            data.Clocks[chain] = clock;
        }

        private static bool IsActiveChain(in SimData data, in SimTask task) => task.Kind == TaskKind.Chain && data.Chains[task.Index].Active;

        private static float3 LocomotionOf(in SimData data, in ChainRecord record) =>
            record.LocomotionNode >= 0 ? data.World[record.LocomotionNode].Position : float3.zero;

        private static void Start<T>(ref SimData data, int chain, ref T solver) where T : struct, IChainSolver
        {
            ChainRecord record = data.Chains[chain];
            int root = data.Joints[record.FirstJoint].Node;
            TakeInput(ref data, record);
            Forget(ref data, record);
            Hierarchy.UpdateBranch(ref data, root);
            solver.Restart(ref data, chain);

            // OutputLocal is the input again, as Run can take it once more in this frame.
            if (data.Poses.Length > 0)
            {
                for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++) data.OutputLocal[data.Joints[i].Node] = data.History[i].Input;
                Hierarchy.UpdateBranch(ref data, root);
            }
            // Only the wind, Settle and the movement base go on.
            ChainClock clock = data.Clocks[chain];
            clock.Remainder = 0f;
            clock.RootParent = data.ParentWorld(root);
            clock.Locomotion = LocomotionOf(data, record);
            clock.State = ClockState.Running;
            data.Clocks[chain] = clock;
        }

        // For a movement base that has moved: everything that the chain remembers in the world comes along. Its shape and swing stay.
        internal static void Carry(ref SimData data, int chain, in Relocation relocation)
        {
            ChainClock clock = data.Clocks[chain];
            clock.RootParent = relocation.Pose(clock.RootParent);
            clock.Locomotion = relocation.Point(clock.Locomotion);
            data.Clocks[chain] = clock;
            ChainRecord record = data.Chains[chain];
            if (record.IsGrabbed) BringGrabs(ref data, record, relocation);
            new ChainSolver().Relocate(ref data, chain, relocation);
        }

        // The speed that the bones have from riding on the movement base, as it was in the last step: Sign 1 adds it, -1 takes it away.
        internal static void AddSpeed(ref SimData data, int chain, in ChainClock clock, float sign)
        {
            ChainRecord record = data.Chains[chain];
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointState state = data.States[i];
                float3 carried = clock.BasePosition + clock.BaseStepMove + math.rotate(clock.BaseStepTurn, state.End - clock.BasePosition);
                state.Velocity += sign * (carried - state.End);
                data.States[i] = state;
            }
        }

        // Steps where everything stays where it is in this frame, as if it had always been there. The steps of the frame start from there.
        private static void Settle<T>(ref SimData data, int chain, in ChainRecord record, ref ChainClock clock, in WorldPose parent, float3 locomotion, ref T solver)
            where T : struct, IChainSolver
        {
            int root = data.Joints[record.FirstJoint].Node;
            int count = (int)math.ceil(clock.Settle / data.StepRule.StepSeconds - 1e-3f);
            clock.Settle = 0f;
            clock.RootParent = parent;
            clock.Locomotion = locomotion;
            KeepInput(ref data, record, 1f);
            float gusts = data.StepRule.StepSeconds * record.Wind.GustSpeed;
            for (int i = 0; i < count; i++)
            {
                ChainStep step = ChainStep.Real(root, parent, parent, 1f);
                if (record.OnlyLocomotion) step = step.WithLocomotion(float3.zero);
                if (gusts != 0f) clock.WindTime = StepWind.Wrap(clock.WindTime + gusts);
                if (record.Wind.Strength > 0f) step = step.WithWind(new StepWind(record.Wind, clock.WindTime, data.Origin));
                Step(ref data, chain, record, step, ref solver);
            }
        }

        // The joints are shown as in the last frame, and nothing else changes. Only a root that goes from place to place still does that.
        private static void Hold(ref SimData data, int chain, in ChainRecord record)
        {
            if (record.RootMoves) HoldRoot(ref data, record);
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++) data.OutputLocal[data.Joints[i].Node] = data.History[i].Output;
            Hierarchy.UpdateBranch(ref data, data.Joints[record.FirstJoint].Node);
            ChainClock clock = data.Clocks[chain];
            clock.State = ClockState.Paused;
            data.Clocks[chain] = clock;
        }

        // It keeps the swing that it was shown with. StepInput stays, as the chain comes along from there when it goes on.
        private static void HoldRoot(ref SimData data, in ChainRecord record)
        {
            JointHistory root = data.History[record.FirstJoint];
            LocalPose pose = data.OutputLocal[data.Joints[record.FirstJoint].Node];
            if (pose.Equals(root.Input)) return;
            quaternion turn = math.mul(pose.Rotation, math.conjugate(root.Input.Rotation));
            root.Output = new LocalPose(pose.Position, math.normalize(math.mul(turn, root.Output.Rotation)), pose.Scale);
            root.Input = pose;
            data.History[record.FirstJoint] = root;
        }

        private static void Stop(ref SimData data, in ChainRecord record)
        {
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointState state = data.States[i];
                state.Velocity = float3.zero;
                data.States[i] = state;
            }
        }

        // Nobody knows where the parent of the root was in the last step, so it counts as standing still.
        private static void TakeRoot(ref SimData data, int chain, in ChainRecord record)
        {
            ChainClock clock = data.Clocks[chain];
            clock.RootParent = data.ParentWorld(data.Joints[record.FirstJoint].Node);
            clock.Locomotion = LocomotionOf(data, record);
            clock.State = ClockState.Running;
            data.Clocks[chain] = clock;
        }

        // The chain goes on as if its root had already been in its new place in the last step. Time doesn't start again.
        // Everything that a chain remembers in the world has to be moved here, see also ChainClock.Shift.
        private static void ComeAlong<T>(ref SimData data, int chain, ref T solver) where T : struct, IChainSolver
        {
            ChainRecord record = data.Chains[chain];
            ChainClock clock = data.Clocks[chain];
            JointHistory root = data.History[record.FirstJoint];
            int node = data.Joints[record.FirstJoint].Node;
            WorldPose parent = data.ParentWorld(node);
            var relocation = new Relocation(clock.RootParent.Child(root.StepInput), parent.Child(data.OutputLocal[node]));
            root.StepInput = data.OutputLocal[node];
            data.History[record.FirstJoint] = root;
            clock.RootParent = parent;
            clock.Locomotion = LocomotionOf(data, record);
            clock.State = ClockState.Running;
            data.Clocks[chain] = clock;
            if (record.IsGrabbed) BringGrabs(ref data, record, relocation);
            solver.Relocate(ref data, chain, relocation);
        }

        // Constraints have run since UseRestPoses. A place or rotation that they changed is blended over the steps of the frame, like the
        // parent of the root. So is the root itself if it goes from place to place. All others are already the new ones in the first step,
        // also when they are animated (chain.md, N6).
        private static void TakeInput(ref SimData data, in ChainRecord record)
        {
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointHistory history = data.History[i];
                LocalPose pose = data.OutputLocal[data.Joints[i].Node];
                bool goesThere = i == record.FirstJoint && record.RootMoves && !record.BonesAreAnimated;
                if (!goesThere && math.all(pose.Position == history.Own.Position)) history.StepInput.Position = pose.Position;
                if (!goesThere && math.all(pose.Rotation.value == history.Own.Rotation.value)) history.StepInput.Rotation = pose.Rotation;
                history.Input = pose;
                data.History[i] = history;
            }
        }

        // Leaves the pose to start from in OutputLocal. Posed joints start in their pose (JointPose), but only for Restart: see Start.
        private static void Forget(ref SimData data, in ChainRecord record)
        {
            bool hasPoses = data.Poses.Length > 0;
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointHistory history = data.History[i];
                history.StepInput = history.Input;
                history.Output = history.Input;
                if (hasPoses && JointPose.IsPosed(data.Poses[i])) history.Output.Rotation = JointPose.Apply(history.Input.Rotation, data.Poses[i]);
                history.StepRotation = history.Output.Rotation;
                data.OutputLocal[data.Joints[i].Node] = history.Output;
                data.History[i] = history;
            }
            if (!record.IsGrabbed) return;
            KeepGrabs(ref data, record, 1f);
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointGrab grab = data.Grabs[i];
                grab.HasPose = false;
                data.Grabs[i] = grab;
            }
        }

        private static void Step<T>(ref SimData data, int chain, in ChainRecord record, in ChainStep step, ref T solver) where T : struct, IChainSolver
        {
            PlaceInput(ref data, record, step);
            solver.Step(ref data, chain, step);
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointHistory history = data.History[i];
                history.Output = data.OutputLocal[data.Joints[i].Node];
                if (!step.IsPreview) history.StepRotation = history.Output.Rotation;
                data.History[i] = history;
            }
        }

        private static void PlaceInput(ref SimData data, in ChainRecord record, in ChainStep step)
        {
            int joint = record.FirstJoint;
            int lastJoint = record.FirstJoint + record.JointCount - 1;
            int root = data.Joints[joint].Node;
            int end = data.Nodes[root].SubtreeEnd;
            for (int node = root; node < end; node++)
            {
                LocalPose pose;
                if (node == data.Joints[joint].Node)
                {
                    pose = PoseBlend.Local(data.History[joint].StepInput, data.History[joint].Input, step.Moment);
                    data.OutputLocal[node] = pose;
                    if (joint < lastJoint) joint++;
                }
                else
                {
                    // Not part of the chain. Blended from the last frame, like colliders, and something that ran before can have moved it.
                    pose = PoseBlend.Local(data.PreviousInputLocal[node], data.InputLocal[node], step.Moment);
                    pose = PoseBlend.Add(pose, PoseBlend.Change(data.InputLocal[node], data.OutputLocal[node]));
                }
                data.World[node] = step.ParentWorld(data, node).Child(pose);
            }
        }

        private static void KeepInput(ref SimData data, in ChainRecord record, float moment)
        {
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointHistory history = data.History[i];
                history.StepInput = PoseBlend.Local(history.StepInput, history.Input, moment);
                data.History[i] = history;
            }
            if (record.IsGrabbed) KeepGrabs(ref data, record, moment);
        }

        // The hands move from one step to the next like the parent of the root.
        private static void KeepGrabs(ref SimData data, in ChainRecord record, float moment)
        {
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointGrab grab = data.Grabs[i];
                grab.StepTarget = grab.At(moment);
                data.Grabs[i] = grab;
            }
        }

        // Only where they were. When they haven't come along, they pull the chain back from there.
        private static void BringGrabs(ref SimData data, in ChainRecord record, in Relocation relocation)
        {
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointGrab grab = data.Grabs[i];
                grab.StepTarget = relocation.Point(grab.StepTarget);
                data.Grabs[i] = grab;
            }
        }
    }
}
