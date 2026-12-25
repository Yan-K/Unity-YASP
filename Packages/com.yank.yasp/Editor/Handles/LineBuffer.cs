using System;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Collects lines, so that they can be drawn all at once. Drawing them one by one is slow with many bones.
    // Reuse it: it only allocates while it grows.
    internal sealed class LineBuffer
    {
        private const int kMaxDashes = 200;

        private Vector3[] _points = new Vector3[1024];
        private int _count;

        // Two for each line.
        public ReadOnlySpan<Vector3> Points => new ReadOnlySpan<Vector3>(_points, 0, _count);

        public bool IsEmpty => _count == 0;

        public void Clear() => _count = 0;

        public void AddLine(Vector3 from, Vector3 to)
        {
            // One bad position would make Unity complain about all lines.
            if (!IsFinite(from) || !IsFinite(to)) return;
            MakeRoom(2);
            _points[_count++] = from;
            _points[_count++] = to;
        }

        public void AddDashes(Vector3 from, Vector3 to, float dash)
        {
            Vector3 way = to - from;
            float count = way.magnitude / (dash * 2f);
            if (!(count > 0f)) return;
            int dashes = (int)Mathf.Clamp(count, 1f, kMaxDashes);
            for (int i = 0; i < dashes; i++) AddLine(from + way * ((float)i / dashes), from + way * ((i + 0.5f) / dashes));
        }

        // X and Y are the directions of 0 and 90 degrees, as long as the radius.
        public void AddCircle(Vector3 center, Vector3 x, Vector3 y, int segments) => AddArc(center, x, y, 0f, 360f, segments);

        public void AddArc(Vector3 center, Vector3 x, Vector3 y, float fromDegrees, float toDegrees, int segments)
        {
            float start = fromDegrees * Mathf.Deg2Rad, step = (toDegrees - fromDegrees) * Mathf.Deg2Rad / segments;
            // Turns by the same step every time, which is faster than a sine and cosine for every point.
            float stepCos = Mathf.Cos(step), stepSin = Mathf.Sin(step);
            float cos = Mathf.Cos(start), sin = Mathf.Sin(start);

            // As in AddLine, but once for all of them. No point can be further away than this.
            float furthest = Sum(center) + Sum(x) + Sum(y) + cos + sin + stepCos + stepSin;
            if (segments <= 0 || float.IsNaN(furthest) || float.IsInfinity(furthest)) return;
            MakeRoom(segments * 2);

            // Much of the time that many bones take goes by in here, and the operators of Vector3 would make it more than twice as long.
            float centerX = center.x, centerY = center.y, centerZ = center.z, xx = x.x, xy = x.y, xz = x.z, yx = y.x, yy = y.y, yz = y.z;
            Vector3[] points = _points;
            int count = _count;
            for (int i = 0; ; i++)
            {
                Vector3 point;
                point.x = centerX + xx * cos + yx * sin;
                point.y = centerY + xy * cos + yy * sin;
                point.z = centerZ + xz * cos + yz * sin;
                // The end of one line, and the start of the next one.
                if (i > 0) points[count++] = point;
                if (i == segments) break;
                points[count++] = point;
                float nextCos = cos * stepCos - sin * stepSin;
                sin = sin * stepCos + cos * stepSin;
                cos = nextCos;
            }
            _count = count;
        }

        private static float Sum(Vector3 of) => Math.Abs(of.x) + Math.Abs(of.y) + Math.Abs(of.z);

        private void MakeRoom(int points)
        {
            if (_count + points > _points.Length) Array.Resize(ref _points, Math.Max(_points.Length * 2, _count + points));
        }

        private static bool IsFinite(Vector3 point) => !float.IsNaN(point.x + point.y + point.z) && !float.IsInfinity(point.x + point.y + point.z);
    }
}
