using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Folio.Core.Paths;

namespace Folio.Core.Latex;

/// <summary>How serious a LaTeX diagnostic is.</summary>
public enum LatexDiagnosticSeverity
{
    Error = 0,
    Warning,
}

/// <summary>What kind of problem a LaTeX diagnostic reports.</summary>
public enum LatexDiagnosticKind
{
    /// <summary>A TeX or LaTeX error (<c>! ...</c>).</summary>
    Error = 0,

    /// <summary>A LaTeX, class or package warning not covered by a more specific kind.</summary>
    Warning,

    /// <summary>An overfull or underfull box.</summary>
    BadBox,

    /// <summary>A <c>\ref</c> to a label that does not exist.</summary>
    UndefinedReference,

    /// <summary>A <c>\cite</c> of a key that is in no bibliography.</summary>
    UndefinedCitation,

    /// <summary>A file (often a package) that could not be found, locally or in Tectonic's bundle.</summary>
    MissingFile,
}

/// <summary>One problem found in Tectonic's output.</summary>
/// <param name="Severity">Error or warning.</param>
/// <param name="Kind">What kind of problem.</param>
/// <param name="File">The file as TeX named it (relative to the root's folder, maybe without <c>.tex</c>); null when unknown.</param>
/// <param name="FullPath">The file on disk when it resolves to an existing file; null for bundle files and unknown locations.</param>
/// <param name="Line">1-based line; null when unknown.</param>
/// <param name="Message">The message, one line.</param>
/// <param name="Detail">Extra context (for example TeX's <c>l.10 ...</c> line); null when none.</param>
public sealed record LatexDiagnostic(
    LatexDiagnosticSeverity Severity,
    LatexDiagnosticKind Kind,
    string? File,
    string? FullPath,
    int? Line,
    string Message,
    string? Detail = null);

/// <summary>
/// Turns Tectonic's console output and the XeTeX <c>.log</c> into a list of errors and warnings with file and line (SPEC 5.5,
/// ADR 0202). Pure: it reads the disk only to resolve file names against the root's folder.
/// </summary>
/// <remarks>
/// Sources, in order of trust: the log's <c>! ...</c> errors with their <c>l.&lt;n&gt;</c> line and the file on top of TeX's
/// open-file stack (the <c>(name</c> ... <c>)</c> pairs); <c>file:line: message</c> lines (TeX's file-line-error style);
/// LaTeX/package/class warnings; over- and underfull boxes; and Tectonic's own <c>error: file:line: message</c> and
/// <c>warning: file:line: message</c> console lines, which are added only when the log did not already report the same
/// problem (and are all there is when TeX never ran, for example when a download failed).
/// </remarks>
public static partial class TectonicLogParser
{
    /// <summary>TeX wraps log lines at this many characters (<c>max_print_line</c>).</summary>
    private const int TexLineWidth = 79;

    private static readonly string[] ConsoleBoilerplate =
    [
        "something bad happened inside XeTeX",
        "the XeTeX engine had an unrecoverable error",
        "halted on potentially-recoverable error",
        "warnings were issued by the TeX engine",
        "errors were issued by BibTeX",
        "Fontconfig error",
    ];

