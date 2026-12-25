using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // A chain of a case, with the settings that it has now. Nodes are those of the case.
    internal sealed class CaseChain
    {
        public readonly ComponentData Component;
        public bool IsRunning = true;

        // Without tips. Every one comes after its parent.
        public int[] Joints = { };

        public int Model;
        public ChainSettings Settings = ChainSettings.Default;
        public BranchMode BranchMode;
        public float3 TipOffset;
        public int[] Ignored;
        public bool BonesAreAnimated;
        public bool ResetOnDisable;

        // Places in the components of the case.
        public List<Json> Colliders;

        public CaseChain(ComponentData component)
        {
            Component = component;
            Read(component.Params, true);
        }

        // True if that needs another simulation. As with ComponentChanges.References.
        public bool Apply(Json json)
        {
            Read(json, false);
            return new[] { "ignored", "branchMode", "tipOffset", "colliders" }.Any(name => json.Optional(name) != null);
        }

        // All: every field has to be there. Otherwise only those that change.
        private void Read(Json json, bool all)
        {
            ReadSettings(json, all);
            json.RejectOthers();
        }

        private void ReadSettings(Json json, bool all)
        {
            Json Field(string name) => all ? json[name] : json.Optional(name);
            CurveValue Value(string name, CurveValue now) => Field(name) is Json field ? ReadValue(field) : now;

            if (Field("model") is Json model) Model = model.Int;
            if (Field("ignored") is Json ignored) Ignored = ignored.Items.Select(node => node.Int).ToArray();
            if (Field("branchMode") is Json branchMode) BranchMode = ReadBranchMode(branchMode);
            if (Field("tipOffset") is Json tipOffset) TipOffset = tipOffset.Float3;
            if (Field("colliders") is Json colliders) Colliders = colliders.Items;
            if (Field("followAnimation") is Json follow) BonesAreAnimated = follow.Bool;
            if (Field("resetOnDisable") is Json reset) ResetOnDisable = reset.Bool;

            // One setting there, and two here.
            CurveValue bounce = Settings.MotionMode == MotionMode.Advanced ? Settings.Inertia : Settings.Sway;
            if (Field("motionMode") is Json motionMode) Settings.MotionMode = motionMode.OneOf<MotionMode>();
            bounce = Value("bounce", bounce);
            if (Settings.MotionMode == MotionMode.Advanced) Settings.Inertia = bounce;
            else Settings.Sway = bounce;

            Settings.ReturnStrength = Value("restore", Settings.ReturnStrength);
            Settings.Stiffness = Value("stiffness", Settings.Stiffness);
            Settings.Gravity = Value("gravity", Settings.Gravity);
            Settings.GravityFalloff = Value("gravityFade", Settings.GravityFalloff);
            Settings.Steadiness = Value("carry", Settings.Steadiness);
            if (Field("carryMode") is Json carryMode) Settings.SteadyMode = carryMode.OneOf<CarryMode>() == CarryMode.World ? SteadyMode.Locomotion : SteadyMode.All;
            if (Field("limitShape") is Json limitShape) Settings.LimitMode = limitShape.OneOf<LimitMode>();
            Settings.AngleLimitDegrees = Value("limitPitchDegrees", Settings.AngleLimitDegrees);
            Settings.SideAngleLimitDegrees = Value("limitYawDegrees", Settings.SideAngleLimitDegrees);
            Settings.LimitPitchDegrees = Value("limitTiltPitchDegrees", Settings.LimitPitchDegrees);
            Settings.LimitYawDegrees = Value("limitTiltYawDegrees", Settings.LimitYawDegrees);
            Settings.LimitRollDegrees = Value("limitTiltRollDegrees", Settings.LimitRollDegrees);
            Settings.Radius = Value("radiusMeters", Settings.Radius);
            Settings.StretchLimit = Value("stretchMax", Settings.StretchLimit);
            Settings.SquashLimit = Value("squishMax", Settings.SquashLimit);
            Settings.StretchResponse = Value("stretchFromMotion", Settings.StretchResponse);
        }

        private static CurveValue ReadValue(Json json)
        {
            var value = (float)json["value"].Number;
            bool useCurve = json["useCurve"].Bool;
            Json curve = json.Optional("curve");
            json.RejectOthers();
            if (!useCurve) return value;
            if (curve == null || curve.Items.Count == 0) throw json.Error("has no curve");
            return new CurveValue(value, new AnimationCurve(curve.Items.Select(ReadKey).ToArray()));
        }

        private static Keyframe ReadKey(Json json)
        {
            float[] numbers = json.Items.Select(number => (float)number.Number).ToArray();
            if (numbers.Length != 4) throw json.Error("expected 4 numbers");
            return new Keyframe(numbers[0], numbers[1], numbers[2], numbers[3]);
        }

        private static BranchMode ReadBranchMode(Json json)
        {
            switch (json.OneOf<CaseBranchMode>())
            {
                case CaseBranchMode.First: return BranchMode.FirstChild;
                case CaseBranchMode.Average: return BranchMode.Average;
                default: return BranchMode.Still;
            }
        }

        // The names in the data set.
        private enum CaseBranchMode { Skip, First, Average }

        private enum CarryMode { All, World }
    }
}
