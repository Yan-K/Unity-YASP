using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Edit YASP: which components of the character show dots, and which show their handles.
    public class EditPicksTests : SceneFixture
    {
        private static GameObject[] Nothing => new GameObject[0];

        private Transform _character;
        private YaspChain _chain;
        private YaspCollider _collider;
        private YaspAimConstraint _constraint;
        private EditPicks _picks;

        [SetUp]
        public void NewCharacter()
        {
            _character = New("Character");
            Transform[] hair = NewLine(_character, "Hair 1", "Hair 2");
            _chain = hair[0].gameObject.AddComponent<YaspChain>();
            _collider = New("Head", _character).gameObject.AddComponent<YaspCollider>();
            _constraint = New("Hat", _character).gameObject.AddComponent<YaspAimConstraint>();
            _picks = new EditPicks();
        }

        [Test]
        public void EverythingOfTheCharacterHasDots()
        {
            NewComponent<YaspCollider>("Elsewhere");
            Select(_character.gameObject);
            CollectionAssert.AreEquivalent(new YaspComponent[] { _chain, _collider, _constraint }, _picks.Others);
            CollectionAssert.IsEmpty(_picks.Current);
        }

        [Test]
        public void SelectedComponentsShowTheirHandles()
        {
            Select(_collider.gameObject, _constraint.gameObject);
            CollectionAssert.AreEquivalent(new YaspComponent[] { _collider, _constraint }, _picks.Current);
            CollectionAssert.AreEqual(new YaspComponent[] { _chain }, _picks.Others);
        }

        // Only that one, also when its object has other components or more objects are selected.
        [Test]
        public void AClickedComponentShowsItsHandles([Values] bool syncSelection)
        {
            _collider.gameObject.AddComponent<YaspScaleConstraint>();
            Select(_collider.gameObject, _chain.gameObject);
            _picks.Pick(_collider);
            if (syncSelection) Select(_collider.gameObject);
            _picks.Find(Selected(syncSelection), EditKinds.All);
            CollectionAssert.AreEqual(new YaspComponent[] { _collider }, _picks.Current);
            Assert.AreEqual(3, _picks.Others.Count);
        }

        // With Sync Selection, the click selected it, so another selection was made somewhere else. Without it, the selection and the
        // clicks are apart.
        [Test]
        public void SelectingSomethingElseGivesTheHandlesBack([Values] bool syncSelection)
        {
            Select(_collider.gameObject);
            _picks.Pick(_constraint);
            Select(_chain.gameObject, syncSelection);
            Assert.AreEqual(syncSelection ? null : _constraint, _picks.Picked);
            CollectionAssert.AreEqual(new YaspComponent[] { syncSelection ? (YaspComponent)_chain : _constraint }, _picks.Current);
        }

        [Test]
        public void TheCharacterStaysWhileNothingIsSelected()
        {
            Select(_chain.gameObject);
            _picks.Pick(_collider);
            _picks.SelectionChanged(null, Nothing, false);
            _picks.Find(Nothing, EditKinds.All);
            Assert.AreEqual(_character, _picks.Character);
            CollectionAssert.AreEqual(new YaspComponent[] { _collider }, _picks.Current);
        }

        [Test]
        public void AnotherCharacterForgetsTheClick([Values] bool fromTheWindow)
        {
            Select(_chain.gameObject);
            _picks.Pick(_collider);
            Transform other = New("Other");
            var otherChain = NewLine(other, "Tail")[0].gameObject.AddComponent<YaspChain>();
            if (fromTheWindow) _picks.SetCharacter(other);
            else _picks.SelectionChanged(other, new[] { otherChain.gameObject }, false);
            _picks.Find(fromTheWindow ? new[] { _chain.gameObject } : new[] { otherChain.gameObject }, EditKinds.All);
            Assert.IsNull(_picks.Picked);
            CollectionAssert.AreEqual(new YaspComponent[] { otherChain }, fromTheWindow ? _picks.Others : _picks.Current);
        }

        // Chains, colliders, constraints, none.
        [TestCase(1), TestCase(2), TestCase(4), TestCase(0)]
        public void KindsThatAreOffAreLeftOut(int shown)
        {
            var kinds = (EditKinds)shown;
            bool chains = shown == 1, colliders = shown == 2, constraints = shown == 4;
            Select(_character.gameObject);
            _picks.Pick(_collider);
            _picks.Find(new[] { _chain.gameObject }, kinds);
            Assert.AreEqual(chains, _picks.Current.Contains(_chain) || _picks.Others.Contains(_chain));
            Assert.AreEqual(colliders, _picks.Current.Contains(_collider) || _picks.Others.Contains(_collider));
            Assert.AreEqual(constraints, _picks.Current.Contains(_constraint) || _picks.Others.Contains(_constraint));
            // While the clicked one is hidden, the selection has the handles.
            Assert.AreEqual(colliders ? _collider : chains ? (YaspComponent)_chain : null, _picks.Current.Count > 0 ? _picks.Current[0] : null);
        }

        // Hidden objects aren't in the scene, and what can't be edited has no handles.
        [Test]
        public void OnlyWhatCanBeEdited()
        {
            _collider.gameObject.SetActive(false);
            ((IVersionedData)_constraint).DataVersion = 99;
            Select(_character.gameObject);
            CollectionAssert.AreEqual(new YaspComponent[] { _chain }, _picks.Others);
        }

        // Then clicks are left to Unity, so that a character can be selected. Not while its components are only hidden by the options.
        [Test]
        public void WithoutAnythingToEditThereIsNoCharacter()
        {
            _picks.Find(Nothing, EditKinds.All);
            Assert.IsFalse(_picks.HasAny, "Nothing selected:");
            Transform other = New("Camera");
            _picks.SelectionChanged(other, new[] { other.gameObject }, true);
            _picks.Find(new[] { other.gameObject }, EditKinds.All);
            Assert.IsFalse(_picks.HasAny, "Something without YASP:");
            Select(_character.gameObject);
            Assert.IsTrue(_picks.HasAny);
            _picks.Find(Nothing, EditKinds.None);
            Assert.IsTrue(_picks.HasAny, "Hidden by the options:");
            Object.DestroyImmediate(_character.gameObject);
            _picks.Find(Nothing, EditKinds.All);
            Assert.IsFalse(_picks.HasAny, "Deleted:");
        }

        [Test]
        public void ADeletedCharacterHasNothing()
        {
            Select(_chain.gameObject);
            Object.DestroyImmediate(_character.gameObject);
            _picks.Find(Nothing, EditKinds.All);
            CollectionAssert.IsEmpty(_picks.Current);
            CollectionAssert.IsEmpty(_picks.Others);
        }

        // As the tool does it: the selection changes, and the next event finds the components.
        private void Select(params GameObject[] selected) => Select(selected, true);

        private void Select(GameObject selected, bool syncSelection) => Select(new[] { selected }, syncSelection);

        private void Select(GameObject[] selected, bool syncSelection)
        {
            _picks.SelectionChanged(_character, selected, syncSelection);
            _picks.Find(selected, EditKinds.All);
        }

        private GameObject[] Selected(bool syncSelection) =>
            syncSelection ? new[] { _collider.gameObject } : new[] { _collider.gameObject, _chain.gameObject };
    }
}
