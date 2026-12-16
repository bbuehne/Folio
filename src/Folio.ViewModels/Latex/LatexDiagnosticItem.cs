using System.Globalization;
using Folio.Core.Latex;

namespace Folio.ViewModels.Latex;

/// <summary>
/// One row of the LaTeX error panel (folio-7kw.4, ADR 0203): a parsed diagnostic with where it is and whether Folio can take the
/// user there. Problems in files that are not on disk (a package's <c>.sty</c> inside Tectonic's bundle, or no file at all) are
/// listed but cannot be opened.
/// </summary>
public sealed class LatexDiagnosticItem
{
    public LatexDiagnosticItem(LatexDiagnostic diagnostic)
    {
        Diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
        string? name = diagnostic.FullPath is { } full ? Path.GetFileName(full) : diagnostic.File;
        Location = (name, diagnostic.Line) switch
        {
            (null, _) => "(no file)",
            ({ } n, { } line) => n + ":" + line.ToString(CultureInfo.InvariantCulture),
            ({ } n, null) => n,
        };
    }

    /// <summary>The parsed diagnostic.</summary>
    public LatexDiagnostic Diagnostic { get; }

    /// <summary>True for an error, false for a warning.</summary>
    public bool IsError => Diagnostic.Severity == LatexDiagnosticSeverity.Error;

    /// <summary>"Error" or "Warning".</summary>
    public string SeverityText => IsError ? "Error" : "Warning";

    /// <summary>"chapter1.tex:12", "amsmath.sty" or "(no file)".</summary>
    public string Location { get; }

    /// <summary>The message, one line.</summary>
    public string Message => Diagnostic.Message;

    /// <summary>Extra context (TeX's <c>l.12 ...</c> line), or null.</summary>
    public string? Detail => Diagnostic.Detail;

    /// <summary>The file on disk to open, or null when the problem is in no file Folio can open.</summary>
    public string? FullPath => Diagnostic.FullPath;

    /// <summary>The 1-based line, or null.</summary>
    public int? Line => Diagnostic.Line;

    /// <summary>True when Enter or a click opens the file at the line.</summary>
    public bool CanJump => Diagnostic.FullPath is not null;

    /// <summary>What a screen reader says for the row: severity, place, message, and whether it opens.</summary>
    public string AutomationName =>
        $"{SeverityText}: {Location}: {Message}{(CanJump ? string.Empty : " (not in a file Folio can open)")}";

    public override string ToString() => AutomationName;

    /// <summary>The panel's order: errors first, then warnings, each in the order TeX reported them.</summary>
    public static IReadOnlyList<LatexDiagnosticItem> Order(IEnumerable<LatexDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        List<LatexDiagnostic> all = [.. diagnostics];
        return
        [
            .. all.Where(d => d.Severity == LatexDiagnosticSeverity.Error).Select(d => new LatexDiagnosticItem(d)),
            .. all.Where(d => d.Severity != LatexDiagnosticSeverity.Error).Select(d => new LatexDiagnosticItem(d)),
        ];
    }
}
