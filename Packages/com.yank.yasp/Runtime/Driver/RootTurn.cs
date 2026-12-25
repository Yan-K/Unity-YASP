using Unity.Mathematics;

namespace YanK.Yasp
{
    // Finds out how something turns the first bone of a chain, see MovedRoot. The bone is shown with its swing, so a new rotation in the scene can
    // mean two things. Either it was set, like with transform.rotation = ..., and is where the bone rests now. Or it was added to the one that was
    // shown, like Transform.Rotate and a Rigidbody do, and the swing is still in there. If that counted as set, the bone would turn too slowly, or
    // too fast if it hangs down, as the swing of every frame would be added up.
    //
    // Nothing in a single frame tells which one it is. But something that turns for a while mostly does so steadily, and taken the wrong way, the
    // swing makes it look unsteady. So it counts as set, until adding has been clearly steadier. Then it goes where it would be if it had counted
    // as added since it started to turn.
    internal struct RootTurn
    {
        // How much steadier the other way has to be. In squares.
        private const float kClearly = 0.25f;

        // What is left of an unsteady frame in the next one.
        private const float kMemory = 0.96f;

        // Without any turning for this long, in seconds, the next turn is a new one. Longer than a step of the physics.
        private const float kPause = 0.1f;

        // One way to understand the rotations: how fast it turned in the last frame, and how unsteady that was lately.
        private struct Way
        {
            private float3 _speed;
            public float Unsteadiness { get; private set; }

            public void Add(quaternion turn, float deltaTime, bool isFirst)
            {
                float4 value = turn.value.w < 0f ? -turn.value : turn.value;
                float length = math.length(value.xyz);
                float3 speed = length > 0f ? 2f * math.atan2(length, value.w) / (length * deltaTime) * value.xyz : float3.zero;
                if (!isFirst) Unsteadiness = kMemory * Unsteadiness + math.lengthsq(speed - _speed);
                _speed = speed;
            }
        }

        private Way _set;

        // Added in the space of the bone, or of its parent. These only differ in the axis, but the swing turns that too.
        private Way _added;
        private Way _addedAbove;

        // Where the bone would rest with those two.
        private quaternion _rest;
        private quaternion _restAbove;

        private quaternion _shown;
        private float _pause;
        private int _frames;
        private byte _adds;

        // In every frame where nothing has turned it.
        public void Wait(float deltaTime)
        {
            _pause += deltaTime;
            if (_pause > kPause) _frames = 0;
        }

        // Shown: what is in the scene. Written: what the simulation has put there, or NaN. Rest: where the bone rested before that. Returns where
        // it rests now.
        public quaternion Take(quaternion shown, quaternion written, quaternion rest, float deltaTime)
        {
            if (math.any(math.isnan(written.value))) return shown;
            if (_frames == 0) this = new RootTurn { _rest = rest, _restAbove = rest };
            quaternion added = math.mul(math.conjugate(written), shown);
            quaternion addedAbove = math.mul(shown, math.conjugate(written));
            _rest = math.normalize(math.mul(_rest, added));
            _restAbove = math.normalize(math.mul(addedAbove, _restAbove));
            if (deltaTime > 0f)
            {
                _added.Add(added, deltaTime, _frames == 0);
                _addedAbove.Add(addedAbove, deltaTime, _frames == 0);
                if (_frames > 0) _set.Add(math.mul(math.conjugate(_shown), shown), deltaTime, _frames == 1);
                _frames++;
            }
            _shown = shown;
            _pause = 0f;
            float unsteadiness = math.min(_added.Unsteadiness, _addedAbove.Unsteadiness);
            if (_adds == 0 && unsteadiness < kClearly * _set.Unsteadiness) _adds = 1;
            else if (_adds != 0 && _set.Unsteadiness < kClearly * unsteadiness) _adds = 0;
            if (_adds == 0) return shown;
            return _added.Unsteadiness <= _addedAbove.Unsteadiness ? _rest : _restAbove;
        }
    }
}
