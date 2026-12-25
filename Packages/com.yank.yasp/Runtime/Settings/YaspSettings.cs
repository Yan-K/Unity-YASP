using System;
using UnityEngine;
using UnityEngine.Animations;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>When the simulation runs in a frame.</summary>
    public enum SimulationTiming
    {
        // Saved as numbers, so those never change.

        /// <summary>After the Animator and every LateUpdate, so also after scripts that move the body there.</summary>
        AfterLateUpdate = 0,

        /// <summary>
        /// After the Animator but before every LateUpdate. For projects where scripts read simulated bones in LateUpdate, and none
        /// move the body there.
        /// </summary>
        BeforeLateUpdate = 1,

        /// <summary>Only when a script calls <see cref="YaspSimulation.Simulate"/>.</summary>
        Manual = 2
    }

    /// <summary>The clock of the simulation.</summary>
    public enum SimulationClock
    {
        /// <summary>Slows down and stops with Time.timeScale.</summary>
        Scaled = 0,

        /// <summary>Ignores Time.timeScale. Not for recording at a fixed frame rate.</summary>
        Unscaled = 1
    }

    /// <summary>Settings for the whole project.</summary>
    public sealed class YaspSettings : ScriptableObject, IVersionedData
    {
        private const int kDataVersion = 1;

        [SerializeField, HideInInspector, NotKeyable] private int dataVersion = kDataVersion;

        [SerializeField, Tooltip("When the simulation runs in a frame")]
        private SimulationTiming timing;

        [SerializeField, Tooltip("The time that bones move in")]
        private SimulationClock clock;

        [SerializeField, Min(1), Tooltip("At lower frame rates the bones move slower instead")]
        private int maxStepsPerFrame = 6;

        /// <summary>Whether a newer version of YASP saved these settings. They can't be changed then.</summary>
        public bool IsFromNewerVersion => dataVersion > kDataVersion;

        /// <summary>When the simulation runs in a frame.</summary>
        public SimulationTiming Timing
        {
            get => timing;
            set => Set(ref timing, value);
        }

        /// <summary>The clock of the simulation. Not used with <see cref="SimulationTiming.Manual"/>.</summary>
        public SimulationClock Clock
        {
            get => clock;
            set => Set(ref clock, value);
        }

        /// <summary>The most steps in one frame. At least 1. Time that doesn't fit is left out.</summary>
        public int MaxStepsPerFrame
        {
            get => maxStepsPerFrame;
            set => Set(ref maxStepsPerFrame, Mathf.Max(value, 1));
        }

        // Limited again, because a build loads whatever was saved.
        internal StepRule StepRule => StepRule.Default.WithMaxSteps(Mathf.Max(maxStepsPerFrame, 1));

        int IVersionedData.DataVersion
        {
            get => dataVersion;
            set => dataVersion = value;
        }

        int IVersionedData.CurrentDataVersion => kDataVersion;

        private void OnValidate()
        {
            if (IsFromNewerVersion) return;
            maxStepsPerFrame = Mathf.Max(maxStepsPerFrame, 1);
        }

        private void Set<T>(ref T field, T value)
        {
            if (IsFromNewerVersion)
                throw new InvalidOperationException("The YASP settings were saved by a newer version of YASP, so they can't be changed.");
            field = value;
        }
    }
}
