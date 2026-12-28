using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    internal enum BoneInput : byte
    {
        // Nothing that is switched on controls it, so it stays as it is in the scene and isn't written.
        Scene,

        // The last pose that something else gave it.
        Animated,

        // The same, but only constraints control it. They go on from whatever has just been written there (C14 in constraints.md).
        Constrained,

        Rest
    }

    // An object that the simulation can write to.
    internal struct Bone
    {
        public int Node;
        public BoneInput Input;
    }

    // The first bone of a chain, if nothing but scripts and the like can move it. See LiveBlock.FindMovedRoots.
    internal struct MovedRoot
    {
        // For each number of a rotation, so about 0.001 degrees. Something that only moves an object can still read its rotation in the world and
        // write it back, which changes the last bits in every object above. Up to 1e-6 was lost like that below 60 objects, and through angles
        // up to 7e-6 for a bone half a degree from straight up.
        private const float kSameRotation = 1e-5f;

        // Index in TakeInputJob.Bones.
        public int Bone;

        // Only until the next frame, with IsTaken: what was in the scene when the rest pose was taken from there.
        public LocalPose Taken;

        // With HasMoved: its rest pose, which the description of the block doesn't have yet. As it is in the scene, so not normalized again.
        public LocalPose Rest;
        public RootTurn Turn;
        private byte _isTaken;
        private byte _hasMoved;

        public bool IsTaken
        {
            readonly get => _isTaken != 0;
            set => _isTaken = value ? (byte)1 : (byte)0;
        }

        public bool HasMoved
        {
            readonly get => _hasMoved != 0;
            set => _hasMoved = value ? (byte)1 : (byte)0;
        }

        // Wherever something has put it since the simulation wrote it is where it rests from now on. The chain itself never moves it, it only
        // turns it. Constrained: what belongs to a constraint. DeltaTime: since the last call. False if nothing has changed.
        public bool Follow(in LocalPose scene, in LocalPose written, PoseParts constrained, float deltaTime)
        {
            if (!scene.IsFinite) return false;
            LocalPose known = IsTaken ? Taken : written;
            PoseParts moved = FindMoved(scene, known) & ~constrained;
            if ((moved & PoseParts.Rotation) == 0) Turn.Wait(deltaTime);
            if (moved == PoseParts.None) return false;
            if ((moved & PoseParts.Position) != 0) Rest.Position = scene.Position;
            if ((moved & PoseParts.Rotation) != 0) Rest.Rotation = Turn.Take(scene.Rotation, known.Rotation, Rest.Rotation, deltaTime);
            HasMoved = true;
            return true;
        }

        // What something has done with a bone since the simulation left it like this. All of it if that is NaN. Without the scale, which always
        // belongs to something else.
        public static PoseParts FindMoved(in LocalPose scene, in LocalPose written)
        {
            var moved = PoseParts.None;
            if (math.any(scene.Position != written.Position)) moved |= PoseParts.Position;
            if (!IsSame(scene.Rotation, written.Rotation)) moved |= PoseParts.Rotation;
            return moved;
        }

        // Both signs are the same rotation, and half of those that go through angles get the other one. NaN is never the same.
        public static bool IsSame(quaternion a, quaternion b) =>
            math.all(math.abs(a.value - b.value) <= kSameRotation) || math.all(math.abs(a.value + b.value) <= kSameRotation);
    }

    // An object whose world pose is read, or one above such an object.
    internal struct WorldObject
    {
        // -1 if only its scale matters.
        public int Node;

        // Index of the one above it, which always comes first. -1 at the top.
        public int Parent;
    }

    // To tell whether an object went somewhere else by itself, or because of something above it.
    internal struct Place
    {
        public float3 Local;

        // Not relative to the origin of the block.
        public float4x4 World;

        // Nothing is further than NaN.
        public static Place Unknown => new Place { Local = float.NaN, World = float.NaN };
    }

    // The transforms are the bones, then the other objects with a local pose, then the world objects.
    [BurstCompile]
    internal struct ReadTransformsJob : IJobParallelForTransform
    {
        // Node of each bone and other object with a local pose.
        [ReadOnly] public NativeArray<int> LocalNodes;
        [ReadOnly] public NativeArray<WorldObject> WorldObjects;

        // What is in the scene now, for each bone.
        [NativeDisableParallelForRestriction] public NativeArray<LocalPose> Scene;
        [NativeDisableParallelForRestriction] public NativeArray<LocalPose> InputLocal;
        [NativeDisableParallelForRestriction] public NativeArray<WorldPose> World;

        // Only of the object itself. TakeInputJob adds what is above.
        [NativeDisableParallelForRestriction] public NativeArray<float3> Mirror;
        [NativeDisableParallelForRestriction] public NativeArray<Place> Places;
        public float3 Origin;

        public void Execute(int index, TransformAccess transform)
        {
            // It was destroyed. Until the block is built again it keeps its last pose.
            if (!transform.isValid) return;

            if (index < LocalNodes.Length)
            {
                LocalPose pose = ReadLocal(transform);
                if (index < Scene.Length) Scene[index] = pose;
                else InputLocal[LocalNodes[index]] = TakeInputJob.Normalize(pose);
                return;
            }

            int place = index - LocalNodes.Length;
            Mirror[place] = math.select(new float3(1f), new float3(-1f), (float3)transform.localScale < 0f);
            float4x4 matrix = transform.localToWorldMatrix;
            Places[place] = new Place { Local = transform.localPosition, World = matrix };
            int node = WorldObjects[place].Node;
            if (node < 0) return;
            WorldPose world = WorldPose.FromMatrix(matrix, math.normalizesafe(transform.rotation, quaternion.identity));
            world.Position -= Origin;
            World[node] = world;
        }

        // Not with GetLocalPositionAndRotation: in Unity 2022.3 that swaps the two, and writes past the end of the position.
        public static LocalPose ReadLocal(TransformAccess transform) =>
            new LocalPose(transform.localPosition, transform.localRotation, transform.localScale);
    }

    [BurstCompile]
    internal struct TakeInputJob : IJob
    {
        // For each number of a position, as a part of the largest one on the way through the world. Below 10 objects at random places, which
        // all round again, up to 3.2e-6 of it was lost.
        private const float kLostPosition = 4e-6f;

        [ReadOnly] public NativeArray<Bone> Bones;
        [ReadOnly] public NativeArray<WorldObject> WorldObjects;
        [ReadOnly] public NativeArray<NodeRecord> Nodes;
        public NativeArray<LocalPose> Rest;
        public NativeArray<MovedRoot> MovedRoots;
        [ReadOnly] public NativeArray<LocalPose> Scene;
        [ReadOnly] public NativeArray<LocalPose> Written;
        public NativeArray<LocalPose> Animated;
        public NativeArray<float3> Mirror;
        public NativeArray<LocalPose> InputLocal;
        public NativeArray<PoseParts> AnimatedParts;
        public NativeArray<WorldPose> World;

        // Of each world object, in this frame and the last one.
        [ReadOnly] public NativeArray<Place> Places;
        public NativeArray<Place> LastPlaces;
        public NativeArray<bool> PlaceJumped;

        // Of each world object: how far a movement base has taken it in this frame, which isn't a jump. See TransformLink.SetCarried.
        [ReadOnly] public NativeArray<float3> Carried;

        // Of each node.
        public NativeArray<bool> Jumped;
        public float JumpDistance;

        // World is relative to it.
        public float3 Origin;

        // Of the frame. Only for MovedRoots.
        public float DeltaTime;

        public void Execute()
        {
            for (int i = 0; i < WorldObjects.Length; i++)
            {
                WorldObject obj = WorldObjects[i];
                if (obj.Parent >= 0) Mirror[i] *= Mirror[obj.Parent];
                PlaceJumped[i] = SimData.IsJump(Movement(i) - Carried[i], JumpDistance) || (obj.Parent >= 0 && PlaceJumped[obj.Parent]);
                LastPlaces[i] = Places[i];
                if (obj.Node < 0) continue;
                Jumped[obj.Node] = PlaceJumped[i];
                WorldPose world = World[obj.Node];
                world.Mirror = Mirror[i];
                World[obj.Node] = world;
            }

            for (int i = 0; i < MovedRoots.Length; i++)
            {
                MovedRoot root = MovedRoots[i];
                Bone bone = Bones[root.Bone];
                if (bone.Input == BoneInput.Rest && root.Follow(Scene[root.Bone], Written[root.Bone], Nodes[bone.Node].Constrained, DeltaTime))
                    Rest[bone.Node] = Normalize(root.Rest);
                root.IsTaken = false;
                MovedRoots[i] = root;
            }

            for (int i = 0; i < Bones.Length; i++)
            {
                Bone bone = Bones[i];
                LocalPose scene = Scene[i];
                LocalPose animated = Animated[i];
                PoseParts blended = Nodes[bone.Node].Blended;
                PoseParts parts = FindAnimated(scene, Written[i], ref animated);

                // Something can also write back what it has read, like an IK without any weight. Taking that for the animated pose, a chain
                // would swing around the shape that it had at that moment, and a constraint would go a little further in every frame.
                PoseParts own = parts == PoseParts.None ? parts : FindWrittenBack(bone.Node, parts, scene, Written[i], Animated[i]);
                animated = Replace(animated, Animated[i], own);
                Animated[i] = animated;
                LocalPose input = animated;
                if (bone.Input == BoneInput.Scene) input = scene;
                else if (bone.Input == BoneInput.Constrained) input = Replace(animated, scene, own & ~blended);
                else if (bone.Input == BoneInput.Rest)
                {
                    // Chains don't change the scale, so it always belongs to something else. What a constraint blends with the animation
                    // needs that even if the chain doesn't.
                    input = Replace(Rest[bone.Node], animated, PoseParts.Scale | blended);
                }
                else parts &= ~own;
                AnimatedParts[bone.Node] = parts;

                // The rotation of a rest pose already has length 1. Normalizing it again can change the last bit, and ChainStepper.UseRestPoses would
                // take that for another pose in every frame.
                bool isRestRotation = bone.Input == BoneInput.Rest && (blended & PoseParts.Rotation) == 0;
                InputLocal[bone.Node] = isRestRotation ? input : Normalize(input);
            }
        }

        // Which of these parts are still what the simulation wrote, apart from what is lost when something reads them and sets them again.
        // Where that is the animated pose too, the simulation hasn't moved the bone. Then it doesn't matter which one this is, and it counts as
        // an animation. Otherwise something that adds very little to it in every frame would never get anywhere. Nothing calculates with a local
        // scale on the way.
        private PoseParts FindWrittenBack(int node, PoseParts parts, in LocalPose scene, in LocalPose written, in LocalPose animated)
        {
            var own = PoseParts.None;
            if ((parts & PoseParts.Rotation) != 0 && MovedRoot.IsSame(scene.Rotation, written.Rotation) &&
                !MovedRoot.IsSame(written.Rotation, animated.Rotation)) own |= PoseParts.Rotation;
            int parent = Nodes[node].Parent;
            if ((parts & PoseParts.Position) == 0 || parent < 0) return own;
            float farthest = 0f;
            for (int above = parent; above >= 0; above = Nodes[above].Parent)
                farthest = math.max(farthest, math.cmax(math.abs(World[above].Position + Origin)));
            if (IsWrittenBack(scene.Position, written.Position, animated.Position, World[parent].Linear, farthest)) own |= PoseParts.Position;
            return own;
        }

        // The same for a local position. It is rounded wherever it goes through on its way to the world and back, so what is lost depends on how
        // far from the center of the world that is. Axes: of the parent. Farthest: the largest coordinate of the objects above, in the world.
        public static bool IsWrittenBack(float3 scene, float3 written, float3 animated, in float3x3 axes, float farthest)
        {
            var scale = new float3(math.length(axes.c0), math.length(axes.c1), math.length(axes.c2));
            float largest = math.max(farthest, math.cmax(math.abs(math.mul(axes, written))));

            // Nothing comes back along an axis without any size.
            float3 loss = math.select(kLostPosition * largest / scale, 0f, scale == 0f);
            return math.all(math.abs(scene - written) <= loss) && math.any(math.abs(written - animated) > loss);
        }

        private float3 Movement(int index)
        {
            Place now = Places[index];
            Place last = LastPlaces[index];
            // It has got another parent, so the local positions have nothing to do with each other.
            if (math.any(math.isnan(last.Local))) return now.World.c3.xyz - last.World.c3.xyz;
            float3 movement = now.Local - last.Local;
            int parent = WorldObjects[index].Parent;
            return parent < 0 ? movement : math.mul(new float3x3(Places[parent].World), movement);
        }

        public static LocalPose Normalize(LocalPose pose)
        {
            pose.Rotation = math.normalizesafe(pose.Rotation, quaternion.identity);
            return pose;
        }

        public static LocalPose Replace(LocalPose pose, in LocalPose other, PoseParts parts)
        {
            if ((parts & PoseParts.Position) != 0) pose.Position = other.Position;
            if ((parts & PoseParts.Rotation) != 0) pose.Rotation = other.Rotation;
            if ((parts & PoseParts.Scale) != 0) pose.Scale = other.Scale;
            return pose;
        }

        // The scene still has what the simulation wrote unless something else moved the bone since then. Taking that for an
        // animated pose would add the motion to itself. Each part by itself, as most animations only turn bones.
        internal static PoseParts FindAnimated(in LocalPose scene, in LocalPose written, ref LocalPose animated)
        {
            var parts = PoseParts.None;
            if (math.any(scene.Position != written.Position))
            {
                animated.Position = scene.Position;
                parts |= PoseParts.Position;
            }
            if (math.any(scene.Rotation.value != written.Rotation.value))
            {
                animated.Rotation = scene.Rotation;
                parts |= PoseParts.Rotation;
            }
            if (math.any(scene.Scale != written.Scale))
            {
                animated.Scale = scene.Scale;
                parts |= PoseParts.Scale;
            }
            return parts;
        }
    }

    // Unity runs everything below one root on one thread, in any order. Local values don't depend on that order.
    [BurstCompile]
    internal struct WriteTransformsJob : IJobParallelForTransform
    {
        [ReadOnly] public NativeArray<Bone> Bones;
        [ReadOnly] public NativeArray<LocalPose> Scene;
        [ReadOnly] public NativeArray<LocalPose> OutputLocal;
        public NativeArray<LocalPose> Written;

        // How long something that is switched on has controlled the bone since something else last moved it, in seconds.
        public NativeArray<float> SinceMoved;

        // Of the frame.
        public float DeltaTime;

        public void Execute(int index, TransformAccess transform)
        {
            // It was destroyed. If another one came in the same frame, nobody has noticed yet, see HierarchyWatch.
            if (!transform.isValid) return;

            Bone bone = Bones[index];
            if (bone.Input == BoneInput.Scene) return;
            LocalPose scene = Scene[index];
            SinceMoved[index] = IsMoved(scene, Written[index]) ? 0f : SinceMoved[index] + DeltaTime;
            LocalPose output = OutputLocal[bone.Node];
            if (!output.IsFinite) return;

            bool moves = math.any(output.Position != scene.Position);
            bool turns = moves || math.any(output.Rotation.value != scene.Rotation.value);
            bool scales = math.any(output.Scale != scene.Scale);
            if (turns) transform.SetLocalPositionAndRotation(output.Position, output.Rotation);
            if (scales) transform.localScale = output.Scale;

            // Read again, because the next frame compares with what Unity made of it. Without a change that is what was read in this frame. A rotation
            // is always read when it was set, also the same one: Unity normalizes it, which can change the last bit.
            Written[index] = new LocalPose(
                moves ? (float3)transform.localPosition : scene.Position,
                turns ? (quaternion)transform.localRotation : scene.Rotation,
                scales ? (float3)transform.localScale : scene.Scale);
        }

        // Written: from the last frame. Nobody knows it for NaN.
        private static bool IsMoved(in LocalPose scene, in LocalPose written) =>
            (math.any(scene.Position != written.Position) && !math.any(math.isnan(written.Position))) ||
            (math.any(scene.Rotation.value != written.Rotation.value) && !math.any(math.isnan(written.Rotation.value)));
    }
}
