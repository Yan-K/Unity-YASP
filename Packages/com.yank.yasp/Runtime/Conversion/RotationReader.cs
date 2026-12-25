using System;
using System.Runtime.InteropServices;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Turns angles that are read in every frame into a rotation, but only when they have changed. It takes longer than everything else
    // that is read.
    internal struct RotationReader
    {
        private Vector3 _degrees;
        private quaternion _rotation;
        private bool _hasRead;

        public quaternion Read(Vector3 degrees)
        {
            // Not with ==, as that also calls angles equal that are only close.
            if (_hasRead && degrees.Equals(_degrees)) return _rotation;
            _hasRead = true;
            _degrees = degrees;
            _rotation = ToRotation(degrees);
            return _rotation;
        }

        public static quaternion ToRotation(Vector3 degrees) => ConstraintMath.FromEuler(math.radians((float3)SettingRange.Limit(degrees)));
    }

    // What was written last into a simulation of something that is read in every frame, so that it is only written when it changes.
    internal struct LastWritten<T> where T : unmanaged
    {
        private T _value;
        private bool _hasValue;

        // Whether it isn't the same to the last bit. Then it is remembered. Padding counts too, so this can say so where nothing has
        // changed, but never the other way round.
        public bool Changes(T value)
        {
            if (_hasValue && Bytes(ref value).SequenceEqual(Bytes(ref _value))) return false;
            _value = value;
            _hasValue = true;
            return true;
        }

        private static ReadOnlySpan<byte> Bytes(ref T value) => MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref value, 1));
    }
}
