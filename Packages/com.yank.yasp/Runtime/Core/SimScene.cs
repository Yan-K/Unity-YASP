using System;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Runs a simulation from plain data, without a scene. Nodes are numbered as in the description.
    // It is the same SimBlock that runs in a scene; only the input and output are different.
    public sealed class SimScene : IDisposable
    {
        private readonly bool _useJobs;

        // With useJobs the frame goes through the job system, and through Burst when that is on.
        public SimScene(SimDescription description, float3 origin = default, bool useJobs = false)
        {
            Block = new SimBlock(description, origin);
            _useJobs = useJobs;
        }

        public SimBlock Block { get; }

        // Input stays until it is set again.
        public void SetInputLocal(int node, in LocalPose pose) => Block.SetInputLocal(Block.NodeIndex(node), pose);

        public void SetInputWorld(int node, in WorldPose pose) => Block.SetInputWorld(Block.NodeIndex(node), pose);

        public void Advance(float deltaTime)
        {
            if (!(deltaTime >= 0f && deltaTime < float.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (_useJobs) Block.Schedule(deltaTime).Complete();
            else Block.Run(deltaTime);
        }

        public LocalPose GetOutputLocal(int node) => Block.GetOutputLocal(Block.NodeIndex(node));

        public WorldPose GetOutputWorld(int node) => Block.GetOutputWorld(Block.NodeIndex(node));

        public SimErrors GetErrors(int node) => Block.GetErrors(Block.NodeIndex(node));

        // From the next frame on, this joint of the chain goes to a place in the world, and takes the bones above it along as far as they can reach.
        // It stays there until MoveGrab or Release is called. ChainMotion.GrabFollow says how fast. See SimBlock for all of these.
        public void Grab(int chain, int node, float3 position) => Block.Grab(chain, Block.NodeIndex(node), position);

        // False if nothing holds the joint, like Release and TryGetGrab.
        public bool MoveGrab(int chain, int node, float3 position) => Block.MoveGrab(chain, Block.NodeIndex(node), position);

        // The bones go on with the speed that they have now.
        public bool Release(int chain, int node) => Block.Release(chain, Block.NodeIndex(node));

        public void ReleaseAll(int chain) => Block.ReleaseAll(chain);

        public bool IsGrabbed(int chain) => Block.IsGrabbed(chain);

        public bool TryGetGrab(int chain, int node, out float3 position) => Block.TryGetGrab(chain, Block.NodeIndex(node), out position);

        public bool CanBeMoved(int chain, int node) => Block.CanBeMoved(chain, Block.NodeIndex(node));

        // Lets go, and the bones from the root to the joint keep the shape that they were shown in last. They swing around it from then on, until
        // ClearPose, and gravity doesn't pull them. See SimBlock for all of these.
        public bool ReleaseAndPose(int chain, int node) => Block.ReleaseAndPose(chain, Block.NodeIndex(node));

        public bool IsPosed(int chain) => Block.IsPosed(chain);

        // The rotation that the joint swings around, relative to its input pose. With SetPose, for example to keep a pose or to send it.
        public bool TryGetPose(int chain, int node, out quaternion pose) => Block.TryGetPose(chain, Block.NodeIndex(node), out pose);

        public void SetPose(int chain, int node, quaternion pose) => Block.SetPose(chain, Block.NodeIndex(node), pose);

        // The bones swing back.
        public void ClearPose(int chain) => Block.ClearPose(chain);

        // From the next frame on, the joint keeps its input pose. 1: exactly, whatever pulls or pushes its bone. 0: only the physics move it. In between,
        // a steady pull moves it that much less. It stays until it is set again. See SimBlock for all of these.
        public void SetPin(int chain, int node, float amount) => Block.SetPin(chain, Block.NodeIndex(node), amount);

        public float GetPin(int chain, int node) => Block.GetPin(chain, Block.NodeIndex(node));

        public void ClearPins(int chain) => Block.ClearPins(chain);

        // For a new rest pose that is taken from what is shown: see SimBlock.
        public LocalPose WithoutPose(int node, in LocalPose local) => Block.WithoutPose(Block.NodeIndex(node), local);

        // The pose of something that the chain rides on, like a car, in world space. Set it before every frame. Node: the base, if it is one
        // of the nodes, or -1. See SimBlock.SetMovementBase.
        public void SetMovementBase(int chain, in WorldPose pose, int node = -1) => Block.SetMovementBase(chain, pose, node < 0 ? -1 : Block.NodeIndex(node));

        public void ClearMovementBase(int chain) => Block.ClearMovementBase(chain);

        // The chain stands still from the next frame on, until it is set again, for example while nobody can see it. See SimBlock.
        public void SetChainPaused(int chain, bool paused) => Block.SetChainPaused(chain, paused);

        // The next frame is a new start for the chain, but from the pose that it is shown in, for example after something else has shown the bones
        // for a while. Joint: its place in ChainDescription.Nodes. See SimBlock for both.
        public void SetResumePose(int chain, int joint, in LocalPose shown) => Block.SetResumePose(chain, joint, shown);

        public void ResumeChain(int chain) => Block.ResumeChain(chain);

        // Runs the chain this long where it is, at the start of the next frame. See SimBlock.Settle.
        public void Settle(int chain, float seconds) => Block.Settle(chain, seconds);

        // The same for every chain.
        public void Settle(float seconds)
        {
            for (int i = 0; i < Block.Data.Chains.Length; i++) Block.Settle(i, seconds);
        }

        // The wind from the next frame on, until it is set again. JointSettings.Wind says how much of it each bone feels.
        public void SetWind(int chain, in ChainWind wind) => Block.SetWind(chain, wind);

        // Which joint of the chain to grab: the one at the end of the closest bone.
        public bool TryFindBone(int chain, float3 point, float reach, out FoundBone found) => ToDescription(Block.TryFindBone(chain, point, reach, out found), ref found);

        public bool TryFindBoneOnRay(int chain, float3 origin, float3 direction, float reach, out FoundBone found) =>
            ToDescription(Block.TryFindBoneOnRay(chain, origin, direction, reach, out found), ref found);

        // Copies everything that the next frames depend on, without changing anything. Allocates nothing when a simulation of the same
        // size was saved into this state before.
        public void Save(SimState state) => Block.Save(state);

        // Goes on from the frame after which the state was saved. Also in another SimScene from the same description.
        // Settings aren't part of a state, so they stay as they are now. Throws ArgumentException when the state doesn't belong to the
        // same nodes, chains and constraints. Nothing changes in that case.
        public void Restore(SimState state) => Block.Restore(state);

        public void Dispose() => Block.Dispose();

        private bool ToDescription(bool any, ref FoundBone found)
        {
            if (!any) return false;
            int node = 0;
            while (Block.NodeIndex(node) != found.Node) node++;
            found.Node = node;
            return true;
        }
    }
}
