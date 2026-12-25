using System;
using System.Collections.Generic;
using System.Linq;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // differences.json: single cases that aren't treated like the others, and why.
    internal sealed class Differences
    {
        // Of the length of the chain, and in degrees. Rounding alone can move a bone by 0.0015 and turn it by 0.08 degrees, when it
        // snaps to its rest pose one frame earlier or later. A difference doesn't have to be in both: the last bone can turn while
        // every bone stays where it was measured.
        private const double kSmallest = 0.005;
        private const double kSmallestAngle = 0.5;

        // "differences": the simulation isn't meant to do what was measured, so they neither pass nor fail. Only for cases that really
        // are different because of that decision. Others have to be taken out again.
        //
        // Both of these two can also have "frames" instead of cases: for each case the first and last frame of every part of it that this
        // is about. The rest of the case is judged like any other. Only for something that doesn't depend on the frame before, as everything
        // after it would be wrong otherwise.
        private readonly Dictionary<string, string> _reasons = new Dictionary<string, string>(StringComparer.Ordinal);

        // "undetermined": rounding decides what happens, so nobody can say which result is the right one. They neither pass nor fail.
        // Only for cases where the behaviour spec says so. They may match by chance, so nothing checks that they are different.
        private readonly Dictionary<string, Undetermined> _undetermined = new Dictionary<string, Undetermined>(StringComparer.Ordinal);

        // "seen": validate cases that the rules were corrected for, or that the last check has already run. They are judged like the
        // others, but passing them no longer shows that the rules hold for other cases too. They can be in one of the other two as well.
        private readonly Dictionary<string, string> _seen = new Dictionary<string, string>(StringComparer.Ordinal);

        // "reserved": validate cases for one last check of finished rules. Not even read before that, as every look at a result makes
        // them worth less.
        private readonly Dictionary<string, string> _reserved = new Dictionary<string, string>(StringComparer.Ordinal);

        // "released": the last validate case of each category that runs like any other. Later ones are reserved as well, so that new
        // recordings don't run before somebody has decided what they are for. Those in "seen" can't be reserved anymore.
        private readonly List<string> _released;

        private const string kNew = "New validate cases, not released in differences.json.";

        public sealed class Undetermined
        {
            public string Reason;

            // The frames after this one are judged like those of any other case. Null: none are.
            public int? LastFrame;
        }

        // A part of a case, and why it is treated in another way. Last is one of its frames.
        public sealed class Part
        {
            public string Reason;
            public bool IsDifference;
            public int First;
            public int Last;
        }

        private readonly Dictionary<string, List<Part>> _parts = new Dictionary<string, List<Part>>(StringComparer.Ordinal);

        public Differences(string text)
        {
            Json json = Json.Parse(text, "differences.json");
            if (json["format"].Int != 1) throw json["format"].Error("only format 1 is supported");
            foreach (Json difference in json["differences"].Items)
            {
                string reason = ReadReason(difference);
                foreach (string id in ReadCases(difference)) _reasons.Add(id, reason);
                ReadParts(difference, reason, true);
                difference.RejectOthers();
            }
            foreach (Json group in json["undetermined"].Items)
            {
                var undetermined = new Undetermined { Reason = ReadReason(group), LastFrame = group.Optional("lastFrame")?.Int };
                foreach (string id in ReadCases(group)) _undetermined.Add(id, undetermined);
                ReadParts(group, undetermined.Reason, false);
                group.RejectOthers();
            }
            foreach (string id in _parts.Keys)
                if (_reasons.ContainsKey(id) || _undetermined.ContainsKey(id)) throw json.Error($"{id} is there as a whole and with frames");
            foreach (Json group in json.Optional("seen")?.Items ?? new List<Json>())
            {
                string reason = ReadReason(group);
                foreach (Json id in group["cases"].Items)
                    if (!_seen.TryAdd(id.Text, reason)) throw id.Error("is there twice");
                group.RejectOthers();
            }
            foreach (Json group in json.Optional("reserved")?.Items ?? new List<Json>())
            {
                string reason = ReadReason(group);
                foreach (string id in ReadCases(group))
                {
                    if (_seen.ContainsKey(id)) throw group.Error("has a case that was seen");
                    _reserved.Add(id, reason);
                }
                group.RejectOthers();
            }
            // Not optional, because without it every new case would run.
            _released = json["released"].Items.Select(id => id.Text).ToList();
            json.RejectOthers();
        }

        // Null for a case that has to match the measurement.
        public string ReasonFor(string id) => _reasons.TryGetValue(id, out string reason) ? reason : null;

        // Null for a case that isn't one.
        public Undetermined FindUndetermined(string id) => _undetermined.TryGetValue(id, out Undetermined undetermined) ? undetermined : null;

        // Empty for a case that is treated as a whole.
        public IReadOnlyList<Part> FindParts(string id) => _parts.TryGetValue(id, out List<Part> parts) ? parts : new List<Part>();

        // Null for a case that isn't one.
        public string SeenReasonFor(string id) => _seen.TryGetValue(id, out string reason) ? reason : null;

        // Null for a case that isn't one.
        public string ReservedReasonFor(CaseEntry entry)
        {
            if (_reserved.TryGetValue(entry.Id, out string reason)) return reason;
            return entry.Set == CaseSet.Derive || _seen.ContainsKey(entry.Id) || _released.Any(last => IsUpTo(entry.Id, last)) ? null : kNew;
        }

        // The limits of some categories don't look at every error, so a case can be different without being over one.
        public static bool IsDifferent(CaseErrors errors, List<string> problems) =>
            problems.Count > 0 || errors[Metric.PositionMax] > kSmallest || errors[Metric.RotationMax] > kSmallestAngle;

        // Cases that aren't in the data set, and seen, reserved or released ones that aren't validate cases.
        public IEnumerable<string> Misfits(DataSet data) => _reasons.Keys.Concat(_undetermined.Keys).Concat(_parts.Keys).Where(id => data.Cases.All(entry => entry.Id != id))
            .Concat(_seen.Keys.Concat(_reserved.Keys).Concat(_released).Where(id => !data.Cases.Any(entry => entry.Id == id && entry.Set == CaseSet.Validate)));

        // Only within the same category. By number, so that constraint-1000 comes after constraint-999.
        private static bool IsUpTo(string id, string last)
        {
            int number = last.LastIndexOf('-') + 1;
            return string.CompareOrdinal(id, 0, last, 0, number) == 0 && (id.Length < last.Length || (id.Length == last.Length && string.CompareOrdinal(id, last) <= 0));
        }

        private static string ReadReason(Json group)
        {
            string reason = group["reason"].Text;
            if (string.IsNullOrWhiteSpace(reason)) throw group["reason"].Error("has to say why");
            return reason;
        }

        private void ReadParts(Json group, string reason, bool isDifference)
        {
            if (!(group.Optional("frames") is Json cases)) return;
            foreach (KeyValuePair<string, Json> frames in cases.All)
            {
                if (!_parts.TryGetValue(frames.Key, out List<Part> parts)) _parts.Add(frames.Key, parts = new List<Part>());
                foreach (Json range in frames.Value.Items)
                {
                    if (range.Items.Count != 2) throw range.Error("expected the first and the last frame");
                    var part = new Part { Reason = reason, IsDifference = isDifference, First = range.Items[0].Int, Last = range.Items[1].Int };
                    if (part.First < 0 || part.First > part.Last) throw range.Error("expected the first and the last frame");
                    if (parts.Exists(other => part.First <= other.Last && other.First <= part.Last)) throw range.Error("has frames that are there twice");
                    parts.Add(part);
                }
            }
        }

        // Not needed when there are frames.
        private IEnumerable<string> ReadCases(Json group)
        {
            Json cases = group.Optional("frames") == null ? group["cases"] : group.Optional("cases");
            foreach (Json id in cases?.Items ?? new List<Json>())
            {
                if (_reasons.ContainsKey(id.Text) || _undetermined.ContainsKey(id.Text) || _reserved.ContainsKey(id.Text)) throw id.Error("is there twice");
                yield return id.Text;
            }
        }
    }
}
