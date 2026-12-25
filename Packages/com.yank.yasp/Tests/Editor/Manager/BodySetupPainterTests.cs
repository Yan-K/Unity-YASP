using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // The shapes that Body Setup shows before they are placed. Runs outside of Unity too.
    public class BodySetupPainterTests : SceneFixture
    {
        private readonly LineBuffer _lines = new LineBuffer();
        private readonly Viewpoint _view = new Viewpoint(new Vector3(0f, 0f, -10f), quaternion.identity, false, 1000f, 1f);

        [SetUp]
        public void Clear() => _lines.Clear();

        // Turned, scaled and mirrored: the outline is where the collider would be.
        [Test]
        public void ACapsuleIsDrawnWhereItGoes()
        {
            Transform bone = New("Bone");
            bone.localPosition = new Vector3(1f, 2f, 3f);
            bone.localRotation = quaternion.EulerZXY(0.4f, 0.2f, 1.1f);
            bone.localScale = new Vector3(-2f, 2f, 2f);
            var shape = new BodyShape
            {
                IsValid = true, Shape = ColliderShape.Capsule, Radius = 0.05f, Height = 0.4f, Position = new Vector3(0f, 0.1f, 0f), RotationDegrees = new Vector3(0f, 0f, 90f)
            };
            BodySetupPainter.AddShape(_lines, bone, shape, _view);
            var frame = new PlacedFrame(bone, shape.Position, shape.RotationDegrees);
            Vector3 axis = frame.Rotation * Vector3.up, top = frame.Position + axis * 0.3f, bottom = frame.Position - axis * 0.3f;
            float[] distances = _lines.Points.ToArray().Select(point => Distance(point, bottom, top)).ToArray();
            Assert.Greater(distances.Length, 50);
            Assert.That(distances.Max(), Is.EqualTo(0.1f).Within(1e-4f));
            Assert.That(distances.Min(), Is.GreaterThan(0.098f));
            // Both ends are round.
            Assert.That(_lines.Points.ToArray().Max(point => Vector3.Dot(point - frame.Position, axis)), Is.EqualTo(0.4f).Within(1e-4f));
            Assert.That(_lines.Points.ToArray().Min(point => Vector3.Dot(point - frame.Position, axis)), Is.EqualTo(-0.4f).Within(1e-4f));
        }

        [Test]
        public void ABallIsDrawnAroundItsMiddle()
        {
            Transform bone = New("Bone");
            var shape = new BodyShape { IsValid = true, Shape = ColliderShape.Sphere, Radius = 0.2f, Height = 0.4f, Position = new Vector3(0f, 0.5f, 0f) };
            BodySetupPainter.AddShape(_lines, bone, shape, _view);
            float[] distances = _lines.Points.ToArray().Select(point => (point - new Vector3(0f, 0.5f, 0f)).magnitude).ToArray();
            Assert.That(distances.Max(), Is.EqualTo(0.2f).Within(1e-4f));
            Assert.That(distances.Min(), Is.GreaterThan(0.19f));
        }

        [Test]
        public void NothingWithoutABoneOrSize()
        {
            BodySetupPainter.AddShape(_lines, null, new BodyShape { IsValid = true, Radius = 1f }, _view);
            BodySetupPainter.AddShape(_lines, New("Bone"), default, _view);
            Assert.IsTrue(_lines.IsEmpty);
        }

        private static float Distance(Vector3 point, Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            float along = Mathf.Clamp01(Vector3.Dot(point - from, way) / way.sqrMagnitude);
            return (point - (from + way * along)).magnitude;
        }
    }
}
