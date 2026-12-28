using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // Holding chains from scripts. The hair stands up from y = 2.5 to 4.5, one meter for each bone, and only moves when it is held.
    public class GrabTests : DriverFixture
    {
        // To the side, where the end of the hair can get.
        private static readonly Vector3 kAside = new Vector3(1f, 4f, 0f);
        private static readonly Vector3 kTop = new Vector3(0f, 4.5f, 0f);

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void NothingCanBeGrabbedOrPosedFromTheStart()
        {
            YaspChain chain = NewCharacter().Chain;
            Assert.IsFalse(chain.CanBeGrabbed);
            Assert.IsFalse(chain.CanBePosed);
            Assert.AreEqual(0.5f, chain.GrabFollow);
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(YaspSimulation.TryGrab(kTop, 1f, out ChainGrab grab));
            Assert.IsNull(grab);
            Assert.IsNull(chain.Grab(chain.transform, kAside));
            Assert.IsFalse(chain.IsGrabbed);
        }

        [Test]
        public void GrabFollowStaysBetween0And1()
        {
            YaspChain chain = NewCharacter().Chain;
            chain.GrabFollow = 2f;
            Assert.AreEqual(1f, chain.GrabFollow);
            chain.GrabFollow = float.NaN;
            Assert.AreEqual(0f, chain.GrabFollow);
        }

        [Test]
        public void APointGrabsTheClosestJoint()
        {
            Character character = Grabbable();
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(YaspSimulation.TryGrab(new Vector3(0.05f, 4.4f, 0f), 0.2f, out ChainGrab grab));
            Assert.AreSame(character.Chain, grab.Chain);
            Assert.AreSame(character.Hair[2], grab.Bone);
            Assert.IsFalse(grab.AtTip);
            Assert.IsTrue(grab.IsHeld);
            AssertSame(kTop, grab.Position, "It stays where it is:");
            Assert.IsTrue(character.Chain.IsGrabbed);
            Assert.IsFalse(YaspSimulation.TryGrab(new Vector3(0.5f, 4.4f, 0f), 0.2f, out _), "Too far away.");
        }

        [Test]
        public void ARayGrabsTheFirstBoneOnIt()
        {
            Character character = Grabbable();
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(YaspSimulation.TryGrab(new Ray(new Vector3(5f, 3.4f, 0f), Vector3.left), 0.1f, out ChainGrab grab));
            Assert.AreSame(character.Hair[1], grab.Bone);
            Assert.IsFalse(YaspSimulation.TryGrab(new Ray(new Vector3(5f, 3.4f, 0f), Vector3.right), 0.1f, out _), "It is behind the ray.");
        }

        [Test]
        public void TheEndOfALastBoneCanBeHeld()
        {
            Character character = Grabbable();
            character.Chain.TipOffset = new Vector3(0f, 1f, 0f);
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(YaspSimulation.TryGrab(new Vector3(0f, 5.5f, 0f), 0.1f, out ChainGrab grab));
            Assert.AreSame(character.Hair[2], grab.Bone);
            Assert.IsTrue(grab.AtTip);
            grab.MoveTo(new Vector3(1f, 5f, 0f));
            Simulate(60);
            Assert.Less(Vector3.Distance(new Vector3(1f, 5f, 0f), character.Hair[2].TransformPoint(character.Chain.TipOffset)), 0.01f);
        }

        [Test]
        public void TheJointGoesWhereTheHandIs([Values(0f, 0.5f, 1f)] float follow)
        {
            Character character = Grabbable();
            character.Chain.GrabFollow = follow;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Assert.IsNotNull(grab);
            Simulate(follow > 0f ? 60 : 600);
            Assert.Less(Vector3.Distance(kAside, character.Hair[2].position), 0.01f);
            grab.MoveTo(kTop);
            Simulate(follow > 0f ? 60 : 600);
            Assert.Less(Vector3.Distance(kTop, character.Hair[2].position), 0.01f);
        }

        [Test]
        public void MoreFollowGetsThereSooner()
        {
            Character slow = Grabbable("Slow"), fast = Grabbable("Fast");
            slow.Chain.GrabFollow = 0.1f;
            fast.Chain.GrabFollow = 0.9f;
            slow.Chain.Grab(slow.Hair[2], kAside);
            fast.Chain.Grab(fast.Hair[2], kAside);
            Simulate(3);
            Assert.Less(Vector3.Distance(kAside, fast.Hair[2].position), Vector3.Distance(kAside, slow.Hair[2].position));
        }

        [Test]
        public void LettingGoSwingsBack()
        {
            Character character = Grabbable();
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(60);
            grab.Release();
            Assert.IsFalse(grab.IsHeld);
            Assert.IsFalse(character.Chain.IsGrabbed);
            grab.MoveTo(kTop + Vector3.right);
            AssertSame(kAside, grab.Position, "Nothing happens after letting go:");
            Simulate(300);
            AssertSame(kTop, character.Hair[2].position);
        }

        [Test]
        public void ItCanBeAnyBoneOfTheChainOnly()
        {
            Character character = Grabbable();
            int events = 0;
            character.Chain.Grabbed += _ => events++;
            character.Chain.Released += _ => events++;
            Assert.IsNull(character.Chain.Grab(character.Head, kAside), "Before the first simulation.");
            YaspSimulation.Simulate(kStep);
            Assert.IsNull(character.Chain.Grab(character.Head, kAside));
            YaspSimulation.Simulate(kStep);
            Assert.AreEqual(0, events);
            Assert.Throws<System.ArgumentNullException>(() => character.Chain.Grab(null, kAside));
            Assert.Throws<System.ArgumentException>(() => character.Chain.Grab(character.Hair[2], new Vector3(float.NaN, 0f, 0f)));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => YaspSimulation.TryGrab(kTop, -1f, out _));
        }

        [Test]
        public void EventsComeAfterTheSimulation()
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            var log = new List<string>();
            character.Chain.Grabbed += grab => log.Add($"grabbed {grab.Bone.name} {Sim(character.Chain).IsGrabbed(ChainIndex(character.Chain))} {character.Chain.Outputs.IsGrabbed}");
            character.Chain.Released += grab => log.Add($"released {grab.Bone.name} {character.Chain.Outputs.IsGrabbed}");
            character.Chain.Posed += chain => log.Add($"posed {chain.IsPosed} {chain.Outputs.IsPosed}");
            character.Chain.PoseCleared += chain => log.Add($"cleared {chain.IsPosed} {chain.Outputs.IsPosed}");
            YaspSimulation.AfterSimulate += () => log.Add("after");

            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Assert.IsEmpty(log);
            YaspSimulation.Simulate(kStep);
            grab.ReleaseAndPose();
            Assert.IsTrue(character.Chain.IsPosed);
            YaspSimulation.Simulate(kStep);
            character.Chain.ClearPose();
            Assert.IsFalse(character.Chain.IsPosed);
            YaspSimulation.Simulate(kStep);
            CollectionAssert.AreEqual(new[] { "grabbed Hair 3 True True", "after", "released Hair 3 False", "posed True True", "after", "cleared False False", "after" }, log);
        }

        // Building the character again makes new outputs, which don't know anything yet.
        [Test]
        public void OutputsStillSayItAfterARebuild([Values] bool poses)
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            YaspSimulation.Simulate(kStep);
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            YaspSimulation.Simulate(kStep);
            void BuildAgain()
            {
                LiveBlock block = Driver.FindBlock(character.Chain);
                character.Chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() };
                YaspSimulation.Simulate(kStep);
                Assert.AreNotSame(block, Driver.FindBlock(character.Chain));
            }
            BuildAgain();
            Assert.IsTrue(character.Chain.Outputs.IsGrabbed);
            Assert.IsFalse(character.Chain.Outputs.IsPosed);
            if (poses) grab.ReleaseAndPose();
            else grab.Release();
            for (int i = 0; i < 2; i++)
            {
                YaspSimulation.Simulate(kStep);
                Assert.IsFalse(character.Chain.Outputs.IsGrabbed);
                Assert.AreEqual(poses, character.Chain.Outputs.IsPosed);
            }
            BuildAgain();
            Assert.IsFalse(character.Chain.Outputs.IsGrabbed);
            Assert.AreEqual(poses, character.Chain.Outputs.IsPosed);
            character.Chain.ClearPose();
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(character.Chain.Outputs.IsPosed);
        }

        [Test]
        public void OutputsSayWhatTheLastSimulationDid()
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            YaspSimulation.Simulate(kStep);
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Assert.IsFalse(character.Chain.Outputs.IsGrabbed);
            YaspSimulation.Simulate(kStep);
            Assert.IsTrue(character.Chain.Outputs.IsGrabbed);
            Assert.IsFalse(character.Chain.Outputs.IsPosed);
            grab.ReleaseAndPose();
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(character.Chain.Outputs.IsGrabbed);
            Assert.IsTrue(character.Chain.Outputs.IsPosed);
            character.Chain.ClearPose();
            YaspSimulation.Simulate(kStep);
            Assert.IsFalse(character.Chain.Outputs.IsPosed);
        }

        [Test]
        public void AnotherHandTakesTheSameJoint()
        {
            Character character = Grabbable();
            var released = new List<ChainGrab>();
            character.Chain.Released += released.Add;
            ChainGrab first = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(10);
            ChainGrab second = character.Chain.Grab(character.Hair[2], kTop);

            // From where the first one was, without a jump within the frame.
            SimData data = Sim(character.Chain).Data;
            int joint = 0;
            while (data.Joints[joint].Node != Node(character.Chain, character.Hair[2])) joint++;
            AssertSame(kAside, data.Grabs[joint].StepTarget + data.Origin, "Last step:");
            AssertSame(kTop, data.Grabs[joint].Target + data.Origin, "Now:");
            Assert.IsFalse(first.IsHeld);
            Assert.IsTrue(second.IsHeld);
            Assert.IsTrue(character.Chain.IsGrabbed);
            Simulate(1);
            CollectionAssert.AreEqual(new[] { first }, released);
            Assert.IsTrue(Sim(character.Chain).TryGetGrab(ChainIndex(character.Chain), Node(character.Chain, character.Hair[2]), out float3 target));
            AssertSame(kTop, target);
        }

        [Test]
        public void TwoHandsHoldTheSameChain()
        {
            Character character = Grabbable();
            character.Chain.GrabFollow = 1f;
            ChainGrab middle = character.Chain.Grab(character.Hair[1], new Vector3(0.6f, 3.3f, 0f));
            ChainGrab end = character.Chain.Grab(character.Hair[2], new Vector3(1.6f, 3.3f, 0f));
            Simulate(60);
            Assert.IsTrue(middle.IsHeld && end.IsHeld);
            var grabs = new List<ChainGrab>();
            character.Chain.GetGrabs(grabs);
            CollectionAssert.AreEqual(new[] { middle, end }, grabs);
            Assert.Less(Vector3.Distance(character.Hair[1].position, middle.Position), 0.01f);
            Assert.Less(Vector3.Distance(character.Hair[2].position, end.Position), 0.01f);
        }

        [Test]
        public void ItHoldsOnWhenTheChainIsBuiltAgain()
        {
            Character character = Grabbable();
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(10);
            object before = Driver.FindBlock(character.Chain);
            character.Chain.Colliders = new[] { New("Ball").gameObject.AddComponent<YaspCollider>() };
            character.Chain.Colliders[0].transform.position = new Vector3(0f, -10f, 0f);
            Simulate(60);
            Assert.AreNotSame(before, Driver.FindBlock(character.Chain));
            Assert.IsTrue(grab.IsHeld);
            Assert.Less(Vector3.Distance(kAside, character.Hair[2].position), 0.01f);
        }

        // The root starts again then, and so does everything that held it.
        [Test]
        public void ItHoldsOnWhenTheRootGetsAnotherParent()
        {
            Character character = Grabbable();
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(10);
            Transform hat = New("Hat", character.Head);
            character.Hair[0].SetParent(hat, true);
            Simulate(60);
            Assert.IsTrue(grab.IsHeld);
            Assert.Less(Vector3.Distance(kAside, character.Hair[2].position), 0.01f);
        }

        [Test]
        public void ItHoldsOnWhenTheCharacterGetsAnotherParent()
        {
            Character character = Grabbable();
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(10);
            character.Body.SetParent(New("Room"), true);
            Simulate(60);
            Assert.IsTrue(grab.IsHeld);
            Assert.Less(Vector3.Distance(kAside, character.Hair[2].position), 0.01f);
        }

        [Test]
        public void SwitchingTheChainOffLetsGo()
        {
            Character character = Grabbable();
            var released = new List<ChainGrab>();
            character.Chain.Released += released.Add;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(10);
            character.Chain.enabled = false;
            Assert.IsFalse(grab.IsHeld);
            Assert.IsFalse(character.Chain.IsGrabbed);
            Assert.IsNull(character.Chain.Grab(character.Hair[2], kAside));
            Simulate(1);
            CollectionAssert.AreEqual(new[] { grab }, released);
            character.Chain.enabled = true;
            Simulate(300);
            Assert.IsFalse(character.Chain.IsGrabbed);
            AssertFinite(character);
        }

        [Test]
        public void SwitchingTheBoneOffLetsGo([Values(0, 10)] int framesBefore, [Values(1, 2)] int bone)
        {
            Character character = Grabbable();
            var released = new List<ChainGrab>();
            character.Chain.Released += released.Add;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(framesBefore);
            character.Hair[bone].gameObject.SetActive(false);
            Simulate(1);
            Assert.IsFalse(grab.IsHeld);
            Assert.IsFalse(character.Chain.IsGrabbed);
            Simulate(1);
            CollectionAssert.AreEqual(new[] { grab }, released);
        }

        // Things that are switched off hang below many bones, and can be the closest ones.
        [Test]
        public void ABoneThatIsOffAlreadyCanBeHeld()
        {
            Character character = Grabbable();
            character.Hair[2].gameObject.SetActive(false);
            Simulate(1);
            Assert.IsTrue(YaspSimulation.TryGrab(kTop, 0.1f, out ChainGrab grab));
            Assert.AreSame(character.Hair[2], grab.Bone);
            Simulate(10);
            Assert.IsTrue(grab.IsHeld);
            character.Hair[2].gameObject.SetActive(true);
            Simulate(10);
            Assert.IsTrue(grab.IsHeld);
            character.Hair[2].gameObject.SetActive(false);
            Simulate(1);
            Assert.IsFalse(grab.IsHeld);
        }

        [Test]
        public void SwitchingCanBeGrabbedOffLetsGo()
        {
            Character character = Grabbable();
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(10);
            character.Chain.CanBeGrabbed = false;
            Simulate(1);
            Assert.IsFalse(grab.IsHeld);
            Assert.IsFalse(Sim(character.Chain).IsGrabbed(ChainIndex(character.Chain)));
        }

        // The hand stays where it is.
        [Test]
        public void ATeleportDoesntTearTheChain([Values(false, true)] bool detected)
        {
            Character character = Grabbable();
            character.Chain.DetectTeleports = detected;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(30);
            character.Body.position += new Vector3(100f, 0f, 50f);
            if (!detected) character.Chain.Teleport();
            for (int frame = 0; frame < 60; frame++)
            {
                Simulate(1);
                AssertFinite(character);
                Assert.LessOrEqual(Vector3.Distance(character.Hair[0].position, character.Hair[2].position), 2.001f);
            }
            Assert.IsTrue(grab.IsHeld);
            grab.Release();
            Simulate(300);
            AssertSame(kTop + new Vector3(100f, 0f, 50f), character.Hair[2].position);
        }

        [Test]
        public void ADeletedChainHasNoPose()
        {
            // Without another one, the simulation would end.
            Grabbable("Other");
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(10);
            grab.ReleaseAndPose();
            YaspChain chain = character.Chain;
            Assert.IsTrue(Driver.Hands.IsPosed(chain));
            Object.DestroyImmediate(chain);
            Assert.IsFalse(Driver.Hands.IsPosed(chain));
        }

        [Test]
        public void DeletingLetsGo([Values("Chain", "Bone", "Character")] string what)
        {
            Character other = Grabbable("Other");
            Character character = Grabbable();
            var released = new List<ChainGrab>();
            character.Chain.Released += released.Add;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            ChainGrab stays = other.Chain.Grab(other.Hair[2], kAside);
            Simulate(10);
            Object.DestroyImmediate(what == "Chain" ? character.Chain : what == "Bone" ? (Object)character.Hair[2].gameObject : character.Body.gameObject);
            Simulate(1);
            Assert.IsFalse(grab.IsHeld);
            CollectionAssert.AreEqual(new[] { grab }, released);
            Assert.IsTrue(stays.IsHeld);
            if (what == "Bone") Assert.IsFalse(Sim(character.Chain).IsGrabbed(ChainIndex(character.Chain)));
        }

        // Nothing is left to simulate then, but scripts still wait for the hand to let go.
        [Test]
        public void DeletingTheLastOneLetsGo([Values("Chain", "Character")] string what, [Values(0, 10)] int framesBefore)
        {
            Character character = Grabbable();
            var log = new List<string>();
            character.Chain.Grabbed += _ => log.Add("grabbed");
            character.Chain.Released += _ => log.Add("released");
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(framesBefore);
            Object.DestroyImmediate(what == "Chain" ? character.Chain : (Object)character.Body.gameObject);
            Assert.IsFalse(grab.IsHeld);
            CollectionAssert.DoesNotContain(log, "released", "Only after the next simulation.");
            for (int i = 0; i < 2; i++)
            {
                Simulate(1);
                CollectionAssert.AreEqual(new[] { "grabbed", "released" }, log);
            }
        }

        [Test]
        public void AnotherSimulationDoesntHearAboutTheLastOne()
        {
            Character character = Grabbable();
            int released = 0;
            character.Chain.Released += _ => released++;
            character.Chain.Grab(character.Hair[2], kAside);
            Simulate(10);
            Object.DestroyImmediate(character.Body.gameObject);
            YaspSimulation.ReplaceDriver(null);
            YaspSimulation.StartDriver().Settings = Settings;
            Simulate(2);
            Assert.AreEqual(0, released);
        }

        [Test]
        public void EventsCanAddAndDeleteCharacters()
        {
            Character first = Grabbable("First"), second = null, third = null;
            var log = new List<string>();
            first.Chain.Released += _ =>
            {
                log.Add("first released");
                second = Grabbable("Second");
                second.Chain.Grabbed += grab => log.Add("second grabbed");
                second.Chain.Released += grab =>
                {
                    log.Add("second released");
                    third = Grabbable("Third");
                };
                second.Chain.Grab(second.Hair[2], kAside);
                Object.DestroyImmediate(second.Body.gameObject);
            };
            first.Chain.Grab(first.Hair[2], kAside);
            Simulate(10);
            Object.DestroyImmediate(first.Body.gameObject);
            Simulate(1);
            CollectionAssert.AreEqual(new[] { "first released" }, log);
            Simulate(1);
            CollectionAssert.AreEqual(new[] { "first released", "second grabbed", "second released" }, log);
            ChainGrab held = third.Chain.Grab(third.Hair[2], kAside);
            Simulate(60);
            Assert.IsTrue(held.IsHeld);
            Assert.Less(Vector3.Distance(kAside, third.Hair[2].position), 0.01f);
            Assert.AreEqual(3, log.Count);
        }

        [Test]
        public void HoldingOnlyTheRootLeavesNoPose()
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            int released = 0, posed = 0;
            character.Chain.Released += _ => released++;
            character.Chain.Posed += _ => posed++;
            ChainGrab grab = character.Chain.Grab(character.Hair[0], kAside);
            Simulate(10);
            grab.ReleaseAndPose();
            Assert.IsFalse(character.Chain.IsPosed);
            Simulate(2);
            Assert.AreEqual(1, released);
            Assert.AreEqual(0, posed);
        }

        [Test]
        public void ADeletedBoneHasNoPose([Values] bool hasBranch)
        {
            Character character = Grabbable();
            if (hasBranch) NewLine(character.Hair[0], "Side 1", "Side 2");
            PoseSecondBone(character);
            Object.DestroyImmediate(character.Hair[1].gameObject);
            Simulate(2);
            AssertPosed(false, character.Chain);
        }

        [Test]
        public void ABoneThatComesBackStillHasItsPose()
        {
            Character character = Grabbable();
            NewLine(character.Hair[0], "Side 1", "Side 2");
            PoseSecondBone(character);
            character.Chain.Ignored = new[] { character.Hair[1] };
            Simulate(2);
            AssertPosed(false, character.Chain);
            character.Chain.Ignored = null;
            Simulate(2);
            AssertPosed(true, character.Chain);
        }

        [Test]
        public void LosingAllPosedBonesClearsThePose([Values] bool hasBranch, [Values] bool isDeleted)
        {
            Character character = Grabbable();
            if (hasBranch) NewLine(character.Hair[0], "Side 1", "Side 2");
            PoseSecondBone(character);
            var log = new List<string>();
            character.Chain.PoseCleared += chain => log.Add($"cleared {chain.IsPosed} {chain.Outputs.IsPosed}");
            YaspSimulation.AfterSimulate += () => log.Add("after");
            if (isDeleted) Object.DestroyImmediate(character.Hair[1].gameObject);
            else character.Chain.Ignored = new[] { character.Hair[1] };
            Assert.IsEmpty(log, "Only after the next simulation.");
            Simulate(2);
            CollectionAssert.AreEqual(new[] { "cleared False False", "after", "after" }, log);

            // Not again when the character is built again, or by a script.
            character.Chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() };
            Simulate(2);
            character.Chain.ClearPose();
            Simulate(1);
            Assert.AreEqual(1, log.FindAll(entry => entry != "after").Count);
        }

        [Test]
        public void ThePoseIsOnlyClearedWithTheLastPosedBone()
        {
            Character character = Grabbable();
            Transform[] side = NewLine(character.Hair[0], "Side 1", "Side 2");
            PoseSecondBone(character);
            var bones = new List<Transform>();
            character.Chain.GetBones(bones);
            ChainPose pose = character.Chain.CapturePose();
            pose.Bones.Add(new BonePose { Bone = bones.IndexOf(side[0]), Rotation = Turned(30f) });
            character.Chain.ApplyPose(pose);
            int cleared = 0;
            character.Chain.PoseCleared += _ => cleared++;
            Object.DestroyImmediate(character.Hair[1].gameObject);
            Simulate(2);
            Assert.AreEqual(0, cleared, "One is left.");
            AssertPosed(true, character.Chain);
            Object.DestroyImmediate(side[0].gameObject);
            Simulate(2);
            Assert.AreEqual(1, cleared);
            AssertPosed(false, character.Chain);
        }

        [Test]
        public void ThePoseIsClearedEachTimeItIsLost()
        {
            Character character = Grabbable();
            NewLine(character.Hair[0], "Side 1", "Side 2");
            PoseSecondBone(character);
            int cleared = 0;
            character.Chain.PoseCleared += _ => cleared++;
            for (int i = 1; i <= 2; i++)
            {
                character.Chain.Ignored = new[] { character.Hair[1] };
                Simulate(2);
                Assert.AreEqual(i, cleared);
                character.Chain.Ignored = null;
                Simulate(2);
                Assert.AreEqual(i, cleared);
                AssertPosed(true, character.Chain);
            }
        }

        // Applied before anyone knew which bones the chain has.
        [Test]
        public void APoseWithoutAnyOfTheBonesIsClearedAgain()
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            var log = new List<string>();
            character.Chain.Posed += _ => log.Add("posed");
            character.Chain.PoseCleared += _ => log.Add("cleared");
            var pose = new ChainPose();
            pose.Bones.Add(new BonePose { Bone = 10, Rotation = Turned(30f) });
            character.Chain.ApplyPose(pose);
            Assert.IsTrue(character.Chain.IsPosed);
            Simulate(2);
            Assert.IsFalse(character.Chain.IsPosed);
            CollectionAssert.AreEqual(new[] { "posed", "cleared" }, log);
        }

        // The component is on another object, so it is still there to tell.
        [Test]
        public void DeletingAllBonesClearsThePose([Values] bool isLast)
        {
            if (!isLast) Grabbable("Other");
            Character character = Grabbable();
            Object.DestroyImmediate(character.Chain);
            YaspChain chain = character.Chain = character.Head.gameObject.AddComponent<YaspChain>();
            chain.Root = character.Hair[0];
            PoseSecondBone(character);
            var log = new List<string>();
            var bones = new List<Transform>();
            chain.PoseCleared += cleared =>
            {
                Assert.AreSame(chain, cleared);
                cleared.GetBones(bones);
                cleared.ClearPose();
                log.Add($"cleared {cleared.IsPosed} {cleared.Outputs.IsPosed} {cleared.CapturePose().Bones.Count} {bones.Count}");
            };
            Object.DestroyImmediate(character.Hair[0].gameObject);
            Assert.IsEmpty(log, "Only after the next simulation.");
            Simulate(2);
            CollectionAssert.AreEqual(new[] { "cleared False False 0 0" }, log);

            chain.Root = NewLine(character.Head, "New 1", "New 2")[0];
            Simulate(2);
            Assert.IsFalse(chain.IsPosed);
            Assert.AreEqual(1, log.Count, "It had no pose any more.");
        }

        [Test]
        public void NothingIsClearedWithoutTheComponent([Values("Chain", "Character", "Switched off", "Bone while switched off")] string what)
        {
            // Without another one, the simulation would end.
            Grabbable("Other");
            Character character = Grabbable();
            PoseSecondBone(character);
            YaspChain chain = character.Chain;
            int cleared = 0;
            chain.PoseCleared += _ => cleared++;
            if (what == "Chain") Object.DestroyImmediate(chain);
            else if (what == "Character") Object.DestroyImmediate(character.Body.gameObject);
            else chain.enabled = false;
            Simulate(2);
            if (what == "Bone while switched off")
            {
                Object.DestroyImmediate(character.Hair[1].gameObject);
                // Something else in the character runs, so it is built again.
                New("Eye", character.Head).gameObject.AddComponent<YaspAimConstraint>();
                Simulate(2);
            }
            Assert.AreEqual(0, cleared);
            Assert.AreEqual(what == "Switched off", Driver.Hands.IsPosed(chain));
        }

        [Test]
        public void PosingNeedsCanBePosed([Values(false, true)] bool canBePosed)
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = canBePosed;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(60);
            grab.ReleaseAndPose();
            Assert.AreEqual(canBePosed, character.Chain.IsPosed);
            Simulate(300);
            Assert.Less(Vector3.Distance(canBePosed ? kAside : kTop, character.Hair[2].position), 0.02f);
            character.Chain.ClearPose();
            Simulate(300);
            AssertSame(kTop, character.Hair[2].position);
        }

        [Test]
        public void APoseCanBeTakenToAnotherChain()
        {
            Character posed = Grabbable("Posed"), other = Grabbable("Other");
            posed.Chain.CanBePosed = other.Chain.CanBePosed = true;
            posed.Chain.Grab(posed.Hair[2], kAside);
            Simulate(60);
            posed.Chain.GetGrabs(_grabs);
            _grabs[0].ReleaseAndPose();
            ChainPose pose = posed.Chain.CapturePose();
            Assert.AreEqual(2, pose.Bones.Count, "The two bones above the joint.");
            Assert.AreEqual(0, pose.Bones[0].Bone);
            Assert.AreEqual(1, pose.Bones[1].Bone);
            other.Chain.ApplyPose(pose);
            Assert.IsTrue(other.Chain.IsPosed);
            Simulate(300);
            for (int i = 0; i < 3; i++) AssertSame(posed.Hair[i].localRotation, other.Hair[i].localRotation, $"Hair {i}:");
            other.Chain.ApplyPose(new ChainPose());
            Assert.IsFalse(other.Chain.IsPosed);
        }

        [Test]
        public void APoseCanComeBeforeTheFirstSimulation()
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            var pose = new ChainPose();
            pose.Bones.Add(new BonePose { Bone = 1, Rotation = Turned(30f) });
            character.Chain.ApplyPose(pose);
            Assert.IsTrue(character.Chain.IsPosed);
            Assert.AreEqual(1, character.Chain.CapturePose().Bones.Count);
            Simulate(300);
            AssertSame(Turned(30f), character.Hair[1].localRotation);
            Assert.AreEqual(1, character.Chain.CapturePose().Bones[0].Bone);
        }

        [Test]
        public void ApplyingAPoseNeedsCanBePosed()
        {
            Character character = Grabbable();
            var pose = new ChainPose();
            pose.Bones.Add(new BonePose { Bone = 1, Rotation = Turned(30f) });
            character.Chain.ApplyPose(pose);
            Assert.IsFalse(character.Chain.IsPosed);
            character.Chain.CanBePosed = true;
            pose.Bones.Add(new BonePose { Bone = 0, Rotation = default });
            Assert.Throws<System.ArgumentException>(() => character.Chain.ApplyPose(pose));
        }

        // A chain that is switched on again starts from what it shows, which already has the pose in it.
        [Test]
        public void SwitchingOnAgainKeepsTheShape()
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            character.Chain.Grab(character.Hair[2], kAside);
            Simulate(60);
            character.Chain.GetGrabs(_grabs);
            _grabs[0].ReleaseAndPose();
            Simulate(300);
            Quaternion[] shape = Shape(character);
            for (int i = 0; i < 10; i++)
            {
                character.Chain.enabled = false;
                Simulate(1);
                character.Chain.enabled = true;
                Simulate(30);
            }
            Simulate(300);
            AssertShape(shape, character, "After switching:");

            // A chain that is built again keeps the rest pose that it got.
            character.Chain.Colliders = new[] { New("Ball").gameObject.AddComponent<YaspCollider>() };
            character.Chain.Colliders[0].transform.position = new Vector3(0f, -10f, 0f);
            Simulate(300);
            AssertShape(shape, character, "Built again:");
        }

        [Test]
        public void ResetOnDisableClearsThePose()
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            character.Chain.ResetOnDisable = true;
            int cleared = 0;
            character.Chain.PoseCleared += _ => cleared++;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(60);
            grab.ReleaseAndPose();
            Simulate(60);
            character.Chain.enabled = false;
            Assert.IsFalse(character.Chain.IsPosed);
            character.Chain.enabled = true;
            Simulate(300);
            Assert.AreEqual(1, cleared);
            AssertSame(kTop, character.Hair[2].position);
        }

        [Test]
        public void ThePoseStaysWhenTheRootGetsAnotherParent()
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            ChainGrab grab = character.Chain.Grab(character.Hair[2], kAside);
            Simulate(60);
            grab.ReleaseAndPose();
            Simulate(300);
            Quaternion[] shape = Shape(character);
            character.Hair[0].SetParent(New("Hat", character.Head), true);
            Simulate(300);
            Assert.IsTrue(character.Chain.IsPosed);
            AssertShape(shape, character, "After the new parent:");
        }

        [Test]
        public void BonesAreListedFromTheRoot()
        {
            Character character = Grabbable();
            var bones = new List<Transform>();
            character.Chain.GetBones(bones);
            Assert.IsEmpty(bones, "Before the first simulation.");
            YaspSimulation.Simulate(kStep);
            character.Chain.GetBones(bones);
            CollectionAssert.AreEqual(character.Hair, bones);
        }

        private readonly List<ChainGrab> _grabs = new List<ChainGrab>();

        private Character Grabbable(string name = "Body")
        {
            Character character = NewCharacter(name);
            character.Chain.CanBeGrabbed = true;
            return character;
        }

        private static void PoseSecondBone(Character character)
        {
            character.Chain.CanBePosed = true;
            Simulate(1);
            var bones = new List<Transform>();
            character.Chain.GetBones(bones);
            var pose = new ChainPose();
            pose.Bones.Add(new BonePose { Bone = bones.IndexOf(character.Hair[1]), Rotation = Turned(30f) });
            character.Chain.ApplyPose(pose);
            Simulate(1);
            AssertPosed(true, character.Chain);
        }

        private static void AssertPosed(bool expected, YaspChain chain)
        {
            Assert.AreEqual(expected, chain.IsPosed);
            Assert.AreEqual(expected, chain.Outputs.IsPosed);
            Assert.AreEqual(expected ? 1 : 0, chain.CapturePose().Bones.Count);
        }

        private static void Simulate(int frames)
        {
            for (int i = 0; i < frames; i++) YaspSimulation.Simulate(kStep);
        }

        private static int ChainIndex(YaspChain chain) => Description(chain).Chains.FindIndex(link => link.Component == chain);

        private static Quaternion[] Shape(Character character) => System.Array.ConvertAll(character.Hair, bone => bone.localRotation);

        private static void AssertShape(Quaternion[] shape, Character character, string what)
        {
            for (int i = 0; i < shape.Length; i++) AssertSame(shape[i], character.Hair[i].localRotation, $"{what} hair {i}:");
        }

        private static void AssertFinite(Character character)
        {
            foreach (Transform bone in character.Hair)
            {
                Vector3 position = bone.position;
                Assert.IsTrue(float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z), bone.name);
            }
        }
    }
}
