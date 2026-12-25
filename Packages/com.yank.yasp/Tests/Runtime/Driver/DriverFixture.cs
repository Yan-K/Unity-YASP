using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.LowLevel;
using YanK.Yasp.Core;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests.Driver
{
    // Runs what a test gives it. Other scripts of a project do the same things there.
    public sealed class TestScript : MonoBehaviour
    {
        public Action OnUpdate;
        public Action OnLateUpdate;

        private void Update() => OnUpdate?.Invoke();

        private void LateUpdate() => OnLateUpdate?.Invoke();
    }

    // Every test gets a new driver, and leaves nothing behind.
    //
    // A test continues between Update and LateUpdate. So after it has waited for one frame, everything that it did before went
    // through exactly one simulation.
    public abstract class DriverFixture
    {
        private protected const float kStep = 1f / 60f;

        private readonly List<Object> _objects = new List<Object>();
        private PlayerLoopSystem _loop;

        private protected YaspSettings Settings { get; private set; }

        [SetUp]
        public void StartWithNewDriver()
        {
            YaspSimulation.ReplaceDriver(null);
            _loop = PlayerLoop.GetCurrentPlayerLoop();
            Settings = Track(ScriptableObject.CreateInstance<YaspSettings>());
            YaspSimulation.StartDriver().Settings = Settings;
        }

        [TearDown]
        public void CleanUp()
        {
            foreach (Object obj in _objects)
                if (obj != null) Object.DestroyImmediate(obj);
            _objects.Clear();
            YaspSimulation.ReplaceDriver(null);
            PlayerLoop.SetPlayerLoop(_loop);
            Time.timeScale = 1f;
            Time.captureFramerate = 0;
        }

        private protected static SimulationDriver Driver => (SimulationDriver)YaspSimulation.Driver;

        private protected T Track<T>(T obj) where T : Object
        {
            _objects.Add(obj);
            return obj;
        }

        private protected Transform New(string name, Transform parent = null)
        {
            Transform transform = Track(new GameObject(name)).transform;
            if (parent != null) transform.SetParent(parent, false);
            return transform;
        }

        // Every name is the child of the one before. Each is one meter above its parent.
        private protected Transform[] NewLine(Transform parent, params string[] names)
        {
            var line = new Transform[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                line[i] = parent = New(names[i], parent);
                parent.localPosition = new Vector3(0f, 1f, 0f);
            }
            return line;
        }

        // A body with a head, and hair of three bones on it.
        private protected Character NewCharacter(string name = "Body")
        {
            var character = new Character { Body = New(name) };
            character.Head = New("Head", character.Body);
            character.Head.localPosition = new Vector3(0f, 1.5f, 0f);
            character.Hair = NewLine(character.Head, "Hair 1", "Hair 2", "Hair 3");
            character.Chain = character.Hair[0].gameObject.AddComponent<YaspChain>();
            return character;
        }

        private protected TestScript NewScript(string name = "Script") => New(name).gameObject.AddComponent<TestScript>();

        private protected static SceneDescription Description(YaspComponent component) => Driver.FindBlock(component).Description;

        private protected static SimBlock Sim(YaspComponent component) => Driver.FindBlock(component).Sim;

        private protected static int Node(YaspComponent component, Transform obj)
        {
            int index = Description(component).Nodes.IndexOf(obj);
            Assert.GreaterOrEqual(index, 0, obj.name + " isn't simulated.");
            return Sim(component).NodeIndex(index);
        }

        private protected static LocalPose Input(YaspComponent component, Transform bone) => Sim(component).Data.InputLocal[Node(component, bone)];

        private protected static ChainClock Clock(YaspChain chain) =>
            Sim(chain).Data.Clocks[Description(chain).Chains.FindIndex(link => link.Component == chain)];

        private protected static void AssertSame(Quaternion expected, Quaternion actual, string what = null) =>
            Assert.Less(Quaternion.Angle(expected, actual), 0.1f, $"{what} Expected {expected:F5}, but was {actual:F5}.");

        private protected static void AssertSame(Vector3 expected, Vector3 actual, string what = null) =>
            Assert.Less((expected - actual).magnitude, 1e-3f, $"{what} Expected {expected:F5}, but was {actual:F5}.");

        private protected static Quaternion Turned(float degrees) => quaternion.RotateZ(math.radians(degrees));

        private protected sealed class Character
        {
            public Transform Body;
            public Transform Head;
            public Transform[] Hair;
            public YaspChain Chain;
        }
    }
}
