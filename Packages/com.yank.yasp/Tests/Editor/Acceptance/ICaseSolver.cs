namespace YanK.Yasp.Editor.Tests.Acceptance
{
    internal interface ICaseSolver
    {
        // World poses of ObservedNodes after each frame, so as many frames as DeltaTimes. Every frame was recorded in this order:
        // 1. Write the Driven poses of the frame.
        // 2. Run the Events of the frame, in their order.
        // 3. Update by the DeltaTimes of the frame.
        // 4. Read the ObservedNodes.
        Trajectory Solve(CaseInput input);
    }

    internal static class CaseSolver
    {
        // If this is null, the cases are only read and not compared.
        public static ICaseSolver Create() => new SimulationSolver();
    }
}
