using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    // Finds the old blocks that a new one has to carry on from. Without this, every new block would have to ask every old one, and all of them
    // are new when many characters change in the same frame.
    internal sealed class BlockHistory
    {
        // The last block that had an object, and the entry of the one before that, or -1.
        private struct Entry
        {
            public int Block;
            public int Before;
        }

        private readonly IReadOnlyList<LiveBlock> _blocks;
        private readonly Dictionary<Object, int> _entryOf = new Dictionary<Object, int>();
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Object> _objects = new List<Object>();
        private readonly bool[] _shares;

        public BlockHistory(IReadOnlyList<LiveBlock> blocks)
        {
            _blocks = blocks;
            _shares = new bool[blocks.Count];
            for (int i = 0; i < blocks.Count; i++)
            {
                _objects.Clear();
                blocks[i].ListObjects(_objects);
                foreach (Object obj in _objects)
                {
                    if (!_entryOf.TryGetValue(obj, out int before)) before = -1;
                    else if (_entries[before].Block == i) continue;
                    _entryOf[obj] = _entries.Count;
                    _entries.Add(new Entry { Block = i, Before = before });
                }
            }
        }

        // Those that share any object with it, in their order: a bone can go from a chain of one character to a chain of another, without
        // anything else that both have.
        public List<LiveBlock> FindFor(LiveBlock block)
        {
            System.Array.Clear(_shares, 0, _shares.Length);
            _objects.Clear();
            block.ListObjects(_objects);
            foreach (Object obj in _objects)
            {
                if (!_entryOf.TryGetValue(obj, out int entry)) continue;
                for (; entry >= 0; entry = _entries[entry].Before) _shares[_entries[entry].Block] = true;
            }
            var found = new List<LiveBlock>();
            for (int i = 0; i < _shares.Length; i++)
                if (_shares[i]) found.Add(_blocks[i]);
            return found;
        }
    }
}
