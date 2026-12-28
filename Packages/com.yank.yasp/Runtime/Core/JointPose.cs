using System;
using Unity.Collections;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // A posed joint swings around another rotation than its input pose: the input pose turned by its pose, a local rotation. So the limit stays
    // around the input pose, and posing again and again can't take a bone further than the limit allows. A posed bone has no gravity, so that it
    // doesn't sag. Only the rotation is kept: a bone doesn't stay longer or shorter. A pose of four zeros is none, which is what SimData.Poses
    // has until something is posed.
    internal static class JointPose
    {
        public static bool IsPosed(quaternion pose) => math.any(pose.value != 0f);

        // The rotation to swing around.
        public static quaternion Apply(quaternion input, quaternion pose) => math.normalize(math.mul(input, pose));

        // The pose that turns the input pose into what is shown.
        public static quaternion Find(quaternion input, quaternion shown) => math.normalize(math.mul(math.conjugate(input), shown));

        // Without any twist around the bone, which only turns the bone where it rests. Axis: the bone in the space of the joint.
        public static quaternion Swing(quaternion pose, float3 axis)
        {
            if (!ChainSolver.TryDirection(axis, float3.zero, out float3 along, out _) || math.all(along == 0f)) return pose;
            var twist = new float4(math.dot(pose.value.xyz, along) * along, pose.value.w);
            float length = math.length(twist);
            if (!(length > 1e-6f)) return pose;
            return math.normalize(math.mul(pose, math.conjugate(new quaternion(twist / length))));
        }
    }

    public sealed partial class SimBlock
    {
        // Lets go of a joint like Release, and the bones from the root to it keep the shape that they were shown in last. They swing around it
        // from then on, until ClearPose. False if nothing held the joint: nothing happens then.
        public bool ReleaseAndPose(int chain, int node)
        {
            int joint = FindJoint(chain, node);
            Complete();
            if (!IsHeld(joint)) return false;
            EnsurePoses();
            for (int i = _data.Joints[joint].Parent; i >= 0; i = _data.Joints[i].Parent)
            {
                // A chain that hasn't run yet hasn't shown anything, and has no rotations at all.
                JointHistory history = _data.History[i];
                if (_data.Joints[i].End < 0 || math.all(history.Input.Rotation.value == 0f)) continue;
                // SetResumePose can also say that nobody knows it. The joint starts from its input pose then, with the pose that it has.
                if (!math.all(math.isfinite(history.Output.Rotation.value))) continue;
                _data.Poses[i] = JointPose.Find(history.Input.Rotation, history.Output.Rotation);
            }
            return Release(chain, node);
        }

        // Whether any of its joints is.
        public bool IsPosed(int chain)
        {
            Complete();
            if (_data.Poses.Length == 0) return false;
            ChainRecord record = _data.Chains[chain];
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++)
                if (JointPose.IsPosed(_data.Poses[i])) return true;
            return false;
        }

        // The rotation that the joint swings around, relative to its input pose. False if it isn't posed.
        public bool TryGetPose(int chain, int node, out quaternion pose)
        {
            int joint = FindJoint(chain, node);
            Complete();
            pose = _data.Poses.Length > 0 ? _data.Poses[joint] : default;
            bool posed = JointPose.IsPosed(pose);
            if (!posed) pose = quaternion.identity;
            return posed;
        }

        // From the next frame on, the joint swings around this rotation relative to its input pose, as if it had been posed there. Its limit stays
        // where it is. The bones go there by themselves like after any other change. A chain that starts again starts there. A twist around the
        // bone is left out, as it would only show while the bone rests. Throws ArgumentException for NaN, infinity or zero.
        public void SetPose(int chain, int node, quaternion pose)
        {
            int joint = FindJoint(chain, node);
            float length = math.length(pose.value);
            if (!(length > 1e-6f && length < float.PositiveInfinity)) throw new ArgumentException("The rotation has NaN, infinity or no length.");
            Complete();
            EnsurePoses();
            LocalPose input = _data.OutputLocal[_data.Joints[joint].Node];
            _data.Poses[joint] = JointPose.Swing(math.normalize(pose), input.Scale * ChainSolver.FindEnd(_data, _data.Joints[joint]));
        }

        // The bones swing back to their input pose: not at once, but like after any other change.
        public void ClearPose(int chain)
        {
            Complete();
            if (_data.Poses.Length == 0) return;
            ChainRecord record = _data.Chains[chain];
            for (int i = record.FirstJoint; i < record.FirstJoint + record.JointCount; i++) _data.Poses[i] = default;
        }

        // For a bone that takes the pose that it is shown in as its new rest pose, as something else has moved it while its chain was switched
        // off: without the pose of the joint, so that it doesn't count twice. Local: the pose of the node as it is shown. Nodes that aren't
        // posed keep it.
        public LocalPose WithoutPose(int node, in LocalPose local)
        {
            Complete();
            if (_data.Poses.Length == 0) return local;
            for (int i = 0; i < _data.Joints.Length; i++)
            {
                if (_data.Joints[i].Node != node || !JointPose.IsPosed(_data.Poses[i])) continue;
                LocalPose without = local;
                without.Rotation = math.normalize(math.mul(local.Rotation, math.conjugate(_data.Poses[i])));
                return without;
            }
            return local;
        }

        // Nothing is kept for poses until something is posed. After Complete.
        private void EnsurePoses()
        {
            if (_data.Poses.Length == _data.Joints.Length) return;
            _data.Poses.Dispose();
            _data.Poses = new NativeArray<quaternion>(_data.Joints.Length, Allocator.Persistent);
        }

        // A joint keeps its pose when the chain is built again, if it hangs from the same one.
        private void ContinuePose(int joint, SimBlock other, int otherJoint)
        {
            if (other._data.Poses.Length == 0 || !JointPose.IsPosed(other._data.Poses[otherJoint])) return;
            EnsurePoses();
            _data.Poses[joint] = other._data.Poses[otherJoint];
        }
    }
}
