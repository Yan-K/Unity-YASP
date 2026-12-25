using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // What Test Motion plays of an Animator Controller. State Machine Behaviours are scripts, which can do anything, also to the project,
    // so a controller that has some is played as a copy without them. The controller itself and everything in it stay as they are.
    internal sealed class ControllerCopy : IDisposable
    {
        private readonly List<Object> _made = new List<Object>();

        // The copy of each one, from all layers.
        private readonly Dictionary<AnimatorStateMachine, AnimatorStateMachine> _machines = new Dictionary<AnimatorStateMachine, AnimatorStateMachine>();
        private readonly Dictionary<AnimatorState, AnimatorState> _states = new Dictionary<AnimatorState, AnimatorState>();

        public ControllerCopy(RuntimeAnimatorController controller) => Played = WithoutScripts(controller);

        // The controller itself when it has no scripts.
        public RuntimeAnimatorController Played { get; }

        public void Dispose()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private RuntimeAnimatorController WithoutScripts(RuntimeAnimatorController controller)
        {
            if (controller is AnimatorController own && own.GetBehaviours<StateMachineBehaviour>().Length > 0) return Copy(own);
            if (!(controller is AnimatorOverrideController changed)) return controller;

            RuntimeAnimatorController original = changed.runtimeAnimatorController, played = WithoutScripts(original);
            if (played == original) return changed;
            var clips = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            changed.GetOverrides(clips);
            AnimatorOverrideController copy = Keep(new AnimatorOverrideController(played), changed.name);
            copy.ApplyOverrides(clips);
            return copy;
        }

        private AnimatorController Copy(AnimatorController controller)
        {
            // All states first, as transitions can lead to any of them.
            AnimatorControllerLayer[] layers = controller.layers;
            foreach (AnimatorControllerLayer layer in layers) Add(layer.stateMachine);
            foreach (KeyValuePair<AnimatorStateMachine, AnimatorStateMachine> machine in _machines) Fill(machine.Key, machine.Value);
            foreach (KeyValuePair<AnimatorState, AnimatorState> state in _states) state.Value.transitions = Copy(state.Key.transitions);
            AnimatorController copy = Clone(controller);
            copy.layers = Array.ConvertAll(layers, Copy);
            return copy;
        }

        private void Add(AnimatorStateMachine machine)
        {
            if (machine == null || _machines.ContainsKey(machine)) return;
            _machines.Add(machine, Keep(new AnimatorStateMachine(), machine.name));
            foreach (ChildAnimatorState child in machine.states)
            {
                if (child.state == null || _states.ContainsKey(child.state)) continue;
                AnimatorState copy = Clone(child.state);
                copy.behaviours = Array.Empty<StateMachineBehaviour>();
                _states.Add(child.state, copy);
            }
            foreach (ChildAnimatorStateMachine child in machine.stateMachines) Add(child.stateMachine);
        }

        // Everything but the scripts and where things are in the Animator window.
        private void Fill(AnimatorStateMachine machine, AnimatorStateMachine copy)
        {
            var states = new List<ChildAnimatorState>();
            foreach (ChildAnimatorState child in machine.states)
                if (child.state != null) states.Add(new ChildAnimatorState { state = _states[child.state] });
            copy.states = states.ToArray();

            var machines = new List<ChildAnimatorStateMachine>();
            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                if (child.stateMachine != null) machines.Add(new ChildAnimatorStateMachine { stateMachine = _machines[child.stateMachine] });
            copy.stateMachines = machines.ToArray();
            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                if (child.stateMachine != null)
                    copy.SetStateMachineTransitions(_machines[child.stateMachine], Copy(machine.GetStateMachineTransitions(child.stateMachine)));

            if (machine.defaultState != null) copy.defaultState = Find(_states, machine.defaultState);
            copy.anyStateTransitions = Copy(machine.anyStateTransitions);
            copy.entryTransitions = Copy(machine.entryTransitions);
        }

        private T[] Copy<T>(T[] transitions) where T : AnimatorTransitionBase, new()
        {
            var copies = new List<T>();
            foreach (T transition in transitions)
            {
                if (transition == null) continue;
                T copy = Clone(transition);
                copy.destinationState = Find(_states, transition.destinationState);
                copy.destinationStateMachine = Find(_machines, transition.destinationStateMachine);
                copies.Add(copy);
            }
            return copies.ToArray();
        }

        private AnimatorControllerLayer Copy(AnimatorControllerLayer layer)
        {
            var copy = new AnimatorControllerLayer
            {
                name = layer.name,
                stateMachine = Find(_machines, layer.stateMachine),
                avatarMask = layer.avatarMask,
                blendingMode = layer.blendingMode,
                syncedLayerIndex = layer.syncedLayerIndex,
                iKPass = layer.iKPass,
                defaultWeight = layer.defaultWeight,
                syncedLayerAffectsTiming = layer.syncedLayerAffectsTiming
            };
            // What a synced layer plays instead, in the states of the other layer.
            foreach (KeyValuePair<AnimatorState, AnimatorState> state in _states)
            {
                Motion motion = layer.GetOverrideMotion(state.Key);
                if (motion != null) copy.SetOverrideMotion(state.Value, motion);
            }
            return copy;
        }

        // With all its settings. Motions have no scripts, so the copy plays the same ones. Instantiate logs an assertion for a state with
        // scripts, as it would copy them too.
        private T Clone<T>(T original) where T : Object, new()
        {
            var copy = new T();
            EditorUtility.CopySerialized(original, copy);
            return Keep(copy, original.name);
        }

        // The names count: states and layers are found by them.
        private T Keep<T>(T made, string name) where T : Object
        {
            made.name = name;
            made.hideFlags = HideFlags.HideAndDontSave;
            _made.Add(made);
            return made;
        }

        private static T Find<T>(Dictionary<T, T> copies, T original) where T : Object =>
            original != null && copies.TryGetValue(original, out T copy) ? copy : null;
    }
}
