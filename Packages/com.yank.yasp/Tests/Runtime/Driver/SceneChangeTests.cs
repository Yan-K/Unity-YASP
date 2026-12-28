using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    // Adding, removing, switching and moving things while the scene plays.
    public class SceneChangeTests : DriverFixture
    {
        // Of a step. The clock of a chain counts these together, which shows whether it carried on.
        private const float kPart = 0.3f;

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void BonesGoBackToTheirRestPose()
        {
            Character character = NewCharacter();
            character.Hair[1].localRotation = Turned(40f);
            character.Hair[1].localPosition = new Vector3(5f, 0f, 0f);
            character.Hair[1].localScale = new Vector3(2f, 2f, 2f);
            YaspSimulation.Simulate(kStep);
            AssertSame(Quaternion.identity, character.Hair[1].localRotation);
            AssertSame(new Vector3(0f, 1f, 0f), character.Hair[1].localPosition);

            // Chains don't change the scale, so whoever did still decides about it.
            AssertSame(new Vector3(2f, 2f, 2f), character.Hair[1].localScale);
        }

        // The rest pose is the one from when it is switched on. The first simulation comes after the Animator, which is too late.
        [Test]
        public void SwitchingOnForTheFirstTimeTakesTheRestPose()
        {
            Transform body = New("Body");
            Transform[] hair = NewLine(body, "Hair 1", "Hair 2");
            Transform[] ribbon = NewLine(body, "Ribbon 1", "Ribbon 2");
            ribbon[0].gameObject.SetActive(false);
            var off = ribbon[0].gameObject.AddComponent<YaspChain>();
            hair[0].gameObject.AddComponent<YaspChain>();
            ribbon[1].localRotation = Turned(40f);
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), ribbon[1].localRotation, "While it is off:");

            LiveBlock block = Driver.FindBlock(off);
            ribbon[0].gameObject.SetActive(true);
            ribbon[1].localRotation = Turned(70f);
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), ribbon[1].localRotation, "When it is on:");
            Assert.AreSame(block, Driver.FindBlock(off), "Nothing had to be built again.");
        }

        // Like clothes that are put on while the scene plays, but not shown yet.
        [Test]
        public void ComponentsThatAreAddedWhileOffAreFoundWithTheNextChange()
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            Transform[] ribbon = NewLine(character.Body, "Ribbon 1", "Ribbon 2");
            ribbon[0].gameObject.SetActive(false);
            var off = ribbon[0].gameObject.AddComponent<YaspChain>();
            NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            LiveBlock block = Driver.FindBlock(off);
            Assert.AreSame(Driver.FindBlock(character.Chain), block);

            ribbon[1].localRotation = Turned(40f);
            ribbon[0].gameObject.SetActive(true);
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), ribbon[1].localRotation);
            Assert.AreSame(block, Driver.FindBlock(off), "Nothing had to be built again.");
        }

        // Wherever something has put the bones while the chain was off is where they rest from then on. SwitchingTests has those that nothing has
        // moved.
        [Test]
        public void SwitchingOnAgainTakesTheRestPose([Values] bool wholeObject, [Values] bool withinAFrame)
        {
            Character character = NewCharacter();
            SimulatePart();
            LiveBlock block = Driver.FindBlock(character.Chain);
            Switch(character, wholeObject, false);
            if (!withinAFrame) SimulatePart();
            character.Hair[1].localRotation = Turned(40f);
            character.Hair[1].localPosition = new Vector3(0f, 2f, 0f);
            Switch(character, wholeObject, true);
            character.Hair[1].localRotation = Turned(70f);
            SimulatePart();
            AssertSame(Turned(40f), character.Hair[1].localRotation);
            AssertSame(new Vector3(0f, 2f, 0f), character.Hair[1].localPosition);
            Assert.AreEqual(kPart, Clock(character.Chain).Remainder, 1e-4f, "Time starts again.");

            // It is also the one to go back to.
            character.Hair[1].localRotation = Turned(70f);
            character.Chain.ResetOnDisable = true;
            Switch(character, wholeObject, false);
            AssertSame(Turned(40f), character.Hair[1].localRotation, "Reset:");
            Switch(character, wholeObject, true);
            Assert.AreSame(block, Driver.FindBlock(character.Chain), "Nothing had to be built again.");

            NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            SimulatePart();
            AssertSame(Turned(40f), character.Hair[1].localRotation, "After a rebuild:");
            character.Hair[1].localRotation = Turned(70f);
            Switch(character, wholeObject, false);
            AssertSame(Turned(40f), character.Hair[1].localRotation, "Reset after a rebuild:");
        }

        // What the simulation left in the scene isn't an animation, so the bones go back to the last one from before that.
        [Test]
        public void SwitchingOnAgainKeepsTheAnimatedPose()
        {
            Character character = NewCharacter();
            character.Chain.BonesAreAnimated = true;
            character.Hair[1].localRotation = Turned(40f);
            YaspSimulation.Simulate(kStep);
            character.Chain.BonesAreAnimated = false;
            YaspSimulation.Simulate(kStep);
            AssertSame(Quaternion.identity, Input(character.Chain, character.Hair[1]).Rotation);

            Switch(character, false, false);
            YaspSimulation.Simulate(kStep);
            character.Chain.BonesAreAnimated = true;
            Switch(character, false, true);
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), Input(character.Chain, character.Hair[1]).Rotation);
        }

        [Test]
        public void SwitchingOnLeavesTheRestPoseOfOtherChainsAlone()
        {
            Character character = NewCharacter();
            character.Chain.ExcludeOtherChains = false;
            var lower = character.Hair[1].gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            foreach (YaspChain chain in new[] { character.Chain, lower })
            {
                chain.enabled = false;
                character.Hair[1].localRotation = Turned(40f);
                chain.enabled = true;
                YaspSimulation.Simulate(kStep);
                AssertSame(Quaternion.identity, character.Hair[1].localRotation, "The other one is moving it:");
            }

            foreach (YaspChain chain in new[] { character.Chain, lower }) chain.enabled = false;
            character.Hair[1].localRotation = Turned(40f);
            lower.enabled = true;
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), character.Hair[1].localRotation, "Both were off:");
        }

        // events.md, E6, as YASP does it: at once, and without another rest pose.
        [Test]
        public void NewBonesSettingsKeepTheRestPose()
        {
            Character character = NewCharacter();
            SimulatePart();
            character.Hair[1].localRotation = Turned(40f);
            character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            SimulatePart();
            AssertSame(Quaternion.identity, character.Hair[1].localRotation);
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f);

            character.Chain.BranchMode = BranchMode.Average;
            SimulatePart();
            Assert.AreEqual(3 * kPart, Clock(character.Chain).Remainder, 1e-4f);

            character.Chain.Colliders = new[] { character.Head.gameObject.AddComponent<YaspCollider>() };
            character.Chain.ResetMotion();
            SimulatePart();
            Assert.AreEqual(kPart, Clock(character.Chain).Remainder, 1e-4f);
            character.Chain.Colliders = null;
            SimulatePart();
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f);
        }

        // The same hair twice, and something changes in the middle of a swing.
        [TestCase("tip", 2)]
        [TestCase("ignored", 1)]
        [TestCase("colliders", 3)]
        [TestCase("new bone", 2)]
        [TestCase("branch mode", 2)]
        public void BonesThatDontChangeKeepSwinging(string change, int same)
        {
            Character character = NewCharacter(), other = NewCharacter();
            // So that the last bone swings too.
            if (change == "colliders") character.Chain.TipOffset = other.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            if (change == "branch mode")
            {
                foreach (Character each in new[] { character, other })
                {
                    New("Left", each.Hair[2]).localPosition = new Vector3(-0.2f, 1f, 0f);
                    New("Right", each.Hair[2]).localPosition = new Vector3(0.2f, 1f, 0f);
                    each.Chain.BranchMode = BranchMode.Still;
                }
            }
            void Simulate(int steps)
            {
                for (int i = 0; i < steps; i++) YaspSimulation.Simulate(kStep);
            }
            Simulate(1);
            foreach (Character each in new[] { character, other }) each.Head.localRotation = Turned(60f);
            Simulate(3);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, character.Hair[same - 1].localRotation), 1f, "Nothing swings.");
            if (change == "tip") character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            else if (change == "ignored") character.Chain.Ignored = new[] { character.Hair[2] };
            else if (change == "branch mode") character.Chain.BranchMode = BranchMode.FirstChild;
            else if (change == "colliders") character.Chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() };
            else NewLine(character.Hair[2], "New");
            if (change == "colliders") character.Chain.Colliders[0].transform.position = new Vector3(500f, 0f, 0f);
            for (int i = 0; i < 5; i++)
            {
                Simulate(1);
                for (int bone = 0; bone < same; bone++) AssertSame(other.Hair[bone].localRotation, character.Hair[bone].localRotation, $"Bone {bone}, step {i}.");
            }
            if (same < character.Hair.Length)
                Assert.Greater(Quaternion.Angle(other.Hair[same].localRotation, character.Hair[same].localRotation), 1f, "Nothing has changed.");
        }

        // The last bone can only turn with the tip.
        [Test]
        public void BonesThatAreLeftOutGoBackToTheirRestPose([Values] bool animated, [Values] bool another)
        {
            Character character = NewCharacter();
            character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            YaspSimulation.Simulate(kStep);
            character.Head.localRotation = Turned(60f);
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, character.Hair[2].localRotation), 1f, "Nothing swings.");
            if (animated) character.Hair[2].localRotation = Turned(25f);
            // It starts somewhere else, or leaves out the last one.
            if (another) character.Chain.Root = NewLine(character.Head, "Other 1", "Other 2")[0];
            else character.Chain.Ignored = new[] { character.Hair[2] };
            YaspSimulation.Simulate(kStep);
            AssertSame(animated ? Turned(25f) : Quaternion.identity, character.Hair[2].localRotation);
            if (another) AssertSame(Quaternion.identity, character.Hair[1].localRotation);
            else Assert.Greater(Quaternion.Angle(Quaternion.identity, character.Hair[0].localRotation), 1f);
        }

        // There are so few objects that all of them are looked at in the first frame. For more, see MovedBonesCanKeepTheirPlace.
        [Test]
        public void BonesThatMoveOutOfAChainStayWhereTheyArePut()
        {
            Character character = NewCharacter();
            Transform hand = New("Hand", character.Body);
            YaspSimulation.Simulate(kStep);
            character.Head.localRotation = Turned(60f);
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            character.Hair[1].SetParent(hand, false);
            Quaternion turned = character.Hair[1].localRotation;
            Vector3 place = character.Hair[1].localPosition;
            Assert.Greater(Quaternion.Angle(Quaternion.identity, turned), 1f, "Nothing swings.");
            YaspSimulation.Simulate(kStep);
            AssertSame(turned, character.Hair[1].localRotation);
            AssertSame(place, character.Hair[1].localPosition);
        }

        [Test]
        public void BonesOfAnotherChainAreNotPutBack()
        {
            Character character = NewCharacter();
            var inner = character.Hair[1].gameObject.AddComponent<YaspChain>();
            inner.TipOffset = new Vector3(0f, 0.5f, 0f);
            inner.enabled = false;
            character.Chain.ExcludeOtherChains = false;
            YaspSimulation.Simulate(kStep);
            inner.enabled = true;
            character.Head.localRotation = Turned(60f);
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            character.Chain.ExcludeOtherChains = true;
            YaspSimulation.Simulate(0f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, character.Hair[2].localRotation), 1f);
        }

        // Such as a script that adds chains to a character that it has just loaded.
        [Test]
        public void SettingUpANewChainKeepsTheRestPose()
        {
            Character character = NewCharacter();
            character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            character.Hair[1].localRotation = Turned(40f);
            YaspSimulation.Simulate(kStep);
            AssertSame(Quaternion.identity, character.Hair[1].localRotation);
        }

        // It starts from where it is then, and swings around the same rest pose as before.
        [Test]
        public void BonesCanBeLeftOutForAWhile()
        {
            Character character = NewCharacter();
            character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            YaspSimulation.Simulate(kStep);
            character.Chain.Ignored = new[] { character.Hair[2] };
            YaspSimulation.Simulate(kStep);
            character.Hair[2].localRotation = Turned(40f);
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), character.Hair[2].localRotation, "Left out:");
            character.Chain.Ignored = null;
            YaspSimulation.Simulate(0f);
            AssertSame(Turned(40f), character.Hair[2].localRotation, "Back again:");
            YaspSimulation.Simulate(kStep);
            Assert.That(Quaternion.Angle(Quaternion.identity, character.Hair[2].localRotation), NUnit.Framework.Is.InRange(1f, 39f));
            for (int i = 0; i < 300; i++) YaspSimulation.Simulate(kStep);
            AssertSame(Quaternion.identity, character.Hair[2].localRotation, "In the end:");
        }

        [Test]
        public void AnimatedBonesAreTheInput()
        {
            Character character = NewCharacter();
            character.Chain.BonesAreAnimated = true;
            character.Hair[1].localRotation = Turned(40f);
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), Input(character.Chain, character.Hair[1]).Rotation);

            // Some frames have no new animation.
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), Input(character.Chain, character.Hair[1]).Rotation);

            character.Hair[1].localRotation = Turned(50f);
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(50f), Input(character.Chain, character.Hair[1]).Rotation);

            character.Chain.BonesAreAnimated = false;
            YaspSimulation.Simulate(kStep);
            AssertSame(Quaternion.identity, Input(character.Chain, character.Hair[1]).Rotation);

            // The rest pose that the simulation wrote in between isn't an animation either.
            character.Chain.BonesAreAnimated = true;
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(50f), Input(character.Chain, character.Hair[1]).Rotation);
        }

        [Test]
        public void TheAnimatedPoseIsStillKnownAfterARebuild()
        {
            Character character = NewCharacter();
            character.Chain.BonesAreAnimated = true;
            character.Hair[1].localRotation = Turned(40f);
            YaspSimulation.Simulate(kStep);
            character.Chain.BonesAreAnimated = false;
            YaspSimulation.Simulate(kStep);
            AssertSame(Quaternion.identity, Input(character.Chain, character.Hair[1]).Rotation);

            NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            character.Chain.BonesAreAnimated = true;
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(40f), Input(character.Chain, character.Hair[1]).Rotation);
        }

        [Test]
        public void SwitchedOffChainsLeaveTheirBonesAlone([Values] bool wholeObject, [Values] bool reset)
        {
            Character character = NewCharacter();
            Character other = NewCharacter();
            character.Chain.BonesAreAnimated = true;
            character.Chain.ResetOnDisable = reset;
            character.Hair[1].localRotation = Turned(40f);
            SimulatePart();
            LiveBlock block = Driver.FindBlock(character.Chain);

            Switch(character, wholeObject, false);
            AssertSame(reset ? Quaternion.identity : Turned(40f), character.Hair[1].localRotation);
            character.Hair[1].localRotation = Turned(70f);
            SimulatePart();
            AssertSame(Turned(70f), character.Hair[1].localRotation);

            Switch(character, wholeObject, true);
            SimulatePart();
            AssertSame(Turned(70f), Input(character.Chain, character.Hair[1]).Rotation, "From the pose it has now:");
            Assert.AreSame(block, Driver.FindBlock(character.Chain), "Nothing had to be built again.");
            Assert.AreEqual(kPart, Clock(character.Chain).Remainder, 1e-4f, "Time starts again.");
            Assert.AreEqual(3 * kPart, Clock(other.Chain).Remainder, 1e-4f, "Others carry on.");
        }

        [Test]
        public void OtherChainsCarryOnWhenSomethingIsAddedOrRemoved()
        {
            Character character = NewCharacter();
            Transform[] tail = NewLine(character.Body, "Tail 1", "Tail 2");
            character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            SimulatePart();
            var added = tail[0].gameObject.AddComponent<YaspChain>();
            SimulatePart();
            Assert.AreEqual(2, Description(character.Chain).Chains.Count);
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f);
            Assert.AreEqual(kPart, Clock(added).Remainder, 1e-4f);

            Object.DestroyImmediate(added);
            SimulatePart();
            Assert.AreEqual(1, Description(character.Chain).Chains.Count);
            Assert.AreEqual(3 * kPart, Clock(character.Chain).Remainder, 1e-4f);
        }

        [Test]
        public void NewBonesAreFound([Values] bool below)
        {
            Character character = NewCharacter();
            SimulatePart();
            LiveBlock block = Driver.FindBlock(character.Chain);

            // Something that no chain cares about.
            New("Hat", character.Head);
            SimulatePart();
            Assert.AreSame(block, Driver.FindBlock(character.Chain));
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f);

            Transform added = NewLine(character.Hair[below ? 2 : 0], "New")[0];
            SimulatePart();
            Assert.IsTrue(Simulates(character.Chain, added));
            Assert.AreEqual(3 * kPart, Clock(character.Chain).Remainder, 1e-4f, "The others carry on.");
        }

        // Only one bone, without an end: there is nothing to move until it gets a child.
        [Test]
        public void ChainsCanGetTheirFirstBoneLater()
        {
            Transform bone = NewLine(New("Body"), "Bone")[0];
            var chain = bone.gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            Assert.IsEmpty(Description(chain).Chains);
            NewLine(bone, "Child");
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(1, Description(chain).Chains.Count);
        }

        // Branches of one bone don't move either. The new bone can be below any of them.
        [Test]
        public void BranchesCanGetTheirSecondBoneLater([Values] bool anotherIsLonger, [Values] bool below)
        {
            Transform root = New("Root", New("Body"));
            Transform left = NewLine(root, "Left")[0], right = NewLine(root, "Right")[0];
            if (anotherIsLonger) NewLine(right, "Right 2");
            var chain = root.gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(anotherIsLonger ? 1 : 0, Description(chain).Chains.Count);
            Transform added = below ? NewLine(left, "Left 2")[0] : NewLine(root, "Middle", "Middle 2")[1];
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(1, Description(chain).Chains.Count);
            Assert.IsTrue(Simulates(chain, added));
        }

        // The number of objects stays the same, and the component isn't on any of them.
        [Test]
        public void BonesThatMoveWithinTheCharacterAreFoundSoon()
        {
            Character character = NewCharacter();
            Object.DestroyImmediate(character.Chain);
            Transform hand = New("Hand", character.Body);
            var chain = character.Body.gameObject.AddComponent<YaspChain>();
            chain.Root = character.Hair[0];
            YaspSimulation.Simulate(kStep);
            character.Hair[0].SetParent(hand, false);
            SimulateUntilAllAreChecked();
            Assert.IsTrue(Simulates(chain, hand));
            Assert.IsFalse(Simulates(chain, character.Head));
        }

        [Test]
        public void ConstrainedObjectsThatMoveWithinTheCharacterAreFoundSoon()
        {
            Character character = NewCharacter();
            Transform hand = New("Hand", character.Body);
            var constraint = character.Body.gameObject.AddComponent<YaspRotationConstraint>();
            constraint.ConstrainedObject = character.Head;
            YaspSimulation.Simulate(kStep);
            character.Head.SetParent(hand, false);
            SimulateUntilAllAreChecked();
            Assert.IsTrue(Simulates(constraint, hand));
        }

        // The component isn't on any of these either, but there are more or fewer objects below the root after that.
        [Test]
        public void ObjectsThatLeaveTheCharacterAreFoundAtOnce([Values("root", "bone", "constrained object")] string what, [Values] bool toAnother)
        {
            Character character = NewCharacter(), other = NewCharacter("Other");
            Object.DestroyImmediate(character.Chain);
            AddManyBones(character);
            Transform hat = New("Hat", character.Head);
            var chain = character.Body.gameObject.AddComponent<YaspChain>();
            chain.Root = character.Hair[0];
            var constraint = character.Body.gameObject.AddComponent<YaspRotationConstraint>();
            constraint.ConstrainedObject = hat;
            Transform moved = what == "root" ? character.Hair[0] : what == "bone" ? character.Hair[2] : hat;
            YaspComponent component = what == "constrained object" ? constraint : (YaspComponent)chain;
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            Transform before = moved.parent;
            Assert.IsTrue(Simulates(component, before));
            moved.SetParent(toAnother ? other.Head : null, false);
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(what != "bone", Simulates(component, moved));
            Assert.AreEqual(what == "bone", Simulates(component, before));
        }

        [Test]
        public void AddedAndRemovedBonesAreFoundAtOnce([Values] bool added)
        {
            Character character = NewCharacter();
            Transform end = AddManyBones(character);
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            int count = Description(character.Chain).Simulation.Chains[0].Nodes.Count;
            if (added) NewLine(end, "New");
            else Object.DestroyImmediate(end.gameObject);
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(count + (added ? 1 : -1), Description(character.Chain).Simulation.Chains[0].Nodes.Count);
        }

        // Unity tells the component, also when something above it moves.
        [Test]
        public void ComponentsThatMoveWithinTheCharacterAreFoundAtOnce([Values] bool constrained, [Values] bool above)
        {
            Character character = NewCharacter();
            AddManyBones(character);
            Transform hand = New("Hand", character.Body), hat = New("Hat", character.Head);
            YaspComponent component = constrained ? hat.gameObject.AddComponent<YaspRotationConstraint>() : (YaspComponent)character.Chain;
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            LiveBlock block = Driver.FindBlock(component);
            (above ? character.Head : component.transform).SetParent(hand, false);
            YaspSimulation.Simulate(kStep);
            Assert.AreNotSame(block, Driver.FindBlock(component));
            if (!above) Assert.IsTrue(Simulates(component, hand));
        }

        // As many objects as before, so until then the block still has the one that is gone.
        [Test]
        public void ObjectsThatAreReplacedInTheSameFrameAreFoundSoon([Values("bone", "last bone", "root", "constrained object", "source")] string what)
        {
            Character character = NewCharacter();
            Object.DestroyImmediate(character.Chain);
            Transform end = AddManyBones(character), hat = New("Hat", character.Head), source = New("Source", character.Body);
            var chain = character.Body.gameObject.AddComponent<YaspChain>();
            chain.Root = character.Hair[0];
            chain.Gravity = 0.5f;
            var constraint = character.Body.gameObject.AddComponent<YaspPositionConstraint>();
            constraint.ConstrainedObject = hat;
            constraint.Sources.Add(new ConstraintSource(source));
            character.Body.localRotation = Turned(60f);
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);

            Transform old = what switch
            {
                "bone" => character.Hair[1],
                "last bone" => end,
                "root" => character.Hair[0],
                "source" => source,
                _ => hat
            };
            Transform added = New("New", old.parent);
            added.localPosition = new Vector3(0f, 1f, 0f);
            while (old.childCount > 0) old.GetChild(0).SetParent(added, false);
            int count = character.Body.hierarchyCount - 1;
            Object.DestroyImmediate(old.gameObject);
            Assert.AreEqual(count, character.Body.hierarchyCount);
            for (int i = 0; i < HierarchyWatch.kFramesForAll; i++)
            {
                YaspSimulation.Simulate(kStep);
                foreach (Transform obj in character.Body.GetComponentsInChildren<Transform>(true))
                    Assert.IsTrue(math.all(math.isfinite((float3)obj.position)), $"Frame {i}: {obj.name}");
            }

            // Without the root there is no chain, and without the constrained object no constraint.
            LiveBlock block = Driver.FindBlock(what == "root" ? constraint : (YaspComponent)chain);
            Assert.IsFalse(block.Description.Nodes.Exists(obj => !(obj is null) && obj == null), "It still has the old one.");
            Assert.AreEqual(what == "root", Driver.FindBlock(chain) == null);
            Assert.AreEqual(what == "constrained object", Driver.FindBlock(constraint) == null);
            if (what == "source") Assert.IsEmpty(block.Description.Simulation.Constraints[0].Sources);
            if (what != "bone" && what != "last bone") return;
            Assert.IsTrue(Simulates(chain, added));
            AssertSame(added.position, Sim(chain).GetOutputWorld(Node(chain, added)).Position);
        }

        // Until somebody notices, the chain goes on writing the old local pose, and the place is lost. Known limits says that, and how to avoid
        // it: with Ignored, or with the chain on the first bone instead of only having that as its root.
        [Test]
        public void MovedBonesCanKeepTheirPlace([Values("bone", "last bone", "first bone")] string what, [Values] bool avoided, [Values] bool keepWorld)
        {
            Character character = NewCharacter();
            character.Body.gameObject.AddComponent<Animator>();
            Transform end = AddManyBones(character), hand = New("Hand", character.Body);
            Transform moved = what == "bone" ? character.Hair[1] : what == "last bone" ? end : character.Hair[0];
            YaspChain chain = character.Chain;
            if (what == "first bone" && !avoided)
            {
                Object.DestroyImmediate(chain);
                chain = character.Body.gameObject.AddComponent<YaspChain>();
                chain.Root = moved;
            }
            chain.Gravity = 0.5f;
            character.Body.localRotation = Turned(60f);
            hand.localPosition = new Vector3(2f, 0f, 0f);
            hand.localRotation = Turned(90f);
            for (int i = 0; i < 16; i++) YaspSimulation.Simulate(kStep);

            if (what != "first bone" && avoided) chain.Ignored = new[] { moved };
            moved.SetParent(hand, keepWorld);
            if (!keepWorld) moved.SetLocalPositionAndRotation(new Vector3(0.5f, 0.2f, 0f), Turned(30f));
            Vector3 place = moved.localPosition;
            Quaternion turn = moved.localRotation;
            for (int i = 0; i < HierarchyWatch.kFramesForAll + 10; i++) YaspSimulation.Simulate(kStep);
            Assert.AreEqual(what == "first bone", Simulates(chain, moved));
            if (!avoided)
            {
                Assert.Greater(Vector3.Distance(place, moved.localPosition), 0.1f, "Known limits doesn't have to say it any more.");
                return;
            }
            AssertSame(place, moved.localPosition);
            // The first one still swings there.
            if (what != "first bone") AssertSame(turn, moved.localRotation);
        }

        // Nothing is simulated then, but a few objects are still looked at in every frame.
        [Test]
        public void BonesThatMoveWhileEverythingIsOffAreFoundSoon(
            [Values("component", "object", "linked")] string how, [Values(1, 5)] int framesOff)
        {
            Character character = NewCharacter();
            Object.DestroyImmediate(character.Chain);
            for (int i = 0; i < 200; i++) New("Other", character.Head);
            Transform hand = New("Hand", character.Body);
            var chain = character.Body.gameObject.AddComponent<YaspChain>();
            chain.Root = character.Hair[0];
            chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            Character other = NewCharacter("Other");
            if (how == "linked") New("Follower", other.Body).gameObject.AddComponent<YaspPositionConstraint>().Sources.Add(new ConstraintSource(character.Hair[1]));
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(how == "linked", Driver.FindBlock(chain) == Driver.FindBlock(other.Chain));
            void SwitchAll(bool on)
            {
                if (how == "object") character.Body.gameObject.SetActive(on);
                else chain.enabled = on;
                if (how != "linked") return;
                foreach (YaspComponent component in other.Body.GetComponentsInChildren<YaspComponent>(true)) component.enabled = on;
            }

            SwitchAll(false);
            for (int i = 0; i < 2; i++) YaspSimulation.Simulate(kStep);
            character.Hair[1].SetParent(hand, false);
            for (int i = 1; i < framesOff; i++) YaspSimulation.Simulate(kStep);
            SwitchAll(true);
            SimulateUntilAllAreChecked();
            Assert.IsTrue(Simulates(chain, character.Hair[0]));
            Assert.IsFalse(Simulates(chain, character.Hair[1]));
        }

        // Also when only an animation switches it on, which nothing tells.
        [Test]
        public void ConstrainedObjectsThatMoveWhileEverythingIsOffAreFoundSoon()
        {
            Character character = NewCharacter();
            character.Chain.enabled = false;
            for (int i = 0; i < 200; i++) New("Other", character.Head);
            Transform hand = New("Hand", character.Body), hat = New("Hat", character.Head);
            hand.localPosition = new Vector3(1f, 0f, 0f);
            var constraint = character.Body.gameObject.AddComponent<YaspPositionConstraint>();
            constraint.ConstrainedObject = hat;
            constraint.Sources.Add(new ConstraintSource(character.Body));
            var active = typeof(YaspConstraint).GetField("active", BindingFlags.Instance | BindingFlags.NonPublic);
            YaspSimulation.Simulate(kStep);
            AssertSame(character.Body.position, hat.position);
            active.SetValue(constraint, false);
            for (int i = 0; i < 2; i++) YaspSimulation.Simulate(kStep);
            hat.SetParent(hand, false);
            YaspSimulation.Simulate(kStep);
            active.SetValue(constraint, true);
            SimulateUntilAllAreChecked();
            Assert.IsTrue(Simulates(constraint, hand));
            AssertSame(character.Body.position, hat.position);
        }

        // There, nothing that is simulated is switched on.
        [Test]
        public void AChainWithoutBonesFindsTheOnesThatItGets([Values] bool within)
        {
            Character character = NewCharacter();
            character.Chain.enabled = false;
            Transform empty = New("Empty", character.Body);
            var chain = character.Body.gameObject.AddComponent<YaspChain>();
            chain.Root = empty;
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            Assert.AreEqual(1, Description(chain).Chains.Count, "Only the hair.");
            if (within) character.Hair[1].SetParent(empty, false);
            else NewLine(empty, "New 1", "New 2");
            for (int i = 0; i < (within ? 30 : 1); i++) YaspSimulation.Simulate(kStep);
            Assert.IsTrue(Simulates(chain, empty));
        }

        // The number of objects stays the same.
        [Test]
        public void OnlyAFewObjectsAreLookedAtInEveryFrame()
        {
            HierarchyWatch watch = NewWatch(200, out _, out Transform hand, out Transform[] bones);
            Assert.IsFalse(FindsSoon(watch));
            bones[190].SetParent(hand, false);
            Assert.IsFalse(watch.FindsChange(), "It can wait.");
            Assert.IsTrue(FindsSoon(watch));
        }

        [Test]
        public void EveryBoneThatMovesIsFoundSoon([Values(1, 118, 119, 200)] int count)
        {
            HierarchyWatch watch = NewWatch(count, out Transform body, out Transform hand, out Transform[] bones);
            // Backwards, so that each of them was looked at right before that.
            for (int i = count - 1; i >= 0; i--)
            {
                bones[i].SetParent(hand, false);
                Assert.IsTrue(FindsSoon(watch), bones[i].name);
                bones[i].SetParent(body, false);
                Assert.IsFalse(FindsSoon(watch), bones[i].name);
            }
        }

        // The number of objects is the same as before.
        [Test]
        public void ABoneThatIsReplacedInTheSameFrameIsFoundSoon()
        {
            HierarchyWatch watch = NewWatch(200, out Transform body, out _, out Transform[] bones);
            Assert.IsFalse(watch.FindsChange());
            Object.DestroyImmediate(bones[190].gameObject);
            New("New", body);
            Assert.IsTrue(FindsSoon(watch));
        }

        // Nothing tells about these, and their poses aren't wrong until then.
        [Test]
        public void OtherObjectsThatMoveIntoAChainAreFoundSoon()
        {
            Character character = NewCharacter();
            Transform end = character.Hair[2];
            for (int i = 0; i < 200; i++) end = New("Hair", end);
            Transform hat = New("Hat", character.Head);
            YaspSimulation.Simulate(kStep);
            hat.SetParent(end, false);
            for (int i = 0; i < 30; i++) YaspSimulation.Simulate(kStep);
            Assert.IsTrue(Simulates(character.Chain, hat));
        }

        // events.md, E3. The root rests where it is put, wherever that is.
        [Test]
        public void ChainsStartAgainWhenTheirRootGetsAnotherParent([Values] bool keepWorld)
        {
            Character character = NewCharacter();
            Transform hand = New("Hand", character.Body);
            hand.localPosition = new Vector3(2f, 0f, 0f);
            hand.localRotation = Turned(90f);
            SimulatePart();
            character.Hair[0].SetParent(hand, keepWorld);
            SimulatePart();
            Assert.AreEqual(kPart, Clock(character.Chain).Remainder, 1e-4f);
            // The head is at (0, 1.5, 0) and the hair one meter above it.
            Vector3 place = keepWorld ? new Vector3(2.5f, 2f, 0f) : new Vector3(0f, 1f, 0f);
            Quaternion turn = keepWorld ? Turned(-90f) : Quaternion.identity;
            AssertSame(turn, character.Hair[0].localRotation);
            AssertSame(place, character.Hair[0].localPosition);

            character.Hair[0].SetParent(null, keepWorld);
            SimulatePart();
            Assert.AreEqual(kPart, Clock(character.Chain).Remainder, 1e-4f);
            AssertSame(keepWorld ? new Vector3(0f, 2.5f, 0f) : place, character.Hair[0].localPosition);
            AssertSame(Quaternion.identity, character.Hair[0].localRotation);
        }

        // events.md, E4.
        [Test]
        public void ChainsCarryOnWhenSomethingAboveGetsAnotherParent([Values] bool keepWorld)
        {
            Character character = NewCharacter();
            Transform hand = New("Hand", character.Body);
            hand.localPosition = new Vector3(2f, 0f, 0f);
            SimulatePart();
            character.Head.SetParent(hand, keepWorld);
            for (int i = 0; i < 30; i++) YaspSimulation.Simulate(0f);
            SimulatePart();
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f);
            AssertSame(character.Head.position, Sim(character.Chain).GetOutputWorld(Node(character.Chain, character.Head)).Position);
        }

        // From the top down the bones are still in the same order.
        [Test]
        public void ChainsWithAnotherShapeCarryOn()
        {
            Character character = NewCharacter();
            Transform end = NewLine(character.Hair[2], "End")[0];
            SimulatePart();
            Transform[] before = Description(character.Chain).Nodes.ToArray();
            end.SetParent(character.Hair[1], false);
            for (int i = 0; i < 5; i++) YaspSimulation.Simulate(0f);
            SimulatePart();
            Assert.IsTrue(before.SequenceEqual(Description(character.Chain).Nodes));
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f);
        }

        [Test]
        public void ChainsCarryOnInAnotherCharacter()
        {
            Character character = NewCharacter();
            Character other = NewCharacter("Other");
            other.Body.position = new Vector3(3f, 0f, 0f);
            SimulatePart();
            character.Head.SetParent(other.Head, false);
            SimulatePart();
            Assert.AreSame(Driver.FindBlock(other.Chain), Driver.FindBlock(character.Chain));
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f);
            Assert.AreEqual(2 * kPart, Clock(other.Chain).Remainder, 1e-4f);

            character.Head.SetParent(null, false);
            SimulatePart();
            Assert.AreNotSame(Driver.FindBlock(other.Chain), Driver.FindBlock(character.Chain));
            Assert.AreEqual(3 * kPart, Clock(character.Chain).Remainder, 1e-4f);
            Assert.AreEqual(3 * kPart, Clock(other.Chain).Remainder, 1e-4f);
        }

        [Test]
        public void ResettingStartsAgain()
        {
            Character character = NewCharacter();
            Character other = NewCharacter();
            SimulatePart();
            character.Chain.ResetMotion();
            SimulatePart();
            Assert.AreEqual(kPart, Clock(character.Chain).Remainder, 1e-4f);
            Assert.AreEqual(2 * kPart, Clock(other.Chain).Remainder, 1e-4f);
            SimulatePart();
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f, "Only once.");

            // The simulation uses up how it starts again, but preparing once more tells the same.
            character.Chain.ResetMotion();
            character.Chain.Teleport();
            SimulatePart();
            Driver.FindBlock(character.Chain).Prepare(StepRule.Default, kStep);
            Assert.AreEqual(ClockState.Reset, Clock(character.Chain).State);
        }

        // Only colliders and constraints look at where things were, so these two look into the block.
        [Test]
        public void OldMovementIsIgnoredAfterATeleportAndABreak()
        {
            Character character = NewCharacter();
            var constraint = New("Eye").gameObject.AddComponent<YaspRotationConstraint>();
            YaspSimulation.Simulate(kStep);
            // In the editor, new components say that they were reset.
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(IgnoresMovement(character.Chain));
            Assert.IsFalse(IgnoresMovement(constraint));

            character.Chain.Teleport();
            constraint.enabled = false;
            YaspSimulation.Simulate(kStep);
            constraint.enabled = true;
            Assert.IsTrue(IgnoresMovement(character.Chain), "Teleport:");
            Assert.IsTrue(IgnoresMovement(constraint), "Break:");

            // It is the same for all of a character, so switching one of its chains has to leave it alone.
            YaspChain tail = NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            tail.enabled = false;
            YaspSimulation.Simulate(kStep);
            tail.enabled = true;
            Assert.IsFalse(IgnoresMovement(tail), "Switched on:");
        }

        [Test]
        public void TheLastFrameIsStillKnownAfterARebuild()
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            character.Head.localPosition = new Vector3(1f, 2f, 3f);
            character.Head.localRotation = Turned(30f);
            YaspSimulation.Simulate(kStep);
            LiveBlock old = Driver.FindBlock(character.Chain);
            var members = new Dictionary<YaspComponent, Member> { { character.Chain, new Member(character.Chain) { Enabled = true } } };
            using var block = new LiveBlock(new SceneRoot(character.Body), old.Description, members);
            block.ContinueFrom(old, true);
            WorldPose head = block.Sim.Data.PreviousWorld[Node(character.Chain, character.Head)];
            AssertSame(character.Head.position, head.Position + block.Sim.Data.Origin);
            AssertSame(character.Head.rotation, head.Rotation);
            block.Prepare(StepRule.Default, kStep);
            Assert.IsFalse(block.Sim.BeginFrame().IgnoreMovement);
        }

        [Test]
        public void PositionsStayPreciseFarAway()
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            character.Body.position = new Vector3(5000f, 0f, 0f);
            YaspSimulation.Simulate(kStep);
            SimBlock sim = Sim(character.Chain);
            Assert.Less(math.distance(sim.Data.Origin, character.Head.position), 64f);
            foreach (Transform bone in character.Hair) AssertSame(bone.position, sim.GetOutputWorld(Node(character.Chain, bone)).Position);
        }

        // With this much skew, the matrix alone doesn't tell which axes are mirrored.
        [Test]
        public void MirroredParentsAreKnown()
        {
            Character character = NewCharacter();
            character.Body.localScale = new Vector3(-4f, 0.25f, 1f);
            Transform middle = New("Middle", character.Body);
            middle.localRotation = Turned(45f);
            middle.localScale = new Vector3(0.25f, 4f, 1f);
            character.Head.SetParent(middle, false);
            character.Head.localRotation = Turned(17f);
            character.Head.localScale = new Vector3(1f, 1f, -3f);
            YaspSimulation.Simulate(kStep);
            SimBlock sim = Sim(character.Chain);
            Assert.AreEqual(new float3(-1f, 1f, -1f), sim.GetOutputWorld(Node(character.Chain, character.Head)).Mirror);
            foreach (Transform bone in character.Hair)
            {
                WorldPose world = sim.GetOutputWorld(Node(character.Chain, bone));
                AssertSame(bone.position, world.Position);
                AssertSame(bone.rotation, world.Rotation);
            }
        }

        [Test]
        public void ConstraintsFollowTheirSettings()
        {
            Character character = NewCharacter();
            Transform source = New("Source");
            var constraint = character.Head.gameObject.AddComponent<YaspRotationConstraint>();
            constraint.Sources.Add(new ConstraintSource(null));
            constraint.Sources.Add(new ConstraintSource(source));
            YaspSimulation.Simulate(kStep);
            LiveBlock block = Driver.FindBlock(constraint);

            constraint.Weight = 0.25f;
            constraint.Sources[1] = new ConstraintSource(source, 0.5f);
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(0.25f, block.Sim.Data.Constraints[0].Weight);
            Assert.AreEqual(0.5f, block.Sim.Data.Sources[0].Weight);
            constraint.Active = false;
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(block.Sim.Data.Constraints[0].Active);
            Assert.AreSame(block, Driver.FindBlock(constraint), "Nothing had to be built again.");

            Object.DestroyImmediate(source.gameObject);
            YaspSimulation.Simulate(kStep);
            Assert.IsEmpty(Description(constraint).Simulation.Constraints[0].Sources);
        }

        [Test]
        public void ChainsAndCollidersFollowTheirSettings()
        {
            Character character = NewCharacter();
            var collider = character.Head.gameObject.AddComponent<YaspCollider>();
            character.Chain.Colliders = new[] { collider };
            YaspSimulation.Simulate(kStep);
            LiveBlock block = Driver.FindBlock(character.Chain);

            character.Chain.ReturnStrength = 0.35f;
            collider.Radius = 0.3f;
            YaspSimulation.Simulate(kStep);
            foreach (JointSettings joint in block.Sim.Data.JointSettings) Assert.AreEqual(0.35f, joint.ReturnStrength);
            Assert.AreEqual(0.3f, block.Sim.Data.Colliders[0].Settings.Radius);
            Assert.AreSame(block, Driver.FindBlock(character.Chain), "Nothing had to be built again.");
            Assert.AreEqual(0f, Clock(character.Chain).Remainder, 1e-4f);
        }

        [Test]
        public void SettingsThatChangeWhileAChainIsOffCountOnceItIsOn([Values] bool wholeObject, [Values(0, 1)] int framesBefore, [Values(0, 1, 3)] int framesAfter)
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            LiveBlock block = Driver.FindBlock(character.Chain);
            Switch(character, wholeObject, false);
            for (int i = 0; i < framesBefore; i++) YaspSimulation.Simulate(kStep);
            character.Chain.ReturnStrength = 0.35f;
            character.Chain.MotionMode = MotionMode.Advanced;
            character.Chain.BonesAreAnimated = true;
            character.Chain.DetectTeleports = false;
            for (int i = 0; i < framesAfter; i++) YaspSimulation.Simulate(kStep);
            Switch(character, wholeObject, true);
            YaspSimulation.Simulate(kStep);
            Assert.AreSame(block, Driver.FindBlock(character.Chain), "Nothing had to be built again.");
            foreach (JointSettings joint in block.Sim.Data.JointSettings) Assert.AreEqual(0.35f, joint.ReturnStrength);
            ChainRecord chain = block.Sim.Data.Chains[0];
            Assert.IsTrue(chain.Advanced, "Mode");
            Assert.IsTrue(chain.BonesAreAnimated, "Bones Are Animated");
            Assert.IsFalse(chain.IgnoresJumps, "Detect Teleports");
        }

        // Like clothes that get a preset before anybody has put them on.
        [Test]
        public void SettingsOfAChainThatWasNeverOnCountOnceItIsOn([Values(0, 1)] int framesAfter)
        {
            Character character = NewCharacter();
            Transform[] ribbon = NewLine(character.Body, "Ribbon 1", "Ribbon 2");
            ribbon[0].gameObject.SetActive(false);
            var chain = ribbon[0].gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            LiveBlock block = Driver.FindBlock(chain);
            ChainSettings settings = chain.Capture();
            settings.Gravity = 1f;
            chain.Apply(settings);
            for (int i = 0; i < framesAfter; i++) YaspSimulation.Simulate(kStep);
            ribbon[0].gameObject.SetActive(true);
            YaspSimulation.Simulate(kStep);
            Assert.AreSame(block, Driver.FindBlock(chain), "Nothing had to be built again.");
            SimData data = block.Sim.Data;
            Assert.AreEqual(1f, data.JointSettings[data.Chains[block.IndexOf(chain)].FirstJoint].Gravity);
        }

        // These are only converted when they aren't the same as in the frame before.
        [Test]
        public void AnglesAndSourcesFollowTheirSettings()
        {
            Character character = NewCharacter();
            var aim = character.Head.gameObject.AddComponent<YaspAimConstraint>();
            var parent = character.Body.gameObject.AddComponent<YaspParentConstraint>();
            parent.Sources.Add(new ConstraintSource(New("First")));
            parent.Sources.Add(new ConstraintSource(New("Second")));
            var collider = character.Head.gameObject.AddComponent<YaspCollider>();
            character.Chain.Colliders = new[] { collider };
            YaspSimulation.Simulate(kStep);
            LiveBlock block = Driver.FindBlock(aim);
            foreach (float degrees in new[] { 30f, 30f, 50f })
            {
                var angles = new Vector3(degrees, 10f, 20f);
                aim.RestRotationDegrees = angles;
                aim.RotationOffsetDegrees = -angles;
                collider.RotationDegrees = 2f * angles;
                ConstraintSource second = parent.Sources[1];
                second.Weight = degrees;
                second.PositionOffset = angles;
                second.RotationOffsetDegrees = angles / 2f;
                parent.Sources[1] = second;
                YaspSimulation.Simulate(kStep);

                SimData data = block.Sim.Data;
                ConstraintSettings settings = data.Constraints[block.Description.Constraints.FindIndex(link => link.Component == aim)].Settings;
                AssertSame(Quaternion.Euler(angles), settings.Rest.Rotation);
                AssertSame(Quaternion.Euler(-angles), settings.Offset.Rotation);
                AssertSame(Quaternion.Euler(2f * angles), data.Colliders[0].Settings.Rotation);
                SourceRecord source = data.Sources[data.Constraints[block.Description.Constraints.FindIndex(link => link.Component == parent)].FirstSource + 1];
                Assert.AreEqual(degrees, source.Weight);
                AssertSame(angles, source.Offset.pos);
                AssertSame(Quaternion.Euler(angles / 2f), source.Offset.rot);
            }
            Assert.AreSame(block, Driver.FindBlock(aim), "Nothing had to be built again.");
        }

        // Animations write to the fields and tell nobody. A new field has to be in ConstraintFields, or in this list if it is no setting.
        [Test]
        public void EveryFieldOfAConstraintCounts([Values(typeof(YaspPositionConstraint), typeof(YaspRotationConstraint), typeof(YaspScaleConstraint),
            typeof(YaspParentConstraint), typeof(YaspAimConstraint), typeof(YaspLookAtConstraint))] Type type)
        {
            string[] others = { "constrainedObject", "active", "weight", "sources", "locked", "activatedObjects", "upObject" };
            FieldInfo[] fields = new[] { type, typeof(YaspConstraint) }
                .SelectMany(part => part.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .Where(field => field.IsDefined(typeof(SerializeField)) && !others.Contains(field.Name))
                .ToArray();
            Assert.Greater(fields.Length, 5);
            var constraint = (YaspConstraint)New("Object").gameObject.AddComponent(type);
            constraint.Sources.Add(new ConstraintSource(New("Source")));
            YaspSimulation.Simulate(kStep);
            LiveBlock block = Driver.FindBlock(constraint);
            ConstraintSettings Settings() => block.Sim.Data.Constraints[0].Settings;
            ConstraintSettings before = Settings();
            foreach (FieldInfo field in fields)
            {
                object value = field.GetValue(constraint);
                field.SetValue(constraint, Another(value));
                YaspSimulation.Simulate(kStep);
                Assert.AreNotEqual(before, Settings(), field.Name);
                field.SetValue(constraint, value);
                YaspSimulation.Simulate(kStep);
                Assert.AreEqual(before, Settings(), field.Name + ", back");
            }
            Assert.AreSame(block, Driver.FindBlock(constraint), "Nothing had to be built again.");
        }

        private static object Another(object value)
        {
            switch (value)
            {
                case bool on: return !on;
                case float number: return number + 0.25f;
                case Vector3 vector: return vector + new Vector3(0.25f, 0.5f, 0.75f);
                case AxisMask mask: return new AxisMask(mask.X, !mask.Y, mask.Z);
                case AimUpMode mode: return mode + 1;
                default: throw new ArgumentException($"{value.GetType()} is new here.");
            }
        }

        [Test]
        public void CollidersCanBeSharedBetweenCharacters()
        {
            Character first = NewCharacter();
            Character second = NewCharacter();
            var collider = first.Head.gameObject.AddComponent<YaspCollider>();
            foreach (Character character in new[] { first, second }) character.Chain.Colliders = new[] { collider };
            YaspSimulation.Simulate(kStep);
            LiveBlock[] blocks = { Driver.FindBlock(first.Chain), Driver.FindBlock(second.Chain) };
            Assert.AreNotSame(blocks[0], blocks[1]);
            foreach (Character character in new[] { first, second })
                AssertSame(first.Head.position, Sim(character.Chain).GetOutputWorld(Node(character.Chain, first.Head)).Position);

            collider.enabled = false;
            YaspSimulation.Simulate(kStep);
            foreach (LiveBlock block in blocks) Assert.IsFalse(block.Sim.Data.Colliders[0].Active);
            collider.enabled = true;
            YaspSimulation.Simulate(kStep);
            foreach (LiveBlock block in blocks) Assert.IsTrue(block.Sim.Data.Colliders[0].Active);
            Assert.AreSame(blocks[0], Driver.FindBlock(first.Chain), "Nothing had to be built again.");

            collider.Root = first.Body;
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(Simulates(second.Chain, first.Body));
            Object.DestroyImmediate(collider);
            YaspSimulation.Simulate(kStep);
            Assert.IsEmpty(Description(second.Chain).Colliders);
        }

        // Only the switched ones are looked at again, also if there are more of them than a character uses, and wherever they are.
        [Test]
        public void EachColliderThatIsSwitchedCountsForAllThatUseIt([Values("2", "127", "01234567")] string switched, [Values] bool destroyed)
        {
            Character first = NewCharacter(), second = NewCharacter();
            YaspCollider[] colliders = Enumerable.Range(0, 8).Select(i => New("Collider " + i).gameObject.AddComponent<YaspCollider>()).ToArray();
            first.Chain.Colliders = colliders.Take(6).ToArray();
            second.Chain.Colliders = colliders.Skip(2).Take(2).ToArray();
            void AssertActive(string when)
            {
                foreach (Character character in new[] { first, second })
                {
                    NativeArray<ColliderRecord> records = Sim(character.Chain).Data.Colliders;
                    List<YaspCollider> known = Description(character.Chain).Colliders;
                    CollectionAssert.AreEquivalent(character.Chain.Colliders.Where(collider => collider != null), known, when);
                    for (int i = 0; i < known.Count; i++) Assert.AreEqual(known[i].enabled, records[i].Active, $"{when}, {known[i].name}");
                }
            }

            YaspSimulation.Simulate(kStep);
            AssertActive("At first");
            YaspCollider[] some = switched.Select(place => colliders[place - '0']).ToArray();
            foreach (YaspCollider collider in some) collider.enabled = false;
            YaspSimulation.Simulate(kStep);
            AssertActive("Off");
            foreach (YaspCollider collider in some) collider.enabled = true;
            YaspSimulation.Simulate(kStep);
            AssertActive("On");
            foreach (YaspCollider collider in some)
            {
                collider.enabled = false;
                collider.enabled = true;
            }
            if (destroyed) Object.DestroyImmediate(colliders[2]);
            colliders[3].enabled = false;
            YaspSimulation.Simulate(kStep);
            AssertActive("Twice in a frame");
            YaspSimulation.Simulate(kStep);
            AssertActive("After that");
        }

        [Test]
        public void DestroyedObjectsDoNoHarm()
        {
            Character character = NewCharacter();
            Character other = NewCharacter();
            SimulatePart();

            // As many as before, so it isn't noticed at once.
            Object.DestroyImmediate(character.Hair[2].gameObject);
            New("Something else", character.Body);
            for (int i = 0; i < 5; i++) YaspSimulation.Simulate(0f);
            Assert.AreEqual(2, Description(character.Chain).Simulation.Chains[0].Nodes.Count);

            Object.DestroyImmediate(character.Body.gameObject);
            SimulatePart();
            Assert.AreEqual(2 * kPart, Clock(other.Chain).Remainder, 1e-4f);
        }

        // Unity doesn't tell when a component is destroyed that was never on.
        [Test]
        public void AnItemCanBePickedUpAfterAnUnusedChainWasRemoved([Values] bool hasRoot)
        {
            Character character = NewCharacter();
            Transform[] tail = NewLine(character.Body, "Tail 1", "Tail 2");
            tail[0].gameObject.SetActive(false);
            var unused = tail[0].gameObject.AddComponent<YaspChain>();
            if (hasRoot) unused.Root = tail[0];
            Transform[] item = NewLine(null, "Item", "Ribbon 1", "Ribbon 2");
            var ribbon = item[1].gameObject.AddComponent<YaspChain>();
            SimulatePart();
            Assert.AreEqual(2, Description(character.Chain).Chains.Count);

            Object.DestroyImmediate(unused);
            SimulatePart();
            item[0].SetParent(character.Head, false);
            SimulatePart();
            Assert.AreSame(Driver.FindBlock(character.Chain), Driver.FindBlock(ribbon));
            Assert.AreEqual(2, Description(ribbon).Chains.Count, "The hair and the ribbon.");
            Assert.AreEqual(3 * kPart, Clock(character.Chain).Remainder, 1e-4f, "It carries on.");
        }

        [Test]
        public void BonesOfAnUnusedChainThatWasRemovedGoToTheOthers()
        {
            Character character = NewCharacter();
            character.Hair[2].gameObject.SetActive(false);
            var unused = character.Hair[2].gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(Simulates(character.Chain, character.Hair[2]));
            Object.DestroyImmediate(unused);
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(Simulates(character.Chain, character.Hair[2]));
        }

        [Test]
        public void AnyoneCanDestroyEverythingAfterTheSimulation()
        {
            Character character = NewCharacter();
            GameObject body = character.Body.gameObject;
            YaspSimulation.AfterSimulate += () => Object.DestroyImmediate(body);
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(body == null);
            YaspSimulation.Simulate(kStep);
        }

        [Test]
        public void FreesAllMemory([Values] bool replaceDriver)
        {
            NativeLeakDetectionMode before = NativeLeakDetection.Mode;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.Enabled;
            try
            {
                // Leaks of other tests don't count.
                UnsafeUtility.CheckForLeaks();
                for (int round = 0; round < 3; round++)
                {
                    Character[] characters = Enumerable.Range(0, 3).Select(_ => NewCharacter()).ToArray();
                    YaspSimulation.Simulate(kStep);
                    characters[0].Hair[0].SetParent(characters[1].Head, false);
                    characters[1].Chain.Colliders = new[] { characters[2].Hair[1].gameObject.AddComponent<YaspCollider>() };
                    YaspSimulation.Simulate(kStep);
                    Assert.AreSame(Driver.FindBlock(characters[1].Chain), Driver.FindBlock(characters[2].Chain));
                    Object.DestroyImmediate(characters[0].Body.gameObject);
                    YaspSimulation.Simulate(kStep);
                    if (replaceDriver)
                    {
                        YaspSimulation.ReplaceDriver(null);
                        YaspSimulation.StartDriver().Settings = Settings;
                    }
                    Object.DestroyImmediate(characters[1].Body.gameObject);
                    Object.DestroyImmediate(characters[2].Body.gameObject);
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
            Character character = NewCharacter();
            character.Chain.Colliders = new[] { character.Body.gameObject.AddComponent<YaspCollider>() };
            var constraint = character.Head.gameObject.AddComponent<YaspParentConstraint>();
            for (int i = 0; i < 20; i++) constraint.Sources.Add(new ConstraintSource(character.Body));
            YaspSimulation.AfterSimulate += Nothing;
            for (int i = 0; i < 10; i++) YaspSimulation.Simulate(kStep);

            void Frames()
            {
                for (int i = 0; i < 10; i++) YaspSimulation.Simulate(kStep);
            }
            Assert.That((TestDelegate)Frames, Is.Not.AllocatingGCMemory());
        }

        // Everything is found by then, even if nothing tells about it.
        private static void SimulateUntilAllAreChecked()
        {
            for (int i = 0; i < HierarchyWatch.kFramesForAll; i++) YaspSimulation.Simulate(kStep);
        }

        // So many that it takes that long to look at all of them. Returns the last one.
        private Transform AddManyBones(Character character) =>
            NewLine(character.Hair[2], Enumerable.Range(4, 200).Select(number => "Hair " + number).ToArray())[199];

        // Of bones that are next to each other. The hand isn't one of them.
        private HierarchyWatch NewWatch(int count, out Transform body, out Transform hand, out Transform[] bones)
        {
            body = New("Body");
            hand = New("Hand", body);
            bones = new Transform[count];
            var watch = new HierarchyWatch();
            for (int i = 0; i < count; i++) bones[i] = New("Bone " + i, body);
            foreach (Transform bone in bones) watch.Add(bone, false);
            return watch;
        }

        private static bool FindsSoon(HierarchyWatch watch)
        {
            for (int i = 0; i < HierarchyWatch.kFramesForAll; i++)
                if (watch.FindsChange()) return true;
            return false;
        }

        // NUnit can't compare objects of a scene: for it they are lists of their children.
        private static bool Simulates(YaspComponent component, Transform obj) => Description(component).Nodes.Contains(obj);

        private static bool IgnoresMovement(YaspComponent component)
        {
            LiveBlock block = Driver.FindBlock(component);
            block.Prepare(StepRule.Default, kStep);
            return block.Sim.BeginFrame().IgnoreMovement;
        }

        private static void SimulatePart() => YaspSimulation.Simulate(kPart * kStep);

        private static void Nothing()
        {
        }

        private static void Switch(Character character, bool wholeObject, bool on)
        {
            if (wholeObject) character.Body.gameObject.SetActive(on);
            else character.Chain.enabled = on;
        }
    }
}
