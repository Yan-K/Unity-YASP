using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // What the lists of YASP Manager show and offer, without the window. Uses nothing that only exists in Unity itself, so this also
    // runs outside of it.
    public class ListRulesTests : SceneFixture
    {
        private static readonly string[] s_Rows = { "A", "B", "C", "D", "E" };

        [Test]
        public void AClickSelectsOnlyThatRow()
        {
            var picks = new RowPicks<string>();
            picks.Click(s_Rows, "B", false, false);
            picks.Click(s_Rows, "D", false, false);
            CollectionAssert.AreEqual(new[] { "D" }, picks.Picked);
        }

        [Test]
        public void CtrlAddsOrTakesAwayOne()
        {
            var picks = new RowPicks<string>();
            picks.Click(s_Rows, "B", false, false);
            picks.Click(s_Rows, "D", true, false);
            CollectionAssert.AreEquivalent(new[] { "B", "D" }, picks.Picked);
            picks.Click(s_Rows, "B", true, false);
            CollectionAssert.AreEqual(new[] { "D" }, picks.Picked);
        }

        // From the row clicked before, which stays where a range begins. With Ctrl as well, the range is added.
        [Test]
        public void ShiftSelectsAllBetween()
        {
            var picks = new RowPicks<string>();
            picks.Click(s_Rows, "D", false, false);
            picks.Click(s_Rows, "B", false, true);
            CollectionAssert.AreEquivalent(new[] { "B", "C", "D" }, picks.Picked);
            picks.Click(s_Rows, "E", false, true);
            CollectionAssert.AreEquivalent(new[] { "D", "E" }, picks.Picked);

            picks.Click(s_Rows, "A", true, false);
            picks.Click(s_Rows, "B", true, true);
            CollectionAssert.AreEquivalent(new[] { "A", "B", "D", "E" }, picks.Picked);

            // Without a row clicked before: only this one.
            var fresh = new RowPicks<string>();
            fresh.Click(s_Rows, "C", false, true);
            CollectionAssert.AreEqual(new[] { "C" }, fresh.Picked);
        }

        // A search hides rows, which stay selected. The range only takes what is shown.
        [Test]
        public void HiddenRowsStaySelected()
        {
            var picks = new RowPicks<string>();
            picks.Click(s_Rows, "A", false, false);
            picks.Click(new[] { "C", "D", "E" }, "C", true, false);
            picks.Click(new[] { "C", "D", "E" }, "E", true, true);
            CollectionAssert.AreEquivalent(new[] { "A", "C", "D", "E" }, picks.Picked);
        }

        [Test]
        public void DeletedRowsAreForgotten()
        {
            var picks = new RowPicks<string>();
            picks.Set(new[] { "A", "C", "C", null });
            CollectionAssert.AreEqual(new[] { "A", "C" }, picks.Picked);
            Assert.IsTrue(picks.Keep(row => row != "A"));
            CollectionAssert.AreEqual(new[] { "C" }, picks.Picked);
            Assert.IsFalse(picks.Keep(row => true));
            // The one where a range began is gone: Shift selects only the clicked one.
            picks.Click(s_Rows, "D", false, false);
            picks.Keep(row => row != "D");
            picks.Click(s_Rows, "B", false, true);
            CollectionAssert.AreEqual(new[] { "B" }, picks.Picked);
        }

        // From the row clicked last, and not past the ends.
        [Test]
        public void TheArrowKeysGoToTheNextRow()
        {
            var picks = new RowPicks<string>();
            picks.Click(s_Rows, "B", false, false);
            picks.Move(s_Rows, 1, false);
            CollectionAssert.AreEqual(new[] { "C" }, picks.Picked);
            picks.Move(s_Rows, -1, false);
            picks.Move(s_Rows, -1, false);
            picks.Move(s_Rows, -1, false);
            CollectionAssert.AreEqual(new[] { "A" }, picks.Picked);
            Assert.AreEqual("A", picks.Last);
            for (int i = 0; i < 9; i++) picks.Move(s_Rows, 1, false);
            CollectionAssert.AreEqual(new[] { "E" }, picks.Picked);
        }

        // It grows and shrinks from where it began. An arrow key without Shift goes on from its end.
        [Test]
        public void ShiftAndTheArrowKeysChangeTheRange()
        {
            var picks = new RowPicks<string>();
            picks.Click(s_Rows, "C", false, false);
            picks.Move(s_Rows, 1, true);
            picks.Move(s_Rows, 1, true);
            CollectionAssert.AreEqual(new[] { "C", "D", "E" }, picks.Picked);
            for (int i = 0; i < 3; i++) picks.Move(s_Rows, -1, true);
            CollectionAssert.AreEquivalent(new[] { "B", "C" }, picks.Picked);
            picks.Move(s_Rows, -1, false);
            CollectionAssert.AreEqual(new[] { "A" }, picks.Picked);

            // After a click with Shift as well.
            picks.Click(s_Rows, "D", false, true);
            picks.Move(s_Rows, 1, true);
            CollectionAssert.AreEqual(s_Rows, picks.Picked);
        }

        [Test]
        public void TheArrowKeysStartAtAnEndWithoutARowToGoOnFrom()
        {
            var picks = new RowPicks<string>();
            picks.Move(new string[0], 1, false);
            Assert.AreEqual(0, picks.Count);
            picks.Move(s_Rows, 1, false);
            CollectionAssert.AreEqual(new[] { "A" }, picks.Picked);
            var upward = new RowPicks<string>();
            upward.Move(s_Rows, -1, true);
            CollectionAssert.AreEqual(new[] { "E" }, upward.Picked);
            // Hidden by a search.
            picks.Move(new[] { "C", "D" }, -1, false);
            CollectionAssert.AreEqual(new[] { "D" }, picks.Picked);
            // Deleted.
            picks.Keep(row => row != "D");
            Assert.IsNull(picks.Last);
            picks.Move(s_Rows, 1, false);
            CollectionAssert.AreEqual(new[] { "A" }, picks.Picked);
        }

        // Picked in the Hierarchy: on from the lowest one.
        [Test]
        public void TheArrowKeysGoOnFromASelectionMadeElsewhere()
        {
            var picks = new RowPicks<string>();
            picks.Set(new[] { "B", "C" });
            picks.Move(s_Rows, 1, true);
            CollectionAssert.AreEqual(new[] { "B", "C", "D" }, picks.Picked);
        }

        // Rows that a search hides aren't meant.
        [Test]
        public void SelectAllSelectsWhatIsShown()
        {
            var picks = new RowPicks<string>();
            picks.Click(s_Rows, "A", false, false);
            picks.SelectAll(new[] { "C", "D" });
            CollectionAssert.AreEqual(new[] { "C", "D" }, picks.Picked);
            // Then on from the last row, when it is one of them.
            picks.Click(s_Rows, "D", false, false);
            picks.SelectAll(s_Rows);
            CollectionAssert.AreEqual(s_Rows, picks.Picked);
            picks.Move(s_Rows, -1, false);
            CollectionAssert.AreEqual(new[] { "C" }, picks.Picked);
            // Nothing is shown: what is selected stays.
            picks.SelectAll(new string[0]);
            CollectionAssert.AreEqual(new[] { "C" }, picks.Picked);
        }

        // The box of a row switches the other selected ones too, also those that a search hides, when its row is one of them.
        [Test]
        public void ASelectedRowTakesTheOthersAlong()
        {
            var picks = new RowPicks<string>();
            picks.Set(new[] { "A", "C" });
            IReadOnlyList<string> with = picks.With("C");
            CollectionAssert.AreEquivalent(new[] { "A", "C" }, with);
            CollectionAssert.AreEqual(new[] { "B" }, picks.With("B"));
            CollectionAssert.AreEqual(new[] { "A", "C" }, picks.Picked);
            // Not the selection itself, which can change while it is used.
            picks.Set(new[] { "D" });
            CollectionAssert.AreEquivalent(new[] { "A", "C" }, with);
        }

        [Test]
        public void ARowSaysWhyItDoesNothing()
        {
            Transform character = New("Character"), bone = New("Bone", character);
            YaspChain chain = bone.gameObject.AddComponent<YaspChain>();
            Assert.AreEqual(RowState.On, ListRules.StateOf(chain));
            Assert.IsNull(UiText.Name(RowState.On));
            character.gameObject.SetActive(false);
            Assert.AreEqual(RowState.ObjectOff, ListRules.StateOf(chain));
            Assert.AreEqual("Object Off", UiText.Name(RowState.ObjectOff));
            // Its own box already says that.
            chain.enabled = false;
            Assert.AreEqual(RowState.Off, ListRules.StateOf(chain));
            Assert.IsNull(UiText.Name(RowState.Off));
            character.gameObject.SetActive(true);
            Assert.AreEqual(RowState.Off, ListRules.StateOf(chain));
            chain.enabled = true;
            Assert.AreEqual(RowState.On, ListRules.StateOf(chain));

            YaspConstraint constraint = bone.gameObject.AddComponent<YaspParentConstraint>();
            Assert.AreEqual(RowState.On, ListRules.StateOf(constraint));
            constraint.Active = false;
            Assert.AreEqual(RowState.ActiveOff, ListRules.StateOf(constraint));
            Assert.AreEqual("Active Off", UiText.Name(RowState.ActiveOff));

            YaspWind wind = New("Wind").gameObject.AddComponent<YaspWind>();
            Assert.AreEqual(RowState.On, ListRules.StateOf(wind));
            ((IVersionedData)wind).DataVersion = 99;
            Assert.AreEqual(RowState.NewerVersion, ListRules.StateOf(wind));
            wind.enabled = false;
            Assert.AreEqual(RowState.Off, ListRules.StateOf(wind));
        }

        // Below the root object, without it and without the object itself. Outside of it, from the top of the scene.
        [Test]
        public void ThePathGoesFromTheRootObjectToTheParent()
        {
            Transform character = New("Character");
            Transform[] line = NewLine(character, "Armature", "Hips", "Hair");
            Assert.AreEqual("Armature/Hips", ListRules.PathOf(line[2], character));
            Assert.AreEqual("", ListRules.PathOf(line[0], character));
            Assert.AreEqual("", ListRules.PathOf(character, character));
            Assert.AreEqual("Character/Armature/Hips", ListRules.PathOf(line[2], null));
            Transform other = New("Wind", New("Weather"));
            Assert.AreEqual("Weather", ListRules.PathOf(other, character));
        }

        [Test]
        public void EveryWordOfTheSearchCounts()
        {
            Assert.IsTrue(ListRules.Matches("", "Hair"));
            Assert.IsTrue(ListRules.Matches("  ", "Hair"));
            Assert.IsTrue(ListRules.Matches("hair", "Hair_L"));
            Assert.IsTrue(ListRules.Matches("hair hips", "Hair_L", "Armature/Hips"));
            Assert.IsFalse(ListRules.Matches("hair skirt", "Hair_L", "Armature/Hips"));
            Assert.IsTrue(ListRules.Matches("aim", "Eye", "Aim", "Head"));
            Assert.IsFalse(ListRules.Matches("aim", "Eye", null, "Head"));
        }

        // Where two objects have the same name, the menu says where each one is.
        [Test]
        public void MenusTellObjectsWithTheSameNameApart()
        {
            Transform character = New("Character");
            YaspCollider left = New("Hand", New("Left", character)).gameObject.AddComponent<YaspCollider>();
            YaspCollider right = New("Hand", New("Right", character)).gameObject.AddComponent<YaspCollider>();
            YaspCollider head = New("Head", character).gameObject.AddComponent<YaspCollider>();
            CollectionAssert.AreEqual(new[] { "Hand (Left)", "Hand (Right)", "Head" }, ListRules.MenuNames(new[] { left, right, head }, character));
            // Without a root object: from the top of the scene.
            CollectionAssert.AreEqual(new[] { "Hand (Character/Left)", "Hand (Character/Right)" }, ListRules.MenuNames(new[] { left, right }, null));
            CollectionAssert.AreEqual(new[] { "Hand", "Head" }, ListRules.MenuNames(new[] { left, head }, character));
        }

        // On the same object the place is the same, so it says the shape instead.
        [Test]
        public void MenusTellCollidersOnOneObjectApart()
        {
            Transform character = New("Character"), armature = New("Armature", character);
            YaspCollider ball = NewCollider("Head", armature), capsule = AddCollider(ball, ColliderShape.Capsule), hand = NewCollider("Hand", armature);
            CollectionAssert.AreEqual(new[] { "Head (Sphere)", "Head (Capsule)", "Hand" }, ListRules.MenuNames(new[] { ball, capsule, hand }, character));

            // Only where the place doesn't say it already.
            YaspCollider other = NewCollider("Head", New("Statue", character));
            CollectionAssert.AreEqual(
                new[] { "Head (Armature, Sphere)", "Head (Armature, Capsule)", "Head (Statue)" }, ListRules.MenuNames(new[] { ball, capsule, other }, character));

            // With the same shape: numbers in the order of the Inspector, whatever the order of the menu.
            YaspCollider second = AddCollider(ball, ColliderShape.Sphere);
            CollectionAssert.AreEqual(
                new[] { "Head (Sphere, 2 of 2)", "Head (Capsule)", "Head (Sphere, 1 of 2)" }, ListRules.MenuNames(new[] { second, capsule, ball }, character));
            CollectionAssert.AreEqual(new[] { "Head (2 of 2)", "Head (1 of 2)" }, ListRules.MenuNames(new[] { second, ball }, character));
        }

        // Several chains or colliders on one object are often for different ones.
        [Test]
        public void MenusSayWhichObjectEachOneIsFor()
        {
            Transform character = New("Character"), physics = New("Physics", character);
            YaspChain[] chains = { AddChain(physics, null), AddChain(physics, New("Hair L", character)), AddChain(physics, New("Hair R", character)) };
            CollectionAssert.AreEqual(new[] { "Physics", "Physics (Hair L)", "Physics (Hair R)" }, ListRules.MenuNames(chains, character));

            YaspCollider chest = NewCollider("Colliders", character), hips = AddCollider(chest, ColliderShape.Sphere);
            chest.Root = New("Chest", character);
            hips.Root = New("Hips", character);
            CollectionAssert.AreEqual(new[] { "Colliders (Chest)", "Colliders (Hips)" }, ListRules.MenuNames(new[] { chest, hips }, character));
        }

        // Two objects with the same name below the same one.
        [Test]
        public void MenusNumberWhatLooksTheSame()
        {
            Transform character = New("Character"), head = New("Head", character);
            YaspChain[] chains = { AddChain(New("Hair", head), null), AddChain(New("Hair", head), null), AddChain(New("Tail", head), null) };
            CollectionAssert.AreEqual(new[] { "Hair (1 of 2)", "Hair (2 of 2)", "Tail" }, ListRules.MenuNames(chains, character));
            chains[1].transform.SetSiblingIndex(0);
            CollectionAssert.AreEqual(new[] { "Hair (2 of 2)", "Hair (1 of 2)", "Tail" }, ListRules.MenuNames(chains, character));
        }

        [Test]
        public void TheCollidersOfSeveralChains()
        {
            Transform character = New("Character");
            YaspCollider head = NewCollider("Head", character), chest = NewCollider("Chest", character), hand = NewCollider("Hand", character);
            YaspChain left = New("Left", character).gameObject.AddComponent<YaspChain>(), right = New("Right", character).gameObject.AddComponent<YaspChain>();
            left.Colliders = new[] { head, chest };
            right.Colliders = new[] { chest, null };
            var both = new[] { left, right };
            Assert.IsTrue(ListRules.AllHave(both, chest));
            Assert.IsFalse(ListRules.AllHave(both, head));
            Assert.IsFalse(ListRules.AllHave(both, hand));
            CollectionAssert.AreEqual(new[] { head, chest }, ListRules.Listed(both));
            Assert.IsTrue(ListRules.HasEmpty(both));
            Assert.IsFalse(ListRules.HasEmpty(new[] { left }));
            Assert.IsFalse(ListRules.HasMissing(both));

            Object.DestroyImmediate(head.gameObject);
            Assert.IsTrue(ListRules.HasMissing(both));
            Assert.IsFalse(ListRules.IsEmpty(left.Colliders[0]), "Missing isn't empty:");
            CollectionAssert.AreEqual(new[] { chest }, ListRules.Listed(both));
        }

        // Buttons that change several chains leave these as they are.
        [Test]
        public void ChainsOfANewerVersionArentChanged()
        {
            YaspChain chain = NewComponent<YaspChain>(), newer = NewComponent<YaspChain>(), deleted = NewComponent<YaspChain>();
            ((IVersionedData)newer).DataVersion = 99;
            Object.DestroyImmediate(deleted.gameObject);
            CollectionAssert.AreEqual(new[] { chain }, ListRules.Changeable(new[] { newer, chain, null, deleted, chain }));
        }

        // The Inspector shows them gray, for example what is in a file that is locked.
        [Test]
        public void LockedChainsArentChanged()
        {
            YaspChain chain = NewComponent<YaspChain>(), locked = NewComponent<YaspChain>(), onLocked = NewComponent<YaspChain>();
            locked.hideFlags = HideFlags.NotEditable;
            onLocked.gameObject.hideFlags = HideFlags.NotEditable;
            CollectionAssert.AreEqual(new[] { chain }, ListRules.Changeable(new[] { locked, chain, onLocked }));
        }

        [Test]
        public void TheProblemsOfARowAreOneText()
        {
            Assert.IsNull(ListRules.Describe(null));
            Assert.IsNull(ListRules.Describe(new string[0]));
            Assert.AreEqual("One.\nTwo.", ListRules.Describe(new[] { "One.", "Two." }));
        }

        [Test]
        public void CountsSayHowManyAreShown()
        {
            Assert.AreEqual("12 chains", UiText.ChainCount(12, 12));
            Assert.AreEqual("3 of 12 chains", UiText.ChainCount(3, 12));
            Assert.AreEqual("1 collider", UiText.ColliderCount(1, 1));
            Assert.AreEqual("0 of 1 constraint", UiText.ConstraintCount(0, 1));
            Assert.AreEqual("0 winds", UiText.WindCount(0, 0));
            Assert.AreEqual("1 problem", UiText.Problems(1));
            Assert.AreEqual("2 problems", UiText.Problems(2));
            Assert.AreEqual("Look At", UiText.ConstraintKind(typeof(YaspLookAtConstraint)));
            Assert.AreEqual("Parent Constraint (2)", UiText.Several(typeof(YaspParentConstraint), 2));
            Assert.AreEqual("Chain (3)", UiText.Several(typeof(YaspChain), 3));
        }

        // Auto: on the left from a wide window on, on top below it and while the width isn't known. The other two whatever the width.
        [Test]
        public void TheListIsOnTheLeftWhereTheSettingSays()
        {
            Assert.IsFalse(ListRules.IsOnLeft(ListPlace.Auto, ListRules.WideWindow - 1f));
            Assert.IsTrue(ListRules.IsOnLeft(ListPlace.Auto, ListRules.WideWindow));
            Assert.IsFalse(ListRules.IsOnLeft(ListPlace.Auto, float.NaN));
            foreach (float width in new[] { 200f, ListRules.WideWindow, 2000f, float.NaN })
            {
                Assert.IsFalse(ListRules.IsOnLeft(ListPlace.Top, width), $"{width}");
                Assert.IsTrue(ListRules.IsOnLeft(ListPlace.Left, width), $"{width}");
            }
            // At the width where Auto changes, the list has its first width and the Inspector more than its least.
            Assert.Greater(ListRules.WideWindow - ListRules.StartWidth - 5f, ListRules.InspectorLeast);
        }

        // As wanted, as long as the Inspector keeps its least width, and never narrower than the least of the list.
        [Test]
        public void TheListOnTheLeftLeavesTheInspectorItsRoom()
        {
            Assert.AreEqual(250f, ListRules.WidthOnLeft(250f, 1000f, 5f));
            Assert.AreEqual(1000f - 5f - ListRules.InspectorLeast, ListRules.WidthOnLeft(900f, 1000f, 5f));
            Assert.AreEqual(ListRules.LeastWidth, ListRules.WidthOnLeft(10f, 1000f, 5f));
            // A window too narrow for both: the list keeps its least width.
            Assert.AreEqual(ListRules.LeastWidth, ListRules.WidthOnLeft(250f, 300f, 5f));
            Assert.AreEqual(900f, ListRules.WidthOnLeft(900f, float.NaN, 5f));
        }

        private YaspCollider NewCollider(string name, Transform parent) => New(name, parent).gameObject.AddComponent<YaspCollider>();

        // Another one on the same object.
        private static YaspCollider AddCollider(YaspCollider beside, ColliderShape shape)
        {
            var collider = beside.gameObject.AddComponent<YaspCollider>();
            collider.Shape = shape;
            return collider;
        }

        private static YaspChain AddChain(Transform on, Transform root)
        {
            var chain = on.gameObject.AddComponent<YaspChain>();
            chain.Root = root;
            return chain;
        }
    }
}
