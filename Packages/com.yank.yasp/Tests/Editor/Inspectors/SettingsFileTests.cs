using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    public class SettingsFileTests
    {
        private Object[] _preloaded;
        private string _path;

        [SetUp]
        public void RemoveSettings()
        {
            _preloaded = PlayerSettings.GetPreloadedAssets();
            PlayerSettings.SetPreloadedAssets(_preloaded.Where(asset => !(asset is YaspSettings)).ToArray());
        }

        [TearDown]
        public void RestoreSettings()
        {
            if (_path != null) AssetDatabase.DeleteAsset(_path);
            PlayerSettings.SetPreloadedAssets(_preloaded);
        }

        [Test]
        public void SavedSettingsAreFoundAndPreloaded()
        {
            Assert.IsNull(SettingsFile.Find());
            var settings = ScriptableObject.CreateInstance<YaspSettings>();
            settings.hideFlags = HideFlags.DontSave;
            settings.MaxStepsPerFrame = 3;
            SettingsFile.Save(settings);
            _path = AssetDatabase.GetAssetPath(settings);
            Assert.IsNotEmpty(_path);
            Assert.AreSame(settings, SettingsFile.Find());
            Assert.AreEqual(3, SettingsFile.Find().MaxStepsPerFrame);
            CollectionAssert.Contains(PlayerSettings.GetPreloadedAssets(), settings);
        }
    }
}
