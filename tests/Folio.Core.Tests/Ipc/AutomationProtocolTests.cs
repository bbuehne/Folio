using System.Collections.Concurrent;
using System.IO.Pipes;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Paths;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Ipc;

/// <summary>The Folio.Snap automation commands over the instance pipe (ADR 0110).</summary>
public sealed class AutomationProtocolTests : IAsyncLifetime
{
    private const string WindowId = "0123456789abcdef0123456789abcdef";

    private readonly string _dataDir = NewDataDir();
    private readonly FakeAutomation _automation = new();
    private readonly FakeShell _shell = new();
    private readonly ConcurrentQueue<Exception> _connectionErrors = new();
    private InstanceIdentity? _identity;
    private InstanceServer? _server;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InstanceIdentity Identity => _identity!;

    private AutomationClient Client => new(Identity.PipeName, Guard, Guard);

    public ValueTask InitializeAsync()
    {
        AppPaths paths = PathsFor(_dataDir);
        _identity = InstanceIdentity.ForCurrentProcess(paths);
        _server = InstanceServer.Start(
            _identity.PipeName,
            _shell.HandleAsync,
            new InstanceServerOptions
            {
                HandshakeTimeout = TimeSpan.FromSeconds(5),
                ConnectionError = _connectionErrors.Enqueue,
                Automation = AutomationEndpoint.Create(paths, _automation),
            });
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _server!.DisposeAsync();

    private static string Request(string type, string payload) => $$"""{"v":1,"type":"{{type}}","payload":{{payload}}}""";

    private async Task<string> RawErrorCodeAsync(string json)
    {
        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(Identity);
        await SendJsonAsync(pipe, json);
        return await ReceiveErrorCodeAsync(pipe);
    }

    [Fact]
    public async Task Welcome_AnnouncesAutomation_WhenEnabled()
    {
        await using InstanceClient client = await ConnectAsync(Identity);

        Assert.Equal([IpcProtocol.OpenCapability, AutomationProtocol.Capability], client.ServerCapabilities);
    }

    [Fact]
    public async Task OpenWindow_PassesValidatedArgumentsAndReturnsTheWindow()
    {
        _automation.Opened = new AutomationWindowOpened(WindowId, 2, AutomationViewMode.Split);

        AutomationWindowOpened opened = await Client.OpenWindowAsync(
            new AutomationOpenWindow([Native(@"C:\work\a.md"), Native(@"C:\work\sub\..\b.md")], AutomationViewMode.Split, 1280, 800), Ct);

        AutomationOpenWindow received = Assert.Single(_automation.OpenCommands);
        Assert.Equal([Native(@"C:\work\a.md"), Native(@"C:\work\b.md")], received.Paths);
        Assert.Equal(AutomationViewMode.Split, received.ViewMode);
        Assert.Equal((1280, 800), (received.Width, received.Height));
        Assert.Equal(new AutomationWindowOpened(WindowId, 2, AutomationViewMode.Split), opened);
    }

    [Fact]
    public async Task OpenWindow_WithNoPathsAndNoViewMode_IsAnEmptyWindow()
    {
        await Client.OpenWindowAsync(new AutomationOpenWindow([], null, 320, 240), Ct);

        AutomationOpenWindow received = Assert.Single(_automation.OpenCommands);
        Assert.Empty(received.Paths);
        Assert.Null(received.ViewMode);
    }

    [Fact]
    public async Task SetTheme_WaitRendered_Capture_Close_Quit_RoundTrip()
    {
        AutomationClient client = Client;

        await client.SetThemeAsync(AutomationTheme.Dark, Ct);
        AutomationRendered rendered = await client.WaitRenderedAsync(WindowId, TimeSpan.FromMilliseconds(1500), Ct);
        AutomationCaptured captured = await client.CaptureAsync(WindowId, Ct);
        await client.CloseWindowAsync(WindowId, Ct);
        await client.QuitAsync(Ct);

        Assert.Equal([AutomationTheme.Dark], _automation.Themes);
        Assert.Equal(new AutomationRendered(WindowId, 0), rendered);
        Assert.Equal((WindowId, TimeSpan.FromMilliseconds(1500)), Assert.Single(_automation.Waits));
        Assert.Equal(new AutomationCaptured(@"C:\data\capture.png", 640, 480, true), captured);
        Assert.Equal([WindowId], _automation.Closed);
        Assert.Equal(1, _automation.QuitCount);
    }

    [Fact]
    public async Task CaptureDialog_And_DismissDialog_RoundTrip()
    {
        AutomationClient client = Client;

        AutomationCaptured captured = await client.CaptureDialogAsync(TimeSpan.FromMilliseconds(2500), Ct);
        await client.DismissDialogAsync(Ct);

        Assert.Equal(new AutomationCaptured(@"C:\data\dialog.png", 420, 260, true), captured);
        Assert.Equal(TimeSpan.FromMilliseconds(2500), Assert.Single(_automation.DialogWaits));
        Assert.Equal(1, _automation.DismissCount);
    }

    [Fact]
    public async Task RunCommand_PassesTheWindowAndCommandId()
    {
        await Client.RunCommandAsync(WindowId, "view.toggleOutline", Ct);

        Assert.Equal((WindowId, "view.toggleOutline"), Assert.Single(_automation.Commands));
    }

    [Fact]
    public async Task RunCommand_HandlerRefusal_KeepsItsCode()
    {
        _automation.Failure = new AutomationException(IpcProtocol.ErrorCodes.InvalidRequest, "There is no command 'x'.");

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(() => Client.RunCommandAsync(WindowId, "x", Ct));

        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, ex.Code);
        Assert.Equal("There is no command 'x'.", ex.RemoteMessage);
    }

