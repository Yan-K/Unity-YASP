using System;
using UnityEngine;

namespace YanK.Yasp
{
    // Runs the simulation once a frame at the chosen time.
    //
    // Other packages change the player loop too. They can throw this out, or bring back an old copy that has it in another place.
    // Both are noticed, and it is right again from the next frame on.
    internal sealed class LoopRunner
    {
        private readonly Func<SimulationTiming> _timing;
        private readonly Action _run;
        private bool _started;

        // Where it is now. Manual: not in the loop.
        private SimulationTiming _place = SimulationTiming.Manual;
        private int _placedIn;
        private int _ranIn = -1;
        private bool _warned;

        public LoopRunner(Func<SimulationTiming> timing, Action run)
        {
            _timing = timing;
            _run = run;
        }

        public void Start()
        {
            if (_started) return;
            _started = true;
            Application.onBeforeRender += Check;
            Place();
        }

        public void Stop()
        {
            if (!_started) return;
            _started = false;
            Application.onBeforeRender -= Check;
            PlayerLoopSlot.Remove();
            _place = SimulationTiming.Manual;
        }

        private void Place()
        {
            _place = _timing();
            _placedIn = Time.frameCount;
            if (_place == SimulationTiming.Manual) PlayerLoopSlot.Remove();
            else if (_place == SimulationTiming.BeforeLateUpdate) PlayerLoopSlot.Put(_place, RunBeforeLateUpdate);
            else PlayerLoopSlot.Put(_place, RunAfterLateUpdate);
        }

        private void RunBeforeLateUpdate() => Run(SimulationTiming.BeforeLateUpdate);

        private void RunAfterLateUpdate() => Run(SimulationTiming.AfterLateUpdate);

        private void Run(SimulationTiming place)
        {
            if (!_started)
            {
                PlayerLoopSlot.Remove();
                return;
            }
            if (place != _place || Time.frameCount == _ranIn)
            {
                Place();
                return;
            }

            _ranIn = Time.frameCount;
            if (_timing() != SimulationTiming.Manual) _run();
        }

        // Just before rendering, or between two frames. Nothing happens if it ran in the last frame.
        internal void Check()
        {
            if (!_started) return;
            if (_timing() != _place)
            {
                Place();
                return;
            }

            // A change of the loop only counts from the next frame on.
            if (_place == SimulationTiming.Manual || _ranIn == Time.frameCount || _placedIn == Time.frameCount) return;
            if (!_warned) Debug.LogWarning("YASP was skipped for a frame because something else replaced the player loop. It was added again.");
            _warned = true;
            Place();
        }
    }
}
