using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Core;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace YanK.Yasp.Tests.Driver
{
    // Chains that are switched off while they swing, like clothes. The bones stay as they are, and swing back to the same rest pose as before when
    // the chain is switched on again. The twin of a character is never switched off.
    public class SwitchingTests : DriverFixture
    {
        // Until nothing moves any more.
        private const int kLong = 900;

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [TearDown]
        public void SeeAsUnityDoes() => CharacterSight.IsSeen = renderer => renderer.isVisible;

        [Test]
        public void TheBonesSwingBackToTheRestPose([Values("Component", "Object", "Character")] string what, [Values] bool withinAFrame)
        {
            Character character = NewHair("Character"), twin = NewHair("Twin");
            Bend(character, twin);
            Quaternion[] bent = Shape(character);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, bent[0]), 15f, "It is bent.");
            Switch(character, what, false);
            for (int i = 0; i < 5 && !withinAFrame; i++)
            {
                Simulate(1);
                CollectionAssert.AreEqual(bent, Shape(character), $"Off, frame {i}");
            }
            Switch(character, what, true);
            CollectionAssert.AreEqual(bent, Shape(character), "On, before the first frame");
            for (int i = 0; i < 3; i++)
            {
                Quaternion[] before = Shape(character);
                Simulate(1);
                Assert.That(Quaternion.Angle(before[0], character.Hair[0].localRotation), NUnit.Framework.Is.InRange(0.1f, 8f), $"On, frame {i}");
            }
            Simulate(kLong);
            AssertSameShape(twin, character);
            AssertSame(Quaternion.identity, character.Hair[1].localRotation);
        }

        // Gravity bends the hair, so it would hang lower every time.
        [Test]
        public void NothingAddsUp()
        {
            Character character = NewHair("Character"), twin = NewHair("Twin");
            character.Chain.Gravity = twin.Chain.Gravity = 0.3f;
            Bend(character, twin);
            for (int i = 0; i < 20; i++)
            {
                character.Chain.enabled = false;
                Simulate(i % 3);
                character.Chain.enabled = true;
                Simulate(i % 5);
            }
            Simulate(kLong);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, twin.Hair[0].localRotation), 5f, "Gravity bends it.");
            AssertSameShape(twin, character);
        }

        // Gravity Falloff goes by where down was in the rest pose. Taken from the bent hair, it would count as a character that leans over.
        [Test]
        public void GravityFalloffStaysTheSame([Values] bool isBuiltAgain, [Values] bool isUpright)
        {
            Character character = NewHair("Character"), twin = NewHair("Twin");
            foreach (Character each in new[] { character, twin })
            {
                each.Chain.Gravity = 0.8f;
                each.Chain.GravityFalloff = 1f;
            }
            Bend(character, twin);
            if (isUpright)
            {
                character.Head.localRotation = twin.Head.localRotation = Quaternion.identity;
                Simulate(2);
            }
            character.Chain.enabled = false;
            if (isBuiltAgain) NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            Simulate(1);
            character.Chain.enabled = true;
            Simulate(kLong);
            if (isUpright) AssertSame(Quaternion.identity, twin.Hair[0].localRotation, "Upright, gravity does nothing:");
            else Assert.Greater(Quaternion.Angle(Quaternion.identity, twin.Hair[0].localRotation), 5f, "Gravity bends it.");
            AssertSameShape(twin, character);
        }

        [Test]
        public void OnlyTheBonesThatWereMovedRestThere([Values] bool withinAFrame)
        {
            Character character = NewHair("Character");
            Bend(character);
            character.Chain.enabled = false;
            Quaternion put = Turned(-25f) * character.Hair[1].localRotation;
            if (!withinAFrame) Simulate(1);
            character.Hair[1].localRotation = put;
            if (!withinAFrame) Simulate(1);
            character.Chain.enabled = true;
            Simulate(kLong);
            AssertSame(Quaternion.identity, character.Hair[0].localRotation, "The first one:");
            AssertSame(put, character.Hair[1].localRotation, "The one that was turned:");
            AssertSame(Quaternion.identity, character.Hair[2].localRotation, "The last one:");
        }

        // It is still bent, but nobody has turned it.
        [Test]
        public void OnlyThePlaceWasMoved([Values(0, 1)] int bone)
        {
            Character character = NewHair("Character");
            Bend(character);
            character.Chain.enabled = false;
            Simulate(1);
            var place = new Vector3(0.3f, 1.4f, 0f);
            character.Hair[bone].localPosition = place;
            character.Chain.enabled = true;
            Simulate(1);
            AssertSame(place, character.Hair[bone].localPosition, "Right away:");
            Assert.Greater(Quaternion.Angle(Quaternion.identity, character.Hair[bone].localRotation), 5f);
            Simulate(kLong);
            AssertSame(place, character.Hair[bone].localPosition);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Hair {i}:");
        }

        // The first bone was put somewhere before, and only its scale changes while the chain is off.
        [Test]
        public void ThePlaceFromBeforeStays([Values] bool isScaled)
        {
            Transform[] rope = NewLine(null, "Rope 1", "Rope 2", "Rope 3");
            YaspChain chain = rope[0].gameObject.AddComponent<YaspChain>();
            Simulate(3);
            var place = new Vector3(0.3f, 1.2f, 0f);
            rope[0].SetPositionAndRotation(place, Turned(50f));
            Simulate(3);
            chain.enabled = false;
            Simulate(1);
            if (isScaled) rope[0].localScale = new Vector3(2f, 2f, 2f);
            chain.enabled = true;
            Simulate(kLong);
            AssertSame(place, rope[0].position);
            AssertSame(Turned(50f), rope[0].rotation);
            Assert.AreEqual(new Vector3(isScaled ? 2f : 1f, isScaled ? 2f : 1f, isScaled ? 2f : 1f), rope[0].localScale);
            NewLine(null, "Other 1", "Other 2")[0].SetParent(rope[2], false);
            chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            Simulate(kLong);
            AssertSame(place, rope[0].position, "Built again:");
            AssertSame(Turned(50f), rope[0].rotation, "Built again:");
        }

        // An Animator goes on writing its bones while the chain is off. That is where it happened to be then, and not where the bones rest. Without
        // one, or if it left the bones alone before, somebody has put them there.
        [TestCase("Animation", false)]
        [TestCase("Animation, built again", false)]
        [TestCase("Script", true)]
        [TestCase("Animator that doesn't move them", true)]
        public void TheAnimationDoesNotBecomeTheRestPose(string mover, bool restsThere)
        {
            Character character = NewHair("Character");
            if (mover != "Script") character.Body.gameObject.AddComponent<Animator>();
            bool writes = mover != "Animator that doesn't move them";
            void Frame(float degrees)
            {
                if (writes) character.Hair[1].localRotation = character.Hair[2].localRotation = Turned(degrees);
                Simulate(1);
            }
            for (int i = 0; i < 10; i++) Frame(10f + i);
            character.Head.localRotation = Turned(60f);
            for (int i = 0; i < 5; i++) Frame(20f);
            character.Chain.enabled = false;
            if (mover == "Animation, built again") NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            writes = true;
            for (int i = 0; i < 5; i++) Frame(30f + 4f * i);
            character.Chain.enabled = true;
            writes = mover != "Animator that doesn't move them";
            Frame(46f);
            Assert.Less(Quaternion.Angle(Turned(46f), character.Hair[2].localRotation), 15f, "It starts from what is shown.");
            for (int i = 0; i < kLong; i++) Frame(46f);
            Quaternion rest = restsThere ? Turned(46f) : Quaternion.identity;
            AssertSame(rest, Input(character.Chain, character.Hair[1]).Rotation);
            AssertSame(rest, character.Hair[1].localRotation);
            AssertSame(Quaternion.identity, character.Hair[0].localRotation);
        }

        [Test]
        public void WithBonesAreAnimatedItGoesOnFromTheAnimation([Values] bool writes)
        {
            Character character = NewHair("Character");
            character.Body.gameObject.AddComponent<Animator>();
            character.Chain.BonesAreAnimated = true;
            void Frame(float degrees)
            {
                if (writes) character.Hair[1].localRotation = Turned(degrees);
                Simulate(1);
            }
            character.Hair[1].localRotation = Turned(30f);
            Simulate(3);
            character.Head.localRotation = Turned(60f);
            for (int i = 0; i < 5; i++) Frame(30f);
            Quaternion bent = character.Hair[1].localRotation;
            Assert.Greater(Quaternion.Angle(Turned(30f), bent), 5f, "It is bent.");
            character.Chain.enabled = false;
            for (int i = 0; i < 5; i++) Frame(40f + i);
            character.Chain.enabled = true;
            Frame(45f);
            if (writes) AssertSame(Turned(45f), Input(character.Chain, character.Hair[1]).Rotation, "The first frame:");
            else Assert.Less(Quaternion.Angle(bent, character.Hair[1].localRotation), 8f, "The first frame");
            for (int i = 0; i < kLong; i++) Frame(45f);
            AssertSame(Turned(writes ? 45f : 30f), character.Hair[1].localRotation, "In the end:");
        }

        [Test]
        public void AStretchedChainDoesNotJump()
        {
            Character character = NewHair("Character");
            character.Chain.StretchLimit = 1f;
            character.Chain.StretchResponse = 1f;
            Simulate(3);
            for (int i = 0; i < 8; i++)
            {
                character.Body.localPosition += new Vector3(0f, -0.2f, 0f);
                Simulate(1);
            }
            float[] Lengths() => new[] { character.Hair[1].localPosition.y, character.Hair[2].localPosition.y };
            float[] stretched = Lengths();
            foreach (float length in stretched) Assert.Greater(length, 1.3f, "It is stretched.");
            character.Chain.enabled = false;
            Simulate(3);
            CollectionAssert.AreEqual(stretched, Lengths(), "Off");
            character.Chain.enabled = true;
            Simulate(1);
            for (int i = 0; i < 2; i++) Assert.AreEqual(stretched[i], Lengths()[i], 0.1f, "The first frame");
            Assert.Less(Lengths()[0], stretched[0], "It gets shorter.");
            Simulate(kLong);
            foreach (float length in Lengths()) Assert.AreEqual(1f, length, 1e-3f, "In the end");
        }

        // It would be pulled if one of them started in its rest pose, or in another frame than the other.
        [Test]
        public void AChainOnAnotherOneIsNotPulled([Values("Both", "The lower one", "The upper one")] string which)
        {
            Character character = NewHair("Character");
            Transform[] ribbon = NewLine(character.Hair[2], "Ribbon 1", "Ribbon 2", "Ribbon 3");
            var lower = ribbon[0].gameObject.AddComponent<YaspChain>();
            lower.ReturnStrength = 0.05f;
            Bend(character);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, ribbon[0].localRotation), 5f, "It is bent.");
            Quaternion[] hair = Shape(character), shape = ribbon.Select(bone => bone.localRotation).ToArray();
            YaspChain[] chains = which == "Both" ? new[] { character.Chain, lower } : which == "The lower one" ? new[] { lower } : new[] { character.Chain };
            foreach (YaspChain chain in chains) chain.enabled = false;
            if (which == "Both") Simulate(5);
            foreach (YaspChain chain in chains) chain.enabled = true;
            Simulate(1);
            Assert.Less(Quaternion.Angle(hair[0], character.Hair[0].localRotation), 8f);
            if (which == "Both")
                for (int i = 0; i < 2; i++) Assert.Less(Quaternion.Angle(shape[i], ribbon[i].localRotation), 8f, $"Ribbon {i}");
            Simulate(kLong);
            foreach (Transform bone in character.Hair.Concat(ribbon)) AssertSame(Quaternion.identity, bone.localRotation, bone.name);
        }

        [Test]
        public void AfterAChangeWhileItWasOff(
            [Values("Tip", "Colliders", "New bone", "New parent", "New parent of a bone", "Another component")] string change, [Values] bool withinAFrame)
        {
            Character character = NewHair("Character");
            Bend(character);
            Quaternion[] bent = Shape(character);
            character.Chain.enabled = false;
            switch (change)
            {
                case "Tip": character.Chain.TipOffset = new Vector3(0f, 0.7f, 0f); break;
                case "Colliders": character.Chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() }; break;
                case "New bone": NewLine(character.Hair[2], "New"); break;
                case "New parent": character.Hair[0].SetParent(New("Hat", character.Head), true); break;
                case "New parent of a bone": character.Hair[2].SetParent(New("Between", character.Hair[1]), false); break;
                case "Another component": NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>(); break;
            }
            if (change == "Colliders") character.Chain.Colliders[0].transform.position = new Vector3(500f, 0f, 0f);
            if (!withinAFrame)
            {
                Simulate(2);
                AssertSame(bent[0], character.Hair[0].localRotation, "Off:");
            }
            character.Chain.enabled = true;
            Simulate(1);
            Assert.Less(Quaternion.Angle(bent[0], character.Hair[0].localRotation), 8f, "The first frame");
            Simulate(kLong);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Hair {i}:");
        }

        // What the constraint controls is where it puts it, and everything else swings back.
        [Test]
        public void WithAConstraint([Values] bool both)
        {
            Character character = NewHair("Character");
            Transform source = New("Source", character.Head);
            source.localRotation = Turned(35f);
            var constraint = character.Hair[1].gameObject.AddComponent<YaspRotationConstraint>();
            constraint.Sources.Add(new ConstraintSource(source));
            Bend(character);
            Quaternion bent = character.Hair[0].localRotation;
            Quaternion last = character.Hair[2].localRotation;
            character.Chain.enabled = false;
            if (both) constraint.enabled = false;
            Simulate(5);
            AssertSame(bent, character.Hair[0].localRotation, "Off:");
            character.Chain.enabled = true;
            constraint.enabled = true;
            Simulate(1);
            Assert.Less(Quaternion.Angle(bent, character.Hair[0].localRotation), 8f, "The first frame");
            Assert.Less(Quaternion.Angle(last, character.Hair[2].localRotation), 8f, "The first frame");
            Simulate(kLong);
            AssertSame(Quaternion.identity, character.Hair[0].localRotation, "In the end:");
            AssertSame(source.rotation, character.Hair[1].rotation, "In the end:");
            AssertSame(Quaternion.identity, character.Hair[2].localRotation, "In the end:");
        }

        [Test]
        public void ResetMotionGoesThereAtOnce([Values("While it is off", "Before it is on", "Afterwards")] string when)
        {
            Character character = NewHair("Character");
            Bend(character);
            character.Chain.enabled = false;
            Simulate(1);
            if (when != "Afterwards") character.Chain.ResetMotion();
            if (when == "While it is off") Simulate(1);
            character.Chain.enabled = true;
            if (when == "Afterwards") character.Chain.ResetMotion();
            Simulate(1);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Hair {i}:");
        }

        // Another chain already knows that the character isn't seen, so this one is paused from the start.
        [Test]
        public void WhileNobodySeesIt()
        {
            bool isSeen = false;
            CharacterSight.IsSeen = _ => isSeen;
            Character character = NewHair("Character");
            character.Body.gameObject.AddComponent<MeshRenderer>();
            NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>().PauseWhenInvisible = true;
            character.Chain.PauseWhenInvisible = true;
            Simulate(20);
            Bend(character);
            character.Head.localRotation = Turned(120f);
            Simulate(60);
            Quaternion[] bent = Shape(character);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, bent[0]), 5f, "It is bent.");
            character.Chain.enabled = false;
            Simulate(3);
            character.Chain.enabled = true;
            for (int i = 0; i < 20; i++)
            {
                Simulate(1);
                for (int k = 0; k < 3; k++) AssertSame(bent[k], character.Hair[k].localRotation, $"Frame {i}, hair {k}:");
            }
            isSeen = true;
            Simulate(kLong);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Hair {i}:");
        }

        [Test]
        public void ResetOnDisableIsTheSameAsBefore([Values] bool withinAFrame)
        {
            Character character = NewHair("Character");
            character.Chain.ResetOnDisable = true;
            Bend(character);
            character.Chain.enabled = false;
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Off, hair {i}:");
            if (!withinAFrame) Simulate(1);
            character.Chain.enabled = true;
            Simulate(1);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"On, hair {i}:");
        }

        // What it is set to while the chain is off only matters for the next time.
        [Test]
        public void ResetOnDisableCountsWhenItIsSwitchedOff([Values] bool withinAFrame)
        {
            Character character = NewHair("Character");
            Bend(character);
            Quaternion bent = character.Hair[0].localRotation;
            character.Chain.enabled = false;
            Simulate(1);
            character.Chain.ResetOnDisable = true;
            Simulate(1);
            Assert.AreEqual(bent, character.Hair[0].localRotation, "Off");
            character.Chain.enabled = true;
            if (!withinAFrame)
            {
                Simulate(1);
                Assert.That(Quaternion.Angle(bent, character.Hair[0].localRotation), NUnit.Framework.Is.InRange(0.1f, 8f), "On");
            }
            character.Chain.enabled = false;
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Off again, hair {i}:");
        }

        // A chain takes the rest pose of everything below its first bone, also where other chains move it.
        [Test]
        public void AChainAboveThatIsResetLeavesTheOtherOneAlone([Values("Reset", "New")] string upper)
        {
            Character character = NewHair("Character");
            YaspChain above = null;
            if (upper == "Reset")
            {
                above = character.Head.gameObject.AddComponent<YaspChain>();
                above.ResetOnDisable = true;
            }
            Bend(character);
            Quaternion bent = character.Hair[0].localRotation;
            character.Body.gameObject.SetActive(false);
            Simulate(1);
            AssertSame(bent, character.Hair[0].localRotation, "Off:");
            if (above == null) character.Head.gameObject.AddComponent<YaspChain>();
            character.Body.gameObject.SetActive(true);
            Simulate(1);
            Assert.Less(Quaternion.Angle(bent, character.Hair[0].localRotation), 8f, "The first frame");
            Simulate(kLong);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Hair {i}:");
        }

        // Like two sets of settings for the same skirt. The second one has never been on before.
        [Test]
        public void AnotherChainCanTakeOverTheBones([Values] bool withinAFrame)
        {
            Character character = NewHair("Character");
            var second = character.Hair[0].gameObject.AddComponent<YaspChain>();
            second.enabled = false;
            second.TipOffset = character.Chain.TipOffset;
            second.ReturnStrength = 0.02f;
            Bend(character);
            foreach ((YaspChain off, YaspChain on) in new[] { (character.Chain, second), (second, character.Chain) })
            {
                Quaternion bent = character.Hair[0].localRotation;
                Assert.Greater(Quaternion.Angle(Quaternion.identity, bent), 15f, "It is bent.");
                off.enabled = false;
                if (!withinAFrame) Simulate(2);
                on.enabled = true;
                Simulate(1);
                Assert.That(Quaternion.Angle(bent, character.Hair[0].localRotation), NUnit.Framework.Is.InRange(0.1f, 8f), "The first frame");
                Simulate(3);
            }
            Simulate(kLong);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Hair {i}:");
        }

        // The old one is still there, so this isn't a new shape for the bones.
        [Test]
        public void AChainThatIsAddedCanTakeOverTheBones([Values] bool withinAFrame)
        {
            Character character = NewHair("Character");
            Bend(character);
            Quaternion bent = character.Hair[0].localRotation;
            Assert.Greater(Quaternion.Angle(Quaternion.identity, bent), 15f, "It is bent.");
            character.Chain.enabled = false;
            if (!withinAFrame) Simulate(2);
            var second = character.Hair[0].gameObject.AddComponent<YaspChain>();
            second.TipOffset = character.Chain.TipOffset;
            second.ReturnStrength = 0.02f;
            Simulate(1);
            Assert.That(Quaternion.Angle(bent, character.Hair[0].localRotation), NUnit.Framework.Is.InRange(0.1f, 8f), "The first frame");
            Simulate(kLong);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Hair {i}:");
        }

        // YASP itself has moved the bone then, and not something that wants it to rest there.
        [Test]
        public void WhereAConstraintLeavesABoneIsNotItsRestPose()
        {
            Character character = NewHair("Character");
            Transform source = New("Source", character.Head);
            source.localRotation = Turned(35f);
            var constraint = character.Hair[1].gameObject.AddComponent<YaspRotationConstraint>();
            constraint.Sources.Add(new ConstraintSource(source));
            constraint.enabled = false;
            Bend(character);
            character.Chain.enabled = false;
            constraint.enabled = true;
            Simulate(3);
            constraint.enabled = false;
            Simulate(1);
            AssertSame(source.rotation, character.Hair[1].rotation, "Off:");
            character.Chain.enabled = true;
            Simulate(kLong);
            for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Hair {i}:");
        }

        // A component that is added again knows nothing of the old one.
        [Test]
        public void ANewComponentTakesTheShape([Values] bool withinAFrame)
        {
            Character character = NewHair("Character");
            Bend(character);
            Quaternion[] bent = Shape(character);
            Object.DestroyImmediate(character.Chain);
            if (!withinAFrame) Simulate(2);
            character.Chain = character.Hair[0].gameObject.AddComponent<YaspChain>();
            Simulate(kLong);
            for (int i = 0; i < 3; i++) AssertSame(bent[i], character.Hair[i].localRotation, $"Hair {i}:");
        }

        // Transform.Rotate adds to what is shown, with the swing, also while the chain is off.
        [Test]
        public void AScriptThatGoesOnTurningItDoesNotAddTheSwing()
        {
            Transform[][] ropes = { NewLine(null, "Rope 1", "Rope 2", "Rope 3"), NewLine(null, "Twin 1", "Twin 2", "Twin 3") };
            YaspChain[] chains = ropes.Select(rope => rope[0].gameObject.AddComponent<YaspChain>()).ToArray();
            foreach (YaspChain chain in chains)
            {
                chain.ReturnStrength = 0.1f;
                chain.Gravity = 0.5f;
            }
            void Frame()
            {
                foreach (Transform[] rope in ropes) rope[0].localRotation *= Turned(1f);
                Simulate(1);
            }
            for (int i = 0; i < 120; i++) Frame();
            Quaternion rest = Input(chains[1], ropes[1][0]).Rotation;
            Assert.Greater(Quaternion.Angle(rest, ropes[0][0].localRotation), 5f, "It swings.");
            AssertSame(rest, Input(chains[0], ropes[0][0]).Rotation, "Before:");
            chains[0].enabled = false;
            for (int i = 0; i < 5; i++) Frame();
            Quaternion shown = ropes[0][0].localRotation;
            chains[0].enabled = true;
            YaspSimulation.Simulate(kStep);
            AssertSame(rest * Turned(5f), Input(chains[0], ropes[0][0]).Rotation, "After:");
            Assert.Less(Quaternion.Angle(shown, ropes[0][0].localRotation), 8f, "The first frame");
        }

        [Test]
        public void CreatesNoGarbage()
        {
            Character character = NewHair("Character");
            Bend(character);
            SimulationDriver driver = Driver;
            YaspChain chain = character.Chain;

            // What OnDisable and OnEnable do.
            void SwitchOften()
            {
                for (int i = 0; i < 5; i++)
                {
                    driver.Disabled(chain);
                    YaspSimulation.Simulate(kStep);
                    driver.Enabled(chain);
                    YaspSimulation.Simulate(kStep);
                }
            }
            SwitchOften();
            Assert.That((TestDelegate)SwitchOften, Is.Not.AllocatingGCMemory());
        }

        // It swings back slowly, and the last bone swings too.
        private Character NewHair(string name)
        {
            Character character = NewCharacter(name);
            character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            character.Chain.ReturnStrength = 0.05f;
            return character;
        }

        private static void Bend(params Character[] characters)
        {
            Simulate(3);
            foreach (Character character in characters) character.Head.localRotation = Turned(60f);
            Simulate(5);
        }

        private static void Switch(Character character, string what, bool on)
        {
            if (what == "Component") character.Chain.enabled = on;
            else (what == "Object" ? character.Hair[0] : character.Body).gameObject.SetActive(on);
        }

        private static void Simulate(int frames)
        {
            for (int i = 0; i < frames; i++) YaspSimulation.Simulate(kStep);
        }

        private static Quaternion[] Shape(Character character) => character.Hair.Select(bone => bone.localRotation).ToArray();

        private static void AssertSameShape(Character expected, Character actual)
        {
            for (int i = 0; i < 3; i++) AssertSame(expected.Hair[i].localRotation, actual.Hair[i].localRotation, $"Hair {i}:");
        }
    }
}
