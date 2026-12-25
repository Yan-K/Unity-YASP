using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    public class AnimatorOutputCheckTests : SceneFixture
    {
        [Test]
        public void NothingToSayWhenEverythingWorks()
        {
            YaspAnimatorOutput output = NewOutput("Angle");
            AssertHints(output);

            // An override has the parameters of the controller below it.
            output.Animator.runtimeAnimatorController = Track(new AnimatorOverrideController(output.Animator.runtimeAnimatorController));
            AssertHints(output);
            output.AngleParameter = "Other";
            AssertHints(output, UiText.MissingParameter("Other"));
        }

        [Test]
        public void EmptyFieldsSpeakForThemselves()
        {
            AssertHints(New("Output").gameObject.AddComponent<YaspAnimatorOutput>());
            YaspAnimatorOutput output = NewOutput("");
            AssertHints(output);
            output.AngleParameter = "Angle";
            output.Animator = null;
            AssertHints(output);
        }

        [Test]
        public void ParametersHaveToBeFloats()
        {
            YaspAnimatorOutput output = NewOutput("Bool");
            output.StretchParameter = "Missing";
            output.SquashParameter = "Missing";
            AssertHints(output, UiText.NotAFloat("Bool"), UiText.MissingParameter("Missing"));
        }

        [Test]
        public void GrabbedAndPosedHaveToBeBools()
        {
            YaspAnimatorOutput output = NewOutput("Angle");
            output.GrabbedParameter = "Bool";
            output.PosedParameter = "Bool";
            AssertHints(output);
            output.GrabbedParameter = "Angle";
            output.PosedParameter = "Missing";
            AssertHints(output, UiText.NotABool("Angle"), UiText.MissingBool("Missing"));

            // A Bool for a number is wrong too.
            output.AngleParameter = "Bool";
            output.GrabbedParameter = output.PosedParameter = "";
            AssertHints(output, UiText.NotAFloat("Bool"));
        }

        [Test]
        public void TheAnimatorNeedsAController()
        {
            YaspAnimatorOutput output = NewOutput("Angle");
            output.Animator.runtimeAnimatorController = null;
            AssertHints(output, UiText.NoController);
        }

        [Test]
        public void TheAnimatorHasToBeOn()
        {
            YaspAnimatorOutput output = NewOutput("Angle");
            output.Animator.enabled = false;
            AssertHints(output, UiText.AnimatorIsOff);
            output.Animator.enabled = true;
            output.Animator.gameObject.SetActive(false);
            AssertHints(output, UiText.AnimatorIsOff);

            // As when somebody hides the character.
            output.gameObject.SetActive(false);
            AssertHints(output);
        }

        [Test]
        public void NewerDataIsLeftAlone()
        {
            YaspAnimatorOutput output = NewOutput("Missing");
            DataVersionTests.MakeNewer(output);
            AssertHints(output);
        }

        [Test]
        public void SeveralComponentsShareAHint()
        {
            YaspAnimatorOutput first = NewOutput("Missing"), second = NewOutput("Angle"), third = NewOutput("Missing");
            SetupHint hint = AnimatorOutputCheck.Run(new[] { first, second, third }).Single();
            CollectionAssert.AreEqual(new[] { first, third }, hint.Links);
            CollectionAssert.IsEmpty(AnimatorOutputCheck.Run(new[] { first }).Single().Links);
        }

        [Test]
        public void OnlyFloatsThatAllAnimatorsHaveCanBeChosen()
        {
            Animator first = NewAnimator("Angle", "Ear/Angle", "Tail"), second = NewAnimator("Tail", "Angle");
            Animator empty = New("Empty").gameObject.AddComponent<Animator>();
            CollectionAssert.AreEqual(new[] { "Angle", "Ear/Angle", "Tail" }, AnimatorParameters.FindFloats(new[] { first }));
            CollectionAssert.AreEqual(new[] { "Angle", "Tail" }, AnimatorParameters.FindFloats(new[] { first, empty, second, null, first }));
            CollectionAssert.IsEmpty(AnimatorParameters.FindFloats(new[] { empty, null }));
        }

        [Test]
        public void ForGrabbedAndPosedOnlyBoolsCanBeChosen()
        {
            Animator first = NewAnimator("Angle"), second = NewAnimator("Tail");
            const AnimatorControllerParameterType kBool = AnimatorControllerParameterType.Bool;
            CollectionAssert.AreEqual(new[] { "Bool" }, AnimatorParameters.FindAll(new[] { first }, kBool));
            ((AnimatorController)first.runtimeAnimatorController).AddParameter("Held", kBool);
            CollectionAssert.AreEqual(new[] { "Bool", "Held" }, AnimatorParameters.FindAll(new[] { first }, kBool));
            CollectionAssert.AreEqual(new[] { "Bool" }, AnimatorParameters.FindAll(new[] { first, second }, kBool));
            CollectionAssert.AreEqual(new[] { "Angle" }, AnimatorParameters.FindAll(new[] { first }, AnimatorControllerParameterType.Float));
        }

        private YaspAnimatorOutput NewOutput(string parameter)
        {
            var output = New("Output").gameObject.AddComponent<YaspAnimatorOutput>();
            output.Animator = NewAnimator("Angle");
            output.AngleParameter = parameter;
            return output;
        }

        private Animator NewAnimator(params string[] floats)
        {
            AnimatorController controller = Track(new AnimatorController());
            // Without one it isn't valid, and then it can't be overridden.
            controller.AddLayer("Base");
            foreach (string name in floats) controller.AddParameter(name, AnimatorControllerParameterType.Float);
            controller.AddParameter("Bool", AnimatorControllerParameterType.Bool);
            var animator = New("Body").gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            return animator;
        }

        private static void AssertHints(YaspAnimatorOutput output, params string[] expected)
        {
            List<SetupHint> hints = AnimatorOutputCheck.Run(new[] { output });
            CollectionAssert.AreEqual(expected, hints.Select(hint => hint.Text));
        }
    }
}