    private static readonly HashSet<string> TexExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".tex", ".ltx", ".sty", ".cls", ".clo", ".def", ".fd", ".cfg", ".aux", ".bbl", ".toc", ".lof", ".lot", ".out", ".ind",
        ".gls", ".nav", ".snm", ".bib", ".dtx", ".ins", ".map", ".enc",
    };

    /// <summary>Parses one compile's output.</summary>
    /// <param name="consoleOutput">Tectonic's standard output and error, as lines; null or empty when unavailable.</param>
    /// <param name="logText">The <c>.log</c> TeX wrote; null when there is none.</param>
    /// <param name="rootDirectory">The root document's folder, for resolving file names.</param>
    public static IReadOnlyList<LatexDiagnostic> Parse(IReadOnlyList<string>? consoleOutput, string? logText, string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootDirectory);
        var resolver = new FileResolver(rootDirectory);
        var result = new List<LatexDiagnostic>();
        if (!string.IsNullOrEmpty(logText))
        {
            result.AddRange(ParseLog(logText, resolver));
        }

        foreach (LatexDiagnostic d in ParseConsole(consoleOutput ?? [], resolver))
        {
            if (!result.Any(existing => SameProblem(existing, d)))
            {
                result.Add(d);
            }
        }

        return result;
    }

    /// <summary>Parses only a <c>.log</c>.</summary>
    public static IReadOnlyList<LatexDiagnostic> ParseLog(string logText, string rootDirectory) =>
        ParseLog(logText, new FileResolver(rootDirectory));

    private static List<LatexDiagnostic> ParseLog(string logText, FileResolver resolver)
    {
        List<string> lines = Unwrap(logText);
        var result = new List<LatexDiagnostic>();
        var stack = new List<string?>();
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];

            if (line.StartsWith("! ", StringComparison.Ordinal))
            {
                string message = line[2..].Trim();
                if (message.StartsWith("! ", StringComparison.Ordinal))
                {
                    message = message[2..].Trim(); // Tectonic's own errors arrive as "! ! LaTeX Error: ..."
                }

                int? lineNumber = null;
                string? detail = null;
                int end = i;
                for (int j = i + 1; j < lines.Count && j <= i + 30; j++)
                {
                    Match l = TexLinePattern().Match(lines[j]);
                    if (l.Success)
                    {
                        lineNumber = LineNumber(l.Groups["line"]);
                        detail = lines[j].TrimEnd();
                        end = j + 1; // the line after l.<n> continues the context
                        break;
                    }
                }

                string? file = Current(stack);
                result.Add(Make(LatexDiagnosticSeverity.Error, KindOfError(message), file, lineNumber, TrimTrailingDots(message), detail, resolver));
                i = Math.Max(i, end); // the context lines hold user text with unbalanced parentheses; skip them
                continue;
            }

            Match fle = FileLineErrorPattern().Match(line);
            if (fle.Success && resolver.LooksLikeFile(fle.Groups["file"].Value))
            {
                string message = fle.Groups["msg"].Value.Trim();
                result.Add(Make(LatexDiagnosticSeverity.Error, KindOfError(message), fle.Groups["file"].Value,
                    LineNumber(fle.Groups["line"]), TrimTrailingDots(message), null, resolver));
                continue;
            }

            Match warning = WarningPattern().Match(line);
            if (warning.Success)
            {
                var text = new StringBuilder(warning.Groups["msg"].Value.Trim());
                int j = i + 1;
                for (; j < lines.Count && lines[j].Trim().Length > 0; j++)
                {
                    // Package warnings continue on lines that start with "(package)" and spaces; LaTeX's own just continue.
                    text.Append(' ').Append(ContinuationPrefix().Replace(lines[j], string.Empty).Trim());
                }

                string message = WhiteSpace().Replace(text.ToString(), " ").Trim();
                i = j - 1;
                if (IsSummaryWarning(message))
                {
                    continue;
                }

                Match onLine = InputLinePattern().Match(message);
                int? lineNumber = onLine.Success ? LineNumber(onLine.Groups["line"]) : null;
                string source = warning.Groups["source"].Value;
                string full = source == "LaTeX" ? message : $"{source}: {message}";
                result.Add(Make(LatexDiagnosticSeverity.Warning, KindOfWarning(message), Current(stack), lineNumber, full, null, resolver));
                continue;
            }

            Match box = BadBoxPattern().Match(line);
            if (box.Success)
            {
                int? lineNumber = null;
                foreach (string group in new[] { "l1", "l", "a1" })
                {
                    if (box.Groups[group].Success)
                    {
                        lineNumber = LineNumber(box.Groups[group]);
                        break;
                    }
                }

                result.Add(Make(LatexDiagnosticSeverity.Warning, LatexDiagnosticKind.BadBox, Current(stack), lineNumber, line.Trim(), null, resolver));

                // The box's contents follow, up to a line " []" or a blank line; they are typeset text, not the file stack.
                int j = i + 1;
                while (j < lines.Count && j <= i + 20 && lines[j].Trim().Length > 0 && lines[j].Trim() != "[]")
                {
                    j++;
                }

                i = j < lines.Count && lines[j].Trim() == "[]" ? j : i;
                continue;
            }

            TrackFiles(line, stack, resolver);
        }

        return result;
    }

    private static IEnumerable<LatexDiagnostic> ParseConsole(IReadOnlyList<string> console, FileResolver resolver)
    {
        LatexDiagnostic? pending = null;
        foreach (string raw in console)
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("caused by: ", StringComparison.Ordinal))
            {
                if (pending is not null && !IsBoilerplate(line))
                {
                    pending = pending with { Message = $"{pending.Message} ({line["caused by: ".Length..].Trim()})" };
                }

                continue;
            }

            if (pending is not null)
            {
                yield return pending;
                pending = null;
            }

            Match m = ConsolePattern().Match(line);
            if (!m.Success || IsBoilerplate(line))
            {
                continue;
            }

            LatexDiagnosticSeverity severity = m.Groups["level"].Value == "error" ? LatexDiagnosticSeverity.Error : LatexDiagnosticSeverity.Warning;
            string body = m.Groups["body"].Value.Trim();
            Match located = LocatedPattern().Match(body);
            if (located.Success)
            {
                string message = located.Groups["msg"].Value.Trim();
                if (message.StartsWith("! ", StringComparison.Ordinal))
                {
                    message = message[2..].Trim();
                }

                int? lineNumber = LineNumber(located.Groups["line"]);
                LatexDiagnosticKind kind = severity == LatexDiagnosticSeverity.Error ? KindOfError(message)
                    : BadBoxPattern().IsMatch(message) ? LatexDiagnosticKind.BadBox : KindOfWarning(message);
                yield return Make(severity, kind, located.Groups["file"].Value, lineNumber, TrimTrailingDots(message), null, resolver);
            }
            else
            {
                pending = new LatexDiagnostic(severity, severity == LatexDiagnosticSeverity.Error ? KindOfError(body) : LatexDiagnosticKind.Warning,
                    null, null, null, body);
            }
        }

        if (pending is not null)
        {
            yield return pending;
        }
    }

    private static bool IsBoilerplate(string line) =>
        ConsoleBoilerplate.Any(b => line.Contains(b, StringComparison.Ordinal));

    private static bool IsSummaryWarning(string message) =>
        message.StartsWith("There were undefined references", StringComparison.Ordinal)
        || message.StartsWith("There were undefined citations", StringComparison.Ordinal)
        || message.StartsWith("There were multiply-defined labels", StringComparison.Ordinal)
        || message.StartsWith("Label(s) may have changed", StringComparison.Ordinal);

    private static LatexDiagnosticKind KindOfError(string message) =>
        MissingFilePattern().IsMatch(message) ? LatexDiagnosticKind.MissingFile : LatexDiagnosticKind.Error;

    private static LatexDiagnosticKind KindOfWarning(string message)
    {
        if (message.StartsWith("Reference `", StringComparison.Ordinal) && message.Contains("undefined", StringComparison.Ordinal))
        {
            return LatexDiagnosticKind.UndefinedReference;
        }

        if (message.StartsWith("Citation `", StringComparison.Ordinal) && message.Contains("undefined", StringComparison.Ordinal))
        {
            return LatexDiagnosticKind.UndefinedCitation;
        }

        return MissingFilePattern().IsMatch(message) ? LatexDiagnosticKind.MissingFile : LatexDiagnosticKind.Warning;
    }

    /// <summary>The line number, or null for digits too long to be one: the problem is still reported, without a place to go to.</summary>
    private static int? LineNumber(Group digits) =>
        int.TryParse(digits.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int line) ? line : null;

    private static LatexDiagnostic Make(
        LatexDiagnosticSeverity severity, LatexDiagnosticKind kind, string? file, int? line, string message, string? detail, FileResolver resolver) =>
        new(severity, kind, file, file is null ? null : resolver.Resolve(file), line, message, detail);

    private static bool SameProblem(LatexDiagnostic a, LatexDiagnostic b)
    {
        if (a.Severity != b.Severity || a.Line != b.Line)
        {
            return false;
        }

        bool sameFile = a.FullPath is not null && b.FullPath is not null
            ? string.Equals(a.FullPath, b.FullPath, PathIdentity.Comparison)
            : a.File is null || b.File is null || string.Equals(Path.GetFileNameWithoutExtension(a.File), Path.GetFileNameWithoutExtension(b.File), PathIdentity.Comparison);
        if (!sameFile)
        {
            return false;
        }

        string x = Normalize(a.Message);
        string y = Normalize(b.Message);
        return x.Length > 0 && y.Length > 0 && (x.Contains(y, StringComparison.Ordinal) || y.Contains(x, StringComparison.Ordinal));
    }

    private static string Normalize(string message) =>
        WhiteSpace().Replace(message.Replace("! ", string.Empty, StringComparison.Ordinal), " ").Trim().TrimEnd('.').ToUpperInvariant();

    /// <summary>Tectonic re-wraps LaTeX errors and ends them with "..": keep one full stop.</summary>
    private static string TrimTrailingDots(string message)
    {
        string trimmed = message.TrimEnd();
        return trimmed.EndsWith("..", StringComparison.Ordinal) && !trimmed.EndsWith("...", StringComparison.Ordinal) ? trimmed[..^1] : trimmed;
    }

    private static string? Current(List<string?> stack)
    {
        for (int i = stack.Count - 1; i >= 0; i--)
        {
            if (stack[i] is { } file)
            {
                return file;
            }
        }

        return null;
    }

    /// <summary>Follows TeX's open-file stack: "(name" opens a file, ")" closes the innermost group.</summary>
    private static void TrackFiles(string line, List<string?> stack, FileResolver resolver)
    {
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '(')
            {
                int start = i + 1;
                int end = start;
                while (end < line.Length && !char.IsWhiteSpace(line[end]) && line[end] != '(' && line[end] != ')')
                {
                    end++;
                }

                string token = line[start..end];
                stack.Add(token.Length > 0 && resolver.LooksLikeFile(token) ? token : null);
                i = end - 1;
            }
            else if (c == ')' && stack.Count > 0)
            {
                stack.RemoveAt(stack.Count - 1);
            }
        }
    }

    /// <summary>Joins lines TeX broke at <see cref="TexLineWidth"/> characters back together.</summary>
    private static List<string> Unwrap(string text)
    {
        var lines = new List<string>();
        var current = new StringBuilder();
        foreach (ReadOnlySpan<char> line in text.AsSpan().EnumerateLines())
        {
            current.Append(line);
            if (line.Length != TexLineWidth)
            {
                lines.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current.ToString());
        }

        return lines;
    }

    private sealed class FileResolver(string rootDirectory)
    {
        private readonly Dictionary<string, string?> _cache = new(PathIdentity.Comparer);

        public string? Resolve(string name)
        {
            if (_cache.TryGetValue(name, out string? cached))
            {
                return cached;
            }

            string? resolved = null;
            try
            {
                string full = Path.GetFullPath(Path.Combine(rootDirectory, name.Trim('"')));
                if (File.Exists(full))
                {
                    resolved = full;
                }
                else if (!Path.HasExtension(full) && File.Exists(full + ".tex"))
                {
                    resolved = full + ".tex";
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                resolved = null;
            }

            _cache[name] = resolved;
            return resolved;
        }

        public bool LooksLikeFile(string token)
        {
            if (token.Length == 0 || token.Length > 260 || token.IndexOfAny(['{', '}', '[', ']', '"', '`', '\'']) >= 0)
            {
                return false;
            }

            string extension = Path.GetExtension(token);
            if (extension.Length > 0 && TexExtensions.Contains(extension))
            {
                return true;
            }

            return Resolve(token) is not null;
        }
    }

    [GeneratedRegex(@"^l\.(?<line>\d+)(?:\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex TexLinePattern();

    [GeneratedRegex(@"^(?<file>(?:[A-Za-z]:)?[^:\s()]+\.[A-Za-z]+):(?<line>\d+):\s(?<msg>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex FileLineErrorPattern();

    [GeneratedRegex(@"^(?<source>LaTeX|(?:Package|Class|Module) \S+|LaTeX Font) Warning: (?<msg>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex WarningPattern();

    [GeneratedRegex(@"^\([^)\s]+\)\s*", RegexOptions.CultureInvariant)]
    private static partial Regex ContinuationPrefix();

    [GeneratedRegex(@"on input line (?<line>\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex InputLinePattern();

    [GeneratedRegex(@"^(?:Overfull|Underfull) \\[hv]box \([^)]*\) (?:in paragraph at lines (?<l1>\d+)--\d+|detected at line (?<l>\d+)|in alignment at lines (?<a1>\d+)--\d+|has occurred while \\output is active)", RegexOptions.CultureInvariant)]
    private static partial Regex BadBoxPattern();

    [GeneratedRegex(@"File `[^']+' not found", RegexOptions.CultureInvariant)]
    private static partial Regex MissingFilePattern();

    [GeneratedRegex(@"^(?<level>error|warning): (?<body>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex ConsolePattern();

    [GeneratedRegex(@"^(?<file>(?:[A-Za-z]:)?[^:]+?):(?<line>\d+): (?<msg>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex LocatedPattern();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhiteSpace();
}
