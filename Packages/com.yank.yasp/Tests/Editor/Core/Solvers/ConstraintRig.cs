using System;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // One constraint. Its target is below a parent, and the sources are at the top of the scene.
    internal sealed class ConstraintRig : IDisposable
    {
        public const int Parent = 0;
        public const int Target = 1;
        public const int FirstSource = 2;

        // The length of the frames when nothing else is said.
        public const float Frame = 1f / 60f;

        public readonly SimDescription Description = new SimDescription();
        public readonly ConstraintDescription Constraint = new ConstraintDescription { Target = Target };

        // Where positions in the simulation are relative to. Not zero, so that a mistake with it shows up everywhere.
        public float3 Origin = new float3(0.7f, -0.4f, 1.3f);
        public bool UseJobs;

        private SimScene _scene;

        public ConstraintRig(ConstraintKind kind, params LocalPose[] sources)
        {
            Constraint.Kind = kind;
            Description.Nodes.Add(new NodeDescription());
            Description.Nodes.Add(new NodeDescription { Parent = Parent });
            foreach (LocalPose source in sources)
            {
                Constraint.Sources.Add(new SourceDescription(Description.Nodes.Count));
                Description.Nodes.Add(new NodeDescription { Rest = source });
            }
            Description.Constraints.Add(Constraint);
        }

        // From the first use on, changes to the description have no effect.
        public SimScene Scene => _scene ??= new SimScene(Description, Origin, UseJobs);

        public LocalPose Local => Scene.GetOutputLocal(Target);

        public WorldPose World => Scene.GetOutputWorld(Target);

        public SimErrors Errors => Scene.GetErrors(Target);

        public ConstraintRig WithParent(LocalPose pose)
        {
            Description.Nodes[Parent].Rest = pose;
            return this;
        }

        public ConstraintRig WithTarget(LocalPose pose)
        {
            Description.Nodes[Target].Rest = pose;
            return this;
        }

        public ConstraintRig WithWeight(float weight)
        {
            Constraint.Weight = weight;
            return this;
        }

        public ConstraintRig WithSourceWeights(params float[] weights)
        {
            for (int i = 0; i < weights.Length; i++)
            {
                SourceDescription source = Constraint.Sources[i];
                source.Weight = weights[i];
                Constraint.Sources[i] = source;
            }
            return this;
        }

        public ConstraintRig Run(float deltaTime = Frame)
        {
            Scene.Block.Run(deltaTime);
            return this;
        }

        // Changes the settings of the running constraint.
        public void Change(ConstraintSettings settings) => Scene.Block.SetConstraintSettings(0, settings);

        public void Dispose() => _scene?.Dispose();

        public static quaternion Degrees(float x, float y, float z) => ConstraintMath.FromEuler(math.radians(new float3(x, y, z)));

        public static LocalPose At(float x, float y, float z) => new LocalPose(new float3(x, y, z), quaternion.identity, 1f);

        public static LocalPose Turned(float x, float y, float z) => new LocalPose(float3.zero, Degrees(x, y, z), 1f);

        public static LocalPose Scaled(float x, float y, float z) => new LocalPose(float3.zero, quaternion.identity, new float3(x, y, z));
    }
}
