using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // The rules for constraints that may have to change, each in one place. C is constraints.md.
    //
    // Decided: the measured constraints do something else that looks like a side effect, which isn't copied on purpose.
    // Measured: done as measured, although it may look odd.
    // Not measured, WAITING FOR DATA: the spec says nothing about them or can't tell, so they are the simplest thing that makes sense.
    public static class ConstraintRules
    {
        // Decided.

        // C3, C3b, C9. Sum has every position times its weight. A single source is nothing special: the target follows it all the way,
        // whatever its weight is. To follow only halfway, there is the weight of the constraint.
        // Measured: a single source isn't divided by its weight, which pulls the target toward the zero point of the world.
        public static float3 AveragePosition(float3 sum, float weights) => sum / weights;

        // C4. The weighted average of the rotations up to this one, which has to be normalized at the end. Average: of those before it, 0 for none.
        // Share: of the weights up to this one. Each rotation is added with the sign that is closer to the average, which so can't become 0. The
        // order only matters when two of them are 120 degrees or more apart, as the short way to one can depend on the others then.
        // Measured: normalized after every source, and with their shares of all weights. So the order always matters, and the first of three or
        // more sources counts even without any weight.
        public static float4 AddTurn(float4 average, quaternion rotation, float share)
        {
            float side = math.dot(average, rotation.value);

            // Half a turn apart, rounding would decide and the target could turn around at any time. This is always the same side, seen from
            // the sources before it. The numbers are only there so that no usual axis is at a right angle to them.
            if (math.abs(side) < kHalfTurn)
                side = math.dot(math.mul(math.conjugate(new quaternion(average)), rotation).value.xyz, new float3(1f, 0.77f, 0.34f));
            return math.lerp(average, side < 0f ? -rotation.value : rotation.value, share);
        }

        // Cosine of half the angle between two rotations that count as half a turn apart.
        private const float kHalfTurn = 1e-6f;

        // C24. Up axes on the same line as the aim axis can't point anywhere, so the target only turns the short way from Z to the aim
        // axis. The same for both directions of the up axis.
        // Measured: half a turn more when they point in opposite directions.
        public static quaternion AxesWithoutUp(float3 aimAxis) => ConstraintMath.Shortest(math.forward(), aimAxis);

        // C26. The axes that still have a size go where they should, and the others keep what they had.
        // Measured: with any size of 0 above the target, its local position becomes the position in the world.
        public static float3 ToLocalPosition(in WorldPose parent, float3 world, float3 current, ref SimErrors errors) =>
            WorldToLocal.Position(parent, world, current, ref errors);

        // C24. Closer than this in meters, a source is in the same place as the target. Then the target goes on looking in the last direction,
        // and without one it goes to its rest pose.
        // Measured: no rotation at all, and only when they are at exactly the same numbers.
        public const float SamePlace = 1e-6f;

        // The others are decided in ConstraintSolver and ConstraintFollower:
        //
        // C10, C12. In local space, the up node is brought into the space of the parent, like everything else.
        // Measured: it counts as it is in the world. So with a parent that is turned, up isn't where the node is or points to.
        //
        // C15. Smoothing goes on from where the target was in the last frame, also when something animates the target.
        // Measured: it starts again from the animated pose in every frame. So the constraint hardly does anything, and less at a higher
        // frame rate.
        //
        // C16. A held target stays where it is.
        // Measured: it is smoothed too. So it moves along with its parent, and then slowly goes back.
        //
        // C17. With RebakeOnRelease and a weight of 1, a target stays in its place when it is released.
        // Measured: it jumps when it follows the scale of several sources, or of a single one with another weight than 1. In local space it
        // also jumps when it aims, or follows several sources like a child.
        //
        // C21. HoldInWorld holds the target where it was in the last frame.
        // Measured: where an earlier constraint has just put it in this frame, which nobody has seen. So it jumps.

        // Measured.

        // C9. With a negative weight, the target turns its back to the sources, and C13 then goes on from there.
        public static float3 AimDirection(float3 toSources, float weight) => weight < 0f ? -toSources : toSources;

        // C12. Also with an up node, although the public documentation says that the roll is ignored then. Comes before the offset.
        public static quaternion AddRoll(quaternion rotation, float radians) => math.mul(rotation, quaternion.RotateZ(-radians));

        // C5, C7b. Every source brings the offset along once, whatever its weight is, and then they are averaged. So the offset of a scale
        // gets stronger when the weights add up to less than the number of sources. Other offsets don't. See CountSources.
        public static float3 AddScaleOffset(float3 scale, float3 offset, float weights, float sources) =>
            scale * ConstraintMath.SignedPower(offset, sources / weights);

        // The offset that gives this result. An axis that is 0 stays 0 with any offset.
        public static float3 ScaleOffsetFor(float3 result, float3 withoutOffset, float weights, float sources)
        {
            bool3 visible = withoutOffset != 0f;
            return math.select(1f, ConstraintMath.SignedPower(result / math.select(1f, withoutOffset, visible), weights / sources), visible);
        }

        // C11, C24. Without up, or when that is where the target points to, or has no length. From the axes of the world, and not those of the
        // parent. The target can turn around suddenly, as it is the same for every direction that it could come from. There is no roll either.
        // WAITING FOR DATA: with opposite directions it makes half a turn around the up axis.
        public static quaternion AimWithoutUp(float3 aimAxis, float3 upAxis, float3 forward) => ConstraintMath.Shortest(aimAxis, forward, upAxis);

        // C14. Axes that aren't selected keep what the target had before this constraint, and don't go to the rest pose. Nor do they go back
        // to what they were when the constraint started, if they were selected until now.
        public static float3 KeepAxes(float3 before, float3 result, AxisFlags axes) => math.select(before, result, Selected(axes));

        // With angles like those in the Inspector of the target.
        public static quaternion KeepAxes(quaternion before, quaternion result, AxisFlags axes)
        {
            if ((axes & AxisFlags.All) == AxisFlags.All) return result;
            if ((axes & AxisFlags.All) == AxisFlags.None) return before;
            return ConstraintMath.FromEuler(math.select(ConstraintMath.ToEuler(before), ConstraintMath.ToEuler(result), Selected(axes)));
        }

        // Not measured.

        // C5, C7b. How much of the offset of a scale a source brings along. Below a weight of 0.1 it gets less, so that nothing jumps when the
        // weight goes to 0. Nothing was measured with an offset and a weight below that.
        public static float OffsetPart(float weight) => math.min(1f, weight / 0.1f);

        // Parts: the sum of OffsetPart. With equal weights it is the number of sources, however small they are.
        public static float CountSources(float parts, float largest) => parts / OffsetPart(largest);

        // C5. The weighted geometric average is the product of these. The signs of all sources are multiplied too, and one source with
        // the scale 0 makes the result 0.
        public static float3 ScalePart(float3 scale, float share) => share == 0f ? 1f : ConstraintMath.SignedPower(scale, share);

        // C6, C18. As if the target wasn't turned. If it is, and the parent is scaled unevenly, the scale in the world isn't exactly this.
        public static float3 ToWorldScale(in WorldPose parent, float3 local) => local * parent.LossyScale;

        // The opposite. Without any size above it, an axis keeps what it has.
        public static float3 ToLocalScale(in WorldPose parent, float3 world, float3 current, ref SimErrors errors)
        {
            float3 above = parent.LossyScale;
            bool3 visible = above != 0f;
            if (!math.all(visible)) errors |= SimErrors.CollapsedScale;
            return math.select(current, world / math.select(1f, above, visible), visible);
        }

        // C21. Where a source or an up node is, in the world or as a local pose. LateChain is only used with Late, see SourceRecord.
        //
        // In a loop it can be moved again later in the frame. Until then it has the local pose of the last frame, see
        // ConstraintSolver.StartPose. That is what was measured.
        // Chains in loops weren't measured. They have a shape that is only in the last frame, which is put where their root is now.
        public static LocalPose ReadPose(in SimData data, int node, bool late, int lateChain, bool inLocalSpace)
        {
            bool useLast = late && lateChain >= 0;
            if (inLocalSpace && !data.Nodes[node].Has(NodeFlags.WorldInput))
            {
                LocalPose local = data.OutputLocal[node];
                if (!useLast) return local;
                int parent = data.Nodes[node].Parent;
                WorldPose above = parent < 0 ? data.ParentWorld(node) : data.PreviousWorld[parent];
                WorldPose last = data.PreviousWorld[node];
                SimErrors ignored = SimErrors.None;
                local.Position = WorldToLocal.Position(above, last.Position, local.Position, ref ignored);
                local.Rotation = WorldToLocal.Rotation(above, last.Rotation);
                return local;
            }

            WorldPose world = useLast ? LastShape(data, node, lateChain) : data.World[node];

            // A node without a parent is in the world.
            if (inLocalSpace) world.Position += data.Origin;
            return new LocalPose(world.Position, world.Rotation, world.LossyScale);
        }

        // Nothing in a chain moves its root, but the chain turns it. Only what is above the root tells how far it has turned since then.
        private static WorldPose LastShape(in SimData data, int node, int root)
        {
            int above = data.Nodes[root].Parent;
            quaternion turn = above < 0
                ? quaternion.identity
                : math.normalize(math.mul(data.World[above].Rotation, math.conjugate(data.PreviousWorld[above].Rotation)));
            WorldPose pose = data.PreviousWorld[node];
            pose.Position = data.World[root].Position + math.rotate(turn, pose.Position - data.PreviousWorld[root].Position);
            pose.Rotation = math.normalize(math.mul(turn, pose.Rotation));
            pose.Linear = math.mul(new float3x3(turn), pose.Linear);
            return pose;
        }

        private static bool3 Selected(AxisFlags axes) =>
            new bool3((axes & AxisFlags.X) != 0, (axes & AxisFlags.Y) != 0, (axes & AxisFlags.Z) != 0);
    }
}
