using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Step = YanK.Yasp.MouseClicks.Step;

namespace YanK.Yasp.Tests.Mouse
{
    // What YaspMouseGrabber does with the buttons. The left half of the screen is UI here.
    public class MouseClicksTests
    {
        private static readonly Vector2 kOnUi = new Vector2(100f, 300f);
        private static readonly Vector2 kInScene = new Vector2(700f, 300f);

        private readonly List<Vector2> _asked = new List<Vector2>();
        private MouseClicks _clicks;

        [SetUp]
        public void NewMouse()
        {
            _clicks = new MouseClicks();
            _asked.Clear();
        }

        [Test]
        public void TheLeftButtonPullsUntilItGoesUp()
        {
            Assert.AreEqual(Step.None, Next(false, false, false, kInScene));
            Assert.AreEqual(Step.Begin, Next(true, false, false, kInScene));
            Assert.AreEqual(Step.Move, Next(true, false, true, kInScene));
            Assert.AreEqual(Step.Move, Next(true, false, true, kInScene));
            Assert.AreEqual(Step.Release, Next(false, false, true, kInScene));
            Assert.AreEqual(Step.None, Next(false, false, false, kInScene));
        }

        // Also when the right button was already down.
        [Test]
        public void PressingTheRightButtonWhilePullingKeepsTheShape([Values] bool rightBefore)
        {
            Assert.AreEqual(Step.Begin, Next(true, rightBefore, false, kInScene));
            if (rightBefore)
            {
                Assert.AreEqual(Step.Move, Next(true, true, true, kInScene));
                Assert.AreEqual(Step.Move, Next(true, false, true, kInScene));
            }
            Assert.AreEqual(Step.Pose, Next(true, true, true, kInScene));
            Assert.AreEqual(Step.None, Next(true, true, false, kInScene));
        }

        // Only a new press begins, not a button that is still down.
        [Test]
        public void HoldingTheButtonDoesntBeginAgain()
        {
            Assert.AreEqual(Step.Begin, Next(true, false, false, kInScene));
            Assert.AreEqual(Step.None, Next(true, false, false, kInScene));
            Assert.AreEqual(Step.None, Next(false, false, false, kInScene));
            Assert.AreEqual(Step.Begin, Next(true, false, false, kInScene));
        }

        [Test]
        public void ClicksOnUiDontPull()
        {
            Assert.AreEqual(Step.None, Next(true, false, false, kOnUi));
            // Moving off the UI with the button down doesn't begin either.
            Assert.AreEqual(Step.None, Next(true, false, false, kInScene));
            Assert.AreEqual(Step.None, Next(false, false, false, kInScene));
            Assert.AreEqual(Step.Begin, Next(true, false, false, kInScene));
            CollectionAssert.AreEqual(new[] { kOnUi, kInScene }, _asked);
        }

        // Without the check, every click counts.
        [Test]
        public void WithoutIgnoringUiEveryClickPulls()
        {
            Assert.AreEqual(Step.Begin, _clicks.Next(true, false, false, kOnUi, null));
        }

        // Only a click that would begin asks, so that the bone follows the mouse over UI too.
        [Test]
        public void UiIsOnlyLookedForWhenAClickBegins()
        {
            Assert.AreEqual(Step.Begin, Next(true, false, false, kInScene));
            Assert.AreEqual(Step.Move, Next(true, false, true, kOnUi));
            Assert.AreEqual(Step.Pose, Next(true, true, true, kOnUi));
            Assert.AreEqual(Step.None, Next(false, false, false, kOnUi));
            Assert.AreEqual(Step.None, Next(false, true, false, kOnUi));
            CollectionAssert.AreEqual(new[] { kInScene }, _asked);
        }

        // As when the component is switched off and on again with a button down.
        [Test]
        public void AfterForgettingAButtonThatIsDownIsANewPress()
        {
            Assert.AreEqual(Step.Begin, Next(true, false, false, kInScene));
            _clicks.Forget();
            Assert.AreEqual(Step.Begin, Next(true, false, false, kInScene));
        }

        private Step Next(bool left, bool right, bool holding, Vector2 position) => _clicks.Next(left, right, holding, position, IsOnUi);

        private bool IsOnUi(Vector2 position)
        {
            _asked.Add(position);
            return position.x < 400f;
        }
    }
}
