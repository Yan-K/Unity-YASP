using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // What the foot of YASP Manager changes in the preview: its speed, Restart and the test motion. One frame after the other,
    // without waiting for Unity.
    public class TestMotionTests : SceneFixture
    {
        private const float kFrame = 1f / 60f;

        private Transform _body;
        private Transform[] _hair;
        private LocalPose _bodyRest;
        private LocalPose[] _hairRest;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _body = New("Body");
            _body.localPosition = new Vector3(1f, 2f, 3f);
            // Turned, and on its side, so that gravity can bend the hair.
            _body.localRotation = math.mul(quaternion.RotateY(0.4f), quaternion.RotateZ(1.4f));
            _hair = NewLine(_body, "Hair 1", "Hair 2", "Hair 3");
            _hair[0].gameObject.AddComponent<YaspChain>().Gravity = 1f;
            _bodyRest = PreviewPoses.Read(_body);
            _hairRest = _hair.Select(PreviewPoses.Read).ToArray();
        }

        [TearDown]
        public void StopPreview()
        {
            Preview.Stop();
            Undo.ClearAll();
        }

        // ── Shapes ──

        [Test]
        public void EachShapeStartsAtRestWithoutAJolt([Values("Swing", "Turn", "Bounce")] string shape)
        {
            var kind = (TestMotionKind)System.Enum.Parse(typeof(TestMotionKind), shape);
            Assert.AreEqual(_bodyRest, ShapeMotion.PoseAt(kind, 0f, 1.6f, _bodyRest));
            // Grows from nothing: the first frame moves far less than a frame at full size.
            float first = Distance(ShapeMotion.PoseAt(kind, kFrame, 1.6f, _bodyRest), _bodyRest);
            float later = MostInAFrame(kind, 5f);
            Assert.Greater(first, 0f);
            Assert.Less(first, later * 0.05f);
        }

        [Test]
        public void EachShapeGoesToAndFro([Values("Swing", "Turn", "Bounce")] string shape)
        {
            var kind = (TestMotionKind)System.Enum.Parse(typeof(TestMotionKind), shape);
            float period = kind == TestMotionKind.Swing ? ShapeMotion.kSwingPeriod : kind == TestMotionKind.Turn ? ShapeMotion.kTurnPeriod : ShapeMotion.kBouncePeriod;
            float start = 3f * period;
            LocalPose a = ShapeMotion.PoseAt(kind, start + 0.25f * period, 1.6f, _bodyRest);
            LocalPose b = ShapeMotion.PoseAt(kind, start + 0.75f * period, 1.6f, _bodyRest);
            LocalPose again = ShapeMotion.PoseAt(kind, start + 1.25f * period, 1.6f, _bodyRest);
            Assert.Greater(Distance(a, _bodyRest), 0.01f);
            Assert.Greater(Distance(a, b), Distance(a, _bodyRest));
            Assert.Less(Distance(a, again), 1e-4f);
            Assert.Less(Distance(ShapeMotion.PoseAt(kind, start, 1.6f, _bodyRest), _bodyRest), 1e-4f);
        }

        // Along the axes of the object, so that a character that is turned swings to its own sides.
        [Test]
        public void SwingIsSidewaysBounceIsUpAndTurnIsAroundUp()
        {
            float3 right = math.rotate(_bodyRest.Rotation, math.right()), up = math.rotate(_bodyRest.Rotation, math.up());
            float swingTime = 10f * ShapeMotion.kSwingPeriod + 0.25f * ShapeMotion.kSwingPeriod;
            LocalPose swing = ShapeMotion.PoseAt(TestMotionKind.Swing, swingTime, 2f, _bodyRest);
            Assert.Less(math.distance(swing.Position - _bodyRest.Position, right * 2f * ShapeMotion.kSwingDistance), 1e-4f);
            Assert.AreEqual(_bodyRest.Rotation, swing.Rotation);

            float bounceTime = 10f * ShapeMotion.kBouncePeriod + 0.25f * ShapeMotion.kBouncePeriod;
            LocalPose bounce = ShapeMotion.PoseAt(TestMotionKind.Bounce, bounceTime, 2f, _bodyRest);
            Assert.Less(math.distance(bounce.Position - _bodyRest.Position, up * 2f * ShapeMotion.kBounceDistance), 1e-4f);

            float turnTime = 10f * ShapeMotion.kTurnPeriod + 0.25f * ShapeMotion.kTurnPeriod;
            LocalPose turn = ShapeMotion.PoseAt(TestMotionKind.Turn, turnTime, 2f, _bodyRest);
            Assert.AreEqual(_bodyRest.Position, turn.Position);
            Assert.Less(math.distance(math.rotate(turn.Rotation, math.up()), up), 1e-4f);
            float degrees = math.degrees(2f * math.acos(math.min(1f, math.abs(math.dot(turn.Rotation.value, _bodyRest.Rotation.value)))));
            Assert.AreEqual(ShapeMotion.kTurnDegrees, degrees, 0.05f);
        }

        // ── In the preview ──

        [Test]
        public void TheMotionMovesTheCharacterAndTheChainFollows()
        {
            LocalPose[] still = Play(null, 90);
            Preview.Stop();
            LocalPose[] moved = Play(new ShapeMotion(_body, TestMotionKind.Swing, 1.6f), 90);
            Assert.AreNotEqual(_bodyRest, moved[0]);
            Assert.Greater(math.distance(still[1].Rotation.value, moved[1].Rotation.value), 1e-3f, "The chain doesn't see the motion.");
        }

        // Bit by bit, as anything else would be a change of the scene.
        [Test]
        public void NothingOfItStays([Values("Stop", "No motion", "Another motion", "Restart")] string how)
        {
            Play(new ShapeMotion(_body, TestMotionKind.Bounce, 1.6f), 40);
            Assert.AreNotEqual(_bodyRest, PreviewPoses.Read(_body));
            switch (how)
            {
                case "Stop":
                    Preview.Stop();
                    break;
                case "No motion":
                    Preview.SetMotion(null);
                    break;
                case "Another motion":
                    Preview.SetMotion(new Mover(New("Other")));
                    break;
                case "Restart":
                    Preview.Restart();
                    break;
            }
            Assert.AreEqual(_bodyRest, PreviewPoses.Read(_body));
            if (how == "Stop") AssertRest(_hair);
        }

        // Marked like the bones, so it isn't a change of the scene: saving gets the rest pose, and the next frame shows the motion again.
        [Test]
        public void ItIsNotSaved()
        {
            Play(new ShapeMotion(_body, TestMotionKind.Swing, 1.6f), 30);
            Preview.PutBack();
            Assert.AreEqual(_bodyRest, PreviewPoses.Read(_body));
            Preview.Advance(kFrame);
            Assert.AreNotEqual(_bodyRest, PreviewPoses.Read(_body));
            Assert.IsTrue(AnimationMode.IsPropertyAnimated(_body, "m_LocalPosition.x"));
            Preview.Stop();
            Assert.AreEqual(_bodyRest, PreviewPoses.Read(_body));
        }

        [Test]
        public void StoppingOrReplacingItDisposesOfIt([Values] bool stop)
        {
            var mover = new Mover(_body);
            Play(mover, 3);
            if (stop) Preview.Stop();
            else Preview.SetMotion(new Mover(_body));
            Assert.IsTrue(mover.IsDisposed);
            Assert.AreEqual(!stop, Preview.Motion != null);
        }

        // Nothing would ever move it back.
        [Test]
        public void AMotionWithoutAPreviewIsLeftOut()
        {
            var mover = new Mover(_body);
            Preview.SetMotion(mover);
            Assert.IsNull(Preview.Motion);
            Assert.IsTrue(mover.IsDisposed);
        }

        // Also a bone of the chain, which the simulation writes after it.
        [Test]
        public void ObjectsThatBothMoveAreMarkedOnce()
        {
            Play(new Mover(_body, _hair[0], _body), 5);
            Assert.IsTrue(Preview.IsOn);
            Preview.Stop();
            Assert.AreEqual(_bodyRest, PreviewPoses.Read(_body));
            AssertRest(_hair);
        }

        [Test]
        public void TheMotionGetsTheTimeOfThePreview()
        {
            var mover = new Mover(_body);
            Play(mover, 10);
            Assert.AreEqual(10f * kFrame, mover.Time, 1e-5f);
            Preview.Speed = 0.5f;
            Preview.Advance(kFrame);
            Assert.AreEqual(10.5f * kFrame, mover.Time, 1e-5f);
        }

        // ── Speed ──

        [Test]
        public void HalfTheSpeedIsHalfTheTime()
        {
            LocalPose[] slow = Play(null, 40, 0.5f);
            Preview.Stop();
            Preview.Show(_body);
            for (int i = 0; i < 40; i++) Preview.Advance(0.5f * kFrame);
            LocalPose[] halfFrames = _hair.Select(PreviewPoses.Read).ToArray();
            for (int i = 0; i < _hair.Length; i++)
                Assert.Less(math.distance(slow[i + 1].Rotation.value, halfFrames[i].Rotation.value), 1e-5f, _hair[i].name);
        }

        // It stands still and shows the last poses, not the rest pose.
        [Test]
        public void SpeedZeroStandsStill()
        {
            LocalPose[] before = Play(null, 20);
            Preview.Speed = 0f;
            for (int i = 0; i < 10; i++) Preview.Advance(kFrame);
            LocalPose[] after = _hair.Select(PreviewPoses.Read).ToArray();
            for (int i = 0; i < _hair.Length; i++) Assert.Less(math.distance(before[i + 1].Rotation.value, after[i].Rotation.value), 1e-5f, _hair[i].name);
            Assert.Greater(math.distance(_hairRest[0].Rotation.value, after[0].Rotation.value), 1e-3f, "It shows the rest pose.");
        }

        [Test]
        public void EveryPreviewStartsAtFullSpeed()
        {
            Preview.Speed = 0.25f;
            Preview.Show(_body);
            Assert.AreEqual(1f, Preview.Speed);
            Preview.Speed = 0.25f;
            Preview.Show(_body);
            Assert.AreEqual(1f, Preview.Speed);
            Preview.Speed = -1f;
            Assert.AreEqual(0f, Preview.Speed);
            Preview.Stop();
            Assert.AreEqual(1f, Preview.Speed);
        }

        // ── Restart ──

        // As if it had just started, without stopping: whoever started or keeps it still does.
        [Test]
        public void RestartBeginsAgainFromRest()
        {
            var mover = new Mover(_body);
            LocalPose[] first = Play(mover, 30);
            int session = Preview.Session;
            var keeper = new object();
            Preview.Keep(keeper);
            try
            {
                Hands hands = Preview.Hands;
                Preview.Restart();
                Assert.IsTrue(Preview.IsOn);
                Assert.AreEqual(session, Preview.Session);
                Assert.IsTrue(Preview.IsKept);
                Assert.AreNotSame(hands, Preview.Hands);
                Assert.AreSame(mover, Preview.Motion);
                Assert.AreEqual(0f, mover.Time);
                AssertRest(_hair);
                for (int i = 0; i < 30; i++) Preview.Advance(kFrame);
                for (int i = 0; i < _hair.Length; i++)
                    Assert.Less(math.distance(first[i + 1].Rotation.value, PreviewPoses.Read(_hair[i]).Rotation.value), 1e-5f, _hair[i].name);
            }
            finally
            {
                Preview.Release(keeper);
            }
        }

        [Test]
        public void RestartWithoutAPreviewDoesNothing()
        {
            Preview.Restart();
            Assert.IsFalse(Preview.IsOn);
            Assert.IsFalse(AnimationMode.InAnimationMode());
        }

        // The body and then each bone of the hair, after these frames.
        private LocalPose[] Play(TestMotion motion, int frames, float speed = 1f)
        {
            Preview.Show(_body);
            Preview.SetMotion(motion);
            Preview.Speed = speed;
            for (int i = 0; i < frames; i++) Preview.Advance(kFrame);
            Assert.IsTrue(Preview.IsOn);
            return new[] { _body }.Concat(_hair).Select(PreviewPoses.Read).ToArray();
        }

        private float MostInAFrame(TestMotionKind kind, float until)
        {
            float most = 0f;
            for (float t = 0f; t < until; t += kFrame)
                most = math.max(most, Distance(ShapeMotion.PoseAt(kind, t + kFrame, 1.6f, _bodyRest), ShapeMotion.PoseAt(kind, t, 1.6f, _bodyRest)));
            return most;
        }

        // Meters and about half the angle together, which is enough to tell more from less, also for tiny angles.
        private static float Distance(in LocalPose a, in LocalPose b) =>
            math.distance(a.Position, b.Position) + math.min(math.distance(a.Rotation.value, b.Rotation.value), math.distance(a.Rotation.value, -b.Rotation.value));

        private void AssertRest(IEnumerable<Transform> bones)
        {
            int i = 0;
            foreach (Transform bone in bones)
            {
                Assert.AreEqual(_hairRest[i], PreviewPoses.Read(bone), $"{bone.name} isn't in its rest pose.");
                i++;
            }
        }

        // Moves its objects up by its time.
        private sealed class Mover : TestMotion
        {
            private readonly Transform[] _objects;

            public Mover(params Transform[] objects) => _objects = objects;

            public bool IsDisposed { get; private set; }

            public override IReadOnlyList<Transform> Objects => _objects;

            protected override void Apply()
            {
                foreach (Transform obj in _objects) obj.localPosition += new Vector3(0f, Time, 0f);
            }

            public override void Dispose() => IsDisposed = true;
        }
    }
}
