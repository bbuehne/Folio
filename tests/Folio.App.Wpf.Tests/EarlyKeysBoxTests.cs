using System.Diagnostics;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Tests;

/// <summary>ADR 0910 (folio-6220): the keyboard moves from the box to the page right behind a key. No window is shown and no key pressed.</summary>
public sealed class EarlyKeysBoxTests(WpfUiThread ui)
{
    [Fact]
    public Task Nobody_waits_when_nobody_types() => ui.RunAsync(() =>
    {
        Assert.True(new EarlyKeysBox().BehindAKeyAsync().IsCompletedSuccessfully);
        return Task.CompletedTask;
    });

    [Fact]
    public Task In_the_middle_of_typing_the_next_key_is_waited_for() => ui.RunAsync(async () =>
    {
        var box = new EarlyKeysBox();
        box.Enter("a");
        Task behind = box.BehindAKeyAsync();
        box.Clear(); // handed over: that is no key
        Assert.False(behind.IsCompleted);
        box.Enter("b");
        await behind.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("b", box.Text);
    });

    [Fact]
    public Task Without_a_next_key_the_wait_ends_by_itself() => ui.RunAsync(async () =>
    {
        var box = new EarlyKeysBox();
        box.Enter("a");
        var waited = Stopwatch.StartNew();
        await box.BehindAKeyAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(waited.ElapsedMilliseconds >= 250, $"Only {waited.ElapsedMilliseconds} ms.");
    });
}
