using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using Object = UnityEngine.Object;

namespace YanK.Yasp
{
    // The simulation of one SceneGroup. It never changes when something is added or removed: a new one takes over from it.
    internal sealed class LiveBlock : IDisposable
    {
        // In meters. Floats are still exact to about a hundredth of a millimeter there.
        private const float kMaxDistanceFromOrigin = 64f;

        private struct Chain
        {
            public Member Member;
            public ChainOutputReader Outputs;
            public YaspChain Component;
            public bool Active;
            public bool BonesAreAnimated;
            public bool DetectsTeleports;

            // Its first bone.
            public Transform Root;

            // Whether Sim has a wind for it that isn't none.
            public bool HasWind;
            public LastWritten<ChainWind> Wind;

            // Whether it has run since it was switched on, here or in a block that this one carries on from.
            public bool Started;

            // As told to Sim.
            public bool Paused;

            // Whether Sim knows the pins of the component, apart from those that have changed since the last frame.
            public bool KnowsPins;

            // Whether the last PrepareChain has found nothing that can change by itself, apart from the wind and what Pauses asks for. See
            // IsSteady. Pauses and TeleportSpeed are from then. No speed counts as infinity.
            public bool WasSteady;
            public bool Pauses;
            public float TeleportSpeed;

            // The one of the component in the last frame, null if none. BaseNode is its node in Sim, or -1.
            public Transform Base;
            public int BaseNode;

            // Its Base in the block that this one carries on from, until its first frame in here.
            public Transform PastBase;

            // It got off another base in the last frame. Sim is only told about this one in the next frame.
            public bool ChangesBase;

            // Only with ChangesBase: it started or was brought along in that frame, so it has no speed in the world.
            public bool ChangesWithoutSpeed;

            // The highest world object of TransformLink that rides on the base, or -1. Its movement with the base isn't a jump.
            public int CarriedObject;

            // The place of its character in _tops.
            public int Top;

            // Where the base was in the last frame, if HasBaseLast.
            public bool HasBaseLast;
            public float3 BasePosition;
            public quaternion BaseRotation;
        }

        // Of chains. Nearly always only one of them moves a bone.
        private struct Bone
        {
            public int Node;
            public Member Chain;
        }

        private struct Constraint
        {
            public Member Member;
            public YaspConstraint Component;
            public bool Active;
        }

        private readonly Chain[] _chains;
        private readonly Constraint[] _constraints;
        private readonly ColliderFields[] _colliderFields;
        private readonly RotationReader[] _colliderRotations;
        private readonly LastWritten<ColliderSettings>[] _colliderSettings;

        // The place of each collider in the description.
        private readonly Dictionary<YaspCollider, int> _colliderPlaces = new Dictionary<YaspCollider, int>();
        private readonly Dictionary<Transform, Bone> _bones = new Dictionary<Transform, Bone>();
        private readonly List<(Transform Bone, Member Chain)> _sharedBones = new List<(Transform, Member)>();
        private readonly TransformLink _link;
        private readonly HierarchyWatch _watch = new HierarchyWatch();

        // See FindPlaces. Null until another block asks.
        private Dictionary<Transform, int> _places;

        // Nodes of the description. See FindMovedRoots.
        private readonly List<int> _movedRoots = new List<int>();

        // The object of each root, and whether anyone sees the character below it.
        private readonly Transform[] _tops;
        private readonly CharacterSight[] _sights;

        // One for each of Description.MovedGlobals: whether Sim knows where it was at the end of the last frame.
        private readonly bool[] _hasLastPose;

        // Something that moves with the character. Null if nothing is simulated.
        private readonly Transform _center;
        private float3 _origin;

        // Winds, once in each Prepare that needs them. Only without SharedWinds.
        private readonly SceneWinds _winds = new SceneWinds();
        private bool _hasReadWinds;

        private bool _inputsChanged = true;
        private bool _ranLastFrame;

        // Of the frame that Prepare was for, with those before it that were skipped.
        private float _deltaTime;
        private bool _skipped;
        private JobHandle _running;

        public LiveBlock(SceneRoot root, SceneDescription description, IReadOnlyDictionary<YaspComponent, Member> members)
            : this(new[] { root }, description, members) { }

        public LiveBlock(IReadOnlyList<SceneRoot> roots, SceneDescription description, IReadOnlyDictionary<YaspComponent, Member> members)
        {
            Description = description;
            _tops = new Transform[roots.Count];
            _sights = new CharacterSight[roots.Count];
            for (int i = 0; i < _tops.Length; i++)
            {
                _tops[i] = roots[i].Object;
                _sights[i] = new CharacterSight(_tops[i]);
            }
            _hasLastPose = new bool[description.MovedGlobals.Count];
            _chains = new Chain[description.Chains.Count];
            for (int i = 0; i < _chains.Length; i++)
            {
                YaspChain component = description.Chains[i].Component;
                ChainDescription chain = description.Simulation.Chains[i];
                _chains[i] = new Chain
                {
                    Member = members[component],
                    Component = component,
                    Root = description.Nodes[chain.Nodes[0]],
                    Active = chain.Active,
                    Top = Array.IndexOf(_tops, component.Subject.root)
                };
                foreach (int node in chain.Nodes)
                {
                    Transform bone = description.Nodes[node];
                    if (bone == null) continue;
                    _watch.Add(bone, true);
                    if (_bones.ContainsKey(bone)) _sharedBones.Add((bone, _chains[i].Member));
                    else _bones.Add(bone, new Bone { Node = node, Chain = _chains[i].Member });
                }
            }
            _constraints = new Constraint[description.Constraints.Count];
            for (int i = 0; i < _constraints.Length; i++)
            {
                YaspConstraint component = description.Constraints[i].Component;
                _constraints[i] = new Constraint
                {
                    Member = members[component],
                    Component = component
                };
            }

            _colliderFields = new ColliderFields[description.Colliders.Count];
            _colliderRotations = new RotationReader[description.Colliders.Count];
            _colliderSettings = new LastWritten<ColliderSettings>[description.Colliders.Count];
            for (int i = 0; i < description.Colliders.Count; i++) _colliderPlaces.Add(description.Colliders[i], i);

            foreach (Transform obj in description.Nodes)
                if (obj != null) _watch.Add(obj, false);

            // A chain without any bone to move is left out, but it can get one anywhere below its root.
            foreach (SceneRoot root in roots)
            {
                foreach (Member member in root.Members)
                {
                    if (!(member.Component is YaspChain left) || IndexOf(left) >= 0 || left.Subject == null) continue;
                    foreach (Transform obj in left.Subject.GetComponentsInChildren<Transform>(true)) _watch.Add(obj, true);
                }
            }

            if (_chains.Length > 0) _center = description.Nodes[description.Simulation.Chains[0].Nodes[0]];
            else if (_constraints.Length > 0) _center = description.Nodes[description.Simulation.Constraints[0].Target];
            if (_center != null && math.all(math.isfinite((float3)_center.position))) _origin = _center.position;

            Sim = new SimBlock(description.Simulation, _origin);

            // They are switched on in Prepare, if they don't carry on from another block.
            for (int i = 0; i < _constraints.Length; i++) Sim.SetConstraintActive(i, false);
            for (int i = 0; i < _chains.Length; i++) _chains[i].Outputs = new ChainOutputReader(Sim, i);
            _link = new TransformLink(Sim, description.Nodes);
            FindMovedRoots();
        }

