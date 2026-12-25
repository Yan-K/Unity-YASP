using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Unity calls the methods with DrawGizmo for every component, whenever a view repaints that has gizmos switched on.
    internal static class SceneGizmos
    {
        private const GizmoType kAny = GizmoType.Selected | GizmoType.NonSelected;

        // So that drawing doesn't allocate.
        private static readonly Vector3[] s_Head = new Vector3[3];

        [DrawGizmo(kAny)]
        private static void OnDrawChain(YaspChain chain, GizmoType type)
        {
            SceneGizmoData.instance.Shapes.Notice(chain);
            if (IsShown(chain, type)) DrawChain(chain, IsSelected(type), Viewpoint.Of(Camera.current));
        }

        [DrawGizmo(kAny)]
        private static void OnDrawCollider(YaspCollider collider, GizmoType type)
        {
            if (IsShown(collider, type)) DrawCollider(collider, false, Viewpoint.Of(Camera.current));
            else if (collider.IsGlobal && collider.IsRunning && IsGlobalForSelection(collider)) DrawCollider(collider, true, Viewpoint.Of(Camera.current));
        }

        [DrawGizmo(kAny)]
        private static void OnDrawConstraint(YaspConstraint constraint, GizmoType type)
        {
            if (IsShown(constraint, type)) DrawConstraint(constraint, Viewpoint.Of(Camera.current));
        }

        // It has no handles, so it is there with the selection whatever the tool is.
        [DrawGizmo(kAny)]
        private static void OnDrawWind(YaspWind wind, GizmoType type)
        {
            if (wind.IsFromNewerVersion || !WindPainter.IsShown(UserOptions.SceneDisplay, IsSelected(type))) return;
            var view = Viewpoint.Of(Camera.current);
            LineBuffer lines = SceneGizmoData.instance.Lines;
            WindPainter.AddRange(lines, wind, view);
            Draw(lines, Palette.Wind, true, view);
            DrawSign(WindPainter.FindSign(wind, view), Palette.Wind, !wind.IsRunning);
        }

        // Like a wind.
        [DrawGizmo(kAny)]
        private static void OnDrawGrabber(YaspGrabber grabber, GizmoType type)
        {
            if (grabber.IsFromNewerVersion || !GrabberPainter.IsShown(UserOptions.SceneDisplay, IsSelected(type))) return;
            var view = Viewpoint.Of(Camera.current);
            LineBuffer lines = SceneGizmoData.instance.Lines;
            GrabberPainter.AddReach(lines, grabber, view);
            Draw(lines, Palette.Grabber, !grabber.isActiveAndEnabled, view);
        }

        private static void DrawChain(YaspChain chain, bool isSelected, in Viewpoint view)
        {
            ChainShape shape = SceneGizmoData.instance.Shapes.Get(chain);
            if (shape.Count == 0) return;
            shape.ReadPositions();
            LineBuffer lines = SceneGizmoData.instance.Lines;
            bool isFaded = !chain.IsRunning;

            // The bones come last, on top of everything else.
            ChainPainter.AddExcluded(lines, shape, view);
            Draw(lines, Palette.Excluded, isFaded, view);
            ChainPainter.AddRadius(lines, shape, view);
            Draw(lines, Palette.Bone, true, view);
            // Those of a whole character would cover everything.
            if (isSelected)
            {
                ChainPainter.AddLimits(lines, shape, view);
                Draw(lines, Palette.Limit, isFaded, view);
            }
            ChainPainter.AddBones(lines, shape, view);
            Draw(lines, Palette.Bone, isFaded, view);

            // With All they draw themselves.
            if (!isSelected || UserOptions.SceneDisplay == SceneDisplay.All) return;
            for (int i = 0; i < chain.Colliders.Count; i++)
            {
                YaspCollider collider = chain.Colliders[i];
                if (collider != null && CanDraw(collider)) DrawCollider(collider, true, view);
            }
        }

        // Whether a selected chain collides with it. The ones in the list are drawn together with the chain.
        private static bool IsGlobalForSelection(YaspCollider collider)
        {
            bool isUsed = false;
            foreach (YaspChain chain in SceneGizmoData.instance.SelectedChains)
            {
                if (chain == null || !IsShown(chain, GizmoType.Selected)) continue;
                for (int i = 0; i < chain.Colliders.Count; i++)
                    if (ReferenceEquals(chain.Colliders[i], collider)) return false;
                isUsed |= chain.UsesGlobal(collider);
            }
            return isUsed;
        }

        private static void DrawCollider(YaspCollider collider, bool isFaded, in Viewpoint view)
        {
            LineBuffer lines = SceneGizmoData.instance.Lines;
            ColliderPainter.AddOutline(lines, collider, view);
            Draw(lines, Palette.Collider, isFaded || !collider.IsRunning, view);
        }

        private static void DrawConstraint(YaspConstraint constraint, in Viewpoint view)
        {
            LineBuffer lines = SceneGizmoData.instance.Lines;
            bool isFaded = !constraint.IsRunning;
            ConstraintPainter.AddUp(lines, constraint, view);
            Draw(lines, Palette.Up, isFaded, view);
            ConstraintPainter.AddSources(lines, constraint, view);
            ConstraintPainter.AddAim(lines, constraint, view);
            Draw(lines, Palette.Constraint, isFaded, view);
        }

        private static bool IsShown(YaspComponent component, GizmoType type)
        {
            if (!CanDraw(component)) return false;
            switch (UserOptions.SceneDisplay)
            {
                case SceneDisplay.All: return true;
                case SceneDisplay.Selected: return IsSelected(type);
                // Handles make no sense without the shape that they change.
                default: return IsSelected(type) && typeof(YaspTool).IsAssignableFrom(ToolManager.activeToolType);
            }
        }

        private static bool CanDraw(YaspComponent component) => !component.IsFromNewerVersion && component.Subject != null;

        private static bool IsSelected(GizmoType type) => (type & GizmoType.Selected) != 0;

        private static void Draw(LineBuffer lines, Color color, bool isFaded, in Viewpoint view)
        {
            if (lines.IsEmpty) return;
            if (isFaded) color = Palette.Faded(color);
            Color shadow = Palette.Shadow;
            shadow.a *= color.a;
            Gizmos.color = shadow;
            // Two, as a line hides a shadow that is shifted along it.
            Gizmos.matrix = view.Shift(1f, 0f);
            Gizmos.DrawLineList(lines.Points);
            Gizmos.matrix = view.Shift(0f, -1f);
            Gizmos.DrawLineList(lines.Points);
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = color;
            Gizmos.DrawLineList(lines.Points);
            lines.Clear();
        }

        // With Handles, as the lines of Gizmos can't be thick. The dark one first, under the bright one.
        private static void DrawSign(in WindSign sign, Color color, bool isFaded)
        {
            if (isFaded) color = Palette.Faded(color);
            Color outline = Palette.Outline;
            outline.a *= color.a;
            DrawLayer(sign, sign.Outline, outline);
            DrawLayer(sign, sign.Fill, color);
        }

        private static void DrawLayer(in WindSign sign, in WindLayer layer, Color color)
        {
            using (new Handles.DrawingScope(color, Matrix4x4.identity))
            {
                if (sign.Shape == WindShape.Arrow)
                {
                    Handles.DrawLine(layer.From, layer.To, layer.Width);
                    s_Head[0] = layer.Tip;
                    s_Head[1] = layer.Left;
                    s_Head[2] = layer.Right;
                    Handles.DrawAAConvexPolygon(s_Head);
                    return;
                }
                Handles.DrawWireDisc(sign.Center, sign.TowardCamera, layer.Ring, layer.Width);
                if (sign.Shape == WindShape.Toward)
                {
                    Handles.DrawSolidDisc(sign.Center, sign.TowardCamera, layer.Dot);
                    return;
                }
                Handles.DrawLine(layer.From, layer.To, layer.Width);
                Handles.DrawLine(layer.From2, layer.To2, layer.Width);
            }
        }
    }
}
