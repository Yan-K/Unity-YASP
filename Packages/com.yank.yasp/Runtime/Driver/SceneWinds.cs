using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Adds up all YASP Winds at one place. Their directions add up with their strengths, the rest is in the middle of them, weighted by
    // their strengths there.
    //
    // Read takes what it needs of each wind once in a frame, and adds up those that blow everywhere. After that, At only works out the
    // distances to the others for each chain.
    internal sealed class SceneWinds
    {
        private struct Blowing
        {
            public Vector3 Center;
            public Vector3 Direction;
            public float Strength;
            public float Range;
            public float Turbulence;
            public float GustSpeed;
        }

        // What the winds so far add up to.
        private struct Sum
        {
            private float3 _direction;
            private float _strength;
            private float _turbulence;
            private float _gustSpeed;

            // Strength: where the chain is.
            public void Add(in Blowing wind, float strength)
            {
                if (!(strength > 0f)) return;
                _direction += strength * (float3)wind.Direction;
                _strength += strength;
                _turbulence += strength * wind.Turbulence;
                _gustSpeed += strength * wind.GustSpeed;
            }

            public readonly ChainWind Wind
            {
                get
                {
                    if (!(_strength > 0f) || !math.all(math.isfinite(_direction))) return default;
                    float length = math.length(_direction);
                    if (!(length > 0f)) return default;
                    return new ChainWind
                    {
                        Direction = _direction / length,
                        Strength = length,
                        Turbulence = _turbulence / _strength,
                        GustSpeed = _gustSpeed / _strength
                    };
                }
            }
        }

        // Those that are running and point somewhere, in the order of the list, from the first one that has a range on.
        private readonly List<Blowing> _blowing = new List<Blowing>();

        // Those before them. Adding numbers in another order would change the last bits, so those that come later aren't in here.
        private Sum _before;

        // Whether At depends on the point.
        public bool HasRange => _blowing.Count > 0;

        // At any point, if nothing has a range.
        public ChainWind Everywhere { get; private set; }

        public void Read(List<YaspWind> winds)
        {
            _blowing.Clear();
            _before = default;
            for (int i = 0; i < winds.Count; i++)
            {
                YaspWind wind = winds[i];
                if (wind == null || !wind.IsRunning) continue;
                Transform place = wind.transform;
                Vector3 direction = place.rotation * Vector3.forward;
                if (!float.IsFinite(direction.x) || !float.IsFinite(direction.y) || !float.IsFinite(direction.z)) continue;
                float range = wind.Range;
                var blowing = new Blowing
                {
                    Center = range > 0f ? place.position : default,
                    Direction = direction,
                    Strength = wind.Strength,
                    Range = range,
                    Turbulence = wind.Turbulence,
                    GustSpeed = wind.GustSpeed
                };
                if (HasRange || range > 0f) _blowing.Add(blowing);
                else _before.Add(blowing, blowing.Strength);
            }
            Everywhere = _before.Wind;
        }

        public ChainWind At(Vector3 point)
        {
            Sum sum = _before;
            for (int i = 0; i < _blowing.Count; i++)
            {
                Blowing wind = _blowing[i];
                sum.Add(wind, YaspWind.StrengthAt(wind.Strength, wind.Range, wind.Center, point));
            }
            return sum.Wind;
        }
    }
}