        public SimBlock Sim { get; }

        // Its chains, constraints and colliders have the same numbers in Sim. Nodes need Sim.NodeIndex.
        public SceneDescription Description { get; }

        // Global colliders were added that a chain in here may have to leave out. See FindIgnoredGlobals.
        public bool GlobalsChanged { get; set; } = true;

        // All YASP Winds that can blow here, also those that are switched off. Read in Prepare. Null: none.
        public List<YaspWind> Winds { get; set; }

        // The same winds, for whoever has more than one block and reads them once in a frame for all of them. Null: this one does it.
        public SceneWinds SharedWinds { get; set; }

        // Also finds objects that were destroyed. Comes before anything else in a frame.
        public bool IsOutdated() => _watch.FindsChange();

        // Another block that this one carries on from.
        private struct Past
        {
            public LiveBlock Block;

            // This one replaces it. If not, only chains and constraints can have come from there.
            public bool SameRoot;

            // The number that each node of Sim, and each chain in here, had there. -1 for those that are new.
            public int[] Nodes;
            public int[] Chains;
        }

        // Before the first frame.
        public void ContinueFrom(LiveBlock other, bool sameRoot) => ContinueFrom(new[] { new Past { Block = other, SameRoot = sameRoot } });

        // From several, in any order. Characters come together in one block, and go apart again.
        public void ContinueFrom(IReadOnlyList<LiveBlock> others)
        {
            var pasts = new Past[others.Count];
            for (int i = 0; i < pasts.Length; i++)
                pasts[i] = new Past { Block = others[i], SameRoot = Array.Exists(_tops, top => Array.IndexOf(others[i]._tops, top) >= 0) };
            ContinueFrom(pasts);
        }

        private void ContinueFrom(Past[] pasts)
        {
            for (int i = 0; i < pasts.Length; i++)
            {
                FindSame(ref pasts[i]);
                _link.ContinueFrom(pasts[i].Block._link, pasts[i].Nodes, pasts[i].Block._ranLastFrame);
            }
            ContinueNodes(Array.FindAll(pasts, past => past.SameRoot));

            // These need to know where everything was in the last frame.
            foreach (Past past in pasts) ContinueConstraints(past);
            foreach (Past past in pasts) ContinueChains(past);
        }

        private void FindSame(ref Past past)
        {
            LiveBlock other = past.Block;
            Dictionary<Transform, int> places = other.FindPlaces();
            past.Nodes = new int[Sim.NodeCount];
            for (int i = 0; i < Description.Nodes.Count; i++)
                past.Nodes[Sim.NodeIndex(i)] = Description.Nodes[i] is Transform obj && places.TryGetValue(obj, out int place) ? place : -1;

            past.Chains = new int[_chains.Length];
            for (int i = 0; i < _chains.Length; i++)
            {
                past.Chains[i] = other.IndexOf(_chains[i].Component);
                if (past.Chains[i] < 0) continue;
                List<int> nodes = Description.Simulation.Chains[i].Nodes;
                List<int> otherNodes = other.Description.Simulation.Chains[past.Chains[i]].Nodes;
                if (ChainEvents.NewRootParentRestarts && HasMoved(nodes[0], other, otherNodes[0])) past.Chains[i] = -1;
                else MatchTips(nodes, other, otherNodes, past.Nodes);
            }
        }

        // The node in Sim of each object.
        private Dictionary<Transform, int> FindPlaces()
        {
            if (_places != null) return _places;
            _places = new Dictionary<Transform, int>();
            for (int i = 0; i < Description.Nodes.Count; i++)
                if (Description.Nodes[i] is Transform obj) _places.Add(obj, Sim.NodeIndex(i));
            return _places;
        }

        // Of the blocks that this one replaces.
        private void ContinueNodes(Past[] pasts)
        {
            if (pasts.Length == 0) return;
            foreach (Past past in pasts)
            {
                foreach (CharacterSight sight in _sights)
                    foreach (CharacterSight other in past.Block._sights) sight.ContinueFrom(other);
                Sim.ContinueFrom(past.Block.Sim, pasts.Length == 1 ? past.Nodes : NodesOnlyFrom(past, pasts));
                for (int i = 0; i < _hasLastPose.Length; i++) _hasLastPose[i] |= past.Block._ranLastFrame && past.Nodes[NodeOfGlobal(i)] >= 0;
            }
            _ranLastFrame = Array.TrueForAll(pasts, past => past.Block._ranLastFrame);
            _skipped = Array.Exists(pasts, past => past.Block._skipped);
            foreach (Past past in pasts) _deltaTime = Mathf.Max(_deltaTime, past.Block._deltaTime);
        }

        // Characters that weren't together can have had the same object. Each node goes on from the block that knew most about it.
        private int[] NodesOnlyFrom(in Past past, Past[] pasts)
        {
            var nodes = new int[Sim.NodeCount];
            for (int i = 0; i < nodes.Length; i++)
            {
                LiveBlock best = null;
                int most = -1;
                foreach (Past other in pasts)
                {
                    int known = other.Nodes[i] < 0 ? -1 : other.Block.KnowsAbout(other.Nodes[i]);
                    if (known <= most) continue;
                    most = known;
                    best = other.Block;
                }
                nodes[i] = best == null ? -1 : best == past.Block ? past.Nodes[i] : SimBlock.kElsewhere;
            }
            return nodes;
        }

