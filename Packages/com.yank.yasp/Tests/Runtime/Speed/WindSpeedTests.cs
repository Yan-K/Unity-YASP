using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Tests.Driver;

namespace YanK.Yasp.Tests.Speed
{
    // What YASP Winds cost, next to the same scene without any. See SimulationSpeedTests for the rest. The row without them always comes
    // first, so that both are measured right after each other.
    public class WindSpeedTests : DriverFixture
    {
        private const int kWarmUp = 60;

        // As many as fit into these seconds, but not fewer than the first number.
        private const int kFewFrames = 30;
        private const int kFrames = 300;
        private const float kSeconds = 5f;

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

        // One wind that blows everywhere and one in a sphere around everybody, so that each chain adds up two.
        [UnityTest, Timeout(kTimeout)]
        public IEnumerator Frames([Values(1, 50)] int characters)
        {
            for (int i = 0; i < characters; i++)
            {
                var character = new SpeedCharacter("Character " + i, new Vector3(5f * (i % 10), 0f, 5f * (i / 10)));
                Track(character.Root).SetActive(true);
                _characters.Add(character);
            }
            YaspWind[] winds = { NewWind("Wind", 0f), NewWind("Gust", 100f) };
            foreach (bool blows in new[] { false, true })
            {
                foreach (YaspWind wind in winds) wind.enabled = blows;
                foreach (object wait in RunFrames(null, kWarmUp)) yield return wait;
                SpeedRow row = NewRow($"Characters: {characters}, {(blows ? winds.Length : 0)} winds");
                var load = new CpuLoad();
                foreach (object wait in RunFrames(row, kFrames)) yield return wait;
                row.OtherPrograms = load.Others;
                row.Garbage = SpeedTable.CreatesGarbage(() => YaspSimulation.Simulate(kStep));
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

        private YaspWind NewWind(string name, float range)
        {
            var wind = Track(new GameObject(name)).AddComponent<YaspWind>();
            wind.transform.localPosition = new Vector3(20f, 0f, 10f);
            wind.Strength = 0.5f;
            wind.Range = range;
            return wind;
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
