using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace YanK.Yasp
{
    /// <summary>The simulation of all YASP components in the scene.</summary>
    [NoAutoStaticsCleanup]
    public static class YaspSimulation
    {
        // The only static state. Clear resets it.
        private static ISimulationDriver s_driver;

        // Null while nothing has needed one yet.
        internal static ISimulationDriver Driver => s_driver;

        /// <summary>
        /// Called every time right before the simulation looks at the scene, in the same frame. Everything that is done here still counts in
        /// this one: moved bones, changed settings, components that are switched on or off. <see cref="YaspChain.BonesAreAnimated"/> has to be
        /// on for bones that are moved here. An exception in one of them goes to the Console, and the others and the simulation still run.
        /// </summary>
        public static event Action BeforeSimulate
        {
            add => StartDriver().BeforeSimulate += value;
            remove
            {
                if (s_driver != null) s_driver.BeforeSimulate -= value;
            }
        }

        /// <summary>
        /// Called every time after the bones have been written, in the same frame. Scripts that follow a simulated bone should
        /// read it here: in LateUpdate it still has its pose from before the simulation. An exception in one of them goes to the Console, and
        /// the others are still called.
        /// </summary>
        public static event Action AfterSimulate
        {
            add => StartDriver().AfterSimulate += value;
            remove
            {
                if (s_driver != null) s_driver.AfterSimulate -= value;
            }
        }

        /// <summary>Simulates now. Only for projects whose timing is set to <see cref="SimulationTiming.Manual"/>.</summary>
        /// <param name="deltaTime">Seconds since the last call.</param>
        public static void Simulate(float deltaTime)
        {
            if (!(deltaTime >= 0f && deltaTime < float.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(deltaTime));
            StartDriver().Simulate(deltaTime);
        }

        /// <summary>
        /// Holds the joint of a chain that is closest to a point, from the next simulation on: the one at the end of the bone whose surface is
        /// closest. All chains in the scene that <see cref="YaspChain.CanBeGrabbed"/> count, also those of other characters. The joint stays
        /// where it is until <see cref="ChainGrab.MoveTo"/>.
        /// </summary>
        /// <param name="position">In world space.</param>
        /// <param name="distance">How far from the point the surface of the bone can be, in meters.</param>
        /// <param name="grab">Null if this returns false.</param>
        /// <returns>
        /// False if no bone is close enough. Also before the first simulation and outside of Play Mode. A chain that has just been switched on
        /// again is left out until it has run.
        /// </returns>
        /// <exception cref="ArgumentException">The position has NaN or infinity.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The distance is negative or NaN.</exception>
        public static bool TryGrab(Vector3 position, float distance, out ChainGrab grab)
        {
            if (!IsFinite(position)) throw new ArgumentException("The position has NaN or infinity.", nameof(position));
            return TryGrab(position, Vector3.zero, distance, out grab);
        }

        /// <summary>
        /// The same for the bone that is closest to a ray, for example from a camera through the mouse. Where the ray goes through several
        /// bones, the first one counts.
        /// </summary>
        /// <param name="distance">How far from the ray the surface of the bone can be, in meters.</param>
        public static bool TryGrab(Ray ray, float distance, out ChainGrab grab)
        {
            if (!IsFinite(ray.origin) || !IsFinite(ray.direction) || ray.direction == Vector3.zero)
                throw new ArgumentException("The ray has NaN, infinity or no direction.", nameof(ray));
            return TryGrab(ray.origin, ray.direction, distance, out grab);
        }

        /// <summary>
        /// <see cref="YaspChain.Settle"/> for every chain in the scene: before the next frame is shown, they move this long where they are.
        /// Chains that have never been switched on don't count. Only in Play Mode.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The seconds are negative, NaN or infinity.</exception>
        public static void Settle(float seconds) => SettleBelow(null, seconds);

        /// <summary>
        /// The same for the chains of one character: those whose root is the object or below it. Also if the character has never been switched on.
        /// </summary>
        /// <exception cref="ArgumentNullException">There is no character.</exception>
        public static void Settle(Transform character, float seconds)
        {
            if (character == null) throw new ArgumentNullException(nameof(character));
            SettleBelow(character, seconds);
        }

        /// <summary>
        /// Sets <see cref="YaspChain.MovementBase"/> of every chain of a character at once: those on the object or below it, and those
        /// whose root is there. Null: none. Also works outside of Play Mode.
        /// </summary>
        /// <param name="character">The object at the top of the character.</param>
        /// <param name="movementBase">A car, an elevator or anything else that the character rides on.</param>
        /// <exception cref="ArgumentNullException">There is no character.</exception>
        public static void SetMovementBase(Transform character, Transform movementBase)
        {
            if (character == null) throw new ArgumentNullException(nameof(character));
            var chains = new List<YaspChain>(character.GetComponentsInChildren<YaspChain>(true));
            if (s_driver is SimulationDriver driver) driver.FindChains(character, chains);
            foreach (YaspChain chain in chains) chain.MovementBase = movementBase;
        }

        private static void SettleBelow(Transform below, float seconds)
        {
            if (!(seconds >= 0f && seconds < float.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!Application.isPlaying) return;
            var chains = new List<YaspChain>();
            if (s_driver is SimulationDriver driver) driver.FindChains(below, chains);

            // The driver doesn't know those that have never been switched on. The rest are found twice, and the longest time counts.
            if (!(below is null))
                foreach (YaspChain chain in below.GetComponentsInChildren<YaspChain>(true))
                    if (chain.Subject != null && chain.Subject.IsChildOf(below)) chains.Add(chain);
            foreach (YaspChain chain in chains) chain.Settle(seconds);
        }

        private static bool TryGrab(Vector3 origin, Vector3 direction, float distance, out ChainGrab grab)
        {
            if (!(distance >= 0f)) throw new ArgumentOutOfRangeException(nameof(distance));
            grab = null;
            return s_driver is SimulationDriver driver && driver.Hands.TryGrab(origin, direction, distance, 0f, null, out grab, out _);
        }

        private static bool IsFinite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

        // Also works after scripts were recompiled during play, when static state is gone but components are enabled again.
        internal static ISimulationDriver StartDriver() => s_driver ??= new SimulationDriver();

        internal static void ReplaceDriver(ISimulationDriver driver)
        {
            s_driver?.Dispose();
            s_driver = driver;
        }

        // Static state survives from the last time in Play Mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Clear() => ReplaceDriver(null);
    }
}
