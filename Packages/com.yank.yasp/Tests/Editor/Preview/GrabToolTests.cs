using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Editor.Tests.Components;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // The preview of Grab YASP Chain as a global tool: Auto Preview, and selecting something else while it is chosen. SceneToolTests
    // has the clicks.
    public class GrabToolTests : SceneFixture
    {
        private Transform _character;
        private YaspChain _chain;
        private Object[] _selection;
        private bool _autoPreview;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _selection = Selection.objects;
            _autoPreview = ToolOptions.AutoPreview;
            ToolOptions.AutoPreview = true;
            Selection.objects = new Object[0];
            _character = New("Character");
            _chain = NewLine(_character, "Hair 1", "Hair 2", "Hair 3")[0].gameObject.AddComponent<YaspChain>();
            _chain.CanBeGrabbed = true;
        }

        [TearDown]
        public void PutBack()
        {
            if (ToolManager.activeToolType == typeof(GrabTool)) ToolManager.RestorePreviousPersistentTool();
            ToolPreview.Stop();
            Preview.Stop();
            Selection.objects = _selection;
            ToolOptions.AutoPreview = _autoPreview;
        }

        [UnityTest]
        public IEnumerator ChoosingItStartsThePreviewAndAnotherToolStopsIt()
        {
            yield return Select(_chain.gameObject);
            yield return Choose();
            Assert.IsTrue(Preview.IsOn);
            Assert.AreEqual(_character, Preview.Root);
            ToolManager.RestorePreviousPersistentTool();
            yield return null;
            Assert.IsFalse(Preview.IsOn);
        }

        [UnityTest]
        public IEnumerator WithoutAutoPreviewNothingStarts()
        {
            ToolOptions.AutoPreview = false;
            yield return Select(_chain.gameObject);
            yield return Choose();
            Assert.IsFalse(Preview.IsOn);
        }

        // Whoever started it decides when it stops.
        [UnityTest]
        public IEnumerator APreviewThatRanBeforeGoesOn()
        {
            yield return Select(_chain.gameObject);
            Preview.Show(_character);
            yield return Choose();
            ToolManager.RestorePreviousPersistentTool();
            yield return null;
            Assert.IsTrue(Preview.IsOn);
        }

        [UnityTest]
        public IEnumerator SelectingSomethingElseKeepsThePreview()
        {
            yield return Select(_chain.gameObject);
            yield return Choose();
            yield return Select(New("Other").gameObject);
            Assert.IsTrue(Preview.IsOn);
            Assert.AreEqual(_character, Preview.Root);
            ToolManager.RestorePreviousPersistentTool();
            yield return null;
            Assert.IsFalse(Preview.IsOn);
        }

        // Chosen with nothing selected, the first character that is selected gets the preview. After that, one that was stopped stays
        // stopped.
        [UnityTest]
        public IEnumerator SelectingACharacterStartsTheFirstPreview()
        {
            yield return Choose();
            Assert.IsFalse(Preview.IsOn);
            yield return Select(_chain.gameObject);
            Assert.IsTrue(Preview.IsOn);
            Preview.Stop();
            yield return Select(_character.gameObject);
            Assert.IsFalse(Preview.IsOn);
        }

        // Play Mode stops the preview. Entering Play Mode itself is left to the person who checks a version of Unity.
        [UnityTest]
        public IEnumerator BackInEditModeThePreviewStartsAgain()
        {
            yield return Select(_chain.gameObject);
            yield return Choose();
            Preview.Stop();
            typeof(GrabTool).GetMethod("OnPlayModeChanged", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { PlayModeStateChange.EnteredEditMode });
            Assert.IsTrue(Preview.IsOn);
        }

        private static IEnumerator Select(GameObject obj)
        {
            Selection.activeGameObject = obj;
            // Unity says that it has changed in the next update.
            yield return null;
            yield return null;
        }

        private static IEnumerator Choose()
        {
            ToolManager.SetActiveTool<GrabTool>();
            yield return null;
            Assert.AreEqual(typeof(GrabTool), ToolManager.activeToolType);
        }
    }
}
