using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Overlays;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Pulls bones with the mouse while the preview or Play Mode runs, like YaspMouseGrabber. With Auto Preview, choosing it starts the
    // preview of the selected character, and choosing another tool stops that one again. While it is chosen, selecting something else
    // doesn't stop the preview. While something can be pulled, a click that doesn't reach a bone changes nothing. Nothing of it is saved.
    [NoAutoStaticsCleanup]
    internal sealed partial class GrabTool : EditorTool, ICreateToolbar
    {
        // HandleUtility only takes controls that are a few pixels away, so the distance is made smaller to keep the reach of ScreenDrag.
        private const float kPixelScale = 0.5f;

        // Behind the note, like the background of the Inspector.
        private static readonly Color kDarkBackground = new Color32(56, 56, 56, 255);
        private static readonly Color kLightBackground = new Color32(200, 200, 200, 255);

        // Between the note and the edges of the view or the overlays, in points.
        private const float kMargin = 10f;

        // About the height of a toolbar of overlays, with its margin.
        private const float kToolbarHeight = 30f;

        private static readonly List<VisualElement> s_Overlays = new List<VisualElement>();

        // Whether it has started a preview since it was chosen. Until then, selecting a character starts one.
        private static bool s_HasStarted;

        private readonly ScreenDrag _drag = new ScreenDrag();

        // Of the drag, which ends if they go away, as they do when the preview stops.
        private Hands _hands;
        private int _control;
        private bool _ownsRightButton;

        // Where the note was shown last, in points from the top left of the camera, where Handles draw. For tests.
        internal static Rect NotePlace { get; private set; }

        public override GUIContent toolbarIcon => YaspIcons.Content(YaspIcons.Grab, UiText.GrabChain);

        // In the Tool Settings overlay.
        public IEnumerable<string> toolbarElements => ToolSettings.GrabElements;

        [Shortcut(UiText.Package + "/" + UiText.GrabChain, typeof(SceneView), KeyCode.G, ShortcutModifiers.Shift)]
        private static void SwitchFromShortcut() => SceneTools.Switch<GrabTool>();

        public override void OnActivated()
        {
            Selection.selectionChanged += OnSelectionChanged;
            Open();
        }

        public override void OnWillBeDeactivated()
        {
            Selection.selectionChanged -= OnSelectionChanged;
            Stop(false);
            LetGoOfTheMouse();
            CharacterPreview.instance.Release(typeof(GrabTool));
            ToolPreview.Stop();
        }

        // Also after Play Mode, which stops the preview.
        [InitializeOnLoadMethod]
        private static void Listen() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode && ToolManager.activeToolType == typeof(GrabTool)) Open();
        }

        private static void Open()
        {
            CharacterPreview.instance.Keep(typeof(GrabTool));
            s_HasStarted = false;
            StartPreview();
        }

        private static void OnSelectionChanged()
        {
            if (!s_HasStarted) StartPreview();
        }

        private static void StartPreview()
        {
            if (!ToolOptions.AutoPreview || EditorApplication.isPlayingOrWillChangePlaymode) return;
            Transform selected = Selection.activeTransform;
            if (ToolPreview.Start(selected != null ? selected.root : null)) s_HasStarted = true;
        }

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView view) || view.camera == null) return;
            Event current = Event.current;
            int blank = GUIUtility.GetControlID(FocusType.Passive);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            // In case it was chosen before the scripts were loaded again.
            if (current.type == EventType.Layout) CharacterPreview.instance.Keep(typeof(GrabTool));
            Hands hands = FindHands();
            SceneTools.TakeBlankClicks(blank, current, hands != null);
            if (_hands != null && hands != _hands)
            {
                Stop(false);
                LetGoOfTheMouse();
            }
            if (hands == null) return;

            Ray ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);
            switch (current.GetTypeForControl(id))
            {
                case EventType.Layout:
                    if (GUIUtility.hotControl == 0 && TryFind(hands, view.camera, ray, out float pixels)) HandleUtility.AddControl(id, pixels * kPixelScale);
                    break;
                case EventType.MouseDown:
                    if (current.button == 0 && GUIUtility.hotControl == 0 && HandleUtility.nearestControl == id && Begin(hands, view.camera, ray))
                    {
                        GUIUtility.hotControl = _control = id;
                        current.Use();
                    }
                    else if (current.button == 1 && GUIUtility.hotControl == id)
                    {
                        // The button stays with this until it is up, or the view would start to turn.
                        Stop(true);
                        _ownsRightButton = true;
                        current.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id) break;
                    _drag.Move(ray);
                    current.Use();
                    break;
                case EventType.MouseUp:
                    if (current.button == 1 && _ownsRightButton)
                    {
                        _ownsRightButton = false;
                        current.Use();
                    }
                    else if (current.button == 0 && GUIUtility.hotControl == id)
                    {
                        Stop(false);
                        LetGoOfTheMouse();
                        current.Use();
                    }
                    break;
            }
            if (GUIUtility.hotControl != id && !hands.HasGrabbable()) ShowNote(view, WhyNothing(hands));
        }

        private static string WhyNothing(Hands hands) =>
            EditorApplication.isPlaying ? UiText.NothingToGrabInPlayMode : hands.TakesAll ? UiText.NoChainToGrab : UiText.NothingToGrab;

        // Only while it is running, not while it is about to stop.
        private static Hands FindHands()
        {
            if (EditorApplication.isPlaying) return (YaspSimulation.Driver as SimulationDriver)?.Hands;
            Hands hands = EditorApplication.isPlayingOrWillChangePlaymode ? null : CharacterPreview.instance.Hands;
            if (hands != null) hands.TakesAll = ToolOptions.GrabAll;
            return hands;
        }

        private bool Begin(Hands hands, Camera camera, Ray ray)
        {
            PixelSize(camera, out float size, out float growth);
            if (!_drag.Begin(hands, ray, camera.transform.forward, size, growth)) return false;
            _hands = hands;
            return true;
        }

        private void Stop(bool pose)
        {
            _drag.End(pose);
            _hands = null;
        }

        // Also when the drag ends without the button, or the Scene view would ignore the mouse.
        private void LetGoOfTheMouse()
        {
            if (_control != 0 && GUIUtility.hotControl == _control) GUIUtility.hotControl = 0;
            _control = 0;
            _ownsRightButton = false;
        }

        // In pixels.
        private static bool TryFind(Hands hands, Camera camera, Ray ray, out float distance)
        {
            PixelSize(camera, out float size, out float growth);
            distance = 0f;
            if (!hands.TryFind(ray.origin, ray.direction, ScreenDrag.kReach * size, ScreenDrag.kReach * growth, null, out Hands.Found found)) return false;
            float pixel = size + growth * found.Bone.Depth;
            distance = pixel > 0f ? found.Bone.Outside / pixel : 0f;
            return true;
        }

        private static void PixelSize(Camera camera, out float size, out float growth) => ScreenDrag.PixelSize(
            camera.orthographic, camera.fieldOfView, camera.orthographicSize, camera.pixelHeight / EditorGUIUtility.pixelsPerPoint, out size, out growth);

        // A first-time user wouldn't know why nothing happens. At the bottom left, above the overlays there, such as the toolbar that Unity 6
        // puts at the bottom.
        private static void ShowNote(SceneView view, string text)
        {
            if (Event.current.type != EventType.Repaint) return;
            var content = new GUIContent(text);
            GUIStyle style = EditorStyles.helpBox;
            float width = Mathf.Min(view.camera.pixelWidth / EditorGUIUtility.pixelsPerPoint - 2f * kMargin, 420f);
            float height = style.CalcHeight(content, width);
            float bottom = view.camera.pixelHeight / EditorGUIUtility.pixelsPerPoint;
            NotePlace = AboveOverlays(view, new Rect(kMargin, bottom - height - kMargin, width, height));
            Handles.BeginGUI();
            // The box lets the view show through, and its text can't be read on a light background.
            EditorGUI.DrawRect(NotePlace, EditorGUIUtility.isProSkin ? kDarkBackground : kLightBackground);
            style.Draw(NotePlace, content, false, false, false, false);
            Handles.EndGUI();
        }

        // Moves the note up until it keeps the margin to every overlay that can be seen. Handles draw from the top left of the camera, which
        // is cameraViewport in rootVisualElement, in the same panel as the overlays.
        private static Rect AboveOverlays(SceneView view, Rect place)
        {
            VisualElement root = view.rootVisualElement;
            if (root?.panel == null) return place;
            s_Overlays.Clear();
            root.panel.visualTree.Query(className: Overlay.ussClassName).ForEach(s_Overlays.Add);
            if (s_Overlays.Count == 0)
            {
                // A Unity that doesn't mark them: above where a toolbar would be.
                place.y -= kToolbarHeight;
                return place;
            }
            Vector2 camera = root.worldBound.position + view.cameraViewport.position, margin = new Vector2(kMargin, kMargin);
            for (bool moved = true; moved && place.yMin > 0f;)
            {
                moved = false;
                foreach (VisualElement overlay in s_Overlays)
                {
                    if (!IsShown(overlay)) continue;
                    Rect bound = overlay.worldBound;
                    var cover = new Rect(bound.position - camera - margin, bound.size + 2f * margin);
                    if (!cover.Overlaps(place)) continue;
                    place.y = cover.yMin - place.height;
                    moved = true;
                }
            }
            place.y = Mathf.Max(place.y, 0f);
            return place;
        }

        private static bool IsShown(VisualElement element)
        {
            Rect bound = element.worldBound;
            if (!(bound.width > 0f && bound.height > 0f)) return false;
            for (VisualElement e = element; e != null; e = e.parent)
                if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden) return false;
            return true;
        }
    }
}
