using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // The preview that Grab YASP Chain starts by itself, and stops again when another tool is chosen.
    public class ToolPreviewTests : SceneFixture
    {
        private Transform _character;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _character = New("Character");
            NewLine(_character, "Hair 1", "Hair 2")[0].gameObject.AddComponent<YaspChain>();
        }

        [TearDown]
        public void StopPreview()
        {
            ToolPreview.Stop();
            Preview.Stop();
        }

        [Test]
        public void StopsTheOneThatItStarted()
        {
            Assert.IsTrue(ToolPreview.Start(_character));
            Assert.IsTrue(Preview.IsOn);
            Assert.AreEqual(_character, Preview.Root);
            Assert.IsTrue(ToolPreview.IsOwn);
            ToolPreview.Stop();
            Assert.IsFalse(Preview.IsOn);
        }

        // The tool grabs the one that runs, also of another character.
        [Test]
        public void LeavesAPreviewThatRunsAlone([Values] bool ofThisCharacter)
        {
            Transform other = New("Other");
            NewLine(other, "Tail")[0].gameObject.AddComponent<YaspChain>();
            Transform shown = ofThisCharacter ? _character : other;
            Preview.Show(shown);
            Assert.IsFalse(ToolPreview.Start(_character));
            Assert.AreEqual(shown, Preview.Root);
            ToolPreview.Stop();
            Assert.IsTrue(Preview.IsOn);
        }

        // Such as with the button in the Inspector, after the tool had started one.
        [Test]
        public void APreviewThatWasStartedAgainIsNotItsOwn()
        {
            ToolPreview.Start(_character);
            Preview.Stop();
            Preview.Show(_character);
            Assert.IsFalse(ToolPreview.IsOwn);
            ToolPreview.Stop();
            Assert.IsTrue(Preview.IsOn);
        }

        [Test]
        public void NothingStartsWithoutSomethingToSimulate()
        {
            Assert.IsFalse(ToolPreview.Start(null));
            Assert.IsFalse(ToolPreview.Start(New("Empty")));
            Assert.IsFalse(Preview.IsOn);
        }

        // That could be a recording.
        [Test]
        public void NothingStartsWhileTheAnimationWindowPreviews()
        {
            var driver = Track(ScriptableObject.CreateInstance<AnimationModeDriver>());
            AnimationMode.StartAnimationMode(driver);
            try
            {
                Assert.IsFalse(ToolPreview.Start(_character));
                Assert.IsTrue(AnimationMode.InAnimationMode(driver));
            }
            finally
            {
                AnimationMode.StopAnimationMode(driver);
            }
        }
    }
}
