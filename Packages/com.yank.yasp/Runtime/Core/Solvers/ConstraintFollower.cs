using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // C is constraints.md. The simulation runs the same code, and ConstraintSolver adds what goes on from one frame to the next.
    /// <summary>
    /// Where the sources of one constraint lead its target in one frame, from plain numbers: add every source, then call
    /// <see cref="TrySolve"/>. Smoothing, Hold In World and Rebake On Release aren't part of it, as they depend on the frames before. Works in
    /// jobs with Burst and on any thread, and allocates nothing.
    /// </summary>
    /// <remarks>Everything is in the same space, such as the world. All rotations need length 1, which isn't checked.</remarks>
    public struct ConstraintFollower
    {
        private readonly ConstraintKind _kind;
        private byte _hasUpNode;
        private float _weights;
        private float _largestWeight;
        private float3 _sum;
        private float4 _turn;
        private float3 _scale;
        private RigidTransform _upNode;

        /// <summary>Starts without any sources.</summary>
        public ConstraintFollower(ConstraintKind kind) : this()
        {
            _kind = kind;
            _scale = 1f;
        }

        /// <summary>The sum of the weights of all sources until now.</summary>
        public readonly float Weights => _weights;

        // What the strength of a scale offset goes by (C7b).
        internal readonly float LargestWeight => _largestWeight;

        // The average of the sources until now. Weights has to be above 0.
        internal readonly float3 Position => ConstraintRules.AveragePosition(_sum, _weights);

        /// <summary>Adds a source, for every kind but <see cref="ConstraintKind.Scale"/>.</summary>
        /// <param name="source">Where it is. With <see cref="ConstraintOptions.LocalSpace"/>, its local pose.</param>
        /// <param name="weight">0 or more, compared to the other sources. With 0 it is as if the source wasn't added.</param>
        public void Add(in RigidTransform source, float weight) => Add(source.pos, source.rot, 1f, weight);

        /// <summary>Adds a source with its own offset, only for <see cref="ConstraintKind.Parent"/>.</summary>
        /// <param name="source">Where it is. With <see cref="ConstraintOptions.LocalSpace"/>, its local pose.</param>
        /// <param name="weight">0 or more, compared to the other sources. With 0 it is as if the source wasn't added.</param>
        /// <param name="offset">Where the target is in the space of the source, without the scale of the source.</param>
        public void Add(in RigidTransform source, float weight, in RigidTransform offset) =>
            Add(source.pos + math.rotate(source.rot, offset.pos), math.mul(source.rot, offset.rot), 1f, weight); // C8.

        /// <summary>Adds a source, only for <see cref="ConstraintKind.Scale"/>.</summary>
        /// <param name="scale">Its lossy scale. With <see cref="ConstraintOptions.LocalSpace"/>, its local scale.</param>
        /// <param name="weight">0 or more, compared to the other sources. With 0 it is as if the source wasn't added.</param>
        public void AddScale(float3 scale, float weight) => Add(float3.zero, quaternion.identity, scale, weight);

        /// <summary>
        /// What up is defined by, only for <see cref="UpMode.TowardNode"/> and <see cref="UpMode.NodeRotation"/>. Without it, the first one
        /// goes toward the zero point, and the second one is like <see cref="UpMode.None"/>.
        /// </summary>
        /// <param name="node">In the same space as the parent, also with <see cref="ConstraintOptions.LocalSpace"/>.</param>
        public void SetUpNode(in RigidTransform node)
        {
            _upNode = node;
            _hasUpNode = 1;
        }

        /// <summary>
        /// Gives the local pose of the target in this frame. What this kind of constraint doesn't change, and the axes that are switched off,
        /// stay as they are in <paramref name="target"/>.
        /// </summary>
        /// <param name="settings">
        /// Start with <see cref="ConstraintSettings.Default"/>. To blend with the animation, switch on
        /// <see cref="ConstraintOptions.TargetIsAnimated"/>. Otherwise it blends with the rest pose.
        /// </param>
        /// <param name="weight">How much the target follows, usually from 0 to 1.</param>
        /// <param name="parent">The parent of the target, in the same space as the sources. Without one, <see cref="WorldPose.Identity"/>.</param>
        /// <param name="target">The local pose before this constraint, from the animation or from another constraint.</param>
        /// <param name="result">
        /// Always a pose to use. If there is nothing to follow, the target keeps its pose with
        /// <see cref="ConstraintOptions.TargetIsAnimated"/>, and otherwise goes to the rest pose.
        /// </param>
        /// <param name="errors">What went wrong is added to it.</param>
        /// <returns>
        /// False if no source has any weight, if an aim has no direction, or if the numbers are too large for a result. The target keeps its
        /// pose in the last case.
        /// </returns>
        public readonly bool TrySolve(
            in ConstraintSettings settings, float weight, in WorldPose parent, in LocalPose target, out LocalPose result, ref SimErrors errors)
        {
            // The same steps as in ConstraintSolver.Solve, without those that need the last frame.
            float3 direction = float3.zero;
            LocalPose followed = default;
            SimErrors found = SimErrors.None;
            bool follows = _weights > 0f && TryFollow(settings, weight, parent, target, ref direction, out followed, ref found);
            if (follows) followed = AddOffset(followed, settings.Offset);

            // Only whether there is a direction is of interest otherwise.
            bool counts = Counts(settings, weight);
            if (counts) errors |= found;

            if (!settings.Has(ConstraintOptions.TargetIsAnimated))
                result = KeepAxes(target, follows && counts ? Weigh(settings.Rest, followed, weight) : settings.Rest, settings);
            else result = follows ? BlendWithAnimation(target, KeepAxes(target, followed, settings), weight, settings) : target;

            result = target.With(result, PartsOf(_kind));
            if (result.IsFinite) return follows;
            result = target;
            errors |= SimErrors.InvalidResult;
            return false;
        }

        internal static bool Aims(ConstraintKind kind) => kind == ConstraintKind.Aim || kind == ConstraintKind.LookAt;

        // What a constraint of this kind changes.
        internal static PoseParts PartsOf(ConstraintKind kind)
        {
            switch (kind)
            {
                case ConstraintKind.Position: return PoseParts.Position;
                case ConstraintKind.Scale: return PoseParts.Scale;
                case ConstraintKind.Parent: return PoseParts.Position | PoseParts.Rotation;
                default: return PoseParts.Rotation;
            }
        }

        // Whether it makes a difference where the sources are. Without any weight, an aim doesn't even look for a direction, so that it is no
        // error if there is none. With TargetIsAnimated it does.
        internal readonly bool Counts(in ConstraintSettings settings, float weight) =>
            _weights > 0f && (settings.Has(ConstraintOptions.TargetIsAnimated) || !(weight == 0f && Aims(_kind)));

        // In the space of the target's parent, and without the offset. Only has what this kind of constraint changes, and the rest is from
        // current. LastDirection: ConstraintState.Direction. Weights has to be above 0. False if there is no direction to aim at and never was
        // one.
        internal readonly bool TryFollow(
            in ConstraintSettings settings, float weight, in WorldPose parent, in LocalPose current, ref float3 lastDirection, out LocalPose result,
            ref SimErrors errors)
        {
            bool inLocalSpace = settings.Has(ConstraintOptions.LocalSpace);
            result = current;
            float3 position = Position;
            var rotation = new quaternion(_turn);
            if (Aims(_kind))
            {
                // C9, C24.
                float3 from = inLocalSpace ? current.Position : parent.TransformPoint(current.Position);
                if (ConstraintMath.TryDirection(position - from, out float3 direction, ConstraintRules.SamePlace)) lastDirection = direction;
                else errors |= SimErrors.NoDirection;
                if (math.all(lastDirection == 0f)) return false;
                rotation = Aim(settings, ConstraintRules.AimDirection(lastDirection, weight), FindUp(settings, parent, from), ref errors);
            }
            result = new LocalPose(position, math.normalize(rotation), _scale);
            if (!inLocalSpace) result = ToLocal(_kind, parent, result, current, ref errors);
            return true;
        }

        // C5, C7. The offset of a position is along the axes of the parent, which also scales it. The one of a rotation is along those of
        // the target.
        internal readonly LocalPose AddOffset(LocalPose pose, in LocalPose offset)
        {
            if (_kind == ConstraintKind.Parent) return pose;
            pose.Position += offset.Position;
            pose.Rotation = math.normalize(math.mul(pose.Rotation, offset.Rotation));
            if (_kind == ConstraintKind.Scale) pose.Scale = ConstraintRules.AddScaleOffset(pose.Scale, offset.Scale, _largestWeight);
            return pose;
        }

        // C6. Only what this kind of constraint changes. Anything that the parent has no size for stays as it is in current.
        internal static LocalPose ToLocal(ConstraintKind kind, in WorldPose parent, in LocalPose world, LocalPose current, ref SimErrors errors)
        {
            if (kind == ConstraintKind.Scale)
            {
                current.Scale = ConstraintRules.ToLocalScale(parent, world.Scale, current.Scale, ref errors);
                return current;
            }
            if (kind == ConstraintKind.Position || kind == ConstraintKind.Parent)
                current.Position = ConstraintRules.ToLocalPosition(parent, world.Position, current.Position, ref errors);
            if (kind != ConstraintKind.Position) current.Rotation = WorldToLocal.Rotation(parent, world.Rotation);
            return current;
        }

        // Without any weight, the animation stays exactly as it is.
        internal static LocalPose BlendWithAnimation(in LocalPose animated, in LocalPose followed, float weight, in ConstraintSettings settings)
        {
            if (weight == 0f) return animated;
            return weight == 1f ? followed : KeepAxes(animated, Weigh(animated, followed, weight), settings);
        }

        // C14.
        internal static LocalPose KeepAxes(in LocalPose before, in LocalPose result, in ConstraintSettings settings) => new LocalPose(
            ConstraintRules.KeepAxes(before.Position, result.Position, settings.PositionAxes),
            ConstraintRules.KeepAxes(before.Rotation, result.Rotation, settings.RotationAxes),
            ConstraintRules.KeepAxes(before.Scale, result.Scale, settings.ScaleAxes));

        // C13. Any weight, not only from 0 to 1.
        internal static LocalPose Weigh(in LocalPose rest, in LocalPose pose, float weight) => weight == 1f ? pose : new LocalPose(
            math.lerp(rest.Position, pose.Position, weight),
            weight >= 0f && weight < 1f ? math.nlerp(rest.Rotation, pose.Rotation, weight) : ConstraintMath.Slerp(rest.Rotation, pose.Rotation, weight),
            math.lerp(rest.Scale, pose.Scale, weight));

        // C3 to C5, C9. The average of the sources up to here, and then of all.
        private void Add(float3 position, quaternion rotation, float3 scale, float weight)
        {
            if (weight == 0f) return;
            float before = _weights;
            _weights += weight;
            _largestWeight = math.max(_largestWeight, weight);
            float share = weight / _weights;
            _sum += weight * position;
            _turn = ConstraintRules.AddTurn(_turn, rotation, share);
            if (_kind == ConstraintKind.Scale)
                _scale = ConstraintRules.ScalePart(_scale, before / _weights) * ConstraintRules.ScalePart(scale, share);
        }

        // C10 to C12, C24. Forward has length 1.
        private readonly quaternion Aim(in ConstraintSettings settings, float3 forward, float3 up, ref SimErrors errors)
        {
            if (!ConstraintMath.TryDirection(settings.AimAxis, out float3 aimAxis))
            {
                errors |= SimErrors.NoDirection;
                return quaternion.identity;
            }

            // WAITING FOR DATA: UpMode.NodeRotation without a node, which is the same as UpMode.None.
            if (settings.UpMode != UpMode.None && (settings.UpMode != UpMode.NodeRotation || _hasUpNode != 0))
            {
                if (ConstraintMath.TryLook(forward, up, out quaternion look))
                {
                    if (!ConstraintMath.TryLook(aimAxis, settings.UpAxis, out quaternion axes)) axes = ConstraintRules.AxesWithoutUp(aimAxis);
                    return ConstraintRules.AddRoll(math.mul(look, math.conjugate(axes)), settings.RollRadians);
                }
                errors |= SimErrors.NoDirection;
            }
            return ConstraintRules.AimWithoutUp(aimAxis, settings.UpAxis, forward);
        }

        // C10, C12. In the space of the parent or in the world. From: where the target is there.
        private readonly float3 FindUp(in ConstraintSettings settings, in WorldPose parent, float3 from)
        {
            bool inLocalSpace = settings.Has(ConstraintOptions.LocalSpace);
            switch (settings.UpMode)
            {
                case UpMode.WorldY: return math.up();
                case UpMode.Vector: return settings.UpVector;
                case UpMode.NodeRotation:
                    if (_hasUpNode == 0) return float3.zero;
                    quaternion rotation = inLocalSpace ? WorldToLocal.Rotation(parent, _upNode.rot) : _upNode.rot;
                    return math.rotate(rotation, settings.UpVector);
                case UpMode.TowardNode:
                    // C24. One that is missing counts as one at the zero point of this space.
                    float3 node = _hasUpNode != 0 ? _upNode.pos : float3.zero;
                    SimErrors ignored = SimErrors.None;
                    if (inLocalSpace && _hasUpNode != 0) node = WorldToLocal.Position(parent, node, float3.zero, ref ignored);
                    return node - from;
                default: return float3.zero;
            }
        }
    }
}
