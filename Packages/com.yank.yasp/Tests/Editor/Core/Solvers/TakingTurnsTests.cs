using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Core;
using static YanK.Yasp.Editor.Tests.ConstraintRig;
using Is = UnityEngine.TestTools.Constraints.Is;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests
{
    // Objects that follow each other in a circle when everything is on, but not all of it is on at the same time. Such as a hand that takes
    // something from the other hand. Then nothing is late, also in the frame where they change places.
    public class TakingTurnsTests
    {
        private const float kTolerance = 1e-5f;

        // What switches a constraint on and off.
        public enum Way
        {
            Active,
            Weight,

            // It follows a guide of its own instead.
            SourceWeight
        }

        // Who follows the next one. With three of them, there are two at a time in most of these.
        private static readonly string[] kTurnsOfTwo = { "10", "01", "10", "00", "01" };
        private static readonly string[] kTurnsOfThree = { "110", "011", "101", "110", "100", "010", "001", "000", "101", "011", "110" };

        [Test]
        public void TwoTakeTurns([Values] Way way, [Values] bool animated, [Values(0, 1)] int order)
        {
            using var turns = new Turns(2, way, animated, order, kTurnsOfTwo[0]);
            turns.Check(kTurnsOfTwo);
        }

        // Whatever their order is, one of three was wrong for a whole turn when everything in the circle counted.
        [Test]
        public void ThreeTakeTurns([Values] Way way, [Values] bool animated, [NUnit.Framework.Range(0, 5)] int order)
        {
            using var turns = new Turns(3, way, animated, order, kTurnsOfThree[0]);
            turns.Check(kTurnsOfThree);
        }

        [Test]
        public void TheyCanAlsoStartWithEverythingOn([Values] Way way, [Values] bool animated)
        {
            using var turns = new Turns(3, way, animated, 0, "111");
            turns.Run("111", 3);
            turns.Check(kTurnsOfThree);
        }

        // All three are on for a while, so none of them is right. But the weights come to an end, and then all of them are.
        [Test]
        public void FadingAtTheSameTimeBreaksNothing([Values] bool sources, [Values] bool animated, [NUnit.Framework.Range(0, 5)] int order)
        {
            using var turns = new Turns(3, sources ? Way.SourceWeight : Way.Weight, animated, order, kTurnsOfThree[0]);
            for (int turn = 1; turn < kTurnsOfThree.Length; turn++)
            {
                const int fade = 8;
                for (int i = 0; i < fade; i++)
                {
                    turns.Fade(kTurnsOfThree[turn - 1], kTurnsOfThree[turn], (i + 1f) / (fade + 1f));
                    turns.Advance();
                    for (int k = 0; k < 3; k++)
                    {
                        Assert.Less(math.length(turns.Place(k)), 20f, $"Turn {turn}, frame {i}, object {k}");
                        Assert.AreEqual(SimErrors.None, turns.Scene.GetErrors(k));
                    }
                }
                turns.Check(new[] { kTurnsOfThree[turn] });
            }
        }

        // The order isn't saved, as it depends on what is on.
        [Test]
        public void GoesOnFromASavedState([Values] Way way)
        {
            const int length = 3;
            uint[] Output(Turns turns) => Enumerable.Range(0, 3).SelectMany(i => new[] { turns.Place(i).x, turns.Place(i).y, turns.Place(i).z }).Select(math.asuint).ToArray();
            void Frame(Turns turns, int frame)
            {
                turns.Switch(kTurnsOfThree[frame / length]);
                turns.Advance(frame);
            }

            int frames = length * kTurnsOfThree.Length;
            using var first = new Turns(3, way, true, 0, kTurnsOfThree[0]);
            var states = new List<SimState>();
            var expected = new List<uint[]>();
            for (int frame = 0; frame < frames; frame++)
            {
                states.Add(new SimState());
                first.Scene.Save(states[frame]);
                Frame(first, frame);
                expected.Add(Output(first));
            }
            for (int from = frames - 1; from >= 0; from--)
            {
                using var other = new Turns(3, way, true, 0, "111");
                foreach (Turns turns in new[] { first, other })
                {
                    turns.Scene.Restore(states[from]);
                    for (int frame = from; frame < frames; frame++)
                    {
                        Frame(turns, frame);
                        CollectionAssert.AreEqual(expected[frame], Output(turns), $"From frame {from}, frame {frame}");
                    }
                }
            }
        }

        // Weights can come from an animation, so this can happen in every frame.
        [Test]
        public void SwitchingCreatesNoGarbage([Values] Way way)
        {
            using var turns = new Turns(3, way, true, 0, "111");
            void Frames()
            {
                foreach (string turn in kTurnsOfThree)
                {
                    turns.Switch(turn);
                    turns.Scene.Advance(Frame);
                }
            }
            Frames();
            Assert.That((TestDelegate)Frames, Is.Not.AllocatingGCMemory());
        }

        // A constraint without any weight goes on following for its smoothing. So it has to see the other object where that one ends up.
        [Test]
        public void SmoothingGoesOnFromTheRightPlace([Values(0, 1)] int order)
        {
            var offset = new float3(0.3f, 0.2f, 0f);
            SimDescription Describe(bool inACircle)
            {
                var description = new SimDescription();
                for (int i = 0; i < 3; i++) description.Nodes.Add(new NodeDescription());

                // Node 2 has the same animation as node 1, which the first one follows at first. Nothing else moves it.
                foreach (int target in new[] { 0, 1 })
                {
                    var constraint = new ConstraintDescription { Kind = ConstraintKind.Position, Target = target, Order = target == order ? 0 : 1, Weight = 1f - target };
                    constraint.Settings.Options = ConstraintOptions.TargetIsAnimated;
                    constraint.Settings.Offset = new LocalPose(offset, quaternion.identity, 1f);
                    constraint.Settings.SmoothingSeconds = target == 1 ? 0.2f : 0f;
                    constraint.Sources.Add(new SourceDescription(target == 1 ? 0 : inACircle ? 1 : 2));
                    description.Constraints.Add(constraint);
                }
                return description;
            }
            using var circle = new SimScene(Describe(true));
            using var line = new SimScene(Describe(false));
            Assert.AreEqual(1, circle.Block.Loops.Count);
            Assert.AreEqual(0, line.Block.Loops.Count);
            for (int frame = 0; frame < 40; frame++)
            {
                foreach (SimScene scene in new[] { circle, line })
                {
                    if (frame == 20)
                    {
                        scene.Block.SetConstraintWeight(0, 0f);
                        scene.Block.SetConstraintWeight(1, 1f);
                    }
                    for (int node = 0; node < 3; node++) scene.SetInputLocal(node, At(node == 0 ? 0f : 1f, math.sin(0.1f * frame), 0.02f * frame));
                    scene.Advance(Frame);
                }
                for (int node = 0; node < 2; node++)
                    PoseAssert.Near(line.GetOutputWorld(node).Position, circle.GetOutputWorld(node).Position, kTolerance, $"Frame {frame}, node {node}");
            }
        }

        // A hand can hold the end of a ribbon, or the ribbon hangs from the hand. The one that is off must not make the other one late.
        [Test]
        public void AChainCanBePartOfIt([Values] bool handFollows, [Values] bool byWeight, [Values(0, 1)] int order)
        {
            SimDescription Describe(bool withBoth)
            {
                // 0 is the hand, and the ribbon is 1, 2, 3. Node 4 has the same animation as the hand.
                var description = new SimDescription();
                description.Nodes.Add(new NodeDescription { Rest = At(1f, 0f, 0f) });
                description.Nodes.Add(new NodeDescription());
                description.Nodes.Add(new NodeDescription { Parent = 1, Rest = At(0f, -0.3f, 0f) });
                description.Nodes.Add(new NodeDescription { Parent = 2, Rest = At(0f, -0.3f, 0f) });
                var joint = new JointSettings { ReturnStrength = 0.2f, Bounce = 0.5f, Gravity = 0.3f };

                // Without BonesAreAnimated, the first bone would only go where it is animated while the constraint is on it.
                var chain = new ChainDescription { Motion = new ChainMotion { Joints = new JointSettings[3], BonesAreAnimated = true } };
                chain.Nodes.AddRange(new[] { 1, 2, 3 });
                for (int i = 0; i < 3; i++) chain.Motion.Joints[i] = joint;
                description.Chains.Add(chain);
                foreach (bool isHand in new[] { true, false })
                {
                    bool isOn = isHand == handFollows;
                    if (!isOn && !withBoth) continue;
                    var constraint = new ConstraintDescription
                    {
                        Kind = ConstraintKind.Position, Target = isHand ? 0 : 1, Order = isHand == (order == 0) ? 0 : 1, Active = isOn || byWeight, Weight = isOn ? 1f : 0f
                    };
                    constraint.Settings.Options = ConstraintOptions.TargetIsAnimated;
                    constraint.Sources.Add(new SourceDescription(isHand ? 3 : 0));
                    description.Constraints.Add(constraint);
                }
                return description;
            }
            using var both = new SimScene(Describe(true));
            using var one = new SimScene(Describe(false));
            Assert.AreEqual(1, both.Block.Loops.Count);
            for (int frame = 0; frame < 60; frame++)
            {
                foreach (SimScene scene in new[] { both, one })
                {
                    scene.SetInputLocal(0, At(1f + math.sin(0.15f * frame), 0f, 0f));
                    scene.SetInputLocal(1, At(0f, 0f, 0.5f * math.sin(0.2f * frame)));
                    scene.Advance(Frame);
                }
                for (int node = 0; node < 4; node++)
                    PoseAssert.Near(one.GetOutputWorld(node).Position, both.GetOutputWorld(node).Position, kTolerance, $"Frame {frame}, node {node}");
                if (handFollows) PoseAssert.Near(both.GetOutputWorld(3).Position, both.GetOutputWorld(0).Position, kTolerance, $"Frame {frame}, the hand");
            }
        }

        // All kinds below each other, and a new scene in every frame that only has what is on. Real circles aren't compared.
        [TestCase(3)]
        [TestCase(6)]
        [TestCase(12)]
        public void OnlyWhatIsOnCounts(int constraintCount)
        {
            int compared = 0, withLoops = 0;
            for (uint seed = 1; seed <= 60; seed++)
            {
                var random = new Random(seed * 977 + (uint)constraintCount);
                SimDescription description = RandomDescription(ref random, constraintCount);
                using var scene = new SimScene(description);
                if (scene.Block.Loops.Count == 0) continue;
                withLoops++;
                for (int frame = 0; frame < 6; frame++)
                {
                    SwitchAtRandom(scene, description, ref random);
                    using var expected = new SimScene(OnlyOn(description));
                    foreach (SimScene one in new[] { scene, expected })
                    {
                        for (int node = 0; node < description.Nodes.Count; node++)
                        {
                            LocalPose input = description.Nodes[node].Rest;
                            input.Position += 0.1f * frame;
                            one.SetInputLocal(node, input);
                        }
                        one.Advance(Frame);
                    }
                    for (int node = 0; node < description.Nodes.Count; node++) Assert.IsTrue(scene.GetOutputLocal(node).IsFinite, $"Seed {seed}, frame {frame}, node {node}");
                    if (expected.Block.Loops.Count > 0) continue;
                    compared++;
                    for (int node = 0; node < description.Nodes.Count; node++)
                    {
                        string what = $"Seed {seed}, frame {frame}, node {node}";
                        PoseAssert.Near(expected.GetOutputLocal(node).Position, scene.GetOutputLocal(node).Position, 1e-4f, what);
                        PoseAssert.Near(expected.GetOutputLocal(node).Rotation, scene.GetOutputLocal(node).Rotation, 1e-4f, what);
                        PoseAssert.Near(expected.GetOutputLocal(node).Scale, scene.GetOutputLocal(node).Scale, 1e-4f, what);
                    }
                }
            }
            Assert.Greater(withLoops, 15);
            Assert.Greater(compared, 40);
        }

        private static SimDescription RandomDescription(ref Random random, int constraintCount)
        {
            var description = new SimDescription();
            int nodeCount = constraintCount + 3;
            for (int i = 0; i < nodeCount; i++)
            {
                description.Nodes.Add(new NodeDescription
                {
                    Parent = random.NextInt(3) == 0 ? -1 : random.NextInt(math.max(-1, i - 4), i),
                    Rest = new LocalPose(random.NextFloat3(-1f, 1f), random.NextQuaternionRotation(), random.NextFloat(0.8f, 1.2f))
                });
            }
            for (int i = 0; i < constraintCount; i++)
            {
                var constraint = new ConstraintDescription { Kind = (ConstraintKind)random.NextInt(6), Target = random.NextInt(nodeCount), Order = random.NextInt(4) };
                constraint.Settings.Options = ConstraintOptions.TargetIsAnimated;
                constraint.Settings.UpMode = (UpMode)random.NextInt(5);
                constraint.Settings.UpVector = math.up();
                if (random.NextInt(3) == 0) constraint.UpNode = random.NextInt(nodeCount);
                for (int k = random.NextInt(1, 4); k > 0; k--) constraint.Sources.Add(new SourceDescription(random.NextInt(nodeCount)));
                description.Constraints.Add(constraint);
            }
            return description;
        }

        // Also keeps the description as it is in the scene.
        private static void SwitchAtRandom(SimScene scene, SimDescription description, ref Random random)
        {
            for (int i = 0; i < description.Constraints.Count; i++)
            {
                ConstraintDescription constraint = description.Constraints[i];
                constraint.Active = random.NextInt(4) > 0;
                constraint.Weight = random.NextInt(4) > 0 ? random.NextFloat(0.1f, 1f) : 0f;
                constraint.Settings.UpMode = (UpMode)random.NextInt(5);
                scene.Block.SetConstraintActive(i, constraint.Active);
                scene.Block.SetConstraintWeight(i, constraint.Weight);
                scene.Block.SetConstraintSettings(i, constraint.Settings);
                for (int k = 0; k < constraint.Sources.Count; k++)
                {
                    SourceDescription source = constraint.Sources[k];
                    source.Weight = random.NextInt(3) > 0 ? random.NextFloat(0.1f, 1f) : 0f;
                    constraint.Sources[k] = source;
                    scene.Block.SetSourceWeight(i, k, source.Weight);
                }
            }
        }

        private static SimDescription OnlyOn(SimDescription description)
        {
            var on = new SimDescription();
            on.Nodes.AddRange(description.Nodes);
            foreach (ConstraintDescription constraint in description.Constraints)
            {
                if (!constraint.Active || constraint.Weight == 0f) continue;
                bool usesUp = constraint.Kind >= ConstraintKind.Aim && (constraint.Settings.UpMode == UpMode.TowardNode || constraint.Settings.UpMode == UpMode.NodeRotation);
                var same = new ConstraintDescription
                {
                    Kind = constraint.Kind, Target = constraint.Target, Order = constraint.Order, Weight = constraint.Weight, Settings = constraint.Settings,
                    UpNode = usesUp ? constraint.UpNode : -1
                };
                same.Sources.AddRange(constraint.Sources.Where(source => source.Weight != 0f));
                if (same.Sources.Count > 0) on.Constraints.Add(same);
            }
            return on;
        }

        // Each of them follows the next one with an offset while it is on, and the last one the first one. They are about 1 m away from each other
        // and move in every frame.
        private sealed class Turns : IDisposable
        {
            public readonly SimScene Scene;

            private readonly int _count;
            private readonly Way _way;
            private readonly bool _animated;
            private int _frame;

            // Order: one of the ways to put them in the Inspector. On: 1 for each that follows the next one, otherwise 0.
            public Turns(int count, Way way, bool animated, int order, string on)
            {
                _count = count;
                _way = way;
                _animated = animated;
                int[][] orders = count == 2
                    ? new[] { new[] { 0, 1 }, new[] { 1, 0 } }
                    : new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
                var description = new SimDescription();
                for (int i = 0; i < count; i++) description.Nodes.Add(new NodeDescription { Rest = Rest(i) });
                for (int i = 0; i < count; i++) description.Nodes.Add(new NodeDescription { Rest = At(3f * i, -4f, 1f) });
                for (int i = 0; i < count; i++)
                {
                    bool isOn = on[i] == '1';
                    var constraint = new ConstraintDescription
                    {
                        Kind = ConstraintKind.Position, Target = i, Order = orders[order][i], Active = isOn || way != Way.Active, Weight = isOn || way != Way.Weight ? 1f : 0f
                    };
                    constraint.Settings.Rest = Rest(i);
                    constraint.Settings.Offset = new LocalPose(Offset(i), quaternion.identity, 1f);
                    if (animated) constraint.Settings.Options = ConstraintOptions.TargetIsAnimated;
                    constraint.Sources.Add(new SourceDescription((i + 1) % count, isOn || way != Way.SourceWeight ? 1f : 0f));
                    if (way == Way.SourceWeight) constraint.Sources.Add(new SourceDescription(count + i, isOn ? 0f : 1f));
                    description.Constraints.Add(constraint);
                }
                Scene = new SimScene(description, new float3(0.7f, -0.4f, 1.3f));
                Assert.AreEqual(1, Scene.Block.Loops.Count);
            }

            public void Switch(string on) => Fade(on, on, 1f);

            public void Fade(string from, string to, float part)
            {
                for (int i = 0; i < _count; i++)
                {
                    float weight = math.lerp(from[i] - '0', to[i] - '0', part);
                    switch (_way)
                    {
                        case Way.Active:
                            Scene.Block.SetConstraintActive(i, weight > 0f);
                            break;
                        case Way.Weight:
                            Scene.Block.SetConstraintWeight(i, weight);
                            break;
                        case Way.SourceWeight:
                            Scene.Block.SetSourceWeight(i, 0, weight);
                            Scene.Block.SetSourceWeight(i, 1, 1f - weight);
                            break;
                    }
                }
            }

            public void Advance() => Advance(_frame + 1);

            public void Advance(int frame)
            {
                _frame = frame;
                for (int i = 0; i < 2 * _count; i++) Scene.SetInputLocal(i, Input(i));
                Scene.Advance(Frame);
            }

            public void Run(string on, int frames)
            {
                Switch(on);
                for (int i = 0; i < frames; i++) Advance();
            }

            public void Check(string[] turns)
            {
                for (int turn = 0; turn < turns.Length; turn++)
                {
                    for (int frame = 0; frame < 4; frame++)
                    {
                        Run(turns[turn], 1);
                        for (int i = 0; i < _count; i++) PoseAssert.Near(Expected(turns[turn], i), Place(i), kTolerance, $"Turn {turn}, frame {frame}, object {i}");
                    }
                }
            }

            public float3 Place(int i) => Scene.GetOutputWorld(i).Position;

            public void Dispose() => Scene.Dispose();

            private float3 Expected(string on, int i)
            {
                if (on[i] == '1') return Expected(on, (i + 1) % _count) + Offset(i);
                if (_way == Way.SourceWeight) return Input(_count + i).Position + Offset(i);
                return _way == Way.Weight && !_animated ? Rest(i).Position : Input(i).Position;
            }

            private LocalPose Input(int i) => At(1.1f * i + 0.017f * _frame, i % 2 + 0.01f * i * _frame, 0.3f * i);

            private static LocalPose Rest(int i) => At(-i, 2f, 0.5f * i);

            private static float3 Offset(int i) => new float3(0.1f, 0.2f * i, -0.1f);
        }
    }
}
