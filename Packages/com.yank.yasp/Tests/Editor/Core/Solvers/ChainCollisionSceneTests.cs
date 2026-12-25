using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // Colliders in a whole simulation. The chain hangs down from zero, with bones of 0.2 m, and nothing but colliders moves it.
    // What a collider does to a single bone is in ChainCollisionTests.
    public class ChainCollisionSceneTests
    {
        private const float kStep = ChainScene.kStep;

        private static readonly JointSettings kSettings = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.2f, StartRadius = 0.02f, EndRadius = 0.02f };

        // The example of time-058 in collision.md, C3, at 30 frames a second. The specification doesn't say how high the sphere is, but
        // -0.2 is the height that gives all of its angles.
        [Test]
        public void FollowsTheExampleOfAPassingSphere()
        {
            SimDescription description = Chain(1);
            int sphere = AddSphere(description, new float3(0.086f, -0.2f, 0f));
            using var scene = new ChainScene(description);
            float AngleAt(float x)
            {
                Move(scene, sphere, new float3(x, -0.2f, 0f));
                scene.Frame(2f * kStep, LocalPose.Identity);
                return -90f - scene.Angle(0);
            }

            AngleAt(0.086f);
            Assert.AreEqual(0f, AngleAt(0.0706667f), 1e-4f);
            Assert.AreEqual(4.20716f, AngleAt(0.0553333f), 3e-4f);
            Assert.AreEqual(8.64675f, AngleAt(0.04f), 3e-4f);
            for (int i = 0; i < 29; i++) AngleAt(0.04f);
            Assert.AreEqual(8.69865f, AngleAt(0.04f), 3e-4f);
            Assert.AreEqual(5.60755f, AngleAt(0.0911111f), 3e-4f);
        }

        [Test]
        public void OnlyCollidersThatAreSwitchedOnCount()
        {
            SimDescription description = Chain(2);
            AddSphere(description, new float3(0.05f, -0.1f, 0f));
            description.Colliders[0].Active = false;
            using var scene = new ChainScene(description);
            scene.Frames(5, kStep, LocalPose.Identity);
            Assert.AreEqual(-90f, scene.Angle(0), 1e-4f);
            scene.Scene.Block.SetColliderActive(0, true);
            scene.Frame(kStep, LocalPose.Identity);
            Assert.Less(scene.Angle(0), -91f);
            scene.Scene.Block.SetColliderActive(0, false);
            scene.Frames(120, kStep, LocalPose.Identity);
            Assert.AreEqual(-90f, scene.Angle(0), 1e-4f);
        }

        // A collider that hangs from the chain itself is where the last frame left it (ChainStep.ColliderWorld).
        [Test]
        public void ALateColliderIsOneFrameBehind()
        {
            SimDescription description = Chain(2);
            description.Nodes.Add(new NodeDescription { Parent = 2, Rest = new LocalPose(new float3(0.03f, -0.1f, 0f), quaternion.identity, 1f) });
            description.Colliders.Add(new ColliderDescription { Node = 4, Settings = Sphere() });
            description.Chains[0].Colliders.Add(0);
            using var scene = new ChainScene(description);
            Assert.IsTrue(scene.Data.ChainColliders[0].Late);
            for (int i = 0; i < 20; i++)
            {
                float3 last = scene.Position(4);
                scene.Frame(kStep, LocalPose.Identity);
                Assert.AreEqual(last, scene.Data.PlacedColliders[0].Center);
                Assert.IsTrue(scene.IsFinite);
                if (i == 1) Assert.Less(scene.Bone(1).x, -0.01f);
            }
        }

        // The sphere is 0.01 away from the line between the joints. The bone is 0.015 thick there, and twice that when everything is
        // twice as large.
        [TestCase(1f, false)]
        [TestCase(2f, true)]
        public void ScaledBonesAreThicker(float scale, bool touches)
        {
            SimDescription description = Chain(1);
            description.Chains[0].Motion.Joints = description.Chains[0].Motion.Joints.Select(_ => new JointSettings { ReturnStrength = 0.2f, StartRadius = 0.02f }).ToArray();
            AddSphere(description, new float3(0.07f, -0.05f * scale, 0f));
            using var scene = new ChainScene(description);
            scene.Frame(kStep, new LocalPose(float3.zero, quaternion.identity, scale));
            if (touches) Assert.Less(scene.Angle(0), -90.5f);
            else Assert.AreEqual(-90f, scene.Angle(0), 1e-4f);
        }

        // C11. Both are touched, and the last one wins.
        [TestCase(false)]
        [TestCase(true)]
        public void CollidersPushInTheOrderOfTheList(bool backwards)
        {
            SimDescription description = Chain(1);
            AddSphere(description, new float3(0.05f, -0.15f, 0f));
            AddSphere(description, new float3(-0.05f, -0.18f, 0f));
            if (backwards) description.Chains[0].Colliders.Reverse();
            using var scene = new ChainScene(description);
            scene.Frame(kStep, LocalPose.Identity);
            Assert.AreEqual(backwards ? -1 : 1, math.sign(scene.Angle(0) + 90f));
        }

        // Half a step after the start there is only a preview: the bone is shown on the way out, and its state hasn't changed.
        [Test]
        public void PreviewsCollideToo()
        {
            SimDescription description = Chain(1);
            AddSphere(description, new float3(0.05f, -0.1f, 0f));
            using var scene = new ChainScene(description);
            scene.Frame(kStep / 2f, LocalPose.Identity);

            // 0.02 deep, and then time.md, T5, with a Return of 0.2.
            float shown = 0.5f / (1f - 0.5f * 0.2f), pushed = math.atan(0.1f);
            Assert.AreEqual(-90f - math.degrees(math.atan2(shown * math.sin(pushed), 1f - shown * (1f - math.cos(pushed)))), scene.Angle(0), 1e-3f);
            Assert.AreEqual(new float3(0f, -0.2f, 0f), scene.State(0).End);
            Assert.AreEqual(float3.zero, scene.State(0).Velocity);
        }

        // C2. The plane stops the end when the parent turns.
        [TestCase(false)]
        [TestCase(true)]
        public void ContactSlowsDownTheSimpleRules(bool advanced)
        {
            var turned = new LocalPose(float3.zero, quaternion.RotateZ(math.radians(30f)), 1f);
            float3 free = VelocityAfter(false), touching = VelocityAfter(true);
            if (!advanced)
            {
                Assert.Less(math.distance(0.75f * free, touching), 1e-7f);
                return;
            }

            // Where the end really went. It stays behind the plane by very little, because the bone gets its length back.
            Assert.Less(math.abs(touching.x), 1e-3f);
            Assert.Greater(free.x, 0.015f);

            float3 VelocityAfter(bool collides)
            {
                SimDescription description = Chain(1, advanced);
                if (collides)
                {
                    AddSphere(description, float3.zero);
                    description.Colliders[0].Settings = new ColliderSettings { Kind = ColliderKind.Plane, Position = new float3(0.02f, 0f, 0f), Rotation = quaternion.RotateZ(math.PI / 2f) };
                }
                using var scene = new ChainScene(description);
                scene.Frames(3, kStep, LocalPose.Identity);
                scene.Frame(kStep, turned);
                return scene.State(0).Velocity;
            }
        }

        // C10: a plane below pushes two bones together, and the joint between them moves along.
        [Test]
        public void BonesAreShownShorterWhenTheyArePushedTogether()
        {
            JointSettings settings = kSettings;
            settings.SquashLimit = 0.5f;
            SimDescription description = ChainScene.Tree(new[] { -1, 0, 1, 2 }, _ => new float3(0f, -0.2f, 0f), settings);
            AddSphere(description, float3.zero);
            description.Colliders[0].Settings = new ColliderSettings { Kind = ColliderKind.Plane, Position = new float3(0f, -0.17f, 0f), Rotation = quaternion.identity };
            using var scene = new ChainScene(description);
            scene.Frame(kStep, LocalPose.Identity);
            Assert.AreEqual(-0.15f, scene.Position(2).y, 1e-6f);

            // Not more than half of the length.
            Assert.AreEqual(-0.25f, scene.Position(3).y, 1e-6f);
        }

        // The same bits every time, and whatever else is in the list without touching the chain.
        [Test]
        public void RepeatsExactlyWithAnyNumberOfColliders([Values] RunMode mode)
        {
            // Burst rounds in other places than Mono.
            LocalPose[] first = Run(0, mode == RunMode.JobsWithBurst ? mode : RunMode.Direct);
            CollectionAssert.AreEqual(first, Run(0, mode));
            CollectionAssert.AreEqual(first, Run(200, mode));

            LocalPose[] Run(int others, RunMode with)
            {
                SimDescription description = Chain(4);
                var random = new Random(3);
                int[] moving = { AddSphere(description, default), AddSphere(description, default), AddSphere(description, default) };
                for (int i = 0; i < others; i++)
                {
                    AddSphere(description, random.NextFloat3Direction() * random.NextFloat(1.2f, 5f));
                    ColliderSettings settings = description.Colliders.Last().Settings;
                    settings.Kind = random.NextBool() ? ColliderKind.Capsule : ColliderKind.Sphere;
                    settings.Height = random.NextFloat(0.5f);
                    description.Colliders.Last().Settings = settings;

                    // In front of the others in the list, behind them and in between.
                    var list = description.Chains[0].Colliders;
                    list.RemoveAt(list.Count - 1);
                    list.Insert(random.NextInt(list.Count + 1), description.Colliders.Count - 1);
                }
                using var scene = new ChainScene(description, with);
                var shown = new LocalPose[0];
                for (int frame = 0; frame < 60; frame++)
                {
                    for (int i = 0; i < moving.Length; i++) Move(scene, moving[i], new float3(0.1f * math.sin(frame * 0.1f + i), -0.1f - 0.2f * i, 0.05f * math.cos(frame * 0.07f)));
                    scene.Frame(1f / 72f, LocalPose.Identity);
                    shown = shown.Concat(scene.Shown().Take(6)).ToArray();
                }

                // The joints that aren't the last one have turned at some time.
                for (int node = 1; node < 5; node++) Assert.IsTrue(shown.Where((_, i) => i % 6 == node).Any(pose => math.abs(pose.Rotation.value.w) < 0.999f), $"node {node}");
                return shown;
            }
        }

        private static SimDescription Chain(int bones, bool advanced = false) =>
            ChainScene.Tree(Enumerable.Range(-1, bones + 2).ToArray(), _ => new float3(0f, -0.2f, 0f), kSettings, advanced);

        private static ColliderSettings Sphere() => new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.05f, Rotation = quaternion.identity };

        // On a node of its own, at the end of the list of the chain. Returns the node.
        private static int AddSphere(SimDescription description, float3 position)
        {
            description.Nodes.Add(new NodeDescription { Rest = new LocalPose(position, quaternion.identity, 1f) });
            description.Chains[0].Colliders.Add(description.Colliders.Count);
            description.Colliders.Add(new ColliderDescription { Node = description.Nodes.Count - 1, Settings = Sphere() });
            return description.Nodes.Count - 1;
        }

        private static void Move(ChainScene scene, int node, float3 position) => scene.Scene.SetInputLocal(node, new LocalPose(position, quaternion.identity, 1f));
    }
}
