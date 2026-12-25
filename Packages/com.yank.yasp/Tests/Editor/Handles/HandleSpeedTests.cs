using System.Linq;
using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Tests.Speed;

namespace YanK.Yasp.Editor.Tests.SceneHandles
{
    // Only fills SpeedTable, like the speed tests of the simulation.
    public class HandleSpeedTests : HandleFixture
    {
        private const int kWarmUp = 10;
        private const int kTimes = 100;

        // With everything switched on.
        [Test]
        public void LinesOfManyBones()
        {
            SpeedTable.SkipUnlessWanted();
            Transform character = New("Character");
            YaspChain[] chains = Enumerable.Range(0, 100).Select(_ => NewChain(character, 20)).ToArray();
            var shapes = new ChainShapes();
            var lines = new LineBuffer();
            void Draw()
            {
                foreach (YaspChain chain in chains)
                {
                    lines.Clear();
                    AddChain(lines, shapes, chain);
                }
            }
            for (int i = 0; i < kWarmUp; i++) Draw();
            var row = new SpeedRow { What = "Scene view lines of 2000 bones", Goal = "total 30", Total = new Samples(kTimes) };
            var load = new CpuLoad();
            for (int i = 0; i < kTimes; i++) row.Total.Add(Samples.Time(Draw));
            row.OtherPrograms = load.Others;
            SpeedTable.Add(row);
        }
    }
}
