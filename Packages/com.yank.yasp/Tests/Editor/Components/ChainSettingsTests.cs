using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Components
{
    public class ChainSettingsTests : SceneFixture
    {
        [Test]
        public void NumberReplacesTheCurve()
        {
            var chain = NewComponent<YaspChain>();
            chain.Stiffness = new CurveValue(0.5f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            Assert.AreEqual(0.5f, chain.Stiffness.Evaluate(0f), 1e-6f);
            Assert.AreEqual(0f, chain.Stiffness.Evaluate(1f), 1e-6f);

            chain.Stiffness = chain.Stiffness.WithValue(0.8f);
            Assert.IsTrue(chain.Stiffness.UseCurve);
            Assert.AreEqual(0.8f, chain.Stiffness.Evaluate(0f), 1e-6f);

            chain.Stiffness = 0.4f;
            Assert.IsFalse(chain.Stiffness.UseCurve);
            Assert.AreEqual(0.4f, chain.Stiffness.Evaluate(1f));
            // It can still be switched on again in the Inspector.
            Assert.AreEqual(0f, chain.Stiffness.Curve.Evaluate(1f), 1e-6f);
        }

        [Test]
        public void SwitchingTheCurveOnChangesNothingAtFirst()
        {
            CurveValue value = CurveValue.WithFlatCurve(0.3f);
            Assert.IsFalse(value.UseCurve);
            Assert.AreEqual(0.3f, new CurveValue(0.3f, value.Curve).Evaluate(0.7f), 1e-6f);
            // As Unity loads it when nothing was saved for the curve.
            Assert.AreEqual(0.3f, new CurveValue(0.3f, new AnimationCurve()).Evaluate(0.7f));
        }

        [Test]
        public void CopiesDontShareCurves()
        {
            var curve = AnimationCurve.Constant(0f, 1f, 1f);
            var first = NewComponent<YaspChain>();
            first.ReturnStrength = new CurveValue(0.5f, curve);
            ChainSettings settings = first.Capture();
            var second = NewComponent<YaspChain>();
            second.Apply(settings);

            curve.AddKey(0.5f, 0f);
            settings.ReturnStrength.Curve.AddKey(0.5f, 0f);
            settings.ReturnStrength = new CurveValue(0.1f, AnimationCurve.Constant(0f, 1f, 0f));
            Assert.AreEqual(2, first.ReturnStrength.Curve.length);
            Assert.AreEqual(2, second.ReturnStrength.Curve.length);
            Assert.AreEqual(0.5f, second.ReturnStrength.Evaluate(0.5f), 1e-6f);
        }

        [Test]
        public void ApplyMovesValuesIntoRange()
        {
            var chain = NewComponent<YaspChain>();
            chain.Apply(new ChainSettings { Gravity = -3f, Radius = -1f, AngleLimitDegrees = 400f });
            Assert.AreEqual(-1f, chain.Gravity.Value);
            Assert.AreEqual(0f, chain.Radius.Value);
            Assert.AreEqual(180f, chain.AngleLimitDegrees.Value);
        }

        [Test]
        public void ApplyAndCaptureCopyGrabFollow()
        {
            var chain = NewComponent<YaspChain>();
            Assert.AreEqual(0.5f, chain.GrabFollow);
            chain.Apply(new ChainSettings { GrabFollow = 0.25f });
            Assert.AreEqual(0.25f, chain.GrabFollow);
            Assert.AreEqual(0.25f, chain.Capture().GrabFollow);
        }

        [Test]
        public void PresetIsACopy()
        {
            YaspPreset preset = Track(ScriptableObject.CreateInstance<YaspPreset>());
            ChainSettings settings = ChainSettings.Default;
            settings.ReturnStrength = new CurveValue(0.7f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            preset.CopyFrom(settings);
            var chain = NewComponent<YaspChain>();
            preset.ApplyTo(chain);
            settings.ReturnStrength = 0.2f;
            preset.CopyFrom(settings);
            Assert.AreEqual(0.7f, chain.ReturnStrength.Value);
            Assert.AreEqual(0f, chain.ReturnStrength.Evaluate(1f), 1e-6f);
        }

        // Every setting but Radius, which stays as it is: the bones of another character have another thickness.
        [TestCase(0.1f)]
        [TestCase(0.3f)]
        public void PresetsHaveEverySettingButTheRadius(float radius)
        {
            ChainSettings changed = ChainSettings.Default;
            object boxed = changed;
            foreach (PropertyInfo property in SettingProperties) property.SetValue(boxed, Changed(property.PropertyType));
            changed = (ChainSettings)boxed;
            YaspPreset preset = Track(ScriptableObject.CreateInstance<YaspPreset>());
            preset.CopyFrom(changed);

            var chain = NewComponent<YaspChain>();
            chain.Radius = radius;
            preset.ApplyTo(chain);
            ChainSettings applied = chain.Capture(), alone = preset.ApplyTo(new ChainSettings { Radius = radius });
            foreach (PropertyInfo property in SettingProperties)
            {
                object expected = property.Name == nameof(ChainSettings.Radius) ? new CurveValue(radius) : property.GetValue(changed);
                AssertSame(expected, property.GetValue(applied), property.Name);
                AssertSame(expected, property.GetValue(alone), property.Name);
            }
        }

        // The Inspector of a preset shows them like those of a chain.
        [Test]
        public void PresetsSaveTheFieldsOfChainSettingsButRadius()
        {
            Type saved = typeof(YaspPreset).GetField("settings", BindingFlags.Instance | BindingFlags.NonPublic).FieldType;
            FieldInfo[] chain = FieldContract.SavedFields(typeof(ChainSettings)).Where(field => field.Name != "radius").ToArray();
            FieldInfo[] preset = FieldContract.SavedFields(saved).ToArray();
            CollectionAssert.AreEqual(chain.Select(field => field.Name), preset.Select(field => field.Name));
            for (int i = 0; i < chain.Length; i++)
            {
                Assert.AreEqual(chain[i].FieldType, preset[i].FieldType, chain[i].Name);
                CollectionAssert.AreEqual(chain[i].CustomAttributes.Select(Describe), preset[i].CustomAttributes.Select(Describe), chain[i].Name);
            }
        }

        private static IEnumerable<PropertyInfo> SettingProperties =>
            typeof(ChainSettings).GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property => property.CanWrite);

        // Not the default, and in the range of every setting.
        private static object Changed(Type type)
        {
            if (type == typeof(CurveValue)) return new CurveValue(0.25f, AnimationCurve.Linear(0f, 1f, 1f, 0.5f));
            if (type == typeof(float)) return 0.25f;
            Array values = Enum.GetValues(type);
            return values.GetValue(values.Length - 1);
        }

        private static void AssertSame(object expected, object actual, string name)
        {
            if (expected is CurveValue a && actual is CurveValue b)
            {
                Assert.AreEqual(a.Value, b.Value, name);
                Assert.AreEqual(a.UseCurve, b.UseCurve, name);
                if (a.UseCurve) Assert.AreEqual(a.Curve.Evaluate(1f), b.Curve.Evaluate(1f), 1e-6f, name);
            }
            else Assert.AreEqual(expected, actual, name);
        }

        private static string Describe(CustomAttributeData attribute) =>
            attribute.AttributeType.Name + "(" + string.Join(", ", attribute.ConstructorArguments.Select(argument => argument.Value)) + ")";

        [Test]
        public void OnlyRealChangesCount()
        {
            var chain = NewComponent<YaspChain>();
            chain.TakeChanges();
            Assert.AreEqual(ComponentChanges.None, chain.TakeChanges());

            chain.ReturnStrength = 0.3f;
            Assert.AreEqual(ComponentChanges.Settings, chain.TakeChanges());
            Assert.AreEqual(ComponentChanges.None, chain.TakeChanges());

            Transform root = New("Root");
            chain.Root = root;
            Assert.AreEqual(ComponentChanges.References, chain.TakeChanges());
            chain.Root = root;
            Assert.AreEqual(ComponentChanges.None, chain.TakeChanges());

            chain.Colliders = new[] { NewComponent<YaspCollider>() };
            Assert.AreEqual(ComponentChanges.References, chain.TakeChanges());

            chain.ResetMotion();
            chain.Teleport();
            Assert.AreEqual(ComponentChanges.Reset | ComponentChanges.Teleport, chain.TakeChanges());

            chain.SettingsAreAnimated = true;
            chain.TakeChanges();
            Assert.AreEqual(ComponentChanges.Settings, chain.TakeChanges());
        }

        // After loading, and when it is added. Nobody knows what it referred to before, so anything can be new.
        [Test]
        public void TheFirstValidationStartsMotionAgain()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var chain = NewComponent<YaspChain>();
            MethodInfo validate = typeof(YaspComponent).GetMethod("OnValidate", flags);
            typeof(YaspComponent).GetField("_references", flags).SetValue(chain, null);
            chain.TakeChanges();
            validate.Invoke(chain, null);
            Assert.AreEqual(ComponentChanges.Settings | ComponentChanges.References | ComponentChanges.Reset, chain.TakeChanges());
            validate.Invoke(chain, null);
            Assert.AreEqual(ComponentChanges.Settings, chain.TakeChanges());
        }

        [Test]
        public void ListsAreCopied()
        {
            var chain = NewComponent<YaspChain>();
            var ignored = new[] { New("A"), New("B") };
            chain.Ignored = ignored;
            ignored[0] = null;
            Assert.AreEqual("A", chain.Ignored[0].name);
            chain.Ignored = chain.Ignored;
            Assert.AreEqual(2, chain.Ignored.Count);
            chain.Ignored = null;
            Assert.IsEmpty(chain.Ignored);
        }

        [Test]
        public void DestroyedRootIsNotTheOwnObject()
        {
            var chain = NewComponent<YaspChain>();
            Assert.AreSame(chain.transform, chain.Subject);
            Transform root = New("Root");
            chain.Root = root;
            Assert.AreSame(root, chain.Subject);
            UnityEngine.Object.DestroyImmediate(root.gameObject);
            Assert.IsTrue(chain.Subject == null);
            chain.Root = null;
            Assert.AreSame(chain.transform, chain.Subject);
        }

        [Test]
        public void SimulateNeedsARealTime([Values(-1f, float.NaN, float.PositiveInfinity)] float deltaTime) =>
            Assert.Throws<ArgumentOutOfRangeException>(() => YaspSimulation.Simulate(deltaTime));
    }
}
