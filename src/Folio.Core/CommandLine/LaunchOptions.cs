namespace Folio.Core.CommandLine;

/// <summary>
/// A successfully parsed Folio command line (<see cref="CommandLineParser"/>).
/// </summary>
public sealed class LaunchOptions
{
    public LaunchOptions(
        string workingDirectory,
        IReadOnlyList<OpenTarget> targets,
        bool newWindow,
        bool wait,
        string? dataDir,
        bool automation = false,
        bool backgroundPrimary = false,
        bool mcp = false,
        bool sessionBridge = false)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(targets);
        WorkingDirectory = workingDirectory;
        Targets = targets;
        NewWindow = newWindow;
        Wait = wait;
        DataDir = dataDir;
        Automation = automation;
        BackgroundPrimary = backgroundPrimary;
        Mcp = mcp;
        SessionBridge = sessionBridge;
    }

    /// <summary><c>folio bridge</c> (ADR 0840): relay one Claude session's JSON lines between standard input/output and the
    /// primary's <c>inbox</c> capability instead of running the app. Only <c>--data-dir</c> and <c>--no-start</c> may follow; there are
    /// no targets. The process starts a quiet background primary when none runs (unless <see cref="NoStart"/>) and is never the
    /// primary itself.</summary>
    public bool SessionBridge { get; }

    /// <summary><c>--no-start</c> (only with <see cref="SessionBridge"/>; ADR 0840 amendment, folio-ltg.7): connect to a running
    /// Folio only. When none runs, the bridge reports <c>folioUnavailable</c> and exits 3 instead of starting one.</summary>
    public bool NoStart { get; init; }

    /// <summary><c>folio --ask-open</c> (ADR 0881): pass one connector request from standard input to the running Folio and write its
    /// answer. Only <c>--data-dir</c> may follow; there are no targets. Never starts Folio and is never the primary itself.</summary>
    public bool AskOpen { get; init; }

    /// <summary><c>folio mcp</c> (ADR 0710): run the stdio MCP server instead of the app. Only <c>--data-dir</c> may follow;
    /// there are no targets. The process forwards tool calls to the primary (starting one in the background for <c>open</c>)
    /// and is never the primary itself.</summary>
    public bool Mcp { get; }

    /// <summary><c>--background-primary</c> (hidden, ADR 0150): started by a <c>--wait</c> launch that found no running
    /// Folio. Becomes the primary without opening a window of its own (the waiting launch forwards its files next), or
    /// exits 0 at once when another primary already runs. Never combined with paths, <c>--wait</c> or
    /// <c>--new-window</c>.</summary>
    public bool BackgroundPrimary { get; }

    /// <summary><c>--quiet-start</c> (hidden, only with <see cref="BackgroundPrimary"/>; ADR 0714 amendment, folio-cat): the
    /// background primary was started by <c>folio mcp</c> for a display command, not by a person. Every window it shows,
    /// the restored session's included, is shown without activation and nothing activates a window until the person
    /// activates Folio (clicks a window, or launches Folio). A <c>--wait</c> launch's background primary does not set it:
    /// that launch is the person's own action and brings its window forward as before.</summary>
    public bool QuietStart { get; init; }

    /// <summary><c>--automation</c> (hidden): the primary accepts the Folio.Snap automation commands on its pipe
    /// (ADR 0110). Only allowed with an overridden data directory; see <see cref="AutomationLaunchPolicy"/>.</summary>
    public bool Automation { get; }

    /// <summary>The launching process's working directory (fully qualified). Sent to the primary,
    /// whose own working directory is unrelated.</summary>
    public string WorkingDirectory { get; }

    /// <summary>Files and folders to open, in command-line order, with fully qualified paths.</summary>
    public IReadOnlyList<OpenTarget> Targets { get; }

    /// <summary><c>--new-window</c>: open the targets in a new window instead of the most recent one.</summary>
    public bool NewWindow { get; }

    /// <summary><c>--wait</c>: block until the primary reports the opened documents were closed.</summary>
    public bool Wait { get; }

    /// <summary><c>--data-dir</c>, fully qualified, or null. Pass it to <c>AppPaths.FromEnvironment</c>.</summary>
    public string? DataDir { get; }
}
