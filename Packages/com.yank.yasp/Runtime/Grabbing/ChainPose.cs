using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    /// <summary>
    /// The shape that the bones of a chain swing around after <see cref="ChainGrab.ReleaseAndPose"/>, from
    /// <see cref="YaspChain.CapturePose"/> for <see cref="YaspChain.ApplyPose"/>. Plain numbers, so it can be saved, or sent to other
    /// computers.
    /// </summary>
    [Serializable]
    public sealed class ChainPose
    {
        /// <summary>The posed bones. Those that aren't in here swing around their rest pose. Empty: nothing is posed.</summary>
        public List<BonePose> Bones = new List<BonePose>();
    }

    /// <summary>How one bone of a chain is posed.</summary>
    [Serializable]
    public struct BonePose
    {
        /// <summary>The place of the bone in the list of <see cref="YaspChain.GetBones"/>.</summary>
        public int Bone;

        /// <summary>
        /// How far the bone is turned away from the pose that it would swing around without a pose, in its own space. That is its rest pose,
        /// or with <see cref="YaspChain.BonesAreAnimated"/> the animated one.
        /// </summary>
        public Quaternion Rotation;
    }
}
