using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Every wind of the open scenes, whatever the root object: a wind blows on every character.
    internal sealed class WindPage : ListPage<YaspWind>
    {
        private Button _addWind;

        public WindPage(YaspManager window) : base(window) { }

        public override string Title => UiText.Wind;

        internal Button AddWindButton => _addWind;

        protected override string Count(int shown, int all) => UiText.WindCount(shown, all);

        protected override void Find(List<YaspWind> found) => ListScope.FindInScene(found);

        protected internal override Transform PathRoot => null;

        protected override void AddToFoot(VisualElement foot)
        {
            _addWind = YaspUI.Primary(UiText.AddWind, () => AddWind(), UiText.AddWindTooltip);
            foot.Add(_addWind);
        }

        // A new object with a wind, at the top of the scene where the Scene view looks, or in the prefab that is open. It is selected.
        internal YaspWind AddWind()
        {
            var obj = new GameObject(UiText.NewWind);
            var wind = obj.AddComponent<YaspWind>();
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
            {
                StageUtility.PlaceGameObjectInCurrentStage(obj);
                obj.transform.SetParent(stage.prefabContentsRoot.transform, false);
            }
            if (SceneView.lastActiveSceneView != null) obj.transform.position = SceneView.lastActiveSceneView.pivot;
            GameObjectUtility.EnsureUniqueNameForSibling(obj);
            Undo.RegisterCreatedObjectUndo(obj, UiText.AddWind);
            Refresh();
            Pick(new[] { wind });
            return wind;
        }
    }
}
