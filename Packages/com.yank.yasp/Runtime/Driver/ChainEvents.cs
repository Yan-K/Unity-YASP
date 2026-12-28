namespace YanK.Yasp
{
    // What a chain does when something happens to it while the scene plays. These are the answers that can be argued about, and
    // nothing else depends on them, so each can be changed here. The rules are in events.md.
    //
    // Objects further up that get another parent never start anything again (E4), which needs no code.
    //
    // Changes of the colliders and of the settings that decide which bones there are count at once, and all bones that a chain still has
    // carry on: see SimBlock.ContinueChain. This is different from E6 on purpose: there they only count when it is switched on again.
    //
    // Switching a chain off and on again without YaspChain.ResetOnDisable is different from E2 on purpose. There, the shape that it was left in
    // becomes its new rest pose. Here it swings back from that to the same rest pose as before, as if it had never been off. The user decided
    // that (2026-12-28). Only what something else has moved meanwhile rests where it was put, each position and rotation by itself: see
    // LiveBlock.KeepRestPose. With ResetOnDisable, and when it is switched on for the first time, its rest pose is what is in the scene then,
    // like in E2.
    //
    // The first bone can also get another rest pose while the chain is on, by being put somewhere else. This is different on purpose from the
    // chain writing it back into the old one: see MovedRoot.
    //
    // Teleports are different from E5 on purpose: there they pull on the bones like any other movement. Here everything comes along
    // when something moves faster than YaspChain.TeleportSpeed, unless YaspChain.DetectTeleports is off. It is judged once for
    // everything in the block, where the transforms are read: see TakeInputJob.Movement, and SimData.Jumped for what follows.
    internal static class ChainEvents
    {
        // E3. The root rests where it was put below the new parent, also if that is where it has been in the world all the time. This is
        // different on purpose, see SimulationDriver.TakeNewPlace: there it goes back to its old rest pose in both cases.
        public static bool NewRootParentRestarts => true;
    }
}
