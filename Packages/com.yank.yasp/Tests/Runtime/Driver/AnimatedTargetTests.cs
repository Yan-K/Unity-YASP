using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Tests.Driver
{
    // Object Is Animated in a scene, where the animated pose has to be told from what the constraint wrote in the last frame. The math is in
    // the editor tests, and EngineOrderTests has a real Animator.
    public class AnimatedTargetTests : DriverFixture
    {
        private const float kWeight = 0.4f;

        private static readonly Vector3 kOwn = new Vector3(1f, 2f, 3f);
        private static readonly Quaternion kOwnTurn = quaternion.Euler(0.3f, 0.5f, -0.2f);

        private Transform _top;
        private Transform _body;
        private Transform _target;
        private Transform _source;
        private YaspParentConstraint _constraint;

        [SetUp]
        public void BuildScene()
        {
            Settings.Timing = SimulationTiming.Manual;
            _top = New("Top");
            _body = New("Body", _top);
            _body.localPosition = new Vector3(0.5f, 0f, 0f);
            _body.localRotation = Turned(30f);
            _target = New("Target", _body);
            Place(kOwn, kOwnTurn);
            _source = New("Source", _top);
            _source.localPosition = new Vector3(-2f, 1f, 4f);
            _source.localRotation = quaternion.Euler(-0.4f, 1.2f, 0.7f);
            _constraint = _target.gameObject.AddComponent<YaspParentConstraint>();
            _constraint.Sources.Add(new ConstraintSource(_source));
            _constraint.ObjectIsAnimated = true;
            _constraint.Weight = kWeight;
        }

        // About one in ten rotations changes in the last bits when it is set again. Other scripts can do that too, with what they have read.
        [Test]
        public void NothingAddsUp([Values] bool writtenBack)
        {
            var random = new Random(7u);
            var targets = new Transform[40];
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i] = New("Target " + i, _body);
                targets[i].localPosition = random.NextFloat3(-2f, 2f);
                targets[i].localRotation = random.NextQuaternionRotation();
                var constraint = targets[i].gameObject.AddComponent<YaspParentConstraint>();
                constraint.Sources.Add(new ConstraintSource(_source));
                constraint.ObjectIsAnimated = true;
                constraint.Weight = i % 4 == 0 ? 0f : 0.5f;
            }
            YaspSimulation.Simulate(kStep);
            var positions = new Vector3[targets.Length];
            var rotations = new Quaternion[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                positions[i] = targets[i].localPosition;
                rotations[i] = targets[i].localRotation;
            }
            for (int frame = 0; frame < 100; frame++)
            {
                if (writtenBack)
                    foreach (Transform target in targets) target.localRotation = target.localRotation;
                YaspSimulation.Simulate(kStep);
            }
            for (int i = 0; i < targets.Length; i++)
            {
                Assert.IsTrue(positions[i].Equals(targets[i].localPosition), targets[i].name);

                // Without any weight, what is written back is the animated pose, so it stays as the other script has rounded it.
                if (i % 4 == 0) Assert.Less(math.length(((quaternion)rotations[i]).value - ((quaternion)targets[i].localRotation).value), 1e-6f, targets[i].name);
                else Assert.IsTrue(rotations[i].Equals(targets[i].localRotation), targets[i].name);
            }
        }

        // That changes the position too, and more of it the further away the world has its center.
        [Test]
        public void NothingAddsUpThroughTheWorld([Values(0f, kWeight, 1f)] float weight, [Values(0f, 20f)] float place)
        {
            _constraint.Weight = weight;
            _top.localPosition = new Vector3(place, 0f, -place);
            _top.localRotation = quaternion.Euler(0.3f, -0.8f, 0.1f);
            YaspSimulation.Simulate(kStep);
            for (int frame = 0; frame < 200; frame++)
            {
                _target.SetPositionAndRotation(_target.position, _target.rotation);
                YaspSimulation.Simulate(kStep);
                AssertBlended(kOwn, kOwnTurn, weight, $"Frame {frame}:");
            }
        }

        // Such as an Animator that is switched off. The target keeps its last animated pose.
        [Test]
        public void TheAnimationStops([Values(0f, kWeight, 1f)] float weight)
        {
            _constraint.Weight = weight;
            for (int frame = 0; frame < 30; frame++)
            {
                int moved = Mathf.Min(frame, 10);
                Vector3 position = kOwn * (1f + 0.1f * moved);
                Quaternion rotation = kOwnTurn * Turned(5f * moved);
                if (frame <= 10) Place(position, rotation);
                YaspSimulation.Simulate(kStep);
                AssertBlended(position, rotation, weight, $"Frame {frame}:");
            }
        }

        // Most animations only turn bones.
        [Test]
        public void EachPartByItself()
        {
            for (int frame = 0; frame < 10; frame++)
            {
                Quaternion rotation = kOwnTurn * Turned(5f * frame);
                _target.localRotation = rotation;
                YaspSimulation.Simulate(kStep);
                AssertBlended(kOwn, rotation, kWeight, $"Frame {frame}:");
            }
        }

        // For effects that fade in and out on top of an animation.
        [Test]
        public void TheWeightIsAnimated([Values(0f, 0.3f)] float smoothing)
        {
            _constraint.SmoothingSeconds = smoothing;
            for (int frame = 0; frame < 40; frame++)
            {
                float weight = frame < 5 ? 0f : frame < 15 ? 0.1f * (frame - 5) : frame < 25 ? 0.1f * (25 - frame) : 0f;
                Vector3 position = kOwn * (1f + 0.1f * frame);
                Quaternion rotation = kOwnTurn * Turned(3f * frame);
                Place(position, rotation);
                _constraint.Weight = weight;
                YaspSimulation.Simulate(kStep);
                if (weight == 0f) Assert.AreEqual(position, _target.localPosition);
                if (weight == 0f || smoothing == 0f) AssertBlended(position, rotation, weight, $"Frame {frame}:");
            }
        }

        // While it is off, the target stays where it is. Nothing has moved it, so it still has the same animated pose after that.
        [Test]
        public void SwitchedOffAndOn([Values] ConstraintSwitchTests.Switch way, [Values] ConstraintSwitchTests.Meanwhile meanwhile)
        {
            if (meanwhile != ConstraintSwitchTests.Meanwhile.Stopped) Follow(New("Other", _top));
            YaspSimulation.Simulate(kStep);
            for (int round = 0; round < 4; round++)
            {
                Turn(way, false);
                YaspSimulation.Simulate(kStep);
                if (meanwhile == ConstraintSwitchTests.Meanwhile.BuiltAgain) Follow(New("New", _top));
                YaspSimulation.Simulate(kStep);
                AssertBlended(kOwn, kOwnTurn, kWeight, $"Off, round {round}:");
                Turn(way, true);
                YaspSimulation.Simulate(kStep);
                AssertBlended(kOwn, kOwnTurn, kWeight, $"On, round {round}:");
            }
            Turn(way, false);
            YaspSimulation.Simulate(kStep);
            Place(2f * kOwn, Turned(10f));
            YaspSimulation.Simulate(kStep);
            Turn(way, true);
            for (int frame = 0; frame < 3; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertBlended(2f * kOwn, Turned(10f), kWeight, "Moved while it was off:");
            }
        }

        // It knows the animated pose all the time, also while it blends with the rest pose.
        [Test]
        public void TheOptionIsSwitchedWhileItRuns()
        {
            for (int frame = 0; frame < 12; frame++)
            {
                bool on = frame / 3 % 2 == 1;
                _constraint.ObjectIsAnimated = on;
                YaspSimulation.Simulate(kStep);
                AssertBlended(on ? kOwn : Vector3.zero, on ? kOwnTurn : Quaternion.identity, kWeight, $"Frame {frame}:");
            }
        }

        // The pose that it has below the new parent counts as the animated one, unless the numbers stay the same.
        [Test]
        public void AnotherParent([Values] bool staysInPlace, [Values(0f, kWeight, 1f)] float weight, [Values] bool inAnotherCharacter)
        {
            _constraint.Weight = weight;
            Transform other = New("Other", inAnotherCharacter ? null : _top);
            other.localPosition = new Vector3(0f, -3f, 8f);
            other.localRotation = Turned(-70f);
            for (int frame = 0; frame < 3; frame++) YaspSimulation.Simulate(kStep);
            Vector3 place = _target.position;
            _target.SetParent(other, staysInPlace);
            Vector3 position = staysInPlace ? _target.localPosition : kOwn;
            Quaternion rotation = staysInPlace ? _target.localRotation : kOwnTurn;
            for (int frame = 0; frame < 3; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertBlended(position, rotation, weight, $"Frame {frame}:");
                if (staysInPlace && weight != kWeight) AssertSame(place, _target.position, $"Frame {frame}:");
            }
        }

        // Far enough for another origin. Everything is relative to what is above it.
        [Test]
        public void TheCharacterIsSuddenlySomewhereElse([Values(0f, 0.3f)] float smoothing)
        {
            _constraint.SmoothingSeconds = smoothing;
            for (int frame = 0; frame < 200; frame++) YaspSimulation.Simulate(kStep);
            AssertBlended(kOwn, kOwnTurn, kWeight, "Before:");
            _top.position = new Vector3(200f, 0f, -100f);
            for (int frame = 0; frame < 3; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertBlended(kOwn, kOwnTurn, kWeight, $"Frame {frame}:");
            }
        }

        [Test]
        public void TheSourceIsDestroyed([Values(0f, 0.3f)] float smoothing)
        {
            _constraint.SmoothingSeconds = smoothing;
            for (int frame = 0; frame < 3; frame++) YaspSimulation.Simulate(kStep);
            Object.DestroyImmediate(_source.gameObject);
            for (int frame = 0; frame < 3; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertSame(kOwn, _target.localPosition, $"Frame {frame}:");
                AssertSame(kOwnTurn, _target.localRotation, $"Frame {frame}:");
            }
        }

        [Test]
        public void ASecondConstraintGoesOnFromTheFirst()
        {
            Transform goal = New("Goal", _body);
            goal.localPosition = new Vector3(0f, 8f, 0f);
            var second = _target.gameObject.AddComponent<YaspPositionConstraint>();
            second.Sources.Add(new ConstraintSource(goal));
            second.ObjectIsAnimated = true;
            second.Weight = 0.5f;
            for (int frame = 0; frame < 10; frame++)
            {
                int moved = Mathf.Min(frame, 5);
                Vector3 position = kOwn * (1f + 0.1f * moved);
                if (frame <= 5) _target.localPosition = position;
                YaspSimulation.Simulate(kStep);
                AssertSame(Vector3.Lerp(Vector3.Lerp(position, _body.InverseTransformPoint(_source.position), kWeight), goal.localPosition, 0.5f), _target.localPosition, $"Frame {frame}:");
            }
        }

        // The bones hang straight from the target, so they don't swing. Switching the chain on looks for bones that something has moved meanwhile,
        // but what the constraint wrote there is still not an animated pose.
        [Test]
        public void OnABoneOfAChain([Values] bool bonesAreAnimated, [Values("Nothing", "Chain", "Both", "Object")] string switched)
        {
            NewLine(_target, "Bone 1", "Bone 2");
            var chain = _target.gameObject.AddComponent<YaspChain>();
            chain.BonesAreAnimated = bonesAreAnimated;
            for (int frame = 0; frame < 5; frame++) YaspSimulation.Simulate(kStep);
            AssertBlended(kOwn, kOwnTurn, kWeight, "Before:");
            for (int round = 0; round < 4 && switched != "Nothing"; round++)
            {
                foreach (bool on in new[] { false, true })
                {
                    if (switched == "Object") _body.gameObject.SetActive(on);
                    else chain.enabled = on;
                    if (switched == "Both") _constraint.enabled = on;
                    for (int frame = 0; frame < 3; frame++) YaspSimulation.Simulate(kStep);
                    AssertBlended(kOwn, kOwnTurn, kWeight, $"Round {round}, {(on ? "on" : "off")}:");
                }
            }

            // And something does animate it.
            Place(2f * kOwn, Turned(10f));
            for (int frame = 0; frame < 1200; frame++) YaspSimulation.Simulate(kStep);
            AssertBlended(2f * kOwn, Turned(10f), kWeight, "After:");
        }

        private void Place(Vector3 position, Quaternion rotation)
        {
            _target.localPosition = position;
            _target.localRotation = rotation;
        }

        private void Follow(Transform obj) => obj.gameObject.AddComponent<YaspPositionConstraint>().Sources.Add(new ConstraintSource(_source));

        private void Turn(ConstraintSwitchTests.Switch way, bool on)
        {
            if (way == ConstraintSwitchTests.Switch.Active) _constraint.Active = on;
            else if (way == ConstraintSwitchTests.Switch.Component) _constraint.enabled = on;
            else _body.gameObject.SetActive(on);
        }

        private void AssertBlended(Vector3 position, Quaternion rotation, float weight, string when)
        {
            Transform parent = _target.parent;
            AssertSame(Vector3.Lerp(position, parent.InverseTransformPoint(_source.position), weight), _target.localPosition, when);
            quaternion goal = math.mul(math.conjugate(parent.rotation), _source.rotation);
            AssertSame(math.nlerp(rotation, goal, weight), _target.localRotation, when);
        }
    }
}