    [Fact]
    public async Task ShowToolTip_PassesTheWindowElementAndName()
    {
        await Client.ShowToolTipAsync(WindowId, "DocumentTab", "notes.md", Ct);
        await Client.ShowToolTipAsync(WindowId, "SomeButton", null, Ct);

        Assert.Equal(
            [(WindowId, "DocumentTab", (string?)"notes.md"), (WindowId, "SomeButton", null)],
            _automation.ToolTips.ToArray());
    }

    [Fact]
    public async Task ShowToolTip_HandlerRefusal_KeepsItsCode()
    {
        _automation.Failure = new AutomationException(IpcProtocol.ErrorCodes.InvalidRequest, "No tooltip.");

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(() => Client.ShowToolTipAsync(WindowId, "x", null, Ct));

        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, ex.Code);
    }

    [Theory]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","automationId":"","name":"a"}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","automationId":"Doc Tab"}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","automationId":"DocumentTab","name":""}""")]
    [InlineData("""{"windowId":"short","automationId":"DocumentTab"}""")]
    public async Task ShowToolTip_InvalidArguments_AreRejectedBeforeTheShellSeesThem(string payload)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, await RawErrorCodeAsync(Request(AutomationProtocol.MessageTypes.ShowToolTip, payload)));
        Assert.Equal(0, _automation.CallCount);
    }

    [Fact]
    public async Task CaptureOwnedWindow_PassesTheAutomationIdAndTimeout_AndReturnsTheCapture()
    {
        AutomationCaptured captured = await Client.CaptureOwnedWindowAsync(WindowId, "QuickOpen", TimeSpan.FromMilliseconds(3500), Ct);

        Assert.Equal(new AutomationCaptured(@"C:\data\owned.png", 500, 400, true), captured);
        Assert.Equal((WindowId, "QuickOpen", TimeSpan.FromMilliseconds(3500)), Assert.Single(_automation.OwnedCaptures));
    }

    [Theory]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","commandId":""}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","commandId":"1view"}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","commandId":"view toggle"}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","commandId":"view/toggle"}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","commandId":"view.toggle\u0000"}""")]
    [InlineData("""{"windowId":"not-a-window","commandId":"view.toggleOutline"}""")]
    public async Task RunCommand_InvalidArguments_AreRejectedBeforeTheShellSeesThem(string payload)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, await RawErrorCodeAsync(Request(AutomationProtocol.MessageTypes.RunCommand, payload)));
        Assert.Equal(0, _automation.CallCount);
    }

    [Fact]
    public async Task RunCommand_AnOverlongId_IsRejected()
    {
        string id = "a" + new string('b', AutomationProtocol.MaxIdLength);
        string json = Request(AutomationProtocol.MessageTypes.RunCommand, $$"""{"windowId":"{{WindowId}}","commandId":"{{id}}"}""");

        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, await RawErrorCodeAsync(json));
        Assert.Equal(0, _automation.CallCount);
    }

    [Theory]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","automationId":"","timeoutMs":100}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","automationId":"Quick Open","timeoutMs":100}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","automationId":"QuickOpen","timeoutMs":0}""")]
    [InlineData("""{"windowId":"0123456789abcdef0123456789abcdef","automationId":"QuickOpen","timeoutMs":600001}""")]
    [InlineData("""{"windowId":"short","automationId":"QuickOpen","timeoutMs":100}""")]
    public async Task CaptureOwned_InvalidArguments_AreRejectedBeforeTheShellSeesThem(string payload)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, await RawErrorCodeAsync(Request(AutomationProtocol.MessageTypes.CaptureOwned, payload)));
        Assert.Equal(0, _automation.CallCount);
    }

    [Theory]
    [InlineData(AutomationProtocol.MessageTypes.RunCommand, """{"windowId":"0123456789abcdef0123456789abcdef"}""")]
    [InlineData(AutomationProtocol.MessageTypes.RunCommand, """{"commandId":"view.toggleOutline"}""")]
    [InlineData(AutomationProtocol.MessageTypes.CaptureOwned, """{"windowId":"0123456789abcdef0123456789abcdef","automationId":"QuickOpen"}""")]
    public async Task RunCommandAndCaptureOwned_MissingFields_AreMalformed(string type, string payload)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.Malformed, await RawErrorCodeAsync(Request(type, payload)));
        Assert.Equal(0, _automation.CallCount);
    }

    [Theory]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":["relative\\a.md"],"width":800,"height":600}""")]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":["C:\\a*.md"],"width":800,"height":600}""")]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":[],"viewMode":"preview","width":800,"height":600}""")]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":[],"width":319,"height":600}""")]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":[],"width":7681,"height":600}""")]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":[],"width":800,"height":239}""")]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":[],"width":800,"height":4321}""")]
    [InlineData(AutomationProtocol.MessageTypes.SetTheme, """{"theme":"system"}""")]
    [InlineData(AutomationProtocol.MessageTypes.SetTheme, """{"theme":"Dark"}""")]
    [InlineData(AutomationProtocol.MessageTypes.WaitRendered, """{"windowId":"0123456789abcdef0123456789abcdef","timeoutMs":0}""")]
    [InlineData(AutomationProtocol.MessageTypes.WaitRendered, """{"windowId":"0123456789abcdef0123456789abcdef","timeoutMs":600001}""")]
    [InlineData(AutomationProtocol.MessageTypes.WaitRendered, """{"windowId":"0123456789ABCDEF0123456789ABCDEF","timeoutMs":10}""")]
    [InlineData(AutomationProtocol.MessageTypes.Capture, """{"windowId":"not-a-window"}""")]
    [InlineData(AutomationProtocol.MessageTypes.CaptureDialog, """{"timeoutMs":0}""")]
    [InlineData(AutomationProtocol.MessageTypes.CaptureDialog, """{"timeoutMs":600001}""")]
    [InlineData(AutomationProtocol.MessageTypes.CloseWindow, """{"windowId":"0123456789abcdef0123456789abcde"}""")]
    public async Task InvalidArguments_AreRejectedBeforeTheShellSeesThem(string type, string payload)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, await RawErrorCodeAsync(Request(type, payload)));
        Assert.Equal(0, _automation.CallCount);
    }

    [Fact]
    public async Task TooManyPaths_AreRejected()
    {
        string paths = string.Join(',', Enumerable.Range(0, AutomationProtocol.MaxPaths + 1).Select(i => $"\"C:\\\\f{i}.md\""));
        string json = Request(AutomationProtocol.MessageTypes.OpenWindow, $$"""{"paths":[{{paths}}],"width":800,"height":600}""");

        Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, await RawErrorCodeAsync(json));
        Assert.Equal(0, _automation.CallCount);
    }

    [Theory]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":[],"width":800}""")]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"width":800,"height":600}""")]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":[],"width":"800","height":600}""")]
    [InlineData(AutomationProtocol.MessageTypes.SetTheme, """{}""")]
    [InlineData(AutomationProtocol.MessageTypes.WaitRendered, """{"windowId":"0123456789abcdef0123456789abcdef"}""")]
    [InlineData(AutomationProtocol.MessageTypes.CaptureDialog, """{}""")]
    [InlineData(AutomationProtocol.MessageTypes.DismissDialog, """null""")]
    [InlineData(AutomationProtocol.MessageTypes.Quit, """null""")]
    public async Task MissingOrMistypedFields_AreMalformed(string type, string payload)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.Malformed, await RawErrorCodeAsync(Request(type, payload)));
        Assert.Equal(0, _automation.CallCount);
    }

    [Theory]
    [InlineData(AutomationProtocol.MessageTypes.Done)]
    [InlineData(AutomationProtocol.MessageTypes.Captured)]
    public async Task ResultTypesSentAsRequests_AreProtocolViolations(string type)
    {
        Assert.Equal(IpcProtocol.ErrorCodes.ProtocolViolation, await RawErrorCodeAsync(Request(type, "{}")));
    }

    [Fact]
    public async Task AnUnknownAutomationLikeType_IsUnknown()
    {
        Assert.Equal(IpcProtocol.ErrorCodes.UnknownType, await RawErrorCodeAsync(Request("automationTeleport", "{}")));
    }

    [Fact]
    public async Task HandlerAutomationException_KeepsItsCode()
    {
        _automation.Failure = new AutomationException(IpcProtocol.ErrorCodes.Timeout, "Window did not render.");

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(
            () => Client.WaitRenderedAsync(WindowId, TimeSpan.FromSeconds(1), Ct));

        Assert.Equal(IpcProtocol.ErrorCodes.Timeout, ex.Code);
        Assert.Equal("Window did not render.", ex.RemoteMessage);
    }

    [Fact]
    public async Task HandlerCrash_IsRejected_AndTheServerKeepsServing()
    {
        _automation.Failure = new InvalidOperationException("boom");

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(() => Client.CaptureAsync(WindowId, Ct));
        Assert.Equal(IpcProtocol.ErrorCodes.Rejected, ex.Code);
        Assert.Contains("boom", ex.RemoteMessage, StringComparison.Ordinal);

        _automation.Failure = null;
        await Client.SetThemeAsync(AutomationTheme.Light, Ct);
        Assert.Equal([AutomationTheme.Light], _automation.Themes);
    }

    [Fact]
    public async Task OpenStillWorks_WithAutomationEnabled()
    {
        await using InstanceClient client = await ConnectAsync(Identity);

        Assert.Equal(ExitCodes.Success, await client.ForwardAsync(Launch(), Guard, Ct));
        Assert.Equal([new OpenTarget(Native(@"C:\work\a.md"), null)], (await _shell.NextRequestAsync()).Targets);
    }

    [Fact]
    public async Task ServerShutdownDuringACommand_AnswersShuttingDown()
    {
        var release = new TaskCompletionSource();
        _automation.Hold = release.Task;
        Task<AutomationRendered> wait = Client.WaitRenderedAsync(WindowId, TimeSpan.FromSeconds(20), Ct);
        await _automation.Entered.Task.WaitAsync(Guard, Ct);

        await _server!.DisposeAsync();

        IpcRemoteErrorException ex = await Assert.ThrowsAsync<IpcRemoteErrorException>(() => wait.WaitAsync(Guard, Ct));
        Assert.Equal(IpcProtocol.ErrorCodes.ShuttingDown, ex.Code);
        release.TrySetResult();
    }

    /// <summary>A stand-in for the WPF AutomationHost: records calls, returns canned results.</summary>
    private sealed class FakeAutomation : IAutomationHandler
    {
        private int _callCount;

        public ConcurrentQueue<AutomationOpenWindow> OpenCommands { get; } = new();

        public ConcurrentQueue<AutomationTheme> Themes { get; } = new();

        public ConcurrentQueue<(string, TimeSpan)> Waits { get; } = new();

        public ConcurrentQueue<string> Closed { get; } = new();

        public ConcurrentQueue<TimeSpan> DialogWaits { get; } = new();

        private int _dismissCount;

        public int DismissCount => Volatile.Read(ref _dismissCount);

        private int _quitCount;

        public int QuitCount => Volatile.Read(ref _quitCount);

        public int CallCount => Volatile.Read(ref _callCount);

        public AutomationWindowOpened Opened { get; set; } = new(WindowId, 1, AutomationViewMode.Raw);

        public Exception? Failure { get; set; }

        public Task? Hold { get; set; }

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<AutomationWindowOpened> OpenWindowAsync(AutomationOpenWindow command, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            OpenCommands.Enqueue(command);
            return Opened;
        }

        public async Task SetThemeAsync(AutomationTheme theme, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            Themes.Enqueue(theme);
        }

        public async Task<AutomationRendered> WaitRenderedAsync(string windowId, TimeSpan timeout, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            Waits.Enqueue((windowId, timeout));
            return new AutomationRendered(windowId, 0);
        }

        public async Task<AutomationCaptured> CaptureAsync(string windowId, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            return new AutomationCaptured(@"C:\data\capture.png", 640, 480, true);
        }

        public async Task<AutomationCaptured> CaptureDialogAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            DialogWaits.Enqueue(timeout);
            return new AutomationCaptured(@"C:\data\dialog.png", 420, 260, true);
        }

        public async Task DismissDialogAsync(CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            Interlocked.Increment(ref _dismissCount);
        }

        public ConcurrentQueue<(string, string)> Commands { get; } = new();

        public ConcurrentQueue<(string, string, TimeSpan)> OwnedCaptures { get; } = new();

        public async Task RunCommandAsync(string windowId, string commandId, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            Commands.Enqueue((windowId, commandId));
        }

        public ConcurrentQueue<(string, string, string?)> ToolTips { get; } = new();

        public async Task ShowToolTipAsync(string windowId, string automationId, string? name, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            ToolTips.Enqueue((windowId, automationId, name));
        }

        public async Task<AutomationCaptured> CaptureOwnedWindowAsync(string windowId, string automationId, TimeSpan timeout, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            OwnedCaptures.Enqueue((windowId, automationId, timeout));
            return new AutomationCaptured(@"C:\data\owned.png", 500, 400, true);
        }

        public async Task CloseWindowAsync(string windowId, CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            Closed.Enqueue(windowId);
        }

        public async Task QuitAsync(CancellationToken cancellationToken)
        {
            await EnterAsync(cancellationToken);
            Interlocked.Increment(ref _quitCount);
        }

        private async Task EnterAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            Entered.TrySetResult();
            if (Hold is { } hold)
            {
                await hold.WaitAsync(cancellationToken);
            }

            if (Failure is { } failure)
            {
                throw failure;
            }
        }
    }
}

