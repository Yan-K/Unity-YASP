using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // The frame of YASP Manager: the tabs, the root object, the notice and the foot. Built without being shown, except for the clicks
    // at the end, which need a screen. Only in Unity.
    public class YaspManagerTests : SceneFixture
    {
        private YaspManager _window;

        [SetUp]
        public void Build()
        {
            _window = ScriptableObject.CreateInstance<YaspManager>();
            _window.CreateGUI();
        }

        [TearDown]
        public void Close()
        {
            if (_window != null) Object.DestroyImmediate(_window);
        }

        [Test]
        public void TheTabsShowTheirPages()
        {
            CollectionAssert.AreEqual(new[] { "Chains", "Colliders", "Constraints", "Wind", "Body" }, _window.Pages.Select(page => page.Title));
            Assert.AreEqual(_window.Pages.Count, _window.Tabs.Count);
            for (int i = _window.Pages.Count - 1; i >= 0; i--)
            {
                _window.Tabs.Pick(i);
                Assert.AreSame(_window.Pages[i], _window.Current);
                for (int j = 0; j < _window.Pages.Count; j++)
                {
                    Assert.AreEqual(i == j, YaspUI.IsShown(_window.Pages[j]), $"page {j} with tab {i}");
                    Assert.AreEqual(i == j, YaspUI.IsOn(_window.Tabs.At(j)), $"tab {j} with tab {i}");
                }
            }
        }

        // One selector that USS doesn't have, and nothing of the file is there.
        [Test]
        public void TheStyleSheetsAreImportedWithoutProblems()
        {
            StyleSheet[] sheets = AssetDatabase.FindAssets("t:StyleSheet", new[] { "Packages/com.yank.yasp" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
            CollectionAssert.IsSubsetOf(new[] { "YaspUI", "ListPage" }, sheets.Select(sheet => sheet.name));
            CollectionAssert.IsEmpty(sheets.Where(sheet => sheet.importedWithErrors || sheet.importedWithWarnings).Select(sheet => sheet.name));
        }

        // The first row of the window says what it works on.
        [Test]
        public void TheFirstRowIsTheRootObject()
        {
            VisualElement row = _window.rootVisualElement.Q(className: "yasp-row");
            Assert.AreEqual("Root Object", row.Q<Label>().text);
            Assert.AreSame(RootObjectField(), row.Q<YaspField>());
            Assert.AreEqual(1, _window.rootVisualElement.Query<Label>().ToList().Count(label => label.text == "Root Object"));
            StringAssert.DoesNotContain("character", RootObjectField().tooltip);
        }

        // They are saved with the window, so they stay when the scripts are compiled, and the window is built with them.
        [Test]
        public void TheTabAndTheRootObjectStay()
        {
            Transform character = New("Character");
            _window.SetRootObject(character);
            _window.ShowPage<WindPage>();
            var saved = new SerializedObject(_window);
            string page = saved.FindProperty("_page").stringValue;
            Assert.AreSame(character, saved.FindProperty("_rootObject").objectReferenceValue);
            Object.DestroyImmediate(_window);

            _window = ScriptableObject.CreateInstance<YaspManager>();
            var loaded = new SerializedObject(_window);
            loaded.FindProperty("_page").stringValue = page;
            loaded.FindProperty("_rootObject").objectReferenceValue = character;
            loaded.ApplyModifiedPropertiesWithoutUndo();
            _window.CreateGUI();
            Assert.IsInstanceOf<WindPage>(_window.Current);
            Assert.AreSame(character, _window.RootObject);
            Assert.AreSame(character.gameObject, RootObjectField().value);
        }

        // That object and everything below it, not the character it belongs to.
        [Test]
        public void DroppingAnObjectMakesItTheRootObject()
        {
            Transform root = New("Character"), hair = New("Hair", root);
            _window.Drop(new Object[] { hair.gameObject, root.gameObject });
            Assert.AreSame(hair, _window.RootObject);
            Assert.AreSame(hair.gameObject, RootObjectField().value);

            // A component: its object.
            _window.Drop(new Object[] { root });
            Assert.AreSame(root, _window.RootObject);

            // Nothing that is in a scene: the root object stays.
            var mesh = new Mesh();
            try
            {
                Assert.IsNull(YaspManager.Dropped(new Object[] { mesh }));
                _window.Drop(new Object[] { mesh });
                Assert.AreSame(root, _window.RootObject);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        // Something dropped a little beside a field was meant for the field. It must not put another object into the window.
        [Test]
        public void TheInspectorAndTheFieldsOfBodyKeepWhatIsDroppedThere()
        {
            _window.SetRootObject(New("Character"));
            VisualElement frame = _window.rootVisualElement.Q(className: "yasp-takes-drops");
            bool Takes(VisualElement target) => YaspUI.TakesDropAt(frame, target);
            ChainsPage chains = _window.Page<ChainsPage>();
            BodyPage body = _window.Page<BodyPage>();
            foreach (VisualElement target in new VisualElement[] { frame, _window.Tabs, _window.Foot, _window.Notice, chains, chains.List, chains.Side, body })
                Assert.IsTrue(Takes(target), $"{target.GetType().Name} {string.Join(" ", target.GetClasses())}");
            foreach (VisualElement part in body.Query(className: "yasp-part").ToList()) Assert.IsTrue(Takes(part));

            foreach (VisualElement target in new VisualElement[] { chains.Below, chains.Below.contentContainer, chains.Actions, chains.PresetsButton, chains.Inspectors })
                Assert.IsFalse(Takes(target), $"{target.GetType().Name} {string.Join(" ", target.GetClasses())}");
            List<YaspField> fields = body.Query<YaspField>().ToList();
            Assert.AreEqual(1 + BodyParts.Count, fields.Count);
            foreach (YaspField field in fields)
            {
                Assert.IsFalse(Takes(field));
                Assert.IsFalse(Takes(field.parent), "The row of a field, with its name.");
            }
            Assert.IsFalse(Takes(RootObjectField()), "It takes objects itself.");
        }

        // × is only there while there is something to clear.
        [Test]
        public void ClearTakesTheRootObjectAway()
        {
            Assert.AreEqual(Visibility.Hidden, _window.ClearButton.style.visibility.value);
            _window.SetRootObject(New("Character"));
            Assert.AreEqual(Visibility.Visible, _window.ClearButton.style.visibility.value);
            _window.ClearRootObject();
            Assert.IsNull(_window.RootObject);
            Assert.IsNull(RootObjectField().value);
            Assert.AreEqual(Visibility.Hidden, _window.ClearButton.style.visibility.value);
        }

        [Test]
        public void ARootObjectThatIsDeletedIsGone()
        {
            Transform character = New("Character");
            _window.SetRootObject(character);
            Object.DestroyImmediate(character.gameObject);
            _window.Refresh();
            Assert.IsNull(_window.RootObject);
            Assert.IsTrue(RootObjectField().value == null);
            Assert.AreEqual(Visibility.Hidden, _window.ClearButton.style.visibility.value);
        }

        [Test]
        public void PlaceIsOnlyInTheFootOfBody()
        {
            Button place = _window.Page<BodyPage>().PlaceButton;
            _window.ShowPage<BodyPage>();
            // Without a root object there is nothing to place, and no foot.
            Assert.IsFalse(IsShown(place));
            Assert.IsFalse(IsShown(_window.Page<BodyPage>().Foot));
            Assert.IsFalse(IsShown(_window.Foot));

            _window.SetRootObject(New("Character"));
            Assert.IsTrue(IsShown(place));
            Assert.IsTrue(IsShown(_window.Foot));
            foreach (YaspPage page in _window.Pages.Where(page => !(page is BodyPage)))
            {
                _window.ShowPage(page);
                Assert.IsFalse(IsShown(place), page.Title);
            }
            _window.ShowPage<BodyPage>();
            Assert.IsTrue(IsShown(place));
        }

        // The preview is there only with a root object, and Body says that it needs one.
        [Test]
        public void ThePreviewNeedsARootObject()
        {
            VisualElement empty = _window.Page<BodyPage>().EmptyText;
            Transform character = New("Character");
            foreach (YaspPage page in _window.Pages)
            {
                _window.ShowPage(page);
                Assert.IsFalse(IsShown(_window.Preview), page.Title);
                Assert.AreEqual(page is BodyPage, IsShown(empty));
                _window.SetRootObject(character);
                Assert.IsTrue(IsShown(_window.Preview), page.Title);
                Assert.IsFalse(IsShown(empty));
                _window.ClearRootObject();
            }
            _window.SetRootObject(character);
            Object.DestroyImmediate(character.gameObject);
            _window.Refresh();
            Assert.IsFalse(IsShown(_window.Preview), "It was deleted.");
            Assert.IsTrue(IsShown(empty));
        }

        // What a page says is only shown with it; what something else says on every page.
        [Test]
        public void TheNoticeBelongsToItsPage()
        {
            YaspNotice notice = _window.Notice;
            // The pages say what they have to say whenever they read the scene, so the page is changed only in the notice at the end.
            YaspPage body = _window.Page<BodyPage>(), colliders = _window.Pages[1];
            _window.ShowPage(body);
            Assert.IsFalse(YaspUI.IsShown(notice));

            notice.Say(body, "3 problems", true, "Show");
            Assert.IsTrue(YaspUI.IsShown(notice));
            Assert.AreEqual("3 problems", notice.Text);
            Assert.IsTrue(notice.IsProblem);
            Assert.AreEqual("Show", notice.Action);
            Assert.IsTrue(_window.Notice.parent.ClassListContains("yasp-pages--notice"));
            _window.ShowPage(colliders);
            Assert.IsNull(notice.Text);
            Assert.IsFalse(_window.Notice.parent.ClassListContains("yasp-pages--notice"));

            notice.Say(this, "Everywhere");
            Assert.AreEqual("Everywhere", notice.Text);
            notice.Page = body;
            Assert.AreEqual("Everywhere", notice.Text);
            notice.Hush(this);
            Assert.AreEqual("3 problems", notice.Text);
        }

        // Closed, the same text doesn't come back, but another one does. The button closes it too.
        [Test]
        public void TheNoticeStaysClosed()
        {
            YaspNotice notice = _window.Notice;
            YaspPage page = _window.Current;
            int shown = 0;
            notice.Say(page, "3 problems", true, "Show", () => shown++);
            notice.Close();
            Assert.IsNull(notice.Text);
            notice.Say(page, "3 problems", true, "Show", () => shown++);
            Assert.IsNull(notice.Text);
            notice.Say(page, "4 problems", true, "Show", () => shown++);
            Assert.AreEqual("4 problems", notice.Text);
            notice.Click();
            Assert.AreEqual(1, shown);
            Assert.IsNull(notice.Text);
            notice.Say(page, "Good to know");
            Assert.IsFalse(notice.IsProblem);
            Assert.IsNull(notice.Action);
            notice.Say(page, null);
            Assert.IsNull(notice.Text);
        }

        // Real clicks on a tab and on × beside the root object.
        [UnityTest]
        public IEnumerator ClicksWork()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            Object.DestroyImmediate(_window);
            _window = EditorWindow.GetWindow<YaspManager>();
            _window.position = new Rect(60f, 60f, 400f, 500f);
            if (!_window.IsBuilt) _window.CreateGUI();
            _window.SetRootObject(New("Character"));
            _window.ShowPage(_window.Pages[0]);
            for (int i = 0; i < 10; i++) yield return null;

            Click(_window.Tabs.At(4));
            Assert.IsInstanceOf<BodyPage>(_window.Current);
            Click(_window.Tabs.At(1));
            Assert.IsInstanceOf<CollidersPage>(_window.Current);
            Click(_window.ClearButton);
            Assert.IsNull(_window.RootObject);
            _window.Close();
        }

        private ObjectField RootObjectField() => _window.rootVisualElement.Q<YaspField>();

        // Not hidden, and neither is anything it is in.
        private static bool IsShown(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (!YaspUI.IsShown(e)) return false;
            return true;
        }

        private static void Click(VisualElement target)
        {
            Vector2 place = target.worldBound.center;
            Send<PointerDownEvent>(target, EventType.MouseDown, place);
            Send<PointerUpEvent>(target, EventType.MouseUp, place);
        }

        private static void Send<T>(VisualElement target, EventType type, Vector2 place) where T : PointerEventBase<T>, new()
        {
            using T sent = PointerEventBase<T>.GetPooled(new Event { type = type, mousePosition = place, button = 0, clickCount = 1 });
            sent.target = target;
            target.SendEvent(sent);
        }
    }
}
