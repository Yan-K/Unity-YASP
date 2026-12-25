using System.ComponentModel;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace YanK.Yasp.TimelineSample
{
    /// <summary>
    /// When the Timeline passes this marker, all chains below a <see cref="YaspMarkerReceiver"/> go back into the pose they swing
    /// around, without motion, as for a cut: see <see cref="YaspChain.ResetMotion"/>. Put it on the track of a character, which sends it
    /// to the object that the track is bound to, or on the markers at the top of the Timeline, which go to the Playable Director.
    /// With Settle Seconds, the chains then move where they are for that long, before the frame is shown: see <see cref="YaspChain.Settle"/>.
    /// </summary>
    [DisplayName("YASP Reset Motion")]
    public sealed class ResetMotionMarker : Marker, INotification
    {
        [SerializeField, Min(0f)]
        [Tooltip("After the reset, the chains move where they are for this long, before the frame is shown. 0: off")]
        private float settleSeconds;

        PropertyName INotification.id => default;

        /// <summary>How long the chains move where they are after the reset, before the frame is shown. 0: not at all.</summary>
        public float SettleSeconds
        {
            get => settleSeconds;
            set => settleSeconds = Mathf.Max(0f, value);
        }

        /// <summary>What the marker does to each chain.</summary>
        public void Apply(YaspChain chain)
        {
            chain.ResetMotion();
            if (settleSeconds > 0f) chain.Settle(settleSeconds);
        }
    }
}
