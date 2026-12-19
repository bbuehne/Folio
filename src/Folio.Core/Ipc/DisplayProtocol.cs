namespace Folio.Core.Ipc;

/// <summary>
/// The display commands (ADR 0711), an additive extension of pipe protocol v1 (ADR 0041) used by <c>folio mcp</c>
/// (ADR 0710). They are new <c>type</c> values, accepted when the primary was given a <see cref="DisplayEndpoint"/> (the
/// real app always is) and then announced as the <see cref="Capability"/> in <c>welcome</c>. A primary without it, or an
/// older build, answers them with <c>error unknownType</c>, which the client reports as "this Folio is too old".
/// <para>Each connection carries exactly one command after <c>hello</c>/<c>welcome</c>, like <c>open</c>: the server
/// answers with the command's result type or with <c>error</c>. Display commands show and report; none of them edits,
/// saves, or discards a document (SPEC 5.3).</para>
/// </summary>
public static class DisplayProtocol
{
    /// <summary>Capability announced in <c>welcome</c> when the display commands are accepted.</summary>
    public const string Capability = "display";

    /// <summary>Longest accepted path (the Windows extended-length limit).</summary>
    public const int MaxPathLength = 32_767;

    /// <summary>Largest <c>timeoutMs</c> of <c>displayOpen</c> and <c>displayRenderReport</c>: 2 minutes.</summary>
    public const int MaxTimeoutMs = 120_000;

    /// <summary>Largest 1-based line number accepted for <c>line</c>.</summary>
    public const int MaxLine = 100_000_000;

    /// <summary>Most problems a render report carries; the rest are counted in <c>problemsOmitted</c>.</summary>
    public const int MaxProblems = 200;

    /// <summary>Longest message or source excerpt of one problem, in UTF-16 code units; longer text is cut.</summary>
    public const int MaxProblemText = 2_000;

    /// <summary>How long the server lets the shell run a command other than the render waits.</summary>
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Request and result type names.</summary>
    public static class MessageTypes
    {
        /// <summary><c>{path, line?, viewMode?, timeoutMs}</c> -> <see cref="Opened"/>. Opens the file in the most recent window (or
        /// selects its tab if it is open anywhere) without taking the foreground (ADR 0714), sets the view mode if given, reveals the
        /// line if given, then waits up to <c>timeoutMs</c> for render-complete.</summary>
        public const string Open = "displayOpen";

        /// <summary><c>{tab, rendered, renderWait}</c>.</summary>
        public const string Opened = "displayOpened";

        /// <summary><c>{}</c> -> <see cref="Tabs"/>.</summary>
        public const string ListTabs = "displayListTabs";

        /// <summary><c>{tabs}</c>, in window order then tab order.</summary>
        public const string Tabs = "displayTabs";

        /// <summary><c>{path, timeoutMs}</c> -> <see cref="Report"/>. Waits up to <c>timeoutMs</c> for render-complete of the open
        /// tab of that file, then asks its page for the render report (bridge <c>render.report</c>, ADR 0713).</summary>
        public const string RenderReport = "displayRenderReport";

        /// <summary><c>{tab, rendered, renderWait, report}</c>.</summary>
        public const string Report = "displayReport";

        /// <summary><c>{path}</c> -> <see cref="Closed"/>. Closes the tab of that file. A tab with unsaved changes is never closed:
        /// <c>error unsavedChanges</c>.</summary>
        public const string Close = "displayClose";

        /// <summary><c>{path}</c>: the path that was closed.</summary>
        public const string Closed = "displayClosed";

        /// <summary><c>{path, line}</c> -> <see cref="Revealed"/>. Selects the file's tab and moves the caret to the line, scrolled
        /// into view.</summary>
        public const string Reveal = "displayReveal";

        /// <summary><c>{tab}</c>.</summary>
        public const string Revealed = "displayRevealed";

        /// <summary><c>{path? | window?, viewMode?, session, client}</c> -> <see cref="ScreenshotTaken"/> (ADR 0715 amendment, folio-2wu).
        /// Captures the visible page of the file's tab, or of the selected tab of window number <c>window</c>, or of the most recently
        /// active window's selected tab. The first request of a <c>session</c> asks the person (<see cref="ScreenshotConsent"/>) and
        /// waits for the answer; nothing is captured until they allow it. Never restores, resizes, focuses or activates a window.</summary>
        public const string Screenshot = "displayScreenshot";

        /// <summary><c>{tab, png, width, height, capturedWidth, capturedHeight}</c>; <c>png</c> is base64.</summary>
        public const string ScreenshotTaken = "displayScreenshotTaken";

        internal static bool IsRequest(string type) =>
            type is Open or ListTabs or RenderReport or Close or Reveal or Screenshot;

        internal static bool IsKnown(string type) =>
            IsRequest(type) || type is Opened or Tabs or Report or Closed or Revealed or ScreenshotTaken;
    }

    /// <summary>Error codes the display commands add to <see cref="IpcProtocol.ErrorCodes"/> (ADR 0711). A client that does
    /// not know a code treats it like <c>rejected</c>.</summary>
    public static class ErrorCodes
    {
        /// <summary>The file is not open in any tab.</summary>
        public const string NotOpen = "notOpen";

        /// <summary>The tab has unsaved changes, so it was not closed.</summary>
        public const string UnsavedChanges = "unsavedChanges";

        /// <summary>Folio does not open this kind of file (unknown extension, binary, too large) or the view mode is not available.</summary>
        public const string Unsupported = "unsupported";

        /// <summary>The file does not exist or cannot be read.</summary>
        public const string NotFound = "notFound";

        /// <summary>The tab cannot be captured as it is: its window is minimized or hidden, or it is not the selected tab of its
        /// window, or the view asked for is not the one shown. Folio changes nothing to make it visible.</summary>
        public const string NotVisible = "notVisible";

        /// <summary>The person denied screenshots for this session, did not answer in time, or too many requests wait.</summary>
        public const string Refused = "refused";
    }

    /// <summary>Highest window number accepted for <c>window</c> of <c>displayScreenshot</c>.</summary>
    public const int MaxWindowNumber = 1_000;

    /// <summary>Longest client name accepted in <c>displayScreenshot</c> (it is display text; longer is refused).</summary>
    public const int MaxClientLength = 512;
}
