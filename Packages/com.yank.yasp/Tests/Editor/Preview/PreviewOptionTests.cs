using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // Options of chains that change when and how they move work in the preview as in Play Mode. The head is turned, so that gravity
    // bends the hair.
    public class PreviewOptionTests : SceneFixture
    {
        private const float kFrame = 1f / 60f;

        private Transform _body;
        private Transform[] _hair;
        private YaspChain _chain;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _body = New("Body");
            Transform head = New("Head", _body);
            head.localPosition = new Vector3(0f, 1.5f, 0f);
            head.localRotation = quaternion.RotateZ(1.4f);
            _hair = NewLine(head, "Hair 1", "Hair 2", "Hair 3");
            _chain = _hair[0].gameObject.AddComponent<YaspChain>();
            _chain.Gravity = 1f;
            _chain.Sway = 0.3f;
        }

        [TearDown]
        public void StopPreview()
        {
            Preview.Stop();
            CharacterSight.IsSeen = renderer => renderer.isVisible;
        }

        // The first frame of the preview is already settled, but not again when it starts once more.
        [Test]
        public void SettleSeconds()
        {
            Quaternion[] rest = Shape();
            Preview.Show(_body);
            PlayFrames(61);
            Quaternion[] running = Shape();
            Preview.Stop();
            CollectionAssert.AreEqual(rest, Shape());

            _chain.SettleSeconds = 1f;
            Preview.Show(_body);
            PlayFrames(1);
            Quaternion[] settled = Shape();
            for (int i = 0; i < 3; i++) Assert.Less(Quaternion.Angle(running[i], settled[i]), 0.1f, $"Hair {i}");
            _chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() };
            PlayFrames(1);
            for (int i = 0; i < 3; i++) Assert.Less(Quaternion.Angle(settled[i], _hair[i].localRotation), 5f, $"Hair {i} after the preview was built again");
        }

        [Test]
        public void PauseWhenInvisible()
        {
            bool seen = false;
            CharacterSight.IsSeen = _ => seen;
            _body.gameObject.AddComponent<MeshRenderer>();
            _chain.PauseWhenInvisible = true;
            Preview.Show(_body);
            SwingFrames(0, 40);
            Quaternion[] paused = Shape();
            SwingFrames(40, 10);
            CollectionAssert.AreEqual(paused, Shape());
            seen = true;
            SwingFrames(50, 10);
            Assert.Greater(Quaternion.Angle(paused[1], _hair[1].localRotation), 0.05f, "It goes on.");
        }

        // In Play Mode this character would be skipped.
        [Test]
        public void CulledCharactersStillRun()
        {
            CharacterSight.IsSeen = _ => false;
            _body.gameObject.AddComponent<MeshRenderer>();
            _body.gameObject.AddComponent<Animator>().cullingMode = AnimatorCullingMode.CullCompletely;
            _chain.PauseWhenInvisible = true;
            Preview.Show(_body);
            SwingFrames(0, 40);
            Quaternion[] paused = Shape();
            _hair[1].localRotation = quaternion.RotateX(1f);
            SwingFrames(40, 1);
            CollectionAssert.AreEqual(paused, Shape());
        }

        // The car speeds up and turns. On it, the hair hangs as before.
        [Test]
        public void MovementBase([Values] bool hasBase)
        {
            Transform car = New("Car");
            _body.SetParent(car, false);
            if (hasBase) _chain.MovementBase = car;
            Preview.Show(car);
            PlayFrames(120);
            Quaternion[] hanging = Shape();
            float largest = 0f;
            for (int i = 0; i < 30; i++)
            {
                car.localPosition = new Vector3(0.02f * i * i, 0f, 0f);
                car.localRotation = quaternion.RotateY(0.03f * i);
                Preview.Advance(kFrame);
                for (int hair = 0; hair < 3; hair++) largest = Mathf.Max(largest, Quaternion.Angle(hanging[hair], _hair[hair].localRotation));
            }
            if (hasBase) Assert.Less(largest, 0.05f);
            else Assert.Greater(largest, 1f);
        }

        private void SwingFrames(int first, int count)
        {
            for (int i = first; i < first + count; i++)
            {
                _body.localPosition = new Vector3(math.sin(0.2f * i), 0f, 0f);
                Preview.Advance(kFrame);
            }
            _body.localPosition = Vector3.zero;
        }

        private Quaternion[] Shape() => new[] { _hair[0].localRotation, _hair[1].localRotation, _hair[2].localRotation };

        private static void PlayFrames(int count)
        {
            for (int i = 0; i < count; i++) Preview.Advance(kFrame);
        }
    }
}
