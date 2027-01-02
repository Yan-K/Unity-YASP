using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // What ChainGrab works out for one joint in a step. Nothing of it is kept for the next one. Positions are relative to the origin of the block.
    public struct GrabbedJoint
    {
        // The best pose so far, only with Leads: where the end of the bone goes, how long the bone is then, as a multiple of the rest pose and
        // without Stretch, and the local rotation of the joint.
        public float3 Goal;
        public float GoalStretch;
        public float GoalLength;
        public float GoalPart;
        public quaternion GoalRotation;

        // The pose that is being tried. Bone goes from Place to the end of the bone, and OwnBone is the same without Stretch. EndMove is the one of
        // JointState, and Depth is how far the bone is inside of colliders.
        public float3 Place;
        public float3 Bone;
        public float3 OwnBone;
        public float3 EndMove;
        public quaternion Rotation;
        public float Depth;
        public float Stretch;

        // How far the end of the bone is from where it would be if nobody held it, squared.
        public float Unrest;

        // Stretch as a part of what is allowed: 1 is StretchLimit, and -1 is SquashLimit.
        public float Part;

        // The closest joint above with Leads, or -1. Turning that one moves this one.
        public int Above;

        // The joints that have this one as Above: how many, and the sum of where they are and of where they should go. ChainGrab.TurnEach has the
        // ones that are held here instead.
        public int BelowCount;
        public float3 PlacesBelow;
        public float3 WantedBelow;

        // Only for a joint that is held: where the hand is, how far that is inside of colliders, and the closest place outside.
        public float3 Hand;
        public float HandDepth;
        public float3 Outside;

        // From ChainGrab.FindBend: which way it should be from here to the joints below. Zero: that doesn't matter.
        public float3 BendWay;

        private byte _isMoved;
        private byte _leads;

        // It is held, or above one that is.
        public bool IsMoved
        {
            readonly get => _isMoved != 0;
            set => _isMoved = value ? (byte)1 : (byte)0;
        }

        // It has a bone, and turning that moves a joint that is held.
        public bool Leads
        {
            readonly get => _leads != 0;
            set => _leads = value ? (byte)1 : (byte)0;
        }
    }

    // Finds the pose of the bones between the root and the joints that are held, before ChainSolver moves anything. Those bones then go there
    // instead of to their rest pose. All others don't notice anything, so a branch that nobody holds and everything below a hand just hang along.
    //
    // It starts from where the bones are going by themselves, and goes back and forth: from the hand to the root every joint goes where the
    // one below needs it, and from the root to the hand every bone points to where the next joint should be, as far as limits and colliders
    // let it. When the hand can't be reached that way, it goes on from the best pose so far and turns one bone after the other closer to the hand.
    //
    // A pose that doesn't reach the hand is only replaced by one that gets closer. So a hand that is out of reach can't make the bones shake,
    // even where a limit and a collider push them in different directions. And while the hand keeps still, a pose that reaches it is only replaced by
    // one that is closer to what the bones do by themselves. Without that, bones that are bent into a circle would push each other around forever.
    // A hand inside of a collider counts as reached where the joint is as close to it as the collider lets it be.
    internal static class ChainGrab
    {
        // How often it goes back and forth, and when it starts to bend all bones to the right distance.
        private const int kRounds = 14;
        private const int kStraightenAfter = 5;

        // How often it turns each bone.
        private const int kTurnRounds = 12;

        // For one bone: between colliders and the limit, and out of one collider.
        private const int kSettleRounds = 4;
        private const int kPushes = 6;

        // All of these are parts of the length of the chain. Closer than the first one, the joint is in the hand. The second one is only rounding
        // errors, also of the distance to the hand. Hands that are further away than the third one are brought closer, or nothing would be left of
        // the length of the chain in a float: see BringCloser.
        private const float kReached = 2e-6f;
        private const float kRounding = 2e-7f;
        private const float kFurthest = 4f;

        // The hand keeps still when the last pose is closer to it than this.
        private const float kStill = 2e-3f;

        // How much closer to the hand another pose has to be, for each length of the chain that the bones have to move for it. They don't jump to the
        // other side of a collider for nothing.
        private const float kJump = 0.05f;

        // Being inside a collider is worse than being away from the hand.
        private const float kDepthCost = 10f;

        // Bones that have too much space go to their rest pose by this part of the way in each step at most. Faster than that, they could flip over.
        private const float kEase = 0.3f;

        // How much closer to what the bones do by themselves a pose has to be.
        private const float kCalmer = 1e-4f;

        private enum Start : byte
        {
            // The pose that the last step was going to.
            Last,

            // Where the bones go if nobody holds them.
            Free,

            // Each bone points to where the next joint should be: see FindWanted.
            Wanted,

            // The local rotations: see TurnEach.
            Turned,

            Best
        }

        private struct Result
        {
            public float Cost;
            public float Unrest;
            public bool IsReached;

            // A hand is inside of a collider, so there can be many poses that are equally good.
            public bool IsInside;
        }

        // See ChainStep.ShownPart. Pinned: how much of the way to its input pose the pin of the joint takes it in each step.
        public static float ShownPart(in ChainRecord chain, in JointSettings settings, in ChainStep step, float pinned) =>
            chain.GrabFollow >= 1f ? 1f : step.ShownPart(math.lerp(math.lerp(settings.ReturnStrength, 1f, chain.GrabFollow), 1f, pinned));

        // Where a bone is pulled to that goes to a hand. Straight to the goal it would come to its own start when that is behind it, and stay there.
        public static float3 FindTarget(in GrabbedJoint joint, float3 start, float3 from)
        {
            float3 way = joint.Goal - start;
            ChainSolver.TryDirection(way, math.down(), out float3 direction, out float length);
            ChainSolver.TryDirection(from - start, direction, out float3 now, out _);
            if (math.dot(now, direction) >= 0f) return joint.Goal;

            // A quarter of a turn on the same way. Exactly behind it, the axis can be any.
            quaternion turn = BoneRules.Turn(now, direction);
            float3 axis = math.normalizesafe(turn.value.xyz);
            return start + length * math.cross(axis, now);
        }

        // How long the bone is at its goal without Stretch. With uneven scale, that isn't the length of the rest pose.
        public static float OwnLength(in GrabbedJoint joint, in ChainSolver.RestBone rest) => joint.GoalLength > 0f ? joint.GoalLength : rest.Length;

        // Only called for a chain that is grabbed. Fills GrabbedJoints, and changes World below the root.
        public static void FindGoals(ref SimData data, in ChainRecord chain, in ChainStep step)
        {
            FindWay(ref data, chain);
            TryPose(ref data, chain, step, Start.Last);
            float size = FindHands(ref data, chain, step);
            Result best = Rate(data, chain, size);
            Keep(ref data, chain);

            // Going on from the last pose only follows the hand. The free bones also swing.
            float unrest = float.PositiveInfinity;
            if (best.Cost < kStill * size)
            {
                if (!best.IsReached) GoBackAndForth(ref data, chain, step, size, unrest, ref best);
                if (best.IsReached) unrest = best.Unrest;
            }
            TryPose(ref data, chain, step, Start.Free);
            GoBackAndForth(ref data, chain, step, size, unrest, ref best);
            if (!best.IsReached) TurnBones(ref data, chain, step, size, ref best);
            if (!step.IsPreview) Remember(ref data, chain);
        }

        // From the pose that was tried last. Unrest: one that reaches the hand has to have less of it.
        private static void GoBackAndForth(ref SimData data, in ChainRecord chain, in ChainStep step, float size, float unrest, ref Result best)
        {
            for (int i = 0; i < kRounds; i++)
            {
                FindParts(ref data, chain);
                if (i >= kStraightenAfter) FindBend(ref data, chain);
                FindWanted(ref data, chain);
                TryPose(ref data, chain, step, Start.Wanted);

                Result result = Rate(data, chain, size);
                bool takes = result.IsReached && !result.IsInside ? result.Unrest < (1f - kCalmer) * unrest : IsBetter(data, chain, result, best, size);
                if (takes)
                {
                    best = result;
                    Keep(ref data, chain);
                }
                if (result.IsReached) return;
            }
        }

        private static void TurnBones(ref SimData data, in ChainRecord chain, in ChainStep step, float size, ref Result best)
        {
            TryPose(ref data, chain, step, Start.Best);
            bool hasFailed = false;
            for (int i = 0; i < kTurnRounds; i++)
            {
                if (i % 2 == 0) TurnEach(ref data, chain, step);
                else FindBetterParts(ref data, chain);
                TryPose(ref data, chain, step, Start.Turned);
                Result result = Rate(data, chain, size);
                if (IsBetter(data, chain, result, best, size))
                {
                    hasFailed = false;
                    best = result;
                    Keep(ref data, chain);
                    if (result.IsReached) return;
                    continue;
                }

                // Neither of them helps any more.
                if (hasFailed) return;
                hasFailed = true;
                TryPose(ref data, chain, step, Start.Best);
            }
        }

        // Which joints are above one that is held.
        private static void FindWay(ref SimData data, in ChainRecord chain)
        {
            int end = chain.FirstJoint + chain.JointCount;
            for (int i = chain.FirstJoint; i < end; i++) data.GrabbedJoints[i] = new GrabbedJoint { IsMoved = data.Grabs[i].Active, Above = -1 };
            for (int i = end - 1; i > chain.FirstJoint; i--)
            {
                if (!data.GrabbedJoints[i].IsMoved) continue;
                int parent = data.Joints[i].Parent;
                GrabbedJoint above = data.GrabbedJoints[parent];
                above.IsMoved = true;
                above.Leads = data.Joints[parent].End >= 0 && !JointPin.IsFixed(data, parent);
                data.GrabbedJoints[parent] = above;
            }
        }

        // For going up from a joint that is held, over GrabbedJoint.Above. The way ends at the next hand, as only that one decides about what is above it.
        private static int FindNextAbove(in SimData data, int joint) => data.Grabs[joint].Active ? -1 : data.GrabbedJoints[joint].Above;

        // From the root to the ends, with everything that can stop a bone.
        private static void TryPose(ref SimData data, in ChainRecord chain, in ChainStep step, Start start)
        {
            // Already reported by ChainSolver.
            SimErrors errors = SimErrors.None;
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                if (!joint.IsMoved) continue;
                JointRecord record = data.Joints[i];
                GrabbedJoint parent = default;
                if (record.Parent >= 0)
                {
                    parent = data.GrabbedJoints[record.Parent];
                    Hierarchy.UpdateWay(ref data, data.Joints[record.Parent].Node, record.Node);
                }

                ChainSolver.HangingJoint hanging = ChainSolver.Hang(data, i, step, parent.EndMove, ref errors);
                joint.Leads &= hanging.HasBone;
                joint.Above = record.Parent < 0 ? -1 : parent.Leads ? record.Parent : parent.Above;
                joint.Place = hanging.World.Position;
                if (joint.Above >= 0 && (joint.Leads || data.Grabs[i].Active))
                {
                    GrabbedJoint above = data.GrabbedJoints[joint.Above];
                    above.PlacesBelow += joint.Place;
                    above.BelowCount++;
                    data.GrabbedJoints[joint.Above] = above;
                }

                WorldPose world = hanging.World;
                if (joint.Leads)
                {
                    JointSettings settings = data.JointSettings[i];
                    JointState state = ChainSolver.StartState(data, i, hanging, out bool isNew);
                    ChainSolver.RestBone rest = ChainSolver.FindRest(data, i, hanging, state, step);
                    float3 direction = FindDirection(data, chain, step, i, start, hanging, rest, state, isNew, settings, ref joint);
                    joint.Stretch = 1f + joint.Part * (joint.Part > 0f ? settings.StretchLimit : settings.SquashLimit);

                    LocalPose pose = hanging.Pose;
                    pose.Rotation = Settle(data, chain, hanging, settings, rest, joint.Stretch, direction, out joint.Depth);

                    // Where nothing stops it, the last pose stays the same to the last bit. Turned to a direction and back in every step, it could
                    // creep away, as slowly as rounding errors, until another pose is better and the bones jump there.
                    if (start == Start.Last && data.Grabs[i].HasPose && IsSame(pose.Rotation, joint.Rotation)) pose.Rotation = joint.Rotation;
                    world = hanging.Parent.Child(pose);
                    joint.Rotation = pose.Rotation;
                    joint.EndMove = (joint.Stretch - 1f) * hanging.End;
                    joint.OwnBone = math.mul(world.Linear, hanging.End);
                    joint.Bone = joint.Stretch * joint.OwnBone;
                    joint.Unrest = math.distancesq(joint.Bone, rest.Length * rest.Aim);
                    joint.BelowCount = 0;
                    joint.PlacesBelow = float3.zero;
                }
                data.World[record.Node] = world;
                data.GrabbedJoints[i] = joint;
            }
        }

        // Rotations that only rounding errors could tell apart: at most about 2e-6 radians.
        private static bool IsSame(quaternion a, quaternion b) => math.lengthsq(a.value - b.value) < 1e-12f;

        // Of one bone in the world, before anything stops it. Sets Part too, except where something else has done that.
        private static float3 FindDirection(in SimData data, in ChainRecord chain, in ChainStep step, int index, Start start, in ChainSolver.HangingJoint hanging,
            in ChainSolver.RestBone rest, in JointState state, bool isNew, in JointSettings settings, ref GrabbedJoint joint)
        {
            JointGrab last = data.Grabs[index];
            if (start == Start.Last && last.HasPose)
            {
                joint.Rotation = last.Rotation;
                joint.Part = last.Part;
            }
            else if (start == Start.Best)
            {
                joint.Rotation = joint.GoalRotation;
                joint.Part = joint.GoalPart;
            }
            else if (start == Start.Wanted)
            {
                // Everything is still where it was in the last try, except for Place. The joint below doesn't have to be at the end of the bone.
                ChainSolver.TryDirection(joint.OwnBone, rest.Direction, out float3 bone, out _);
                if (!ChainSolver.TryDirection(joint.PlacesBelow, bone, out float3 now, out _)) return bone;
                if (!ChainSolver.TryDirection(joint.WantedBelow - joint.Place, now, out float3 wanted, out _)) return bone;
                return math.rotate(BoneRules.Turn(now, wanted), bone);
            }
            else if (start != Start.Turned)
            {
                float stretch = settings.CanStretch ? state.Length / rest.Length : 1f;
                float most = stretch > 1f ? settings.StretchLimit : settings.SquashLimit;
                float part = most > 0f ? math.clamp((stretch - 1f) / most, -1f, 1f) : 0f;
                float3 end = ChainSolver.Carry(state, isNew, settings, step);
                if (start == Start.Free) end += FindFreeMove(chain, settings, rest, end, state);
                joint.Part = part;
                ChainSolver.TryDirection(end - rest.Start, rest.Direction, out float3 free, out _);
                return free;
            }

            float3x3 turned = hanging.Parent.Child(new LocalPose(hanging.Pose.Position, joint.Rotation, hanging.Pose.Scale)).Linear;
            ChainSolver.TryDirection(math.mul(turned, hanging.End), rest.Direction, out float3 direction, out _);
            return direction;
        }

        // Without GrabFollow the bones get slower on their way to the goal, so the goal itself has no speed.
        private static float3 FindFreeMove(in ChainRecord chain, JointSettings settings, in ChainSolver.RestBone rest, float3 from, in JointState state)
        {
            float3 aim = rest.Start + rest.Length * rest.Aim;
            settings.ReturnStrength = math.min(settings.ReturnStrength, kEase);
            return math.lerp(kEase * (aim - from), ChainSolver.FreeMove(chain, settings, rest, from, aim, state), chain.GrabFollow);
        }

        // The local rotation for a bone that should point in this direction: out of all colliders and within the limit. If that isn't possible, the
        // limit counts, as in ChainSolver. Depth is what is left then.
        private static quaternion Settle(in SimData data, in ChainRecord chain, in ChainSolver.HangingJoint hanging, in JointSettings settings,
            in ChainSolver.RestBone rest, float stretch, float3 direction, out float depth)
        {
            depth = 0f;
            if (!ChainSolver.CanCollide(data, chain)) return ChainSolver.Turn(hanging, direction, settings.Limit, false);
            float length = stretch * rest.Length;
            CollidingBone bone = ChainSolver.Thicken(settings, rest);
            quaternion rotation = hanging.Pose.Rotation;
            for (int i = 0; i < kSettleRounds; i++)
            {
                if (!PushOut(data, chain, bone, length, ref direction) && i > 0) return rotation;
                rotation = ChainSolver.Turn(hanging, direction, settings.Limit, false);
                if (settings.Limit.Kind == LimitKind.None) break;
                float3x3 turned = hanging.Parent.Child(new LocalPose(hanging.Pose.Position, rotation, hanging.Pose.Scale)).Linear;
                ChainSolver.TryDirection(math.mul(turned, hanging.End), direction, out direction, out _);
            }
            var colliders = new Colliders(data, chain, bone, length);
            while (colliders.Next(data, chain, out PlacedCollider collider))
                if (IsTouching(collider, bone, direction, length, out _, out float left)) depth += left;
            return rotation;
        }

        // Only turns the bone. False if it didn't have to.
        public static bool PushOut(in SimData data, in ChainRecord chain, in CollidingBone bone, float length, ref float3 direction)
        {
            bool touched = false;
            var colliders = new Colliders(data, chain, bone, length);
            while (colliders.Next(data, chain, out PlacedCollider collider)) touched |= PushOut(collider, bone, length, ref direction);
            return touched;
        }

        // Those of the list of the chain, and then the global ones that a bone can touch while it turns around its start, like in ChainSolver.Collide.
        private struct Colliders
        {
            private int _next;
            private GlobalWalk _global;

            public Colliders(in SimData data, in ChainRecord chain, in CollidingBone bone, float length)
            {
                _next = chain.FirstCollider;
                _global = GlobalCollision.Walk(data, chain, bone.Start, length + math.max(bone.StartRadius, bone.EndRadius));
            }

            public bool Next(in SimData data, in ChainRecord chain, out PlacedCollider collider)
            {
                if (_next < chain.FirstCollider + chain.ColliderCount)
                {
                    collider = data.PlacedColliders[_next++];
                    return true;
                }
                return GlobalCollision.Next(data, ref _global, out collider);
            }
        }

        // Where a collider touches the middle of a bone, moving the end by the depth there isn't enough. What is left after that tells how much is.
        private static bool PushOut(in PlacedCollider collider, in CollidingBone bone, float length, ref float3 direction)
        {
            float last = 0f;
            for (int i = 0; i < kPushes; i++)
            {
                if (!IsTouching(collider, bone, direction, length, out float3 way, out float depth)) return i > 0;
                float move = depth < last ? math.min(depth / (1f - depth / last), length) : depth;
                last = depth;
                if (!ChainSolver.TryDirection(length * direction + move * way, direction, out direction, out _)) return true;
            }
            return true;
        }

        private static bool IsTouching(in PlacedCollider collider, in CollidingBone bone, float3 direction, float length, out float3 way, out float depth)
        {
            way = float3.zero;
            depth = 0f;
            return !ChainCollision.IsOutOfReach(collider, bone, direction, length) && ChainCollision.Touches(collider, bone, direction, length, out way, out depth);
        }

        // Where the hands are in this step. The result is how long the chain can get.
        private static float FindHands(ref SimData data, in ChainRecord chain, in ChainStep step)
        {
            float size = 0f;
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                if (!data.Grabs[i].Active) continue;
                GrabbedJoint held = data.GrabbedJoints[i];
                float longest = 0f;
                float3 start = held.Place, from = held.Place;
                bool isOwn = true;
                for (int k = held.Above; k >= 0; k = data.GrabbedJoints[k].Above)
                {
                    GrabbedJoint joint = data.GrabbedJoints[k];
                    longest += math.distance(start, joint.Place) + data.JointSettings[k].StretchLimit * math.length(joint.OwnBone);
                    start = joint.Place;

                    // Where the bones start that only this hand moves: at the next hand above, or at the root.
                    if (isOwn) from = joint.Place;
                    isOwn &= !data.Grabs[k].Active;
                }
                held.Hand = BringCloser(data.Grabs[i].At(step.Moment), from, kFurthest * longest);
                held.Outside = held.Hand;
                if (held.Above >= 0 && TryLeaveColliders(data, chain, held, longest, out float3 outside))
                {
                    held.Outside = outside;
                    held.HandDepth = math.distance(outside, held.Hand);
                }
                data.GrabbedJoints[i] = held;
                size = math.max(size, longest);
            }
            return math.max(size, 1e-6f);
        }

        // A hand that is further away than that from where its bones start, brought closer on the way from there. Bones that point to it then point
        // to the hand. Half of the way can't get too large for a float, and its square can't once it is divided by its largest part.
        private static float3 BringCloser(float3 hand, float3 from, float furthest)
        {
            float3 half = 0.5f * hand - 0.5f * from;
            float largest = math.cmax(math.abs(half));
            if (!(largest > 0f)) return hand;
            float3 way = half / largest;
            float length = math.length(way);
            return largest * length > 0.5f * furthest ? from + furthest / length * way : from + 2f * half;
        }

        // Where a joint can be that a hand pulls into a collider: the closest place outside. False if the hand isn't inside, or if there is no such place.
        private static bool TryLeaveColliders(in SimData data, in ChainRecord chain, in GrabbedJoint held, float size, out float3 outside)
        {
            outside = held.Hand;
            GrabbedJoint above = data.GrabbedJoints[held.Above];
            if (!ChainSolver.CanCollide(data, chain) || math.distance(above.Place + above.Bone, held.Place) > kReached * size) return false;
            float scale = math.cmax(math.abs(data.World[data.Joints[held.Above].Node].LossyScale));
            var end = new CollidingBone { StartRadius = data.JointSettings[held.Above].EndRadius * scale, EndRadius = data.JointSettings[held.Above].EndRadius * scale };
            bool isInside = false;
            for (int i = 0; i < kPushes; i++)
            {
                bool touched = false;
                end.Start = outside;
                var colliders = new Colliders(data, chain, end, 0f);
                while (colliders.Next(data, chain, out PlacedCollider collider))
                {
                    end.Start = outside;
                    if (!ChainCollision.Touches(collider, end, math.down(), 0f, out float3 way, out float depth) || !(depth > kRounding * size)) continue;

                    // Not exactly the middle of it, where one way out is as good as the other.
                    if (!isInside) outside += kReached * size * new float3(0.6f, 0.48f, 0.64f);
                    end.Start = outside;
                    ChainCollision.Touches(collider, end, math.down(), 0f, out way, out depth);
                    isInside = touched = true;
                    outside += depth * way;
                }
                if (!touched) return isInside;
            }
            return false;
        }

        // Bones only get longer when the hand is too far away for straight ones. All of them by the same part of what they are allowed to. Where
        // something is in the way, or the hand is too close for folded bones, FindBetterParts goes on from there.
        private static void FindParts(ref SimData data, in ChainRecord chain)
        {
            int end = chain.FirstJoint + chain.JointCount;
            for (int i = chain.FirstJoint; i < end; i++)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                joint.Part = 0f;
                data.GrabbedJoints[i] = joint;
            }
            for (int i = chain.FirstJoint; i < end; i++)
            {
                if (!data.Grabs[i].Active) continue;
                GrabbedJoint held = data.GrabbedJoints[i];

                // Where straight bones end, as they are in the rest pose, and with all that is allowed.
                float furthest = 0f, furthestAllowed = 0f;
                float3 below = held.Place;
                for (int k = held.Above; k >= 0; k = FindNextAbove(data, k))
                {
                    GrabbedJoint joint = data.GrabbedJoints[k];
                    JointSettings settings = data.JointSettings[k];
                    float3 bone = joint.OwnBone;
                    float3 lever = below - joint.Place - (joint.Stretch - 1f) * bone;
                    below = joint.Place;
                    furthest += math.length(lever);
                    furthestAllowed += math.length(lever + settings.StretchLimit * bone);
                }
                float distance = math.distance(held.Outside, below);
                float part = 0f;
                if (distance > furthest && furthestAllowed > furthest) part = math.min(1f, (distance - furthest) / (furthestAllowed - furthest));

                // Where two hands need the same bone, the one that needs more gets it.
                for (int k = held.Above; k >= 0; k = FindNextAbove(data, k))
                {
                    GrabbedJoint joint = data.GrabbedJoints[k];
                    if (math.abs(part) > math.abs(joint.Part)) joint.Part = part;
                    data.GrabbedJoints[k] = joint;
                }
            }
        }

        // For GrabbedJoint.BendWay: bends all bones more or less until the last one ends at the distance of the hand. With nothing in the way that is
        // much faster than going back and forth, above all when the hand is nearly as far away as the bones can reach.
        private static void FindBend(ref SimData data, in ChainRecord chain)
        {
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                GrabbedJoint held = data.GrabbedJoints[i];
                if (!data.Grabs[i].Active || held.Above < 0) continue;
                int root = held.Above;
                for (int k = root; k >= 0; k = FindNextAbove(data, k)) root = k;
                float3 start = data.GrabbedJoints[root].Place;
                if (!ChainSolver.TryDirection(held.Outside - start, float3.zero, out float3 toward, out float distance) || math.all(toward == 0f)) continue;

                ChainSolver.TryDirection(held.Place - start, toward, out float3 now, out _);
                quaternion turn = BoneRules.Turn(now, toward);
                float part = FindStraightness(data, held, turn, toward, distance);
                if (part == 0f) continue;
                float3 below = held.Place;
                for (int k = held.Above; k >= 0; k = FindNextAbove(data, k))
                {
                    GrabbedJoint joint = data.GrabbedJoints[k];
                    joint.BendWay = Straighten(math.rotate(turn, below - joint.Place), toward, part);
                    below = joint.Place;
                    data.GrabbedJoints[k] = joint;
                }
            }
        }

        // The direction of a bone that turns this part of the way toward the hand.
        private static float3 Straighten(float3 lever, float3 toward, float part) => math.normalizesafe(math.lerp(math.normalizesafe(lever), toward, part));

        // The part that makes the last bone end at this distance, or 0 if it already is that far away. Turn is for all of them.
        private static float FindStraightness(in SimData data, in GrabbedJoint held, quaternion turn, float3 toward, float distance)
        {
            float low = 0f, high = 1f;
            for (int i = 0; i < 24; i++)
            {
                float part = i == 0 ? 0f : 0.5f * (low + high);
                float reached = 0f;
                float3 below = held.Place;
                for (int k = held.Above; k >= 0; k = FindNextAbove(data, k))
                {
                    float3 lever = below - data.GrabbedJoints[k].Place;
                    below = data.GrabbedJoints[k].Place;
                    reached += math.length(lever) * math.dot(Straighten(math.rotate(turn, lever), toward, part), toward);
                }
                if (reached < distance) low = part;
                else if (i == 0) return 0f;
                else high = part;
            }
            return high;
        }

        // From the hands back to the root: where each joint has to be so that the one below it can be where it should be.
        private static void FindWanted(ref SimData data, in ChainRecord chain)
        {
            int end = chain.FirstJoint + chain.JointCount;
            for (int i = chain.FirstJoint; i < end; i++)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                joint.WantedBelow = float3.zero;
                data.GrabbedJoints[i] = joint;
            }
            for (int i = end - 1; i >= chain.FirstJoint; i--)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                bool held = data.Grabs[i].Active;
                if (!held && !joint.Leads) continue;

                // Where several joints hang from this one, what counts is the middle of them.
                float3 wanted = joint.Outside;
                if (joint.Leads)
                {
                    joint.WantedBelow /= joint.BelowCount;
                    float3 lever = joint.PlacesBelow / joint.BelowCount - joint.Place;
                    if (math.all(joint.BendWay == 0f)) joint.BendWay = math.normalizesafe(joint.WantedBelow - joint.Place, math.normalizesafe(lever));
                    if (!held) wanted = joint.WantedBelow - math.length(lever) * joint.BendWay;

                    // From here on relative to this joint.
                    joint.PlacesBelow = lever;
                }
                joint.BendWay = float3.zero;
                data.GrabbedJoints[i] = joint;
                if (joint.Above < 0) continue;
                GrabbedJoint above = data.GrabbedJoints[joint.Above];
                above.WantedBelow += wanted;
                data.GrabbedJoints[joint.Above] = above;
            }
        }

        // From the hands back to the root: turns each joint so that the held one comes as close to its hand as that joint alone can bring it. What hangs
        // from it turns along.
        private static void TurnEach(ref SimData data, in ChainRecord chain, in ChainStep step)
        {
            int end = chain.FirstJoint + chain.JointCount;
            for (int i = chain.FirstJoint; i < end; i++)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                joint.WantedBelow = joint.PlacesBelow = float3.zero;
                joint.BelowCount = 0;
                data.GrabbedJoints[i] = joint;
            }
            for (int i = end - 1; i >= chain.FirstJoint; i--)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                bool held = data.Grabs[i].Active;
                if (!held && !joint.Leads) continue;
                float3 places = joint.PlacesBelow;
                if (joint.Leads)
                {
                    float3 lever = places / joint.BelowCount - joint.Place;
                    float3 wanted = joint.WantedBelow / joint.BelowCount - joint.Place;
                    if (TryTurn(data, chain, step, i, lever, wanted, ref joint, out float3 turned)) places = joint.BelowCount * (joint.Place + turned);
                }
                data.GrabbedJoints[i] = joint;
                if (joint.Above < 0) continue;
                GrabbedJoint above = data.GrabbedJoints[joint.Above];
                above.PlacesBelow += held ? joint.Place : places;
                above.WantedBelow += held ? joint.Hand : joint.WantedBelow;
                above.BelowCount += held ? 1 : joint.BelowCount;
                data.GrabbedJoints[joint.Above] = above;
            }
        }

        // Lever goes from the joint to what it should bring to Wanted. Both are relative to the joint. Sets Rotation.
        private static bool TryTurn(in SimData data, in ChainRecord chain, in ChainStep step, int index, float3 lever, float3 wanted, ref GrabbedJoint joint, out float3 turned)
        {
            turned = lever;
            if (!ChainSolver.TryDirection(lever, float3.zero, out float3 now, out _) || !ChainSolver.TryDirection(wanted, float3.zero, out float3 toward, out _)) return false;
            if (math.all(now == 0f) || math.all(toward == 0f)) return false;

            JointRecord record = data.Joints[index];
            SimErrors errors = SimErrors.None;
            ChainSolver.HangingJoint hanging = ChainSolver.Hang(data, index, step, record.Parent >= 0 ? data.GrabbedJoints[record.Parent].EndMove : float3.zero, ref errors);
            ChainSolver.RestBone rest = ChainSolver.FindRest(data, index, hanging, data.States[index], step);
            ChainSolver.TryDirection(joint.OwnBone, rest.Direction, out float3 bone, out _);
            quaternion turn = BoneRules.Turn(now, toward);
            quaternion before = data.World[record.Node].Rotation;

            // A limit or collider can make all of the turn worse than some of it, and a part of it can be closer than a larger one. Only the closest
            // counts: one that is closer only by rounding errors could hide another one that is much closer.
            float closest = math.distancesq(lever, wanted);
            bool isCloser = false;
            for (float part = 1f; part > 0.1f; part *= 0.4f)
            {
                float3 direction = math.rotate(math.slerp(quaternion.identity, turn, part), bone);
                quaternion rotation = Settle(data, chain, hanging, data.JointSettings[index], rest, joint.Stretch, direction, out _);
                WorldPose world = hanging.Parent.Child(new LocalPose(hanging.Pose.Position, rotation, hanging.Pose.Scale));
                float3 moved = math.rotate(math.mul(world.Rotation, math.conjugate(before)), lever);
                float distance = math.distancesq(moved, wanted);
                if (!(distance < closest)) continue;
                closest = distance;
                isCloser = true;
                joint.Rotation = rotation;
                turned = moved;
            }
            return isCloser;
        }

        // Without turning anything: the length of the bones on the way to a hand that brings the joint closest to it.
        private static void FindBetterParts(ref SimData data, in ChainRecord chain)
        {
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                GrabbedJoint held = data.GrabbedJoints[i];
                if (!data.Grabs[i].Active || held.Above < 0) continue;
                float3 longer = float3.zero, shorter = float3.zero;
                for (int k = held.Above; k >= 0; k = FindNextAbove(data, k))
                {
                    float3 bone = data.GrabbedJoints[k].OwnBone;
                    longer += data.JointSettings[k].StretchLimit * bone;
                    shorter += data.JointSettings[k].SquashLimit * bone;
                }
                float3 left = held.Hand - held.Place;
                float part = data.GrabbedJoints[held.Above].Part;
                bool isLonger = part > 0f || (part == 0f && math.dot(left, longer) > 0f);
                float3 change = isLonger ? longer : shorter;
                float square = math.lengthsq(change);
                if (!(square > 0f)) continue;
                part = math.clamp(part + math.dot(left, change) / square, isLonger ? 0f : -1f, isLonger ? 1f : 0f);
                for (int k = held.Above; k >= 0; k = FindNextAbove(data, k))
                {
                    GrabbedJoint joint = data.GrabbedJoints[k];
                    joint.Part = part;
                    data.GrabbedJoints[k] = joint;
                }
            }
        }

        private static Result Rate(in SimData data, in ChainRecord chain, float size)
        {
            var result = new Result { IsReached = true };
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                float left = data.Grabs[i].Active && joint.Above >= 0 ? math.max(0f, math.distance(joint.Place, joint.Hand) - joint.HandDepth) : 0f;
                result.Cost += left + kDepthCost * joint.Depth;

                result.Unrest += joint.Unrest;
                result.IsInside |= joint.HandDepth > 0f;
                result.IsReached &= left <= kReached * size;
            }
            return result;
        }

        private static bool IsBetter(in SimData data, in ChainRecord chain, in Result result, in Result best, float size)
        {
            float jump = 0f;
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                if (joint.Leads) jump = math.max(jump, math.distance(joint.Place + joint.Bone, joint.Goal));
            }
            return result.Cost < best.Cost - kRounding * (size + best.Cost) - kJump * jump * jump / size;
        }

        private static void Keep(ref SimData data, in ChainRecord chain)
        {
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                if (!joint.Leads) continue;
                joint.Goal = joint.Place + joint.Bone;
                joint.GoalStretch = joint.Stretch;
                joint.GoalLength = math.length(joint.OwnBone);
                joint.GoalPart = joint.Part;
                joint.GoalRotation = joint.Rotation;
                data.GrabbedJoints[i] = joint;
            }
        }

        // For Start.Last in the next step.
        private static void Remember(ref SimData data, in ChainRecord chain)
        {
            for (int i = chain.FirstJoint; i < chain.FirstJoint + chain.JointCount; i++)
            {
                GrabbedJoint joint = data.GrabbedJoints[i];
                JointGrab grab = data.Grabs[i];
                grab.HasPose = joint.Leads;
                grab.Rotation = joint.GoalRotation;
                grab.Part = joint.GoalPart;
                data.Grabs[i] = grab;
            }
        }
    }
}
