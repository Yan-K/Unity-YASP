using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    // Uses nothing that only exists in Unity itself, so this also runs outside of it.
    public class SetupCheckTests : SceneFixture
    {
        private Transform[] _bones;

        [Test]
        public void ChainsAndConstraintsThatGetAlongHaveNoHints()
        {
            YaspChain chain = Chain(Bones[0]);
            YaspCollider collider = NewOn<YaspCollider>(New("Head", Root));
            chain.Colliders = new[] { collider };
            chain.Radius = 0.1f;
            YaspConstraint hat = Follow<YaspParentConstraint>(New("Hat", Root), Bones[1]);
            hat.transform.position = Bones[1].position;
            Assert.AreEqual("", Hints(chain, collider, hat));
        }

        // Often on purpose. The documentation says that the constraint runs first.
        [Test]
        public void ABoneWithPhysicsAndAConstraintIsNotPointedOut()
        {
            YaspChain chain = Chain(Bones[0]);
            YaspConstraint constraint = Follow<YaspRotationConstraint>(Bones[1], New("Hand", Root));
            Assert.AreEqual("", Hints(chain));
            Assert.AreEqual("", Hints(constraint));
            Assert.AreEqual("", Hints(chain, constraint));
            // Also when the constraint has Smoothing or Object Is Animated.
            constraint.SmoothingSeconds = 1f;
            constraint.ObjectIsAnimated = true;
            Assert.AreEqual("", Hints(chain, constraint));
        }

        [Test]
        public void TwoConstraintsOrTwoChainsOnOneBoneArePointedOut()
        {
            Transform hand = New("Hand", Root);
            YaspConstraint turn = Follow<YaspRotationConstraint>(Bones[0], hand), aim = Follow<YaspAimConstraint>(Bones[0], hand);
            Assert.AreEqual(UiText.SharedObject("A") + " [A (Aim Constraint)]", Hints(turn));
            turn.SmoothingSeconds = 1f;
            Assert.AreEqual(UiText.SharedObject("A") + " [A (Aim Constraint)]", Hints(turn));
            aim.SmoothingSeconds = 1f;
            Assert.AreEqual(UiText.SmoothedOver("A") + " [A (Aim Constraint)]", Hints(turn));
            turn.ObjectIsAnimated = true;
            Assert.AreEqual(UiText.SmoothedOver("A") + " [A (Aim Constraint)]", Hints(turn));
            // Often on purpose. The documentation says that the lower one blends with the other one.
            aim.ObjectIsAnimated = true;
            Assert.AreEqual("", Hints(turn));
            Object.DestroyImmediate(turn);
            Object.DestroyImmediate(aim);
            YaspChain chain = Chain(Bones[0]), twin = Chain(Bones[0]);
            Assert.AreEqual(UiText.SharedObject("A") + " [A (Chain)]", Hints(chain));
        }

        [Test]
        public void AScaleConstraintOnABoneWithPhysicsIsFine()
        {
            YaspChain chain = Chain(Bones[0]);
            YaspConstraint constraint = Follow<YaspScaleConstraint>(Bones[1], New("Hand", Root));
            Assert.AreEqual("", Hints(chain, constraint));
        }

        [Test]
        public void ComponentsInACircleListTheOthers()
        {
            Transform a = New("Left", Root), b = New("Right", Root), c = New("Middle", Root);
            YaspConstraint first = Follow<YaspPositionConstraint>(a, b);
            YaspConstraint second = Follow<YaspPositionConstraint>(b, c);
            Follow<YaspAimConstraint>(c, a);
            YaspConstraint outside = Follow<YaspPositionConstraint>(New("Outside", Root), a);
            string text = Hints(first);
            StringAssert.StartsWith(UiText.Loop, text);
            StringAssert.Contains("Right (Position Constraint)", text);
            StringAssert.Contains("Middle (Aim Constraint)", text);
            StringAssert.DoesNotContain("Left", text);
            StringAssert.Contains("Left (Position Constraint)", Hints(first, second));
            Assert.AreEqual("", Hints(outside));
        }

        [Test]
        public void EveryCircleOnlyListsItsOwnComponents()
        {
            Follow<YaspPositionConstraint>(New("Before", Root), New("Still", Root));
            Transform a = New("A1", Root), b = New("A2", Root), c = New("B1", Root), d = New("B2", Root);
            YaspConstraint first = Follow<YaspPositionConstraint>(a, b);
            Follow<YaspPositionConstraint>(b, a);
            YaspConstraint second = Follow<YaspPositionConstraint>(c, d);
            Follow<YaspPositionConstraint>(d, c);
            Assert.AreEqual(UiText.Loop + " [A2 (Position Constraint)]", Hints(first));
            Assert.AreEqual(UiText.Loop + " [B2 (Position Constraint)]", Hints(second));
        }

        // The driver simulates them together then, so one of them is a frame late as within one character.
        [Test]
        public void CirclesThroughOtherCharactersArePointedOut()
        {
            Transform left = New("Left", Root), right = New("Right", New("Second")), middle = New("Middle", New("Third"));
            YaspConstraint first = Follow<YaspPositionConstraint>(left, right), second = Follow<YaspPositionConstraint>(right, middle);
            Assert.AreEqual("", Hints(first, second), "Not a circle yet:");
            YaspConstraint third = Follow<YaspAimConstraint>(middle, left);
            foreach (YaspConstraint checkedOne in new[] { first, second, third })
            {
                string text = Hints(checkedOne);
                StringAssert.StartsWith(UiText.Loop, text);
                Assert.AreEqual(checkedOne != first, text.Contains("Left (Position Constraint)"), text);
                Assert.AreEqual(checkedOne != second, text.Contains("Right (Position Constraint)"), text);
                Assert.AreEqual(checkedOne != third, text.Contains("Middle (Aim Constraint)"), text);
            }
            // Once, also with several characters selected.
            Assert.AreEqual(1, SetupCheck.Run(new YaspComponent[] { first, second, third }).Count);
            Assert.AreEqual("", Hints(Follow<YaspPositionConstraint>(New("Outside", New("Fourth")), left)));
        }

        [Test]
        public void ACircleThroughAColliderOfAnotherCharacterIsPointedOut()
        {
            YaspChain chain = Chain(Bones[0]);
            chain.Radius = 0.1f;
            Transform hand = New("Hand", New("Second"));
            YaspCollider collider = NewOn<YaspCollider>(New("Palm", hand));
            chain.Colliders = new[] { collider };
            Assert.AreEqual("", Hints(chain), "Nothing moves the hand:");
            YaspConstraint grip = Follow<YaspPositionConstraint>(hand, Bones[1]);
            Assert.AreEqual(UiText.Loop + " [Hand (Position Constraint)]", Hints(chain));
            Assert.AreEqual(UiText.Loop + " [A (Chain)]", Hints(grip));
        }

        // What a component moves counts, not where it is.
        [Test]
        public void ACircleOfComponentsOnAnotherCharacterIsPointedOut()
        {
            Transform left = New("Left", Root), right = New("Right", New("Second"));
            Follow<YaspPositionConstraint>(left, right);
            YaspConstraint second = NewOn<YaspPositionConstraint>(New("Control", New("Third")));
            second.ConstrainedObject = right;
            second.Sources.Add(new ConstraintSource(left));
            ConstraintActivator.Activate(second);
            StringAssert.Contains(UiText.Loop, Hints(second));
        }

        [Test]
        public void FollowingAnOwnChildIsACircleToo() =>
            Assert.AreEqual(UiText.OwnLoop, Hints(Follow<YaspPositionConstraint>(Bones[0], Bones[2])));

        [Test]
        public void TheUpObjectCountsForCircles()
        {
            YaspAimConstraint constraint = Follow<YaspAimConstraint>(Bones[0], New("Target", Root));
            constraint.UpObject = Bones[2];
            ConstraintActivator.Activate(constraint);
            Assert.AreEqual("", Hints(constraint));
            constraint.UpMode = AimUpMode.TowardObject;
            Assert.AreEqual(UiText.OwnLoop, Hints(constraint));
        }

        [Test]
        public void DeletedObjectsArePointedOut()
        {
            YaspConstraint constraint = Follow<YaspPositionConstraint>(New("Hat", Root), New("Head", Root));
            constraint.ConstrainedObject = New("Target", Root);
            YaspCollider collider = NewOn<YaspCollider>(New("Unused", Root));
            // Not about a collider that nothing uses.
            collider.IsGlobal = true;
            collider.Root = New("Hand", Root);
            Assert.AreEqual("", Hints(constraint, collider));
            Object.DestroyImmediate(constraint.ConstrainedObject.gameObject);
            Object.DestroyImmediate(collider.Root.gameObject);
            Assert.AreEqual(UiText.MissingObject, Hints(constraint));
            Assert.AreEqual(UiText.MissingRoot, Hints(collider));
        }

        [Test]
        public void OnlyDeletedEntriesOfListsArePointedOut()
        {
            YaspConstraint constraint = Follow<YaspPositionConstraint>(New("Hat", Root), null);
            YaspChain chain = Chain(Bones[0]);
            chain.Colliders = new YaspCollider[] { null };
            Assert.AreEqual("", Hints(constraint, chain));

            Transform source = New("Head", Root);
            constraint.Sources.Add(new ConstraintSource(source));
            YaspCollider collider = NewOn<YaspCollider>(New("Hand", Root));
            chain.Colliders = new[] { null, collider };
            Object.DestroyImmediate(source.gameObject);
            Object.DestroyImmediate(collider.gameObject);
            Assert.AreEqual(UiText.MissingSource, Hints(constraint));
            Assert.AreEqual(UiText.MissingCollider, Hints(chain));
        }

        [Test]
        public void AChainWithoutLengthNeedsATip()
        {
            YaspChain chain = Chain(New("Earring", Root));
            Assert.AreEqual(UiText.NothingToMove, Hints(chain));
            chain.TipOffset = Vector3.down;
            Assert.AreEqual("", Hints(chain));
        }

        // As far again as from the parent, in the space of the bone.
        [Test]
        public void TheGuessedTipGoesOnFromTheParent()
        {
            Transform earring = New("Earring", Bones[2]);
            YaspChain chain = Chain(earring);
            Bones[1].localScale = new Vector3(2f, 3f, 0.5f);
            Bones[2].localRotation = quaternion.EulerXYZ(1f, 2f, 3f);
            earring.localPosition = new Vector3(0.3f, 0f, -0.4f);
            earring.localRotation = quaternion.RotateX(math.radians(90f));
            earring.localScale = new Vector3(0.5f, 2f, 1f);
            Fix(UiText.SetTipOffset, chain);
            AssertClose(new Vector3(0.6f, -0.2f, 0f), chain.TipOffset);
            AssertClose(earring.position - Bones[2].position, earring.TransformPoint(chain.TipOffset) - earring.position);
            Assert.AreEqual("", Hints(chain));
        }

        [TestCase(0.123456f, 0.12f)]
        [TestCase(0.0056789f, 0.0057f)]
        [TestCase(12.34f, 12f)]
        public void TheGuessedTipIsNiceToRead(float distance, float expected)
        {
            Transform earring = New("Earring", Root);
            YaspChain chain = Chain(earring);
            earring.localPosition = new Vector3(-distance * 0.003f, distance, distance * 1e-7f);
            Fix(UiText.SetTipOffset, chain);
            Assert.AreEqual(expected, chain.TipOffset.y);
            Assert.AreEqual(0f, chain.TipOffset.z);
            Assert.AreEqual(float.PositiveInfinity, 1f / chain.TipOffset.x, "Not -0:");
        }

        // The text stays, without a button.
        [Test]
        public void TheTipIsOnlyGuessedWhereTheParentSaysSomething()
        {
            YaspChain chain = Chain(New("Earring"));
            chain.transform.localPosition = Vector3.up;
            Assert.AreEqual(UiText.NothingToMove, Hints(chain));
            CollectionAssert.IsEmpty(SetupCheck.Run(new[] { chain }).Single().Fixes, "No parent:");
            chain.transform.SetParent(Root, false);
            chain.transform.localPosition = Vector3.zero;
            CollectionAssert.IsEmpty(SetupCheck.Run(new[] { chain }).Single().Fixes, "In the same place:");
            chain.transform.localPosition = Vector3.up;
            chain.transform.localScale = new Vector3(1f, 0f, 1f);
            CollectionAssert.IsEmpty(SetupCheck.Run(new[] { chain }).Single().Fixes, "Without size:");
            chain.transform.localScale = Vector3.one;
            Assert.AreEqual(1, SetupCheck.Run(new[] { chain }).Single().Fixes.Count);
        }

        // They share one Tip Offset. The first bone stays still, as it has two children, so it isn't one of them.
        [Test]
        public void BranchesGetTheAverageTipUnlessTheyDiffer()
        {
            YaspChain chain = Chain(New("Hips", Root));
            Transform left = New("Left", chain.transform), right = New("Right", chain.transform);
            left.localPosition = new Vector3(-0.1f, -0.4f, 0f);
            right.localPosition = new Vector3(0.1f, -0.6f, 0f);
            Assert.AreEqual(UiText.NothingToMove, Hints(chain));
            Fix(UiText.SetTipOffset, chain);
            AssertClose(new Vector3(0f, -0.5f, 0f), chain.TipOffset);
            Assert.AreEqual("", Hints(chain));

            chain.TipOffset = Vector3.zero;
            Transform up = New("Up", chain.transform);
            up.localPosition = new Vector3(0f, 1f, 0f);
            CollectionAssert.IsEmpty(SetupCheck.Run(new[] { chain }).Single().Fixes, "Opposite ways:");
            // One that is left out doesn't count.
            chain.Ignored = new[] { up };
            Fix(UiText.SetTipOffset, chain);
            AssertClose(new Vector3(0f, -0.5f, 0f), chain.TipOffset);
        }

        [Test]
        public void SeveralSelectedChainsGetTheirOwnTip()
        {
            YaspChain left = Chain(New("Left", Root)), right = Chain(New("Right", Root)), unknown = Chain(New("Unknown", Root));
            left.transform.localPosition = new Vector3(-0.1f, 0f, 0f);
            right.transform.localPosition = new Vector3(0.2f, 0f, 0f);
            Fix(UiText.SetTipOffset, left, right, unknown);
            AssertClose(new Vector3(-0.1f, 0f, 0f), left.TipOffset);
            AssertClose(new Vector3(0.2f, 0f, 0f), right.TipOffset);
            Assert.AreEqual(UiText.NothingToMove + " [Unknown (Chain)]", Hints(left, right, unknown));
        }

        // Not from where the preview has it at the moment.
        [Test]
        public void TheGuessedTipDoesNotDependOnThePreview()
        {
            Transform earring = New("Earring", Root), hand = New("Hand", Root);
            earring.localPosition = new Vector3(0f, -0.2f, 0f);
            hand.localPosition = new Vector3(3f, 0f, 0f);
            YaspChain chain = Chain(earring);
            Follow<YaspPositionConstraint>(earring, hand);
            CharacterPreview.instance.Show(Root);
            try
            {
                CharacterPreview.instance.Advance(1f / 60f);
                AssertClose(hand.position, earring.position);
                Fix(UiText.SetTipOffset, chain);
                AssertClose(new Vector3(0f, -0.2f, 0f), chain.TipOffset);
            }
            finally
            {
                CharacterPreview.instance.Stop();
            }
        }

        [Test]
        public void IgnoringTheFirstBoneSuggestsAnotherRoot()
        {
            YaspChain chain = Chain(Bones[0]);
            chain.Ignored = new[] { Bones[0] };
            Assert.AreEqual(UiText.IgnoredRoot, Hints(chain));
            // A tip wouldn't help.
            CollectionAssert.IsEmpty(SetupCheck.Run(new[] { chain }).Single().Fixes);
            chain.Root = Bones[1];
            Assert.AreEqual("", Hints(chain));
            chain.Ignored = new[] { Bones[1] };
            Assert.AreEqual(UiText.IgnoredRoot, Hints(chain));
            // Something can be ignored, but this isn't about the first bone.
            chain.Ignored = new[] { Bones[2] };
            Assert.AreEqual(UiText.NothingToMove, Hints(chain));
        }

        [TestCase(false)]
        [TestCase(true, ColliderShape.Sphere)]
        [TestCase(true, ColliderShape.Capsule)]
        [TestCase(false, ColliderShape.Plane)]
        [TestCase(true, ColliderShape.Plane, ColliderShape.Sphere)]
        public void ChainsNeedARadiusForEverythingButPlanes(bool isNeeded, params ColliderShape[] shapes)
        {
            YaspChain chain = Chain(Bones[0]);
            Collide(chain, shapes);
            Assert.AreEqual(isNeeded ? UiText.NoRadius : "", Hints(chain));
            chain.Radius = 0.01f;
            Assert.AreEqual("", Hints(chain));
        }

        // It also stops bones without a radius.
        [TestCase(ColliderShape.Sphere)]
        [TestCase(ColliderShape.Capsule)]
        public void KeepInsideNeedsNoRadius(ColliderShape shape)
        {
            YaspChain chain = Chain(Bones[0]);
            Collide(chain, shape);
            YaspCollider room = chain.Colliders[0];
            room.KeepInside = true;
            Assert.AreEqual("", Hints(chain));
            Collide(chain, ColliderShape.Sphere);
            chain.Colliders = new[] { room, chain.Colliders[0] };
            Assert.AreEqual(UiText.NoRadius, Hints(chain), "Another one stops them only with a radius:");

            chain.Colliders = null;
            room.IsGlobal = true;
            Assert.AreEqual("", Hints(chain), "Global:");
            room.KeepInside = false;
            Assert.AreEqual(UiText.NoRadiusForGlobals, Hints(chain));
        }

        // Nobody put those into the list, so the text says where they come from. They can belong to another character.
        [Test]
        public void GlobalCollidersAlsoNeedARadius([Values] bool isOfAnother)
        {
            YaspChain chain = Chain(Bones[0]);
            YaspCollider hand = NewOn<YaspCollider>(isOfAnother ? New("Hand", New("Another")) : New("Hand", Root));
            Assert.AreEqual("", Hints(chain), "Not global:");
            hand.IsGlobal = true;
            Assert.AreEqual(UiText.NoRadiusForGlobals, Hints(chain));
            Fix(UiText.SetRadius, chain);
            Assert.AreEqual(0.2f, chain.Radius.Value);
            Assert.AreEqual("", Hints(chain), "With a radius:");
            chain.Radius = 0f;

            chain.UseGlobalColliders = false;
            Assert.AreEqual("", Hints(chain), "The chain doesn't use them:");
            chain.UseGlobalColliders = true;
            hand.Shape = ColliderShape.Plane;
            Assert.AreEqual("", Hints(chain), "A plane:");
            hand.Shape = ColliderShape.Capsule;
            hand.enabled = false;
            Assert.AreEqual("", Hints(chain), "Switched off:");
            hand.enabled = true;
            hand.gameObject.SetActive(false);
            Assert.AreEqual("", Hints(chain), "The object is switched off:");
            hand.gameObject.SetActive(true);
            hand.Root = Bones[2];
            Assert.AreEqual("", Hints(chain), "On its own bone:");
            hand.Root = null;

            // One text is enough. The list is closer to the user.
            chain.Colliders = new[] { hand };
            Assert.AreEqual(UiText.NoRadius, Hints(chain), "Also in the list:");
        }

        // All chains share what was found in the scene, but not whether they collide with it.
        [Test]
        public void EveryChainHasItsOwnGlobalColliders()
        {
            YaspChain left = Chain(Bones[0]), second = Chain(NewLine(Root, "Second", "Second 2")[0]);
            Transform[] others = NewLine(New("Another"), "Right", "Right 2");
            YaspChain right = Chain(others[0]);
            YaspCollider hand = NewOn<YaspCollider>(Bones[2]);
            Assert.AreEqual("", Hints(left, second, right), "Not global:");
            hand.IsGlobal = true;
            Assert.AreEqual(UiText.NoRadiusForGlobals + " [Second (Chain), Right (Chain)]", Hints(left, second, right), "On a bone of the first one:");
            second.UseGlobalColliders = false;
            Assert.AreEqual(UiText.NoRadiusForGlobals + " [Right (Chain)]", Hints(left, second, right));
            NewOn<YaspCollider>(others[1]).IsGlobal = true;
            Assert.AreEqual(UiText.NoRadiusForGlobals + " [A (Chain), Right (Chain)]", Hints(left, second, right), "One on each character:");
        }

        [Test]
        public void ARadiusOnlyHasToBeSomewhereOnTheChain()
        {
            // Only one bone, so that each curve is 0 at one of its ends.
            YaspChain chain = Chain(Bones[1]);
            Collide(chain, ColliderShape.Sphere);
            chain.Radius = new CurveValue(0.1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            Assert.AreEqual("", Hints(chain));
            chain.Radius = new CurveValue(0.1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            Assert.AreEqual("", Hints(chain));
            chain.Radius = new CurveValue(0.1f, AnimationCurve.Constant(0f, 1f, 0f));
            Assert.AreEqual(UiText.NoRadius, Hints(chain));
            Fix(UiText.SetRadius, chain);
            Assert.IsFalse(chain.Radius.UseCurve);
            Assert.AreEqual("", Hints(chain));
            chain.Radius = new CurveValue(0f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            Fix(UiText.SetRadius, chain);
            Assert.IsTrue(chain.Radius.UseCurve);
            Assert.AreEqual("", Hints(chain));
        }

        // It can be in the animation.
        [Test]
        public void AnimatedSettingsCanHaveNoRadius()
        {
            YaspChain chain = Chain(Bones[0]);
            Collide(chain, ColliderShape.Sphere);
            chain.SettingsAreAnimated = true;
            Assert.AreEqual("", Hints(chain));
        }

        // The bones are 1 long. The first one is also 1 away from its parent, which doesn't count.
        [TestCase(0f, 1f, 0.2f)]
        [TestCase(0.5f, 1f, 0.17f)]
        [TestCase(0f, 0.01f, 0.2f)]
        public void TheSuggestedRadiusIsAFifthOfTheBones(float tip, float scale, float expected)
        {
            YaspChain chain = Chain(Bones[0]);
            chain.TipOffset = new Vector3(0f, tip, 0f);
            Bones[0].localPosition = new Vector3(0f, 7f, 0f);
            // The simulation scales the radius like the bones.
            Root.localScale = new Vector3(scale, scale, scale);
            Collide(chain, ColliderShape.Sphere);
            Fix(UiText.SetRadius, chain);
            Assert.AreEqual(expected, chain.Radius.Value);
        }

        [Test]
        public void BonesWithoutLengthNeedNoRadius()
        {
            YaspChain chain = Chain(Bones[1]);
            Bones[2].localPosition = Vector3.zero;
            Collide(chain, ColliderShape.Sphere);
            Assert.AreEqual("", Hints(chain));
        }

        [Test]
        public void SeveralSelectedChainsGetTheirRadiusTogether()
        {
            YaspChain left = Chain(Bones[0]), right = Chain(NewLine(Root, "Right", "Right 2")[0]);
            right.transform.GetChild(0).localPosition = new Vector3(0f, 0.5f, 0f);
            Collide(left, ColliderShape.Sphere);
            Collide(right, ColliderShape.Sphere);
            Assert.AreEqual(UiText.NoRadius + " [A (Chain), Right (Chain)]", Hints(left, right));
            Fix(UiText.SetRadius, right);
            Assert.AreEqual((0f, 0.1f), (left.Radius.Value, right.Radius.Value), "Only the selected one:");
            right.Radius = 0f;
            Fix(UiText.SetRadius, left, right);
            Assert.AreEqual((0.2f, 0.1f), (left.Radius.Value, right.Radius.Value));
        }

        // A deleted component stays in the hint until the next check, and the button still works for the others.
        [Test]
        public void AFixLeavesOutWhatWasDeleted()
        {
            YaspChain left = Chain(Bones[0]), right = Chain(NewLine(Root, "Right", "Right 2")[0]);
            Collide(left, ColliderShape.Sphere);
            Collide(right, ColliderShape.Sphere);
            SetupFix fix = SetupCheck.Run(new[] { left, right }).Single().Fixes.Single();
            Object.DestroyImmediate(left);
            fix.Apply();
            Assert.AreEqual(0.2f, right.Radius.Value);
        }

        // One button for each name, whatever the number of components.
        [Test]
        public void FixesWithTheSameNameAreOneButton()
        {
            var hint = new SetupHint("Text", "Short");
            CollectionAssert.IsEmpty(hint.Fixes);
            string done = "";
            hint.AddFix("Set", "Sets it", () => done += "a");
            hint.AddFix("Move", "Moves it", () => done += "b");
            hint.AddFix("Set", "Sets it", () => done += "c");
            CollectionAssert.AreEqual(new[] { "Set: Sets it", "Move: Moves it" }, hint.Fixes.Select(fix => $"{fix.Name}: {fix.Tooltip}"));
            hint.Fixes[0].Apply();
            Assert.AreEqual("ac", done);
            hint.Fixes[1].Apply();
            Assert.AreEqual("acb", done);
        }

        [Test]
        public void TheSameHintForSeveralSelectedComponentsIsShownOnce()
        {
            YaspChain left = Chain(New("Left", Root)), right = Chain(New("Right", Root));
            Chain(New("Not selected", Root));
            Assert.AreEqual(UiText.NothingToMove + " [Left (Chain), Right (Chain)]", Hints(left, right));
        }

        [Test]
        public void EveryComponentIsListedOnce()
        {
            Transform source = New("Head", Root);
            YaspConstraint left = Follow<YaspPositionConstraint>(New("Left", Root), source), right = Follow<YaspPositionConstraint>(New("Right", Root), source);
            left.Sources.Add(new ConstraintSource(source));
            Object.DestroyImmediate(source.gameObject);
            Assert.AreEqual(UiText.MissingSource + " [Left (Position Constraint), Right (Position Constraint)]", Hints(left, right));
        }

        // It works, but often the root is still the one from before the component was copied to this character.
        [Test]
        public void ControllingAnotherCharacterIsPointedOut()
        {
            YaspConstraint constraint = Follow<YaspPositionConstraint>(New("Hat", Root), New("Head", Root));
            constraint.ConstrainedObject = New("Stranger");
            Assert.AreEqual(UiText.OutsideRoot("Stranger") + " [Stranger]", Hints(constraint));
            CollectionAssert.IsEmpty(SetupCheck.Run(new[] { constraint }).Single().Fixes, "It follows something, so nothing is in the wrong field:");
            constraint.ConstrainedObject = null;
            Assert.AreEqual("", Hints(constraint));

            Transform another = New("Another"), settings = New("Settings", another);
            YaspChain chain = Chain(settings);
            YaspCollider collider = NewOn<YaspCollider>(settings);
            collider.IsGlobal = true;
            chain.Radius = 0.1f;
            chain.Root = collider.Root = Bones[0];
            Assert.AreEqual(UiText.OutsideRoot("A") + " [A]", Hints(chain));
            Assert.AreEqual(UiText.OutsideRoot("A") + " [A]", Hints(collider));
            Assert.AreEqual(UiText.OutsideRoot("A") + " [Settings (Chain), A, Settings (Collider)]", Hints(chain, collider));
            ((IVersionedData)chain).DataVersion = 99;
            Assert.AreEqual("", Hints(chain), "From a newer version:");
            ((IVersionedData)chain).DataVersion = 1;
            another.SetParent(Root, false);
            Assert.AreEqual("", Hints(chain, collider), "The same character:");
        }

        // All others are looked for where the object is.
        [Test]
        public void ComponentsThatControlAnotherCharacterHaveTheOtherHintsToo()
        {
            Transform another = New("Another"), head = New("Head", another), stranger = New("Stranger", Root);
            YaspConstraint constraint = Follow<YaspPositionConstraint>(New("Hat", another), head);
            constraint.ConstrainedObject = stranger;
            head.localPosition = Vector3.up;
            Assert.AreEqual(UiText.OutsideRoot("Stranger") + " [Stranger]\n" + UiText.NotActivated, Hints(constraint));
            Fix(UiText.Activate, constraint);
            Assert.AreEqual(UiText.OutsideRoot("Stranger") + " [Stranger]", Hints(constraint));

            // Nothing to follow: this one still has its button.
            constraint.Sources.Clear();
            Assert.AreEqual(UiText.OutsideRoot("Stranger") + " [Stranger]\n" + UiText.NothingToFollow("Stranger") + " [Stranger]", Hints(constraint));
            Fix(UiText.MoveToSources, constraint);
            Assert.AreSame(stranger, constraint.Sources.Single().Transform);
            Assert.IsNull(constraint.ConstrainedObject);

            // Copied from the other character, where the bones already have one.
            YaspChain original = Chain(Bones[0]), copy = Chain(New("Copy", another));
            copy.Root = Bones[0];
            YaspCollider ball = NewOn<YaspCollider>(New("Ball", another));
            copy.Colliders = new[] { ball };
            string sharing = UiText.SharedObject("A") + " [A (Chain)]";
            Assert.AreEqual(UiText.OutsideRoot("A") + " [A]\n" + sharing + "\n" + UiText.NoRadius, Hints(copy));
            Fix(UiText.SetRadius, copy);
            Assert.AreEqual(0.2f, copy.Radius.Value);
            Assert.AreEqual("", Hints(original), "Nothing is wrong with this one:");
        }

        // Also when the character that the checked one controls was already looked at with another one.
        [Test]
        public void CirclesOfComponentsElsewhereAreFoundWithSeveralSelected()
        {
            Transform left = New("Left", New("Second")), right = New("Right", left.parent);
            YaspConstraint first = Follow<YaspPositionConstraint>(New("Eye", Root), left);
            Follow<YaspPositionConstraint>(left, right);
            YaspConstraint elsewhere = NewOn<YaspPositionConstraint>(New("Control", New("Third")));
            elsewhere.ConstrainedObject = right;
            elsewhere.Sources.Add(new ConstraintSource(left));
            void AssertFound(params YaspComponent[] selected) => Assert.AreEqual(1, SetupCheck.Run(selected).Count(hint => hint.Text == UiText.Loop));
            AssertFound(elsewhere);
            AssertFound(first, elsewhere);
            AssertFound(elsewhere, first);
        }

        // It is easy to take Constrained Object for the object to follow.
        [Test]
        public void AnObjectToFollowCanBeInTheWrongField()
        {
            Transform head = New("Head", Root);
            YaspConstraint hat = NewOn<YaspParentConstraint>(New("Hat", Root)), scarf = Follow<YaspPositionConstraint>(New("Scarf", Root), null);
            Assert.AreEqual("", Hints(hat, scarf), "Nothing to follow yet:");
            hat.ConstrainedObject = hat.transform;
            Assert.AreEqual("", Hints(hat), "Its own object:");
            hat.ConstrainedObject = head;
            Assert.AreEqual(UiText.NothingToFollow("Head") + " [Head]", Hints(hat));
            scarf.ConstrainedObject = head;
            // One button for both. An empty source gets the object.
            Fix(UiText.MoveToSources, hat, scarf);
            foreach (YaspConstraint constraint in new[] { hat, scarf })
            {
                Assert.IsNull(constraint.ConstrainedObject);
                Assert.AreSame(head, constraint.Sources.Single().Transform);
                Assert.AreEqual(1f, constraint.Sources[0].Weight);
            }
            Assert.AreEqual("", Hints(hat, scarf));

            // It is on purpose if there is something to follow, or there was.
            hat.ConstrainedObject = New("Hand", Root);
            Assert.AreEqual("", Hints(hat));
            Object.DestroyImmediate(head.gameObject);
            Assert.AreEqual(UiText.MissingSource, Hints(hat));
        }

        [Test]
        public void AConstraintThatWouldJumpHasToBeActivated([ValueSource(nameof(ConstraintTypes))] System.Type type, [Values] bool staysInPlace)
        {
            YaspConstraint constraint = FarFromItsSource(type);
            Transform hat = constraint.transform, head = constraint.Sources[0].Transform;
            (Vector3 Position, Quaternion Rotation, Vector3 Scale) before = (hat.position, hat.rotation, hat.localScale);
            Assert.AreEqual(UiText.NotActivated, Hints(constraint));
            CollectionAssert.AreEqual(new[] { UiText.Activate, UiText.ZeroOffsets }, SetupCheck.Run(new[] { constraint }).Single().Fixes.Select(fix => fix.Name));
            Assert.IsFalse(ActivationCheck.IsActivated(constraint));

            Fix(staysInPlace ? UiText.Activate : UiText.ZeroOffsets, constraint);
            Assert.AreEqual("", Hints(constraint));
            Assert.IsTrue(ActivationCheck.IsActivated(constraint));
            Assert.AreEqual(!staysInPlace, ActivationCheck.Jumps(constraint));
            Assert.AreEqual(before, (hat.position, hat.rotation, hat.localScale), "It only moves when the constraint runs:");

            // The offsets are 0 again, so with another source nobody has said where it should go.
            if (staysInPlace) return;
            constraint.Sources[0] = new ConstraintSource(New("Hand", head));
            Assert.IsFalse(ActivationCheck.IsActivated(constraint));
            Assert.AreEqual(UiText.NotActivated, Hints(constraint));
        }

        [Test]
        public void AConstraintThatStaysOrIsMeantToMoveHasNoHint()
        {
            YaspConstraint constraint = FarFromItsSource(typeof(YaspParentConstraint));
            ConstraintSource source = constraint.Sources[0];
            void AssertQuiet(string why) => Assert.AreEqual("", Hints(constraint), why);

            constraint.Active = false;
            AssertQuiet("Not active:");
            constraint.Active = true;
            constraint.enabled = false;
            AssertQuiet("Switched off:");
            constraint.enabled = true;
            constraint.HoldInWorld = true;
            AssertQuiet("Holds still:");
            constraint.HoldInWorld = false;
            constraint.Weight = 0f;
            AssertQuiet("Without weight:");
            constraint.Weight = 1f;
            constraint.Sources[0] = new ConstraintSource(source.Transform, 0f);
            AssertQuiet("A source without weight:");
            constraint.Sources[0] = new ConstraintSource(source.Transform) { PositionOffset = Vector3.up };
            AssertQuiet("With an offset:");
            constraint.Sources[0] = source;
            // A little of the way is enough, however long it takes.
            constraint.Weight = 0.1f;
            constraint.SmoothingSeconds = 100f;
            constraint.gameObject.SetActive(false);
            Assert.AreEqual(UiText.NotActivated, Hints(constraint));
            // With less than all of the weight, it would go a part of the way to the rest pose.
            constraint.Weight = 1f;
            constraint.transform.SetPositionAndRotation(source.Transform.position, source.Transform.rotation);
            AssertQuiet("Already there:");
        }

        // In the scene it stands where Activate has seen it, but the preview shows it at its source.
        [Test]
        public void ThePreviewDoesNotChangeWhatWouldJump()
        {
            YaspConstraint constraint = FarFromItsSource(typeof(YaspPositionConstraint));
            Vector3 before = constraint.transform.position, there = constraint.Sources[0].Transform.position;
            CharacterPreview.instance.Show(constraint.transform.root);
            try
            {
                CharacterPreview.instance.Advance(1f / 60f);
                AssertClose(there, constraint.transform.position);
                Assert.AreEqual(UiText.NotActivated, Hints(constraint));
                AssertClose(there, constraint.transform.position);
                Fix(UiText.Activate, constraint);
                CharacterPreview.instance.Advance(1f / 60f);
                AssertClose(before, constraint.transform.position);
                Assert.AreEqual("", Hints(constraint));
            }
            finally
            {
                CharacterPreview.instance.Stop();
            }
        }

        // What the buttons were clicked for: the same sources in any order. Weights and what was deleted don't matter.
        [Test]
        public void OtherSourcesHaveToBeActivatedAgain()
        {
            Transform head = New("Head", Root), hand = New("Hand", Root);
            YaspConstraint constraint = NewOn<YaspPositionConstraint>(New("Hat", Root));
            ConstraintActivator.Activate(constraint);
            Assert.IsFalse(ActivationCheck.IsActivated(constraint), "Nothing to follow yet:");
            constraint.Sources.Add(new ConstraintSource(head));
            Assert.IsFalse(ActivationCheck.IsActivated(constraint));
            constraint.Sources.Add(new ConstraintSource(hand));
            constraint.Sources.Add(new ConstraintSource(null));
            ConstraintActivator.Activate(constraint);
            Assert.IsTrue(ActivationCheck.IsActivated(constraint));

            constraint.ConstrainedObject = New("Scarf", Root);
            Assert.IsFalse(ActivationCheck.IsActivated(constraint), "For another object:");
            constraint.ConstrainedObject = constraint.transform;
            Assert.IsTrue(ActivationCheck.IsActivated(constraint), "The same one, but assigned:");
            constraint.Sources[0] = new ConstraintSource(hand, 0.5f);
            Assert.IsFalse(ActivationCheck.IsActivated(constraint), "One of them twice:");
            constraint.Sources[1] = new ConstraintSource(head);
            Assert.IsTrue(ActivationCheck.IsActivated(constraint), "In another order:");
            constraint.Sources.Add(new ConstraintSource(New("Hip", Root)));
            Assert.IsFalse(ActivationCheck.IsActivated(constraint), "One more:");
            Object.DestroyImmediate(constraint.Sources[3].Transform.gameObject);
            Assert.IsTrue(ActivationCheck.IsActivated(constraint), "Which was deleted:");
            Object.DestroyImmediate(hand.gameObject);
            Assert.IsTrue(ActivationCheck.IsActivated(constraint), "One that it was activated for was deleted:");
        }

        // The Inspector says so itself, on top of everything.
        [Test]
        public void DataFromANewerVersionHasNoOtherHints()
        {
            YaspChain chain = Chain(New("Earring", Root));
            ((IVersionedData)chain).DataVersion = 99;
            Assert.AreEqual("", Hints(chain));
        }

        // Nothing collides with it. Any chain in the scene counts, also one of another character.
        [Test]
        public void AColliderThatNoChainUsesIsPointedOut()
        {
            YaspCollider head = NewOn<YaspCollider>(New("Head", Root));
            Assert.AreEqual(UiText.UnusedCollider, Hints(head));
            head.IsGlobal = true;
            Assert.AreEqual("", Hints(head), "Global:");
            head.IsGlobal = false;

            YaspChain other = Chain(New("Tail", New("Another")));
            other.Colliders = new[] { head };
            Assert.AreEqual("", Hints(head), "In the list of another character:");
            other.Colliders = new YaspCollider[] { null };
            Assert.AreEqual(UiText.UnusedCollider, Hints(head), "Taken out again:");
            other.enabled = false;
            other.Colliders = new[] { head };
            Assert.AreEqual("", Hints(head), "In the list of a chain that is switched off:");

            // Only about the checked ones, and once for several.
            YaspCollider left = NewOn<YaspCollider>(New("Left", Root)), right = NewOn<YaspCollider>(New("Right", Root));
            Assert.AreEqual(UiText.UnusedCollider + " [Left (Collider), Right (Collider)]", Hints(head, left, right));
            ((IVersionedData)right).DataVersion = 99;
            Assert.AreEqual(UiText.UnusedCollider + " [Left (Collider)]", Hints(head, left, right), "From a newer version:");
        }

        // Also for the Body tab of YASP Manager, which asks about the ones that it has placed.
        [Test]
        public void UnusedCollidersAreFoundOnEveryCharacter()
        {
            YaspCollider head = NewOn<YaspCollider>(New("Head", Root)), hand = NewOn<YaspCollider>(New("Hand", Root));
            Transform another = New("Another");
            YaspCollider hips = NewOn<YaspCollider>(New("Hips", another)), global = NewOn<YaspCollider>(New("Global", another));
            global.IsGlobal = true;
            var all = new[] { head, null, hand, hips, global };
            CollectionAssert.AreEqual(new[] { head, hand, hips }, SetupCheck.FindUnused(all));
            Chain(New("Tail", another)).Colliders = new[] { hand };
            CollectionAssert.AreEqual(new[] { head, hips }, SetupCheck.FindUnused(all));
            Chain(Bones[0]).Colliders = new[] { hips, head };
            CollectionAssert.IsEmpty(SetupCheck.FindUnused(all));
        }

        // For the lists of YASP Manager, which mark every component that has a problem: also the ones the links leave out.
        [Test]
        public void HintsSayWhichCheckedComponentsTheyAreAbout()
        {
            YaspChain earring = Chain(New("Earring", Root)), tail = Chain(Bones[0]);
            tail.Radius = 0.1f;
            YaspCollider unused = NewOn<YaspCollider>(New("Hand", Root));
            YaspConstraint first = Follow<YaspPositionConstraint>(New("Left", Root), New("Middle", Root));
            YaspConstraint second = Follow<YaspPositionConstraint>(first.transform, New("Right", Root));
            CollectionAssert.AreEqual(new YaspComponent[] { earring }, SetupCheck.Run(new[] { earring }).Single().Components);

            List<SetupHint> hints = SetupCheck.Run(new YaspComponent[] { earring, tail, unused, first });
            CollectionAssert.AreEqual(new YaspComponent[] { earring }, hints.Single(hint => hint.Text == UiText.NothingToMove).Components);
            CollectionAssert.AreEqual(new YaspComponent[] { unused }, hints.Single(hint => hint.Text == UiText.UnusedCollider).Components);
            // The other one isn't checked.
            CollectionAssert.AreEqual(new YaspComponent[] { first }, hints.Single(hint => hint.Text == UiText.SharedObject("Left")).Components);
            CollectionAssert.AreEquivalent(new YaspComponent[] { first, second },
                SetupCheck.Run(new[] { first, second }).Single(hint => hint.Text == UiText.SharedObject("Left")).Components);

            // A bone with values that aren't numbers: the chains that move it. Unity refuses them in the setters of one value, not in
            // SetLocalPositionAndRotation or in jobs, which also write bones.
            Bones[1].SetLocalPositionAndRotation(new Vector3(float.NaN, 0f, 0f), Bones[1].localRotation);
            CollectionAssert.AreEqual(new YaspComponent[] { tail },
                SetupCheck.Run(new YaspComponent[] { earring, tail }).Single(hint => hint.Text == UiText.InvalidPose("B")).Components);
        }

        private static IEnumerable<System.Type> ConstraintTypes => FieldContract.Components.Where(typeof(YaspConstraint).IsAssignableFrom);

        // Every kind of constraint would move this one.
        private YaspConstraint FarFromItsSource(System.Type type)
        {
            Transform hat = New("Hat", Root), head = New("Head", Root);
            hat.localPosition = new Vector3(0.1f, 0.2f, 0.3f);
            head.localPosition = new Vector3(0f, 1.5f, 0f);
            head.localRotation = quaternion.RotateX(math.radians(30f));
            head.localScale = new Vector3(2f, 2f, 2f);
            var constraint = (YaspConstraint)hat.gameObject.AddComponent(type);
            constraint.Sources.Add(new ConstraintSource(head));
            return constraint;
        }

        // Three bones in a line, in a new character for every test.
        private Transform[] Bones => _bones != null && _bones[0] != null ? _bones : _bones = NewLine(New("Character"), "A", "B", "C");

        private Transform Root => Bones[0].parent;

        private static T NewOn<T>(Transform transform) where T : YaspComponent => transform.gameObject.AddComponent<T>();

        private static YaspChain Chain(Transform transform) => NewOn<YaspChain>(transform);

        private void Collide(YaspChain chain, params ColliderShape[] shapes)
        {
            var colliders = new List<YaspCollider>();
            foreach (ColliderShape shape in shapes)
            {
                YaspCollider collider = NewOn<YaspCollider>(New("Collider", Root));
                collider.Shape = shape;
                colliders.Add(collider);
            }
            chain.Colliders = colliders;
        }

        private static void AssertClose(Vector3 expected, Vector3 actual) => Assert.Less(Vector3.Distance(expected, actual), 1e-4f, $"{expected} and {actual}");

        // Clicks the only button with this name in the hints.
        private static void Fix(string name, params YaspComponent[] selected) =>
            SetupCheck.Run(selected).SelectMany(hint => hint.Fixes).Single(fix => fix.Name == name).Apply();

        private static T Follow<T>(Transform target, Transform source) where T : YaspConstraint
        {
            T constraint = NewOn<T>(target);
            constraint.Sources.Add(new ConstraintSource(source));
            return constraint;
        }

        private static string Hints(params YaspComponent[] selected)
        {
            IEnumerable<string> hints = SetupCheck.Run(selected).Select(hint =>
                hint.Links.Count == 0 ? hint.Text : $"{hint.Text} [{string.Join(", ", hint.Links.Select(UiText.Link))}]");
            return string.Join("\n", hints);
        }
    }
}