        // How much a block knows about the last pose of a node in Sim. Only the one that moves an object knows where it ended up. The others
        // have seen it before that, and some of them only its pose in the world.
        private int KnowsAbout(int node)
        {
            NativeArray<NodeRecord> nodes = Sim.Data.Nodes;
            int known = (_ranLastFrame ? 4 : 0) + (nodes[node].Has(NodeFlags.WorldInput) ? 0 : 1);
            for (int i = node; i >= 0; i = nodes[i].Parent)
                if (nodes[i].Has(NodeFlags.Written)) return known + 2;
            return known;
        }

        private void ContinueConstraints(in Past past)
        {
            LiveBlock other = past.Block;
            for (int i = 0; i < _constraints.Length; i++)
            {
                YaspConstraint component = _constraints[i].Component;
                int same = Array.FindIndex(other._constraints, constraint => ReferenceEquals(constraint.Component, component));
                if (same < 0 || past.Nodes[Sim.NodeIndex(TargetOf(i))] != other.Sim.NodeIndex(other.TargetOf(same))) continue;
                Sim.ContinueConstraint(i, other.Sim, same, past.Nodes);
                if (!ReferenceEquals(ParentOf(TargetOf(i)), other.ParentOf(other.TargetOf(same)))) Sim.SetConstraintPose(i, ReadPose(i));
                _constraints[i].Active = other._constraints[same].Active;
                Sim.SetConstraintActive(i, _constraints[i].Active);
            }
        }

        private void ContinueChains(in Past past)
        {
            LiveBlock other = past.Block;
            for (int i = 0; i < _chains.Length; i++)
            {
                int same = past.Chains[i];
                if (same < 0) continue;
                if (!_chains[i].Active || !other._chains[same].Active)
                {
                    Sim.ContinueStoppedChain(i, other.Sim, same, past.Nodes);
                    continue;
                }
                ReadNewBones(Description.Simulation.Chains[i].Nodes, other, other.Description.Simulation.Chains[same].Nodes);
                Sim.ContinueChain(i, other.Sim, same, past.Nodes);
                _chains[i].Started = other._chains[same].Started;
                _chains[i].PastBase = other._chains[same].Base ?? other._chains[same].PastBase;
            }
        }

        // Everything that another block can carry on with. More than once for some.
        public void ListObjects(List<Object> objects)
        {
            objects.AddRange(_tops);
            foreach (Transform obj in Description.Nodes)
                if (!(obj is null)) objects.Add(obj);
            objects.AddRange(_link.WorldTransforms);
            foreach (Chain chain in _chains) objects.Add(chain.Component);
            foreach (Constraint constraint in _constraints) objects.Add(constraint.Component);
        }

        // See SceneDescription.FindMovedRoots. The others only rest somewhere else when they get another parent, see TakeNewParent.
        private void FindMovedRoots()
        {
            bool[] moved = Description.FindMovedRoots();
            var nodes = new List<int>();
            var rest = new List<LocalPose>();
            for (int i = 0; i < _chains.Length; i++)
            {
                if (!moved[i]) continue;
                int root = Description.Simulation.Chains[i].Nodes[0];
                Sim.SetRootMoves(i, true);
                if (_movedRoots.Contains(root)) continue;
                _movedRoots.Add(root);
                nodes.Add(Sim.NodeIndex(root));
                rest.Add(Description.Simulation.Nodes[root].Rest);
            }
            _link.SetMovedRoots(nodes, rest);
        }

        // Where the first bones of chains rest now. Comes before anything else needs their rest poses. Root: the node of the description of one
        // that something can have moved again since the last frame, or -1.
        public void KeepRestPoses(RestPoses rest, int root = -1)
        {
            for (int i = 0; i < _movedRoots.Count; i++)
            {
                Transform bone = Description.Nodes[_movedRoots[i]];
                if (!_link.TakeMovedRoot(i, _movedRoots[i] == root ? bone : null, out LocalPose pose)) continue;
                Description.Simulation.Nodes[_movedRoots[i]].Rest = pose;
                rest.Set(bone, pose);
            }
        }

        // For a chain whose first bone has just got another parent (events.md, E3): the pose that it rests in there, which is the one that it
        // was put in. If that was only so that it stays where it is in the world, the swing that it was shown with is taken out.
        public LocalPose TakeNewParent(YaspChain component, in LocalPose shown)
        {
            int index = IndexOf(component);
            if (index < 0) return shown;
            int descriptionNode = Description.Simulation.Chains[index].Nodes[0];
            int node = Sim.NodeIndex(descriptionNode);
            LocalPose written = _link.GetWritten(node);
            if (!ReferenceEquals(Description.Nodes[descriptionNode], component.Subject) || !written.IsFinite) return shown;
            LocalPose rest = component.BonesAreAnimated ? _link.GetAnimated(node) : Description.Simulation.Nodes[descriptionNode].Rest;
            PoseParts constrained = Sim.Data.Nodes[node].Constrained;
            LocalPose pose = shown;
            if ((constrained & PoseParts.Position) != 0) pose.Position = rest.Position;
            if ((constrained & PoseParts.Rotation) != 0 || MovedRoot.IsSame(shown.Rotation, written.Rotation)) pose.Rotation = rest.Rotation;
            else if (IsShownAsBefore(descriptionNode, written.Rotation))
                pose.Rotation = math.normalize(math.mul(math.mul(shown.Rotation, math.conjugate(written.Rotation)), rest.Rotation));
            _link.Replace(node, shown, pose);
            return pose;
        }

        // Whether the object still has the rotation in the world that the simulation gave it. What was above it can have turned since then.
        private bool IsShownAsBefore(int node, quaternion written)
        {
            const float kSameDegrees = 0.1f;
            Quaternion now = Description.Nodes[node].rotation;
            Transform parent = ParentOf(node);
            Quaternion above = parent != null ? parent.rotation : Quaternion.identity;
            return Quaternion.Angle(now, above * (Quaternion)written) < kSameDegrees ||
                Quaternion.Angle(now, Sim.GetOutputWorld(Sim.NodeIndex(node)).Rotation) < kSameDegrees;
        }

