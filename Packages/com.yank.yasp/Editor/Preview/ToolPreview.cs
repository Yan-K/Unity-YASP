using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The preview that a tool starts by itself, which it stops again when it closes. A preview that was already running, or that
    // was started again in another way, isn't the tool's and goes on.
    [NoAutoStaticsCleanup]
    internal static class ToolPreview
    {
        // The session of the preview that was started here. 0: none.
        private static int s_Session;

        // Whether the preview that runs now was started here.
        public static bool IsOwn => s_Session != 0 && CharacterPreview.instance.IsOn && CharacterPreview.instance.Session == s_Session;

        // Starts the preview of the character at root, unless a preview already runs, which the tool can use as it is, or another tool has
        // paused it. Returns whether it started.
        public static bool Start(Transform root)
        {
            CharacterPreview preview = CharacterPreview.instance;
            if (preview.IsOn || !CharacterPreview.CanShow(root) || AnimationMode.InAnimationMode() || YaspPreview.PausedBy(root) != null) return false;
            preview.Show(root);
            if (!preview.IsOn) return false;
            s_Session = preview.Session;
            return true;
        }

        // Only the preview that Start began.
        public static void Stop()
        {
            if (IsOwn) CharacterPreview.instance.Stop();
            s_Session = 0;
        }
    }
}
