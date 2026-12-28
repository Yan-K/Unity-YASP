using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Tests.Driver
{
    // Other scripts can set a bone to what they have just read from it, like an IK without any weight. That can change the last bits of the
    // numbers, but it isn't an animation, so the chain still swings around the last animated pose. Nobody touches the bones of the twin.
    public class WrittenBackTests : DriverFixture
    {
        public enum Way
        {
            Rotation,

            // -q is the same rotation as q.
            OtherSign,

            // The position in the world, which goes through every object above.
            Position,

            // Both in the world.
            Pose
        }

        public enum Constrained
        {
            No,
            Yes,
            ObjectIsAnimated
        }

        // Until nothing moves any more.
        private const int kLong = 900;

        private static readonly quaternion[] kAnimated = { quaternion.Euler(0.1f, 0.2f, 0.3f), quaternion.Euler(-0.2f, 0.7f, 0.4f), quaternion.Euler(0.3f, -0.1f, -0.5f) };

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        [Test]
        public void ItIsNotAnAnimation([Values] Way way, [Values] bool inEveryFrame, [Values] Constrained constrained, [Values] bool builtAgain)
        {
            Character character = NewHair("Character", constrained), twin = NewHair("Twin", constrained);
            Bend(character, twin);
            for (int frame = 0; frame < 20; frame++)
            {
                if (frame == 0) WriteBack(character, way, true);
                else if (inEveryFrame) WriteBack(character, way, false);
                if (frame == 0 && builtAgain) NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
                YaspSimulation.Simulate(kStep);
                AssertSameHair(twin, character, $"Frame {frame},");
            }
            for (int frame = 0; frame < kLong; frame++)
            {
                if (inEveryFrame) WriteBack(character, way, false);
                YaspSimulation.Simulate(kStep);
            }
            AssertSameHair(twin, character, "In the end,");
            if (constrained != Constrained.No) return;
            for (int i = 0; i < 3; i++)
            {
                AssertSame(kAnimated[i], character.Hair[i].localRotation, $"Hair {i}:");
                AssertSame(new Vector3(0f, 1f, 0f), character.Hair[i].localPosition, $"Hair {i}:");
            }
        }

        // The pose from before that is also the right one when the option is switched on later.
        [Test]
        public void WhileBonesAreAnimatedIsOff([Values] Way way)
        {
            Character character = NewHair("Character");
            YaspSimulation.Simulate(kStep);
            character.Chain.BonesAreAnimated = false;
            Bend(character);
            WriteBack(character, way, true);
            YaspSimulation.Simulate(kStep);
            character.Chain.BonesAreAnimated = true;
            for (int frame = 0; frame < kLong; frame++) YaspSimulation.Simulate(kStep);
            for (int i = 0; i < 3; i++)
            {
                AssertSame(kAnimated[i], character.Hair[i].localRotation, $"Hair {i}:");
                AssertSame(new Vector3(0f, 1f, 0f), character.Hair[i].localPosition, $"Hair {i}:");
            }
        }

        // Without the option, a first bone that something has moved rests there from then on.
        [Test]
        public void AFirstBoneHasNotMoved([Values] Way way, [Values] bool inEveryFrame)
        {
            Character character = NewHair("Character"), twin = NewHair("Twin");
            character.Chain.BonesAreAnimated = twin.Chain.BonesAreAnimated = false;
            Bend(character, twin);
            for (int frame = 0; frame < kLong; frame++)
            {
                if (frame == 0 || inEveryFrame) WriteBack(character, way, frame == 0);
                YaspSimulation.Simulate(kStep);
                AssertSameHair(twin, character, $"Frame {frame},");
            }
        }

        // The bones stay bent and stretched while the chain is off, and swing back to the same pose after that. Something else can still simulate
        // meanwhile.
        [Test]
        public void WhileTheChainIsOff([Values] Way way, [Values] bool bonesAreAnimated, [Values] bool inEveryFrame, [Values("Nothing", "Runs", "Built again")] string other)
        {
            Character character = NewHair("Character"), twin = NewHair("Twin");
            character.Chain.BonesAreAnimated = twin.Chain.BonesAreAnimated = bonesAreAnimated;
            if (other == "Runs") NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
            Bend(character, twin);
            character.Chain.enabled = twin.Chain.enabled = false;

            // Not an even number, or the last sign would be the first one again.
            for (int frame = 0; frame < 21; frame++)
            {
                if (frame == 0 || inEveryFrame) WriteBack(character, way, frame == 0);
                if (frame == 0 && other == "Built again") NewLine(character.Body, "Tail 1", "Tail 2")[0].gameObject.AddComponent<YaspChain>();
                YaspSimulation.Simulate(kStep);
            }
            character.Chain.enabled = twin.Chain.enabled = true;
            for (int frame = 0; frame < kLong; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertSameHair(twin, character, $"Frame {frame},");
            }
            for (int i = 0; i < 3; i++) AssertSame(new Vector3(0f, 1f, 0f), character.Hair[i].localPosition, $"Hair {i}:");
        }

        // In steps that are smaller than what gets lost.
        [Test]
        public void AVerySlowAnimationIsFollowed()
        {
            Character character = NewHair("Character");
            Transform bone = character.Hair[1];
            for (int frame = 0; frame < 3000; frame++)
            {
                quaternion rotation = math.mul(kAnimated[1], quaternion.RotateX(1e-5f * frame));
                var position = new Vector3(2e-6f * frame, 1f, 0f);
                bone.localRotation = rotation;
                bone.localPosition = position;
                YaspSimulation.Simulate(kStep);
                LocalPose input = Input(character.Chain, bone);
                Assert.Less(math.cmax(math.abs(rotation.value - input.Rotation.value)), 2e-5f, $"Rotation, frame {frame}");
                Assert.Less(math.cmax(math.abs((float3)position - input.Position)), 1e-6f, $"Position, frame {frame}");
            }
            Assert.Greater(Quaternion.Angle(kAnimated[1], bone.localRotation), 1f, "It has turned.");
        }

        // A script can also add each step to the position that it finds. The chain already keeps a rotation like that (chain.md, N6).
        [Test]
        public void VerySmallStepsAddUp()
        {
            Character character = NewHair("Character");
            for (int frame = 0; frame < 3000; frame++)
            {
                character.Hair[1].localPosition += new Vector3(2e-6f, 0f, 0f);
                YaspSimulation.Simulate(kStep);
            }
            Assert.AreEqual(0.006f, character.Hair[1].localPosition.x, 1e-4f);
        }

        // An animation can come close to the pose that the chain has just shown.
        [Test]
        public void AnAnimationNextToTheBentPoseCounts()
        {
            Character character = NewHair("Character");
            Bend(character);
            Transform bone = character.Hair[1];
            Quaternion rotation = bone.localRotation * (Quaternion)quaternion.RotateX(math.radians(0.02f));
            Vector3 position = bone.localPosition + new Vector3(0f, 0.001f, 0f);
            bone.localRotation = rotation;
            bone.localPosition = position;
            for (int frame = 0; frame < kLong; frame++) YaspSimulation.Simulate(kStep);
            AssertSame(rotation, bone.localRotation);
            AssertSame(position, bone.localPosition);
        }

        // Away from the center of the world and below a scaled object, where a position loses more on its way there and back. Not so far that this
        // adds up to something in all of the frames: a bone that rests is only where the other script puts it.
        private Character NewHair(string name, Constrained constrained = Constrained.No)
        {
            Transform room = New(name + " room");
            room.localPosition = new Vector3(6.3f, 1.7f, -3.9f);
            room.localRotation = quaternion.Euler(0.2f, 2.1f, -0.1f);
            room.localScale = new Vector3(0.7f, 0.7f, 0.7f);
            Character character = NewCharacter(name);
            character.Body.SetParent(room, false);
            character.Body.localRotation = quaternion.Euler(0.1f, 0.6f, 0.2f);
            character.Chain.TipOffset = new Vector3(0f, 0.5f, 0f);
            character.Chain.ReturnStrength = 0.05f;
            character.Chain.StretchLimit = 1f;
            character.Chain.StretchResponse = 1f;
            character.Chain.BonesAreAnimated = true;
            for (int i = 0; i < 3; i++) character.Hair[i].localRotation = kAnimated[i];
            if (constrained == Constrained.No) return character;
            Transform source = New("Source", character.Head);
            source.localPosition = new Vector3(0.4f, 1.7f, 0.3f);
            source.localRotation = quaternion.Euler(0.4f, 0.1f, 0.9f);
            var constraint = character.Hair[1].gameObject.AddComponent<YaspParentConstraint>();
            constraint.Sources.Add(new ConstraintSource(source));
            constraint.Weight = 0.4f;
            constraint.ObjectIsAnimated = constrained == Constrained.ObjectIsAnimated;
            return character;
        }

        // And stretched.
        private static void Bend(params Character[] characters)
        {
            for (int frame = 0; frame < 3; frame++) YaspSimulation.Simulate(kStep);
            foreach (Character character in characters) character.Head.localRotation = Turned(60f);
            for (int frame = 0; frame < 6; frame++)
            {
                foreach (Character character in characters) character.Body.localPosition += new Vector3(0f, -0.2f, 0f);
                YaspSimulation.Simulate(kStep);
            }
            foreach (Character character in characters)
            {
                Assert.Greater(Quaternion.Angle(kAnimated[0], character.Hair[0].localRotation), 5f, "It is bent.");
                Assert.Greater(character.Hair[2].localPosition.magnitude, 1.05f, "It is stretched.");
            }
        }

        // Changes: makes sure that the last bits aren't the same after that. By itself, only a part of the numbers changes.
        private static void WriteBack(Character character, Way way, bool changes)
        {
            foreach (Transform bone in character.Hair)
            {
                Quaternion rotation = bone.localRotation;
                Vector3 position = bone.localPosition;
                switch (way)
                {
                    case Way.Rotation: bone.localRotation = bone.localRotation; break;
                    case Way.OtherSign: bone.localRotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w); break;
                    case Way.Position: bone.position = bone.position; break;
                    case Way.Pose: bone.SetPositionAndRotation(bone.position, bone.rotation); break;
                }
                for (float more = 1e-7f; changes && way != Way.Position && more < 1e-6f && bone.localRotation.Equals(rotation); more *= 2f)
                    bone.localRotation = new Quaternion(rotation.x + more, rotation.y, rotation.z, rotation.w);
                for (float more = 1e-7f; changes && way >= Way.Position && more < 1e-6f && bone.localPosition.Equals(position); more *= 2f)
                    bone.localPosition = new Vector3(position.x + more, position.y, position.z);
            }
        }

        private static void AssertSameHair(Character expected, Character actual, string when)
        {
            for (int i = 0; i < 3; i++)
            {
                AssertSame(expected.Hair[i].localRotation, actual.Hair[i].localRotation, $"{when} hair {i}:");
                AssertSame(expected.Hair[i].localPosition, actual.Hair[i].localPosition, $"{when} hair {i}:");
            }
        }
    }
}
