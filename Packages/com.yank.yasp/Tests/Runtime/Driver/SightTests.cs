using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace YanK.Yasp.Tests.Driver
{
    // On a camera. After Unity has found out what that sees, before it draws. Not with a Render Pipeline Asset.
    public sealed class CameraScript : MonoBehaviour
    {
        public Action WhenDrawn;

        private void OnPreRender() => WhenDrawn?.Invoke();
    }

    // Pause When Invisible with what Unity really draws, where PauseTests say themselves what is seen. Needs a screen, so it is skipped
    // in batch mode. The character swings on a layer that the Scene views of the Editor leave out, unless a test opens one. Every frame
    // is 1/60 s long, and Unity says what it drew in the frame before.
    [NoAutoStaticsCleanup]
    public class SightTests : DriverFixture
    {
        private const int kLayer = 31;
        private static readonly Vector3 kCameraPlace = new Vector3(0f, 2.5f, -6f);
        private static readonly Quaternion kAtCharacter = Quaternion.LookRotation(new Vector3(0f, -0.5f, 6f));
        private static readonly Quaternion kAway = Quaternion.LookRotation(Vector3.back);

        // The Editor fills these in, as this assembly is also for players. Hide leaves a layer out of the Scene views, and returns what
        // shows it again. Open makes a Scene view that looks at a place and draws in every frame, and returns what closes it. The Editor
        // sets them when it loads scripts, so Play Mode keeps them.
        public static Func<int, Action> HideFromSceneViews;
        public static Func<Vector3, Action> OpenSceneView;

        private readonly List<PlayableGraph> _graphs = new List<PlayableGraph>();
        private Action _showAgain;
        private Action _drawn;
        private Character _character;
        private Renderer _box;
        private Camera _camera;
        private int _frame;

        // Unity runs the driver of the test before once more in the frame where it stopped, and it takes YASP out of the player loop then,
        // also the new driver. Only tests see this, as they replace the driver. Here it would be seen: the new driver would skip a frame
        // and warn before the camera draws. So the new driver starts a frame later.
        [UnitySetUp]
        public IEnumerator WaitForTheDriverBefore()
        {
            yield return null;
        }

        [SetUp]
        public void NewCharacterAndCamera()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            if (!Compat.HasBuiltInRenderPipeline && GraphicsSettings.currentRenderPipeline == null)
                Assert.Ignore("Needs a Render Pipeline Asset: without one, cameras of Unity 7 draw nothing.");
            _showAgain = HideFromSceneViews?.Invoke(kLayer);
            Time.captureFramerate = 60;
            _frame = 0;
            _character = NewSwinging("Character", out _box);
            _camera = new GameObject("Camera").AddComponent<Camera>();
            Track(_camera.gameObject);
            _camera.transform.SetPositionAndRotation(kCameraPlace, kAtCharacter);
            _camera.gameObject.AddComponent<CameraScript>().WhenDrawn = () => _drawn?.Invoke();
            RenderPipelineManager.endCameraRendering += WhenDrawn;
        }

        [TearDown]
        public void ShowLayerAgain()
        {
            _showAgain?.Invoke();
            _showAgain = null;
            RenderPipelineManager.endCameraRendering -= WhenDrawn;
            _drawn = null;
            foreach (PlayableGraph graph in _graphs)
                if (graph.IsValid()) graph.Destroy();
            _graphs.Clear();
        }

        // The same with a Render Pipeline Asset.
        private void WhenDrawn(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera) _drawn?.Invoke();
        }

        [UnityTest]
        public IEnumerator TurningTheCameraAwayStopsItAndTurningItBackGoesOn()
        {
            var moved = new List<bool>();
            yield return Swing(10, moved);
            yield return Swing(60, moved);
            Assert.IsTrue(_box.isVisible, "The camera doesn't draw.");
            CollectionAssert.DoesNotContain(moved, false, "It stopped while it was seen.");

            _camera.transform.rotation = kAway;
            yield return Swing(60, moved);
            Assert.IsFalse(_box.isVisible);
            Assert.That(Stopped(moved), Is.InRange(29, 33));

            _camera.transform.rotation = kAtCharacter;
            yield return Swing(20, moved);
            Assert.That(WentOn(moved), Is.InRange(0, 2));
        }

        // A camera that sees only the shadow of the character sees the character, until the light casts no shadows.
        [UnityTest]
        public IEnumerator ShadowsCount()
        {
            var sun = Track(new GameObject("Sun")).AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Hard;
            sun.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
            Transform floor = OnLayer(GameObject.CreatePrimitive(PrimitiveType.Plane)).transform;
            floor.localScale = new Vector3(3f, 1f, 3f);
            // Straight down on the floor between 4.7 and 6.3 m in front of the box. Its shadow falls from 3.6 to 7.4 m.
            _camera.transform.SetPositionAndRotation(new Vector3(0f, 3f, 5.5f), Quaternion.Euler(90f, 0f, 0f));
            _camera.fieldOfView = 30f;

            var moved = new List<bool>();
            yield return Swing(10, moved);
            yield return Swing(60, moved);
            Assert.IsTrue(_box.isVisible, "The shadow isn't drawn.");
            CollectionAssert.DoesNotContain(moved, false, "It stopped while its shadow was seen.");

            sun.shadows = LightShadows.None;
            yield return Swing(60, moved);
            Assert.That(Stopped(moved), Is.InRange(29, 33));
        }

        // Those of the Editor too.
        [UnityTest]
        public IEnumerator SceneViewsCount()
        {
            if (OpenSceneView == null) Assert.Ignore("Only in the Editor.");
            _camera.transform.rotation = kAway;
            var moved = new List<bool>();
            yield return Swing(60, moved);
            Stopped(moved);

            _showAgain?.Invoke();
            _showAgain = null;
            Action close = OpenSceneView(_box.transform.position);
            try
            {
                yield return Swing(30, moved);
                Assert.IsTrue(_box.isVisible, "The Scene view doesn't draw.");
                Assert.That(WentOn(moved), Is.InRange(0, 5));
            }
            finally
            {
                close();
                // The window of the Editor can have a Scene view of its own, which sees the character now too.
                _showAgain = HideFromSceneViews?.Invoke(kLayer);
            }
            yield return Swing(60, moved);
            Assert.That(Stopped(moved), Is.InRange(29, 36));
        }

        // Four characters with the same animation of their second hair: one that is skipped while nobody sees it, unless it is Always
        // Animate, one that only pauses, because it can be grabbed, one without a chain, and one whose chain never stops. Null: the old
        // component, Based On Renderers. The first two look the same in every frame that the camera draws. In the first one that sees them
        // again, Unity puts culled animation on the bones after the simulation, while it looks for what the camera sees. So no chain shows
        // its swing there.
        [UnityTest]
        public IEnumerator SkippedCharactersLookLikePausedOnes([Values(null, AnimatorCullingMode.AlwaysAnimate, AnimatorCullingMode.CullUpdateTransforms,
            AnimatorCullingMode.CullCompletely)] AnimatorCullingMode? mode)
        {
            const int kHidden = 20, kChecked = 70, kSeen = 80, kEnd = 100;
            bool isCulled = mode != AnimatorCullingMode.AlwaysAnimate;
            // That one has been there for longer.
            _character.Body.gameObject.SetActive(false);
            Character[] characters =
            {
                NewSwinging("Skipped", out Renderer box), NewSwinging("Paused", out _), NewSwinging("Without a chain", out _), NewSwinging("Never stops", out _)
            };
            characters[1].Chain.CanBeGrabbed = true;
            characters[3].Chain.PauseWhenInvisible = false;
            for (int i = 0; i < 4; i++)
            {
                characters[i].Chain.BonesAreAnimated = true;
                Animate(characters[i].Body, mode);
            }
            UnityEngine.Object.DestroyImmediate(characters[2].Chain);

            // The simulation only knows where the head of a character is that isn't skipped.
            var isSkipped = new bool[2];
            YaspSimulation.AfterSimulate += () =>
            {
                for (int i = 0; i < 2 && _frame == kChecked; i++)
                {
                    Vector3 known = Sim(characters[i].Chain).GetOutputWorld(Node(characters[i].Chain, characters[i].Head)).Position;
                    isSkipped[i] = (known - characters[i].Head.position).magnitude > 0.01f;
                }
            };

            // Of each character in each frame.
            var drawn = new Quaternion[kEnd][][];
            _drawn = () => drawn[_frame] = Array.ConvertAll(characters, Shape);
            for (; _frame < kEnd; _frame++)
            {
                if (_frame == kHidden) _camera.transform.rotation = kAway;
                if (_frame == kSeen) _camera.transform.rotation = kAtCharacter;
                for (int i = 0; i < 4; i++) characters[i].Body.localPosition = new Vector3(1.5f * i - 2.25f + 0.3f * math.sin(0.3f * _frame), 0f, 0f);
                yield return null;
                Assert.IsNotNull(drawn[_frame], $"The camera didn't draw frame {_frame}.");
                Assert.AreEqual(_frame < kHidden || _frame >= kSeen, box.isVisible, $"Frame {_frame}");
            }
            CollectionAssert.AreEqual(new[] { isCulled, false }, isSkipped);

            for (int frame = 0; frame < kEnd; frame++)
                for (int i = 0; i < 3; i++) AssertSame(drawn[frame][1][i], drawn[frame][0][i], $"Frame {frame}, hair {i}");
            for (int frame = kHidden + 2; frame < kSeen; frame++)
                Assert.AreEqual(isCulled, drawn[frame][2][1].Equals(drawn[frame - 1][2][1]), $"The Animator leaves the bones alone, frame {frame}");
            Quaternion[] paused = drawn[kSeen - 1][0], first = drawn[kSeen][0];
            Assert.Greater(Quaternion.Angle(paused[1], drawn[kSeen][2][1]), 1f, "The animation has another pose.");
            AssertSame(isCulled ? drawn[kSeen][2][1] : paused[1], first[1], "Animated, first frame:");
            AssertSame(paused[0], first[0], "Not animated, first frame:");
            AssertSame(paused[2], first[2], "Not animated, first frame:");
            Assert.AreEqual(isCulled, Quaternion.Angle(drawn[kSeen][2][1], drawn[kSeen][3][1]) < 0.1f, "Also with a chain that never stops");
        }

        // Turns the second hair by 30 degrees and moves the head by 0.3 m each second. Null: see above.
        private void Animate(Transform body, AnimatorCullingMode? mode)
        {
            var clip = Track(new AnimationClip { legacy = mode == null });
            foreach (string axis in new[] { "x", "y", "z" })
            {
                float height = axis == "y" ? 1.5f : 0f;
                clip.SetCurve("Head", typeof(Transform), "localPosition." + axis, AnimationCurve.Linear(0f, height, 10f, height + (axis == "x" ? 3f : 0f)));
                clip.SetCurve("Head/Hair 1/Hair 2", typeof(Transform), "localEulerAngles." + axis, AnimationCurve.Linear(0f, 0f, 10f, axis == "z" ? 300f : 0f));
            }
            if (mode == null)
            {
                var animation = body.gameObject.AddComponent<Animation>();
                animation.cullingType = AnimationCullingType.BasedOnRenderers;
                animation.AddClip(clip, "Turn");
                animation.Play("Turn");
                return;
            }
            var animator = body.gameObject.AddComponent<Animator>();
            animator.cullingMode = mode.Value;
            AnimationPlayableUtilities.PlayClip(animator, clip, out PlayableGraph graph);
            _graphs.Add(graph);
        }

        private Character NewSwinging(string name, out Renderer renderer)
        {
            Character character = NewCharacter(name);
            character.Head.localRotation = quaternion.RotateZ(1.4f);
            character.Chain.Gravity = 0.5f;
            character.Chain.Sway = 0.6f;
            character.Chain.PauseWhenInvisible = true;
            // Up in the air, so that it isn't in the way of its own shadow.
            GameObject box = OnLayer(GameObject.CreatePrimitive(PrimitiveType.Cube));
            box.transform.SetParent(character.Body, false);
            box.transform.localPosition = new Vector3(0f, 2f, 0f);
            renderer = box.GetComponent<Renderer>();
            return character;
        }

        // Says for every frame whether the hair moved.
        private IEnumerator Swing(int frames, List<bool> moved)
        {
            moved.Clear();
            for (int i = 0; i < frames; i++)
            {
                Quaternion[] before = Shape();
                _character.Body.localPosition = new Vector3(math.sin(0.2f * _frame++), 0f, 0f);
                yield return null;
                Quaternion[] after = Shape();
                moved.Add(!(before[0].Equals(after[0]) && before[1].Equals(after[1]) && before[2].Equals(after[2])));
            }
        }

        // The first frame where the hair stood still. It doesn't move after that.
        private static int Stopped(List<bool> moved)
        {
            int first = moved.IndexOf(false);
            Assert.GreaterOrEqual(first, 0, "It didn't stop.");
            CollectionAssert.DoesNotContain(moved.GetRange(first, moved.Count - first), true, $"It moved again after frame {first}.");
            return first;
        }

        // The first frame where the hair moved. It doesn't stop after that.
        private static int WentOn(List<bool> moved)
        {
            int first = moved.IndexOf(true);
            Assert.GreaterOrEqual(first, 0, "It didn't go on.");
            CollectionAssert.DoesNotContain(moved.GetRange(first, moved.Count - first), false, $"It stopped again after frame {first}.");
            return first;
        }

        private Quaternion[] Shape() => Shape(_character);

        private static Quaternion[] Shape(Character character) =>
            new[] { character.Hair[0].localRotation, character.Hair[1].localRotation, character.Hair[2].localRotation };

        private GameObject OnLayer(GameObject obj)
        {
            Track(obj).layer = kLayer;
            return obj;
        }
    }
}
