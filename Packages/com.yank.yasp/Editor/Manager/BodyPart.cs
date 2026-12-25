using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The parts of the body that the Body tab gives a collider, from head to feet.
    internal enum BodyPart
    {
        Head,
        Chest,
        Hips,
        LeftUpperArm,
        RightUpperArm,
        LeftForearm,
        RightForearm,
        LeftHand,
        RightHand,
        LeftThigh,
        RightThigh,
        LeftCalf,
        RightCalf
    }

    // What a part is, without its side.
    internal enum PartKind
    {
        Head,
        Chest,
        Hips,
        UpperArm,
        Forearm,
        Hand,
        Thigh,
        Calf
    }

    internal enum Side
    {
        Middle,
        Left,
        Right
    }

    internal static class BodyParts
    {
        public const int Count = 13;

        public static readonly BodyPart[] All =
        {
            BodyPart.Head, BodyPart.Chest, BodyPart.Hips, BodyPart.LeftUpperArm, BodyPart.RightUpperArm, BodyPart.LeftForearm,
            BodyPart.RightForearm, BodyPart.LeftHand, BodyPart.RightHand, BodyPart.LeftThigh, BodyPart.RightThigh, BodyPart.LeftCalf,
            BodyPart.RightCalf
        };

        public static PartKind KindOf(BodyPart part)
        {
            switch (part)
            {
                case BodyPart.Head: return PartKind.Head;
                case BodyPart.Chest: return PartKind.Chest;
                case BodyPart.Hips: return PartKind.Hips;
                case BodyPart.LeftUpperArm:
                case BodyPart.RightUpperArm: return PartKind.UpperArm;
                case BodyPart.LeftForearm:
                case BodyPart.RightForearm: return PartKind.Forearm;
                case BodyPart.LeftHand:
                case BodyPart.RightHand: return PartKind.Hand;
                case BodyPart.LeftThigh:
                case BodyPart.RightThigh: return PartKind.Thigh;
                default: return PartKind.Calf;
            }
        }

        public static Side SideOf(BodyPart part) =>
            part <= BodyPart.Hips ? Side.Middle : ((int)part - (int)BodyPart.LeftUpperArm) % 2 == 0 ? Side.Left : Side.Right;

        public static BodyPart Of(PartKind kind, Side side)
        {
            switch (kind)
            {
                case PartKind.Head: return BodyPart.Head;
                case PartKind.Chest: return BodyPart.Chest;
                case PartKind.Hips: return BodyPart.Hips;
                default: return (BodyPart)((int)BodyPart.LeftUpperArm + ((int)kind - (int)PartKind.UpperArm) * 2 + (side == Side.Right ? 1 : 0));
            }
        }

        // The same part on the other side. Itself in the middle.
        public static BodyPart Opposite(BodyPart part)
        {
            Side side = SideOf(part);
            return side == Side.Middle ? part : Of(KindOf(part), side == Side.Left ? Side.Right : Side.Left);
        }

        // Hands and arms touch the hair and clothes of anyone, the rest only of its own character.
        public static bool IsGlobalByDefault(BodyPart part)
        {
            PartKind kind = KindOf(part);
            return kind == PartKind.UpperArm || kind == PartKind.Forearm || kind == PartKind.Hand;
        }

        // Arms and legs: a capsule from one joint to the next.
        public static bool IsLimb(PartKind kind) =>
            kind == PartKind.UpperArm || kind == PartKind.Forearm || kind == PartKind.Thigh || kind == PartKind.Calf;

        public static HumanBodyBones HumanBone(BodyPart part)
        {
            switch (part)
            {
                case BodyPart.Head: return HumanBodyBones.Head;
                case BodyPart.Chest: return HumanBodyBones.Chest;
                case BodyPart.Hips: return HumanBodyBones.Hips;
                case BodyPart.LeftUpperArm: return HumanBodyBones.LeftUpperArm;
                case BodyPart.RightUpperArm: return HumanBodyBones.RightUpperArm;
                case BodyPart.LeftForearm: return HumanBodyBones.LeftLowerArm;
                case BodyPart.RightForearm: return HumanBodyBones.RightLowerArm;
                case BodyPart.LeftHand: return HumanBodyBones.LeftHand;
                case BodyPart.RightHand: return HumanBodyBones.RightHand;
                case BodyPart.LeftThigh: return HumanBodyBones.LeftUpperLeg;
                case BodyPart.RightThigh: return HumanBodyBones.RightUpperLeg;
                case BodyPart.LeftCalf: return HumanBodyBones.LeftLowerLeg;
                default: return HumanBodyBones.RightLowerLeg;
            }
        }
    }
}
