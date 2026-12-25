using System.Collections;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Core;
using YanK.Yasp.Tests.Driver;

namespace YanK.Yasp.Tests.Speed
{
    // That the speed tests measure what they say. Runs every time.
    public class SpeedToolTests : DriverFixture
    {
        [TestCase(1, 1.0, 1.0)]
        [TestCase(20, 10.0, 19.0)]
        [TestCase(21, 11.0, 20.0)]
        [TestCase(300, 150.0, 285.0)]
        public void SamplesAreSorted(int count, double median, double p95)
        {
            var samples = new Samples(count);
            for (int i = count; i > 0; i--) samples.Add(i);
            Assert.AreEqual(count, samples.Count);
            Assert.AreEqual(median, samples.Median);
            Assert.AreEqual(p95, samples.P95);
        }

        [TestCase(0.0, "0%", false)]
        [TestCase(0.1, "10%", false)]
        [TestCase(0.11, "11%", true)]
        [TestCase(double.NaN, "?", true)]
        public void RowsSayWhetherTheyAreReliable(double others, string text, bool isUnreliable)
        {
            var row = new SpeedRow { What = "Test", Total = new Samples(1), OtherPrograms = others };
            row.Total.Add(1.5);
            string line = SpeedTable.Format(row);
            StringAssert.Contains("1.500 / 1.500", line);
            StringAssert.Contains(" " + text, line);
            Assert.AreEqual(isUnreliable, line.EndsWith("UNRELIABLE"));
        }

        [Test]
        public void LoadIsAPartOfTheProcessor()
        {
            var load = new CpuLoad();
            double end = Time.realtimeSinceStartupAsDouble + 0.1;
            while (Time.realtimeSinceStartupAsDouble < end)
            {
            }
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Only known on Windows.");
            Assert.That(load.Others, Is.InRange(0.0, 1.0));
        }

        [Test]
        public void GarbageIsFound()
        {
            object kept = null;
            Assert.IsTrue(SpeedTable.CreatesGarbage(() => kept = new object()));
            Assert.IsFalse(SpeedTable.CreatesGarbage(() => kept = null));
            Assert.IsNull(kept);
        }

        // The jobs column is the time of the main thread.
        [Test]
        public void WithoutWorkersTheMainThreadRunsAllJobs()
        {
            int workers = JobsUtility.JobWorkerCount;
            using var threads = new NativeArray<int>(2, Allocator.TempJob);
            try
            {
                JobsUtility.JobWorkerCount = 0;
                var job = new FindThreadJob { Threads = threads };
                job.Schedule(threads.Length, 1, job.Schedule(threads.Length, 1)).Complete();
            }
            finally
            {
                JobsUtility.JobWorkerCount = workers;
            }
            CollectionAssert.AreEqual(Enumerable.Repeat(Thread.CurrentThread.ManagedThreadId, 2), threads.ToArray());
        }

        private struct FindThreadJob : IJobParallelFor
        {
            public NativeArray<int> Threads;

            public void Execute(int index) => Threads[index] = Thread.CurrentThread.ManagedThreadId;
        }

        [Test]
        public void TheCharacterHasWhatTheGoalsAreFor([Values] Variant variant)
        {
            Settings.Timing = SimulationTiming.Manual;
            var character = new SpeedCharacter("Character", Vector3.zero, variant);
            Track(character.Root).SetActive(true);
            YaspSimulation.Simulate(kStep);
            SimData data = Sim(character.Chains[0]).Data;
            Assert.IsEmpty(Description(character.Chains[0]).Problems);
            Assert.AreEqual(SpeedCharacter.kBones, data.Joints.Length);
            Assert.AreEqual(variant == Variant.LongChains ? SpeedCharacter.kLongChains : SpeedCharacter.kChains, data.Chains.Length);
            Assert.AreEqual(variant == Variant.NoConstraints ? 0 : SpeedCharacter.kConstraints, data.Constraints.Length);
            if (variant == Variant.NoColliders) Assert.AreEqual(0, data.Colliders.Length);
            else if (variant != Variant.LongChains) Assert.AreEqual(SpeedCharacter.kColliders, data.Colliders.Length);
            Assert.IsEmpty(Sim(character.Chains[0]).Loops);
        }

        // Jumping bones would skip most of what a movement costs.
        [UnityTest]
        public IEnumerator TheCharacterMoves()
        {
            Settings.Timing = SimulationTiming.Manual;
            var character = new SpeedCharacter("Character", Vector3.zero);
            Track(character.Root).SetActive(true);
            Transform bone = character.Chains.Last().transform;
            Quaternion before = bone.localRotation;
            for (int i = 0; i < 30; i++)
            {
                character.Move(i / 60f);
                YaspSimulation.Simulate(kStep);
                CollectionAssert.DoesNotContain(Sim(character.Chains[0]).Data.Jumped.ToArray(), true);
                yield return null;
            }
            Assert.Greater(character.Root.transform.localPosition.magnitude, 0.01f);
            foreach (YaspCollider collider in character.Colliders)
                Assert.Greater(Quaternion.Angle(Quaternion.identity, collider.transform.localRotation), 0.1f, collider.name);
            Assert.Greater(Quaternion.Angle(before, bone.localRotation), 0.1f);
        }
    }
}
