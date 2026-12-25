using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Mathematics;

namespace YanK.Yasp.Editor.Tests.Acceptance.ToolTests
{
    // From a data set on disk to the files of the report.
    public class ReportTests
    {
        private const string kTolerances = "{ \"format\": 1, \"categories\": { \"swing\": { \"positionRms\": 0.01 }, \"time\": { \"positionRms\": 0.1, \"fpsDifference\": 0.001 } } }";
        private const string kNoBaseline = "{ \"format\": 1, \"cases\": {} }";
        private const string kReserved = "{ \"format\": 1, \"released\": [\"z\"], \"differences\": [], \"undetermined\": [], \"reserved\": [{ \"reason\": \"For the <end>.\", \"cases\": [\"b\"] }] }";
        private const string kNoDifferences = "{ \"format\": 1, \"released\": [\"z\"], \"differences\": [], \"undetermined\": [] }";

        private FakeDataSet _files;

        [SetUp]
        public void SetUp() => _files = new FakeDataSet();

        [TearDown]
        public void TearDown() => _files.Dispose();

        [Test]
        public void PassesAnExactSimulation()
        {
            _files.Add(Swing(), "a");
            CaseResult result = Run(Fake.Sine(20, 1)).Results.Single();
            Assert.IsTrue(result.Passed);
            Assert.IsFalse(result.IsError);
            Assert.AreEqual(0, result.Errors[Metric.PositionMax].Value, 1e-6);
        }

        [Test]
        public void ExplainsAFailedDeriveCase()
        {
            _files.Add(Fake.Case(Fake.Frames(60), Fake.Settling), "a");
            CaseResult result = Run(Fake.FadingSine(40, 1, 0.5)).Results.Single();
            Assert.IsTrue(result.IsError);
            StringAssert.StartsWith("positionRms ", result.Message);
            StringAssert.Contains("worst: tip, frame ", result.Message);
            StringAssert.Contains("suspect: drag or inertia", result.Message);
        }

