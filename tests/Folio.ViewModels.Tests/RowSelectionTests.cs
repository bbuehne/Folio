using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>Clicks and arrow keys in a list with several selected rows (ADR 0890).</summary>
public sealed class RowSelectionTests
{
    private readonly List<string> _rows = ["a", "b", "c", "d", "e"];
    private readonly RowSelection<string> _selection;
    private int _changes;

    public RowSelectionTests()
    {
        _selection = new RowSelection<string>(() => _rows);
        _selection.Changed += (_, _) => _changes++;
    }

    private string Selected => string.Concat(_selection.Selected);

    [Fact]
    public void AClickChoosesOneRow()
    {
        _selection.Choose("b");
        _selection.Choose("d");
        Assert.Equal("d", Selected);
        Assert.Equal("d", _selection.Current);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void TheSameRowAgainIsNoChange()
    {
        _selection.Choose("b");
        _selection.Choose("b");
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void CommandAddsAndTakesAwayARow_InTheOrderOfTheList()
    {
        _selection.Choose("d");
        _selection.Toggle("b");
        Assert.Equal("bd", Selected);
        _selection.Toggle("d");
        Assert.Equal("b", Selected);
        _selection.Toggle("b");
        Assert.Equal("", Selected);
    }

    [Fact]
    public void ShiftSelectsFromTheRowChosenBefore_AndTurnsAround()
    {
        _selection.Choose("c");
        _selection.ExtendTo("e");
        Assert.Equal("cde", Selected);
        _selection.ExtendTo("b");
        Assert.Equal("bc", Selected);
    }

    [Fact]
    public void ShiftWithNothingChosenChoosesTheRow()
    {
        _selection.ExtendTo("c");
        Assert.Equal("c", Selected);
    }

    [Fact]
    public void ArrowsStartAtTheFirstRow_AndStopAtTheEnds()
    {
        _selection.Move(1, extend: false);
        Assert.Equal("a", Selected);
        _selection.Move(1, extend: false);
        Assert.Equal("b", Selected);
        _selection.Move(10, extend: false);
        Assert.Equal("e", Selected);
        _selection.Move(int.MinValue, extend: false);
        Assert.Equal("a", Selected);
    }

    [Fact]
    public void ShiftWithArrowsGrowsAndShrinksTheSelection()
    {
        _selection.Choose("b");
        _selection.Move(1, extend: true);
        _selection.Move(1, extend: true);
        Assert.Equal("bcd", Selected);
        _selection.Move(-1, extend: true);
        Assert.Equal("bc", Selected);
    }

    [Fact]
    public void HomeAndEndGoToTheEdges()
    {
        _selection.Choose("c");
        _selection.MoveToEdge(last: true, extend: true);
        Assert.Equal("cde", Selected);
        _selection.MoveToEdge(last: false, extend: false);
        Assert.Equal("a", Selected);
    }

    [Fact]
    public void AnEmptyListHasNothingToChoose()
    {
        _rows.Clear();
        _selection.Move(1, extend: false);
        _selection.MoveToEdge(last: true, extend: true);
        Assert.Equal("", Selected);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void AListDrawnAnewGoesOnWithWhatIsSelected()
    {
        _selection.Adopt(["b", "c"]);
        Assert.Equal("bc", Selected);
        Assert.Equal(0, _changes);
        _selection.Move(1, extend: false);
        Assert.Equal("c", Selected);
        _selection.Adopt([]);
        Assert.Null(_selection.Current);
        Assert.Equal("", Selected);
    }

    [Fact]
    public void RowsThatGoAreForgottenWithoutAChangeOfTheUser()
    {
        _selection.Choose("b");
        _selection.Move(1, extend: true);
        _rows.Remove("c");
        _rows.Insert(0, "new");
        _selection.Prune();
        Assert.Equal("b", Selected);
        Assert.Equal("b", _selection.Current); // the arrow keys go on from there
        Assert.False(_selection.Contains("c"));
        Assert.Equal(2, _changes); // the click and the arrow
        _selection.ExtendTo("a"); // from b, which is still there
        Assert.Equal("ab", Selected);
    }
}
