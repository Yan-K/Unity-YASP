using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // The bones of one chain, as the simulation sees them.
    internal sealed class ChainShape
    {
        private readonly YaspChain _chain;

        // What this was made from.
        private readonly Transform _subject;
        private readonly bool _isPartOfCharacter;
        private readonly bool _isFromNewerVersion;
        private readonly bool _excludeOtherChains;
        private readonly BranchMode _branchMode;
        private readonly bool _hasTips;
        private readonly Transform[] _ignored;
        // Empty if the other chains make no difference.
        private readonly (YaspChain Chain, Transform Subject)[] _character;
        private readonly int[] _childCounts;
        // How many of the bones hang from each one.
        private readonly int[] _joints;
        // Those of all bones, one bone after the other.
        private readonly Transform[] _children;

        private readonly Transform[] _bones;
        private readonly int[] _parents;
        private readonly LocalPose[] _rest;
        private readonly Vector3[] _positions;

        // With no bones there is nothing to draw.
        public ChainShape(YaspChain chain, (YaspChain, Transform)[] character,
            List<Transform> bones, List<int> parents, List<LocalPose> rest, CurvePosition[] curvePositions)
        {
            _chain = chain;
            _subject = chain.Subject;
            _isPartOfCharacter = IsPartOfCharacter();
            _isFromNewerVersion = chain.IsFromNewerVersion;
            _excludeOtherChains = chain.ExcludeOtherChains;
            _character = _excludeOtherChains ? character : Array.Empty<(YaspChain, Transform)>();
            _branchMode = chain.BranchMode;
            _hasTips = chain.TipOffset != Vector3.zero;
            _ignored = new Transform[chain.Ignored.Count];
            for (int i = 0; i < _ignored.Length; i++) _ignored[i] = chain.Ignored[i];

            _bones = bones.ToArray();
            _parents = parents.ToArray();
            _rest = rest.ToArray();
            CurvePositions = curvePositions;
            _positions = new Vector3[Count];
            _childCounts = new int[Count];
            _joints = new int[Count];

            FirstChild = new int[Count];
            for (int i = 0; i < Count; i++)
            {
                FirstChild[i] = -1;
                int parent = _parents[i];
                if (parent < 0) continue;
                _joints[parent]++;
                if (FirstChild[parent] < 0) FirstChild[parent] = i;
            }

            var own = new HashSet<Transform>();
            foreach (Transform bone in _bones)
                if (bone != null) own.Add(bone);
            var children = new List<Transform>();
            var excluded = new List<Transform>();
            for (int i = 0; i < Count; i++)
            {
                if (IsTip(i)) continue;
                _childCounts[i] = _bones[i].childCount;
                for (int c = 0; c < _childCounts[i]; c++)
                {
                    Transform child = _bones[i].GetChild(c);
                    children.Add(child);
                    if (!own.Contains(child)) excluded.Add(child);
                }
            }
            _children = children.ToArray();
            Excluded = excluded.ToArray();
        }

        public YaspChain Chain => _chain;

        public int Count => _bones.Length;

        // Where each bone is on the curves of the settings.
        public CurvePosition[] CurvePositions { get; }

        // -1 for the last ones.
        public int[] FirstChild { get; }

        // Objects below a bone that aren't part of the chain. Not those further down.
        public Transform[] Excluded { get; }

        // From the last ReadPositions.
        public Vector3[] Positions => _positions;

        // The point at the end of a last bone, which has no object.
        public bool IsTip(int index) => _bones[index] is null;

        public Transform Bone(int index) => _bones[index];

        public int Parent(int index) => _parents[index];

        // How much larger the bone is than the radius of the setting (collision.md, C4).
        public float Scale(int index) => math.cmax(math.abs(YaspSceneView.Shown(_bones[index]).lossyScale));

        // The one whose bone ends here. For the root, itself.
        public int BoneTo(int index) => Math.Max(_parents[index], 0);

        // Whether the simulation turns it.
        public bool Turns(int index) => YanK.Yasp.CurvePositions.HasBone(_joints[index], _branchMode);

        // Nothing below it, or only the tip.
        public bool IsLast(int index) => !IsTip(index) && (FirstChild[index] < 0 || IsTip(FirstChild[index]));

        // False if the scene isn't the same any more. Checked every time, as no event covers everything that scripts can do.
        public bool IsCurrent()
        {
            // Undo brings back a deleted chain as a new object that counts as equal to the old one.
            if (_chain == null) return false;
            if (_chain.Subject != _subject || IsPartOfCharacter() != _isPartOfCharacter || _chain.IsFromNewerVersion != _isFromNewerVersion) return false;
            if (_chain.ExcludeOtherChains != _excludeOtherChains || _chain.BranchMode != _branchMode ||
                (_chain.TipOffset != Vector3.zero) != _hasTips || _chain.Ignored.Count != _ignored.Length) return false;
            for (int i = 0; i < _ignored.Length; i++)
                if (!ReferenceEquals(_chain.Ignored[i], _ignored[i])) return false;
            foreach ((YaspChain other, Transform subject) in _character)
                if (other == null || other.Subject != subject) return false;
            int next = 0;
            for (int i = 0; i < Count; i++)
            {
                if (IsTip(i)) continue;
                if (_bones[i] == null || _bones[i].childCount != _childCounts[i]) return false;
                // The order matters too: a bone points at its first child.
                for (int c = 0; c < _childCounts[i]; c++)
                    if (!ReferenceEquals(_bones[i].GetChild(c), _children[next++])) return false;
            }
            return true;
        }

        // Whether these are still all chains that can take bones away from this one. Slower than IsCurrent, so not for every repaint.
        public bool HasAllChains(HashSet<YaspChain> chains)
        {
            if (!_excludeOtherChains) return true;
            if (chains.Count != _character.Length) return false;
            foreach ((YaspChain other, _) in _character)
                if (!chains.Contains(other)) return false;
            return true;
        }

        private bool IsPartOfCharacter() => _subject != null && _subject.IsChildOf(_chain.transform.root);

        public void ReadPositions()
        {
            for (int i = 0; i < Count; i++)
                _positions[i] = IsTip(i) ? YaspSceneView.Shown(_bones[_parents[i]]).TransformPoint(_chain.TipOffset) : YaspSceneView.Shown(_bones[i]).position;
        }

        // Where the bone would be in its rest pose, below its parent as it is shown now. Outside of Play Mode only the preview moves the
        // bones away from it, and the user can change it. The driver has to hand its rest poses to ChainShapes, or this takes the
        // pose that the bones had when they were drawn first.
        public LocalPose RestPose(int index, out WorldPose parent)
        {
            Transform bone = _bones[index];
            parent = bone.parent == null ? WorldPose.Identity : PlacedFrame.Pose(YaspSceneView.Shown(bone.parent));
            return Application.isPlaying ? _rest[index] : CharacterPreview.instance.ReadOriginal(bone);
        }
    }
}
