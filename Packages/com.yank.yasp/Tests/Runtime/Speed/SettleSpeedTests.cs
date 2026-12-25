using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Tests.Driver;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Speed
{
    // The frame in which many characters appear together, with Settle Seconds next to without. See SimulationSpeedTests for the rest. The row
    // without it always comes first, so that both are measured right after each other.
    public class SettleSpeedTests : DriverFixture
    {
        private const int kWarmUp = 60;
        private const int kTimes = 10;
        private const int kTimeout = 900000;

        private SpeedOptions _options;
        private FrameTimer _timer;

        [SetUp]
        public void PrepareToMeasure()
        {
            SpeedTable.SkipUnlessWanted();
            Settings.Timing = SimulationTiming.Manual;
            _options = new SpeedOptions { UseBurst = SpeedOptions.HasBurst };
            _timer = new FrameTimer();
        }

        [TearDown]
        public void StopMeasuring()
        {
            _timer?.Dispose();
            _options?.Dispose();
            _timer = null;
            _options = null;
        }

        [UnityTest, Timeout(kTimeout)]
        public IEnumerator ManyAppearAtOnce([Values(1, 10, 50)] int characters)
        {
            var normal = new SpeedCharacter("Already there", new Vector3(-5f, 0f, 0f));
            Track(normal.Root).SetActive(true);
            for (int i = 0; i < kWarmUp; i++) yield return Frame(null);
            foreach (float seconds in new[] { 0f, 1f })
            {
                SpeedRow row = NewRow($"First frame of {characters} characters, Settle Seconds {seconds}");
                row.Rebuild = new Samples(kTimes);
                var load = new CpuLoad();
                for (int time = 0; time < kTimes; time++)
                {
                    var arriving = new List<SpeedCharacter>();
                    for (int i = 0; i < characters; i++)
                    {
                        var character = new SpeedCharacter("Character " + i, new Vector3(5f * (i % 10), 0f, 5f * (i / 10)));
                        foreach (YaspChain chain in character.Chains) chain.SettleSeconds = seconds;
                        arriving.Add(character);
                    }
                    foreach (SpeedCharacter character in arriving) Track(character.Root).SetActive(true);
                    yield return Frame(row);
                    foreach (SpeedCharacter character in arriving) Object.DestroyImmediate(character.Root);
                    yield return Frame(null);
                }
                row.OtherPrograms = load.Others;
                SpeedTable.Add(row);
            }
        }

        // Row: null if nobody wants to know how long it takes.
        private IEnumerator Frame(SpeedRow row)
        {
            _timer.Simulate();
            yield return null;
            if (row != null) _timer.AddTo(row);
        }

        private static SpeedRow NewRow(string what) => new SpeedRow
        {
            What = what,
            Burst = SpeedOptions.HasBurst ? "on" : "off",
            Total = new Samples(kTimes),
            Main = new Samples(kTimes),
            Wait = new Samples(kTimes),
            Check = new Samples(kTimes),
            Prepare = new Samples(kTimes),
            Schedule = new Samples(kTimes)
        };
    }
}
