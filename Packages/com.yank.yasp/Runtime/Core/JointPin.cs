using System;
using Unity.Collections;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // A pinned joint keeps its input pose, whatever pulls or pushes its bone. The joints below it still hang from it and feel how it moves. A pin
    // of 1 is exact. With less, the bone goes a part of the way back to its input pose at the end of each step.
    internal static class JointPin
    {
        // A bone that nothing pulls back would otherwise only notice a pin of nearly 1.
        private const float kWeakestPull = 0.05f;

        // Whether nothing can move the bone of this joint.
        public static bool IsFixed(in SimData data, int joint) => data.Pins.Length > 0 && data.Pins[joint] >= 1f;

        // How much of the way it goes in each step. The same part in every step would add up, so that a little would already hold a bone that
        // returns slowly. This way, a steady pull moves the bone 1 - pin times as far as without the pin.
        public static float PerStep(float pin, in JointSettings settings, bool advanced)
        {
            float pull = math.max(kWeakestPull, advanced ? (1f - settings.Stiffness) * settings.ReturnStrength : settings.ReturnStrength);
            return pin * pull / (1f - pin * (1f - pull));
        }

        // The state already has the pin in it, so a preview only takes as much of the pin as it takes of the step. Part: how far the bone is shown on
        // the way from its state to the end of the step, and after this, to where the step takes it without the pin. Returns how far it goes from
        // there to the input pose.
        public static float InPreview(float perStep, ref float part)
        {
            float pinned = part * perStep;
            if (pinned < 1f) part *= (1f - perStep) / (1f - pinned);
            return pinned;
        }
    }

    public sealed partial class SimBlock
    {
        // From the next frame on. 1: the joint keeps exactly its input pose, and nothing turns or stretches its bone. 0: only the physics move it. In
        // between, a steady pull moves it that much less. It stays until it is set again, also when the chain starts again or is switched off.
        // Throws ArgumentOutOfRangeException for NaN and everything outside of 0 to 1.
        public void SetPin(int chain, int node, float amount)
        {
            CheckPin(amount);
            WritePin(FindJoint(chain, node), amount);
        }

        // 0 if it isn't pinned.
        public float GetPin(int chain, int node)
        {
            int joint = FindJoint(chain, node);
            Complete();
            return _data.Pins.Length > 0 ? _data.Pins[joint] : 0f;
        }

        // The physics move all bones of the chain again, from where they are.
        public void ClearPins(int chain)
        {
            Complete();
            if (_data.Pins.Length == 0) return;
            ChainRecord record = _data.Chains[chain];
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++) _data.Pins[i] = 0f;
        }

        // The same as SetPin, for a whole chain: nothing has to look for the joint. Joint: its place in ChainDescription.Nodes, as for SetResumePose.
        public void SetJointPin(int chain, int joint, float amount)
        {
            CheckPin(amount);
            ChainRecord record = _data.Chains[chain];
            if (joint < 0 || joint >= record.JointCount) throw new ArgumentOutOfRangeException(nameof(joint));
            WritePin(_jointIndices[record.FirstJoint + joint], amount);
        }

        private static void CheckPin(float amount)
        {
            if (!(amount >= 0f && amount <= 1f)) throw new ArgumentOutOfRangeException(nameof(amount));
        }

        private void WritePin(int joint, float amount)
        {
            Complete();
            if (_data.Pins.Length == 0 && amount == 0f) return;
            EnsurePins();
            _data.Pins[joint] = amount;
        }

        // Nothing is kept for pins until something is pinned. After Complete.
        private void EnsurePins()
        {
            if (_data.Pins.Length == _data.Joints.Length) return;
            _data.Pins.Dispose();
            _data.Pins = new NativeArray<float>(_data.Joints.Length, Allocator.Persistent);
        }

        // A joint keeps its pin when the chain is built again, if it hangs from the same one.
        private void ContinuePin(int joint, SimBlock other, int otherJoint)
        {
            if (other._data.Pins.Length > 0) WritePin(joint, other._data.Pins[otherJoint]);
        }
    }
}
