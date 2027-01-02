using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    internal static class ScenePose
    {
        // Where an object is in the world, for SimBlock.SetInputWorld. Mirror is exact, as it comes from every object above, and not only from
        // the matrix. ReadTransformsJob and TakeInputJob do the same for many objects.
        public static WorldPose World(Transform transform)
        {
            WorldPose pose = WorldPose.FromMatrix(transform.localToWorldMatrix, transform.rotation);
            pose.Mirror = 1f;
            for (Transform t = transform; t != null; t = t.parent) pose.Mirror *= MirrorOf(t.localScale);
            return pose;
        }

        // The part of WorldPose.Mirror that comes from the object itself.
        public static float3 MirrorOf(float3 localScale) => math.select(new float3(1f), new float3(-1f), localScale < 0f);
    }
}
