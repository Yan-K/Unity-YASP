using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Components
{
    // Puts bones where a simulation could have left them. See ChainOutputMotionTests for what one really does.
    public class ChainOutputReaderTests : SceneFixture
    {
        private const float kTolerance = 1e-5f;

        private sealed class Rig : IDisposable
        {
            private readonly SceneDescription _description;
            private readonly SimBlock _sim;
            private readonly ChainOutputReader _reader;

            public Rig(YaspChain chain)
            {
                _description = SceneDescriptionBuilder.Build(chain.transform.root, new YaspComponent[] { chain });
                _sim = new SimBlock(_description.Simulation);

                // Nothing moves the chain, so it stays in its rest pose.
                _sim.Run(1f / 60f);
                _reader = new ChainOutputReader(_sim, 0);
            }

            public ChainOutputs Read() => _reader.Read();

            public void Turn(Transform bone, quaternion rotation)
            {
                LocalPose pose = _sim.Data.InputLocal[Node(bone)];
                pose.Rotation = math.mul(rotation, pose.Rotation);
                Set(bone, pose);
            }

            public void Turn(Transform bone, float degrees) => Turn(bone, quaternion.RotateZ(math.radians(degrees)));

            // As a multiple of its length.
            public void Stretch(Transform bone, float factor)
            {
                SimData data = _sim.Data;
                int joint = Enumerable.Range(0, data.Joints.Length).Single(i => data.Joints[i].Node == Node(bone));
                JointState state = data.States[joint];
                state.Stretch = factor;
                data.States[joint] = state;
            }

            public void MoveParentOfRoot(WorldPose pose)
            {
                SimData data = _sim.Data;
                data.World[Enumerable.Range(0, _sim.NodeCount).Single(node => data.Nodes[node].Has(NodeFlags.WorldInput))] = pose;
                Update(data);
            }

            public void Dispose() => _sim.Dispose();

            private int Node(Transform bone) => _sim.NodeIndex(_description.Nodes.IndexOf(bone));

            private void Set(Transform bone, LocalPose pose)
            {
                SimData data = _sim.Data;
                data.OutputLocal[Node(bone)] = pose;
                Update(data);
            }

            private void Update(SimData data)
            {
                for (int i = 0; i < _sim.NodeCount; i++) Hierarchy.UpdateNode(ref data, i);
            }
        }

        [Test]
        public void EverythingIsZeroInTheRestPose([Values] BranchMode branchMode)
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            NewLine(line[0], "Other 2", "Other 3");
            line[1].localRotation = quaternion.Euler(1f, 2f, 3f);
            line[1].localScale = new Vector3(2f, 0.5f, 1f);
            YaspChain chain = Chain(line[0], 1f, 1f);
            chain.BranchMode = branchMode;
            chain.TipOffset = Vector3.one;
            using var rig = new Rig(chain);
            AssertOutputs(rig, 0f, 0f, 0f);
        }

        [TestCase(0f, 0f)]
        [TestCase(0.5f, 0.5f / 180f)]
        [TestCase(45f, 0.25f)]
        [TestCase(-90f, 0.5f)]
        [TestCase(180f, 1f)]
        [TestCase(270f, 0.5f)]
        public void HalfATurnIsOne(float degrees, float expected)
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            using var rig = new Rig(Chain(line[0]));
            rig.Turn(line[0], degrees);
            AssertOutputs(rig, expected, 0f, 0f);
        }

        // Every bone also carries the ones below it along.
        [TestCase(30f, 60f, 0.5f)]
        [TestCase(40f, -40f, 0f)]
        [TestCase(0f, 45f, 0.25f)]
        public void OnlyTheDirectionOfTheLastBoneCounts(float first, float second, float expected)
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            using var rig = new Rig(Chain(line[0]));
            rig.Turn(line[0], first);
            rig.Turn(line[1], second);

            // Nothing hangs from this one, so it doesn't point anywhere.
            rig.Turn(line[2], 77f);
            AssertOutputs(rig, expected, 0f, 0f);
        }

        [Test]
        public void TheTipIsTheEndOfTheLastBone()
        {
            Transform[] line = NewLine(New("Head"), "1", "2");
            YaspChain chain = Chain(line[0], 1f);
            chain.TipOffset = new Vector3(0f, 2f, 0f);
            using var rig = new Rig(chain);
            rig.Turn(line[1], 90f);
            AssertOutputs(rig, 0.5f, 0f, 0f);

            // Three meters, and only the last two of them are longer now.
            rig.Stretch(line[1], 1.6f);
            AssertOutputs(rig, 0.5f, 1.2f / 3f, 0f);
        }

        [Test]
        public void TwistingDoesntCount()
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            using var rig = new Rig(Chain(line[0]));
            rig.Turn(line[0], quaternion.RotateY(2f));
            AssertOutputs(rig, 0f, 0f, 0f);
        }

        [Test]
        public void MovingTheWholeCharacterDoesntCount()
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            using var rig = new Rig(Chain(line[0], 1f, 1f));
            rig.Turn(line[0], 45f);
            rig.Stretch(line[0], 1.5f);
            rig.MoveParentOfRoot(WorldPose.Identity.Child(new LocalPose(new float3(5f, -3f, 1f), quaternion.Euler(1f, 2f, 3f), 3f)));
            AssertOutputs(rig, 0.25f, 0.25f, 0f);
        }

        // Two bones of one meter each, that can get half as long again or lose half of it.
        [TestCase(1.5f, 1.5f, 1f, 0f)]
        [TestCase(1.5f, 1f, 0.5f, 0f)]
        [TestCase(1.1f, 1.2f, 0.3f, 0f)]
        [TestCase(0.5f, 0.5f, 0f, 1f)]
        [TestCase(1f, 0.6f, 0f, 0.4f)]
        [TestCase(1.4f, 0.8f, 0.2f, 0f)]
        [TestCase(1.3f, 0.7f, 0f, 0f)]
        [TestCase(9f, 9f, 1f, 0f)]
        [TestCase(0f, 0f, 0f, 1f)]
        public void LengthsAreAddedUp(float first, float second, float stretch, float squash)
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            using var rig = new Rig(Chain(line[0], 0.5f, 0.5f));
            rig.Turn(line[0], 90f);
            rig.Stretch(line[0], first);
            rig.Stretch(line[1], second);
            AssertOutputs(rig, 0.5f, stretch, squash);
        }

        [Test]
        public void LongBonesCountMore()
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            line[1].localScale = 3f * Vector3.one;
            using var rig = new Rig(Chain(line[0], 1f));
            rig.Stretch(line[1], 2f);
            AssertOutputs(rig, 0f, 0.75f, 0f);
        }

        [Test]
        public void BonesThatCantStretchOrSquashSayNothing()
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            using var rig = new Rig(Chain(line[0]));
            rig.Stretch(line[0], 2f);
            AssertOutputs(rig, 0f, 0f, 0f);
            rig.Stretch(line[0], 0.5f);
            AssertOutputs(rig, 0f, 0f, 0f);
        }

        // From 1 at the first bone to 0 at the last one of three. The first one is two meters long, and can get two meters longer.
        [Test]
        public void CurvesChangeHowFarBonesCanStretch()
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3", "4");
            line[1].localPosition = new Vector3(0f, 2f, 0f);
            YaspChain chain = Chain(line[0]);
            chain.StretchLimit = new CurveValue(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            using var rig = new Rig(chain);
            rig.Stretch(line[0], 2f);
            AssertOutputs(rig, 0f, 2f / 2.5f, 0f);
            rig.Stretch(line[1], 1.5f);
            AssertOutputs(rig, 0f, 1f, 0f);
        }

        // The root has no bone here, so the curve starts at its children.
        [Test]
        public void ARootThatStaysStillIsntOnTheCurve()
        {
            Transform root = NewLine(New("Head"), "Root")[0];
            Transform[] left = NewLine(root, "Left 1", "Left 2", "Left 3");
            NewLine(root, "Right 1", "Right 2");
            YaspChain chain = Chain(root);
            chain.StretchLimit = new CurveValue(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            using var rig = new Rig(chain);
            rig.Stretch(left[0], 2f);
            AssertOutputs(rig, 0f, 1f, 0f);
        }

        // Each value comes from the end where it is the largest.
        [Test]
        public void TheLargestValueOfAllEndsCounts()
        {
            Transform root = NewLine(New("Head"), "Root")[0];
            Transform[] left = NewLine(root, "Left 1", "Left 2");
            Transform[] right = NewLine(root, "Right 1", "Right 2");
            Transform[] middle = NewLine(root, "Middle 1", "Middle 2");
            using var rig = new Rig(Chain(root, 1f, 1f));
            rig.Turn(left[0], 45f);
            rig.Turn(right[0], -90f);
            rig.Stretch(left[0], 1.75f);
            rig.Stretch(middle[0], 0.5f);
            AssertOutputs(rig, 0.5f, 0.75f, 0.5f);
        }

        // It moves all children, whether it goes to them or not.
        [TestCase(BranchMode.Still, 0f, 0f)]
        [TestCase(BranchMode.FirstChild, 0.5f, 0.5f)]
        [TestCase(BranchMode.Average, 0.5f, 0.5f)]
        public void TheBoneOfTheRootCountsForAllBranches(BranchMode branchMode, float expected, float withoutFirst)
        {
            Transform root = NewLine(New("Head"), "Root")[0];
            Transform[] left = NewLine(root, "Left 1", "Left 2");
            NewLine(root, "Right 1", "Right 2");
            YaspChain chain = Chain(root, 1f);
            chain.BranchMode = branchMode;
            using var rig = new Rig(chain);
            rig.Stretch(root, 2f);
            AssertOutputs(rig, 0f, expected, 0f);

            // Now the left end is as far away as in the rest pose.
            rig.Stretch(left[0], 0f);
            AssertOutputs(rig, 0f, withoutFirst, 0f);
        }

        // Both children are five meters away from the root, and the middle between them is four meters away.
        [TestCase(BranchMode.FirstChild, 5f)]
        [TestCase(BranchMode.Average, 4f)]
        public void BonesAreAsLongAsTheWayToTheirEnd(BranchMode branchMode, float length)
        {
            Transform root = NewLine(New("Head"), "Root")[0];
            NewLine(root, "Left 1", "Left 2")[0].localPosition = new Vector3(-3f, 4f, 0f);
            NewLine(root, "Right 1", "Right 2")[0].localPosition = new Vector3(3f, 4f, 0f);
            YaspChain chain = Chain(root, 1f, 1f);
            chain.BranchMode = branchMode;
            using var rig = new Rig(chain);
            rig.Stretch(root, 1.5f);
            AssertOutputs(rig, 0f, 0.5f * length / (length + 1f), 0f);
            rig.Stretch(root, 0.5f);
            AssertOutputs(rig, 0f, 0f, 0.5f * length / (length + 1f));
        }

        [Test]
        public void ALastBoneWithoutLengthPointsWhereTheOneBeforeDoes()
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            line[2].localPosition = Vector3.zero;
            using var rig = new Rig(Chain(line[0], 1f, 1f));
            rig.Turn(line[0], 90f);
            rig.Turn(line[1], 90f);
            rig.Stretch(line[0], 1.5f);
            AssertOutputs(rig, 0.5f, 0.5f, 0f);
        }

        [Test]
        public void NothingWithoutAnyLength([Values] bool scaledToZero)
        {
            Transform head = New("Head");
            Transform[] line = NewLine(head, "1", "2", "3");
            if (scaledToZero) head.localScale = Vector3.zero;
            else line[1].localPosition = line[2].localPosition = Vector3.zero;
            using var rig = new Rig(Chain(line[0], 1f, 1f));
            rig.Turn(line[0], 90f);
            rig.Stretch(line[0], 2f);
            AssertOutputs(rig, 0f, 0f, 0f);
        }

        // A solver doesn't write these. If it ever does, no Animator should get them.
        [Test]
        public void AlwaysBetweenZeroAndOne([Values(float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e30f, -1e30f, 1e-30f)] float broken)
        {
            Transform[] line = NewLine(New("Head"), "1", "2", "3");
            using var rig = new Rig(Chain(line[0], 1f, 1f));
            rig.Turn(line[0], new quaternion(broken, broken, 0f, 1f));
            rig.Stretch(line[1], broken);
            ChainOutputs outputs = rig.Read();
            foreach (float value in new[] { outputs.Angle, outputs.Stretch, outputs.Squash }) Assert.IsTrue(value >= 0f && value <= 1f, value.ToString());
        }

        private static YaspChain Chain(Transform root, float stretchLimit = 0f, float squashLimit = 0f)
        {
            var chain = root.gameObject.AddComponent<YaspChain>();
            chain.StretchLimit = stretchLimit;
            chain.SquashLimit = squashLimit;
            return chain;
        }

        private static void AssertOutputs(Rig rig, float angle, float stretch, float squash)
        {
            ChainOutputs outputs = rig.Read();
            Assert.AreEqual(angle, outputs.Angle, kTolerance, "Angle");
            Assert.AreEqual(stretch, outputs.Stretch, kTolerance, "Stretch");
            Assert.AreEqual(squash, outputs.Squash, kTolerance, "Squash");
        }
    }
}
