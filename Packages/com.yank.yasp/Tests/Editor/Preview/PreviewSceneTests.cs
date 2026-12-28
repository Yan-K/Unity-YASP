using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // The preview with saved scenes, prefabs and the events of Unity. Compares everything that Unity would save of the bones, as text.
    public class PreviewSceneTests
    {
        private const string kFolder = "Assets/YaspPreviewTests";
        private const string kScene = kFolder + "/Scene.unity";
        // Its root gets the name of the file.
        private const string kPrefab = kFolder + "/Body.prefab";
        private const string kOriginal = "YanK.Yasp.PreviewSceneTests.Original";

        // Fields don't survive Play Mode or a reload of the scripts, so everything is found again.
        private static Transform Body => SceneManager.GetActiveScene().GetRootGameObjects().Single(obj => obj.name == "Body").transform;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void SaveScene()
        {
            // It is called again after a reload in the middle of a test, which has to go on with the same scene.
            if (SessionState.GetString(kOriginal, "") != "") return;
            AssetDatabase.DeleteAsset(kFolder);
            AssetDatabase.CreateFolder("Assets", "YaspPreviewTests");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Transform bone = new GameObject("Body").transform;
            foreach (string name in new[] { "Head", "Hair 1", "Hair 2", "Hair 3" })
            {
                Transform child = new GameObject(name).transform;
                child.SetParent(bone, false);
                child.localPosition = Vector3.up;
                // An Inspector would show other numbers for the second one if it only knew the rotation.
                child.localEulerAngles = name == "Head" ? new Vector3(0f, 0f, 80f) : new Vector3(10f, 370f, 20f);
                bone = child;
            }
            var chain = Body.GetChild(0).GetChild(0).gameObject.AddComponent<YaspChain>();
            chain.Gravity = 1f;
            PrefabUtility.SaveAsPrefabAssetAndConnect(Body.gameObject, kPrefab, InteractionMode.AutomatedAction);
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), kScene);
            SessionState.SetString(kOriginal, Write(Body));
            Assert.IsFalse(SceneManager.GetActiveScene().isDirty);
        }

        [TearDown]
        public void DeleteScene()
        {
            Preview.Stop();
            if (PrefabStageUtility.GetCurrentPrefabStage() != null) StageUtility.GoToMainStage();
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(kFolder);
            SessionState.EraseString(kOriginal);
        }

        [UnityTest]
        public IEnumerator NothingInTheSceneChanges()
        {
            yield return Show();
            Assert.IsFalse(SceneManager.GetActiveScene().isDirty, "While it runs");
            Assert.IsFalse(PrefabUtility.HasPrefabInstanceAnyOverrides(Body.gameObject, false), "While it runs");
            Preview.Stop();
            AssertUnchanged();
        }

        [UnityTest]
        public IEnumerator OlderPrefabOverridesCanBeUndone()
        {
            Transform bone = Body.GetComponentInChildren<YaspChain>().transform;
            // Now, as undo would only go back to the selection before otherwise.
            Selection.activeGameObject = bone.gameObject;
            yield return null;
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(bone, "Edit");
            bone.localPosition = Vector3.one;
            bone.localRotation = Quaternion.Euler(50f, 0f, 0f);
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PrefabUtility.HasPrefabInstanceAnyOverrides(Body.gameObject, false));
            yield return Show();
            Undo.PerformUndo();
            yield return Wait(5);
            Assert.IsTrue(Preview.IsOn);
            Preview.Stop();
            Assert.IsFalse(PrefabUtility.HasPrefabInstanceAnyOverrides(Body.gameObject, false));
            Assert.AreEqual(SessionState.GetString(kOriginal, ""), Write(Body));
        }

        [UnityTest]
        public IEnumerator AnotherSelectionEndsIt([Values] bool nothing)
        {
            yield return Show();
            Selection.activeGameObject = Body.gameObject;
            yield return Wait(5);
            Assert.IsTrue(Preview.IsOn, "It is the same character.");
            Selection.activeObject = nothing ? null : AssetDatabase.LoadMainAssetAtPath(kPrefab);
            yield return WaitForEnd();
            AssertUnchanged();
        }

        [UnityTest]
        public IEnumerator SavedScenesHaveTheOriginalPoses()
        {
            yield return Show();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            yield return Wait(5);
            Assert.IsTrue(Preview.IsOn);
            Assert.IsFalse(SceneManager.GetActiveScene().isDirty);
            AssertMoved(Body);
            EditorSceneManager.OpenScene(kScene);
            Assert.IsFalse(Preview.IsOn, "The old scene is closed.");
            AssertUnchanged();
        }

        [UnityTest]
        public IEnumerator AppliedPrefabsHaveTheOriginalPoses()
        {
            Body.GetComponentInChildren<YaspChain>().Gravity = 0.9f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(Body.GetComponentInChildren<YaspChain>());
            yield return Show();
            PrefabUtility.ApplyPrefabInstance(Body.gameObject, InteractionMode.AutomatedAction);
            Preview.Stop();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(kPrefab);
            Assert.AreEqual(0.9f, prefab.GetComponentInChildren<YaspChain>().Gravity.Value);
            Assert.AreEqual(SessionState.GetString(kOriginal, ""), Write(prefab.transform));
            Assert.AreEqual(SessionState.GetString(kOriginal, ""), Write(Body));
        }

        [UnityTest]
        public IEnumerator WorksInPrefabMode()
        {
            PrefabStage stage = PrefabStageUtility.OpenPrefab(kPrefab);
            Transform root = stage.prefabContentsRoot.transform;
            yield return null;
            Selection.activeGameObject = root.GetComponentInChildren<YaspChain>().gameObject;
            yield return null;
            Preview.Show(root);
            yield return Wait(30);
            AssertMoved(root);
            Assert.IsFalse(stage.scene.isDirty);
            StageUtility.GoToMainStage();
            yield return WaitForEnd();
            Assert.AreEqual(SessionState.GetString(kOriginal, ""), Write(AssetDatabase.LoadAssetAtPath<GameObject>(kPrefab).transform));
            AssertUnchanged();
        }

        [UnityTest]
        public IEnumerator PlayModeEndsIt()
        {
            yield return Show();
            yield return new EnterPlayMode();
            Assert.IsFalse(Preview.IsOn);
            Assert.AreEqual(PreviewObstacle.PlayMode, CharacterPreview.FindObstacle(Body));
            Assert.IsFalse(AnimationMode.InAnimationMode());
            yield return new ExitPlayMode();
            AssertUnchanged();
        }

        [UnityTest]
        public IEnumerator ReloadingScriptsEndsIt()
        {
            yield return Show();
            EditorUtility.RequestScriptReload();
            yield return new WaitForDomainReload();
            Assert.IsFalse(Preview.IsOn);
            Assert.IsFalse(AnimationMode.InAnimationMode());
            AssertUnchanged();
        }

        [UnityTest]
        public IEnumerator DeletedCharactersComeBackInTheirOriginalPose()
        {
            yield return Show();
            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(Body.gameObject);
            yield return WaitForEnd();
            Undo.PerformUndo();
            Assert.AreEqual(SessionState.GetString(kOriginal, ""), Write(Body));
        }

        // A script that shows an animation without asking. Its poses count as those of the preview.
        [UnityTest]
        public IEnumerator NothingIsLeftBehindByAnAnimation()
        {
            var clip = new AnimationClip();
            Transform bone = Body.GetComponentInChildren<YaspChain>().transform.GetChild(0);
            foreach (Transform animated in new[] { bone, Body.GetChild(0) })
                clip.SetCurve(AnimationUtility.CalculateTransformPath(animated, Body), typeof(Transform), "localEulerAngles.z", AnimationCurve.Constant(0f, 1f, 70f));
            yield return Show();
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(Body.gameObject, clip, 0.5f);
            AnimationMode.EndSampling();
            Assert.AreEqual(70f, Body.GetChild(0).localEulerAngles.z, 0.01f);
            yield return Wait(3);
            Assert.IsTrue(Preview.IsOn);
            Preview.Stop();
            AssertUnchanged();
            Object.DestroyImmediate(clip);
        }

        [UnityTest]
        public IEnumerator SettingsChangeWhileItRuns()
        {
            yield return Show();
            Undo.IncrementCurrentGroup();
            YaspChain chain = Body.GetComponentInChildren<YaspChain>();
            YaspTool.Write(chain, "tipOffset", Vector3.up);
            yield return Wait(3);
            Assert.IsTrue(Preview.IsOn);
            Undo.PerformUndo();
            Assert.AreEqual(Vector3.zero, chain.TipOffset);
            yield return Wait(3);
            Assert.IsTrue(Preview.IsOn);
            AssertMoved(Body);
            YaspTool.Write(chain, "tipOffset", Vector3.up);
            yield return Wait(3);
            Preview.Stop();
            Assert.AreEqual(Vector3.up, chain.TipOffset);
            Assert.AreEqual(SessionState.GetString(kOriginal, ""), Write(Body));
        }

        [UnityTest]
        public IEnumerator ActivateWorksWhileItRuns([Values] bool undoWhileItRuns)
        {
            Transform hat = new GameObject("Hat").transform;
            hat.SetParent(Body, false);
            hat.localPosition = new Vector3(1f, 2f, 3f);
            var constraint = hat.gameObject.AddComponent<YaspParentConstraint>();
            constraint.Sources.Add(new ConstraintSource(Body.GetComponentInChildren<YaspChain>().transform.GetChild(0)));
            constraint.Active = false;
            Vector3 expected = ConstraintActivation.Find(constraint).SourceOffsets[0].Position;
            string original = Write(Body);
            yield return Show();

            Undo.IncrementCurrentGroup();
            var editor = (YaspConstraintEditor)UnityEditor.Editor.CreateEditor(constraint);
            editor.Activate();
            Object.DestroyImmediate(editor);
            yield return Wait(5);
            Assert.IsTrue(Preview.IsOn);
            Assert.AreNotEqual(original, Write(Body), "Nothing moves.");
            Assert.IsTrue(constraint.Active);
            Assert.AreEqual(expected, constraint.Sources[0].PositionOffset);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), constraint.RestPosition);

            if (!undoWhileItRuns) Preview.Stop();
            Undo.PerformUndo();
            Assert.IsFalse(constraint.Active);
            Assert.AreEqual(Vector3.zero, constraint.Sources[0].PositionOffset);
            yield return Wait(5);
            Assert.AreEqual(undoWhileItRuns, Preview.IsOn);
            Preview.Stop();
            Assert.AreEqual(original, Write(Body));
        }

        [UnityTest]
        public IEnumerator HearsAboutAddedComponents()
        {
            yield return Show();
            Transform head = Body.GetChild(0);
            var other = new GameObject("Tail");
            other.transform.SetParent(head, false);
            var tip = new GameObject("Tail tip");
            tip.transform.SetParent(other.transform, false);
            tip.transform.localPosition = Vector3.up;
            yield return Wait(3);
            Undo.AddComponent<YaspChain>(other).Gravity = 1f;
            for (int i = 0; i < 60 && other.transform.localRotation == Quaternion.identity; i++) yield return null;
            Assert.AreNotEqual(Quaternion.identity, other.transform.localRotation);
            Preview.Stop();
            Assert.AreEqual(Quaternion.identity, other.transform.localRotation);
        }

        // Often the character and what is around it are in scenes of their own. Play Mode doesn't look at scenes either.
        [Test]
        public void WindsAndGlobalCollidersOfOtherScenesAreThere([Values] bool wind)
        {
            Scene own = SceneManager.GetActiveScene();
            Transform end = PrepareEnd(Body);
            Preview.Show(Body);
            PlayFrames(300);
            Vector3 without = end.position;
            Preview.Stop();

            Scene other = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(own);
            SceneManager.MoveGameObjectToScene(NewThing(wind, without), other);
            Preview.Show(Body);
            PlayFrames(300);
            Assert.Greater(Vector3.Distance(without, end.position), 0.28f);

            EditorSceneManager.CloseScene(other, true);
            PlayFrames(300);
            Assert.IsTrue(Preview.IsOn, "It isn't the scene of the character.");
            Assert.Less(Vector3.Distance(without, end.position), 0.05f, "Closed:");
            Preview.Stop();
            Assert.AreEqual(SessionState.GetString(kOriginal, ""), Write(Body));
        }

        // The scenes behind it aren't part of the prefab.
        [UnityTest]
        public IEnumerator AnOpenPrefabIsAlone([Values] bool wind)
        {
            Transform end = PrepareEnd(Body);
            Preview.Show(Body);
            PlayFrames(300);
            Vector3 without = end.position;
            Preview.Stop();
            NewThing(wind, without);
            Preview.Show(Body);
            PlayFrames(300);
            Assert.Greater(Vector3.Distance(without, end.position), 0.28f, "In its own scene:");
            Preview.Stop();

            PrefabStage stage = PrefabStageUtility.OpenPrefab(kPrefab);
            yield return null;
            Transform root = stage.prefabContentsRoot.transform;
            end = PrepareEnd(root);
            Preview.Show(root);
            PlayFrames(300);
            Assert.Less(Vector3.Distance(without, end.position), 1e-3f, "In the prefab:");
            Preview.Stop();
            // Nothing asks whether to save it.
            stage.ClearDirtiness();
        }

        [Test]
        public void EveryComponentHasTheButton(
            [Values(typeof(YaspChain), typeof(YaspCollider), typeof(YaspParentConstraint))] Type type)
        {
            Component component = Body.gameObject.AddComponent(type);
            UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(component);
            Assert.AreEqual(1, editor.CreateInspectorGUI().Query<PreviewButton>().ToList().Count);
            Object.DestroyImmediate(editor);
        }

        // The last bone. Without a radius the chain doesn't collide.
        private static Transform PrepareEnd(Transform body)
        {
            YaspChain chain = body.GetComponentInChildren<YaspChain>();
            chain.Radius = 0.05f;
            return chain.transform.GetChild(0).GetChild(0);
        }

        // Something that is felt from far away, or is in the way of the last bone.
        private static GameObject NewThing(bool wind, Vector3 place)
        {
            var thing = new GameObject("Thing");
            thing.transform.position = place;
            if (wind)
            {
                var blowing = thing.AddComponent<YaspWind>();
                blowing.Strength = 1f;
                blowing.Turbulence = 0f;
            }
            else
            {
                var ball = thing.AddComponent<YaspCollider>();
                ball.Radius = 0.3f;
                ball.IsGlobal = true;
            }
            return thing;
        }

        // Without waiting for Unity.
        private static void PlayFrames(int count)
        {
            for (int i = 0; i < count; i++) Preview.Advance(1f / 60f);
        }

        private static IEnumerator Show()
        {
            Selection.activeGameObject = Body.GetComponentInChildren<YaspChain>().gameObject;
            yield return null;
            Preview.Show(Body);
            // Test runs without a window can be a lot faster than the steps of the simulation.
            double end = EditorApplication.timeSinceStartup + 0.5;
            while (EditorApplication.timeSinceStartup < end) yield return null;
            Assert.IsTrue(Preview.IsOn);
            AssertMoved(Body);
        }

        private static IEnumerator Wait(int frames)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        private static IEnumerator WaitForEnd()
        {
            for (int i = 0; i < 20 && Preview.IsOn; i++) yield return null;
            Assert.IsFalse(Preview.IsOn);
        }

        private static void AssertUnchanged()
        {
            Assert.IsFalse(SceneManager.GetActiveScene().isDirty, "The scene would have to be saved.");
            Assert.IsFalse(PrefabUtility.HasPrefabInstanceAnyOverrides(Body.gameObject, false), "Prefab overrides: " + string.Join(", ",
                PrefabUtility.GetPropertyModifications(Body.gameObject).Where(change => !PrefabUtility.IsDefaultOverride(change))
                    .Select(change => $"{change.target.name} {change.propertyPath} {change.value}")));
            Assert.AreEqual(SessionState.GetString(kOriginal, ""), Write(Body));
        }

        private static void AssertMoved(Transform body) => Assert.AreNotEqual(SessionState.GetString(kOriginal, ""), Write(body), "Nothing moves.");

        // Without references to other objects, as those have numbers that change.
        private static string Write(Transform body) => string.Join("\n", body.GetComponentsInChildren<Transform>(true).Select(WriteBone));

        private static string WriteBone(Transform bone)
        {
            using var serialized = new SerializedObject(bone);
            string Number(string path) => serialized.FindProperty(path).floatValue.ToString("R");
            return bone.name + " " + string.Join(" ", new[]
            {
                "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
                "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
                "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z",
                "m_LocalEulerAnglesHint.x", "m_LocalEulerAnglesHint.y", "m_LocalEulerAnglesHint.z"
            }.Select(Number));
        }
    }
}
