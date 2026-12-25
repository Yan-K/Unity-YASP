using Unity.Scripting.LifecycleManagement;
using UnityEngine;
#if YASP_UGUI
using System.Collections.Generic;
using UnityEngine.EventSystems;
#endif

namespace YanK.Yasp
{
    // Whether there is UI under the mouse that the EventSystem of the Unity UI package sends clicks to: Canvases, and UI Toolkit panels,
    // which use that EventSystem when the scene has one. Both input systems find the same, as this asks the raycasters, not the input
    // module. Objects in the scene that a Physics Raycaster finds aren't UI: the bones are often on them.
    [NoAutoStaticsCleanup]
    internal static class UiUnderMouse
    {
#if YASP_UGUI
        private static readonly List<RaycastResult> s_Hits = new List<RaycastResult>();
#endif

        // Position: in pixels from the bottom left of the screen. Always false without the Unity UI package or an EventSystem.
        public static bool Contains(Vector2 position)
        {
#if YASP_UGUI
            EventSystem events = EventSystem.current;
            if (events == null) return false;
            events.RaycastAll(new PointerEventData(events) { position = position }, s_Hits);
            bool found = false;
            foreach (RaycastResult hit in s_Hits) found |= !(hit.module is PhysicsRaycaster);
            // Nothing should keep the objects alive.
            s_Hits.Clear();
            return found;
#else
            return false;
#endif
        }
    }
}
