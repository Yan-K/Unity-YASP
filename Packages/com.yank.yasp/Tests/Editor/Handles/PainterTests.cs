using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Uses nothing that only exists in Unity itself, so this also runs outside of it.
    public class PainterTests : SceneFixture
    {
        // Uneven, mirrored and both, at every level.
        private static readonly Vector3[] kScales =
        {
            Vector3.one, new Vector3(2f, 2f, 2f), new Vector3(0.5f, 2f, 1f), new Vector3(-1f, 1f, 1f), new Vector3(-1f, 2f, -0.5f), new Vector3(-1f, -1f, -1f)
        };

        private readonly LineBuffer _lines = new LineBuffer();
        private readonly Viewpoint _view = new Viewpoint(new Vector3(0f, 0f, -10f), quaternion.identity, false, 1000f, 1f);

        [SetUp]
        public void ClearLines() => _lines.Clear();

        [Test]
        public void TheOutlineOfAChainTouchesEveryBall()
        {
            ChainShape shape = Shape(Chain(3), chain => chain.Radius = new CurveValue(0.4f, AnimationCurve.Linear(0f, 1f, 1f, 0.25f)));
            ChainPainter.AddRadius(_lines, shape, _view);
            Vector3[] points = _lines.Points.ToArray();
            float[] radii = { 0.4f, 0.25f, 0.1f };
            for (int i = 0; i < 3; i++)
            {
                float distance = points.Min(point => Mathf.Abs((point - shape.Positions[i]).magnitude - radii[i]));
                Assert.Less(distance, 1e-3f);
            }
            // Nothing is further away from the line of bones than the thickest one.
            Assert.LessOrEqual(points.Max(point => Mathf.Abs(point.x)), 0.4f + 1e-3f);
        }

        // A bone has the scale of the joint it starts at, and both of its ends have that one.
        [Test]
        public void ScaledBonesAreThicker()
        {
            ChainShape shape = Shape(Chain(4), chain =>
            {
                chain.Radius = 0.1f;
                chain.Subject.localScale = new Vector3(1f, -2f, 1f);
                chain.Subject.GetChild(0).localScale = Vector3.one * 3f;
            });
            float[] expected = { 0.2f, 0.2f, 0.6f, 0.6f };
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], ChainPainter.RadiusAt(shape.Chain.Radius, shape, i), 1e-6f, $"Bone {i}");
        }

        [Test]
        public void ChainsWithoutRadiusHaveNoOutline()
        {
            ChainPainter.AddRadius(_lines, Shape(Chain(3)), _view);
            Assert.IsTrue(_lines.IsEmpty);
        }

        [Test]
        public void EveryBoneThatCanTurnHasALimit([Values(LimitMode.Cone, LimitMode.Hinge, LimitMode.Polar)] LimitMode mode)
        {
            ChainShape shape = Shape(Chain(4), chain =>
            {
                chain.LimitMode = mode;
                chain.AngleLimitDegrees = new CurveValue(60f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            });
            Assert.IsTrue(LimitShape.TryGet(shape, 0, out LimitShape first));
            Assert.AreEqual(60f, first.AngleLimit, 1e-3f);
            Assert.IsTrue(LimitShape.TryGet(shape, 1, out LimitShape second));
            Assert.AreEqual(30f, second.AngleLimit, 1e-3f);
            Assert.AreEqual(shape.Positions[1], second.Position);
            Assert.Less((second.Middle - Vector3.up).magnitude, 1e-4f);
            // Nothing hangs from the last one.
            Assert.IsFalse(LimitShape.TryGet(shape, 3, out _));
        }

        // The simulation limits what the curve makes of them, like all settings.
        [Test]
        public void TheTiltOfALimitStopsAtHalfATurn([Values(LimitMode.Cone, LimitMode.Hinge, LimitMode.Polar)] LimitMode mode)
        {
            ChainShape shape = Shape(Chain(2), chain =>
            {
                AnimationCurve twice = AnimationCurve.Constant(0f, 1f, 2f);
                chain.LimitMode = mode;
                chain.LimitPitchDegrees = new CurveValue(120f, twice);
                chain.LimitYawDegrees = new CurveValue(-100f, twice);
                chain.LimitRollDegrees = new CurveValue(70f, twice);
            });
            Assert.IsTrue(LimitShape.TryGet(shape, 0, out LimitShape limit));
            Assert.AreEqual(new Vector3(180f, -180f, 140f), limit.TiltDegrees);
        }

        // Of the space that a dragged position is stored in.
        [Test]
        public void TheSizeOfASpaceIsThatOfItsLongestAxis()
        {
            Transform armature = New("Armature"), bone = New("Bone", armature);
            Assert.AreEqual(1f, HandleMath.SizeOf(null));
            Assert.AreEqual(1f, HandleMath.SizeOf(bone));
            armature.localScale = new Vector3(100f, 100f, 100f);
            Assert.AreEqual(100f, HandleMath.SizeOf(bone), 1e-3f);
            armature.localScale = new Vector3(1f, -3f, 0.5f);
            Assert.AreEqual(3f, HandleMath.SizeOf(bone), 1e-5f);
            armature.localScale = Vector3.zero;
            Assert.AreEqual(1f, HandleMath.SizeOf(bone), "Nothing can be divided by 0:");
        }

        [Test]
        public void ARootThatStaysStillHasNoLimit([Values] BranchMode mode)
        {
            YaspChain chain = Chain(2);
            New("Branch", chain.transform).localPosition = Vector3.right;
            chain.LimitMode = LimitMode.Cone;
            chain.BranchMode = mode;
            Assert.AreEqual(mode != BranchMode.Still, LimitShape.TryGet(Shape(chain), 0, out LimitShape limit));
            // The children are at (0, 1, 0) and (1, 0, 0).
            if (mode == BranchMode.FirstChild) Assert.Less((limit.Middle - Vector3.up).magnitude, 1e-4f);
            if (mode == BranchMode.Average) Assert.Less((limit.Middle - new Vector3(1f, 1f, 0f).normalized).magnitude, 1e-4f);
        }

        [Test]
        public void OtherBranchesAlsoStayStill([Values] BranchMode mode)
        {
            YaspChain chain = Chain(3);
            New("Branch", chain.transform.GetChild(0)).localPosition = Vector3.right;
            chain.LimitMode = LimitMode.Hinge;
            chain.BranchMode = mode;
            ChainShape shape = Shape(chain);
            Assert.IsTrue(LimitShape.TryGet(shape, 0, out _));
            Assert.AreEqual(mode != BranchMode.Still, LimitShape.TryGet(shape, 1, out _));
        }

        [Test]
        public void ACapsuleIsAsLongAsItsHeight([ValueSource(nameof(kScales))] Vector3 scale)
        {
            YaspCollider collider = Collider(ColliderShape.Capsule, scale);
            collider.Radius = 0.2f;
            collider.Height = 1f;
            PlacedFrame frame = ColliderPainter.FrameOf(collider);
            ColliderPainter.AddOutline(_lines, collider, _view);
            Vector3 up = frame.Rotation * Vector3.up;
            Assert.AreEqual(0.5f * frame.Scale, _lines.Points.ToArray().Max(point => Vector3.Dot(point - frame.Position, up)), 1e-3f * frame.Scale);
        }

        [Test]
        public void ACapsuleThatIsTooShortIsABall()
        {
            YaspCollider collider = Collider(ColliderShape.Capsule, Vector3.one);
            collider.Radius = 0.5f;
            collider.Height = 0.2f;
            ColliderPainter.AddOutline(_lines, collider, _view);
            Vector3 center = ColliderPainter.FrameOf(collider).Position;
            foreach (Vector3 point in _lines.Points.ToArray()) Assert.AreEqual(0.5f, (point - center).magnitude, 1e-3f);
        }

        [Test]
        public void KeepingBonesInsideLooksDifferentExceptForPlanes([Values] ColliderShape shape)
        {
            YaspCollider collider = Collider(shape, Vector3.one);
            collider.Radius = 0.5f;
            collider.Height = 2f;
            ColliderPainter.AddOutline(_lines, collider, _view);
            Vector3[] outside = _lines.Points.ToArray();
            _lines.Clear();
            collider.KeepInside = true;
            ColliderPainter.AddOutline(_lines, collider, _view);
            if (shape == ColliderShape.Plane) CollectionAssert.AreEqual(outside, _lines.Points.ToArray());
            else CollectionAssert.AreNotEqual(outside, _lines.Points.ToArray());
        }

        // The way back has to end up at the same place, or a collider would jump when it is dragged.
        [Test]
        public void WorldAndLocalValuesFitTogether([ValueSource(nameof(kScales))] Vector3 outer, [ValueSource(nameof(kScales))] Vector3 inner)
        {
            PlacedFrame frame = Frame(outer, inner, out Vector3 position, out Vector3 degrees);
            Assert.IsTrue(frame.IsUsable);
            Assert.Less((frame.ToLocalPosition(frame.Position) - position).magnitude, 1e-4f);
            quaternion turned = frame.ToLocalRotation(frame.Rotation);
            Assert.AreEqual(1f, Mathf.Abs(math.dot(turned, quaternion.EulerZXY(math.radians(degrees)))), 1e-4f);
        }

        [TestCase(0f, 1f, 1f)]
        [TestCase(0f, 0f, 0f)]
        public void WithoutSizeNothingCanBeDragged(float x, float y, float z) =>
            Assert.IsFalse(Frame(Vector3.one, new Vector3(x, y, z), out _, out _).IsUsable);

        [Test]
        public void SourcesShareTheWeight()
        {
            var constraint = NewComponent<YaspPositionConstraint>("Hat");
            constraint.Weight = 0.5f;
            constraint.Sources.Add(new ConstraintSource(New("A"), 3f));
            constraint.Sources.Add(new ConstraintSource(null, 100f));
            constraint.Sources.Add(new ConstraintSource(New("B"), 1f));
            Assert.AreEqual(0.375f, ConstraintOffsets.Share(constraint, 0), 1e-6f);
            Assert.AreEqual(0.125f, ConstraintOffsets.Share(constraint, 2), 1e-6f);
            constraint.HoldInWorld = true;
            Assert.AreEqual(0f, ConstraintOffsets.Share(constraint, 0));
        }

        [Test]
        public void ThePositionOffsetLeadsBackToItself([Values] bool inLocalSpace)
        {
            Transform parent = New("Parent");
            parent.localPosition = new Vector3(5f, 0f, 1f);
            parent.localScale = new Vector3(2f, 1f, -3f);
            var constraint = New("Hat", parent).gameObject.AddComponent<YaspPositionConstraint>();
            constraint.InLocalSpace = inLocalSpace;
            Assert.IsFalse(ConstraintOffsets.TryGetPosition(constraint, out _));
            Transform source = New("Source", parent);
            source.localPosition = Vector3.one;
            constraint.Sources.Add(new ConstraintSource(source));
            constraint.PositionOffset = new Vector3(0f, 1f, 0.5f);
            Assert.IsTrue(ConstraintOffsets.TryGetPosition(constraint, out Vector3 world));
            Assert.Less((ConstraintOffsets.OffsetFor(constraint, world) - constraint.PositionOffset).magnitude, 1e-4f);
        }

        // The handles are where the simulation puts the target.
        [Test]
        public void OffsetHandlesAgreeWithTheSimulation([Values] bool inLocalSpace, [Values(1, 2)] int sources, [Values(1f, 0.5f)] float weight)
        {
            Transform parent = New("Parent");
            parent.localPosition = new Vector3(5f, 0f, 1f);
            parent.localRotation = quaternion.EulerZXY(0.3f, 1f, 2f);
            parent.localScale = new Vector3(2f, 1f, 3f);
            var position = New("Hat", parent).gameObject.AddComponent<YaspPositionConstraint>();
            var child = New("Bag", parent).gameObject.AddComponent<YaspParentConstraint>();
            for (int i = 0; i < sources; i++)
            {
                Transform source = New("Source " + i, parent);
                source.localPosition = new Vector3(1f, i, 2f);
                source.localRotation = quaternion.EulerZXY(1f, 0.2f * i, 0f);
                source.localScale = new Vector3(1f, 2f, 0.5f);
                position.Sources.Add(new ConstraintSource(source, weight));
                if (i == 0) child.Sources.Add(new ConstraintSource(source) { PositionOffset = new Vector3(0f, 1f, 0.5f), RotationOffsetDegrees = new Vector3(10f, 20f, 30f) });
            }
            position.PositionOffset = new Vector3(0f, 1f, 0.5f);
            position.InLocalSpace = child.InLocalSpace = inLocalSpace;

            SceneDescription scene = SceneDescriptionBuilder.Build(parent, new YaspComponent[] { position, child });
            using var simulation = new SimScene(scene.Simulation);
            for (int i = 0; i < scene.Nodes.Count; i++)
                if (scene.Simulation.Nodes[i].WorldInput) simulation.SetInputWorld(i, PlacedFrame.Pose(scene.Nodes[i]));
            simulation.Advance(0f);
            Assert.IsTrue(ConstraintOffsets.TryGetPosition(position, out Vector3 world));
            Assert.Less(((Vector3)simulation.GetOutputWorld(scene.Nodes.IndexOf(position.transform)).Position - world).magnitude, 1e-4f);
            PlacedFrame frame = ConstraintOffsets.FrameOf(child, child.Sources[0]);
            WorldPose bag = simulation.GetOutputWorld(scene.Nodes.IndexOf(child.transform));
            Assert.Less(((Vector3)bag.Position - frame.Position).magnitude, 1e-4f);
            Assert.AreEqual(1f, math.abs(math.dot(bag.Rotation, (quaternion)frame.Rotation)), 1e-5f);

            // And back.
            Assert.Less((frame.ToLocalPosition(frame.Position) - child.Sources[0].PositionOffset).magnitude, 1e-4f);
        }

        [Test]
        public void EveryConstraintShowsItsSources()
        {
            foreach (YaspConstraint constraint in new YaspConstraint[]
            {
                NewComponent<YaspPositionConstraint>(), NewComponent<YaspRotationConstraint>(), NewComponent<YaspScaleConstraint>(),
                NewComponent<YaspParentConstraint>(), NewComponent<YaspAimConstraint>(), NewComponent<YaspLookAtConstraint>()
            })
            {
                constraint.Sources.Add(new ConstraintSource(null));
                _lines.Clear();
                ConstraintPainter.AddSources(_lines, constraint, _view);
                int empty = _lines.Points.Length;
                Transform source = New("Source");
                source.localPosition = new Vector3(3f, 1f, 0f);
                constraint.Sources.Add(new ConstraintSource(source));
                _lines.Clear();
                ConstraintPainter.AddSources(_lines, constraint, _view);
                Assert.Greater(_lines.Points.Length, empty, constraint.GetType().Name);
                CollectionAssert.Contains(_lines.Points.ToArray(), source.position);

                _lines.Clear();
                ConstraintPainter.AddAim(_lines, constraint, _view);
                ConstraintPainter.AddUp(_lines, constraint, _view);
                Assert.AreEqual(constraint is YaspAimConstraint || constraint is YaspLookAtConstraint, !_lines.IsEmpty, constraint.GetType().Name);
            }
        }

        [Test]
        public void EveryKindOfUpWorksWithoutAnObject([Values] AimUpMode mode)
        {
            var constraint = NewComponent<YaspAimConstraint>("Eye");
            constraint.UpMode = mode;
            constraint.UpVector = Vector3.zero;
            constraint.AimAxis = Vector3.zero;
            ConstraintPainter.AddAim(_lines, constraint, _view);
            Assert.IsTrue(_lines.IsEmpty);
            ConstraintPainter.AddUp(_lines, constraint, _view);
            Assert.AreEqual(mode == AimUpMode.None, _lines.IsEmpty);
        }

        private PlacedFrame Frame(Vector3 outer, Vector3 inner, out Vector3 position, out Vector3 degrees)
        {
            Transform parent = New("Outer");
            parent.localScale = outer;
            parent.localRotation = quaternion.EulerXYZ(0.4f, -1f, 2f);
            Transform space = New("Inner", parent);
            space.localScale = inner;
            space.localPosition = new Vector3(1f, 2f, 3f);
            space.localRotation = quaternion.EulerXYZ(-0.7f, 0.2f, 0.9f);
            position = new Vector3(0.3f, -0.2f, 0.1f);
            degrees = new Vector3(20f, -70f, 110f);
            return new PlacedFrame(space, position, degrees);
        }

        private ChainShape Shape(YaspChain chain, System.Action<YaspChain> change = null)
        {
            change?.Invoke(chain);
            ChainShape shape = new ChainShapes().Get(chain);
            shape.ReadPositions();
            return shape;
        }

        private YaspChain Chain(int bones) =>
            NewLine(New("Character"), Enumerable.Range(0, bones).Select(i => "Bone " + i).ToArray())[0].gameObject.AddComponent<YaspChain>();

        private YaspCollider Collider(ColliderShape shape, Vector3 scale)
        {
            var collider = NewComponent<YaspCollider>("Arm");
            collider.Shape = shape;
            collider.Position = new Vector3(0.1f, 0.2f, 0.3f);
            collider.RotationDegrees = new Vector3(0f, 20f, 40f);
            collider.transform.localScale = scale;
            return collider;
        }
    }
}
