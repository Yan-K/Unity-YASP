using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
#if YASP_UGUI
using System.Collections;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
#endif

namespace YanK.Yasp.Tests.Mouse
{
    // Most of these need the Unity UI package, which a project has to add for them.
    public class UiUnderMouseTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void DestroyObjects()
        {
            foreach (GameObject obj in _objects) Object.DestroyImmediate(obj);
            _objects.Clear();
        }

        [Test]
        public void WithoutAnEventSystemNothingIsUi()
        {
            Assert.IsFalse(UiUnderMouse.Contains(new Vector2(100f, 100f)));
        }

#if YASP_UGUI
        private static Vector2 Middle => new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        [UnityTest]
        public IEnumerator WhatCanvasesShowIsUi()
        {
            NewEventSystem();
            Image image = NewImage(Middle + new Vector2(-100f, 0f));
            yield return null;
            Assert.IsTrue(UiUnderMouse.Contains(Middle + new Vector2(-100f, 0f)));
            Assert.IsFalse(UiUnderMouse.Contains(Middle + new Vector2(100f, 0f)));

            // As for clicks.
            image.raycastTarget = false;
            Assert.IsFalse(UiUnderMouse.Contains(Middle + new Vector2(-100f, 0f)));
        }

        [UnityTest]
        public IEnumerator ObjectsThatAPhysicsRaycasterFindsArentUi()
        {
            NewEventSystem();
            var camera = New("Camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.gameObject.AddComponent<PhysicsRaycaster>();
            New("Box").AddComponent<BoxCollider>();
            yield return null;
            Vector2 box = camera.WorldToScreenPoint(Vector3.zero);
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = box }, hits);
            Assert.AreEqual(1, hits.Count, "The raycaster has to find the box");
            Assert.IsFalse(UiUnderMouse.Contains(box));

            // UI in front of it is.
            NewImage(box);
            yield return null;
            Assert.IsTrue(UiUnderMouse.Contains(box));
        }

        [UnityTest]
        public IEnumerator NothingIsUiWhileTheEventSystemIsOff()
        {
            EventSystem events = NewEventSystem();
            NewImage(Middle);
            yield return null;
            Assert.IsTrue(UiUnderMouse.Contains(Middle));
            events.enabled = false;
            Assert.IsFalse(UiUnderMouse.Contains(Middle));
        }

        private GameObject New(string name)
        {
            var obj = new GameObject(name);
            _objects.Add(obj);
            return obj;
        }

        private EventSystem NewEventSystem() => New("EventSystem").AddComponent<EventSystem>();

        // 100 pixels wide and high, on a Canvas over the whole screen.
        private Image NewImage(Vector2 center)
        {
            var canvas = New("Canvas").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            var image = new GameObject("Image", typeof(RectTransform)).AddComponent<Image>();
            var rect = (RectTransform)image.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.sizeDelta = new Vector2(100f, 100f);
            rect.anchoredPosition = center;
            return image;
        }
#endif
    }
}
