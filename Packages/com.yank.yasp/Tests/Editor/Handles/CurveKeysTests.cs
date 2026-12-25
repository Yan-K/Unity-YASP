using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Drag changes: This bone. Only the setting where the bone is changes, also the first time, when the keys are put in.
    public class CurveKeysTests
    {
        private const float kTolerance = 1e-5f;

        // Five joints, as CurvePositions finds them for a line of four bones and the tip.
        private static readonly float[] kPlaces = { 0f, 0.25f, 0.5f, 0.75f, 1f };

        private static CurveValue[] Settings => new[]
        {
            new CurveValue(0.2f),
            CurveValue.WithFlatCurve(0.2f),
            new CurveValue(0.2f, AnimationCurve.Linear(0f, 1f, 1f, 0.25f)),
            new CurveValue(-30f, AnimationCurve.Linear(0f, 0.5f, 1f, 1f))
        };

        [Test]
        public void OnlyThePlaceOfTheBoneChanges([ValueSource(nameof(Settings))] CurveValue setting, [Values(0, 2, 4)] int bone)
        {
            CurveValue changed = CurveKeys.Set(setting, kPlaces, kPlaces[bone], 0.7f);
            Assert.IsTrue(changed.UseCurve);
            for (int i = 0; i < kPlaces.Length; i++)
                Assert.AreEqual(i == bone ? 0.7f : setting.Evaluate(kPlaces[i]), changed.Evaluate(kPlaces[i]), kTolerance, $"Place {kPlaces[i]}");
        }

        // The value and the keys that the curve already has stay, so that the Inspector shows the same numbers.
        [Test]
        public void TheValueAndOtherKeysStay()
        {
            var setting = new CurveValue(0.2f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.1f, 3f), new Keyframe(1f, 0.5f)));
            CurveValue changed = CurveKeys.Set(setting, kPlaces, 0.5f, 0.4f);
            Assert.AreEqual(0.2f, changed.Value);
            Keyframe[] keys = changed.Curve.keys;
            Assert.AreEqual(3f, keys[CurveKeys.Find(keys, 0.1f)].value);
            Assert.AreEqual(2f, keys[CurveKeys.Find(keys, 0.5f)].value, kTolerance);
            CollectionAssert.AreEqual(new[] { 0f, 0.1f, 0.25f, 0.5f, 0.75f, 1f }, keys.Select(key => key.time).ToArray());
        }

        // The second drag only moves the key that the first one put there.
        [Test]
        public void KeysArePutInOnlyOnce()
        {
            CurveValue first = CurveKeys.Set(new CurveValue(0.2f), kPlaces, 0.25f, 0.4f);
            CurveValue second = CurveKeys.Set(first, kPlaces, 0.25f, 0.1f);
            Assert.AreEqual(kPlaces.Length, second.Curve.length);
            Assert.AreEqual(0.5f, second.Curve.keys[1].value, kTolerance);
            Assert.AreEqual(0.2f, second.Evaluate(0.5f), kTolerance);
        }

        // Then no key could change anything.
        [Test]
        public void AValueOf0BecomesTheDraggedOne()
        {
            var setting = new CurveValue(0f, AnimationCurve.Linear(0f, 1f, 1f, 0.5f));
            CurveValue changed = CurveKeys.Set(setting, kPlaces, 0.75f, 0.3f);
            Assert.AreEqual(0.3f, changed.Value);
            for (int i = 0; i < kPlaces.Length; i++) Assert.AreEqual(i == 3 ? 0.3f : 0f, changed.Evaluate(kPlaces[i]), kTolerance);
        }

        // Without the curve, the old one is kept switched off. It would change every other place.
        [Test]
        public void ACurveThatIsOffIsNotUsed()
        {
            var setting = new CurveValue(0.2f, AnimationCurve.Linear(0f, 0f, 1f, 0f));
            setting.Assign(new CurveValue(0.2f), 0f);
            Assert.IsFalse(setting.UseCurve);
            CurveValue changed = CurveKeys.Set(setting, kPlaces, 0f, 0.1f);
            Assert.AreEqual(0.1f, changed.Evaluate(0f), kTolerance);
            Assert.AreEqual(0.2f, changed.Evaluate(1f), kTolerance);
        }

        // The radius is read at the joints and where the bones end, the other settings where the bones start, and only for bones that turn.
        [Test]
        public void PlacesAreWhereTheSettingIsRead()
        {
            int[] parents = { -1, 0, 1, 1 };
            CurvePosition[] positions = CurvePositions.Find(parents, BranchMode.Average);
            bool[] turns = { true, true, false, false };
            CollectionAssert.AreEquivalent(positions.Select(p => p.Joint).Concat(new[] { positions[0].EndOfBone, positions[1].EndOfBone }).Distinct(),
                CurveKeys.Places(positions, turns, true));
            CollectionAssert.AreEquivalent(new[] { positions[0].Bone, positions[1].Bone }.Distinct(), CurveKeys.Places(positions, turns, false));
        }
    }
}
