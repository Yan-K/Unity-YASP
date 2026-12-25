using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // What the Scene view tools of YASP have in common.
    internal static class SceneTools
    {
        // For the shortcuts: back to the tool before, if it is the one already.
        public static void Switch<T>() where T : EditorTool
        {
            if (ToolManager.activeToolType == typeof(T)) ToolManager.RestorePreviousPersistentTool();
            else ToolManager.SetActiveTool<T>();
        }

        // A click of the left button that reaches no handle changes nothing, so that the selection stays. The other buttons and Alt still
        // turn and move the view. Id has to come before the handles, which win where they are as close. HasCharacter: without one, a
        // click selects as always in Unity, which is how the tool gets one.
        public static void TakeBlankClicks(int id, Event current, bool hasCharacter)
        {
            switch (current.GetTypeForControl(id))
            {
                case EventType.Layout:
                    if (hasCharacter && !Tools.viewToolActive) HandleUtility.AddDefaultControl(id);
                    break;
                case EventType.MouseDown:
                    if (current.button != 0 || current.alt || GUIUtility.hotControl != 0 || HandleUtility.nearestControl != id) break;
                    GUIUtility.hotControl = id;
                    current.Use();
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) current.Use();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl != id || current.button != 0) break;
                    GUIUtility.hotControl = 0;
                    current.Use();
                    break;
            }
        }
    }
}
