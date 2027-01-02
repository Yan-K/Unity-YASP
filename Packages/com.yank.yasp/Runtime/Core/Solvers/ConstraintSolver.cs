using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Runs constraints, each once a frame. The steps and their order are the ones under "計算順序" in constraints.md, and C is the rules
    // there. ConstraintRules has those that may have to change. TargetIsAnimated isn't in there, as it was designed here.
    internal static class ConstraintSolver
    {
        // What a node has at the start of a frame: what something else has just written to it, and otherwise what the constraints gave it in
        // the last frame. Every constraint goes on from there (C14, C15, C21), and others in a loop see it until this one has run.
        // In a loop where every constraint follows with all of its weight, an offset is added again in every frame.
        // With TargetIsAnimated, a frame without a new animation is the same as one that gets the last animated pose again.
        public static LocalPose StartPose(ref SimData data, int node)
        {
            LocalPose input = data.InputLocal[node];
            LocalPose shown = data.ShownLocal[node];
            PoseParts constrained = data.Nodes[node].Constrained;
            if (constrained == PoseParts.None || !shown.IsFinite)
            {
                // C19: without an active constraint, the target is left alone.
                data.ShownLocal[node] = input;
                return input;
            }

            // Nothing can be seen of what else has been written to the parts that constraints control, so it isn't a pose to go on from.
            PoseParts animated = data.AnimatedParts[node] | data.Nodes[node].Blended;
            data.ShownLocal[node] = shown.With(input, animated & ~constrained);
            return shown.With(input, animated);
        }

        // After StartPose of all nodes.
        public static void BeginFrame(ref SimData data)
        {
            for (int i = 0; i < data.Constraints.Length; i++)
            {
                ConstraintState state = data.ConstraintStates[i];
                state.Last = data.ShownLocal[data.Constraints[i].Target];
                data.ConstraintStates[i] = state;
            }
        }

        // Writes OutputLocal of its target and brings World up to date.
        public static void Solve(ref SimData data, int constraint, float deltaTime)
        {
            // 1. C19: an inactive constraint leaves the target alone. It goes on from wherever the target is when it is active again, but
            // still knows where it held the target.
            ConstraintRecord record = data.Constraints[constraint];
            if (!record.Active) return;

            ConstraintState state = data.ConstraintStates[constraint];
            LocalPose before = data.OutputLocal[record.Target];
            LocalPose shown = data.ShownLocal[record.Target];
            LocalPose lastFollowed = state.HasFollowed ? state.Followed : shown;
            state.HasFollowed = false;
            WorldPose parent = data.ParentWorld(record.Target);
            SimErrors errors = SimErrors.None;
            LocalPose result;
            if (record.Settings.Has(ConstraintOptions.HoldInWorld))
            {
                // 2. C16, C21. Not smoothed, and not from what an earlier constraint has just done.
                if (!state.Holding) state.Held = ToWorld(parent, state.Last);
                state.Holding = true;
                result = ConstraintFollower.ToLocal(record.Kind, parent, state.Held, state.Last, ref errors);
                result = ConstraintFollower.KeepAxes(before, result, record.Settings);
            }
            else
            {
                bool released = state.Holding;
                state.Holding = false;

                // 3. C2: without a list there is nothing to do. With one that has no object in it, or no weight, only the rest pose is left.
                if (record.SourceCount == 0 && !record.HasEmptySources)
                {
                    data.ShownLocal[record.Target] = shown.With(before, record.Parts);
                    data.ConstraintStates[constraint] = state;
                    return;
                }

                // Following its own movement of the last frame, the target would move further and further away. So the sources are where they
                // are without the constraint.
                if (record.FollowsItself)
                {
                    data.OutputLocal[record.Target] = data.InputLocal[record.Target];
                    Hierarchy.UpdateBranch(ref data, record.Target);
                }
                float smoothed = SmoothedPart(deltaTime, record.Settings.SmoothingSeconds);
                bool follows = false;
                LocalPose followed = default;
                ConstraintFollower follower = Gather(data, record);
                if (follower.Counts(record.Settings, record.Weight))
                {
                    // 4. C17. The rest pose stays the same, and the weight of the constraint doesn't count. The sources can have new offsets then.
                    if (released && record.Settings.Has(ConstraintOptions.RebakeOnRelease) &&
                        SetOffsets(ref data, record, parent, state.Last, ref state, ref errors)) follower = Gather(data, record);

                    // 5. Without a direction to aim at, only the rest pose is left.
                    follows = follower.TryFollow(
                        record.Settings, record.Weight, parent, data.OutputLocal[record.Target], ref state.Direction, out followed, ref errors);
                    if (follows) followed = follower.AddOffset(followed, state.Offset);
                }

                // ConstraintFollower.TrySolve has the same steps without the smoothing.
                if (!record.TargetIsAnimated)
                {
                    result = follows ? ConstraintFollower.Weigh(record.Settings.Rest, followed, record.Weight) : record.Settings.Rest;
                    result = Smooth(before, shown, result, smoothed, record.Settings);
                }
                else if (!follows) result = before;
                else
                {
                    // The weight comes last here, so that neither the animation nor the weight is smoothed.
                    followed = Smooth(before, lastFollowed, followed, smoothed, record.Settings);
                    state.Followed = followed;
                    state.HasFollowed = followed.IsFinite;
                    result = ConstraintFollower.BlendWithAnimation(before, followed, record.Weight, record.Settings);
                }
            }

            // 8.
            LocalPose output = before.With(result, record.Parts);
            if (!output.IsFinite)
            {
                // Such as a weight or an offset that is far too large.
                output = before;
                errors |= SimErrors.InvalidResult;
            }
            data.ShownLocal[record.Target] = shown.With(output, record.Parts);
            data.ConstraintStates[constraint] = state;
            data.Errors[record.Target] |= errors;
            data.OutputLocal[record.Target] = output;
            Hierarchy.UpdateBranch(ref data, record.Target);
        }

        // C17, C18. Changes the offsets so that the target is here, in the space of its parent. False, and nothing changes, if the sources
        // don't lead it anywhere.
        public static bool SetOffsets(
            ref SimData data, in ConstraintRecord record, in WorldPose parent, in LocalPose wanted, ref ConstraintState state, ref SimErrors errors)
        {
            ConstraintFollower follower = Gather(data, record, false);
            if (!(follower.Weights > 0f)) return false;
            if (record.Kind != ConstraintKind.Parent)
            {
                LocalPose current = data.OutputLocal[record.Target];
                if (!follower.TryFollow(record.Settings, record.Weight, parent, current, ref state.Direction, out LocalPose without, ref errors))
                    return false;
                LocalPose offset = state.Offset;
                if (record.Kind == ConstraintKind.Position) offset.Position = wanted.Position - without.Position;
                else if (record.Kind == ConstraintKind.Scale) offset.Scale = ConstraintRules.ScaleOffsetFor(wanted.Scale, without.Scale, follower.LargestWeight);
                else offset.Rotation = math.normalize(math.mul(math.conjugate(without.Rotation), wanted.Rotation));
                if (offset.IsFinite) state.Offset = offset;
                return true;
            }

            // The target is this far away from the average of the sources, so every source gets that as its offset.
            bool inLocalSpace = record.Settings.Has(ConstraintOptions.LocalSpace);
            float3 position = wanted.Position;
            quaternion rotation = wanted.Rotation;
            if (!inLocalSpace)
            {
                WorldPose world = parent.Child(wanted);
                position = world.Position;
                rotation = world.Rotation;
            }
            float3 away = position - follower.Position;
            for (int i = record.FirstSource; i < record.FirstSource + record.SourceCount; i++)
            {
                SourceRecord source = data.Sources[i];
                LocalPose pose = ConstraintRules.ReadPose(data, source.Node, source.Late, source.LateChain, inLocalSpace);
                quaternion back = math.conjugate(pose.Rotation);
                var offset = new RigidTransform(math.normalize(math.mul(back, rotation)), math.rotate(back, away));
                if (math.all(math.isfinite(offset.pos)) && math.all(math.isfinite(offset.rot.value))) data.SourceOffsets[i] = offset;
            }
            return true;
        }

        // The sources and the up node where they are now. Without their offsets, those of a parent constraint count as they are themselves.
        private static ConstraintFollower Gather(in SimData data, in ConstraintRecord record, bool withOffsets = true)
        {
            bool inLocalSpace = record.Settings.Has(ConstraintOptions.LocalSpace);
            var follower = new ConstraintFollower(record.Kind);
            for (int i = record.FirstSource; i < record.FirstSource + record.SourceCount; i++)
            {
                SourceRecord source = data.Sources[i];
                if (source.Weight == 0f) continue;
                LocalPose pose = ConstraintRules.ReadPose(data, source.Node, source.Late, source.LateChain, inLocalSpace);
                var place = new RigidTransform(pose.Rotation, pose.Position);
                if (record.Kind == ConstraintKind.Scale) follower.AddScale(pose.Scale, source.Weight);
                else if (record.Kind == ConstraintKind.Parent && withOffsets) follower.Add(place, source.Weight, data.SourceOffsets[i]);
                else follower.Add(place, source.Weight);
            }

            if (!record.UsesUpNode) return follower;
            if (record.UpNode >= 0)
            {
                LocalPose node = ConstraintRules.ReadPose(data, record.UpNode, record.UpLate, record.UpLateChain, false);
                follower.SetUpNode(new RigidTransform(node.Rotation, node.Position));
            }
            else if (record.Settings.UpMode == UpMode.TowardNode && !inLocalSpace)
            {
                // C24. The zero point of the world, and not the one that positions are relative to here.
                follower.SetUpNode(new RigidTransform(quaternion.identity, -data.Origin));
            }
            return follower;
        }

        // Steps 6 and 7. C15: in local space, also when the parent moves. Last is from the last frame, or what an earlier constraint has
        // made of that (C21). The shortest way from there also turns the axes that aren't selected.
        private static LocalPose Smooth(in LocalPose before, in LocalPose last, LocalPose result, float smoothed, in ConstraintSettings settings)
        {
            result = ConstraintFollower.KeepAxes(before, result, settings);
            if (smoothed >= 1f) return result;
            result.Position = math.lerp(last.Position, result.Position, smoothed);
            result.Rotation = ConstraintMath.Slerp(last.Rotation, result.Rotation, smoothed);
            result.Scale = math.lerp(last.Scale, result.Scale, smoothed);
            return ConstraintFollower.KeepAxes(before, result, settings);
        }

        // C15. No time has passed if the time makes no sense.
        private static float SmoothedPart(float deltaTime, float seconds) =>
            seconds > 0f ? 1f - math.exp(-(deltaTime > 0f ? deltaTime : 0f) / seconds) : 1f;

        // C16. Where the target would be if only its parent had moved since the last frame.
        private static LocalPose ToWorld(in WorldPose parent, in LocalPose local)
        {
            WorldPose world = parent.Child(local);
            return new LocalPose(world.Position, world.Rotation, ConstraintRules.ToWorldScale(parent, local.Scale));
        }
    }
}
