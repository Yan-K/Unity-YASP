using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using YanK.Yasp.Tests.Driver;

namespace YanK.Yasp.Editor.Tests.Components
{
    // Reads the files of the presets that come with YASP as text, so that this also works without Unity.
    public class PresetFileTests
    {
        private static string Package => UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(PresetFileTests).Assembly).resolvedPath;

        [Test]
        public void EveryFileHasATest() =>
            CollectionAssert.AreEquivalent(
                BuiltInPresetTests.Names, Directory.GetFiles(Path.Combine(Package, "Presets"), "*.asset").Select(Path.GetFileNameWithoutExtension));

        // Every setting that there is, with the numbers that BuiltInPresetTests runs.
        [Test]
        public void TheFilesHaveTheNumbersOfTheTests([ValueSource(typeof(BuiltInPresetTests), nameof(BuiltInPresetTests.Names))] string name)
        {
            string[] lines = File.ReadAllLines(Path.Combine(Package, "Presets", name + ".asset"));
            string script = File.ReadAllLines(Path.Combine(Package, "Runtime/Settings/YaspPreset.cs.meta")).Single(line => line.StartsWith("guid: ", StringComparison.Ordinal));
            StringAssert.Contains(script, lines.Single(line => line.StartsWith("  m_Script:", StringComparison.Ordinal)));
            CollectionAssert.Contains(lines, "  m_Name: " + name);
            CollectionAssert.AreEqual(Expected(BuiltInPresetTests.SettingsOf(name)), Read(lines));
        }

        private static List<string> Expected(ChainSettings settings)
        {
            var expected = new List<string>();
            object preset = PresetSettings.From(settings);
            foreach (FieldInfo field in FieldContract.SavedFields(typeof(PresetSettings)))
            {
                object value = field.GetValue(preset);
                if (value is CurveValue curve)
                {
                    expected.Add($"{field.Name}.value: {curve.Value.ToString(CultureInfo.InvariantCulture)}");
                    expected.Add($"{field.Name}.useCurve: {(curve.UseCurve ? 1 : 0)}");
                }
                else expected.Add($"{field.Name}: {(value is Enum ? Convert.ToInt32(value) : value)}");
            }
            return expected;
        }

        // The lines of the settings, without the curves, which nothing uses.
        private static List<string> Read(string[] lines)
        {
            var found = new List<string>();
            string setting = null;
            foreach (string line in lines.Skip(Array.IndexOf(lines, "  settings:") + 1))
            {
                string text = line.TrimStart();
                int depth = line.Length - text.Length;
                if (depth == 4 && text.EndsWith(":", StringComparison.Ordinal)) setting = text.TrimEnd(':');
                else if (depth == 4) found.Add(text);
                else if (depth == 6 && text != "curve:") found.Add($"{setting}.{text}");
            }
            return found;
        }
    }
}
