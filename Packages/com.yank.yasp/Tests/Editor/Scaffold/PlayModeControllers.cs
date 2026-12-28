using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using YanK.Yasp.Tests.Driver;

namespace YanK.Yasp.Editor.Tests
{
    // Makes the Animator Controllers of AnimatorSwitchingTests, whose assembly can't reach the Editor.
    [InitializeOnLoad]
    internal static class PlayModeControllers
    {
        static PlayModeControllers() => AnimatorSwitchingTests.NewController = New;

        private static RuntimeAnimatorController New(AnimationClip[] clips, bool writeDefaults)
        {
            var controller = new AnimatorController();
            controller.AddLayer("Base");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            foreach (AnimationClip clip in clips)
            {
                AnimatorState state = machine.AddState(clip.name);
                state.motion = clip;
                state.writeDefaultValues = writeDefaults;
            }
            return controller;
        }
    }
}
