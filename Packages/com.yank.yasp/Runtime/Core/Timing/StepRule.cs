using System;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // How the time of a frame is divided into simulation steps. Solvers only see the steps, so other numbers need no change there.
    public readonly struct StepRule
    {
        private readonly float _step;
        private readonly int _maxSteps;

        private StepRule(float step, int maxSteps)
        {
            if (!(step > 0f && step < float.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(step));
            if (maxSteps < 1) throw new ArgumentOutOfRangeException(nameof(maxSteps));
            _step = step;
            _maxSteps = maxSteps;
        }

        // Measured: spec time.md, T1 and T4. Nothing else picks a step length, as the numbers in the spec are for steps of this one.
        // The default of YaspSettings has to be the same number of steps.
        public static StepRule Default => Fixed(1.0 / 60.0, 6);

        // Steps that all have the same length in seconds. A frame never takes more than maxSteps, and the time that is left over is
        // dropped. Otherwise one slow frame would give the next one more work, which makes that one slow as well.
        public static StepRule Fixed(double step, int maxSteps) => new StepRule((float)step, maxSteps);

        public StepRule WithMaxSteps(int maxSteps) => new StepRule(_step, maxSteps);

        // The length of a step in seconds.
        internal float StepSeconds => _step;

        // How long a movement takes as the chains see it. They never see less than a step, and nothing of a frame after its last step.
        public float MovementTime(float deltaTime) => math.clamp(deltaTime, _step, _maxSteps * _step);

        // Remainder is the one of ChainClock. No time passes when deltaTime is zero, negative or NaN.
        //
        // These are floats in exactly this order on purpose (time.md, T2). When frames add up to whole steps, the rounding decides
        // which frame gets the last one, and doubles get that wrong at 45, 72, 90 and 144 fps. The casts make sure that nothing is
        // calculated with more digits, which C# is allowed to do.
        internal FrameSteps Divide(ref float remainder, float deltaTime)
        {
            if (!(deltaTime > 0f)) return default;
            float waiting = (float)(remainder * _step);
            float reached = (float)((float)(waiting + deltaTime) / _step);

            // time.md, T4. The last step of a frame that is too long gets the input of the frame, and no remainder is left.
            if (reached > _maxSteps) reached = _maxSteps;

            var count = (int)reached;
            remainder = reached - count;
            return new FrameSteps(count, reached);
        }
    }

    // The steps of one frame.
    internal readonly struct FrameSteps
    {
        public readonly int Count;

        // The length of the frame in steps, together with what was left of the last one.
        private readonly float _reached;

        public FrameSteps(int count, float reached)
        {
            Count = count;
            _reached = reached;
        }

        // Where a step ends between two inputs: 0 is the older one, 1 is the one of this frame. The first step is 1.
        public float EndOf(int step) => math.min(1f, step / _reached);
    }
}
