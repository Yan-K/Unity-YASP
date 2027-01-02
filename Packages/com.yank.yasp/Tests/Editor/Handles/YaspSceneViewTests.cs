using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Editor.Tests.Components;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Lines and handles on stand-ins, for other tools. Only numbers, so this also runs outside of Unity. SceneLookTests looks at the Scene
    // view itself and drags there, and BodyMeasureTests has what is measured.
    public class YaspSceneViewTests : SceneFixture
    {
        private const float kClose = 1e-3f;
        private const int kLast = 3;

        // What Body Setup would place on the head.
        private static readonly BodyShape kShape = new BodyShape
        {
            IsValid = true, Shape = ColliderShape.Capsule, Radius = 0.1f, Height = 0.5f, Position = new Vector3(0f, 0.2f, 0.1f), RotationDegrees = new Vector3(0f, 0f, 90f)
        };

        private static readonly Viewpoint kView = new Viewpoint(new Vector3(0f, 2f, -20f), Quaternion.identity, false, 1000f, 1f);

        // Of tests that fail, too.
        private readonly List<IDisposable> _requests = new List<IDisposable>();
        private Figure _original, _standIn;

        [TearDown]
        public void EndRequests()
        {
            foreach (IDisposable request in _requests) request.Dispose();
            _requests.Clear();
        }

        // The stand-in has the same components, so what they draw there is what the original ones have to draw. Limits are only the same
        // while the bones aren't turned, as they belong to the rest pose of the original.
        [Test]
        public void EverythingIsDrawnOnTheStandIn([Values] bool turnsBones)
        {
            NewFigures(turnsBones);
            List<Vector3> wanted = Draw(_standIn, !turnsBones), before = Draw(_original, !turnsBones);
            Assert.Greater(wanted.Count, 500);
            CollectionAssert.AreNotEqual(wanted, before);
            IDisposable request = ShowStandIn();
            CollectionAssert.AreEqual(wanted, Draw(_original, !turnsBones));
            request.Dispose();
            CollectionAssert.AreEqual(before, Draw(_original, !turnsBones));
        }

        // Around the rest pose of the original, as the limits are in the simulation.
        [Test]
        public void LimitsStartAtTheBonesOfTheStandIn()
        {
            NewFigures(true);
            ShowStandIn();
            ChainShape shape = Shape();
            for (int i = 0; i <= kLast; i++)
            {
                Assert.IsTrue(LimitShape.TryGet(shape, i, out LimitShape limit));
                AssertClose(_standIn.Hair[i].position, limit.Position);
                Vector3 way = i == kLast ? _original.Chain.TipOffset.normalized : Vector3.up;
                AssertClose(_standIn.Hair[i].parent.rotation * way, limit.Middle.normalized);
            }
        }

        [Test]
        public void WithoutAnAnswerNothingChanges([Values("null", "deleted", "broken")] string answer)
        {
            NewFigures(true);
            List<Vector3> before = Draw(_original, true);
            Assert.AreSame(_original.Hair[1], YaspSceneView.Shown(_original.Hair[1]));
            Transform gone = New("Gone");
            if (answer == "broken") LogAssert.Expect(LogType.Exception, new Regex("Not today"));
            ShowAs(obj => answer == "broken" ? throw new InvalidOperationException("Not today") : answer == "deleted" ? gone : null);
            if (answer == "deleted")
            {
                Assert.AreSame(gone, YaspSceneView.Shown(_original.Hair[1]));
                Object.DestroyImmediate(gone.gameObject);
            }
            Assert.AreSame(_original.Hair[1], YaspSceneView.Shown(_original.Hair[1]));
            CollectionAssert.AreEqual(before, Draw(_original, true));
        }

        // Dragged to a place in the world, and drawn there by the number that this writes.
        [Test]
        public void HandlesOfACollidersPlaceWriteNumbersForTheOriginal()
        {
            NewFigures(true);
            ShowStandIn();
            YaspCollider collider = _original.Capsule, other = _standIn.Capsule;
            Vector3 before = other.Position;
            PlacedFrame frame = ColliderPainter.FrameOf(collider);
            AssertClose(other.transform.TransformPoint(collider.Position), frame.Position);
            Vector3 place = frame.Position + new Vector3(0.3f, -0.2f, 0.5f);
            YaspTool.Write(collider, "position", frame.ToLocalPosition(place));
            AssertClose(place, other.transform.TransformPoint(collider.Position));
            AssertClose(place, ColliderPainter.FrameOf(collider).Position);
            Assert.AreEqual(before, other.Position);

            Quaternion turned = math.mul(quaternion.RotateY(0.6f), frame.Rotation), local = frame.ToLocalRotation(turned);
            AssertSame(turned, math.mul(other.transform.rotation, local));
        }

        [Test]
        public void HandlesOfACollidersSizeWriteNumbersForTheOriginal()
        {
            NewFigures(true);
            ShowStandIn();
            YaspCollider collider = _original.Capsule;
            float scale = ColliderPainter.FrameOf(collider).Scale;
            Assert.AreEqual(2f, scale, kClose);
            YaspTool.Write(collider, "radius", 0.6f / scale);
            YaspTool.Write(collider, "height", 3f / scale);
            var lines = new LineBuffer();
            ColliderPainter.AddOutline(lines, collider, kView);
            PlacedFrame frame = ColliderPainter.FrameOf(collider);
            Vector3 axis = frame.Rotation * Vector3.up;
            float length = 0f, thickness = 0f;
            foreach (Vector3 point in lines.Points)
            {
                Vector3 way = point - frame.Position;
                length = Mathf.Max(length, Vector3.Dot(way, axis));
                thickness = Mathf.Max(thickness, Vector3.Cross(way, axis).magnitude);
            }
            Assert.AreEqual(1.5f, length, kClose);
            Assert.AreEqual(0.6f, thickness, kClose);
        }

        [Test]
        public void HandlesOfAChainWriteNumbersForTheOriginal()
        {
            NewFigures(true);
            ShowStandIn();
            YaspChain chain = _original.Chain;
            ChainShape shape = Shape();
            // The same as the handle of the radius does.
            float curve = chain.Radius.WithValue(1f).Evaluate(shape.CurvePositions[2].Joint), scale = shape.Scale(shape.BoneTo(2));
            Assert.AreEqual(2f, scale, kClose);
            YaspTool.Write(chain, "settings.radius.value", HandleMath.LengthFor(0.5f, curve * scale, 0f));
            Assert.AreEqual(0.5f, ChainPainter.RadiusAt(chain.Radius, shape, 2), kClose);

            // Of Tip Offset, which is there for the last bone.
            var frame = new PlacedFrame(YaspSceneView.Shown(shape.Bone(kLast)), chain.TipOffset, Vector3.zero);
            AssertClose(shape.Positions[shape.FirstChild[kLast]], frame.Position);
            Vector3 place = frame.Position + new Vector3(0.3f, -0.2f, 0.5f);
            YaspTool.Write(chain, "tipOffset", frame.ToLocalPosition(place));
            AssertClose(place, _standIn.Hair[kLast].TransformPoint(chain.TipOffset));
            shape = Shape();
            AssertClose(place, shape.Positions[shape.FirstChild[kLast]]);
        }

        [Test]
        public void HandlesOfALimitWriteNumbersForTheOriginal()
        {
            NewFigures(true);
            ShowStandIn();
            YaspChain chain = _original.Chain;
            Assert.IsTrue(LimitShape.TryGet(Shape(), 1, out LimitShape limit));
            // A dot on the arc of the angle.
            Vector3 dot = limit.Position + (limit.Middle * Mathf.Cos(1f) + limit.Bend * Mathf.Sin(1f)) * limit.Size;
            Assert.AreEqual(1f * Mathf.Rad2Deg, HandleMath.AngleBetween(limit.Middle, limit.Bend, dot - limit.Position), 0.01f);

            Quaternion turned = math.mul(quaternion.EulerXYZ(0.3f, 0.2f, -0.4f), limit.Rotation);
            Vector3 tilt = limit.TiltFor(turned);
            YaspTool.Write(chain, "settings.limitPitchDegrees.value", tilt.x);
            YaspTool.Write(chain, "settings.limitYawDegrees.value", tilt.y);
            YaspTool.Write(chain, "settings.limitRollDegrees.value", tilt.z);
            Assert.IsTrue(LimitShape.TryGet(Shape(), 1, out LimitShape after));
            AssertSame(turned, after.Rotation);
            AssertClose(limit.Position, after.Position);
        }

        // It is a setting that gets saved, so it comes from the bones of the original.
        [Test]
        public void TheGuessedTipOffsetIsThatOfTheOriginal()
        {
            NewFigures(true);
            _standIn.Hair[kLast].localPosition = new Vector3(3f, 0f, 0f);
            Assert.IsTrue(TipOffsetFix.TryGuess(Shape(), out Vector3 before));
            ShowStandIn();
            Assert.IsTrue(TipOffsetFix.TryGuess(Shape(), out Vector3 tip));
            Assert.AreEqual(before, tip);
        }

        [Test]
        public void TheLastToolWithAnAnswerCounts()
        {
            Transform obj = New("Object"), other = New("Other"), first = New("First"), second = New("Second");
            ShowAs(_ => first);
            ShowAs(asked => asked == obj ? second : null);
            ShowAs(_ => null);
            Assert.AreSame(second, YaspSceneView.Shown(obj));
            Assert.AreSame(first, YaspSceneView.Shown(other));
        }

        [Test]
        public void DisposeEndsOnlyItsOwn([Values] bool newestFirst, [Values] bool twice)
        {
            Transform obj = New("Object"), first = New("First"), second = New("Second");
            // The same method twice is still two of them.
            Transform Find(Transform _) => first;
            IDisposable oldest = ShowAs(Find), middle = ShowAs(Find), newest = ShowAs(_ => second);
            foreach (IDisposable request in newestFirst ? new[] { newest, middle, oldest } : new[] { oldest, middle, newest })
            {
                Assert.AreSame(newestFirst && request != newest ? first : second, YaspSceneView.Shown(obj));
                request.Dispose();
                if (twice) request.Dispose();
            }
            Assert.AreSame(obj, YaspSceneView.Shown(obj));
        }

        // Every repaint asks for each bone, which would fill the Console. The others are asked all the same, and this one again.
        [Test]
        public void OnlyTheFirstExceptionGoesToTheConsole()
        {
            Transform obj = New("Object"), other = New("Other"), first = New("First"), second = New("Second");
            ShowAs(_ => first);
            ShowAs(asked => asked == other ? second : throw new InvalidOperationException("Not today"));
            int count = 0;
            void Count(string message, string trace, LogType type) => count++;
            Application.logMessageReceived += Count;
            try
            {
                LogAssert.Expect(LogType.Exception, new Regex("Not today"));
                for (int i = 0; i < 3; i++)
                {
                    Assert.AreSame(first, YaspSceneView.Shown(obj));
                    Assert.AreSame(second, YaspSceneView.Shown(other));
                }
            }
            finally
            {
                Application.logMessageReceived -= Count;
            }
            Assert.AreEqual(1, count);
        }

        [Test]
        public void FindCanEndAllOfThem()
        {
            Transform obj = New("Object"), first = New("First");
            ShowAs(_ => first);
            ShowAs(_ => first);
            ShowAs(_ =>
            {
                foreach (IDisposable request in _requests) request.Dispose();
                return null;
            });
            Assert.AreSame(obj, YaspSceneView.Shown(obj));
        }

        [Test]
        public void ShowAsNeedsAMethod() => Assert.Throws<ArgumentNullException>(() => YaspSceneView.ShowAs(null));

        // Everything that can be drawn, except for constraints.
        private sealed class Figure
        {
            public Transform Body, Head;
            public Transform[] Hair;
            public YaspChain Chain;
            public YaspCollider Ball, Capsule, Plane;
            public YaspGrabber Grabber;
            public YaspWind Wind;
        }

        private void NewFigures(bool turnsBones)
        {
            _original = NewFigure();
            _standIn = NewFigure();
            _standIn.Body.localPosition = new Vector3(5f, 1f, -2f);
            _standIn.Body.localRotation = quaternion.EulerXYZ(0.2f, 0.7f, -0.3f);
            _standIn.Body.localScale = new Vector3(2f, 2f, 2f);
            if (!turnsBones) return;
            _standIn.Head.localRotation = quaternion.RotateX(0.5f);
            _standIn.Hair[1].localRotation = quaternion.RotateZ(0.4f);
            _standIn.Hair[kLast].localRotation = quaternion.RotateY(0.3f);
        }

        private Figure NewFigure()
        {
            Transform body = New("Body");
            Transform[] line = NewLine(body, "Head", "Hair 1", "Hair 2", "Hair 3", "Hair 4");
            Transform ignored = New("Ignored", line[2]), hand = New("Hand", line[0]), fan = New("Fan", line[0]);
            ignored.localPosition = Vector3.right;
            hand.localPosition = Vector3.left;
            fan.localPosition = Vector3.back;
            fan.localRotation = quaternion.RotateY(0.8f);
            var figure = new Figure
            {
                Body = body, Head = line[0], Hair = line.Skip(1).ToArray(), Chain = line[1].gameObject.AddComponent<YaspChain>(),
                Ball = line[0].gameObject.AddComponent<YaspCollider>(), Capsule = line[2].gameObject.AddComponent<YaspCollider>(),
                Plane = body.gameObject.AddComponent<YaspCollider>(), Grabber = hand.gameObject.AddComponent<YaspGrabber>(),
                Wind = fan.gameObject.AddComponent<YaspWind>()
            };
            figure.Chain.Ignored = new[] { ignored };
            figure.Chain.Radius = new CurveValue(0.1f, AnimationCurve.Linear(0f, 1f, 1f, 0.5f));
            figure.Chain.TipOffset = new Vector3(0f, 0.5f, 0.2f);
            figure.Chain.LimitMode = LimitMode.Polar;
            figure.Chain.AngleLimitDegrees = 40f;
            figure.Chain.SideAngleLimitDegrees = 20f;
            figure.Ball.Radius = 0.2f;
            figure.Ball.KeepInside = true;
            figure.Capsule.Shape = ColliderShape.Capsule;
            figure.Capsule.Radius = 0.2f;
            figure.Capsule.Height = 1f;
            figure.Capsule.Position = new Vector3(0.1f, 0.2f, 0.3f);
            figure.Capsule.RotationDegrees = new Vector3(20f, 30f, 40f);
            figure.Plane.Shape = ColliderShape.Plane;
            figure.Grabber.Radius = 0.3f;
            figure.Wind.Range = 2f;
            return figure;
        }

        private static List<Vector3> Draw(Figure figure, bool limits)
        {
            var lines = new LineBuffer();
            ChainShape shape = new ChainShapes().Get(figure.Chain);
            shape.ReadPositions();
            ChainPainter.AddExcluded(lines, shape, kView);
            ChainPainter.AddRadius(lines, shape, kView);
            ChainPainter.AddBones(lines, shape, kView);
            if (limits) ChainPainter.AddLimits(lines, shape, kView);
            foreach (YaspCollider collider in new[] { figure.Ball, figure.Capsule, figure.Plane }) ColliderPainter.AddOutline(lines, collider, kView);
            GrabberPainter.AddReach(lines, figure.Grabber, kView);
            WindPainter.AddRange(lines, figure.Wind, kView);
            BodySetupPainter.AddShape(lines, figure.Head, kShape, kView);
            List<Vector3> points = lines.Points.ToArray().ToList();
            WindSign sign = WindPainter.FindSign(figure.Wind, kView);
            points.Add(sign.Center);
            foreach (WindLayer layer in new[] { sign.Outline, sign.Fill }) points.AddRange(new[] { layer.From, layer.To, layer.Tip, layer.Left, layer.Right });
            return points;
        }

        // That of the original, as it is now.
        private ChainShape Shape()
        {
            ChainShape shape = new ChainShapes().Get(_original.Chain);
            shape.ReadPositions();
            return shape;
        }

        private IDisposable ShowStandIn()
        {
            Transform[] from = _original.Body.GetComponentsInChildren<Transform>(true), to = _standIn.Body.GetComponentsInChildren<Transform>(true);
            var standIns = new Dictionary<Transform, Transform>();
            for (int i = 0; i < from.Length; i++) standIns.Add(from[i], to[i]);
            return ShowAs(obj => standIns.TryGetValue(obj, out Transform standIn) ? standIn : null);
        }

        private IDisposable ShowAs(Func<Transform, Transform> find)
        {
            IDisposable request = YaspSceneView.ShowAs(find);
            _requests.Add(request);
            return request;
        }

        private static void AssertClose(Vector3 expected, Vector3 actual) =>
            Assert.LessOrEqual((expected - actual).magnitude, kClose, $"Expected {expected:F4}, was {actual:F4}");

        private static void AssertSame(Quaternion expected, Quaternion actual) =>
            Assert.Greater(Mathf.Abs(Quaternion.Dot(expected, actual)), 1f - 1e-5f, $"Expected {expected}, was {actual}");
    }
}