/// <summary>Servers without automation (an older build, or a primary not started with --automation).</summary>
public sealed class AutomationDisabledTests : IAsyncLifetime
{
    private readonly InstanceIdentity _identity = NewIdentity();
    private readonly FakeShell _shell = new();
    private InstanceServer? _server;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _server = InstanceServer.Start(_identity.PipeName, _shell.HandleAsync, new InstanceServerOptions { HandshakeTimeout = TimeSpan.FromSeconds(5) });
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _server!.DisposeAsync();

    [Fact]
    public async Task Welcome_DoesNotAnnounceAutomation()
    {
        await using InstanceClient client = await ConnectAsync(_identity);

        Assert.Equal([IpcProtocol.OpenCapability], client.ServerCapabilities);
    }

    [Theory]
    [InlineData(AutomationProtocol.MessageTypes.OpenWindow, """{"paths":[],"width":800,"height":600}""")]
    [InlineData(AutomationProtocol.MessageTypes.SetTheme, """{"theme":"dark"}""")]
    [InlineData(AutomationProtocol.MessageTypes.WaitRendered, """{"windowId":"0123456789abcdef0123456789abcdef","timeoutMs":10}""")]
    [InlineData(AutomationProtocol.MessageTypes.Capture, """{"windowId":"0123456789abcdef0123456789abcdef"}""")]
    [InlineData(AutomationProtocol.MessageTypes.CaptureDialog, """{"timeoutMs":10}""")]
    [InlineData(AutomationProtocol.MessageTypes.DismissDialog, """{}""")]
    [InlineData(AutomationProtocol.MessageTypes.RunCommand, """{"windowId":"0123456789abcdef0123456789abcdef","commandId":"view.toggleOutline"}""")]
    [InlineData(AutomationProtocol.MessageTypes.CaptureOwned, """{"windowId":"0123456789abcdef0123456789abcdef","automationId":"QuickOpen","timeoutMs":10}""")]
    [InlineData(AutomationProtocol.MessageTypes.CloseWindow, """{"windowId":"0123456789abcdef0123456789abcdef"}""")]
    [InlineData(AutomationProtocol.MessageTypes.Quit, """{}""")]
    [InlineData(AutomationProtocol.MessageTypes.Done, """{}""")]
    public async Task AutomationMessages_AreUnknownTypes_LikeOnAV1OnlyServer(string type, string payload)
    {
        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity);
        await SendJsonAsync(pipe, $$"""{"v":1,"type":"{{type}}","payload":{{payload}}}""");

