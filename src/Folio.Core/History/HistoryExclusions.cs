using Folio.Core.Paths;

namespace Folio.Core.History;

/// <summary>What kind of secret a built-in exclusion pattern stands for (the group Settings lists it under).</summary>
public enum HistoryExclusionGroup
{
    /// <summary>Environment files (<c>.env</c> and its variants).</summary>
    Environment,

    /// <summary>Private keys, certificates and key stores.</summary>
    Keys,

    /// <summary>Files that hold passwords or access tokens.</summary>
    Credentials,

    /// <summary>Infrastructure state and variable files that commonly hold secrets.</summary>
    Infrastructure,

    /// <summary>A pattern the user added in Settings (<c>history.exclude</c>), not one of the built-in list.</summary>
    User,
}

/// <summary>One built-in file-name pattern local history never records.</summary>
/// <param name="Pattern">A file-name glob: <c>*</c> any run of characters, <c>?</c> one character, everything else literal.</param>
/// <param name="Group">What kind of secret it stands for.</param>
public sealed record HistoryExclusionPattern(string Pattern, HistoryExclusionGroup Group);

/// <summary>
/// The files local history never records because they usually hold secrets (ADR 0833, secret files addendum; ADR 0839
/// decision 6). A record for such a file is refused before anything is written: no blob, no index line, no <c>opened</c>
/// version. The test is on the file name only, with Windows' rules: case-insensitive, trailing dots and spaces ignored (Windows
/// drops them), an alternate data stream suffix (<c>name:stream</c>) ignored. A false positive only means a file has no
/// history; a false negative copies a secret into Folio's data folder for weeks, so the list leans towards excluding.
/// </summary>
public static class HistoryExclusions
{
    /// <summary>
    /// <c>.env.*</c> names that are templates, committed to version control for everyone to read, and so by convention hold no
    /// secrets: they keep their history. Compared without case.
    /// </summary>
    public static IReadOnlyList<string> EnvironmentTemplates { get; } = [".env.example", ".env.sample", ".env.template", ".env.dist"];

    /// <summary>The built-in patterns, in the order Settings lists them.</summary>
    public static IReadOnlyList<HistoryExclusionPattern> BuiltIn { get; } =
    [
        new(".env", HistoryExclusionGroup.Environment),
        new(".env.*", HistoryExclusionGroup.Environment),
        new("*.env", HistoryExclusionGroup.Environment),

        new("*.pem", HistoryExclusionGroup.Keys),
        new("*.key", HistoryExclusionGroup.Keys),
        new("*.p12", HistoryExclusionGroup.Keys),
        new("*.pfx", HistoryExclusionGroup.Keys),
        new("*.ppk", HistoryExclusionGroup.Keys),
        new("*.jks", HistoryExclusionGroup.Keys),
        new("*.keystore", HistoryExclusionGroup.Keys),
        new("id_rsa", HistoryExclusionGroup.Keys),
        new("id_dsa", HistoryExclusionGroup.Keys),
        new("id_ecdsa", HistoryExclusionGroup.Keys),
        new("id_ecdsa_sk", HistoryExclusionGroup.Keys),
        new("id_ed25519", HistoryExclusionGroup.Keys),
        new("id_ed25519_sk", HistoryExclusionGroup.Keys),

        new(".npmrc", HistoryExclusionGroup.Credentials),
        new(".pypirc", HistoryExclusionGroup.Credentials),
        new(".netrc", HistoryExclusionGroup.Credentials),
        new("_netrc", HistoryExclusionGroup.Credentials),
        new(".pgpass", HistoryExclusionGroup.Credentials),
        new(".git-credentials", HistoryExclusionGroup.Credentials),
        new(".htpasswd", HistoryExclusionGroup.Credentials),
        new("credentials", HistoryExclusionGroup.Credentials),
        new("credentials.json", HistoryExclusionGroup.Credentials),
        new("secrets.json", HistoryExclusionGroup.Credentials),
        new("*.kdbx", HistoryExclusionGroup.Credentials),

        new("*.tfvars", HistoryExclusionGroup.Infrastructure),
        new("*.tfvars.json", HistoryExclusionGroup.Infrastructure),
        new("*.tfstate", HistoryExclusionGroup.Infrastructure),
        new("*.tfstate.backup", HistoryExclusionGroup.Infrastructure),
    ];

    /// <summary>True when local history never records <paramref name="path"/> (see <see cref="Match"/>).</summary>
    public static bool IsExcluded(string? path, IReadOnlyList<string>? userPatterns = null) => Match(path, userPatterns) is not null;

