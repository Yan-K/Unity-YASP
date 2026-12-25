using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance.ToolTests
{
    public class SimulationSolverTests
    {
        private const string kPlain =
            "'model': 1, 'ignored': [], 'branchMode': 'skip', 'tipOffset': [0, 0, 0], 'motionMode': 'simple', 'restore': 0.2, 'bounce': 0.5, " +
            "'stiffness': 0, 'gravity': 0, 'gravityFade': 0, 'carryMode': 'all', 'carry': 0, 'radiusMeters': 0, 'colliders': [], 'limitShape': 'none', " +
            "'limitPitchDegrees': 45, 'limitYawDegrees': 45, 'limitTiltPitchDegrees': 0, 'limitTiltYawDegrees': 0, 'limitTiltRollDegrees': 0, " +
            "'stretchMax': 0, 'squishMax': 0, 'stretchFromMotion': 0, 'followAnimation': false, 'resetOnDisable': false";

        // Touches the first bone from the right.
        private const string kSphere =
            "{ \"shape\": \"sphere\", \"radiusMeters\": 0.05, \"offset\": [0.05, -0.08, 0], \"rotation\": [0, 0, 0, 1], \"inside\": false, \"boneAsSphere\": false }";

        [Test]
        public void ChainsFollowTheirParentAndComeToRest()
        {
            CaseInput input = Input(kPlain);
            for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
            Trajectory poses = new SimulationSolver().Solve(input);
            Assert.IsTrue(poses.IsFinite);
            Assert.AreEqual(input.Frames, poses.Frames);
            float3 down = new float3(0f, -0.3f, 0f);
            PoseAssert.Near(new float3(0f, 1f, 0f) + down, poses[9, 3].pos, 1e-6f, "Before");
            float left = math.distance(poses[12, 3].pos, new float3(0f, 1f, 0f) + math.rotate(quaternion.RotateZ(1f), down));
            Assert.Greater(left, 0.05f);
            PoseAssert.Near(new float3(0f, 1f, 0f) + math.rotate(quaternion.RotateZ(1f), down), poses[poses.Frames - 1, 3].pos, 1e-5f, "After");
        }

        [Test]
        public void SettingsReachTheSimulation()
        {
            float Lowest(string parameters)
            {
                CaseInput input = Input(parameters);
                input.Nodes[2].Rest.Position = input.Nodes[3].Rest.Position = input.Nodes[4].Rest.Position = new float3(0.1f, 0f, 0f);
                Trajectory poses = new SimulationSolver().Solve(input);
                return poses[poses.Frames - 1, 3].pos.y;
            }
            Assert.AreEqual(1f, Lowest(kPlain), 1e-6f);
            float everywhere = Lowest(kPlain.Replace("'gravity': 0,", "'gravity': 0.4,"));
            Assert.Less(everywhere, 0.9f);
            string curve = kPlain.Replace("'gravity': 0,", "'gravity': { 'value': 0.4, 'useCurve': true, 'curve': [[0, 1, -1, -1], [1, 0, -1, -1]] },");
            Assert.That(Lowest(curve), Is.InRange(everywhere + 0.01f, 0.99f));
            // Only the first bone is left.
            Assert.AreEqual(1f, Lowest(kPlain.Replace("'ignored': []", "'ignored': [3]").Replace("'gravity': 0,", "'gravity': 0.4,")), 0.2f);
        }

        [TestCase("'model': 1", "'model': 2", "model")]
        public void UnsupportedSettingsAreNamed(string setting, string other, string name)
        {
            var exception = Assert.Throws<NotSupportedYetException>(() => new SimulationSolver().Solve(Input(kPlain.Replace(setting, other))));
            Assert.AreEqual("not supported yet: " + name, exception.Message);
        }

        [Test]
        public void CollidersCantChangeTheirShapeYet()
        {
            CaseInput input = Input(kPlain);
            input.Components = new[] { input.Components[0], new ComponentData { Type = "collider", Node = 0, Root = -1, Target = -1, Params = Json.Parse(kSphere, "sphere") } };
            input.Events = new[] { new CaseEvent { Frame = 5, Kind = CaseEventKind.Params, Component = 1 } };
            var exception = Assert.Throws<NotSupportedYetException>(() => new SimulationSolver().Solve(input));
            Assert.AreEqual("not supported yet: changes of a collider", exception.Message);
        }

        // events.md, E6. It counts in the frame of the change, and the bones go on from where they are.
        [Test]
        public void SettingsCanChange([Values] bool withARebuild)
        {
            Trajectory Solve(string change)
            {
                CaseInput input = Input(kPlain);
                for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
                if (change != null) input.Events = new[] { new CaseEvent { Frame = 14, Kind = CaseEventKind.Params, Component = 0, Params = Parse(change) } };
                return new SimulationSolver().Solve(input);
            }
            // The list is still empty, but another simulation takes over.
            Trajectory plain = Solve(withARebuild ? "'colliders': []" : null), changed = Solve("'gravity': 0.5" + (withARebuild ? ", 'colliders': []" : ""));
            for (int frame = 0; frame < 14; frame++) Assert.AreEqual(plain[frame, 3], changed[frame, 3], $"Frame {frame}");
            float first = math.distance(plain[14, 3].pos, changed[14, 3].pos);
            Assert.That(first, Is.InRange(1e-3f, 0.1f));
            Assert.Less(math.distance(changed[13, 3].pos, changed[14, 3].pos), 0.1f, "Nothing starts again.");
            if (withARebuild) PoseAssert.Near(Solve(null)[20, 3].pos, plain[20, 3].pos, 1e-6f, "The list alone changes nothing.");
        }

        // On purpose. The measured chain only reads the list when it starts.
        [Test]
        public void NewCollidersCountAtOnce()
        {
            CaseInput input = Input(kPlain.Replace("'radiusMeters': 0,", "'radiusMeters': 0.02,"));
            input.Components = new[] { input.Components[0], new ComponentData { Type = "collider", Node = 0, Root = -1, Target = -1, Params = Json.Parse(kSphere, "sphere") } };
            input.Events = new[]
            {
                new CaseEvent { Frame = 10, Kind = CaseEventKind.Params, Component = 0, Params = Parse("'colliders': [1]") },
                new CaseEvent { Frame = 20, Kind = CaseEventKind.Params, Component = 0, Params = Parse("'colliders': []") }
            };
            Trajectory poses = new SimulationSolver().Solve(input);
            Assert.AreEqual(0f, poses[9, 1].pos.x, 1e-6f);
            Assert.Less(poses[10, 1].pos.x, -0.01f);
            Assert.Less(poses[19, 1].pos.x, -0.01f);
            Assert.AreEqual(0f, poses[input.Frames - 1, 1].pos.x, 1e-5f);
        }

        // events.md, E6, as YASP does it. Nothing happens to the bones that the change isn't about.
        [TestCase("'tipOffset': [0, -0.1, 0]", 3)]
        [TestCase("'ignored': [4]", 2)]
        [TestCase("'ignored': [3]", 1)]
        [TestCase("'colliders': []", 4)]
        public void OtherBonesLeaveTheRestAlone(string change, int bones)
        {
            Trajectory Solve(bool changes)
            {
                CaseInput input = Input(kPlain);
                for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
                if (changes) input.Events = new[] { new CaseEvent { Frame = 13, Kind = CaseEventKind.Params, Component = 0, Params = Parse(change) } };
                return new SimulationSolver().Solve(input);
            }
            Trajectory poses = Solve(true), plain = Solve(false);
            quaternion Local(Trajectory from, int frame, int bone) => math.mul(math.conjugate(from[frame, bone - 1].rot), from[frame, bone].rot);
            for (int frame = 0; frame < poses.Frames; frame++)
                for (int bone = 0; bone < bones; bone++) Assert.AreEqual(plain[frame, bone], poses[frame, bone], $"Frame {frame}, bone {bone}");
            Assert.Greater(math.length(Local(plain, 13, 1).value.xyz), 0.01f, "Nothing swings.");
            for (int bone = math.max(bones, 1); bone < 4; bone++)
            {
                // With a tip, the last one can turn from then on, and it starts without any motion. The others are left out, and don't keep
                // their bend.
                float Turned(int frame) => math.length(Local(poses, frame, bone).value.xyz);
                Assert.Less(Turned(13), 1e-6f);
                if (bones == 3) Assert.Greater(Turned(16), 1e-3f);
            }
            PoseAssert.Near(plain[poses.Frames - 1, 3].rot, poses[poses.Frames - 1, 3].rot, 1e-5f, "In the end nothing is bent.");
        }

        // E2 and E6: switching on takes the pose of every bone, also of one that the chain only gets back later.
        [Test]
        public void BonesThatAreLeftOutTakeTheirRestPoseToo()
        {
            CaseInput input = Input(kPlain);
            for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
            CaseEvent Switch(int frame, bool on) => new CaseEvent { Frame = frame, Kind = CaseEventKind.ComponentEnabled, Component = 0, On = on };
            CaseEvent Ignore(int frame, string nodes) => new CaseEvent { Frame = frame, Kind = CaseEventKind.Params, Component = 0, Params = Parse("'ignored': " + nodes) };
            input.Events = new[] { Switch(13, false), Ignore(15, "[3]"), Switch(17, true), Ignore(19, "[]") };
            Trajectory poses = new SimulationSolver().Solve(input);
            quaternion Local(int frame) => math.mul(math.conjugate(poses[frame, 1].rot), poses[frame, 2].rot);
            Assert.Greater(math.length(Local(14).value.xyz), 1e-3f, "It isn't bent.");
            PoseAssert.Near(Local(14), Local(poses.Frames - 1), 1e-5f, "In the end");
        }

        // E6: the measured bone keeps the rotation of that moment until the chain is switched on again.
        [Test]
        public void BranchesDontGetStuck()
        {
            CaseInput input = Input(kPlain.Replace("'branchMode': 'skip'", "'branchMode': 'average'"));
            int node = input.Nodes.Length;
            Array.Resize(ref input.Nodes, node + 1);
            input.Nodes[node] = new NodeData { Name = "branch", Parent = 1, Rest = new LocalPose(new float3(0.1f, 0f, 0f), quaternion.identity, 1f) };
            for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
            input.Events = new[] { new CaseEvent { Frame = 13, Kind = CaseEventKind.Params, Component = 0, Params = Parse("'branchMode': 'first'") } };
            Trajectory poses = new SimulationSolver().Solve(input);
            float Bend(int frame) => math.length(math.mul(math.conjugate(input.Driven[frame, 0].Rotation), poses[frame, 0].rot).value.xyz);
            Assert.That(Bend(13), Is.InRange(0.3f * Bend(12), 0.95f * Bend(12)), "It goes on from where it was.");
            Assert.Less(Bend(input.Frames - 1), 1e-5f);
        }

        // Bone 3 leaves the chain with everything below it, or only goes to another place in it.
        [Test]
        public void BonesCanMoveToAnotherParent([Values] bool withinTheChain, [Values] bool keepWorld)
        {
            CaseInput input = Input(kPlain);
            for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(frame < 30 ? 0f : 1f);
            input.Events = new[] { new CaseEvent { Frame = 13, Kind = CaseEventKind.Parent, Node = 3, Parent = withinTheChain ? 1 : 0, KeepWorld = keepWorld } };
            Trajectory poses = new SimulationSolver().Solve(input);
            Assert.IsTrue(poses.IsFinite);
            for (int frame = 13; frame < input.Frames; frame++)
            {
                // It has its old place below the new parent again when that is in the chain, as with roots (events.md, E3).
                bool jumps = withinTheChain || !keepWorld;
                WorldPose top = WorldPose.Identity.Child(input.Driven[frame, 0]);
                float3 below = new float3(0f, jumps ? -0.1f : -0.2f, 0f);
                float3 expected = withinTheChain ? poses[frame, 0].pos + math.rotate(poses[frame, 0].rot, below) : top.TransformPoint(below);
                PoseAssert.Near(expected, poses[frame, 2].pos, 1e-5f, $"Frame {frame}");
                if (!withinTheChain) PoseAssert.Near(top.Rotation, poses[frame, 2].rot, 1e-5f, "It doesn't swing any more.");
            }
            Assert.AreEqual(withinTheChain, math.length(math.mul(math.conjugate(input.Driven[31, 0].Rotation), poses[31, 2].rot).value.xyz) > 0.05f);
            float root = math.length(math.mul(math.conjugate(input.Driven[31, 0].Rotation), poses[31, 0].rot).value.xyz);
            if (withinTheChain) Assert.Less(root, 1e-5f, "Two bones start there now.");
            else Assert.Greater(root, 0.05f, "The others still do.");
        }

        // Node 3 hangs from the first bone then, next to the second one. It and what is below it swing on.
        [Test]
        public void BonesThatMoveWithinTheChainStartWhereTheyAre()
        {
            CaseInput input = Input(kPlain);
            for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
            input.Events = new[] { new CaseEvent { Frame = 13, Kind = CaseEventKind.Parent, Node = 3, Parent = 1, KeepWorld = true } };
            Trajectory poses = new SimulationSolver().Solve(input);
            float Bend(int frame) => math.length(math.mul(math.conjugate(input.Driven[frame, 0].Rotation), poses[frame, 2].rot).value.xyz);
            Assert.That(Bend(13), Is.InRange(0.3f * Bend(12), 0.95f * Bend(12)));
            Assert.Less(Bend(input.Frames - 1), 1e-5f);
            // Two bones start at the root now, so it stays still.
            PoseAssert.Near(input.Driven[13, 0].Rotation, poses[13, 0].rot, 1e-6f, "Root");
        }

        // One setting there, and two here.
        [Test]
        public void BounceIsForBothModes([Values] bool advanced)
        {
            Trajectory Solve(bool before, string bounce, string change = null)
            {
                CaseInput input = Input(kPlain.Replace("'motionMode': 'simple'", before ? "'motionMode': 'advanced'" : "'motionMode': 'simple'").Replace("'bounce': 0.5", bounce));
                for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
                if (change != null) input.Events = new[] { new CaseEvent { Frame = 5, Kind = CaseEventKind.Params, Component = 0, Params = Parse(change) } };
                return new SimulationSolver().Solve(input);
            }
            Trajectory high = Solve(advanced, "'bounce': 0.9"), low = Solve(advanced, "'bounce': 0.2");
            Assert.Greater(math.distance(high[14, 3].pos, low[14, 3].pos), 1e-3f);
            Trajectory changed = Solve(!advanced, "'bounce': 0.9", advanced ? "'motionMode': 'advanced'" : "'motionMode': 'simple'");
            for (int frame = 0; frame < high.Frames; frame++) PoseAssert.Near(high[frame, 3].pos, changed[frame, 3].pos, 1e-6f, $"Frame {frame}");
        }

        // It is in its rest pose when it comes into the chain, wherever that is, as in the driver.
        [Test]
        public void BonesFromOutsideCanJoin()
        {
            CaseInput input = Input(kPlain);
            int node = input.Nodes.Length;
            Array.Resize(ref input.Nodes, node + 1);
            input.Nodes[node] = new NodeData { Name = "other", Parent = 0, Rest = new LocalPose(new float3(0.2f, 0f, 0f), quaternion.RotateZ(1f), 1f) };
            Array.Resize(ref input.ObservedNodes, input.ObservedNodes.Length + 1);
            input.ObservedNodes[input.ObservedNodes.Length - 1] = node;
            for (int frame = 20; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
            input.Events = new[] { new CaseEvent { Frame = 13, Kind = CaseEventKind.Parent, Node = node, Parent = 4, KeepWorld = true } };
            Trajectory poses = new SimulationSolver().Solve(input);
            int last = input.ObservedNodes.Length - 1;
            foreach (int frame in new[] { 13, 19 }) PoseAssert.Near(poses[12, last].pos, poses[frame, last].pos, 1e-5f, $"Frame {frame}");
            // What was the last bone has one now, so it swings.
            quaternion turned = math.mul(math.conjugate(poses[21, 2].rot), poses[21, 3].rot);
            Assert.Greater(math.length(turned.value.xyz), 1e-3f);
        }

        // It starts again when it gets the new parent, and not once more when something else needs another simulation.
        [Test]
        public void ANewParentOfTheRootCountsOnce()
        {
            Trajectory Solve(bool rebuild)
            {
                CaseInput input = Input(kPlain);
                int node = input.Nodes.Length;
                Array.Resize(ref input.Nodes, node + 1);
                input.Nodes[node] = new NodeData { Name = "other", Parent = 0, Rest = LocalPose.Identity };
                for (int frame = 14; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
                var events = new System.Collections.Generic.List<CaseEvent> { new CaseEvent { Frame = 12, Kind = CaseEventKind.Parent, Node = 1, Parent = node } };
                if (rebuild) events.Add(new CaseEvent { Frame = 16, Kind = CaseEventKind.Params, Component = 0, Params = Parse("'colliders': []") });
                input.Events = events.ToArray();
                return new SimulationSolver().Solve(input);
            }
            Trajectory once = Solve(false), rebuilt = Solve(true);
            for (int frame = 0; frame < once.Frames; frame++) PoseAssert.Near(once[frame, 3].pos, rebuilt[frame, 3].pos, 1e-6f, $"Frame {frame}");
        }

        // events.md, E1 and E2. The parent turns by one radian while the chain is switched off.
        [Test]
        public void SwitchedOffChainsStayStiff([Values] bool reset, [Values] bool wholeObject)
        {
            CaseEventKind kind = wholeObject ? CaseEventKind.NodeActive : CaseEventKind.ComponentEnabled;
            CaseInput input = Input(reset ? kPlain.Replace("'resetOnDisable': false", "'resetOnDisable': true") : kPlain);
            for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(frame < 20 ? 0.6f : 1f);
            input.Events = new[] { new CaseEvent { Frame = 13, Kind = kind, Node = 0, Component = 0 }, new CaseEvent { Frame = 30, Kind = kind, Node = 0, Component = 0, On = true } };
            Trajectory poses = new SimulationSolver().Solve(input);

            int root = Array.IndexOf(input.ObservedNodes, input.Components[0].Root);
            quaternion Local(int frame) => math.mul(math.conjugate(input.Driven[frame, 0].Rotation), poses[frame, root].rot);
            quaternion bent = Local(12);
            Assert.Greater(math.abs(bent.value.z), 0.02f);
            // That is also the pose that it has from then on.
            foreach (int frame in new[] { 13, 25, 30, input.Frames - 1 })
                PoseAssert.Near(reset ? quaternion.identity : bent, Local(frame), 1e-6f, $"Frame {frame}");
        }

        // mixed.md, M5: the same as if it had been left out by hand.
        [Test]
        public void ChainsLeaveOutTheOnesBelowThem()
        {
            Trajectory Solve(string ignored)
            {
                CaseInput input = Input(kPlain.Replace("'ignored': []", ignored).Replace("'gravity': 0,", "'gravity': 0.4,"));
                for (int frame = 10; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(1f);
                ComponentData inner = new ComponentData { Type = "chain", Root = 3, Target = -1, Params = Input(kPlain).Components[0].Params };
                input.Components = new[] { input.Components[0], inner };
                return new SimulationSolver().Solve(input);
            }
            Trajectory byHand = Solve("'ignored': [3]"), alone = Solve("'ignored': []");
            for (int frame = 0; frame < byHand.Frames; frame++)
                for (int bone = 0; bone < byHand.Bones; bone++) Assert.AreEqual(byHand[frame, bone], alone[frame, bone]);
        }

        // events.md, E3 and E4.
        [Test]
        public void ChainsCanGetAnotherParent([Values] bool keepWorld, [Values] bool onlyTheRoot)
        {
            CaseInput input = Input(kPlain);
            int root = input.Components[0].Root, moved = input.Nodes[root].Parent, node = input.Nodes.Length;
            Array.Resize(ref input.Nodes, node + 1);
            input.Nodes[node] = new NodeData { Name = "other", Parent = -1, Rest = new LocalPose(new float3(0f, 0f, 5f), quaternion.RotateZ(1f), 1f) };
            for (int frame = 0; frame < input.Frames; frame++) input.Driven[frame, 0].Rotation = quaternion.RotateZ(frame < 10 ? 0f : 0.5f);
            input.Events = new[] { new CaseEvent { Frame = 12, Kind = CaseEventKind.Parent, Node = onlyTheRoot ? root : moved, Parent = node, KeepWorld = keepWorld } };
            Trajectory poses = new SimulationSolver().Solve(input);
            Assert.IsTrue(poses.IsFinite);

            int bone = Array.IndexOf(input.ObservedNodes, root);
            if (!onlyTheRoot)
            {
                // It only looks like a movement. With keepWorld there isn't even one, until the next driven pose.
                if (keepWorld) Assert.Less(math.distance(poses[11, bone].pos, poses[12, bone].pos), 1e-5f);
                return;
            }
            // Keeping its place in the world makes no difference: it goes back to the local pose that it started with, and starts again.
            LocalPose rest = input.Nodes[root].Rest;
            WorldPose expected = WorldPose.Identity.Child(input.Nodes[node].Rest).Child(rest);
            foreach (int frame in new[] { 12, 20, input.Frames - 1 })
            {
                PoseAssert.Near(expected.Position, poses[frame, bone].pos, 1e-5f, $"Frame {frame}");
                PoseAssert.Near(expected.Rotation, poses[frame, bone].rot, 1e-5f, $"Frame {frame}");
            }
        }

        [Test]
        public void UnknownSettingsAreNotIgnored() =>
            Assert.Throws<DataSetException>(() => new SimulationSolver().Solve(Input(kPlain + ", 'wind': 1")));

        internal static Json PlainChain => Input(kPlain).Components[0].Params;

        // Plain numbers become the same without a curve.
        private static Json Parse(string parameters)
        {
            string json = System.Text.RegularExpressions.Regex.Replace("{ " + parameters + " }",
                "'(restore|bounce|stiffness|gravity|gravityFade|carry|radiusMeters|limit\\w+Degrees|stretchMax|squishMax|stretchFromMotion)': ([-0-9.]+)",
                "'$1': { 'value': $2, 'useCurve': false }");
            return Json.Parse(json.Replace('\'', '"'), "params");
        }

        private static CaseInput Input(string parameters)
        {
            CaseInput input = Fake.Case(Fake.Frames(60), _ => 0).Input;
            input.Components[0].Params = Parse(parameters);
            return input;
        }
    }
}
