using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Components
{
    // A character with something of every kind, for tests of YaspDescription.
    public abstract class DescriptionFixture : SceneFixture
    {
        private protected const float kFrame = 1f / 60f;

        private protected sealed class Character
        {
            public Transform Body;
            public Transform Head;
            public Transform[] Hair;
            public Transform Hand;
            public Transform Hat;
            public Transform Eye;

            public YaspChain Chain;

            // In the list of the chain, and global.
            public YaspCollider Ball;
            public YaspCollider Palm;

            public YaspParentConstraint Parent;
            public YaspAimConstraint Aim;

            public Transform[] All;
            public LocalPose[] Rest;

            public void TakeRest()
            {
                All = Body.GetComponentsInChildren<Transform>(true);
                Rest = ReadPoses();
            }

            public LocalPose[] ReadPoses() => Array.ConvertAll(All, PreviewPoses.Read);

            public void PutBack()
            {
                for (int i = 0; i < All.Length; i++) PreviewPoses.Write(All[i], Rest[i]);
            }

            // The animation. Everything that it doesn't move is in its rest pose.
            public void Pose(float seconds)
            {
                PutBack();
                Body.localPosition = new Vector3(0.4f * math.sin(5f * seconds), 0f, 0.1f * seconds);
                Body.localRotation = quaternion.RotateY(math.sin(3f * seconds));
                Head.localRotation = math.mul(quaternion.RotateZ(1.4f), quaternion.RotateX(0.5f * math.sin(7f * seconds)));
                Hand.localPosition = new Vector3(-0.35f + 0.25f * math.sin(4f * seconds), 1.2f + 0.2f * math.cos(4f * seconds), 0f);
                Hand.localScale = Vector3.one * (1f + 0.3f * math.sin(6f * seconds));
            }

            // Of another character that is made the same way.
            public Func<Transform, Transform> CopyIn(Character copy)
            {
                Dictionary<Transform, Transform> copies = All.Zip(copy.All, (from, to) => (from, to)).ToDictionary(pair => pair.from, pair => pair.to);
                return obj => copies.TryGetValue(obj, out Transform to) ? to : null;
            }
        }

        private protected Character NewCharacter(bool hasComponents = true, Transform parent = null)
        {
            var character = new Character { Body = New("Body", parent) };
            character.Head = New("Head", character.Body);
            character.Head.localPosition = new Vector3(0f, 1.5f, 0f);

            // Sideways, so that gravity can bend it.
            character.Head.localRotation = quaternion.RotateZ(1.4f);
            character.Hair = NewLine(character.Head, "Hair 1", "Hair 2", "Hair 3", "Hair 4");
            foreach (Transform bone in character.Hair) bone.localPosition = new Vector3(0f, 0.2f, 0f);
            character.Hair[1].localRotation = quaternion.RotateX(0.3f);
            character.Hand = New("Hand", character.Body);
            character.Hand.localPosition = new Vector3(-0.35f, 1.2f, 0f);
            character.Hat = New("Hat", character.Body);
            character.Hat.localPosition = new Vector3(0.3f, 0.2f, 0.1f);
            character.Eye = New("Eye", character.Head);
            if (hasComponents) AddComponents(character);
            character.TakeRest();
            return character;
        }

        private static void AddComponents(Character character)
        {
            YaspChain chain = character.Chain = character.Hair[0].gameObject.AddComponent<YaspChain>();
            chain.Gravity = 0.6f;
            chain.Sway = 0.8f;
            chain.ReturnStrength = 0.1f;
            chain.Radius = 0.03f;
            chain.TipOffset = new Vector3(0f, 0.1f, 0f);
            chain.SettleSeconds = 0.2f;
            character.Ball = character.Head.gameObject.AddComponent<YaspCollider>();
            character.Ball.Radius = 0.12f;
            character.Ball.Position = new Vector3(-0.15f, 0.3f, 0f);
            chain.Colliders = new[] { character.Ball };
            character.Palm = character.Hand.gameObject.AddComponent<YaspCollider>();
            character.Palm.Radius = 0.15f;
            character.Palm.IsGlobal = true;
            character.Parent = character.Hat.gameObject.AddComponent<YaspParentConstraint>();
            character.Parent.Sources.Add(new ConstraintSource(character.Hair[3], 0.5f));
            character.Parent.Sources.Add(new ConstraintSource(character.Hand, 0.5f));
            character.Parent.SmoothingSeconds = 0.1f;
            character.Aim = character.Eye.gameObject.AddComponent<YaspAimConstraint>();
            character.Aim.Sources.Add(new ConstraintSource(character.Hand));
        }

        // What a tool keeps of a frame, so that it doesn't need the scene again: for each node a local pose or one in the world.
        private protected sealed class FrameInput
        {
            public LocalPose[] Local;
            public WorldPose[] World;
        }

        private protected static FrameInput ReadFrame(YaspDescription description)
        {
            var input = new FrameInput { Local = new LocalPose[description.Nodes.Count], World = new WorldPose[description.Nodes.Count] };
            for (int i = 0; i < description.Nodes.Count; i++)
            {
                Transform obj = description.Nodes[i];
                if (obj == null) continue;
                if (description.Simulation.Nodes[i].WorldInput) input.World[i] = WorldPose.FromMatrix(obj.localToWorldMatrix, obj.rotation);
                else input.Local[i] = PreviewPoses.Read(obj);
            }
            return input;
        }

        // At the end, the character is in its rest pose again.
        private protected static List<FrameInput> Record(YaspDescription description, Character character, int frames, float frameSeconds = kFrame)
        {
            var inputs = new List<FrameInput>();
            for (int frame = 0; frame < frames; frame++)
            {
                character.Pose(frame * frameSeconds);
                inputs.Add(ReadFrame(description));
            }
            character.PutBack();
            return inputs;
        }

        // Without anything of the scene, as on another thread.
        private protected static void SetInput(YaspDescription description, SimScene scene, FrameInput input)
        {
            for (int i = 0; i < input.Local.Length; i++)
            {
                if (description.Simulation.Nodes[i].WorldInput) scene.SetInputWorld(i, input.World[i]);
                else description.SetInput(scene, i, input.Local[i]);
            }
        }

        // Everything that a frame shows, bit by bit.
        private protected static uint[] Output(SimScene scene, int nodes)
        {
            var bits = new List<uint>();
            void Add(float4 value)
            {
                for (int i = 0; i < 4; i++) bits.Add(math.asuint(value[i]));
            }
            for (int i = 0; i < nodes; i++)
            {
                LocalPose local = scene.GetOutputLocal(i);
                WorldPose world = scene.GetOutputWorld(i);
                Add(new float4(local.Position, 0f));
                Add(local.Rotation.value);
                Add(new float4(local.Scale, 0f));
                Add(new float4(world.Position, 0f));
                Add(world.Rotation.value);
                foreach (float3 axis in new[] { world.Linear.c0, world.Linear.c1, world.Linear.c2 }) Add(new float4(axis, 0f));
            }
            return bits.ToArray();
        }

        private protected static uint[] RunFrame(YaspDescription description, SimScene scene, FrameInput input, float frameSeconds = kFrame)
        {
            SetInput(description, scene, input);
            scene.Advance(frameSeconds);
            return Output(scene, description.Nodes.Count);
        }
    }
}
