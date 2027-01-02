using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>Makes a bone and everything below it sway, such as hair, a skirt or a tail.</summary>
    /// <remarks>
    /// The rest pose is the one that the bones have when the chain is switched on for the first time. Once an Animator has moved them, that
    /// is the animated pose. So add chains before that, or while the bones are in the pose that they should swing around.
    /// </remarks>
    [AddComponentMenu("YASP/YASP Chain")]
    public sealed class YaspChain : YaspComponent
    {
        private const int kDataVersion = 1;

        [SerializeField, NotKeyable, Tooltip("First bone of the chain. Empty: this object")]
        private Transform root;

        [SerializeField, Tooltip("Bones to leave out, with everything below them")]
        private List<Transform> ignored = new List<Transform>();

        [SerializeField, NotKeyable, Tooltip("Leave out bones that belong to another chain further down")]
        private bool excludeOtherChains = true;

        [SerializeField, NotKeyable, Tooltip("Where the last bones end, in their local space. Zero: they have no length, so they don't move")]
        private Vector3 tipOffset;

        [SerializeField, NotKeyable, Tooltip("What a bone does when it has more than one child")]
        private BranchMode branchMode;

        [SerializeField, Tooltip("What the bones collide with")]
        private List<YaspCollider> colliders = new List<YaspCollider>();

        [SerializeField, NotKeyable, Tooltip("Also collide with every YASP Collider in the scene that is Global")]
        private bool useGlobalColliders = true;

        [SerializeField] private ChainSettings settings = ChainSettings.Default;

        [SerializeField, NotKeyable, Tooltip("Swing around the animated pose instead of the rest pose")]
        private bool bonesAreAnimated;

        [SerializeField, NotKeyable, Tooltip("Read the settings again every frame, for animations that change them")]
        private bool settingsAreAnimated;

        [SerializeField, NotKeyable, Tooltip("Put bones back into their rest pose when this is switched off. Off: they stop where they are, and swing back when it is switched on again")]
        private bool resetOnDisable;

        [SerializeField, NotKeyable, Tooltip("The bones come along when something above them teleports, and nothing swings because of it")]
        private bool detectTeleports = true;

        [SerializeField, NotKeyable, Min(0f), Tooltip("Faster than this is a teleport, in meters per second")]
        private float teleportSpeed = 30f;

        [SerializeField, NotKeyable, Range(0f, 10f), Tooltip("When the chain is switched on, it first moves this long where it is, before it is shown. 0: off")]
        private float settleSeconds;

        [SerializeField, NotKeyable, Tooltip("Stop moving the bones while no renderer of the character has been seen for half a second")]
        private bool pauseWhenInvisible;

        [SerializeField, NotKeyable, Tooltip("A car, an elevator or anything else that the character rides on. Its own movement doesn't swing the bones")]
        private Transform movementBase;

        [SerializeField, Tooltip("YASP Grabbers, the mouse and scripts can hold its bones, also those of other characters")]
        private bool canBeGrabbed;

        [SerializeField, Tooltip("The bones keep the shape that a hand leaves them in when it lets go with Release And Pose")]
        private bool canBePosed;

        private ChainOutputs _outputs;

        // Asked for by Settle, until the next simulation.
        private float _settle;

        // What SetPin has set, without those at 0. Also for bones that the chain doesn't have now. Null until something is pinned.
        private Dictionary<Transform, float> _pins;

        // Has newer values than _outputs. Null once they have been read.
        private ChainOutputReader _outputReader;

        /// <summary>The first bone of the chain. Null: the object of this component.</summary>
        /// <remarks>
        /// When this is set on a chain that is switched on, the rest pose of the new bones is the one they have at the next simulation,
        /// which comes after the Animator. To keep the pose from before that, add the chain to an object that is switched off, and
        /// switch it on when everything is set.
        /// </remarks>
        public Transform Root
        {
            get => root;
            set => SetReference(ref root, value, ComponentChanges.References);
        }

        /// <summary>Bones to leave out, with everything below them. Setting it copies the list.</summary>
        public IReadOnlyList<Transform> Ignored
        {
            get => ignored;
            set => SetReferences(ignored, value, ComponentChanges.References);
        }

        /// <summary>Whether to leave out bones that belong to another chain further down. If not, both chains move them.</summary>
        public bool ExcludeOtherChains
        {
            get => excludeOtherChains;
            set => SetReference(ref excludeOtherChains, value, ComponentChanges.References);
        }

        /// <summary>
        /// Where the last bones end, in their local space. With zero they have no length, so they don't move. A chain of only one
        /// bone needs it.
        /// </summary>
        public Vector3 TipOffset
        {
            get => tipOffset;
            set => SetReference(ref tipOffset, SettingRange.Limit(value), ComponentChanges.References);
        }

        /// <summary>What a bone does when it has more than one child.</summary>
        public BranchMode BranchMode
        {
            get => branchMode;
            set => SetReference(ref branchMode, value, ComponentChanges.References);
        }

        /// <summary>What the bones collide with. Setting it copies the list.</summary>
        public IReadOnlyList<YaspCollider> Colliders
        {
            get => colliders;
            set => SetReferences(colliders, value, ComponentChanges.References);
        }

        /// <summary>
        /// Whether the bones also collide with every collider in the scene that is <see cref="YaspCollider.IsGlobal"/>, except for those on the
        /// bones themselves. It is on from the start.
        /// </summary>
        public bool UseGlobalColliders
        {
            get => useGlobalColliders;
            set => SetReference(ref useGlobalColliders, value, ComponentChanges.References);
        }

        /// <inheritdoc cref="ChainSettings.Model"/>
        public BehaviourModel Model
        {
            get => settings.Model;
            set => EditSettings().Model = value;
        }

        /// <inheritdoc cref="ChainSettings.MotionMode"/>
        public MotionMode MotionMode
        {
            get => settings.MotionMode;
            set => EditSettings().MotionMode = value;
        }

        /// <inheritdoc cref="ChainSettings.ReturnStrength"/>
        public CurveValue ReturnStrength
        {
            get => settings.ReturnStrength;
            set => EditSettings().ReturnStrength = value;
        }

        /// <inheritdoc cref="ChainSettings.Sway"/>
        public CurveValue Sway
        {
            get => settings.Sway;
            set => EditSettings().Sway = value;
        }

        /// <inheritdoc cref="ChainSettings.Inertia"/>
        public CurveValue Inertia
        {
            get => settings.Inertia;
            set => EditSettings().Inertia = value;
        }

        /// <inheritdoc cref="ChainSettings.Stiffness"/>
        public CurveValue Stiffness
        {
            get => settings.Stiffness;
            set => EditSettings().Stiffness = value;
        }

        /// <inheritdoc cref="ChainSettings.Gravity"/>
        public CurveValue Gravity
        {
            get => settings.Gravity;
            set => EditSettings().Gravity = value;
        }

        /// <inheritdoc cref="ChainSettings.GravityFalloff"/>
        public CurveValue GravityFalloff
        {
            get => settings.GravityFalloff;
            set => EditSettings().GravityFalloff = value;
        }

        /// <inheritdoc cref="ChainSettings.Steadiness"/>
        public CurveValue Steadiness
        {
            get => settings.Steadiness;
            set => EditSettings().Steadiness = value;
        }

        /// <inheritdoc cref="ChainSettings.SteadyMode"/>
        public SteadyMode SteadyMode
        {
            get => settings.SteadyMode;
            set => EditSettings().SteadyMode = value;
        }

        /// <inheritdoc cref="ChainSettings.LimitMode"/>
        public LimitMode LimitMode
        {
            get => settings.LimitMode;
            set => EditSettings().LimitMode = value;
        }

        /// <inheritdoc cref="ChainSettings.AngleLimitDegrees"/>
        public CurveValue AngleLimitDegrees
        {
            get => settings.AngleLimitDegrees;
            set => EditSettings().AngleLimitDegrees = value;
        }

        /// <inheritdoc cref="ChainSettings.SideAngleLimitDegrees"/>
        public CurveValue SideAngleLimitDegrees
        {
            get => settings.SideAngleLimitDegrees;
            set => EditSettings().SideAngleLimitDegrees = value;
        }

        /// <inheritdoc cref="ChainSettings.LimitPitchDegrees"/>
        public CurveValue LimitPitchDegrees
        {
            get => settings.LimitPitchDegrees;
            set => EditSettings().LimitPitchDegrees = value;
        }

        /// <inheritdoc cref="ChainSettings.LimitYawDegrees"/>
        public CurveValue LimitYawDegrees
        {
            get => settings.LimitYawDegrees;
            set => EditSettings().LimitYawDegrees = value;
        }

        /// <inheritdoc cref="ChainSettings.LimitRollDegrees"/>
        public CurveValue LimitRollDegrees
        {
            get => settings.LimitRollDegrees;
            set => EditSettings().LimitRollDegrees = value;
        }

        /// <inheritdoc cref="ChainSettings.Radius"/>
        public CurveValue Radius
        {
            get => settings.Radius;
            set => EditSettings().Radius = value;
        }

        /// <inheritdoc cref="ChainSettings.StretchLimit"/>
        public CurveValue StretchLimit
        {
            get => settings.StretchLimit;
            set => EditSettings().StretchLimit = value;
        }

        /// <inheritdoc cref="ChainSettings.SquashLimit"/>
        public CurveValue SquashLimit
        {
            get => settings.SquashLimit;
            set => EditSettings().SquashLimit = value;
        }

        /// <inheritdoc cref="ChainSettings.StretchResponse"/>
        public CurveValue StretchResponse
        {
            get => settings.StretchResponse;
            set => EditSettings().StretchResponse = value;
        }

        /// <inheritdoc cref="ChainSettings.Wind"/>
        public CurveValue Wind
        {
            get => settings.Wind;
            set => EditSettings().Wind = value;
        }

        /// <inheritdoc cref="ChainSettings.GrabFollow"/>
        public float GrabFollow
        {
            get => settings.GrabFollow;
            set => EditSettings().GrabFollow = value;
        }

        /// <summary>
        /// Whether bones swing around their animated pose instead of their rest pose. Needed when anything else moves them.
        /// </summary>
        public bool BonesAreAnimated
        {
            get => bonesAreAnimated;
            set => Set(ref bonesAreAnimated, value);
        }

        /// <summary>Whether the settings are read again every frame, for animations that change them.</summary>
        public bool SettingsAreAnimated
        {
            get => settingsAreAnimated;
            set => Set(ref settingsAreAnimated, value);
        }

        /// <summary>
        /// Whether bones go back to their rest pose when this component or its object is switched off. If not, they stop where they are, and
        /// swing back from there to the same rest pose when it is switched on again.
        /// </summary>
        /// <remarks>
        /// What this is when the chain is switched off counts. If this was off then, a bone that something other than YASP has moved rests where
        /// it was put, unless it is below an Animator and was already moved in every frame before that. To go back at once, call
        /// <see cref="ResetMotion"/>.
        /// </remarks>
        public bool ResetOnDisable
        {
            get => resetOnDisable;
            set => Set(ref resetOnDisable, value);
        }

        /// <summary>
        /// Whether moving faster than <see cref="TeleportSpeed"/> counts as <see cref="Teleport"/>. It is on from the start.
        /// </summary>
        /// <remarks>
        /// What counts is how fast the root or any object above it changes its place below its own parent. So nothing is a teleport
        /// because something turns, and when only a part of the character moves too fast, only chains on that part come along.
        /// </remarks>
        public bool DetectTeleports
        {
            get => detectTeleports;
            set => Set(ref detectTeleports, value);
        }

        /// <summary>Faster than this is a teleport, in meters per second in the world.</summary>
        /// <remarks>
        /// There is one answer for everything below the same object at the top of the scene, also for colliders and constraints: the
        /// lowest of these speeds counts. Those of characters that are linked, because one follows or touches something that YASP moves
        /// in the other, count too. A frame that is shorter than a simulation step of 1/60 s counts as long as one, and a
        /// frame that is longer than the steps it gets counts as long as those.
        /// </remarks>
        public float TeleportSpeed
        {
            get => teleportSpeed;
            set => Set(ref teleportSpeed, SettingRange.Limit(value, 0f));
        }

        /// <summary>
        /// How long the chain moves where it is when it is switched on, before its first frame is shown, from 0 to 10 seconds. So it doesn't
        /// fall into place in front of the camera. 0: it starts right away. See also <see cref="Settle"/>.
        /// </summary>
        public float SettleSeconds
        {
            get => settleSeconds;
            set => Set(ref settleSeconds, SettingRange.Limit(value, 0f, 10f));
        }

        /// <summary>
        /// Whether the bones stop where they are while no renderer of the character has been seen for half a second. They go on with their
        /// shape and without any speed when one is seen again. It is off from the start.
        /// </summary>
        /// <remarks>
        /// The character is everything below the object at the top of the scene hierarchy. Any camera counts, also the one of the Scene view
        /// and those that only draw shadows. Without any renderer the chain never stops. Renderers that are added later count within half
        /// a second. Once all chains of a character have stopped, nothing runs for it if it has an Animator and the culling mode of that isn't
        /// <see cref="AnimatorCullingMode.AlwaysAnimate"/>.
        /// </remarks>
        public bool PauseWhenInvisible
        {
            get => pauseWhenInvisible;
            set => Set(ref pauseWhenInvisible, value);
        }

        /// <summary>
        /// Something that the character rides on, like a car or an elevator. The way that it moves and turns doesn't swing the bones, and
        /// doesn't count for <see cref="DetectTeleports"/>, but the way that the character moves on it does. Gravity and wind stay as they
        /// are in the world. None from the start. See also <see cref="YaspSimulation.SetMovementBase"/>.
        /// </summary>
        /// <remarks>
        /// It doesn't have to be above the character in the hierarchy. When it isn't, the whole character counts as riding on it. In the
        /// frame where it is set or cleared, the bones move as they would without it, so getting on and off doesn't make them jump.
        /// </remarks>
        public Transform MovementBase
        {
            get => movementBase;
            set => Set(ref movementBase, value);
        }

        /// <summary>
        /// Whether <see cref="YaspGrabber"/>, <see cref="YaspSimulation.TryGrab(Vector3, float, out ChainGrab)"/> and <see cref="Grab"/> can
        /// hold its bones, also from other characters. It is off from the start. Switching it off lets go of them.
        /// </summary>
        public bool CanBeGrabbed
        {
            get => canBeGrabbed;
            set => Set(ref canBeGrabbed, value);
        }

        /// <summary>
        /// Whether the bones keep the shape that a hand leaves them in with <see cref="ChainGrab.ReleaseAndPose"/>, and whether
        /// <see cref="ApplyPose"/> works. It is off from the start. Switching it off keeps the pose that the chain has: see <see cref="ClearPose"/>.
        /// </summary>
        public bool CanBePosed
        {
            get => canBePosed;
            set => Set(ref canBePosed, value);
        }

        /// <summary>Whether a hand holds any of its joints now: see <see cref="ChainGrab"/>.</summary>
        public bool IsGrabbed => Hands?.IsGrabbed(this) ?? false;

        /// <summary>Whether any of its bones swing around a pose now: see <see cref="ChainGrab.ReleaseAndPose"/> and <see cref="ApplyPose"/>.</summary>
        public bool IsPosed => Hands?.IsPosed(this) ?? false;

        /// <summary>A hand took one of its joints. Comes after the simulation, like the others here.</summary>
        public event Action<ChainGrab> Grabbed;

        /// <summary>A hand let go of one of its joints, also when the chain or the bone went away, or another hand took the same joint.</summary>
        public event Action<ChainGrab> Released;

        /// <summary>The chain got a pose, from <see cref="ChainGrab.ReleaseAndPose"/> or <see cref="ApplyPose"/>.</summary>
        public event Action<YaspChain> Posed;

        /// <summary>
        /// The chain lost its pose, from <see cref="ClearPose"/>, or <see cref="ResetOnDisable"/> when it was switched off, or because none of
        /// the bones that were posed are left in it. For that one, the chain has to be switched on.
        /// </summary>
        public event Action<YaspChain> PoseCleared;

        /// <summary>
        /// What the chain was doing after the last simulation. It is only worked out when something reads this, once per simulation.
        /// </summary>
        public ref readonly ChainOutputs Outputs
        {
            get
            {
                if (_outputReader != null) SetOutputs(_outputReader.Read());
                return ref _outputs;
            }
        }

        internal override int CurrentDataVersion => kDataVersion;

        internal override Transform AssignedSubject => root;

        private protected override ComponentChanges AlwaysChanged => settingsAreAnimated ? ComponentChanges.Settings : ComponentChanges.None;

        /// <summary>Copies all settings into this chain. Motion carries on.</summary>
        public void Apply(in ChainSettings settings) => EditSettings().Assign(settings);

        /// <summary>A copy of the settings.</summary>
        public ChainSettings Capture() => settings.Copy();

        /// <summary>
        /// Puts the bones back into the pose they swing around, without motion, at the next simulation. A chain that is switched off does it when
        /// it is switched on.
        /// </summary>
        public void ResetMotion() => Request(ComponentChanges.Reset);

        /// <summary>
        /// Call this after moving the character somewhere else. The bones come along with their shape and their swing, as if it
        /// hadn't moved. Also works without <see cref="DetectTeleports"/>.
        /// </summary>
        public void Teleport() => Request(ComponentChanges.Teleport);

        /// <summary>
        /// At the next simulation, before the frame is shown, the chain moves this long where it is then: everything around it stands still.
        /// For example after <see cref="ResetMotion"/>, <see cref="Teleport"/> or a jump in a Timeline. Calls before the same simulation
        /// don't add up: the longest counts. A chain that is switched off does it when it is switched on.
        /// </summary>
        /// <param name="seconds">Each one takes as much work as a second of the simulation.</param>
        /// <exception cref="ArgumentOutOfRangeException">The seconds are negative, NaN or infinity.</exception>
        public void Settle(float seconds)
        {
            if (!(seconds >= 0f && seconds < float.PositiveInfinity)) throw new ArgumentOutOfRangeException(nameof(seconds));
            _settle = Mathf.Max(_settle, seconds);
            Request(ComponentChanges.Settle);
        }

        /// <summary>
        /// Holds a joint of the chain from the next simulation on: the place of a bone, or with <paramref name="atTip"/> the end of a last
        /// bone. It goes to <paramref name="position"/>, in world space, until <see cref="ChainGrab.MoveTo"/> or <see cref="ChainGrab.Release"/>.
        /// Another hand that holds the same joint lets go.
        /// </summary>
        /// <returns>
        /// Null while <see cref="CanBeGrabbed"/> is off, while the chain is switched off, outside of Play Mode, and if the chain doesn't move
        /// the bone.
        /// </returns>
        /// <exception cref="ArgumentNullException">There is no bone.</exception>
        /// <exception cref="ArgumentException">The position has NaN or infinity.</exception>
        public ChainGrab Grab(Transform bone, Vector3 position, bool atTip = false)
        {
            if (bone is null) throw new ArgumentNullException(nameof(bone));
            if (!(float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z)))
                throw new ArgumentException("The position has NaN or infinity.", nameof(position));
            Hands hands = Hands;
            if (hands == null || bone == null || !canBeGrabbed || !IsRunning || IsFromNewerVersion) return null;
            // Nobody knows yet which bones the chain has before the first simulation, but all of them are below its root.
            Transform first = Subject;
            if (first == null || !bone.IsChildOf(first)) return null;
            return hands.Grab(this, bone, atTip, position);
        }

        /// <summary>Puts every hand that holds the chain now into the list, in the order they grabbed it.</summary>
        public void GetGrabs(List<ChainGrab> grabs)
        {
            if (grabs == null) throw new ArgumentNullException(nameof(grabs));
            grabs.Clear();
            Hands?.GetGrabs(this, grabs);
        }

        /// <summary>
        /// Puts the bones that the chain moves now into the list, root first: the places that <see cref="BonePose.Bone"/> means. The order
        /// is the same everywhere that has the same bones, so it can be sent to other computers. Empty before the first simulation.
        /// </summary>
        public void GetBones(List<Transform> bones)
        {
            if (bones == null) throw new ArgumentNullException(nameof(bones));
            bones.Clear();
            LiveBlock block = (YaspSimulation.Driver as SimulationDriver)?.FindBlock(this);
            int index = block != null ? block.IndexOf(this) : -1;
            if (index >= 0) block.ListBones(index, bones, new List<int>());
        }

        /// <summary>The pose of the chain now, to keep it or to send it somewhere else. Empty if it isn't posed.</summary>
        public ChainPose CapturePose() => Hands?.CapturePose(this) ?? new ChainPose();

        /// <summary>
        /// Replaces the pose of the chain: the bones swing around it from the next simulation on. They go there by themselves, like after any
        /// other change. An empty pose is the same as <see cref="ClearPose"/>. Bones that the chain doesn't have are left out. Nothing
        /// happens while <see cref="CanBePosed"/> is off or the chain is switched off, and outside of Play Mode.
        /// </summary>
        /// <exception cref="ArgumentException">A rotation has NaN, infinity or no length.</exception>
        public void ApplyPose(ChainPose pose)
        {
            if (pose?.Bones == null) throw new ArgumentNullException(nameof(pose));
            Hands hands = Hands;
            if (hands != null && canBePosed && IsRunning && !IsFromNewerVersion) hands.ApplyPose(this, pose);
        }

        /// <summary>The bones swing back to their rest pose, not at once, and gravity pulls them again.</summary>
        public void ClearPose() => Hands?.ClearPose(this);

        /// <summary>
        /// From the next simulation on, the bone keeps the pose that it would have without the physics: the animated one with
        /// <see cref="BonesAreAnimated"/>, or else its rest pose. At 1 it keeps exactly that, and no gravity, wind, collider, limit or hand
        /// turns or stretches it. At 0 only the physics move it. In between, a steady pull moves it that much less. The bones below it
        /// still feel how it moves.
        /// </summary>
        /// <remarks>
        /// It stays until it is changed, also while the chain is switched off and when it is built again. It isn't a setting, so it isn't saved
        /// or copied with the component. A bone that the chain doesn't have is pinned as soon as the chain has it. The pose is the one below
        /// the parent, so a bone still moves with those above it that aren't pinned. This can be called in every frame, and also works in the
        /// preview.
        /// </remarks>
        /// <param name="bone">Nothing happens if it was destroyed.</param>
        /// <param name="amount">From 0 to 1. To pin a bone or let go of it slowly, change this over several frames.</param>
        /// <exception cref="ArgumentNullException">There is no bone.</exception>
        public void SetPin(Transform bone, float amount)
        {
            if (bone is null) throw new ArgumentNullException(nameof(bone));
            if (bone == null) return;
            amount = SettingRange.Limit(amount, 0f, 1f);
            if (amount == GetPin(bone)) return;
            if (amount == 0f) _pins.Remove(bone);
            else (_pins ??= new Dictionary<Transform, float>())[bone] = amount;
            Request(ComponentChanges.Pins);
        }

        /// <summary>What <see cref="SetPin"/> has set for the bone, or 0.</summary>
        /// <exception cref="ArgumentNullException">There is no bone.</exception>
        public float GetPin(Transform bone)
        {
            if (bone is null) throw new ArgumentNullException(nameof(bone));
            return _pins != null && _pins.TryGetValue(bone, out float amount) ? amount : 0f;
        }

        /// <summary>Lets go of all bones that <see cref="SetPin"/> has pinned. The physics move them from where they are.</summary>
        public void ClearPins()
        {
            if (!HasPins) return;
            _pins.Clear();
            Request(ComponentChanges.Pins);
        }

        internal bool HasPins => _pins != null && _pins.Count > 0;

        // When the chain is built again, as it is after one of its bones was destroyed.
        internal void ForgetDestroyedPins()
        {
            if (!HasPins) return;
            List<Transform> destroyed = null;
            foreach (Transform bone in _pins.Keys)
                if (bone == null) (destroyed ??= new List<Transform>()).Add(bone);
            if (destroyed == null) return;
            foreach (Transform bone in destroyed) _pins.Remove(bone);
        }

        // For the simulation. In range even if an animation wrote to them.
        internal ref readonly ChainSettings ReadSettings()
        {
            settings.Assign(settings);
            return ref settings;
        }

        // What Settle asked for since the last call.
        internal float TakeSettle()
        {
            float settle = _settle;
            _settle = 0f;
            return settle;
        }

        // After every simulation. The reader has to work until the next call of either of these.
        internal void SetOutputs(ChainOutputReader reader) => _outputReader = reader;

        internal void SetOutputs(in ChainOutputs outputs)
        {
            _outputReader = null;
            _outputs = outputs;
        }

        // Those of the scene, which only exist in Play Mode. The preview has its own.
        private static Hands Hands => (YaspSimulation.Driver as SimulationDriver)?.Hands;

        internal void Send(GrabEvent kind, ChainGrab grab)
        {
            switch (kind)
            {
                case GrabEvent.Grabbed:
                    Grabbed?.Invoke(grab);
                    break;
                case GrabEvent.Released:
                    Released?.Invoke(grab);
                    break;
                case GrabEvent.Posed:
                    Posed?.Invoke(this);
                    break;
                case GrabEvent.PoseCleared:
                    PoseCleared?.Invoke(this);
                    break;
            }
        }

        private ref ChainSettings EditSettings()
        {
            Change();
            return ref settings;
        }

        private protected override void LimitValues()
        {
            tipOffset = SettingRange.Limit(tipOffset);
            settings.Assign(settings);
            teleportSpeed = SettingRange.Limit(teleportSpeed, 0f);
            settleSeconds = SettingRange.Limit(settleSeconds, 0f, 10f);
        }

        // Whether it collides with this one without having it in its list. Not with those on its own bones: they would push it away from
        // itself.
        internal bool UsesGlobal(YaspCollider collider)
        {
            if (!useGlobalColliders || !collider.IsGlobal || collider.IsFromNewerVersion) return false;
            Transform first = Subject, subject = collider.Subject;
            return first != null && subject != null && !subject.IsChildOf(first);
        }

        private protected override void ListReferences(List<object> references)
        {
            references.Add(Subject);
            references.Add(excludeOtherChains);
            references.Add(tipOffset);
            references.Add(branchMode);
            references.Add(useGlobalColliders);
            references.AddRange(ignored);
            // Not the same as another bone that is ignored.
            references.Add(null);
            references.AddRange(colliders);
        }
    }
}
