using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;

namespace YanK.Yasp.TimelineSample
{
    /// <summary>
    /// Does what the <see cref="ResetMotionMarker"/>s of a Timeline say to all chains on this object and below it, also those that are
    /// switched off. Put it on the object that the track is bound to, such as the Animator of a character, or on the Playable Director
    /// for markers at the top of the Timeline.
    /// </summary>
    [AddComponentMenu("YASP/Samples/YASP Marker Receiver")]
    public sealed class YaspMarkerReceiver : MonoBehaviour, INotificationReceiver
    {
        private readonly List<YaspChain> _chains = new List<YaspChain>();

        /// <summary>Called by the Timeline.</summary>
        public void OnNotify(Playable origin, INotification notification, object context)
        {
            if (!(notification is ResetMotionMarker marker)) return;
            GetComponentsInChildren(true, _chains);
            foreach (YaspChain chain in _chains) marker.Apply(chain);
            _chains.Clear();
        }
    }
}
