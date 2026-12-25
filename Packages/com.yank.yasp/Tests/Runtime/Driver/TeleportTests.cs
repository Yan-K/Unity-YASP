using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Tests.Driver
{
    // Moving too fast is a teleport: everything comes along, and nothing swings because of it.
    public class TeleportTests : DriverFixture
    {
        // Of a step. Without a step, only coming along changes what a chain knows about its parent.
        private const float kPart = 0.3f;

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ItIsOnFromTheStart()
        {
            YaspChain chain = NewCharacter().Chain;
            Assert.IsTrue(chain.DetectTeleports);
            Assert.AreEqual(30f, chain.TeleportSpeed);
        }

        // The other one stays where it is, and does the same otherwise.
        [Test]
        public void NothingSwingsBecauseOfATeleport([Values(30, 60, 144)] int rate)
        {
            Character still = NewCharacter();
            Character character = NewCharacter();
            for (int frame = 0; frame < 2 * rate; frame++)
            {
                float time = Mathf.Min((float)frame / rate, 0.4f);
                foreach (Character one in new[] { still, character })
                {
                    one.Body.localPosition = new Vector3(Mathf.Sin(20f * time), 0f, 0f);
                    one.Body.localRotation = Quaternion.identity;
                }
                if (frame >= rate / 2)
                {
                    Quaternion turn = quaternion.RotateY(2f);
                    character.Body.SetPositionAndRotation(new Vector3(60f, -2f, 30f) + turn * character.Body.localPosition, turn);
                }
                YaspSimulation.Simulate(1f / rate);
                for (int i = 0; i < 3; i++) AssertSame(still.Hair[i].localRotation, character.Hair[i].localRotation, $"Frame {frame}, hair {i}:");
            }
        }

        [Test]
        public void MovingTooFastIsATeleport([Values(30, 60, 144)] int rate, [Values("Scene", "Body", "Hips")] string what)
        {
            Transform scene = New("Scene");
            Character character = NewCharacter();
            character.Body.SetParent(scene, false);
            Transform hips = New("Hips", character.Body);
            character.Head.SetParent(hips, false);
            YaspSimulation.Simulate(1f / rate);
            Transform moving = what == "Scene" ? scene : what == "Body" ? character.Body : hips;
            moving.localPosition += new Vector3(0f, 0f, 1.5f);
            YaspSimulation.Simulate(1f / rate);
            Assert.IsTrue(Jumped(character.Chain, character.Head));
            Assert.IsTrue(Jumped(character.Chain, character.Hair[2]));
            YaspSimulation.Simulate(1f / rate);
            Assert.IsFalse(Jumped(character.Chain, character.Head), "Only in one frame.");
        }

        // The hair is a meter away from the middle here, and goes more than 60 m/s.
        [Test]
        public void RunningAndSpinningAreNot([Values(30, 60, 144)] int rate)
        {
            Character character = NewCharacter();
            character.Head.localPosition = new Vector3(1f, 1.5f, 0f);
            for (int frame = 0; frame < rate; frame++)
            {
                float time = (float)frame / rate;
                character.Body.localPosition = new Vector3(12f * time, 0.2f * Mathf.Sin(30f * time), 0f);
                character.Body.localRotation = quaternion.RotateY(62f * time);
                character.Head.localRotation = quaternion.RotateX(20f * time);
                YaspSimulation.Simulate(1f / rate);
                Assert.IsFalse(Jumped(character.Chain, character.Head), $"Frame {frame}");
            }
        }

        // Also one that is longer than the steps that it gets.
        [Test]
        public void MovingOnDuringASlowFrameIsNot([Values(0.05f, 0.1f, 0.33f)] float slow)
        {
            Character character = NewCharacter();
            foreach (float deltaTime in new[] { kStep, kStep, slow, kStep })
            {
                character.Body.localPosition += new Vector3(6f * deltaTime, 0f, 0f);
                YaspSimulation.Simulate(deltaTime);
                Assert.IsFalse(Jumped(character.Chain, character.Head));
            }

            // It can still teleport in such a frame.
            character.Body.localPosition += new Vector3(5f, 0f, 0f);
            YaspSimulation.Simulate(slow);
            Assert.IsTrue(Jumped(character.Chain, character.Head));
        }

        // Something can move with FixedUpdate, so in the frames of a fast screen it moves either a whole step or nothing.
        [Test]
        public void VeryShortFramesDontMakeItFaster()
        {
            Character character = NewCharacter();
            for (int frame = 0; frame < 100; frame++)
            {
                if (frame % 10 == 0) character.Body.localPosition += new Vector3(10f * 0.02f, 0f, 0f);
                YaspSimulation.Simulate(0.002f);
                Assert.IsFalse(Jumped(character.Chain, character.Head), $"Frame {frame}");
            }
        }

        [Test]
        public void ItIsTheSameForTheWholeCharacter()
        {
            Character character = NewCharacter();
            var hand = New("Hand", character.Body).gameObject.AddComponent<YaspCollider>();
            var floor = New("Floor").gameObject.AddComponent<YaspCollider>();
            character.Chain.Colliders = new[] { hand, floor };
            Transform target = New("Target", character.Body);
            target.gameObject.AddComponent<YaspPositionConstraint>().Sources.Add(new ConstraintSource(New("Source", hand.transform)));
            YaspChain tail = NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            tail.TeleportSpeed = 1000f;
            YaspSimulation.Simulate(kStep);

            // The lowest speed counts, also for a chain that has a higher one itself.
            character.Body.position += new Vector3(1f, 0f, 0f);
            YaspSimulation.Simulate(kPart * kStep);
            SimBlock sim = Sim(character.Chain);
            SceneDescription description = Description(character.Chain);
            for (int i = 0; i < description.Nodes.Count; i++)
                if (description.Nodes[i] is Transform obj) Assert.AreEqual(obj != floor.transform, sim.Data.Jumped[sim.NodeIndex(i)], obj.name);
            Assert.IsTrue(CameAlong(character.Chain, character.Head));
            Assert.IsTrue(CameAlong(tail, character.Body));

            character.Chain.DetectTeleports = false;
            character.Body.position += new Vector3(1f, 0f, 0f);
            YaspSimulation.Simulate(kPart * kStep);
            Assert.IsFalse(Jumped(tail, character.Head), "Only the high speed is left.");
        }

        // Its sleeve is thrown away, and the rest doesn't notice.
        [Test]
        public void OnlyWhatIsOnTheMovingPartComesAlong()
        {
            Character character = NewCharacter();
            Transform arm = New("Arm", character.Body);
            YaspChain sleeve = NewLine(arm, "Sleeve 1", "Sleeve 2")[0].gameObject.AddComponent<YaspChain>();
            YaspSimulation.Simulate(kStep);
            character.Body.localPosition += new Vector3(0.1f, 0f, 0f);
            arm.localPosition += new Vector3(0f, 3f, 0f);
            YaspSimulation.Simulate(kPart * kStep);
            Assert.IsTrue(CameAlong(sleeve, arm));
            Assert.IsFalse(Jumped(sleeve, character.Head));
            Assert.IsFalse(CameAlong(character.Chain, character.Head));
        }

        // Nothing is above this one.
        [Test]
        public void AChainCanBeTheWholeObject()
        {
            Transform[] rope = NewLine(null, "Rope 1", "Rope 2");
            YaspChain chain = rope[0].gameObject.AddComponent<YaspChain>();
            chain.BonesAreAnimated = true;
            YaspSimulation.Simulate(kStep);
            rope[0].position += new Vector3(0.2f, 0f, 0f);
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(Jumped(chain, rope[0]));
            rope[0].position += new Vector3(2f, 0f, 0f);
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(Jumped(chain, rope[0]));
        }

        // It can be turned on at any time, and doesn't look at what happened before.
        [Test]
        public void WithoutItBonesArePulled()
        {
            Character character = NewCharacter();
            character.Chain.DetectTeleports = false;
            YaspSimulation.Simulate(kStep);
            character.Body.position += new Vector3(100f, 0f, 0f);
            YaspSimulation.Simulate(kPart * kStep);
            Assert.IsFalse(Jumped(character.Chain, character.Head));
            Assert.IsFalse(CameAlong(character.Chain, character.Head));
            character.Chain.DetectTeleports = true;
            YaspSimulation.Simulate(kPart * kStep);
            Assert.IsFalse(Jumped(character.Chain, character.Head));
        }

        // Every bit of everything that the simulation remembers is the same, however far the character moves.
        [Test]
        public void WithoutItNothingIsDifferent()
        {
            Character without = NewCharacter();
            without.Chain.DetectTeleports = false;
            Character neverTooFast = NewCharacter();
            neverTooFast.Chain.TeleportSpeed = float.MaxValue;
            for (int frame = 0; frame < 60; frame++)
            {
                var place = new Vector3(frame / 20 * 37.3f, 0.01f * frame, 0f);
                without.Body.position = neverTooFast.Body.position = place;
                YaspSimulation.Simulate(1f / 144f);
                SimData a = Sim(without.Chain).Data, b = Sim(neverTooFast.Chain).Data;
                CollectionAssert.AreEqual(a.OutputLocal.ToArray(), b.OutputLocal.ToArray(), $"Frame {frame}");
                CollectionAssert.AreEqual(a.World.ToArray(), b.World.ToArray(), $"Frame {frame}");
                CollectionAssert.AreEqual(a.History.ToArray(), b.History.ToArray(), $"Frame {frame}");
                CollectionAssert.AreEqual(a.Clocks.ToArray(), b.Clocks.ToArray(), $"Frame {frame}");
            }
        }

        [Test]
        public void CallingTeleportWorksWithoutIt([Values(0.2f, 50f)] float distance)
        {
            Character character = NewCharacter();
            character.Chain.DetectTeleports = false;
            YaspChain tail = NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            tail.DetectTeleports = false;
            YaspSimulation.Simulate(kPart * kStep);
            character.Body.position += new Vector3(distance, 0f, 0f);
            character.Chain.Teleport();
            YaspSimulation.Simulate(kPart * kStep);
            Assert.IsTrue(CameAlong(character.Chain, character.Head));
            Assert.AreEqual(2 * kPart, Clock(character.Chain).Remainder, 1e-4f, "Time goes on.");
            Assert.IsFalse(CameAlong(tail, character.Body), "Every chain has to be told.");

            character.Body.position += new Vector3(distance, 0f, 0f);
            YaspSimulation.Simulate(kPart * kStep);
            Assert.IsFalse(CameAlong(character.Chain, character.Head), "Only once.");
        }

        // A pause menu can put the character somewhere else.
        [Test]
        public void ItIsAlsoFoundWhileTimeStands()
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            character.Body.position += new Vector3(0.1f, 0f, 0f);
            YaspSimulation.Simulate(0f);
            Assert.IsFalse(Jumped(character.Chain, character.Head));
            character.Body.position += new Vector3(3f, 0f, 0f);
            YaspSimulation.Simulate(0f);
            Assert.IsTrue(CameAlong(character.Chain, character.Head));
        }

        [Test]
        public void ItIsAlsoFoundWhenSomethingIsAdded()
        {
            Character character = NewCharacter();
            YaspSimulation.Simulate(kStep);
            NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            character.Body.position += new Vector3(2.5f, 0f, 0f);
            YaspSimulation.Simulate(kPart * kStep);
            Assert.IsTrue(CameAlong(character.Chain, character.Head));
        }

        // Getting into a car. What counts is whether it is somewhere else, not what its local position is now.
        [Test]
        public void GettingAnotherParentIsOneWhenItIsFarAway([Values] bool staysInPlace)
        {
            Character character = NewCharacter();
            Transform seat = New("Seat", New("Car"));
            seat.parent.position = new Vector3(20f, 0f, 0f);
            YaspSimulation.Simulate(kStep);
            character.Body.SetParent(seat, staysInPlace);
            YaspSimulation.Simulate(kPart * kStep);
            Assert.AreEqual(!staysInPlace, Jumped(character.Chain, character.Head));
            Assert.AreEqual(kPart, Clock(character.Chain).Remainder, 1e-4f, "The chain goes on.");
            Assert.IsTrue(CameAlong(character.Chain, character.Head));
        }

        // The chain starts at another bone in the same frame as the teleport. It comes along from where its new root was, and isn't pulled
        // back from there.
        [Test]
        public void ANewRootComesAlongToo([Values] bool byItself)
        {
            Character still = NewCharacter("Still"), character = NewCharacter("Character");
            foreach (Character one in new[] { still, character })
            {
                one.Head.localRotation = quaternion.RotateZ(1.4f);
                one.Chain.Gravity = 0.5f;
                one.Chain.Sway = 0.6f;
                one.Chain.DetectTeleports = byItself;
            }
            for (int frame = 0; frame < 60; frame++)
            {
                // Still in that frame: without a jump, the parent of a new root counts as standing still.
                float time = frame < 30 ? frame : frame - 1;
                foreach (Character one in new[] { still, character }) one.Body.localPosition = new Vector3(math.sin(0.2f * time), 0f, 0f);
                if (frame == 30)
                {
                    still.Chain.Root = still.Hair[1];
                    character.Chain.Root = character.Hair[1];
                    character.Body.localPosition += new Vector3(40f, 0f, 20f);
                    if (!byItself) character.Chain.Teleport();
                }
                if (frame > 30) character.Body.localPosition += new Vector3(40f, 0f, 20f);
                YaspSimulation.Simulate(kStep);
                for (int i = 0; i < 2; i++) AssertSame(still.Hair[i].localRotation, character.Hair[i].localRotation, $"Frame {frame}, hair {i}:");
            }
        }

        private static bool Jumped(YaspComponent component, Transform obj) => Sim(component).Data.Jumped[Node(component, obj)];

        private static bool CameAlong(YaspChain chain, Transform parent) =>
            math.distance(Clock(chain).RootParent.Position + Sim(chain).Data.Origin, parent.position) < 1e-3f;
    }
}
