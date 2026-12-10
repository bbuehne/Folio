using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// How the integration tests stand in for an agent's atomic save: write a temp file, then rename it over the target.
/// </summary>
/// <remarks>
/// On Windows a rename that replaces a file fails with "access denied" while any process has the target open, even with
/// <c>FileShare.Delete</c> (checked on Windows 11 build 26200 with .NET <c>File.Move</c>, Node <c>fs.renameSync</c> and
/// Python <c>os.replace</c>). Folio's monitor reads the file after each change, so a rename can land in that read and fail,
/// as it did once on CI (run 48596821595). Robust writers retry such a rename (Node's graceful-fs does); these tests do the
/// same, so they test what the monitor reports rather than the timing of the collision, and they log every blocked attempt.
/// The collision itself is a product issue tracked in folio-53e.
/// </remarks>
internal static class AgentWrites
{
    private static readonly TimeSpan RetryFor = TimeSpan.FromSeconds(5);

    /// <summary>Renames <paramref name="source"/> over <paramref name="target"/>, retrying while the target is in use.</summary>
    public static void ReplaceByRename(string source, string target)
    {
        var started = DateTime.UtcNow;
        int blocked = 0;
        while (true)
        {
            try
            {
                File.Move(source, target, overwrite: true);
                if (blocked > 0)
                {
                    TestContext.Current.SendDiagnosticMessage(
                        $"Rename over {Path.GetFileName(target)} was blocked {blocked} time(s) by an open handle before it succeeded.");
                }

                return;
            }
            catch (UnauthorizedAccessException) when (DateTime.UtcNow - started < RetryFor)
            {
                blocked++;
                Thread.Sleep(5);
            }
        }
    }
}
