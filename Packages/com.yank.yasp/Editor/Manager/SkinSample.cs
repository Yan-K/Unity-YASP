using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // How much a vertex follows a bone.
    internal readonly struct Influence
    {
        public readonly int Bone;
        public readonly float Weight;

        public Influence(int bone, float weight)
        {
            Bone = bone;
            Weight = weight;
        }
    }

    // The vertices of one skinned mesh and the bones they follow, as plain numbers.
    internal sealed class SkinSample
    {
        public string Name = "";

        // Some can be null.
        public Transform[] Bones = new Transform[0];

        // From the mesh to each bone, as the mesh was made. Null when the vertices are in the world, as the mesh is now.
        public float4x4[] BindPoses;

        public Vector3[] Vertices = new Vector3[0];

        // The influences of vertex i are FirstInfluence[i] to FirstInfluence[i + 1] - 1.
        public int[] FirstInfluence = { 0 };
        public Influence[] Influences = new Influence[0];

        // Faces have the most, so this tells the face apart from the hair.
        public int BlendShapeCount;

        // A mesh that the user chose to measure.
        public bool IsChosen;

        // Vertices in the world that don't say which bones they follow. Each one follows the closest of these lines, and those further
        // away than reach none.
        public static SkinSample FromWorld(string name, Vector3[] world, IReadOnlyList<(Transform Bone, Vector3 From, Vector3 To)> lines, float reach)
        {
            var bones = new List<Transform>();
            var lineBone = new int[lines.Count];
            for (int i = 0; i < lines.Count; i++)
            {
                lineBone[i] = bones.IndexOf(lines[i].Bone);
                if (lineBone[i] >= 0) continue;
                lineBone[i] = bones.Count;
                bones.Add(lines[i].Bone);
            }

            var kept = new List<Vector3>();
            var influences = new List<Influence>();
            foreach (Vector3 vertex in world)
            {
                int closest = -1;
                float best = reach * reach;
                for (int i = 0; i < lines.Count; i++)
                {
                    float distance = DistanceSquared(vertex, lines[i].From, lines[i].To);
                    if (distance >= best) continue;
                    best = distance;
                    closest = i;
                }
                if (closest < 0) continue;
                kept.Add(vertex);
                influences.Add(new Influence(lineBone[closest], 1f));
            }
            var first = new int[kept.Count + 1];
            for (int i = 0; i <= kept.Count; i++) first[i] = i;
            return new SkinSample { Name = name, Bones = bones.ToArray(), Vertices = kept.ToArray(), FirstInfluence = first, Influences = influences.ToArray() };
        }

        private static float DistanceSquared(Vector3 point, Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            float length = way.sqrMagnitude;
            float along = length > 0f ? Mathf.Clamp01(Vector3.Dot(point - from, way) / length) : 0f;
            return (point - (from + way * along)).sqrMagnitude;
        }
    }
}
