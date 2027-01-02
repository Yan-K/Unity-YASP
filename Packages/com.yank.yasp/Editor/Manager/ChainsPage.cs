using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // The chains of the root object, or of the open scenes. Presets and the colliders of all selected chains at once.
    internal sealed class ChainsPage : ListPage<YaspChain>
    {
        private Button _presets, _add, _remove;

        public ChainsPage(YaspManager window) : base(window) { }

        public override string Title => UiText.Chains;

        protected override string Count(int shown, int all) => UiText.ChainCount(shown, all);

        protected override void AddActions(VisualElement line)
        {
            _presets = YaspUI.Opener(UiText.Presets, () => ListScope.Menu(PresetChoices()), UiText.PresetsTooltip);
            _add = YaspUI.Opener(UiText.AddCollider, () => ListScope.Menu(AddChoices()), UiText.AddColliderTooltip);
            _remove = YaspUI.Opener(UiText.RemoveCollider, () => ListScope.Menu(RemoveChoices()), UiText.RemoveColliderTooltip);
            line.Add(_presets);
            line.Add(_add);
            line.Add(_remove);
        }

        protected override void RefreshActions()
        {
            _add.SetEnabled(AddChoices().Any(choice => choice.Do != null));
            _remove.SetEnabled(RemoveChoices().Any(choice => choice.Do != null));
        }

        internal Button PresetsButton => _presets;

        internal Button AddButton => _add;

        internal Button RemoveButton => _remove;

        protected internal override Bounds BoundsOf(YaspChain chain)
        {
            Transform root = chain.Subject != null ? chain.Subject : chain.transform;
            var bounds = new Bounds(YaspSceneView.Shown(root).position, Vector3.zero);
            foreach (Transform bone in root.GetComponentsInChildren<Transform>(true)) bounds.Encapsulate(YaspSceneView.Shown(bone).position);
            bounds.size = Vector3.Max(bounds.size, Vector3.one * 0.1f);
            return bounds;
        }

        // The colliders of the characters of the chains, and of the root object of the window.
        private List<YaspCollider> Offered(List<YaspChain> chains, out Transform root) => ListScope.Around<YaspCollider>(chains, RootObject, out root);

        // Applies to every selected chain. Saving takes one.
        internal List<MenuChoice> PresetChoices()
        {
            YaspChain[] chains = Picked.ToArray();
            return ChainPresets.Choices(
                preset => Change(() => Apply(preset, chains)), chains.Length == 1 ? () => AskWhereToSave(chains[0]) : (System.Action)null);
        }

        internal static void Apply(YaspPreset preset, YaspChain[] chains)
        {
            Object[] targets = ListRules.Changeable(chains).Cast<Object>().ToArray();
            if (targets.Length == 0) return;
            using var serialized = new SerializedObject(targets);
            ChainPresets.Apply(preset, serialized);
        }

        private static void AskWhereToSave(YaspChain chain)
        {
            if (chain == null) return;
            string path = EditorUtility.SaveFilePanelInProject(UiText.SavePresetTitle, chain.name, "asset", "");
            if (string.IsNullOrEmpty(path)) return;
            using var serialized = new SerializedObject(chain);
            EditorGUIUtility.PingObject(ChainPresets.Save(serialized, path));
        }

        // The colliders of the characters of the selected chains. Ticked: every selected chain has it already.
        internal List<MenuChoice> AddChoices()
        {
            List<YaspChain> chains = Picked;
            List<YaspCollider> offered = Offered(chains, out Transform root);
            List<string> names = ListRules.MenuNames(offered, root);
            var choices = new List<MenuChoice>();
            for (int i = 0; i < offered.Count; i++)
            {
                YaspCollider collider = offered[i];
                bool hasIt = ListRules.AllHave(chains, collider);
                choices.Add(new MenuChoice(names[i], hasIt, hasIt ? null : () => Change(() => ColliderLists.Add(chains, new[] { collider }))));
            }
            return choices;
        }

        // What one of the selected chains has, also entries whose collider was deleted (Missing) and empty ones (None).
        internal List<MenuChoice> RemoveChoices()
        {
            List<YaspChain> chains = Picked;
            List<YaspCollider> listed = ListRules.Listed(chains);
            List<string> names = ListRules.MenuNames(listed, RootObject);
            var choices = new List<MenuChoice>();
            for (int i = 0; i < listed.Count; i++)
            {
                YaspCollider collider = listed[i];
                choices.Add(new MenuChoice(names[i], false, () => Change(() => ColliderLists.Remove(chains, entry => entry == collider))));
            }
            bool hasMissing = ListRules.HasMissing(chains), hasEmpty = ListRules.HasEmpty(chains);
            if (listed.Count > 0 && (hasMissing || hasEmpty)) choices.Add(MenuChoice.Line);
            if (hasMissing) choices.Add(new MenuChoice(UiText.Missing, false, () => Change(() => ColliderLists.Remove(chains, YanK.Yasp.Compat.IsMissing))));
            if (hasEmpty) choices.Add(new MenuChoice(UiText.None, false, () => Change(() => ColliderLists.Remove(chains, ListRules.IsEmpty))));
            return choices;
        }

        private void Change(System.Action change)
        {
            change();
            Refresh();
        }
    }
}
