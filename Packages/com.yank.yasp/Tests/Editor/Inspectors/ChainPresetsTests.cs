using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;
using YanK.Yasp.Tests.Driver;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    public class ChainPresetsTests : SceneFixture
    {
        private const string kPath = "Assets/YaspPresetTest.asset", kFolder = "Assets/YaspPresetTestFolder";

        [TearDown]
        public void DeleteFiles()
        {
            AssetDatabase.DeleteAsset(kPath);
            AssetDatabase.DeleteAsset(kFolder);
        }

        [Test]
        public void ApplyingASavedPresetCopiesEverySetting()
        {
            using var original = new SerializedObject(NewComponent<YaspChain>("Original"));
            Fill(original);
            YaspPreset preset = ChainPresets.Save(original, kPath);
            Assert.AreEqual(kPath, AssetDatabase.GetAssetPath(preset));
            AssertSameSettings(original.targetObject, preset);

            YaspChain a = NewComponent<YaspChain>("A"), b = NewComponent<YaspChain>("B");
            using var both = new SerializedObject(new Object[] { a, b });
            ChainPresets.Apply(preset, both);
            AssertSameSettings(preset, a);
            AssertSameSettings(preset, b);
        }

        [Test]
        public void ApplyingCanBeUndone()
        {
            var preset = Track(ScriptableObject.CreateInstance<YaspPreset>());
            using (var serialized = new SerializedObject(preset)) Fill(serialized);
            YaspChain chain = NewComponent<YaspChain>(), untouched = NewComponent<YaspChain>();
            using var target = new SerializedObject(chain);
            ChainPresets.Apply(preset, target);
            AssertSameSettings(preset, chain);
            Undo.PerformUndo();
            AssertSameSettings(untouched, chain);
            Undo.PerformRedo();
            AssertSameSettings(preset, chain);
        }

        [Test]
        public void OnlySettingsAreCopied()
        {
            YaspChain chain = NewComponent<YaspChain>();
            chain.TipOffset = Vector3.up;
            chain.TeleportSpeed = 5f;
            using var target = new SerializedObject(chain);
            ChainPresets.Apply(Track(ScriptableObject.CreateInstance<YaspPreset>()), target);
            Assert.AreEqual(Vector3.up, chain.TipOffset);
            Assert.AreEqual(5f, chain.TeleportSpeed);
        }

        [Test]
        public void TheRadiusStaysWithTheChain()
        {
            var preset = Track(ScriptableObject.CreateInstance<YaspPreset>());
            using (var serialized = new SerializedObject(preset)) Fill(serialized);
            YaspChain thin = NewComponent<YaspChain>(), thick = NewComponent<YaspChain>();
            thin.Radius = 0.1f;
            thick.Radius = 0.3f;
            using var both = new SerializedObject(new Object[] { thin, thick });
            ChainPresets.Apply(preset, both);
            AssertSameSettings(preset, thin);
            AssertSameSettings(preset, thick);
            Assert.AreEqual(0.1f, thin.Radius.Value);
            Assert.IsFalse(thin.Radius.UseCurve);
            Assert.AreEqual(0.3f, thick.Radius.Value);
        }

        [Test]
        public void TheRadiusIsntSaved()
        {
            using var chain = new SerializedObject(NewComponent<YaspChain>());
            Fill(chain);
            YaspPreset preset = ChainPresets.Save(chain, kPath);
            AssertSameSettings(chain.targetObject, preset);
            using var saved = new SerializedObject(preset);
            Assert.IsNull(saved.FindProperty("settings.radius"));
            StringAssert.DoesNotContain("radius", File.ReadAllText(kPath));
        }

        // The Inspector and scripts give a chain the same.
        [Test]
        public void ApplyingIsTheSameAsFromScripts()
        {
            var preset = Track(ScriptableObject.CreateInstance<YaspPreset>());
            using (var serialized = new SerializedObject(preset)) Fill(serialized);
            YaspChain inspector = NewComponent<YaspChain>(), script = NewComponent<YaspChain>();
            inspector.Radius = script.Radius = 0.1f;
            using (var target = new SerializedObject(inspector)) ChainPresets.Apply(preset, target);
            preset.ApplyTo(script);
            using var a = new SerializedObject(inspector);
            using var b = new SerializedObject(script);
            Assert.IsTrue(SerializedProperty.DataEquals(a.FindProperty("settings"), b.FindProperty("settings")));
        }

        [Test]
        public void ChangingThePresetLaterDoesntChangeTheChain()
        {
            var preset = Track(ScriptableObject.CreateInstance<YaspPreset>());
            YaspChain chain = NewComponent<YaspChain>(), untouched = NewComponent<YaspChain>();
            using (var target = new SerializedObject(chain)) ChainPresets.Apply(preset, target);
            using (var serialized = new SerializedObject(preset)) Fill(serialized);
            AssertSameSettings(untouched, chain);
        }

        [Test]
        public void SavingOverAPresetKeepsItsFile()
        {
            using var chain = new SerializedObject(NewComponent<YaspChain>());
            ChainPresets.Save(chain, kPath);
            string guid = AssetDatabase.AssetPathToGUID(kPath);
            Fill(chain);
            YaspPreset preset = ChainPresets.Save(chain, kPath);
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(kPath));
            AssertSameSettings(chain.targetObject, preset);
        }

        // A file of another version of YASP: fields that this one doesn't know are left out, and those that the file lacks have their
        // defaults. The number that YASP saves with components makes no difference here.
        [Test]
        public void PresetsOfOtherVersionsAreAppliedWithWhatTheyHave()
        {
            using var original = new SerializedObject(NewComponent<YaspChain>("Original"));
            Fill(original);
            ChainPresets.Save(original, kPath);
            List<string> lines = File.ReadAllLines(kPath).ToList();
            int settings = lines.IndexOf("  settings:");
            Assert.Greater(settings, 0);
            // A float, and a value with a curve, which has several lines.
            Assert.AreEqual(1, lines.RemoveAll(line => line.StartsWith("    grabFollow:")));
            int sway = lines.IndexOf("    sway:");
            Assert.Greater(sway, 0);
            int next = lines.FindIndex(sway + 1, line => !line.StartsWith("     "));
            Assert.Greater(next, sway + 1);
            lines.RemoveRange(sway, next - sway);
            lines.InsertRange(settings + 1, new[] { "    twirl: 3", "    ribbons:", "      value: 0.5", "      useCurve: 1" });
            lines.Insert(settings, "  dataVersion: 99");
            lines.Add("  notes: Something newer");
            File.WriteAllText(kPath, string.Join("\n", lines) + "\n");
            AssetDatabase.ImportAsset(kPath, ImportAssetOptions.ForceUpdate);
            var preset = AssetDatabase.LoadAssetAtPath<YaspPreset>(kPath);
            Assert.IsNotNull(preset);

            ChainSettings expected = ((YaspChain)original.targetObject).Capture(), defaults = ChainSettings.Default;
            expected.Sway = defaults.Sway;
            expected.GrabFollow = defaults.GrabFollow;
            YaspChain other = NewComponent<YaspChain>("Expected"), inspector = NewComponent<YaspChain>("Inspector"), script = NewComponent<YaspChain>("Script");
            other.Apply(expected);
            using (var target = new SerializedObject(inspector)) ChainPresets.Apply(preset, target);
            AssertSameSettings(other, inspector);
            preset.ApplyTo(script);
            AssertSameSettings(other, script);

            // It can be saved over and changed as any other, and then only has what this version knows.
            string guid = AssetDatabase.AssetPathToGUID(kPath);
            preset.CopyFrom(expected);
            ChainPresets.Save(original, kPath);
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(kPath));
            AssertSameSettings(original.targetObject, AssetDatabase.LoadAssetAtPath<YaspPreset>(kPath));
            StringAssert.DoesNotContain("twirl", File.ReadAllText(kPath));
        }

        // PresetFileTests compares the files with these numbers without Unity.
        [Test]
        public void BuiltInPresetsAreAppliedWithoutRadius([ValueSource(typeof(BuiltInPresetTests), nameof(BuiltInPresetTests.Names))] string name)
        {
            var preset = AssetDatabase.LoadAssetAtPath<YaspPreset>(ChainPresets.BuiltInFolder + name + ".asset");
            Assert.IsNotNull(preset);
            YaspChain chain = NewComponent<YaspChain>(), expected = NewComponent<YaspChain>();
            expected.Apply(BuiltInPresetTests.SettingsOf(name));
            chain.Radius = 0.07f;
            using (var target = new SerializedObject(chain)) ChainPresets.Apply(preset, target);
            AssertSameSettings(expected, chain);
            Assert.AreEqual(0.07f, chain.Radius.Value);
        }

        // The same in the Inspector and in YASP Manager: first those that come with YASP, then those of the project.
        [Test]
        public void TheMenuStartsWithTheBuiltInPresets([Values] bool canSave)
        {
            using (var chain = new SerializedObject(NewComponent<YaspChain>())) ChainPresets.Save(chain, kPath);
            YaspPreset applied = null;
            bool isSaved = false;
            List<MenuChoice> choices = ChainPresets.Choices(preset => applied = preset, canSave ? () => isSaved = true : (System.Action)null);
            string[] names = choices.Select(choice => choice.ToString()).ToArray();
            CollectionAssert.AreEqual(new[] { "Ears", "Hair", "Skirt", "Tail", "---" }, names.Take(5));
            CollectionAssert.Contains(names.Skip(5), "YaspPresetTest");
            CollectionAssert.AreEqual(new[] { "---", UiText.SavePreset + (canSave ? "" : " (off)") }, names.Skip(names.Length - 2));
            choices[1].Do();
            Assert.AreEqual(ChainPresets.BuiltInFolder + "Hair.asset", AssetDatabase.GetAssetPath(applied));
            choices.Last().Do?.Invoke();
            Assert.AreEqual(canSave, isSaved);
        }

        // Those of the project say their folder where another one has the same name, also one that comes with YASP. That one doesn't.
        [Test]
        public void TheMenuTellsPresetsWithTheSameNameApart()
        {
            AssetDatabase.CreateFolder("Assets", kFolder.Substring("Assets/".Length));
            string[] paths = { kFolder + "/Hair.asset", kPath, kFolder + "/YaspPresetTest.asset", kFolder + "/YaspPresetTestOther.asset" };
            using (var chain = new SerializedObject(NewComponent<YaspChain>()))
                foreach (string path in paths) ChainPresets.Save(chain, path);
            YaspPreset applied = null;
            List<MenuChoice> choices = ChainPresets.Choices(preset => applied = preset, null);
            CollectionAssert.AreEqual(new[] { "Ears", "Hair", "Skirt", "Tail" }, choices.Take(4).Select(choice => choice.Name));
            string[] names = { $"Hair ({kFolder})", "YaspPresetTest (Assets)", $"YaspPresetTest ({kFolder})", "YaspPresetTestOther" };
            MenuChoice[] added = choices.Skip(5).Where(choice => names.Contains(choice.Name)).ToArray();
            CollectionAssert.AreEqual(names, added.Select(choice => choice.Name));
            for (int i = 0; i < paths.Length; i++)
            {
                added[i].Do();
                Assert.AreEqual(paths[i], AssetDatabase.GetAssetPath(applied));
            }
        }

        // No value here is a default, and all are in range.
        private static void Fill(SerializedObject serialized)
        {
            SerializedProperty property = serialized.FindProperty("settings");
            SerializedProperty end = property.GetEndProperty();
            while (property.Next(true) && !SerializedProperty.EqualContents(property, end))
            {
                if (property.name == "model") continue;
                switch (property.propertyType)
                {
                    case SerializedPropertyType.Float: property.floatValue = 0.25f; break;
                    case SerializedPropertyType.Boolean: property.boolValue = true; break;
                    case SerializedPropertyType.Enum: property.intValue = 1; break;
                    case SerializedPropertyType.AnimationCurve: property.animationCurveValue = AnimationCurve.Linear(0f, 1f, 1f, 0.5f); break;
                }
            }
            serialized.ApplyModifiedProperties();
        }

        // All but Radius, which stays with each chain.
        private static void AssertSameSettings(Object expected, Object actual)
        {
            using var a = new SerializedObject(expected);
            using var b = new SerializedObject(actual);
            SerializedProperty setting = a.FindProperty("settings");
            SerializedProperty end = setting.GetEndProperty();
            int compared = 0;
            for (bool more = setting.Next(true); more && !SerializedProperty.EqualContents(setting, end); more = setting.Next(false))
            {
                if (setting.name == "radius") continue;
                Assert.IsTrue(SerializedProperty.DataEquals(setting, b.FindProperty(setting.propertyPath)), setting.propertyPath);
                compared++;
            }
            Assert.Greater(compared, 10);
        }
    }
}
