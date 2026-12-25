using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp.Editor.Tests.Components
{
    // Lists what Unity saves of a type, from its fields.
    internal static class FieldContract
    {
        public sealed class Field
        {
            public string Path;
            public Type Type;
            public object Default;
            public bool Animated;
        }

        // Types with a file of their own.
        public static Type[] Components => new[]
        {
            typeof(YaspChain), typeof(YaspCollider), typeof(YaspPositionConstraint), typeof(YaspRotationConstraint),
            typeof(YaspScaleConstraint), typeof(YaspParentConstraint), typeof(YaspAimConstraint), typeof(YaspLookAtConstraint),
            typeof(YaspAnimatorOutput), typeof(YaspGrabber), typeof(YaspWind)
        };

        public static Type[] Assets => new[] { typeof(YaspPreset), typeof(YaspSettings) };

        public static Type[] Enums => new[]
        {
            typeof(BehaviourModel), typeof(BranchMode), typeof(MotionMode), typeof(SteadyMode), typeof(LimitMode), typeof(ColliderShape),
            typeof(AimUpMode), typeof(SimulationTiming), typeof(SimulationClock)
        };

        public static List<Field> Fields(object instance)
        {
            var fields = new List<Field>();
            Add(instance, "", instance is Component, fields);
            return fields;
        }

        // The public property of a saved field: the name of the field with a capital letter.
        public static string PropertyName(FieldInfo field) => char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1);

        public static IEnumerable<FieldInfo> SavedFields(Type type)
        {
            // Unity starts with the fields of the base class.
            IEnumerable<FieldInfo> inherited = type.BaseType?.Assembly == typeof(YaspComponent).Assembly ? SavedFields(type.BaseType) : Enumerable.Empty<FieldInfo>();
            return inherited.Concat(type
                .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(field => field.GetCustomAttribute<NonSerializedAttribute>() == null && (field.IsPublic || field.GetCustomAttribute<SerializeField>() != null))
                .OrderBy(field => field.MetadataToken));
        }

        private static void Add(object instance, string prefix, bool canAnimate, List<Field> fields)
        {
            foreach (FieldInfo field in SavedFields(instance.GetType()))
            {
                object value = field.GetValue(instance);
                bool animated = canAnimate && field.GetCustomAttribute<NotKeyableAttribute>() == null;
                if (field.FieldType.IsValueType && !field.FieldType.IsEnum && field.FieldType.Assembly == typeof(YaspComponent).Assembly)
                {
                    Add(value, prefix + field.Name + ".", animated, fields);
                    continue;
                }
                fields.Add(new Field
                {
                    Path = prefix + field.Name,
                    Type = field.FieldType,
                    Default = value,
                    Animated = animated && (field.FieldType == typeof(float) || field.FieldType == typeof(bool) || field.FieldType == typeof(Vector3))
                });
            }
        }

        // The text of SerializedFields.md.
        public static string Describe(Func<Type, object> create)
        {
            var text = new StringBuilder(
                "# Serialized fields\n\n" +
                "Everything that YASP saves, with the paths for `SerializedObject` and animation clips. Scenes, prefabs, animations and other " +
                "tools depend on it, so the tests fail when anything here is different from the code.\n\n" +
                "- A field with another name loses what was saved under the old one, and animations and other tools break.\n" +
                "- New enum values, and values that mean something else now, need a higher `kDataVersion` of the type, so that older " +
                "versions of YASP leave the data alone.\n" +
                "- Only the paths marked as animated work in animations.\n" +
                "- Other tools shouldn't write `dataVersion`.\n" +
                "- Presets have no version. What a file has that this version doesn't know is left out, and what it lacks has its default.\n");
            foreach (Type type in Components.Concat(Assets)) DescribeFields(type, create(type), text);
            foreach (Type type in Enums) DescribeEnum(type, text);
            return text.ToString();
        }

        private static void DescribeFields(Type type, object instance, StringBuilder text)
        {
            bool isComponent = instance is Component;
            text.Append($"\n## {type.FullName}, {type.Assembly.GetName().Name}\n\n");
            text.Append(isComponent ? "| Path | Type | Default | Animated |\n|---|---|---|---|\n" : "| Path | Type | Default |\n|---|---|---|\n");
            List<Field> fields = Fields(instance);
            AddSourceItems(fields);
            string[] rows = fields
                .Select(field => $"| `{field.Path}` | {TypeName(field.Type)} | {DefaultText(field)} |" + (!isComponent ? "" : field.Animated ? " yes |" : " |"))
                .ToArray();
            foreach (string row in JoinItems(rows)) text.Append(row).Append('\n');
        }

        // What each item of the source list has. The list is empty in a new component, so it doesn't show up by itself.
        private static void AddSourceItems(List<Field> fields)
        {
            int list = fields.FindIndex(field => field.Type == typeof(List<ConstraintSource>));
            if (list < 0) return;
            var items = new List<Field>();
            Add(new ConstraintSource(), fields[list].Path + ".Array.data[…].", false, items);
            fields.InsertRange(list + 1, items);
        }

        // Sixteen identical source fields as one row.
        private static IEnumerable<string> JoinItems(string[] rows)
        {
            int count = ConstraintSources.FieldCount;
            var done = new HashSet<string>();
            foreach (string row in rows)
            {
                string joined = row;
                int item = row.IndexOf(".item", StringComparison.Ordinal);
                if (item >= 0)
                {
                    string start = row.Substring(0, item + 5);
                    string end = row.Substring(row.IndexOf('.', item + 5));
                    if (Enumerable.Range(0, count).All(i => rows.Contains(start + i + end))) joined = $"{start}0…{count - 1}{end}";
                }
                if (done.Add(joined)) yield return joined;
            }
        }

        private static void DescribeEnum(Type type, StringBuilder text)
        {
            text.Append($"\n## {type.FullName}\n\n| Value | Name |\n|---|---|\n");
            foreach (object value in Enum.GetValues(type)) text.Append($"| {Convert.ToInt32(value)} | {value} |\n");
        }

        private static string TypeName(Type type)
        {
            if (type == typeof(float)) return "float";
            if (type == typeof(int)) return "int";
            if (type == typeof(bool)) return "bool";
            if (type == typeof(string)) return "string";
            return type.IsGenericType ? $"List&lt;{type.GetGenericArguments()[0].Name}&gt;" : type.Name;
        }

        // Unity turns lists that don't exist into empty ones.
        private static string DefaultText(Field field) => field.Default == null && field.Type.IsGenericType ? "empty" : ValueText(field.Default);

        private static string ValueText(object value)
        {
            switch (value)
            {
                case null: return "none";
                case "": return "empty";
                case UnityEngine.Object obj: return obj == null ? "none" : obj.name;
                case bool flag: return flag ? "true" : "false";
                case float number: return number.ToString(CultureInfo.InvariantCulture);
                case Vector3 vector: return $"({ValueText(vector.x)}, {ValueText(vector.y)}, {ValueText(vector.z)})";
                case AnimationCurve curve: return curve.length == 0 ? "none" : string.Join(" ", curve.keys.Select(key => $"({ValueText(key.time)}, {ValueText(key.value)})"));
                case IList list: return list.Count == 0 ? "empty" : list.Count + " items";
                default: return value.ToString();
            }
        }
    }
}
