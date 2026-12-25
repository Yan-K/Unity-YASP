using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;

namespace YanK.Yasp.Editor.Tests.Acceptance.ToolTests
{
    public class DataSetTests
    {
        private FakeDataSet _files;
        private MeasuredCase _case;

        [SetUp]
        public void SetUp()
        {
            _files = new FakeDataSet();
            _case = Fake.Case(Fake.Frames(0), Fake.Sine(20, 1), time => new float3((float)math.sin(time), 0, 0));
            _case.PositionNoise = 0.00002f;
            _case.RotationNoise = 0.01f;
        }

        [TearDown]
        public void TearDown() => _files.Dispose();

        // A comma as the decimal separator must change nothing.
        [TestCase("")]
        [TestCase("de-DE")]
        public void ReadsWhatWasWritten(string culture)
        {
            System.Globalization.CultureInfo before = System.Threading.Thread.CurrentThread.CurrentCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(culture);
            try
            {
                _files.Add(_case, "a");
                DataSet data = _files.Open();
                Assert.AreEqual(3, data.Revision);
                MeasuredCase read = data.Load(data.Find("a"));

                Assert.AreEqual("swing", read.Category);
                Assert.AreEqual(_case.CompareFrom, read.CompareFrom);
                Assert.AreEqual(_case.PositionNoise, read.PositionNoise);
                Assert.AreEqual(_case.RotationNoise, read.RotationNoise);
                Assert.AreEqual(_case.Input.DeltaTimes, read.Input.DeltaTimes);
                Assert.AreEqual(_case.Input.DrivenNodes, read.Input.DrivenNodes);
                Assert.AreEqual(_case.Input.ObservedNodes, read.Input.ObservedNodes);
                Assert.AreEqual(_case.Input.Nodes.Select(node => node.Name), read.Input.Nodes.Select(node => node.Name));
                Assert.AreEqual(_case.Input.Nodes.Select(node => node.Parent), read.Input.Nodes.Select(node => node.Parent));
                Assert.AreEqual(_case.Input.Nodes.Select(node => node.Rest.Position), read.Input.Nodes.Select(node => node.Rest.Position));
                Assert.AreEqual(1, read.Input.Components[0].Root);
                Assert.AreEqual(0.123456, read.Input.Components[0].Params["gravity"]["value"].Number);
                // The reader has looked at all names, but a solver that doesn't use one still has to notice.
                StringAssert.Contains("unknown field 'gravity'", Assert.Throws<DataSetException>(() => data.Load(data.Find("a")).Input.Components[0].Params.RejectOthers()).Message);
                for (int frame = 0; frame < read.Input.Frames; frame++)
                {
                    Assert.AreEqual(_case.Input.Driven[frame, 0].Position, read.Input.Driven[frame, 0].Position);
                    Assert.AreEqual(_case.Measured[frame, 3].pos, read.Measured[frame, 3].pos);
                    Assert.Less(math.length(_case.Measured[frame, 3].rot.value - read.Measured[frame, 3].rot.value), 1e-6f);
                }
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [TestCase("\"format\": 1", "\"format\": 2", "line 2: format: only format 1 is supported")]
        [TestCase("\"frames\"", "\"frame\"", "field 'frames' is missing")]
        [TestCase("\"frames\": ", "\"frames\": 1", "track.bin")]
        [TestCase("\"frames\": ", "\"frames\": 0.5, \"x\": ", "frames: expected a whole number")]
        [TestCase("\"compareFrom\": ", "\"compareFrom\": 9", "compareFrom: isn't one of the frames")]
        [TestCase("\"position\": ", "\"position\": -", "noise.position: expected 0 or more")]
        [TestCase("\"rotationDeg\"", "\"rotation\"", "field 'rotationDeg' is missing")]
        [TestCase("\"paramsRevision\"", "\"revision\"", "source: field 'paramsRevision' is missing")]
        [TestCase("\"parent\": 0", "\"parent\": 1", "nodes[1].parent: expected -1 or an earlier node")]
        [TestCase("\"scale\": [1, 1, 1]", "\"scale\": [1, 1]", "nodes[0].scale: expected 3 numbers")]
        [TestCase("\"rot\": [0, 0, 0, 1]", "\"rot\": [0, 0, 0, 2]", "nodes[0].rot: expected a rotation with length 1")]
        [TestCase("\"rot\": [0, 0, 0, 1]", "\"rot\": [0, 0, 0, NaN]", "expected a value")]
        [TestCase("\"pos\": [0, 1, 0]", "\"pos\": [0, \"1\", 0]", "nodes[0].pos[1]: expected a number")]
        [TestCase("\"pos\": [0, 1, 0]", "\"pos\": [0, 1,5, 0]", "nodes[0].pos: expected 3 numbers")]
        [TestCase("\"pos\": [0, 1, 0]", "\"pos\": [0, 1e999, 0]", "expected a number")]
        [TestCase("\"driven\": true", "\"driven\": true, \"unit\": \"cm\"", "nodes[0]: unknown field 'unit'")]
        [TestCase("\"observed\": true", "\"observed\": false", "no node is observed")]
        [TestCase("\"root\": 1", "\"start\": 1", "components[0]: a chain needs a 'root'")]
        [TestCase("\"root\": 1", "\"root\": -1", "components[0].root: isn't one of the nodes")]
        [TestCase("\"root\": 1", "\"root\": 1, \"target\": 5", "components[0].target: isn't one of the nodes")]
        [TestCase("\"node\": 0, ", "", "components[0]: field 'node' is missing")]
        [TestCase("\"node\": 0, ", "\"node\": 0, \"order\": 1, ", "components[0]: unknown field 'order'")]
        [TestCase("\"params\"", "\"settings\"", "components[0]: field 'params' is missing")]
        [TestCase("\"params\": {", "\"params\": 1, \"x\": {", "components[0].params: expected an object")]
        [TestCase("\"type\": \"chain\"", "\"type\": \"rope\"", "components[0].params: is for an unknown type of component")]
        [TestCase("\"gravity\"", "\"wind\"", "components[0].params: unknown field 'wind'")]
        [TestCase("\"method\"", "\"unit\"", "source: unknown field 'unit'")]
        [TestCase("\"node\": 0, ", "\"node\": 5, ", "components[0].node: isn't one of the nodes")]
        [TestCase("\"root\": 1", "\"root\": 5", "components[0].root: isn't one of the nodes")]
        [TestCase("\"id\": \"a\"", "\"id\": \"b\"", "id: isn't the id in index.json")]
        [TestCase("\"category\": \"swing\"", "\"category\": \"rest\"", "category: isn't the category in index.json")]
        [TestCase("\"format\": 1,", "\"format\": 1, \"format\": 1,", "field 'format' is there twice")]
        [TestCase("\"format\": 1,", "\"format\": 1", "expected '}'")]
        public void ReportsABrokenCase(string text, string replacement, string problem)
        {
            _files.Add(_case, "a");
            string path = Path.Combine(_files.Folder, "derive/a/case.json");
            string json = File.ReadAllText(path);
            StringAssert.Contains(text, json);
            File.WriteAllText(path, json.Replace(text, replacement));
            StringAssert.Contains(problem, LoadError("a"));
        }

        [Test]
        public void ReadsEvents()
        {
            _files.Add(_case, "a", events: @"[
                { ""frame"": 0, ""kind"": ""componentEnabled"", ""component"": 0, ""value"": false },
                { ""frame"": 7, ""kind"": ""params"", ""component"": 0, ""value"": { ""gravity"": { ""value"": 0.5, ""useCurve"": false } } },
                { ""frame"": 7, ""kind"": ""nodeActive"", ""node"": 4, ""value"": true },
                { ""frame"": 9, ""kind"": ""parent"", ""node"": 3, ""value"": -1, ""keepWorld"": true },
                { ""frame"": 9, ""kind"": ""parent"", ""node"": 2, ""value"": 4, ""keepWorld"": false }
            ]");
            DataSet data = _files.Open();
            CaseInput input = data.Load(data.Find("a")).Input;
            Assert.AreEqual(new[] { 0, 7, 7, 9, 9 }, input.Events.Select(change => change.Frame));
            Assert.AreEqual(new[] { CaseEventKind.ComponentEnabled, CaseEventKind.Params, CaseEventKind.NodeActive, CaseEventKind.Parent, CaseEventKind.Parent }, input.Events.Select(change => change.Kind));
            Assert.AreEqual(new[] { 0, 0, -1, -1, -1 }, input.Events.Select(change => change.Component));
            Assert.AreEqual(new[] { -1, -1, 4, 3, 2 }, input.Events.Select(change => change.Node));
            Assert.AreEqual(new[] { false, false, true, false, false }, input.Events.Select(change => change.On));
            Assert.AreEqual(new[] { -1, -1, -1, -1, 4 }, input.Events.Select(change => change.Parent));
            Assert.AreEqual(new[] { false, false, false, true, false }, input.Events.Select(change => change.KeepWorld));
            Assert.AreEqual(0.5, input.Events[1].Params["gravity"]["value"].Number);
            Assert.AreEqual(0, input.Components[0].Node);
            Assert.AreEqual(-1, input.Components[0].Target);
        }

        [Test]
        public void ACaseWithoutEventsHasNone()
        {
            _files.Add(_case, "a");
            _files.Add(_case, "b", events: "[]");
            DataSet data = _files.Open();
            foreach (CaseEntry entry in data.Cases) Assert.IsEmpty(data.Load(entry).Input.Events);
        }

        // Each is one event, or several with a | between them. Node 0 is driven, and each node is the parent of the next one.
        [TestCase("'frame': -1, 'kind': 'nodeActive', 'node': 1, 'value': true", "events[0].frame: isn't one of the frames")]
        [TestCase("'frame': 99999, 'kind': 'nodeActive', 'node': 1, 'value': true", "events[0].frame: isn't one of the frames")]
        [TestCase("'frame': 5, 'kind': 'nodeActive', 'node': 1, 'value': true|'frame': 4, 'kind': 'nodeActive', 'node': 1, 'value': false", "events[1].frame: is before the event in front of it")]
        [TestCase("'kind': 'nodeActive', 'node': 1, 'value': true", "events[0]: field 'frame' is missing")]
        [TestCase("'frame': 5, 'kind': 'secretKind', 'node': 1, 'value': true", "events[0].kind: expected one of componentEnabled, nodeActive, parent, params")]
        [TestCase("'frame': 5, 'kind': 'componentEnabled', 'component': 1, 'value': true", "events[0].component: isn't one of the components")]
        [TestCase("'frame': 5, 'kind': 'componentEnabled', 'component': 0, 'node': 1, 'value': true", "events[0]: unknown field 'node'")]
        [TestCase("'frame': 5, 'kind': 'nodeActive', 'node': 5, 'value': true", "events[0].node: isn't one of the nodes")]
        [TestCase("'frame': 5, 'kind': 'nodeActive', 'node': 1, 'value': 1", "events[0].value: expected true or false")]
        [TestCase("'frame': 5, 'kind': 'nodeActive', 'node': 1", "events[0]: field 'value' is missing")]
        [TestCase("'frame': 5, 'kind': 'params', 'component': 0, 'value': 1", "events[0].value: expected an object")]
        [TestCase("'frame': 5, 'kind': 'params', 'component': 0, 'value': {}", "events[0].value: has no settings")]
        [TestCase("'frame': 5, 'kind': 'params', 'component': 0, 'value': { 'wind': 0.5 }", "events[0].value: unknown field 'wind'")]
        [TestCase("'frame': 5, 'kind': 'parent', 'node': 3, 'value': 1", "events[0]: field 'keepWorld' is missing")]
        [TestCase("'frame': 5, 'kind': 'parent', 'node': 3, 'value': -2, 'keepWorld': true", "events[0].value: isn't one of the nodes")]
        [TestCase("'frame': 5, 'kind': 'parent', 'node': 3, 'value': 5, 'keepWorld': true", "events[0].value: isn't one of the nodes")]
        [TestCase("'frame': 5, 'kind': 'parent', 'node': 0, 'value': -1, 'keepWorld': true", "events[0].node: a driven node can't change its parent")]
        [TestCase("'frame': 5, 'kind': 'parent', 'node': 3, 'value': 3, 'keepWorld': true", "events[0].value: would put the node below itself")]
        [TestCase("'frame': 5, 'kind': 'parent', 'node': 2, 'value': 4, 'keepWorld': true", "events[0].value: would put the node below itself")]
        [TestCase("'frame': 5, 'kind': 'parent', 'node': 3, 'value': -1, 'keepWorld': true|'frame': 5, 'kind': 'parent', 'node': 2, 'value': 4, 'keepWorld': true|'frame': 6, 'kind': 'parent', 'node': 3, 'value': 2, 'keepWorld': true", "events[2].value: would put the node below itself")]
        public void ReportsBrokenEvents(string events, string problem)
        {
            _files.Add(_case, "a", events: "[{" + events.Replace('\'', '"').Replace("|", "},{") + "}]");
            string error = LoadError("a");
            StringAssert.Contains(problem, error);
            StringAssert.DoesNotContain("secret", error);
        }

        [TestCase("chain", "'motionMode': 'advanced', 'gravity': { 'value': 1, 'useCurve': true, 'curve': [] }, 'model': 7", null)]
        [TestCase("chain", "'gravity': { 'value': 1, 'unit': 2 }", "params.gravity: unknown field 'unit'")]
        [TestCase("chain", "'motionMode': 'secretMode'", "params.motionMode: expected one of simple, advanced")]
        [TestCase("chain", "'shape': 'sphere'", "params: unknown field 'shape'")]
        [TestCase("collider", "'shape': 'plane', 'radiusMeters': 0.1", null)]
        [TestCase("collider", "'shape': 'secretShape'", "params.shape: expected one of sphere, capsule, plane")]
        [TestCase("positionConstraint", "'space': 'local', 'sources': [{ 'node': -1, 'weight': 1 }]", null)]
        [TestCase("positionConstraint", "'space': 'secretSpace'", "params.space: expected one of world, local")]
        [TestCase("positionConstraint", "'sources': [{ 'node': 1, 'weight': 1 }, { 'node': 1, 'positionOffset': [0, 0, 0] }]", "params.sources[1]: unknown field 'positionOffset'")]
        [TestCase("parentConstraint", "'sources': [{ 'node': 1, 'weight': 1, 'positionOffset': [0, 0, 0], 'rotationOffsetDegrees': [0, 0, 0] }]", null)]
        [TestCase("rotationConstraint", "'restPosition': [0, 0, 0]", "params: unknown field 'restPosition'")]
        [TestCase("scaleConstraint", "'scaleAxes': [true, true, false]", null)]
        [TestCase("aimConstraint", "'upMode': 'secretMode'", "params.upMode: expected one of scene, toNode, nodeDirection, vector, none")]
        [TestCase("lookAtConstraint", "'upMode': 'scene'", "params: unknown field 'upMode'")]
        public void UnknownSettingsAreErrors(string type, string settings, string problem)
        {
            Json json = Json.Parse(("{ 'params': { " + settings + " } }").Replace('\'', '"'), "a/case.json")["params"];
            if (problem == null)
            {
                KnownSettings.Check(type, json);
                return;
            }
            string error = Assert.Throws<DataSetException>(() => KnownSettings.Check(type, json)).Message;
            StringAssert.Contains(problem, error);
            StringAssert.DoesNotContain("secret", error);
        }

        [Test]
        public void ReportsMissingFiles()
        {
            _files.Add(_case, "a");
            File.Delete(Path.Combine(_files.Folder, "derive/a/track.bin"));
            Assert.AreEqual("a/track.bin doesn't exist", LoadError("a"));
            Directory.Delete(Path.Combine(_files.Folder, "derive/a"), true);
            Assert.AreEqual("a/case.json doesn't exist", LoadError("a"));
        }

        [Test]
        public void ReportsAWrongTrackLength()
        {
            _files.Add(_case, "a");
            string path = Path.Combine(_files.Folder, "derive/a/track.bin");
            byte[] bytes = File.ReadAllBytes(path);
            File.WriteAllBytes(path, bytes.Take(bytes.Length - 1).ToArray());
            Assert.AreEqual($"a/track.bin: {bytes.Length - 1} bytes, expected {bytes.Length} from case.json", LoadError("a"));
            File.WriteAllBytes(path, bytes.Concat(new byte[4]).ToArray());
            StringAssert.Contains($"expected {bytes.Length}", LoadError("a"));
        }

        // Values of a frame: deltaTime, 10 for the driven node, 7 for each of the 4 bones.
        [TestCase(0, float.NaN, "frame 2, value 0 isn't a finite number")]
        [TestCase(38, float.PositiveInfinity, "frame 2, value 38 isn't a finite number")]
        [TestCase(0, -0.1f, "frame 2 has a negative deltaTime")]
        [TestCase(7, 0f, "frame 2, value 4 doesn't start a rotation with length 1")]
        [TestCase(17, 2f, "frame 2, value 14 doesn't start a rotation with length 1")]
        public void ReportsBrokenTrackValues(int value, float replacement, string problem)
        {
            _files.Add(_case, "a");
            string path = Path.Combine(_files.Folder, "derive/a/track.bin");
            byte[] bytes = File.ReadAllBytes(path);
            BitConverter.GetBytes(replacement).CopyTo(bytes, (2 * 39 + value) * sizeof(float));
            File.WriteAllBytes(path, bytes);
            StringAssert.Contains(problem, LoadError("a"));
        }

        [TestCase("{ \"cases\": [] }", "field 'revision' is missing")]
        [TestCase("{ \"format\": 2, \"revision\": 1, \"cases\": [] }", "only format 1 is supported")]
        [TestCase("{ \"revision\": 1, \"cases\": [], \"extra\": 1 }", "unknown field 'extra'")]
        [TestCase("{ \"revision\": 1, \"cases\": [ENTRY, ENTRY] }", "case a is there twice")]
        [TestCase("{ \"revision\": 1, \"cases\": [ENTRY] }", null)]
        [TestCase("{ \"revision\": 1, \"cases\": [ENTRY with \"set\": \"test\"] }", "cases[0].set: expected one of derive, validate")]
        [TestCase("{ \"revision\": 1, \"cases\": [ENTRY with \"status\": \"known\"] }", "cases[0]: a known difference needs a 'reason'")]
        [TestCase("{ \"revision\": 1, \"cases\": [ENTRY with \"category\": \"time\"] }", "cases[0]: a time case needs a 'group'")]
        [TestCase("{ \"revision\": 1, \"cases\": [ENTRY with \"id\": \"../a\"] }", "cases[0].id: can't be a folder name")]
        [TestCase("{ \"revision\": 1, \"cases\": [ENTRY with \"id\": \"..\"] }", "cases[0].id: can't be a folder name")]
        public void ReadsTheIndexStrictly(string index, string problem)
        {
            const string entry = "{ \"id\": \"a\", \"category\": \"rest\", \"set\": \"derive\", \"status\": \"required\" }";
            int with = index.IndexOf("ENTRY with ", StringComparison.Ordinal);
            if (with >= 0)
            {
                string field = index.Substring(with + 11, index.IndexOf(']', with) - with - 11);
                string name = field.Substring(0, field.IndexOf(':'));
                int start = entry.IndexOf(name, StringComparison.Ordinal), end = entry.IndexOfAny(new[] { ',', '}' }, start);
                index = index.Replace("ENTRY with " + field, entry.Remove(start, end - start).Insert(start, field));
            }
            _files.WriteIndex(index.Replace("ENTRY", entry));
            if (problem == null) Assert.AreEqual(1, _files.Open().Cases.Count);
            else StringAssert.Contains(problem, Assert.Throws<DataSetException>(() => _files.Open()).Message);
        }

        [Test]
        public void FindsCasesThatTheIndexDoesNotList()
        {
            _files.Add(_case, "a");
            // These are in the data set, but not for the tests.
            File.WriteAllText(Path.Combine(_files.Folder, "README.md"), "");
            File.WriteAllText(Path.Combine(_files.Folder, "catalog.json"), "not for us");
            Directory.CreateDirectory(Path.Combine(_files.Folder, "tools"));
            Assert.IsEmpty(_files.Open().UnlistedFolders());
            Directory.CreateDirectory(Path.Combine(_files.Folder, "validate/b"));
            Assert.AreEqual(new[] { "validate/b" }, _files.Open().UnlistedFolders());
        }

        [Test]
        public void FindsTheFolder()
        {
            string package = Path.Combine(_files.Folder, "Source/Packages/com.yank.yasp");
            Directory.CreateDirectory(package);
            Assert.IsNull(DataSet.Find(null, package, out string reason));
            StringAssert.Contains(Path.Combine(_files.Folder, "data", "index.json"), reason);
            StringAssert.Contains("YASP_DATA", reason);

            Directory.CreateDirectory(Path.Combine(_files.Folder, "data"));
            File.WriteAllText(Path.Combine(_files.Folder, "data/index.json"), "");
            Assert.AreEqual(Path.Combine(_files.Folder, "data"), DataSet.Find("", package, out reason));
            Assert.IsNull(reason);

            // A wrong variable must not quietly use the other folder.
            Assert.IsNull(DataSet.Find(Path.Combine(_files.Folder, "elsewhere"), package, out reason));
            StringAssert.Contains("elsewhere", reason);
            Assert.AreEqual(Path.Combine(_files.Folder, "data"), DataSet.Find(Path.Combine(_files.Folder, "data"), "", out _));
        }

        [TestCase("\"a\\u00e9\\n\\\"\"", "aé\n\"")]
        [TestCase("\"\"", "")]
        public void ReadsText(string json, string text)
        {
            Assert.AreEqual(text, Json.Parse(json, "x").Text);
            Assert.AreEqual(text, Json.Parse(Json.Quote(text), "x").Text);
        }

        [TestCase("")]
        [TestCase("{")]
        [TestCase("[1,]")]
        [TestCase("[1] 2")]
        [TestCase("\"a")]
        [TestCase("\"\\x\"")]
        [TestCase("1.2.3")]
        [TestCase("-")]
        [TestCase("tru")]
        public void RejectsBrokenJson(string json) => Assert.Throws<DataSetException>(() => Json.Parse(json, "x"));

        private string LoadError(string id)
        {
            DataSet data = _files.Open();
            return Assert.Throws<DataSetException>(() => data.Load(data.Find(id))).Message;
        }
    }
}
