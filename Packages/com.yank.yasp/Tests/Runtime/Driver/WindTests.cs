using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Tests.Driver
{
    // YASP Wind takes the bones of every chain along. The hair stands up here, and the wind blows along X.
    public class WindTests : DriverFixture
    {
        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ItIsOffWithoutAnyWind()
        {
            Character character = NewCharacter();
            Assert.AreEqual(1f, character.Chain.Wind.Value);
            Character calm = NewCharacter();
            YaspWind wind = NewWind();
            wind.enabled = false;
            for (int frame = 0; frame < 60; frame++)
            {
                character.Body.localPosition = new Vector3(math.sin(0.1f * frame), 0f, 0f);
                calm.Body.localPosition = character.Body.localPosition;
                YaspSimulation.Simulate(kStep);
                for (int i = 0; i < 3; i++) Assert.AreEqual(calm.Hair[i].localRotation, character.Hair[i].localRotation, $"Frame {frame}, hair {i}");
                character.Body.localPosition = calm.Body.localPosition = Vector3.zero;
            }
        }

        [Test]
        public void TheBonesLeanWithIt()
        {
            Character character = NewCharacter();
            NewWind();
            Simulate(2f);
            Assert.Greater(Lean(character), 0.3f);
            Assert.Less(math.abs(character.Hair[2].position.z), 1e-4f, "Only along the wind.");
        }

        [Test]
        public void TheChainSaysHowMuch()
        {
            Character full = NewCharacter("Full"), half = NewCharacter("Half"), none = NewCharacter("None");
            half.Chain.Wind = 0.5f;
            none.Chain.Wind = 0f;
            NewWind();
            Simulate(2f);
            Assert.Greater(Lean(full), Lean(half) + 0.1f);
            Assert.Greater(Lean(half), 0.1f);
            Assert.Less(math.abs(Lean(none)), 1e-5f);
        }

        [Test]
        public void ItGetsWeakerTowardTheEdgeOfItsRange()
        {
            Character middle = NewCharacter("Middle"), between = NewCharacter("Between"), outside = NewCharacter("Outside");
            between.Body.position = new Vector3(0f, 0f, 3f);
            outside.Body.position = new Vector3(0f, 0f, 30f);
            YaspWind wind = NewWind();
            wind.Range = 10f;
            // The roots of the chains are 2.5 m above the bodies.
            wind.transform.position = new Vector3(0f, 2.5f, 0f);
            Simulate(2f);
            Assert.Greater(Lean(middle), Lean(between) + 0.05f);
            Assert.Greater(Lean(between), 0.1f);
            Assert.Less(math.abs(Lean(outside)), 1e-5f);
        }

        [Test]
        public void WindsAddUp([Values] bool opposite)
        {
            Character once = NewCharacter("Once"), twice = NewCharacter("Twice");
            twice.Body.position = new Vector3(0f, 0f, 100f);
            YaspWind one = NewWind(), other = NewWind();
            one.Range = other.Range = 50f;
            other.transform.position = twice.Hair[0].position;
            one.transform.position = once.Hair[0].position;
            YaspWind third = NewWind();
            third.Range = 50f;
            third.transform.position = twice.Hair[0].position;
            if (opposite) third.transform.localRotation = quaternion.RotateY(-math.PI / 2f);
            other.Strength = third.Strength = one.Strength / 2f;
            Simulate(2f);
            if (opposite) Assert.Less(math.abs(Lean(twice)), 1e-5f);
            else Assert.AreEqual(Lean(once), Lean(twice), 1e-4f);
        }

        [Test]
        public void TheBonesGoBackWhenItStops([Values("Switched off", "Strength 0", "Destroyed")] string how)
        {
            Character character = NewCharacter();
            YaspWind wind = NewWind();
            Simulate(2f);
            Assert.Greater(Lean(character), 0.3f);
            if (how == "Switched off") wind.enabled = false;
            else if (how == "Strength 0") wind.Strength = 0f;
            else Object.DestroyImmediate(wind);
            Simulate(5f);
            Assert.Less(math.abs(Lean(character)), 1e-3f);
        }

        // Gusts come and go, so the bones never stay still. Without turbulence they do.
        [Test]
        public void TurbulenceMakesGusts([Values(0f, 1f)] float turbulence)
        {
            Character character = NewCharacter();
            YaspWind wind = NewWind();
            wind.Turbulence = turbulence;
            Simulate(3f);
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            for (int frame = 0; frame < 120; frame++)
            {
                YaspSimulation.Simulate(kStep);
                min = math.min(min, Lean(character));
                max = math.max(max, Lean(character));
            }
            if (turbulence > 0f) Assert.Greater(max - min, 0.05f);
            else Assert.Less(max - min, 1e-4f);
        }

        // Winds that blow everywhere are only added up once for all chains. That has to give the same number to the last bit as adding all of
        // them for each chain, in any order of the list.
        [Test]
        public void TheSumIsTheSameInAnyOrder([Values("", "0", "9", "00", "09", "90", "0090", "9009", "00909", "3030")] string ranges)
        {
            var list = new List<YaspWind>();
            foreach (char range in ranges)
            {
                YaspWind wind = NewWind();
                wind.Range = range - '0';
                wind.Strength = 0.13f + 0.07f * list.Count;
                wind.Turbulence = 0.31f * list.Count % 1f;
                wind.GustSpeed = 0.7f + 0.3f * list.Count;
                wind.transform.localPosition = new Vector3(0.3f * list.Count, 0.1f, 0f);
                wind.transform.localRotation = quaternion.EulerXYZ(0.4f * list.Count, 0.3f, 0f);
                list.Add(wind);
            }
            var winds = new SceneWinds();
            for (int i = 0; i < 2; i++) winds.Read(list);
            Assert.AreEqual(ranges.Trim('0') != "", winds.HasRange);
            foreach (Vector3 point in new[] { Vector3.zero, new Vector3(1.3f, 0.2f, 2f), new Vector3(0f, 5f, 0f), new Vector3(100f, 0f, 0f) })
            {
                float3 sum = float3.zero;
                float total = 0f, turbulence = 0f, gustSpeed = 0f;
                foreach (YaspWind wind in list)
                {
                    float strength = YaspWind.StrengthAt(wind.Strength, wind.Range, wind.transform.position, point);
                    if (!(strength > 0f)) continue;
                    sum += strength * (float3)(wind.transform.rotation * Vector3.forward);
                    total += strength;
                    turbulence += strength * wind.Turbulence;
                    gustSpeed += strength * wind.GustSpeed;
                }
                ChainWind expected = default;
                float length = math.length(sum);
                if (total > 0f) expected = new ChainWind { Direction = sum / length, Strength = length, Turbulence = turbulence / total, GustSpeed = gustSpeed / total };
                Assert.AreEqual(expected, winds.At(point), $"At {point}");
                if (!winds.HasRange) Assert.AreEqual(expected, winds.Everywhere);
            }
        }

        [Test]
        public void EachChainOfACharacterHasItsOwnPlace()
        {
            Character character = NewCharacter();
            Transform[] tail = NewLine(character.Body, "Tail 1", "Tail 2", "Tail 3");
            tail[0].localPosition = new Vector3(0f, 0f, 20f);
            var chain = tail[0].gameObject.AddComponent<YaspChain>();
            YaspWind wind = NewWind();
            wind.Range = 10f;
            wind.transform.position = character.Hair[0].position;
            Simulate(2f);
            Assert.Greater(Lean(character), 0.1f);
            Assert.AreEqual(default(ChainWind), Wind(chain));
            Assert.Less(math.abs(tail[2].position.x), 1e-5f);

            wind.transform.position = tail[0].position;
            Simulate(5f);
            Assert.AreEqual(default(ChainWind), Wind(character.Chain));
            Assert.Less(math.abs(Lean(character)), 1e-3f);
            Assert.Greater(tail[2].position.x, 0.1f);
        }

        // It is only written when it changes, so every change has to be noticed.
        [Test]
        public void ChangesCountFromTheNextFrameOn()
        {
            Character character = NewCharacter(), other = NewCharacter("Other");
            other.Body.position = new Vector3(0f, 0f, 30f);
            YaspWind wind = NewWind();
            wind.transform.position = character.Hair[0].position;
            void AssertStrength(float expected, float expectedForOther, string when)
            {
                YaspSimulation.Simulate(kStep);
                Assert.AreEqual(expected, Wind(character.Chain).Strength, 1e-5f, when);
                Assert.AreEqual(expectedForOther, Wind(other.Chain).Strength, 1e-5f, when + ", other");
            }
            AssertStrength(0.4f, 0.4f, "Everywhere");
            AssertStrength(0.4f, 0.4f, "No change");
            wind.Range = 10f;
            AssertStrength(0.4f, 0f, "With a range");
            wind.transform.position += new Vector3(5f, 0f, 0f);
            AssertStrength(0.2f, 0f, "Moved");
            wind.Range = 0f;
            AssertStrength(0.4f, 0.4f, "Everywhere again");
            wind.Strength = 0.7f;
            AssertStrength(0.7f, 0.7f, "Stronger");
            character.Chain.enabled = false;
            YaspSimulation.Simulate(kStep);
            wind.Strength = 0.3f;
            character.Chain.Colliders = new[] { New("Far away").gameObject.AddComponent<YaspCollider>() };
            character.Chain.enabled = true;
            AssertStrength(0.3f, 0.3f, "After a break and a rebuild");
            wind.enabled = false;
            AssertStrength(0f, 0f, "Off");
            Object.DestroyImmediate(wind);
            AssertStrength(0f, 0f, "Gone");
            NewWind();
            AssertStrength(0.4f, 0.4f, "Another");
        }

        private static ChainWind Wind(YaspChain chain) => Sim(chain).GetWind(Driver.FindBlock(chain).IndexOf(chain));

        // Along X, without gusts.
        private YaspWind NewWind()
        {
            YaspWind wind = New("Wind").gameObject.AddComponent<YaspWind>();
            wind.transform.localRotation = quaternion.RotateY(math.PI / 2f);
            wind.Turbulence = 0f;
            wind.Strength = 0.4f;
            return wind;
        }

        private static void Simulate(float seconds)
        {
            for (int frame = 0; frame < seconds / kStep; frame++) YaspSimulation.Simulate(kStep);
        }

        // How far the end of the hair has gone along the wind.
        private static float Lean(Character character) => character.Hair[2].position.x - character.Body.position.x;
    }
}
