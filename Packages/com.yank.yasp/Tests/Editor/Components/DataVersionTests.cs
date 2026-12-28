using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Components
{
    public class DataVersionTests : SceneFixture
    {
        [Test]
        public void NewComponentsHaveTheCurrentVersion([ValueSource(typeof(FieldContract), nameof(FieldContract.Components))] Type type)
        {
            var data = (IVersionedData)New("Component").gameObject.AddComponent(type);
            Assert.AreEqual(data.CurrentDataVersion, data.DataVersion);
        }

        [Test]
        public void NewerDataCantBeChanged()
        {
            var chain = NewComponent<YaspChain>();
            MakeNewer(chain);
            Assert.IsTrue(chain.IsFromNewerVersion);
            Assert.Throws<InvalidOperationException>(() => chain.ReturnStrength = 1f);
            Assert.Throws<InvalidOperationException>(() => chain.Root = New("Root"));
            Assert.Throws<InvalidOperationException>(() => chain.Ignored = null);
            Assert.Throws<InvalidOperationException>(() => chain.BonesAreAnimated = true);
            Assert.Throws<InvalidOperationException>(() => chain.Apply(ChainSettings.Default));

            var constraint = NewComponent<YaspScaleConstraint>();
            constraint.Sources.Add(new ConstraintSource(New("Source")));
            MakeNewer(constraint);
            Assert.Throws<InvalidOperationException>(() => constraint.Weight = 0f);
            Assert.Throws<InvalidOperationException>(() => constraint.ObjectIsAnimated = true);
            Assert.Throws<InvalidOperationException>(() => constraint.Sources.Clear());
            Assert.Throws<InvalidOperationException>(() => constraint.Sources[0] = default);
            Assert.AreEqual(1, constraint.Sources.Count);

            YaspSettings settings = Track(ScriptableObject.CreateInstance<YaspSettings>());
            MakeNewer(settings);
            Assert.Throws<InvalidOperationException>(() => settings.MaxStepsPerFrame = 1);

            // These aren't a YaspComponent.
            YaspWind wind = New("Wind").gameObject.AddComponent<YaspWind>();
            MakeNewer(wind);
            Assert.Throws<InvalidOperationException>(() => wind.Strength = 1f);
            Assert.Throws<InvalidOperationException>(() => wind.Turbulence = 1f);
            Assert.Throws<InvalidOperationException>(() => wind.GustSpeed = 2f);
            Assert.Throws<InvalidOperationException>(() => wind.Range = 2f);
            Assert.AreEqual((0.3f, 0.5f, 1f, 0f), (wind.Strength, wind.Turbulence, wind.GustSpeed, wind.Range));

            YaspGrabber grabber = New("Grabber").gameObject.AddComponent<YaspGrabber>();
            grabber.Grabbing = true;
            MakeNewer(grabber);
            Assert.Throws<InvalidOperationException>(() => grabber.Radius = 1f);
            Assert.Throws<InvalidOperationException>(() => grabber.Grabbing = false);
            Assert.Throws<InvalidOperationException>(grabber.Grab);
            Assert.Throws<InvalidOperationException>(grabber.Release);
            Assert.Throws<InvalidOperationException>(grabber.ReleaseAndPose);
            Assert.AreEqual((0.1f, true), (grabber.Radius, grabber.Grabbing));
        }

        // A chain only gets a copy of what a preset has, so a preset of another version can be used and changed like any other.
        [Test]
        public void PresetsHaveNoVersion()
        {
            Assert.IsFalse(typeof(IVersionedData).IsAssignableFrom(typeof(YaspPreset)));
            CollectionAssert.DoesNotContain(FieldContract.SavedFields(typeof(YaspPreset)).Select(field => field.Name), "dataVersion");
        }

        internal static void MakeNewer(object data) => ((IVersionedData)data).DataVersion = ((IVersionedData)data).CurrentDataVersion + 1;
    }
}
