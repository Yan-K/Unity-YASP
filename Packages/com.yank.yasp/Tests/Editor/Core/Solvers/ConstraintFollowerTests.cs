using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using static YanK.Yasp.Editor.Tests.ConstraintRig;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // ConstraintFollower on its own, like other tools use it. What it gives for which settings is tested with the simulation, which it has to be
    // the same as.
    public class ConstraintFollowerTests
    {
        private static readonly ConstraintKind[] kKinds = (ConstraintKind[])Enum.GetValues(typeof(ConstraintKind));
        private static readonly ConstraintKind[] kAiming = { ConstraintKind.Aim, ConstraintKind.LookAt };

        private static readonly WorldPose kParent =
            WorldPose.Identity.Child(new LocalPose(new float3(0.4f, 1f, -2f), Degrees(15f, -50f, 5f), new float3(1f, 2f, 0.5f)));
        private static readonly LocalPose kTarget = new LocalPose(new float3(0.5f, -0.2f, 0.3f), Degrees(20f, 40f, -10f), new float3(1f, 2f, 0.5f));
        private static readonly LocalPose kRest = new LocalPose(new float3(-1f, 3f, 2f), Degrees(-30f, 10f, 60f), new float3(3f, 1f, 0.2f));
        private static readonly LocalPose[] kSources =
        {
            new LocalPose(new float3(1f, 2f, -1f), Degrees(70f, -20f, 15f), new float3(1.5f, 0.5f, 2f)),
            new LocalPose(new float3(-2f, 0.5f, 1f), Degrees(10f, 80f, 0f), new float3(1f, 3f, 0.7f)),
            new LocalPose(new float3(0f, -1f, 3f), Degrees(-40f, 30f, 100f), new float3(0.4f, 1f, 1f))
        };

        // The same numbers, and not only close to them.
        [Test]
        public void GivesTheSameAsTheSimulation([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            var random = new Random((uint)kind + 1);
            int followed = 0, rounds = 2000;
            for (int round = 0; round < rounds; round++)
                if (CompareWithTheSimulation(kind, ref random, $"Round {round}")) followed++;
            Assert.Greater(followed, rounds / 2);
            Assert.Less(followed, rounds);
        }

        [Test]
        public void WithoutAnySource([ValueSource(nameof(kKinds))] ConstraintKind kind) => AssertNothingToFollow(new ConstraintFollower(kind), kind, SimErrors.None);

        [Test]
        public void WithoutAnyWeight([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            var follower = new ConstraintFollower(kind);
            foreach (LocalPose source in kSources) Add(ref follower, kind, source, 0f);
            Assert.AreEqual(0f, follower.Weights);
            AssertNothingToFollow(follower, kind, SimErrors.None);
        }

        // There is no last frame to take the direction from.
        [Test]
        public void AnAimWithoutDirection([ValueSource(nameof(kAiming))] ConstraintKind kind)
        {
            var follower = new ConstraintFollower(kind);
            follower.Add(new RigidTransform(quaternion.identity, kParent.Child(kTarget).Position), 1f);
            AssertNothingToFollow(follower, kind, SimErrors.NoDirection);

            // Two sources on opposite sides.
            follower = new ConstraintFollower(kind);
            follower.Add(new RigidTransform(quaternion.identity, kTarget.Position + 1f), 0.5f);
            follower.Add(new RigidTransform(quaternion.identity, kTarget.Position - 1f), 0.5f);
            AssertNothingToFollow(follower, kind, SimErrors.NoDirection, ConstraintOptions.LocalSpace);
        }

        // With the rest pose, it isn't an error if there is no direction then.
        [Test]
        public void AnAimThatHasNoWeightItself([ValueSource(nameof(kAiming))] ConstraintKind kind)
        {
            ConstraintSettings settings = Settings(ConstraintOptions.None);
            var errors = SimErrors.None;
            var follower = new ConstraintFollower(kind);
            follower.Add(new RigidTransform(quaternion.identity, kParent.Child(kTarget).Position), 1f);
            Assert.IsFalse(follower.TrySolve(settings, 0f, kParent, kTarget, out LocalPose result, ref errors));
            AssertSame(kTarget.With(kRest, PoseParts.Rotation), result, "Without a direction");

            follower.Add(new RigidTransform(quaternion.identity, 5f), 1f);
            Assert.IsTrue(follower.TrySolve(settings, 0f, kParent, kTarget, out result, ref errors));
            AssertSame(kTarget.With(kRest, PoseParts.Rotation), result, "With a direction");
            Assert.AreEqual(SimErrors.None, errors);
        }

        [Test]
        public void WithoutWeightTheAnimationStaysExactlyTheSame([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            var errors = SimErrors.None;
            Assert.IsTrue(Follow(kind, 1f, 0.5f, 0.2f).TrySolve(
                Settings(ConstraintOptions.TargetIsAnimated), 0f, kParent, kTarget, out LocalPose result, ref errors));
            AssertSame(kTarget, result, "Result");
            Assert.AreEqual(SimErrors.None, errors);
        }

        [Test]
        public void AResultThatIsNotFinite(
            [ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(ConstraintOptions.None, ConstraintOptions.TargetIsAnimated)] ConstraintOptions options)
        {
            var errors = SimErrors.None;
            Assert.IsFalse(Follow(kind, 1f, 0.5f, 0.2f).TrySolve(Settings(options), float.NaN, kParent, kTarget, out LocalPose result, ref errors));
            AssertSame(kTarget, result, "Without a number for the weight");
            Assert.AreEqual(SimErrors.InvalidResult, errors);
        }

        [Test]
        public void APositionThatIsTooFarAway()
        {
            var errors = SimErrors.None;
            Assert.IsFalse(Follow(ConstraintKind.Position, 1f, 1f, 1f).TrySolve(
                Settings(ConstraintOptions.TargetIsAnimated), float.MaxValue, kParent, new LocalPose(-9f, kTarget.Rotation, 1f), out LocalPose result, ref errors));
            AssertSame(new LocalPose(-9f, kTarget.Rotation, 1f), result, "Result");
            Assert.AreEqual(SimErrors.InvalidResult, errors);
        }

        // Exactly as if it wasn't added, wherever it is in the list.
        [Test]
        public void ASourceWithoutWeightDoesNotCount([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0, 1, 2)] int place)
        {
            ConstraintFollower without = new ConstraintFollower(kind), with = new ConstraintFollower(kind);
            var weights = new[] { 0.7f, 0.2f, 0.4f };
            for (int i = 0; i < kSources.Length; i++)
            {
                Add(ref with, kind, kSources[i], i == place ? 0f : weights[i]);
                if (i != place) Add(ref without, kind, kSources[i], weights[i]);
            }
            Assert.AreEqual(without.Weights, with.Weights);
            ConstraintSettings settings = Settings(ConstraintOptions.TargetIsAnimated);
            SimErrors errors = SimErrors.None;
            Assert.IsTrue(without.TrySolve(settings, 0.8f, kParent, kTarget, out LocalPose expected, ref errors));
            Assert.IsTrue(with.TrySolve(settings, 0.8f, kParent, kTarget, out LocalPose result, ref errors));
            AssertSame(expected, result, "Result");
            Assert.AreEqual(SimErrors.None, errors);
        }

        [Test]
        public void ErrorsFromBeforeStay()
        {
            var errors = SimErrors.InvalidInput;
            WorldPose flat = WorldPose.Identity.Child(new LocalPose(0f, quaternion.identity, new float3(1f, 0f, 1f)));
            Assert.IsTrue(Follow(ConstraintKind.Position, 1f, 0f, 0f).TrySolve(ConstraintSettings.Default, 1f, flat, kTarget, out _, ref errors));
            Assert.AreEqual(SimErrors.InvalidInput | SimErrors.CollapsedScale, errors);
        }

        // One sum and no lists, so it can be asked again and go on.
        [Test]
        public void MoreSourcesCanBeAddedAfterwards()
        {
            var errors = SimErrors.None;
            var follower = new ConstraintFollower(ConstraintKind.Position);
            follower.Add(new RigidTransform(quaternion.identity, new float3(2f, 0f, 0f)), 0.5f);
            Assert.AreEqual(0.5f, follower.Weights);
            Assert.IsTrue(follower.TrySolve(ConstraintSettings.Default, 1f, WorldPose.Identity, LocalPose.Identity, out LocalPose result, ref errors));
            Assert.AreEqual(new float3(2f, 0f, 0f), result.Position);
            follower.Add(new RigidTransform(quaternion.identity, new float3(0f, 4f, 0f)), 0.5f);
            Assert.AreEqual(1f, follower.Weights);
            Assert.IsTrue(follower.TrySolve(ConstraintSettings.Default, 1f, WorldPose.Identity, LocalPose.Identity, out result, ref errors));
            Assert.AreEqual(new float3(1f, 2f, 0f), result.Position);
        }

        // Returns whether there was anything to follow.
        private static bool CompareWithTheSimulation(ConstraintKind kind, ref Random random, string what)
        {
            const int kAbove = 2, kUp = 3, kFirst = 4;
            var description = new SimDescription();
            LocalPose target = RandomPose(ref random, false);
            description.Nodes.Add(new NodeDescription { Rest = RandomPose(ref random, random.NextInt(20) == 0) });
            description.Nodes.Add(new NodeDescription { Parent = Parent, Rest = target });
            description.Nodes.Add(new NodeDescription { Rest = RandomPose(ref random, false) });
            description.Nodes.Add(new NodeDescription { Parent = kAbove, Rest = RandomPose(ref random, false) });

            var constraint = new ConstraintDescription
            {
                Kind = kind, Target = Target, HasEmptySources = true, Weight = RandomWeight(ref random, -0.5f, 1.5f), UpNode = random.NextBool() ? kUp : -1,
                Settings = RandomSettings(ref random)
            };
            description.Constraints.Add(constraint);
            int count = random.NextInt(5);
            for (int i = 0; i < count; i++)
            {
                constraint.Sources.Add(new SourceDescription(
                    kFirst + i, RandomWeight(ref random, 0f, 2f), new RigidTransform(random.NextQuaternionRotation(), random.NextFloat3(-1f, 1f))));

                // Some are where the target is, which is no direction to aim at.
                bool same = count == 1 && random.NextInt(10) == 0;
                description.Nodes.Add(same
                    ? new NodeDescription { Parent = Parent, Rest = target }
                    : new NodeDescription { Parent = random.NextBool() ? kAbove : -1, Rest = RandomPose(ref random, false) });
            }
            using var scene = new SimScene(description);
            scene.Advance(Frame);

            ConstraintSettings settings = constraint.Settings;
            settings.Rest = scene.Block.GetConstraintRest(0);
            settings.Offset = scene.Block.GetConstraintOffset(0);
            bool inLocalSpace = settings.Has(ConstraintOptions.LocalSpace);
            var follower = new ConstraintFollower(kind);
            for (int i = 0; i < count; i++)
            {
                LocalPose local = scene.GetOutputLocal(kFirst + i);
                WorldPose world = scene.GetOutputWorld(kFirst + i);
                RigidTransform place = inLocalSpace ? new RigidTransform(local.Rotation, local.Position) : new RigidTransform(world.Rotation, world.Position);
                float weight = constraint.Sources[i].Weight;
                if (kind == ConstraintKind.Scale) follower.AddScale(inLocalSpace ? local.Scale : world.LossyScale, weight);
                else if (kind == ConstraintKind.Parent) follower.Add(place, weight, scene.Block.GetSourceOffset(0, i));
                else follower.Add(place, weight);
            }
            if (constraint.UpNode >= 0)
            {
                WorldPose up = scene.GetOutputWorld(kUp);
                follower.SetUpNode(new RigidTransform(up.Rotation, up.Position));
            }

            var errors = SimErrors.None;
            bool follows = follower.TrySolve(
                settings, constraint.Weight, scene.GetOutputWorld(Parent), target.Normalized, out LocalPose result, ref errors);
            AssertSame(scene.GetOutputLocal(Target), result, what);
            Assert.AreEqual(scene.GetErrors(Target), errors, what);
            return follows;
        }

        private static ConstraintSettings RandomSettings(ref Random random)
        {
            ConstraintSettings settings = ConstraintSettings.Default;
            if (random.NextBool()) settings.Options |= ConstraintOptions.TargetIsAnimated;
            if (random.NextInt(3) == 0) settings.Options |= ConstraintOptions.LocalSpace;
            if (random.NextBool())
            {
                settings.PositionAxes = (AxisFlags)random.NextInt(8);
                settings.RotationAxes = (AxisFlags)random.NextInt(8);
                settings.ScaleAxes = (AxisFlags)random.NextInt(8);
            }
            settings.Rest = RandomPose(ref random, false);
            if (random.NextBool()) settings.Offset = RandomPose(ref random, false);
            settings.UpMode = (UpMode)random.NextInt(5);
            settings.UpVector = random.NextFloat3(-1f, 1f);
            if (random.NextBool())
            {
                settings.AimAxis = random.NextFloat3(-1f, 1f);
                settings.UpAxis = random.NextFloat3(-1f, 1f);
                settings.RollRadians = random.NextFloat(-3f, 3f);
            }
            return settings;
        }

        private static LocalPose RandomPose(ref Random random, bool flat)
        {
            float3 scale = random.NextFloat3(0.3f, 2f) * math.select(1f, -1f, random.NextInt3(8) == 0);
            if (flat) scale[random.NextInt(3)] = 0f;
            return new LocalPose(random.NextFloat3(-2f, 2f), random.NextQuaternionRotation(), scale);
        }

        // Often exactly 0 or 1.
        private static float RandomWeight(ref Random random, float min, float max)
        {
            int kind = random.NextInt(5);
            return kind < 2 ? kind : random.NextFloat(min, max);
        }

        private static ConstraintSettings Settings(ConstraintOptions options)
        {
            ConstraintSettings settings = ConstraintSettings.Default;
            settings.Options = options;
            settings.Rest = kRest;
            settings.Offset = new LocalPose(new float3(0.1f, 0.2f, 0.3f), Degrees(5f, 10f, 15f), new float3(2f, 1f, 0.5f));
            return settings;
        }

        private static ConstraintFollower Follow(ConstraintKind kind, params float[] weights)
        {
            var follower = new ConstraintFollower(kind);
            for (int i = 0; i < weights.Length; i++) Add(ref follower, kind, kSources[i], weights[i]);
            return follower;
        }

        private static void Add(ref ConstraintFollower follower, ConstraintKind kind, in LocalPose source, float weight)
        {
            var place = new RigidTransform(source.Rotation, source.Position);
            if (kind == ConstraintKind.Scale) follower.AddScale(source.Scale, weight);
            else if (kind == ConstraintKind.Parent) follower.Add(place, weight, new RigidTransform(Degrees(0f, 30f, 0f), new float3(0.2f, 0f, 0.1f)));
            else follower.Add(place, weight);
        }

        // The result can be used all the same.
        private static void AssertNothingToFollow(
            in ConstraintFollower follower, ConstraintKind kind, SimErrors expected, ConstraintOptions options = ConstraintOptions.None)
        {
            var errors = SimErrors.None;
            Assert.IsFalse(follower.TrySolve(
                Settings(options | ConstraintOptions.TargetIsAnimated), 0.7f, kParent, kTarget, out LocalPose result, ref errors));
            AssertSame(kTarget, result, "With TargetIsAnimated");
            Assert.AreEqual(expected, errors);

            errors = SimErrors.None;
            Assert.IsFalse(follower.TrySolve(Settings(options), 0.7f, kParent, kTarget, out result, ref errors));
            AssertSame(kTarget.With(kRest, ConstraintFollower.PartsOf(kind)), result, "With the rest pose");
            Assert.AreEqual(expected, errors);
        }

        private static void AssertSame(in LocalPose expected, in LocalPose actual, string what)
        {
            if (!expected.Equals(actual))
                Assert.Fail($"{what}: {actual.Position}, {actual.Rotation}, {actual.Scale} instead of {expected.Position}, {expected.Rotation}, {expected.Scale}");
        }
    }
}
