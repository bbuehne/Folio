using System.Text;

namespace Folio.Core.Paths;

/// <summary>Which differences in the spelling of a path do not make it another file or folder: letter case, and on Apple's systems also
/// how an accented letter is written.</summary>
public enum PathCase
{
    /// <summary>Letter case does not matter (Windows).</summary>
    Insensitive,

    /// <summary>
    /// Letter case does not matter, and neither does the Unicode form (macOS and iOS on their default APFS): "é" as one character
    /// and as "e" with an accent after it open the same file.
    /// </summary>
    InsensitiveAnyForm,

    /// <summary>Letter case matters (Linux; case-sensitive macOS volumes).</summary>
    Sensitive,
}

/// <summary>
/// The one place that knows how paths are compared (ADR 0842, ADR 0847; Beads folio-ltg.4 moves Core's other path comparisons
/// here). Paths are compared as text, with the platform's case rule: case-insensitive on Windows and macOS, case-sensitive on
/// Linux and every other platform. Compare paths that were normalized the same way (for example by
/// <see cref="ProjectIdentity.Normalize(string)"/>): this type does not touch the disk and does not resolve <c>..</c>, separators or links.
/// <para>Case-insensitive comparison is ordinal ignore-case (simple upper-case mapping), which matches NTFS and APFS for the
/// letters people use. On macOS and iOS both sides are decomposed first (NFD): APFS keeps a name as it was written and finds it by
/// either form. APFS also takes "ß" for "ss" and "ﬁ" for "fi"; that is not followed here. The path itself is never rewritten:
/// it stays as the disk or the user spells it (Beads folio-kgc.3).</para>
/// <para>No <see cref="StringComparison"/> can express the rule of macOS, so none is offered: use <see cref="Equals(string?, string?)"/>,
/// <see cref="Below(string, string)"/> and <see cref="Comparer"/>.</para>
/// <para>A case-sensitive macOS volume is compared with the platform's (insensitive) rule here; telling volumes apart needs a
/// per-volume query, which is part of the macOS port (folio-ltg.4).</para>
/// </summary>
public static class PathIdentity
{
    /// <summary>The case rule of the platform Folio runs on.</summary>
    public static PathCase PlatformCase { get; } =
        OperatingSystem.IsWindows() ? PathCase.Insensitive
        : OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsIOS() ? PathCase.InsensitiveAnyForm
        : PathCase.Sensitive;

    /// <summary>The string comparer of the platform's rule (for dictionaries and sets keyed by path).</summary>
    public static StringComparer Comparer => ComparerFor(PlatformCase);

    /// <summary>For names of files and folders that somebody typed, as in a setting: letter case matters nowhere, and on macOS and iOS neither
    /// does the Unicode form.</summary>
    public static StringComparer TypedNameComparer =>
        PlatformCase == PathCase.InsensitiveAnyForm ? AnyFormComparer.Instance : StringComparer.OrdinalIgnoreCase;

