using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Editor.Tests.Components;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Edit YASP and Grab YASP Chain in a Scene view that looks along Z, with the mouse. Needs a screen, so it is skipped in batch mode.
    public class SceneToolTests : SceneFixture
    {
        private const int kMaxFrames = 120;

        private SceneView _scene;
        private Object[] _selection;
        private bool _syncSelection, _autoPreview, _grabAll;
        private EditKinds _kinds;
        private DragTarget _dragTarget;
        private SceneDisplay _display;
        private int _repaints;
        private Vector2 _mouseOffset;

        private YaspChain _chain;
        private YaspCollider _collider;

        [SetUp]
        public void Remember()
        {
            _selection = Selection.objects;
            _syncSelection = ToolOptions.SyncSelection;
            _autoPreview = ToolOptions.AutoPreview;
            _grabAll = ToolOptions.GrabAll;
            _kinds = ToolOptions.EditKinds;
            _dragTarget = ToolOptions.DragTarget;
            _display = UserOptions.SceneDisplay;
            ToolOptions.EditKinds = EditKinds.All;
            SceneView.duringSceneGui += CountRepaints;

            // Hair that hangs down on the left, and a collider on the right.
            Transform character = New("Character");
            Transform[] hair = NewLine(character, "Hair 1", "Hair 2", "Hair 3");
            hair[0].localPosition = new Vector3(-0.5f, 0.5f, 0f);
            foreach (Transform bone in hair.Skip(1)) bone.localPosition = new Vector3(0f, -0.4f, 0f);
            _chain = hair[0].gameObject.AddComponent<YaspChain>();
            _chain.Radius = 0.1f;
            _chain.CanBeGrabbed = true;
            _collider = New("Head", character).gameObject.AddComponent<YaspCollider>();
            _collider.transform.localPosition = new Vector3(0.6f, 0f, 0f);
        }

        [TearDown]
        public void PutBack()
        {
            SceneView.duringSceneGui -= CountRepaints;
            ToolManager.RestorePreviousPersistentTool();
            ToolPreview.Stop();
            CharacterPreview.instance.Stop();
            Selection.objects = _selection;
            ToolOptions.SyncSelection = _syncSelection;
            ToolOptions.AutoPreview = _autoPreview;
            ToolOptions.GrabAll = _grabAll;
            ToolOptions.EditKinds = _kinds;
            ToolOptions.DragTarget = _dragTarget;
            UserOptions.SceneDisplay = _display;
            if (_scene != null) _scene.Close();
        }

        // With Sync Selection, its object is selected too.
        [UnityTest]
        public IEnumerator ClickingADotPicksItsComponent([Values] bool syncSelection)
        {
            ToolOptions.SyncSelection = syncSelection;
            yield return Open(_chain.gameObject, typeof(EditTool));
            CollectionAssert.AreEqual(new YaspComponent[] { _chain }, EditTool.Picks.Current);
            yield return Click(_collider.transform.position);
            Assert.AreEqual(_collider, EditTool.Picks.Picked);
            Assert.AreEqual(syncSelection ? _collider.gameObject : _chain.gameObject, Selection.activeGameObject);
            yield return Repaint();
            CollectionAssert.AreEqual(new YaspComponent[] { _collider }, EditTool.Picks.Current);
        }

        [UnityTest]
        public IEnumerator ClickingNothingKeepsTheSelection([Values(typeof(EditTool), typeof(GrabTool))] Type tool)
        {
            yield return Open(_chain.gameObject, tool);
            yield return Click(new Vector3(0f, -1.2f, 0f));
            Assert.AreEqual(_chain.gameObject, Selection.activeGameObject);
            if (tool == typeof(EditTool)) CollectionAssert.AreEqual(new YaspComponent[] { _chain }, EditTool.Picks.Current);
            else Assert.IsTrue(CharacterPreview.instance.IsOn);
        }

        // Without a character, a click is Unity's. Then there is one, and a click beside it keeps the selection.
        [UnityTest]
        public IEnumerator ClickingACharacterSelectsItWhenThereIsNone([Values(typeof(EditTool), typeof(GrabTool))] Type tool)
        {
            ToolOptions.AutoPreview = true;
            Transform character = _chain.transform.root;
            GameObject body = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            body.transform.SetParent(character, false);
            body.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            body.transform.localScale = Vector3.one * 0.3f;
            yield return Open(null, tool);
            yield return Click(body.transform.position);
            Assert.AreEqual(body, Selection.activeGameObject);
            yield return Repaint();
            if (tool == typeof(EditTool)) Assert.AreEqual(character, EditTool.Picks.Character);
            else Assert.AreEqual(character, CharacterPreview.instance.Root);
            yield return Click(new Vector3(0f, -1.2f, 0f));
            Assert.AreEqual(body, Selection.activeGameObject);
        }

        // All Chains, without changing the chain. Off at first.
        [UnityTest]
        public IEnumerator AllChainsPullsTheOthersToo()
        {
            ToolOptions.AutoPreview = true;
            ToolOptions.GrabAll = false;
            _chain.CanBeGrabbed = false;
            yield return Open(_chain.gameObject, typeof(GrabTool));
            int changes = EditorUtility.GetDirtyCount(_chain);
            Hands hands = CharacterPreview.instance.Hands;
            Assert.IsFalse(hands.HasGrabbable());
            ToolOptions.GrabAll = true;
            yield return Repaint();
            Assert.IsTrue(hands.HasGrabbable());
            ToolOptions.GrabAll = false;
            yield return Repaint();
            Assert.IsFalse(hands.HasGrabbable());
            Assert.IsFalse(_chain.CanBeGrabbed);
            Assert.AreEqual(changes, EditorUtility.GetDirtyCount(_chain));
        }

        [UnityTest]
        public IEnumerator FiltersHideDots()
        {
            yield return Open(_chain.gameObject, typeof(EditTool));
            ToolOptions.EditKinds = EditKinds.Chains;
            yield return Repaint();
            yield return Click(_collider.transform.position);
            Assert.IsNull(EditTool.Picks.Picked);
            Assert.AreEqual(_chain.gameObject, Selection.activeGameObject);
        }

        // The first bone, whose radius dot is on its right. With This bone, the other joints keep their radius. Armatures often have a scale
        // of 100, and everything looks the same then.
        [UnityTest]
        public IEnumerator DraggingTheRadiusChangesWhatTheOptionSays([Values] bool thisBone, [Values(1f, 100f)] float scale)
        {
            Transform character = _chain.transform.root;
            foreach (Transform part in character.GetComponentsInChildren<Transform>().Where(part => part != character)) part.localPosition /= scale;
            character.localScale = new Vector3(scale, scale, scale);
            float radius = 0.1f / scale;
            _chain.Radius = radius;
            ToolOptions.DragTarget = thisBone ? DragTarget.ThisBone : DragTarget.Value;
            yield return Open(_chain.gameObject, typeof(EditTool));
            Vector3 joint = _chain.transform.position;
            float gap = 0f;
            void Find(SceneView scene)
            {
                if (scene == _scene && Event.current.type == EventType.Repaint) gap = HandleUtility.GetHandleSize(joint) * 0.12f;
            }
            SceneView.duringSceneGui += Find;
            yield return Repaint();
            SceneView.duringSceneGui -= Find;
            yield return Drag(joint + Vector3.right * (0.1f + gap), Vector3.right);
            Assert.AreEqual(thisBone, _chain.Radius.UseCurve);
            Assert.Greater(_chain.Radius.Evaluate(0f) * scale, 0.12f);
            Assert.AreEqual(thisBone ? radius : _chain.Radius.Evaluate(0f), _chain.Radius.Evaluate(1f), 1e-4f * radius);
            Undo.PerformUndo();
            Assert.IsFalse(_chain.Radius.UseCurve);
            Assert.AreEqual(radius, _chain.Radius.Value);
        }

        private IEnumerator Open(GameObject selected, Type tool)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            _scene = EditorWindow.CreateWindow<SceneView>();
            _scene.position = new Rect(60f, 60f, 900f, 650f);
            _scene.in2DMode = false;
            _scene.drawGizmos = true;
            _scene.LookAt(Vector3.zero, Quaternion.identity, 2f, false, true);
            _scene.Focus();
            UserOptions.SceneDisplay = SceneDisplay.Selected;
            Selection.activeGameObject = selected;
            yield return null;
            ToolManager.SetActiveTool(tool);
            yield return Repaint();
            Assert.AreEqual(tool, ToolManager.activeToolType);
            yield return FindMouseOffset();
        }

        private IEnumerator Click(Vector3 place)
        {
            Vector2 at = Vector2.zero;
            yield return Find(place, point => at = point);
            yield return Send(EventType.MouseMove, at, Vector2.zero);
            yield return Send(EventType.MouseDown, at, Vector2.zero);
            yield return Send(EventType.MouseUp, at, Vector2.zero);
        }

        private IEnumerator Drag(Vector3 place, Vector3 way)
        {
            Vector2 from = Vector2.zero, to = Vector2.zero;
            yield return Find(place, point => from = point);
            yield return Find(place + way * 0.1f, point => to = point);
            Vector2 step = (to - from).normalized * 8f;
            yield return Send(EventType.MouseMove, from, Vector2.zero);
            yield return Send(EventType.MouseDown, from, Vector2.zero);
            for (int i = 1; i <= 5; i++) yield return Send(EventType.MouseDrag, from + step * i, step);
            yield return Send(EventType.MouseUp, from + step * 5f, Vector2.zero);
        }

        // Where the mouse has to be for a place in the world.
        private IEnumerator Find(Vector3 place, Action<Vector2> found)
        {
            void See(SceneView scene)
            {
                if (scene == _scene && Event.current.type == EventType.Repaint) found(HandleUtility.WorldToGUIPoint(place) + _mouseOffset);
            }
            SceneView.duringSceneGui += See;
            yield return Repaint();
            SceneView.duringSceneGui -= See;
        }

        // What to add to a point that the handles see, to send the mouse there.
        private IEnumerator FindMouseOffset()
        {
            Vector2 probe = new Vector2(100f, 100f), seen = new Vector2(float.NaN, float.NaN);
            void See(SceneView scene)
            {
                if (scene == _scene && Event.current.type == EventType.MouseMove) seen = Event.current.mousePosition;
            }
            SceneView.duringSceneGui += See;
            yield return Send(EventType.MouseMove, probe, Vector2.zero);
            SceneView.duringSceneGui -= See;
            Assert.IsFalse(float.IsNaN(seen.x), "The Scene view doesn't get the mouse.");
            _mouseOffset = probe - seen;
        }

        private IEnumerator Repaint()
        {
            int wanted = _repaints + 2;
            for (int i = 0; i < kMaxFrames && _repaints < wanted; i++)
            {
                _scene.Repaint();
                yield return null;
            }
            Assert.GreaterOrEqual(_repaints, wanted, "The Scene view doesn't repaint.");
        }

        private IEnumerator Send(EventType type, Vector2 place, Vector2 delta)
        {
            _scene.SendEvent(new Event { type = type, mousePosition = place, delta = delta, button = 0, clickCount = 1 });
            yield return Repaint();
        }

        private void CountRepaints(SceneView scene)
        {
            if (scene == _scene && Event.current.type == EventType.Repaint) _repaints++;
        }
    }
}
