using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // The handles for the offsets of rotation, aim, look at and scale constraints. Uses nothing that only exists in Unity itself.
    public class ConstraintOffsetTests : SceneFixture
    {
        private static Type[] Turning => new[] { typeof(YaspRotationConstraint), typeof(YaspAimConstraint), typeof(YaspLookAtConstraint) };

        // Uneven, and mirrored.
        private static readonly Vector3[] kScales = { Vector3.one, new Vector3(2f, 1f, 3f), new Vector3(-1f, 2f, 1f), new Vector3(1f, -1f, -1f) };

        [Test]
        public void TurnsLikeTheSimulation(
            [ValueSource(nameof(Turning))] Type type, [ValueSource(nameof(kScales))] Vector3 scale, [Values] bool inLocalSpace, [Values(1, 2)] int sources)
        {
            YaspConstraint constraint = Create(type, scale, sources);
            constraint.InLocalSpace = inLocalSpace;
            SetOffset(constraint, new Vector3(10f, 20f, 30f));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(constraint, out PlacedFrame frame));
            AssertSame(Simulate(constraint).Rotation, frame.Rotation);
            Assert.Less((frame.Position - constraint.transform.position).magnitude, 1e-4f);
        }

        [Test]
        public void EveryKindOfUpTurnsLikeTheSimulation([Values] AimUpMode mode, [Values] bool inLocalSpace)
        {
            var aim = (YaspAimConstraint)Create(typeof(YaspAimConstraint), kScales[1], 1);
            aim.UpMode = mode;
            aim.UpVector = new Vector3(1f, 2f, 0f);
            aim.AimAxis = Vector3.right;
            aim.UpObject = New("Up", aim.transform.parent);
            aim.UpObject.localPosition = new Vector3(0f, 4f, 1f);
            aim.UpObject.localRotation = quaternion.EulerZXY(0.5f, 0f, 1f);
            aim.InLocalSpace = inLocalSpace;
            SetOffset(aim, new Vector3(10f, 20f, 30f));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(aim, out PlacedFrame frame));
            AssertSame(Simulate(aim).Rotation, frame.Rotation);
        }

        // With three of them, their scale in the world can't tell any more which axes are mirrored.
        [Test]
        public void StronglySkewedParentsTurnLikeTheSimulation([ValueSource(nameof(Turning))] Type type)
        {
            YaspConstraint constraint = Create(type, new Vector3(1f, 0.2f, -5f), 2);
            Transform parent = constraint.transform.parent, top = New("Top"), above = New("Above", top);
            top.localRotation = quaternion.EulerZXY(-0.9f, 0.8f, 1.1f);
            top.localScale = new Vector3(-0.2f, 0.2f, 5f);
            above.localRotation = quaternion.EulerZXY(0.7f, -1f, 0.8f);
            above.localScale = new Vector3(-0.2f, -5f, 5f);
            parent.SetParent(above, false);
            parent.localRotation = quaternion.EulerZXY(-0.3f, 1.2f, 1.3f);
            SetOffset(constraint, new Vector3(10f, 20f, 30f));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(constraint, out PlacedFrame frame));
            AssertSame(Simulate(constraint).Rotation, frame.Rotation);
        }

        [Test]
        public void MirroredParentsBelowEachOtherTurnLikeTheSimulation(
            [ValueSource(nameof(Turning))] Type type, [ValueSource(nameof(kScales))] Vector3 outer, [ValueSource(nameof(kScales))] Vector3 inner)
        {
            YaspConstraint constraint = Create(type, inner, 2);
            Transform above = New("Above");
            above.localRotation = quaternion.EulerZXY(-0.6f, 0.4f, 1f);
            above.localScale = outer;
            constraint.transform.parent.SetParent(above, false);
            SetOffset(constraint, new Vector3(10f, 20f, 30f));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(constraint, out PlacedFrame frame));
            AssertSame(Simulate(constraint).Rotation, frame.Rotation);
        }

        // The target ends up as it was dragged.
        [Test]
        public void ADraggedRotationIsWhatTheSimulationGives(
            [ValueSource(nameof(Turning))] Type type, [ValueSource(nameof(kScales))] Vector3 scale, [Values] bool inLocalSpace)
        {
            YaspConstraint constraint = Create(type, scale, 2);
            constraint.InLocalSpace = inLocalSpace;
            SetOffset(constraint, new Vector3(10f, 20f, 30f));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(constraint, out PlacedFrame frame));
            quaternion dragged = math.mul(quaternion.EulerZXY(0.4f, -0.7f, 0.2f), frame.Rotation);
            SetOffset(constraint, ConstraintOffsets.OffsetFor(constraint, frame, dragged));
            AssertSame(dragged, Simulate(constraint).Rotation);
        }

        [Test]
        public void TheRotationOffsetLeadsBackToItself([ValueSource(nameof(Turning))] Type type)
        {
            YaspConstraint constraint = Create(type, kScales[2], 2);
            // Further than half a turn, as it can be typed in.
            var offset = new Vector3(10f, 190f, -300f);
            SetOffset(constraint, offset);
            Assert.AreEqual(offset, ConstraintOffsets.RotationOffset(constraint));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(constraint, out PlacedFrame frame));
            Assert.Less((ConstraintOffsets.OffsetFor(constraint, frame, frame.Rotation) - offset).magnitude, 0.01f);
        }

        // Also when the target only goes a part of the way, or isn't moved at all.
        [Test]
        public void WhatIsShownDoesNotDependOnHowMuchIsUsed([ValueSource(nameof(Turning))] Type type, [Values(0f, 0.3f)] float weight)
        {
            YaspConstraint constraint = Create(type, kScales[1], 2);
            SetOffset(constraint, new Vector3(10f, 20f, 30f));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(constraint, out PlacedFrame all));
            constraint.Weight = weight;
            constraint.HoldInWorld = true;
            constraint.SmoothingSeconds = 1f;
            constraint.Active = false;
            SetAxes(constraint, new AxisMask(true, false, false));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(constraint, out PlacedFrame part));
            AssertSame(all.Rotation, part.Rotation);
        }

        [Test]
        public void WithoutAnythingToFollowThereIsNoHandle([ValueSource(nameof(Turning))] Type type)
        {
            var constraint = (YaspConstraint)New("Hat").gameObject.AddComponent(type);
            Assert.IsFalse(ConstraintOffsets.TryGetRotation(constraint, out _));
            constraint.Sources.Add(new ConstraintSource(null));
            Assert.IsFalse(ConstraintOffsets.TryGetRotation(constraint, out _));
            Transform source = New("Source");
            source.localPosition = Vector3.one;
            constraint.Sources.Add(new ConstraintSource(source, 0f));
            Assert.IsFalse(ConstraintOffsets.TryGetRotation(constraint, out _));
            constraint.Sources.Add(new ConstraintSource(source));
            Assert.IsTrue(ConstraintOffsets.TryGetRotation(constraint, out _));
            // Nothing can point at something in the same place.
            source.localPosition = Vector3.zero;
            Assert.AreEqual(constraint is YaspRotationConstraint, ConstraintOffsets.TryGetRotation(constraint, out _));
        }

        [TestCase(1f)]
        [TestCase(0.5f)]
        [TestCase(1f, 1f)]
        [TestCase(0.5f, 0.5f)]
        [TestCase(3f, 1f)]
        [TestCase(2f, 0f)]
        [TestCase(0f, 1f, 1f)]
        [TestCase(1f, 0.05f)]
        [TestCase(0.05f, 0.5f, 0.2f)]
        public void ScalesLikeTheSimulation(params float[] weights)
        {
            YaspScaleConstraint constraint = CreateScale(weights);
            float3 without = Simulate(constraint).Scale;
            constraint.ScaleOffset = new Vector3(2f, 0.5f, -1.5f);
            float3 with = Simulate(constraint).Scale;
            Assert.IsTrue(ConstraintOffsets.TryGetScale(constraint, out Vector3 factor));
            Assert.Less(math.cmax(math.abs(with / without / (float3)factor - 1f)), 1e-4f, $"{with / without} and {factor}");

            // The target becomes as large as it was dragged, up to the digits that were left out.
            Vector3 dragged = factor;
            dragged.x *= 1.7f;
            constraint.ScaleOffset = ConstraintOffsets.OffsetFor(constraint, dragged);
            Assert.AreEqual(dragged.x, Simulate(constraint).Scale.x / without.x, 0.03f * dragged.x);
        }

        // C7b. The simulation, the handle and Activate agree on how strong an offset of 2 is.
        [TestCase(2f, 0f, 1f, 1f)]
        [TestCase(2f, 1f, 1f, 0.05f)]
        [TestCase(4f, 0.5f)]
        [TestCase(4f, 0.5f, 0.5f)]
        [TestCase(4f, 0.1f, 0.5f, 0.2f)]
        public void TheScaleOffsetGoesByTheLargestWeight(float expected, params float[] weights)
        {
            YaspScaleConstraint constraint = CreateScale(weights);
            float3 without = Simulate(constraint).Scale;
            constraint.ScaleOffset = new Vector3(2f, 1f, 1f);
            Assert.AreEqual(expected, Simulate(constraint).Scale.x / without.x, 1e-4f, "Simulation");
            Assert.IsTrue(ConstraintOffsets.TryGetScale(constraint, out Vector3 factor));
            Assert.AreEqual(expected, factor.x, 1e-4f, "Handle");
            Assert.AreEqual(3f, ConstraintOffsets.OffsetFor(constraint, new Vector3(Mathf.Pow(3f, Mathf.Log(expected, 2f)), 1f, 1f)).x, 0.03f, "Dragged");

            constraint.transform.localScale = without * new float3(expected, 1f, 1f);
            Assert.AreEqual(2f, ConstraintActivation.Find(constraint).ScaleOffset.x, 1e-4f, "Activate");
        }

        [TestCase(1f, 1f)]
        [TestCase(0.3f, 0.5f)]
        public void OtherAxesKeepTheirScaleOffset(params float[] weights)
        {
            YaspScaleConstraint constraint = CreateScale(weights);
            var offset = new Vector3(1.234567f, 0f, -0.0123456f);
            constraint.ScaleOffset = offset;
            Assert.IsTrue(ConstraintOffsets.TryGetScale(constraint, out Vector3 factor));
            Assert.AreEqual(offset, ConstraintOffsets.OffsetFor(constraint, factor));
            factor.x *= 2f;
            Vector3 dragged = ConstraintOffsets.OffsetFor(constraint, factor);
            Assert.Greater(dragged.x, offset.x);
            Assert.AreEqual(offset.y, dragged.y);
            Assert.AreEqual(offset.z, dragged.z);
        }

        // As many digits as can be seen, however large it is.
        [TestCase(1.23456f, 1.23f)]
        [TestCase(0.00123456f, 0.00123f)]
        [TestCase(-123.456f, -123f)]
        public void ScaleOffsetsAreNiceToRead(float value, float expected)
        {
            YaspScaleConstraint constraint = CreateScale(1f);
            Assert.AreEqual(expected, ConstraintOffsets.OffsetFor(constraint, new Vector3(value, 1f, 1f)).x, Mathf.Abs(expected) * 1e-5f);
        }

        [Test]
        public void ScaleNeedsSomethingToFollow()
        {
            var constraint = NewComponent<YaspScaleConstraint>();
            constraint.ScaleOffset = new Vector3(2f, 3f, 4f);
            constraint.Sources.Add(new ConstraintSource(null));
            constraint.Sources.Add(new ConstraintSource(New("Source"), 0f));
            Assert.IsFalse(ConstraintOffsets.TryGetScale(constraint, out _));
            Assert.AreEqual(constraint.ScaleOffset, ConstraintOffsets.OffsetFor(constraint, Vector3.one));
        }

        private YaspConstraint Create(Type type, Vector3 scale, int sources)
        {
            Transform parent = New("Parent");
            parent.localPosition = new Vector3(5f, 0f, 1f);
            parent.localRotation = quaternion.EulerZXY(0.3f, 1f, 2f);
            parent.localScale = scale;
            Transform hat = New("Hat", parent);
            hat.localPosition = new Vector3(0.5f, 1f, 0f);
            hat.localRotation = quaternion.EulerZXY(1f, 1f, 0f);
            var constraint = (YaspConstraint)hat.gameObject.AddComponent(type);
            for (int i = 0; i < sources; i++)
            {
                Transform source = New("Source " + i, parent);
                source.localPosition = new Vector3(1f, i, 2f);
                source.localRotation = quaternion.EulerZXY(1f, 0.2f + i, 0f);
                constraint.Sources.Add(new ConstraintSource(source, i + 0.5f));
            }
            return constraint;
        }

        private YaspScaleConstraint CreateScale(params float[] weights)
        {
            var constraint = (YaspScaleConstraint)Create(typeof(YaspScaleConstraint), new Vector3(2f, 1f, 3f), 0);
            foreach (float weight in weights)
            {
                Transform source = New("Source", constraint.transform.parent);
                source.localScale = new Vector3(2f, 3f, 0.5f);
                constraint.Sources.Add(new ConstraintSource(source, weight));
            }
            constraint.Sources.Add(new ConstraintSource(null, 5f));
            return constraint;
        }

        private static void SetOffset(YaspConstraint constraint, Vector3 degrees)
        {
            switch (constraint)
            {
                case YaspRotationConstraint rotation: rotation.RotationOffsetDegrees = degrees; break;
                case YaspAimConstraint aim: aim.RotationOffsetDegrees = degrees; break;
                case YaspLookAtConstraint lookAt: lookAt.RotationOffsetDegrees = degrees; break;
            }
        }

        private static void SetAxes(YaspConstraint constraint, AxisMask axes)
        {
            switch (constraint)
            {
                case YaspRotationConstraint rotation: rotation.RotationAxes = axes; break;
                case YaspAimConstraint aim: aim.RotationAxes = axes; break;
                case YaspLookAtConstraint lookAt: lookAt.RotationAxes = axes; break;
            }
        }

        // Where the constraint puts its target: the rotation in the world, and the local scale.
        private static (quaternion Rotation, float3 Scale) Simulate(YaspConstraint constraint)
        {
            SceneDescription scene = SceneDescriptionBuilder.Build(constraint.transform.root, new YaspComponent[] { constraint });
            using var simulation = new SimScene(scene.Simulation);
            for (int i = 0; i < scene.Nodes.Count; i++)
                if (scene.Simulation.Nodes[i].WorldInput) simulation.SetInputWorld(i, ConstraintActivation.PoseOf(scene.Nodes[i]));
            simulation.Advance(0f);
            int target = scene.Nodes.IndexOf(constraint.transform);
            return (simulation.GetOutputWorld(target).Rotation, simulation.GetOutputLocal(target).Scale);
        }

        private static void AssertSame(quaternion expected, quaternion actual) =>
            Assert.AreEqual(1f, math.abs(math.dot(expected, actual)), 1e-5f, $"{expected} and {actual}");
    }
}
