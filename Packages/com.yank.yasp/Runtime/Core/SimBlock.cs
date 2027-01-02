using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // One independent simulation. It owns all of its native memory, from the constructor until Dispose.
    // Nodes are numbered by their place in the block; NodeIndex turns an index of the description into that.
    public sealed partial class SimBlock : IDisposable
    {
        private readonly int[] _nodeIndices;
        private readonly int[] _jointIndices;
        private SimData _data;
        private JobHandle _running;
        private bool _firstFrame = true;
        private bool _ignoreMovement;

        // Only with loops, or else null. What was switched on or off since the last frame can change the order of their tasks.
        private readonly SimLayout _layout;
        private bool _orderChanged = true;

        // Throws ArgumentException when the description makes no sense. Nothing is allocated in that case.
        public SimBlock(SimDescription description, float3 origin = default)
        {
            var layout = new SimLayout(description);
            _nodeIndices = layout.NodeIndices;
            _jointIndices = layout.JointIndices;
            Loops = layout.Loops;
            SharedNodes = layout.SharedNodes;
            if (Loops.Count > 0) _layout = layout;
            _structure = new SimStructure(description);
            _globals = new BlockGlobals(layout.Chains.Length);
            _data = new SimData
            {
                Nodes = new NativeArray<NodeRecord>(layout.Nodes, Allocator.Persistent),
                RestLocal = new NativeArray<LocalPose>(layout.Rest, Allocator.Persistent),
                Chains = new NativeArray<ChainRecord>(layout.Chains, Allocator.Persistent),
                Joints = new NativeArray<JointRecord>(layout.Joints, Allocator.Persistent),
                JointSettings = new NativeArray<JointSettings>(layout.Joints.Length, Allocator.Persistent),
                ChainColliders = new NativeArray<ChainColliderRecord>(layout.ChainColliders, Allocator.Persistent),
                Constraints = new NativeArray<ConstraintRecord>(layout.Constraints, Allocator.Persistent),
                Sources = new NativeArray<SourceRecord>(layout.Sources, Allocator.Persistent),
                Colliders = new NativeArray<ColliderRecord>(layout.Colliders, Allocator.Persistent),
                Tasks = new NativeArray<SimTask>(layout.Tasks, Allocator.Persistent),
                Islands = new NativeArray<Island>(layout.Islands, Allocator.Persistent),
                InputLocal = new NativeArray<LocalPose>(layout.Rest, Allocator.Persistent),
                AnimatedParts = new NativeArray<PoseParts>(layout.Nodes.Length, Allocator.Persistent),
                OutputLocal = new NativeArray<LocalPose>(layout.Rest, Allocator.Persistent),
                ShownLocal = new NativeArray<LocalPose>(layout.Nodes.Length, Allocator.Persistent),
                World = new NativeArray<WorldPose>(layout.Nodes.Length, Allocator.Persistent),
                PreviousInputLocal = new NativeArray<LocalPose>(layout.Rest, Allocator.Persistent),
                PreviousWorld = new NativeArray<WorldPose>(layout.Nodes.Length, Allocator.Persistent),
                Clocks = new NativeArray<ChainClock>(layout.Chains.Length, Allocator.Persistent),
                History = new NativeArray<JointHistory>(layout.Joints.Length, Allocator.Persistent),
                States = new NativeArray<JointState>(layout.Joints.Length, Allocator.Persistent),
                Grabs = new NativeArray<JointGrab>(0, Allocator.Persistent),
                GrabbedJoints = new NativeArray<GrabbedJoint>(0, Allocator.Persistent),
                Poses = new NativeArray<quaternion>(0, Allocator.Persistent),
                Pins = new NativeArray<float>(0, Allocator.Persistent),
                PlacedColliders = new NativeArray<PlacedCollider>(layout.ChainColliders.Length, Allocator.Persistent),
                ConstraintStates = new NativeArray<ConstraintState>(layout.Constraints.Length, Allocator.Persistent),
                SourceOffsets = new NativeArray<RigidTransform>(layout.Sources.Length, Allocator.Persistent),
                Errors = new NativeArray<SimErrors>(layout.Nodes.Length, Allocator.Persistent),
                Jumped = new NativeArray<bool>(layout.Nodes.Length, Allocator.Persistent),
                CarriedBy = new NativeArray<int>(0, Allocator.Persistent),
                Origin = origin,
                StepRule = StepRule.Default,
                JumpDistance = float.PositiveInfinity
            };

            // The rest pose, also for WorldInput nodes until they get their first input.
            for (int i = 0; i < NodeCount; i++) _data.World[i] = _data.ParentWorld(i).Child(_data.RestLocal[i]);
            _data.PreviousWorld.CopyFrom(_data.World);

            for (int i = 0; i < NodeCount; i++) _data.ShownLocal[i] = new LocalPose(float.NaN, quaternion.identity, 1f);

            for (int i = 0; i < description.Chains.Count; i++)
                if (description.Chains[i].Motion != null) SetChainMotion(i, description.Chains[i].Motion);
            for (int i = 0; i < _data.Constraints.Length; i++) _data.ConstraintStates[i] = new ConstraintState { Offset = _data.Constraints[i].Settings.Offset };
            for (int i = 0; i < _data.Sources.Length; i++) _data.SourceOffsets[i] = _data.Sources[i].Offset;
        }

        public int NodeCount => _data.Nodes.Length;

        // For hints in the Inspector. Nothing is wrong with these, but they may not be what was meant.
        // Before the first frame, the tasks of a loop are a range of Data.Tasks. After that, their order is the one for what is on.
        public IReadOnlyList<TaskLoop> Loops { get; }
        public IReadOnlyList<SharedNode> SharedNodes { get; }

        // For jobs that fill InputLocal or World before a frame, or read OutputLocal after it.
        public SimData Data => _data;

        public int NodeIndex(int descriptionNode) => _nodeIndices[descriptionNode];

        // In meters. See SimData.
        public float JumpDistance
        {
            set
            {
                Complete();
                _data.JumpDistance = value;
            }
        }

        // Can be changed at any time. The chains carry on from where they are.
        public StepRule StepRule
        {
            get => _data.StepRule;
            set
            {
                Complete();
                _data.StepRule = value;
            }
        }

        // After SetInputLocal, when only some parts of the pose are new in this frame.
        internal void SetAnimatedParts(int node, PoseParts parts)
        {
            Complete();
            _data.AnimatedParts[node] = parts;
        }

        public void SetInputLocal(int node, in LocalPose pose)
        {
            if (_data.Nodes[node].Has(NodeFlags.WorldInput)) throw new ArgumentException("This node takes a world pose.");
            Complete();
            _data.InputLocal[node] = pose.Normalized;
            _data.AnimatedParts[node] = PoseParts.All;
        }

        // In world space, not relative to Origin.
        public void SetInputWorld(int node, WorldPose pose)
        {
            if (!_data.Nodes[node].Has(NodeFlags.WorldInput)) throw new ArgumentException("This node takes a local pose.");
            Complete();
            pose.Position -= _data.Origin;
            pose.Rotation = math.normalizesafe(pose.Rotation, quaternion.identity);
            _data.World[node] = pose;
        }

        public LocalPose GetOutputLocal(int node)
        {
            Complete();
            return _data.OutputLocal[node];
        }

        // In world space, not relative to Origin.
        public WorldPose GetOutputWorld(int node)
        {
            Complete();
            WorldPose pose = _data.World[node];
            pose.Position += _data.Origin;
            return pose;
        }

        public SimErrors GetErrors(int node)
        {
            Complete();
            return _data.Errors[node];
        }

        public void SetChainActive(int chain, bool active)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            if (active && !record.Active) RestartChain(chain);
            _orderChanged |= active != record.Active;
            record.Active = active;
            _data.Chains[chain] = record;
        }

        // The chain carries on from where it is, so this can be called before every frame. Copies the numbers.
        public void SetChainMotion(int chain, ChainMotion motion)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            if (motion.Joints.Length != record.JointCount) throw new ArgumentException("The motion is for another number of joints.");
            record.Advanced = motion.Advanced;
            record.BonesAreAnimated = motion.BonesAreAnimated;
            record.OnlyLocomotion = motion.OnlyLocomotion;
            record.GrabFollow = motion.GrabFollow;
            _data.Chains[chain] = record;
            for (int i = 0; i < record.JointCount; i++) _data.JointSettings[_jointIndices[record.FirstJoint + i]] = motion.Joints[i];
        }

        // The next frame is a new start for this chain, from its input pose: nothing from before is carried over.
        public void RestartChain(int chain)
        {
            Complete();
            ChainClock clock = _data.Clocks[chain];
            clock.State = ClockState.Reset;
            _data.Clocks[chain] = clock;
        }

        // The same, but the joints start from the pose that SetResumePose gave them, or else from the one that they were shown in last. So a chain
        // that is switched on again swings back to its input pose from where it stopped, without any speed. After SetChainActive, which restarts it.
        public void ResumeChain(int chain)
        {
            Complete();
            ChainClock clock = _data.Clocks[chain];
            clock.State = ClockState.Resume;
            _data.Clocks[chain] = clock;
        }

        // Before ResumeChain: the local pose that a joint is shown in now. Joint: its place in ChainDescription.Nodes. A position or rotation with
        // NaN isn't known, and starts from the input pose. So does the scale, which chains never change. Without its rotation, the joint and
        // everything below it also have a new rest pose, as gravity sees it: see JointState.StartDown.
        public void SetResumePose(int chain, int joint, in LocalPose shown)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            if (joint < 0 || joint >= record.JointCount) throw new ArgumentOutOfRangeException(nameof(joint));
            int index = _jointIndices[record.FirstJoint + joint];
            JointHistory history = _data.History[index];
            history.Output = shown;

            // Normalizing NaN would make it the identity.
            if (math.all(math.isfinite(shown.Rotation.value))) history.Output.Rotation = math.normalizesafe(shown.Rotation, quaternion.identity);
            else
            {
                history.Output.Rotation = new quaternion(float.NaN, float.NaN, float.NaN, float.NaN);
                JointState state = _data.States[index];
                state.StartDown = float3.zero;
                _data.States[index] = state;
            }
            _data.History[index] = history;
        }

        // The pose that chains without ChainMotion.BonesAreAnimated swing around. Those that are running just go there. To start
        // from it without any motion, it also needs RestartChain or SetChainActive.
        public void SetRestLocal(int node, in LocalPose pose)
        {
            if (!pose.IsFinite) throw new ArgumentException("The pose has NaN or infinity.");
            Complete();
            _data.RestLocal[node] = pose.Normalized;
        }

        // After a break, and when a chain starts again. The next frame acts as if everything had already been where it is then, in the
        // shape that it had in the last frame. What chains remember isn't changed.
        public void IgnoreMovement() => _ignoreMovement = true;

        // In the next frame the chain comes along with what it hangs from, with its shape and its swing, wherever that is then.
        public void BringChain(int chain)
        {
            Complete();
            ChainClock clock = _data.Clocks[chain];
            clock.ComeAlong();
            _data.Clocks[chain] = clock;
        }

        // In the next frame, before its own steps, the chain runs this long where it is then, with the input of that frame. Its swing
        // and its shape go on from where that leaves them. After RestartChain, it runs from the input pose. Until that frame, more calls
        // don't add up: the longest counts. Throws ArgumentOutOfRangeException for negative numbers, NaN and infinity.
        public void Settle(int chain, float seconds)
        {
            if (!(seconds >= 0f && seconds < float.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(seconds));
            Complete();
            ChainClock clock = _data.Clocks[chain];
            clock.Settle = math.max(clock.Settle, seconds);
            _data.Clocks[chain] = clock;
        }

        // A paused chain is still switched on, but it doesn't move: from the next frame on its joints keep the local pose that they were
        // shown in last, and nothing is worked out for it. When it goes on, it keeps its shape and starts without any speed, wherever it is
        // then. Constraints, colliders and the other chains go on as before. A chain that starts while it is paused shows the pose that it starts
        // from.
        public void SetChainPaused(int chain, bool paused)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            record.Paused = paused;
            _data.Chains[chain] = record;
        }

        // Whether another frame would only show the chain as it is now: it is paused, and stopped in a frame before this. For a chain that is
        // switched on.
        public bool StandsStill(int chain)
        {
            Complete();
            return _data.Chains[chain].Paused && _data.Clocks[chain].State == ClockState.Paused;
        }

        // Right after SetMovementBase, for a chain that got off another base in the last frame and moved in the world then: where the new base was
        // in that frame, in world space. So the chain already rides on it in the next frame, and not only in the one after that. WithoutSpeed: it
        // started in the last frame or came along, so it doesn't bring any speed from the world. Jumps are found without it.
        public void RideFrom(int chain, in WorldPose last, bool withoutSpeed)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            bool jumped = record.IgnoresJumps && _data.Jumped[_data.Joints[record.FirstJoint].Node];
            ChainClock clock = _data.Clocks[chain];
            clock.BaseState = withoutSpeed || jumped ? BaseState.Riding : BaseState.Known;
            clock.BasePosition = last.Position - _data.Origin;
            clock.BaseRotation = last.Rotation;
            _data.Clocks[chain] = clock;
        }

        // Whether the first joint of the chain goes from place to place by itself, like a prop that has nothing above it. Then it goes there
        // from one step to the next like the parent of any other root, also without ChainMotion.BonesAreAnimated, and it goes on doing so
        // while the chain is paused. Otherwise it is in its new place in all steps of the frame, and stays where it is while it is paused.
        public void SetRootMoves(int chain, bool moves)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            record.RootMoves = moves;
            _data.Chains[chain] = record;
        }

        // Whether the chain does that by itself when something above it jumps.
        public void SetChainIgnoresJumps(int chain, bool ignoresJumps)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            record.IgnoresJumps = ignoresJumps;
            _data.Chains[chain] = record;
        }

        // In ContinueFrom: the node goes on from another block.
        public const int kElsewhere = -2;

        // For a block that replaces another one, before its first frame. SameNode: for each node the number it had there, or -1.
        // New nodes act as if they had been in their rest pose in the last frame. One that replaces several calls this for each of them, in any
        // order, with every node that was in one of them there and as kElsewhere in all other calls.
        public void ContinueFrom(SimBlock other, int[] sameNode)
        {
            Complete();
            other.Complete();
            float3 shift = other._data.Origin - _data.Origin;
            for (int i = 0; i < NodeCount; i++)
            {
                int same = sameNode[i];
                int parent = _data.Nodes[i].Parent;
                if (same == kElsewhere) continue;
                if (same < 0)
                {
                    if (parent >= 0) _data.PreviousWorld[i] = _data.PreviousWorld[parent].Child(_data.RestLocal[i]);
                    continue;
                }

                WorldPose world = other._data.PreviousWorld[same];
                world.Position += shift;
                _data.PreviousWorld[i] = world;
                _data.World[i] = world;
                if (_data.Nodes[i].Has(NodeFlags.WorldInput) || other._data.Nodes[same].Has(NodeFlags.WorldInput)) continue;
                _data.InputLocal[i] = other._data.InputLocal[same];
                _data.PreviousInputLocal[i] = other._data.PreviousInputLocal[same];
                _data.OutputLocal[i] = other._data.OutputLocal[same];
            }
            _firstFrame &= other._firstFrame;
        }

        // The same for one chain. Its time and all bones that both blocks have go on (events.md, E6). A bone that is new here, or goes
        // somewhere else, starts without any motion from what was shown last. If its joint is new too, that is the pose in InputLocal.
        // Everything that a chain remembers between frames has to be copied here.
        public void ContinueChain(int chain, SimBlock other, int otherChain, int[] sameNode)
        {
            Complete();
            other.Complete();
            ChainRecord record = _data.Chains[chain];
            ChainRecord otherRecord = other._data.Chains[otherChain];
            ChainClock clock = other._data.Clocks[otherChain];
            clock.Shift(other._data.Origin - _data.Origin);
            int root = _data.Joints[record.FirstJoint].Node;
            bool newRoot = sameNode[root] != other._data.Joints[otherRecord.FirstJoint].Node;
            if (newRoot) clock.ChangeRoot();
            // So that it can come along from there if it jumps in the same frame. Without a jump, the chain starts from where it is.
            int parent = _data.Nodes[root].Parent;
            if (newRoot && (parent < 0 || sameNode[parent] < 0)) clock.RootParent = _data.ParentWorld(root);
            else if (newRoot)
            {
                clock.RootParent = other.UnmovedLastFrame(sameNode[parent], otherRecord);
                clock.RootParent.Position += other._data.Origin - _data.Origin;
            }
            _data.Clocks[chain] = clock;
            for (int i = 0; i < record.JointCount; i++)
            {
                int index = record.FirstJoint + i;
                int same = FindSameJoint(index, i, other, otherRecord, sameNode);
                if (same < 0)
                {
                    LocalPose pose = _data.InputLocal[_data.Joints[index].Node];
                    _data.History[index] = new JointHistory { Input = pose, StepInput = pose, Own = pose, Output = pose, StepRotation = pose.Rotation };
                    _data.States[index] = new JointState { Stretch = 1f, IsNew = true };
                    continue;
                }
                _data.History[index] = other._data.History[same];
                ContinuePose(index, other, same);
                ContinuePin(index, other, same);
                JointState state = other._data.States[same];
                state.End += other._data.Origin - _data.Origin;
                if (!HasSameEnd(index, other, same, sameNode)) state.IsNew = true;
                _data.States[index] = state;
            }
            ContinueGrabs(chain, other, otherChain, sameNode);
        }

        // The same for one that is switched off in at least one of the blocks. It starts again anyway, but ResumeChain needs to know where down was,
        // and pins stay.
        public void ContinueStoppedChain(int chain, SimBlock other, int otherChain, int[] sameNode)
        {
            Complete();
            other.Complete();
            ChainRecord record = _data.Chains[chain];
            ChainRecord otherRecord = other._data.Chains[otherChain];
            for (int i = 0; i < record.JointCount; i++)
            {
                int index = record.FirstJoint + i;
                int same = FindSameJoint(index, i, other, otherRecord, sameNode);
                if (same < 0) continue;
                ContinuePin(index, other, same);
                JointState state = _data.States[index];
                state.StartDown = other._data.States[same].StartDown;
                _data.States[index] = state;
            }
        }

        // Where a node was in the last frame, but with the input poses of the bones that a chain moved: below the first object above that
        // the chain didn't move. So a jump of the character doesn't count the swing of bones that are no longer in the chain.
        private WorldPose UnmovedLastFrame(int node, in ChainRecord chain)
        {
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                if (_data.Joints[i].Node != node) continue;
                int parent = _data.Nodes[node].Parent;
                WorldPose above = parent < 0 ? _data.ParentWorld(node) : UnmovedLastFrame(parent, chain);
                return above.Child(_data.InputLocal[node]);
            }
            return _data.PreviousWorld[node];
        }

        // Index of the joint in the other block, or -1. What a joint remembers is relative to its parent, so it needs the same one. The
        // caller decides about the parent of the root.
        private int FindSameJoint(int joint, int place, SimBlock other, in ChainRecord otherChain, int[] sameNode)
        {
            int node = _data.Joints[joint].Node;
            int otherNode = sameNode[node];
            if (otherNode < 0) return -1;
            if (_data.Joints[joint].Parent >= 0 && sameNode[_data.Nodes[node].Parent] != other._data.Nodes[otherNode].Parent) return -1;

            // Nearly always in the same order, so the first one that is looked at is the right one.
            for (int k = 0; k < otherChain.JointCount; k++)
            {
                int index = otherChain.FirstJoint + (place + k) % otherChain.JointCount;
                if (other._data.Joints[index].Node == otherNode) return index;
            }
            return -1;
        }

        private bool HasSameEnd(int joint, SimBlock other, int otherJoint, int[] sameNode)
        {
            int end = _data.Joints[joint].End;
            int otherEnd = other._data.Joints[otherJoint].End;
            while (end >= 0 && otherEnd >= 0)
            {
                int node = _data.Joints[end].Node;
                int otherNode = other._data.Joints[otherEnd].Node;
                if (sameNode[node] != otherNode) return false;
                // Nothing else moves a tip, so it's another one if it's in another place.
                bool isInPlace = math.all(_data.RestLocal[node].Position == other._data.RestLocal[otherNode].Position);
                if (_data.Nodes[node].Has(NodeFlags.Virtual) && !isInPlace) return false;
                end = _data.Joints[end].NextEnd;
                otherEnd = other._data.Joints[otherEnd].NextEnd;
            }
            return end == otherEnd;
        }

        public void SetColliderSettings(int collider, in ColliderSettings settings)
        {
            Complete();
            ColliderRecord record = _data.Colliders[collider];
            record.Settings = settings;
            _data.Colliders[collider] = record;
        }

        public void SetColliderActive(int collider, bool active)
        {
            Complete();
            ColliderRecord record = _data.Colliders[collider];
            _orderChanged |= active != record.Active;
            record.Active = active;
            _data.Colliders[collider] = record;
        }

        public void SetConstraintActive(int constraint, bool active)
        {
            Complete();
            ConstraintRecord record = _data.Constraints[constraint];
            record.Active = active;
            SetConstraint(constraint, record);
            FindConstrainedParts(record.Target);
            if (active) return;

            // What the target looked at before doesn't count any more.
            ConstraintState state = _data.ConstraintStates[constraint];
            state.Direction = float3.zero;
            state.HasFollowed = false;
            _data.ConstraintStates[constraint] = state;
        }

        // For everything in it that can decide the order in a loop.
        private void SetConstraint(int constraint, in ConstraintRecord record)
        {
            _orderChanged |= !record.IsOrderedLike(_data.Constraints[constraint]);
            _data.Constraints[constraint] = record;
        }

        private void FindConstrainedParts(int node)
        {
            NodeRecord target = _data.Nodes[node];
            target.Constrained = target.Blended = PoseParts.None;
            for (int i = 0; i < _data.Constraints.Length; i++)
            {
                ConstraintRecord constraint = _data.Constraints[i];
                if (!constraint.Active || constraint.Target != node) continue;
                target.Constrained |= constraint.Parts;
                if (constraint.TargetIsAnimated) target.Blended |= constraint.Parts;
            }
            _data.Nodes[node] = target;
        }

        // The same as SetConstraintActive(constraint, true) with the local pose that the target has in the scene now, as something else may
        // have moved it meanwhile. Smoothing goes on from there (constraints.md, C19).
        public void StartConstraint(int constraint, in LocalPose pose)
        {
            Complete();
            int target = _data.Constraints[constraint].Target;
            PoseParts others = _data.Nodes[target].Constrained;
            SetConstraintActive(constraint, true);
            if (pose.IsFinite) _data.ShownLocal[target] = pose.Normalized.With(_data.ShownLocal[target], others);
        }

        // The local pose that the target has in the scene now, when it has got another parent (C15).
        public void SetConstraintPose(int constraint, in LocalPose pose)
        {
            Complete();
            if (pose.IsFinite) _data.ShownLocal[_data.Constraints[constraint].Target] = pose.Normalized;
            ConstraintState state = _data.ConstraintStates[constraint];
            state.HasFollowed = false;
            _data.ConstraintStates[constraint] = state;
        }

        public void SetConstraintWeight(int constraint, float weight)
        {
            Complete();
            ConstraintRecord record = _data.Constraints[constraint];
            record.Weight = weight;
            SetConstraint(constraint, record);
        }

        // Can be called before every frame. Offsets that RebakeOnRelease has changed stay until these are set to something else.
        public void SetConstraintSettings(int constraint, in ConstraintSettings settings)
        {
            Complete();
            ConstraintRecord record = _data.Constraints[constraint];
            LocalPose offset = record.Settings.Offset;
            bool wasAnimated = record.TargetIsAnimated;
            record.Settings = settings.Normalized;
            SetConstraint(constraint, record);
            if (record.TargetIsAnimated != wasAnimated) FindConstrainedParts(record.Target);
            if (offset.Equals(record.Settings.Offset)) return;
            ConstraintState state = _data.ConstraintStates[constraint];
            state.Offset = record.Settings.Offset;
            _data.ConstraintStates[constraint] = state;
        }

        public void SetSourceWeight(int constraint, int source, float weight)
        {
            int index = SourceIndex(constraint, source);
            SourceRecord record = _data.Sources[index];
            _orderChanged |= (weight == 0f) != (record.Weight == 0f);
            record.Weight = weight;
            _data.Sources[index] = record;
        }

        // Only for parent constraints. The same as with SetConstraintSettings goes for this offset.
        public void SetSourceOffset(int constraint, int source, RigidTransform offset)
        {
            int index = SourceIndex(constraint, source);
            offset.rot = math.normalizesafe(offset.rot, quaternion.identity);
            SourceRecord record = _data.Sources[index];
            if (record.Offset.Equals(offset)) return;
            record.Offset = offset;
            _data.Sources[index] = record;
            _data.SourceOffsets[index] = offset;
        }

        // Changes the rest pose and the offsets so that the constraint leaves its target where the input poses put it. False if the
        // sources don't lead it anywhere. Then only the rest pose changes.
        // GetConstraintRest, GetConstraintOffset and GetSourceOffset have the result.
        public bool BakeConstraint(int constraint)
        {
            Complete();
            for (int i = 0; i < NodeCount; i++)
            {
                _data.OutputLocal[i] = _data.InputLocal[i];
                Hierarchy.UpdateNode(ref _data, i);
            }

            ConstraintRecord record = _data.Constraints[constraint];
            ConstraintState state = _data.ConstraintStates[constraint];
            LocalPose pose = _data.OutputLocal[record.Target];
            SimErrors errors = SimErrors.None;
            bool follows = ConstraintSolver.SetOffsets(ref _data, record, _data.ParentWorld(record.Target), pose, ref state, ref errors);

            record.Settings.Rest = pose;
            record.Settings.Offset = state.Offset;
            _data.Constraints[constraint] = record;
            _data.ConstraintStates[constraint] = state;
            for (int i = record.FirstSource; i < record.FirstSource + record.SourceCount; i++)
            {
                SourceRecord source = _data.Sources[i];
                source.Offset = _data.SourceOffsets[i];
                _data.Sources[i] = source;
            }
            return follows;
        }

        public LocalPose GetConstraintRest(int constraint) => _data.Constraints[constraint].Settings.Rest;

        public LocalPose GetConstraintOffset(int constraint)
        {
            Complete();
            return _data.ConstraintStates[constraint].Offset;
        }

        public RigidTransform GetSourceOffset(int constraint, int source) => _data.SourceOffsets[SourceIndex(constraint, source)];

        // For a block that replaces another one, before its first frame: the constraint carries on from what it remembers there. Both have
        // to have the same target. SameNode: for each node in here the one in the other block, or -1. Without it, the sources have to be the
        // same ones in the same order. Everything that a constraint remembers between frames has to be copied here.
        public void ContinueConstraint(int constraint, SimBlock other, int otherConstraint, int[] sameNode = null)
        {
            Complete();
            other.Complete();
            ConstraintRecord record = _data.Constraints[constraint];
            ConstraintRecord otherRecord = other._data.Constraints[otherConstraint];
            ConstraintState state = other._data.ConstraintStates[otherConstraint];
            state.Held.Position += other._data.Origin - _data.Origin;
            if (!record.Settings.Offset.Equals(otherRecord.Settings.Offset)) state.Offset = record.Settings.Offset;
            _data.ConstraintStates[constraint] = state;
            _data.ShownLocal[record.Target] = other._data.ShownLocal[otherRecord.Target];

            // If sources were added or removed, it isn't known which is which.
            if (sameNode == null && record.SourceCount != otherRecord.SourceCount) return;

            // The same object can be in the list more than once.
            var taken = new bool[otherRecord.SourceCount];
            for (int i = 0; i < record.SourceCount; i++)
            {
                SourceRecord source = _data.Sources[record.FirstSource + i];
                for (int k = 0; k < taken.Length; k++)
                {
                    SourceRecord same = other._data.Sources[otherRecord.FirstSource + k];
                    if (taken[k] || (sameNode == null ? k != i : same.Node != sameNode[source.Node]) || !same.Offset.Equals(source.Offset)) continue;
                    taken[k] = true;
                    _data.SourceOffsets[record.FirstSource + i] = other._data.SourceOffsets[otherRecord.FirstSource + k];
                    break;
                }
            }
        }

        // Keeps positions precise for a character that has moved far from the world's zero point. Nothing moves in the world.
        // Every stored position has to be shifted here.
        public void MoveOrigin(float3 origin)
        {
            Complete();
            float3 shift = _data.Origin - origin;
            Shift(_data.World, shift);
            Shift(_data.PreviousWorld, shift);
            for (int i = 0; i < _data.Clocks.Length; i++)
            {
                ChainClock clock = _data.Clocks[i];
                clock.Shift(shift);
                _data.Clocks[i] = clock;
                ChainRecord record = _data.Chains[i];
                record.Base.Position += shift;
                _data.Chains[i] = record;
            }
            for (int i = 0; i < _data.States.Length; i++)
            {
                JointState state = _data.States[i];
                state.End += shift;
                _data.States[i] = state;
            }
            for (int i = 0; i < _data.Grabs.Length; i++)
            {
                JointGrab grab = _data.Grabs[i];
                grab.Shift(shift);
                _data.Grabs[i] = grab;
            }
            for (int i = 0; i < _data.ConstraintStates.Length; i++)
            {
                ConstraintState state = _data.ConstraintStates[i];
                state.Held.Position += shift;
                _data.ConstraintStates[i] = state;
            }
            _data.Origin = origin;
        }

        public JobHandle Schedule(float deltaTime, JobHandle dependsOn = default)
        {
            Complete();
            JobHandle handle = BeginFrame(deltaTime).Schedule(dependsOn);
            handle = new IslandJob { Data = _data, DeltaTime = deltaTime }.Schedule(_data.Islands.Length, 1, handle);
            _running = new EndFrameJob { Data = _data }.Schedule(handle);
            return _running;
        }

        // The same frame on the calling thread, without the job system. Easier to debug.
        public void Run(float deltaTime)
        {
            Complete();
            BeginFrame(deltaTime).Execute();
            var islands = new IslandJob { Data = _data, DeltaTime = deltaTime };
            for (int i = 0; i < _data.Islands.Length; i++) islands.Execute(i);
            new EndFrameJob { Data = _data }.Execute();
        }

        // Without jobs that are running, this doesn't have to ask Unity.
        public void Complete()
        {
            _running.Complete();
            _running = default;
        }

        public void Dispose()
        {
            if (!_data.Nodes.IsCreated) return;
            Complete();
            _data.Nodes.Dispose();
            _data.RestLocal.Dispose();
            _data.Chains.Dispose();
            _data.Joints.Dispose();
            _data.JointSettings.Dispose();
            _data.ChainColliders.Dispose();
            _data.Constraints.Dispose();
            _data.Sources.Dispose();
            _data.Colliders.Dispose();
            _data.Tasks.Dispose();
            _data.Islands.Dispose();
            _data.InputLocal.Dispose();
            _data.AnimatedParts.Dispose();
            _data.OutputLocal.Dispose();
            _data.ShownLocal.Dispose();
            _data.World.Dispose();
            _data.PreviousInputLocal.Dispose();
            _data.PreviousWorld.Dispose();
            _data.Clocks.Dispose();
            _data.History.Dispose();
            _data.States.Dispose();
            _data.Grabs.Dispose();
            _data.GrabbedJoints.Dispose();
            _data.Poses.Dispose();
            _data.Pins.Dispose();
            _data.PlacedColliders.Dispose();
            _data.ConstraintStates.Dispose();
            _data.SourceOffsets.Dispose();
            _data.Errors.Dispose();
            _data.Jumped.Dispose();
            _data.CarriedBy.Dispose();
            _globals.Dispose();
            _data = default;
        }

        // Every task of a loop after those that it needs now, so that nothing is late while only a part of the loop is on.
        private void SortLoops()
        {
            _orderChanged = false;
            _data.Chains.CopyTo(_layout.Chains);
            _data.ChainColliders.CopyTo(_layout.ChainColliders);
            _data.Constraints.CopyTo(_layout.Constraints);
            _data.Sources.CopyTo(_layout.Sources);
            _data.Colliders.CopyTo(_layout.Colliders);
            _layout.Sort();
            _data.Tasks.CopyFrom(_layout.Tasks);
            _data.ChainColliders.CopyFrom(_layout.ChainColliders);
            _data.Constraints.CopyFrom(_layout.Constraints);
            _data.Sources.CopyFrom(_layout.Sources);
        }

        internal BeginFrameJob BeginFrame(float deltaTime = 0f)
        {
            if (_orderChanged && _layout != null) SortLoops();
            _data.Globals = _globals.Prepare();
            var job = new BeginFrameJob { Data = _data, FirstFrame = _firstFrame, IgnoreMovement = _ignoreMovement, DeltaTime = deltaTime };
            _firstFrame = false;
            _ignoreMovement = false;
            return job;
        }

        private int SourceIndex(int constraint, int source)
        {
            Complete();
            ConstraintRecord record = _data.Constraints[constraint];
            if (source < 0 || source >= record.SourceCount) throw new ArgumentOutOfRangeException(nameof(source));
            return record.FirstSource + source;
        }

        private static void Shift(NativeArray<WorldPose> poses, float3 shift)
        {
            for (int i = 0; i < poses.Length; i++)
            {
                WorldPose pose = poses[i];
                pose.Position += shift;
                poses[i] = pose;
            }
        }
    }
}
