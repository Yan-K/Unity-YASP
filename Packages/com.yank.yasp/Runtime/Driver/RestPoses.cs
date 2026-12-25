using System.Collections.Generic;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // The local poses that chains swing around. Each one is kept for as long as a component needs it.
    internal sealed class RestPoses
    {
        private readonly Dictionary<Transform, LocalPose> _poses = new Dictionary<Transform, LocalPose>();
        private readonly Dictionary<Transform, int> _users = new Dictionary<Transform, int>();

        public IReadOnlyDictionary<Transform, LocalPose> All => _poses;

        // Objects that aren't known yet are in their rest pose now.
        public void Keep(Member member, List<Transform> bones)
        {
            // Before the old ones are let go, as many are in both lists.
            foreach (Transform bone in bones)
            {
                if (_users.TryGetValue(bone, out int users)) _users[bone] = users + 1;
                else
                {
                    _users.Add(bone, 1);
                    _poses.Add(bone, TransformLink.ReadLocal(bone));
                }
            }
            Release(member);
            member.Bones = bones;
        }

        // The pose that the bone has now. Only for bones that are kept. False if it can't be used.
        public bool Take(Transform bone, out LocalPose pose)
        {
            pose = TransformLink.ReadLocal(bone);
            if (!pose.IsFinite) return false;
            _poses[bone] = pose;
            return true;
        }

        // Another pose for a bone that is kept.
        public void Set(Transform bone, in LocalPose pose)
        {
            if (_poses.ContainsKey(bone)) _poses[bone] = pose;
        }

        public void Release(Member member)
        {
            foreach (Transform bone in member.Bones)
            {
                int users = _users[bone] - 1;
                if (users > 0)
                {
                    _users[bone] = users;
                    continue;
                }
                _users.Remove(bone);
                _poses.Remove(bone);
            }
            member.Bones = new List<Transform>();
        }
    }
}
