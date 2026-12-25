namespace YanK.Yasp
{
    /// <summary>
    /// What a chain is doing, for expressions, sounds and effects. All numbers are from 0 to 1 and never NaN. A chain with several
    /// ends has the largest value of them, for each value on its own. Where it branches, the bone of that joint counts for all branches.
    /// <para>
    /// All numbers are 0 before the first simulation, after a reset and while nothing in the chain can move. A chain that is switched
    /// off keeps its last values, or goes back to 0 and false with <see cref="YaspChain.ResetOnDisable"/>.
    /// </para>
    /// </summary>
    public struct ChainOutputs
    {
        /// <summary>
        /// The angle between the direction that the last bone points in and the one it would have if the whole chain was in its rest
        /// pose, divided by 180 degrees. 0: the same direction, 0.5: at a right angle, 1: the opposite direction.
        /// <para>
        /// With <see cref="YaspChain.BonesAreAnimated"/> the rest pose is the animated one, before any constraint changes it. Twisting
        /// doesn't count, and a last bone without a length points where the one before it does.
        /// </para>
        /// </summary>
        public float Angle;

        /// <summary>
        /// How much longer than in the rest pose all bones from the root to the end are together, as a part of what
        /// <see cref="YaspChain.StretchLimit"/> allows. 0: not longer, or they can't stretch. 1: as long as they can get.
        /// </summary>
        public float Stretch;

        /// <summary>
        /// How much shorter than in the rest pose all bones from the root to the end are together, as a part of what
        /// <see cref="YaspChain.SquashLimit"/> allows. 0: not shorter, or they can't squash. 1: as short as they can get.
        /// </summary>
        public float Squash;

        /// <summary>Whether a hand held a joint of the chain in the last simulation: see <see cref="ChainGrab"/>.</summary>
        public bool IsGrabbed;

        /// <summary>Whether bones of the chain swung around a pose in the last simulation: see <see cref="ChainGrab.ReleaseAndPose"/>.</summary>
        public bool IsPosed;
    }
}
