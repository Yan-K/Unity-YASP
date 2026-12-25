using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // The settings of a constraint as they are in its fields, for all six kinds, without the weight and the sources. Animations change them
    // without telling anyone. Comparing these in every frame takes less time than working out what the simulation needs.
    internal struct ConstraintFields
    {
        public ConstraintKind Kind;
        public bool InLocalSpace;
        public bool HoldInWorld;
        public bool RebakeOnRelease;
        public bool ObjectIsAnimated;
        public bool UseUpObject;
        public AxisMask PositionAxes;
        public AxisMask RotationAxes;
        public AxisMask ScaleAxes;
        public AimUpMode UpMode;
        public float SmoothingSeconds;
        public float RollDegrees;
        public Vector3 RestPosition;
        public Vector3 RestRotationDegrees;
        public Vector3 RestScale;
        public Vector3 PositionOffset;
        public Vector3 RotationOffsetDegrees;
        public Vector3 ScaleOffset;
        public Vector3 AimAxis;
        public Vector3 UpAxis;
        public Vector3 UpVector;
    }
}