    /// <summary>The string comparer of <paramref name="rule"/>.</summary>
    public static StringComparer ComparerFor(PathCase rule) => rule switch
    {
        PathCase.Insensitive => StringComparer.OrdinalIgnoreCase,
        PathCase.InsensitiveAnyForm => AnyFormComparer.Instance,
        PathCase.Sensitive => StringComparer.Ordinal,
        _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null),
    };

    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> are the same path text by the platform's rule (both null
    /// is true; one null is false).</summary>
    public static bool Equals(string? a, string? b) => Equals(a, b, PlatformCase);

    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> are the same path text by <paramref name="rule"/>.</summary>
    public static bool Equals(string? a, string? b, PathCase rule) => ComparerFor(rule).Equals(a, b);

    /// <summary>
    /// What follows <paramref name="folder"/> in <paramref name="path"/> by the platform's rule, as <paramref name="path"/> spells it and
    /// without a separator in front; null when the path is not below the folder (the folder itself is not). The two may
    /// spell the folder with a different number of characters, so never cut a path at the length of another one.
    /// </summary>
    public static string? Below(string path, string folder) => Below(path, folder, PlatformCase, Path.DirectorySeparatorChar);

    /// <summary><see cref="Below(string, string)"/> by <paramref name="rule"/>, for paths whose folders are divided by
    /// <paramref name="separator"/> (git's are divided by <c>/</c> on every platform).</summary>
    public static string? Below(string path, string folder, PathCase rule, char separator)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(folder);
        ReadOnlySpan<char> name = folder.EndsWith(separator) ? folder.AsSpan(0, folder.Length - 1) : folder;
        StringComparison comparison = rule == PathCase.Sensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (path.Length > name.Length && path[name.Length] == separator && path.AsSpan().StartsWith(name, comparison))
        {
            return path.Length > folder.Length ? path[(name.Length + 1)..] : null;
        }

        if (rule != PathCase.InsensitiveAnyForm || (Ascii.IsValid(path) && Ascii.IsValid(folder)))
        {
            return null;
        }

        // A separator is the same character in every form, so the folder's names end at the same one in both.
        int end = -1;
        for (int left = name.Count(separator) + 1; left > 0; left--)
        {
            int next = path.IndexOf(separator, end + 1);
            if (next < 0)
            {
                return null;
            }

            end = next;
        }

        return Equals(path[..end], name.ToString(), rule) ? path[(end + 1)..] : null;
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="folderOrFile"/> or below it, by the platform's rule.</summary>
    public static bool IsSameOrBelow(string path, string folderOrFile) => IsSameOrBelow(path, folderOrFile, PlatformCase);

    /// <summary>True when <paramref name="path"/> is <paramref name="folderOrFile"/> or below it, by <paramref name="rule"/>.</summary>
    public static bool IsSameOrBelow(string path, string folderOrFile, PathCase rule) =>
        Equals(path, folderOrFile, rule) || Below(path, folderOrFile, rule, Path.DirectorySeparatorChar) is not null;

    /// <summary>
    /// The text to hash or key on when a path must become an identifier (a history key, a pipe name, a host name) by the
    /// platform's rule: two paths give the same key exactly when they are the same path text (<see cref="Equals(string?, string?)"/>).
    /// </summary>
    public static string CaseKey(string path) => CaseKey(path, PlatformCase);

    /// <summary>
    /// <see cref="CaseKey(string)"/> by <paramref name="rule"/>: the path in invariant upper case when case does not matter (the
    /// simple case mapping that <see cref="StringComparison.OrdinalIgnoreCase"/> compares with), decomposed before that when the
    /// Unicode form does not matter either, and the path as given when case matters.
    /// Keys Folio has already stored on Windows were made this way, so they stay the same.
    /// </summary>
    public static string CaseKey(string path, PathCase rule)
    {
        ArgumentNullException.ThrowIfNull(path);
        return rule switch
        {
            PathCase.Insensitive => path.ToUpperInvariant(),
            PathCase.InsensitiveAnyForm => Decompose(path).ToUpperInvariant(),
            PathCase.Sensitive => path,
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null),
        };
    }

    /// <summary>
    /// <paramref name="text"/> with every accented letter as one character (NFC) on macOS and iOS, where the disk may spell a name
    /// either way; elsewhere as given. For matching a name with a pattern or with what somebody typed, never for opening a file. It is also
    /// how git reads a name from the disk there (<c>core.precomposeunicode</c>); git takes a pattern as it is written.
    /// </summary>
    public static string Composed(string text) => Composed(text, PlatformCase);

    /// <summary><see cref="Composed(string)"/> by <paramref name="rule"/>.</summary>
    public static string Composed(string text, PathCase rule)
    {
        ArgumentNullException.ThrowIfNull(text);
        return rule == PathCase.InsensitiveAnyForm ? InForm(text, NormalizationForm.FormC) : text;
    }

    private static string Decompose(string path) => InForm(path, NormalizationForm.FormD);

    // Text that is not valid Unicode has no such form (half a surrogate pair, which APFS refuses in a name) and stays as it is.
    private static string InForm(string path, NormalizationForm form)
    {
        if (Ascii.IsValid(path))
        {
            return path;
        }

        try
        {
            return path.Normalize(form);
        }
        catch (ArgumentException)
        {
            return path;
        }
    }

    private sealed class AnyFormComparer : StringComparer
    {
        public static readonly AnyFormComparer Instance = new();

        public override int Compare(string? x, string? y) =>
            x is null || y is null ? OrdinalIgnoreCase.Compare(x, y) : OrdinalIgnoreCase.Compare(Decompose(x), Decompose(y));

        public override bool Equals(string? x, string? y) =>
            OrdinalIgnoreCase.Equals(x, y) || (x is not null && y is not null && OrdinalIgnoreCase.Equals(Decompose(x), Decompose(y)));

        public override int GetHashCode(string obj)
        {
            ArgumentNullException.ThrowIfNull(obj);
            return OrdinalIgnoreCase.GetHashCode(Decompose(obj));
        }
    }
}
