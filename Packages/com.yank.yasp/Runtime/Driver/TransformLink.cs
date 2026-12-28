using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Takes poses from the scene to a block and back.
    internal sealed class TransformLink : IDisposable
    {
        // Objects for each batch. Reading is too quick to be worth a thread for only a few.
        private const int kReadBatch = 64;

        // In seconds. Something that moves a bone in every frame has done so within this. Longer than a step of the physics, as an Animator can go
        // by that.
        private const float kOften = 0.1f;

        private readonly SimBlock _sim;

        // For each node, or -1 if nothing in the block writes to it.
        private readonly int[] _boneOfNode;

        // For each world object.
        private readonly Transform[] _worldTransforms;
        private readonly Dictionary<Transform, int> _placeOf = new Dictionary<Transform, int>();

        private TransformAccessArray _read;
        private TransformAccessArray _write;
        private NativeArray<int> _localNodes;
        private NativeArray<WorldObject> _worldObjects;
        private NativeArray<float3> _mirror;
        private NativeArray<Place> _places;
        private NativeArray<Place> _lastPlaces;
        private NativeArray<bool> _placeJumped;
        private NativeArray<float3> _carried;
        private bool _isCarried;

        // One for each bone.
        private NativeArray<Bone> _bones;
        private NativeArray<LocalPose> _scene;
        private NativeArray<LocalPose> _written;
        private NativeArray<LocalPose> _animated;
        private NativeArray<float> _sinceMoved;

        private NativeArray<MovedRoot> _movedRoots;

        // The object of each node of the description, or null.
        public TransformLink(SimBlock sim, IReadOnlyList<Transform> objects)
        {
            _sim = sim;
            NativeArray<NodeRecord> nodes = sim.Data.Nodes;
            var objectOfNode = new Transform[nodes.Length];
            for (int i = 0; i < objects.Count; i++) objectOfNode[sim.NodeIndex(i)] = objects[i];

            var bones = new List<Bone>();
            var boneObjects = new List<Transform>();
            var otherNodes = new List<int>();
            var worldObjects = new List<WorldObject>();
            var worldTransforms = new List<Transform>();
            _boneOfNode = new int[nodes.Length];
            for (int node = 0; node < nodes.Length; node++)
            {
                _boneOfNode[node] = -1;
                if (nodes[node].Has(NodeFlags.Virtual)) continue;
                if (nodes[node].Has(NodeFlags.WorldInput))
                {
                    int place = AddWithParents(objectOfNode[node], worldObjects, worldTransforms, _placeOf);
                    worldObjects[place] = new WorldObject { Node = node, Parent = worldObjects[place].Parent };
                }
                else if (nodes[node].Has(NodeFlags.Written))
                {
                    _boneOfNode[node] = bones.Count;
                    bones.Add(new Bone { Node = node });
                    boneObjects.Add(objectOfNode[node]);
                }
                else otherNodes.Add(node);
            }

            var localNodes = new List<int>();
            foreach (Bone bone in bones) localNodes.Add(bone.Node);
            localNodes.AddRange(otherNodes);
            var read = new List<Transform>(boneObjects);
            foreach (int node in otherNodes) read.Add(objectOfNode[node]);
            read.AddRange(worldTransforms);

            _read = new TransformAccessArray(read.ToArray());
            _write = new TransformAccessArray(boneObjects.ToArray());
            _localNodes = new NativeArray<int>(localNodes.ToArray(), Allocator.Persistent);
            _worldObjects = new NativeArray<WorldObject>(worldObjects.ToArray(), Allocator.Persistent);
            _worldTransforms = worldTransforms.ToArray();
            _mirror = new NativeArray<float3>(worldObjects.Count, Allocator.Persistent);
            _places = new NativeArray<Place>(worldObjects.Count, Allocator.Persistent);
            _lastPlaces = new NativeArray<Place>(worldObjects.Count, Allocator.Persistent);
            _placeJumped = new NativeArray<bool>(worldObjects.Count, Allocator.Persistent);
            _carried = new NativeArray<float3>(worldObjects.Count, Allocator.Persistent);
            _bones = new NativeArray<Bone>(bones.ToArray(), Allocator.Persistent);
            _scene = new NativeArray<LocalPose>(bones.Count, Allocator.Persistent);
            _written = new NativeArray<LocalPose>(bones.Count, Allocator.Persistent);
            _animated = new NativeArray<LocalPose>(bones.Count, Allocator.Persistent);
            _sinceMoved = new NativeArray<float>(bones.Count, Allocator.Persistent);
            _movedRoots = new NativeArray<MovedRoot>(0, Allocator.Persistent);

            for (int i = 0; i < _written.Length; i++)
            {
                _written[i] = Nothing;
                _sinceMoved[i] = float.PositiveInfinity;
            }
            for (int i = 0; i < _places.Length; i++) _places[i] = _lastPlaces[i] = Place.Unknown;
        }

        // Nothing is the same as NaN, so whatever is in the scene after this is an animated pose.
        public static LocalPose Nothing => new LocalPose(float.NaN, new quaternion(float.NaN, float.NaN, float.NaN, float.NaN), float.NaN);

        // The pose that the simulation left in the scene becomes the one to start from, except for these parts.
        public void ForgetWritten(int node, PoseParts except)
        {
            int index = _boneOfNode[node];
            if (index >= 0) _written[index] = TakeInputJob.Replace(Nothing, _written[index], except);
        }

        // The bone is shown like this now, and the simulation left it so, apart from what something else has moved since then. That is forgotten.
        // Animated: these parts are the last ones that something else gave the bone, but don't count as new.
        public void KeepWritten(int node, in LocalPose shown, PoseParts moved, PoseParts animated)
        {
            int index = _boneOfNode[node];
            _written[index] = TakeInputJob.Replace(shown, Nothing, moved);
            _animated[index] = TakeInputJob.Replace(_animated[index], shown, animated);
        }

        // Whether something else has moved the bone all the time until the chain was switched off, like an Animator does.
        public bool WasMovedOften(int node) => _sinceMoved[_boneOfNode[node]] <= kOften;

        // The nodes of the bones whose rest pose follows whatever moves them, see MovedRoot, with those poses. Before ContinueFrom.
        public void SetMovedRoots(List<int> nodes, List<LocalPose> rest)
        {
            _movedRoots.Dispose();
            _movedRoots = new NativeArray<MovedRoot>(nodes.Count, Allocator.Persistent);
            for (int i = 0; i < nodes.Count; i++) _movedRoots[i] = new MovedRoot { Bone = _boneOfNode[nodes[i]], Rest = rest[i] };
        }

        // The place in that list of one that has moved since the last call: where it rests now. Bone: also what has moved it since the last
        // frame counts, if this isn't null.
        public bool TakeMovedRoot(int index, Transform bone, out LocalPose rest)
        {
            _sim.Complete();
            MovedRoot root = _movedRoots[index];
            if (bone != null) root.Follow(ReadLocal(bone), _written[root.Bone], _sim.Data.Nodes[_bones[root.Bone].Node].Constrained, 0f);
            rest = root.Rest;
            if (!root.HasMoved) return false;
            root.HasMoved = false;
            _movedRoots[index] = root;
            return true;
        }

        // Somebody else has given the bone another rest pose, which comes from this pose in the scene. So that doesn't have to be looked at again.
        public void SetMovedRoot(int node, in LocalPose rest, in LocalPose shown)
        {
            for (int i = 0; i < _movedRoots.Length; i++)
            {
                MovedRoot root = _movedRoots[i];
                if (root.Bone != _boneOfNode[node]) continue;
                _movedRoots[i] = new MovedRoot { Bone = root.Bone, Rest = rest, Taken = shown, IsTaken = true };
            }
        }

        // What the simulation left in the scene, or NaN.
        public LocalPose GetWritten(int node) => _written[_boneOfNode[node]];

        // The last pose that something else gave the bone.
        public LocalPose GetAnimated(int node) => _animated[_boneOfNode[node]];

        // As if the simulation had left the pose in the scene that is there now, and something else had given the bone the other one.
        public void Replace(int node, in LocalPose shown, in LocalPose animated)
        {
            _written[_boneOfNode[node]] = shown;
            _animated[_boneOfNode[node]] = animated;
            SetMovedRoot(node, animated, shown);
        }

        // Removes what the simulation left in the scene. Anything that something else has changed since then stays.
        public void TakeBack(int node, Transform bone, in LocalPose rest)
        {
            int index = _boneOfNode[node];
            if (index < 0) return;
            LocalPose pose = rest;
            TakeInputJob.FindAnimated(ReadLocal(bone), _written[index], ref pose);
            bone.SetLocalPositionAndRotation(pose.Position, pose.Rotation);
        }

        public static LocalPose ReadLocal(Transform transform) => new LocalPose(transform.localPosition, transform.localRotation, transform.localScale);

        // Tips have no object, so nothing has to be chosen for them.
        public void SetInput(int node, BoneInput input)
        {
            int index = _boneOfNode[node];
            if (index < 0) return;
            Bone bone = _bones[index];
            bone.Input = input;
            _bones[index] = bone;
        }

        // Whether something that is switched on moves the object, or one above it.
        public bool IsMoved(int node)
        {
            NativeArray<NodeRecord> nodes = _sim.Data.Nodes;
            for (; node >= 0; node = nodes[node].Parent)
                if (_boneOfNode[node] >= 0 && _bones[_boneOfNode[node]].Input != BoneInput.Scene) return true;
            return false;
        }

        public void ClearInputs()
        {
            for (int i = 0; i < _bones.Length; i++) _bones[i] = new Bone { Node = _bones[i].Node };
        }

        // SameNode: the number that each node had in the other block, or -1. Ran: whether that one has read the scene in the last frame.
        public void ContinueFrom(TransformLink other, int[] sameNode, bool ran)
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                int node = sameNode[_bones[i].Node];
                int bone = node < 0 ? -1 : other._boneOfNode[node];
                if (bone < 0) continue;
                _scene[i] = other._scene[bone];
                _written[i] = other._written[bone];
                _animated[i] = other._animated[bone];
                _sinceMoved[i] = other._sinceMoved[bone];
            }
            for (int i = 0; i < _movedRoots.Length; i++)
            {
                MovedRoot root = _movedRoots[i];
                int node = sameNode[_bones[root.Bone].Node];
                foreach (MovedRoot same in other._movedRoots)
                {
                    if (node < 0 || same.Bone != other._boneOfNode[node]) continue;
                    root.Taken = same.Taken;
                    root.IsTaken = same.IsTaken;
                    root.Turn = same.Turn;
                }
                _movedRoots[i] = root;
            }

            for (int i = 0; i < _worldTransforms.Length; i++)
            {
                if (!other._placeOf.TryGetValue(_worldTransforms[i], out int same)) continue;
                // Several blocks can have read the same object. One that is late knows less.
                if (!ran && !math.isnan(_lastPlaces[i].World.c3.x)) continue;
                Place place = other._lastPlaces[same];
                if (!ReferenceEquals(ParentOf(i), other.ParentOf(same))) place.Local = float.NaN;
                _lastPlaces[i] = place;
            }
        }

        // Read: when it doesn't need the scene any more.
        public JobHandle ScheduleRead(float deltaTime, out JobHandle read)
        {
            SimData data = _sim.Data;
            read = new ReadTransformsJob
            {
                LocalNodes = _localNodes,
                WorldObjects = _worldObjects,
                Scene = _scene,
                InputLocal = data.InputLocal,
                World = data.World,
                Mirror = _mirror,
                Places = _places,
                Origin = data.Origin
            }.ScheduleReadOnly(_read, kReadBatch);
            return new TakeInputJob
            {
                Bones = _bones,
                WorldObjects = _worldObjects,
                Nodes = data.Nodes,
                Rest = data.RestLocal,
                MovedRoots = _movedRoots,
                Scene = _scene,
                Written = _written,
                Animated = _animated,
                Mirror = _mirror,
                InputLocal = data.InputLocal,
                AnimatedParts = data.AnimatedParts,
                World = data.World,
                Places = _places,
                LastPlaces = _lastPlaces,
                PlaceJumped = _placeJumped,
                Carried = _carried,
                Jumped = data.Jumped,
                JumpDistance = data.JumpDistance,
                Origin = data.Origin,
                DeltaTime = deltaTime
            }.Schedule(read);
        }

        public JobHandle ScheduleWrite(JobHandle dependsOn, float deltaTime) => new WriteTransformsJob
        {
            Bones = _bones,
            Scene = _scene,
            OutputLocal = _sim.Data.OutputLocal,
            Written = _written,
            SinceMoved = _sinceMoved,
            DeltaTime = deltaTime
        }.Schedule(_write, dependsOn);

        public void Dispose()
        {
            _read.Dispose();
            _write.Dispose();
            _localNodes.Dispose();
            _worldObjects.Dispose();
            _mirror.Dispose();
            _places.Dispose();
            _lastPlaces.Dispose();
            _placeJumped.Dispose();
            _carried.Dispose();
            _bones.Dispose();
            _scene.Dispose();
            _written.Dispose();
            _animated.Dispose();
            _sinceMoved.Dispose();
            _movedRoots.Dispose();
        }

        // All objects whose pose in the world is read, with everything above them.
        public IReadOnlyList<Transform> WorldTransforms => _worldTransforms;

        // The world object of a transform, or -1.
        public int IndexOf(Transform obj) => Array.IndexOf(_worldTransforms, obj);

        // Where it was in the last frame, in the world. NaN if that isn't known.
        public float3 LastPosition(int worldObject) => _lastPlaces[worldObject].World.c3.xyz;

        // For the next frame: how far a movement base has taken a world object, so that it isn't counted as a jump. Everything below it comes
        // along. Cleared after each frame. After Complete.
        public void SetCarried(int worldObject, float3 move)
        {
            _carried[worldObject] = move;
            _isCarried = true;
        }

        public void ClearCarried()
        {
            if (!_isCarried) return;
            for (int i = 0; i < _carried.Length; i++) _carried[i] = float3.zero;
            _isCarried = false;
        }

        private Transform ParentOf(int worldObject)
        {
            int parent = _worldObjects[worldObject].Parent;
            return parent < 0 ? null : _worldTransforms[parent];
        }

        // Which axes are mirrored can only be told from the scale of every object above.
        private static int AddWithParents(Transform obj, List<WorldObject> objects, List<Transform> transforms, Dictionary<Transform, int> places)
        {
            if (places.TryGetValue(obj, out int known)) return known;
            Transform above = obj.parent;
            int parent = above == null ? -1 : AddWithParents(above, objects, transforms, places);
            places.Add(obj, objects.Count);
            objects.Add(new WorldObject { Node = -1, Parent = parent });
            transforms.Add(obj);
            return objects.Count - 1;
        }
    }
}
