using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // A tab of YASP Manager that lists the components of one kind: those of the root object, or those of every open scene without
    // one. A search and how many there are, then a row for each, with a box that switches it on and off and ⚠ when it has a problem.
    // Rows are selected as in the Hierarchy, also with the arrow keys, and below the list, or on its right in a wide window, are buttons
    // for the selected ones and their Inspector, which changes all of them at once.
    internal abstract class ListPage<T> : YaspPage where T : Component
    {
        private const string kSheet = "Packages/com.yank.yasp/Editor/Manager/ListPage.uss";
        private const string kSelectAll = "SelectAll";
        private const string kHeightKey = "YanK.Yasp.ListHeight", kWidthKey = "YanK.Yasp.ListWidth";
        private const float kRowHeight = 22f, kLeast = 44f, kStartHeight = 160f, kLine = 5f;

        private readonly List<T> _all = new List<T>(), _shown = new List<T>();
        private readonly Dictionary<T, List<string>> _problems = new Dictionary<T, List<string>>();
        private readonly RowPicks<T> _picks = new RowPicks<T>();
        private readonly List<T> _inspected = new List<T>();
        private readonly List<UnityEditor.Editor> _editors = new List<UnityEditor.Editor>();
        private readonly ToolbarSearchField _search;
        private readonly Label _count;
        private readonly Button _showAll;
        private readonly ListView _list;
        private readonly VisualElement _side, _split, _actions, _inspectors;
        private readonly ScrollView _edit;
        private readonly Toggle _sync;
        private string _searchText = string.Empty;
        private bool _onlyProblems, _isEntered, _hasPicked, _isLeft;
        // What the page selected itself, so that it doesn't take that as a selection made somewhere else.
        private GameObject[] _selecting;
        private float _dragStart, _dragSize;
        // The last width of the page that was known.
        private float _width = float.NaN;

        protected ListPage(YaspManager window) : base(window, false)
        {
            AddToClassList("yasp-listpage");
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(kSheet);
            if (sheet != null) styleSheets.Add(sheet);

            _search = YaspUI.Search(_searchText, text => Search = text);
            _count = YaspUI.Text(null, "yasp-listpage__count");
            _count.AddToClassList("yasp-dim");
            _showAll = YaspUI.Button(null, UiText.ShowAll, () => ShowOnlyProblems(false), UiText.ShowAllTooltip);
            _list = YaspUI.List(_shown, kRowHeight, () => new Row(this), (row, i) => ((Row)row).Show(i < _shown.Count ? _shown[i] : null));
            _list.AddToClassList("yasp-listpage__list");
            // The search goes with the list, above it also when the list is on the left.
            _side = YaspUI.Box("yasp-listpage__side", YaspUI.Block(YaspUI.Line(_search, _count, _showAll)), _list);
            // Before the list itself, which has no selection of its own here and would only scroll. Not on the list, as what is in it gets
            // the keys first in 2022.3 and keeps them.
            _side.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            _side.RegisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
            // Ctrl+A can also come as a command of the Edit menu.
            _side.RegisterCallback<ValidateCommandEvent>(e =>
            {
                if (e.commandName == kSelectAll && IsForList(e)) e.StopPropagation();
            }, TrickleDown.TrickleDown);
            _side.RegisterCallback<ExecuteCommandEvent>(e =>
            {
                if (e.commandName != kSelectAll || !IsForList(e)) return;
                SelectAll();
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            Add(_side);

            _split = YaspUI.Box("yasp-listpage__split");
            _split.RegisterCallback<PointerDownEvent>(StartDrag);
            _split.RegisterCallback<PointerMoveEvent>(Drag);
            _split.RegisterCallback<PointerUpEvent>(EndDrag);
            Add(_split);

            _edit = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _edit.AddToClassList("yasp-page__scroll");
            _edit.AddToClassList("yasp-listpage__edit");
            _edit.contentContainer.AddToClassList("yasp-page__end");
            YaspUI.NoDrop(_edit);
            _actions = YaspUI.Line();
            _actions.AddToClassList("yasp-line--wrap");
            AddActions(_actions);
            VisualElement actions = YaspUI.Box("yasp-listpage__actions", _actions);
            YaspUI.Show(actions, _actions.childCount > 0);
            _edit.Add(actions);
            _inspectors = new VisualElement();
            _edit.Add(_inspectors);
            Add(_edit);

            _sync = YaspUI.Check(UiText.SyncSelection, ToolOptions.SyncSelection, isOn => ToolOptions.SyncSelection = isOn, UiText.SyncSelectionTooltip);
            Foot.Add(_sync);
            Foot.Add(YaspUI.Space());
            AddToFoot(Foot);
            // Also when the window becomes wider or narrower.
            RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (e.newRect.width != e.oldRect.width) Fit(e.newRect.width);
            });
            ShowPicked();
        }

        // ── What each kind of page says ──

        // "12 chains".
        protected abstract string Count(int shown, int all);

        // The components it lists, in the order of the Hierarchy.
        protected virtual void Find(List<T> found) => ListScope.Find(RootObject, found);

        // The paths of the rows begin below this. Null: at the top of the scene.
        protected internal virtual Transform PathRoot => RootObject;

        // What kind of component it is, where the page lists several kinds. Null: nothing.
        protected internal virtual string KindOf(T item) => null;

        // Each kind of component has its own Inspector, with a title.
        protected virtual bool HasKinds => false;

        // Buttons for the selected ones, above their Inspector.
        protected virtual void AddActions(VisualElement line) { }

        // After the selection or the scene changed.
        protected virtual void RefreshActions() { }

        // After Sync Selection, in the foot of the window.
        protected virtual void AddToFoot(VisualElement foot) { }

        // What Find shows in the Scene view: where its lines are, see YaspSceneView.
        protected internal virtual Bounds BoundsOf(T item) => new Bounds(YaspSceneView.Shown(item.transform).position, Vector3.one * 0.5f);

        // ── For the pages and the tests ──

        internal IReadOnlyList<T> All => _all;

        // The rows, after the search and the filter.
        internal IReadOnlyList<T> Shown => _shown;

        // The selected ones, in the order of the list.
        internal List<T> Picked => _all.Where(_picks.Contains).ToList();

        // Null: none.
        internal IReadOnlyList<string> ProblemsOf(T item) => item != null && _problems.TryGetValue(item, out List<string> problems) ? problems : null;

        internal bool OnlyProblems => _onlyProblems;

        internal ListView List => _list;

        // The search and the list below it.
        internal VisualElement Side => _side;

        // What scrolls below the list or on its right: the buttons for the selected ones and their Inspector.
        internal ScrollView Below => _edit;

        // On the left of the Inspector, not on top of it.
        internal bool IsListOnLeft => _isLeft;

        internal Label CountLabel => _count;

        internal Button ShowAllButton => _showAll;

        internal Toggle SyncToggle => _sync;

        // The Inspectors of the selected ones, one for each kind.
        internal VisualElement Inspectors => _inspectors;

        internal IReadOnlyList<UnityEditor.Editor> Editors => _editors;

        internal VisualElement Actions => _actions;

        // What typing into the search does.
        internal string Search
        {
            get => _searchText;
            set
            {
                _searchText = value ?? string.Empty;
                _search.SetValueWithoutNotify(_searchText);
                ShowRows();
            }
        }

        // ── The page ──

        public override void Enter()
        {
            _isEntered = true;
            Selection.selectionChanged += OnSelectionChanged;
            ToolOptions.Changed += OnOptionsChanged;
            ListLayout.Changed += Fit;
            _sync.SetValueWithoutNotify(ToolOptions.SyncSelection);
            Fit();
        }

        public override void Leave()
        {
            _isEntered = false;
            Selection.selectionChanged -= OnSelectionChanged;
            ToolOptions.Changed -= OnOptionsChanged;
            ListLayout.Changed -= Fit;
            ClearInspectors();
        }

        public override void Refresh()
        {
            Find(_all);
            var listed = new HashSet<T>(_all);
            _picks.Keep(item => item != null && listed.Contains(item));
            FindProblems();
            ShowRows();
            ShowPicked();
            RefreshActions();
            SayWhatIsWrong();
        }

        private void FindProblems()
        {
            _problems.Clear();
            List<YaspComponent> components = _all.OfType<YaspComponent>().ToList();
            if (components.Count == 0) return;
            foreach (SetupHint hint in SetupCheck.Run(components))
                foreach (YaspComponent component in hint.Components)
                {
                    if (!(component is T item)) continue;
                    if (!_problems.TryGetValue(item, out List<string> texts)) _problems.Add(item, texts = new List<string>());
                    if (!texts.Contains(hint.Text)) texts.Add(hint.Text);
                }
        }

        private void ShowRows()
        {
            _shown.Clear();
            Transform root = PathRoot;
            foreach (T item in _all)
            {
                if (item == null || _onlyProblems && !_problems.ContainsKey(item)) continue;
                if (ListRules.Matches(_searchText, item.name, KindOf(item), ListRules.PathOf(item.transform, root))) _shown.Add(item);
            }
            _list.RefreshItems();
            _count.text = Count(_shown.Count, _all.Count);
            YaspUI.Show(_showAll, _onlyProblems);
            if (_problems.Count > 0 && !_onlyProblems) Say(UiText.Problems(_problems.Count), true, UiText.Show, () => ShowOnlyProblems(true));
            else Hush();
        }

        // What is wrong with the selected ones, with the buttons that fix it. Until they are fixed, others are selected or the user
        // closes it, it is there instead of how many problems the list has.
        private void SayWhatIsWrong()
        {
            List<T> picked = Picked;
            // Not what FindProblems found, whose buttons are for the whole list.
            List<SetupHint> hints = UserOptions.ShowSetupHints && picked.Any(_problems.ContainsKey) ? SetupCheck.Run(picked.OfType<YaspComponent>()) : null;
            if (hints != null && hints.Count > 0) Window.Notice.Say(NoticeMessage.About(_picks, this, hints, Refresh));
            else Window.Notice.Hush(_picks);
        }

        // What Show in the notice and Show All do.
        internal void ShowOnlyProblems(bool isOn)
        {
            _onlyProblems = isOn;
            ShowRows();
        }

        // Builds the Inspectors only when other ones are selected, so that a click or a text being typed in them isn't stopped.
        private void ShowPicked()
        {
            List<T> picked = Picked;
            _hasPicked = picked.Count > 0;
            EnableInClassList("yasp-listpage--picked", _hasPicked);
            YaspUI.Show(_split, _hasPicked);
            YaspUI.Show(_edit, _hasPicked);
            ShowSize();
            if (!_isEntered || picked.SequenceEqual(_inspected)) return;
            ClearInspectors();
            _inspected.AddRange(picked);
            foreach (IGrouping<Type, T> kind in picked.GroupBy(item => item.GetType()))
            {
                Object[] targets = kind.Cast<Object>().ToArray();
                UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(targets);
                if (editor is YaspEditor yaspEditor) yaspEditor.IsInManager = true;
                _editors.Add(editor);
                VisualElement box = YaspUI.Box("yasp-listpage__inspector");
                if (HasKinds) box.Add(YaspUI.Title(UiText.Several(kind.Key, targets.Length)));
                box.Add(new InspectorElement(editor));
                _inspectors.Add(box);
            }
        }

        private void ClearInspectors()
        {
            _inspectors.Clear();
            foreach (UnityEditor.Editor editor in _editors)
                if (editor != null) Object.DestroyImmediate(editor);
            _editors.Clear();
            _inspected.Clear();
        }

        // ── Selecting ──

        // What a click on its row does. toggle: Ctrl or Cmd was held. range: Shift.
        internal void Click(T item, bool toggle = false, bool range = false)
        {
            if (item == null) return;
            _picks.Click(_shown, item, toggle, range);
            PicksChanged();
            Follow(ToolOptions.SyncSelection);
        }

        // What the arrow keys do. step: 1 is down and -1 up. range: Shift was held.
        internal void Move(int step, bool range = false)
        {
            ForgetDeleted();
            bool hadPicked = _hasPicked;
            _picks.Move(_shown, step, range);
            PicksChanged();
            Follow(ToolOptions.SyncSelection);
            ScrollToLast();
            // The list gets lower for the Inspector, so the row can be out of sight afterwards.
            if (!hadPicked) _list.schedule.Execute(ScrollToLast);
        }

        // What Ctrl+A does.
        internal void SelectAll()
        {
            ForgetDeleted();
            _picks.SelectAll(_shown);
            PicksChanged();
            Follow(ToolOptions.SyncSelection);
        }

        // Rows of what was deleted a moment ago are still there until the next Refresh.
        private void ForgetDeleted()
        {
            if (_shown.Any(item => item == null)) Refresh();
        }

        private void ScrollToLast()
        {
            int index = _shown.IndexOf(_picks.Last);
            if (index >= 0) _list.ScrollToItem(index);
        }

        // Only while the list or something in it has the focus: in the search and in the Inspector, the keys are for the fields.
        private bool IsForList(EventBase e) => e.target is VisualElement target && (target == _list || _list.Contains(target));

        private void OnKeyDown(KeyDownEvent e)
        {
            if (e.altKey || !IsForList(e)) return;
            if (e.actionKey && !e.shiftKey && e.keyCode == KeyCode.A) SelectAll();
            else if (!e.actionKey && e.keyCode == KeyCode.UpArrow) Move(-1, e.shiftKey);
            else if (!e.actionKey && e.keyCode == KeyCode.DownArrow) Move(1, e.shiftKey);
            else return;
            e.StopPropagation();
        }

        // Comes for the same arrow keys.
        private void OnNavigationMove(NavigationMoveEvent e)
        {
            if (!IsForList(e)) return;
            if (e.direction == NavigationMoveEvent.Direction.Up || e.direction == NavigationMoveEvent.Direction.Down) e.StopPropagation();
        }

        // What the box of its row does. A selected row takes the other selected ones along. What is selected stays.
        internal void Switch(T item, bool isOn)
        {
            if (item == null) return;
            ComponentSwitch.Set(_picks.With(item), isOn);
            _list.RefreshItems();
        }

        // Selects only this one, everywhere, and shows it in the Scene view: what Find does.
        internal void Locate(T item)
        {
            if (item == null) return;
            _picks.Set(new[] { item });
            PicksChanged();
            Follow(true);
            EditorGUIUtility.PingObject(item.gameObject);
            SceneView view = SceneView.lastActiveSceneView;
            if (view != null && !EditorUtility.IsPersistent(item)) view.Frame(BoundsOf(item), false);
        }

        // Selects these, as if they were clicked. For a page that adds one.
        protected void Pick(IEnumerable<T> items)
        {
            _picks.Set(items);
            PicksChanged();
            Follow(ToolOptions.SyncSelection);
        }

        private void PicksChanged()
        {
            ShowPicked();
            _list.RefreshItems();
            RefreshActions();
            // Said again for the same ones after a click, also when the user has closed it.
            Window.Notice.Hush(_picks);
            SayWhatIsWrong();
        }

        // The Hierarchy, and Edit YASP when it is on.
        private void Follow(bool select)
        {
            List<T> picked = Picked;
            if (picked.Count == 0) return;
            if (select)
            {
                _selecting = picked.Select(item => item.gameObject).Distinct().ToArray();
                Selection.objects = _selecting.Cast<Object>().ToArray();
            }
            if (picked[0] is YaspComponent first && ToolManager.activeToolType == typeof(EditTool))
            {
                EditTool.SetCharacter(RootObject != null ? RootObject : YaspManager.CharacterOf(first.transform));
                // Without Sync Selection the clicked one shows its handles, as a click on its dot does.
                if (!select && picked.Count == 1) EditTool.Picks.Pick(first);
                SceneView.RepaintAll();
            }
        }

        // With Sync Selection, the rows of what was selected somewhere else, also in the Scene view with Edit YASP. A selection without
        // anything of the list leaves the rows as they are.
        private void OnSelectionChanged()
        {
            if (!ToolOptions.SyncSelection) return;
            GameObject[] selected = Selection.gameObjects;
            if (_selecting != null && selected.Length == _selecting.Length && selected.All(_selecting.Contains)) return;
            _selecting = null;
            var objects = new HashSet<GameObject>(selected);
            List<T> found = _all.Where(item => item != null && objects.Contains(item.gameObject)).ToList();
            if (found.Count == 0 || found.SequenceEqual(Picked)) return;
            _picks.Set(found);
            PicksChanged();
            int index = _shown.IndexOf(found[0]);
            if (index >= 0) _list.ScrollToItem(index);
        }

        private void OnOptionsChanged() => _sync.SetValueWithoutNotify(ToolOptions.SyncSelection);

        // ── Where the list is ──

        // Puts the list on top of the Inspector or on its left, as ⋮ of the window says, and makes it as high or as wide as the user
        // dragged it. Nothing is built again, so the selection, the search and where the list and the Inspector are scrolled stay.
        private void Fit() => Fit(layout.width);

        // width: of the page. One that isn't known, or of a hidden page, keeps the last one.
        internal void Fit(float width)
        {
            if (width > 0f) _width = width;
            bool isLeft = ListRules.IsOnLeft(ListLayout.Place, _width);
            if (isLeft != _isLeft)
            {
                _isLeft = isLeft;
                EnableInClassList("yasp-listpage--left", isLeft);
            }
            ShowSize();
        }

        // Without a selection the list takes the whole page.
        private void ShowSize()
        {
            var none = new StyleLength(StyleKeyword.Null);
            _list.style.height = _hasPicked && !_isLeft ? EditorPrefs.GetFloat(kHeightKey, kStartHeight) : none;
            _side.style.width = _hasPicked && _isLeft ? ListRules.WidthOnLeft(EditorPrefs.GetFloat(kWidthKey, ListRules.StartWidth), _width, kLine) : none;
        }

        // ── The line between the list and the Inspector ──

        private void StartDrag(PointerDownEvent e)
        {
            if (e.button != 0) return;
            _dragStart = _isLeft ? e.position.x : e.position.y;
            _dragSize = _isLeft ? _side.resolvedStyle.width : _list.resolvedStyle.height;
            _split.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        private void Drag(PointerMoveEvent e)
        {
            if (!_split.HasPointerCapture(e.pointerId)) return;
            if (_isLeft) SetListWidth(_dragSize + e.position.x - _dragStart);
            else SetListHeight(_dragSize + e.position.y - _dragStart);
        }

        private void EndDrag(PointerUpEvent e)
        {
            if (!_split.HasPointerCapture(e.pointerId)) return;
            _split.ReleasePointer(e.pointerId);
            e.StopPropagation();
        }

        // Kept for all of the lists, in all projects. The Inspector keeps some room.
        internal void SetListHeight(float height)
        {
            float most = Mathf.Max(kLeast, layout.height - _list.layout.y - _split.layout.height - kLeast);
            height = Mathf.Clamp(height, kLeast, float.IsNaN(most) ? height : most);
            EditorPrefs.SetFloat(kHeightKey, height);
            _list.style.height = height;
        }

        // The same, for the list on the left. The Inspector keeps at least 300 px when the window has room for it.
        internal void SetListWidth(float width)
        {
            EditorPrefs.SetFloat(kWidthKey, ListRules.WidthOnLeft(width, _width, kLine));
            ShowSize();
        }

        // One row of the list. A row is used for one component after another as the list scrolls.
        private sealed class Row : VisualElement
        {
            private readonly ListPage<T> _page;
            private readonly Toggle _on;
            private readonly Label _name, _kind, _state, _path;
            private readonly YaspIcon _problem;
            private T _item;

            public Row(ListPage<T> page)
            {
                _page = page;
                AddToClassList("yasp-item");
                AddToClassList("yasp-listrow");
                _on = YaspUI.Check(null, false, isOn => _page.Switch(_item, isOn), UiText.SwitchTooltip);
                _name = YaspUI.Text(null, "yasp-listrow__name");
                _kind = YaspUI.Text(null, "yasp-listrow__kind");
                _state = YaspUI.Text(null, "yasp-listrow__state");
                _path = YaspUI.Text(null, "yasp-listrow__path");
                _problem = new YaspIcon(YaspIcon.Warning) { pickingMode = PickingMode.Position };
                _problem.AddToClassList("yasp-listrow__problem");
                Add(_on);
                Add(_name);
                Add(_kind);
                Add(_state);
                Add(_path);
                Add(_problem);
                Add(YaspUI.Button(null, UiText.Find, () => _page.Locate(_item), UiText.FindTooltip));
                RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button != 0 || _item == null || IsOnControl(e.target as VisualElement)) return;
                    // For the keys.
                    _page._list.Focus();
                    _page.Click(_item, e.actionKey, e.shiftKey);
                });
            }

            // They do something else than selecting the row.
            private bool IsOnControl(VisualElement target)
            {
                for (VisualElement e = target; e != null && e != this; e = e.parent)
                    if (e is Button || e is Toggle) return true;
                return false;
            }

            public void Show(T item)
            {
                _item = item != null ? item : null;
                bool isThere = _item != null;
                RowState state = isThere ? ListRules.StateOf(item) : RowState.On;
                _on.SetValueWithoutNotify(isThere && state != RowState.Off);
                _on.SetEnabled(isThere && ComponentSwitch.CanChange(item));
                EnableInClassList("yasp-listrow--off", state != RowState.On);
                _name.text = isThere ? item.name : string.Empty;
                string kind = isThere ? _page.KindOf(item) : null;
                _kind.text = kind ?? string.Empty;
                YaspUI.Show(_kind, !string.IsNullOrEmpty(kind));
                // Why it does nothing, although its box is ticked.
                string why = UiText.Name(state);
                _state.text = why ?? string.Empty;
                _state.tooltip = UiText.Tooltip(state);
                YaspUI.Show(_state, why != null);
                string path = isThere ? ListRules.PathOf(item.transform, _page.PathRoot) : string.Empty;
                _path.text = path;
                _path.tooltip = path;
                IReadOnlyList<string> problems = _page.ProblemsOf(_item);
                YaspUI.Show(_problem, problems != null);
                _problem.tooltip = ListRules.Describe(problems);
                EnableInClassList("yasp-listrow--on", isThere && _page._picks.Contains(item));
            }
        }
    }

    // Switches components on or off, as the box beside their name in the Inspector does: in one Undo step and with prefab overrides.
    internal static class ComponentSwitch
    {
        // Not what the Inspector shows gray, for example what is in a file that is locked.
        public static bool CanChange(Component component) => ((component.hideFlags | component.gameObject.hideFlags) & HideFlags.NotEditable) == 0;

        public static void Set(IEnumerable<Component> components, bool isOn)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (Component component in components)
            {
                if (component == null || !CanChange(component)) continue;
                using var serialized = new SerializedObject(component);
                serialized.FindProperty("m_Enabled").boolValue = isOn;
                serialized.ApplyModifiedProperties();
            }
            Undo.SetCurrentGroupName(isOn ? UiText.SwitchOn : UiText.SwitchOff);
            Undo.CollapseUndoOperations(group);
        }
    }

    // Where the lists put the list, set in ⋮ of the window. Kept for all of the lists, in all projects.
    [NoAutoStaticsCleanup]
    internal static class ListLayout
    {
        private const string kKey = "YanK.Yasp.ListLayout";

        // It was set to another one.
        public static event Action Changed;

        public static ListPlace Place
        {
            get
            {
                int place = EditorPrefs.GetInt(kKey, (int)ListPlace.Auto);
                return Enum.IsDefined(typeof(ListPlace), place) ? (ListPlace)place : ListPlace.Auto;
            }
            set
            {
                if (value == Place) return;
                EditorPrefs.SetInt(kKey, (int)value);
                Changed?.Invoke();
            }
        }

        // The items of ⋮, with a tick at the one that is set.
        public static List<MenuChoice> Choices() => new List<MenuChoice>
        {
            Choice(UiText.ListOnLeftWhenWide, ListPlace.Auto), Choice(UiText.ListOnTop, ListPlace.Top), Choice(UiText.ListOnLeft, ListPlace.Left),
        };

        private static MenuChoice Choice(string name, ListPlace place) => new MenuChoice(name, Place == place, () => Place = place);
    }

    // Where the lists look.
    internal static class ListScope
    {
        // Of the root object and below it, or in the open scenes, or in the prefab that is open, without one.
        public static void Find<T>(Transform rootObject, List<T> found) where T : Component
        {
            found.Clear();
            if (rootObject != null) rootObject.GetComponentsInChildren(true, found);
            else FindInScene(found);
            found.RemoveAll(IsHidden);
        }

        // Everything in the open scenes, or in the prefab that is open.
        public static void FindInScene<T>(List<T> found) where T : Component
        {
            found.Clear();
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
            {
                stage.prefabContentsRoot.GetComponentsInChildren(true, found);
            }
            else
            {
                var some = new List<T>();
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded) continue;
                    foreach (GameObject top in scene.GetRootGameObjects())
                    {
                        top.GetComponentsInChildren(true, some);
                        found.AddRange(some);
                    }
                }
            }
            found.RemoveAll(IsHidden);
        }

        // What a menu of the lists offers for these: everything of their characters and of the root object of the window. root: where the
        // paths of the menu begin.
        public static List<TOffered> Around<TOffered>(IEnumerable<Component> of, Transform rootObject, out Transform root) where TOffered : Component
        {
            var roots = new List<Transform>();
            if (rootObject != null) roots.Add(rootObject);
            foreach (Component component in of)
            {
                Transform around = component != null ? YaspManager.CharacterOf(component.transform) : null;
                if (around != null && !roots.Any(other => around.IsChildOf(other))) roots.Add(around);
            }
            root = roots.Count == 1 ? roots[0] : null;
            var offered = new List<TOffered>();
            var some = new List<TOffered>();
            foreach (Transform top in roots)
            {
                Find(top, some);
                foreach (TOffered item in some)
                    if (!offered.Contains(item)) offered.Add(item);
            }
            return offered;
        }

        private static bool IsHidden(Component component) => component == null || (component.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0;

        // The menu that a button of the lists opens.
        public static GenericMenu Menu(IEnumerable<MenuChoice> choices)
        {
            var menu = new GenericMenu { allowDuplicateNames = true };
            foreach (MenuChoice choice in choices)
            {
                if (choice.IsLine) menu.AddSeparator("");
                else if (choice.Do == null) menu.AddDisabledItem(YaspUI.Item(choice.Name), choice.IsOn);
                else menu.AddItem(YaspUI.Item(choice.Name), choice.IsOn, choice.Do.Invoke);
            }
            return menu;
        }
    }
}
