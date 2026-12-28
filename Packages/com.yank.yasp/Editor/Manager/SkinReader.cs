using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Reads the skinned meshes of a character for BodyMeasure. With Read/Write: the vertices as the mesh was made, with their weights
    // and with the blendshapes as they are set now. Without it: the mesh as it is shown now, which has no weights, so each vertex goes
    // to the closest bone.
    internal static class SkinReader
    {
        // The ones that Read reads: all below the root object, and the one that the user chose, wherever it is.
        public static List<SkinnedMeshRenderer> Skins(Transform root, SkinnedMeshRenderer chosen)
        {
            var skins = new List<SkinnedMeshRenderer>();
            if (root == null) return skins;
            root.GetComponentsInChildren(true, skins);
            if (chosen != null && !skins.Contains(chosen)) skins.Add(chosen);
            return skins;
        }

        public static List<(SkinnedMeshRenderer Renderer, SkinSample Sample)> Read(BodyBones bones, SkinnedMeshRenderer chosen)
        {
            var samples = new List<(SkinnedMeshRenderer, SkinSample)>();
            List<(Transform, Vector3, Vector3)> lines = null;
            foreach (SkinnedMeshRenderer skin in Skins(bones.Root, chosen))
            {
                Mesh mesh = skin.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0) continue;
                SkinSample sample = mesh.isReadable ? Weighted(skin, mesh) : null;
                sample ??= Baked(skin, lines ??= BodyMeasure.Lines(bones), BodyMeasure.ReachOf(bones));
                sample.IsChosen = skin == chosen;
                sample.BlendShapeCount = mesh.blendShapeCount;
                samples.Add((skin, sample));
            }
            return samples;
        }

        // Null when the mesh has no weights.
        private static SkinSample Weighted(SkinnedMeshRenderer skin, Mesh mesh)
        {
            Transform[] bones = skin.bones;
            Matrix4x4[] binds = mesh.bindposes;
            NativeArray<byte> counts = mesh.GetBonesPerVertex();
            NativeArray<BoneWeight1> weights = mesh.GetAllBoneWeights();
            if (bones.Length == 0 || binds.Length == 0 || counts.Length != mesh.vertexCount) return null;

            Vector3[] vertices = mesh.vertices;
            AddBlendShapes(skin, mesh, vertices);
            var first = new int[vertices.Length + 1];
            var influences = new Influence[weights.Length];
            for (int v = 0; v < counts.Length; v++) first[v + 1] = first[v] + counts[v];
            for (int i = 0; i < weights.Length; i++) influences[i] = new Influence(weights[i].boneIndex, weights[i].weight);
            var poses = new float4x4[binds.Length];
            for (int i = 0; i < binds.Length; i++) poses[i] = binds[i];
            return new SkinSample { Name = skin.name, Bones = bones, BindPoses = poses, Vertices = vertices, FirstInfluence = first, Influences = influences };
        }

        // As Unity shows them: between the two frames around the weight, or further along the last one.
        private static void AddBlendShapes(SkinnedMeshRenderer skin, Mesh mesh, Vector3[] vertices)
        {
            int count = vertices.Length;
            Vector3[] a = null, b = null, normals = null, tangents = null;
            for (int shape = 0; shape < mesh.blendShapeCount; shape++)
            {
                float weight = skin.GetBlendShapeWeight(shape);
                int frames = mesh.GetBlendShapeFrameCount(shape);
                if (weight == 0f || frames == 0) continue;
                a ??= new Vector3[count];
                b ??= new Vector3[count];
                normals ??= new Vector3[count];
                tangents ??= new Vector3[count];

                int upper = 0;
                while (upper < frames - 1 && mesh.GetBlendShapeFrameWeight(shape, upper) < weight) upper++;
                float upperWeight = mesh.GetBlendShapeFrameWeight(shape, upper);
                mesh.GetBlendShapeFrameVertices(shape, upper, b, normals, tangents);
                if (upper == 0 || weight > upperWeight)
                {
                    float part = upperWeight != 0f ? weight / upperWeight : 0f;
                    for (int v = 0; v < count; v++) vertices[v] += b[v] * part;
                    continue;
                }
                float lowerWeight = mesh.GetBlendShapeFrameWeight(shape, upper - 1);
                mesh.GetBlendShapeFrameVertices(shape, upper - 1, a, normals, tangents);
                float between = upperWeight > lowerWeight ? (weight - lowerWeight) / (upperWeight - lowerWeight) : 1f;
                for (int v = 0; v < count; v++) vertices[v] += Vector3.LerpUnclamped(a[v], b[v], between);
            }
        }

        private static SkinSample Baked(SkinnedMeshRenderer skin, List<(Transform, Vector3, Vector3)> lines, float reach)
        {
            var baked = new Mesh();
            try
            {
                // With the scale of the renderer, so that its matrix puts the vertices into the world.
                skin.BakeMesh(baked, true);
                Vector3[] vertices = baked.vertices;
                Matrix4x4 toWorld = skin.transform.localToWorldMatrix;
                for (int v = 0; v < vertices.Length; v++) vertices[v] = toWorld.MultiplyPoint3x4(vertices[v]);
                return SkinSample.FromWorld(skin.name, vertices, lines, reach);
            }
            finally
            {
                Object.DestroyImmediate(baked);
            }
        }
    }
}
