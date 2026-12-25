using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using YanK.Yasp.Tests;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace YanK.Yasp.Editor.Tests.Components
{
    // With real Animators. They also work outside of Play Mode, as long as something updates them.
    public class AnimatorOutputTests : SceneFixture
    {
        private static readonly ChainOutputs kValues = new ChainOutputs { Angle = 0.25f, Stretch = 0.5f, Squash = 0.75f };

        private readonly List<string> _messages = new List<string>();
        private AnimatorController _controller;
        private Animator _animator;
        private YaspAnimatorOutput _output;

        [SetUp]
        public void NewCharacter()
        {
            _messages.Clear();
            Application.logMessageReceived += Receive;
            _controller = Track(new AnimatorController());
            _controller.AddLayer("Base");
            _controller.AddParameter("Ear/Angle", AnimatorControllerParameterType.Float);
            _controller.AddParameter("Stretch", AnimatorControllerParameterType.Float);
            _controller.AddParameter("Squash", AnimatorControllerParameterType.Float);
            _controller.AddParameter("Bool", AnimatorControllerParameterType.Bool);
            _controller.AddParameter("Ear/Grabbed", AnimatorControllerParameterType.Bool);
            _controller.AddParameter("Posed", AnimatorControllerParameterType.Bool);
            _animator = New("Body").gameObject.AddComponent<Animator>();
            _animator.runtimeAnimatorController = _controller;
            StartAnimator();

            // Not on the same object, and not below it either.
            _output = New("Output").gameObject.AddComponent<YaspAnimatorOutput>();
            _output.Chain = New("Ear").gameObject.AddComponent<YaspChain>();
            _output.Chain.SetOutputs(kValues);
            _output.Animator = _animator;
            _output.AngleParameter = "Ear/Angle";
            _output.StretchParameter = "Stretch";
            _output.SquashParameter = "Squash";
        }

        [TearDown]
        public void StopListening()
        {
            Application.logMessageReceived -= Receive;
            YaspSimulation.ReplaceDriver(null);
        }

        [Test]
        public void EveryValueHasItsParameter()
        {
            _output.Write();
            AssertParameters(0.25f, 0.5f, 0.75f);
            _output.Chain.SetOutputs(default(ChainOutputs));
            _output.Write();
            AssertParameters(0f, 0f, 0f);
            CollectionAssert.IsEmpty(_messages);
        }

        [Test]
        public void EmptyNamesAreLeftOut()
        {
            _output.AngleParameter = "";
            _output.SquashParameter = null;
            _output.Write();
            AssertParameters(0f, 0.5f, 0f);
            CollectionAssert.IsEmpty(_messages);
        }

        // Also without any number to write.
        [Test]
        public void BoolsTellWhetherTheChainIsGrabbedOrPosed([Values] bool numbers)
        {
            if (!numbers) _output.AngleParameter = _output.StretchParameter = _output.SquashParameter = "";
            _output.GrabbedParameter = "Ear/Grabbed";
            _output.PosedParameter = "Posed";
            _output.Write();
            AssertBools(false, false);
            _output.Chain.SetOutputs(new ChainOutputs { IsGrabbed = true });
            _output.Write();
            AssertBools(true, false);
            _output.Chain.SetOutputs(new ChainOutputs { IsPosed = true });
            _output.Write();
            AssertBools(false, true);
            _output.Chain.SetOutputs(new ChainOutputs { IsGrabbed = true, IsPosed = true });
            _output.Write();
            AssertBools(true, true);
            _output.Chain = null;
            _output.Write();
            AssertBools(false, false);
            CollectionAssert.IsEmpty(_messages);
        }

        // Numbers only go to Floats, and whether it is grabbed or posed only to Bools.
        [Test]
        public void EveryValueOnlyGoesToItsType()
        {
            _output.Chain.SetOutputs(new ChainOutputs { Angle = 0.25f, Stretch = 0.5f, Squash = 0.75f, IsGrabbed = true, IsPosed = true });
            _output.AngleParameter = "Ear/Grabbed";
            _output.GrabbedParameter = "Stretch";
            _output.PosedParameter = "Missing";
            for (int i = 0; i < 3; i++) _output.Write();
            AssertParameters(0f, 0.5f, 0.75f);
            AssertBools(false, false);
            CollectionAssert.IsEmpty(_messages);

            _output.PosedParameter = "Ear/Grabbed";
            _output.Write();
            AssertBools(true, false);
            CollectionAssert.IsEmpty(_messages);
        }

        [Test]
        public void WritesAfterEverySimulationWhileItIsOn()
        {
            YaspSettings settings = Track(ScriptableObject.CreateInstance<YaspSettings>());
            settings.Timing = SimulationTiming.Manual;
            YaspSimulation.ReplaceDriver(new SimulationDriver { Settings = settings });
            YaspSimulation.Simulate(0.1f);
            AssertParameters(0f, 0f, 0f);
            Send("OnEnable");
            YaspSimulation.Simulate(0.1f);
            AssertParameters(0.25f, 0.5f, 0.75f);

            // The parameters keep what they have.
            Send("OnDisable");
            _output.Chain.SetOutputs(default(ChainOutputs));
            YaspSimulation.Simulate(0.1f);
            AssertParameters(0.25f, 0.5f, 0.75f);
        }

        [Test]
        public void WritesAlsoWhenAnotherHandlerThrows()
        {
            YaspSettings settings = Track(ScriptableObject.CreateInstance<YaspSettings>());
            settings.Timing = SimulationTiming.Manual;
            YaspSimulation.ReplaceDriver(new SimulationDriver { Settings = settings });
            YaspSimulation.AfterSimulate += () => throw new InvalidOperationException("Of a script");
            Send("OnEnable");
            using (var caught = new CaughtLog())
            {
                YaspSimulation.Simulate(0.1f);
                CollectionAssert.AreEqual(new[] { "Of a script" }, caught.Messages);
            }
            AssertParameters(0.25f, 0.5f, 0.75f);
        }

        [Test]
        public void WithoutAChainEverythingIsZero([Values] bool destroyed)
        {
            _output.Write();
            if (destroyed) UnityEngine.Object.DestroyImmediate(_output.Chain.gameObject);
            else _output.Chain = null;
            _output.Write();
            AssertParameters(0f, 0f, 0f);
            CollectionAssert.IsEmpty(_messages);
        }

        // Whatever is wrong with one of them, the others still work.
        [TestCase("Missing")]
        [TestCase("Bool")]
        public void ParametersThatCantBeWrittenAreLeftOut(string name)
        {
            _output.AngleParameter = name;
            for (int i = 0; i < 3; i++) _output.Write();
            AssertParameters(0f, 0.5f, 0.75f);
            Assert.IsFalse(_animator.GetBool("Bool"));
            CollectionAssert.IsEmpty(_messages);
        }

        public enum Problem
        {
            NoAnimator,
            AnimatorDestroyed,
            NoController,
            AnimatorOff,
            AnimatorOffFromTheStart,
            ObjectOff,
            ObjectOffFromTheStart
        }

        [Test]
        public void AnimatorsThatCantTakeValuesDontLogAnything([Values] Problem problem)
        {
            if (problem != Problem.AnimatorOffFromTheStart && problem != Problem.ObjectOffFromTheStart) _output.Write();
            switch (problem)
            {
                case Problem.NoAnimator: _output.Animator = null; break;
                case Problem.AnimatorDestroyed: UnityEngine.Object.DestroyImmediate(_animator); break;
                case Problem.NoController: _animator.runtimeAnimatorController = null; break;
                case Problem.AnimatorOff: _animator.enabled = false; break;
                case Problem.ObjectOff: _animator.gameObject.SetActive(false); break;
                default:
                    GameObject body = New("Other body").gameObject;
                    if (problem == Problem.ObjectOffFromTheStart) body.SetActive(false);
                    var off = body.AddComponent<Animator>();
                    if (problem == Problem.AnimatorOffFromTheStart) off.enabled = false;
                    off.runtimeAnimatorController = _controller;
                    _output.Animator = off;
                    break;
            }
            for (int i = 0; i < 3; i++) _output.Write();
            CollectionAssert.IsEmpty(_messages);
        }

        // An Animator starts with the defaults of its controller again.
        [Test]
        public void WritesAgainWhenTheAnimatorIsBack()
        {
            _output.Write();
            _animator.gameObject.SetActive(false);
            _output.Write();
            _animator.gameObject.SetActive(true);
            StartAnimator();
            _output.Write();
            AssertParameters(0.25f, 0.5f, 0.75f);
            CollectionAssert.IsEmpty(_messages);
        }

        [Test]
        public void NewNamesAreLookedUp()
        {
            _output.AngleParameter = "Missing";
            _output.Write();
            AssertParameters(0f, 0.5f, 0.75f);
            _output.AngleParameter = "Ear/Angle";
            _output.Write();
            AssertParameters(0.25f, 0.5f, 0.75f);
        }

        // More parameters or another controller are noticed. The editor tells when the same ones have changed.
        [TestCase("add")]
        [TestCase("rename")]
        [TestCase("replace")]
        public void ChangesOfTheControllerAreNoticed(string change)
        {
            _output.AngleParameter = "New";
            _output.Write();
            if (change == "add") _controller.AddParameter("New", AnimatorControllerParameterType.Float);
            else
            {
                AnimatorControllerParameter[] parameters = _controller.parameters;
                parameters[0] = new AnimatorControllerParameter { name = "New", type = AnimatorControllerParameterType.Float };
                if (change == "replace")
                {
                    _controller = Track(new AnimatorController());
                    _controller.AddLayer("Base");
                }
                else _output.ForgetParameters();
                _controller.parameters = parameters;
            }
            _animator.runtimeAnimatorController = _controller;
            StartAnimator();
            for (int i = 0; i < 3; i++) _output.Write();
            Assert.AreEqual(0.25f, _animator.GetFloat("New"));
            CollectionAssert.IsEmpty(_messages);
        }

        [Test]
        public void NoGarbageEveryFrame()
        {
            _output.GrabbedParameter = "Ear/Grabbed";
            _output.PosedParameter = "Posed";
            _output.Write();
            Assert.That(() => _output.Write(), Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void NewerDataDoesNothingAndCantBeChanged()
        {
            DataVersionTests.MakeNewer(_output);
            Assert.IsTrue(_output.IsFromNewerVersion);
            _output.Write();
            AssertParameters(0f, 0f, 0f);
            Assert.Throws<InvalidOperationException>(() => _output.Chain = null);
            Assert.Throws<InvalidOperationException>(() => _output.Animator = null);
            Assert.Throws<InvalidOperationException>(() => _output.AngleParameter = "");
            Assert.Throws<InvalidOperationException>(() => _output.GrabbedParameter = "");
            Assert.Throws<InvalidOperationException>(() => _output.PosedParameter = "");
        }

        private void AssertParameters(float angle, float stretch, float squash)
        {
            Assert.AreEqual(angle, _animator.GetFloat("Ear/Angle"), "Angle");
            Assert.AreEqual(stretch, _animator.GetFloat("Stretch"), "Stretch");
            Assert.AreEqual(squash, _animator.GetFloat("Squash"), "Squash");
        }

        private void AssertBools(bool grabbed, bool posed)
        {
            Assert.AreEqual(grabbed, _animator.GetBool("Ear/Grabbed"), "Grabbed");
            Assert.AreEqual(posed, _animator.GetBool("Posed"), "Posed");
        }

        private void StartAnimator()
        {
            _animator.Rebind();
            _animator.Update(0f);
        }

        // Unity only sends these in Play Mode.
        private void Send(string message) =>
            typeof(YaspAnimatorOutput).GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_output, null);

        private void Receive(string message, string stack, LogType type) => _messages.Add(message);
    }
}
