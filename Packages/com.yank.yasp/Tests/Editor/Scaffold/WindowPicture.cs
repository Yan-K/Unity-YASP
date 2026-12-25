using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests
{
    // A picture of a window, taken from the window itself and not from the screen. So it is also right if the window is covered, or on a
    // desktop that nobody sees, where the screen is white. Unity has no public way for this, so it uses the view of the window.
    internal static class WindowPicture
    {
        public static void Save(EditorWindow window, string folder, string name)
        {
            object view = typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(window);
            MethodInfo grab = view?.GetType().GetMethod("GrabPixels", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(RenderTexture), typeof(Rect) }, null);
            if (grab == null) throw new InvalidOperationException("This Unity has no GrabPixels on the view of a window any more.");

            float scale = EditorGUIUtility.pixelsPerPoint;
            int width = (int)(window.position.width * scale), height = (int)(window.position.height * scale);
            var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture active = RenderTexture.active;
            try
            {
                grab.Invoke(view, new object[] { target, new Rect(0f, 0f, width, height) });
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);

                // The rows come upside down.
                Color[] pixels = picture.GetPixels(), turned = new Color[pixels.Length];
                for (int y = 0; y < height; y++) Array.Copy(pixels, y * width, turned, (height - 1 - y) * width, width);
                picture.SetPixels(turned);

                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name), picture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = active;
                Object.DestroyImmediate(picture);
                Object.DestroyImmediate(target);
            }
        }
    }
}
