using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Tests.Driver
{
    // The example in SyncExample.cs, with two characters for two computers.
    public class SyncTests : DriverFixture
    {
        private static readonly Vector3 kAside = new Vector3(1f, 4f, 0f);

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void AnotherComputerShowsTheSameHandsAndPoses()
        {
            Character owner = Interactive("Owner"), shown = Interactive("Shown");
            shown.Body.position = new Vector3(5f, 0f, 2f);
            var reader = new ChainSync(owner.Chain);
            var applier = new ChainSync(shown.Chain);
            ChainMessage message = reader.Read();

            ChainGrab grab = owner.Chain.Grab(owner.Hair[2], kAside);
            Frames(120, reader, applier, ref message);
            Assert.IsTrue(shown.Chain.IsGrabbed);
            AssertSameShape(owner, shown, "Held:");

            grab.ReleaseAndPose();
            Frames(300, reader, applier, ref message);
            Assert.IsFalse(shown.Chain.IsGrabbed);
            Assert.IsTrue(shown.Chain.IsPosed);
            AssertSameShape(owner, shown, "Posed:");

            owner.Chain.ClearPose();
            Frames(300, reader, applier, ref message);
            Assert.IsFalse(shown.Chain.IsPosed);
            AssertSameShape(owner, shown, "Cleared:");
        }

        // Each computer simulates, and the message of the owner gets to the other one before its next frame.
        private static void Frames(int count, ChainSync reader, ChainSync applier, ref ChainMessage message)
        {
            for (int i = 0; i < count; i++)
            {
                applier.Apply(message);
                YaspSimulation.Simulate(kStep);
                message = reader.Read();
            }
        }

        private Character Interactive(string name)
        {
            Character character = NewCharacter(name);
            character.Chain.CanBeGrabbed = true;
            character.Chain.CanBePosed = true;
            return character;
        }

        private static void AssertSameShape(Character owner, Character shown, string what)
        {
            for (int i = 0; i < owner.Hair.Length; i++) AssertSame(owner.Hair[i].localRotation, shown.Hair[i].localRotation, $"{what} hair {i}:");
        }
    }
}
