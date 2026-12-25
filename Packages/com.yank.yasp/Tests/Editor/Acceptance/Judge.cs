using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // tolerance.json: how large each error may be, for each category.
    internal sealed class Tolerances
    {
        private const double kNoiseFactor = 3;

        private readonly Dictionary<string, Dictionary<Metric, double>> _categories = new Dictionary<string, Dictionary<Metric, double>>();

        public Tolerances(string text)
        {
            Json json = Json.Parse(text, "tolerance.json");
            if (json["format"].Int != 1) throw json["format"].Error("only format 1 is supported");
            Json categories = json["categories"];
            foreach (string name in categories.Names)
            {
                Dictionary<Metric, double> limits = Metrics.Read(categories[name]);
                if (limits.Count == 0 || limits.Values.Any(limit => limit <= 0)) throw categories[name].Error("expected limits above 0");
                _categories.Add(name, limits);
            }
            json.RejectOthers();
        }

        // The limits of one case. They are never smaller than what two recordings of the same case differ by.
        public Dictionary<Metric, double> For(string category, CaseErrors errors)
        {
            if (!_categories.TryGetValue(category, out Dictionary<Metric, double> limits)) throw new DataSetException($"tolerance.json has no category '{category}'");
            return limits.ToDictionary(limit => limit.Key, limit => Math.Max(limit.Value, kNoiseFactor * errors.Noise(limit.Key)));
        }
    }

    // baseline.json: the errors when each case last passed. Has only error numbers, so validate cases can be in it.
    internal sealed class Baseline
    {
        private struct Entry
        {
            // Of the data set that the case passed with. New cases raise the revision, so older entries still count.
            public int DataRevision;
            public Dictionary<Metric, double> Errors;
        }

        private const double kGrowth = 1.1;
        // Below this part of the limit an error may change freely. Without it, rounding would fail a case that fits almost exactly.
        private const double kIgnored = 0.05;

        private readonly Dictionary<string, Entry> _cases = new Dictionary<string, Entry>();

        public Baseline(string text)
        {
            Json json = Json.Parse(text, "baseline.json");
            if (json["format"].Int != 1) throw json["format"].Error("only format 1 is supported");
            Json cases = json["cases"];
            foreach (string id in cases.Names) _cases.Add(id, new Entry { DataRevision = cases[id]["dataRevision"].Int, Errors = Metrics.Read(cases[id]) });
            json.RejectOthers();
        }

        // Entries that can't belong to this data set: the case is gone, or it passed with a newer revision.
        public IEnumerable<string> Misfits(DataSet data) =>
            _cases.Where(pair => pair.Value.DataRevision > data.Revision || data.Cases.All(entry => entry.Id != pair.Key)).Select(pair => pair.Key);

        // The most this error may be without counting as worse. Null when the case has no baseline for it.
        public double? Limit(string id, Metric metric, double tolerance) =>
            _cases.TryGetValue(id, out Entry entry) && entry.Errors.TryGetValue(metric, out double error)
                ? Math.Max(Math.Abs(error) * kGrowth, tolerance * kIgnored)
                : (double?)null;

        // A new baseline.json with the cases that passed. The others keep what they had, unless they are gone.
        public string Update(DataSet data, IEnumerable<CaseResult> results)
        {
            List<string> misfits = Misfits(data).ToList();
            var cases = new SortedDictionary<string, Entry>(_cases.Where(pair => !misfits.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value), StringComparer.Ordinal);
            foreach (CaseResult result in results.Where(result => result.Passed)) cases[result.Entry.Id] = new Entry { DataRevision = data.Revision, Errors = result.Errors.Values };

            // One line for each case, so that a commit shows which ones changed.
            IEnumerable<string> lines = cases.Select(pair =>
            {
                IEnumerable<string> errors = pair.Value.Errors.OrderBy(error => error.Key).Select(error => $"\"{error.Key.Name()}\": {error.Value.ToString("G6", CultureInfo.InvariantCulture)}");
                return $"    {Json.Quote(pair.Key)}: {{ {string.Join(", ", errors.Prepend("\"dataRevision\": " + pair.Value.DataRevision.ToString(CultureInfo.InvariantCulture)))} }}";
            });
            return "{\n  \"format\": 1,\n  \"cases\": {\n" + string.Join(",\n", lines) + "\n  }\n}\n";
        }
    }

    internal static class Judge
    {
        // What is wrong, one line each. Only error numbers.
        public static List<string> FindProblems(CaseEntry entry, CaseErrors errors, Tolerances tolerances, Baseline baseline)
        {
            var problems = new List<string>();
            int compared = 0;
            foreach (var limit in tolerances.For(entry.Category, errors).OrderBy(limit => limit.Key))
            {
                string name = limit.Key.Name();
                if (!(errors[limit.Key] is double error))
                {
                    if (!errors.NotApplicable.Contains(limit.Key)) problems.Add($"{name} isn't measured yet");
                    continue;
                }
                compared++;
                double? worse = baseline.Limit(entry.Id, limit.Key, limit.Value);
                // Written so that NaN is a problem too.
                if (!(Math.Abs(error) <= limit.Value)) problems.Add($"{name} {Format(error)}, limit {Format(limit.Value)}");
                else if (worse.HasValue && !(Math.Abs(error) <= worse.Value)) problems.Add($"{name} {Format(error)}, worse than the baseline: limit {Format(worse.Value)}");
            }
            if (compared == 0) problems.Add("nothing to compare");
            return problems;
        }

        // Where to look first when a case fails, or null.
        public static string Suspect(string category, CaseErrors errors, Tolerances tolerances)
        {
            Dictionary<Metric, double> limits = tolerances.For(category, errors);
            bool Over(Metric metric) => limits.TryGetValue(metric, out double limit) && Math.Abs(errors[metric] ?? 0) > limit;

            if (Over(Metric.FpsDifference)) return "step length: the error depends on the frame rate";
            if (Over(Metric.PositionRms) && errors[Metric.AlignedRms] <= limits[Metric.PositionRms]) return "step length, interpolation or execution order, not the formula";
            bool position = Over(Metric.PositionMax) || Over(Metric.PositionP95) || Over(Metric.PositionRms);
            if (!position && (Over(Metric.RotationMax) || Over(Metric.RestRotation))) return "twist or rest rotation";
            if (errors.Grows) return "the animated pose is mixed up with the simulated one, or time drifts";

            if (!limits.TryGetValue(Metric.RestPosition, out double restLimit)) limits.TryGetValue(Metric.PositionRms, out restLimit);
            if (restLimit <= 0 || !(errors[Metric.RestPosition] is double rest)) return null;
            bool swing = Over(Metric.Period) || Over(Metric.Decay);
            if (rest > restLimit) return swing ? null : "gravity or balance";
            // Not for the largest error alone: that can be a single frame, or a collider.
            return swing || Over(Metric.PositionP95) || Over(Metric.PositionRms) ? "drag or inertia" : null;
        }

        public static string Format(double value) => value.ToString("G4", CultureInfo.InvariantCulture);
    }
}
