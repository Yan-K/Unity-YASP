using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // YaspChain.SetPin. The head is turned, so that gravity bends every bone of the hair that isn't pinned.
    public class PinTests : DriverFixture
    {
        private Character _character;

        private YaspChain Chain => _character.Chain;

        private Transform[] Hair => _character.Hair;

        [SetUp]
        public void HangTheHair()
        {
            Settings.Timing = SimulationTiming.Manual;
            _character = NewCharacter();
            _character.Head.localRotation = quaternion.RotateZ(1.4f);
            Chain.Gravity = 0.3f;
            Chain.TipOffset = new Vector3(0f, 1f, 0f);
        }

        // Both before anything was simulated, and long after that, when the driver skips most of its work.
        [Test]
        public void APinnedBoneKeepsItsPose([Values] bool beforeTheFirstSimulation)
        {
            if (!beforeTheFirstSimulation)
            {
                Simulate(30);
                AssertBent(0, 1, 2);
            }
            Chain.SetPin(Hair[1], 1f);
            Assert.AreEqual(1f, Chain.GetPin(Hair[1]));
            Assert.AreEqual(0f, Chain.GetPin(Hair[0]));
            for (int i = 0; i < 30; i++)
            {
                Simulate(1);
                AssertPinned(1);
            }
            AssertBent(0, 2);
            Chain.SetPin(Hair[1], 0.5f);
            Simulate(60);
            float half = Bend(1);
            Chain.ClearPins();
            Assert.AreEqual(0f, Chain.GetPin(Hair[1]));
            Simulate(60);
            Assert.That(half, Is.InRange(0.3f * Bend(1), 0.7f * Bend(1)));
        }

        // The animated pose, also a slow one.
        [Test]
        public void APinnedBoneFollowsItsAnimation()
        {
            Chain.BonesAreAnimated = true;
            foreach (Transform bone in Hair) Chain.SetPin(bone, 1f);
            for (int i = 0; i < 100; i++)
            {
                Quaternion animated = Turned(0.002f * i);
                foreach (Transform bone in Hair) bone.localRotation = animated;
                Simulate(1);
                foreach (Transform bone in Hair) Assert.Less(math.length(((quaternion)animated).value - ((quaternion)bone.localRotation).value), 1e-6f, $"Frame {i}");
            }
        }

        public enum Event
        {
            AnotherChain,
            BoneAdded,
            BoneDestroyed,
            NewParentOfRoot,
            NewColliders,
            NewSettings,
            ResetMotion,
            Teleport,
            Settle,
            ChainOffAndOn,
            ObjectOffAndOn,
            OffAndOnWithinAFrame,
            BuiltAgainWhileOff
        }

        [Test]
        public void PinsStay([Values] Event what, [Values] bool resetOnDisable)
        {
            Chain.ResetOnDisable = resetOnDisable;
            Chain.SetPin(Hair[1], 1f);
            Simulate(30);
            LiveBlock block = Driver.FindBlock(Chain);
            bool isBuiltAgain = false;
            switch (what)
            {
                case Event.AnotherChain:
                    AddTail();
                    isBuiltAgain = true;
                    break;
                case Event.BoneAdded:
                    NewLine(Hair[2], "Hair 4");
                    isBuiltAgain = true;
                    break;
                case Event.BoneDestroyed:
                    Object.DestroyImmediate(Hair[2].gameObject);
                    isBuiltAgain = true;
                    break;
                case Event.NewParentOfRoot:
                    Hair[0].SetParent(_character.Body, true);
                    isBuiltAgain = true;
                    break;
                case Event.NewColliders:
                    Chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() };
                    isBuiltAgain = true;
                    break;
                case Event.NewSettings:
                    Chain.Sway = 0.4f;
                    break;
                case Event.ResetMotion:
                    Chain.ResetMotion();
                    break;
                case Event.Teleport:
                    _character.Body.position = new Vector3(100f, 0f, 0f);
                    Chain.Teleport();
                    break;
                case Event.Settle:
                    Chain.Settle(1f);
                    break;
                case Event.ChainOffAndOn:
                    Chain.enabled = false;
                    Simulate(5);
                    Chain.enabled = true;
                    break;
                case Event.ObjectOffAndOn:
                    _character.Body.gameObject.SetActive(false);
                    Simulate(5);
                    _character.Body.gameObject.SetActive(true);
                    break;
                case Event.OffAndOnWithinAFrame:
                    Chain.enabled = false;
                    Chain.enabled = true;
                    break;
                case Event.BuiltAgainWhileOff:
                    Chain.enabled = false;
                    AddTail();
                    Simulate(5);
                    Chain.enabled = true;
                    isBuiltAgain = true;
                    break;
            }
            Assert.AreEqual(1f, Chain.GetPin(Hair[1]));
            for (int i = 0; i < 30; i++)
            {
                Simulate(1);
                AssertPinned(1);
            }
            Assert.AreEqual(isBuiltAgain, block != Driver.FindBlock(Chain), "Built again");
            AssertBent(0);
        }

        [Test]
        public void PinsCanChangeWhileTheChainIsOff([Values] bool isBuiltAgain)
        {
            Chain.SetPin(Hair[1], 1f);
            Simulate(30);
            Chain.enabled = false;
            Simulate(2);
            Chain.SetPin(Hair[1], 0f);
            Chain.SetPin(Hair[2], 1f);
            if (isBuiltAgain) AddTail();
            Simulate(2);
            Chain.enabled = true;
            Simulate(30);
            AssertPinned(2);
            AssertBent(0, 1);
        }

        // It is pinned as soon as the chain has it.
        [Test]
        public void BonesOutsideOfTheChainAreKept()
        {
            Transform ribbon = New("Ribbon");
            ribbon.localPosition = new Vector3(0f, 1f, 0f);
            Chain.SetPin(ribbon, 1f);
            Simulate(5);
            Assert.AreEqual(1f, Chain.GetPin(ribbon));
            ribbon.SetParent(Hair[2], false);
            Simulate(30);
            AssertBent(0, 1, 2);
            Assert.AreEqual(Quaternion.identity, ribbon.localRotation);
            Chain.SetPin(ribbon, 0f);
            Simulate(30);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, ribbon.localRotation), 3f);
        }

        [Test]
        public void DestroyedBonesAreForgotten()
        {
            Chain.SetPin(Hair[1], 1f);
            Chain.SetPin(Hair[2], 1f);
            Simulate(2);
            Object.DestroyImmediate(Hair[2].gameObject);
            Simulate(1);
            AssertPinned(1);
            Assert.AreEqual(0f, Chain.GetPin(Hair[2]));
            Chain.SetPin(Hair[2], 1f);
            Assert.AreEqual(0f, Chain.GetPin(Hair[2]), "It can't be pinned any more.");
            Simulate(30);
            AssertBent(0);
            Assert.Throws<ArgumentNullException>(() => Chain.SetPin(null, 1f));
            Assert.Throws<ArgumentNullException>(() => Chain.GetPin(null));
        }

        // Like the settings.
        [TestCase(1.5f, 1f)]
        [TestCase(-0.5f, 0f)]
        [TestCase(float.NaN, 0f)]
        [TestCase(float.PositiveInfinity, 0f)]
        public void AmountsAreMovedIntoTheRange(float amount, float expected)
        {
            Chain.SetPin(Hair[1], amount);
            Assert.AreEqual(expected, Chain.GetPin(Hair[1]));
            Simulate(5);
            Assert.AreEqual(expected, Sim(Chain).GetPin(0, Node(Chain, Hair[1])));
        }

        // A constraint comes before the physics, so a pinned bone is where the constraint puts it.
        [Test]
        public void APinnedBoneKeepsWhatItsConstraintSays()
        {
            Transform source = New("Source");
            source.localRotation = quaternion.Euler(0.3f, 0.5f, 0.2f);
            Hair[1].gameObject.AddComponent<YaspRotationConstraint>().Sources.Add(new ConstraintSource(source));
            Simulate(30);
            Assert.Greater(Quaternion.Angle(source.rotation, Hair[1].rotation), 3f);
            Chain.SetPin(Hair[0], 1f);
            Chain.SetPin(Hair[1], 1f);
            Simulate(30);
            AssertPinned(0);
            AssertSame(source.rotation, Hair[1].rotation);
            source.localRotation = quaternion.Euler(0.1f, 0.6f, 0.4f);
            Simulate(2);
            AssertSame(source.rotation, Hair[1].rotation);
        }

        [Test]
        public void AHandOnlyMovesTheOtherBones()
        {
            Chain.CanBeGrabbed = true;
            Chain.GrabFollow = 1f;
            Chain.SetPin(Hair[0], 1f);
            Chain.SetPin(Hair[1], 1f);
            Simulate(2);
            Vector3 hand = Hair[2].position + new Vector3(0.6f, 0.8f, 0f);
            ChainGrab grab = Chain.Grab(Hair[2], hand, true);
            Simulate(30);
            AssertPinned(0, 1);
            AssertSame(hand, Hair[2].TransformPoint(Chain.TipOffset));
            Chain.SetPin(Hair[2], 1f);
            Simulate(30);
            AssertPinned(0, 1, 2);
            Assert.IsTrue(grab.IsHeld);
            Chain.SetPin(Hair[2], 0f);
            Simulate(30);
            AssertSame(hand, Hair[2].TransformPoint(Chain.TipOffset));
        }

        [Test]
        public void ChangingPinsInEveryFrameCreatesNoGarbage()
        {
            int frame = 0;
            void Frames()
            {
                for (int i = 0; i < 20; i++, frame++)
                {
                    for (int bone = 0; bone < 3; bone++) Chain.SetPin(Hair[bone], 0.5f + math.sin(0.3f * frame + bone));
                    YaspSimulation.Simulate(kStep);
                }
            }
            Frames();
            LiveBlock block = Driver.FindBlock(Chain);
            Assert.That((TestDelegate)Frames, Is.Not.AllocatingGCMemory());
            Assert.AreSame(block, Driver.FindBlock(Chain), "Nothing had to be built again.");
        }

        private void AddTail() => NewLine(_character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();

        private static void Simulate(int frames)
        {
            for (int i = 0; i < frames; i++) YaspSimulation.Simulate(kStep);
        }

        // From its rest pose, which isn't turned, in degrees.
        private float Bend(int bone) => Quaternion.Angle(Quaternion.identity, Hair[bone].localRotation);

        private void AssertPinned(params int[] bones)
        {
            foreach (int bone in bones) Assert.Less(math.length(((quaternion)Hair[bone].localRotation).value - quaternion.identity.value), 1e-6f, Hair[bone].name);
        }

        private void AssertBent(params int[] bones)
        {
            foreach (int bone in bones) Assert.Greater(Bend(bone), 3f, Hair[bone].name);
        }
    }
}
