using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Components
{
    public class SettingsTests : SceneFixture
    {
        [Test]
        public void StepsComeFromTheSettings()
        {
            var settings = Track(ScriptableObject.CreateInstance<YaspSettings>());
            Assert.AreEqual(StepRule.Default, settings.StepRule);
            settings.MaxStepsPerFrame = 3;
            Assert.AreEqual(StepRule.Fixed(1.0 / 60.0, 3), settings.StepRule);
        }

        // Like a file that was changed by hand: the property would limit these.
        [TestCase(0, 1)]
        [TestCase(int.MinValue, 1)]
        [TestCase(int.MaxValue, int.MaxValue)]
        public void AnySavedNumberGivesARule(int saved, int maxSteps)
        {
            var settings = Track(ScriptableObject.CreateInstance<YaspSettings>());
            typeof(YaspSettings)
                .GetField("maxStepsPerFrame", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(settings, saved);
            Assert.AreEqual(StepRule.Default.WithMaxSteps(maxSteps), settings.StepRule);
        }
    }
}
