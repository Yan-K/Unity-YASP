using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor.Tests
{
    // Rules that only the source text can show.
    [NoAutoStaticsCleanup]
    public class SourceRulesTests
    {
        // Strings are here so that a // inside one isn't taken for a comment.
        private static readonly Regex kStringsAndComments = new Regex(
            @"(?:\$@|@\$|@)""(?:[^""]|"""")*""|""(?:\\.|[^""\\\r\n])*""|'(?:\\.|[^'\\\r\n])*'|//[^\r\n]*|/\*[\s\S]*?\*/");

        // Whole words: TransformAccess is allowed. Time alone counts too, as it is what follows "using UnityEngine".
        private static readonly Regex kSceneAccess = new Regex(
            @"\b(?:Transform|GameObject|MonoBehaviour)\b|\bUnityEngine\s*\.\s*Time\b|(?<![\w.])Time\s*\.\s*\w+");

        private static readonly Regex kVersionCheck = new Regex(@"^[ \t]*#[ \t]*(?:if|elif)\b[^\r\n]*\bUNITY_\w*", RegexOptions.Multiline);

        private static readonly string[] kVersionCheckFiles = { "Runtime/Compat.cs", "Editor/Compat.cs" };

        // Unity doesn't import a style sheet with a selector that USS doesn't have, or takes the rule for more than it says.
        private static readonly Regex kSelector = new Regex(
            @"^(?!\s*$)(?:(?:^|\s*>\s*|\s+)(?:\*|(?=[.#:\w])\w*)(?:[.#][\w-]+|:(?:hover|active|inactive|focus|selected|disabled|enabled|checked|root)(?![\w-]))*)+$");

        private static readonly Regex kStyleRule = new Regex(@"([^{}]*)\{([^{}]*)\}");

        // Those of the oldest version that YASP runs in, when the tests run there.
        private static readonly HashSet<string> kStyleProperties = new HashSet<string>(typeof(IStyle).GetProperties().Select(StyleName).Concat(new[]
        {
            "-unity-font-style", "-unity-text-outline", "all", "border-color", "border-radius", "border-width", "flex", "margin", "padding", "transition",
        }));

        [Test]
        public void CoreDoesNotTouchTheScene()
        {
            var files = SourceFiles("Runtime/Core").ToList();
            Assert.IsNotEmpty(files);
            AssertNone(files, kSceneAccess);
        }

        [Test]
        public void OnlyCompatChecksTheUnityVersion()
        {
            var files = SourceFiles("").ToList();
            CollectionAssert.IsSubsetOf(kVersionCheckFiles, files);
            AssertNone(files.Except(kVersionCheckFiles), kVersionCheck);
        }

        [TestCase("Transform bone;", ExpectedResult = "1: Transform")]
        [TestCase("\n\nvar o = new GameObject();", ExpectedResult = "3: GameObject")]
        [TestCase("class A : MonoBehaviour { }", ExpectedResult = "1: MonoBehaviour")]
        [TestCase("using T = UnityEngine.Time;", ExpectedResult = "1: UnityEngine.Time")]
        [TestCase("float dt = Time.deltaTime;", ExpectedResult = "1: Time.deltaTime")]
        [TestCase("var s = \"//\"; Transform bone;", ExpectedResult = "1: Transform")]
        [TestCase("/* one\n two */ Transform bone;", ExpectedResult = "2: Transform")]
        [TestCase("TransformAccess a; TransformAccessArray b; RigidTransform c;", ExpectedResult = "")]
        [TestCase("float Time; step.Time.ToString(); SimTime.Now();", ExpectedResult = "")]
        [TestCase("// Transform\n/* GameObject\n MonoBehaviour */ /// <see cref=\"Transform\"/>", ExpectedResult = "")]
        public string FindsSceneAccess(string source) => string.Join(", ", Find(source, kSceneAccess));

        [TestCase("#if UNITY_2022_3_OR_NEWER", ExpectedResult = "1: #if UNITY_2022_3_OR_NEWER")]
        [TestCase("\n  # elif A && !UNITY_EDITOR", ExpectedResult = "2: # elif A && !UNITY_EDITOR")]
        [TestCase("#if DEBUG", ExpectedResult = "")]
        [TestCase("// #if UNITY_EDITOR", ExpectedResult = "")]
        public string FindsVersionChecks(string source) => string.Join(", ", Find(source, kVersionCheck));

        [Test]
        public void StyleSheetsUseOnlyWhatUssHas()
        {
            var files = SourceFiles("", "*.uss").ToList();
            Assert.IsNotEmpty(files);
            var found = files.SelectMany(file => FindInStyles(File.ReadAllText(Path.Combine(PackageRoot, file))).Select(text => file + ":" + text));
            Assert.IsEmpty(string.Join("\n", found));
        }

        [TestCase(".a > .b-c .d__e--f:hover:checked,\n#name,\nLabel.a > *,\n* { color: red; --mine: 1px; -unity-font-style: bold; }", ExpectedResult = "")]
        [TestCase("/* .a + .b */ .a { background-image: url(\"a.png\"); margin: 0 1px; }", ExpectedResult = "")]
        [TestCase(".a { }\n\n.a > .b + .c { }", ExpectedResult = "3: .a > .b + .c")]
        [TestCase(".a ~ .b { }", ExpectedResult = "1: .a ~ .b")]
        [TestCase(".a,\n.a:first-child { }", ExpectedResult = "2: .a:first-child")]
        [TestCase(".a:not(.b), .a::before, [name] { }", ExpectedResult = "1: .a:not(.b), 1: .a::before, 1: [name]")]
        [TestCase(".a {\n    gap: 4px;\n    unity-text-align: left;\n}", ExpectedResult = "2: gap, 3: unity-text-align")]
        [TestCase(".a { color: var(--b, red); }", ExpectedResult = "1: var(--b, red)")]
        public string FindsWhatUssDoesNotHave(string source) => string.Join(", ", FindInStyles(source));

        // Each selector and property that USS doesn't have, and each var() with a fallback, which 2022.3 gets wrong, as "line: text".
        private static IEnumerable<string> FindInStyles(string source)
        {
            string code = Regex.Replace(source, @"/\*[\s\S]*?\*/", match => Regex.Replace(match.Value, @"[^\r\n]", " "));
            string At(int index, string text) => code.Take(index).Count(c => c == '\n') + 1 + ": " + text;
            foreach (Match rule in kStyleRule.Matches(code))
            {
                foreach (Match selector in Regex.Matches(rule.Groups[1].Value, @"[^,\s][^,]*"))
                    if (!kSelector.IsMatch(selector.Value.TrimEnd())) yield return At(rule.Index + selector.Index, selector.Value.TrimEnd());
                foreach (Match property in Regex.Matches(rule.Groups[2].Value, @"(?<=^|;)\s*([\w-]+)(?=\s*:)"))
                    if (!property.Groups[1].Value.StartsWith("--") && !kStyleProperties.Contains(property.Groups[1].Value))
                        yield return At(rule.Groups[2].Index + property.Groups[1].Index, property.Groups[1].Value);
                foreach (Match fallback in Regex.Matches(rule.Groups[2].Value, @"var\([^)]*,[^)]*\)"))
                    yield return At(rule.Groups[2].Index + fallback.Index, fallback.Value);
            }
        }

        // unityTextAlign is -unity-text-align.
        private static string StyleName(System.Reflection.PropertyInfo property)
        {
            string name = Regex.Replace(property.Name, "[A-Z]", letter => "-" + letter.Value.ToLowerInvariant());
            return name.StartsWith("unity-") ? "-" + name : name;
        }

        private static void AssertNone(IEnumerable<string> files, Regex rule)
        {
            var found = files.SelectMany(file => Find(File.ReadAllText(Path.Combine(PackageRoot, file)), rule).Select(text => file + ":" + text));
            Assert.IsEmpty(string.Join("\n", found));
        }

        // Each match as "line: text".
        private static IEnumerable<string> Find(string source, Regex rule)
        {
            string code = kStringsAndComments.Replace(source, match =>
                match.Value[0] == '/' ? Regex.Replace(match.Value, @"[^\r\n]", " ") : match.Value);
            foreach (Match match in rule.Matches(code))
                yield return code.Take(match.Index).Count(c => c == '\n') + 1 + ": " + match.Value.Trim();
        }

        // Relative to the package, with forward slashes.
        private static IEnumerable<string> SourceFiles(string folder, string pattern = "*.cs") =>
            Directory.GetFiles(Path.Combine(PackageRoot, folder), pattern, SearchOption.AllDirectories)
                .Select(path => path.Substring(PackageRoot.Length + 1).Replace('\\', '/'));

        private static string PackageRoot =>
            Path.GetFullPath(UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SourceRulesTests).Assembly).resolvedPath);
    }
}
