using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace YanK.Yasp.Tests.Driver
{
    // The first bone of a chain rests wherever something has put it, like a rope at the top of the scene, or a hat that is put on a head. The
    // chain itself only ever turns it.
    public class MovedRootTests : DriverFixture
    {
        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ARopeStaysWhereItIsPut([Values] bool chainOnTop, [Values] bool isKnown)
        {
            Transform[] rope = NewLine(null, "Rope 1", "Rope 2", "Rope 3", "Rope 4");
            YaspChain chain = rope[chainOnTop ? 0 : 1].gameObject.AddComponent<YaspChain>();
            chain.Gravity = 0.2f;
            if (isKnown) Simulate(3);
            var place = new Vector3(5f, 1f, 0f);
            rope[0].SetPositionAndRotation(place, Turned(40f));
            Simulate(3);
            AssertSame(place, rope[0].position);
            for (int i = 0; i < 60; i++)
            {
                rope[0].position = place += new Vector3(0.1f, 0f, 0f);
                YaspSimulation.Simulate(kStep);
                Assert.AreEqual(place, rope[0].position, $"Frame {i}");
            }
            Simulate(300);
            Assert.AreEqual(place, rope[0].position);
            if (chainOnTop) AssertSame(Turned(40f), Input(chain, rope[0]).Rotation);
            else AssertSame(Turned(40f), rope[0].rotation);
        }

        // The place of the rope is the one of the parent of the other one. Both swing in the same way, at every frame rate.
        [Test]
        public void TheOtherBonesSwingAsIfAParentHadMoved([Values(30, 60, 144, 0)] int rate, [Values] bool turns)
        {
            var random = new System.Random(3);
            Transform holder = New("Holder");
            Transform[] rope = NewSwinging(null, out _), twin = NewSwinging(holder, out _);
            Simulate(1);
            float time = 0f, most = 0f;
            for (int i = 0; i < 200; i++)
            {
                float step = rate > 0 ? 1f / rate : 0.004f + 0.03f * (float)random.NextDouble();
                time += step;
                var place = new Vector3(math.sin(3f * time), 0.3f * math.sin(5f * time), 0f);
                Quaternion turn = turns ? Turned(50f * math.sin(2f * time)) : Quaternion.identity;
                holder.SetPositionAndRotation(place, turn);
                rope[0].position = place;
                if (turns) rope[0].localRotation = turn;
                YaspSimulation.Simulate(step);
                for (int k = 0; k < rope.Length; k++)
                    Assert.Less(Quaternion.Angle(twin[k].rotation, rope[k].rotation), 0.2f, $"Frame {i}, bone {k}");
                most = math.max(most, Quaternion.Angle(rope[1].rotation, turn));
            }
            Assert.Greater(most, 10f, "It swings.");
        }

        // A script that moves an object often reads its rotation and writes it back.
        [Test]
        public void TheSwingIsNotAddedUp([Values] bool writesRotation)
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            for (int i = 0; i < 300; i++)
            {
                var place = new Vector3(math.sin(0.1f * i), 0f, 0f);
                if (writesRotation) rope[0].SetPositionAndRotation(place, rope[0].rotation);
                else rope[0].position = place;
                YaspSimulation.Simulate(kStep);
                AssertSame(Quaternion.identity, Input(chain, rope[0]).Rotation, $"Frame {i}");
            }
        }

        // Whatever the script does with it, the rotation that it sets is the one that the bone rests in.
        [Test]
        public void ARotationThatIsSetIsTakenAsItIs()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var random = new System.Random(seed);
                Transform[] rope = NewSwinging(null, out YaspChain chain);
                float a = 4f * (float)random.NextDouble(), b = 4f * (float)random.NextDouble(), c = 3f * (float)random.NextDouble(), time = 0f;
                for (int i = 0; i < 300; i++)
                {
                    float step = kStep * (1f + 0.2f * (float)random.NextDouble());
                    time += step;
                    Quaternion turn = quaternion.Euler(math.sin(a * time), c * time, math.sin(b * time));
                    rope[0].localRotation = turn;
                    YaspSimulation.Simulate(step);
                    AssertSame(turn, Input(chain, rope[0]).Rotation, $"Seed {seed}, frame {i}");
                }
            }
        }

        // Transform.Rotate adds to the pose that is shown, with the swing. The rope still turns as fast as the script says, once it is clear
        // that the rotations are added.
        [Test]
        public void ARotationThatIsAddedTurnsAsFastAsItShould([Values] bool inWorld, [Values(0f, 0.5f)] float gravity, [Values(-200f, 40f, 90f)] float speed)
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            chain.Gravity = gravity;
            Vector3 axis = inWorld ? new Vector3(0.6f, 0.8f, 0f) : new Vector3(0f, 0.6f, 0.8f);
            Simulate(30);
            Quaternion last = Quaternion.identity;
            for (int i = 0; i < 240; i++)
            {
                Quaternion turn = quaternion.AxisAngle(axis, math.radians(speed * kStep));
                rope[0].localRotation = inWorld ? turn * rope[0].localRotation : rope[0].localRotation * turn;
                YaspSimulation.Simulate(kStep);
                Quaternion rest = Input(chain, rope[0]).Rotation;
                if (i > 120) AssertSame(inWorld ? turn * last : last * turn, rest, $"Frame {i}");
                last = rest;
            }
        }

        [Test]
        public void ItStaysThereWhenSomethingIsBuiltAgain([Values] bool turned)
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            Simulate(3);
            var place = new Vector3(5f, 1f, 0f);
            Quaternion turn = turned ? Turned(70f) : Quaternion.identity;
            rope[0].position = place;
            if (turned) rope[0].localRotation = turn;
            Simulate(3);
            for (int i = 0; i < 5; i++)
            {
                chain.Colliders = new[] { New("Collider " + i).gameObject.AddComponent<YaspCollider>() };
                Simulate(5);
                Assert.AreEqual(place, rope[0].position);
                AssertSame(turn, Input(chain, rope[0]).Rotation, $"Built {i} times:");
            }
        }

        // The place where it was put last, also in the same frame.
        [Test]
        public void ResetOnDisableKeepsThePlace([Values] bool inTheSameFrame)
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            chain.ResetOnDisable = true;
            Simulate(20);
            var place = new Vector3(5f, 1f, 0f);
            rope[0].SetPositionAndRotation(place, Turned(70f));
            if (!inTheSameFrame) Simulate(20);
            chain.enabled = false;
            Assert.AreEqual(place, rope[0].position);
            AssertSame(Turned(70f), rope[0].rotation);
            AssertSame(Quaternion.identity, rope[1].localRotation);
            chain.enabled = true;
            Simulate(1);
            Assert.AreEqual(place, rope[0].position);
            AssertSame(Turned(70f), Input(chain, rope[0]).Rotation);
        }

        // While it is off, and with the shape that it had then.
        [Test]
        public void SwitchedOnAgainItRestsWhereItIs()
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            chain.ResetOnDisable = false;
            Simulate(20);
            chain.enabled = false;
            Simulate(1);
            rope[0].SetPositionAndRotation(new Vector3(5f, 1f, 0f), Turned(30f));
            Simulate(5);
            chain.enabled = true;
            Simulate(20);
            AssertSame(new Vector3(5f, 1f, 0f), rope[0].position);
            AssertSame(Turned(30f), Input(chain, rope[0]).Rotation);
        }

        // A pose is on top of where the bone rests, and stays there. Switching the chain off and on doesn't count it twice.
        [Test]
        public void APosedRootCanStillBeMoved([Values] bool switchesOff)
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            chain.Gravity = 0f;
            chain.CanBeGrabbed = chain.CanBePosed = true;
            chain.ResetOnDisable = false;
            Simulate(5);
            ChainGrab grab = chain.Grab(rope[1], rope[1].position);
            grab.MoveTo(new Vector3(1f, 0f, 0f));
            Simulate(60);
            grab.ReleaseAndPose();
            Simulate(120);
            Quaternion posed = rope[0].localRotation;
            Assert.Greater(Quaternion.Angle(Quaternion.identity, posed), 20f, "It is posed.");
            rope[0].position = new Vector3(3f, 0f, 0f);
            if (switchesOff)
            {
                chain.enabled = false;
                Simulate(1);
                chain.enabled = true;
            }
            Simulate(240);
            Assert.AreEqual(new Vector3(3f, 0f, 0f), rope[0].position);
            Assert.Less(Quaternion.Angle(posed, rope[0].localRotation), 1f);
        }

        // The speed of the first bone itself counts too, relative to its parent.
        [Test]
        public void MovingItFarIsATeleport([Values] bool detects)
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            chain.DetectTeleports = detects;
            Simulate(300);
            Quaternion[] before = rope.Select(bone => bone.localRotation).ToArray();
            rope[0].position = new Vector3(50f, 0f, 0f);
            float most = 0f;
            for (int i = 0; i < 20; i++)
            {
                YaspSimulation.Simulate(kStep);
                for (int k = 0; k < rope.Length; k++) most = math.max(most, Quaternion.Angle(before[k], rope[k].localRotation));
            }
            if (detects) Assert.Less(most, 0.5f);
            else Assert.Greater(most, 20f);
        }

        // A paused chain only stops swinging. It goes on from there without any speed.
        [Test]
        public void APausedRopeStillGoesWhereItIsPut()
        {
            bool isSeen = false;
            CharacterSight.IsSeen = _ => isSeen;
            try
            {
                Transform[] rope = NewSwinging(null, out YaspChain chain);
                rope[0].gameObject.AddComponent<MeshRenderer>();
                chain.PauseWhenInvisible = true;
                for (int i = 0; i < 60; i++)
                {
                    rope[0].position = new Vector3(math.sin(0.2f * i), 0f, 0f);
                    YaspSimulation.Simulate(kStep);
                }
                Quaternion[] paused = rope.Select(bone => bone.localRotation).ToArray();
                Quaternion shown = rope[1].rotation;
                for (int i = 0; i < 20; i++)
                {
                    rope[0].position += new Vector3(0.3f, 0f, 0f);
                    Vector3 place = rope[0].position;
                    YaspSimulation.Simulate(kStep);
                    Assert.AreEqual(place, rope[0].position, $"Frame {i}");
                    CollectionAssert.AreEqual(paused, rope.Select(bone => bone.localRotation), $"Frame {i}");
                }
                chain.Gravity = 0f;
                chain.ReturnStrength = 0f;
                isSeen = true;
                for (int i = 0; i < 20; i++)
                {
                    YaspSimulation.Simulate(kStep);
                    Assert.Less(Quaternion.Angle(shown, rope[1].rotation), 0.1f, $"Later, frame {i}");
                }
            }
            finally
            {
                CharacterSight.IsSeen = renderer => renderer.isVisible;
            }
        }

        // Nobody can tell what an animation writes from what a script writes. So the first bone keeps its rest pose, like all others, unless
        // Bones Are Animated is on.
        [Test]
        public void AnAnimationAboveDoesNotMoveIt([Values] bool bonesAreAnimated)
        {
            Character character = NewCharacter();
            character.Body.gameObject.AddComponent<Animator>();
            character.Chain.BonesAreAnimated = bonesAreAnimated;
            Simulate(3);
            for (int i = 0; i < 30; i++)
            {
                character.Hair[0].localPosition = new Vector3(0.2f, 1f, 0f);
                character.Hair[0].localRotation = Turned(i);
                YaspSimulation.Simulate(kStep);
                AssertSame(new Vector3(bonesAreAnimated ? 0.2f : 0f, 1f, 0f), character.Hair[0].localPosition);
                AssertSame(Turned(bonesAreAnimated ? i : 0f), Input(character.Chain, character.Hair[0]).Rotation);
            }
        }

        // On the head of someone who has been there for a while. Later it can only be moved if there is no Animator.
        [Test]
        public void AHatIsPutOnAHead([Values] bool chainOnTop, [Values] bool animated, [Values] bool keepWorld, [Values] bool isKnown)
        {
            Character character = NewCharacter();
            if (animated) character.Body.gameObject.AddComponent<Animator>();
            character.Head.localRotation = Turned(30f);
            Simulate(3);
            Transform hat = New("Hat");
            Transform[] ribbon = NewLine(hat, "Ribbon 1", "Ribbon 2", "Ribbon 3");
            hat.localRotation = Turned(10f);
            Transform root = chainOnTop ? hat : ribbon[0];
            var chain = root.gameObject.AddComponent<YaspChain>();
            chain.Gravity = 0.3f;
            if (isKnown) Simulate(20);
            hat.SetParent(character.Head, keepWorld);
            Quaternion turned = keepWorld ? Turned(-20f) : Turned(10f);
            hat.localPosition = new Vector3(0f, 0.2f, 0f);
            Simulate(20);
            AssertSame(new Vector3(0f, 0.2f, 0f), hat.localPosition);
            Quaternion rest = root == hat ? Input(chain, hat).Rotation : hat.localRotation;
            AssertSame(turned, rest);

            hat.localPosition = new Vector3(0f, 0.3f, 0f);
            Simulate(20);
            AssertSame(new Vector3(0f, animated && chainOnTop ? 0.2f : 0.3f, 0f), hat.localPosition);
        }

        // Turned in the same frame, or hung somewhere without a new place.
        [Test]
        public void AHatRestsInTheRotationThatItGetsThere([Values] bool animated)
        {
            Character character = NewCharacter();
            if (animated) character.Body.gameObject.AddComponent<Animator>();
            Transform[] ribbon = NewSwinging(null, out YaspChain chain);
            Simulate(20);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, ribbon[0].localRotation), 1f, "It swings.");
            ribbon[0].SetParent(character.Head, false);
            ribbon[0].localRotation = Turned(50f);
            Simulate(3);
            AssertSame(Turned(50f), Input(chain, ribbon[0]).Rotation);
            ribbon[0].SetParent(character.Body, false);
            Simulate(3);
            AssertSame(Turned(50f), Input(chain, ribbon[0]).Rotation);
        }

        // Made below the head, and put in its place there in the same frame.
        [Test]
        public void AHatCanBeMadeOnAHead([Values] bool animated)
        {
            Character character = NewCharacter();
            if (animated) character.Body.gameObject.AddComponent<Animator>();
            Simulate(3);
            Transform[] ribbon = NewLine(character.Head, "Ribbon 1", "Ribbon 2", "Ribbon 3");
            var chain = ribbon[0].gameObject.AddComponent<YaspChain>();
            ribbon[0].localPosition = new Vector3(0.3f, 0.2f, 0f);
            ribbon[0].localRotation = Turned(20f);
            Simulate(3);
            AssertSame(new Vector3(0.3f, 0.2f, 0f), ribbon[0].localPosition);
            AssertSame(Turned(20f), Input(chain, ribbon[0]).Rotation);
        }

        // Only the part that no constraint has.
        [Test]
        public void ConstraintsKeepWhatTheyMove()
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            Transform source = New("Source");
            source.position = new Vector3(2f, 0f, 0f);
            rope[0].gameObject.AddComponent<YaspPositionConstraint>().Sources.Add(new ConstraintSource(source));
            Simulate(3);
            rope[0].SetPositionAndRotation(new Vector3(7f, 7f, 7f), Turned(45f));
            Simulate(3);
            AssertSame(source.position, rope[0].position);
            AssertSame(Turned(45f), Input(chain, rope[0]).Rotation);
            AssertSame(Vector3.zero, Input(chain, rope[0]).Position);
        }

        // Its own chain moves it, so it can't be put anywhere.
        [Test]
        public void ABoneOfAnotherChainIsNotMoved()
        {
            Transform[] rope = NewSwinging(null, out YaspChain chain);
            chain.ExcludeOtherChains = false;
            var inner = rope[2].gameObject.AddComponent<YaspChain>();
            Simulate(3);
            for (int i = 0; i < 20; i++)
            {
                rope[2].localPosition = new Vector3(0f, 2f, 0f);
                YaspSimulation.Simulate(kStep);
                AssertSame(new Vector3(0.6f, 0.8f, 0f), rope[2].localPosition);
            }
            Assert.IsTrue(inner.IsRunning);
        }

        [Test]
        public void MovingRopesCreatesNoGarbage()
        {
            Transform[] rope = NewSwinging(null, out _);
            Simulate(5);
            float at = 0f;
            void Move()
            {
                rope[0].position = new Vector3(at += 0.1f, 0f, 0f);
                YaspSimulation.Simulate(kStep);
            }
            Move();
            Assert.That((TestDelegate)Move, Is.Not.AllocatingGCMemory());
        }

        private Transform[] NewSwinging(Transform parent, out YaspChain chain)
        {
            Transform[] rope = NewLine(parent, "Rope 1", "Rope 2", "Rope 3", "Rope 4");
            rope[0].localPosition = Vector3.zero;
            // So that gravity can turn all of them.
            for (int i = 1; i < rope.Length; i++) rope[i].localPosition = new Vector3(0.6f, 0.8f, 0f);
            chain = rope[0].gameObject.AddComponent<YaspChain>();
            chain.ReturnStrength = 0.1f;
            chain.Sway = 0.6f;
            chain.Gravity = 0.3f;
            return rope;
        }

        private static void Simulate(int frames)
        {
            for (int i = 0; i < frames; i++) YaspSimulation.Simulate(kStep);
        }
    }
}
