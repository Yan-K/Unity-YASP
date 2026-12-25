using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // The preview feels YASP Winds like Play Mode, also ones that are added while it runs.
    public class PreviewWindTests : SceneFixture
    {
        private const float kFrame = 1f / 60f;

        private Transform _body;
        private Transform[] _hair;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _body = New("Body");
            _hair = NewLine(_body, "Hair 1", "Hair 2", "Hair 3");
            _hair[0].gameObject.AddComponent<YaspChain>();
        }

        [TearDown]
        public void StopPreview() => Preview.Stop();

        [Test]
        public void TheBonesLeanWithTheWind([Values] bool addedLater)
        {
            YaspWind wind = null;
            if (!addedLater) wind = NewWind();
            Preview.Show(_body);
            PlayFrames(10);
            if (addedLater)
            {
                Assert.Less(math.abs(_hair[2].position.x), 1e-5f);
                wind = NewWind();
            }
            PlayFrames(120);
            Assert.Greater(_hair[2].position.x, 0.3f);

            wind.enabled = false;
            PlayFrames(300);
            Assert.Less(math.abs(_hair[2].position.x), 1e-3f, "Switched off.");
        }

        private YaspWind NewWind()
        {
            var wind = New("Wind").gameObject.AddComponent<YaspWind>();
            wind.transform.localRotation = quaternion.RotateY(math.PI / 2f);
            wind.Turbulence = 0f;
            wind.Strength = 0.4f;
            return wind;
        }

        private static void PlayFrames(int count)
        {
            for (int i = 0; i < count; i++) Preview.Advance(kFrame);
        }
    }
}
