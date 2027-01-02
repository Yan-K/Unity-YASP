using System;

namespace YanK.Yasp
{
    // What components and YaspSimulation need from whatever runs the simulation.
    internal interface ISimulationDriver : IDisposable
    {
        event Action BeforeSimulate;

        event Action AfterSimulate;

        // Only for the editor, where the settings of the project may not be loaded yet. Null: the defaults.
        YaspSettings Settings { set; }

        // Also when it is enabled again. Comes before the Animator's first update, so bones are still in their rest pose the first time.
        void Enabled(YaspComponent component);

        // Still exists, and is often enabled again soon.
        void Disabled(YaspComponent component);

        void Destroyed(YaspComponent component);

        // Throws InvalidOperationException when the timing isn't Manual.
        void Simulate(float deltaTime);
    }
}
