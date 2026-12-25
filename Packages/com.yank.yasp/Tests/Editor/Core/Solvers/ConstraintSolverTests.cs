using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using static YanK.Yasp.Editor.Tests.ConstraintRig;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // C is constraints.md.
    public class ConstraintSolverTests
    {
        private const float kTolerance = 2e-6f;

        private static readonly ConstraintKind[] kKinds = (ConstraintKind[])Enum.GetValues(typeof(ConstraintKind));

        private static readonly LocalPose kPose = new LocalPose(new float3(0.5f, -0.2f, 0.3f), Degrees(20f, 40f, -10f), new float3(1f, 2f, 0.5f));
        private static readonly LocalPose kRest = new LocalPose(new float3(-1f, 3f, 2f), Degrees(-30f, 10f, 60f), new float3(3f, 1f, 0.2f));
        private static readonly LocalPose kSource = new LocalPose(new float3(1f, 2f, -1f), Degrees(70f, -20f, 15f), new float3(1.5f, 0.5f, 2f));

        // C2. An empty list is something else than one with empty places.
        [Test]
        public void WithoutAnythingToFollow([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig nothing = Posed(new ConstraintRig(kind));
            AssertLeftAlone(nothing.Run().Local);

            using ConstraintRig empty = Posed(new ConstraintRig(kind));
            empty.Constraint.HasEmptySources = true;
            AssertAt(kind, kRest, empty.Run().Local);

            using ConstraintRig weightless = Posed(new ConstraintRig(kind, kSource, kSource).WithSourceWeights(0f, 0f));
            AssertAt(kind, kRest, weightless.Run().Local);
            Assert.AreEqual(SimErrors.None, weightless.Errors);

            // C13. Also without any weight of its own, the constraint replaces the pose of the target.
            using ConstraintRig off = Posed(new ConstraintRig(kind, kSource).WithWeight(0f));
            AssertAt(kind, kRest, off.Run().Local);
            Assert.AreEqual(SimErrors.None, off.Errors);
        }

        // C5. See ConstraintRules.ScalePart.
        [Test]
        public void NegativeAndZeroScales()
        {
            using var rig = new ConstraintRig(ConstraintKind.Scale, Scaled(-4f, 2f, 0f), Scaled(1f, 2f, 5f));
            PoseAssert.Near(new float3(-2f, 2f, 0f), rig.Run().Local.Scale, kTolerance, "Average");

            // A source without weight doesn't count, whatever it is.
            rig.Scene.Block.SetSourceWeight(0, 0, 0f);
            PoseAssert.Near(new float3(1f, 2f, 5f), rig.Run().Local.Scale, kTolerance, "One source");

            using var mirrored = new ConstraintRig(ConstraintKind.Scale, Scaled(1f, 2f, 3f));
            mirrored.Constraint.Settings.Offset.Scale = new float3(-1f, 0f, 2f);
            PoseAssert.Near(new float3(-1f, 0f, 6f), mirrored.Run().Local.Scale, kTolerance, "Offset");
        }

        // C6, C20. The target gets the world pose of the source, whatever is above it.
        [Test]
        public void FollowsTheSourceInTheWorld(
            [Values(HierarchyShape.Skewed, HierarchyShape.Mirrored, HierarchyShape.Deep, HierarchyShape.FarAway)] HierarchyShape shape,
            [Values(1u, 2u, 3u)] uint seed)
        {
            var hierarchy = new TestHierarchy(shape, seed);
            SimDescription description = hierarchy.Describe();
            int target = hierarchy.Parents.Length - 1;
            var constraint = new ConstraintDescription { Kind = ConstraintKind.Parent, Target = target };
            constraint.Sources.Add(new SourceDescription(3));
            description.Constraints.Add(constraint);
            using var scene = new SimScene(description, hierarchy.Local[0].Position);
            scene.Advance(Frame);
            WorldPose wanted = scene.GetOutputWorld(3), reached = scene.GetOutputWorld(target);
            PoseAssert.Near(wanted.Position, reached.Position, shape == HierarchyShape.FarAway ? 0.3f : 1e-4f, "Position");
            PoseAssert.Near(wanted.Rotation, reached.Rotation, 1e-5f, "Rotation");
        }

        [Test]
        public void ScaleReachesTheWorldScale()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Scale, kSource).WithParent(new LocalPose(1f, Degrees(10f, 20f, 30f), new float3(-2f, 0.5f, 3f)));
            PoseAssert.Near(kSource.Scale, rig.Run().World.LossyScale, 1e-5f, "Scale");
        }

        // C6. Where the parents are doesn't matter at all.
        [Test]
        public void LocalSpaceCopiesTheLocalPose([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource)).WithParent(kRest);
            rig.Constraint.Settings.Options = ConstraintOptions.LocalSpace;
            rig.Description.Nodes[FirstSource].Parent = rig.Description.Nodes.Count;
            rig.Description.Nodes.Add(new NodeDescription { Rest = new LocalPose(5f, Degrees(50f, 0f, 120f), new float3(1f, -2f, 3f)) });
            LocalPose expected = kSource;
            if (kind == ConstraintKind.Aim || kind == ConstraintKind.LookAt)
                Assert.IsTrue(ConstraintMath.TryLook(kSource.Position - kPose.Position, math.up(), out expected.Rotation));
            AssertAt(kind, expected, rig.Run().Local);
        }

        // A node that only has a world pose is at the top of the world.
        [Test]
        public void LocalSpaceWithAWorldPose()
        {
            using var rig = new ConstraintRig(ConstraintKind.Position, kSource);
            rig.Description.Nodes[FirstSource].WorldInput = true;
            rig.Constraint.Settings.Options = ConstraintOptions.LocalSpace;
            PoseAssert.Near(kSource.Position, rig.Run().Local.Position, kTolerance, "Position");
        }

        // C14. An axis keeps what the target had, not its rest pose.
        [Test]
        public void OtherAxesKeepTheirValue([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0, 1, 2, 3, 4, 5, 6, 7)] int axes)
        {
            using ConstraintRig all = Posed(new ConstraintRig(kind, kSource)), rig = Posed(new ConstraintRig(kind, kSource));
            rig.Constraint.Settings.PositionAxes = rig.Constraint.Settings.RotationAxes = rig.Constraint.Settings.ScaleAxes = (AxisFlags)axes;
            LocalPose local = rig.Run().Local, full = all.Run().Local;
            float3 angles = ConstraintMath.ToEuler(local.Rotation);
            for (int i = 0; i < 3; i++)
            {
                LocalPose expected = (axes & 1 << i) != 0 ? full : kPose;
                Assert.AreEqual(expected.Position[i], local.Position[i]);
                Assert.AreEqual(expected.Scale[i], local.Scale[i]);
                Assert.AreEqual(ConstraintMath.ToEuler(expected.Rotation)[i], angles[i], 1e-5f);
            }
            if (axes == 0) AssertLeftAlone(local);
        }

        // Each one only changes its own axis, so both have an effect.
        [Test]
        public void SeveralOnOneTargetRunOneAfterTheOther()
        {
            using ConstraintRig rig = new ConstraintRig(ConstraintKind.Position, At(1f, 2f, 3f), At(4f, 5f, 6f)).WithTarget(At(7f, 8f, 9f));
            rig.Constraint.Sources.RemoveAt(1);
            rig.Constraint.Settings.PositionAxes = AxisFlags.X;
            var second = new ConstraintDescription { Kind = ConstraintKind.Position, Target = Target, Order = 1 };
            second.Settings.PositionAxes = AxisFlags.Y;
            second.Sources.Add(new SourceDescription(FirstSource + 1));
            rig.Description.Constraints.Add(second);
            for (int frame = 0; frame < 3; frame++) PoseAssert.Near(new float3(1f, 5f, 9f), rig.Run().Local.Position, kTolerance, $"Frame {frame}");
        }

        // C15.
        [Test]
        public void NoTimeMeansNoSmoothedMovement(
            [ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0f, -1f, float.NaN, float.NegativeInfinity)] float deltaTime)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource));
            rig.Constraint.Settings.SmoothingSeconds = 0.2f;
            AssertLeftAlone(rig.Run(deltaTime).Local);
            LocalPose moved = rig.Run().Local;
            Assert.AreNotEqual(kPose, moved);
            AssertSame(moved, rig.Run(deltaTime).Local);

            // Without smoothing, time doesn't matter.
            using ConstraintRig direct = Posed(new ConstraintRig(kind, kSource)), expected = Posed(new ConstraintRig(kind, kSource));
            AssertSame(expected.Run().Local, direct.Run(deltaTime).Local);
        }

        // What is left of the way shrinks to 1/e in each SmoothingSeconds.
        [Test]
        public void SmoothingDoesNotDependOnTheFrameRate([Values(0.001f, 0.01f, 0.07f, 0.5f)] float deltaTime)
        {
            using var rig = new ConstraintRig(ConstraintKind.Position, At(1f, 0f, 0f));
            rig.Constraint.Settings.SmoothingSeconds = 0.25f;
            var frames = (int)math.round(0.5f / deltaTime);
            for (int i = 0; i < frames; i++) rig.Run(deltaTime);
            Assert.AreEqual(1f - math.exp(-frames * deltaTime / 0.25f), rig.Local.Position.x, 1e-4f);
            rig.Run(float.PositiveInfinity);
            Assert.AreEqual(1f, rig.Local.Position.x, kTolerance);
        }

        // C15. Decided by the user: something else writes these parts in every frame, but nothing can be seen of that.
        [Test]
        public void SmoothingOnAnAnimatedTarget([Values(PoseParts.Position, PoseParts.Rotation, PoseParts.Position | PoseParts.Rotation)] PoseParts parts)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(ConstraintKind.Parent, kSource).WithParent(kRest));
            using ConstraintRig alone = Posed(new ConstraintRig(ConstraintKind.Parent, kSource).WithParent(kRest));
            rig.Constraint.Settings.SmoothingSeconds = alone.Constraint.Settings.SmoothingSeconds = 0.2f;
            AssertSame(alone.Run().Local, rig.Run().Local);
            for (int frame = 1; frame < 20; frame++)
            {
                LocalPose animated = kPose;
                if ((parts & PoseParts.Position) != 0) animated.Position += 0.1f * frame;
                if ((parts & PoseParts.Rotation) != 0) animated.Rotation = math.mul(animated.Rotation, quaternion.RotateY(0.1f * frame));
                rig.Scene.SetInputLocal(Target, animated);
                rig.Scene.Block.SetAnimatedParts(rig.Scene.Block.NodeIndex(Target), parts);
                AssertSame(alone.Run().Local, rig.Run().Local);
            }
        }

        // C16, C17. Decided by the user: smoothing doesn't count while it is held. The parent of the target moves in every frame.
        [Test]
        public void HoldsTheWorldPose([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values] bool rebake, [Values(0f, 0.3f)] float smoothing)
        {
            // Not scaled unevenly, as ConstraintRules.ToWorldScale isn't exactly the world scale then.
            LocalPose ParentAt(int frame) => new LocalPose(new float3(0.1f * frame, 1f, 0f), Degrees(5f * frame, 10f, 3f * frame), 1f + 0.1f * frame);

            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource));
            rig.Scene.SetInputLocal(Parent, ParentAt(0));
            ConstraintSettings settings = rig.Constraint.Settings;
            settings.SmoothingSeconds = smoothing;
            settings.Options = rebake ? ConstraintOptions.RebakeOnRelease : ConstraintOptions.None;
            rig.Change(settings);
            LocalPose last = rig.Run().Local;

            // As if only the parent had moved since the last frame.
            WorldPose held = WorldPose.Identity.Child(ParentAt(1)).Child(last);
            settings.Options |= ConstraintOptions.HoldInWorld;
            rig.Change(settings);
            for (int frame = 1; frame < 8; frame++)
            {
                rig.Scene.SetInputLocal(Parent, ParentAt(frame));
                if (frame == 4) rig.Scene.Block.MoveOrigin(new float3(-3f, 8f, 1f));
                rig.Run();
                if (Moves(kind)) PoseAssert.Near(held.Position, rig.World.Position, 1e-5f, $"Position in frame {frame}");
                if (Turns(kind)) PoseAssert.Near(held.Rotation, rig.World.Rotation, 1e-5f, $"Rotation in frame {frame}");
                if (kind == ConstraintKind.Scale) PoseAssert.Near(held.LossyScale, rig.World.LossyScale, 1e-5f, $"Scale in frame {frame}");
            }

            last = rig.Local;
            settings.Options &= ~ConstraintOptions.HoldInWorld;
            rig.Change(settings);
            rig.Run();
            if (rebake)
            {
                AssertAt(kind, last, rig.Local, 1e-5f);

                // The new offset stays when the settings are written again, until they have another one.
                for (int frame = 0; frame < 100; frame++)
                {
                    rig.Change(settings);
                    rig.Run();
                }
                AssertAt(kind, last, rig.Local, 1e-5f);
                if (kind == ConstraintKind.Parent)
                {
                    rig.Scene.Block.SetSourceOffset(0, 0, new RigidTransform(kRest.Rotation, kRest.Position));
                    rig.Constraint.Sources[0] = new SourceDescription(FirstSource, 1f, new RigidTransform(kRest.Rotation, kRest.Position));
                }
                settings.Offset = kRest;
                rig.Change(settings);
            }

            // Follows the sources again.
            for (int frame = 0; frame < 1000; frame++) rig.Run();
            using ConstraintRig fresh = Posed(new ConstraintRig(kind, kSource));
            fresh.Constraint.Sources[0] = rig.Constraint.Sources[0];
            fresh.Constraint.Settings = settings;
            fresh.Constraint.Settings.SmoothingSeconds = 0f;
            fresh.Scene.SetInputLocal(Parent, ParentAt(7));
            AssertAt(kind, fresh.Run().Local, rig.Local, 1e-5f);
        }

        // C17, C18. Decided by the user: also a scale with several sources stays where it is, the measured one jumps.
        [Test]
        public void SeveralSourcesDoNotJumpWhenReleased([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            LocalPose second = new LocalPose(new float3(-1f, 0.5f, 2f), Degrees(0f, 50f, 20f), new float3(0.7f, 1.2f, 3f));
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource, second).WithParent(kRest).WithSourceWeights(0.6f, 0.4f));
            rig.Constraint.Settings.Options = ConstraintOptions.HoldInWorld | ConstraintOptions.RebakeOnRelease;
            AssertAt(kind, kPose, rig.Run().Local, 1e-5f);
            ConstraintSettings settings = rig.Constraint.Settings;
            settings.Options = ConstraintOptions.RebakeOnRelease;
            rig.Change(settings);
            for (int frame = 0; frame < 3; frame++) AssertAt(kind, kPose, rig.Run().Local, 1e-5f);
            if (kind != ConstraintKind.Parent) return;

            // Both sources have the same offset in the world, from their average to the target.
            WorldPose target = rig.World;
            float3 away = target.Position - (0.6f * kSource.Position + 0.4f * second.Position);
            PoseAssert.Near(away, math.rotate(kSource.Rotation, rig.Scene.Block.GetSourceOffset(0, 0).pos), 1e-5f, "First offset");
            PoseAssert.Near(away, math.rotate(second.Rotation, rig.Scene.Block.GetSourceOffset(0, 1).pos), 1e-5f, "Second offset");
        }

        // C17. On purpose: the measured scale jumps when the weight of its only source isn't 1. The parent moves until it is released.
        [Test]
        public void ASingleSourceOfAnyWeightDoesNotJumpWhenReleased(
            [ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0.3f, 1f, 2.5f)] float weight, [Values(0f, 0.3f)] float smoothing, [Values] bool inLocalSpace)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource).WithSourceWeights(weight)).WithParent(kRest);
            using ConstraintRig expected = Posed(new ConstraintRig(kind, kSource)).WithParent(kRest);
            ConstraintSettings settings = rig.Constraint.Settings;
            settings.SmoothingSeconds = smoothing;
            settings.Options = ConstraintOptions.RebakeOnRelease | (inLocalSpace ? ConstraintOptions.LocalSpace : ConstraintOptions.None);
            LocalPose last = default;
            for (int frame = 0; frame < 20; frame++)
            {
                if (frame == 5) settings.Options |= ConstraintOptions.HoldInWorld;
                if (frame == 10) settings.Options &= ~ConstraintOptions.HoldInWorld;
                foreach (ConstraintRig each in new[] { rig, expected })
                {
                    each.Change(settings);
                    if (frame <= 10) each.Scene.SetInputLocal(Parent, new LocalPose(kRest.Position + 0.1f * frame, math.mul(kRest.Rotation, Degrees(2f * frame, 0f, frame)), kRest.Scale * (1f + 0.02f * frame)));
                    if (frame < 10 || frame >= 15) each.Scene.SetInputLocal(FirstSource, new LocalPose(kSource.Position - 0.05f * frame, math.mul(kSource.Rotation, Degrees(0f, 3f * frame, 0f)), kSource.Scale * (1f + 0.03f * frame)));
                    each.Run();
                }
                if (frame == 9) last = rig.Local;
                if (frame >= 10 && frame < 15) AssertAt(kind, last, rig.Local, 1e-5f);

                // The weight doesn't matter after that either.
                AssertAt(kind, expected.Local, rig.Local, 1e-5f);
            }
            Assert.Greater(math.distance(last.Position, rig.Local.Position) + math.distance(last.Rotation.value, rig.Local.Rotation.value) + math.distance(last.Scale, rig.Local.Scale), 1e-3f, "It follows again.");
        }

        // C17. Neither the rest pose nor the weight of the constraint is made up for, so the target goes toward the rest pose then.
        [Test]
        public void WithHalfOfTheWeightItGoesTowardTheRestPoseWhenReleased()
        {
            using ConstraintRig rig = Posed(new ConstraintRig(ConstraintKind.Position, kSource).WithWeight(0.5f));
            rig.Constraint.Settings.Options = ConstraintOptions.HoldInWorld | ConstraintOptions.RebakeOnRelease;
            rig.Run();
            ConstraintSettings settings = rig.Constraint.Settings;
            settings.Options = ConstraintOptions.RebakeOnRelease;
            rig.Change(settings);
            PoseAssert.Near((kPose.Position + kRest.Position) / 2f, rig.Run().Local.Position, 1e-5f, "Position");
        }

        // C19. The target is left alone, and follows again at once.
        [Test]
        public void SwitchedOffAndOn([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource));
            LocalPose followed = rig.Run().Local;
            rig.Scene.Block.SetConstraintActive(0, false);
            AssertLeftAlone(rig.Run().Local);
            rig.Scene.Block.SetConstraintActive(0, true);
            AssertSame(followed, rig.Run().Local);
        }

        // C19. Smoothing goes on from where the target is then, but HoldInWorld brings it back to where it was held before.
        [Test]
        public void WhatIsStillKnownWhenSwitchedOn([Values] bool hold)
        {
            using var rig = new ConstraintRig(ConstraintKind.Position, At(10f, 0f, 0f));
            rig.Constraint.Settings.SmoothingSeconds = 1f;
            if (hold) rig.Constraint.Settings.Options = ConstraintOptions.HoldInWorld;
            rig.Run(0.5f).Run(0.5f);
            rig.Scene.Block.SetConstraintActive(0, false);
            rig.Scene.SetInputLocal(Target, At(-7f, 0f, 0f));
            rig.Run();
            rig.Scene.Block.SetConstraintActive(0, true);
            rig.Run(0.5f);
            Assert.AreEqual(hold ? 0f : 10f - 17f * math.exp(-0.5f), rig.Local.Position.x, 1e-5f);
        }

        // C21. They go on from each other, so the target comes to rest between the two goals.
        [Test]
        public void TwoSmoothedOnesOnOneTarget()
        {
            using ConstraintRig rig = TwoOnOneTarget(0.3f, 0.2f);
            float first = 1f - math.exp(-Frame / 0.3f), second = 1f - math.exp(-Frame / 0.2f);
            float3 expected = kPose.Position;
            for (int frame = 0; frame < 300; frame++)
            {
                expected = math.lerp(math.lerp(expected, kSource.Position, first), kRest.Position, second);
                PoseAssert.Near(expected, rig.Run().Local.Position, 1e-5f, $"Frame {frame}");
            }
        }

        // C21. Decided by the user: it holds what could be seen, and not what the first constraint has just done.
        [Test]
        public void HoldingWithAnotherConstraintOnTheTarget()
        {
            using ConstraintRig rig = TwoOnOneTarget(0f, 0f);
            PoseAssert.Near(kRest.Position, rig.Run().Local.Position, kTolerance, "Before");
            ConstraintSettings settings = rig.Description.Constraints[1].Settings;
            settings.Options = ConstraintOptions.HoldInWorld;
            rig.Scene.Block.SetConstraintSettings(1, settings);
            for (int frame = 0; frame < 3; frame++)
            {
                // It also has to stay when everything above it moves later on.
                if (frame > 0) rig.Scene.SetInputLocal(Parent, At(frame, 0f, 0f));
                PoseAssert.Near(kRest.Position, rig.Run().World.Position, 1e-5f, $"Frame {frame}");
            }
        }

        // C19. The other one still runs.
        [Test]
        public void OneOfTwoIsSwitchedOffAndOn([Values] bool aPart)
        {
            using ConstraintRig rig = TwoOnOneTarget(0f, 0f);
            if (aPart) rig.Constraint.Kind = ConstraintKind.Rotation;
            rig.Run();
            SimBlock block = rig.Scene.Block;
            block.SetConstraintActive(1, false);
            PoseAssert.Near((aPart ? kRest : kSource).Position, rig.Run().Local.Position, kTolerance, "Off");
            block.StartConstraint(1, At(7f, 7f, 7f));
            ConstraintSettings settings = rig.Description.Constraints[1].Settings;
            settings.SmoothingSeconds = 1f;
            block.SetConstraintSettings(1, settings);
            PoseAssert.Near(math.lerp(aPart ? 7f : kSource.Position, kRest.Position, 1f - math.exp(-0.5f)), rig.Run(0.5f).Local.Position, 1e-5f, "On");
            PoseAssert.Near(aPart ? kSource.Rotation : quaternion.identity, rig.Local.Rotation, kTolerance, "Rotation");
        }

        // C14. They stay where they are then, and don't go back to where they started.
        [Test]
        public void AxesThatAreTurnedOffStay([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0f, 0.3f)] float smoothing, [Values] bool hold)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource));
            ConstraintSettings settings = rig.Constraint.Settings;
            settings.SmoothingSeconds = smoothing;
            rig.Change(settings);
            for (int frame = 0; frame < 5; frame++) rig.Run();
            LocalPose last = rig.Local;
            settings.PositionAxes = settings.RotationAxes = settings.ScaleAxes = AxisFlags.X;
            if (hold) settings.Options = ConstraintOptions.HoldInWorld;
            rig.Change(settings);
            rig.Scene.SetInputLocal(FirstSource, kRest);
            float3 angles = ConstraintMath.ToEuler(last.Rotation), others = new float3(0f, 1f, 1f);
            for (int frame = 0; frame < 5; frame++)
            {
                LocalPose now = rig.Run().Local;
                PoseAssert.Near(last.Position * others, now.Position * others, 1e-5f, "Position");
                PoseAssert.Near(angles * others, ConstraintMath.ToEuler(now.Rotation) * others, 1e-5f, "Rotation");
                PoseAssert.Near(last.Scale * others, now.Scale * others, 1e-5f, "Scale");
            }
            if (hold) AssertAt(kind, last, rig.Local, 1e-5f);
        }

        // C15. Such as when it got another parent and stayed in its place.
        [Test]
        public void SmoothingGoesOnFromAnotherPose()
        {
            using var rig = new ConstraintRig(ConstraintKind.Position, At(10f, 0f, 0f));
            rig.Constraint.Settings.SmoothingSeconds = 1f;
            rig.Run(0.5f).Scene.Block.SetConstraintPose(0, At(-7f, 0f, 0f));
            Assert.AreEqual(10f - 17f * math.exp(-0.5f), rig.Run(0.5f).Local.Position.x, 1e-5f);
            rig.Scene.Block.SetConstraintPose(0, At(float.NaN, 0f, 0f));
            Assert.AreEqual(10f - 17f * math.exp(-1f), rig.Run(0.5f).Local.Position.x, 1e-5f);
        }

        // C14. The shortest way to another rotation also turns around the axes that aren't selected.
        [Test]
        public void OtherAxesKeepTheirValueWhileItIsSmoothed([Values(1, 2, 3, 4, 5, 6)] int axes)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(ConstraintKind.Rotation, new LocalPose(0f, Degrees(60f, -100f, 120f), 1f)));
            rig.Constraint.Settings.SmoothingSeconds = 0.2f;
            rig.Constraint.Settings.RotationAxes = (AxisFlags)axes;
            float3 own = ConstraintMath.ToEuler(kPose.Rotation);
            for (int frame = 0; frame < 60; frame++)
            {
                float3 angles = ConstraintMath.ToEuler(rig.Run().Local.Rotation);
                for (int i = 0; i < 3; i++)
                    if ((axes & 1 << i) == 0) Assert.AreEqual(own[i], angles[i], 1e-4f, $"Frame {frame}, axis {i}");
            }
        }

        // Decided by the user, the measured one loses its rotation (C24).
        [Test]
        public void InTheSamePlaceTheLastDirectionCounts([Values(ConstraintKind.Aim, ConstraintKind.LookAt)] ConstraintKind kind, [Values(1f, 0.5f, -0.5f)] float weight)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, At(1f, 2f, 3f)).WithWeight(weight));
            LocalPose followed = rig.Run().Local;
            Assert.AreEqual(SimErrors.None, rig.Errors);
            foreach (float away in new[] { 0f, 5e-7f, 0f })
            {
                LocalPose same = kPose;
                same.Position.x += away;
                rig.Scene.SetInputLocal(FirstSource, same);
                AssertSame(followed, rig.Run().Local);
                Assert.AreEqual(SimErrors.NoDirection, rig.Errors);
            }
            rig.Scene.SetInputLocal(FirstSource, At(1f, 2f, 3f));
            AssertSame(followed, rig.Run().Local);
            Assert.AreEqual(SimErrors.None, rig.Errors);

            // Only the direction is kept, so the target doesn't turn with its parent.
            WorldPose world = rig.World;
            LocalPose moved = kPose;
            moved.Position = math.rotate(Degrees(0f, 0f, 50f), kPose.Position);
            rig.Scene.SetInputLocal(Parent, Turned(0f, 0f, 50f));
            rig.Scene.SetInputLocal(FirstSource, moved);
            if (weight == 1f) PoseAssert.Near(world.Rotation, rig.Run().World.Rotation, 1e-5f, "World rotation");
        }

        [Test]
        public void InTheSamePlaceFromTheStartOnlyTheRestPoseIsLeft([Values(ConstraintKind.Aim, ConstraintKind.LookAt)] ConstraintKind kind)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kPose));
            for (int frame = 0; frame < 3; frame++)
            {
                AssertAt(kind, kRest, rig.Run().Local);
                Assert.AreEqual(SimErrors.NoDirection, rig.Errors);
            }

            // What it looked at before it was switched off doesn't count any more.
            rig.Scene.SetInputLocal(FirstSource, At(1f, 2f, 3f));
            rig.Run();
            rig.Scene.Block.SetConstraintActive(0, false);
            rig.Run();
            rig.Scene.Block.SetConstraintActive(0, true);
            rig.Scene.SetInputLocal(FirstSource, kPose);
            AssertAt(kind, kRest, rig.Run().Local);
        }

        // C24. That of the world, or of the parent in local space.
        [Test]
        public void AMissingUpNodeIsAtTheZeroPoint([Values(ConstraintKind.Aim, ConstraintKind.LookAt)] ConstraintKind kind, [Values] bool inLocalSpace)
        {
            ConstraintRig New()
            {
                ConstraintRig rig = Posed(new ConstraintRig(kind, At(1f, 2f, 3f)).WithParent(kRest));
                rig.Constraint.Settings.UpMode = UpMode.TowardNode;
                rig.Constraint.Settings.RollRadians = kind == ConstraintKind.LookAt ? 0.5f : 0f;
                if (inLocalSpace) rig.Constraint.Settings.Options = ConstraintOptions.LocalSpace;
                return rig;
            }
            using ConstraintRig missing = New(), there = New();
            there.Constraint.UpNode = there.Description.Nodes.Count;
            there.Description.Nodes.Add(new NodeDescription { Parent = inLocalSpace ? Parent : -1 });
            AssertSame(there.Run().Local, missing.Run().Local);
        }

        // C10, C12. Decided by the user: up is where the node really is or points to. The measured one takes it as it is in the world, although
        // everything else is local.
        [Test]
        public void AnUpNodeInLocalSpace(
            [Values(ConstraintKind.Aim, ConstraintKind.LookAt)] ConstraintKind kind, [Values(UpMode.TowardNode, UpMode.NodeRotation)] UpMode mode)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, At(1f, 2f, 3f)).WithParent(kRest));
            rig.Constraint.Settings.UpMode = mode;
            rig.Constraint.Settings.UpVector = new float3(0f, 2f, 1f);
            rig.Constraint.Settings.Options = ConstraintOptions.LocalSpace;
            int above = rig.Description.Nodes.Count;
            rig.Description.Nodes.Add(new NodeDescription { Rest = new LocalPose(new float3(4f, -2f, 1f), Degrees(0f, 0f, 70f), 2f) });
            rig.Constraint.UpNode = above + 1;
            rig.Description.Nodes.Add(new NodeDescription { Parent = above, Rest = At(0.3f, 0.2f, 0.1f) });
            rig.Run();
            WorldPose node = rig.Scene.GetOutputWorld(above + 1);
            float3 up = mode == UpMode.NodeRotation ? math.rotate(node.Rotation, rig.Constraint.Settings.UpVector) : node.Position - rig.World.Position;
            up = math.rotate(math.conjugate(kRest.Rotation), up) / (mode == UpMode.TowardNode ? kRest.Scale : 1f);
            Assert.IsTrue(ConstraintMath.TryLook(new float3(1f, 2f, 3f) - kPose.Position, up, out quaternion expected));
            PoseAssert.Near(expected, rig.Local.Rotation, 1e-5f, "Rotation");
        }

        // C17. Decided by the user: the measured aims jump, and so does a parent constraint with several sources.
        [Test]
        public void InLocalSpaceNothingJumpsWhenReleased([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(1, 2)] int sources)
        {
            using ConstraintRig rig = Posed(sources == 1
                ? new ConstraintRig(kind, kSource).WithSourceWeights(0.6f)
                : new ConstraintRig(kind, kSource, kRest).WithSourceWeights(0.6f, 0.4f)).WithParent(kRest);
            if (kind == ConstraintKind.LookAt) rig.Constraint.Settings.RollRadians = 0.7f;
            rig.Constraint.Settings.Options = ConstraintOptions.HoldInWorld | ConstraintOptions.RebakeOnRelease | ConstraintOptions.LocalSpace;
            rig.Run();
            ConstraintSettings settings = rig.Constraint.Settings;
            settings.Options = ConstraintOptions.RebakeOnRelease | ConstraintOptions.LocalSpace;
            rig.Change(settings);
            for (int frame = 0; frame < 3; frame++) AssertAt(kind, kPose, rig.Run().Local, 1e-5f);
        }

        // C24.
        [Test]
        public void AnAimAxisWithoutLengthTurnsNothing()
        {
            using ConstraintRig rig = Posed(new ConstraintRig(ConstraintKind.Aim, kSource));
            rig.Constraint.Settings.AimAxis = float3.zero;
            PoseAssert.Near(quaternion.identity, rig.Run().Local.Rotation, kTolerance, "Rotation");
            Assert.AreEqual(SimErrors.NoDirection, rig.Errors);
        }

        // C24. The same as without up, so the up axis doesn't matter either.
        [Test]
        public void StraightUpTheAimAxisTurnsTheShortWay([Values(1f, -1f)] float up)
        {
            using var rig = new ConstraintRig(ConstraintKind.Aim, At(0f, 3f * up, 0f));
            rig.Constraint.Settings.AimAxis = new float3(2f, 0f, 0f);
            rig.Constraint.Settings.UpAxis = new float3(0f, 1f, 1f);
            PoseAssert.Near(quaternion.RotateZ(up * math.PI / 2f), rig.Run().Local.Rotation, kTolerance, "Rotation");
            Assert.AreEqual(SimErrors.NoDirection, rig.Errors);
        }

        // C24. The measured one makes half a turn more when the axes are opposite, the user decided against that.
        [Test]
        public void UpAxesOnTheLineOfTheAimAxisAreAllTheSame()
        {
            var axis = new float3(1f, 2f, 3f);
            using ConstraintRig same = new ConstraintRig(ConstraintKind.Aim, kSource), opposite = new ConstraintRig(ConstraintKind.Aim, kSource);
            same.Constraint.Settings.AimAxis = opposite.Constraint.Settings.AimAxis = axis;
            same.Constraint.Settings.UpAxis = 2f * axis;
            opposite.Constraint.Settings.UpAxis = -axis;
            AssertSame(same.Run().Local, opposite.Run().Local);
            PoseAssert.Near(math.normalize(kSource.Position), math.rotate(same.Local.Rotation, math.normalize(axis)), kTolerance, "Aim axis");
        }

        // Decided by the user: a single source is like several ones (C3b, C9, C17). Empty ones don't count (C5).
        [Test]
        public void TheWeightOfASingleSourceDoesNotMatter([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values] bool besideAnEmptyOne)
        {
            using ConstraintRig full = Posed(new ConstraintRig(kind, kSource).WithParent(Turned(30f, 10f, 0f)));
            LocalPose followed = full.Run().Local;
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource).WithParent(Turned(30f, 10f, 0f)).WithSourceWeights(0f));
            rig.Constraint.HasEmptySources = besideAnEmptyOne;
            AssertAt(kind, kRest, rig.Run().Local);
            for (float weight = 0.01f; weight < 2f; weight += 0.1f)
            {
                rig.Scene.Block.SetSourceWeight(0, 0, weight);
                AssertAt(kind, followed, rig.Run().Local);
            }
        }

        // This is what follows only halfway: from the rest pose to the sources, without any jump.
        [Test]
        public void TheWeightOfTheConstraintFades([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource).WithWeight(0f));
            LocalPose last = rig.Run().Local;
            AssertAt(kind, kRest, last);
            const int steps = 200;
            for (int i = 1; i <= steps; i++)
            {
                rig.Scene.Block.SetConstraintWeight(0, i / (float)steps);
                LocalPose next = rig.Run().Local;
                Assert.Less(math.distance(last.Position, next.Position), 0.05f);
                Assert.Less(math.distance(last.Scale, next.Scale), 0.05f);
                Assert.Greater(math.abs(math.dot(last.Rotation, next.Rotation)), 0.9995f);
                last = next;
            }
            using ConstraintRig full = Posed(new ConstraintRig(kind, kSource));
            AssertSame(full.Run().Local, last);
        }

        // Nothing is pulled toward where the simulation has its zero point.
        [Test]
        public void TheOriginDoesNotMatter([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig here = Posed(new ConstraintRig(kind, kSource).WithSourceWeights(0.5f)), there = Posed(new ConstraintRig(kind, kSource).WithSourceWeights(0.5f));
            here.Origin = float3.zero;
            there.Origin = new float3(20f, -10f, 5f);
            AssertAt(kind, here.Run().Local, there.Run().Local, 1e-5f);
        }

        // Anything that a user or an animation can set up. There is always a pose, and an error says when it isn't the wanted one.
        [Test]
        public void NeverBreaks([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(1u, 2u, 3u, 4u)] uint seed)
        {
            var random = new Random(seed);
            for (int round = 0; round < 300; round++)
            {
                LocalPose Any() => new LocalPose(AnyVector(ref random), random.NextQuaternionRotation(), AnyVector(ref random));
                using ConstraintRig rig = new ConstraintRig(kind, Any(), Any(), LocalPose.Identity).WithParent(Any()).WithTarget(Any());
                rig.Constraint.UpNode = random.NextInt(-1, 4);
                rig.Constraint.Settings = AnySettings(ref random);
                rig.Constraint.Weight = AnyNumber(ref random);
                rig.Constraint.HasEmptySources = random.NextBool();
                while (rig.Constraint.Sources.Count > 0 && random.NextInt(4) == 0) rig.Constraint.Sources.RemoveAt(0);
                var weights = new float[rig.Constraint.Sources.Count];
                for (int i = 0; i < weights.Length; i++) weights[i] = math.abs(AnyNumber(ref random));
                rig.WithSourceWeights(weights);
                for (int frame = 0; frame < 4; frame++)
                {
                    rig.Scene.SetInputLocal(random.NextInt(4), Any());
                    if (random.NextBool()) rig.Change(AnySettings(ref random));
                    rig.Run(AnyNumber(ref random));
                    Assert.IsTrue(rig.Local.IsFinite, $"Round {round}");
                    Assert.AreEqual(1f, math.length(rig.Local.Rotation.value), 1e-5f, $"Round {round}");
                }
            }
        }

        [Test]
        public void ImpossibleNumbersLeaveTheTargetAlone()
        {
            using ConstraintRig rig = Posed(new ConstraintRig(ConstraintKind.Position, kSource).WithWeight(float.NaN));
            AssertLeftAlone(rig.Run().Local);
            Assert.AreEqual(SimErrors.InvalidResult, rig.Errors);

            // Nothing is left of them afterwards.
            rig.Scene.Block.SetConstraintWeight(0, 1f);
            PoseAssert.Near(kSource.Position, rig.Run().World.Position, 1e-5f, "Position");
            Assert.AreEqual(SimErrors.None, rig.Errors);
        }

        // Decided by the user, the measured one puts the target somewhere else (C26).
        [Test]
        public void CollapsedParentsAreReported()
        {
            LocalPose flat = Scaled(0f, 2f, 1f);
            using ConstraintRig position = new ConstraintRig(ConstraintKind.Position, At(1f, 2f, 3f)).WithParent(flat).WithTarget(At(7f, 8f, 9f));
            PoseAssert.Near(new float3(7f, 1f, 3f), position.Run().Local.Position, kTolerance, "Position");
            Assert.AreEqual(SimErrors.CollapsedScale, position.Errors);
            using ConstraintRig scale = new ConstraintRig(ConstraintKind.Scale, Scaled(1f, 2f, 3f)).WithParent(flat).WithTarget(Scaled(7f, 8f, 9f));
            PoseAssert.Near(new float3(7f, 1f, 3f), scale.Run().Local.Scale, kTolerance, "Scale");
            Assert.AreEqual(SimErrors.CollapsedScale, scale.Errors);

            // A rotation can always be reached.
            using ConstraintRig rotation = new ConstraintRig(ConstraintKind.Rotation, kSource).WithParent(flat);
            PoseAssert.Near(kSource.Rotation, rotation.Run().Local.Rotation, kTolerance, "Rotation");
            Assert.AreEqual(SimErrors.None, rotation.Errors);
        }

        [Test]
        public void SameInputGivesTheSameBits([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            var runs = new LocalPose[2][];
            for (int run = 0; run < 2; run++)
            {
                var random = new Random(77);
                using ConstraintRig rig = Posed(new ConstraintRig(kind, kSource, kPose, kRest).WithSourceWeights(0.3f, 0.5f, 0.9f).WithWeight(0.7f));
                rig.UseJobs = mode != RunMode.Direct;
                rig.Constraint.Settings.SmoothingSeconds = 0.1f;
                rig.Constraint.Settings.PositionAxes = rig.Constraint.Settings.RotationAxes = AxisFlags.X | AxisFlags.Z;
                runs[run] = new LocalPose[60];
                for (int frame = 0; frame < runs[run].Length; frame++)
                {
                    rig.Scene.SetInputLocal(FirstSource, new LocalPose(random.NextFloat3(), random.NextQuaternionRotation(), random.NextFloat3(0.5f, 2f)));
                    rig.Scene.Advance(random.NextFloat(0.1f));
                    runs[run][frame] = rig.Local;
                }
            }
            Assert.AreEqual(runs[0], runs[1]);
        }

        // Another block takes over, for example when a component was added.
        [Test]
        public void AnotherBlockCarriesOn([Values] bool hold)
        {
            ConstraintRig New()
            {
                ConstraintRig rig = Posed(new ConstraintRig(ConstraintKind.Parent, kSource).WithParent(kRest));
                rig.Constraint.Settings.SmoothingSeconds = 0.5f;
                return rig;
            }
            using ConstraintRig old = New(), continued = New();
            continued.Origin = new float3(4f, 4f, 4f);
            ConstraintSettings settings = old.Constraint.Settings;
            settings.Options = ConstraintOptions.RebakeOnRelease | ConstraintOptions.HoldInWorld;
            old.Run();
            old.Change(settings);
            old.Run();
            if (!hold)
            {
                settings.Options = ConstraintOptions.RebakeOnRelease;
                old.Change(settings);
                old.Run();
            }
            continued.Change(settings);
            continued.Scene.Block.ContinueConstraint(0, old.Scene.Block, 0);
            foreach (ConstraintRig rig in new[] { old, continued }) rig.Scene.SetInputLocal(Parent, kSource);
            for (int frame = 0; frame < 5; frame++) AssertAt(ConstraintKind.Parent, old.Run().Local, continued.Run().Local, 1e-5f);
        }

        // The second one runs last, and goes to the position of kRest.
        private static ConstraintRig TwoOnOneTarget(float smoothing, float secondSmoothing)
        {
            ConstraintRig rig = new ConstraintRig(ConstraintKind.Position, kSource, kRest).WithTarget(kPose);
            rig.Constraint.Sources.RemoveAt(1);
            rig.Constraint.Settings.SmoothingSeconds = smoothing;
            var second = new ConstraintDescription { Kind = ConstraintKind.Position, Target = Target, Order = 1 };
            second.Settings.SmoothingSeconds = secondSmoothing;
            second.Sources.Add(new SourceDescription(FirstSource + 1));
            rig.Description.Constraints.Add(second);
            return rig;
        }

        // With a target and a rest pose that aren't the same as anything else.
        private static ConstraintRig Posed(ConstraintRig rig)
        {
            rig.Constraint.Settings.Rest = kRest;
            return rig.WithTarget(kPose);
        }

        private static float AnyNumber(ref Random random)
        {
            switch (random.NextInt(12))
            {
                case 0: return 0f;
                case 1: return 1e-20f;
                case 2: return 1e20f;
                case 3: return float.NaN;
                case 4: return -random.NextFloat();
                default: return random.NextFloat(2f);
            }
        }

        private static float3 AnyVector(ref Random random)
        {
            switch (random.NextInt(6))
            {
                case 0: return float3.zero;
                case 1: return random.NextFloat3(-1f, 1f) * new float3(random.NextBool3());
                case 2: return random.NextFloat3Direction() * 1e-12f;
                default: return random.NextFloat3(-2f, 2f);
            }
        }

        private static ConstraintSettings AnySettings(ref Random random) => new ConstraintSettings
        {
            Options = (ConstraintOptions)random.NextInt(16),
            PositionAxes = (AxisFlags)random.NextInt(8),
            RotationAxes = (AxisFlags)random.NextInt(8),
            ScaleAxes = (AxisFlags)random.NextInt(8),
            SmoothingSeconds = AnyNumber(ref random),
            Rest = new LocalPose(AnyVector(ref random), random.NextQuaternionRotation(), AnyVector(ref random)),
            Offset = new LocalPose(AnyVector(ref random), random.NextQuaternionRotation(), AnyVector(ref random)),
            AimAxis = AnyVector(ref random),
            UpAxis = AnyVector(ref random),
            UpVector = AnyVector(ref random),
            UpMode = (UpMode)random.NextInt(5),
            RollRadians = random.NextFloat(-4f, 4f)
        };

        private static bool Moves(ConstraintKind kind) => kind == ConstraintKind.Position || kind == ConstraintKind.Parent;

        private static bool Turns(ConstraintKind kind) => kind != ConstraintKind.Position && kind != ConstraintKind.Scale;

        // The simulation makes sure that rotations have length 1, which can change the last digit.
        private static void AssertLeftAlone(in LocalPose actual)
        {
            Assert.AreEqual(kPose.Position, actual.Position);
            PoseAssert.Near(kPose.Rotation, actual.Rotation, 2e-7f, "Rotation");
            Assert.AreEqual(kPose.Scale, actual.Scale);
        }

        private static void AssertSame(in LocalPose expected, in LocalPose actual)
        {
            Assert.AreEqual(expected.Position, actual.Position);
            Assert.AreEqual(expected.Rotation, actual.Rotation);
            Assert.AreEqual(expected.Scale, actual.Scale);
        }

        // Only what this kind of constraint changes. The rest has to be the pose of the target.
        private static void AssertAt(ConstraintKind kind, in LocalPose expected, in LocalPose actual, float tolerance = kTolerance)
        {
            bool scales = kind == ConstraintKind.Scale;
            PoseAssert.Near(Moves(kind) ? expected.Position : kPose.Position, actual.Position, Moves(kind) ? tolerance : 0f, "Position");
            PoseAssert.Near(Turns(kind) ? expected.Rotation : kPose.Rotation, actual.Rotation, Turns(kind) ? tolerance : 2e-7f, "Rotation");
            PoseAssert.Near(scales ? expected.Scale : kPose.Scale, actual.Scale, scales ? tolerance : 0f, "Scale");
        }
    }
}
