using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Tests.Driver
{
    // Constraints that are switched off and on again. The acceptance tests do the same things in their own way, with the same numbers:
    // see ConstraintCaseTests.
    public class ConstraintSwitchTests : DriverFixture
    {
        // What switches it.
        public enum Switch
        {
            Active,
            Component,
            ObjectAbove
        }

        // What happens to the simulation while it is off.
        public enum Meanwhile
        {
            // Nothing is on, so it doesn't run at all.
            Stopped,
            Running,
            BuiltAgain
        }

        // What happens to the list of sources.
        public enum NewSources
        {
            TheSame,
            Swapped,
            OneMore,
            OneLess,
            WithoutTheFirstOfTheSameTwo
        }

        private static readonly Vector3 kOwn = new Vector3(1f, 2f, 3f);

        private Transform _top;
        private Transform _body;
        private Transform _target;
        private Transform _source;
        private YaspPositionConstraint _constraint;

        [SetUp]
        public void BuildScene()
        {
            Settings.Timing = SimulationTiming.Manual;
            _top = New("Top");
            _body = New("Body", _top);
            _target = New("Target", _body);
            _target.localPosition = kOwn;
            _source = New("Source");
            _source.position = new Vector3(10f, 20f, 30f);
            _constraint = _target.gameObject.AddComponent<YaspPositionConstraint>();
            _constraint.Sources.Add(new ConstraintSource(_source));
        }

        // constraints.md, C14 and C19. They don't go back to what they were when it was switched off.
        [Test]
        public void OtherAxesKeepTheirOwnValue([Values] Switch way, [Values] Meanwhile meanwhile)
        {
            _constraint.PositionAxes = new AxisMask(true, false, false);
            Prepare(meanwhile);
            for (int frame = 0; frame < 12; frame++)
            {
                if (frame == 4) Turn(way, false);
                if (frame == 6) Change(meanwhile);
                if (frame == 8) Turn(way, true);
                _target.localPosition = kOwn * (1f + frame);
                YaspSimulation.Simulate(kStep);
                bool on = frame < 4 || frame >= 8;
                AssertSame(new Vector3(on ? 10f : 1f + frame, 2f * (1f + frame), 3f * (1f + frame)), _target.localPosition, $"Frame {frame}:");
            }
        }

        // C14. The ones that are turned off later stay where the constraint has moved them, until something else moves them.
        [Test]
        public void AxesThatAreTurnedOffStay([Values] bool rebuild)
        {
            YaspSimulation.Simulate(kStep);
            YaspSimulation.Simulate(kStep);
            AssertSame(_source.position, _target.localPosition, "Before:");
            _constraint.PositionAxes = new AxisMask(true, false, false);
            if (rebuild) _constraint.Sources.Add(new ConstraintSource(_source));
            for (int frame = 0; frame < 3; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertSame(new Vector3(10f, 20f, 30f), _target.localPosition, $"Frame {frame}:");
            }
            _target.localPosition = new Vector3(7f, 8f, 9f);
            for (int frame = 0; frame < 3; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertSame(new Vector3(10f, 8f, 9f), _target.localPosition, $"Moved, frame {frame}:");
            }
        }

        // C19. Another constraint on the same target still runs, but the part of this one stays.
        [Test]
        public void TheTargetStaysWhenOneOfTwoIsSwitchedOff()
        {
            var turn = _target.gameObject.AddComponent<YaspRotationConstraint>();
            turn.Sources.Add(new ConstraintSource(_source));
            YaspSimulation.Simulate(kStep);
            YaspSimulation.Simulate(kStep);
            _constraint.Active = false;
            _source.SetPositionAndRotation(Vector3.zero, new Quaternion(0f, 0.6f, 0f, 0.8f));
            for (int frame = 0; frame < 3; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertSame(new Vector3(10f, 20f, 30f), _target.localPosition, $"Frame {frame}:");
                AssertSame(_source.rotation, _target.rotation, $"Frame {frame}:");
            }
        }

        // What switches one of several that follow each other in a circle.
        public enum TurnSwitch
        {
            Active,
            Component,
            Weight,
            SourceWeight
        }

        // Two of three follow the next one at a time, and the last one of them follows its own animation or guide. So nothing is late, also in
        // the frame where they change places.
        [Test]
        public void ThreeThatTakeTurnsAreNeverLate([Values] TurnSwitch way, [Values] bool sameRoot, [NUnit.Framework.Range(0, 2)] int start)
        {
            Transform Root(string name) => New(name, sameRoot ? _top : null);
            var objects = new Transform[3];
            var guides = new Transform[3];
            var constraints = new YaspPositionConstraint[3];
            for (int i = 0; i < 3; i++)
            {
                objects[i] = Root("Object " + i);
                guides[i] = New("Guide " + i);
            }
            for (int k = 0; k < 3; k++)
            {
                int i = (start + k) % 3;
                constraints[i] = objects[i].gameObject.AddComponent<YaspPositionConstraint>();
                constraints[i].ObjectIsAnimated = true;
                constraints[i].PositionOffset = new Vector3(0f, 0.5f, 0.1f * i);
                constraints[i].Sources.Add(new ConstraintSource(objects[(i + 1) % 3]));
                if (way == TurnSwitch.SourceWeight) constraints[i].Sources.Add(new ConstraintSource(guides[i], 0f));
            }
            for (int frame = 0; frame < 45; frame++)
            {
                int off = frame / 5 % 3;
                for (int i = 0; i < 3; i++)
                {
                    objects[i].localPosition = new Vector3(2f * i, 0.02f * frame, 0f);
                    guides[i].localPosition = new Vector3(2f * i, 3f, 0.02f * frame);
                    bool isOn = i != off;
                    switch (way)
                    {
                        case TurnSwitch.Active:
                            constraints[i].Active = isOn;
                            break;
                        case TurnSwitch.Component:
                            constraints[i].enabled = isOn;
                            break;
                        case TurnSwitch.Weight:
                            constraints[i].Weight = isOn ? 1f : 0f;
                            break;
                        case TurnSwitch.SourceWeight:
                            constraints[i].Sources[0] = new ConstraintSource(objects[(i + 1) % 3], isOn ? 1f : 0f);
                            constraints[i].Sources[1] = new ConstraintSource(guides[i], isOn ? 0f : 1f);
                            break;
                    }
                }
                Vector3 expected = way == TurnSwitch.SourceWeight ? guides[off].position + constraints[off].PositionOffset : objects[off].position;
                YaspSimulation.Simulate(kStep);
                AssertSame(expected, objects[off].position, $"Frame {frame}, the one that leads:");
                for (int k = 2; k > 0; k--)
                {
                    int i = (off + k) % 3;
                    expected += constraints[i].PositionOffset;
                    AssertSame(expected, objects[i].position, $"Frame {frame}, object {i}:");
                }
            }
        }

        // C16 and C19. It holds the target where it was held before, and not where that is then.
        [Test]
        public void HoldsTheTargetAgain([Values] Switch way, [Values] Meanwhile meanwhile)
        {
            _constraint.HoldInWorld = true;
            Prepare(meanwhile);
            YaspSimulation.Simulate(kStep);
            _body.localPosition = new Vector3(5f, 0f, 0f);
            YaspSimulation.Simulate(kStep);
            AssertSame(kOwn, _target.position, "Held:");

            Turn(way, false);
            YaspSimulation.Simulate(kStep);
            _body.localPosition = Vector3.zero;
            YaspSimulation.Simulate(kStep);
            AssertSame(new Vector3(-4f, 2f, 3f), _target.position, "Off:");

            Change(meanwhile);
            YaspSimulation.Simulate(kStep);
            Turn(way, true);
            YaspSimulation.Simulate(kStep);
            AssertSame(kOwn, _target.position, "Held again:");
            _body.localPosition = new Vector3(0f, 9f, 0f);
            YaspSimulation.Simulate(kStep);
            AssertSame(kOwn, _target.position, "Held again:");
        }

        // C16. The offsets that keep the target where it was let go belong to the objects, wherever those are in the list afterwards.
        [Test]
        public void ReleasedOffsetsStayWithTheirSources([Values] NewSources change)
        {
            Object.DestroyImmediate(_constraint);
            var held = new Vector3(1f, 0f, 0f);
            _target.localPosition = held;
            _source.position = Vector3.zero;
            Transform turned = New("Turned"), idle = New("Idle");
            turned.SetPositionAndRotation(Vector3.zero, new Quaternion(0f, 1f, 0f, 0f));
            idle.position = new Vector3(0f, 5f, 0f);
            var constraint = _target.gameObject.AddComponent<YaspParentConstraint>();
            if (change == NewSources.OneLess) constraint.Sources.Add(new ConstraintSource(idle, 0f));
            if (change == NewSources.WithoutTheFirstOfTheSameTwo)
                constraint.Sources.Add(new ConstraintSource(_source) { PositionOffset = new Vector3(0f, 3f, 0f) });
            constraint.Sources.Add(new ConstraintSource(_source));
            constraint.Sources.Add(new ConstraintSource(turned));
            constraint.HoldInWorld = constraint.RebakeOnRelease = true;
            YaspSimulation.Simulate(kStep);
            constraint.HoldInWorld = false;
            YaspSimulation.Simulate(kStep);
            AssertSame(held, _target.position, "Let go:");

            if (change == NewSources.Swapped) (constraint.Sources[0], constraint.Sources[1]) = (constraint.Sources[1], constraint.Sources[0]);
            else if (change == NewSources.OneMore) constraint.Sources.Insert(0, new ConstraintSource(idle, 0f));
            else if (change != NewSources.TheSame) constraint.Sources.RemoveAt(0);
            for (int frame = 0; frame < 3; frame++)
            {
                YaspSimulation.Simulate(kStep);
                AssertSame(held, _target.position, $"Frame {frame}:");
                AssertSame(Quaternion.identity, _target.rotation, $"Frame {frame}:");
            }
        }

        // C15 and C19.
        [Test]
        public void SmoothingStartsFromWhereTheTargetIsThen([Values] Switch way, [Values] Meanwhile meanwhile)
        {
            _constraint.SmoothingSeconds = 0.5f;
            Prepare(meanwhile);
            for (int frame = 0; frame < 30; frame++)
            {
                if (frame == 10) Turn(way, false);
                if (frame == 12) _target.localPosition = kOwn;
                if (frame == 14) Change(meanwhile);
                if (frame == 16) Turn(way, true);
                YaspSimulation.Simulate(kStep);
                if (frame < 10 || frame >= 16)
                    AssertSame(Vector3.Lerp(_source.position, kOwn, math.exp(-(frame < 10 ? frame + 1 : frame - 15) * kStep / 0.5f)), _target.position, $"Frame {frame}:");
            }
        }

        // C15. Something else moves the target in every frame before the simulation runs, but nothing can be seen of that.
        [Test]
        public void SmoothingOnAnAnimatedTarget()
        {
            _constraint.SmoothingSeconds = 0.5f;
            for (int frame = 0; frame < 10; frame++)
            {
                _target.localPosition = kOwn * (1f + frame);
                YaspSimulation.Simulate(kStep);
                AssertSame(Vector3.Lerp(_source.position, kOwn, math.exp(-(frame + 1) * kStep / 0.5f)), _target.localPosition, $"Frame {frame}:");
            }
        }

        // C15. The new parent is somewhere else, but nothing can be seen of that.
        [Test]
        public void SmoothingGoesOnBelowAnotherParent([Values] bool inAnotherCharacter)
        {
            _constraint.SmoothingSeconds = 0.5f;
            _body.localPosition = new Vector3(5f, 0f, 0f);
            Transform other = New("Other", inAnotherCharacter ? null : _top);
            other.localPosition = new Vector3(0f, -3f, 8f);
            Vector3 start = _target.position;
            for (int frame = 0; frame < 30; frame++)
            {
                if (frame == 10) _target.SetParent(other, true);
                YaspSimulation.Simulate(kStep);
                AssertSame(Vector3.Lerp(_source.position, start, math.exp(-(frame + 1) * kStep / 0.5f)), _target.position, $"Frame {frame}:");
            }
        }

        // Only the object that the component is on counts.
        [Test]
        public void TheObjectOfTheTargetDoesNotCount()
        {
            Transform holder = New("Holder", _top);
            Object.DestroyImmediate(_constraint);
            _constraint = holder.gameObject.AddComponent<YaspPositionConstraint>();
            _constraint.ConstrainedObject = _target;
            _constraint.Sources.Add(new ConstraintSource(_source));
            _body.gameObject.SetActive(false);
            YaspSimulation.Simulate(kStep);
            AssertSame(_source.position, _target.position);

            holder.gameObject.SetActive(false);
            _source.position = Vector3.zero;
            YaspSimulation.Simulate(kStep);
            AssertSame(new Vector3(10f, 20f, 30f), _target.position);
        }

        // Another constraint of the same character keeps the simulation running.
        private void Prepare(Meanwhile meanwhile)
        {
            if (meanwhile == Meanwhile.Stopped) return;
            var other = New("Other", _top).gameObject.AddComponent<YaspPositionConstraint>();
            other.Sources.Add(new ConstraintSource(_source));
        }

        private void Change(Meanwhile meanwhile)
        {
            if (meanwhile == Meanwhile.BuiltAgain) New("New", _top).gameObject.AddComponent<YaspRotationConstraint>().Sources.Add(new ConstraintSource(_source));
        }

        private void Turn(Switch way, bool on)
        {
            if (way == Switch.Active) _constraint.Active = on;
            else if (way == Switch.Component) _constraint.enabled = on;
            else _body.gameObject.SetActive(on);
        }
    }
}
