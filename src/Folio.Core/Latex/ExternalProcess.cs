using System.Diagnostics;

namespace Folio.Core.Latex;

/// <summary>What to start.</summary>
/// <param name="FileName">Full path of the executable.</param>
/// <param name="Arguments">Arguments, each passed as one argument (no shell, no quoting by the caller).</param>
/// <param name="WorkingDirectory">The working directory.</param>
/// <param name="Environment">Variables to set (or override) in the child's environment.</param>
public sealed record ExternalProcessStart(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string> Environment);

/// <summary>How a process ended.</summary>
/// <param name="ExitCode">The exit code; meaningless when <paramref name="Killed"/>.</param>
/// <param name="Killed">True when the runner killed it because the token was cancelled.</param>
public sealed record ExternalProcessExit(int ExitCode, bool Killed);

/// <summary>Runs an external program and streams its output lines (a seam: tests use a fake process).</summary>
public interface IExternalProcessRunner
{
    /// <summary>
    /// Starts the program, calls <paramref name="onOutputLine"/> for each line of standard output and standard error (in the
    /// order each stream produces them; the bool is true for standard error) and completes when it has exited and both
    /// streams are drained. When <paramref name="cancellationToken"/> is cancelled the runner kills the process tree it
    /// started and completes with <see cref="ExternalProcessExit.Killed"/> set; it never throws for cancellation.
    /// </summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The program could not be started.</exception>
    Task<ExternalProcessExit> RunAsync(ExternalProcessStart start, Action<string, bool> onOutputLine, CancellationToken cancellationToken);
}

/// <summary>
/// The real runner: <see cref="Process"/> with redirected output, no window. On Windows and macOS the program also ends when Folio
/// is ended by force (ADR 0889). On macOS a shell script watches over it; the program and its arguments are never part of that script.
/// </summary>
public sealed class ExternalProcessRunner : IExternalProcessRunner
{
    /// <summary>The shared instance.</summary>
    public static ExternalProcessRunner Instance { get; } = new();

    /// <inheritdoc/>
    public async Task<ExternalProcessExit> RunAsync(ExternalProcessStart start, Action<string, bool> onOutputLine, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(onOutputLine);
        bool guarded = MacProcessGuard.Covers(start.FileName);
        ProcessStartInfo info = guarded ? MacProcessGuard.StartInfo(start.FileName) : new ProcessStartInfo(start.FileName);
        info.WorkingDirectory = start.WorkingDirectory;
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardInput = true;
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        info.StandardOutputEncoding = System.Text.Encoding.UTF8;
        info.StandardErrorEncoding = System.Text.Encoding.UTF8;
        foreach (string argument in start.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (KeyValuePair<string, string> variable in start.Environment)
        {
            info.Environment[variable.Key] = variable.Value;
        }

        using var process = new Process { StartInfo = info };
        process.Start();
        // However Folio ends, the program ends with it. Its first instructions run before the job has it; TeX starts nothing that early.
        using IDisposable? job = OperatingSystem.IsWindows() ? ProcessLifetimeJob.TryAttach(process) : null;
        // Nothing is ever typed into TeX: a closed stdin makes an interactive prompt end instead of waiting forever.
        // The macOS guard gives the program an empty one, and takes the end of its own as the sign to end the program.
        using StreamWriter input = process.StandardInput;
        if (!guarded)
        {
            input.Close();
        }

        Task stdout = PumpAsync(process.StandardOutput, line => onOutputLine(line, false));
        Task stderr = PumpAsync(process.StandardError, line => onOutputLine(line, true));
        bool killed = false;
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            killed = true;
            if (guarded)
            {
                input.Close();
                using var limit = new CancellationTokenSource(MacProcessGuard.StopTime);
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            try
            {
                // Only the tree this runner started.
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }

            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // First what the program left running: it can hold the output open, and the lines would never end. The macOS guard has done it.
        job?.Dispose();
        await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        return new ExternalProcessExit(killed ? -1 : process.ExitCode, killed);
    }

    private static async Task PumpAsync(StreamReader reader, Action<string> onLine)
    {
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            onLine(line);
        }
    }
}
