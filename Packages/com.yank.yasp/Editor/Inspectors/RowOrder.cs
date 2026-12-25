using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Where the rows of a list go while one of them is dragged up or down. Edges are the top of every row and the end of the last one.
    internal static class RowOrder
    {
        // The row stays in the list.
        public static float LimitOffset(float[] edges, int row, float offset) =>
            Mathf.Clamp(offset, edges[0] - edges[row], edges[edges.Length - 1] - edges[row + 1]);

        // It takes the place of another row once it covers half of that.
        public static int PlaceOf(float[] edges, int row, float offset)
        {
            int place = row;
            if (offset > 0f)
            {
                while (place + 2 < edges.Length && edges[row + 1] + offset > Middle(edges, place + 1)) place++;
            }
            else
            {
                while (place > 0 && edges[row] + offset < Middle(edges, place - 1)) place--;
            }
            return place;
        }

        // How far another row moves out of the way when the dragged one takes this place.
        public static float ShiftOf(float[] edges, int row, int place, int other)
        {
            float height = edges[row + 1] - edges[row];
            if (other > row && other <= place) return -height;
            return other < row && other >= place ? height : 0f;
        }

        private static float Middle(float[] edges, int row) => (edges[row] + edges[row + 1]) / 2f;
    }
}