        public bool Uses(YaspCollider collider) => _colliderPlaces.ContainsKey(collider);

        public bool HasMovedGlobal(YaspCollider collider) =>
            _colliderPlaces.TryGetValue(collider, out int place) && Description.MovedGlobals.Contains(place);

        // Whether any component in here controls the object, or one above it, also one that is switched off.
        public bool Controls(Transform obj)
        {
            for (Transform t = obj; t != null; t = t.parent)
            {
                if (_bones.ContainsKey(t)) return true;
                for (int i = 0; i < _constraints.Length; i++)
                    if (ReferenceEquals(Description.Nodes[TargetOf(i)], t)) return true;
            }
            return false;
        }

        public int ChainCount => _chains.Length;

        public YaspChain ChainAt(int index) => _chains[index].Component;

        // Whether the chain was switched on in the last frame.
        public bool IsRunning(int chain) => _chains[chain].Active;

        // Whether it has been switched on since then. Until the next Prepare, its bones can still be where the character was before.
        public bool IsStarting(int chain) => _chains[chain].Member.Enabled && !_chains[chain].Active;

        // -1 if it isn't in here.
        public int IndexOf(YaspChain component)
        {
            for (int i = 0; i < _chains.Length; i++)
                if (ReferenceEquals(_chains[i].Component, component)) return i;
            return -1;
        }

        // The node in Sim where a hand holds the chain: the one of the bone, or of the end of a last bone. -1 if the chain hasn't got it.
        public int FindNode(int chain, Transform bone, bool atTip)
        {
            if (bone is null) return -1;
            foreach (int node in Description.Simulation.Chains[chain].Nodes)
            {
                Transform obj = Description.Nodes[node];
                if (atTip ? obj is null && ReferenceEquals(ParentOf(node), bone) : ReferenceEquals(obj, bone)) return Sim.NodeIndex(node);
            }
            return -1;
        }

        // The other way around. False for a node that isn't part of the chain.
        public bool Describe(int chain, int simNode, out Transform bone, out bool atTip)
        {
            foreach (int node in Description.Simulation.Chains[chain].Nodes)
            {
                if (Sim.NodeIndex(node) != simNode) continue;
                atTip = Description.Nodes[node] is null;
                bone = atTip ? ParentOf(node) : Description.Nodes[node];
                return !(bone is null);
            }
            bone = null;
            atTip = false;
            return false;
        }

        // The bones of the chain, root first, without the ends of last bones. With their nodes in Sim.
        public void ListBones(int chain, List<Transform> bones, List<int> nodes)
        {
            bones.Clear();
            nodes.Clear();
            foreach (int node in Description.Simulation.Chains[chain].Nodes)
            {
                if (Description.Nodes[node] is null) continue;
                bones.Add(Description.Nodes[node]);
                nodes.Add(Sim.NodeIndex(node));
            }
        }

        // What is in the list of a chain already counts there. It can also have some of its own bones in it. See YaspChain.UsesGlobal.
        public void FindIgnoredGlobals(SceneGlobals globals)
        {
            GlobalsChanged = false;
            var own = new List<YaspCollider>();
            foreach (Transform top in _tops) globals.FindIn(top, own);
            var ignored = new List<int>();
            for (int i = 0; i < _chains.Length; i++)
            {
                YaspChain chain = _chains[i].Component;
                ignored.Clear();
                if (chain.UseGlobalColliders)
                {
                    foreach (int collider in Description.Simulation.Chains[i].Colliders)
                        if (globals.TryGetId(Description.Colliders[collider], out int id)) ignored.Add(id);
                    foreach (YaspCollider collider in own)
                        if (!chain.UsesGlobal(collider) && globals.TryGetId(collider, out int id)) ignored.Add(id);
                }
                Sim.SetChainGlobals(i, chain.UseGlobalColliders, ignored);
            }
        }

        // After Prepare, if it returned true. Where global colliders end up that something in here moves is only known after the frame. So all
        // blocks take the place from the last one, and none has to wait for another. Only chains in here that can wait for them have them in
        // their list, see SceneDescriptionBuilder.
        public void ShareGlobals(SceneGlobals globals)
        {
            Sim.Globals = globals.Colliders;
            for (int i = 0; i < _hasLastPose.Length; i++)
            {
                int node = NodeOfGlobal(i);
                if (!_link.IsMoved(node)) continue;
                globals.SetLastPose(Description.Colliders[Description.MovedGlobals[i]], _hasLastPose[i] ? Sim.GetOutputWorld(node) : (WorldPose?)null);
            }
        }

        // Switching a collider doesn't build anything again.
        public void UpdateColliders()
        {
            for (int i = 0; i < Description.Colliders.Count; i++) UpdateCollider(i);
        }

        // Only these, which can also be used by other blocks, or by none.
        public void UpdateColliders(HashSet<YaspCollider> switched)
        {
            if (switched.Count >= Description.Colliders.Count) UpdateColliders();
            else
            {
                foreach (YaspCollider collider in switched)
                    if (_colliderPlaces.TryGetValue(collider, out int place)) UpdateCollider(place);
            }
        }

        private void UpdateCollider(int place)
        {
            YaspCollider collider = Description.Colliders[place];
            Sim.SetColliderActive(place, collider != null && collider.IsRunning);
        }

        // Whether another chain that is switched on swings the bone around its rest pose. Any chain counts if this one is null.
        public bool IsMovedByAnother(Transform bone, Member chain)
        {
            if (!_bones.TryGetValue(bone, out Bone known)) return false;
            if (known.Chain != chain && known.Chain.Enabled) return true;
            foreach ((Transform shared, Member other) in _sharedBones)
                if (ReferenceEquals(shared, bone) && other != chain && other.Enabled) return true;
            return false;
        }

        // From the pose that the bone is shown in now. Chains need to start again for it. A posed bone still swings around its pose, so that
        // is taken out, or it would count twice. Returns the rest pose that the bone gets.
        public LocalPose SetRestPose(Transform bone, in LocalPose shown)
        {
            if (!_bones.TryGetValue(bone, out Bone known)) return shown;
            int node = Sim.NodeIndex(known.Node);
            LocalPose pose = Sim.WithoutPose(node, shown);
            Description.Simulation.Nodes[known.Node].Rest = pose;
            Sim.SetRestLocal(node, pose);

            // A constraint goes on blending with the pose from before it, also if it is only switched on after the chain.
            _link.ForgetWritten(node, FindBlended(known.Node));
            _link.SetMovedRoot(node, pose, shown);
            return pose;
        }

