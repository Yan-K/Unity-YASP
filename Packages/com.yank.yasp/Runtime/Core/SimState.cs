using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // What a simulation remembers after a frame. See SimScene.Save and SimScene.Restore. It belongs to whoever made it, and has no native
    // memory, so it doesn't have to be disposed.
    //
    // Restoring only reads it. So several simulations on different threads can be restored from the same state at the same time, as long
    // as nothing is saved into it meanwhile.
    public sealed class SimState
    {
        // What is kept for a constraint besides ConstraintState.
        private struct ConstraintExtra
        {
            // SimData.ShownLocal, which only has a meaning for targets.
            public LocalPose Shown;

            // The one in its settings. ConstraintState.Offset is only of use as long as that stays the same.
            public LocalPose Offset;

            public bool Active;
        }

        private SimStructure _structure;
        private bool _firstFrame;
        private bool _ignoreMovement;
        private float3 _origin;

        private LocalPose[] _inputLocal = new LocalPose[0];
        private PoseParts[] _animatedParts = new PoseParts[0];
        private LocalPose[] _outputLocal = new LocalPose[0];
        private WorldPose[] _world = new WorldPose[0];
        private SimErrors[] _errors = new SimErrors[0];
        private bool[] _jumped = new bool[0];

        private ChainClock[] _clocks = new ChainClock[0];
        private bool[] _chainsActive = new bool[0];
        private JointHistory[] _history = new JointHistory[0];
        private JointState[] _states = new JointState[0];
        private JointGrab[] _grabs = new JointGrab[0];
        private quaternion[] _poses = new quaternion[0];
        private float[] _pins = new float[0];

        private ConstraintState[] _constraintStates = new ConstraintState[0];
        private ConstraintExtra[] _constraintExtras = new ConstraintExtra[0];
        private RigidTransform[] _sourceOffsets = new RigidTransform[0];

        // SourceRecord.Offset, for the same reason as ConstraintExtra.Offset.
        private RigidTransform[] _sourceSettings = new RigidTransform[0];

        // After a frame, these are the same as _inputLocal and _world. They are only filled when new input was set since then.
        private bool _hasNewInput;
        private LocalPose[] _previousInputLocal = new LocalPose[0];
        private WorldPose[] _previousWorld = new WorldPose[0];

        // Of the numbers in it. 0 until something is saved. A state that is saved after Advance and before the next input is the smallest.
        public int SizeInBytes =>
            Size(_inputLocal) + Size(_animatedParts) + Size(_outputLocal) + Size(_world) + Size(_errors) + Size(_jumped) +
            Size(_clocks) + Size(_chainsActive) + Size(_history) + Size(_states) + Size(_grabs) + Size(_poses) + Size(_pins) +
            Size(_constraintStates) + Size(_constraintExtras) + Size(_sourceOffsets) + Size(_sourceSettings) +
            Size(_previousInputLocal) + Size(_previousWorld);

        internal void Save(SimStructure structure, in SimData data, bool firstFrame, bool ignoreMovement)
        {
            _structure = structure;
            _firstFrame = firstFrame;
            _ignoreMovement = ignoreMovement;
            _origin = data.Origin;
            _hasNewInput = HasNewInput(data);
            Copy(data, true);

            Fit(ref _chainsActive, data.Chains.Length);
            for (int i = 0; i < _chainsActive.Length; i++) _chainsActive[i] = data.Chains[i].Active;
            Fit(ref _constraintExtras, data.Constraints.Length);
            for (int i = 0; i < _constraintExtras.Length; i++)
            {
                ConstraintRecord record = data.Constraints[i];
                _constraintExtras[i] = new ConstraintExtra { Shown = data.ShownLocal[record.Target], Offset = record.Settings.Offset, Active = record.Active };
            }
            Fit(ref _sourceSettings, data.Sources.Length);
            for (int i = 0; i < _sourceSettings.Length; i++) _sourceSettings[i] = data.Sources[i].Offset;
        }

        // Throws ArgumentException when the state can't be restored there.
        internal void Check(SimStructure structure)
        {
            if (_structure == null) throw new ArgumentException("Nothing has been saved in this state.");
            string difference = structure.FindDifference(_structure);
            if (difference != null) throw new ArgumentException("The state is from another simulation. " + difference);
        }

        // Whether anything was grabbed, posed or pinned in the block. Those arrays are empty until then: see SimData.
        internal bool HasGrabs => _grabs.Length > 0;
        internal bool HasPoses => _poses.Length > 0;
        internal bool HasPins => _pins.Length > 0;

        // After Check, and with Grabs, Poses and Pins allocated if they aren't empty here. Writes nothing to this object, so that several threads can do it.
        internal void Restore(ref SimData data, out bool firstFrame, out bool ignoreMovement)
        {
            firstFrame = _firstFrame;
            ignoreMovement = _ignoreMovement;
            data.Origin = _origin;
            Copy(data, false);
            if (!_hasNewInput)
            {
                data.PreviousInputLocal.CopyFrom(data.InputLocal);
                data.PreviousWorld.CopyFrom(data.World);
            }

            // Where a setting isn't what it was, this does the same as changing it after this frame.
            for (int i = 0; i < _chainsActive.Length; i++)
            {
                if (!data.Chains[i].Active || _chainsActive[i]) continue;
                ChainClock clock = data.Clocks[i];
                clock.State = ClockState.Reset;
                data.Clocks[i] = clock;
            }
            for (int i = 0; i < data.Chains.Length; i++) JointGrab.Count(ref data, i);
            for (int i = 0; i < _constraintExtras.Length; i++)
            {
                ConstraintRecord record = data.Constraints[i];
                ConstraintExtra extra = _constraintExtras[i];
                data.ShownLocal[record.Target] = extra.Shown;
                ConstraintState state = data.ConstraintStates[i];
                if (!record.Settings.Offset.Equals(extra.Offset)) state.Offset = record.Settings.Offset;
                if (extra.Active && !record.Active)
                {
                    state.Direction = float3.zero;
                    state.HasFollowed = false;
                }
                data.ConstraintStates[i] = state;
            }
            for (int i = 0; i < _sourceSettings.Length; i++)
                if (!data.Sources[i].Offset.Equals(_sourceSettings[i])) data.SourceOffsets[i] = data.Sources[i].Offset;
        }

        // Both ways in one list, so that nothing can be saved and then forgotten. What a chain or constraint remembers is in ChainClock,
        // JointHistory, JointState and ConstraintState. Anything added to those is copied here too.
        private void Copy(in SimData data, bool save)
        {
            Copy(data.InputLocal, ref _inputLocal, save);
            CopyEach(data.AnimatedParts, ref _animatedParts, save);
            Copy(data.OutputLocal, ref _outputLocal, save);
            Copy(data.World, ref _world, save);
            CopyEach(data.Errors, ref _errors, save);
            CopyEach(data.Jumped, ref _jumped, save);
            Copy(data.Clocks, ref _clocks, save);
            Copy(data.History, ref _history, save);
            Copy(data.States, ref _states, save);
            CopyLater(data.Grabs, ref _grabs, save);
            CopyLater(data.Poses, ref _poses, save);
            CopyLater(data.Pins, ref _pins, save);
            Copy(data.ConstraintStates, ref _constraintStates, save);
            Copy(data.SourceOffsets, ref _sourceOffsets, save);
            if (!_hasNewInput) return;
            Copy(data.PreviousInputLocal, ref _previousInputLocal, save);
            Copy(data.PreviousWorld, ref _previousWorld, save);
        }

        private static void Copy<T>(NativeArray<T> live, ref T[] saved, bool save) where T : struct
        {
            if (!save)
            {
                live.CopyFrom(saved);
                return;
            }
            Fit(ref saved, live.Length);
            live.CopyTo(saved);
        }

        // For an array that is empty until it is needed. Restoring a state from before then clears it.
        private static void CopyLater<T>(NativeArray<T> live, ref T[] saved, bool save) where T : struct
        {
            if (!save && saved.Length == 0)
            {
                for (int i = 0; i < live.Length; i++) live[i] = default;
                return;
            }
            Copy(live, ref saved, save);
        }

        // Not every .NET version can copy a whole array of bool to native memory.
        private static void CopyEach<T>(NativeArray<T> live, ref T[] saved, bool save) where T : struct
        {
            if (save) Fit(ref saved, live.Length);
            for (int i = 0; i < saved.Length; i++)
            {
                if (save) saved[i] = live[i];
                else live[i] = saved[i];
            }
        }

        private static void Fit<T>(ref T[] array, int length)
        {
            if (array.Length != length) array = new T[length];
        }

        // Compares bits, because 0 and -0 aren't the same in everything that is calculated from them.
        private static bool HasNewInput(in SimData data)
        {
            for (int i = 0; i < data.Nodes.Length; i++)
            {
                LocalPose local = data.InputLocal[i], lastLocal = data.PreviousInputLocal[i];
                WorldPose world = data.World[i], lastWorld = data.PreviousWorld[i];
                bool same = IsSame(local.Position, lastLocal.Position) && IsSame(local.Rotation, lastLocal.Rotation) && IsSame(local.Scale, lastLocal.Scale) &&
                    IsSame(world.Position, lastWorld.Position) && IsSame(world.Rotation, lastWorld.Rotation) && IsSame(world.Mirror, lastWorld.Mirror) &&
                    IsSame(world.Linear.c0, lastWorld.Linear.c0) && IsSame(world.Linear.c1, lastWorld.Linear.c1) && IsSame(world.Linear.c2, lastWorld.Linear.c2);
                if (!same) return true;
            }
            return false;
        }

        private static bool IsSame(float3 a, float3 b) => math.all(math.asuint(a) == math.asuint(b));

        private static bool IsSame(quaternion a, quaternion b) => math.all(math.asuint(a.value) == math.asuint(b.value));

        private static int Size<T>(T[] array) where T : struct => array.Length * UnsafeUtility.SizeOf<T>();
    }

    public sealed partial class SimBlock
    {
        private readonly SimStructure _structure;

        // See SimScene.
        public void Save(SimState state)
        {
            if (!_data.Nodes.IsCreated) throw new ObjectDisposedException(nameof(SimBlock));
            Complete();
            state.Save(_structure, _data, _firstFrame, _ignoreMovement);
        }

        public void Restore(SimState state)
        {
            if (!_data.Nodes.IsCreated) throw new ObjectDisposedException(nameof(SimBlock));
            state.Check(_structure);
            Complete();
            if (state.HasGrabs) EnsureGrabs();
            if (state.HasPoses) EnsurePoses();
            if (state.HasPins) EnsurePins();
            state.Restore(ref _data, out _firstFrame, out _ignoreMovement);
        }
    }
}
