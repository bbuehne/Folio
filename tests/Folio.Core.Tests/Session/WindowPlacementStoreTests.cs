using Folio.Core.Session;
using Xunit;

namespace Folio.Core.Tests.Session;

public sealed class WindowPlacementStoreTests : IDisposable
{
    private static readonly PlacementRect Primary = new(0, 0, 1920, 1040);
    private static readonly PlacementRect Left = new(-1600, 100, 1600, 860);

    private readonly TempSessionDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private WindowPlacementStore Create() => new(_dir.Paths);

    [Fact]
    public void NothingStored_IsNull()
    {
        Assert.Null(Create().Get(WindowPlacementStore.Settings));
        Assert.Null(Create().GetFitted(WindowPlacementStore.Settings, [Primary]));
    }

    [Fact]
    public void SetThenGet_RoundTripsThroughANewInstance()
    {
        var placement = new WindowPlacement(new PlacementRect(120.5, 80, 700, 500), true, Primary);
        Assert.True(Create().Set(WindowPlacementStore.Settings, placement));

        Assert.Equal(placement, Create().Get(WindowPlacementStore.Settings));
        Assert.StartsWith(_dir.Paths.StateDirectory, _dir.Paths.WindowPlacementsFile, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherNamesAreKept()
    {
        var a = new WindowPlacement(new PlacementRect(1, 2, 300, 400), false, Primary);
        var b = new WindowPlacement(new PlacementRect(5, 6, 700, 800), false, null);
        WindowPlacementStore store = Create();
        Assert.True(store.Set("other", a));
        Assert.True(store.Set(WindowPlacementStore.Settings, b));

        Assert.Equal(a, store.Get("other"));
        Assert.Equal(b, store.Get(WindowPlacementStore.Settings));
    }

    [Fact]
    public void AFileThatCannotBeRead_IsNotReplacedByOneWithoutTheOtherWindows()
    {
        var a = new WindowPlacement(new PlacementRect(1, 2, 300, 400), false, Primary);
        var b = new WindowPlacement(new PlacementRect(5, 6, 700, 800), false, null);
        Assert.True(Create().Set("other", a));
        string path = _dir.Paths.WindowPlacementsFile;

        // Another program reads it without sharing reads, but lets it be replaced (FileShare.Delete): only the read fails.
        FileStream hold = new(path, FileMode.Open, FileAccess.Read, FileShare.Delete);
        using (hold)
        {
            Assert.False(new WindowPlacementStore(_dir.Paths, _ => { }).Set(WindowPlacementStore.Settings, b));
        }

        Assert.Equal(a, Create().Get("other"));
        Assert.Null(Create().Get(WindowPlacementStore.Settings));

        // A short hold is waited out.
        FileStream brief = new(path, FileMode.Open, FileAccess.Read, FileShare.Delete);
        Assert.True(new WindowPlacementStore(_dir.Paths, _ => brief.Dispose()).Set(WindowPlacementStore.Settings, b));
        Assert.Equal(a, Create().Get("other"));
        Assert.Equal(b, Create().Get(WindowPlacementStore.Settings));
    }

    [Fact]
    public void InvalidPlacement_IsNotStored()
    {
        WindowPlacementStore store = Create();
        Assert.False(store.Set(WindowPlacementStore.Settings, new WindowPlacement(new PlacementRect(0, 0, 0, 100), false)));
        Assert.False(store.Set(WindowPlacementStore.Settings, new WindowPlacement(new PlacementRect(double.NaN, 0, 100, 100), false)));
        Assert.False(File.Exists(_dir.Paths.WindowPlacementsFile));
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("[]")]
    [InlineData("{\"windows\": 3}")]
    [InlineData("{\"windows\": {\"settings\": {\"bounds\": {\"left\": 1, \"top\": 1, \"width\": -5, \"height\": 9}}}}")]
    [InlineData("{\"windows\": {\"settings\": {\"maximized\": true}}}")]
    public void CorruptOrInvalidFile_IsNoPlacement_AndNextSetRepairsIt(string content)
    {
        Directory.CreateDirectory(_dir.Paths.StateDirectory);
        File.WriteAllText(_dir.Paths.WindowPlacementsFile, content);
        WindowPlacementStore store = Create();
        Assert.Null(store.Get(WindowPlacementStore.Settings));

        var placement = new WindowPlacement(new PlacementRect(10, 10, 640, 480), false, Primary);
        Assert.True(store.Set(WindowPlacementStore.Settings, placement));
        Assert.Equal(placement, Create().Get(WindowPlacementStore.Settings));
    }

    [Fact]
    public void GetFitted_OffScreenWindowIsMovedBackInside()
    {
        Create().Set(WindowPlacementStore.Settings, new WindowPlacement(new PlacementRect(1700, 900, 920, 680), false, Primary));

        WindowPlacement? fitted = Create().GetFitted(WindowPlacementStore.Settings, [Primary]);

        Assert.NotNull(fitted);
        Assert.Equal(new PlacementRect(1000, 360, 920, 680), fitted.Bounds);
    }

    [Fact]
    public void GetFitted_DisconnectedMonitorGoesToThePrimary()
    {
        Create().Set(WindowPlacementStore.Settings, new WindowPlacement(new PlacementRect(-1500, 200, 920, 680), false, Left));

        WindowPlacement? fitted = Create().GetFitted(WindowPlacementStore.Settings, [Primary]);

        Assert.NotNull(fitted);
        Assert.Equal(new PlacementRect(100, 100, 920, 680), fitted.Bounds);
    }

    [Fact]
    public void GetFitted_KeepsMaximizedAndNarrowSizes()
    {
        var narrow = new WindowPlacement(new PlacementRect(300, 200, 600, 500), true, Primary);
        Create().Set(WindowPlacementStore.Settings, narrow);

        WindowPlacement? fitted = Create().GetFitted(WindowPlacementStore.Settings, [Primary]);

        Assert.Equal(narrow, fitted);
    }

    [Fact]
    public void FailedWrite_ReturnsFalseInsteadOfThrowing()
    {
        // A directory where the file should be makes the replace fail.
        Directory.CreateDirectory(_dir.Paths.WindowPlacementsFile);
        Assert.False(Create().Set(WindowPlacementStore.Settings, new WindowPlacement(new PlacementRect(0, 0, 100, 100), false)));
    }
}
