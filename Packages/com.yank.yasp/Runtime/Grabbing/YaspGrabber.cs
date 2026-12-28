using System;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>
    /// Holds the closest bone of a chain while <see cref="Grabbing"/> is on, for example on a hand. Only chains that
    /// <see cref="YaspChain.CanBeGrabbed"/> count, also those of other characters, but not those that move this object.
    /// </summary>
    /// <remarks>
    /// It grabs when Grabbing is switched on, and only then: a bone that comes close later isn't taken. The joint keeps its place relative
    /// to this object, so turning the hand turns it too. Where this object is counts in the same frame, after the Animator and LateUpdate.
    /// </remarks>
    [AddComponentMenu("YASP/YASP Grabber")]
    public sealed class YaspGrabber : MonoBehaviour, IVersionedData, IHand
    {
        private const int kDataVersion = 1;

        [SerializeField, HideInInspector, NotKeyable] private int dataVersion = kDataVersion;

        [SerializeField, Min(0f), Tooltip("How far from this object the surface of a bone can be, in meters")]
        private float radius = 0.1f;

        [SerializeField, Tooltip("Holds the closest bone while this is on")]
        private bool grabbing;

        private Hands _hands;
        private ChainGrab _held;

        // Where the held joint is, in the space of this object.
        private Vector3 _offset;

        // When the last simulation looked.
        private bool _wasGrabbing;
        private bool _poses;

        /// <summary>Whether a newer version of YASP saved this component. It does nothing then, and can't be changed.</summary>
        public bool IsFromNewerVersion => dataVersion > kDataVersion;

        /// <summary>How far from this object the surface of a bone can be when it grabs, in meters in the world.</summary>
        public float Radius
        {
            get => radius;
            set
            {
                CheckVersion();
                radius = SettingRange.Limit(value, 0f);
            }
        }

        /// <summary>Holds the closest bone while this is on. Switching it on grabs at the next simulation, switching it off lets go.</summary>
        public bool Grabbing
        {
            get => grabbing;
            set
            {
                CheckVersion();
                grabbing = value;
                _poses = false;
            }
        }

        /// <summary>What it holds now. Null if nothing.</summary>
        public ChainGrab Held => _held != null && _held.IsHeld ? _held : null;

        /// <summary>The same as switching <see cref="Grabbing"/> on, for events in the Inspector.</summary>
        public void Grab() => Grabbing = true;

        /// <summary>The same as switching <see cref="Grabbing"/> off.</summary>
        public void Release() => Grabbing = false;

        /// <summary>Switches <see cref="Grabbing"/> off, and the bones keep their shape: see <see cref="ChainGrab.ReleaseAndPose"/>.</summary>
        public void ReleaseAndPose()
        {
            CheckVersion();
            grabbing = false;
            _poses = true;
        }

        int IVersionedData.DataVersion
        {
            get => dataVersion;
            set => dataVersion = value;
        }

        int IVersionedData.CurrentDataVersion => kDataVersion;

        private void OnEnable()
        {
            _hands = (YaspSimulation.StartDriver() as SimulationDriver)?.Hands;
            _hands?.Add(this);
        }

        private void OnDisable()
        {
            Held?.Release();
            _held = null;
            _wasGrabbing = false;
            _hands?.Remove(this);
            _hands = null;
        }

        private void OnValidate()
        {
            if (!IsFromNewerVersion) radius = SettingRange.Limit(radius, 0f);
        }

        // For everything that changes a setting.
        private void CheckVersion()
        {
            if (IsFromNewerVersion) throw new InvalidOperationException($"{name} was saved by a newer version of YASP, so it can't be changed.");
        }

        void IHand.Prepare(Hands hands)
        {
            if (IsFromNewerVersion) return;
            bool starts = grabbing && !_wasGrabbing;
            if (!grabbing && _wasGrabbing && Held != null)
            {
                if (_poses) Held.ReleaseAndPose();
                else Held.Release();
            }
            _wasGrabbing = grabbing;
            _poses = false;
            if (starts)
            {
                if (hands.TryGrab(transform.position, Vector3.zero, radius, 0f, transform, out ChainGrab held, out _))
                {
                    _held = held;
                    _offset = transform.InverseTransformPoint(held.Position);
                }
                // The same animation can switch on a chain and Grabbing. The next frame knows where its bones are, so it starts then.
                else if (hands.HasStarting(transform)) _wasGrabbing = false;
            }
            if (Held == null) return;
            Vector3 place = transform.TransformPoint(_offset);
            if (float.IsFinite(place.x) && float.IsFinite(place.y) && float.IsFinite(place.z)) Held.MoveTo(place);
        }
    }
}
