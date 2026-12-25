using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Components
{
    // Cleans up the objects that a test makes.
    public abstract class SceneFixture
    {
        private readonly List<Object> _objects = new List<Object>();

        [TearDown]
        public void DestroyObjects()
        {
            foreach (Object obj in _objects)
                if (obj != null) Object.DestroyImmediate(obj);
            _objects.Clear();
        }

        private protected T Track<T>(T obj) where T : Object
        {
            _objects.Add(obj);
            return obj;
        }

        private protected Transform New(string name, Transform parent = null)
        {
            Transform transform = Track(new GameObject(name)).transform;
            if (parent != null) transform.SetParent(parent, false);
            return transform;
        }

        // Every name is the parent of the next one.
        private protected Transform[] NewLine(Transform parent, params string[] names)
        {
            var line = new Transform[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                line[i] = parent = New(names[i], parent);
                parent.localPosition = new Vector3(0f, 1f, 0f);
            }
            return line;
        }

        private protected T NewComponent<T>(string name = "Component") where T : YaspComponent => New(name).gameObject.AddComponent<T>();
    }
}
