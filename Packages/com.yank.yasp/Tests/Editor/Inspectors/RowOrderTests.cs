using System.Linq;
using NUnit.Framework;

namespace YanK.Yasp.Editor.Tests.Inspectors
{
    // Rows of different heights: 10, 30, 20 and 40.
    public class RowOrderTests
    {
        private static readonly float[] kEdges = { 5f, 15f, 45f, 65f, 105f };

        [TestCase(0, 0f, ExpectedResult = 0)]
        [TestCase(0, 15f, ExpectedResult = 0)]
        [TestCase(0, 15.1f, ExpectedResult = 1)]
        [TestCase(0, 40f, ExpectedResult = 1)]
        [TestCase(0, 40.1f, ExpectedResult = 2)]
        [TestCase(0, 90f, ExpectedResult = 3)]
        [TestCase(1, 5f, ExpectedResult = 1)]
        [TestCase(1, -4.9f, ExpectedResult = 1)]
        [TestCase(1, -5.1f, ExpectedResult = 0)]
        [TestCase(3, -9.9f, ExpectedResult = 3)]
        [TestCase(3, -10.1f, ExpectedResult = 2)]
        [TestCase(3, -35.1f, ExpectedResult = 1)]
        [TestCase(3, -60f, ExpectedResult = 0)]
        public int ARowTakesThePlaceThatItHalfCovers(int row, float offset) => RowOrder.PlaceOf(kEdges, row, offset);

        [Test]
        public void ARowStaysInTheListAndReachesBothEnds([Values(0, 1, 2, 3)] int row)
        {
            float up = RowOrder.LimitOffset(kEdges, row, -1000f), down = RowOrder.LimitOffset(kEdges, row, 1000f);
            Assert.AreEqual(5f, kEdges[row] + up);
            Assert.AreEqual(105f, kEdges[row + 1] + down);
            Assert.AreEqual(0, RowOrder.PlaceOf(kEdges, row, up));
            Assert.AreEqual(3, RowOrder.PlaceOf(kEdges, row, down));
            if (row == 1) Assert.AreEqual(7f, RowOrder.LimitOffset(kEdges, row, 7f));
        }

        // So nothing jumps when the row is dropped.
        [Test]
        public void TheOthersAreWhereTheyWillBe([Values(0, 1, 2, 3)] int row, [Values(0, 1, 2, 3)] int place)
        {
            var order = Enumerable.Range(0, 4).Where(other => other != row).ToList();
            order.Insert(place, row);
            float top = kEdges[0];
            foreach (int other in order)
            {
                if (other != row) Assert.AreEqual(top, kEdges[other] + RowOrder.ShiftOf(kEdges, row, place, other), $"Row {other}");
                top += kEdges[other + 1] - kEdges[other];
            }
        }

        [Test]
        public void ASingleRowStays()
        {
            float[] edges = { 0f, 20f };
            Assert.AreEqual(0f, RowOrder.LimitOffset(edges, 0, 50f));
            Assert.AreEqual(0, RowOrder.PlaceOf(edges, 0, 0f));
        }
    }
}
