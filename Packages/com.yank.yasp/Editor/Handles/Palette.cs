using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Every line has dark copies next to it, so that it can be seen in front of anything. Red, green and blue would look like axes,
    // and orange like the outline of the selection.
    internal static class Palette
    {
        public static Color Bone => new Color(0.25f, 0.75f, 1f);
        public static Color Excluded => new Color(0.72f, 0.72f, 0.72f);
        public static Color Limit => new Color(1f, 0.5f, 0.85f);
        public static Color Collider => new Color(0.35f, 0.9f, 0.6f);
        public static Color Constraint => new Color(0.75f, 0.62f, 1f);
        public static Color Up => new Color(1f, 0.85f, 0.35f);
        public static Color Wind => new Color(0.85f, 0.95f, 1f);
        public static Color Grabber => new Color(1f, 0.78f, 0.6f);
        public static Color Shadow => new Color(0f, 0f, 0f, 0.65f);

        // Under the thick lines of a wind, all around them. Not see-through, so that it is as dark where its parts overlap.
        public static Color Outline => new Color(0.08f, 0.09f, 0.1f);

        // For components that are switched off.
        public static Color Faded(Color color) => new Color(color.r, color.g, color.b, color.a * 0.5f);
    }
}
