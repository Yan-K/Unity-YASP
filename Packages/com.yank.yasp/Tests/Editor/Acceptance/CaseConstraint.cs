using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // A constraint of a case, with the settings that it has now. Nodes are those of the case.
    internal sealed class CaseConstraint
    {
        public readonly ComponentData Component;
        public readonly ConstraintKind Kind;
        public bool IsRunning;

        public bool Active = true;
        public float Weight = 1f;
        public int UpNode = -1;
        public ConstraintSettings Settings = ConstraintSettings.Default;

        // Also places without an object, with node -1.
        public SourceDescription[] Sources;

        public CaseConstraint(ComponentData component)
        {
            Component = component;
            Kind = KindOf(component);
            Read(component.Params, true);
        }

        public static bool Is(ComponentData component) => component.Type.EndsWith("Constraint", System.StringComparison.Ordinal);

        // Returns whether it follows other nodes now.
        public bool Change(Json json)
        {
            int upNode = UpNode;
            int[] nodes = Sources.Select(source => source.Node).ToArray();
            Read(json, false);
            return UpNode != upNode || !Sources.Select(source => source.Node).SequenceEqual(nodes);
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
            ref ConstraintSettings settings = ref Settings;

            if (Field("active") is Json active) Active = active.Bool;
            if (Field("weight") is Json weight) Weight = (float)weight.Number;
            if (Field("space") is Json space) Set(ref settings, ConstraintOptions.LocalSpace, space.OneOf<Space>() == Space.Local);
            if (Field("smoothingSeconds") is Json smoothing) settings.SmoothingSeconds = (float)smoothing.Number;
            if (Field("holdInWorld") is Json hold) Set(ref settings, ConstraintOptions.HoldInWorld, hold.Bool);
            if (Field("rebakeOnRelease") is Json rebake) Set(ref settings, ConstraintOptions.RebakeOnRelease, rebake.Bool);
            // Not every kind has one.
            if (json.Optional("upNode") is Json upNode) UpNode = upNode.Int;
            if (Field("sources") is Json sources) Sources = sources.Items.Select(source => ReadSource(source, Kind)).ToArray();

            ConstraintKind kind = Kind;
            if (kind == ConstraintKind.Position || kind == ConstraintKind.Parent)
            {
                if (Field("restPosition") is Json rest) settings.Rest.Position = rest.Float3;
                if (Field("positionAxes") is Json axes) settings.PositionAxes = Axes(axes);
            }
            if (kind == ConstraintKind.Position && Field("positionOffset") is Json positionOffset) settings.Offset.Position = positionOffset.Float3;
            if (kind == ConstraintKind.Scale)
            {
                if (Field("restScale") is Json rest) settings.Rest.Scale = rest.Float3;
                if (Field("scaleOffset") is Json offset) settings.Offset.Scale = offset.Float3;
                if (Field("scaleAxes") is Json axes) settings.ScaleAxes = Axes(axes);
            }
            if (kind == ConstraintKind.Position || kind == ConstraintKind.Scale) return;

            if (Field("restRotationDegrees") is Json restRotation) settings.Rest.Rotation = Rotation(restRotation);
            if (kind != ConstraintKind.LookAt && Field("rotationAxes") is Json rotationAxes) settings.RotationAxes = Axes(rotationAxes);
            if (kind != ConstraintKind.Parent && Field("rotationOffsetDegrees") is Json rotationOffset) settings.Offset.Rotation = Rotation(rotationOffset);
            if (kind == ConstraintKind.Aim)
            {
                if (Field("aimAxis") is Json aimAxis) settings.AimAxis = aimAxis.Float3;
                if (Field("upAxis") is Json upAxis) settings.UpAxis = upAxis.Float3;
                if (Field("upVector") is Json upVector) settings.UpVector = upVector.Float3;
                if (Field("upMode") is Json upMode) settings.UpMode = (UpMode)upMode.OneOf<CaseUpMode>();
            }
            if (kind == ConstraintKind.LookAt)
            {
                if (Field("rollDegrees") is Json roll) settings.RollRadians = math.radians((float)roll.Number);
                if (Field("useUpNode") is Json use) settings.UpMode = use.Bool ? UpMode.TowardNode : UpMode.WorldY;
            }
        }

        private static void Set(ref ConstraintSettings settings, ConstraintOptions option, bool on) =>
            settings.Options = on ? settings.Options | option : settings.Options & ~option;

        // An empty place in the list still has a weight and an offset.
        private static SourceDescription ReadSource(Json json, ConstraintKind kind)
        {
            var source = new SourceDescription(json["node"].Int, (float)json["weight"].Number, Offset(json, kind));
            json.RejectOthers();
            return source;
        }

        private static RigidTransform Offset(Json source, ConstraintKind kind) => kind == ConstraintKind.Parent
            ? new RigidTransform(Rotation(source["rotationOffsetDegrees"]), source["positionOffset"].Float3)
            : RigidTransform.identity;

        private static quaternion Rotation(Json degrees) => ConstraintMath.FromEuler(math.radians(degrees.Float3));

        private static AxisFlags Axes(Json json)
        {
            List<Json> items = json.Items;
            if (items.Count != 3) throw json.Error("expected 3 axes");
            return (items[0].Bool ? AxisFlags.X : 0) | (items[1].Bool ? AxisFlags.Y : 0) | (items[2].Bool ? AxisFlags.Z : 0);
        }

        private static ConstraintKind KindOf(ComponentData component)
        {
            foreach (ConstraintKind kind in System.Enum.GetValues(typeof(ConstraintKind)))
                if (component.Type == Json.CamelCase(kind + "Constraint")) return kind;
            throw new DataSetException($"unknown component type '{component.Type}'");
        }

        private enum Space { World, Local }

        // In the order of UpMode.
        private enum CaseUpMode { Scene, ToNode, NodeDirection, Vector, None }
    }
}
