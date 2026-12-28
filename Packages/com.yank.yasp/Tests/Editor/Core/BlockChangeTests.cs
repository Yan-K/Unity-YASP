using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // What a block remembers of the last frame, after a teleport and when another block takes over from it.
    public class BlockChangeTests
    {
        private const int kHead = 0;
        private const int kRoot = 1;
        private const int kMiddle = 2;
        private const int kTip = 3;
        private const int kFloor = 4;

        // At the top of the scene, and something in the block controls it.
        private const int kLoose = 5;

        [Test]
        public void TeleportBringsTheLastFrameAlong([Values] bool ignore)
        {
            using SimBlock block = NewBlock(new float3(10f, 0f, 0f));
            PlayFrames(block);
            SimData data = block.Data;
            WorldPose[] before = data.PreviousWorld.ToArray();

            // Everything goes somewhere else in the same way, except for the floor.
            var moved = new LocalPose(new float3(100f, -20f, 3f), quaternion.Euler(0.3f, 1.2f, -0.4f), 1f);
            block.SetInputWorld(kHead, WorldPose.Identity.Child(moved).Child(HeadPose));
            block.SetInputLocal(kLoose, Place(moved, data.InputLocal[kLoose]));
            if (ignore) block.IgnoreMovement();
            block.BeginFrame().Execute();

            for (int node = 0; node < block.NodeCount; node++)
            {
                WorldPose expected = before[node];
                if (ignore && node != kFloor)
                {
                    expected.Position = math.rotate(moved.Rotation, expected.Position + data.Origin) + moved.Position - data.Origin;
                    expected.Rotation = math.mul(moved.Rotation, expected.Rotation);
                }
                AssertNear(expected, data.PreviousWorld[node], $"Node {node}");
            }
            Assert.AreEqual(ignore, math.all(data.PreviousInputLocal[kLoose].Position == data.InputLocal[kLoose].Position), "Its input");

            // So nothing sweeps from the old place to the new one, whether the collider is late or not.
            foreach (bool late in new[] { false, true })
            {
                WorldPose head = data.World[kHead];
                ChainStep step = ChainStep.Real(kRoot, head, head, 0.5f);
                float distance = math.distance(step.ColliderWorld(data, new ChainColliderRecord { Index = 0, Late = late }).Position, data.World[kTip].Position);
                if (ignore) Assert.Less(distance, 1f);
                else Assert.Greater(distance, 40f);
            }
            Assert.IsFalse(block.BeginFrame().IgnoreMovement, "Only for one frame.");
        }

        [Test]
        public void AnotherBlockCarriesOnFromTheSamePlace()
        {
            using SimBlock old = NewBlock(new float3(10f, 0f, 0f));
            PlayFrames(old);
            SimData data = old.Data;
            for (int i = 0; i < 3; i++) data.History[i] = new JointHistory { Output = new LocalPose(i, quaternion.identity, 1f) };

            // The same scene with another node in front, so all numbers are different, and one below the middle.
            SimDescription description = Describe();
            foreach (NodeDescription node in description.Nodes)
                if (node.Parent >= 0) node.Parent++;
            description.Nodes.Insert(0, new NodeDescription { WorldInput = true });
            for (int i = 0; i < 3; i++) description.Chains[0].Nodes[i]++;
            description.Constraints[0].Target++;
            description.Colliders[0].Node++;
            var added = new LocalPose(new float3(0f, 0f, 2f), quaternion.identity, 1f);
            description.Nodes.Add(new NodeDescription { Parent = 1 + kMiddle, Rest = added });
            using var block = new SimBlock(description, new float3(-3f, 4f, 0f));
            var sameNode = new int[block.NodeCount];
            for (int i = 0; i < sameNode.Length; i++) sameNode[i] = -1;
            for (int i = 0; i < old.NodeCount; i++) sameNode[block.NodeIndex(i + 1)] = old.NodeIndex(i);
            block.ContinueFrom(old, sameNode);
            block.ContinueChain(0, old, 0, sameNode);

            float3 shift = old.Data.Origin - block.Data.Origin;
            for (int i = 0; i < old.NodeCount; i++)
            {
                WorldPose expected = old.Data.PreviousWorld[old.NodeIndex(i)];
                expected.Position += shift;
                AssertNear(expected, block.Data.PreviousWorld[block.NodeIndex(i + 1)], $"Node {i}");
                Assert.AreEqual(old.Data.InputLocal[old.NodeIndex(i)], block.Data.InputLocal[block.NodeIndex(i + 1)]);
                Assert.AreEqual(old.Data.OutputLocal[old.NodeIndex(i)], block.Data.OutputLocal[block.NodeIndex(i + 1)]);
            }
            WorldPose middle = block.Data.PreviousWorld[block.NodeIndex(1 + kMiddle)];
            AssertNear(middle.Child(added), block.Data.PreviousWorld[block.NodeIndex(description.Nodes.Count - 1)], "The new node");

            ChainClock clock = old.Data.Clocks[0];
            Assert.AreEqual(ClockState.Running, block.Data.Clocks[0].State);
            Assert.AreEqual(clock.Remainder, block.Data.Clocks[0].Remainder);
            Assert.Less(math.distance(clock.RootParent.Position + shift, block.Data.Clocks[0].RootParent.Position), 1e-5f);
            for (int i = 0; i < 3; i++) Assert.AreEqual(old.Data.History[i], block.Data.History[i]);
        }

        // Building can happen several times before anything is simulated.
        [Test]
        public void TheFirstFrameStaysTheFirst()
        {
            using SimBlock old = NewBlock(float3.zero);
            using SimBlock block = NewBlock(float3.zero);
            block.ContinueFrom(old, new[] { 0, 1, 2, 3, 4, 5 });
            Assert.IsTrue(block.BeginFrame().FirstFrame);

            // Unless one of several has already run.
            using SimBlock another = NewBlock(float3.zero);
            PlayFrames(another);
            using SimBlock both = NewBlock(float3.zero);
            both.ContinueFrom(another, new[] { 0, 1, 2, 3, 4, 5 });
            both.ContinueFrom(old, new[] { 0, 1, 2, 3, 4, 5 });
            Assert.IsFalse(both.BeginFrame().FirstFrame);
        }

        // Like characters that come together. Nodes that nobody had go by their parent, whichever block that comes from.
        [Test]
        public void SeveralBlocksCanBecomeOne([Values] bool firstIsLast)
        {
            using SimBlock first = NewBlock(new float3(10f, 0f, 0f));
            using SimBlock second = NewBlock(new float3(-5f, 1f, 0f));
            PlayFrames(first);
            PlayFrames(second);
            PlayFrames(second);
            SimDescription description = Describe(), more = Describe();
            int count = description.Nodes.Count;
            foreach (NodeDescription node in more.Nodes)
            {
                if (node.Parent >= 0) node.Parent += count;
                description.Nodes.Add(node);
            }
            for (int i = 0; i < more.Chains[0].Nodes.Count; i++) more.Chains[0].Nodes[i] += count;
            description.Chains.Add(more.Chains[0]);
            var added = new LocalPose(new float3(0f, 0f, 2f), quaternion.identity, 1f);
            description.Nodes.Add(new NodeDescription { Parent = kMiddle, Rest = added });
            description.Nodes.Add(new NodeDescription { Parent = count + kMiddle, Rest = added });

            using var block = new SimBlock(description, new float3(-3f, 4f, 0f));
            SimBlock[] olds = firstIsLast ? new[] { second, first } : new[] { first, second };
            int StartOf(SimBlock old) => old == first ? 0 : count;
            int[] NodesFrom(SimBlock old)
            {
                var nodes = new int[block.NodeCount];
                for (int i = 0; i < 2 * count; i++)
                {
                    bool isHere = i / count == StartOf(old) / count;
                    nodes[block.NodeIndex(i)] = isHere ? old.NodeIndex(i % count) : SimBlock.kElsewhere;
                }
                for (int i = 2 * count; i < nodes.Length; i++) nodes[block.NodeIndex(i)] = -1;
                return nodes;
            }
            foreach (SimBlock old in olds) block.ContinueFrom(old, NodesFrom(old));
            foreach (SimBlock old in olds) block.ContinueChain(old == first ? 0 : 1, old, 0, NodesFrom(old));

            foreach (SimBlock old in olds)
            {
                for (int i = 0; i < count; i++)
                {
                    int node = block.NodeIndex(StartOf(old) + i);
                    WorldPose expected = old.Data.PreviousWorld[old.NodeIndex(i)];
                    expected.Position += old.Data.Origin - block.Data.Origin;
                    AssertNear(expected, block.Data.PreviousWorld[node], $"Node {i}");
                    Assert.AreEqual(old.Data.InputLocal[old.NodeIndex(i)], block.Data.InputLocal[node]);
                    Assert.AreEqual(old.Data.OutputLocal[old.NodeIndex(i)], block.Data.OutputLocal[node]);
                }
                WorldPose middle = block.Data.PreviousWorld[block.NodeIndex(StartOf(old) + kMiddle)];
                AssertNear(middle.Child(added), block.Data.PreviousWorld[block.NodeIndex(2 * count + StartOf(old) / count)], "The new node");
                ChainClock clock = block.Data.Clocks[old == first ? 0 : 1];
                Assert.AreEqual(ClockState.Running, clock.State);
                Assert.AreEqual(old.Data.Clocks[0].Remainder, clock.Remainder);
            }
            Assert.IsFalse(block.BeginFrame().FirstFrame);
        }

        // events.md, E6. A bone is the same if it starts and ends at the same objects. What isn't there starts from where the bone is.
        [TestCase("nothing", true, true, true)]
        [TestCase("no tip", true, false, null)]
        [TestCase("another tip", true, false, false)]
        [TestCase("another parent", false, true, true)]
        [TestCase("one more branch", false, true, true)]
        [TestCase("another place of the tip", true, false, true)]
        public void BonesThatAreStillThereCarryOn(string change, bool root, bool middle, bool? tip)
        {
            bool isVirtual = change == "another place of the tip";
            SimDescription Make()
            {
                SimDescription description = Describe();
                description.Nodes[kTip].Virtual = isVirtual;
                if (isVirtual) description.Colliders.Clear();
                return description;
            }
            using var old = new SimBlock(Make());
            PlayFrames(old);
            SimData from = old.Data;
            for (int i = 0; i < 3; i++)
            {
                from.History[i] = new JointHistory { Own = new LocalPose(i, quaternion.identity, 1f), Output = new LocalPose(i, quaternion.RotateX(i), 1f), StepRotation = quaternion.RotateX(-i) };
                from.States[i] = new JointState { End = i, Velocity = i + 1f, Stretch = 1f };
            }

            SimDescription other = Make();
            var sameNode = new[] { 0, 1, 2, 3, 4, 5 };
            if (change == "no tip") other.Chains[0].Nodes.Remove(kTip);
            if (change == "another tip") sameNode[kTip] = -1;
            if (isVirtual) other.Nodes[kTip].Rest.Position.x += 0.1f;
            if (change == "one more branch")
            {
                other.Chains[0].BranchTurn = BranchTurn.Average;
                other.Chains[0].Nodes.Add(other.Nodes.Count);
                other.Nodes.Add(new NodeDescription { Parent = kRoot, Rest = LocalPose.Identity });
                sameNode = new[] { 0, 1, 2, 3, 4, 5, -1 };
            }
            if (change == "another parent")
            {
                // Something comes between the root and the next one.
                other.Nodes.Insert(kMiddle, new NodeDescription { Parent = kRoot, Rest = LocalPose.Identity });
                other.Nodes[kMiddle + 1].Parent = kMiddle;
                other.Nodes[kTip + 1].Parent = kMiddle + 1;
                other.Chains[0].Nodes.Clear();
                other.Chains[0].Nodes.AddRange(new[] { kRoot, kMiddle, kMiddle + 1, kTip + 1 });
                other.Constraints[0].Target++;
                other.Colliders[0].Node++;
                sameNode = new[] { 0, 1, -1, 2, 3, 4, 5 };
            }
            using var block = new SimBlock(other);
            int[] sorted = new int[block.NodeCount];
            for (int i = 0; i < sorted.Length; i++) sorted[block.NodeIndex(i)] = sameNode[i] < 0 ? -1 : old.NodeIndex(sameNode[i]);
            var now = new LocalPose(7f, quaternion.RotateY(1f), 1f);
            for (int i = 0; i < other.Nodes.Count; i++)
                if (other.Chains[0].Nodes.Contains(i) && !(isVirtual && i == kTip)) block.SetInputLocal(block.NodeIndex(i), now);
            block.ContinueChain(0, old, 0, sorted);

            void Check(int place, int joint, bool expected, bool isKnown)
            {
                int node = block.NodeIndex(place), index = 0;
                while (block.Data.Joints[index].Node != node) index++;
                JointState state = block.Data.States[index];
                Assert.AreEqual(!expected, state.IsNew, $"Joint {joint}");
                if (expected) Assert.AreEqual(from.States[joint], state);
                Assert.AreEqual(isKnown ? from.History[joint].Output : now, block.Data.History[index].Output, $"Joint {joint}");
                Assert.AreEqual(isKnown ? from.History[joint].StepRotation : now.Rotation, block.Data.History[index].StepRotation, $"Joint {joint}");
            }
            int moved = change == "another parent" ? 1 : 0;
            Check(kRoot, 0, root, true);
            // It hangs from something else now, so its old pose says nothing.
            if (moved == 0) Check(kMiddle + moved, 1, middle, true);
            else Check(kMiddle + moved, 1, false, false);
            if (tip is bool keeps) Check(kTip + moved, 2, keeps, keeps);
            Assert.AreEqual(ClockState.Running, block.Data.Clocks[0].State);
        }

        // It starts again in the other block, so nothing of its movement counts there. Where down was still does, for the bones that hang from the
        // same ones as before.
        [Test]
        public void OnlyDownGoesOnForAChainThatIsOff([Values] bool isElsewhere)
        {
            using SimBlock old = NewBlock(float3.zero);
            PlayFrames(old);
            SimData from = old.Data;
            for (int i = 0; i < 3; i++) from.States[i] = new JointState { StartDown = i + 1f, End = i, Velocity = i + 1f, Stretch = 2f };
            SimDescription description = Describe();
            if (isElsewhere) description.Nodes[kTip].Parent = kRoot;
            using var block = new SimBlock(description);
            var sameNode = new int[block.NodeCount];
            for (int i = 0; i < sameNode.Length; i++) sameNode[block.NodeIndex(i)] = old.NodeIndex(i);
            block.ContinueStoppedChain(0, old, 0, sameNode);
            Assert.AreEqual(default(ChainClock), block.Data.Clocks[0]);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(new JointState { StartDown = isElsewhere && i == 2 ? 0f : i + 1f }, block.Data.States[i], $"Joint {i}");
                Assert.AreEqual(default(JointHistory), block.Data.History[i], $"Joint {i}");
            }
        }

        [Test]
        public void AChainCanStartAtAnotherBone([Values] bool further)
        {
            SimDescription longer = Describe(), shorter = Describe();
            shorter.Chains[0].Nodes.Remove(kRoot);
            using var old = new SimBlock(further ? longer : shorter);
            PlayFrames(old);
            using var block = new SimBlock(further ? shorter : longer);
            var sameNode = new int[block.NodeCount];
            for (int i = 0; i < sameNode.Length; i++) sameNode[block.NodeIndex(i)] = old.NodeIndex(i);
            block.ContinueFrom(old, sameNode);
            block.ContinueChain(0, old, 0, sameNode);
            Assert.AreEqual(ClockState.NewRoot, block.Data.Clocks[0].State);
            Assert.AreEqual(old.Data.Clocks[0].Remainder, block.Data.Clocks[0].Remainder);
            block.Run(0f);
            Assert.AreEqual(ClockState.Running, block.Data.Clocks[0].State);
            AssertNear(block.Data.ParentWorld(block.Data.Joints[0].Node), block.Data.Clocks[0].RootParent, "Where it starts");
        }

        private static LocalPose HeadPose => new LocalPose(new float3(1f, 2f, 3f), quaternion.RotateX(0.4f), new float3(1f, 1.5f, 1f));

        private static SimBlock NewBlock(float3 origin) => new SimBlock(Describe(), origin);

        private static SimDescription Describe()
        {
            var up = new LocalPose(new float3(0f, 0.3f, 0f), quaternion.RotateZ(0.2f), 1f);
            var description = new SimDescription();
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            description.Nodes.Add(new NodeDescription { Parent = kHead, Rest = up });
            description.Nodes.Add(new NodeDescription { Parent = kRoot, Rest = up });
            description.Nodes.Add(new NodeDescription { Parent = kMiddle, Rest = up });
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            description.Nodes.Add(new NodeDescription { Rest = up });
            var chain = new ChainDescription();
            chain.Nodes.AddRange(new[] { kRoot, kMiddle, kTip });
            description.Chains.Add(chain);
            description.Constraints.Add(new ConstraintDescription { Target = kLoose });
            description.Colliders.Add(new ColliderDescription { Node = kTip });
            return description;
        }

        // Ends with a shape that the simulation gave it, not the input.
        private static void PlayFrames(SimBlock block)
        {
            block.SetInputWorld(kHead, WorldPose.Identity.Child(HeadPose));
            block.Run(0.3f / 60f);
            block.Run(0.3f / 60f);
            SimData data = block.Data;
            foreach (int node in new[] { kRoot, kMiddle, kTip, kLoose })
            {
                LocalPose pose = data.OutputLocal[node];
                pose.Position += new float3(0.1f, 0f, 0f);
                pose.Rotation = math.mul(pose.Rotation, quaternion.RotateY(0.5f));
                data.OutputLocal[node] = pose;
                Hierarchy.UpdateBranch(ref data, node);
            }
            new EndFrameJob { Data = data }.Execute();
        }

        private static LocalPose Place(in LocalPose parent, LocalPose pose)
        {
            pose.Position = math.rotate(parent.Rotation, pose.Position) + parent.Position;
            pose.Rotation = math.mul(parent.Rotation, pose.Rotation);
            return pose;
        }

        private static void AssertNear(in WorldPose expected, in WorldPose actual, string what)
        {
            Assert.Less(math.distance(expected.Position, actual.Position), 1e-4f, what + " position");
            Assert.Greater(math.abs(math.dot(expected.Rotation.value, actual.Rotation.value)), 1f - 1e-5f, what + " rotation");
        }
    }
}
