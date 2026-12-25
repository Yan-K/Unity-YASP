using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Whether a constraint still needs Activate or Zero Offsets.
    internal static class ActivationCheck
    {
        // Less than this can't be seen, and rounding alone can be as much: meters, degrees and parts of the scale.
        private const float kMeters = 1e-4f;
        private const float kDegrees = 0.1f;
        private const float kScale = 1e-3f;

        // The objects that it follows.
        public static IEnumerable<Transform> SourcesOf(YaspConstraint constraint) =>
            Enumerable.Range(0, constraint.SourceCount).Select(i => constraint.GetSource(i).Transform).Where(source => source != null);

        // Whether one of the buttons was clicked for the object that moves and the sources, in any order, that there are now. Without any
        // source it was too early. Compared instead of remembered as yes or no, so that it is also right after undo, Revert, pasting the
        // component somewhere else and changes by scripts.
        public static bool IsActivated(YaspConstraint constraint)
        {
            if (constraint.ActivatedObjects.Count == 0 || constraint.ActivatedObjects[0] != constraint.Subject) return false;
            List<Transform> activated = constraint.ActivatedObjects.Skip(1).Where(source => source != null).ToList();
            Transform[] sources = SourcesOf(constraint).ToArray();
            return sources.Length > 0 && sources.All(activated.Remove) && activated.Count == 0;
        }

        // Whether it follows something although nobody has said from where: neither with one of the buttons nor with an offset.
        public static bool IsUndecided(YaspConstraint constraint)
        {
            if (!constraint.enabled || !constraint.Active || constraint.HoldInWorld || constraint.ReadWeight() == 0f || IsActivated(constraint)) return false;
            bool follows = false;
            for (int i = 0; i < constraint.SourceCount; i++)
            {
                ConstraintSource source = constraint.ReadSource(i);
                if (source.Transform == null) continue;
                follows |= source.Weight > 0f;
                if (constraint is YaspParentConstraint && (source.PositionOffset != Vector3.zero || source.RotationOffsetDegrees != Vector3.zero)) return false;
            }
            return follows && ConstraintSettingsReader.Read(constraint).Offset.Equals(LocalPose.Identity);
        }

        // Whether the object would leave its place at the start: the first frame of this constraint alone, with all of the way at once.
        // The poses of the scene have to be those without the preview.
        public static bool Jumps(YaspConstraint constraint)
        {
            Transform moved = constraint.Subject;
            SceneDescription scene = SceneDescriptionBuilder.Build(moved.root, new YaspComponent[] { constraint });
            if (scene.Constraints.Count == 0) return false;
            ConstraintDescription description = scene.Simulation.Constraints[0];
            description.Settings.SmoothingSeconds = 0f;
            // Nothing in a file runs, but it will.
            description.Active = true;

            using var block = new SimBlock(scene.Simulation, moved.position);
            for (int i = 0; i < scene.Nodes.Count; i++)
                if (scene.Simulation.Nodes[i].WorldInput) block.SetInputWorld(block.NodeIndex(i), ConstraintActivation.PoseOf(scene.Nodes[i]));
            block.Run(0.02f);

            int node = block.NodeIndex(description.Target);
            LocalPose pose = block.GetOutputLocal(node);
            // The sine of half of the angle between them.
            float turn = math.length(math.mul(math.conjugate(moved.localRotation), pose.Rotation).value.xyz);
            return math.distance(block.GetOutputWorld(node).Position, moved.position) > kMeters || turn > math.sin(math.radians(kDegrees / 2f)) ||
                math.cmax(math.abs(pose.Scale - (float3)moved.localScale)) > kScale;
        }
    }
}
