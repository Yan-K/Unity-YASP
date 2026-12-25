using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Only numbers, so this also runs outside of Unity.
    public class GrabberPainterTests : SceneFixture
    {
        private static Viewpoint View => new Viewpoint(new Vector3(1f, 2f, -30f), quaternion.EulerXYZ(0.1f, -0.2f, 0.05f), false, 500f, 2f);

        // As far as it reaches: the three circles are on the sphere, and its outline as the camera sees it is in front of them.
        [Test]
        public void TheReachIsASphereAsLargeAsTheRadius()
        {
            YaspGrabber grabber = NewGrabber(null);
            grabber.Radius = 0.3f;
            AssertSphere(grabber, 0.3f);
        }

        // In meters in the world, like the radius.
        [Test]
        public void TheScaleDoesNotCount()
        {
            Transform hand = New("Hand");
            hand.localScale = new Vector3(3f, 0.5f, 2f);
            YaspGrabber grabber = NewGrabber(hand);
            grabber.Radius = 0.2f;
            AssertSphere(grabber, 0.2f);
        }

        [Test]
        public void NothingForARadiusOf0()
        {
            YaspGrabber grabber = NewGrabber(null);
            grabber.Radius = 0f;
            var lines = new LineBuffer();
            GrabberPainter.AddReach(lines, grabber, View);
            Assert.IsTrue(lines.IsEmpty);
        }

        // SceneDisplay is internal, so the cases are numbers.
        [TestCase((int)SceneDisplay.All, true, ExpectedResult = true)]
        [TestCase((int)SceneDisplay.All, false, ExpectedResult = true)]
        [TestCase((int)SceneDisplay.Selected, true, ExpectedResult = true)]
        [TestCase((int)SceneDisplay.Selected, false, ExpectedResult = false)]
        [TestCase((int)SceneDisplay.None, true, ExpectedResult = false)]
        [TestCase((int)SceneDisplay.None, false, ExpectedResult = false)]
        public bool GrabbersAreShownLikeWinds(int display, bool isSelected) => GrabberPainter.IsShown((SceneDisplay)display, isSelected);

        // The colour itself or its shadow has to be different enough from whatever is behind it, like the colours of the other components.
        [Test]
        public void TheColorCanBeSeenInFrontOfAnyGray()
        {
            for (int i = 0; i <= 20; i++)
            {
                float gray = i / 20f;
                float shadow = Contrast(ToLinear(gray * (1f - Palette.Shadow.a)), gray);
                Assert.Greater(Mathf.Max(shadow, Contrast(Brightness(Palette.Grabber), gray)), 2f, $"In front of {gray}");
            }
        }

        private void AssertSphere(YaspGrabber grabber, float radius)
        {
            var lines = new LineBuffer();
            GrabberPainter.AddReach(lines, grabber, View);
            Assert.IsFalse(lines.IsEmpty);
            Vector3 center = grabber.transform.position;
            float farthest = 0f;
            foreach (Vector3 point in lines.Points.ToArray())
            {
                float distance = Vector3.Distance(center, point);
                Assert.LessOrEqual(distance, radius + 1e-4f);
                farthest = Mathf.Max(farthest, distance);
            }
            Assert.AreEqual(radius, farthest, 1e-4f);
        }

        private YaspGrabber NewGrabber(Transform parent)
        {
            Transform hand = New("Grabber", parent);
            hand.localPosition = new Vector3(0.5f, 1f, 2f);
            hand.localRotation = quaternion.EulerXYZ(0.4f, 1f, 0f);
            return hand.gameObject.AddComponent<YaspGrabber>();
        }

        private static float Brightness(Color color) => 0.2126f * ToLinear(color.r) + 0.7152f * ToLinear(color.g) + 0.0722f * ToLinear(color.b);

        private static float Contrast(float brightness, float gray) =>
            (Mathf.Max(brightness, ToLinear(gray)) + 0.05f) / (Mathf.Min(brightness, ToLinear(gray)) + 0.05f);

        private static float ToLinear(float value) => value <= 0.04045f ? value / 12.92f : Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);
    }
}
