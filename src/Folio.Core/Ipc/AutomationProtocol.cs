namespace Folio.Core.Ipc;

/// <summary>
/// The Folio.Snap automation commands (ADR 0110), an extension of pipe protocol v1 (ADR 0041). They are new
/// <c>type</c> values, accepted only when the primary was started with <c>--automation</c> (and therefore an
/// overridden data directory) and then announced as the <see cref="Capability"/> in <c>welcome</c>. A primary
/// without automation, or an older build, answers them with <c>error unknownType</c>.
/// <para>Each connection carries exactly one command after <c>hello</c>/<c>welcome</c>, like <c>open</c>: the
/// server answers with the command's result type or with <c>error</c> (codes from <see cref="IpcProtocol.ErrorCodes"/>:
/// <c>invalidRequest</c>, <c>rejected</c>, <c>timeout</c>, <c>shuttingDown</c>, ...).</para>
/// </summary>
public static class AutomationProtocol
{
    /// <summary>Capability announced in <c>welcome</c> when the automation commands are accepted.</summary>
    public const string Capability = "automation";

    /// <summary>Most paths in one <c>automationOpenWindow</c>.</summary>
    public const int MaxPaths = 16;

    /// <summary>Longest accepted path (the Windows extended-length limit).</summary>
    public const int MaxPathLength = 32_767;

    /// <summary>Window size limits in device-independent pixels (1/96 inch).</summary>
    public const int MinWindowWidth = 320;

    public const int MaxWindowWidth = 7680;

    public const int MinWindowHeight = 240;

    public const int MaxWindowHeight = 4320;

    /// <summary>Largest <c>timeoutMs</c> for <c>automationWaitRendered</c>: 10 minutes.</summary>
    public const int MaxWaitTimeoutMs = 600_000;

    /// <summary>Longest accepted command id or AutomationId (<c>automationRunCommand</c>, <c>automationCaptureOwned</c>).</summary>
    public const int MaxIdLength = 128;

    /// <summary>Longest accepted accessible name (<c>automationShowToolTip</c>: a tab's title).</summary>
    public const int MaxNameLength = 512;

    /// <summary>True for a command id (<c>view.toggleOutline</c>) or an AutomationId (<c>QuickOpen</c>): an ASCII letter, then
    /// ASCII letters, digits, <c>.</c>, <c>_</c> and <c>-</c>, at most <see cref="MaxIdLength"/> characters. The server applies the
    /// same rule to <c>automationRunCommand</c> and <c>automationCaptureOwned</c>; Folio.Snap checks its manifest with it.</summary>
    public static bool IsValidIdentifier([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? value) =>
        value is { Length: > 0 and <= MaxIdLength }
        && char.IsAsciiLetter(value[0])
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    /// <summary>The server's cap for every other command. A handler that does not finish in time (for example
    /// because a modal dialog blocks the UI thread) is answered with <c>error timeout</c>.</summary>
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(120);

    /// <summary>Request and result type names.</summary>
    public static class MessageTypes
    {
        /// <summary><c>{paths: string[], viewMode?: "raw"|"rendered"|"split", width, height}</c> ->
        /// <see cref="WindowOpened"/>. Opens the files (none: an empty window) in a new window of the given size.</summary>
        public const string OpenWindow = "automationOpenWindow";

        /// <summary><c>{windowId, tabCount, activeViewMode?}</c>.</summary>
        public const string WindowOpened = "automationWindowOpened";

        /// <summary><c>{theme: "light"|"dark"}</c> -> <see cref="Done"/>. Forces the theme for the whole app.</summary>
        public const string SetTheme = "automationSetTheme";

        /// <summary><c>{windowId, timeoutMs}</c> -> <see cref="Rendered"/>. Answers once the window has rendered and
        /// every visible web surface reports render-complete for its newest render.</summary>
        public const string WaitRendered = "automationWaitRendered";

        /// <summary><c>{windowId, surfaceCount}</c>: how many web surfaces were waited on (0 = shell only).</summary>
        public const string Rendered = "automationRendered";

        /// <summary><c>{windowId}</c> -> <see cref="Captured"/>. Captures the window (visible frame, no invisible
        /// resize borders) to a PNG under the data directory.</summary>
        public const string Capture = "automationCapture";

        /// <summary><c>{path, pixelWidth, pixelHeight, stable}</c>. <c>path</c> is inside the data directory; the
        /// client moves the file. <c>stable</c> is false when consecutive frames never matched.</summary>
        public const string Captured = "automationCaptured";

        /// <summary><c>{windowId}</c> -> <see cref="Done"/>. Closes the window (closing the last one exits Folio).</summary>
        public const string CloseWindow = "automationCloseWindow";

        /// <summary><c>{timeoutMs}</c> -> <see cref="Captured"/>. Waits (up to <c>timeoutMs</c>) for a modal shell dialog,
        /// for example the session-restore notice, then captures it to a PNG under the data directory.</summary>
        public const string CaptureDialog = "automationCaptureDialog";

        /// <summary><c>{}</c> -> <see cref="Done"/>. Closes the open shell dialog as if its cancel button was pressed.</summary>
        public const string DismissDialog = "automationDismissDialog";

        /// <summary><c>{windowId, commandId}</c> -> <see cref="Done"/>. Runs the command with that id from the shell's command
        /// registry (the one the menus, the palette and <c>command.invoke</c> use) with no argument, as if it was chosen from
        /// a menu, and answers once it has run. An unknown or currently disabled command is <c>error invalidRequest</c>. The
        /// window must be the most recently used one (commands act on it). Folio.Snap's <c>command</c> step (folio-wju).</summary>
        public const string RunCommand = "automationRunCommand";

        /// <summary><c>{windowId, automationId, name?}</c> -> <see cref="Done"/>. Opens the tooltip of the first element of that
        /// window with that AutomationId (and, when given, that exact AutomationProperties.Name; the tabs all share the id
        /// <c>DocumentTab</c> and differ by name) and leaves it open below the element, as a hover would, without moving the
        /// mouse or taking the focus. Later captures of the window show it (popups are composed over the window image). An element
        /// without a tooltip is <c>error invalidRequest</c>. Folio.Snap's <c>showToolTip</c> step (folio-r16).</summary>
        public const string ShowToolTip = "automationShowToolTip";

        /// <summary><c>{windowId, automationId, timeoutMs}</c> -> <see cref="Captured"/>. Waits (up to <c>timeoutMs</c>) for a
        /// window owned by that window with that AutomationId (Quick Open: <c>QuickOpen</c>), then captures it like
        /// <see cref="Capture"/>. Folio.Snap's <c>captureWindow</c> shot option (folio-wju).</summary>
        public const string CaptureOwned = "automationCaptureOwned";

        /// <summary><c>{}</c> -> <see cref="Done"/>. Exits Folio after the reply is sent.</summary>
        public const string Quit = "automationQuit";

        /// <summary><c>{}</c>: the command was carried out.</summary>
        public const string Done = "automationDone";

        internal static bool IsRequest(string type) =>
            type is OpenWindow or SetTheme or WaitRendered or Capture or CaptureDialog or DismissDialog or RunCommand or ShowToolTip or CaptureOwned or CloseWindow or Quit;

        internal static bool IsKnown(string type) =>
            IsRequest(type) || type is WindowOpened or Rendered or Captured or Done;
    }
}
