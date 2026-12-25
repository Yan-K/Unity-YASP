using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Components
{
    public class SceneDescriptionTests : SceneFixture
    {
        [Test]
        public void ChainHasItsBonesAndTheirParent()
        {
            Transform[] line = NewLine(null, "Body", "Head", "Hair", "Middle", "End");
            YaspChain chain = AddChain(line[2]);
            chain.TipOffset = new Vector3(0f, 0.5f, 0f);

            SceneDescription scene = Build(line[0], chain);
            Assert.IsEmpty(scene.Problems);
            // The pose of the head comes from the scene. The body is only needed for SteadyMode.Locomotion.
            Assert.AreEqual(new[] { "Head", "Hair", "Middle", "End", null, "Body" }, NodeNames(scene));
            Assert.AreEqual(5, scene.Simulation.Chains[0].LocomotionNode);
            Assert.AreEqual(new[] { -1, 0, 1, 2, 3, -1 }, scene.Simulation.Nodes.Select(node => node.Parent).ToArray());
            Assert.AreEqual(new[] { true, false, false, false, false, true }, scene.Simulation.Nodes.Select(node => node.WorldInput).ToArray());
            Assert.AreEqual(new[] { false, false, false, false, true, false }, scene.Simulation.Nodes.Select(node => node.Virtual).ToArray());
            Assert.AreEqual(new float3(0f, 0.5f, 0f), scene.Simulation.Nodes[4].Rest.Position);
            Assert.AreEqual(new float3(0f, 1f, 0f), scene.Simulation.Nodes[2].Rest.Position);
            Assert.AreEqual(new[] { 1, 2, 3, 4 }, scene.Simulation.Chains.Single().Nodes);
            Assert.AreSame(chain, scene.Chains.Single().Component);
            Assert.AreEqual(new[] { 0f, 1f / 3f, 2f / 3f, 1f }, scene.Chains[0].CurvePositions.Select(position => position.Joint).ToArray());
        }

        [Test]
        public void ChainHasItsSettings()
        {
            Transform[] line = NewLine(null, "Head", "Hair", "End");
            YaspChain chain = AddChain(line[1]);
            chain.BranchMode = BranchMode.Average;
            chain.BonesAreAnimated = true;
            chain.TipOffset = Vector3.up;
            chain.ReturnStrength = new CurveValue(0.6f, AnimationCurve.Linear(0f, 1f, 1f, 0.5f));
            SceneDescription scene = Build(line[0], chain);
            ChainDescription description = scene.Simulation.Chains.Single();
            Assert.AreEqual(BranchTurn.Average, description.BranchTurn);
            Assert.IsTrue(description.Motion.BonesAreAnimated);
            Assert.AreEqual(3, description.Motion.Joints.Length);
            Assert.AreEqual(0.6f, description.Motion.Joints[0].ReturnStrength, 1e-6f);
            Assert.AreEqual(0.3f, description.Motion.Joints[1].ReturnStrength, 1e-6f);

            // The driver does this when settings change.
            chain.ReturnStrength = 0.2f;
            scene.Chains[0].ReadMotion(description.Motion);
            Assert.AreEqual(0.2f, description.Motion.Joints[1].ReturnStrength, 1e-6f);
        }

        [Test]
        public void RootWithoutParent()
        {
            Transform[] line = NewLine(null, "Root", "End");
            SceneDescription scene = Build(line[0], AddChain(line[0]));
            Assert.AreEqual(new[] { "Root", "End" }, NodeNames(scene));
            Assert.AreEqual(-1, scene.Simulation.Nodes[0].Parent);
            Assert.IsFalse(scene.Simulation.Nodes[0].WorldInput);
            Assert.AreEqual(-1, scene.Simulation.Chains[0].LocomotionNode);
        }

        [Test]
        public void IgnoredBonesAndOtherChainsAreLeftOut()
        {
            Transform body = New("Body");
            Transform[] skirt = NewLine(body, "Skirt", "Front", "Front End");
            Transform[] ribbon = NewLine(skirt[0], "Ribbon", "Ribbon End");
            Transform[] pocket = NewLine(skirt[0], "Pocket", "Pocket End");
            YaspChain chain = AddChain(skirt[0]);
            chain.Ignored = new[] { null, pocket[0], null };
            YaspChain other = AddChain(body);
            other.Root = ribbon[0];

            SceneDescription scene = Build(body, chain, other);
            Assert.IsEmpty(scene.Problems);
            Assert.AreEqual(new[] { "Ribbon", "Ribbon End" }, ChainNames(scene, other));
            Assert.AreEqual(new[] { "Skirt", "Front", "Front End" }, ChainNames(scene, chain));

            // The other chain keeps its bones when it is switched off.
            other.enabled = false;
            scene = Build(body, chain, other);
            Assert.AreEqual(new[] { "Skirt", "Front", "Front End" }, ChainNames(scene, chain));
            Assert.IsFalse(scene.Simulation.Chains[LinkOf(scene, other)].Active);
            Assert.IsTrue(scene.Simulation.Chains[LinkOf(scene, chain)].Active);

            chain.ExcludeOtherChains = false;
            scene = Build(body, chain, other);
            Assert.AreEqual(new[] { "Skirt", "Front", "Front End", "Ribbon", "Ribbon End" }, ChainNames(scene, chain));
            AssertProblem(scene, ProblemKind.SharedObject, chain, ribbon[0], other: other);
        }

        [Test]
        public void EveryBranchGetsATip()
        {
            Transform root = New("Root");
            NewLine(root, "A", "A End");
            NewLine(root, "B");
            YaspChain chain = AddChain(root);
            chain.TipOffset = Vector3.up;
            SceneDescription scene = Build(root, chain);
            Assert.AreEqual(new[] { "Root", "A", "A End", null, "B", null }, ChainNames(scene, chain));
            // The root stays still, but it counts.
            Assert.AreEqual(new[] { 0f, 1f / 3f, 2f / 3f, 1f, 1f / 3f, 2f / 3f }, scene.Chains[0].CurvePositions.Select(position => position.Joint).ToArray());
        }

        [Test]
        public void ChainWithoutLengthIsLeftOut()
        {
            Transform root = New("Root");
            YaspChain chain = AddChain(root);
            AssertLeftOut(root, chain, ProblemKind.NothingToMove, root);
            NewLine(root, "A");
            Assert.AreEqual(1, Build(root, chain).Simulation.Chains.Count);

            // Nothing turns: the root stays in place, and its children are ends.
            NewLine(root, "B");
            AssertLeftOut(root, chain, ProblemKind.NothingToMove, root);
            chain.BranchMode = BranchMode.Average;
            Assert.AreEqual(1, Build(root, chain).Simulation.Chains.Count);
            chain.BranchMode = BranchMode.Still;
            chain.TipOffset = Vector3.up;
            Assert.AreEqual(1, Build(root, chain).Simulation.Chains.Count);

            chain.Ignored = new[] { root };
            AssertLeftOut(root, chain, ProblemKind.NothingToMove, root);
        }

        [Test]
        public void CollidersHaveTheirShape()
        {
            Transform[] line = NewLine(null, "Head", "Hair", "End");
            YaspChain chain = AddChain(line[1]);
            var collider = line[0].gameObject.AddComponent<YaspCollider>();
            collider.Shape = ColliderShape.Capsule;
            collider.Radius = 0.2f;
            collider.Height = 0.7f;
            collider.Position = new Vector3(1f, 2f, 3f);
            collider.RotationDegrees = new Vector3(0f, 90f, 0f);
            collider.KeepInside = true;
            chain.Colliders = new[] { collider };
            ColliderSettings settings = Build(line[0], chain).Simulation.Colliders.Single().Settings;
            Assert.AreEqual(ColliderKind.Capsule, settings.Kind);
            Assert.AreEqual(0.2f, settings.Radius);
            Assert.AreEqual(0.7f, settings.Height);
            Assert.AreEqual(new float3(1f, 2f, 3f), settings.Position);
            PoseAssert.Near(quaternion.RotateY(math.PI / 2f), settings.Rotation, 1e-6f, "Rotation");
            Assert.IsTrue(settings.Inside);
            Assert.IsFalse(settings.BonesAsSpheres);
        }

        // Settings that are read in every frame only go into the simulation when any bit of them has changed.
        [Test]
        public void OnlySettingsThatChangeAreWritten()
        {
            var last = new LastWritten<ColliderSettings>();
            var settings = new ColliderSettings { Kind = ColliderKind.Capsule, Radius = 0.2f, Rotation = quaternion.identity };
            Assert.IsTrue(last.Changes(settings), "The first time");
            Assert.IsFalse(last.Changes(settings), "The same");
            settings.BonesAsSpheres = true;
            Assert.IsTrue(last.Changes(settings), "A flag");
            settings.Position.z = -0f;
            Assert.IsTrue(last.Changes(settings), "Minus zero");
            settings.Radius = float.NaN;
            Assert.IsTrue(last.Changes(settings), "NaN");
            Assert.IsFalse(last.Changes(settings), "NaN again");
            settings.Radius = 0.2f;
            Assert.IsTrue(last.Changes(settings), "Back");
        }

        [Test]
        public void SourcesThatMoveComeWithEverythingInBetween()
        {
            Transform body = New("Body");
            Transform[] tail = NewLine(body, "Tail", "Tail End");
            Transform[] charm = NewLine(tail[1], "Ring", "Charm");
            Transform light = New("Light", body);
            Transform other = New("Other character");
            YaspChain chain = AddChain(tail[0]);
            chain.Ignored = new[] { charm[0] };
            var constraint = light.gameObject.AddComponent<YaspPositionConstraint>();
            constraint.Weight = 0.5f;
            constraint.Sources.Add(new ConstraintSource(charm[1], 2f));
            constraint.Sources.Add(new ConstraintSource(null));
            constraint.Sources.Add(new ConstraintSource(other));

            SceneDescription scene = Build(body, chain, constraint);
            CollectionAssert.AreEquivalent(new[] { "Body", "Tail", "Tail End", "Ring", "Charm", "Light", "Other character" }, NodeNames(scene));
            // The other character can't have a parent here, but its local pose is needed.
            Assert.AreEqual(new[] { "Body" }, scene.Nodes.Where((_, i) => scene.Simulation.Nodes[i].WorldInput).Select(node => node.name).ToArray());
            Assert.AreEqual(-1, scene.Simulation.Nodes[IndexOf(scene, other)].Parent);
            Assert.AreEqual("Ring", scene.Nodes[scene.Simulation.Nodes[IndexOf(scene, charm[1])].Parent].name);

            ConstraintDescription description = scene.Simulation.Constraints.Single();
            Assert.AreEqual(ConstraintKind.Position, description.Kind);
            Assert.AreEqual(IndexOf(scene, light), description.Target);
            Assert.AreEqual(0.5f, description.Weight);
            Assert.AreEqual(new[] { IndexOf(scene, charm[1]), IndexOf(scene, other) }, description.Sources.Select(source => source.Node).ToArray());
            Assert.AreEqual(new[] { 2f, 1f }, description.Sources.Select(source => source.Weight).ToArray());
            Assert.AreEqual(new[] { 0, 2 }, scene.Constraints.Single().SourceItems);
            Assert.IsTrue(description.HasEmptySources);
            AssertProblem(scene, ProblemKind.MissingSource, constraint, item: 1);
        }

        [Test]
        public void UpObjectHasANode()
        {
            Transform body = New("Body");
            Transform up = New("Up", body);
            var aim = New("Eye", body).gameObject.AddComponent<YaspAimConstraint>();
            aim.UpObject = up;
            Assert.AreEqual(-1, Build(body, aim).Simulation.Constraints[0].UpNode);
            aim.UpMode = AimUpMode.TowardObject;
            SceneDescription scene = Build(body, aim);
            Assert.AreEqual(IndexOf(scene, up), scene.Simulation.Constraints[0].UpNode);

            var lookAt = New("Other eye", body).gameObject.AddComponent<YaspLookAtConstraint>();
            lookAt.UpObject = up;
            lookAt.UseUpObject = true;
            scene = Build(body, lookAt);
            Assert.AreEqual(IndexOf(scene, up), scene.Simulation.Constraints[0].UpNode);
        }

        [Test]
        public void CollidersAreSharedAndMissingOnesSkipped()
        {
            Transform body = New("Body");
            YaspChain left = AddChain(NewLine(body, "Left", "Left End")[0]);
            YaspChain right = AddChain(NewLine(body, "Right", "Right End")[0]);
            YaspCollider head = New("Head", body).gameObject.AddComponent<YaspCollider>();
            // Moves with a bone of the other chain.
            YaspCollider hand = NewComponent<YaspCollider>("Hand");
            hand.Root = right.transform.GetChild(0);
            YaspCollider lost = NewComponent<YaspCollider>("Lost");
            lost.Root = New("Gone");
            UnityEngine.Object.DestroyImmediate(lost.Root.gameObject);
            left.Colliders = new[] { head, null, hand, head, lost };
            right.Colliders = new[] { hand };

            SceneDescription scene = Build(body, left, right, head);
            Assert.AreEqual(new[] { head, hand }, scene.Colliders);
            Assert.AreEqual(new[] { 0, 1 }, scene.Simulation.Chains[LinkOf(scene, left)].Colliders);
            Assert.AreEqual(new[] { 1 }, scene.Simulation.Chains[LinkOf(scene, right)].Colliders);
            Assert.AreEqual("Right End", scene.Nodes[scene.Simulation.Colliders[1].Node].name);
            Assert.AreEqual(2, scene.Problems.Count);
            AssertProblem(scene, ProblemKind.MissingCollider, left, item: 1);
            AssertProblem(scene, ProblemKind.MissingSubject, lost);

            // It stays in the description when it is switched off, so that it can come back without building everything again.
            hand.enabled = false;
            scene = Build(body, left, right, head);
            Assert.AreEqual(new[] { true, false }, scene.Simulation.Colliders.Select(collider => collider.Active).ToArray());
        }

        // Chains can wait for what only constraints move, so it is where it ends up in the same frame. All others come from the last one.
        [Test]
        public void GlobalCollidersThatAConstraintMovesAreInEveryList()
        {
            Transform body = New("Body"), target = New("Target", body);
            YaspChain left = AddChain(NewLine(body, "Left", "Left End")[0]);
            YaspChain right = AddChain(NewLine(body, "Right", "Right End")[0]);
            YaspCollider still = AddGlobal(New("Still", body)), own = New("Own", body).gameObject.AddComponent<YaspCollider>();
            Transform arm = New("Arm", body);
            YaspCollider hand = AddGlobal(New("Hand", arm));
            YaspConstraint constraint = AddFollower(arm, target);
            left.Colliders = new[] { own };
            right.Colliders = new[] { hand };
            YaspComponent[] all = { left, right, constraint, still, hand };

            SceneDescription scene = Build(body, all);
            Assert.IsEmpty(scene.Problems);
            CollectionAssert.AreEqual(new[] { own, hand }, scene.Colliders, "Nobody here moves the other one.");
            CollectionAssert.AreEqual(new[] { 1 }, scene.MovedGlobals);
            CollectionAssert.AreEqual(new[] { 0, 1 }, scene.Simulation.Chains[LinkOf(scene, left)].Colliders, "After those that the user chose.");
            CollectionAssert.AreEqual(new[] { 1 }, scene.Simulation.Chains[LinkOf(scene, right)].Colliders, "Only once.");
            using (var simulation = new SimScene(scene.Simulation))
            {
                Assert.AreEqual(1, simulation.Block.Data.Islands.Length, "They wait for the constraint.");
                Assert.AreSame(constraint, ComponentOf(scene, simulation.Block.Data.Tasks[0]));
            }

            left.UseGlobalColliders = false;
            scene = Build(body, all);
            CollectionAssert.AreEqual(new[] { 0 }, scene.Simulation.Chains[LinkOf(scene, left)].Colliders);
            CollectionAssert.AreEqual(new[] { 1 }, scene.MovedGlobals, "Other characters still need it.");
            hand.IsGlobal = false;
            scene = Build(body, all);
            CollectionAssert.IsEmpty(scene.MovedGlobals);
        }

        // A constraint can make a hand follow the hair. If the hair waited for the hand, both would wait for each other.
        [Test]
        public void ChainsDontWaitForGlobalCollidersThatFollowAChain([Values("bone", "below an ignored bone", "source", "source of a source", "up", "other chain")] string way)
        {
            Transform body = New("Body");
            Transform[] hair = NewLine(body, "Hair", "Hair End"), tail = NewLine(body, "Tail", "Tail End");
            Transform hand = New("Hand", body), between = New("Between", body);
            YaspChain chain = AddChain(hair[0]);
            var all = new List<YaspComponent> { chain };
            if (way == "other chain") all.Add(AddChain(tail[0]));
            Transform onBone = New("On a bone", hair[1]);
            if (way == "below an ignored bone") chain.Ignored = new[] { onBone };
            Transform on = way == "bone" ? onBone : way == "below an ignored bone" ? New("Below it", onBone) : way == "other chain" ? tail[1] : hand;
            YaspCollider collider = AddGlobal(on);
            all.Add(collider);
            if (way == "source") all.Add(AddFollower(hand, onBone));
            if (way == "source of a source")
            {
                all.Add(AddFollower(hand, between));
                all.Add(AddFollower(between, hair[1]));
            }
            if (way == "up")
            {
                var aim = hand.gameObject.AddComponent<YaspAimConstraint>();
                aim.Sources.Add(new ConstraintSource(between));
                aim.UpMode = AimUpMode.TowardObject;
                aim.UpObject = hair[1];
                all.Add(aim);
            }

            SceneDescription scene = Build(body, all.ToArray());
            Assert.IsEmpty(scene.Problems);
            Assert.AreEqual(1, scene.MovedGlobals.Count);
            Assert.AreSame(collider, scene.Colliders[scene.MovedGlobals[0]]);
            foreach (ChainDescription description in scene.Simulation.Chains) CollectionAssert.IsEmpty(description.Colliders);
            using var simulation = new SimScene(scene.Simulation);
            Assert.IsEmpty(simulation.Block.Loops);
        }

        [Test]
        public void GlobalCollidersOutsideOrWithoutAnObjectAreLeftOut()
        {
            Transform body = New("Body");
            YaspChain chain = AddChain(NewLine(body, "Hair", "Hair End")[0]);
            YaspCollider outside = AddGlobal(New("Outside")), gone = AddGlobal(New("Hand", body)), newer = AddGlobal(chain.transform.GetChild(0));
            gone.Root = New("Gone");
            UnityEngine.Object.DestroyImmediate(gone.Root.gameObject);
            ((IVersionedData)newer).DataVersion = 99;
            SceneDescription scene = Build(body, chain, outside, gone, newer);
            Assert.IsEmpty(scene.Colliders);
            Assert.IsEmpty(scene.MovedGlobals);
            Assert.IsEmpty(scene.Problems);
        }

        [Test]
        public void BrokenComponentsAreLeftOut()
        {
            Transform body = New("Body");
            YaspChain chain = AddChain(NewLine(body, "Hair", "End")[0]);
            DataVersionTests.MakeNewer(chain);
            AssertLeftOut(body, chain, ProblemKind.NewerVersion);

            var constraint = New("Constraint", body).gameObject.AddComponent<YaspRotationConstraint>();
            constraint.ConstrainedObject = New("Target", body);
            UnityEngine.Object.DestroyImmediate(constraint.ConstrainedObject.gameObject);
            AssertLeftOut(body, constraint, ProblemKind.MissingSubject);

            Transform outside = New("Outside");
            constraint.ConstrainedObject = outside;
            AssertLeftOut(body, constraint, ProblemKind.OutsideRoot, outside);
            // Only the target counts, not where the component is.
            Assert.IsEmpty(Build(outside, constraint).Problems);
        }

        [Test]
        public void SharedObjectsAreReportedOnceAndConstraintsRunFirst()
        {
            Transform body = New("Body");
            Transform[] line = NewLine(body, "Hair", "Middle", "End");
            var before = line[0].gameObject.AddComponent<YaspRotationConstraint>();
            YaspChain chain = AddChain(line[0]);
            YaspChain twin = AddChain(line[0]);
            // Doesn't get in the way of the others.
            var scale = line[0].gameObject.AddComponent<YaspScaleConstraint>();

            SceneDescription scene = Build(body, scale, twin, chain, before, chain, null);
            Assert.AreEqual(3, scene.Problems.Count);
            AssertProblem(scene, ProblemKind.SharedObject, chain, line[0], other: before);
            AssertProblem(scene, ProblemKind.SharedObject, twin, line[0], other: before);
            AssertProblem(scene, ProblemKind.SharedObject, twin, line[0], other: chain);

            SimTask[] tasks = new SimLayout(scene.Simulation).Tasks;
            Assert.AreEqual(new YaspComponent[] { before, scale, chain, twin }, tasks.Select(task => ComponentOf(scene, task)).ToArray());
        }

        [Test]
        public void TailBoundToTheHipsStartsFromThere([Values] bool chainComesFirst)
        {
            Transform body = New("Body");
            Transform hips = New("Hips", body);
            Transform[] tail = NewLine(body, "Tail", "Tail 2", "Tail 3");
            YaspChain chain = chainComesFirst ? AddChain(tail[0]) : null;
            var constraint = tail[0].gameObject.AddComponent<YaspParentConstraint>();
            constraint.Sources.Add(new ConstraintSource(hips));
            if (chain == null) chain = AddChain(tail[0]);

            SceneDescription scene = Build(body, chain, constraint);
            var layout = new SimLayout(scene.Simulation);
            Assert.AreEqual(new YaspComponent[] { constraint, chain }, layout.Tasks.Select(task => ComponentOf(scene, task)).ToArray());
            Assert.IsEmpty(layout.Loops);
            Assert.AreEqual(1, layout.SharedNodes.Length);
        }

        // Characters that need each other, see SceneLinks. Alone, one of them only sees where the other one is in the scene.
        [Test]
        public void SeveralRootsCanUseEachOther()
        {
            Transform first = New("First"), second = New("Second"), goal = New("Goal");
            Transform[] hair = NewLine(first, "Hair", "Hair 2");
            Transform hand = New("Hand", second);
            YaspChain chain = AddChain(hair[0]);
            chain.Colliders = new[] { hand.gameObject.AddComponent<YaspCollider>() };
            YaspConstraint constraint = AddFollower(hand, goal);

            SceneDescription alone = Build(first, chain, constraint);
            AssertProblem(alone, ProblemKind.OutsideRoot, constraint, hand);
            Assert.IsTrue(alone.Simulation.Nodes[IndexOf(alone, hand)].WorldInput);

            SceneDescription both = SceneDescriptionBuilder.Build(new[] { first, second }, new YaspComponent[] { chain, constraint });
            Assert.IsEmpty(both.Problems);
            Assert.IsFalse(both.Simulation.Nodes[IndexOf(both, hand)].WorldInput);
            Assert.IsTrue(both.Simulation.Nodes[IndexOf(both, goal)].Parent < 0);
            var layout = new SimLayout(both.Simulation);
            Assert.AreEqual(new YaspComponent[] { constraint, chain }, layout.Tasks.Select(task => ComponentOf(both, task)).ToArray());
        }

        [Test]
        public void OrderFollowsTheHierarchy()
        {
            Transform body = New("Body");
            Transform a = New("A", body);
            Transform aChild = New("A child", a);
            Transform b = New("B", body);
            var components = new YaspComponent[]
            {
                b.gameObject.AddComponent<YaspCollider>(), aChild.gameObject.AddComponent<YaspCollider>(),
                a.gameObject.AddComponent<YaspCollider>(), a.gameObject.AddComponent<YaspChain>(), body.gameObject.AddComponent<YaspCollider>()
            };
            var expected = new[] { components[4], components[2], components[3], components[1], components[0] };
            Assert.AreEqual(expected, ComponentOrder.Sort(components));
            Assert.AreEqual(expected, ComponentOrder.Sort(components.Reverse()));
            b.SetSiblingIndex(0);
            Assert.AreEqual(new[] { components[4], components[0], components[2], components[3], components[1] }, ComponentOrder.Sort(components));
        }

        [Test]
        public void RestPosesComeFromBeforeTheSimulation()
        {
            Transform body = New("Body");
            Transform[] line = NewLine(body, "Hair", "End");
            var saved = new LocalPose(new float3(1f, 2f, 3f), quaternion.identity, 2f);
            var broken = new LocalPose(new float3(float.NaN, 0f, 0f), quaternion.identity, 1f);
            var rest = new Dictionary<Transform, LocalPose> { { line[0], saved }, { line[1], broken } };
            SceneDescription scene = SceneDescriptionBuilder.Build(body, new[] { AddChain(line[0]) }, rest);
            Assert.AreEqual(saved, scene.Simulation.Nodes[IndexOf(scene, line[0])].Rest);
            Assert.AreEqual(LocalPose.Identity, scene.Simulation.Nodes[IndexOf(scene, line[1])].Rest);
            AssertProblem(scene, ProblemKind.InvalidPose, null, line[1]);
        }

        [Test]
        public void RandomSetupsAlwaysWork([Values(1, 2, 3, 4, 5, 6, 7, 8)] int seed)
        {
            var random = new System.Random(seed);
            var objects = new List<Transform> { New("Root") };
            for (int i = 1; i < 60; i++) objects.Add(New("Object " + i, random.Next(12) == 0 ? null : objects[random.Next(objects.Count)]));
            Transform Any() => random.Next(6) == 0 ? null : objects[random.Next(objects.Count)];

            Type[] constraints = FieldContract.Components.Where(type => typeof(YaspConstraint).IsAssignableFrom(type)).ToArray();
            var components = new List<YaspComponent>();
            for (int i = 0; i < 25; i++)
            {
                GameObject owner = objects[random.Next(objects.Count)].gameObject;
                if (i % 3 == 0)
                {
                    var chain = owner.AddComponent<YaspChain>();
                    chain.Root = Any();
                    chain.Ignored = new[] { Any(), Any() };
                    chain.ExcludeOtherChains = random.Next(2) == 0;
                    chain.TipOffset = random.Next(2) == 0 ? Vector3.zero : Vector3.up;
                    chain.Colliders = components.OfType<YaspCollider>().Append(null).ToArray();
                    components.Add(chain);
                }
                else if (i % 3 == 1)
                {
                    var collider = owner.AddComponent<YaspCollider>();
                    collider.Root = Any();
                    components.Add(collider);
                }
                else
                {
                    Type type = constraints[random.Next(constraints.Length)];
                    var constraint = (YaspConstraint)owner.AddComponent(type);
                    constraint.ConstrainedObject = Any();
                    for (int j = random.Next(20); j > 0; j--) constraint.Sources.Add(new ConstraintSource(Any()));
                    if (constraint is YaspAimConstraint aim)
                    {
                        aim.UpMode = AimUpMode.TowardObject;
                        aim.UpObject = Any();
                    }
                    components.Add(constraint);
                }
            }
            // Some references are lost, and some components too.
            for (int i = 0; i < 5; i++)
            {
                Transform lost = objects[random.Next(1, objects.Count)];
                if (lost != null) UnityEngine.Object.DestroyImmediate(lost.gameObject);
            }

            SceneDescription scene = SceneDescriptionBuilder.Build(objects[0], components);
            Assert.AreEqual(scene.Simulation.Nodes.Count, scene.Nodes.Count);
            Transform[] real = scene.Nodes.Where(node => node != null).ToArray();
            Assert.AreEqual(real.Length, real.Distinct().Count());
            // Checks everything the simulation expects of a description.
            using var simulation = new SimScene(scene.Simulation);
            for (int frame = 0; frame < 3; frame++) simulation.Advance(0.03f);
            for (int i = 0; i < scene.Nodes.Count; i++) Assert.IsTrue(simulation.GetOutputWorld(i).IsFinite);
            for (int i = 0; i < scene.Nodes.Count; i++)
            {
                NodeDescription node = scene.Simulation.Nodes[i];
                if (node.Virtual || node.WorldInput) continue;
                if (node.Parent >= 0) Assert.AreSame(scene.Nodes[i].parent, scene.Nodes[node.Parent]);
                else Assert.IsTrue(scene.Nodes[i].parent == null);
            }
        }

        private static SceneDescription Build(Transform root, params YaspComponent[] components) => SceneDescriptionBuilder.Build(root, components);

        private static YaspChain AddChain(Transform bone) => bone.gameObject.AddComponent<YaspChain>();

        private static YaspCollider AddGlobal(Transform obj)
        {
            var collider = obj.gameObject.AddComponent<YaspCollider>();
            collider.IsGlobal = true;
            return collider;
        }

        private static YaspConstraint AddFollower(Transform target, Transform source)
        {
            var constraint = target.gameObject.AddComponent<YaspParentConstraint>();
            constraint.Sources.Add(new ConstraintSource(source));
            return constraint;
        }

        private static string[] NodeNames(SceneDescription scene) => scene.Nodes.Select(node => node == null ? null : node.name).ToArray();

        private static string[] ChainNames(SceneDescription scene, YaspChain chain)
        {
            string[] names = NodeNames(scene);
            return scene.Simulation.Chains[LinkOf(scene, chain)].Nodes.Select(node => names[node]).ToArray();
        }

        private static YaspComponent ComponentOf(SceneDescription scene, SimTask task)
        {
            if (task.Kind == TaskKind.Chain) return scene.Chains[task.Index].Component;
            return scene.Constraints[task.Index].Component;
        }

        private static int LinkOf(SceneDescription scene, YaspChain chain) => scene.Chains.FindIndex(link => link.Component == chain);

        private static int IndexOf(SceneDescription scene, Transform transform)
        {
            int index = scene.Nodes.IndexOf(transform);
            Assert.GreaterOrEqual(index, 0, transform.name);
            return index;
        }

        private static void AssertLeftOut(Transform root, YaspComponent component, ProblemKind kind, Transform obj = null)
        {
            SceneDescription scene = Build(root, component);
            Assert.IsEmpty(scene.Simulation.Nodes);
            Assert.IsEmpty(scene.Simulation.Chains);
            Assert.IsEmpty(scene.Simulation.Constraints);
            Assert.AreEqual(1, scene.Problems.Count);
            AssertProblem(scene, kind, component, obj);
        }

        private static void AssertProblem(
            SceneDescription scene, ProblemKind kind, YaspComponent component, Transform obj = null, int item = -1, YaspComponent other = null)
        {
            SceneProblem[] found = scene.Problems
                .Where(problem => problem.Kind == kind && problem.Component == component && problem.Other == other)
                .ToArray();
            Assert.AreEqual(1, found.Length, kind.ToString());
            Assert.AreEqual(item, found[0].Item);
            Assert.IsTrue(obj == found[0].Object);
        }
    }
}
