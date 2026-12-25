using System;
using UnityEngine;

namespace YanK.Yasp
{
    /// <summary>
    /// Saved settings for chains, without Radius: the bones of another character have another thickness. A chain gets a copy with
    /// <see cref="ApplyTo(YaspChain)"/>, so changing the preset later doesn't change the chain. A preset of another version of YASP
    /// works too: settings that this version doesn't know are left out, and those that the preset lacks have their defaults.
    /// </summary>
    [CreateAssetMenu(menuName = "YASP/Chain Preset", fileName = "Chain Preset")]
    public sealed class YaspPreset : ScriptableObject
    {
        [SerializeField] private PresetSettings settings = PresetSettings.From(ChainSettings.Default);

        /// <summary>A copy of the settings with everything from this preset, and the Radius that they have.</summary>
        public ChainSettings ApplyTo(in ChainSettings settings) => this.settings.ApplyTo(settings);

        /// <summary>Gives the chain everything from this preset. Its Radius stays as it is.</summary>
        public void ApplyTo(YaspChain chain)
        {
            if (chain == null) throw new ArgumentNullException(nameof(chain));
            chain.Apply(ApplyTo(chain.Capture()));
        }

        /// <summary>Saves a copy of the settings, without Radius.</summary>
        public void CopyFrom(in ChainSettings settings) => this.settings = PresetSettings.From(settings);

        // Brings the values into range.
        private void OnValidate() => settings = PresetSettings.From(settings.ApplyTo(ChainSettings.Default));
    }
}
