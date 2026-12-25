using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // What is kept between two repaints, so that drawing doesn't allocate.
    internal sealed class SceneGizmoData : ScriptableSingleton<SceneGizmoData>
    {
        public readonly LineBuffer Lines = new LineBuffer();
        public readonly ChainShapes Shapes = new ChainShapes();

        // On the selected objects. Some can be gone.
        public readonly List<YaspChain> SelectedChains = new List<YaspChain>();

        private readonly List<YaspChain> _found = new List<YaspChain>();

        private void OnEnable()
        {
            FindSelectedChains();
            Selection.selectionChanged += FindSelectedChains;
            EditorApplication.hierarchyChanged += Shapes.SceneChanged;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= FindSelectedChains;
            EditorApplication.hierarchyChanged -= Shapes.SceneChanged;
            ObjectChangeEvents.changesPublished -= OnChangesPublished;
        }

        // For added and removed components. The hierarchy stays the same then.
        private void OnChangesPublished(ref ObjectChangeEventStream stream)
        {
            for (int i = 0; i < stream.length; i++)
            {
                ObjectChangeKind kind = stream.GetEventType(i);
                if (kind != ObjectChangeKind.ChangeGameObjectStructure && kind != ObjectChangeKind.ChangeGameObjectStructureHierarchy) continue;
                Shapes.SceneChanged();
                FindSelectedChains();
                return;
            }
        }

        private void FindSelectedChains()
        {
            SelectedChains.Clear();
            foreach (GameObject obj in Selection.gameObjects)
            {
                obj.GetComponents(_found);
                SelectedChains.AddRange(_found);
            }
        }
    }
}
