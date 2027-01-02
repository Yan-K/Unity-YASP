using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // What other tools can do with the preview. InspectorTests and PreviewFootTests have what the user sees of it.
    public class YaspPreviewTests : SceneFixture
    {
        private const float kFrame = 1f / 60f;

        // Of tests that fail, too.
        private readonly List<IDisposable> _pauses = new List<IDisposable>();
        private Transform _body;
        private Transform[] _hair;
        private LocalPose[] _original;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _body = New("Body");
            // Sideways, so that gravity can bend it.
            _body.localRotation = quaternion.RotateZ(1.4f);
            _hair = NewLine(_body, "Hair 1", "Hair 2", "Hair 3");
            _hair[0].gameObject.AddComponent<YaspChain>().Gravity = 1f;
            _original = _hair.Select(PreviewPoses.Read).ToArray();
        }

        [TearDown]
        public void StopPreview()
        {
            foreach (IDisposable pause in _pauses) pause.Dispose();
            _pauses.Clear();
            ToolPreview.Stop();
            Preview.Stop();
        }

        [Test]
        public void ItSaysWhatThePreviewDoes()
        {
            Assert.AreEqual((false, false, (Transform)null), (YaspPreview.IsOn, YaspPreview.IsRunning, YaspPreview.Root));
            Show();
            Assert.AreEqual((true, true, _body), (YaspPreview.IsOn, YaspPreview.IsRunning, YaspPreview.Root));
            YaspPreview.Stop();
            Assert.AreEqual((false, false, (Transform)null), (YaspPreview.IsOn, YaspPreview.IsRunning, YaspPreview.Root));
            AssertOriginal();
            YaspPreview.Stop();
        }

        // The tool can move the same objects and use the animation mode at once, and the swing goes on afterwards.
        [Test]
        public void WhileItIsPausedTheSceneHasItsOwnPoses()
        {
            Show();
            quaternion shown = _hair[0].localRotation;
            IDisposable pause = Pause("Pose Tool");
            AssertPaused();
            PlayFrames(30);
            AssertPaused();
            _hair[1].localRotation = quaternion.RotateX(1f);
            PlayFrames(1);
            Assert.Less(math.distance(quaternion.RotateX(1f).value, ((quaternion)_hair[1].localRotation).value), 1e-6f, "The tool moves it.");
            _hair[1].localRotation = _original[1].Rotation;

            pause.Dispose();
            Assert.IsTrue(YaspPreview.IsRunning);
            Preview.Advance(0f);
            Assert.Less(math.distance(shown.value, ((quaternion)_hair[0].localRotation).value), 1e-3f);
            YaspPreview.Stop();
            AssertOriginal();
        }

        [Test]
        public void ItGoesOnAfterTheLastPause()
        {
            Show();
            IDisposable first = Pause("Pose Tool"), second = Pause("Cloth Tool", _hair[1]);
            Assert.AreEqual("Cloth Tool", YaspPreview.PausedBy(_body));
            second.Dispose();
            second.Dispose();
            Assert.AreEqual("Pose Tool", YaspPreview.PausedBy(_body));
            AssertPaused();
            IDisposable third = Pause("Cloth Tool");
            first.Dispose();
            second.Dispose();
            AssertPaused();
            third.Dispose();
            Assert.IsNull(YaspPreview.PausedBy(_body));
            AssertRuns();
        }

        // Any object of it will do. One that gets another parent takes the pause along.
        [Test]
        public void OtherCharactersGoOn()
        {
            Transform other = New("Other"), hand = New("Hand", other);
            Show();
            Pause("Pose Tool", hand);
            Assert.AreEqual("Pose Tool", YaspPreview.PausedBy(other));
            Assert.IsNull(YaspPreview.PausedBy(_body));
            Assert.IsNull(YaspPreview.PausedBy(null));
            AssertRuns();
            hand.SetParent(_hair[2], false);
            PlayFrames(1);
            AssertPaused();
            Assert.IsNull(YaspPreview.PausedBy(other));
        }

        // The pause doesn't turn into one of all characters.
        [Test]
        public void APauseOfADeletedCharacterIsForNone()
        {
            Transform other = New("Other");
            Show();
            IDisposable pause = Pause("Pose Tool", other);
            Object.DestroyImmediate(other.gameObject);
            AssertRuns();
            Pause("Pose Tool", other);
            AssertRuns();
            pause.Dispose();
            AssertRuns();
        }

        [Test]
        public void DeletingAPausedCharacterEndsIt()
        {
            Show();
            IDisposable pause = Pause("Pose Tool", _body);
            Object.DestroyImmediate(_body.gameObject);
            // Only its own, as calling the test runner from here would end all tests.
            foreach (Delegate update in EditorApplication.update.GetInvocationList().Where(callback => callback.Target is CharacterPreview)) update.DynamicInvoke();
            Assert.IsFalse(YaspPreview.IsOn);
            Assert.IsNull(YaspPreview.Root);
            pause.Dispose();
            Assert.IsFalse(YaspPreview.IsOn);
        }

        // Until another tool asks. One that ends its pause meanwhile doesn't stop it.
        [Test]
        public void TheUserCanStartItAnyway([Values] bool wasOn)
        {
            if (wasOn) Show();
            IDisposable first = Pause("Pose Tool");
            Pause("Cloth Tool", _body);
            Show();
            Assert.AreEqual("Cloth Tool", YaspPreview.PausedBy(_body));
            first.Dispose();
            AssertRuns();
            IDisposable next = Pause("Pose Tool");
            AssertPaused();
            next.Dispose();
            AssertRuns();
            YaspPreview.Stop();
            AssertOriginal();
            Assert.AreEqual("Cloth Tool", YaspPreview.PausedBy(_body));
        }

        // Also not after the user has started and stopped one. Without a pause it does: see ToolPreviewTests.
        [Test]
        public void AToolDoesNotStartItByItself([Values] bool afterTheUser)
        {
            IDisposable pause = Pause("Pose Tool");
            if (afterTheUser)
            {
                Show();
                YaspPreview.Stop();
            }
            Assert.IsFalse(ToolPreview.Start(_body));
            Assert.IsFalse(YaspPreview.IsOn);
            pause.Dispose();
            Assert.IsFalse(YaspPreview.IsOn);
            Assert.IsTrue(ToolPreview.Start(_body));
        }

        // The tool can use the animation mode itself, and then the button can't start the preview.
        [Test]
        public void AToolCanUseTheAnimationModeMeanwhile()
        {
            Show();
            IDisposable pause = Pause("Pose Tool");
            Assert.AreEqual(PreviewObstacle.None, CharacterPreview.FindObstacle(_body));
            var driver = Track(ScriptableObject.CreateInstance<AnimationModeDriver>());
            AnimationMode.StartAnimationMode(driver);
            try
            {
                Assert.IsTrue(AnimationMode.InAnimationMode(driver));
                Assert.AreEqual(PreviewObstacle.OtherPreview, CharacterPreview.FindObstacle(_body));
                PlayFrames(2);
                Assert.IsTrue(AnimationMode.InAnimationMode(driver));
            }
            finally
            {
                AnimationMode.StopAnimationMode(driver);
            }
            pause.Dispose();
            AssertRuns();
        }

        // Grab YASP Chain would hold a bone that isn't there.
        [Test]
        public void NothingCanBeGrabbedMeanwhile()
        {
            Show();
            Hands hands = Preview.Hands;
            Assert.IsNotNull(hands);
            IDisposable pause = Pause("Pose Tool");
            Assert.IsNull(Preview.Hands);
            pause.Dispose();
            Assert.AreSame(hands, Preview.Hands);
        }

        [Test]
        public void ItTellsWhatHasChanged()
        {
            var heard = new List<string>();
            void Hear() => heard.Add(YaspPreview.IsRunning ? "runs" : YaspPreview.IsOn ? "paused" : "off");
            void AssertHeard(params string[] expected)
            {
                CollectionAssert.AreEqual(expected, heard);
                heard.Clear();
            }
            YaspPreview.Changed += Hear;
            try
            {
                Pause("Pose Tool").Dispose();
                AssertHeard();
                Preview.Show(_body);
                AssertHeard("runs");
                IDisposable first = Pause("Pose Tool"), second = Pause("Cloth Tool");
                AssertHeard("paused");
                first.Dispose();
                AssertHeard();
                second.Dispose();
                AssertHeard("runs");
                Pause("Pose Tool");
                AssertHeard("paused");
                Preview.Show(_body);
                AssertHeard("off", "runs");
                YaspPreview.Stop();
                AssertHeard("off");
            }
            finally
            {
                YaspPreview.Changed -= Hear;
            }
        }

        // The tool still gets what ends its pause.
        [Test]
        public void AnExceptionInAnotherToolStopsNothing()
        {
            int count = 0;
            void Fail() => throw new InvalidOperationException("Not today");
            void Hear() => count++;
            Show();
            YaspPreview.Changed += Fail;
            YaspPreview.Changed += Hear;
            try
            {
                LogAssert.Expect(LogType.Exception, new Regex("Not today"));
                IDisposable pause = Pause("Pose Tool");
                Assert.AreEqual(1, count);
                AssertPaused();
                LogAssert.Expect(LogType.Exception, new Regex("Not today"));
                pause.Dispose();
                Assert.AreEqual(2, count);
                AssertRuns();
            }
            finally
            {
                YaspPreview.Changed -= Fail;
                YaspPreview.Changed -= Hear;
            }
        }

        [Test]
        public void APauseNeedsAName([Values(null, "", " ")] string name)
        {
            Show();
            Assert.Throws<ArgumentException>(() => YaspPreview.Pause(name));
            AssertRuns();
        }

        private IDisposable Pause(string by, Transform character = null)
        {
            IDisposable pause = YaspPreview.Pause(by, character);
            _pauses.Add(pause);
            return pause;
        }

        private void Show()
        {
            Preview.Show(_body);
            PlayFrames(20);
            AssertRuns();
        }

        private static void PlayFrames(int count)
        {
            for (int i = 0; i < count; i++) Preview.Advance(kFrame);
        }

        private void AssertRuns()
        {
            PlayFrames(1);
            Assert.IsTrue(YaspPreview.IsRunning);
            Assert.Greater(math.distance(_original[0].Rotation.value, PreviewPoses.Read(_hair[0]).Rotation.value), 1e-3f, "Nothing moves.");
        }

        private void AssertPaused()
        {
            Assert.AreEqual((true, false, _body), (YaspPreview.IsOn, YaspPreview.IsRunning, YaspPreview.Root));
            Assert.IsFalse(AnimationMode.InAnimationMode());
            AssertOriginal();
        }

        // Bit by bit, as anything else would be a change.
        private void AssertOriginal()
        {
            for (int i = 0; i < _hair.Length; i++) Assert.AreEqual(_original[i], PreviewPoses.Read(_hair[i]), _hair[i].name);
        }
    }
}
