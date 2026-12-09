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
        string? dataDir)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(targets);
        WorkingDirectory = workingDirectory;
        Targets = targets;
        NewWindow = newWindow;
        Wait = wait;
        DataDir = dataDir;
    }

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
