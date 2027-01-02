using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Turns components into a description that a SimBlock can be built from. Only reads the scene.
    // Never throws because of the setup: whatever is wrong with it ends up in Problems, and the rest still works.
    internal sealed class SceneDescriptionBuilder
    {
        // What a component changes about an object. Two that change different things don't get in each other's way.
        [Flags]
        private enum Channels : byte
        {
            Position = 1,
            Rotation = 2,
            Scale = 4
        }

        private struct Bone
        {
            // Null for the point at the end of a last bone.
            public Transform Transform;
            public int Parent;
        }

        private readonly SceneDescription _result = new SceneDescription();
        private readonly IReadOnlyDictionary<Transform, LocalPose> _rest;
        private readonly Dictionary<Transform, int> _nodes = new Dictionary<Transform, int>();
        private readonly Dictionary<YaspCollider, int> _colliders = new Dictionary<YaspCollider, int>();
        private readonly HashSet<Transform> _chainRoots = new HashSet<Transform>();

        // Global colliders that every chain with UseGlobalColliders has in its list. Those that only constraints move, as chains can wait for them
        // like for the other ones in their list. With BuildAlone all of them, and only for the chains that collide with them.
        private readonly List<YaspCollider> _listedGlobals = new List<YaspCollider>();

        // The object at the top of the character. Only with BuildAlone, or else the one at the top of the scene counts.
        private Transform _top;

        // Constraints can switch to local space at any time, and then need the local pose of these.
        private readonly HashSet<Transform> _readLocally = new HashSet<Transform>();
        private readonly Dictionary<Transform, List<(YaspComponent Component, Channels Channels)>> _controlled =
            new Dictionary<Transform, List<(YaspComponent, Channels)>>();
        private readonly HashSet<(YaspComponent, YaspComponent)> _sharing = new HashSet<(YaspComponent, YaspComponent)>();

        private SceneDescriptionBuilder(IReadOnlyDictionary<Transform, LocalPose> rest) => _rest = rest;

        // Root: everything that the components control has to be below it.
        // Components: in any order, and also those that are switched off, or chains above would take over their bones. Of the colliders only
        // the global ones have to be here. The others are found through the chains that use them.
        // Rest: local poses from before anything moved. Objects that aren't in it are in their rest pose now.
        public static SceneDescription Build(
            Transform root, IEnumerable<YaspComponent> components, IReadOnlyDictionary<Transform, LocalPose> rest = null) =>
            Build(new[] { root }, components, rest);

        // The same for several roots, whose components can use each other.
        public static SceneDescription Build(
            IReadOnlyList<Transform> roots, IEnumerable<YaspComponent> components, IReadOnlyDictionary<Transform, LocalPose> rest = null)
        {
            var builder = new SceneDescriptionBuilder(rest);
            builder.Add(roots, components);
            return builder._result;
        }

        // For a simulation that runs by itself, without SceneGlobals. So the global colliders are in the lists of the chains, also those from
        // elsewhere that are in components. And the character is what is below the root, which can be anywhere in the scene.
        public static SceneDescription BuildAlone(Transform root, IEnumerable<YaspComponent> components, IReadOnlyDictionary<Transform, LocalPose> rest)
        {
            var builder = new SceneDescriptionBuilder(rest) { _top = root };
            builder.Add(new[] { root }, components);
            return builder._result;
        }

        private bool IsAlone => !(_top is null);

        private void Add(IReadOnlyList<Transform> roots, IEnumerable<YaspComponent> components)
        {
            List<YaspComponent> sorted = ComponentOrder.Sort(components);
            foreach (YaspComponent component in sorted)
                if (component is YaspChain && component.Subject != null) _chainRoots.Add(component.Subject);

            // Which objects move has to be known before the first node is added.
            var chains = new List<(YaspChain Chain, List<Bone> Bones, int Order)>();
            var constraints = new List<(YaspConstraint Constraint, int Order)>();
            for (int order = 0; order < sorted.Count; order++)
            {
                YaspComponent component = sorted[order];
                if (component is YaspCollider || !IsUsable(component)) continue;
                if (!IsBelowAny(component.Subject, roots))
                {
                    AddProblem(ProblemKind.OutsideRoot, component, component.Subject);
                    continue;
                }

                if (component is YaspChain chain)
                {
                    List<Bone> bones = FindBones(chain);
                    if (!CanMove(chain, bones))
                    {
                        AddProblem(ProblemKind.NothingToMove, chain, chain.Subject);
                        continue;
                    }
                    foreach (Bone bone in bones)
                        if (bone.Transform != null) Control(bone.Transform, chain, Channels.Position | Channels.Rotation);
                    chains.Add((chain, bones, order));
                }
                else if (component is YaspConstraint constraint)
                {
                    Control(constraint.Subject, constraint, ChannelsOf(constraint.Kind));
                    constraints.Add((constraint, order));
                    for (int i = 0; i < constraint.SourceCount; i++) ReadLocally(constraint.ReadSource(i).Transform);
                    ReadLocally(constraint.UpReference);
                }
            }

            List<YaspCollider> globals = FindMovedGlobals(sorted);
            foreach (YaspCollider collider in globals)
                if (!FollowsChain(collider.Subject)) _listedGlobals.Add(collider);
            if (IsAlone) ListOtherGlobals(sorted);

            foreach ((YaspChain chain, List<Bone> bones, int order) in chains) AddChain(chain, bones, order);
            foreach ((YaspConstraint constraint, int order) in constraints) AddConstraint(constraint, order);
            if (IsAlone) return;
            foreach (YaspCollider collider in globals) _result.MovedGlobals.Add(AddCollider(collider));
        }

        // In the order in which SceneGlobals lets them push.
        private void ListOtherGlobals(List<YaspComponent> components)
        {
            var others = new List<YaspCollider>();
            foreach (YaspComponent component in components)
            {
                if (component is YaspCollider { IsGlobal: true, IsFromNewerVersion: false } collider && collider.Subject != null && !_listedGlobals.Contains(collider))
                    others.Add(collider);
            }
            _listedGlobals.AddRange(others.OrderBy(collider => SceneGlobals.HashOf(collider.Subject.name)));
        }

        private static bool IsBelowAny(Transform obj, IReadOnlyList<Transform> roots)
        {
            foreach (Transform root in roots)
                if (obj.IsChildOf(root)) return true;
            return false;
        }

        // All other global colliders aren't part of a description: they are the same for all characters, see SceneGlobals. Except with BuildAlone.
        private List<YaspCollider> FindMovedGlobals(List<YaspComponent> components)
        {
            var found = new List<YaspCollider>();
            foreach (YaspComponent component in components)
            {
                if (component is YaspCollider { IsGlobal: true, IsFromNewerVersion: false } collider && collider.Subject != null && IsMoved(collider.Subject))
                    found.Add(collider);
            }
            return found;
        }

        // Whether a chain moves the object, or something that a constraint makes it follow. Waiting for that could make chains wait for each
        // other, so they take the place from the last frame then.
        private bool FollowsChain(Transform obj)
        {
            var seen = new HashSet<Transform>();
            var open = new Stack<Transform>();
            open.Push(obj);
            while (open.Count > 0)
            {
                for (Transform t = open.Pop(); t != null && seen.Add(t); t = t.parent)
                {
                    if (!_controlled.TryGetValue(t, out var components)) continue;
                    foreach ((YaspComponent component, Channels _) in components)
                    {
                        if (component is YaspChain) return true;
                        var constraint = (YaspConstraint)component;
                        for (int i = 0; i < constraint.SourceCount; i++) open.Push(constraint.ReadSource(i).Transform);
                        open.Push(constraint.UpReference);
                    }
                }
            }
            return false;
        }

        private bool IsUsable(YaspComponent component)
        {
            if (component.IsFromNewerVersion)
            {
                AddProblem(ProblemKind.NewerVersion, component);
                return false;
            }
            if (component.Subject == null)
            {
                AddProblem(ProblemKind.MissingSubject, component);
                return false;
            }
            return true;
        }

        // Parents come before their children.
        private List<Bone> FindBones(YaspChain chain)
        {
            var bones = new List<Bone>();
            var ignored = new HashSet<Transform>();
            foreach (Transform bone in chain.Ignored)
                if (bone != null) ignored.Add(bone);

            Transform root = chain.Subject;
            if (ignored.Contains(root)) return bones;
            var open = new Stack<Bone>();
            open.Push(new Bone { Transform = root, Parent = -1 });
            while (open.Count > 0)
            {
                Bone bone = open.Pop();
                int index = bones.Count;
                bones.Add(bone);
                int before = open.Count;
                // Backwards, so that the first child is the next one to come off the stack.
                for (int i = bone.Transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = bone.Transform.GetChild(i);
                    if (ignored.Contains(child) || (chain.ExcludeOtherChains && _chainRoots.Contains(child))) continue;
                    open.Push(new Bone { Transform = child, Parent = index });
                }
                if (open.Count == before && chain.TipOffset != Vector3.zero) bones.Add(new Bone { Parent = index });
            }
            return bones;
        }

        private static bool CanMove(YaspChain chain, List<Bone> bones)
        {
            var children = new int[bones.Count];
            for (int i = 1; i < bones.Count; i++) children[bones[i].Parent]++;
            foreach (int count in children)
                if (CurvePositions.HasBone(count, chain.BranchMode)) return true;
            return false;
        }

        private static Channels ChannelsOf(ConstraintKind kind)
        {
            switch (kind)
            {
                case ConstraintKind.Position: return Channels.Position;
                case ConstraintKind.Scale: return Channels.Scale;
                case ConstraintKind.Parent: return Channels.Position | Channels.Rotation;
                default: return Channels.Rotation;
            }
        }

        private void Control(Transform target, YaspComponent component, Channels channels)
        {
            if (!_controlled.TryGetValue(target, out var others)) _controlled.Add(target, others = new List<(YaspComponent, Channels)>());
            foreach ((YaspComponent other, Channels otherChannels) in others)
            {
                // Once for two chains that share many bones.
                if ((channels & otherChannels) != 0 && _sharing.Add((component, other)))
                    AddProblem(ProblemKind.SharedObject, component, target, other: other);
            }
            others.Add((component, channels));
        }

        private void AddChain(YaspChain chain, List<Bone> bones, int order)
        {
            var description = new ChainDescription
            {
                BranchTurn = BranchTurnOf(chain.BranchMode),
                Motion = new ChainMotion(),
                Order = order,
                Active = chain.IsRunning
            };
            var parents = new int[bones.Count];
            for (int i = 0; i < bones.Count; i++)
            {
                parents[i] = bones[i].Parent;
                description.Nodes.Add(bones[i].Transform != null
                    ? AddNode(bones[i].Transform)
                    : AddTip(description.Nodes[bones[i].Parent], chain.TipOffset));
            }

            for (int i = 0; i < chain.Colliders.Count; i++)
            {
                YaspCollider collider = chain.Colliders[i];
                if (collider == null)
                {
                    AddProblem(ProblemKind.MissingCollider, chain, item: i);
                    continue;
                }
                int index = AddCollider(collider);
                if (index >= 0 && !description.Colliders.Contains(index)) description.Colliders.Add(index);
            }
            if (chain.UseGlobalColliders)
            {
                foreach (YaspCollider collider in _listedGlobals)
                {
                    if (IsAlone && !chain.UsesGlobal(collider)) continue;
                    int index = AddCollider(collider);
                    if (!description.Colliders.Contains(index)) description.Colliders.Add(index);
                }
            }

            Transform top = IsAlone ? _top : chain.Subject.root;
            if (top != chain.Subject) description.LocomotionNode = AddNode(top);

            var link = new ChainLink(chain, CurvePositions.Find(parents, chain.BranchMode));
            link.ReadMotion(description.Motion);
            _result.Simulation.Chains.Add(description);
            _result.Chains.Add(link);
        }

        private static BranchTurn BranchTurnOf(BranchMode mode)
        {
            switch (mode)
            {
                case BranchMode.FirstChild: return BranchTurn.FirstChild;
                case BranchMode.Average: return BranchTurn.Average;
                default: return BranchTurn.None;
            }
        }

        // -1 if it can't be used.
        private int AddCollider(YaspCollider collider)
        {
            if (_colliders.TryGetValue(collider, out int index)) return index;
            index = -1;
            if (IsUsable(collider))
            {
                index = _result.Colliders.Count;
                _result.Simulation.Colliders.Add(new ColliderDescription { Node = AddNode(collider.Subject), Settings = ReadCollider(collider), Active = collider.IsRunning });
                _result.Colliders.Add(collider);
            }
            _colliders.Add(collider, index);
            return index;
        }

        // For SimBlock.SetColliderSettings when a collider has changed.
        public static ColliderSettings ReadCollider(YaspCollider collider)
        {
            RotationReader rotation = default;
            return ReadCollider(collider, ref rotation);
        }

        // For every frame. Rotation is only for this collider.
        public static ColliderSettings ReadCollider(YaspCollider collider, ref RotationReader rotation) => new ColliderSettings
        {
            Kind = ColliderKindOf(collider.Shape),
            Radius = collider.Radius,
            Height = collider.Height,
            Position = collider.Position,
            Rotation = rotation.Read(collider.RotationDegrees),
            Inside = collider.KeepInside,
            BonesAsSpheres = collider.BonesAsSpheres
        };

        private static ColliderKind ColliderKindOf(ColliderShape shape)
        {
            switch (shape)
            {
                case ColliderShape.Capsule: return ColliderKind.Capsule;
                case ColliderShape.Plane: return ColliderKind.Plane;
                default: return ColliderKind.Sphere;
            }
        }

        private void AddConstraint(YaspConstraint constraint, int order)
        {
            var description = new ConstraintDescription
            {
                Kind = constraint.Kind,
                Target = AddNode(constraint.Subject),
                Weight = constraint.ReadWeight(),
                Settings = ConstraintSettingsReader.Read(constraint),
                Order = order,
                Active = constraint.IsRunning
            };
            var items = new List<int>();
            for (int i = 0; i < constraint.SourceCount; i++)
            {
                ConstraintSource source = constraint.ReadSource(i);
                if (source.Transform == null)
                {
                    AddProblem(ProblemKind.MissingSource, constraint, item: i);
                    description.HasEmptySources = true;
                    continue;
                }
                description.Sources.Add(new SourceDescription(AddNode(source.Transform), source.Weight, ConstraintSettingsReader.ReadOffset(source)));
                items.Add(i);
            }

            Transform up = constraint.UpReference;
            if (up != null) description.UpNode = AddNode(up);
            _result.Simulation.Constraints.Add(description);
            _result.Constraints.Add(new ConstraintLink(constraint, items.ToArray()));
        }

        private int AddNode(Transform transform)
        {
            if (_nodes.TryGetValue(transform, out int known)) return known;

            // What doesn't move has no parent here, only a pose in the world.
            if (!IsMoved(transform) && !_readLocally.Contains(transform))
                return AddNode(transform, new NodeDescription { WorldInput = true, Rest = WorldRest(transform) });
            int parent = transform.parent == null ? -1 : AddNode(transform.parent);
            return AddNode(transform, new NodeDescription { Parent = parent, Rest = LocalRest(transform) });
        }

        // By a component on this one or on one above it.
        private bool IsMoved(Transform transform)
        {
            for (Transform t = transform; t != null; t = t.parent)
                if (_controlled.ContainsKey(t)) return true;
            return false;
        }

        private void ReadLocally(Transform transform)
        {
            if (transform != null) _readLocally.Add(transform);
        }

        private int AddTip(int parent, Vector3 offset)
        {
            LocalPose rest = LocalPose.Identity;
            rest.Position = offset;
            return AddNode(null, new NodeDescription { Parent = parent, Virtual = true, Rest = rest });
        }

        private int AddNode(Transform transform, NodeDescription node)
        {
            int index = _result.Nodes.Count;
            if (!node.Rest.IsFinite)
            {
                node.Rest = LocalPose.Identity;
                AddProblem(ProblemKind.InvalidPose, null, transform);
            }
            _result.Simulation.Nodes.Add(node);
            _result.Nodes.Add(transform);
            if (transform != null) _nodes.Add(transform, index);
            return index;
        }

        private LocalPose LocalRest(Transform transform) =>
            _rest != null && _rest.TryGetValue(transform, out LocalPose rest)
                ? rest
                : new LocalPose(transform.localPosition, transform.localRotation, transform.localScale);

        // Only until the first frame, as the pose of these comes from the scene.
        private static LocalPose WorldRest(Transform transform) => new LocalPose(transform.position, transform.rotation, transform.lossyScale);

        private void AddProblem(ProblemKind kind, YaspComponent component, Transform obj = null, int item = -1, YaspComponent other = null) =>
            _result.Problems.Add(new SceneProblem(kind, component, obj, item, other));
    }
}
