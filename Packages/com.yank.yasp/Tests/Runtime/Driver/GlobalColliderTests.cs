using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Core;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // Colliders that every chain in the scene collides with. The hair stands up, one meter for each bone, and only moves when it is touched.
    public class GlobalColliderTests : DriverFixture
    {
        // Next to the first bone of the hair, seen from the body. A hand there pushes it away.
        private static readonly Vector3 kAtHair = new Vector3(0.25f, 3f, 0f);
        private static readonly Vector3 kAway = new Vector3(2f, 3f, 0f);

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ChainsOfOtherCharactersOnlyTouchItWhenItIsGlobal()
        {
            Character[] characters = NewCharacters(3);
            YaspCollider hand = NewHand(characters[0]);
            Assert.IsTrue(characters[1].Chain.UseGlobalColliders);
            hand.IsGlobal = false;
            PutAtHair(hand, characters[1]);
            Simulate(10);
            AssertBent(characters, "Not global:");

            hand.IsGlobal = true;
            Simulate(10);
            AssertBent(characters, "Global:", 1);
            PutAtHair(hand, characters[0]);
            Simulate(60);
            AssertBent(characters, "The own hair:", 0);

            hand.IsGlobal = false;
            Simulate(60);
            AssertBent(characters, "Not global any more:");
        }

        [Test]
        public void ChainsCanLeaveThemOut()
        {
            Character[] characters = NewCharacters(2);
            foreach (Character character in characters) PutAtHair(NewHand(characters[0], character.Body.name), character);
            characters[1].Chain.UseGlobalColliders = false;
            Simulate(10);
            AssertBent(characters, "Off for the second one:", 0);
            characters[0].Chain.UseGlobalColliders = false;
            characters[1].Chain.UseGlobalColliders = true;
            Simulate(60);
            AssertBent(characters, "The other way around:", 1);
        }

        // Unity doesn't tell when a component is destroyed that was never on.
        [Test]
        public void TheyCanBeSwitchedAfterAnUnusedChainWasRemoved()
        {
            Character[] characters = NewCharacters(2);
            Transform[] tail = NewLine(characters[0].Body, "Tail 1", "Tail 2");
            tail[0].gameObject.SetActive(false);
            var unused = tail[0].gameObject.AddComponent<YaspChain>();
            YaspCollider hand = NewHand(characters[0]);
            PutAtHair(hand, characters[1]);
            Simulate(10);
            AssertBent(characters, "Before:", 1);
            Object.DestroyImmediate(unused);
            hand.enabled = false;
            Simulate(60);
            AssertBent(characters, "Off:");
            hand.enabled = true;
            Simulate(10);
            AssertBent(characters, "On:", 1);
        }

        // The whole point of it: somebody else comes, goes or changes something, and nobody else is built again or starts again.
        [TestCase("comes")]
        [TestCase("leaves")]
        [TestCase("switches it off")]
        [TestCase("switches the object off")]
        [TestCase("switches it on")]
        [TestCase("switches it to global")]
        [TestCase("switches it to not global")]
        [TestCase("destroys it")]
        [TestCase("moves it to another object")]
        [TestCase("moves it to another character")]
        [TestCase("assigns another object")]
        [TestCase("constrains it")]
        [TestCase("puts it on a bone")]
        public void OthersAreNotBuiltAgainWhenSomebody(string change)
        {
            Character[] characters = NewCharacters(4);
            Character somebody = characters[0];
            YaspCollider hand = NewHand(somebody);
            PutAtHair(hand, characters[1]);
            bool isOffAtFirst = change == "switches it on", isLocalAtFirst = change == "switches it to global";
            hand.enabled = !isOffAtFirst;
            hand.IsGlobal = !isLocalAtFirst;
            Simulate(5);
            LiveBlock[] blocks = Blocks();
            AssertBent(characters, "Before:", isOffAtFirst || isLocalAtFirst ? Array.Empty<int>() : new[] { 1 });

            switch (change)
            {
                case "comes":
                    Character another = NewCharacter("Another");
                    another.Body.position = new Vector3(-5f, 0f, 0f);
                    PutAtHair(NewHand(another), characters[2]);
                    break;
                case "leaves":
                    Object.DestroyImmediate(somebody.Body.gameObject);
                    break;
                case "switches it off":
                    hand.enabled = false;
                    break;
                case "switches the object off":
                    hand.gameObject.SetActive(false);
                    break;
                case "switches it on":
                    hand.enabled = true;
                    break;
                case "switches it to global":
                    hand.IsGlobal = true;
                    break;
                case "switches it to not global":
                    hand.IsGlobal = false;
                    break;
                case "destroys it":
                    Object.DestroyImmediate(hand);
                    break;
                case "moves it to another object":
                    hand.transform.SetParent(somebody.Head, true);
                    break;
                case "moves it to another character":
                    hand.transform.SetParent(characters[3].Body, true);
                    break;
                case "assigns another object":
                    Transform other = New("Other", somebody.Body);
                    other.position = hand.transform.position;
                    hand.Root = other;
                    break;
                case "constrains it":
                    AddFollower(hand, somebody.Body, hand.transform.position - somebody.Body.position);
                    break;
                case "puts it on a bone":
                    hand.transform.SetParent(somebody.Hair[1], true);
                    break;
            }
            float remainder = Clock(characters[1].Chain).Remainder;
            YaspSimulation.Simulate(0.3f * kStep);
            Assert.AreEqual(remainder + 0.3f, Clock(characters[1].Chain).Remainder, 1e-4f, "It carries on.");
            Simulate(60);
            LiveBlock[] after = Blocks();
            for (int i = 1; i < 4; i++) Assert.AreSame(blocks[i], after[i], $"Character {i}");
            bool onlyBuildsForTheOwner = change == "constrains it" || change == "puts it on a bone";
            if (change != "leaves") Assert.AreEqual(onlyBuildsForTheOwner, !ReferenceEquals(blocks[0], after[0]), "The character with the hand.");

            bool isGone = change == "leaves" || change == "destroys it" || change.EndsWith("off") || change == "switches it to not global";
            int[] bent = change == "comes" ? new[] { 1, 2 } : isGone ? Array.Empty<int>() : new[] { 1 };
            AssertBent(characters.Skip(1), "After:", bent.Select(i => i - 1).ToArray());

            LiveBlock[] Blocks() => characters.Select(character => character.Chain == null ? null : Driver.FindBlock(character.Chain)).ToArray();
        }

        // On a bone it makes a difference for its own character, because from then on it needs to know where the hand ends up.
        [Test]
        public void SwitchingItOnABoneOnlyBuildsItsOwnCharacter()
        {
            Character[] characters = NewCharacters(2);
            YaspCollider hand = AddSphere(characters[0].Hair[2]);
            hand.IsGlobal = false;
            foreach (bool isGlobal in new[] { true, false })
            {
                Simulate(2);
                LiveBlock[] blocks = characters.Select(character => Driver.FindBlock(character.Chain)).ToArray();
                hand.IsGlobal = isGlobal;
                Simulate(2);
                Assert.AreNotSame(blocks[0], Driver.FindBlock(characters[0].Chain));
                Assert.AreSame(blocks[1], Driver.FindBlock(characters[1].Chain));
                Assert.AreEqual(isGlobal ? 1 : 0, Description(characters[0].Chain).MovedGlobals.Count);
                Assert.IsEmpty(Description(characters[1].Chain).Nodes.Where(node => ReferenceEquals(node, hand.transform)));
            }
        }

        [Test]
        public void OneLessLeavesTheOthersWhereTheyAre([Values(0, 1, 2)] int removed)
        {
            Character character = NewCharacter();
            YaspCollider[] hands = Enumerable.Range(0, 3).Select(i => NewHand(character, "Hand " + i)).ToArray();
            for (int frame = 0; frame < 6; frame++)
            {
                if (frame == 3) Object.DestroyImmediate(hands[removed].gameObject);
                for (int i = 0; i < 3; i++)
                    if (hands[i] != null) hands[i].transform.localPosition = new Vector3(3f * i, 0f, frame);
                YaspSimulation.Simulate(kStep);
                foreach (YaspCollider hand in hands)
                    if (hand != null) AssertSame(hand.transform.position, PoseOf(hand).To.Position, $"Frame {frame}, {hand.name}:");
            }
        }

        [Test]
        public void WhoCameFirstMakesNoDifference()
        {
            Dictionary<string, Quaternion[]> first = Run(0, 1, 2);
            Assert.Greater(first.Values.SelectMany(hair => hair).Max(rotation => Quaternion.Angle(Quaternion.identity, rotation)), 10f);
            foreach (int[] order in new[] { new[] { 2, 1, 0 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 } })
            {
                Dictionary<string, Quaternion[]> other = Run(order);
                foreach (string name in first.Keys)
                    for (int i = 0; i < first[name].Length; i++)
                        Assert.IsTrue(first[name][i].Equals(other[name][i]), $"{name} {string.Join(", ", order)}, number {i}");
            }

            // Everyone stands close together, and the hands and hair of all of them touch each other.
            Dictionary<string, Quaternion[]> Run(params int[] order)
            {
                var characters = new Character[3];
                var hands = new YaspCollider[3];
                foreach (int i in order)
                {
                    characters[i] = NewCharacter("Body " + i);
                    characters[i].Body.position = new Vector3(0.4f * i, 0f, 0f);
                    characters[i].Chain.Radius = 0.1f;
                    hands[i] = NewHand(characters[i]);

                    // This one gets its place from a simulation, and the others from the scene.
                    AddSphere(characters[i].Hair[2]).Radius = 0.2f;
                }
                var shown = characters.ToDictionary(character => character.Body.name, _ => new List<Quaternion>());
                for (int frame = 0; frame < 60; frame++)
                {
                    for (int i = 0; i < 3; i++) hands[i].transform.localPosition = new Vector3(Mathf.Sin(0.2f * frame + i), 3f + 0.3f * i, 0.1f);
                    YaspSimulation.Simulate(kStep);
                    foreach (Character character in characters)
                        shown[character.Body.name].AddRange(character.Hair.Select(bone => bone.localRotation));
                }
                foreach (Character character in characters) Object.DestroyImmediate(character.Body.gameObject);
                return shown.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
            }
        }

        // Hands that an Animator or a script moves are never late.
        [Test]
        public void HandsAreWhereTheyAreInThisFrame()
        {
            Character[] characters = NewCharacters(2);
            YaspCollider hand = NewHand(characters[0]);
            Simulate(5);
            hand.transform.position = characters[0].Body.position + kAtHair;
            YaspSimulation.Simulate(kStep);
            AssertBent(characters, "The own hair:", 0);
            hand.transform.position = characters[1].Body.position + kAtHair;
            YaspSimulation.Simulate(kStep);
            Assert.Greater(Bend(characters[1]), 1f, "Another character:");
        }

        // Chains of the same character wait for the constraint. Others don't wait for each other, so they are one frame late.
        [Test]
        public void ConstrainedHandsAreOnlyLateForOthers([Values] bool startsLater)
        {
            Character[] characters = NewCharacters(2);
            Transform target = New("Target");
            target.position = characters[0].Body.position + kAway;
            YaspCollider hand = NewHand(characters[0]);
            YaspParentConstraint constraint = AddFollower(hand, target, default);
            constraint.enabled = !startsLater;
            Simulate(5);
            constraint.enabled = true;
            Simulate(2);

            target.position = characters[0].Body.position + kAtHair;
            YaspSimulation.Simulate(kStep);
            AssertBent(characters, "The own hair:", 0);

            target.position = characters[1].Body.position + kAtHair;
            YaspSimulation.Simulate(kStep);
            AssertSame(target.position, hand.transform.position);
            Assert.Less(Bend(characters[1]), 1e-3f, "In the same frame:");
            YaspSimulation.Simulate(kStep);
            Assert.Greater(Bend(characters[1]), 1f, "In the next one:");

            // Now it stays there, and it is in the scene what the constraint left there.
            constraint.enabled = false;
            hand.transform.position = characters[0].Body.position + kAway;
            YaspSimulation.Simulate(kStep);
            AssertSame(hand.transform.position, PoseOf(hand).To.Position);
        }

        // A hand that follows the hair can't come before it. It would have to wait for itself.
        [Test]
        public void HandsThatFollowAChainAreLate([Values] bool isConstrained)
        {
            Character[] characters = NewCharacters(2);
            Character owner = characters[0];
            YaspCollider hand = isConstrained ? NewHand(owner) : AddSphere(owner.Hair[2]);
            if (isConstrained) AddFollower(hand, owner.Hair[2], default);
            var places = new List<Vector3>();
            for (int frame = 0; frame < 30; frame++)
            {
                owner.Body.position = new Vector3(Mathf.Sin(frame * 0.4f), 0f, 0f);
                YaspSimulation.Simulate(kStep);
                places.Add(hand.transform.position);
                GlobalPose pose = PoseOf(hand);
                Assert.AreEqual(frame > 0, pose.IsKnown, $"Frame {frame}");
                if (frame > 0) AssertSame(places[frame - 1], pose.To.Position, $"Frame {frame}");
            }
            Assert.Greater(Vector3.Distance(places[10], places[14]), 0.1f);
        }

        // Adding something to a character builds it again, and nobody else should see its hands disappear for a frame.
        [Test]
        public void TheLastFrameIsStillKnownAfterARebuild()
        {
            Character owner = NewCharacter();
            YaspCollider hand = AddSphere(owner.Hair[2]);
            Simulate(5);
            LiveBlock block = Driver.FindBlock(owner.Chain);
            NewLine(owner.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            Vector3 place = hand.transform.position;
            owner.Body.position = new Vector3(0.2f, 0f, 0f);
            YaspSimulation.Simulate(kStep);
            Assert.AreNotSame(block, Driver.FindBlock(owner.Chain));
            Assert.IsTrue(PoseOf(hand).IsKnown);
            AssertSame(place, PoseOf(hand).To.Position);
        }

        // Nothing moves it then, so it is where the scene says.
        [Test]
        public void HandsOfChainsThatAreOffAreInTheScene()
        {
            Character[] characters = NewCharacters(2);
            YaspCollider hand = AddSphere(characters[0].Hair[2]);
            Simulate(5);
            characters[0].Chain.enabled = false;
            for (int frame = 0; frame < 5; frame++)
            {
                characters[0].Body.position += new Vector3(0.1f, 0f, 0f);
                YaspSimulation.Simulate(kStep);
                AssertSame(hand.transform.position, PoseOf(hand).To.Position, $"Frame {frame}");
            }
            characters[0].Chain.enabled = true;
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(PoseOf(hand).IsKnown, "The chain starts, and nobody knows where it was.");
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(PoseOf(hand).IsKnown);
        }

        // It would push itself away, again and again.
        [Test]
        public void ChainsLeaveOutWhatIsOnTheirOwnBones([Values] bool isAssigned)
        {
            Character[] characters = NewCharacters(2);
            YaspCollider hand;
            if (isAssigned)
            {
                hand = AddSphere(New("Elsewhere"));
                hand.Root = characters[0].Hair[1];
            }
            else hand = AddSphere(characters[0].Hair[1]);
            hand.Position = new Vector3(0.25f, -0.5f, 0f);
            Simulate(10);
            AssertBent(characters, "The own one:");

            characters[0].Body.position = characters[1].Body.position;
            Simulate(10);
            AssertBent(characters, "Another one:", 1);

            // What somebody puts into the list is meant to be there.
            characters[0].Body.position = Vector3.zero;
            Simulate(60);
            AssertBent(characters, "Away again:");
            characters[0].Chain.Colliders = new[] { hand };
            Simulate(10);
            AssertBent(characters, "In the list:", 0);
        }

        // Twice would push twice as often, and the second push starts from another place.
        [Test]
        public void ThoseInTheListOnlyCountOnce([Values] bool belongToNobody)
        {
            Character[] characters = NewCharacters(2);
            YaspCollider[] hands = characters.Select(character =>
            {
                Transform parent = character.Body;
                if (belongToNobody) (parent = New("Nobody")).position = character.Body.position;
                return AddSphere(New("Hand", parent));
            }).ToArray();
            for (int i = 0; i < 2; i++) characters[i].Chain.Colliders = new[] { hands[i] };
            hands[0].IsGlobal = false;
            for (int frame = 0; frame < 60; frame++)
            {
                foreach (YaspCollider hand in hands) hand.transform.localPosition = new Vector3(Mathf.Sin(frame * 0.2f), 3f, 0.1f);
                if (frame == 20) hands[1].enabled = false;
                if (frame == 21) hands[1].enabled = true;
                hands[0].enabled = hands[1].enabled;
                YaspSimulation.Simulate(kStep);
                CollectionAssert.AreEqual(Ignored(characters[0]), Array.Empty<int>());
                Assert.AreEqual(hands[1].enabled ? 1 : 0, Ignored(characters[1]).Length, $"Frame {frame}");
                for (int i = 0; i < 2; i++) AssertSame(characters[0].Hair[i].localRotation, characters[1].Hair[i].localRotation, $"Frame {frame}");
            }
        }

        // A hand that moves quickly hits the hair on its way. One that is moved somewhere else at once doesn't.
        [Test]
        public void TeleportsHitNothingOnTheWay()
        {
            Character character = NewCharacters(1)[0];
            YaspCollider hand = NewHand(character);
            hand.transform.localPosition = new Vector3(-0.8f, 3f, 0f);
            Simulate(5);

            // At 30 m/s it could be 2 m, and the middle of the way is the end of a step.
            hand.transform.localPosition = new Vector3(0.8f, 3f, 0f);
            YaspSimulation.Simulate(4f * kStep);
            Assert.Greater(Bend(character), 1e-3f, "Quickly:");

            Simulate(60);
            Assert.Less(Bend(character), 1e-3f);
            hand.transform.localPosition = new Vector3(-1.6f, 3f, 0f);
            YaspSimulation.Simulate(4f * kStep);
            Assert.Less(Bend(character), 1e-3f, "At once:");
        }

        [Test]
        public void FollowsItsShapeAndScale()
        {
            Character[] characters = NewCharacters(1);
            YaspCollider hand = NewHand(characters[0]);
            hand.transform.localPosition = new Vector3(0.6f, 3f, 0f);
            Simulate(5);
            AssertBent(characters, "Too small:");
            hand.transform.localScale = new Vector3(3f, 3f, 3f);
            Simulate(5);
            AssertBent(characters, "Larger:", 0);
            hand.transform.localScale = Vector3.one;
            Simulate(60);
            AssertBent(characters, "Small again:");
            characters[0].Body.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            hand.Radius = 1.2f;
            Simulate(5);
            AssertBent(characters, "Everything is small, and the radius is larger:", 0);
            hand.Radius = 0.2f;
            Simulate(60);
            AssertBent(characters, "It has its old radius:");
            hand.Shape = ColliderShape.Capsule;
            hand.Height = 3f;
            hand.RotationDegrees = new Vector3(0f, 0f, 90f);
            Simulate(5);
            AssertBent(characters, "Long:", 0);
        }

        // Nothing tells when an assigned object gets another parent, so that is looked for a few at a time.
        [Test]
        public void AssignedObjectsThatMoveAreFoundSoon()
        {
            Character[] characters = NewCharacters(2);
            Transform place = New("Place");
            for (int i = 0; i < 40; i++) AddSphere(New("Far away " + i)).transform.position = new Vector3(0f, -50f, 0f);
            YaspCollider hand = AddSphere(New("Elsewhere"));
            hand.Root = place;
            Simulate(2);
            LiveBlock[] blocks = characters.Select(character => Driver.FindBlock(character.Chain)).ToArray();
            place.SetParent(characters[0].Hair[1], false);
            place.localPosition = new Vector3(0.25f, -0.5f, 0f);
            Simulate(30);
            Assert.AreNotSame(blocks[0], Driver.FindBlock(characters[0].Chain), "Its bones move it now.");
            Assert.AreSame(blocks[1], Driver.FindBlock(characters[1].Chain));
            Simulate(60);
            AssertBent(characters, "It is on an own bone:");

            Object.DestroyImmediate(place.gameObject);
            characters[0].Chain.Radius = 0.11f;
            hand.enabled = false;
            hand.enabled = true;
            Simulate(30);
            AssertBent(characters, "It is gone:");
        }

        // Also in a scene where nothing else is global, and for something that belongs to nobody.
        [Test]
        public void CollidersDontNeedACharacter()
        {
            Character[] characters = NewCharacters(2);
            YaspCollider ball = AddSphere(New("Ball"));
            PutAtHair(ball, characters[1]);
            Simulate(5);
            AssertBent(characters, "Ball:", 1);
            Object.DestroyImmediate(ball.gameObject);
            Simulate(60);
            AssertBent(characters, "No ball:");
        }

        [Test]
        public void FreesAllMemory([Values] bool replaceDriver)
        {
            NativeLeakDetectionMode before = NativeLeakDetection.Mode;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.Enabled;
            try
            {
                UnsafeUtility.CheckForLeaks();
                for (int round = 0; round < 3; round++)
                {
                    Character[] characters = NewCharacters(2);
                    for (int i = 0; i < 40; i++) NewHand(characters[i % 2], "Hand " + i);
                    Simulate(2);
                    Object.DestroyImmediate(characters[0].Body.gameObject);
                    Simulate(2);
                    if (replaceDriver)
                    {
                        YaspSimulation.ReplaceDriver(null);
                        YaspSimulation.StartDriver().Settings = Settings;
                    }
                    Object.DestroyImmediate(characters[1].Body.gameObject);
                }
                Assert.AreEqual(0, UnsafeUtility.CheckForLeaks());
            }
            finally
            {
                NativeLeakDetection.Mode = before;
            }
        }

        [Test]
        public void FramesCreateNoGarbage()
        {
            Character[] characters = NewCharacters(2);
            foreach (Character character in characters)
            {
                NewHand(character);
                AddSphere(character.Hair[2]);
                AddFollower(NewHand(character, "Other hand"), character.Head, default);
            }
            Simulate(10);
            Assert.That(() => Simulate(10), Is.Not.AllocatingGCMemory());
        }

        // Next to each other, with 5 m between them.
        private Character[] NewCharacters(int count)
        {
            var characters = new Character[count];
            for (int i = 0; i < count; i++)
            {
                characters[i] = NewCharacter("Body " + i);
                characters[i].Body.position = new Vector3(5f * i, 0f, 0f);
                characters[i].Chain.Radius = 0.1f;
            }
            return characters;
        }

        private YaspCollider NewHand(Character character, string name = "Hand")
        {
            Transform hand = New(name, character.Body);
            hand.localPosition = kAway;
            var collider = hand.gameObject.AddComponent<YaspCollider>();
            Assert.IsFalse(collider.IsGlobal, "Nobody gets this without asking for it.");
            collider.Radius = 0.2f;
            collider.IsGlobal = true;
            return collider;
        }

        private static YaspCollider AddSphere(Transform obj)
        {
            var collider = obj.gameObject.AddComponent<YaspCollider>();
            collider.Radius = 0.2f;
            collider.IsGlobal = true;
            return collider;
        }

        private static YaspParentConstraint AddFollower(YaspCollider hand, Transform source, Vector3 offset)
        {
            var constraint = hand.gameObject.AddComponent<YaspParentConstraint>();
            constraint.Sources.Add(new ConstraintSource(source) { PositionOffset = offset });
            return constraint;
        }

        private static void PutAtHair(YaspCollider hand, Character character) => hand.transform.position = character.Body.position + kAtHair;

        private static void Simulate(int frames)
        {
            for (int i = 0; i < frames; i++) YaspSimulation.Simulate(kStep);
        }

        private static float Bend(Character character) => Quaternion.Angle(Quaternion.identity, character.Hair[0].localRotation);

        private static void AssertBent(IEnumerable<Character> characters, string what, params int[] expected)
        {
            int[] bent = characters.Select((character, i) => (character, i)).Where(pair => Bend(pair.character) > 1f).Select(pair => pair.i).ToArray();
            CollectionAssert.AreEqual(expected, bent, what);
        }

        private static int[] Ignored(Character character)
        {
            GlobalData data = Sim(character.Chain).Data.Globals;
            if (data.Count == 0) return Array.Empty<int>();
            GlobalReach reach = data.Reach[0];
            return data.Ignored.ToArray().Skip(reach.FirstIgnored).Take(reach.IgnoredCount).ToArray();
        }

        private static GlobalPose PoseOf(YaspCollider collider)
        {
            Assert.IsTrue(Driver.Globals.TryGetId(collider, out int id));
            GlobalData data = default;
            Driver.Globals.Colliders.Share(ref data);
            return data.Poses.ToArray().Take(data.Count).Single(pose => pose.Id == id);
        }
    }
}
