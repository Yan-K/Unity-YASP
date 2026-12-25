using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor.Tests.Components
{
    public class ConstraintSourcesTests : SceneFixture
    {
        // More than the fields can hold.
        private const int kMany = ConstraintSources.FieldCount + 4;

        [Test]
        public void BehavesLikeAList()
        {
            IList<ConstraintSource> sources = NewComponent<YaspPositionConstraint>().Sources;
            var expected = new List<ConstraintSource>();
            for (int i = 0; i < kMany; i++)
            {
                var source = new ConstraintSource(New("Source " + i), i);
                sources.Add(source);
                expected.Add(source);
            }
            CollectionAssert.AreEqual(expected, sources);

            foreach (int index in new[] { 17, 3, 0 })
            {
                sources.RemoveAt(index);
                expected.RemoveAt(index);
                CollectionAssert.AreEqual(expected, sources);
            }
            var added = new ConstraintSource(New("Added"));
            sources.Insert(5, added);
            expected.Insert(5, added);
            CollectionAssert.AreEqual(expected, sources);

            // One in a field, one in the list.
            sources[2] = added;
            sources[17] = added;
            expected[2] = expected[17] = added;
            CollectionAssert.AreEqual(expected, sources);
            Assert.AreEqual(2, sources.IndexOf(added));
            Assert.IsTrue(sources.Remove(added));
            Assert.AreEqual(expected.Count - 1, sources.Count);

            var copy = new ConstraintSource[sources.Count + 1];
            sources.CopyTo(copy, 1);
            CollectionAssert.AreEqual(sources, copy.Skip(1));

            sources.Clear();
            Assert.IsEmpty(sources);
            Assert.IsFalse(sources.Contains(added));
        }

        [Test]
        public void IndexHasToExist()
        {
            IList<ConstraintSource> sources = NewComponent<YaspPositionConstraint>().Sources;
            sources.Add(new ConstraintSource(New("Source")));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = sources[1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = sources[-1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => sources[1] = default);
            Assert.Throws<ArgumentOutOfRangeException>(() => sources.RemoveAt(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => sources.Insert(2, default));
            Assert.AreEqual(1, sources.Count);
        }

        [Test]
        public void SourcesAreFoundByTheirValues()
        {
            Transform a = New("A"), lost = New("Lost");
            IList<ConstraintSource> sources = NewComponent<YaspParentConstraint>().Sources;
            sources.Add(new ConstraintSource(a));
            sources.Add(new ConstraintSource(a, 0.5f));
            sources.Add(new ConstraintSource(lost));
            sources.Add(new ConstraintSource(a) { PositionOffset = Vector3.up });
            sources.Add(new ConstraintSource(a) { RotationOffsetDegrees = Vector3.up });
            sources.Add(new ConstraintSource(null));
            Object.DestroyImmediate(lost.gameObject);
            Assert.AreEqual(1, sources.IndexOf(new ConstraintSource(a, 0.5f)));
            Assert.AreEqual(3, sources.IndexOf(new ConstraintSource(a) { PositionOffset = Vector3.up }));
            Assert.AreEqual(4, sources.IndexOf(new ConstraintSource(a) { RotationOffsetDegrees = Vector3.up }));
            // Not the one that lost its object.
            Assert.AreEqual(5, sources.IndexOf(new ConstraintSource(null)));
            Assert.AreEqual(new ConstraintSource(null).GetHashCode(), sources[5].GetHashCode());
            Assert.IsFalse(sources.Contains(new ConstraintSource(New("B"))));
        }

        [Test]
        public void WeightsDontNeedANewBlock()
        {
            var constraint = NewComponent<YaspParentConstraint>();
            Transform target = New("Source");
            // The editor validates a new component right away, and then everything counts as changed.
            constraint.TakeChanges();
            constraint.Sources.Add(new ConstraintSource(target));
            Assert.AreEqual(ComponentChanges.Settings | ComponentChanges.References, constraint.TakeChanges());

            constraint.Sources[0] = new ConstraintSource(target, 0.5f) { PositionOffset = Vector3.up };
            Assert.AreEqual(ComponentChanges.Settings, constraint.TakeChanges());
            Assert.AreEqual(0.5f, constraint.ReadSource(0).Weight);

            constraint.Sources[0] = new ConstraintSource(New("Other"));
            Assert.AreEqual(ComponentChanges.Settings | ComponentChanges.References, constraint.TakeChanges());
        }

        [Test]
        public void ValuesStayInRange()
        {
            Assert.AreEqual(0f, new ConstraintSource(null, -2f).Weight);
            Assert.AreEqual(0f, new ConstraintSource(null, float.NaN).Weight);
            var constraint = NewComponent<YaspLookAtConstraint>();
            constraint.Weight = float.NaN;
            constraint.SmoothingSeconds = -1f;
            constraint.RollDegrees = float.PositiveInfinity;
            Assert.AreEqual(0f, constraint.Weight);
            Assert.AreEqual(0f, constraint.SmoothingSeconds);
            Assert.AreEqual(0f, constraint.RollDegrees);

            // The weight of the whole constraint isn't limited to the usual range (constraints.md, C13).
            constraint.Weight = -0.5f;
            Assert.AreEqual(-0.5f, constraint.ReadWeight());
        }
    }
}
