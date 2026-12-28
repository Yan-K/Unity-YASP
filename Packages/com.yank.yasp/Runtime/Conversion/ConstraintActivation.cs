using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // The rest pose and the offsets with which a constraint leaves its target where it is now. Uses the same math as the simulation.
    internal sealed class ConstraintActivation
    {
        public Vector3 RestPosition;
        public Vector3 RestDegrees;
        public Vector3 RestScale;
        public Vector3 PositionOffset;
        public Vector3 OffsetDegrees;
        public Vector3 ScaleOffset;

        // For every place in the list of the component. Places without an object have no offset.
        public (Vector3 Position, Vector3 Degrees)[] SourceOffsets;

        // Only reads the scene. Null if the constraint can't be simulated.
        public static ConstraintActivation Find(YaspConstraint constraint)
        {
            if (constraint.Subject == null) return null;
            SceneDescription scene = SceneDescriptionBuilder.Build(constraint.Subject.root, new YaspComponent[] { constraint });
            if (scene.Constraints.Count == 0) return null;

            // Offsets from before would only be in the way if there is nothing to follow. While no source has any weight, all of them count the
            // same, so that the target also stays in its place when an animation or a script raises the weights later.
            ConstraintDescription description = scene.Simulation.Constraints[0];
            description.Settings.Offset = LocalPose.Identity;
            bool hasWeight = description.Sources.Exists(source => source.Weight > 0f);
            for (int i = 0; i < description.Sources.Count; i++)
                description.Sources[i] = new SourceDescription(description.Sources[i].Node, hasWeight ? description.Sources[i].Weight : 1f);

            using var block = new SimBlock(scene.Simulation, constraint.Subject.position);
            for (int i = 0; i < scene.Nodes.Count; i++)
                if (scene.Simulation.Nodes[i].WorldInput) block.SetInputWorld(block.NodeIndex(i), PoseOf(scene.Nodes[i]));
            block.BakeConstraint(0);

            LocalPose rest = block.GetConstraintRest(0);
            LocalPose offset = block.GetConstraintOffset(0);
            var result = new ConstraintActivation
            {
                RestPosition = rest.Position,
                RestDegrees = Degrees(rest.Rotation),
                RestScale = rest.Scale,
                PositionOffset = offset.Position,
                OffsetDegrees = Degrees(offset.Rotation),
                ScaleOffset = offset.Scale,
                SourceOffsets = new (Vector3, Vector3)[constraint.SourceCount]
            };
            int[] items = scene.Constraints[0].SourceItems;
            for (int i = 0; i < items.Length; i++)
            {
                RigidTransform sourceOffset = block.GetSourceOffset(0, i);
                result.SourceOffsets[items[i]] = (sourceOffset.pos, Degrees(sourceOffset.rot));
            }
            return result;
        }

        internal static WorldPose PoseOf(Transform transform)
        {
            WorldPose pose = WorldPose.FromMatrix(transform.localToWorldMatrix, transform.rotation);
            float3 mirror = 1f;
            for (Transform t = transform; t != null; t = t.parent)
                mirror *= math.select(new float3(1f), new float3(-1f), (float3)t.localScale < 0f);
            pose.Mirror = mirror;
            return pose;
        }

        private static Vector3 Degrees(quaternion rotation) => math.degrees(ConstraintMath.ToEuler(rotation));
    }
}
