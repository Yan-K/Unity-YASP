using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Overlays;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Edit YASP: changes the chains, colliders and constraints of the character of the selection with the mouse. Each of them has
    // dots, and the one that is clicked shows its handles. A click that reaches nothing is taken, so that the selection stays, except
    // while there is nothing to edit.
    [NoAutoStaticsCleanup]
    internal sealed partial class EditTool : YaspTool, ICreateToolbar
    {
        private static readonly EditPicks s_Picks = new EditPicks();
        private static readonly List<GameObject> s_Selected = new List<GameObject>();

        private static readonly ChainTool s_Chain = new ChainTool();

        // Each kind of component, with its handles.
        private static readonly Dictionary<Type, YaspHandles> s_Handles = new Dictionary<Type, YaspHandles>
        {
            { typeof(YaspChain), s_Chain },
            { typeof(YaspCollider), new ColliderTool() },
            { typeof(YaspParentConstraint), new ParentOffsetTool() },
            { typeof(YaspPositionConstraint), new PositionOffsetTool() },
            { typeof(YaspRotationConstraint), new RotationOffsetTool() },
            { typeof(YaspAimConstraint), new AimOffsetTool() },
            { typeof(YaspLookAtConstraint), new LookAtOffsetTool() },
            { typeof(YaspScaleConstraint), new ScaleOffsetTool() }
        };

        public override GUIContent toolbarIcon => YaspIcons.Content(YaspIcons.Edit, UiText.EditYasp);

        // In the Tool Settings overlay.
        public IEnumerable<string> toolbarElements => ToolSettings.EditElements;

        // What it works on now. For tests.
        internal static EditPicks Picks => s_Picks;

        // For YASP Manager, which can choose another character than the one of the selection. Null keeps the one that it has.
        internal static void SetCharacter(Transform character)
        {
            s_Picks.SetCharacter(character);
            SceneView.RepaintAll();
        }

        internal static YaspHandles HandlesFor(Type type) => s_Handles.TryGetValue(type, out YaspHandles handles) ? handles : null;

        [Shortcut(UiText.Package + "/" + UiText.EditYasp, typeof(SceneView), KeyCode.E, ShortcutModifiers.Shift)]
        private static void SwitchFromShortcut() => SceneTools.Switch<EditTool>();

        public override void OnActivated()
        {
            Selection.selectionChanged += OnSelectionChanged;
            OnSelectionChanged();
        }

        public override void OnWillBeDeactivated() => Selection.selectionChanged -= OnSelectionChanged;

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView scene) || scene.camera == null) return;
            Event current = Event.current;
            int blank = GUIUtility.GetControlID(FocusType.Passive);
            if (current.type == EventType.Layout)
            {
                // After the scripts were loaded again, nothing has told it about the selection yet.
                if (s_Picks.Character == null && Selection.activeTransform != null) OnSelectionChanged();
                FindSelected();
                s_Picks.Find(s_Selected, ToolOptions.EditKinds);
            }
            SceneTools.TakeBlankClicks(blank, current, s_Picks.HasAny);

            Viewpoint view = Viewpoint.Of(scene.camera);
            // The dots of the others first, so that the handles of the current ones are on top.
            foreach (YaspComponent other in s_Picks.Others)
                if (other != null && PickDots(other)) Pick(other);
            foreach (YaspComponent shown in s_Picks.Current)
            {
                YaspHandles handles = shown != null ? HandlesFor(shown.GetType()) : null;
                if (handles != null && handles.Draw(shown, view)) Pick(shown);
            }
        }

        // Whether one of them was clicked.
        private static bool PickDots(YaspComponent component)
        {
            switch (component)
            {
                case YaspChain chain:
                    return s_Chain.PickJoint(chain);
                case YaspCollider collider:
                    PlacedFrame frame = ColliderPainter.FrameOf(collider);
                    return frame.IsUsable && YaspHandles.PickDot(frame.Position, Palette.Collider);
                case YaspConstraint constraint:
                    return constraint.Subject != null && YaspHandles.PickDot(constraint.Subject.position, Palette.Constraint);
                default:
                    return false;
            }
        }

        private static void Pick(YaspComponent component)
        {
            s_Picks.Pick(component);
            if (ToolOptions.SyncSelection) Selection.activeGameObject = component.gameObject;
            SceneView.RepaintAll();
        }

        private static void OnSelectionChanged()
        {
            FindSelected();
            s_Picks.SelectionChanged(YaspManager.CharacterOf(Selection.activeTransform), s_Selected, ToolOptions.SyncSelection);
            SceneView.RepaintAll();
        }

        private static void FindSelected()
        {
            s_Selected.Clear();
            s_Selected.AddRange(Selection.gameObjects);
        }
    }
}
