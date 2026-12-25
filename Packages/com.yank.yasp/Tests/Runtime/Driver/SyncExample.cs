using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp.Tests.Driver
{
    // An example for multiplayer: what one computer sends so that the others show the same hands and poses on a chain. YASP sends nothing
    // itself. The computer that owns the character reads a message after every simulation, and the others apply the last one that they
    // got before their next simulation. How it gets there is up to the multiplayer framework. The chain needs the same Can Be Grabbed and
    // Can Be Posed everywhere.
    [Serializable]
    public sealed class ChainMessage
    {
        public List<HeldJoint> Held = new List<HeldJoint>();
        public ChainPose Pose = new ChainPose();
    }

    [Serializable]
    public struct HeldJoint
    {
        // The place of the bone in YaspChain.GetBones.
        public int Bone;
        public bool AtTip;

        // Relative to the character, so that it is right wherever the character is shown.
        public Vector3 Position;
    }

    public sealed class ChainSync
    {
        private readonly YaspChain _chain;
        private readonly List<Transform> _bones = new List<Transform>();
        private readonly List<ChainGrab> _grabs = new List<ChainGrab>();

        public ChainSync(YaspChain chain) => _chain = chain;

        private Transform Character => _chain.transform.root;

        // On the computer that owns the character, for example in YaspSimulation.AfterSimulate.
        public ChainMessage Read()
        {
            var message = new ChainMessage { Pose = _chain.CapturePose() };
            _chain.GetBones(_bones);
            _chain.GetGrabs(_grabs);
            foreach (ChainGrab grab in _grabs)
            {
                message.Held.Add(new HeldJoint
                {
                    Bone = _bones.IndexOf(grab.Bone),
                    AtTip = grab.AtTip,
                    Position = Character.InverseTransformPoint(grab.Position)
                });
            }
            return message;
        }

        // On the other computers, before their next simulation, for example in LateUpdate.
        public void Apply(ChainMessage message)
        {
            _chain.GetBones(_bones);
            _chain.GetGrabs(_grabs);

            // Letting go comes first, so that a pose that the owner left behind can come after it.
            foreach (ChainGrab grab in _grabs)
                if (!message.Held.Exists(held => Holds(grab, held))) grab.Release();
            if (!IsSame(_chain.CapturePose(), message.Pose)) _chain.ApplyPose(message.Pose);

            foreach (HeldJoint held in message.Held)
            {
                if (held.Bone < 0 || held.Bone >= _bones.Count) continue;
                Vector3 position = Character.TransformPoint(held.Position);
                ChainGrab grab = _grabs.Find(other => other.IsHeld && Holds(other, held));
                if (grab != null) grab.MoveTo(position);
                else _chain.Grab(_bones[held.Bone], position, held.AtTip);
            }
        }

        private bool Holds(ChainGrab grab, HeldJoint held) =>
            held.Bone >= 0 && held.Bone < _bones.Count && grab.Bone == _bones[held.Bone] && grab.AtTip == held.AtTip;

        private static bool IsSame(ChainPose a, ChainPose b)
        {
            if (a.Bones.Count != b.Bones.Count) return false;
            for (int i = 0; i < a.Bones.Count; i++)
                if (a.Bones[i].Bone != b.Bones[i].Bone || a.Bones[i].Rotation != b.Bones[i].Rotation) return false;
            return true;
        }
    }
}
