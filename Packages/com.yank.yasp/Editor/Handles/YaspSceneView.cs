using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    /// <summary>What YASP draws in the Scene view, for other tools that show a character in another place.</summary>
    [NoAutoStaticsCleanup]
    public static class YaspSceneView
    {
        // What ShowAs returns. It counts until Dispose, and a second one does nothing.
        private sealed class Request : IDisposable
        {
            private readonly Func<Transform, Transform> _find;
            private bool _hasFailed;

            public Request(Func<Transform, Transform> find) => _find = find;

            public Transform Find(Transform obj)
            {
                try
                {
                    return _find(obj);
                }
                catch (Exception exception)
                {
                    // Only the first one, as every repaint asks for each bone.
                    if (!_hasFailed) Debug.LogException(exception);
                    _hasFailed = true;
                    return null;
                }
            }

            public void Dispose()
            {
                if (s_Requests.Remove(this)) SceneView.RepaintAll();
            }
        }

        // The oldest first.
        private static readonly List<Request> s_Requests = new List<Request>();

        /// <summary>
        /// Draws the lines and handles of chains, colliders, grabbers and winds, and the shapes of the Body tab, on other objects until the
        /// result is disposed. The settings are still those of the original components, and dragging a handle changes them. The lines and
        /// handles of constraints stay where they are. Ask again after Unity has loaded the scripts again, which ends all of them.
        /// </summary>
        /// <param name="find">
        /// Gets an object of the scene and returns the one whose position, rotation and scale to use instead. Null: none, so the one that was
        /// asked before this is next, and after all of them the object itself. Called many times in every repaint. Its first exception
        /// goes to the Console, and each one counts as null.
        /// </param>
        public static IDisposable ShowAs(Func<Transform, Transform> find)
        {
            var request = new Request(find ?? throw new ArgumentNullException(nameof(find)));
            s_Requests.Add(request);
            SceneView.RepaintAll();
            return request;
        }

        // Where to draw what belongs to this object. Only for lines and handles: what is measured to be saved needs the object itself.
        internal static Transform Shown(Transform obj)
        {
            if (obj == null) return obj;
            for (int i = s_Requests.Count - 1; i >= 0; i--)
            {
                // Find can dispose some of them.
                Transform shown = i < s_Requests.Count ? s_Requests[i].Find(obj) : null;
                if (shown != null) return shown;
            }
            return obj;
        }
    }
}
