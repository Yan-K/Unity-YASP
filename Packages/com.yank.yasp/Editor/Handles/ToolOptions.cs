using System;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;

namespace YanK.Yasp.Editor
{
    // What dragging a handle of a setting changes, which can change along the chain.
    internal enum DragTarget
    {
        // Saved as numbers, so those never change.
        Value = 0,
        // The key of its curve where the bone is.
        ThisBone = 1
    }

    // The options of the Scene view tools, for all projects. YASP Manager shares Sync Selection.
    [NoAutoStaticsCleanup]
    internal static class ToolOptions
    {
        private const string kSyncSelection = "YanK.Yasp.SyncSelection";
        private const string kEditKinds = "YanK.Yasp.EditKinds";
        private const string kDragTarget = "YanK.Yasp.DragTarget";
        private const string kAutoPreview = "YanK.Yasp.AutoPreview";
        private const string kGrabAll = "YanK.Yasp.GrabAll";

        // One of them was changed.
        public static event Action Changed;

        // Clicking a component in the Scene view or in a list of YASP Manager selects it.
        public static bool SyncSelection
        {
            get => EditorPrefs.GetBool(kSyncSelection, true);
            set => Set(() => EditorPrefs.SetBool(kSyncSelection, value));
        }

        public static EditKinds EditKinds
        {
            get => (EditKinds)EditorPrefs.GetInt(kEditKinds, (int)EditKinds.All) & EditKinds.All;
            set => Set(() => EditorPrefs.SetInt(kEditKinds, (int)value));
        }

        public static DragTarget DragTarget
        {
            get => (DragTarget)EditorPrefs.GetInt(kDragTarget, (int)DragTarget.Value);
            set => Set(() => EditorPrefs.SetInt(kDragTarget, (int)value));
        }

        // Grab YASP Chain starts the preview of the selected character.
        public static bool AutoPreview
        {
            get => EditorPrefs.GetBool(kAutoPreview, true);
            set => Set(() => EditorPrefs.SetBool(kAutoPreview, value));
        }

        // Grab YASP Chain also pulls chains without Can Be Grabbed in the preview.
        public static bool GrabAll
        {
            get => EditorPrefs.GetBool(kGrabAll, false);
            set => Set(() => EditorPrefs.SetBool(kGrabAll, value));
        }

        public static void Show(EditKinds kind, bool isShown) => EditKinds = isShown ? EditKinds | kind : EditKinds & ~kind;

        private static void Set(Action save)
        {
            save();
            Changed?.Invoke();
            SceneView.RepaintAll();
        }
    }
}
