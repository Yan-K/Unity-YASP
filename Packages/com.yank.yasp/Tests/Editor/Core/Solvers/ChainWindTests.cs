using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // Wind takes the bones a part of the way toward where it blows, like gravity. Unless something else is said, four bones of 0.1 m go along X
    // from zero, and the wind blows along Z.
    public class ChainWindTests
    {
        private const float kStep = ChainScene.kStep;
        private const int kTip = 5;

        private static readonly JointSettings kBlown = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.5f, Gravity = 0.3f, Wind = 1f };

        private static ChainWind Wind(float strength, float turbulence = 0f, float gustSpeed = 1f) =>
            new ChainWind { Direction = new float3(0f, 0f, 2f), Strength = strength, Turbulence = turbulence, GustSpeed = gustSpeed };

        private static ChainScene NewScene(JointSettings settings, in ChainWind wind, bool advanced = false)
        {
            var scene = new ChainScene(ChainScene.Line(4, settings, advanced));
            scene.Scene.SetWind(0, wind);
            return scene;
        }

        private static float3[] Directions(ChainScene scene) => Enumerable.Range(0, 4).Select(bone => math.normalize(scene.Bone(bone))).ToArray();

        private static float3[] Places(ChainScene scene) => Enumerable.Range(0, kTip + 1).Select(scene.Position).ToArray();

        private static float LargestMove(float3[] from, float3[] to) => from.Zip(to, (a, b) => math.distance(a, b)).Max();

        private static float Degrees(float3 a, float3 b) => math.degrees(math.acos(math.clamp(math.dot(math.normalize(a), math.normalize(b)), -1f, 1f)));

        // Whatever Return and Bounce are, and also against gravity. More than 1 is the same as 1.
        [Test]
        public void TheStrongestWindTakesTheBonesAlongIt([Values(0.05f, 0.3f, 0.9f)] float returnStrength, [Values] bool advanced)
        {
            JointSettings settings = kBlown;
            settings.ReturnStrength = returnStrength;
            settings.Bounce = 0.95f;
            settings.Stiffness = 0.2f;
            settings.Gravity = 0.8f;
            using ChainScene scene = NewScene(settings, Wind(1f), advanced);
            using ChainScene stronger = NewScene(settings, Wind(3f), advanced);
            for (int i = 0; i < 1800; i++)
            {
                scene.Frame(kStep, LocalPose.Identity);
                stronger.Frame(kStep, LocalPose.Identity);
                Assert.IsTrue(scene.IsFinite, $"Frame {i}");
                for (int bone = 0; bone < 4; bone++) Assert.AreEqual(0.1f, math.length(scene.Bone(bone)), 1e-5f, $"Bone {bone} in frame {i}");
            }
            foreach (float3 direction in Directions(scene)) Assert.Less(Degrees(new float3(0f, 0f, 1f), direction), 1f);
            CollectionAssert.AreEqual(Places(scene), Places(stronger));
        }

        // Like gravity it moves where the bones go, and not how fast they go there.
        [Test]
        public void HowFarDoesNotDependOnReturn([Values] bool advanced)
        {
            float3[] Run(float returnStrength)
            {
                JointSettings settings = kBlown;
                settings.ReturnStrength = returnStrength;
                using ChainScene scene = NewScene(settings, Wind(0.5f), advanced);
                scene.Frames(1800, kStep, LocalPose.Identity);
                return Directions(scene);
            }
            float3[] slow = Run(0.1f), fast = Run(0.6f);
            for (int bone = 0; bone < 4; bone++) Assert.Less(Degrees(slow[bone], fast[bone]), 0.2f, $"Bone {bone}");
            Assert.Greater(Degrees(math.right(), slow[0]), 30f, "Blown");
        }

        // Also when the bones are posed: then they go back to the pose.
        [Test]
        public void WhenTheWindStopsTheBonesGoBack([Values] bool posed)
        {
            ChainScene Run(bool blows)
            {
                ChainScene scene = NewScene(kBlown, Wind(blows ? 0.7f : 0f, 0.8f, 1.5f));
                if (posed) for (int node = 1; node < kTip; node++) scene.Scene.SetPose(0, node, quaternion.RotateZ(0.3f));
                scene.Frames(180, kStep, LocalPose.Identity);
                scene.Scene.SetWind(0, Wind(0f, 0.8f, 1.5f));
                scene.Frames(900, kStep, LocalPose.Identity);
                return scene;
            }
            using ChainScene blown = Run(true);
            using ChainScene still = Run(false);
            Assert.Less(LargestMove(Places(still), Places(blown)), 1e-3f);
        }

        // The more turbulence, the more the bones go back and forth.
        [Test]
        public void GustsComeAndGo()
        {
            float Range(float turbulence)
            {
                using ChainScene scene = NewScene(kBlown, Wind(0.6f, turbulence, 0.8f));
                scene.Frames(300, kStep, LocalPose.Identity);
                float least = float.PositiveInfinity, most = float.NegativeInfinity;
                for (int i = 0; i < 600; i++)
                {
                    scene.Frame(kStep, LocalPose.Identity);
                    float angle = Degrees(math.right(), scene.Bone(3));
                    least = math.min(least, angle);
                    most = math.max(most, angle);
                }
                return most - least;
            }
            float none = Range(0f), some = Range(0.3f), all = Range(1f);
            Assert.Less(none, 0.01f);
            Assert.Greater(some, 3f);
            Assert.Greater(all, 2f * some);
        }

        // A fixed function of the time and the place, so the same frames come to the same bits. The time is part of the state.
        [Test]
        public void GustsAreTheSameEveryTime()
        {
            using ChainScene scene = NewScene(kBlown, Wind(0.6f, 1f, 1.3f));
            using ChainScene other = NewScene(kBlown, Wind(0.6f, 1f, 1.3f));
            scene.Frames(200, kStep, LocalPose.Identity);
            other.Frames(200, kStep, LocalPose.Identity);
            CollectionAssert.AreEqual(Places(scene), Places(other));

            var state = new SimState();
            scene.Scene.Save(state);
            scene.Frames(200, kStep, LocalPose.Identity);
            using ChainScene restored = NewScene(kBlown, Wind(0.6f, 1f, 1.3f));
            restored.Scene.Restore(state);
            restored.Frames(200, kStep, LocalPose.Identity);
            CollectionAssert.AreEqual(Places(scene), Places(restored));
        }

        // It turns them by a part of the angle, so a wind straight against the bones doesn't cancel out where they are pulled to. Without gravity
        // a bone ends that part of the way around, also with less or more than half of the strength.
        [Test]
        public void AWindAgainstTheBonesTurnsThemAside()
        {
            var wind = new StepWind(new ChainWind { Direction = math.left(), Strength = 0.5f }, 0f, float3.zero);
            float3 aim = wind.Blow(math.right(), float3.zero, 1f);
            Assert.AreEqual(90f, Degrees(math.right(), aim), 0.01f);
            PoseAssert.Near(math.left(), new StepWind(new ChainWind { Direction = math.left(), Strength = 1f }, 0f, float3.zero).Blow(math.right(), float3.zero, 1f), 1e-5f, "All the way");
            foreach (float strength in new[] { 0.25f, 0.75f })
            {
                using var scene = new ChainScene(1, new JointSettings { ReturnStrength = 0.3f, Bounce = 0.3f, Wind = 1f });
                scene.Scene.SetWind(0, new ChainWind { Direction = math.left(), Strength = strength });
                scene.Frames(300, kStep, LocalPose.Identity);
                Assert.AreEqual(180f * strength, Degrees(math.right(), scene.Bone(0)), 0.1f, $"Strength {strength}");
            }
        }

        // The time belongs to the wind, so a chain that starts again doesn't start the gusts again.
        [Test]
        public void GustsGoOnWhenTheChainStartsAgain()
        {
            using ChainScene scene = NewScene(kBlown, Wind(0.6f, 1f, 1.3f));
            scene.Frames(100, kStep, LocalPose.Identity);
            float time = scene.Data.Clocks[0].WindTime;
            Assert.Greater(time, 2f);
            scene.Scene.Block.RestartChain(0);
            scene.Frame(kStep, LocalPose.Identity);
            Assert.AreEqual(time + 1.3f * kStep, scene.Data.Clocks[0].WindTime, 1e-4f);
        }

        // They come along the wind, so another place has them at another time.
        [Test]
        public void GustsDependOnTheTimeAndThePlace()
        {
            var wind = new StepWind(Wind(1f, 1f), 3.3f, float3.zero);
            float3 aim = math.right();
            float3 here = wind.Blow(aim, float3.zero, 1f), there = wind.Blow(aim, new float3(2f, 0.5f, 0f), 1f);
            float3 later = new StepWind(Wind(1f, 1f), 3.6f, float3.zero).Blow(aim, float3.zero, 1f);
            Assert.Greater(Degrees(here, there), 1f);
            Assert.Greater(Degrees(here, later), 1f);

            // With the origin of the block, and where the time goes round.
            PoseAssert.Near(there, new StepWind(Wind(1f, 1f), 3.3f, new float3(2f, 0f, 0f)).Blow(aim, new float3(0f, 0.5f, 0f), 1f), 1e-5f, "Origin");
            PoseAssert.Near(here, new StepWind(Wind(1f, 1f), 3.3f + StepWind.kPeriod, float3.zero).Blow(aim, float3.zero, 1f), 1e-3f, "Round");
            Assert.AreEqual(3.3f, StepWind.Wrap(3.3f + 2f * StepWind.kPeriod), 1e-4f);
        }

        // Without any jumps, also where the numbers go round.
        [Test]
        public void GustsAreSmooth()
        {
            for (float x = -3f; x < 260f; x += 0.01f)
            {
                Assert.Less(math.abs(StepWind.Noise(x + 0.01f, 0.3f * x) - StepWind.Noise(x, 0.3f * x)), 0.03f, $"At {x}");
                Assert.AreEqual(StepWind.Noise(x, 1.7f), StepWind.Noise(x + StepWind.kPeriod, 1.7f), 1e-3f, $"Round at {x}");
            }
            using ChainScene scene = NewScene(kBlown, Wind(1f, 1f, 37f));
            float3[] last = Places(scene);
            for (int i = 0; i < 1200; i++)
            {
                scene.Frame(kStep, LocalPose.Identity);
                if (i > 60) Assert.Less(LargestMove(last, Places(scene)), 0.03f, $"Frame {i}");
                last = Places(scene);
            }
            Assert.Less(scene.Data.Clocks[0].WindTime, StepWind.kPeriod, "It has gone round");
        }

        [Test]
        public void WindIsTheSameAtEveryFrameRate([Values] bool advanced)
        {
            float3[] Run(int rate)
            {
                using ChainScene scene = NewScene(kBlown, Wind(0.6f, 0.7f, 1.2f), advanced);
                scene.Frames(4 * rate, 1f / rate, LocalPose.Identity);
                return Places(scene);
            }
            float3[] expected = Run(60);
            foreach (int rate in new[] { 30, 144 }) Assert.Less(LargestMove(expected, Run(rate)), 2e-3f, $"{rate} fps");
        }

        // JointSettings.Wind, for example from a curve along the chain.
        [Test]
        public void EachBoneFeelsItsShareOfTheWind()
        {
            JointSettings sheltered = kBlown;
            sheltered.Wind = 0f;
            using ChainScene none = NewScene(sheltered, Wind(1f, 1f));
            using ChainScene still = NewScene(kBlown, default);
            JointSettings half = kBlown;
            half.Wind = 0.5f;
            using ChainScene some = NewScene(half, Wind(1f));
            using ChainScene all = NewScene(kBlown, Wind(1f));
            foreach (ChainScene scene in new[] { none, still, some, all }) scene.Frames(900, kStep, LocalPose.Identity);
            CollectionAssert.AreEqual(Places(still), Places(none));
            float Blown(ChainScene scene) => Degrees(math.right(), scene.Bone(0));
            Assert.Less(Blown(some), Blown(all) - 20f);
            Assert.Greater(Blown(some), Blown(still) + 20f);
        }

        // Nothing at all changes without wind, whatever else it has.
        [Test]
        public void NoWindChangesNothing()
        {
            using ChainScene without = NewScene(kBlown, default);
            using ChainScene calm = NewScene(kBlown, Wind(0f, 1f, 3f));
            using ChainScene nowhere = NewScene(kBlown, new ChainWind { Strength = 1f, Turbulence = 1f, GustSpeed = 3f });
            JointSettings settings = kBlown;
            settings.Wind = 0f;
            using ChainScene before = NewScene(settings, default);
            for (int i = 0; i < 120; i++)
                foreach (ChainScene scene in new[] { without, calm, nowhere, before })
                    scene.Frame(i % 3 == 0 ? 1f / 144f : 1f / 30f, new LocalPose(new float3(0.1f * math.sin(i), 0f, 0f), quaternion.RotateY(0.05f * i), 1f));
            CollectionAssert.AreEqual(Places(before), Places(without));
            CollectionAssert.AreEqual(Places(before), Places(calm));
            CollectionAssert.AreEqual(Places(before), Places(nowhere));
        }

        [Test]
        public void WrongWindIsRefused()
        {
            using ChainScene scene = NewScene(kBlown, default);
            Assert.Throws<System.ArgumentException>(() => scene.Scene.SetWind(0, Wind(float.NaN)));
            Assert.Throws<System.ArgumentException>(() => scene.Scene.SetWind(0, new ChainWind { Direction = new float3(float.PositiveInfinity, 0f, 0f), Strength = 1f }));
            Assert.Throws<System.ArgumentException>(() => scene.Scene.SetWind(0, Wind(1f, 0f, float.NaN)));
            Assert.AreEqual(0f, scene.Scene.Block.GetWind(0).Strength);
        }
    }
}
