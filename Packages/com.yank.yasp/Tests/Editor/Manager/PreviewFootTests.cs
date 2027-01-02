using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using YanK.Yasp.Editor.Tests.Components;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // The preview in the foot of YASP Manager: when its preview stops, and what Speed, Test Motion, Grab, Restart and Show in Scene
    // View change. Built without being shown. Only in Unity.
    public class PreviewFootTests : SceneFixture
    {
        private YaspManager _window;
        private Transform _character;
        private Object[] _selection;
        private TestMotionKind _motion;
        private RuntimeAnimatorController _controller;
        private SceneDisplay _display;
        private bool _autoPreview;

        private static CharacterPreview Preview => CharacterPreview.instance;

        private PreviewFoot Foot => _window.Preview;

        [SetUp]
        public void Build()
        {
            _selection = Selection.objects;
            _motion = PreviewOptions.Motion;
            _controller = PreviewOptions.Controller;
            _display = UserOptions.SceneDisplay;
            _autoPreview = ToolOptions.AutoPreview;
            PreviewOptions.Motion = TestMotionKind.None;
            Selection.objects = new Object[0];
            _character = NewCharacter("Character");
            _window = ScriptableObject.CreateInstance<YaspManager>();
            _window.CreateGUI();
            _window.SetRootObject(_character);
        }

        [TearDown]
        public void PutBack()
        {
            if (_window != null) Object.DestroyImmediate(_window);
            if (ToolManager.activeToolType == typeof(GrabTool)) ToolManager.RestorePreviousPersistentTool();
            ToolPreview.Stop();
            Preview.Stop();
            Selection.objects = _selection;
            PreviewOptions.Motion = _motion;
            PreviewOptions.Controller = _controller;
            UserOptions.SceneDisplay = _display;
            ToolOptions.AutoPreview = _autoPreview;
        }

        // ── When it stops ──

        [Test]
        public void PreviewStartsItAndSelectingSomethingElseDoesNotStopIt()
        {
            Foot.SwitchPreview();
            Assert.IsTrue(Preview.IsOn);
            Assert.AreSame(_character, Preview.Root);
            Assert.IsTrue(YaspUI.IsOn(Foot.PreviewButton));
            Assert.IsTrue(Foot.IsOwn);
            Assert.IsTrue(Preview.StaysWith(new[] { New("Something else").gameObject }));
            Foot.SwitchPreview();
            Assert.IsFalse(Preview.IsOn);
            Assert.IsFalse(YaspUI.IsOn(Foot.PreviewButton));
            Assert.IsFalse(Preview.IsKept);
        }

        [Test]
        public void ClosingTheWindowStopsIt()
        {
            Foot.SwitchPreview();
            Object.DestroyImmediate(_window);
            Assert.IsFalse(Preview.IsOn);
            Assert.IsFalse(Preview.IsKept);
        }

        // Another root object below the same top object is simulated by the same preview, so that one goes on.
        [Test]
        public void AnotherRootObjectStopsIt([Values] bool belowTheSameTop)
        {
            Foot.SwitchPreview();
            Transform other = belowTheSameTop ? New("Part", _character) : NewCharacter("Other");
            _window.SetRootObject(other);
            Assert.AreEqual(belowTheSameTop, Preview.IsOn);
            Assert.AreEqual(belowTheSameTop, Preview.IsKept);
            _window.ClearRootObject();
            Assert.IsFalse(Preview.IsOn);
            Assert.IsFalse(Preview.IsKept);
        }

        // Such as with the button in an Inspector: it shows that it runs, and stops it, but it isn't the window's.
        [Test]
        public void APreviewFromElsewhereFollowsItsOwnRules()
        {
            Preview.Show(_character);
            _window.Refresh();
            Assert.IsTrue(YaspUI.IsOn(Foot.PreviewButton));
            Assert.IsFalse(Foot.IsOwn);
            Assert.IsFalse(Preview.IsKept);
            Object.DestroyImmediate(_window);
            Assert.IsTrue(Preview.IsOn);
        }

        // Also when something else stopped it, so that a later preview isn't kept by mistake.
        [Test]
        public void ItIsNotKeptAfterItStopped()
        {
            Foot.SwitchPreview();
            Preview.Stop();
            Assert.IsFalse(Preview.IsKept);
            Preview.Show(_character);
            Assert.IsFalse(Preview.StaysWith(new GameObject[0]));
        }

        // ── Why there is none ──

        // The reason stands where the speed is otherwise, so nothing moves.
        [Test]
        public void ThereIsNothingToPreviewWithoutChains()
        {
            AssertCanPreview();
            _window.SetRootObject(New("Empty"));
            AssertObstacle(UiText.NothingToPreview, UiText.NothingToPreviewTooltip);
            Assert.IsFalse(Foot.RestartButton.enabledSelf);
            _window.SetRootObject(_character);
            AssertCanPreview();
        }

        [Test]
        public void APrefabFileHasNoPreview()
        {
            const string kPath = "Assets/YaspPreviewFootTests.prefab";
            try
            {
                _window.SetRootObject(PrefabUtility.SaveAsPrefabAsset(_character.gameObject, kPath).transform);
                AssertObstacle(UiText.NotInOpenScene, UiText.NotInOpenSceneTooltip);
            }
            finally
            {
                AssetDatabase.DeleteAsset(kPath);
            }
        }

        // The pointer over the foot is enough, as nothing tells when the Animation window starts.
        [Test]
        public void TheAnimationWindowComesFirst()
        {
            var driver = Track(ScriptableObject.CreateInstance<AnimationModeDriver>());
            AnimationMode.StartAnimationMode(driver);
            try
            {
                Foot.Refresh();
                AssertObstacle(UiText.OtherPreview, UiText.PreviewBusyTooltip);
            }
            finally
            {
                AnimationMode.StopAnimationMode(driver);
            }
            Foot.Refresh();
            AssertCanPreview();
            Foot.SwitchPreview();
            AssertCanPreview();
        }

        // ── Paused by another tool ──

        // The notice says so on every tab until it is over, and Preview starts it all the same.
        [Test]
        public void APauseIsInTheNotice([Values] bool wasOn)
        {
            if (wasOn) Foot.SwitchPreview();
            string text = UiText.PreviewPausedBy("Pose Tool");
            using (YaspPreview.Pause("Pose Tool"))
            {
                Assert.AreEqual(text, _window.Notice.Text);
                Assert.IsTrue(_window.Notice.IsProblem);
                Assert.IsNull(_window.Notice.Action);
                AssertCanPreview();
                Assert.IsFalse(YaspUI.IsOn(Foot.PreviewButton));
                Assert.IsFalse(Foot.RestartButton.enabledSelf);
                _window.ShowPage<BodyPage>();
                Assert.AreEqual(text, _window.Notice.Text);

                Foot.SwitchPreview();
                Assert.IsTrue(YaspPreview.IsRunning);
                Assert.IsTrue(Foot.IsOwn);
                Assert.IsTrue(YaspUI.IsOn(Foot.PreviewButton));
                Assert.IsTrue(Foot.RestartButton.enabledSelf);
                Assert.AreEqual(text, _window.Notice.Text);
                Foot.SwitchPreview();
                Assert.IsFalse(Preview.IsOn);
                Assert.AreEqual(text, _window.Notice.Text);
            }
            Assert.AreNotEqual(text, _window.Notice.Text);
        }

        [Test]
        public void OnlyAPauseOfTheRootObjectIsInTheNotice()
        {
            Transform other = NewCharacter("Other");
            string text = UiText.PreviewPausedBy("Pose Tool");
            using (YaspPreview.Pause("Pose Tool", other))
            {
                Assert.AreNotEqual(text, _window.Notice.Text);
                _window.SetRootObject(other);
                Assert.AreEqual(text, _window.Notice.Text);
                _window.ClearRootObject();
                Assert.AreNotEqual(text, _window.Notice.Text);
            }
        }

        // The preview that goes on is still the one of the window, with its speed.
        [Test]
        public void ItGoesOnAsItWas()
        {
            Foot.SetSpeed(0.25f);
            Foot.SwitchPreview();
            int session = Preview.Session;
            using (YaspPreview.Pause("Pose Tool")) Assert.IsFalse(YaspPreview.IsRunning);
            Assert.IsTrue(YaspPreview.IsRunning);
            Assert.AreEqual(session, Preview.Session);
            Assert.IsTrue(Foot.IsOwn);
            Assert.AreEqual(0.25f, Preview.Speed);
            Assert.IsTrue(YaspUI.IsOn(Foot.PreviewButton));
        }

        [UnityTest]
        public IEnumerator WhileItIsPausedGrabOnlyChoosesTheTool()
        {
            ToolOptions.AutoPreview = true;
            Selection.activeGameObject = _character.gameObject;
            yield return null;
            using (YaspPreview.Pause("Pose Tool"))
            {
                Foot.SwitchGrab();
                yield return null;
                Assert.AreEqual(typeof(GrabTool), ToolManager.activeToolType);
                Assert.IsFalse(YaspPreview.IsOn);
            }
        }

        // ── Restart ──

        [Test]
        public void RestartKeepsItRunning()
        {
            Foot.SwitchPreview();
            int session = Preview.Session;
            Assert.IsTrue(Foot.RestartButton.enabledSelf);
            Foot.Restart();
            Assert.IsTrue(Preview.IsOn);
            Assert.AreEqual(session, Preview.Session);
            Assert.IsTrue(Foot.IsOwn);
            Assert.IsTrue(Preview.IsKept);
        }

        // Only the preview of the root object of the window.
        [Test]
        public void RestartLeavesOtherPreviewsAlone()
        {
            Transform other = NewCharacter("Other");
            Preview.Show(other);
            _window.Refresh();
            Assert.IsFalse(Foot.RestartButton.enabledSelf);
            int session = Preview.Session;
            Hands hands = Preview.Hands;
            Foot.Restart();
            Assert.AreSame(hands, Preview.Hands);
            Assert.AreEqual(session, Preview.Session);
        }

        // ── Speed and Test Motion ──

        [Test]
        public void SpeedAndTestMotionGoToThePreviewOfTheRootObject()
        {
            Foot.SetSpeed(0.5f);
            Foot.SetMotion(TestMotionKind.Swing);
            Assert.IsFalse(Preview.IsOn);
            Foot.SwitchPreview();
            Assert.AreEqual(0.5f, Preview.Speed);
            AssertShape(TestMotionKind.Swing);

            Foot.SetSpeed(1.5f);
            Assert.AreEqual(1.5f, Preview.Speed);
            TestMotion swing = Preview.Motion;
            Foot.SetMotion(TestMotionKind.Turn);
            AssertShape(TestMotionKind.Turn);
            TestMotion turn = Preview.Motion;
            Assert.AreNotSame(swing, turn);
            Foot.Refresh();
            Assert.AreSame(turn, Preview.Motion, "Refresh made a new one.");
            Foot.SetMotion(TestMotionKind.None);
            Assert.IsNull(Preview.Motion);
        }

        // A preview of the root object from elsewhere gets them, and gets rid of them when the window closes or has another one.
        [Test]
        public void TheyAreOnlyForTheRootObjectOfTheWindow([Values] bool close)
        {
            Foot.SetSpeed(0.5f);
            Foot.SetMotion(TestMotionKind.Bounce);
            Preview.Show(_character);
            Assert.AreEqual(0.5f, Preview.Speed);
            AssertShape(TestMotionKind.Bounce);
            if (close) Object.DestroyImmediate(_window);
            else _window.SetRootObject(NewCharacter("Other"));
            Assert.IsTrue(Preview.IsOn);
            Assert.AreEqual(1f, Preview.Speed);
            Assert.IsNull(Preview.Motion);
        }

        [Test]
        public void APreviewOfAnotherObjectRunsAsItIs()
        {
            Foot.SetSpeed(0.5f);
            Foot.SetMotion(TestMotionKind.Swing);
            Preview.Show(NewCharacter("Other"));
            _window.Refresh();
            Assert.AreEqual(1f, Preview.Speed);
            Assert.IsNull(Preview.Motion);
        }

        // Another root object below the same top object: the motion moves that one now.
        [Test]
        public void TheMotionMovesTheRootObjectOfTheWindow()
        {
            Foot.SetMotion(TestMotionKind.Swing);
            Foot.SwitchPreview();
            Transform part = New("Part", _character);
            _window.SetRootObject(part);
            Assert.AreSame(part, Preview.Motion.Objects[0]);
        }

        [Test]
        public void AnAnimatorControllerNeedsOne()
        {
            Foot.SetMotion(TestMotionKind.AnimatorController);
            Assert.IsTrue(YaspUI.IsShown(Foot.ControllerField));
            Foot.SetController(null);
            Foot.SwitchPreview();
            Assert.IsNull(Preview.Motion);

            var controller = Track(new AnimatorController());
            controller.AddLayer("Base");
            Foot.SetController(controller);
            // Not an asset, so it can't be kept for the next time, but it plays now.
            Assert.IsInstanceOf<ControllerMotion>(Preview.Motion);
            Foot.SetMotion(TestMotionKind.Turn);
            Assert.IsFalse(YaspUI.IsShown(Foot.ControllerField));
        }

        // For all projects, and the controller for this one. The speed is 1 again, as a preview that stands still looks broken.
        [Test]
        public void TheChoicesStayButNotTheSpeed()
        {
            Foot.SetSpeed(0f);
            Assert.AreEqual(0f, Foot.SpeedSlider.value);
            Foot.SetMotion(TestMotionKind.Bounce);
            Object.DestroyImmediate(_window);
            _window = ScriptableObject.CreateInstance<YaspManager>();
            _window.CreateGUI();
            Assert.AreEqual(1f, Foot.SpeedSlider.value);
            Assert.AreEqual(TestMotionKind.Bounce, Foot.MotionField.value);
            _window.SetRootObject(_character);
            Foot.SwitchPreview();
            Assert.AreEqual(1f, Preview.Speed);
        }

        // It stays for every preview and root object while the window is open.
        [Test]
        public void TheSpeedStaysWhileTheWindowIsOpen()
        {
            Foot.SetSpeed(0.25f);
            Foot.SwitchPreview();
            Foot.SwitchPreview();
            _window.SetRootObject(NewCharacter("Other"));
            Foot.SwitchPreview();
            Assert.AreEqual(0.25f, Preview.Speed);
            Assert.AreEqual(0.25f, Foot.SpeedSlider.value);
            Foot.SetSpeed(9f);
            Assert.AreEqual(PreviewFoot.kMostSpeed, Preview.Speed);
        }

        // ── Grab and Show in Scene View ──

        // The tool starts the preview of the root object, not of the selected character, and stops it again with the next tool.
        [UnityTest]
        public IEnumerator GrabChoosesTheToolWithThePreviewOfTheRootObject()
        {
            ToolOptions.AutoPreview = true;
            Selection.activeGameObject = NewCharacter("Selected").gameObject;
            yield return null;
            Foot.SwitchGrab();
            yield return null;
            Assert.AreEqual(typeof(GrabTool), ToolManager.activeToolType);
            Assert.IsTrue(YaspUI.IsOn(Foot.GrabButton));
            Assert.IsTrue(Preview.IsOn);
            Assert.AreSame(_character, Preview.Root);
            Assert.IsTrue(ToolPreview.IsOwn);
            Foot.SwitchGrab();
            yield return null;
            Assert.AreNotEqual(typeof(GrabTool), ToolManager.activeToolType);
            Assert.IsFalse(Preview.IsOn);
        }

        // One that runs is the tool's to use, and goes on after it.
        [UnityTest]
        public IEnumerator GrabUsesThePreviewOfTheWindow()
        {
            ToolOptions.AutoPreview = true;
            Foot.SwitchPreview();
            Foot.SwitchGrab();
            yield return null;
            Assert.IsFalse(ToolPreview.IsOwn);
            ToolManager.RestorePreviousPersistentTool();
            yield return null;
            Assert.IsTrue(Preview.IsOn);
            Assert.IsTrue(Foot.IsOwn);
        }

        [UnityTest]
        public IEnumerator WithoutAutoPreviewGrabOnlyChoosesTheTool()
        {
            ToolOptions.AutoPreview = false;
            Foot.SwitchGrab();
            yield return null;
            Assert.AreEqual(typeof(GrabTool), ToolManager.activeToolType);
            Assert.IsFalse(Preview.IsOn);
        }

        // The same option as in the Preferences, which the Scene overlay had before.
        [Test]
        public void ShowInSceneViewIsTheOptionOfThePreferences()
        {
            Foot.SetDisplay(SceneDisplay.All);
            Assert.AreEqual(SceneDisplay.All, UserOptions.SceneDisplay);
            UserOptions.SceneDisplay = SceneDisplay.None;
            _window.Refresh();
            Assert.AreEqual(SceneDisplay.None, Foot.DisplayField.value);
            CollectionAssert.AreEqual(new[] { SceneDisplay.Selected, SceneDisplay.All, SceneDisplay.None }, Foot.DisplayField.choices);
        }

        // The check of the Body tab has another name than the option above it.
        [Test]
        public void OnlyOneControlIsNamedShowInSceneView()
        {
            _window.ShowPage<BodyPage>();
            Assert.AreEqual(1, _window.rootVisualElement.Query<Label>().ToList().Count(label => label.text == UiText.SceneDisplay));
            Assert.AreEqual(1, _window.rootVisualElement.Query<Toggle>().ToList().Count(toggle => toggle.text == UiText.ShowShapes));
        }

        private void AssertCanPreview()
        {
            Assert.IsTrue(Foot.PreviewButton.enabledSelf);
            Assert.AreEqual(UiText.WindowPreviewTooltip, Foot.PreviewButton.tooltip);
            Assert.IsTrue(YaspUI.IsShown(Foot.SpeedSlider));
            Assert.IsFalse(YaspUI.IsShown(Foot.ObstacleText));
        }

        private void AssertObstacle(string text, string tooltip)
        {
            Assert.IsFalse(Foot.PreviewButton.enabledSelf);
            Assert.AreEqual(tooltip, Foot.PreviewButton.tooltip);
            Assert.IsFalse(YaspUI.IsShown(Foot.SpeedSlider));
            Assert.IsTrue(YaspUI.IsShown(Foot.ObstacleText));
            Assert.AreEqual(text, Foot.ObstacleText.text);
            Assert.AreEqual(tooltip, Foot.ObstacleText.tooltip);
        }

        private Transform NewCharacter(string name)
        {
            Transform character = New(name);
            NewLine(character, "Hair 1", "Hair 2", "Hair 3")[0].gameObject.AddComponent<YaspChain>();
            return character;
        }

        private void AssertShape(TestMotionKind kind)
        {
            Assert.IsInstanceOf<ShapeMotion>(Preview.Motion);
            var shape = (ShapeMotion)Preview.Motion;
            Assert.AreEqual(kind, shape.Kind);
            Assert.AreSame(_window.RootObject, shape.Objects[0]);
        }
    }
}
