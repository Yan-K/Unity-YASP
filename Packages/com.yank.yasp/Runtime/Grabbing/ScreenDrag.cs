using UnityEngine;

namespace YanK.Yasp
{
    // Pulls a bone with the mouse, for YaspMouseGrabber and the Scene view. The bone moves on the plane that faces the camera, through the
    // place where it was picked, and keeps its distance to the mouse.
    internal sealed class ScreenDrag
    {
        // How far the mouse can be from the surface of a bone, in pixels.
        public const float kReach = 8f;

        private ChainGrab _grab;

        // Where the held joint was, where the ray met the bone, and where the camera looked then.
        private Vector3 _start;
        private Vector3 _picked;
        private Vector3 _facing;

        // What it holds now. Null if nothing.
        public ChainGrab Grab => _grab != null && _grab.IsHeld ? _grab : null;

        // Facing: where the camera looks. Size: how wide a pixel is at the camera, and how much wider for every meter in front of it, in meters.
        public bool Begin(Hands hands, Ray ray, Vector3 facing, float size, float growth)
        {
            End(false);
            if (!hands.TryGrab(ray.origin, ray.direction, kReach * size, kReach * growth, null, out ChainGrab grab, out Vector3 picked)) return false;
            _grab = grab;
            _start = grab.Position;
            _picked = picked;
            _facing = facing.normalized;
            return true;
        }

        public void Move(Ray ray)
        {
            ChainGrab grab = Grab;
            if (grab == null) return;
            float along = Vector3.Dot(ray.direction, _facing);
            if (!(Mathf.Abs(along) > 1e-6f)) return;
            float distance = Vector3.Dot(_picked - ray.origin, _facing) / along;
            Vector3 place = _start + ray.origin + ray.direction * distance - _picked;
            if (distance > 0f && float.IsFinite(place.x) && float.IsFinite(place.y) && float.IsFinite(place.z)) grab.MoveTo(place);
        }

        // Pose: let go and keep the shape.
        public void End(bool pose)
        {
            ChainGrab grab = Grab;
            _grab = null;
            if (grab == null) return;
            if (pose) grab.ReleaseAndPose();
            else grab.Release();
        }

        // For a camera, whose pixels are wider further away, unless it is orthographic. Height: in pixels.
        public static void PixelSize(bool orthographic, float fieldOfView, float orthographicSize, float height, out float size, out float growth)
        {
            height = Mathf.Max(height, 1f);
            size = orthographic ? 2f * orthographicSize / height : 0f;
            growth = orthographic ? 0f : 2f * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) / height;
        }
    }
}
