using System;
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
using AnimatorController = UnityEditor.Animations.AnimatorController;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    // Opens every Inspector in a window, checks that nothing is cut off, overlaps or sticks out, and saves pictures of it to
    // TestResults, next to the data set. Needs a screen, so it is skipped in batch mode.
    public class InspectorLookTests : SceneFixture
    {
        private const string kPrefab = "Assets/YaspInspectorLook.prefab";
        private const float kHeight = 800f;

        private static readonly string[] kCases =
        {
            "Chain", "Chain with everything", "Chain with hints", "Chain from newer version", "Chains with different values", "Chain in prefab",
            "Collider", "Collider capsule", "Position", "Rotation", "Scale", "Parent", "Parents with different sources", "Parent in prefab",
            "Aim", "Look at", "Animator output", "Animator output with hints", "Grabber", "Mouse grabber", "Wind", "Preset", "Settings"
        };

        // What the fourth round changed: hints in the top row, cards, Options in groups, colliders with Options, Animator Output with its
        // hints in the title row of Parameters, and Options of constraints in groups.
        private static readonly string[] kRound4 =
        {
            "Chain hints", "Chain hints open", "Chain options", "Collider hints", "Collider options", "Animator output", "Animator output hints",
            "Animator output hints open", "Parent options"
        };

        // What the fifth round changed: Activate and Zero Offsets on top of constraints, an empty field for the next source, hints about
        // constraints that would jump or have an object in the wrong field, and which other object moves next to the title of Options.
        private static readonly string[] kRound5 =
        {
            "Parent empty", "Parent hints", "Parent hints open", "Parent activated", "Aim hints", "Parent wrong field hints open",
            "Parent moves another object", "Parent moves another object with a long name", "Position with weight outside of the slider"
        };

        private EditorWindow _window;

        [TearDown]
        public void CloseWindow()
        {
            if (_window != null) _window.Close();
            AssetDatabase.DeleteAsset(kPrefab);
        }

        // Only the longest names may be cut off in a narrow Inspector. In the light theme of the editor, the pictures end in "light".
        [UnityTest]
        public IEnumerator Looks([ValueSource(nameof(kCases))] string name, [Values(300, 450)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            ScrollView scroll = Open(Create(name), width);
            VisualElement inspector = scroll.contentContainer[0];
            // Also the sections that were closed in this editor. Not remembered.
            if (name.EndsWith("with everything", StringComparison.Ordinal))
                foreach (Section section in inspector.Query<Section>().ToList()) section.SetValueWithoutNotify(true);
            for (int i = 0; i < 20; i++) yield return null;

            float seen = scroll.contentViewport.layout.height, all = inspector.layout.height;
            Assert.Greater(all, 0f, "The window has no layout.");
            for (int page = 0; page == 0 || page * seen < all; page++)
            {
                scroll.scrollOffset = new Vector2(0f, page * seen);
                _window.Repaint();
                for (int i = 0; i < 5; i++) yield return null;
                SavePicture($"{name} {width}{(EditorGUIUtility.isProSkin ? "" : " light")} {page + 1}.png");
            }
            Assert.IsEmpty(string.Join("\n", Problems(inspector)));
        }

        // Sections open, as they are at first, also those that were closed in this editor. In the folder round4-<version>, named after
        // the theme of the editor.
        [UnityTest]
        public IEnumerator Round4Looks([ValueSource(nameof(kRound4))] string name, [Values(300, 450)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            ScrollView scroll = Open(CreateRound4(name), width);
            VisualElement inspector = scroll.contentContainer[0];
            Assert.AreEqual(!EditorGUIUtility.isProSkin, inspector.Q(className: "yasp-inspector").ClassListContains("yasp-light"));
            foreach (Section section in inspector.Query<Section>().ToList()) section.SetValueWithoutNotify(true);
            for (int i = 0; i < 20; i++) yield return null;

            var hints = inspector.Q<SetupHints>();
            Assert.AreEqual(name.Contains("hints"), hints.Texts.Any(), "Hints: " + string.Join(", ", hints.Texts));
            if (name.StartsWith("Animator", StringComparison.Ordinal))
                Assert.AreEqual(UiText.Parameters, hints.GetFirstAncestorOfType<Section>()?.text);
            if (name.EndsWith("open", StringComparison.Ordinal))
            {
                Click(hints.Line);
                for (int i = 0; i < 10; i++) yield return null;
                Assert.IsTrue(hints.IsOpen);
            }
            _window.Repaint();
            for (int i = 0; i < 5; i++) yield return null;
            string theme = EditorGUIUtility.isProSkin ? "dark" : "light";
            WindowPicture.Save(_window, Acceptance.AcceptanceTests.ResultsFolder("round4-" + Application.unityVersion), $"{name} {theme} {width}.png");
            Assert.IsEmpty(string.Join("\n", Problems(inspector)));
        }

        // In the folder round5-<version>, also as wide as in YASP Manager. Options is closed when its title says which object moves.
        [UnityTest]
        public IEnumerator Round5Looks([ValueSource(nameof(kRound5))] string name, [Values(300, 340, 450)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            ScrollView scroll = Open(CreateRound5(name), width);
            VisualElement inspector = scroll.contentContainer[0];
            bool isAboutTitle = name.Contains("another object");
            foreach (Section section in inspector.Query<Section>().ToList()) section.SetValueWithoutNotify(!isAboutTitle || section.text != UiText.Options);
            for (int i = 0; i < 20; i++) yield return null;

            var hints = inspector.Q<SetupHints>();
            Assert.AreEqual(name.Contains("hints"), hints.Texts.Any(), "Hints: " + string.Join(", ", hints.Texts));
            if (name.EndsWith("open", StringComparison.Ordinal))
            {
                Click(hints.Line);
                for (int i = 0; i < 10; i++) yield return null;
                Assert.IsTrue(hints.IsOpen);
            }
            _window.Repaint();
            for (int i = 0; i < 5; i++) yield return null;
            string theme = EditorGUIUtility.isProSkin ? "dark" : "light";
            WindowPicture.Save(_window, Acceptance.AcceptanceTests.ResultsFolder("round5-" + Application.unityVersion), $"{name} {theme} {width}.png");
            Assert.IsEmpty(string.Join("\n", Problems(inspector)));
            foreach (Button button in inspector.Query(className: "yasp-activation").Children<Button>().ToList())
            {
                float needed = button.MeasureTextSize(button.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                Assert.LessOrEqual(needed, button.contentRect.width + 1f, button.text);
            }
        }

        // Another tool has paused the preview. The top row says so at once and as long as it lasts, also when the user starts the preview all
        // the same. No field moves. A long name is cut off with "…", and the mouse on it shows all of it. In the folder round10-<version>.
        [UnityTest]
        public IEnumerator PausedLooks(
            [Values("Parent paused", "Parent paused running", "Parent paused long name", "Chain hints paused", "Chain hints paused open")] string name,
            [Values(300, 450)] int width)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            bool isOpen = name.EndsWith("open", StringComparison.Ordinal), runs = name.EndsWith("running", StringComparison.Ordinal);
            string tool = name.EndsWith("long name", StringComparison.Ordinal) ? "Animation and Pose Tool for Characters" : "Pose Tool";
            ScrollView scroll = Open(CreateRound4(name.StartsWith("Parent", StringComparison.Ordinal) ? "Parent options" : "Chain hints"), width);
            VisualElement inspector = scroll.contentContainer[0];
            foreach (Section section in inspector.Query<Section>().ToList()) section.SetValueWithoutNotify(true);
            for (int i = 0; i < 20; i++) yield return null;
            var hints = inspector.Q<SetupHints>();
            VisualElement fields = hints.parent[hints.parent.IndexOf(hints) + 1];
            Button preview = inspector.Q<PreviewButton>().Q<Button>();
            Rect place = fields.worldBound;
            string[] before = hints.Texts.ToArray();
            try
            {
                using (YaspPreview.Pause(tool))
                {
                    if (runs) Click(preview);
                    if (isOpen) Click(hints.Line);
                    for (int i = 0; i < 20; i++) yield return null;
                    _window.Repaint();
                    for (int i = 0; i < 5; i++) yield return null;
                    Assert.AreEqual(UiText.PreviewPausedBy(tool), hints.ShortText);
                    StringAssert.StartsWith(hints.ShortText, hints.Line.tooltip);
                    Assert.AreEqual(runs, YaspPreview.IsRunning);
                    Assert.AreEqual(runs ? UiText.StopPreview : UiText.Preview, preview.text);
                    Assert.IsTrue(preview.enabledSelf);
                    Assert.AreEqual(isOpen, hints.IsOpen);
                    if (!isOpen) Assert.AreEqual(place, fields.worldBound);
                    string theme = EditorGUIUtility.isProSkin ? "dark" : "light";
                    WindowPicture.Save(_window, Acceptance.AcceptanceTests.ResultsFolder("round10-" + Application.unityVersion), $"{name} {theme} {width}.png");
                    Assert.IsEmpty(string.Join("\n", Problems(inspector)));
                }
                for (int i = 0; i < 5; i++) yield return null;
                CollectionAssert.AreEqual(before, hints.Texts);
                if (!isOpen) Assert.AreEqual(place, fields.worldBound);
            }
            finally
            {
                CharacterPreview.instance.Stop();
            }
        }

        // The buttons are always there and as high, and so is the title of Options.
        [UnityTest]
        public IEnumerator ActivatingMovesNoField()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            var constraint = (YaspConstraint)CreateRound5("Parent hints")[0];
            ScrollView scroll = Open(new Object[] { constraint }, 450);
            VisualElement inspector = scroll.contentContainer[0];
            Section options = inspector.Query<Section>().Where(section => section.text == UiText.Options).First();
            foreach (Section section in inspector.Query<Section>().ToList()) section.SetValueWithoutNotify(section != options);
            for (int i = 0; i < 20; i++) yield return null;
            var activate = inspector.Q<Button>("activate");
            VisualElement active = inspector.Query<PropertyField>().Where(field => field.bindingPath == "active").First();
            (Rect, Rect, Rect) places = (activate.worldBound, active.worldBound, options.worldBound);
            Color blue = activate.resolvedStyle.backgroundColor;
            Assert.AreEqual(UiText.Activate, activate.text);

            Click(activate);
            // Unity looks for changes a few times per second.
            for (float end = Time.realtimeSinceStartup + 2f; activate.text == UiText.Activate && Time.realtimeSinceStartup < end;) yield return null;
            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(UiText.ActivateAgain, activate.text);
            Assert.AreNotEqual(blue, activate.resolvedStyle.backgroundColor);
            Assert.AreEqual(places, (activate.worldBound, active.worldBound, options.worldBound));

            constraint.ConstrainedObject = New("Head", constraint.transform);
            for (float end = Time.realtimeSinceStartup + 2f; options.Summary == "" && Time.realtimeSinceStartup < end;) yield return null;
            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(UiText.MovedObject("Head"), options.Summary);
            Assert.AreEqual(places, (activate.worldBound, active.worldBound, options.worldBound));
            VisualElement summary = options.Q(className: "yasp-section__summary");
            Assert.AreEqual(DisplayStyle.Flex, summary.resolvedStyle.display);
            options.SetValueWithoutNotify(true);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(DisplayStyle.None, summary.resolvedStyle.display, "Open, the field says it.");
        }

        // There is always an empty field for the next source. Unity tells it about every object that is clicked in its picker, and only the
        // last one counts, until the user starts again.
        [UnityTest]
        public IEnumerator TheEmptyFieldAddsASource()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            YaspConstraint none = NewConstraint<YaspParentConstraint>(0), one = NewConstraint<YaspParentConstraint>(1);
            Transform neck = New("Neck"), hand = New("Hand");
            ScrollView scroll = Open(new Object[] { none, one }, 450);
            for (int i = 0; i < 20; i++) yield return null;
            var field = scroll.Q<ObjectField>("new-source");

            Undo.IncrementCurrentGroup();
            field.value = neck;
            Assert.IsNull(field.value, "It is empty again:");
            CollectionAssert.AreEqual(new[] { "Neck" }, SourcesOf(none));
            CollectionAssert.AreEqual(new[] { "Source 0", "Neck" }, SourcesOf(one));
            Assert.AreEqual(1f, one.Sources[1].Weight);
            field.value = hand;
            CollectionAssert.AreEqual(new[] { "Hand" }, SourcesOf(none), "Another click in the same picker:");
            CollectionAssert.AreEqual(new[] { "Source 0", "Hand" }, SourcesOf(one));

            Send<PointerDownEvent>(field, EventType.MouseDown, field.worldBound.center);
            field.value = neck;
            CollectionAssert.AreEqual(new[] { "Hand", "Neck" }, SourcesOf(none), "Opened again:");
            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { "Hand" }, SourcesOf(none));
            CollectionAssert.AreEqual(new[] { "Source 0", "Hand" }, SourcesOf(one));
        }

        // The slider only goes from 0 to 1, but scripts, animations and undo can change a weight to anything while it is shown.
        [UnityTest]
        public IEnumerator ShowingAWeightNeverChangesIt()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            YaspConstraint constraint = NewConstraint<YaspPositionConstraint>(1);
            constraint.Weight = 0.5f;
            var field = Open(new Object[] { constraint }, 450).Q<OpenSlider>();
            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(0.5f, field.value);
            int changes = EditorUtility.GetDirtyCount(constraint), undo = Undo.GetCurrentGroup();
            foreach (float weight in new[] { 1.5f, -0.5f, 0.25f, 7f })
            {
                constraint.Weight = weight;
                // Unity looks for changes a few times per second.
                for (float end = Time.realtimeSinceStartup + 2f; field.value != weight && Time.realtimeSinceStartup < end;) yield return null;
                for (int i = 0; i < 20; i++) yield return null;
                Assert.AreEqual((weight, Mathf.Clamp01(weight), weight), (field.value, field.Q<Slider>().value, field.Q<FloatField>().value));
                Assert.AreEqual(weight, constraint.Weight);
            }
            Assert.AreEqual((changes, undo), (EditorUtility.GetDirtyCount(constraint), Undo.GetCurrentGroup()), "It wrote something.");

            // The user can choose any number too.
            Undo.IncrementCurrentGroup();
            field.Q<Slider>().value = 0.75f;
            Assert.AreEqual(0.75f, constraint.Weight);
            Undo.IncrementCurrentGroup();
            field.Q<FloatField>().value = 2f;
            Assert.AreEqual(2f, constraint.Weight);
            Undo.PerformUndo();
            Assert.AreEqual(0.75f, constraint.Weight);
            Undo.PerformUndo();
            Assert.AreEqual(7f, constraint.Weight);
        }

        // Animator Output has its hints in the title row of Parameters. One that comes or goes moves no field, and a click on the line
        // lists them below the title without closing the section.
        [UnityTest]
        public IEnumerator HintsOfAnimatorOutputsMoveNoField()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            YaspAnimatorOutput output = NewAnimatorOutput("Other");
            ScrollView scroll = Open(new Object[] { output }, 450);
            VisualElement inspector = scroll.contentContainer[0];
            var hints = inspector.Q<SetupHints>();
            Section parameters = hints.GetFirstAncestorOfType<Section>();
            Assert.AreEqual(UiText.Parameters, parameters?.text);
            parameters.SetValueWithoutNotify(true);
            VisualElement angle = inspector.Q<Button>("choose");
            for (int i = 0; i < 20; i++) yield return null;
            float top = angle.worldBound.y;
            Assert.IsNotEmpty(hints.Texts);

            output.AngleParameter = "Angle";
            hints.Check();
            for (int i = 0; i < 5; i++) yield return null;
            CollectionAssert.IsEmpty(hints.Texts);
            Assert.AreEqual(top, angle.worldBound.y, 0.01f, "The hint went.");

            output.AngleParameter = "Other";
            hints.Check();
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsNotEmpty(hints.Texts);
            Assert.AreEqual(top, angle.worldBound.y, 0.01f, "The hint came.");

            Click(hints.Line);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsTrue(hints.IsOpen);
            Assert.IsTrue(parameters.value, "The click closed the section.");
            Assert.Greater(angle.worldBound.y, top + 10f);
            Click(hints.Line);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsFalse(hints.IsOpen);
            Assert.IsTrue(parameters.value, "The click closed the section.");
            Assert.AreEqual(top, angle.worldBound.y, 0.01f, "The list closed.");
        }

        // The page of YASP in the Project Settings shows the Inspector of the settings, whose cards start left of its fields. They stay
        // on the page.
        [UnityTest]
        public IEnumerator ProjectSettingsLook()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            _window = SettingsService.OpenProjectSettings("Project/" + UiText.Package);
            _window.position = new Rect(60f, 60f, 700f, 400f);
            for (int i = 0; i < 20; i++) yield return null;
            VisualElement inspector = _window.rootVisualElement.Q(className: "yasp-inspector");
            Assert.IsNotNull(inspector, "The page of YASP isn't shown.");
            VisualElement page = inspector.parent;
            List<VisualElement> cards = inspector.Query(className: "yasp-card").ToList();
            Assert.IsNotEmpty(cards);
            foreach (VisualElement card in cards) Assert.GreaterOrEqual(card.worldBound.xMin, page.worldBound.xMin - 1f);
            _window.Repaint();
            for (int i = 0; i < 5; i++) yield return null;
            SavePicture($"Project settings{(EditorGUIUtility.isProSkin ? "" : " light")}.png");
            Assert.IsEmpty(string.Join("\n", Problems(page)));
        }

        // A hint that comes or goes while something is changed moves no field. Only a click on the line does, which lists it below
        // the row, and a second click puts them back.
        [UnityTest]
        public IEnumerator OnlyAClickOnTheHintsMovesTheFields()
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            // Without bones below it, it can't move anything.
            YaspChain chain = NewComponent<YaspChain>("Hair");
            ScrollView scroll = Open(new Object[] { chain }, 450);
            VisualElement inspector = scroll.contentContainer[0];
            var hints = inspector.Q<SetupHints>();
            VisualElement root = inspector.Query<PropertyField>().Where(field => field.bindingPath == "root").First();
            for (int i = 0; i < 20; i++) yield return null;
            float top = root.worldBound.y;
            CollectionAssert.AreEqual(new[] { UiText.NothingToMove }, hints.Texts);

            NewLine(chain.transform, "Hair 2", "Hair 3");
            hints.Check();
            for (int i = 0; i < 5; i++) yield return null;
            CollectionAssert.IsEmpty(hints.Texts);
            Assert.AreEqual(top, root.worldBound.y, 0.01f, "The hint went.");

            Object.DestroyImmediate(chain.transform.GetChild(0).gameObject);
            hints.Check();
            for (int i = 0; i < 5; i++) yield return null;
            CollectionAssert.AreEqual(new[] { UiText.NothingToMove }, hints.Texts);
            Assert.AreEqual(top, root.worldBound.y, 0.01f, "The hint came.");

            Click(hints.Line);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsTrue(hints.IsOpen);
            Assert.Greater(root.worldBound.y, top + 10f);
            Click(hints.Line);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsFalse(hints.IsOpen);
            Assert.AreEqual(top, root.worldBound.y, 0.01f, "The list closed.");
        }

        // Both objects at once, although one has more sources, and one of those was deleted.
        [UnityTest]
        public IEnumerator DraggingARowMovesTheSource([Values] bool isDropped)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            YaspConstraint two = NewConstraint<YaspParentConstraint>(2), three = NewConstraint<YaspParentConstraint>(3);
            Object.DestroyImmediate(three.Sources[1].Transform.gameObject);
            ScrollView scroll = Open(new Object[] { two, three }, 450);
            for (int i = 0; i < 20; i++) yield return null;

            Undo.IncrementCurrentGroup();
            List<Label> handles = scroll.Query<Label>("drag").ToList();
            Assert.AreEqual(2, handles.Count);
            Vector2 from = handles[0].worldBound.center, way = handles[1].worldBound.center - from;
            Send<PointerDownEvent>(handles[0], EventType.MouseDown, from);
            for (int i = 1; i <= 5; i++)
            {
                Send<PointerMoveEvent>(handles[0], EventType.MouseDrag, from + way * (i / 5f));
                yield return null;
            }
            _window.Repaint();
            for (int i = 0; i < 5; i++) yield return null;
            Assert.Greater(handles[0].worldBound.y, handles[1].worldBound.y);
            SavePicture("Dragging a source.png");
            CollectionAssert.AreEqual(new[] { "Source 0", "Source 1" }, SourcesOf(two));

            // Without the mouse, the row goes back.
            if (!isDropped) handles[0].ReleasePointer(PointerId.mousePointerId);
            Send<PointerUpEvent>(handles[0], EventType.MouseUp, from + way);
            _window.Repaint();
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(from, handles[0].worldBound.center);
            CollectionAssert.AreEqual(isDropped ? new[] { "Source 1", "Source 0" } : new[] { "Source 0", "Source 1" }, SourcesOf(two));
            CollectionAssert.AreEqual(isDropped ? new[] { "Missing", "Source 0", "Source 2" } : new[] { "Source 0", "Missing", "Source 2" }, SourcesOf(three));
            float[] weights = scroll.Query<FloatField>().Where(field => field.bindingPath?.EndsWith(".weight", StringComparison.Ordinal) == true).ToList()
                .Select(field => field.value).ToArray();
            CollectionAssert.AreEqual(isDropped ? new[] { 2f, 1f } : new[] { 1f, 2f }, weights);
            if (!isDropped) yield break;

            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { "Source 0", "Source 1" }, SourcesOf(two));
            CollectionAssert.AreEqual(new[] { "Source 0", "Missing", "Source 2" }, SourcesOf(three));
        }

        // Unity makes these lists, with the handles for dragging.
        [UnityTest]
        public IEnumerator ListsOfChainsCanBeReordered([Values("ignored", "colliders")] string path)
        {
            if (Application.isBatchMode) Assert.Ignore("Needs a screen.");
            YaspChain left = NewChain("Left"), right = NewChain("Right");
            YaspCollider head = NewComponent<YaspCollider>("Head"), body = NewComponent<YaspCollider>("Body");
            foreach (YaspChain chain in new[] { left, right })
            {
                chain.Colliders = new[] { head, body };
                chain.Ignored = new[] { head.transform, body.transform };
            }
            string[] Names(YaspChain chain) =>
                path == "ignored" ? chain.Ignored.Select(bone => bone.name).ToArray() : chain.Colliders.Select(collider => collider.name).ToArray();
            ScrollView scroll = Open(new Object[] { left, right }, 450);
            for (int i = 0; i < 20; i++) yield return null;

            ListView list = scroll.Query<PropertyField>().Where(field => field.bindingPath == path).First().Q<ListView>();
            Assert.IsTrue(list.reorderable);
            Assert.AreEqual(ListViewReorderMode.Animated, list.reorderMode);
            Undo.IncrementCurrentGroup();
            list.viewController.Move(0, 1);
            yield return null;
            CollectionAssert.AreEqual(new[] { "Body", "Head" }, Names(left));
            CollectionAssert.AreEqual(new[] { "Body", "Head" }, Names(right));
            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { "Head", "Body" }, Names(left));
            CollectionAssert.AreEqual(new[] { "Head", "Body" }, Names(right));
        }

        // The Inspector is the only thing in it.
        private ScrollView Open(Object[] targets, int width)
        {
            UnityEditor.Editor editor = Track(UnityEditor.Editor.CreateEditor(targets));
            var inspector = new VisualElement { style = { paddingLeft = 15f, paddingRight = 4f } };
            inspector.AddToClassList(InspectorElement.ussClassName);
            inspector.Add(editor.CreateInspectorGUI());
            var scroll = new ScrollView();
            scroll.Add(inspector);

            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.ShowUtility();
            _window.minSize = new Vector2(width, 100f);
            _window.position = new Rect(60f, 60f, width, kHeight);
            _window.rootVisualElement.Add(scroll);
            inspector.Bind(editor.serializedObject);
            return scroll;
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

        private static IEnumerable<string> SourcesOf(YaspConstraint constraint) => constraint.Sources.Select(
            source => source.Transform != null ? source.Transform.name : YanK.Yasp.Compat.IsMissing(source.Transform) ? "Missing" : "None");

        private Object[] Create(string name)
        {
            switch (name)
            {
                case "Chain": return new Object[] { NewChain("Hair") };
                case "Chain with everything":
                    YaspChain full = NewChain("Hair");
                    ChainSettings settings = full.Capture();
                    settings.MotionMode = MotionMode.Advanced;
                    settings.LimitMode = LimitMode.Polar;
                    settings.Radius = 0.1f;
                    full.Apply(settings);
                    ShowCurves(full);
                    full.Colliders = new[] { NewComponent<YaspCollider>("Head"), NewComponent<YaspCollider>("Body") };
                    full.Ignored = new[] { full.transform.GetChild(0) };
                    return new Object[] { full };
                case "Chain with hints":
                    YaspChain shared = NewChain("Hair");
                    // A second chain on the same bones, for a hint with a link.
                    shared.transform.GetChild(0).gameObject.AddComponent<YaspChain>();
                    YaspCollider gone = NewComponent<YaspCollider>("Gone");
                    shared.Colliders = new[] { gone, NewComponent<YaspCollider>("Head") };
                    Object.DestroyImmediate(gone.gameObject);
                    return new Object[] { shared };
                case "Chain from newer version":
                    YaspChain newer = NewChain("Hair");
                    ((IVersionedData)newer).DataVersion = 99;
                    return new Object[] { newer };
                case "Chains with different values":
                    YaspChain left = NewChain("Left"), right = NewChain("Right");
                    right.ReturnStrength = new CurveValue(0.2f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
                    right.MotionMode = MotionMode.Advanced;
                    right.LimitMode = LimitMode.Cone;
                    right.Radius = 0.1f;
                    return new Object[] { left, right };
                case "Chain in prefab":
                    YaspChain changed = Instantiate(NewChain("Hair"));
                    using (var serialized = new SerializedObject(changed))
                    {
                        // These should be bold: a number, only a curve, and a toggle.
                        serialized.FindProperty("settings.returnStrength.value").floatValue = 0.9f;
                        serialized.FindProperty("settings.gravity.useCurve").boolValue = true;
                        serialized.FindProperty("resetOnDisable").boolValue = true;
                        serialized.ApplyModifiedProperties();
                    }
                    return new Object[] { changed };
                case "Collider": return new Object[] { NewComponent<YaspCollider>("Head") };
                case "Collider capsule":
                    YaspCollider capsule = NewComponent<YaspCollider>("Arm");
                    capsule.Shape = ColliderShape.Capsule;
                    return new Object[] { capsule };
                case "Position": return new Object[] { NewConstraint<YaspPositionConstraint>(2) };
                case "Rotation": return new Object[] { NewConstraint<YaspRotationConstraint>(2) };
                case "Scale": return new Object[] { NewConstraint<YaspScaleConstraint>(2) };
                case "Parent": return new Object[] { NewConstraint<YaspParentConstraint>(2) };
                case "Parents with different sources":
                    return new Object[] { NewConstraint<YaspParentConstraint>(1), NewConstraint<YaspParentConstraint>(3) };
                case "Parent in prefab":
                    YaspConstraint bag = NewConstraint<YaspParentConstraint>(3);
                    Transform character = New("Character");
                    foreach (ConstraintSource source in bag.Sources) source.Transform.SetParent(character, false);
                    bag.transform.SetParent(character, false);
                    bag = Instantiate(bag);
                    using (var serialized = new SerializedObject(bag))
                    {
                        // The title and the first two should be bold.
                        SourceEdits.Move(serialized.FindProperty("sources"), 0, 1);
                        serialized.ApplyModifiedProperties();
                    }
                    return new Object[] { bag };
                case "Aim": return new Object[] { NewConstraint<YaspAimConstraint>(1) };
                case "Look at": return new Object[] { NewConstraint<YaspLookAtConstraint>(1) };
                case "Animator output": return new Object[] { NewAnimatorOutput("Angle") };
                case "Animator output with hints": return new Object[] { NewAnimatorOutput("Other") };
                case "Grabber": return new Object[] { New("Hand").gameObject.AddComponent<YaspGrabber>() };
                case "Mouse grabber": return new Object[] { New("Camera").gameObject.AddComponent<YaspMouseGrabber>() };
                case "Wind": return new Object[] { New("Wind").gameObject.AddComponent<YaspWind>() };
                case "Preset": return new Object[] { Track(ScriptableObject.CreateInstance<YaspPreset>()) };
                case "Settings": return new Object[] { Track(ScriptableObject.CreateInstance<YaspSettings>()) };
                default: throw new ArgumentOutOfRangeException(nameof(name), name, null);
            }
        }

        private Object[] CreateRound4(string name)
        {
            switch (name)
            {
                case "Chain hints":
                case "Chain hints open":
                    // Two hints: a collider of its list was deleted, and it has no radius for the other one.
                    YaspChain hair = NewChain("Hair");
                    YaspCollider gone = NewComponent<YaspCollider>("Gone");
                    hair.Colliders = new[] { gone, NewComponent<YaspCollider>("Head") };
                    Object.DestroyImmediate(gone.gameObject);
                    return new Object[] { hair };
                case "Chain options":
                    YaspChain chain = NewChain("Hair");
                    chain.Radius = 0.02f;
                    return new Object[] { chain };
                // No chain has it in its list.
                case "Collider hints": return new Object[] { NewComponent<YaspCollider>("Head") };
                case "Collider options":
                    YaspCollider head = NewComponent<YaspCollider>("Head");
                    NewChain("Hair").Colliders = new[] { head };
                    return new Object[] { head };
                case "Animator output": return new Object[] { NewAnimatorOutput("Angle") };
                // The Animator has no parameter of that name.
                case "Animator output hints":
                case "Animator output hints open":
                    return new Object[] { NewAnimatorOutput("Other") };
                case "Parent options": return new Object[] { NewConstraint<YaspParentConstraint>(2) };
                default: throw new ArgumentOutOfRangeException(nameof(name), name, null);
            }
        }

        private Object[] CreateRound5(string name)
        {
            YaspConstraint constraint;
            switch (name)
            {
                case "Parent empty": return new Object[] { NewConstraint<YaspParentConstraint>(0) };
                case "Parent hints":
                case "Parent hints open":
                case "Parent activated":
                    constraint = NewConstraint<YaspParentConstraint>(1);
                    break;
                case "Aim hints":
                    constraint = NewConstraint<YaspAimConstraint>(1);
                    break;
                // Nothing to follow, but an object that moves.
                case "Parent wrong field hints open":
                    constraint = NewConstraint<YaspParentConstraint>(0);
                    constraint.ConstrainedObject = New("Head", constraint.transform);
                    return new Object[] { constraint };
                case "Parent moves another object":
                case "Parent moves another object with a long name":
                    constraint = NewConstraint<YaspParentConstraint>(1);
                    constraint.ConstrainedObject = New(name.EndsWith("name", StringComparison.Ordinal) ? "Hair_Accessory_Ribbon_Left_Root_001" : "Head", constraint.transform);
                    return new Object[] { constraint };
                case "Position with weight outside of the slider":
                    constraint = NewConstraint<YaspPositionConstraint>(1);
                    constraint.Weight = 1.5f;
                    return new Object[] { constraint };
                default: throw new ArgumentOutOfRangeException(nameof(name), name, null);
            }
            // Far from what it follows.
            constraint.transform.localPosition = new Vector3(0.3f, 1f, 0.2f);
            if (name == "Parent activated") ConstraintActivator.Activate(constraint);
            return new Object[] { constraint };
        }

        // The same component in an instance of a prefab of its whole character.
        private T Instantiate<T>(T component) where T : YaspComponent
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(component.transform.root.gameObject, kPrefab);
            return Track((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponentInChildren<T>();
        }

        private YaspChain NewChain(string name)
        {
            Transform first = NewLine(New("Character of " + name), name, name + " 2", name + " 3")[0];
            return first.gameObject.AddComponent<YaspChain>();
        }

        private YaspAnimatorOutput NewAnimatorOutput(string parameter)
        {
            var controller = Track(new AnimatorController());
            controller.AddParameter("Angle", UnityEngine.AnimatorControllerParameterType.Float);
            YaspChain chain = NewChain("Ear");
            var animator = chain.transform.root.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            var output = chain.gameObject.AddComponent<YaspAnimatorOutput>();
            output.Chain = chain;
            output.Animator = animator;
            output.AngleParameter = parameter;
            return output;
        }

        private T NewConstraint<T>(int sources) where T : YaspConstraint
        {
            T constraint = NewComponent<T>("Hat");
            for (int i = 0; i < sources; i++) constraint.Sources.Add(new ConstraintSource(New("Source " + i), i + 1));
            return constraint;
        }

        private static void ShowCurves(YaspChain chain)
        {
            using var serialized = new SerializedObject(chain);
            SerializedProperty property = serialized.FindProperty("settings");
            SerializedProperty end = property.GetEndProperty();
            while (property.Next(true) && !SerializedProperty.EqualContents(property, end))
                if (property.name == "useCurve") property.boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static List<string> Problems(VisualElement inspector)
        {
            var problems = new List<string>();
            float left = inspector.worldBound.xMin, right = inspector.worldBound.xMax;
            // The field for the next source is below those of the sources.
            VisualElement next = inspector.Q("new-source"), source = inspector.Q("drag")?.parent.Q<ObjectField>();
            if (next != null && source != null && (Mathf.Abs(next.worldBound.xMin - source.worldBound.xMin) > 0.5f || Mathf.Abs(next.worldBound.xMax - source.worldBound.xMax) > 0.5f))
                problems.Add($"The empty source doesn't line up: {next.worldBound} below {source.worldBound}");
            // With different values, Unity shows it as closed.
            foreach (Foldout foldout in inspector.Query<Foldout>().ToList().Where(foldout => foldout.value && foldout.Q<Toggle>().showMixedValue))
                problems.Add($"'{foldout.text}' is open with the arrow of a closed one");
            foreach (VisualElement element in inspector.Query<VisualElement>().ToList().Where(IsShown))
            {
                string name = NameOf(element);
                if (element.ClassListContains(BaseField<int>.ussClassName) || element is Button)
                {
                    if (element.layout.width < 1f || element.layout.height < 1f) problems.Add($"{name} has no size");
                    if (element.worldBound.xMax > right + 1f) problems.Add($"{name} sticks out by {element.worldBound.xMax - right}");
                }
                // Also the arrows of foldouts.
                if ((element.ClassListContains(BaseField<int>.ussClassName) || element is Button || element.ClassListContains(Toggle.checkmarkUssClassName)) &&
                    element.worldBound.xMin < left - 1f)
                    problems.Add($"{name} sticks out on the left by {left - element.worldBound.xMin}");
                if (element is Label label && label.ClassListContains(BaseField<int>.labelUssClassName))
                {
                    float needed = label.MeasureTextSize(label.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                    if (needed > label.contentRect.width + 1f) problems.Add($"{name} is cut off: {label.contentRect.width} of {needed}");
                }
                // Lists of Unity place their rows themselves, and sliders put the handle on the line.
                if (element.resolvedStyle.flexDirection != FlexDirection.Column || element is BaseVerticalCollectionView ||
                    element.ClassListContains(BaseSlider<float>.dragContainerUssClassName)) continue;
                VisualElement above = null;
                foreach (VisualElement child in element.Children().Where(IsShown))
                {
                    if (child.resolvedStyle.position == Position.Absolute) continue;
                    if (above != null && child.layout.yMin < above.layout.yMax - 1f) problems.Add($"{NameOf(child)} overlaps {NameOf(above)}");
                    above = child;
                }
            }
            return problems;
        }

        private static bool IsShown(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None) return false;
                if (e is Foldout foldout && e != element && !foldout.value && foldout.contentContainer.Contains(element)) return false;
            }
            return true;
        }

        private static string NameOf(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
            {
                if (e is Label label && !string.IsNullOrWhiteSpace(label.text)) return $"'{label.text}'";
                if (e is IBindable field && !string.IsNullOrEmpty(field.bindingPath)) return field.bindingPath;
            }
            return element.GetType().Name;
        }

        private void SavePicture(string name) =>
            WindowPicture.Save(_window, Acceptance.AcceptanceTests.ResultsFolder("inspectors-" + Application.unityVersion), name);
    }
}
