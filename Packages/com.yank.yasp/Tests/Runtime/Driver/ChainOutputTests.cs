using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Core;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace YanK.Yasp.Tests.Driver
{
    // When the outputs of a chain change. What they are is in ChainOutputReaderTests and ChainOutputMotionTests.
    public class ChainOutputTests : DriverFixture
    {
        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void TheyBelongToTheLastSimulation()
        {
            Character character = NewCharacter();
            Assert.AreEqual(0f, character.Chain.Outputs.Angle, "Before the first one.");
            SimulateAndBend(character);
            Assert.AreEqual(0.5f, character.Chain.Outputs.Angle, 1e-4f);
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(0f, character.Chain.Outputs.Angle, 1e-4f);
        }

        [Test]
        public void TheyMatchTheBonesInTheScene()
        {
            Character character = NewSwingingCharacter();
            var largest = new ChainOutputs();
            for (int i = 0; i < 120; i++)
            {
                Swing(character, i);
                ChainOutputs outputs = character.Chain.Outputs;
                AssertSame(Measure(character), outputs);
                largest.Angle = Mathf.Max(largest.Angle, outputs.Angle);
                largest.Stretch = Mathf.Max(largest.Stretch, outputs.Stretch);
                largest.Squash = Mathf.Max(largest.Squash, outputs.Squash);
            }
            Assert.Greater(largest.Angle, 0.05f);
            Assert.Greater(largest.Stretch, 0.1f);
            Assert.Greater(largest.Squash, 0.1f);
        }

        // Something else can move the bones then. Reading every frame or never makes no difference.
        [Test]
        public void ChainsThatAreSwitchedOffWhileTheySwingKeepTheirValues([Values(10, 23, 40)] int frames, [Values] bool readBefore)
        {
            Character character = NewSwingingCharacter();
            NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            for (int i = 0; i < frames; i++)
            {
                Swing(character, i);
                if (readBefore) AssertSame(Measure(character), character.Chain.Outputs);
            }
            character.Chain.enabled = false;
            ChainOutputs last = Measure(character);
            Assert.Greater(last.Angle, 0.01f);
            Assert.Greater(last.Stretch + last.Squash, 0.01f);
            character.Hair[1].localRotation = Turned(120f);
            for (int i = 0; i < 5; i++) Swing(character, i);
            AssertSame(last, character.Chain.Outputs);
        }

        // It runs before the chain, so the bones only swing around where it puts them. The outputs show both.
        [Test]
        public void WhatAConstraintDoesToABoneCounts([Values] bool bonesAreAnimated)
        {
            Character character = NewCharacter();
            character.Chain.BonesAreAnimated = bonesAreAnimated;
            Transform source = New("Source", character.Body);
            source.localRotation = Turned(90f);
            var constraint = character.Hair[0].gameObject.AddComponent<YaspRotationConstraint>();
            constraint.Sources.Add(new ConstraintSource(source));
            for (int i = 0; i < 3; i++) YaspSimulation.Simulate(kStep);
            Assert.AreEqual(0.5f, Measure(character).Angle, 1e-3f, "The constraint didn't turn it.");
            Assert.AreEqual(0.5f, character.Chain.Outputs.Angle, 1e-3f);
        }

        // Several scripts can ask without any more work.
        [Test]
        public void TheyAreWorkedOutOnce()
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(0f, character.Chain.Outputs.Angle, 1e-4f);
            Bend(character);
            Assert.AreEqual(0f, character.Chain.Outputs.Angle, 1e-4f);
        }

        [Test]
        public void TheyAreReadyInAfterSimulate()
        {
            Character character = NewCharacter();
            SimulateAndBend(character);
            Assert.AreEqual(0.5f, character.Chain.Outputs.Angle, 1e-4f);
            float angle = -1f;
            YaspSimulation.AfterSimulate += () => angle = character.Chain.Outputs.Angle;
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(0f, angle, 1e-4f);
        }

        // Whether something has read them before makes no difference. Neither does building everything again.
        [Test]
        public void SwitchedOffChainsKeepTheirValuesUnlessTheyAreReset([Values] bool reset, [Values] bool readBefore)
        {
            Character character = NewCharacter();
            character.Chain.ResetOnDisable = reset;
            SimulateAndBend(character);
            if (readBefore) Assert.AreEqual(0.5f, character.Chain.Outputs.Angle, 1e-4f);
            character.Chain.enabled = false;
            float expected = reset ? 0f : 0.5f;
            Assert.AreEqual(expected, character.Chain.Outputs.Angle, 1e-4f, "Right away:");
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(expected, character.Chain.Outputs.Angle, 1e-4f, "In the next frame:");
            NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(expected, character.Chain.Outputs.Angle, 1e-4f, "After a change:");
            character.Chain.enabled = true;
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(0f, character.Chain.Outputs.Angle, 1e-4f, "Switched on again:");
        }

        [Test]
        public void ChainsThatAreLeftWithoutBonesGoBackToZero([Values] bool readBefore)
        {
            Character character = NewCharacter();
            SimulateAndBend(character);
            if (readBefore) Assert.AreEqual(0.5f, character.Chain.Outputs.Angle, 1e-4f);
            Object.DestroyImmediate(character.Hair[1].gameObject);
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(0f, character.Chain.Outputs.Angle);
        }

        [Test]
        public void TheyCanBeReadWithoutADriver()
        {
            Character character = NewCharacter();
            SimulateAndBend(character);
            YaspSimulation.ReplaceDriver(null);
            Assert.AreEqual(0f, character.Chain.Outputs.Angle);
        }

        [Test]
        public void NoGarbageEveryFrame()
        {
            Character character = NewCharacter();
            character.Chain.StretchLimit = new CurveValue(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.5f));
            YaspSimulation.Simulate(kStep);
            ChainOutputs outputs = character.Chain.Outputs;
            Assert.That(() =>
            {
                YaspSimulation.Simulate(kStep);
                outputs = character.Chain.Outputs;
            }, Is.Not.AllocatingGCMemory());
            Assert.AreEqual(0f, outputs.Angle, 1e-4f);
        }

        private Character NewSwingingCharacter()
        {
            Character character = NewCharacter();
            character.Chain.ReturnStrength = 0.2f;
            character.Chain.Sway = 0.8f;
            character.Chain.StretchLimit = 0.3f;
            character.Chain.SquashLimit = 0.3f;
            character.Chain.StretchResponse = 1f;
            return character;
        }

        private static void Swing(Character character, int frame)
        {
            character.Body.position = new Vector3(0.3f * Mathf.Sin(0.3f * frame), Mathf.Sin(0.2f * frame), 0f);
            YaspSimulation.Simulate(kStep);
        }

        // Only from the bones in the scene. There are two of one meter each, that point up in the rest pose.
        private static ChainOutputs Measure(Character character)
        {
            Vector3 first = character.Hair[1].position - character.Hair[0].position;
            Vector3 last = character.Hair[2].position - character.Hair[1].position;
            float longer = (first.magnitude + last.magnitude - 2f) / (2f * 0.3f);
            return new ChainOutputs { Angle = Vector3.Angle(last, Vector3.up) / 180f, Stretch = Mathf.Clamp01(longer), Squash = Mathf.Clamp01(-longer) };
        }

        private static void AssertSame(in ChainOutputs expected, in ChainOutputs actual)
        {
            Assert.AreEqual(expected.Angle, actual.Angle, 1e-3f, "Angle");
            Assert.AreEqual(expected.Stretch, actual.Stretch, 1e-3f, "Stretch");
            Assert.AreEqual(expected.Squash, actual.Squash, 1e-3f, "Squash");
        }

        private static void SimulateAndBend(Character character)
        {
            YaspSimulation.Simulate(kStep);
            Bend(character);
        }

        // As if the simulation had done it.
        private static void Bend(Character character)
        {
            SimData data = Sim(character.Chain).Data;
            int root = Node(character.Chain, character.Hair[0]);
            LocalPose pose = data.OutputLocal[root];
            pose.Rotation = Turned(90f);
            data.OutputLocal[root] = pose;
            Hierarchy.UpdateBranch(ref data, root);
        }
    }
}
