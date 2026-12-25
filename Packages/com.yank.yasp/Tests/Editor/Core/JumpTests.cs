using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // What happens when something is far away in the next frame without having moved there.
    public class JumpTests
    {
        private static readonly LocalPose kFarAway = new LocalPose(new float3(40f, -3f, 25f), quaternion.RotateY(2f), 1f);

        // It is still swinging when it jumps, and goes on in the same way as another one that stays where it is.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void NothingSwingsBecauseOfAJump(int rate)
        {
            using var still = new Line(true);
            using var jumping = new Line(true);
            for (int frame = 0; frame < 3 * rate; frame++)
            {
                LocalPose pose = Shake((float)frame / rate);
                still.Frame(1f / rate, pose);
                jumping.Frame(1f / rate, frame < rate ? pose : Add(kFarAway, pose), frame == rate);
                if (frame == rate) Assert.Greater(Degrees(quaternion.identity, still.Shown(0)), 2f, "It isn't swinging.");
                // Close to the rest pose a bone snaps to it, over 0.08 degrees, and rounding can do that a step earlier or later.
                AssertSameShape(still, jumping, 0.1f, $"Frame {frame}");
            }
        }

        // Nothing above the chain jumps, only its first bone is put somewhere else.
        [Test]
        public void TheRootCanJumpByItself()
        {
            using var still = new Line(true);
            using var jumping = new Line(true);
            for (int frame = 0; frame < 400; frame++)
            {
                LocalPose pose = Shake(frame / 144f);
                still.Frame(1f / 144f, LocalPose.Identity, root: pose);
                jumping.Frame(1f / 144f, LocalPose.Identity, root: frame < 144 ? pose : Add(kFarAway, pose));
                // The root itself is turned by the jump, so only the bones below it are the same.
                for (int bone = 1; bone < Line.kBones; bone++) Assert.Less(Degrees(still.Shown(bone), jumping.Shown(bone)), 0.1f, $"Frame {frame}, bone {bone}");
            }
        }

        [Test]
        public void StartingAgainCountsMore()
        {
            using var line = new Line(true);
            line.Block.BringChain(0);
            Assert.AreEqual(ClockState.Reset, line.Block.Data.Clocks[0].State);
            line.Frame(0.01f, LocalPose.Identity);
            line.Block.BringChain(0);
            Assert.AreEqual(ClockState.ComeAlong, line.Block.Data.Clocks[0].State);
            line.Block.RestartChain(0);
            Assert.AreEqual(ClockState.Reset, line.Block.Data.Clocks[0].State);
        }

        // What is down doesn't jump, so it has to come to rest like one that has been moved there.
        [Test]
        public void GravityStaysWhereItIs()
        {
            using var moved = new Line(false);
            using var jumping = new Line(true);
            var upsideDown = new LocalPose(new float3(5f, 0f, 0f), quaternion.RotateZ(2.5f), 1f);
            for (int frame = 0; frame < 600; frame++)
            {
                moved.Frame(1f / 60f, frame < 60 ? LocalPose.Identity : upsideDown, frame == 60);
                jumping.Frame(1f / 60f, frame < 60 ? LocalPose.Identity : upsideDown, frame == 60);
            }
            AssertSameShape(moved, jumping, 0.05f, "At rest:");
        }

        // Also when the rest of the character comes along.
        [Test]
        public void ChainsThatDontIgnoreJumpsAreLeftAlone()
        {
            using var untouched = new Line(false);
            using var inAJump = new Line(false);
            for (int frame = 0; frame < 200; frame++)
            {
                LocalPose pose = frame < 100 ? Shake(frame / 144f) : Add(kFarAway, Shake(frame / 144f));
                untouched.Frame(1f / 144f, pose);
                inAJump.Frame(1f / 144f, pose, frame == 100);
                for (int bone = 0; bone < Line.kBones; bone++) Assert.AreEqual(untouched.Shown(bone), inAJump.Shown(bone), $"Frame {frame}");
            }
        }

        [Test]
        public void OnlyMovementOfItsOwnIsAJump()
        {
            var description = new SimDescription();
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            var up = new LocalPose(new float3(0f, 10f, 0f), quaternion.identity, 1f);
            description.Nodes.Add(new NodeDescription { Parent = 0, Rest = up });
            description.Nodes.Add(new NodeDescription { Parent = 1, Rest = up });
            using var block = new SimBlock(description) { JumpDistance = 1f };
            block.SetInputWorld(0, WorldPose.Identity);
            block.Run(0.01f);

            // The last one moves 14 meters here.
            var turned = new LocalPose(float3.zero, quaternion.RotateX(1f), 3f);
            block.SetInputWorld(0, WorldPose.Identity.Child(turned));
            AssertJumped(block, false, false);

            // Its parent is three times as large.
            block.SetInputLocal(2, new LocalPose(new float3(0.3f, 10f, 0f), quaternion.identity, 1f));
            AssertJumped(block, false, false);
            block.SetInputLocal(2, new LocalPose(new float3(0.7f, 10f, 0f), quaternion.identity, 1f));
            AssertJumped(block, false, true);
            AssertJumped(block, false, false);
            block.SetInputLocal(1, new LocalPose(new float3(0.4f, 10f, 0f), quaternion.identity, 1f));
            AssertJumped(block, true, true);

            block.JumpDistance = float.PositiveInfinity;
            block.SetInputLocal(1, new LocalPose(new float3(1e6f, 0f, 0f), quaternion.identity, 1f));
            AssertJumped(block, false, false);
        }

        // Something that hangs on a character only through a constraint, and something on a character that is held somewhere else.
        // The constraint is written by hand, as if it had just been solved.
        [Test]
        public void TargetsGoWhereTheirSourcesAre([Values] bool sourceJumps, [Values] bool ownerJumps)
        {
            const int source = 0, owner = 1, target = 2, below = 3;
            var description = new SimDescription();
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            var up = new LocalPose(new float3(0f, 1f, 0f), quaternion.identity, 1f);
            description.Nodes.Add(new NodeDescription { Parent = owner, Rest = up });
            description.Nodes.Add(new NodeDescription { Parent = target, Rest = up });
            var constraint = new ConstraintDescription { Target = target };
            constraint.Sources.Add(new SourceDescription { Node = source, Weight = 1f });
            description.Constraints.Add(constraint);
            using var block = new SimBlock(description) { JumpDistance = 1f };
            SimData data = block.Data;

            LocalPose place = LocalPose.Identity;
            for (int frame = 0; frame < 2; frame++)
            {
                bool jump = frame == 1;
                if (jump && sourceJumps) place = kFarAway;
                block.SetInputWorld(source, WorldPose.Identity.Child(place));
                block.SetInputWorld(owner, WorldPose.Identity.Child(jump && ownerJumps ? new LocalPose(new float3(0f, 0f, -70f), quaternion.identity, 1f) : LocalPose.Identity));
                data.Jumped[source] = jump && sourceJumps;
                data.Jumped[owner] = jump && ownerJumps;
                block.BeginFrame().Execute();
                WorldPose parent = data.World[owner];
                data.OutputLocal[target] = new LocalPose(
                    math.rotate(math.conjugate(parent.Rotation), place.Position - parent.Position), math.mul(math.conjugate(parent.Rotation), place.Rotation), 1f);
                Hierarchy.UpdateBranch(ref data, target);
                new IslandJob { Data = data }.FollowJump(0);
                if (!jump) new EndFrameJob { Data = data }.Execute();
            }

            // Nothing moved, seen from the source. So the last frame has to be where this one is.
            foreach (int node in new[] { target, below })
            {
                Assert.AreEqual(sourceJumps || ownerJumps, data.Jumped[node], $"Node {node}");
                Assert.Less(math.distance(data.World[node].Position, data.PreviousWorld[node].Position), 1e-4f, $"Node {node}");
            }
        }

        // The same in a whole frame. The owner only moves, so the target wouldn't have jumped without the constraint.
        [Test]
        public void ConstraintsLookForJumps()
        {
            var description = new SimDescription();
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            description.Nodes.Add(new NodeDescription { WorldInput = true });
            description.Nodes.Add(new NodeDescription { Parent = 1 });
            var constraint = new ConstraintDescription { Target = 2 };
            constraint.Sources.Add(new SourceDescription { Node = 0, Weight = 1f });
            description.Constraints.Add(constraint);
            using var block = new SimBlock(description) { JumpDistance = 1f };
            SimData data = block.Data;
            for (int frame = 0; frame < 2; frame++)
            {
                for (int node = 0; node < 2; node++) block.SetInputWorld(node, WorldPose.Identity.Child(frame == 0 ? LocalPose.Identity : kFarAway));
                data.Jumped[0] = frame == 1;
                block.Run(0.01f);
            }
            Assert.IsTrue(data.Jumped[2]);
        }

        // Constraints can move something far without any jump, and that is movement.
        [Test]
        public void TargetsDontJumpByThemselves()
        {
            var description = new SimDescription();
            description.Nodes.Add(new NodeDescription());
            description.Constraints.Add(new ConstraintDescription { Target = 0 });
            using var block = new SimBlock(description) { JumpDistance = 1f };
            block.Run(0.01f);
            SimData data = block.Data;
            block.BeginFrame().Execute();
            data.OutputLocal[0] = kFarAway;
            Hierarchy.UpdateBranch(ref data, 0);
            new IslandJob { Data = data }.FollowJump(0);
            Assert.IsFalse(data.Jumped[0]);
            Assert.Less(math.length(data.PreviousWorld[0].Position), 1e-4f);
        }

        private static void AssertJumped(SimBlock block, params bool[] expected)
        {
            block.Run(0.01f);
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], block.Data.Jumped[i + 1], $"Node {i + 1}");
        }

        // Back and forth for most of a second, and then nothing.
        private static LocalPose Shake(float time)
        {
            float angle = math.min(time, 0.9f) * 20f;
            return new LocalPose(new float3(0.2f * math.sin(angle), 0f, 0.1f * math.sin(0.7f * angle)), quaternion.RotateZ(0.5f * math.sin(angle)), 1f);
        }

        private static LocalPose Add(in LocalPose parent, LocalPose pose)
        {
            pose.Position = parent.Position + math.rotate(parent.Rotation, pose.Position);
            pose.Rotation = math.mul(parent.Rotation, pose.Rotation);
            return pose;
        }

        private static void AssertSameShape(Line expected, Line actual, float tolerance, string when)
        {
            for (int bone = 0; bone < Line.kBones; bone++) Assert.Less(Degrees(expected.Shown(bone), actual.Shown(bone)), tolerance, $"{when} Bone {bone}");
        }

        private static float Degrees(quaternion a, quaternion b) => math.degrees(2f * math.length(math.mul(math.conjugate(a), b).value.xyz));

        // Bones of 0.1 m each, below a parent that the test moves.
        private sealed class Line : IDisposable
        {
            public const int kBones = 4;

            public readonly SimBlock Block;

            private SimpleSolver _solver = new SimpleSolver(kBones + 1) { Restore = 0.1f, Bounce = 0.8f, Gravity = 0.2f, GravityFade = 0.6f };
            private bool _firstFrame = true;

            public Line(bool ignoresJumps)
            {
                var description = new SimDescription();
                description.Nodes.Add(new NodeDescription { WorldInput = true });
                var chain = new ChainDescription();
                for (int i = 0; i <= kBones; i++)
                {
                    LocalPose rest = LocalPose.Identity;
                    if (i > 0) rest.Position.x = 0.1f;
                    description.Nodes.Add(new NodeDescription { Parent = i, Rest = rest });
                    chain.Nodes.Add(i + 1);
                }
                description.Chains.Add(chain);
                Block = new SimBlock(description) { JumpDistance = 1f };
                Block.SetChainIgnoresJumps(0, ignoresJumps);
            }

            public quaternion Shown(int bone) => Block.Data.OutputLocal[bone + 1].Rotation;

            public void Frame(float deltaTime, in LocalPose parent, bool jump = false, LocalPose? root = null)
            {
                Block.SetInputWorld(0, WorldPose.Identity.Child(parent));
                Block.SetInputLocal(1, root ?? LocalPose.Identity);
                SimData data = Block.Data;
                data.Jumped[0] = jump;
                new BeginFrameJob { Data = data, FirstFrame = _firstFrame }.Execute();
                _firstFrame = false;
                ChainStepper.Run(ref data, 0, deltaTime, ref _solver);
                new EndFrameJob { Data = data }.Execute();
            }

            public void Dispose()
            {
                Block.Dispose();
                _solver.Dispose();
            }
        }
    }
}
