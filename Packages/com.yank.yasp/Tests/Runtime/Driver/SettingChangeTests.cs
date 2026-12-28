using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Core;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace YanK.Yasp.Tests.Driver
{
    // Colliders and constraints compare every field with the last frame, as nothing tells when an animation writes to one. These go through
    // the fields that Unity saves, so they fail for a new one that is missing in a comparison.
    [NoAutoStaticsCleanup]
    public class SettingChangeTests : DriverFixture
    {
        // Nothing in a simulation reads these.
        private static readonly string[] kUnused = { "dataVersion", "locked", "activatedObjects" };

        // Which objects belong together. Animations can't write to these. When anything else does, the simulation is built again. See
        // EveryReferenceOfAColliderCounts and EveryReferenceOfAConstraintCounts.
        private static readonly string[] kReferences = { "root", "isGlobal", "constrainedObject", "upObject", "count", "more", "transform" };

        // More than the fields for them, so that some are in the list.
        private const int kSources = ConstraintSources.FieldCount + 2;

        private static readonly Type[] kConstraints =
        {
            typeof(YaspPositionConstraint), typeof(YaspRotationConstraint), typeof(YaspScaleConstraint), typeof(YaspParentConstraint),
            typeof(YaspAimConstraint), typeof(YaspLookAtConstraint)
        };

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        // By script: through the properties. If not, only the fields change, as with an animation.
        [Test]
        public void EveryFieldOfAColliderCounts([Values] bool isGlobal, [Values] bool byScript)
        {
            YaspCollider collider = NewCollider(isGlobal);
            int count = 0;
            foreach (FieldInfo[] path in Leaves(typeof(YaspCollider)).Where(IsSetting))
            {
                AssertCounts(path, () => collider, changed => { }, byScript, () => InSimulation(collider), () => Expected(collider));
                count++;
            }
            Assert.GreaterOrEqual(count, 11);
        }

        [Test]
        public void EveryFieldOfAConstraintCounts([ValueSource(nameof(kConstraints))] Type type, [Values] bool byScript)
        {
            YaspConstraint constraint = NewConstraint(type);
            int count = 0;
            foreach (FieldInfo[] path in Leaves(type).Where(IsSetting))
            {
                // The list has no property that takes all of it. See EveryFieldOfASourceCounts.
                if (byScript && path[0].Name == "sources") continue;
                AssertCounts(path, () => constraint, changed => { }, byScript, () => InSimulation(constraint), () => Expected(constraint));
                count++;
            }
            Assert.Greater(count, byScript ? 10 : 10 + 7 * ConstraintSources.FieldCount);
        }

        // Not by script: in the fields or the list, as with an animation or the Inspector.
        [Test]
        public void EveryFieldOfASourceCounts([Values] bool byScript)
        {
            YaspConstraint constraint = NewConstraint(typeof(YaspParentConstraint));
            FieldInfo sources = Field(typeof(YaspConstraint), "sources");
            FieldInfo[][] leaves = Leaves(typeof(ConstraintSource)).Where(IsSetting).ToArray();
            Assert.GreaterOrEqual(leaves.Length, 7);
            for (int i = 0; i < kSources; i++)
            {
                int index = i;
                foreach (FieldInfo[] path in leaves)
                {
                    AssertCounts(path, () => constraint.Sources[index], changed =>
                    {
                        if (byScript)
                        {
                            constraint.Sources[index] = (ConstraintSource)changed;
                            return;
                        }
                        var all = (ConstraintSources)sources.GetValue(constraint);
                        ConstraintSources.Set(ref all, index, (ConstraintSource)changed);
                        sources.SetValue(constraint, all);
                    }, byScript, () => InSimulation(constraint), () => Expected(constraint), $"Source {index}, ");
                }
            }
        }

        [Test]
        public void EveryReferenceOfAColliderCounts()
        {
            YaspCollider collider = NewCollider(false);
            Transform another = New("Another");
            foreach (string name in Leaves(typeof(YaspCollider)).Select(NameOf).Where(kReferences.Contains))
            {
                switch (name)
                {
                    case "root":
                        collider.Root = another;
                        YaspSimulation.Simulate(kStep);
                        SceneDescription scene = Description(ChainOf(collider));
                        Assert.AreSame(another, scene.Nodes[scene.Simulation.Colliders[IndexOf(collider)].Node]);
                        break;
                    case "isGlobal":
                        Assert.IsFalse(Driver.Globals.Contains(collider));
                        collider.IsGlobal = true;
                        YaspSimulation.Simulate(kStep);
                        Assert.IsTrue(Driver.Globals.Contains(collider));
                        break;
                    default: throw new ArgumentException($"{name} is new here.");
                }
            }
        }

        [Test]
        public void EveryReferenceOfAConstraintCounts([ValueSource(nameof(kConstraints))] Type type)
        {
            YaspConstraint constraint = NewConstraint(type);
            Transform another = New("Another");
            ConstraintDescription Simulated() => Description(constraint).Simulation.Constraints[IndexOf(constraint)];
            foreach (string name in Leaves(type).Select(NameOf).Where(kReferences.Contains).Distinct())
            {
                switch (name)
                {
                    case "constrainedObject":
                        constraint.ConstrainedObject = another;
                        YaspSimulation.Simulate(kStep);
                        Assert.AreSame(another, Description(constraint).Nodes[Simulated().Target]);
                        break;
                    case "upObject":
                        if (constraint is YaspAimConstraint aim)
                        {
                            aim.UpMode = AimUpMode.TowardObject;
                            aim.UpObject = another;
                        }
                        else
                        {
                            ((YaspLookAtConstraint)constraint).UseUpObject = true;
                            ((YaspLookAtConstraint)constraint).UpObject = another;
                        }
                        YaspSimulation.Simulate(kStep);
                        Assert.AreSame(another, Description(constraint).Nodes[Simulated().UpNode]);
                        break;
                    case "count":
                    case "more":
                    case "transform":
                        break;
                    default: throw new ArgumentException($"{name} is new here.");
                }
            }

            // The rest of them are the list of sources.
            void AssertSources(string when)
            {
                YaspSimulation.Simulate(kStep);
                SceneDescription scene = Description(constraint);
                CollectionAssert.AreEqual(constraint.Sources.Where(source => source.Transform != null).Select(source => source.Transform.name),
                    Simulated().Sources.Select(source => scene.Nodes[source.Node].name), when);
                Assert.AreEqual(Expected(constraint), InSimulation(constraint), when);
            }
            AssertSources("At first");
            constraint.Sources.Add(new ConstraintSource(New("Added"), 0.3f));
            AssertSources("One more");
            constraint.Sources.Insert(1, new ConstraintSource(New("Inserted"), 0.7f));
            AssertSources("One in between");
            constraint.Sources.RemoveAt(0);
            AssertSources("One less");
            while (constraint.Sources.Count > 3) constraint.Sources.RemoveAt(3);
            AssertSources("Only a few");
            constraint.Sources[1] = new ConstraintSource(New("Other"), 0.4f);
            AssertSources("Another object");
            constraint.Sources[1] = new ConstraintSource(null);
            AssertSources("No object");
            constraint.Sources[2] = new ConstraintSource(constraint.Sources[2].Transform, 0.9f);
            AssertSources("The one after it");
        }

        // It would bring back what a simulation has changed itself since then. NaN isn't equal to itself, but it is the same.
        [Test]
        public void WhatStaysTheSameIsNotWrittenAgain([Values(0.2f, float.NaN)] float value, [Values] bool isGlobal)
        {
            YaspCollider collider = NewCollider(isGlobal);
            YaspConstraint constraint = NewConstraint(typeof(YaspPositionConstraint));
            FieldInfo radius = Field(typeof(YaspCollider), "radius"), smoothing = Field(typeof(YaspConstraint), "smoothingSeconds");
            void Simulate(float both)
            {
                radius.SetValue(collider, both);
                smoothing.SetValue(constraint, both);
                constraint.Weight = constraint.Weight;
                YaspSimulation.Simulate(kStep);
            }
            Simulate(value);

            var shape = new ColliderSettings { Kind = ColliderKind.Plane, Radius = 5f, Rotation = quaternion.identity };
            if (isGlobal) Driver.Globals.Colliders.SetSettings(PlaceOf(collider), shape);
            else Sim(ChainOf(collider)).SetColliderSettings(IndexOf(collider), shape);
            Sim(constraint).SetConstraintWeight(IndexOf(constraint), 0.6f);
            Sim(constraint).SetConstraintSettings(IndexOf(constraint), ConstraintSettings.Default);
            Sim(constraint).SetSourceWeight(IndexOf(constraint), 1, 0.4f);
            string before = InSimulation(constraint);
            for (int i = 0; i < 3; i++) Simulate(value);
            Assert.AreEqual(Describe(shape), InSimulation(collider));
            Assert.AreEqual(before, InSimulation(constraint));

            Simulate(0.3f);
            Assert.AreEqual(Expected(collider), InSimulation(collider));
            Assert.AreEqual(Describe(ConstraintSettingsReader.Read(constraint).Normalized), Describe(RecordOf(constraint).Settings));
        }

        [Test]
        public void ComparingCreatesNoGarbage([Values] bool changes)
        {
            YaspCollider[] colliders = { NewCollider(false), NewCollider(true) };
            YaspConstraint[] constraints = kConstraints.Select(NewConstraint).ToArray();
            Field(typeof(YaspCollider), "height").SetValue(colliders[0], float.NaN);
            Field(typeof(YaspConstraint), "smoothingSeconds").SetValue(constraints[0], float.NaN);
            for (int i = 0; i < 10; i++) YaspSimulation.Simulate(kStep);

            void Frames()
            {
                for (int i = 0; i < 10; i++)
                {
                    if (changes)
                    {
                        foreach (YaspCollider collider in colliders) collider.Radius += 0.01f;
                        foreach (YaspConstraint constraint in constraints) constraint.SmoothingSeconds += 0.01f;
                    }
                    YaspSimulation.Simulate(kStep);
                }
            }
            Assert.That((TestDelegate)Frames, Is.Not.AllocatingGCMemory());
        }

        // Each of the values has to be in the simulation after one frame, and the first one has to make a difference.
        // Owner: what has the field. Changed: puts it back if it is only a copy.
        private static void AssertCounts(FieldInfo[] path, Func<object> owner, Action<object> changed, bool byScript, Func<string> inSimulation,
            Func<string> expected, string what = "")
        {
            what += string.Join(".", path.Select(field => field.Name));
            object value = path.Aggregate(owner(), (whole, field) => field.GetValue(whole));
            string before = inSimulation();
            Assert.AreEqual(expected(), before, what + ", before");
            bool isFirst = true;
            foreach (object other in Others(value))
            {
                object whole = owner();
                Write(whole, path, other, byScript);
                changed(whole);
                YaspSimulation.Simulate(kStep);
                Assert.AreEqual(expected(), inSimulation(), $"{what} = {other}");
                if (isFirst) Assert.AreNotEqual(before, inSimulation(), $"{what} = {other}");
                isFirst = false;
            }
            Assert.AreEqual(before, inSimulation(), what + ", back");
        }

        // The last one is the value itself.
        private static IEnumerable<object> Others(object value)
        {
            switch (value)
            {
                case bool on: return new object[] { !on, on };
                case float number:
                    float next = number == 0f ? 1e-10f : math.asfloat(math.asint(number) + 1);
                    return new object[] { number + 0.25f, number, next, float.NaN, float.NaN, float.PositiveInfinity, number };
                case Enum choice: return Enum.GetValues(choice.GetType()).Cast<object>().Where(other => !other.Equals(choice)).Append(choice);
                default: throw new ArgumentException($"{value?.GetType().Name ?? "null"} is new here.");
            }
        }

        private static void Write(object owner, FieldInfo[] path, object value, bool byScript)
        {
            FieldInfo field = path[0];
            if (path.Length > 1)
            {
                object part = field.GetValue(owner);
                Write(part, path.Skip(1).ToArray(), value, byScript);
                value = part;
            }
            string name = char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1);
            PropertyInfo property = byScript ? owner.GetType().GetProperty(name) : null;
            if (property != null && property.CanWrite) property.SetValue(owner, value);
            else field.SetValue(owner, value);
        }

        // The way to every single number, switch, choice, object and list that Unity saves.
        private static IEnumerable<FieldInfo[]> Leaves(Type type)
        {
            if (type.BaseType?.Assembly == typeof(YaspComponent).Assembly)
                foreach (FieldInfo[] path in Leaves(type.BaseType)) yield return path;
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.IsNotSerialized || !(field.IsPublic || field.IsDefined(typeof(SerializeField)))) continue;
                bool hasParts = field.FieldType == typeof(Vector3) ||
                    (field.FieldType.IsValueType && !field.FieldType.IsEnum && field.FieldType.Assembly == typeof(YaspComponent).Assembly);
                if (!hasParts) yield return new[] { field };
                else foreach (FieldInfo[] path in Leaves(field.FieldType)) yield return path.Prepend(field).ToArray();
            }
        }

        private static string NameOf(FieldInfo[] path) => path[path.Length - 1].Name;

        private static bool IsSetting(FieldInfo[] path) => !kUnused.Contains(NameOf(path)) && !kReferences.Contains(NameOf(path));

        private static FieldInfo Field(Type type, string name) => type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

        // The second of two, on a character with a chain.
        private YaspCollider NewCollider(bool isGlobal)
        {
            Character character = NewCharacter();
            YaspCollider[] colliders = new[] { character.Body, character.Head }.Select(obj => obj.gameObject.AddComponent<YaspCollider>()).ToArray();
            foreach (YaspCollider collider in colliders) collider.IsGlobal = isGlobal;
            if (!isGlobal) character.Chain.Colliders = colliders;
            YaspSimulation.Simulate(kStep);
            return colliders[1];
        }

        private YaspConstraint NewConstraint(Type type)
        {
            var constraint = (YaspConstraint)New("Object").gameObject.AddComponent(type);
            for (int i = 0; i < kSources; i++) constraint.Sources.Add(new ConstraintSource(New("Source " + i), 0.5f + i));
            YaspSimulation.Simulate(kStep);
            return constraint;
        }

        private static YaspChain ChainOf(YaspCollider collider) => collider.transform.root.GetComponentInChildren<YaspChain>(true);

        // Of one that isn't global.
        private static int IndexOf(YaspCollider collider) => Description(ChainOf(collider)).Colliders.IndexOf(collider);

        private static int PlaceOf(YaspCollider global)
        {
            Assert.IsTrue(Driver.Globals.TryGetId(global, out int id));
            return Enumerable.Range(0, Driver.Globals.Count).Single(place => Driver.Globals.Colliders.IdAt(place) == id);
        }

        private static string InSimulation(YaspCollider collider)
        {
            if (!collider.IsGlobal) return Describe(Sim(ChainOf(collider)).Data.Colliders[IndexOf(collider)].Settings);
            GlobalData data = default;
            Driver.Globals.Colliders.Share(ref data);
            return Describe(data.Settings[PlaceOf(collider)]);
        }

        // The same, read from the component without comparing anything.
        private static string Expected(YaspCollider collider) => Describe(SceneDescriptionBuilder.ReadCollider(collider));

        private static int IndexOf(YaspConstraint constraint) => Description(constraint).Constraints.FindIndex(link => link.Component == constraint);

        private static ConstraintRecord RecordOf(YaspConstraint constraint) => Sim(constraint).Data.Constraints[IndexOf(constraint)];

        private static string InSimulation(YaspConstraint constraint)
        {
            ConstraintRecord record = RecordOf(constraint);
            IEnumerable<SourceRecord> sources = Sim(constraint).Data.Sources.ToArray().Skip(record.FirstSource).Take(record.SourceCount);
            return Describe(record.Active, record.Weight, record.Settings, sources.Select(source => (source.Weight, source.Offset)));
        }

        private static string Expected(YaspConstraint constraint)
        {
            IEnumerable<ConstraintSource> sources = Enumerable.Range(0, constraint.SourceCount).Select(constraint.ReadSource)
                .Where(source => source.Transform != null);
            ConstraintSettings settings = ConstraintSettingsReader.Read(constraint).Normalized;
            return Describe(constraint.IsRunning, constraint.ReadWeight(), settings, sources.Select(source =>
            {
                RigidTransform offset = ConstraintSettingsReader.ReadOffset(source);
                return (source.Weight, new RigidTransform(math.normalizesafe(offset.rot, quaternion.identity), offset.pos));
            }));
        }

        private static string Describe(bool active, float weight, ConstraintSettings settings,
            IEnumerable<(float Weight, RigidTransform Offset)> sources) =>
            $"Active {active}, Weight {Describe(weight)}, {Describe(settings)}" +
            string.Concat(sources.Select(source => $"\nWeight {Describe(source.Weight)}, {Describe(source.Offset)}"));

        // Every number to the last bit. For Equals, NaN isn't the same as itself.
        private static string Describe(object value)
        {
            if (value is float number) return $"{number} ({math.asint(number):x})";
            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum) return value.ToString();
            return string.Join(", ", type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Select(field => $"{field.Name}: {Describe(field.GetValue(value))}"));
        }
    }
}
