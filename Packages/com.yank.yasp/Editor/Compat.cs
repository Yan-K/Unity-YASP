using System;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Differences between Unity versions. Only this file and Runtime/Compat.cs may use #if UNITY_.
    internal static class Compat
    {
    }

    // Says when objects are about to be dropped on the Project or the Hierarchy window, before Unity copies or moves them. Never
    // changes what the drop does.
    internal sealed class DropWatch : IDisposable
    {
        private readonly Action _beforeDrop;

        public DropWatch(Action beforeDrop)
        {
            _beforeDrop = beforeDrop;
#if UNITY_6000_7_OR_NEWER
            DragAndDrop.AddDropHandlerV2(new DragAndDrop.ProjectBrowserDropHandlerV2(OnProject));
            DragAndDrop.AddDropHandlerV2(new DragAndDrop.HierarchyDropHandlerV2(OnHierarchy));
#else
            DragAndDrop.AddDropHandler(new DragAndDrop.ProjectBrowserDropHandler(OnProject));
            DragAndDrop.AddDropHandler(new DragAndDrop.HierarchyDropHandler(OnHierarchy));
#endif
        }

        public void Dispose()
        {
#if UNITY_6000_7_OR_NEWER
            DragAndDrop.RemoveDropHandlerV2(new DragAndDrop.ProjectBrowserDropHandlerV2(OnProject));
            DragAndDrop.RemoveDropHandlerV2(new DragAndDrop.HierarchyDropHandlerV2(OnHierarchy));
#else
            DragAndDrop.RemoveDropHandler(new DragAndDrop.ProjectBrowserDropHandler(OnProject));
            DragAndDrop.RemoveDropHandler(new DragAndDrop.HierarchyDropHandler(OnHierarchy));
#endif
        }

#if UNITY_6000_7_OR_NEWER
        private DragAndDropVisualMode OnProject(EntityId target, string path, bool perform) => Tell(perform);

        private DragAndDropVisualMode OnHierarchy(EntityId target, HierarchyDropFlags flags, Transform parent, bool perform) => Tell(perform);
#else
        private DragAndDropVisualMode OnProject(int target, string path, bool perform) => Tell(perform);

        private DragAndDropVisualMode OnHierarchy(int target, HierarchyDropFlags flags, Transform parent, bool perform) => Tell(perform);
#endif

        // None: the next handler decides, and at last Unity itself.
        private DragAndDropVisualMode Tell(bool perform)
        {
            if (perform) _beforeDrop();
            return DragAndDropVisualMode.None;
        }
    }

    // The tools of the Scene view. With newer versions of Unity they are together below a title of their own,
    // which would have Grab YASP Chain first if both had the same priority.
#if UNITY_6000_3_OR_NEWER
    [EditorTool(UiText.EditYasp, group = typeof(YASP))]
    internal sealed partial class EditTool { }

    [EditorTool(UiText.GrabChain, group = typeof(YASP), toolPriority = ToolAttribute.defaultPriority + 1)]
    internal sealed partial class GrabTool { }

    // That title. Unity shows the icon, and the name of the class as its tooltip.
    [Icon(YaspIcons.Folder + YaspIcons.Title + ".png")]
    internal static class YASP { }
#else
    [EditorTool(UiText.EditYasp)]
    internal sealed partial class EditTool { }

    [EditorTool(UiText.GrabChain)]
    internal sealed partial class GrabTool { }
#endif
}
