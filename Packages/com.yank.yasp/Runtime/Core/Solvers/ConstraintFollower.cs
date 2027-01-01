using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Where the sources of a constraint lead its target. C is constraints.md.
    internal static class ConstraintFollower
    {
        public static bool Aims(ConstraintKind kind) => kind == ConstraintKind.Aim || kind == ConstraintKind.LookAt;

        public static float SumWeights(in SimData data, in ConstraintRecord record)
        {
            float sum = 0f;
            for (int i = 0; i < record.SourceCount; i++) sum += data.Sources[record.FirstSource + i].Weight;
            return sum;
        }

        // How many sources a scale offset counts. The sum of the weights has to be above 0.
        public static float CountSources(in SimData data, in ConstraintRecord record)
        {
            float parts = 0f, largest = 0f;
            for (int i = 0; i < record.SourceCount; i++)
            {
                float weight = data.Sources[record.FirstSource + i].Weight;
                parts += ConstraintRules.OffsetPart(weight);
                largest = math.max(largest, weight);
            }
            return ConstraintRules.CountSources(parts, largest);
        }

        // In the space of the target's parent, and without ConstraintState.Offset. Only has what this kind of constraint changes.
        // The sum of the weights has to be above 0. False if there is no direction to aim at and never was one.
        public static bool TryFollow(
            in SimData data, in ConstraintRecord record, in WorldPose parent, float weights, ref ConstraintState state, out LocalPose result,
            ref SimErrors errors)
        {
            bool inLocalSpace = record.Settings.Has(ConstraintOptions.LocalSpace);
            LocalPose current = data.OutputLocal[record.Target];

            // C3 to C5, C9.
            float3 sum = float3.zero;
            float4 turn = float4.zero;
            float3 scale = 1f;
            float upToHere = 0f;
            for (int i = 0; i < record.SourceCount; i++)
            {
                SourceRecord source = data.Sources[record.FirstSource + i];
                if (source.Weight == 0f) continue;
                LocalPose pose = ConstraintRules.ReadPose(data, source.Node, source.Late, source.LateChain, inLocalSpace);
                if (record.Kind == ConstraintKind.Parent)
                {
                    // C8. The scale of the source doesn't matter.
                    RigidTransform offset = data.SourceOffsets[record.FirstSource + i];
                    pose.Position += math.rotate(pose.Rotation, offset.pos);
                    pose.Rotation = math.mul(pose.Rotation, offset.rot);
                }

                // The average of the sources up to here, and then of all.
                float before = upToHere;
                upToHere += source.Weight;
                float share = source.Weight / upToHere;
                sum += source.Weight * pose.Position;
                turn = ConstraintRules.AddTurn(turn, pose.Rotation, share);
                if (record.Kind == ConstraintKind.Scale)
                    scale = ConstraintRules.ScalePart(scale, before / upToHere) * ConstraintRules.ScalePart(pose.Scale, share);
            }

            result = current;
            var rotation = new quaternion(turn);
            float3 position = ConstraintRules.AveragePosition(sum, weights);
            if (Aims(record.Kind))
            {
                // C9, C24.
                float3 toSources = position - (inLocalSpace ? current.Position : data.World[record.Target].Position);
                if (ConstraintMath.TryDirection(toSources, out float3 direction, ConstraintRules.SamePlace)) state.Direction = direction;
                else errors |= SimErrors.NoDirection;
                if (math.all(state.Direction == 0f)) return false;
                rotation = Aim(record, ConstraintRules.AimDirection(state.Direction, record.Weight), FindUp(data, record, parent, inLocalSpace), ref errors);
            }
            result = new LocalPose(position, math.normalize(rotation), scale);
            if (!inLocalSpace) result = ToLocal(record.Kind, parent, result, current, ref errors);
            return true;
        }

        // C6. Only what this kind of constraint changes. Anything that the parent has no size for stays as it is in current.
        public static LocalPose ToLocal(ConstraintKind kind, in WorldPose parent, in LocalPose world, LocalPose current, ref SimErrors errors)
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

        // C17, C18. Changes the offsets so that the target is here, in the space of its parent. False, and nothing changes, if TryFollow is false.
        public static bool SetOffsets(
            ref SimData data, in ConstraintRecord record, in WorldPose parent, in LocalPose wanted, float weights, ref ConstraintState state,
            ref SimErrors errors)
        {
            if (record.Kind != ConstraintKind.Parent)
            {
                if (!TryFollow(data, record, parent, weights, ref state, out LocalPose without, ref errors)) return false;
                LocalPose offset = state.Offset;
                if (record.Kind == ConstraintKind.Position) offset.Position = wanted.Position - without.Position;
                else if (record.Kind == ConstraintKind.Scale) offset.Scale = ConstraintRules.ScaleOffsetFor(wanted.Scale, without.Scale, weights, CountSources(data, record));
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
            float3 away = position - AveragePosition(data, record, weights, inLocalSpace);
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

        // Without any offsets.
        private static float3 AveragePosition(in SimData data, in ConstraintRecord record, float weights, bool inLocalSpace)
        {
            float3 sum = float3.zero;
            for (int i = record.FirstSource; i < record.FirstSource + record.SourceCount; i++)
            {
                SourceRecord source = data.Sources[i];
                sum += source.Weight * ConstraintRules.ReadPose(data, source.Node, source.Late, source.LateChain, inLocalSpace).Position;
            }
            return ConstraintRules.AveragePosition(sum, weights);
        }

        // C10 to C12, C24. Forward has length 1.
        private static quaternion Aim(in ConstraintRecord record, float3 forward, float3 up, ref SimErrors errors)
        {
            ConstraintSettings settings = record.Settings;
            if (!ConstraintMath.TryDirection(settings.AimAxis, out float3 aimAxis))
            {
                errors |= SimErrors.NoDirection;
                return quaternion.identity;
            }

            // WAITING FOR DATA: UpMode.NodeRotation without a node, which is the same as UpMode.None.
            if (settings.UpMode != UpMode.None && (settings.UpMode != UpMode.NodeRotation || record.UpNode >= 0))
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

        // C10, C12. In the space of the parent or in the world.
        private static float3 FindUp(in SimData data, in ConstraintRecord record, in WorldPose parent, bool inLocalSpace)
        {
            switch (record.Settings.UpMode)
            {
                case UpMode.WorldY: return math.up();
                case UpMode.Vector: return record.Settings.UpVector;
                case UpMode.NodeRotation:
                    if (record.UpNode < 0) return float3.zero;
                    quaternion rotation = ConstraintRules.ReadPose(data, record.UpNode, record.UpLate, record.UpLateChain, false).Rotation;
                    if (inLocalSpace) rotation = WorldToLocal.Rotation(parent, rotation);
                    return math.rotate(rotation, record.Settings.UpVector);
                case UpMode.TowardNode:
                    // C24. One that is missing counts as one at the zero point of this space.
                    float3 node = inLocalSpace ? float3.zero : -data.Origin;
                    if (record.UpNode >= 0)
                    {
                        node = ConstraintRules.ReadPose(data, record.UpNode, record.UpLate, record.UpLateChain, false).Position;
                        SimErrors ignored = SimErrors.None;
                        if (inLocalSpace) node = WorldToLocal.Position(parent, node, float3.zero, ref ignored);
                    }
                    return node - (inLocalSpace ? data.OutputLocal[record.Target].Position : data.World[record.Target].Position);
                default: return float3.zero;
            }
        }
    }
}
