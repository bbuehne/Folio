using System.Windows.Threading;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The host-to-page transport's queue and UI-thread wake (folio-72m.29, ADR 0134). The page is
/// replaced by a recording delegate, so no WebView2 and no visible window are involved (the
/// transport's wake window is message-only).
/// </summary>
public sealed class WebViewBridgeTransportTests(WpfUiThread ui)
{
    [Fact]
    public Task Messages_sent_from_a_pool_thread_are_posted_in_order_on_the_UI_thread() => ui.RunAsync(async () =>
    {
        var posted = new List<(string Json, bool OnUiThread)>();
        var transport = new WebViewBridgeTransport(ui.Dispatcher, json => posted.Add((json, ui.Dispatcher.CheckAccess())));
        try
        {
            await Task.Run(async () =>
            {
                // Queued without waiting for each other, as concurrent senders do; FIFO is the contract.
                var sends = new List<Task>();
                for (int i = 0; i < 200; i++) sends.Add(transport.SendAsync($"{{\"n\":{i}}}", CancellationToken.None).AsTask());
                await Task.WhenAll(sends);
            });

            Assert.Equal(Enumerable.Range(0, 200).Select(i => $"{{\"n\":{i}}}"), posted.Select(p => p.Json));
            Assert.All(posted, p => Assert.True(p.OnUiThread));
        }
        finally
        {
            transport.Dispose();
        }
    });

    [Fact]
    public Task Sending_from_a_pool_thread_queues_no_dispatcher_operation_from_that_thread() => ui.RunAsync(async () =>
    {
        // A cross-thread Dispatcher.InvokeAsync takes the dispatcher lock and wakes the UI thread while
        // holding it; a preempted sender then blocks the UI thread (ADR 0134). The transport must wake
        // the UI thread with a posted Win32 message instead.
        var transport = new WebViewBridgeTransport(ui.Dispatcher, _ => { });
        int crossThreadPosts = 0;
        int sendingThread = 0;
        void OnPosted(object? sender, DispatcherHookEventArgs e)
        {
            // Only the sending thread counts: this test's own await resumes on the UI thread through a post.
            if (Environment.CurrentManagedThreadId == Volatile.Read(ref sendingThread)) Interlocked.Increment(ref crossThreadPosts);
        }

        ui.Dispatcher.Hooks.OperationPosted += OnPosted;
        try
        {
            await Task.Run(async () =>
            {
                for (int i = 0; i < 50; i++)
                {
                    Volatile.Write(ref sendingThread, Environment.CurrentManagedThreadId);
                    await transport.SendAsync("{}", CancellationToken.None);
                }

                Volatile.Write(ref sendingThread, 0);
            });
        }
        finally
        {
            ui.Dispatcher.Hooks.OperationPosted -= OnPosted;
            transport.Dispose();
        }

        Assert.Equal(0, Volatile.Read(ref crossThreadPosts));
    });

    [Fact]
    public Task The_sender_resumes_off_the_UI_thread() => ui.RunAsync(async () =>
    {
        var transport = new WebViewBridgeTransport(ui.Dispatcher, _ => { });
        try
        {
            bool resumedOnUi = await Task.Run(async () =>
            {
                await transport.SendAsync("{}", CancellationToken.None);
                return ui.Dispatcher.CheckAccess();
            });
            Assert.False(resumedOnUi, "The sender's continuation ran inline on the UI thread.");
        }
        finally
        {
            transport.Dispose();
        }
    });

    [Fact]
    public Task A_failed_post_faults_that_send_only() => ui.RunAsync(async () =>
    {
        var posted = new List<string>();
        var transport = new WebViewBridgeTransport(ui.Dispatcher, json =>
        {
            if (json == "\"bad\"") throw new InvalidOperationException("post failed");
            posted.Add(json);
        });
        try
        {
            await Task.Run(async () =>
            {
                Task bad = transport.SendAsync("\"bad\"", CancellationToken.None).AsTask();
                Task good = transport.SendAsync("\"good\"", CancellationToken.None).AsTask();
                await Assert.ThrowsAsync<InvalidOperationException>(() => bad);
                await good;
            });
            Assert.Equal(["\"good\""], posted);
        }
        finally
        {
            transport.Dispose();
        }
    });

    [Fact]
    public Task Cancelled_sends_are_not_posted() => ui.RunAsync(async () =>
    {
        var posted = new List<string>();
        var transport = new WebViewBridgeTransport(ui.Dispatcher, posted.Add);
        try
        {
            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.SendAsync("\"a\"", cts.Token).AsTask());

            // Cancelled while queued: this test body holds the UI thread, so nothing is posted until it yields. Cancel
            // synchronously: `await CancelAsync()` can yield, letting the UI thread post "b" first (seen once in a full
            // run), and a send that was already posted rightly completes instead of throwing.
            using var later = new CancellationTokenSource();
            Task queued = transport.SendAsync("\"b\"", later.Token).AsTask();
            Task after = transport.SendAsync("\"c\"", CancellationToken.None).AsTask();
#pragma warning disable CA1849 // Synchronous on purpose: the cancellation must land before the UI thread runs again.
            later.Cancel();
#pragma warning restore CA1849
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
            await after;
            Assert.Equal(["\"c\""], posted);
        }
        finally
        {
            transport.Dispose();
        }
    });

    [Fact]
    public Task Dispose_fails_queued_and_later_sends() => ui.RunAsync(async () =>
    {
        var transport = new WebViewBridgeTransport(ui.Dispatcher, _ => Assert.Fail("posted after dispose"));
        Task queued = transport.SendAsync("{}", CancellationToken.None).AsTask(); // the UI thread is busy here
        transport.Dispose();
        BridgeException first = await Assert.ThrowsAsync<BridgeException>(() => queued);
        Assert.Equal(ErrorCode.Cancelled, first.Code);
        BridgeException second = await Assert.ThrowsAsync<BridgeException>(() => transport.SendAsync("{}", CancellationToken.None).AsTask());
        Assert.Equal(ErrorCode.Cancelled, second.Code);
    });
}
