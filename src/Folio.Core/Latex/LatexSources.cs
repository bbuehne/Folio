using System.Text;
using System.Text.RegularExpressions;
using Folio.Core.IO;

namespace Folio.Core.Latex;

/// <summary>How the root document of a .tex file was found.</summary>
public enum LatexRootSource
{
    /// <summary>The file has <c>\documentclass</c>: it is its own root.</summary>
    DocumentClass = 0,

    /// <summary>A <c>% !TEX root = ...</c> magic comment named the root.</summary>
    MagicComment,

    /// <summary>A file with <c>\documentclass</c> in this folder or a parent folder includes it.</summary>
    IncludingDocument,

    /// <summary>Nothing better was found; the file itself is compiled (and will most likely fail clearly).</summary>
    Fallback,
}

/// <summary>The root document of a .tex file (SPEC 5.5).</summary>
/// <param name="RootPath">Full path of the document to compile.</param>
/// <param name="Source">How it was found.</param>
/// <param name="Problem">A message for the user when a magic comment named a file that does not exist; null otherwise.</param>
public sealed record LatexRoot(string RootPath, LatexRootSource Source, string? Problem = null);

/// <summary>
/// Reads .tex sources for root detection and dependency discovery (ADR 0202). Every read is a shared read of at most
/// <see cref="MaxSourceBytes"/> (ADR 0814); nothing is ever written.
/// </summary>
public static partial class LatexSources
{
    /// <summary>The most of one source file that is read for detection; a longer file is scanned up to this point.</summary>
    public const int MaxSourceBytes = 4 * 1024 * 1024;

    /// <summary>A magic comment is honoured only in the first lines of a file (TeXShop, TeXstudio and VS Code agree on the head).</summary>
    public const int MagicCommentLineLimit = 50;

    private const int MaxRootChain = 8;
    private const int MaxParentLevels = 3;
    private const int MaxCandidatesPerFolder = 200;
    private const int MaxDependencyFiles = 2000;

    /// <summary>Finds the document to compile for <paramref name="texPath"/>.</summary>
    /// <param name="texPath">A .tex file (full path).</param>
    public static LatexRoot ResolveRoot(string texPath)
    {
        string current = Path.GetFullPath(texPath);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool followedComment = false;
        for (int hop = 0; hop < MaxRootChain && seen.Add(current); hop++)
        {
            string? text = TryRead(current);
            if (text is null)
            {
                break;
            }

            string? named = FindMagicRoot(text);
            if (named is not null)
            {
                string target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(current)!, named));
                if (!File.Exists(target) && !target.EndsWith(".tex", StringComparison.OrdinalIgnoreCase) && File.Exists(target + ".tex"))
                {
                    target += ".tex";
                }

                if (!File.Exists(target))
                {
                    return new LatexRoot(current, LatexRootSource.Fallback,
                        $"The '% !TEX root' comment in {Path.GetFileName(current)} names {named}, which does not exist.");
                }

                followedComment = true;
                current = target;
                continue;
            }

            if (HasDocumentClass(text))
            {
                return new LatexRoot(current, followedComment ? LatexRootSource.MagicComment : LatexRootSource.DocumentClass);
            }

            if (followedComment)
            {
                // The named root has neither \documentclass nor another comment: trust the author's comment.
                return new LatexRoot(current, LatexRootSource.MagicComment);
            }

