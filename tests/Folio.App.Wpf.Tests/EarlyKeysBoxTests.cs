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
    public Task The_page_has_the_text_before_the_keyboard_moves() => ui.RunAsync(async () =>
    {
        var box = new EarlyKeysBox();
        box.Enter("a");
        var answer = new TaskCompletionSource();
        Task ready = box.HandOverBehindAKeyAsync(() => answer.Task);
        box.Enter("b");
        await Task.Delay(50);
        Assert.False(ready.IsCompleted); // the page has not answered yet
        box.Enter("c"); // so that the last key is a new one
        answer.SetResult();
        await ready.WaitAsync(TimeSpan.FromSeconds(10));
    });

    [Fact]
    public Task A_page_that_answers_late_makes_it_wait_for_another_key() => ui.RunAsync(async () =>
    {
        var box = new EarlyKeysBox();
        box.Enter("a");
        int given = 0;
        Task ready = box.HandOverBehindAKeyAsync(() => ++given == 1 ? Task.Delay(100) : Task.CompletedTask);
        box.Enter("b");
        await Task.Delay(200);
        Assert.False(ready.IsCompleted);
        Assert.Equal(1, given);
        box.Enter("c");
        await ready.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(given >= 2, $"Handed over {given} times.");
    });

    [Fact]
    public Task A_page_that_is_always_late_gets_the_keyboard_in_the_end() => ui.RunAsync(async () =>
    {
        var box = new EarlyKeysBox();
        box.Enter("a");
        int given = 0;
        await box.HandOverBehindAKeyAsync(async () =>
        {
            given++;
            box.Enter("x");
            await Task.Delay(100);
        }).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.InRange(given, 1, 4);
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
