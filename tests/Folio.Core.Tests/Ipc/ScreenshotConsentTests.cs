using Folio.Core.Ipc;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.Ipc;

/// <summary>
/// The per-session screenshot question (ADR 0715 amendment, owner answer q55): the first request of a session waits for the person;
/// Allow and Deny hold for that session only; no answer within the limit refuses and records nothing; concurrent requests of one
/// session share one question; a caller that goes away leaves the queue. The time limit runs on a fake clock.
/// </summary>
public sealed class ScreenshotConsentTests
{
    private const string SessionA = "0123456789abcdef0123456789abcdef";
    private const string SessionB = "fedcba9876543210fedcba9876543210";

    private readonly FakeTimeProvider _time = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<IReadOnlyList<ScreenshotConsentRequest>> WaitingAsync(ScreenshotConsent consent, int count)
    {
        var reached = new TaskCompletionSource<IReadOnlyList<ScreenshotConsentRequest>>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, EventArgs e)
        {
            IReadOnlyList<ScreenshotConsentRequest> waiting = consent.Waiting;
            if (waiting.Count == count)
            {
                reached.TrySetResult(waiting);
            }
        }

        consent.WaitingChanged += Check;
        try
        {
            Check(null, EventArgs.Empty);
            return await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        }
        finally
        {
            consent.WaitingChanged -= Check;
        }
    }

    [Fact]
    public async Task FirstRequest_Waits_UntilAllowed_ThenTheSessionIsAllowedWithoutAsking()
    {
        var consent = new ScreenshotConsent(_time);
        int changes = 0;
        consent.WaitingChanged += (_, _) => Interlocked.Increment(ref changes);

        Task<ScreenshotConsentAnswer> first = consent.RequestAsync(SessionA, "claude-code 2.1.0", Ct);
        ScreenshotConsentRequest request = Assert.Single(await WaitingAsync(consent, 1));
        Assert.False(first.IsCompleted); // never answered while the question is open
        Assert.Equal(SessionA, request.Session);
        Assert.Equal("claude-code 2.1.0", request.Client);
        Assert.Equal(request.AskedAt + ScreenshotConsent.AnswerTimeout, request.ExpiresAt);

        Assert.True(consent.Allow(request.Id));

        Assert.Equal(ScreenshotConsentAnswer.Allowed, await first);
        Assert.Empty(consent.Waiting);
        Assert.True(consent.DecisionFor(SessionA));
        int before = Volatile.Read(ref changes);
        Assert.Equal(ScreenshotConsentAnswer.Allowed, await consent.RequestAsync(SessionA, "claude-code 2.1.0", Ct));
        Assert.Equal(before, Volatile.Read(ref changes)); // not asked again
        Assert.False(consent.Allow(request.Id)); // answered already
    }

    [Fact]
    public async Task Deny_RefusesThisAndLaterRequests_WithoutAskingAgain()
    {
        var consent = new ScreenshotConsent(_time);
        Task<ScreenshotConsentAnswer> first = consent.RequestAsync(SessionA, "client", Ct);
        ScreenshotConsentRequest request = Assert.Single(await WaitingAsync(consent, 1));

        Assert.True(consent.Deny(request.Id));

        Assert.Equal(ScreenshotConsentAnswer.Denied, await first);
        Assert.False(consent.DecisionFor(SessionA));
        Task<ScreenshotConsentAnswer> later = consent.RequestAsync(SessionA, "client", Ct);
        Assert.True(later.IsCompleted);
        Assert.Equal(ScreenshotConsentAnswer.Denied, await later);
        Assert.Empty(consent.Waiting);
    }

    [Fact]
    public async Task NoAnswer_RefusesAfterTheLimit_AndRecordsNothing_SoTheNextRequestAsksAgain()
    {
        var consent = new ScreenshotConsent(_time);
        Task<ScreenshotConsentAnswer> first = consent.RequestAsync(SessionA, "client", Ct);
        await WaitingAsync(consent, 1);

        _time.Advance(ScreenshotConsent.AnswerTimeout - TimeSpan.FromSeconds(1));
        Assert.False(first.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(ScreenshotConsentAnswer.NotAnswered, await first.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        Assert.Empty(consent.Waiting);
        Assert.Null(consent.DecisionFor(SessionA));

        Task<ScreenshotConsentAnswer> again = consent.RequestAsync(SessionA, "client", Ct);
        ScreenshotConsentRequest asked = Assert.Single(await WaitingAsync(consent, 1));
        Assert.True(consent.Allow(asked.Id));
        Assert.Equal(ScreenshotConsentAnswer.Allowed, await again);
    }

    [Fact]
    public async Task AnswerHoldsForItsSessionOnly()
    {
        var consent = new ScreenshotConsent(_time);
        Task<ScreenshotConsentAnswer> a = consent.RequestAsync(SessionA, "first", Ct);
        Assert.True(consent.Allow(Assert.Single(await WaitingAsync(consent, 1)).Id));
        Assert.Equal(ScreenshotConsentAnswer.Allowed, await a);

        Task<ScreenshotConsentAnswer> b = consent.RequestAsync(SessionB, "second", Ct);
        ScreenshotConsentRequest asked = Assert.Single(await WaitingAsync(consent, 1));
        Assert.Equal(SessionB, asked.Session);
        Assert.False(b.IsCompleted);
        Assert.True(consent.Deny(asked.Id));

        Assert.Equal(ScreenshotConsentAnswer.Denied, await b);
        Assert.Equal(ScreenshotConsentAnswer.Allowed, await consent.RequestAsync(SessionA, "first", Ct));
    }

    [Fact]
    public async Task ConcurrentRequestsOfOneSession_ShareOneQuestion_AndOtherSessionsQueueBehindIt()
    {
        var consent = new ScreenshotConsent(_time);
        Task<ScreenshotConsentAnswer>[] fromA = [.. Enumerable.Range(0, 5).Select(_ => consent.RequestAsync(SessionA, "a", Ct))];
        Task<ScreenshotConsentAnswer> fromB = consent.RequestAsync(SessionB, "b", Ct);

        IReadOnlyList<ScreenshotConsentRequest> waiting = await WaitingAsync(consent, 2);
        Assert.Equal([SessionA, SessionB], waiting.Select(r => r.Session));

        Assert.True(consent.Allow(waiting[0].Id));
        Assert.All(await Task.WhenAll(fromA), answer => Assert.Equal(ScreenshotConsentAnswer.Allowed, answer));
        Assert.False(fromB.IsCompleted);
        Assert.Equal(SessionB, Assert.Single(consent.Waiting).Session);

        Assert.True(consent.Deny(waiting[1].Id));
        Assert.Equal(ScreenshotConsentAnswer.Denied, await fromB);
    }

    [Fact]
    public async Task CallerGoingAway_RemovesTheQuestion_OnlyWhenNoCallerIsLeft()
    {
        var consent = new ScreenshotConsent(_time);
        using var firstGone = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        using var secondGone = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task<ScreenshotConsentAnswer> first = consent.RequestAsync(SessionA, "a", firstGone.Token);
        Task<ScreenshotConsentAnswer> second = consent.RequestAsync(SessionA, "a", secondGone.Token);
        await WaitingAsync(consent, 1);

        await firstGone.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Single(consent.Waiting); // the second caller still waits

        await secondGone.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        Assert.Empty(consent.Waiting);
        Assert.Null(consent.DecisionFor(SessionA));
    }

    [Fact]
    public async Task TooManySessionsWaiting_IsRefusedWithoutAsking()
    {
        var consent = new ScreenshotConsent(_time);
        var sessions = Enumerable.Range(0, ScreenshotConsent.MaxWaiting).Select(i => i.ToString("x32", System.Globalization.CultureInfo.InvariantCulture)).ToList();
        List<Task<ScreenshotConsentAnswer>> pending = [.. sessions.Select(s => consent.RequestAsync(s, "c", Ct))];
        await WaitingAsync(consent, ScreenshotConsent.MaxWaiting);

        Assert.Equal(ScreenshotConsentAnswer.TooManyWaiting, await consent.RequestAsync(SessionB, "c", Ct));
        Assert.Equal(ScreenshotConsent.MaxWaiting, consent.Waiting.Count);

        _time.Advance(ScreenshotConsent.AnswerTimeout);
        Assert.All(await Task.WhenAll(pending), answer => Assert.Equal(ScreenshotConsentAnswer.NotAnswered, answer));
    }

    [Fact]
    public async Task OldestAnswers_AreForgottenBeyondTheLimit_SoThoseSessionsAskAgain()
    {
        var consent = new ScreenshotConsent(_time);
        for (int i = 0; i <= ScreenshotConsent.MaxRemembered; i++)
        {
            string session = i.ToString("x32", System.Globalization.CultureInfo.InvariantCulture);
            Task<ScreenshotConsentAnswer> asked = consent.RequestAsync(session, "c", Ct);
            consent.Allow(Assert.Single(await WaitingAsync(consent, 1)).Id);
            Assert.Equal(ScreenshotConsentAnswer.Allowed, await asked);
        }

        Assert.Null(consent.DecisionFor(0.ToString("x32", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.True(consent.DecisionFor(ScreenshotConsent.MaxRemembered.ToString("x32", System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData(null, "an unnamed client")]
    [InlineData("   ", "an unnamed client")]
    [InlineData("claude-code 2.1.0", "claude-code 2.1.0")]
    [InlineData("evil\u202Eedoc\nname\t\u0007x", "evil edoc name x")]
    public void ClientName_IsCleanedToDisplayText(string? raw, string expected) =>
        Assert.Equal(expected, ScreenshotConsent.CleanClientName(raw));

    [Fact]
    public void ClientName_IsCut()
    {
        string cleaned = ScreenshotConsent.CleanClientName(new string('a', 500));
        Assert.Equal(ScreenshotConsent.MaxClientNameLength + 1, cleaned.Length);
        Assert.EndsWith("…", cleaned, StringComparison.Ordinal);
    }
}
