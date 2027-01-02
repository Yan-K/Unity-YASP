using System;

namespace YanK.Yasp
{
    // What happened to a component since the driver last looked.
    [Flags]
    internal enum ComponentChanges : byte
    {
        None = 0,

        // Only values. Motion carries on.
        Settings = 1,

        // It refers to other objects than before, so its block has to be built again. Motion carries on.
        References = 2,

        // Motion starts again from the current pose.
        Reset = 4,

        // The way it moved since the last frame doesn't count as motion.
        Teleport = 8,

        // YaspChain.TakeSettle has something new.
        Settle = 16,

        // YaspChain.GetPin has something new.
        Pins = 32
    }
}
