using System;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Where the offsets of constraints put the target. Uses the same rules as the simulation, see constraints.md.
    internal static class ConstraintOffsets
    {
        // Where a parent constraint puts its target if this was its only source, with all of its weight. The scale of the source doesn't
        // count (C8).
        public static PlacedFrame FrameOf(YaspConstraint constraint, in ConstraintSource source)
        {
            Transform transform = source.Transform;
            WorldPose space = WorldPose.Identity;
            var pose = new LocalPose(transform.position, transform.rotation, 1f);
            if (constraint.InLocalSpace)
            {
                Transform parent = constraint.Subject.parent;
                if (parent != null) space = PlacedFrame.Pose(parent);
                pose = new LocalPose(transform.localPosition, transform.localRotation, 1f);
            }
            return new PlacedFrame(space.Child(pose), source.PositionOffset, source.RotationOffsetDegrees);
        }

        // Where a position constraint puts its target, without its weight and axes. False if there is nothing to follow.
        public static bool TryGetPosition(YaspPositionConstraint constraint, out Vector3 world)
        {
            bool found = TryFollow(constraint, out Vector3 local);
            local += constraint.PositionOffset;
            Transform parent = constraint.Subject.parent;
            world = parent != null ? parent.TransformPoint(local) : local;
            return found;
        }

        // The offset that puts the target there.
        public static Vector3 OffsetFor(YaspPositionConstraint constraint, Vector3 world)
        {
            TryFollow(constraint, out Vector3 local);
            return ToLocal(constraint, world) - local;
        }

        // How a rotation, aim or look at constraint turns its target, without its weight and axes. The offset is relative to what the
        // sources give, along the axes of the target (C7). False if there is nothing to follow or no direction to aim at.
        public static bool TryGetRotation(YaspConstraint constraint, out PlacedFrame frame)
        {
            frame = default;
            SceneDescription scene = SceneDescriptionBuilder.Build(constraint.Subject.root, new YaspComponent[] { constraint });
            if (scene.Constraints.Count == 0) return false;
            using var block = new SimBlock(scene.Simulation, constraint.Subject.position);
            for (int i = 0; i < scene.Nodes.Count; i++)
                if (scene.Simulation.Nodes[i].WorldInput) block.SetInputWorld(block.NodeIndex(i), ConstraintActivation.PoseOf(scene.Nodes[i]));
            if (!block.BakeConstraint(0)) return false;

            // The target is in its rest pose with this offset, so without any offset it is turned back by it.
            quaternion followed = math.mul(block.GetConstraintRest(0).Rotation, math.conjugate(block.GetConstraintOffset(0).Rotation));
            Transform target = constraint.Subject, parent = target.parent;
            WorldPose above = parent != null ? ConstraintActivation.PoseOf(parent) : WorldPose.Identity;
            frame = new PlacedFrame(above.Child(new LocalPose(target.localPosition, followed, 1f)), Vector3.zero, RotationOffset(constraint));
            return true;
        }

        public static Vector3 RotationOffset(YaspConstraint constraint)
        {
            switch (constraint)
            {
                case YaspRotationConstraint rotation: return rotation.RotationOffsetDegrees;
                case YaspAimConstraint aim: return aim.RotationOffsetDegrees;
                case YaspLookAtConstraint lookAt: return lookAt.RotationOffsetDegrees;
                default: throw new ArgumentOutOfRangeException(nameof(constraint));
            }
        }

        // The offset that turns the target like this. Frame is from TryGetRotation.
        public static Vector3 OffsetFor(YaspConstraint constraint, in PlacedFrame frame, Quaternion world) => HandleMath.NearestDegrees(
            RotationOffset(constraint), math.degrees(ConstraintMath.ToEuler(frame.ToLocalRotation(world))));

        // How much larger the offset of a scale constraint makes its target. It isn't the offset itself when the weights don't add up to
        // the number of sources (C7b). False if there is nothing to follow.
        public static bool TryGetScale(YaspScaleConstraint constraint, out Vector3 factor)
        {
            bool found = TryCount(constraint, out float weights, out float sources);
            factor = found ? ConstraintRules.AddScaleOffset(1f, constraint.ScaleOffset, weights, sources) : new float3(1f);
            return found;
        }

        // The offset that makes the target this much larger. Axes that weren't dragged keep exactly what they had.
        public static Vector3 OffsetFor(YaspScaleConstraint constraint, Vector3 factor)
        {
            Vector3 old = constraint.ScaleOffset;
            if (!TryCount(constraint, out float weights, out float sources)) return old;
            Vector3 offset = ConstraintRules.ScaleOffsetFor(factor, 1f, weights, sources);
            return new Vector3(TidyScale(old.x, offset.x), TidyScale(old.y, offset.y), TidyScale(old.z, offset.z));
        }

        // How much a source counts, from 0 to 1.
        public static float Share(YaspConstraint constraint, int index)
        {
            float sum = 0f;
            for (int i = 0; i < constraint.SourceCount; i++)
            {
                ConstraintSource source = constraint.ReadSource(i);
                if (source.Transform != null) sum += source.Weight;
            }
            return sum > 0f && !constraint.HoldInWorld ? constraint.ReadSource(index).Weight / sum * Mathf.Clamp01(constraint.ReadWeight()) : 0f;
        }

        // Without the offset, in the space of the target's parent (C3, C6).
        private static bool TryFollow(YaspPositionConstraint constraint, out Vector3 local)
        {
            local = Vector3.zero;
            float3 sum = float3.zero;
            float weights = 0f;
            for (int i = 0; i < constraint.SourceCount; i++)
            {
                ConstraintSource source = constraint.ReadSource(i);
                if (source.Transform == null) continue;
                sum += source.Weight * (float3)(constraint.InLocalSpace ? source.Transform.localPosition : source.Transform.position);
                weights += source.Weight;
            }
            if (weights <= 0f) return false;
            local = ConstraintRules.AveragePosition(sum, weights);
            if (!constraint.InLocalSpace) local = ToLocal(constraint, local);
            return true;
        }

        // Like ConstraintFollower.CountSources. False if none of them has any weight.
        private static bool TryCount(YaspConstraint constraint, out float weights, out float sources)
        {
            weights = sources = 0f;
            float parts = 0f, largest = 0f;
            for (int i = 0; i < constraint.SourceCount; i++)
            {
                ConstraintSource source = constraint.ReadSource(i);
                if (source.Transform == null) continue;
                weights += source.Weight;
                parts += ConstraintRules.OffsetPart(source.Weight);
                largest = Mathf.Max(largest, source.Weight);
            }
            if (weights <= 0f) return false;
            sources = ConstraintRules.CountSources(parts, largest);
            return true;
        }

        // To about a hundredth of the value, as scales can be very small or large.
        private static float TidyScale(float old, float value)
        {
            float precision = Mathf.Abs(value) * 0.01f;
            return Mathf.Abs(value - old) > precision * 0.01f ? HandleMath.Tidy(value, precision) : old;
        }

        private static Vector3 ToLocal(YaspConstraint constraint, Vector3 world)
        {
            Transform parent = constraint.Subject.parent;
            return parent != null ? parent.InverseTransformPoint(world) : world;
        }
    }
}
