using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Core;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace YanK.Yasp.Editor.Tests
{
    // Every comparison here is of all bits.
    public class SimStateTests
    {
        private const int kFrames = StateScenario.kFrames;

        [Test]
        public void GoesOnAsIfNothingHadHappened([Values] RunMode mode)
        {
            using var burst = new BurstSwitch(mode);
            bool useJobs = mode != RunMode.Direct;
            using var untouched = new StateScenario(useJobs);
            List<uint[]> expected = untouched.Run(0, kFrames);

            using var saved = new StateScenario(useJobs);
            var states = new List<SimState>();
            for (int frame = 0; frame <= kFrames; frame++)
            {
                states.Add(new SimState());
                saved.Scene.Save(states[frame]);
                if (frame < kFrames) AssertSame(expected, frame, saved.Run(frame, frame + 1), "Saving has changed something");
            }

            for (int frame = kFrames; frame >= 0; frame--)
            {
                using var other = new StateScenario(useJobs);
                foreach (StateScenario scenario in new[] { saved, other })
                {
                    string which = $"{(scenario == other ? "Another" : "The same")} simulation, restored after {frame} frames";
                    if (frame > 0) scenario.SetSettings(frame - 1);
                    scenario.Scene.Restore(states[frame]);
                    if (frame > 0) AssertSame(expected[frame - 1], scenario.Output(), which);
                    AssertSame(expected, frame, scenario.Run(frame, kFrames), which);
                }
            }
        }

        // Input that was set for the next frame is saved too, and so is what was asked for then.
        [Test]
        public void CanBeSavedInTheMiddleOfAFrame()
        {
            using var scenario = new StateScenario(false);
            using var other = new StateScenario(false);
            var state = new SimState();
            for (int frame = 0; frame < kFrames; frame++)
            {
                scenario.SetSettings(frame);
                scenario.SetInput(frame);
                scenario.Scene.Save(state);
                uint[] expected = scenario.Finish(frame);
                other.SetSettings(frame);
                other.Scene.Restore(state);
                AssertSame(expected, other.Finish(frame), $"Frame {frame}");
            }
        }

        // Fails when something new is remembered between frames and SimState doesn't have it.
        [Test]
        public void EverythingThatIsRememberedIsSaved()
        {
            using var scenario = new StateScenario(false);
            using var other = new StateScenario(false);
            scenario.Run(0, 24);
            other.SetSettings(23);

            // Jobs can only write to these, so nothing else can have what happened in a frame. Some of them are empty until they are needed, so
            // the first time the other block gets them from restoring.
            FieldInfo[] arrays = typeof(SimData).GetFields().Where(field => IsArray(field) && field.GetCustomAttribute<ReadOnlyAttribute>() == null).ToArray();
            void SaveAndRestore()
            {
                var state = new SimState();
                scenario.Scene.Save(state);
                foreach (FieldInfo array in arrays) Call(nameof(FillWithGarbage), array, other.Block.Data, 2);
                other.Scene.Restore(state);
                AssertSameArrays(arrays, scenario.Block.Data, other.Block.Data);
            }
            SaveAndRestore();

            // Now the input isn't the one of the last frame any more.
            scenario.SetInput(24);
            SaveAndRestore();
            AssertSame(scenario.Finish(24), other.Finish(24), "The next frame");
            AssertSame(scenario.Run(25, kFrames), other.Run(25, kFrames), "The next frames");

            // With values that a simulation seldom or never has. Every array has others.
            for (int i = 0; i < arrays.Length; i++) Call(nameof(FillWithGarbage), arrays[i], scenario.Block.Data, 2 * i + 5);
            SaveAndRestore();
        }

        private static void AssertSameArrays(FieldInfo[] arrays, SimData from, SimData to)
        {
            foreach (FieldInfo array in arrays)
            {
                // Worked out again in every step.
                if (array.Name == nameof(SimData.PlacedColliders) || array.Name == nameof(SimData.GrabbedJoints)) continue;
                var expected = (uint[][])Call(nameof(Bits), array, from);
                var actual = (uint[][])Call(nameof(Bits), array, to);
                Assert.IsNotEmpty(expected, array.Name);
                for (int i = 0; i < expected.Length; i++)
                {
                    // Nodes that aren't targets get it again at the start of every frame.
                    if (array.Name == nameof(SimData.ShownLocal) && !from.Constraints.ToArray().Any(constraint => constraint.Target == i)) continue;
                    if (!expected[i].SequenceEqual(actual[i])) Assert.Fail($"SimData.{array.Name} isn't in SimState. See SimState.Copy.");
                }
            }
        }

        // Single values, which the test above doesn't see. The order of the tasks only depends on settings, so it isn't in SimState.
        [TestCase(typeof(SimData), "Globals Origin StepRule JumpDistance")]
        [TestCase(typeof(SimBlock), "_nodeIndices _jointIndices _structure _data _running _firstFrame _ignoreMovement _layout _orderChanged _globals Loops SharedNodes")]
        [TestCase(typeof(SimScene), "_useJobs Block")]
        public void EveryFieldIsKnown(Type type, string known)
        {
            foreach (FieldInfo field in Fields(type).Where(field => !IsArray(field)))
            {
                string name = field.Name.StartsWith("<") ? field.Name.Substring(1, field.Name.IndexOf('>') - 1) : field.Name;
                Assert.Contains(name, known.Split(' '), $"{type.Name}.{name} is new. If a frame can change it, SimState needs it. Then add it here.");
            }
        }

        // Settings count from the next frame on, whether they are changed before restoring or after the frame that was saved.
        [TestCase("nothing", 20)]
        [TestCase("motion of a chain", 20)]
        [TestCase("rest pose", 20)]
        [TestCase("weight", 20)]
        [TestCase("smoothing", 20)]
        [TestCase("weight of a source", 20)]
        [TestCase("steps", 20)]
        [TestCase("collider", 20)]
        [TestCase("offset", 8)]
        [TestCase("offset", 23)]
        [TestCase("offset of a source", 8)]
        [TestCase("offset of a source", 23)]
        [TestCase("chain off", 20)]
        [TestCase("chain on", 25)]
        [TestCase("constraint off", 25)]
        [TestCase("constraint on", 12)]
        [TestCase("blending constraint off", 20)]
        [TestCase("target is animated", 20)]
        [TestCase("target isn't animated", 20)]
        public void SettingsStayAsTheyAre(string change, int frame)
        {
            List<uint[]> RunOn(StateScenario scenario)
            {
                List<uint[]> output = scenario.Run(frame, frame + 1, false);

                // There is nothing to aim at then, and what it aimed at before doesn't count any more.
                if (change == "constraint off") scenario.Block.SetConstraintActive(StateScenario.kAim, true);

                // Smoothing starts again from where the target is.
                if (change == "blending constraint off") scenario.Block.SetConstraintActive(StateScenario.kBlend, true);
                output.AddRange(scenario.Run(frame + 1, kFrames, false));
                return output;
            }

            using var first = new StateScenario(false);
            first.Run(0, frame);
            var state = new SimState();
            first.Scene.Save(state);
            List<uint[]> unchanged = first.Run(frame, kFrames, false);
            first.SetSettings(frame - 1);
            first.Scene.Restore(state);
            Change(first.Block, change);
            List<uint[]> expected = RunOn(first);
            Assert.AreEqual(change == "nothing", unchanged.Zip(expected, (a, b) => a.SequenceEqual(b)).All(same => same), "Whether it makes no difference");

            using var other = new StateScenario(false);
            foreach (StateScenario scenario in new[] { first, other })
            {
                scenario.SetSettings(frame - 1);
                Change(scenario.Block, change);
                scenario.Scene.Restore(state);
                AssertSame(expected, RunOn(scenario), scenario == other ? "Another simulation" : "The same simulation");
            }
        }

        private static void Change(SimBlock block, string change)
        {
            var offset = new float3(0.4f, 0f, 0f);
            ConstraintSettings smooth = StateScenario.Describe().Constraints[StateScenario.kSmooth].Settings;
            switch (change)
            {
                case "nothing":
                    break;
                case "motion of a chain":
                    block.SetChainMotion(StateScenario.kHairChain, StateScenario.HairMotion(0.1f));
                    break;
                case "rest pose":
                    block.SetRestLocal(block.NodeIndex(12), new LocalPose(new float3(0f, 0.1f, -0.1f), quaternion.Euler(0.5f, 0f, 0f), 1f));
                    break;
                case "weight":
                    block.SetConstraintWeight(StateScenario.kFollow, 0.1f);
                    break;
                case "smoothing":
                    smooth.SmoothingSeconds = 1f;
                    block.SetConstraintSettings(StateScenario.kSmooth, smooth);
                    break;
                case "weight of a source":
                    block.SetSourceWeight(StateScenario.kHoldByTwo, 1, 0.1f);
                    break;
                case "steps":
                    block.StepRule = StepRule.Fixed(1.0 / 90.0, 4);
                    break;
                case "collider":
                    block.SetColliderSettings(0, new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.3f, Rotation = quaternion.identity });
                    break;
                case "offset":
                    smooth.Offset.Position = offset;
                    block.SetConstraintSettings(StateScenario.kSmooth, smooth);
                    break;
                case "offset of a source":
                    block.SetSourceOffset(StateScenario.kHoldByTwo, 0, new RigidTransform(quaternion.identity, offset));
                    break;
                case "chain off":
                case "chain on":
                    block.SetChainActive(StateScenario.kTailChain, change == "chain on");
                    break;
                case "constraint off":
                    block.SetConstraintActive(StateScenario.kAim, false);
                    break;
                case "constraint on":
                    block.SetConstraintActive(StateScenario.kSecondOfHeld, true);
                    break;
                case "blending constraint off":
                    block.SetConstraintActive(StateScenario.kBlend, false);
                    break;
                case "target is animated":
                    smooth.Options |= ConstraintOptions.TargetIsAnimated;
                    block.SetConstraintSettings(StateScenario.kSmooth, smooth);
                    block.SetConstraintWeight(StateScenario.kSmooth, 0.5f);
                    break;
                case "target isn't animated":
                    ConstraintSettings blend = StateScenario.Describe().Constraints[StateScenario.kBlend].Settings;
                    blend.Options &= ~ConstraintOptions.TargetIsAnimated;
                    block.SetConstraintSettings(StateScenario.kBlend, blend);
                    break;
                default:
                    throw new ArgumentException(change);
            }
        }

        [TestCase("one more node", "nodes")]
        [TestCase("another parent", "Node 7")]
        [TestCase("input from outside", "Node 10")]
        [TestCase("one chain less", "chains")]
        [TestCase("one bone less", "Chain 0")]
        [TestCase("another branch turn", "Chain 0")]
        [TestCase("another locomotion node", "Chain 2")]
        [TestCase("one more constraint", "constraints")]
        [TestCase("another kind", "Constraint 1")]
        [TestCase("another target", "Constraint 0")]
        [TestCase("another source", "Constraint 3")]
        [TestCase("one source less", "Constraint 3")]
        [TestCase("another up node", "Constraint 5")]
        public void AnotherStructureIsRefused(string change, string reason)
        {
            SimDescription description = StateScenario.Describe();
            List<ConstraintDescription> constraints = description.Constraints;
            switch (change)
            {
                case "one more node":
                    description.Nodes.Add(new NodeDescription());
                    break;
                case "another parent":
                    description.Nodes[7].Parent = 5;
                    break;
                case "input from outside":
                    description.Nodes[10].WorldInput = true;
                    break;
                case "one chain less":
                    description.Chains.RemoveAt(2);
                    break;
                case "one bone less":
                    description.Chains[0].Nodes.Remove(7);
                    description.Chains[0].Motion = null;
                    break;
                case "another branch turn":
                    description.Chains[0].BranchTurn = BranchTurn.FirstChild;
                    break;
                case "another locomotion node":
                    description.Chains[2].LocomotionNode = -1;
                    break;
                case "one more constraint":
                    constraints.Add(new ConstraintDescription { Target = 1 });
                    break;
                case "another kind":
                    constraints[1].Kind = ConstraintKind.Aim;
                    break;
                case "another target":
                    constraints[0].Target = 1;
                    break;
                case "another source":
                    constraints[3].Sources[1] = new SourceDescription(1);
                    break;
                case "one source less":
                    constraints[3].Sources.RemoveAt(1);
                    break;
                case "another up node":
                    constraints[5].UpNode = 2;
                    break;
            }
            var state = new SimState();
            using (var other = new SimScene(description))
            {
                other.Advance(0.1f);
                other.Save(state);
            }

            using var scenario = new StateScenario(false);
            using var untouched = new StateScenario(false);
            scenario.Run(0, 20);
            untouched.Run(0, 20);
            StringAssert.Contains(reason, Assert.Throws<ArgumentException>(() => scenario.Scene.Restore(state)).Message);
            AssertSame(untouched.Run(20, 30), scenario.Run(20, 30), "Nothing has changed");
        }

        // They are settings.
        [Test]
        public void CollidersCanBeDifferent()
        {
            SimDescription description = StateScenario.Describe();
            foreach (ChainDescription chain in description.Chains) chain.Colliders.Clear();
            description.Colliders.Clear();
            using var without = new SimScene(description);
            using var scenario = new StateScenario(false);
            scenario.Run(0, 20);
            var state = new SimState();
            scenario.Scene.Save(state);
            without.Restore(state);
            for (int node = 0; node < description.Nodes.Count; node++) Assert.AreEqual(scenario.Scene.GetOutputWorld(node), without.GetOutputWorld(node), $"Node {node}");
            without.Advance(1f / 60f);
            Assert.IsTrue(without.GetOutputLocal(4).IsFinite);
        }

        [Test]
        public void UnusableStatesAreRefused()
        {
            var scenario = new StateScenario(false);
            var state = new SimState();
            Assert.AreEqual(0, state.SizeInBytes);
            Assert.Throws<ArgumentException>(() => scenario.Scene.Restore(state));
            scenario.Scene.Save(state);
            int size = state.SizeInBytes;
            Assert.Greater(size, 0);
            scenario.Dispose();
            Assert.Throws<ObjectDisposedException>(() => scenario.Scene.Save(state));
            Assert.Throws<ObjectDisposedException>(() => scenario.Scene.Restore(state));
            Assert.AreEqual(size, state.SizeInBytes);
        }

        [Test]
        public void AStateCanBeUsedAgain()
        {
            using var scenario = new StateScenario(false);
            scenario.Run(0, 3);
            var state = new SimState();
            scenario.Scene.Save(state);
            int size = state.SizeInBytes;

            // The very first time, Mono allocates something by itself.
            scenario.Scene.Restore(state);
            scenario.Run(3, 4);
            Assert.That(() => scenario.Scene.Save(state), Is.Not.AllocatingGCMemory());
            Assert.That(() => scenario.Scene.Restore(state), Is.Not.AllocatingGCMemory());
            Assert.AreEqual(size, state.SizeInBytes);

            // With new input, there are two poses of every node to keep.
            scenario.SetInput(4);
            scenario.Scene.Save(state);
            int added = scenario.Block.NodeCount * (UnsafeUtility.SizeOf<LocalPose>() + UnsafeUtility.SizeOf<WorldPose>());
            Assert.AreEqual(size + added, state.SizeInBytes);

            // Nothing is left of the simulation from before.
            var pair = new SimDescription();
            pair.Nodes.Add(new NodeDescription());
            pair.Nodes.Add(new NodeDescription { Parent = 0 });
            var moved = new LocalPose(new float3(1f, 2f, 3f), quaternion.identity, 1f);
            using var small = new SimScene(pair);
            small.SetInputLocal(1, moved);
            small.Advance(0.1f);
            small.Save(state);
            Assert.Less(state.SizeInBytes, size);
            small.SetInputLocal(1, LocalPose.Identity);
            small.Advance(0.1f);
            small.Restore(state);
            Assert.AreEqual(moved, small.GetOutputLocal(1));
        }

        // Without jobs, a simulation can be made, run and disposed on any thread, also while others do the same with one state.
        [Test]
        public void ThreadsCanShareAState()
        {
            using var scenario = new StateScenario(false);
            scenario.Run(0, 20);
            var state = new SimState();
            scenario.Scene.Save(state);
            List<uint[]> expected = scenario.Run(20, kFrames);

            var errors = new Exception[4];
            Thread[] threads = errors.Select((_, i) => new Thread(() =>
            {
                try
                {
                    for (int round = 0; round < 10; round++)
                    {
                        using var other = new StateScenario(false);
                        other.SetSettings(19);
                        other.Scene.Restore(state);
                        AssertSame(expected, other.Run(20, kFrames), $"Thread {i}");
                    }
                }
                catch (Exception error)
                {
                    errors[i] = error;
                }
            })).ToArray();
            foreach (Thread thread in threads) thread.Start();

            // Meanwhile this thread does it too.
            scenario.SetSettings(19);
            scenario.Scene.Restore(state);
            List<uint[]> here = scenario.Run(20, kFrames);
            foreach (Thread thread in threads) thread.Join();
            foreach (Exception error in errors) Assert.IsNull(error, error?.ToString());
            AssertSame(expected, here, "This thread");
        }

        // Otherwise two of them couldn't run at the same time.
        [Test]
        public void SimulationsShareNothing()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            Type[] types = typeof(SimScene).Assembly.GetTypes().Where(type => type.Namespace == typeof(SimScene).Namespace && !type.Name.Contains("<")).ToArray();
            CollectionAssert.Contains(types, typeof(SimBlock));
            foreach (FieldInfo field in types.SelectMany(type => type.GetFields(flags)).Where(field => !field.IsLiteral && !field.Name.Contains("<")))
                Assert.Fail($"{field.DeclaringType.Name}.{field.Name} is static.");
        }

        private static bool IsArray(FieldInfo field) => field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(NativeArray<>);

        private static object Call(string method, FieldInfo array, SimData data, params object[] more) =>
            typeof(SimStateTests).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)
                .MakeGenericMethod(array.FieldType.GetGenericArguments()).Invoke(null, more.Prepend(array.GetValue(data)).ToArray());

        private static void FillWithGarbage<T>(NativeArray<T> array, int number) where T : struct
        {
            for (int i = 0; i < array.Length; i++) array[i] = (T)Garbage(typeof(T), number);
        }

        private static uint[][] Bits<T>(NativeArray<T> array) where T : struct
        {
            var bits = new uint[array.Length][];
            for (int i = 0; i < bits.Length; i++)
            {
                var one = new List<uint>();
                AddBits(array[i], one);
                bits[i] = one.ToArray();
            }
            return bits;
        }

        // Odd numbers are true, even ones are false.
        private static object Garbage(Type type, int number)
        {
            if (type.IsEnum) return Enum.ToObject(type, number);
            if (type == typeof(float)) return number + 0.75f;
            if (type.IsPrimitive) return Convert.ChangeType(type == typeof(bool) ? number % 2 : number, type);
            object value = Activator.CreateInstance(type);
            foreach (FieldInfo field in Fields(type)) field.SetValue(value, Garbage(field.FieldType, number));
            return value;
        }

        private static void AddBits(object value, List<uint> bits)
        {
            Type type = value.GetType();
            if (value is float number) bits.Add(math.asuint(number));
            else if (type.IsPrimitive || type.IsEnum) bits.Add(Convert.ToUInt32(value));
            else
                foreach (FieldInfo field in Fields(type)) AddBits(field.GetValue(value), bits);
        }

        private static FieldInfo[] Fields(Type type) => type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static void AssertSame(List<uint[]> expected, int first, List<uint[]> actual, string what) =>
            AssertSame(expected.GetRange(first, actual.Count), actual, what);

        private static void AssertSame(List<uint[]> expected, List<uint[]> actual, string what)
        {
            Assert.AreEqual(expected.Count, actual.Count, what);
            for (int i = 0; i < expected.Count; i++) AssertSame(expected[i], actual[i], $"{what}, {i + 1} frames later");
        }

        // Assert would take far longer to compare this many numbers.
        private static void AssertSame(uint[] expected, uint[] actual, string what)
        {
            if (expected.SequenceEqual(actual)) return;
            int at = Enumerable.Range(0, expected.Length).First(i => expected[i] != actual[i]);
            int perNode = expected.Length / StateScenario.Describe().Nodes.Count;
            Assert.Fail($"{what}: node {at / perNode}, number {at % perNode} is {math.asfloat(actual[at])} instead of {math.asfloat(expected[at])}.");
        }
    }
}
