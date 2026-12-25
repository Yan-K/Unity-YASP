using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    // What needs SerializedObject, so only Unity runs these.
    public class AnimatorOutputEditorTests : SceneFixture
    {
        private const string kPrefab = "Assets/YaspAnimatorOutput.prefab";

        [TearDown]
        public void DeletePrefab() => AssetDatabase.DeleteAsset(kPrefab);

        [Test]
        public void NewComponentsFindTheirChainAndAnimator()
        {
            Transform body = New("Body");
            var animator = body.gameObject.AddComponent<Animator>();
            var chain = New("Ear", New("Head", body)).gameObject.AddComponent<YaspChain>();
            var output = chain.gameObject.AddComponent<YaspAnimatorOutput>();
            Assert.AreSame(chain, output.Chain);
            Assert.AreSame(animator, output.Animator);

            var alone = New("Alone").gameObject.AddComponent<YaspAnimatorOutput>();
            Assert.IsTrue(alone.Chain == null && alone.Animator == null);
        }

        [Test]
        public void EveryParameterHasAFieldAndAButton()
        {
            var inspector = Track(UnityEditor.Editor.CreateEditor(NewOutput())).CreateInspectorGUI();
            CollectionAssert.AreEqual(
                new[] { "angleParameter", "stretchParameter", "squashParameter", "grabbedParameter", "posedParameter" },
                inspector.Query<TextField>().ToList().Select(field => field.bindingPath));
            CollectionAssert.AreEqual(
                new[] { "Angle Parameter", "Stretch Parameter", "Squash Parameter", "Grabbed Parameter", "Posed Parameter" },
                inspector.Query<TextField>().ToList().Select(field => field.label));
            string[] floats = { UiText.ChooseParameter, UiText.ChooseParameter, UiText.ChooseParameter };
            CollectionAssert.AreEqual(
                floats.Append(UiText.ChooseBoolParameter).Append(UiText.ChooseBoolParameter),
                inspector.Query<Button>("choose").ToList().Select(button => button.tooltip));
        }

        // Chain and Animator on a card at the top, the parameters in Parameters, with the hints right of its title instead of in a top row.
        [Test]
        public void ParametersAreASectionWithTheHintsInItsTitle()
        {
            var inspector = Track(UnityEditor.Editor.CreateEditor(NewOutput())).CreateInspectorGUI();
            Section parameters = inspector.Q<Section>();
            Assert.AreEqual(UiText.Parameters, parameters.text);
            CollectionAssert.AreEqual(
                new[] { "angleParameter", "stretchParameter", "squashParameter", "grabbedParameter", "posedParameter" },
                parameters.contentContainer.Query<TextField>().ToList().Select(field => field.bindingPath));
            foreach (string path in new[] { "chain", "animator" })
            {
                VisualElement field = inspector.Query<VisualElement>().Where(element => (element as IBindable)?.bindingPath == path).First();
                Assert.IsNotNull(field, path);
                Assert.IsNull(field.GetFirstAncestorOfType<Section>(), path);
            }
            var hints = inspector.Q<SetupHints>();
            Assert.AreSame(parameters, hints.GetFirstAncestorOfType<Section>());
            Assert.IsTrue(parameters.Q<Toggle>(className: Foldout.toggleUssClassName).Contains(hints));
        }

        [Test]
        public void ChoosingChangesAllSelectedObjectsAndCanBeUndone()
        {
            YaspAnimatorOutput first = NewOutput(), second = NewOutput();
            first.AngleParameter = "Before";
            using var serialized = new SerializedObject(new Object[] { first, second });
            Undo.IncrementCurrentGroup();
            YaspAnimatorOutputEditor.Choose(serialized.FindProperty("angleParameter"), "Ear/Angle");
            Assert.AreEqual("Ear/Angle", first.AngleParameter);
            Assert.AreEqual("Ear/Angle", second.AngleParameter);
            Undo.PerformUndo();
            Assert.AreEqual("Before", first.AngleParameter);
            Assert.AreEqual("", second.AngleParameter);
        }

        [Test]
        public void ChoosingIsAnOverrideInAPrefab()
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(NewOutput().gameObject, kPrefab);
            var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
            using var serialized = new SerializedObject(instance.GetComponent<YaspAnimatorOutput>());
            SerializedProperty property = serialized.FindProperty("angleParameter");
            Assert.IsFalse(property.prefabOverride);
            YaspAnimatorOutputEditor.Choose(property, "Angle");
            serialized.Update();
            Assert.IsTrue(property.prefabOverride);
            Assert.AreEqual("", prefab.GetComponent<YaspAnimatorOutput>().AngleParameter);
        }

        private YaspAnimatorOutput NewOutput() => New("Output").gameObject.AddComponent<YaspAnimatorOutput>();
    }
}