        // What constraints blend with the animated pose, also those that are switched off.
        private PoseParts FindBlended(int descriptionNode)
        {
            PoseParts blended = PoseParts.None;
            for (int i = 0; i < _constraints.Length; i++)
                if (_constraints[i].Component.ObjectIsAnimated && TargetOf(i) == descriptionNode) blended |= Sim.Data.Constraints[i].Parts;
            return blended;
        }

        // For everything below the first bone of a chain that is being switched on. A bone that a chain has left where it is, see Member.IsFrozen,
        // still swings around the rest pose from before that, and only what something else has moved meanwhile rests where it was put. After
        // this, the chain goes on from what TransformLink has as written, see Resume. False for other bones: nothing has happened then.
        public bool KeepRestPose(Transform bone, bool isAnimated, RestPoses poses)
        {
            if (!_bones.TryGetValue(bone, out Bone known) || !IsFrozen(bone, known)) return false;

            // The driver looks at this in the next frame, and needs to know what was written there. See TakeNewParent.
            if (!ReferenceEquals(bone.parent, ParentOf(known.Node)) && IsFirstOfFrozen(bone)) return true;
            LocalPose shown = TransformLink.ReadLocal(bone);
            if (!shown.IsFinite) return true;
            int node = Sim.NodeIndex(known.Node);
            LocalPose written = _link.GetWritten(node);
            LocalPose before = Description.Simulation.Nodes[known.Node].Rest;
            LocalPose rest = before;
            PoseParts moved = MovedRoot.FindMoved(shown, written);
            if ((moved & PoseParts.Position) != 0 && IsWrittenBack(bone, shown.Position, written.Position, rest.Position)) moved &= ~PoseParts.Position;
            var animated = PoseParts.None;

            // The description doesn't have the last place of a first bone yet, so it comes from there before anything changes.
            bool isScaled = math.any(shown.Scale != rest.Scale);
            int root = moved == PoseParts.None && !isScaled ? -1 : _movedRoots.IndexOf(known.Node);
            if (root >= 0)
            {
                if (_link.TakeMovedRoot(root, bone, out LocalPose place)) rest = place;
                if ((moved & PoseParts.Rotation) != 0)
                {
                    if (rest.Rotation.Equals(shown.Rotation)) rest.Rotation = Sim.WithoutPose(node, shown).Rotation;
                    // It was added to the swing, which is still in there. So the chain can go on with that.
                    else if (!isAnimated) moved &= ~PoseParts.Rotation;
                }
            }
            else if (moved != PoseParts.None && _link.WasMovedOften(node) && SceneDescription.IsAnimated(bone))
            {
                // That is only where the animation is now. A chain that doesn't follow it swings back from there.
                if (!isAnimated)
                {
                    animated = moved;
                    moved = PoseParts.None;
                }
            }
            else rest = TakeInputJob.Replace(rest, Sim.WithoutPose(node, shown), moved);

            // Chains don't change the scale, so it stays as it is now. Only a constraint goes on blending with the one from before it.
            bool isBlended = math.all(shown.Scale == written.Scale) && (FindBlended(known.Node) & PoseParts.Scale) != 0;
            _link.KeepWritten(node, shown, moved, isBlended ? animated : animated | PoseParts.Scale);
            rest.Scale = shown.Scale;
            if (rest.Equals(before)) return true;
            Description.Simulation.Nodes[known.Node].Rest = rest;
            Sim.SetRestLocal(node, rest);
            poses.Set(bone, rest);
            if (root >= 0) _link.SetMovedRoot(node, rest, shown);
            return true;
        }

        // Whether something has only read the position of a stretched bone in the world and set it again. The character can be somewhere else
        // since the last frame of the block, so this asks the scene.
        private static bool IsWrittenBack(Transform bone, float3 shown, float3 written, float3 rest)
        {
            Transform parent = bone.parent;
            if (parent == null) return false;
            float farthest = 0f;
            for (Transform above = parent; above != null; above = above.parent) farthest = math.max(farthest, math.cmax(math.abs(above.position)));
            return TakeInputJob.IsWrittenBack(shown, written, rest, new float3x3(parent.localToWorldMatrix), farthest);
        }

        // Whether any chain that moves the bone has left it where it is.
        public bool IsFrozen(Transform bone) => bone != null && _bones.TryGetValue(bone, out Bone known) && IsFrozen(bone, known);

        private bool IsFrozen(Transform bone, in Bone known)
        {
            if (known.Chain.IsFrozen) return true;
            foreach ((Transform shared, Member chain) in _sharedBones)
                if (ReferenceEquals(shared, bone) && chain.IsFrozen) return true;
            return false;
        }

        // Two chains can have the same bones, so that one takes over from the other.
        private bool SharesFrozenBones(int index)
        {
            if (_sharedBones.Count == 0) return false;
            foreach (int node in Description.Simulation.Chains[index].Nodes)
                if (Description.Nodes[node] is Transform bone && IsFrozen(bone, _bones[bone])) return true;
            return false;
        }

        private bool IsFirstOfFrozen(Transform bone)
        {
            foreach (Chain chain in _chains)
                if (ReferenceEquals(chain.Root, bone) && chain.Member.IsFrozen) return true;
            return false;
        }

        // For a chain that is being switched off.
        public void PutIntoRestPose(YaspChain component, RestPoses poses)
        {
            int index = Array.FindIndex(_chains, chain => ReferenceEquals(chain.Component, component));
            // Without a frame since it was switched on, it hasn't moved anything, unless it left the bones like that before.
            if (index < 0 || !(_chains[index].Active || _chains[index].Member.IsFrozen)) return;
            KeepRestPoses(poses, component.BonesAreAnimated ? -1 : Description.Simulation.Chains[index].Nodes[0]);
            foreach (int node in Description.Simulation.Chains[index].Nodes)
            {
                Transform bone = Description.Nodes[node];
                LocalPose rest = Description.Simulation.Nodes[node].Rest;
                if (bone != null) bone.SetLocalPositionAndRotation(rest.Position, rest.Rotation);
            }
        }

