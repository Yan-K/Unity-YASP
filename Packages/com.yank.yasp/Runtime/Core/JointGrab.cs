using System;
using Unity.Collections;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // What holds one joint, and where. Positions are relative to the origin of the block. The joints above it use this too: see HasPose.
    public struct JointGrab
    {
        // Where the joint should be in this frame, and where that was in the last step.
        public float3 Target;
        public float3 StepTarget;

        // The pose that the last step was going to, for a joint that takes another one to a hand. The bones don't have to be there yet. See
        // GrabbedJoint for both.
        public quaternion Rotation;
        public float Part;

        private byte _active;
        private byte _hasPose;

        public bool Active
        {
            readonly get => _active != 0;
            set => _active = value ? (byte)1 : (byte)0;
        }

        public bool HasPose
        {
            readonly get => _hasPose != 0;
            set => _hasPose = value ? (byte)1 : (byte)0;
        }

        // Moment: see ChainStep.
        internal readonly float3 At(float moment) => moment >= 1f ? Target : math.lerp(StepTarget, Target, moment);

        // For another origin of the block. Every position in here has to be moved.
        internal void Shift(float3 shift)
        {
            if (!Active) return;
            Target += shift;
            StepTarget += shift;
        }

        // Sets ChainRecord.IsGrabbed. Has to be called whenever a joint is grabbed or let go.
        internal static void Count(ref SimData data, int chain)
        {
            ChainRecord record = data.Chains[chain];
            bool any = false;
            if (data.Grabs.Length > 0)
                for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++) any |= data.Grabs[i].Active;
            record.IsGrabbed = any;
            data.Chains[chain] = record;
        }
    }

    public sealed partial class SimBlock
    {
        // From the next frame on, this joint goes where a hand is, and takes the bones above it along. Everything below hangs from it. Position is
        // in world space, not relative to Origin. The hand doesn't have to be at the joint. A joint that can't be moved by any bone above it
        // stays where it is, like the first one of the chain. See CanBeMoved.
        // Several joints of a chain can be held at the same time.
        public void Grab(int chain, int node, float3 position)
        {
            int joint = FindJoint(chain, node);
            if (!math.all(math.isfinite(position))) throw new ArgumentException("The position has NaN or infinity.");
            Complete();
            EnsureGrabs();
            position -= _data.Origin;

            // Nobody knows where the hand was in the last step, so it counts as standing still.
            JointGrab grab = _data.Grabs[joint];
            grab.Target = grab.StepTarget = position;
            grab.Active = true;
            _data.Grabs[joint] = grab;
            JointGrab.Count(ref _data, chain);
        }

        // Where the hand is in the next frame. It stays there until this is called again. Several steps of a frame follow its way from the last
        // place. False if nothing holds the joint: nothing happens then.
        public bool MoveGrab(int chain, int node, float3 position)
        {
            int joint = FindJoint(chain, node);
            if (!math.all(math.isfinite(position))) throw new ArgumentException("The position has NaN or infinity.");
            Complete();
            if (!IsHeld(joint)) return false;
            JointGrab grab = _data.Grabs[joint];
            grab.Target = position - _data.Origin;
            _data.Grabs[joint] = grab;
            return true;
        }

        // The bones go on with the speed that they have now. False if nothing held the joint.
        public bool Release(int chain, int node)
        {
            int joint = FindJoint(chain, node);
            Complete();
            if (!IsHeld(joint)) return false;
            JointGrab grab = _data.Grabs[joint];
            grab.Active = false;
            _data.Grabs[joint] = grab;
            JointGrab.Count(ref _data, chain);

            // Nothing is left behind after the last hand.
            if (!_data.Chains[chain].IsGrabbed) ReleaseAll(chain);
            return true;
        }

        public void ReleaseAll(int chain)
        {
            Complete();
            if (_data.Grabs.Length == 0) return;
            ChainRecord record = _data.Chains[chain];
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++) _data.Grabs[i] = default;
            JointGrab.Count(ref _data, chain);
        }

        // Whether any joint in the block may be grabbed or posed. False until the first one is, so that nobody has to ask for each chain.
        public bool HasHolds => _data.Grabs.Length > 0 || _data.Poses.Length > 0;

        public bool IsGrabbed(int chain)
        {
            Complete();
            return _data.Chains[chain].IsGrabbed;
        }

        // The last place that was given for it, in world space. False if nothing holds the joint.
        public bool TryGetGrab(int chain, int node, out float3 position)
        {
            int joint = FindJoint(chain, node);
            Complete();
            bool held = IsHeld(joint);
            position = held ? _data.Grabs[joint].Target + _data.Origin : float3.zero;
            return held;
        }

        private bool IsHeld(int joint) => _data.Grabs.Length > 0 && _data.Grabs[joint].Active;

        // Nothing is kept for grabbing until something is grabbed. After Complete.
        private void EnsureGrabs()
        {
            if (_data.Grabs.Length == _data.Joints.Length) return;
            _data.Grabs.Dispose();
            _data.GrabbedJoints.Dispose();
            _data.Grabs = new NativeArray<JointGrab>(_data.Joints.Length, Allocator.Persistent);
            _data.GrabbedJoints = new NativeArray<GrabbedJoint>(_data.Joints.Length, Allocator.Persistent);
        }

        private int FindJoint(int chain, int node)
        {
            ChainRecord record = _data.Chains[chain];
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
                if (_data.Joints[i].Node == node) return i;
            throw new ArgumentException($"Node {node} isn't part of chain {chain}.");
        }

        // A hand holds on when the chain is built again, also when its joint hangs from something else now.
        private void ContinueGrabs(int chain, SimBlock other, int otherChain, int[] sameNode)
        {
            ChainRecord record = _data.Chains[chain];
            ChainRecord otherRecord = other._data.Chains[otherChain];
            if (!otherRecord.IsGrabbed) return;
            EnsureGrabs();
            for (int i = otherRecord.FirstJoint; i < otherRecord.FirstJoint + otherRecord.JointCount; i++)
            {
                JointGrab grab = other._data.Grabs[i];
                grab.Shift(other._data.Origin - _data.Origin);
                for (int joint = record.FirstJoint; joint < record.FirstJoint + record.JointCount; joint++)
                    if (sameNode[_data.Joints[joint].Node] == other._data.Joints[i].Node) _data.Grabs[joint] = grab;
            }
            JointGrab.Count(ref _data, chain);
        }
    }
}
