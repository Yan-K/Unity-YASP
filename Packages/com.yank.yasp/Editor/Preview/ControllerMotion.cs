using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace YanK.Yasp.Editor
{
    // Test Motion with an Animator Controller of the user. It plays on a copy of the bones in a scene of its own, so that whatever else
    // the controller animates, such as blend shapes or objects that switch on and off, never reaches the character. Only the poses of
    // the bones that its clips animate are copied over, and the preview puts those back. Without root motion: the character stays where
    // it is. Without scripts too: neither its State Machine Behaviours nor the events of its clips run.
    internal sealed class ControllerMotion : TestMotion
    {
        private readonly Transform _top;
        private readonly RuntimeAnimatorController _controller;

        // Below the top, in the order of the hierarchy.
        private readonly List<Transform> _all = new List<Transform>();
        private readonly List<Transform> _animated = new List<Transform>();
        private Avatar _avatar;

        // The copy of each animated one.
        private Transform[] _copies;
        private Scene _scene;
        private ControllerCopy _played;
        private PlayableGraph _graph;
        private float _playedTime;

        // Top: where the paths of the controller start, the object with the Animator. Its own pose stays.
        public ControllerMotion(Transform top, RuntimeAnimatorController controller)
        {
            _top = top;
            _controller = controller;
            FindBones();
        }

        public RuntimeAnimatorController Controller => _controller;

        public Transform Top => _top;

        // Only the bones that a clip of the controller animates, so that the others can still be moved during the preview.
        public override IReadOnlyList<Transform> Objects => _animated;

        // The object that plays an Animator Controller below a character: the character itself when it has an Animator, otherwise the
        // first one below it, otherwise the character.
        public static Transform TopOf(Transform character)
        {
            if (character == null || character.GetComponent<Animator>() != null) return character;
            Animator below = character.GetComponentInChildren<Animator>(true);
            return below != null ? below.transform : character;
        }

        protected override void Apply()
        {
            if (_animated.Count == 0 || _top == null) return;
            if (!_graph.IsValid()) Build();
            _graph.Evaluate(Mathf.Max(Time - _playedTime, 0f));
            _playedTime = Time;
            for (int i = 0; i < _animated.Count; i++)
                if (_animated[i] != null && _copies[i] != null) PreviewPoses.Write(_animated[i], PreviewPoses.Read(_copies[i]));
        }

        // The copy starts from the poses that the bones have without the preview. There can be other bones, clips or another Avatar now.
        protected override void OnRestart()
        {
            Clear();
            FindBones();
        }

        public override void Dispose() => Clear();

        private void Clear()
        {
            if (_graph.IsValid()) _graph.Destroy();
            if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
            _scene = default;
            _played?.Dispose();
            _played = null;
            _copies = null;
            _playedTime = 0f;
        }

        private void FindBones()
        {
            _all.Clear();
            _animated.Clear();
            if (_top == null) return;
            Animator animator = _top.GetComponent<Animator>();
            _avatar = animator != null ? animator.avatar : null;
            foreach (Transform obj in _top.GetComponentsInChildren<Transform>(true))
                if (obj != _top) _all.Add(obj);
            if (_controller != null) FindAnimated();
        }

        private void FindAnimated()
        {
            var animated = new HashSet<Transform>();
            var byName = new Dictionary<string, Transform>();
            foreach (Transform obj in _all)
                if (!byName.ContainsKey(obj.name)) byName.Add(obj.name, obj);
            foreach (AnimationClip clip in _controller.animationClips)
            {
                if (clip == null) continue;
                if (clip.humanMotion && _avatar != null && _avatar.isHuman)
                    foreach (HumanBone bone in _avatar.humanDescription.human)
                        if (bone.boneName != null && byName.TryGetValue(bone.boneName, out Transform found)) animated.Add(found);
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                {
                    if (binding.type != typeof(Transform) || string.IsNullOrEmpty(binding.path)) continue;
                    Transform found = _top.Find(binding.path);
                    if (found != null) animated.Add(found);
                }
            }
            foreach (Transform obj in _all)
                if (animated.Contains(obj)) _animated.Add(obj);
        }

        private void Build()
        {
            Clear();
            _scene = EditorSceneManager.NewPreviewScene();
            var top = new GameObject(_top.name) { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(top, _scene);
            var copies = new Dictionary<Transform, Transform> { { _top, top.transform } };
            foreach (Transform obj in _all)
            {
                if (obj == null || obj.parent == null || !copies.TryGetValue(obj.parent, out Transform parent)) continue;
                var copy = new GameObject(obj.name) { hideFlags = HideFlags.HideAndDontSave };
                copy.transform.SetParent(parent, false);
                copy.transform.localPosition = obj.localPosition;
                copy.transform.localRotation = obj.localRotation;
                copy.transform.localScale = obj.localScale;
                copies.Add(obj, copy.transform);
            }
            _copies = new Transform[_animated.Count];
            for (int i = 0; i < _animated.Count; i++) _copies[i] = _animated[i] != null && copies.TryGetValue(_animated[i], out Transform copy) ? copy : null;

            var animator = top.AddComponent<Animator>();
            animator.avatar = _avatar;
            animator.applyRootMotion = false;
            // Nothing here could receive them, which would be an error in the Console for each one.
            animator.fireEvents = false;
            // It has no renderers, which would otherwise count as not seen.
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _graph = PlayableGraph.Create("YASP Test Motion");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            AnimationPlayableOutput output = AnimationPlayableOutput.Create(_graph, "Test Motion", animator);
            _played = new ControllerCopy(_controller);
            output.SetSourcePlayable(AnimatorControllerPlayable.Create(_graph, _played.Played));
            _playedTime = Time;
            _graph.Evaluate(0f);
        }
    }
}
