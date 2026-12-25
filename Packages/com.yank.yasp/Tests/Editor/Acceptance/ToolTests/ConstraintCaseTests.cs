using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance.ToolTests
{
    // Constraints in the cases, alone and together with chains. ConstraintSwitchTests has the same numbers in a scene.
    public class ConstraintCaseTests
    {
        private const int kTop = 0;
        private const int kBody = 1;
        private const int kTarget = 2;
        private const int kSource = 3;
        private const int kOther = 4;
        private const float kStep = 1f / 60f;

        private const string kParams =
            "'active': true, 'weight': 1, 'space': 'world', 'smoothingSeconds': 0, 'holdInWorld': false, 'rebakeOnRelease': false, " +
            "'sources': [{ 'node': 3, 'weight': 1 }], 'restPosition': [0, 0, 0], 'positionAxes': [true, true, true], 'positionOffset': [0, 0, 0]";

        private static readonly float3 kOwn = new float3(1f, 2f, 3f);

        public enum Switch
        {
            Active,
            Component,
            ObjectAbove
        }

        // constraints.md, C14 and C19.
        [Test]
        public void OtherAxesKeepTheirOwnValue([Values] Switch way, [Values] bool rebuild)
        {
            CaseInput input = Input(12, kParams.Replace("[true, true, true]", "[true, false, false]"), kTarget);
            for (int frame = 0; frame < input.Frames; frame++) input.Driven[frame, 0] = At(kOwn * (1f + frame));
            input.Events = Events(way, 4, 8, rebuild ? 6 : -1);
            Trajectory poses = new SimulationSolver().Solve(input);
            for (int frame = 0; frame < input.Frames; frame++)
            {
                float3 expected = kOwn * (1f + frame);
                if (frame < 4 || frame >= 8) expected.x = 10f;
                PoseAssert.Near(expected, poses[frame, 0].pos, 1e-5f, $"Frame {frame}");
            }
        }

        // C14. The ones that are turned off later stay where the constraint has moved them.
        [Test]
        public void AxesThatAreTurnedOffStay([Values] bool rebuild)
        {
            CaseInput input = Input(8, kParams, kBody);
            string change = "'positionAxes': [true, false, false]";
            if (rebuild) change += ", 'sources': [{ 'node': 3, 'weight': 1 }, { 'node': 3, 'weight': 1 }]";
            input.Events = new[] { new CaseEvent { Frame = 4, Kind = CaseEventKind.Params, Component = 0, Params = Parse(change) } };
            Trajectory poses = new SimulationSolver().Solve(input);
            PoseAssert.Near(new float3(10f, 20f, 30f), poses[3, 0].pos, 1e-5f, "Before");
            foreach (int frame in new[] { 4, 7 }) PoseAssert.Near(new float3(10f, 20f, 30f), poses[frame, 0].pos, 1e-5f, $"Frame {frame}");
        }

        // C16 and C19. In the same place as before.
        [Test]
        public void HoldsTheTargetAgain([Values] Switch way, [Values] bool rebuild)
        {
            CaseInput input = Input(8, kParams.Replace("'holdInWorld': false", "'holdInWorld': true"), kBody);
            input.Driven[1, 0] = input.Driven[2, 0] = At(new float3(5f, 0f, 0f));
            input.Driven[6, 0] = input.Driven[7, 0] = At(new float3(0f, 9f, 0f));
            input.Events = Events(way, 2, 5, rebuild ? 4 : -1);
            Trajectory poses = new SimulationSolver().Solve(input);
            PoseAssert.Near(kOwn, poses[1, 0].pos, 1e-5f, "Held");
            PoseAssert.Near(new float3(-4f, 2f, 3f), poses[3, 0].pos, 1e-5f, "Off");
            foreach (int frame in new[] { 5, 6, 7 }) PoseAssert.Near(kOwn, poses[frame, 0].pos, 1e-5f, $"Frame {frame}");
        }

        // C15 and C19. The target stays where it was when it was switched off.
        [Test]
        public void SmoothingGoesOnWhenItIsOnAgain([Values] Switch way, [Values] bool rebuild)
        {
            CaseInput input = Input(30, kParams.Replace("'smoothingSeconds': 0", "'smoothingSeconds': 0.5"), kBody);
            input.Events = Events(way, 10, 16, rebuild ? 14 : -1);
            Trajectory poses = new SimulationSolver().Solve(input);
            for (int frame = 0; frame < input.Frames; frame++)
            {
                int steps = frame < 10 ? frame + 1 : math.max(frame - 5, 10);
                PoseAssert.Near(math.lerp(new float3(10f, 20f, 30f), kOwn, math.exp(-steps * kStep / 0.5f)), poses[frame, 0].pos, 1e-4f, $"Frame {frame}");
            }
        }

        // The same with a target that is animated, and stays at its own place for that. It starts from there when the constraint is on again.
        [Test]
        public void SmoothingOnAnAnimatedTarget([Values] Switch way, [Values] bool rebuild)
        {
            CaseInput input = Input(30, kParams.Replace("'smoothingSeconds': 0", "'smoothingSeconds': 0.5"), kTarget);
            for (int frame = 0; frame < input.Frames; frame++) input.Driven[frame, 0] = At(kOwn);
            input.Events = Events(way, 10, 16, rebuild ? 14 : -1);
            Trajectory poses = new SimulationSolver().Solve(input);
            for (int frame = 0; frame < input.Frames; frame++)
            {
                int steps = frame < 10 ? frame + 1 : math.max(frame - 15, 0);
                float left = math.exp(-steps * kStep / 0.5f);
                PoseAssert.Near(math.lerp(new float3(10f, 20f, 30f), kOwn, left), poses[frame, 0].pos, 1e-5f, $"Frame {frame}");
            }
        }

        // C15. The new parent is somewhere else, but nothing can be seen of that.
        [Test]
        public void SmoothingGoesOnBelowAnotherParent([Values(kTop, kOther, -1)] int parent)
        {
            CaseInput input = Input(30, kParams.Replace("'smoothingSeconds': 0", "'smoothingSeconds': 0.5"), kBody);
            for (int frame = 0; frame < input.Frames; frame++) input.Driven[frame, 0] = At(new float3(5f, 0f, 0f));
            input.Events = new[] { new CaseEvent { Frame = 10, Kind = CaseEventKind.Parent, Node = kTarget, Parent = parent, KeepWorld = true } };
            Trajectory poses = new SimulationSolver().Solve(input);
            for (int frame = 0; frame < input.Frames; frame++)
                PoseAssert.Near(math.lerp(new float3(10f, 20f, 30f), kOwn + new float3(5f, 0f, 0f), math.exp(-(frame + 1) * kStep / 0.5f)), poses[frame, 0].pos, 1e-4f, $"Frame {frame}");
        }

        // Only the object that the component is on counts.
        [Test]
        public void TheObjectOfTheTargetDoesNotCount()
        {
            CaseInput input = Input(4, kParams, kBody);
            input.Components[0].Node = kOther;
            input.Events = new[]
            {
                new CaseEvent { Frame = 0, Kind = CaseEventKind.NodeActive, Node = kBody },
                new CaseEvent { Frame = 2, Kind = CaseEventKind.NodeActive, Node = kOther }
            };
            for (int frame = 2; frame < 4; frame++) input.Driven[frame, 0] = At(new float3(0f, 1f, 0f));
            Trajectory poses = new SimulationSolver().Solve(input);
            PoseAssert.Near(new float3(10f, 20f, 30f), poses[1, 0].pos, 1e-5f, "On");
            PoseAssert.Near(new float3(10f, 21f, 30f), poses[3, 0].pos, 1e-5f, "Off");
        }

        // The tail of the user, see ConstrainedChainTests.
        [Test]
        public void AChainSwingsAroundWhatTheConstraintGives([Values] bool chainFirst)
        {
            CaseInput input = Tail(chainFirst);
            int root = input.Components[0].Target < 0 ? input.Components[0].Root : input.Components[0].Target;
            Trajectory poses = new SimulationSolver().Solve(input);

            int first = Array.IndexOf(input.ObservedNodes, root), end = input.ObservedNodes.Length - 1;
            float furthest = 0f;
            for (int frame = 0; frame < input.Frames; frame++)
            {
                LocalPose pose = input.Driven[frame, 0];
                PoseAssert.Near(pose.Position + new float3(0f, 0f, 0.5f), poses[frame, first].pos, 1e-5f, $"Frame {frame}");
                furthest = math.max(furthest, math.distance(poses[frame, end].pos, pose.Position + math.rotate(pose.Rotation, new float3(0f, -0.3f, 0.5f))));
            }
            Assert.Greater(furthest, 0.03f);
            PoseAssert.Near(input.Driven[input.Frames - 1, 0].Rotation, poses[input.Frames - 1, first].rot, 1e-4f, "At rest");
        }

        // The second source is in the same place, so nothing may be seen of it.
        [Test]
        public void ChainsCarryOnInAnotherSimulation()
        {
            CaseInput input = Tail(true);
            Trajectory expected = new SimulationSolver().Solve(input);
            int hips = input.DrivenNodes[0], same = input.Nodes.Length;
            input.Nodes = input.Nodes.Append(new NodeData { Name = "same", Parent = hips, Rest = LocalPose.Identity }).ToArray();
            string source = "{ 'node': " + same + ", 'weight': 1, 'positionOffset': [0, 0, 0.5], 'rotationOffsetDegrees': [0, 0, 0] }";
            input.Events = new[] { new CaseEvent { Frame = 20, Kind = CaseEventKind.Params, Component = 1, Params = Parse("'sources': [" + source + "]") } };
            Trajectory poses = new SimulationSolver().Solve(input);
            for (int frame = 0; frame < input.Frames; frame++)
                for (int bone = 0; bone < poses.Bones; bone++)
                {
                    PoseAssert.Near(expected[frame, bone].pos, poses[frame, bone].pos, 1e-5f, $"Frame {frame}, bone {bone}");
                    PoseAssert.Near(expected[frame, bone].rot, poses[frame, bone].rot, 1e-4f, $"Frame {frame}, bone {bone}");
                }
        }

        private static CaseInput Tail(bool chainFirst)
        {
            CaseInput input = Fake.Case(Fake.Frames(60), _ => 0).Input;
            int hips = input.Nodes.Length, root = input.Components[0].Root;
            input.Nodes = input.Nodes.Append(new NodeData { Name = "hips", Parent = -1, Rest = LocalPose.Identity }).ToArray();
            var constraint = new ComponentData
            {
                Type = "parentConstraint", Node = root, Root = -1, Target = root,
                Params = Json.Parse(("{ 'active': true, 'weight': 1, 'space': 'world', 'smoothingSeconds': 0, 'holdInWorld': false, 'rebakeOnRelease': false, " +
                    "'sources': [{ 'node': " + hips + ", 'weight': 1, 'positionOffset': [0, 0, 0.5], 'rotationOffsetDegrees': [0, 0, 0] }], 'restPosition': [0, 0, 0], " +
                    "'restRotationDegrees': [0, 0, 0], 'positionAxes': [true, true, true], 'rotationAxes': [true, true, true] }").Replace('\'', '"'), "params")
            };
            ComponentData chain = input.Components[0];
            chain.Params = SimulationSolverTests.PlainChain;
            input.Components = chainFirst ? new[] { chain, constraint } : new[] { constraint, chain };
            input.DrivenNodes = new[] { hips };
            for (int frame = 0; frame < input.Frames; frame++) input.Driven[frame, 0] = HipsAt(math.min(frame, 40));
            return input;
        }

        private static LocalPose HipsAt(float frame) => new LocalPose(new float3(0.01f * frame, 0f, 0f), quaternion.RotateZ(0.03f * frame), 1f);

        // Both the new parent and the source are known only now, so another simulation takes over.
        [Test]
        public void TargetsAndSourcesCanBeChanged()
        {
            CaseInput input = Input(8, kParams, kBody);
            input.Events = new[]
            {
                new CaseEvent { Frame = 2, Kind = CaseEventKind.Params, Component = 0, Params = Parse("'sources': [{ 'node': 4, 'weight': 1 }]") },
                new CaseEvent { Frame = 4, Kind = CaseEventKind.Parent, Node = kOther, Parent = kSource },
                new CaseEvent { Frame = 6, Kind = CaseEventKind.Parent, Node = kTarget, Parent = kSource }
            };
            Trajectory poses = new SimulationSolver().Solve(input);
            PoseAssert.Near(new float3(10f, 20f, 30f), poses[1, 0].pos, 1e-5f, "The first source");
            PoseAssert.Near(new float3(0f, 0f, 7f), poses[3, 0].pos, 1e-5f, "The second one");
            PoseAssert.Near(new float3(10f, 20f, 37f), poses[5, 0].pos, 1e-5f, "Where that went");
            PoseAssert.Near(new float3(10f, 20f, 37f), poses[7, 0].pos, 1e-5f, "With another parent");
        }

        // A target at (1, 2, 3) below the body. The source is at the top.
        private static CaseInput Input(int frames, string parameters, int driven)
        {
            NodeData Node(string name, int parent, float3 place) => new NodeData { Name = name, Parent = parent, Rest = At(place) };
            var input = new CaseInput
            {
                ParamsRevision = 1,
                Nodes = new[] { Node("top", -1, 0f), Node("body", kTop, 0f), Node("target", kBody, kOwn), Node("source", -1, new float3(10f, 20f, 30f)), Node("other", -1, new float3(0f, 0f, 7f)) },
                Components = new[] { new ComponentData { Type = "positionConstraint", Node = kTarget, Root = -1, Target = kTarget, Params = Parse(parameters) } },
                DeltaTimes = Enumerable.Repeat(kStep, frames).ToArray(),
                DrivenNodes = new[] { driven },
                ObservedNodes = new[] { kTarget },
                Driven = new LocalPose[frames, 1]
            };
            for (int frame = 0; frame < frames; frame++) input.Driven[frame, 0] = input.Nodes[driven].Rest;
            return input;
        }

        private static CaseEvent[] Events(Switch way, int off, int on, int rebuild)
        {
            CaseEvent Turn(int frame, bool value) => way switch
            {
                Switch.Active => new CaseEvent { Frame = frame, Kind = CaseEventKind.Params, Component = 0, Params = Parse("'active': " + (value ? "true" : "false")) },
                Switch.Component => new CaseEvent { Frame = frame, Kind = CaseEventKind.ComponentEnabled, Component = 0, On = value },
                _ => new CaseEvent { Frame = frame, Kind = CaseEventKind.NodeActive, Node = kBody, On = value }
            };
            var events = new List<CaseEvent> { Turn(off, false) };
            // Another source in the same place.
            if (rebuild >= 0) events.Add(new CaseEvent { Frame = rebuild, Kind = CaseEventKind.Params, Component = 0, Params = Parse("'sources': [{ 'node': 3, 'weight': 1 }, { 'node': 3, 'weight': 1 }]") });
            events.Add(Turn(on, true));
            return events.ToArray();
        }

        private static LocalPose At(float3 place) => new LocalPose(place, quaternion.identity, 1f);

        private static Json Parse(string json) => Json.Parse("{ " + json.Replace('\'', '"') + " }", "params");
    }
}
