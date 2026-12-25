using System;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // The wind that one chain is in, from the next frame on. Whoever runs the block works it out, for example from all winds around the
    // character. See SimBlock.SetWind, and JointSettings.Wind for how much of it each bone feels.
    public struct ChainWind
    {
        // Where it blows to, in the world. Only the direction counts.
        public float3 Direction;

        // How far it takes the bones toward Direction, 0 to 1. Like gravity this is a part of the way and not a force, so the bones never go
        // further than along the wind, whatever Return is. More than 1 is the same as 1.
        public float Strength;

        // 0 to 1: how much of Strength comes and goes in gusts, which also turn it a little.
        public float Turbulence;

        // About how many gusts go by in a second. 0: they stay where they are.
        public float GustSpeed;

        internal readonly bool IsValid => math.all(math.isfinite(Direction)) && math.isfinite(Strength) && math.isfinite(Turbulence) && math.isfinite(GustSpeed);
    }

    // The wind of a chain in one step. Default: none.
    internal readonly struct StepWind
    {
        // ChainClock.WindTime goes round after this. The gusts are the same again there, so nothing jumps.
        public const float kPeriod = 256f;

        // In meters: about how far apart gusts are. They move along with the wind, so neighbours get the same gust one after the other.
        private const float kGustLength = 3f;

        // How much turbulence can turn the wind, as a part of its direction.
        private const float kWobble = 0.3f;

        // How much faster the direction changes than the strength. A whole number, or it would jump where WindTime goes round.
        private const float kFlutter = 3f;

        public readonly float Strength;
        private readonly float3 _direction;
        private readonly float3 _side;
        private readonly float3 _up;
        private readonly float _turbulence;
        private readonly float _time;
        private readonly float3 _origin;

        // Time: ChainClock.WindTime in this step. Origin: the one of the block, as the gusts are where they are in the world.
        public StepWind(in ChainWind wind, float time, float3 origin)
        {
            this = default;
            float3 direction = math.normalizesafe(wind.Direction);
            if (!(wind.Strength > 0f) || math.all(direction == 0f)) return;
            Strength = math.min(wind.Strength, 1f);
            _direction = direction;
            _side = math.normalizesafe(math.cross(direction, math.up()), math.normalize(math.cross(direction, math.right())));
            _up = math.cross(_side, direction);
            _turbulence = math.saturate(wind.Turbulence);
            _time = time;
            _origin = origin;
        }

        public bool Blows => Strength > 0f;

        public static float Wrap(float time) => time - kPeriod * math.floor(time / kPeriod);

        // Turns where a bone is pulled to toward the wind. Place: where the bone starts, relative to the origin of the block. Share:
        // JointSettings.Wind. The part of the angle between them that is left is like the one of gravity: the bones get there whatever Return is.
        public float3 Blow(float3 aim, float3 place, float share)
        {
            float strength = Strength * math.saturate(share);
            if (!(strength > 0f)) return aim;
            float3 direction = _direction;
            if (_turbulence > 0f)
            {
                float3 world = _origin + place;
                float x = _time - math.dot(world, _direction) / kGustLength;
                float y = math.dot(world, _side) / kGustLength;
                strength *= 1f - _turbulence * (1f - Noise(x, y));
                float2 wobble = 2f * new float2(Noise(kFlutter * x + 17.31f, kFlutter * y + 41.93f), Noise(kFlutter * x + 63.17f, kFlutter * y + 7.71f)) - 1f;
                direction = math.normalize(direction + _turbulence * kWobble * (wobble.x * _side + wobble.y * _up));
            }
            quaternion turn = BoneRules.Turn(aim, direction);
            return math.rotate(math.slerp(quaternion.identity, turn, strength), aim);
        }

        // Smooth, 0 to 1, and the same again after kPeriod in x and y. Always the same for the same numbers: nothing random.
        internal static float Noise(float x, float y)
        {
            float2 cell = math.floor(new float2(x, y));
            float2 t = new float2(x, y) - cell;
            t = t * t * (3f - 2f * t);
            int ix = (int)cell.x & 255, iy = (int)cell.y & 255;
            int jx = (ix + 1) & 255, jy = (iy + 1) & 255;
            float below = math.lerp(Hash(ix, iy), Hash(jx, iy), t.x);
            float above = math.lerp(Hash(ix, jy), Hash(jx, jy), t.x);
            return math.lerp(below, above, t.y);
        }

        private static float Hash(int x, int y)
        {
            uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u;
            h ^= h >> 15;
            h *= 0x2c1b3c6du;
            h ^= h >> 12;
            h *= 0x297a2d39u;
            h ^= h >> 15;
            return (h & 0xffffffu) * (1f / 0xffffff);
        }
    }

    public sealed partial class SimBlock
    {
        // From the next frame on, until it is set again. Default: no wind. Throws ArgumentException for NaN or infinity.
        public void SetWind(int chain, in ChainWind wind)
        {
            if (!wind.IsValid) throw new ArgumentException("The wind has NaN or infinity.");
            Complete();
            ChainRecord record = _data.Chains[chain];
            record.Wind = wind;
            _data.Chains[chain] = record;
        }

        public ChainWind GetWind(int chain) => _data.Chains[chain].Wind;
    }
}
