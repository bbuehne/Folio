using System.Collections.Concurrent;
using System.IO.Pipes;
using Folio.Core.Ipc;
using Folio.Core.Tests.Mcp;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

/// <summary>The display commands of folio mcp over the real instance pipe (ADR 0711): validation, round trips, error codes.</summary>
public sealed class DisplayProtocolTests : IAsyncLifetime
{
    private readonly FakeDisplay _display = new();
    private readonly FakeShell _shell = new();
    private readonly ConcurrentQueue<Exception> _connectionErrors = new();
    private InstanceIdentity? _identity;
    private InstanceServer? _server;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InstanceIdentity Identity => _identity!;

    private DisplayClient Client => new(Identity.PipeName, Guard, Guard);

    public ValueTask InitializeAsync()
    {
        _identity = NewIdentity();
        _server = InstanceServer.Start(
            _identity.PipeName,
            _shell.HandleAsync,
            new InstanceServerOptions
            {
                HandshakeTimeout = TimeSpan.FromSeconds(5),
                ConnectionError = _connectionErrors.Enqueue,
                Display = new DisplayEndpoint(_display),
            });
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _server!.DisposeAsync();

    private static string Request(string type, string payload) => $$"""{"v":1,"type":"{{type}}","payload":{{SamplePaths.Arguments(payload)}}}""";

    private async Task<string> RawErrorCodeAsync(string json)
    {
        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(Identity);
        await SendJsonAsync(pipe, json);
        return await ReceiveErrorCodeAsync(pipe);
    }

    [Fact]
    public async Task Welcome_AnnouncesDisplay_WhenEnabled()
    {
        await using InstanceClient client = await ConnectAsync(Identity);

        Assert.Equal([IpcProtocol.OpenCapability, DisplayProtocol.Capability], client.ServerCapabilities);
    }

    [Fact]
    public async Task Open_PassesTheNormalizedCommand_AndReturnsTheTab()
    {
        _display.Opened = new DisplayOpened(FakeDisplay.Tab, true, RenderWaitOutcome.TimedOut);

        DisplayOpened opened = await Client.OpenAsync(
            new DisplayOpenCommand(Path.Combine(SamplePaths.Folder, "sub", "..", "notes.md"), 42, DisplayViewMode.Split, TimeSpan.FromMilliseconds(1500)), Ct);

        DisplayOpenCommand received = Assert.Single(_display.Opens);
        Assert.Equal(new DisplayOpenCommand(SamplePaths.Notes, 42, DisplayViewMode.Split, TimeSpan.FromMilliseconds(1500)), received);
        Assert.True(opened.AlreadyOpen);
        Assert.Equal(RenderWaitOutcome.TimedOut, opened.RenderWait);
        AssertTab(FakeDisplay.Tab, opened.Tab);
    }

    [Fact]
    public async Task ListTabs_ReturnsEveryTab_IncludingUntitled()
    {
        DisplayTab untitled = FakeDisplay.Tab with
        {
            Path = null, Title = "Untitled-1", WindowNumber = 2, IsActive = false, ViewMode = DisplayViewMode.Raw,
            AvailableViewModes = [DisplayViewMode.Raw], Format = "text", HasUnsavedChanges = true, UpdatesOnHold = true,
        };
        _display.Tabs = [FakeDisplay.Tab, untitled];

        IReadOnlyList<DisplayTab> tabs = await Client.ListTabsAsync(Ct);

        Assert.Equal(2, tabs.Count);
        AssertTab(FakeDisplay.Tab, tabs[0]);
        AssertTab(untitled, tabs[1]);
    }

    [Fact]
    public async Task RenderReport_RoundTripsTheProblems()
    {
        DisplayRenderReport result = await Client.RenderReportAsync(SamplePaths.Notes, TimeSpan.FromSeconds(3), Ct);

        Assert.Equal((SamplePaths.Notes, TimeSpan.FromSeconds(3)), Assert.Single(_display.Reports));
        Assert.Equal(RenderWaitOutcome.Complete, result.RenderWait);
        Assert.Equal("complete", result.Report.State);
        Assert.Equal(4, result.Report.Version);
        Assert.Equal((1, 1, 0), (result.Report.BlockErrors, result.Report.RemoteImagesBlocked, result.Report.ProblemsOmitted));
        Assert.Equal(_display.Report.Problems, result.Report.Problems);
    }

    [Fact]
    public async Task RenderReport_CutsLongText_AndCapsTheProblemList()
    {
        string longText = new('x', DisplayProtocol.MaxProblemText + 10);
        _display.Report = new RenderReport(
            "complete", 1, 0, 0, null,
            [.. Enumerable.Range(1, DisplayProtocol.MaxProblems + 5).Select(i => new RenderProblem("math", i, longText, longText))],
            2, null);

        DisplayRenderReport result = await Client.RenderReportAsync(SamplePaths.Notes, TimeSpan.Zero, Ct);

        Assert.Equal(DisplayProtocol.MaxProblems, result.Report.Problems.Count);
        Assert.Equal(7, result.Report.ProblemsOmitted);
        Assert.Equal(DisplayProtocol.MaxProblemText + 1, result.Report.Problems[0].Message.Length);
        Assert.EndsWith("…", result.Report.Problems[0].Source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NotWaited_RoundTrips()
    {
        _display.ReportWait = RenderWaitOutcome.NotWaited;

        DisplayRenderReport result = await Client.RenderReportAsync(SamplePaths.Notes, TimeSpan.Zero, Ct);

        Assert.Equal(RenderWaitOutcome.NotWaited, result.RenderWait);
    }

    [Fact]
    public async Task Close_And_Reveal_RoundTrip()
    {
        await Client.CloseAsync(SamplePaths.Notes, Ct);
        DisplayTab tab = await Client.RevealAsync(SamplePaths.Notes, 9, Ct);

        Assert.Equal(SamplePaths.Notes, Assert.Single(_display.Closes));
        Assert.Equal((SamplePaths.Notes, 9), Assert.Single(_display.Reveals));
        AssertTab(FakeDisplay.Tab, tab);
    }

    [Theory]
    [InlineData(DisplayProtocol.ErrorCodes.UnsavedChanges)]
    [InlineData(DisplayProtocol.ErrorCodes.NotOpen)]
    [InlineData(DisplayProtocol.ErrorCodes.Unsupported)]
    [InlineData(DisplayProtocol.ErrorCodes.NotFound)]
    public async Task HandlerRefusals_KeepTheirCodeAndMessage(string code)
    {
        _display.Failure = new DisplayException(code, "It was left open.");

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(() => Client.CloseAsync(SamplePaths.Notes, Ct));

        Assert.Equal(code, ex.Code);
        Assert.Equal("It was left open.", ex.RemoteMessage);
        Assert.Empty(_connectionErrors); // an expected answer is not a server problem
    }

    [Fact]
    public async Task Screenshot_RoundTripsTheCommandAndThePng()
    {
        byte[] png = FakeDisplay.OnePixelPng;
        _display.Shot = new DisplayScreenshot(FakeDisplay.Tab, png, 1, 1, 3000, 3000);
        var command = new DisplayScreenshotCommand(Path.Combine(SamplePaths.Folder, "sub", "..", "notes.md"), null, DisplayViewMode.Split, "0123456789abcdef0123456789abcdef", "claude-code 2.1");

        DisplayScreenshot shot = await Client.ScreenshotAsync(command, Ct);

        Assert.Equal(command with { Path = SamplePaths.Notes }, Assert.Single(_display.Screenshots));
        Assert.Equal(png, shot.Png);
        Assert.Equal((1, 1, 3000, 3000), (shot.Width, shot.Height, shot.CapturedWidth, shot.CapturedHeight));
        AssertTab(FakeDisplay.Tab, shot.Tab);
    }

    [Fact]
    public async Task Screenshot_ByWindow_RoundTrips()
    {
        var command = new DisplayScreenshotCommand(null, 3, null, "0123456789abcdef0123456789abcdef", string.Empty);

        await Client.ScreenshotAsync(command, Ct);

        Assert.Equal(command, Assert.Single(_display.Screenshots));
    }

    [Fact]
    public async Task Screenshot_AboveTheCap_IsNeverSent()
    {
        _display.Shot = new DisplayScreenshot(FakeDisplay.Tab, new byte[ScreenshotLimits.MaxPngBytes + 1], 10, 10, 10, 10);

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(
            () => Client.ScreenshotAsync(new DisplayScreenshotCommand(null, null, null, "0123456789abcdef0123456789abcdef", "c"), Ct));

        Assert.Equal(IpcProtocol.ErrorCodes.Rejected, ex.Code);
    }

    [Theory]
    [InlineData(DisplayProtocol.ErrorCodes.Refused)]
    [InlineData(DisplayProtocol.ErrorCodes.NotVisible)]
    public async Task Screenshot_Refusals_KeepTheirCode(string code)
    {
        _display.Failure = new DisplayException(code, "The user denied screenshots for this session.");

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(
            () => Client.ScreenshotAsync(new DisplayScreenshotCommand(null, null, null, "0123456789abcdef0123456789abcdef", "c"), Ct));

        Assert.Equal(code, ex.Code);
        Assert.Empty(_connectionErrors);
    }

    [Fact]
    public async Task AHandlerCrash_IsRejected_AndReported()
    {
        _display.Failure = new InvalidOperationException("boom");

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(() => Client.ListTabsAsync(Ct));

        Assert.Equal(IpcProtocol.ErrorCodes.Rejected, ex.Code);
    }

    [Theory]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"\\\\server\\share\\a.md","timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"relative\\a.md","timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"C:\\a.md:stream","timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"C:\\docs\\NUL.md","timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"C:\\a.md","line":0,"timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"C:\\a.md","line":100000001,"timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"C:\\a.md","viewMode":"preview","timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"C:\\a.md","timeoutMs":-1}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"C:\\a.md","timeoutMs":120001}""")]
    [InlineData(DisplayProtocol.MessageTypes.RenderReport, """{"path":"\\\\?\\C:\\a.md","timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.RenderReport, """{"path":"C:\\a.md","timeoutMs":999999}""")]
    [InlineData(DisplayProtocol.MessageTypes.Close, """{"path":"C:\\*.md"}""")]
    [InlineData(DisplayProtocol.MessageTypes.Close, """{"path":""}""")]
    [InlineData(DisplayProtocol.MessageTypes.Reveal, """{"path":"C:\\a.md","line":0}""")]
    [InlineData(DisplayProtocol.MessageTypes.Reveal, """{"path":"//server/a.md","line":3}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"session":"0123456789abcdef0123456789abcdef","client":"c","path":"C:\\a.md","window":1}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"session":"0123456789abcdef0123456789abcdef","client":"c","window":0}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"session":"0123456789abcdef0123456789abcdef","client":"c","window":1001}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"session":"0123456789abcdef0123456789abcdef","client":"c","viewMode":"preview"}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"session":"0123456789abcdef0123456789abcdef","client":"c","path":"\\\\server\\a.md"}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"session":"0123456789ABCDEF0123456789ABCDEF","client":"c"}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"session":"0123","client":"c"}""")]
    public async Task InvalidArguments_AreRejectedBeforeTheShellSeesThem(string type, string payload)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, await RawErrorCodeAsync(Request(type, payload)));
        Assert.Equal(0, _display.CallCount);
    }

    [Theory]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"line":3,"timeoutMs":100}""")]
    [InlineData(DisplayProtocol.MessageTypes.Open, """{"path":"C:\\a.md"}""")]
    [InlineData(DisplayProtocol.MessageTypes.Reveal, """{"path":"C:\\a.md"}""")]
    [InlineData(DisplayProtocol.MessageTypes.Close, """{}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"client":"c"}""")]
    [InlineData(DisplayProtocol.MessageTypes.Screenshot, """{"session":"0123456789abcdef0123456789abcdef"}""")]
    public async Task MissingFields_AreMalformed(string type, string payload)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.Malformed, await RawErrorCodeAsync(Request(type, payload)));
        Assert.Equal(0, _display.CallCount);
    }

    [Theory]
    [InlineData(DisplayProtocol.MessageTypes.Opened)]
    [InlineData(DisplayProtocol.MessageTypes.Tabs)]
    [InlineData(DisplayProtocol.MessageTypes.Report)]
    [InlineData(DisplayProtocol.MessageTypes.ScreenshotTaken)]
    public async Task ReplyTypes_SentAsRequests_AreProtocolViolations(string type)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.ProtocolViolation, await RawErrorCodeAsync(Request(type, "{}")));
        Assert.Equal(0, _display.CallCount);
    }

    [Fact]
    public async Task WithoutTheEndpoint_DisplayIsNotAnnounced_AndTheClientSaysSo()
    {
        InstanceIdentity identity = NewIdentity();
        await using InstanceServer plain = InstanceServer.Start(identity.PipeName, new FakeShell().HandleAsync);

        await using (InstanceClient client = await ConnectAsync(identity))
        {
            Assert.DoesNotContain(DisplayProtocol.Capability, client.ServerCapabilities);
        }

        await Assert.ThrowsAsync<DisplayUnavailableException>(() => new DisplayClient(identity.PipeName, Guard, Guard).ListTabsAsync(Ct));

        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(identity);
        await SendJsonAsync(pipe, Request(DisplayProtocol.MessageTypes.ListTabs, "{}"));
        Assert.Equal(IpcProtocol.ErrorCodes.UnknownType, await ReceiveErrorCodeAsync(pipe));
    }

    private static void AssertTab(DisplayTab expected, DisplayTab actual)
    {
        IReadOnlyList<DisplayViewMode> none = Array.Empty<DisplayViewMode>();
        Assert.Equal(expected with { AvailableViewModes = none }, actual with { AvailableViewModes = none });
        Assert.Equal(expected.AvailableViewModes, actual.AvailableViewModes);
    }
}
