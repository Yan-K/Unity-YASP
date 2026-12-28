using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Tests.Driver
{
    // The driver skips most of its work for a chain that nothing has happened to for a while. Here something happens to one after that.
    public class SteadyChainTests : DriverFixture
    {
        private Character _character;

        private YaspChain Chain => _character.Chain;

        private ChainRecord Record => Sim(Chain).Data.Chains[0];

        private float JumpDistance => Sim(Chain).Data.JumpDistance;

        private float WindStrength => Sim(Chain).GetWind(0).Strength;

        [SetUp]
        public void WaitUntilNothingHappens()
        {
            Settings.Timing = SimulationTiming.Manual;
            _character = NewCharacter();
            Simulate(10);
        }

        [TearDown]
        public void SeeAsUnityDoes() => CharacterSight.IsSeen = renderer => renderer.isVisible;

        [Test]
        public void BonesAreAnimatedCounts()
        {
            Assert.IsFalse(Record.BonesAreAnimated);
            foreach (bool value in new[] { true, false })
            {
                Chain.BonesAreAnimated = value;
                Simulate(1);
                Assert.AreEqual(value, Record.BonesAreAnimated);
                Simulate(3);
                Assert.AreEqual(value, Record.BonesAreAnimated, "It stays.");
            }
        }

        [Test]
        public void TheTeleportSpeedCounts()
        {
            Assert.IsTrue(Record.IgnoresJumps);
            Assert.AreEqual(30f * kStep, JumpDistance, 1e-4f);
            Chain.TeleportSpeed = 60f;
            Simulate(1);
            Assert.AreEqual(60f * kStep, JumpDistance, 1e-4f);
            Simulate(3);
            Assert.AreEqual(60f * kStep, JumpDistance, 1e-4f, "It stays.");
            Chain.DetectTeleports = false;
            Simulate(1);
            Assert.IsFalse(Record.IgnoresJumps);
            Assert.AreEqual(float.PositiveInfinity, JumpDistance);
            Simulate(3);
            Assert.AreEqual(float.PositiveInfinity, JumpDistance, "It stays.");
            Chain.DetectTeleports = true;
            Simulate(1);
            Assert.IsTrue(Record.IgnoresJumps);
            Assert.AreEqual(60f * kStep, JumpDistance, 1e-4f);
        }

        // It stops half a second after it was seen last.
        [Test]
        public void PauseWhenInvisibleCounts()
        {
            bool isSeen = false;
            CharacterSight.IsSeen = _ => isSeen;
            _character.Hair[0].gameObject.AddComponent<MeshRenderer>();
            Simulate(60);
            Assert.IsFalse(Record.Paused);
            Chain.PauseWhenInvisible = true;
            Simulate(60);
            Assert.IsTrue(Record.Paused);
            isSeen = true;
            Simulate(1);
            Assert.IsFalse(Record.Paused, "Seen again.");
            isSeen = false;
            Simulate(60);
            Assert.IsTrue(Record.Paused, "Hidden again.");
            Chain.PauseWhenInvisible = false;
            Simulate(1);
            Assert.IsFalse(Record.Paused);
        }

        [Test]
        public void AMovementBaseCounts()
        {
            Transform car = New("Car");
            Chain.MovementBase = car;
            Simulate(1);
            Assert.IsTrue(Record.HasBase);
            for (int i = 0; i < 5; i++)
            {
                car.localPosition += new Vector3(0.1f, 0f, 0f);
                Simulate(1);
                AssertSame(car.position, Record.Base.Position + Sim(Chain).Data.Origin, $"Frame {i}");
            }
            car.gameObject.SetActive(false);
            Simulate(3);
            Assert.IsTrue(Record.HasBase, "It only has to exist.");
            Chain.MovementBase = null;
            Simulate(1);
            Assert.IsFalse(Record.HasBase);
        }

        // Nothing tells about any of these.
        [Test]
        public void AMovementBaseCanBeNowhereForAWhile()
        {
            Transform car = New("Car");
            Chain.MovementBase = car;
            Simulate(3);
            car.SetLocalPositionAndRotation(new Vector3(float.NaN, 0f, 0f), Quaternion.identity);
            Simulate(5);
            Assert.IsFalse(Record.HasBase);
            car.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            Simulate(1);
            Assert.IsTrue(Record.HasBase);
            Object.DestroyImmediate(car.gameObject);
            Simulate(3);
            Assert.IsFalse(Record.HasBase);
        }

        [Test]
        public void SettleCounts()
        {
            Chain.Gravity = 0.5f;
            _character.Head.localRotation = Turned(60f);
            Simulate(2);
            Quaternion before = _character.Hair[0].localRotation;
            Chain.Settle(5f);
            Simulate(1);
            Quaternion settled = _character.Hair[0].localRotation;
            Assert.Greater(Quaternion.Angle(before, settled), 5f);
            Simulate(30);
            AssertSame(settled, _character.Hair[0].localRotation, "It is done.");
        }

        [Test]
        public void WindCounts()
        {
            var wind = New("Wind").gameObject.AddComponent<YaspWind>();
            wind.Range = 10f;
            Simulate(3);
            float strength = WindStrength;
            Assert.Greater(strength, 0f);
            wind.transform.position = new Vector3(5f, 0f, 0f);
            Simulate(1);
            Assert.Less(WindStrength, strength, "Farther away.");
            Object.DestroyImmediate(wind.gameObject);
            Simulate(1);
            Assert.AreEqual(0f, WindStrength);
        }

        private static void Simulate(int frames)
        {
            for (int i = 0; i < frames; i++) YaspSimulation.Simulate(kStep);
        }
    }
}
