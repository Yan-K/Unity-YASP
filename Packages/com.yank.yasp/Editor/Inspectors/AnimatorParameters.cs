using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The parameters that the controller of an Animator has. Animator.parameters only works while the Animator runs.
    internal static class AnimatorParameters
    {
        // Null if they aren't known: without a controller, or with one that isn't an asset of this project.
        public static AnimatorControllerParameter[] Find(Animator animator)
        {
            RuntimeAnimatorController controller = animator != null ? animator.runtimeAnimatorController : null;
            while (controller is AnimatorOverrideController changed) controller = changed.runtimeAnimatorController;
            return controller is AnimatorController asset ? asset.parameters : null;
        }

        // The Float parameters that all of these have, without those whose parameters aren't known.
        public static List<string> FindFloats(IEnumerable<Animator> animators) => FindAll(animators, AnimatorControllerParameterType.Float);

        // The parameters of this type that all of these have, without those whose parameters aren't known.
        public static List<string> FindAll(IEnumerable<Animator> animators, AnimatorControllerParameterType type)
        {
            List<string> names = null;
            foreach (AnimatorControllerParameter[] parameters in animators.Distinct().Select(Find).Where(found => found != null))
            {
                IEnumerable<string> found = parameters.Where(parameter => parameter.type == type).Select(parameter => parameter.name);
                names = names == null ? found.ToList() : names.Intersect(found).ToList();
            }
            return names ?? new List<string>();
        }

        // A component looks up its parameters only once, but while the scene plays somebody can rename them or change their type.
        [InitializeOnLoadMethod]
        private static void LookAgainAfterChanges() => ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream changes) =>
        {
            if (!EditorApplication.isPlaying) return;
            foreach (YaspAnimatorOutput output in Resources.FindObjectsOfTypeAll<YaspAnimatorOutput>()) output.ForgetParameters();
        };
    }
}
