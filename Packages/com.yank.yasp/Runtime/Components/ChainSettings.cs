using System;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>
    /// How a chain moves, without the bones it moves: the same settings can be used for many chains. Start from
    /// <see cref="Default"/> or <see cref="YaspChain.Capture"/>. Values outside of their range are moved into it.
    /// </summary>
    [Serializable]
    public struct ChainSettings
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

        [SerializeField, CurveRange(0f), Tooltip("Thickness of the bones for colliders, in meters")]
        private CurveValue radius;

        [SerializeField, CurveRange(0f), Tooltip("How much longer bones can get, as a multiple of their length. Only works with Stretch Response above 0")]
        private CurveValue stretchLimit;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much shorter bones can get, as a part of their length")]
        private CurveValue squashLimit;

        [SerializeField, CurveRange(0f, 1f), Tooltip("How much motion stretches and squashes bones. 0: only colliders do")]
        private CurveValue stretchResponse;

        [SerializeField, Range(0f, 1f), Tooltip("1: the held joint is always at the hand. 0: the bones only get there through Return and Sway (Inertia in Advanced).")]
        private float grabFollow;

        /// <summary>The settings of a new chain.</summary>
        public static ChainSettings Default => new ChainSettings
        {
            model = BehaviourModel.V1,
            returnStrength = CurveValue.WithFlatCurve(0.5f),
            sway = CurveValue.WithFlatCurve(0f),
            inertia = CurveValue.WithFlatCurve(0f),
            stiffness = CurveValue.WithFlatCurve(0f),
            gravity = CurveValue.WithFlatCurve(0f),
            gravityFalloff = CurveValue.WithFlatCurve(0f),
            steadiness = CurveValue.WithFlatCurve(0f),
            wind = CurveValue.WithFlatCurve(1f),
            angleLimitDegrees = CurveValue.WithFlatCurve(180f),
            sideAngleLimitDegrees = CurveValue.WithFlatCurve(180f),
            limitPitchDegrees = CurveValue.WithFlatCurve(0f),
            limitYawDegrees = CurveValue.WithFlatCurve(0f),
            limitRollDegrees = CurveValue.WithFlatCurve(0f),
            radius = CurveValue.WithFlatCurve(0f),
            stretchLimit = CurveValue.WithFlatCurve(0f),
            squashLimit = CurveValue.WithFlatCurve(0f),
            stretchResponse = CurveValue.WithFlatCurve(0f),
            grabFollow = 0.5f
        };

        /// <summary>The rules that turn these settings into motion.</summary>
        public BehaviourModel Model
        {
            readonly get => model;
            set => model = value;
        }

        /// <summary>Which of the settings below are used.</summary>
        public MotionMode MotionMode
        {
            readonly get => motionMode;
            set => motionMode = value;
        }

        /// <summary>How strongly bones return to their rest pose, from 0 to 1.</summary>
        public CurveValue ReturnStrength
        {
            readonly get => returnStrength;
            set => returnStrength.Assign(value, 0f, 1f);
        }

        /// <summary>How much bones swing back and forth on their way to the rest pose, from 0 to 1. Only for <see cref="MotionMode.Simple"/>.</summary>
        public CurveValue Sway
        {
            readonly get => sway;
            set => sway.Assign(value, 0f, 1f);
        }

        /// <summary>How much of their motion bones keep, from 0 to 1. Only for <see cref="MotionMode.Advanced"/>.</summary>
        public CurveValue Inertia
        {
            readonly get => inertia;
            set => inertia.Assign(value, 0f, 1f);
        }

        /// <summary>How much bones keep the direction they have, from 0 to 1. Only for <see cref="MotionMode.Advanced"/>.</summary>
        public CurveValue Stiffness
        {
            readonly get => stiffness;
            set => stiffness.Assign(value, 0f, 1f);
        }

        /// <summary>How far bones turn down in the world, as a part of the whole way. From -1, up, to 1, down. Needs some Return.</summary>
        public CurveValue Gravity
        {
            readonly get => gravity;
            set => gravity.Assign(value, -1f, 1f);
        }

        /// <summary>How much less gravity a bone gets in its rest pose, from 0 to 1. With 1 the rest pose has no gravity, or only a little if the scale is uneven.</summary>
        public CurveValue GravityFalloff
        {
            readonly get => gravityFalloff;
            set => gravityFalloff.Assign(value, 0f, 1f);
        }

        /// <summary>How much of the motion from outside the bones ignore, from 0 to 1.</summary>
        public CurveValue Steadiness
        {
            readonly get => steadiness;
            set => steadiness.Assign(value, 0f, 1f);
        }

        /// <summary>
        /// How much bones feel <see cref="YaspWind"/>, from 0 to 1. 1: as much as its strength says. Without any YASP Wind in the
        /// scene this makes no difference.
        /// </summary>
        public CurveValue Wind
        {
            readonly get => wind;
            set => wind.Assign(value, 0f, 1f);
        }

        /// <summary>The motion that <see cref="Steadiness"/> takes away.</summary>
        public SteadyMode SteadyMode
        {
            readonly get => steadyMode;
            set => steadyMode = value;
        }

        /// <summary>How far bones can turn.</summary>
        public LimitMode LimitMode
        {
            readonly get => limitMode;
            set => limitMode = value;
        }

        /// <summary>Largest angle from the middle of the limit, from 0 to 180 degrees.</summary>
        public CurveValue AngleLimitDegrees
        {
            readonly get => angleLimitDegrees;
            set => angleLimitDegrees.Assign(value, 0f, 180f);
        }

        /// <summary>Largest sideways angle from the middle of the limit, from 0 to 180 degrees. Only for <see cref="LimitMode.Polar"/>.</summary>
        public CurveValue SideAngleLimitDegrees
        {
            readonly get => sideAngleLimitDegrees;
            set => sideAngleLimitDegrees.Assign(value, 0f, 180f);
        }

        /// <summary>Turns the limit around the local X axis of the bone, from -180 to 180 degrees.</summary>
        public CurveValue LimitPitchDegrees
        {
            readonly get => limitPitchDegrees;
            set => limitPitchDegrees.Assign(value, -180f, 180f);
        }

        /// <summary>Turns the limit around the local Y axis of the bone, from -180 to 180 degrees.</summary>
        public CurveValue LimitYawDegrees
        {
            readonly get => limitYawDegrees;
            set => limitYawDegrees.Assign(value, -180f, 180f);
        }

        /// <summary>Turns the limit around the local Z axis of the bone, from -180 to 180 degrees.</summary>
        public CurveValue LimitRollDegrees
        {
            readonly get => limitRollDegrees;
            set => limitRollDegrees.Assign(value, -180f, 180f);
        }

        /// <summary>Thickness of the bones for colliders, in meters.</summary>
        public CurveValue Radius
        {
            readonly get => radius;
            set => radius.Assign(value, 0f);
        }

        /// <summary>How much longer bones can get, as a multiple of their length. 1: twice as long. Only works with <see cref="StretchResponse"/> above 0.</summary>
        public CurveValue StretchLimit
        {
            readonly get => stretchLimit;
            set => stretchLimit.Assign(value, 0f);
        }

        /// <summary>How much shorter bones can get, as a part of their length. From 0 to 1.</summary>
        public CurveValue SquashLimit
        {
            readonly get => squashLimit;
            set => squashLimit.Assign(value, 0f, 1f);
        }

        /// <summary>How much motion stretches and squashes bones, from 0 to 1. With 0 only colliders do.</summary>
        public CurveValue StretchResponse
        {
            readonly get => stretchResponse;
            set => stretchResponse.Assign(value, 0f, 1f);
        }

        /// <summary>
        /// How much of the way to a hand that holds the chain the bones go in every step, on top of what Return and the bouncing do. From 0 to 1.
        /// 1: the held joint is always at the hand, as far as the bones reach. 0: only Return and Sway or Inertia bring it there. Makes no
        /// difference while nothing holds the chain: see <see cref="YaspChain.CanBeGrabbed"/>.
        /// </summary>
        public float GrabFollow
        {
            readonly get => grabFollow;
            set => grabFollow = SettingRange.Limit(value, 0f, 1f);
        }

        // False if every joint has the same settings.
        internal readonly bool UseCurves =>
            returnStrength.UseCurve || sway.UseCurve || inertia.UseCurve || stiffness.UseCurve || gravity.UseCurve || gravityFalloff.UseCurve ||
            steadiness.UseCurve || wind.UseCurve || angleLimitDegrees.UseCurve || sideAngleLimitDegrees.UseCurve || limitPitchDegrees.UseCurve ||
            limitYawDegrees.UseCurve || limitRollDegrees.UseCurve || radius.UseCurve || stretchLimit.UseCurve || squashLimit.UseCurve ||
            stretchResponse.UseCurve;

        // Curves are copied, so the two stay independent. Assigning settings to themselves brings them into range.
        internal void Assign(in ChainSettings other)
        {
            Model = other.model;
            MotionMode = other.motionMode;
            ReturnStrength = other.returnStrength;
            Sway = other.sway;
            Inertia = other.inertia;
            Stiffness = other.stiffness;
            Gravity = other.gravity;
            GravityFalloff = other.gravityFalloff;
            Steadiness = other.steadiness;
            Wind = other.wind;
            SteadyMode = other.steadyMode;
            LimitMode = other.limitMode;
            AngleLimitDegrees = other.angleLimitDegrees;
            SideAngleLimitDegrees = other.sideAngleLimitDegrees;
            LimitPitchDegrees = other.limitPitchDegrees;
            LimitYawDegrees = other.limitYawDegrees;
            LimitRollDegrees = other.limitRollDegrees;
            Radius = other.radius;
            StretchLimit = other.stretchLimit;
            SquashLimit = other.squashLimit;
            StretchResponse = other.stretchResponse;
            GrabFollow = other.grabFollow;
        }

        internal readonly ChainSettings Copy()
        {
            ChainSettings copy = default;
            copy.Assign(this);
            return copy;
        }
    }
}
