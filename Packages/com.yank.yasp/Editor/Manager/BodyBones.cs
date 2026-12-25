using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Other bones that tell where a part ends or which way it faces. Never get a collider.
    internal enum Landmark
    {
        Neck,
        LeftFoot,
        RightFoot,
        LeftFinger,
        RightFinger
    }

    // The bones of a character that the parts of the body go on: from the Avatar of a Humanoid, from the names of the bones, and
    // what the user chose, which always wins. Any of them can be missing.
    internal sealed class BodyBones
    {
        private const int kLandmarks = 5;

        private readonly Transform[] _parts = new Transform[BodyParts.Count];
        private readonly Transform[] _landmarks = new Transform[kLandmarks];

        public Transform Root { get; private set; }

        public bool IsHumanoid { get; private set; }

        public Transform this[BodyPart part]
        {
            get => _parts[(int)part];
            set => _parts[(int)part] = value;
        }

        public Transform this[Landmark landmark]
        {
            get => _landmarks[(int)landmark];
            set => _landmarks[(int)landmark] = value;
        }

        // chosen: one for each part, null where the user didn't choose.
        public static BodyBones Find(Transform root, bool guess, IReadOnlyList<Transform> chosen = null)
        {
            var bones = new BodyBones { Root = root };
            if (root == null) return bones;
            Animator humanoid = FindHumanoid(root);
            if (humanoid != null)
            {
                bones.IsHumanoid = true;
                foreach (BodyPart part in BodyParts.All) bones[part] = humanoid.GetBoneTransform(BodyParts.HumanBone(part));
                // Only Spine is sure to be there.
                if (bones[BodyPart.Chest] == null) bones[BodyPart.Chest] = humanoid.GetBoneTransform(HumanBodyBones.Spine);
                bones[Landmark.Neck] = humanoid.GetBoneTransform(HumanBodyBones.Neck);
                bones[Landmark.LeftFoot] = humanoid.GetBoneTransform(HumanBodyBones.LeftFoot);
                bones[Landmark.RightFoot] = humanoid.GetBoneTransform(HumanBodyBones.RightFoot);
                bones[Landmark.LeftFinger] = humanoid.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                bones[Landmark.RightFinger] = humanoid.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            }
            if (guess) BoneNames.Fill(bones, root);
            if (chosen != null)
                for (int i = 0; i < BodyParts.Count && i < chosen.Count; i++)
                    if (chosen[i] != null) bones._parts[i] = chosen[i];
            bones.CheckLandmarks();
            return bones;
        }

        // Where a part ends: the next part of the arm or leg, the foot, or the middle finger. Null when nothing comes after it.
        public Transform EndOf(BodyPart part)
        {
            Transform bone = this[part];
            if (bone == null) return null;
            Side side = BodyParts.SideOf(part);
            switch (BodyParts.KindOf(part))
            {
                case PartKind.UpperArm: return Below(bone, this[BodyParts.Of(PartKind.Forearm, side)]) ?? FarthestChild(bone);
                case PartKind.Forearm: return Below(bone, this[BodyParts.Of(PartKind.Hand, side)]) ?? FarthestChild(bone);
                case PartKind.Thigh: return Below(bone, this[BodyParts.Of(PartKind.Calf, side)]) ?? FarthestChild(bone);
                case PartKind.Calf: return this[side == Side.Left ? Landmark.LeftFoot : Landmark.RightFoot] ?? FarthestChild(bone);
                case PartKind.Hand: return this[side == Side.Left ? Landmark.LeftFinger : Landmark.RightFinger];
                default: return null;
            }
        }

        private static Animator FindHumanoid(Transform root)
        {
            foreach (Animator animator in root.GetComponentsInChildren<Animator>(true))
                if (animator.isHuman) return animator;
            return null;
        }

        // Bones that don't belong where they are are left out, so that other ones take their place.
        private void CheckLandmarks()
        {
            Transform head = this[BodyPart.Head], chest = this[BodyPart.Chest];
            Transform neck = this[Landmark.Neck];
            if (neck == null || (chest != null && Below(chest, neck) == null) || (head != null && !head.IsChildOf(neck)))
            {
                Transform above = head != null ? head.parent : null;
                neck = above != null && (chest == null || Below(chest, above) != null) ? above : head;
            }
            this[Landmark.Neck] = neck;
            this[Landmark.LeftFoot] = Below(this[BodyPart.LeftCalf], this[Landmark.LeftFoot]);
            this[Landmark.RightFoot] = Below(this[BodyPart.RightCalf], this[Landmark.RightFoot]);
            this[Landmark.LeftFinger] = Below(this[BodyPart.LeftHand], this[Landmark.LeftFinger]);
            this[Landmark.RightFinger] = Below(this[BodyPart.RightHand], this[Landmark.RightFinger]);
        }

        // The bone, if it hangs from the other one.
        private static Transform Below(Transform above, Transform bone) =>
            above != null && bone != null && bone != above && bone.IsChildOf(above) ? bone : null;

        private static Transform FarthestChild(Transform bone)
        {
            Transform farthest = null;
            float most = 1e-6f;
            for (int i = 0; i < bone.childCount; i++)
            {
                Transform child = bone.GetChild(i);
                float distance = (child.position - bone.position).magnitude;
                if (distance <= most) continue;
                most = distance;
                farthest = child;
            }
            return farthest;
        }
    }
}
