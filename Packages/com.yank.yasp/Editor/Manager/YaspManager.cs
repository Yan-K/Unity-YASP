using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // YASP Manager: the root object it works on, a tab for each kind of component, and the preview in the foot below all of them.
    // Every page shows what is in the scene and changes it directly, so closing the window loses nothing, and opening it again shows
    // what is there. An object dropped on it becomes the root object, except on the Inspector below a list and on the fields of Body,
    // where it is meant for a field. ⋮ of the window sets where the lists are.
    internal sealed class YaspManager : EditorWindow, IHasCustomMenu
    {
        // Reading meshes takes long, so changes in the scene are shown when the user stops making them.
        private const long kDelayMilliseconds = 300;

        [SerializeField] private Transform _rootObject;
        // The name of the class of the shown page, so that it stays the same when pages are added.
        [SerializeField] private string _page;

        private YaspPage[] _pages;
        private YaspPage _current;
        private YaspTabs _tabs;
        private YaspField _rootField;
        private Button _clear;
        private VisualElement _pagesBox, _foot;
        private PreviewFoot _preview;
        private YaspNotice _notice;
        private IVisualElementScheduledItem _soon;
        private bool _isShown;

        [MenuItem("Tools/" + UiText.Package + "/" + UiText.YaspManager, priority = 0)]
        private static void OpenFromMenu() => Open(CharacterOf(Selection.activeTransform));

        // Body Setup opens the window on the Body tab.
        [MenuItem("Tools/" + UiText.Package + "/" + UiText.BodySetup, priority = 1)]
        private static void OpenBodyFromMenu() => Open<BodyPage>(CharacterOf(Selection.activeTransform));

        // RootObject: null keeps the one that it has. Shows the page that was shown last.
        public static YaspManager Open(Transform rootObject = null)
        {
            var window = GetWindow<YaspManager>();
            if (rootObject != null) window.SetRootObject(rootObject);
            return window;
        }

        // Opens it with the page of type T.
        public static YaspManager Open<T>(Transform rootObject = null) where T : YaspPage
        {
            YaspManager window = Open(rootObject);
            window.ShowPage<T>();
            return window;
        }

        // The closest object above with an Animator, otherwise the whole prefab or the top of the hierarchy.
        internal static Transform CharacterOf(Transform selected)
        {
            if (selected == null) return null;
            for (Transform t = selected; t != null; t = t.parent)
                if (t.TryGetComponent(out Animator _)) return t;
            GameObject prefab = PrefabUtility.GetOutermostPrefabInstanceRoot(selected.gameObject);
            return prefab != null ? prefab.transform : selected.root;
        }

        // What every page works on: this object and everything below it. Null when there is none, also after it was deleted.
        internal Transform RootObject => _rootObject != null ? _rootObject : null;

        internal YaspNotice Notice => _notice;

        // Null until the window is built.
        internal YaspPage Current => _current;

        internal IReadOnlyList<YaspPage> Pages => _pages;

        internal T Page<T>() where T : YaspPage => _pages?.OfType<T>().FirstOrDefault();

        internal PreviewFoot Preview => _preview;

        internal YaspTabs Tabs => _tabs;

        // × beside the root object, while there is one.
        internal Button ClearButton => _clear;

        internal VisualElement Foot => _foot;

        internal bool IsBuilt => _pages != null;

        private void OnEnable()
        {
            titleContent = new GUIContent(UiText.YaspManager);
            minSize = new Vector2(340f, 360f);
            Undo.undoRedoPerformed += RefreshSoon;
            EditorApplication.hierarchyChanged += RefreshSoon;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            SceneView.duringSceneGui += OnSceneGUI;
            // Switched off and on again without being built anew: the page that was shown is shown again.
            if (IsBuilt && _current == null) ShowSavedPage();
        }

        // Also before the scripts are compiled.
        private void OnDisable()
        {
            Undo.undoRedoPerformed -= RefreshSoon;
            EditorApplication.hierarchyChanged -= RefreshSoon;
            ObjectChangeEvents.changesPublished -= OnChangesPublished;
            SceneView.duringSceneGui -= OnSceneGUI;
            _current?.Leave();
            _current = null;
            _preview?.Close();
            SceneView.RepaintAll();
        }

        // Unity calls it once the window is there. The tests call it themselves when Unity hasn't yet.
        internal void CreateGUI()
        {
            if (IsBuilt) return;
            VisualElement root = rootVisualElement;
            root.Clear();
            var frame = new VisualElement();
            YaspUI.Style(frame);
            root.Add(frame);
            frame.Add(YaspUI.Box("yasp-header", YaspUI.Text(UiText.YaspManager, "yasp-header__text")));

            _rootField = new YaspField(typeof(GameObject), true, UiText.None, picked => SetRootObject(picked is GameObject obj ? obj.transform : null))
            {
                tooltip = UiText.RootObjectTooltip
            };
            _clear = YaspUI.Flat(YaspIcon.Close, ClearRootObject, UiText.Clear);
            VisualElement row = YaspUI.Row(UiText.RootObject, _rootField, _clear);
            row.AddToClassList("yasp-grow");
            frame.Add(YaspUI.Head(YaspUI.Line(row)));

            // Before the pages, which can say something as they are made.
            _notice = new YaspNotice();
            _pages = new YaspPage[] { new ChainsPage(this), new CollidersPage(this), new ConstraintsPage(this), new WindPage(this), new BodyPage(this) };
            _tabs = new YaspTabs(_pages.Select(page => page.Title).ToArray());
            _tabs.Picked += index => ShowPage(_pages[index]);
            frame.Add(_tabs);
            _pagesBox = YaspUI.Box("yasp-pages", _pages);
            _pagesBox.Add(_notice);
            foreach (YaspPage page in _pages) _notice.AddPage(page);
            _notice.Changed += isShown => _pagesBox.EnableInClassList("yasp-pages--notice", isShown);
            frame.Add(_pagesBox);

            // The preview above the line of the page, so that the main action of the page is in the corner.
            _preview = new PreviewFoot(this);
            _foot = YaspUI.Box("yasp-foot", _preview);
            foreach (YaspPage page in _pages) _foot.Add(page.Foot);
            frame.Add(_foot);

            YaspUI.OnDrop(frame, () => Dropped(DragAndDrop.objectReferences) != null, () => Drop(DragAndDrop.objectReferences));
            frame.RegisterCallback<AttachToPanelEvent>(_ => SetShown(true));
            frame.RegisterCallback<DetachFromPanelEvent>(_ => SetShown(false));
            _isShown = frame.panel != null;

            ShowRootObject();
            ShowSavedPage();
        }

        private void ShowSavedPage() => ShowPage(_pages.FirstOrDefault(page => page.GetType().Name == _page) ?? _pages[0]);

        private void SetShown(bool isShown)
        {
            _isShown = isShown;
            SceneView.RepaintAll();
        }

        internal void SetRootObject(Transform rootObject)
        {
            _rootObject = rootObject;
            if (!IsBuilt) return;
            ShowRootObject();
            foreach (YaspPage page in _pages) page.RootObjectChanged();
            _preview.RootObjectChanged();
            RefreshFoot();
            _current?.Refresh();
            SceneView.RepaintAll();
        }

        // Without one there is nothing to clear, but the field stays as wide.
        private void ShowRootObject()
        {
            _rootField.SetValueWithoutNotify(RootObject != null ? RootObject.gameObject : null);
            YaspUI.Keep(_clear, RootObject != null);
        }

        // What × beside the root object does.
        internal void ClearRootObject() => SetRootObject(null);

        // The object that dropping these makes the root object: the first object or component. Null when there is none.
        internal static Transform Dropped(IEnumerable<Object> objects)
        {
            foreach (Object dropped in objects ?? Enumerable.Empty<Object>())
            {
                if (dropped is GameObject obj) return obj.transform;
                if (dropped is Component component && component != null) return component.transform;
            }
            return null;
        }

        // What dropping objects on the window does.
        internal void Drop(IEnumerable<Object> objects)
        {
            Transform dropped = Dropped(objects);
            if (dropped != null) SetRootObject(dropped);
        }

        internal void ShowPage<T>() where T : YaspPage
        {
            _page = typeof(T).Name;
            if (IsBuilt) ShowPage(Page<T>());
        }

        internal void ShowPage(YaspPage page)
        {
            if (page == null || !IsBuilt) return;
            if (page != _current)
            {
                _current?.Leave();
                _current = page;
                _page = page.GetType().Name;
                for (int i = 0; i < _pages.Length; i++) YaspUI.Show(_pages[i], _pages[i] == page);
                _tabs.Set(System.Array.IndexOf(_pages, page));
                _notice.Page = page;
                page.Enter();
            }
            RefreshFoot();
            page.Refresh();
            SceneView.RepaintAll();
        }

        // Shows the line of the shown page, and the preview when there is a root object. The foot only when one of them is there.
        internal void RefreshFoot()
        {
            if (!IsBuilt) return;
            bool hasAny = RootObject != null;
            YaspUI.Show(_preview, hasAny);
            foreach (YaspPage page in _pages)
            {
                bool isShown = page == _current && page.IsFootShown && page.Foot.childCount > 0;
                YaspUI.Show(page.Foot, isShown);
                hasAny |= isShown;
            }
            YaspUI.Show(_foot, hasAny);
        }

        private void OnChangesPublished(ref ObjectChangeEventStream stream) => RefreshSoon();

        private void RefreshSoon()
        {
            if (!IsBuilt) return;
            _soon ??= rootVisualElement.schedule.Execute(Refresh);
            _soon.ExecuteLater(kDelayMilliseconds);
        }

        // Reads the scene again and shows what is there now.
        internal void Refresh()
        {
            if (!IsBuilt) return;
            // Deleted: the field and the pages show that there is none.
            if (_rootObject == null && !ReferenceEquals(_rootObject, null)) SetRootObject(null);
            else _current?.Refresh();
            _preview.Refresh();
        }

        private void OnSceneGUI(SceneView view)
        {
            if (_isShown && _current != null) _current.OnSceneGUI(view);
        }

        // Unity puts these at the top of ⋮ of the window, above its own items.
        public void AddItemsToMenu(GenericMenu menu)
        {
            foreach (MenuChoice choice in ListLayout.Choices()) menu.AddItem(YaspUI.Item(choice.Name), choice.IsOn, choice.Do.Invoke);
        }
    }
}
