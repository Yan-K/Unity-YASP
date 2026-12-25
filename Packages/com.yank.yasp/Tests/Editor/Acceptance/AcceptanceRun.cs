using System;
using System.Collections.Generic;
using System.Linq;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    internal sealed class CaseResult
    {
        public CaseEntry Entry;
        // Null when the case couldn't be read or simulated.
        public CaseErrors Errors;
        public List<string> Problems = new List<string>();
        // It uses something that the simulation can't do yet, so there is nothing to compare.
        public bool IsUnsupported;
        // Why the simulation isn't meant to match. Only for a case that really is different.
        public string Difference;
        // Why nobody can say what the right result is.
        public string Undetermined;
        // Why passing it doesn't show that the rules hold for other cases.
        public string Seen;
        // Why it's kept for one last check.
        public string Reserved;
        // It's reserved and nobody asked for it, so it wasn't even read.
        public bool IsLeftOut;
        // These stay null for a validate case, so that nothing that shows a result can show its motion or parameters.
        public string Details;
        public MeasuredCase Case;
        public Trajectory Simulated;
        public Comparison Comparison;

        // A known difference never passes, even with small errors: its recordings may not agree with each other.
        public bool Passed => Problems.Count == 0 && Entry.Status != CaseStatus.Known && !IsLeftOut && Difference == null && Undetermined == null;

        // A case that can't be compared at all is always an error, whatever its status.
        public bool IsError => Problems.Count > 0 && !IsUnsupported && Difference == null && Undetermined == null && (Entry.Status == CaseStatus.Required || Errors == null);

        public string Explanation => string.Join("\n", Details == null ? Problems : Problems.Append(Details));

        // For the Test Runner, which has no table with the errors.
        public string Message => Explanation + "\n" + (Errors == null ? "" : string.Join("  ", Errors.Values.OrderBy(error => error.Key).Select(error => error.Key.Name() + " " + Judge.Format(error.Value))));
    }

    // Runs cases and keeps the results for the report.
    internal sealed class AcceptanceRun
    {
        public readonly DataSet Data;
        public readonly Baseline Baseline;
        public readonly Differences Differences;
        // Only for the one last check of finished rules.
        public bool RunReserved;
        private readonly Tolerances _tolerances;
        private readonly ICaseSolver _solver;
        private readonly Dictionary<string, CaseResult> _results = new Dictionary<string, CaseResult>();

        public AcceptanceRun(DataSet data, Tolerances tolerances, Baseline baseline, Differences differences, ICaseSolver solver)
        {
            Data = data;
            Baseline = baseline;
            Differences = differences;
            _tolerances = tolerances;
            _solver = solver;
        }

        // In the order of index.json.
        public IEnumerable<CaseResult> Results => Data.Cases.Where(entry => _results.ContainsKey(entry.Id)).Select(entry => _results[entry.Id]);

        public bool LeavesOut(CaseEntry entry) => !RunReserved && Differences.ReservedReasonFor(entry) != null;

        public CaseResult Run(CaseEntry entry)
        {
            var result = new CaseResult { Entry = entry, Seen = Differences.SeenReasonFor(entry.Id), Reserved = Differences.ReservedReasonFor(entry), IsLeftOut = LeavesOut(entry) };
            _results[entry.Id] = result;
            if (result.IsLeftOut) return result;
            try
            {
                Comparison comparison = Compare(entry, out MeasuredCase measured, out Trajectory simulated);
                CaseEntry reference = entry.Group == null ? entry : Data.Cases.First(other => other.Group == entry.Group && !LeavesOut(other));
                if (reference != entry) comparison.MeasureFpsDifference(Compare(reference, out _, out _));
                result.Problems = Judge.FindProblems(entry, comparison.Errors, _tolerances, Baseline);
                result.Errors = comparison.Errors;
                string difference = Differences.ReasonFor(entry.Id);
                if (difference != null && !Differences.IsDifferent(result.Errors, result.Problems)) result.Problems.Add("is in differences.json, but isn't different");
                else result.Difference = difference;
                JudgeUndetermined(result, measured, simulated);
                JudgeParts(result, measured, simulated);
                if (entry.Set == CaseSet.Derive)
                {
                    result.Case = measured;
                    result.Simulated = simulated;
                    result.Comparison = comparison;
                    if (result.Problems.Count > 0) result.Details = Describe(result);
                }
            }
            catch (DataSetException exception)
            {
                // These never contain values.
                result.Problems.Add(exception.Message);
            }
            catch (NotSupportedYetException exception)
            {
                result.IsUnsupported = true;
                result.Problems.Add(exception.Message);
            }
            catch (Exception exception)
            {
                result.Problems.Add($"{exception.GetType().Name} in the simulation or the comparison");
                // The message could name a parameter.
                if (entry.Set == CaseSet.Derive) result.Details = exception.ToString();
            }
            return result;
        }

        // Leaves a case with an error in the frames that can be judged as an error.
        private void JudgeUndetermined(CaseResult result, MeasuredCase measured, Trajectory simulated)
        {
            Differences.Undetermined undetermined = Differences.FindUndetermined(result.Entry.Id);
            if (undetermined == null) return;
            if (undetermined.LastFrame is int last)
            {
                List<string> problems = Judge.FindProblems(result.Entry, new Comparison(measured.After(last), simulated).Errors, _tolerances, Baseline);
                if (problems.Count > 0)
                {
                    result.Problems = problems.Select(problem => $"after frame {last}: {problem}").ToList();
                    return;
                }
            }
            result.Undetermined = undetermined.Reason;
        }

        // The same for a case where only some frames are a deliberate difference or undetermined.
        private void JudgeParts(CaseResult result, MeasuredCase measured, Trajectory simulated)
        {
            IReadOnlyList<Differences.Part> parts = Differences.FindParts(result.Entry.Id);
            if (parts.Count == 0) return;
            Trajectory others = simulated, deliberate = measured.Measured;
            foreach (Differences.Part part in parts)
            {
                others = others.With(measured.Measured, part.First, part.Last);
                if (part.IsDifference) deliberate = deliberate.With(simulated, part.First, part.Last);
            }
            List<string> problems = Judge.FindProblems(result.Entry, new Comparison(measured, others).Errors, _tolerances, Baseline);
            if (problems.Count > 0)
            {
                string frames = string.Join(", ", parts.OrderBy(part => part.First).Select(part => $"{part.First} to {part.Last}"));
                result.Problems = problems.Select(problem => $"without frames {frames}: {problem}").ToList();
                return;
            }

            Differences.Part difference = parts.FirstOrDefault(part => part.IsDifference);
            if (difference == null)
            {
                result.Undetermined = parts[0].Reason;
                return;
            }
            CaseErrors errors = new Comparison(measured, deliberate).Errors;
            if (Differences.IsDifferent(errors, Judge.FindProblems(result.Entry, errors, _tolerances, Baseline))) result.Difference = difference.Reason;
            else result.Problems = new List<string> { "has frames in differences.json that aren't different" };
        }

        private Comparison Compare(CaseEntry entry, out MeasuredCase measured, out Trajectory simulated)
        {
            measured = Data.Load(entry);
            simulated = _solver.Solve(measured.Input);
            if (simulated.Frames != measured.Measured.Frames || simulated.Bones != measured.Measured.Bones) throw new DataSetException("the simulation returned the wrong number of poses");
            if (!simulated.IsFinite) throw new DataSetException("the simulation returned a pose that isn't finite");
            return new Comparison(measured, simulated);
        }

        private string Describe(CaseResult result)
        {
            CaseInput input = result.Case.Input;
            Comparison comparison = result.Comparison;
            string bone = input.Nodes[input.ObservedNodes[comparison.WorstBone]].Name;
            string text = $"worst: {bone}, frame {comparison.WorstFrame}, {Judge.Format(input.Times()[comparison.WorstFrame])} s";
            string suspect = Judge.Suspect(result.Entry.Category, comparison.Errors, _tolerances);
            return suspect == null ? text : text + "\nsuspect: " + suspect;
        }
    }
}
