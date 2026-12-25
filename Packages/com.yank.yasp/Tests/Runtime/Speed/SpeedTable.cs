using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.TestTools.Constraints;

namespace YanK.Yasp.Tests.Speed
{
    // What was measured for one line of the table. Whatever wasn't stays empty.
    public sealed class SpeedRow
    {
        public string What;
        public string Burst = "";

        // Set before anything was measured, for SpeedCharacter. Only to compare with: no test fails because something is slow.
        public string Goal = "";

        // On the clock, for the whole call.
        public Samples Total;

        // Total without waiting for jobs.
        public Samples Main;
        public Samples Wait;

        // All jobs together, when there is only one thread for them. With the time it takes to schedule them: without workers, Unity
        // already runs them then, and not only when something waits for them.
        public Samples Jobs;

        // Parts of Main, see FrameMarkers.
        public Samples Check;
        public Samples Rebuild;
        public Samples Prepare;
        public Samples Schedule;

        public bool? Garbage;

        // See CpuLoad.
        public double OtherPrograms = double.NaN;
    }

    // Collects what all speed tests of a run have measured in <version>-<mode>.speed.txt, next to the results.
    public static class SpeedTable
    {
        // Of the processor. With more than this for other programs, the numbers say more about them.
        private const double kTooBusy = 0.1;

        private const string kLayout = "{0,-44} {1,-5} {2,6}  {3,-17} {4,-17} {5,-17} {6,-17} {7,-17} {8,-17} {9,-17} {10,-17} {11,-14} {12,-7} {13,6}  {14}";

        private static readonly string kHeader = Line(
            "", "Burst", "times", "total", "main", "wait", "jobs", "check", "rebuild", "prepare", "schedule", "goal", "garbage", "others", "");

        // Speed tests take minutes and need a computer that has nothing else to do.
        public static void SkipUnlessWanted()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("YASP_TIMING")))
                Assert.Ignore("Measures time. Set the environment variable YASP_TIMING to 1 to run it, when the computer has nothing else to do.");
        }

        // Not with Is.Not: ApplyTo would leave out the Not.
        public static bool CreatesGarbage(TestDelegate code) => new AllocatingGCMemoryConstraint().ApplyTo(code).IsSuccess;

        public static void Add(SpeedRow row)
        {
            string line = Format(row);
            Debug.Log(kHeader + "\n" + line);
            string progress = Environment.GetEnvironmentVariable("YASP_TEST_PROGRESS");
            if (string.IsNullOrEmpty(progress)) return;
            string file = progress.Replace(".progress.txt", "") + ".speed.txt";
            File.AppendAllText(file, (File.Exists(file) ? "" : Introduction) + line + "\n");
        }

        internal static string Format(SpeedRow row) => Line(
            row.What, row.Burst, row.Total.Count.ToString(), Text(row.Total), Text(row.Main), Text(row.Wait), Text(row.Jobs), Text(row.Check),
            Text(row.Rebuild), Text(row.Prepare), Text(row.Schedule), row.Goal, row.Garbage.HasValue ? row.Garbage.Value ? "YES" : "no" : "",
            double.IsNaN(row.OtherPrograms) ? "?" : FormattableString.Invariant($"{100.0 * row.OtherPrograms:F0}%"),
            row.OtherPrograms <= kTooBusy ? "" : "UNRELIABLE");

        private static string Introduction => string.Join("\n",
            $"{SystemInfo.processorType.Trim()}, {SystemInfo.processorCount} threads, {JobsUtility.JobWorkerMaximumCount} workers, Unity {Application.unityVersion}, {DateTime.Now:yyyy-MM-dd HH:mm}",
            "Milliseconds, median / 95th percentile. In the editor, which checks more than a build does on the main thread.",
            "total = main + wait. jobs: schedule + wait with all of them on one thread. check, rebuild, prepare and schedule are parts of main.",
            $"others: how much of the processor other programs used. Above {100.0 * kTooBusy:F0}% or unknown, the line is UNRELIABLE.",
            SpeedCharacter.Summary,
            "",
            kHeader) + "\n";

        private static string Line(params string[] columns) => string.Format(kLayout, columns.Cast<object>().ToArray()).TrimEnd();

        private static string Text(Samples samples) =>
            samples == null || samples.Count == 0 ? "" : FormattableString.Invariant($"{samples.Median:F3} / {samples.P95:F3}");
    }
}
