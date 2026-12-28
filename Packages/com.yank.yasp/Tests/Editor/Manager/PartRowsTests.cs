using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // What the list of the Body tab shows and what Place would do, also when it is pressed again. Runs outside of Unity too.
    public class PartRowsTests : BodyFixture
    {
        private readonly Choice[] _wanted = new Choice[BodyParts.Count];
        private readonly Choice[] _global = new Choice[BodyParts.Count];
        private SkinSample _skin;

        [SetUp]
        public void Create()
        {
            _wanted.Fill(Choice.Unset);
            _global.Fill(Choice.Unset);
            BuildCharacter();
            _skin = Skin();
        }

        [Test]
        public void ANewCharacterGetsEveryPart()
        {
            List<PartRow> rows = Rows();
            Assert.IsTrue(rows.All(row => row.IsWanted && row.IsToPlace && row.State == PartState.None));
            CollectionAssert.AreEquivalent(
                new[] { BodyPart.LeftUpperArm, BodyPart.RightUpperArm, BodyPart.LeftForearm, BodyPart.RightForearm, BodyPart.LeftHand, BodyPart.RightHand },
                rows.Where(row => row.IsGlobal).Select(row => row.Part));
        }

        [Test]
        public void PlacingAgainAddsNothing()
        {
            Place(Rows());
            List<PartRow> rows = Rows();
            Assert.AreEqual(BodyParts.Count, Colliders().Length);
            Assert.IsTrue(rows.All(row => row.State == PartState.Placed && row.IsWanted && !row.IsToPlace && !row.IsToRemove));
            Assert.IsTrue(rows.All(row => row.Collider.IsGlobal == BodyParts.IsGlobalByDefault(row.Part)));
            Place(rows);
            Assert.AreEqual(BodyParts.Count, Colliders().Length);
        }

        // What the notice counts when no chain has them: not the ones that Place would remove, but those that it can't.
        [Test]
        public void TheCollidersThatStay()
        {
            CollectionAssert.IsEmpty(PartRows.Staying(Rows()));
            Place(Rows());
            _wanted[(int)BodyPart.Head] = _wanted[(int)BodyPart.Chest] = Choice.Off;
            List<PartRow> rows = Rows();
            YaspCollider chest = rows[(int)BodyPart.Chest].Collider;
            chest.hideFlags |= HideFlags.NotEditable;
            List<YaspCollider> staying = PartRows.Staying(rows);
            Assert.AreEqual(BodyParts.Count - 1, staying.Count);
            CollectionAssert.DoesNotContain(staying, rows[(int)BodyPart.Head].Collider);
            CollectionAssert.Contains(staying, chest);

            // The arms and hands are global.
            CollectionAssert.AreEquivalent(
                new[] { BodyPart.Chest, BodyPart.Hips, BodyPart.LeftThigh, BodyPart.RightThigh, BodyPart.LeftCalf, BodyPart.RightCalf },
                SetupCheck.FindUnused(staying).Select(collider => rows.Single(row => row.Collider == collider).Part));
            Assert.AreEqual("6 colliders aren't used yet", UiText.UnusedColliders(6));
            Assert.AreEqual("1 collider isn't used yet", UiText.UnusedColliders(1));
        }

        // The size, the place and the shape. The other settings are not the business of Body Setup.
        [TestCase("radius")]
        [TestCase("position")]
        [TestCase("rotation")]
        [TestCase("shape")]
        public void ChangedCollidersAreAdjustedAndStay(string change)
        {
            Place(Rows());
            YaspCollider arm = Rows().First(row => row.Part == BodyPart.LeftForearm).Collider;
            switch (change)
            {
                case "radius": arm.Radius *= 1.1f; break;
                case "position": arm.Position += new Vector3(0f, 0.01f, 0f); break;
                case "rotation": arm.RotationDegrees += new Vector3(0f, 0f, 2f); break;
                case "shape": arm.Shape = ColliderShape.Sphere; break;
            }
            arm.KeepInside = true;
            YaspCollider head = Rows().First(row => row.Part == BodyPart.Head).Collider;
            head.KeepInside = true;
            head.IsGlobal = true;
            float radius = arm.Radius;
            Vector3 position = arm.Position;

            List<PartRow> rows = Rows();
            PartRow row = rows.First(r => r.Part == BodyPart.LeftForearm);
            Assert.AreEqual(PartState.Adjusted, row.State);
            Assert.AreSame(arm, row.Collider);
            Assert.IsTrue(row.IsWanted && !row.IsToPlace && row.CanReset);
            Assert.AreEqual(PartState.Placed, rows.First(r => r.Part == BodyPart.Head).State);
            Assert.IsTrue(rows.First(r => r.Part == BodyPart.Head).IsGlobal);
            Place(rows);
            Assert.AreEqual(BodyParts.Count, Colliders().Length);
            Assert.AreEqual(radius, arm.Radius);
            Assert.AreEqual(position, arm.Position);

            // What the button for the automatic size does.
            row.Shape.WriteTo(arm);
            Assert.AreEqual(PartState.Placed, Rows().First(r => r.Part == BodyPart.LeftForearm).State);
            Assert.IsTrue(arm.KeepInside);
        }

        // Moving and bending the character doesn't make the colliders adjusted.
        [Test]
        public void ThePoseKeepsThemPlaced()
        {
            Place(Rows());
            _root.localPosition = new Vector3(2f, 0f, 1f);
            Bone("Left Forearm").localRotation = Unity.Mathematics.quaternion.EulerZXY(0.3f, 1.2f, 0.4f);
            Bone("Head").localRotation = Unity.Mathematics.quaternion.EulerZXY(0.2f, 0.5f, 0f);
            Assert.IsTrue(Rows().All(row => row.State == PartState.Placed));
        }

        // The user didn't want the others the last time.
        [Test]
        public void AfterPlacingOnlyWhatIsThereIsWanted()
        {
            _wanted.Fill(Choice.Off);
            _wanted[(int)BodyPart.Head] = Choice.On;
            Place(Rows());
            _wanted.Fill(Choice.Unset);
            List<PartRow> rows = Rows();
            Assert.AreEqual(new[] { BodyPart.Head }, rows.Where(row => row.IsWanted).Select(row => row.Part).ToArray());
            Assert.IsFalse(rows.Any(row => row.IsToPlace));
        }

        // A collider that someone made by hand says nothing about the other parts.
        [Test]
        public void AnOwnColliderIsAdjusted()
        {
            var own = Bone("Head").gameObject.AddComponent<YaspCollider>();
            List<PartRow> rows = Rows();
            PartRow head = rows.First(row => row.Part == BodyPart.Head);
            Assert.AreSame(own, head.Collider);
            Assert.AreEqual(PartState.Adjusted, head.State);
            Assert.IsTrue(rows.All(row => row.IsWanted));
            Assert.AreEqual(BodyParts.Count - 1, rows.Count(row => row.IsToPlace));
        }

        // Also when it is on another object and only follows the bone.
        [Test]
        public void AColliderThatFollowsTheBoneCounts()
        {
            var own = New("Elsewhere", _root).gameObject.AddComponent<YaspCollider>();
            own.Root = Bone("Left Hand");
            Assert.AreSame(own, Rows().First(row => row.Part == BodyPart.LeftHand).Collider);
        }

        [Test]
        public void UncheckingRemoves()
        {
            Place(Rows());
            _wanted[(int)BodyPart.Head] = Choice.Off;
            List<PartRow> rows = Rows();
            Assert.AreEqual(new[] { BodyPart.Head }, rows.Where(row => row.IsToRemove).Select(row => row.Part).ToArray());
            Assert.IsFalse(rows.Any(row => row.IsToPlace));
        }

        // Saved by a newer version or locked: nothing changes it.
        [TestCase(true)]
        [TestCase(false)]
        public void LockedCollidersStay(bool isNewer)
        {
            Place(Rows());
            YaspCollider head = Rows().First(row => row.Part == BodyPart.Head).Collider;
            head.Radius *= 2f;
            if (isNewer) ((IVersionedData)head).DataVersion = 99;
            else head.hideFlags = HideFlags.NotEditable;
            _wanted[(int)BodyPart.Head] = Choice.Off;
            PartRow row = Rows().First(r => r.Part == BodyPart.Head);
            Assert.AreEqual(PartState.Adjusted, row.State);
            Assert.IsFalse(row.IsToRemove || row.CanReset);
        }

        // Two parts on the same bone each get their own collider, and find it again.
        [Test]
        public void TwoPartsOnOneBone()
        {
            BodyBones bones = ChestOnTheHips();
            Place(Rows(bones));
            Assert.AreEqual(2, Bone("Hips").GetComponentsInChildren<YaspCollider>(true).Count(c => c.gameObject == Bone("Hips").gameObject));
            List<PartRow> rows = Rows(bones);
            Assert.AreNotSame(rows[(int)BodyPart.Chest].Collider, rows[(int)BodyPart.Hips].Collider);
            Assert.IsTrue(rows.All(row => row.State == PartState.Placed));
        }

        // The user only wanted the hips and changed their collider. It isn't taken for the one of the chest, which is on the same bone and
        // comes first, and which Place would remove.
        [TestCase(true)]
        [TestCase(false)]
        public void AnAdjustedColliderStaysWithThePartThatIsWanted(bool isChosen)
        {
            BodyBones bones = ChestOnTheHips();
            _wanted[(int)BodyPart.Chest] = Choice.Off;
            Place(Rows(bones));
            YaspCollider own = Rows(bones)[(int)BodyPart.Hips].Collider;
            own.Radius *= 1.5f;
            own.IsGlobal = true;
            if (isChosen) _wanted[(int)BodyPart.Hips] = Choice.On;

            List<PartRow> rows = Rows(bones);
            PartRow chest = rows[(int)BodyPart.Chest], hips = rows[(int)BodyPart.Hips];
            Assert.AreSame(own, hips.Collider);
            Assert.AreEqual(PartState.Adjusted, hips.State);
            Assert.IsTrue(hips.IsWanted && hips.IsGlobal);
            Assert.IsNull(chest.Collider);
            Assert.AreEqual(PartState.None, chest.State);
            Assert.IsFalse(rows.Any(row => row.IsToPlace || row.IsToRemove));

            // Neither is wanted any more: it goes.
            _wanted[(int)BodyPart.Hips] = Choice.Off;
            Assert.AreSame(own, Rows(bones).Single(row => row.IsToRemove).Collider);
        }

        // Both are there and changed: unchecking the chest removes the one of the chest.
        [Test]
        public void UncheckingOneOfTwoAdjustedOnOneBoneRemovesItsOwn()
        {
            BodyBones bones = ChestOnTheHips();
            Place(Rows(bones));
            List<PartRow> placed = Rows(bones);
            YaspCollider chest = placed[(int)BodyPart.Chest].Collider, hips = placed[(int)BodyPart.Hips].Collider;
            chest.Radius *= 1.5f;
            hips.Radius *= 1.5f;
            _wanted[(int)BodyPart.Chest] = Choice.Off;
            List<PartRow> rows = Rows(bones);
            Assert.AreSame(chest, rows.Single(row => row.IsToRemove).Collider);
            Assert.AreSame(hips, rows[(int)BodyPart.Hips].Collider);
            Assert.IsFalse(rows.Any(row => row.IsToPlace));
        }

        [Test]
        public void GlobalCanBeChosenBeforePlacing()
        {
            _global[(int)BodyPart.Head] = Choice.On;
            _global[(int)BodyPart.LeftHand] = Choice.Off;
            Place(Rows());
            Assert.IsTrue(Rows()[(int)BodyPart.Head].Collider.IsGlobal);
            Assert.IsFalse(Rows()[(int)BodyPart.LeftHand].Collider.IsGlobal);
        }

        // Without guessing, nothing is found by name. The user can choose bones.
        [Test]
        public void MissingBonesPlaceNothing()
        {
            var chosen = new Transform[BodyParts.Count];
            chosen[(int)BodyPart.Head] = Bone("Head");
            List<PartRow> rows = Rows(BodyBones.Find(_root, false, chosen));
            Assert.AreEqual(new[] { BodyPart.Head }, rows.Where(row => row.IsToPlace).Select(row => row.Part).ToArray());
            Assert.IsTrue(rows.Where(row => row.Part != BodyPart.Head).All(row => row.IsMissingBone));
        }

        // A leg bone without anything below it has no length.
        [Test]
        public void ABoneWithoutEndHasNoLength()
        {
            Object.DestroyImmediate(Bone("Left Foot").gameObject);
            PartRow calf = Rows().First(row => row.Part == BodyPart.LeftCalf);
            Assert.IsTrue(calf.HasNoLength);
            Assert.IsFalse(calf.IsToPlace);
        }

        private BodyBones ChestOnTheHips()
        {
            var chosen = new Transform[BodyParts.Count];
            chosen[(int)BodyPart.Chest] = Bone("Hips");
            return BodyBones.Find(_root, true, chosen);
        }

        private List<PartRow> Rows(BodyBones bones = null)
        {
            bones ??= Bones();
            return PartRows.Build(bones, BodyMeasure.Measure(bones, new[] { _skin }), Colliders(), _wanted, _global);
        }

        private YaspCollider[] Colliders() => _root.GetComponentsInChildren<YaspCollider>(true);

        // What Place does, without undo.
        private static void Place(List<PartRow> rows)
        {
            foreach (PartRow row in rows.Where(row => row.IsToPlace)) row.Fill(row.Bone.gameObject.AddComponent<YaspCollider>());
        }
    }

    internal static class ChoiceArrays
    {
        public static void Fill(this Choice[] choices, Choice value)
        {
            for (int i = 0; i < choices.Length; i++) choices[i] = value;
        }
    }
}
