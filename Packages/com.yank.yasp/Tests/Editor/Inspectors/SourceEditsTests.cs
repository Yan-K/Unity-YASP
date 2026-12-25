using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    // The Inspector and the component have to leave the same data behind.
    public class SourceEditsTests : SceneFixture
    {
        private const string kPrefab = "Assets/YaspSourceEdits.prefab";
        private const string kScene = "Assets/YaspSourceEdits.unity";

        [TearDown]
        public void DeletePrefab() => AssetDatabase.DeleteAsset(kPrefab);

        [Test]
        public void AddingGivesTheSameAsTheComponent([Values(0, 1, 15, 16, 17, 20)] int count)
        {
            Create(count, out YaspConstraint edited, out YaspConstraint expected);
            Edit(edited, SourceEdits.Add);
            expected.Sources.Add(new ConstraintSource(null));
            AssertSame(expected, edited);
        }

        [TestCase(1, 0)]
        [TestCase(3, 0)]
        [TestCase(3, 2)]
        [TestCase(16, 15)]
        [TestCase(17, 0)]
        [TestCase(17, 16)]
        [TestCase(20, 5)]
        [TestCase(20, 17)]
        public void RemovingGivesTheSameAsTheComponent(int count, int index)
        {
            Create(count, out YaspConstraint edited, out YaspConstraint expected);
            Edit(edited, sources => SourceEdits.RemoveAt(sources, index));
            expected.Sources.RemoveAt(index);
            AssertSame(expected, edited);
        }

        // The first 16 are saved in another place than the rest.
        [TestCase(2, 0, 1)]
        [TestCase(3, 2, 0)]
        [TestCase(3, 1, 1)]
        [TestCase(16, 0, 15)]
        [TestCase(17, 16, 0)]
        [TestCase(18, 0, 17)]
        [TestCase(20, 14, 18)]
        [TestCase(20, 19, 16)]
        public void MovingGivesTheSameAsTheComponent(int count, int from, int to)
        {
            Create(count, out YaspConstraint edited, out YaspConstraint expected);
            Edit(edited, sources => SourceEdits.Move(sources, from, to));
            Move(expected, from, to);
            AssertSame(expected, edited);
        }

        // It isn't the same as a source that never had an object, and the Inspector has a hint about it. The deleted one is dragged, or
        // makes room for another one.
        [TestCase(3, 0, 2, 0)]
        [TestCase(3, 0, 2, 1)]
        [TestCase(3, 2, 0, 0)]
        [TestCase(18, 17, 2, 17)]
        [TestCase(18, 2, 17, 2)]
        [TestCase(18, 2, 17, 16)]
        [TestCase(18, 17, 2, 15)]
        public void MovingKeepsSourcesThatWereDeleted(int count, int from, int to, int deleted)
        {
            Create(count, out YaspConstraint edited, out YaspConstraint expected);
            Object.DestroyImmediate(edited.Sources[deleted].Transform.gameObject);
            ConstraintSource[] before = edited.Sources.ToArray();
            Undo.IncrementCurrentGroup();
            Edit(edited, sources => SourceEdits.Move(sources, from, to));
            Move(expected, from, to);
            AssertSame(expected, edited);
            AssertOneIsMissing(edited);
            Undo.PerformUndo();
            CollectionAssert.AreEqual(before, edited.Sources);
            AssertOneIsMissing(edited);
        }

        [TestCase(3, 0, 2)]
        [TestCase(18, 0, 16)]
        [TestCase(18, 16, 17)]
        public void RemovingKeepsOthersThatWereDeleted(int count, int index, int deleted)
        {
            Create(count, out YaspConstraint edited, out YaspConstraint expected);
            Object.DestroyImmediate(edited.Sources[deleted].Transform.gameObject);
            Edit(edited, sources => SourceEdits.RemoveAt(sources, index));
            expected.Sources.RemoveAt(index);
            AssertSame(expected, edited);
            AssertOneIsMissing(edited);
        }

        [Test]
        public void MovingCanBeUndone([Values(3, 18)] int count)
        {
            Create(count, out YaspConstraint edited, out YaspConstraint expected);
            Undo.IncrementCurrentGroup();
            Edit(edited, sources => SourceEdits.Move(sources, 0, count - 1));
            CollectionAssert.AreNotEqual(expected.Sources, edited.Sources);
            Undo.PerformUndo();
            AssertSame(expected, edited);
        }

        [Test]
        public void MovingInAPrefabInstanceCanBeReverted()
        {
            Transform character = New("Character");
            var constraint = New("Bag", character).gameObject.AddComponent<YaspParentConstraint>();
            for (int i = 0; i < 3; i++) constraint.Sources.Add(new ConstraintSource(New("Source " + i, character), i + 1));
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(character.gameObject, kPrefab);
            var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponentInChildren<YaspParentConstraint>();
            Edit(instance, sources => SourceEdits.Move(sources, 0, 1));
            CollectionAssert.AreEqual(new[] { "Source 1", "Source 0", "Source 2" }, instance.Sources.Select(source => source.Transform.name));

            using var serialized = new SerializedObject(instance);
            SerializedProperty all = serialized.FindProperty("sources");
            Assert.IsTrue(all.prefabOverride);
            Assert.IsTrue(SourceEdits.Item(all, 0).prefabOverride);
            Assert.IsFalse(SourceEdits.Item(all, 2).prefabOverride);
            PrefabUtility.RevertPropertyOverride(all, InteractionMode.AutomatedAction);
            CollectionAssert.AreEqual(new[] { "Source 0", "Source 1", "Source 2" }, instance.Sources.Select(source => source.Transform.name));
        }

        // The object is outside of the prefab, so only the instance knows it.
        [Test]
        public void MovingKeepsDeletedSourcesOfPrefabInstances()
        {
            var constraint = NewComponent<YaspParentConstraint>("Bag");
            for (int i = 0; i < 3; i++) constraint.Sources.Add(new ConstraintSource(null, i + 1));
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(constraint.gameObject, kPrefab);
            var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<YaspParentConstraint>();
            Transform source = New("Source");
            Edit(instance, sources => SourceEdits.Item(sources, 1).FindPropertyRelative("transform").objectReferenceValue = source);
            Object.DestroyImmediate(source.gameObject);
            AssertOneIsMissing(instance);
            Edit(instance, sources => SourceEdits.Move(sources, 1, 0));
            AssertOneIsMissing(instance);
            Assert.IsTrue(YanK.Yasp.Compat.IsMissing(instance.Sources[0].Transform));
            CollectionAssert.AreEqual(new[] { 2f, 1f, 3f }, instance.Sources.Select(item => item.Weight));
        }

        // Also after the scene is saved and opened again: the moved one is the same as one that stayed in its place. Both objects were
        // saved in the scene before, as when somebody deletes them later. In a scene of its own, which is left empty at the end.
        [Test]
        public void MovingInASavedSceneKeepsDeletedSourcesOfPrefabInstancesAsTheOthers()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                var constraint = NewComponent<YaspParentConstraint>("Bag");
                for (int i = 0; i < 3; i++) constraint.Sources.Add(new ConstraintSource(null, i + 1));
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(constraint.gameObject, kPrefab);
                Object.DestroyImmediate(constraint.gameObject);
                var instance = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<YaspParentConstraint>();
                Transform moved = New("Moved"), stays = New("Stays");
                Edit(instance, sources =>
                {
                    SourceEdits.Item(sources, 0).FindPropertyRelative("transform").objectReferenceValue = moved;
                    SourceEdits.Item(sources, 2).FindPropertyRelative("transform").objectReferenceValue = stays;
                });
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, kScene));
                Object.DestroyImmediate(moved.gameObject);
                Object.DestroyImmediate(stays.gameObject);
                Edit(instance, sources => SourceEdits.Move(sources, 0, 1));
                Assert.IsTrue(EditorSceneManager.SaveScene(scene));

                scene = EditorSceneManager.OpenScene(kScene, OpenSceneMode.Single);
                YaspParentConstraint opened = scene.GetRootGameObjects().Select(root => root.GetComponent<YaspParentConstraint>()).Single(found => found != null);
                bool movedIsMissing = YanK.Yasp.Compat.IsMissing(opened.Sources[1].Transform);
                bool staysIsMissing = YanK.Yasp.Compat.IsMissing(opened.Sources[2].Transform);
                // In Unity 2022.3 neither is missing any more then, but None.
                Assert.AreEqual(staysIsMissing, movedIsMissing);
                CollectionAssert.AreEqual(new[] { 2f, 1f, 3f }, opened.Sources.Select(item => item.Weight));
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(kScene);
            }
        }

        [Test]
        public void EditsCanBeUndone([Values(2, 16, 18)] int count)
        {
            Create(count, out YaspConstraint edited, out YaspConstraint expected);
            Undo.IncrementCurrentGroup();
            Edit(edited, SourceEdits.Add);
            Undo.IncrementCurrentGroup();
            Edit(edited, sources => SourceEdits.RemoveAt(sources, 0));
            Undo.PerformUndo();
            Undo.PerformUndo();
            AssertSame(expected, edited);
        }

        private void Create(int count, out YaspConstraint edited, out YaspConstraint expected)
        {
            edited = NewComponent<YaspParentConstraint>("Edited");
            expected = NewComponent<YaspParentConstraint>("Expected");
            for (int i = 0; i < count; i++)
            {
                var source = new ConstraintSource(New("Source " + i), i + 1) { PositionOffset = new Vector3(i, 1f, 2f), RotationOffsetDegrees = new Vector3(3f, i, 4f) };
                edited.Sources.Add(source);
                expected.Sources.Add(source);
            }
        }

        private static void Move(YaspConstraint constraint, int from, int to)
        {
            ConstraintSource moved = constraint.Sources[from];
            constraint.Sources.RemoveAt(from);
            constraint.Sources.Insert(to, moved);
        }

        private static void AssertOneIsMissing(YaspConstraint constraint)
        {
            Assert.AreEqual(1, constraint.Sources.Count(source => YanK.Yasp.Compat.IsMissing(source.Transform)));
            CollectionAssert.Contains(SetupCheck.Run(new[] { constraint }).Select(hint => hint.Text), UiText.MissingSource);
        }

        private static void Edit(YaspConstraint constraint, System.Action<SerializedProperty> edit)
        {
            using var serialized = new SerializedObject(constraint);
            edit(serialized.FindProperty("sources"));
            serialized.ApplyModifiedProperties();
        }

        private static void AssertSame(YaspConstraint expected, YaspConstraint actual)
        {
            CollectionAssert.AreEqual(expected.Sources, actual.Sources);
            using var a = new SerializedObject(expected);
            using var b = new SerializedObject(actual);
            // Also the fields that aren't used.
            Assert.IsTrue(SerializedProperty.DataEquals(a.FindProperty("sources"), b.FindProperty("sources")));
        }
    }
}
