using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using static YanK.Yasp.Editor.Tests.ConstraintRig;

namespace YanK.Yasp.Editor.Tests
{
    // A constraint on a bone of a chain. It comes first, and the chain swings around the pose that it gives in the same frame. Decided by
    // the user, the measured one is the other way around (mixed.md, M3).
    public class ConstrainedChainTests
    {
        private const int kBody = 0;
        private const int kHips = 1;
        private const int kTail = 2;
        private const int kBones = 4;

        private static readonly JointSettings kSwinging = new JointSettings { ReturnStrength = 0.1f, Bounce = 0.8f };
        private static readonly RigidTransform kPlace = new RigidTransform(Degrees(0f, 20f, 0f), new float3(-0.2f, 0.1f, 0f));

        // The example of the user: the tail is bound to the hips, which aren't above it. It has to move like one that is below them.
        [Test]
        public void ATailThatIsBoundToTheHipsMovesLikeOneBelowThem([Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            using var bound = new SimScene(Tail(true), new float3(0.7f, -0.4f, 1.3f), mode != RunMode.Direct);
            using var below = new SimScene(Tail(false), new float3(0.7f, -0.4f, 1.3f), mode != RunMode.Direct);
            float furthest = 0f;
            for (int frame = 0; frame < 900; frame++)
            {
                // They move and turn for half a second, and then they stand still.
                float part = math.min(frame, 30);
                var hips = new LocalPose(new float3(0.02f * part, 0.01f * part, 0f), Degrees(2f * part, part, 3f * part), 1f);
                foreach (SimScene scene in new[] { bound, below })
                {
                    scene.SetInputLocal(kHips, hips);
                    scene.Advance(Frame);
                }
                WorldPose place = WorldPose.Identity.Child(hips).Child(new LocalPose(kPlace.pos, kPlace.rot, 1f));
                PoseAssert.Near(place.Position, bound.GetOutputWorld(kTail).Position, 1e-5f, $"Frame {frame}, where the tail starts");
                for (int bone = 0; bone < kBones; bone++)
                    PoseAssert.Near(below.GetOutputWorld(kTail + bone).Position, bound.GetOutputWorld(kTail + bone).Position, 1e-4f, $"Frame {frame}, bone {bone}");

                float3 end = bound.GetOutputWorld(kTail + kBones - 1).Position;
                float away = math.distance(end, place.TransformPoint(new float3(-0.1f * (kBones - 1), 0f, 0f)));
                furthest = math.max(furthest, away);
                if (frame == 899)
                {
                    Assert.Less(away, 1e-4f, "It comes to rest.");
                    PoseAssert.Near(place.Rotation, bound.GetOutputWorld(kTail).Rotation, 1e-3f, "Where it looks at rest");
                }
            }
            Assert.Greater(furthest, 0.03f, "It swings.");
        }

        // It only turns the bone around Y, and the animation of the bone does the rest. Very slow animations don't count in every frame for
        // a chain (chain.md, N6), but a constraint starts from the pose of the frame.
        [Test]
        public void TheConstraintStartsFromTheAnimatedPose([Values] bool on)
        {
            SimDescription description = Tail(true);
            description.Chains[0].Motion.BonesAreAnimated = true;
            ConstraintDescription constraint = description.Constraints[0];
            constraint.Kind = ConstraintKind.Position;
            constraint.Settings.PositionAxes = AxisFlags.X;
            constraint.Active = on;
            using var scene = new SimScene(description);
            float behind = 0f;
            for (int frame = 0; frame < 20; frame++)
            {
                quaternion animated = Degrees(0f, 0f, 0.01f * frame);
                scene.SetInputLocal(kTail, new LocalPose(new float3(3f, 4f, 5f), animated, 1f));
                scene.Advance(Frame);
                behind = math.max(behind, math.cmax(math.abs(scene.GetOutputLocal(kTail).Rotation.value - animated.value)));
            }
            if (on) Assert.Less(behind, 1e-6f);
            else Assert.That(behind, Is.InRange(5e-5f, 1e-4f));
        }

        // In a loop the target has the pose of the last frame until its constraint runs. That must not become its own pose.
        [Test]
        public void TheRestPoseIsStillKnownInALoop()
        {
            SimDescription description = Tail(true);
            ConstraintDescription constraint = description.Constraints[0];
            constraint.Kind = ConstraintKind.Position;
            constraint.Settings.PositionAxes = AxisFlags.X;
            // This one is below its target.
            constraint.Sources[0] = new SourceDescription(kTail + 1, 1f);
            using var scene = new SimScene(description);
            Assert.AreEqual(1, scene.Block.Loops.Count);
            for (int frame = 0; frame < 10; frame++)
            {
                // Something else moves the bone, such as what the chain wrote in the last frame. Its rest pose counts.
                scene.SetInputLocal(kTail, new LocalPose(new float3(5f, 6f, 7f), Degrees(0f, 0f, 50f), 1f));
                scene.Advance(Frame);
                Assert.AreEqual(description.Nodes[kTail].Rest.Position.y, scene.GetOutputLocal(kTail).Position.y, 1e-6f, $"Frame {frame}");
                Assert.AreEqual(description.Nodes[kTail].Rest.Position.z, scene.GetOutputLocal(kTail).Position.z, 1e-6f, $"Frame {frame}");
            }
        }

        // Without any weight, the first bone swings around the animation as if it wasn't constrained and Bones Are Animated was on. The others
        // only do if that is really on.
        [Test]
        public void BlendedWithTheAnimation([Values] bool bonesAreAnimated, [Values(0f, 0.4f)] float weight)
        {
            SimDescription bound = Tail(true), free = Tail(true);
            bound.Chains[0].Motion.BonesAreAnimated = bonesAreAnimated;
            bound.Constraints[0].Weight = weight;
            bound.Constraints[0].Settings.Options = ConstraintOptions.TargetIsAnimated;
            free.Chains[0].Motion.BonesAreAnimated = true;
            free.Constraints.Clear();
            using SimScene scene = new SimScene(bound), expected = new SimScene(free);
            var first = new LocalPose(new float3(3f, 4f, 5f), Degrees(10f, 20f, 30f), 1f);
            float furthest = 0f;
            for (int frame = 0; frame < 400; frame++)
            {
                // It moves for a while, and then nothing writes to it any more.
                int part = math.min(frame, 40);
                var animated = new LocalPose(first.Position + 0.01f * part, math.mul(first.Rotation, Degrees(0f, 2f * part, part)), 1f);
                var second = new LocalPose(new float3(-0.1f, 0f, 0f), Degrees(0f, part, 0f), 1f);
                if (frame <= 40)
                {
                    scene.SetInputLocal(kTail, animated);
                    scene.SetInputLocal(kTail + 1, second);
                    if (bonesAreAnimated) expected.SetInputLocal(kTail + 1, second);
                }
                LocalPose wanted = animated;
                wanted.Position = math.lerp(animated.Position, kPlace.pos, weight);
                if (weight > 0f) wanted.Rotation = math.nlerp(animated.Rotation, kPlace.rot, weight);
                expected.SetInputLocal(kTail, wanted);
                scene.Advance(Frame);
                expected.Advance(Frame);

                // With some weight, the start of the bone is blended over the steps of a frame, as with any constraint.
                float tolerance = weight == 0f ? 1e-5f : frame == 399 ? 1e-3f : 0.05f;
                for (int bone = 0; bone < kBones; bone++)
                    PoseAssert.Near(expected.GetOutputWorld(kTail + bone).Position, scene.GetOutputWorld(kTail + bone).Position, tolerance, $"Frame {frame}, bone {bone}");
                furthest = math.max(furthest, math.distance(scene.GetOutputWorld(kTail).TransformPoint(new float3(-0.1f, 0f, 0f)), WorldPose.Identity.Child(wanted).TransformPoint(new float3(-0.1f, 0f, 0f))));
            }
            Assert.Greater(furthest, 0.005f, "It swings.");
        }

        // Along -X. Bound: below the body, with a constraint to the hips. Otherwise below the hips, in the place that the constraint gives.
        private static SimDescription Tail(bool isBound)
        {
            var description = new SimDescription();
            description.Nodes.Add(new NodeDescription());
            description.Nodes.Add(new NodeDescription { Parent = kBody });
            var chain = new ChainDescription { Motion = new ChainMotion { Joints = new JointSettings[kBones] } };
            for (int bone = 0; bone < kBones; bone++)
            {
                var rest = new LocalPose(new float3(-0.1f, 0f, 0f), quaternion.identity, 1f);
                if (bone == 0) rest = isBound ? new LocalPose(new float3(3f, 4f, 5f), Degrees(10f, 20f, 30f), 1f) : new LocalPose(kPlace.pos, kPlace.rot, 1f);
                int parent = bone > 0 ? kTail + bone - 1 : isBound ? kBody : kHips;
                description.Nodes.Add(new NodeDescription { Parent = parent, Rest = rest });
                chain.Nodes.Add(kTail + bone);
                chain.Motion.Joints[bone] = kSwinging;
            }
            description.Chains.Add(chain);
            if (!isBound) return description;
            var constraint = new ConstraintDescription { Kind = ConstraintKind.Parent, Target = kTail };
            constraint.Sources.Add(new SourceDescription(kHips, 1f, kPlace));
            description.Constraints.Add(constraint);
            return description;
        }
    }
}
