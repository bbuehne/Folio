using System.Buffers;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Folio.Core.Comments;
using Folio.Core.Ipc;
using ModelContextProtocol.Protocol;

namespace Folio.Core.Mcp;

/// <summary>
/// The tools of <c>folio mcp</c> (ADR 0710, schemas and error shapes in ADR 0712): <c>open</c>, <c>render_report</c>,
/// <c>list_tabs</c>, <c>close</c>, <c>reveal</c>, <c>screenshot</c> (ADR 0715 amendment), <c>list_comments</c> and <c>reply_to_comment</c> (ADR 0869). Every argument is untrusted (it comes from a model's tool call): unknown
/// properties, wrong types and out-of-range values are refused before anything reaches Folio, and paths must satisfy
/// <see cref="DisplayPaths"/>. No tool edits, saves or discards a document, and none runs a shell or a program other than
/// Folio itself.
/// <para>Results: <c>structuredContent</c> is a JSON object and the single text block is the same JSON. Errors are tool
/// results with <c>isError: true</c>, text <c>"&lt;code&gt;: &lt;message&gt;"</c> and <c>structuredContent</c>
/// <c>{"error": {"code", "message"}}</c>; the codes are the <see cref="ErrorCodes"/>.</para>
/// </summary>
public sealed partial class FolioMcpTools
{
    /// <summary>Default for <c>wait_for_render_ms</c>: long enough for a cold start of Folio and a page with diagrams.</summary>
    public const int DefaultRenderWaitMs = 30_000;

    private const string PathProperty = "path";
    private const string LineProperty = "line";
    private const string ViewProperty = "view";
    private const string WaitProperty = "wait_for_render_ms";
    private const string WindowProperty = "window";

    private static readonly JsonWriterOptions WriterOptions = new() { Indented = false };

