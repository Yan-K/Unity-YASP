using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Turns the settings of a constraint into the numbers that the simulation runs with, on the main thread. Allocates nothing.
    // Animations can write anything to the settings, so every value is limited again.
    internal static class ConstraintSettingsReader
    {
        public static ConstraintSettings Read(YaspConstraint constraint)
        {
            ConstraintFields fields = default;
            constraint.CopyFields(ref fields);
            RotationReader rest = default, offset = default;
            return Read(fields, ref rest, ref offset);
        }

        // For whenever a field has changed. Rest and offset are only for this constraint.
        public static ConstraintSettings Read(in ConstraintFields fields, ref RotationReader rest, ref RotationReader offset)
        {
            ConstraintSettings settings = ConstraintSettings.Default;
            if (fields.InLocalSpace) settings.Options |= ConstraintOptions.LocalSpace;
            if (fields.HoldInWorld) settings.Options |= ConstraintOptions.HoldInWorld;
            if (fields.RebakeOnRelease) settings.Options |= ConstraintOptions.RebakeOnRelease;
            if (fields.ObjectIsAnimated) settings.Options |= ConstraintOptions.TargetIsAnimated;
            settings.SmoothingSeconds = SettingRange.Limit(fields.SmoothingSeconds, 0f);

            switch (fields.Kind)
            {
                case ConstraintKind.Position:
                    settings.PositionAxes = Axes(fields.PositionAxes);
                    settings.Rest.Position = SettingRange.Limit(fields.RestPosition);
                    settings.Offset.Position = SettingRange.Limit(fields.PositionOffset);
                    break;
                case ConstraintKind.Rotation:
                    settings.RotationAxes = Axes(fields.RotationAxes);
                    settings.Rest.Rotation = rest.Read(fields.RestRotationDegrees);
                    settings.Offset.Rotation = offset.Read(fields.RotationOffsetDegrees);
                    break;
                case ConstraintKind.Scale:
                    settings.ScaleAxes = Axes(fields.ScaleAxes);
                    settings.Rest.Scale = SettingRange.Limit(fields.RestScale);
                    settings.Offset.Scale = SettingRange.Limit(fields.ScaleOffset);
                    break;
                case ConstraintKind.Parent:
                    settings.PositionAxes = Axes(fields.PositionAxes);
                    settings.RotationAxes = Axes(fields.RotationAxes);
                    settings.Rest.Position = SettingRange.Limit(fields.RestPosition);
                    settings.Rest.Rotation = rest.Read(fields.RestRotationDegrees);
                    break;
                case ConstraintKind.Aim:
                    settings.RotationAxes = Axes(fields.RotationAxes);
                    settings.Rest.Rotation = rest.Read(fields.RestRotationDegrees);
                    settings.Offset.Rotation = offset.Read(fields.RotationOffsetDegrees);
                    settings.AimAxis = SettingRange.Limit(fields.AimAxis);
                    settings.UpAxis = SettingRange.Limit(fields.UpAxis);
                    settings.UpVector = SettingRange.Limit(fields.UpVector);
                    settings.UpMode = Up(fields.UpMode);
                    break;
                case ConstraintKind.LookAt:
                    // The same as an aim constraint with the axes of the default settings, and a roll.
                    settings.RotationAxes = Axes(fields.RotationAxes);
                    settings.Rest.Rotation = rest.Read(fields.RestRotationDegrees);
                    settings.Offset.Rotation = offset.Read(fields.RotationOffsetDegrees);
                    settings.UpMode = fields.UseUpObject ? UpMode.TowardNode : UpMode.WorldY;
                    settings.RollRadians = math.radians(SettingRange.Limit(fields.RollDegrees));
                    break;
            }
            return settings;
        }

        // The source has to be limited already, as it is from ReadSource.
        public static RigidTransform ReadOffset(in ConstraintSource source) =>
            new RigidTransform(RotationReader.ToRotation(source.RotationOffsetDegrees), source.PositionOffset);

        private static AxisFlags Axes(AxisMask mask) =>
            (mask.X ? AxisFlags.X : 0) | (mask.Y ? AxisFlags.Y : 0) | (mask.Z ? AxisFlags.Z : 0);

        private static UpMode Up(AimUpMode mode)
        {
            switch (mode)
            {
                case AimUpMode.TowardObject: return UpMode.TowardNode;
                case AimUpMode.ObjectRotation: return UpMode.NodeRotation;
                case AimUpMode.Vector: return UpMode.Vector;
                case AimUpMode.None: return UpMode.None;
                default: return UpMode.WorldY;
            }
        }
    }
}
