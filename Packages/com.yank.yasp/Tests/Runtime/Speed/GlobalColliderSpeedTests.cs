using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Tests.Driver;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Speed
{
    // What colliders cost that are global, next to the same scene without any. See SimulationSpeedTests for the rest. A row without global
    // ones always comes first, so that both are measured right after each other.
    public class GlobalColliderSpeedTests : DriverFixture
    {
        private const int kGlobal = 20;
        private const int kWarmUp = 60;

        // As many as fit into these seconds, but not fewer than the first number.
        private const int kFewFrames = 30;
        private const int kFrames = 300;
        private const float kSeconds = 5f;

        private const int kTimes = 20;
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
        }

        // Together: everyone stands in the same place, so every chain is close to the colliders of all others. That is as bad as it gets.
        [UnityTest, Timeout(kTimeout)]
        public IEnumerator Frames([Values(1, 10, 50)] int characters, [Values] bool together)
        {
            AddCharacters(characters, together);
            string where = $"Characters: {characters}, {(together ? "together" : "apart")}";
            foreach (bool isGlobal in new[] { false, true })
            {
                SetGlobal(isGlobal);
                foreach (object wait in RunFrames(null, kWarmUp)) yield return wait;
                SpeedRow row = NewRow($"{where}, {(isGlobal ? kGlobal : 0)} global");
                var load = new CpuLoad();
                foreach (object wait in RunFrames(row, kFrames)) yield return wait;
                row.OtherPrograms = load.Others;
                row.Garbage = SpeedTable.CreatesGarbage(() => YaspSimulation.Simulate(kStep));
                SpeedTable.Add(row);
            }
        }

        // The frame in which one more character comes, and the one after it has gone. The others aren't built again for that, so it should
        // take as long with many of them as with none, next to a normal frame.
        [UnityTest, Timeout(kTimeout)]
        public IEnumerator SomebodyComesAndGoes([Values(0, 49)] int others)
        {
            AddCharacters(others, true);
            SetGlobal(true);
            SpeedRow normal = NewRow($"Normal frame, {others} others"), coming = NewRow($"First frame of another, {others} others");
            SpeedRow going = NewRow($"Frame after it has gone, {others} others");
            coming.Rebuild = new Samples(kTimes);
            foreach (object wait in RunFrames(null, kWarmUp)) yield return wait;
            var load = new CpuLoad();
            for (int i = 0; i < kTimes; i++)
            {
                foreach (object wait in RunFrames(normal, 1)) yield return wait;
                var character = new SpeedCharacter("New", Vector3.zero);
                MakeGlobal(character, true);
                Track(character.Root).SetActive(true);
                foreach (object wait in RunFrames(coming, 1)) yield return wait;
                Object.DestroyImmediate(character.Root);
                foreach (object wait in RunFrames(going, 1)) yield return wait;
            }
            foreach (SpeedRow row in new[] { normal, coming, going })
            {
                row.OtherPrograms = load.Others;
                SpeedTable.Add(row);
            }
        }

        // Row: null if nobody wants to know how long it takes.
        private IEnumerable RunFrames(SpeedRow row, int frames)
        {
            float end = Time.realtimeSinceStartup + kSeconds;
            for (int i = 0; i < frames && (i < kFewFrames || Time.realtimeSinceStartup < end); i++)
            {
                foreach (SpeedCharacter character in _characters) character.Move(_frame / 60f);
                _frame++;
                _timer.Simulate();
                yield return null;
                if (row != null) _timer.AddTo(row);
            }
        }

        // Apart: nobody can reach anybody else.
        private void AddCharacters(int count, bool together)
        {
            for (int i = 0; i < count; i++)
            {
                var place = together ? new Vector3(0.02f * (i % 10), 0f, 0.02f * (i / 10)) : new Vector3(5f * (i % 10), 0f, 5f * (i / 10));
                var character = new SpeedCharacter("Character " + i, place);
                Track(character.Root).SetActive(true);
                _characters.Add(character);
            }
        }

        private void SetGlobal(bool isGlobal)
        {
            foreach (SpeedCharacter character in _characters) MakeGlobal(character, isGlobal);
        }

        private static void MakeGlobal(SpeedCharacter character, bool isGlobal)
        {
            foreach (YaspCollider collider in character.Colliders.Take(kGlobal)) collider.IsGlobal = isGlobal;
        }

        private static SpeedRow NewRow(string what) => new SpeedRow
        {
            What = what,
            Burst = SpeedOptions.HasBurst ? "on" : "off",
            Total = new Samples(kFrames),
            Main = new Samples(kFrames),
            Wait = new Samples(kFrames),
            Check = new Samples(kFrames),
            Prepare = new Samples(kFrames),
            Schedule = new Samples(kFrames)
        };
    }
}
