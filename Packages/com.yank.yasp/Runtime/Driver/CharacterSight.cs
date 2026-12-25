using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace YanK.Yasp
{
    // Whether anyone has seen a character lately: any renderer below the object at the top of it, by any camera, also the one of the
    // Scene view and those that draw shadows. A character without renderers counts as seen. Also whether it is animated meanwhile.
    [NoAutoStaticsCleanup]
    internal sealed class CharacterSight
    {
        // How long nobody has to see it.
        public const float kHiddenSeconds = 0.5f;

        // Parts of a whole that are a multiple of this apart are spread evenly over it.
        private const float kGoldenRatio = 0.618034f;

        private readonly Transform _top;
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Animator> _animators = new List<Animator>();
        private readonly List<Animation> _animations = new List<Animation>();
        private bool _found;

        // While it isn't seen, renderers, Animators and Animations are looked for again after kHiddenSeconds, as some may have been added.
        private float _sinceFound;
        private float _unseen;

        // The first time that renderers are looked for again comes earlier by a part of kHiddenSeconds, so that characters that are hidden
        // at the same time don't all look for them in the same frame. Each new one gets the next part.
        private static float s_nextPart;
        private readonly float _headStart;

        public CharacterSight(Transform top)
        {
            _top = top;
            s_nextPart = (s_nextPart + kGoldenRatio) % 1f;
            _headStart = s_nextPart * kHiddenSeconds;
        }

        // Unity says after it has drawn a frame. Tests replace it.
        internal static Func<Renderer, bool> IsSeen { get; set; } = renderer => renderer.isVisible;

        public bool IsHidden => _unseen > kHiddenSeconds;

        // Once in every frame where something asks. Time only counts while it is asked.
        public void Look(float deltaTime)
        {
            if (!_found)
            {
                Find();
                _sinceFound = _headStart;
            }
            bool? seen = Check();
            if (seen != true)
            {
                _sinceFound += deltaTime;
                if (_sinceFound >= kHiddenSeconds)
                {
                    Find();
                    seen = Check();
                }
            }
            _unseen = seen == false ? _unseen + deltaTime : 0f;
        }

        // Without anything asking, the time starts again, and what was found is only good for as long as while it isn't seen.
        public void Forget(float deltaTime)
        {
            _unseen = 0f;
            _sinceFound += deltaTime;
            if (_sinceFound >= kHiddenSeconds) _found = false;
        }

        // Whether the Culling Mode of what animates the character says that its bones stay as they are while nobody sees it. Only for
        // characters that are about to be skipped. False with any that is Always Animate, and also without any: a script can move the bones
        // then. What is switched off doesn't count.
        public bool IsAnimationCulled()
        {
            if (!_found) Find();
            bool any = false;
            foreach (Animator animator in _animators)
            {
                if (animator == null || !animator.isActiveAndEnabled) continue;
                if (animator.cullingMode == AnimatorCullingMode.AlwaysAnimate) return false;
                any = true;
            }
            foreach (Animation animation in _animations)
            {
                if (animation == null || !animation.isActiveAndEnabled) continue;
                if (animation.cullingType == AnimationCullingType.AlwaysAnimate) return false;
                any = true;
            }
            return any;
        }

        // For a block that takes over from another one, if it is the same character. Renderers are looked for again, as it may have changed.
        public void ContinueFrom(CharacterSight other)
        {
            if (ReferenceEquals(_top, other._top)) _unseen = other._unseen;
        }

        private void Find()
        {
            _found = true;
            _sinceFound = 0f;
            if (_top != null)
            {
                _top.GetComponentsInChildren(true, _renderers);
                _top.GetComponentsInChildren(true, _animators);
                _top.GetComponentsInChildren(true, _animations);
            }
            else
            {
                _renderers.Clear();
                _animators.Clear();
                _animations.Clear();
            }
        }

        // Null if there is no renderer.
        private bool? Check()
        {
            bool any = false;
            foreach (Renderer renderer in _renderers)
            {
                if (renderer == null) continue;
                if (IsSeen(renderer)) return true;
                any = true;
            }
            return any ? false : (bool?)null;
        }
    }
}
