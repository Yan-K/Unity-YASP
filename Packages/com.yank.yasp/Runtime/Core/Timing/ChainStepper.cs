using System.Runtime.CompilerServices;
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
        // what a constraint blends with the animation stays. An end without an object can't be animated, so it always gets its rest pose.
        // With it, a rotation that is nearly the one that the chain itself gave the joint in the last frame isn't an animation, and the
        // joint keeps the rotation that it had on its own then. Where a constraint is on, ConstraintSolver.StartPose has already taken
        // care of that.
        public static void UseRestPoses(ref SimData data)
        {
            for (int chain = 0; chain < data.Chains.Length; chain++)
            {
                ChainRecord record = data.Chains[chain];
                if (!record.Active) continue;
                bool isRunning = !data.Clocks[chain].Starts;
                bool hasChanged = false;
                for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
                {
                    int node = data.Joints[i].Node;
                    JointHistory history = data.History[i];
                    LocalPose own = data.InputLocal[node];
                    LocalPose start = data.OutputLocal[node];
                    if (!record.BonesAreAnimated || data.Nodes[node].Has(NodeFlags.Virtual))
                    {
                        PoseParts animated = data.Nodes[node].Blended | PoseParts.Scale;
                        own = data.RestLocal[node].With(own, animated);
                        start = own.With(start, animated);
                    }
                    else if (data.Nodes[node].Constrained == PoseParts.None)
                    {
                        // A pinned joint was shown in its own rotation, so what is only nearly that one is a slow animation.
                        bool isNearlyShown = isRunning && math.all(math.abs(own.Rotation.value - history.Output.Rotation.value) < kSameRotation);
                        if (isNearlyShown && !(JointPin.IsFixed(data, i) && history.Output.Rotation.Equals(history.Own.Rotation))) own.Rotation = history.Own.Rotation;
                        start = own;
                    }
                    history.Own = own;
                    data.History[i] = history;
                    hasChanged |= !data.OutputLocal[node].Equals(start);
                    data.OutputLocal[node] = start;
                }

                // BeginFrameJob has just worked out World from the same poses, and bones that rest usually stay where they are.
                if (hasChanged) Hierarchy.UpdateBranch(ref data, data.Joints[record.FirstJoint].Node);
            }
        }

        // For chains that start in the same frame: all of them start from where they are before the first one moves, so a chain that
        // hangs from another one gets its first pull right away (mixed.md, M7). When some are already running, the others start
        // where those have just brought them.
        public static void StartTogether(ref SimData data, in Island island)
        {
            int end = island.FirstTask + island.TaskCount;
            bool resumes = false;
            for (int i = island.FirstTask; i < end; i++)
            {
                if (!IsActiveChain(data, data.Tasks[i])) continue;
                ChainClock clock = data.Clocks[data.Tasks[i].Index];
                if (!clock.Starts) return;
                resumes |= clock.State == ClockState.Resume;
            }

            var solver = new ChainSolver();
            if (!resumes)
            {
                for (int i = island.FirstTask; i < end; i++)
                    if (IsActiveChain(data, data.Tasks[i])) Start(ref data, data.Tasks[i].Index, ref solver);
                return;
            }

            // Chains can share bones, so each one takes its input before any has the pose that it goes on from. Then all of them stay in
            // that until the last one has started, or those that hang from another one would be pulled from where its rest pose is.
            for (int i = island.FirstTask; i < end; i++)
                if (IsActiveChain(data, data.Tasks[i])) TakeStart(ref data, data.Tasks[i].Index);
            for (int i = island.FirstTask; i < end; i++)
                if (IsActiveChain(data, data.Tasks[i])) StartFrom(ref data, data.Tasks[i].Index, ref solver);
            for (int i = island.FirstTask; i < end; i++)
                if (IsActiveChain(data, data.Tasks[i])) PutInputBack(ref data, data.Chains[data.Tasks[i].Index]);
        }

        public static void Run<T>(ref SimData data, int chain, float deltaTime, ref T solver) where T : struct, IChainSolver
        {
            ChainRecord record = data.Chains[chain];
            int root = data.Joints[record.FirstJoint].Node;
            ClockState state = data.Clocks[chain].State;
            bool starts = data.Clocks[chain].Starts;
            if (record.Paused)
            {
                if (starts) Start(ref data, chain, ref solver);
                Hold(ref data, chain, record);
                return;
            }
            if (starts) Start(ref data, chain, ref solver);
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
            if (solver.KeepsWorld) Hierarchy.UpdateBranchAfter(ref data, root, data.Joints[record.FirstJoint + record.JointCount - 1].Node);
            else Hierarchy.UpdateBranch(ref data, root);
            data.Clocks[chain] = clock;
        }

        private static bool IsActiveChain(in SimData data, in SimTask task) => task.Kind == TaskKind.Chain && data.Chains[task.Index].Active;

        private static float3 LocomotionOf(in SimData data, in ChainRecord record) =>
            record.LocomotionNode >= 0 ? data.World[record.LocomotionNode].Position : float3.zero;

        private static void Start<T>(ref SimData data, int chain, ref T solver) where T : struct, IChainSolver
        {
            bool isElsewhere = data.Poses.Length > 0 || data.Clocks[chain].State == ClockState.Resume;
            TakeStart(ref data, chain);
            StartFrom(ref data, chain, ref solver);
            if (isElsewhere) PutInputBack(ref data, data.Chains[chain]);
        }

        // While every joint is still in its input pose.
        private static void TakeStart(ref SimData data, int chain)
        {
            ChainRecord record = data.Chains[chain];
            TakeInput(ref data, record);
            if (data.Clocks[chain].State == ClockState.Resume) FindMissingDown(ref data, record);
        }

        // Joints that something has turned meanwhile rest in another pose than before, and so does everything below them. Down is where it is
        // in that one.
        private static void FindMissingDown(ref SimData data, in ChainRecord record)
        {
            // Parents come before their children.
            for (int i = record.FirstJoint + 1; i < record.FirstJoint + record.JointCount; i++)
            {
                if (math.any(data.States[data.Joints[i].Parent].StartDown != 0f)) continue;
                JointState state = data.States[i];
                state.StartDown = float3.zero;
                data.States[i] = state;
            }
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointState state = data.States[i];
                if (math.any(state.StartDown != 0f)) continue;
                state.StartDown = ChainSolver.FindDown(data.World[data.Joints[i].Node]);
                data.States[i] = state;
            }
        }

        // OutputLocal is the input again, as Run can take it once more in this frame.
        private static void PutInputBack(ref SimData data, in ChainRecord record)
        {
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++) data.OutputLocal[data.Joints[i].Node] = data.History[i].Input;
            Hierarchy.UpdateBranch(ref data, data.Joints[record.FirstJoint].Node);
        }

        // Leaves the pose that the chain starts from in OutputLocal.
        private static void StartFrom<T>(ref SimData data, int chain, ref T solver) where T : struct, IChainSolver
        {
            ChainRecord record = data.Chains[chain];
            int root = data.Joints[record.FirstJoint].Node;
            Forget(ref data, record, data.Clocks[chain].State == ClockState.Resume);
            Hierarchy.UpdateBranch(ref data, root);
            solver.Restart(ref data, chain);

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

        // Leaves the pose to start from in OutputLocal. Posed joints start in their pose (JointPose), but only for Restart: see Start. What is
        // known of the pose to go on from already has that in it.
        private static void Forget(ref SimData data, in ChainRecord record, bool resumes)
        {
            bool hasPoses = data.Poses.Length > 0;
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointHistory history = data.History[i];
                PoseParts known = resumes ? KnownParts(data, record, i) : PoseParts.None;
                history.StepInput = history.Input;
                history.Output = history.Input.With(history.Output, known);
                if (hasPoses && JointPose.IsPosed(data.Poses[i]) && (known & PoseParts.Rotation) == 0)
                    history.Output.Rotation = JointPose.Apply(history.Input.Rotation, data.Poses[i]);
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

        // Of the pose to go on from. A chain that hasn't run yet has no rotations at all. The chain never moves its first joint, what a constraint
        // controls is where that puts it, and nobody can see where an end without an object was.
        private static PoseParts KnownParts(in SimData data, in ChainRecord record, int joint)
        {
            NodeRecord node = data.Nodes[data.Joints[joint].Node];
            LocalPose pose = data.History[joint].Output;
            if (node.Has(NodeFlags.Virtual) || math.all(pose.Rotation.value == 0f)) return PoseParts.None;
            var known = PoseParts.None;
            if (joint != record.FirstJoint && math.all(math.isfinite(pose.Position))) known |= PoseParts.Position;
            if (math.all(math.isfinite(pose.Rotation.value))) known |= PoseParts.Rotation;
            return known & ~node.Constrained;
        }

        private static void Step<T>(ref SimData data, int chain, in ChainRecord record, in ChainStep step, ref T solver) where T : struct, IChainSolver
        {
            if (solver.ReadsInputWorld(record)) PlaceInput(ref data, record, step);
            else SetInput(ref data, record, step.Moment);
            solver.Step(ref data, chain, step);
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointHistory history = data.History[i];
                history.Output = data.OutputLocal[data.Joints[i].Node];
                if (!step.IsPreview) history.StepRotation = history.Output.Rotation;
                data.History[i] = history;
            }
        }

        // The input pose of the joints at the end of the step, without World.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void SetInput(ref SimData data, in ChainRecord record, float moment)
        {
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointHistory history = data.History[i];
                data.OutputLocal[data.Joints[i].Node] = PoseBlend.Local(history.StepInput, history.Input, moment);
            }
        }

        // The same with World of the root and everything below it.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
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
