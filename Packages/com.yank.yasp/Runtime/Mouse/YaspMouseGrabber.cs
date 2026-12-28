using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
#if YASP_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace YanK.Yasp
{
    /// <summary>
    /// Pulls bones with the mouse in Play Mode. Put it on a camera. Drag with the left button: the bone moves on a plane that faces the
    /// camera. Click the right button while dragging to let go and keep the shape: see <see cref="ChainGrab.ReleaseAndPose"/>. Only chains
    /// that <see cref="YaspChain.CanBeGrabbed"/> count, also those of other characters. Clicks on UI don't pull bones: see
    /// <see cref="IgnoreUI"/>.
    /// </summary>
    /// <remarks>
    /// It reads the mouse of the Input System package if the project uses that, and the Input Manager otherwise. The camera and the mouse
    /// count where they are in the same frame, after LateUpdate.
    /// </remarks>
    [AddComponentMenu("YASP/YASP Mouse Grabber")]
    [RequireComponent(typeof(Camera))]
    [NoAutoStaticsCleanup]
    public sealed class YaspMouseGrabber : MonoBehaviour, IHand
    {
        private static readonly Func<Vector2, bool> s_IsOverUi = UiUnderMouse.Contains;

        [SerializeField, Tooltip("Clicks on UI don't pull bones")]
        private bool ignoreUI = true;

        private readonly ScreenDrag _drag = new ScreenDrag();
        private readonly MouseClicks _clicks = new MouseClicks();
        private Camera _camera;
        private Hands _hands;

        /// <summary>What the mouse holds now. Null if nothing.</summary>
        public ChainGrab Held => _drag.Grab;

        /// <summary>
        /// Whether a click on UI doesn't pull a bone. UI is what the EventSystem of the Unity UI package sends clicks to: Canvases, and
        /// UI Toolkit panels while the scene has an EventSystem. Once a bone is held, it follows the mouse over UI too. Without that
        /// package or an EventSystem, every click counts.
        /// </summary>
        public bool IgnoreUI
        {
            get => ignoreUI;
            set => ignoreUI = value;
        }

        // What decides whether a click goes to UI instead. Null: every click counts.
        internal Func<Vector2, bool> UiCheck => ignoreUI ? s_IsOverUi : null;

        private void OnEnable()
        {
            _camera = GetComponent<Camera>();
            _hands = (YaspSimulation.StartDriver() as SimulationDriver)?.Hands;
            _hands?.Add(this);
        }

        private void OnDisable()
        {
            _drag.End(false);
            _hands?.Remove(this);
            _hands = null;
            _clicks.Forget();
        }

        void IHand.Prepare(Hands hands)
        {
            if (_camera == null) return;
            if (!ReadMouse(out Vector2 position, out bool left, out bool right))
            {
                // It can be unplugged while it drags a bone.
                _drag.End(false);
                _clicks.Forget();
                return;
            }
            Ray ray = _camera.ScreenPointToRay(position);
            switch (_clicks.Next(left, right, Held != null, position, UiCheck))
            {
                case MouseClicks.Step.Begin:
                    ScreenDrag.PixelSize(_camera.orthographic, _camera.fieldOfView, _camera.orthographicSize, _camera.pixelHeight, out float size, out float growth);
                    _drag.Begin(hands, ray, _camera.transform.forward, size, growth);
                    break;
                case MouseClicks.Step.Move:
                    _drag.Move(ray);
                    break;
                case MouseClicks.Step.Release:
                    _drag.End(false);
                    break;
                case MouseClicks.Step.Pose:
                    _drag.End(true);
                    break;
            }
        }

        // False if there is no mouse.
        private static bool ReadMouse(out Vector2 position, out bool left, out bool right)
        {
#if YASP_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                position = mouse.position.ReadValue();
                left = mouse.leftButton.isPressed;
                right = mouse.rightButton.isPressed;
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            position = Input.mousePosition;
            left = Input.GetMouseButton(0);
            right = Input.GetMouseButton(1);
            return Input.mousePresent;
#else
            position = default;
            left = right = false;
            return false;
#endif
        }
    }
}
