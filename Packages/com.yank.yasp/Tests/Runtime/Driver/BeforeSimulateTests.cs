using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // Everything that a script does in BeforeSimulate counts in the simulation that comes right after it. FrameOrderTests has when it is called.
    public class BeforeSimulateTests : DriverFixture
    {
        public enum Change
        {
            Gravity,
            ChainOff,
            ObjectOff,
            Teleport,
            ResetMotion,
            Settle
        }

        public enum Idle
        {
            TimeStands,
            Settles,
            SwitchedOff,
            Destroyed,
            Paused
        }

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [TearDown]
        public void SeeAsUnityDoes() => CharacterSight.IsSeen = renderer => renderer.isVisible;

        [Test]
        public void MovedBonesCount()
        {
            Character character = NewCharacter();
            character.Chain.BonesAreAnimated = true;
            float degrees = 0f;
            YaspSimulation.BeforeSimulate += () =>
            {
                character.Head.localRotation = Turned(degrees);
                for (int i = 0; i < 3; i++) character.Hair[i].localRotation = Turned(degrees + 5f * i);
            };
            for (int frame = 0; frame < 5; frame++)
            {
                degrees += 10f;
                YaspSimulation.Simulate(kStep);
                AssertSame(Turned(degrees), Sim(character.Chain).GetOutputWorld(Node(character.Chain, character.Head)).Rotation, $"Frame {frame}, head:");
                for (int i = 0; i < 3; i++) AssertSame(Turned(degrees + 5f * i), Input(character.Chain, character.Hair[i]).Rotation, $"Frame {frame}, hair {i}:");
            }
        }

        // The twin gets the same change right before Simulate. Nothing is changed in the other one, so that it shows what a frame later would be.
        [Test]
        public void ChangesCount([Values] Change change)
        {
            Character character = NewSwinging("Character"), twin = NewSwinging("Twin"), other = NewSwinging("Other");
            for (int frame = 0; frame < 20; frame++) Swing(frame, character, twin, other);
            bool isDone = false;
            YaspSimulation.BeforeSimulate += () =>
            {
                if (!isDone) Do(change, character);
                isDone = true;
            };
            for (int frame = 20; frame < 30; frame++)
            {
                if (frame == 20) Do(change, twin);
                Swing(frame, character, twin, other);
                for (int i = 0; i < 3; i++) Assert.AreEqual(twin.Hair[i].localRotation, character.Hair[i].localRotation, $"Frame {frame}, hair {i}");
                Assert.AreNotEqual(other.Hair[1].localRotation, character.Hair[1].localRotation, $"Frame {frame}");
            }
        }

        [Test]
        public void NewChainsCount()
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            Transform[] tail = NewLine(character.Body, "Tail 1", "Tail 2");
            YaspChain chain = null;
            YaspSimulation.BeforeSimulate += () =>
            {
                if (chain == null) chain = tail[0].gameObject.AddComponent<YaspChain>();
            };
            YaspSimulation.Simulate(kStep);
            Assert.IsNotNull(Driver.FindBlock(chain));
            CollectionAssert.Contains(Description(chain).Nodes, tail[1]);
        }

        [Test]
        public void DestroyedBonesCount()
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(3, Description(character.Chain).Simulation.Chains[0].Nodes.Count);
            YaspSimulation.BeforeSimulate += () =>
            {
                if (character.Hair[2] != null) Object.DestroyImmediate(character.Hair[2].gameObject);
            };
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(2, Description(character.Chain).Simulation.Chains[0].Nodes.Count);
        }

        // That is how a hat gets to its place, see SimulationDriver.TakeNewPlace, and it also counts for a pose that is only meant as an animation. Only
        // in the frame in which the chain is new, and not for a new character. scripting.md has it.
        [Test]
        public void TheFirstBoneOfANewChainRestsWhereItIsPut([Values] bool inTheSameFrame, [Values] bool isNewCharacter)
        {
            Transform body = isNewCharacter ? New("Body") : NewCharacter().Body;
            Transform[] tail = NewLine(body, "Tail 1", "Tail 2", "Tail 3");
            YaspSimulation.Simulate(kStep);
            YaspChain chain = null;
            bool isPosed = true;
            YaspSimulation.BeforeSimulate += () =>
            {
                bool isNew = chain == null;
                if (isNew) chain = tail[0].gameObject.AddComponent<YaspChain>();
                chain.BonesAreAnimated = isPosed;
                if (!isPosed || (isNew && !inTheSameFrame)) return;
                foreach (Transform bone in tail) bone.localRotation = Turned(20f);
            };
            for (int frame = 0; frame < 3; frame++) YaspSimulation.Simulate(kStep);
            AssertSame(Turned(20f), Input(chain, tail[0]).Rotation);
            isPosed = false;
            YaspSimulation.Simulate(kStep);
            AssertSame(inTheSameFrame && !isNewCharacter ? Turned(20f) : Quaternion.identity, Input(chain, tail[0]).Rotation, "First bone:");
            AssertSame(Quaternion.identity, Input(chain, tail[1]).Rotation, "Second bone:");
        }

        // They come in pairs, also when there is nothing to do.
        [Test]
        public void BothEventsAreCalledOnceInEverySimulation([Values] Idle how)
        {
            Character character = NewSwinging("Character");
            if (how == Idle.Paused)
            {
                CharacterSight.IsSeen = _ => false;
                character.Chain.PauseWhenInvisible = true;
                character.Body.gameObject.AddComponent<MeshRenderer>();
                character.Body.gameObject.AddComponent<Animator>().cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }
            for (int frame = 0; frame < 60; frame++) Swing(frame, character);
            if (how == Idle.SwitchedOff) character.Chain.enabled = false;
            if (how == Idle.Destroyed) Object.DestroyImmediate(character.Body.gameObject);

            var log = new List<string>();
            YaspSimulation.BeforeSimulate += () => log.Add("Before");
            YaspSimulation.AfterSimulate += () => log.Add("After");
            for (int i = 0; i < 3; i++)
            {
                log.Clear();
                if (how == Idle.Settles) character.Chain.Settle(1f);
                YaspSimulation.Simulate(how == Idle.TimeStands ? 0f : kStep);
                CollectionAssert.AreEqual(new[] { "Before", "After" }, log);
            }
            if (how != Idle.Paused) return;
            character.Hair[1].localRotation = Turned(70f);
            YaspSimulation.Simulate(kStep);
            AssertSame(Turned(70f), character.Hair[1].localRotation, "Nothing is written.");
        }

        private Character NewSwinging(string name)
        {
            Character character = NewCharacter(name);
            character.Head.localRotation = quaternion.RotateZ(1.4f);
            character.Chain.Gravity = 0.5f;
            character.Chain.Sway = 0.6f;
            return character;
        }

        private static void Swing(int frame, params Character[] characters)
        {
            foreach (Character character in characters) character.Body.localPosition = new Vector3(math.sin(0.2f * frame), 0f, 0f);
            YaspSimulation.Simulate(kStep);
        }

        private static void Do(Change change, Character character)
        {
            switch (change)
            {
                case Change.Gravity:
                    character.Chain.Gravity = -1f;
                    break;
                case Change.ChainOff:
                    character.Chain.enabled = false;
                    break;
                case Change.ObjectOff:
                    character.Hair[0].gameObject.SetActive(false);
                    break;
                case Change.Teleport:
                    character.Chain.Teleport();
                    break;
                case Change.ResetMotion:
                    character.Chain.ResetMotion();
                    break;
                case Change.Settle:
                    character.Chain.Settle(1f);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(change));
            }
        }
    }
}
