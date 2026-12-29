using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Overlays;
using UnityEditor.ShortcutManagement;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Editor.Tests.Components;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // What needs Unity itself, but no screen.
    public class SceneHandleTests : HandleFixture
    {
        private const string kPrefab = "Assets/YaspSceneHandles.prefab";

        private static readonly Vector3[] kScales =
        {
            Vector3.one, new Vector3(0.5f, 2f, 1f), new Vector3(-1f, 1f, 1f), new Vector3(1f, -2f, 0.5f), new Vector3(-1f, -1f, -3f)
        };

        private static Type[] Tools => new[] { typeof(EditTool), typeof(GrabTool) };

        // What Edit YASP has handles for.
        private static IEnumerable<Type> Editable => FieldContract.Components.Where(type =>
            typeof(YaspChain).IsAssignableFrom(type) || typeof(YaspCollider).IsAssignableFrom(type) || typeof(YaspConstraint).IsAssignableFrom(type));

        [TearDown]
        public void DeletePrefab() => AssetDatabase.DeleteAsset(kPrefab);

        [Test]
        public void ChangesCanBeUndone()
        {
            var collider = NewComponent<YaspCollider>();
            Undo.IncrementCurrentGroup();
            YaspTool.Write(collider, "radius", 0.5f);
            YaspTool.Write(collider, "position", Vector3.one);
            Assert.AreEqual(0.5f, collider.Radius);
            Assert.AreEqual(Vector3.one, collider.Position);
            Undo.PerformUndo();
            Assert.AreEqual(0.1f, collider.Radius);
            Assert.AreEqual(Vector3.zero, collider.Position);
            Undo.PerformRedo();
            Assert.AreEqual(0.5f, collider.Radius);
        }

        [Test]
        public void OnlyWhatWasDraggedIsAPrefabOverride()
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(NewComponent<YaspCollider>().gameObject, kPrefab);
            var collider = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<YaspCollider>();
            YaspTool.Write(collider, "radius", 0.5f);
            using var serialized = new SerializedObject(collider);
            Assert.IsTrue(serialized.FindProperty("radius").prefabOverride);
            Assert.IsFalse(serialized.FindProperty("height").prefabOverride);
            Assert.IsFalse(serialized.FindProperty("position").prefabOverride);
        }

        [Test]
        public void ValuesStayInTheirRange()
        {
            var collider = NewComponent<YaspCollider>();
            YaspTool.Write(collider, "radius", -1f);
            Assert.AreEqual(0f, collider.Radius);
            var chain = NewComponent<YaspChain>();
            YaspTool.Write(chain, "settings.angleLimitDegrees.value", 500f);
            YaspTool.Write(chain, "settings.sideAngleLimitDegrees.value", 70f);
            YaspTool.Write(chain, "settings.radius.value", 0.2f);
            YaspTool.Write(chain, "tipOffset", Vector3.up);
            Assert.AreEqual(180f, chain.AngleLimitDegrees.Value);
            Assert.AreEqual(70f, chain.SideAngleLimitDegrees.Value);
            Assert.AreEqual(0.2f, chain.Radius.Value);
            Assert.AreEqual(Vector3.up, chain.TipOffset);
        }

        // Turning a limit writes up to three settings, and only those that have changed.
        [Test]
        public void TiltsOfLimitsCanBeUndoneTogether()
        {
            var chain = NewComponent<YaspChain>();
            chain.LimitYawDegrees = 12.34f;
            chain.LimitRollDegrees = new CurveValue(10f, AnimationCurve.Constant(0f, 1f, 0.5f));
            Undo.IncrementCurrentGroup();
            var old = new Vector3(0f, 12.34f, 5f);
            ChainTool.WriteTilt(chain, old, new Vector3(20f, 12.34f, -30f), new Vector3(1f, 1f, 0.5f));
            Assert.AreEqual(20f, chain.LimitPitchDegrees.Value);
            Assert.AreEqual(12.34f, chain.LimitYawDegrees.Value);
            Assert.AreEqual(-60f, chain.LimitRollDegrees.Value);
            Undo.PerformUndo();
            Assert.AreEqual(0f, chain.LimitPitchDegrees.Value);
            Assert.AreEqual(10f, chain.LimitRollDegrees.Value);
        }

        // The first 16 sources are saved in another place than the rest.
        [Test]
        public void OffsetsGoToTheRightSource()
        {
            var constraint = NewComponent<YaspParentConstraint>();
            for (int i = 0; i < 18; i++) constraint.Sources.Add(new ConstraintSource(constraint.transform));
            foreach (int item in new[] { 0, 15, 17 })
            {
                YaspTool.Write(constraint, ParentOffsetTool.PathOf(constraint, item) + ".positionOffset", Vector3.one * item);
                YaspTool.Write(constraint, ParentOffsetTool.PathOf(constraint, item) + ".rotationOffsetDegrees", Vector3.up * item);
            }
            for (int i = 0; i < 18; i++)
            {
                bool changed = i == 0 || i == 15 || i == 17;
                Assert.AreEqual(changed ? Vector3.one * i : Vector3.zero, constraint.Sources[i].PositionOffset);
                Assert.AreEqual(changed ? Vector3.up * i : Vector3.zero, constraint.Sources[i].RotationOffsetDegrees);
            }
        }

        [Test]
        public void WhatCannotBeChangedHasNoHandles()
        {
            var collider = NewComponent<YaspCollider>();
            Assert.IsTrue(YaspTool.CanEdit(collider));
            collider.gameObject.hideFlags = HideFlags.NotEditable;
            Assert.IsFalse(YaspTool.CanEdit(collider));
            collider.gameObject.hideFlags = HideFlags.None;
            ((IVersionedData)collider).DataVersion = 99;
            Assert.IsFalse(YaspTool.CanEdit(collider));
            ((IVersionedData)collider).DataVersion = 1;
            collider.Root = New("Gone");
            Object.DestroyImmediate(collider.Root.gameObject);
            Assert.IsFalse(YaspTool.CanEdit(collider));
        }

        // A collider has to be where a child of the object would be.
        [Test]
        public void FramesFollowTheRulesOfUnity([ValueSource(nameof(kScales))] Vector3 outer, [ValueSource(nameof(kScales))] Vector3 inner)
        {
            Transform parent = New("Outer");
            parent.localScale = outer;
            Transform space = New("Inner", parent);
            space.localPosition = new Vector3(1f, 2f, 3f);
            space.localRotation = Quaternion.Euler(20f, 130f, -40f);
            space.localScale = inner;
            Transform child = New("Child", space);
            child.localPosition = new Vector3(0.3f, -0.2f, 0.1f);
            child.localRotation = Quaternion.Euler(20f, -70f, 110f);

            var frame = new PlacedFrame(space, child.localPosition, new Vector3(20f, -70f, 110f));
            Assert.Less((child.position - frame.Position).magnitude, 1e-4f);
            Assert.Less(Quaternion.Angle(child.rotation, frame.Rotation), 0.1f);
            Assert.Less((child.localPosition - frame.ToLocalPosition(child.position)).magnitude, 1e-4f);
            Assert.Less(Quaternion.Angle(child.localRotation, frame.ToLocalRotation(child.rotation)), 0.1f);
        }

        [Test]
        public void EditYaspHasHandlesForEveryKind([ValueSource(nameof(Editable))] Type type) => Assert.IsNotNull(EditTool.HandlesFor(type));

        // They don't depend on the selection, so that they are there with the character, its mesh or nothing selected.
        [Test]
        public void ToolsAreGlobal()
        {
            Type[] ours = TypeCache.GetTypesWithAttribute<EditorToolAttribute>().Where(type => type.Assembly == typeof(EditTool).Assembly).ToArray();
            CollectionAssert.AreEquivalent(Tools, ours);
            foreach (Type tool in ours) Assert.IsNull(tool.GetCustomAttribute<EditorToolAttribute>().targetType, tool.Name);
            Assert.AreEqual(UiText.EditYasp, typeof(EditTool).GetCustomAttribute<EditorToolAttribute>().displayName);
        }

        // Not one of Unity, which would look like one of its own tools.
        [Test]
        public void EveryToolHasAnIconOfYasp([ValueSource(nameof(Tools))] Type type)
        {
            GUIContent button = ((EditorTool)Track(ScriptableObject.CreateInstance(type))).toolbarIcon;
            Assert.IsNotEmpty(button.tooltip);
            string path = AssetDatabase.GetAssetPath(button.image);
            StringAssert.StartsWith(YaspIcons.Folder, path);
            Assert.AreEqual(EditorGUIUtility.isProSkin, path.StartsWith(YaspIcons.Folder + "d_", StringComparison.Ordinal), path);
        }

        [Test]
        public void EveryIconIsDifferentAndThereForBothThemes()
        {
            Texture2D[] icons = new[] { YaspIcons.Edit, YaspIcons.Grab, YaspIcons.Title }
                .SelectMany(icon => new[] { YaspIcons.Load(icon, false), YaspIcons.Load(icon, true) }).ToArray();
            CollectionAssert.AllItemsAreNotNull(icons);
            CollectionAssert.AllItemsAreUnique(icons);
            foreach (Texture2D icon in icons)
            {
                Assert.AreEqual((32, 32, 1), (icon.width, icon.height, icon.mipmapCount), icon.name);
                Assert.AreEqual(TextureFormat.RGBA32, icon.format, icon.name);
            }
        }

        // Unity 6000.3 and later can put tools below a title of their own. Older ones don't know it.
        [Test]
        public void ToolsAreTogetherBelowATitle()
        {
            PropertyInfo group = typeof(EditorToolAttribute).GetProperty("group");
            if (group == null) Assert.Ignore("This Unity has no titles for tools.");
            Type[] titles = Tools.Select(tool => (Type)group.GetValue(tool.GetCustomAttribute<EditorToolAttribute>())).Distinct().ToArray();
            Assert.AreEqual(1, titles.Length);
            Assert.AreEqual(UiText.Package, titles[0].Name);
            PropertyInfo priority = typeof(EditorToolAttribute).GetProperty("toolPriority");
            CollectionAssert.IsOrdered(Tools.Select(tool => (int)priority.GetValue(tool.GetCustomAttribute<EditorToolAttribute>())));
            Assert.AreNotEqual(priority.GetValue(Tools[0].GetCustomAttribute<EditorToolAttribute>()), priority.GetValue(Tools[1].GetCustomAttribute<EditorToolAttribute>()));
            string icon = titles[0].GetCustomAttribute<IconAttribute>().path;
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Texture2D>(icon), icon);
        }

        [TestCase(UiText.Package + "/" + UiText.EditYasp, KeyCode.E), TestCase(UiText.Package + "/" + UiText.GrabChain, KeyCode.G)]
        public void EachToolHasAShortcut(string id, KeyCode key)
        {
            KeyCombination[] keys = ShortcutManager.instance.GetShortcutBinding(id).keyCombinationSequence.ToArray();
            Assert.AreEqual(1, keys.Length);
            Assert.AreEqual(key, keys[0].keyCode);
            Assert.AreEqual(ShortcutModifiers.Shift, keys[0].modifiers);
        }

        // Every element that the tools put in the Tool Settings overlay exists, and can be made. Unity takes them from the Editor of the
        // tool. SceneLookTests.ToolSettingsAreShown looks at the overlay itself.
        [Test]
        public void ToolSettingsCanBeShown([ValueSource(nameof(Tools))] Type type)
        {
            UnityEditor.Editor editor = Track(UnityEditor.Editor.CreateEditor(Track(ScriptableObject.CreateInstance(type))));
            Assert.AreEqual(type.Assembly, editor.GetType().Assembly, "Unity shows its own settings for this tool.");
            ILookup<string, Type> elements = TypeCache.GetTypesWithAttribute<EditorToolbarElementAttribute>()
                .ToLookup(element => element.GetCustomAttribute<EditorToolbarElementAttribute>().id);
            string[] ids = ((ICreateToolbar)editor).toolbarElements.ToArray();
            CollectionAssert.IsNotEmpty(ids);
            foreach (string id in ids)
            {
                Assert.AreEqual(1, elements[id].Count(), id);
                Assert.IsNotNull(Activator.CreateInstance(elements[id].Single(), true));
            }
        }

        // Drag changes: This bone switches the curve on in the same step of undo as the drag.
        [Test]
        public void AKeyCanBeUndoneWithTheCurve()
        {
            YaspChain chain = NewChain(New("Character"), 4);
            chain.Radius = 0.2f;
            ChainShape shape = new ChainShapes().Get(chain);
            float[] places = ChainTool.Places(shape, true);
            float place = shape.CurvePositions[1].Joint;
            Undo.IncrementCurrentGroup();
            ChainTool.WriteKey(chain, "settings.radius", chain.Radius, places, place, 0.5f);
            Assert.IsTrue(chain.Radius.UseCurve);
            Assert.AreEqual(0.5f, chain.Radius.Evaluate(place), 1e-5f);
            foreach (float other in places.Where(other => other != place)) Assert.AreEqual(0.2f, chain.Radius.Evaluate(other), 1e-5f);
            Undo.PerformUndo();
            Assert.IsFalse(chain.Radius.UseCurve);
            Assert.AreEqual(0.2f, chain.Radius.Evaluate(place));
        }

        // Only the angle that was turned. Its value was 0, so it becomes the dragged one.
        [Test]
        public void OnlyTheDraggedCurveIsAPrefabOverride()
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(NewComponent<YaspChain>().gameObject, kPrefab);
            var chain = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<YaspChain>();
            ChainTool.WriteTiltKeys(chain, Vector3.zero, new Vector3(0f, 15f, 0f), new[] { 0f, 1f }, 1f);
            using var serialized = new SerializedObject(chain);
            Assert.IsTrue(serialized.FindProperty("settings.limitYawDegrees.curve").prefabOverride);
            Assert.IsTrue(serialized.FindProperty("settings.limitYawDegrees.useCurve").prefabOverride);
            Assert.IsTrue(serialized.FindProperty("settings.limitYawDegrees.value").prefabOverride);
            Assert.IsFalse(serialized.FindProperty("settings.limitPitchDegrees.useCurve").prefabOverride);
            Assert.IsFalse(serialized.FindProperty("settings.limitRollDegrees.curve").prefabOverride);
            Assert.AreEqual(15f, chain.LimitYawDegrees.Evaluate(1f), 1e-4f);
            Assert.AreEqual(0f, chain.LimitYawDegrees.Evaluate(0f));
        }

        [Test]
        public void DrawingDoesNotAllocate()
        {
            YaspChain chain = NewChain(New("Character"), 30);
            var collider = NewComponent<YaspCollider>();
            collider.KeepInside = true;
            var aim = NewComponent<YaspAimConstraint>();
            aim.Sources.Add(new ConstraintSource(New("Source")));
            var shapes = new ChainShapes();
            var lines = new LineBuffer();
            void Draw()
            {
                lines.Clear();
                AddChain(lines, shapes, chain);
                ColliderPainter.AddOutline(lines, collider, _view);
                ConstraintPainter.AddSources(lines, aim, _view);
                ConstraintPainter.AddAim(lines, aim, _view);
                ConstraintPainter.AddUp(lines, aim, _view);
            }
            // The buffer grows the first time.
            Draw();
            Assert.That(() => Draw(), Is.Not.AllocatingGCMemory());
        }

        // Undo brings back a new object that counts as equal to the deleted one.
        [Test]
        public void DeletedChainsCanComeBack([Values] bool sceneChanged)
        {
            Transform character = New("Character");
            YaspChain chain = NewChain(character, 3);
            Transform last = chain.transform.GetChild(0).GetChild(0);
            var other = last.gameObject.AddComponent<YaspChain>();
            var shapes = new ChainShapes();
            Assert.AreEqual(2, shapes.Get(chain).Count);
            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(other);
            if (sceneChanged) shapes.SceneChanged();
            Assert.AreEqual(3, shapes.Get(chain).Count);
            Undo.PerformUndo();
            if (sceneChanged) shapes.SceneChanged();
            other = last.GetComponent<YaspChain>();
            Assert.AreEqual(1, shapes.Get(other).Count);
            if (sceneChanged) Assert.AreEqual(2, shapes.Get(chain).Count);
        }

        // Nothing draws the new one, as it is on an inactive object. Only an event can tell about it, and those come a bit later.
        [UnityTest]
        public IEnumerator HearsAboutAddedComponents()
        {
            YaspChain chain = NewChain(New("Character"), 3);
            GameObject last = chain.transform.GetChild(0).GetChild(0).gameObject;
            last.SetActive(false);
            ChainShapes shapes = SceneGizmoData.instance.Shapes;
            yield return null;
            Assert.AreEqual(3, shapes.Get(chain).Count);
            Undo.AddComponent<YaspChain>(last);
            for (int i = 0; i < 10 && shapes.Get(chain).Count != 2; i++) yield return null;
            Assert.AreEqual(2, shapes.Get(chain).Count);
        }
    }
}
