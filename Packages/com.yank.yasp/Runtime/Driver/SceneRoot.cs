using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    // One object at the top of a scene, usually one character.
    internal sealed class SceneRoot
    {
        public readonly Transform Object;

        // The components that control something below it. They can be anywhere.
        public readonly List<Member> Members = new List<Member>();

        // The rest is only up to date while the block is built.
        // The global ones that could move with something below it.
        public readonly List<YaspCollider> Globals = new List<YaspCollider>();

        // What the members control. A chain also controls what is below.
        public readonly HashSet<Transform> Controlled = new HashSet<Transform>();

        // Objects below other roots that the members follow or touch. See SceneLinks.
        public readonly List<Transform> Links = new List<Transform>();

        public SceneRoot(Transform obj)
        {
            Object = obj;
            Group = new SceneGroup(this);
        }

        public SceneGroup Group { get; set; }

        // Null until the first frame.
        public LiveBlock Block => Group.Block;

        public bool NeedsRebuild
        {
            get => Group.NeedsRebuild;
            set => Group.NeedsRebuild = value;
        }
    }

    // Everything that is controlled below its roots is simulated together. Nearly always there is only one, see SceneLinks.
    internal sealed class SceneGroup
    {
        public readonly List<SceneRoot> Roots = new List<SceneRoot>();
        public bool NeedsRebuild = true;
        public LiveBlock Block;

        public SceneGroup(params SceneRoot[] roots) => Roots.AddRange(roots);

        // Whether nothing is switched on. A chain that is on but has no bones to move doesn't count as nothing, as it can get some.
        public bool IsIdle
        {
            get
            {
                foreach (SceneRoot root in Roots)
                    foreach (Member member in root.Members)
                        if (member.IsRunning) return false;
                return true;
            }
        }
    }
}
