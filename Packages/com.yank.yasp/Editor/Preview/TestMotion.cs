using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // What Test Motion in YASP Manager does with the character during the preview. Saved as numbers, so those never change.
    internal enum TestMotionKind
    {
        None = 0,
        Swing = 1,
        Turn = 2,
        Bounce = 3,
        AnimatorController = 4
    }

    // Moves objects of a character in every frame of the preview, before the simulation reads them, like an animation would. The
    // preview puts them back before every frame and when it stops, so nothing of it stays in the scene.
    internal abstract class TestMotion : IDisposable
    {
        // How long it has run, in seconds of the preview.
        public float Time { get; private set; }

        // What it moves. Read whenever the preview is built.
        public abstract IReadOnlyList<Transform> Objects { get; }

        // Back to the start.
        public void Restart()
        {
            Time = 0f;
            OnRestart();
        }

        // The objects have their poses without the preview now.
        public void Move(float deltaTime)
        {
            Time += deltaTime;
            Apply();
        }

        protected abstract void Apply();

        protected virtual void OnRestart() { }

        public virtual void Dispose() { }
    }

    // Swing, Turn and Bounce: moves one object to and fro, along and around its own axes, in the space of its parent. Each starts
    // from nothing and grows for a moment, so that the bones don't get a jolt.
    internal sealed class ShapeMotion : TestMotion
    {
        // Seconds for one to and fro.
        public const float kSwingPeriod = 1.6f;
        public const float kTurnPeriod = 2.4f;
        public const float kBouncePeriod = 0.7f;

        // How far, as part of the size of the character.
        public const float kSwingDistance = 0.25f;
        public const float kBounceDistance = 0.08f;

        public const float kTurnDegrees = 60f;

        // How long it takes to grow to its full size.
        public const float kRampSeconds = 0.5f;

        private readonly Transform[] _objects;

        // Size: of the character, such as its height, in the space of the parent of the object.
        public ShapeMotion(Transform obj, TestMotionKind kind, float size)
        {
            if (kind != TestMotionKind.Swing && kind != TestMotionKind.Turn && kind != TestMotionKind.Bounce)
                throw new ArgumentException($"{kind} isn't a shape.", nameof(kind));
            _objects = new[] { obj };
            Kind = kind;
            Size = size;
        }

        public TestMotionKind Kind { get; }

        public float Size { get; }

        public override IReadOnlyList<Transform> Objects => _objects;

        protected override void Apply()
        {
            Transform obj = _objects[0];
            if (obj != null) PreviewPoses.Write(obj, PoseAt(Kind, Time, Size, PreviewPoses.Read(obj)));
        }

        // Where the object is after this time, starting from the rest pose.
        public static LocalPose PoseAt(TestMotionKind kind, float time, float size, in LocalPose rest)
        {
            LocalPose pose = rest;
            float grown = math.smoothstep(0f, kRampSeconds, time);
            switch (kind)
            {
                case TestMotionKind.Swing:
                    pose.Position += math.rotate(rest.Rotation, math.right()) * (size * kSwingDistance * Wave(time, kSwingPeriod) * grown);
                    break;
                case TestMotionKind.Turn:
                    pose.Rotation = math.mul(rest.Rotation, quaternion.AxisAngle(math.up(), math.radians(kTurnDegrees) * Wave(time, kTurnPeriod) * grown));
                    break;
                case TestMotionKind.Bounce:
                    pose.Position += math.rotate(rest.Rotation, math.up()) * (size * kBounceDistance * Wave(time, kBouncePeriod) * grown);
                    break;
            }
            return pose;
        }

        private static float Wave(float time, float period) => math.sin(2f * math.PI * time / period);
    }
}
