using System;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    // What a preset saves: the settings of a chain without Radius, as the bones of another character have another thickness. The
    // fields have the names, ranges and tooltips of those in ChainSettings, so the Inspector shows them the same way.
    [Serializable]
    internal struct PresetSettings
    {
        [SerializeField, NotKeyable, Tooltip("Rules that turn these settings into motion")]
        private BehaviourModel model;

        [SerializeField, NotKeyable, Tooltip("Simple: Sway. Advanced: Inertia and Stiffness")]
        private MotionMode motionMode;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How strongly bones return to their rest pose")]
        private CurveValue returnStrength;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much bones swing back and forth on their way to the rest pose")]
        private CurveValue sway;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much of their motion bones keep")]
        private CurveValue inertia;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much bones keep the direction they have")]
        private CurveValue stiffness;

        [SerializeField, CurveRange(-1f, 1f), Tooltip("How far bones turn down in the world, as a part of the whole way. Negative: up")]
        private CurveValue gravity;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much less gravity a bone gets in its rest pose. 1: none")]
        private CurveValue gravityFalloff;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much of the motion from outside the bones ignore")]
        private CurveValue steadiness;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much bones feel YASP Winds")]
        private CurveValue wind;

        [SerializeField, NotKeyable, Tooltip("The motion that Steadiness takes away")]
        private SteadyMode steadyMode;

        [SerializeField, NotKeyable, Tooltip("How far bones can turn")]
        private LimitMode limitMode;

        [SerializeField, CurveRange(0f, 180f), Tooltip("Largest angle from the middle of the limit")]
        private CurveValue angleLimitDegrees;

        [SerializeField, CurveRange(0f, 180f), Tooltip("Largest sideways angle from the middle of the limit. Polar only")]
        private CurveValue sideAngleLimitDegrees;

        [SerializeField, CurveRange(-180f, 180f), Tooltip("Turns the limit around the local X axis of the bone")]
        private CurveValue limitPitchDegrees;

        [SerializeField, CurveRange(-180f, 180f), Tooltip("Turns the limit around the local Y axis of the bone")]
        private CurveValue limitYawDegrees;

        [SerializeField, CurveRange(-180f, 180f), Tooltip("Turns the limit around the local Z axis of the bone")]
        private CurveValue limitRollDegrees;

        [SerializeField, CurveRange(0f), Tooltip("How much longer bones can get, as a multiple of their length. Only works with Stretch Response above 0")]
        private CurveValue stretchLimit;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much shorter bones can get, as a part of their length")]
        private CurveValue squashLimit;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much motion stretches and squashes bones. 0: only colliders do")]
        private CurveValue stretchResponse;

        [SerializeField, Range(0f, 1f), Tooltip("1: the held joint is always at the hand. 0: the bones only get there through Return and Sway (Inertia in Advanced).")]
        private float grabFollow;

        // With curves of its own, so the two stay independent.
        public static PresetSettings From(in ChainSettings settings)
        {
            ChainSettings copy = settings.Copy();
            return new PresetSettings
            {
                model = copy.Model,
                motionMode = copy.MotionMode,
                returnStrength = copy.ReturnStrength,
                sway = copy.Sway,
                inertia = copy.Inertia,
                stiffness = copy.Stiffness,
                gravity = copy.Gravity,
                gravityFalloff = copy.GravityFalloff,
                steadiness = copy.Steadiness,
                wind = copy.Wind,
                steadyMode = copy.SteadyMode,
                limitMode = copy.LimitMode,
                angleLimitDegrees = copy.AngleLimitDegrees,
                sideAngleLimitDegrees = copy.SideAngleLimitDegrees,
                limitPitchDegrees = copy.LimitPitchDegrees,
                limitYawDegrees = copy.LimitYawDegrees,
                limitRollDegrees = copy.LimitRollDegrees,
                stretchLimit = copy.StretchLimit,
                squashLimit = copy.SquashLimit,
                stretchResponse = copy.StretchResponse,
                grabFollow = copy.GrabFollow
            };
        }

        // A copy of the settings with these instead, and the Radius they have. The setters copy the curves and bring the values into range.
        public readonly ChainSettings ApplyTo(in ChainSettings settings)
        {
            ChainSettings applied = settings.Copy();
            applied.Model = model;
            applied.MotionMode = motionMode;
            applied.ReturnStrength = returnStrength;
            applied.Sway = sway;
            applied.Inertia = inertia;
            applied.Stiffness = stiffness;
            applied.Gravity = gravity;
            applied.GravityFalloff = gravityFalloff;
            applied.Steadiness = steadiness;
            applied.Wind = wind;
            applied.SteadyMode = steadyMode;
            applied.LimitMode = limitMode;
            applied.AngleLimitDegrees = angleLimitDegrees;
            applied.SideAngleLimitDegrees = sideAngleLimitDegrees;
            applied.LimitPitchDegrees = limitPitchDegrees;
            applied.LimitYawDegrees = limitYawDegrees;
            applied.LimitRollDegrees = limitRollDegrees;
            applied.StretchLimit = stretchLimit;
            applied.SquashLimit = squashLimit;
            applied.StretchResponse = stretchResponse;
            applied.GrabFollow = grabFollow;
            return applied;
        }
    }
}
