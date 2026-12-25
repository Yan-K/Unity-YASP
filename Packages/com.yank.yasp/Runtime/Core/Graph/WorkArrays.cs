using System;
using System.Buffers;
using System.Collections.Generic;

namespace YanK.Yasp.Core
{
    // Arrays that are only needed while something is being built. They go back to the shared pool together, so building again
    // and again leaves almost nothing for the garbage collector.
    internal sealed class WorkArrays : IDisposable
    {
        private readonly List<int[]> _rented = new List<int[]>();

        // Can be longer than asked for. Only the part that was asked for is filled.
        public int[] Rent(int length, int fill)
        {
            int[] array = ArrayPool<int>.Shared.Rent(length);
            _rented.Add(array);
            for (int i = 0; i < length; i++) array[i] = fill;
            return array;
        }

        public void Dispose()
        {
            foreach (int[] array in _rented) ArrayPool<int>.Shared.Return(array);
            _rented.Clear();
        }
    }
}
