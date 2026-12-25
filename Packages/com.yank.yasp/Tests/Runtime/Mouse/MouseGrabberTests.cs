using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Tests.Mouse
{
    // The component itself, which only Unity runs.
    public class MouseGrabberTests
    {
        [Test]
        public void ClicksOnUiAreIgnoredUnlessThatIsSwitchedOff()
        {
            // Off, so that it doesn't start a simulation.
            var camera = new GameObject("Camera", typeof(Camera));
            camera.SetActive(false);
            try
            {
                var grabber = camera.AddComponent<YaspMouseGrabber>();
                Assert.IsTrue(grabber.IgnoreUI);
                Assert.IsNotNull(grabber.UiCheck);
                grabber.IgnoreUI = false;
                Assert.IsNull(grabber.UiCheck);
                grabber.IgnoreUI = true;
                Assert.IsNotNull(grabber.UiCheck);
            }
            finally
            {
                Object.DestroyImmediate(camera);
            }
        }
    }
}
