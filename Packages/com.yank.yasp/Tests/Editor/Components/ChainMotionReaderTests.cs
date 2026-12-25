using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    public class ChainMotionReaderTests
    {
        private static readonly CurvePosition[] kPositions =
        {
            new CurvePosition { Bone = 0f, Joint = 0f, EndOfBone = 0.25f },
            new CurvePosition { Bone = 0.5f, Joint = 0.25f, EndOfBone = 0.5f },
            new CurvePosition { Bone = 1f, Joint = 0.5f, EndOfBone = 1f }
        };

        [Test]
        public void CurvesBecomeANumberForEachJoint()
        {
            ChainSettings settings = ChainSettings.Default;
            settings.ReturnStrength = new CurveValue(0.8f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            settings.Gravity = -0.25f;
            ChainMotion motion = Read(settings);
            Assert.IsFalse(motion.Advanced);
            Assert.IsTrue(motion.BonesAreAnimated);
            AssertNear(new[] { 0.8f, 0.4f, 0f }, motion.Joints.Select(joint => joint.ReturnStrength).ToArray());
            AssertNear(new[] { -0.25f, -0.25f, -0.25f }, motion.Joints.Select(joint => joint.Gravity).ToArray());
        }

        [Test]
        public void CurvesStayInTheRangeOfTheSetting()
        {
            ChainSettings settings = ChainSettings.Default;
            var curve = AnimationCurve.Linear(0f, -4f, 1f, 4f);
            settings.ReturnStrength = new CurveValue(0.5f, curve);
            settings.Gravity = new CurveValue(0.5f, curve);
            settings.StretchLimit = new CurveValue(0.5f, curve);
            JointSettings[] joints = Read(settings).Joints;
            AssertNear(new[] { 0f, 0f, 1f }, joints.Select(joint => joint.ReturnStrength).ToArray());
            AssertNear(new[] { -1f, 0f, 1f }, joints.Select(joint => joint.Gravity).ToArray());
            AssertNear(new[] { 0f, 0f, 2f }, joints.Select(joint => joint.StretchLimit).ToArray());
        }

        // collision.md, C5.
        [Test]
        public void BonesHaveARadiusAtBothEnds()
        {
            ChainSettings settings = ChainSettings.Default;
            settings.Radius = new CurveValue(0.2f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            JointSettings[] joints = Read(settings).Joints;
            AssertNear(new[] { 0.2f, 0.15f, 0.1f }, joints.Select(joint => joint.StartRadius).ToArray());
            AssertNear(new[] { 0.15f, 0.1f, 0f }, joints.Select(joint => joint.EndRadius).ToArray());
        }

        // chain.md, N5, case 101: the root, a branch with one more bone and one with two.
        [Test]
        public void TheLongestBranchCountsForAllOfThem()
        {
            CurvePosition[] positions = CurvePositions.Find(new[] { -1, 0, 1, 0, 3, 4 }, BranchMode.FirstChild);
            AssertNear(new[] { 0f, 0.5f, 0f, 0.5f, 1f, 0f }, positions.Select(position => position.Bone).ToArray());
            AssertNear(new[] { 0f, 1f / 3f, 2f / 3f, 1f / 3f, 2f / 3f, 1f }, positions.Select(position => position.Joint).ToArray());
            AssertNear(new[] { 1f / 3f, 2f / 3f, 0f, 2f / 3f, 1f, 0f }, positions.Select(position => position.EndOfBone).ToArray());
        }

        // chain.md, N1: a joint that stays still because the chain branches there is one step further too.
        [Test]
        public void JointsThatStayStillCountToo()
        {
            CurvePosition[] positions = CurvePositions.Find(new[] { -1, 0, 1, 0, 3, 4 }, BranchMode.Still);
            AssertNear(new[] { 0f, 0.5f, 0f, 0.5f, 1f, 0f }, positions.Select(position => position.Bone).ToArray());
            AssertNear(new[] { 0f, 1f / 3f, 2f / 3f, 1f / 3f, 2f / 3f, 1f }, positions.Select(position => position.Joint).ToArray());
            AssertNear(new[] { 0f, 2f / 3f, 0f, 2f / 3f, 1f, 0f }, positions.Select(position => position.EndOfBone).ToArray());
            AssertNear(new float[3], CurvePositions.Find(new[] { -1, 0, 0 }, BranchMode.Still).Select(position => position.Joint).ToArray());
        }

        // Two bones, and then it branches without any bone after that.
        [Test]
        public void CurvesEndWithTheLastBone()
        {
            CurvePosition[] positions = CurvePositions.Find(new[] { -1, 0, 1, 2, 2 }, BranchMode.Still);
            AssertNear(new[] { 0f, 1f, 0f, 0f, 0f }, positions.Select(position => position.Bone).ToArray());
            AssertNear(new[] { 0f, 0.5f, 1f, 1f, 1f }, positions.Select(position => position.Joint).ToArray());
            AssertNear(new[] { 0.5f, 1f, 0f, 0f, 0f }, positions.Select(position => position.EndOfBone).ToArray());
        }

        [Test]
        public void SteadyModeAndLimitsAreRead()
        {
            ChainSettings settings = ChainSettings.Default;
            Assert.IsFalse(Read(settings).OnlyLocomotion);
            Assert.AreEqual(default(LimitSettings), Read(settings).Joints[0].Limit);
            settings.SteadyMode = SteadyMode.Locomotion;
            Assert.IsTrue(Read(settings).OnlyLocomotion);
        }

        [Test]
        public void EachModeHasItsOwnBounce()
        {
            ChainSettings settings = ChainSettings.Default;
            settings.Sway = 0.2f;
            settings.Inertia = 0.7f;
            Assert.AreEqual(0.2f, Read(settings).Joints[0].Bounce);
            settings.MotionMode = MotionMode.Advanced;
            ChainMotion motion = Read(settings);
            Assert.IsTrue(motion.Advanced);
            Assert.AreEqual(0.7f, motion.Joints[0].Bounce);
        }

        // Without curves only the first joint is read, so each of the settings has to say that it has one.
        [Test]
        public void EverySettingCanDifferAlongTheChain()
        {
            PropertyInfo[] settings = typeof(ChainSettings).GetProperties().Where(property => property.PropertyType == typeof(CurveValue)).ToArray();
            Assert.AreEqual(17, settings.Length);
            foreach (PropertyInfo setting in settings)
            {
                object changed = new ChainSettings { MotionMode = setting.Name == nameof(ChainSettings.Sway) ? MotionMode.Simple : MotionMode.Advanced, LimitMode = LimitMode.Polar };
                setting.SetValue(changed, new CurveValue(0.5f, AnimationCurve.Linear(0f, 0f, 1f, 1f)));
                JointSettings[] joints = Read((ChainSettings)changed).Joints;
                Assert.AreNotEqual(joints[0], joints[1], setting.Name);
                Assert.AreNotEqual(joints[1], joints[2], setting.Name);
            }
        }

        // Full from the start. A curve can't take it out of 0 to 1.
        [Test]
        public void WindIsRead()
        {
            ChainSettings settings = ChainSettings.Default;
            Assert.AreEqual(1f, Read(settings).Joints[0].Wind);
            settings.Wind = new CurveValue(0.6f, AnimationCurve.Linear(0f, 0f, 1f, 2f));
            JointSettings[] joints = Read(settings).Joints;
            Assert.AreEqual(0f, joints[0].Wind);
            Assert.AreEqual(0.6f, joints[1].Wind, 1e-6f);
            Assert.AreEqual(1f, joints[2].Wind);
        }

        [Test]
        public void GrabFollowIsBetween0And1()
        {
            ChainSettings settings = ChainSettings.Default;
            Assert.AreEqual(0.5f, Read(settings).GrabFollow);
            settings.GrabFollow = 0.8f;
            Assert.AreEqual(0.8f, Read(settings).GrabFollow);
            settings.GrabFollow = 3f;
            Assert.AreEqual(1f, Read(settings).GrabFollow);

            // Other tools can write anything.
            object written = settings;
            typeof(ChainSettings).GetField("grabFollow", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(written, -2f);
            Assert.AreEqual(0f, Read((ChainSettings)written).GrabFollow);
        }

        [Test]
        public void ReadingAgainKeepsTheArray()
        {
            ChainMotion motion = Read(ChainSettings.Default);
            JointSettings[] joints = motion.Joints;
            ChainSettings settings = ChainSettings.Default;
            settings.ReturnStrength = 0.9f;
            ChainMotionReader.Read(settings, false, kPositions, motion);
            Assert.AreSame(joints, motion.Joints);
            Assert.AreEqual(0.9f, joints[2].ReturnStrength);
            Assert.IsFalse(motion.BonesAreAnimated);
        }

        private static ChainMotion Read(in ChainSettings settings)
        {
            var motion = new ChainMotion();
            ChainMotionReader.Read(settings, true, kPositions, motion);
            return motion;
        }

        private static void AssertNear(float[] expected, float[] actual)
        {
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], actual[i], 1e-6f, $"Joint {i}");
        }
    }
}
