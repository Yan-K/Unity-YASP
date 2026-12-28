using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // Something that grabs by itself, right before every simulation: YaspGrabber and YaspMouseGrabber.
    internal interface IHand
    {
        void Prepare(Hands hands);
    }

    internal enum GrabEvent
    {
        Grabbed,
        Released,
        Posed,
        PoseCleared
    }

    // Everything that holds or poses chains in one simulation: the one of the scene, or a preview. This is where grabs and poses are kept,
    // by their bones, so they outlive the blocks. A change reaches the block of the chain at once. Prepare catches up before every frame with
    // blocks that were built again, and with chains that had none yet.
    internal sealed class Hands
    {
        private struct Event
        {
            public GrabEvent Kind;
            public YaspChain Chain;
            public ChainGrab Grab;
        }

        // The rotations are those of SimBlock.TryGetPose.
        private sealed class Pose
        {
            public readonly Dictionary<Transform, quaternion> Bones = new Dictionary<Transform, quaternion>();

            // From ApplyPose before the chain had a block.
            public ChainPose Waiting;

            // Where the bones were posed last. Another block may not have them.
            public LiveBlock Block;

            // Whether the chain had any of these bones when this last looked.
            public bool WasPosed;
        }

        // A bone that one of the searches found.
        public struct Found
        {
            public LiveBlock Block;
            public int Chain;
            public FoundBone Bone;
        }

        private readonly Func<YaspChain, LiveBlock> _findBlock;
        private readonly Action<List<LiveBlock>> _listBlocks;
        private readonly bool _sendsEvents;

        // Those that are held, in the order they were grabbed.
        private readonly List<ChainGrab> _grabs = new List<ChainGrab>();
        private readonly Dictionary<YaspChain, Pose> _poses = new Dictionary<YaspChain, Pose>();
        private readonly List<IHand> _hands = new List<IHand>();
        private readonly List<Event> _events = new List<Event>();

        // Only used within one method, but kept so that they don't have to be allocated again.
        private readonly List<Event> _sending = new List<Event>();
        private readonly List<LiveBlock> _blocks = new List<LiveBlock>();
        private readonly List<Transform> _bones = new List<Transform>();
        private readonly List<int> _nodes = new List<int>();
        private readonly List<YaspChain> _chains = new List<YaspChain>();

        // FindBlock: null if the chain has none. Events: whether the chains hear about anything, which the preview doesn't want.
        public Hands(Func<YaspChain, LiveBlock> findBlock, Action<List<LiveBlock>> listBlocks, bool sendsEvents)
        {
            _findBlock = findBlock;
            _listBlocks = listBlocks;
            _sendsEvents = sendsEvents;
        }

        // Also grab chains without Can Be Grabbed. Only for the preview: in the scene, the chain says whether it can be.
        public bool TakesAll { get; set; }

        public void Add(IHand hand)
        {
            if (!_hands.Contains(hand)) _hands.Add(hand);
        }

        public void Remove(IHand hand) => _hands.Remove(hand);

        // Before every frame, once the blocks are built.
        public void Prepare()
        {
            for (int i = 0; i < _hands.Count; i++) _hands[i].Prepare(this);
            for (int i = _grabs.Count - 1; i >= 0; i--)
            {
                ChainGrab grab = _grabs[i];
                // One that was off from the start can be held: see TryFind.
                bool wasActive = grab.WasActive;
                grab.WasActive = IsActive(grab.Bone);
                if (!CanHold(grab) || (wasActive && !grab.WasActive)) End(grab, false);
                else if (!grab.Block.Sim.MoveGrab(grab.ChainIndex, grab.Node, grab.Position)) grab.Block.Sim.Grab(grab.ChainIndex, grab.Node, grab.Position);
            }
            if (_poses.Count == 0) return;
            _chains.AddRange(_poses.Keys);
            foreach (YaspChain chain in _chains) KeepPose(chain, _poses[chain]);
            _chains.Clear();
        }

        // After the frame, when the bones are where it put them.
        public void SendEvents()
        {
            if (_events.Count == 0) return;
            _sending.AddRange(_events);
            _events.Clear();
            foreach (Event sent in _sending)
            {
                try
                {
                    sent.Chain.Send(sent.Kind, sent.Grab);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, sent.Chain);
                }
            }
            _sending.Clear();
        }

        // Whether SendEvents has anything to send.
        public bool HasEvents => _events.Count > 0;

        // Nothing is held or posed any more, and nobody hears about it. The hands stay. Keeps events: what has happened before is still sent.
        public void Clear(bool keepsEvents = false)
        {
            foreach (ChainGrab grab in _grabs) grab.IsHeld = false;
            _grabs.Clear();
            _poses.Clear();
            if (!keepsEvents) _events.Clear();
        }

        // Only another hand can take the same joint: the last one holds it. Null if the chain doesn't have the bone.
        public ChainGrab Grab(YaspChain chain, Transform bone, bool atTip, Vector3 position)
        {
            var grab = new ChainGrab(this, chain, bone, atTip, position) { WasActive = IsActive(bone) };
            if (Find(grab) && grab.Node < 0) return null;
            _grabs.Add(grab);
            for (int i = _grabs.Count - 2; i >= 0; i--)
                if (_grabs[i].Holds(chain, bone, atTip)) End(_grabs[i], false);
            Queue(GrabEvent.Grabbed, chain, grab);
            if (CanHold(grab) && !grab.Block.Sim.MoveGrab(grab.ChainIndex, grab.Node, position)) grab.Block.Sim.Grab(grab.ChainIndex, grab.Node, position);
            return grab;
        }

        // The closest bone of a chain that can be grabbed, as it was shown last: see SimBlock.TryFindBone. Direction zero: around a point.
        // Reach: how far its surface can be from there, and how much further for each meter along the ray. Hand: chains that move it are left out.
        // Bones whose object is switched off count too.
        public bool TryFind(Vector3 origin, Vector3 direction, float reach, float reachPerMeter, Transform hand, out Found found)
        {
            found = default;
            bool any = false;
            _blocks.Clear();
            _listBlocks(_blocks);
            foreach (LiveBlock block in _blocks)
            {
                for (int i = 0; i < block.ChainCount; i++)
                {
                    if (!block.IsRunning(i) || !CanBeGrabbedBy(hand, block.ChainAt(i))) continue;
                    FoundBone bone;
                    bool hit = direction == Vector3.zero
                        ? block.Sim.TryFindBone(i, origin, float.PositiveInfinity, out bone)
                        : block.Sim.TryFindBoneOnRay(i, origin, direction, float.PositiveInfinity, out bone);
                    if (!hit || !(bone.Outside <= reach + reachPerMeter * bone.Depth) || (any && !bone.IsCloserThan(found.Bone))) continue;
                    found = new Found { Block = block, Chain = i, Bone = bone };
                    any = true;
                }
            }
            _blocks.Clear();
            return any;
        }

        // Whether TryFind could find anything at all.
        public bool HasGrabbable()
        {
            bool any = false;
            _blocks.Clear();
            _listBlocks(_blocks);
            foreach (LiveBlock block in _blocks)
                for (int i = 0; i < block.ChainCount && !any; i++) any = block.IsRunning(i) && CanBeGrabbed(block.ChainAt(i));
            _blocks.Clear();
            return any;
        }

        // Whether TryFind leaves out a chain only because it was switched on after the last frame. It can find that after the next one.
        public bool HasStarting(Transform hand)
        {
            bool any = false;
            _blocks.Clear();
            _listBlocks(_blocks);
            foreach (LiveBlock block in _blocks)
                for (int i = 0; i < block.ChainCount && !any; i++) any = block.IsStarting(i) && CanBeGrabbedBy(hand, block.ChainAt(i));
            _blocks.Clear();
            return any;
        }

        // The joint stays where it is shown now.
        public ChainGrab Grab(in Found found)
        {
            if (!found.Block.Describe(found.Chain, found.Bone.Node, out Transform bone, out bool atTip)) return null;
            Vector3 position = found.Block.Sim.GetOutputWorld(found.Bone.Node).Position;
            return Grab(found.Block.ChainAt(found.Chain), bone, atTip, position);
        }

        public bool TryGrab(Vector3 origin, Vector3 direction, float reach, float reachPerMeter, Transform hand, out ChainGrab grab, out Vector3 place)
        {
            grab = null;
            place = default;
            if (!TryFind(origin, direction, reach, reachPerMeter, hand, out Found found)) return false;
            grab = Grab(found);
            place = found.Bone.Place;
            return grab != null;
        }

        public void Move(ChainGrab grab)
        {
            if (Find(grab) && grab.Node >= 0) grab.Block.Sim.MoveGrab(grab.ChainIndex, grab.Node, grab.Position);
        }

        public void Release(ChainGrab grab, bool pose)
        {
            if (grab.IsHeld) End(grab, pose);
        }

        public bool IsGrabbed(YaspChain chain)
        {
            foreach (ChainGrab grab in _grabs)
                if (ReferenceEquals(grab.Chain, chain)) return true;
            return false;
        }

        public void GetGrabs(YaspChain chain, List<ChainGrab> grabs)
        {
            grabs.Clear();
            foreach (ChainGrab grab in _grabs)
                if (ReferenceEquals(grab.Chain, chain)) grabs.Add(grab);
        }

        // Bones that the chain has lost don't count, but they are kept in case that they come back.
        public bool IsPosed(YaspChain chain)
        {
            if (!_poses.TryGetValue(chain, out Pose pose)) return false;
            if (pose.Waiting != null) return pose.Waiting.Bones.Count > 0;
            LiveBlock block = _findBlock(chain);
            int index = block != null ? block.IndexOf(chain) : -1;
            if (index < 0) return false;
            // A new block gets the pose in the next Prepare.
            return block == pose.Block ? block.Sim.IsPosed(index) : pose.Bones.Count > 0;
        }

        public ChainPose CapturePose(YaspChain chain)
        {
            var captured = new ChainPose();
            if (!_poses.TryGetValue(chain, out Pose pose)) return captured;
            if (pose.Waiting != null)
            {
                captured.Bones.AddRange(pose.Waiting.Bones);
                return captured;
            }
            LiveBlock block = _findBlock(chain);
            int index = block != null ? block.IndexOf(chain) : -1;
            if (index < 0) return captured;
            block.ListBones(index, _bones, _nodes);
            for (int i = 0; i < _bones.Count; i++)
                if (pose.Bones.TryGetValue(_bones[i], out quaternion rotation)) captured.Bones.Add(new BonePose { Bone = i, Rotation = rotation });
            return captured;
        }

        // Replaces the whole pose. Bones that the chain doesn't have are left out.
        public void ApplyPose(YaspChain chain, ChainPose pose)
        {
            foreach (BonePose bone in pose.Bones)
            {
                float4 value = ((quaternion)bone.Rotation).value;
                float length = math.length(value);
                if (!(length > 1e-6f && length < float.PositiveInfinity)) throw new ArgumentException("A rotation has NaN, infinity or no length.", nameof(pose));
            }
            bool wasPosed = IsPosed(chain);
            LiveBlock block = _findBlock(chain);
            int index = block != null ? block.IndexOf(chain) : -1;
            if (index >= 0) Apply(chain, block, index, pose);
            else
            {
                Pose waiting = Posed(chain);
                waiting.Bones.Clear();
                waiting.Waiting = new ChainPose();
                waiting.Waiting.Bones.AddRange(pose.Bones);
                waiting.WasPosed = true;
            }
            if (IsPosed(chain)) Queue(GrabEvent.Posed, chain, null);
            else
            {
                _poses.Remove(chain);
                if (wasPosed) Queue(GrabEvent.PoseCleared, chain, null);
            }
        }

        // The bones swing back, not at once.
        public void ClearPose(YaspChain chain)
        {
            bool wasPosed = IsPosed(chain);
            _poses.Remove(chain);
            LiveBlock block = _findBlock(chain);
            int index = block != null ? block.IndexOf(chain) : -1;
            if (index >= 0) block.Sim.ClearPose(index);
            if (wasPosed) Queue(GrabEvent.PoseCleared, chain, null);
        }

        // A chain that is switched off lets go of everything. Reset: it also loses its pose.
        public void Disabled(YaspChain chain, bool reset)
        {
            for (int i = _grabs.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_grabs[i].Chain, chain)) End(_grabs[i], false);
            if (reset) ClearPose(chain);
        }

        // For a chain that was deleted.
        public void Forget(YaspChain chain)
        {
            for (int i = _grabs.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_grabs[i].Chain, chain)) End(_grabs[i], false);
            _poses.Remove(chain);
        }

        private void End(ChainGrab grab, bool pose)
        {
            grab.IsHeld = false;
            _grabs.Remove(grab);
            Queue(GrabEvent.Released, grab.Chain, grab);
            if (!Find(grab) || grab.Node < 0) return;
            SimBlock sim = grab.Block.Sim;
            if (pose && grab.Chain != null && grab.Chain.CanBePosed && sim.ReleaseAndPose(grab.ChainIndex, grab.Node))
            {
                Copy(grab.Chain, grab.Block, grab.ChainIndex);
                // Nothing is above the root that could keep its shape.
                if (IsPosed(grab.Chain)) Queue(GrabEvent.Posed, grab.Chain, null);
            }
            // Another hand that took the joint over holds it from where it is.
            else if (!IsHeldByAnother(grab)) sim.Release(grab.ChainIndex, grab.Node);
        }

        private bool IsHeldByAnother(ChainGrab grab)
        {
            foreach (ChainGrab other in _grabs)
                if (other.Holds(grab.Chain, grab.Bone, grab.AtTip)) return true;
            return false;
        }

        private bool CanBeGrabbed(YaspChain chain) => chain != null && chain.IsRunning && (chain.CanBeGrabbed || TakesAll) && !chain.IsFromNewerVersion;

        // Hand: null if it isn't an object. One that the chain moves would follow itself.
        private bool CanBeGrabbedBy(Transform hand, YaspChain chain) =>
            CanBeGrabbed(chain) && !(hand != null && chain.Subject != null && hand.IsChildOf(chain.Subject));

        private static bool IsActive(Transform bone) => bone != null && bone.gameObject.activeInHierarchy;

        private bool CanHold(ChainGrab grab) => CanBeGrabbed(grab.Chain) && grab.Bone != null && Find(grab) && grab.Node >= 0;

        // Whether the chain has a block. Node is -1 if that doesn't have the bone.
        private bool Find(ChainGrab grab)
        {
            LiveBlock block = grab.Chain is null ? null : _findBlock(grab.Chain);
            if (block == null) return false;
            if (block == grab.Block) return grab.ChainIndex >= 0;
            grab.Block = block;
            grab.ChainIndex = block.IndexOf(grab.Chain);
            grab.Node = grab.ChainIndex >= 0 ? block.FindNode(grab.ChainIndex, grab.Bone, grab.AtTip) : -1;
            return grab.ChainIndex >= 0;
        }

        private Pose Posed(YaspChain chain)
        {
            if (!_poses.TryGetValue(chain, out Pose pose)) _poses.Add(chain, pose = new Pose());
            return pose;
        }

        private void Apply(YaspChain chain, LiveBlock block, int index, ChainPose pose)
        {
            block.Sim.ClearPose(index);
            block.ListBones(index, _bones, _nodes);
            foreach (BonePose bone in pose.Bones)
                if (bone.Bone >= 0 && bone.Bone < _nodes.Count) block.Sim.SetPose(index, _nodes[bone.Bone], bone.Rotation);
            Copy(chain, block, index);
        }

        // What the block has now.
        private void Copy(YaspChain chain, LiveBlock block, int index)
        {
            Pose pose = Posed(chain);
            pose.Bones.Clear();
            pose.Waiting = null;
            pose.Block = block;
            block.ListBones(index, _bones, _nodes);
            for (int i = 0; i < _nodes.Count; i++)
                if (block.Sim.TryGetPose(index, _nodes[i], out quaternion rotation)) pose.Bones[_bones[i]] = rotation;
            pose.WasPosed = pose.Bones.Count > 0;
            if (!pose.WasPosed) _poses.Remove(chain);
        }

        // A block that was built again keeps what it can, but a chain that starts again, for example after its root got another parent, has
        // lost its pose. When none of the posed bones are left, the pose is cleared. A chain without anything to move isn't in any block.
        private void KeepPose(YaspChain chain, Pose pose)
        {
            if (chain == null)
            {
                _poses.Remove(chain);
                return;
            }
            LiveBlock block = _findBlock(chain);
            if (block != null && block == pose.Block) return;
            int index = block != null ? block.IndexOf(chain) : -1;
            bool wasPosed = pose.WasPosed;
            if (pose.Waiting != null)
            {
                if (index < 0) return;
                Apply(chain, block, index, pose.Waiting);
            }
            else if (index < 0) pose.WasPosed = false;
            else
            {
                pose.Block = block;
                foreach (KeyValuePair<Transform, quaternion> bone in pose.Bones)
                {
                    int node = bone.Key != null ? block.FindNode(index, bone.Key, false) : -1;
                    if (node >= 0 && !block.Sim.TryGetPose(index, node, out _)) block.Sim.SetPose(index, node, bone.Value);
                }
                pose.WasPosed = block.Sim.IsPosed(index);
            }
            // Without its root, all of the chain was deleted. Nobody hears about its pose then, like when the component is deleted.
            if (wasPosed && !pose.WasPosed && chain.Subject != null) Queue(GrabEvent.PoseCleared, chain, null);
        }

        private void Queue(GrabEvent kind, YaspChain chain, ChainGrab grab)
        {
            if (_sendsEvents) _events.Add(new Event { Kind = kind, Chain = chain, Grab = grab });
        }
    }
}
