using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.LowLevel;
using UnityEngine.Playables;
using UnityEngine.PlayerLoop;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // All of PosedBonesTests again while a real Animator moves the same bones, and where BeforeSimulate is in the player loop of Unity.
    public class PosedOverAnimatorTests : PosedBonesTests
    {
        private readonly List<PlayableGraph> _graphs = new List<PlayableGraph>();

        [TearDown]
        public void StopAnimations()
        {
            foreach (PlayableGraph graph in _graphs)
                if (graph.IsValid()) graph.Destroy();
            _graphs.Clear();
        }

        // Also where the constraints of Unity are, which is a place for packages that have to come before YASP without BeforeSimulate. All look at the
        // same bone. The twin has no chain, so only its Animator moves it.
        [UnityTest]
        public IEnumerator TheAnimatorIsDoneBeforeIt([Values(SimulationTiming.AfterLateUpdate, SimulationTiming.BeforeLateUpdate)] SimulationTiming timing)
        {
            Settings.Timing = timing;
            Character character = NewPosed("Character"), twin = NewPosed("Twin");
            character.Chain.BonesAreAnimated = true;
            Object.DestroyImmediate(twin.Chain);
            var log = new List<string>();
            var read = new List<Quaternion>();
            void Look(string from)
            {
                if (twin.Hair[1] == null) return;   // the frame in which CleanUp destroys it still runs to its end
                log.Add(from);
                read.Add(twin.Hair[1].localRotation);
            }
            TestScript script = NewScript();
            script.OnUpdate = () => Look("Update");
            script.OnLateUpdate = () => Look("LateUpdate");
            float apart = 0f;
            YaspSimulation.BeforeSimulate += () =>
            {
                Look("Before");
                apart = math.max(apart, Apart(twin.Hair[1].localRotation, character.Hair[1].localRotation));
            };
            yield return null;
            InsertAfterConstraints(() => Look("Constraints"));
            yield return null;
            yield return null;

            string[] expected = timing == SimulationTiming.AfterLateUpdate
                ? new[] { "Constraints", "LateUpdate", "Before", "Update" }
                : new[] { "Constraints", "Before", "LateUpdate", "Update" };
            Quaternion last = twin.Hair[1].localRotation;
            for (int i = 0; i < 10; i++)
            {
                log.Clear();
                read.Clear();
                yield return null;
                CollectionAssert.AreEqual(expected, log);
                // It turns by 0.15° in a frame.
                Assert.Greater(Apart(last, read[0]), 0.1f, "The Animator comes first.");
                foreach (Quaternion rotation in read) Assert.AreEqual(read[0], rotation);
                last = read[0];
            }
            Assert.Less(apart, 0.01f, "BeforeSimulate gets the pose of the Animator.");
        }

        // Turns the bones by 90 degrees in 10 seconds.
        private protected override void Animate(Character character)
        {
            var clip = Track(new AnimationClip());
            string path = "Head";
            foreach (Transform bone in character.Hair)
            {
                path += "/" + bone.name;
                clip.SetCurve(path, typeof(Transform), "localEulerAngles.x", AnimationCurve.Linear(0f, 0f, 10f, 90f));
                clip.SetCurve(path, typeof(Transform), "localEulerAngles.y", AnimationCurve.Constant(0f, 10f, 0f));
                clip.SetCurve(path, typeof(Transform), "localEulerAngles.z", AnimationCurve.Constant(0f, 10f, 0f));
            }
            var animator = character.Body.gameObject.AddComponent<Animator>();
            AnimationPlayableUtilities.PlayClip(animator, clip, out PlayableGraph graph);
            _graphs.Add(graph);
        }

        // CleanUp puts the loop back.
        private static void InsertAfterConstraints(PlayerLoopSystem.UpdateFunction update)
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            int phase = Array.FindIndex(loop.subSystemList, system => system.type == typeof(PreLateUpdate));
            var systems = new List<PlayerLoopSystem>(loop.subSystemList[phase].subSystemList);
            int place = systems.FindIndex(system => system.type == typeof(PreLateUpdate.ConstraintManagerUpdate));
            Assert.GreaterOrEqual(place, 0, "The constraints aren't in the loop.");
            systems.Insert(place + 1, new PlayerLoopSystem { type = typeof(PosedOverAnimatorTests), updateDelegate = update });
            loop.subSystemList[phase].subSystemList = systems.ToArray();
            PlayerLoop.SetPlayerLoop(loop);
        }
    }
}
