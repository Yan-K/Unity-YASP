using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    // Animations can't write to the items of a list, only to fields. So the first sources are fields, and only the rest is a list.
    // The sources are the first "count" fields, followed by the list.
    [Serializable]
    internal struct ConstraintSources
    {
        public const int FieldCount = 16;

        [SerializeField, NotKeyable] private int count;
        [SerializeField] private ConstraintSource item0;
        [SerializeField] private ConstraintSource item1;
        [SerializeField] private ConstraintSource item2;
        [SerializeField] private ConstraintSource item3;
        [SerializeField] private ConstraintSource item4;
        [SerializeField] private ConstraintSource item5;
        [SerializeField] private ConstraintSource item6;
        [SerializeField] private ConstraintSource item7;
        [SerializeField] private ConstraintSource item8;
        [SerializeField] private ConstraintSource item9;
        [SerializeField] private ConstraintSource item10;
        [SerializeField] private ConstraintSource item11;
        [SerializeField] private ConstraintSource item12;
        [SerializeField] private ConstraintSource item13;
        [SerializeField] private ConstraintSource item14;
        [SerializeField] private ConstraintSource item15;
        [SerializeField] private List<ConstraintSource> more;

        public readonly int Count => UsedFields + (more?.Count ?? 0);

        // Damaged data can have any number.
        private readonly int UsedFields => Mathf.Clamp(count, 0, FieldCount);

        // These are static because a struct can't hand out references to its own fields.
        public static ConstraintSource Get(ref ConstraintSources sources, int index)
        {
            sources.CheckIndex(index);
            int fields = sources.UsedFields;
            return index < fields ? Field(ref sources, index) : sources.more[index - fields];
        }

        // Without copying the one in a field.
        public static bool IsSame(ref ConstraintSources sources, int index, in ConstraintSource source)
        {
            sources.CheckIndex(index);
            int fields = sources.UsedFields;
            return index < fields ? Field(ref sources, index).IsSame(source) : sources.more[index - fields].IsSame(source);
        }

        public static void Set(ref ConstraintSources sources, int index, in ConstraintSource source)
        {
            sources.CheckIndex(index);
            int fields = sources.UsedFields;
            if (index < fields) Field(ref sources, index) = source;
            else sources.more[index - fields] = source;
        }

        // Fields that aren't used are cleared, so they don't keep anything in memory.
        public static void SetAll(ref ConstraintSources sources, List<ConstraintSource> all)
        {
            sources.count = Mathf.Min(all.Count, FieldCount);
            for (int i = 0; i < FieldCount; i++) Field(ref sources, i) = i < sources.count ? all[i] : default;
            sources.more = all.GetRange(sources.count, all.Count - sources.count);
        }

        public static void LimitValues(ref ConstraintSources sources)
        {
            sources.count = sources.UsedFields;
            for (int i = 0; i < sources.Count; i++)
            {
                ConstraintSource source = Get(ref sources, i);
                source.LimitValues();
                Set(ref sources, i, source);
            }
        }

        private readonly void CheckIndex(int index)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
        }

        private static ref ConstraintSource Field(ref ConstraintSources sources, int index)
        {
            switch (index)
            {
                case 0: return ref sources.item0;
                case 1: return ref sources.item1;
                case 2: return ref sources.item2;
                case 3: return ref sources.item3;
                case 4: return ref sources.item4;
                case 5: return ref sources.item5;
                case 6: return ref sources.item6;
                case 7: return ref sources.item7;
                case 8: return ref sources.item8;
                case 9: return ref sources.item9;
                case 10: return ref sources.item10;
                case 11: return ref sources.item11;
                case 12: return ref sources.item12;
                case 13: return ref sources.item13;
                case 14: return ref sources.item14;
                default: return ref sources.item15;
            }
        }
    }
}
