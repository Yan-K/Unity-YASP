using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Tests.Driver
{
    // What YaspMouseGrabber and the Scene view do with the mouse. A camera 10 m in front of the hair looks at it, with 1000 pixels from the
    // bottom to the top of the screen. The top of the hair is at y = 4.5.
    public class ScreenDragTests : DriverFixture
    {
        private static readonly Vector3 kCamera = new Vector3(0f, 4.5f, -10f);

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ThePixelSizeGrowsWithTheDistanceUnlessOrthographic()
        {
            ScreenDrag.PixelSize(false, 90f, 5f, 1000f, out float size, out float growth);
            Assert.AreEqual(0f, size);
            Assert.AreEqual(0.002f, growth, 1e-6f);
            ScreenDrag.PixelSize(true, 90f, 5f, 1000f, out size, out growth);
            Assert.AreEqual(0.01f, size, 1e-6f);
            Assert.AreEqual(0f, growth);
        }

        [Test]
        public void TheBoneMovesOnAPlaneThatFacesTheCamera()
        {
            Character character = Grabbable();
            YaspSimulation.Simulate(kStep);
            var drag = new ScreenDrag();
            Assert.IsTrue(drag.Begin(Driver.Hands, Through(new Vector3(0f, 4.45f, 0f)), Vector3.forward, 0f, 0.001f));
            Assert.AreSame(character.Hair[2], drag.Grab.Bone);

            // Half a meter to the right and down, at the same distance from the camera.
            drag.Move(Through(new Vector3(1f, 3.95f, 0f)));
            Assert.Less(Vector3.Distance(new Vector3(1f, 4f, 0f), drag.Grab.Position), 1e-4f);

            // Along the view, nothing.
            drag.Move(new Ray(kCamera, Vector3.up));
            Assert.Less(Vector3.Distance(new Vector3(1f, 4f, 0f), drag.Grab.Position), 1e-4f);
            for (int i = 0; i < 60; i++) YaspSimulation.Simulate(kStep);
            Assert.Less(Vector3.Distance(new Vector3(1f, 4f, 0f), character.Hair[2].position), 0.01f);
        }

        [Test]
        public void OnlyAFewPixelsAroundABoneCount()
        {
            Grabbable();
            YaspSimulation.Simulate(kStep);
            var drag = new ScreenDrag();

            // 10 m away, a pixel is 1 cm wide.
            Assert.IsFalse(drag.Begin(Driver.Hands, Through(new Vector3(ScreenDrag.kReach * 0.01f + 0.01f, 4f, 0f)), Vector3.forward, 0f, 0.001f));
            Assert.IsNull(drag.Grab);
            Assert.IsTrue(drag.Begin(Driver.Hands, Through(new Vector3(ScreenDrag.kReach * 0.01f - 0.01f, 4f, 0f)), Vector3.forward, 0f, 0.001f));
        }

        [Test]
        public void EndingCanPose([Values(false, true)] bool pose)
        {
            Character character = Grabbable();
            character.Chain.CanBePosed = true;
            YaspSimulation.Simulate(kStep);
            var drag = new ScreenDrag();
            drag.Begin(Driver.Hands, Through(new Vector3(0f, 4.45f, 0f)), Vector3.forward, 0f, 0.001f);
            ChainGrab grab = drag.Grab;
            drag.End(pose);
            Assert.IsNull(drag.Grab);
            Assert.IsFalse(grab.IsHeld);
            Assert.AreEqual(pose, character.Chain.IsPosed);
        }

        private static Ray Through(Vector3 point) => new Ray(kCamera, point - kCamera);

        private Character Grabbable()
        {
            Character character = NewCharacter();
            character.Chain.CanBeGrabbed = true;
            return character;
        }
    }
}
