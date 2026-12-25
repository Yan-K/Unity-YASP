using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Core;
using YanK.Yasp.Tests.Driver;

namespace YanK.Yasp.Tests.Speed
{
    // What a hand costs that holds one chain of every character, and a pose on one chain of every character, next to the same scene without any.
    // See SimulationSpeedTests for the rest. The row without them always comes first, so that both are measured right after each other.
    public class GrabSpeedTests : DriverFixture
    {
        private const int kWarmUp = 60;

        // As many as fit into these seconds, but not fewer than the first number.
        private const int kFewFrames = 30;
        private const int kFrames = 300;
        private const float kSeconds = 5f;

        private const int kTimeout = 900000;

        private enum Use { Nothing, Held, Posed }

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

        // The hand goes round in front of the chain, and sometimes further than it can reach. The pose is what the hand has left after a second.
        [UnityTest, Timeout(kTimeout)]
        public IEnumerator Frames([Values(1, 10, 50)] int characters)
        {
            AddCharacters(characters);
            foreach (Use use in new[] { Use.Nothing, Use.Held, Use.Posed })
            {
                if (use != Use.Nothing) Grab();
                foreach (object wait in RunFrames(null, use == Use.Nothing ? kWarmUp : 60, use == Use.Held)) yield return wait;
                if (use == Use.Posed) ReleaseAndPose();
                foreach (object wait in RunFrames(null, kWarmUp, false)) yield return wait;
                SpeedRow row = NewRow($"Characters: {characters}, {(use == Use.Nothing ? "nothing held" : use == Use.Held ? "one chain of each held" : "one chain of each posed")}");
                var load = new CpuLoad();
                foreach (object wait in RunFrames(row, kFrames, use == Use.Held)) yield return wait;
                row.OtherPrograms = load.Others;
                row.Garbage = SpeedTable.CreatesGarbage(() => YaspSimulation.Simulate(kStep));
                SpeedTable.Add(row);
            }
        }

        // Row: null if nobody wants to know how long it takes.
        private IEnumerable RunFrames(SpeedRow row, int frames, bool moveHands)
        {
            float end = Time.realtimeSinceStartup + kSeconds;
            for (int i = 0; i < frames && (i < kFewFrames || Time.realtimeSinceStartup < end); i++)
            {
                foreach (SpeedCharacter character in _characters) character.Move(_frame / 60f);
                if (moveHands) MoveHands(_frame / 60f);
                _frame++;
                _timer.Simulate();
                yield return null;
                if (row != null) _timer.AddTo(row);
            }
        }

        private void AddCharacters(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var character = new SpeedCharacter("Character " + i, new Vector3(5f * (i % 10), 0f, 5f * (i / 10)));
                Track(character.Root).SetActive(true);
                _characters.Add(character);
            }
        }

        // The first chain that isn't on the clothes, so that it moves with the body.
        private static YaspChain HeldChain(SpeedCharacter character) => character.Chains[character.Chains.Count - 1];

        private static Transform Tip(YaspChain chain)
        {
            Transform tip = chain.transform;
            while (tip.childCount > 0) tip = tip.GetChild(0);
            return tip;
        }

        private static int ChainIndex(YaspChain chain) => Description(chain).Chains.FindIndex(link => link.Component == chain);

        private static float3 Hand(YaspChain chain, float time) =>
            (float3)chain.transform.position + new float3(0.15f * math.cos(2f * time), -0.1f + 0.2f * math.sin(3f * time), 0.25f);

        private void Grab()
        {
            foreach (SpeedCharacter character in _characters)
            {
                YaspChain chain = HeldChain(character);
                Sim(chain).Grab(ChainIndex(chain), Node(chain, Tip(chain)), Hand(chain, _frame / 60f));
            }
        }

        private void MoveHands(float time)
        {
            foreach (SpeedCharacter character in _characters)
            {
                YaspChain chain = HeldChain(character);
                Sim(chain).MoveGrab(ChainIndex(chain), Node(chain, Tip(chain)), Hand(chain, time));
            }
        }

        private void ReleaseAndPose()
        {
            foreach (SpeedCharacter character in _characters)
            {
                YaspChain chain = HeldChain(character);
                Assert.IsTrue(Sim(chain).ReleaseAndPose(ChainIndex(chain), Node(chain, Tip(chain))));
            }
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
