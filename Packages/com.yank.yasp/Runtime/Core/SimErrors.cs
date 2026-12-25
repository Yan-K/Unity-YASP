using System;

namespace YanK.Yasp.Core
{
    // What went wrong with a node this frame. Jobs can't throw, so they set these instead and carry on.
    [Flags]
    public enum SimErrors : byte
    {
        None = 0,

        // The input was NaN or infinite. The last good input was used.
        InvalidInput = 1,

        // A parent is scaled to zero, so a wanted place in the world couldn't be reached completely.
        CollapsedScale = 2,

        // The simulation came to NaN or infinity. The bone started again from its rest pose, and the target of a
        // constraint keeps the pose that it had before.
        InvalidResult = 4,

        // A constraint couldn't tell where to point its target, or where up is: a source or the up node is at the same place, up is
        // where the target points, or an axis is zero. Something else is used then, see C24 in constraints.md.
        NoDirection = 8
    }
}
