using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace YanK.Yasp.Tests.Driver
{
    // The simulation together with Unity's own animation and with several scenes.
    public class EngineOrderTests : DriverFixture
    {
        private readonly List<PlayableGraph> _graphs = new List<PlayableGraph>();

        [TearDown]
        public void StopAnimations()
        {
            foreach (PlayableGraph graph in _graphs)
                if (graph.IsValid()) graph.Destroy();
            _graphs.Clear();
        }

        // The numbers of AnimatorUpdateMode. One of the names is different in newer versions.
        [UnityTest]
        public IEnumerator ReadsTheAnimatorAndThenTheScriptOfTheSameFrame([Values(0, 1, 2)] int updateMode)
        {
            Time.captureFramerate = 60;
            Character character = NewCharacter();
            character.Chain.BonesAreAnimated = true;
            Animate(character, updateMode);

            // A script that turns the head on top of what the Animator did, like one that looks at the camera.
            Quaternion head = Quaternion.identity;
            Quaternion bone = Quaternion.identity;
            NewScript().OnLateUpdate = () =>
            {
                character.Head.localRotation *= Turned(20f);
                head = character.Head.rotation;
                bone = character.Hair[1].localRotation;
            };
            int checks = 0;
            YaspSimulation.AfterSimulate += () =>
            {
                AssertSame(head, Sim(character.Chain).GetOutputWorld(Node(character.Chain, character.Head)).Rotation, "Head:");
                // In frames without new animation, the bone still has the pose from the simulation. It isn't animated then.
                if (updateMode != 1) AssertSame(bone, Input(character.Chain, character.Hair[1]).Rotation, "Bone:");
                checks++;
            };
            // The fixed frame rate doesn't change the time that one of the modes uses, and without a screen 20 frames take no time.
            float start = Time.unscaledTime;
            for (int i = 0; i < 20 || Time.unscaledTime - start < 0.2f; i++) yield return null;
            Assert.GreaterOrEqual(checks, 19);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, Input(character.Chain, character.Hair[1]).Rotation), 0.01f, "The Animator never ran.");
        }

        // With more frames than fixed updates the Animator skips some of them.
        [UnityTest]
        public IEnumerator FramesWithoutAnimationKeepTheLastAnimatedPose()
        {
            Time.captureFramerate = 240;
            Character character = NewCharacter();
            character.Chain.BonesAreAnimated = true;
            Animate(character, 1);
            for (int i = 0; i < 10; i++) yield return null;

            // The clip only ever turns it forward.
            float last = 0f;
            for (int i = 0; i < 60; i++)
            {
                yield return null;
                float angle = Quaternion.Angle(Quaternion.identity, Input(character.Chain, character.Hair[1]).Rotation);
                Assert.GreaterOrEqual(angle, last - 0.1f);
                last = angle;
            }
        }

        // It writes the first bone in every frame, and nobody can tell that from a script. So that rests in its rest pose like the others, unless
        // Bones Are Animated is on. A new hat rests where a script has put it, as the Animator doesn't know it.
        [UnityTest]
        public IEnumerator TheAnimatorDoesNotMoveTheFirstBone([Values] bool bonesAreAnimated)
        {
            Time.captureFramerate = 60;
            Character character = NewCharacter();
            character.Chain.BonesAreAnimated = bonesAreAnimated;
            var clip = Track(new AnimationClip());
            clip.SetCurve("Head/Hair 1", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 1f, 10f, 11f));
            clip.SetCurve("Head/Hair 1", typeof(Transform), "localPosition.y", AnimationCurve.Constant(0f, 10f, 1f));
            clip.SetCurve("Head/Hair 1", typeof(Transform), "localPosition.z", AnimationCurve.Constant(0f, 10f, 0f));
            Play(character.Body, clip, 0);
            for (int i = 0; i < 10; i++) yield return null;
            // Between the Animator and the simulation of this frame, or after the simulation of the last one.
            if (bonesAreAnimated) Assert.Greater(Input(character.Chain, character.Hair[0]).Position.x, 1.01f, "The Animator never ran.");
            else AssertSame(new Vector3(0f, 1f, 0f), Input(character.Chain, character.Hair[0]).Position);

            Transform[] hat = NewLine(null, "Hat", "Ribbon 1", "Ribbon 2");
            var chain = hat[0].gameObject.AddComponent<YaspChain>();
            hat[0].SetParent(character.Head, false);
            hat[0].localPosition = new Vector3(0f, 0.2f, 0f);
            for (int i = 0; i < 10; i++) yield return null;
            AssertSame(new Vector3(0f, 0.2f, 0f), Input(chain, hat[0]).Position);
            AssertSame(new Vector3(0f, 0.2f, 0f), hat[0].localPosition);
        }

        // Object Is Animated. The twin shows what the Animator does on its own. It also animates the weight, and then it stops.
        [UnityTest]
        public IEnumerator BlendsWithTheAnimator([Values(0, 1, 2)] int updateMode, [Values] bool hasWeight)
        {
            Time.captureFramerate = 60;
            Transform body = New("Body"), target = New("Target", body), twin = New("Twin", body), source = New("Source");
            source.SetPositionAndRotation(new Vector3(3f, 2f, 1f), Turned(60f));
            var constraint = target.gameObject.AddComponent<YaspParentConstraint>();
            constraint.ObjectIsAnimated = true;
            constraint.Weight = 0f;
            constraint.Sources.Add(new ConstraintSource(source));

            var clip = Track(new AnimationClip());
            foreach (string path in new[] { "Target", "Twin" })
            {
                foreach (string axis in new[] { "x", "y", "z" })
                {
                    clip.SetCurve(path, typeof(Transform), "localPosition." + axis, AnimationCurve.Linear(0f, 1f, 10f, 11f));
                    clip.SetCurve(path, typeof(Transform), "localEulerAngles." + axis, AnimationCurve.Linear(0f, 10f, 10f, axis == "x" ? 90f : 10f));
                }
            }
            if (hasWeight) clip.SetCurve("Target", typeof(YaspParentConstraint), "weight", AnimationCurve.Linear(0f, 0.3f, 10f, 1f));
            Play(body, clip, updateMode);

            int checks = 0;
            YaspSimulation.AfterSimulate += () =>
            {
                AssertSame(Vector3.Lerp(twin.localPosition, source.position, constraint.Weight), target.localPosition, "Position:");
                AssertSame(Quaternion.Lerp(twin.localRotation, source.rotation, constraint.Weight), target.localRotation, "Rotation:");
                if (!hasWeight) Assert.AreEqual(twin.localPosition, target.localPosition);
                checks++;
            };
            float start = Time.unscaledTime;
            for (int i = 0; i < 20 || Time.unscaledTime - start < 0.2f; i++) yield return null;
            Assert.Greater(twin.localPosition.x, 1.01f, "The Animator never ran.");
            Assert.AreEqual(hasWeight, constraint.Weight > 0.3f);

            body.GetComponent<Animator>().enabled = false;
            yield return null;
            Vector3 last = twin.localPosition;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(last, twin.localPosition, "The Animator still runs.");
            Assert.GreaterOrEqual(checks, 30);
        }

        // Unity runs LateUpdate of one scene after the other, whatever the execution order of the scripts is.
        [UnityTest]
        public IEnumerator ScriptsInOtherScenesAlsoComeFirst()
        {
            Scene scene = SceneManager.CreateScene("YASP test " + Time.frameCount);
            Character character = NewCharacter();
            TestScript script = NewScript();
            SceneManager.MoveGameObjectToScene(script.gameObject, scene);
            float degrees = 0f;
            script.OnLateUpdate = () => character.Head.localRotation = Turned(degrees += 10f);
            int checks = 0;
            YaspSimulation.AfterSimulate += () =>
            {
                AssertSame(Turned(degrees), Sim(character.Chain).GetOutputWorld(Node(character.Chain, character.Head)).Rotation);
                checks++;
            };
            for (int i = 0; i < 5; i++) yield return null;
            Assert.GreaterOrEqual(checks, 4);
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        [UnityTest]
        public IEnumerator UnloadingASceneRemovesItsCharacters()
        {
            Character stays = NewCharacter();
            for (int round = 0; round < 3; round++)
            {
                Scene scene = SceneManager.CreateScene($"YASP test {Time.frameCount}");
                Character leaves = NewCharacter();
                leaves.Chain.Colliders = new[] { stays.Head.gameObject.AddComponent<YaspCollider>() };
                stays.Chain.Colliders = new[] { leaves.Head.gameObject.AddComponent<YaspCollider>() };
                SceneManager.MoveGameObjectToScene(leaves.Body.gameObject, scene);
                yield return null;
                yield return null;
                Assert.IsNotNull(Driver.FindBlock(leaves.Chain));
                yield return SceneManager.UnloadSceneAsync(scene);
                yield return null;
                Assert.IsNull(Driver.FindBlock(leaves.Chain));
                Assert.IsEmpty(Description(stays.Chain).Colliders);
            }
            Assert.IsNotNull(Driver.FindBlock(stays.Chain));
        }

        // One follows the hair of the other, on top of what its Animator does, and goes to another scene and away.
        [UnityTest]
        public IEnumerator LinkedCharactersCanBeInDifferentScenes()
        {
            Time.captureFramerate = 60;
            Character stays = NewCharacter("Stays"), leaves = NewCharacter("Leaves");
            stays.Head.localRotation = Turned(80f);
            stays.Chain.Gravity = 1f;
            leaves.Head.gameObject.AddComponent<YaspPositionConstraint>().Sources.Add(new ConstraintSource(stays.Hair[2]));
            var clip = Track(new AnimationClip());
            clip.SetCurve("Head", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 5f, 10f, 15f));
            Play(leaves.Body, clip, 0);
            int checks = 0;
            YaspSimulation.AfterSimulate += () =>
            {
                if (leaves.Head == null) return;
                AssertSame(stays.Hair[2].position, leaves.Head.position);
                checks++;
            };
            for (int i = 0; i < 10; i++) yield return null;
            Scene scene = SceneManager.CreateScene($"YASP test {Time.frameCount}");
            SceneManager.MoveGameObjectToScene(leaves.Body.gameObject, scene);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.GreaterOrEqual(checks, 19);
            Assert.AreSame(Driver.FindBlock(stays.Chain), Driver.FindBlock(leaves.Chain));

            yield return SceneManager.UnloadSceneAsync(scene);
            yield return null;
            Assert.IsNull(Driver.FindBlock(leaves.Chain));
            Assert.IsNotNull(Driver.FindBlock(stays.Chain));
            Assert.Greater(Quaternion.Angle(Quaternion.identity, stays.Hair[0].localRotation), 1f, "It still hangs down.");
        }

        // Turns the head and a bone of the hair by 90 degrees in 10 seconds.
        private void Animate(Character character, int updateMode)
        {
            var clip = Track(new AnimationClip());
            foreach (string path in new[] { "Head", "Head/Hair 1/Hair 2" })
            {
                clip.SetCurve(path, typeof(Transform), "localEulerAngles.x", AnimationCurve.Linear(0f, 0f, 10f, 90f));
                clip.SetCurve(path, typeof(Transform), "localEulerAngles.y", AnimationCurve.Constant(0f, 10f, 0f));
                clip.SetCurve(path, typeof(Transform), "localEulerAngles.z", AnimationCurve.Constant(0f, 10f, 0f));
            }
            Play(character.Body, clip, updateMode);
        }

        private void Play(Transform body, AnimationClip clip, int updateMode)
        {
            var animator = body.gameObject.AddComponent<Animator>();
            animator.updateMode = (AnimatorUpdateMode)updateMode;
            AnimationPlayableUtilities.PlayClip(animator, clip, out PlayableGraph graph);
            _graphs.Add(graph);
        }
    }
}
