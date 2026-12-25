using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Turns the settings of a chain into the numbers that the simulation runs with. Curves are only looked up here, on the main thread.
    internal static class ChainMotionReader
    {
        // CurvePositions: see ChainLink. Into can be used again, so that reading animated settings every frame allocates nothing.
        // A curve can't take a value out of the range of its setting.
        public static void Read(in ChainSettings settings, bool bonesAreAnimated, CurvePosition[] curvePositions, ChainMotion into)
        {
            into.Advanced = settings.MotionMode == MotionMode.Advanced;
            into.BonesAreAnimated = bonesAreAnimated;
            into.OnlyLocomotion = settings.SteadyMode == SteadyMode.Locomotion;
            into.GrabFollow = SettingRange.Limit(settings.GrabFollow, 0f, 1f);
            if (into.Joints.Length != curvePositions.Length) into.Joints = new JointSettings[curvePositions.Length];

            CurveValue bounce = into.Advanced ? settings.Inertia : settings.Sway;
            LimitKind limit = LimitKindOf(settings.LimitMode);
            bool useCurves = settings.UseCurves;
            for (int i = 0; i < curvePositions.Length; i++)
            {
                if (i > 0 && !useCurves)
                {
                    into.Joints[i] = into.Joints[0];
                    continue;
                }
                float position = curvePositions[i].Bone;
                into.Joints[i] = new JointSettings
                {
                    ReturnStrength = Mathf.Clamp01(settings.ReturnStrength.Evaluate(position)),
                    Bounce = Mathf.Clamp01(bounce.Evaluate(position)),
                    Stiffness = Mathf.Clamp01(settings.Stiffness.Evaluate(position)),
                    Gravity = Mathf.Clamp(settings.Gravity.Evaluate(position), -1f, 1f),
                    GravityFalloff = Mathf.Clamp01(settings.GravityFalloff.Evaluate(position)),
                    Steadiness = Mathf.Clamp01(settings.Steadiness.Evaluate(position)),
                    Wind = Mathf.Clamp01(settings.Wind.Evaluate(position)),
                    StretchLimit = Mathf.Max(0f, settings.StretchLimit.Evaluate(position)),
                    SquashLimit = Mathf.Clamp01(settings.SquashLimit.Evaluate(position)),
                    StretchResponse = Mathf.Clamp01(settings.StretchResponse.Evaluate(position)),
                    StartRadius = Mathf.Max(0f, settings.Radius.Evaluate(curvePositions[i].Joint)),
                    EndRadius = Mathf.Max(0f, settings.Radius.Evaluate(curvePositions[i].EndOfBone)),
                    Limit = limit == LimitKind.None ? default : ReadLimit(settings, limit, position)
                };
            }
        }

        private static LimitSettings ReadLimit(in ChainSettings settings, LimitKind kind, float position)
        {
            var tilt = new float3(settings.LimitPitchDegrees.Evaluate(position), settings.LimitYawDegrees.Evaluate(position), settings.LimitRollDegrees.Evaluate(position));
            return LimitSettings.FromDegrees(kind, Mathf.Clamp(settings.AngleLimitDegrees.Evaluate(position), 0f, 180f),
                Mathf.Clamp(settings.SideAngleLimitDegrees.Evaluate(position), 0f, 180f), math.clamp(tilt, -180f, 180f));
        }

        private static LimitKind LimitKindOf(LimitMode mode)
        {
            switch (mode)
            {
                case LimitMode.Cone: return LimitKind.Cone;
                case LimitMode.Hinge: return LimitKind.Hinge;
                case LimitMode.Polar: return LimitKind.Polar;
                default: return LimitKind.None;
            }
        }
    }
}
