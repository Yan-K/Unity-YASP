using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace YanK.Yasp.Tests.Driver
{
    // A script that poses the bones of a chain in every frame, for example along a path: it writes them in BeforeSimulate with Bones Are Animated, and
    // reads in AfterSimulate how far they swing. PosedOverAnimatorTests does the same with an Animator that moves these bones too.
    public class PosedBonesTests : DriverFixture
    {
        [SetUp]
        public void SameTimeInEveryFrame() => Time.captureFramerate = 60;

        // A mesh that is bent in another way needs other bones than the chain. So the script gives them another pose after the simulation: here the
        // rest pose with half of the swing. The chain doesn't mind, as it gets all of them again before the next simulation. It doesn't matter
        // either whether the script puts back what the chain has written.
        [UnityTest]
        public IEnumerator AnotherPoseAfterTheSimulationChangesNothing()
        {
            const int kFrames = 300;
            Character untouched = NewPosed("Untouched"), left = NewPosed("Left"), restored = NewPosed("Restored");
            Character[] all = { untouched, left, restored };
            foreach (Character character in all) character.Chain.BonesAreAnimated = true;
            var pose = new quaternion[3];
            var written = new Quaternion[3];
            int frame = 0;
            float swing = 0f, leftApart = 0f, restoredApart = 0f;
            NewScript().OnUpdate = () =>
            {
                for (int i = 0; frame > 0 && i < 3; i++) restored.Hair[i].localRotation = written[i];
            };
            YaspSimulation.BeforeSimulate += () =>
            {
                for (int i = 0; i < 3; i++) pose[i] = Turned(20f * math.sin(0.05f * frame + i));
                foreach (Character character in all)
                {
                    Move(character, frame);
                    for (int i = 0; i < 3; i++) character.Hair[i].localRotation = pose[i];
                }
            };
            YaspSimulation.AfterSimulate += () =>
            {
                frame++;
                for (int i = 0; i < 3; i++)
                {
                    written[i] = restored.Hair[i].localRotation;
                    swing = math.max(swing, Apart(pose[i], untouched.Hair[i].localRotation));
                    leftApart = math.max(leftApart, Apart(untouched.Hair[i].localRotation, left.Hair[i].localRotation));
                    restoredApart = math.max(restoredApart, Apart(untouched.Hair[i].localRotation, written[i]));
                    foreach (Character character in new[] { left, restored })
                        character.Hair[i].localRotation = math.slerp(quaternion.identity, math.mul(math.inverse(pose[i]), character.Hair[i].localRotation), 0.5f);
                }
            };
            for (int i = 0; i < kFrames; i++) yield return null;
            TestContext.WriteLine($"Swing: {swing:F2}°, left: {leftApart:F5}°, restored: {restoredApart:F5}°");
            Assert.GreaterOrEqual(frame, kFrames - 1);
            Assert.Greater(swing, 5f, "It swings.");
            Assert.Less(leftApart, 0.01f);
            Assert.Less(restoredApart, 0.01f);
        }

        // Of Bones Are Animated, which stays off for the twin. Only the pose that the bones swing around changes, so they go there from where they
        // are. In the rest pose nothing changes at all.
        [UnityTest]
        public IEnumerator SwitchingOnGoesOnFromWhereTheBonesAre([Values] bool inRestPose)
        {
            const int kBefore = 60, kAfter = 180;
            Character character = NewPosed("Character"), twin = NewPosed("Twin");
            int frame = 0;
            var apart = new List<float>();
            YaspSimulation.BeforeSimulate += () =>
            {
                Move(character, frame);
                Move(twin, frame);
                if (frame++ < kBefore) return;
                character.Chain.BonesAreAnimated = true;
                foreach (Transform bone in character.Hair) bone.localRotation = Turned(inRestPose ? 0f : 15f);
            };
            YaspSimulation.AfterSimulate += () =>
            {
                float most = 0f;
                for (int i = 0; i < 3; i++) most = math.max(most, Apart(twin.Hair[i].rotation, character.Hair[i].rotation));
                apart.Add(most);
            };
            for (int i = 0; i < kBefore + kAfter; i++) yield return null;
            Assert.GreaterOrEqual(apart.Count, kBefore + kAfter - 1);
            float first = apart[kBefore], last = apart[apart.Count - 1];
            TestContext.WriteLine($"In the first frame: {first:F5}°, in the last one: {last:F2}°");
            for (int i = 0; i < apart.Count; i++)
                if (inRestPose || i < kBefore) Assert.Less(apart[i], 0.01f, $"Frame {i}");
            if (inRestPose) yield break;
            Assert.Greater(first, 0.01f, "It counts in this frame.");
            Assert.Less(first, 5f, "It doesn't jump.");
            Assert.Greater(last, 30f, "It gets there.");
        }

        // An Animator for these bones, where there is one.
        private protected virtual void Animate(Character character)
        {
        }

        // With the Return and Sway of a tail.
        private protected Character NewPosed(string name)
        {
            Character character = NewCharacter(name);
            character.Chain.TipOffset = new Vector3(0f, 1f, 0f);
            character.Chain.ReturnStrength = 0.25f;
            character.Chain.Sway = 0.7f;
            Animate(character);
            return character;
        }

        private static void Move(Character character, int frame) => character.Body.localPosition = new Vector3(math.sin(0.1f * frame), 0f, 0f);

        // Quaternion.Angle takes everything below about 0.16° for 0.
        private protected static float Apart(quaternion a, quaternion b) =>
            math.degrees(2f * math.asin(math.min(1f, math.length(math.mul(math.conjugate(a), b).value.xyz))));
    }
}
