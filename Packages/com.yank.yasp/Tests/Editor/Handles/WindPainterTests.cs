using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Only numbers, so this also runs outside of Unity.
    public class WindPainterTests : SceneFixture
    {
        private static Viewpoint View => new Viewpoint(new Vector3(1f, 2f, -30f), quaternion.EulerXYZ(0.1f, -0.2f, 0.05f), false, 500f, 2f);

        // How much larger the dark shapes are than the bright ones on every side.
        private const float kMargin = (WindPainter.kOutlinePoints - WindPainter.kLinePoints) * 0.5f;

        // From the center, 2.5 times as long as the arrows of the Move tool, which HandleUtility.GetHandleSize makes 80 points long.
        [Test]
        public void TheArrowStartsAtTheCenterAndPointsWhereItBlows()
        {
            YaspWind wind = NewWind();
            WindSign sign = WindPainter.FindSign(wind, View);
            Assert.AreEqual(WindShape.Arrow, sign.Shape);
            Vector3 center = wind.transform.position, forward = wind.transform.rotation * Vector3.forward;
            Assert.Less(Vector3.Distance(center, sign.Fill.From), 1e-5f);
            Vector3 way = sign.Fill.Tip - center;
            Assert.Less(Vector3.Distance(forward, way.normalized), 1e-5f);
            Assert.AreEqual(2.5f * 80f, way.magnitude / View.PointSize(center), 0.01f);
            Assert.Less(Vector3.Distance(forward, (sign.Fill.To - sign.Fill.From).normalized), 1e-5f);
            // The line ends where the head starts.
            Assert.Less(DistanceToLine(sign.Fill.To, sign.Fill.Left, sign.Fill.Right), 1e-5f);
        }

        // As large on the screen from near and from far, like the handles.
        [Test]
        public void TheArrowGrowsWithTheHandles()
        {
            YaspWind wind = NewWind();
            float Length(Viewpoint view) => Vector3.Distance(wind.transform.position, WindPainter.FindSign(wind, view).Fill.Tip) / view.PointSize(wind.transform.position);
            // From twice as far on the same line.
            Vector3 center = wind.transform.position;
            var far = new Viewpoint(center + (View.Position - center) * 2f, quaternion.EulerXYZ(0.1f, -0.2f, 0.05f), false, 500f, 2f);
            Assert.AreEqual(Length(View), Length(far), 1e-3f);
        }

        // On the screen the dark head is larger than the bright one by as much on every side as the dark line is wider than the bright
        // one, and the head looks the same whichever way the arrow points. Orthographic, where the screen is flat.
        [Test]
        public void TheOutlineIsAsWideAllAround([Values(0.35f, 0.7f, 1f)] float sideways)
        {
            var view = new Viewpoint(new Vector3(0f, 0f, -10f), Quaternion.identity, true, 500f, 2f);
            YaspWind wind = NewWind(sideways);
            WindSign sign = WindPainter.FindSign(wind, view);
            Assert.AreEqual(WindShape.Arrow, sign.Shape);
            Vector2[] fill = Head(view, sign.Fill), outline = Head(view, sign.Outline);
            for (int i = 0; i < 3; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % 3];
                Assert.AreEqual(kMargin, DistanceToLine(fill[i], a, b), 0.01f, $"Side {i}");
                Assert.AreEqual(kMargin, DistanceToLine(fill[(i + 1) % 3], a, b), 0.01f, $"Side {i}");
            }
            Assert.AreEqual(kMargin, Vector2.Distance(Points(view, sign.Fill.From), Points(view, sign.Outline.From)), 0.01f);
            Assert.Less(DistanceToLine(Points(view, sign.Outline.To), outline[1], outline[2]), 0.01f);

            WindSign square = WindPainter.FindSign(NewWind(1f), view);
            Vector2[] seen = Head(view, square.Fill);
            Assert.AreEqual(Vector2.Distance(seen[0], (seen[1] + seen[2]) * 0.5f), Vector2.Distance(fill[0], (fill[1] + fill[2]) * 0.5f), 0.01f);
            Assert.AreEqual(Vector2.Distance(seen[1], seen[2]), Vector2.Distance(fill[1], fill[2]), 0.01f);
        }

        // Pointing almost at the camera or away from it, the arrow would be too short on the screen to see where it points.
        [Test]
        public void EveryArrowIsLongEnoughToSeeWhereItPoints([Values] bool isOrthographic)
        {
            // Straight at the wind, with about 60 degrees from the top of the screen to the bottom.
            var view = new Viewpoint(new Vector3(0.5f, 1f, -8f), Quaternion.identity, isOrthographic, 900f, 1f);
            int arrows = 0, rings = 0;
            for (int degrees = 0; degrees <= 180; degrees += 3)
            {
                YaspWind wind = NewWind(Mathf.Sin(degrees * Mathf.Deg2Rad), degrees > 90);
                Vector3 center = wind.transform.position, forward = wind.transform.rotation * Vector3.forward;
                float sideways = Vector3.Cross(forward, view.TowardCamera(center)).magnitude;
                WindSign sign = WindPainter.FindSign(wind, view);
                if (sign.Shape != WindShape.Arrow)
                {
                    rings++;
                    Assert.Less(sideways, WindPainter.kLeastSideways, $"{degrees} degrees");
                    continue;
                }
                arrows++;
                float length = Vector2.Distance(Points(view, center), Points(view, sign.Fill.Tip));
                float head = Vector2.Distance(Points(view, sign.Fill.Tip), Points(view, sign.Fill.To));
                Assert.Greater(length, 45f, $"{degrees} degrees");
                Assert.Less(head, length * 0.4f, $"{degrees} degrees");
            }
            Assert.Greater(arrows, 0);
            Assert.Greater(rings, 0);
        }

        // A ring that faces the camera, with a dot when it blows toward the camera, like the tip of an arrow, and a cross when it blows
        // away from it, like the end of one.
        [Test]
        public void SeenAlongTheWindItIsARing([Values] bool isToward, [Values] bool isOrthographic)
        {
            Viewpoint view = isOrthographic ? new Viewpoint(new Vector3(0.5f, 1f, -8f), Quaternion.identity, true, 500f, 2f) : View;
            YaspWind wind = NewWind();
            Vector3 center = wind.transform.position, toward = view.TowardCamera(center);
            wind.transform.localRotation = quaternion.LookRotationSafe(isToward ? toward : -toward, new float3(0f, 1f, 0f));
            WindSign sign = WindPainter.FindSign(wind, view);
            Assert.AreEqual(isToward ? WindShape.Toward : WindShape.Away, sign.Shape);
            Assert.Less(Vector3.Distance(center, sign.Center), 1e-5f);
            Assert.Less(Vector3.Distance(toward, sign.TowardCamera), 1e-5f);
            float point = view.PointSize(center);
            Assert.Greater(sign.Fill.Ring / point, 15f);
            Assert.AreEqual(sign.Fill.Ring, sign.Outline.Ring);
            Assert.AreEqual(WindPainter.kOutlinePoints, sign.Outline.Width);
            Assert.AreEqual(WindPainter.kLinePoints, sign.Fill.Width);
            // Inside the dark ring.
            float room = sign.Fill.Ring / point - WindPainter.kOutlinePoints * 0.5f;
            if (isToward)
            {
                Assert.Greater(sign.Fill.Dot / point, 3f);
                Assert.AreEqual(kMargin, (sign.Outline.Dot - sign.Fill.Dot) / point, 1e-3f);
                Assert.Less(sign.Outline.Dot / point, room);
                return;
            }
            Vector3 one = sign.Fill.To - sign.Fill.From, other = sign.Fill.To2 - sign.Fill.From2;
            Assert.Less(Vector3.Distance(center, (sign.Fill.From + sign.Fill.To) * 0.5f), 1e-5f);
            Assert.Less(Vector3.Distance(center, (sign.Fill.From2 + sign.Fill.To2) * 0.5f), 1e-5f);
            Assert.AreEqual(0f, Vector3.Dot(one.normalized, other.normalized), 1e-4f);
            Assert.AreEqual(0f, Vector3.Dot(one.normalized, toward), 1e-4f);
            Assert.AreEqual(0f, Vector3.Dot(other.normalized, toward), 1e-4f);
            Assert.AreEqual(one.magnitude, other.magnitude, 1e-6f);
            Assert.AreEqual(kMargin * 2f, ((sign.Outline.To - sign.Outline.From).magnitude - one.magnitude) / point, 1e-3f);
            // The corners of the thick dark lines too.
            Vector2 corner = new Vector2((sign.Outline.To - center).magnitude / point, WindPainter.kOutlinePoints * 0.5f);
            Assert.Less(corner.magnitude, room);
        }

        // The bright line or the dark one around it has to be different enough from whatever is behind it.
        [Test]
        public void TheArrowCanBeSeenInFrontOfAnyGray()
        {
            for (int i = 0; i <= 20; i++)
            {
                float gray = i / 20f;
                float contrast = Mathf.Max(Contrast(Brightness(Palette.Wind), gray), Contrast(Brightness(Palette.Outline), gray));
                Assert.Greater(contrast, 3f, $"In front of {gray}");
            }
        }

        // SceneDisplay is internal, so the cases are numbers.
        [TestCase((int)SceneDisplay.All, true, ExpectedResult = true)]
        [TestCase((int)SceneDisplay.All, false, ExpectedResult = true)]
        [TestCase((int)SceneDisplay.Selected, true, ExpectedResult = true)]
        [TestCase((int)SceneDisplay.Selected, false, ExpectedResult = false)]
        [TestCase((int)SceneDisplay.None, true, ExpectedResult = false)]
        [TestCase((int)SceneDisplay.None, false, ExpectedResult = false)]
        public bool AWindHasNoHandlesSoNoneShowsNothing(int display, bool isSelected) => WindPainter.IsShown((SceneDisplay)display, isSelected);

        [Test]
        public void TheRangeIsASphere()
        {
            YaspWind wind = NewWind();
            var lines = new LineBuffer();
            WindPainter.AddRange(lines, wind, View);
            Assert.IsTrue(lines.IsEmpty, "It blows everywhere.");

            wind.Range = 2f;
            WindPainter.AddRange(lines, wind, View);
            Assert.IsFalse(lines.IsEmpty);
            foreach (Vector3 point in lines.Points) Assert.LessOrEqual(Vector3.Distance(wind.transform.position, point), 2f + 1e-4f);
        }

        private YaspWind NewWind()
        {
            var wind = New("Wind").gameObject.AddComponent<YaspWind>();
            wind.transform.localPosition = new Vector3(0.5f, 1f, 2f);
            wind.transform.localRotation = quaternion.EulerXYZ(0.4f, 1f, 0f);
            return wind;
        }

        // Blows away from a camera that looks along Z, with this sine to the line of sight, or toward it.
        private YaspWind NewWind(float sideways, bool isToward = false)
        {
            YaspWind wind = NewWind();
            float along = Mathf.Sqrt(Mathf.Max(1f - sideways * sideways, 0f)) * (isToward ? -1f : 1f);
            var forward = new float3(sideways * 0.866f, sideways * 0.5f, along);
            wind.transform.localRotation = quaternion.LookRotationSafe(forward, new float3(0f, 1f, 0f));
            return wind;
        }

        private static Vector2[] Head(in Viewpoint view, in WindLayer layer) => new[] { Points(view, layer.Tip), Points(view, layer.Left), Points(view, layer.Right) };

        // Where it is on the screen, in points.
        private static Vector2 Points(in Viewpoint view, Vector3 place)
        {
            Vector3 offset = place - view.Position;
            return new Vector2(Vector3.Dot(offset, view.Right), Vector3.Dot(offset, view.Up)) / view.PointSize(place);
        }

        private static float DistanceToLine(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 way = (b - a).normalized, offset = point - a;
            return (offset - Vector3.Dot(offset, way) * way).magnitude;
        }

        private static float Brightness(Color color) => 0.2126f * ToLinear(color.r) + 0.7152f * ToLinear(color.g) + 0.0722f * ToLinear(color.b);

        private static float Contrast(float brightness, float gray) =>
            (Mathf.Max(brightness, ToLinear(gray)) + 0.05f) / (Mathf.Min(brightness, ToLinear(gray)) + 0.05f);

        private static float ToLinear(float value) => value <= 0.04045f ? value / 12.92f : Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);
    }
}