        // events.md, E6, for a block that others have taken over from. Bones that no chain moves any more go back to their rest pose, if
        // they still hang from the same parent.
        public void PutBackBones(Predicate<Transform> isMoved)
        {
            for (int i = 0; i < _chains.Length; i++)
            {
                if (_chains[i].Component == null || !_chains[i].Active || !_chains[i].Member.Enabled) continue;
                foreach (int node in Description.Simulation.Chains[i].Nodes)
                {
                    Transform bone = Description.Nodes[node];
                    if (bone == null || !ReferenceEquals(bone.parent, ParentOf(node)) || isMoved(bone)) continue;
                    _link.TakeBack(Sim.NodeIndex(node), bone, Description.Simulation.Nodes[node].Rest);
                }
            }
        }

        // Takes over what changed in the components. False if nothing is switched on, and then there is nothing to schedule. SkipsHidden: also
        // if a frame would change nothing, see StandsStill.
        public bool Prepare(StepRule stepRule, float deltaTime, bool skipsHidden = false)
        {
            bool running = false;
            bool constrains = false;
            bool jumps = false;
            float teleportSpeed = float.PositiveInfinity;
            _hasReadWinds = false;
            _deltaTime = _skipped ? _deltaTime + deltaTime : deltaTime;
            LookAtCharacters(deltaTime);
            _link.ClearCarried();
            for (int i = 0; i < _chains.Length; i++) running |= PrepareChain(i, ref jumps, ref teleportSpeed);
            for (int i = 0; i < _constraints.Length; i++) constrains |= PrepareConstraint(i);
            _skipped = skipsHidden && running && !constrains && StandsStill();

            // Hands can let go meanwhile.
            if (_skipped && Sim.HasHolds) ShareOutputs();
            running = (running || constrains) && !_skipped;
            if (running)
            {
                // Nothing tells when an animation changes the shape of a collider.
                for (int i = 0; i < _colliderFields.Length; i++)
                {
                    YaspCollider collider = Description.Colliders[i];
                    if (!collider.TakeFields(ref _colliderFields[i])) continue;
                    ColliderSettings settings = SceneDescriptionBuilder.ReadCollider(collider, ref _colliderRotations[i]);
                    if (_colliderSettings[i].Changes(settings)) Sim.SetColliderSettings(i, settings);
                }
                Sim.StepRule = stepRule;
                Sim.JumpDistance = teleportSpeed * stepRule.MovementTime(deltaTime);

                // After a break, the last frame can be from anywhere.
                if (jumps || !_ranLastFrame) Sim.IgnoreMovement();
                if (_inputsChanged) ChooseInputs();
                KeepOriginClose();
            }
            else Array.Clear(_hasLastPose, 0, _hasLastPose.Length);
            _ranLastFrame = running;
            return running;
        }

        // Whether all chains that are switched on are paused, nothing else in the scene needs to know where they are now, and no animation
        // moves their bones meanwhile. So the bones stay as they are. After that, it is like after any other frame that nothing ran in.
        private bool StandsStill()
        {
            if (_inputsChanged) return false;
            for (int i = 0; i < _chains.Length; i++)
                if (_chains[i].Active && (_chains[i].Component.CanBeGrabbed || !(_chains[i].Base is null) || !Sim.StandsStill(i))) return false;
            for (int i = 0; i < _hasLastPose.Length; i++)
                if (_link.IsMoved(NodeOfGlobal(i))) return false;
            foreach (CharacterSight sight in _sights)
                if (!sight.IsAnimationCulled()) return false;
            return true;
        }

        public JobHandle ScheduleRead() => _running = _link.ScheduleRead(_deltaTime);

        // Blocks can read objects of each other, so nothing is written before all of them have read. Globals: when those are up to date.
        public void ScheduleSimulation(float deltaTime, JobHandle allReads, JobHandle globals)
        {
            JobHandle simulated = Sim.Schedule(deltaTime, JobHandle.CombineDependencies(_running, globals));
            _running = _link.ScheduleWrite(JobHandle.CombineDependencies(simulated, allReads), _deltaTime);
        }

        public void Complete()
        {
            _running.Complete();
            if (!_ranLastFrame) return;
            for (int i = 0; i < _hasLastPose.Length; i++) _hasLastPose[i] = true;
        }

        // After Complete.
        public void ShareOutputs()
        {
            bool hasHolds = Sim.HasHolds;
            for (int i = 0; i < _chains.Length; i++)
            {
                if (!_chains[i].Active) continue;
                if (hasHolds) _chains[i].Outputs.TakeHolds();
                _chains[i].Component.SetOutputs(_chains[i].Outputs);
            }
        }

        private int NodeOfGlobal(int index) => Sim.NodeIndex(Description.Simulation.Colliders[Description.MovedGlobals[index]].Node);

        public void Dispose()
        {
            Complete();

            // Unless another block takes over right now, nothing moves these any more. Those that are switched off keep their values.
            foreach (Chain chain in _chains)
                if (chain.Member.Enabled) chain.Component.SetOutputs(default(ChainOutputs));
            _link.Dispose();
            Sim.Dispose();
        }