            return FindIncludingDocument(current) is { } including
                ? new LatexRoot(including, LatexRootSource.IncludingDocument)
                : new LatexRoot(current, LatexRootSource.Fallback);
        }

        return new LatexRoot(current, followedComment ? LatexRootSource.MagicComment : LatexRootSource.Fallback);
    }

    /// <summary>The value of a <c>% !TEX root = ...</c> comment in the head of the text, or null.</summary>
    public static string? FindMagicRoot(string text)
    {
        int line = 0;
        foreach (ReadOnlySpan<char> raw in text.AsSpan().EnumerateLines())
        {
            if (++line > MagicCommentLineLimit)
            {
                break;
            }

            Match m = MagicRootPattern().Match(raw.ToString());
            if (m.Success)
            {
                string value = m.Groups["path"].Value.Trim();
                return value.Length == 0 ? null : value;
            }
        }

        return null;
    }

    /// <summary>True when the text has an uncommented <c>\documentclass</c> (or LaTeX 2.09's <c>\documentstyle</c>).</summary>
    public static bool HasDocumentClass(string text)
    {
        foreach (ReadOnlySpan<char> raw in text.AsSpan().EnumerateLines())
        {
            ReadOnlySpan<char> line = StripComment(raw);
            if (line.Contains(@"\documentclass", StringComparison.Ordinal) || line.Contains(@"\documentstyle", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The files a root document reads from disk, found by scanning <c>\input</c>, <c>\include</c>, <c>\subfile</c>,
    /// <c>\bibliography</c> and <c>\addbibresource</c> recursively. Paths resolve against the root's folder, as TeX resolves
    /// them. Only files that exist are returned; the root itself is included.
    /// </summary>
    /// <param name="rootPath">The root document (full path).</param>
    public static IReadOnlyList<string> FindDependencies(string rootPath)
    {
        string root = Path.GetFullPath(rootPath);
        string baseDir = Path.GetDirectoryName(root)!;
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        seen.Add(root);
        found.Add(root);
        queue.Enqueue(root);
        while (queue.Count > 0 && found.Count < MaxDependencyFiles)
        {
            string file = queue.Dequeue();
            string? text = TryRead(file);
            if (text is null)
            {
                continue;
            }

            foreach (ReadOnlySpan<char> raw in text.AsSpan().EnumerateLines())
            {
                string line = StripComment(raw).ToString();
                if (line.IndexOf('\\') < 0)
                {
                    continue;
                }

                foreach (Match m in IncludePattern().Matches(line))
                {
                    string command = m.Groups["cmd"].Value;
                    bool bib = command is "bibliography" or "addbibresource" or "addglobalbib";
                    foreach (string part in m.Groups["arg"].Value.Split(','))
                    {
                        string name = part.Trim();
                        if (name.Length == 0 || name.Contains('#', StringComparison.Ordinal) || name.Contains('\\', StringComparison.Ordinal))
                        {
                            continue; // a macro argument or computed name: not resolvable statically
                        }

                        string? resolved = ResolveInput(baseDir, name, bib ? ".bib" : ".tex");
                        if (resolved is not null && seen.Add(resolved))
                        {
                            found.Add(resolved);
                            if (!bib)
                            {
                                queue.Enqueue(resolved);
                            }
                        }
                    }
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Reads Tectonic's <c>--makefile-rules</c> output and returns the existing files it lists as inputs, resolved against
    /// the root's folder. Tectonic 0.17.0 writes non-primary inputs as <c>&lt;outdir&gt;\name</c> even though they were read
    /// from the root's folder, so a path under <paramref name="outputDirectory"/> is mapped back to the root's folder.
    /// </summary>
    public static IReadOnlyList<string> ParseMakefileDependencies(string makefileText, string rootPath, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(makefileText);
        string baseDir = Path.GetDirectoryName(Path.GetFullPath(rootPath))!;
        string outDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        string joined = makefileText.Replace("\\\r\n", " ", StringComparison.Ordinal).Replace("\\\n", " ", StringComparison.Ordinal);
        int colon = FindRuleColon(joined);
        if (colon < 0)
        {
            return [];
        }

        var result = new List<string>();
        foreach (string token in joined[(colon + 1)..].Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string full;
            try
            {
                full = Path.GetFullPath(token);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (full.StartsWith(outDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                full = Path.GetFullPath(Path.Combine(baseDir, full[(outDir.Length + 1)..]));
            }

            if (File.Exists(full) && !result.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(full);
            }
        }

        return result;
    }

    private static int FindRuleColon(string text)
    {
        // The targets are absolute Windows paths ("C:/..."): the rule separator is a colon followed by whitespace.
        for (int i = 0; i < text.Length - 1; i++)
        {
            if (text[i] == ':' && (text[i + 1] == ' ' || text[i + 1] == '\t' || text[i + 1] == '\r' || text[i + 1] == '\n'))
            {
                return i;
            }
        }

        return -1;
    }

    private static string? FindIncludingDocument(string texPath)
    {
        string? folder = Path.GetDirectoryName(texPath);
        for (int level = 0; folder is not null && level <= MaxParentLevels; level++, folder = Path.GetDirectoryName(folder))
        {
            IEnumerable<string> candidates;
            try
            {
                candidates = Directory.EnumerateFiles(folder, "*.tex").Take(MaxCandidatesPerFolder).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (string candidate in candidates.Order(StringComparer.OrdinalIgnoreCase))
            {
                if (string.Equals(candidate, texPath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string? text = TryRead(candidate);
                if (text is null || !HasDocumentClass(text))
                {
                    continue;
                }

                if (FindDependencies(candidate).Contains(texPath, StringComparer.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static string? ResolveInput(string baseDir, string name, string defaultExtension)
    {
        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine(baseDir, name.Trim('"')));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        if (!full.EndsWith(defaultExtension, StringComparison.OrdinalIgnoreCase) && File.Exists(full + defaultExtension))
        {
            return full + defaultExtension;
        }

        return File.Exists(full) ? full : null;
    }

    /// <summary>The line up to its first unescaped <c>%</c>.</summary>
    internal static ReadOnlySpan<char> StripComment(ReadOnlySpan<char> line)
    {
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '%')
            {
                int backslashes = 0;
                for (int j = i - 1; j >= 0 && line[j] == '\\'; j--)
                {
                    backslashes++;
                }

                if (backslashes % 2 == 0)
                {
                    return line[..i];
                }
            }
        }

        return line;
    }

    private static string? TryRead(string path)
    {
        try
        {
            byte[] bytes = SharedFile.ReadUpTo(path, MaxSourceBytes);
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false).GetString(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^\s*%\s*!\s*TEX\s+root\s*=\s*(?<path>.+?)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MagicRootPattern();

    [GeneratedRegex(@"\\(?<cmd>input|include|subfile|bibliography|addbibresource|addglobalbib)\s*(?:\[[^\]]*\]\s*)?\{(?<arg>[^{}]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex IncludePattern();
}
