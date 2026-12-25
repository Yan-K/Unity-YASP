using System.Linq;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Chains with everything that can be drawn of them.
    public abstract class HandleFixture : SceneFixture
    {
        private protected readonly Viewpoint _view = new Viewpoint(new Vector3(0f, 0f, -10f), Quaternion.identity, false, 1000f, 1f);

        private protected void AddChain(LineBuffer lines, ChainShapes shapes, YaspChain chain)
        {
            ChainShape shape = shapes.Get(chain);
            shape.ReadPositions();
            ChainPainter.AddExcluded(lines, shape, _view);
            ChainPainter.AddRadius(lines, shape, _view);
            ChainPainter.AddLimits(lines, shape, _view);
            ChainPainter.AddBones(lines, shape, _view);
        }

        private protected YaspChain NewChain(Transform character, int bones)
        {
            Transform[] line = NewLine(character, Enumerable.Range(0, bones).Select(i => "Bone " + i).ToArray());
            var chain = line[0].gameObject.AddComponent<YaspChain>();
            chain.Radius = new CurveValue(0.1f, AnimationCurve.Linear(0f, 1f, 1f, 0.5f));
            chain.LimitMode = LimitMode.Polar;
            chain.AngleLimitDegrees = 40f;
            chain.SideAngleLimitDegrees = 20f;
            chain.Ignored = new[] { New("Ignored", line[bones / 2]) };
            return chain;
        }
    }
}
