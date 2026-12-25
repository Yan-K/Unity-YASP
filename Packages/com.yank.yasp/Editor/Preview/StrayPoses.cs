using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Poses of the preview that Unity may still bring back after it has stopped: undo does with objects that were deleted or moved to
    // another parent. They are replaced with the original ones as soon as they come back.
    internal sealed class StrayPoses
    {
        private readonly Dictionary<Transform, (LocalPose Original, LocalPose Shown)> _poses =
            new Dictionary<Transform, (LocalPose, LocalPose)>();

        public int Count => _poses.Count;

        // An object that was deleted or got another parent.
        public void Add(Transform obj, in LocalPose original, in LocalPose shown)
        {
            // It comes back as it was.
            if (original.Equals(shown)) return;
            if (_poses.Count == 0) Undo.undoRedoPerformed += Fix;
            _poses[obj] = (original, shown);
        }

        public void Clear()
        {
            _poses.Clear();
            Undo.undoRedoPerformed -= Fix;
        }

        // Undo makes a new object that only counts as equal to the deleted one, so it has to be searched for.
        public void Fix()
        {
            if (_poses.Count == 0) return;
            foreach (Transform obj in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (!_poses.TryGetValue(obj, out (LocalPose Original, LocalPose Shown) pose)) continue;
                if (PreviewPoses.Replace(obj, pose.Shown, pose.Original)) _poses.Remove(obj);
            }
            if (_poses.Count == 0) Clear();
        }
    }
}
