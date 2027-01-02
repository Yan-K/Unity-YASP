using System.Collections;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // Play Mode and loading the scripts again end the preview and every pause, and the scene has its own poses after it. Only in Unity. Nothing in
    // this object is left after that, so everything is looked up by its name.
    public class PreviewReloadTests
    {
        private const string kBody = "Body of PreviewReloadTests", kHair = "Hair of PreviewReloadTests";

        private static readonly Quaternion kTurned = Quaternion.Euler(10f, 20f, 30f);

        private static Transform Hair => GameObject.Find(kBody + "/" + kHair).transform;

        [TearDown]
        public void CleanUp()
        {
            CharacterPreview.instance.Stop();
            GameObject body = GameObject.Find(kBody);
            if (body != null) Object.DestroyImmediate(body);
        }

        [UnityTest]
        public IEnumerator PlayModeEndsIt([Values] bool paused)
        {
            Show(paused);
            yield return new EnterPlayMode();
            AssertOff();
            yield return new ExitPlayMode();
            AssertOff();
            AssertOriginal();
            Show(false);
        }

        [UnityTest]
        public IEnumerator LoadingTheScriptsAgainEndsIt([Values] bool paused)
        {
            Show(paused);
            EditorUtility.RequestScriptReload();
            yield return new WaitForDomainReload();
            AssertOff();
            AssertOriginal();
            Show(false);
        }

        // Starts it, and looks whether it moves the hair.
        private static void Show(bool paused)
        {
            if (GameObject.Find(kBody) == null)
            {
                Transform body = new GameObject(kBody).transform, made = new GameObject(kHair).transform;
                made.SetParent(body, false);
                new GameObject("Tip").transform.SetParent(made, false);
                made.GetChild(0).localPosition = Vector3.right;
                made.localRotation = kTurned;
                made.gameObject.AddComponent<YaspChain>().Gravity = 1f;
            }
            Transform hair = Hair;
            CharacterPreview.instance.Show(hair.root);
            for (int i = 0; i < 20; i++) CharacterPreview.instance.Advance(1f / 60f);
            Assert.IsTrue(YaspPreview.IsRunning);
            Assert.Greater(Quaternion.Angle(kTurned, hair.localRotation), 1f, "Nothing moves.");
            if (!paused) return;
            YaspPreview.Pause("Pose Tool");
            Assert.AreEqual("Pose Tool", YaspPreview.PausedBy(hair.root));
            AssertOriginal();
        }

        private static void AssertOff()
        {
            Assert.IsFalse(YaspPreview.IsOn);
            Assert.IsFalse(AnimationMode.InAnimationMode());
            Assert.IsNull(YaspPreview.PausedBy(Hair.root), "The pause has ended.");
        }

        private static void AssertOriginal() => Assert.Less(math.distance(((quaternion)kTurned).value, ((quaternion)Hair.localRotation).value), 1e-6f);
    }
}
