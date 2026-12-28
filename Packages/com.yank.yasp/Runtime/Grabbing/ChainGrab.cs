using System;
using UnityEngine;

namespace YanK.Yasp
{
    /// <summary>
    /// A hand that holds a joint of a chain, from <see cref="YaspSimulation.TryGrab(Vector3, float, out ChainGrab)"/>,
    /// <see cref="YaspChain.Grab"/> or a <see cref="YaspGrabber"/>. In every simulation the joint goes to <see cref="Position"/>, and takes
    /// the bones above it along as far as they reach. Everything below it hangs from it. How fast is <see cref="YaspChain.GrabFollow"/>.
    /// </summary>
    /// <remarks>
    /// The joint is known by its bone, so the hand holds on when the chain is built again, or the bone gets another parent. It lets go by
    /// itself when another hand takes the same joint, when the chain or the bone is switched off or deleted, and when
    /// <see cref="YaspChain.CanBeGrabbed"/> is switched off.
    /// </remarks>
    public sealed class ChainGrab
    {
        private readonly Hands _hands;

        internal ChainGrab(Hands hands, YaspChain chain, Transform bone, bool atTip, Vector3 position)
        {
            _hands = hands;
            Chain = chain;
            Bone = bone;
            AtTip = atTip;
            Position = position;
            IsHeld = true;
        }

        /// <summary>The chain that is held.</summary>
        public YaspChain Chain { get; }

        /// <summary>The bone whose place is held. With <see cref="AtTip"/>, the end of this bone instead.</summary>
        public Transform Bone { get; }

        /// <summary>Whether the end of a last bone is held, which <see cref="YaspChain.TipOffset"/> gives it, instead of the place of the bone itself.</summary>
        public bool AtTip { get; }

        /// <summary>Where the joint goes, in world space.</summary>
        public Vector3 Position { get; private set; }

        /// <summary>Whether the joint is still held. False for good once it is let go.</summary>
        public bool IsHeld { get; internal set; }

        // Where the chain was found last time: see Hands.Find.
        internal LiveBlock Block;
        internal int ChainIndex = -1;
        internal int Node = -1;

        // Whether the bone was switched on when Hands last looked.
        internal bool WasActive;

        /// <summary>Where the joint goes from the next simulation on, in world space. Nothing happens once it is let go.</summary>
        /// <exception cref="ArgumentException">The position has NaN or infinity.</exception>
        public void MoveTo(Vector3 position)
        {
            if (!(float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z)))
                throw new ArgumentException("The position has NaN or infinity.", nameof(position));
            if (!IsHeld) return;
            Position = position;
            _hands.Move(this);
        }

        /// <summary>Lets go. The bones go on with the speed that they have, and swing back.</summary>
        public void Release() => _hands.Release(this, false);

        /// <summary>
        /// Lets go, and the bones from the root to the joint keep the shape that they have now. They swing around it from then on, and gravity
        /// doesn't pull them, until <see cref="YaspChain.ClearPose"/>. Without <see cref="YaspChain.CanBePosed"/> this is
        /// <see cref="Release"/>.
        /// </summary>
        public void ReleaseAndPose() => _hands.Release(this, true);

        internal bool Holds(YaspChain chain, Transform bone, bool atTip) =>
            IsHeld && ReferenceEquals(Chain, chain) && ReferenceEquals(Bone, bone) && AtTip == atTip;
    }
}
