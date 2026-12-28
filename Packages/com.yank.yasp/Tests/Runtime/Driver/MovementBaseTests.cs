using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Tests.Driver
{
    // A character rides in a fast car that turns. Its hair swings as that of a twin on the ground that moves the same way relative to
    // where it stands. The head is turned, so that gravity bends the hair.
    public class MovementBaseTests : DriverFixture
    {
        // Far faster than a teleport.
        private const float kSpeed = 80f;

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ItIsNoneFromTheStart() => Assert.IsNull(NewHanging("Character").Chain.MovementBase);

        [Test]
        public void OnlyMovementOnTheBaseCounts([Values("Below the car", "Moved with the car")] string how, [Values] bool hasBase)
        {
            Transform car = New("Car");
            Character character = NewHanging("Character"), twin = NewHanging("Twin");
            twin.Body.position = new Vector3(0f, 0f, -50f);
            if (how == "Below the car") character.Body.SetParent(car, false);
            if (hasBase) YaspSimulation.SetMovementBase(character.Body, car);
            float largest = 0f;
            // Without a base, one that is slow enough not to teleport.
            float speed = hasBase ? kSpeed : 20f;
            for (int frame = 0; frame < 120; frame++)
            {
                float time = frame * kStep;
                car.localPosition = new Vector3(speed * time + 20f * time * time, 0.3f * math.sin(9f * time), 0f);
                car.localRotation = quaternion.RotateY(1.5f * time);
                Vector3 onCar = new Vector3(0.4f * math.sin(5f * time), 0f, 0.2f);
                twin.Body.localPosition = onCar + new Vector3(0f, 0f, -50f);
                if (how == "Below the car") character.Body.localPosition = onCar;
                else character.Body.SetPositionAndRotation(car.TransformPoint(onCar), car.localRotation);
                YaspSimulation.Simulate(kStep);
                for (int i = 0; i < 2; i++)
                {
                    float angle = Quaternion.Angle(twin.Hair[i].localRotation, character.Hair[i].localRotation);
                    largest = math.max(largest, angle);
                    if (hasBase) Assert.Less(angle, 0.2f, $"Frame {frame}, hair {i}");
                }
                if (hasBase && frame > 0) Assert.IsFalse(Jumped(character), $"Frame {frame}");
            }
            if (!hasBase) Assert.Greater(largest, 5f, "Without it, the car swings the hair.");
        }

        // Relative to the base. Also when the base itself teleports.
        [Test]
        public void TeleportsOnTheBase([Values] bool baseTeleports)
        {
            Transform car = New("Car");
            Character character = NewHanging("Character"), twin = NewHanging("Twin");
            character.Body.SetParent(car, false);
            character.Chain.MovementBase = car;
            for (int frame = 0; frame < 60; frame++)
            {
                car.localPosition = new Vector3(kSpeed * frame * kStep, 0f, 0f);
                bool jumps = frame == 40;
                if (jumps && baseTeleports) car.localPosition += new Vector3(0f, 0f, 500f);
                if (jumps && !baseTeleports) character.Body.localPosition = twin.Body.localPosition = new Vector3(3f, 0f, 0f);
                YaspSimulation.Simulate(kStep);
                Assert.AreEqual(jumps && !baseTeleports, Jumped(character), $"Frame {frame}");
                for (int i = 0; i < 2; i++) AssertSame(twin.Hair[i].localRotation, character.Hair[i].localRotation, $"Frame {frame}, hair {i}");
                if (jumps && baseTeleports) car.localPosition -= new Vector3(0f, 0f, 500f);
            }
        }

        // The car goes on at the same speed, also before and after. The bones don't jump when the character gets on, off and on again.
        [Test]
        public void GettingOnAndOffDoesNotJump([Values("Below the car", "Moved with the car")] string how)
        {
            Transform car = New("Car");
            Character character = NewHanging("Character");
            if (how == "Below the car") character.Body.SetParent(car, false);
            float largest = 0f;
            Quaternion last = default;
            for (int frame = 0; frame < 300; frame++)
            {
                car.localPosition = new Vector3(kSpeed * frame * kStep, 0f, 0f);
                if (how != "Below the car") character.Body.position = car.localPosition;
                if (frame == 120 || frame == 240) character.Chain.MovementBase = car;
                if (frame == 180) character.Chain.MovementBase = null;
                YaspSimulation.Simulate(kStep);
                if (frame > 100) largest = math.max(largest, Quaternion.Angle(last, character.Hair[0].localRotation));
                last = character.Hair[0].localRotation;
            }
            Assert.Less(largest, 0.05f);
        }

        // Straight from one base to another. Nothing moves, so neither does the hair.
        [Test]
        public void ChangingToAnotherBaseDoesNotJump([Values("Below the car", "Next to the car")] string how, [Values(1f, 100f)] float distance)
        {
            Transform road = New("Road"), car = New("Car", road), other = New("Other car", road);
            other.localPosition = new Vector3(distance, 0f, 0f);
            Character character = NewHanging("Character");
            if (how == "Below the car") character.Body.SetParent(car, false);
            character.Chain.MovementBase = car;
            Simulate(5f);
            Quaternion before = character.Hair[0].localRotation;
            if (how == "Below the car") character.Body.SetParent(other, true);
            character.Chain.MovementBase = other;
            float largest = 0f;
            for (int frame = 0; frame < 60; frame++)
            {
                YaspSimulation.Simulate(kStep);
                largest = math.max(largest, Quaternion.Angle(before, character.Hair[0].localRotation));
            }
            Assert.Less(largest, 0.1f);
            Assert.IsTrue(Sim(character.Chain).HasMovementBase(0));
        }

        // One car passes the other, and the character goes on with that one. The hair swings as that of a twin that got on it from the ground.
        // Only the air bends the hair of the twin a little while it runs next to the first car, so then they aren't exactly the same.
        [Test]
        public void ChangingBetweenMovingCars([Values("Below the car", "Next to the car")] string how, [Values(0f, 5f)] float speed)
        {
            Transform road = New("Road"), car = New("Car", road), other = New("Other car", road);
            Character character = NewHanging("Character"), twin = NewHanging("Twin");
            if (how == "Below the car") character.Body.SetParent(car, false);
            character.Chain.MovementBase = car;
            float largest = 0f;
            Quaternion before = default;
            for (int frame = -300; frame < 120; frame++)
            {
                float time = frame * kStep;
                car.localPosition = new Vector3(speed * time, 0f, 0f);
                other.localPosition = new Vector3(20f * time, 0f, 3f);
                Vector3 place = frame < 0 ? car.localPosition : other.localPosition - new Vector3(0f, 0f, 3f);
                if (frame == 0)
                {
                    if (how == "Below the car") character.Body.SetParent(other, true);
                    character.Chain.MovementBase = twin.Chain.MovementBase = other;
                    before = character.Hair[0].localRotation;
                }
                character.Body.position = place;
                twin.Body.position = place - new Vector3(0f, 0f, 50f);
                YaspSimulation.Simulate(kStep);
                if (frame < 0) continue;
                float allowed = speed == 0f ? 0.2f : 3f;
                for (int i = 0; i < 2; i++) AssertClose(twin.Hair[i].localRotation, character.Hair[i].localRotation, $"Frame {frame}, hair {i}", allowed);
                largest = math.max(largest, Quaternion.Angle(before, character.Hair[0].localRotation));
            }
            Assert.Greater(largest, 2f, "It has to swing.");
        }

        // The character starts again or is somewhere else in the frame where it changes cars. It is in the other car from then on, and the way of
        // that one doesn't count.
        [Test]
        public void JumpingFromOneCarToAnother([Values("Moved", "Teleport", "Reset", "Switched on again")] string how, [Values] bool isBelow)
        {
            Transform car = New("Car"), other = New("Other car");
            Character character = NewHanging("Character"), twin = NewHanging("Twin");
            if (isBelow) character.Body.SetParent(car, false);
            character.Chain.MovementBase = car;
            for (int frame = 0; frame < 120; frame++)
            {
                float time = frame * kStep;
                car.localPosition = new Vector3(5f * time, 0f, 0f);
                other.localPosition = new Vector3(20f * time, 0f, 100f);
                if (frame == 60)
                {
                    if (isBelow) character.Body.SetParent(other, false);
                    character.Chain.MovementBase = other;
                    foreach (YaspChain chain in new[] { character.Chain, twin.Chain })
                    {
                        if (how == "Teleport") chain.Teleport();
                        else if (how == "Reset") chain.ResetMotion();
                        else if (how == "Switched on again")
                        {
                            chain.enabled = false;
                            chain.enabled = true;
                        }
                    }
                }
                if (!isBelow) character.Body.position = (frame < 60 ? car : other).localPosition;
                YaspSimulation.Simulate(kStep);
                for (int i = 0; i < 2; i++) AssertClose(twin.Hair[i].localRotation, character.Hair[i].localRotation, $"Frame {frame}, hair {i}");
            }
        }

        // A base that is gone counts as none.
        [Test]
        public void ADeletedBaseIsNone()
        {
            Transform car = New("Car");
            Character character = NewHanging("Character");
            character.Chain.MovementBase = car;
            Simulate(0.2f);
            Object.DestroyImmediate(car.gameObject);
            Simulate(0.2f);
            Assert.IsFalse(Sim(character.Chain).HasMovementBase(0));
        }

        // Also when the character that moves it is simulated first.
        [Test]
        public void ABaseThatAnotherCharacterSwingsCountsFromBeforeTheFrame([Values] bool baseIsFirst)
        {
            Character first = NewHanging("First"), second = NewHanging("Second");
            Character rider = baseIsFirst ? second : first, carrier = baseIsFirst ? first : second;
            Transform seat = carrier.Hair[2];
            rider.Chain.MovementBase = seat;
            Simulate(0.1f);
            float farthest = 0f;
            for (int i = 0; i < 60; i++)
            {
                carrier.Head.localRotation = quaternion.RotateZ(1.4f + 0.5f * math.sin(0.3f * i));
                Vector3 before = seat.position;
                YaspSimulation.Simulate(kStep);
                farthest = math.max(farthest, (seat.position - before).magnitude);
                ChainRecord record = Sim(rider.Chain).Data.Chains[0];
                Assert.IsTrue(record.HasBase);
                AssertSame(before, record.Base.Position + Sim(rider.Chain).Data.Origin, $"Frame {i}");
            }
            Assert.Greater(farthest, 0.01f, "It moves in the frame.");
        }

        [Test]
        public void ForAWholeCharacter()
        {
            Transform car = New("Car");
            Character character = NewHanging("Character"), other = NewHanging("Other");
            Transform[] tail = NewLine(character.Body, "Tail 1", "Tail 2");
            var tailChain = tail[0].gameObject.AddComponent<YaspChain>();
            YaspSimulation.SetMovementBase(character.Body, car);
            Assert.AreEqual(car, character.Chain.MovementBase);
            Assert.AreEqual(car, tailChain.MovementBase);
            Assert.IsNull(other.Chain.MovementBase);
            YaspSimulation.SetMovementBase(character.Body, null);
            Assert.IsNull(character.Chain.MovementBase);
            Assert.Throws<System.ArgumentNullException>(() => YaspSimulation.SetMovementBase(null, car));
        }

        private Character NewHanging(string name)
        {
            Character character = NewCharacter(name);
            character.Head.localRotation = quaternion.RotateZ(1.4f);
            character.Chain.Gravity = 0.5f;
            character.Chain.Sway = 0.5f;
            return character;
        }

        private static void Simulate(float seconds)
        {
            for (int frame = 0; frame < seconds / kStep; frame++) YaspSimulation.Simulate(kStep);
        }

        private static void AssertClose(Quaternion expected, Quaternion actual, string what, float degrees = 0.2f) =>
            Assert.Less(Quaternion.Angle(expected, actual), degrees, what);

        private static bool Jumped(Character character) => Sim(character.Chain).Data.Jumped[Node(character.Chain, character.Head)];
    }
}
