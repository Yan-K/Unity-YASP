using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // Pins also work in the preview, whether they were set before it or while it runs.
    public class PreviewPinTests : SceneFixture
    {
        private static CharacterPreview Preview => CharacterPreview.instance;

        [TearDown]
        public void StopPreview() => Preview.Stop();

        [Test]
        public void APinnedBoneKeepsItsPose([Values] bool pinnedLater)
        {
            Transform body = New("Body");
            body.localRotation = quaternion.RotateZ(1.4f);
            Transform[] hair = NewLine(body, "Hair 1", "Hair 2", "Hair 3");
            var chain = hair[0].gameObject.AddComponent<YaspChain>();
            chain.Gravity = 0.3f;
            if (!pinnedLater) chain.SetPin(hair[1], 1f);
            Preview.Show(body);
            PlayFrames(30);
            if (pinnedLater)
            {
                Assert.Greater(Bend(hair[1]), 3f);
                chain.SetPin(hair[1], 1f);
                PlayFrames(1);
            }
            Assert.Greater(Bend(hair[0]), 3f);
            Assert.AreEqual(0f, Bend(hair[1]), 1e-3f);

            // Built again.
            NewLine(body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            PlayFrames(30);
            Assert.AreEqual(0f, Bend(hair[1]), 1e-3f);
            chain.ClearPins();
            PlayFrames(30);
            Assert.Greater(Bend(hair[1]), 3f);
        }

        private static float Bend(Transform bone) => Quaternion.Angle(Quaternion.identity, bone.localRotation);

        private static void PlayFrames(int count)
        {
            for (int i = 0; i < count; i++) Preview.Advance(1f / 60f);
        }
    }
}
