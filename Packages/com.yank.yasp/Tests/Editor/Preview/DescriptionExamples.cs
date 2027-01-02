using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // The two ways in which other tools use YaspDescription, which are also in scripting.md.
    public class DescriptionExamples : SceneFixture
    {
        // The physics of one character at any frame of an animation, on a copy of it.
        private sealed class PhysicsTrack : IDisposable
        {
            private const int FramesPerState = 30;

            private readonly YaspDescription description;
            private readonly Func<Transform, Transform> copyOf;
            private readonly Action<int> pose;
            private readonly float frameSeconds;
            private readonly List<SimState> states = new List<SimState>();
            private readonly SimScene scene;
            private int count;
            private int next;

            public PhysicsTrack(Transform original, Func<Transform, Transform> copyOf, Action<int> pose, float frameRate)
            {
                description = YaspDescription.Read(original);
                scene = description.CreateScene(useJobs: true);
                this.copyOf = copyOf;
                this.pose = pose;
                frameSeconds = 1f / frameRate;
            }

            public void Show(int frame)
            {
                int state = Math.Min(frame / FramesPerState, count - 1);
                if (frame < next || state * FramesPerState > next)
                {
                    scene.Restore(states[state]);
                    next = state * FramesPerState;
                }
                for (; next <= frame; next++)
                {
                    if (next == count * FramesPerState)
                    {
                        if (count == states.Count) states.Add(new SimState());
                        scene.Save(states[count++]);
                    }
                    pose(next);
                    description.ReadInputs(scene, copyOf);
                    scene.Advance(frameSeconds);
                }
                description.WriteOutputs(scene, copyOf);
            }

            public void AnimationChanged(int frame)
            {
                count = Math.Min(count, frame / FramesPerState + 1);
                if (next > frame) Rewind();
            }

            public bool SettingsChanged()
            {
                if (!description.UpdateSettings(scene)) return false;
                count = Math.Min(count, 1);
                Rewind();
                return true;
            }

            public void Dispose() => scene.Dispose();

            private void Rewind()
            {
                if (count == 0) return;
                scene.Restore(states[count - 1]);
                next = (count - 1) * FramesPerState;
            }
        }

        // How far the bones swing while a tool poses them along a path. Writes nothing to the scene.
        private sealed class PathPreview : IDisposable
        {
            private readonly YaspDescription description;
            private readonly SimScene scene;
            private readonly List<YaspWind> winds;
            private readonly IDisposable pause;

            public PathPreview(Transform character, YaspChain chain, IEnumerable<YaspCollider> globalColliders, IEnumerable<YaspWind> winds)
            {
                pause = YaspPreview.Pause("Path Tool", character);
                description = YaspDescription.Read(character, globalColliders: globalColliders, adjust: d =>
                {
                    int index = d.IndexOf(chain);
                    if (index >= 0) d.Simulation.Chains[index].Motion.BonesAreAnimated = true;
                });
                scene = description.CreateScene(useJobs: true);
                this.winds = new List<YaspWind>(winds);
            }

            public void Advance(float deltaTime, IReadOnlyDictionary<Transform, LocalPose> path, Dictionary<Transform, quaternion> swing)
            {
                description.ReadInputs(scene);
                foreach (KeyValuePair<Transform, LocalPose> bone in path)
                {
                    int node = description.IndexOf(bone.Key);
                    if (node >= 0) description.SetInput(scene, node, bone.Value);
                }
                description.SetWinds(scene, YaspWinds.Read(winds));
                scene.Advance(deltaTime);
                foreach (KeyValuePair<Transform, LocalPose> bone in path)
                {
                    int node = description.IndexOf(bone.Key);
                    if (node >= 0) swing[bone.Key] = math.mul(math.inverse(bone.Value.Rotation), scene.GetOutputLocal(node).Rotation);
                }
            }

            public void Dispose()
            {
                pause.Dispose();
                scene.Dispose();
            }
        }

        private static readonly int[] kJumps = { 150, 10, 11, 11, 199, 60, 59, 90, 0, 31, 30, 29, 170 };

        [TearDown]
        public void StopPreview()
        {
            CharacterPreview.instance.Stop();
            YaspSimulation.ReplaceDriver(null);
        }

        [Test]
        public void AnyFrameOfAnAnimation([Values(60f, 30f, 24f)] float rate, [Values(RunMode.JobsWithoutBurst, RunMode.JobsWithBurst)] RunMode mode)
        {
            // Burst rounds differently, so all frames have to run with it, or none.
            using var burst = new BurstSwitch(mode);
            Transform[] original = NewCharacter(true), copy = NewCharacter(false);
            LocalPose[] before = ReadPoses(original), rest = ReadPoses(copy);
            float size = 1f;
            int firstChanged = 0;
            void Pose(int frame)
            {
                for (int i = 0; i < copy.Length; i++) PreviewPoses.Write(copy[i], rest[i]);
                copy[0].localPosition = new Vector3((frame < firstChanged ? 1f : size) * math.sin(0.1f * frame), 0f, 0f);
            }
            Transform CopyOf(Transform obj) => Array.IndexOf(original, obj) is int i && i >= 0 ? copy[i] : null;
            List<LocalPose[]> FromTheStart()
            {
                using var fresh = new PhysicsTrack(original[0], CopyOf, Pose, rate);
                var shown = new List<LocalPose[]>();
                for (int frame = 0; frame < 200; frame++)
                {
                    fresh.Show(frame);
                    shown.Add(ReadPoses(copy));
                }
                return shown;
            }

            using var track = new PhysicsTrack(original[0], CopyOf, Pose, rate);
            void AssertSame(string what)
            {
                List<LocalPose[]> expected = FromTheStart();
                foreach (int frame in kJumps)
                {
                    track.Show(frame);
                    CollectionAssert.AreEqual(expected[frame], ReadPoses(copy), $"{what}, frame {frame}");
                }
            }
            AssertSame("Dragging");
            YaspChain chain = original[0].GetComponentInChildren<YaspChain>(true);
            chain.Gravity = 0.1f;
            Assert.IsTrue(track.SettingsChanged());
            AssertSame("Other settings");
            size = 2f;
            firstChanged = 100;
            track.AnimationChanged(firstChanged);
            AssertSame("Another animation");
            CollectionAssert.AreEqual(before, ReadPoses(original), "The original has moved.");
            chain.TipOffset = Vector3.right;
            Assert.IsFalse(track.SettingsChanged());
        }

        [Test]
        public void PosesFromATool()
        {
            Transform[] character = NewCharacter(true);
            LocalPose[] before = ReadPoses(character);
            YaspChain chain = character[0].GetComponentInChildren<YaspChain>(true);
            chain.Wind = 1f;
            YaspWind wind = New("Wind").gameObject.AddComponent<YaspWind>();
            YaspCollider hand = New("Hand of Another").gameObject.AddComponent<YaspCollider>();
            hand.IsGlobal = true;
            CharacterPreview.instance.Show(character[0]);
            for (int i = 0; i < 20; i++) CharacterPreview.instance.Advance(1f / 60f);
            CollectionAssert.AreNotEqual(before, ReadPoses(character), "The preview has to run.");

            var swing = new Dictionary<Transform, quaternion>();
            float most = 0f;
            using (var tool = new PathPreview(character[0], chain, new[] { hand }, new[] { wind }))
            {
                for (int frame = 0; frame < 60; frame++)
                {
                    quaternion turn = quaternion.RotateX(math.sin(0.3f * frame));
                    tool.Advance(1f / 60f, new Dictionary<Transform, LocalPose> { { character[3], new LocalPose(before[3].Position, turn, 1f) } }, swing);
                    most = math.max(most, math.length(swing[character[3]].value.xyz));
                }
                CollectionAssert.AreEqual(before, ReadPoses(character), "The scene has moved.");
                Assert.IsFalse(chain.BonesAreAnimated);
            }
            Assert.Greater(most, 0.01f);
            Assert.IsTrue(YaspPreview.IsRunning, "The preview goes on afterwards.");
            CharacterPreview.instance.Stop();
            CollectionAssert.AreEqual(before, ReadPoses(character));
        }

        private Transform[] NewCharacter(bool hasComponents)
        {
            Transform body = New("Body");
            Transform[] line = NewLine(body, "Head", "Hair 1", "Hair 2", "Hair 3");
            line[0].localRotation = quaternion.RotateZ(1.4f);
            if (hasComponents)
            {
                YaspChain chain = line[1].gameObject.AddComponent<YaspChain>();
                chain.Gravity = 0.6f;
                chain.Sway = 0.8f;
                chain.TipOffset = Vector3.up;
                chain.SettleSeconds = 0.3f;
            }
            return body.GetComponentsInChildren<Transform>(true);
        }

        private static LocalPose[] ReadPoses(Transform[] objects) => Array.ConvertAll(objects, PreviewPoses.Read);
    }
}