        Assert.Equal(IpcProtocol.ErrorCodes.UnknownType, await ReceiveErrorCodeAsync(pipe));
        Assert.False(_shell.TryGetRequest(out _));
    }

    [Fact]
    public async Task AutomationClient_ReportsUnavailable_WithoutSendingTheCommand()
    {
        var client = new AutomationClient(_identity.PipeName, Guard, Guard);

        await Assert.ThrowsAsync<AutomationUnavailableException>(() => client.QuitAsync(Ct));
    }
}

/// <summary>The rule that automation never runs on the real user profile (ADR 0110).</summary>
public sealed class AutomationPolicyTests
{
    private static AppPaths RealProfile() =>
        AppPaths.Resolve(null, _ => null, folder => folder == Environment.SpecialFolder.ApplicationData ? @"C:\Users\u\AppData\Roaming" : @"C:\Users\u\AppData\Local");

    private static LaunchOptions Options(bool automation) => new(Native(@"C:\work"), [], false, false, null, automation);

    [Fact]
    public void Endpoint_RefusesTheRealProfile()
    {
        Assert.Throws<InvalidOperationException>(() => AutomationEndpoint.Create(RealProfile(), new NoAutomation()));
    }

    [Fact]
    public void Endpoint_AcceptsAnOverriddenDataDirectory()
    {
        Assert.NotNull(AutomationEndpoint.Create(PathsFor(NewDataDir()), new NoAutomation()));
    }

