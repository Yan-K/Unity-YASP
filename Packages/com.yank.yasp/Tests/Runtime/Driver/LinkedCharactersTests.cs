using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Core;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace YanK.Yasp.Tests.Driver
{
    // Characters where something in one follows or touches something that YASP moves in the other. They are simulated together, so it makes no
    // difference that they are different objects at the top of the scene.
    public class LinkedCharactersTests : DriverFixture
    {
        // A hand, and what it is on the way to.
        private sealed class Hand
        {
            public Transform Object;
            public Transform Goal;
            public YaspPositionConstraint Constraint;
            public YaspCollider Collider;
        }

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        // An Animator writes its own pose in every frame, and the chain must not see that one.
        [Test]
        public void ChainsSeeWhereAConstraintPutsACollider([Values] bool animated, [Values] bool sameRoot)
        {
            Character first = NewCharacter("First");
            Hand hand = NewHand(sameRoot ? first.Body : New("Second"));
            first.Chain.Colliders = new[] { hand.Collider };
            for (int i = 0; i < 10; i++)
            {
                hand.Goal.position += new Vector3(0.1f, 0f, 0f);
                if (animated) hand.Object.localPosition = new Vector3(5f, 0f, 0f);
                YaspSimulation.Simulate(kStep);
                AssertSame(hand.Goal.position, hand.Object.position);
                AssertSame(hand.Object.position, Seen(first.Chain, hand.Object), $"Frame {i}");
            }
        }

        [Test]
        public void AnObjectFollowsABoneThatSwings([Values] bool animated, [Values] bool sameRoot)
        {
            Character character = NewSwinging("Character");
            character.Chain.BonesAreAnimated = animated;
            Transform prop = NewFollower(sameRoot ? character.Body : null, character.Hair[2]);
            for (int i = 0; i < 90; i++)
            {
                Swing(i, character);
                if (animated) foreach (Transform bone in character.Hair) bone.localRotation = Quaternion.identity;
                YaspSimulation.Simulate(kStep);
                AssertSame(character.Hair[2].position, prop.position, $"Frame {i}");
            }
        }

        // What a component controls counts, not where it is: a prop held by a hand, or the hair of somebody else.
        [Test]
        public void AComponentCanControlAnotherCharacter([Values] bool animated)
        {
            Character first = NewSwinging("First"), twin = NewSwinging("Twin");
            Transform settings = New("Settings", New("Second")), prop = New("Prop");
            YaspChain chain = settings.gameObject.AddComponent<YaspChain>();
            chain.Apply(first.Chain.Capture());
            chain.Root = first.Hair[0];
            Object.DestroyImmediate(first.Chain);
            YaspPositionConstraint grip = Follow(settings, first.Hair[2]);
            grip.ConstrainedObject = prop;
            for (int i = 0; i < 60; i++)
            {
                if (animated) prop.localPosition = new Vector3(5f, 0f, 0f);
                foreach (Transform body in new[] { first.Body, twin.Body }) body.localPosition = new Vector3(math.sin(0.2f * i), 0f, 0f);
                YaspSimulation.Simulate(kStep);
                AssertSame(first.Hair[2].position, prop.position, $"Frame {i}");
                for (int k = 0; k < 3; k++) AssertSame(twin.Hair[k].localRotation, first.Hair[k].localRotation, $"Frame {i}, bone {k}");
            }
            Assert.Greater(Quaternion.Angle(Quaternion.identity, first.Hair[1].localRotation), 0.1f, "It moves:");
        }

        // The last one follows the first one through the others, whichever was there first.
        [Test]
        public void ManyCanFollowEachOther([Values] bool backwards)
        {
            Character character = NewSwinging("Character");
            var props = new Transform[4];
            for (int i = 0; i < props.Length; i++) props[i] = New("Prop " + i);
            for (int i = 0; i < props.Length; i++)
            {
                int index = backwards ? props.Length - 1 - i : i;
                Follow(props[index], index == 0 ? character.Hair[2] : props[index - 1]);
            }
            for (int i = 0; i < 60; i++)
            {
                Swing(i, character);
                YaspSimulation.Simulate(kStep);
                foreach (Transform prop in props) AssertSame(character.Hair[2].position, prop.position, $"Frame {i}, {prop.name}");
            }
        }

        // The hand of the first one follows the hand of the second one, and the hair of the second one touches the hand of the first one.
        [Test]
        public void TheyCanNeedEachOtherWithoutACircle()
        {
            Character first = NewSwinging("First"), second = NewSwinging("Second");
            Hand hand = NewHand(second.Body);
            Transform follower = NewFollower(first.Body, hand.Object);
            var collider = follower.gameObject.AddComponent<YaspCollider>();
            second.Chain.Colliders = new[] { collider };
            for (int i = 0; i < 30; i++)
            {
                hand.Goal.position += new Vector3(0.1f, 0f, 0f);
                Swing(i, first, second);
                YaspSimulation.Simulate(kStep);
                AssertSame(hand.Object.position, follower.position, $"Frame {i}");
                AssertSame(follower.position, Seen(second.Chain, follower), $"Frame {i}");
            }
        }

        // In a real circle one of them is a frame late, like within one character.
        [Test]
        public void ACircleBehavesAsWithinOneCharacter()
        {
            Transform[] NewCircle(Transform[] parents)
            {
                var circle = new Transform[3];
                for (int i = 0; i < 3; i++)
                {
                    circle[i] = New("Circle " + i, parents[i]);
                    circle[i].localPosition = new Vector3(i, 0.5f * i, 0f);
                }
                for (int i = 0; i < 3; i++) Follow(circle[i], circle[(i + 1) % 3]).Weight = 0.5f;
                return circle;
            }
            Transform one = New("One");
            Transform[] together = NewCircle(new[] { one, one, one }), apart = NewCircle(new[] { New("A"), New("B"), New("C") });
            for (int i = 0; i < 20; i++)
            {
                YaspSimulation.Simulate(kStep);
                for (int k = 0; k < 3; k++) AssertSame(together[k].position, apart[k].position, $"Frame {i}, object {k}");
            }
        }

        // The twins aren't linked. The collider is too far away to touch anything.
        [Test]
        public void ComingTogetherAndGoingApartDoesNotDisturbTheMotion(
            [Values("nothing", "grabbed", "posed", "paused", "rides", "moved root")] string what, [Values] bool secondIsFirst)
        {
            bool isSeen = true;
            CharacterSight.IsSeen = _ => isSeen;
            try
            {
                Transform before = New("Before");
                Character character = NewSwinging("Character"), twin = NewSwinging("Twin");
                Hand hand = NewHand(secondIsFirst ? before : New("After"));
                Transform car = New("Car");
                foreach (Character each in new[] { character, twin })
                {
                    each.Chain.CanBeGrabbed = each.Chain.CanBePosed = true;
                    each.Body.gameObject.AddComponent<MeshRenderer>();
                    if (what == "paused") each.Chain.PauseWhenInvisible = true;
                    if (what == "rides") each.Chain.MovementBase = car;
                }
                for (int i = 0; i < 120; i++)
                {
                    if (i == 30) character.Chain.Colliders = new[] { hand.Collider };
                    if (i == 60) character.Chain.Colliders = new YaspCollider[0];
                    if (i == 80) character.Chain.Colliders = new[] { hand.Collider };
                    if (i == 100) Object.DestroyImmediate(hand.Object.root.gameObject);
                    foreach (Character each in new[] { character, twin })
                    {
                        if (what == "grabbed" || what == "posed")
                        {
                            if (i == 10) each.Chain.Grab(each.Hair[2], each.Hair[2].position).MoveTo(new Vector3(1f, 2.5f, 0.5f));
                            if (i == 20 && what == "posed") each.Chain.ApplyPose(each.Chain.CapturePose());
                        }
                        if (what == "moved root") each.Hair[0].localPosition = new Vector3(0f, 1f, 0.02f * i);
                    }
                    isSeen = i < 25 || i > 70;
                    car.position = new Vector3(0.3f * i, 0f, 0f);
                    hand.Goal.position += new Vector3(0.01f, 0f, 0f);
                    Swing(i, character, twin);
                    YaspSimulation.Simulate(kStep);
                    if (i == 30 || i == 80) Assert.AreSame(Driver.FindBlock(character.Chain), Driver.FindBlock(hand.Constraint));
                    if (i == 60) Assert.AreNotSame(Driver.FindBlock(character.Chain), Driver.FindBlock(hand.Constraint));
                    for (int k = 0; k < 3; k++)
                    {
                        AssertSame(twin.Hair[k].localRotation, character.Hair[k].localRotation, $"Frame {i}, bone {k}");
                        AssertSame(twin.Hair[k].position, character.Hair[k].position, $"Frame {i}, bone {k}");
                    }
                }
            }
            finally
            {
                CharacterSight.IsSeen = renderer => renderer.isVisible;
            }
        }

        // Nothing of the second one ran in the last frame, and it can have been anywhere before that. The first one still moved.
        [Test]
        public void SomethingThatIsSwitchedOffDoesNotDisturbTheMotion([Values] bool hasRun)
        {
            Character character = NewSwinging("Character"), twin = NewSwinging("Twin");
            Transform prop = New("Prop"), goal = New("Goal");
            goal.position = prop.position = new Vector3(-9f, 0f, 0f);
            var eyes = new List<Transform>();
            foreach (Character each in new[] { character, twin })
            {
                each.Chain.Radius = 0.1f;
                eyes.Add(New("Eye", each.Body));
                Follow(eyes[eyes.Count - 1], goal).SmoothingSeconds = 0.5f;
            }
            YaspPositionConstraint constraint = Follow(prop, goal);
            var collider = prop.gameObject.AddComponent<YaspCollider>();
            collider.Radius = 0.3f;
            constraint.enabled = hasRun;
            for (int i = 0; i < 60; i++)
            {
                if (i == 20) constraint.enabled = false;

                // On the other side, and as far away.
                if (i == 25) prop.position = new Vector3(9f, 2f * character.Hair[1].position.y, 0f);
                if (i == 30) character.Chain.Colliders = new[] { collider };
                foreach (Character each in new[] { character, twin })
                {
                    each.Chain.DetectTeleports = false;
                    each.Body.localPosition = new Vector3(0.1f * i, 0f, 0f);
                }
                YaspSimulation.Simulate(2f * kStep);
                if (i >= 30) Assert.AreSame(Driver.FindBlock(character.Chain), Driver.FindBlock(constraint));
                for (int k = 0; k < 3; k++) AssertSame(twin.Hair[k].localRotation, character.Hair[k].localRotation, $"Frame {i}, bone {k}");
                AssertSame(eyes[1].position, eyes[0].position, $"Frame {i}");
            }
        }

        // Both swing on when they come together, and the hand has been where it was for the chain.
        [Test]
        public void BothSwingOnTogether()
        {
            Character[] linked = { NewSwinging("First"), NewSwinging("Second") }, twins = { NewSwinging("Twin 1"), NewSwinging("Twin 2") };
            YaspConstraint constraint = Follow(New("Follower", linked[1].Body), linked[1].Body);
            for (int i = 0; i < 120; i++)
            {
                if (i % 20 == 10) constraint.Sources[0] = new ConstraintSource(i % 40 == 10 ? linked[0].Hair[1] : linked[1].Hair[1]);
                Swing(i, linked);
                Swing(i, twins);
                YaspSimulation.Simulate(kStep);
                Assert.AreEqual(i % 40 >= 10 && i % 40 < 30, Driver.FindBlock(linked[0].Chain) == Driver.FindBlock(linked[1].Chain), $"Frame {i}");
                for (int k = 0; k < 3; k++)
                {
                    AssertSame(twins[0].Hair[k].localRotation, linked[0].Hair[k].localRotation, $"Frame {i}, first, bone {k}");
                    AssertSame(twins[1].Hair[k].localRotation, linked[1].Hair[k].localRotation, $"Frame {i}, second, bone {k}");
                }
            }
        }

        // It doesn't matter for anybody else, down to the last bit.
        [Test]
        public void AThirdCharacterIsLeftAlone()
        {
            Quaternion[] Play(bool links)
            {
                Character third = NewSwinging("Third"), first = NewSwinging("First");
                Hand hand = NewHand(New("Second"));
                var shapes = new List<Quaternion>();
                LiveBlock block = null;
                for (int i = 0; i < 90; i++)
                {
                    if (links && i % 30 == 10) first.Chain.Colliders = new[] { hand.Collider };
                    if (links && i % 30 == 25) first.Chain.Colliders = new YaspCollider[0];
                    Swing(i, third, first);
                    YaspSimulation.Simulate(kStep);
                    block ??= Driver.FindBlock(third.Chain);
                    Assert.AreSame(block, Driver.FindBlock(third.Chain), $"Frame {i}");
                    shapes.AddRange(third.Hair.Select(bone => bone.localRotation));
                }
                foreach (Transform top in new[] { third.Body, first.Body, hand.Object.root, hand.Goal }) Object.DestroyImmediate(top.gameObject);
                YaspSimulation.Simulate(kStep);
                return shapes.ToArray();
            }
            CollectionAssert.AreEqual(Play(false), Play(true));
        }

        // What isn't moved by YASP is already in its place. Global colliders would link everyone.
        [Test]
        public void OnlyWhatYaspMovesLinks()
        {
            Character first = NewCharacter("First"), second = NewCharacter("Second");
            var hand = New("Hand", second.Body).gameObject.AddComponent<YaspCollider>();
            var bone = second.Hair[1].gameObject.AddComponent<YaspCollider>();
            bone.IsGlobal = true;
            first.Chain.Colliders = new[] { hand };
            NewFollower(first.Body, second.Head);
            YaspSimulation.Simulate(kStep);
            Assert.AreNotSame(Driver.FindBlock(first.Chain), Driver.FindBlock(second.Chain));

            first.Chain.Colliders = new[] { hand, bone };
            YaspSimulation.Simulate(kStep);
            Assert.AreSame(Driver.FindBlock(first.Chain), Driver.FindBlock(second.Chain));
        }

        // Nothing in the first character changes then.
        [Test]
        public void TheOtherOneCanGetSomethingThatMovesItLater()
        {
            Character first = NewCharacter("First");
            Transform second = New("Second"), hand = New("Hand", second);
            first.Chain.Colliders = new[] { hand.gameObject.AddComponent<YaspCollider>() };
            YaspSimulation.Simulate(kStep);
            Transform goal = New("Goal");
            var constraint = Follow(second, goal);
            for (int i = 0; i < 5; i++)
            {
                goal.position = new Vector3(i, 0f, 0f);
                YaspSimulation.Simulate(kStep);
                AssertSame(goal.position, Seen(first.Chain, hand), $"Frame {i}");
            }
            Object.DestroyImmediate(constraint);
            YaspSimulation.Simulate(kStep);
            second.position = new Vector3(0f, 7f, 0f);
            YaspSimulation.Simulate(kStep);
            AssertSame(second.position, Seen(first.Chain, hand));
        }

        // Also when what they use goes to another character.
        [Test]
        public void TheCollidersCanGoFromOneToAnother()
        {
            Character first = NewCharacter("First"), second = NewSwinging("Second"), third = NewSwinging("Third");
            var ball = New("Ball", second.Hair[1]).gameObject.AddComponent<YaspCollider>();
            first.Chain.Colliders = new[] { ball };
            for (int i = 0; i < 90; i++)
            {
                if (i == 30) ball.transform.SetParent(third.Hair[2], false);
                if (i == 60) ball.transform.SetParent(null, false);
                Swing(i, second, third);
                YaspSimulation.Simulate(kStep);
                AssertSame(ball.transform.position, Seen(first.Chain, ball.transform), $"Frame {i}");
                Assert.AreEqual(i < 30, Driver.FindBlock(first.Chain) == Driver.FindBlock(second.Chain), $"Frame {i}, second");
                Assert.AreEqual(i >= 30 && i < 60, Driver.FindBlock(first.Chain) == Driver.FindBlock(third.Chain), $"Frame {i}, third");
            }
        }

        // Switching never builds anything again.
        [Test]
        public void SwitchingOneOffLeavesTheOther()
        {
            Character first = NewSwinging("First"), second = NewSwinging("Second"), twin = NewSwinging("Twin");
            Transform prop = NewFollower(second.Body, first.Hair[1]);
            LiveBlock block = null;
            for (int i = 0; i < 90; i++)
            {
                if (i == 30) second.Body.gameObject.SetActive(false);
                if (i == 60) second.Body.gameObject.SetActive(true);
                Swing(i, first, second, twin);
                YaspSimulation.Simulate(kStep);
                block ??= Driver.FindBlock(first.Chain);
                Assert.AreSame(block, Driver.FindBlock(first.Chain));
                for (int k = 0; k < 3; k++) AssertSame(twin.Hair[k].localRotation, first.Hair[k].localRotation, $"Frame {i}, bone {k}");
                if (i < 30 || i >= 60) AssertSame(first.Hair[1].position, prop.position, $"Frame {i}");
            }
        }

        [Test]
        public void EachPausesByItself()
        {
            var seen = new HashSet<Renderer>();
            CharacterSight.IsSeen = renderer => seen.Contains(renderer);
            try
            {
                Character first = NewSwinging("First"), second = NewSwinging("Second");
                NewFollower(second.Body, first.Hair[2]);
                foreach (Character character in new[] { first, second }) character.Chain.PauseWhenInvisible = true;
                first.Body.gameObject.AddComponent<MeshRenderer>();
                seen.Add(second.Body.gameObject.AddComponent<MeshRenderer>());
                for (int i = 0; i < 60; i++)
                {
                    Quaternion[] before = { first.Hair[1].localRotation, second.Hair[1].localRotation };
                    Swing(i, first, second);
                    YaspSimulation.Simulate(kStep);
                    if (i < 40) continue;
                    Assert.AreEqual(before[0], first.Hair[1].localRotation, $"Frame {i}");
                    Assert.AreNotEqual(before[1], second.Hair[1].localRotation, $"Frame {i}");
                }
                Assert.AreSame(Driver.FindBlock(first.Chain), Driver.FindBlock(second.Chain));
            }
            finally
            {
                CharacterSight.IsSeen = renderer => renderer.isVisible;
            }
        }

        // order-and-teleports.md: the lowest Teleport Speed counts for all that are simulated together.
        [Test]
        public void TheLowestTeleportSpeedCountsForBoth([Values] bool linked)
        {
            Character first = NewSwinging("First"), second = NewSwinging("Second");
            second.Chain.TeleportSpeed = 3f;
            if (linked) NewFollower(second.Body, first.Hair[2]);
            for (int i = 0; i < 300; i++) YaspSimulation.Simulate(kStep);
            Quaternion before = first.Hair[1].localRotation;
            for (int i = 0; i < 10; i++)
            {
                first.Body.position += new Vector3(0.1f, 0f, 0f);
                YaspSimulation.Simulate(kStep);
            }
            Assert.AreEqual(linked, Quaternion.Angle(before, first.Hair[1].localRotation) < 1f);
        }

        // colliders.md: a chain leaves out the ones on its own bones, and touches all others. Those that a constraint moves are where they are
        // in this frame if the characters are linked.
        [Test]
        public void GlobalCollidersOfALinkedCharacterCount([Values] bool linked)
        {
            Character first = NewCharacter("First"), second = NewCharacter("Second");
            Hand hand = NewHand(second.Body);
            hand.Collider.IsGlobal = true;
            hand.Collider.Radius = 0.2f;
            first.Chain.Radius = 0.1f;
            var own = first.Hair[1].gameObject.AddComponent<YaspCollider>();
            own.IsGlobal = true;
            if (linked) NewFollower(second.Body, first.Hair[0]);
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            Assert.AreEqual(linked, Driver.FindBlock(first.Chain) == Driver.FindBlock(second.Chain));
            Assert.AreEqual(linked, Description(first.Chain).Colliders.Contains(hand.Collider));
            Quaternion rest = first.Hair[0].localRotation;
            hand.Goal.position = new Vector3(0.25f, 3f, 0f);
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(linked, Quaternion.Angle(rest, first.Hair[0].localRotation) > 0.01f, "In the same frame.");
            YaspSimulation.Simulate(kStep);
            Assert.Greater(Quaternion.Angle(rest, first.Hair[0].localRotation), 0.01f, "A frame later.");
        }

        // The bone hangs from the same one, so nothing says that it has another pose. What the chain left in it isn't an animated pose.
        [Test]
        public void AnAnimatedBoneCanGoFromOneChainToAnother([Values] bool bothChange)
        {
            Character first = NewSwinging("First"), second = NewSwinging("Second");
            first.Chain.BonesAreAnimated = second.Chain.BonesAreAnimated = true;
            Transform[] tail = NewLine(first.Hair[2], "Tail 1", "Tail 2");
            tail[0].localPosition = tail[1].localPosition = new Vector3(0.6f, 0.8f, 0f);
            for (int i = 0; i < 40; i++)
            {
                Swing(i, first, second);
                YaspSimulation.Simulate(kStep);
            }
            Assert.Greater(Quaternion.Angle(Quaternion.identity, tail[0].localRotation), 1f, "It swings.");
            tail[0].SetParent(second.Hair[2], false);
            if (bothChange) first.Chain.Colliders = new[] { New("Collider").gameObject.AddComponent<YaspCollider>() };
            YaspSimulation.Simulate(kStep);
            Assert.GreaterOrEqual(Description(second.Chain).Nodes.IndexOf(tail[0]), 0);
            AssertSame(Quaternion.identity, Input(second.Chain, tail[0]).Rotation);
        }

        // With everything that links them.
        [Test]
        public void EverythingAtOnce([NUnit.Framework.Range(0, 7)] int seed)
        {
            var random = new Random(seed);
            var objects = new List<Transform>();
            var components = new List<YaspComponent>();
            void Add(Character character)
            {
                objects.Add(character.Body);
                objects.Add(character.Head);
                objects.AddRange(character.Hair);
                character.Chain.CanBeGrabbed = character.Chain.CanBePosed = true;
                components.Add(character.Chain);
            }
            for (int i = 0; i < 4; i++) Add(NewSwinging("Character " + i));
            Transform AnyObject()
            {
                objects.RemoveAll(obj => obj == null);
                if (objects.Count < 5) Add(NewSwinging("New"));
                return objects[random.Next(objects.Count)];
            }
            T Any<T>() where T : YaspComponent
            {
                components.RemoveAll(component => component == null);
                T[] found = components.OfType<T>().ToArray();
                return found.Length == 0 ? null : found[random.Next(found.Length)];
            }

            for (int step = 0; step < 150; step++)
            {
                Transform obj = AnyObject(), other = AnyObject();
                YaspComponent component = Any<YaspComponent>();
                YaspChain chain = Any<YaspChain>();
                YaspConstraint constraint = Any<YaspConstraint>();
                switch (random.Next(16))
                {
                    case 0:
                        if (!other.IsChildOf(obj)) obj.SetParent(other, random.Next(2) == 0);
                        // Within a character, that is only found with this.
                        New("Another", obj);
                        break;
                    case 1: obj.SetParent(null, random.Next(2) == 0); break;
                    case 2: if (random.Next(3) == 0) Object.DestroyImmediate(obj.gameObject); break;
                    case 3: if (component != null) component.enabled = !component.enabled; break;
                    case 4: obj.gameObject.SetActive(!obj.gameObject.activeSelf); break;
                    case 5:
                        var collider = obj.gameObject.AddComponent<YaspCollider>();
                        collider.IsGlobal = random.Next(3) == 0;
                        components.Add(collider);
                        break;
                    case 6:
                    case 7: components.Add(Follow(obj, other)); break;
                    case 8: if (component != null && random.Next(3) == 0) Object.DestroyImmediate(component); break;
                    case 9:
                    case 10: if (chain != null) chain.Colliders = components.OfType<YaspCollider>().Where(_ => random.Next(2) == 0).ToArray(); break;
                    case 11: if (constraint != null) constraint.Sources.Clear(); break;
                    case 12: if (constraint != null) constraint.Sources.Add(new ConstraintSource(other)); break;
                    case 13: if (chain != null) chain.Root = random.Next(3) == 0 ? null : other; break;
                    case 14: if (chain != null) chain.ApplyPose(chain.CapturePose()); break;
                    case 15:
                        var bones = new List<Transform>();
                        if (chain != null) chain.GetBones(bones);
                        if (bones.Count > 0 && bones[0] != null) chain.Grab(bones[bones.Count - 1], other.position);
                        break;
                }
                // Global colliders that move with another object are only found after half a second.
                for (int i = random.Next(3); i > 0; i--) YaspSimulation.Simulate(kStep);
                for (int i = 0; i < 35; i++) YaspSimulation.Simulate(0f);
                AssertBuiltRight(components, $"Step {step}");
            }
            foreach (Transform obj in objects.Where(obj => obj != null))
            {
                Assert.IsTrue(math.all(math.isfinite((float3)obj.localPosition)), obj.name);
                Assert.IsTrue(math.all(math.isfinite(((quaternion)obj.localRotation).value)), obj.name);
            }
        }

        [Test]
        public void FramesCreateNoGarbage()
        {
            Character first = NewSwinging("First"), second = NewSwinging("Second");
            NewFollower(second.Body, first.Hair[2]);
            for (int i = 0; i < 10; i++) YaspSimulation.Simulate(kStep);
            void Frames()
            {
                for (int i = 0; i < 10; i++) YaspSimulation.Simulate(kStep);
            }
            Assert.That((TestDelegate)Frames, Is.Not.AllocatingGCMemory());
        }

        // Whatever a component uses that YASP moves is moved in the same block.
        private static void AssertBuiltRight(List<YaspComponent> components, string when)
        {
            YaspComponent[] members = components.Where(component => component != null && Driver.FindBlock(component) != null).ToArray();
            foreach (YaspComponent member in members)
            {
                LiveBlock block = Driver.FindBlock(member);
                Assert.IsFalse(block.IsOutdated(), when);
                var used = new List<Transform>();
                if (member is YaspChain chain)
                    used.AddRange(chain.Colliders.Where(collider => collider != null).Select(collider => collider.Subject));
                if (member is YaspConstraint constraint)
                    for (int i = 0; i < constraint.SourceCount; i++) used.Add(constraint.ReadSource(i).Transform);
                foreach (Transform obj in used.Where(obj => obj != null))
                {
                    foreach (LiveBlock other in members.Select(Driver.FindBlock).Distinct())
                        if (other.Controls(obj)) Assert.AreSame(block, other, $"{when}: {member.name} uses {obj.name}.");
                }
            }
        }

        // Where the chain sees the object in the simulation.
        private static Vector3 Seen(YaspChain chain, Transform obj) => Sim(chain).GetOutputWorld(Node(chain, obj)).Position;

        private Character NewSwinging(string name)
        {
            Character character = NewCharacter(name);
            character.Head.localRotation = quaternion.RotateZ(1.4f);
            character.Chain.Gravity = 0.5f;
            character.Chain.ReturnStrength = 0.1f;
            character.Chain.Sway = 0.6f;
            return character;
        }

        private static void Swing(int frame, params Character[] characters)
        {
            foreach (Character character in characters) character.Body.localPosition = new Vector3(math.sin(0.2f * frame), 0f, 0f);
        }

        private Hand NewHand(Transform parent)
        {
            var hand = new Hand { Object = New("Hand", parent), Goal = New("Goal") };
            hand.Object.localPosition = new Vector3(5f, 0f, 0f);
            hand.Goal.position = new Vector3(20f, 0f, 0f);
            hand.Constraint = Follow(hand.Object, hand.Goal);
            hand.Collider = hand.Object.gameObject.AddComponent<YaspCollider>();
            return hand;
        }

        private Transform NewFollower(Transform parent, Transform source)
        {
            Transform follower = New("Follower", parent);
            Follow(follower, source);
            return follower;
        }

        private static YaspPositionConstraint Follow(Transform target, Transform source)
        {
            var constraint = target.gameObject.AddComponent<YaspPositionConstraint>();
            constraint.Sources.Add(new ConstraintSource(source));
            return constraint;
        }
    }
}
