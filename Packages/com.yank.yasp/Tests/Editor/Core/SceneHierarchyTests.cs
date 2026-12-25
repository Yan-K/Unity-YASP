using System;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // The world that Core works out is the same as that of real scene objects.
    public class SceneHierarchyTests
    {
        private const int kSeeds = 20;

        [Test]
        public void WorldMatchesScene([Values] HierarchyShape shape, [Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            for (uint seed = 1; seed <= kSeeds; seed++)
            {
                using var objects = new SceneObjects(new TestHierarchy(shape, seed));
                float3 origin = shape == HierarchyShape.FarAway ? objects.Local[0].Position + 3f : float3.zero;
                var bounds = new RoundingBounds(objects.Parents, objects.Local, i => objects[i].position, origin);

                // The rest pose is left out, so a node that doesn't follow its input shows up.
                var description = new SimDescription();
                foreach (int parent in objects.Parents) description.Nodes.Add(new NodeDescription { Parent = parent });
                using var scene = new SimScene(description, origin, mode != RunMode.Direct);
                for (int i = 0; i < objects.Count; i++) scene.SetInputLocal(i, objects.Local[i]);
                scene.Advance(0f);
                for (int i = 0; i < objects.Count; i++) AssertSame(objects[i], scene.GetOutputWorld(i), bounds, i, $"Seed {seed}, node {i}");
            }
        }

        // A parent that nothing moves is read from the scene as a matrix and a rotation.
        [Test]
        public void ChildrenOfWorldInputMatchScene([Values] HierarchyShape shape)
        {
            for (uint seed = 1; seed <= kSeeds; seed++)
            {
                using var objects = new SceneObjects(new TestHierarchy(shape, seed));
                var bounds = new RoundingBounds(objects.Parents, objects.Local, i => objects[i].position, float3.zero);

                // Node 1 is a child of node 0, so two levels of scale are involved and the mirrored axes are certain.
                // Everything that isn't below it stays at the world's zero point.
                const int input = 1;
                SimDescription description = new TestHierarchy(shape, seed).Describe();
                description.Nodes[input].Parent = -1;
                description.Nodes[input].WorldInput = true;
                using var scene = new SimScene(description);
                for (int i = 0; i < objects.Count; i++)
                    if (i != input) scene.SetInputLocal(i, objects.Local[i]);
                scene.SetInputWorld(input, WorldPose.FromMatrix(objects[input].localToWorldMatrix, objects[input].rotation));
                scene.Advance(0f);
                for (int i = input; i < objects.Count; i++)
                    if (objects[i].IsChildOf(objects[input]))
                        AssertSame(objects[i], scene.GetOutputWorld(i), bounds, i, $"Seed {seed}, node {i}");
            }
        }

        // The local values that Core finds put the scene object where it was wanted.
        // Below a zero scale it can't always be reached. FlatParentGetsAsCloseAsPossible covers that.
        [Test]
        public void LocalValuesReachTheWantedWorldPose(
            [Values(HierarchyShape.Skewed, HierarchyShape.ExtremeSkew, HierarchyShape.Mirrored, HierarchyShape.Deep, HierarchyShape.FarAway)]
            HierarchyShape shape)
        {
            for (uint seed = 1; seed <= kSeeds / 4; seed++)
            {
                using var objects = new SceneObjects(new TestHierarchy(shape, seed));
                var random = new Random(seed);
                for (int i = objects.Count - 1; i > 0; i--)
                {
                    Transform node = objects[i];
                    WorldPose parent = objects.World(objects.Parents[i]);
                    float3 position = (float3)node.position + random.NextFloat3(-3f, 3f);
                    quaternion rotation = random.NextQuaternionRotation();
                    float3 scale = random.NextFloat3(0.5f, 2f);

                    SimErrors errors = SimErrors.None;
                    LocalPose local = objects.Local[i];
                    local.Position = WorldToLocal.Position(parent, position, local.Position, ref errors);
                    local.Rotation = WorldToLocal.Rotation(parent, rotation);
                    local.Scale = WorldToLocal.Scale(parent, local.Rotation, scale, local.Scale, ref errors);

                    // Many levels of extreme scale really do end up flat. Nothing else may.
                    if (shape == HierarchyShape.ExtremeSkew && errors != SimErrors.None) continue;
                    Assert.AreEqual(SimErrors.None, errors);
                    node.localPosition = local.Position;
                    node.localRotation = local.Rotation;
                    node.localScale = local.Scale;
                    objects.Local[i] = local;

                    var bounds = new RoundingBounds(objects.Parents, objects.Local, n => objects[n].position, float3.zero);
                    string what = $"Seed {seed}, node {i}";
                    PoseAssert.Near(position, node.position, bounds.Position[i], what + " position");
                    PoseAssert.Near(rotation, node.rotation, bounds.Rotation[i], what + " rotation");
                    PoseAssert.Near(scale, node.lossyScale, bounds.Linear[i], what + " lossy scale");
                }
            }
        }

        // Setting the world rotation of a scene object gives the same local rotation.
        [Test]
        public void LocalRotationMatchesScene([Values] HierarchyShape shape)
        {
            for (uint seed = 1; seed <= kSeeds; seed++)
            {
                using var objects = new SceneObjects(new TestHierarchy(shape, seed));
                var bounds = new RoundingBounds(objects.Parents, objects.Local, i => objects[i].position, float3.zero);
                var random = new Random(seed);
                for (int i = objects.Count - 1; i > 0; i--)
                {
                    quaternion wanted = random.NextQuaternionRotation();
                    quaternion local = WorldToLocal.Rotation(objects.World(objects.Parents[i]), wanted);
                    objects[i].rotation = wanted;
                    PoseAssert.Near(objects[i].localRotation, local, bounds.Rotation[i], $"Seed {seed}, node {i}");
                }
            }
        }

        private static void AssertSame(Transform expected, in WorldPose actual, RoundingBounds bounds, int node, string what)
        {
            var matrix = (float4x4)expected.localToWorldMatrix;
            PoseAssert.Near(new float3x3(matrix), actual.Linear, bounds.Linear[node], what + " matrix");
            PoseAssert.Near(matrix.c3.xyz, actual.Position, bounds.Position[node], what + " matrix position");
            PoseAssert.Near(expected.position, actual.Position, bounds.Position[node], what + " position");
            PoseAssert.Near(expected.rotation, actual.Rotation, bounds.Rotation[node], what + " rotation");

            // Multiplies Linear and Rotation, so it has the rounding of both.
            PoseAssert.Near(expected.lossyScale, actual.LossyScale, 2f * bounds.Linear[node], what + " lossy scale");
        }

        // Local holds what the objects really store, which is also what a component would read.
        private sealed class SceneObjects : IDisposable
        {
            public readonly int[] Parents;
            public readonly LocalPose[] Local;
            private readonly Transform[] _objects;

            public SceneObjects(TestHierarchy hierarchy)
            {
                Parents = hierarchy.Parents;
                Local = new LocalPose[Parents.Length];
                _objects = new Transform[Parents.Length];
                for (int i = 0; i < Parents.Length; i++)
                {
                    Transform node = new GameObject("Node " + i).transform;
                    _objects[i] = node;
                    if (Parents[i] >= 0) node.SetParent(_objects[Parents[i]], false);
                    node.localPosition = hierarchy.Local[i].Position;
                    node.localRotation = hierarchy.Local[i].Rotation;
                    node.localScale = hierarchy.Local[i].Scale;
                    Local[i] = new LocalPose(node.localPosition, node.localRotation, node.localScale);
                }
            }

            public int Count => _objects.Length;

            public Transform this[int node] => _objects[node];

            // From Local, with the mirrored axes known.
            public WorldPose World(int node) => (Parents[node] < 0 ? WorldPose.Identity : World(Parents[node])).Child(Local[node]);

            public void Dispose() => UnityEngine.Object.DestroyImmediate(_objects[0].gameObject);
        }
    }
}