    [Fact]
    public void LaunchPolicy_RefusesAutomationWithoutOverride()
    {
        string? error = AutomationLaunchPolicy.Validate(Options(automation: true), RealProfile());

        Assert.NotNull(error);
        Assert.Contains("--data-dir", error, StringComparison.Ordinal);
        Assert.Contains(AppPaths.DataDirEnvironmentVariable, error, StringComparison.Ordinal);
    }

    [Fact]
    public void LaunchPolicy_AllowsAutomationWithCliOrEnvironmentOverride()
    {
        Assert.Null(AutomationLaunchPolicy.Validate(Options(automation: true), PathsFor(NewDataDir())));
        AppPaths fromEnv = AppPaths.Resolve(null, name => name == AppPaths.DataDirEnvironmentVariable ? Here(@"C:\snap\data") : null, _ => throw new InvalidOperationException());
        Assert.Null(AutomationLaunchPolicy.Validate(Options(automation: true), fromEnv));
    }

    [Fact]
    public void LaunchPolicy_DoesNotAffectNormalLaunches()
    {
        Assert.Null(AutomationLaunchPolicy.Validate(Options(automation: false), RealProfile()));
    }

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, "1", true)]
    [InlineData(false, null, false)]
    [InlineData(false, "0", false)]
    [InlineData(false, "true", false)]
    public void NoActivate_WithOverriddenDataDir_FollowsAutomationOrTheVariable(bool automation, string? variable, bool expected)
    {
        Func<string, string?> env = name => name == AutomationLaunchPolicy.NoActivateEnvironmentVariable ? variable : null;

        Assert.Equal(expected, AutomationLaunchPolicy.NoActivate(Options(automation), PathsFor(NewDataDir()), env));
    }

    [Fact]
    public void NoActivate_IsNeverOnForTheRealProfile()
    {
        Func<string, string?> env = name => name == AutomationLaunchPolicy.NoActivateEnvironmentVariable ? "1" : null;

        Assert.False(AutomationLaunchPolicy.NoActivate(Options(automation: true), RealProfile(), env));
        Assert.False(AutomationLaunchPolicy.NoActivate(Options(automation: false), RealProfile(), env));
    }

    [Fact]
    public void CapturesDirectory_IsUnderTheLocalRoot()
    {
        AppPaths paths = PathsFor(Here(@"C:\snap\data"));

        Assert.Equal(Here(@"C:\snap\data\local\Automation\Captures"), paths.AutomationCapturesDirectory);
    }

    private sealed class NoAutomation : IAutomationHandler
    {
        public Task<AutomationWindowOpened> OpenWindowAsync(AutomationOpenWindow command, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SetThemeAsync(AutomationTheme theme, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AutomationRendered> WaitRenderedAsync(string windowId, TimeSpan timeout, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AutomationCaptured> CaptureAsync(string windowId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AutomationCaptured> CaptureDialogAsync(TimeSpan timeout, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DismissDialogAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RunCommandAsync(string windowId, string commandId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ShowToolTipAsync(string windowId, string automationId, string? name, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AutomationCaptured> CaptureOwnedWindowAsync(string windowId, string automationId, TimeSpan timeout, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task CloseWindowAsync(string windowId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task QuitAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
