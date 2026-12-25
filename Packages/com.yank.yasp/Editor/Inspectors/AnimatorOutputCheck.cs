using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Finds out why an Animator wouldn't get a value. The component itself says nothing about it, as it would do so every frame.
    internal static class AnimatorOutputCheck
    {
        public static List<SetupHint> Run(IReadOnlyList<YaspAnimatorOutput> outputs)
        {
            var hints = new List<SetupHint>();
            foreach (YaspAnimatorOutput output in outputs)
            {
                if (output == null || output.IsFromNewerVersion) continue;
                foreach ((string text, string shortText) in Find(output))
                {
                    // The same hint for several components is only one.
                    SetupHint hint = hints.Find(other => other.Text == text);
                    if (hint == null) hints.Add(hint = new SetupHint(text, shortText));
                    if (outputs.Count > 1) hint.Links.Add(output);
                }
            }
            return hints;
        }

        // Nothing about empty fields, as anybody can see those.
        private static IEnumerable<(string Text, string Short)> Find(YaspAnimatorOutput output)
        {
            Animator animator = output.Animator;
            if (animator == null) yield break;
            if (animator.runtimeAnimatorController == null)
            {
                yield return (UiText.NoController, UiText.NoControllerShort);
                yield break;
            }
            if (IsOff(animator, output)) yield return (UiText.AnimatorIsOff, UiText.AnimatorIsOffShort);

            AnimatorControllerParameter[] parameters = AnimatorParameters.Find(animator);
            if (parameters == null) yield break;
            const AnimatorControllerParameterType kFloat = AnimatorControllerParameterType.Float, kBool = AnimatorControllerParameterType.Bool;
            var wanted = new[]
            {
                (output.AngleParameter, kFloat), (output.StretchParameter, kFloat), (output.SquashParameter, kFloat),
                (output.GrabbedParameter, kBool), (output.PosedParameter, kBool)
            };
            foreach ((string name, AnimatorControllerParameterType type) in wanted.Distinct())
            {
                if (name == "") continue;
                AnimatorControllerParameter parameter = parameters.FirstOrDefault(other => other.name == name);
                if (parameter == null)
                    yield return (type == kFloat ? UiText.MissingParameter(name) : UiText.MissingBool(name), UiText.MissingParameterShort(name));
                else if (parameter.type != type)
                    yield return type == kFloat ? (UiText.NotAFloat(name), UiText.NotAFloatShort(name)) : (UiText.NotABool(name), UiText.NotABoolShort(name));
            }
        }

        // When both objects are off, it is most likely the whole character. Objects in a prefab file never count as active.
        private static bool IsOff(Animator animator, YaspAnimatorOutput output) =>
            !animator.enabled || (output.gameObject.activeInHierarchy && !animator.gameObject.activeInHierarchy);
    }
}