        // Whoever writes the simulation reads these files, and must not learn anything about the motion or the parameters.
        [Test]
        public void AValidateCaseOnlyShowsErrors([Values("passes", "fails", "throws", "broken", "brokenEvent")] string outcome)
        {
            MeasuredCase source = Swing();
            source.Input.Nodes[4].Name = "secretNode";
            _files.Add(source, "a", "validate", "known", ", \"reason\": \"secretReason\"",
                $"[{{ \"frame\": 130, \"kind\": \"params\", \"component\": 0, \"value\": {(outcome == "brokenEvent" ? "\"secretValue\"" : "{ \"gravity\": { \"value\": 0.123456, \"useCurve\": false } }")} }}]");
            if (outcome == "broken") File.WriteAllText(Path.Combine(_files.Folder, "validate/a/case.json"), FakeDataSet.CaseJson(source, "a").Replace("\"parent\": 3", "\"parent\": \"secretValue\""));
            AcceptanceRun run = Run(input => outcome == "throws" ? throw new InvalidOperationException("secretParam is 0.123456") : Fake.Motion(input, Fake.Sine(outcome == "fails" ? 30 : 20, 1)));

            CaseResult result = run.Results.Single();
            Assert.IsFalse(result.Passed);
            Assert.AreEqual(outcome == "throws" || outcome.StartsWith("broken"), result.IsError);
            Assert.IsNull(result.Case);
            Assert.IsNull(result.Simulated);
            Assert.IsNull(result.Comparison);
            Assert.IsNull(result.Details);

            string folder = Path.Combine(_files.Folder, "report");
            Report.Write(folder, run, "Test");
            foreach (string text in Directory.GetFiles(folder).Select(File.ReadAllText).Append(result.Message))
            {
                StringAssert.DoesNotContain("secret", text);
                StringAssert.DoesNotContain("0.123456", text);
                StringAssert.DoesNotContain("gravity", text);
                StringAssert.DoesNotContain("<polyline", text);
                StringAssert.DoesNotContain("worst:", text);
                StringAssert.DoesNotContain("suspect:", text);
            }
        }

        // With the right motion and with a wrong one.
        [Test]
        public void AKnownDifferenceNeitherPassesNorFails([Values(20, 30)] double degrees, [Values("derive", "validate")] string set)
        {
            _files.Add(Swing(), "a", set, "known", ", \"reason\": \"The recordings differ.\"");
            AcceptanceRun run = Run(Fake.Sine(degrees, 1));
            CaseResult result = run.Results.Single();
            Assert.IsFalse(result.Passed);
            Assert.IsFalse(result.IsError);
            StringAssert.Contains($"\r\na,swing,{set},known,known,", Report.Csv(new[] { result }));
            StringAssert.Contains("0 of 1 passed, 0 errors, 1 known differences.", Report.Html(new[] { result }, "Test", 3));
            StringAssert.DoesNotContain("\"a\"", run.Baseline.Update(run.Data, run.Results));
        }

        // The first case is as it was measured, and the others are too large.
        [Test]
        public void DeliberateDifferencesAreCountedOnTheirOwn([Values("derive", "validate")] string set)
        {
            _files.Add(Swing(), "a", set);
            _files.Add(Swing(), "b", set);
            _files.Add(Swing(), "c", set, "tracked");
            AcceptanceRun run = Run(Fake.Sine(30, 1), differences: "{ \"format\": 1, \"released\": [\"z\"], \"differences\": [{ \"reason\": \"Round < square.\", \"cases\": [\"b\", \"c\"] }], \"undetermined\": [] }");
            CaseResult[] results = run.Results.ToArray();
            Assert.IsTrue(results[0].IsError);
            foreach (CaseResult result in results.Skip(1))
            {
                Assert.AreEqual("Round < square.", result.Difference);
                Assert.IsFalse(result.Passed);
                Assert.IsFalse(result.IsError);
                StringAssert.StartsWith("positionRms ", result.Problems.Single());
            }
            StringAssert.Contains($"\r\nb,swing,{set},required,deliberate,0.", Report.Csv(results));
            string html = Report.Html(results, "Test", 3);
            StringAssert.Contains("0 of 3 passed, 1 errors, 0 known differences. 0 not supported yet. 2 deliberate differences.", html);
            StringAssert.Contains("<h2>Deliberate differences, 2 cases</h2><p>Round &lt; square.</p>", html);
            Assert.AreEqual(1, Regex.Matches(html, "<td>b<td>").Count);
            foreach (string id in new[] { "a", "b", "c" }) StringAssert.DoesNotContain($"\"{id}\"", run.Baseline.Update(run.Data, run.Results));
        }

        // Within the limits, but by more than rounding can explain. The angle alone would be too small.
        [Test]
        public void ADifferenceCountsEvenWithinTheLimits()
        {
            _files.Add(Swing(), "a");
            AcceptanceRun run = Run(Fake.Sine(20.4, 1));
            Assert.IsTrue(run.Results.Single().Passed);
            run = Run(Fake.Sine(20.4, 1), differences: "{ \"format\": 1, \"released\": [\"z\"], \"differences\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }], \"undetermined\": [] }");
            CaseResult result = run.Results.Single();
            Assert.AreEqual("b", result.Difference);
            Assert.IsEmpty(result.Problems);
            Assert.IsFalse(result.Passed);
            Assert.IsFalse(result.IsError);
            StringAssert.Contains("\r\na,swing,derive,required,deliberate,0.", Report.Csv(new[] { result }));
            StringAssert.DoesNotContain("\"a\"", run.Baseline.Update(run.Data, run.Results));
        }

        // Every bone is where it was measured, but the last one is turned.
        [TestCase(0.4, ExpectedResult = null)]
        [TestCase(0.6, ExpectedResult = "b")]
        public string TheRotationAloneCanBeADifference(double degrees)
        {
            MeasuredCase source = Swing();
            _files.Add(source, "a");
            quaternion turn = quaternion.RotateY((float)math.radians(degrees));
            CaseResult result = Run(_ => Fake.Change(source, (frame, bone, pose) => bone == 3 ? new RigidTransform(math.mul(pose.rot, turn), pose.pos) : pose),
                differences: "{ \"format\": 1, \"released\": [\"z\"], \"differences\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }], \"undetermined\": [] }").Results.Single();
            Assert.AreEqual(0, result.Errors[Metric.PositionMax].Value, 1e-6);
            Assert.AreEqual(result.Difference == null, result.IsError);
            return result.Difference;
        }

        // So the list can't hide anything: neither a case that matches again, nor one that can't be simulated at all.
        [Test]
        public void OnlyWhatIsDifferentCanBeADeliberateDifference([Values(20, 20.1)] double degrees)
        {
            const string differences = "{ \"format\": 1, \"released\": [\"z\"], \"differences\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }], \"undetermined\": [] }";
            _files.Add(Swing(), "a");
            CaseResult result = Run(Fake.Sine(degrees, 1), differences: differences).Results.Single();
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Difference);
            StringAssert.StartsWith("is in differences.json, but isn't different", result.Message);

            result = Run((Func<CaseInput, Trajectory>)(_ => throw new InvalidOperationException()), differences: differences).Results.Single();
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Difference);
        }

        // The second case matches by chance, which says nothing. Neither does the status of the third one.
        [Test]
        public void UndeterminedCasesNeitherPassNorFail([Values("derive", "validate")] string set)
        {
            foreach (string id in new[] { "a", "b" }) _files.Add(Swing(), id, set);
            _files.Add(Swing(), "c", set, "tracked");
            int solved = 0;
            AcceptanceRun run = Run(input => Fake.Motion(input, Fake.Sine(solved++ == 1 ? 20 : 30, 1)),
                differences: "{ \"format\": 1, \"released\": [\"z\"], \"differences\": [], \"undetermined\": [{ \"reason\": \"Left or right.\", \"cases\": [\"a\", \"b\", \"c\"] }] }");
            CaseResult[] results = run.Results.ToArray();
            foreach (CaseResult result in results)
            {
                Assert.AreEqual("Left or right.", result.Undetermined);
                Assert.IsFalse(result.Passed);
                Assert.IsFalse(result.IsError);
                Assert.IsNotNull(result.Errors[Metric.PositionMax]);
            }
            StringAssert.Contains($"\r\na,swing,{set},required,undetermined,0.", Report.Csv(results));
            string html = Report.Html(results, "Test", 3);
            StringAssert.Contains("0 of 3 passed, 0 errors, 0 known differences. 0 not supported yet. 0 deliberate differences. 3 undetermined.", html);
            StringAssert.Contains("<h2>Undetermined, 3 cases</h2><p>Left or right.</p>", html);
            foreach (string id in new[] { "a", "b", "c" }) StringAssert.DoesNotContain($"\"{id}\"", run.Baseline.Update(run.Data, run.Results));
        }

        [Test]
        public void FramesAfterAnUndeterminedPartAreJudged([Values] bool staysWrong)
        {
            _files.Add(Swing(), "a");
            MeasuredCase source = Swing();
            int last = source.CompareFrom + 60;
            double change = source.Input.Times()[last];
            CaseResult result = Run(input => Fake.Motion(input, time => Fake.Sine(time > change && !staysWrong ? 20 : 30, 1)(time)),
                differences: $"{{ \"format\": 1, \"released\": [\"z\"], \"differences\": [], \"undetermined\": [{{ \"reason\": \"b\", \"lastFrame\": {last}, \"cases\": [\"a\"] }}] }}").Results.Single();
            Assert.Greater(result.Errors[Metric.PositionMax].Value, 0.05);
            Assert.AreEqual(staysWrong, result.IsError);
            Assert.AreEqual(staysWrong ? null : "b", result.Undetermined);
            Assert.IsFalse(result.Passed);
            if (staysWrong) StringAssert.StartsWith($"after frame {last}: positionRms ", result.Message);
        }

        // The motion is wrong from frame "from" to "to", both included, and the 21 frames from 0 to 20 are treated in another way. A single
        // wrong frame on either side is found.
        [TestCase(0, 20, true)]
        [TestCase(-1, 20, false)]
        [TestCase(0, 21, false)]
        [TestCase(5, 15, true)]
        public void FramesAroundAPartAreJudged(int from, int to, bool passes)
        {
            foreach (string list in new[] { "undetermined", "differences" })
            {
                CaseResult result = RunWithParts(from, to, Differences(list, "\"a\": [[0, 20]]"));
                Assert.Greater(result.Errors[Metric.PositionMax].Value, 0.05);
                Assert.AreEqual(!passes, result.IsError, result.Message);
                Assert.AreEqual(passes && list == "undetermined" ? "b" : null, result.Undetermined);
                Assert.AreEqual(passes && list == "differences" ? "b" : null, result.Difference);
                Assert.IsFalse(result.Passed);
                if (!passes) StringAssert.StartsWith($"without frames {kPart} to {kPart + 20}: ", result.Message);
            }
        }

        // So the list can't hide anything here either.
        [Test]
        public void ADeliberateDifferenceHasToBeInItsFrames()
        {
            CaseResult result = RunWithParts(0, 5, "{ \"format\": 1, \"released\": [\"z\"], " +
                $"\"differences\": [{{ \"reason\": \"b\", \"frames\": {{ \"a\": [[{kPart + 10}, {kPart + 20}]] }} }}], " +
                $"\"undetermined\": [{{ \"reason\": \"c\", \"frames\": {{ \"a\": [[{kPart}, {kPart + 5}]] }} }}] }}");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains("has frames in differences.json that aren't different", result.Message);
        }

        [Test]
        public void ACaseCanHaveSeveralParts()
        {
            CaseResult result = RunWithParts(0, 20, Differences("undetermined", "\"a\": [[0, 9], [10, 20]]"));
            Assert.AreEqual("b", result.Undetermined);
            StringAssert.StartsWith($"without frames {kPart} to {kPart + 9}, {kPart + 11} to {kPart + 20}: ",
                RunWithParts(0, 20, Differences("undetermined", "\"a\": [[11, 20], [0, 9]]")).Message);
        }

        [TestCase("\"a\": [[5]]", "expected the first and the last frame")]
        [TestCase("\"a\": [[5, 4]]", "expected the first and the last frame")]
        [TestCase("\"a\": [[-900, 4]]", "expected the first and the last frame")]
        [TestCase("\"a\": [[5, 9], [9, 12]]", "there twice")]
        [TestCase("\"a\": [[5, 9]] }, \"cases\": [\"a\"], \"lastFrame\": 3, \"unused\": { \"a\": [[0, 0]]", "unknown field")]
        [TestCase("\"a\": [[5, 9]] }, \"cases\": [\"a\"], \"lastFrame\": 3 }, { \"reason\": \"c\", \"frames\": { \"b\": [[0, 0]]", "as a whole and with frames")]
        public void PartsHaveToMakeSense(string frames, string problem) =>
            StringAssert.Contains(problem, Assert.Throws<DataSetException>(() => new Differences(Differences("undetermined", frames))).Message);

        // Frame 0 of the parts in these tests.
        private static readonly int kPart = Swing().CompareFrom + 40;

        private static string Differences(string list, string frames)
        {
            frames = Regex.Replace(frames, @"(?<=\[|, )-?\d+", number => (int.Parse(number.Value) + kPart).ToString());
            string group = $"[{{ \"reason\": \"b\", \"frames\": {{ {frames} }} }}]";
            return $"{{ \"format\": 1, \"released\": [\"z\"], \"differences\": {(list == "differences" ? group : "[]")}, \"undetermined\": {(list == "differences" ? "[]" : group)} }}";
        }

        private CaseResult RunWithParts(int from, int to, string differences)
        {
            _files.Dispose();
            _files = new FakeDataSet();
            _files.Add(Swing(), "a");
            double[] times = Swing().Input.Times();
            double start = times[kPart + from] - 0.001, end = times[kPart + to] + 0.001;
            return Run(input => Fake.Motion(input, time => Fake.Sine(20, 1)(time) + (time > start && time < end ? 30 : 0)), differences: differences).Results.Single();
        }

        // The first three are right, and the others aren't. "d" has a deliberate difference, which counts more.
        [Test]
        public void SeenValidateCasesAreListedOnTheirOwn()
        {
            foreach (string id in new[] { "a", "b", "c", "d", "e" }) _files.Add(Swing(), id, "validate");
            _files.Add(Swing(), "f");
            int solved = 0;
            AcceptanceRun run = Run(input => Fake.Motion(input, Fake.Sine(solved++ < 3 ? 20 : 30, 1)), differences: "{ \"format\": 1, \"released\": [\"z\"], \"differences\": [{ \"reason\": \"Round.\", \"cases\": [\"d\"] }], " +
                "\"undetermined\": [], \"seen\": [{ \"reason\": \"Rules < cases.\", \"cases\": [\"c\", \"d\", \"e\"] }] }");
            CaseResult[] results = run.Results.ToArray();
            Assert.AreEqual(new[] { true, true, true, false, false, false }, results.Select(result => result.Passed));
            Assert.AreEqual(new[] { false, false, false, false, true, true }, results.Select(result => result.IsError));

            string csv = Report.Csv(results);
            foreach (string row in new[] { "b,swing,validate,required,passed,", "c,swing,validate-seen,required,passed,", "d,swing,validate-seen,required,deliberate,", "e,swing,validate-seen,required,failed,", "f,swing,derive,required,failed," })
                StringAssert.Contains("\r\n" + row, csv);

            string html = Report.Html(results, "Test", 3);
            StringAssert.Contains("3 of 6 passed, 2 errors,", html);
            StringAssert.Contains(" 2 of 2 unseen validate cases passed.", html);
            int seen = html.IndexOf("<h2>Seen, 2 cases</h2><p>Rules &lt; cases.</p>", StringComparison.Ordinal), deliberate = html.IndexOf("<h2>Deliberate", StringComparison.Ordinal);
            foreach (string id in new[] { "a", "b", "c", "d", "e", "f" })
            {
                Assert.AreEqual(1, Regex.Matches(html, $"<td>{id}<td>").Count);
                int row = html.IndexOf($"<td>{id}<td>", StringComparison.Ordinal);
                Assert.AreEqual(id == "c" || id == "e", row > seen && row < deliberate, id);
                Assert.AreEqual(id == "d", row > deliberate, id);
            }
        }

        // The files of "b" are gone, so reading anything of it would be an error.
        [Test]
        public void ReservedCasesAreNotEvenRead()
        {
            foreach (string id in new[] { "a", "b", "c" }) _files.Add(Swing(), id, "validate");
            Directory.Delete(Path.Combine(_files.Folder, "validate/b"), true);
            int solved = 0;
            AcceptanceRun run = Run(input =>
            {
                solved++;
                return Fake.Motion(input, Fake.Sine(20, 1));
            }, differences: kReserved);
            Assert.AreEqual(2, solved);
            CaseResult[] results = run.Results.ToArray();
            Assert.AreEqual(new[] { false, true, false }, results.Select(result => result.IsLeftOut));
            Assert.IsFalse(results[1].Passed);
            Assert.IsFalse(results[1].IsError);
            Assert.IsFalse(results[1].IsUnsupported);
            Assert.IsNull(results[1].Errors);

            StringAssert.IsMatch(@"\r\nb,swing,validate,required,reserved,+\r\n", Report.Csv(results));
            string html = Report.Html(results, "Test", 3);
            StringAssert.Contains("2 of 3 passed, 0 errors, 0 known differences. 0 not supported yet. 0 deliberate differences. 0 undetermined. 1 reserved, not run. 2 of 2 unseen validate cases passed.", html);
            int group = html.IndexOf("<h2>Reserved, 1 cases</h2><p>For the &lt;end&gt;.</p>", StringComparison.Ordinal);
            Assert.Greater(group, 0);
            Assert.AreEqual(1, Regex.Matches(html, "<td>b<td>").Count);
            Assert.Greater(html.IndexOf("<td>b<td>", StringComparison.Ordinal), group);
            StringAssert.DoesNotContain("\"b\"", run.Baseline.Update(run.Data, run.Results));
        }

        // Also when somebody asks for just this case.
        [Test]
        public void ReservedCasesNeedTheSwitch([Values] bool runReserved, [Values(20, 30)] double degrees)
        {
            _files.Add(Swing(), "b", "validate");
            int solved = 0;
            var run = new AcceptanceRun(_files.Open(), new Tolerances(kTolerances), new Baseline(kNoBaseline), new Differences(kReserved), new FakeSolver(input =>
            {
                solved++;
                return Fake.Motion(input, Fake.Sine(degrees, 1));
            })) { RunReserved = runReserved };
            Assert.AreEqual(!runReserved, run.LeavesOut(run.Data.Find("b")));
            CaseResult result = run.Run(run.Data.Find("b"));
            Assert.AreEqual(runReserved ? 1 : 0, solved);
            Assert.AreEqual(!runReserved, result.IsLeftOut);
            Assert.AreEqual(runReserved && degrees == 20, result.Passed);
            Assert.AreEqual(runReserved && degrees == 30, result.IsError);

            string html = Report.Html(new[] { result }, "Test", 3);
            StringAssert.Contains(runReserved ? $" 0 reserved, not run. {(degrees == 20 ? 1 : 0)} of 1 unseen" : " 1 reserved, not run. 0 of 0 unseen", html);
            StringAssert.Contains("<h2>Reserved, 1 cases</h2>", html);
        }

        // swing-100, rest-1 and other-1 are new: after the last released one, or in a category without any. Their files are gone, so
        // reading anything of them would be an error. Derive cases, earlier numbers and what was seen already run as always.
        [Test]
        public void NewValidateCasesAreReserved([Values] bool runReserved)
        {
            foreach (string id in new[] { "swing-9", "swing-99", "swing-100", "swing-101", "other-1" }) _files.Add(Swing(), id, "validate");
            _files.Add(Swing(category: "rest"), "rest-1", "validate");
            _files.Add(Swing(), "swing-1000");
            var isNew = new[] { "swing-100", "other-1", "rest-1" };
            if (!runReserved)
                foreach (string id in isNew) Directory.Delete(Path.Combine(_files.Folder, "validate", id), true);
            int solved = 0;
            var run = new AcceptanceRun(_files.Open(), new Tolerances(kTolerances.Replace("\"swing\"", "\"rest\": { \"positionRms\": 0.01 }, \"swing\"")), new Baseline(kNoBaseline),
                new Differences("{ \"format\": 1, \"released\": [\"swing-99\"], \"differences\": [], \"undetermined\": [], \"seen\": [{ \"reason\": \"b\", \"cases\": [\"swing-101\"] }] }"),
                new FakeSolver(input =>
                {
                    solved++;
                    return Fake.Motion(input, Fake.Sine(20, 1));
                })) { RunReserved = runReserved };
            foreach (CaseEntry entry in run.Data.Cases) run.Run(entry);
            CaseResult[] results = run.Results.ToArray();
            Assert.AreEqual(runReserved ? 7 : 4, solved);
            Assert.AreEqual(runReserved ? new string[0] : isNew, results.Where(result => result.IsLeftOut).Select(result => result.Entry.Id));
            Assert.AreEqual(isNew, results.Where(result => result.Reserved != null).Select(result => result.Entry.Id));
            Assert.IsTrue(results.All(result => result.Passed || result.IsLeftOut));
            StringAssert.Contains(runReserved ? " 0 reserved, not run." : " 3 reserved, not run.", Report.Html(results, "Test", 3));
            StringAssert.Contains("<h2>Reserved, 3 cases</h2><p>New validate cases, not released in differences.json.</p>", Report.Html(results, "Test", 3));
        }

        // The other frame rates are compared with the first case of their group.
        [Test]
        public void AReservedCaseIsNotUsedForOthersEither()
        {
            foreach (string id in new[] { "b", "c", "d" }) _files.Add(Swing(60, "time"), id, "validate", more: ", \"group\": \"swing\"");
            Directory.Delete(Path.Combine(_files.Folder, "validate/b"), true);
            CaseResult[] results = Run(Fake.Sine(20, 1), differences: kReserved).Results.ToArray();
            Assert.AreEqual(new[] { false, true, true }, results.Select(result => result.Passed));
            Assert.IsNull(results[1].Errors[Metric.FpsDifference]);
            Assert.IsNotNull(results[2].Errors[Metric.FpsDifference]);
        }

        [TestCase("{ \"format\": 1, \"differences\": [], \"undetermined\": [], \"reserved\": [{ \"cases\": [\"a\"] }] }", "reserved[0]: field 'reason' is missing")]
        [TestCase("{ \"format\": 1, \"differences\": [], \"undetermined\": [], \"reserved\": [{ \"reason\": \"b\", \"cases\": [\"a\", \"a\"] }] }", "reserved[0].cases[1]: is there twice")]
        [TestCase("{ \"format\": 1, \"differences\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }], \"undetermined\": [], \"reserved\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }] }", "reserved[0].cases[0]: is there twice")]
        [TestCase("{ \"format\": 1, \"differences\": [], \"undetermined\": [], \"seen\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }], \"reserved\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }] }", "reserved[0]: has a case that was seen")]
        [TestCase("{ \"format\": 1, \"differences\": [], \"undetermined\": [], \"seen\": [{ \"cases\": [\"a\"] }] }", "seen[0]: field 'reason' is missing")]
        [TestCase("{ \"format\": 1, \"differences\": [], \"undetermined\": [], \"seen\": [{ \"reason\": \"b\", \"cases\": [\"a\", \"a\"] }] }", "seen[0].cases[1]: is there twice")]
        [TestCase("{ \"format\": 1, \"differences\": [], \"undetermined\": [], \"seen\": [{ \"reason\": \"b\", \"cases\": [\"a\"], \"set\": \"derive\" }] }", "seen[0]: unknown field 'set'")]
        [TestCase("{ \"format\": 1, \"differences\": [], \"undetermined\": [] }", "field 'released' is missing")]
        [TestCase("{ \"format\": 2, \"differences\": [], \"undetermined\": [] }", "only format 1 is supported")]
        [TestCase("{ \"format\": 1, \"differences\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }], \"undetermined\": [{ \"reason\": \"c\", \"cases\": [\"a\"] }] }", "undetermined[0].cases[0]: is there twice")]
        [TestCase("{ \"format\": 1, \"differences\": [], \"undetermined\": [{ \"cases\": [\"a\"] }] }", "undetermined[0]: field 'reason' is missing")]
        [TestCase("{ \"format\": 1, \"differences\": [{ \"cases\": [\"a\"] }], \"undetermined\": [] }", "differences[0]: field 'reason' is missing")]
        [TestCase("{ \"format\": 1, \"differences\": [{ \"reason\": \" \", \"cases\": [\"a\"] }], \"undetermined\": [] }", "differences[0].reason: has to say why")]
        [TestCase("{ \"format\": 1, \"differences\": [{ \"reason\": \"b\", \"cases\": [\"a\"], \"category\": \"swing\" }] }", "differences[0]: unknown field 'category'")]
        [TestCase("{ \"format\": 1, \"differences\": [{ \"reason\": \"b\", \"cases\": [\"a\"] }, { \"reason\": \"c\", \"cases\": [\"a\"] }], \"undetermined\": [] }", "differences[1].cases[0]: is there twice")]
        public void ReadsDifferencesStrictly(string text, string problem) => StringAssert.Contains(problem, Assert.Throws<DataSetException>(() => new Differences(text)).Message);

        [Test]
        public void DifferencesHaveToBeInTheDataSet()
        {
            _files.Add(Swing(), "a");
            var differences = new Differences("{ \"format\": 1, \"released\": [], \"differences\": [{ \"reason\": \"b\", \"cases\": [\"a\", \"gone\"] }], \"undetermined\": [] }");
            Assert.AreEqual(new[] { "gone" }, differences.Misfits(_files.Open()));
            _files.Add(Swing(), "b", "validate");
            differences = new Differences("{ \"format\": 1, \"released\": [], \"differences\": [], \"undetermined\": [], \"seen\": [{ \"reason\": \"b\", \"cases\": [\"a\", \"b\", \"gone\"] }] }");
            Assert.AreEqual(new[] { "a", "gone" }, differences.Misfits(_files.Open()));
            differences = new Differences("{ \"format\": 1, \"released\": [], \"differences\": [], \"undetermined\": [], \"reserved\": [{ \"reason\": \"b\", \"cases\": [\"a\", \"b\", \"gone\"] }] }");
            Assert.AreEqual(new[] { "a", "gone" }, differences.Misfits(_files.Open()));
            differences = new Differences("{ \"format\": 1, \"released\": [\"a\", \"b\", \"gone\"], \"differences\": [], \"undetermined\": [] }");
            Assert.AreEqual(new[] { "a", "gone" }, differences.Misfits(_files.Open()));
        }

        [Test]
        public void ADeriveCaseIsDrawn()
        {
            _files.Add(Swing(), "a");
            string html = Report.Html(Run(Fake.Sine(20, 1)).Results.ToList(), "A & B", 3);
            StringAssert.Contains("<title>A &amp; B</title>", html);
            Assert.AreEqual(2, Regex.Matches(html, "<polyline class=\"measured\"").Count);
            Assert.AreEqual(2, Regex.Matches(html, "<polyline class=\"simulated\"").Count);
            StringAssert.DoesNotContain("NaN", html);
        }

        [Test]
        public void UnsupportedCasesAreNeitherPassedNorErrors([Values("derive", "validate")] string set)
        {
            _files.Add(Swing(), "a", set);
            AcceptanceRun run = Run((Func<CaseInput, Trajectory>)(_ => throw new NotSupportedYetException(new[] { "colliders", "model" })));
            CaseResult result = run.Results.Single();
            Assert.IsTrue(result.IsUnsupported);
            Assert.IsFalse(result.Passed);
            Assert.IsFalse(result.IsError);
            StringAssert.Contains("a,swing," + set + ",required,unsupported,", Report.Csv(run.Results.ToList()));
            StringAssert.Contains("not supported yet: colliders, model", Report.Csv(run.Results.ToList()));
            StringAssert.Contains("0 of 1 passed, 0 errors, 0 known differences. 1 not supported yet.", Report.Html(run.Results.ToList(), "Title", 3));
            StringAssert.DoesNotContain("\"a\"", run.Baseline.Update(run.Data, run.Results));
        }

        [Test]
        public void CsvHasOneRowForEachCase()
        {
            System.Globalization.CultureInfo before = System.Threading.Thread.CurrentThread.CurrentCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            try
            {
                _files.Add(Swing(), "a");
                _files.Add(Swing(), "b", status: "tracked");
                string[] rows = Report.Csv(Run(Fake.Sine(30, 1)).Results.ToList()).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                Assert.AreEqual(3, rows.Length);
                StringAssert.StartsWith("id,category,set,status,result,positionMax,positionP95,", rows[0]);
                StringAssert.IsMatch(@"^a,swing,derive,required,failed,0\.\d+,", rows[1]);
                StringAssert.IsMatch(@"^b,swing,derive,tracked,differs,0\.\d+,", rows[2]);
                // The problem has a comma, so it's quoted.
                StringAssert.EndsWith(", limit 0.01\"", rows[1]);
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Test]
        public void ReportHasTheNextBaseline()
        {
            _files.Add(Swing(), "a");
            AcceptanceRun run = Run(Fake.Sine(20.1, 1));
            string folder = Path.Combine(_files.Folder, "report");
            Report.Write(folder, run, "Test");
            var baseline = new Baseline(File.ReadAllText(Path.Combine(folder, "baseline.json")));
            Assert.IsEmpty(baseline.Misfits(run.Data));
            Assert.IsTrue(Run(Fake.Sine(20.1, 1), baseline).Results.Single().Passed);
            StringAssert.Contains("worse than the baseline", Run(Fake.Sine(20.3, 1), baseline).Results.Single().Message);
        }

        [Test]
        public void TimeCasesAreComparedWithTheirGroup()
        {
            foreach (int fps in new[] { 60, 30, 144 }) _files.Add(Swing(fps, "time"), "fps" + fps, more: ", \"group\": \"swing\"");
            // Wrong by the same amount at every frame rate, then only at 30 fps.
            Assert.IsTrue(Run(Fake.Sine(21, 1)).Results.All(result => result.Passed));
            AcceptanceRun run = Run(input => Fake.Motion(input, Fake.Sine(input.DeltaTimes[0] > 0.03f ? 21 : 20, 1)));
            Assert.AreEqual(new[] { "fps30" }, run.Results.Where(result => !result.Passed).Select(result => result.Entry.Id));
            StringAssert.Contains("suspect: step length: the error depends on the frame rate", run.Results.ElementAt(1).Message);
            Assert.IsNull(run.Results.First().Errors[Metric.FpsDifference]);
        }

        [Test]
        public void ABadSimulationIsAnErrorWhateverTheStatus()
        {
            _files.Add(Swing(), "a", status: "tracked");
            AssertError("wrong number of poses", input => new Trajectory(1, 1));
            AssertError("isn't finite", input =>
            {
                Trajectory poses = Fake.Motion(input, Fake.Sine(20, 1));
                poses[0, 1].rot.value.x = float.NaN;
                return poses;
            });
            AssertError("InvalidOperationException", input => throw new InvalidOperationException());
        }

        private void AssertError(string problem, Func<CaseInput, Trajectory> solve)
        {
            CaseResult result = Run(solve).Results.Single();
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(problem, result.Message);
        }

        private static MeasuredCase Swing(int fps = 60, string category = "swing") => Fake.Case(Fake.Frames(fps), Fake.Sine(20, 1), category: category);

        private AcceptanceRun Run(Func<double, double> degrees, Baseline baseline = null, string differences = kNoDifferences) => Run(input => Fake.Motion(input, degrees), baseline, differences);

        private AcceptanceRun Run(Func<CaseInput, Trajectory> solve, Baseline baseline = null, string differences = kNoDifferences)
        {
            var run = new AcceptanceRun(_files.Open(), new Tolerances(kTolerances), baseline ?? new Baseline(kNoBaseline), new Differences(differences), new FakeSolver(solve));
            foreach (CaseEntry entry in run.Data.Cases) run.Run(entry);
            return run;
        }
    }
}
