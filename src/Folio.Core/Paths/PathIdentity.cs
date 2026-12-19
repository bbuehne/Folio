namespace Folio.Core.Paths;

/// <summary>Whether two paths that differ only in letter case name the same file or folder.</summary>
public enum PathCase
{
    /// <summary>Letter case does not matter (Windows; macOS on its default, case-insensitive APFS).</summary>
    Insensitive,

    /// <summary>Letter case matters (Linux; case-sensitive macOS volumes).</summary>
    Sensitive,
}

/// <summary>
/// The one place that knows how paths are compared (ADR 0842, ADR 0847; Beads folio-ltg.4 moves Core's other path comparisons
/// here). Paths are compared as text, with the platform's case rule: case-insensitive on Windows and macOS, case-sensitive on
/// Linux and every other platform. Compare paths that were normalized the same way (for example by
/// <see cref="ProjectIdentity.Normalize(string)"/>): this type does not touch the disk and does not resolve <c>..</c>, separators or links.
/// <para>Case-insensitive comparison is ordinal ignore-case (simple upper-case mapping), which matches NTFS and APFS for the
/// letters people use; it does not apply Unicode normalization (APFS keeps names as written, NFC and NFD forms differ).</para>
/// <para>A case-sensitive macOS volume is compared with the platform's (insensitive) rule here; telling volumes apart needs a
/// per-volume query, which is part of the macOS port (folio-ltg.4).</para>
/// </summary>
public static class PathIdentity
{
    /// <summary>The case rule of the platform Folio runs on.</summary>
    public static PathCase PlatformCase { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsIOS()
            ? PathCase.Insensitive
            : PathCase.Sensitive;

    /// <summary>The string comparison of the platform's rule.</summary>
    public static StringComparison Comparison => ComparisonFor(PlatformCase);

    /// <summary>The string comparer of the platform's rule (for dictionaries and sets keyed by path).</summary>
    public static StringComparer Comparer => ComparerFor(PlatformCase);

    /// <summary>The string comparison of <paramref name="rule"/>.</summary>
    public static StringComparison ComparisonFor(PathCase rule) => rule switch
    {
        PathCase.Insensitive => StringComparison.OrdinalIgnoreCase,
        PathCase.Sensitive => StringComparison.Ordinal,
        _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null),
    };

    /// <summary>The string comparer of <paramref name="rule"/>.</summary>
    public static StringComparer ComparerFor(PathCase rule) => rule switch
    {
        PathCase.Insensitive => StringComparer.OrdinalIgnoreCase,
        PathCase.Sensitive => StringComparer.Ordinal,
        _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null),
    };

    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> are the same path text by the platform's rule (both null
    /// is true; one null is false).</summary>
    public static bool Equals(string? a, string? b) => string.Equals(a, b, Comparison);

    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> are the same path text by <paramref name="rule"/>.</summary>
    public static bool Equals(string? a, string? b, PathCase rule) => string.Equals(a, b, ComparisonFor(rule));

    /// <summary>
    /// The text to hash or key on when a path must become an identifier (a history key, a pipe name, a host name) by the
    /// platform's rule: two paths give the same key exactly when they are the same path text (<see cref="Equals(string?, string?)"/>).
    /// </summary>
    public static string CaseKey(string path) => CaseKey(path, PlatformCase);

    /// <summary>
    /// <see cref="CaseKey(string)"/> by <paramref name="rule"/>: the path in invariant upper case when case does not matter (the
    /// simple case mapping that <see cref="StringComparison.OrdinalIgnoreCase"/> compares with), the path as given when it does.
    /// Keys Folio has already stored on Windows were made this way, so they stay the same.
    /// </summary>
    public static string CaseKey(string path, PathCase rule)
    {
        ArgumentNullException.ThrowIfNull(path);
        return rule switch
        {
            PathCase.Insensitive => path.ToUpperInvariant(),
            PathCase.Sensitive => path,
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null),
        };
    }
}
