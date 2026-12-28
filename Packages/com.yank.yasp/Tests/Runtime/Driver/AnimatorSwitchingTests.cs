using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // Switching a character off and on again while its Animator plays a controller, where SwitchingTests has a script that moves the bones. An
    // Animator has default values for everything that any of its clips moves, and a state with Write Defaults writes them for what its own clip
    // leaves alone. If it takes them from the scene again when it is switched on, they are the bent pose. That is up to Unity, so two of the
    // tests only write down what they find. All write the angles into the report.
    [NoAutoStaticsCleanup]
    public class AnimatorSwitchingTests : DriverFixture
    {
        private const float kAnimated = 10f;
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

        // Unity on its own: a script bends the bones, and there is no chain. Nothing is asserted about the bones.
        [UnityTest]
        public IEnumerator WhatUnityDoesWithoutAChain([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays);
            Object.DestroyImmediate(character.Chain);
            yield return Play(plays, character);
            WriteShape("Before", character);
            // The Animator of this frame would come after this and write over it.
            foreach (Transform bone in character.Hair) bone.localRotation = Turned(35f);
            character.Body.gameObject.SetActive(false);
            WriteShape("Bent and switched off", character);
            yield return Frames(5);
            character.Body.gameObject.SetActive(true);
            WriteShape("Switched on", character);
            yield return Play(plays, character);
            WriteShape("After", character);
            character.Body.GetComponent<Animator>().WriteDefaultValues();
            WriteShape("Its default values", character);
        }

        // Nothing is asserted about the end, see above.
        [UnityTest]
        public IEnumerator TheWholeCharacter([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays), twin = NewAnimated("Twin", writeDefaults, plays);
            yield return SwitchCharacter(plays, character, twin);
        }

        // The chain doesn't look at what the Animator writes then, so its default values don't matter.
        [UnityTest]
        public IEnumerator TheWholeCharacterWithoutBonesAreAnimated([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays), twin = NewAnimated("Twin", writeDefaults, plays);
            character.Chain.BonesAreAnimated = twin.Chain.BonesAreAnimated = false;
            yield return SwitchCharacter(plays, character, twin);
            AssertSameShape(twin, character);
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
            yield return ComeToRest(character, twin);
            WriteDifference(twin, character);
            AssertSameShape(twin, character);
        }

        // The bones are in their rest pose before Unity can take anything else. It isn't known whether it does that before the chain is switched
        // off, so nothing is asserted about the end.
        [UnityTest]
        public IEnumerator TheWholeCharacterWithResetOnDisable([Values] bool writeDefaults, [Values] Plays plays)
        {
            Character character = NewAnimated("Character", writeDefaults, plays), twin = NewAnimated("Twin", writeDefaults, plays);
            character.Chain.ResetOnDisable = true;
            yield return SwitchCharacter(plays, character, twin, () =>
            {
                for (int i = 0; i < 3; i++) AssertSame(Quaternion.identity, character.Hair[i].localRotation, $"Off, hair {i}:");
            });
        }

        // The twin is never switched off.
        private static IEnumerator SwitchCharacter(Plays plays, Character character, Character twin, Action whenOff = null)
        {
            yield return Bend(plays, character, twin);
            character.Body.gameObject.SetActive(false);
            WriteShape("Off", character);
            whenOff?.Invoke();
            yield return Frames(5);
            character.Body.gameObject.SetActive(true);
            // Its Animator starts again from the first state.
            yield return Play(plays, character);
            yield return ComeToRest(character, twin);
            WriteDifference(twin, character);
        }

        // Gravity does that, as the head leans over.
        private static IEnumerator Bend(Plays plays, Character character, Character twin)
        {
            yield return Play(plays, character, twin);
            yield return ComeToRest(character, twin);
            WriteShape("Bent", character);
            AssertSameShape(twin, character);
            Quaternion straight = Input(character.Chain, character.Hair[0]).Rotation;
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
            Write("The pose that it swings around", character.Hair.Select(bone => Degrees(Input(character.Chain, bone).Rotation)));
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
