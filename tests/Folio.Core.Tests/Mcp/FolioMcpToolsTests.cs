using System.Collections.Concurrent;
using System.Text.Json;
using Folio.Core.Ipc;
using Folio.Core.Mcp;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Folio.Core.Tests.Mcp;

/// <summary>The folio mcp tools against a fake Folio (ADR 0710, 0712): arguments are untrusted, results and errors have one shape.</summary>
public sealed class FolioMcpToolsTests
{
    private static readonly string Notes = SamplePaths.Notes;

    private readonly FakeDisplay _display = new();
    private readonly ConcurrentQueue<string> _existsChecks = new();
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase) { Notes };
    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase) { SamplePaths.Folder };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FolioMcpTools Tools => new(
        _display,
        path =>
        {
            _existsChecks.Enqueue(path);
            return _files.Contains(path);
        },
        path =>
        {
            _existsChecks.Enqueue(path);
            return _folders.Contains(path);
        });

    private Task<CallToolResult> CallAsync(string name, string arguments = "{}") =>
        Tools.CallAsync(name, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(SamplePaths.Arguments(arguments)), Ct);

    private static JsonElement Structured(CallToolResult result)
    {
        Assert.NotNull(result.StructuredContent);
        JsonElement json = result.StructuredContent.Value;
        // The text block carries the same JSON, for clients that read only text.
        TextContentBlock text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content));
        if (result.IsError != true)
        {
            Assert.Equal(json.GetRawText(), text.Text);
        }

        return json;
    }

    private static void AssertError(CallToolResult result, string code)
    {
        Assert.True(result.IsError);
        JsonElement error = Structured(result).GetProperty("error");
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        TextContentBlock text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content));
        Assert.StartsWith(code + ": ", text.Text, StringComparison.Ordinal);
    }

    // ---- Definitions -------------------------------------------------------------------------------------------------

    [Fact]
    public void Definitions_AreTheDisplayToolsScreenshotAndComments_WithStrictSchemas()
    {
        Assert.Equal(["open", "render_report", "list_tabs", "close", "reveal", "screenshot", "list_comments", "reply_to_comment"], FolioMcpTools.Definitions.Select(t => t.Name));
        foreach (Tool tool in FolioMcpTools.Definitions)
        {
            Assert.Equal("object", tool.InputSchema.GetProperty("type").GetString());
            Assert.False(tool.InputSchema.GetProperty("additionalProperties").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.NotNull(tool.Annotations);
            Assert.False(tool.Annotations.DestructiveHint);
            Assert.False(tool.Annotations.OpenWorldHint);
        }

        Assert.True(FolioMcpTools.Definitions.Single(t => t.Name == "list_tabs").Annotations!.ReadOnlyHint);
        Assert.True(FolioMcpTools.Definitions.Single(t => t.Name == "render_report").Annotations!.ReadOnlyHint);
        Assert.Equal(["path", "line"], FolioMcpTools.Definitions.Single(t => t.Name == "reveal").InputSchema.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
    }

    // ---- open --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Open_PassesTheNormalizedPath_AndTheDefaults()
    {
        CallToolResult result = await CallAsync("open", """{"path":"C:/docs/sub/../notes.md"}""");

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(new DisplayOpenCommand(Notes, null, null, TimeSpan.FromMilliseconds(FolioMcpTools.DefaultRenderWaitMs)), Assert.Single(_display.Opens));
        JsonElement json = Structured(result);
        Assert.Equal(Notes, json.GetProperty("tab").GetProperty("path").GetString());
        Assert.Equal("rendered", json.GetProperty("tab").GetProperty("view").GetString());
        Assert.False(json.GetProperty("tab").GetProperty("unsaved_changes").GetBoolean());
        Assert.False(json.GetProperty("tab").GetProperty("updates_on_hold").GetBoolean());
        Assert.False(json.GetProperty("already_open").GetBoolean());
        Assert.Equal("complete", json.GetProperty("render").GetString());
    }

    [Fact]
    public async Task Open_PassesLineViewAndWait()
    {
        _display.Opened = new DisplayOpened(FakeDisplay.Tab, true, RenderWaitOutcome.TimedOut);

        CallToolResult result = await CallAsync("open", $$"""{"path":"C:\\docs\\notes.md","line":12,"view":"split","wait_for_render_ms":0}""");

        Assert.Equal(new DisplayOpenCommand(Notes, 12, DisplayViewMode.Split, TimeSpan.Zero), Assert.Single(_display.Opens));
        Assert.True(Structured(result).GetProperty("already_open").GetBoolean());
        Assert.Equal("timeout", Structured(result).GetProperty("render").GetString());
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"path":null}""")]
    [InlineData("""{"path":42}""")]
    [InlineData("""{"path":["C:\\docs\\notes.md"]}""")]
    [InlineData("""{"path":"notes.md"}""")]
    [InlineData("""{"path":"..\\..\\notes.md"}""")]
    [InlineData("""{"path":"\\\\attacker\\share\\notes.md"}""")]
    [InlineData("""{"path":"//attacker/share/notes.md"}""")]
    [InlineData("""{"path":"/net/attacker/notes.md"}""")]
    [InlineData("""{"path":"/dev/tty"}""")]
    [InlineData("""{"path":"\\\\?\\C:\\docs\\notes.md"}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md:hidden"}""")]
    [InlineData("""{"path":"C:\\docs\\*.md"}""")]
    [InlineData("""{"path":"C:\\docs\\con.md"}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","line":0}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","line":-4}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","line":1.5}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","line":"3"}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","line":100000001}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","line":99999999999999999999}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","view":"preview"}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","view":"RAW"}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","view":1}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","wait_for_render_ms":-1}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","wait_for_render_ms":120001}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","save":true}""")]
    [InlineData("""{"path":"C:\\docs\\notes.md","command":"del C:\\docs\\notes.md"}""")]
    public async Task Open_InvalidArguments_AreRefused_BeforeAnythingIsTouched(string arguments)
    {
        CallToolResult result = await CallAsync("open", arguments);

        AssertError(result, FolioMcpTools.ErrorCodes.InvalidArgument);
        Assert.Equal(0, _display.CallCount);
        Assert.Empty(_existsChecks); // a refused path is never even looked up (no SMB contact for \\attacker paths)
    }

    [Fact]
    public async Task Open_AMissingFile_IsNotFound_AndFolioIsNotStarted()
    {
        AssertError(await CallAsync("open", """{"path":"C:\\docs\\missing.md"}"""), FolioMcpTools.ErrorCodes.NotFound);
        AssertError(await CallAsync("open", """{"path":"C:\\docs"}"""), FolioMcpTools.ErrorCodes.NotFound);

        Assert.Equal(0, _display.CallCount);
    }

    [Fact]
    public async Task Open_DoesNotChangeTheFile()
    {
        string dir = Directory.CreateTempSubdirectory("folio-mcp-").FullName;
        try
        {
            string path = Path.Combine(dir, "notes.md");
            byte[] bytes = [0xEF, 0xBB, 0xBF, (byte)'#', (byte)' ', (byte)'a', (byte)'\r', (byte)'\n', (byte)'b', (byte)'\n'];
            await File.WriteAllBytesAsync(path, bytes, Ct);
            DateTime written = File.GetLastWriteTimeUtc(path);

            CallToolResult result = await new FolioMcpTools(_display).CallAsync(
                "open", new Dictionary<string, JsonElement> { ["path"] = JsonSerializer.SerializeToElement(path) }, Ct);

            Assert.NotEqual(true, result.IsError);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct));
            Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // ---- render_report -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task RenderReport_ReturnsTheProblemsWithTheirLines()
    {
        CallToolResult result = await CallAsync("render_report", """{"path":"C:\\docs\\notes.md","wait_for_render_ms":2500}""");

        Assert.Equal((Notes, TimeSpan.FromMilliseconds(2500)), Assert.Single(_display.Reports));
        JsonElement json = Structured(result);
        Assert.Equal("complete", json.GetProperty("state").GetString());
        Assert.Equal(1, json.GetProperty("block_errors").GetInt32());
        Assert.Equal(1, json.GetProperty("remote_images_blocked").GetInt32());
        JsonElement[] problems = [.. json.GetProperty("problems").EnumerateArray()];
        Assert.Equal(2, problems.Length);
        Assert.Equal(("math", 7, "x^"), (problems[0].GetProperty("kind").GetString(), problems[0].GetProperty("line").GetInt32(), problems[0].GetProperty("source").GetString()));
        Assert.Equal("image", problems[1].GetProperty("kind").GetString());
        Assert.Equal(0, json.GetProperty("problems_omitted").GetInt32());
    }

    [Fact]
    public async Task RenderReport_UsesTheDefaultWait_AndCarriesTheNote()
    {
        _display.Report = new RenderReport("isolated", null, 0, 0, null, [], 0, "HTML is not inspected.");

        JsonElement json = Structured(await CallAsync("render_report", """{"path":"C:\\docs\\notes.md"}"""));

        Assert.Equal(TimeSpan.FromMilliseconds(FolioMcpTools.DefaultRenderWaitMs), Assert.Single(_display.Reports).Timeout);
        Assert.Equal("isolated", json.GetProperty("state").GetString());
        Assert.False(json.TryGetProperty("version", out _));
        Assert.Equal("HTML is not inspected.", json.GetProperty("note").GetString());
    }

    [Fact]
    public async Task RenderReport_WhenFolioIsNotRunning_SaysSo()
    {
        _display.Failure = new FolioNotRunningException();

        AssertError(await CallAsync("render_report", """{"path":"C:\\docs\\notes.md"}"""), FolioMcpTools.ErrorCodes.FolioNotRunning);
    }

    // ---- list_tabs ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ListTabs_ListsTheTabs()
    {
        JsonElement json = Structured(await CallAsync("list_tabs"));

        Assert.True(json.GetProperty("folio_running").GetBoolean());
        JsonElement tab = Assert.Single(json.GetProperty("tabs").EnumerateArray());
        Assert.Equal(Notes, tab.GetProperty("path").GetString());
        Assert.Equal(["raw", "rendered", "split"], tab.GetProperty("views").EnumerateArray().Select(v => v.GetString()));
        Assert.True(tab.GetProperty("selected").GetBoolean());
        Assert.Equal("markdown", tab.GetProperty("format").GetString());
    }

    [Fact]
    public async Task ListTabs_WhenFolioIsNotRunning_IsAnEmptyList_NotAnError()
    {
        _display.Failure = new FolioNotRunningException();

        CallToolResult result = await CallAsync("list_tabs");

        Assert.NotEqual(true, result.IsError);
        JsonElement json = Structured(result);
        Assert.False(json.GetProperty("folio_running").GetBoolean());
        Assert.Empty(json.GetProperty("tabs").EnumerateArray());
    }

    [Fact]
    public async Task ListTabs_TakesNoArguments()
    {
        AssertError(await CallAsync("list_tabs", """{"all":true}"""), FolioMcpTools.ErrorCodes.InvalidArgument);
        Assert.Equal(0, _display.CallCount);
    }

    // ---- close and reveal --------------------------------------------------------------------------------------------

    [Fact]
    public async Task Close_ClosesTheTab()
    {
        JsonElement json = Structured(await CallAsync("close", """{"path":"C:\\docs\\notes.md"}"""));

        Assert.Equal(Notes, Assert.Single(_display.Closes));
        Assert.Equal(Notes, json.GetProperty("closed").GetString());
    }

    [Fact]
    public async Task Close_ATabWithUnsavedChanges_IsRefused_NotDiscarded()
    {
        _display.Failure = new IpcRemoteErrorException(DisplayProtocol.ErrorCodes.UnsavedChanges, "'notes.md' has unsaved changes, so it was left open.");

        CallToolResult result = await CallAsync("close", """{"path":"C:\\docs\\notes.md"}""");

        AssertError(result, FolioMcpTools.ErrorCodes.UnsavedChanges);
        Assert.Contains("left open", Structured(result).GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal([nameof(FakeDisplay.CloseAsync)], _display.Calls); // no second attempt, no save, nothing else
    }

    [Fact]
    public async Task Reveal_PassesTheLine_AndRequiresIt()
    {
        JsonElement json = Structured(await CallAsync("reveal", """{"path":"C:\\docs\\notes.md","line":30}"""));
        Assert.Equal((Notes, 30), Assert.Single(_display.Reveals));
        Assert.Equal(30, json.GetProperty("line").GetInt32());

        AssertError(await CallAsync("reveal", """{"path":"C:\\docs\\notes.md"}"""), FolioMcpTools.ErrorCodes.InvalidArgument);
        AssertError(await CallAsync("reveal", """{"path":"C:\\docs\\notes.md","line":0}"""), FolioMcpTools.ErrorCodes.InvalidArgument);
        Assert.Single(_display.Reveals);
    }

    // ---- screenshot --------------------------------------------------------------------------------------------------

    [Fact]
    public void Screenshot_Schema_HasNoRequiredArguments_AndTheThreeViews()
    {
        Tool tool = FolioMcpTools.Definitions.Single(t => t.Name == "screenshot");

        Assert.False(tool.InputSchema.TryGetProperty("required", out _));
        JsonElement properties = tool.InputSchema.GetProperty("properties");
        Assert.Equal(["path", "window", "view"], properties.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["raw", "rendered", "split"], properties.GetProperty("view").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(DisplayProtocol.MaxWindowNumber, properties.GetProperty("window").GetProperty("maximum").GetInt32());
        Assert.True(tool.Annotations!.ReadOnlyHint);
        Assert.Contains("asks the user", tool.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Screenshot_OfAPath_ReturnsTheJsonAndThePngImage()
    {
        _display.Shot = new DisplayScreenshot(FakeDisplay.Tab, FakeDisplay.OnePixelPng, 1, 1, 2, 2);
        var tools = Tools;

        CallToolResult result = await tools.CallAsync(
            "screenshot", JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(SamplePaths.Arguments("""{"path":"C:/docs/sub/../notes.md","view":"rendered"}""")), "claude-code 2.1", Ct);

        Assert.NotEqual(true, result.IsError);
        DisplayScreenshotCommand command = Assert.Single(_display.Screenshots);
        Assert.Equal(new DisplayScreenshotCommand(Notes, null, DisplayViewMode.Rendered, tools.SessionId, "claude-code 2.1"), command);
        Assert.Equal(2, result.Content.Count);
        TextContentBlock text = Assert.IsType<TextContentBlock>(result.Content[0]);
        ImageContentBlock image = Assert.IsType<ImageContentBlock>(result.Content[1]);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(FakeDisplay.OnePixelPng, image.DecodedData.ToArray());
        JsonElement json = result.StructuredContent!.Value;
        Assert.Equal(json.GetRawText(), text.Text);
        Assert.Equal(Notes, json.GetProperty("tab").GetProperty("path").GetString());
        Assert.True(json.GetProperty("scaled").GetBoolean());
        Assert.Equal(2, json.GetProperty("captured_width").GetInt32());
        Assert.Empty(_existsChecks); // the file is not looked up: it must be open, which Folio checks
    }

    [Fact]
    public async Task Screenshot_OfAWindowOrTheActiveTab_PassesNoPath_AndKeepsOneSessionPerServer()
    {
        var tools = Tools;
        await tools.CallAsync("screenshot", JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""{"window":2}"""), null, Ct);
        await tools.CallAsync("screenshot", new Dictionary<string, JsonElement>(), null, Ct);

        DisplayScreenshotCommand[] calls = [.. _display.Screenshots];
        Assert.Equal(new DisplayScreenshotCommand(null, 2, null, tools.SessionId, string.Empty), calls[0]);
        Assert.Equal(new DisplayScreenshotCommand(null, null, null, tools.SessionId, string.Empty), calls[1]);
        Assert.True(DisplayEndpoint.IsSessionId(tools.SessionId));
        Assert.NotEqual(tools.SessionId, Tools.SessionId); // another server (connection) is another session
    }

    [Theory]
    [InlineData("""{"path":"C:\\docs\\notes.md","window":1}""")]
    [InlineData("""{"window":0}""")]
    [InlineData("""{"window":1001}""")]
    [InlineData("""{"window":"1"}""")]
    [InlineData("""{"view":"preview"}""")]
    [InlineData("""{"path":"\\\\server\\share\\a.md"}""")]
    [InlineData("""{"path":"notes.md"}""")]
    [InlineData("""{"scale":2}""")]
    public async Task Screenshot_RefusesBadArguments_BeforeAskingAnyone(string arguments)
    {
        AssertError(await CallAsync("screenshot", arguments), FolioMcpTools.ErrorCodes.InvalidArgument);
        Assert.Equal(0, _display.CallCount);
    }

    [Theory]
    [InlineData(DisplayProtocol.ErrorCodes.Refused, FolioMcpTools.ErrorCodes.Refused)]
    [InlineData(DisplayProtocol.ErrorCodes.NotVisible, FolioMcpTools.ErrorCodes.NotVisible)]
    [InlineData(DisplayProtocol.ErrorCodes.NotOpen, FolioMcpTools.ErrorCodes.NotOpen)]
    public async Task Screenshot_FolioErrors_BecomeErrorResults_WithoutAnImage(string remote, string code)
    {
        _display.Failure = new IpcRemoteErrorException(remote, "no");

        CallToolResult result = await CallAsync("screenshot");

        AssertError(result, code);
        Assert.DoesNotContain(result.Content, c => c is ImageContentBlock);
    }

    [Fact]
    public async Task Screenshot_ALongClientName_IsCutForThePipe()
    {
        await Tools.CallAsync("screenshot", new Dictionary<string, JsonElement>(), new string('x', 2000), Ct);

        Assert.Equal(DisplayProtocol.MaxClientLength, Assert.Single(_display.Screenshots).Client.Length);
    }

    // ---- Failures ----------------------------------------------------------------------------------------------------

    public static TheoryData<Exception, string> Failures => new()
    {
        { new IpcRemoteErrorException(DisplayProtocol.ErrorCodes.NotOpen, "not open"), FolioMcpTools.ErrorCodes.NotOpen },
        { new IpcRemoteErrorException(DisplayProtocol.ErrorCodes.Unsupported, "binary"), FolioMcpTools.ErrorCodes.Unsupported },
        { new IpcRemoteErrorException(DisplayProtocol.ErrorCodes.NotFound, "gone"), FolioMcpTools.ErrorCodes.NotFound },
        { new IpcRemoteErrorException(IpcProtocol.ErrorCodes.InvalidRequest, "bad"), FolioMcpTools.ErrorCodes.InvalidArgument },
        { new IpcRemoteErrorException(IpcProtocol.ErrorCodes.UnknownType, "old"), FolioMcpTools.ErrorCodes.FolioTooOld },
        { new IpcRemoteErrorException(IpcProtocol.ErrorCodes.Rejected, "crash"), FolioMcpTools.ErrorCodes.Failed },
        { new DisplayUnavailableException("old"), FolioMcpTools.ErrorCodes.FolioTooOld },
        { new InstanceUnavailableException("no"), FolioMcpTools.ErrorCodes.FolioUnavailable },
        { new IpcConnectionLostException("lost"), FolioMcpTools.ErrorCodes.FolioUnavailable },
        { new UnauthorizedAccessException("foreign pipe"), FolioMcpTools.ErrorCodes.FolioUnavailable },
        { new TimeoutException("slow"), FolioMcpTools.ErrorCodes.Timeout },
        { new System.ComponentModel.Win32Exception(2), FolioMcpTools.ErrorCodes.FolioUnavailable },
        { new InvalidOperationException("other"), FolioMcpTools.ErrorCodes.Failed },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Failures_BecomeErrorResults_NotExceptions(Exception failure, string code)
    {
        _display.Failure = failure;

        AssertError(await CallAsync("open", """{"path":"C:\\docs\\notes.md"}"""), code);
    }

    [Fact]
    public async Task AnUnknownTool_IsAnErrorResult()
    {
        AssertError(await CallAsync("save", """{"path":"C:\\docs\\notes.md"}"""), FolioMcpTools.ErrorCodes.UnknownTool);
        Assert.Equal(0, _display.CallCount);
    }

    [Fact]
    public async Task Cancellation_ByTheClient_IsNotSwallowed()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        _display.Failure = new OperationCanceledException(cts.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Tools.CallAsync("list_tabs", new Dictionary<string, JsonElement>(), cts.Token));
    }
}
