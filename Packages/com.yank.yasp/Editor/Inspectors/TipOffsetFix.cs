using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // What the Set Tip Offset button of a hint does.
    internal static class TipOffsetFix
    {
        // Where the last bones of a chain probably end: they go on in the direction from their parents, for the same length. Branches
        // share one Tip Offset, so it is the average of theirs. False if nobody knows: they have no parent, are in the same place as it,
        // or go different ways.
        public static bool TryGuess(ChainShape shape, out Vector3 tip)
        {
            tip = Vector3.zero;
            float3 sum = float3.zero;
            float lengths = 0f;
            int count = 0;
            for (int i = 0; i < shape.Count; i++)
            {
                if (!shape.IsLast(i) || shape.Bone(i).parent == null) continue;
                // The preview can be moving the bone.
                LocalPose pose = CharacterPreview.instance.ReadOriginal(shape.Bone(i));
                float3 end = math.rotate(math.inverse(pose.Rotation), pose.Position) / pose.Scale;
                float length = math.length(end);
                if (!(length > 1e-5f && length < float.PositiveInfinity)) continue;
                sum += end;
                lengths += length;
                count++;
            }
            float average = math.length(sum) / count;
            if (count == 0 || average < lengths / count * 0.5f) return false;
            // About two digits. Adding zero turns -0 into 0.
            tip = HandleMath.Tidy(Vector3.zero, sum / count, average * 0.1f) + Vector3.zero;
            return true;
        }

        public static void Apply(YaspChain chain, Vector3 tip)
        {
            if (chain != null) YaspTool.Write(chain, "tipOffset", tip);
        }
    }
}
