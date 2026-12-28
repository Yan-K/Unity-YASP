using System;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>
    /// Writes the <see cref="ChainOutputs"/> of a chain to parameters of an Animator, after every simulation: the numbers to Float
    /// parameters, whether it is grabbed or posed to Bool ones. The Animator has already run by then, so it uses them in the next frame.
    /// <para>
    /// Parameters that don't exist, have another type or are controlled by an animation curve are left out. While this is switched off, or
    /// the Animator can't take any values, nothing is written and the parameters keep what they have.
    /// </para>
    /// </summary>
    [AddComponentMenu("YASP/YASP Animator Output")]
    public sealed class YaspAnimatorOutput : MonoBehaviour, IVersionedData
    {
        private const int kDataVersion = 1;

        // No parameter. Names that aren't empty never have this id in practice.
        private const int kNone = 0;

        [SerializeField, HideInInspector, NotKeyable] private int dataVersion = kDataVersion;

        [SerializeField, NotKeyable, Tooltip("The chain to read")]
        private YaspChain chain;

        [SerializeField, NotKeyable, Tooltip("The Animator to write to")]
        private Animator animator;

        [SerializeField, Tooltip("Gets how far the end of the chain has turned. 0: not at all, 1: it points the opposite way. Empty: not written")]
        private string angleParameter = "";

        [SerializeField, Tooltip("Gets how much the chain is stretched. 0: not at all, 1: as far as it can. Empty: not written")]
        private string stretchParameter = "";

        [SerializeField, Tooltip("Gets how much the chain is squashed. 0: not at all, 1: as far as it can. Empty: not written")]
        private string squashParameter = "";

        [SerializeField, Tooltip("Gets whether a hand holds the chain. Empty: not written")]
        private string grabbedParameter = "";

        [SerializeField, Tooltip("Gets whether bones of the chain swing around a pose. Empty: not written")]
        private string posedParameter = "";

        // The controller that the ids belong to. Null: look for them again.
        private RuntimeAnimatorController _controller;
        private int _parameterCount;
        private int _angle;
        private int _stretch;
        private int _squash;
        private int _grabbed;
        private int _posed;

        /// <summary>Whether a newer version of YASP saved this component. It does nothing then, and can't be changed.</summary>
        public bool IsFromNewerVersion => dataVersion > kDataVersion;

        /// <summary>The chain to read. Without one, all values are 0.</summary>
        public YaspChain Chain
        {
            get => chain;
            set => Set(ref chain, value);
        }

        /// <summary>
        /// The Animator to write to. It can be on any object. It needs a controller of its own: if only playables drive it, read
        /// <see cref="YaspChain.Outputs"/> in <see cref="YaspSimulation.AfterSimulate"/> instead.
        /// </summary>
        public Animator Animator
        {
            get => animator;
            set => Set(ref animator, value);
        }

        /// <summary>Name of the parameter for <see cref="ChainOutputs.Angle"/>. Empty: it isn't written.</summary>
        public string AngleParameter
        {
            get => angleParameter;
            set => Set(ref angleParameter, value ?? "");
        }

        /// <summary>Name of the parameter for <see cref="ChainOutputs.Stretch"/>. Empty: it isn't written.</summary>
        public string StretchParameter
        {
            get => stretchParameter;
            set => Set(ref stretchParameter, value ?? "");
        }

        /// <summary>Name of the parameter for <see cref="ChainOutputs.Squash"/>. Empty: it isn't written.</summary>
        public string SquashParameter
        {
            get => squashParameter;
            set => Set(ref squashParameter, value ?? "");
        }

        /// <summary>Name of the Bool parameter for <see cref="ChainOutputs.IsGrabbed"/>. Empty: it isn't written.</summary>
        public string GrabbedParameter
        {
            get => grabbedParameter;
            set => Set(ref grabbedParameter, value ?? "");
        }

        /// <summary>Name of the Bool parameter for <see cref="ChainOutputs.IsPosed"/>. Empty: it isn't written.</summary>
        public string PosedParameter
        {
            get => posedParameter;
            set => Set(ref posedParameter, value ?? "");
        }

        int IVersionedData.DataVersion
        {
            get => dataVersion;
            set => dataVersion = value;
        }

        int IVersionedData.CurrentDataVersion => kDataVersion;

        // Names are looked up only once. In the editor, parameters can get other names while the scene plays.
        internal void ForgetParameters() => _controller = null;

        // Nothing here allocates, unless the parameters have to be looked up.
        internal void Write()
        {
            if (!FindParameters()) return;
            ChainOutputs outputs = chain != null ? chain.Outputs : default;
            if (_angle != kNone) animator.SetFloat(_angle, outputs.Angle);
            if (_stretch != kNone) animator.SetFloat(_stretch, outputs.Stretch);
            if (_squash != kNone) animator.SetFloat(_squash, outputs.Squash);
            if (_grabbed != kNone) animator.SetBool(_grabbed, outputs.IsGrabbed);
            if (_posed != kNone) animator.SetBool(_posed, outputs.IsPosed);
        }

        private void OnEnable() => YaspSimulation.AfterSimulate += Write;

        private void OnDisable() => YaspSimulation.AfterSimulate -= Write;

        private void OnValidate() => ForgetParameters();

        // When somebody adds the component in the editor.
        private void Reset()
        {
            TryGetComponent(out chain);
            animator = GetComponentInParent<Animator>(true);
        }

        // False if there is nothing to write. Unity logs a warning for every value that an Animator can't take, so this has to find
        // out before. An Animator only has its parameters while it is initialized, which it isn't when its object is inactive.
        private bool FindParameters()
        {
            if (IsFromNewerVersion || animator == null || !animator.isInitialized) return false;
            RuntimeAnimatorController controller = animator.runtimeAnimatorController;
            if (controller == null) return false;
            int count = animator.parameterCount;
            if (_controller != controller || _parameterCount != count)
            {
                _controller = controller;
                _parameterCount = count;
                _angle = _stretch = _squash = _grabbed = _posed = kNone;
                foreach (AnimatorControllerParameter parameter in animator.parameters)
                {
                    if (parameter.type == AnimatorControllerParameterType.Bool)
                    {
                        if (parameter.name == grabbedParameter) _grabbed = parameter.nameHash;
                        if (parameter.name == posedParameter) _posed = parameter.nameHash;
                    }
                    // Animations can write to a parameter too, and then nothing else can.
                    if (parameter.type != AnimatorControllerParameterType.Float || animator.IsParameterControlledByCurve(parameter.nameHash)) continue;
                    if (parameter.name == angleParameter) _angle = parameter.nameHash;
                    if (parameter.name == stretchParameter) _stretch = parameter.nameHash;
                    if (parameter.name == squashParameter) _squash = parameter.nameHash;
                }
            }
            return _angle != kNone || _stretch != kNone || _squash != kNone || _grabbed != kNone || _posed != kNone;
        }

        private void Set<T>(ref T field, T value)
        {
            if (IsFromNewerVersion) throw new InvalidOperationException($"{name} was saved by a newer version of YASP, so it can't be changed.");
            field = value;
            ForgetParameters();
        }
    }
}
