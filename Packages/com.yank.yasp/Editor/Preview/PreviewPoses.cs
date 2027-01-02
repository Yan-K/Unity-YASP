using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Core;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // Shows poses in the scene that must never become part of it.
    //
    // Unity's animation mode marks them, like those of the Animation window. What exactly it protects isn't documented, so the
    // poses that the scene had before are also kept here, and Leave looks at every object again.
    internal sealed class PreviewPoses
    {
        private struct Bone
        {
            public Transform Object;
            public Transform Parent;
            public LocalPose Original;

            // What the preview left in the scene. Anything else comes from the user or another script.
            public LocalPose Shown;
        }

        // As part of its size. A smaller difference between two scales only comes from rounding.
        private const float kSameScale = 1e-5f;

        private static readonly string[] kGroups = { "m_LocalPosition", "m_LocalRotation", "m_LocalScale", "m_LocalEulerAnglesHint" };

        private static readonly string[] kPaths =
        {
            "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
            "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z",
            // What the Inspector shows as rotation. Looking at a bone there can change it.
            "m_LocalEulerAnglesHint.x", "m_LocalEulerAnglesHint.y", "m_LocalEulerAnglesHint.z"
        };

        // One of each is enough to tell whether they are still marked, as animations have all numbers of a position, rotation or scale.
        private static readonly string[] kMarks = { "m_LocalPosition.x", "m_LocalRotation.x", "m_LocalScale.x" };

        private static readonly string[] kRotation = { "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w" };

        private readonly Transform _root;
        private readonly StrayPoses _stray;
        private readonly Dictionary<Transform, int> _places = new Dictionary<Transform, int>();

        // The original poses below every parent that an object has had, if it got another one during the preview.
        private readonly Dictionary<(Transform Object, Transform Parent), LocalPose> _moved =
            new Dictionary<(Transform, Transform), LocalPose>();

        private Bone[] _bones = Array.Empty<Bone>();
        private AnimationModeDriver _driver;

        // Everything in the scene when it was last looked through. Only what isn't in here can be a copy.
        private HashSet<Transform> _known = new HashSet<Transform>();

        // How many objects there were when the poses were last shown.
        private int _objects;
        private int _roots;

        public PreviewPoses(Transform root, StrayPoses stray)
        {
            _root = root;
            _stray = stray;
        }

        // Whether the scene has the poses of the preview.
        public bool IsOn => _driver != null;

        // Whether another script has shown an animation in the meantime. Unity puts back everything else then and forgets that it was
        // marked, so that the next poses would count as changes of the user, and become prefab overrides. Another tool can also have
        // ended the animation mode of this and started its own, and then the same marks can be there, but for that one.
        public bool LostMarks
        {
            get
            {
                if (!IsOn) return false;
                if (!AnimationMode.InAnimationMode(_driver)) return true;
                foreach (Bone bone in _bones)
                {
                    if (bone.Object == null) continue;
                    foreach (string path in kMarks)
                        if (!AnimationMode.IsPropertyAnimated(bone.Object, path)) return true;
                }
                return false;
            }
        }

        // False if something else already uses the animation mode. Only one thing at a time can: while this is on, Unity ignores others
        // that want to start it, and the Animation window switches its buttons off.
        public bool Enter(IReadOnlyList<Transform> objects)
        {
            if (AnimationMode.InAnimationMode()) return false;
            _driver = ScriptableObject.CreateInstance<AnimationModeDriver>();
            _driver.hideFlags = HideFlags.HideAndDontSave;
            AnimationMode.StartAnimationMode(_driver);

            _bones = new Bone[objects.Count];
            _places.Clear();
            for (int i = 0; i < _bones.Length; i++)
            {
                LocalPose pose = Read(objects[i]);
                _bones[i] = new Bone { Object = objects[i], Parent = objects[i].parent, Original = pose, Shown = pose };
                _places.Add(objects[i], i);
            }
            CountObjects();
            _known = new HashSet<Transform>(FindAll());

            AnimationMode.BeginSampling();
            try
            {
                foreach (Transform obj in objects) Mark(obj);
            }
            finally
            {
                AnimationMode.EndSampling();
            }
            return true;
        }

        // Puts the poses back that the scene had before.
        public void Leave()
        {
            if (!IsOn) return;
            FixCopies();
            PutBack();
            AnimationMode.StopAnimationMode(_driver);
            Object.DestroyImmediate(_driver);
            _driver = null;

            foreach (Bone bone in _bones)
            {
                if (bone.Object == null) _stray.Add(bone.Object, bone.Original, bone.Shown);
                else WriteExactly(bone.Object, bone.Original);
            }
            _bones = Array.Empty<Bone>();
            _places.Clear();
            _known.Clear();
        }

        public bool Has(IReadOnlyList<Transform> objects)
        {
            if (objects.Count != _bones.Length) return false;
            for (int i = 0; i < _bones.Length; i++)
                if (!ReferenceEquals(objects[i], _bones[i].Object)) return false;
            return true;
        }

        // The poses from before the preview, for what it moves.
        public Dictionary<Transform, LocalPose> FindOriginals()
        {
            var poses = new Dictionary<Transform, LocalPose>(_bones.Length);
            foreach (Bone bone in _bones) poses.Add(bone.Object, bone.Original);
            return poses;
        }

        // As it would be without the preview.
        public LocalPose ReadOriginal(Transform obj) => _places.TryGetValue(obj, out int place) ? _bones[place].Original : Read(obj);

        public void PutBack()
        {
            bool hasNewParents = false;
            foreach (Bone bone in _bones)
            {
                if (bone.Object == null) continue;
                if (ReferenceEquals(bone.Object.parent, bone.Parent)) Write(bone.Object, bone.Original);
                else hasNewParents = true;
            }
            if (hasNewParents) FixNewParents();
        }

        // After a frame of the simulation. Whether anything moved since the last one.
        public bool Remember()
        {
            bool moved = false;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Object == null) continue;
                LocalPose pose = Read(_bones[i].Object);
                moved |= !IsSame(pose, _bones[i].Shown);
                _bones[i].Shown = pose;
            }
            CountObjects();
            return moved;
        }

        // Duplicating copies the poses that the scene shows. The copies get the original ones, as long as the shown ones are known. All
        // other objects stay as they are, also those that have the same pose by chance.
        public void FixCopies()
        {
            if (!IsOn || _root == null || (_root.hierarchyCount == _objects && _root.gameObject.scene.rootCount == _roots)) return;
            CountObjects();
            var poses = new Dictionary<(float3, quaternion, float3), LocalPose>();
            foreach (Bone bone in _bones)
                if (!IsSame(bone.Shown, bone.Original)) poses[(bone.Shown.Position, bone.Shown.Rotation, bone.Shown.Scale)] = bone.Original;
            // Without those that are gone: what redo brings back counts as equal, and has the shown pose again.
            var known = new HashSet<Transform>();
            foreach (Transform obj in FindAll())
            {
                known.Add(obj);
                if (_places.ContainsKey(obj) || _known.Contains(obj)) continue;
                LocalPose pose = Read(obj);
                if (poses.TryGetValue((pose.Position, pose.Rotation, pose.Scale), out LocalPose original)) WriteExactly(obj, original);
            }
            _known = known;
        }

        // After Unity itself changed the scene, for undo, redo or an update of a prefab. It only writes the numbers that are different,
        // on top of the poses of the preview. Those numbers are the original ones from now on. Whether there were any, or objects were
        // deleted, which undo may just have brought back.
        public bool TakeChanges()
        {
            bool changed = false;
            for (int i = 0; i < _bones.Length; i++)
            {
                ref Bone bone = ref _bones[i];
                if (bone.Object == null)
                {
                    changed = true;
                    continue;
                }
                LocalPose pose = Read(bone.Object);
                if (!ReferenceEquals(bone.Object.parent, bone.Parent))
                {
                    // Undo knows the pose from right before it was moved, which was one of the preview.
                    bone.Parent = bone.Object.parent;
                    bone.Original = _moved.TryGetValue((bone.Object, bone.Parent), out LocalPose original) ? original : pose;
                    changed = true;
                    continue;
                }
                if (IsSame(pose, bone.Shown)) continue;
                bone.Original.Position = math.select(pose.Position, bone.Original.Position, pose.Position == bone.Shown.Position);
                bone.Original.Rotation.value =
                    math.select(pose.Rotation.value, bone.Original.Rotation.value, pose.Rotation.value == bone.Shown.Rotation.value);
                bone.Original.Scale = math.select(pose.Scale, bone.Original.Scale, pose.Scale == bone.Shown.Scale);
                changed = true;
            }
            return changed;
        }

        // The preview writes over these in the next frame, so they must not get into the undo history or the prefab overrides.
        public bool Controls(PropertyModification modification) =>
            modification?.target is Transform obj && _places.ContainsKey(obj) &&
            Array.Exists(kGroups, group => modification.propertyPath.StartsWith(group, StringComparison.Ordinal));

        public static LocalPose Read(Transform obj) => new LocalPose(obj.localPosition, obj.localRotation, obj.localScale);

        // Only what is different, as writing the same pose again still costs something.
        public static void Write(Transform obj, in LocalPose pose)
        {
            LocalPose now = Read(obj);
            if (!now.Position.Equals(pose.Position)) obj.localPosition = pose.Position;
            if (!now.Rotation.Equals(pose.Rotation)) obj.localRotation = pose.Rotation;
            if (!now.Scale.Equals(pose.Scale)) obj.localScale = pose.Scale;
        }

        // For what stays in the scene. Setting localRotation normalizes it again, which changes the last bits of about one in ten
        // rotations, also if they were read from the same object. Those would be a change in the file of the scene.
        public static void WriteExactly(Transform obj, in LocalPose pose)
        {
            Write(obj, pose);
            if (pose.Rotation.Equals(obj.localRotation)) return;
            using var serialized = new SerializedObject(obj);
            for (int i = 0; i < 4; i++) serialized.FindProperty(kRotation[i]).floatValue = pose.Rotation.value[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // Leaves everything alone that isn't exactly the same as Old. Whether anything was.
        public static bool Replace(Transform obj, in LocalPose old, in LocalPose pose)
        {
            LocalPose now = Read(obj);
            LocalPose next = now;
            if (now.Position.Equals(old.Position)) next.Position = pose.Position;
            if (now.Rotation.Equals(old.Rotation)) next.Rotation = pose.Rotation;
            if (now.Scale.Equals(old.Scale)) next.Scale = pose.Scale;
            WriteExactly(obj, next);
            return !IsSame(now, next);
        }

        // Clear Parent and similar menus keep the place that an object had in the preview. This moves it to the one that it would have
        // without it. Everything else is already back.
        private void FixNewParents()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                ref Bone bone = ref _bones[i];
                if (bone.Object == null || ReferenceEquals(bone.Object.parent, bone.Parent)) continue;
                _moved[(bone.Object, bone.Parent)] = bone.Original;
                _stray.Add(bone.Object, bone.Original, bone.Shown);
                // Scripts can also leave the local pose as it was.
                if (IsSame(Read(bone.Object), bone.Shown)) WriteExactly(bone.Object, bone.Original);
                // It stays where it is if the old parent was deleted.
                else if (bone.Parent is null || bone.Parent != null) WriteBelow(bone.Object, bone.Parent, bone.Original);
                bone.Parent = bone.Object.parent;
                bone.Original = Read(bone.Object);
                _moved[(bone.Object, bone.Parent)] = bone.Original;
            }
        }

        // Gives an object the pose that it would have if it had been moved here from below another parent, null if none, with this pose.
        // Unity keeps the position, the rotation and lossyScale then. The shape is only the same if neither of the parents skews it.
        private static void WriteBelow(Transform obj, Transform other, in LocalPose pose)
        {
            WorldPose place = FindWorld(other).Child(pose);
            obj.SetPositionAndRotation(place.Position, place.Rotation);

            // It gives an object no scale along an axis where the new parent has no size.
            SimErrors ignored = SimErrors.None;
            float3 scale = WorldToLocal.Scale(FindWorld(obj.parent), obj.localRotation, place.LossyScale, float3.zero, ref ignored);
            float3 now = obj.localScale;
            bool3 isOther = math.abs(scale - now) > kSameScale * math.max(math.abs(scale), math.abs(now));
            if (math.any(isOther)) obj.localScale = math.select(now, scale, isOther);
        }

        // From the poses of all parents, as a matrix doesn't tell which axes are mirrored.
        private static WorldPose FindWorld(Transform obj) => obj == null ? WorldPose.Identity : FindWorld(obj.parent).Child(Read(obj));

        private static bool IsSame(in LocalPose a, in LocalPose b) =>
            a.Position.Equals(b.Position) && a.Rotation.Equals(b.Rotation) && a.Scale.Equals(b.Scale);

        private static void Mark(Transform obj)
        {
            using var serialized = new SerializedObject(obj);
            foreach (string path in kPaths)
            {
                SerializedProperty property = serialized.FindProperty(path);
                if (property == null) continue;
                var original = new PropertyModification
                {
                    target = obj,
                    propertyPath = path,
                    value = property.floatValue.ToString("G9", CultureInfo.InvariantCulture)
                };
                AnimationMode.AddPropertyModification(EditorCurveBinding.FloatCurve("", typeof(Transform), path), original, property.prefabOverride);
            }
        }

        private IEnumerable<Transform> FindAll()
        {
            if (_root == null) yield break;
            foreach (GameObject root in _root.gameObject.scene.GetRootGameObjects())
                foreach (Transform obj in root.GetComponentsInChildren<Transform>(true)) yield return obj;
        }

        private void CountObjects()
        {
            if (_root == null) return;
            _objects = _root.hierarchyCount;
            _roots = _root.gameObject.scene.rootCount;
        }
    }
}
