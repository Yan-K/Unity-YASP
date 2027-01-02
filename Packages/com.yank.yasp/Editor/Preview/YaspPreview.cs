using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    /// <summary>The preview of YASP in Edit Mode, for other tools that move the same objects.</summary>
    [NoAutoStaticsCleanup]
    public static class YaspPreview
    {
        // What Pause returns. It counts until Dispose, and a second one does nothing.
        private sealed class Request : IDisposable
        {
            public readonly string By;
            private readonly Transform _character;

            // The user has started a preview since then.
            public bool IsOverruled;

            public Request(string by, Transform character)
            {
                By = by;
                _character = character;
            }

            // Looked up every time, as the character can get another parent. Once it is deleted, this is for none, not for all.
            public bool IsFor(Transform root) => _character is null || (_character != null && _character.root == root);

            public void Dispose()
            {
                if (s_Requests.Remove(this)) TellRequests();
            }
        }

        // The oldest first.
        private static readonly List<Request> s_Requests = new List<Request>();

        /// <summary>
        /// Called after <see cref="IsOn"/>, <see cref="IsRunning"/> or <see cref="Root"/> has changed. An exception in one of them goes to
        /// the Console, and the others are still called.
        /// </summary>
        public static event Action Changed;

        // PausedBy can be different now, also while there is no preview.
        internal static event Action RequestsChanged;

        /// <summary>Whether there is a preview. Also true while it is paused.</summary>
        public static bool IsOn => CharacterPreview.instance.IsOn;

        /// <summary>Whether the preview moves objects in the scene. Not while it is paused.</summary>
        public static bool IsRunning => CharacterPreview.instance.IsRunning;

        /// <summary>The object at the top of the scene that everything is simulated below. Null without a preview.</summary>
        public static Transform Root => CharacterPreview.instance.Root;

        /// <summary>Ends the preview. The scene has its own poses again right after it.</summary>
        public static void Stop() => CharacterPreview.instance.Stop();

        /// <summary>
        /// Pauses the preview until the result is disposed. The scene has its own poses again right after it. Auto Preview of Grab YASP
        /// Chain starts none meanwhile, but the user can, and then <see cref="IsRunning"/> is true. With several pauses, the preview goes on
        /// after the last one. Ask again after Unity has loaded the scripts again, which ends all of them.
        /// </summary>
        /// <param name="by">The name of your tool. The user sees it in the Inspector and in YASP Manager.</param>
        /// <param name="character">Any object of the character. Null: every character.</param>
        public static IDisposable Pause(string by, Transform character = null)
        {
            if (string.IsNullOrWhiteSpace(by)) throw new ArgumentException("The name of the tool is missing.", nameof(by));
            var request = new Request(by, character);
            s_Requests.Add(request);
            TellRequests();
            return request;
        }

        // The tool that was the last one to pause the character below root, also if the user has started a preview since. Null: none.
        internal static string PausedBy(Transform root) => root == null ? null : s_Requests.FindLast(request => request.IsFor(root))?.By;

        // Whether a preview of the character below root has to wait. Asked in every frame.
        internal static bool HasToWait(Transform root)
        {
            foreach (Request request in s_Requests)
                if (!request.IsOverruled && request.IsFor(root)) return true;
            return false;
        }

        // The user starts a preview of the character below root. Only a tool that asks from now on can pause it.
        internal static void Overrule(Transform root)
        {
            foreach (Request request in s_Requests)
                if (request.IsFor(root)) request.IsOverruled = true;
        }

        // One that throws doesn't stop the others. Nor does it stop Pause, or nothing could end that pause any more.
        internal static void TellChanged()
        {
            if (Changed == null) return;
            foreach (Delegate handler in Changed.GetInvocationList())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        private static void TellRequests()
        {
            CharacterPreview.instance.TakePauses();
            RequestsChanged?.Invoke();
        }
    }
}
