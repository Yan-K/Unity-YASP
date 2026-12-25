using System;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;
using static YanK.Yasp.Editor.Tests.ConstraintRig;

namespace YanK.Yasp.Editor.Tests
{
    // ConstraintOptions.TargetIsAnimated. It was designed here, so there is nothing in constraints.md about it.
    public class AnimatedTargetTests
    {
        private static readonly ConstraintKind[] kKinds = (ConstraintKind[])Enum.GetValues(typeof(ConstraintKind));

        private static readonly LocalPose kRest = new LocalPose(new float3(-1f, 3f, 2f), Degrees(-30f, 10f, 60f), new float3(3f, 1f, 0.2f));
        private static readonly LocalPose kSource = new LocalPose(new float3(1f, 2f, -1f), Degrees(70f, -20f, 15f), new float3(1.5f, 0.5f, 2f));

        public enum Nothing
        {
            EmptyPlaces,
            EmptyList,
            NoWeights,
            NoDirection
        }

        [Test]
        public void GoesFromTheAnimationToTheSources(
            [ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0f, 0.01f, 0.4f, 1f, 1.5f, -0.5f)] float weight, [Values] bool inLocalSpace)
        {
            using ConstraintRig rig = NewRig(kind, weight), full = NewRig(kind, weight < 0f ? -1e-6f : 1f);
            if (inLocalSpace) rig.Constraint.Settings.Options |= ConstraintOptions.LocalSpace;
            if (inLocalSpace) full.Constraint.Settings.Options |= ConstraintOptions.LocalSpace;
            full.Constraint.Settings.Options &= ~ConstraintOptions.TargetIsAnimated;
            for (int frame = 0; frame < 10; frame++)
            {
                LocalPose animated = Animated(frame);
                foreach (ConstraintRig each in new[] { rig, full }) each.Scene.SetInputLocal(Target, animated);
                LocalPose followed = full.Run().Local;
                LocalPose local = rig.Run().Local;
                if (weight == 0f) AssertStaysInTheAnimation(rig);
                else if (weight == 1f) AssertSame(followed, local);
                else if (weight > 0f) AssertNear(Blend(kind, animated, followed, weight), local, 1e-5f, $"Frame {frame}");
                else
                {
                    // Aim constraints turn their back to the sources then, and the untouched rig only has the way there.
                    if (kind == ConstraintKind.Aim || kind == ConstraintKind.LookAt) continue;
                    full.Scene.Block.SetConstraintWeight(0, 1f);
                    AssertNear(Blend(kind, animated, full.Run().Local, weight), local, 1e-5f, $"Frame {frame}");
                    full.Scene.Block.SetConstraintWeight(0, -1e-6f);
                }
            }
        }

