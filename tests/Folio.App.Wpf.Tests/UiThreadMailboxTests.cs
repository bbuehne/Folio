using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Tests;

/// <summary>The WebView2-thread-to-UI-thread post of ADR 0136 (the ADR 0134 pattern): order, thread, one mailbox per thread.</summary>
public sealed class UiThreadMailboxTests(WpfUiThread ui)
{
    [Fact]
    public Task Posts_from_another_thread_run_on_the_ui_thread_in_order() => ui.RunAsync(async () =>
    {
        UiThreadMailbox mailbox = UiThreadMailbox.ForCurrentThread();
        Assert.Same(mailbox, UiThreadMailbox.ForCurrentThread());
        var seen = new EventLog<(int Index, bool OnUi)>();
        await Task.Run(() =>
        {
            for (int i = 0; i < 50; i++)
            {
                int index = i;
                mailbox.Post(() => seen.Add((index, ui.Dispatcher.CheckAccess())));
            }
        });

        await seen.WaitForAsync(s => s.Index == 49, TimeSpan.FromSeconds(30), "the last post");
        Assert.Equal(Enumerable.Range(0, 50), seen.Items.Select(s => s.Index));
        Assert.All(seen.Items, s => Assert.True(s.OnUi));
    });
}
