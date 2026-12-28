using System;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // A chain can move where it is for a while before a frame is shown. The head is turned, so that gravity bends the hair.
    public class SettleTests : DriverFixture
    {
        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ItIsOffFromTheStart()
        {
            Character character = NewHanging();
            Assert.AreEqual(0f, character.Chain.SettleSeconds);
            Character running = NewHanging("Running");
            YaspSimulation.Simulate(kStep);
            AssertSameShape(running, character);
        }

        // The first frame already shows what the 61st would have shown.
        [Test]
        public void SettleSecondsCountsWhenItIsSwitchedOn([Values("New", "Switched on again", "Object on again")] string how)
        {
            Character settled = NewHanging("Settled"), running = NewHanging("Running");
            void Switch(bool on)
            {
                foreach (Character character in new[] { settled, running })
                {
                    if (how == "Switched on again") character.Chain.enabled = on;
                    else character.Hair[0].gameObject.SetActive(on);
                }
            }
            if (how != "New")
            {
                Simulate(0.5f);
                Switch(false);
                YaspSimulation.Simulate(kStep);
            }
            settled.Chain.SettleSeconds = 1f;
            if (how != "New") Switch(true);
            YaspSimulation.Simulate(kStep);
            var shape = new Quaternion[3];
            for (int i = 0; i < 3; i++) shape[i] = settled.Hair[i].localRotation;
            if (how == "New") Assert.Less(Height(settled), Height(running) - 0.3f);
            for (int frame = 0; frame < 60; frame++) YaspSimulation.Simulate(kStep);
            for (int i = 0; i < 3; i++) AssertSame(shape[i], running.Hair[i].localRotation, $"Hair {i}:");
        }

        // Only when it starts: not when the character is built again.
        [Test]
        public void NothingJumpsWhenTheBlockIsBuiltAgain()
        {
            Character settled = NewHanging("Settled"), running = NewHanging("Running");
            settled.Chain.SettleSeconds = running.Chain.SettleSeconds = 2f;
            for (int frame = 0; frame < 30; frame++)
            {
                settled.Body.localRotation = running.Body.localRotation = quaternion.RotateY(0.1f * frame);
                if (frame == 10) settled.Chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() };
                YaspSimulation.Simulate(kStep);
                AssertSameShape(running, settled, $"Frame {frame}");
            }
        }

        // ResetMotion and Settle in the same frame, either way around: from the rest pose, and then settled.
        [Test]
        public void SettleAfterResetMotion([Values] bool resetFirst, [Values] bool fromSimulation)
        {
            Character settled = NewHanging("Settled");
            for (int frame = 0; frame < 30; frame++)
            {
                settled.Body.localPosition = new Vector3(math.sin(0.3f * frame), 0f, 0f);
                YaspSimulation.Simulate(kStep);
            }
            settled.Body.localPosition = new Vector3(5f, 0f, 0f);
            if (resetFirst) settled.Chain.ResetMotion();
            if (fromSimulation) YaspSimulation.Settle(settled.Body, 1f);
            else settled.Chain.Settle(1f);
            if (!resetFirst) settled.Chain.ResetMotion();
            Character fresh = NewHanging("Fresh");
            fresh.Body.localPosition = settled.Body.localPosition;
            fresh.Chain.SettleSeconds = 1f;
            YaspSimulation.Simulate(kStep);
            AssertSameShape(fresh, settled);
            Simulate(0.5f);
            AssertSameShape(fresh, settled);
        }

        [Test]
        public void TheSceneOrOneCharacter([Values] bool everything)
        {
            Character one = NewHanging("One"), other = NewHanging("Other");
            Simulate(kStep);
            if (everything) YaspSimulation.Settle(1f);
            else YaspSimulation.Settle(one.Body, 1f);
            YaspSimulation.Simulate(kStep);
            Assert.Less(Height(one), -0.3f);
            if (everything) Assert.Less(Height(other), -0.3f);
            else Assert.Greater(Height(other), Height(one) + 0.3f);
        }

        // The driver doesn't know a chain that has never been switched on. Alone: there isn't even a driver then.
        [Test]
        public void ACharacterThatIsSwitchedOnLater([Values("Never on", "Never on, alone", "Switched off")] string how, [Values] bool resetOnDisable)
        {
            Character later = NewHanging("Later");
            later.Chain.ResetOnDisable = resetOnDisable;
            if (how == "Switched off") Simulate(0.5f);
            else Object.DestroyImmediate(later.Chain);
            later.Body.gameObject.SetActive(false);
            if (how != "Switched off")
            {
                later.Chain = later.Hair[0].gameObject.AddComponent<YaspChain>();
                SetUp(later);
                later.Chain.ResetOnDisable = resetOnDisable;
            }
            if (how == "Never on, alone") YaspSimulation.ReplaceDriver(null);
            YaspSimulation.Settle(later.Body, 1f);
            YaspSimulation.StartDriver().Settings = Settings;
            later.Body.gameObject.SetActive(true);
            Character fresh = NewHanging("Fresh");
            fresh.Chain.SettleSeconds = 1f;
            YaspSimulation.Simulate(kStep);
            Assert.Less(Height(later), -0.3f);
            AssertSameShape(fresh, later);
        }

        // A script can still have it after a delay. It doesn't stand for the whole scene.
        [Test]
        public void ACharacterThatIsGoneIsRefused([Values] bool isAlone)
        {
            Character gone = NewHanging("Gone"), other = isAlone ? null : NewHanging("Other");
            Object.DestroyImmediate(gone.Body.gameObject);
            Assert.Throws<ArgumentNullException>(() => YaspSimulation.Settle(gone.Body, 1f));
            Assert.Throws<ArgumentNullException>(() => YaspSimulation.SetMovementBase(gone.Body, null));
            YaspSimulation.Simulate(kStep);
            if (!isAlone) Assert.Greater(Height(other), -0.3f);
        }

        [Test]
        public void WrongNumbersAreRefused([Values(-1f, float.NaN, float.PositiveInfinity)] float seconds)
        {
            Character character = NewHanging();
            Assert.Throws<ArgumentOutOfRangeException>(() => character.Chain.Settle(seconds));
            Assert.Throws<ArgumentOutOfRangeException>(() => YaspSimulation.Settle(seconds));
            Assert.Throws<ArgumentOutOfRangeException>(() => YaspSimulation.Settle(character.Body, seconds));
            Assert.Throws<ArgumentNullException>(() => YaspSimulation.Settle(null, 1f));
            character.Chain.SettleSeconds = 30f;
            Assert.AreEqual(10f, character.Chain.SettleSeconds);
        }

        private Character NewHanging(string name = "Body")
        {
            Character character = NewCharacter(name);
            SetUp(character);
            return character;
        }

        private static void SetUp(Character character)
        {
            character.Head.localRotation = quaternion.RotateZ(1.4f);
            character.Chain.Gravity = 1f;
            character.Chain.Sway = 0.3f;
        }

        private static void Simulate(float seconds)
        {
            for (int frame = 0; frame < seconds / kStep; frame++) YaspSimulation.Simulate(kStep);
        }

        // Of the end of the hair, relative to its root. Gravity makes it smaller.
        private static float Height(Character character) => character.Hair[2].position.y - character.Hair[0].position.y;

        private static void AssertSameShape(Character expected, Character actual, string what = null)
        {
            for (int i = 0; i < 3; i++) AssertSame(expected.Hair[i].localRotation, actual.Hair[i].localRotation, $"{what} Hair {i}:");
        }
    }
}
