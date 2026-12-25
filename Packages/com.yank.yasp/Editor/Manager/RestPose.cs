using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Where bones are compared to each other as the character was made, which is the same on both sides. Comes from the meshes, and
    // only for bones that the same mesh knows.
    internal sealed class RestPose
    {
        // Rest places that differ more than this from the present ones are stale: someone moved or scaled the bones since.
        private const float kStale = 0.3f;

        private readonly List<(SkinSample Sample, Dictionary<Transform, int> Index)> _meshes = new List<(SkinSample, Dictionary<Transform, int>)>();

        public RestPose(IReadOnlyList<SkinSample> samples)
        {
            // The mesh that the user chose first.
            foreach (bool chosen in new[] { true, false })
                foreach (SkinSample sample in samples)
                {
                    if (sample.IsChosen != chosen || sample.BindPoses == null) continue;
                    var index = new Dictionary<Transform, int>();
                    for (int i = 0; i < sample.Bones.Length && i < sample.BindPoses.Length; i++)
                        if (sample.Bones[i] != null && !index.ContainsKey(sample.Bones[i])) index.Add(sample.Bones[i], i);
                    _meshes.Add((sample, index));
                }
        }

        // From one bone to another, as an offset in the world, with the first bone turned as it is now.
        public float3 Offset(Transform from, Transform to)
        {
            float3 now = to.position - from.position;
            foreach ((SkinSample sample, Dictionary<Transform, int> index) in _meshes)
            {
                if (!index.TryGetValue(from, out int a) || !index.TryGetValue(to, out int b)) continue;
                float3 local = math.mul(sample.BindPoses[a], math.inverse(sample.BindPoses[b])).c3.xyz;
                float3 rest = math.mul(PlacedFrame.Pose(from).Linear, local);
                float present = math.length(now), made = math.length(rest);
                if (present > 1e-6f && math.abs(made / present - 1f) < kStale) return rest;
                break;
            }
            return now;
        }
    }
}
