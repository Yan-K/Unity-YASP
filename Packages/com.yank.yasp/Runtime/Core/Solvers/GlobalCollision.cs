using Unity.Collections;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // See GlobalCollision.Walk.
    internal struct GlobalWalk
    {
        public float3 Center;
        public float Radius;
        public int Chain;
        public int Word;
        public uint Left;
        public bool UsesNear;
        public bool IsOn;
    }

    // Global colliders where GlobalCollision.Place has put them, so that each of them is placed only once for all the bones and poses that
    // look at it at the same moment of a step. In the order of GlobalData.Sorted.
    //
    // Only for one IslandJob.Execute, which makes it: islands run at the same time, positions are relative to the origin of the block, and
    // they are only right in this frame. Empty arrays: there is none, and every collider is placed whenever it is needed.
    internal struct GlobalPlaces
    {
        // Only those that Known has.
        [NativeDisableParallelForRestriction] public NativeArray<PlacedCollider> Colliders;

        // For each word of bits: X has a bit for each collider that is in Colliders, and Y is the moment that they are placed for, as the bits
        // of the float. At another moment there are none.
        [NativeDisableParallelForRestriction] public NativeArray<uint2> Known;
    }

    // Colliders that every chain in the scene can touch. They push like the ones in the list of the chain, and after all of those.
    //
    // There can be a thousand of them, so nearly all have to be left out quickly: first those that the whole block can't reach, then those
    // that the chain can't reach, and then those that the bone can't reach. The spheres of the first two only guess where the bones go in
    // this frame. A bone that leaves them looks at every collider, so the result is always the same as without any of this.
    internal static class GlobalCollision
    {
        private const int kBits = 32;

        // Of the space that the bones take up now. How far they swing in one frame nearly always fits into it.
        private const float kRoom = 1.5f;

        // Frames with more steps are rare.
        private const float kStepsAhead = 2f;

        // At the start of a frame, when every node has its input pose. IsStill: see GlobalReach.
        public static void FindNear(ref SimData data, bool isStill)
        {
            GlobalData globals = data.Globals;
            if (globals.Count == 0) return;
            float3 lower = float.PositiveInfinity, upper = float.NegativeInfinity;
            float thickness = 0f;
            for (int i = 0; i < data.Chains.Length; i++)
            {
                ChainRecord chain = data.Chains[i];
                if (!chain.Active || !globals.Reach[i].IsOn) continue;
                bool isRunning = data.Clocks[i].State != ClockState.Reset;
                for (int joint = chain.FirstJoint; joint < chain.FirstJoint + chain.JointCount; joint++)
                {
                    Include(data.World[data.Joints[joint].Node].Position, ref lower, ref upper);
                    if (isRunning) Include(data.States[joint].End, ref lower, ref upper);
                    thickness = math.max(thickness, Thickness(data, joint));
                }
            }
            int last = globals.Reach.Length - 1;
            GlobalReach reach = globals.Reach[last];
            reach.IsStill = isStill;
            SetSphere(ref reach, lower, upper, thickness, data.Origin);
            globals.Reach[last] = reach;
            for (int word = 0; word < Words(globals); word++) globals.Near[word] = FindNear(globals, word, AllBits(globals, word), reach);
        }

        // Before the first step of a chain. From and to: what its root hangs from after the last step and at the end of this frame.
        public static void FindNear(ref SimData data, in ChainRecord chain, in WorldPose from, in WorldPose to)
        {
            if (!CanTouch(data, chain)) return;
            GlobalData globals = data.Globals;
            float3 lower = float.PositiveInfinity, upper = float.NegativeInfinity;
            float thickness = 0f;
            Include(from.TransformPoint(data.History[chain.FirstJoint].StepInput.Position), ref lower, ref upper);
            Include(to.TransformPoint(data.History[chain.FirstJoint].Input.Position), ref lower, ref upper);
            for (int joint = chain.FirstJoint; joint < chain.FirstJoint + chain.JointCount; joint++)
            {
                JointState state = data.States[joint];
                Include(state.End, ref lower, ref upper);
                Include(state.End + kStepsAhead * state.Velocity, ref lower, ref upper);
                thickness = math.max(thickness, Thickness(data, joint));
            }
            GlobalReach reach = globals.Reach[chain.Index];
            SetSphere(ref reach, lower, upper, thickness, data.Origin);
            globals.Reach[chain.Index] = reach;

            GlobalReach block = globals.Reach[globals.Reach.Length - 1];
            bool isInside = math.distance(reach.Center, block.Center) + reach.Radius <= block.Radius;
            for (int word = 0; word < Words(globals); word++)
                globals.Near[reach.FirstNear + word] = FindNear(globals, word, isInside ? globals.Near[word] : AllBits(globals, word), reach);
        }

        // See ChainStep.Moment.
        public static void StartStep(ref SimData data, in ChainRecord chain, float moment)
        {
            if (!CanTouch(data, chain)) return;
            GlobalReach reach = data.Globals.Reach[chain.Index];
            reach.Moment = moment;
            data.Globals.Reach[chain.Index] = reach;
        }

        public static bool CanTouch(in SimData data, in ChainRecord chain) => data.Globals.Count > 0 && data.Globals.Reach[chain.Index].IsOn;

        // For IslandJob.Execute, on its own copy of the data: GlobalPlaces for the chains of the island, if any of them can touch a global
        // collider. True if it has made them. Then EndPlaces frees them.
        public static bool StartPlaces(ref SimData data, in Island island)
        {
            if (data.Globals.Count == 0) return false;
            bool any = false;
            for (int i = island.FirstTask; i < island.FirstTask + island.TaskCount && !any; i++)
            {
                SimTask task = data.Tasks[i];
                any = task.Kind == TaskKind.Chain && data.Chains[task.Index].Active && CanTouch(data, data.Chains[task.Index]);
            }
            if (!any) return false;
            data.Globals.Places = new GlobalPlaces
            {
                Colliders = new NativeArray<PlacedCollider>(data.Globals.Count, Allocator.Temp, NativeArrayOptions.UninitializedMemory),
                Known = new NativeArray<uint2>(Words(data.Globals), Allocator.Temp)
            };
            return true;
        }

        public static void EndPlaces(GlobalPlaces places)
        {
            places.Colliders.Dispose();
            places.Known.Dispose();
        }

        // The same as ChainCollision.Push for every one that the bone touches, one after the other.
        public static bool Push(in SimData data, in ChainRecord chain, in CollidingBone bone, ref float3 direction, ref float length)
        {
            if (!CanTouch(data, chain)) return false;
            GlobalData globals = data.Globals;
            GlobalReach reach = globals.Reach[chain.Index];
            var sphere = new BoneSphere(bone, direction, length, data.Origin);
            bool isInside = sphere.IsIn(reach);
            bool touched = false;
            for (int word = 0; word < Words(globals); word++)
            {
                uint left = isInside ? globals.Near[reach.FirstNear + word] : AllBits(globals, word);
                while (left != 0)
                {
                    int bit = math.tzcnt(left);
                    left &= left - 1;
                    if (!sphere.Reaches(globals.Bounds[word * kBits + bit])) continue;
                    int place = globals.Sorted[word * kBits + bit];
                    if (IsIgnored(globals, reach, globals.Poses[place].Id)) continue;
                    if (!ChainCollision.Push(Placed(data, word * kBits + bit, place, reach.Moment), bone, ref direction, ref length)) continue;
                    touched = true;
                    sphere = new BoneSphere(bone, direction, length, data.Origin);
                    if (!isInside || sphere.IsIn(reach)) continue;

                    // It was pushed out of where its colliders are known. Those before this one have already had their turn.
                    isInside = false;
                    left = AllBits(globals, word) & ~(uint)((2ul << bit) - 1ul);
                }
            }
            return touched;
        }

        // For whatever needs more than Push: one global collider after the other that a bone can touch while it turns around its start. Reach is
        // from the start to where the bone and its thickness can end. Call Next until it's false.
        public static GlobalWalk Walk(in SimData data, in ChainRecord chain, float3 start, float reach)
        {
            var walk = new GlobalWalk { Center = start + data.Origin, Radius = reach, Word = -1, Chain = chain.Index, IsOn = CanTouch(data, chain) };
            if (!walk.IsOn) return walk;
            GlobalReach near = data.Globals.Reach[chain.Index];
            walk.UsesNear = near.Radius >= 0f && math.distance(walk.Center, near.Center) + reach <= near.Radius;
            return walk;
        }

        public static bool Next(in SimData data, ref GlobalWalk walk, out PlacedCollider collider)
        {
            collider = default;
            if (!walk.IsOn) return false;
            GlobalData globals = data.Globals;
            GlobalReach reach = globals.Reach[walk.Chain];
            while (true)
            {
                while (walk.Left == 0)
                {
                    if (++walk.Word >= Words(globals))
                    {
                        walk.IsOn = false;
                        return false;
                    }
                    walk.Left = walk.UsesNear ? globals.Near[reach.FirstNear + walk.Word] : AllBits(globals, walk.Word);
                }
                int bit = math.tzcnt(walk.Left);
                walk.Left &= walk.Left - 1;
                if (!IsNear(globals.Bounds[walk.Word * kBits + bit], walk.Center, walk.Radius)) continue;
                int place = globals.Sorted[walk.Word * kBits + bit];
                if (IsIgnored(globals, reach, globals.Poses[place].Id)) continue;
                collider = Placed(data, walk.Word * kBits + bit, place, reach.Moment);
                return true;
            }
        }

        // Place, or what it has already given at this moment. Sorted is the place in GlobalData.Sorted, and place the one in Poses.
        private static PlacedCollider Placed(in SimData data, int sorted, int place, float moment)
        {
            NativeArray<uint2> known = data.Globals.Places.Known;
            if (known.Length == 0) return Place(data, place, moment);
            int word = sorted / kBits;
            uint bit = 1u << (sorted % kBits);
            uint2 entry = known[word];
            if (entry.y != math.asuint(moment)) entry = new uint2(0u, math.asuint(moment));
            NativeArray<PlacedCollider> colliders = data.Globals.Places.Colliders;
            if ((entry.x & bit) != 0) return colliders[sorted];
            PlacedCollider collider = Place(data, place, moment);
            colliders[sorted] = collider;
            known[word] = new uint2(entry.x | bit, entry.y);
            return collider;
        }

        // Where it is in a step, the same way as ChainStep.ColliderWorld.
        private static PlacedCollider Place(in SimData data, int place, float moment)
        {
            GlobalData globals = data.Globals;
            GlobalPose pose = globals.Poses[place];
            WorldPose from = pose.From, to = pose.To;
            from.Position -= data.Origin;
            to.Position -= data.Origin;
            if (globals.Reach[globals.Reach.Length - 1].IsStill || SimData.IsJump(to.Position - from.Position, data.JumpDistance)) from = to;
            return ChainCollision.Place(globals.Settings[place], PoseBlend.World(from, to, moment));
        }

        private static bool IsIgnored(in GlobalData globals, in GlobalReach reach, int id)
        {
            for (int i = reach.FirstIgnored; i < reach.FirstIgnored + reach.IgnoredCount; i++)
                if (globals.Ignored[i] == id) return true;
            return false;
        }

        private static uint FindNear(in GlobalData globals, int word, uint candidates, in GlobalReach reach)
        {
            uint near = 0;
            for (; candidates != 0; candidates &= candidates - 1)
            {
                int bit = math.tzcnt(candidates);
                if (IsNear(globals.Bounds[word * kBits + bit], reach.Center, reach.Radius)) near |= 1u << bit;
            }
            return near;
        }

        // Radius: negative for something without any thickness. Only planes and the inside of colliders can touch that.
        private static bool IsNear(float4 bounds, float3 center, float radius)
        {
            if (bounds.w == float.PositiveInfinity) return true;
            float reach = bounds.w + radius;
            return radius >= 0f && reach > 0f && math.distancesq(bounds.xyz, center) <= reach * reach;
        }

        private static int Words(in GlobalData globals) => (globals.Count + kBits - 1) / kBits;

        private static uint AllBits(in GlobalData globals, int word)
        {
            int count = globals.Count - word * kBits;
            return count >= kBits ? uint.MaxValue : (1u << count) - 1u;
        }

        // Of the bone of a joint, in the world. Only for the spheres, so it can be the one of the pose before the step.
        private static float Thickness(in SimData data, int joint)
        {
            JointSettings settings = data.JointSettings[joint];
            return math.max(settings.StartRadius, settings.EndRadius) * math.cmax(math.abs(data.World[data.Joints[joint].Node].LossyScale));
        }

        private static void Include(float3 point, ref float3 lower, ref float3 upper)
        {
            lower = math.min(lower, point);
            upper = math.max(upper, point);
        }

        private static void SetSphere(ref GlobalReach reach, float3 lower, float3 upper, float thickness, float3 origin)
        {
            reach.Center = (lower + upper) / 2f + origin;
            reach.Radius = thickness > 0f ? kRoom * math.distance(lower, upper) / 2f + thickness : -1f;
            if (math.all(math.isfinite(reach.Center)) && reach.Radius < float.PositiveInfinity) return;

            // No bone is in this one, so each of them looks at every collider.
            reach.Center = 0f;
            reach.Radius = -1f;
        }

        // Around a whole bone, in the world.
        private readonly struct BoneSphere
        {
            private readonly float3 _start;
            private readonly float3 _end;
            private readonly float3 _middle;
            private readonly float _thickness;
            private readonly float _radius;

            public BoneSphere(in CollidingBone bone, float3 direction, float length, float3 origin)
            {
                _start = bone.Start + origin;
                _end = _start + length * direction;
                _middle = _start + length / 2f * direction;
                _thickness = math.max(bone.StartRadius, bone.EndRadius);
                _radius = _thickness > 0f ? length / 2f + _thickness : -1f;
            }

            // Whether the colliders of the chain are all that the bone can touch. What has no thickness only touches those that are always
            // among them.
            public bool IsIn(in GlobalReach reach)
            {
                if (_radius < 0f) return true;
                float room = reach.Radius - _thickness;
                return room >= 0f && math.max(math.distancesq(_start, reach.Center), math.distancesq(_end, reach.Center)) <= room * room;
            }

            public bool Reaches(float4 bounds) => IsNear(bounds, _middle, _radius);
        }
    }
}
