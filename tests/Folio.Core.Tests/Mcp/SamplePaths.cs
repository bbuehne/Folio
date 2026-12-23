namespace Folio.Core.Tests.Mcp;

/// <summary>The document the display and tool tests name, as an absolute path of the system they run on.</summary>
internal static class SamplePaths
{
    private static readonly (string Windows, string Unix)[] InJson =
    [
        ("\"C:\\\\docs\\\\notes.md\"", "\"/docs/notes.md\""),
        ("\"C:\\\\docs\\\\missing.md\"", "\"/docs/missing.md\""),
        ("\"C:\\\\docs\"", "\"/docs\""),
        ("\"C:\\\\a.md\"", "\"/a.md\""),
        ("\"C:/docs/", "\"/docs/"),
    ];

    public static string Folder { get; } = OperatingSystem.IsWindows() ? @"C:\docs" : "/docs";

    public static string Notes { get; } = Path.Combine(Folder, "notes.md");

    /// <summary>
    /// JSON written with the Windows paths of the sample documents, with this system's paths in their place. Every other path stays as
    /// written: those rows are about paths that are refused.
    /// </summary>
    public static string Arguments(string json) =>
        OperatingSystem.IsWindows() ? json : InJson.Aggregate(json, (text, path) => text.Replace(path.Windows, path.Unix, StringComparison.Ordinal));
}
