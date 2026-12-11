namespace Folio.Core.Integration;

/// <summary>When a running Folio may write its integration to the registry (ADR 0724).</summary>
public static class ShellIntegrationPolicy
{
    /// <summary>
    /// True only for an installed copy (Setup or portable layout) started without <c>--data-dir</c>/<c>FOLIO_DATA_DIR</c>
    /// and without <c>--automation</c>. Dev builds, every test run and Folio.Snap never touch the registry, whatever the
    /// settings say; their association toggles are stored only.
    /// </summary>
    public static bool FollowsSettings(string? installRoot, bool dataDirectoryOverridden, bool automationMode) =>
        installRoot is not null && !dataDirectoryOverridden && !automationMode;
}
