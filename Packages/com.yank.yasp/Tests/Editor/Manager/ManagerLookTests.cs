using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // Opens the tabs of YASP Manager, checks that nothing is cut off, overlaps or sticks out, and saves pictures of them and of
    // the Scene view to TestResults, next to the data set. Needs a screen, so it is skipped in batch mode.
    public class ManagerLookTests : BodyFixture
    {
        private static readonly string[] kCases = { "Empty", "New", "Placed and adjusted", "Missing bones", "No mesh" };

        // Where the lists keep their height, their width and where the list is, for all projects.
        private const string kListHeight = "YanK.Yasp.ListHeight", kListWidth = "YanK.Yasp.ListWidth", kListLayout = "YanK.Yasp.ListLayout";
        // Room for the list and some of the Inspector below it.
        private const float kListWindowHeight = 900f;

        private YaspManager _window;
        private SceneView _scene;
        private Object[] _selection;
        private bool _syncSelection, _showHints;
        private float? _listHeight, _listWidth;
        private int? _listLayout;

        [SetUp]
        public void Remember()
        {
            _selection = Selection.objects;
            _syncSelection = ToolOptions.SyncSelection;
            _showHints = UserOptions.ShowSetupHints;
            UserOptions.ShowSetupHints = true;
            _listHeight = EditorPrefs.HasKey(kListHeight) ? EditorPrefs.GetFloat(kListHeight) : (float?)null;
            _listWidth = EditorPrefs.HasKey(kListWidth) ? EditorPrefs.GetFloat(kListWidth) : (float?)null;
            _listLayout = EditorPrefs.HasKey(kListLayout) ? EditorPrefs.GetInt(kListLayout) : (int?)null;
            // As the lists start in a project where nobody has changed them yet.
            EditorPrefs.DeleteKey(kListHeight);
            EditorPrefs.DeleteKey(kListWidth);
            EditorPrefs.DeleteKey(kListLayout);
        }

        [TearDown]
        public void Close()
        {
            if (_window != null) _window.Close();
            if (_scene != null) _scene.Close();
            Undo.ClearAll();
            ToolOptions.SyncSelection = _syncSelection;
            UserOptions.ShowSetupHints = _showHints;
            if (_listHeight.HasValue) EditorPrefs.SetFloat(kListHeight, _listHeight.Value);
            else EditorPrefs.DeleteKey(kListHeight);
            if (_listWidth.HasValue) EditorPrefs.SetFloat(kListWidth, _listWidth.Value);
            else EditorPrefs.DeleteKey(kListWidth);
            if (_listLayout.HasValue) EditorPrefs.SetInt(kListLayout, _listLayout.Value);
            else EditorPrefs.DeleteKey(kListLayout);
            Selection.objects = _selection;
        }

        [UnityTest]
        public IEnumerator Looks([ValueSource(nameof(kCases))] string name, [Values(340, 450)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            Transform root = Create(name);
            OpenWindow(width);
            _window.ShowPage<BodyPage>();
            _window.SetRootObject(root);
            BodyPage body = _window.Page<BodyPage>();
            if (name == "Placed and adjusted")
            {
                BodySetupActions.Apply(body.Rows);
                body.Refresh();
                YaspCollider head = body.Rows[(int)BodyPart.Head].Collider;
                head.Radius *= 1.5f;
                BodySetupMemory.instance.For(root).Wanted[(int)BodyPart.Chest] = Choice.Off;
                body.Refresh();
                Assert.AreEqual(PartState.Adjusted, body.Rows[(int)BodyPart.Head].State);
            }
            yield return Settle();
            SavePicture(_window, $"{name} {width}.png");
            Assert.IsEmpty(string.Join("\n", Problems(_window.rootVisualElement)));
        }

        // The tabs that list components, with some of each kind, one of them switched off, and some of them selected: two chains, the
        // collider that nothing uses, which has ⚠, two kinds of constraints and a wind. The part below the list scrolls, so there is a
        // picture of each part of it. In the light theme of the editor, the pictures end in "light".
        [UnityTest]
        public IEnumerator ListTabsLook([Values(0, 1, 2, 3)] int tab, [Values(340, 450)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            ToolOptions.SyncSelection = true;
            Transform root = CreateWithLists(out List<Component> picked);
            OpenWindow(width, kListWindowHeight);
            _window.SetRootObject(root);
            YaspPage page = _window.Pages[tab];
            _window.ShowPage(page);
            ScrollView below = Pick(page, picked);
            yield return Settle();
            Assert.IsFalse(page.ClassListContains("yasp-listpage--left"));

            float seen = below.contentViewport.layout.height, all = below.contentContainer.layout.height;
            Assert.Greater(seen, 0f, "There is no room below the list.");
            for (int part = 0; part == 0 || part * seen < all; part++)
            {
                below.scrollOffset = new Vector2(0f, part * seen);
                _window.Repaint();
                for (int i = 0; i < 5; i++) yield return null;
                SavePicture(_window, $"Tab {page.Title} {width}{Theme} {part + 1}.png");
            }
            Assert.IsEmpty(string.Join("\n", Problems(_window.rootVisualElement)));
        }

        // In a wide window the list is on the left of the Inspector: Chains, with two chains selected. In the light theme of the
        // editor, the picture ends in "light".
        [UnityTest]
        public IEnumerator AWideWindowHasTheListOnTheLeft()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            ToolOptions.SyncSelection = true;
            Transform root = CreateWithLists(out List<Component> picked);
            OpenWindow(800);
            _window.SetRootObject(root);
            ChainsPage page = _window.Page<ChainsPage>();
            _window.ShowPage(page);
            ScrollView below = Pick(page, picked);
            yield return Settle();
            Assert.IsTrue(page.IsListOnLeft);
            Assert.AreEqual(ListRules.StartWidth, page.Side.layout.width, 1f);
            Assert.GreaterOrEqual(below.layout.width, ListRules.InspectorLeast);
            SavePicture(_window, $"Tab Chains 800{Theme}.png");
            Assert.IsEmpty(string.Join("\n", Problems(_window.rootVisualElement)));
        }

        // Two chains with a problem each are selected: the line at the bottom has the first one with its button, and opens to show both.
        // It covers half of the page at most, and nothing moves when it comes, opens or goes, also when the Inspector is scrolled to its
        // end.
        [UnityTest]
        public IEnumerator SelectedProblemsLook([Values(340, 800)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            Transform root = CreateWithLists(out _);
            OpenWindow(width);
            _window.SetRootObject(root);
            ChainsPage page = _window.Page<ChainsPage>();
            _window.ShowPage(page);
            YaspNotice notice = _window.Notice;
            ScrollView below = PickRows(page, page.All.Where(chain => page.ProblemsOf(chain) != null).Cast<Component>().ToList());
            Assert.AreEqual(UiText.NothingToMoveShort, notice.Text);
            Assert.AreEqual(UiText.SetTipOffset, notice.Action);
            Assert.AreEqual(2, notice.Hints.Count);
            yield return Settle();
            SavePicture(_window, $"Problem {width}{Theme}.png");
            Assert.IsEmpty(string.Join("\n", Problems(_window.rootVisualElement)));
            VisualElement line = notice.Q(className: "yasp-notice__line"), box = notice.Q(className: "yasp-notice__box");
            Assert.AreEqual(30f, box.layout.height, 1f);

            below.scrollOffset = new Vector2(0f, 10000f);
            yield return Settle();
            Rect fields = below.contentContainer.worldBound, first = line.worldBound;
            notice.IsOpen = true;
            yield return Settle();
            SavePicture(_window, $"Problem {width} open{Theme}.png");
            Assert.IsEmpty(string.Join("\n", Problems(_window.rootVisualElement)));
            Assert.Greater(box.layout.height, 60f);
            Assert.LessOrEqual(box.layout.height, page.layout.height / 2f + 1f);
            AssertStays(first, line);
            AssertStays(fields, below.contentContainer);

            // The count is behind it, and nothing behind that.
            notice.Close();
            Assert.AreEqual(UiText.Problems(2), notice.Text);
            yield return Settle();
            AssertStays(fields, below.contentContainer);
            notice.Close();
            Assert.IsNull(notice.Text);
            yield return Settle();
            AssertStays(fields, below.contentContainer);
        }

        // Another tool has paused the preview: the line at the bottom of the tab says so as long as it lasts, also when the user starts the
        // preview all the same. A long name is cut off with "…", and the mouse on it shows all of it.
        [UnityTest]
        public IEnumerator PausedLooks([Values("Paused", "Paused running", "Paused long name")] string name, [Values(340, 450)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            bool runs = name == "Paused running";
            string tool = name == "Paused long name" ? "Animation and Pose Tool for Characters" : "Pose Tool";
            Transform root = CreateWithLists(out _);
            OpenWindow(width);
            _window.SetRootObject(root);
            _window.ShowPage<ConstraintsPage>();
            PreviewFoot foot = _window.Preview;
            YaspNotice notice = _window.Notice;
            yield return Settle();
            Rect place = foot.worldBound;
            string before = notice.Text;
            using (YaspPreview.Pause(tool))
            {
                if (runs) foot.SwitchPreview();
                yield return Settle();
                Assert.AreEqual(UiText.PreviewPausedBy(tool), notice.Text);
                Assert.AreEqual(notice.Text, notice.Q(className: "yasp-notice__say").tooltip);
                Assert.IsTrue(IsShown(notice.Q(className: "yasp-notice__say").Q<YaspIcon>()));
                Assert.AreEqual(runs, YaspPreview.IsRunning);
                Assert.AreEqual(runs, YaspUI.IsOn(foot.PreviewButton));
                AssertStays(place, foot);
                SavePicture(_window, $"{name} {width}{Theme}.png");
                Assert.IsEmpty(string.Join("\n", Problems(_window.rootVisualElement)));
            }
            yield return Settle();
            Assert.AreEqual(before, notice.Text);
            AssertStays(place, foot);
        }

        private static void AssertStays(Rect before, VisualElement element)
        {
            Rect now = element.worldBound;
            Assert.IsTrue(Vector2.Distance(before.min, now.min) < 0.5f && Vector2.Distance(before.max, now.max) < 0.5f, $"It was at {before} and is at {now}.");
        }

        // After Place, with chains that don't have the new colliders yet.
        [UnityTest]
        public IEnumerator UnusedCollidersOfBodyLook([Values(340, 800)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            BuildCharacter();
            AddMesh();
            AddStrand("Hair", Bone("Head"), 3);
            OpenWindow(width);
            _window.SetRootObject(_root);
            _window.ShowPage<BodyPage>();
            BodyPage body = _window.Page<BodyPage>();
            BodySetupActions.Apply(body.Rows);
            body.Refresh();
            yield return Settle();
            Assert.AreEqual(UiText.UnusedColliders(7), _window.Notice.Text);
            SavePicture(_window, $"Unused colliders {width}{Theme}.png");
            Assert.IsEmpty(string.Join("\n", Problems(_window.rootVisualElement)));
            var text = _window.Notice.Q<Label>(className: "yasp-notice__text");
            float needed = text.MeasureTextSize(text.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
            Assert.LessOrEqual(needed, text.contentRect.width + 1f, "It is cut off.");
        }

        // The gray text of selected rows, on their blue, in the theme of the editor. Rows that do nothing now stay fainter.
        [UnityTest]
        public IEnumerator TheGrayOfSelectedRowsCanBeRead()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            CreateWithLists(out _);
            OpenWindow(450);
            _window.SetRootObject(_root);
            ConstraintsPage page = _window.Page<ConstraintsPage>();
            _window.ShowPage(page);
            PickRows(page, page.All.Cast<Component>().ToList());
            yield return Settle();
            SavePicture(_window, $"Selected rows 450{Theme}.png");

            List<VisualElement> rows = page.Query<VisualElement>(className: "yasp-listrow--on").ToList().Where(IsShown).ToList();
            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual(1, rows.Count(row => row.ClassListContains("yasp-listrow--off")));
            foreach (string part in new[] { "yasp-listrow__path", "yasp-listrow__kind" })
            {
                float least = rows.Where(row => !row.ClassListContains("yasp-listrow--off")).Min(row => ContrastOf(row.Q<Label>(className: part)));
                float faint = ContrastOf(rows.First(row => row.ClassListContains("yasp-listrow--off")).Q<Label>(className: part));
                Assert.GreaterOrEqual(least, 4.5f, part);
                Assert.Less(faint, least * 0.7f, part);
            }
        }

        // Between a text and what is behind it, as in WCAG.
        private static float ContrastOf(Label text)
        {
            Color behind = BehindIn(text);
            Color color = text.resolvedStyle.color;
            float front = Brightness(Color.Lerp(behind, color, color.a * text.resolvedStyle.opacity)), back = Brightness(behind);
            return (Mathf.Max(front, back) + 0.05f) / (Mathf.Min(front, back) + 0.05f);
        }

        // The background of a window of Unity, and over it those of all that the element is in.
        private static Color BehindIn(VisualElement element)
        {
            if (element == null) return EditorGUIUtility.isProSkin ? new Color32(56, 56, 56, 255) : new Color32(200, 200, 200, 255);
            Color own = element.resolvedStyle.backgroundColor;
            return Color.Lerp(BehindIn(element.hierarchy.parent), new Color(own.r, own.g, own.b), own.a);
        }

        private static float Brightness(Color color) =>
            0.2126f * Mathf.GammaToLinearSpace(color.r) + 0.7152f * Mathf.GammaToLinearSpace(color.g) + 0.0722f * Mathf.GammaToLinearSpace(color.b);

        // Everything in the scene is listed, there is no preview in the foot, and no × beside the root object, whose field stays as it is.
        // Body is in Looks, as Empty.
        [UnityTest]
        public IEnumerator ListsWithoutARootObjectLook([Values(0, 1, 2, 3)] int tab)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            Transform root = CreateWithLists(out _);
            OpenWindow(340);
            _window.SetRootObject(root);
            _window.ShowPage(_window.Pages[tab]);
            yield return Settle();
            var field = _window.rootVisualElement.Q<YaspField>();
            Rect place = field.worldBound;
            Assert.IsTrue(IsShown(_window.ClearButton));

            _window.SetRootObject(null);
            yield return Settle();
            Assert.IsFalse(IsShown(_window.ClearButton));
            AssertStays(place, field);
            Assert.IsFalse(YaspUI.IsShown(_window.Preview));
            SavePicture(_window, $"No root object {_window.Pages[tab].Title} 340{Theme}.png");
            Assert.IsEmpty(string.Join("\n", Problems(_window.rootVisualElement)));
        }

        // At the end of the names of pictures.
        private static string Theme => EditorGUIUtility.isProSkin ? "" : " light";

        private void OpenWindow(int width, float height = 640f)
        {
            _window = EditorWindow.GetWindow<YaspManager>();
            _window.position = new Rect(60f, 60f, width, height);
            if (!_window.IsBuilt) _window.CreateGUI();
        }

        // The character with six chains, four colliders, three constraints and two winds in the scene. Two chains have a problem, and of
        // each kind but the colliders something is off: a chain, the object of another one, Active of a constraint and a wind. Picked:
        // what the tabs select.
        private Transform CreateWithLists(out List<Component> picked)
        {
            BuildCharacter();
            AddMesh();
            Transform head = Bone("Head"), hips = Bone("Hips");
            YaspCollider headBall = AddCollider(head, ColliderShape.Sphere, 0.1f);
            YaspCollider hipsBall = AddCollider(hips, ColliderShape.Sphere, 0.12f);
            AddCollider(Bone("Chest"), ColliderShape.Capsule, 0.1f).IsGlobal = true;
            // Not global, and no chain has it: the one with a problem.
            YaspCollider hand = AddCollider(Bone("Left Hand"), ColliderShape.Sphere, 0.04f);
            YaspChain left = AddStrand("Hair L", head, 3, headBall), right = AddStrand("Hair R", head, 3, headBall);
            AddStrand("Hair Back", head, 4, headBall).enabled = false;
            AddStrand("Tail", hips, 5, hipsBall).gameObject.SetActive(false);
            // No bone that can move, and no radius for its collider.
            AddStrand("Earring", head, 1);
            AddStrand("Fringe", head, 2, headBall).Radius = 0f;

            YaspParentConstraint hat = AddConstraint<YaspParentConstraint>(New("Hat", _root), head);
            YaspAimConstraint eye = AddConstraint<YaspAimConstraint>(New("Eye L", head), New("Look Target", _root));
            AddConstraint<YaspRotationConstraint>(Bone("Ribbon"), Bone("Neck")).Active = false;

            New("Wind").gameObject.AddComponent<YaspWind>().enabled = false;
            YaspWind breeze = New("Breeze").gameObject.AddComponent<YaspWind>();
            picked = new List<Component> { left, right, hand, hat, eye, breeze };
            return _root;
        }

        private static YaspCollider AddCollider(Transform bone, ColliderShape shape, float radius)
        {
            var collider = bone.gameObject.AddComponent<YaspCollider>();
            collider.Shape = shape;
            collider.Radius = radius;
            return collider;
        }

        private YaspChain AddStrand(string name, Transform parent, int bones, params YaspCollider[] colliders)
        {
            Transform[] line = NewLine(parent, Enumerable.Range(1, bones).Select(i => i == 1 ? name : $"{name} {i}").ToArray());
            foreach (Transform bone in line) bone.localPosition = new Vector3(0f, -0.08f, -0.03f);
            var chain = line[0].gameObject.AddComponent<YaspChain>();
            chain.Radius = 0.02f;
            chain.Colliders = colliders;
            return chain;
        }

        private static T AddConstraint<T>(Transform subject, Transform source) where T : YaspConstraint
        {
            var constraint = subject.gameObject.AddComponent<T>();
            constraint.Sources.Add(new ConstraintSource(source));
            return constraint;
        }

        // Clicks the rows of these, the first one alone and the others with Ctrl. Returns what scrolls below the list.
        private static ScrollView Pick(YaspPage page, List<Component> picked)
        {
            switch (page)
            {
                case ChainsPage chains: return PickRows(chains, picked);
                case CollidersPage colliders: return PickRows(colliders, picked);
                case ConstraintsPage constraints: return PickRows(constraints, picked);
                case WindPage winds: return PickRows(winds, picked);
                default: throw new System.ArgumentException($"{page.Title} has no list.");
            }
        }

        private static ScrollView PickRows<T>(ListPage<T> page, List<Component> picked) where T : Component
        {
            List<T> mine = picked.OfType<T>().ToList();
            for (int i = 0; i < mine.Count; i++) page.Click(mine[i], toggle: i > 0);
            CollectionAssert.AreEquivalent(mine, page.Picked);
            return page.Inspectors.GetFirstAncestorOfType<ScrollView>();
        }

        private IEnumerator Settle()
        {
            for (int i = 0; i < 20; i++) yield return null;
            _window.Repaint();
            for (int i = 0; i < 5; i++) yield return null;
        }

        // The shapes that Place would add, in front of the character.
        [UnityTest]
        public IEnumerator ShowsTheShapesInTheSceneView()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            Transform root = Create("New");
            _scene = EditorWindow.CreateWindow<SceneView>();
            _scene.position = new Rect(60f, 60f, 700f, 800f);
            _scene.in2DMode = false;
            _scene.drawGizmos = true;
            _scene.LookAt(new Vector3(0f, 0.9f, 0f), Quaternion.Euler(10f, 200f, 0f), 2.2f, false, true);
            _window = YaspManager.Open<BodyPage>(root);
            BodySetupOptions.ShowShapes = true;
            for (int i = 0; i < 20; i++)
            {
                _scene.Repaint();
                yield return null;
            }
            SavePicture(_scene, "Scene view.png");
        }

        private Transform Create(string name)
        {
            switch (name)
            {
                case "Empty": return null;
                case "Missing bones":
                    BuildCharacter();
                    foreach (string bone in new[] { "Left Forearm", "Right Forearm" }) Bone(bone).name = "Bone " + bone.Length;
                    AddMesh();
                    return _root;
                case "No mesh":
                    BuildCharacter();
                    return _root;
                default:
                    BuildCharacter();
                    AddMesh();
                    return _root;
            }
        }

        private void AddMesh()
        {
            SkinSample skin = Skin();
            var mesh = Track(new Mesh { name = "Body" });
            mesh.vertices = skin.Vertices;
            mesh.SetIndices(Enumerable.Range(0, skin.Vertices.Length).ToArray(), MeshTopology.Points, 0);
            mesh.boneWeights = Enumerable.Range(0, skin.Vertices.Length)
                .Select(v => new BoneWeight { boneIndex0 = skin.Influences[skin.FirstInfluence[v]].Bone, weight0 = 1f }).ToArray();
            mesh.bindposes = skin.BindPoses.Select(pose => (Matrix4x4)pose).ToArray();
            var renderer = New("Body", _root).gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = skin.Bones;
        }

        private static List<string> Problems(VisualElement root)
        {
            var problems = new List<string>();
            float left = root.worldBound.xMin, right = root.worldBound.xMax;
            foreach (VisualElement element in root.Query<VisualElement>().ToList().Where(IsShown))
            {
                string name = element is TextElement text && !string.IsNullOrEmpty(text.text) ? $"'{text.text}'" : element.GetType().Name;
                if (element is Button || element is Toggle || element.ClassListContains(BaseField<int>.ussClassName) ||
                    element.ClassListContains(Toggle.checkmarkUssClassName))
                {
                    // Toolbar toggles of Unity, like the curve switches of the Inspector, look pressed instead of having a checkmark.
                    bool hasNoCheckmark = element.ClassListContains(Toggle.checkmarkUssClassName) &&
                        element.GetFirstAncestorOfType<UnityEditor.UIElements.ToolbarToggle>() != null;
                    if ((element.layout.width < 1f || element.layout.height < 1f) && !hasNoCheckmark) problems.Add($"{name} has no size");
                    if (element.worldBound.xMax > right + 1f) problems.Add($"{name} sticks out by {element.worldBound.xMax - right}");
                    // The arrow of a foldout is at its left.
                    if (element.worldBound.xMin < left - 1f) problems.Add($"{name} sticks out on the left by {left - element.worldBound.xMin}");
                }
                // Names of parts may be shortened in a narrow window, other words not. The buttons of the window have their text in a
                // label of their own.
                if (element is Button button)
                {
                    TextElement shown = button.Q<Label>(className: "yasp-button__text") ?? (TextElement)button;
                    string written = YaspUI.TextOf(button);
                    float needed = shown.MeasureTextSize(written, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                    if (needed > shown.contentRect.width + 1f) problems.Add($"'{written}' is cut off: {shown.contentRect.width} of {needed}");
                }
                // A name in front of a slider, which would go over it.
                if (element is Label word && word.ClassListContains("yasp-text") && !word.text.Contains(" "))
                {
                    float needed = word.MeasureTextSize(word.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                    if (needed > word.contentRect.width + 1f && word.resolvedStyle.textOverflow != TextOverflow.Ellipsis)
                        problems.Add($"{name} needs more room: {word.contentRect.width} of {needed}");
                }
                // Why there can't be a preview.
                if (element is Label reason && reason.ClassListContains("yasp-foot__obstacle"))
                {
                    float needed = reason.MeasureTextSize(reason.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                    if (needed > reason.contentRect.width + 1f) problems.Add($"{name} is cut off: {reason.contentRect.width} of {needed}");
                }
                // Then they end in "…" within their toggle.
                if (element is Label label && label.ClassListContains(Toggle.textUssClassName))
                {
                    Toggle owner = label.GetFirstAncestorOfType<Toggle>();
                    if (owner != null && label.worldBound.xMax > owner.worldBound.xMax + 1f)
                        problems.Add($"{name} goes past its toggle by {label.worldBound.xMax - owner.worldBound.xMax}");
                    float needed = label.MeasureTextSize(label.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                    if (needed > label.contentRect.width + 1f && label.resolvedStyle.textOverflow != TextOverflow.Ellipsis)
                        problems.Add($"{name} is cut off without \"…\": {label.contentRect.width} of {needed}");
                }
                // Sliders put the handle on the line, as in the Inspector.
                if (element.resolvedStyle.flexDirection != FlexDirection.Column || element.ClassListContains(BaseSlider<float>.dragContainerUssClassName)) continue;
                VisualElement above = null;
                foreach (VisualElement child in element.Children().Where(IsShown))
                {
                    if (child.resolvedStyle.position == Position.Absolute) continue;
                    if (above != null && child.layout.yMin < above.layout.yMax - 1f) problems.Add($"{child.GetType().Name} overlaps {above.GetType().Name}");
                    above = child;
                }
            }

            // The names of the rows start at the same place, and so do their fields, also in the head and in a fold.
            List<VisualElement> rows = root.Query<VisualElement>(className: "yasp-row").ToList().Where(IsShown).ToList();
            foreach ((string part, string className) in new[] { ("Names", "yasp-row__label"), ("Fields", "yasp-row__control") })
            {
                List<VisualElement> parts = rows.SelectMany(row => row.Children().Where(child => child.ClassListContains(className) ||
                    className == "yasp-row__control" && child.ClassListContains("yasp-row__toggle"))).ToList();
                if (parts.Count == 0) continue;
                float first = parts.Min(e => e.worldBound.xMin), last = parts.Max(e => e.worldBound.xMin);
                if (last - first > 1f) problems.Add($"{part} of rows don't line up: " + string.Join(", ", parts.Select(e => $"{e.GetType().Name} at {e.worldBound.xMin}")));
            }
            return problems;
        }

        // Through the hierarchy: parent skips the content container of a fold, which is what a closed fold hides.
        private static bool IsShown(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.hierarchy.parent)
                if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden) return false;
            return true;
        }

        private void SavePicture(EditorWindow window, string name) =>
            WindowPicture.Save(window, Acceptance.AcceptanceTests.ResultsFolder("manager-" + Application.unityVersion), name);
    }
}
