using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Tests.Driver
{
    // A tail whose first bone is bound to the hips, although it isn't below them. The constraint comes first, and the chain swings around
    // the pose that it gives in the same frame. The editor tests have the same without a scene.
    public class ConstrainedTailTests : DriverFixture
    {
        private static readonly Vector3 kPlace = new Vector3(0f, 0.1f, -0.2f);

        [SetUp]
        public void SimulateByHand() => Settings.Timing = SimulationTiming.Manual;

        // Which component was added first makes no difference.
        [Test]
        public void TheFirstBoneFollowsTheHipsAndTheOthersSwing([Values] bool chainFirst)
        {
            Transform body = New("Body");
            Transform hips = New("Hips", body);
            Transform[] tail = NewLine(body, "Tail 1", "Tail 2", "Tail 3", "Tail 4");
            if (chainFirst) tail[0].gameObject.AddComponent<YaspChain>();
            var constraint = tail[0].gameObject.AddComponent<YaspParentConstraint>();
            constraint.Sources.Add(new ConstraintSource(hips) { PositionOffset = kPlace });
            if (!chainFirst) tail[0].gameObject.AddComponent<YaspChain>();
            Transform tip = tail[3];

            for (int frame = 0; frame < 30; frame++) YaspSimulation.Simulate(kStep);
            AssertSame(hips.TransformPoint(kPlace), tail[0].position, "Before:");
            AssertSame(hips.TransformPoint(kPlace + new Vector3(0f, 3f, 0f)), tip.position, "Before:");

            float furthest = 0f;
            for (int frame = 0; frame < 20; frame++)
            {
                hips.localPosition = new Vector3(0.02f * frame, 0f, 0f);
                hips.localRotation = Turned(4f * frame);
                YaspSimulation.Simulate(kStep);
                AssertSame(hips.TransformPoint(kPlace), tail[0].position, $"Frame {frame}:");
                furthest = Mathf.Max(furthest, (tip.position - hips.TransformPoint(kPlace + new Vector3(0f, 3f, 0f))).magnitude);
            }
            Assert.Greater(furthest, 0.3f, "The end has to come after the hips.");

            for (int frame = 0; frame < 1200; frame++) YaspSimulation.Simulate(kStep);
            AssertSame(hips.localRotation, tail[0].localRotation, "After:");
            AssertSame(hips.TransformPoint(kPlace + new Vector3(0f, 3f, 0f)), tip.position, "After:");
        }
    }
}
