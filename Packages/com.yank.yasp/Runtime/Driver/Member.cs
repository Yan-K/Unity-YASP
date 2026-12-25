using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    // A chain or constraint that the driver knows.
    internal sealed class Member
    {
        public readonly YaspComponent Component;

        // The objects whose rest pose is kept for it.
        public List<Transform> Bones = new List<Transform>();

        // Of a chain: its first bone, and what that hung from when the driver last looked, right before the block was built.
        public Transform Root;
        public Transform RootParent;

        // It hasn't been in any block yet.
        public bool IsNew = true;

        // Between OnEnable and OnDisable.
        public bool Enabled;

        // Since its last frame, also if it was off for less than a frame.
        public bool SwitchedOn;

        // Unity only calls OnDestroy for components that were enabled at some time.
        public bool WasEnabled;

        // Since the last frame.
        public ComponentChanges Changes;

        public Member(YaspComponent component) => Component = component;

        // Nothing tells when an animation changes Active.
        public bool IsRunning => Enabled && !(Component is YaspConstraint { Active: false });

        // Null while there is nothing it could control.
        public SceneRoot Home { get; private set; }

        public void MoveTo(SceneRoot home)
        {
            if (home == Home) return;
            if (Home != null)
            {
                Home.Members.Remove(this);
                Home.NeedsRebuild = true;
            }
            Home = home;
            if (home == null) return;
            home.Members.Add(this);
            home.NeedsRebuild = true;
        }
    }
}
