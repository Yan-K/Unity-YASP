using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Only numbers, so this also runs outside of Unity.
    public class DrawingTests
    {
        private const float kPixelsPerMeter = 500f;

        private static readonly Quaternion kRest = quaternion.EulerXYZ(0.3f, 1f, 2f);

        private static readonly Vector3[] kPlaces = { new Vector3(0f, 0f, 1f), new Vector3(1f, -0.5f, 3f), new Vector3(-20f, 10f, 60f) };

        [Test]
        public void ShiftMovesEverythingByTheSamePixels([Values] bool isOrthographic, [ValueSource(nameof(kPlaces))] Vector3 place)
        {
            Viewpoint view = View(isOrthographic);
            Vector3 from = view.Position + view.Right * place.x + view.Up * place.y + view.Forward * place.z;
            Vector2 moved = ToPixels(view, view.Shift(3f, -2f).MultiplyPoint3x4(from)) - ToPixels(view, from);
            Assert.AreEqual(3f, moved.x, 0.02f);
            Assert.AreEqual(-2f, moved.y, 0.02f);
        }

        [Test]
        public void PointsLookEquallyLargeAtAnyDistance([Values] bool isOrthographic, [ValueSource(nameof(kPlaces))] Vector3 place)
        {
            Viewpoint view = View(isOrthographic);
            Vector3 from = view.Position + view.Right * place.x + view.Up * place.y + view.Forward * place.z;
            // Two pixels for each point.
            Assert.AreEqual(2f, (ToPixels(view, from + view.Up * view.PointSize(from)) - ToPixels(view, from)).magnitude, 0.01f);
        }

        [Test]
        public void PlacesBehindTheCameraDoNotTurnAround()
        {
            Viewpoint view = View(false);
            float size = view.PointSize(view.Position - view.Forward * 5f);
            Assert.Greater(size, 0f);
            Assert.Less(size, 0.001f);
        }

        [Test]
        public void ArcsStartAndEndWhereTheyShould()
        {
            var lines = new LineBuffer();
            lines.AddArc(Vector3.one, Vector3.right * 2f, Vector3.up * 2f, -30f, 200f, 64);
            Vector3[] points = lines.Points.ToArray();
            Assert.AreEqual(128, points.Length);
            AssertNear(Vector3.one + OnCircle(-30f) * 2f, points[0], 1e-4f);
            AssertNear(Vector3.one + OnCircle(200f) * 2f, points[127], 1e-4f);
            for (int i = 2; i < points.Length; i += 2) Assert.AreEqual(points[i - 1], points[i]);
        }

        // Every point, on a circle that isn't parallel to any axis.
        [Test]
        public void ArcsGoThroughTheirAngles([Values(1, 8, 32, 64)] int segments, [Values(360f, -75f)] float to)
        {
            const float from = 20f;
            Vector3 center = new Vector3(3f, -2f, 0.5f), x = kRest * Vector3.right * 1.5f, y = kRest * Vector3.up * 0.4f;
            var lines = new LineBuffer();
            lines.AddArc(center, x, y, from, to, segments);
            Vector3[] points = lines.Points.ToArray();
            Assert.AreEqual(segments * 2, points.Length);
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 on = OnCircle(from + (to - from) * ((i + 1) / 2) / segments);
                AssertNear(center + x * on.x + y * on.y, points[i], 1e-5f);
            }
        }

        // One bad number would draw lines across the whole view. The lines around it stay.
        [Test]
        public void ABadArcLeavesOutAllOfItsLines([Values(float.NaN, float.PositiveInfinity)] float bad, [Values(0, 1, 2, 3, 4)] int where)
        {
            var lines = new LineBuffer();
            lines.AddLine(Vector3.zero, Vector3.one);
            Vector3 At(int part, Vector3 good) => part == where ? new Vector3(good.x, bad, good.z) : good;
            lines.AddArc(At(0, Vector3.zero), At(1, Vector3.right), At(2, Vector3.up), where == 3 ? bad : 0f, where == 4 ? bad : 90f, 16);
            lines.AddCircle(Vector3.zero, Vector3.right, Vector3.up, 0);
            lines.AddLine(Vector3.one, Vector3.zero);
            CollectionAssert.AreEqual(new[] { Vector3.zero, Vector3.one, Vector3.one, Vector3.zero }, lines.Points.ToArray());
        }

        // Also when it has to grow in the middle of an arc, or to more than twice its size.
        [Test]
        public void ArcsFitAfterOtherLines([Values(500, 510, 512)] int before, [Values(8, 3000)] int segments)
        {
            var lines = new LineBuffer();
            for (int i = 0; i < before; i++) lines.AddLine(Vector3.right * i, Vector3.up * i);
            lines.AddArc(Vector3.zero, Vector3.right, Vector3.up, 0f, 90f, segments);
            lines.AddLine(Vector3.one, Vector3.zero);
            Vector3[] points = lines.Points.ToArray();
            Assert.AreEqual((before + segments + 1) * 2, points.Length);
            Assert.AreEqual(Vector3.up * (before - 1), points[before * 2 - 1]);
            AssertNear(Vector3.right, points[before * 2], 1e-5f);
            AssertNear(Vector3.up, points[points.Length - 3], 1e-3f);
            Assert.AreEqual(Vector3.one, points[points.Length - 2]);
        }

        [Test]
        public void BadPositionsAreLeftOut([Values(float.NaN, float.PositiveInfinity, float.NegativeInfinity)] float bad)
        {
            var lines = new LineBuffer();
            lines.AddLine(Vector3.zero, new Vector3(0f, bad, 0f));
            lines.AddDashes(new Vector3(bad, 0f, 0f), Vector3.one, 0.1f);
            lines.AddCircle(Vector3.zero, Vector3.right * bad, Vector3.up, 8);
            Assert.IsTrue(lines.IsEmpty);
        }

        [Test]
        public void ManyLinesFit()
        {
            var lines = new LineBuffer();
            for (int i = 0; i < 5000; i++) lines.AddLine(Vector3.right * i, Vector3.up * i);
            Assert.AreEqual(10000, lines.Points.Length);
            Assert.AreEqual(Vector3.up * 4999f, lines.Points[9999]);
            lines.Clear();
            Assert.IsTrue(lines.IsEmpty);
        }

        // However long the line is, or if the size of a dash makes no sense.
        [TestCase(1f, 0.05f, ExpectedResult = 10)]
        [TestCase(1f, 100f, ExpectedResult = 1)]
        [TestCase(1000000f, 0.01f, ExpectedResult = 200)]
        [TestCase(1f, 0f, ExpectedResult = 200)]
        [TestCase(0f, 0.05f, ExpectedResult = 0)]
        public int DashesAreLimited(float length, float dash)
        {
            var lines = new LineBuffer();
            lines.AddDashes(Vector3.zero, Vector3.right * length, dash);
            return lines.Points.Length / 2;
        }

        // Every line of sight to the outline touches the ball in exactly one point.
        [Test]
        public void TheOutlineOfABallIsWhatTheCameraSees([Values] bool isOrthographic, [Values(0.1f, 0.5f, 1.9f)] float radius)
        {
            Viewpoint view = View(isOrthographic);
            Vector3 center = view.Position + view.Forward * 2f + view.Right * 0.7f;
            var lines = new LineBuffer();
            Marks.AddBall(lines, center, radius, view);
            Assert.IsFalse(lines.IsEmpty);
            foreach (Vector3 point in lines.Points.ToArray())
            {
                Assert.AreEqual(radius, (point - center).magnitude, 1e-4f);
                Vector3 sight = isOrthographic ? view.Forward : (point - view.Position).normalized;
                Assert.AreEqual(0f, Vector3.Dot(sight, (point - center).normalized), 1e-3f);
            }
        }

        [Test]
        public void ABallAroundTheCameraStillWorks()
        {
            Viewpoint view = View(false);
            var lines = new LineBuffer();
            Marks.AddBall(lines, view.Position + view.Forward * 0.1f, 5f, view);
            Assert.IsFalse(lines.IsEmpty);
        }

        // The colour itself or its shadow has to be different enough from whatever is behind it.
        [Test]
        public void EveryColorCanBeSeenInFrontOfAnyGray()
        {
            Color[] colors = { Palette.Bone, Palette.Excluded, Palette.Limit, Palette.Collider, Palette.Constraint, Palette.Up };
            for (int i = 0; i <= 20; i++)
            {
                float gray = i / 20f;
                float shadow = Contrast(ToLinear(gray * (1f - Palette.Shadow.a)), gray);
                foreach (Color color in colors) Assert.Greater(Mathf.Max(shadow, Contrast(Brightness(color), gray)), 2f, $"{color} in front of {gray}");
            }
        }

        [TestCase(0.123456f, 0.0012f, ExpectedResult = 0.123f)]
        [TestCase(0.123456f, 0.01f, ExpectedResult = 0.12f)]
        [TestCase(12.3456f, 3f, ExpectedResult = 12f)]
        [TestCase(0.123456f, 0f, ExpectedResult = 0.123456f)]
        [TestCase(0.123456f, float.NaN, ExpectedResult = 0.123456f)]
        public float ValuesHaveOnlyTheDigitsThatCanBeSeen(float value, float precision) => HandleMath.Tidy(value, precision);

        // The bones multiply the setting, often by 100 with the armature of a model. The first one is as without any scale.
        [TestCase(0.0314159f, 1f, 0.0015f, ExpectedResult = 0.031f)]
        [TestCase(0.0314159f, 100f, 0.0015f, ExpectedResult = 0.00031f)]
        [TestCase(0.0314159f, 0.01f, 0.0015f, ExpectedResult = 3.1f)]
        public float LengthsAreAsPreciseAtAnyScale(float length, float scale, float precision) => HandleMath.LengthFor(length, scale, precision);

        [Test]
        public void AxesThatWereNotDraggedKeepEveryDigit()
        {
            Vector3 tidy = HandleMath.Tidy(new Vector3(0.123456f, 1f, 2f), new Vector3(0.1234561f, 1.500031f, 2f), 0.001f);
            Assert.AreEqual(new Vector3(0.123456f, 1.5f, 2f), tidy);
        }

        [TestCase(0f, 190f, 0f, 0f, 170f, 0f, 0f, 170f, 0f)]
        [TestCase(0f, 350f, 0f, 0f, 10f, 0f, 0f, 370f, 0f)]
        [TestCase(0f, -10f, 0f, 0f, 350f, 0f, 0f, -10f, 0f)]
        // Unity never gives more than 90 degrees around X. These are the same rotation.
        [TestCase(100f, 0f, 0f, 75f, 180f, 180f, 105f, 0f, 0f)]
        public void AnglesStayCloseToTheOldOnes(float oldX, float oldY, float oldZ, float x, float y, float z, float nearX, float nearY, float nearZ) =>
            AssertNear(new Vector3(nearX, nearY, nearZ), HandleMath.NearestDegrees(new Vector3(oldX, oldY, oldZ), new Vector3(x, y, z)), 1e-3f);

        [TestCase(30f, 45f, ExpectedResult = 45f)]
        [TestCase(5f, -3f, ExpectedResult = 0f)]
        [TestCase(175f, -179f, ExpectedResult = 180f)]
        [TestCase(175f, 180f, ExpectedResult = 180f)]
        public float AnglesOfLimitsStopAtTheirEnds(float old, float dragged) => HandleMath.LimitAngle(old, dragged);

        private static IEnumerable<LimitShape> Limits(LimitMode mode, float bend, float side)
        {
            foreach (Vector3 direction in new[] { Vector3.up, Vector3.right, Vector3.forward, new Vector3(1f, 2f, 3f).normalized, kRest * Vector3.down })
                foreach (Vector3 tilt in new[] { Vector3.zero, new Vector3(20f, -50f, 130f) })
                    yield return LimitShape.Create(mode, WorldPose.Identity, Vector3.one, direction, kRest, tilt, bend, side, 0.5f);
        }

        [Test]
        public void TheRimOfAConeHasTheAngleEverywhere([Values(0f, 30f, 90f, 150f)] float angle)
        {
            foreach (LimitShape limit in Limits(LimitMode.Cone, angle, 0f))
                foreach (Vector3 direction in Directions(limit))
                    Assert.AreEqual(math.cos(math.radians(angle)), Vector3.Dot(direction, limit.Middle), 1e-3f);
        }

        [Test]
        public void AHingeIsFlat([Values(30f, 180f)] float angle)
        {
            foreach (LimitShape limit in Limits(LimitMode.Hinge, angle, 0f))
                foreach (Vector3 direction in Directions(limit))
                {
                    Assert.AreEqual(0f, Vector3.Dot(direction, limit.Axis), 1e-3f);
                    Assert.GreaterOrEqual(Vector3.Dot(direction, limit.Middle), math.cos(math.radians(angle)) - 1e-3f);
                }
        }

        [Test]
        public void APolarLimitStaysWithinBothAngles()
        {
            foreach (LimitShape limit in Limits(LimitMode.Polar, 60f, 25f))
                foreach (Vector3 direction in Directions(limit))
                    Assert.LessOrEqual(Mathf.Abs(Vector3.Dot(direction, limit.Axis)), math.sin(math.radians(25f)) + 1e-3f);
        }

        [Test]
        public void LimitsAroundEverythingOnlyShowWhatIsLeft()
        {
            Assert.IsEmpty(Limits(LimitMode.Cone, 180f, 0f).SelectMany(Directions));
            Assert.IsEmpty(Limits(LimitMode.Polar, 180f, 180f).SelectMany(Directions));
            Assert.IsNotEmpty(Limits(LimitMode.Hinge, 180f, 0f).SelectMany(Directions));
        }

        [Test]
        public void WithoutTurningTheMiddleOfALimitIsTheRestPose([Values] LimitMode mode)
        {
            Vector3 direction = new Vector3(1f, 2f, 3f).normalized;
            LimitShape limit = LimitShape.Create(mode, WorldPose.Identity, Vector3.zero, direction, kRest, Vector3.zero, 30f, 30f, 1f);
            AssertNear(direction, limit.Middle, 1e-4f);
            AssertNear(direction, limit.Direction(0f, 0f), 1e-4f);
        }

        // The simulation leaves bones alone that are on one of the lines, and pulls those back that are a bit further out.
        [Test]
        public void LimitsShowWhatTheSimulationDoes([Values(LimitMode.Cone, LimitMode.Hinge, LimitMode.Polar)] LimitMode mode, [Values(20f, 70f, 110f)] float bend)
        {
            var settings = LimitSettings.FromDegrees((LimitKind)mode, bend, 25f, float3.zero);
            foreach (LimitShape limit in Limits(mode, bend, 25f))
            {
                settings.Tilt = LimitSettings.FromDegrees(LimitKind.None, 0f, 0f, limit.TiltDegrees).Tilt;
                float3 restAxis = math.rotate(math.conjugate(kRest), limit.RestDirection);
                float3 Simulated(Vector3 direction) => ChainLimits.Apply(direction, kRest, restAxis, settings);
                foreach (Vector3 direction in Directions(limit)) AssertNear(direction, Simulated(direction), 1e-3f);
                AssertNear(limit.Direction(bend, 0f), Simulated(limit.Direction(bend + 10f, 0f)), 1e-3f);
                AssertNear(limit.Direction(-bend, 0f), Simulated(limit.Direction(-bend - 10f, 0f)), 1e-3f);
                if (mode == LimitMode.Polar) AssertNear(limit.Direction(bend, -25f), Simulated(limit.Direction(bend + 10f, -50f)), 1e-3f);
            }
        }

        [Test]
        public void TheNamesOfLimitsAreTheSameInTheSimulation()
        {
            foreach (LimitMode mode in Enum.GetValues(typeof(LimitMode))) Assert.AreEqual(mode.ToString(), ((LimitKind)mode).ToString());
            Assert.AreEqual(Enum.GetValues(typeof(LimitMode)).Length, Enum.GetValues(typeof(LimitKind)).Length);
        }

        [TestCase(0f, 0f, 0f)]
        [TestCase(20f, -50f, 130f)]
        [TestCase(-170f, 100f, 179f)]
        // Pitch and roll turn around the same axis.
        [TestCase(30f, 90f, -40f)]
        [TestCase(30f, -90f, -40f)]
        public void DraggingTheRotationGivesTheTiltBack(float pitch, float yaw, float roll)
        {
            var tilt = new Vector3(pitch, yaw, roll);
            LimitShape limit = LimitShape.Create(LimitMode.Polar, WorldPose.Identity, Vector3.zero, Vector3.forward, kRest, tilt, 30f, 30f, 1f);
            AssertNear(tilt, limit.TiltFor(limit.Rotation), 0.1f);
            foreach (Vector3 axis in new[] { Vector3.right, Vector3.up, Vector3.forward, new Vector3(-1f, 2f, 0.5f).normalized })
            {
                Quaternion dragged = math.mul(quaternion.AxisAngle(axis, math.radians(8f)), limit.Rotation);
                LimitShape turned = LimitShape.Create(LimitMode.Polar, WorldPose.Identity, Vector3.zero, Vector3.forward, kRest, limit.TiltFor(dragged), 30f, 30f, 1f);
                Assert.AreEqual(1f, Mathf.Abs(math.dot(dragged, turned.Rotation)), 1e-5f);
            }
        }

        // limits.md, A2. Not the same as the limit of a parent without scale that has the same rotation.
        [TestCase(2f, 2f, 2f)]
        [TestCase(-1f, 1f, 1f)]
        [TestCase(1f, 3f, 0.5f)]
        [TestCase(-2f, 1f, -0.3f)]
        public void LimitsLookLikeTheirParent(float x, float y, float z)
        {
            WorldPose parent = WorldPose.Identity.Child(new LocalPose(new float3(1f, 2f, 3f), quaternion.EulerXYZ(0.4f, -1f, 2f), new float3(x, y, z)));
            var tilt = new Vector3(20f, -50f, 130f);
            foreach (Vector3 rest in new[] { Vector3.up, new Vector3(1f, 2f, 3f).normalized })
            {
                LimitShape limit = LimitShape.Create(LimitMode.Polar, parent, Vector3.one, rest, kRest, tilt, 60f, 25f, 0.5f);
                LimitShape local = LimitShape.Create(LimitMode.Polar, WorldPose.Identity, Vector3.one, rest, kRest, tilt, 60f, 25f, 0.5f);
                Assert.AreEqual(1f, limit.RestDirection.magnitude, 1e-5f);
                foreach (Vector2 angles in new[] { Vector2.zero, new Vector2(60f, 0f), new Vector2(-60f, 25f), new Vector2(10f, -25f) })
                {
                    Vector3 expected = math.normalize(math.mul(parent.Linear, local.Direction(angles.x, angles.y)));
                    AssertNear(expected, limit.Direction(angles.x, angles.y).normalized, 1e-5f);
                }
                AssertNear(tilt, limit.TiltFor(limit.Rotation), 0.1f);
                AssertNear(limit.Bend, limit.Across(limit.Bend + 0.7f * limit.Middle), 1e-4f);
            }
        }

        [Test]
        public void DraggedAnglesAreThoseOfTheShape([Values(-170f, -30f, 0f, 45f, 120f)] float degrees, [Values] bool skewed)
        {
            Vector3 middle = kRest * Vector3.up, side = kRest * (skewed ? new Vector3(1.4f, 0.8f, 0f) : Vector3.right);
            float radians = math.radians(degrees);
            Assert.AreEqual(degrees, HandleMath.AngleBetween(middle, side, 3f * (middle * math.cos(radians) + side * math.sin(radians))), 1e-3f);
        }

        [TestCase(40f, 1f, ExpectedResult = 40f)]
        [TestCase(40f, 0.5f, ExpectedResult = 80f)]
        [TestCase(190f, 1f, ExpectedResult = -170f)]
        [TestCase(-200f, -1f, ExpectedResult = -160f)]
        [TestCase(120f, 0.5f, ExpectedResult = 180f)]
        public float TiltsGoThroughTheCurve(float degrees, float curve) => HandleMath.LimitTilt(degrees, curve);

        // From the joint to the ends of all lines, without the line that shows the middle of a cone.
        private static IEnumerable<Vector3> Directions(LimitShape limit)
        {
            var lines = new LineBuffer();
            limit.AddTo(lines);
            Vector3[] points = lines.Points.ToArray();
            foreach (Vector3 point in points)
            {
                Vector3 direction = (point - limit.Position) / limit.Size;
                if (direction.magnitude < 0.5f || (limit.Mode == LimitMode.Cone && (direction - limit.Middle).magnitude < 1e-4f)) continue;
                Assert.AreEqual(1f, direction.magnitude, 1e-3f);
                yield return direction;
            }
        }

        private static Viewpoint View(bool isOrthographic) =>
            new Viewpoint(new Vector3(1f, 2f, -3f), quaternion.EulerXYZ(0.3f, -0.8f, 0.2f), isOrthographic, kPixelsPerMeter, 2f);

        private static Vector2 ToPixels(in Viewpoint view, Vector3 place)
        {
            Vector3 way = place - view.Position;
            float depth = view.IsOrthographic ? 1f : Vector3.Dot(way, view.Forward);
            return new Vector2(Vector3.Dot(way, view.Right), Vector3.Dot(way, view.Up)) * (kPixelsPerMeter / depth);
        }

        private static Vector3 OnCircle(float degrees) => new Vector3(math.cos(math.radians(degrees)), math.sin(math.radians(degrees)), 0f);

        private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance) =>
            Assert.Less((expected - actual).magnitude, tolerance, $"Expected {expected:F5}, but it is {actual:F5}");

        private static float Brightness(Color color) => 0.2126f * ToLinear(color.r) + 0.7152f * ToLinear(color.g) + 0.0722f * ToLinear(color.b);

        private static float Contrast(float brightness, float gray) =>
            (Math.Max(brightness, ToLinear(gray)) + 0.05f) / (Math.Min(brightness, ToLinear(gray)) + 0.05f);

        private static float ToLinear(float value) => value <= 0.04045f ? value / 12.92f : Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);
    }
}
