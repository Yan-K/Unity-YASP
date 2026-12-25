using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // What the user chose in Body Setup for one root object. Nothing of it goes into the scene.
    [Serializable]
    internal sealed class BodySetupChoices
    {
        public Transform Root;

        // Null: the mesh with the most parts.
        public SkinnedMeshRenderer BodyMesh;

        // One for each part. Null: the bone of the Avatar or the one with the right name.
        public Transform[] Bones = new Transform[BodyParts.Count];

        public Choice[] Wanted = new Choice[BodyParts.Count];
        public Choice[] Global = new Choice[BodyParts.Count];
    }

    // Keeps the choices for every root object until Unity is closed, also when the window is closed in between.
    internal sealed class BodySetupMemory : ScriptableSingleton<BodySetupMemory>
    {
        [SerializeField] private List<BodySetupChoices> _choices = new List<BodySetupChoices>();

        public BodySetupChoices For(Transform root)
        {
            _choices.RemoveAll(c => c == null || c.Root == null);
            BodySetupChoices found = _choices.Find(c => c.Root == root);
            if (found != null) return found;
            found = new BodySetupChoices { Root = root };
            if (root != null) _choices.Add(found);
            return found;
        }
    }

    // The switches of Body Setup, for all projects.
    internal static class BodySetupOptions
    {
        private const string kGuessBones = "YanK.Yasp.BodySetup.GuessBones";
        private const string kShowShapes = "YanK.Yasp.BodySetup.ShowShapes";

        public static bool GuessBones
        {
            get => EditorPrefs.GetBool(kGuessBones, true);
            set => EditorPrefs.SetBool(kGuessBones, value);
        }

        public static bool ShowShapes
        {
            get => EditorPrefs.GetBool(kShowShapes, true);
            set => EditorPrefs.SetBool(kShowShapes, value);
        }
    }
}
