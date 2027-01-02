using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // The events of YaspSimulation belong to Play Mode: scripts that wait for them don't expect to change a scene that is being edited.
    public class PreviewEventTests : SceneFixture
    {
        [TearDown]
        public void StopPreview()
        {
            CharacterPreview.instance.Stop();
            YaspSimulation.ReplaceDriver(null);
        }

        [Test]
        public void ThePreviewCallsNoEvents()
        {
            Transform body = New("Body");
            body.localRotation = quaternion.RotateZ(1.4f);
            Transform[] hair = NewLine(body, "Hair 1", "Hair 2", "Hair 3");
            hair[0].gameObject.AddComponent<YaspChain>().Gravity = 1f;
            int calls = 0;
            YaspSimulation.BeforeSimulate += () => calls++;
            YaspSimulation.AfterSimulate += () => calls++;
            float before = hair[2].position.y;
            CharacterPreview.instance.Show(body);
            for (int i = 0; i < 40; i++) CharacterPreview.instance.Advance(1f / 60f);
            Assert.Less(hair[2].position.y, before - 0.1f, "It moves.");
            Assert.AreEqual(0, calls);
        }
    }
}
