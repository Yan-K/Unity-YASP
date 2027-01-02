using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // The tabs of YASP Manager that list components: Chains, Colliders, Constraints and Wind. The window is built without being
    // shown, except where a test says it needs a screen. Only in Unity.
    public class ListPageTests : SceneFixture
    {
        // Where the lists keep where the list is and its width, for all projects.
        private const string kLayoutKey = "YanK.Yasp.ListLayout", kWidthKey = "YanK.Yasp.ListWidth";

        private YaspManager _window;
        private Object[] _selection;
        private bool _syncSelection, _showHints;
        private int? _layout;
        private float? _listWidth;
        private Transform _character;
        private YaspChain _left, _right;
        private YaspCollider _head, _hand;

        [SetUp]
        public void Build()
        {
            _selection = Selection.objects;
            _syncSelection = ToolOptions.SyncSelection;
            ToolOptions.SyncSelection = true;
            _showHints = UserOptions.ShowSetupHints;
            UserOptions.ShowSetupHints = true;
            // As the lists start in a project where nobody has changed them yet.
            _layout = EditorPrefs.HasKey(kLayoutKey) ? EditorPrefs.GetInt(kLayoutKey) : (int?)null;
            _listWidth = EditorPrefs.HasKey(kWidthKey) ? EditorPrefs.GetFloat(kWidthKey) : (float?)null;
            EditorPrefs.DeleteKey(kLayoutKey);
            EditorPrefs.DeleteKey(kWidthKey);

            // Two strands of hair with a length, a collider that both of them use and one that nothing uses.
            _character = New("Character");
            Transform head = New("Head", New("Armature", _character));
            _left = NewStrand("Hair L", head);
            _right = NewStrand("Hair R", head);
            _head = head.gameObject.AddComponent<YaspCollider>();
            _hand = New("Hand", _character).gameObject.AddComponent<YaspCollider>();
            _left.Colliders = new[] { _head };
            _right.Colliders = new[] { _head };

            _window = ScriptableObject.CreateInstance<YaspManager>();
            _window.CreateGUI();
            _window.SetRootObject(_character);
        }

        [TearDown]
        public void Close()
        {
            YaspUI.MenuTaker = null;
            if (_window != null) Object.DestroyImmediate(_window);
            if (ToolManager.activeToolType == typeof(EditTool)) ToolManager.RestorePreviousPersistentTool();
            ToolOptions.SyncSelection = _syncSelection;
            UserOptions.ShowSetupHints = _showHints;
            if (_layout.HasValue) EditorPrefs.SetInt(kLayoutKey, _layout.Value);
            else EditorPrefs.DeleteKey(kLayoutKey);
            if (_listWidth.HasValue) EditorPrefs.SetFloat(kWidthKey, _listWidth.Value);
            else EditorPrefs.DeleteKey(kWidthKey);
            Selection.objects = _selection;
        }

        [Test]
        public void EachTabListsItsKindBelowTheRootObject()
        {
            Transform other = New("Other");
            NewStrand("Tail", other);
            YaspParentConstraint hat = New("Hat", _character).gameObject.AddComponent<YaspParentConstraint>();
            YaspAimConstraint eye = New("Eye", _character).gameObject.AddComponent<YaspAimConstraint>();

            ChainsPage chains = Show<ChainsPage>();
            CollectionAssert.AreEqual(new[] { _left, _right }, chains.All);
            Assert.AreEqual("2 chains", chains.CountLabel.text);
            CollidersPage colliders = Show<CollidersPage>();
            CollectionAssert.AreEqual(new[] { _head, _hand }, colliders.All);
            _hand.Shape = ColliderShape.Capsule;
            Assert.AreEqual("(Sphere)", colliders.KindOf(_head));
            Assert.AreEqual("(Capsule)", colliders.KindOf(_hand));
            ConstraintsPage constraints = Show<ConstraintsPage>();
            CollectionAssert.AreEqual(new YaspConstraint[] { hat, eye }, constraints.All);
            Assert.AreEqual("(Parent)", constraints.KindOf(hat));
            Assert.AreEqual("(Aim)", constraints.KindOf(eye));
            Assert.AreSame(_character, chains.PathRoot);
        }

        // Without one: everything in the open scenes. The tests have made their own objects in it.
        [Test]
        public void WithoutARootObjectEverythingIsListed()
        {
            YaspChain tail = NewStrand("Tail", New("Other"));
            _window.ClearRootObject();
            ChainsPage chains = Show<ChainsPage>();
            CollectionAssert.IsSubsetOf(new[] { _left, _right, tail }, chains.All);
            Assert.IsNull(chains.PathRoot);
        }

        // A wind blows on every character.
        [Test]
        public void TheWindTabListsEveryWind()
        {
            YaspWind outside = New("Weather").gameObject.AddComponent<YaspWind>();
            WindPage page = Show<WindPage>();
            CollectionAssert.Contains(page.All, outside);
            Assert.IsNull(page.PathRoot);
        }

        [Test]
        public void TheSearchHidesRowsWhichStaySelected()
        {
            ChainsPage page = Show<ChainsPage>();
            page.Click(_right);
            page.Search = "l hair";
            CollectionAssert.AreEqual(new[] { _left }, page.Shown);
            Assert.AreEqual("1 of 2 chains", page.CountLabel.text);
            CollectionAssert.AreEqual(new[] { _right }, page.Picked);
            // In the paths too.
            page.Search = "armature";
            Assert.AreEqual(2, page.Shown.Count);
            page.Search = "";
            Assert.AreEqual("2 chains", page.CountLabel.text);
        }

        // With or without the brackets that are around them in the rows.
        [Test]
        public void TheSearchFindsShapes([Values("sphere", "(Sphere)", "head sphere")] string search)
        {
            _hand.Shape = ColliderShape.Capsule;
            CollidersPage page = Show<CollidersPage>();
            page.Search = search;
            CollectionAssert.AreEqual(new[] { _head }, page.Shown);
        }

        [Test]
        public void TheSearchFindsKindsOfConstraints([Values("aim", "(Aim)", "eye aim")] string search)
        {
            New("Hat", _character).gameObject.AddComponent<YaspParentConstraint>();
            YaspAimConstraint eye = New("Eye", _character).gameObject.AddComponent<YaspAimConstraint>();
            ConstraintsPage page = Show<ConstraintsPage>();
            page.Search = search;
            CollectionAssert.AreEqual(new YaspConstraint[] { eye }, page.Shown);
        }

        // As in the Hierarchy. The Inspector below changes all of them.
        [Test]
        public void ClicksSelectRowsAndShowTheirInspector()
        {
            ChainsPage page = Show<ChainsPage>();
            Assert.IsFalse(page.ClassListContains("yasp-listpage--picked"));
            Assert.AreEqual(0, page.Inspectors.Query<InspectorElement>().ToList().Count);

            page.Click(_left);
            CollectionAssert.AreEqual(new[] { _left }, page.Picked);
            Assert.IsTrue(page.ClassListContains("yasp-listpage--picked"));
            page.Click(_right, toggle: true);
            CollectionAssert.AreEqual(new[] { _left, _right }, page.Picked);
            InspectorElement inspector = page.Inspectors.Q<InspectorElement>();
            Assert.IsNotNull(inspector);
            CollectionAssert.AreEquivalent(new Object[] { _left, _right }, page.Editors.Single().targets);

            // The same ones again keep the Inspector, so that a click in it isn't lost.
            page.Refresh();
            Assert.AreSame(inspector, page.Inspectors.Q<InspectorElement>());
            page.Click(_right);
            CollectionAssert.AreEqual(new[] { _right }, page.Picked);
            Assert.AreNotSame(inspector, page.Inspectors.Q<InspectorElement>());

            // Shift: all between.
            page.Click(_left, range: true);
            CollectionAssert.AreEqual(new[] { _left, _right }, page.Picked);
        }

        [Test]
        public void EveryKindOfConstraintHasItsOwnInspector()
        {
            YaspParentConstraint hat = New("Hat", _character).gameObject.AddComponent<YaspParentConstraint>();
            YaspAimConstraint left = New("Left Eye", _character).gameObject.AddComponent<YaspAimConstraint>();
            YaspAimConstraint right = New("Right Eye", _character).gameObject.AddComponent<YaspAimConstraint>();
            ConstraintsPage page = Show<ConstraintsPage>();
            page.Click(hat);
            page.Click(right, range: true);
            CollectionAssert.AreEqual(new YaspConstraint[] { hat, left, right }, page.Picked);
            Assert.AreEqual(2, page.Inspectors.Query<InspectorElement>().ToList().Count);
            CollectionAssert.AreEqual(new[] { "Parent Constraint (1)", "Aim Constraint (2)" },
                page.Inspectors.Query<Label>(className: "yasp-title__text").ToList().Select(label => label.text));
        }

        [Test]
        public void SyncSelectionSelectsTheirObjects([Values] bool syncSelection)
        {
            ToolOptions.SyncSelection = syncSelection;
            Transform elsewhere = New("Elsewhere");
            Selection.activeTransform = elsewhere;
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            page.Click(_right, toggle: true);
            if (syncSelection) CollectionAssert.AreEquivalent(new[] { _left.gameObject, _right.gameObject }, Selection.gameObjects);
            else CollectionAssert.AreEqual(new[] { elsewhere.gameObject }, Selection.gameObjects);
        }

        // Find selects it also without Sync Selection.
        [Test]
        public void FindSelectsOnlyThatOne()
        {
            ToolOptions.SyncSelection = false;
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            page.Locate(_right);
            CollectionAssert.AreEqual(new[] { _right }, page.Picked);
            CollectionAssert.AreEqual(new[] { _right.gameObject }, Selection.gameObjects);
        }

        // The Scene view goes to where the lines are, also when another tool shows the character in another place.
        [Test]
        public void FindGoesToWhereTheLinesAre()
        {
            YaspWind wind = New("Wind", _character).gameObject.AddComponent<YaspWind>();
            YaspParentConstraint hat = New("Hat", _character).gameObject.AddComponent<YaspParentConstraint>();
            Vector3[] Centers() => new[] { _window.Page<ChainsPage>().BoundsOf(_left).center, _window.Page<CollidersPage>().BoundsOf(_head).center,
                _window.Page<WindPage>().BoundsOf(wind).center, _window.Page<ConstraintsPage>().BoundsOf(hat).center };
            Vector3[] before = Centers();

            var aside = new Vector3(5f, 0f, 0f);
            Transform copy = Object.Instantiate(_character.gameObject, aside, Quaternion.identity, New("Stage")).transform;
            Transform[] from = _character.GetComponentsInChildren<Transform>(true), to = copy.GetComponentsInChildren<Transform>(true);
            using (YaspSceneView.ShowAs(original => System.Array.IndexOf(from, original) is int i && i >= 0 ? to[i] : null))
            {
                Vector3[] shown = Centers();
                for (int i = 0; i < 3; i++) Assert.Less(Vector3.Distance(before[i] + aside, shown[i]), 1e-4f, "{0}", i);
                Assert.AreEqual(before[3], shown[3]);   // the lines of constraints stay on the original
            }
            CollectionAssert.AreEqual(before, Centers());
        }

        // With Sync Selection, selecting their objects somewhere else selects their rows. Anything else leaves the rows as they are.
        [UnityTest]
        public IEnumerator ASelectionElsewhereSelectsTheRows([Values] bool syncSelection)
        {
            ToolOptions.SyncSelection = syncSelection;
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            Selection.activeGameObject = _right.gameObject;
            yield return null;
            CollectionAssert.AreEqual(syncSelection ? new[] { _right } : new[] { _left }, page.Picked);
            Selection.activeTransform = New("Elsewhere");
            yield return null;
            CollectionAssert.AreEqual(syncSelection ? new[] { _right } : new[] { _left }, page.Picked);
        }

        // The same option as in Edit YASP. A click on it is in RealClicksWork.
        [Test]
        public void SyncSelectionIsTheOptionOfEditYasp()
        {
            ChainsPage page = Show<ChainsPage>();
            Assert.AreEqual(UiText.SyncSelection, page.SyncToggle.text);
            Assert.IsTrue(page.Foot.Contains(page.SyncToggle));
            ToolOptions.SyncSelection = false;
            Assert.IsFalse(page.SyncToggle.value);
            ToolOptions.SyncSelection = true;
            Assert.IsTrue(page.SyncToggle.value);
        }

        // The same as clicks: the Inspector and, with Sync Selection, the Hierarchy follow.
        [Test]
        public void TheArrowKeysSelectRows([Values] bool syncSelection)
        {
            ToolOptions.SyncSelection = syncSelection;
            YaspChain tail = NewStrand("Tail", _character);
            Transform elsewhere = New("Elsewhere");
            Selection.activeTransform = elsewhere;
            ChainsPage page = Show<ChainsPage>();
            page.Move(1);
            CollectionAssert.AreEqual(new[] { _left }, page.Picked);
            page.Move(1);
            CollectionAssert.AreEqual(new Object[] { _right }, page.Editors.Single().targets);
            CollectionAssert.AreEqual(new[] { syncSelection ? _right.gameObject : elsewhere.gameObject }, Selection.gameObjects);
            page.Move(1, range: true);
            CollectionAssert.AreEqual(new[] { _right, tail }, page.Picked);
            page.SelectAll();
            CollectionAssert.AreEqual(new[] { _left, _right, tail }, page.Picked);
            if (syncSelection) CollectionAssert.AreEquivalent(new[] { _left.gameObject, _right.gameObject, tail.gameObject }, Selection.gameObjects);

            page.Search = "hair";
            page.SelectAll();
            CollectionAssert.AreEqual(new[] { _left, _right }, page.Picked);
        }

        // Deleted a moment ago, before the page has read the scene again.
        [Test]
        public void TheArrowKeysLeaveOutDeletedRows()
        {
            YaspChain tail = NewStrand("Tail", _character);
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            Object.DestroyImmediate(_right.gameObject);
            page.Move(1);
            CollectionAssert.AreEqual(new[] { tail }, page.Picked);
            Object.DestroyImmediate(tail.gameObject);
            page.SelectAll();
            CollectionAssert.AreEqual(new[] { _left }, page.Picked);
        }

        // On a window that is shown: the keys go to the list after a click on a row, and to the field while the search has the focus. The
        // row that they go to is scrolled into view.
        [UnityTest]
        public IEnumerator RealKeysWork()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            for (int i = 0; i < 30; i++) NewStrand($"Strand {i}", _character);
            Object.DestroyImmediate(_window);
            _window = EditorWindow.GetWindow<YaspManager>();
            try
            {
                _window.position = new Rect(60f, 60f, 420f, 600f);
                if (!_window.IsBuilt) _window.CreateGUI();
                _window.SetRootObject(_character);
                _window.Focus();
                ChainsPage page = Show<ChainsPage>();
                for (int i = 0; i < 10; i++) yield return null;

                Click(page.List.Query(className: "yasp-listrow").ToList()[0].Q<Label>(className: "yasp-listrow__name"));
                for (int i = 0; i < 3; i++) yield return null;
                var focused = _window.rootVisualElement.focusController.focusedElement as VisualElement;
                Assert.IsTrue(focused != null && (focused == page.List || page.List.Contains(focused)), $"{focused} has the focus.");
                Press(KeyCode.DownArrow);
                CollectionAssert.AreEqual(new[] { _right }, page.Picked);
                Press(KeyCode.DownArrow, EventModifiers.Shift);
                Assert.AreEqual(2, page.Picked.Count);
                for (int i = 0; i < 25; i++) Press(KeyCode.DownArrow);
                CollectionAssert.AreEqual(new[] { page.All[27] }, page.Picked);
                for (int i = 0; i < 5; i++) yield return null;
                VisualElement row = page.List.Query(className: "yasp-listrow--on").First();
                Assert.IsNotNull(row, "The row isn't in view.");
                Assert.GreaterOrEqual(row.worldBound.yMin, page.List.worldBound.yMin - 1f);
                Assert.LessOrEqual(row.worldBound.yMax, page.List.worldBound.yMax + 1f);
                Press(KeyCode.A, EventModifiers.Control);
                Assert.AreEqual(32, page.Picked.Count);

                page.Click(_left);
                page.Q<ToolbarSearchField>().Q<TextField>().Focus();
                yield return null;
                Press(KeyCode.DownArrow);
                CollectionAssert.AreEqual(new[] { _left }, page.Picked);
            }
            finally
            {
                _window.Close();
            }
        }

        // To whatever has the focus, as Unity does.
        private void Press(KeyCode key, EventModifiers modifiers = EventModifiers.None) =>
            _window.SendEvent(new Event { type = EventType.KeyDown, keyCode = key, modifiers = modifiers });

        // Only that one, and the selection stays as it is.
        [Test]
        public void TheBoxOfARowSwitchesIt()
        {
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            Undo.IncrementCurrentGroup();
            page.Switch(_right, false);
            Assert.IsFalse(_right.enabled);
            Assert.IsTrue(_left.enabled);
            CollectionAssert.AreEqual(new[] { _left }, page.Picked);
            CollectionAssert.AreEqual(new[] { _left.gameObject }, Selection.gameObjects);
            Assert.AreEqual(UiText.SwitchOff, Undo.GetCurrentGroupName());
            Undo.PerformUndo();
            Assert.IsTrue(_right.enabled);
        }

        // All selected ones, also a hidden one and one that is off already, in one step for Undo.
        [Test]
        public void TheBoxOfASelectedRowSwitchesAllSelectedOnes()
        {
            YaspChain tail = NewStrand("Tail", _character), other = NewStrand("Skirt", _character);
            tail.enabled = false;
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            page.Click(_right, toggle: true);
            page.Click(tail, toggle: true);
            page.Search = "hair";
            page.Switch(_left, false);
            CollectionAssert.AreEqual(new[] { false, false, false, true }, new[] { _left, _right, tail, other }.Select(chain => chain.enabled));
            CollectionAssert.AreEqual(new[] { _left, _right, tail }, page.Picked);
            page.Switch(_right, true);
            CollectionAssert.AreEqual(new[] { true, true, true, true }, new[] { _left, _right, tail, other }.Select(chain => chain.enabled));
            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { false, false, false, true }, new[] { _left, _right, tail, other }.Select(chain => chain.enabled));
        }

        // Every kind has the same switch, also constraints of different kinds and winds, which aren't components of YASP like the others.
        [Test]
        public void EveryKindCanBeSwitched()
        {
            YaspParentConstraint hat = New("Hat", _character).gameObject.AddComponent<YaspParentConstraint>();
            YaspAimConstraint eye = New("Eye", _character).gameObject.AddComponent<YaspAimConstraint>();
            YaspWind wind = New("Weather").gameObject.AddComponent<YaspWind>();
            ConstraintsPage constraints = Show<ConstraintsPage>();
            constraints.Click(hat);
            constraints.Click(eye, toggle: true);
            constraints.Switch(eye, false);
            Assert.IsFalse(hat.enabled || eye.enabled);
            Show<CollidersPage>().Switch(_hand, false);
            Assert.IsFalse(_hand.enabled);
            Show<WindPage>().Switch(wind, false);
            Assert.IsFalse(wind.enabled);
        }

        // What the Inspector shows gray stays as it is.
        [Test]
        public void LockedOnesArentSwitched()
        {
            _right.gameObject.hideFlags |= HideFlags.NotEditable;
            Assert.IsFalse(ComponentSwitch.CanChange(_right));
            ComponentSwitch.Set(new Component[] { _left, null, _right }, false);
            Assert.IsFalse(_left.enabled);
            Assert.IsTrue(_right.enabled);
            _right.gameObject.hideFlags = HideFlags.None;
        }

        // An instance of a prefab gets an override.
        [Test]
        public void SwitchingAnInstanceIsAnOverride()
        {
            const string path = "Assets/YaspListPageTests.prefab";
            Transform source = New("Prefab");
            NewStrand("Hair", source);
            PrefabUtility.SaveAsPrefabAsset(source.gameObject, path);
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                Track(instance);
                YaspChain chain = instance.GetComponentInChildren<YaspChain>();
                ComponentSwitch.Set(new[] { chain }, false);
                using var serialized = new SerializedObject(chain);
                Assert.IsTrue(serialized.FindProperty("m_Enabled").prefabOverride);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void ProblemsAreCountedAndCanBeShownAlone()
        {
            YaspChain earring = New("Earring", _character).gameObject.AddComponent<YaspChain>();
            ChainsPage page = Show<ChainsPage>();
            CollectionAssert.AreEqual(new[] { UiText.NothingToMove }, page.ProblemsOf(earring));
            Assert.IsNull(page.ProblemsOf(_left));
            YaspNotice notice = _window.Notice;
            Assert.AreEqual("1 problem", notice.Text);
            Assert.IsTrue(notice.IsProblem);
            Assert.AreEqual(UiText.Show, notice.Action);
            Assert.IsFalse(YaspUI.IsShown(page.ShowAllButton));

            notice.Click();
            Assert.IsTrue(page.OnlyProblems);
            CollectionAssert.AreEqual(new[] { earring }, page.Shown);
            Assert.AreEqual("1 of 3 chains", page.CountLabel.text);
            Assert.IsTrue(YaspUI.IsShown(page.ShowAllButton));
            page.ShowOnlyProblems(false);
            Assert.AreEqual(3, page.Shown.Count);

            // Fixed: nothing to say.
            earring.TipOffset = Vector3.down;
            page.Refresh();
            Assert.IsNull(notice.Text);
        }

        // In place of the count, which is there again without it. Its button fixes the problem, and then nothing is left to say.
        [Test]
        public void ASelectedRowSaysWhatIsWrong()
        {
            YaspChain earring = New("Earring", _character).gameObject.AddComponent<YaspChain>();
            earring.transform.localPosition = new Vector3(0f, -0.1f, 0f);
            ChainsPage page = Show<ChainsPage>();
            YaspNotice notice = _window.Notice;
            Assert.AreEqual("1 problem", notice.Text);
            page.Click(earring);
            Assert.AreEqual(UiText.NothingToMoveShort, notice.Text);
            Assert.AreEqual(UiText.SetTipOffset, notice.Action);
            Assert.IsTrue(notice.IsProblem);
            page.Click(_left);
            Assert.AreEqual("1 problem", notice.Text);
            page.Click(earring, toggle: true);
            Assert.AreEqual(UiText.NothingToMoveShort, notice.Text);

            // Closed: until something is clicked again.
            notice.Close();
            Assert.AreEqual("1 problem", notice.Text);
            page.Refresh();
            Assert.AreEqual("1 problem", notice.Text);
            page.Click(earring);
            Assert.AreEqual(UiText.NothingToMoveShort, notice.Text);
            Show<CollidersPage>();
            Assert.AreEqual("1 problem", notice.Text, "The unused collider of the other tab.");
            Show<ChainsPage>();
            Assert.AreEqual(UiText.NothingToMoveShort, notice.Text);

            notice.Click();
            Assert.AreNotEqual(Vector3.zero, earring.TipOffset);
            Assert.IsNull(notice.Text);
            Undo.PerformUndo();
            Assert.AreEqual(Vector3.zero, earring.TipOffset);
        }

        // Its buttons are for the selected ones, not for every row with that problem.
        [Test]
        public void AFixChangesOnlyTheSelectedOnes()
        {
            YaspChain tail = NewStrand("Tail", _character);
            tail.Colliders = new[] { _head };
            _left.Radius = _right.Radius = tail.Radius = 0f;
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            page.Click(tail, toggle: true);
            Assert.AreEqual(UiText.SetRadius, _window.Notice.Action);
            _window.Notice.Click();
            Assert.Greater(_left.Radius.Value, 0f);
            Assert.Greater(tail.Radius.Value, 0f);
            Assert.AreEqual(0f, _right.Radius.Value);
            Assert.AreEqual("1 problem", _window.Notice.Text);
        }

        // All of them in full, which stay as they are while nothing changes, so that a click there isn't lost.
        [Test]
        public void TheNoticeOpensToShowAllProblems()
        {
            // It follows itself, and another constraint controls the same object.
            YaspPositionConstraint first = New("Hat", _character).gameObject.AddComponent<YaspPositionConstraint>();
            YaspPositionConstraint second = first.gameObject.AddComponent<YaspPositionConstraint>();
            first.Sources.Add(new ConstraintSource(first.transform));
            second.Sources.Add(new ConstraintSource(_head.transform));
            ConstraintsPage page = Show<ConstraintsPage>();
            page.Click(first);
            YaspNotice notice = _window.Notice;
            int count = notice.Hints.Count;
            Assert.Greater(count, 1);
            Assert.IsFalse(YaspUI.IsShown(notice.Details));
            notice.IsOpen = true;
            Assert.IsTrue(YaspUI.IsShown(notice.Details));
            List<VisualElement> Items() => notice.Details.Query(className: "yasp-hints__item").ToList();
            List<VisualElement> items = Items();
            CollectionAssert.AreEqual(notice.Hints.Select(hint => hint.Text), items.Select(item => item.Q<Label>(className: "yasp-hints__text").text));
            page.Refresh();
            CollectionAssert.AreEqual(items, Items());

            page.Click(second);
            Assert.IsFalse(notice.IsOpen);
            Assert.AreEqual(0, Items().Count);
        }

        // Show Setup Hints is off: ⚠ and the count stay.
        [Test]
        public void WithoutSetupHintsOnlyTheCountIsThere()
        {
            UserOptions.ShowSetupHints = false;
            CollidersPage page = Show<CollidersPage>();
            page.Click(_hand);
            Assert.AreEqual("1 problem", _window.Notice.Text);
            Assert.IsNotNull(page.ProblemsOf(_hand));
        }

        // Nothing collides with it.
        [Test]
        public void AColliderThatNothingUsesIsAProblem()
        {
            CollidersPage page = Show<CollidersPage>();
            CollectionAssert.AreEqual(new[] { UiText.UnusedCollider }, page.ProblemsOf(_hand));
            Assert.IsNull(page.ProblemsOf(_head));
            // Add to Chains is above its Inspector, so the notice has no button for it.
            page.Click(_hand);
            Assert.AreEqual(UiText.UnusedColliderShort, _window.Notice.Text);
            Assert.IsNull(_window.Notice.Action);
            _hand.IsGlobal = true;
            page.Refresh();
            Assert.IsNull(page.ProblemsOf(_hand));
            Assert.IsNull(_window.Notice.Text);
        }

        // Each chain gets it once, in one Undo step.
        [Test]
        public void AddColliderAddsItToEverySelectedChain()
        {
            _right.Colliders = new YaspCollider[0];
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            page.Click(_right, toggle: true);
            List<MenuChoice> choices = page.AddChoices();
            CollectionAssert.AreEqual(new[] { "Head", "Hand" }, choices.Select(choice => choice.Name));
            Assert.IsNotNull(choices[0].Do, "Only one has it:");
            choices[1].Do();
            CollectionAssert.AreEqual(new[] { _head, _hand }, _left.Colliders);
            CollectionAssert.AreEqual(new[] { _hand }, _right.Colliders);
            Assert.IsTrue(page.AddChoices()[1].IsOn);
            Assert.IsNull(page.AddChoices()[1].Do);
            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { _head }, _left.Colliders);
            CollectionAssert.IsEmpty(_right.Colliders);
        }

        // Also the colliders of the character of a chain, when the window shows only a part of it.
        [Test]
        public void AddColliderOffersTheCollidersOfTheCharacter()
        {
            _character.gameObject.AddComponent<Animator>();
            _window.SetRootObject(_left.transform);
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            CollectionAssert.AreEqual(new[] { "Head", "Hand" }, page.AddChoices().Select(choice => choice.Name));
        }

        [Test]
        public void RemoveColliderTakesItOutOfEverySelectedChain()
        {
            _left.Colliders = new[] { _head, _hand, null };
            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            page.Click(_right, toggle: true);
            CollectionAssert.AreEqual(new[] { "Head", "Hand", null, UiText.None }, page.RemoveChoices().Select(choice => choice.Name));
            page.RemoveChoices()[0].Do();
            Assert.AreEqual(2, _left.Colliders.Count);
            Assert.AreSame(_hand, _left.Colliders[0]);
            Assert.IsTrue(ListRules.IsEmpty(_left.Colliders[1]));
            CollectionAssert.IsEmpty(_right.Colliders);

            // A collider that was deleted stays as Missing in the lists.
            Object.DestroyImmediate(_hand);
            page.Refresh();
            List<MenuChoice> choices = page.RemoveChoices();
            CollectionAssert.AreEqual(new[] { UiText.Missing, UiText.None }, choices.Select(choice => choice.Name));
            choices[0].Do();
            Assert.AreEqual(1, _left.Colliders.Count);
            Assert.IsTrue(ListRules.IsEmpty(_left.Colliders[0]));
            page.RemoveChoices().Single().Do();
            CollectionAssert.IsEmpty(_left.Colliders);
            Assert.IsFalse(page.RemoveButton.enabledSelf);
        }

        [Test]
        public void AddToChainsAddsTheSelectedColliders()
        {
            YaspChain tail = NewStrand("Tail", _character);
            CollidersPage page = Show<CollidersPage>();
            page.Click(_head);
            page.Click(_hand, toggle: true);
            List<MenuChoice> choices = page.ChainChoices();
            CollectionAssert.AreEqual(new[] { UiText.AllChains, null, "Hair L", "Hair R", "Tail" }, choices.Select(choice => choice.Name));
            choices[4].Do();
            CollectionAssert.AreEqual(new[] { _head, _hand }, tail.Colliders);
            choices = page.ChainChoices();
            Assert.IsTrue(choices[4].IsOn);
            choices[0].Do();
            CollectionAssert.AreEqual(new[] { _head, _hand }, _left.Colliders);
            CollectionAssert.AreEqual(new[] { _head, _hand }, _right.Colliders);
            Assert.IsTrue(page.ChainChoices()[0].IsOn);
            Assert.IsFalse(page.AddToChainsButton.enabledSelf);
        }

        // Presets have no Radius, so each chain keeps its own. Saving takes one chain.
        [Test]
        public void PresetsApplyToEverySelectedChain()
        {
            var preset = Track(ScriptableObject.CreateInstance<YaspPreset>());
            using (var serialized = new SerializedObject(preset))
            {
                serialized.FindProperty("settings.gravity.value").floatValue = 0.4f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            _left.Radius = 0.2f;
            ChainsPage.Apply(preset, new[] { _left, _right });
            Assert.AreEqual(0.4f, _left.Gravity.Value);
            Assert.AreEqual(0.4f, _right.Gravity.Value);
            Assert.AreEqual(0.2f, _left.Radius.Value);

            ChainsPage page = Show<ChainsPage>();
            page.Click(_left);
            Assert.IsNotNull(page.PresetChoices().Last().Do);
            page.Click(_right, toggle: true);
            Assert.AreEqual(UiText.SavePreset, page.PresetChoices().Last().Name);
            Assert.IsNull(page.PresetChoices().Last().Do);
        }

        // The other ones get the preset, as with the buttons for colliders.
        [Test]
        public void PresetsLeaveChainsOfANewerVersionAsTheyAre()
        {
            var preset = Track(ScriptableObject.CreateInstance<YaspPreset>());
            ChainSettings settings = ChainSettings.Default;
            settings.Gravity = 0.4f;
            preset.CopyFrom(settings);
            float before = _left.Gravity.Value;
            ((IVersionedData)_left).DataVersion = 99;
            ChainsPage.Apply(preset, new[] { _left, _right });
            Assert.AreEqual(before, _left.Gravity.Value);
            Assert.AreEqual(0.4f, _right.Gravity.Value);
            Assert.DoesNotThrow(() => ChainsPage.Apply(preset, new[] { _left }));
            Assert.AreEqual(before, _left.Gravity.Value);
        }

        // Selected, and gone again with Undo.
        [Test]
        public void AddWindAddsOne()
        {
            WindPage page = Show<WindPage>();
            Assert.IsTrue(page.Foot.Contains(page.AddWindButton));
            YaspWind wind = page.AddWind();
            Track(wind.gameObject);
            Assert.AreEqual(UiText.NewWind, wind.name);
            CollectionAssert.Contains(page.All, wind);
            CollectionAssert.AreEqual(new[] { wind }, page.Picked);
            CollectionAssert.AreEqual(new[] { wind.gameObject }, Selection.gameObjects);
            Undo.PerformUndo();
            Assert.IsTrue(wind == null);
        }

        // Without a selection the list takes the whole page; with one, the height that was dragged, which every list keeps.
        [Test]
        public void TheLineBelowTheListSetsItsHeight()
        {
            const string key = "YanK.Yasp.ListHeight";
            bool had = EditorPrefs.HasKey(key);
            float before = EditorPrefs.GetFloat(key);
            try
            {
                ChainsPage page = Show<ChainsPage>();
                Assert.AreEqual(StyleKeyword.Null, page.List.style.height.keyword);
                page.Click(_left);
                page.SetListHeight(10f);
                Assert.AreEqual(44f, page.List.style.height.value.value);
                page.SetListHeight(120f);
                Assert.AreEqual(120f, EditorPrefs.GetFloat(key));
                CollidersPage other = Show<CollidersPage>();
                other.Click(_head);
                Assert.AreEqual(120f, other.List.style.height.value.value);
            }
            finally
            {
                if (had) EditorPrefs.SetFloat(key, before);
                else EditorPrefs.DeleteKey(key);
            }
        }

        // List on Left When Wide, the first setting: from a wide window on, the list is on the left of the Inspector, as wide as it was
        // dragged. Without a selection it takes the whole page either way.
        [Test]
        public void AWideWindowHasTheListOnTheLeft()
        {
            Assert.AreEqual(ListPlace.Auto, ListLayout.Place);
            ChainsPage page = Show<ChainsPage>();
            page.Fit(ListRules.WideWindow);
            Assert.IsTrue(page.IsListOnLeft);
            Assert.AreEqual(StyleKeyword.Null, page.Side.style.width.keyword);
            page.Click(_left);
            Assert.IsTrue(page.ClassListContains("yasp-listpage--left"));
            Assert.AreEqual(ListRules.StartWidth, page.Side.style.width.value.value);
            Assert.AreEqual(StyleKeyword.Null, page.List.style.height.keyword);

            page.Fit(ListRules.WideWindow - 1f);
            Assert.IsFalse(page.IsListOnLeft);
            Assert.IsFalse(page.ClassListContains("yasp-listpage--left"));
            Assert.AreEqual(StyleKeyword.Null, page.Side.style.width.keyword);
            Assert.AreNotEqual(StyleKeyword.Null, page.List.style.height.keyword);
        }

        // List on Top and List on Left, whatever the width of the window.
        [Test]
        public void TheSettingPutsTheListOnTopOrOnTheLeft([Values(0, 1, 2)] int setting)
        {
            var place = (ListPlace)setting;
            ListLayout.Place = place;
            ChainsPage page = Show<ChainsPage>();
            foreach (float width in new[] { 500f, 900f })
            {
                page.Fit(width);
                Assert.AreEqual(place == ListPlace.Left || place == ListPlace.Auto && width >= ListRules.WideWindow, page.IsListOnLeft, $"{place} at {width}");
            }
        }

        // ⋮ of the window has the three, with a tick at the one that is set. The list that is shown moves at once, the others when they
        // are shown.
        [Test]
        public void TheMenuOfTheWindowSetsWhereTheListIs()
        {
            ChainsPage page = Show<ChainsPage>();
            page.Fit(500f);
            List<MenuChoice> choices = ListLayout.Choices();
            CollectionAssert.AreEqual(new[] { UiText.ListOnLeftWhenWide, UiText.ListOnTop, UiText.ListOnLeft }, choices.Select(choice => choice.Name));
            CollectionAssert.AreEqual(new[] { true, false, false }, choices.Select(choice => choice.IsOn));
            var menu = new GenericMenu();
            _window.AddItemsToMenu(menu);
            Assert.AreEqual(3, menu.GetItemCount());

            choices[2].Do();
            Assert.AreEqual(ListPlace.Left, ListLayout.Place);
            CollectionAssert.AreEqual(new[] { false, false, true }, ListLayout.Choices().Select(choice => choice.IsOn));
            Assert.IsTrue(page.IsListOnLeft);
            CollidersPage colliders = Show<CollidersPage>();
            Assert.IsTrue(colliders.IsListOnLeft);
            ListLayout.Choices()[1].Do();
            Assert.IsFalse(colliders.IsListOnLeft);
            Assert.IsFalse(Show<ChainsPage>().IsListOnLeft);
        }

        // The line beside the list on the left sets its width, which every list keeps. The Inspector keeps 300 px: in a narrower
        // window the list gives way, and gets its width back in a wider one.
        [Test]
        public void TheLineBesideTheListSetsItsWidth()
        {
            ListLayout.Place = ListPlace.Left;
            ChainsPage page = Show<ChainsPage>();
            page.Fit(900f);
            page.Click(_left);
            page.SetListWidth(10f);
            Assert.AreEqual(ListRules.LeastWidth, page.Side.style.width.value.value);
            page.SetListWidth(2000f);
            Assert.AreEqual(900f - 5f - 300f, page.Side.style.width.value.value);
            page.SetListWidth(320f);
            Assert.AreEqual(320f, EditorPrefs.GetFloat(kWidthKey));
            Assert.AreEqual(320f, page.Side.style.width.value.value);

            CollidersPage other = Show<CollidersPage>();
            other.Fit(900f);
            other.Click(_head);
            Assert.AreEqual(320f, other.Side.style.width.value.value);
            other.Fit(400f);
            Assert.AreEqual(ListRules.LeastWidth, other.Side.style.width.value.value);
            other.Fit(600f);
            Assert.AreEqual(600f - 5f - 300f, other.Side.style.width.value.value);
            other.Fit(900f);
            Assert.AreEqual(320f, other.Side.style.width.value.value);
            Assert.AreEqual(320f, EditorPrefs.GetFloat(kWidthKey));
        }

        // Nothing is built again: the selection, the search and the Inspector stay.
        [Test]
        public void MovingTheListKeepsWhatIsSelectedAndSearched()
        {
            ChainsPage page = Show<ChainsPage>();
            page.Fit(500f);
            page.Click(_left);
            page.Click(_right, toggle: true);
            page.Search = "l hair";
            InspectorElement inspector = page.Inspectors.Q<InspectorElement>();
            Assert.IsNotNull(inspector);
            foreach (ListPlace place in new[] { ListPlace.Left, ListPlace.Top, ListPlace.Auto })
            {
                ListLayout.Place = place;
                Assert.AreEqual(place == ListPlace.Left, page.IsListOnLeft, $"{place}");
                CollectionAssert.AreEqual(new[] { _left, _right }, page.Picked, $"{place}");
                Assert.AreEqual("l hair", page.Search, $"{place}");
                CollectionAssert.AreEqual(new[] { _left }, page.Shown, $"{place}");
                Assert.AreSame(inspector, page.Inspectors.Q<InspectorElement>(), $"{place}");
            }
        }

        // On a window that is shown: it moves the list when it becomes wider or narrower, and where the list and the Inspector are
        // scrolled stays.
        [UnityTest]
        public IEnumerator MovingTheListKeepsWhereItIsScrolled()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            const string heightKey = "YanK.Yasp.ListHeight";
            bool hadHeight = EditorPrefs.HasKey(heightKey);
            float height = EditorPrefs.GetFloat(heightKey);
            EditorPrefs.DeleteKey(heightKey);
            for (int i = 0; i < 30; i++) NewStrand($"Strand {i}", _character);
            Object.DestroyImmediate(_window);
            _window = EditorWindow.GetWindow<YaspManager>();
            try
            {
                _window.position = new Rect(60f, 60f, 900f, 600f);
                if (!_window.IsBuilt) _window.CreateGUI();
                _window.SetRootObject(_character);
                ChainsPage page = Show<ChainsPage>();
                page.Click(_left);
                page.Click(_right, toggle: true);
                for (int i = 0; i < 10; i++) yield return null;
                Assert.IsTrue(page.IsListOnLeft);
                Assert.AreEqual(ListRules.StartWidth, page.Side.layout.width, 1f);

                _window.position = new Rect(60f, 60f, 600f, 600f);
                for (int i = 0; i < 10; i++) yield return null;
                Assert.IsFalse(page.IsListOnLeft);
                Assert.AreEqual(160f, page.List.layout.height, 1f);

                ScrollView rows = page.List.Q<ScrollView>();
                rows.scrollOffset = new Vector2(0f, 100f);
                page.Below.scrollOffset = new Vector2(0f, 150f);
                for (int i = 0; i < 3; i++) yield return null;
                foreach (ListPlace place in new[] { ListPlace.Left, ListPlace.Top })
                {
                    ListLayout.Place = place;
                    for (int i = 0; i < 10; i++) yield return null;
                    Assert.AreEqual(place == ListPlace.Left, page.IsListOnLeft, $"{place}");
                    Assert.AreEqual(100f, rows.scrollOffset.y, 0.5f, $"The list with {place}");
                    Assert.AreEqual(150f, page.Below.scrollOffset.y, 0.5f, $"The Inspector with {place}");
                    CollectionAssert.AreEqual(new[] { _left, _right }, page.Picked, $"{place}");
                }
            }
            finally
            {
                _window.Close();
                if (hadHeight) EditorPrefs.SetFloat(heightKey, height);
                else EditorPrefs.DeleteKey(heightKey);
            }
        }

        // Edit YASP works on the root object of the window. Without Sync Selection, the clicked one shows its handles there.
        [UnityTest]
        public IEnumerator EditYaspFollowsTheList()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            var scene = EditorWindow.CreateWindow<SceneView>();
            try
            {
                scene.position = new Rect(60f, 60f, 600f, 400f);
                scene.Focus();
                yield return null;
                ToolManager.SetActiveTool<EditTool>();
                yield return null;
                ToolOptions.SyncSelection = false;
                Selection.activeTransform = null;
                ChainsPage page = Show<ChainsPage>();
                page.Click(_right);
                Assert.AreSame(_character, EditTool.Picks.Character);
                Assert.AreSame(_right, EditTool.Picks.Picked);
            }
            finally
            {
                scene.Close();
            }
        }

        // On a window that is shown: a row shows its component, Ctrl adds one, Find selects it, and the box of Sync Selection is the
        // option of Edit YASP.
        [UnityTest]
        public IEnumerator RealClicksWork()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            Object.DestroyImmediate(_window);
            _window = EditorWindow.GetWindow<YaspManager>();
            try
            {
                _window.position = new Rect(60f, 60f, 420f, 600f);
                if (!_window.IsBuilt) _window.CreateGUI();
                _window.SetRootObject(_character);
                ChainsPage page = Show<ChainsPage>();
                for (int i = 0; i < 10; i++) yield return null;

                List<VisualElement> rows = page.List.Query(className: "yasp-listrow").ToList();
                Assert.AreEqual(2, rows.Count);
                Assert.AreEqual("Hair L", rows[0].Q<Label>(className: "yasp-listrow__name").text);
                Assert.AreEqual("Armature/Head", rows[0].Q<Label>(className: "yasp-listrow__path").text);
                Click(rows[0].Q<Label>(className: "yasp-listrow__name"));
                CollectionAssert.AreEqual(new[] { _left }, page.Picked);
                Click(rows[1].Q<Label>(className: "yasp-listrow__name"), EventModifiers.Control);
                CollectionAssert.AreEqual(new[] { _left, _right }, page.Picked);
                for (int i = 0; i < 3; i++) yield return null;
                Assert.IsTrue(page.List.Query(className: "yasp-listrow").ToList().All(row => row.ClassListContains("yasp-listrow--on")));

                // The box of a row switches the selected ones, also with a modifier key held, and selects nothing.
                Toggle Box(int row) => page.List.Query(className: "yasp-listrow").ToList()[row].Q<Toggle>();
                Assert.IsTrue(Box(0).value);
                Click(Box(0));
                Assert.IsFalse(_left.enabled || _right.enabled);
                CollectionAssert.AreEqual(new[] { _left, _right }, page.Picked);
                for (int i = 0; i < 3; i++) yield return null;
                Assert.IsTrue(page.List.Query(className: "yasp-listrow").ToList().All(row => row.ClassListContains("yasp-listrow--off")));
                Click(Box(1), EventModifiers.Control);
                Assert.IsTrue(_left.enabled && _right.enabled);
                CollectionAssert.AreEqual(new[] { _left, _right }, page.Picked);
                for (int i = 0; i < 3; i++) yield return null;
                Assert.IsFalse(page.List.Query(className: "yasp-listrow").ToList().Any(row => row.ClassListContains("yasp-listrow--off")));

                ToolOptions.SyncSelection = false;
                Click(page.List.Query(className: "yasp-listrow").ToList()[1].Q<Button>());
                CollectionAssert.AreEqual(new[] { _right }, page.Picked);
                CollectionAssert.AreEqual(new[] { _right.gameObject }, Selection.gameObjects);

                Click(page.SyncToggle);
                Assert.IsTrue(ToolOptions.SyncSelection);
            }
            finally
            {
                _window.Close();
            }
        }

        // The action row has Presets and the foot Preview, so the Inspector below the list has neither, but keeps the line. On a window
        // that is shown, which builds the Inspector.
        [UnityTest]
        public IEnumerator TheInspectorBelowLeavesPresetsAndPreviewToTheWindow()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            Object.DestroyImmediate(_window);
            _window = EditorWindow.GetWindow<YaspManager>();
            try
            {
                _window.position = new Rect(60f, 60f, 420f, 600f);
                if (!_window.IsBuilt) _window.CreateGUI();
                _window.SetRootObject(_character);
                ChainsPage chains = Show<ChainsPage>();
                chains.Click(_left);
                for (int i = 0; i < 5; i++) yield return null;
                VisualElement line = chains.Inspectors.Q("line");
                Assert.IsNotNull(line);
                Assert.IsNull(line.Q<Button>());
                Assert.IsNull(chains.Inspectors.Q<PreviewButton>());
                Assert.IsNotNull(chains.PresetsButton.panel);

                CollidersPage colliders = Show<CollidersPage>();
                colliders.Click(_head);
                for (int i = 0; i < 5; i++) yield return null;
                Assert.Greater(colliders.Inspectors.Q<InspectorElement>().childCount, 0);
                Assert.IsNull(colliders.Inspectors.Q<PreviewButton>());
            }
            finally
            {
                _window.Close();
            }
        }

        private static void Click(VisualElement target, EventModifiers modifiers = EventModifiers.None)
        {
            Vector2 place = target.worldBound.center;
            Send<PointerDownEvent>(target, EventType.MouseDown, place, modifiers);
            Send<PointerUpEvent>(target, EventType.MouseUp, place, modifiers);
        }

        private static void Send<T>(VisualElement target, EventType type, Vector2 place, EventModifiers modifiers) where T : PointerEventBase<T>, new()
        {
            using T sent = PointerEventBase<T>.GetPooled(new Event { type = type, mousePosition = place, button = 0, clickCount = 1, modifiers = modifiers });
            sent.target = target;
            target.SendEvent(sent);
        }

        private T Show<T>() where T : YaspPage
        {
            _window.ShowPage<T>();
            return _window.Page<T>();
        }

        // A root with a bone below it, so that it can move, and a radius, so that colliders stop it: no problems.
        private YaspChain NewStrand(string name, Transform parent)
        {
            Transform[] bones = NewLine(parent, name, name + " End");
            var chain = bones[0].gameObject.AddComponent<YaspChain>();
            chain.Radius = 0.05f;
            return chain;
        }
    }
}
