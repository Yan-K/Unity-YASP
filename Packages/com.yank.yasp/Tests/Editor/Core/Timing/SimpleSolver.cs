using System;
using Unity.Collections;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // The simple mode of the spec for one line of bones without stretching or colliders, to check the steps against the numbers in
    // there: forces.md F1, F2, F4, F5, F7 and F8.
    internal struct SimpleSolver : IChainSolver, IDisposable
    {
        public float Restore;
        public float Bounce;
        public float Gravity;
        public float GravityFade;
        public float Carry;

        // One for each joint.
        private NativeArray<float3> _points;
        private NativeArray<float3> _velocities;
        private NativeArray<quaternion> _startRotations;

        public SimpleSolver(int jointCount) : this()
        {
            _points = new NativeArray<float3>(jointCount, Allocator.Persistent);
            _velocities = new NativeArray<float3>(jointCount, Allocator.Persistent);
            _startRotations = new NativeArray<quaternion>(jointCount, Allocator.Persistent);
        }

        public readonly float3 Point(int joint) => _points[joint];

        public void Step(ref SimData data, int chain, in ChainStep step)
        {
            ChainRecord record = data.Chains[chain];
            float3 carried = Carry * (step.RootParent.Position - step.PreviousRootParent.Position);
            for (int joint = record.FirstJoint + 1; joint < record.FirstJoint + record.JointCount; joint++)
            {
                int bone = data.Joints[joint - 1].Node;
                int end = data.Joints[joint].Node;
                WorldPose parent = step.ParentWorld(data, bone);
                LocalPose pose = data.OutputLocal[bone];
                float3 start = data.World[bone].Position;
                float length = math.length(data.OutputLocal[end].Position);
                quaternion rest = math.mul(parent.Rotation, pose.Rotation);
                float3 restDirection = math.rotate(rest, data.OutputLocal[end].Position / length);

                float3 from = _points[joint] + carried;
                float3 target = start + length * Aim(restDirection, math.mul(parent.Rotation, data.History[joint - 1].Output.Rotation), _startRotations[joint - 1]);
                float kept = 0.99f * Bounce;
                float3 velocity = kept * _velocities[joint] + (1f - kept) * Restore * (target - from);
                float3 direction = math.normalize(from + velocity - start);
                if (step.IsPreview) direction = math.normalize(math.lerp(from, start + length * direction, step.ShownPart(Restore)) - start);
                if (math.dot(direction, restDirection) > 0.999999f) direction = restDirection;
                if (!step.IsPreview)
                {
                    _points[joint] = start + length * direction;
                    _velocities[joint] = velocity;
                }

                var turn = math.normalize(new quaternion(new float4(math.cross(restDirection, direction), 1f + math.dot(restDirection, direction))));
                pose.Rotation = math.normalize(math.mul(math.conjugate(parent.Rotation), math.mul(turn, rest)));
                data.OutputLocal[bone] = pose;
                data.World[bone] = parent.Child(pose);
                data.World[end] = data.World[bone].Child(data.OutputLocal[end]);
            }
        }

        public readonly bool ReadsInputWorld(in ChainRecord chain) => true;

        public readonly bool KeepsWorld => false;

        public void Restart(ref SimData data, int chain)
        {
            ChainRecord record = data.Chains[chain];
            for (int joint = record.FirstJoint; joint < record.FirstJoint + record.JointCount; joint++)
            {
                WorldPose world = data.World[data.Joints[joint].Node];
                _points[joint] = world.Position;
                _velocities[joint] = float3.zero;
                _startRotations[joint] = world.Rotation;
            }
        }

        public void Relocate(ref SimData data, int chain, in Relocation relocation)
        {
            for (int joint = 0; joint < _points.Length; joint++)
            {
                _points[joint] = relocation.Point(_points[joint]);
                _velocities[joint] = relocation.Direction(_velocities[joint]);
            }
        }

        public void Dispose()
        {
            _points.Dispose();
            _velocities.Dispose();
            _startRotations.Dispose();
        }

        private readonly float3 Aim(float3 restDirection, quaternion shown, quaternion atStart)
        {
            var down = new float3(0f, -1f, 0f);
            float upright = math.dot(down, math.rotate(math.mul(shown, math.conjugate(atStart)), down));
            float share = Gravity * (1f - GravityFade * upright);
            return math.normalize((1f - share) * restDirection + share * down);
        }
    }
}
