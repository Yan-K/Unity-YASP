using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // How deep the bones of a chain still are inside its colliders, with the shapes of the simulation (ChainCollision).
    internal sealed class Penetration
    {
        private struct Collider
        {
            public int Node;
            public ColliderSettings Settings;
        }

        private sealed class Bone
        {
            public int Node;

            // How many bones are above it.
            public int Depth;

            // The bone ends in the middle of these. Empty at the end of a chain, and there it ends at TipOffset.
            public int[] Ends;
            public float3 TipOffset;

            // Without the scale of Node.
            public float StartRadius;
            public float EndRadius;

            public float ChainLength;
            public Collider[] Colliders;
        }

        // The names in the data set.
        private enum BranchMode { Skip, First, Average }

        private readonly Skeleton _skeleton;
        private readonly List<Bone> _bones = new List<Bone>();

        public Penetration(CaseInput input, Skeleton skeleton)
        {
            _skeleton = skeleton;
            foreach (Skeleton.Chain chain in skeleton.Chains)
            {
                Json settings = chain.Component.Params;
                Collider[] colliders = settings.Optional("colliders")?.Items.Select(index => ReadCollider(index, input.Components)).ToArray();
                if (colliders == null || colliders.Length == 0) continue;

                var bones = new List<Bone>();
                AddBones(bones, chain, settings.Optional("branchMode")?.OneOf<BranchMode>() ?? BranchMode.Skip, chain.Root, 0);
                int longest = bones.Select(bone => bone.Depth + 1).DefaultIfEmpty(1).Max();
                foreach (Bone bone in bones)
                {
                    // Every joint has its own radius, also the one at the end (C5).
                    bone.StartRadius = Evaluate(settings["radiusMeters"], (float)bone.Depth / longest);
                    bone.EndRadius = Evaluate(settings["radiusMeters"], (float)(bone.Depth + 1) / longest);
                    bone.ChainLength = chain.Length > 0 ? chain.Length : 1;
                    bone.Colliders = colliders;
                }
                _bones.AddRange(bones);
            }
        }

        // The deepest that each bone gets from a frame on, divided by the length of its chain. 0 when it stays out. Empty without colliders.
        public float[] Deepest(Trajectory poses, int from)
        {
            var deepest = new float[_bones.Count];
            for (int frame = from; frame < poses.Frames; frame++)
            {
                for (int i = 0; i < deepest.Length; i++)
                {
                    Bone bone = _bones[i];
                    WorldPose node = World(poses, frame, bone.Node);
                    float3 end = bone.Ends.Length == 0 ? node.TransformPoint(bone.TipOffset) : bone.Ends.Aggregate(float3.zero, (sum, child) => sum + _skeleton.Position(poses, frame, child)) / bone.Ends.Length;
                    float size = math.cmax(math.abs(node.LossyScale));
                    var colliding = new CollidingBone { Start = node.Position, StartRadius = bone.StartRadius * size, EndRadius = bone.EndRadius * size };
                    float length = math.distance(node.Position, end);
                    float3 direction = math.normalizesafe(end - node.Position, math.down());
                    foreach (Collider collider in bone.Colliders)
                    {
                        PlacedCollider placed = ChainCollision.Place(collider.Settings, World(poses, frame, collider.Node));
                        if (ChainCollision.Touches(placed, colliding, direction, length, out _, out float depth)) deepest[i] = math.max(deepest[i], depth / bone.ChainLength);
                    }
                }
            }
            return deepest;
        }

        // chain.md, N1 to N3.
        private void AddBones(List<Bone> bones, in Skeleton.Chain chain, BranchMode mode, int node, int depth)
        {
            int[] children = _skeleton.ChildrenOf(node).ToArray();
            if (children.Length == 0 && math.all(chain.TipOffset == 0f)) return;
            if (children.Length < 2 || mode != BranchMode.Skip)
                bones.Add(new Bone { Node = node, Depth = depth++, Ends = mode == BranchMode.First ? children.Take(1).ToArray() : children, TipOffset = chain.TipOffset });
            foreach (int child in children) AddBones(bones, chain, mode, child, depth);
        }

        private static Collider ReadCollider(Json index, ComponentData[] components)
        {
            ComponentData component = components[index.Index(components.Length, "components")];
            if (component.Type != "collider") throw index.Error("isn't a collider");
            Json json = component.Params;
            var settings = new ColliderSettings
            {
                Kind = ReadKind(json["shape"]),
                Position = json["offset"].Float3,
                Rotation = json["rotation"].Rotation,
                Inside = json["inside"].Bool,
                BonesAsSpheres = json["boneAsSphere"].Bool
            };
            if (settings.Kind != ColliderKind.Plane) settings.Radius = (float)json["radiusMeters"].Number;
            if (settings.Kind == ColliderKind.Capsule) settings.Height = (float)json["heightMeters"].Number;
            return new Collider { Node = component.Node, Settings = settings };
        }

        private static ColliderKind ReadKind(Json shape)
        {
            var kind = shape.OneOf<ColliderKind>();
            return kind != ColliderKind.None ? kind : throw shape.Error("isn't a shape");
        }

        private WorldPose World(Trajectory poses, int frame, int node) => WorldPose.FromMatrix(_skeleton.World(poses, frame, node), _skeleton.Rotation(poses, frame, node));

        // A setting that can change along the chain. place is 0 at the root and 1 at the end of the last bone.
        private static float Evaluate(Json setting, float place)
        {
            float value = (float)setting["value"].Number;
            if (!setting["useCurve"].Bool) return value;
            // Keys are a time, a value and two tangents. The data set only has straight lines between them.
            float2[] keys = setting["curve"].Items.Select(key => key.Items.Count == 4 ? new float2((float)key.Items[0].Number, (float)key.Items[1].Number) : throw key.Error("expected 4 numbers")).ToArray();
            if (keys.Length == 0) throw setting["curve"].Error("has no keys");
            int next = Array.FindIndex(keys, key => key.x >= place);
            if (next == 0) return value * keys[0].y;
            if (next < 0) return value * keys[keys.Length - 1].y;
            float2 from = keys[next - 1], to = keys[next];
            return value * math.lerp(from.y, to.y, (place - from.x) / (to.x - from.x));
        }
    }
}
