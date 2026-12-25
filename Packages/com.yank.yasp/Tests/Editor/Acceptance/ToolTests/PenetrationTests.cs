using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance.ToolTests
{
    // The chain hangs straight down at x = 0, with joints at y = 1, 0.9, 0.8 and 0.7 and a radius of 0.02.
    public class PenetrationTests
    {
        private const string kRadius = "{ 'value': 0.02, 'useCurve': false }";

        // Most colliders are 0.06 away from the chain and have a radius of 0.05, so the bones are 0.01 deep.
        // A capsule has its height after the name. At y = 0.85 a collider is between two joints.
        [TestCase("sphere", 0.06f, 0.8f, true, ExpectedResult = 0.01f)]
        [TestCase("sphere", 0.08f, 0.8f, true, ExpectedResult = 0f)]
        [TestCase("sphere", 0.06f, 0.85f, true, ExpectedResult = 0f)]
        [TestCase("sphere", 0.06f, 0.85f, false, ExpectedResult = 0.01f)]
        [TestCase("capsule 0.3", 0.06f, 0.5f, true, ExpectedResult = 0f)]
        [TestCase("capsule 0.5", 0.06f, 0.5f, true, ExpectedResult = 0.01f)]
        [TestCase("capsule 0.02", 0.06f, 0.8f, true, ExpectedResult = 0.01f)]
        [TestCase("plane", 0f, 0.69f, true, ExpectedResult = 0.01f)]
        [TestCase("plane", 0f, 0.69f, false, ExpectedResult = 0.01f)]
        [TestCase("plane", 0f, 0.67f, true, ExpectedResult = 0f)]
        public float MeasuresShapes(string shape, float x, float y, bool boneAsSphere) =>
            (float)Math.Round(Depth(Case(new float3(x, y, 0), Collider(shape, boneAsSphere: boneAsSphere))), 5);

        // 0.15 from the middle to the end of the chain, and 0.1 from the middle to the surface.
        [Test]
        public void InsideMeasuresHowFarBonesAreOut([Values(true, false)] bool boneAsSphere) =>
            Assert.AreEqual(0.07f, Depth(Case(new float3(0, 0.85f, 0), Collider("sphere", radius: 0.1f, inside: true, boneAsSphere: boneAsSphere))), 1e-5f);

        [Test]
        public void InsideChangesNothingForAPlane([Values] bool inside) =>
            Assert.AreEqual(0.04f, Depth(Case(new float3(0, 0.72f, 0), Collider("plane", inside: inside))), 1e-5f);

        [Test]
        public void RotationTurnsTheShape()
        {
            quaternion sideways = quaternion.RotateZ(math.PI / 2);
            // The line of the capsule now goes from x = 0.06 to 0.26, next to the tip.
            Assert.AreEqual(0.01f, Depth(Case(new float3(0.16f, 0.7f, 0), Collider("capsule 0.3", rotation: sideways))), 1e-5f);
            Assert.AreEqual(0.01f, Depth(Case(new float3(0.16f, 0.7f, 0), Collider("capsule 0.3"), sideways)), 1e-5f);
            // Upside down: the whole chain is behind the plane. Nothing can push the root, so the end of the first bone is the farthest.
            Assert.AreEqual(0.23f, Depth(Case(new float3(0, 0.69f, 0), Collider("plane", rotation: quaternion.RotateZ(math.PI)))), 1e-5f);
        }

        [Test]
        public void OffsetTurnsWithTheNode() =>
            Assert.AreEqual(0.01f, Depth(Case(new float3(0.06f, 0.74f, 0), Collider("sphere", offset: new float3(0.06f, 0, 0)), quaternion.RotateZ(math.PI / 2))), 1e-5f);

        [Test]
        public void SizesGrowWithTheirNode()
        {
            Assert.AreEqual(0.01f, Depth(Case(new float3(0.06f, 0.74f, 0), Collider("sphere", radius: 0.025f, offset: new float3(0, 0.03f, 0)), scale: 2)), 1e-5f);

            // The last bone has the size of the joint that it starts at, at y = 0.8.
            MeasuredCase source = Case(new float3(0.06f, 0.7f, 0), Collider("sphere"));
            source.Input.Nodes[3].Rest.Scale = 2;
            Assert.AreEqual(0.03f, Depth(source), 1e-5f);
        }

        [Test]
        public void RadiusFollowsItsCurve()
        {
            // From 0.04 at the root to 0 at the tip. The joint next to the collider is at two thirds.
            MeasuredCase source = Case(new float3(0.06f, 0.8f, 0), Collider("sphere"), chain: "'radiusMeters': { 'value': 0.04, 'useCurve': true, 'curve': [[0, 1, -1, -1], [1, 0, -1, -1]] }");
            Assert.AreEqual(0.04f / 3 - 0.01f, Depth(source), 1e-5f);
        }

        // Across the chain, 0.06 in front of it and in the middle of a bone. The end of the bone is closer to other points of the capsule.
        [Test]
        public void ACapsuleCountsWhereItIsClosest()
        {
            quaternion tilted = quaternion.RotateZ(math.radians(40f));
            Assert.AreEqual(0.01f, Depth(Case(new float3(0, 0.85f, 0.06f), Collider("capsule 0.5", rotation: tilted, boneAsSphere: false))), 1e-5f);
        }

        // Next to the root, which is closer than where the first bone begins to collide.
        [Test]
        public void BonesBeginAtTheirRadius() =>
            Assert.AreEqual(0.07f - math.length(new float2(0.06f, 0.02f)), Depth(Case(new float3(0.06f, 1, 0), Collider("sphere", boneAsSphere: false))), 1e-5f);

        // Two joints hang from the one at y = 0.9: (0, 0.8) and (0.2, 0.8). The sphere only reaches the middle between them and the second one.
        [TestCase("skip", 0f)]
        [TestCase("first", 0f)]
        [TestCase("average", 0.01f)]
        public void BranchesFollowTheirMode(string mode, float expected)
        {
            MeasuredCase source = Case(new float3(0.16f, 0.8f, 0), Collider("sphere"), chain: $"'branchMode': '{mode}', 'radiusMeters': {kRadius}");
            source.Input.Nodes = source.Input.Nodes.Append(new NodeData { Name = "branch", Parent = 2, Rest = new LocalPose(new float3(0.2f, -0.1f, 0), quaternion.identity, 1) }).ToArray();
            Assert.AreEqual(expected, Depth(source), 1e-5f);
        }

        [Test]
        public void ATipOffsetAddsABone([Values(true, false)] bool boneAsSphere)
        {
            MeasuredCase source = Case(new float3(0.06f, 0.6f, 0), Collider("sphere", boneAsSphere: boneAsSphere), chain: $"'radiusMeters': {kRadius}, 'tipOffset': [0, -0.1, 0]");
            Assert.AreEqual(0.4f, new Skeleton(source.Input).Chains[0].Length, 1e-5f);
            Assert.AreEqual(0.01f, Depth(source), 1e-5f);
        }

        [Test]
        public void IgnoredNodesAreNotInTheChain()
        {
            MeasuredCase source = Case(new float3(0.06f, 0.7f, 0), Collider("sphere"), chain: $"'radiusMeters': {kRadius}, 'ignored': [3]");
            Skeleton.Chain chain = new Skeleton(source.Input).Chains[0];
            Assert.AreEqual(0.1f, chain.Length, 1e-5f);
            Assert.AreEqual(1, chain.Tip);
            Assert.AreEqual(0, Depth(source));
        }

        // The simulation is 0.003 closer to the collider or farther away from it than the measurement.
        [TestCase(0.003f)]
        [TestCase(-0.003f)]
        public void ComparesTheDepths(float closer)
        {
            MeasuredCase source = Case(new float3(0.06f, 0.8f, 0), Collider("sphere"));
            CaseErrors errors = new Comparison(source, Fake.Change(source, (frame, bone, pose) => new RigidTransform(pose.rot, pose.pos + new float3(closer, 0, 0)))).Errors;
            Assert.AreEqual(0.01, errors[Metric.Penetration].Value, 1e-4);
            Assert.AreEqual(0, new Comparison(source, source.Measured).Errors[Metric.Penetration]);

            var entry = new CaseEntry { Id = "a", Category = "collide" };
            var tolerances = new Tolerances("{ \"format\": 1, \"categories\": { \"collide\": { \"penetration\": 0.009, \"restPosition\": 0.02 } } }");
            var baseline = new Baseline("{ \"format\": 1, \"cases\": {} }");
            StringAssert.IsMatch("^penetration 0[.]01\\d*, limit 0[.]009$", string.Join("; ", Judge.FindProblems(entry, errors, tolerances, baseline)));
            Assert.IsEmpty(Judge.FindProblems(entry, new Comparison(source, source.Measured).Errors, tolerances, baseline));
        }

        [Test]
        public void OnlyCollidersWithoutEventsCanBeCompared()
        {
            MeasuredCase source = Case(new float3(0.06f, 0.8f, 0), Collider("sphere"));
            source.Input.Events = new[] { new CaseEvent { Frame = 1, Kind = CaseEventKind.ComponentEnabled, Component = 1 } };
            Assert.IsTrue(new Comparison(source, source.Measured).Errors.NotApplicable.Contains(Metric.Penetration));
            source = Fake.Case(Fake.Frames(60), time => 0);
            Assert.IsTrue(new Comparison(source, source.Measured).Errors.NotApplicable.Contains(Metric.Penetration));
        }

        [TestCase("'colliders': [2]", "params.colliders[0]: isn't one of the components")]
        [TestCase("'colliders': [0]", "params.colliders[0]: isn't a collider")]
        [TestCase("'colliders': [1]", "params: field 'radiusMeters' is missing")]
        [TestCase("'colliders': [1], 'branchMode': 'all'", "params.branchMode: expected one of skip, first, average")]
        [TestCase("'colliders': [1], 'radiusMeters': { 'value': 1, 'useCurve': true, 'curve': [[0, 1]] }", "params.radiusMeters.curve[0]: expected 4 numbers")]
        [TestCase("'ignored': [9]", "params.ignored[0]: isn't one of the nodes")]
        public void ReportsBrokenSettings(string chain, string problem)
        {
            MeasuredCase source = Case(0, Collider("sphere"));
            source.Input.Components[0].Params = Parse(chain);
            StringAssert.Contains(problem, Assert.Throws<DataSetException>(() => new Penetration(source.Input, new Skeleton(source.Input))).Message);
        }

        private static float Depth(MeasuredCase source)
        {
            var skeleton = new Skeleton(source.Input);
            return new Penetration(source.Input, skeleton).Deepest(source.Measured, source.CompareFrom).Max() * skeleton.Chains[0].Length;
        }

        private static MeasuredCase Case(float3 position, string collider, quaternion? rotation = null, float scale = 1, string chain = "'radiusMeters': " + kRadius)
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), time => 0, category: "collide");
            source.Input.Nodes = source.Input.Nodes.Append(new NodeData { Name = "collider", Parent = -1, Rest = new LocalPose(position, rotation ?? quaternion.identity, scale) }).ToArray();
            source.Input.Components[0].Params = Parse("'colliders': [1], " + chain);
            source.Input.Components = source.Input.Components.Append(new ComponentData { Type = "collider", Node = 5, Root = -1, Target = -1, Params = Parse(collider) }).ToArray();
            return source;
        }

        private static string Collider(string shape, float radius = 0.05f, float3 offset = default, quaternion? rotation = null, bool inside = false, bool boneAsSphere = true)
        {
            string[] parts = shape.Split(' ');
            float4 turn = (rotation ?? quaternion.identity).value;
            return $"'shape': '{parts[0]}', 'radiusMeters': {Numbers(radius)}, 'heightMeters': {(parts.Length > 1 ? parts[1] : "0.1")}, 'offset': [{Numbers(offset.x, offset.y, offset.z)}], "
                + $"'rotation': [{Numbers(turn.x, turn.y, turn.z, turn.w)}], 'inside': {(inside ? "true" : "false")}, 'boneAsSphere': {(boneAsSphere ? "true" : "false")}";

            string Numbers(params float[] values) => string.Join(", ", values.Select(value => value.ToString("R", CultureInfo.InvariantCulture)));
        }

        // Single quotes keep the settings readable.
        private static Json Parse(string settings) => Json.Parse(("{ 'params': { " + settings + " } }").Replace('\'', '"'), "fake")["params"];
    }
}
