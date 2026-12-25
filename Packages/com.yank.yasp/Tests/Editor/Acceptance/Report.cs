using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Unity.Mathematics;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // summary.csv, report.html and a new baseline.json. A validate case only shows error numbers: its CaseResult has no motion.
    internal static class Report
    {
        private const int kPlotWidth = 420;
        private const int kPlotHeight = 120;
        private const int kMaxPoints = 400;

        public static void Write(string folder, AcceptanceRun run, string title)
        {
            Directory.CreateDirectory(folder);
            List<CaseResult> results = run.Results.ToList();
            File.WriteAllText(Path.Combine(folder, "summary.csv"), Csv(results), new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(folder, "report.html"), Html(results, title, run.Data.Revision));
            File.WriteAllText(Path.Combine(folder, "baseline.json"), run.Baseline.Update(run.Data, results));
        }

        public static string Csv(IReadOnlyList<CaseResult> results)
        {
            var text = new StringBuilder();
            AddRow(new[] { "id", "category", "set", "status", "result" }.Concat(Metrics.All.Select(metric => metric.Name())).Append("problems"));
            foreach (CaseResult result in results)
                AddRow(Cells(result).Concat(Metrics.All.Select(metric => Number(result, metric))).Append(string.Join("; ", result.Problems)));
            return text.ToString();

            void AddRow(IEnumerable<string> cells) => text.Append(string.Join(",", cells.Select(Quote))).Append("\r\n");
            string Quote(string cell) => cell.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? cell : "\"" + cell.Replace("\"", "\"\"") + "\"";
        }

        public static string Html(IReadOnlyList<CaseResult> results, string title, int dataRevision)
        {
            // Leave out columns that no case has.
            List<Metric> metrics = Metrics.All.Where(metric => results.Any(result => result.Errors?[metric] != null)).ToList();
            List<CaseResult> unseen = results.Where(result => result.Entry.Set == CaseSet.Validate && result.Seen == null && !result.IsLeftOut).ToList();
            var page = new StringBuilder();
            page.Append("<!DOCTYPE html><html lang=\"en\"><meta charset=\"utf-8\"><title>").Append(Escape(title)).Append("</title><style>").Append(kStyle).Append("</style>");
            page.Append("<h1>").Append(Escape(title)).Append("</h1><p>");
            page.Append($"{results.Count(result => result.Passed)} of {results.Count} passed, {results.Count(result => result.IsError)} errors, {results.Count(IsKnown)} known differences. {results.Count(result => result.IsUnsupported)} not supported yet. {results.Count(IsDeliberate)} deliberate differences. {results.Count(IsUndetermined)} undetermined. {results.Count(result => result.IsLeftOut)} reserved, not run. {unseen.Count(result => result.Passed)} of {unseen.Count} unseen validate cases passed. Data set revision {dataRevision.ToString(CultureInfo.InvariantCulture)}.</p>");
            if (results.Any(result => result.Case != null)) page.Append("<p class=\"legend\"><span class=\"measured\"></span>Measured <span class=\"simulated\"></span>Simulated</p>");

            AddTable(results.Where(result => !IsDeliberate(result) && !IsUndetermined(result) && result.Seen == null && result.Reserved == null));
            AddGroups("Reserved", results.Where(result => result.Reserved != null).GroupBy(result => result.Reserved));
            AddGroups("Seen", results.Where(result => !IsDeliberate(result) && !IsUndetermined(result) && result.Seen != null).GroupBy(result => result.Seen));
            AddGroups("Deliberate differences", results.Where(IsDeliberate).GroupBy(result => result.Difference));
            AddGroups("Undetermined", results.Where(IsUndetermined).GroupBy(result => result.Undetermined));

            foreach (CaseResult result in results.Where(result => result.Problems.Count > 0 || result.Case != null).OrderBy(Order))
            {
                page.Append("<section><h2>").Append(Escape(result.Entry.Id)).Append("</h2>");
                if (result.Problems.Count > 0) page.Append("<pre>").Append(Escape(result.Explanation)).Append("</pre>");
                if (result.Entry.Set == CaseSet.Derive && result.Entry.Reason != null) page.Append("<p>").Append(Escape(result.Entry.Reason)).Append("</p>");
                if (result.Case != null) AddPlots(page, result);
                page.Append("</section>");
            }
            return page.Append("</html>\n").ToString();

            int Order(CaseResult result) => result.IsError ? 0 : result.Passed ? 2 : 1;

            void AddGroups(string name, IEnumerable<IGrouping<string, CaseResult>> groups)
            {
                foreach (IGrouping<string, CaseResult> group in groups)
                {
                    page.Append("<h2>").Append(name).Append(", ").Append(group.Count()).Append(" cases</h2><p>").Append(Escape(group.Key)).Append("</p>");
                    AddTable(group);
                }
            }

            void AddTable(IEnumerable<CaseResult> rows)
            {
                page.Append("<div class=\"wide\"><table><thead><tr><th>id<th>category<th>set<th>status<th>result");
                foreach (Metric metric in metrics) page.Append("<th>").Append(metric.Name());
                page.Append("</thead><tbody>");
                foreach (CaseResult result in rows.OrderBy(Order))
                {
                    page.Append("<tr>");
                    foreach (string cell in Cells(result)) page.Append("<td>").Append(Escape(cell));
                    foreach (Metric metric in metrics) page.Append("<td class=\"number\">").Append(Number(result, metric));
                }
                page.Append("</table></div>");
            }
        }

        private static IEnumerable<string> Cells(CaseResult result) => new[]
        {
            result.Entry.Id, result.Entry.Category, Lower(result.Entry.Set) + (result.Seen == null ? "" : "-seen"), Lower(result.Entry.Status),
            result.IsLeftOut ? "reserved" : result.Passed ? "passed" : result.IsUnsupported ? "unsupported" : IsDeliberate(result) ? "deliberate" : IsUndetermined(result) ? "undetermined" : result.IsError ? "failed" : IsKnown(result) ? "known" : "differs"
        };

        private static bool IsDeliberate(CaseResult result) => result.Difference != null;

        private static bool IsUndetermined(CaseResult result) => result.Undetermined != null;

        private static bool IsKnown(CaseResult result) => !result.IsLeftOut && !result.IsError && !result.IsUnsupported && !IsDeliberate(result) && !IsUndetermined(result) && result.Entry.Status == CaseStatus.Known;

        private static string Lower(Enum value) => value.ToString().ToLowerInvariant();

        private static string Number(CaseResult result, Metric metric) => result.Errors?[metric] is double error ? Judge.Format(error) : "";

        private static string Escape(string text) => WebUtility.HtmlEncode(text);

        // The tip of the first chain, or the worst bone outside of chains.
        private static void AddPlots(StringBuilder page, CaseResult result)
        {
            Comparison comparison = result.Comparison;
            int tip = comparison.Skeleton.Chains.Where(chain => chain.Tip >= 0).Select(chain => chain.Tip).DefaultIfEmpty(comparison.WorstBone).First();
            CaseInput input = result.Case.Input;
            int from = result.Case.CompareFrom, count = input.Frames - from;
            // Keep both ends when leaving out frames.
            int points = math.min(count, kMaxPoints);
            int[] frames = Enumerable.Range(0, points).Select(i => from + (points > 1 ? (int)((long)i * (count - 1) / (points - 1)) : 0)).ToArray();
            double[] times = input.Times();
            float3[] measured = frames.Select(frame => result.Case.Measured[frame, tip].pos).ToArray(), simulated = frames.Select(frame => result.Simulated[frame, tip].pos).ToArray();

            // Seen from the side where the measured motion is the largest.
            float3 center = measured[0];
            float3 across = Farthest(measured.Select(point => point - center), math.right());
            float3 up = Farthest(measured.Select(point => point - center - across * math.dot(point - center, across)), Skeleton.Across(across));
            double2 Path(float3 point) => new double2(math.dot(point - center, across), math.dot(point - center, up)) * 1000;

            string bone = Escape(input.Nodes[input.ObservedNodes[tip]].Name);
            page.Append("<div class=\"plots\">");
            AddPlot(page, $"{bone}, mm over s", kPlotWidth, false, frames.Select((frame, i) => new double2(times[frame], Path(measured[i]).x)).ToArray(), frames.Select((frame, i) => new double2(times[frame], Path(simulated[i]).x)).ToArray());
            AddPlot(page, $"{bone}, path in mm", kPlotHeight * 3 / 2, true, measured.Select(Path).ToArray(), simulated.Select(Path).ToArray());
            page.Append("</div>");
        }

        private static float3 Farthest(IEnumerable<float3> points, float3 fallback)
        {
            float3 farthest = 0;
            foreach (float3 point in points)
                if (math.lengthsq(point) > math.lengthsq(farthest)) farthest = point;
            return math.lengthsq(farthest) > 1e-12f ? math.normalize(farthest) : fallback;
        }

        private static void AddPlot(StringBuilder page, string name, int width, bool sameScale, double2[] measured, double2[] simulated)
        {
            double2 min = measured.Concat(simulated).Aggregate((a, b) => math.min(a, b)), max = measured.Concat(simulated).Aggregate((a, b) => math.max(a, b));
            var size = new double2(width, kPlotHeight);
            double2 scale = size / math.max(max - min, 1e-3);
            if (sameScale)
            {
                scale = math.cmin(scale);
                min = (min + max - size / scale) / 2;
                max = min + size / scale;
            }
            string Points(double2[] points) => string.Join(" ", points.Select(point => Coordinate((point.x - min.x) * scale.x) + "," + Coordinate(kPlotHeight - (point.y - min.y) * scale.y)));

            page.Append($"<figure><figcaption>{name}</figcaption><div class=\"plot\"><div class=\"scale\"><span>{Judge.Format(max.y)}</span><span>{Judge.Format(min.y)}</span></div>");
            page.Append($"<svg width=\"{width}\" height=\"{kPlotHeight}\" viewBox=\"0 0 {width} {kPlotHeight}\"><polyline class=\"measured\" points=\"{Points(measured)}\"/><polyline class=\"simulated\" points=\"{Points(simulated)}\"/></svg>");
            page.Append($"<div></div><div class=\"ends\"><span>{Judge.Format(min.x)}</span><span>{Judge.Format(max.x)}</span></div></div></figure>");
        }

        private static string Coordinate(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

        private const string kStyle = @"
:root { color-scheme: light dark; --back: #ffffff; --text: #191919; --quiet: #666666; --line: #e3e3e3; --measured: #257de0; --simulated: #f47230; }
@media (prefers-color-scheme: dark) { :root { --back: #191919; --text: #efefef; --quiet: #9c9c9c; --line: #383838; --measured: #338ced; --simulated: #e76624; } }
body { margin: 24px; background: var(--back); color: var(--text); font: 13px/1.5 system-ui, sans-serif; }
h1 { font-size: 20px; } h2 { font-size: 14px; margin: 0 0 4px; }
section { border-top: 1px solid var(--line); padding: 16px 0; }
.wide { overflow-x: auto; margin-bottom: 24px; }
table { border-collapse: collapse; } th, td { padding: 2px 10px 2px 0; text-align: left; white-space: nowrap; border-bottom: 1px solid var(--line); }
th { color: var(--quiet); font-weight: normal; } .number { font-variant-numeric: tabular-nums; }
pre { white-space: pre-wrap; margin: 4px 0; }
.plots { display: flex; flex-wrap: wrap; gap: 24px; align-items: center; }
figure { margin: 8px 0; } figcaption, .scale, .ends { color: var(--quiet); font-size: 11px; }
.plot { display: grid; grid-template-columns: auto auto; gap: 2px 6px; }
.scale { display: flex; flex-direction: column; justify-content: space-between; text-align: right; } .ends { display: flex; justify-content: space-between; }
svg { border: 1px solid var(--line); overflow: visible; }
polyline { fill: none; stroke-width: 2; stroke-linejoin: round; stroke-linecap: round; }
polyline.measured { stroke: var(--measured); } polyline.simulated { stroke: var(--simulated); stroke-width: 1.5; }
.legend span { display: inline-block; width: 16px; height: 2px; margin: 0 6px 0 12px; vertical-align: middle; } .legend span:first-child { margin-left: 0; }
.legend .measured { background: var(--measured); } .legend .simulated { background: var(--simulated); }
";
    }
}
