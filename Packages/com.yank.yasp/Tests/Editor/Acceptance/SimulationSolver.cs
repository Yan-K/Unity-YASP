using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // The case uses something that the simulation can't do yet. Only names the settings, as it's also shown for validate cases.
    internal sealed class NotSupportedYetException : Exception
    {
        public NotSupportedYetException(IEnumerable<string> settings) : base("not supported yet: " + string.Join(", ", settings)) { }
    }

    // Runs a case through the same simulation and the same reading of settings as a scene.
    internal sealed class SimulationSolver : ICaseSolver
    {
        // Goes through the job system like the real thing, and through Burst when that is on.
        public bool UseJobs;

        // Where the simulation has its zero point. At zero it calculates with the same numbers as the recording.
        public float3 Origin;

        public Trajectory Solve(CaseInput input)
        {
            using var run = new CaseRun(input, Origin, UseJobs);
            return run.Play();
        }
    }

    // One case. Does with CaseScene what the driver does with the real one: a node that nothing in the simulation can move only
    // gives it a world pose, so it can be switched off and get another parent at any time. Where that changes what the simulation
    // moves, another simulation takes over.
    internal sealed class CaseRun : IDisposable
    {
        private const int kParamsRevision = 1;

        // What the simulation has besides the nodes that it moves. All but the tips get a pose in every frame.
        private enum InputKind
        {
            WorldOf,
            WorldOfParent,
            WorldOfTop,
            LocalOf,
            TipOf
        }

        private readonly CaseInput _input;
        private readonly CaseScene _scene;
        private readonly float3 _origin;
        private readonly bool _useJobs;
        private readonly SortedSet<string> _unsupported = new SortedSet<string>(StringComparer.Ordinal);
        private readonly bool[] _enabled;
        private readonly bool[] _driven;

        // Indices into _chains, _colliders and _constraints are those of the description.
        private readonly List<CaseChain> _chains = new List<CaseChain>();
        private readonly List<ComponentData> _colliders = new List<ComponentData>();
        private readonly List<CaseConstraint> _constraints = new List<CaseConstraint>();

        // For each node: the one in the description, or -1 if the simulation can't move it.
        private int[] _simulated;
        private Dictionary<(InputKind Kind, int Node), int> _inputs;
        private SimDescription _description;

        // What the joints have when nothing is animated. Kept for everything below a chain, as in RestPoses.
        private readonly LocalPose[] _rest;
        private readonly bool[] _hasRest;

        // Index into _chains, or -1.
        private readonly int[] _chainOf;

        // When the joints were found.
        private readonly int[] _parentOf;

        // What the simulation left in the scene, and what the nodes have on their own. As in TransformLink.
        private readonly LocalPose[] _written;
        private readonly LocalPose[] _animated;

        // For each chain of the description, to read its settings again.
        private readonly List<CurvePosition[]> _curvePositions = new List<CurvePosition[]>();

        private SimScene _simulation;
        private bool _isOutdated;

        // Nodes that got another parent in this frame.
        private readonly HashSet<int> _moved = new HashSet<int>();

        public CaseRun(CaseInput input, float3 origin, bool useJobs)
        {
            if (input.ParamsRevision != kParamsRevision) throw new DataSetException($"only paramsRevision {kParamsRevision} is supported");
            _input = input;
            _origin = origin;
            _useJobs = useJobs;
            _scene = new CaseScene(input.Nodes);
            _enabled = input.Components.Select(_ => true).ToArray();
            _driven = new bool[input.Nodes.Length];
            foreach (int node in input.DrivenNodes) _driven[node] = true;
            _rest = input.Nodes.Select(node => node.Rest).ToArray();
            _hasRest = new bool[input.Nodes.Length];
            _chainOf = input.Nodes.Select(_ => -1).ToArray();
            _parentOf = new int[input.Nodes.Length];
            _written = input.Nodes.Select(_ => Nothing).ToArray();
            _animated = new LocalPose[input.Nodes.Length];

            // Which nodes move has to be known before the first one is described.
            foreach (ComponentData component in input.Components)
            {
                if (component.Type == "chain") _chains.Add(new CaseChain(component));
                else if (component.Type == "collider") _colliders.Add(component);
                else if (CaseConstraint.Is(component)) _constraints.Add(new CaseConstraint(component));
                else _unsupported.Add(component.Type);
            }
            foreach (CaseChain chain in _chains.Where(chain => chain.Model != (int)BehaviourModel.V1)) _unsupported.Add("model");
            FindJoints();
            Describe();
            foreach (CaseEvent change in input.Events)
                if (change.Kind == CaseEventKind.Params && input.Components[change.Component].Type == "collider") _unsupported.Add("changes of a collider");
            if (_unsupported.Count > 0) throw new NotSupportedYetException(_unsupported);
            _simulation = new SimScene(_description, origin, useJobs);
        }

        // The same as nothing else, so whatever is in the scene then belongs to the node itself.
        private static LocalPose Nothing => new LocalPose(float.NaN, new quaternion(float.NaN, float.NaN, float.NaN, float.NaN), float.NaN);

        public Trajectory Play()
        {
            var poses = new Trajectory(_input.Frames, _input.ObservedNodes.Length);
            int next = 0;
            for (int frame = 0; frame < _input.Frames; frame++)
            {
                for (int i = 0; i < _input.DrivenNodes.Length; i++) _scene.Local[_input.DrivenNodes[i]] = _input.Driven[frame, i];
                for (; next < _input.Events.Length && _input.Events[next].Frame <= frame; next++) Run(_input.Events[next]);
                if (_isOutdated) Rebuild();
                for (int i = 0; i < _constraints.Count; i++)
                    if (_moved.Contains(_constraints[i].Component.Target)) _simulation.Block.SetConstraintPose(i, _scene.Local[_constraints[i].Component.Target]);
                _moved.Clear();
                Switch();
                GiveInput();
                _simulation.Advance(_input.DeltaTimes[frame]);

                for (int node = 0; node < _simulated.Length; node++)
                    if (IsSwinging(node) || IsConstrained(node)) _written[node] = _scene.Local[node] = _simulation.GetOutputLocal(_simulated[node]);
                for (int i = 0; i < _input.ObservedNodes.Length; i++)
                {
                    WorldPose pose = _scene.World(_input.ObservedNodes[i]);
                    poses[frame, i] = new RigidTransform(pose.Rotation, pose.Position);
                }
            }
            return poses;
        }

        public void Dispose() => _simulation.Dispose();

        private void Run(CaseEvent change)
        {
            switch (change.Kind)
            {
                case CaseEventKind.ComponentEnabled:
                    _enabled[change.Component] = change.On;
                    break;
                case CaseEventKind.NodeActive:
                    _scene.SetActive(change.Node, change.On);
                    break;
                case CaseEventKind.Params:
                    int index = _constraints.FindIndex(constraint => constraint.Component == _input.Components[change.Component]);
                    if (index < 0)
                    {
                        ChangeChain(_chains.FindIndex(other => other.Component == _input.Components[change.Component]), change.Params);
                        break;
                    }
                    _isOutdated |= _constraints[index].Change(change.Params);
                    if (!_isOutdated) Update(index);
                    break;
                case CaseEventKind.Parent:
                    // Not only roots: other bones can leave a chain, and anything can come into one.
                    _isOutdated |= IsSimulated(_scene.Parent(change.Node)) || IsSimulated(change.Parent);
                    _scene.SetParent(change.Node, change.Parent, change.KeepWorld);
                    _moved.Add(change.Node);
                    int chain = _chainOf[change.Node];
                    if (chain < 0 || _chains[chain].Component.Root != change.Node || !_chains[chain].IsRunning) break;
                    // events.md, E3. The root goes back to its rest pose on its own.
                    _simulation.Block.RestartChain(chain);
                    break;
            }
        }

        // events.md, E6.
        private void ChangeChain(int index, Json json)
        {
            CaseChain chain = _chains[index];
            _isOutdated |= chain.Apply(json);
            if (_isOutdated) return;
            ChainMotion motion = _description.Chains[index].Motion;
            ChainMotionReader.Read(chain.Settings, chain.BonesAreAnimated, _curvePositions[index], motion);
            _simulation.Block.SetChainMotion(index, motion);
        }

        private void TakeRestPose(int node)
        {
            _rest[node] = _scene.Local[node];
            _written[node] = Nothing;
        }

        // Other sources need another simulation.
        private void Update(int index)
        {
            CaseConstraint constraint = _constraints[index];
            SimBlock block = _simulation.Block;
            block.SetConstraintSettings(index, constraint.Settings);
            block.SetConstraintWeight(index, constraint.Weight);
            int item = 0;
            foreach (SourceDescription source in constraint.Sources.Where(source => source.Node >= 0))
            {
                block.SetSourceWeight(index, item, source.Weight);
                block.SetSourceOffset(index, item++, source.Offset);
            }
        }

        // As in LiveBlock.ContinueFrom.
        private void Rebuild()
        {
            _isOutdated = false;
            SimScene old = _simulation;
            int[] oldSimulated = _simulated;
            Dictionary<(InputKind, int), int> oldInputs = _inputs;
            FindJoints();
            Describe();
            _simulation = new SimScene(_description, _origin, _useJobs);

            int[] sameNode = Enumerable.Repeat(-1, _simulation.Block.NodeCount).ToArray();
            void Match(int place, int oldPlace) => sameNode[_simulation.Block.NodeIndex(place)] = old.Block.NodeIndex(oldPlace);
            foreach (KeyValuePair<(InputKind Kind, int Node), int> input in _inputs)
            {
                if (oldInputs.TryGetValue(input.Key, out int place)) Match(input.Value, place);
                else if (input.Key.Kind == InputKind.LocalOf && oldSimulated[input.Key.Node] >= 0) Match(input.Value, oldSimulated[input.Key.Node]);
            }
            for (int node = 0; node < _simulated.Length; node++)
            {
                if (_simulated[node] < 0) continue;
                if (oldSimulated[node] >= 0) Match(_simulated[node], oldSimulated[node]);
                else if (oldInputs.TryGetValue((InputKind.LocalOf, node), out int place)) Match(_simulated[node], place);
            }

            _simulation.Block.ContinueFrom(old.Block, sameNode);
            for (int i = 0; i < _chains.Count; i++)
            {
                if (!_chains[i].IsRunning) continue;
                foreach (int node in _chains[i].Joints) _simulation.SetInputLocal(_simulated[node], _scene.Local[node]);
                _simulation.Block.ContinueChain(i, old.Block, i, sameNode);
            }
            for (int i = 0; i < _constraints.Count; i++) _simulation.Block.ContinueConstraint(i, old.Block, i);
            old.Dispose();
        }

        // Starts and stops chains, events.md E1 and E2, and constraints, constraints.md C19.
        private void Switch()
        {
            for (int i = 0; i < _chains.Count; i++)
            {
                CaseChain chain = _chains[i];
                bool run = IsOn(chain.Component) && _scene.IsActive(chain.Component.Root);
                if (run == chain.IsRunning) continue;
                chain.IsRunning = run;
                for (int node = 0; run && node < _rest.Length; node++)
                {
                    // Also those that the chain leaves out, as it can get them later.
                    if (!IsBelow(node, chain) || (_chainOf[node] != i && IsSwinging(node))) continue;
                    TakeRestPose(node);
                    if (_chainOf[node] >= 0) _simulation.Block.SetRestLocal(_simulation.Block.NodeIndex(_simulated[node]), _rest[node]);
                }
                if (!run && chain.ResetOnDisable)
                    foreach (int node in chain.Joints) PutIntoRestPose(node);
                _simulation.Block.SetChainActive(i, run);
            }
            for (int i = 0; i < _colliders.Count; i++) _simulation.Block.SetColliderActive(i, IsOn(_colliders[i]));
            for (int i = 0; i < _constraints.Count; i++)
            {
                CaseConstraint constraint = _constraints[i];
                bool run = IsOn(constraint.Component) && constraint.Active;
                if (run == constraint.IsRunning) continue;
                constraint.IsRunning = run;
                if (run) _simulation.Block.StartConstraint(i, _scene.Local[constraint.Component.Target]);
                else _simulation.Block.SetConstraintActive(i, false);
            }
        }

        private bool IsOn(ComponentData component) => _enabled[Array.IndexOf(_input.Components, component)] && _scene.IsActive(component.Node);

        private bool IsSimulated(int node) => node >= 0 && _simulated[node] >= 0;

        private bool IsSwinging(int node) => _chainOf[node] >= 0 && _chains[_chainOf[node]].IsRunning;

        private bool IsConstrained(int node) => _constraints.Exists(constraint => constraint.IsRunning && constraint.Component.Target == node);

        private void PutIntoRestPose(int node)
        {
            _scene.Local[node].Position = _rest[node].Position;
            _scene.Local[node].Rotation = _rest[node].Rotation;
        }

        // Whatever the simulation wrote in the last frame must not come back as the input (chain.md, N6).
        private void GiveInput()
        {
            for (int node = 0; node < _simulated.Length; node++)
            {
                if (_simulated[node] < 0) continue;
                PoseParts animated = TakeInputJob.FindAnimated(_scene.Local[node], _written[node], ref _animated[node]);
                if (!_driven[node] && (IsSwinging(node) || IsConstrained(node))) _scene.Local[node] = _animated[node];
                if (!_driven[node] && IsSwinging(node)) PutIntoRestPose(node);
                _simulation.SetInputLocal(_simulated[node], _scene.Local[node]);
                _simulation.Block.SetAnimatedParts(_simulation.Block.NodeIndex(_simulated[node]), animated);
            }
            foreach (KeyValuePair<(InputKind Kind, int Node), int> input in _inputs)
            {
                int node = input.Key.Node;
                switch (input.Key.Kind)
                {
                    case InputKind.WorldOf:
                        _simulation.SetInputWorld(input.Value, _scene.World(node));
                        break;
                    case InputKind.WorldOfParent:
                        _simulation.SetInputWorld(input.Value, _scene.World(_scene.Parent(node)));
                        break;
                    case InputKind.WorldOfTop:
                        _simulation.SetInputWorld(input.Value, _scene.World(_scene.TopAbove(node)));
                        break;
                    case InputKind.LocalOf:
                        _simulation.SetInputLocal(input.Value, _scene.Local[node]);
                        break;
                }
            }
        }

        private void Describe()
        {
            _description = new SimDescription();
            _simulated = _input.Nodes.Select(_ => -1).ToArray();
            _inputs = new Dictionary<(InputKind, int), int>();
            for (int node = 0; node < _simulated.Length; node++) AddIfMoved(node);
            foreach (ComponentData collider in _colliders)
            {
                int node = IsSimulated(collider.Node) ? _simulated[collider.Node] : AddWorldInput(InputKind.WorldOf, collider.Node);
                _description.Colliders.Add(new ColliderDescription { Node = node, Settings = ReadCollider(collider.Params) });
            }
            _curvePositions.Clear();
            foreach (CaseChain chain in _chains) AddChain(chain);
            foreach (CaseConstraint constraint in _constraints) AddConstraint(constraint);
        }

        // Also what hangs from something that moves.
        private void AddIfMoved(int node)
        {
            if (_simulated[node] >= 0) return;
            int parent = _scene.Parent(node);
            if (parent >= 0) AddIfMoved(parent);
            int above = parent < 0 ? -1 : _simulated[parent];
            if (above < 0 && _chainOf[node] < 0 && !_constraints.Exists(constraint => constraint.Component.Target == node)) return;
            if (above < 0) above = AddWorldInput(InputKind.WorldOfParent, node);
            _simulated[node] = AddNode(new NodeDescription { Parent = above, Rest = _rest[node] });
        }

        private int AddNode(NodeDescription node)
        {
            _description.Nodes.Add(node);
            return _description.Nodes.Count - 1;
        }

        private int AddWorldInput(InputKind kind, int node) => AddInput(kind, node, new NodeDescription { WorldInput = true });

        private int AddInput(InputKind kind, int node, NodeDescription description)
        {
            if (!_inputs.TryGetValue((kind, node), out int place)) _inputs.Add((kind, node), place = AddNode(description));
            return place;
        }

        // Something to follow. Also needs its local pose, as in SceneDescriptionBuilder.
        private int AddSource(int node) => IsSimulated(node)
            ? _simulated[node]
            : AddInput(InputKind.LocalOf, node, new NodeDescription { Parent = AddWorldInput(InputKind.WorldOfParent, node), Rest = _rest[node] });

        private void AddConstraint(CaseConstraint constraint)
        {
            var description = new ConstraintDescription
            {
                Kind = constraint.Kind,
                Target = _simulated[constraint.Component.Target],
                Order = Array.IndexOf(_input.Components, constraint.Component),
                UpNode = constraint.UpNode < 0 ? -1 : AddSource(constraint.UpNode),
                Weight = constraint.Weight,
                Settings = constraint.Settings,
                Active = constraint.IsRunning,
                HasEmptySources = constraint.Sources.Any(source => source.Node < 0)
            };
            foreach (SourceDescription source in constraint.Sources.Where(source => source.Node >= 0))
                description.Sources.Add(new SourceDescription(AddSource(source.Node), source.Weight, source.Offset));
            _description.Constraints.Add(description);
        }

        // Which bones belong to which chain, in the hierarchy as it is now. Those that don't belong to one any more go back to their rest
        // pose, as in LiveBlock.PutBackBones.
        private void FindJoints()
        {
            int[] before = (int[])_chainOf.Clone();
            for (int node = 0; node < _chainOf.Length; node++) _chainOf[node] = -1;
            for (int i = 0; i < _chains.Count; i++)
            {
                CaseChain chain = _chains[i];
                var joints = new List<int>();
                AddJoints(i, chain.Component.Root, joints);
                chain.Joints = joints.ToArray();
            }
            for (int node = 0; node < _chainOf.Length; node++)
            {
                bool isLeftOut = before[node] >= 0 && _chains[before[node]].IsRunning && _chainOf[node] < 0;
                if (isLeftOut && _scene.Parent(node) == _parentOf[node]) PutIntoRestPose(node);
                if (isLeftOut) _written[node] = Nothing;
                bool isBelow = _chains.Exists(chain => IsBelow(node, chain));
                if (isBelow && !_hasRest[node]) TakeRestPose(node);
                _hasRest[node] = isBelow;
                _parentOf[node] = _scene.Parent(node);
            }
        }

        private bool IsBelow(int node, CaseChain chain)
        {
            while (node >= 0 && node != chain.Component.Root) node = _scene.Parent(node);
            return node >= 0;
        }

        private void AddJoints(int chain, int node, List<int> joints)
        {
            if (_chains[chain].Ignored.Contains(node)) return;
            if (_chainOf[node] >= 0) _unsupported.Add("chains with the same root");
            _chainOf[node] = chain;
            joints.Add(node);
            // As with ExcludeOtherChains (mixed.md, M5).
            for (int child = 0; child < _chainOf.Length; child++)
                if (_scene.Parent(child) == node && !_chains.Exists(other => other.Component.Root == child)) AddJoints(chain, child, joints);
        }

        private void AddChain(CaseChain chain)
        {
            int top = _scene.TopAbove(chain.Component.Root);
            var description = new ChainDescription
            {
                Order = Array.IndexOf(_input.Components, chain.Component),
                BranchTurn = chain.BranchMode == BranchMode.Still ? BranchTurn.None : chain.BranchMode == BranchMode.Average ? BranchTurn.Average : BranchTurn.FirstChild,
                LocomotionNode = IsSimulated(top) ? _simulated[top] : AddWorldInput(InputKind.WorldOfTop, chain.Component.Root),
                Motion = new ChainMotion(),
                Active = chain.IsRunning
            };
            foreach (Json collider in chain.Colliders)
            {
                int index = _colliders.IndexOf(_input.Components[collider.Index(_input.Components.Length, "components")]);
                if (index < 0) throw collider.Error("isn't a collider");
                description.Colliders.Add(index);
            }

            var parents = new List<int>();
            foreach (int node in chain.Joints)
            {
                parents.Add(Array.IndexOf(chain.Joints, _scene.Parent(node)));
                description.Nodes.Add(_simulated[node]);
            }
            for (int i = 0; i < chain.Joints.Length && math.any(chain.TipOffset != 0f); i++)
            {
                if (parents.Contains(i)) continue;
                parents.Add(i);
                var tip = new NodeDescription { Parent = _simulated[chain.Joints[i]], Virtual = true, Rest = new LocalPose(chain.TipOffset, quaternion.identity, 1f) };
                description.Nodes.Add(AddInput(InputKind.TipOf, chain.Joints[i], tip));
            }
            _curvePositions.Add(CurvePositions.Find(parents.ToArray(), chain.BranchMode));
            ChainMotionReader.Read(chain.Settings, chain.BonesAreAnimated, _curvePositions[_curvePositions.Count - 1], description.Motion);
            _description.Chains.Add(description);
        }

        private static ColliderSettings ReadCollider(Json json)
        {
            var shape = json["shape"].OneOf<ColliderShape>();
            var settings = new ColliderSettings
            {
                Kind = shape == ColliderShape.Plane ? ColliderKind.Plane : shape == ColliderShape.Capsule ? ColliderKind.Capsule : ColliderKind.Sphere,
                Position = json["offset"].Float3,
                Rotation = json["rotation"].Rotation,
                Inside = json["inside"].Bool,
                BonesAsSpheres = json["boneAsSphere"].Bool
            };
            // Not every shape has all of them.
            if (json.Optional("radiusMeters") is Json radius) settings.Radius = (float)radius.Number;
            if (json.Optional("heightMeters") is Json height) settings.Height = (float)height.Number;
            json.RejectOthers();
            return settings;
        }
    }
}
