using AwesomeAssertions;
using OpenMacroBoard.SDK;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenMacroBoard.Tests;

public class GridKeyLayoutTests
{
    [Fact]
    public void OneGapIsUsedBetweenColumnsAndBetweenRows()
    {
        var layout = new GridKeyLayout(5, 3, 72, 25);

        layout.GapSize.Should().Be(25);
        layout.GapSizeX.Should().Be(25);
        layout.GapSizeY.Should().Be(25);
        layout[6].Should().Be(new OmbRectangle(97, 97, 72, 72));
        layout.Area.Should().Be(new OmbRectangle(0, 0, 460, 266));
    }

    [Fact]
    public void ColumnsAndRowsCanHaveDifferentGaps()
    {
        // The Stream Deck +, as Elgato's diagram shows it.
        var layout = new GridKeyLayout(4, 2, 120, 99, 40);

        layout.GapSize.Should().Be(99, "code that only knows one gap gets the one between columns");
        layout.GapSizeX.Should().Be(99);
        layout.GapSizeY.Should().Be(40);
        layout[0].Should().Be(new OmbRectangle(0, 0, 120, 120));
        layout[3].Should().Be(new OmbRectangle(657, 0, 120, 120));
        layout[5].Should().Be(new OmbRectangle(219, 160, 120, 120));
        layout.Area.Should().Be(new OmbRectangle(0, 0, 777, 280));
        layout.ToList().Should().HaveCount(8).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void ALayoutThatOnlyKnowsOneGapUsesItForBoth()
    {
        IKeyLayout layout = new OneGapLayout();

        layout.GapSizeX.Should().Be(7);
        layout.GapSizeY.Should().Be(7);
    }

    /// <summary>
    /// A layout as it could be written before there were two gaps.
    /// </summary>
    private sealed class OneGapLayout : IKeyLayout
    {
        public int KeySize => 10;
        public OmbRectangle Area => new(0, 0, 10, 10);
        public int CountX => 1;
        public int CountY => 1;
        public int GapSize => 7;
        public int Count => 1;

        public OmbRectangle this[int index] => Area;

        public IEnumerator<OmbRectangle> GetEnumerator()
        {
            yield return Area;
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
