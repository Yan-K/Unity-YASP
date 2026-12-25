using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // What the Body tab measures while the preview moves the body. Without Unity, so also for the tests that run outside of it.
    public class BodyPreviewTests : BodyFixture
    {
        private const float kFrame = 1f / 60f;

        // The rotation of the spine during the preview.
        private Transform _source;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void Create()
        {
            BuildCharacter();
            _source = BendDuringThePreview();
        }

        [TearDown]
        public void StopPreview()
        {
            Preview.Stop();
            Undo.ClearAll();
        }

        // A mesh without weights is measured where it is shown, and without any mesh the bones are. Both would have the shapes of the
        // pose of the preview otherwise.
        [Test]
        public void TheShapesAreThoseOfTheScene([Values] bool hasMesh)
        {
            BodyBones bones = Bones();
            SkinSample skin = Skin();
            BodyShape[] Measure() => BodyMeasure.Measure(bones, hasMesh ? new[] { Baked(skin, bones) } : new SkinSample[0]);
            BodyShape[] expected = Measure(), actual = null;
            Show();
            Assert.Less(Same(expected, Measure()), BodyParts.Count, "The pose makes no difference, so this shows nothing.");
            Preview.WithOwnPoses(() => actual = Measure());
            Assert.AreEqual(BodyParts.Count, Same(expected, actual));
            Preview.Stop();
            Preview.WithOwnPoses(() => actual = Measure());
            Assert.AreEqual(BodyParts.Count, Same(expected, actual));
        }

        // Nothing starts again: the preview shows the same poses right after it, and goes on from them.
        [Test]
        public void ThePreviewGoesOnAfterwards()
        {
            Transform spine = Bone("Spine");
            LocalPose original = PreviewPoses.Read(spine);
            Show();
            int session = Preview.Session;
            Hands hands = Preview.Hands;
            LocalPose shown = PreviewPoses.Read(spine), meanwhile = default;
            Preview.WithOwnPoses(() => meanwhile = PreviewPoses.Read(spine));
            AssertClose(original, meanwhile);
            AssertClose(shown, PreviewPoses.Read(spine));
            Assert.IsTrue(AnimationMode.InAnimationMode());
            Assert.IsTrue(Preview.IsOn);
            Assert.AreEqual(session, Preview.Session);
            Assert.AreSame(hands, Preview.Hands);
            Preview.Advance(kFrame);
            AssertClose(shown, PreviewPoses.Read(spine));
            Preview.Stop();
            Assert.AreEqual(original, PreviewPoses.Read(spine));
        }

        [Test]
        public void AnErrorDoesNotLeaveTheScenesPoses()
        {
            Show();
            LocalPose shown = PreviewPoses.Read(Bone("Spine"));
            Assert.Throws<System.InvalidOperationException>(() => Preview.WithOwnPoses(() => throw new System.InvalidOperationException()));
            AssertClose(shown, PreviewPoses.Read(Bone("Spine")));
        }

        // Copies made just before it still get the poses of the scene.
        [Test]
        public void CopiesHaveTheOriginalPoses()
        {
            LocalPose original = PreviewPoses.Read(Bone("Spine"));
            Show();
            Transform copy = Track(Object.Instantiate(Bone("Spine").gameObject)).transform;
            Preview.WithOwnPoses(() => { });
            Preview.Stop();
            Assert.AreEqual(original, PreviewPoses.Read(copy));
        }

        // Undo of something else, before the next frame of the preview: what this wrote isn't taken for a change. Unity only keeps about
        // nine of ten rotations as they are when they are set again.
        [Test]
        public void TheOriginalPosesStayWithUndo()
        {
            var random = new Unity.Mathematics.Random(1);
            Transform spine = Bone("Spine"), other = New("Other");
            LocalPose original = PreviewPoses.Read(spine);
            Show();
            for (int i = 0; i < 100; i++)
            {
                Undo.IncrementCurrentGroup();
                Undo.RecordObject(other, "Move");
                other.localPosition += Vector3.up;
                Undo.FlushUndoRecordObjects();
                _source.localRotation = random.NextQuaternionRotation();
                Preview.Advance(kFrame);
                Preview.WithOwnPoses(() => { });
                Undo.PerformUndo();
                Assert.AreEqual(original, Preview.ReadOriginal(spine), $"rotation {i}");
            }
            Preview.Stop();
            Assert.AreEqual(original, PreviewPoses.Read(spine));
        }

        private void Show()
        {
            quaternion before = Bone("Spine").localRotation;
            Preview.Show(_root);
            for (int i = 0; i < 5; i++) Preview.Advance(kFrame);
            Assert.IsTrue(Preview.IsOn);
            Assert.Greater(math.distance(before.value, ((quaternion)Bone("Spine").localRotation).value), 0.1f, "The preview doesn't move the spine.");
        }

        // How many parts have the same size and place.
        private int Same(BodyShape[] expected, BodyShape[] actual)
        {
            var collider = New("Shape").gameObject.AddComponent<YaspCollider>();
            return BodyParts.All.Count(part =>
            {
                expected[(int)part].WriteTo(collider);
                return actual[(int)part].Matches(collider);
            });
        }

        // Setting a rotation can change its last bits.
        private static void AssertClose(in LocalPose expected, in LocalPose actual)
        {
            Assert.Less(math.distance(expected.Position, actual.Position), 1e-6f);
            Assert.Less(math.distance(expected.Rotation.value, actual.Rotation.value), 1e-5f);
        }
    }
}
