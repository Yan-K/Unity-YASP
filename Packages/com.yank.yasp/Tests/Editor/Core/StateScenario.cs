using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // A simulation that uses everything that is remembered between frames. What happens in a frame only depends on its number, so any
    // other simulation of it can go on from there.
    internal sealed class StateScenario : IDisposable
    {
        public const int kFrames = 48;

        // Chains.
        public const int kHairChain = 0, kTailChain = 1, kSkirtChain = 2;

        // Constraints.
        public const int kFollow = 0, kTurn = 1, kScale = 2, kHoldByTwo = 3, kAim = 4, kLookAt = 5, kLoop = 6, kLoopBack = 7, kSecondOfHeld = 8, kSmooth = 9, kBlend = 10;

        // Nodes.
        private const int kHips = 0, kSpine = 1, kHead = 2, kHair = 3, kHeld = 9, kLoose = 10, kTail = 11, kHeldByTwo = 14, kAiming = 15, kLooking = 16;
        private const int kScaled = 17, kTurned = 18, kLooped = 19, kLoopedBack = 20, kFloor = 21, kSkirt = 22, kSmoothed = 25, kBlended = 26;

        private static readonly float3 kAimingPlace = new float3(0.3f, 0.4f, -0.2f);

        private readonly SimDescription _description = Describe();

        public StateScenario(bool useJobs)
        {
            Scene = new SimScene(_description, new float3(0.3f, -0.2f, 0.9f), useJobs);
            Block.JumpDistance = 2f;
            Block.SetChainIgnoresJumps(kHairChain, true);
            Block.SetChainIgnoresJumps(kTailChain, true);
        }

        public SimScene Scene { get; }

        public SimBlock Block => Scene.Block;

        // From and to are how many frames there were before and after. The result has every bit of the output of each frame.
        public List<uint[]> Run(int from, int to, bool withSettings = true)
        {
            var output = new List<uint[]>();
            for (int frame = from; frame < to; frame++)
            {
                if (withSettings) SetSettings(frame);
                SetInput(frame);
                output.Add(Finish(frame));
            }
            return output;
        }

        // The second half of a frame.
        public uint[] Finish(int frame)
        {
            Scene.Advance(Seconds(frame));
            return Output();
        }

        // Those of this frame, whatever they were before.
        public void SetSettings(int frame)
        {
            Hold(kHoldByTwo, frame >= 10 && frame < 18);
            Hold(kSmooth, frame >= 12 && frame < 20);
            Hold(kLoopBack, frame >= 30 && frame < 36);
            Block.SetConstraintActive(kSecondOfHeld, frame >= 15 && frame < 40);
            Block.SetConstraintWeight(kFollow, 0.6f + 0.3f * math.sin(frame));
            Block.SetChainActive(kTailChain, frame < 22 || frame >= 28);
            Block.SetColliderActive(0, frame % 11 != 5);
            if (frame == 30 || frame == 33) Block.Settle(kHairChain, 0.1f);
            Block.SetChainPaused(kSkirtChain, frame >= 12 && frame < 20);
            Block.SetWind(kHairChain, new ChainWind
            {
                Direction = new float3(1f, 0.2f, 0.5f), Strength = frame >= 8 && frame < 44 ? 0.3f + 0.2f * math.sin(frame) : 0f, Turbulence = 0.7f, GustSpeed = 1.3f
            });
        }

        // Most poses aren't set in every frame, so they have to stay. What only happens once is here too.
        public void SetInput(int frame)
        {
            float time = 0.1f * frame + 0.5f;
            var place = new float3(math.sin(time), 0.1f * time, 0f);

            // One jump.
            if (frame >= 20) place += new float3(7f, 0f, -3f);
            var hips = new LocalPose(place, quaternion.Euler(0.2f * math.sin(time), time, 0f), new float3(1f, 1.1f, 0.9f));
            Scene.SetInputWorld(kHips, WorldPose.Identity.Child(hips));
            if (frame == 4 || frame == 29) Scene.SetInputWorld(kFloor, WorldPose.Identity.Child(At(0f, -0.1f * frame, 0f)));
            if (frame % 3 == 0) Scene.SetInputLocal(kSpine, new LocalPose(new float3(0f, 0.2f, 0f), quaternion.Euler(0f, 0f, 0.4f * math.sin(2f * time)), 1f));

            // In some frames it is where the aiming one is, so there is no direction to aim at.
            bool noDirection = frame >= 24 && frame < 28;
            float3 loose = noDirection ? kAimingPlace : new float3(0.5f * math.cos(time), 1f, 0.4f * time);
            if (noDirection || frame % 4 != 2) Scene.SetInputLocal(kLoose, new LocalPose(loose, quaternion.Euler(time, 0.3f, 0f), 1f + 0.02f * frame));
            if (frame % 4 == 1 && !noDirection) Block.SetAnimatedParts(Block.NodeIndex(kLoose), PoseParts.Position);

            // It jumps by itself in frame 17, to a place that is far from its rest pose.
            if (frame % 7 == 3) Scene.SetInputLocal(kHeld, new LocalPose(new float3(0.1f, 0.2f, frame < 17 ? 0.01f * frame : 3f), quaternion.Euler(0f, time, 0f), 1f));
            if (frame < 30) Scene.SetInputLocal(kSkirt + 1, new LocalPose(new float3(0f, -0.1f, 0f), quaternion.Euler(0.3f * math.sin(5f * time), 0f, 0f), 1f));

            // Animated, and only sometimes with a new pose.
            if (frame % 5 == 1) Scene.SetInputLocal(kBlended, new LocalPose(new float3(0.1f * math.sin(3f * time), 0.1f, 0f), quaternion.Euler(0f, 0.5f * time, 0f), 1f));

            // Hands that hold on, move in some of the frames, and let go.
            if (frame == 6 || frame == 21) Scene.Grab(kHairChain, 6, Hand(time));
            if (frame % 3 != 1) Scene.MoveGrab(kHairChain, 6, Hand(time));
            if (frame == 16) Scene.ReleaseAndPose(kHairChain, 6);
            if (frame == 40) Scene.Release(kHairChain, 6);
            if (frame == 18) Scene.Grab(kTailChain, 13, Hand(time));
            if (frame == 33) Scene.ReleaseAll(kTailChain);

            // Poses that stay until they are cleared, also over a restart.
            if (frame == 2) Scene.SetPose(kTailChain, 12, quaternion.Euler(0.3f, 0f, 0.2f));
            if (frame == 38) Scene.ClearPose(kHairChain);

            // Pins that stay too, and let go of the bones again.
            if (frame == 7) Scene.SetPin(kTailChain, 12, 0.6f);
            if (frame == 11) Scene.SetPin(kHairChain, 4, 1f);
            if (frame == 27) Scene.SetPin(kHairChain, 4, 0.3f);
            if (frame == 35) Scene.ClearPins(kTailChain);

            if (frame == 9) Block.BringChain(kSkirtChain);
            if (frame == 26) Block.RestartChain(kHairChain);
            if (frame == 28)
            {
                // The tail is switched on again in this frame. One rotation isn't known.
                for (int i = 0; i < 3; i++)
                {
                    quaternion shown = i == 1 ? new quaternion(float.NaN, 0f, 0f, 0f) : quaternion.Euler(0.2f, 0.1f * i, 0.3f);
                    Scene.SetResumePose(kTailChain, i, new LocalPose(new float3(0f, -0.02f, -0.11f), shown, 1f));
                }
                Scene.ResumeChain(kTailChain);
            }
            if (frame == 32) Block.IgnoreMovement();
            if (frame == 13) Block.MoveOrigin(new float3(1.7f, 0.3f, -0.6f));
            if (frame == 31) Block.MoveOrigin(new float3(-4.1f, 0.7f, 2.3f));
        }

        // It moves with the hips, and some of the time it's too far away.
        private static float3 Hand(float time) => new float3(math.sin(time) + (time >= 2.5f ? 7f : 0f), 0.1f * time + 0.3f, (time >= 2.5f ? -3f : 0f) - 0.3f + 0.3f * math.cos(4f * time));

        public uint[] Output()
        {
            var bits = new List<uint>();
            for (int node = 0; node < _description.Nodes.Count; node++)
            {
                LocalPose local = Scene.GetOutputLocal(node);
                WorldPose world = Scene.GetOutputWorld(node);
                foreach (float3 part in new[] { local.Position, local.Scale, world.Position, world.Linear.c0, world.Linear.c1, world.Linear.c2, world.Mirror })
                    for (int i = 0; i < 3; i++) bits.Add(math.asuint(part[i]));
                foreach (quaternion rotation in new[] { local.Rotation, world.Rotation })
                    for (int i = 0; i < 4; i++) bits.Add(math.asuint(rotation.value[i]));
                bits.Add((uint)Scene.GetErrors(node));
            }
            return bits.ToArray();
        }

        public void Dispose() => Scene.Dispose();

        public static SimDescription Describe()
        {
            var description = new SimDescription();
            void Add(int node, int parent, LocalPose rest, bool worldInput = false, bool isVirtual = false)
            {
                if (node != description.Nodes.Count) throw new InvalidOperationException($"Node {node} is in the wrong place.");
                description.Nodes.Add(new NodeDescription { Parent = parent, Rest = rest, WorldInput = worldInput, Virtual = isVirtual });
            }
            Add(kHips, -1, LocalPose.Identity, worldInput: true);
            Add(kSpine, kHips, At(0f, 0.2f, 0f));
            Add(kHead, kSpine, At(0f, 0.3f, 0f));
            Add(kHair, kHead, At(0f, 0.1f, -0.1f));
            Add(4, kHair, At(0.02f, -0.1f, 0f));
            Add(5, 4, At(0f, -0.1f, 0.03f));
            Add(6, 5, At(0f, -0.1f, 0f));
            Add(7, 4, At(0.1f, -0.05f, 0f));
            Add(8, 6, At(0f, -0.1f, 0f), isVirtual: true);
            Add(kHeld, kSpine, At(0.1f, 0.2f, 0f));
            Add(kLoose, -1, At(1f, 1f, 1f));
            Add(kTail, kHeld, At(0f, -0.1f, 0f));
            Add(12, kTail, At(0f, 0f, -0.1f));
            Add(13, 12, At(0f, 0f, -0.1f));
            Add(kHeldByTwo, kSpine, At(0.2f, 0f, 0f));
            Add(kAiming, kSpine, new LocalPose(kAimingPlace, quaternion.Euler(0.1f, 0.2f, 0.3f), 1f));
            Add(kLooking, kHips, At(0f, 0.5f, 0f));
            Add(kScaled, kSpine, At(0f, 0.1f, 0.1f));
            Add(kTurned, 12, At(0.05f, 0f, 0f));
            Add(kLooped, kSpine, At(0.1f, 0f, 0.1f));
            Add(kLoopedBack, kSpine, At(0f, 0.1f, 0.2f));
            Add(kFloor, -1, LocalPose.Identity, worldInput: true);
            Add(kSkirt, kHips, At(0.1f, -0.1f, 0f));
            Add(23, kSkirt, At(0f, -0.1f, 0f));
            Add(24, 23, At(0f, -0.1f, 0f));
            Add(kSmoothed, kHeldByTwo, At(0f, 0.1f, 0f));
            Add(kBlended, kSpine, At(0f, 0.1f, 0f));

            description.Colliders.Add(new ColliderDescription
            {
                Node = kHead, Settings = new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.12f, Rotation = quaternion.identity }
            });
            description.Colliders.Add(new ColliderDescription { Node = kFloor, Settings = new ColliderSettings { Kind = ColliderKind.Plane, Rotation = quaternion.identity } });

            AddChain(description, new[] { kHair, 4, 5, 6, 7, 8 }, HairMotion(0.6f), BranchTurn.Average, 0, 1);
            var tail = new ChainMotion { Joints = Same(3, new JointSettings { ReturnStrength = 0.2f, Bounce = 0.7f, Gravity = 0.3f, GravityFalloff = 0.5f }) };
            AddChain(description, new[] { kTail, 12, 13 }, tail, BranchTurn.None, 1);
            var skirt = new ChainMotion { OnlyLocomotion = true, BonesAreAnimated = true, Joints = Same(3, new JointSettings { ReturnStrength = 0.3f, Bounce = 0.5f, Steadiness = 0.4f }) };
            AddChain(description, new[] { kSkirt, 23, 24 }, skirt, BranchTurn.None);

            AddConstraint(description, ConstraintKind.Position, kHeld, ConstraintOptions.None, 0.2f, 1f, kLoose);
            AddConstraint(description, ConstraintKind.Rotation, kTurned, ConstraintOptions.None, 0.1f, 1f, kHead, kLoose);
            AddConstraint(description, ConstraintKind.Scale, kScaled, ConstraintOptions.None, 0.15f, 1f, kLoose);
            AddConstraint(description, ConstraintKind.Parent, kHeldByTwo, ConstraintOptions.RebakeOnRelease, 0f, 1f, kLoose, kHead);
            AddConstraint(description, ConstraintKind.Aim, kAiming, ConstraintOptions.LocalSpace, 0f, 1f, kLoose);
            AddConstraint(description, ConstraintKind.LookAt, kLooking, ConstraintOptions.None, 0f, 1f, kSpine);
            AddConstraint(description, ConstraintKind.Position, kLooped, ConstraintOptions.None, 0f, 0.7f, kLoopedBack);
            AddConstraint(description, ConstraintKind.Position, kLoopedBack, ConstraintOptions.None, 0f, 0.8f, kLooped, kLoose);
            AddConstraint(description, ConstraintKind.Rotation, kHeld, ConstraintOptions.None, 0.3f, 1f, kHead);
            AddConstraint(description, ConstraintKind.Position, kSmoothed, ConstraintOptions.RebakeOnRelease, 0.05f, 1f, kHead);
            AddConstraint(description, ConstraintKind.Parent, kBlended, ConstraintOptions.TargetIsAnimated, 0.2f, 0.4f, kLoose);
            description.Constraints[kLookAt].UpNode = kLoose;
            description.Constraints[kLookAt].Settings.UpMode = UpMode.TowardNode;
            return description;
        }

        public static ChainMotion HairMotion(float bounce) => new ChainMotion
        {
            Advanced = true,
            Joints = Same(6, new JointSettings
            {
                ReturnStrength = 0.15f, Bounce = bounce, Stiffness = 0.1f, Gravity = 0.4f, Steadiness = 0.2f, StretchLimit = 0.5f, SquashLimit = 0.3f, StretchResponse = 0.6f, Wind = 0.8f,
                StartRadius = 0.02f, EndRadius = 0.02f, Limit = LimitSettings.FromDegrees(LimitKind.Cone, 70f, 0f, float3.zero)
            })
        };

        // Short and long frames, some of them without any step, one without any time and one with more steps than are allowed. The first
        // one has several, or it wouldn't matter that there is no frame before it.
        private static float Seconds(int frame) => frame == 0 ? 0.05f : frame == 37 ? 0f : frame == 16 ? 0.2f : new[] { 1f / 60f, 1f / 144f, 0.031f, 1f / 144f, 1f / 45f }[frame % 5];

        private static JointSettings[] Same(int count, JointSettings settings) => Enumerable.Repeat(settings, count).ToArray();

        private static LocalPose At(float x, float y, float z) => new LocalPose(new float3(x, y, z), quaternion.identity, 1f);

        private void Hold(int constraint, bool on)
        {
            ConstraintSettings settings = _description.Constraints[constraint].Settings;
            if (on) settings.Options |= ConstraintOptions.HoldInWorld;
            Block.SetConstraintSettings(constraint, settings);
        }

        private static void AddChain(SimDescription description, int[] nodes, ChainMotion motion, BranchTurn branchTurn, params int[] colliders)
        {
            var chain = new ChainDescription { Motion = motion, BranchTurn = branchTurn, LocomotionNode = kHips };
            chain.Nodes.AddRange(nodes);
            chain.Colliders.AddRange(colliders);
            description.Chains.Add(chain);
        }

        private static void AddConstraint(
            SimDescription description, ConstraintKind kind, int target, ConstraintOptions options, float smoothingSeconds, float weight, params int[] sources)
        {
            ConstraintSettings settings = ConstraintSettings.Default;
            settings.Options = options;
            settings.SmoothingSeconds = smoothingSeconds;
            settings.Rest = description.Nodes[target].Rest;
            settings.Offset = new LocalPose(new float3(0.03f, 0.02f, 0.01f), quaternion.Euler(0.05f, 0.1f, 0f), new float3(1.1f, 1f, 0.9f));
            var constraint = new ConstraintDescription { Kind = kind, Target = target, Settings = settings, Weight = weight };
            for (int i = 0; i < sources.Length; i++)
                constraint.Sources.Add(new SourceDescription(sources[i], 1f + i, new RigidTransform(quaternion.Euler(0.1f * i, 0f, 0.2f), new float3(0.05f, 0.1f * i, 0f))));
            description.Constraints.Add(constraint);
        }
    }
}
