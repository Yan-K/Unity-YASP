using System;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace YanK.Yasp.Tests.Driver
{
    // The presets that come with YASP, on straight chains like those they are made for: they swing, and come to rest soon.
    public class BuiltInPresetTests : DriverFixture
    {
        public static readonly string[] Names = { "Hair", "Tail", "Skirt", "Ears" };

        // What the files in Presets have. The tests of the editor compare them with this.
        public static ChainSettings SettingsOf(string name)
        {
            switch (name)
            {
                case "Hair": return New(0.4f, 0.6f, 0.1f, 1f, 0.3f, 45f);
                case "Tail": return New(0.25f, 0.7f, 0f, 0f, 0.2f, 45f);
                case "Skirt": return New(0.4f, 0.4f, 0.1f, 1f, 0.3f, 45f);
                case "Ears": return New(0.6f, 0.7f, 0f, 0f, 0.3f, 30f);
                default: throw new ArgumentOutOfRangeException(nameof(name), name, null);
            }
        }

        [Test]
        public void TheySwingAndComeToRest([ValueSource(nameof(Names))] string name, [Values(30, 60, 144)] int framesPerSecond, [Values(0.5f, 1f, 2f)] float size)
        {
            Settings.Timing = SimulationTiming.Manual;
            Transform body = New("Body");
            (int bones, Vector3 bone) = ShapeOf(name);
            var line = new Transform[bones + 1];
            Transform parent = body;
            for (int i = 0; i <= bones; i++)
            {
                line[i] = New("Bone " + i, parent);
                if (i > 0) line[i].localPosition = bone * size;
                parent = line[i];
            }
            line[0].gameObject.AddComponent<YaspChain>().Apply(SettingsOf(name));

            // From side to side four times, and then it stands still.
            float step = 1f / framesPerSecond, widest = 0f;
            const float moving = 6.4f, resting = 3f;
            for (float time = 0f; time < moving; time += step)
            {
                body.localPosition = new Vector3(0.4f * math.sin(time * 2f * math.PI / 1.6f), 0f, 0f);
                YaspSimulation.Simulate(step);
                widest = math.max(widest, Widest(line));
            }
            Assert.Greater(widest, 15f, "It hardly swings.");
            for (float time = 0f; time < resting; time += step) YaspSimulation.Simulate(step);
            Assert.Less(Widest(line), 1f, "It isn't in its rest pose.");

            for (int frame = 0; frame < framesPerSecond; frame++)
            {
                Vector3 before = line[bones].position;
                YaspSimulation.Simulate(step);
                Assert.Less(Vector3.Distance(before, line[bones].position), 1e-5f * size, $"It still moves, frame {frame}.");
            }
        }

        // How many bones, and from each to the next.
        private static (int Bones, Vector3 Bone) ShapeOf(string name)
        {
            switch (name)
            {
                case "Hair": return (5, new Vector3(0f, -0.06f, 0f));
                case "Tail": return (8, new Vector3(0f, 0f, -0.08f));
                case "Skirt": return (4, new Vector3(0f, -0.12f, 0f));
                default: return (3, new Vector3(0f, 0.07f, 0f));
            }
        }

        // In degrees from the rest pose, in which no bone is turned.
        private static float Widest(Transform[] line)
        {
            float widest = 0f;
            foreach (Transform bone in line) widest = math.max(widest, Quaternion.Angle(Quaternion.identity, bone.rotation));
            return widest;
        }

        private static ChainSettings New(float returnStrength, float sway, float gravity, float falloff, float steadiness, float angle)
        {
            ChainSettings settings = ChainSettings.Default;
            settings.ReturnStrength = returnStrength;
            settings.Sway = sway;
            settings.Gravity = gravity;
            settings.GravityFalloff = falloff;
            settings.Steadiness = steadiness;
            settings.LimitMode = LimitMode.Cone;
            settings.AngleLimitDegrees = angle;
            return settings;
        }
    }
}
