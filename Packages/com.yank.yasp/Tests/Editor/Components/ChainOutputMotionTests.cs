using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Components
{
    // Chains that really move. What their outputs should be is only worked out from where the bones are.
    public class ChainOutputMotionTests : SceneFixture
    {
        private const float kStep = 1f / 60f;
        private const float kLimit = 0.3f;
        private const float kTolerance = 1e-3f;

        private sealed class Scene : IDisposable
        {
            private readonly SimBlock _sim;
            private readonly SimDescription _description;
            private readonly List<int> _chain;
            private readonly BranchMode _branchMode;
            private readonly ChainOutputReader _reader;
            private WorldPose _head;

            public Scene(YaspChain chain)
            {
                _description = SceneDescriptionBuilder.Build(chain.transform.root, new YaspComponent[] { chain }).Simulation;
                _chain = _description.Chains[0].Nodes;
                _branchMode = chain.BranchMode;
                _sim = new SimBlock(_description);
                _reader = new ChainOutputReader(_sim, 0);
            }

            public ChainOutputs Frame(LocalPose head)
            {
                _head = WorldPose.Identity.Child(head);
                for (int node = 0; node < _description.Nodes.Count; node++)
                    if (_description.Nodes[node].WorldInput) _sim.SetInputWorld(_sim.NodeIndex(node), _head);
                _sim.Run(kStep);
                return _reader.Read();
            }

            public void AnimateRoot(quaternion rotation, float3 scale)
            {
                LocalPose pose = _description.Nodes[_chain[0]].Rest;
                pose.Rotation = rotation;
                pose.Scale = scale;
                _sim.SetInputLocal(_sim.NodeIndex(_chain[0]), pose);
            }

            // As if something had kept the rotations of the last frame. They change a little when they get stored.
            public void GiveBackRotations()
            {
                foreach (int node in _chain)
                {
                    LocalPose pose = _description.Nodes[node].Rest;
                    pose.Rotation = _sim.GetOutputLocal(_sim.NodeIndex(node)).Rotation.value + 1e-5f;
                    _sim.SetInputLocal(_sim.NodeIndex(node), pose);
                }
            }

            // For chains that can get longer and shorter by kLimit everywhere.
            public ChainOutputs Measure()
            {
                var largest = new ChainOutputs();
                foreach (int end in _chain.Where(node => !ChildrenOf(node).Any()))
                {
                    float rest = 0f;
                    float longer = 0f;
                    for (int node = end; node != _chain[0]; node = ParentOf(node))
                    {
                        // length.md, L5. The bone above moves this one, whether it goes here or not.
                        int first = ChildrenOf(ParentOf(node))[0];
                        Assert.AreEqual(math.distance(RestBone(first), RestBone(node)), math.distance(Bone(first), Bone(node)), 1e-5f, "They move together.");
                        int[] ends = EndsOf(ParentOf(node));
                        if (ends.Length == 0)
                        {
                            Assert.AreEqual(math.length(RestBone(node)), math.length(Bone(node)), 1e-5f, "Nothing moves this one.");
                            continue;
                        }
                        float restLength = math.length(Middle(ends, RestBone));
                        rest += restLength;
                        longer += math.length(Middle(ends, Bone)) - restLength;
                    }
                    float angle = math.acos(math.clamp(math.dot(math.normalize(Bone(end)), math.normalize(RestBone(end))), -1f, 1f));
                    largest.Angle = math.max(largest.Angle, angle / math.PI);
                    largest.Stretch = math.max(largest.Stretch, math.saturate(longer / (kLimit * rest)));
                    largest.Squash = math.max(largest.Squash, math.saturate(-longer / (kLimit * rest)));
                }
                return largest;
            }

            public void Dispose() => _sim.Dispose();

            private int ParentOf(int node) => _description.Nodes[node].Parent;

            private int[] ChildrenOf(int node) => _chain.Where(other => ParentOf(other) == node).ToArray();

            // The joints that the bone goes to the middle of. None if there is no bone.
            private int[] EndsOf(int node)
            {
                int[] children = ChildrenOf(node);
                if (children.Length == 1 || _branchMode == BranchMode.Average) return children;
                return _branchMode == BranchMode.FirstChild ? new[] { children[0] } : new int[0];
            }

            private static float3 Middle(int[] nodes, Func<int, float3> place) => nodes.Aggregate(float3.zero, (sum, node) => sum + place(node)) / nodes.Length;

            private float3 Bone(int node) =>
                _sim.GetOutputWorld(_sim.NodeIndex(node)).Position - _sim.GetOutputWorld(_sim.NodeIndex(ParentOf(node))).Position;

            private float3 RestBone(int node) => RestOf(node).Position - RestOf(ParentOf(node)).Position;

            private WorldPose RestOf(int node) => _description.Nodes[node].WorldInput ? _head : RestOf(ParentOf(node)).Child(_description.Nodes[node].Rest);
        }

        [Test]
        public void TheyMatchTheBones([Values] BranchMode branchMode, [Values] bool branches, [Values(0f, 0.5f)] float gravity)
        {
            YaspChain chain = NewChain(branches);
            chain.BranchMode = branchMode;
            chain.Gravity = gravity;
            using var scene = new Scene(chain);
            var largest = new ChainOutputs();
            for (int i = 0; i < 200; i++)
            {
                // Swings from side to side. The first push is as far as one bone is long, so it makes the bones shorter.
                float height = i < 60 ? 0f : i < 120 ? 1f : -1f;
                ChainOutputs outputs = scene.Frame(new LocalPose(new float3(0.2f * math.sin(0.3f * i), height, 0f), quaternion.RotateX(0.5f * math.sin(0.1f * i)), 1f));
                AssertSame(scene.Measure(), outputs, $"Frame {i}, ");
                largest.Angle = math.max(largest.Angle, outputs.Angle);
                largest.Stretch = math.max(largest.Stretch, outputs.Stretch);
                largest.Squash = math.max(largest.Squash, outputs.Squash);
            }
            Assert.Greater(largest.Angle, 0.05f);
            Assert.Greater(largest.Stretch, 0.1f);
            Assert.Greater(largest.Squash, 0.1f);
        }

        [Test]
        public void NothingHappensWhileStandingStill([Values] BranchMode branchMode)
        {
            YaspChain chain = NewChain(true);
            chain.BranchMode = branchMode;
            using var scene = new Scene(chain);
            for (int i = 0; i < 60; i++)
                AssertSame(default, scene.Frame(new LocalPose(new float3(3f, 1f, -2f), quaternion.Euler(1f, 2f, 3f), new float3(2f, 1f, 0.5f))), $"Frame {i}, ");
        }

        // An animation only turns the rest pose of chains that ask for it, but scales all of them. Either way the bones stay in it.
        [Test]
        public void AnAnimatedPoseIsntSwinging([Values] bool bonesAreAnimated)
        {
            YaspChain chain = NewChain(false);
            chain.BonesAreAnimated = bonesAreAnimated;
            using var scene = new Scene(chain);
            for (int i = 0; i < 30; i++)
            {
                scene.AnimateRoot(quaternion.RotateZ(1f), new float3(1f, 1f, 4f));
                AssertSame(default, scene.Frame(LocalPose.Identity), $"Frame {i}, ");
            }
        }

        // The solver doesn't take these for an animation either (chain.md, N6).
        [Test]
        public void RotationsFromTheLastFrameArentTheRestPose()
        {
            YaspChain chain = NewChain(false);
            chain.BonesAreAnimated = true;
            using var scene = new Scene(chain);
            float largest = 0f;
            for (int i = 0; i < 60; i++)
            {
                if (i > 0) scene.GiveBackRotations();
                ChainOutputs outputs = scene.Frame(new LocalPose(new float3(0.2f * math.sin(0.3f * i), 0f, 0f), quaternion.identity, 1f));
                AssertSame(scene.Measure(), outputs, $"Frame {i}, ");
                largest = math.max(largest, outputs.Angle);
            }
            Assert.Greater(largest, 0.05f);
        }

        // Two bones of one meter each, and a short one at every end. None of them point the same way.
        private YaspChain NewChain(bool branches)
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            line[0].localRotation = quaternion.RotateZ(0.2f);
            line[1].localRotation = quaternion.RotateX(0.3f);
            if (branches) NewLine(line[0], "Other 2", "Other 3")[0].localPosition = new Vector3(0.5f, 1f, 0f);
            var chain = line[0].gameObject.AddComponent<YaspChain>();
            chain.TipOffset = new Vector3(0f, 0.5f, 0.2f);
            chain.ReturnStrength = 0.2f;
            chain.Sway = 0.8f;
            chain.StretchLimit = kLimit;
            chain.SquashLimit = kLimit;
            chain.StretchResponse = 1f;
            return chain;
        }

        private static void AssertSame(in ChainOutputs expected, in ChainOutputs actual, string when)
        {
            Assert.AreEqual(expected.Angle, actual.Angle, kTolerance, when + "Angle");
            Assert.AreEqual(expected.Stretch, actual.Stretch, kTolerance, when + "Stretch");
            Assert.AreEqual(expected.Squash, actual.Squash, kTolerance, when + "Squash");
        }
    }
}
