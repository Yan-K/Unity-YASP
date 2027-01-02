using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using YanK.Yasp.Core;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Components
{
    [NoAutoStaticsCleanup]
    public class DescriptionTests : DescriptionFixture
    {
        // Tools that only have numbers, such as those on another thread, go by these.
        [Test]
        public void EveryNodeHasTheNumberThatItHasInTheScene()
        {
            Character character = NewCharacter();

            // Nothing moves, so every node shows its input.
            foreach (YaspComponent component in character.Body.GetComponentsInChildren<YaspComponent>(true)) component.enabled = false;
            YaspDescription description = YaspDescription.Read(character.Body);
            using SimScene scene = description.CreateScene();
            int count = description.Nodes.Count;
            Assert.AreEqual(count, description.Simulation.Nodes.Count);
            Assert.AreEqual(count, scene.Block.NodeCount);
            Assert.IsTrue(Enumerable.Range(0, count).Any(i => scene.Block.NodeIndex(i) != i), "The simulation has to have another order, or this shows nothing.");

            character.Pose(0.3f);
            FrameInput input = ReadFrame(description);
            character.PutBack();
            RunFrame(description, scene, input);
            int locals = 0, worlds = 0, tips = 0;
            for (int i = 0; i < count; i++)
            {
                NodeDescription node = description.Simulation.Nodes[i];
                Transform obj = description.Nodes[i];
                if (node.Virtual)
                {
                    Assert.IsNull(obj);
                    Assert.AreEqual(-1, description.IndexOf(obj));
                    Assert.AreEqual((float3)character.Chain.TipOffset, scene.GetOutputLocal(i).Position);
                    tips++;
                    continue;
                }
                Assert.AreEqual(i, description.IndexOf(obj));
                if (node.WorldInput)
                {
                    PoseAssert.Near(input.World[i].Position, scene.GetOutputWorld(i).Position, 1e-6f, obj.name);
                    PoseAssert.Near(input.World[i].Rotation, scene.GetOutputWorld(i).Rotation, 1e-6f, obj.name);
                    worlds++;
                    continue;
                }
                if (node.Parent >= 0) Assert.AreSame(obj.parent, description.Nodes[node.Parent]);
                PoseAssert.Near(input.Local[i].Position, scene.GetOutputLocal(i).Position, 1e-6f, obj.name);
                PoseAssert.Near(input.Local[i].Rotation, scene.GetOutputLocal(i).Rotation, 1e-6f, obj.name);
                locals++;
            }
            Assert.AreEqual(1, tips);
            Assert.Greater(locals, 5);
            Assert.Greater(worlds, 0);
        }

        [Test]
        public void KnowsWhatIsInIt()
        {
            Character character = NewCharacter();
            Transform other = New("Other");
            YaspChain alone = other.gameObject.AddComponent<YaspChain>();
            YaspChain still = character.Hand.gameObject.AddComponent<YaspChain>();
            YaspDescription description = YaspDescription.Read(character.Body);
            Assert.AreEqual(0, description.IndexOf(character.Chain));
            Assert.AreEqual(-1, description.IndexOf(still), "It has nothing to move.");
            Assert.AreEqual(-1, description.IndexOf(alone));
            Assert.AreEqual(-1, description.IndexOf((YaspChain)null));
            foreach (YaspConstraint constraint in new YaspConstraint[] { character.Parent, character.Aim })
            {
                ConstraintDescription found = description.Simulation.Constraints[description.IndexOf(constraint)];
                Assert.AreEqual(constraint.Kind, found.Kind);
                Assert.AreSame(constraint.transform, description.Nodes[found.Target]);
            }
            Assert.AreEqual(-1, description.IndexOf((YaspConstraint)null));
            Assert.AreEqual(-1, description.IndexOf(other));

            CollectionAssert.AreEquivalent(character.Hair.Append(character.Hat).Append(character.Eye), description.MovedNodes.Select(node => description.Nodes[node]));
            Assert.Throws<ArgumentNullException>(() => YaspDescription.Read(null));
        }

        [Test]
        public void WhatIsSwitchedOffIsInItToo()
        {
            Character character = NewCharacter();
            character.Body.gameObject.SetActive(false);
            YaspDescription description = YaspDescription.Read(character.Body);
            Assert.IsFalse(description.Simulation.Chains.Single().Active);
            Assert.AreEqual(2, description.Simulation.Constraints.Count);
            Assert.IsFalse(description.Simulation.Constraints.Any(constraint => constraint.Active));
            Assert.AreEqual(6, description.MovedNodes.Count);
        }

        [Test]
        public void ReadsThePosesFromBefore()
        {
            Character character = NewCharacter();
            var rest = character.All.Zip(character.Rest, (obj, pose) => (obj, pose)).ToDictionary(pair => pair.obj, pair => pair.pose);
            character.Hair[1].localRotation = quaternion.RotateX(1f);
            NodeDescription Bone(YaspDescription description) => description.Simulation.Nodes[description.IndexOf(character.Hair[1])];
            Assert.AreEqual(rest[character.Hair[1]], Bone(YaspDescription.Read(character.Body, rest)).Rest);
            Assert.AreEqual(PreviewPoses.Read(character.Hair[1]), Bone(YaspDescription.Read(character.Body)).Rest);
        }

        // Those of other characters, of a wall and so on.
        [Test]
        public void CollidersFromOutside()
        {
            Character character = NewCharacter();
            YaspCollider listed = New("Wall").gameObject.AddComponent<YaspCollider>();
            YaspCollider global = New("Other Hand", New("Other Character")).gameObject.AddComponent<YaspCollider>();
            YaspCollider notGlobal = New("Not Global").gameObject.AddComponent<YaspCollider>();
            YaspCollider onItself = character.Hair[2].gameObject.AddComponent<YaspCollider>();
            global.IsGlobal = onItself.IsGlobal = true;
            character.Chain.Colliders = new[] { character.Ball, listed };
            string Names(YaspDescription description) =>
                string.Join(", ", description.Simulation.Chains[0].Colliders.Select(i => description.Nodes[description.Simulation.Colliders[i].Node].name));
            Assert.AreEqual("Head, Wall, Hand", Names(YaspDescription.Read(character.Body)));

            YaspDescription all = YaspDescription.Read(character.Body, globalColliders: new[] { global, null, notGlobal, character.Palm });
            CollectionAssert.AreEquivalent(new[] { "Head", "Wall", "Hand", "Other Hand" }, Names(all).Split(new[] { ", " }, StringSplitOptions.None));
            using SimScene scene = all.CreateScene();
            int hand = all.IndexOf(global.transform);
            Assert.IsTrue(all.Simulation.Nodes[hand].WorldInput);
            global.transform.localPosition = new Vector3(1f, 2f, 3f);
            all.ReadInputs(scene);
            PoseAssert.Near(new float3(1f, 2f, 3f), scene.GetOutputWorld(hand).Position, 1e-6f, "The other hand");

            character.Chain.UseGlobalColliders = false;
            Assert.AreEqual("Head, Wall", Names(YaspDescription.Read(character.Body, globalColliders: new[] { global })));
        }

        private static readonly Dictionary<string, Action<Character>> kSettings = new Dictionary<string, Action<Character>>
        {
            { "nothing", _ => { } },
            { "gravity", character => character.Chain.Gravity = 0.1f },
            { "radius with a curve", character => character.Chain.Radius = new CurveValue(0.05f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f)) },
            { "collider", character => character.Ball.Radius = 0.2f },
            { "global collider off", character => character.Palm.enabled = false },
            { "weight", character => character.Parent.Weight = 0.3f },
            { "source", character => character.Parent.Sources[0] = new ConstraintSource(character.Hair[3], 0.2f) { PositionOffset = Vector3.up } },
            { "constraint off", character => character.Aim.Active = false },
            { "chain off", character => character.Chain.enabled = false },
            { "rest pose", character => character.Hair[1].localRotation = quaternion.RotateX(-0.2f) },
            { "animator", character => character.Body.gameObject.AddComponent<Animator>() },
        };

        private static readonly Dictionary<string, Action<Character>> kStructure = new Dictionary<string, Action<Character>>
        {
            { "tip offset", character => character.Chain.TipOffset = new Vector3(0f, 0.3f, 0f) },
            { "one more source", character => character.Aim.Sources.Add(new ConstraintSource(character.Head)) },
            { "another source", character => character.Aim.Sources[0] = new ConstraintSource(character.Hat) },
            { "list of colliders", character => character.Chain.Colliders = null },
            { "no longer global", character => character.Palm.IsGlobal = false },
            { "branch mode", character => character.Chain.BranchMode = BranchMode.Average },
            { "ignored bone", character => character.Chain.Ignored = new[] { character.Hair[3] } },
            { "one more component", character => character.Hand.gameObject.AddComponent<YaspPositionConstraint>() },
            { "component deleted", character => Object.DestroyImmediate(character.Aim) },
            { "one more bone", character => new GameObject("Hair 5").transform.SetParent(character.Hair[3], false) },
            { "order in the hierarchy", character => character.Hat.SetSiblingIndex(0) },
        };

        private static string[] Settings => kSettings.Keys.ToArray();

        private static string[] Structure => kStructure.Keys.ToArray();

        // Every bit is the same as in a simulation that is made after the change.
        [Test]
        public void TakesNewSettings([ValueSource(nameof(Settings))] string what)
        {
            Character character = NewCharacter();
            YaspDescription description = YaspDescription.Read(character.Body);
            List<FrameInput> inputs = Record(description, character, 60);
            using SimScene scene = description.CreateScene(), old = description.CreateScene();
            kSettings[what](character);
            Assert.IsTrue(description.UpdateSettings(scene));
            YaspDescription again = YaspDescription.Read(character.Body);
            using SimScene expected = again.CreateScene(), later = description.CreateScene();
            bool isDifferent = false;
            for (int frame = 0; frame < inputs.Count; frame++)
            {
                uint[] right = RunFrame(again, expected, inputs[frame]);
                CollectionAssert.AreEqual(right, RunFrame(description, scene, inputs[frame]), $"Frame {frame}");
                CollectionAssert.AreEqual(right, RunFrame(description, later, inputs[frame]), $"Frame {frame}, made from the same description later");
                isDifferent |= !right.SequenceEqual(RunFrame(description, old, inputs[frame]));
            }

            // With an Animator, the first bone can't be put somewhere else. Nothing does that here.
            Assert.AreEqual(what != "nothing" && what != "animator", isDifferent, "Whether the change can be seen");
        }

        [Test]
        public void KeepsTheOldOneWhenTheStructureIsNew([ValueSource(nameof(Structure))] string what)
        {
            Character character = NewCharacter();
            YaspDescription description = YaspDescription.Read(character.Body);
            List<FrameInput> inputs = Record(description, character, 20);
            using SimScene scene = description.CreateScene(), untouched = description.CreateScene();
            SimDescription simulation = description.Simulation;
            IReadOnlyList<Transform> nodes = description.Nodes;
            character.Chain.Gravity = 0f;
            kStructure[what](character);
            Assert.IsFalse(description.UpdateSettings(scene));
            Assert.AreSame(simulation, description.Simulation);
            Assert.AreSame(nodes, description.Nodes);
            foreach (FrameInput input in inputs) CollectionAssert.AreEqual(RunFrame(description, untouched, input), RunFrame(description, scene, input));
            using SimScene other = YaspDescription.Read(character.Body).CreateScene();
        }

        [Test]
        public void WithoutTheCharacterThereIsNothingToUpdate()
        {
            Character character = NewCharacter();
            YaspDescription description = YaspDescription.Read(character.Body);
            using SimScene scene = description.CreateScene();
            Object.DestroyImmediate(character.Body.gameObject);
            Assert.IsFalse(description.UpdateSettings(scene));

            // Everything stays where it was.
            description.ReadInputs(scene);
            scene.Advance(kFrame);
            description.WriteOutputs(scene);
            PoseAssert.Near(new float3(0f, 1.5f, 0f), scene.GetOutputWorld(description.Simulation.Nodes[description.IndexOf(character.Hair[0])].Parent).Position, 1e-5f, "Head");
        }

        // What was switched on meanwhile starts like in Play Mode, in every scene that was made from the description.
        [Test]
        public void SwitchesOnLater()
        {
            Character character = NewCharacter();
            YaspComponent[] components = { character.Chain, character.Parent, character.Aim };
            foreach (YaspComponent component in components) component.enabled = false;
            YaspDescription description = YaspDescription.Read(character.Body);
            FrameInput input = Record(description, character, 1).Single();
            using SimScene first = description.CreateScene(), second = description.CreateScene();
            SimScene[] scenes = { first, second };
            int bone = description.IndexOf(character.Hair[1]);
            void Run(int frames)
            {
                for (int i = 0; i < frames; i++)
                    foreach (SimScene scene in scenes) RunFrame(description, scene, input);
            }
            void Switch(bool on)
            {
                foreach (YaspComponent component in components) component.enabled = on;
                foreach (SimScene scene in scenes) Assert.IsTrue(description.UpdateSettings(scene));
            }

            // How far the hair has come in its first frame.
            float Swing(SimScene scene) => math.length(scene.GetOutputLocal(bone).Rotation.value - input.Local[bone].Rotation.value);
            Run(5);
            foreach (SimScene scene in scenes) Assert.Less(Swing(scene), 1e-6f);
            Switch(true);
            Run(1);
            float settled = Swing(first);
            Assert.Greater(settled, 0.02f);
            Assert.AreEqual(settled, Swing(second));

            Switch(false);
            Run(5);
            Assert.Less(Swing(first), 1e-6f);
            Switch(true);
            Run(1);
            Assert.AreEqual(settled, Swing(first), 1e-5f, "It settles every time.");
            Assert.AreEqual(Swing(first), Swing(second));

            Switch(false);
            character.Chain.SettleSeconds = 0f;
            Run(5);
            Switch(true);
            Run(1);
            Assert.Less(Swing(first), 0.5f * settled);
        }

        // The preview and Play Mode still have to hear about it.
        [Test]
        public void TakesNoChangesAwayFromTheComponents()
        {
            Character character = NewCharacter();
            character.Chain.TakeChanges();
            YaspDescription description = YaspDescription.Read(character.Body);
            using SimScene scene = description.CreateScene();
            character.Chain.ResetMotion();
            character.Chain.Gravity = 0.2f;
            Assert.IsTrue(description.UpdateSettings(scene));
            Assert.AreEqual(ComponentChanges.Reset, character.Chain.TakeChanges() & ComponentChanges.Reset);
        }

        [Test]
        public void AdjustStays()
        {
            Character character = NewCharacter();
            bool isAnimated = true;
            YaspDescription description = YaspDescription.Read(character.Body, adjust: d =>
            {
                d.Simulation.Chains[d.IndexOf(character.Chain)].Motion.BonesAreAnimated = isAnimated;
                foreach (ConstraintDescription constraint in d.Simulation.Constraints) constraint.Settings.SmoothingSeconds = 0f;
            });
            using SimScene scene = description.CreateScene();
            void AssertAnimated(bool expected)
            {
                Assert.AreEqual(expected, scene.Block.Data.Chains[0].BonesAreAnimated);
                for (int i = 0; i < 2; i++) Assert.AreEqual(0f, scene.Block.Data.Constraints[i].Settings.SmoothingSeconds);
                Assert.IsFalse(character.Chain.BonesAreAnimated);
                Assert.AreEqual(0.1f, character.Parent.SmoothingSeconds);
            }
            AssertAnimated(true);
            character.Chain.Gravity = 0.2f;
            Assert.IsTrue(description.UpdateSettings(scene));
            AssertAnimated(true);
            Assert.AreEqual(0.2f, scene.Block.Data.JointSettings[0].Gravity, 1e-6f);

            isAnimated = false;
            Assert.IsTrue(description.UpdateSettings(scene));
            AssertAnimated(false);
        }

        // Adjust comes before the comparison, or something that it always changes would count as new every time.
        [Test]
        public void AdjustCanLeaveAColliderOut()
        {
            Character character = NewCharacter();
            YaspDescription description = YaspDescription.Read(character.Body, adjust: d => d.Simulation.Chains[0].Colliders.Clear());
            using SimScene scene = description.CreateScene();
            character.Chain.Gravity = 0.2f;
            Assert.IsTrue(description.UpdateSettings(scene));
            Assert.AreEqual(0.2f, scene.Block.Data.JointSettings[0].Gravity, 1e-6f);
            Assert.IsEmpty(description.Simulation.Chains[0].Colliders);
        }

        [Test]
        public void AdjustCanNotAddAnything()
        {
            Character character = NewCharacter();
            var adds = new Action<SimDescription>[]
            {
                simulation => simulation.Nodes.Add(new NodeDescription()), simulation => simulation.Chains.RemoveAt(0),
                simulation => simulation.Constraints.RemoveAt(0), simulation => simulation.Colliders.Add(new ColliderDescription())
            };
            foreach (Action<SimDescription> add in adds)
                Assert.Throws<InvalidOperationException>(() => YaspDescription.Read(character.Body, adjust: d => add(d.Simulation)));

            Action<SimDescription> later = _ => { };
            YaspDescription description = YaspDescription.Read(character.Body, adjust: d => later(d.Simulation));
            using SimScene scene = description.CreateScene();
            SimDescription before = description.Simulation;
            later = adds[0];
            Assert.Throws<InvalidOperationException>(() => description.UpdateSettings(scene));
            Assert.AreSame(before, description.Simulation);
        }

        // Without an Animator above it, a first bone goes wherever it is put. Otherwise only an animation can do that, and that doesn't count with
        // Bones Are Animated off.
        [Test]
        public void AFirstBoneGoesWhereItIsPut([Values] bool hasAnimator, [Values] bool isAtTheTop)
        {
            Transform pole = isAtTheTop ? null : New("Pole");
            Transform[] flag = NewLine(pole, "Flag", "Cloth 1", "Cloth 2");
            flag[0].localPosition = Vector3.zero;
            YaspChain chain = flag[0].gameObject.AddComponent<YaspChain>();
            if (hasAnimator) (pole != null ? pole : flag[0]).gameObject.AddComponent<Animator>();
            YaspDescription description = YaspDescription.Read(pole != null ? pole : flag[0]);
            using SimScene scene = description.CreateScene();
            int root = description.IndexOf(flag[0]);
            var pose = new LocalPose(float3.zero, quaternion.RotateY(0.5f), 1f);
            void Move(float meters)
            {
                for (int i = 0; i < 10; i++)
                {
                    pose.Position.x += 0.1f * meters;
                    description.SetInput(scene, root, pose);
                    scene.Advance(kFrame);
                }
            }

            // One on the first bone itself isn't above it.
            bool stays = hasAnimator && !isAtTheTop;
            Assert.AreEqual(!stays, scene.Block.Data.Chains[0].RootMoves);
            Move(1f);
            Assert.AreEqual(stays ? 0f : 1f, scene.GetOutputWorld(root).Position.x, 1e-4f);

            // It stays there with other settings, also if it isn't put there again.
            chain.Gravity = 0.5f;
            Assert.IsTrue(description.UpdateSettings(scene));
            scene.Advance(kFrame);
            Assert.AreEqual(stays ? 0f : 1f, scene.GetOutputWorld(root).Position.x, 1e-4f);

            // Nothing that isn't a number, and then the next pose counts again.
            description.SetInput(scene, root, new LocalPose(float.NaN, quaternion.identity, 1f));
            scene.Advance(kFrame);
            Assert.AreEqual(stays ? 0f : 1f, scene.GetOutputWorld(root).Position.x, 1e-4f);
            Move(1f);
            Assert.AreEqual(stays ? 0f : 2f, scene.GetOutputWorld(root).Position.x, 1e-4f);
            if (stays || isAtTheTop) return;

            pole.gameObject.AddComponent<Animator>();
            Assert.IsTrue(description.UpdateSettings(scene));
            Move(1f);
            Assert.AreEqual(0f, scene.GetOutputWorld(root).Position.x, 1e-4f, "Now there is an Animator.");
            Assert.IsFalse(scene.Block.Data.Chains[0].RootMoves);
        }

        [Test]
        public void TheEndOfALastBoneNeedsNoInput()
        {
            Character character = NewCharacter();
            YaspDescription description = YaspDescription.Read(character.Body);
            using SimScene scene = description.CreateScene(), other = description.CreateScene();
            FrameInput input = Record(description, character, 1).Single();
            int tip = description.Simulation.Nodes.FindIndex(node => node.Virtual);
            for (int frame = 0; frame < 20; frame++)
            {
                SetInput(description, scene, input);
                SetInput(description, other, input);
                description.SetInput(other, tip, new LocalPose(new float3(3f, 2f, 1f), quaternion.RotateX(1f), 0f));
                scene.Advance(kFrame);
                other.Advance(kFrame);
                CollectionAssert.AreEqual(Output(scene, description.Nodes.Count), Output(other, description.Nodes.Count));
            }
        }

        [Test]
        public void ACopyCanBeShownInstead()
        {
            Character character = NewCharacter(), copy = NewCharacter(false);
            YaspDescription description = YaspDescription.Read(character.Body);
            using SimScene scene = description.CreateScene();
            Func<Transform, Transform> copyOf = character.CopyIn(copy);

            // This one has no copy, so it is read from the character, and nothing is written for it.
            Transform alone = character.Hair[2];
            Transform Find(Transform obj) => obj == alone ? null : copyOf(obj);
            copy.Pose(0.3f);
            LocalPose[] animated = copy.ReadPoses();
            LocalPose left = PreviewPoses.Read(copy.Hair[2]);
            description.ReadInputs(scene, Find);
            for (int i = 0; i < 10; i++) scene.Advance(kFrame);
            description.WriteOutputs(scene, Find);
            CollectionAssert.AreEqual(character.Rest, character.ReadPoses(), "The character has moved.");
            Assert.AreEqual(left, PreviewPoses.Read(copy.Hair[2]));
            LocalPose[] shown = copy.ReadPoses();
            for (int i = 0; i < shown.Length; i++)
            {
                bool moves = copy.All[i] == copy.Hat || copy.All[i] == copy.Eye || (copy.All[i] != copy.Hair[2] && copy.Hair.Contains(copy.All[i]));
                if (!moves) Assert.AreEqual(animated[i], shown[i], copy.All[i].name);
                else PoseAssert.Near(scene.GetOutputLocal(description.IndexOf(character.All[i])).Rotation, shown[i].Rotation, 1e-6f, copy.All[i].name);
            }
            Assert.AreNotEqual(animated[Array.IndexOf(copy.All, copy.Hair[1])], PreviewPoses.Read(copy.Hair[1]));
        }

        // Mirrored by more than one object, which a matrix alone doesn't tell.
        [Test]
        public void ReadsMirroredObjects()
        {
            Transform[] line = NewLine(null, "Top", "Middle", "Head", "Hair 1", "Hair 2");
            line[0].localScale = new Vector3(-1f, 3f, 1f);
            line[1].localScale = new Vector3(1f, -1f, 2f);
            line[2].localScale = new Vector3(2f, 1f, -1f);
            line[1].localRotation = quaternion.RotateZ(0.9f);
            line[2].localRotation = quaternion.RotateX(0.8f);
            line[3].gameObject.AddComponent<YaspChain>();
            YaspDescription description = YaspDescription.Read(line[0]);
            using SimScene scene = description.CreateScene();
            description.ReadInputs(scene);
            Assert.AreEqual(new float3(-1f, -1f, -1f), scene.GetOutputWorld(description.IndexOf(line[2])).Mirror);
        }

        [Test]
        public void EveryChainGetsTheWindWhereItIs()
        {
            Character character = NewCharacter();
            YaspChain far = New("Flag", character.Body).gameObject.AddComponent<YaspChain>();
            New("Cloth", far.transform).localPosition = Vector3.up;
            far.transform.localPosition = new Vector3(0f, 0f, 4f);
            YaspWind everywhere = NewWind("Everywhere", 0.2f, 0f), close = NewWind("Close", 0.6f, 2f), off = NewWind("Off", 1f, 0f);
            close.transform.localRotation = quaternion.RotateY(1f);
            off.enabled = false;
            YaspDescription description = YaspDescription.Read(character.Body);
            using SimScene scene = description.CreateScene();
            YaspWinds winds = YaspWinds.Read(new[] { everywhere, null, close, off });

            character.Body.localPosition = new Vector3(0f, 0f, 1f);
            description.ReadInputs(scene);
            description.SetWinds(scene, winds);
            ChainWind hair = scene.Block.GetWind(description.IndexOf(character.Chain)), flag = scene.Block.GetWind(description.IndexOf(far));

            // The place in this frame, which nothing has worked out yet.
            Assert.AreEqual(winds.At(character.Hair[0].position).Strength, hair.Strength, 1e-5f);
            Assert.AreNotEqual(winds.At(new Vector3(0f, 1.7f, 0f)).Strength, hair.Strength);
            Assert.AreEqual(0.2f, flag.Strength, 1e-6f);
            PoseAssert.Near(new float3(0f, 0f, 1f), flag.Direction, 1e-5f, "Direction");

            description.SetWinds(scene, YaspWinds.Read(new YaspWind[0]));
            Assert.AreEqual(0f, scene.Block.GetWind(0).Strength);
            description.SetWinds(scene, winds);
            description.SetWinds(scene, null);
            Assert.AreEqual(0f, scene.Block.GetWind(0).Strength);
            Assert.Throws<ArgumentNullException>(() => YaspWinds.Read(null));
        }

        private YaspWind NewWind(string name, float strength, float range)
        {
            YaspWind wind = New(name).gameObject.AddComponent<YaspWind>();
            wind.Strength = strength;
            wind.Range = range;
            return wind;
        }
    }
}
