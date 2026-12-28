using System;
using System.Collections.Generic;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Runs everything in the scene: one block for each object at the top of a scene that has something to simulate below it, or for several
    // of them that need each other.
    //
    // A frame: find what changed and build those blocks again, read all transforms, simulate, write all transforms. The main
    // thread waits only once, at the end. Without any components this isn't in the player loop at all.
    internal sealed class SimulationDriver : ISimulationDriver
    {
        // Chains and constraints, also those that were never enabled but are below a known root.
        private readonly Dictionary<YaspComponent, Member> _members = new Dictionary<YaspComponent, Member>();

        private sealed class Collider
        {
            public readonly YaspCollider Component;

            // Between OnEnable and OnDisable.
            public bool Enabled;

            // When FindChanges last looked.
            public bool WasEnabled;
            public bool WasGlobal;

            public Collider(YaspCollider component) => Component = component;
        }

        // Only those that were enabled at some time. Chains know the others.
        private readonly Dictionary<YaspCollider, Collider> _colliders = new Dictionary<YaspCollider, Collider>();


        private readonly Dictionary<Transform, SceneRoot> _rootOf = new Dictionary<Transform, SceneRoot>();
        private readonly List<SceneRoot> _roots = new List<SceneRoot>();

        // Of the roots, in the same order.
        private readonly List<SceneGroup> _groups = new List<SceneGroup>();
        private readonly RestPoses _rest = new RestPoses();
        private readonly SceneWinds _sceneWinds = new SceneWinds();
        private readonly LoopRunner _loop;

        private YaspSettings _settings;

        private Action _afterSimulate;

        // One for each handler in it, so that a frame doesn't have to ask for them. Null: not known yet.
        private Delegate[] _handlers;

        // Members that will tell when they are destroyed.
        private int _membersToWaitFor;
        private bool _advancing;

        // Colliders that were switched on or off since the last frame.
        private readonly HashSet<YaspCollider> _switched = new HashSet<YaspCollider>();

        // Only used within one method, but kept so that they don't have to be allocated again.
        private readonly List<LiveBlock> _running = new List<LiveBlock>();
        private readonly List<Member> _moving = new List<Member>();
        private readonly List<YaspComponent> _found = new List<YaspComponent>();
        private readonly List<YaspCollider> _movedGlobals = new List<YaspCollider>();
        private readonly List<LiveBlock> _replaced = new List<LiveBlock>();
        private readonly HashSet<SceneRoot> _searched = new HashSet<SceneRoot>();

        public SimulationDriver()
        {
            _loop = new LoopRunner(() => Timing, () => Advance(DeltaTime));
            Hands = new Hands(chain => FindBlock(chain), ListBlocks, true);

            // Builds load the settings before anything else. The editor may not have loaded them, so it sets them itself.
            foreach (YaspSettings settings in Resources.FindObjectsOfTypeAll<YaspSettings>()) _settings = settings;
        }

        public event Action AfterSimulate
        {
            add
            {
                _afterSimulate += value;
                _handlers = null;
            }
            remove
            {
                _afterSimulate -= value;
                _handlers = null;
            }
        }

        public YaspSettings Settings
        {
            set => _settings = value;
        }

        // The settings can be missing, or be deleted at any time.
        private SimulationTiming Timing => _settings != null ? _settings.Timing : default;

        private StepRule StepRule => _settings != null ? _settings.StepRule : StepRule.Default;

        // Whether every component that was ever switched on is gone.
        private bool IsEmpty => _membersToWaitFor == 0 && _colliders.Count == 0;

        private float DeltaTime
        {
            get
            {
                bool unscaled = _settings != null && _settings.Clock == SimulationClock.Unscaled;
                float time = unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                // Bones keep their pose when the time makes no sense.
                return time > 0f && time < float.PositiveInfinity ? time : 0f;
            }
        }

        public void Enabled(YaspComponent component)
        {
            if (component is YaspCollider collider)
            {
                if (!_colliders.TryGetValue(collider, out Collider known)) _colliders.Add(collider, known = new Collider(collider));
                known.Enabled = true;
                _switched.Add(collider);
            }
            else
            {
                if (!_members.TryGetValue(component, out Member member)) member = Register(component);
                if (!member.WasEnabled) _membersToWaitFor++;
                member.WasEnabled = true;
                member.Enabled = true;
                member.SwitchedOn = true;
                if (component is YaspChain chain) TakeRestPose(member, chain);
            }
            _loop.Start();
        }

        public void Disabled(YaspComponent component)
        {
            if (component is YaspCollider collider)
            {
                _switched.Add(collider);
                if (_colliders.TryGetValue(collider, out Collider known)) known.Enabled = false;
            }
            if (!_members.TryGetValue(component, out Member member)) return;
            member.Enabled = false;
            if (!(component is YaspChain chain)) return;
            Hands.Disabled(chain, chain.ResetOnDisable);
            if (chain.ResetOnDisable) member.Home?.Block?.PutIntoRestPose(chain, _rest);
            member.IsFrozen = !chain.ResetOnDisable;
            chain.SetOutputs(chain.ResetOnDisable ? default : chain.Outputs);
        }

        public void Destroyed(YaspComponent component)
        {
            if (component is YaspCollider collider)
            {
                _colliders.Remove(collider);
                _switched.Remove(collider);
                Globals.Remove(collider);
                RebuildUsersOf(collider);
            }
            else if (_members.TryGetValue(component, out Member member))
            {
                if (member.WasEnabled) _membersToWaitFor--;
                if (component is YaspChain chain) Hands.Forget(chain);
                Forget(member);
            }
            // There may be no next frame to clean up in. If there is one, it still sends the events, for example that a hand let go.
            if (IsEmpty) Clear(true);
        }

        // See LoopRunner.
        internal void CheckLoop() => _loop.Check();

        public void Simulate(float deltaTime)
        {
            if (Timing != SimulationTiming.Manual)
                throw new InvalidOperationException("YASP simulates by itself. Set its timing to Manual to do it from a script.");
            Advance(deltaTime);
        }

        public void Dispose()
        {
            Clear(false);
            _afterSimulate = null;
            _handlers = null;
        }

        internal SceneGlobals Globals { get; } = new SceneGlobals();

        // Everything that holds or poses chains.
        internal Hands Hands { get; }

        // All YASP Winds that are switched on. They add and remove themselves, so this stays when everything else is cleared.
        internal List<YaspWind> Winds { get; } = new List<YaspWind>();

        // The block that simulates a chain or constraint. Null before its first frame and while it has nothing to control.
        internal LiveBlock FindBlock(YaspComponent component) =>
            _members.TryGetValue(component, out Member member) ? member.Home?.Block : null;

        // Those that it knows, also if they are switched off now, whose root is the object or below it. All of them for null.
        internal void FindChains(Transform below, List<YaspChain> chains)
        {
            foreach (YaspComponent component in _members.Keys)
            {
                if (!(component is YaspChain chain) || chain == null) continue;
                Transform root = chain.Subject;
                if (below == null || (root != null && root.IsChildOf(below))) chains.Add(chain);
            }
        }

        private void ListBlocks(List<LiveBlock> blocks)
        {
            foreach (SceneGroup group in _groups)
                if (group.Block != null) blocks.Add(group.Block);
        }

        // Keeps events: the next Advance sends those that are left, and then leaves the loop.
        private void Clear(bool keepsEvents)
        {
            Hands.Clear(keepsEvents);
            if (!Hands.HasEvents) _loop.Stop();
            foreach (SceneGroup group in _groups) group.Block?.Dispose();
            foreach (Member member in _members.Values) _rest.Release(member);
            _members.Clear();
            _colliders.Clear();
            _switched.Clear();
            Globals.Dispose();
            _rootOf.Clear();
            _roots.Clear();
            _groups.Clear();
            _running.Clear();
            _membersToWaitFor = 0;
        }

        private void Advance(float deltaTime)
        {
            if (_advancing) throw new InvalidOperationException("YASP is already simulating.");
            _advancing = true;
            try
            {
                if (FindChanges()) Rebuild();
                Hands.Prepare();
                RunBlocks(deltaTime);
                foreach (LiveBlock block in _running) block.ShareOutputs();
                Hands.SendEvents();
                CallHandlers();
                // Only the events were left, see Clear. The handlers can have added something, or caused more events.
                if (IsEmpty && !Hands.HasEvents) _loop.Stop();
            }
            finally
            {
                _advancing = false;
            }
        }

        // One that throws doesn't stop the others. Those that are added or removed meanwhile count from the next time on.
        private void CallHandlers()
        {
            if (_afterSimulate == null) return;
            Delegate[] handlers = _handlers ??= _afterSimulate.GetInvocationList();
            foreach (Delegate handler in handlers)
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

        private void RunBlocks(float deltaTime)
        {
            _running.Clear();
            try
            {
                ScheduleBlocks(deltaTime);
            }
            finally
            {
                // When a block throws, those before it are already running.
                using (FrameMarkers.Wait.Auto())
                    foreach (LiveBlock block in _running) block.Complete();
            }
        }

        // Each block starts as soon as it is prepared, so that the workers have something to do meanwhile. Preparing the others still finds
        // the scene as it was before the frame, as nothing is written until all of them have read.
        private void ScheduleBlocks(float deltaTime)
        {
            StepRule stepRule = StepRule;
            JobHandle reads = default;

            // Blocks need the last places of those that others move, so all of them have to be prepared before any starts. See ShareGlobals.
            bool hasGlobals = Globals.Count > 0;
            using (FrameMarkers.Prepare.Auto())
            {
                if (Winds.Count > 0) _sceneWinds.Read(Winds);
                foreach (SceneGroup group in _groups)
                {
                    if (group.Block == null) continue;
                    if (_switched.Count > 0) group.Block.UpdateColliders(_switched);
                    if (group.Block.GlobalsChanged) group.Block.FindIgnoredGlobals(Globals);
                    if (!group.Block.Prepare(stepRule, deltaTime, skipsHidden: true)) continue;
                    _running.Add(group.Block);
                    if (hasGlobals) continue;
                    reads = JobHandle.CombineDependencies(reads, group.Block.ScheduleSimulation(deltaTime, default));
                    JobHandle.ScheduleBatchedJobs();
                }
                _switched.Clear();
                if (hasGlobals)
                {
                    Globals.TakeSettings();
                    foreach (LiveBlock block in _running) block.ShareGlobals(Globals);
                }
            }

            using (FrameMarkers.Schedule.Auto())
            {
                if (hasGlobals && _running.Count > 0)
                {
                    JobHandle globals = Globals.ScheduleRead(out reads);
                    foreach (LiveBlock block in _running)
                        reads = JobHandle.CombineDependencies(reads, block.ScheduleSimulation(deltaTime, globals));
                }
                foreach (LiveBlock block in _running) block.ScheduleWrite(reads);
                JobHandle.ScheduleBatchedJobs();
            }
        }

        // Whether any block has to be built again.
        private bool FindChanges()
        {
            using ProfilerMarker.AutoScope marker = FrameMarkers.Check.Auto();
            foreach (Collider collider in _colliders.Values)
            {
                bool hasMoved = (collider.Component.TakeChanges() & ComponentChanges.References) != 0;
                if (hasMoved) RebuildUsersOf(collider.Component);
                bool isGlobal = collider.Component.IsGlobal, wasGlobal = collider.WasGlobal;
                if ((isGlobal || wasGlobal) && (hasMoved || isGlobal != wasGlobal || collider.Enabled != collider.WasEnabled)) UpdateGlobal(collider);
                collider.WasGlobal = isGlobal;
                collider.WasEnabled = collider.Enabled;
            }
            Globals.FindMoved(_movedGlobals);
            foreach (YaspCollider collider in _movedGlobals) UpdateGlobal(_colliders[collider]);
            _movedGlobals.Clear();

            bool found = false;
            foreach (Member member in _members.Values)
            {
                member.Changes = member.Component.TakeChanges();
                // New components always say that. They haven't moved anything yet, but can go on from where another one has left the bones.
                if (TakesOver(member)) member.Changes &= ~ComponentChanges.Reset;
                if (!member.Enabled && !member.IsNew && (member.Changes & ComponentChanges.Reset) != 0) member.StartsAtRest = true;
                // Unity doesn't tell when a component is destroyed that was never on.
                bool isDestroyed = !member.WasEnabled && member.Component == null;
                if ((member.Changes & ComponentChanges.References) == 0 && !isDestroyed) continue;
                // Without a home, it may have got something to control now.
                if (member.Home != null) member.Home.NeedsRebuild = true;
                found = true;
            }
            foreach (SceneGroup group in _groups)
            {
                if (!group.NeedsRebuild && group.Block != null) group.NeedsRebuild = group.Block.IsOutdated();
                found |= group.NeedsRebuild;
            }
            return found;
        }

        private void RebuildUsersOf(YaspCollider collider)
        {
            foreach (SceneGroup group in _groups)
                if (group.Block != null && group.Block.Uses(collider)) group.NeedsRebuild = true;
        }

        // Only the character that the collider belongs to may have to be built again, and only if one of its components moves it. All others
        // only use SceneGlobals.
        private void UpdateGlobal(Collider collider)
        {
            YaspCollider component = collider.Component;
            Globals.Remove(component);
            Transform subject = component.IsGlobal && !component.IsFromNewerVersion ? component.Subject : null;
            if (subject != null && collider.Enabled) Globals.Add(component);
            SceneGroup home = subject != null && _rootOf.TryGetValue(subject.root, out SceneRoot root) ? root.Group : null;
            foreach (SceneGroup group in _groups)
            {
                if (group.Block == null) continue;
                bool isBelow = group == home;
                if ((isBelow && group.Block.Controls(subject)) != group.Block.HasMovedGlobal(component)) group.NeedsRebuild = true;
                if (isBelow || group.Block.Uses(component)) group.Block.GlobalsChanged = true;
            }
        }

        private void Rebuild()
        {
            using ProfilerMarker.AutoScope marker = FrameMarkers.Rebuild.Auto();
            foreach (SceneGroup group in _groups) group.Block?.KeepRestPoses(_rest);

            // Objects can have moved to another root, with everything that controls them.
            _moving.Clear();
            foreach (Member member in _members.Values)
                if (member.Home == null || member.Home.NeedsRebuild) _moving.Add(member);
            foreach (Member member in _moving)
            {
                if (member.Component == null)
                {
                    Forget(member);
                    continue;
                }
                LiveBlock block = member.Home?.Block;
                FindHome(member);
                TakeNewPlace(member, block);
            }
            _moving.Clear();
            FindGroups();

            // The old ones stay until every new one has taken over from them, because a chain can go from one to another, and characters can
            // come together or go apart.
            foreach (SceneGroup group in _groups)
            {
                if (!group.NeedsRebuild) continue;
                group.Block = group.Roots.Exists(root => root.Members.Count > 0) ? Build(group) : null;
            }
            BlockHistory history = _replaced.Count > 1 ? new BlockHistory(_replaced) : null;
            foreach (SceneGroup group in _groups)
                if (group.NeedsRebuild) group.Block?.ContinueFrom(history != null ? history.FindFor(group.Block) : _replaced);
            foreach (LiveBlock old in _replaced) old.PutBackBones(IsMoved);
            foreach (LiveBlock old in _replaced) old.Dispose();
            _replaced.Clear();

            foreach (SceneGroup group in _groups) group.NeedsRebuild = false;
            for (int i = _roots.Count - 1; i >= 0; i--)
            {
                if (_roots[i].Members.Count > 0) continue;
                _groups.Remove(_roots[i].Group);
                _rootOf.Remove(_roots[i].Object);
                _roots.RemoveAt(i);
            }
        }

        // Which roots need the same block now. Every block that is replaced goes to _replaced.
        private void FindGroups()
        {
            // Looking below a root can find components that nobody knew, and with them more that belongs together.
            _searched.Clear();
            do
            {
                foreach (SceneRoot root in _roots)
                {
                    if (!root.NeedsRebuild || !_searched.Add(root)) continue;
                    FindMembers(root);
                    SceneLinks.Find(root);
                }
            }
            while (SceneLinks.Group(_roots));
            _searched.Clear();

            foreach (SceneGroup group in _groups)
                if (group.Block != null && (group.NeedsRebuild || group.Roots[0].Group != group)) _replaced.Add(group.Block);
            _groups.Clear();
            foreach (SceneRoot root in _roots)
                if (root.Group.Roots[0] == root) _groups.Add(root.Group);
        }

        private bool IsMoved(Transform bone) =>
            _rootOf.TryGetValue(bone.root, out SceneRoot root) && root.Block != null && root.Block.IsMovedByAnother(bone, null);

        // Null if the description turns out to be wrong. That is a bug, but the other characters should still move.
        private LiveBlock Build(SceneGroup group)
        {
            try
            {
                var tops = new List<Transform>(group.Roots.Count);
                var components = new List<YaspComponent>();
                foreach (SceneRoot root in group.Roots)
                {
                    tops.Add(root.Object);
                    foreach (Member member in root.Members)
                    {
                        // It may control something else now, or have got new bones.
                        _rest.Keep(member, ObjectsBelow(member.Component));
                        member.IsNew = false;
                        components.Add(member.Component);
                    }
                    components.AddRange(root.Globals);
                }
                SceneDescription description = SceneDescriptionBuilder.Build(tops, components, _rest.All);
                return new LiveBlock(group.Roots, description, _members) { Winds = Winds, SharedWinds = _sceneWinds };
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, group.Roots[0].Object);
                return null;
            }
        }

        // The pose that the bones have now, except for those that another chain is moving, and for those that a chain has left there when it was
        // switched off: see ChainEvents. This is for switching clothes on, so the block has to stay.
        private void TakeRestPose(Member member, YaspChain chain)
        {
            LiveBlock block = member.Home?.Block;
            foreach (Transform bone in member.Bones)
            {
                if (bone == null) continue;
                if (block != null && (block.IsMovedByAnother(bone, member) || block.KeepRestPose(bone, chain.BonesAreAnimated, _rest))) continue;
                if (_rest.Take(bone, out LocalPose pose) && block != null) _rest.Set(bone, block.SetRestPose(bone, pose));
            }
        }

        // events.md, E3. The first bone of a chain rests where it was put when it got another parent. So does the one of a new chain, like a hat
        // on a head, that something has put in its place after the chain was switched on. An animation that was already running doesn't know
        // new objects. Without that character, or in the same frame as a new one, nobody knows whether it was an animation.
        private void TakeNewPlace(Member member, LiveBlock block)
        {
            if (!(member.Component is YaspChain chain)) return;
            Transform root = chain.Subject;
            bool isKnown = ReferenceEquals(root, member.Root);
            bool isPlaced = isKnown && root != null && (ReferenceEquals(root.parent, member.RootParent)
                ? member.Enabled && member.IsNew && member.Home.Block != null && !TakesOver(member)
                : member.Enabled || member.IsFrozen);
            LookAtRoot(member);
            if (!isPlaced) return;
            LocalPose shown = TransformLink.ReadLocal(root);
            if (shown.IsFinite) _rest.Set(root, block != null ? block.TakeNewParent(chain, shown) : shown);
        }

        // Whether it is a new chain on bones that another one has left where they are. They still swing back to the rest pose from before that.
        private static bool TakesOver(Member member) =>
            member.IsNew && member.Component is YaspChain chain && member.Home?.Block != null && member.Home.Block.IsFrozen(chain.Subject);

        private static void LookAtRoot(Member member)
        {
            if (!(member.Component is YaspChain chain)) return;
            member.Root = chain.Subject;
            member.RootParent = member.Root != null ? member.Root.parent : null;
        }

        private Member Register(YaspComponent component)
        {
            Member member = Add(component);
            FindHome(member);
            return member;
        }

        private Member Add(YaspComponent component)
        {
            var member = new Member(component);
            LookAtRoot(member);
            _members.Add(component, member);
            _rest.Keep(member, ObjectsBelow(component));
            return member;
        }

        private void Forget(Member member)
        {
            // Nobody comes back for its bones. A block can still have it until the next frame.
            member.IsFrozen = false;
            _rest.Release(member);
            member.MoveTo(null);
            _members.Remove(member.Component);
        }

        private void FindHome(Member member)
        {
            Transform subject = member.Component.Subject;
            if (subject == null)
            {
                member.MoveTo(null);
                return;
            }
            Transform top = subject.root;
            if (!_rootOf.TryGetValue(top, out SceneRoot root))
            {
                root = new SceneRoot(top);
                _rootOf.Add(top, root);
                _roots.Add(root);
                _groups.Add(root.Group);
            }
            member.MoveTo(root);
        }

        // Also those that are switched off. Then switching them on doesn't build anything, and other chains leave their bones alone.
        private void FindMembers(SceneRoot root)
        {
            root.Globals.Clear();
            if (root.Object == null) return;
            Globals.FindIn(root.Object, root.Globals);
            root.Object.GetComponentsInChildren(true, _found);
            foreach (YaspComponent component in _found)
            {
                if (component is YaspCollider { IsGlobal: true } collider && !Globals.Contains(collider)) root.Globals.Add(collider);
                if (component is YaspCollider || _members.ContainsKey(component)) continue;
                Transform subject = component.Subject;
                if (subject == null || subject.root != root.Object) continue;
                Add(component).MoveTo(root);
                // Everything is read now. In the editor, new components always say that they have changed.
                component.TakeChanges();
            }
            _found.Clear();
        }

        // Everything that the component could move, also what a chain leaves out now, as that can change.
        private static List<Transform> ObjectsBelow(YaspComponent component)
        {
            var objects = new List<Transform>();
            if (component.Subject == null) return objects;
            objects.Add(component.Subject);
            if (!(component is YaspChain)) return objects;
            for (int i = 0; i < objects.Count; i++)
                for (int k = 0; k < objects[i].childCount; k++) objects.Add(objects[i].GetChild(k));
            return objects;
        }
    }
}
