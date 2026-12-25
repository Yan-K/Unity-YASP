using System;
using UnityEngine;

namespace YanK.Yasp
{
    // What the buttons of the mouse do for YaspMouseGrabber, without the mouse itself. Pressing the left button picks a bone, which
    // follows the mouse until the button goes up. Pressing the right button then lets go and keeps the shape. Only presses count that
    // happened since the last simulation.
    internal sealed class MouseClicks
    {
        public enum Step
        {
            None,
            Begin,
            Move,
            Release,
            Pose
        }

        private bool _wasLeft;
        private bool _wasRight;

        // Holding: whether a bone is held now. Position: of the mouse, in pixels from the bottom left of the screen.
        // TakenElsewhere: whether something else gets a click there, such as UI. Null: nothing else. Only asked when a click would begin.
        public Step Next(bool left, bool right, bool holding, Vector2 position, Func<Vector2, bool> takenElsewhere)
        {
            bool leftDown = left && !_wasLeft, rightDown = right && !_wasRight;
            _wasLeft = left;
            _wasRight = right;
            if (holding) return rightDown ? Step.Pose : !left ? Step.Release : Step.Move;
            return leftDown && !(takenElsewhere != null && takenElsewhere(position)) ? Step.Begin : Step.None;
        }

        // As if no button was down.
        public void Forget() => _wasLeft = _wasRight = false;
    }
}
