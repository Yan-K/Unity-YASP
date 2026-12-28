using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;
using YanK.Yasp.Tests.Behaviours;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // Test Motion with an Animator Controller: it plays on a copy, and only the poses of the animated bones reach the character. Only in
    // Unity, which plays the controller.
    public class ControllerMotionTests : SceneFixture
    {
        private Transform _character, _hips, _spine, _hair;
        private AnimatorController _controller;
        private LocalPose _spineRest;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _character = New("Character");
            _character.gameObject.AddComponent<Animator>();
            _hips = New("Hips", _character);
            _spine = New("Spine", _hips);
            _spine.localPosition = new Vector3(0f, 0.5f, 0f);
            _hair = New("Hair", _spine);
            _spineRest = PreviewPoses.Read(_spine);

            AnimationClip clip = Track(new AnimationClip());
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Hips/Spine", typeof(Transform), "m_LocalPosition.x"), AnimationCurve.Linear(0f, 0f, 1f, 1f));
            // Unity plays a position that has a curve for one axis with 0 on the others, so clips have all three, as from the Animation window.
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Hips/Spine", typeof(Transform), "m_LocalPosition.y"), AnimationCurve.Constant(0f, 1f, 0.5f));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Hips/Spine", typeof(Transform), "m_LocalPosition.z"), AnimationCurve.Constant(0f, 1f, 0f));
            // Not a bone, which must never reach the character.
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Hips/Spine/Hair", typeof(GameObject), "m_IsActive"), AnimationCurve.Constant(0f, 1f, 0f));
            _controller = Track(new AnimatorController());
            _controller.AddLayer("Base");
            _controller.AddMotion(clip);
        }

        [TearDown]
        public void StopPreview() => Preview.Stop();

        // The others can still be moved during the preview.
        [Test]
        public void OnlyTheAnimatedBonesAreMarked()
        {
            using var motion = new ControllerMotion(_character, _controller);
            CollectionAssert.AreEqual(new[] { _spine }, motion.Objects);
        }

        [Test]
        public void ItPlaysTheClip()
        {
            using var motion = new ControllerMotion(_character, _controller);
            motion.Move(0.1f);
            Assert.AreEqual(0f, _spine.localPosition.x, 1e-4f);
            motion.Move(0.25f);
            Assert.AreEqual(0.25f, _spine.localPosition.x, 1e-3f);
            Assert.AreEqual(0.5f, _spine.localPosition.y, 1e-5f);
        }

        [Test]
        public void NothingButPosesReachesTheCharacter()
        {
            using var motion = new ControllerMotion(_character, _controller);
            for (int i = 0; i < 5; i++) motion.Move(0.1f);
            Assert.IsTrue(_hair.gameObject.activeSelf);
            Assert.AreEqual(Vector3.zero, _character.localPosition);
        }

        [Test]
        public void TheCopyGoesAway([Values] bool restart)
        {
            int scenes = EditorSceneManager.previewSceneCount;
            var motion = new ControllerMotion(_character, _controller);
            motion.Move(0.1f);
            Assert.AreEqual(scenes + 1, EditorSceneManager.previewSceneCount);
            if (restart) motion.Restart();
            else motion.Dispose();
            Assert.AreEqual(scenes, EditorSceneManager.previewSceneCount);
            motion.Dispose();
        }

        // Such as after another model was put in its place.
        [Test]
        public void RestartFindsABoneThatTookThePlaceOfAnother()
        {
            using var motion = new ControllerMotion(_character, _controller);
            motion.Move(0.1f);
            motion.Move(0.25f);
            Transform old = _spine;
            old.name = "Old spine";
            PreviewPoses.Write(old, _spineRest);
            Transform spine = New("Spine", _hips);
            motion.Restart();
            CollectionAssert.AreEqual(new[] { spine }, motion.Objects);
            motion.Move(0.1f);
            motion.Move(0.25f);
            Assert.AreEqual(0.25f, spine.localPosition.x, 1e-3f);
            Assert.AreEqual(0.5f, spine.localPosition.y, 1e-5f);
            Assert.AreEqual(_spineRest, PreviewPoses.Read(old));
        }

        [Test]
        public void RestartFindsBonesThatTheClipAnimatesNow()
        {
            using var motion = new ControllerMotion(_character, _controller);
            motion.Move(0.1f);
            var clip = (AnimationClip)_controller.layers[0].stateMachine.defaultState.motion;
            foreach ((string axis, float value) in new[] { ("x", 3f), ("y", 0f), ("z", 0f) })
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Hips", typeof(Transform), "m_LocalPosition." + axis), AnimationCurve.Constant(0f, 1f, value));
            motion.Restart();
            CollectionAssert.AreEqual(new[] { _hips, _spine }, motion.Objects);
            motion.Move(0.1f);
            Assert.AreEqual(3f, _hips.localPosition.x, 1e-3f);
        }

        // The preview marks what the motion moves now, and gives all of it back.
        [Test]
        public void RestartingThePreviewMovesTheNewBone()
        {
            NewLine(_hips, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            Preview.Show(_character);
            Preview.SetMotion(new ControllerMotion(_character, _controller));
            for (int i = 0; i < 30; i++) Preview.Advance(1f / 60f);
            Assert.Greater(_spine.localPosition.x, 0.3f);
            _spine.name = "Old spine";
            Transform spine = New("Spine", _hips);
            LocalPose rest = PreviewPoses.Read(spine);
            Preview.Restart();
            for (int i = 0; i < 30; i++) Preview.Advance(1f / 60f);
            Assert.Greater(spine.localPosition.x, 0.3f);
            Assert.AreEqual(_spineRest, PreviewPoses.Read(_spine));
            Preview.Stop();
            Assert.AreEqual(rest, PreviewPoses.Read(spine));
            Assert.AreEqual(_spineRest, PreviewPoses.Read(_spine));
        }

        // Its bones get their rest poses back like the others of the preview.
        [Test]
        public void ThePreviewPutsTheBonesBack()
        {
            NewLine(_spine, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            int scenes = EditorSceneManager.previewSceneCount;
            Preview.Show(_character);
            Preview.SetMotion(new ControllerMotion(_character, _controller));
            for (int i = 0; i < 30; i++) Preview.Advance(1f / 60f);
            Assert.Greater(_spine.localPosition.x, 0.3f);
            Preview.Stop();
            Assert.AreEqual(_spineRest, PreviewPoses.Read(_spine));
            Assert.AreEqual(scenes, EditorSceneManager.previewSceneCount, "The copy stays.");
        }

        public enum ScriptOn
        {
            State,
            Layer,
            InnerState,
            InnerMachine,
            SyncedLayer
        }

        // Scripts of the user can do anything, so the preview must not run them, wherever they are in the controller. Apart from that, it
        // plays as it does without them.
        [Test]
        public void ScriptsDoNotRun([Values] ScriptOn on, [Values(typeof(CountingBehaviour), typeof(AlwaysCountingBehaviour))] Type type)
        {
            AddStates(out AnimatorState first, out AnimatorStateMachine inner, out AnimatorState last);
            List<Vector2> without = Play(_controller);
            Assert.IsTrue(without.Any(x => Mathf.Abs(x.x - 3f) < 1e-3f), "It never got to the inner states.");
            Assert.AreEqual(5f, without.Last().x, 1e-3f, "It never got to the last state.");
            Assert.AreEqual(7f, without.Last().y, 1e-3f, "It doesn't play the synced layer.");

            if (on == ScriptOn.State) first.AddStateMachineBehaviour(type);
            else if (on == ScriptOn.Layer) _controller.layers[0].stateMachine.AddStateMachineBehaviour(type);
            else if (on == ScriptOn.InnerState) inner.defaultState.AddStateMachineBehaviour(type);
            else if (on == ScriptOn.InnerMachine) inner.AddStateMachineBehaviour(type);
            else _controller.AddEffectiveStateMachineBehaviour(type, last, 1);
            Assert.IsNotEmpty(_controller.GetBehaviours<CountingBehaviour>());
            CountingBehaviour.Calls = 0;
            CollectionAssert.AreEqual(without, Play(_controller));
            Assert.AreEqual(0, CountingBehaviour.Calls);
        }

        [Test]
        public void ScriptsBelowAnOverrideControllerDoNotRun()
        {
            AddStates(out AnimatorState first, out _, out AnimatorState last);
            first.AddStateMachineBehaviour<AlwaysCountingBehaviour>();
            var changed = Track(new AnimatorOverrideController(_controller));
            changed[(AnimationClip)last.motion] = Constant("Hips/Spine", 9f);
            CountingBehaviour.Calls = 0;
            Assert.AreEqual(9f, Play(changed).Last().x, 1e-3f);
            Assert.AreEqual(0, CountingBehaviour.Calls);
        }

        // Why there is ControllerCopy: 2022.3 runs them in a preview, also without ExecuteAlways. If this is skipped in every version, it
        // isn't needed any more.
        [Test]
        public void UnityRunsScriptsOutsidePlayMode([Values(typeof(CountingBehaviour), typeof(AlwaysCountingBehaviour))] Type type)
        {
            AddStates(out AnimatorState first, out _, out _);
            first.AddStateMachineBehaviour(type);
            CountingBehaviour.Calls = 0;
            PlayableGraph graph = PlayableGraph.Create("Test");
            try
            {
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                AnimationPlayableOutput.Create(graph, "Test", _character.GetComponent<Animator>())
                    .SetSourcePlayable(AnimatorControllerPlayable.Create(graph, _controller));
                for (int i = 0; i < 15; i++) graph.Evaluate(0.1f);
            }
            finally
            {
                graph.Destroy();
            }
            Assert.AreNotEqual(0f, _spine.localPosition.x, "It didn't play.");
            if (CountingBehaviour.Calls == 0) Assert.Ignore("Unity doesn't run them.");
        }

        [Test]
        public void TheControllerStaysAsItIs()
        {
            AddStates(out AnimatorState first, out AnimatorStateMachine inner, out AnimatorState last);
            first.AddStateMachineBehaviour<CountingBehaviour>();
            var own = new Object[] { _controller, _controller.layers[0].stateMachine, inner, first, first.transitions[0], inner.defaultState, last };
            int[] changes = own.Select(EditorUtility.GetDirtyCount).ToArray();
            int states = Resources.FindObjectsOfTypeAll<AnimatorState>().Length, controllers = Resources.FindObjectsOfTypeAll<AnimatorController>().Length;
            Play(_controller);
            CollectionAssert.AreEqual(changes, own.Select(EditorUtility.GetDirtyCount));
            Assert.AreEqual(1, first.behaviours.Length);
            Assert.AreSame(inner, first.transitions[0].destinationStateMachine);
            Assert.AreEqual(states, Resources.FindObjectsOfTypeAll<AnimatorState>().Length, "Copies stay.");
            Assert.AreEqual(controllers, Resources.FindObjectsOfTypeAll<AnimatorController>().Length, "Copies stay.");
        }

        [Test]
        public void ItPlaysTheControllerItselfWithoutScripts()
        {
            var changed = Track(new AnimatorOverrideController(_controller));
            using var copy = new ControllerCopy(_controller);
            using var changedCopy = new ControllerCopy(changed);
            Assert.AreSame(_controller, copy.Played);
            Assert.AreSame(changed, changedCopy.Played);
        }

        // Also the settings that a later version of Unity adds.
        [Test]
        public void CopiedLayersKeepTheirSettings()
        {
            AddStates(out AnimatorState first, out _, out _);
            first.AddStateMachineBehaviour<CountingBehaviour>();
            _controller.AddLayer(new AnimatorControllerLayer
            {
                name = "Other", stateMachine = Track(new AnimatorStateMachine()), avatarMask = Track(new AvatarMask()), blendingMode = AnimatorLayerBlendingMode.Additive,
                defaultWeight = 0.4f, iKPass = true, syncedLayerIndex = 0, syncedLayerAffectsTiming = true
            });
            using var copy = new ControllerCopy(_controller);
            AnimatorControllerLayer[] layers = _controller.layers, copies = ((AnimatorController)copy.Played).layers;
            Assert.AreEqual(3, copies.Length);
            for (int i = 0; i < layers.Length; i++)
                foreach (PropertyInfo setting in typeof(AnimatorControllerLayer).GetProperties())
                    if (setting.PropertyType != typeof(AnimatorStateMachine)) Assert.AreEqual(setting.GetValue(layers[i]), setting.GetValue(copies[i]), setting.Name);
        }

        // Nothing on the copy could receive them, which Unity reports as an error.
        [Test]
        public void EventsOfClipsAreLeftOut()
        {
            var clip = (AnimationClip)_controller.layers[0].stateMachine.defaultState.motion;
            AnimationUtility.SetAnimationEvents(clip, new[] { new AnimationEvent { functionName = "Step", time = 0.2f } });
            using var motion = new ControllerMotion(_character, _controller);
            for (int i = 0; i < 6; i++) motion.Move(0.1f);
            Assert.AreEqual(0.5f, _spine.localPosition.x, 1e-3f);
        }

        // From the clip to a blend tree in an inner state machine, and out of it to the last state, where a synced layer moves the hips.
        private void AddStates(out AnimatorState first, out AnimatorStateMachine inner, out AnimatorState last)
        {
            _controller.AddParameter(new AnimatorControllerParameter { name = "Go", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            _controller.AddParameter(new AnimatorControllerParameter { name = "Blend", type = AnimatorControllerParameterType.Float, defaultFloat = 0.5f });
            AnimatorStateMachine machine = _controller.layers[0].stateMachine;
            first = machine.defaultState;
            inner = machine.AddStateMachine("Inner");
            last = machine.AddState("Last");
            last.motion = Constant("Hips/Spine", 5f);

            var tree = Track(new BlendTree { name = "Tree", blendParameter = "Blend", useAutomaticThresholds = false });
            tree.AddChild(Constant("Hips/Spine", 2f), 0f);
            tree.AddChild(Constant("Hips/Spine", 4f), 1f);
            AnimatorState blended = inner.AddState("Blended");
            blended.motion = tree;
            inner.defaultState = blended;

            GoAfter(0.3f, first.AddTransition(inner));
            GoAfter(0.3f, blended.AddExitTransition());
            machine.AddStateMachineTransition(inner, last).AddCondition(AnimatorConditionMode.If, 0f, "Go");
            AnimatorState never = machine.AddState("Never");
            never.motion = Constant("Hips/Spine", -1f);
            machine.AddAnyStateTransition(never).AddCondition(AnimatorConditionMode.IfNot, 0f, "Go");

            var synced = new AnimatorControllerLayer { name = "Synced", stateMachine = Track(new AnimatorStateMachine()), syncedLayerIndex = 0, defaultWeight = 1f };
            synced.SetOverrideMotion(last, Constant("Hips", 7f));
            _controller.AddLayer(synced);
        }

        private static void GoAfter(float exitTime, AnimatorStateTransition transition)
        {
            transition.hasExitTime = true;
            transition.exitTime = exitTime;
            transition.duration = 0f;
        }

        // Moves the object to x. A second long.
        private AnimationClip Constant(string path, float x)
        {
            AnimationClip clip = Track(new AnimationClip { name = path + " " + x });
            foreach ((string axis, float value) in new[] { ("x", x), ("y", 0f), ("z", 0f) })
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition." + axis), AnimationCurve.Constant(0f, 1f, value));
            return clip;
        }

        // Where the spine and the hips are in each step of one and a half seconds, from the rest pose.
        private List<Vector2> Play(RuntimeAnimatorController controller)
        {
            PreviewPoses.Write(_spine, _spineRest);
            _hips.localPosition = Vector3.zero;
            var steps = new List<Vector2>();
            using var motion = new ControllerMotion(_character, controller);
            for (int i = 0; i < 30; i++)
            {
                motion.Move(0.05f);
                steps.Add(new Vector2(_spine.localPosition.x, _hips.localPosition.x));
            }
            return steps;
        }

        [Test]
        public void TheTopIsTheObjectWithTheAnimator()
        {
            Assert.AreSame(_character, ControllerMotion.TopOf(_character));
            Transform wrapper = New("Wrapper");
            _character.SetParent(wrapper, false);
            Assert.AreSame(_character, ControllerMotion.TopOf(wrapper));
            Transform plain = New("Plain");
            Assert.AreSame(plain, ControllerMotion.TopOf(plain));
            Assert.IsNull(ControllerMotion.TopOf(null));
        }
    }
}
