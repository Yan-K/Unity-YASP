using System;
using NUnit.Framework;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    public class StepRuleTests
    {
        private const float kStep = 1f / 60f;
        private const int kMaxSteps = 6;

        private static readonly StepRule kRule = StepRule.Default;

        [Test]
        public void DefaultIsTheMeasuredRule() => Assert.AreEqual(StepRule.Fixed(1.0 / 60.0, 6), StepRule.Default);

        [Test]
        public void MoreStepsAreNotLonger() => Assert.AreEqual(StepRule.Fixed(1.0 / 60.0, 3), StepRule.Default.WithMaxSteps(3));

        [TestCase(10, 6, 6, 6, 6)]
        [TestCase(20, 3, 3, 3, 3)]
        [TestCase(30, 2, 2, 2, 2)]
        [TestCase(40, 1, 2, 1, 2)]
        [TestCase(60, 1, 1, 1, 1)]
        [TestCase(120, 0, 1, 0, 1)]
        [TestCase(240, 0, 0, 0, 1)]
        public void StepsOfEachFrame(int rate, params int[] expected)
        {
            float remainder = 0f;
            foreach (int count in expected) Assert.AreEqual(count, kRule.Divide(ref remainder, 1f / rate).Count);
        }

        // Spec time.md, T2. When frames end exactly on a step, some frame rates take that step one frame later.
        [TestCase(10, 0)]
        [TestCase(15, 0)]
        [TestCase(20, 0)]
        [TestCase(30, 0)]
        [TestCase(60, 0)]
        [TestCase(120, 0)]
        [TestCase(45, 1)]
        [TestCase(72, 1)]
        [TestCase(90, 1)]
        [TestCase(144, 1)]
        public void StepsThatEndWithAFrame(int rate, int late)
        {
            float remainder = 0f;
            int steps = 0;
            for (int frame = 1; frame <= 10 * rate; frame++)
            {
                steps += kRule.Divide(ref remainder, 1f / rate).Count;
                if (frame * 60 % rate == 0) Assert.AreEqual(frame * 60 / rate - late, steps, $"Frame {frame}");
            }
        }

        // Case 37 in the number examples of time.md.
        [Test]
        public void RemaindersOfTheSpecAt144()
        {
            float remainder = 0.999989f;
            foreach ((int count, float end, float expected) in new[] { (1, 0.705888f, 0.416656f), (0, 0f, 0.833322f), (1, 0.800007f, 0.249989f), (0, 0f, 0.666656f) })
            {
                FrameSteps steps = kRule.Divide(ref remainder, 0.0069444445f);
                Assert.AreEqual(count, steps.Count);
                if (count > 0) Assert.AreEqual(end, steps.EndOf(1), 1e-6f);
                Assert.AreEqual(expected, remainder, 1e-6f);
            }
        }

        // At any frame rate, the steps and the remainder together are the time that has passed.
        [Test]
        public void NoTimeIsLostInIrregularFrames([Values(1u, 2u, 3u)] uint seed)
        {
            var random = new Random(seed);
            float remainder = 0f;
            double time = 0.0;
            int steps = 0;
            for (int i = 0; i < 10000; i++)
            {
                // With the remainder, this is never more than six steps.
                float deltaTime = random.NextFloat(0.0005f, 0.08f);
                time += deltaTime;
                steps += kRule.Divide(ref remainder, deltaTime).Count;
                Assert.That(remainder, Is.InRange(0f, 1f));
                Assert.AreEqual(time / kStep, steps + (double)remainder, 1e-3);
            }
        }

        // The clock has to round like the one that was measured, so it runs slightly fast or slow. Only the part of a step is kept and
        // never a total, so that stays tiny: a few milliseconds in a day.
        [TestCase(1f / 60f)]
        [TestCase(1f / 90f)]
        [TestCase(1f / 144f)]
        [TestCase(0.0173f)]
        public void ADayIsLessThanHalfAStepOff(float deltaTime)
        {
            float remainder = 0f;
            long steps = 0;
            long frames = (long)(24 * 3600 / deltaTime);
            for (long i = 0; i < frames; i++) steps += kRule.Divide(ref remainder, deltaTime).Count;
            Assert.AreEqual(frames * ((double)deltaTime / kStep), steps + (double)remainder, 0.5);
        }

        [Test]
        public void SlowFramesDropTime([Values(0.11f, 0.5f, 1e30f, float.MaxValue, float.PositiveInfinity)] float deltaTime)
        {
            float remainder = 0.5f;
            for (int i = 0; i < 100; i++)
            {
                FrameSteps steps = kRule.Divide(ref remainder, deltaTime);
                Assert.AreEqual(kMaxSteps, steps.Count);
                for (int step = 1; step <= kMaxSteps; step++) Assert.AreEqual(step / 6f, steps.EndOf(step));
                Assert.AreEqual(0f, remainder);
            }

            // Nothing is left to catch up with.
            Assert.AreEqual(1, kRule.Divide(ref remainder, kStep).Count);
        }

        [Test]
        public void NoTimePassesWithoutAUsableDeltaTime([Values(0f, -0f, -1f, float.NaN, float.NegativeInfinity)] float deltaTime)
        {
            // The largest float below 1. Any rounding on the way would make a step out of it.
            foreach (float before in new[] { 0f, 0.75f, 0.99999994f })
            {
                float remainder = before;
                Assert.AreEqual(0, kRule.Divide(ref remainder, deltaTime).Count);
                Assert.AreEqual(before, remainder);
            }
        }

        [Test]
        public void StepsEndWhereTheirTimeIs()
        {
            // A quarter of a step before this frame, and the frame is two and a half steps long.
            float remainder = 0.25f;
            FrameSteps steps = kRule.Divide(ref remainder, 2.5f * kStep);
            Assert.AreEqual(2, steps.Count);
            Assert.AreEqual(1f / 2.75f, steps.EndOf(1), 1e-6f);
            Assert.AreEqual(2f / 2.75f, steps.EndOf(2), 1e-6f);
            Assert.AreEqual(0.75f, remainder, 1e-6f);
        }

        [Test]
        public void ChangingTheRuleNeverCausesExtraSteps()
        {
            float remainder = 0.9f;
            Assert.AreEqual(1, StepRule.Fixed(kStep / 8f, kMaxSteps).Divide(ref remainder, kStep / 8f).Count);
            Assert.AreEqual(0.9f, remainder, 1e-6f);
            Assert.AreEqual(0, default(StepRule).Divide(ref remainder, kStep).Count);
            Assert.AreEqual(0f, remainder);
        }

        [TestCase(0.0, 1)]
        [TestCase(-0.1, 1)]
        [TestCase(double.NaN, 1)]
        [TestCase(double.PositiveInfinity, 1)]
        [TestCase(1e-60, 1)]
        [TestCase(0.1, 0)]
        public void RefusesRulesThatCannotWork(double step, int maxSteps) =>
            Assert.Throws<ArgumentOutOfRangeException>(() => StepRule.Fixed(step, maxSteps));

        // Spec time.md, T5 and the number examples, and forces.md, F5.
        [TestCase(0.5f, 0.2f, 0.555556f)]
        [TestCase(0.5f, 0.1f, 0.526316f)]
        [TestCase(0.416656f, 0.2f, 0.471687f)]
        [TestCase(0.833322f, 0.2f, 0.862060f)]
        [TestCase(0.249989f, 0.2f, 0.294105f)]
        [TestCase(0.333333f, 0.2f, 0.384615f)]
        public void ShownPartOfTheSpec(float remainder, float restore, float expected) => Assert.AreEqual(expected, Preview(remainder).ShownPart(restore), 1e-6f);

        [Test]
        public void ShownPartAtTheEnds()
        {
            foreach (float restore in new[] { 0f, 0.3f, 0.9999999f, 1f })
            {
                Assert.AreEqual(0f, Preview(0f).ShownPart(restore));
                Assert.AreEqual(1f, Preview(0.99999994f).ShownPart(restore), 1e-6f);
                foreach (float remainder in new[] { 1e-45f, 1e-10f, 1e-7f, 0.5f }) Assert.That(Preview(remainder).ShownPart(restore), Is.InRange(0f, 1f));
            }
            foreach (float remainder in new[] { 1e-45f, 1e-10f, 0.5f }) Assert.AreEqual(1f, Preview(remainder).ShownPart(1f));
        }

        private static ChainStep Preview(float remainder) => ChainStep.Preview(0, WorldPose.Identity, WorldPose.Identity, remainder);
    }
}