        // It makes no difference whether an animation that stands still writes its pose again, so its own result is never blended again.
        [Test]
        public void NothingAddsUpWithoutANewAnimation(
            [ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0f, 0.2f)] float smoothing, [Values(0, 3, 7)] int axes)
        {
            using ConstraintRig once = NewRig(kind, 0.4f, smoothing), always = NewRig(kind, 0.4f, smoothing);
            foreach (ConstraintRig rig in new[] { once, always }) SetAxes(rig, (AxisFlags)axes);
            for (int frame = 0; frame < 60; frame++)
            {
                if (frame == 0 || frame == 30) once.Scene.SetInputLocal(Target, Animated(frame));
                always.Scene.SetInputLocal(Target, Animated(frame < 30 ? 0 : 30));
                AssertSame(always.Run().Local, once.Run().Local);
            }
        }

        [Test]
        public void StaysInTheAnimationWithoutAnythingToFollow(
            [ValueSource(nameof(kKinds))] ConstraintKind kind, [Values] Nothing nothing, [Values(0f, 0.2f)] float smoothing)
        {
            bool aims = kind == ConstraintKind.Aim || kind == ConstraintKind.LookAt;
            if (nothing == Nothing.NoDirection && !aims) return;
            using ConstraintRig rig = NewRig(kind, 1f, smoothing);
            if (nothing == Nothing.EmptyPlaces || nothing == Nothing.EmptyList) rig.Constraint.Sources.Clear();
            rig.Constraint.HasEmptySources = nothing == Nothing.EmptyPlaces;
            if (nothing == Nothing.NoWeights) rig.WithSourceWeights(0f);
            if (nothing == Nothing.NoDirection) rig.Constraint.Settings.Options |= ConstraintOptions.LocalSpace;
            for (int frame = 0; frame < 10; frame++)
            {
                LocalPose animated = Animated(frame < 5 ? frame : 4);
                if (frame < 5) rig.Scene.SetInputLocal(Target, animated);
                if (nothing == Nothing.NoDirection) rig.Scene.SetInputLocal(FirstSource, animated);
                AssertStaysInTheAnimation(rig.Run());
            }
        }

        // Such as a source that is destroyed or whose weight is animated. The way back to the animation isn't smoothed, the way to the
        // sources is.
        [Test]
        public void SourcesThatComeAndGo([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig rig = NewRig(kind, 1f, 0.2f), fresh = NewRig(kind, 1f, 0.2f);
            for (int frame = 0; frame < 10; frame++) rig.Run();
            Assert.Greater(Distance(Animated(0), rig.Local), 0.01f);
            rig.Scene.Block.SetSourceWeight(0, 0, 0f);
            for (int frame = 0; frame < 3; frame++) AssertStaysInTheAnimation(rig.Run());
            rig.Scene.Block.SetSourceWeight(0, 0, 1f);
            for (int frame = 0; frame < 10; frame++) AssertSame(fresh.Run().Local, rig.Run().Local);
        }

        // Neither the animation nor the weight comes later because of it. What follows the sources goes on also without any weight.
        [Test]
        public void OnlyTheWayToTheSourcesIsSmoothed([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig rig = NewRig(kind, 0f, 0.2f), full = NewRig(kind, 1f, 0.2f);
            for (int frame = 0; frame < 60; frame++)
            {
                float weight = frame < 20 ? 0f : frame < 40 ? 0.05f * (frame - 20) : 1f;
                LocalPose animated = Animated(frame);
                var source = new LocalPose(kSource.Position + 0.1f * frame, math.mul(kSource.Rotation, Degrees(0f, 4f * frame, 0f)), kSource.Scale * (1f + 0.05f * frame));
                foreach (ConstraintRig each in new[] { rig, full })
                {
                    each.Scene.SetInputLocal(Target, animated);
                    each.Scene.SetInputLocal(FirstSource, source);
                }
                rig.Scene.Block.SetConstraintWeight(0, weight);
                LocalPose followed = full.Run().Local;
                LocalPose local = rig.Run().Local;
                if (weight == 0f) AssertStaysInTheAnimation(rig);
                else AssertNear(Blend(kind, animated, followed, weight), local, 1e-5f, $"Frame {frame}");
            }
        }

        [Test]
        public void SmoothingTakesAsLongAsItSays()
        {
            using ConstraintRig rig = NewRig(ConstraintKind.Position, 0.5f, 0.25f);
            rig.WithParent(LocalPose.Identity).Scene.SetInputLocal(Target, At(0f, 0f, 0f));
            rig.Scene.SetInputLocal(FirstSource, At(1f, 0f, 0f));
            for (int frame = 1; frame <= 30; frame++)
            {
                // The animation moves, and only its own part of that can be seen.
                rig.Scene.SetInputLocal(Target, At(0f, frame, 0f));
                float3 position = rig.Run(0.02f).Local.Position;
                Assert.AreEqual(0.5f * (1f - math.exp(-0.02f * frame / 0.25f)), position.x, 1e-5f);
            }
        }

        // The same as without TargetIsAnimated: from where the target is, so that nothing jumps with all of the weight.
        [Test]
        public void WhereSmoothingStarts(
            [ValueSource(nameof(kKinds))] ConstraintKind kind, [Values("Hold", "Off", "Parent", "Option", "Smoothing")] string change)
        {
            using ConstraintRig rig = NewRig(kind, 1f, change == "Smoothing" ? 0f : 0.5f);
            ConstraintSettings settings = rig.Constraint.Settings;
            if (change == "Option") settings.Options = ConstraintOptions.None;
            rig.Change(settings);
            for (int frame = 0; frame < 20; frame++) rig.Run();
            LocalPose last = rig.Local;
            rig.Scene.SetInputLocal(FirstSource, kRest);
            SimBlock block = rig.Scene.Block;
            switch (change)
            {
                case "Hold":
                    settings.Options |= ConstraintOptions.HoldInWorld;
                    rig.Change(settings);
                    for (int frame = 0; frame < 5; frame++) rig.Run();
                    settings.Options &= ~ConstraintOptions.HoldInWorld;
                    break;
                case "Off":
                    block.SetConstraintActive(0, false);
                    rig.Run();
                    block.StartConstraint(0, last = Animated(7));
                    break;
                case "Parent":
                    block.SetConstraintPose(0, last = Animated(7));
                    break;
                case "Option":
                    settings.Options = ConstraintOptions.TargetIsAnimated;
                    break;
                case "Smoothing":
                    settings.SmoothingSeconds = 0.5f;
                    break;
            }
            rig.Change(settings);
            LocalPose next = rig.Run(1e-4f).Local;
            AssertNear(last, next, 2e-3f, "At once");
            rig.Run(100f);
            rig.Change(settings);
            using ConstraintRig expected = NewRig(kind, 1f);
            expected.Scene.SetInputLocal(FirstSource, kRest);
            expected.Scene.SetInputLocal(Target, last);
            AssertNear(expected.Run().Local, rig.Local, 1e-5f, "Later");
        }

        // C16 doesn't change. The axes that aren't selected follow the animation.
        [Test]
        public void HoldingIgnoresTheWeight([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0f, 0.4f, 1f)] float weight, [Values(1, 7)] int axes)
        {
            // Not scaled unevenly, as ConstraintRules.ToWorldScale isn't exactly the world scale then.
            LocalPose ParentAt(int frame) => new LocalPose(new float3(0.1f * frame, 1f, 0f), Degrees(5f * frame, 10f, 3f * frame), 1f + 0.1f * frame);

            using ConstraintRig rig = NewRig(kind, weight, 0.2f);
            SetAxes(rig, (AxisFlags)axes);
            rig.Scene.SetInputLocal(Parent, ParentAt(0));
            LocalPose last = rig.Run().Local;
            WorldPose held = WorldPose.Identity.Child(ParentAt(1)).Child(last);
            ConstraintSettings settings = rig.Constraint.Settings;
            settings.Options |= ConstraintOptions.HoldInWorld;
            rig.Change(settings);
            for (int frame = 1; frame < 8; frame++)
            {
                LocalPose animated = Animated(frame);
                rig.Scene.SetInputLocal(Parent, ParentAt(frame));
                rig.Scene.SetInputLocal(Target, animated);
                rig.Run();
                if (axes == 7)
                {
                    if (Moves(kind)) PoseAssert.Near(held.Position, rig.World.Position, 1e-5f, $"Position in frame {frame}");
                    if (Turns(kind)) PoseAssert.Near(held.Rotation, rig.World.Rotation, 1e-5f, $"Rotation in frame {frame}");
                    if (kind == ConstraintKind.Scale) PoseAssert.Near(held.LossyScale, rig.World.LossyScale, 1e-5f, $"Scale in frame {frame}");
                }
                else AssertOtherAxes(animated, rig.Local, (AxisFlags)axes);
            }
        }

        [Test]
        public void WithAllOfTheWeightNothingJumpsWhenReleased([ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0f, 0.3f)] float smoothing)
        {
            using ConstraintRig rig = NewRig(kind, 1f, smoothing);
            ConstraintSettings settings = rig.Constraint.Settings;
            settings.Options |= ConstraintOptions.RebakeOnRelease;
            rig.Run();
            settings.Options |= ConstraintOptions.HoldInWorld;
            rig.Change(settings);
            rig.Scene.SetInputLocal(Parent, new LocalPose(1f, Degrees(20f, 30f, 0f), 1.5f));
            LocalPose held = rig.Run().Local;
            settings.Options &= ~ConstraintOptions.HoldInWorld;
            rig.Change(settings);
            for (int frame = 1; frame < 5; frame++)
            {
                // Only what it controls. An aim constraint would turn if its target went somewhere else.
                rig.Scene.SetInputLocal(Target, Animated(0).With(Animated(frame), PartsOf(kind)));
                AssertNear(held, rig.Run().Local, 1e-5f, $"Frame {frame}");
            }
        }

        [Test]
        public void OtherAxesKeepTheAnimation(
            [ValueSource(nameof(kKinds))] ConstraintKind kind, [Values(0, 1, 2, 4, 5)] int axes, [Values(0.4f, 1f)] float weight, [Values(0f, 0.2f)] float smoothing)
        {
            using ConstraintRig rig = NewRig(kind, weight, smoothing);
            SetAxes(rig, (AxisFlags)axes);
            for (int frame = 0; frame < 20; frame++)
            {
                LocalPose animated = Animated(math.min(frame, 10));
                if (frame <= 10) rig.Scene.SetInputLocal(Target, animated);
                AssertOtherAxes(animated, rig.Run().Local, (AxisFlags)axes);
                if (axes == 0) AssertNear(animated, rig.Local, 2e-7f, $"Frame {frame}");
            }
        }

        // The first one blends with the animation, and the second one with the result of the first. Also in frames without a new animation,
        // nothing of the last result is left.
        [Test]
        public void SeveralOnOneTarget([Values(0f, 0.3f, 1f)] float first, [Values(0f, 0.6f, 1f)] float second, [Values(0f, 0.2f)] float smoothing)
        {
            using ConstraintRig rig = TwoOnOneTarget(first, second, smoothing);
            float3 a = Animated(0).Position, b = a;
            for (int frame = 0; frame < 30; frame++)
            {
                LocalPose animated = Animated(frame / 10);
                if (frame % 10 == 0) rig.Scene.SetInputLocal(Target, animated);
                float part = smoothing > 0f ? 1f - math.exp(-Frame / smoothing) : 1f;
                a = math.lerp(a, kSource.Position, part);
                float3 expected = math.lerp(animated.Position, a, first);

                // It goes on from where the first one puts the target in the first frame.
                b = math.lerp(frame == 0 ? expected : b, kRest.Position, part);
                expected = math.lerp(expected, b, second);
                PoseAssert.Near(expected, rig.Run().Local.Position, 1e-5f, $"Frame {frame}");
            }
        }

        // One without the option still goes to its rest pose, wherever the other one is.
        [Test]
        public void OnlyOneOfTwoHasTheOption([Values] bool onlyTheFirst)
        {
            using ConstraintRig rig = TwoOnOneTarget(0.3f, 0.6f, 0f);
            (onlyTheFirst ? rig.Description.Constraints[1] : rig.Constraint).Settings.Options = ConstraintOptions.None;
            (onlyTheFirst ? rig.Description.Constraints[1] : rig.Constraint).Settings.Rest = At(5f, 6f, 7f);
            float3 rest = new float3(5f, 6f, 7f);
            for (int frame = 0; frame < 10; frame++)
            {
                LocalPose animated = Animated(frame < 5 ? frame : 4);
                if (frame < 5) rig.Scene.SetInputLocal(Target, animated);
                float3 before = math.lerp(rest, kSource.Position, 0.3f);
                float3 expected = math.lerp(onlyTheFirst ? rest : before, kRest.Position, 0.6f);
                PoseAssert.Near(expected, rig.Run().Local.Position, 1e-5f, $"Frame {frame}");
            }
        }

        // The first one only has one axis. It must not pass on what the second one did in the last frame.
        [Test]
        public void AnotherConstraintAboveDoesNotAddAnything()
        {
            using ConstraintRig rig = TwoOnOneTarget(1f, 0.5f, 0f);
            rig.Constraint.Settings.Options = ConstraintOptions.None;
            rig.Constraint.Settings.PositionAxes = AxisFlags.X;
            float3 start = Animated(0).Position;
            start.x = kSource.Position.x;
            for (int frame = 0; frame < 10; frame++)
                PoseAssert.Near(math.lerp(start, kRest.Position, 0.5f), rig.Run().Local.Position, 1e-5f, $"Frame {frame}");
        }

        // Another one on the same target still runs. What it doesn't control stays where the first one left it, as without the option.
        [Test]
        public void OneOfTwoIsSwitchedOff()
        {
            using ConstraintRig rig = TwoOnOneTarget(1f, 1f, 0f);
            rig.Description.Constraints[1].Settings.Options = ConstraintOptions.None;
            rig.Description.Constraints[1].Settings.PositionAxes = AxisFlags.X;
            rig.Run().Scene.Block.SetConstraintActive(0, false);
            for (int frame = 0; frame < 3; frame++)
                PoseAssert.Near(new float3(kRest.Position.x, kSource.Position.yz), rig.Run().Local.Position, 1e-6f, $"Frame {frame}");
        }

        [Test]
        public void SwitchedWhileItRuns([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig rig = NewRig(kind, 0.4f), animated = NewRig(kind, 0.4f), rest = NewRig(kind, 0.4f);
            ConstraintSettings on = rig.Constraint.Settings, off = on;
            off.Options = ConstraintOptions.None;
            rest.Change(off);
            for (int frame = 0; frame < 12; frame++)
            {
                rig.Change(frame / 3 % 2 == 0 ? on : off);
                LocalPose expected = animated.Run().Local;
                LocalPose other = rest.Run().Local;
                AssertSame(frame / 3 % 2 == 0 ? expected : other, rig.Run().Local);
                Assert.Greater(Distance(expected, other), 0.1f);
            }
        }

        // While it is off, the target has whatever is written to it. The animated pose is the one from outside all the time.
        [Test]
        public void SwitchedOffAndOn([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig rig = NewRig(kind, 0.4f);
            LocalPose blended = rig.Run().Local;
            for (int round = 0; round < 5; round++)
            {
                rig.Scene.Block.SetConstraintActive(0, false);
                AssertStaysInTheAnimation(rig.Run());
                rig.Scene.Block.SetConstraintActive(0, true);
                AssertSame(blended, rig.Run().Local);
            }
        }

        // For the driver, when something is added to the character.
        [Test]
        public void ItGoesOnInAnotherBlock([ValueSource(nameof(kKinds))] ConstraintKind kind)
        {
            using ConstraintRig old = NewRig(kind, 0.4f, 0.3f), continued = NewRig(kind, 0.4f, 0.3f);
            for (int frame = 0; frame < 10; frame++) old.Run();
            continued.Scene.Block.ContinueFrom(old.Scene.Block, new[] { 0, 1, 2 });
            continued.Scene.Block.ContinueConstraint(0, old.Scene.Block, 0);
            for (int frame = 0; frame < 10; frame++)
            {
                foreach (ConstraintRig rig in new[] { old, continued }) rig.Scene.SetInputLocal(Target, Animated(frame));
                AssertSame(old.Run().Local, continued.Run().Local);
            }
        }

        // With TargetIsAnimated, each of them sees the animated pose of the other one and not its last result. So their offsets don't add up.
        [Test]
        public void TwoThatFollowEachOtherStayInPlace()
        {
            var description = new SimDescription();
            for (int i = 0; i < 2; i++)
            {
                description.Nodes.Add(new NodeDescription { Rest = At(i, 0f, 0f) });
                var constraint = new ConstraintDescription { Kind = ConstraintKind.Position, Target = i, Order = i };
                constraint.Settings.Offset = At(0f, 1f, 0f);
                constraint.Settings.Options = ConstraintOptions.TargetIsAnimated;
                constraint.Sources.Add(new SourceDescription(1 - i));
                description.Constraints.Add(constraint);
            }
            using var scene = new SimScene(description);
            Assert.AreEqual(1, scene.Block.Loops.Count);
            for (int frame = 0; frame < 5; frame++)
            {
                scene.Advance(Frame);
                PoseAssert.Near(new float3(1f, 1f, 0f), scene.GetOutputLocal(0).Position, 1e-6f, $"First, frame {frame}");
                PoseAssert.Near(new float3(1f, 2f, 0f), scene.GetOutputLocal(1).Position, 1e-6f, $"Second, frame {frame}");
            }
        }

        // Far too large for a number. It must not stay broken after that.
        [Test]
        public void OneBrokenFrameIsForgotten([Values(0f, 0.2f)] float smoothing)
        {
            using ConstraintRig rig = NewRig(ConstraintKind.Position, 0.5f, smoothing);
            rig.Run();
            rig.Scene.SetInputLocal(FirstSource, At(3e38f, 3e38f, 3e38f));
            rig.Scene.SetInputLocal(Parent, new LocalPose(0f, quaternion.identity, 1e-3f));
            AssertStaysInTheAnimation(rig.Run());
            Assert.AreEqual(SimErrors.InvalidResult, rig.Errors & SimErrors.InvalidResult);
            rig.Scene.SetInputLocal(FirstSource, kSource);
            rig.Scene.SetInputLocal(Parent, LocalPose.Identity);
            for (int frame = 0; frame < 400; frame++) rig.Run();
            PoseAssert.Near(math.lerp(Animated(0).Position, kSource.Position, 0.5f), rig.Local.Position, 1e-5f, "Position");
            Assert.AreEqual(SimErrors.None, rig.Errors);
        }

        // Moves and turns a little in every frame.
        private static LocalPose Animated(int frame) => new LocalPose(
            new float3(0.5f, -0.2f, 0.3f) + 0.05f * frame, Degrees(20f + 3f * frame, 40f, -10f + 2f * frame), new float3(1f, 2f, 0.5f) * (1f + 0.1f * frame));

        // The target starts in its animated pose of frame 0, below a parent that is somewhere else. The rest pose is yet another one.
        private static ConstraintRig NewRig(ConstraintKind kind, float weight, float smoothing = 0f)
        {
            ConstraintRig rig = new ConstraintRig(kind, kSource).WithParent(new LocalPose(new float3(0.1f, 1f, 0f), Degrees(5f, 10f, 3f), 1.1f));
            rig.Constraint.Weight = weight;
            rig.Constraint.Settings.SmoothingSeconds = smoothing;
            rig.Constraint.Settings.Options = ConstraintOptions.TargetIsAnimated;
            rig.Constraint.Settings.Rest = kRest;
            return rig.WithTarget(Animated(0));
        }

        // Of the positions. The second one runs last, and goes to that of kRest.
        private static ConstraintRig TwoOnOneTarget(float first, float second, float smoothing)
        {
            ConstraintRig rig = new ConstraintRig(ConstraintKind.Position, kSource, kRest).WithTarget(Animated(0)).WithWeight(first);
            rig.Constraint.Sources.RemoveAt(1);
            var other = new ConstraintDescription { Kind = ConstraintKind.Position, Target = Target, Order = 1, Weight = second };
            other.Sources.Add(new SourceDescription(FirstSource + 1));
            rig.Description.Constraints.Add(other);
            rig.Constraint.Settings.SmoothingSeconds = other.Settings.SmoothingSeconds = smoothing;
            rig.Constraint.Settings.Options = other.Settings.Options = ConstraintOptions.TargetIsAnimated;
            return rig;
        }

        private static void SetAxes(ConstraintRig rig, AxisFlags axes) =>
            rig.Constraint.Settings.PositionAxes = rig.Constraint.Settings.RotationAxes = rig.Constraint.Settings.ScaleAxes = axes;

        private static bool Moves(ConstraintKind kind) => kind == ConstraintKind.Position || kind == ConstraintKind.Parent;

        private static bool Turns(ConstraintKind kind) => kind != ConstraintKind.Position && kind != ConstraintKind.Scale;

        private static PoseParts PartsOf(ConstraintKind kind) => new ConstraintRecord { Kind = kind }.Parts;

        private static LocalPose Blend(ConstraintKind kind, LocalPose animated, LocalPose followed, float weight) => animated.With(new LocalPose(
            animated.Position + weight * (followed.Position - animated.Position),
            weight > 0f && weight < 1f
                ? math.nlerp(animated.Rotation, followed.Rotation, weight)
                : ConstraintMath.Slerp(animated.Rotation, followed.Rotation, weight),
            animated.Scale + weight * (followed.Scale - animated.Scale)), PartsOf(kind));

        private static float Distance(LocalPose a, LocalPose b) =>
            math.distance(a.Position, b.Position) + math.distance(a.Rotation.value, b.Rotation.value) + math.distance(a.Scale, b.Scale);

        private static void AssertOtherAxes(LocalPose animated, LocalPose actual, AxisFlags axes)
        {
            float3 angles = ConstraintMath.ToEuler(animated.Rotation), actualAngles = ConstraintMath.ToEuler(actual.Rotation);
            for (int i = 0; i < 3; i++)
            {
                if (((int)axes & 1 << i) != 0) continue;
                Assert.AreEqual(animated.Position[i], actual.Position[i]);
                Assert.AreEqual(angles[i], actualAngles[i], 1e-5f);
                Assert.AreEqual(animated.Scale[i], actual.Scale[i]);
            }
        }

        private static void AssertNear(LocalPose expected, LocalPose actual, float tolerance, string when)
        {
            PoseAssert.Near(expected.Position, actual.Position, tolerance, when + ", position");
            PoseAssert.Near(expected.Rotation, actual.Rotation, tolerance, when + ", rotation");
            PoseAssert.Near(expected.Scale, actual.Scale, tolerance, when + ", scale");
        }

        // Every bit. The simulation normalizes every rotation that it gets, which can change the last one.
        private static void AssertStaysInTheAnimation(ConstraintRig rig) =>
            AssertSame(rig.Scene.Block.Data.InputLocal[rig.Scene.Block.NodeIndex(Target)], rig.Local);

        private static void AssertSame(LocalPose expected, LocalPose actual)
        {
            Assert.AreEqual(expected.Position, actual.Position);
            Assert.AreEqual(expected.Rotation, actual.Rotation);
            Assert.AreEqual(expected.Scale, actual.Scale);
        }
    }
}
