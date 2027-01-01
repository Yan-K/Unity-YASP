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
                result = KeepAxes(before, result, record.Settings);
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
                float weights = ConstraintFollower.SumWeights(data, record);
                bool animated = record.TargetIsAnimated;
                bool follows = false;
                LocalPose followed = default;
                if (weights > 0f && (animated || !(record.Weight == 0f && ConstraintFollower.Aims(record.Kind))))
                {
                    // 4. C17. The rest pose stays the same, and the weight of the constraint doesn't count.
                    if (released && record.Settings.Has(ConstraintOptions.RebakeOnRelease))
                        ConstraintFollower.SetOffsets(ref data, record, parent, state.Last, weights, ref state, ref errors);

                    // 5. Without a direction to aim at, only the rest pose is left.
                    follows = ConstraintFollower.TryFollow(data, record, parent, weights, ref state, out followed, ref errors);
                    if (follows) followed = AddOffset(data, record, followed, state.Offset, weights);
                }

                if (!animated)
                {
                    result = follows ? Weigh(record.Settings.Rest, followed, record.Weight) : record.Settings.Rest;
                    result = Smooth(before, shown, result, smoothed, record.Settings);
                }
                else if (!follows) result = before;
                else
                {
                    // The weight comes last here, so that neither the animation nor the weight is smoothed.
                    followed = Smooth(before, lastFollowed, followed, smoothed, record.Settings);
                    state.Followed = followed;
                    state.HasFollowed = followed.IsFinite;
                    result = BlendWithAnimation(before, followed, record);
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

        // C5, C7. The offset of a position is along the axes of the parent, which also scales it. The one of a rotation is along those of
        // the target.
        private static LocalPose AddOffset(in SimData data, in ConstraintRecord record, LocalPose pose, in LocalPose offset, float weights)
        {
            if (record.Kind == ConstraintKind.Parent) return pose;
            pose.Position += offset.Position;
            pose.Rotation = math.normalize(math.mul(pose.Rotation, offset.Rotation));
            if (record.Kind == ConstraintKind.Scale)
                pose.Scale = ConstraintRules.AddScaleOffset(pose.Scale, offset.Scale, weights, ConstraintFollower.CountSources(data, record));
            return pose;
        }

        // Steps 6 and 7. C15: in local space, also when the parent moves. Last is from the last frame, or what an earlier constraint has
        // made of that (C21). The shortest way from there also turns the axes that aren't selected.
        private static LocalPose Smooth(in LocalPose before, in LocalPose last, LocalPose result, float smoothed, in ConstraintSettings settings)
        {
            result = KeepAxes(before, result, settings);
            if (smoothed >= 1f) return result;
            result.Position = math.lerp(last.Position, result.Position, smoothed);
            result.Rotation = ConstraintMath.Slerp(last.Rotation, result.Rotation, smoothed);
            result.Scale = math.lerp(last.Scale, result.Scale, smoothed);
            return KeepAxes(before, result, settings);
        }

        // Without any weight, the animation stays exactly as it is.
        private static LocalPose BlendWithAnimation(in LocalPose animated, in LocalPose followed, in ConstraintRecord record)
        {
            if (record.Weight == 0f) return animated;
            return record.Weight == 1f ? followed : KeepAxes(animated, Weigh(animated, followed, record.Weight), record.Settings);
        }

        // C14.
        private static LocalPose KeepAxes(in LocalPose before, in LocalPose result, in ConstraintSettings settings) => new LocalPose(
            ConstraintRules.KeepAxes(before.Position, result.Position, settings.PositionAxes),
            ConstraintRules.KeepAxes(before.Rotation, result.Rotation, settings.RotationAxes),
            ConstraintRules.KeepAxes(before.Scale, result.Scale, settings.ScaleAxes));

        // C13. Any weight, not only from 0 to 1.
        private static LocalPose Weigh(in LocalPose rest, in LocalPose pose, float weight) => weight == 1f ? pose : new LocalPose(
            math.lerp(rest.Position, pose.Position, weight),
            weight >= 0f && weight < 1f ? math.nlerp(rest.Rotation, pose.Rotation, weight) : ConstraintMath.Slerp(rest.Rotation, pose.Rotation, weight),
            math.lerp(rest.Scale, pose.Scale, weight));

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