    /// <summary>
    /// The pattern <paramref name="path"/>'s file name matches, or null (also for a null, empty or folder path). The built-in list
    /// is tried first (its <see cref="EnvironmentTemplates">environment templates</see> are exempt from it), then
    /// <paramref name="userPatterns"/> (<c>history.exclude</c>), whose match has the group <see cref="HistoryExclusionGroup.User"/>;
    /// an environment template a user pattern names is excluded. Entries of <paramref name="userPatterns"/> that
    /// <see cref="ValidatePattern"/> refuses are ignored. Pure: no file system access.
    /// </summary>
    public static HistoryExclusionPattern? Match(string? path, IReadOnlyList<string>? userPatterns = null)
    {
        if (FileNameOf(path) is not { Length: > 0 } name)
        {
            return null;
        }

        if (!IsEnvironmentTemplate(name))
        {
            foreach (HistoryExclusionPattern pattern in BuiltIn)
            {
                if (GlobMatches(pattern.Pattern, name))
                {
                    return pattern;
                }
            }
        }

        if (userPatterns is not null)
        {
            foreach (string pattern in userPatterns)
            {
                if (ValidatePattern(pattern) is null && MatchesInAnyForm(pattern, name))
                {
                    return new HistoryExclusionPattern(pattern, HistoryExclusionGroup.User);
                }
            }
        }

        return null;
    }

    // A Mac may store an accented letter as one character or as two, and the pattern may have it either way. As they are written is
    // tried as well, so that a pattern never excludes less than its own text says.
    private static bool MatchesInAnyForm(string pattern, string name) =>
        GlobMatches(pattern, name) || GlobMatches(PathIdentity.Composed(pattern), PathIdentity.Composed(name));

    private static bool IsEnvironmentTemplate(string name)
    {
        foreach (string template in EnvironmentTemplates)
        {
            if (string.Equals(name, template, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Why <paramref name="pattern"/> cannot be a user exclusion pattern, or null when it can. A pattern is a file-name glob
    /// (<c>*</c> any run, <c>?</c> one character, case-insensitive), so it must be a name Windows can match: not empty, no path
    /// separator, none of <c>: " &lt; &gt; |</c> or a control character, no leading or trailing space and no trailing dot (Windows
    /// drops those from a name, so the pattern could never match). The length and count limits are
    /// <see cref="Settings.HistorySettings.MaxExcludePatternLength"/> and <see cref="Settings.HistorySettings.MaxExcludePatterns"/>.
    /// </summary>
    public static string? ValidatePattern(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return "a pattern cannot be empty";
        }

        if (pattern.Length > Settings.HistorySettings.MaxExcludePatternLength)
        {
            return $"a pattern can have at most {Settings.HistorySettings.MaxExcludePatternLength} characters";
        }

        if (pattern.AsSpan().IndexOfAny('\\', '/') >= 0)
        {
            return "a pattern is a file name, so it cannot contain a folder separator (\\ or /)";
        }

        foreach (char c in pattern)
        {
            if (c is ':' or '"' or '<' or '>' or '|' || char.IsControl(c))
            {
                return c is ':' or '"' or '<' or '>' or '|'
                    ? $"a file name cannot contain {c}"
                    : "a pattern cannot contain control characters";
            }
        }

        if (pattern[0] == ' ' || pattern[^1] == ' ' || pattern[^1] == '.')
        {
            return "Windows ignores a space or dot at the end of a name, so it cannot start or end with a space, or end with a dot";
        }

        return null;
    }

    /// <summary>
    /// The name Windows would give the last segment of <paramref name="path"/>: after the last <c>\</c> or <c>/</c>, without an
    /// alternate data stream suffix and without trailing dots and spaces. Null when there is no name.
    /// </summary>
    internal static string? FileNameOf(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        int slash = path.AsSpan().LastIndexOfAny('\\', '/');
        ReadOnlySpan<char> name = path.AsSpan(slash + 1);
        if (slash < 0 && name.Length >= 2 && name[1] == ':' && char.IsAsciiLetter(name[0]))
        {
            name = name[2..]; // "C:.env" is .env in drive C's current folder
        }

        int colon = name.IndexOf(':');
        if (colon >= 0)
        {
            name = name[..colon]; // "secrets.json:Zone.Identifier" is a stream of secrets.json ("C:" alone has no name left)
        }

        name = name.TrimEnd(". ");
        return name.IsEmpty ? null : name.ToString();
    }

    /// <summary>Whole-name glob match without case: <c>*</c> any run (also empty), <c>?</c> one character.</summary>
    internal static bool GlobMatches(string pattern, string name)
    {
        int p = 0, n = 0, star = -1, resume = 0;
        while (n < name.Length)
        {
            if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                resume = n;
            }
            else if (p < pattern.Length && (pattern[p] == '?' || char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(name[n])))
            {
                p++;
                n++;
            }
            else if (star >= 0)
            {
                p = star + 1;
                n = ++resume;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }
}
