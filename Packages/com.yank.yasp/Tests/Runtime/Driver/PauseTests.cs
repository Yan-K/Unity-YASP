using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace YanK.Yasp.Tests.Driver
{
    // Pause When Invisible stops chains while nobody sees the character. Here a test says what is seen. The head is turned, so that
    // gravity bends the hair, and the body swings.
    public class PauseTests : DriverFixture
    {
        private readonly HashSet<Renderer> _seen = new HashSet<Renderer>();

        [SetUp]
        public void SeeOnlyWhatTheTestSays()
        {
            Settings.Timing = SimulationTiming.Manual;
            _seen.Clear();
            CharacterSight.IsSeen = renderer => _seen.Contains(renderer);
        }

        [TearDown]
        public void SeeAsUnityDoes() => CharacterSight.IsSeen = renderer => renderer.isVisible;

        [Test]
        public void ItIsOffFromTheStart()
        {
            Character character = NewSwinging("Character"), twin = NewSwinging("Twin", false);
            Assert.IsFalse(character.Chain.PauseWhenInvisible);
            for (int frame = 0; frame < 120; frame++)
            {
                Swing(frame, character, twin);
                AssertSameShape(twin, character, $"Frame {frame}");
            }
        }

        [Test]
        public void ItStopsAfterHalfASecond([Values] bool hasRenderer)
        {
            Character character = NewSwinging("Character", hasRenderer), twin = NewSwinging("Twin", false);
            character.Chain.PauseWhenInvisible = true;
            int stopped = -1;
            for (int frame = 0; frame < 120; frame++)
            {
                Quaternion[] before = Shape(character);
                Swing(frame, character, twin);
                if (stopped < 0 && frame > 0 && before[0].Equals(character.Hair[0].localRotation) && before[1].Equals(character.Hair[1].localRotation)) stopped = frame;
                if (stopped < 0) AssertSameShape(twin, character, $"Frame {frame}");
                else CollectionAssert.AreEqual(before, Shape(character), $"Frame {frame}");
            }
            if (!hasRenderer) Assert.AreEqual(-1, stopped);
            else Assert.That(stopped, Is.InRange(29, 31));
            if (hasRenderer) Assert.Greater(Quaternion.Angle(character.Hair[1].localRotation, twin.Hair[1].localRotation), 1f, "The twin goes on.");
        }

        // Also when the character went somewhere else meanwhile. Without Return and gravity, nothing changes the shape once the speed is
        // gone. Any renderer of the character counts.
        [Test]
        public void ItGoesOnWithItsShapeAndWithoutSpeed([Values] bool moved)
        {
            Character character = NewSwinging("Character");
            character.Chain.Sway = 0.95f;
            Renderer other = character.Hair[1].gameObject.AddComponent<MeshRenderer>();
            character.Chain.PauseWhenInvisible = true;
            for (int frame = 0; frame < 20; frame++) Swing(frame, character);
            Quaternion[] before = Shape(character);
            Swing(20, character);
            float swinging = Quaternion.Angle(before[1], character.Hair[1].localRotation);
            Assert.Greater(swinging, 1f);
            character.Chain.ReturnStrength = 0f;
            character.Chain.Gravity = 0f;
            for (int frame = 21; frame < 60; frame++) Swing(frame, character);
            Quaternion[] paused = Shape(character);
            if (moved)
            {
                character.Body.localPosition += new Vector3(4f, 1f, 0f);
                character.Body.localRotation = quaternion.RotateY(2f);
            }
            YaspSimulation.Simulate(kStep);
            CollectionAssert.AreEqual(paused, Shape(character), "Still paused.");

            _seen.Add(other);
            for (int frame = 0; frame < 10; frame++)
            {
                YaspSimulation.Simulate(kStep);
                for (int i = 0; i < 3; i++) Assert.Less(Quaternion.Angle(paused[i], character.Hair[i].localRotation), 0.05f, $"Frame {frame}, hair {i}");
            }
        }

        [Test]
        public void ConstraintsGoOn()
        {
            Character character = NewSwinging("Character");
            character.Chain.PauseWhenInvisible = true;
            Transform hat = New("Hat", character.Body);
            var constraint = hat.gameObject.AddComponent<YaspPositionConstraint>();
            constraint.Sources.Add(new ConstraintSource(character.Head, 1f));
            for (int frame = 0; frame < 60; frame++)
            {
                character.Head.localPosition = new Vector3(0.1f * frame, 1.5f, 0f);
                Swing(frame, character);
                Assert.AreEqual(character.Head.position.x, hat.position.x, 1e-3f, $"Frame {frame}");
            }
        }

        [Test]
        public void SwitchingItOffGoesOn()
        {
            Character character = NewSwinging("Character");
            character.Chain.PauseWhenInvisible = true;
            for (int frame = 0; frame < 60; frame++) Swing(frame, character);
            Quaternion[] paused = Shape(character);
            character.Chain.PauseWhenInvisible = false;
            for (int frame = 60; frame < 70; frame++) Swing(frame, character);
            Assert.Greater(Quaternion.Angle(paused[1], character.Hair[1].localRotation), 1f);
        }

        // Within half a second, without anything else that changes.
        [Test]
        public void RenderersThatAreAddedLaterCount()
        {
            Character character = NewSwinging("Character");
            character.Chain.PauseWhenInvisible = true;
            for (int frame = 0; frame < 60; frame++) Swing(frame, character);
            var added = New("Added", character.Body).gameObject.AddComponent<MeshRenderer>();
            _seen.Add(added);
            Quaternion[] paused = Shape(character);
            for (int frame = 60; frame < 92; frame++) Swing(frame, character);
            Assert.IsFalse(paused[1].Equals(character.Hair[1].localRotation));
        }

        // Characters that are hidden at the same time look for new renderers in different frames, and each of them within half a second.
        [Test]
        public void CharactersLookForRenderersInDifferentFrames()
        {
            const int kCount = 8;
            var tops = new Transform[kCount];
            var sights = new CharacterSight[kCount];
            for (int i = 0; i < kCount; i++)
            {
                tops[i] = New("Character " + i);
                tops[i].gameObject.AddComponent<MeshRenderer>();
                sights[i] = new CharacterSight(tops[i]);
            }
            for (int frame = 0; frame < 60; frame++)
                foreach (CharacterSight sight in sights) sight.Look(kStep);
            Assert.IsTrue(sights.All(sight => sight.IsHidden));

            var found = new int[kCount];
            for (int i = 0; i < kCount; i++) _seen.Add(New("Added", tops[i]).gameObject.AddComponent<MeshRenderer>());
            for (int frame = 1; frame <= 40; frame++)
            {
                for (int i = 0; i < kCount; i++)
                {
                    sights[i].Look(kStep);
                    if (found[i] == 0 && !sights[i].IsHidden) found[i] = frame;
                }
            }
            Assert.That(found, Has.All.InRange(1, 31), "Within half a second");
            Assert.AreEqual(kCount, found.Distinct().Count(), "In different frames");
        }

        // The other chains of the character, and building it again, change nothing.
        [Test]
        public void OnlyChainsThatAskStop()
        {
            Character character = NewSwinging("Character"), twin = NewSwinging("Twin", false);
            Transform[] tail = NewLine(character.Body, "Tail 1", "Tail 2");
            Transform[] twinTail = NewLine(twin.Body, "Tail 1", "Tail 2");
            tail[0].gameObject.AddComponent<YaspChain>().Gravity = 1f;
            twinTail[0].gameObject.AddComponent<YaspChain>().Gravity = 1f;
            character.Chain.PauseWhenInvisible = true;
            Quaternion[] paused = null;
            for (int frame = 0; frame < 90; frame++)
            {
                if (frame == 60) character.Chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() };
                Swing(frame, character, twin);
                AssertSame(twinTail[1].localRotation, tail[1].localRotation, $"Frame {frame}");
                if (frame == 40) paused = Shape(character);
                if (frame > 40) CollectionAssert.AreEqual(paused, Shape(character), $"Frame {frame}");
            }
        }

        // As long as nothing moves the bones, nobody can tell, and after that, they go on in the same way.
        [Test]
        public void SkippingHiddenCharactersLooksTheSame([Values("nothing", "body", "first bone", "turns", "starts to turn", "reset", "teleport", "settle", "off and on",
            "rebuild", "settings", "wind", "pose", "no pose")] string change)
        {
            var results = new List<(Quaternion[] Shape, ChainOutputs Outputs)>[2];
            for (int run = 0; run < 2; run++)
            {
                CleanUp();
                StartWithNewDriver();
                SeeOnlyWhatTheTestSays();
                results[run] = RunHidden(change, run == 0 ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullUpdateTransforms);
            }
            for (int frame = 0; frame < results[0].Count; frame++)
            {
                // A script that moves the first bone doesn't know about its swing. Nobody puts that right while it is skipped.
                // Turning needs some frames until it is understood, see RootTurn.
                if ((change == "first bone" || change == "turns") && frame >= 50 && frame < 90) continue;
                if (change == "starts to turn" && frame >= 60 && frame < 130) continue;
                for (int i = 0; i < 3; i++)
                    Assert.Less(Quaternion.Angle(results[0][frame].Shape[i], results[1][frame].Shape[i]), 0.05f, $"Frame {frame}, hair {i}");
                Assert.AreEqual(results[0][frame].Outputs.Angle, results[1][frame].Outputs.Angle, 1e-3f, $"Frame {frame}");
                Assert.AreEqual(results[0][frame].Outputs.IsPosed, results[1][frame].Outputs.IsPosed, $"Frame {frame}");
            }
        }

        // Hidden from frame 20 to 90, so it stops at about 50. The change comes after 70.
        private List<(Quaternion[], ChainOutputs)> RunHidden(string change, AnimatorCullingMode mode)
        {
            Character character = NewSwinging("Character");
            // Not above the hair, or a script couldn't move the first bone.
            Animate(New("Face", character.Body), mode);
            YaspChain chain = character.Chain;
            Transform hair = character.Hair[0];
            var renderer = character.Body.GetComponentInParent<Renderer>(true);
            chain.PauseWhenInvisible = true;
            chain.CanBeGrabbed = chain.CanBePosed = true;
            _seen.Add(renderer);
            var frames = new List<(Quaternion[], ChainOutputs)>();
            for (int frame = 0; frame < 150; frame++)
            {
                if (frame == 5 && change.EndsWith("pose")) chain.Grab(character.Hair[2], character.Hair[2].position + Vector3.right).ReleaseAndPose();
                if (frame == 10) chain.CanBeGrabbed = false;
                if (frame == 20) _seen.Remove(renderer);
                if (frame == 90) _seen.Add(renderer);
                if (change == "turns" || (change == "starts to turn" && frame >= 60)) hair.localRotation *= Quaternion.Euler(0f, 2f, 0f);
                if (frame == 70)
                {
                    switch (change)
                    {
                        case "body": character.Body.localRotation = quaternion.RotateY(2f); break;
                        case "reset": chain.ResetMotion(); break;
                        case "teleport": chain.Teleport(); break;
                        case "settle": chain.Settle(0.5f); break;
                        case "off and on": chain.enabled = false; chain.enabled = true; break;
                        case "rebuild": chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() }; break;
                        case "settings": chain.Gravity = -0.5f; break;
                        case "wind": New("Wind").gameObject.AddComponent<YaspWind>(); break;
                        case "no pose": chain.ClearPose(); break;
                    }
                }
                if (change == "first bone" && frame >= 70 && frame < 80)
                {
                    hair.localPosition += new Vector3(0.1f, 0f, 0f);
                    hair.localRotation = quaternion.RotateX(0.05f * (frame - 69));
                }
                Swing(frame, character);
                if (frame == 60) Assert.AreEqual(mode != AnimatorCullingMode.AlwaysAnimate, IsSkipped(character), "Is skipped");
                frames.Add((Shape(character), chain.Outputs));
            }
            return frames;
        }

        // Without an Animator, scripts can move the bones, so that counts as Always Animate.
        [Test]
        public void OnlyCharactersWithCulledAnimationAreSkipped([Values(null, AnimatorCullingMode.AlwaysAnimate, AnimatorCullingMode.CullUpdateTransforms,
            AnimatorCullingMode.CullCompletely)] AnimatorCullingMode? mode)
        {
            Character character = NewSwinging("Character"), other = NewSwinging("Other");
            foreach (Character each in new[] { character, other })
                if (mode.HasValue) Animate(each.Body, mode.Value);
            character.Chain.PauseWhenInvisible = true;
            for (int frame = 0; frame < 60; frame++) Swing(frame, character, other);
            Assert.AreEqual(mode.HasValue && mode != AnimatorCullingMode.AlwaysAnimate, IsSkipped(character));
            Assert.IsFalse(IsSkipped(other), "It doesn't pause.");
            _seen.Add(character.Body.GetComponentInParent<Renderer>(true));
            Assert.IsFalse(IsSkipped(character), "It is seen.");
        }

        // Every one below the top of the character, wherever it is. What is switched off neither helps nor is in the way.
        [Test]
        public void EveryAnimatorOfTheCharacterCounts()
        {
            Character character = NewSwinging("Character");
            character.Chain.PauseWhenInvisible = true;
            Animator body = Animate(character.Body, AnimatorCullingMode.CullUpdateTransforms);
            Animator hat = Animate(New("Hat", character.Head), AnimatorCullingMode.AlwaysAnimate);
            for (int frame = 0; frame < 60; frame++) Swing(frame, character);
            Assert.IsFalse(IsSkipped(character), "The hat is Always Animate.");
            hat.enabled = false;
            Assert.IsTrue(IsSkipped(character), "The hat is switched off.");
            hat.enabled = true;
            Assert.IsFalse(IsSkipped(character), "The hat is switched on.");
            hat.gameObject.SetActive(false);
            Assert.IsTrue(IsSkipped(character), "The object of the hat is switched off.");
            hat.gameObject.SetActive(true);
            hat.cullingMode = AnimatorCullingMode.CullCompletely;
            Assert.IsTrue(IsSkipped(character), "Both are culled.");
            body.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Assert.IsFalse(IsSkipped(character), "The body is Always Animate.");
            body.enabled = false;
            Assert.IsTrue(IsSkipped(character), "The body is switched off.");
            hat.enabled = false;
            Assert.IsFalse(IsSkipped(character), "All are switched off.");
            hat.enabled = true;
            Object.DestroyImmediate(hat);
            Assert.IsFalse(IsSkipped(character), "None is left.");
        }

        [Test]
        public void TheOldAnimationComponentCountsToo()
        {
            Character character = NewSwinging("Character");
            character.Chain.PauseWhenInvisible = true;
            var animation = character.Body.gameObject.AddComponent<Animation>();
            animation.cullingType = AnimationCullingType.AlwaysAnimate;
            for (int frame = 0; frame < 60; frame++) Swing(frame, character);
            Assert.IsFalse(IsSkipped(character), "Always Animate");
            animation.cullingType = AnimationCullingType.BasedOnRenderers;
            Assert.IsTrue(IsSkipped(character), "Based On Renderers");
            animation.enabled = false;
            Assert.IsFalse(IsSkipped(character), "It is switched off.");
            animation.enabled = true;

            Animator animator = Animate(New("Hat", character.Head), AnimatorCullingMode.AlwaysAnimate);
            for (int frame = 60; frame < 92; frame++) Swing(frame, character);
            Assert.IsFalse(IsSkipped(character), "The Animator is Always Animate.");
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            Assert.IsTrue(IsSkipped(character), "Both are culled.");
            animation.cullingType = AnimationCullingType.AlwaysAnimate;
            Assert.IsFalse(IsSkipped(character), "The Animation is Always Animate.");
        }

        // Within half a second, like renderers.
        [Test]
        public void AnimatorsThatAreAddedLaterCount()
        {
            Character character = NewSwinging("Character");
            character.Chain.PauseWhenInvisible = true;
            for (int frame = 0; frame < 60; frame++) Swing(frame, character);
            Assert.IsFalse(IsSkipped(character), "None");
            Animate(character.Body, AnimatorCullingMode.CullUpdateTransforms);
            for (int frame = 60; frame < 92; frame++) Swing(frame, character);
            Assert.IsTrue(IsSkipped(character), "A culled one");
            Animate(New("Hat", character.Head), AnimatorCullingMode.AlwaysAnimate);
            for (int frame = 92; frame < 124; frame++) Swing(frame, character);
            Assert.IsFalse(IsSkipped(character), "One that is Always Animate");
        }

        [Test]
        public void CharactersThatSomethingNeedsAreNotSkipped([Values("another chain", "constraint", "grab", "movement base", "global collider")] string reason)
        {
            Character character = NewSwinging("Character");
            Animate(character.Body, AnimatorCullingMode.CullUpdateTransforms);
            character.Chain.PauseWhenInvisible = true;
            Behaviour added = null;
            switch (reason)
            {
                case "another chain": added = NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>(); break;
                case "constraint": added = New("Hat", character.Body).gameObject.AddComponent<YaspRotationConstraint>(); break;
                case "grab": character.Chain.CanBeGrabbed = true; break;
                case "movement base": character.Chain.MovementBase = New("Car"); break;
                case "global collider":
                    var collider = character.Hair[1].gameObject.AddComponent<YaspCollider>();
                    collider.IsGlobal = true;
                    added = collider;
                    break;
            }
            for (int frame = 0; frame < 60; frame++) Swing(frame, character);
            Assert.IsFalse(IsSkipped(character));
            if (added != null) Object.DestroyImmediate(added);
            character.Chain.CanBeGrabbed = false;
            character.Chain.MovementBase = null;
            for (int frame = 60; frame < 63; frame++) Swing(frame, character);
            Assert.IsTrue(IsSkipped(character), "Without it");
        }

        // Together they are one block, which can only be skipped as a whole.
        [Test]
        public void CharactersThatNeedEachOtherAreSkippedTogether()
        {
            Character first = NewSwinging("First"), second = NewSwinging("Second");
            foreach (Character each in new[] { first, second }) Animate(each.Body, AnimatorCullingMode.CullUpdateTransforms);
            first.Chain.PauseWhenInvisible = second.Chain.PauseWhenInvisible = true;
            var collider = second.Hair[1].gameObject.AddComponent<YaspCollider>();
            first.Chain.Colliders = new[] { collider };
            var seen = second.Body.GetComponentInParent<Renderer>(true);
            _seen.Add(seen);
            for (int frame = 0; frame < 60; frame++) Swing(frame, first, second);
            Assert.AreSame(Driver.FindBlock(first.Chain), Driver.FindBlock(second.Chain));
            Assert.IsFalse(IsSkipped(first));
            _seen.Remove(seen);
            for (int frame = 60; frame < 120; frame++) Swing(frame, first, second);
            Assert.IsTrue(IsSkipped(first));
            Assert.IsTrue(IsSkipped(second));
        }

        // Also one whose own chains are all switched off.
        [Test]
        public void AllCharactersThatNeedEachOtherHaveToBeCulled([Values] bool secondIsOn)
        {
            Character first = NewSwinging("First"), second = NewSwinging("Second");
            first.Chain.PauseWhenInvisible = second.Chain.PauseWhenInvisible = true;
            first.Chain.Colliders = new[] { second.Hair[1].gameObject.AddComponent<YaspCollider>() };
            Animate(first.Body, AnimatorCullingMode.CullUpdateTransforms);
            second.Chain.enabled = secondIsOn;
            int frame = 0;
            for (; frame < 60; frame++) Swing(frame, first, second);
            Assert.AreSame(Driver.FindBlock(first.Chain), Driver.FindBlock(second.Chain));
            Assert.IsFalse(IsSkipped(first), "The second one has no Animator.");
            Animator animator = Animate(second.Body, AnimatorCullingMode.CullCompletely);
            for (; frame < 92; frame++) Swing(frame, first, second);
            Assert.IsTrue(IsSkipped(first), "Both are culled.");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Assert.IsFalse(IsSkipped(first), "The second one is Always Animate.");
            animator.cullingMode = AnimatorCullingMode.CullCompletely;
            animator.enabled = false;
            Assert.IsFalse(IsSkipped(first), "The Animator of the second one is switched off.");
        }

        [Test]
        public void HiddenFramesCreateNoGarbage([Values(AnimatorCullingMode.AlwaysAnimate, AnimatorCullingMode.CullUpdateTransforms)] AnimatorCullingMode mode)
        {
            Character character = NewSwinging("Character");
            Animate(character.Body, mode);
            character.Chain.PauseWhenInvisible = true;
            for (int frame = 0; frame < 100; frame++) Swing(frame, character);
            Assert.AreEqual(mode != AnimatorCullingMode.AlwaysAnimate, IsSkipped(character));

            // Without any time, nothing looks for new renderers meanwhile.
            void Frames()
            {
                for (int i = 0; i < 10; i++) YaspSimulation.Simulate(0f);
            }
            Assert.That((TestDelegate)Frames, Is.Not.AllocatingGCMemory());
        }

        // Whether a pose that an animation gives a bone stays there in the next frame.
        private static bool IsSkipped(Character character)
        {
            Quaternion before = character.Hair[1].localRotation;
            Quaternion animated = quaternion.RotateX(1f);
            character.Hair[1].localRotation = animated;
            YaspSimulation.Simulate(kStep);
            bool isSkipped = Quaternion.Angle(animated, character.Hair[1].localRotation) < 1e-3f;
            character.Hair[1].localRotation = before;
            return isSkipped;
        }

        private static Animator Animate(Transform obj, AnimatorCullingMode mode)
        {
            var animator = obj.gameObject.AddComponent<Animator>();
            animator.cullingMode = mode;
            return animator;
        }

        private Character NewSwinging(string name, bool hasRenderer = true)
        {
            Character character = NewCharacter(name);
            character.Head.localRotation = quaternion.RotateZ(1.4f);
            character.Chain.Gravity = 0.5f;
            character.Chain.Sway = 0.6f;
            if (hasRenderer) character.Body.gameObject.AddComponent<MeshRenderer>();
            return character;
        }

        private static void Swing(int frame, params Character[] characters)
        {
            foreach (Character character in characters) character.Body.localPosition = new Vector3(math.sin(0.2f * frame), 0f, 0f);
            YaspSimulation.Simulate(kStep);
        }

        private static Quaternion[] Shape(Character character) =>
            new[] { character.Hair[0].localRotation, character.Hair[1].localRotation, character.Hair[2].localRotation };

        private static void AssertSameShape(Character expected, Character actual, string what)
        {
            for (int i = 0; i < 3; i++) Assert.AreEqual(expected.Hair[i].localRotation, actual.Hair[i].localRotation, $"{what}, hair {i}");
        }
    }
}
