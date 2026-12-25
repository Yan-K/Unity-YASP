using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // The number examples of the behaviour spec, through a whole simulation.
    public class ChainSpecTests
    {
        // The spec has five decimals, and floats add a few rounding errors.
        private const float kTolerance = 3e-5f;
        private const float kStep = ChainScene.kStep;

        private static readonly LocalPose kTurned = new LocalPose(float3.zero, quaternion.RotateZ(math.radians(30f)), 1f);
        private static readonly JointSettings kSimple = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.5f };
        private static readonly LocalPose kUnevenParent = new LocalPose(float3.zero, quaternion.RotateY(math.radians(15f)), 1f);

        // forces.md, F2 and F7.
        [Test]
        public void Case21TurnsAndSnaps()
        {
            using var scene = new ChainScene(1, kSimple);
            scene.Frames(10, kStep, LocalPose.Identity);
            var angles = new float[17];
            var velocities = new float3[17];
            for (int i = 0; i < angles.Length; i++)
            {
                scene.Frame(kStep, kTurned);
                angles[i] = scene.Angle(0);
                velocities[i] = scene.State(0).Velocity;
            }
            Assert.AreEqual(2.93057f, angles[0], kTolerance);
            Assert.AreEqual(7.07516f, angles[1], kTolerance);
            Assert.AreEqual(11.42983f, angles[2], kTolerance);
            Assert.AreEqual(30f - 0.230173f, angles[14], kTolerance);
            Assert.AreEqual(30f - 0.132875f, angles[15], kTolerance);
            Assert.AreEqual(30f, angles[16], kTolerance);
            AssertVelocity(-0.0013531f, 0.0050500f, velocities[0]);
            AssertVelocity(-0.0020097f, 0.0070334f, velocities[1]);
            AssertVelocity(-0.0022711f, 0.0072875f, velocities[2]);
            // Snapping doesn't stop it.
            AssertVelocity(-0.0000527f, 0.0000937f, velocities[16]);
        }

        // forces.md, F3.
        [Test]
        public void Case22TurnsWithTheAdvancedRules()
        {
            using var scene = new ChainScene(3, new JointSettings { ReturnStrength = 0.2f, Bounce = 0.7f, Stiffness = 0.2f }, true);
            scene.Frames(10, kStep, LocalPose.Identity);
            scene.Frame(kStep, kTurned);
            AssertAngles(scene, 4.67368f, -2.23617f, -1.90928f);
            AssertVelocity(-0.0003325f, 0.0081481f, scene.State(0).Velocity);
            AssertVelocity(-0.0004087f, 0.0042462f, scene.State(1).Velocity);
            AssertVelocity(-0.0004642f, 0.0009145f, scene.State(2).Velocity);
            scene.Frame(kStep, kTurned);
            AssertAngles(scene, 10.74852f, -2.91554f, -5.20239f);
            AssertVelocity(-0.0014220f, 0.0105018f, scene.State(0).Velocity);
        }

        // forces.md, F4.
        [Test]
        public void Case23HangsFromTheFirstFrame()
        {
            using ChainScene scene = Hanging();
            scene.Frame(kStep, LocalPose.Identity);
            AssertAngles(scene, -0.93095f, -0.18343f, 0.05424f, 0.05424f);
            AssertVelocity(-0.00013123f, -0.00162282f, scene.State(0).Velocity);
            scene.Frame(kStep, LocalPose.Identity);
            AssertAngles(scene, -2.23053f, -0.69524f, 0.15496f, 0.15496f);
            scene.Frames(298, kStep, LocalPose.Identity);
            AssertAngles(scene, -9.30575f, -18.42024f, -27.21070f, -35.54335f);
            scene.Frame(kStep, kTurned);
            AssertAngles(scene, -6.34991f, -20.72043f, -27.88261f, -35.37497f);
            AssertVelocity(-0.00053615f, 0.00524812f, scene.State(0).Velocity);
        }

        // forces.md, F4, the example of event-129, where the first bone itself is scaled. It looks the same between two steps.
        [Test]
        public void Case129HangsWithUnevenScale([Values] bool betweenSteps)
        {
            using ChainScene scene = Uneven(0.5f);
            if (betweenSteps) scene.Frame(0.5f * kStep, kUnevenParent);
            PoseAssert.Near(new float3(-0.410591f, -0.798663f, -0.439947f), math.normalize(scene.Bone(0)), 1e-5f, "Bone 0");
            PoseAssert.Near(new float3(-0.352716f, -0.856012f, -0.377935f), math.normalize(scene.Bone(1)), 1e-5f, "Bone 1");
        }

        // event-138 is the same with full falloff. A little of the gravity is still there at rest.
        [Test]
        public void Case138StillSagsWithFullFalloff()
        {
            using ChainScene scene = Uneven(1f);
            float3 rest = math.normalize(new float3(-0.471267f, -0.723133f, -0.504961f));
            Assert.AreEqual(0.58f, math.degrees(math.asin(math.length(math.cross(rest, math.normalize(scene.Bone(0)))))), 0.005f);
        }

        // forces.md, F4. There is no step in this frame, only a preview, and every bone hangs from the one shown before it.
        [Test]
        public void Case35StartsWithAPreview()
        {
            using ChainScene scene = Hanging();
            scene.Frame(1f / 120f, LocalPose.Identity);
            AssertAngles(scene, -0.51720f, -0.05666f, -0.05666f, 0.07526f);
            for (int bone = 0; bone < 4; bone++) Assert.AreEqual(new float3(0.1f, 0f, 0f), scene.State(bone).Bone);
        }

        // time.md.
        [Test]
        public void Case37ShowsMoreThanTheSteps()
        {
            using var scene = new ChainScene(1, kSimple);
            scene.Frames(360, 0.0069444445f, LocalPose.Identity);
            foreach ((float state, float shown) in new[] { (2.10389f, 3.89535f), (2.10389f, 5.37829f), (5.73634f, 6.97829f), (5.73634f, 8.75371f) })
            {
                scene.Frame(0.0069444445f, kTurned);
                Assert.AreEqual(state, ChainScene.Degrees(scene.State(0).Bone), kTolerance);
                Assert.AreEqual(shown, scene.Angle(0), kTolerance);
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
            using var scene = new ChainScene(1, kSimple);
            scene.Frames(10, 1f / rate, LocalPose.Identity);
            scene.Frame(1f / rate, kTurned);
            Assert.AreEqual(expected, scene.Angle(0), kTolerance);
        }

        // forces.md, F5.
        [Test]
        public void Case59IsCarriedUp()
        {
            JointSettings settings = kSimple;
            settings.Steadiness = 0.3f;
            using var scene = new ChainScene(1, settings);
            scene.Frames(226, 1f / 90f, LocalPose.Identity);
            foreach ((float y, float state, float shown) in new[] { (0.0111112f, -3.00196f, -3.88981f), (0.0222223f, -3.00196f, -7.50435f), (0.0333334f, -7.89826f, -10.61888f) })
            {
                scene.Frame(1f / 90f, new float3(0f, y, 0f), quaternion.identity);
                // The heights in the spec are rounded to 1e-7 m, which is 6e-5 degrees.
                Assert.AreEqual(state, ChainScene.Degrees(scene.State(0).Bone), 1e-4f);
                Assert.AreEqual(shown, scene.Angle(0), 1e-4f);
            }
        }

        // forces.md, F3, decay-085.
        [Test]
        public void EachAdvancedSettingHasItsOwnRole()
        {
            using var scene = new ChainScene(1, new JointSettings { ReturnStrength = 0.4f, Bounce = 0.5f, Stiffness = 0.3f }, true);
            scene.Frames(10, kStep, LocalPose.Identity);
            foreach ((float angle, float x, float y) in new[] { (8.27600f, -0.0010414f, 0.0143942f), (16.03634f, -0.0028499f, 0.0132305f), (21.55031f, -0.0030991f, 0.0091071f) })
            {
                scene.Frame(kStep, kTurned);
                AssertAngles(scene, angle);
                AssertVelocity(x, y, scene.State(0).Velocity);
            }
        }

        // time.md, case 78: the advanced rules also show a part of the way that only depends on restore.
        [Test]
        public void Case78ShowsMoreThanTheSteps()
        {
            using var scene = new ChainScene(1, new JointSettings { ReturnStrength = 0.5f, Bounce = 0.7f, Stiffness = 0.15f }, true);
            // After these, the next frame has the same remainder as in the spec.
            scene.Frames(228, 1f / 90f, LocalPose.Identity);
            foreach ((float state, float shown) in new[] { (7.63904f, 17.01665f), (18.08631f, 22.13524f), (18.08631f, 26.18416f) })
            {
                scene.Frame(1f / 90f, kTurned);
                Assert.AreEqual(state, ChainScene.Degrees(scene.State(0).Bone), 1e-4f);
                Assert.AreEqual(shown, scene.Angle(0), 1e-4f);
            }
        }

        // length.md, stretch-066.
        [Test]
        public void StretchingStopsAtTheLimit()
        {
            JointSettings settings = kSimple;
            settings.StretchResponse = 0.5f;
            settings.StretchLimit = 0.3f;
            settings.SquashLimit = 0.5f;
            using var scene = new ChainScene(1, settings);
            scene.Frames(10, kStep, LocalPose.Identity);
            var moved = new LocalPose(new float3(-0.12f, 0f, 0f), quaternion.identity, 1f);
            scene.Frame(kStep, moved);
            Assert.AreEqual(1.3f, scene.State(0).Stretch, 1e-6f);
            scene.Frame(kStep, moved);
            Assert.AreEqual(1.209706f, scene.State(0).Stretch, 2e-6f);
            scene.Frames(11, kStep, moved);
            Assert.AreEqual(0.999893f, scene.State(0).Stretch, 2e-6f);
        }

        // chain.md, N2, cases 78, 80 and 82. The root has two children, with one and two more bones below them.
        [TestCase(BranchTurn.None, 0f, 25.285f, 16.996f, 12.547f)]
        [TestCase(BranchTurn.FirstChild, 25.285f, 23.880f, 10.231f, 7.282f)]
        [TestCase(BranchTurn.Average, 23.199f, 24.147f, 10.821f, 7.718f)]
        public void BranchesHang(BranchTurn branchTurn, float root, float left, float right, float end)
        {
            JointSettings settings = kSimple;
            settings.Gravity = 0.3f;
            float3 Place(int node) => new float3(node < 4 ? -0.05f : 0.05f, 0.0866f, 0f);
            SimDescription description = ChainScene.Tree(new[] { -1, 0, 1, 2, 1, 4, 5 }, Place, settings);
            description.Nodes[1].Rest.Rotation = quaternion.RotateZ(math.radians(-90f));
            description.Chains[0].BranchTurn = branchTurn;
            using var scene = new ChainScene(description);
            scene.Frames(600, kStep, LocalPose.Identity);
            foreach ((int node, float degrees) in new[] { (1, root), (2, left), (4, right), (5, end) })
            {
                quaternion turned = math.mul(math.conjugate(description.Nodes[node].Rest.Rotation), scene.Scene.GetOutputLocal(node).Rotation);
                Assert.AreEqual(-degrees, math.degrees(2f * math.asin(turned.value.z * math.sign(turned.value.w))), 2e-3f, $"Node {node}");
            }
        }

        // At rest.
        private static ChainScene Uneven(float falloff)
        {
            JointSettings settings = kSimple;
            settings.Gravity = 0.3f;
            settings.GravityFalloff = falloff;
            SimDescription description = ChainScene.Tree(new[] { -1, 0, 1, 2 }, _ => new float3(0f, 0.1f, 0f), settings);
            description.Nodes[1].Rest.Rotation = math.normalize(new quaternion(-0.819381f, 0f, 0.436098f, 0.372066f));
            description.Nodes[1].Rest.Scale = new float3(1.4f, 0.6f, 0.9f);
            var scene = new ChainScene(description);
            scene.Frames(420, kStep, kUnevenParent);
            return scene;
        }

        private static ChainScene Hanging()
        {
            JointSettings settings = kSimple;
            settings.Gravity = 0.2f;
            settings.GravityFalloff = 0.3f;
            return new ChainScene(4, settings);
        }

        private static void AssertAngles(ChainScene scene, params float[] expected)
        {
            // Each bone adds its rounding to the ones above it.
            for (int bone = 0; bone < expected.Length; bone++) Assert.AreEqual(expected[bone], scene.Angle(bone), (bone + 1) * kTolerance, $"Bone {bone}");
        }

        // The spec has seven decimals.
        private static void AssertVelocity(float x, float y, float3 actual) => PoseAssert.Near(new float3(x, y, 0f), actual, 1.5e-7f, "Velocity");
    }
}
