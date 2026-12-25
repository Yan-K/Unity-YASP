using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The camera that lines are drawn for, as plain numbers.
    internal readonly struct Viewpoint
    {
        public readonly Vector3 Position;
        public readonly Vector3 Right;
        public readonly Vector3 Up;
        public readonly Vector3 Forward;
        public readonly bool IsOrthographic;

        // How many pixels one meter has, in front of the camera at a distance of one meter. Orthographic: at any distance.
        private readonly float _pixelsPerMeter;

        // More than 1 on screens where the editor is enlarged.
        private readonly float _pixelsPerPoint;

        public Viewpoint(Vector3 position, Quaternion rotation, bool isOrthographic, float pixelsPerMeter, float pixelsPerPoint)
        {
            Position = position;
            Right = rotation * Vector3.right;
            Up = rotation * Vector3.up;
            Forward = rotation * Vector3.forward;
            IsOrthographic = isOrthographic;
            _pixelsPerMeter = pixelsPerMeter;
            _pixelsPerPoint = pixelsPerPoint;
        }

        public static Viewpoint Of(Camera camera) =>
            new Viewpoint(camera.transform.position, camera.transform.rotation, camera.orthographic,
                camera.projectionMatrix.m11 * camera.pixelHeight / 2f, EditorGUIUtility.pixelsPerPoint);

        // How large something has to be at this place to look as large as one point of the user interface.
        public float PointSize(Vector3 place) => _pixelsPerPoint * Depth(place) / _pixelsPerMeter;

        // Unit vector.
        public Vector3 TowardCamera(Vector3 place) => IsOrthographic ? -Forward : (Position - place).normalized;

        // Moves everything by a number of pixels on the screen, whatever its distance is.
        public Matrix4x4 Shift(float right, float up)
        {
            Vector3 shift = (Right * right + Up * up) / _pixelsPerMeter;
            Matrix4x4 matrix = Matrix4x4.identity;
            if (IsOrthographic)
            {
                matrix.SetColumn(3, new Vector4(shift.x, shift.y, shift.z, 1f));
                return matrix;
            }
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++) matrix[row, column] += shift[row] * Forward[column];
                matrix[row, 3] = -shift[row] * Vector3.Dot(Position, Forward);
            }
            return matrix;
        }

        // Things behind the camera can't be seen, but must not turn into huge or negative sizes.
        private float Depth(Vector3 place) => IsOrthographic ? 1f : Mathf.Max(Vector3.Dot(place - Position, Forward), 0.001f);
    }
}
