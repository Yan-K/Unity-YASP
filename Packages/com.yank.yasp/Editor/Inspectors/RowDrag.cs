using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Drags a row by its handle to another place among the rows next to it. Only tells where it was dropped.
    internal sealed class RowDrag : PointerManipulator
    {
        private readonly VisualElement _row;
        private readonly Action<int, int> _move;

        // Null when nothing is dragged.
        private VisualElement[] _rows;
        private VisualElement _list;
        private float[] _edges;
        private float _start;
        private int _from;
        private int _to;

        // Move gets the old and the new place.
        public RowDrag(VisualElement row, Action<int, int> move)
        {
            _row = row;
            _move = move;
            activators.Add(new ManipulatorActivationFilter { button = MouseButton.LeftMouse });
        }

        protected override void RegisterCallbacksOnTarget()
        {
            target.RegisterCallback<PointerDownEvent>(OnDown);
            target.RegisterCallback<PointerMoveEvent>(OnMove);
            target.RegisterCallback<PointerUpEvent>(OnUp);
            target.RegisterCallback<PointerCaptureOutEvent>(OnCaptureOut);
        }

        protected override void UnregisterCallbacksFromTarget()
        {
            target.UnregisterCallback<PointerDownEvent>(OnDown);
            target.UnregisterCallback<PointerMoveEvent>(OnMove);
            target.UnregisterCallback<PointerUpEvent>(OnUp);
            target.UnregisterCallback<PointerCaptureOutEvent>(OnCaptureOut);
        }

        private void OnDown(PointerDownEvent down)
        {
            if (_rows != null || !CanStartManipulation(down) || !target.enabledInHierarchy) return;
            _list = _row.parent;
            _rows = _list.Children().ToArray();
            _edges = _rows.Select(row => row.layout.yMin).Append(_list.layout.height).ToArray();
            _from = _to = Array.IndexOf(_rows, _row);
            _start = PlaceOf(down);
            target.CapturePointer(down.pointerId);
            down.StopPropagation();
        }

        private void OnMove(PointerMoveEvent move)
        {
            if (_rows == null || !target.HasPointerCapture(move.pointerId)) return;
            float offset = RowOrder.LimitOffset(_edges, _from, PlaceOf(move) - _start);
            _to = RowOrder.PlaceOf(_edges, _from, offset);
            for (int i = 0; i < _rows.Length; i++)
                _rows[i].style.translate = new Translate(0f, i == _from ? offset : RowOrder.ShiftOf(_edges, _from, _to, i));
            // The rows that it passes can be seen through it.
            _row.style.opacity = 0.6f;
            move.StopPropagation();
        }

        private void OnUp(PointerUpEvent up)
        {
            if (_rows == null || !target.HasPointerCapture(up.pointerId) || !CanStopManipulation(up)) return;
            PutBack();
            target.ReleasePointer(up.pointerId);
            up.StopPropagation();
            if (_to != _from) _move(_from, _to);
        }

        // Something else took the mouse, or the rows are gone. Then nothing changes.
        private void OnCaptureOut(PointerCaptureOutEvent captureOut) => PutBack();

        private void PutBack()
        {
            if (_rows == null) return;
            foreach (VisualElement row in _rows) row.style.translate = StyleKeyword.Null;
            _row.style.opacity = StyleKeyword.Null;
            _rows = null;
        }

        // In the list, so that it also fits after scrolling.
        private float PlaceOf(IPointerEvent pointer) => _list.WorldToLocal(pointer.position).y;
    }
}
