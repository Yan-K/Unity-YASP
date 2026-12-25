using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Where a global collider is, in the world and not relative to the origin of any block.
    public struct GlobalPose
    {
        // At the end of the last frame and of this one. The same for one that is only in one place during the whole frame.
        public WorldPose From;
        public WorldPose To;

        public int Id;

        // See GlobalColliders.Add.
        public uint Order;

        private byte _isKnown;
        private byte _moves;

        // Otherwise it touches nothing in this frame.
        public bool IsKnown
        {
            readonly get => _isKnown != 0;
            set => _isKnown = value ? (byte)1 : (byte)0;
        }

        // It got its last pose by moving there.
        public bool Moves
        {
            readonly get => _moves != 0;
            set => _moves = value ? (byte)1 : (byte)0;
        }
    }

    public enum GlobalInputKind : byte
    {
        // Nothing new, so it stays where it is.
        None,

        // It goes there during the frame.
        Moves,

        // It is there during the whole frame.
        Stays,

        Gone
    }

    public struct GlobalInput
    {
        public WorldPose Pose;
        public GlobalInputKind Kind;
    }

    // Colliders that any number of simulations share, without being in the description of any of them. Adding or removing one builds
    // nothing again. A simulation uses them after SimBlock.Globals and SimBlock.SetChainGlobals.
    //
    // Every frame: SetPose for what has moved, then Update once, then all simulations. Nothing here can be changed while any of those
    // is running. SimState doesn't have them, as they don't belong to one simulation.
    public sealed class GlobalColliders : IDisposable
    {
        private const int kMinCapacity = 32;

        private NativeArray<ColliderSettings> _settings;
        private NativeArray<GlobalInput> _inputs;
        private NativeArray<GlobalPose> _poses;

        // See GlobalData.
        private NativeArray<int> _sorted;
        private NativeArray<float4> _bounds;

        private JobHandle _running;
        private int _lastId;

        public GlobalColliders(int capacity = kMinCapacity)
        {
            _settings = new NativeArray<ColliderSettings>(capacity, Allocator.Persistent);
            _inputs = new NativeArray<GlobalInput>(capacity, Allocator.Persistent);
            _poses = new NativeArray<GlobalPose>(capacity, Allocator.Persistent);
            _sorted = new NativeArray<int>(capacity, Allocator.Persistent);
            _bounds = new NativeArray<float4>(capacity, Allocator.Persistent);
        }

        public int Count { get; private set; }

        internal int Capacity => _settings.Length;

        // For a job that fills these before ScheduleUpdate. One for each place.
        public NativeArray<GlobalInput> Inputs => _inputs;

        // Returns its place, which is always the last one. It touches nothing before its first pose.
        //
        // Order: those with a lower number push first. It should tell what the collider is, such as its name, and not when it was added,
        // or the result depends on which character came first. Those with the same number are sorted by where they are.
        public int Add(uint order)
        {
            Complete();
            if (Count == Capacity)
            {
                int capacity = math.max(kMinCapacity, 2 * Capacity);
                Grow(ref _settings, capacity);
                Grow(ref _inputs, capacity);
                Grow(ref _poses, capacity);
                Grow(ref _sorted, capacity);
                Grow(ref _bounds, capacity);
            }
            _settings[Count] = default;
            _inputs[Count] = default;
            _poses[Count] = new GlobalPose { Id = ++_lastId, Order = order };
            _sorted[Count] = Count;
            return Count++;
        }

        // The last one takes its place.
        public void RemoveAt(int place)
        {
            Check(place);
            int last = --Count;
            for (int i = 0, next = 0; i <= last; i++)
            {
                int sorted = _sorted[i];
                if (sorted != place) _sorted[next++] = sorted == last ? place : sorted;
            }
            _settings[place] = _settings[last];
            _inputs[place] = _inputs[last];
            _poses[place] = _poses[last];
        }

        // Never used for another one, also after this one was removed. For SimBlock.SetChainGlobals.
        public int IdAt(int place)
        {
            Check(place);
            return _poses[place].Id;
        }

        public void SetSettings(int place, in ColliderSettings settings)
        {
            Check(place);
            _settings[place] = settings;
        }

        // In world space. It stays there until this is called again. Moves: it goes there during the next frame. Otherwise it is already
        // there when that starts.
        public void SetPose(int place, in WorldPose pose, bool moves = true)
        {
            Check(place);
            _inputs[place] = new GlobalInput { Pose = pose, Kind = moves ? GlobalInputKind.Moves : GlobalInputKind.Stays };
        }

        // It touches nothing until it gets a pose again.
        public void Hide(int place)
        {
            Check(place);
            _inputs[place] = new GlobalInput { Kind = GlobalInputKind.Gone };
        }

        public void Update()
        {
            Complete();
            UpdateJob().Execute();
        }

        public JobHandle ScheduleUpdate(JobHandle dependsOn = default) => _running = UpdateJob().Schedule(dependsOn);

        public void Dispose()
        {
            if (!_settings.IsCreated) return;
            Complete();
            _settings.Dispose();
            _inputs.Dispose();
            _poses.Dispose();
            _sorted.Dispose();
            _bounds.Dispose();
            Count = 0;
        }

        // Fills in the parts that all blocks share.
        internal void Share(ref GlobalData data)
        {
            data.Count = Count;
            data.Settings = _settings;
            data.Poses = _poses;
            data.Sorted = _sorted;
            data.Bounds = _bounds;
        }

        private UpdateGlobalsJob UpdateJob() =>
            new UpdateGlobalsJob { Settings = _settings, Inputs = _inputs, Poses = _poses, Sorted = _sorted, Bounds = _bounds, Count = Count };

        private void Check(int place)
        {
            if (place < 0 || place >= Count) throw new ArgumentOutOfRangeException(nameof(place));
            Complete();
        }

        // Without a job that is running, this doesn't have to ask Unity.
        private void Complete()
        {
            _running.Complete();
            _running = default;
        }

        private static void Grow<T>(ref NativeArray<T> array, int capacity) where T : struct
        {
            var larger = new NativeArray<T>(capacity, Allocator.Persistent);
            for (int i = 0; i < array.Length; i++) larger[i] = array[i];
            array.Dispose();
            array = larger;
        }
    }

    // Once per frame for all simulations together.
    [BurstCompile]
    internal struct UpdateGlobalsJob : IJob
    {
        // Far more than the rounding errors of where things are, as a part of the numbers that go into it.
        private const float kRounding = 1e-5f;

        [ReadOnly] public NativeArray<ColliderSettings> Settings;
        public NativeArray<GlobalInput> Inputs;
        public NativeArray<GlobalPose> Poses;
        public NativeArray<int> Sorted;
        public NativeArray<float4> Bounds;
        public int Count;

        public void Execute()
        {
            for (int i = 0; i < Count; i++) TakeInput(i);
            Sort();
            for (int i = 0; i < Count; i++) Bounds[i] = FindBounds(Settings[Sorted[i]], Poses[Sorted[i]]);
        }

        private void TakeInput(int place)
        {
            GlobalInput input = Inputs[place];
            GlobalPose pose = Poses[place];
            GlobalInputKind kind = input.Kind;
            // Like the nodes of a block, it then stays where it was.
            if (kind != GlobalInputKind.Gone && !input.Pose.IsFinite) kind = GlobalInputKind.None;
            switch (kind)
            {
                case GlobalInputKind.None:
                    pose.From = pose.To;
                    break;
                case GlobalInputKind.Moves:
                    // Nobody knows where it comes from when it is new, or wasn't moving by itself until now.
                    pose.From = pose.IsKnown && pose.Moves ? pose.To : input.Pose;
                    pose.To = input.Pose;
                    pose.IsKnown = pose.Moves = true;
                    break;
                case GlobalInputKind.Stays:
                    pose.From = pose.To = input.Pose;
                    pose.IsKnown = true;
                    pose.Moves = false;
                    break;
                case GlobalInputKind.Gone:
                    pose.IsKnown = pose.Moves = false;
                    break;
            }
            Poses[place] = pose;
            input.Kind = GlobalInputKind.None;
            Inputs[place] = input;
        }

        // Nearly everything is still in order from the last frame, and then this only looks at each one once.
        private void Sort()
        {
            for (int i = 1; i < Count; i++)
            {
                int place = Sorted[i];
                int k = i;
                for (; k > 0 && Compare(place, Sorted[k - 1]) < 0; k--) Sorted[k] = Sorted[k - 1];
                Sorted[k] = place;
            }
        }

        // Below 0: a comes first. Never by the place, because that depends on which one was added first. If nothing is different between
        // two of them, their order makes no difference either.
        private int Compare(int a, int b)
        {
            GlobalPose first = Poses[a], second = Poses[b];
            if (first.Order != second.Order) return first.Order < second.Order ? -1 : 1;
            WorldPose mine = first.To, other = second.To;
            ColliderSettings shape = Settings[a], otherShape = Settings[b];
            int result = Compare(new float4(mine.Position, shape.Radius), new float4(other.Position, otherShape.Radius));
            if (result == 0) result = Compare(new float4(shape.Position, shape.Height), new float4(otherShape.Position, otherShape.Height));
            if (result == 0) result = Compare(shape.Rotation.value, otherShape.Rotation.value);
            if (result == 0) result = Compare(mine.Rotation.value, other.Rotation.value);
            if (result == 0) result = Compare(new float4(mine.Linear.c0, mine.Mirror.x), new float4(other.Linear.c0, other.Mirror.x));
            if (result == 0) result = Compare(new float4(mine.Linear.c1, mine.Mirror.y), new float4(other.Linear.c1, other.Mirror.y));
            if (result == 0) result = Compare(new float4(mine.Linear.c2, mine.Mirror.z), new float4(other.Linear.c2, other.Mirror.z));
            if (result == 0) result = Compare(Flags(shape), Flags(otherShape));
            return result;
        }

        private static float4 Flags(in ColliderSettings settings) =>
            new float4((int)settings.Kind, settings.Inside ? 1f : 0f, settings.BonesAsSpheres ? 1f : 0f, 0f);

        private static int Compare(float4 a, float4 b)
        {
            bool4 differ = a != b;
            if (!math.any(differ)) return 0;
            int first = math.tzcnt(math.bitmask(differ));
            return a[first] < b[first] ? -1 : 1;
        }

        // A sphere around everything that the collider covers during the frame, however a chain divides that into steps. The last number is
        // its radius: infinity when it reaches everything, and negative infinity when it touches nothing.
        internal static float4 FindBounds(in ColliderSettings settings, in GlobalPose pose)
        {
            if (!pose.IsKnown || settings.Kind == ColliderKind.None) return new float4(0f, 0f, 0f, float.NegativeInfinity);
            if (settings.Kind == ColliderKind.Plane || settings.Inside) return new float4(0f, 0f, 0f, float.PositiveInfinity);

            // See PoseBlend.World. It turns the short way, so nothing is further from the end than the start.
            PlacedCollider placed = ChainCollision.Place(settings, pose.To);
            float3 arm = placed.Center - pose.To.Position;
            quaternion back = math.mul(pose.From.Rotation, math.conjugate(pose.To.Rotation));
            float moved = math.distance(pose.To.Position, pose.From.Position) + math.distance(math.rotate(back, arm), arm);
            float radius = placed.Radius + placed.HalfHeight + moved;
            radius += kRounding * (radius + math.cmax(math.abs(placed.Center)));
            bool isValid = math.all(math.isfinite(placed.Center)) && radius < float.PositiveInfinity;
            return isValid ? new float4(placed.Center, radius) : new float4(0f, 0f, 0f, float.PositiveInfinity);
        }
    }
}
