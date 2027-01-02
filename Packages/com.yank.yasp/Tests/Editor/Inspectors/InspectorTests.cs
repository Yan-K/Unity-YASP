using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    // What is in an Inspector when it opens. InspectorLookTests shows them on the screen.
    public class InspectorTests : SceneFixture
    {
        private static readonly string[] kNotShown = { "dataVersion", "settings.model", "locked", "activatedObjects" };

        private static readonly string[] kBones = { "root", "ignored", "excludeOtherChains", "tipOffset", "branchMode" };

        // What belongs to the chain only, above the line.
        private static readonly string[] kAboveTheLine = kBones.Concat(new[]
        {
            "settings.radius", "colliders", "useGlobalColliders", "canBeGrabbed", "canBePosed", "bonesAreAnimated", "settingsAreAnimated",
            "resetOnDisable", "settleSeconds", "pauseWhenInvisible", "detectTeleports", "teleportSpeed", "movementBase"
        }).ToArray();

        // What presets apply, below the line.
        private static readonly string[] kBelowTheLine =
        {
            "settings.motionMode", "settings.returnStrength", "settings.sway", "settings.inertia", "settings.stiffness", "settings.steadiness",
            "settings.steadyMode", "settings.gravity", "settings.gravityFalloff", "settings.wind", "settings.limitMode", "settings.angleLimitDegrees",
            "settings.sideAngleLimitDegrees", "settings.limitPitchDegrees", "settings.limitYawDegrees", "settings.limitRollDegrees",
            "settings.stretchLimit", "settings.squashLimit", "settings.stretchResponse", "settings.grabFollow"
        };

        // The groups of Options of chains, with a thin line between them: hands, animations, switching off and on and pausing, and how
        // the character moves.
        private static readonly string[][] kOptionGroups =
        {
            new[] { "canBeGrabbed", "canBePosed" },
            new[] { "bonesAreAnimated", "settingsAreAnimated" },
            new[] { "resetOnDisable", "settleSeconds", "pauseWhenInvisible" },
            new[] { "detectTeleports", "teleportSpeed", "movementBase" }
        };

        // The groups of Options of constraints: what moves, animations, the space of the poses and holding still, and how fast it follows.
        private static readonly string[][] kConstraintOptionGroups =
        {
            new[] { "constrainedObject" },
            new[] { "objectIsAnimated" },
            new[] { "inLocalSpace", "holdInWorld", "rebakeOnRelease" },
            new[] { "smoothingSeconds" }
        };

        private static readonly string[] kColliderFields = { "root", "shape", "radius", "height", "position", "rotationDegrees", "isGlobal" };

        private static readonly string[] kColliderOptions = { "keepInside", "bonesAsSpheres" };

        private bool _showHints;

        private static IEnumerable<Type> AllTypes => FieldContract.Components.Concat(FieldContract.Assets);

        // Presets have no version.
        private static IEnumerable<Type> VersionedTypes => AllTypes.Where(typeof(IVersionedData).IsAssignableFrom);

        private static IEnumerable<Type> Constraints => FieldContract.Components.Where(typeof(YaspConstraint).IsAssignableFrom);

        [SetUp]
        public void ShowHints()
        {
            _showHints = UserOptions.ShowSetupHints;
            UserOptions.ShowSetupHints = true;
        }

        [TearDown]
        public void RestoreHints() => UserOptions.ShowSetupHints = _showHints;

        [Test]
        public void EverySettingIsThereOnce([ValueSource(nameof(AllTypes))] Type type)
        {
            Object obj = Create(type);
            string[] shown = BoundFields(Open(obj)).Select(PathOf).ToArray();
            foreach (string path in FieldContract.Fields(obj).Select(field => field.Path).Except(kNotShown))
                Assert.AreEqual(1, shown.Count(field => path == field || path.StartsWith(field + ".", StringComparison.Ordinal)), path);
            CollectionAssert.IsEmpty(shown.Intersect(kNotShown));
        }

        [Test]
        public void TheLineIsBetweenWhatIsOnlyTheChainsAndWhatPresetsApply()
        {
            VisualElement inspector = Open(NewComponent<YaspChain>());
            CollectionAssert.AreEqual(kAboveTheLine.Concat(kBelowTheLine), FieldsInOrder(inspector));
            VisualElement line = inspector.Q("line");
            Assert.AreEqual(UiText.Presets, line.Q<Button>().text);
            List<VisualElement> all = inspector.Query<VisualElement>().ToList();
            int at = all.IndexOf(line);
            foreach (string path in kAboveTheLine) Assert.Less(all.IndexOf(Field(inspector, path)), at, path);
            foreach (string path in kBelowTheLine) Assert.Greater(all.IndexOf(Field(inspector, path)), at, path);
        }

        // Below a list of YASP Manager, whose action row has Presets and whose foot has Preview. The line stays.
        [Test]
        public void InTheYaspManagerPresetsAndPreviewAreLeftToIt(
            [Values(typeof(YaspChain), typeof(YaspCollider), typeof(YaspParentConstraint))] Type type, [Values] bool isInManager)
        {
            var editor = (YaspEditor)Track(UnityEditor.Editor.CreateEditor(Create(type)));
            editor.IsInManager = isInManager;
            VisualElement inspector = editor.CreateInspectorGUI();
            Assert.AreEqual(isInManager ? 0 : 1, inspector.Query<PreviewButton>().ToList().Count);
            if (type != typeof(YaspChain)) return;
            VisualElement line = inspector.Q("line");
            Assert.IsNotNull(line);
            Assert.AreEqual(isInManager ? 0 : 1, line.Query<Button>().ToList().Count);
        }

        [Test]
        public void PresetsShowWhatIsBelowTheLine() =>
            CollectionAssert.AreEqual(kBelowTheLine, FieldsInOrder(Open(Track(ScriptableObject.CreateInstance<YaspPreset>()))));

        [Test]
        public void BonesAreNeverFolded()
        {
            VisualElement inspector = Open(NewComponent<YaspChain>());
            foreach (string path in kBones)
                for (VisualElement element = Field(inspector, path); element != null; element = element.parent)
                    Assert.IsNotInstanceOf<Foldout>(element, path);
        }

        // Every section of every Inspector, until it is closed. Then the sections of that title stay closed, in all components.
        [Test]
        public void SectionsAreOpenAtFirst()
        {
            Object[] objects = AllTypes.Select(Create).ToArray();
            string[] titles = objects.SelectMany(obj => Open(obj).Query<Section>().ToList()).Select(section => section.text).Distinct().ToArray();
            CollectionAssert.IsSubsetOf(new[] { UiText.Collision, UiText.Options, UiText.Motion, UiText.Pose, UiText.Parameters }, titles);
            string[] keys = titles.Select(Section.Key).ToArray();
            bool[] had = keys.Select(EditorPrefs.HasKey).ToArray(), was = keys.Select(key => EditorPrefs.GetBool(key)).ToArray();
            try
            {
                foreach (string key in keys) EditorPrefs.DeleteKey(key);
                foreach (Object obj in objects)
                    foreach (Section section in Open(obj).Query<Section>().ToList())
                        Assert.IsTrue(section.value, $"{section.text} of {obj.GetType().Name}");
                EditorPrefs.SetBool(Section.Key(UiText.Options), false);
                Assert.IsFalse(Options(Open(NewComponent<YaspChain>())).value);
                Assert.IsFalse(Options(Open(NewComponent<YaspCollider>())).value);
                Assert.IsFalse(Options(Open(NewComponent<YaspParentConstraint>())).value);
                Assert.IsTrue(Open(NewComponent<YaspChain>()).Query<Section>().Where(section => section.text == UiText.Motion).First().value);
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    if (had[i]) EditorPrefs.SetBool(keys[i], was[i]);
                    else EditorPrefs.DeleteKey(keys[i]);
                }
            }
        }

        // Can Be Grabbed and Can Be Posed first, then the other groups, with a thin line between them.
        [Test]
        public void OptionsOfChainsAreInGroups() => CollectionAssert.AreEqual(kOptionGroups, Groups(Options(Open(NewComponent<YaspChain>()))));

        [Test]
        public void OptionsOfConstraintsAreInGroups([ValueSource(nameof(Constraints))] Type type) =>
            CollectionAssert.AreEqual(kConstraintOptionGroups, Groups(Options(Open(Create(type)))));

        // From the top down in the order in which they are needed. Aim is only there for the kinds that turn toward something.
        [Test]
        public void ConstraintsStartWithWhatIsNeededEveryTime([ValueSource(nameof(Constraints))] Type type)
        {
            VisualElement inspector = Open(Create(type));
            List<VisualElement> all = inspector.Query<VisualElement>().ToList();
            Section Titled(string title) => inspector.Query<Section>().Where(section => section.text == title).First();
            var order = new List<VisualElement>
            {
                inspector.Q<SetupHints>(), inspector.Q("activate"), inspector.Q("zero-offsets"), Field(inspector, "active"), Field(inspector, "weight"),
                inspector.Q<SourcesField>(), Titled(UiText.Aim), Titled(UiText.Pose), Titled(UiText.Options)
            };
            bool hasNoAim = order.Remove(null);
            Assert.AreEqual(type != typeof(YaspAimConstraint) && type != typeof(YaspLookAtConstraint), hasNoAim);
            CollectionAssert.IsOrdered(order.Select(element => all.IndexOf(element)));
            Assert.AreSame(Field(inspector, "active").parent, inspector.Q("activate").parent.parent, "On the card of the fields below:");
        }

        // The same structure as the other components: what is always needed on a card, the rest in Options.
        [Test]
        public void CollidersHaveOptions()
        {
            VisualElement inspector = Open(NewComponent<YaspCollider>());
            CollectionAssert.AreEqual(kColliderFields.Concat(kColliderOptions), FieldsInOrder(inspector));
            Section options = Options(inspector);
            CollectionAssert.AreEqual(kColliderOptions, options.contentContainer.Children().Select(PathOf));
            foreach (string path in kColliderFields)
                for (VisualElement element = Field(inspector, path); element != null; element = element.parent)
                    Assert.IsNotInstanceOf<Foldout>(element, path);
        }

        // Fields that are in no section stand on cards too, which lines don't cut through.
        [TestCase(typeof(YaspChain), "root", "branchMode")]
        [TestCase(typeof(YaspCollider), "root", "isGlobal")]
        [TestCase(typeof(YaspWind), "strength", "range")]
        public void FieldsOutsideSectionsAreOnACard(Type type, string first, string last)
        {
            VisualElement inspector = Open(Create(type));
            VisualElement card = Field(inspector, first).parent;
            Assert.IsTrue(card.ClassListContains("yasp-card"));
            Assert.AreSame(card, Field(inspector, last).parent);
            Assert.IsTrue(inspector.ClassListContains("yasp-inspector"));
            foreach (Section section in inspector.Query<Section>().ToList()) Assert.IsTrue(section.ClassListContains("yasp-section"), section.text);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GrabFollowNeedsCanBeGrabbed(bool canBeGrabbed)
        {
            YaspChain chain = NewComponent<YaspChain>(), grabbed = NewComponent<YaspChain>();
            chain.CanBeGrabbed = canBeGrabbed;
            grabbed.CanBeGrabbed = true;
            Assert.AreEqual(canBeGrabbed, Field(Open(chain), "settings.grabFollow").enabledSelf);
            Assert.IsTrue(Field(Open(chain, grabbed), "settings.grabFollow").enabledSelf);
        }

        // Also not in Inspectors that Unity makes by itself.
        [Test]
        public void LockedIsSavedButHidden()
        {
            var constraint = NewComponent<YaspParentConstraint>();
            using var serialized = new SerializedObject(constraint);
            Assert.IsTrue(serialized.FindProperty("locked").boolValue);
            SerializedProperty property = serialized.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false) CollectionAssert.DoesNotContain(kNotShown.Except(new[] { "dataVersion" }), property.name);
        }

        [Test]
        public void NewerDataIsReadOnly([ValueSource(nameof(VersionedTypes))] Type type)
        {
            Object obj = Create(type);
            CollectionAssert.DoesNotContain(Hints(Open(obj)), UiText.NewerVersion);
            ((IVersionedData)obj).DataVersion = 99;
            VisualElement inspector = Open(obj);
            CollectionAssert.AreEqual(new[] { UiText.NewerVersion }, Hints(inspector));
            foreach (VisualElement field in BoundFields(inspector))
                if (!(field is Foldout)) Assert.IsFalse(field.enabledInHierarchy, PathOf(field));
            foreach (Foldout section in inspector.Query<Foldout>().ToList()) Assert.IsTrue(section.enabledInHierarchy, section.text);
        }

        [TestCase(MotionMode.Simple, true, false)]
        [TestCase(MotionMode.Advanced, false, true)]
        public void OnlyTheForcesOfTheModeCanBeChanged(MotionMode mode, bool sway, bool inertia)
        {
            YaspChain chain = NewComponent<YaspChain>();
            chain.MotionMode = mode;
            VisualElement inspector = Open(chain);
            Assert.AreEqual(sway, Field(inspector, "settings.sway").enabledSelf);
            Assert.AreEqual(inertia, Field(inspector, "settings.inertia").enabledSelf);
            Assert.AreEqual(inertia, Field(inspector, "settings.stiffness").enabledSelf);
            Assert.IsTrue(Field(inspector, "settings.returnStrength").enabledSelf);
        }

        // The field is returnStrength, but the Inspector and the documentation call it Return.
        [Test]
        public void ReturnIsCalledReturn([Values(typeof(YaspChain), typeof(YaspPreset))] Type type)
        {
            var field = (PropertyField)Field(Open(Create(type)), "settings.returnStrength");
            Assert.AreEqual("Return", field.label);
        }

        [TestCase(LimitMode.None, false, false)]
        [TestCase(LimitMode.Cone, true, false)]
        [TestCase(LimitMode.Hinge, true, false)]
        [TestCase(LimitMode.Polar, true, true)]
        public void AnglesAreOnlyShownWithALimit(LimitMode mode, bool shown, bool side)
        {
            YaspChain chain = NewComponent<YaspChain>();
            chain.LimitMode = mode;
            VisualElement inspector = Open(chain);
            Assert.AreEqual(shown ? DisplayStyle.Flex : DisplayStyle.None, Field(inspector, "settings.angleLimitDegrees").parent.style.display.value);
            Assert.AreEqual(side, Field(inspector, "settings.sideAngleLimitDegrees").enabledSelf);
        }

        [Test]
        public void SettingsThatSomeSelectedObjectsUseCanBeChanged()
        {
            YaspCollider sphere = NewComponent<YaspCollider>(), capsule = NewComponent<YaspCollider>();
            capsule.Shape = ColliderShape.Capsule;
            Assert.IsFalse(Field(Open(sphere), "height").enabledSelf);
            Assert.IsTrue(Field(Open(sphere, capsule), "height").enabledSelf);
        }

        [TestCase(typeof(YaspPositionConstraint), "restPosition")]
        [TestCase(typeof(YaspScaleConstraint), "restScale")]
        [TestCase(typeof(YaspParentConstraint), "restPosition", "restRotationDegrees")]
        [TestCase(typeof(YaspAimConstraint), "restRotationDegrees")]
        public void AnAnimatedObjectHasNoRestPose(Type type, params string[] rest)
        {
            YaspConstraint animated = (YaspConstraint)Create(type), other = (YaspConstraint)Create(type);
            animated.ObjectIsAnimated = true;
            foreach (string path in rest)
            {
                Assert.IsFalse(Field(Open(animated), path).enabledSelf);
                Assert.IsTrue(Field(Open(other), path).enabledSelf);
                Assert.IsTrue(Field(Open(animated, other), path).enabledSelf);
            }
        }

        [TestCase(ColliderShape.Sphere, true)]
        [TestCase(ColliderShape.Capsule, true)]
        [TestCase(ColliderShape.Plane, false)]
        public void PlanesHaveNoInside(ColliderShape shape, bool hasInside)
        {
            YaspCollider collider = NewComponent<YaspCollider>(), sphere = NewComponent<YaspCollider>();
            collider.Shape = shape;
            Assert.AreEqual(hasInside, Field(Open(collider), "keepInside").enabledSelf);
            Assert.IsTrue(Field(Open(collider, sphere), "keepInside").enabledSelf);
        }

        [TestCase(typeof(YaspPositionConstraint), 0)]
        [TestCase(typeof(YaspPositionConstraint), 3)]
        [TestCase(typeof(YaspParentConstraint), 18)]
        public void EverySourceHasARow(Type type, int count)
        {
            var constraint = (YaspConstraint)Create(type);
            for (int i = 0; i < count; i++) constraint.Sources.Add(new ConstraintSource(New("Source")));
            var other = (YaspConstraint)Create(type);
            for (int i = 0; i < count + 2; i++) other.Sources.Add(new ConstraintSource(New("Source")));
            Assert.AreEqual(count, Open(constraint).Query<Button>("remove").ToList().Count);
            // Only those that all selected objects have, without a note about the others.
            VisualElement both = Open(constraint, other);
            Assert.AreEqual(count, both.Query<Button>("remove").ToList().Count);
            Assert.IsNull(both.Q<SourcesField>().Q<HelpBox>());
        }

        // ConstraintActivationTests has the math. This is about writing it.
        [Test]
        public void ActivateChangesTheOffsetAndCanBeUndone()
        {
            var constraint = NewComponent<YaspParentConstraint>();
            constraint.transform.localPosition = new Vector3(1f, 2f, 3f);
            constraint.Active = constraint.Locked = false;
            constraint.Sources.Add(new ConstraintSource(null));
            constraint.Sources.Add(new ConstraintSource(New("Source")));
            ConstraintActivator.Activate(constraint);
            Assert.AreEqual(Vector3.zero, constraint.Sources[0].PositionOffset);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), constraint.Sources[1].PositionOffset);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), constraint.RestPosition);
            Assert.IsTrue(constraint.Active && constraint.Locked);
            Undo.PerformUndo();
            Assert.AreEqual(Vector3.zero, constraint.Sources[1].PositionOffset);
            Assert.IsFalse(constraint.Active || constraint.Locked);
        }

        [Test]
        public void ZeroOffsetsChangesTheOffsetAndCanBeUndone([ValueSource(nameof(Constraints))] Type type)
        {
            var constraint = (YaspConstraint)Create(type);
            constraint.transform.localPosition = new Vector3(1f, 2f, 3f);
            constraint.Active = constraint.Locked = false;
            Transform source = New("Source");
            source.localRotation = Quaternion.Euler(10f, 20f, 30f);
            source.localScale = new Vector3(2f, 3f, 4f);
            constraint.Sources.Add(new ConstraintSource(source));
            ConstraintActivator.Activate(constraint);
            Assert.IsFalse(HasNoOffset(constraint), "After Activate:");
            Undo.IncrementCurrentGroup();
            constraint.Active = constraint.Locked = false;
            ConstraintActivator.ZeroOffsets(constraint);
            Assert.IsTrue(HasNoOffset(constraint));
            Assert.IsTrue(constraint.Active && constraint.Locked && ActivationCheck.IsActivated(constraint));
            if (constraint is YaspParentConstraint parent) Assert.AreEqual(new Vector3(1f, 2f, 3f), parent.RestPosition);
            Undo.PerformUndo();
            Assert.IsFalse(HasNoOffset(constraint), "After undo:");
        }

        // Blue with Activate until it was clicked, then as grey as the others with another text. All at once for several constraints, and as
        // long as one of them needs it.
        [Test]
        public void TheButtonShowsWhetherItWasClicked()
        {
            YaspConstraint hat = NewComponent<YaspParentConstraint>(), scarf = NewComponent<YaspParentConstraint>();
            Transform head = New("Head");
            head.localPosition = Vector3.up;
            hat.Sources.Add(new ConstraintSource(head));
            scarf.Sources.Add(new ConstraintSource(head));
            AssertActivated(false, hat);

            var editor = (YaspConstraintEditor)Track(UnityEditor.Editor.CreateEditor(hat));
            editor.CreateInspectorGUI();
            editor.Activate();
            AssertActivated(true, hat);
            AssertActivated(false, hat, scarf);
            Undo.PerformUndo();
            AssertActivated(false, hat);

            editor = (YaspConstraintEditor)Track(UnityEditor.Editor.CreateEditor(new Object[] { hat, scarf }));
            editor.CreateInspectorGUI();
            editor.ZeroOffsets();
            AssertActivated(true, hat, scarf);
            scarf.Sources.Add(new ConstraintSource(New("Neck")));
            AssertActivated(false, hat, scarf);
            AssertActivated(true, hat);
            Undo.PerformUndo();
            AssertActivated(false, hat);
        }

        // Only when Options is closed does the title say it, as the field is in there. Its row is always as high.
        [Test]
        public void ClosedOptionsSayWhichOtherObjectMoves()
        {
            YaspConstraint own = NewComponent<YaspParentConstraint>(), other = NewComponent<YaspParentConstraint>();
            Transform head = New("Head");
            Assert.AreEqual("", Options(Open(own)).Summary);
            own.ConstrainedObject = own.transform;
            Assert.AreEqual("", Options(Open(own)).Summary, "Its own object:");
            other.ConstrainedObject = head;
            Assert.AreEqual("Constrained Object: Head", Options(Open(other)).Summary);
            Assert.AreEqual("Constrained Object: —", Options(Open(own, other)).Summary);
            own.ConstrainedObject = head;
            Assert.AreEqual("Constrained Object: Head", Options(Open(own, other)).Summary);
            Object.DestroyImmediate(head.gameObject);
            Assert.AreEqual("Constrained Object: Missing", Options(Open(other)).Summary);
        }

        [Test]
        public void MovingTheObjectToSourcesCanBeUndone()
        {
            var constraint = NewComponent<YaspParentConstraint>();
            Transform head = New("Head");
            for (int i = 0; i < ConstraintSources.FieldCount; i++) constraint.Sources.Add(new ConstraintSource(New("Source")));
            constraint.ConstrainedObject = head;
            SourcesFix.Apply(constraint);
            Assert.IsNull(constraint.ConstrainedObject);
            Assert.AreEqual(ConstraintSources.FieldCount + 1, constraint.Sources.Count);
            Assert.AreSame(head, constraint.Sources[ConstraintSources.FieldCount].Transform);
            Undo.PerformUndo();
            Assert.AreSame(head, constraint.ConstrainedObject);
            Assert.AreEqual(ConstraintSources.FieldCount, constraint.Sources.Count);
        }

        // The slider shows the nearest weight that it has. InspectorLookTests changes it while it is shown.
        [TestCase(0.5f, 0.5f)]
        [TestCase(-0.5f, 0f)]
        [TestCase(1.5f, 1f)]
        public void AnyWeightCanBeShown(float weight, float shown)
        {
            var constraint = NewComponent<YaspPositionConstraint>();
            constraint.Weight = weight;
            var field = Field(Open(constraint), "weight") as OpenSlider;
            Assert.IsNotNull(field);
            field.SetValueWithoutNotify(weight);
            Assert.AreEqual((weight, shown, weight), (field.value, field.Q<Slider>().value, field.Q<FloatField>().value));
            Assert.AreEqual((0f, 1f), (field.Q<Slider>().lowValue, field.Q<Slider>().highValue));
            Assert.AreEqual(weight, constraint.Weight);
        }

        // Numbers that their setters keep in a range: parts of the whole way, like the weight of a constraint, and seconds.
        [TestCase(typeof(YaspWind), "strength", 1f)]
        [TestCase(typeof(YaspWind), "turbulence", 1f)]
        [TestCase(typeof(YaspChain), "settings.grabFollow", 1f)]
        [TestCase(typeof(YaspPreset), "settings.grabFollow", 1f)]
        [TestCase(typeof(YaspChain), "settleSeconds", 10f)]
        public void PartsHaveSliders(Type type, string path, float max)
        {
            var slider = Field(Open(Create(type)), path) as Slider;
            Assert.IsNotNull(slider);
            Assert.AreEqual(0f, slider.lowValue);
            Assert.AreEqual(max, slider.highValue);
        }

        // Like the other components, it has no Script row.
        [Test]
        public void MouseGrabberShowsOnlyItsSetting()
        {
            var grabber = New("Camera").gameObject.AddComponent<YaspMouseGrabber>();
            CollectionAssert.AreEqual(new[] { "ignoreUI" }, BoundFields(Open(grabber)).Select(PathOf));
        }

        // The first hint in a few words, on the row of Preview. Above the fields, which come after the row whether there are hints or not.
        [Test]
        public void HintsAreOnTheTopRow()
        {
            // Without bones below it, it can't move anything.
            VisualElement inspector = Open(NewComponent<YaspChain>());
            var hints = inspector.Q<SetupHints>();
            Assert.AreSame(hints, inspector[0]);
            VisualElement row = hints.Q(className: "yasp-hints__row");
            Assert.AreSame(row, hints.Line.parent);
            Assert.AreSame(row, inspector.Q<PreviewButton>().parent);
            Assert.AreEqual(UiText.NothingToMoveShort, hints.ShortText);
            Assert.AreEqual("", hints.MoreText);
            Assert.AreEqual(UiText.NothingToMove, hints.Line.tooltip);
            Assert.AreEqual(Visibility.Visible, hints.Line.style.visibility.value);
            Assert.IsFalse(hints.IsOpen);
            VisualElement fields = Field(inspector, "root");
            while (fields.parent != inspector) fields = fields.parent;
            Assert.Greater(inspector.IndexOf(fields), inspector.IndexOf(hints));
        }

        // Below a list of YASP Manager, whose rows show the problems with ⚠, the Inspector has no row for hints, so it doesn't start
        // with an empty one. Data of a newer version still says so there, which doesn't come and go.
        [Test]
        public void InTheYaspManagerTheListShowsTheProblems(
            [Values(typeof(YaspChain), typeof(YaspCollider), typeof(YaspParentConstraint))] Type type, [Values] bool isNewer)
        {
            // A chain without bones, a collider that nothing uses, and a constraint whose source was deleted.
            var component = (YaspComponent)New(type.Name).gameObject.AddComponent(type);
            if (component is YaspConstraint constraint)
            {
                Transform source = New("Source");
                constraint.Sources.Add(new ConstraintSource(source, 1f));
                Object.DestroyImmediate(source.gameObject);
            }
            Assert.IsNotEmpty(SetupCheck.Run(new[] { component }));
            if (isNewer) ((IVersionedData)component).DataVersion = 99;
            var editor = (YaspEditor)Track(UnityEditor.Editor.CreateEditor(component));
            editor.IsInManager = true;
            VisualElement inspector = editor.CreateInspectorGUI();
            var hints = inspector.Q<SetupHints>();
            if (!isNewer)
            {
                Assert.IsNull(hints);
                Assert.AreEqual(1, inspector.childCount);
                return;
            }
            Assert.AreSame(hints, inspector[0]);
            CollectionAssert.AreEqual(new[] { UiText.NewerVersion }, hints.Texts);
        }

        // The line is hidden but keeps its room, so that nothing moves.
        [Test]
        public void WithoutHintsTheRowStays()
        {
            YaspChain chain = NewLine(New("Character"), "A", "B")[0].gameObject.AddComponent<YaspChain>();
            chain.Radius = 0.1f;
            var hints = Open(chain).Q<SetupHints>();
            Assert.IsNotNull(hints);
            CollectionAssert.IsEmpty(hints.Texts);
            Assert.AreEqual(Visibility.Hidden, hints.Line.style.visibility.value);
            // Components that can't have problems have no row, except when a newer version saved them.
            Assert.IsNull(Open(Create(typeof(YaspWind))).Q<SetupHints>());
        }

        // More than one: the first one and how many more; a click on the line lists all of them in full, with their buttons.
        [Test]
        public void ClickingTheLineListsAllHints()
        {
            // A collider of its list was deleted, and it has no radius for the other one.
            YaspChain chain = NewLine(New("Character"), "A", "B")[0].gameObject.AddComponent<YaspChain>();
            YaspCollider gone = NewComponent<YaspCollider>("Gone");
            chain.Colliders = new[] { gone, NewComponent<YaspCollider>("Head") };
            Object.DestroyImmediate(gone.gameObject);
            List<SetupHint> found = SetupCheck.Run(new[] { chain });
            Assert.GreaterOrEqual(found.Count, 2);

            var hints = Open(chain).Q<SetupHints>();
            Assert.AreEqual(found[0].Short, hints.ShortText);
            Assert.AreEqual($"+{found.Count - 1}", hints.MoreText);
            Assert.AreEqual(string.Join("\n", found.Select(hint => hint.Text)), hints.Line.tooltip);
            VisualElement list = hints.Q(className: "yasp-hints__list");
            CollectionAssert.AreEqual(found.Select(hint => hint.Text), list.Query<Label>(className: "yasp-hints__text").ToList().Select(label => label.text));
            Assert.AreEqual(UiText.SetRadiusTooltip, FixButton(hints, UiText.SetRadius).tooltip);
            Assert.IsFalse(hints.IsOpen);
            Assert.IsFalse(YaspUI.IsShown(list));
            hints.IsOpen = true;
            Assert.IsTrue(YaspUI.IsShown(list));
            hints.IsOpen = false;
            Assert.IsFalse(YaspUI.IsShown(list));
        }

        // When the last one goes, the list closes, so that the next one doesn't push the fields down.
        [Test]
        public void TheListClosesWhenNoHintIsLeft()
        {
            YaspChain chain = NewComponent<YaspChain>();
            var hints = Open(chain).Q<SetupHints>();
            hints.IsOpen = true;
            NewLine(chain.transform, "A", "B");
            chain.Radius = 0.1f;
            hints.Check();
            CollectionAssert.IsEmpty(hints.Texts);
            Assert.IsFalse(hints.IsOpen);
            Assert.AreEqual(Visibility.Hidden, hints.Line.style.visibility.value);
        }

        // Before the problems, also when setup hints are switched off. The line already says all of it, so without a problem it doesn't open.
        [Test]
        public void APauseOfThePreviewComesBeforeTheHints([Values] bool hasProblem, [Values] bool showsHints)
        {
            YaspChain chain = NewLine(New("Character"), "A", "B")[0].gameObject.AddComponent<YaspChain>();
            chain.Colliders = new[] { NewComponent<YaspCollider>("Head") };
            chain.Radius = hasProblem ? 0f : 0.1f;
            UserOptions.ShowSetupHints = showsHints;
            hasProblem &= showsHints;
            var hints = Open(chain).Q<SetupHints>();
            string[] before = hints.Texts.ToArray();
            Assert.AreEqual(hasProblem ? 1 : 0, before.Length);
            string text = UiText.PreviewPausedBy("Pose Tool");
            using (YaspPreview.Pause("Pose Tool"))
            {
                hints.Check();
                Assert.AreEqual(text, hints.ShortText);
                CollectionAssert.AreEqual(new[] { text }.Concat(before), hints.Texts);
                Assert.AreEqual(hasProblem ? "+1" : "", hints.MoreText);
                Assert.AreEqual(string.Join("\n", hints.Texts), hints.Line.tooltip);
                Assert.AreEqual(Visibility.Visible, hints.Line.style.visibility.value);
                hints.IsOpen = true;
                Assert.AreEqual(hasProblem, hints.IsOpen);
                // An Inspector that is opened meanwhile.
                Assert.AreEqual(text, Open(chain).Q<SetupHints>().ShortText);
            }
            hints.Check();
            CollectionAssert.AreEqual(before, hints.Texts);
            Assert.AreEqual(hasProblem, hints.IsOpen);

            using (YaspPreview.Pause("Pose Tool", New("Other"))) CollectionAssert.AreEqual(before, Hints(Open(chain)));
        }

        // Each hint has a few words for the top row, which say what is wrong. The whole text also says what to do.
        [Test]
        public void EveryHintHasAShortText()
        {
            const string name = "Hair";
            var pairs = new[]
            {
                (UiText.NewerVersion, UiText.NewerVersionShort), (UiText.NoController, UiText.NoControllerShort),
                (UiText.AnimatorIsOff, UiText.AnimatorIsOffShort), (UiText.MissingRoot, UiText.MissingRootShort),
                (UiText.MissingObject, UiText.MissingObjectShort), (UiText.MissingSource, UiText.MissingSourceShort),
                (UiText.MissingCollider, UiText.MissingColliderShort), (UiText.NothingToMove, UiText.NothingToMoveShort),
                (UiText.IgnoredRoot, UiText.IgnoredRootShort), (UiText.NoRadius, UiText.NoRadiusShort),
                (UiText.NoRadiusForGlobals, UiText.NoRadiusForGlobalsShort), (UiText.Loop, UiText.LoopShort), (UiText.OwnLoop, UiText.OwnLoopShort),
                (UiText.UnusedCollider, UiText.UnusedColliderShort), (UiText.SharedObject(name), UiText.SharedObjectShort(name)),
                (UiText.SmoothedOver(name), UiText.SmoothedOverShort(name)), (UiText.OutsideRoot(name), UiText.OutsideRootShort(name)),
                (UiText.InvalidPose(name), UiText.InvalidPoseShort(name)), (UiText.MissingParameter(name), UiText.MissingParameterShort(name)),
                (UiText.MissingBool(name), UiText.MissingParameterShort(name)), (UiText.NotAFloat(name), UiText.NotAFloatShort(name)),
                (UiText.NotABool(name), UiText.NotABoolShort(name)),
                (UiText.NotActivated, UiText.NotActivatedShort), (UiText.NothingToFollow(name), UiText.NothingToFollowShort)
            };
            foreach ((string full, string shortText) in pairs)
            {
                Assert.IsNotEmpty(shortText, full);
                Assert.Less(shortText.Length, full.Length, full);
                Assert.LessOrEqual(shortText.Length, 40, shortText);
            }
            Assert.AreEqual(UiText.NothingToMoveShort, SetupCheck.Run(new[] { NewComponent<YaspChain>() }).Single().Short);
        }

        [Test]
        public void HintsCanBeSwitchedOff()
        {
            // Without bones below it, it can't move anything.
            YaspChain chain = NewComponent<YaspChain>();
            CollectionAssert.AreEqual(new[] { UiText.NothingToMove }, Hints(Open(chain)));
            UserOptions.ShowSetupHints = false;
            CollectionAssert.IsEmpty(Hints(Open(chain)));
        }

        [Test]
        public void SettingTheRadiusRemovesTheHintAndCanBeUndone()
        {
            YaspChain plain = NewChainWithCollider(), curved = NewChainWithCollider();
            curved.Radius = new CurveValue(0.1f, AnimationCurve.Constant(0f, 1f, 0f));
            Assert.IsNotNull(FixButton(Open(plain, curved), UiText.SetRadius));
            SetupCheck.Run(new[] { plain, curved }).Single().Fixes.Single().Apply();
            Assert.AreEqual(0.2f, plain.Radius.Value);
            Assert.AreEqual(0.2f, curved.Radius.Value);
            Assert.IsFalse(curved.Radius.UseCurve);
            CollectionAssert.IsEmpty(Hints(Open(plain, curved)));
            Undo.PerformUndo();
            Assert.AreEqual(0f, plain.Radius.Value);
            Assert.AreEqual(0.1f, curved.Radius.Value);
            Assert.IsTrue(curved.Radius.UseCurve);
        }

        [Test]
        public void SettingTheTipRemovesTheHintAndCanBeUndone()
        {
            Transform head = New("Head");
            YaspChain left = New("Left", head).gameObject.AddComponent<YaspChain>(), right = New("Right", head).gameObject.AddComponent<YaspChain>();
            Assert.IsNull(FixButton(Open(left, right), UiText.SetTipOffset), "In the same place as the head:");
            left.transform.localPosition = new Vector3(-0.1f, 0f, 0f);
            right.transform.localPosition = new Vector3(0.1f, 0f, 0f);
            Assert.AreEqual(UiText.SetTipOffsetTooltip, FixButton(Open(left, right), UiText.SetTipOffset).tooltip);
            SetupCheck.Run(new[] { left, right }).Single().Fixes.Single().Apply();
            Assert.AreEqual(new Vector3(-0.1f, 0f, 0f), left.TipOffset);
            Assert.AreEqual(new Vector3(0.1f, 0f, 0f), right.TipOffset);
            CollectionAssert.IsEmpty(Hints(Open(left, right)));
            Undo.PerformUndo();
            Assert.AreEqual(Vector3.zero, left.TipOffset);
            Assert.AreEqual(Vector3.zero, right.TipOffset);
        }

        private void AssertActivated(bool expected, params YaspConstraint[] constraints)
        {
            Button button = Open(constraints).Q<Button>("activate");
            Assert.AreEqual(expected ? UiText.ActivateAgain : UiText.Activate, button.text);
            Assert.AreEqual(expected, !button.ClassListContains("yasp-primary"));
        }

        private static bool HasNoOffset(YaspConstraint constraint) =>
            ConstraintSettingsReader.Read(constraint).Offset.Equals(LocalPose.Identity) &&
            constraint.Sources.All(source => source.PositionOffset == Vector3.zero && source.RotationOffsetDegrees == Vector3.zero);

        private YaspChain NewChainWithCollider()
        {
            YaspChain chain = NewLine(New("Character"), "A", "B")[0].gameObject.AddComponent<YaspChain>();
            chain.Colliders = new[] { NewComponent<YaspCollider>() };
            return chain;
        }

        private Object Create(Type type) => typeof(Component).IsAssignableFrom(type)
            ? New(type.Name).gameObject.AddComponent(type)
            : Track(ScriptableObject.CreateInstance(type));

        private VisualElement Open(params Object[] targets) => Track(UnityEditor.Editor.CreateEditor(targets)).CreateInspectorGUI();

        private static VisualElement Field(VisualElement inspector, string path) => BoundFields(inspector).First(field => PathOf(field) == path);

        private static IEnumerable<VisualElement> BoundFields(VisualElement inspector) =>
            inspector.Query<VisualElement>().ToList().Where(element => !string.IsNullOrEmpty(PathOf(element)));

        // Without the parts of a field that have a path of their own.
        private static List<string> FieldsInOrder(VisualElement inspector)
        {
            var paths = new List<string>();
            foreach (string path in BoundFields(inspector).Select(PathOf))
                if (!paths.Any(outer => path.StartsWith(outer + ".", StringComparison.Ordinal))) paths.Add(path);
            return paths;
        }

        private static Section Options(VisualElement inspector) => inspector.Query<Section>().Where(section => section.text == UiText.Options).First();

        // The paths of the fields in a section, divided where a thin line is.
        private static List<List<string>> Groups(Section section)
        {
            var groups = new List<List<string>> { new List<string>() };
            foreach (VisualElement child in section.contentContainer.Children())
            {
                if (child.ClassListContains("yasp-group-line")) groups.Add(new List<string>());
                else groups[groups.Count - 1].Add(PathOf(child));
            }
            return groups;
        }

        // Not all of them derive from BindableElement.
        private static string PathOf(VisualElement element) => (element as IBindable)?.bindingPath;

        // Below the text of a hint. Null if there is none.
        private static Button FixButton(VisualElement inspector, string name) =>
            inspector.Query<Button>().Where(button => button.text == name).ToList().SingleOrDefault();

        // In the top row.
        private static List<string> Hints(VisualElement inspector) => inspector.Q<SetupHints>()?.Texts.ToList() ?? new List<string>();
    }
}