    /// <summary>For results that are mostly people's text: other scripts stay readable instead of becoming <c>\uXXXX</c>.</summary>
    private static readonly JsonWriterOptions ReadableOptions = new() { Indented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IFolioDisplay _display;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, bool> _directoryExists;
    private readonly CommentStore? _comments;
    private readonly string _session = Guid.NewGuid().ToString("N");

    /// <param name="fileExists">Test seam (default <see cref="File.Exists"/>); only called with paths <see cref="DisplayPaths"/> accepted.</param>
    /// <param name="directoryExists">Test seam (default <see cref="Directory.Exists"/>), likewise.</param>
    /// <param name="comments">The review comments; without it the comment tools answer <c>failed</c> (tests of the other tools).</param>
    public FolioMcpTools(
        IFolioDisplay display, Func<string, bool>? fileExists = null, Func<string, bool>? directoryExists = null, CommentStore? comments = null)
    {
        ArgumentNullException.ThrowIfNull(display);
        _display = display;
        _fileExists = fileExists ?? File.Exists;
        _directoryExists = directoryExists ?? Directory.Exists;
        _comments = comments;
    }

    /// <summary>
    /// This server's session id for <c>screenshot</c> consent: new for every <c>FolioMcpTools</c>, and the real server makes one per
    /// <c>folio mcp</c> process, which serves exactly one MCP client connection (stdio). The person's answer holds for it only.
    /// </summary>
    public string SessionId => _session;

    /// <summary>The <c>error.code</c> values of a failed tool call.</summary>
    public static class ErrorCodes
    {
        /// <summary>An argument is missing, of the wrong type, out of range, or not allowed (unknown property, bad path).</summary>
        public const string InvalidArgument = "invalid_argument";

        /// <summary>No tool of that name.</summary>
        public const string UnknownTool = "unknown_tool";

        /// <summary>The file does not exist (or is a folder).</summary>
        public const string NotFound = "not_found";

        /// <summary>The file is not open in Folio.</summary>
        public const string NotOpen = "not_open";

        /// <summary>The tab has unsaved changes; it was left open and nothing was asked.</summary>
        public const string UnsavedChanges = "unsaved_changes";

        /// <summary>Folio does not show this kind of file, or the view is not available for it.</summary>
        public const string Unsupported = "unsupported";

        /// <summary>Folio is not running (only <c>open</c> starts it).</summary>
        public const string FolioNotRunning = "folio_not_running";

        /// <summary>Folio could not be reached or started, or the pipe belongs to someone else.</summary>
        public const string FolioUnavailable = "folio_unavailable";

        /// <summary>The running Folio is too old for these tools.</summary>
        public const string FolioTooOld = "folio_too_old";

        /// <summary>Folio did not answer in time.</summary>
        public const string Timeout = "timeout";

        /// <summary>The tab is not shown as it would have to be for a screenshot (minimized or hidden window, not the selected
        /// tab, another view than asked for). Folio does not change that itself.</summary>
        public const string NotVisible = "not_visible";

        /// <summary>The person denied screenshots for this session or did not answer in time.</summary>
        public const string Refused = "refused";

        /// <summary>The document or the comment cannot take more (ADR 0869).</summary>
        public const string LimitReached = "limit_reached";

        /// <summary>Folio refused or failed for another reason (the message says which).</summary>
        public const string Failed = "failed";
    }

    /// <summary>The tool list, with JSON Schemas for the arguments.</summary>
    public static IList<Tool> Definitions { get; } =
    [
        Define(
            "open",
            "Open a file in Folio",
            "Shows a local file in Folio, the Markdown/HTML viewer, and waits until it has rendered. Starts Folio in the background " +
            "if it is not running. If the file is already open its tab is selected instead of opening a second one. Folio never " +
            "takes the keyboard focus for this. Display only: the file is never edited or saved. Supported: Markdown, HTML, CSV/TSV, " +
            "LaTeX, logs (.log, .jsonl), Jupyter notebooks, images (PNG, JPEG, GIF, WebP, SVG), plain text and common code files.",
            $$"""
            {
              "type": "object",
              "properties": {
                "path": { "type": "string", "description": "Absolute path on a local drive, for example {{JsonEncodedText.Encode(DisplayPaths.Example)}}. Network paths are refused." },
                "line": { "type": "integer", "minimum": 1, "maximum": {{DisplayProtocol.MaxLine}}, "description": "1-based line to move the caret to and scroll into view." },
                "view": { "type": "string", "enum": ["raw", "rendered", "split"], "description": "raw: source only; rendered: the rendered document only; split: both. Omit to keep the tab's current view; a file that is not open yet starts in the user's default view (rendered unless changed in Settings, raw for text and code), and with line a rendered-only tab switches to split so the line is visible." },
                "wait_for_render_ms": { "type": "integer", "minimum": 0, "maximum": {{DisplayProtocol.MaxTimeoutMs}}, "description": "How long to wait for the render to finish (default {{DefaultRenderWaitMs}}). 0 returns without waiting." }
              },
              "required": ["path"],
              "additionalProperties": false
            }
            """,
            readOnly: false,
            idempotent: true),
        Define(
            "render_report",
            "Report render problems",
            "Reports what Folio's rendered view of an open file shows and what went wrong: Mermaid, math (KaTeX), Vega chart and map " +
            "blocks that failed with their error and source line, images left out (remote content blocked, outside the document's " +
            "folder) and refused links. Waits for the render to finish first. The file must be open (use open first). HTML documents " +
            "render in an isolated view that Folio does not inspect, so their report has no problem list.",
            $$"""
            {
              "type": "object",
              "properties": {
                "path": { "type": "string", "description": "Absolute path of an open file." },
                "wait_for_render_ms": { "type": "integer", "minimum": 0, "maximum": {{DisplayProtocol.MaxTimeoutMs}}, "description": "How long to wait for the render to finish before reporting (default {{DefaultRenderWaitMs}})." }
              },
              "required": ["path"],
              "additionalProperties": false
            }
            """,
            readOnly: true,
            idempotent: true),
        Define(
            "list_tabs",
            "List open tabs",
            "Lists the tabs open in Folio, window by window: path, title, view mode, format, whether it is the selected tab, " +
            "whether it has unsaved changes and whether the user put updates on hold (the tab may then show an older version than the file). Does not start Folio; when it is not running the list is empty.",
            """
            {
              "type": "object",
              "properties": {},
              "additionalProperties": false
            }
            """,
            readOnly: true,
            idempotent: true),
        Define(
            "close",
            "Close a tab",
            "Closes the Folio tab showing a file. A tab with unsaved changes is never closed and nothing is discarded: the call fails " +
            "with unsaved_changes and the tab stays open for the user.",
            """
            {
              "type": "object",
              "properties": {
                "path": { "type": "string", "description": "Absolute path of an open file." }
              },
              "required": ["path"],
              "additionalProperties": false
            }
            """,
            readOnly: false,
            idempotent: false),
        Define(
            "reveal",
            "Reveal a line",
            "Selects the tab of an open file and moves the caret to a line, scrolled into view; a tab showing only the rendered view switches to split so the line is visible. The file must be open (use open with " +
            "line to open and reveal in one call).",
            $$"""
            {
              "type": "object",
              "properties": {
                "path": { "type": "string", "description": "Absolute path of an open file." },
                "line": { "type": "integer", "minimum": 1, "maximum": {{DisplayProtocol.MaxLine}}, "description": "1-based line." }
              },
              "required": ["path", "line"],
              "additionalProperties": false
            }
            """,
            readOnly: false,
            idempotent: true),
        Define(
            "screenshot",
            "Screenshot a tab",
            "Returns a PNG image of what a Folio tab shows now: the page of the tab's content view (the rendered preview, the editor, " +
            "or both in split view; an HTML document's isolated view as shown). Nothing else on the screen is captured. The first " +
            "screenshot of this session asks the user in Folio (Allow screenshots for this session / Deny) and waits up to " +
            $"{ScreenshotConsentSeconds} seconds for the answer; without an answer, or after Deny, the call fails with refused, and " +
            "after Deny every later screenshot of this session fails without asking. Folio never restores, resizes, focuses or brings " +
            "a window forward for this: a minimized or hidden window, or a tab that is not the selected tab of its window, fails with " +
            "not_visible (use open to select the tab). The image is scaled down to at most " +
            $"{ScreenshotLimits.MaxEdge} pixels on its long side and about 1.15 megapixels in all.",
            $$"""
            {
              "type": "object",
              "properties": {
                "path": { "type": "string", "description": "Absolute path of an open file whose tab to capture. Omit both path and window for the selected tab of the most recently active window." },
                "window": { "type": "integer", "minimum": 1, "maximum": {{DisplayProtocol.MaxWindowNumber}}, "description": "Window number from list_tabs: capture its selected tab. Not together with path." },
                "view": { "type": "string", "enum": ["raw", "rendered", "split"], "description": "The view the tab must be showing (raw: source, rendered: rendered document, split: both). The view is never switched for a screenshot: a tab showing another view fails with not_visible; use open with view first. Omit to capture whatever the tab shows." }
              },
              "additionalProperties": false
            }
            """,
            readOnly: true,
            idempotent: false),
        .. CommentDefinitions,
    ];

    private static int ScreenshotConsentSeconds => (int)ScreenshotConsent.AnswerTimeout.TotalSeconds;

    /// <summary>Runs one tool call. Never throws for bad input or an unreachable Folio: those are error results.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled (the client cancelled the call).</exception>
    public Task<CallToolResult> CallAsync(string? name, IDictionary<string, JsonElement>? arguments, CancellationToken cancellationToken) =>
        CallAsync(name, arguments, clientName: null, cancellationToken);

    /// <summary>Runs one tool call for the MCP client named <paramref name="clientName"/> (from its <c>initialize</c>; shown to the
    /// person when <c>screenshot</c> asks). Never throws for bad input or an unreachable Folio: those are error results.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled (the client cancelled the call).</exception>
    public async Task<CallToolResult> CallAsync(
        string? name, IDictionary<string, JsonElement>? arguments, string? clientName, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, JsonElement> args = arguments is null
            ? new Dictionary<string, JsonElement>()
            : new Dictionary<string, JsonElement>(arguments, StringComparer.Ordinal);
        try
        {
            return name switch
            {
                "open" => await OpenAsync(args, cancellationToken).ConfigureAwait(false),
                "render_report" => await RenderReportAsync(args, cancellationToken).ConfigureAwait(false),
                "list_tabs" => await ListTabsAsync(args, cancellationToken).ConfigureAwait(false),
                "close" => await CloseAsync(args, cancellationToken).ConfigureAwait(false),
                "reveal" => await RevealAsync(args, cancellationToken).ConfigureAwait(false),
                "screenshot" => await ScreenshotAsync(args, clientName, cancellationToken).ConfigureAwait(false),
                "list_comments" => await ListCommentsAsync(args, cancellationToken).ConfigureAwait(false),
                "reply_to_comment" => await ReplyToCommentAsync(args, clientName, cancellationToken).ConfigureAwait(false),
                _ => Error(ErrorCodes.UnknownTool, $"There is no tool '{name}'. The tools are {string.Join(", ", Definitions.Select(t => t.Name))}."),
            };
        }
        catch (ArgumentError e)
        {
            return Error(ErrorCodes.InvalidArgument, e.Message);
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return FromFailure(e);
        }
    }

    private async Task<CallToolResult> OpenAsync(IReadOnlyDictionary<string, JsonElement> args, CancellationToken cancellationToken)
    {
        Allow(args, PathProperty, LineProperty, ViewProperty, WaitProperty);
        string path = RequirePath(args);
        int? line = OptionalInt(args, LineProperty, 1, DisplayProtocol.MaxLine);
        DisplayViewMode? view = OptionalView(args);
        int wait = OptionalInt(args, WaitProperty, 0, DisplayProtocol.MaxTimeoutMs) ?? DefaultRenderWaitMs;
        if (_directoryExists(path))
        {
            return Error(ErrorCodes.NotFound, $"'{path}' is a folder. open shows files.");
        }

        if (!_fileExists(path))
        {
            return Error(ErrorCodes.NotFound, $"The file '{path}' does not exist.");
        }

        DisplayOpened opened = await _display.OpenAsync(new DisplayOpenCommand(path, line, view, TimeSpan.FromMilliseconds(wait)), cancellationToken)
            .ConfigureAwait(false);
        return Success(w =>
        {
            WriteTab(w, "tab", opened.Tab);
            w.WriteBoolean("already_open", opened.AlreadyOpen);
            w.WriteString("render", DisplayWire.ToWire(opened.RenderWait));
        });
    }

    private async Task<CallToolResult> RenderReportAsync(IReadOnlyDictionary<string, JsonElement> args, CancellationToken cancellationToken)
    {
        Allow(args, PathProperty, WaitProperty);
        string path = RequirePath(args);
        int wait = OptionalInt(args, WaitProperty, 0, DisplayProtocol.MaxTimeoutMs) ?? DefaultRenderWaitMs;
        DisplayRenderReport result = await _display.RenderReportAsync(path, TimeSpan.FromMilliseconds(wait), cancellationToken).ConfigureAwait(false);
        RenderReport report = result.Report;
        return Success(w =>
        {
            WriteTab(w, "tab", result.Tab);
            w.WriteString("render", DisplayWire.ToWire(result.RenderWait));
            w.WriteString("state", report.State);
            if (report.Version is { } version)
            {
                w.WriteNumber("version", version);
            }

            w.WriteNumber("block_errors", report.BlockErrors);
            w.WriteNumber("remote_images_blocked", report.RemoteImagesBlocked);
            if (report.Notice is { } notice)
            {
                w.WriteString("notice", notice);
            }

            w.WriteStartArray("problems");
            foreach (RenderProblem problem in report.Problems)
            {
                w.WriteStartObject();
                w.WriteString("kind", problem.Kind);
                if (problem.Line is { } line)
                {
                    w.WriteNumber("line", line);
                }

                w.WriteString("message", problem.Message);
                if (problem.Source is { } source)
                {
                    w.WriteString("source", source);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteNumber("problems_omitted", report.ProblemsOmitted);
            if (report.Note is { } note)
            {
                w.WriteString("note", note);
            }
        });
    }

    private async Task<CallToolResult> ListTabsAsync(IReadOnlyDictionary<string, JsonElement> args, CancellationToken cancellationToken)
    {
        Allow(args);
        IReadOnlyList<DisplayTab> tabs;
        bool running = true;
        try
        {
            tabs = await _display.ListTabsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (FolioNotRunningException)
        {
            tabs = [];
            running = false;
        }

        return Success(w =>
        {
            w.WriteBoolean("folio_running", running);
            w.WriteStartArray("tabs");
            foreach (DisplayTab tab in tabs)
            {
                WriteTabObject(w, tab);
            }

            w.WriteEndArray();
        });
    }

    private async Task<CallToolResult> CloseAsync(IReadOnlyDictionary<string, JsonElement> args, CancellationToken cancellationToken)
    {
        Allow(args, PathProperty);
        string path = RequirePath(args);
        await _display.CloseAsync(path, cancellationToken).ConfigureAwait(false);
        return Success(w => w.WriteString("closed", path));
    }

    private async Task<CallToolResult> RevealAsync(IReadOnlyDictionary<string, JsonElement> args, CancellationToken cancellationToken)
    {
        Allow(args, PathProperty, LineProperty);
        string path = RequirePath(args);
        int line = OptionalInt(args, LineProperty, 1, DisplayProtocol.MaxLine) ?? throw new ArgumentError("line is required.");
        DisplayTab tab = await _display.RevealAsync(path, line, cancellationToken).ConfigureAwait(false);
        return Success(w =>
        {
            WriteTab(w, "tab", tab);
            w.WriteNumber("line", line);
        });
    }

    private async Task<CallToolResult> ScreenshotAsync(IReadOnlyDictionary<string, JsonElement> args, string? clientName, CancellationToken cancellationToken)
    {
        Allow(args, PathProperty, WindowProperty, ViewProperty);
        string? path = args.TryGetValue(PathProperty, out JsonElement p) && p.ValueKind != JsonValueKind.Null ? RequirePath(args) : null;
        int? window = OptionalInt(args, WindowProperty, 1, DisplayProtocol.MaxWindowNumber);
        if (path is not null && window is not null)
        {
            throw new ArgumentError("Give path or window, not both.");
        }

        DisplayViewMode? view = OptionalView(args);
        string client = CleanClient(clientName);
        DisplayScreenshot shot = await _display.ScreenshotAsync(new DisplayScreenshotCommand(path, window, view, _session, client), cancellationToken)
            .ConfigureAwait(false);
        JsonElement json = Build(w =>
        {
            w.WriteStartObject();
            WriteTab(w, "tab", shot.Tab);
            w.WriteString("mime_type", "image/png");
            w.WriteNumber("width", shot.Width);
            w.WriteNumber("height", shot.Height);
            w.WriteBoolean("scaled", shot.Width != shot.CapturedWidth || shot.Height != shot.CapturedHeight);
            w.WriteNumber("captured_width", shot.CapturedWidth);
            w.WriteNumber("captured_height", shot.CapturedHeight);
            w.WriteEndObject();
        });
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = json.GetRawText() }, ImageContentBlock.FromBytes(shot.Png, "image/png")],
            StructuredContent = json,
        };
    }

    /// <summary>The client's name as sent on the pipe: at most <see cref="DisplayProtocol.MaxClientLength"/> characters (Folio cleans
    /// it again for display).</summary>
    private static string CleanClient(string? clientName)
    {
        string name = string.IsNullOrWhiteSpace(clientName) ? string.Empty : clientName.Trim();
        return name.Length <= DisplayProtocol.MaxClientLength ? name : name[..DisplayProtocol.MaxClientLength];
    }

    // ---- Arguments ---------------------------------------------------------------------------------------------------

    private static void Allow(IReadOnlyDictionary<string, JsonElement> args, params string[] allowed)
    {
        foreach (string key in args.Keys)
        {
            if (!allowed.Contains(key, StringComparer.Ordinal))
            {
                throw new ArgumentError(allowed.Length == 0
                    ? $"Unknown argument '{Shorten(key)}'; this tool takes no arguments."
                    : $"Unknown argument '{Shorten(key)}'. Allowed: {string.Join(", ", allowed)}.");
            }
        }
    }

    private static string RequirePath(IReadOnlyDictionary<string, JsonElement> args)
    {
        if (!args.TryGetValue(PathProperty, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            throw new ArgumentError("path is required.");
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new ArgumentError("path must be a string.");
        }

        return DisplayPaths.TryNormalize(value.GetString(), out string? full, out string? error) ? full! : throw new ArgumentError(error!);
    }

    private static int? OptionalInt(IReadOnlyDictionary<string, JsonElement> args, string name, int min, int max)
    {
        if (!args.TryGetValue(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long number))
        {
            throw new ArgumentError($"{name} must be a whole number from {min} to {max}.");
        }

        return number >= min && number <= max
            ? (int)number
            : throw new ArgumentError($"{name} must be a whole number from {min} to {max}, but was {number.ToString(CultureInfo.InvariantCulture)}.");
    }

    private static DisplayViewMode? OptionalView(IReadOnlyDictionary<string, JsonElement> args)
    {
        if (!args.TryGetValue(ViewProperty, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String && DisplayWire.ViewModeFromWire(value.GetString()) is { } mode
            ? mode
            : throw new ArgumentError("view must be one of raw, rendered, split.");
    }

    private static string Shorten(string text) => text.Length <= 64 ? text : text[..64] + "…";

    // ---- Results -----------------------------------------------------------------------------------------------------

    private static void WriteTab(Utf8JsonWriter w, string property, DisplayTab tab)
    {
        w.WritePropertyName(property);
        WriteTabObject(w, tab);
    }

    private static void WriteTabObject(Utf8JsonWriter w, DisplayTab tab)
    {
        w.WriteStartObject();
        if (tab.Path is { } path)
        {
            w.WriteString("path", path);
        }
        else
        {
            w.WriteNull("path");
        }

        w.WriteString("title", tab.Title);
        w.WriteString("window_id", tab.WindowId);
        w.WriteNumber("window", tab.WindowNumber);
        w.WriteBoolean("selected", tab.IsActive);
        w.WriteString("view", DisplayWire.ToWire(tab.ViewMode));
        w.WriteStartArray("views");
        foreach (DisplayViewMode mode in tab.AvailableViewModes)
        {
            w.WriteStringValue(DisplayWire.ToWire(mode));
        }

        w.WriteEndArray();
        w.WriteString("format", tab.Format);
        w.WriteBoolean("unsaved_changes", tab.HasUnsavedChanges);
        w.WriteBoolean("read_only", tab.IsReadOnly);
        w.WriteBoolean("updates_on_hold", tab.UpdatesOnHold);
        w.WriteEndObject();
    }

    private static CallToolResult Success(Action<Utf8JsonWriter> write, JsonWriterOptions? options = null)
    {
        JsonElement json = Build(w =>
        {
            w.WriteStartObject();
            write(w);
            w.WriteEndObject();
        }, options);
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = json.GetRawText() }],
            StructuredContent = json,
        };
    }

    /// <summary>A failed call as a result the model can read (ADR 0712).</summary>
    public static CallToolResult Error(string code, string message)
    {
        JsonElement json = Build(w =>
        {
            w.WriteStartObject();
            w.WriteStartObject("error");
            w.WriteString("code", code);
            w.WriteString("message", message);
            w.WriteEndObject();
            w.WriteEndObject();
        });
        return new CallToolResult
        {
            IsError = true,
            Content = [new TextContentBlock { Text = code + ": " + message }],
            StructuredContent = json,
        };
    }

    private static JsonElement Build(Action<Utf8JsonWriter> write, JsonWriterOptions? options = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, options ?? WriterOptions))
        {
            write(writer);
        }

