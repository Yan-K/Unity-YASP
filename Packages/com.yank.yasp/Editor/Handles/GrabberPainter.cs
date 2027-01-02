using UnityEngine;

namespace YanK.Yasp.Editor
{
    // A YASP Grabber: the sphere that the surface of a bone has to be in when it grabs.
    internal static class GrabberPainter
    {
        // Like a wind.
        public static bool IsShown(SceneDisplay display, bool isSelected) => WindPainter.IsShown(display, isSelected);

        // The radius is in meters in the world, so the scale doesn't count.
        public static void AddReach(LineBuffer lines, YaspGrabber grabber, in Viewpoint view)
        {
            Transform transform = YaspSceneView.Shown(grabber.transform);
            WindPainter.AddSphere(lines, transform.position, transform.rotation, grabber.Radius, view);
        }
    }
}
