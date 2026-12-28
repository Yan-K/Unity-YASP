using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;
using Object = UnityEngine.Object;
using Random = Unity.Mathematics.Random;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // The preview shows the same motion as Play Mode, and all that is left of it are the settings that were changed meanwhile.
    public class PreviewMotionTests : SceneFixture
    {
        private const float kFrame = 1f / 60f;

        private Transform _body;
        private Transform _head;
        private Transform[] _hair;
        private Transform _hat;
        private YaspChain _chain;
        private Transform[] _all;
        private LocalPose[] _original;

        private static CharacterPreview Preview => CharacterPreview.instance;

        private static Type[] AllConstraints => new[]
        {
            typeof(YaspPositionConstraint), typeof(YaspRotationConstraint), typeof(YaspScaleConstraint), typeof(YaspParentConstraint),
            typeof(YaspAimConstraint), typeof(YaspLookAtConstraint)
        };

        [SetUp]
        public void NewCharacter()
        {
            _body = New("Body");
            _head = New("Head", _body);
            _head.localPosition = new Vector3(0f, 1.5f, 0f);
            // Sideways, so that gravity can bend it.
            _head.localRotation = quaternion.RotateZ(1.4f);
            _hair = NewLine(_head, "Hair 1", "Hair 2", "Hair 3");
            _hair[1].localRotation = quaternion.RotateX(0.3f);
            _hair[2].localScale = new Vector3(1f, 2f, 3f);
            _chain = _hair[0].gameObject.AddComponent<YaspChain>();
            _chain.Gravity = 1f;
            _hat = New("Hat", _body);
            _hat.localPosition = new Vector3(0.3f, 0.2f, 0.1f);
            _hat.localRotation = quaternion.RotateY(0.7f);
            _hat.localScale = new Vector3(1.1f, 0.9f, 1.2f);
            TakeOriginals();
        }

        [TearDown]
        public void StopPreview()
        {
            Preview.Stop();
            Undo.ClearAll();
            YaspSimulation.ReplaceDriver(null);
        }

        [Test]
        public void HairSwings()
        {
            float before = _hair[2].position.y;
            Preview.Show(_body);
            var heights = new List<float>();
            for (int i = 0; i < 60; i++)
            {
                PlayFrames(1);
                heights.Add(_hair[2].position.y);
            }
            Assert.Less(heights.Min(), before - 0.1f);
            Assert.Greater(heights.Distinct().Count(), 10);
            PlayFrames(1);
            float3 fromRoot = _hair[0].InverseTransformPoint(_hair[1].position);
            Assert.Less(math.distance(new float3(0f, 1f, 0f), fromRoot), 1e-4f, "Its bones keep their length.");
            StopAndCompare();
        }

        // With something of every kind, and frames that don't fit the steps.
        [Test]
        public void PlayModeMovesTheSameWay()
        {
            var constraint = _hat.gameObject.AddComponent<YaspParentConstraint>();
            constraint.Sources.Add(new ConstraintSource(_hair[2], 0.5f));
            var ball = New("Ball", _head).gameObject.AddComponent<YaspCollider>();
            ball.transform.position = _hair[1].position + new Vector3(0f, -0.4f, 0f);
            ball.Radius = 0.3f;
            _chain.Radius = 0.05f;
            _chain.Colliders = new[] { ball };
            TakeOriginals();

            List<LocalPose> Play(Action<float> advance)
            {
                var poses = new List<LocalPose>();
                for (int i = 0; i < 90; i++)
                {
                    _body.localPosition = new Vector3(math.sin(0.1f * i), 0f, 0f);
                    advance(i % 3 == 0 ? 0.03f : 0.011f);
                    poses.AddRange(_all.Select(PreviewPoses.Read));
                }
                _body.localPosition = Vector3.zero;
                return poses;
            }
            Preview.Show(_body);
            List<LocalPose> shown = Play(Preview.Advance);
            StopAndCompare();

            YaspSettings settings = Track(ScriptableObject.CreateInstance<YaspSettings>());
            settings.Timing = SimulationTiming.Manual;
            var driver = new SimulationDriver { Settings = settings };
            YaspSimulation.ReplaceDriver(driver);
            foreach (YaspComponent component in new YaspComponent[] { _chain, constraint, ball }) driver.Enabled(component);
            List<LocalPose> played = Play(YaspSimulation.Simulate);
            for (int i = 0; i < shown.Count; i++)
            {
                string message = $"Frame {i / _all.Length}, {_all[i % _all.Length].name}";
                PoseAssert.Near(played[i].Position, shown[i].Position, 1e-4f, message);
                PoseAssert.Near(played[i].Rotation, shown[i].Rotation, 1e-4f, message);
                PoseAssert.Near(played[i].Scale, shown[i].Scale, 1e-4f, message);
            }

            _chain.Colliders = null;
            Preview.Show(_body);
            CollectionAssert.AreNotEqual(Play(Preview.Advance), shown, "The ball has to be in the way.");
        }

        [Test]
        public void ConstraintsFollow([ValueSource(nameof(AllConstraints))] Type type)
        {
            Vector3 size = _hat.localScale;
            var constraint = (YaspConstraint)_hat.gameObject.AddComponent(type);
            constraint.Sources.Add(new ConstraintSource(_hair[2]));
            Preview.Show(_body);
            for (int i = 0; i < 40; i++)
            {
                PlayFrames(1);
                float3 toSource = math.normalize((float3)_hair[2].position - (float3)_hat.position);
                if (constraint is YaspPositionConstraint || constraint is YaspParentConstraint)
                    Assert.Less(math.distance(_hair[2].position, _hat.position), 1e-4f, $"Frame {i}");
                if (constraint is YaspRotationConstraint || constraint is YaspParentConstraint)
                    Assert.Greater(math.abs(math.dot(_hair[2].rotation, (quaternion)_hat.rotation)), 1f - 1e-5f, $"Frame {i}");
                if (constraint is YaspScaleConstraint)
                    Assert.AreNotEqual(size, _hat.localScale);
                if (constraint is YaspAimConstraint aim)
                    Assert.Greater(math.dot(toSource, math.mul(_hat.rotation, math.normalize(aim.AimAxis))), 1f - 1e-5f, $"Frame {i}");
                if (constraint is YaspLookAtConstraint)
                    Assert.Greater(math.dot(toSource, math.mul(_hat.rotation, new float3(0f, 0f, 1f))), 1f - 1e-5f, $"Frame {i}");
            }
            StopAndCompare();
        }

        // Every frame starts from the poses of the scene, so those are the animated ones. Also after it was built again.
        [Test]
        public void AnAnimatedTargetBlendsWithThePoseOfTheScene([ValueSource(nameof(AllConstraints))] Type type, [Values(0f, 0.4f)] float weight)
        {
            Transform source = New("Source");
            source.position = new Vector3(2f, 3f, 1f);
            source.localRotation = quaternion.Euler(0.2f, -0.5f, 0.9f);
            source.localScale = new Vector3(2f, 1f, 3f);
            var constraint = (YaspConstraint)_hat.gameObject.AddComponent(type);
            constraint.Sources.Add(new ConstraintSource(source));
            constraint.ObjectIsAnimated = true;
            LocalPose original = PreviewPoses.Read(_hat);
            Preview.Show(_body);
            PlayFrames(1);
            LocalPose followed = PreviewPoses.Read(_hat);
            Assert.AreNotEqual(original, followed);
            constraint.Weight = weight;
            for (int i = 0; i < 20; i++)
            {
                if (i == 10) New("New", _body).gameObject.AddComponent<YaspScaleConstraint>().Sources.Add(new ConstraintSource(source));
                PlayFrames(1);
                LocalPose now = PreviewPoses.Read(_hat);
                PoseAssert.Near(math.lerp(original.Position, followed.Position, weight), now.Position, 1e-5f, $"Position in frame {i}");
                PoseAssert.Near(math.nlerp(original.Rotation, followed.Rotation, weight), now.Rotation, 1e-5f, $"Rotation in frame {i}");
                PoseAssert.Near(math.lerp(original.Scale, followed.Scale, weight), now.Scale, 1e-5f, $"Scale in frame {i}");
            }
            StopAndCompare();
        }

        // The source is an object that the user moves.
        [Test]
        public void AConstraintAndPhysicsCanShareABone()
        {
            Transform source = New("Source");
            source.position = new Vector3(2f, 0f, 0f);
            _hair[0].gameObject.AddComponent<YaspPositionConstraint>().Sources.Add(new ConstraintSource(source));
            Preview.Show(_body);
            for (int i = 0; i < 40; i++)
            {
                source.position += new Vector3(0.05f, 0f, 0f);
                PlayFrames(1);
                Assert.Less(math.distance(source.position, _hair[0].position), 1e-4f, $"Frame {i}");
            }
            Assert.AreNotEqual(_original[Array.IndexOf(_all, _hair[0])].Rotation, PreviewPoses.Read(_hair[0]).Rotation);
            StopAndCompare();
            Assert.AreEqual(2f + 40 * 0.05f, source.position.x, 1e-4f, "That is an edit of the user.");
        }

        [Test]
        public void CollidersAreInTheWay()
        {
            const float radius = 0.3f;
            // Bones without one don't collide.
            _chain.Radius = 0.05f;
            Preview.Show(_body);
            PlayFrames(300);
            var ball = New("Ball").gameObject.AddComponent<YaspCollider>();
            ball.transform.position = _hair[2].position;
            StopAndCompare();

            ball.Radius = radius;
            _chain.Colliders = new[] { ball };
            float Distance() => math.distance(_hair[2].position, ball.transform.position);
            Preview.Show(_body);
            PlayFrames(300);
            Assert.Greater(Distance(), radius - 0.01f);
            ball.enabled = false;
            PlayFrames(300);
            Assert.Less(Distance(), 0.1f);
            ball.enabled = true;
            PlayFrames(60);
            Assert.Greater(Distance(), radius - 0.01f);
            StopAndCompare();
        }

        // Other characters don't move in the preview, but their hands are there. Everything can change while it runs.
        [Test]
        public void GlobalCollidersAreInTheWay([Values] bool ofAnotherCharacter)
        {
            const float radius = 0.3f;
            _chain.Radius = 0.05f;
            Preview.Show(_body);
            PlayFrames(300);
            Vector3 end = _hair[2].position;
            StopAndCompare();

            Transform parent = ofAnotherCharacter ? New("Another") : _body;
            var ball = New("Ball", parent).gameObject.AddComponent<YaspCollider>();
            ball.transform.position = end;
            ball.Radius = radius;
            float Distance() => math.distance(_hair[2].position, ball.transform.position);
            Preview.Show(_body);
            PlayFrames(300);
            Assert.Less(Distance(), 0.1f, "Not global:");
            ball.IsGlobal = true;
            PlayFrames(60);
            Assert.Greater(Distance(), radius - 0.01f, "Global:");
            ball.IsGlobal = false;
            PlayFrames(300);
            Assert.Less(Distance(), 0.1f, "Not global any more:");
            ball.IsGlobal = true;
            PlayFrames(60);
            Assert.Greater(Distance(), radius - 0.01f, "Global again:");
            ball.enabled = false;
            PlayFrames(300);
            Assert.Less(Distance(), 0.1f, "Switched off:");
            ball.enabled = true;
            PlayFrames(60);
            Assert.Greater(Distance(), radius - 0.01f, "Switched on:");
            _chain.UseGlobalColliders = false;
            PlayFrames(300);
            Assert.Less(Distance(), 0.1f, "The chain doesn't use them:");
            _chain.UseGlobalColliders = true;
            PlayFrames(60);
            Assert.Greater(Distance(), radius - 0.01f, "It does again:");

            // The user moves it away, and back by moving what it hangs from.
            parent.position += new Vector3(0f, 5f, 0f);
            if (!ofAnotherCharacter) ball.transform.position = end + new Vector3(0f, 5f, 0f);
            PlayFrames(300);
            if (ofAnotherCharacter) Assert.Less(math.distance(_hair[2].position, end), 0.1f, "Moved away:");
            parent.position -= new Vector3(0f, 5f, 0f);
            ball.transform.position = end;
            PlayFrames(60);
            Assert.Greater(Distance(), radius - 0.01f, "Moved back:");

            UnityEngine.Object.DestroyImmediate(ball.gameObject);
            PlayFrames(300);
            Assert.Less(math.distance(_hair[2].position, end), 0.1f, "Deleted:");
            StopAndCompare();
        }

        [Test]
        public void GlobalCollidersFreeTheirMemory()
        {
            NativeLeakDetectionMode before = NativeLeakDetection.Mode;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.Enabled;
            try
            {
                UnsafeUtility.CheckForLeaks();
                Preview.Show(_body);
                for (int round = 0; round < 3; round++)
                {
                    New("Ball " + round, round == 1 ? _hair[1] : null).gameObject.AddComponent<YaspCollider>().IsGlobal = true;
                    PlayFrames(2);
                    _chain.TipOffset += Vector3.up;
                    PlayFrames(2);
                }
                Preview.Stop();
                Assert.AreEqual(0, UnsafeUtility.CheckForLeaks());
            }
            finally
            {
                NativeLeakDetection.Mode = before;
            }
        }

        [Test]
        public void GlobalCollidersOnBonesAreLeftOutByTheirOwnChain()
        {
            _chain.Radius = 0.05f;
            List<LocalPose> Play()
            {
                var poses = new List<LocalPose>();
                Preview.Show(_body);
                for (int i = 0; i < 60; i++)
                {
                    PlayFrames(1);
                    poses.AddRange(_hair.Select(PreviewPoses.Read));
                }
                StopAndCompare();
                return poses;
            }
            List<LocalPose> without = Play();
            var ball = _hair[1].gameObject.AddComponent<YaspCollider>();
            ball.Radius = 0.3f;
            ball.IsGlobal = true;
            CollectionAssert.AreEqual(without, Play());
        }

        // The rest pose is always the one in the scene, and never what the preview showed last.
        [Test]
        public void StartingAgainIsTheSame([Values] bool stopFirst)
        {
            _hat.gameObject.AddComponent<YaspParentConstraint>().Sources.Add(new ConstraintSource(_hair[2], 0.5f));
            List<LocalPose> Play()
            {
                var poses = new List<LocalPose>();
                Preview.Show(_body);
                for (int i = 0; i < 40; i++)
                {
                    PlayFrames(1);
                    poses.AddRange(_all.Select(PreviewPoses.Read));
                }
                return poses;
            }
            List<LocalPose> first = Play();
            if (stopFirst) StopAndCompare();
            CollectionAssert.AreEqual(first, Play());
            StopAndCompare();
        }

        [Test]
        public void SwitchingOnStartsFromTheRestPose()
        {
            List<LocalPose> Play()
            {
                var poses = new List<LocalPose>();
                for (int i = 0; i < 10; i++)
                {
                    PlayFrames(1);
                    poses.AddRange(_hair.Select(PreviewPoses.Read));
                }
                return poses;
            }
            Preview.Show(_body);
            List<LocalPose> first = Play();
            _chain.enabled = false;
            PlayFrames(1);
            foreach (Transform bone in _hair) AssertOriginal(bone);
            _chain.enabled = true;
            List<LocalPose> second = Play();
            for (int i = 0; i < first.Count; i++)
                PoseAssert.Near(first[i].Rotation, second[i].Rotation, 1e-4f, $"Frame {i / _hair.Length}, {_hair[i % _hair.Length].name}");
        }

        [Test]
        public void ChangedSettingsStay()
        {
            var constraint = _hat.gameObject.AddComponent<YaspPositionConstraint>();
            constraint.Sources.Add(new ConstraintSource(_hair[2]));
            Preview.Show(_body);
            PlayFrames(10);
            constraint.PositionOffset = new Vector3(0f, 3f, 0f);
            PlayFrames(1);
            Assert.Less(math.distance(_hair[2].position + constraint.PositionOffset, _hat.position), 1e-4f);
            constraint.Weight = 0f;
            PlayFrames(1);
            Assert.AreEqual(constraint.RestPosition, _hat.localPosition);
            constraint.Active = false;
            PlayFrames(1);
            AssertOriginal(_hat);
            _chain.Gravity = 0f;
            PlayFrames(600);
            float turned = math.abs(math.dot(_original[Array.IndexOf(_all, _hair[0])].Rotation, PreviewPoses.Read(_hair[0]).Rotation));
            Assert.Greater(turned, 1f - 1e-4f, "Nothing pulls it down any more.");
            StopAndCompare();
            Assert.AreEqual(new Vector3(0f, 3f, 0f), constraint.PositionOffset);
            Assert.AreEqual(0f, constraint.Weight);
            Assert.IsFalse(constraint.Active);
            Assert.AreEqual(0f, _chain.Gravity.Value);
        }

        // Such as to line it up again before Activate.
        [Test]
        public void TheObjectOfAConstraintThatIsOffCanBeMoved([Values] bool component)
        {
            var constraint = _hat.gameObject.AddComponent<YaspParentConstraint>();
            constraint.Sources.Add(new ConstraintSource(_hair[2]));
            Preview.Show(_body);
            PlayFrames(10);
            Assert.AreNotEqual(_original[Array.IndexOf(_all, _hat)], PreviewPoses.Read(_hat));
            if (component) constraint.enabled = false;
            else constraint.Active = false;
            PlayFrames(1);
            AssertOriginal(_hat);

            Undo.IncrementCurrentGroup();
            Undo.RecordObject(_hat, "Edit");
            _hat.localPosition = new Vector3(3f, 2f, 1f);
            _hat.localRotation = quaternion.RotateX(0.6f);
            LocalPose edited = PreviewPoses.Read(_hat);
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            PlayFrames(5);
            Assert.AreEqual(edited, PreviewPoses.Read(_hat));

            constraint.enabled = constraint.Active = true;
            PlayFrames(1);
            Assert.Less(math.distance(_hair[2].position, _hat.position), 1e-4f);
            Assert.AreEqual(edited, Preview.ReadOriginal(_hat));
            Preview.Stop();
            Assert.AreEqual(edited, PreviewPoses.Read(_hat));
            Undo.PerformUndo();
            foreach (Transform bone in _all) AssertOriginal(bone);
        }

        // Whatever is still on writes over an edit in the next frame, as always.
        [Test]
        public void AnObjectThatSomethingElseMovesStaysPartOfThePreview()
        {
            Transform source = New("Source");
            source.position = new Vector3(2f, 0f, 0f);
            var constraint = _hair[0].gameObject.AddComponent<YaspPositionConstraint>();
            constraint.Sources.Add(new ConstraintSource(source));
            Preview.Show(_body);
            PlayFrames(10);
            constraint.Active = false;
            PlayFrames(1);
            _hair[0].localPosition += Vector3.one;
            _hair[0].localRotation = quaternion.RotateX(0.6f);
            PlayFrames(1);
            StopAndCompare();
        }

        // What the Activate button of a constraint does. PreviewSceneTests has the button itself.
        [Test]
        public void ActivateUsesThePosesOfTheScene()
        {
            var constraint = _hat.gameObject.AddComponent<YaspPositionConstraint>();
            constraint.Sources.Add(new ConstraintSource(_hair[2]));
            constraint.Active = false;
            ConstraintActivation expected = ConstraintActivation.Find(constraint);
            Preview.Show(_body);
            PlayFrames(30);
            Assert.AreNotEqual(expected.PositionOffset, ConstraintActivation.Find(constraint).PositionOffset);

            Preview.PutBack();
            ConstraintActivation found = ConstraintActivation.Find(constraint);
            Assert.AreEqual(expected.RestPosition, found.RestPosition);
            Assert.AreEqual(expected.PositionOffset, found.PositionOffset);
            constraint.RestPosition = found.RestPosition;
            constraint.PositionOffset = found.PositionOffset;
            constraint.Active = constraint.Locked = true;
            PlayFrames(1);
            Assert.IsTrue(Preview.IsOn);
            Assert.Less(math.distance(_hair[2].position + found.PositionOffset, _hat.position), 1e-4f);
            StopAndCompare();
            Assert.AreEqual(expected.PositionOffset, constraint.PositionOffset);
            Assert.IsTrue(constraint.Active);
        }

        // The values of its parameters belong to the user, also while nothing plays.
        [Test]
        public void NothingGetsToTheAnimator()
        {
            var controller = Track(new AnimatorController());
            controller.AddLayer("Base");
            foreach (string name in new[] { "Angle", "Stretch", "Squash" }) controller.AddParameter(name, AnimatorControllerParameterType.Float);
            var animator = _body.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.Rebind();
            animator.Update(0f);
            foreach (string name in new[] { "Angle", "Stretch", "Squash" }) animator.SetFloat(Animator.StringToHash(name), 0.3f);
            void AssertParameters()
            {
                foreach (string name in new[] { "Angle", "Stretch", "Squash" }) Assert.AreEqual(0.3f, animator.GetFloat(name), name);
            }

            var output = _hair[0].gameObject.AddComponent<YaspAnimatorOutput>();
            output.Chain = _chain;
            output.Animator = animator;
            output.AngleParameter = "Angle";
            output.StretchParameter = "Stretch";
            output.SquashParameter = "Squash";
            // Unity doesn't do this outside of Play Mode, but a script could.
            typeof(YaspAnimatorOutput).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(output, null);
            int calls = 0;
            YaspSimulation.AfterSimulate += () => calls++;

            Preview.Show(_body);
            for (int i = 0; i < 40; i++)
            {
                PlayFrames(1);
                AssertParameters();
                Assert.AreEqual(default(ChainOutputs), _chain.Outputs);
            }
            Assert.AreNotEqual(_original[Array.IndexOf(_all, _hair[0])], PreviewPoses.Read(_hair[0]));
            StopAndCompare();
            AssertParameters();
            Assert.AreEqual(default(ChainOutputs), _chain.Outputs);
            Assert.AreEqual(0, calls);
        }

        // What Clear Parent does, and scripts that leave the local pose alone.
        [Test]
        public void MovedBonesKeepThePlaceFromTheScene([Values(0, 1)] int bone, [Values] bool keepsPlace, [Values] bool afterAFrame)
        {
            Transform moved = _hair[bone];
            Vector3 position = moved.position;
            quaternion rotation = moved.rotation;
            LocalPose local = PreviewPoses.Read(moved);
            Preview.Show(_body);
            PlayFrames(20);
            moved.SetParent(_body, keepsPlace);
            if (afterAFrame) PlayFrames(3);
            Preview.Stop();
            if (keepsPlace)
            {
                Assert.Less(math.distance(position, moved.position), 1e-4f);
                Assert.Greater(math.abs(math.dot(rotation, moved.rotation)), 1f - 1e-5f);
            }
            else Assert.AreEqual(local, PreviewPoses.Read(moved));
            foreach (Transform other in _all.Where(other => other != moved)) AssertOriginal(other);
        }

        // Also if only something above it is shown with another scale.
        [Test]
        public void MovedObjectsKeepTheScaleFromTheScene([Values] bool scaledAbove, [Values] bool afterAFrame)
        {
            Transform moved = NewScaled(scaledAbove, new Vector3(2f, 2f, 2f), out Transform above);
            Preview.Show(_body);
            PlayFrames(5);
            Assert.Less(math.distance(6f, moved.lossyScale), 1e-4f);
            moved.SetParent(_body, true);
            Assert.Less(math.distance(6f, moved.localScale), 1e-4f);
            if (afterAFrame) PlayFrames(3);
            Preview.Stop();
            Assert.Less(math.distance(2f, moved.localScale), 1e-4f);
            Assert.Less(math.distance(new float3(0f, 2f, 0f), moved.localPosition), 1e-4f);
            Assert.AreEqual(new Vector3(2f, 2f, 2f), above.localScale);
        }

        // The same as moving it without the preview, also where Unity can't keep the shape because it would be skewed.
        [Test]
        public void MovedObjectsKeepASkewedScaleFromTheScene([Values] bool scaledAbove, [Values] bool toTheTop)
        {
            Transform moved = NewScaled(scaledAbove, new Vector3(2f, 0.5f, 1.5f), out Transform above);
            moved.localRotation = quaternion.Euler(0.3f, 0.5f, -0.7f);
            moved.localScale = new Vector3(1f, 2f, 0.7f);
            Transform parent = toTheTop ? null : _hat;
            Transform twin = New("Twin", above);
            PreviewPoses.WriteExactly(twin, PreviewPoses.Read(moved));
            twin.SetParent(parent, true);
            Preview.Show(_body);
            PlayFrames(5);
            moved.SetParent(parent, true);
            Assert.Greater(math.distance(twin.localScale, moved.localScale), 0.1f);
            Preview.Stop();
            PoseAssert.Near(twin.localPosition, moved.localPosition, 1e-4f, "Position");
            PoseAssert.Near(twin.localRotation, moved.localRotation, 1e-4f, "Rotation");
            PoseAssert.Near(twin.localScale, moved.localScale, 1e-4f, "Scale");
        }

        // With any parents, also several of them, and mirrored ones. None is the top of the scene.
        [Test]
        public void MovedObjectsGetThePoseThatUnityGivesThemWithoutThePreview([Values] bool scaledAbove)
        {
            Transform source = New("Source");
            source.localScale = new Vector3(3f, 0.5f, 2f);
            for (uint seed = 1; seed <= 40; seed++)
            {
                var random = new Random(seed * 7919);
                Transform above = _body, parent = null;
                for (int i = random.NextInt(1, 4); i > 0; i--) above = NewRandom("Above", above, ref random);
                for (int i = random.NextInt(0, 4); i > 0; i--) parent = NewRandom("Parent", parent, ref random);
                Transform moved = NewRandom("Moved", above, ref random);
                Transform twin = New("Twin", above);
                PreviewPoses.WriteExactly(twin, PreviewPoses.Read(moved));
                twin.SetParent(parent, true);
                (scaledAbove ? above : moved).gameObject.AddComponent<YaspScaleConstraint>().Sources.Add(new ConstraintSource(source));
                moved.gameObject.AddComponent<YaspRotationConstraint>().Sources.Add(new ConstraintSource(source));

                Preview.Show(_body);
                PlayFrames(2);
                moved.SetParent(parent, true);
                Preview.Stop();
                string what = $"Seed {seed}, ";
                PoseAssert.Near(twin.localPosition, moved.localPosition, 1e-5f * (1f + math.length(twin.localPosition)), what + "position");
                PoseAssert.Near(twin.localRotation, moved.localRotation, 1e-5f, what + "rotation");
                PoseAssert.Near(twin.localScale, moved.localScale, 1e-5f * (1f + math.length(twin.localScale)), what + "scale");
                foreach (Transform obj in new[] { moved, twin, above }) Object.DestroyImmediate(obj.gameObject);
            }
        }

        // The preview shows the new parent with a size on every axis, but in the scene it has none on one of them. Unity gives an object
        // no scale there either.
        [Test]
        public void MovedObjectsGetThePoseThatUnityGivesThemBelowAFlatParent()
        {
            Transform source = New("Source");
            Transform flat = New("Flat", _body);
            // Somewhere else, or the local pose stays the same, which looks like SetParent(flat, false).
            flat.localPosition = new Vector3(0.5f, 0f, 0f);
            flat.localScale = new Vector3(1f, 0f, 1f);
            flat.gameObject.AddComponent<YaspScaleConstraint>().Sources.Add(new ConstraintSource(source));
            var pose = new LocalPose(new float3(3f, 2f, 1f), quaternion.identity, new float3(1f, 2f, 3f));
            Transform moved = New("Moved", _body), twin = New("Twin", _body);
            moved.gameObject.AddComponent<YaspRotationConstraint>().Sources.Add(new ConstraintSource(source));
            PreviewPoses.WriteExactly(moved, pose);
            PreviewPoses.WriteExactly(twin, pose);
            twin.SetParent(flat, true);
            Preview.Show(_body);
            PlayFrames(5);
            moved.SetParent(flat, true);
            PoseAssert.Near(pose.Scale, moved.localScale, 1e-5f, "Shown scale");
            Preview.Stop();
            Assert.AreEqual(new Vector3(1f, 0f, 3f), twin.localScale);
            PoseAssert.Near(twin.localPosition, moved.localPosition, 1e-5f, "Position");
            PoseAssert.Near(twin.localScale, moved.localScale, 1e-5f, "Scale");
        }

        [Test]
        public void TheScaleOfAMovedObjectCanBeUndoneAndDoneAgain([Values] bool scaledAbove)
        {
            Transform moved = NewScaled(scaledAbove, new Vector3(2f, 2f, 2f), out Transform above);
            LocalPose original = PreviewPoses.Read(moved);
            Preview.Show(_body);
            PlayFrames(5);
            Undo.IncrementCurrentGroup();
            Undo.SetTransformParent(moved, _body, "Move");
            Undo.IncrementCurrentGroup();
            PlayFrames(3);
            Undo.PerformUndo();
            Assert.AreSame(above, moved.parent);
            Assert.AreEqual(original, Preview.ReadOriginal(moved));
            PlayFrames(3);
            Undo.PerformRedo();
            PlayFrames(3);
            Preview.Stop();
            Assert.AreSame(_body, moved.parent);
            Assert.Less(math.distance(2f, moved.localScale), 1e-4f);
        }

        [Test]
        public void MovingABoneCanBeUndone([Values(0, 1)] int bone, [Values] bool afterAFrame, [Values] bool afterTheEnd)
        {
            Preview.Show(_body);
            PlayFrames(20);
            Undo.IncrementCurrentGroup();
            Undo.SetTransformParent(_hair[bone], _body, "Move");
            Undo.IncrementCurrentGroup();
            if (afterAFrame) PlayFrames(3);
            if (afterTheEnd) Preview.Stop();
            Undo.PerformUndo();
            if (afterAFrame && !afterTheEnd) PlayFrames(3);
            StopAndCompare();
        }

        [Test]
        public void MovingABoneCanBeDoneAgain([Values(0, 1)] int bone)
        {
            Transform moved = _hair[bone];
            Vector3 position = moved.position;
            Preview.Show(_body);
            PlayFrames(20);
            Undo.IncrementCurrentGroup();
            Undo.SetTransformParent(moved, _body, "Move");
            Undo.IncrementCurrentGroup();
            PlayFrames(3);
            Undo.PerformUndo();
            PlayFrames(3);
            Undo.PerformRedo();
            PlayFrames(3);
            Preview.Stop();
            Assert.AreSame(_body, moved.parent);
            Assert.Less(math.distance(position, moved.position), 1e-4f);
        }

        // An object that the preview moves, below one with a scale. A constraint shows one of them three times as large.
        private Transform NewScaled(bool scaledAbove, Vector3 scale, out Transform above)
        {
            above = New("Above", _body);
            above.localScale = scale;
            Transform moved = New("Moved", above);
            moved.localPosition = new Vector3(0f, 1f, 0f);
            Transform source = New("Source");
            source.localScale = 3f * scale;
            (scaledAbove ? above : moved).gameObject.AddComponent<YaspScaleConstraint>().Sources.Add(new ConstraintSource(source));
            // So that it is also part of the preview if only the other one changes its scale.
            moved.gameObject.AddComponent<YaspRotationConstraint>().Sources.Add(new ConstraintSource(source));
            return moved;
        }

        private Transform NewRandom(string name, Transform parent, ref Random random)
        {
            Transform obj = New(name, parent);
            obj.localPosition = random.NextFloat3(-2f, 2f);
            obj.localRotation = random.NextQuaternionRotation();
            obj.localScale = random.NextFloat3(0.4f, 2.5f) * math.select(new float3(1f), new float3(-1f), random.NextFloat3() < 0.2f);
            return obj;
        }

        private static void PlayFrames(int count)
        {
            for (int i = 0; i < count; i++) Preview.Advance(kFrame);
        }

        private void TakeOriginals()
        {
            _all = _body.GetComponentsInChildren<Transform>(true);
            _original = _all.Select(PreviewPoses.Read).ToArray();
        }

        private void StopAndCompare()
        {
            Preview.Stop();
            foreach (Transform bone in _all) AssertOriginal(bone);
        }

        // Bit by bit, as anything else would be a change.
        private void AssertOriginal(Transform bone) =>
            Assert.AreEqual(_original[Array.IndexOf(_all, bone)], PreviewPoses.Read(bone), $"{bone.name} isn't in its original pose.");
    }
}
