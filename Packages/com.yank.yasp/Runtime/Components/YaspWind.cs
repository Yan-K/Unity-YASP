using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>
    /// Blows along the Z axis of its object, and takes the bones of every chain along a part of the way: see <see cref="YaspChain.Wind"/>.
    /// Winds add up. Without any of them chains don't feel wind. The WindZone of Unity doesn't count.
    /// </summary>
    /// <remarks>
    /// Where the root of a chain is counts for <see cref="Range"/>. Gusts are the same every time for the same time and place, so
    /// two characters next to each other get them one after the other.
    /// </remarks>
    [AddComponentMenu("YASP/YASP Wind"), NoAutoStaticsCleanup]
    public sealed class YaspWind : MonoBehaviour, IVersionedData
    {
        private const int kDataVersion = 1;

        [SerializeField, HideInInspector, NotKeyable] private int dataVersion = kDataVersion;

        [SerializeField, Range(0f, 1f), Tooltip("How far the wind takes the bones toward where it blows, as a part of the whole way")]
        private float strength = 0.3f;

        [SerializeField, Range(0f, 1f), Tooltip("How much of the strength comes and goes in gusts, which also turn the wind a little")]
        private float turbulence = 0.5f;

        [SerializeField, Min(0f), Tooltip("About how many gusts go by in a second")]
        private float gustSpeed = 1f;

        [SerializeField, Min(0f), Tooltip("Radius around this object, in meters. It gets weaker toward the edge. 0: the whole scene")]
        private float range;

        // Counts up whenever any of them is added or changed in the editor, so that a preview can look for new ones.
        internal static int Edits { get; private set; }

        private List<YaspWind> _list;

        /// <summary>Whether a newer version of YASP saved this component. It does nothing then, and can't be changed.</summary>
        public bool IsFromNewerVersion => dataVersion > kDataVersion;

        /// <summary>How far the wind takes the bones toward where it blows, from 0 to 1. Like gravity this is a part of the way, not a force.</summary>
        public float Strength
        {
            get => strength;
            set => Set(ref strength, SettingRange.Limit(value, 0f, 1f));
        }

        /// <summary>From 0 to 1: how much of <see cref="Strength"/> comes and goes in gusts, which also turn the wind a little.</summary>
        public float Turbulence
        {
            get => turbulence;
            set => Set(ref turbulence, SettingRange.Limit(value, 0f, 1f));
        }

        /// <summary>About how many gusts go by in a second. 0: they stay where they are.</summary>
        public float GustSpeed
        {
            get => gustSpeed;
            set => Set(ref gustSpeed, SettingRange.Limit(value, 0f));
        }

        /// <summary>
        /// The radius of a sphere around this object, in meters in the world, where the wind blows. It has its whole strength in the middle
        /// and none at the edge. 0: everywhere in the scene.
        /// </summary>
        public float Range
        {
            get => range;
            set => Set(ref range, SettingRange.Limit(value, 0f));
        }

        // Whether it blows at all now.
        internal bool IsRunning => enabled && gameObject.activeInHierarchy && !IsFromNewerVersion;

        int IVersionedData.DataVersion
        {
            get => dataVersion;
            set => dataVersion = value;
        }

        int IVersionedData.CurrentDataVersion => kDataVersion;

        // How much a wind takes a point along, 0 to 1, with the strength in it. Center: where the wind is. Only needed with a range.
        internal static float StrengthAt(float strength, float range, Vector3 center, Vector3 point)
        {
            if (!(range > 0f)) return strength;
            float distance = Vector3.Distance(point, center);
            return distance < range ? strength * (1f - distance / range) : 0f;
        }

        private void OnEnable()
        {
            _list = (YaspSimulation.StartDriver() as SimulationDriver)?.Winds;
            _list?.Add(this);
        }

        private void OnDisable()
        {
            _list?.Remove(this);
            _list = null;
        }

        private void Set(ref float field, float value)
        {
            if (IsFromNewerVersion) throw new InvalidOperationException($"{name} was saved by a newer version of YASP, so it can't be changed.");
            field = value;
        }

        private void OnValidate()
        {
            Edits++;
            if (IsFromNewerVersion) return;
            strength = SettingRange.Limit(strength, 0f, 1f);
            turbulence = SettingRange.Limit(turbulence, 0f, 1f);
            gustSpeed = SettingRange.Limit(gustSpeed, 0f);
            range = SettingRange.Limit(range, 0f);
        }
    }
}
