using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // When the simulation runs in a frame, and that it keeps running then.
    public class FrameOrderTests : DriverFixture
    {
        [UnityTest]
        public IEnumerator RunsAtTheChosenTime([Values] SimulationTiming timing)
        {
            Settings.Timing = timing;
            var log = new List<string>();
            TestScript script = NewScript();
            script.OnUpdate = () => log.Add("Update");
            script.OnLateUpdate = () => log.Add("LateUpdate");
            YaspSimulation.AfterSimulate += () => log.Add("YASP");
            NewCharacter();
            yield return null;
            log.Clear();
            yield return null;

            var expected = new List<string> { "LateUpdate", "Update" };
            if (timing == SimulationTiming.AfterLateUpdate) expected.Insert(1, "YASP");
            if (timing == SimulationTiming.BeforeLateUpdate) expected.Insert(0, "YASP");
            CollectionAssert.AreEqual(expected, log);
        }

        // Scripts for inverse kinematics move the body in LateUpdate.
        [UnityTest]
        public IEnumerator ReadsWhatLateUpdateDidInTheSameFrame()
        {
            Character character = NewCharacter();
            float degrees = 0f;
            NewScript().OnLateUpdate = () => character.Head.localRotation = Turned(degrees += 10f);
            int checks = 0;
            YaspSimulation.AfterSimulate += () =>
            {
                AssertSame(Turned(degrees), Sim(character.Chain).GetOutputWorld(Node(character.Chain, character.Head)).Rotation);
                checks++;
            };
            for (int i = 0; i < 5; i++) yield return null;
            Assert.GreaterOrEqual(checks, 4);
        }

        [UnityTest]
        public IEnumerator LateUpdateReadsTheResultWhenItRunsBefore()
        {
            Settings.Timing = SimulationTiming.BeforeLateUpdate;
            Character character = NewCharacter();
            TestScript script = NewScript();
            script.OnUpdate = () => character.Hair[1].localRotation = Turned(40f);
            var read = new List<Quaternion>();
            script.OnLateUpdate = () => read.Add(character.Hair[1].localRotation);
            yield return null;
            read.Clear();
            yield return null;
            yield return null;

            // The bones aren't marked as animated, so they go back to their rest pose.
            Assert.AreEqual(2, read.Count);
            foreach (Quaternion rotation in read) AssertSame(Quaternion.identity, rotation);
        }

        [UnityTest]
        public IEnumerator NothingMovesBonesBetweenTheSimulationAndRendering()
        {
            Character character = NewCharacter();
            NewScript().OnLateUpdate = () =>
            {
                character.Head.localRotation *= Turned(15f);
                character.Hair[0].localRotation = Turned(60f);
            };
            var simulated = new List<Vector3>();
            var rendered = new List<Vector3>();
            void Simulated() => simulated.Add(character.Hair[2].position);
            void Rendered() => rendered.Add(character.Hair[2].position);
            YaspSimulation.AfterSimulate += Simulated;
            yield return null;
            simulated.Clear();
            Application.onBeforeRender += Rendered;
            try
            {
                for (int i = 0; i < 3; i++) yield return null;
            }
            finally
            {
                Application.onBeforeRender -= Rendered;
            }
            if (rendered.Count == 0) Assert.Ignore("Needs a screen.");
            CollectionAssert.AreEqual(simulated, rendered);
        }

        // Some packages start again from Unity's own loop when they add themselves.
        [UnityTest]
        public IEnumerator ComesBackWhenTheLoopIsReplaced()
        {
            NewCharacter();
            int frames = 0;
            YaspSimulation.AfterSimulate += () => frames++;
            yield return null;
            yield return null;

            using (var warnings = new CaughtLog())
            {
                PlayerLoop.SetPlayerLoop(PlayerLoop.GetDefaultPlayerLoop());
                yield return null;
                yield return null;
                yield return null;
                StringAssert.Contains("player loop", warnings.Messages.Single());
            }
            frames = 0;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(5, frames);
            Assert.AreEqual(1, CountInLoop());
        }

        // Other packages keep a copy of the loop from before they changed it, and put it back later.
        [UnityTest]
        public IEnumerator OldCopiesOfTheLoopDontRunItTwice()
        {
            NewCharacter();
            int frames = 0;
            int framesBeforeLateUpdate = 0;
            YaspSimulation.AfterSimulate += () => frames++;
            NewScript().OnLateUpdate = () => framesBeforeLateUpdate = frames;
            yield return null;
            PlayerLoopSystem old = PlayerLoop.GetCurrentPlayerLoop();
            Settings.Timing = SimulationTiming.BeforeLateUpdate;
            yield return null;
            yield return null;
            Assert.AreEqual(1, CountInLoop());

            PlayerLoop.SetPlayerLoop(old);
            yield return null;
            yield return null;
            yield return null;
            frames = 0;
            yield return null;
            yield return null;
            Assert.AreEqual(2, frames);
            Assert.AreEqual(2, framesBeforeLateUpdate, "The copy had it in another place.");
            Assert.AreEqual(1, CountInLoop());

            // The same system twice in one loop.
            PlayerLoopSystem twice = PlayerLoop.GetCurrentPlayerLoop();
            twice.subSystemList = new List<PlayerLoopSystem>(twice.subSystemList) { FindInLoop(twice) }.ToArray();
            PlayerLoop.SetPlayerLoop(twice);
            yield return null;
            yield return null;
            frames = 0;
            yield return null;
            Assert.AreEqual(1, frames);
            Assert.AreEqual(1, CountInLoop());
        }

        [UnityTest]
        public IEnumerator WorksWithoutLateUpdateInTheLoop()
        {
            NewCharacter();
            int frames = 0;
            YaspSimulation.AfterSimulate += () => frames++;
            YaspSimulation.ReplaceDriver(null);
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            RemoveFromLoop(ref loop, typeof(PreLateUpdate.ScriptRunBehaviourLateUpdate));
            PlayerLoop.SetPlayerLoop(loop);
            yield return null;

            YaspSimulation.StartDriver().Settings = Settings;
            YaspSimulation.AfterSimulate += () => frames++;
            NewCharacter();
            yield return null;
            yield return null;
            frames = 0;
            yield return null;
            Assert.AreEqual(1, frames);
        }

        [UnityTest]
        public IEnumerator LeavesTheLoopWithTheLastComponent()
        {
            Assert.AreEqual(0, CountInLoop());
            Character first = NewCharacter();
            Character second = NewCharacter();
            yield return null;
            Assert.AreEqual(1, CountInLoop());

            Object.DestroyImmediate(first.Body.gameObject);
            yield return null;
            Assert.AreEqual(1, CountInLoop());
            Object.DestroyImmediate(second.Body.gameObject);
            yield return null;
            Assert.AreEqual(0, CountInLoop());

            NewCharacter();
            yield return null;
            Assert.AreEqual(1, CountInLoop());
            YaspSimulation.ReplaceDriver(null);
            yield return null;
            Assert.AreEqual(0, CountInLoop());
        }

        // The hand that held the last character lets go after the next simulation, and then nothing is left to do, unless that adds something.
        [UnityTest]
        public IEnumerator LeavesTheLoopAfterTheLastEvent([Values] bool addsAnother)
        {
            Character character = NewCharacter(), another = null;
            character.Chain.CanBeGrabbed = true;
            int released = 0;
            character.Chain.Released += _ =>
            {
                released++;
                if (addsAnother) another = NewCharacter("Another");
            };
            character.Chain.Grab(character.Hair[2], new Vector3(1f, 4f, 0f));
            yield return null;
            yield return null;
            Object.DestroyImmediate(character.Body.gameObject);
            Assert.AreEqual(0, released);
            yield return null;
            Assert.AreEqual(1, released);
            Assert.AreEqual(addsAnother ? 1 : 0, CountInLoop());
            yield return null;
            Assert.AreEqual(1, released);
            if (!addsAnother) yield break;
            Assert.IsNotNull(Driver.FindBlock(another.Chain), "It is simulated.");
            Object.DestroyImmediate(another.Body.gameObject);
            yield return null;
            Assert.AreEqual(0, CountInLoop());
        }

        // Also when Play Mode ends.
        [UnityTest]
        public IEnumerator EventsOfTheLastOneDontStayBehind()
        {
            Character character = NewCharacter();
            character.Chain.CanBeGrabbed = true;
            int released = 0;
            character.Chain.Released += _ => released++;
            character.Chain.Grab(character.Hair[2], new Vector3(1f, 4f, 0f));
            yield return null;
            yield return null;
            Object.DestroyImmediate(character.Body.gameObject);
            YaspSimulation.ReplaceDriver(null);
            Assert.AreEqual(0, CountInLoop());
            yield return null;
            Assert.AreEqual(0, released);
        }

        [UnityTest]
        public IEnumerator ManualOnlyRunsWhenItIsCalled()
        {
            Settings.Timing = SimulationTiming.Manual;
            Character character = NewCharacter();
            int calls = 0;
            YaspSimulation.AfterSimulate += () => calls++;
            character.Hair[1].localRotation = Turned(40f);
            yield return null;
            yield return null;
            Assert.AreEqual(0, calls);
            Assert.AreEqual(0, CountInLoop());

            // More than once a frame is fine here.
            YaspSimulation.Simulate(kStep);
            YaspSimulation.Simulate(0f);
            Assert.AreEqual(2, calls);
            AssertSame(Quaternion.identity, character.Hair[1].localRotation);

            Settings.Timing = SimulationTiming.AfterLateUpdate;
            Assert.Throws<InvalidOperationException>(() => YaspSimulation.Simulate(kStep));
            yield return null;
            yield return null;
            calls = 0;
            yield return null;
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void ImpossibleTimesAreRejected([Values(-1f, float.NaN, float.PositiveInfinity)] float deltaTime)
        {
            Settings.Timing = SimulationTiming.Manual;
            NewCharacter();
            Assert.Throws<ArgumentOutOfRangeException>(() => YaspSimulation.Simulate(deltaTime));
            YaspSimulation.Simulate(kStep);
        }

        [Test]
        public void SimulatingInsideASimulationIsRejected()
        {
            Settings.Timing = SimulationTiming.Manual;
            NewCharacter();
            Exception thrown = null;
            YaspSimulation.AfterSimulate += () => thrown = Assert.Catch(() => YaspSimulation.Simulate(kStep));
            YaspSimulation.Simulate(kStep);
            Assert.IsInstanceOf<InvalidOperationException>(thrown);
        }

        [Test]
        public void AHandlerThatThrowsDoesntStopTheOthers()
        {
            Settings.Timing = SimulationTiming.Manual;
            NewCharacter();
            var log = new List<string>();
            YaspSimulation.AfterSimulate += () => log.Add("First");
            YaspSimulation.AfterSimulate += () => throw new InvalidOperationException("Of a script");
            YaspSimulation.AfterSimulate += () => log.Add("Last");
            using var caught = new CaughtLog();
            for (int i = 0; i < 3; i++)
            {
                log.Clear();
                caught.Messages.Clear();
                YaspSimulation.Simulate(kStep);
                CollectionAssert.AreEqual(new[] { "First", "Last" }, log);
                CollectionAssert.AreEqual(new[] { "Of a script" }, caught.Messages);
            }
        }

        // The jobs of those before it are already running then. None may be left running, and all characters go on in the next frame.
        [Test]
        public void ACharacterThatThrowsDoesntStopTheOthersForLonger([Values(0, 1, 2)] int which, [Values] bool withGlobal)
        {
            Settings.Timing = SimulationTiming.Manual;
            var characters = new Character[3];
            for (int i = 0; i < characters.Length; i++)
            {
                characters[i] = NewCharacter("Body " + i);
                characters[i].Head.localRotation = Turned(80f);
                characters[i].Chain.Gravity = 0.5f;
                characters[i].Chain.Colliders = new[] { New("Far away " + i).gameObject.AddComponent<YaspCollider>() };
                characters[i].Body.position = new Vector3(0f, 0f, 10f * i);
                characters[i].Chain.Colliders[0].transform.position = new Vector3(0f, 100f, 0f);
            }
            if (withGlobal)
            {
                var global = New("Global").gameObject.AddComponent<YaspCollider>();
                global.IsGlobal = true;
                global.transform.position = new Vector3(0f, -100f, 0f);
            }
            for (int i = 0; i < 5; i++) YaspSimulation.Simulate(kStep);

            List<YaspCollider> colliders = Description(characters[which].Chain).Colliders;
            YaspCollider collider = colliders[0];
            colliders[0] = null;
            for (int i = 0; i < 3; i++) Assert.Throws<NullReferenceException>(() => YaspSimulation.Simulate(kStep));
            foreach (Character character in characters) character.Body.position += new Vector3(0.1f, 0f, 0f);
            colliders[0] = collider;

            Quaternion[] before = characters.Select(character => character.Hair[0].localRotation).ToArray();
            for (int i = 0; i < 5; i++) YaspSimulation.Simulate(kStep);
            for (int i = 0; i < 3; i++) Assert.Greater(Quaternion.Angle(before[i], characters[i].Hair[0].localRotation), 0.1f, $"Character {i} moves.");
            for (int i = 0; i < 600; i++) YaspSimulation.Simulate(kStep);
            for (int i = 1; i < 3; i++) AssertSame(characters[0].Hair[0].localRotation, characters[i].Hair[0].localRotation, $"Character {i}:");
        }

        [Test]
        public void HandlersCanAddAndRemoveHandlers()
        {
            Settings.Timing = SimulationTiming.Manual;
            NewCharacter();
            var log = new List<string>();
            void Added() => log.Add("Added");
            void Once()
            {
                log.Add("Once");
                YaspSimulation.AfterSimulate -= Once;
                YaspSimulation.AfterSimulate += Added;
            }
            YaspSimulation.AfterSimulate += Once;
            YaspSimulation.AfterSimulate += () => log.Add("Last");
            YaspSimulation.Simulate(kStep);
            CollectionAssert.AreEqual(new[] { "Once", "Last" }, log, "It counts from the next frame on.");
            log.Clear();
            YaspSimulation.Simulate(kStep);
            CollectionAssert.AreEqual(new[] { "Last", "Added" }, log);
        }

        // Without this the bones would jump to the pose of the Animator while the game is paused.
        [UnityTest]
        public IEnumerator KeepsWritingWhileTimeStands()
        {
            Character character = NewCharacter();
            yield return null;
            Time.timeScale = 0f;
            yield return null;
            yield return null;
            float remainder = Clock(character.Chain).Remainder;
            NewScript().OnLateUpdate = () => character.Hair[1].localRotation = Turned(40f);
            var read = new List<Quaternion>();
            YaspSimulation.AfterSimulate += () => read.Add(character.Hair[1].localRotation);
            yield return null;
            yield return null;
            Assert.AreEqual(2, read.Count);
            foreach (Quaternion rotation in read) AssertSame(Quaternion.identity, rotation);
            Assert.AreEqual(remainder, Clock(character.Chain).Remainder);
        }

        // The settings decide which clock is used. With a fixed rate for recording, every frame is as long as the last one.
        [UnityTest]
        public IEnumerator RecordingAtAFixedRateTakesTheSameTimeEveryFrame()
        {
            Time.captureFramerate = 240;
            Character character = NewCharacter();
            yield return null;
            yield return null;
            for (int i = 0; i < 6; i++)
            {
                float before = Clock(character.Chain).Remainder;
                yield return null;
                float passed = Clock(character.Chain).Remainder - before;
                // In steps. It goes back by one when a step was taken.
                Assert.AreEqual(0.25f, passed < 0f ? passed + 1f : passed, 1e-4f);
            }
        }

        // Settings can be deleted while the scene plays.
        [UnityTest]
        public IEnumerator UsesDefaultsWithoutSettings()
        {
            Settings.Timing = SimulationTiming.Manual;
            NewCharacter();
            int calls = 0;
            YaspSimulation.AfterSimulate += () => calls++;
            Object.DestroyImmediate(Settings);
            yield return null;
            yield return null;
            calls = 0;
            yield return null;
            Assert.AreEqual(1, calls);
            YaspSimulation.Driver.Settings = null;
            yield return null;
            Assert.AreEqual(2, calls);
        }

        private static int CountInLoop() => Count(PlayerLoop.GetCurrentPlayerLoop());

        private static bool IsOurs(in PlayerLoopSystem system) => system.type != null && system.type.Assembly == typeof(YaspSimulation).Assembly;

        private static int Count(in PlayerLoopSystem system)
        {
            int count = IsOurs(system) ? 1 : 0;
            foreach (PlayerLoopSystem child in system.subSystemList ?? Array.Empty<PlayerLoopSystem>()) count += Count(child);
            return count;
        }

        private static PlayerLoopSystem FindInLoop(in PlayerLoopSystem system)
        {
            if (IsOurs(system)) return system;
            foreach (PlayerLoopSystem child in system.subSystemList ?? Array.Empty<PlayerLoopSystem>())
                if (Count(child) > 0) return FindInLoop(child);
            return default;
        }

        private static void RemoveFromLoop(ref PlayerLoopSystem system, Type type)
        {
            if (system.subSystemList == null) return;
            var list = new List<PlayerLoopSystem>(system.subSystemList);
            list.RemoveAll(child => child.type == type);
            system.subSystemList = list.ToArray();
            for (int i = 0; i < system.subSystemList.Length; i++) RemoveFromLoop(ref system.subSystemList[i], type);
        }
    }
}
