using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Components
{
    // Fields that are marked as animated have to work in animation clips, and the others must not show up there.
    public class AnimationTests : SceneFixture
    {
        [Test]
        public void OnlyAnimatedFieldsCanBeAnimated([ValueSource(typeof(FieldContract), nameof(FieldContract.Components))] Type type)
        {
            Component component = New(type.Name).gameObject.AddComponent(type);
            IEnumerable<string> expected = FieldContract.Fields(component)
                .Where(field => field.Animated)
                .SelectMany(field => field.Type == typeof(Vector3) ? new[] { field.Path + ".x", field.Path + ".y", field.Path + ".z" } : new[] { field.Path });
            CollectionAssert.AreEquivalent(expected.Append("m_Enabled"), Bindings(component).Select(binding => binding.propertyName));
        }

        [Test]
        public void AnimationsReachTheFields([ValueSource(typeof(FieldContract), nameof(FieldContract.Components))] Type type)
        {
            Component component = New(type.Name).gameObject.AddComponent(type);
            component.gameObject.AddComponent<Animator>();
            var serialized = new SerializedObject(component);
            var clip = Track(new AnimationClip());
            var expected = new List<string>();
            EditorCurveBinding[] bindings = Bindings(component);
            foreach (EditorCurveBinding binding in bindings)
            {
                SerializedProperty property = serialized.FindProperty(binding.propertyName);
                // No default is 0.25.
                float value = property.propertyType != SerializedPropertyType.Boolean ? 0.25f : property.boolValue ? 0f : 1f;
                expected.Add($"{binding.propertyName}: {value}");
                AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, 1f, value));
            }

            AnimationMode.StartAnimationMode();
            try
            {
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(component.gameObject, clip, 0.5f);
                AnimationMode.EndSampling();
                serialized.Update();
                CollectionAssert.AreEqual(expected, bindings.Select(binding => $"{binding.propertyName}: {ValueOf(serialized.FindProperty(binding.propertyName))}"));
            }
            finally
            {
                AnimationMode.StopAnimationMode();
            }
        }

        private static float ValueOf(SerializedProperty property)
        {
            if (property.propertyType != SerializedPropertyType.Boolean) return property.floatValue;
            return property.boolValue ? 1f : 0f;
        }

        private static EditorCurveBinding[] Bindings(Component component) => AnimationUtility
            .GetAnimatableBindings(component.gameObject, component.gameObject)
            .Where(binding => binding.type == component.GetType())
            .ToArray();
    }
}