        private bool PrepareChain(int index, ref bool jumps, ref float teleportSpeed)
        {
            ref Chain chain = ref _chains[index];
            if (IsSteady(chain))
            {
                teleportSpeed = Mathf.Min(teleportSpeed, chain.TeleportSpeed);
                BlowWind(index, ref chain);
                Pause(index, ref chain);
                return true;
            }
            chain.WasSteady = false;
            bool active = chain.Member.Enabled;
            bool switched = active != chain.Active;
            bool isBrought = chain.Member.SwitchedOn || (chain.Member.Changes & (ComponentChanges.Reset | ComponentChanges.Teleport)) != 0;
            if (switched)
            {
                chain.Active = active;
                Sim.SetChainActive(index, active);
                _inputsChanged = true;
            }
            if (!active)
            {
                chain.Started = false;
                chain.HasBaseLast = false;
                chain.KnowsPins = false;
                return false;
            }

            if (chain.Member.SwitchedOn)
            {
                chain.Member.SwitchedOn = false;
                if (!chain.Member.StartsAtRest && (chain.Member.IsFrozen || SharesFrozenBones(index))) Resume(index);
                else Sim.RestartChain(index);
                chain.Member.IsFrozen = chain.Member.StartsAtRest = false;
                chain.Started = false;
            }
            if (!chain.Started)
            {
                chain.Started = true;
                if (chain.Component.SettleSeconds > 0f) Sim.Settle(index, chain.Component.SettleSeconds);
            }
            float settle = chain.Component.TakeSettle();
            if (settle > 0f) Sim.Settle(index, settle);

            if (chain.Component.BonesAreAnimated != chain.BonesAreAnimated)
            {
                chain.BonesAreAnimated = !chain.BonesAreAnimated;
                _inputsChanged = true;
            }

            if (chain.Component.DetectTeleports != chain.DetectsTeleports)
            {
                chain.DetectsTeleports = !chain.DetectsTeleports;
                Sim.SetChainIgnoresJumps(index, chain.DetectsTeleports);
            }
            chain.TeleportSpeed = chain.DetectsTeleports ? chain.Component.TeleportSpeed : float.PositiveInfinity;
            teleportSpeed = Mathf.Min(teleportSpeed, chain.TeleportSpeed);
            BlowWind(index, ref chain);
            Ride(index, ref chain, isBrought);
            chain.Pauses = chain.Component.PauseWhenInvisible;
            Pause(index, ref chain);

            // A base moves in every frame. One that has NaN in its pose can come back, and so can a destroyed one, with an undo.
            chain.WasSteady = chain.Component.MovementBase == null && !Compat.IsMissing(chain.Component.MovementBase);

            // Changes from while it was off haven't been looked at.
            ComponentChanges changes = chain.Member.Changes;
            if (switched || (changes & ComponentChanges.Settings) != 0)
            {
                ChainMotion motion = Description.Simulation.Chains[index].Motion;
                Description.Chains[index].ReadMotion(motion);
                Sim.SetChainMotion(index, motion);
            }
            if (!chain.KnowsPins || (changes & ComponentChanges.Pins) != 0) SetPins(index, ref chain);
            bool reset = (changes & ComponentChanges.Reset) != 0;
            bool teleport = (changes & ComponentChanges.Teleport) != 0;
            if (reset) Sim.RestartChain(index);
            else if (teleport) Sim.BringChain(index);
            jumps |= reset || teleport;
            return true;
        }

        // Whether nothing has happened to the chain since a PrepareChain that found it steady. Whatever that reads from the component can't be
        // animated, so a change always comes with ComponentChanges.
        private static bool IsSteady(in Chain chain) =>
            chain.WasSteady && chain.Member.Enabled && !chain.Member.SwitchedOn && chain.Member.Changes == ComponentChanges.None;

        private void Pause(int index, ref Chain chain)
        {
            bool paused = chain.Pauses && _sights[chain.Top].IsHidden;
            if (paused == chain.Paused) return;
            chain.Paused = paused;
            Sim.SetChainPaused(index, paused);
        }

        // All of them, as nobody knows which have changed. The ends of last bones have no object.
        private void SetPins(int index, ref Chain chain)
        {
            if (!chain.KnowsPins) chain.Component.ForgetDestroyedPins();
            chain.KnowsPins = true;
            if (!chain.Component.HasPins)
            {
                Sim.ClearPins(index);
                return;
            }
            List<int> nodes = Description.Simulation.Chains[index].Nodes;
            for (int i = 0; i < nodes.Count; i++)
                Sim.SetJointPin(index, i, Description.Nodes[nodes[i]] is Transform bone ? chain.Component.GetPin(bone) : 0f);
        }

        // The chain starts from where its bones are, which is what it has written there, see KeepRestPose. The ends of last bones have no object.
        private void Resume(int index)
        {
            List<int> nodes = Description.Simulation.Chains[index].Nodes;
            for (int i = 0; i < nodes.Count; i++)
                Sim.SetResumePose(index, i, Description.Nodes[nodes[i]] is null ? TransformLink.Nothing : _link.GetWritten(Sim.NodeIndex(nodes[i])));
            Sim.ResumeChain(index);
        }

        // A base that isn't there any more, or has NaN in its pose, counts as none. IsBrought: the chain starts in this frame, or comes along.
        private void Ride(int index, ref Chain chain, bool isBrought)
        {
            Transform movementBase = chain.Component.MovementBase;
            Vector3 position = default;
            Quaternion rotation = default;
            if (movementBase != null)
            {
                position = movementBase.position;
                rotation = movementBase.rotation;
            }
            bool rides = movementBase != null && float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z) &&
                float.IsFinite(rotation.x) && float.IsFinite(rotation.y) && float.IsFinite(rotation.z) && float.IsFinite(rotation.w);
            Transform past = chain.Base ?? chain.PastBase;
            chain.PastBase = null;
            if (!rides)
            {
                chain.HasBaseLast = false;
                if (chain.Base is null) return;
                chain.Base = null;
                Sim.ClearMovementBase(index);
                return;
            }
            if (!ReferenceEquals(movementBase, chain.Base))
            {
                chain.Base = movementBase;
                int node = Description.Nodes.IndexOf(movementBase);
                chain.BaseNode = node >= 0 ? Sim.NodeIndex(node) : -1;
                chain.CarriedObject = _link.IndexOf(Carried(chain.Component.Subject, movementBase));
                chain.HasBaseLast = false;

                // Straight from one base to another. In this frame there is none, or the way between them would count as movement of the base.
                chain.ChangesBase = !(past is null) && !ReferenceEquals(past, movementBase);
                if (chain.ChangesBase)
                {
                    chain.ChangesWithoutSpeed = isBrought;
                    KeepBase(ref chain, position, rotation);
                    Sim.ClearMovementBase(index);
                    return;
                }
            }

            // Sim only finds jumps of bones by itself. Those of the objects above come from the transforms.
            if (chain.HasBaseLast && chain.CarriedObject >= 0)
            {
                float3 last = _link.LastPosition(chain.CarriedObject);
                quaternion turn = math.normalize(math.mul(rotation, math.conjugate(chain.BaseRotation)));
                float3 move = (float3)position + math.rotate(turn, last - chain.BasePosition) - last;
                if (math.all(math.isfinite(move))) _link.SetCarried(chain.CarriedObject, move);
            }
            Sim.SetMovementBase(index, PoseOf(position, rotation), chain.BaseNode);
            if (chain.ChangesBase && chain.HasBaseLast) Sim.RideFrom(index, PoseOf(chain.BasePosition, chain.BaseRotation), chain.ChangesWithoutSpeed);
            chain.ChangesBase = false;
            KeepBase(ref chain, position, rotation);
        }