        using JsonDocument document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    private static CallToolResult FromFailure(Exception e) => e switch
    {
        FolioNotRunningException => Error(ErrorCodes.FolioNotRunning, e.Message),
        DisplayUnavailableException => Error(ErrorCodes.FolioTooOld, e.Message),
        IpcRemoteErrorException remote => Error(MapRemote(remote.Code), remote.RemoteMessage ?? remote.Message),
        InstanceUnavailableException => Error(ErrorCodes.FolioUnavailable, e.Message),
        UnauthorizedAccessException => Error(
            ErrorCodes.FolioUnavailable, "Folio's pipe does not belong to the current user alone, so it was not used. " + e.Message),
        TimeoutException or OperationCanceledException => Error(ErrorCodes.Timeout, "Folio did not answer in time."),
        IpcException or IOException => Error(ErrorCodes.FolioUnavailable, "The connection to Folio failed: " + e.Message),
        System.ComponentModel.Win32Exception => Error(ErrorCodes.FolioUnavailable, "Folio could not be started: " + e.Message),
        _ => Error(ErrorCodes.Failed, e.Message),
    };

    private static string MapRemote(string code) => code switch
    {
        DisplayProtocol.ErrorCodes.NotOpen => ErrorCodes.NotOpen,
        DisplayProtocol.ErrorCodes.UnsavedChanges => ErrorCodes.UnsavedChanges,
        DisplayProtocol.ErrorCodes.Unsupported => ErrorCodes.Unsupported,
        DisplayProtocol.ErrorCodes.NotFound => ErrorCodes.NotFound,
        DisplayProtocol.ErrorCodes.NotVisible => ErrorCodes.NotVisible,
        DisplayProtocol.ErrorCodes.Refused => ErrorCodes.Refused,
        IpcProtocol.ErrorCodes.InvalidRequest => ErrorCodes.InvalidArgument,
        IpcProtocol.ErrorCodes.Timeout => ErrorCodes.Timeout,
        IpcProtocol.ErrorCodes.ShuttingDown => ErrorCodes.FolioUnavailable,
        IpcProtocol.ErrorCodes.UnknownType => ErrorCodes.FolioTooOld,
        _ => ErrorCodes.Failed,
    };

    /// <summary>A bad argument; becomes <see cref="ErrorCodes.InvalidArgument"/>.</summary>
    private sealed class ArgumentError(string message) : Exception(message);

    private static Tool Define(string name, string title, string description, string schema, bool readOnly, bool idempotent) => new()
    {
        Name = name,
        Title = title,
        Description = description,
        InputSchema = JsonElement.Parse(schema),
        Annotations = new ToolAnnotations
        {
            Title = title,
            ReadOnlyHint = readOnly,
            DestructiveHint = false,
            IdempotentHint = idempotent,
            OpenWorldHint = false,
        },
    };
}
