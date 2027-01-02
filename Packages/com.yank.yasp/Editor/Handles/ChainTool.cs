using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The handles of a chain in Edit YASP. Those of one bone at a time, as those of all bones together would cover each other. Click a
    // joint for another one. With Drag changes: This bone, the radius and the angles change the keys of their curves there.
    internal sealed class ChainTool : YaspHandles
    {
        // Seen from the side, an arc is a line and nothing can be dragged along it.
        private const float kEdgeOn = 0.15f;

        private readonly Dictionary<YaspChain, Transform> _bones = new Dictionary<YaspChain, Transform>();

        // A dot on each joint of a chain that isn't the current one. Returns whether one was clicked, whose bone then gets the handles.
        public bool PickJoint(YaspChain chain)
        {
            ChainShape shape = SceneGizmoData.instance.Shapes.Get(chain);
            if (shape.Count == 0) return false;
            shape.ReadPositions();
            return PickJoint(shape, out _);
        }

        public override bool Draw(YaspComponent component, in Viewpoint view)
        {
            var chain = (YaspChain)component;
            ChainShape shape = SceneGizmoData.instance.Shapes.Get(chain);
            if (shape.Count == 0) return false;
            shape.ReadPositions();
            _bones.TryGetValue(chain, out Transform picked);
            bool isPicked = PickJoint(shape, out _);
            int bone = 0;
            for (int i = 0; i < shape.Count; i++)
                if (!shape.IsTip(i) && ReferenceEquals(shape.Bone(i), picked)) bone = i;

            bool isKey = ToolOptions.DragTarget == DragTarget.ThisBone;
            // Before the others: a bone only gets a limit with a tip, and new handles above this one would end the drag.
            if (shape.IsLast(bone)) DragTip(chain, shape.Bone(bone));
            DragRadius(shape, bone, view, isKey);
            if (LimitShape.TryGet(shape, bone, out LimitShape limit))
            {
                DragLimit(shape, bone, limit, view, isKey);
                DragTilt(shape, bone, limit, isKey);
            }
            return isPicked;
        }

        private bool PickJoint(ChainShape shape, out int joint)
        {
            joint = -1;
            for (int i = 0; i < shape.Count; i++)
            {
                if (shape.IsTip(i) || !PickDot(shape.Positions[i], Palette.Bone)) continue;
                _bones[shape.Chain] = shape.Bone(i);
                joint = i;
            }
            return joint >= 0;
        }

        // What the curve multiplies a setting with there. Position is from ChainShape.CurvePositions.
        internal static float CurveAt(in CurveValue value, float position) => value.WithValue(1f).Evaluate(position);

        private static void DragTip(YaspChain chain, Transform bone)
        {
            var frame = new PlacedFrame(YaspSceneView.Shown(bone), chain.TipOffset, Vector3.zero);
            Vector3 tip = chain.TipOffset;
            if (frame.IsUsable && DragPosition(frame, ref tip)) Write(chain, "tipOffset", tip);
        }

        private static void DragRadius(ChainShape shape, int bone, in Viewpoint view, bool isKey)
        {
            YaspChain chain = shape.Chain;
            float scale = shape.Scale(shape.BoneTo(bone)), curve = CurveAt(chain.Radius, shape.CurvePositions[bone].Joint) * scale;
            // No value of the setting makes a difference here. A key can, unless the bone has no size.
            if ((isKey ? scale : curve) < 0.001f) return;
            Vector3 position = shape.Positions[bone];
            int next = shape.FirstChild[bone], previous = shape.Parent(bone);
            Vector3 along = next >= 0 ? shape.Positions[next] - position : previous >= 0 ? position - shape.Positions[previous] : view.Up;
            Vector3 across = Marks.AcrossView(along.normalized, position, view);
            for (int side = -1; side <= 1; side += 2)
            {
                float radius = ChainPainter.RadiusAt(chain.Radius, shape, bone);
                if (!DragLength(position, across * side, Palette.Bone, ref radius)) continue;
                if (isKey)
                {
                    float result = HandleMath.LengthFor(radius, scale, Precision(position));
                    WriteKey(chain, "settings.radius", chain.Radius, Places(shape, true), shape.CurvePositions[bone].Joint, result);
                }
                else Write(chain, "settings.radius.value", HandleMath.LengthFor(radius, curve, Precision(position)));
            }
        }

        private static void DragLimit(ChainShape shape, int bone, in LimitShape limit, in Viewpoint view, bool isKey)
        {
            YaspChain chain = shape.Chain;
            float place = shape.CurvePositions[bone].Bone;
            // A cone is the same on all sides, so its dots can be where they are easy to drag.
            Vector3 bend = limit.Mode == LimitMode.Cone ? limit.Across(Marks.AcrossView(limit.Middle, limit.Position, view)) : limit.Bend;
            var key = new KeyPlace(shape, place, isKey);
            DragAngles(chain, limit, bend, limit.AngleLimit, CurveAt(chain.AngleLimitDegrees, place), "settings.angleLimitDegrees", chain.AngleLimitDegrees, key, view);
            if (limit.Mode != LimitMode.Polar) return;
            float sideCurve = CurveAt(chain.SideAngleLimitDegrees, place);
            DragAngles(chain, limit, limit.Axis, limit.SideAngleLimit, sideCurve, "settings.sideAngleLimitDegrees", chain.SideAngleLimitDegrees, key, view);
        }

        private static void DragTilt(ChainShape shape, int bone, in LimitShape limit, bool isKey)
        {
            YaspChain chain = shape.Chain;
            float place = shape.CurvePositions[bone].Bone;
            var curves = new Vector3(CurveAt(chain.LimitPitchDegrees, place), CurveAt(chain.LimitYawDegrees, place), CurveAt(chain.LimitRollDegrees, place));
            // Without one of the angles, most rotations can't be reached. Keys can reach all of them.
            if (!isKey && Mathf.Min(Mathf.Abs(curves.x), Mathf.Abs(curves.y), Mathf.Abs(curves.z)) < 0.001f) return;
            EditorGUI.BeginChangeCheck();
            Quaternion rotation = Handles.RotationHandle(limit.Rotation, limit.Position);
            if (!EditorGUI.EndChangeCheck()) return;
            Vector3 tilt = HandleMath.Tidy(limit.TiltDegrees, limit.TiltFor(rotation), kAnglePrecision);
            if (isKey) WriteTiltKeys(chain, limit.TiltDegrees, tilt, Places(shape, false), place);
            else WriteTilt(chain, limit.TiltDegrees, tilt, curves);
        }

        // Only what has changed, or the other angles would become prefab overrides too.
        internal static void WriteTilt(YaspChain chain, Vector3 old, Vector3 tilt, Vector3 curves)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                if (tilt[axis] == old[axis]) continue;
                Write(chain, TiltPath(axis) + ".value", HandleMath.Tidy(HandleMath.LimitTilt(tilt[axis], curves[axis]), kAnglePrecision));
            }
        }

        // The same with the keys at the place of the bone.
        internal static void WriteTiltKeys(YaspChain chain, Vector3 old, Vector3 tilt, float[] places, float place)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                if (tilt[axis] == old[axis]) continue;
                CurveValue setting = axis == 0 ? chain.LimitPitchDegrees : axis == 1 ? chain.LimitYawDegrees : chain.LimitRollDegrees;
                WriteKey(chain, TiltPath(axis), setting, places, place, HandleMath.LimitTilt(tilt[axis], 1f));
            }
        }

        // Sets the setting at path to what CurveKeys makes of it, together, so that it is one step of undo.
        internal static void WriteKey(YaspChain chain, string path, in CurveValue old, float[] places, float place, float result)
        {
            CurveValue changed = CurveKeys.Set(old, places, place, result);
            using var serialized = new SerializedObject(chain);
            SerializedProperty setting = serialized.FindProperty(path);
            SerializedProperty value = setting.FindPropertyRelative("value"), useCurve = setting.FindPropertyRelative("useCurve");
            // Only what has changed, for prefab overrides.
            if (value.floatValue != changed.Value) value.floatValue = changed.Value;
            if (!useCurve.boolValue) useCurve.boolValue = true;
            setting.FindPropertyRelative("curve").animationCurveValue = changed.Curve;
            serialized.ApplyModifiedProperties();
        }

        // Where a setting is read along the chain, for its keys: the joints for the radius, the bones that turn for the others.
        internal static float[] Places(ChainShape shape, bool isRadius)
        {
            var turns = new bool[shape.Count];
            for (int i = 0; i < shape.Count; i++) turns[i] = !shape.IsTip(i) && shape.Turns(i);
            return CurveKeys.Places(shape.CurvePositions, turns, isRadius);
        }

        private static string TiltPath(int axis) =>
            axis == 0 ? "settings.limitPitchDegrees" : axis == 1 ? "settings.limitYawDegrees" : "settings.limitRollDegrees";

        private static void DragAngles(YaspChain chain, in LimitShape limit, Vector3 side, float angle, float curve, string path, in CurveValue setting,
            in KeyPlace key, in Viewpoint view)
        {
            if (!key.IsKey && curve < 0.001f) return;
            if (Mathf.Abs(Vector3.Dot(Vector3.Cross(limit.Middle, side), view.TowardCamera(limit.Position))) < kEdgeOn) return;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float dragged = angle;
                if (!DragAngle(limit.Position, limit.Middle, side * sign, limit.Size, Palette.Limit, ref dragged)) continue;
                if (key.IsKey) WriteKey(chain, path, setting, key.Places, key.Place, HandleMath.Tidy(Mathf.Clamp(dragged, 0f, 180f), kAnglePrecision));
                else Write(chain, path + ".value", HandleMath.Tidy(Mathf.Clamp(dragged / curve, 0f, 180f), kAnglePrecision));
            }
        }

        // Where a dragged angle goes with Drag changes: This bone. Places only once something is dragged.
        private readonly struct KeyPlace
        {
            private readonly ChainShape _shape;
            public readonly float Place;
            public readonly bool IsKey;

            public KeyPlace(ChainShape shape, float place, bool isKey)
            {
                _shape = shape;
                Place = place;
                IsKey = isKey;
            }

            public float[] Places => ChainTool.Places(_shape, false);
        }
    }
}
