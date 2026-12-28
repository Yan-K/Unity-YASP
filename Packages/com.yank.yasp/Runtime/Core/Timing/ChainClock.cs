using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    public enum ClockState : byte
    {
        // The next frame starts from its input pose. Also the state of a new chain.
        Reset,

        // The same, but the joints start from the pose in JointHistory.Output, and gravity from where it was: see SimBlock.ResumeChain.
        Resume,

        // The next frame goes on with the shape and the swing that the chain has now, wherever its parent is then.
        ComeAlong,

        // The chain starts at another object than before, so RootParent and Locomotion aren't known yet.
        NewRoot,

        Running,

        // It didn't move in the last frame, see SimBlock.SetChainPaused. The next frame that it moves goes on with the shape that it has
        // now, without any speed, wherever its parent is then. Also when its root has got another parent meanwhile.
        Paused
    }

    // What a chain knows about its movement base, see SimBlock.SetMovementBase.
    public enum BaseState : byte
    {
        None,

        // Where it was in the last frame. The chain still moves in the world.
        Known,

        // The chain moves on it: the speed of its bones is relative to the base.
        Riding
    }

    // Where one chain is in time. Nothing from before a restart is carried over: no time and no movement.
    // Positions are relative to the origin of the block.
    public struct ChainClock
    {
        // The part of a step that has passed since the last one.
        public float Remainder;

        // What the root hung from in the last step. That was at some moment between two frames, so it is neither PreviousWorld nor World.
        public WorldPose RootParent;

        // Where ChainDescription.LocomotionNode was then.
        public float3 Locomotion;

        public ClockState State;

        // How far the gusts of ChainWind have come: seconds of steps, sped up by ChainWind.GustSpeed, and going round after StepWind.kPeriod.
        // It goes on after a restart, as it belongs to the wind and not to the chain.
        public float WindTime;

        // Seconds that the chain runs where it is in the next frame, before the steps of the frame. See SimBlock.Settle.
        public float Settle;

        // Where ChainRecord.Base was in the last frame, unless BaseState is None.
        public float3 BasePosition;
        public quaternion BaseRotation;

        // How far the base went in one step of the last frame. Only with BaseState.Riding.
        public float3 BaseStepMove;
        public quaternion BaseStepTurn;

        public BaseState BaseState;

        // The next frame is a new start, so nothing that the chain remembers of the world counts until then.
        public readonly bool Starts => State == ClockState.Reset || State == ClockState.Resume;

        // For another origin of the block. Every position in here that is relative to it has to be moved.
        public void Shift(float3 shift)
        {
            RootParent.Position += shift;
            Locomotion += shift;
            BasePosition += shift;
        }

        public void ChangeRoot()
        {
            if (!Starts && State != ClockState.Paused) State = ClockState.NewRoot;
        }

        // One that starts again in the next frame is there anyway, and one that is paused comes along when it goes on. A new root comes along
        // from where the old one was.
        public void ComeAlong()
        {
            if (State == ClockState.Running || State == ClockState.NewRoot) State = ClockState.ComeAlong;
        }
    }
}
