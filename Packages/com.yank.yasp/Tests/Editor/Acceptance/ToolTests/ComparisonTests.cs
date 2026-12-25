using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance.ToolTests
{
    // Known differences between two motions give known errors.
    public class ComparisonTests
    {
        private const int kIrregular = 0;
        // Degrees that float rotations are off by.
        private const double kRounding = 1e-5;

        [Test]
        public void SameMotionHasNoErrors([Values(30, 60, 90, 144, kIrregular)] int fps)
        {
            CaseErrors errors = Compare(Fake.Case(Fake.Frames(fps), Fake.Settling), null);
            foreach (var error in errors.Values) Assert.AreEqual(0, error.Value, kRounding, error.Key.Name());
            Assert.AreEqual(new[] { Metric.Gain, Metric.Phase, Metric.Penetration, Metric.FpsDifference }, errors.NotApplicable.OrderBy(metric => metric));
            Assert.IsFalse(errors.Grows);
        }

        [Test]
        public void OffsetIsDividedByTheLengthOfTheChain()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Settling);
            CaseErrors errors = Compare(source, Fake.Change(source, (frame, bone, pose) => new RigidTransform(pose.rot, pose.pos + new float3(0, 0, 0.003f))));
            foreach (Metric metric in new[] { Metric.PositionMax, Metric.PositionP95, Metric.PositionRms, Metric.AlignedRms, Metric.RestPosition })
                Assert.AreEqual(0.01, errors[metric].Value, 1e-6, metric.Name());
            Assert.AreEqual(0, errors[Metric.RotationMax].Value, kRounding);
            Assert.AreEqual(0, errors[Metric.TimeShift].Value, 1e-3);
        }

        [Test]
        public void OneWrongFrameOnlyShowsInTheMaximum()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1));
            var comparison = new Comparison(source, Fake.Change(source, (frame, bone, pose) => frame == 200 && bone == 2 ? new RigidTransform(pose.rot, pose.pos + new float3(0, 0, 0.03f)) : pose));
            Assert.AreEqual(0.1, comparison.Errors[Metric.PositionMax].Value, 1e-6);
            Assert.AreEqual(0, comparison.Errors[Metric.PositionP95].Value);
            Assert.AreEqual(0.1 / Math.Sqrt((source.Input.Frames - source.CompareFrom) * 4), comparison.Errors[Metric.PositionRms].Value, 1e-6);
            Assert.AreEqual((200, 2), (comparison.WorstFrame, comparison.WorstBone));
        }

        [Test]
        public void FramesBeforeCompareFromDoNotCount()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1));
            CaseErrors errors = Compare(source, Fake.Change(source, (frame, bone, pose) => frame < source.CompareFrom - 5 ? new RigidTransform(pose.rot, pose.pos + 1) : pose));
            Assert.AreEqual(0, errors[Metric.PositionMax].Value);
            Assert.AreEqual(0, errors[Metric.TimeShift].Value);
        }

        // It moves from one second before the comparison starts until the end.
        [Test]
        public void ACaseMayAlreadyMoveWhenTheComparisonStarts()
        {
            Func<double, double> degrees = Fake.Sine(20, 1, -1);
            MeasuredCase source = Fake.Case(Fake.Frames(60), degrees, category: "constraint");
            Assert.Greater(math.distance(source.Measured[source.CompareFrom, 3].pos, source.Measured[source.CompareFrom - 1, 3].pos), 0.001f);
            CaseErrors errors = Compare(source, Fake.Motion(source.Input, degrees));
            foreach (var error in errors.Values) Assert.AreEqual(0, error.Value, 1e-5, error.Key.ToString());
            errors = Compare(source, Fake.Change(source, (frame, bone, pose) => frame == source.CompareFrom ? source.Measured[frame - 1, bone] : pose));
            Assert.Greater(errors[Metric.PositionMax].Value, 0.001);
        }

        [Test]
        public void FindsADelay([Values(30, 60, 144)] int fps, [Values(-4, -1, -0.4, 0.25, 1, 2.5, 5)] double frames)
        {
            MeasuredCase source = Fake.Case(Fake.Frames(fps), Fake.Sine(20, 1));
            CaseErrors errors = Compare(source, Fake.Motion(source.Input, Fake.Sine(20, 1, frames / fps)));
            Assert.AreEqual(frames, errors[Metric.TimeShift].Value, 0.03);
            // Not 0 for a part of a frame, because straight lines between frames cut the curve.
            Assert.Less(errors[Metric.AlignedRms].Value, 0.2 * errors[Metric.PositionRms].Value);
        }

        [Test]
        public void StillBonesHaveNoTimeShift()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), time => 0);
            source.PositionNoise = 0.00002f;
            CaseErrors errors = Compare(source, null);
            CollectionAssert.IsSubsetOf(new[] { Metric.TimeShift, Metric.AlignedRms, Metric.Period, Metric.Decay }, errors.NotApplicable);
            Assert.AreEqual(0, errors[Metric.RestPosition].Value);
        }

        // The recordings can be without noise, but floats always round.
        [Test]
        public void RoundingErrorsAreNotAMotion()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), time => 0);
            var random = new Unity.Mathematics.Random(1);
            RigidTransform Jitter(RigidTransform pose) => new RigidTransform(pose.rot, pose.pos + random.NextFloat3(-1e-6f, 1e-6f));
            source.Measured = Fake.Change(source, (frame, bone, pose) => Jitter(pose));
            Assert.AreEqual(0, source.PositionNoise);
            CaseErrors errors = Compare(source, Fake.Change(source, (frame, bone, pose) => Jitter(pose)));
            CollectionAssert.IsSubsetOf(new[] { Metric.TimeShift, Metric.AlignedRms, Metric.Period, Metric.Decay }, errors.NotApplicable);
            Assert.IsFalse(errors.Values.Values.Any(value => double.IsNaN(value) || double.IsInfinity(value)));
            Assert.Less(errors[Metric.PositionMax].Value, 1e-4);
        }

        // The small angle is one that Acos can't see in float.
        [TestCase(0, 1, 0, 10, 0, 10)]
        [TestCase(1, 0, 0, 10, 10, 0)]
        [TestCase(0, 0, 1, 10, 10, 0)]
        [TestCase(0, 1, 0, 0.02, 0, 0.02)]
        [TestCase(0, 0, 1, 179, 179, 0)]
        public void SplitsRotationIntoSwingAndTwist(float x, float y, float z, double degrees, double swing, double twist)
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Settling);
            quaternion turn = quaternion.AxisAngle(new float3(x, y, z), (float)math.radians(degrees));
            CaseErrors errors = Compare(source, Fake.Change(source, (frame, bone, pose) => new RigidTransform(math.mul(pose.rot, turn), pose.pos)));
            Assert.AreEqual(degrees, errors[Metric.RotationMax].Value, 1e-3);
            Assert.AreEqual(swing, errors[Metric.SwingMax].Value, 1e-3);
            Assert.AreEqual(twist, errors[Metric.TwistMax].Value, 1e-3);
            Assert.AreEqual(degrees, errors[Metric.RestRotation].Value, 1e-3);
            Assert.AreEqual(0, errors[Metric.PositionMax].Value);
        }

        [Test]
        public void ComparesPeriodAndDecay([Values(30, 60, 144, kIrregular)] int fps)
        {
            MeasuredCase source = Fake.Case(Fake.Frames(fps), Fake.FadingSine(30, 1, 2));
            CaseErrors errors = Compare(source, Fake.Motion(source.Input, Fake.FadingSine(30, 1 / 1.1, 2)));
            Assert.AreEqual(0.1, errors[Metric.Period].Value, 0.005);

            // Half a period is 0.5 s, so each swing is exp(-0.5 / seconds) of the one before.
            errors = Compare(source, Fake.Motion(source.Input, Fake.FadingSine(30, 1, 1)));
            Assert.AreEqual(1 - math.exp(-0.5) / math.exp(-0.25), errors[Metric.Decay].Value, 0.01);
            Assert.Less(errors[Metric.Period].Value, 0.01);
        }

        // The small ones turn around by 1.6 degrees near the peaks of the large one. Only from 2 degrees on they would count.
        [Test]
        public void SmallSwingsInsideLargeOnesHaveNoPeriod()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), time => Fake.Sine(20, 0.5)(time) + Fake.Sine(0.8, 5)(time));
            CaseErrors errors = Compare(source, null);
            Assert.AreEqual(0, errors[Metric.Period]);
            Assert.AreEqual(0, errors[Metric.Decay]);
        }

        [Test]
        public void SwingingInOnlyOneMotionIsCompletelyDifferent()
        {
            MeasuredCase still = Fake.Case(Fake.Frames(60), time => 0), swinging = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1));
            foreach (CaseErrors errors in new[] { Compare(still, swinging.Measured), Compare(swinging, still.Measured) })
            {
                Assert.AreEqual(1, errors[Metric.Period]);
                Assert.AreEqual(1, errors[Metric.Decay]);
            }
        }

        [Test]
        public void ComparesTheAnswerToASineInput([Values(30, 60, 144, kIrregular)] int fps, [Values(0.5, 2)] double frequency)
        {
            float3 Root(double time) => new float3((float)Fake.Sine(0.1, frequency)(time), 0, 0);
            MeasuredCase source = Fake.Case(Fake.Frames(fps), Fake.Sine(5, frequency), Root);
            CaseErrors errors = Compare(source, Fake.Motion(source.Input, Fake.Sine(6, frequency, 15 / 360.0 / frequency)));
            Assert.AreEqual(0.2, errors[Metric.Gain].Value, 0.01);
            Assert.AreEqual(15, errors[Metric.Phase].Value, 0.5);
            // The bones never swing freely and never rest.
            CollectionAssert.IsSubsetOf(new[] { Metric.Period, Metric.Decay, Metric.RestPosition, Metric.RestRotation }, errors.NotApplicable);
        }

        [Test]
        public void ASuddenMoveIsNotASineInput()
        {
            CaseErrors errors = Compare(Fake.Case(Fake.Frames(60), Fake.FadingSine(20, 1, 2), time => time < Fake.Still ? 0 : new float3(0.1f, 0, 0)), null);
            CollectionAssert.IsSubsetOf(new[] { Metric.Gain, Metric.Phase }, errors.NotApplicable);
            Assert.AreEqual(0, errors[Metric.Period]);
        }

        [Test]
        public void OnlySettledBonesHaveARestPose()
        {
            MeasuredCase swinging = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1)), settling = Fake.Case(Fake.Frames(60), Fake.Settling);
            CollectionAssert.IsSubsetOf(new[] { Metric.RestPosition, Metric.RestRotation }, Compare(swinging, settling.Measured).NotApplicable);
            Assert.Greater(Compare(settling, Fake.Motion(settling.Input, time => 5))[Metric.RestPosition].Value, 0.08);
        }

        [Test]
        public void OnlyBendingFartherCountsAsLimitExcess()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Sine(30, 1));
            Assert.AreEqual(3, Compare(source, Fake.Motion(source.Input, Fake.Sine(33, 1)))[Metric.LimitExcess].Value, 0.01);
            Assert.AreEqual(0, Compare(source, Fake.Motion(source.Input, Fake.Sine(27, 1)))[Metric.LimitExcess].Value);
        }

        [Test]
        public void SeesAnErrorThatKeepsGrowing()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1));
            Assert.IsTrue(Compare(source, Fake.Change(source, (frame, bone, pose) => new RigidTransform(pose.rot, pose.pos + 0.0001f * math.max(0, frame - source.CompareFrom)))).Grows);
            Assert.IsFalse(Compare(source, Fake.Change(source, (frame, bone, pose) => new RigidTransform(pose.rot, pose.pos + 0.001f))).Grows);

            // While the input moves, the error can grow with it.
            MeasuredCase moving = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1), time => (float)time);
            Assert.IsFalse(Compare(moving, Fake.Change(moving, (frame, bone, pose) => new RigidTransform(pose.rot, pose.pos + 0.0001f * frame))).Grows);
        }

        [Test]
        public void OnlyErrorsThatChangeWithTheFrameRateAreAnFpsDifference([Values(30, 144, kIrregular)] int fps)
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1)), other = Fake.Case(Fake.Frames(fps), Fake.Sine(20, 1));
            var reference = new Comparison(source, Fake.Motion(source.Input, Fake.Sine(22, 1)));
            var comparison = new Comparison(other, Fake.Motion(other.Input, Fake.Sine(22, 1)));
            comparison.MeasureFpsDifference(reference);
            Assert.Less(comparison.Errors[Metric.FpsDifference].Value, 0.001);
            Assert.Greater(comparison.Errors[Metric.PositionRms].Value, 0.01);

            Trajectory moved = Fake.Motion(other.Input, Fake.Sine(22, 1));
            for (int frame = 0; frame < moved.Frames; frame++)
                for (int bone = 0; bone < moved.Bones; bone++) moved[frame, bone].pos.z += 0.003f;
            comparison = new Comparison(other, moved);
            comparison.MeasureFpsDifference(reference);
            Assert.AreEqual(0.01, comparison.Errors[Metric.FpsDifference].Value, 0.001);
        }

        [Test]
        public void BonesOutsideOfChainsUseTheirScale()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1));
            source.Input.Components = new ComponentData[0];
            source.Input.Nodes[0].Rest = new LocalPose(0, quaternion.identity, new float3(1, -2, 1));
            CaseErrors errors = Compare(source, Fake.Change(source, (frame, bone, pose) => new RigidTransform(pose.rot, pose.pos + new float3(0, 0, 0.003f))));
            Assert.AreEqual(0.0015, errors[Metric.PositionMax].Value, 1e-6);
            CollectionAssert.IsSubsetOf(new[] { Metric.Period, Metric.Gain, Metric.LimitExcess }, errors.NotApplicable);
        }

        [Test]
        public void BranchesUseTheLongestWayToATip()
        {
            CaseInput input = Fake.Case(Fake.Frames(60), time => 0).Input;
            input.Nodes = input.Nodes.Append(new NodeData { Name = "side", Parent = 2, Rest = new LocalPose(new float3(0.5f, 0, 0), quaternion.identity, 1) }).ToArray();
            input.ObservedNodes = new[] { 1, 2, 3, 4, 5 };
            var skeleton = new Skeleton(input);
            Assert.AreEqual(0.6f, skeleton.Chains[0].Length, 1e-6f);
            Assert.AreEqual(4, skeleton.Chains[0].Tip);
            Assert.IsTrue(skeleton.ChainOf.All(chain => chain == 0));
        }

        // The motions agree after the event only, or the other way around.
        [Test]
        public void TheFreeSwingStartsAfterTheLastEvent()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Sine(20, 1));
            int at = source.CompareFrom + 60;
            double change = source.Input.Times()[at];
            Trajectory simulated = Fake.Motion(source.Input, time => Fake.Sine(20, time < change ? 2 : 1)(time));
            Assert.Greater(Compare(source, simulated)[Metric.Period].Value, 0.05);

            source.Input.Events = new[] { new CaseEvent { Frame = at, Kind = CaseEventKind.ComponentEnabled, Component = 0 } };
            CaseErrors errors = Compare(source, simulated);
            Assert.AreEqual(0, errors[Metric.Period].Value, 1e-6);
            Assert.Greater(errors[Metric.PositionRms].Value, 0.05);
        }

        [Test]
        public void ThereIsNoRestPoseRightAfterAnEvent()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Settling);
            source.Input.Events = new[] { new CaseEvent { Frame = source.Input.Frames - 20, Kind = CaseEventKind.NodeActive, Node = 1 } };
            CaseErrors errors = Compare(source, null);
            CollectionAssert.IsSubsetOf(new[] { Metric.RestPosition, Metric.RestRotation, Metric.Period, Metric.Decay }, errors.NotApplicable);
            Assert.IsFalse(errors.Grows);
        }

        [Test]
        public void AnEventStartsTheAnswerToASineAgain()
        {
            float3 Root(double time) => new float3((float)Fake.Sine(0.1, 2)(time), 0, 0);
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Sine(5, 2), Root);
            // Wrong only until 4.5 s, which is in the second half of the sine.
            Trajectory simulated = Fake.Motion(source.Input, time => Fake.Sine(time < 4.5 ? 10 : 5, 2)(time));
            Assert.Greater(Compare(source, simulated)[Metric.Gain].Value, 0.1);
            source.Input.Events = new[] { new CaseEvent { Frame = 4 * 60, Kind = CaseEventKind.Params, Component = 0 } };
            Assert.AreEqual(0, Compare(source, simulated)[Metric.Gain].Value, 1e-6);
        }

        [Test]
        public void LimitsAreComparedBetweenEvents()
        {
            // At most 30 degrees before 4 s and 10 after, but the simulation reaches 15 there.
            MeasuredCase source = Fake.Case(Fake.Frames(60), time => Fake.Sine(time < 4 ? 30 : 10, 1)(time));
            Trajectory simulated = Fake.Motion(source.Input, time => Fake.Sine(time < 4 ? 30 : 15, 1)(time));
            Assert.AreEqual(0, Compare(source, simulated)[Metric.LimitExcess].Value, 0.01);
            source.Input.Events = new[] { new CaseEvent { Frame = 4 * 60, Kind = CaseEventKind.Params, Component = 0 } };
            Assert.AreEqual(5, Compare(source, simulated)[Metric.LimitExcess].Value, 0.01);
        }

        // Node 1 is the root of the chain and 4 its tip. Node 5 hangs on bone 2 without being in the way, node 6 is outside.
        [TestCase(3, 1, "swingMax twistMax period decay limitExcess")]
        [TestCase(4, -1, "swingMax twistMax period decay limitExcess")]
        [TestCase(1, 6, "limitExcess")]
        [TestCase(5, 6, "")]
        [TestCase(5, 4, "swingMax twistMax limitExcess")]
        public void AChangedParentOnlyTurnsOffWhatDependsOnIt(int node, int parent, string notApplicable)
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Settling);
            source.Input.Nodes = source.Input.Nodes
                .Append(new NodeData { Name = "side", Parent = 2, Rest = LocalPose.Identity })
                .Append(new NodeData { Name = "outside", Parent = -1, Rest = LocalPose.Identity }).ToArray();
            source.Input.Events = new[] { Move(source.CompareFrom, node, parent) };
            CaseErrors errors = Compare(source, null);
            Assert.AreEqual(notApplicable, string.Join(" ", errors.NotApplicable.Except(new[] { Metric.Gain, Metric.Phase, Metric.Penetration, Metric.FpsDifference }).OrderBy(metric => metric).Select(metric => metric.Name())));
            foreach (var error in errors.Values) Assert.AreEqual(0, error.Value, kRounding, error.Key.Name());
        }

        [Test]
        public void ABoneThatJoinsOrLeavesAChainUsesItsLength([Values(true, false)] bool joins)
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Settling);
            if (joins) source.Input.Nodes[4].Parent = -1;
            source.Input.Nodes[3].Rest = new LocalPose(new float3(0, -0.2f, 0), quaternion.identity, 1);
            source.Input.Events = new[] { Move(source.CompareFrom + 10, 4, joins ? 3 : -1) };
            var skeleton = new Skeleton(source.Input);
            Assert.AreEqual(joins ? 0.3f : 0.4f, skeleton.Unit[3], 1e-6f);
            Assert.AreEqual(joins ? -1 : 3, skeleton.Parent(4, source.CompareFrom + 9));
            Assert.AreEqual(joins ? 3 : -1, skeleton.Parent(4, source.CompareFrom + 10));
        }

        [Test]
        public void ANodeThatChangedItsParentHasNoKnownPosition()
        {
            MeasuredCase source = Fake.Case(Fake.Frames(60), Fake.Settling);
            source.Input.ObservedNodes = new[] { 2, 3, 4 };
            source.Input.Nodes = source.Input.Nodes.Append(new NodeData { Name = "outside", Parent = -1, Rest = LocalPose.Identity }).ToArray();
            Assert.IsTrue(new Skeleton(source.Input).HasFixedParents(1));
            source.Input.Events = new[] { Move(0, 1, 5) };
            var skeleton = new Skeleton(source.Input);
            Assert.IsFalse(skeleton.HasFixedParents(1));
            Assert.IsTrue(skeleton.HasFixedParents(2));
            // The chain starts at node 1, so its direction isn't known either.
            Assert.IsFalse(skeleton.HasFixedTip(skeleton.Chains[0]));
        }

        private static CaseEvent Move(int frame, int node, int parent) => new CaseEvent { Frame = frame, Kind = CaseEventKind.Parent, Node = node, Parent = parent };

        [Test]
        public void AShortOrFrozenCaseStillHasPositionErrors([Values(1, 8)] int frames, [Values(0f, 0.1f)] float deltaTime)
        {
            CaseErrors errors = Compare(Fake.Case(Enumerable.Repeat(deltaTime, frames).Append(3).ToArray(), time => 0), null);
            Assert.AreEqual(0, errors[Metric.PositionMax]);
            Assert.IsFalse(errors.Values.Values.Any(double.IsNaN));
        }

        private static CaseErrors Compare(MeasuredCase source, Trajectory simulated) => new Comparison(source, simulated ?? source.Measured).Errors;
    }
}
