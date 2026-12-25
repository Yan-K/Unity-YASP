using System;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Tests.Driver;

namespace YanK.Yasp.Editor.Tests
{
    // Gives SightTests the Scene views of the Editor, which its assembly can't reach.
    [InitializeOnLoad]
    internal static class PlayModeSceneViews
    {
        static PlayModeSceneViews()
        {
            SightTests.HideFromSceneViews = Hide;
            SightTests.OpenSceneView = Open;
        }

        private static Action Hide(int layer)
        {
            int visible = Tools.visibleLayers;
            Tools.visibleLayers = visible & ~(1 << layer);
            return () => Tools.visibleLayers = visible;
        }

        private static Action Open(Vector3 place)
        {
            var view = EditorWindow.CreateWindow<SceneView>();
            view.position = new Rect(60f, 60f, 640f, 480f);
            view.LookAt(place, Quaternion.Euler(12f, 20f, 0f), 4f, false, true);
            EditorApplication.CallbackFunction repaint = view.Repaint;
            EditorApplication.update += repaint;
            return () =>
            {
                EditorApplication.update -= repaint;
                view.Close();
            };
        }
    }
}
