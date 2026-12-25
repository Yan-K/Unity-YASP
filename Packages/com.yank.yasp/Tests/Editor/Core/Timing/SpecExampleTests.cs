using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // The number examples of the behaviour spec, with everything from the clock to the shown pose.
    // Bones point along X at first. Angles are degrees from X to Y in the world.
    public class SpecExampleTests
    {
        // The spec has five decimals, and floats add a few rounding errors.
        private const float kTolerance = 3e-5f;

        private static readonly quaternion kTurned = quaternion.RotateZ(math.radians(30f));

        // time.md, case 37.
        [Test]
        public void TurnAt144()
        {
            using var line = new Line(1, new SimpleSolver(2) { Restore = 0.2f, Bounce = 0.5f });
            for (int i = 0; i < 360; i++) line.Frame(0.0069444445f, float3.zero, quaternion.identity);
            foreach ((float state, float shown) in new[] { (2.10389f, 3.89535f), (2.10389f, 5.37829f), (5.73634f, 6.97829f), (5.73634f, 8.75371f) })
            {
                line.Frame(0.0069444445f, float3.zero, kTurned);
                Assert.AreEqual(state, line.StateAngle, kTolerance);
                Assert.AreEqual(shown, line.Shown[0], kTolerance);
            }
        }

        // time.md, case 33.
        [Test]
        public void TurnAt120()
        {
            using var line = new Line(1, new SimpleSolver(2) { Restore = 0.2f, Bounce = 0.5f });
            for (int i = 0; i < 300; i++) line.Frame(1f / 120f, float3.zero, quaternion.identity);
            foreach ((float state, float shown) in new[] { (0f, 1.62813f), (2.93057f, 2.93057f), (2.93057f, 5.23322f) })
            {
                line.Frame(1f / 120f, float3.zero, kTurned);
                Assert.AreEqual(state, line.StateAngle, kTolerance);
                Assert.AreEqual(shown, line.Shown[0], kTolerance);
            }
        }

        // time.md, several steps in one frame.
        [TestCase(60, 2.93056f)]
        [TestCase(30, 5.05107f)]
        [TestCase(20, 7.22065f)]
        [TestCase(15, 9.31531f)]
        [TestCase(10, 13.03302f)]
        public void FirstFrameOfATurn(int rate, float expected)
        {
            using var line = new Line(1, new SimpleSolver(2) { Restore = 0.2f, Bounce = 0.5f });
            for (int i = 0; i < 10; i++) line.Frame(1f / rate, float3.zero, quaternion.identity);
            line.Frame(1f / rate, float3.zero, kTurned);
            Assert.AreEqual(expected, line.Shown[0], kTolerance);
        }

        // forces.md, F2 and F7 of case 21. The last of these frames is snapped to the rest pose.
        [Test]
        public void TurnAt60UntilItRests()
        {
            using var line = new Line(1, new SimpleSolver(2) { Restore = 0.2f, Bounce = 0.5f });
            for (int i = 0; i < 10; i++) line.Frame(1f / 60f, float3.zero, quaternion.identity);
            var angles = new float[17];
            for (int i = 0; i < angles.Length; i++)
            {
                line.Frame(1f / 60f, float3.zero, kTurned);
                angles[i] = line.Shown[0];
            }
            Assert.AreEqual(2.93057f, angles[0], kTolerance);
            Assert.AreEqual(7.07516f, angles[1], kTolerance);
            Assert.AreEqual(11.42983f, angles[2], kTolerance);
            Assert.AreEqual(30f - 0.230173f, angles[14], kTolerance);
            Assert.AreEqual(30f - 0.132875f, angles[15], kTolerance);
            Assert.AreEqual(30f, angles[16], kTolerance);
        }

        // forces.md, F5, case 59. The second of these frames ends just before a step and shows almost all of the preview.
        [Test]
        public void CarriedUpAt90()
        {
            using var line = new Line(1, new SimpleSolver(2) { Restore = 0.2f, Bounce = 0.5f, Carry = 0.3f });
            for (int i = 0; i <= 225; i++) line.Frame(1f / 90f, float3.zero, quaternion.identity);
            foreach ((float y, float state, float shown) in new[] { (0.0111112f, -3.00196f, -3.88981f), (0.0222223f, -3.00196f, -7.50435f), (0.0333334f, -7.89826f, -10.61888f) })
            {
                line.Frame(1f / 90f, new float3(0f, y, 0f), quaternion.identity);
                // The heights in the spec are rounded to 1e-7 m, which is 6e-5 degrees.
                Assert.AreEqual(state, line.StateAngle, 1e-4f);
                Assert.AreEqual(shown, line.Shown[0], 1e-4f);
            }
        }

        // forces.md, F4, case 23. The time of the very first frame counts, so there is a step in it.
        [Test]
        public void FallsFromTheFirstFrame()
        {
            using Line line = Hanging();
            line.Frame(1f / 60f, float3.zero, quaternion.identity);
            AssertAngles(line, -0.93095f, -0.18343f, 0.05424f, 0.05424f);
            line.Frame(1f / 60f, float3.zero, quaternion.identity);
            AssertAngles(line, -2.23053f, -0.69524f, 0.15496f, 0.15496f);
            for (int i = 2; i < 300; i++) line.Frame(1f / 60f, float3.zero, quaternion.identity);
            AssertAngles(line, -9.30575f, -18.42024f, -27.21070f, -35.54335f);
            line.Frame(1f / 60f, float3.zero, kTurned);
            AssertAngles(line, -6.34991f, -20.72043f, -27.88261f, -35.37497f);
        }

        // forces.md, F4, case 35. There is no step in this frame, only a preview, and every bone hangs from the one shown before it.
        [Test]
        public void FirstFrameAt120IsOnlyAPreview()
        {
            using Line line = Hanging();
            line.Frame(1f / 120f, float3.zero, quaternion.identity);
            AssertAngles(line, -0.51720f, -0.05666f, -0.05666f, 0.07526f);
        }

        private static Line Hanging() => new Line(4, new SimpleSolver(5) { Restore = 0.2f, Bounce = 0.5f, Gravity = 0.2f, GravityFade = 0.3f });

        private static void AssertAngles(Line line, params float[] expected)
        {
            float[] shown = line.Shown;
            // Each bone adds its rounding to the ones above it.
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], shown[i], (i + 1) * kTolerance, $"Bone {i}");
        }

        // A chain of bones, 0.1 m each, below a parent that the test moves.
        private sealed class Line : IDisposable
        {
            private readonly SimBlock _block;
            private SimpleSolver _solver;
            private bool _firstFrame = true;

            public Line(int bones, SimpleSolver solver)
            {
                _solver = solver;
                var description = new SimDescription();
                description.Nodes.Add(new NodeDescription { WorldInput = true });
                var chain = new ChainDescription();
                for (int i = 0; i <= bones; i++)
                {
                    LocalPose rest = LocalPose.Identity;
                    if (i > 0) rest.Position.x = 0.1f;
                    description.Nodes.Add(new NodeDescription { Parent = i, Rest = rest });
                    chain.Nodes.Add(i + 1);
                }
                description.Chains.Add(chain);
                _block = new SimBlock(description);
            }

            public float[] Shown => Enumerable.Range(1, _block.NodeCount - 2)
                .Select(node => Angle(_block.Data.World[node + 1].Position - _block.Data.World[node].Position)).ToArray();

            // Of the first bone, after the last real step.
            public float StateAngle => Angle(_solver.Point(1) - _block.Data.Clocks[0].RootParent.Position);

            public void Frame(float deltaTime, float3 position, quaternion rotation)
            {
                _block.SetInputWorld(0, WorldPose.Identity.Child(new LocalPose(position, rotation, 1f)));
                SimData data = _block.Data;
                new BeginFrameJob { Data = data, FirstFrame = _firstFrame }.Execute();
                _firstFrame = false;
                ChainStepper.Run(ref data, 0, deltaTime, ref _solver);
                new EndFrameJob { Data = data }.Execute();
            }

            public void Dispose()
            {
                _block.Dispose();
                _solver.Dispose();
            }

            private static float Angle(float3 bone) => math.degrees(math.atan2(bone.y, bone.x));
        }
    }
}
