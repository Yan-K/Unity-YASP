using UnityEngine;

#if !UNITY_6000_5_OR_NEWER
namespace Unity.Scripting.LifecycleManagement
{
    // Stands in for Unity's own attribute. Newer versions warn about static state that doesn't say whether Unity has to clear it
    // when Play Mode starts.
    [System.AttributeUsage(System.AttributeTargets.Class)]
    internal sealed class NoAutoStaticsCleanupAttribute : System.Attribute
    {
    }
}
#endif

namespace YanK.Yasp
{
    // Differences between Unity versions. Only this file and Editor/Compat.cs may use #if UNITY_.
    internal static class Compat
    {
        // Whether something was assigned that doesn't exist any more. In the editor, fields that were never assigned can also hold
        // an object that equals null, but without an id.
        public static bool IsMissing(Object reference)
        {
            if (ReferenceEquals(reference, null) || reference != null) return false;
#if UNITY_6000_7_OR_NEWER
            return reference.GetEntityId() != EntityId.None;
#else
            return reference.GetInstanceID() != 0;
#endif
        }

        // Unity 7 has no Built-In Render Pipeline: without a Render Pipeline Asset, cameras draw nothing. For tests.
        public static bool HasBuiltInRenderPipeline =>
#if UNITY_7000_0_OR_NEWER
            false;
#else
            true;
#endif
    }
}
