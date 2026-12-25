using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Tests.Driver;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Speed
{
    // How long a frame takes, and everything else that happens while a scene plays. These only fill SpeedTable, none of them fails
    // because something is slow.
    public class SimulationSpeedTests : DriverFixture
    {
        // Until the bones are at rest, if nothing moves them.
        private const int kWarmUp = 300;

        // After Burst or the workers were switched.
        private const int kSettle = 10;

        // The second one is enough when a frame is so slow that all of them would take longer than this many seconds.
        private const int kFrames = 300;
        private const int kFewFrames = 50;
        private const float kSeconds = 5f;

        // For what only happens now and then.
        private const int kTimes = 50;
        private const int kFirstTimes = 5;

        // In milliseconds. Unity gives up after three minutes otherwise, and 50 characters without Burst can take longer.
        private const int kTimeout = 900000;

        private readonly List<SpeedCharacter> _characters = new List<SpeedCharacter>();
        private SpeedOptions _options;
        private FrameTimer _timer;
        private int _frame;

        [SetUp]
        public void PrepareToMeasure()
        {
            SpeedTable.SkipUnlessWanted();
            Settings.Timing = SimulationTiming.Manual;
            _options = new SpeedOptions { UseBurst = SpeedOptions.HasBurst };
            _timer = new FrameTimer();
            _frame = 0;
        }

        [TearDown]
        public void StopMeasuring()
        {
            _timer?.Dispose();
            _options?.Dispose();
            _timer = null;
            _options = null;
            _characters.Clear();
            CharacterSight.IsSeen = renderer => renderer.isVisible;
        }

        [UnityTest, Timeout(kTimeout)]
        public IEnumerator Frames([Values(1, 10, 50)] int characters, [Values] bool moving)
        {
            AddCharacters(characters);
            foreach (object wait in MeasureFrames($"Characters: {characters}, {(moving ? "moving" : "still")}", moving, true,
                characters == 1 ? "total 0.3" : characters == 10 ? "total 1" : "", characters == 1 ? "total 2" : "")) yield return wait;
        }

        // To see what the time goes to.
        [UnityTest, Timeout(kTimeout)]
        public IEnumerator Variants(
            [Values(Variant.NoColliders, Variant.NoConstraints, Variant.LongChains, Variant.AnimatedSettings, Variant.AnimatedBones)] Variant variant)
        {
            AddCharacters(10, variant);
            foreach (object wait in MeasureFrames($"Characters: 10, moving, {variant}", true, false)) yield return wait;
        }

        // Nothing is simulated, but the objects can still change.
        [UnityTest, Timeout(kTimeout)]
        public IEnumerator SwitchedOff()
        {
            AddCharacters(50);
            foreach (SpeedCharacter character in _characters)
            {
                foreach (YaspChain chain in character.Chains) chain.enabled = false;
                foreach (YaspConstraint constraint in character.Constraints) constraint.enabled = false;
            }
            foreach (object wait in MeasureFrames("Characters: 50, moving, switched off", true, false)) yield return wait;
        }

        // They have no constraints, or they couldn't be skipped. The Animators have nothing to play.
        [UnityTest, Timeout(kTimeout)]
        public IEnumerator Hidden([Values] bool skipped)
        {
            CharacterSight.IsSeen = renderer => false;
            AddCharacters(50, Variant.NoConstraints);
            foreach (SpeedCharacter character in _characters)
            {
                character.Root.AddComponent<MeshRenderer>();
                character.Root.AddComponent<Animator>().cullingMode = skipped ? AnimatorCullingMode.CullUpdateTransforms : AnimatorCullingMode.AlwaysAnimate;
                foreach (YaspChain chain in character.Chains) chain.PauseWhenInvisible = true;
            }
            foreach (object wait in MeasureFrames($"Characters: 50, moving, hidden{(skipped ? " and skipped" : "")}", true, false)) yield return wait;
        }

        [UnityTest, Timeout(kTimeout)]
        public IEnumerator Load([Values(0, 10)] int others)
        {
            AddCharacters(others);
            SpeedRow switching = NewRow($"Switch on a character, {others} others", false);
            SpeedRow frame = NewRow($"First frame of it, {others} others", true, "rebuild 2");
            frame.Rebuild = new Samples(kTimes);
            var load = new CpuLoad();
            for (int i = -kFirstTimes; i < kTimes; i++)
            {
                var character = new SpeedCharacter("New", new Vector3(-2f, 0f, 0f));
                Track(character.Root);
                yield return null;
                double time = Samples.Time(() => character.Root.SetActive(true));
                _timer.Simulate();
                yield return null;
                if (i >= 0)
                {
                    switching.Total.Add(time);
                    _timer.AddTo(frame);
                }
                Object.DestroyImmediate(character.Root);
                _timer.Simulate();
                yield return null;
            }
            Finish(load, switching, frame);
        }

        [UnityTest, Timeout(kTimeout)]
        public IEnumerator Rebuild([Values(0, 9)] int others)
        {
            AddCharacters(1 + others);
            YaspChain chain = _characters[0].Chains[0];
            SpeedRow row = NewRow($"Rebuild a character, {others} others", true);
            row.Rebuild = new Samples(kTimes);
            var load = new CpuLoad();
            for (int i = -kFirstTimes; i < kTimes; i++)
            {
                chain.Colliders = chain.Colliders;
                _timer.Simulate();
                yield return null;
                if (i >= 0) _timer.AddTo(row);
            }
            Finish(load, row);
        }

        [UnityTest, Timeout(kTimeout)]
        public IEnumerator SwitchClothes()
        {
            AddCharacters(1);
            GameObject clothes = _characters[0].Clothes;
            var switching = new[] { NewRow("Switch clothes off", false, "total 0.05"), NewRow("Switch clothes on", false, "total 0.05") };
            var frames = new[] { NewRow("Next frame after switching off", true), NewRow("Next frame after switching on", true) };
            for (int i = 0; i < kSettle; i++)
            {
                _timer.Simulate();
                yield return null;
            }
            var load = new CpuLoad();
            for (int i = -kFirstTimes; i < kTimes; i++)
            {
                for (int on = 0; on <= 1; on++)
                {
                    double time = Samples.Time(() => clothes.SetActive(on == 1));
                    _timer.Simulate();
                    yield return null;
                    if (i < 0) continue;
                    switching[on].Total.Add(time);
                    _timer.AddTo(frames[on]);
                }
            }
            Finish(load, switching[0], frames[0], switching[1], frames[1]);
        }

        // One row with Burst and one without. Every row takes two rounds, as the time of the jobs is only known when one thread runs
        // all of them.
        private IEnumerable MeasureFrames(string what, bool moving, bool alsoWithoutBurst, string goal = "", string goalWithoutBurst = "")
        {
            foreach (object wait in RunFrames(null, moving, kWarmUp)) yield return wait;
            Assert.Greater(_timer.Check + _timer.Schedule, 0.0, "Unity doesn't tell how long the parts of a frame take.");

            for (int i = 0; i < 2; i++)
            {
                bool burst = i == 0;
                if (burst ? !SpeedOptions.HasBurst : SpeedOptions.HasBurst && !alsoWithoutBurst) continue;
                _options.UseBurst = burst;
                SpeedRow row = NewRow(what, true, burst ? goal : goalWithoutBurst);
                row.Burst = burst ? "on" : "off";

                foreach (object wait in RunFrames(null, moving, kSettle)) yield return wait;
                GC.Collect();
                var load = new CpuLoad();
                foreach (object wait in RunFrames(row, moving, kFrames)) yield return wait;
                row.OtherPrograms = load.Others;
                row.Garbage = SpeedTable.CreatesGarbage(SimulateAgain);

                _options.UseWorkers = false;
                SpeedRow alone = NewRow(what, true);
                alone.Jobs = new Samples(kFrames);
                foreach (object wait in RunFrames(null, moving, kSettle)) yield return wait;
                load = new CpuLoad();
                foreach (object wait in RunFrames(alone, moving, kFrames)) yield return wait;
                _options.UseWorkers = true;
                row.Jobs = alone.Jobs;
                row.OtherPrograms = Math.Max(row.OtherPrograms, load.Others);
                SpeedTable.Add(row);
            }
        }

        // Row: null if nobody wants to know how long it takes.
        private IEnumerable RunFrames(SpeedRow row, bool moving, int frames)
        {
            float end = Time.realtimeSinceStartup + kSeconds;
            for (int i = 0; i < frames && (i < kFewFrames || Time.realtimeSinceStartup < end); i++)
            {
                if (moving)
                    foreach (SpeedCharacter character in _characters) character.Move(_frame / 60f);
                _frame++;
                _timer.Simulate();
                yield return null;
                if (row != null) _timer.AddTo(row);
            }
        }

        private void SimulateAgain() => YaspSimulation.Simulate(kStep);

        private void AddCharacters(int count, Variant variant = Variant.None)
        {
            for (int i = 0; i < count; i++)
            {
                var character = new SpeedCharacter("Character " + i, new Vector3(2f * (i % 10), 0f, 2f * (i / 10)), variant);
                Track(character.Root).SetActive(true);
                _characters.Add(character);
            }
        }

        // Without Rebuild: a recorder may keep the time of the last one when a frame has none.
        private static SpeedRow NewRow(string what, bool isFrame, string goal = "")
        {
            Samples Part() => isFrame ? new Samples(kFrames) : null;
            return new SpeedRow
            {
                What = what,
                Goal = goal,
                Burst = SpeedOptions.HasBurst ? "on" : "off",
                Total = new Samples(kFrames),
                Main = Part(),
                Wait = Part(),
                Check = Part(),
                Prepare = Part(),
                Schedule = Part()
            };
        }

        private static void Finish(CpuLoad load, params SpeedRow[] rows)
        {
            double others = load.Others;
            foreach (SpeedRow row in rows)
            {
                row.OtherPrograms = others;
                SpeedTable.Add(row);
            }
        }
    }
}
