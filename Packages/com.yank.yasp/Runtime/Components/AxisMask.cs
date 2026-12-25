using System;
using UnityEngine;

namespace YanK.Yasp
{
    /// <summary>Which axes a constraint controls.</summary>
    [Serializable]
    public struct AxisMask
    {
        [SerializeField] private bool x;
        [SerializeField] private bool y;
        [SerializeField] private bool z;

        /// <param name="x">Whether the X axis is controlled.</param>
        /// <param name="y">Whether the Y axis is controlled.</param>
        /// <param name="z">Whether the Z axis is controlled.</param>
        public AxisMask(bool x, bool y, bool z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        /// <summary>All three axes.</summary>
        public static AxisMask All => new AxisMask(true, true, true);

        /// <summary>No axis.</summary>
        public static AxisMask None => default;

        /// <summary>Whether the X axis is controlled.</summary>
        public readonly bool X => x;

        /// <summary>Whether the Y axis is controlled.</summary>
        public readonly bool Y => y;

        /// <summary>Whether the Z axis is controlled.</summary>
        public readonly bool Z => z;
    }
}
