using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Overlays;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using YanK.Yasp.Editor.Tests.Components;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Opens a Scene view, saves pictures of every gizmo and handle to TestResults, next to the data set, and drags some of them.
    // Needs a screen, so it is skipped in batch mode.
    public class SceneLookTests : SceneFixture
    {
        private const int kMaxFrames = 120;

        private static readonly string[] kCases =
        {
            "Chain with global colliders",
            "Chain", "Chain limits", "Chain switched off", "Colliders", "Constraints", "Character", "Many bones",
            "Chain tool", "Chain tool tip", "Chain tool polar", "Sphere tool", "Capsule tool", "Plane tool", "Parent tool", "Position tool",
            "Rotation tool", "Scale tool", "Aim tool", "Look at tool",
            "Wind", "Wind everywhere", "Wind switched off", "Grab tool", "Grab tool nothing to grab",
            "Wind toward the camera", "Wind away from the camera", "Wind with move tool", "Winds all around", "Grabber", "Grabber switched off",
            "Grabbers with all"
        };

        private SceneView _scene;
        private SceneDisplay _display;
        private PivotRotation _pivotRotation;
        private Object[] _selection;
        private EditKinds _kinds;
        private bool _autoPreview, _grabAll;
        private int _repaints;
        private Vector2 _mouseOffset;
        private Action _putOverlayBack;
        private Scene _stage;
        private IDisposable _showing;

        [SetUp]
        public void Remember()
        {
            _display = UserOptions.SceneDisplay;
            _pivotRotation = Tools.pivotRotation;
            _selection = Selection.objects;
            _kinds = ToolOptions.EditKinds;
            _autoPreview = ToolOptions.AutoPreview;
            _grabAll = ToolOptions.GrabAll;
            ToolOptions.EditKinds = EditKinds.All;
            ToolOptions.AutoPreview = true;
            ToolOptions.GrabAll = false;
            SceneView.duringSceneGui += CountRepaints;
        }

        [TearDown]
        public void CloseScene()
        {
            SceneView.duringSceneGui -= CountRepaints;
            CharacterPreview.instance.Stop();
            ToolManager.RestorePreviousPersistentTool();
            Selection.objects = _selection;
            UserOptions.SceneDisplay = _display;
            ToolOptions.EditKinds = _kinds;
            ToolOptions.AutoPreview = _autoPreview;
            ToolOptions.GrabAll = _grabAll;
            Tools.pivotRotation = _pivotRotation;
            _putOverlayBack?.Invoke();
            _putOverlayBack = null;
            _showing?.Dispose();
            _showing = null;
            if (_stage.IsValid())
            {
                DestroyObjects();
                EditorSceneManager.ClosePreviewScene(_stage);
            }
            if (_scene != null) _scene.Close();
        }

        [UnityTest]
        public IEnumerator Looks([ValueSource(nameof(kCases))] string name, [Values(0.12f, 0.9f)] float background)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(background);
            UserOptions.SceneDisplay = name == "Character" || name == "Grabbers with all" ? SceneDisplay.All : SceneDisplay.Selected;
            Component[] selected = Create(name);
            Type tool = ToolFor(name);
            yield return Select(selected, tool);
            // Where the arrow of a wind is on top of the one of the Move tool.
            if (name == "Wind with move tool")
            {
                Tools.current = Tool.Move;
                Tools.pivotRotation = PivotRotation.Local;
            }
            yield return Repaint();
            string picture = SavePicture($"{name} {(background < 0.5f ? "dark" : "light")}.png");
            if (tool != null) Assert.AreEqual(tool, ToolManager.activeToolType);
            if (tool != typeof(GrabTool)) yield break;
            AssertNoOverlayCoversTheNote();
            AssertNoteCanBeRead(picture, InPicture(GrabTool.NotePlace));
        }

        [UnityTest]
        public IEnumerator DraggingADotChangesTheRadiusOfThatCollider()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.3f);
            UserOptions.SceneDisplay = SceneDisplay.Selected;
            YaspCollider left = Collider(ColliderShape.Sphere, new Vector3(-0.7f, 0f, 0f)), right = Collider(ColliderShape.Sphere, new Vector3(0.7f, 0f, 0f));
            // Edit YASP works on the character of the selection.
            Transform character = New("Character");
            left.transform.SetParent(character, true);
            right.transform.SetParent(character, true);
            yield return Select(new Component[] { left, right }, typeof(EditTool));
            yield return Repaint();

            // The dot is a bit further out than the radius.
            float before = left.Radius;
            yield return Drag((camera, size) => (left.transform.position - camera.up * (left.Radius + size * 0.12f), -camera.up), left.transform.position);
            Assert.Greater(left.Radius, before);
            Assert.AreEqual(before, right.Radius);
            Undo.PerformUndo();
            Assert.AreEqual(before, left.Radius);
        }

        [UnityTest]
        public IEnumerator DraggingAnAxisChangesTheScaleOffset()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.3f);
            UserOptions.SceneDisplay = SceneDisplay.Selected;
            var constraint = Constraint<YaspScaleConstraint>(Vector3.zero);
            yield return Select(new Component[] { constraint }, typeof(EditTool));
            yield return Repaint();
            yield return Drag((camera, size) => (Vector3.right * (size * 0.7f), Vector3.right), Vector3.zero);
            Assert.Greater(constraint.ScaleOffset.x, 1.1f);
            Assert.AreEqual(1f, constraint.ScaleOffset.y);
            Assert.AreEqual(1f, constraint.ScaleOffset.z);
            Undo.PerformUndo();
            Assert.AreEqual(Vector3.one, constraint.ScaleOffset);
        }

        [UnityTest]
        public IEnumerator DraggingARingChangesTheRotationOffset()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.3f);
            UserOptions.SceneDisplay = SceneDisplay.Selected;
            // The sources aren't turned, so the ring around X is in the plane of Y and Z.
            var constraint = Constraint<YaspRotationConstraint>(Vector3.zero);
            yield return Select(new Component[] { constraint }, typeof(EditTool));
            yield return Repaint();
            // Halfway between its top and the point that is closest to the camera, so that no other ring is near.
            yield return Drag((camera, size) => (new Vector3(0f, 1f, -1f).normalized * size, new Vector3(0f, 1f, 1f)), Vector3.zero);
            Assert.Greater(Mathf.Abs(constraint.RotationOffsetDegrees.x), 5f);
            Assert.AreEqual(0f, constraint.RotationOffsetDegrees.y);
            Assert.AreEqual(0f, constraint.RotationOffsetDegrees.z);
            Undo.PerformUndo();
            Assert.AreEqual(Vector3.zero, constraint.RotationOffsetDegrees);
        }

        // Another tool shows the character somewhere else: everything is there then, and nothing where the character itself is. The Scene view
        // repaints by itself when that starts and ends.
        [UnityTest]
        public IEnumerator LinesAreWhereAnotherToolShowsTheCharacter()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.12f);
            UserOptions.SceneDisplay = SceneDisplay.Selected;
            YaspChain chain = Chain(new Vector3(-0.8f, 0.5f, 0f), 4, 0.3f, LimitMode.None);
            Transform[] bones = chain.GetComponentsInChildren<Transform>();
            yield return Select(new Component[] { chain }, typeof(EditTool));
            yield return Repaint();
            Transform standIn = NewStandIn(chain.transform.root, out Func<Transform, Transform> find);
            standIn.position = new Vector3(1.6f, 0f, 0f);
            Rect[] places = new Rect[2];
            yield return FindOnScreen(bones.Select(bone => bone.position).ToArray(), points => places[0] = Around(points));
            yield return FindOnScreen(bones.Select(bone => find(bone).position).ToArray(), points => places[1] = Around(points));
            Assert.IsFalse(places[0].Overlaps(places[1]));

            string before = SavePicture("Chain before it is shown elsewhere.png");
            _showing = YaspSceneView.ShowAs(find);
            yield return WaitForRepaint();
            string elsewhere = SavePicture("Chain shown elsewhere.png");
            _showing.Dispose();
            yield return WaitForRepaint();
            string after = SavePicture("Chain after it was shown elsewhere.png");
            foreach ((string picture, int there, int empty) in new[] { (before, 0, 1), (elsewhere, 1, 0), (after, 0, 1) })
            {
                Assert.Greater(CountBonePixels(picture, InPicture(places[there])), 100, picture);
                Assert.AreEqual(0, CountBonePixels(picture, InPicture(places[empty])), picture);
            }
        }

        // The stand-in is turned and larger, so only numbers in its own space bring the handle to where the mouse is.
        [UnityTest]
        public IEnumerator DraggingWhereTheCharacterIsShownChangesTheOriginal([Values("position", "radius", "tip")] string handle)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.3f);
            UserOptions.SceneDisplay = SceneDisplay.Selected;
            Tools.pivotRotation = PivotRotation.Global;
            YaspChain chain = handle == "tip" ? Chain(Vector3.zero, 1, 0f, LimitMode.None) : null;
            YaspCollider collider = handle == "tip" ? null : Collider(ColliderShape.Sphere, Vector3.zero);
            if (collider != null) collider.transform.SetParent(New("Character"), true);
            else chain.Radius = 0f;
            Component component = collider != null ? (Component)collider : chain;
            Transform obj = component.transform;
            obj.root.position = new Vector3(-0.9f, 0f, 0f);
            Transform standIn = NewStandIn(obj.root, out Func<Transform, Transform> find);
            standIn.SetPositionAndRotation(new Vector3(0.5f, 0f, 0f), Quaternion.Euler(0f, 30f, 90f));
            standIn.localScale = Vector3.one * 1.5f;
            _showing = YaspSceneView.ShowAs(find);
            yield return Select(new[] { component }, typeof(EditTool));
            yield return Repaint();

            Vector3 up = _scene.camera.transform.up;
            Vector3 Handle() => collider == null ? find(obj).TransformPoint(chain.TipOffset)
                : find(obj).TransformPoint(collider.Position) - (handle == "radius" ? up * (collider.Radius * 1.5f) : Vector3.zero);
            Vector3 from = Handle(), place = obj.position, shown = find(obj).position;
            string values = EditorJsonUtility.ToJson(component);
            if (handle == "radius") yield return Drag((camera, size) => (from - up * (size * 0.12f), -up), shown);
            else yield return Drag((camera, size) => (from + Vector3.right * (size * 0.7f), Vector3.right), from);
            Vector3 to = Handle();
            SavePicture($"Dragged {handle} where it is shown.png");

            Assert.Less(Vector3.Angle(handle == "radius" ? -up : Vector3.right, to - from), 2f);
            Vector2[] screen = null;
            yield return FindOnScreen(new[] { from, to }, points => screen = points);
            Assert.AreEqual(40f, Vector2.Distance(screen[0], screen[1]), 4f);
            Assert.AreEqual(place, obj.position);
            Assert.AreEqual(shown, find(obj).position);
            Undo.PerformUndo();
            Assert.AreEqual(values, EditorJsonUtility.ToJson(component));
        }

        // Grab YASP Chain reaches as far from a bone as YASP Mouse Grabber does. A click further away selects as usual.
        [UnityTest]
        public IEnumerator GrabToolReachesAsFarAsTheMouseGrabber([Values(7f, 10f)] float points)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.3f);
            UserOptions.SceneDisplay = SceneDisplay.Selected;
            YaspChain chain = Chain(new Vector3(0f, 0.6f, 0f), 3, 0.6f, LimitMode.None);
            chain.Radius = 0f;
            chain.CanBeGrabbed = true;
            yield return Select(new Component[] { chain }, typeof(GrabTool));
            CharacterPreview.instance.Show(chain.transform.root);
            yield return Repaint();

            // Beside the middle of the first bone, square to it on the screen.
            Transform first = chain.transform, second = first.GetChild(0), tip = second.GetChild(0);
            Vector2 from = Vector2.zero;
            void Find(SceneView scene)
            {
                if (scene != _scene || Event.current.type != EventType.Repaint) return;
                Vector2 a = HandleUtility.WorldToGUIPoint(first.position), b = HandleUtility.WorldToGUIPoint(second.position);
                Vector2 along = (b - a).normalized;
                from = (a + b) * 0.5f + new Vector2(-along.y, along.x) * points;
            }
            SceneView.duringSceneGui += Find;
            yield return Repaint();
            SceneView.duringSceneGui -= Find;
            yield return FindMouseOffset();
            from += _mouseOffset;

            yield return Send(EventType.MouseMove, from, Vector2.zero);
            yield return Send(EventType.MouseDown, from, Vector2.zero);
            bool isNear = points < ScreenDrag.kReach;
            Assert.AreEqual(isNear, CharacterPreview.instance.Hands.IsGrabbed(chain));
            if (!isNear)
            {
                yield return Send(EventType.MouseUp, from, Vector2.zero);
                yield break;
            }

            Vector3 before = tip.position;
            for (int i = 1; i <= 5; i++) yield return Send(EventType.MouseDrag, from + new Vector2(i * 12f, 0f), new Vector2(12f, 0f));
            for (int i = 0; i < 30; i++) yield return null;
            yield return Repaint();
            SavePicture("Grab tool dragging.png");
            Assert.Greater(Vector3.Distance(before, tip.position), 0.05f);
            yield return Send(EventType.MouseUp, from + new Vector2(60f, 0f), Vector2.zero);
            Assert.IsFalse(CharacterPreview.instance.Hands.IsGrabbed(chain));
        }

        // The buttons of both tools between those of Unity, first with neither chosen and then with each of them. In the light theme of the
        // editor, the pictures end in "light".
        [UnityTest]
        public IEnumerator ToolIconsLook()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.3f);
            Assert.IsTrue(_scene.TryGetOverlay("unity-transform-toolbar", out Overlay tools), "The Scene view has no Tools overlay.");
            tools.displayed = true;
            foreach ((string name, Type tool) in new[] { ("none", null), ("edit", typeof(EditTool)), ("grab", typeof(GrabTool)) })
            {
                yield return Select(new Component[] { Chain(Vector3.zero, 3, 0.4f, LimitMode.None) }, tool);
                for (int i = 0; i < 10; i++) yield return null;
                yield return Repaint();
                SavePicture($"Tool icons {name}{(EditorGUIUtility.isProSkin ? "" : " light")}.png");
            }
        }

        // The options of both tools with their text, also in a vertical overlay, where Unity hides the text of toggles.
        [UnityTest]
        public IEnumerator ToolSettingsAreShown([Values(typeof(EditTool), typeof(GrabTool))] Type tool,
            [Values(Layout.Panel, Layout.HorizontalToolbar, Layout.VerticalToolbar)] Layout layout)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.3f);
            Assert.IsTrue(_scene.TryGetOverlay("Tool Settings", out Overlay settings), "The Scene view has no Tool Settings overlay.");
            Float(settings, layout);
            yield return Select(new Component[] { Chain(Vector3.zero, 3, 0.4f, LimitMode.None) }, tool);
            for (int i = 0; i < 10; i++) yield return null;
            yield return Repaint();
            SavePicture($"Tool settings {(tool == typeof(EditTool) ? "edit" : "grab")} {layout}.png");
            string[] wanted = tool == typeof(EditTool)
                ? new[] { UiText.Chains, UiText.Colliders, UiText.Constraints, UiText.SyncSelection, UiText.DragChanges, UiText.DragValue, UiText.DragThisBone }
                : new[] { UiText.AutoPreview, UiText.AllChains };
            VisualElement window = _scene.rootVisualElement.panel.visualTree;
            Rect toolbar = window.Q<TextToggle>().parent.worldBound;
            foreach (string text in wanted)
            {
                TextElement element = window.Query<TextElement>().Where(e => e.text == text && IsShown(e)).First();
                Assert.IsNotNull(element, text);
                // On one line, and not cut off.
                Vector2 size = element.MeasureTextSize(text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                Rect place = element.LocalToWorld(element.contentRect);
                Assert.GreaterOrEqual(place.width, size.x - 1f, text);
                Assert.Less(place.height, size.y * 1.9f, text);
                Assert.IsTrue(place.xMin >= toolbar.xMin - 1f && place.xMax <= toolbar.xMax + 1f, $"{text} at {place} isn't inside {toolbar}.");
            }
        }

        // Until the end of the test. Scene views that are opened later have their overlays where they were in this one.
        private void Float(Overlay overlay, Layout layout)
        {
            // Only Unity itself can set the layout and dock an overlay.
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo setLayout = typeof(Overlay).GetProperty("layout").GetSetMethod(true);
            bool floating = overlay.floating, displayed = overlay.displayed, collapsed = overlay.collapsed;
            Layout before = overlay.layout;
            Vector2 place = overlay.floatingPosition;
            Assert.IsTrue(_scene.TryGetOverlay("unity-grid-and-snap-toolbar", out Overlay next), "The Scene view has no Grid and Snap overlay.");
            _putOverlayBack = () =>
            {
                overlay.floatingPosition = place;
                setLayout.Invoke(overlay, new object[] { before });
                if (!floating) typeof(Overlay).GetMethod("DockBefore", all).Invoke(overlay, new object[] { next });
                overlay.collapsed = collapsed;
                overlay.displayed = displayed;
            };
            overlay.Undock();
            overlay.displayed = true;
            overlay.collapsed = false;
            overlay.floatingPosition = new Vector2(60f, 60f);
            setLayout.Invoke(overlay, new object[] { layout });
        }

        // GrabTool counts on this: Unity gives the mouse to the closest control only if it is at most about 5 points away.
        [UnityTest]
        public IEnumerator UnityGivesTheMouseToControlsUpToFivePointsAway([Values(4.5f, 5.5f)] float distance)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            OpenScene(0.3f);
            yield return Repaint();
            int downs = 0, taken = 0;
            void Control(SceneView scene)
            {
                if (scene != _scene) return;
                int id = GUIUtility.GetControlID(FocusType.Passive);
                Event current = Event.current;
                switch (current.GetTypeForControl(id))
                {
                    case EventType.Layout:
                        HandleUtility.AddControl(id, distance);
                        break;
                    case EventType.MouseDown:
                        downs++;
                        if (HandleUtility.nearestControl == id) taken++;
                        current.Use();
                        break;
                }
            }
            SceneView.duringSceneGui += Control;
            var place = new Vector2(300f, 300f);
            yield return Send(EventType.MouseMove, place, Vector2.zero);
            yield return Send(EventType.MouseDown, place, Vector2.zero);
            yield return Send(EventType.MouseUp, place, Vector2.zero);
            SceneView.duringSceneGui -= Control;
            Assert.AreEqual(1, downs);
            Assert.AreEqual(distance < 5f ? 1 : 0, taken);
        }

        // A copy without components, hidden and in a scene of its own, like those of tools with a stage. Find gets what stands in for an object.
        private Transform NewStandIn(Transform root, out Func<Transform, Transform> find)
        {
            GameObject copy = Track(Object.Instantiate(root.gameObject));
            foreach (YaspComponent component in copy.GetComponentsInChildren<YaspComponent>(true)) Object.DestroyImmediate(component);
            _stage = EditorSceneManager.NewPreviewScene();
            SceneManager.MoveGameObjectToScene(copy, _stage);
            Transform[] from = root.GetComponentsInChildren<Transform>(true), to = copy.GetComponentsInChildren<Transform>(true);
            var standIns = new Dictionary<Transform, Transform>();
            for (int i = 0; i < from.Length; i++)
            {
                to[i].gameObject.hideFlags = HideFlags.HideAndDontSave;
                standIns.Add(from[i], to[i]);
            }
            find = obj => standIns.TryGetValue(obj, out Transform standIn) ? standIn : null;
            return copy.transform;
        }

        // Where the handles see these places.
        private IEnumerator FindOnScreen(Vector3[] places, Action<Vector2[]> found)
        {
            void Find(SceneView scene)
            {
                if (scene == _scene && Event.current.type == EventType.Repaint) found(places.Select(place => HandleUtility.WorldToGUIPoint(place)).ToArray());
            }
            SceneView.duringSceneGui += Find;
            yield return Repaint();
            SceneView.duringSceneGui -= Find;
        }

        private static Rect Around(Vector2[] points) => Rect.MinMaxRect(
            points.Min(point => point.x) - 30f, points.Min(point => point.y) - 30f, points.Max(point => point.x) + 30f, points.Max(point => point.y) + 30f);

        // Without asking for it.
        private IEnumerator WaitForRepaint()
        {
            int before = _repaints;
            for (int i = 0; i < kMaxFrames && _repaints == before; i++) yield return null;
            Assert.Greater(_repaints, before, "The Scene view doesn't repaint by itself.");
            yield return null;
        }

        // Those in the colour of bones, in a place in points from the top left of the picture. Not its faded lines.
        private static int CountBonePixels(string picture, Rect place)
        {
            var texture = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(picture)));
                float scale = EditorGUIUtility.pixelsPerPoint;
                int count = 0;
                for (int y = Mathf.CeilToInt(place.yMin * scale); y < place.yMax * scale; y++)
                {
                    for (int x = Mathf.CeilToInt(place.xMin * scale); x < place.xMax * scale; x++)
                    {
                        Color color = texture.GetPixel(x, texture.height - 1 - y);
                        if (color.r < 0.5f && color.g > 0.5f && color.b > 0.75f) count++;
                    }
                }
                return count;
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        // Find gets the camera and the size of a handle at this place, and says where to start and in which direction to go.
        private IEnumerator Drag(Func<Transform, float, (Vector3 From, Vector3 Way)> find, Vector3 place)
        {
            Vector2 from = Vector2.zero, way = Vector2.zero;
            void Find(SceneView scene)
            {
                if (scene != _scene || Event.current.type != EventType.Repaint) return;
                (Vector3 start, Vector3 direction) = find(scene.camera.transform, HandleUtility.GetHandleSize(place));
                from = HandleUtility.WorldToGUIPoint(start);
                way = (HandleUtility.WorldToGUIPoint(start + direction * 0.1f) - from).normalized;
            }
            SceneView.duringSceneGui += Find;
            yield return Repaint();
            SceneView.duringSceneGui -= Find;
            yield return FindMouseOffset();
            from += _mouseOffset;

            yield return Send(EventType.MouseMove, from, Vector2.zero);
            yield return Send(EventType.MouseDown, from, Vector2.zero);
            for (int i = 1; i <= 5; i++) yield return Send(EventType.MouseDrag, from + way * (i * 8f), way * 8f);
            yield return Send(EventType.MouseUp, from + way * 40f, Vector2.zero);
        }

        // What to add to a point that the handles see, to send the mouse there.
        private IEnumerator FindMouseOffset()
        {
            // They start under the toolbar, but cameraViewport says 0 there.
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

        private void OpenScene(float background)
        {
            _scene = EditorWindow.CreateWindow<SceneView>();
            _scene.position = new Rect(60f, 60f, 900f, 650f);
            _scene.in2DMode = false;
            _scene.showGrid = false;
            _scene.drawGizmos = true;
            _scene.sceneLighting = false;
            _scene.sceneViewState.showSkybox = false;
            _scene.LookAt(Vector3.zero, Quaternion.Euler(12f, 20f, 0f), 1.6f, false, true);
            _scene.Focus();

            // Behind everything, so that the colour doesn't depend on the preferences.
            Transform wall = New("Background");
            wall.SetPositionAndRotation(Quaternion.Euler(12f, 20f, 0f) * Vector3.forward * 6f, Quaternion.Euler(12f, 20f, 0f));
            Mesh mesh = Track(new Mesh
            {
                vertices = new[] { new Vector3(-30f, -30f), new Vector3(-30f, 30f), new Vector3(30f, 30f), new Vector3(30f, -30f) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            });
            wall.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            Material material = Track(new Material(Shader.Find("Unlit/Color")));
            material.color = new Color(background, background, background);
            wall.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static Type ToolFor(string name)
        {
            switch (name)
            {
                case "Chain tool":
                case "Chain tool tip":
                case "Chain tool polar":
                case "Sphere tool":
                case "Capsule tool":
                case "Plane tool":
                case "Parent tool":
                case "Position tool":
                case "Rotation tool":
                case "Scale tool":
                case "Aim tool":
                case "Look at tool": return typeof(EditTool);
                case "Grab tool":
                case "Grab tool nothing to grab": return typeof(GrabTool);
                default: return null;
            }
        }

        // Returns what to select.
        private Component[] Create(string name)
        {
            switch (name)
            {
                case "Chain":
                case "Chain tool":
                case "Chain switched off":
                    YaspChain hair = Chain(new Vector3(-0.3f, 0.9f, 0f), 6, 0.3f, LimitMode.Cone);
                    Transform ribbon = New("Ribbon", hair.transform.GetChild(0));
                    ribbon.localPosition = new Vector3(-0.4f, -0.1f, 0f);
                    hair.Ignored = new[] { ribbon };
                    hair.TipOffset = new Vector3(0f, -0.2f, 0f);
                    hair.Colliders = new[] { Collider(ColliderShape.Sphere, new Vector3(0.6f, 0f, 0f)) };
                    hair.enabled = name != "Chain switched off";
                    return new Component[] { hair };
                // Faded: the one on the right that is in the list, and the one on the left that is global. Nothing at the top and at the bottom.
                case "Chain with global colliders":
                    YaspChain tail = Chain(new Vector3(0f, 0.9f, 0f), 6, 0.3f, LimitMode.None);
                    tail.Colliders = new[] { Collider(ColliderShape.Sphere, new Vector3(0.8f, 0f, 0f)) };
                    Collider(ColliderShape.Sphere, new Vector3(-0.8f, 0f, 0f)).IsGlobal = true;
                    Collider(ColliderShape.Sphere, new Vector3(0f, -1f, 0f));
                    YaspCollider own = Collider(ColliderShape.Sphere, Vector3.zero);
                    own.IsGlobal = true;
                    own.Root = tail.transform;
                    return new Component[] { tail };
                case "Chain tool tip": return new Component[] { Chain(Vector3.zero, 1, 0f, LimitMode.None) };
                case "Chain tool polar": return new Component[] { Chain(new Vector3(0f, 0.7f, 0f), 2, 1.4f, LimitMode.Polar) };
                case "Chain limits":
                    return new[] { LimitMode.Cone, LimitMode.Hinge, LimitMode.Polar }
                        .Select((mode, i) => (Component)Chain(new Vector3(i - 1f, 0.7f, 0f), 3, 0.6f, mode)).ToArray();
                case "Sphere tool": return new Component[] { Collider(ColliderShape.Sphere, Vector3.zero) };
                case "Capsule tool": return new Component[] { Collider(ColliderShape.Capsule, Vector3.zero) };
                case "Plane tool": return new Component[] { Collider(ColliderShape.Plane, Vector3.zero) };
                case "Colliders":
                    var colliders = new List<Component>();
                    for (int i = 0; i < 6; i++)
                    {
                        YaspCollider collider = Collider((ColliderShape)(i % 3), new Vector3(i % 3 - 1f, i < 3 ? 0.6f : -0.6f, 0f));
                        collider.KeepInside = i >= 3;
                        colliders.Add(collider);
                    }
                    return colliders.ToArray();
                case "Parent tool": return new Component[] { Constraint<YaspParentConstraint>(Vector3.zero) };
                case "Position tool":
                    var position = Constraint<YaspPositionConstraint>(Vector3.zero);
                    position.PositionOffset = new Vector3(0f, 0.3f, 0f);
                    return new Component[] { position };
                case "Rotation tool":
                    var rotation = Constraint<YaspRotationConstraint>(Vector3.zero);
                    rotation.RotationOffsetDegrees = new Vector3(0f, 0f, 25f);
                    return new Component[] { rotation };
                case "Scale tool": return new Component[] { Constraint<YaspScaleConstraint>(Vector3.zero) };
                case "Aim tool": return new Component[] { Constraint<YaspAimConstraint>(Vector3.zero) };
                case "Look at tool": return new Component[] { Constraint<YaspLookAtConstraint>(Vector3.zero) };
                case "Wind":
                case "Wind everywhere":
                case "Wind switched off":
                case "Wind with move tool":
                    var wind = New("Wind").gameObject.AddComponent<YaspWind>();
                    wind.transform.rotation = Quaternion.Euler(-20f, 50f, 0f);
                    wind.Range = name == "Wind everywhere" ? 0f : 0.8f;
                    wind.enabled = name != "Wind switched off";
                    return new Component[] { wind };
                // The camera looks along the first one: a ring with a dot, and with a cross.
                case "Wind toward the camera":
                case "Wind away from the camera":
                    var along = New("Wind").gameObject.AddComponent<YaspWind>();
                    along.transform.rotation = Quaternion.Euler(12f, 20f, 0f) * Quaternion.Euler(0f, name == "Wind away from the camera" ? 0f : 180f, 0f);
                    along.Range = 0.8f;
                    return new Component[] { along };
                // From away from the camera, through square to it, to toward it.
                case "Winds all around":
                    var winds = new List<Component>();
                    for (int i = 0; i < 8; i++)
                    {
                        var around = New("Wind " + i).gameObject.AddComponent<YaspWind>();
                        around.transform.position = new Vector3((i % 4 - 1.5f) * 0.9f, i < 4 ? 0.5f : -0.5f, 0f);
                        around.transform.rotation = Quaternion.Euler(12f, 20f, 0f) * Quaternion.Euler(0f, i * 180f / 7f, 0f);
                        around.Range = 0f;
                        winds.Add(around);
                    }
                    return winds.ToArray();
                case "Grabber":
                case "Grabber switched off":
                    var grabber = New("Hand").gameObject.AddComponent<YaspGrabber>();
                    grabber.transform.rotation = Quaternion.Euler(-20f, 50f, 0f);
                    grabber.Radius = 0.4f;
                    grabber.enabled = name != "Grabber switched off";
                    return new Component[] { grabber };
                // Nothing is selected. The first one is in a collider, the second one is switched off.
                case "Grabbers with all":
                    Chain(new Vector3(-0.3f, 0.9f, 0f), 4, 0.3f, LimitMode.None).CanBeGrabbed = true;
                    YaspCollider palm = Collider(ColliderShape.Sphere, new Vector3(0.7f, 0f, 0f));
                    palm.Radius = 0.1f;
                    var first = New("Left hand").gameObject.AddComponent<YaspGrabber>();
                    first.transform.position = palm.transform.position;
                    first.Radius = 0.2f;
                    var second = New("Right hand").gameObject.AddComponent<YaspGrabber>();
                    second.transform.position = new Vector3(-0.8f, -0.4f, 0f);
                    second.Radius = 0.3f;
                    second.enabled = false;
                    return new Component[0];
                // Nothing can be grabbed, in the preview that Auto Preview starts and in one that runs already: both say why nothing happens.
                case "Grab tool":
                case "Grab tool nothing to grab":
                    YaspChain grabbed = Chain(new Vector3(0f, 0.6f, 0f), 3, 0.6f, LimitMode.None);
                    if (name == "Grab tool nothing to grab") CharacterPreview.instance.Show(grabbed.transform.root);
                    return new Component[] { grabbed };
                case "Constraints":
                    var aim = Constraint<YaspAimConstraint>(new Vector3(-1f, 0.5f, 0f));
                    var lookAt = Constraint<YaspLookAtConstraint>(new Vector3(0.8f, 0.5f, 0f));
                    lookAt.UseUpObject = true;
                    lookAt.UpObject = New("Up");
                    lookAt.UpObject.position = new Vector3(0.9f, 1.1f, 0f);
                    lookAt.Weight = 0.5f;
                    return new Component[] { aim, lookAt, Constraint<YaspParentConstraint>(new Vector3(0f, -0.6f, 0f)) };
                // More lines than 16 bits can count.
                case "Many bones":
                    YaspChain skirt = Chain(new Vector3(-1.3f, 0.9f, 0f), 1, 0f, LimitMode.Cone);
                    for (int i = 0; i < 30; i++)
                    {
                        Transform[] line = NewLine(skirt.transform, Enumerable.Range(0, 50).Select(b => "Bone " + b).ToArray());
                        foreach (Transform bone in line) bone.localPosition = new Vector3(0.01f, -0.035f, 0f);
                        line[0].localPosition = new Vector3(i * 0.08f, 0f, 0f);
                    }
                    skirt.Radius = 0.02f;
                    return new Component[] { skirt };
                case "Character":
                    for (int i = 0; i < 30; i++)
                    {
                        float angle = i * Mathf.PI * 2f / 30f;
                        Chain(new Vector3(Mathf.Cos(angle) * 0.6f, 0.9f, Mathf.Sin(angle) * 0.6f), 8, 0.2f, LimitMode.Cone).Radius = 0.03f;
                    }
                    Collider(ColliderShape.Capsule, Vector3.zero);
                    return new Component[0];
                default: throw new ArgumentOutOfRangeException(nameof(name), name, null);
            }
        }

        private YaspChain Chain(Vector3 position, int bones, float length, LimitMode limit)
        {
            Transform[] line = NewLine(New("Character"), Enumerable.Range(0, bones).Select(i => "Bone " + i).ToArray());
            line[0].localPosition = position;
            foreach (Transform bone in line.Skip(1))
            {
                bone.localPosition = new Vector3(0f, -length, 0f);
                bone.localRotation = Quaternion.Euler(0f, 0f, 12f);
            }
            var chain = line[0].gameObject.AddComponent<YaspChain>();
            chain.Radius = new CurveValue(0.1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
            chain.LimitMode = limit;
            chain.AngleLimitDegrees = 40f;
            chain.SideAngleLimitDegrees = 20f;
            return chain;
        }

        private YaspCollider Collider(ColliderShape shape, Vector3 position)
        {
            var collider = NewComponent<YaspCollider>(shape.ToString());
            collider.transform.position = position;
            collider.Shape = shape;
            collider.Radius = shape == ColliderShape.Sphere ? 0.35f : 0.2f;
            collider.Height = 0.9f;
            collider.RotationDegrees = new Vector3(0f, 0f, 25f);
            return collider;
        }

        private T Constraint<T>(Vector3 position) where T : YaspConstraint
        {
            T constraint = NewComponent<T>("Hat");
            constraint.transform.position = position;
            Transform a = New("A"), b = New("B");
            a.position = position + new Vector3(-0.6f, -0.4f, 0f);
            b.position = position + new Vector3(0.6f, -0.3f, 0.2f);
            constraint.Sources.Add(new ConstraintSource(a, 3f) { PositionOffset = new Vector3(0.6f, 0.4f, 0f) });
            constraint.Sources.Add(new ConstraintSource(b) { PositionOffset = new Vector3(-0.6f, 0.3f, -0.2f) });
            return constraint;
        }

        // Tools only exist once the Inspector has followed the selection.
        private static IEnumerator Select(Component[] selected, Type tool)
        {
            Selection.objects = selected.Select(component => (Object)component.gameObject).ToArray();
            yield return null;
            if (tool == null) yield break;
            for (int i = 0; i < kMaxFrames && ToolManager.activeToolType != tool; i++)
            {
                ActiveEditorTracker.sharedTracker.ForceRebuild();
                ToolManager.RefreshAvailableTools();
                try { ToolManager.SetActiveTool(tool); }
                catch (InvalidOperationException) { }
                yield return null;
            }
            Assert.AreEqual(tool, ToolManager.activeToolType);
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

        // Returns where it is.
        private string SavePicture(string name)
        {
            string folder = Acceptance.AcceptanceTests.ResultsFolder("handles-" + Application.unityVersion);
            WindowPicture.Save(_scene, folder, name);
            return Path.Combine(folder, name);
        }

        // Such as the toolbar that Unity 6 puts at the bottom of the view. In points from the top left of the panel of the window.
        private void AssertNoOverlayCoversTheNote()
        {
            List<Rect> overlays = _scene.rootVisualElement.panel.visualTree.Query(className: Overlay.ussClassName).ToList().Where(IsShown)
                .Select(overlay => overlay.worldBound).ToList();
            Assert.IsNotEmpty(overlays, "The Scene view has no overlays that can be seen.");
            Rect note = InPanel(GrabTool.NotePlace);
            Assert.Greater(note.height, 0f, "The note isn't shown.");
            foreach (Rect overlay in overlays) Assert.IsFalse(overlay.Overlaps(note), $"The overlay at {overlay} covers the note at {note}.");
        }

        // From where Handles draw: the camera, which fills rootVisualElement.
        private Rect InPanel(Rect place) => new Rect(place.position + _scene.rootVisualElement.worldBound.position + _scene.cameraViewport.position, place.size);

        // The picture has what fills the window, which is below its tab.
        private Rect InPicture(Rect place)
        {
            VisualElement window = _scene.rootVisualElement;
            while (window.parent != null && window.worldBound.size != _scene.position.size) window = window.parent;
            Assert.AreEqual(_scene.position.size, window.worldBound.size, "Nothing fills the window.");
            Rect panel = InPanel(place);
            return new Rect(panel.position - window.worldBound.position, panel.size);
        }

        private static bool IsShown(VisualElement element)
        {
            if (!(element.worldBound.width > 0f && element.worldBound.height > 0f)) return false;
            for (VisualElement e = element; e != null; e = e.parent)
                if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden) return false;
            return true;
        }

        // The note of Grab YASP Chain, in points from the top left of the picture: nothing covers any row of it, and its text stands out
        // from what is behind it, whatever the view shows.
        private static void AssertNoteCanBeRead(string picture, Rect note)
        {
            var texture = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(picture)));
                // Inside its border. The rows of pixels start at the bottom.
                float scale = EditorGUIUtility.pixelsPerPoint;
                int left = Mathf.CeilToInt((note.xMin + 3f) * scale), right = Mathf.FloorToInt((note.xMax - 3f) * scale);
                int top = Mathf.CeilToInt((note.yMin + 3f) * scale), bottom = Mathf.FloorToInt((note.yMax - 3f) * scale);
                Assert.IsTrue(left >= 0 && top >= 0 && right <= texture.width && bottom <= texture.height && left < right && top < bottom,
                    $"The note at {note} isn't in the picture.");
                var rows = new List<float[]>();
                for (int y = top; y < bottom; y++)
                {
                    var row = new float[right - left];
                    for (int x = left; x < right; x++) row[x - left] = texture.GetPixel(x, texture.height - 1 - y).grayscale;
                    rows.Add(row);
                }

                List<float> lightness = rows.SelectMany(row => row).OrderBy(value => value).ToList();
                float dark = lightness[lightness.Count / 50], light = lightness[lightness.Count * 49 / 50];
                Assert.Greater(light - dark, 0.3f, $"The text of the note doesn't stand out: {dark:F2} to {light:F2}.");

                // Most of it is its background. A row that has little of it is covered by something else.
                float background = lightness.GroupBy(value => Mathf.Round(value * 100f)).OrderByDescending(group => group.Count()).First().Key / 100f;
                for (int i = 0; i < rows.Count; i++)
                {
                    float shown = rows[i].Count(value => Mathf.Abs(value - background) < 0.03f) / (float)rows[i].Length;
                    Assert.Greater(shown, 0.25f, $"Row {i} of {rows.Count} of the note has only {shown:P0} of its background, so something covers it.");
                }
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }
    }
}
