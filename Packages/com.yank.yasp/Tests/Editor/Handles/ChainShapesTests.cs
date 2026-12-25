using System.Linq;
using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Uses nothing that only exists in Unity itself, so this also runs outside of it.
    public class ChainShapesTests : SceneFixture
    {
        private readonly ChainShapes _shapes = new ChainShapes();

        [Test]
        public void HasTheBonesAndWhatWasLeftOut()
        {
            YaspChain chain = Chain("A", "B", "C");
            Transform b = chain.transform.GetChild(0);
            Transform ignored = New("Ignored", b);
            New("Below", ignored);
            chain.Ignored = new[] { ignored };
            Assert.AreEqual("A B C | Ignored", Text(chain));
        }

        [Test]
        public void BonesOfAnotherChainAreLeftOut([Values] bool excludeOtherChains)
        {
            YaspChain chain = Chain("A", "B", "C", "D");
            chain.ExcludeOtherChains = excludeOtherChains;
            Transform c = chain.transform.GetChild(0).GetChild(0);
            YaspChain other = c.gameObject.AddComponent<YaspChain>();
            Assert.AreEqual(excludeOtherChains ? "A B | C" : "A B C D | ", Text(chain));
            Assert.AreEqual("C D | ", Text(other));
        }

        [Test]
        public void LastBonesHaveATip()
        {
            YaspChain chain = Chain("A", "B");
            chain.TipOffset = Vector3.up;
            ChainShape shape = _shapes.Get(chain);
            Assert.AreEqual("A B * | ", Text(chain));
            Assert.IsFalse(shape.IsLast(0));
            Assert.IsTrue(shape.IsLast(1));
            Assert.IsTrue(shape.IsTip(2));
            Assert.IsFalse(shape.IsLast(2));
            CollectionAssert.AreEqual(new[] { 1, 2, -1 }, shape.FirstChild);
            CollectionAssert.AreEqual(new[] { 0f, 0.5f, 1f }, shape.CurvePositions.Select(position => position.Joint).ToArray());
        }

        // These can't move yet, but they have to be visible so that they can get a tip.
        [Test]
        public void ChainsWithoutLengthAreStillThere()
        {
            Assert.AreEqual("A | ", Text(Chain("A")));

            YaspChain hand = Chain("Hand");
            New("Finger 1", hand.transform);
            hand.Ignored = new[] { New("Finger 2", hand.transform) };
            New("Finger 3", hand.transform).gameObject.AddComponent<YaspChain>();
            New("Finger 4", hand.transform);
            Assert.AreEqual("Hand Finger 1 Finger 4 | Finger 2 Finger 3", Text(hand));
        }

        [Test]
        public void ChainsThatDoNotWorkHaveNoBones()
        {
            YaspChain ignoresItself = Chain("A", "B");
            ignoresItself.Ignored = new[] { ignoresItself.transform };
            Assert.AreEqual(" | ", Text(ignoresItself));

            YaspChain elsewhere = Chain("C", "D");
            elsewhere.Root = New("Not below the same object");
            Assert.AreEqual(" | ", Text(elsewhere));

            YaspChain newer = Chain("E", "F");
            ((IVersionedData)newer).DataVersion = 99;
            Assert.AreEqual(" | ", Text(newer));
        }

        [Test]
        public void IsOnlyMadeAgainWhenSomethingChanges()
        {
            YaspChain chain = Chain("A", "B", "C");
            ChainShape first = _shapes.Get(chain);
            chain.transform.localPosition = Vector3.one;
            chain.Radius = 0.5f;
            Assert.AreSame(first, _shapes.Get(chain));
            chain.TipOffset = Vector3.up;
            ChainShape withTip = _shapes.Get(chain);
            Assert.AreNotSame(first, withTip);
            // Dragging the tip must not look for the bones again all the time.
            chain.TipOffset = Vector3.up * 2f;
            Assert.AreSame(withTip, _shapes.Get(chain));
        }

        [Test]
        public void NoticesChangesOfTheHierarchy()
        {
            YaspChain chain = Chain("A", "B", "C");
            Transform b = chain.transform.GetChild(0), c = b.GetChild(0);
            Assert.AreEqual("A B C | ", Text(chain));
            Transform d = New("D", c);
            Assert.AreEqual("A B C D | ", Text(chain));
            d.SetParent(b, false);
            Assert.AreEqual("A B C D | ", Text(chain));
            Assert.AreEqual(1, _shapes.Get(chain).Parent(3));
            // As many children as before, but not the same ones.
            c.SetParent(d, false);
            New("E", b);
            Assert.AreEqual("A B D C E | ", Text(chain));
            Object.DestroyImmediate(d.gameObject);
            Assert.AreEqual("A B E | ", Text(chain));
        }

        // The limit of a bone goes by its first child.
        [Test]
        public void NoticesTheOrderOfTheBones()
        {
            YaspChain chain = Chain("A", "B");
            Transform c = New("C", chain.transform);
            Assert.AreEqual("A B C | ", Text(chain));
            c.SetSiblingIndex(0);
            Assert.AreEqual("A C B | ", Text(chain));
        }

        [Test]
        public void NoticesWhenAnotherObjectTakesThePlaceOfOneThatWasLeftOut()
        {
            YaspChain chain = Chain("A", "B");
            Transform ignored = New("Ignored", chain.transform);
            chain.Ignored = new[] { ignored };
            Assert.AreEqual("A B | Ignored", Text(chain));
            ignored.SetParent(chain.transform.root, false);
            New("C", chain.transform);
            Assert.AreEqual("A B C | ", Text(chain));
        }

        [Test]
        public void NoticesWhenAChainFromANewerVersionIsReset()
        {
            YaspChain chain = Chain("A", "B");
            int version = ((IVersionedData)chain).DataVersion;
            ((IVersionedData)chain).DataVersion = 99;
            Assert.AreEqual(" | ", Text(chain));
            ((IVersionedData)chain).DataVersion = version;
            Assert.AreEqual("A B | ", Text(chain));
        }

        [Test]
        public void NoticesChangesOfTheSettings()
        {
            YaspChain chain = Chain("A", "B", "C", "D");
            Transform b = chain.transform.GetChild(0), c = b.GetChild(0);
            Assert.AreEqual("A B C D | ", Text(chain));
            chain.Ignored = new[] { c };
            Assert.AreEqual("A B | C", Text(chain));
            chain.Ignored = null;
            chain.Root = b;
            Assert.AreEqual("B C D | ", Text(chain));
        }

        // The first chain doesn't change at all here.
        [Test]
        public void NoticesOtherChains()
        {
            YaspChain chain = Chain("A", "B", "C", "D");
            Transform c = chain.transform.GetChild(0).GetChild(0);
            Assert.AreEqual("A B C D | ", Text(chain));

            YaspChain other = New("Other", chain.transform.root).gameObject.AddComponent<YaspChain>();
            other.Root = c;
            // It doesn't have to be drawn itself.
            _shapes.Notice(other);
            Assert.AreEqual("A B | C", Text(chain));
            other.Root = c.GetChild(0);
            Assert.AreEqual("A B C | D", Text(chain));
            Object.DestroyImmediate(other.gameObject);
            Assert.AreEqual("A B C D | ", Text(chain));
        }

        // Unity draws nothing for inactive objects, so nobody tells about this chain.
        [Test]
        public void NoticesChainsThatAreNeverDrawn()
        {
            YaspChain chain = Chain("A", "B", "C");
            Transform c = chain.transform.GetChild(0).GetChild(0);
            c.gameObject.SetActive(false);
            Assert.AreEqual("A B C | ", Text(chain));
            var other = c.gameObject.AddComponent<YaspChain>();
            _shapes.SceneChanged();
            Assert.AreEqual("A B | C", Text(chain));

            // A chain only counts for the character that it is on.
            other.enabled = false;
            YaspChain elsewhere = New("Other", chain.transform.root).gameObject.AddComponent<YaspChain>();
            elsewhere.Root = chain.transform.GetChild(0);
            Assert.AreEqual("A | B", TextAfterChange(chain));
            elsewhere.transform.SetParent(New("Another character"), false);
            // As many as before, but not the same ones.
            New("Third", chain.transform.root).gameObject.AddComponent<YaspChain>();
            Assert.AreEqual("A B | C", TextAfterChange(chain));
        }

        [Test]
        public void OtherChainsMakeNoDifferenceIfTheyAreNotLeftOut()
        {
            YaspChain chain = Chain("A", "B", "C");
            chain.ExcludeOtherChains = false;
            YaspChain other = New("Other", chain.transform.root).gameObject.AddComponent<YaspChain>();
            other.Root = chain.transform.GetChild(0);
            ChainShape shape = _shapes.Get(chain);
            other.Root = null;
            Assert.AreSame(shape, _shapes.Get(chain));
            Object.DestroyImmediate(other.gameObject);
            _shapes.SceneChanged();
            Assert.AreSame(shape, _shapes.Get(chain));
        }

        // It would keep whole characters in memory after their scene was closed, and the rest poses have to stay.
        [Test]
        public void OnlyLetsGoOfWhatWasDeleted()
        {
            YaspChain chain = Chain("A", "B"), other = Chain("C", "D", "E");
            // A new chain makes it forget everything.
            _shapes.Notice(other);
            ChainShape shape = _shapes.Get(chain), otherShape = _shapes.Get(other);
            _shapes.SceneChanged();
            Assert.AreSame(shape, _shapes.Get(chain));
            Assert.AreSame(otherShape, _shapes.Get(other));

            Object.DestroyImmediate(other.transform.GetChild(0).GetChild(0).gameObject);
            _shapes.SceneChanged();
            Assert.IsFalse(_shapes.Remembers(other));
            Assert.AreSame(shape, _shapes.Get(chain));

            Object.DestroyImmediate(chain.gameObject);
            Assert.IsFalse(shape.IsCurrent());
            _shapes.SceneChanged();
            Assert.IsFalse(_shapes.Remembers(chain));
        }

        // Otherwise the first picture of a scene with many chains takes very long.
        [Test]
        public void AllChainsOfACharacterAreMadeTogether()
        {
            Transform character = New("Character");
            YaspChain[] chains = Enumerable.Range(0, 5).Select(i => NewLine(character, "A" + i, "B" + i)[0].gameObject.AddComponent<YaspChain>()).ToArray();
            ChainShape first = _shapes.Get(chains[0]);
            foreach (YaspChain chain in chains.Skip(1)) _shapes.Get(chain);
            Assert.AreSame(first, _shapes.Get(chains[0]));
        }

        [Test]
        public void NoticesWhenBonesBecomePartOfTheCharacter()
        {
            YaspChain chain = Chain("A", "B");
            Transform elsewhere = NewLine(New("Other"), "C", "D")[0];
            chain.Root = elsewhere;
            Assert.AreEqual(" | ", Text(chain));
            elsewhere.SetParent(chain.transform.root, false);
            Assert.AreEqual("C D | ", Text(chain));
        }

        [Test]
        public void ReadsWhereTheBonesAre()
        {
            YaspChain chain = Chain("A", "B");
            chain.TipOffset = Vector3.right;
            ChainShape shape = _shapes.Get(chain);
            shape.ReadPositions();
            CollectionAssert.AreEqual(new[] { new Vector3(0f, 1f, 0f), new Vector3(0f, 2f, 0f), new Vector3(1f, 2f, 0f) }, shape.Positions);
            chain.transform.localPosition = Vector3.zero;
            shape.ReadPositions();
            Assert.AreEqual(new Vector3(1f, 1f, 0f), shape.Positions[2]);
        }

        private string TextAfterChange(YaspChain chain)
        {
            _shapes.SceneChanged();
            return Text(chain);
        }

        // Bones, with * for a tip, and after the line what was left out.
        private string Text(YaspChain chain)
        {
            ChainShape shape = _shapes.Get(chain);
            string bones = string.Join(" ", Enumerable.Range(0, shape.Count).Select(i => shape.IsTip(i) ? "*" : shape.Bone(i).name));
            return bones + " | " + string.Join(" ", shape.Excluded.Select(bone => bone.name));
        }

        private YaspChain Chain(params string[] names) => NewLine(New("Character"), names)[0].gameObject.AddComponent<YaspChain>();
    }
}
