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
    public static bool IsExcluded(string? path) => Match(path) is not null;

    /// <summary>
    /// The built-in pattern <paramref name="path"/>'s file name matches, or null (also for a null, empty or folder path, and for
    /// an <see cref="EnvironmentTemplates">environment template</see>). Pure: no file system access.
    /// </summary>
    public static HistoryExclusionPattern? Match(string? path)
    {
        if (FileNameOf(path) is not { Length: > 0 } name)
        {
            return null;
        }

        foreach (string template in EnvironmentTemplates)
        {
            if (string.Equals(name, template, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        foreach (HistoryExclusionPattern pattern in BuiltIn)
        {
            if (GlobMatches(pattern.Pattern, name))
            {
                return pattern;
            }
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
