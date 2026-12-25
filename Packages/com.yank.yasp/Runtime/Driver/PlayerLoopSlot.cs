using System;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace YanK.Yasp
{
    // Puts the simulation into Unity's player loop and takes it out again. Systems are found by type, as their places are
    // different in every Unity version.
    internal static class PlayerLoopSlot
    {
        // The name that the Profiler shows.
        private struct YaspUpdate
        {
        }

        // Never leaves more than one, whatever was there before.
        public static void Put(SimulationTiming timing, PlayerLoopSystem.UpdateFunction update)
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            Remove(ref loop);
            var system = new PlayerLoopSystem { type = typeof(YaspUpdate), updateDelegate = update };
            if (!InsertNextTo(ref loop, typeof(PreLateUpdate.ScriptRunBehaviourLateUpdate), timing == SimulationTiming.AfterLateUpdate, system))
            {
                // Someone took LateUpdate out. This is still after the Animator and before rendering.
                InsertFirst(ref loop, typeof(PostLateUpdate), system);
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        public static void Remove()
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            if (Remove(ref loop)) PlayerLoop.SetPlayerLoop(loop);
        }

        private static bool Remove(ref PlayerLoopSystem system)
        {
            PlayerLoopSystem[] list = system.subSystemList;
            if (list == null) return false;
            bool removed = false;
            for (int i = 0; i < list.Length; i++) removed |= Remove(ref list[i]);
            PlayerLoopSystem[] others = Array.FindAll(list, entry => entry.type != typeof(YaspUpdate));
            if (others.Length == list.Length) return removed;
            system.subSystemList = others;
            return true;
        }

        private static bool InsertNextTo(ref PlayerLoopSystem system, Type neighbour, bool after, in PlayerLoopSystem added)
        {
            PlayerLoopSystem[] list = system.subSystemList;
            if (list == null) return false;
            int place = Array.FindIndex(list, entry => entry.type == neighbour);
            if (place >= 0)
            {
                system.subSystemList = Insert(list, after ? place + 1 : place, added);
                return true;
            }
            for (int i = 0; i < list.Length; i++)
                if (InsertNextTo(ref list[i], neighbour, after, added)) return true;
            return false;
        }

        // At the very end if even the phase is missing.
        private static void InsertFirst(ref PlayerLoopSystem loop, Type phase, in PlayerLoopSystem added)
        {
            PlayerLoopSystem[] phases = loop.subSystemList ?? Array.Empty<PlayerLoopSystem>();
            int place = Array.FindIndex(phases, entry => entry.type == phase);
            if (place >= 0) phases[place].subSystemList = Insert(phases[place].subSystemList ?? Array.Empty<PlayerLoopSystem>(), 0, added);
            else loop.subSystemList = Insert(phases, phases.Length, added);
        }

        private static PlayerLoopSystem[] Insert(PlayerLoopSystem[] list, int place, in PlayerLoopSystem added)
        {
            var result = new PlayerLoopSystem[list.Length + 1];
            Array.Copy(list, result, place);
            result[place] = added;
            Array.Copy(list, place, result, place + 1, list.Length - place);
            return result;
        }
    }
}
