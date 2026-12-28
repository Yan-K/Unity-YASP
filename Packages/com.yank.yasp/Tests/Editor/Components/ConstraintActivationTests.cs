using System;
using System.Reflection;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests.Components
{
    // From the settings of a component to the simulation, and what Activate sets.
    public class ConstraintActivationTests : SceneFixture
    {
        private static Type[] AllTypes => new[]
        {
            typeof(YaspPositionConstraint), typeof(YaspRotationConstraint), typeof(YaspScaleConstraint), typeof(YaspParentConstraint),
            typeof(YaspAimConstraint), typeof(YaspLookAtConstraint)
        };

        [Test]
        public void TheObjectStaysWhereItIs([ValueSource(nameof(AllTypes))] Type type, [Values(1u, 2u, 3u, 4u, 5u, 6u)] uint seed, [Values] bool isAnimated)
        {
            var random = new Random(seed);
            void Place(Transform transform, bool mirrored)
            {
                transform.localPosition = random.NextFloat3(-2f, 2f);
                transform.localRotation = random.NextQuaternionRotation();
                transform.localScale = math.exp(random.NextFloat3(-0.6f, 0.6f)) * (mirrored ? new float3(-1f, 1f, 1f) : 1f);
            }
            Transform character = New("Character"), body = New("Body", character), hat = New("Hat", body);
            Place(character, seed % 2 == 0);
            Place(body, seed % 3 == 0);
            Place(hat, false);
            var constraint = (YaspConstraint)New("Settings", character).gameObject.AddComponent(type);
            constraint.ConstrainedObject = hat;
            constraint.InLocalSpace = seed % 4 == 3;
            constraint.ObjectIsAnimated = isAnimated;
            constraint.Weight = seed % 2 == 0 ? 0.4f : 1f;
            for (int i = 0; i < seed % 3 + 1; i++)
            {
                // One that moves along, one somewhere else and one that doesn't exist.
                Transform source = New("Source " + i, i == 0 ? character : null);
                Place(source, false);
                constraint.Sources.Add(new ConstraintSource(source, random.NextFloat(0.3f, 1f)) { PositionOffset = Vector3.one, RotationOffsetDegrees = Vector3.one });
                if (i == 0) constraint.Sources.Add(new ConstraintSource(null));
            }
            if (constraint is YaspAimConstraint aim)
            {
                aim.UpMode = AimUpMode.ObjectRotation;
                aim.UpObject = body;
                aim.AimAxis = new Vector3(1f, 2f, 0f);
            }
            if (constraint is YaspLookAtConstraint lookAt) lookAt.RollDegrees = 40f;

            ConstraintActivation found = ConstraintActivation.Find(constraint);
            Assert.AreEqual(constraint.SourceCount, found.SourceOffsets.Length);
            Apply(found, constraint);
            AssertStays(constraint, hat);
        }

        // An animation can raise the weights later. The object stays then too, and doesn't jump to its sources.
        [Test]
        public void SourcesWithoutWeightKeepTheObjectInPlaceOnceTheyHaveSome([ValueSource(nameof(AllTypes))] Type type, [Values(1, 2)] int count)
        {
            Transform character = New("Character"), hat = New("Hat", character);
            hat.localPosition = new Vector3(0.1f, 0.2f, 0.3f);
            hat.localRotation = quaternion.EulerXYZ(0.3f, 0.5f, -0.2f);
            hat.localScale = new Vector3(1f, 2f, 1.5f);
            var constraint = (YaspConstraint)hat.gameObject.AddComponent(type);
            for (int i = 0; i < count; i++)
            {
                Transform source = New("Source " + i, character);
                source.localPosition = new Vector3(1f, 2f + i, 3f);
                source.localRotation = quaternion.RotateX(1f + i);
                source.localScale = new Vector3(3f, 2f, 1f + i);
                constraint.Sources.Add(new ConstraintSource(source, 0f) { PositionOffset = Vector3.one, RotationOffsetDegrees = Vector3.one });
            }

            ConstraintActivation found = ConstraintActivation.Find(constraint);
            for (int i = 0; i < count; i++) Assert.AreEqual(0f, constraint.Sources[i].Weight, "Only reads:");
            Apply(found, constraint);
            for (int i = 0; i < count; i++)
            {
                ConstraintSource source = constraint.Sources[i];
                source.Weight = 1f;
                constraint.Sources[i] = source;
            }
            AssertStays(constraint, hat);
        }

        // The first frames with what Activate has found.
        private static void AssertStays(YaspConstraint constraint, Transform hat)
        {
            SceneDescription scene = SceneDescriptionBuilder.Build(hat.root, new YaspComponent[] { constraint });
            using var simulation = new SimScene(scene.Simulation);
            for (int i = 0; i < scene.Nodes.Count; i++)
                if (scene.Simulation.Nodes[i].WorldInput) simulation.SetInputWorld(i, ConstraintActivation.PoseOf(scene.Nodes[i]));
            scene.Constraints[0].Update(simulation.Block, 0);
            for (int frame = 0; frame < 3; frame++) simulation.Advance(0.02f);
            LocalPose local = simulation.GetOutputLocal(scene.Nodes.IndexOf(hat));
            PoseAssert.Near(hat.localPosition, local.Position, 2e-5f, "Position");
            PoseAssert.Near(hat.localRotation, local.Rotation, 2e-5f, "Rotation");
            PoseAssert.Near(hat.localScale, local.Scale, 2e-5f, "Scale");
        }

        [Test]
        public void NothingToActivate()
        {
            var constraint = NewComponent<YaspPositionConstraint>();
            constraint.transform.localPosition = new Vector3(1f, 2f, 3f);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), ConstraintActivation.Find(constraint).RestPosition);
            constraint.ConstrainedObject = New("Gone");
            UnityEngine.Object.DestroyImmediate(constraint.ConstrainedObject.gameObject);
            Assert.IsNull(ConstraintActivation.Find(constraint));
        }

        // Only those of the kind are used, so it doesn't matter if the others have another value than in the component.
        [Test]
        public void SettingsReachTheSimulation()
        {
            var parent = NewComponent<YaspParentConstraint>();
            parent.PositionAxes = new AxisMask(true, false, true);
            parent.RotationAxes = new AxisMask(false, true, false);
            parent.RestPosition = new Vector3(1f, 2f, 3f);
            parent.RestRotationDegrees = new Vector3(20f, -30f, 40f);
            parent.SmoothingSeconds = 0.5f;
            parent.HoldInWorld = parent.RebakeOnRelease = true;
            ConstraintSettings settings = ConstraintSettingsReader.Read(parent);
            Assert.AreEqual(AxisFlags.X | AxisFlags.Z, settings.PositionAxes);
            Assert.AreEqual(AxisFlags.Y, settings.RotationAxes);
            Assert.AreEqual(new float3(1f, 2f, 3f), settings.Rest.Position);
            PoseAssert.Near(quaternion.EulerZXY(math.radians(new float3(20f, -30f, 40f))), settings.Rest.Rotation, 1e-6f, "Rest rotation");
            Assert.AreEqual(0.5f, settings.SmoothingSeconds);
            Assert.AreEqual(ConstraintOptions.HoldInWorld | ConstraintOptions.RebakeOnRelease, settings.Options);
            foreach (Type type in AllTypes)
            {
                var constraint = (YaspConstraint)New("Component").gameObject.AddComponent(type);
                Assert.AreEqual(ConstraintOptions.None, ConstraintSettingsReader.Read(constraint).Options);
                constraint.ObjectIsAnimated = true;
                Assert.AreEqual(ConstraintOptions.TargetIsAnimated, ConstraintSettingsReader.Read(constraint).Options);
            }

            var scale = NewComponent<YaspScaleConstraint>();
            scale.RestScale = new Vector3(2f, 3f, 4f);
            scale.ScaleOffset = new Vector3(5f, 6f, 7f);
            scale.InLocalSpace = true;
            settings = ConstraintSettingsReader.Read(scale);
            Assert.AreEqual(new float3(2f, 3f, 4f), settings.Rest.Scale);
            Assert.AreEqual(new float3(5f, 6f, 7f), settings.Offset.Scale);
            Assert.AreEqual(ConstraintOptions.LocalSpace, settings.Options);

            var lookAt = NewComponent<YaspLookAtConstraint>();
            lookAt.UseUpObject = true;
            lookAt.RollDegrees = 90f;
            settings = ConstraintSettingsReader.Read(lookAt);
            Assert.AreEqual(UpMode.TowardNode, settings.UpMode);
            Assert.AreEqual(math.PI / 2f, settings.RollRadians, 1e-6f);
            foreach (AimUpMode mode in Enum.GetValues(typeof(AimUpMode)))
            {
                var aim = NewComponent<YaspAimConstraint>();
                aim.UpMode = mode;
                aim.AimAxis = Vector3.right;
                settings = ConstraintSettingsReader.Read(aim);
                Assert.AreEqual((int)mode, (int)settings.UpMode);
                Assert.AreEqual(math.right(), settings.AimAxis);
            }
        }

        // Animations write to the fields and can leave anything there.
        [Test]
        public void NoSettingCanBeNaN([ValueSource(nameof(AllTypes))] Type type)
        {
            var constraint = (YaspConstraint)New("Broken").gameObject.AddComponent(type);
            for (Type owner = type; owner != typeof(YaspComponent); owner = owner.BaseType)
                foreach (FieldInfo field in owner.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType == typeof(float)) field.SetValue(constraint, float.NaN);
                    if (field.FieldType == typeof(Vector3)) field.SetValue(constraint, new Vector3(float.NaN, float.PositiveInfinity, 1f));
                }
            ConstraintSettings settings = ConstraintSettingsReader.Read(constraint);
            Assert.IsTrue(settings.Rest.IsFinite && settings.Offset.IsFinite);
            Assert.IsTrue(math.all(math.isfinite(settings.AimAxis + settings.UpAxis + settings.UpVector)));
            Assert.IsTrue(math.isfinite(settings.SmoothingSeconds + settings.RollRadians + constraint.ReadWeight()));
        }

        // The same as ConstraintActivator, which needs serialization.
        private static void Apply(ConstraintActivation found, YaspConstraint constraint)
        {
            switch (constraint)
            {
                case YaspPositionConstraint position:
                    position.RestPosition = found.RestPosition;
                    position.PositionOffset = found.PositionOffset;
                    break;
                case YaspRotationConstraint rotation:
                    rotation.RestRotationDegrees = found.RestDegrees;
                    rotation.RotationOffsetDegrees = found.OffsetDegrees;
                    break;
                case YaspScaleConstraint scale:
                    scale.RestScale = found.RestScale;
                    scale.ScaleOffset = found.ScaleOffset;
                    break;
                case YaspParentConstraint parent:
                    parent.RestPosition = found.RestPosition;
                    parent.RestRotationDegrees = found.RestDegrees;
                    for (int i = 0; i < found.SourceOffsets.Length; i++)
                    {
                        ConstraintSource source = parent.Sources[i];
                        source.PositionOffset = found.SourceOffsets[i].Position;
                        source.RotationOffsetDegrees = found.SourceOffsets[i].Degrees;
                        parent.Sources[i] = source;
                    }
                    break;
                case YaspAimConstraint aim:
                    aim.RestRotationDegrees = found.RestDegrees;
                    aim.RotationOffsetDegrees = found.OffsetDegrees;
                    break;
                case YaspLookAtConstraint lookAt:
                    lookAt.RestRotationDegrees = found.RestDegrees;
                    lookAt.RotationOffsetDegrees = found.OffsetDegrees;
                    break;
            }
        }
    }
}
