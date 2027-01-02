using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // One frame after the other, without waiting for Unity. PreviewSceneTests has everything that comes from its events.
    public class CharacterPreviewTests : SceneFixture
    {
        private const float kFrame = 1f / 60f;

        private static readonly string[] kWaysToEnd = { "Stop", "Frame", "Put back" };

        private Transform _head;
        private Transform[] _hair;
        private YaspChain _chain;
        private LocalPose[] _original;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _head = New("Head", New("Body"));
            _head.localPosition = new Vector3(0f, 1.5f, 0f);
            // Sideways, so that gravity can bend it.
            _head.localRotation = Turned(0f, 0f, 80f);
            _hair = NewLine(_head, "Hair 1", "Hair 2", "Hair 3");
            _hair[1].localRotation = Turned(10f, 20f, 30f);
            _hair[1].localScale = new Vector3(1f, 1.2f, 1f);
            _chain = _hair[0].gameObject.AddComponent<YaspChain>();
            _chain.Gravity = 1f;
            _original = _hair.Select(PreviewPoses.Read).ToArray();
        }

        [TearDown]
        public void StopPreview()
        {
            Preview.Stop();
            Undo.ClearAll();
        }

        [Test]
        public void TheSceneHasItsOwnPosesAgain([Values] bool twice)
        {
            Show();
            Assert.IsTrue(AnimationMode.InAnimationMode());
            Preview.Stop();
            AssertOriginal(_hair);
            Assert.IsFalse(AnimationMode.InAnimationMode());
            if (!twice) return;
            Show();
            Preview.Stop();
            AssertOriginal(_hair);
        }

        // In every frame, for every bone.
        [Test]
        public void LookingForLostMarksDoesNotAllocate()
        {
            var poses = new PreviewPoses(_head.root, new StrayPoses());
            Assert.IsFalse(poses.LostMarks);
            Assert.IsTrue(poses.Enter(_hair));
            try
            {
                bool lost = true;
                Assert.That(() => { lost = poses.LostMarks; }, Is.Not.AllocatingGCMemory());
                Assert.IsFalse(lost);
            }
            finally
            {
                poses.Leave();
            }
        }

        [Test]
        public void ALongPauseIsOnlySixSteps()
        {
            LocalPose[] Play(float pause)
            {
                Preview.Show(_head.root);
                Preview.Advance(kFrame);
                Preview.Advance(pause);
                LocalPose[] poses = _hair.Select(PreviewPoses.Read).ToArray();
                Preview.Stop();
                return poses;
            }
            LocalPose[] expected = Play(6.2f * kFrame), actual = Play(3600f);
            for (int i = 0; i < expected.Length; i++)
                Assert.Less(math.distance(expected[i].Rotation.value, actual[i].Rotation.value), 1e-4f);
        }

        [Test]
        public void OtherObjectsCanBeMoved()
        {
            Show();
            Undo.RecordObject(_head, "Turn");
            _head.localRotation = Turned(30f, 0f, 0f);
            Undo.FlushUndoRecordObjects();
            Preview.Advance(kFrame);
            Assert.IsTrue(Preview.IsOn);
            Preview.Stop();
            AssertOriginal(_hair);
            Assert.Less(Quaternion.Angle(Turned(30f, 0f, 0f), _head.localRotation), 0.1f);
            Undo.PerformUndo();
            Assert.Less(Quaternion.Angle(Turned(0f, 0f, 80f), _head.localRotation), 0.1f);
        }

        // The preview writes them again anyway.
        [Test]
        public void EditsOfItsBonesAreNotKept()
        {
            MoveBody();
            Show();
            foreach (Transform bone in _hair)
            {
                Undo.RecordObject(bone, "Edit");
                bone.localPosition += Vector3.one;
                bone.localRotation = Turned(0f, 90f, 0f);
                Undo.FlushUndoRecordObjects();
                Undo.IncrementCurrentGroup();
                Preview.Advance(kFrame);
            }
            Preview.Stop();
            AssertOriginal(_hair);
            // So this is still the last thing that can be undone.
            Undo.PerformUndo();
            Assert.AreEqual(Vector3.zero, _head.root.localPosition);
            AssertOriginal(_hair);
        }

        [Test]
        public void ThePreviewCannotBeUndone()
        {
            MoveBody();
            Show();
            Preview.Stop();
            Undo.PerformUndo();
            Assert.AreEqual(Vector3.zero, _head.root.localPosition);
            AssertOriginal(_hair);
        }

        [Test]
        public void OlderEditsOfItsBonesCanBeUndone()
        {
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(_hair[1], "Edit");
            _hair[1].localPosition = new Vector3(0f, 2f, 0f);
            _hair[1].localRotation = Turned(50f, 0f, 0f);
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            Show();
            Undo.PerformUndo();
            PlayFrames(5);
            Assert.IsTrue(Preview.IsOn);
            Preview.Stop();
            AssertOriginal(_hair);
        }

        [Test]
        public void WhatIsSwitchedOffGoesBack()
        {
            Show();
            _chain.enabled = false;
            Preview.Advance(kFrame);
            // Setting a rotation can change its last bits. Only what stays in the scene has to be exact.
            for (int i = 0; i < _hair.Length; i++)
                Assert.Less(math.distance(_original[i].Rotation.value, PreviewPoses.Read(_hair[i]).Rotation.value), 1e-6f);
            _chain.enabled = true;
            PlayFrames(20);
            AssertMoved();
            _chain.enabled = false;
            Preview.Advance(kFrame);
            Preview.Stop();
            AssertOriginal(_hair);
        }

        // Nothing moves them any more, so they are like any other object.
        [Test]
        public void BonesOfAChainThatIsOffCanBeMoved([Values] bool wholeObject, [Values] bool undoWhileItRuns)
        {
            Show();
            SwitchOff(wholeObject);
            Preview.Advance(kFrame);
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(_hair[0], "Edit");
            _hair[0].localPosition += Vector3.one;
            _hair[0].localRotation = Turned(0f, 90f, 0f);
            LocalPose edited = PreviewPoses.Read(_hair[0]);
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            PlayFrames(5);
            Assert.IsTrue(Preview.IsOn);
            Assert.AreEqual(edited, PreviewPoses.Read(_hair[0]));
            if (undoWhileItRuns)
            {
                Undo.PerformUndo();
                PlayFrames(5);
                Preview.Stop();
            }
            else
            {
                Preview.Stop();
                Assert.AreEqual(edited, PreviewPoses.Read(_hair[0]));
                Undo.PerformUndo();
            }
            AssertOriginal(_hair);
        }

        [Test]
        public void SwitchingOnStartsFromThePoseThatItWasGiven([Values] bool wholeObject)
        {
            Show();
            SwitchOff(wholeObject);
            Preview.Advance(kFrame);
            _hair[0].localPosition = new Vector3(0f, 0.5f, 0.2f);
            _hair[0].localRotation = Turned(40f, 0f, 20f);
            _hair[1].localRotation = Turned(0f, 0f, 60f);
            _original = _hair.Select(PreviewPoses.Read).ToArray();
            PlayFrames(3);
            _hair[0].gameObject.SetActive(true);
            _chain.enabled = true;
            PlayFrames(10);
            for (int i = 0; i < _hair.Length; i++) Assert.AreEqual(_original[i], Preview.ReadOriginal(_hair[i]));
            AssertMoved();
            LocalPose[] switched = _hair.Select(PreviewPoses.Read).ToArray();
            Preview.Stop();
            AssertOriginal(_hair);

            Preview.Show(_head.root);
            PlayFrames(10);
            for (int i = 0; i < _hair.Length; i++)
                Assert.Less(math.distance(PreviewPoses.Read(_hair[i]).Rotation.value, switched[i].Rotation.value), 1e-4f, _hair[i].name);
            Preview.Stop();
            AssertOriginal(_hair);
        }

        [Test]
        public void OtherBonesAreUsedAtOnce()
        {
            Show();
            _chain.Ignored = new[] { _hair[2] };
            _chain.TipOffset = Vector3.up;
            Preview.Advance(kFrame);
            Assert.AreEqual(_original[2], PreviewPoses.Read(_hair[2]));
            _hair[2].localPosition = Vector3.one;
            Preview.Advance(kFrame);
            Preview.Stop();
            AssertOriginal(_hair.Take(2));
            Assert.AreEqual(Vector3.one, _hair[2].localPosition, "It isn't part of the preview any more.");
        }

        // No object is at the end of the chain, so its place can't come from the animated pose.
        [Test]
        public void ANewTipOffsetCountsWithoutARestart([Values] bool animated)
        {
            _chain.BonesAreAnimated = animated;
            _chain.TipOffset = new Vector3(0f, 0.1f, 0f);
            Show();
            _chain.TipOffset = new Vector3(0.3f, 0f, 0f);
            PlayFrames(1200);
            quaternion changed = PreviewPoses.Read(_hair[2]).Rotation;
            Preview.Restart();
            PlayFrames(1200);
            Assert.Less(math.distance(PreviewPoses.Read(_hair[2]).Rotation.value, changed.value), 1e-3f);
            Assert.Greater(math.distance(_original[2].Rotation.value, changed.value), 0.1f, "It hangs down in any direction.");
        }

        // For saving, and for buttons that read poses.
        [Test]
        public void PutBackIsOnlyForAMoment()
        {
            Show();
            LocalPose before = PreviewPoses.Read(_hair[0]);
            Preview.PutBack();
            AssertOriginal(_hair);
            Assert.IsFalse(AnimationMode.InAnimationMode());
            Preview.Advance(0f);
            Assert.Less(math.distance(before.Rotation.value, PreviewPoses.Read(_hair[0]).Rotation.value), 1e-3f, "The motion carries on.");
            AssertMoved();
            Preview.Stop();
            AssertOriginal(_hair);
        }

        [Test]
        public void TheOriginalPosesCanBeRead()
        {
            Show();
            for (int i = 0; i < _hair.Length; i++) Assert.AreEqual(_original[i], Preview.ReadOriginal(_hair[i]));
            Assert.AreEqual(PreviewPoses.Read(_head), Preview.ReadOriginal(_head));
        }

        [Test]
        public void CopiesHaveTheOriginalPoses([ValueSource(nameof(kWaysToEnd))] string next, [Values] bool onlyBones)
        {
            Show();
            Transform copy = onlyBones
                ? Track(Object.Instantiate(_hair[0].gameObject)).transform
                : Track(Object.Instantiate(_head.root.gameObject)).transform.GetChild(0).GetChild(0);
            if (next == "Stop") Preview.Stop();
            else if (next == "Frame") Preview.Advance(kFrame);
            else Preview.PutBack();
            AssertOriginal(new[] { copy, copy.GetChild(0), copy.GetChild(0).GetChild(0) });
        }

        // Only a new object can be a copy. Any other one can have the same pose by chance.
        [Test]
        public void OtherObjectsKeepAPoseThatABoneIsShownWith([ValueSource(nameof(kWaysToEnd))] string next)
        {
            Transform hat = NewHat();
            LocalPose original = PreviewPoses.Read(hat);
            Show();
            LocalPose shown = PreviewPoses.Read(hat);
            Preview.Stop();
            Transform other = New("Other");
            PreviewPoses.WriteExactly(other, shown);
            Show();
            Assert.AreEqual(shown, PreviewPoses.Read(hat));
            New("New").localPosition = Vector3.one;
            if (next == "Stop") Preview.Stop();
            else if (next == "Frame") Preview.Advance(kFrame);
            else Preview.PutBack();
            Preview.Stop();
            Assert.AreEqual(shown, PreviewPoses.Read(other));
            Assert.AreEqual(original, PreviewPoses.Read(hat));
        }

        // What redo makes counts as equal to the copy that was there before.
        [Test]
        public void CopiesThatComeBackHaveTheOriginalPoses()
        {
            Transform hat = NewHat();
            LocalPose original = PreviewPoses.Read(hat);
            Show();
            LocalPose shown = PreviewPoses.Read(hat);
            Transform copy = Track(Object.Instantiate(hat.gameObject)).transform;
            copy.gameObject.name = "Copy";
            Preview.Advance(kFrame);
            Assert.AreEqual(original, PreviewPoses.Read(copy));
            PreviewPoses.WriteExactly(copy, shown);
            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(copy.gameObject);
            Preview.Advance(kFrame);
            Undo.PerformUndo();
            Preview.Advance(kFrame);
            copy = Track(_head.gameObject.scene.GetRootGameObjects().Single(obj => obj.name == "Copy")).transform;
            Assert.AreEqual(original, PreviewPoses.Read(copy));
        }

        // Not only the last bone, as that one never turns.
        [Test]
        public void DeletedBonesComeBackInTheirOriginalPose([Values(1, 2)] int bone, [Values] bool afterAFrame, [Values] bool afterTheEnd)
        {
            Show();
            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(_hair[bone].gameObject);
            if (afterAFrame) Preview.Advance(kFrame);
            if (afterTheEnd) Preview.Stop();
            Undo.PerformUndo();
            _hair[1] = _hair[0].GetChild(0);
            _hair[2] = _hair[1].GetChild(0);
            if (afterAFrame || afterTheEnd) Assert.AreEqual(_original[bone], PreviewPoses.Read(_hair[bone]));
            Preview.Stop();
            AssertOriginal(_hair);
        }

        // Unity only keeps about nine of ten as they are when they are set again.
        [Test]
        public void EveryRotationComesBack()
        {
            var random = new Unity.Mathematics.Random(1);
            Transform bone = _hair[2];
            int changed = 0;
            for (int i = 0; i < 200; i++)
            {
                bone.localRotation = random.NextQuaternionRotation();
                LocalPose original = PreviewPoses.Read(bone);
                bone.localRotation = Quaternion.identity;
                PreviewPoses.Write(bone, original);
                if (!original.Equals(PreviewPoses.Read(bone))) changed++;
                bone.localRotation = Quaternion.identity;
                PreviewPoses.WriteExactly(bone, original);
                Assert.AreEqual(original, PreviewPoses.Read(bone));
            }
            Assert.Greater(changed, 0, "WriteExactly isn't needed any more.");
        }

        [Test]
        public void StopsWhenTheCharacterIsGone()
        {
            Show();
            Object.DestroyImmediate(_head.root.gameObject);
            // Only its own, as calling the test runner from here would end all tests.
            foreach (Delegate update in EditorApplication.update.GetInvocationList().Where(callback => callback.Target is CharacterPreview)) update.DynamicInvoke();
            Assert.IsFalse(Preview.IsOn);
            Assert.IsFalse(AnimationMode.InAnimationMode());
        }

        [Test]
        public void LeavesAnotherPreviewAlone()
        {
            var driver = Track(ScriptableObject.CreateInstance<AnimationModeDriver>());
            AnimationMode.StartAnimationMode(driver);
            try
            {
                Preview.Show(_head.root);
                Assert.IsFalse(Preview.IsOn);
                Assert.IsTrue(AnimationMode.InAnimationMode(driver));
            }
            finally
            {
                AnimationMode.StopAnimationMode(driver);
            }
        }

        // The Animation window also asks first and switches its buttons off.
        [Test]
        public void AnotherPreviewCannotStart()
        {
            Show();
            var driver = Track(ScriptableObject.CreateInstance<AnimationModeDriver>());
            AnimationMode.StartAnimationMode(driver);
            Assert.IsFalse(AnimationMode.InAnimationMode(driver));
            AnimationMode.StopAnimationMode(driver);
            Assert.IsTrue(AnimationMode.InAnimationMode());
            Preview.Advance(kFrame);
            Assert.IsTrue(Preview.IsOn);
            Preview.Stop();
            AssertOriginal(_hair);
            Assert.IsFalse(AnimationMode.InAnimationMode());
        }

        // Some tools end every other preview before they start their own. What they mark isn't marked for this one, also if it has the same
        // bones.
        [Test]
        public void EndsWhenAnotherPreviewTakesOverItsBones()
        {
            Show();
            foreach (AnimationModeDriver other in Resources.FindObjectsOfTypeAll<AnimationModeDriver>())
                if (AnimationMode.InAnimationMode(other)) AnimationMode.StopAnimationMode(other);
            var driver = Track(ScriptableObject.CreateInstance<AnimationModeDriver>());
            AnimationMode.StartAnimationMode(driver);
            try
            {
                Assert.IsTrue(AnimationMode.InAnimationMode(driver));
                AnimationMode.BeginSampling();
                foreach (Transform bone in _hair)
                {
                    foreach (string path in new[] { "m_LocalPosition.x", "m_LocalRotation.x", "m_LocalScale.x" })
                    {
                        using var serialized = new SerializedObject(bone);
                        string value = serialized.FindProperty(path).floatValue.ToString("G9", System.Globalization.CultureInfo.InvariantCulture);
                        AnimationMode.AddPropertyModification(EditorCurveBinding.FloatCurve("", typeof(Transform), path),
                            new PropertyModification { target = bone, propertyPath = path, value = value }, false);
                    }
                }
                AnimationMode.EndSampling();
                Preview.Advance(kFrame);
                Assert.IsFalse(Preview.IsOn);
                Assert.IsTrue(AnimationMode.InAnimationMode(driver));
                AssertOriginal(_hair);
            }
            finally
            {
                AnimationMode.StopAnimationMode(driver);
            }
            AssertOriginal(_hair);
        }

        // What the button of YASP Manager says instead. The Animation window doesn't change whether there is something to show, so the
        // button in an Inspector stays, switched off.
        [Test]
        public void ItSaysWhatIsInTheWay()
        {
            Assert.AreEqual(PreviewObstacle.NoObject, CharacterPreview.FindObstacle(null));
            Assert.AreEqual(PreviewObstacle.NothingToPreview, CharacterPreview.FindObstacle(New("Empty")));
            Assert.IsFalse(CharacterPreview.CanShow(null));
            Assert.IsFalse(CharacterPreview.CanShow(New("Empty")));
            Assert.AreEqual(PreviewObstacle.None, CharacterPreview.FindObstacle(_head.root));
            Transform turned = New("Turned");
            turned.gameObject.AddComponent<YaspRotationConstraint>();
            Assert.AreEqual(PreviewObstacle.None, CharacterPreview.FindObstacle(turned));
            var driver = Track(ScriptableObject.CreateInstance<AnimationModeDriver>());
            AnimationMode.StartAnimationMode(driver);
            try
            {
                Assert.AreEqual(PreviewObstacle.OtherPreview, CharacterPreview.FindObstacle(_head.root));
                Assert.AreEqual(PreviewObstacle.NothingToPreview, CharacterPreview.FindObstacle(New("Empty")));
                Assert.IsTrue(CharacterPreview.CanShow(_head.root));
            }
            finally
            {
                AnimationMode.StopAnimationMode(driver);
            }
            // Its own preview is no obstacle, as another object can take it over.
            Show();
            Assert.AreEqual(PreviewObstacle.None, CharacterPreview.FindObstacle(_head.root));
            Assert.AreEqual(PreviewObstacle.None, CharacterPreview.FindObstacle(turned));
        }

        [Test]
        public void EveryObstacleHasItsWords()
        {
            foreach (PreviewObstacle obstacle in Enum.GetValues(typeof(PreviewObstacle)))
            {
                bool isSaid = obstacle != PreviewObstacle.None && obstacle != PreviewObstacle.NoObject;
                Assert.AreEqual(isSaid, UiText.Name(obstacle) != "", obstacle.ToString());
                Assert.AreEqual(isSaid, UiText.Tooltip(obstacle) != "", obstacle.ToString());
            }
        }

        // Such as a tool that is open. Keeping it twice is the same as once.
        [Test]
        public void SelectingSomethingElseDoesNotStopAPreviewThatIsKept()
        {
            Show();
            var nothing = new GameObject[0];
            Assert.IsFalse(Preview.StaysWith(nothing));
            Assert.IsTrue(Preview.StaysWith(new[] { _hair[1].gameObject }));
            var keeper = new object();
            Preview.Keep(keeper);
            Preview.Keep(keeper);
            try
            {
                Assert.IsTrue(Preview.StaysWith(nothing));
                // Only its own, as calling the test runner from here would end all tests.
                foreach (Delegate changed in Selection.selectionChanged.GetInvocationList().Where(callback => callback.Target is CharacterPreview))
                    changed.DynamicInvoke();
                Assert.IsTrue(Preview.IsOn);
            }
            finally
            {
                Preview.Release(keeper);
            }
            Assert.IsFalse(Preview.IsKept);
            Assert.IsFalse(Preview.StaysWith(nothing));
        }

        // So that whoever started one can tell whether it is still that one.
        [Test]
        public void EveryPreviewHasItsOwnSession()
        {
            int before = Preview.Session;
            Preview.Show(_head.root);
            int first = Preview.Session;
            Preview.Show(_head.root);
            Assert.AreNotEqual(before, first);
            Assert.AreNotEqual(first, Preview.Session);
        }

        [Test]
        public void NothingListensWhileItIsOff()
        {
            Show();
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1 }, Listeners());
            Preview.Stop();
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 0 }, Listeners());
        }

        // Not those of StrayPoses, which wait for undo after a character was deleted.
        private static int[] Listeners() =>
            new Delegate[] { EditorApplication.update, Undo.postprocessModifications, Undo.undoRedoPerformed, Selection.selectionChanged }
                .Select(callbacks => callbacks == null ? 0 : callbacks.GetInvocationList().Count(callback => callback.Target is CharacterPreview)).ToArray();

        private static Quaternion Turned(float x, float y, float z) => quaternion.Euler(math.radians(new float3(x, y, z)));

        private void Show()
        {
            Preview.Show(_head.root);
            PlayFrames(20);
            Assert.IsTrue(Preview.IsOn);
            AssertMoved();
        }

        private static void PlayFrames(int count)
        {
            for (int i = 0; i < count; i++) Preview.Advance(kFrame);
        }

        // On the character, but always shown at another object.
        private Transform NewHat()
        {
            Transform hat = New("Hat", _head.root);
            hat.localPosition = new Vector3(0.3f, 0.2f, 0.1f);
            Transform source = New("Source");
            source.localPosition = new Vector3(1f, 2f, 3f);
            hat.gameObject.AddComponent<YaspPositionConstraint>().Sources.Add(new ConstraintSource(source));
            return hat;
        }

        private void SwitchOff(bool wholeObject)
        {
            if (wholeObject) _hair[0].gameObject.SetActive(false);
            else _chain.enabled = false;
        }

        // Something that can be undone, from before the preview.
        private void MoveBody()
        {
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(_head.root, "Move");
            _head.root.localPosition = Vector3.one;
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
        }

        private void AssertMoved()
        {
            float distance = math.distance(_original[0].Rotation.value, PreviewPoses.Read(_hair[0]).Rotation.value);
            Assert.Greater(distance, 1e-3f, "Nothing moves.");
        }

        // Bit by bit, as anything else would be a change.
        private void AssertOriginal(System.Collections.Generic.IEnumerable<Transform> bones)
        {
            int i = 0;
            foreach (Transform bone in bones)
            {
                Assert.AreEqual(_original[i], PreviewPoses.Read(bone), $"{bone.name} isn't in its original pose.");
                i++;
            }
        }
    }
}
