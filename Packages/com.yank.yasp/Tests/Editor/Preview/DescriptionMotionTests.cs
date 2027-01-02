using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // A simulation that a tool runs by itself with YaspDescription.
    public class DescriptionMotionTests : DescriptionFixture
    {
        private const int kFrames = 180;
        private const int kFramesPerState = 30;

        [TearDown]
        public void RemoveDriver() => YaspSimulation.ReplaceDriver(null);

        // Its own global collider and those that are added are below the character, as the others don't move in the preview.
        [TestCase("one global collider")]
        [TestCase("global colliders that overlap")]
        [TestCase("no global collider")]
        [TestCase("wind")]
        [TestCase("wind with a range")]
        [TestCase("steady")]
        public void MovesLikeThePreview(string with)
        {
            Character character = NewCharacter();
            YaspChain chain = character.Chain;
            YaspWind wind = null;
            switch (with)
            {
                case "global colliders that overlap":
                    // The order in which they push makes a difference, and it is neither this one nor the one in the hierarchy.
                    foreach ((string name, Vector3 place) in new[] { ("Zeta", new Vector3(0.1f, 0f, 0.05f)), ("Alpha", new Vector3(-0.1f, 0f, 0.05f)), ("Middle", new Vector3(-0.1f, 0.1f, 0.05f)) })
                    {
                        YaspCollider other = New(name, character.Hand).gameObject.AddComponent<YaspCollider>();
                        other.transform.localPosition = place;
                        other.Radius = 0.12f;
                        other.IsGlobal = true;
                    }
                    break;
                case "no global collider":
                    chain.UseGlobalColliders = false;
                    break;
                case "wind":
                case "wind with a range":
                    chain.Gravity = 0f;
                    chain.Colliders = null;
                    chain.Wind = 1f;
                    wind = New("Wind").gameObject.AddComponent<YaspWind>();
                    wind.transform.localPosition = new Vector3(1f, 1f, 0f);
                    wind.transform.localRotation = quaternion.RotateY(0.8f);
                    wind.Strength = 0.6f;
                    if (with != "wind") wind.Range = 3f;
                    break;
                case "steady":
                    chain.Steadiness = 0.8f;
                    chain.SteadyMode = SteadyMode.Locomotion;
                    break;
            }
            character.TakeRest();

            var expected = new List<LocalPose[]>();
            using (var preview = new PreviewSimulation(character.Body))
            {
                preview.FindChanges();
                preview.Build(character.All.Zip(character.Rest, (obj, pose) => (obj, pose)).ToDictionary(pair => pair.obj, pair => pair.pose));
                for (int frame = 0; frame < kFrames; frame++)
                {
                    character.Pose(frame * kFrame);
                    preview.Run(kFrame, StepRule.Default);
                    expected.Add(character.ReadPoses());
                }
            }
            character.PutBack();

            YaspDescription description = YaspDescription.Read(character.Body);
            using SimScene scene = description.CreateScene(useJobs: true);
            float most = 0f;
            for (int frame = 0; frame < kFrames; frame++)
            {
                character.Pose(frame * kFrame);
                description.ReadInputs(scene);
                if (wind != null) description.SetWinds(scene, YaspWinds.Read(new[] { wind }));
                scene.Advance(kFrame);
                description.WriteOutputs(scene);
                LocalPose[] shown = character.ReadPoses();
                for (int i = 0; i < shown.Length; i++)
                {
                    string what = $"Frame {frame}, {character.All[i].name}";
                    PoseAssert.Near(expected[frame][i].Position, shown[i].Position, 1e-3f, what);
                    PoseAssert.Near(expected[frame][i].Rotation, shown[i].Rotation, 1e-3f, what);
                    PoseAssert.Near(expected[frame][i].Scale, shown[i].Scale, 1e-4f, what);
                    if (character.All[i] == character.Hair[1]) most = math.max(most, math.length(shown[i].Rotation.value - character.Rest[i].Rotation.value));
                }
            }
            Assert.Greater(most, 0.1f, "The hair has to move.");
        }

        // The character is what is below the root, wherever that is. Steadiness looks at where that one goes.
        [Test]
        public void TheRootCanBeBelowOtherObjects()
        {
            var shown = new List<List<LocalPose[]>>();
            foreach (Transform parent in new[] { null, New("Characters") })
            {
                Character character = NewCharacter(parent: parent);
                character.Chain.Steadiness = 0.8f;
                character.Chain.SteadyMode = SteadyMode.Locomotion;
                YaspDescription description = YaspDescription.Read(character.Body);
                using SimScene scene = description.CreateScene();
                shown.Add(new List<LocalPose[]>());
                for (int frame = 0; frame < kFrames; frame++)
                {
                    character.Pose(frame * kFrame);
                    description.ReadInputs(scene);
                    scene.Advance(kFrame);
                    description.WriteOutputs(scene);
                    shown[shown.Count - 1].Add(character.ReadPoses());
                }
                Assert.AreSame(character.Body, description.Nodes[description.Simulation.Chains[0].LocomotionNode]);
            }
            for (int frame = 0; frame < kFrames; frame++)
                for (int i = 0; i < shown[0][frame].Length; i++)
                    PoseAssert.Near(shown[0][frame][i].Rotation, shown[1][frame][i].Rotation, 1e-3f, $"Frame {frame}, object {i}");
        }

        // From the last state before it, and bit by bit. On this thread, in another scene, and on several threads that share the states.
        [Test]
        public void AnyFrameIsTheSameAsFromTheStart([Values(60, 30, 24)] int rate)
        {
            Character character = NewCharacter();
            YaspDescription description = YaspDescription.Read(character.Body);
            float seconds = 1f / rate;
            List<FrameInput> inputs = Record(description, character, kFrames, seconds);
            YaspWind wind = New("Wind").gameObject.AddComponent<YaspWind>();
            wind.Range = 3f;
            YaspWinds winds = YaspWinds.Read(new[] { wind });
            character.Chain.Wind = 1f;
            var expected = new List<uint[]>();
            var states = new List<SimState>();

            uint[] Run(SimScene scene, int frame)
            {
                SetInput(description, scene, inputs[frame]);
                description.SetWinds(scene, winds);
                scene.Advance(seconds);
                return Output(scene, description.Nodes.Count);
            }

            void Jump(SimScene scene, int seed)
            {
                var random = new System.Random(seed);
                for (int i = 0; i < 20; i++)
                {
                    int target = random.Next(kFrames), first = target / kFramesPerState;
                    scene.Restore(states[first]);
                    uint[] shown = null;
                    for (int frame = first * kFramesPerState; frame <= target; frame++) shown = Run(scene, frame);
                    CollectionAssert.AreEqual(expected[target], shown, $"Frame {target}");
                }
            }

            using SimScene straight = description.CreateScene(), other = description.CreateScene();
            Assert.IsTrue(description.UpdateSettings(straight) && description.UpdateSettings(other));
            for (int frame = 0; frame < kFrames; frame++)
            {
                if (frame % kFramesPerState == 0)
                {
                    states.Add(new SimState());
                    straight.Save(states[states.Count - 1]);
                }
                expected.Add(Run(straight, frame));
            }
            Jump(straight, 1);
            Jump(other, 2);

            var errors = new Exception[3];
            Thread[] threads = errors.Select((_, i) => new Thread(() =>
            {
                try
                {
                    using SimScene own = description.CreateScene();
                    Jump(own, 3 + i);
                }
                catch (Exception error)
                {
                    errors[i] = error;
                }
            })).ToArray();
            foreach (Thread thread in threads) thread.Start();
            foreach (Thread thread in threads) thread.Join();
            foreach (Exception error in errors) Assert.IsNull(error, error?.ToString());
        }

        // Without Smoothing and Hold In World, they only depend on the input of the frame.
        [TestCase(typeof(YaspPositionConstraint))]
        [TestCase(typeof(YaspRotationConstraint))]
        [TestCase(typeof(YaspScaleConstraint))]
        [TestCase(typeof(YaspParentConstraint))]
        [TestCase(typeof(YaspAimConstraint))]
        [TestCase(typeof(YaspLookAtConstraint))]
        public void ConstraintsNeedNoStates(Type type)
        {
            Character character = NewCharacter(false);
            var constraint = (YaspConstraint)character.Hat.gameObject.AddComponent(type);
            constraint.Sources.Add(new ConstraintSource(character.Hand, 0.5f));
            constraint.Sources.Add(new ConstraintSource(character.Head, 0.5f));
            constraint.Weight = 0.7f;
            constraint.SmoothingSeconds = 0.2f;
            int CountWrong(Action<YaspDescription> adjust)
            {
                YaspDescription description = YaspDescription.Read(character.Body, adjust: adjust);
                List<FrameInput> inputs = Record(description, character, 60);
                using SimScene straight = description.CreateScene(), any = description.CreateScene();
                List<uint[]> expected = inputs.Select(input => RunFrame(description, straight, input)).ToList();
                var random = new System.Random(3);
                int wrong = 0;
                for (int i = 0; i < 40; i++)
                {
                    int frame = random.Next(inputs.Count);

                    // Also without any time, such as when the user drags.
                    if (!expected[frame].SequenceEqual(RunFrame(description, any, inputs[frame], i % 2 == 0 ? 0f : kFrame))) wrong++;
                }
                return wrong;
            }
            Assert.AreEqual(0, CountWrong(d =>
            {
                foreach (ConstraintDescription found in d.Simulation.Constraints) found.Settings.SmoothingSeconds = 0f;
            }));
            Assert.Greater(CountWrong(null), 30, "With Smoothing");
            constraint.SmoothingSeconds = 0f;
            constraint.HoldInWorld = true;
            Assert.Greater(CountWrong(null), 30, "With Hold In World");
        }

        // SimScene doesn't find teleports by itself.
        [Test]
        public void TheHairComesAlongWithACut()
        {
            Character character = NewCharacter();
            YaspDescription description = YaspDescription.Read(character.Body);
            character.Pose(0f);
            FrameInput before = ReadFrame(description);
            character.Body.localPosition += new Vector3(5f, 0f, 0f);
            FrameInput after = ReadFrame(description);
            int last = description.IndexOf(character.Hair[3]);

            // In radians, at most.
            float Turn(bool isTold)
            {
                using SimScene scene = description.CreateScene();
                for (int i = 0; i < 120; i++) RunFrame(description, scene, before);
                quaternion start = scene.GetOutputWorld(last).Rotation;
                if (isTold)
                {
                    for (int i = 0; i < description.Simulation.Chains.Count; i++) scene.Block.BringChain(i);
                    scene.Block.IgnoreMovement();
                }
                float most = 0f;
                for (int i = 0; i < 20; i++)
                {
                    RunFrame(description, scene, after);
                    most = math.max(most, 2f * math.acos(math.min(1f, math.abs(math.dot(start, scene.GetOutputWorld(last).Rotation)))));
                }
                return most;
            }
            Assert.Greater(Turn(false), 1f);
            Assert.Less(Turn(true), 0.1f);
        }
    }
}
