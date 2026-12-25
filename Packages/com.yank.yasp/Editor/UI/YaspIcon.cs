using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // A small icon drawn in the color of the text around it, so it is right in the light and the dark theme, and on a lit button.
    // Names that it doesn't know draw nothing.
    [NoAutoStaticsCleanup]
    internal sealed class YaspIcon : VisualElement
    {
        public const string Close = "close", Down = "down", Up = "up", Right = "right", Warning = "warning";

        // Lines through points, in a box of 1 with y down. Some are closed and filled.
        private static readonly Dictionary<string, (Vector2[] Points, bool IsFilled)[]> s_icons = new Dictionary<string, (Vector2[], bool)[]>(StringComparer.Ordinal)
        {
            [Close] = new[] { Open(0.25f, 0.25f, 0.75f, 0.75f), Open(0.75f, 0.25f, 0.25f, 0.75f) },
            [Down] = new[] { Open(0.2f, 0.35f, 0.5f, 0.65f, 0.8f, 0.35f) },
            [Up] = new[] { Open(0.2f, 0.65f, 0.5f, 0.35f, 0.8f, 0.65f) },
            [Right] = new[] { Open(0.35f, 0.2f, 0.65f, 0.5f, 0.35f, 0.8f) },
            [Warning] = new[] { Open(0.5f, 0.12f, 0.92f, 0.86f, 0.08f, 0.86f, 0.5f, 0.12f), Open(0.5f, 0.38f, 0.5f, 0.6f), Filled(0.46f, 0.68f, 0.54f, 0.68f, 0.54f, 0.76f, 0.46f, 0.76f) },
        };

        private readonly string _name;

        public YaspIcon(string name, float size = 13f)
        {
            _name = name;
            pickingMode = PickingMode.Ignore;
            AddToClassList("yasp-icon");
            style.width = size;
            style.height = size;
            generateVisualContent += Draw;
        }

        public string Name => _name;

        private static (Vector2[], bool) Open(params float[] xy) => (Points(xy), false);

        private static (Vector2[], bool) Filled(params float[] xy) => (Points(xy), true);

        private static Vector2[] Points(float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return points;
        }

        private void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (!(size > 1f) || _name == null || !s_icons.TryGetValue(_name, out (Vector2[] Points, bool IsFilled)[] lines)) return;
            Painter2D painter = context.painter2D;
            Color color = resolvedStyle.color;
            Vector2 corner = contentRect.center - Vector2.one * (size / 2f);
            painter.lineWidth = Mathf.Max(1f, size * 0.1f);
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.strokeColor = color;
            painter.fillColor = color;
            foreach ((Vector2[] points, bool isFilled) in lines)
            {
                painter.BeginPath();
                painter.MoveTo(corner + points[0] * size);
                for (int i = 1; i < points.Length; i++) painter.LineTo(corner + points[i] * size);
                if (isFilled)
                {
                    painter.ClosePath();
                    painter.Fill();
                }
                else painter.Stroke();
            }
        }
    }
}
