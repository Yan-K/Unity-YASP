using System.Collections;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // A hand that holds the closest bone while Grabbing is on. The hair stands up from y = 2.5 to 4.5, one meter for each bone.
    public class GrabberTests : DriverFixture
    {
        private static readonly Vector3 kNearTop = new Vector3(0.05f, 4.45f, 0f);
        private static readonly Vector3 kAside = new Vector3(1f, 4f, 0f);

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ItHoldsNothingFromTheStart()
        {
            YaspGrabber hand = NewHand(kNearTop);
            Assert.AreEqual(0.1f, hand.Radius);
            Assert.IsFalse(hand.Grabbing);
            Grabbable();
            Simulate(1);
            Assert.IsNull(hand.Held);
        }

        [Test]
        public void SwitchingGrabbingOnHoldsTheClosestBone()
        {
            Character character = Grabbable();
            YaspGrabber hand = NewHand(kNearTop);
            Simulate(1);
            hand.Grabbing = true;
            Assert.IsNull(hand.Held, "Only at the next simulation.");
            Simulate(1);
            Assert.AreSame(character.Hair[2], hand.Held.Bone);
            Assert.IsTrue(character.Chain.IsGrabbed);
        }

        [Test]
        public void TheBoneKeepsItsPlaceNextToTheHand()
        {
            Character character = Grabbable();
            YaspGrabber hand = NewHand(kNearTop);
            hand.Grab();
            Simulate(1);
            hand.transform.position = kNearTop + kAside - character.Hair[2].position;
            Simulate(60);
            Assert.Less(Vector3.Distance(kAside, character.Hair[2].position), 0.01f);

            // Turning the hand turns the place too.
            hand.transform.localRotation = quaternion.RotateZ(math.PI);
            Simulate(1);
            AssertSame(hand.transform.position + (hand.transform.position - kAside), hand.Held.Position);
        }

        [Test]
        public void OnlyBonesInReachAreGrabbed()
        {
            Character character = Grabbable();
            YaspGrabber hand = NewHand(new Vector3(0.3f, 4.45f, 0f));
            hand.Grab();
            Simulate(1);
            Assert.IsNull(hand.Held);

            // Coming closer later isn't enough.
            hand.transform.position = kNearTop;
            Simulate(1);
            Assert.IsNull(hand.Held);
            Assert.IsFalse(character.Chain.IsGrabbed);
            hand.Release();
            Simulate(1);
            hand.Grab();
            Simulate(1);
            Assert.IsNotNull(hand.Held);
        }

        // The chain hasn't run yet then, so the hand looks once more a frame later. Without Reset On Disable, the bones already swing back.
        [Test]
        public void AChainCanBeSwitchedOnInTheSameFrame([Values] bool resets)
        {
            Character character = Grabbable();
            character.Chain.ResetOnDisable = resets;
            character.Chain.ReturnStrength = 0.05f;
            character.Chain.Grab(character.Hair[2], kAside);
            Simulate(60);
            int grabs = 0, releases = 0;
            character.Chain.enabled = false;
            Simulate(3);
            character.Chain.Grabbed += _ => grabs++;
            character.Chain.Released += _ => releases++;
            Vector3 stopped = character.Hair[2].position;
            Assert.Less(Vector3.Distance(resets ? new Vector3(0f, 4.5f, 0f) : kAside, stopped), 0.02f);

            YaspGrabber hand = NewHand(stopped);
            character.Chain.enabled = true;
            hand.Grab();
            Simulate(2);
            Assert.IsNotNull(hand.Held);
            Assert.AreSame(character.Hair[2], hand.Held.Bone);
            hand.transform.position += new Vector3(-0.8f, 3.8f, 0f) - hand.Held.Position;
            Simulate(60);
            Assert.Less(Vector3.Distance(new Vector3(-0.8f, 3.8f, 0f), character.Hair[2].position), 0.01f);
            Assert.AreEqual(1, grabs);
            Assert.AreEqual(0, releases);

            hand.Release();
            Simulate(600);
            Assert.AreEqual(1, releases);
            Assert.IsFalse(character.Chain.IsGrabbed);
            AssertSame(new Vector3(0f, 4.5f, 0f), character.Hair[2].position);
        }

        // For example a leash with its handle.
        [Test]
        public void AHandCanBeSwitchedOnTogetherWithItsChain()
        {
            Character character = NewCharacter();
            Transform leash = New("Leash", character.Body);
            leash.localPosition = new Vector3(3f, 0f, 0f);
            leash.gameObject.SetActive(false);
            Transform[] rope = NewLine(leash, "Rope 1", "Rope 2");
            rope[0].gameObject.AddComponent<YaspChain>().CanBeGrabbed = true;
            YaspGrabber hand = NewHand(rope[1].position);
            hand.transform.SetParent(leash, true);
            hand.Grab();
            Simulate(1);
            for (int i = 0; i < 2; i++)
            {
                leash.gameObject.SetActive(true);
                Simulate(2);
                Assert.IsNotNull(hand.Held, $"Time {i}");
                Assert.AreSame(rope[1], hand.Held.Bone);
                leash.gameObject.SetActive(false);
                Assert.IsNull(hand.Held);
                Simulate(1);
            }
        }

        [Test]
        public void ItOnlyLooksOnceMoreForAChainThatWasSwitchedOn()
        {
            Character character = Grabbable();
            Simulate(1);
            character.Chain.enabled = false;
            Simulate(1);
            YaspGrabber hand = NewHand(new Vector3(0.3f, 4.45f, 0f));
            character.Chain.enabled = true;
            hand.Grab();
            Simulate(2);
            hand.transform.position = kNearTop;
            Simulate(2);
            Assert.IsNull(hand.Held);
        }

        [Test]
        public void ChainsThatCantBeGrabbedAreLeftOut()
        {
            Character character = NewCharacter();
            YaspGrabber hand = NewHand(kNearTop);
            hand.Grab();
            Simulate(1);
            Assert.IsNull(hand.Held);
            Assert.IsFalse(character.Chain.IsGrabbed);
        }

        [Test]
        public void SwitchingGrabbingOffLetsGo([Values("Release", "Grabbing", "ReleaseAndPose")] string how)
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            YaspGrabber hand = NewHand(kNearTop);
            hand.Grab();
            Simulate(1);
            ChainGrab held = hand.Held;
            hand.transform.position = kNearTop + kAside - character.Hair[2].position;
            Simulate(60);
            if (how == "Release") hand.Release();
            else if (how == "Grabbing") hand.Grabbing = false;
            else hand.ReleaseAndPose();
            Assert.IsTrue(held.IsHeld, "Only at the next simulation.");
            Simulate(1);
            Assert.IsFalse(held.IsHeld);
            Assert.IsNull(hand.Held);
            Assert.AreEqual(how == "ReleaseAndPose", character.Chain.IsPosed);
            Simulate(300);
            Assert.Less(Vector3.Distance(how == "ReleaseAndPose" ? kAside : new Vector3(0f, 4.5f, 0f), character.Hair[2].position), 0.02f);
        }

        [Test]
        public void SwitchingTheHandOffLetsGo([Values(false, true)] bool delete)
        {
            Character character = Grabbable();
            YaspGrabber hand = NewHand(kNearTop);
            hand.Grab();
            Simulate(1);
            ChainGrab held = hand.Held;
            if (delete) Object.DestroyImmediate(hand.gameObject);
            else hand.enabled = false;
            Assert.IsFalse(held.IsHeld);
            Simulate(1);
            Assert.IsFalse(character.Chain.IsGrabbed);
            if (delete) return;

            // Grabbing is still on, but that was before.
            hand.enabled = true;
            Simulate(1);
            Assert.IsNotNull(hand.Held);
        }

        // It would follow itself.
        [Test]
        public void ItLeavesOutChainsThatMoveIt()
        {
            Character character = Grabbable();
            Character other = Grabbable("Other");
            other.Body.position = new Vector3(0.1f, 0f, 0f);
            YaspGrabber hand = NewHand(kNearTop);
            hand.transform.SetParent(character.Hair[2], true);
            hand.Grab();
            Simulate(1);
            Assert.AreSame(other.Chain, hand.Held.Chain);
        }

        [Test]
        public void ItGrabsOtherCharacters()
        {
            Character character = Grabbable();
            Character other = NewCharacter("Other");
            other.Body.position = new Vector3(3f, 0f, 0f);
            YaspGrabber hand = NewHand(kNearTop);
            hand.transform.SetParent(other.Head, true);
            hand.Grab();
            Simulate(1);
            Assert.AreSame(character.Chain, hand.Held.Chain);
        }

        [Test]
        public void TwoHandsHoldOneChain()
        {
            Character character = Grabbable();
            character.Chain.GrabFollow = 1f;
            YaspGrabber middle = NewHand(new Vector3(0.05f, 3.5f, 0f)), end = NewHand(kNearTop);
            middle.Grab();
            end.Grab();
            Simulate(1);
            Assert.AreSame(character.Hair[1], middle.Held.Bone);
            Assert.AreSame(character.Hair[2], end.Held.Bone);
            middle.transform.position += new Vector3(0.6f, -0.2f, 0f);
            end.transform.position += new Vector3(1.6f, -1.2f, 0f);
            Simulate(60);
            Assert.Less(Vector3.Distance(new Vector3(0.6f, 3.3f, 0f), character.Hair[1].position), 0.01f);
            Assert.Less(Vector3.Distance(new Vector3(1.6f, 3.3f, 0f), character.Hair[2].position), 0.01f);
        }

        // An animation of Grabbing writes it in every frame.
        [Test]
        public void GrabbingTheWholeTimeGrabsOnce()
        {
            Character character = Grabbable();
            YaspGrabber hand = NewHand(kNearTop);
            int grabs = 0;
            character.Chain.Grabbed += _ => grabs++;
            for (int frame = 0; frame < 10; frame++)
            {
                hand.Grabbing = true;
                Simulate(1);
            }
            Assert.AreEqual(1, grabs);
        }

        [Test]
        public void TheSimulationGoesWhereTheHandIsNow()
        {
            Character character = Grabbable();
            character.Chain.GrabFollow = 1f;
            YaspGrabber hand = NewHand(kNearTop);
            hand.Grab();
            Simulate(30);
            Vector3 before = character.Hair[2].position;
            hand.transform.position += new Vector3(0.5f, -0.25f, 0f);
            Simulate(1);
            Assert.Greater(Vector3.Distance(before, character.Hair[2].position), 0.4f);
        }

        // An animation or LateUpdate moves the hand, and the bone is there in the same frame.
        [UnityTest]
        public IEnumerator AMovingHandIsntLate()
        {
            Settings.Timing = SimulationTiming.AfterLateUpdate;
            Character character = Grabbable();
            character.Chain.GrabFollow = 1f;
            YaspGrabber hand = NewHand(kNearTop);
            hand.Grab();
            // YASP is only in the player loop from the next frame on.
            yield return null;
            yield return null;
            Vector3 offset = hand.Held.Position - hand.transform.position;
            float time = 0f;
            NewScript().OnLateUpdate = () => hand.transform.position = kNearTop + new Vector3(0.3f * Mathf.Sin(time += 0.1f), 0f, 0f);
            int checks = 0;
            YaspSimulation.AfterSimulate += () =>
            {
                Assert.IsTrue(Sim(character.Chain).TryGetGrab(0, Node(character.Chain, character.Hair[2]), out float3 target));
                AssertSame(hand.transform.position + offset, target);
                checks++;
            };
            for (int i = 0; i < 5; i++) yield return null;
            Assert.GreaterOrEqual(checks, 4);
        }

        private Character Grabbable(string name = "Body")
        {
            Character character = NewCharacter(name);
            character.Chain.CanBeGrabbed = true;
            return character;
        }

        private YaspGrabber NewHand(Vector3 position)
        {
            Transform hand = New("Hand");
            hand.position = position;
            return hand.gameObject.AddComponent<YaspGrabber>();
        }

        private static void Simulate(int frames)
        {
            for (int i = 0; i < frames; i++) YaspSimulation.Simulate(kStep);
        }
    }
}
