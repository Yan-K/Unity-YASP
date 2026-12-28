using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.TestTools;
using YanK.Yasp.Core;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // Switching a character off and on again while its Animator plays a controller, where SwitchingTests has a script that moves the bones. An
    // Animator has default values for everything that any of its clips moves. When its object is switched on, Unity takes them from the scene,
    // so they are the bent pose if the bones were left bent. In a state without curves for the bones, the Animator writes these values in every
    // frame, see EndsWithDefaults. A chain with Bones Are Animated takes that for the animation, and swings around the bent pose. This is how
    // Unity works, and known-limits.md has it. All tests write the angles into the report.
    [NoAutoStaticsCleanup]
    public class AnimatorSwitchingTests : DriverFixture
    {
        private const float kAnimated = 10f;
        private const float kBent = 35f;
        private const string kCurves = "Curves", kNoCurves = "No curves";

        public enum Plays
        {
            Curves,
            NoCurves,
            CurvesThenNoCurves,
        }

        // The Editor fills this in, as this assembly is also for players. It makes a controller with one state for each clip, which has the name
        // of the clip. The first one is where it starts. The bool is Write Defaults.
        public static Func<AnimationClip[], bool, RuntimeAnimatorController> NewController;

        [SetUp]
        public void NeedsControllers()
        {
            if (NewController == null) Assert.Ignore("Needs the Editor to make Animator Controllers.");
            Time.captureFramerate = 60;
        }

        // Unity on its own: a script bends the bones, and there is no chain. If this fails in another version of Unity, that one has other
        // default values, and known-limits.md isn't right for it.
        [UnityTest]
        public IEnumerator WhatUnityDoesWithoutAChain([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays);
            Object.DestroyImmediate(character.Chain);
            yield return Play(plays, character);
            WriteShape("Before", character);
            // The Animator of this frame would come after this and write over it.
            foreach (Transform bone in character.Hair) bone.localRotation = Turned(kBent);
            character.Body.gameObject.SetActive(false);
            WriteShape("Bent and switched off", character);
            yield return Frames(5);
            character.Body.gameObject.SetActive(true);
            WriteShape("Switched on", character);
            yield return Play(plays, character);
            WriteShape("After", character);
            AssertTurned(EndsWithDefaults(writeDefaults, plays) ? kBent : kAnimated, character, "After");
            character.Body.GetComponent<Animator>().WriteDefaultValues();
            WriteShape("Its default values", character);
            AssertTurned(kBent, character, "Its default values");
        }

        // Where the Animator ends with its default values, the bones swing around the bent pose. That comes from Unity, and is in
        // known-limits.md. It isn't what anybody wants: if it gets better, change both.
        [UnityTest]
        public IEnumerator TheWholeCharacter([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays), twin = NewAnimated("Twin", writeDefaults, plays);
            yield return SwitchCharacter(plays, character, twin, !EndsWithDefaults(writeDefaults, plays));
        }

        // The chain doesn't look at what the Animator writes then, so its default values don't matter.
        [UnityTest]
        public IEnumerator TheWholeCharacterWithoutBonesAreAnimated([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays), twin = NewAnimated("Twin", writeDefaults, plays);
            character.Chain.BonesAreAnimated = twin.Chain.BonesAreAnimated = false;
            yield return SwitchCharacter(plays, character, twin, true);
        }

        // The Animator goes on, and keeps the default values that it has.
        [UnityTest]
        public IEnumerator OnlyTheChain([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays), twin = NewAnimated("Twin", writeDefaults, plays);
            yield return Bend(plays, character, twin);
            character.Chain.enabled = false;
            yield return Frames(5);
            WriteShape("Off", character);
            character.Chain.enabled = true;
            yield return Compare(character, twin, true);
        }

        // The bones are in their rest pose before the Animator is switched on again, so that is what Unity takes.
        [UnityTest]
        public IEnumerator TheWholeCharacterWithResetOnDisable([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays), twin = NewAnimated("Twin", writeDefaults, plays);
            character.Chain.ResetOnDisable = true;
            yield return SwitchCharacter(plays, character, twin, true, () =>
            {
                for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Off, hair {i}:");
            });
        }

        // Whether the Animator writes its default values to the bones in the end. Without Write Defaults, it goes on writing what the last state
        // with curves gave them, and has only the default values until there was one.
        private static bool EndsWithDefaults(bool writeDefaults, Plays plays) =>
            plays == Plays.NoCurves || (plays == Plays.CurvesThenNoCurves && writeDefaults);

        // The twin is never switched off.
        private static IEnumerator SwitchCharacter(Plays plays, Character character, Character twin, bool endsTheSame, Action whenOff = null)
        {
            yield return Bend(plays, character, twin);
            character.Body.gameObject.SetActive(false);
            WriteShape("Off", character);
            whenOff?.Invoke();
            yield return Frames(5);
            character.Body.gameObject.SetActive(true);
            // Its Animator starts again from the first state.
            yield return Play(plays, character);
            yield return Compare(character, twin, endsTheSame);
        }

        // Once where they are, and once after both heads have turned. While nothing moves, an Animator that writes the bent pose writes what the
        // chain has shown anyway, and the chain takes that for its own (ChainStepper.UseRestPoses). So the two can look the same until then.
        private static IEnumerator Compare(Character character, Character twin, bool isSame)
        {
            yield return ComeToRest(character, twin);
            WriteDifference(twin, character);
            if (isSame) AssertSameShape(twin, character);
            character.Head.localRotation = twin.Head.localRotation = Turned(20f);
            yield return ComeToRest(character, twin);
            TestContext.WriteLine("The head has turned.");
            WriteDifference(twin, character);
            if (isSame) AssertSameShape(twin, character);
            else Assert.Greater(Apart(twin.Hair[0].localRotation, character.Hair[0].localRotation), 5f, "It swings around the bent pose.");
        }

        // Gravity does that, as the head leans over.
        private static IEnumerator Bend(Plays plays, Character character, Character twin)
        {
            yield return Play(plays, character, twin);
            yield return ComeToRest(character, twin);
            WriteShape("Bent", character);
            AssertSameShape(twin, character);
            Quaternion straight = SwingsAround(character, character.Hair[0]);
            Assert.Greater(Quaternion.Angle(straight, character.Hair[0].localRotation), 10f, "It is bent.");
        }

        // Of an Animator that has just been switched on.
        private static IEnumerator Play(Plays plays, params Character[] characters)
        {
            yield return Frames(10);
            if (plays == Plays.CurvesThenNoCurves)
            {
                foreach (Character character in characters)
                {
                    Assert.AreEqual(1f, Marker(character), 1e-3f, "It starts with the first state.");
                    character.Body.GetComponent<Animator>().Play(kNoCurves);
                }
                yield return Frames(10);
            }
            float state = plays == Plays.Curves ? 1f : 2f;
            foreach (Character character in characters) Assert.AreEqual(state, Marker(character), 1e-3f, "The state that it plays");
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        // Until nothing has moved for half a second.
        private static IEnumerator ComeToRest(params Character[] characters)
        {
            Transform[] bones = characters.SelectMany(character => character.Hair).ToArray();
            int still = 0;
            for (int frame = 0; still < 30; frame++)
            {
                Assert.Less(frame, 3000, "It doesn't come to rest.");
                Quaternion[] before = bones.Select(bone => bone.localRotation).ToArray();
                yield return null;
                still = bones.Where((bone, i) => Apart(before[i], bone.localRotation) > 0.0005f).Any() ? 0 : still + 1;
            }
        }

        private Character NewAnimated(string name, bool writeDefaults, Plays plays)
        {
            Character character = NewCharacter(name);
            character.Head.localRotation = Turned(60f);
            character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            character.Chain.ReturnStrength = 0.2f;
            character.Chain.Gravity = 0.5f;
            character.Chain.BonesAreAnimated = true;
            New("Marker", character.Body);
            AnimationClip curves = NewClip(kCurves, 1f), noCurves = NewClip(kNoCurves, 2f);
            string path = "Head";
            foreach (Transform bone in character.Hair)
            {
                path += "/" + bone.name;
                float4 turned = ((quaternion)Turned(kAnimated)).value;
                for (int i = 0; i < 4; i++) SetCurve(curves, path, "localRotation." + "xyzw"[i], turned[i]);
            }
            AnimationClip[] clips = plays == Plays.NoCurves ? new[] { noCurves, curves } : new[] { curves, noCurves };
            character.Body.gameObject.AddComponent<Animator>().runtimeAnimatorController = Track(NewController(clips, writeDefaults));
            return character;
        }

        // Both states move the marker, which shows the one that plays.
        private AnimationClip NewClip(string name, float marker)
        {
            AnimationClip clip = Track(new AnimationClip { name = name });
            SetCurve(clip, "Marker", "localPosition.x", marker);
            SetCurve(clip, "Marker", "localPosition.y", 0f);
            SetCurve(clip, "Marker", "localPosition.z", 0f);
            return clip;
        }

        private static void SetCurve(AnimationClip clip, string path, string property, float value) =>
            clip.SetCurve(path, typeof(Transform), property, AnimationCurve.Constant(0f, 1f, value));

        private static float Marker(Character character) => character.Body.Find("Marker").localPosition.x;

        // Not always what the Animator has written, see ChainStepper.UseRestPoses.
        private static Quaternion SwingsAround(Character character, Transform bone)
        {
            SimData data = Sim(character.Chain).Data;
            int node = Node(character.Chain, bone), joint = 0;
            while (data.Joints[joint].Node != node) joint++;
            return data.History[joint].Own.Rotation;
        }

        private static void AssertTurned(float degrees, Character character, string when)
        {
            for (int i = 0; i < 3; i++) AssertSame(Turned(degrees), character.Hair[i].localRotation, $"{when}, hair {i}:");
        }

        private static void AssertSameShape(Character expected, Character actual)
        {
            for (int i = 0; i < 3; i++) AssertSame(expected.Hair[i].localRotation, actual.Hair[i].localRotation, $"Hair {i}:");
        }

        // Everything turns around the same axis. In the scene all are 0°, and the clip with curves has 10°.
        private static void WriteShape(string when, Character character) => Write(when, character.Hair.Select(bone => Degrees(bone.localRotation)));

        private static void WriteDifference(Character twin, Character character)
        {
            WriteShape("After", character);
            WriteShape("Never switched off", twin);
            Write("Difference", character.Hair.Select((bone, i) => Apart(twin.Hair[i].localRotation, bone.localRotation)));
            Write("The pose that something else gave it", character.Hair.Select(bone => Degrees(Input(character.Chain, bone).Rotation)));
            Write("The pose that it swings around", character.Hair.Select(bone => Degrees(SwingsAround(character, bone))));
        }

        private static void Write(string what, IEnumerable<float> degrees) =>
            TestContext.WriteLine($"{what}: {string.Join(", ", degrees.Select(angle => angle.ToString("F2") + "°"))}");

        private static float Degrees(quaternion rotation)
        {
            float4 q = rotation.value.w < 0f ? -rotation.value : rotation.value;
            return math.degrees(2f * math.atan2(q.z, q.w));
        }

        // Quaternion.Angle takes everything below about 0.16° for 0.
        private static float Apart(quaternion a, quaternion b) =>
            math.degrees(2f * math.asin(math.min(1f, math.length(math.mul(math.conjugate(a), b).value.xyz))));
    }
}
