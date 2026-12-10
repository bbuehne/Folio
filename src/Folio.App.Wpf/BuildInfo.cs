using System.Reflection;

namespace Folio.App.Wpf;

/// <summary>
/// The build id shared by Folio.exe and the bundled editor page (ARCHITECTURE 6.3; ADR 0133). MSBuild computes it once
/// per build (<c>build\FolioBuildId.targets</c>: version + commit) and stamps it into this assembly as
/// <c>AssemblyMetadata("FolioBuildId")</c> and into the Vite bundle as <c>__FOLIO_BUILD_ID__</c>, so the page's
/// <c>bridge.hello</c> carries the same string the host answers with; a mismatch means a stale <c>web\</c> folder.
/// </summary>
internal static class BuildInfo
{
    /// <summary>The stamped id, or <c>dev</c> when the assembly was built without the target (never expected).</summary>
    public static string Id { get; } =
        typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "FolioBuildId" && !string.IsNullOrWhiteSpace(a.Value))?.Value
        ?? "dev";
}
