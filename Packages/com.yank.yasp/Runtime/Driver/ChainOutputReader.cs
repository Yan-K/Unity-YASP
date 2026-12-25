using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Works out the ChainOutputs of one chain from the result of the last simulation. Costs nothing until the first time, and
    // allocates nothing after that.
    internal sealed class ChainOutputReader
    {
        // What is added up on the way from the root to a joint.
        private struct Joint
        {
            // Where the joint would be now without any swinging, so only with what moves the parent of the root.
            public WorldPose Rest;

            // How far the line from the joint above to here has turned away from that, as a part of 180 degrees.
            public float Angle;

            // All bones on the way, and the one that starts here: how much longer they are than in their rest pose, and how much
            // longer and shorter they could be. In meters. A bone moves everything that hangs from its joint (length.md, L5), so it
            // counts for every branch, also where it doesn't go.
            public float Longer;
            public float MostLonger;
            public float MostShorter;
        }

        private readonly SimBlock _sim;
        private readonly int _chain;

        // In the order of SimData.Joints, where parents come before their children. Null until something reads this.
        private Joint[] _joints;

        // From the last simulation. Hands can change them before the next one.
        private bool _isGrabbed;
        private bool _isPosed;

        public ChainOutputReader(SimBlock sim, int chain)
        {
            _sim = sim;
            _chain = chain;
        }

        // Right after every simulation, if the block has SimBlock.HasHolds.
        public void TakeHolds()
        {
            _isGrabbed = _sim.IsGrabbed(_chain);
            _isPosed = _sim.IsPosed(_chain);
        }

        public ChainOutputs Read()
        {
            _sim.Complete();
            SimData data = _sim.Data;
            ChainRecord chain = data.Chains[_chain];
            _joints ??= new Joint[chain.JointCount];
            var outputs = new ChainOutputs { IsGrabbed = _isGrabbed, IsPosed = _isPosed };
            for (int i = 0; i < _joints.Length; i++)
            {
                int index = chain.FirstJoint + i;
                JointRecord record = data.Joints[index];
                ref Joint joint = ref _joints[i];
                WorldPose parent = data.ParentWorld(record.Node);

                // What the joint swings around, without what a constraint does to it.
                LocalPose rest = data.History[index].Own;
                if (i == 0) joint = new Joint { Rest = parent.Child(rest) };
                else
                {
                    joint = _joints[record.Parent - chain.FirstJoint];
                    float3 line = math.mul(parent.Linear, rest.Position);
                    if (math.length(line) > 0f) joint.Angle = AngleBetween(math.mul(joint.Rest.Linear, rest.Position), line);
                    joint.Rest = joint.Rest.Child(rest);
                }

                if (record.End >= 0)
                {
                    float length = math.length(math.mul(data.World[record.Node].Linear, FindEnd(data, record)));
                    JointSettings settings = data.JointSettings[index];
                    joint.Longer += length * (data.States[index].Stretch - 1f);
                    joint.MostLonger += length * settings.StretchLimit;
                    joint.MostShorter += length * settings.SquashLimit;
                }

                // The first joint that hangs from another one comes right after it.
                bool isEnd = i == _joints.Length - 1 || data.Joints[index + 1].Parent != index;
                if (!isEnd) continue;
                outputs.Angle = math.max(outputs.Angle, PartOf(joint.Angle, 1f));
                outputs.Stretch = math.max(outputs.Stretch, PartOf(joint.Longer, joint.MostLonger));
                outputs.Squash = math.max(outputs.Squash, PartOf(-joint.Longer, joint.MostShorter));
            }
            return outputs;
        }

        // Where the bone of a joint ends in the rest pose, in the space of the joint: in the middle of all joints that it goes to.
        private static float3 FindEnd(in SimData data, in JointRecord joint)
        {
            float3 sum = float3.zero;
            int count = 0;
            for (int end = joint.End; end >= 0; end = data.Joints[end].NextEnd)
            {
                sum += data.History[end].Own.Position;
                count++;
            }
            return sum / count;
        }

        // 0 to 1, where 1 is the opposite direction. Exact for small angles too, other than the arc cosine.
        private static float AngleBetween(float3 a, float3 b)
        {
            a = math.normalizesafe(a);
            b = math.normalizesafe(b);
            return math.atan2(math.length(math.cross(a, b)), math.dot(a, b)) / math.PI;
        }

        // 0 to 1. NaN is neither above 0 nor below, so it becomes 0.
        private static float PartOf(float value, float most) => value > 0f && most > 0f ? math.min(value / most, 1f) : 0f;
    }
}
