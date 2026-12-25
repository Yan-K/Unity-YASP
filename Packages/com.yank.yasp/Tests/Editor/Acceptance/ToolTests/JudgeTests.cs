using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace YanK.Yasp.Editor.Tests.Acceptance.ToolTests
{
    public class JudgeTests
    {
        private const string kTolerances = "{ \"format\": 1, \"categories\": { \"rest\": { \"positionMax\": 0.01, \"rotationMax\": 0.5 }, \"swing\": { \"positionMax\": 0.05, \"positionRms\": 0.01, \"period\": 0.02, \"timeShift\": 0.25 } } }";
        private const string kBaseline = "{ \"format\": 1, \"cases\": { \"a\": { \"dataRevision\": 1, \"positionMax\": 0.002, \"rotationMax\": 0 } } }";
        private const string kNoBaseline = "{ \"format\": 1, \"cases\": {} }";

        [TestCase(0.0099, 0.4, ExpectedResult = "")]
        [TestCase(0.0101, 0.4, ExpectedResult = "positionMax 0.0101, limit 0.01")]
        [TestCase(0.0101, 0.6, ExpectedResult = "positionMax 0.0101, limit 0.01; rotationMax 0.6, limit 0.5")]
        [TestCase(double.NaN, 0, ExpectedResult = "positionMax NaN, limit 0.01")]
        public string ComparesWithTheTolerance(double position, double rotation) => Problems(Errors(position, rotation), kNoBaseline);

        [Test]
        public void ToleranceIsNeverSmallerThanThreeTimesTheNoise()
        {
            CaseErrors errors = Errors(0.02, 0);
            errors.PositionNoise = 0.007;
            Assert.AreEqual("", Problems(errors, kNoBaseline));
            errors.PositionNoise = 0.006;
            Assert.AreEqual("positionMax 0.02, limit 0.018", Problems(errors, kNoBaseline));
        }

        // The baseline has 0 for the rotation: rounding is fine up to a twentieth of the tolerance.
        [TestCase(0.0021, 0, ExpectedResult = "")]
        [TestCase(0.0023, 0, ExpectedResult = "positionMax 0.0023, worse than the baseline: limit 0.0022")]
        [TestCase(0.0001, 0.024, ExpectedResult = "")]
        [TestCase(0.0001, 0.026, ExpectedResult = "rotationMax 0.026, worse than the baseline: limit 0.025")]
        public string ComparesWithTheBaseline(double position, double rotation) => Problems(Errors(position, rotation), kBaseline);

        [Test]
        public void AnEarlyTimeShiftCountsLikeALateOne()
        {
            CaseErrors errors = Errors(0, 0);
            errors[Metric.PositionRms] = 0;
            errors[Metric.Period] = null;
            errors[Metric.TimeShift] = -0.3;
            Assert.AreEqual("timeShift -0.3, limit 0.25", Problems(errors, kNoBaseline, "swing"));
        }

        [Test]
        public void MissingChecksAreProblems()
        {
            var errors = new CaseErrors { [Metric.PositionMax] = 0 };
            Assert.AreEqual("rotationMax isn't measured yet", Problems(errors, kNoBaseline));
            Assert.AreEqual("nothing to compare", Problems(new CaseErrors { [Metric.PositionMax] = null, [Metric.RotationMax] = null }, kNoBaseline));
            StringAssert.Contains("no category 'collide'", Assert.Throws<DataSetException>(() => Problems(errors, kNoBaseline, "collide")).Message);
        }

        [Test]
        public void ANewRevisionKeepsTheBaselineOfOlderCases()
        {
            using var files = new FakeDataSet();
            files.WriteIndex("{ \"revision\": 3, \"cases\": [" + string.Join(", ", new[] { "a", "b", "c" }.Select(id => $"{{ \"id\": \"{id}\", \"category\": \"rest\", \"set\": \"derive\", \"status\": \"required\" }}")) + "] }");
            DataSet data = files.Open();
            var baseline = new Baseline("{ \"format\": 1, \"cases\": { \"b\": { \"dataRevision\": 2, \"period\": 0.5 }, \"a\": { \"dataRevision\": 1, \"period\": 0.25 } } }");
            Assert.IsEmpty(baseline.Misfits(data));
            Assert.AreEqual(0.275, baseline.Limit("a", Metric.Period, 1).Value, 1e-9);

            var failed = new CaseResult { Entry = data.Find("b"), Errors = Errors(1, 1), Problems = new List<string> { "bad" } };
            var passed = new CaseResult { Entry = data.Find("c"), Errors = Errors(0.00123456789, -2) };
            string updated = baseline.Update(data, new[] { failed, passed });
            Assert.AreEqual("{\n  \"format\": 1,\n  \"cases\": {\n    \"a\": { \"dataRevision\": 1, \"period\": 0.25 },\n    \"b\": { \"dataRevision\": 2, \"period\": 0.5 },\n    \"c\": { \"dataRevision\": 3, \"positionMax\": 0.00123457, \"rotationMax\": -2 }\n  }\n}\n", updated);
            Assert.IsEmpty(new Baseline(updated).Misfits(data));
        }

        [Test]
        public void ABaselineCanNotBeForAnotherDataSet()
        {
            using var files = new FakeDataSet();
            files.WriteIndex("{ \"revision\": 3, \"cases\": [{ \"id\": \"a\", \"category\": \"rest\", \"set\": \"derive\", \"status\": \"required\" }] }");
            DataSet data = files.Open();
            var baseline = new Baseline("{ \"format\": 1, \"cases\": { \"a\": { \"dataRevision\": 4 }, \"gone\": { \"dataRevision\": 1 } } }");
            Assert.AreEqual(new[] { "a", "gone" }, baseline.Misfits(data));
            Assert.IsEmpty(new Baseline(baseline.Update(data, new CaseResult[0])).Misfits(data));
        }

        [TestCase("{ \"format\": 2, \"categories\": {} }", "only format 1 is supported")]
        [TestCase("{ \"format\": 1, \"categories\": { \"rest\": { \"positionmax\": 1 } } }", "categories.rest: unknown field 'positionmax'")]
        [TestCase("{ \"format\": 1, \"categories\": { \"rest\": { \"positionMax\": 0 } } }", "expected limits above 0")]
        [TestCase("{ \"format\": 1, \"categories\": { \"rest\": {} } }", "expected limits above 0")]
        public void ReadsTolerancesStrictly(string text, string problem) =>
            StringAssert.Contains(problem, Assert.Throws<DataSetException>(() => new Tolerances(text)).Message);

        [Test]
        public void BaselineNeedsItsDataRevision() =>
            StringAssert.Contains("cases.a: field 'dataRevision' is missing", Assert.Throws<DataSetException>(() => new Baseline("{ \"format\": 1, \"cases\": { \"a\": {} } }")).Message);

        // Three recordings can be exactly the same.
        [Test]
        public void WithoutNoiseTheLimitsAreStillAboveZero()
        {
            CaseErrors errors = Errors(0, 0);
            Assert.AreEqual(0, errors.PositionNoise);
            foreach (var limit in new Tolerances(kTolerances).For("rest", errors))
            {
                Assert.Greater(limit.Value, 0);
                Assert.Greater(new Baseline(kBaseline).Limit("a", limit.Key, limit.Value).Value, 0);
            }
        }

        [TestCase("positionRms 0.1, alignedRms 0.001", ExpectedResult = "step length, interpolation or execution order, not the formula")]
        [TestCase("positionRms 0.1, alignedRms 0.1, period 0.1, restPosition 0", ExpectedResult = "drag or inertia")]
        [TestCase("positionRms 0.1, alignedRms 0.1, period 0, restPosition 0", ExpectedResult = "drag or inertia")]
        [TestCase("positionRms 0.1, alignedRms 0.1, period 0, restPosition 0.1", ExpectedResult = "gravity or balance")]
        [TestCase("positionRms 0.1, alignedRms 0.1, period 0.1, restPosition 0.1", ExpectedResult = null)]
        [TestCase("positionRms 0.1, alignedRms 0.1, period 0, restPosition 0.1, grows", ExpectedResult = "the animated pose is mixed up with the simulated one, or time drifts")]
        [TestCase("positionRms 0", ExpectedResult = null)]
        [TestCase("positionMax 0.1, positionRms 0, restPosition 0", ExpectedResult = null)]
        public string SuspectsFromTheCombination(string text)
        {
            var errors = new CaseErrors();
            foreach (string[] part in text.Split(',').Select(part => part.Trim().Split(' ')))
            {
                if (part.Length == 1) errors.Grows = true;
                else errors[Metrics.All.Single(metric => metric.Name() == part[0])] = double.Parse(part[1], System.Globalization.CultureInfo.InvariantCulture);
            }
            return Judge.Suspect("swing", errors, new Tolerances(kTolerances));
        }

        [Test]
        public void SuspectsTheTwistWhenOnlyTheRotationIsWrong() => Assert.AreEqual("twist or rest rotation", Judge.Suspect("rest", Errors(0, 2), new Tolerances(kTolerances)));

        private static CaseErrors Errors(double position, double rotation) => new CaseErrors { [Metric.PositionMax] = position, [Metric.RotationMax] = rotation };

        private static string Problems(CaseErrors errors, string baseline, string category = "rest") =>
            string.Join("; ", Judge.FindProblems(new CaseEntry { Id = "a", Category = category }, errors, new Tolerances(kTolerances), new Baseline(baseline)));
    }
}
