using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Burst;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // Simulates every case of the data set and compares it with the measurement. The report goes to TestResults, next to the data set.
    public class AcceptanceTests
    {
        // Anything in it runs the reserved validate cases too, see differences.json.
        private const string kReservedVariable = "YASP_RESERVED";

        private AcceptanceRun _run;
        private bool _hasSolver;
        private BurstSwitch _burst;
        private string _mode;

        [OneTimeSetUp]
        public void Open()
        {
            string folder = DataSetFolder(out string reason);
            if (folder == null) Assert.Ignore(reason);
            ICaseSolver solver = CaseSolver.Create();
            _hasSolver = solver != null;
            if (solver is SimulationSolver simulation) simulation.UseJobs = true;
            _burst = new BurstSwitch(BurstCompiler.IsEnabled ? RunMode.JobsWithBurst : RunMode.JobsWithoutBurst);
            _mode = BurstCompiler.IsEnabled ? "with Burst" : "without Burst";
            _run = new AcceptanceRun(new DataSet(folder), new Tolerances(ReadOurs("tolerance.json")), new Baseline(ReadOurs("baseline.json")),
                new Differences(ReadOurs("differences.json")), solver) { RunReserved = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(kReservedVariable)) };
        }

        [OneTimeTearDown]
        public void WriteReport()
        {
            _burst?.Dispose();
            if (_run == null || !_run.Results.Any()) return;
            string folder = ResultsFolder($"acceptance-{DateTime.Now:yyyyMMdd-HHmmss}-{Application.unityVersion}-{_mode.Replace(' ', '-')}");
            Report.Write(folder, _run, $"YASP acceptance, Unity {Application.unityVersion} {_mode}");
            TestContext.Progress.WriteLine("Report: " + folder);
        }

        [TestCaseSource(nameof(Cases))]
        public void Case(string id)
        {
            CaseEntry entry = _run.Data.Find(id);
            if (!_hasSolver && !_run.LeavesOut(entry))
            {
                _run.Data.Load(entry);
                Assert.Ignore("Read, but nothing can simulate it yet.");
            }
            CaseResult result = _run.Run(entry);
            if (result.IsLeftOut) Assert.Ignore("Reserved, not run: " + result.Reserved);
            if (result.IsUnsupported) Assert.Ignore(result.Message);
            if (result.IsError) Assert.Fail(result.Message);
            // Skipped, so that they aren't counted as passed.
            if (result.Difference != null) Assert.Ignore($"Deliberate difference: {result.Difference}\n{result.Message}");
            if (result.Undetermined != null) Assert.Ignore($"Undetermined: {result.Undetermined}\n{result.Message}");
            if (entry.Status == CaseStatus.Known) Assert.Ignore("Known difference\n" + result.Message);
            TestContext.WriteLine(result.Message);
        }

        [Test]
        public void IndexListsEveryCase() => Assert.IsEmpty(_run.Data.UnlistedFolders());

        // Otherwise a case could be dropped to make everything pass.
        [Test]
        public void BaselineFitsTheDataSet() =>
            Assert.IsEmpty(_run.Baseline.Misfits(_run.Data), "Cases in baseline.json that are gone from the data set, or passed with a newer revision of it.");

        [Test]
        public void DifferencesAreInTheDataSet() => Assert.IsEmpty(_run.Differences.Misfits(_run.Data), "Cases in differences.json that are gone from the data set, or seen, reserved and released ones that aren't validate cases.");

        // With the list as it is: what is recorded next doesn't run before somebody has decided what it is for.
        [Test]
        public void TheNextValidateCasesAreReserved()
        {
            foreach (IGrouping<string, CaseEntry> category in _run.Data.Cases.GroupBy(entry => entry.Id.Substring(0, entry.Id.LastIndexOf('-') + 1)))
            {
                int last = category.Where(entry => entry.Set == CaseSet.Validate).Max(entry => int.Parse(entry.Id.Substring(category.Key.Length)));
                foreach (int number in new[] { last + 1, last + 1000 })
                {
                    var next = new CaseEntry { Id = category.Key + number, Category = category.First().Category, Set = CaseSet.Validate };
                    Assert.IsNotNull(_run.Differences.ReservedReasonFor(next), next.Id);
                }
            }
        }

        // Runs while the tests are listed, so it must not throw. Open repeats the problem where it can be shown.
        private static IEnumerable<TestCaseData> Cases()
        {
            DataSet data = null;
            string folder = DataSetFolder(out string reason);
            try
            {
                if (folder != null) data = new DataSet(folder);
            }
            catch (Exception exception)
            {
                reason = exception.Message;
            }
            if (data == null) return new[] { new TestCaseData("").SetName("NoDataSet").SetDescription(reason) };
            return data.Cases.Select(entry => new TestCaseData(entry.Id).SetName(entry.Id).SetCategory(entry.Category)).ToList();
        }

        internal static string DataSetFolder(out string reason) => DataSet.Find(Environment.GetEnvironmentVariable(DataSet.EnvironmentVariable), PackageRoot, out reason);

        // Next to the data set, as Unity 7 tests a copy of the package in another folder.
        internal static string ResultsFolder(string name) =>
            Path.GetFullPath(Path.Combine(DataSetFolder(out _) ?? Path.Combine(PackageRoot, "../../../data"), "../TestResults", name));

        private static string ReadOurs(string name) => File.ReadAllText(Path.Combine(PackageRoot, "Tests/Editor/Acceptance", name));

        private static string PackageRoot =>
            Path.GetFullPath(UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(AcceptanceTests).Assembly).resolvedPath);
    }
}
