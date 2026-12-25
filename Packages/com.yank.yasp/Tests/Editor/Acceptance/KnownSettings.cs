using System.Collections.Generic;
using System.Linq;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // The names that params can have in this format of the data set. Checked while reading, so that a new one is also noticed in a case
    // that nothing can simulate yet. What they mean, and which ones have to be there, is up to the solver.
    internal static class KnownSettings
    {
        public static void Check(string type, Json settings)
        {
            string[] known = NamesFor(type) ?? throw settings.Error("is for an unknown type of component");
            foreach (KeyValuePair<string, Json> setting in settings.All)
            {
                if (!known.Contains(setting.Key)) throw settings.Error($"unknown field '{setting.Key}'");
                string[] options = OptionsOf(setting.Key);
                if (options != null && !options.Contains(setting.Value.Text)) throw setting.Value.Error("expected one of " + string.Join(", ", options));
                if (setting.Key == "sources")
                    foreach (Json source in setting.Value.Items) RejectOthers(source, type == "parentConstraint" ? new[] { "node", "weight", "positionOffset", "rotationOffsetDegrees" } : new[] { "node", "weight" });
                else if (setting.Value.IsObject) RejectOthers(setting.Value, "value", "useCurve", "curve");
            }
        }

        private static void RejectOthers(Json json, params string[] known)
        {
            string other = json.All.Select(field => field.Key).FirstOrDefault(name => !known.Contains(name));
            if (other != null) throw json.Error($"unknown field '{other}'");
        }

        private static string[] NamesFor(string type)
        {
            switch (type)
            {
                case "chain":
                    return new[]
                    {
                        "model", "ignored", "branchMode", "tipOffset", "motionMode", "restore", "bounce", "stiffness", "gravity", "gravityFade", "carryMode", "carry",
                        "radiusMeters", "colliders", "limitShape", "limitPitchDegrees", "limitYawDegrees", "limitTiltPitchDegrees", "limitTiltYawDegrees", "limitTiltRollDegrees",
                        "stretchMax", "squishMax", "stretchFromMotion", "followAnimation", "resetOnDisable"
                    };
                case "collider": return new[] { "shape", "radiusMeters", "heightMeters", "offset", "rotation", "inside", "boneAsSphere" };
                case "positionConstraint": return Constraint("restPosition", "positionOffset", "positionAxes");
                case "rotationConstraint": return Constraint("restRotationDegrees", "rotationOffsetDegrees", "rotationAxes");
                case "scaleConstraint": return Constraint("restScale", "scaleOffset", "scaleAxes");
                case "parentConstraint": return Constraint("restPosition", "restRotationDegrees", "positionAxes", "rotationAxes");
                case "aimConstraint": return Constraint("restRotationDegrees", "rotationOffsetDegrees", "rotationAxes", "aimAxis", "upAxis", "upMode", "upVector", "upNode");
                case "lookAtConstraint": return Constraint("restRotationDegrees", "rotationOffsetDegrees", "rollDegrees", "useUpNode", "upNode");
                default: return null;
            }
        }

        private static string[] Constraint(params string[] more) =>
            more.Concat(new[] { "active", "weight", "sources", "space", "smoothingSeconds", "holdInWorld", "rebakeOnRelease" }).ToArray();

        // Null for a setting that isn't a choice.
        private static string[] OptionsOf(string setting)
        {
            switch (setting)
            {
                case "branchMode": return new[] { "skip", "first", "average" };
                case "motionMode": return new[] { "simple", "advanced" };
                case "carryMode": return new[] { "all", "world" };
                case "limitShape": return new[] { "none", "cone", "hinge", "polar" };
                case "shape": return new[] { "sphere", "capsule", "plane" };
                case "space": return new[] { "world", "local" };
                case "upMode": return new[] { "scene", "toNode", "nodeDirection", "vector", "none" };
                default: return null;
            }
        }
    }
}
