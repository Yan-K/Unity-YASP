using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Jobs;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Simulates everything below one object at the top of a scene, with the same blocks as the driver. Nothing in Edit Mode tells when
    // components are enabled, so this looks at them in every frame. Nobody else hears about it: ChainOutputs stay 0, no Animator gets
    // any, and BeforeSimulate and AfterSimulate aren't called.
    internal sealed class PreviewSimulation : IDisposable
    {
        private readonly SceneRoot _root;
        private readonly List<Transform> _bones = new List<Transform>();

        // All in the scene, as any of them can start to control something below the root.
        private Dictionary<YaspComponent, Member> _members = new Dictionary<YaspComponent, Member>();
        private readonly List<YaspCollider> _colliders = new List<YaspCollider>();

        // Those of them that were global when the block was built.
        private readonly HashSet<YaspCollider> _global = new HashSet<YaspCollider>();

        // Also those of other characters. They only move when the user moves them.
        private readonly SceneGlobals _globals = new SceneGlobals();
        private readonly List<YaspCollider> _moved = new List<YaspCollider>();

        // All YASP Winds that can blow here, also those that are switched off. Looked for again when any is added or changed.
        private readonly List<YaspWind> _winds = new List<YaspWind>();
        private int _windEdits;

        private LiveBlock _block;

        public PreviewSimulation(Transform root)
        {
            _root = new SceneRoot(root);
            Hands = new Hands(chain => _block != null && _block.IndexOf(chain) >= 0 ? _block : null, blocks =>
            {
                if (_block != null) blocks.Add(_block);
            }, false);
        }

        // The objects that something moves. Those of components that are switched off can be moved by the user.
        public IReadOnlyList<Transform> Bones => _bones;

        // What holds or poses the chains of the preview. Nobody hears about it, and it is gone when the preview stops.
        public Hands Hands { get; }

        // Whether the simulation has to be built again. Comes once in every frame, before Run.
        public bool FindChanges()
        {
            bool found = _block == null || _block.IsOutdated();
            foreach (Member member in _members.Values)
            {
                member.Changes = member.Component == null ? ComponentChanges.References : member.Component.TakeChanges();
                found |= (member.Changes & ComponentChanges.References) != 0;
            }
            // What was switched on or off since the last Run takes over its objects, or leaves them alone.
            foreach (Member member in _root.Members) found |= member.Component != null && member.Component.IsRunning != member.Enabled;
            foreach (YaspCollider collider in _colliders)
                found |= collider == null || (collider.TakeChanges() & ComponentChanges.References) != 0 || collider.IsGlobal != _global.Contains(collider);
            _globals.FindMoved(_moved);
            found |= _moved.Count > 0;
            _moved.Clear();
            return found;
        }

        // Carries on with the motion of the last one. Originals: poses from before the preview moved anything, the rest is in the scene.
        // The scene has to show them too, as some constraints read their target again.
        public void Build(IReadOnlyDictionary<Transform, LocalPose> originals)
        {
            FindComponents();
            List<YaspComponent> components = _root.Members.Select(member => member.Component).Concat(_global).ToList();
            var block = new LiveBlock(_root, SceneDescriptionBuilder.Build(_root.Object, components, originals), _members) { Winds = _winds };
            if (_block != null)
            {
                block.ContinueFrom(_block, true);
                _block.Dispose();
            }
            _block = block;
            _globals.Dispose();

            _bones.Clear();
            HashSet<int> moved = FindMoved(block.Description.Simulation);
            for (int i = 0; i < block.Description.Nodes.Count; i++)
                if (block.Description.Nodes[i] != null && moved.Contains(i)) _bones.Add(block.Description.Nodes[i]);
        }

        // The nodes that something moves which is switched on. NodeFlags.Written also has those of the others.
        private static HashSet<int> FindMoved(SimDescription description)
        {
            var moved = new HashSet<int>();
            foreach (ChainDescription chain in description.Chains)
                if (chain.Active) moved.UnionWith(chain.Nodes);
            foreach (ConstraintDescription constraint in description.Constraints)
                if (constraint.Active) moved.Add(constraint.Target);
            return moved;
        }

        // Reads the scene and writes the next poses to it.
        public void Run(float deltaTime, StepRule stepRule)
        {
            foreach (Member member in _members.Values) member.Enabled = member.Component.IsRunning;
            if (_windEdits != YaspWind.Edits) FindWinds();
            Hands.Prepare();
            _block.UpdateColliders();
            SwitchGlobals();
            if (_block.GlobalsChanged) _block.FindIgnoredGlobals(_globals);
            if (!_block.Prepare(stepRule, deltaTime)) return;
            JobHandle read = default, globals = default;
            if (_globals.Count > 0)
            {
                _globals.TakeSettings();
                _block.ShareGlobals(_globals);
                globals = _globals.ScheduleRead(out read);
            }
            _block.ScheduleSimulation(deltaTime, JobHandle.CombineDependencies(read, _block.ScheduleRead()), globals);
            JobHandle.ScheduleBatchedJobs();
            _block.Complete();
        }

        // Whether an object is part of the character, or something outside that it depends on.
        public bool Uses(Transform obj)
        {
            if (obj.IsChildOf(_root.Object) || _globals.Uses(obj)) return true;
            return _block != null && (_block.Description.Nodes.Contains(obj) ||
                _root.Members.Exists(member => member.Component != null && member.Component.transform == obj) ||
                _block.Description.Colliders.Exists(collider => collider != null && collider.transform == obj));
        }

        public void Dispose()
        {
            Hands.Clear();
            _block?.Dispose();
            _block = null;
            _globals.Dispose();
        }

        private void SwitchGlobals()
        {
            foreach (YaspCollider collider in _global)
            {
                bool isOn = collider.IsRunning && !collider.IsFromNewerVersion && collider.Subject != null;
                if (isOn == _globals.Contains(collider)) continue;
                if (isOn) _globals.Add(collider);
                else _globals.Remove(collider);
                _block.GlobalsChanged = true;
            }
        }

        private void FindComponents()
        {
            var members = new Dictionary<YaspComponent, Member>();
            _colliders.Clear();
            _global.Clear();
            Scene own = _root.Object.gameObject.scene;
            foreach (GameObject top in FindTops())
            {
                foreach (YaspComponent component in top.GetComponentsInChildren<YaspComponent>(true))
                {
                    // Nothing in another scene can control something here, as Unity doesn't save references between scenes.
                    if (top.scene != own && !(component is YaspCollider)) continue;

                    // Undo brings back a deleted component as a new object that counts as equal to the old one.
                    bool isKnown = _members.TryGetValue(component, out Member member) && ReferenceEquals(member.Component, component);
                    // Whatever happened to the others so far is already part of this.
                    if (!isKnown) component.TakeChanges();
                    if (component is YaspCollider collider)
                    {
                        _colliders.Add(collider);
                        if (collider.IsGlobal) _global.Add(collider);
                    }
                    else members.Add(component, isKnown ? member : new Member(component));
                }
            }

            FindWinds();
            _root.Members.Clear();
            foreach (Member member in members.Values)
            {
                Transform subject = member.Component.Subject;
                if (subject != null && subject.root == _root.Object) _root.Members.Add(member);
            }
            _members = members;
        }

        private void FindWinds()
        {
            _windEdits = YaspWind.Edits;
            _winds.Clear();
            foreach (GameObject top in FindTops()) _winds.AddRange(top.GetComponentsInChildren<YaspWind>(true));
        }

        // The objects at the top of all open scenes, as winds and global colliders of all of them are there in Play Mode, those of its own
        // scene first. A prefab that is open is alone in its scene.
        private IEnumerable<GameObject> FindTops()
        {
            Scene own = _root.Object.gameObject.scene;
            foreach (GameObject top in own.GetRootGameObjects()) yield return top;
            if (EditorSceneManager.IsPreviewScene(own)) yield break;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || scene == own) continue;
                foreach (GameObject top in scene.GetRootGameObjects()) yield return top;
            }
        }
    }
}
