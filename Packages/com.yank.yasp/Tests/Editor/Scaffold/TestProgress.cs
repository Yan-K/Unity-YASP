using System;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework.Interfaces;
using UnityEngine.TestRunner;
using YanK.Yasp.Editor.Tests;

[assembly: TestRunCallback(typeof(TestProgress))]

namespace YanK.Yasp.Editor.Tests
{
    // Writes down every test as it starts and ends. Unity only saves the results after the last one, so nothing else tells which
    // test a run was at when it had to be stopped. The environment variable YASP_TEST_PROGRESS names the file.
    public sealed class TestProgress : ITestRunCallback
    {
        private readonly string _file = Environment.GetEnvironmentVariable("YASP_TEST_PROGRESS");

        public void RunStarted(ITest testsToRun)
        {
        }

        public void RunFinished(ITestResult testResults)
        {
        }

        public void TestStarted(ITest test)
        {
            if (!test.IsSuite) Write("Started", test.FullName);
        }

        public void TestFinished(ITestResult result)
        {
            if (result.Test.IsSuite) return;
            Write(result.ResultState.Status.ToString(), result.Test.FullName, result.Duration.ToString("F3", CultureInfo.InvariantCulture), result.Message);
        }

        // Opened again for each line, as it has to be complete at any time.
        private void Write(params string[] columns)
        {
            if (string.IsNullOrEmpty(_file)) return;
            for (int i = 0; i < columns.Length; i++) columns[i] = columns[i]?.Replace("\r", "").Replace('\n', '|').Replace('\t', ' ');
            byte[] line = Encoding.UTF8.GetBytes(string.Join("\t", columns) + "\n");
            using var stream = new FileStream(_file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            stream.Write(line, 0, line.Length);
        }
    }
}
