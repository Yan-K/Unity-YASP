using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    internal enum CaseSet { Derive, Validate }

    internal enum CaseStatus
    {
        // Has to pass.
        Required,
        // Only recorded.
        Tracked,
        // Differs for a known reason.
        Known
    }

    internal sealed class CaseEntry
    {
        public string Id;
        public string Category;
        public CaseSet Set;
        public CaseStatus Status;
        public string Reason;
        // Cases with the same motion at different frame rates. Null outside the time category.
        public string Group;
    }

    // index.json and the folders next to it.
    internal sealed class DataSet
    {
        public const string EnvironmentVariable = "YASP_DATA";
        private const string kIndex = "index.json";

        public readonly string Folder;
        public readonly int Revision;
        public readonly IReadOnlyList<CaseEntry> Cases;

        // Returns null and the reason when there is no data set. When the variable is set, only that folder counts.
        public static string Find(string variable, string packageRoot, out string reason)
        {
            bool isSet = !string.IsNullOrEmpty(variable);
            string folder = Path.GetFullPath(isSet ? variable : Path.Combine(packageRoot, "../../../data"));
            bool found = File.Exists(Path.Combine(folder, kIndex));
            reason = found ? null : $"No data set: {Path.Combine(folder, kIndex)} doesn't exist" + (isSet ? $" ({EnvironmentVariable})." : $". {EnvironmentVariable} can name another folder.");
            return found ? folder : null;
        }

        public DataSet(string folder)
        {
            Folder = folder;
            Json index = Json.Parse(File.ReadAllText(Path.Combine(folder, kIndex)), kIndex);
            Json format = index.Optional("format");
            if (format != null && format.Int != 1) throw format.Error("only format 1 is supported");
            Revision = index["revision"].Int;
            Cases = index["cases"].Items.Select(ReadEntry).ToList();
            index.RejectOthers();

            string twice = Cases.GroupBy(entry => entry.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1)?.Key;
            if (twice != null) throw new DataSetException($"{kIndex}: case {twice} is there twice");
        }

        public CaseEntry Find(string id) => Cases.First(entry => entry.Id == id);

        public MeasuredCase Load(CaseEntry entry) => CaseReader.Read(Path.Combine(FolderOf(entry.Set), entry.Id), entry);

        // Folders of cases that index.json doesn't list, so a case can't be dropped without anyone noticing.
        // Other files next to index.json aren't for the tests.
        public IEnumerable<string> UnlistedFolders()
        {
            foreach (CaseSet set in Enum.GetValues(typeof(CaseSet)))
            {
                if (!Directory.Exists(FolderOf(set))) continue;
                var listed = new HashSet<string>(Cases.Where(entry => entry.Set == set).Select(entry => entry.Id), StringComparer.OrdinalIgnoreCase);
                foreach (string folder in Directory.GetDirectories(FolderOf(set)))
                    if (!listed.Contains(Path.GetFileName(folder))) yield return set.ToString().ToLowerInvariant() + "/" + Path.GetFileName(folder);
            }
        }

        private string FolderOf(CaseSet set) => Path.Combine(Folder, set.ToString().ToLowerInvariant());

        private static CaseEntry ReadEntry(Json json)
        {
            var entry = new CaseEntry
            {
                Id = json["id"].Text,
                Category = json["category"].Text,
                Set = json["set"].OneOf<CaseSet>(),
                Status = json["status"].OneOf<CaseStatus>(),
                Reason = json.Optional("reason")?.Text,
                Group = json.Optional("group")?.Text
            };
            // It becomes part of a path.
            if (entry.Id.Trim(' ', '.') == "" || entry.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw json["id"].Error("can't be a folder name");
            if (entry.Status == CaseStatus.Known && string.IsNullOrEmpty(entry.Reason)) throw json.Error("a known difference needs a 'reason'");
            if (entry.Category == "time" && string.IsNullOrEmpty(entry.Group)) throw json.Error("a time case needs a 'group', the same for every frame rate of one motion");
            json.RejectOthers();
            return entry;
        }
    }
}
