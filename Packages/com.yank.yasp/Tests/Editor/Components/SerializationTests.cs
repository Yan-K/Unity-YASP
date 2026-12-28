using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Components
{
    // What Unity itself saves and loads.
    public class SerializationTests : SceneFixture
    {
        private const string kFolder = "Assets/YaspSerializationTests";

        private static IEnumerable<Type> AllTypes => FieldContract.Components.Concat(FieldContract.Assets);

        private static IEnumerable<Type> TypesWithNumbers => FieldContract.Components.Where(type => type != typeof(YaspAnimatorOutput));

        private static IEnumerable<Type> Constraints => FieldContract.Components.Where(type => typeof(YaspConstraint).IsAssignableFrom(type));

        [OneTimeTearDown]
        public void DeleteFolder() => AssetDatabase.DeleteAsset(kFolder);

        [Test]
        public void UnitySavesExactlyTheFieldsInTheContract([ValueSource(nameof(AllTypes))] Type type)
        {
            UnityEngine.Object obj = Create(type);
            IEnumerable<string> fields = FieldContract.Fields(obj).Select(field => $"{field.Path}: {KindOf(field.Type)}");
            CollectionAssert.AreEqual(fields, Values(obj).Select(value => $"{value.Path}: {value.Kind}"));
        }

        [Test]
        public void SavingAndLoadingAPrefabChangesNothing([ValueSource(typeof(FieldContract), nameof(FieldContract.Components))] Type type)
        {
            var component = (Component)Create(type);
            string[] defaults = Values(component).Select(value => value.Text).ToArray();
            Fill(component, component.transform);
            string[] before = Values(component).Select(value => value.Text).ToArray();
            // The test only says something if nothing was left at its default. The model has only one value.
            CollectionAssert.IsEmpty(before.Intersect(defaults).Where(text => !text.StartsWith("dataVersion:") && !text.StartsWith("settings.model:")));

            CreateFolder();
            string path = $"{kFolder}/{type.Name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(component.gameObject, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Component loaded = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent(type);
            CollectionAssert.AreEqual(before, Values(loaded).Select(value => value.Text));
        }

        [Test]
        public void SavingAndLoadingAnAssetChangesNothing([ValueSource(typeof(FieldContract), nameof(FieldContract.Assets))] Type type)
        {
            UnityEngine.Object asset = ScriptableObject.CreateInstance(type);
            Fill(asset, null);
            string[] before = Values(asset).Select(value => value.Text).ToArray();
            CreateFolder();
            string path = $"{kFolder}/{type.Name}.asset";
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            // So that it really comes from the file.
            Resources.UnloadAsset(asset);
            CollectionAssert.AreEqual(before, Values(AssetDatabase.LoadAssetAtPath(path, type)).Select(value => value.Text));
        }

        // Their files have nothing about it.
        [Test]
        public void ConstraintsFromBeforeObjectIsAnimatedDontHaveIt([ValueSource(nameof(Constraints))] Type type)
        {
            var constraint = (YaspConstraint)Create(type);
            constraint.ObjectIsAnimated = true;
            CreateFolder();
            string path = $"{kFolder}/Old {type.Name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(constraint.gameObject, path);
            Assert.IsTrue(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<YaspConstraint>().ObjectIsAnimated);
            string[] lines = File.ReadAllLines(path), old = Array.FindAll(lines, line => line.Trim() != "objectIsAnimated: 1");
            Assert.AreEqual(lines.Length - 1, old.Length);
            File.WriteAllText(path, string.Join("\n", old) + "\n");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Assert.IsFalse(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<YaspConstraint>().ObjectIsAnimated);
        }

        // Other tools can write either way.
        [Test]
        public void PropertiesAndSerializedObjectGiveTheSame([ValueSource(typeof(FieldContract), nameof(FieldContract.Components))] Type type)
        {
            Transform shared = New("Shared");
            var written = (Component)Create(type);
            Fill(written, shared);
            var set = (Component)Create(type);
            foreach (FieldInfo field in FieldContract.SavedFields(type))
            {
                // Only the buttons in the Inspector write activatedObjects.
                if (field.Name == "dataVersion" || field.Name == "activatedObjects") continue;
                if (written is YaspChain chain && field.FieldType == typeof(ChainSettings))
                {
                    foreach (PropertyInfo setting in typeof(ChainSettings).GetProperties(BindingFlags.Instance | BindingFlags.Public))
                        type.GetProperty(setting.Name).SetValue(set, setting.GetValue(chain.Capture()));
                }
                else if (written is YaspConstraint constraint && field.FieldType == typeof(ConstraintSources))
                {
                    foreach (ConstraintSource source in constraint.Sources) ((YaspConstraint)set).Sources.Add(source);
                }
                else
                {
                    PropertyInfo property = type.GetProperty(FieldContract.PropertyName(field));
                    property.SetValue(set, property.GetValue(written));
                }
            }
            CollectionAssert.AreEqual(Written(written), Written(set));

            IEnumerable<string> Written(Component component) => Values(component).Select(value => value.Text).Where(text => !text.StartsWith("activatedObjects"));
        }

        [Test]
        public void ApplyGivesTheSameAsSerializedObject()
        {
            var written = NewComponent<YaspChain>();
            Fill(written, New("Shared"));
            var applied = NewComponent<YaspChain>();
            applied.Apply(written.Capture());
            CollectionAssert.AreEqual(SettingsOf(written), SettingsOf(applied));

            IEnumerable<string> SettingsOf(YaspChain chain) => Values(chain).Select(value => value.Text).Where(text => text.StartsWith("settings."));
        }

        [Test]
        public void ValuesFromOtherToolsAreMovedIntoRange()
        {
            var chain = NewComponent<YaspChain>();
            var serialized = new SerializedObject(chain);
            serialized.FindProperty("settings.returnStrength.value").floatValue = 5f;
            serialized.FindProperty("settings.radius.value").floatValue = -1f;
            serialized.FindProperty("teleportSpeed").floatValue = -1f;
            serialized.ApplyModifiedProperties();
            Assert.AreEqual(1f, chain.ReturnStrength.Value);
            Assert.AreEqual(0f, chain.Radius.Value);
            Assert.AreEqual(0f, chain.TeleportSpeed);
        }

        [Test]
        public void EditingASettingDoesntStartMotionAgain()
        {
            var chain = NewComponent<YaspChain>();
            var serialized = new SerializedObject(chain);
            serialized.FindProperty("settings.returnStrength.value").floatValue = 0.1f;
            serialized.ApplyModifiedProperties();
            chain.TakeChanges();
            serialized.FindProperty("settings.returnStrength.value").floatValue = 0.2f;
            serialized.ApplyModifiedProperties();
            Assert.AreEqual(ComponentChanges.Settings, chain.TakeChanges());
            serialized.FindProperty("tipOffset").vector3Value = Vector3.up;
            serialized.ApplyModifiedProperties();
            Assert.AreEqual(ComponentChanges.Settings | ComponentChanges.References, chain.TakeChanges());
        }

        [Test]
        public void NewerDataIsKeptAsItIs([ValueSource(nameof(TypesWithNumbers))] Type type)
        {
            var component = (Component)Create(type);
            string number = NumberOf(type);
            // Out of range for this version.
            EditorJsonUtility.FromJsonOverwrite($"{{\"MonoBehaviour\":{{\"dataVersion\":99,\"{number}\":-7}}}}", component);
            var serialized = new SerializedObject(component);
            serialized.FindProperty("m_Enabled").boolValue = false;
            serialized.ApplyModifiedProperties();
            serialized.Update();
            var data = (IVersionedData)component;
            Assert.Greater(data.DataVersion, data.CurrentDataVersion);
            Assert.AreEqual(99, serialized.FindProperty("dataVersion").intValue);
            Assert.AreEqual(-7f, serialized.FindProperty(number).floatValue);

            GameObject copy = Track(UnityEngine.Object.Instantiate(component.gameObject));
            Assert.AreEqual(99, new SerializedObject(copy.GetComponent(type)).FindProperty("dataVersion").intValue);
        }

        // A field that can't be negative.
        private static string NumberOf(Type type)
        {
            if (type == typeof(YaspChain)) return "teleportSpeed";
            if (type == typeof(YaspWind)) return "strength";
            return type == typeof(YaspCollider) || type == typeof(YaspGrabber) ? "radius" : "weight";
        }

        private UnityEngine.Object Create(Type type) => typeof(Component).IsAssignableFrom(type)
            ? New(type.Name).gameObject.AddComponent(type)
            : Track(ScriptableObject.CreateInstance(type));

        private static void CreateFolder()
        {
            if (!AssetDatabase.IsValidFolder(kFolder)) AssetDatabase.CreateFolder("Assets", kFolder.Substring("Assets/".Length));
        }

        private readonly struct Value
        {
            public readonly string Path;
            public readonly SerializedPropertyType Kind;
            public readonly bool IsArray;
            public readonly string Text;

            public Value(SerializedProperty property)
            {
                Path = property.propertyPath;
                Kind = property.propertyType;
                IsArray = property.isArray;
                Text = Path + ": " + TextOf(property);
            }
        }

        // Every value that isn't made of others, without the ones Unity adds to every object.
        private static List<Value> Values(UnityEngine.Object obj)
        {
            var values = new List<Value>();
            SerializedProperty property = new SerializedObject(obj).GetIterator();
            bool enter = true;
            while (property.Next(enter))
            {
                bool isUnitys = property.propertyPath.StartsWith("m_");
                bool isGroup = property.propertyType == SerializedPropertyType.Generic && !property.isArray;
                enter = !isUnitys && isGroup;
                if (!isUnitys && !isGroup) values.Add(new Value(property));
            }
            return values;
        }

        private static SerializedPropertyType KindOf(Type type)
        {
            if (type == typeof(float)) return SerializedPropertyType.Float;
            if (type == typeof(int)) return SerializedPropertyType.Integer;
            if (type == typeof(bool)) return SerializedPropertyType.Boolean;
            if (type == typeof(string)) return SerializedPropertyType.String;
            if (type == typeof(Vector3)) return SerializedPropertyType.Vector3;
            if (type == typeof(AnimationCurve)) return SerializedPropertyType.AnimationCurve;
            if (type.IsEnum) return SerializedPropertyType.Enum;
            return typeof(UnityEngine.Object).IsAssignableFrom(type) ? SerializedPropertyType.ObjectReference : SerializedPropertyType.Generic;
        }

        private static string TextOf(SerializedProperty property)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Float: return Number(property.floatValue);
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.Enum: return property.intValue.ToString();
                case SerializedPropertyType.Boolean: return property.boolValue.ToString();
                case SerializedPropertyType.String: return property.stringValue;
                case SerializedPropertyType.Vector3:
                    Vector3 vector = property.vector3Value;
                    return $"{Number(vector.x)} {Number(vector.y)} {Number(vector.z)}";
                case SerializedPropertyType.ObjectReference:
                    UnityEngine.Object obj = property.objectReferenceValue;
                    return obj == null ? "none" : $"{obj.name} {obj.GetType().Name}";
                case SerializedPropertyType.AnimationCurve:
                    AnimationCurve curve = property.animationCurveValue;
                    IEnumerable<string> keys = curve.keys.Select(key => $"({Number(key.time)} {Number(key.value)} {Number(key.inTangent)} {Number(key.outTangent)})");
                    return $"{curve.preWrapMode} {string.Join(" ", keys)} {curve.postWrapMode}";
                case SerializedPropertyType.Generic when property.isArray:
                    var items = new List<string>();
                    for (int i = 0; i < property.arraySize; i++) items.Add(ItemText(property.GetArrayElementAtIndex(i)));
                    return $"{items.Count}: {string.Join(", ", items)}";
                default: throw new ArgumentException($"{property.propertyPath} has a type this test doesn't know: {property.propertyType}");
            }
        }

        private static string ItemText(SerializedProperty item)
        {
            if (item.propertyType != SerializedPropertyType.Generic) return TextOf(item);
            IEnumerable<string> parts = FieldContract.SavedFields(typeof(ConstraintSource)).Select(field => TextOf(item.FindPropertyRelative(field.Name)));
            return $"[{string.Join(", ", parts)}]";
        }

        private static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static T Get<T>(Transform reference) where T : Component =>
            reference.TryGetComponent(out T component) ? component : reference.gameObject.AddComponent<T>();

        // Gives every field its own value, within its range and different from the default.
        private static void Fill(UnityEngine.Object obj, Transform reference)
        {
            var serialized = new SerializedObject(obj);
            int number = 0;
            foreach (Value value in Values(obj))
            {
                if (value.Path == "dataVersion") continue;
                SerializedProperty property = serialized.FindProperty(value.Path);
                if (value.Path == "sources.count") property.intValue = ConstraintSources.FieldCount;
                else if (!value.IsArray) FillValue(property, ref number, reference);
                else
                {
                    property.arraySize = 2;
                    for (int i = 0; i < property.arraySize; i++)
                    {
                        SerializedProperty item = property.GetArrayElementAtIndex(i);
                        if (item.propertyType != SerializedPropertyType.Generic)
                        {
                            FillValue(item, ref number, reference);
                            continue;
                        }
                        foreach (FieldInfo field in FieldContract.SavedFields(typeof(ConstraintSource)))
                            FillValue(item.FindPropertyRelative(field.Name), ref number, reference);
                    }
                }
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void FillValue(SerializedProperty property, ref int number, Transform reference)
        {
            number++;
            switch (property.propertyType)
            {
                case SerializedPropertyType.Float: property.floatValue = number * 0.003f + 0.0001f; break;
                case SerializedPropertyType.Integer: property.intValue = number + 10; break;
                case SerializedPropertyType.Enum: property.enumValueIndex = property.enumNames.Length - 1; break;
                case SerializedPropertyType.Boolean: property.boolValue = !property.boolValue; break;
                case SerializedPropertyType.String: property.stringValue = "Name " + number; break;
                case SerializedPropertyType.Vector3: property.vector3Value = new Vector3(number, number + 0.25f, number + 0.5f); break;
                case SerializedPropertyType.AnimationCurve: property.animationCurveValue = AnimationCurve.Linear(0f, number, 2f, number + 1f); break;
                case SerializedPropertyType.ObjectReference:
                    if (property.type.Contains(nameof(YaspCollider))) property.objectReferenceValue = Get<YaspCollider>(reference);
                    else if (property.type.Contains(nameof(YaspChain))) property.objectReferenceValue = Get<YaspChain>(reference);
                    else if (property.type.Contains(nameof(Animator))) property.objectReferenceValue = Get<Animator>(reference);
                    else property.objectReferenceValue = reference;
                    break;
                default: throw new ArgumentException(property.propertyPath);
            }
        }
    }
}
