using System.Diagnostics;
using Folio.Core.IO;

namespace Folio.Core.Latex;

/// <summary>
/// Ties a program Folio started, and what that program starts, to Folio's own life on macOS, which has nothing like a Windows job.
/// The program runs under a small shell script, the guard. The guard's standard input is a pipe that only Folio holds, and nothing is
/// ever written to it. However Folio ends, macOS closes the pipe; the guard then ends the program's whole process group (ADR 0889).
/// </summary>
internal static class MacProcessGuard
{
    /// <summary>How long a guard that was asked to stop may take before the runner ends the tree itself.</summary>
    public static readonly TimeSpan StopTime = TimeSpan.FromSeconds(2);

    // Not /bin/sh: the shell behind it can be changed, and the others that come with macOS cannot do this without a terminal.
    private const string Shell = "/bin/bash";

    // The program and its arguments arrive as "$@", never as part of the script.
    // "set -m" gives each background job a process group of its own, with the job's process id as the group's number.
    // The last kill of the program's group is for what it left behind, as the Windows job does it.
    // The shell itself is silent (its error output goes nowhere): what it says about its jobs would be read as the program's
    // output. The program gets the real error output, kept as 4.
    // The text has the line ends of this source file; the shell takes only "\n".
    private static readonly string Script = """
        exec 3<&0
        set -m
        exec 4>&2 2>/dev/null
        "$@" </dev/null 2>&4 3<&- 4>&- &
        program=$!
        exec 4>&-
        { cat <&3; kill -KILL -- "-$program"; } >/dev/null 2>&1 &
        watch=$!
        exec 3<&-
        wait "$program" 2>/dev/null
        code=$?
        kill -KILL -- "-$program" "-$watch" 2>/dev/null
        exit "$code"
        """.ReplaceLineEndings("\n");

    /// <summary>
    /// True when <paramref name="fileName"/> is to run under the guard: on macOS, for a file that can be executed. Any other file
    /// is left to <see cref="Process.Start()"/>, which reports why it cannot start it; the guard could only end with a code.
    /// </summary>
    public static bool Covers(string fileName)
    {
        if (!MacFileSystem.IsSupported || OperatingSystem.IsWindows() || !Path.IsPathRooted(fileName) || !File.Exists(fileName))
        {
            return false;
        }

        try
        {
            const UnixFileMode execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            return (File.GetUnixFileMode(fileName) & execute) != 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>What to start in place of <paramref name="fileName"/>. The program's own arguments are added after these.</summary>
    public static ProcessStartInfo StartInfo(string fileName) =>
        // -p: the shell reads no start-up file and takes no functions or options from the environment.
        new(Shell, ["-p", "-c", Script, "folio-guard", fileName]);
}
