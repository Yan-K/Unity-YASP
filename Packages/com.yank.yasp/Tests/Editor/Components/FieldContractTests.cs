using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Components
{
    public class FieldContractTests : SceneFixture
    {
        [Test]
        public void SavedFieldsAreTheOnesInTheFile()
        {
            string package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(FieldContractTests).Assembly).resolvedPath;
            string[] expected = File.ReadAllText(Path.Combine(package, "Tests/Editor/Components/SerializedFields.md")).Replace("\r", "").Split('\n');
            string[] actual = FieldContract.Describe(Create).Split('\n');
            for (int i = 0; i < Math.Max(expected.Length, actual.Length); i++)
            {
                string inFile = i < expected.Length ? expected[i] : null;
                string inCode = i < actual.Length ? actual[i] : null;
                if (inFile != inCode) Assert.Fail($"SerializedFields.md, line {i + 1}\nFile: {inFile}\nCode: {inCode}");
            }
        }

        [Test]
        public void EveryTypeIsInTheContract()
        {
            Type[] types = typeof(YaspComponent).Assembly.GetTypes().Where(type => type.Namespace == typeof(YaspComponent).Namespace).ToArray();
            CollectionAssert.AreEquivalent(
                types.Where(type => !type.IsAbstract && typeof(MonoBehaviour).IsAssignableFrom(type)), FieldContract.Components);
            CollectionAssert.AreEquivalent(types.Where(type => typeof(ScriptableObject).IsAssignableFrom(type)), FieldContract.Assets);
            IEnumerable<Type> enums = FieldContract.Components.Concat(FieldContract.Assets)
                .SelectMany(type => FieldContract.Fields(Create(type))).Select(field => field.Type).Where(type => type.IsEnum).Distinct();
            CollectionAssert.AreEquivalent(enums, FieldContract.Enums);
        }

        [Test]
        public void EveryFieldHasAPublicProperty([ValueSource(typeof(FieldContract), nameof(FieldContract.Components))] Type type)
        {
            // Settings have their own properties, and those have to exist on the component too.
            foreach (FieldInfo field in FieldContract.SavedFields(type).Concat(type == typeof(YaspChain) ? FieldContract.SavedFields(typeof(ChainSettings)) : new FieldInfo[0]))
            {
                if (field.Name == "dataVersion" || field.FieldType == typeof(ChainSettings)) continue;
                // Only for the Inspector.
                if (field.Name == "activatedObjects") continue;
                PropertyInfo property = type.GetProperty(FieldContract.PropertyName(field));
                Assert.IsNotNull(property, field.Name);
                Assert.IsTrue(property.CanWrite || field.FieldType == typeof(ConstraintSources), field.Name);
            }
        }

        [Test]
        public void RangesForTheInspectorAreTheRealOnes()
        {
            foreach (FieldInfo field in FieldContract.SavedFields(typeof(ChainSettings)).Where(field => field.FieldType == typeof(CurveValue)))
            {
                var range = field.GetCustomAttribute<CurveRangeAttribute>();
                Assert.IsNotNull(range, field.Name);
                PropertyInfo property = typeof(ChainSettings).GetProperty(FieldContract.PropertyName(field));
                object settings = ChainSettings.Default;
                property.SetValue(settings, (CurveValue)float.MinValue);
                Assert.AreEqual(range.Min, ((CurveValue)property.GetValue(settings)).Value, field.Name);
                property.SetValue(settings, (CurveValue)float.MaxValue);
                Assert.AreEqual(range.Max, ((CurveValue)property.GetValue(settings)).Value, field.Name);
                property.SetValue(settings, (CurveValue)float.NaN);
                Assert.AreEqual(0f, ((CurveValue)property.GetValue(settings)).Value, field.Name);
            }
        }

        private object Create(Type type) => typeof(Component).IsAssignableFrom(type)
            ? (object)New(type.Name).gameObject.AddComponent(type)
            : Track(ScriptableObject.CreateInstance(type));
    }
}
