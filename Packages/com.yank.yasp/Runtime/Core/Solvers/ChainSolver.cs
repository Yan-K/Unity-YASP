using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Goes from the root to the ends, as every joint hangs from one that has just moved. The order of everything is forces.md, F1.
    //
    // By itself, Burst leaves the large methods that run for each bone on their own, and copies their structs from one to the next. Together they
    // take about a tenth less time, so they are marked, here and in what they call.
    internal struct ChainSolver : IChainSolver
    {
        // In meters. Anything shorter has no direction.
        private const float kShortest = 1e-8f;

        // As a part of the length. Less than this is only rounding, or a scale that is meant to be even.
        private const float kSameLength = 1e-4f;

        // A joint where it hangs now, before anything turns it.
        internal struct HangingJoint
        {
            public WorldPose Parent;

            // The input, and what the bone above has moved it by. The limit is around this rotation.
            public LocalPose Pose;
            public WorldPose World;

            // The local rotation that the bone goes back to, and snaps to. The one of Pose, unless the joint has been posed: see SimData.Poses.
            public quaternion Rest;
            public bool IsPosed;

            // Where its bone goes, in the space of the joint and in the world. The length is the one in the world.
            public float3 End;
            public float3 Bone;
            public float Length;

            public readonly bool HasBone => Length > kShortest && Length < float.PositiveInfinity;
        }

        // A bone in its rest pose, below its parent as it is now.
        internal struct RestBone
        {
            public float3 Start;
            public float3 Direction;
            public float Length;

            // How much larger the joint is in the world than in its own space.
            public float Scale;

            // JointState.StartDown as it is now in the world, with the last rotation that the joint was given. Of any length.
            public float3 StartDown;

            // Where the bone is pulled to when nothing holds it: Direction turned by gravity and wind. A posed bone has no gravity.
            public float3 Aim;
        }

        public void Step(ref SimData data, int chain, in ChainStep step)
        {
            ChainRecord record = data.Chains[chain];
            for (int i = record.FirstCollider; i < record.FirstCollider + record.ColliderCount; i++)
            {
                ColliderRecord collider = data.Colliders[data.ChainColliders[i].Index];
                data.PlacedColliders[i] = collider.Active ? ChainCollision.Place(collider.Settings, step.ColliderWorld(data, data.ChainColliders[i])) : default;
            }
            GlobalCollision.StartStep(ref data, record, step.Moment);

            if (record.IsGrabbed) ChainGrab.FindGoals(ref data, record, step);

            int joint = record.FirstJoint;
            for (int node = data.Joints[joint].Node; joint < record.FirstJoint + record.JointCount; node++)
            {
                if (node == data.Joints[joint].Node) MoveJoint(ref data, record, joint++, step);
                else Hierarchy.UpdateNode(ref data, node);
            }
        }

        // Step gives every joint its place before it looks at what hangs from it. Only ChainGrab goes through the bones ahead of that. It also works out
        // what it needs, but nothing relies on that, as few chains are grabbed.
        public readonly bool ReadsInputWorld(in ChainRecord chain) => chain.IsGrabbed;

        public readonly bool KeepsWorld => true;

        public void Restart(ref SimData data, int chain)
        {
            ChainRecord record = data.Chains[chain];

            // Not from the pose that it goes on from: that would count as upright from now on, and gravity would pull the bones further.
            bool keepsDown = data.Clocks[chain].State == ClockState.Resume;
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                int node = data.Joints[i].Node;
                WorldPose world = data.World[node];
                float3 bone = math.mul(world.Linear, FindEnd(data, data.Joints[i]));
                var state = new JointState { StartDown = keepsDown ? data.States[i].StartDown : FindDown(world) };
                PutBack(ref state, world.Position, bone, math.length(bone));
                data.States[i] = state;
            }
        }

        // StartDown stays, as gravity is still where it was.
        public void Relocate(ref SimData data, int chain, in Relocation relocation)
        {
            ChainRecord record = data.Chains[chain];
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
            {
                JointState state = data.States[i];
                state.End = relocation.Point(state.End);
                state.Bone = relocation.Direction(state.Bone);
                state.Velocity = relocation.Direction(state.Velocity);
                data.States[i] = state;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void MoveJoint(ref SimData data, in ChainRecord chain, int index, in ChainStep step)
        {
            JointRecord joint = data.Joints[index];
            SimErrors errors = SimErrors.None;
            HangingJoint hanging = Hang(data, index, step, joint.Parent >= 0 ? data.States[joint.Parent].EndMove : float3.zero, ref errors);
            JointState state = StartState(data, index, hanging, out bool isNew);
            state.Stretch = 1f;
            state.EndMove = float3.zero;
            quaternion rotation = hanging.Pose.Rotation;
            WorldPose world = hanging.World;
            float pin = data.Pins.Length > 0 ? data.Pins[index] : 0f;
            if (hanging.HasBone && pin >= 1f)
            {
                // See JointPin. When it is let go, the bone goes on with the speed that it has now.
                float3 from = Carry(state, isNew, data.JointSettings[index], step);
                PutBack(ref state, world.Position, hanging.Bone, hanging.Length);
                state.Velocity = state.End - from;
            }
            else if (hanging.HasBone)
            {
                RestBone rest = FindRest(data, index, hanging, state, step);
                JointSettings settings = data.JointSettings[index];
                float3 from = Carry(state, isNew, settings, step);
                GrabbedJoint grab = chain.IsGrabbed ? data.GrabbedJoints[index] : default;
                float pinned = pin > 0f ? JointPin.PerStep(pin, settings, chain.Advanced) : 0f;

                // At the end of a step there is nothing to preview (time.md, T5).
                float part = 1f;
                if (step.IsPreview)
                {
                    part = grab.Leads ? ChainGrab.ShownPart(chain, settings, step, pinned) : step.ShownPart(math.lerp(settings.ReturnStrength, 1f, pinned));
                    if (pinned > 0f) pinned = JointPin.InPreview(pinned, ref part);
                }
                if (TryMoveBone(data, chain, settings, rest, from, step, grab, part, ref state, out float3 direction))
                {
                    bool snaps = !grab.Leads && (chain.Advanced || !IsPulledFromRest(hanging, rest, settings));
                    rotation = Turn(hanging, direction, settings.Limit, snaps);
                    if (pinned > 0f)
                    {
                        // After the limit, as the input pose can be outside of it.
                        rotation = math.normalize(math.slerp(rotation, hanging.Pose.Rotation, pinned));
                        state.Stretch = math.lerp(state.Stretch, 1f, pinned);
                    }
                    if (math.any(rotation.value != hanging.Pose.Rotation.value)) world = hanging.Parent.Child(new LocalPose(hanging.Pose.Position, rotation, hanging.Pose.Scale));
                    state.EndMove = (state.Stretch - 1f) * hanging.End;
                    state.Length = state.Stretch * hanging.Length;
                    state.Bone = state.Stretch * math.mul(world.Linear, hanging.End);
                    state.End = rest.Start + state.Bone;
                    if (chain.Advanced) state.Velocity = state.End - from;
                    else if (!grab.Leads && !step.IsPreview) state.Velocity = Settle(hanging, rest, direction, state, settings);
                    if (pinned > 0f && !chain.Advanced) state.Velocity = math.lerp(state.Velocity, state.End - from, pinned);
                }
                else
                {
                    errors |= SimErrors.InvalidResult;
                    PutBack(ref state, rest.Start, hanging.Bone, hanging.Length);
                }
            }
            else PutBack(ref state, world.Position, hanging.Bone, hanging.Length);

            data.Errors[joint.Node] |= errors;
            data.OutputLocal[joint.Node] = new LocalPose(hanging.Pose.Position, rotation, hanging.Pose.Scale);
            data.World[joint.Node] = world;
            if (step.IsPreview)
            {
                // Only for the joints below, and for what is shown.
                JointState kept = data.States[index];
                kept.Stretch = state.Stretch;
                kept.EndMove = state.EndMove;
                state = kept;
            }
            data.States[index] = state;
        }

        // EndMove is the one of the joint above.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static HangingJoint Hang(in SimData data, int index, in ChainStep step, float3 endMove, ref SimErrors errors)
        {
            JointRecord joint = data.Joints[index];
            var hanging = new HangingJoint { Parent = step.ParentWorld(data, joint.Node), Pose = data.OutputLocal[joint.Node], End = FindEnd(data, joint) };

            // length.md, L5: everything that hangs from a bone moves by as much as the bone got longer, whether it ends there or not.
            // OutputLocal has the input again in every step, so this doesn't add up.
            if (joint.Parent >= 0)
            {
                int above = data.Joints[joint.Parent].Node;
                if (data.Nodes[joint.Node].Parent == above) hanging.Pose.Position += endMove;
                else
                {
                    float3 place = hanging.Parent.Child(hanging.Pose).Position + math.mul(data.World[above].Linear, endMove);
                    hanging.Pose.Position = WorldToLocal.Position(hanging.Parent, place, hanging.Pose.Position, ref errors);
                }
            }
            hanging.World = hanging.Parent.Child(hanging.Pose);
            hanging.Rest = hanging.Pose.Rotation;
            if (data.Poses.Length > 0 && JointPose.IsPosed(data.Poses[index]))
            {
                hanging.Rest = JointPose.Apply(hanging.Pose.Rotation, data.Poses[index]);
                hanging.IsPosed = true;
            }
            hanging.Bone = math.mul(hanging.World.Linear, hanging.End);
            hanging.Length = math.length(hanging.Bone);
            return hanging;
        }

        // What the last step has left, or what a new bone starts with.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static JointState StartState(in SimData data, int index, in HangingJoint hanging, out bool isNew)
        {
            JointState state = data.States[index];
            isNew = state.IsNew;
            if (!isNew) return state;

            // events.md, E6: where the bone is now. Output is still what was shown last. A preview does the same, but only a step keeps it.
            quaternion last = data.History[index].Output.Rotation;
            if (math.all(state.StartDown == 0f)) state.StartDown = FindDown(hanging.World);
            float3 bone = math.mul(hanging.Parent.Child(new LocalPose(hanging.Pose.Position, last, hanging.Pose.Scale)).Linear, hanging.End);
            PutBack(ref state, hanging.World.Position, bone, hanging.Length);
            state.IsNew = false;
            return state;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static RestBone FindRest(in SimData data, int index, in HangingJoint hanging, in JointState state, in ChainStep step)
        {
            var rest = new RestBone
            {
                Start = hanging.World.Position,
                Direction = math.all(hanging.Rest.value == hanging.Pose.Rotation.value) ? hanging.Bone / hanging.Length : FindRestDirection(hanging),
                Length = hanging.Length,
                Scale = math.cmax(math.abs(hanging.World.LossyScale)),

                // Not with the rotation that was shown last, or it would depend on the frame rate (forces.md, F4).
                StartDown = math.mul(hanging.Parent.Linear, math.rotate(data.History[index].StepRotation, hanging.Pose.Scale * state.StartDown))
            };
            JointSettings settings = data.JointSettings[index];
            rest.Aim = hanging.IsPosed ? rest.Direction : BoneRules.Aim(rest.Direction, rest.StartDown, settings);
            if (step.Wind.Blows) rest.Aim = step.Wind.Blow(rest.Aim, rest.Start, settings.Wind);
            return rest;
        }

        private static float3 FindRestDirection(in HangingJoint hanging)
        {
            float3 bone = math.mul(hanging.Parent.Child(new LocalPose(hanging.Pose.Position, hanging.Rest, hanging.Pose.Scale)).Linear, hanging.End);
            return math.normalizesafe(bone, hanging.Bone / hanging.Length);
        }

        // Where the end of the bone was in the last step, carried along, forces.md F5. This isn't part of the velocity. A new bone is already
        // where its parent is now.
        internal static float3 Carry(in JointState state, bool isNew, in JointSettings settings, in ChainStep step) =>
            isNew ? state.End : math.lerp(state.End, step.Carried(state.End), settings.Steadiness);

        // The local rotation that points the bone in this direction in the world, or as close as its limit allows.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static quaternion Turn(in HangingJoint joint, float3 direction, in LimitSettings limit, bool snaps)
        {
            // In the space of the parent from here on, as the joint turns there: with uneven scale, angles aren't the same in the world
            // (chain.md, N9).
            direction = WorldToLocal.Direction(joint.Parent, direction);
            float3 axis = math.normalizesafe(joint.Pose.Scale * joint.End);

            // limits.md, A1. After everything else that moves the bone, and for a preview that includes the blend with the last step:
            // between two directions that are allowed there can be one that isn't, and the limit has turned along with the parent
            // since then.
            if (limit.Kind != LimitKind.None) direction = ChainLimits.Apply(direction, joint.Pose.Rotation, axis, limit);
            float3 restDirection = math.rotate(joint.Pose.Rotation, axis);
            if (snaps)
            {
                float3 snapped = math.rotate(joint.Rest, axis);
                direction = BoneRules.Snap(direction, snapped);
                if (math.all(direction == snapped)) return joint.Rest;
            }
            if (math.all(direction == restDirection)) return joint.Pose.Rotation;
            return math.normalize(math.mul(BoneRules.Turn(restDirection, direction), joint.Pose.Rotation));
        }

        // Not measured. By F7, a bone that is pulled only a little away from its rest direction also snaps, and stays there until it is fast
        // enough. With a high Sway it then swings back to it and stays again, for ever, and the bones below it make that larger.
        private static bool IsPulledFromRest(in HangingJoint hanging, in RestBone rest, in JointSettings settings)
        {
            if (!BoneRules.SwaysForLong(settings) || math.all(rest.Aim == rest.Direction)) return false;
            float3 direction = math.rotate(hanging.Rest, math.normalizesafe(hanging.Pose.Scale * hanging.End));
            return math.any(BoneRules.Snap(WorldToLocal.Direction(hanging.Parent, rest.Aim), direction) != direction);
        }

        // What the simple rules keep of the velocity of a bone that something holds back. wanted: where it would point without its limit.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float3 Settle(in HangingJoint hanging, in RestBone rest, float3 wanted, in JointState state, in JointSettings settings)
        {
            if (!BoneRules.CanSwingOn(settings)) return state.Velocity;
            float length = math.length(state.Bone);
            bool isLimited = settings.Limit.Kind != LimitKind.None;
            if (!isLimited && !(length - state.Length > kSameLength * state.Length)) return state.Velocity;

            // As a multiple of the length that the bone has when it points there. With uneven scale that isn't the one of the rest pose.
            float3 target = WorldToLocal.Direction(hanging.Parent, rest.Aim);
            float3 end = hanging.Pose.Scale * hanging.End;
            target *= rest.Length / (state.Stretch * math.length(end) * math.length(math.mul(hanging.Parent.Linear, target)));
            float left = ChainLimits.Left(target, settings.ReturnStrength, hanging.Pose.Rotation, math.normalizesafe(end), settings.Limit);
            return BoneRules.Settle(state.Velocity, state.Bone, isLimited ? state.Bone / length - wanted : float3.zero, left, settings);
        }

        // Finds the new direction in the world, before its limit, Stretch, and for the simple rules Velocity. From is the last end of the
        // bone, carried along. Part: how much of the step is shown, or 1 at its end.
        // False when it came to NaN, or to something too far away to calculate with. The state is of no use then.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryMoveBone(in SimData data, in ChainRecord chain, in JointSettings settings, in RestBone rest, float3 from, in ChainStep step,
            in GrabbedJoint grab, float part, ref JointState state, out float3 direction)
        {
            float previous = settings.CanStretch ? state.Length / rest.Length : 1f;
            if (part == 0f)
            {
                state.Stretch = previous;
                return TryDirection(from - rest.Start, rest.Direction, out direction, out _) && math.isfinite(previous);
            }

            float3 target = grab.Leads ? ChainGrab.FindTarget(grab, rest.Start, from) : rest.Start + rest.Length * rest.Aim;
            float3 move = FreeMove(chain, settings, rest, from, target, state);
            if (grab.Leads) move = math.lerp(move, grab.Goal - from, chain.GrabFollow);

            bool valid = TryDirection(from + move - rest.Start, rest.Direction, out direction, out float length);
            length = grab.Leads
                ? rest.Length * BoneRules.Stretch(length / ChainGrab.OwnLength(grab, rest), previous, grab.GoalStretch, settings)
                : rest.Length * BoneRules.Stretch(length / rest.Length, previous, settings);

            if (CanCollide(data, chain) && Collide(data, chain, settings, rest, ref direction, ref length))
            {
                move *= ChainCollision.KeptVelocity;

                // A hand can go on pulling it into the collider for as long as it likes.
                if (grab.Leads) ChainGrab.PushOut(data, chain, Thicken(settings, rest), length, ref direction);
            }

            state.Stretch = length / rest.Length;
            state.Velocity = move;
            if (step.IsPreview)
            {
                float3 shown = math.lerp(from, rest.Start + length * direction, part);
                valid &= TryDirection(shown - rest.Start, rest.Direction, out direction, out _);
            }
            return valid && math.all(math.isfinite(direction)) && math.isfinite(state.Stretch);
        }

        // What a step would do to the end of the bone if it was free to go anywhere.
        internal static float3 FreeMove(in ChainRecord chain, in JointSettings settings, in RestBone rest, float3 from, float3 target, in JointState state) =>
            chain.Advanced
                ? BoneRules.AdvancedMove(state.Velocity, target - from, rest.Start + state.Bone - from, settings)
                : BoneRules.SimpleMove(state.Velocity, target - from, settings);

        internal static bool CanCollide(in SimData data, in ChainRecord chain) => chain.ColliderCount > 0 || GlobalCollision.CanTouch(data, chain);

        // One collider after the other, in the order of the list (collision.md, C11). Then those that aren't in it.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool Collide(in SimData data, in ChainRecord chain, in JointSettings settings, in RestBone rest, ref float3 direction, ref float length)
        {
            CollidingBone bone = Thicken(settings, rest);
            bool touched = false;
            for (int i = chain.FirstCollider; i < chain.FirstCollider + chain.ColliderCount; i++)
                touched |= ChainCollision.Push(data.PlacedColliders[i], bone, ref direction, ref length);
            touched |= GlobalCollision.Push(data, chain, bone, ref direction, ref length);
            return touched;
        }

        internal static CollidingBone Thicken(in JointSettings settings, in RestBone rest) => new CollidingBone
        {
            Start = rest.Start,
            StartRadius = settings.StartRadius * rest.Scale,
            EndRadius = settings.EndRadius * rest.Scale,
            Shortest = rest.Length * (1f - settings.SquashLimit),
            Longest = rest.Length * (1f + settings.StretchLimit)
        };

        // Where down is for a joint that is like this in the world, for JointState.StartDown. WorldToLocal.Direction would also take the
        // scale out.
        internal static float3 FindDown(in WorldPose joint) => joint.Mirror * math.rotate(math.conjugate(joint.Rotation), math.down());

        // No movement, and not stretched. Also the rest pose of a bone without a length, which has no direction to follow.
        private static void PutBack(ref JointState state, float3 start, float3 bone, float length)
        {
            state.Stretch = 1f;
            state.Length = length;
            state.Bone = bone;
            state.End = start + bone;
            state.Velocity = float3.zero;
        }

        // Where the bone of a joint goes, in the space of the joint. Zero if it has none.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float3 FindEnd(in SimData data, in JointRecord joint)
        {
            float3 sum = float3.zero;
            int count = 0;
            for (int end = joint.End; end >= 0; end = data.Joints[end].NextEnd)
            {
                int node = data.Joints[end].Node;
                float3 point = data.OutputLocal[node].Position;
                for (node = data.Nodes[node].Parent; node != joint.Node; node = data.Nodes[node].Parent)
                {
                    LocalPose between = data.OutputLocal[node];
                    point = between.Position + math.rotate(between.Rotation, between.Scale * point);
                }
                sum += point;
                count++;
            }
            return count > 1 ? sum / count : sum;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool TryDirection(float3 vector, float3 fallback, out float3 direction, out float length)
        {
            length = math.length(vector);
            direction = length > kShortest ? vector / length : fallback;
            return length < float.PositiveInfinity;
        }
    }
}
