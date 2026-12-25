using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // Colliders that are shared instead of being in the list of a chain. The chain hangs down from zero, with bones of 0.2 m.
    public class GlobalCollisionTests
    {
        private const float kStep = ChainScene.kStep;

        private static readonly JointSettings kSettings =
            new JointSettings { ReturnStrength = 0.2f, Bounce = 0.8f, StartRadius = 0.02f, EndRadius = 0.03f, StretchLimit = 0.5f, SquashLimit = 0.5f, StretchResponse = 0.5f };

        // The whole rule in one test: the same bits as with all of them at the end of the list, however the bones swing and however many
        // there are. So nothing that can be touched is ever left out.
        [Test]
        public void DoesTheSameAsAList([Values(1, 40, 300)] int count, [Values(30f, 72f, 144f)] float framesPerSecond, [Values] bool jumps)
        {
            var poses = new List<WorldPose[]>();
            LocalPose[] listed = SwingThrough(count, framesPerSecond, jumps, poses, true, RunMode.Direct, out int touched);
            Assert.Greater(touched, 10, "Some of them have to be hit.");
            CollectionAssert.AreEqual(listed, SwingThrough(count, framesPerSecond, jumps, poses, false, RunMode.Direct, out _));
        }

        // The spheres that the colliders are looked up with only guess where the bones go. With many steps in a frame the guess is often
        // wrong, and it still has to be the same.
        [Test]
        public void DoesTheSameWhenBonesGoSomewhereElse([Values(40, 300)] int count, [Values(4f, 10f, 30f)] float framesPerSecond)
        {
            var poses = new List<WorldPose[]>();
            LocalPose[] listed = SwingThrough(count, framesPerSecond, false, poses, true, RunMode.Direct, out _, Swing.Wild);
            CollectionAssert.AreEqual(listed, SwingThrough(count, framesPerSecond, false, poses, false, RunMode.Direct, out int left, Swing.Wild));
            if (framesPerSecond < 20f) Assert.Greater(left, 20, "Bones have to leave their spheres.");
        }

        // A hand tries many poses in every step, and each of them looks at the colliders again.
        [Test]
        public void DoesTheSameAsAListWhileHeld([Values(3, 40)] int count, [Values(30f, 72f, 144f)] float framesPerSecond, [Values] RunMode mode)
        {
            var poses = new List<WorldPose[]>();
            LocalPose[] listed = SwingThrough(count, framesPerSecond, false, poses, true, mode, out int touched, Swing.Held);
            Assert.Greater(touched, 10, "Some of them have to be hit.");
            CollectionAssert.AreEqual(listed, SwingThrough(count, framesPerSecond, false, poses, false, mode, out _, Swing.Held));
        }

        // Two chains that run one after the other in the same job, and take their steps at other moments, as one of them starts again later.
        [Test]
        public void DoesTheSameAsAListForChainsThatStepAtOtherMoments([Values(30f, 72f, 144f)] float framesPerSecond, [Values] bool held)
        {
            var poses = new List<WorldPose[]>();
            Swing swing = Swing.Branch | (held ? Swing.Held : Swing.None);
            LocalPose[] listed = SwingThrough(40, framesPerSecond, false, poses, true, RunMode.Direct, out int touched, swing);
            Assert.Greater(touched, 10, "Some of them have to be hit.");
            CollectionAssert.AreEqual(listed, SwingThrough(40, framesPerSecond, false, poses, false, RunMode.Direct, out _, swing));
        }

        // The first one is large and swings the bone away, and the second one is only in the way after that.
        [Test]
        public void ChecksTheRestAgainAfterAPush()
        {
            ColliderSettings large = Sphere(0.3f), small = Sphere(0.05f);
            JointSettings stiff = kSettings;
            stiff.StretchLimit = stiff.SquashLimit = 0f;
            float3 pushed = Run(false, 1, default).End;
            float3 side = math.normalize(new float3(-pushed.y, pushed.x, 0f));
            float3 between = pushed + 0.05f * side + 0.03f * math.normalize(pushed);
            JointState listed = Run(true, 2, between), shared = Run(false, 2, between);
            Assert.AreEqual(listed.End, shared.End);
            Assert.Greater(math.distance(pushed, shared.End), 0.01f, "The second one has to be hit.");

            JointState Run(bool inList, int count, float3 second)
            {
                SimDescription description = Chain(1, stiff);
                var centers = new[] { new float3(-0.08f, -0.32f, 0f), second };
                for (int i = 0; inList && i < count; i++)
                {
                    description.Nodes.Add(new NodeDescription { Rest = new LocalPose(centers[i], quaternion.identity, 1f) });
                    description.Chains[0].Colliders.Add(i);
                    description.Colliders.Add(new ColliderDescription { Node = description.Nodes.Count - 1, Settings = i == 0 ? large : small });
                }
                using var scene = new ChainScene(description);
                using var globals = new GlobalColliders();
                for (int i = 0; !inList && i < count; i++)
                {
                    globals.SetSettings(globals.Add((uint)i), i == 0 ? large : small);
                    globals.SetPose(i, Pose(centers[i]));
                }
                globals.Update();
                Use(scene, globals);
                scene.Frame(kStep, LocalPose.Identity);
                if (!inList && count == 2) Assert.AreEqual(1, NearIn(scene, scene.Data.Globals.Reach[0].FirstNear), "Only the first one is near at the start.");
                return scene.State(0);
            }
        }

        [Test]
        public void JobsDoTheSame([Values(RunMode.JobsWithoutBurst, RunMode.JobsWithBurst)] RunMode mode, [Values(3, 300)] int count)
        {
            // Burst rounds in other places than Mono. Three of them are already enough for a capsule.
            var poses = new List<WorldPose[]>();
            LocalPose[] listed = SwingThrough(count, 72f, false, poses, true, mode, out _);
            CollectionAssert.AreEqual(listed, SwingThrough(count, 72f, false, poses, false, mode, out _));
        }

        [Flags]
        private enum Swing
        {
            None = 0,

            // Thrown around, and much faster.
            Wild = 1,

            // A hand holds the end of the chain after a while, and goes in circles between the colliders.
            Held = 2,

            // Another chain hangs from the second joint. It starts again now and then, so it takes its steps at other moments.
            Branch = 4
        }

        // Counted: frames in which something is touched, or without the list those in which a bone ends up where nobody expected it.
        //
        // Poses: in every frame, the world poses that the nodes of the colliders had in the list. The global colliders get them bit for bit.
        // C# and Burst add up the parts of a quaternion in another order to normalize it, so working them out here again is 1 or 2 ULP off with Burst.
        private static LocalPose[] SwingThrough(int count, float framesPerSecond, bool jumps, List<WorldPose[]> poses, bool inList, RunMode mode, out int counted,
            Swing swing = Swing.None)
        {
            bool wild = (swing & Swing.Wild) != 0;
            JointSettings settings = kSettings;
            if (wild) settings.ReturnStrength = 1f;
            SimDescription description = Chain(4, settings);
            if ((swing & Swing.Branch) != 0)
            {
                description.Nodes.Add(new NodeDescription { Parent = 3, Rest = new LocalPose(new float3(0.1f, -0.1f, 0f), quaternion.identity, 1f) });
                description.Nodes.Add(new NodeDescription { Parent = 6, Rest = new LocalPose(new float3(0f, -0.2f, 0f), quaternion.identity, 1f) });
                description.Nodes.Add(new NodeDescription { Parent = 7, Rest = new LocalPose(new float3(0f, -0.2f, 0f), quaternion.identity, 1f) });
                var branch = new ChainDescription { Motion = new ChainMotion { Joints = new[] { settings, settings, settings } } };
                branch.Nodes.AddRange(new[] { 6, 7, 8 });
                description.Chains.Add(branch);
            }
            int bones = description.Nodes.Count;
            var random = new Random(7);
            ColliderSettings[] shapes = Enumerable.Range(0, count).Select(i => RandomShape(ref random, i)).ToArray();
            float3[] centers = shapes.Select((_, i) => i < 3 ? new float3(0.05f, -0.2f * i - 0.1f, 0f) : random.NextFloat3(-2f, 2f) / (wild ? 1.5f : 1f)).ToArray();
            if (inList)
            {
                foreach (ColliderSettings shape in shapes)
                {
                    description.Nodes.Add(new NodeDescription());
                    foreach (ChainDescription chain in description.Chains) chain.Colliders.Add(description.Colliders.Count);
                    description.Colliders.Add(new ColliderDescription { Node = description.Nodes.Count - 1, Settings = shape });
                }
            }
            using var scene = new ChainScene(description, mode);
            using var globals = new GlobalColliders();
            if (!inList)
            {
                for (int i = 0; i < count; i++) globals.SetSettings(globals.Add((uint)i), shapes[i]);
                Use(scene, globals);
            }
            if (jumps) scene.Scene.Block.JumpDistance = 1.5f;

            counted = 0;
            var thrown = LocalPose.Identity;
            var shown = new List<LocalPose>();
            for (int frame = 0; frame < (wild ? 30 : 4) * framesPerSecond; frame++)
            {
                float time = frame / framesPerSecond;
                for (int i = 0; i < count; i++)
                {
                    if (inList) scene.Scene.SetInputLocal(bones + i, PathOf(centers[i], i, time));
                    else globals.SetPose(i, poses[frame][i]);
                }
                if (!inList) globals.Update();

                // It stands still at first, and then it is thrown around.
                float strength = math.saturate(time - 1f);
                var place = new float3(math.sin(9f * time), 0.5f * math.sin(7f * time), math.cos(5f * time)) * strength;
                var parent = new LocalPose(place, quaternion.Euler(3f * strength * math.sin(6f * time), 0f, time * strength), 1f);
                if (wild && frame % 3 == 0) thrown = new LocalPose(random.NextFloat3(-0.5f, 0.5f), random.NextQuaternionRotation(), 1f);
                if ((swing & Swing.Held) != 0 && time >= 0.5f)
                {
                    var hand = place + new float3(0.15f * math.sin(4f * time), -0.55f + 0.2f * math.cos(3f * time), 0.1f * math.sin(5f * time));
                    if (!scene.Scene.MoveGrab(0, 5, hand)) scene.Scene.Grab(0, 5, hand);
                }
                if ((swing & Swing.Branch) != 0 && frame % 7 == 3) scene.Scene.Block.RestartChain(1);
                scene.Frame(1f / framesPerSecond, wild ? thrown : parent);
                // The origin of the block is zero, so these are also in the world.
                if (inList) poses.Add(Enumerable.Range(0, count).Select(i => scene.Data.World[scene.Scene.Block.NodeIndex(bones + i)]).ToArray());
                Assert.IsTrue(scene.IsFinite);
                shown.AddRange(scene.Shown().Take(bones));
                if (!inList) AssertKnowsWhatIsNear(scene);
                if (inList ? IsTouching(scene) : HasLeft(scene)) counted++;
            }
            return shown.ToArray();
        }

        // Whether anything is as close to a bone as it can get.
        private static bool IsTouching(ChainScene scene)
        {
            SimData data = scene.Data;
            for (int bone = 0; bone < 4; bone++)
            {
                float3 vector = scene.Bone(bone);
                var colliding = new CollidingBone { Start = scene.Position(bone + 1), StartRadius = 0.021f, EndRadius = 0.031f };
                if (data.PlacedColliders.Any(collider => ChainCollision.Touches(collider, colliding, math.normalize(vector), math.length(vector), out _, out _))) return true;
            }
            return false;
        }

        // The chain looks at the same ones as without its block, which only leaves out what is too far away for all chains.
        private static void AssertKnowsWhatIsNear(ChainScene scene)
        {
            GlobalData data = scene.Data.Globals;
            GlobalReach reach = data.Reach[0];
            for (int i = 0; i < data.Count; i++)
            {
                float4 bounds = data.Bounds[i];
                float room = bounds.w + reach.Radius - math.distance(bounds.xyz, reach.Center);
                if (math.abs(room) < 1e-5f) continue;
                Assert.AreEqual(room > 0f, (data.Near[reach.FirstNear + i / 32] >> (i % 32) & 1) != 0, $"Number {i}");
            }
        }

        private static bool HasLeft(ChainScene scene)
        {
            GlobalReach reach = scene.Data.Globals.Reach[0];
            return Enumerable.Range(0, 4).Any(joint => math.distance(scene.State(joint).End, reach.Center) > reach.Radius);
        }

        // Now and then something else than a ball, also the kinds that reach everything.
        private static ColliderSettings RandomShape(ref Random random, int index)
        {
            var shape = new ColliderSettings
            {
                Kind = index % 3 == 1 ? ColliderKind.Capsule : ColliderKind.Sphere,
                Radius = index < 3 ? 0.08f : random.NextFloat(0.02f, 0.12f),
                Height = random.NextFloat(0.5f),
                Position = index < 3 ? 0f : random.NextFloat3(-0.1f, 0.1f),
                Rotation = random.NextQuaternionRotation(),
                BonesAsSpheres = index % 7 == 3
            };
            if (index == 20)
            {
                shape.Kind = ColliderKind.Plane;
                shape.Position = new float3(0f, -2.4f, 0f);
                shape.Rotation = quaternion.identity;
            }
            else if (index == 21)
            {
                shape.Inside = true;
                shape.Radius = 2.2f;
            }
            return shape;
        }

        private static LocalPose PathOf(float3 center, int index, float time)
        {
            float speed = 1f + index % 5;
            float3 way = new float3(math.sin(speed * time + index), math.cos(speed * time), math.sin(index - speed * time));
            // Some of them go somewhere else at once.
            float3 far = index % 11 == 5 && time % 1f < 0.3f ? new float3(0f, 0f, 2f) : float3.zero;
            return index == 20 || index == 21
                ? LocalPose.Identity
                : new LocalPose(center + (index < 3 ? 0.1f : 0.3f) * way + far, quaternion.Euler(time * speed, index, 0f), index % 2 == 0 ? new float3(1f) : new float3(1.2f, -0.8f, 1f));
        }

        // A job keeps where the colliders are for all chains of its island. Those can be at another moment of their steps, also in the same
        // step of the frame. Every moment has its own places, and they are the same as without keeping them.
        [Test]
        public void EveryMomentHasItsOwnPlaces()
        {
            using var scene = new ChainScene(Chain(1));
            using var globals = new GlobalColliders();
            AddSphere(globals, new float3(0.3f, -0.1f, 0f));
            Use(scene, globals);
            for (int frame = 0; frame < 2; frame++)
            {
                globals.Update();
                scene.Frame(kStep, LocalPose.Identity);
            }
            globals.SetPose(0, Pose(new float3(-0.3f, -0.1f, 0f)));
            globals.Update();

            float[] moments = { 0.25f, 0.25f, 0.75f, 1f, 0.25f, 0.75f };
            SimData data = scene.Data;
            List<PlacedCollider> expected = Walk(data);
            Assert.AreNotEqual(expected[0].Center, expected[2].Center, "It moves.");
            Assert.IsTrue(GlobalCollision.StartPlaces(ref data, data.Islands[0]));
            CollectionAssert.AreEqual(expected, Walk(data));
            GlobalCollision.EndPlaces(data.Globals.Places);

            List<PlacedCollider> Walk(SimData walked)
            {
                var placed = new List<PlacedCollider>();
                ChainRecord chain = walked.Chains[0];
                foreach (float moment in moments)
                {
                    GlobalCollision.StartStep(ref walked, chain, moment);
                    GlobalWalk walk = GlobalCollision.Walk(walked, chain, float3.zero, 10f);
                    while (GlobalCollision.Next(walked, ref walk, out PlacedCollider collider)) placed.Add(collider);
                }
                Assert.AreEqual(moments.Length, placed.Count);
                return placed;
            }
        }

        // Nothing would be wrong with looking at all of them, except for the time that it takes.
        [Test]
        public void OnlyLooksAtWhatIsNear()
        {
            using var scene = new ChainScene(Chain(4));
            using var globals = new GlobalColliders();
            var random = new Random(3);
            for (int i = 0; i < 1000; i++) AddSphere(globals, random.NextFloat3Direction() * random.NextFloat(3f, 50f));
            AddSphere(globals, new float3(0.1f, -0.2f, 0f));
            Use(scene, globals);
            for (int frame = 0; frame < 30; frame++)
            {
                globals.Update();
                scene.Frame(kStep, new float3(0.05f * math.sin(frame), 0f, 0f), quaternion.identity);
                GlobalReach chain = scene.Data.Globals.Reach[0];
                Assert.AreEqual(1, NearIn(scene, 0), "Block");
                Assert.AreEqual(1, NearIn(scene, chain.FirstNear), "Chain");
                for (int joint = 0; joint < 4; joint++)
                    Assert.LessOrEqual(math.distance(scene.State(joint).End, chain.Center) + 0.03f, chain.Radius, "It stays where its colliders are known.");
            }
        }

        // Two chains at the ends of a block. Each of them only looks at its own.
        [Test]
        public void ChainsLookAtLessThanTheirBlock()
        {
            SimDescription description = Chain(3);
            description.Nodes.Add(new NodeDescription { Parent = 0, Rest = new LocalPose(new float3(5f, 0f, 0f), quaternion.identity, 1f) });
            description.Nodes.Add(new NodeDescription { Parent = 5, Rest = new LocalPose(new float3(0f, -0.2f, 0f), quaternion.identity, 1f) });
            var other = new ChainDescription { Motion = new ChainMotion { Joints = new[] { kSettings, kSettings } } };
            other.Nodes.AddRange(new[] { 5, 6 });
            description.Chains.Add(other);
            using var scene = new ChainScene(description);
            using var globals = new GlobalColliders();
            AddSphere(globals, new float3(0.06f, -0.2f, 0f));
            AddSphere(globals, new float3(5.06f, -0.1f, 0f));
            AddSphere(globals, new float3(2.5f, 0f, 0f));
            AddSphere(globals, new float3(30f, 0f, 0f));
            Use(scene, globals);
            globals.Update();
            scene.Frame(kStep, LocalPose.Identity);
            GlobalData data = scene.Data.Globals;
            Assert.AreEqual(3, NearIn(scene, 0));
            Assert.AreEqual(1, NearIn(scene, data.Reach[0].FirstNear));
            Assert.AreEqual(1, NearIn(scene, data.Reach[1].FirstNear));
            Assert.Greater(math.abs(scene.Angle(0) + 90f), 1f);
            Assert.Greater(math.abs(scene.Position(6).x - 5f), 0.01f);
        }

        // Which one was added first says nothing about a collider. With the same number for all of them, only their places are left.
        [Test]
        public void TheOrderOfAddingMakesNoDifference([Values] bool sameNumber)
        {
            LocalPose[] first = Run(Enumerable.Range(0, 12).ToArray());
            Assert.Greater(first.Max(pose => math.abs(pose.Rotation.value.z)), 0.05f);
            var random = new Random(11);
            for (int round = 0; round < 10; round++)
                CollectionAssert.AreEqual(first, Run(Enumerable.Range(0, 12).OrderBy(_ => random.NextInt()).ToArray()));

            // All of them touch the chain at the same time, so every other order would show.
            LocalPose[] Run(int[] order)
            {
                using var scene = new ChainScene(Chain(3));
                using var globals = new GlobalColliders();
                foreach (int i in order) globals.SetSettings(globals.Add(sameNumber ? 5u : (uint)(i / 3)), Sphere(0.05f + 0.01f * (i % 2)));
                Use(scene, globals);
                var shown = new List<LocalPose>();
                for (int frame = 0; frame < 90; frame++)
                {
                    for (int place = 0; place < order.Length; place++)
                    {
                        int i = order[place];

                        // The last two are in the same place, and only one of them is larger.
                        float angle = math.min(i, 10) * 2.4f + frame * 0.05f;
                        globals.SetPose(place, Pose(new float3(0.07f * math.cos(angle), -0.05f * math.min(i, 10), 0.05f * math.sin(angle))));
                    }
                    globals.Update();
                    scene.Frame(1f / 72f, LocalPose.Identity);
                    shown.AddRange(scene.Shown());
                }
                return shown.ToArray();
            }
        }

        [Test]
        public void RemovingOneLeavesTheOthers()
        {
            using var globals = new GlobalColliders(2);
            var kept = new Dictionary<int, (float Radius, float3 Position)>();
            var known = new List<int>();
            var random = new Random(5);
            for (int round = 0; round < 400; round++)
            {
                if (globals.Count > 0 && random.NextFloat() < 0.4f)
                {
                    int place = random.NextInt(globals.Count);
                    kept.Remove(globals.IdAt(place));
                    globals.RemoveAt(place);
                }
                else
                {
                    var one = (random.NextFloat(0.1f, 1f), random.NextFloat3(-5f, 5f));
                    int place = globals.Add(random.NextUInt(4));
                    globals.SetSettings(place, Sphere(one.Item1));
                    globals.SetPose(place, Pose(one.Item2));
                    CollectionAssert.DoesNotContain(known, globals.IdAt(place), "An ID is never used again.");
                    known.Add(globals.IdAt(place));
                    kept.Add(globals.IdAt(place), one);
                }
                if (random.NextBool()) globals.Update();
            }
            globals.Update();

            var data = new GlobalData();
            globals.Share(ref data);
            Assert.Greater(globals.Count, 20);
            Assert.AreEqual(kept.Count, globals.Count);
            CollectionAssert.AreEquivalent(Enumerable.Range(0, globals.Count), data.Sorted.ToArray().Take(globals.Count));
            for (int i = 0; i < globals.Count; i++)
            {
                GlobalPose pose = data.Poses[data.Sorted[i]];
                (float radius, float3 position) = kept[pose.Id];
                Assert.AreEqual(position, pose.To.Position);
                Assert.AreEqual(radius, data.Settings[data.Sorted[i]].Radius);
                Assert.AreEqual(position, data.Bounds[i].xyz);
                if (i > 0) Assert.LessOrEqual(data.Poses[data.Sorted[i - 1]].Order, pose.Order);
            }
        }

        // For another character and back: whoever wasn't touched doesn't notice.
        [Test]
        public void OthersDontNoticeWhenOneComesAndGoes()
        {
            LocalPose[] alone = Run(false);
            CollectionAssert.AreEqual(alone, Run(true));

            LocalPose[] Run(bool withOthers)
            {
                using var scene = new ChainScene(Chain(3));
                using var globals = new GlobalColliders();
                AddSphere(globals, default);
                Use(scene, globals);
                var shown = new List<LocalPose>();
                for (int frame = 0; frame < 60; frame++)
                {
                    globals.SetPose(0, Pose(new float3(0.1f * math.sin(frame * 0.2f), -0.2f, 0.02f)));
                    if (withOthers && frame == 20)
                        for (int i = 0; i < 100; i++) AddSphere(globals, new float3(5f + i, 0f, 0f));
                    if (withOthers && frame == 40)
                        while (globals.Count > 1) globals.RemoveAt(1);
                    globals.Update();
                    scene.Frame(1f / 72f, LocalPose.Identity);
                    shown.AddRange(scene.Shown());
                }
                return shown.ToArray();
            }
        }

        [Test]
        public void ChainsOnlyTouchWhatTheyAreMeantTo()
        {
            using var scene = new ChainScene(Chain(2));
            using var globals = new GlobalColliders();
            AddSphere(globals, new float3(0.5f, 0f, 0f));
            AddSphere(globals, new float3(0.05f, -0.1f, 0f));
            scene.Scene.Block.Globals = globals;
            AssertAngle(true, "It has to be switched on for the chain.");
            scene.Scene.Block.SetChainGlobals(0, true);
            AssertAngle(false, "On");
            scene.Scene.Block.SetChainGlobals(0, true, new[] { globals.IdAt(0), globals.IdAt(1) });
            AssertAngle(true, "Ignored");
            scene.Scene.Block.SetChainGlobals(0, true, new[] { globals.IdAt(0) });
            AssertAngle(false, "Another one is ignored");
            scene.Scene.Block.Globals = null;
            AssertAngle(true, "There are none");
            scene.Scene.Block.Globals = globals;
            AssertAngle(false, "They are back");
            globals.Hide(1);
            AssertAngle(true, "Hidden");
            globals.SetPose(1, Pose(new float3(0.05f, -0.1f, 0f)));
            AssertAngle(false, "Shown again");
            globals.SetSettings(1, default);
            AssertAngle(true, "Without a shape");

            void AssertAngle(bool isStraight, string what)
            {
                for (int i = 0; i < 120; i++)
                {
                    globals.Update();
                    scene.Frame(kStep, LocalPose.Identity);
                }
                if (isStraight) Assert.AreEqual(-90f, scene.Angle(0), 1e-3f, what);
                else Assert.Less(scene.Angle(0), -91f, what);
            }
        }

        // What the chain would hit on the way, when the way is only divided into steps and the collider comes out on the other side.
        [TestCase("moves", true)]
        [TestCase("stays", false)]
        [TestCase("jumps", false)]
        [TestCase("is new", false)]
        [TestCase("was hidden", false)]
        [TestCase("stayed before", false)]
        [TestCase("block had a break", false)]
        public void OnlyHitsSomethingOnTheWayWhenItMovesThere(string what, bool hits)
        {
            using var scene = new ChainScene(Chain(1));
            using var globals = new GlobalColliders();
            WorldPose start = Pose(new float3(0.3f, -0.1f, 0f)), end = Pose(new float3(-0.3f, -0.1f, 0f));
            AddSphere(globals, start.Position);
            Use(scene, globals);
            scene.Scene.Block.JumpDistance = what == "jumps" ? 0.5f : 0.7f;
            if (what == "stayed before") globals.SetPose(0, start, false);
            globals.Update();
            scene.Frame(4f * kStep, LocalPose.Identity);
            if (what == "is new")
            {
                globals.RemoveAt(0);
                AddSphere(globals, end.Position);
            }
            if (what == "was hidden")
            {
                globals.Hide(0);
                globals.Update();
                scene.Frame(0f, LocalPose.Identity);
            }
            if (what == "block had a break") scene.Scene.Block.IgnoreMovement();
            globals.SetPose(0, end, what != "stays");
            globals.Update();
            scene.Frame(4f * kStep, LocalPose.Identity);
            Assert.AreEqual(hits, math.length(scene.State(0).Velocity) > 1e-3f);

            // From there on it stays.
            scene.Frames(120, kStep, LocalPose.Identity);
            globals.Update();
            scene.Frame(4f * kStep, LocalPose.Identity);
            Assert.Less(math.length(scene.State(0).Velocity), 1e-3f);
        }

        // It stays where it is, and only swings its shape around.
        [Test]
        public void HitsSomethingOnTheWayWhenItTurns()
        {
            using var scene = new ChainScene(Chain(1));
            using var globals = new GlobalColliders();
            ColliderSettings shape = Sphere(0.05f);
            shape.Position = new float3(0.3f, 0f, 0f);
            globals.SetSettings(globals.Add(0), shape);
            Use(scene, globals);
            for (int frame = 0; frame < 2; frame++)
            {
                globals.SetPose(0, WorldPose.Identity.Child(new LocalPose(new float3(0f, -0.1f, -0.3f), quaternion.RotateY(math.radians(-178f * frame)), 1f)));
                globals.Update();
                scene.Frame(4f * kStep, LocalPose.Identity);
                Assert.AreEqual(frame == 1, math.length(scene.State(0).Velocity) > 1e-3f, $"Frame {frame}");
            }
        }

        // Something broken can't make everything else disappear.
        [Test]
        public void InvalidPosesAreIgnored()
        {
            using var scene = new ChainScene(Chain(2));
            using var globals = new GlobalColliders();
            AddSphere(globals, new float3(0.05f, -0.1f, 0f));
            AddSphere(globals, new float3(float.NaN, 0f, 0f));
            AddSphere(globals, new float3(0f, float.PositiveInfinity, 0f));
            Use(scene, globals);
            for (int frame = 0; frame < 60; frame++)
            {
                if (frame == 30) globals.SetPose(0, Pose(new float3(float.NaN, 0f, 0f)));
                globals.Update();
                scene.Frame(kStep, LocalPose.Identity);
                Assert.IsTrue(scene.IsFinite);
                Assert.Less(scene.Angle(0), -91f, "It stays where it was.");
            }
        }

        // Only these two can touch a bone without a radius, also when they are far away (collision.md, C5, C7 and C8).
        [Test]
        public void ThinBonesOnlyTouchPlanesAndTheInside([Values(ColliderKind.Plane, ColliderKind.Sphere, ColliderKind.Capsule)] ColliderKind kind, [Values] bool inside)
        {
            JointSettings thin = kSettings;
            thin.StartRadius = thin.EndRadius = 0f;
            using var scene = new ChainScene(Chain(1, thin));
            using var globals = new GlobalColliders();

            // Bones have to stay above it, or to the right.
            ColliderSettings shape = Sphere(kind == ColliderKind.Plane ? 0f : 30f);
            shape.Kind = kind;
            shape.Height = 70f;
            shape.Inside = inside;
            shape.Rotation = quaternion.RotateZ(-math.PI / 2f);
            globals.SetSettings(globals.Add(0), shape);
            globals.SetPose(0, Pose(new float3(kind == ColliderKind.Plane ? 0.05f : kind == ColliderKind.Sphere ? 30.05f : 35.05f, 0f, 0f)));
            Use(scene, globals);
            for (int i = 0; i < 60; i++)
            {
                globals.Update();
                scene.Frame(kStep, LocalPose.Identity);
            }
            if (kind == ColliderKind.Plane || inside) Assert.Greater(scene.Angle(0), -85f);
            else Assert.AreEqual(-90f, scene.Angle(0), 1e-3f);
        }

        // Every character has its own origin, and they share the colliders.
        [Test]
        public void BlocksShareThemAnywhere()
        {
            var far = new float3(3000f, 0f, -2000f);
            using var globals = new GlobalColliders();
            using var near = new SimBlock(Chain(2));
            using var away = new SimBlock(Chain(2), far + new float3(20f, 10f, 5f));
            away.SetInputLocal(away.NodeIndex(0), new LocalPose(far, quaternion.identity, 1f));
            AddSphere(globals, new float3(0.05f, -0.1f, 0f));
            AddSphere(globals, far + new float3(0.05f, -0.1f, 0f));
            foreach (SimBlock block in new[] { near, away })
            {
                block.Globals = globals;
                block.SetChainGlobals(0, true);
            }
            for (int frame = 0; frame < 120; frame++)
            {
                if (frame == 60) away.MoveOrigin(far);
                globals.Update();
                foreach (SimBlock block in new[] { near, away }) block.Run(kStep);
                float3 place = near.GetOutputWorld(near.NodeIndex(2)).Position;
                Assert.Less(math.distance(far + place, away.GetOutputWorld(away.NodeIndex(2)).Position), 2e-3f, $"Frame {frame}");
                Assert.Less(place.x, -0.01f);
            }
        }

        // With two characters in a frame, the jobs of both read the same colliders at the same time.
        [Test]
        public void BlocksCanRunAtTheSameTime([Values(RunMode.JobsWithoutBurst, RunMode.JobsWithBurst)] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            using var globals = new GlobalColliders();
            SimBlock[] blocks = Enumerable.Range(0, 4).Select(_ => new SimBlock(Chain(3))).ToArray();
            AddSphere(globals, default);
            foreach (SimBlock block in blocks)
            {
                block.Globals = globals;
                block.SetChainGlobals(0, true);
            }
            for (int frame = 0; frame < 30; frame++)
            {
                globals.SetPose(0, Pose(new float3(0.1f * math.sin(frame * 0.2f), -0.2f, 0.02f)));
                Unity.Jobs.JobHandle updated = globals.ScheduleUpdate();
                foreach (SimBlock block in blocks) block.Schedule(kStep, updated);
                foreach (SimBlock block in blocks) block.Complete();
                if (frame == 10) AddSphere(globals, new float3(0f, 0f, 3f));
            }
            float3 end = blocks[0].GetOutputWorld(blocks[0].NodeIndex(4)).Position;
            Assert.Greater(math.length(end.xz), 0.01f);
            foreach (SimBlock block in blocks)
            {
                Assert.AreEqual(end, block.GetOutputWorld(block.NodeIndex(4)).Position);
                block.Dispose();
            }
        }

        [Test]
        public void FreesAllMemory()
        {
            NativeLeakDetectionMode before = NativeLeakDetection.Mode;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.Enabled;
            try
            {
                UnsafeUtility.CheckForLeaks();
                using (var globals = new GlobalColliders(1))
                {
                    using var block = new SimBlock(Chain(2));
                    block.Globals = globals;
                    for (int i = 0; i < 100; i++)
                    {
                        AddSphere(globals, new float3(0.05f, -0.1f, 0f));
                        block.SetChainGlobals(0, true, new[] { i });
                        globals.Update();
                        block.Run(kStep);
                    }
                }
                Assert.AreEqual(0, UnsafeUtility.CheckForLeaks());
            }
            finally
            {
                NativeLeakDetection.Mode = before;
            }
        }

        private static SimDescription Chain(int bones) => Chain(bones, kSettings);

        private static SimDescription Chain(int bones, JointSettings settings) =>
            ChainScene.Tree(Enumerable.Range(-1, bones + 2).ToArray(), _ => new float3(0f, -0.2f, 0f), settings);

        private static ColliderSettings Sphere(float radius) => new ColliderSettings { Kind = ColliderKind.Sphere, Radius = radius, Rotation = quaternion.identity };

        private static WorldPose Pose(float3 position) => WorldPose.Identity.Child(new LocalPose(position, quaternion.identity, 1f));

        private static void AddSphere(GlobalColliders globals, float3 position)
        {
            int place = globals.Add(0);
            globals.SetSettings(place, Sphere(0.05f));
            globals.SetPose(place, Pose(position));
        }

        private static void Use(ChainScene scene, GlobalColliders globals)
        {
            scene.Scene.Block.Globals = globals;
            for (int i = 0; i < scene.Data.Chains.Length; i++) scene.Scene.Block.SetChainGlobals(i, true);
        }

        private static int NearIn(ChainScene scene, int first)
        {
            GlobalData data = scene.Data.Globals;
            return Enumerable.Range(0, (data.Count + 31) / 32).Sum(word => math.countbits(data.Near[first + word]));
        }
    }
}
