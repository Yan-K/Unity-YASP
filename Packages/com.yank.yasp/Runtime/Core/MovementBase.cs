using System;
using Unity.Collections;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    public sealed partial class SimBlock
    {
        // The chain rides on something, like a car or an elevator: from the next frame on, the way that it moves and turns doesn't swing the
        // bones, but the way that the character moves on it does. Gravity and wind stay as they are in the world. Call this before every
        // frame with the pose that the base has then, in world space. Node: the base in this block if it is there, or -1.
        //
        // Everything below the base rides along with it, and so does the character above the chain if the base isn't one of the objects
        // above it: what was there in the last frame is brought along, so nothing is pulled, hit or counted as a jump because of it. In the
        // first frame with a base, and in the first one without, the chain moves as it would without any.
        // Throws ArgumentException for NaN or infinity, and ArgumentOutOfRangeException for a node that isn't in this block.
        public void SetMovementBase(int chain, in WorldPose pose, int node = -1)
        {
            if (!math.all(math.isfinite(pose.Position)) || !math.all(math.isfinite(pose.Rotation.value))) throw new ArgumentException("The pose has NaN or infinity.");
            if (node < -1 || node >= NodeCount) throw new ArgumentOutOfRangeException(nameof(node));
            Complete();
            ChainRecord record = _data.Chains[chain];
            bool isNew = !record.HasBase || record.BaseNode != node;
            record.HasBase = true;
            record.BaseNode = node;
            record.Base = pose;
            record.Base.Position -= _data.Origin;
            _data.Chains[chain] = record;
            if (isNew) FindCarried();
        }

        // From the next frame on.
        public void ClearMovementBase(int chain)
        {
            Complete();
            ChainRecord record = _data.Chains[chain];
            if (!record.HasBase) return;
            record.HasBase = false;
            _data.Chains[chain] = record;
            FindCarried();
        }

        public bool HasMovementBase(int chain) => _data.Chains[chain].HasBase;

        // Which nodes ride on the base of which chain: everything below the base if it is above the root of the chain, otherwise everything
        // below the top of the character. If chains with different bases share nodes, the first one counts.
        private void FindCarried()
        {
            bool any = false;
            for (int i = 0; i < _data.Chains.Length; i++) any |= _data.Chains[i].HasBase;
            if (!any)
            {
                if (_data.CarriedBy.Length == 0) return;
                _data.CarriedBy.Dispose();
                _data.CarriedBy = new NativeArray<int>(0, Allocator.Persistent);
                return;
            }
            if (_data.CarriedBy.Length != NodeCount)
            {
                _data.CarriedBy.Dispose();
                _data.CarriedBy = new NativeArray<int>(NodeCount, Allocator.Persistent);
            }
            for (int i = 0; i < NodeCount; i++) _data.CarriedBy[i] = -1;
            for (int chain = 0; chain < _data.Chains.Length; chain++)
            {
                ChainRecord record = _data.Chains[chain];
                if (!record.HasBase) continue;
                int root = _data.Joints[record.FirstJoint].Node;
                int top = root;
                while (_data.Nodes[top].Parent >= 0 && top != record.BaseNode) top = _data.Nodes[top].Parent;
                record.CarriedFrom = top;
                _data.Chains[chain] = record;
                for (int i = top; i < _data.Nodes[top].SubtreeEnd; i++)
                    if (_data.CarriedBy[i] < 0) _data.CarriedBy[i] = chain;
            }
        }
    }
}