        private static void KeepBase(ref Chain chain, Vector3 position, Quaternion rotation)
        {
            chain.HasBaseLast = true;
            chain.BasePosition = position;
            chain.BaseRotation = rotation;
        }

        private static WorldPose PoseOf(float3 position, quaternion rotation)
        {
            WorldPose pose = WorldPose.Identity;
            pose.Position = position;
            pose.Rotation = math.normalizesafe(rotation);
            return pose;
        }

        // The base if it is above the root, or else the object at the top of the character.
        private static Transform Carried(Transform root, Transform movementBase)
        {
            Transform top = root;
            for (Transform obj = root; obj != null; obj = obj.parent)
            {
                if (obj == movementBase) return obj;
                top = obj;
            }
            return top;
        }

        // Only while any chain asks.
        private void LookAtCharacters(float deltaTime)
        {
            for (int i = 0; i < _sights.Length; i++)
            {
                if (IsAsked(i)) _sights[i].Look(deltaTime);
                else _sights[i].Forget(deltaTime);
            }
        }

        private bool IsAsked(int top)
        {
            for (int i = 0; i < _chains.Length; i++)
            {
                ref readonly Chain chain = ref _chains[i];
                if (chain.Top != top || !chain.Member.Enabled) continue;
                if (IsSteady(chain) ? chain.Pauses : chain.Component.PauseWhenInvisible) return true;
            }
            return false;
        }

        // Where the root of the chain is now. Without any wind, nothing changes.
        private void BlowWind(int index, ref Chain chain)
        {
            bool any = Winds != null && Winds.Count > 0;
            if (!any && !chain.HasWind) return;
            ChainWind wind = default;
            if (any)
            {
                if (!_hasReadWinds && SharedWinds == null) _winds.Read(Winds);
                _hasReadWinds = true;
                SceneWinds winds = SharedWinds ?? _winds;
                // Asking for the place takes longer than everything else here.
                if (!winds.HasRange) wind = winds.Everywhere;
                else if (chain.Root != null) wind = winds.At(chain.Root.position);
            }
            chain.HasWind = wind.Strength > 0f;
            if (chain.Wind.Changes(wind)) Sim.SetWind(index, wind);
        }

        private bool PrepareConstraint(int index)
        {
            // Nothing tells when an animation changes any of these.
            ref Constraint constraint = ref _constraints[index];
            bool active = constraint.Member.Enabled && constraint.Component.Active;
            if (active != constraint.Active)
            {
                constraint.Active = active;
                if (active) Sim.StartConstraint(index, ReadPose(index));
                else Sim.SetConstraintActive(index, false);
                _inputsChanged = true;
            }
            if (!active) return false;

            Description.Constraints[index].Update(Sim, index);
            return true;
        }

        // Of the target. NaN if that is gone.
        private LocalPose ReadPose(int constraint)
        {
            Transform target = Description.Nodes[TargetOf(constraint)];
            return target == null
                ? new LocalPose(float.NaN, quaternion.identity, 1f)
                : TransformLink.ReadLocal(target);
        }

        private int TargetOf(int constraint) => Description.Simulation.Constraints[constraint].Target;

        private void ChooseInputs()
        {
            _inputsChanged = false;
            _link.ClearInputs();
            for (int i = 0; i < _constraints.Length; i++)
                if (_constraints[i].Active) _link.SetInput(Sim.NodeIndex(Description.Simulation.Constraints[i].Target), BoneInput.Constrained);

            // When chains share a bone, one that says it is animated is enough.
            SetInputs(false, BoneInput.Rest);
            SetInputs(true, BoneInput.Animated);
        }

        private void SetInputs(bool animated, BoneInput input)
        {
            for (int i = 0; i < _chains.Length; i++)
            {
                if (!_chains[i].Active || _chains[i].BonesAreAnimated != animated) continue;
                foreach (int node in Description.Simulation.Chains[i].Nodes) _link.SetInput(Sim.NodeIndex(node), input);
            }
        }

        private void KeepOriginClose()
        {
            if (_center == null) return;
            float3 place = _center.position;
            if (!math.all(math.isfinite(place)) || math.distancesq(place, _origin) <= kMaxDistanceFromOrigin * kMaxDistanceFromOrigin) return;
            _origin = place;
            Sim.MoveOrigin(place);
        }

        // Whether the object has got another parent.
        private bool HasMoved(int node, LiveBlock other, int otherNode) =>
            ReferenceEquals(Description.Nodes[node], other.Description.Nodes[otherNode]) && !ReferenceEquals(ParentOf(node), other.ParentOf(otherNode));

        // The points at the ends have no object. They are the same if they belong to the same bone.
        private void MatchTips(List<int> nodes, LiveBlock other, List<int> otherNodes, int[] sameNode)
        {
            foreach (int tip in nodes)
            {
                if (!(Description.Nodes[tip] is null)) continue;
                foreach (int otherTip in otherNodes)
                    if (!HasMoved(tip, other, otherTip) && other.Description.Nodes[otherTip] is null) sameNode[Sim.NodeIndex(tip)] = other.Sim.NodeIndex(otherTip);
            }
        }

        // ContinueChain starts them from where they are.
        private void ReadNewBones(List<int> nodes, LiveBlock other, List<int> otherNodes)
        {
            foreach (int node in nodes)
            {
                Transform bone = Description.Nodes[node];
                if (bone == null || otherNodes.Exists(old => ReferenceEquals(bone, other.Description.Nodes[old]) && !HasMoved(node, other, old))) continue;
                LocalPose pose = TransformLink.ReadLocal(bone);
                if (pose.IsFinite) Sim.SetInputLocal(Sim.NodeIndex(node), pose);
            }
        }

        private Transform ParentOf(int node)
        {
            int parent = Description.Simulation.Nodes[node].Parent;
            return parent < 0 ? null : Description.Nodes[parent];
        }
    }
}
