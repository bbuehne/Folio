namespace Folio.Core.Updates;

/// <summary>
/// When Folio shows "What's new" by itself (ADR 0822): once, on the first start of a version newer than the one that ran
/// last, and only when there are notes to show. A fresh install (no earlier run), the same version again, a downgrade, a
/// version that cannot be compared and a build without bundled notes (dev, test) show nothing.
/// </summary>
public static class WhatsNewPolicy
{
    /// <summary>True when the "What's new" notice should appear at this start.</summary>
    /// <param name="lastRunVersion">The version recorded at the previous start, or null when there was none.</param>
    /// <param name="runningVersion">This process's version (build metadata is ignored).</param>
    /// <param name="notesAvailable">The release notes of the running version exist.</param>
    public static bool ShouldShow(string? lastRunVersion, string runningVersion, bool notesAvailable)
    {
        if (!notesAvailable
            || !SemanticVersion.TryParse(lastRunVersion, out SemanticVersion? last)
            || !SemanticVersion.TryParse(runningVersion, out SemanticVersion? running))
        {
            return false;
        }

        return running! > last!;
    }
}
