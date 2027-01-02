using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // Sizes and places of the colliders of the Body tab. Runs outside of Unity too.
    public class BodyMeasureTests : BodyFixture
    {
        private const float kClose = 0.002f;

        [Test]
        public void ArmsAndLegsGoFromJointToJoint()
        {
            BuildCharacter();
            BodyBones bones = Bones();
            BodyShape[] shapes = BodyMeasure.Measure(bones, new[] { Skin() });
            AssertLimb(shapes, BodyPart.LeftUpperArm, "Left Upper Arm", "Left Forearm", kUpperArm);
            AssertLimb(shapes, BodyPart.RightForearm, "Right Forearm", "Right Hand", kForearm);
            AssertLimb(shapes, BodyPart.LeftThigh, "Left Thigh", "Left Calf", kThigh);
            AssertLimb(shapes, BodyPart.RightCalf, "Right Calf", "Right Foot", kCalf);
            Assert.IsTrue(shapes.All(shape => shape.IsValid && shape.IsMeasured));
        }

        [Test]
        public void HandsReachTheTipsOfTheFingers()
        {
            BuildCharacter();
            BodyShape[] shapes = BodyMeasure.Measure(Bones(), new[] { Skin() });
            var hand = World(Bone("Left Hand"), shapes[(int)BodyPart.LeftHand]);
            Assert.AreEqual(kHand, hand.Radius, kClose);
            Assert.AreEqual(kHandLength, hand.Height, 0.01f);
            Assert.That(Vector3.Angle(hand.Axis, Vector3.left), Is.LessThan(0.5f));
            AssertClose(Bone("Left Hand").position + Vector3.left * hand.Height / 2f, hand.Center, kClose);
        }

        // Ears stick out, and the neck and the jaw are below. The ball is that of the skull.
        [Test]
        public void TheHeadIsABallAroundTheSkull([Values] bool withEars)
        {
            BuildCharacter();
            BodyShape shape = BodyMeasure.Measure(Bones(), new[] { Skin(withEars: withEars) })[(int)BodyPart.Head];
            Assert.AreEqual(ColliderShape.Sphere, shape.Shape);
            var head = World(Bone("Head"), shape);
            Assert.AreEqual(kHead, head.Radius, 0.004f);
            AssertClose(Bone("Head").position + HeadCenter, head.Center, 0.004f);
        }

        // From side to side, as deep as the body. The chest reaches the shoulders, the hips the outside of the thighs.
        [Test]
        public void ChestAndHipsGoAcross()
        {
            BuildCharacter();
            BodyShape[] shapes = BodyMeasure.Measure(Bones(), new[] { Skin() });
            var chest = World(Bone("Chest"), shapes[(int)BodyPart.Chest]);
            Assert.AreEqual(kChestDepth, chest.Radius, kClose);
            Assert.AreEqual(0.36f, chest.Height, kClose);
            Assert.That(Mathf.Abs(Vector3.Dot(chest.Axis, Vector3.right)), Is.GreaterThan(0.9999f));
            AssertClose(new Vector3(0f, 1.38f - kChestDepth, kDepthMiddle), chest.Center, kClose);

            var hips = World(Bone("Hips"), shapes[(int)BodyPart.Hips]);
            Assert.AreEqual(kHipsDepth, hips.Radius, kClose);
            Assert.AreEqual(0.18f + kThigh * 2f, hips.Height, kClose);
            AssertClose(new Vector3(0f, 0.875f, kDepthMiddle), hips.Center, kClose);
        }

        // Only the bones between the chest and the neck count for the chest, and the feet don't count for the calves.
        [Test]
        public void OnlyTheirOwnBonesCount()
        {
            BuildCharacter();
            BodyShape[] shapes = BodyMeasure.Measure(Bones(), new[] { Skin(withExtras: true) });
            Assert.AreEqual(kChestDepth, World(Bone("Chest"), shapes[(int)BodyPart.Chest]).Radius, kClose);
            Assert.AreEqual(kCalf, World(Bone("Left Calf"), shapes[(int)BodyPart.LeftCalf]).Radius, kClose);
        }

        // A bag on one arm doesn't make it thicker than the other one.
        [Test]
        public void BothSidesGetTheSameSize()
        {
            BuildCharacter();
            BodyShape[] shapes = BodyMeasure.Measure(Bones(), new[] { Skin(thicker: 0.01f) });
            foreach (BodyPart part in BodyParts.All.Where(p => BodyParts.SideOf(p) == Side.Left))
            {
                BodyShape left = shapes[(int)part], right = shapes[(int)BodyParts.Opposite(part)];
                var a = World(Bone(ObjectNamesOf(part)), left);
                var b = World(Bone(ObjectNamesOf(BodyParts.Opposite(part))), right);
                Assert.AreEqual(a.Radius, b.Radius, 1e-5f, part.ToString());
                Assert.AreEqual(a.Height, b.Height, 1e-4f, part.ToString());
                AssertClose(Vector3.Scale(a.Center, new Vector3(-1f, 1f, 1f)), b.Center, 1e-4f, part.ToString());
            }
            Assert.AreEqual(kUpperArm, World(Bone("Left Upper Arm"), shapes[(int)BodyPart.LeftUpperArm]).Radius, kClose);
        }

        // Bending arms and legs, turning the head and moving the whole character changes nothing in the space of the bones.
        [Test]
        public void ThePoseChangesNothing()
        {
            BuildCharacter();
            SkinSample skin = Skin();
            BodyShape[] before = BodyMeasure.Measure(Bones(), new[] { skin });
            Pose();
            BodyShape[] after = BodyMeasure.Measure(Bones(), new[] { skin });
            AssertSame(before, after);
        }

        // What is measured gets saved, so another tool that shows the character as something else makes no difference.
        [Test]
        public void StandInsAreNotMeasured()
        {
            BuildCharacter();
            SkinSample skin = Skin();
            BodyShape[] before = BodyMeasure.Measure(Bones(), new[] { skin });
            float height = BodyMeasure.HeightOf(Bones());
            Transform standIn = New("Stand-in");
            standIn.localPosition = new Vector3(3f, 2f, 1f);
            standIn.localRotation = quaternion.RotateX(1f);
            standIn.localScale = Vector3.one * 3f;
            using (YaspSceneView.ShowAs(_ => standIn))
            {
                CollectionAssert.AreEqual(before, BodyMeasure.Measure(Bones(), new[] { skin }));
                Assert.AreEqual(height, BodyMeasure.HeightOf(Bones()));
            }
        }

        // The places of the bones are the same, but their axes point anywhere.
        [Test]
        public void TheAxesOfTheBonesChangeNothing()
        {
            BuildCharacter();
            BodyShape[] straight = BodyMeasure.Measure(Bones(), new[] { Skin() });
            var expected = BodyParts.All.Select(part => World(Bone(ObjectNamesOf(part)), straight[(int)part])).ToArray();

            DestroyObjects();
            _axes = name => quaternion.EulerZXY(math.radians(new float3(name.Length * 37f, name.Length * 53f + 10f, name.Length * 71f + 20f)));
            BuildCharacter();
            BodyShape[] turned = BodyMeasure.Measure(Bones(), new[] { Skin() });
            foreach (BodyPart part in BodyParts.All)
            {
                var shape = World(Bone(ObjectNamesOf(part)), turned[(int)part]);
                Assert.AreEqual(expected[(int)part].Radius, shape.Radius, 0.001f, part.ToString());
                Assert.AreEqual(expected[(int)part].Height, shape.Height, 0.002f, part.ToString());
                AssertClose(expected[(int)part].Center, shape.Center, 0.002f, part.ToString());
                if (turned[(int)part].Shape == ColliderShape.Capsule)
                    Assert.That(Mathf.Abs(Vector3.Dot(expected[(int)part].Axis, shape.Axis)), Is.GreaterThan(0.9999f), part.ToString());
            }
        }

        // Also mirrored and uneven. The values in the space of the bone stay, and in the world they grow with it.
        [Test]
        public void ScaleChangesTheSizeInTheWorldOnly()
        {
            _axes = name => quaternion.EulerZXY(math.radians(new float3(name.Length * 31f, name.Length * 17f + 40f, name.Length * 59f)));
            BuildCharacter();
            SkinSample skin = Skin();
            BodyShape[] before = BodyMeasure.Measure(Bones(), new[] { skin });
            var arm = World(Bone("Left Upper Arm"), before[(int)BodyPart.LeftUpperArm]);
            _root.localScale = new Vector3(-0.5f, 0.5f, 0.5f);
            BodyShape[] after = BodyMeasure.Measure(Bones(), new[] { skin });
            AssertSame(before, after);
            var scaled = World(Bone("Left Upper Arm"), after[(int)BodyPart.LeftUpperArm]);
            Assert.AreEqual(arm.Radius / 2f, scaled.Radius, 1e-4f);
            AssertClose(Vector3.Scale(arm.Center, new Vector3(-0.5f, 0.5f, 0.5f)), scaled.Center, 1e-4f);
            // The axes in the world are mirrored too.
            foreach (BodyPart part in BodyParts.All.Where(p => after[(int)p].Shape == ColliderShape.Capsule))
            {
                Transform bone = Bone(ObjectNamesOf(part));
                Vector3 axis = World(bone, after[(int)part]).Axis;
                _root.localScale = Vector3.one;
                Vector3 mirrored = Vector3.Scale(World(bone, before[(int)part]).Axis, new Vector3(-1f, 1f, 1f));
                _root.localScale = new Vector3(-0.5f, 0.5f, 0.5f);
                Assert.That(Mathf.Abs(Vector3.Dot(axis.normalized, mirrored.normalized)), Is.GreaterThan(0.9999f), part.ToString());
            }
        }

        // A thicker forearm, and the scale of the bone is uneven. The longest axis counts for the radius, like for any collider.
        [Test]
        public void UnevenScaleOfABone()
        {
            BuildCharacter();
            Transform forearm = Bone("Left Forearm");
            forearm.localScale = new Vector3(1f, 2f, 1f);
            Bone("Left Hand").localScale = new Vector3(1f, 0.5f, 1f);
            BodyShape shape = BodyMeasure.Measure(Bones(), new[] { Skin() })[(int)BodyPart.LeftForearm];
            var world = World(forearm, shape);
            Assert.AreEqual(kForearm, world.Radius, kClose);
            AssertClose((forearm.position + Bone("Left Hand").position) / 2f, world.Center, kClose);
        }

        // Without weights every vertex goes to the closest bone, which gives about the same.
        [Test]
        public void MeshesWithoutWeightsGiveAboutTheSame()
        {
            BuildCharacter();
            SkinSample skin = Skin();
            Pose();
            BodyBones bones = Bones();
            BodyShape[] weighted = BodyMeasure.Measure(bones, new[] { skin });
            BodyShape[] baked = BodyMeasure.Measure(bones, new[] { Baked(skin, bones) });
            foreach (BodyPart part in BodyParts.All)
            {
                Assert.IsTrue(baked[(int)part].IsMeasured, part.ToString());
                Assert.AreEqual(weighted[(int)part].Radius, baked[(int)part].Radius, weighted[(int)part].Radius * 0.1f, part.ToString());
                AssertClose(weighted[(int)part].Position, baked[(int)part].Position, weighted[(int)part].Radius * 0.25f, part.ToString());
            }
        }

        // Proportions of a usual person, from the lengths of the bones.
        [Test]
        public void WithoutAMeshTheHeightGivesTheSize()
        {
            BuildCharacter();
            BodyBones bones = Bones();
            float height = BodyMeasure.HeightOf(bones);
            Assert.AreEqual(1.6f, height, 0.1f);
            Pose();
            Assert.AreEqual(height, BodyMeasure.HeightOf(Bones()), 1e-4f);

            BodyShape[] shapes = BodyMeasure.Measure(bones, new SkinSample[0]);
            Assert.IsTrue(shapes.All(shape => shape.IsValid && !shape.IsMeasured));
            Assert.AreEqual(height * 0.046f, World(Bone("Left Thigh"), shapes[(int)BodyPart.LeftThigh]).Radius, 1e-4f);
            Assert.AreEqual(height * 0.058f, World(Bone("Head"), shapes[(int)BodyPart.Head]).Radius, 1e-4f);
            AssertLimb(shapes, BodyPart.LeftCalf, "Left Calf", "Left Foot", height * 0.031f);
        }

        // The mesh that the user chose is measured first, also when another one has more parts.
        [Test]
        public void TheChosenMeshCounts()
        {
            BuildCharacter();
            // A coat has no head and no hands.
            SkinSample body = Skin(), coat = Without(Inflated(Skin(), 0.02f), "Head", "Left Hand", "Right Hand");
            BodyShape[] usual = BodyMeasure.Measure(Bones(), new[] { body, coat });
            coat.IsChosen = true;
            BodyShape[] chosen = BodyMeasure.Measure(Bones(), new[] { body, coat });
            Assert.AreEqual(kThigh, World(Bone("Left Thigh"), usual[(int)BodyPart.LeftThigh]).Radius, kClose);
            Assert.AreEqual(kThigh + 0.02f, World(Bone("Left Thigh"), chosen[(int)BodyPart.LeftThigh]).Radius, kClose);
        }

        // Hair also follows the head, but the face is the mesh with the most blendshapes.
        [Test]
        public void TheHeadIsMeasuredOnTheFace()
        {
            BuildCharacter();
            SkinSample face = Skin(), hair = Inflated(Skin(), 0.03f);
            face.BlendShapeCount = 50;
            hair.BlendShapeCount = 0;
            // The hair has as many parts as the body.
            BodyShape shape = BodyMeasure.Measure(Bones(), new[] { hair, face })[(int)BodyPart.Head];
            Assert.AreEqual(kHead, World(Bone("Head"), shape).Radius, 0.004f);
        }

        // Every vertex further away from its bone, along the line from the bone.
        private SkinSample Inflated(SkinSample skin, float more)
        {
            var copy = new SkinSample
            {
                Name = skin.Name + " inflated", Bones = skin.Bones, BindPoses = skin.BindPoses, FirstInfluence = skin.FirstInfluence, Influences = skin.Influences,
                BlendShapeCount = skin.BlendShapeCount, Vertices = (Vector3[])skin.Vertices.Clone()
            };
            BodyBones bones = Bones();
            for (int v = 0; v < copy.Vertices.Length; v++)
            {
                Transform bone = copy.Bones[copy.Influences[copy.FirstInfluence[v]].Bone];
                BodyPart part = BodyParts.All.FirstOrDefault(p => bones[p] == bone);
                if (bones[part] != bone || !BodyParts.IsLimb(BodyParts.KindOf(part)) && part != BodyPart.Head) continue;
                Vector3 from = bone.position, to = part == BodyPart.Head ? from + HeadCenter : bones.EndOf(part).position;
                Vector3 point = copy.Vertices[v], way = to - from;
                Vector3 closest = part == BodyPart.Head ? to : from + way * Vector3.Dot(point - from, way) / way.sqrMagnitude;
                copy.Vertices[v] = point + (point - closest).normalized * more;
            }
            return copy;
        }

        private SkinSample Without(SkinSample skin, params string[] bones)
        {
            var kept = Enumerable.Range(0, skin.Vertices.Length)
                .Where(v => !bones.Contains(skin.Bones[skin.Influences[skin.FirstInfluence[v]].Bone].name)).ToArray();
            return new SkinSample
            {
                Name = skin.Name, Bones = skin.Bones, BindPoses = skin.BindPoses, BlendShapeCount = skin.BlendShapeCount,
                Vertices = kept.Select(v => skin.Vertices[v]).ToArray(),
                Influences = kept.Select(v => skin.Influences[skin.FirstInfluence[v]]).ToArray(),
                FirstInfluence = Enumerable.Range(0, kept.Length + 1).ToArray()
            };
        }

        // Bends the limbs, turns the head and moves the character.
        private void Pose()
        {
            _root.localPosition = new Vector3(1f, 0.2f, -3f);
            _root.localRotation = quaternion.EulerZXY(math.radians(new float3(0f, 70f, 0f)));
            Turn("Left Upper Arm", 0f, 0f, 65f);
            Turn("Right Upper Arm", 30f, 20f, -40f);
            Turn("Left Forearm", 0f, 80f, 0f);
            Turn("Left Hand", 20f, 0f, 30f);
            Turn("Left Thigh", -50f, 0f, 0f);
            Turn("Left Calf", 70f, 0f, 0f);
            Turn("Head", 15f, 30f, 0f);
            Turn("Chest", 10f, 0f, 5f);
        }

        private void Turn(string bone, float x, float y, float z) =>
            Bone(bone).localRotation = math.mul(Bone(bone).localRotation, quaternion.EulerZXY(math.radians(new float3(x, y, z))));

        private void AssertLimb(BodyShape[] shapes, BodyPart part, string bone, string end, float radius)
        {
            var shape = World(Bone(bone), shapes[(int)part]);
            Vector3 from = Bone(bone).position, to = Bone(end).position;
            Assert.AreEqual(ColliderShape.Capsule, shapes[(int)part].Shape, part.ToString());
            Assert.AreEqual(radius, shape.Radius, kClose, part.ToString());
            Assert.AreEqual((to - from).magnitude + radius * 2f, shape.Height, kClose * 2f, part.ToString());
            AssertClose((from + to) / 2f, shape.Center, kClose, part.ToString());
            Assert.That(Mathf.Abs(Vector3.Dot(shape.Axis, (to - from).normalized)), Is.GreaterThan(0.9999f), part.ToString());
        }

        private static void AssertSame(BodyShape[] expected, BodyShape[] actual)
        {
            foreach (BodyPart part in BodyParts.All)
            {
                BodyShape a = expected[(int)part], b = actual[(int)part];
                Assert.AreEqual(a.Shape, b.Shape, part.ToString());
                Assert.AreEqual(a.Radius, b.Radius, a.Radius * 0.002f, part.ToString());
                Assert.AreEqual(a.Height, b.Height, a.Radius * 0.004f, part.ToString());
                AssertClose(a.Position, b.Position, a.Radius * 0.004f, part.ToString());
                // Both describe the same axis.
                float3 axisA = math.rotate(quaternion.EulerZXY(math.radians((float3)a.RotationDegrees)), math.up());
                float3 axisB = math.rotate(quaternion.EulerZXY(math.radians((float3)b.RotationDegrees)), math.up());
                Assert.That(math.abs(math.dot(axisA, axisB)), Is.GreaterThan(0.9999f), part.ToString());
            }
        }

        private static void AssertClose(Vector3 expected, Vector3 actual, float tolerance, string message = "") =>
            Assert.LessOrEqual((expected - actual).magnitude, tolerance, $"{message} expected {expected:F4}, was {actual:F4}");
    }
}
